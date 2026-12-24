using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace Klip.Core;

/// <summary>SQLite-backed history. Images live next to the database as PNG files.</summary>
public sealed class HistoryStore : IDisposable
{
    private readonly SqliteConnection _db;

    public string ImagesFolder { get; }

    public HistoryStore(string folder)
    {
        ImagesFolder = Path.Combine(folder, "images");
        Directory.CreateDirectory(ImagesFolder);
        _db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(folder, "klip.db"),
            Pooling = false,
        }.ToString());
        _db.Open();
        Execute("""
            PRAGMA journal_mode = WAL;
            PRAGMA synchronous = NORMAL;
            PRAGMA secure_delete = ON;
            CREATE TABLE IF NOT EXISTS clips (
                id        INTEGER PRIMARY KEY AUTOINCREMENT,
                kind      INTEGER NOT NULL,
                content   TEXT    NOT NULL,
                hash      TEXT    NOT NULL UNIQUE,
                source    TEXT    NOT NULL,
                width     INTEGER NOT NULL,
                height    INTEGER NOT NULL,
                bytes     INTEGER NOT NULL,
                copied_at INTEGER NOT NULL,
                copies    INTEGER NOT NULL,
                pinned    INTEGER NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_clips_copied ON clips (pinned DESC, copied_at DESC);
            """);
        ClassifyAgain();
    }

    /// <summary>Sorts text and code once more after an update taught Klip to tell them apart better.</summary>
    private void ClassifyAgain()
    {
        const long rules = 1; // Raise when the classifier changes.
        using (var version = Command("PRAGMA user_version"))
            if (version.ExecuteScalar() is long known && known >= rules) return;
        using var transaction = _db.BeginTransaction();
        foreach (var e in LoadAll().Where(e => e.Kind is ClipKind.Text or ClipKind.Code))
        {
            var kind = ContentClassifier.Classify(e.Content);
            if (kind == e.Kind) continue;
            using var cmd = Command("UPDATE clips SET kind = $k WHERE id = $id");
            cmd.Parameters.AddWithValue("$k", (int)kind);
            cmd.Parameters.AddWithValue("$id", e.Id);
            cmd.ExecuteNonQuery();
        }
        Execute($"PRAGMA user_version = {rules}");
        transaction.Commit();
    }

    public static string HashOf(ClipKind kind, ReadOnlySpan<byte> data)
    {
        // Text, code, link and color all share one namespace, so a classifier change never duplicates an item.
        var prefix = kind switch { ClipKind.Image => "img:", ClipKind.File => "file:", _ => "txt:" };
        return prefix + Convert.ToHexString(SHA256.HashData(data));
    }

    public static string HashOf(ClipKind kind, string content) => HashOf(kind, Encoding.UTF8.GetBytes(content));

    public string ImagePath(ClipEntry e) => Path.Combine(ImagesFolder, e.Content);

    /// <summary>Pinned first, then most recent first.</summary>
    public List<ClipEntry> LoadAll()
    {
        using var cmd = Command("SELECT id, kind, content, hash, source, width, height, bytes, copied_at, copies, pinned FROM clips ORDER BY pinned DESC, copied_at DESC, id DESC");
        using var r = cmd.ExecuteReader();
        var list = new List<ClipEntry>();
        while (r.Read())
        {
            list.Add(new ClipEntry
            {
                Id = r.GetInt64(0),
                Kind = (ClipKind)r.GetInt32(1),
                Content = r.GetString(2),
                Hash = r.GetString(3),
                Source = r.GetString(4),
                Width = r.GetInt32(5),
                Height = r.GetInt32(6),
                ByteSize = r.GetInt64(7),
                CopiedAt = DateTimeOffset.FromUnixTimeMilliseconds(r.GetInt64(8)),
                CopyCount = r.GetInt32(9),
                Pinned = r.GetBoolean(10),
            });
        }
        return list;
    }

    /// <summary>
    /// Saves an entry. Content that is already in the history is moved to the top instead of duplicated;
    /// the returned entry then carries the existing id, pin state and copy count.
    /// </summary>
    public ClipEntry Save(ClipEntry e)
    {
        using var cmd = Command("""
            INSERT INTO clips (kind, content, hash, source, width, height, bytes, copied_at, copies, pinned)
            VALUES ($kind, $content, $hash, $source, $width, $height, $bytes, $at, 1, 0)
            ON CONFLICT (hash) DO UPDATE SET
                kind = excluded.kind, source = excluded.source, bytes = excluded.bytes,
                copied_at = excluded.copied_at, copies = copies + 1
            RETURNING id, copies, pinned
            """);
        cmd.Parameters.AddWithValue("$kind", (int)e.Kind);
        cmd.Parameters.AddWithValue("$content", e.Content);
        cmd.Parameters.AddWithValue("$hash", e.Hash);
        cmd.Parameters.AddWithValue("$source", e.Source);
        cmd.Parameters.AddWithValue("$width", e.Width);
        cmd.Parameters.AddWithValue("$height", e.Height);
        cmd.Parameters.AddWithValue("$bytes", e.ByteSize);
        cmd.Parameters.AddWithValue("$at", e.CopiedAt.ToUnixTimeMilliseconds());
        using var r = cmd.ExecuteReader();
        r.Read();
        e.Id = r.GetInt64(0);
        e.CopyCount = r.GetInt32(1);
        e.Pinned = r.GetBoolean(2);
        return e;
    }

    /// <summary>Puts a deleted entry back where it was. Its image has to be written again by the caller.</summary>
    public void Restore(ClipEntry e)
    {
        var (id, at, copies, pinned) = (e.Id, e.CopiedAt, e.CopyCount, e.Pinned);
        Save(e);
        using var cmd = Command("UPDATE clips SET id = $old, copied_at = $at, copies = $copies, pinned = $pinned WHERE id = $id");
        cmd.Parameters.AddWithValue("$old", id);
        cmd.Parameters.AddWithValue("$at", at.ToUnixTimeMilliseconds());
        cmd.Parameters.AddWithValue("$copies", copies);
        cmd.Parameters.AddWithValue("$pinned", pinned);
        cmd.Parameters.AddWithValue("$id", e.Id);
        cmd.ExecuteNonQuery();
        (e.Id, e.CopyCount, e.Pinned) = (id, copies, pinned);
    }

    /// <summary>
    /// Gives a text entry new text, in the same place. When another entry already has that text the two become one.
    /// The text of <paramref name="e"/> itself stays as it was. Load the entries again to get the new one.
    /// </summary>
    public void Edit(ClipEntry e, string text)
    {
        var kind = ContentClassifier.Classify(text);
        var hash = HashOf(kind, text);
        using var transaction = _db.BeginTransaction();
        using (var other = Command("DELETE FROM clips WHERE hash = $hash AND id <> $id RETURNING pinned"))
        {
            other.Parameters.AddWithValue("$hash", hash);
            other.Parameters.AddWithValue("$id", e.Id);
            if (other.ExecuteScalar() is 1L) SetPinned(e, true);
        }
        using (var cmd = Command("UPDATE clips SET kind = $kind, content = $content, hash = $hash, bytes = $bytes WHERE id = $id"))
        {
            cmd.Parameters.AddWithValue("$kind", (int)kind);
            cmd.Parameters.AddWithValue("$content", text);
            cmd.Parameters.AddWithValue("$hash", hash);
            cmd.Parameters.AddWithValue("$bytes", Encoding.UTF8.GetByteCount(text));
            cmd.Parameters.AddWithValue("$id", e.Id);
            cmd.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    /// <summary>Moves an entry to the top, for when it is pasted from the history.</summary>
    public void Touch(ClipEntry e)
    {
        e.CopiedAt = DateTimeOffset.Now;
        using var cmd = Command("UPDATE clips SET copied_at = $at WHERE id = $id");
        cmd.Parameters.AddWithValue("$at", e.CopiedAt.ToUnixTimeMilliseconds());
        cmd.Parameters.AddWithValue("$id", e.Id);
        cmd.ExecuteNonQuery();
    }

    public void SetPinned(ClipEntry e, bool pinned)
    {
        e.Pinned = pinned;
        using var cmd = Command("UPDATE clips SET pinned = $p WHERE id = $id");
        cmd.Parameters.AddWithValue("$p", pinned);
        cmd.Parameters.AddWithValue("$id", e.Id);
        cmd.ExecuteNonQuery();
    }

    public void Delete(ClipEntry e) => DeleteWhere("id = $v", e.Id);

    /// <summary>Removes everything that is not pinned.</summary>
    public int ClearUnpinned() => DeleteWhere("pinned = $v", 0);

    /// <summary>Keeps the newest <paramref name="max"/> unpinned entries. Returns how many were removed.</summary>
    public int Trim(int max) =>
        DeleteWhere("pinned = 0 AND id NOT IN (SELECT id FROM clips WHERE pinned = 0 ORDER BY copied_at DESC, id DESC LIMIT $v)", max);

    /// <summary>Removes unpinned entries last used before <paramref name="limit"/>. Returns how many were removed.</summary>
    public int TrimOlderThan(DateTimeOffset limit) => DeleteWhere("pinned = 0 AND copied_at < $v", limit.ToUnixTimeMilliseconds());

    public void Dispose() => _db.Dispose();

    private int DeleteWhere(string condition, long value)
    {
        using var cmd = Command($"DELETE FROM clips WHERE {condition} RETURNING kind, content");
        cmd.Parameters.AddWithValue("$v", value);
        var images = new List<string>();
        var count = 0;
        using (var r = cmd.ExecuteReader())
        {
            while (r.Read())
            {
                count++;
                if ((ClipKind)r.GetInt32(0) == ClipKind.Image) images.Add(r.GetString(1));
            }
        }
        foreach (var image in images)
        {
            try { File.Delete(Path.Combine(ImagesFolder, image)); }
            catch (IOException) { /* Still open for preview. RemoveOrphanImages cleans it up at next start. */ }
            catch (UnauthorizedAccessException) { }
        }
        return count;
    }

    /// <summary>Deletes image files that no entry refers to.</summary>
    public void RemoveOrphanImages()
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var cmd = Command("SELECT content FROM clips WHERE kind = $k"))
        {
            cmd.Parameters.AddWithValue("$k", (int)ClipKind.Image);
            using var r = cmd.ExecuteReader();
            while (r.Read()) used.Add(r.GetString(0));
        }
        foreach (var file in Directory.EnumerateFiles(ImagesFolder))
        {
            if (used.Contains(Path.GetFileName(file))) continue;
            try { File.Delete(file); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private SqliteCommand Command(string sql)
    {
        var cmd = _db.CreateCommand();
        cmd.CommandText = sql;
        return cmd;
    }

    private void Execute(string sql)
    {
        using var cmd = Command(sql);
        cmd.ExecuteNonQuery();
    }
}
