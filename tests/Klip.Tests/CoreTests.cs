using Klip.Core;
using Xunit;

namespace Klip.Tests;

public class ClassifierTests
{
    [Theory]
    [InlineData("hello world", ClipKind.Text)]
    [InlineData("iwr -useb https://raw.githubusercontent.com/spicetify/cli/main/install.ps1 | iex", ClipKind.Code)]
    [InlineData("Meeting at 3; bring the {draft} notes.", ClipKind.Text)]
    [InlineData("Dear Sam,\n\nThanks for the update (it was great).\nLet's talk tomorrow.\n\nRegards", ClipKind.Text)]
    [InlineData("- milk\n- eggs\n- bread", ClipKind.Text)]
    [InlineData("Select the file from the list", ClipKind.Text)]
    [InlineData("https://github.com/ghost1372/DevWinUI", ClipKind.Link)]
    [InlineData("  www.example.com/a?b=c ", ClipKind.Link)]
    [InlineData("https://example.com and more", ClipKind.Text)]
    [InlineData("C:\\Users\\me\\file.txt", ClipKind.Text)]
    [InlineData("#FEB453", ClipKind.Color)]
    [InlineData("#fff", ClipKind.Color)]
    [InlineData("rgba(10, 20, 30, 0.5)", ClipKind.Color)]
    [InlineData("hsl(34 99% 66%)", ClipKind.Color)]
    [InlineData("#12345", ClipKind.Text)]
    [InlineData("rgb(300, 0, 0)", ClipKind.Text)]
    [InlineData("public static int Add(int a, int b)\n{\n    return a + b;\n}", ClipKind.Code)]
    [InlineData("const x = items.map(i => i.id);", ClipKind.Code)]
    [InlineData("def main():\n    print('hi')\n    return 0", ClipKind.Code)]
    [InlineData("SELECT id, name FROM users WHERE id = 1", ClipKind.Code)]
    [InlineData("{\"a\": 1, \"b\": [1, 2]}", ClipKind.Code)]
    [InlineData("<div class=\"x\"><span>hi</span></div>", ClipKind.Code)]
    [InlineData("#!/bin/bash\necho hi", ClipKind.Code)]
    public void Classifies(string text, ClipKind expected) => Assert.Equal(expected, ContentClassifier.Classify(text));

    [Fact]
    public void ReferenceScreenshotNumbers()
    {
        const string text = "iwr -useb https://raw.githubusercontent.com/spicetify/cli/main/install.ps1 | iex";
        Assert.Equal(80, text.Length);
        Assert.Equal(5, ContentClassifier.CountWords(text));
    }

    [Fact]
    public void LongInputIsFast()
    {
        var text = string.Concat(Enumerable.Repeat("<a b(c a.b(c = {( ", 200_000));
        var sw = System.Diagnostics.Stopwatch.StartNew();
        ContentClassifier.Classify(text);
        Assert.True(sw.ElapsedMilliseconds < 1500, $"{sw.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void TitleSkipsBlankLinesAndCollapsesSpaces() =>
        Assert.Equal("a b c", ContentClassifier.Title("\r\n\n   a \t b   c  \r\nnext"));

    [Theory]
    [InlineData("#FEB453", "#FEB453", "rgb(254, 180, 83)", "hsl(34, 99%, 66%)")]
    [InlineData("#f00", "#FF0000", "rgb(255, 0, 0)", "hsl(0, 100%, 50%)")]
    [InlineData("hsl(240, 100%, 50%)", "#0000FF", "rgb(0, 0, 255)", "hsl(240, 100%, 50%)")]
    [InlineData("#00000080", "#00000080", "rgba(0, 0, 0, 0.5)", "hsl(0, 0%, 0%)")]
    public void ConvertsColors(string input, string hex, string rgb, string hsl)
    {
        Assert.True(ColorValue.TryParse(input, out var c));
        Assert.Equal((hex, rgb, hsl), (c.ToHex(), c.ToRgb(), c.ToHsl()));
    }
}

public class DetailsTests
{
    [Fact]
    public void FileTitles()
    {
        Assert.Equal("Report.PDF", ClipDetails.Title(File(@"C:\docs\Report.PDF")));
        Assert.Equal("2 files", ClipDetails.Title(File("C:\\a.txt\nC:\\b.txt")));
        Assert.Equal("C:", ClipDetails.Title(File(@"C:\")));
    }

    [Fact]
    public void EachTypeHasItsOwnLook()
    {
        string[] files = [@"C:\a.pdf", @"C:\a.docx", @"C:\a.xlsx", @"C:\a.pptx", @"C:\a.zip", @"C:\a.mp3", @"C:\a.mp4", @"C:\a.exe", @"C:\a.ttf", @"C:\folder", @"C:\a.unknown", "C:\\a\nC:\\b"];
        var looks = files.Select(f => EntryLook.For(File(f)))
            .Concat(new[] { ClipKind.Text, ClipKind.Code, ClipKind.Link, ClipKind.Image }.Select(k => EntryLook.For(new ClipEntry { Kind = k })))
            .ToList();
        Assert.Equal(looks.Count, looks.Distinct().Count());
        Assert.Equal(EntryLook.For(File(@"C:\a.pdf")), EntryLook.For(File(@"C:\Report.v2.PDF")));
        Assert.Equal(EntryLook.For(new ClipEntry { Kind = ClipKind.Image }), EntryLook.For(File(@"C:\photo.JPG")));
        Assert.Equal(0xFEB453u, EntryLook.For(new ClipEntry { Kind = ClipKind.Color, Content = "#FEB453" }).Rgb);
    }

    [Fact]
    public void SizesGrowInOrder()
    {
        var rows = Enum.GetValues<RowSize>().Select(s => Layouts.Row(s, details: false).Height).ToList();
        Assert.Equal(rows.Order(), rows);
        Assert.True(Layouts.Row(RowSize.Compact, details: true).Height > rows[0]);
        foreach (var size in Enum.GetValues<PopupSize>())
            Assert.True(Layouts.Popup(size, preview: false).Width < Layouts.Popup(size, preview: true).Width);
    }

    private static ClipEntry File(string paths) => new() { Kind = ClipKind.File, Content = paths };

    [Theory]
    [InlineData(12, "12 B")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(5 * 1024 * 1024, "5 MB")]
    public void Bytes(long bytes, string expected) => Assert.Equal(expected, ClipDetails.FormatBytes(bytes));
}

public sealed class StoreTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("klip").FullName;
    private HistoryStore _store;

    public StoreTests() => _store = new HistoryStore(_folder);

    public void Dispose()
    {
        _store.Dispose();
        Directory.Delete(_folder, true);
    }

    private ClipEntry Add(string text, int minute, ClipKind kind = ClipKind.Text) => _store.Save(new ClipEntry
    {
        Kind = kind,
        Content = text,
        Hash = HistoryStore.HashOf(kind, text),
        CopiedAt = DateTimeOffset.UnixEpoch.AddMinutes(minute),
    });

    private string[] Contents() => [.. _store.LoadAll().Select(e => e.Content)];

    [Fact]
    public void DuplicateMovesToTopAndKeepsPin()
    {
        var a = Add("a", 1);
        Add("b", 2);
        _store.SetPinned(a, true);
        _store.SetPinned(a, false);
        var again = Add("a", 3);
        Assert.Equal(a.Id, again.Id);
        Assert.Equal(2, again.CopyCount);
        Assert.Equal(["a", "b"], Contents());
    }

    [Fact]
    public void TrimKeepsNewestAndPinned()
    {
        var first = Add("0", 0);
        _store.SetPinned(first, true);
        for (var i = 1; i <= 5; i++) Add(i.ToString(), i);
        Assert.Equal(3, _store.Trim(2));
        Assert.Equal(["0", "5", "4"], Contents());
    }

    [Fact]
    public void DeletingImagesRemovesFiles()
    {
        File.WriteAllText(Path.Combine(_store.ImagesFolder, "x.png"), "x");
        File.WriteAllText(Path.Combine(_store.ImagesFolder, "orphan.png"), "x");
        var e = Add("x.png", 1, ClipKind.Image);
        _store.RemoveOrphanImages();
        Assert.Equal(["x.png"], Directory.GetFiles(_store.ImagesFolder).Select(Path.GetFileName));
        _store.Delete(e);
        Assert.Empty(Directory.GetFiles(_store.ImagesFolder));
    }

    [Fact]
    public void UndoPutsAnEntryBackWhereItWas()
    {
        Add("a", 1);
        var b = Add("b", 2);
        Add("b", 2);
        Add("c", 3);
        b = _store.LoadAll().Single(e => e.Content == "b");
        _store.Delete(b);
        Assert.Equal(["c", "a"], Contents());
        _store.Restore(b);
        Assert.Equal(["c", "b", "a"], Contents());
        var back = _store.LoadAll()[1];
        Assert.Equal((b.Id, 2, false), (back.Id, back.CopyCount, back.Pinned));
    }

    [Fact]
    public void UpdateSortsOldTextAgainOnce()
    {
        var code = Add("npm install --save-dev typescript", 1);
        Add("plain words", 2);
        _store.Dispose();
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Path.Combine(_folder, "klip.db")};Pooling=False"))
        {
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "PRAGMA user_version = 0"; // As written by 1.1.0
            cmd.ExecuteNonQuery();
        }
        _store = new HistoryStore(_folder);
        Assert.Equal([ClipKind.Text, ClipKind.Code], _store.LoadAll().Select(e => e.Kind));
        Assert.Equal(code.Id, _store.LoadAll()[1].Id);
    }

    [Fact]
    public void SurvivesRestart()
    {
        var a = Add("it's \"quoted\" ✓ 🎉\r\nline", 1, ClipKind.Code);
        _store.SetPinned(a, true);
        _store.Dispose();
        _store = new HistoryStore(_folder);
        var e = Assert.Single(_store.LoadAll());
        Assert.Equal((a.Content, ClipKind.Code, true), (e.Content, e.Kind, e.Pinned));
        Assert.Equal(0, _store.ClearUnpinned());
    }

    [Fact]
    public void SettingsRoundTripAndTolerateCorruption()
    {
        var file = Path.Combine(_folder, "settings.json");
        new AppSettings { MaxItems = 1000, WebsiteIcons = false }.Save(file);
        Assert.Equal((1000, false), (AppSettings.Load(file).MaxItems, AppSettings.Load(file).WebsiteIcons));
        File.WriteAllText(file, "{ nope");
        Assert.Equal(500, AppSettings.Load(file).MaxItems);
    }

    [Theory]
    [InlineData("""{"Tint":"Off","LargeIcons":true}""", RowEffect.Icon, TintStrength.Normal)]
    [InlineData("""{"Tint":"Off","LargeIcons":false}""", RowEffect.None, TintStrength.Normal)]
    [InlineData("""{"Tint":"Strong","LargeIcons":false}""", RowEffect.Gradient, TintStrength.Strong)]
    [InlineData("""{"Tint":"Subtle","LargeIcons":true}""", RowEffect.GradientAndIcon, TintStrength.Subtle)]
    [InlineData("""{"Tint":"Subtle","Effect":"Icon"}""", RowEffect.Icon, TintStrength.Subtle)]
    public void OldEffectSettingsAreTakenOver(string json, RowEffect effect, TintStrength tint)
    {
        var file = Path.Combine(_folder, "settings.json");
        File.WriteAllText(file, json);
        var s = AppSettings.Load(file);
        Assert.Equal((effect, tint), (s.Effect, s.Tint));
        s.Save(file);
        Assert.DoesNotContain("LargeIcons", File.ReadAllText(file));
        Assert.Equal(effect, AppSettings.Load(file).Effect);
    }

    [Theory]
    [InlineData("abcdef", "bcdaef", "a")] // Unpinned: only the row that moves is touched.
    [InlineData("abcdef", "eabcdf", "e")] // Pinned
    [InlineData("abc", "xabc", "")]
    [InlineData("abcd", "ad", "bc")]
    [InlineData("abcd", "dcba", null)]
    [InlineData("", "ab", "")]
    [InlineData("abc", "", "abc")]
    public void RowsMoveWithoutTouchingTheOthers(string before, string after, string? removed)
    {
        var pool = "abcdefx".ToDictionary(c => c, c => c.ToString());
        var rows = before.Select(c => pool[c]).ToList();
        var gone = new List<string>();
        RowList.Sync(rows, after.Select(c => pool[c]).ToList(), gone.Add);
        Assert.Equal(after, string.Concat(rows));
        if (removed is not null) Assert.Equal(removed, string.Concat(gone.Order()));
    }

    [Fact]
    public void BrightGradientsAreTonedDownOnDark()
    {
        Assert.Equal(0xFFFF00u, EntryLook.GradientColor(0xFFFF00, 0, EffectColor.ByType, dark: false));
        Assert.True(EntryLook.GradientColor(0xFFFF00, 0, EffectColor.ByType, dark: true) < 0xC0C000);
        Assert.Equal(0x0067C0u, EntryLook.GradientColor(0xFFFF00, 0x0067C0, EffectColor.Accent, dark: true));
    }

    [Fact]
    public void SettingsFromTheFirstVersionKeepWorking()
    {
        var file = Path.Combine(_folder, "settings.json");
        File.WriteAllText(file, """{ "HotkeyKey": 66, "HotkeyModifiers": 3, "MaxItems": 250, "WebsiteIcons": false }""");
        var s = AppSettings.Load(file);
        Assert.Equal((66, 3, 250, false), (s.HotkeyKey, s.HotkeyModifiers, s.MaxItems, s.WebsiteIcons));
        Assert.Equal((BackdropStyle.Acrylic, PopupSize.Small, true), (s.Backdrop, s.PopupSize, s.WinV));
        s.Backdrop = BackdropStyle.MicaAlt;
        s.Save(file);
        Assert.Contains("MicaAlt", File.ReadAllText(file));
        Assert.Equal(BackdropStyle.MicaAlt, AppSettings.Load(file).Backdrop);
    }

    [Fact]
    public void DarkAndLightAcrylicDecideTheTheme()
    {
        Assert.Equal(AppTheme.Dark, new AppSettings { Backdrop = BackdropStyle.AcrylicDark, Theme = AppTheme.Light }.EffectiveTheme);
        Assert.Equal(AppTheme.Light, new AppSettings { Backdrop = BackdropStyle.AcrylicLight, Theme = AppTheme.Dark }.EffectiveTheme);
        Assert.Equal(AppTheme.Dark, new AppSettings { Backdrop = BackdropStyle.Mica, Theme = AppTheme.Dark }.EffectiveTheme);
    }
}

public sealed class DataLocationTests : IDisposable
{
    private readonly string _app = Directory.CreateTempSubdirectory("klip-app").FullName;

    public void Dispose() => Directory.Delete(_app, recursive: true);

    [Fact]
    public void InstalledKlipUsesLocalAppData()
    {
        Assert.Equal(Path.Combine("local", "Klip"), DataLocation.Find(_app, "local"));
        Assert.Empty(Directory.GetFileSystemEntries(_app));
    }

    [Fact]
    public void PortableKlipKeepsDataNextToItself()
    {
        File.WriteAllText(Path.Combine(_app, DataLocation.PortableMarker), "");
        var data = Path.Combine(_app, "Data");
        Assert.Equal(data, DataLocation.Find(_app, "local"));
        Assert.Empty(Directory.GetFileSystemEntries(data)); // The write test leaves nothing behind.
    }

    [Fact]
    public void PortableKlipFallsBackWhenItsFolderIsNotWritable()
    {
        File.WriteAllText(Path.Combine(_app, DataLocation.PortableMarker), "");
        File.WriteAllText(Path.Combine(_app, "Data"), ""); // A file in the way, so the folder cannot be made.
        Assert.Equal(Path.Combine("local", "Klip"), DataLocation.Find(_app, "local"));
    }
}
