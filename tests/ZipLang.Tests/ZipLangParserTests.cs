using Xunit;

public sealed class ZipLangParserTests
{
    [Fact]
    public void ParsesProjectNameAssignment()
    {
        var result = ZipLangParser.Parse("namezip = \"Demo\"");
        var assignment = Assert.IsType<ZipLangAssignmentSyntax>(Assert.Single(result.Program.Statements));
        Assert.Equal("namezip", assignment.Name);
        Assert.Equal("Demo", assignment.Value.Value);
    }

    [Theory]
    [InlineData("theme = \"dark\"", "theme", "dark")]
    [InlineData("output = \"web\"", "output", "web")]
    [InlineData("github = \"https://github.com/a/b\"", "github", "https://github.com/a/b")]
    [InlineData("buttondownloadzip = True", "buttondownloadzip", "True")]
    public void ParsesSupportedRootAssignments(string source, string name, string value)
    {
        var assignment = Assert.IsType<ZipLangAssignmentSyntax>(Assert.Single(ZipLangParser.Parse(source).Program.Statements));
        Assert.Equal(name, assignment.Name);
        Assert.Equal(value, assignment.Value.Value);
    }

    [Theory]
    [InlineData("createfolder \"src\"", "createfolder")]
    [InlineData("createfile \"src/main.py\"", "createfile")]
    [InlineData("text \"Hello\"", "text")]
    [InlineData("input \"Your name\"", "input")]
    [InlineData("divider", "divider")]
    public void ParsesSimpleDirectives(string source, string expectedName)
    {
        var command = Assert.IsType<ZipLangCommandSyntax>(Assert.Single(ZipLangParser.Parse(source).Program.Statements));
        Assert.Equal(expectedName, command.Name);
    }

    [Fact]
    public void ParsesSingleLineAddFile()
    {
        var command = Assert.IsType<ZipLangCommandSyntax>(
            Assert.Single(ZipLangParser.Parse("addfile \"README.md\" = \"Hello\"").Program.Statements));
        Assert.Equal("addfile", command.Name);
        Assert.Equal("README.md", command.Arguments[0].Value);
        Assert.Equal("Hello", command.Arguments[2].Value);
    }

    [Fact]
    public void ParsesMultilineAddFile()
    {
        var source = "addfile \"main.py\" = \"\"\"print(1)\nprint(2)\n\"\"\"";
        var command = Assert.IsType<ZipLangCommandSyntax>(Assert.Single(ZipLangParser.Parse(source).Program.Statements));
        Assert.Equal(ZipLangTokenKind.MultilineString, command.Arguments[2].Kind);
        Assert.Contains("print(2)", command.Arguments[2].Value);
    }

    [Fact]
    public void ParsesNestedWindowAndButtonBlocks()
    {
        var source = """
            window "Home":
                text "Welcome"
                button "Save":
                    color = "#123456"
                    action = "alert"
            """;
        var window = Assert.IsType<ZipLangUiElementSyntax>(Assert.Single(ZipLangParser.Parse(source).Program.Statements));
        Assert.Equal("window", window.Name);
        Assert.Equal(2, window.Children.Count);
        var button = Assert.IsType<ZipLangUiElementSyntax>(window.Children[1]);
        Assert.Equal("Save", button.Label!.Value);
        Assert.Equal(2, button.Children.Count);
        Assert.IsType<ZipLangAssignmentSyntax>(button.Children[0]);
    }

    [Fact]
    public void ParsesUiBraceBlock()
    {
        var source = """
            ui = {
                theme = "dark"
                radius = 14
                maxwidth = 960
            }
            """;
        var block = Assert.IsType<ZipLangBlockSyntax>(Assert.Single(ZipLangParser.Parse(source).Program.Statements));
        Assert.Equal("ui", block.Name);
        Assert.True(block.IsBraced);
        Assert.Equal(3, block.Statements.Count);
    }

    [Fact]
    public void ParsesCodeZipEntriesIncludingMultilineContent()
    {
        var source = "codezip = {\n" +
            "    \"src/main.py\": \"\"\"print(\\\"Hello\\\")\"\"\",\n" +
            "    \"README.md\": \"hello\"\n" +
            "}\n";
        var block = Assert.IsType<ZipLangBlockSyntax>(Assert.Single(ZipLangParser.Parse(source).Program.Statements));
        Assert.Equal("codezip", block.Name);
        Assert.Equal(2, block.Statements.Count);
        var entry = Assert.IsType<ZipLangCodeZipEntrySyntax>(block.Statements[0]);
        Assert.Equal("src/main.py", entry.Path);
        Assert.Contains("print", entry.Content.Value);
    }

    [Fact]
    public void ParsesTheRepositoryHelloExample()
    {
        var source = "namezip = \"HelloZipLang\"\n" +
            "createfolder \"src\"\n" +
            "createfile \"src/hello.py\"\n" +
            "addfile \"src/hello.py\" = \"\"\"\n" +
            "print(\"Hello from ZipLang!\")\n" +
            "\"\"\"\n\n" +
            "window \"Hello, ZipLang!\":\n" +
            "    theme = \"dark\"\n" +
            "    width = 960\n" +
            "    text \"A tiny project.\"\n" +
            "    button \"Download project\":\n" +
            "        color = \"#7857ff\"\n" +
            "buttondownloadzip = True\n";
        var result = ZipLangParser.Parse(source, "hello.zl");
        Assert.Equal(6, result.Program.Statements.Count);
        Assert.True(result.Program.SourceLineCount > 10);
        Assert.Equal("hello.zl", result.Tokens[0].Kind == ZipLangTokenKind.Identifier ? "hello.zl" : "");
    }

    [Fact]
    public void ParsesUiElementsWithoutColonWhenTheyHaveIndentedProperties()
    {
        var source = "button \"Save\"\n    color = \"blue\"\n";
        var button = Assert.IsType<ZipLangUiElementSyntax>(Assert.Single(ZipLangParser.Parse(source).Program.Statements));
        Assert.Single(button.Children);
    }

    [Theory]
    [InlineData("unknown_command \"x\"")]
    [InlineData("unknown = \"x\"")]
    [InlineData("namezip = \"x\" + \"y\"")]
    [InlineData("createfile path")]
    [InlineData("addfile \"x\" =")]
    [InlineData("window Home:")]
    [InlineData("window \"Empty\":")]
    [InlineData("codezip = {\n    \"x\": 42\n}")]
    [InlineData("ui = {\n    broken\n}")]
    public void RejectsMalformedOrUnsupportedSyntax(string source)
    {
        Assert.ThrowsAny<Exception>(() => ZipLangParser.Parse(source));
    }

    [Fact]
    public void ReportsSourceLocationForParserErrors()
    {
        var error = Assert.Throws<ZipLangParseException>(
            () => ZipLangParser.Parse("namezip = \"x\"\nunknown value", "bad.zl"));
        Assert.Equal("bad.zl", error.FileName);
        Assert.Equal(2, error.Line);
        Assert.True(error.Column > 0);
    }

    [Fact]
    public void ReportsSourceLocationForLexerErrors()
    {
        var error = Assert.Throws<ZipLangLexException>(
            () => ZipLangParser.Parse("namezip = \"x\"\n@", "bad.zl"));
        Assert.Equal("bad.zl", error.FileName);
        Assert.Equal(2, error.Line);
    }

    [Fact]
    public void AllowsCommentsAndBlankLines()
    {
        var source = "# header\n\nnamezip = \"Demo\" # inline comment\n";
        Assert.Single(ZipLangParser.Parse(source).Program.Statements);
    }

    [Fact]
    public void DoesNotAcceptGeneralExpressionsYet()
    {
        Assert.Throws<ZipLangParseException>(() => ZipLangParser.Parse("namezip = 1 + 2"));
    }

    [Fact]
    public void PreservesSourcePositionsOnAstNodes()
    {
        var source = "\nnamezip = \"Demo\"\n";
        var node = Assert.Single(ZipLangParser.Parse(source).Program.Statements);
        Assert.Equal(2, node.Line);
        Assert.Equal(1, node.Column);
    }
}
