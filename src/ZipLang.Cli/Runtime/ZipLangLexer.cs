using System.Text;

public sealed class ZipLangLexException : Exception
{
    public string FileName { get; }
    public int Line { get; }
    public int Column { get; }

    public ZipLangLexException(string fileName, int line, int column, string message)
        : base($"{fileName}:{line}:{column}: {message}")
    {
        FileName = fileName;
        Line = line;
        Column = column;
    }
}

/// <summary>
/// Source-aware lexer for the v0.3 language pipeline. This lexer is introduced
/// alongside the 0.2.2 runtime; it does not replace the production checker or
/// interpreter until the parser migration is complete.
/// </summary>
public sealed class ZipLangLexer
{
    private readonly string _source;
    private readonly string _fileName;
    private readonly List<ZipLangToken> _tokens = [];
    private readonly Stack<int> _indents = new();
    private int _index;
    private int _line = 1;
    private int _column = 1;
    private bool _atLineStart = true;

    private ZipLangLexer(string source, string fileName)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _fileName = string.IsNullOrWhiteSpace(fileName) ? "<memory>" : fileName;
        _indents.Push(0);
    }

    public static IReadOnlyList<ZipLangToken> Tokenize(string source, string fileName = "<memory>") =>
        new ZipLangLexer(source, fileName).Run();

    private IReadOnlyList<ZipLangToken> Run()
    {
        while (!AtEnd)
        {
            if (_atLineStart && ProcessIndentation())
                continue;

            if (AtEnd)
                break;

            var c = Current;
            if (c is ' ' or '\f')
            {
                Advance();
                continue;
            }

            if (c == '\t')
                Throw("Tab characters are not allowed; use spaces for indentation.");

            if (c is '\r' or '\n')
            {
                EmitPoint(ZipLangTokenKind.NewLine, "\\n");
                ConsumeNewLine();
                _atLineStart = true;
                continue;
            }

            if (c == '#')
            {
                SkipComment();
                continue;
            }

            if (c is '\'' or '"')
            {
                ReadString();
                continue;
            }

            if (IsIdentifierStart(c))
            {
                ReadIdentifier();
                continue;
            }

            if (char.IsDigit(c))
            {
                ReadNumber();
                continue;
            }

            ReadPunctuation();
        }

        if (_tokens.Count > 0 && _tokens[^1].Kind is not (ZipLangTokenKind.NewLine or ZipLangTokenKind.Dedent))
            EmitPoint(ZipLangTokenKind.NewLine, "\\n");

        while (_indents.Count > 1)
        {
            _indents.Pop();
            EmitPoint(ZipLangTokenKind.Dedent, "");
        }

        EmitPoint(ZipLangTokenKind.EndOfFile, "");
        return _tokens;
    }

    private bool ProcessIndentation()
    {
        var startLine = _line;
        var startColumn = _column;
        var width = 0;

        while (!AtEnd && Current is ' ' or '\t')
        {
            if (Current == '\t')
                throw Error("Tab characters are not allowed; use spaces for indentation.");
            Advance();
            width++;
        }

        if (AtEnd)
            return true;

        // Blank and comment-only lines do not affect the indentation stack.
        if (Current is '\r' or '\n' or '#')
        {
            if (Current == '#')
                SkipComment();
            if (!AtEnd && Current is '\r' or '\n')
                ConsumeNewLine();
            return true;
        }

        var currentIndent = _indents.Peek();
        if (width > currentIndent)
        {
            _indents.Push(width);
            _tokens.Add(new ZipLangToken(ZipLangTokenKind.Indent, "", "", startLine, startColumn, _line, _column));
        }
        else if (width < currentIndent)
        {
            while (_indents.Count > 1 && width < _indents.Peek())
            {
                _indents.Pop();
                _tokens.Add(new ZipLangToken(ZipLangTokenKind.Dedent, "", "", startLine, startColumn, _line, _column));
            }

            if (width != _indents.Peek())
                throw Error("Indentation does not match an earlier block level.");
        }

        _atLineStart = false;
        return false;
    }

    private void ReadIdentifier()
    {
        var start = Mark();
        while (!AtEnd && IsIdentifierPart(Current))
            Advance();

        // Treat the required variable marker as part of the identifier.
        if (!AtEnd && Current == '-' && Peek(1) == 'r' && Peek(2) == 'u' &&
            !IsIdentifierPart(Peek(3)))
        {
            Advance();
            Advance();
            Advance();
        }

        Emit(ZipLangTokenKind.Identifier, start, Slice(start.Index, _index));
    }

    private void ReadNumber()
    {
        var start = Mark();
        while (!AtEnd && char.IsDigit(Current))
            Advance();

        if (!AtEnd && Current == '.' && Peek(1) is >= '0' and <= '9')
        {
            Advance();
            while (!AtEnd && char.IsDigit(Current))
                Advance();
        }

        Emit(ZipLangTokenKind.Number, start, Slice(start.Index, _index));
    }

    private void ReadString()
    {
        var start = Mark();
        var quote = Current;
        var multiline = quote == '"' && Peek(1) == '"' && Peek(2) == '"';
        var delimiterLength = multiline ? 3 : 1;

        for (var n = 0; n < delimiterLength; n++)
            Advance();

        var contentStart = _index;
        while (!AtEnd)
        {
            if (multiline)
            {
                if (Current == '"' && Peek(1) == '"' && Peek(2) == '"')
                {
                    var content = Slice(contentStart, _index);
                    for (var n = 0; n < 3; n++)
                        Advance();
                    Emit(multiline ? ZipLangTokenKind.MultilineString : ZipLangTokenKind.String, start, Slice(start.Index, _index), content);
                    return;
                }

                AdvanceMultilineCharacter();
                continue;
            }

            if (Current is '\r' or '\n')
                throw Error("String literal is not closed before the end of the line.");

            if (Current == '\\')
            {
                Advance();
                if (AtEnd)
                    break;
                if (Current is '\r' or '\n')
                    throw Error("A string escape cannot continue onto another line.");
                Advance();
                continue;
            }

            if (Current == quote)
            {
                var content = DecodeEscapes(Slice(contentStart, _index));
                Advance();
                Emit(ZipLangTokenKind.String, start, Slice(start.Index, _index), content);
                return;
            }

            Advance();
        }

        throw new ZipLangLexException(_fileName, start.Line, start.Column,
            multiline ? "Multiline string is missing its closing triple quote." : "String literal is not closed.");
    }

    private static string DecodeEscapes(string value)
    {
        var builder = new StringBuilder(value.Length);
        for (var index = 0; index < value.Length; index++)
        {
            var current = value[index];
            if (current != '\\' || index + 1 >= value.Length)
            {
                builder.Append(current);
                continue;
            }

            var escaped = value[++index];
            builder.Append(escaped switch
            {
                'n' => '\n',
                'r' => '\r',
                't' => '\t',
                '0' => '\0',
                '\\' => '\\',
                '"' => '"',
                '\'' => '\'',
                _ => '\\'
            });
            if (escaped is not ('n' or 'r' or 't' or '0' or '\\' or '"' or '\''))
                builder.Append(escaped);
        }
        return builder.ToString();
    }

    private void ReadPunctuation()
    {
        var start = Mark();
        var two = new string([Current, Peek(1)]);
        var pairKind = two switch
        {
            ":}" => ZipLangTokenKind.RepTerminator,
            "==" => ZipLangTokenKind.EqualEqual,
            "!=" => ZipLangTokenKind.BangEqual,
            "<=" => ZipLangTokenKind.LessEqual,
            ">=" => ZipLangTokenKind.GreaterEqual,
            "&&" => ZipLangTokenKind.AndAnd,
            "||" => ZipLangTokenKind.OrOr,
            "**" => ZipLangTokenKind.Power,
            "//" => ZipLangTokenKind.FloorDivide,
            "->" => ZipLangTokenKind.Arrow,
            _ => (ZipLangTokenKind?)null
        };

        if (pairKind.HasValue)
        {
            Advance();
            Advance();
            Emit(pairKind.Value, start, two);
            return;
        }

        var kind = Current switch
        {
            '{' => ZipLangTokenKind.LeftBrace,
            '}' => ZipLangTokenKind.RightBrace,
            '(' => ZipLangTokenKind.LeftParen,
            ')' => ZipLangTokenKind.RightParen,
            '[' => ZipLangTokenKind.LeftBracket,
            ']' => ZipLangTokenKind.RightBracket,
            ':' => ZipLangTokenKind.Colon,
            ',' => ZipLangTokenKind.Comma,
            '.' => ZipLangTokenKind.Dot,
            '=' => ZipLangTokenKind.Equals,
            '+' => ZipLangTokenKind.Plus,
            '-' => ZipLangTokenKind.Minus,
            '*' => ZipLangTokenKind.Star,
            '/' => ZipLangTokenKind.Slash,
            '%' => ZipLangTokenKind.Percent,
            '!' => ZipLangTokenKind.Bang,
            '<' => ZipLangTokenKind.Less,
            '>' => ZipLangTokenKind.Greater,
            _ => (ZipLangTokenKind?)null
        };

        var tokenKind = kind ?? throw Error($"Unexpected character '{Current}'.");

        var lexeme = Current.ToString();
        Advance();
        Emit(tokenKind, start, lexeme);
    }

    private void SkipComment()
    {
        while (!AtEnd && Current is not ('\r' or '\n'))
            Advance();
    }

    private void ConsumeNewLine()
    {
        if (Current == '\r')
        {
            Advance();
            if (!AtEnd && Current == '\n')
                Advance();
        }
        else
        {
            Advance();
        }

        _line++;
        _column = 1;
        _atLineStart = true;
    }

    private void AdvanceMultilineCharacter()
    {
        if (Current == '\r')
        {
            _index++;
            if (!AtEnd && Current == '\n')
                _index++;
            _line++;
            _column = 1;
            return;
        }

        if (Current == '\n')
        {
            _index++;
            _line++;
            _column = 1;
            return;
        }

        Advance();
    }

    private void Advance()
    {
        _index++;
        _column++;
    }

    private void Emit(ZipLangTokenKind kind, SourceMark start, string lexeme, string? value = null) =>
        _tokens.Add(new ZipLangToken(kind, lexeme, value ?? lexeme, start.Line, start.Column, _line, _column));

    private void EmitPoint(ZipLangTokenKind kind, string value) =>
        _tokens.Add(new ZipLangToken(kind, value, value, _line, _column, _line, _column));

    private SourceMark Mark() => new(_index, _line, _column);
    private string Slice(int start, int end) => _source[start..end];
    private char Current => _source[_index];
    private char Peek(int offset) => _index + offset < _source.Length ? _source[_index + offset] : '\0';
    private bool AtEnd => _index >= _source.Length;
    private static bool IsIdentifierStart(char c) => c == '_' || char.IsAsciiLetter(c);
    private static bool IsIdentifierPart(char c) => IsIdentifierStart(c) || char.IsAsciiDigit(c);

    private void Throw(string message) => throw Error(message);
    private ZipLangLexException Error(string message) => new(_fileName, _line, _column, message);
    private readonly record struct SourceMark(int Index, int Line, int Column);
}
