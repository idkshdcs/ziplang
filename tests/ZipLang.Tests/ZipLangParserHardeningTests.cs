using Xunit;

public sealed class ZipLangParserHardeningTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("# comment only")]
    [InlineData("# first\n\n# last\n")]
    public void AcceptsEmptyOrCommentOnlySources(string source)
    {
        var result = ZipLangParser.Parse(source, "empty.zl");

        Assert.Empty(result.Program.Statements);
        Assert.Equal(1, result.Program.Line);
        Assert.True(result.Program.SourceLineCount >= 1);
        Assert.Equal(ZipLangTokenKind.EndOfFile, result.Tokens[^1].Kind);
    }

    [Theory]
    [InlineData("}")]
    [InlineData("},")]
    [InlineData("namezip = \"Demo\"\n}")]
    public void RejectsClosingBracesOutsideBracedBlocks(string source)
    {
        var error = Assert.Throws<ZipLangParseException>(
            () => ZipLangParser.Parse(source, "stray-brace.zl"));

        Assert.Equal("stray-brace.zl", error.FileName);
        Assert.True(error.Line >= 1);
        Assert.True(error.Column >= 1);
    }

    [Theory]
    [InlineData("ui = {\n    theme = \"dark\"")]
    [InlineData("codezip = {\n    \"README.md\": \"hello\"")]
    public void ReportsMissingClosingBraceForBracedBlocks(string source)
    {
        var error = Assert.Throws<ZipLangParseException>(
            () => ZipLangParser.Parse(source, "missing-brace.zl"));

        Assert.Equal("missing-brace.zl", error.FileName);
        Assert.Contains("Missing closing", error.Message);
    }

    [Fact]
    public void RejectsRepTerminatorUntilRepGrammarIsImplemented()
    {
        var error = Assert.Throws<ZipLangParseException>(
            () => ZipLangParser.Parse("rep {\n    input(\"hello\")\n}:} riot 1 -> 3"));

        Assert.Contains("Unknown ZipLang directive", error.Message);
    }
}
