public enum ZipLangTokenKind
{
    Identifier,
    Number,
    String,
    MultilineString,
    NewLine,
    Indent,
    Dedent,
    LeftBrace,
    RightBrace,
    LeftParen,
    RightParen,
    LeftBracket,
    RightBracket,
    Colon,
    RepTerminator,
    Comma,
    Dot,
    Equals,
    Plus,
    Minus,
    Star,
    Slash,
    Percent,
    Bang,
    Less,
    Greater,
    EqualEqual,
    BangEqual,
    LessEqual,
    GreaterEqual,
    AndAnd,
    OrOr,
    Power,
    FloorDivide,
    Arrow,
    EndOfFile
}

/// <summary>
/// A token with a 1-based source location. End positions are exclusive.
/// Lexeme preserves the exact source text; Value contains the string body
/// for string tokens and otherwise matches Lexeme.
/// </summary>
public sealed record ZipLangToken(
    ZipLangTokenKind Kind,
    string Lexeme,
    string Value,
    int StartLine,
    int StartColumn,
    int EndLine,
    int EndColumn);
