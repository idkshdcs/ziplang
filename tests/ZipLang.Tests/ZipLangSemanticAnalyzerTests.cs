using Xunit;

public sealed class ZipLangSemanticAnalyzerTests
{
    private readonly ZipLangSemanticAnalyzer _analyzer = new();

    [Fact]
    public void AcceptsDeclaredVariableAndSuffixedReference()
    {
        var tokens = ZipLangLexer.Tokenize("score-ru = 10\ninput(score-ru)");
        var result = _analyzer.Analyze(tokens, "main.zl");

        Assert.True(result.Success);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void ReportsMissingSuffixOnDeclarationWithZiplandErrorCode()
    {
        var tokens = ZipLangLexer.Tokenize("score = 10");
        var diagnostic = Assert.Single(_analyzer.Analyze(tokens, "main.zl").Diagnostics);

        Assert.Equal("404-zipland", diagnostic.Code);
        Assert.Equal(1, diagnostic.Line);
        Assert.Equal(1, diagnostic.Column);
        Assert.Contains("must end with -ru", diagnostic.Message);
    }

    [Fact]
    public void ReportsMissingSuffixOnVariableReference()
    {
        var tokens = ZipLangLexer.Tokenize("score-ru = 10\ninput(score)");
        var diagnostic = Assert.Single(_analyzer.Analyze(tokens).Diagnostics);

        Assert.Equal("404-zipland", diagnostic.Code);
        Assert.Equal(2, diagnostic.Line);
    }

    [Fact]
    public void ReportsUseBeforeDeclaration()
    {
        var tokens = ZipLangLexer.Tokenize("input(total-ru)\ntotal-ru = 1");
        var diagnostic = Assert.Single(_analyzer.Analyze(tokens).Diagnostics);

        Assert.Equal("406-zipland", diagnostic.Code);
        Assert.Contains("used before it is declared", diagnostic.Message);
    }

    [Fact]
    public void ReportsDuplicateDeclarations()
    {
        var tokens = ZipLangLexer.Tokenize("score-ru = 1\nscore-ru = 2");
        var diagnostic = Assert.Single(_analyzer.Analyze(tokens).Diagnostics);

        Assert.Equal("405-zipland", diagnostic.Code);
        Assert.Contains("already declared", diagnostic.Message);
    }

    [Fact]
    public void AllowsReassignmentAfterDeclaration()
    {
        var tokens = ZipLangLexer.Tokenize("score-ru: number = 1\\nscore-ru = 2");
        var result = _analyzer.Analyze(tokens, "main.zl", requireExplicitTypes: true);
        Assert.True(result.Success);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void ReportsReassignmentBeforeDeclaration()
    {
        var tokens = ZipLangLexer.Tokenize("score-ru = 2\\nscore-ru: number = 1");
        var diagnostic = Assert.Single(_analyzer.Analyze(tokens, "main.zl", requireExplicitTypes: true).Diagnostics);
        Assert.Equal("406-zipland", diagnostic.Code);
    }

    [Fact]
    public void DoesNotTreatLanguageKeywordsOrFunctionNamesAsVariables()
    {
        var tokens = ZipLangLexer.Tokenize("re(score-ru > 1)\ninput(score-ru)");
        var result = _analyzer.Analyze(tokens);

        Assert.Contains(result.Diagnostics, x => x.Code == "406-zipland");
        Assert.DoesNotContain(result.Diagnostics, x => x.Code == "404-zipland" && x.Message.Contains("'re'"));
        Assert.DoesNotContain(result.Diagnostics, x => x.Code == "404-zipland" && x.Message.Contains("'input'"));
    }

    [Fact]
    public void IncludesFileAndLocationInDiagnosticText()
    {
        var tokens = ZipLangLexer.Tokenize("\nvalue = 1");
        var diagnostic = Assert.Single(_analyzer.Analyze(tokens, "example.zl").Diagnostics);

        Assert.Equal("example.zl:2:1: error 404-zipland: Variable declaration 'value' must end with -ru.",
            diagnostic.ToString());
    }
}
