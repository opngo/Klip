using System.Text.Json;
using System.Text.RegularExpressions;

namespace Klip.Core;

/// <summary>Decides whether copied text is a color, a link, code, or plain text.</summary>
public static partial class ContentClassifier
{
    private const int SampleLength = 4000;
    private const int CodeThreshold = 3;

    public static ClipKind Classify(string text)
    {
        var trimmed = text.Trim();
        if (ColorValue.TryParse(trimmed, out _)) return ClipKind.Color;
        if (TryGetLink(trimmed, out _)) return ClipKind.Link;
        return LooksLikeCode(trimmed) ? ClipKind.Code : ClipKind.Text;
    }

    public static bool TryGetLink(string text, out Uri uri)
    {
        uri = null!;
        text = text.Trim();
        if (text.Length is < 5 or > 8000 || text.Any(char.IsWhiteSpace)) return false;
        if (text.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) text = "https://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var parsed)) return false;
        if (parsed.Scheme is not ("http" or "https" or "mailto" or "ftp")) return false;
        uri = parsed;
        return true;
    }

    public static bool LooksLikeCode(string text)
    {
        var sample = text.Length > SampleLength ? text[..SampleLength] : text;
        if (sample.Length < 8) return false;
        if (sample.StartsWith("#!", StringComparison.Ordinal) || sample.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase)) return true;
        if (LanguageDetector.DetectWithScore(text).Score >= LanguageDetector.Certain) return true;

        var score = 0;
        if (Declaration().IsMatch(sample)) score += 2;
        if (ImportLine().IsMatch(sample)) score += 2;
        if (Sql().IsMatch(sample)) score += 3;
        if (ClosingTag().IsMatch(sample)) score += 3;
        if (Assignment().IsMatch(sample)) score += 1;
        if (CallStatement().IsMatch(sample)) score += 1;
        if (Operators().IsMatch(sample)) score += 1;
        if (CommentLine().IsMatch(sample)) score += 1;

        var lines = sample.Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0).ToArray();
        var terminated = lines.Count(l => l[^1] is ';' or '{' or '}');
        if (terminated > 0) score += 1;
        if (lines.Length >= 2 && terminated * 2 >= lines.Length) score += 2;
        if (lines.Length >= 3 && lines.Count(l => l[0] is ' ' or '\t') * 3 >= lines.Length && lines.Any(l => l[^1] is ':' or '{' or '(')) score += 1;
        return score >= CodeThreshold;
    }

    /// <summary>First non-empty line, whitespace collapsed, for the list.</summary>
    /// <param name="lines">How many lines to take. Blank ones are skipped.</param>
    public static string Title(string text, int lines = 1)
    {
        var title = "";
        foreach (var range in text.AsSpan().Split('\n'))
        {
            var line = text.AsSpan()[range].Trim();
            if (line.IsEmpty) continue;
            if (line.Length > 300) line = line[..300];
            title += (title.Length > 0 ? "\n" : "") + Spaces().Replace(line.ToString(), " ");
            if (--lines <= 0) return title;
        }
        return title.Length > 0 ? title : "(blank)";
    }

    public static int CountWords(string text)
    {
        var count = 0;
        var inWord = false;
        foreach (var c in text)
        {
            var space = char.IsWhiteSpace(c);
            if (!space && !inWord) count++;
            inWord = !space;
        }
        return count;
    }

    /// <summary>True for a JSON object or list with something in it.</summary>
    public static bool IsJson(string text)
    {
        if (text.Length is < 2 or > 200_000) return false;
        if (!(text[0] == '{' && text[^1] == '}') && !(text[0] == '[' && text[^1] == ']')) return false;
        try
        {
            using var doc = JsonDocument.Parse(text);
            // "[1]" or "{}" is as likely prose as code. Require some structure.
            return doc.RootElement.ValueKind == JsonValueKind.Object
                ? doc.RootElement.EnumerateObject().Any()
                : doc.RootElement.GetArrayLength() > 1;
        }
        catch (JsonException) { return false; }
    }

    private const RegexOptions Multi = RegexOptions.Multiline | RegexOptions.CultureInvariant;

    [GeneratedRegex(@"^\s*(?:export\s+|public\s+|private\s+|protected\s+|internal\s+|static\s+|async\s+|abstract\s+|sealed\s+|pub\s+)*(?:(?:function|def|class|struct|interface|enum|namespace|fn|func|trait|impl)\s+\w+\s*[\(\{:<]|(?:const|let|var|val)\s+[\w\{\[][^=\n]*=|(?:void|int|string|bool|float|double|char|long|auto)\s+\w+\s*[=\(;])", Multi)]
    private static partial Regex Declaration();

    [GeneratedRegex(@"^\s*(?:#include\s*[<""]|using\s+[\w.]+;|import\s+[\w{*][^\n]*(?:from\s+['""]|;$)|from\s+[\w.]+\s+import\s|import\s+[\w.]+$|package\s+[\w.]+;?$|require\s*\(['""])", Multi)]
    private static partial Regex ImportLine();

    [GeneratedRegex(@"^\s*(?:SELECT\b[\s\S]+?\bFROM\b|INSERT\s+INTO\b|UPDATE\s+\S+\s+SET\b|DELETE\s+FROM\b|CREATE\s+(?:TABLE|INDEX|VIEW)\b|ALTER\s+TABLE\b)", Multi)]
    private static partial Regex Sql();

    [GeneratedRegex(@"<([A-Za-z][\w:.-]*)(?:\s[^<>]*)?>[\s\S]*</\1>|<[A-Za-z][\w:.-]*\s+[\w:.-]+=""[^""]*""[^<>]*/>")]
    private static partial Regex ClosingTag();

    [GeneratedRegex(@"^\s*[$\w.\[\]]+\s*[+\-*/]?=\s*\S", Multi)]
    private static partial Regex Assignment();

    [GeneratedRegex(@"\w+\([^()\n]*\)\s*[;{:]\s*$|\w+\.\w+\([^()\n]*\)", Multi)]
    private static partial Regex CallStatement();

    [GeneratedRegex(@"=>|===|!==|&&|\|\||->|::|:=")]
    private static partial Regex Operators();

    [GeneratedRegex(@"^\s*(?://|/\*|<!--|--\s)", Multi)]
    private static partial Regex CommentLine();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
