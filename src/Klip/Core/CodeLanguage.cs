using System.Text.RegularExpressions;

namespace Klip.Core;

public enum CodeLanguage
{
    None, CSharp, C, Cpp, Java, Kotlin, Swift, Go, Rust, JavaScript, TypeScript, Python, Ruby, Php, Lua,
    Sql, Shell, PowerShell, Batch, Html, Xml, Xaml, Css, Json, Yaml, Ini, Markdown, Diff,
}

/// <summary>Works out which language a snippet is written in.</summary>
public static partial class LanguageDetector
{
    /// <summary>Score from which a snippet counts as code without any other sign.</summary>
    public const int Certain = 4;
    private const int SampleLength = 6000;

    public static string Name(CodeLanguage language) => language switch
    {
        CodeLanguage.CSharp => "C#",
        CodeLanguage.Cpp => "C++",
        CodeLanguage.Php or CodeLanguage.Sql or CodeLanguage.Html or CodeLanguage.Xml or CodeLanguage.Xaml or CodeLanguage.Css
            or CodeLanguage.Json or CodeLanguage.Yaml or CodeLanguage.Ini => language.ToString().ToUpperInvariant(),
        CodeLanguage.None => "Unknown",
        _ => language.ToString(),
    };

    public static CodeLanguage FromExtension(string extension) => extension.TrimStart('.').ToLowerInvariant() switch
    {
        "cs" or "csx" => CodeLanguage.CSharp,
        "c" or "h" => CodeLanguage.C,
        "cpp" or "cc" or "cxx" or "hpp" or "hxx" => CodeLanguage.Cpp,
        "java" => CodeLanguage.Java,
        "kt" or "kts" => CodeLanguage.Kotlin,
        "swift" => CodeLanguage.Swift,
        "go" => CodeLanguage.Go,
        "rs" => CodeLanguage.Rust,
        "js" or "jsx" or "mjs" or "cjs" => CodeLanguage.JavaScript,
        "ts" or "tsx" => CodeLanguage.TypeScript,
        "py" => CodeLanguage.Python,
        "rb" => CodeLanguage.Ruby,
        "php" => CodeLanguage.Php,
        "lua" => CodeLanguage.Lua,
        "sql" => CodeLanguage.Sql,
        "sh" or "bash" or "zsh" => CodeLanguage.Shell,
        "ps1" or "psm1" or "psd1" => CodeLanguage.PowerShell,
        "bat" or "cmd" => CodeLanguage.Batch,
        "html" or "htm" or "vue" or "svelte" => CodeLanguage.Html,
        "xaml" or "axaml" => CodeLanguage.Xaml,
        "xml" or "csproj" or "props" or "targets" or "slnx" or "svg" or "resw" or "resx" or "config" or "manifest" => CodeLanguage.Xml,
        "css" or "scss" or "less" => CodeLanguage.Css,
        "json" or "jsonc" => CodeLanguage.Json,
        "yaml" or "yml" => CodeLanguage.Yaml,
        "ini" or "toml" or "editorconfig" or "reg" or "gitconfig" => CodeLanguage.Ini,
        "md" => CodeLanguage.Markdown,
        "diff" or "patch" => CodeLanguage.Diff,
        _ => CodeLanguage.None,
    };

    public static CodeLanguage Detect(string text) => DetectWithScore(text).Language;

    /// <summary>Adds up the signs of each language and returns the one with the most.</summary>
    public static (CodeLanguage Language, int Score) DetectWithScore(string text)
    {
        text = text.Trim().ReplaceLineEndings("\n");
        if (text.Length < 6) return (CodeLanguage.None, 0);
        if (ContentClassifier.IsJson(text)) return (CodeLanguage.Json, 10);
        var sample = text.Length > SampleLength ? text[..SampleLength] : text;
        if (Shebang().Match(sample) is { Success: true } shebang)
        {
            var name = shebang.Groups[1].Value;
            return (name.StartsWith("python", StringComparison.Ordinal) ? CodeLanguage.Python : name is "node" or "deno" or "bun" ? CodeLanguage.JavaScript
                : name == "ruby" ? CodeLanguage.Ruby : name == "pwsh" ? CodeLanguage.PowerShell : name == "php" ? CodeLanguage.Php : CodeLanguage.Shell, 10);
        }
        if (sample.StartsWith("<?php", StringComparison.OrdinalIgnoreCase)) return (CodeLanguage.Php, 10);
        if (Markup().IsMatch(sample))
        {
            if (XamlSign().IsMatch(sample)) return (CodeLanguage.Xaml, 8);
            if (HtmlSign().IsMatch(sample) && !sample.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase)) return (CodeLanguage.Html, 8);
            return (CodeLanguage.Xml, sample.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase) ? 10 : 5);
        }

        var best = (Language: CodeLanguage.None, Score: 0);
        foreach (var group in Signs.GroupBy(s => s.Language))
        {
            var score = group.Where(s => IsMatch(s.Pattern, sample)).Sum(s => s.Weight);
            if (score > best.Score) best = (group.Key, score);
        }
        return best.Score >= 2 ? best : (CodeLanguage.None, 0);
    }

    private static bool IsMatch(Regex pattern, string text)
    {
        try { return pattern.IsMatch(text); }
        catch (RegexMatchTimeoutException) { return false; } // Odd text. A wrong guess is better than a long wait.
    }

    private sealed record Sign(CodeLanguage Language, int Weight, Regex Pattern);

    private static Sign S(CodeLanguage language, int weight, string pattern, bool ignoreCase = false) =>
        new(language, weight, new Regex(pattern, RegexOptions.Multiline | RegexOptions.CultureInvariant | (ignoreCase ? RegexOptions.IgnoreCase : 0), TimeSpan.FromMilliseconds(50)));

    // On a tie the first language wins, so a superset comes after its base.
    private static readonly Sign[] Signs =
    [
        S(CodeLanguage.CSharp, 4, @"^\s*using\s+(?:static\s+)?[A-Z][\w.]*;"),
        S(CodeLanguage.CSharp, 3, @"^\s*namespace\s+[A-Z][\w.]*\s*[;{]?\s*$"),
        S(CodeLanguage.CSharp, 3, @"\{\s*get;|Console\.(?:Write|Read)|\bstring\.\w+\(|\bforeach\s*\(|\bvar\s+\w+\s*=\s*new\b"),
        S(CodeLanguage.CSharp, 2, @"^\s*(?:\[\w+.*\]\s*)?(?:public|private|protected|internal)\s+(?:(?:static|async|override|virtual|sealed|partial|readonly|abstract|record|const)\s+)*(?:class|record|struct|interface|enum|void|string|int|bool|var|Task|[A-Z]\w*(?:<[^>]+>)?\??)\s+\w+"),
        S(CodeLanguage.CSharp, 1, @"\bvar\s+\w+\s*=|=>\s|\bnew\(\)|\?\?=?|\bawait\b|\$"""),

        S(CodeLanguage.Java, 4, @"^\s*import\s+(?:static\s+)?(?:java|javax|org|com|android)\.[\w.*]+;"),
        S(CodeLanguage.Java, 4, @"System\.out\.print|public\s+static\s+void\s+main\s*\(\s*String"),
        S(CodeLanguage.Java, 3, @"^\s*package\s+[a-z][\w.]*;|@Override\b"),
        S(CodeLanguage.Java, 2, @"^\s*(?:public|private|protected)\s+(?:(?:static|final|abstract)\s+)*(?:class|interface|void|String|int|boolean)\s+\w+.*(?:\{|;)\s*$"),
        S(CodeLanguage.Java, 1, @"\bextends\b|\bimplements\b|\bfinal\s+\w+|\bString\s+\w+"),

        S(CodeLanguage.Kotlin, 4, @"^\s*(?:(?:private|override|suspend|public|internal)\s+)*fun\s+(?:\w+\.)?\w+\s*\("),
        S(CodeLanguage.Kotlin, 2, @"\bdata\s+class\b|\bval\s+\w+\s*(?::\s*\w+[?<]?.*)?=|\bprintln\(|\bcompanion\s+object\b"),

        S(CodeLanguage.Swift, 4, @"^\s*import\s+(?:SwiftUI|UIKit|Foundation|Combine)\s*$|\bguard\s+let\b|\bif\s+let\s+\w+\s*="),
        S(CodeLanguage.Swift, 3, @"^\s*(?:(?:private|public|static|override)\s+)*func\s+\w+\s*(?:<[^>]+>)?\([^)]*\)\s*(?:->\s*[\w\[\]?]+\s*)?\{"),
        S(CodeLanguage.Swift, 2, @"@(?:State|Published|main|objc|Binding)\b|\bvar\s+body\s*:|\blet\s+\w+\s*(?::\s*[A-Z]\w*)?\s*=\s*[^;]*$"),

        S(CodeLanguage.Go, 4, @"^\s*package\s+\w+\s*$|^\s*func\s+(?:\(\w+\s+\*?\w+\)\s*)?\w+\([^)]*\)\s*(?:\([^)]*\)|[\w*\[\].]+)?\s*\{"),
        S(CodeLanguage.Go, 3, @":=|\bfmt\.\w+\(|\bif\s+err\s*!=\s*nil\b|\bchan\s+\w+|\bdefer\s"),

        S(CodeLanguage.Rust, 4, @"^\s*(?:pub(?:\([^)]*\))?\s+)?(?:async\s+)?fn\s+\w+|\blet\s+mut\s|\bprintln!\(|^\s*use\s+(?:std|crate|super)::"),
        S(CodeLanguage.Rust, 3, @"^\s*impl(?:<[^>]+>)?\s+\w+|#\[derive\(|&(?:mut\s|str\b)|\bmatch\s+\w+.*\{|\.unwrap\(\)"),

        S(CodeLanguage.Cpp, 4, @"^\s*#include\s*<(?:iostream|vector|string|map|memory|algorithm|functional|thread|utility)>|\bstd::\w+|^\s*template\s*<"),
        S(CodeLanguage.Cpp, 2, @"\bcout\s*<<|\bnullptr\b|^\s*class\s+\w+\s*(?::\s*public\s+\w+\s*)?\{?\s*$|\w+::\w+\(|\bconstexpr\b"),

        S(CodeLanguage.C, 4, @"^\s*#include\s*[<""][\w./]+\.h[>""]"),
        S(CodeLanguage.C, 3, @"\bprintf\s*\(|\bmalloc\s*\(|^\s*#define\s+\w+|\btypedef\s+struct\b|\bint\s+main\s*\("),
        S(CodeLanguage.C, 1, @"^\s*(?:int|char|void|float|double|unsigned|struct\s+\w+)\s+\*?\w+\s*[=;(\[]"),

        S(CodeLanguage.TypeScript, 6, @"^\s*(?:export\s+)?(?:interface|type)\s+\w+(?:<[^>]+>)?\s*(?:=\s*(?!=)|(?:extends\s+[\w<>, ]+)?\{)|^\s*import\s+type\s"),
        S(CodeLanguage.TypeScript, 4, @"\b(?:const|let|var)\s+\w+\s*:\s*(?:string|number|boolean|any|[A-Z]\w*)(?:\[\]|<[^>]+>)?\s*=|\)\s*:\s*(?:string|number|boolean|void|Promise<.+>)\s*(?:=>|\{)"),
        S(CodeLanguage.TypeScript, 2, @"\(\s*(?:\w+\s*\??:\s*(?:string|number|boolean|any|[A-Z]\w*)(?:\[\])?\s*,?\s*)+\)|\bas\s+(?:const|string|number|any)\b|\benum\s+\w+\s*\{"),
        S(CodeLanguage.TypeScript, 3, @"\b(?:const|let)\s+\w+\s*=.*;?\s*$(?=[\s\S]*:\s*(?:string|number|boolean)\b)"),

        S(CodeLanguage.JavaScript, 4, @"\bconsole\.(?:log|error|warn)\(|\bdocument\.\w+|\brequire\(['""]|\bmodule\.exports\b|\bwindow\.\w+"),
        S(CodeLanguage.JavaScript, 3, @"^\s*import\s+(?:[\w*{][^;\n]*\s+from\s+)?['""][^'""]+['""];?\s*$|^\s*export\s+(?:default|const|function|class)\b"),
        S(CodeLanguage.JavaScript, 3, @"^\s*(?:async\s+)?function\s*\*?\s*\w*\s*\(|\b(?:const|let)\s+(?:\w+|\{[^}]*\}|\[[^\]]*\])\s*=(?!=)"),
        S(CodeLanguage.JavaScript, 2, @"===|!==|\)\s*=>\s*[\{\(\w]|\buse(?:State|Effect|Ref)\(|\bnew\s+Promise\b"),

        S(CodeLanguage.Python, 4, @"^\s*(?:async\s+)?def\s+\w+\s*\([^)]*\)\s*(?:->\s*[^:]+)?:\s*(?:#.*)?$|^\s*from\s+[\w.]+\s+import\s+[\w*(]|^if\s+__name__\s*=="),
        S(CodeLanguage.Python, 3, @"^\s*import\s+\w+(?:\.\w+)*(?:\s+as\s+\w+)?\s*$|^\s*class\s+\w+(?:\([^)]*\))?:\s*$|^\s*elif\s.*:\s*$|\bself\.\w+"),
        S(CodeLanguage.Python, 2, @"^\s*(?:for\s+\w+(?:\s*,\s*\w+)*\s+in\s.+|while\s.+|if\s.+|else|try|except.*|with\s.+):\s*$|\bprint\(|\bNone\b|\bTrue\b|\bFalse\b"),

        S(CodeLanguage.Ruby, 4, @"^\s*require(?:_relative)?\s+['""]|^\s*def\s+\w+[?!]?(?:\([^)]*\))?\s*$|\bdo\s*\|[^|]+\|"),
        S(CodeLanguage.Ruby, 2, @"^\s*end\s*$|\bputs\s|\battr_\w+\s+:|\.each\b"),

        S(CodeLanguage.Php, 4, @"\$\w+\s*->\s*\w+|\becho\s+[""'$]|^\s*use\s+[A-Z]\w*(?:\\\w+)+;"),
        S(CodeLanguage.Php, 2, @"^\s*\$\w+\s*=\s*.+;\s*$"),

        S(CodeLanguage.Lua, 4, @"^\s*local\s+(?:function\s+)?\w+(?:\s*=|\s*\()|\bthen\s*$[\s\S]*^\s*end\b"),
        S(CodeLanguage.Lua, 2, @"\.\.\s*[""'\w]|\bnil\b|~="),

        S(CodeLanguage.Sql, 5, @"^\s*SELECT\b[\s\S]+?\bFROM\b"),
        // In small letters it could be an English sentence, so it needs a list, a star or a condition.
        S(CodeLanguage.Sql, 5, @"^\s*select\s+(?:\*|[\w.]+(?:\s*,\s*[\w.]+)+|[\w.]+\s+from\s+\w+\s+where\s)[\s\S]*?(?:\bfrom\b|=)", true),
        S(CodeLanguage.Sql, 5, @"^\s*(?:INSERT\s+INTO\b|UPDATE\s+\S+\s+SET\b|DELETE\s+FROM\b\s+\w+\s*(?:WHERE|;|$)|CREATE\s+(?:OR\s+REPLACE\s+)?(?:TABLE|INDEX|VIEW|PROCEDURE)\b|ALTER\s+TABLE\b|WITH\s+\w+\s+AS\s*\()", true),

        S(CodeLanguage.PowerShell, 5, @"\b(?:Get|Set|New|Remove|Write|Start|Stop|Invoke|Import|Export|Add|Test|Out|Select|Where|ForEach|ConvertTo|ConvertFrom|Install|Join|Split)-[A-Z]\w+"),
        S(CodeLanguage.PowerShell, 3, @"^\s*param\s*\(|\$env:\w+|\s-(?:eq|ne|match|like|notlike|and|or|not)\s|\[(?:string|int|switch|bool)\]\s*\$|\$_\b"),
        S(CodeLanguage.PowerShell, 4, @"\biwr\s+-useb\b|\|\s*iex\b"),

        S(CodeLanguage.Shell, 5, @"^\s*(?:\$\s+)?(?:sudo\s+)?(?:git\s+(?:clone|commit|push|pull|checkout|switch|add|status|merge|rebase|log|diff|init|branch|stash|fetch|reset|remote|config|tag)\b|(?:npm|pnpm|yarn|bun)\s+(?:install|i|run|add|init|create|start|test|ci|remove|dev|build)\b|(?:npx|uvx|bunx)\s+\S|pip3?\s+install\b|uv\s+(?:pip|add|run|sync|init)\b|docker\s+(?:run|build|compose|ps|pull|push|exec|images|logs)\b|kubectl\s+(?:get|apply|delete|logs|describe)\b|dotnet\s+(?:build|run|new|add|publish|test|tool|restore|watch)\b|cargo\s+(?:build|run|add|new|test|install)\b|(?:winget|brew|choco|scoop)\s+(?:install|upgrade|search)\b|apt(?:-get)?\s+(?:install|update|upgrade)\b|(?:curl|wget)\s+(?:-|http|['""])|chmod\s+[\d+]|mkdir\s+-p\b|cd\s+[./~]|export\s+\w+=|echo\s+[""'$-]|ssh\s+\S+@|tar\s+-)"),
        S(CodeLanguage.Shell, 5, @"^\s*sudo\s+(?:-|\w+\s+[-/]|(?:nano|vim|reboot|systemctl|service)\b)"),
        S(CodeLanguage.Shell, 3, @"^\s*if\s+\[\[?\s|\bthen\s*$[\s\S]*^\s*fi\b|\bdo\s*$[\s\S]*^\s*done\b|\$\{\w+[^}]*\}\S*\s*$|\|\s*(?:grep|awk|sed|xargs|sort|head|tail)\b"),

        S(CodeLanguage.Batch, 5, @"^\s*@echo\s+off|^\s*(?:setlocal|goto\s+:?\w+|rem\s)|%~?\w+%?", true),

        S(CodeLanguage.Css, 5, @"^\s*[.#:]?[A-Za-z][\w\-.#:\s,>+~\[\]=""()*]*\{\s*(?:/\*[^*]*\*/\s*)?[\w-]+\s*:\s*[^;{}]+;?[^{}]*\}"),
        S(CodeLanguage.Css, 6, @"^\s*@(?:media|keyframes|supports|font-face|layer|container)\b[^{};]*\{|^\s*:root\s*\{"),
        S(CodeLanguage.Css, 4, @"^\s*(?:color|margin|padding|display|background(?:-color)?|font-(?:size|family|weight)|border(?:-radius)?|width|height|position|flex)\s*:\s*[^;{}]+;\s*$"),

        S(CodeLanguage.Diff, 8, @"^@@ -\d+(?:,\d+)? \+\d+(?:,\d+)? @@|^diff --git\s"),

        S(CodeLanguage.Ini, 4, @"^\s*\[{1,2}[\w. ""-]+\]{1,2}\s*$[\r\n]+(?:\s*[#;].*[\r\n]+)*\s*[\w.""-]+\s*=\s*\S"),

        // Flat "Name: value" lines are as likely notes. Certain only with something nested.
        S(CodeLanguage.Yaml, 2, @"\A(?:---\s*\n)?(?:\s*#.*\n)*[A-Za-z_][\w-]*:(?:[ ]+[^\s{][^;{}\n]*)?\n(?:[ ]*-[ ]+\S.*\n?|[ ]+[\w-]+:(?:[ ].*)?\n?|[A-Za-z_][\w-]*:(?:[ ]+[^;{}\n]*)?\n?|[ ]*#.*\n?|[ ]*\n){2,}\z"),
        S(CodeLanguage.Yaml, 3, @"^[ ]*-?[ ]*[a-z_][\w-]*:[ ]*\n[ ]+(?:-[ ]+)?[A-Za-z_][\w-]*:(?:[ ]|$)(?![^\n]*;\s*$)"),

        S(CodeLanguage.Markdown, 4, @"^#{1,6}\s+\S.*$[\s\S]*(?:^\s*[-*]\s+\S|^```|\[[^\]]+\]\([^)]+\)|\*\*\S)"),
        S(CodeLanguage.Markdown, 4, @"^```\w*\s*$"),
    ];

    [GeneratedRegex(@"\A#!\s*\S*?/?(?:env\s+)?(\w+)\s*$", RegexOptions.Multiline)]
    private static partial Regex Shebang();

    [GeneratedRegex("""\A\s*(?:<\?xml\b|<!DOCTYPE\b|<!--|</?[A-Za-z][\w:.-]*(?:\s+[\w:.@*#\[\]()-]+(?:\s*=\s*(?:"[^"]*"|'[^']*'|\{[^}]*\}|[^\s>"']+))?)*\s*/?>)""", RegexOptions.IgnoreCase)]
    private static partial Regex Markup();

    [GeneratedRegex("""schemas\.microsoft\.com/winfx|\bx:(?:Name|Class|Key|Bind|DataType)\b|\{(?:Binding|StaticResource|ThemeResource|x:Bind|TemplateBinding|DynamicResource)\b|</?(?:Grid|StackPanel|TextBlock|Rectangle|Border|Setter|Style|ResourceDictionary|UserControl|Window|Page|ItemsControl|ListView|FontIcon|ScrollViewer)\b""")]
    private static partial Regex XamlSign();

    [GeneratedRegex(@"<!DOCTYPE\s+html|</?(?:html|head|body|div|span|p|a|ul|ol|li|table|tr|td|h[1-6]|img|script|style|link|meta|button|input|form|section|nav|header|footer|main|article|label|br|svg|path|iframe|video|select|option|textarea|strong|em|pre|code)\b", RegexOptions.IgnoreCase)]
    private static partial Regex HtmlSign();
}
