public sealed class ZipLangParseException : Exception
{
    public string FileName { get; }
    public int Line { get; }
    public int Column { get; }

    public ZipLangParseException(string fileName, int line, int column, string message)
        : base($"{fileName}:{line}:{column}: {message}")
    {
        FileName = fileName;
        Line = line;
        Column = column;
    }
}

/// <summary>
/// Parser for the currently documented 0.2.2 syntax. It produces an AST but
/// intentionally does not introduce expression evaluation or new language
/// constructs. The legacy interpreter remains responsible for execution.
/// </summary>
public sealed class ZipLangParser
{
    private static readonly HashSet<string> RootAssignments = new(StringComparer.Ordinal)
    {
        "namezip", "theme", "output", "github", "buttondownloadzip"
    };

    private static readonly HashSet<string> UiElements = new(StringComparer.Ordinal)
    {
        "window", "button", "embed", "card", "image", "video", "link", "badge"
    };

    private readonly string _fileName;
    private readonly List<SourceLine> _lines;
    private readonly IReadOnlyList<ZipLangToken> _tokens;
    private int _position;

    private ZipLangParser(string source, string fileName)
    {
        _fileName = string.IsNullOrWhiteSpace(fileName) ? "<memory>" : fileName;
        _tokens = ZipLangLexer.Tokenize(source, _fileName);
        _lines = BuildLines(_tokens);
    }

    public static ZipLangParseResult Parse(string source, string fileName = "<memory>")
    {
        var parser = new ZipLangParser(source, fileName);
        var statements = parser.ParseStatements(0, uiContext: false);
        if (parser._position < parser._lines.Count)
        {
            var line = parser._lines[parser._position];
            parser.Throw(line.Tokens[0], "Unexpected indentation or closing brace.");
        }

        return new ZipLangParseResult(new ZipLangProgramSyntax(statements, CountLines(source)), parser._tokens);
    }

    private List<ZipLangStatementSyntax> ParseStatements(int indent, bool uiContext)
    {
        var statements = new List<ZipLangStatementSyntax>();

        while (_position < _lines.Count)
        {
            var line = _lines[_position];
            if (line.Tokens.Count == 0)
            {
                _position++;
                continue;
            }

            if (IsClosingBrace(line))
                break;

            if (line.Indent < indent)
                break;

            if (line.Indent > indent)
                Throw(line.Tokens[0], "Unexpected indentation. A parent declaration must open a block.");

            _position++;
            statements.Add(ParseStatement(line, uiContext));
        }

        return statements;
    }

    private ZipLangStatementSyntax ParseStatement(SourceLine line, bool uiContext)
    {
        var tokens = line.Tokens;
        var first = tokens[0];

        if (first.Kind != ZipLangTokenKind.Identifier)
            Throw(first, "A statement must begin with a directive or UI element name.");

        var name = first.Value;

        if (name == "divider")
        {
            RequireCount(tokens, 1, "divider does not accept arguments.");
            return new ZipLangCommandSyntax(name, [], first.StartLine, first.StartColumn);
        }

        if (name is "createfolder" or "createfile")
        {
            RequireCount(tokens, 2, $"{name} requires one quoted path.");
            RequireKind(tokens[1], ZipLangTokenKind.String, $"{name} requires a quoted path.");
            return new ZipLangCommandSyntax(name, [tokens[1]], first.StartLine, first.StartColumn);
        }

        if (name == "addfile")
        {
            if (tokens.Count != 4 || tokens[1].Kind != ZipLangTokenKind.String ||
                tokens[2].Kind != ZipLangTokenKind.Equals ||
                tokens[3].Kind is not (ZipLangTokenKind.String or ZipLangTokenKind.MultilineString))
                Throw(first, "addfile syntax is: addfile \"path\" = \"content\".");

            return new ZipLangCommandSyntax(name, tokens.Skip(1).ToArray(), first.StartLine, first.StartColumn);
        }

        if (name is "text" or "input")
        {
            RequireCount(tokens, 2, $"{name} requires one quoted value.");
            RequireKind(tokens[1], ZipLangTokenKind.String, $"{name} requires one quoted value.");
            return new ZipLangCommandSyntax(name, [tokens[1]], first.StartLine, first.StartColumn);
        }

        if (UiElements.Contains(name))
            return ParseUiElement(line);

        if (tokens.Count >= 3 && tokens[1].Kind == ZipLangTokenKind.Equals)
        {
            if (name is "codezip" or "ui" && tokens[2].Kind == ZipLangTokenKind.LeftBrace)
                return ParseBracedBlock(line, name);

            if (tokens.Count != 3 || !IsLiteral(tokens[2]))
                Throw(first, $"'{name}' assignment requires exactly one literal value.");

            if (!RootAssignments.Contains(name) && !uiContext)
                Throw(first, $"Unknown ZipLang directive '{name}'.");

            return new ZipLangAssignmentSyntax(name, tokens[2], first.StartLine, first.StartColumn);
        }

        Throw(first, $"Unknown ZipLang directive '{name}'.");
        throw new InvalidOperationException("Unreachable parser state.");
    }

    private ZipLangStatementSyntax ParseUiElement(SourceLine line)
    {
        var tokens = line.Tokens;
        var name = tokens[0].Value;
        var hasColon = tokens[^1].Kind == ZipLangTokenKind.Colon;
        var labelIndex = 1;
        if (tokens.Count < 2 || tokens[labelIndex].Kind != ZipLangTokenKind.String)
            Throw(tokens[0], $"{name} requires a quoted label or source.");

        if (tokens.Count != (hasColon ? 3 : 2))
            Throw(tokens[0], $"Unexpected tokens after the {name} label.");

        if (name == "window" && !hasColon)
            Throw(tokens[0], "window declarations must end with ':'.");

        var hasIndentedBody = _position < _lines.Count && _lines[_position].Indent > line.Indent;
        var hasBody = hasColon || hasIndentedBody;
        var children = new List<ZipLangStatementSyntax>();
        if (hasBody)
        {
            if (!hasIndentedBody)
                Throw(tokens[0], $"{name} block requires an indented body.");
            var childIndent = _lines[_position].Indent;
            children = ParseStatements(childIndent, uiContext: true);
            if (children.Count == 0)
                Throw(tokens[0], $"{name} block cannot be empty.");
        }

        return new ZipLangUiElementSyntax(name, tokens[labelIndex], children, tokens[0].StartLine, tokens[0].StartColumn);
    }

    private ZipLangStatementSyntax ParseBracedBlock(SourceLine openingLine, string name)
    {
        var open = openingLine.Tokens[2];
        if (openingLine.Tokens.Count != 3)
            Throw(open, $"Unexpected tokens after the opening '{name}' brace.");

        var body = new List<ZipLangStatementSyntax>();
        var closed = false;

        while (_position < _lines.Count)
        {
            var line = _lines[_position];
            _position++;

            if (IsClosingBrace(line))
            {
                if (line.Tokens.Count > 2 ||
                    (line.Tokens.Count == 2 && line.Tokens[1].Kind != ZipLangTokenKind.Comma))
                    Throw(line.Tokens[0], "Unexpected tokens after closing brace.");
                closed = true;
                break;
            }

            if (line.Tokens.Count == 0)
                continue;

            if (name == "codezip")
                body.Add(ParseCodeZipEntry(line));
            else
                body.Add(ParseBraceProperty(line));
        }

        if (!closed)
            Throw(open, $"Missing closing '}}' for {name} block.");

        return new ZipLangBlockSyntax(name, body, true, openingLine.Tokens[0].StartLine, openingLine.Tokens[0].StartColumn);
    }

    private ZipLangStatementSyntax ParseCodeZipEntry(SourceLine line)
    {
        var tokens = line.Tokens;
        if (tokens.Count is not (3 or 4) ||
            tokens[0].Kind != ZipLangTokenKind.String ||
            tokens[1].Kind != ZipLangTokenKind.Colon ||
            tokens[2].Kind is not (ZipLangTokenKind.String or ZipLangTokenKind.MultilineString) ||
            (tokens.Count == 4 && tokens[3].Kind != ZipLangTokenKind.Comma))
            Throw(tokens[0], "codezip entries must use \"relative/path\": \"content\".");

        return new ZipLangCodeZipEntrySyntax(tokens[0].Value, tokens[2], tokens[0].StartLine, tokens[0].StartColumn);
    }

    private ZipLangStatementSyntax ParseBraceProperty(SourceLine line)
    {
        var tokens = line.Tokens;
        if (tokens.Count != 3 || tokens[0].Kind != ZipLangTokenKind.Identifier ||
            tokens[1].Kind != ZipLangTokenKind.Equals || !IsLiteral(tokens[2]))
            Throw(tokens[0], "ui block properties must use name = literal-value.");

        return new ZipLangAssignmentSyntax(tokens[0].Value, tokens[2], tokens[0].StartLine, tokens[0].StartColumn);
    }

    private static List<SourceLine> BuildLines(IReadOnlyList<ZipLangToken> tokens)
    {
        var lines = new List<SourceLine>();
        var current = new List<ZipLangToken>();
        var indent = 0;
        var lineNumber = 1;

        foreach (var token in tokens)
        {
            switch (token.Kind)
            {
                case ZipLangTokenKind.Indent:
                    indent++;
                    lineNumber = token.StartLine;
                    break;
                case ZipLangTokenKind.Dedent:
                    indent = Math.Max(0, indent - 1);
                    lineNumber = token.StartLine;
                    break;
                case ZipLangTokenKind.NewLine:
                    if (current.Count > 0)
                        lines.Add(new SourceLine(indent, current.ToArray(), current[0].StartLine));
                    current.Clear();
                    lineNumber = token.EndLine;
                    break;
                case ZipLangTokenKind.EndOfFile:
                    if (current.Count > 0)
                        lines.Add(new SourceLine(indent, current.ToArray(), current[0].StartLine));
                    current.Clear();
                    break;
                default:
                    current.Add(token);
                    lineNumber = token.StartLine;
                    break;
            }
        }

        return lines;
    }

    private static bool IsClosingBrace(SourceLine line) =>
        line.Tokens.Count > 0 && line.Tokens[0].Kind == ZipLangTokenKind.RightBrace;

    private static bool IsLiteral(ZipLangToken token) =>
        token.Kind is ZipLangTokenKind.String or ZipLangTokenKind.MultilineString or ZipLangTokenKind.Number ||
        (token.Kind == ZipLangTokenKind.Identifier && token.Value is "True" or "False" or "true" or "false");

    private void RequireCount(IReadOnlyList<ZipLangToken> tokens, int count, string message)
    {
        if (tokens.Count != count)
            Throw(tokens[0], message);
    }

    private void RequireKind(ZipLangToken token, ZipLangTokenKind kind, string message)
    {
        if (token.Kind != kind)
            Throw(token, message);
    }

    private void Throw(ZipLangToken token, string message) =>
        throw new ZipLangParseException(_fileName, token.StartLine, token.StartColumn, message);

    private static int CountLines(string source) =>
        source.Length == 0 ? 1 : source.Count(c => c == '\n') + (source.EndsWith('\n') ? 0 : 1);

    private sealed record SourceLine(int Indent, IReadOnlyList<ZipLangToken> Tokens, int Number);
}
