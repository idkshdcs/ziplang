using Xunit;

public sealed class ZipLangLexerTests
{
    [Theory]
    [InlineData("namezip")]
    [InlineData("createfolder")]
    [InlineData("createfile")]
    [InlineData("addfile")]
    [InlineData("codezip")]
    [InlineData("window")]
    [InlineData("button")]
    [InlineData("card")]
    [InlineData("embed")]
    [InlineData("image")]
    [InlineData("video")]
    [InlineData("link")]
    [InlineData("badge")]
    [InlineData("text")]
    [InlineData("input")]
    [InlineData("divider")]
    [InlineData("theme")]
    [InlineData("output")]
    [InlineData("github")]
    [InlineData("_private")]
    [InlineData("camelCase")]
    [InlineData("snake_case")]
    [InlineData("value2")]
    [InlineData("name-ru")]
    [InlineData("score-ru")]
    public void TokenizesIdentifiers(string source)
    {
        var token = ZipLangLexer.Tokenize(source)[0];
        Assert.Equal(ZipLangTokenKind.Identifier, token.Kind);
        Assert.Equal(source, token.Value);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    [InlineData("42")]
    [InlineData("2026")]
    [InlineData("0.5")]
    [InlineData("12.75")]
    [InlineData("999999")]
    public void TokenizesNumbers(string source)
    {
        var token = ZipLangLexer.Tokenize(source)[0];
        Assert.Equal(ZipLangTokenKind.Number, token.Kind);
        Assert.Equal(source, token.Value);
    }

    [Theory]
    [InlineData("{", ZipLangTokenKind.LeftBrace)]
    [InlineData("}", ZipLangTokenKind.RightBrace)]
    [InlineData("(", ZipLangTokenKind.LeftParen)]
    [InlineData(")", ZipLangTokenKind.RightParen)]
    [InlineData("[", ZipLangTokenKind.LeftBracket)]
    [InlineData("]", ZipLangTokenKind.RightBracket)]
    [InlineData(":", ZipLangTokenKind.Colon)]
    [InlineData(",", ZipLangTokenKind.Comma)]
    [InlineData(".", ZipLangTokenKind.Dot)]
    [InlineData("=", ZipLangTokenKind.Equals)]
    [InlineData("+", ZipLangTokenKind.Plus)]
    [InlineData("-", ZipLangTokenKind.Minus)]
    [InlineData("*", ZipLangTokenKind.Star)]
    [InlineData("/", ZipLangTokenKind.Slash)]
    [InlineData("%", ZipLangTokenKind.Percent)]
    [InlineData("!", ZipLangTokenKind.Bang)]
    [InlineData("<", ZipLangTokenKind.Less)]
    [InlineData(">", ZipLangTokenKind.Greater)]
    public void TokenizesSingleCharacterPunctuation(string source, ZipLangTokenKind expected)
    {
        Assert.Equal(expected, ZipLangLexer.Tokenize(source)[0].Kind);
    }

    [Theory]
    [InlineData("==", ZipLangTokenKind.EqualEqual)]
    [InlineData("!=", ZipLangTokenKind.BangEqual)]
    [InlineData("<=", ZipLangTokenKind.LessEqual)]
    [InlineData(">=", ZipLangTokenKind.GreaterEqual)]
    [InlineData("&&", ZipLangTokenKind.AndAnd)]
    [InlineData("||", ZipLangTokenKind.OrOr)]
    [InlineData("**", ZipLangTokenKind.Power)]
    [InlineData("//", ZipLangTokenKind.FloorDivide)]
    [InlineData("->", ZipLangTokenKind.Arrow)]
    [InlineData(":}", ZipLangTokenKind.RepTerminator)]
    public void TokenizesTwoCharacterOperators(string source, ZipLangTokenKind expected)
    {
        var token = ZipLangLexer.Tokenize(source)[0];
        Assert.Equal(expected, token.Kind);
        Assert.Equal(source, token.Lexeme);
    }

    [Theory]
    [InlineData("\"hello\"")]
    [InlineData("'hello'")]
    [InlineData("\"with spaces\"")]
    [InlineData("'single quoted value'")]
    [InlineData("\"escaped \\\" quote\"")]
    public void TokenizesQuotedStrings(string source)
    {
        var token = ZipLangLexer.Tokenize(source)[0];
        Assert.Equal(ZipLangTokenKind.String, token.Kind);
        Assert.StartsWith(source[..1], token.Lexeme);
        Assert.Equal(source[1..^1].Replace("\\\"", "\"", StringComparison.Ordinal), token.Value);
    }

    [Fact]
    public void TokenizesMultilineStringAndTracksEndLocation()
    {
        var tokens = ZipLangLexer.Tokenize("\"\"\"first\r\nsecond\"\"\"");
        var token = Assert.Single(tokens, x => x.Kind == ZipLangTokenKind.MultilineString);
        Assert.Equal("first\r\nsecond", token.Value);
        Assert.Equal(1, token.StartLine);
        Assert.Equal(2, token.EndLine);
    }

    [Fact]
    public void EmitsIndentAndDedentForUiBlocks()
    {
        var tokens = ZipLangLexer.Tokenize("window \"Home\":\n    text \"Hello\"\n");
        Assert.Equal(1, tokens.Count(x => x.Kind == ZipLangTokenKind.Indent));
        Assert.Equal(1, tokens.Count(x => x.Kind == ZipLangTokenKind.Dedent));
    }

    [Fact]
    public void EmitsNestedIndentLevels()
    {
        var tokens = ZipLangLexer.Tokenize("window \"Home\":\n    card \"Panel\":\n        text \"Hello\"\n");
        Assert.Equal(2, tokens.Count(x => x.Kind == ZipLangTokenKind.Indent));
        Assert.Equal(2, tokens.Count(x => x.Kind == ZipLangTokenKind.Dedent));
    }

    [Fact]
    public void IgnoresBlankAndCommentOnlyLines()
    {
        var tokens = ZipLangLexer.Tokenize("# header\n\nnamezip = \"demo\" # inline\n");
        Assert.Single(tokens, x => x.Kind == ZipLangTokenKind.Identifier);
        Assert.DoesNotContain(tokens, x => x.Kind == ZipLangTokenKind.Indent);
    }

    [Fact]
    public void PreservesCrLfLineNumbers()
    {
        var tokens = ZipLangLexer.Tokenize("first\r\nsecond");
        var second = Assert.Single(tokens, x => x.Value == "second");
        Assert.Equal(2, second.StartLine);
        Assert.Equal(1, second.StartColumn);
    }

    [Fact]
    public void EmitsEndOfFileToken()
    {
        Assert.Equal(ZipLangTokenKind.EndOfFile, ZipLangLexer.Tokenize("namezip = \"x\"").Last().Kind);
    }

    [Fact]
    public void ReportsFileLineAndColumnForUnexpectedCharacter()
    {
        var error = Assert.Throws<ZipLangLexException>(() => ZipLangLexer.Tokenize("namezip = @", "sample.zl"));
        Assert.Equal("sample.zl", error.FileName);
        Assert.Equal(1, error.Line);
        Assert.Equal(11, error.Column);
    }

    [Fact]
    public void RejectsTabsForIndentation()
    {
        var error = Assert.Throws<ZipLangLexException>(() => ZipLangLexer.Tokenize("window \"x\":\n\ttext \"bad\""));
        Assert.Contains("Tab characters", error.Message);
    }

    [Fact]
    public void RejectsUnclosedSingleLineString()
    {
        Assert.Throws<ZipLangLexException>(() => ZipLangLexer.Tokenize("namezip = \"unfinished"));
    }

    [Fact]
    public void RejectsUnclosedMultilineString()
    {
        Assert.Throws<ZipLangLexException>(() => ZipLangLexer.Tokenize("addfile \"x\" = \"\"\"unfinished\nmore"));
    }

    [Fact]
    public void RejectsMismatchedDedent()
    {
        Assert.Throws<ZipLangLexException>(() => ZipLangLexer.Tokenize("root\n    child\n  wrong"));
    }

    [Fact]
    public void TokenSpansUseExclusiveEndColumn()
    {
        var token = ZipLangLexer.Tokenize("namezip")[0];
        Assert.Equal(1, token.StartColumn);
        Assert.Equal(8, token.EndColumn);
    }

    [Fact]
    public void TokenizesRepresentativeProjectSource()
    {
        var source = "namezip = \"demo\"\ncreatefolder \"src\"\naddfile \"src/main.py\" = \"\"\"print(1)\"\"\"\n";
        var tokens = ZipLangLexer.Tokenize(source, "main.zl");
        Assert.Contains(tokens, x => x.Kind == ZipLangTokenKind.MultilineString && x.Value == "print(1)");
        Assert.Contains(tokens, x => x.Kind == ZipLangTokenKind.Identifier && x.Value == "createfolder");
        Assert.Equal(ZipLangTokenKind.EndOfFile, tokens[^1].Kind);
    }
    [Fact]
    public void KeepsRuSuffixInsideIdentifierWithoutChangingSubtraction()
    {
        var tokens = ZipLangLexer.Tokenize("total-ru = price-ru - discount");
        Assert.Equal("total-ru", tokens[0].Value);
        Assert.Equal(ZipLangTokenKind.Minus, tokens[3].Kind);
        Assert.Equal("discount", tokens[4].Value);
    }

    [Fact]
    public void TracksSourceLocationForRuIdentifier()
    {
        var token = ZipLangLexer.Tokenize("first-ru\nsecond-ru")[0];
        Assert.Equal(1, token.StartLine);
        Assert.Equal(1, token.StartColumn);
        Assert.Equal(9, token.EndColumn);
    }

    [Theory]
    [InlineData("name-ru2", "ru2")]
    [InlineData("name-ru_suffix", "ru_suffix")]
    public void DoesNotConsumeRuSuffixWhenIdentifierContinues(string source, string remainder)
    {
        var tokens = ZipLangLexer.Tokenize(source);

        Assert.Equal("name", tokens[0].Value);
        Assert.Equal(ZipLangTokenKind.Minus, tokens[1].Kind);
        Assert.Equal(remainder, tokens[2].Value);
    }

}

