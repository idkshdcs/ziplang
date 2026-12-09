using Xunit;

public sealed class ZipLangV03RuntimeTests
{
    [Fact]
    public void InputWritesToConsole()
    {
        var output = new StringWriter();
        new ZipLangV03Runtime().Execute("input(\"hello\")", output: output);
        Assert.Equal("hello" + Environment.NewLine, output.ToString());
    }

    [Fact]
    public void OutputPromptsAndReturnsEnteredValue()
    {
        var output = new StringWriter();
        var input = new StringReader("Ada\n");
        new ZipLangV03Runtime().Execute("name-ru = output(\"Name: \")\ninput(name-ru)", input, output);
        Assert.Equal("Name: Ada" + Environment.NewLine, output.ToString());
    }

    [Fact]
    public void ReAndRitChooseOneBranch()
    {
        var output = new StringWriter();
        var source = "score-ru = 5\nre(score-ru > 10) { input(\"high\") }\nrit { input(\"low\") }";
        new ZipLangV03Runtime().Execute(source, output: output);
        Assert.Equal("low" + Environment.NewLine, output.ToString());
    }

    [Fact]
    public void RepRunsInclusiveRiotRange()
    {
        var output = new StringWriter();
        var source = "rep { input(\"again\") }:} riot 1 -> 3";
        new ZipLangV03Runtime().Execute(source, output: output);
        Assert.Equal(string.Concat(Enumerable.Repeat("again" + Environment.NewLine, 3)), output.ToString());
    }

    [Fact]
    public void EqualsIsEqualityInsideCondition()
    {
        var output = new StringWriter();
        var source = "answer-ru = 42\nre(answer-ru = 42) { input(\"yes\") }";
        new ZipLangV03Runtime().Execute(source, output: output);
        Assert.Equal("yes" + Environment.NewLine, output.ToString());
    }

    [Fact]
    public void RejectsUnsuffixedVariableReference()
    {
        var runtime = new ZipLangV03Runtime();
        var error = Assert.Throws<InvalidOperationException>(() => runtime.Execute("value-ru = 1\ninput(value)"));
        Assert.Contains("404-zipland", error.Message);
    }

    [Fact]
    public void RejectsUseBeforeDeclarationBeforeRunning()
    {
        var runtime = new ZipLangV03Runtime();
        var error = Assert.Throws<InvalidOperationException>(() =>
            runtime.Execute("input(value-ru)\nvalue-ru = 1"));
        Assert.Contains("406-zipland", error.Message);
    }
    [Fact]
    public void RuntimeDiagnosticsIncludeSourceFileAndLocation()
    {
        var runtime = new ZipLangV03Runtime();
        var error = Assert.Throws<InvalidOperationException>(() =>
            runtime.Execute("input(missing-ru)", fileName: "sample.zl"));
        Assert.Contains("sample.zl:1:", error.Message);
        Assert.Contains("406-zipland", error.Message);
    }


    [Fact]
    public void RepSupportsIndentedMultilineBlocks()
    {
        var output = new StringWriter();
        var source = "rep {\n    input(\"loop\")\n}:} riot 1 -> 2";
        new ZipLangV03Runtime().Execute(source, output: output);
        Assert.Equal(string.Concat(Enumerable.Repeat("loop" + Environment.NewLine, 2)), output.ToString());
    }

    [Fact]
    public void ReAndRitSupportIndentedMultilineBlocks()
    {
        var output = new StringWriter();
        var source = "score-ru = 2\nre(score-ru > 5) {\n    input(\"high\")\n}\nrit {\n    input(\"low\")\n}";
        new ZipLangV03Runtime().Execute(source, output: output);
        Assert.Equal("low" + Environment.NewLine, output.ToString());
    }

    [Fact]
    public void RuntimeHonorsCancellationAtStatementBoundary()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() =>
            new ZipLangV03Runtime().Execute("input(\"not reached\")", cancellationToken: cancellation.Token));
    }

    [Fact]
    public void RepRunsSingleValueAtIntegerMaximumWithoutOverflow()
    {
        var output = new StringWriter();
        new ZipLangV03Runtime().Execute(
            "rep { input(\"once\") }:} riot 2147483647 -> 2147483647",
            output: output);
        Assert.Equal("once" + Environment.NewLine, output.ToString());
    }

}
