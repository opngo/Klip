namespace Klip.Core;

public enum TokenKind { Plain, Keyword, Type, Function, String, Number, Comment, Name, Attribute, Added, Removed }

public readonly record struct Token(int Start, int Length, TokenKind Kind);

/// <summary>Splits code into colored pieces. Built for previews: fast and forgiving, not a compiler.</summary>
public static class SyntaxHighlighter
{
    /// <returns>Pieces that cover the whole text in order.</returns>
    public static List<Token> Tokenize(string code, CodeLanguage language)
    {
        var output = new Output(code);
        switch (language)
        {
            case CodeLanguage.None: break;
            case CodeLanguage.Html or CodeLanguage.Xml or CodeLanguage.Xaml: Markup(code, output); break;
            case CodeLanguage.Css: Css(code, output); break;
            case CodeLanguage.Yaml or CodeLanguage.Ini: Settings(code, output); break;
            case CodeLanguage.Markdown or CodeLanguage.Diff: ByLine(code, language, output); break;
            default: Program(code, Rules.For(language), output); break;
        }
        output.PlainUntil(code.Length);
        return output.Tokens;
    }

    private sealed class Output(string code)
    {
        public List<Token> Tokens { get; } = [];
        private int _end;

        public void Add(int start, int end, TokenKind kind)
        {
            end = Math.Min(end, code.Length);
            if (end <= start) return;
            PlainUntil(start);
            Append(start, end, kind);
        }

        public void PlainUntil(int end)
        {
            if (end > _end) Append(_end, end, TokenKind.Plain);
        }

        private void Append(int start, int end, TokenKind kind)
        {
            if (Tokens.Count > 0 && Tokens[^1].Kind == kind) Tokens[^1] = Tokens[^1] with { Length = end - Tokens[^1].Start };
            else Tokens.Add(new(start, end - start, kind));
            _end = end;
        }
    }

    // ---- Programming languages ----

    private static void Program(string s, Rules rules, Output output)
    {
        var i = 0;
        while (i < s.Length)
        {
            var c = s[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }

            if (rules.LineComments.Any(m => StartsWith(s, i, m) && (m != "#" || i == 0 || char.IsWhiteSpace(s[i - 1]))))
            {
                var end = LineEnd(s, i);
                output.Add(i, end, TokenKind.Comment);
                i = end;
                continue;
            }
            if (rules.BlockStart is { } open && StartsWith(s, i, open))
            {
                var end = After(s, i + open.Length, rules.BlockEnd!);
                output.Add(i, end, TokenKind.Comment);
                i = end;
                continue;
            }
            if (rules.Preprocessor && c == '#' && IsLineStart(s, i))
            {
                var end = i + 1;
                while (end < s.Length && char.IsLetter(s[end])) end++;
                output.Add(i, end, TokenKind.Keyword);
                i = end;
                continue;
            }
            if (rules.Quotes.Contains(c) && !(c == '\'' && rules.Lifetimes && IsLifetime(s, i)))
            {
                var end = StringEnd(s, i, rules);
                // In JSON the text before a colon is a name, not a value.
                var next = end;
                while (next < s.Length && char.IsWhiteSpace(s[next])) next++;
                output.Add(i, end, rules.NamesInQuotes && next < s.Length && s[next] == ':' ? TokenKind.Name : TokenKind.String);
                i = end;
                continue;
            }
            if (char.IsAsciiDigit(c))
            {
                var end = i + 1;
                while (end < s.Length && (char.IsAsciiLetterOrDigit(s[end]) || s[end] == '_' || (s[end] == '.' && end + 1 < s.Length && char.IsAsciiDigit(s[end + 1])))) end++;
                output.Add(i, end, TokenKind.Number);
                i = end;
                continue;
            }
            if (rules.Variables && c == '$' && i + 1 < s.Length && (char.IsLetter(s[i + 1]) || s[i + 1] is '_' or '{'))
            {
                var end = s[i + 1] == '{' ? After(s, i, "}") : WordEnd(s, i + 1);
                output.Add(i, end, TokenKind.Name);
                i = end;
                continue;
            }
            if (c == '@' && i + 1 < s.Length && char.IsLetter(s[i + 1]))
            {
                var end = WordEnd(s, i + 1);
                output.Add(i, end, TokenKind.Attribute);
                i = end;
                continue;
            }
            if (char.IsLetter(c) || c == '_')
            {
                var end = WordEnd(s, i);
                if (rules.Dashes) // PowerShell: Get-ChildItem
                    while (end + 1 < s.Length && s[end] == '-' && char.IsLetter(s[end + 1])) end = WordEnd(s, end + 1);
                output.Add(i, end, WordKind(s, i, end, rules));
                i = end;
                continue;
            }
            if (rules.Dashes && c == '-' && i + 1 < s.Length && char.IsLetter(s[i + 1]))
            {
                var end = WordEnd(s, i + 1);
                output.Add(i, end, TokenKind.Attribute);
                i = end;
                continue;
            }
            i++;
        }
    }

    private static TokenKind WordKind(string s, int start, int end, Rules rules)
    {
        var word = s[start..end];
        if (rules.Keywords.Contains(word)) return TokenKind.Keyword;
        if (rules.Dashes && word.Contains('-')) return TokenKind.Function;
        var next = end;
        while (next < s.Length && s[next] == ' ') next++;
        if (next < s.Length && s[next] == '(' && !(start >= 4 && StartsWith(s, start - 4, "new "))) return TokenKind.Function;
        if (next < s.Length && s[next] == '!' && rules.Lifetimes) return TokenKind.Function; // Rust macros
        return rules.CapitalsAreTypes && char.IsUpper(word[0]) && word.Any(char.IsLower) && !(start > 0 && s[start - 1] == '.') ? TokenKind.Type : TokenKind.Plain;
    }

    private static int StringEnd(string s, int start, Rules rules)
    {
        var quote = s[start];
        var triple = new string(quote, 3);
        if (rules.TripleQuotes && StartsWith(s, start, triple)) return After(s, start + 3, triple);
        var multiline = quote == '`' || rules.MultilineStrings;
        for (var i = start + 1; i < s.Length; i++)
        {
            if (s[i] == rules.Escape) i++;
            else if (s[i] == quote) return i + 1;
            else if (s[i] == '\n' && !multiline) return i; // Not closed, or an apostrophe
        }
        return s.Length;
    }

    /// <summary>Rust: 'a in &amp;'a str is a lifetime, not the start of a character.</summary>
    private static bool IsLifetime(string s, int i) => i + 2 < s.Length && char.IsLetter(s[i + 1]) && s[i + 2] != '\'';

    // ---- Markup ----

    private static void Markup(string s, Output output)
    {
        var i = 0;
        while (i < s.Length)
        {
            if (StartsWith(s, i, "<!--"))
            {
                var end = After(s, i + 4, "-->");
                output.Add(i, end, TokenKind.Comment);
                i = end;
            }
            else if (s[i] == '<' && i + 1 < s.Length && (char.IsLetter(s[i + 1]) || s[i + 1] is '/' or '!' or '?'))
            {
                i++;
                if (s[i] is '/' or '!' or '?') i++;
                var nameEnd = i;
                while (nameEnd < s.Length && (char.IsLetterOrDigit(s[nameEnd]) || s[nameEnd] is ':' or '.' or '-' or '_')) nameEnd++;
                output.Add(i, nameEnd, TokenKind.Keyword);
                i = nameEnd;
                while (i < s.Length && s[i] != '>')
                {
                    if (s[i] is '"' or '\'')
                    {
                        var end = After(s, i + 1, s[i].ToString());
                        output.Add(i, end, TokenKind.String);
                        i = end;
                    }
                    else if (char.IsLetter(s[i]) || s[i] is '@' or ':' or '*')
                    {
                        var end = i + 1;
                        while (end < s.Length && (char.IsLetterOrDigit(s[end]) || s[end] is ':' or '.' or '-' or '_')) end++;
                        output.Add(i, end, TokenKind.Attribute);
                        i = end;
                    }
                    else i++;
                }
            }
            else i++;
        }
    }

    // ---- CSS ----

    private static void Css(string s, Output output)
    {
        // A list of declarations without a selector starts right inside the block.
        var depth = s.Contains('{') ? 0 : 1;
        var inValue = false;
        var i = 0;
        while (i < s.Length)
        {
            var c = s[i];
            if (StartsWith(s, i, "/*")) { var end = After(s, i + 2, "*/"); output.Add(i, end, TokenKind.Comment); i = end; }
            else if (c is '"' or '\'') { var end = After(s, i + 1, c.ToString()); output.Add(i, end, TokenKind.String); i = end; }
            else if (c == '{') { depth++; inValue = false; i++; }
            else if (c == '}') { depth--; inValue = false; i++; }
            else if (c == ';') { inValue = false; i++; }
            else if (c == ':' && depth > 0) { inValue = true; i++; }
            else if (inValue && (char.IsAsciiDigit(c) || c == '#'))
            {
                var end = i + 1;
                while (end < s.Length && (char.IsAsciiLetterOrDigit(s[end]) || s[end] is '.' or '%')) end++;
                output.Add(i, end, TokenKind.Number);
                i = end;
            }
            else if (char.IsLetter(c) || c is '-' or '.' or '#' or '@' or '_')
            {
                var end = i + 1;
                while (end < s.Length && (char.IsLetterOrDigit(s[end]) || s[end] is '-' or '_')) end++;
                var kind = c == '@' ? TokenKind.Keyword : inValue ? end < s.Length && s[end] == '(' ? TokenKind.Function : TokenKind.Plain
                    : depth == 0 || NextIs(s, end, '{') || NextIs(s, end, ',') ? TokenKind.Type : TokenKind.Name;
                output.Add(i, end, kind);
                i = end;
            }
            else i++;
        }
    }

    // ---- YAML, INI, TOML ----

    private static void Settings(string s, Output output)
    {
        for (var line = 0; line < s.Length; line = LineEnd(s, line) + 1)
        {
            var end = LineEnd(s, line);
            var i = line;
            while (i < end && (s[i] is ' ' or '\t' or '-')) i++;
            if (i == end) continue;
            if (s[i] is '#' or ';') { output.Add(i, end, TokenKind.Comment); continue; }
            if (s[i] == '[') { output.Add(i, end, TokenKind.Type); continue; }
            var cut = i;
            while (cut < end && s[cut] != '=' && !(s[cut] == ':' && (cut + 1 == end || char.IsWhiteSpace(s[cut + 1])))) cut++;
            var value = i;
            if (cut < end) { output.Add(i, cut, TokenKind.Name); value = cut + 1; }
            while (value < end && char.IsWhiteSpace(s[value])) value++;
            if (value >= end) continue;
            var text = s[value..end].TrimEnd();
            output.Add(value, value + text.Length,
                text[0] is '"' or '\'' ? TokenKind.String
                : text[0] == '#' ? TokenKind.Comment
                : text is "true" or "false" or "null" or "yes" or "no" or "on" or "off" ? TokenKind.Keyword
                : double.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, out _) ? TokenKind.Number
                : TokenKind.Plain);
        }
    }

    // ---- Markdown and patches ----

    private static void ByLine(string s, CodeLanguage language, Output output)
    {
        var inCode = false;
        for (var line = 0; line < s.Length; line = LineEnd(s, line) + 1)
        {
            var end = LineEnd(s, line);
            var text = s.AsSpan(line, end - line);
            if (language == CodeLanguage.Diff)
            {
                output.Add(line, end, text.StartsWith("+++") || text.StartsWith("---") || text.StartsWith("diff ") || text.StartsWith("index ") ? TokenKind.Comment
                    : text.StartsWith("@@") ? TokenKind.Keyword : text.StartsWith("+") ? TokenKind.Added : text.StartsWith("-") ? TokenKind.Removed : TokenKind.Plain);
                continue;
            }
            if (text.TrimStart().StartsWith("```")) { inCode = !inCode; output.Add(line, end, TokenKind.Comment); }
            else if (inCode) output.Add(line, end, TokenKind.String);
            else if (text.StartsWith("#")) output.Add(line, end, TokenKind.Keyword);
            else if (text.StartsWith(">")) output.Add(line, end, TokenKind.Comment);
            else InlineCode(s, line, end, output);
        }
    }

    private static void InlineCode(string s, int start, int end, Output output)
    {
        for (var i = start; i < end; i++)
        {
            if (s[i] != '`') continue;
            var close = s.IndexOf('`', i + 1);
            if (close < 0 || close >= end) return;
            output.Add(i, close + 1, TokenKind.String);
            i = close;
        }
    }

    // ---- Helpers ----

    private static bool StartsWith(string s, int i, string what) => string.CompareOrdinal(s, i, what, 0, what.Length) == 0;

    private static int LineEnd(string s, int i) => s.IndexOf('\n', i) is >= 0 and var end ? end : s.Length;

    private static int After(string s, int from, string what) =>
        from < s.Length && s.IndexOf(what, from, StringComparison.Ordinal) is >= 0 and var end ? end + what.Length : s.Length;

    private static int WordEnd(string s, int i)
    {
        while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
        return i;
    }

    private static bool IsLineStart(string s, int i)
    {
        while (--i >= 0 && s[i] is ' ' or '\t') { }
        return i < 0 || s[i] == '\n';
    }

    private static bool NextIs(string s, int i, char c)
    {
        while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        return i < s.Length && s[i] == c;
    }

    private sealed class Rules
    {
        public required HashSet<string> Keywords { get; init; }
        public string[] LineComments { get; init; } = ["//"];
        public string? BlockStart { get; init; } = "/*";
        public string? BlockEnd { get; init; } = "*/";
        public string Quotes { get; init; } = "\"'";
        public char Escape { get; init; } = '\\';
        public bool TripleQuotes { get; init; }
        public bool MultilineStrings { get; init; }
        public bool NamesInQuotes { get; init; }
        public bool Preprocessor { get; init; }
        public bool Variables { get; init; }
        public bool Dashes { get; init; }
        public bool Lifetimes { get; init; }
        public bool CapitalsAreTypes { get; init; } = true;

        private static HashSet<string> Words(string words, bool ignoreCase = false) =>
            new(words.Split(' '), ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

        private const string CWords = "auto break case char const continue default do double else enum extern float for goto if inline int long register return short signed sizeof static struct switch typedef union unsigned void volatile while bool true false NULL";
        private const string JsWords = "async await break case catch class const continue debugger default delete do else export extends false finally for from function get if import in instanceof let new null of return set static super switch this throw true try typeof undefined var void while yield";

        private static readonly Dictionary<CodeLanguage, Rules> All = new()
        {
            [CodeLanguage.CSharp] = new() { Keywords = Words("abstract as async await base bool break byte case catch char checked class const continue decimal default delegate do double else enum event explicit extern false finally fixed float for foreach get global goto if implicit in init int interface internal is lock long nameof namespace new not null object operator or and out override params partial private protected public readonly record ref required return sbyte sealed set short sizeof stackalloc static string struct switch this throw true try typeof uint ulong unchecked unsafe ushort using value var virtual void volatile when where while with yield nint nuint file"), TripleQuotes = true, Preprocessor = true },
            [CodeLanguage.C] = new() { Keywords = Words(CWords), Preprocessor = true, CapitalsAreTypes = false },
            [CodeLanguage.Cpp] = new() { Keywords = Words(CWords + " alignas alignof and catch class concept consteval constexpr constinit decltype delete dynamic_cast explicit export final friend mutable namespace new noexcept not nullptr operator or override private protected public requires reinterpret_cast static_assert static_cast template this thread_local throw try typename using virtual"), Preprocessor = true },
            [CodeLanguage.Java] = new() { Keywords = Words("abstract assert boolean break byte case catch char class const continue default do double else enum extends false final finally float for goto if implements import instanceof int interface long native new null package private protected public record return sealed short static strictfp super switch synchronized this throw throws transient true try var void volatile while yield"), TripleQuotes = true },
            [CodeLanguage.Kotlin] = new() { Keywords = Words("abstract as break by catch class companion const constructor continue data do else enum external false final finally for fun get if import in infix init inline inner interface internal is it lateinit null object open operator out override package private protected public return sealed set super suspend this throw true try typealias val var vararg when where while"), TripleQuotes = true },
            [CodeLanguage.Swift] = new() { Keywords = Words("actor any as associatedtype async await break case catch class continue default defer deinit do else enum extension fallthrough false fileprivate for func get guard if import in init inout internal is lazy let mutating nil open operator override private protocol public repeat required rethrows return self Self set some static struct subscript super switch throw throws true try typealias var weak where while"), Quotes = "\"", TripleQuotes = true },
            [CodeLanguage.Go] = new() { Keywords = Words("any bool break byte case chan complex128 const continue default defer else error fallthrough false float32 float64 for func go goto if import int int32 int64 interface iota map nil package range return rune select string struct switch true type uint uint8 uint32 uint64 var"), Quotes = "\"'`" },
            [CodeLanguage.Rust] = new() { Keywords = Words("as async await bool break char const continue crate dyn else enum extern f32 f64 false fn for i8 i16 i32 i64 i128 if impl in isize let loop match mod move mut pub ref return self Self static str struct super trait true type u8 u16 u32 u64 u128 unsafe use usize where while"), Lifetimes = true },
            [CodeLanguage.JavaScript] = new() { Keywords = Words(JsWords), Quotes = "\"'`" },
            [CodeLanguage.TypeScript] = new() { Keywords = Words(JsWords + " abstract any as asserts bigint boolean declare enum implements infer interface is keyof module namespace never number object override private protected public readonly satisfies string symbol type unique unknown"), Quotes = "\"'`" },
            [CodeLanguage.Python] = new() { Keywords = Words("and as assert async await break case class continue def del elif else except False finally for from global if import in is lambda match None nonlocal not or pass raise return self True try while with yield"), LineComments = ["#"], BlockStart = null, TripleQuotes = true },
            [CodeLanguage.Ruby] = new() { Keywords = Words("alias and attr_accessor attr_reader attr_writer begin break case class def defined? do else elsif end ensure extend false for if in include module next nil not or private protected public puts raise redo require require_relative rescue retry return self super then true undef unless until when while yield"), LineComments = ["#"], BlockStart = "=begin", BlockEnd = "=end" },
            [CodeLanguage.Php] = new() { Keywords = Words("abstract and array as bool break callable case catch class clone const continue declare default do echo else elseif empty enum extends false final finally float fn for foreach function global goto if implements include include_once instanceof insteadof int interface isset list match mixed namespace new null or parent print private protected public readonly require require_once return self static string switch this throw trait true try unset use var void while xor yield"), LineComments = ["//", "#"], Variables = true },
            [CodeLanguage.Lua] = new() { Keywords = Words("and break do else elseif end false for function goto if in local nil not or repeat return self then true until while"), LineComments = ["--"], BlockStart = "--[[", BlockEnd = "]]", CapitalsAreTypes = false },
            [CodeLanguage.Sql] = new() { Keywords = Words("add all alter and as asc auto_increment autoincrement begin between bigint boolean by cascade case char check column commit constraint create cross database date datetime decimal default delete desc distinct drop else end exists false float foreign from full group having if in index inner insert int integer into is join key left like limit not null numeric offset on or order outer over partition primary procedure real references replace returning right rollback select serial set table text then timestamp transaction true truncate union unique update using values varchar nvarchar view when where with", ignoreCase: true), LineComments = ["--"], Escape = '\0', CapitalsAreTypes = false, MultilineStrings = true },
            [CodeLanguage.Shell] = new() { Keywords = Words("alias bash break case cd continue curl do docker done dotnet echo elif else esac exit export false fi for function git if in local mkdir npm npx pip printf pnpm read return set shift source sudo test then true unset until while yarn"), LineComments = ["#"], BlockStart = null, Quotes = "\"'`", Variables = true, Dashes = true, CapitalsAreTypes = false, MultilineStrings = true },
            [CodeLanguage.PowerShell] = new() { Keywords = Words("begin break catch class continue data do dynamicparam else elseif end enum exit filter finally for foreach from function if in param process return switch throw trap try until using while iex iwr", ignoreCase: true), LineComments = ["#"], BlockStart = "<#", BlockEnd = "#>", Escape = '`', Variables = true, Dashes = true, MultilineStrings = true },
            [CodeLanguage.Batch] = new() { Keywords = Words("call cd cls copy del do echo else endlocal errorlevel exist exit for goto if in move not off on pause popd pushd rem set setlocal shift start title", ignoreCase: true), LineComments = ["::", "rem ", "REM "], BlockStart = null, Quotes = "\"", CapitalsAreTypes = false },
            [CodeLanguage.Json] = new() { Keywords = Words("true false null"), Quotes = "\"", NamesInQuotes = true, CapitalsAreTypes = false },
        };

        public static Rules For(CodeLanguage language) => All[language];
    }
}
