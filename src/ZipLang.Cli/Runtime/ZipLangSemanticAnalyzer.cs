/// <summary>
/// A semantic pass for the v0.3 variable model. It is intentionally separate
/// from the v0.2.2 declarative project parser so existing projects keep working.
/// Variables are declared and referenced with the mandatory -ru suffix.
/// </summary>
public sealed class ZipLangSemanticAnalyzer
{
    private static readonly HashSet<string> LanguageWords = new(StringComparer.Ordinal)
    {
        "input", "output", "re", "rit", "rep", "riot", "ru",
        "True", "False", "true", "false"
    };

    public ZipLangSemanticResult Analyze(
        IReadOnlyList<ZipLangToken> tokens,
        string fileName = "<memory>")
    {
        ArgumentNullException.ThrowIfNull(tokens);
        fileName = string.IsNullOrWhiteSpace(fileName) ? "<memory>" : fileName;

        var diagnostics = new List<ZipLangDiagnostic>();
        var declarations = new Dictionary<string, (ZipLangToken Token, int Index)>(StringComparer.Ordinal);
        var identifiers = tokens
            .Select((token, index) => (token, index))
            .Where(item => item.token.Kind == ZipLangTokenKind.Identifier)
            .ToArray();

        foreach (var (token, index) in identifiers)
        {
            if (!token.Value.EndsWith("-ru", StringComparison.Ordinal))
            {
                if (LanguageWords.Contains(token.Value) ||
                    IsCallableName(tokens, index) ||
                    IsPropertyName(tokens, index))
                    continue;

                var isAssignment = IsDeclaration(tokens, index);

                diagnostics.Add(new ZipLangDiagnostic(
                    "404-zipland",
                    fileName,
                    token.StartLine,
                    token.StartColumn,
                    isAssignment
                        ? $"Variable declaration '{token.Value}' must end with -ru."
                        : $"Variable reference '{token.Value}' must end with -ru."));
                continue;
            }

            var variableName = token.Value[..^3];
            if (variableName.Length == 0)
            {
                diagnostics.Add(new ZipLangDiagnostic(
                    "404-zipland", fileName, token.StartLine, token.StartColumn,
                    "Variable name cannot be empty before -ru."));
                continue;
            }

            var isDeclaration = IsDeclaration(tokens, index);

            if (isDeclaration)
            {
                if (!declarations.TryAdd(variableName, (token, index)))
                {
                    diagnostics.Add(new ZipLangDiagnostic(
                        "405-zipland", fileName, token.StartLine, token.StartColumn,
                        $"Variable '{variableName}-ru' is already declared."));
                }
            }
        }

        foreach (var (token, index) in identifiers)
        {
            if (!token.Value.EndsWith("-ru", StringComparison.Ordinal))
                continue;

            var isDeclaration = index + 1 < tokens.Count &&
                tokens[index + 1].Kind == ZipLangTokenKind.Equals;

            if (isDeclaration)
                continue;

            var variableName = token.Value[..^3];
            if (variableName.Length > 0 &&
                (!declarations.TryGetValue(variableName, out var declaration) || declaration.Index > index))
            {
                diagnostics.Add(new ZipLangDiagnostic(
                    "406-zipland", fileName, token.StartLine, token.StartColumn,
                    $"Variable '{token.Value}' is used before it is declared."));
            }
        }

        return new ZipLangSemanticResult(diagnostics);
    }


    private static bool IsDeclaration(IReadOnlyList<ZipLangToken> tokens, int index)
    {
        if (index + 1 >= tokens.Count || tokens[index + 1].Kind != ZipLangTokenKind.Equals)
            return false;

        if (index == 0)
            return true;

        return tokens[index - 1].Kind is
            ZipLangTokenKind.NewLine or ZipLangTokenKind.Indent or
            ZipLangTokenKind.Dedent or ZipLangTokenKind.LeftBrace;
    }

    private static bool IsCallableName(IReadOnlyList<ZipLangToken> tokens, int index) =>
        index + 1 < tokens.Count && tokens[index + 1].Kind == ZipLangTokenKind.LeftParen;

    private static bool IsPropertyName(IReadOnlyList<ZipLangToken> tokens, int index) =>
        index > 0 && tokens[index - 1].Kind == ZipLangTokenKind.Dot;
}

public sealed record ZipLangDiagnostic(
    string Code,
    string FileName,
    int Line,
    int Column,
    string Message)
{
    public override string ToString() =>
        $"{FileName}:{Line}:{Column}: error {Code}: {Message}";
}

public sealed class ZipLangSemanticResult(IReadOnlyList<ZipLangDiagnostic> diagnostics)
{
    public IReadOnlyList<ZipLangDiagnostic> Diagnostics { get; } = diagnostics;
    public bool Success => Diagnostics.Count == 0;
}
