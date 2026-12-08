public abstract record ZipLangSyntaxNode(int Line, int Column);

public sealed record ZipLangProgramSyntax(
    IReadOnlyList<ZipLangStatementSyntax> Statements,
    int SourceLineCount = 0) : ZipLangSyntaxNode(1, 1);

public abstract record ZipLangStatementSyntax(int Line, int Column) : ZipLangSyntaxNode(Line, Column);

public sealed record ZipLangAssignmentSyntax(
    string Name,
    ZipLangToken Value,
    int SourceLine,
    int SourceColumn) : ZipLangStatementSyntax(SourceLine, SourceColumn);

public sealed record ZipLangCommandSyntax(
    string Name,
    IReadOnlyList<ZipLangToken> Arguments,
    int SourceLine,
    int SourceColumn) : ZipLangStatementSyntax(SourceLine, SourceColumn);

public sealed record ZipLangUiElementSyntax(
    string Name,
    ZipLangToken? Label,
    IReadOnlyList<ZipLangStatementSyntax> Children,
    int SourceLine,
    int SourceColumn) : ZipLangStatementSyntax(SourceLine, SourceColumn);

public sealed record ZipLangBlockSyntax(
    string Name,
    IReadOnlyList<ZipLangStatementSyntax> Statements,
    bool IsBraced,
    int SourceLine,
    int SourceColumn) : ZipLangStatementSyntax(SourceLine, SourceColumn);

public sealed record ZipLangCodeZipEntrySyntax(
    string Path,
    ZipLangToken Content,
    int SourceLine,
    int SourceColumn) : ZipLangStatementSyntax(SourceLine, SourceColumn);

public sealed record ZipLangParseResult(
    ZipLangProgramSyntax Program,
    IReadOnlyList<ZipLangToken> Tokens);
