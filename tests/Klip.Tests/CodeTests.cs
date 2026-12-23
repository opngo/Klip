using Klip.Core;
using Xunit;

namespace Klip.Tests;

public class CodeTests
{
    [Theory]
    [InlineData("using System;\n\nnamespace App;\n\npublic class A\n{\n    public int B { get; set; }\n}", CodeLanguage.CSharp)]
    [InlineData("public static int Add(int a, int b)\n{\n    return a + b;\n}", CodeLanguage.CSharp)]
    [InlineData("var items = new List<string>();\nforeach (var i in items) Console.WriteLine(i);", CodeLanguage.CSharp)]
    [InlineData("import java.util.List;\n\npublic class Main {\n  public static void main(String[] args) {\n    System.out.println(\"hi\");\n  }\n}", CodeLanguage.Java)]
    [InlineData("data class User(val name: String)\n\nfun main() {\n    val u = User(\"a\")\n    println(u)\n}", CodeLanguage.Kotlin)]
    [InlineData("import SwiftUI\n\nstruct ContentView: View {\n    @State private var n = 0\n    var body: some View { Text(\"\\(n)\") }\n}", CodeLanguage.Swift)]
    [InlineData("package main\n\nimport \"fmt\"\n\nfunc main() {\n\tx := 1\n\tfmt.Println(x)\n}", CodeLanguage.Go)]
    [InlineData("fn main() {\n    let mut v: Vec<i32> = Vec::new();\n    println!(\"{}\", v.len());\n}", CodeLanguage.Rust)]
    [InlineData("#include <stdio.h>\n\nint main(void) {\n    printf(\"hi\\n\");\n    return 0;\n}", CodeLanguage.C)]
    [InlineData("#include <iostream>\n\nint main() {\n    std::cout << \"hi\" << std::endl;\n    return 0;\n}", CodeLanguage.Cpp)]
    [InlineData("const x = items.map(i => i.id);", CodeLanguage.JavaScript)]
    [InlineData("import React from 'react';\n\nexport default function App() {\n  const [a, setA] = useState(0);\n  return a;\n}", CodeLanguage.JavaScript)]
    [InlineData("export interface User {\n  name: string;\n  age?: number;\n}", CodeLanguage.TypeScript)]
    [InlineData("const add = (a: number, b: number): number => a + b;", CodeLanguage.TypeScript)]
    [InlineData("def main():\n    print('hi')\n    return 0", CodeLanguage.Python)]
    [InlineData("import numpy as np\nfor i in range(3):\n    print(np.zeros(i))", CodeLanguage.Python)]
    [InlineData("require 'json'\n\n[1, 2].each do |n|\n  puts n\nend", CodeLanguage.Ruby)]
    [InlineData("<?php\necho 'hi';", CodeLanguage.Php)]
    [InlineData("$user = $this->repo->find($id);\nreturn $user;", CodeLanguage.Php)]
    [InlineData("local x = 5\nif x ~= nil then\n  print(x)\nend", CodeLanguage.Lua)]
    [InlineData("SELECT id, name FROM users WHERE id = 1", CodeLanguage.Sql)]
    [InlineData("select * from users", CodeLanguage.Sql)]
    [InlineData("CREATE TABLE a (id INTEGER PRIMARY KEY);", CodeLanguage.Sql)]
    [InlineData("#!/usr/bin/env python3\nx = 1", CodeLanguage.Python)]
    [InlineData("#!/bin/bash\necho hi", CodeLanguage.Shell)]
    [InlineData("npm install --save-dev typescript", CodeLanguage.Shell)]
    [InlineData("git clone https://github.com/a/b.git && cd b", CodeLanguage.Shell)]
    [InlineData("curl -fsSL https://example.com/install.sh | sh", CodeLanguage.Shell)]
    [InlineData("Get-ChildItem -Recurse | Where-Object { $_.Length -gt 1mb }", CodeLanguage.PowerShell)]
    [InlineData("param([string]$Name)\n$env:PATH\nWrite-Host $Name", CodeLanguage.PowerShell)]
    [InlineData("@echo off\nset A=1\necho %A%", CodeLanguage.Batch)]
    [InlineData("<div class=\"x\"><span>hi</span></div>", CodeLanguage.Html)]
    [InlineData("<!DOCTYPE html>\n<html><head><title>a</title></head></html>", CodeLanguage.Html)]
    [InlineData("<Grid x:Name=\"Root\" Background=\"{ThemeResource LayerFillColorDefaultBrush}\"/>", CodeLanguage.Xaml)]
    [InlineData("<?xml version=\"1.0\"?>\n<note><to>A</to></note>", CodeLanguage.Xml)]
    [InlineData("<PropertyGroup>\n  <Nullable>enable</Nullable>\n</PropertyGroup>", CodeLanguage.Xml)]
    [InlineData(".card {\n  color: red;\n  padding: 4px 8px;\n}", CodeLanguage.Css)]
    [InlineData("@media (max-width: 600px) {\n  .a { display: none; }\n}", CodeLanguage.Css)]
    [InlineData("{\"a\": 1, \"b\": [1, 2]}", CodeLanguage.Json)]
    [InlineData("name: build\non:\n  push:\n    branches: [main]\njobs:\n  test:\n    runs-on: ubuntu", CodeLanguage.Yaml)]
    [InlineData("services:\r\n  web:\r\n    image: nginx\r\n    ports:\r\n      - 80:80\r\n", CodeLanguage.Yaml)]
    [InlineData("a:hover { color: red }", CodeLanguage.Css)]
    [InlineData("[package]\nname = \"klip\"\nversion = \"1.0\"", CodeLanguage.Ini)]
    [InlineData("# Title\n\nSome text\n\n- one\n- two", CodeLanguage.Markdown)]
    [InlineData("diff --git a/x b/x\n@@ -1,2 +1,2 @@\n-a\n+b", CodeLanguage.Diff)]
    public void FindsTheLanguage(string code, CodeLanguage expected)
    {
        Assert.Equal(expected, LanguageDetector.Detect(code));
        if (expected != CodeLanguage.Markdown) Assert.Equal(ClipKind.Code, ContentClassifier.Classify(code));
    }

    [Theory]
    [InlineData("Dear Sam,\n\nThanks for the update (it was great).\nLet's talk tomorrow.\n\nRegards")]
    [InlineData("Select the file from the list")]
    [InlineData("Select the file from the list where you saved it")]
    [InlineData("Use the window. Then import the photos from the camera.")]
    [InlineData("- milk\n- eggs\n- bread")]
    [InlineData("Git is a version control system.")]
    [InlineData("go home and make dinner")]
    [InlineData("export the report")]
    [InlineData("If you can, bring:\nwater\nfood")]
    [InlineData("Name: Sam\nPhone: 555 1234\nCity: Toronto")]
    [InlineData("Class starts at 9 (room 4); return the book.")]
    [InlineData("I <3 this")]
    [InlineData("Price: $5 or 100%, let me know")]
    [InlineData("Win-win: Set-up takes 5 minutes")]
    [InlineData("Agenda:\n1. Import new data\n2. Print it\n3. End")]
    [InlineData("while you were out:\nSam called")]
    [InlineData("Update 1.2 is here with a new look and new features")]
    [InlineData("Docker is running")]
    [InlineData("Agenda:\n- one\n- two")]
    [InlineData("echo is what you hear in a cave")]
    public void LeavesNormalTextAlone(string text) => Assert.Equal(ClipKind.Text, ContentClassifier.Classify(text));

    [Fact]
    public void PiecesAlwaysCoverTheWholeText()
    {
        string[] samples =
        [
            "", "\"", "'", "/*", "\"\"\"", "<", "<a", "<!--", "<a b='", "@", "$", "${", "#", "a: \"", "`", "{ a: ", "--[[", "it's\nfine", "<#", "rem x", "'a'", "&'a str", "\\", "\"\\", "=begin", "[", "-", "key=", "```",
        ];
        foreach (var language in Enum.GetValues<CodeLanguage>())
            foreach (var sample in samples)
            {
                var position = 0;
                foreach (var token in SyntaxHighlighter.Tokenize(sample, language))
                {
                    Assert.Equal(position, token.Start);
                    Assert.True(token.Length > 0);
                    position += token.Length;
                }
                Assert.Equal(sample.Length, position);
            }
    }

    [Theory]
    [InlineData("var x = \"a // b\"; // c", CodeLanguage.CSharp, "var:Keyword|\"a // b\":String|// c:Comment")]
    [InlineData("new List(5)", CodeLanguage.CSharp, "new:Keyword|List:Type|5:Number")]
    [InlineData("{\"a\": \"b\"}", CodeLanguage.Json, "\"a\":Name|\"b\":String")]
    [InlineData("<a href=\"x\">t</a>", CodeLanguage.Html, "a:Keyword|href:Attribute|\"x\":String|a:Keyword")]
    [InlineData(".a { color: red; }", CodeLanguage.Css, ".a:Type|color:Name")]
    [InlineData("fn a(x: &'a str) {}", CodeLanguage.Rust, "fn:Keyword|a:Function|str:Keyword")]
    [InlineData("Get-Item $x -Force", CodeLanguage.PowerShell, "Get-Item:Function|$x:Name|-Force:Attribute")]
    [InlineData("a = 'it' # b", CodeLanguage.Python, "'it':String|# b:Comment")]
    [InlineData("select a from b", CodeLanguage.Sql, "select:Keyword|from:Keyword")]
    [InlineData("a: 5\nb: true", CodeLanguage.Yaml, "a:Name|5:Number|b:Name|true:Keyword")]
    public void ColorsThePieces(string code, CodeLanguage language, string expected) =>
        Assert.Equal(expected, string.Join('|', SyntaxHighlighter.Tokenize(code, language).Where(t => t.Kind != TokenKind.Plain)
            .Select(t => code.Substring(t.Start, t.Length) + ":" + t.Kind)));

    [Fact]
    public void LongTextIsFast()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        foreach (var unit in new[] { "a b ", "(((", "{ ", "word: ", "a.b.c", "x = ", "- ", "<a ", "select a, " })
            ContentClassifier.Classify(string.Concat(Enumerable.Repeat(unit, 30_000)));
        Assert.True(watch.ElapsedMilliseconds < 5000, watch.ElapsedMilliseconds + " ms");
    }
}

public class WebsiteTests
{
    [Theory]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ&t=4", "https://i.ytimg.com/vi/dQw4w9WgXcQ/maxresdefault.jpg")]
    [InlineData("https://youtu.be/dQw4w9WgXcQ?si=abc", "https://i.ytimg.com/vi/dQw4w9WgXcQ/maxresdefault.jpg")]
    [InlineData("https://www.youtube.com/shorts/dQw4w9WgXcQ", "https://i.ytimg.com/vi/dQw4w9WgXcQ/maxresdefault.jpg")]
    [InlineData("https://www.youtube.com/feed/subscriptions", null)]
    [InlineData("https://github.com/ghost1372/DevWinUI/issues", "https://opengraph.githubassets.com/1/ghost1372/DevWinUI")]
    [InlineData("https://github.com/features", null)]
    [InlineData("https://notyoutube.com/watch?v=dQw4w9WgXcQ", null)]
    public void KnowsSites(string link, string? cover) => Assert.Equal(cover, KnownSites.For(new Uri(link))?.Covers[0].ToString());

    [Theory]
    [InlineData("https://docs.google.com/document/d/1", "https://accounts.google.com/v3/signin/identifier", true)]
    [InlineData("https://a.com/x", "https://a.com/login?next=x", true)]
    [InlineData("https://a.com/x", "https://a.com/x/", false)]
    [InlineData("https://a.com/x", "https://a.com/blog/login-page-design", false)]
    [InlineData("https://a.com/login", "https://a.com/en/login", false)]
    public void IgnoresSignInPages(string link, string reached, bool expected) => Assert.Equal(expected, KnownSites.IsSignIn(new Uri(link), new Uri(reached)));

    [Fact]
    public void ReadsThePageHead()
    {
        const string html = """
            <html><head><title> A &amp; B
            </title><meta content="/c.png" property="og:image"><meta name=description content='D "x"'>
            <link rel="shortcut icon" href="/f.ico"><link rel="icon" type="image/svg+xml" href="f.svg"></head></html>
            """;
        var page = HtmlMetadata.Parse(html, new Uri("https://example.com/a/b"));
        Assert.Equal("A & B", page.Title);
        Assert.Equal("https://example.com/c.png", page.Cover?.ToString());
        Assert.Contains(page.Icons, i => i.ToString() == "https://example.com/f.ico");
    }

    [Theory]
    [InlineData("https://example.com/article", true)]
    [InlineData("https://example.com/reset?token=abcdef0123456789abcdef0123456789", false)]
    [InlineData("http://192.168.1.1/admin", false)]
    [InlineData("http://localhost:3000/", false)]
    [InlineData("http://intranet/page", false)]
    public void OnlyLoadsPublicPages(string link, bool expected) => Assert.Equal(expected, LinkSafety.CanLoadPage(new Uri(link)));
}

public class PreviewTests
{
    private static byte[] Pixels(int count, params byte[] bgra) => [.. Enumerable.Repeat(bgra, count).SelectMany(p => p)];

    [Fact]
    public void FindsIconsThatNeedAPlate()
    {
        byte[] clear = Pixels(50, 0, 0, 0, 0);
        Assert.Equal((true, false), ImageFile.Tone([.. clear, .. Pixels(50, 40, 30, 20, 255)]));
        Assert.Equal((false, true), ImageFile.Tone([.. clear, .. Pixels(50, 255, 255, 255, 255)]));
        Assert.Equal((false, false), ImageFile.Tone([.. clear, .. Pixels(50, 40, 200, 200, 255)]));
        Assert.Equal((false, false), ImageFile.Tone(Pixels(100, 0, 0, 0, 255))); // Fills its square
        Assert.Equal((false, false), ImageFile.Tone(clear));
    }

    [Fact]
    public async Task ReadsTextFilesButNotBinaryOnes()
    {
        var folder = Directory.CreateTempSubdirectory("klip").FullName;
        try
        {
            var text = Path.Combine(folder, "a.py");
            var binary = Path.Combine(folder, "b.txt");
            File.WriteAllText(text, "print(1)");
            File.WriteAllBytes(binary, [1, 0, 2]);
            Assert.True(FilePreview.IsText(text));
            Assert.False(FilePreview.IsText(Path.Combine(folder, "missing.py")));
            Assert.False(FilePreview.IsText(Path.Combine(folder, "a.exe")));
            Assert.False(FilePreview.IsImage(@"\\server\share\a.png"));
            Assert.Equal("print", await FilePreview.ReadTextAsync(text, 4) is { } start ? start : null);
            Assert.Null(await FilePreview.ReadTextAsync(binary, 100));
        }
        finally { Directory.Delete(folder, true); }
    }
}

public class TransformTests
{
    private static string Apply(ClipKind kind, string content, string name) =>
        TextTransforms.For(new ClipEntry { Kind = kind, Content = content }, "A [b]").Single(t => t.Name == name).Apply();

    [Fact]
    public void ChangesForm()
    {
        Assert.Equal("rgb(255, 0, 0)", Apply(ClipKind.Color, "#f00", "RGB"));
        Assert.Equal("[A \\[b\\]](https://a.com/x)", Apply(ClipKind.Link, "https://a.com/x", "Markdown link"));
        Assert.Equal("{\"a\":1}", Apply(ClipKind.Code, "{ \"a\" : 1 }", "Compact JSON"));
        Assert.Equal("a b", Apply(ClipKind.Text, "a\n  b", "One line"));
    }

    [Theory]
    [InlineData("https://a.com/x?utm_source=n&id=5&fbclid=z#top", "https://a.com/x?id=5#top")]
    [InlineData("https://a.com/x?utm_source=n", "https://a.com/x")]
    [InlineData("https://a.com/x?a=1&b=2", "https://a.com/x?a=1&b=2")]
    [InlineData("https://a.com/x", "https://a.com/x")]
    public void RemovesTracking(string link, string expected) => Assert.Equal(expected, TextTransforms.WithoutTracking(link));
}
