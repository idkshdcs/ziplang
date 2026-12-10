/// <summary>
/// A semantic pass for the v0.3 variable model. It is intentionally separate
/// from the v0.2.2 declarative project parser so existing projects keep working.
/// Variables are declared and referenced with the mandatory -ru suffix.
/// </summary>
public sealed class ZipLangSemanticAnalyzer
{
    private static readonly HashSet<string> LanguageWords = new(StringComparer.Ordinal)
    {
        "input", "output", "re", "rit", "rep", "riot", "ru", "calcutol",
        "True", "False", "true", "false", "number", "string", "boolean", "any"
    };

    public ZipLangSemanticResult Analyze(
        IReadOnlyList<ZipLangToken> tokens,
        string fileName = "<memory>",
        bool requireExplicitTypes = false)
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
                    IsPropertyName(tokens, index) ||
                    IsTypeName(tokens, index))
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
                if (tokens[index + 1].Kind == ZipLangTokenKind.Equals)
                {
                    // In the typed v0.3 pipeline, an untyped assignment to an
                    // already-declared name is reassignment. Preserve the legacy
                    // analyzer's duplicate-declaration behavior when types are optional.
                    if (requireExplicitTypes &&
                        declarations.TryGetValue(variableName, out var existing) &&
                        existing.Index < index)
                        continue;

                    if (requireExplicitTypes)
                        continue;

                    if (!declarations.TryAdd(variableName, (token, index)))
                        diagnostics.Add(new ZipLangDiagnostic(
                            "405-zipland", fileName, token.StartLine, token.StartColumn,
                            $"Variable '{variableName}-ru' is already declared."));
                    continue;
                }

                var typeToken = tokens[index + 2];
                if (typeToken.Kind != ZipLangTokenKind.Identifier ||
                    typeToken.Value is not ("number" or "string" or "boolean" or "any"))
                {
                    diagnostics.Add(new ZipLangDiagnostic(
                        "408-zipland", fileName, typeToken.StartLine, typeToken.StartColumn,
                        "Unsupported type. Use number, string, boolean, or any."));
                    continue;
                }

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

            var isDeclaration = IsDeclaration(tokens, index);
            var variableName = token.Value[..^3];

            if (isDeclaration &&
                declarations.TryGetValue(variableName, out var ownDeclaration) &&
                ownDeclaration.Index == index)
                continue;

            if (isDeclaration &&
                tokens[index + 1].Kind == ZipLangTokenKind.Equals &&
                !declarations.ContainsKey(variableName))
            {
                diagnostics.Add(new ZipLangDiagnostic(
                    "407-zipland", fileName, token.StartLine, token.StartColumn,
                    $"Variable '{token.Value}' requires an explicit type, e.g. {token.Value}: number = 0."));
                continue;
            }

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
        if (index + 1 >= tokens.Count)
            return false;

        var assignmentIndex = tokens[index + 1].Kind == ZipLangTokenKind.Colon
            ? index + 3
            : index + 1;
        if (assignmentIndex >= tokens.Count || tokens[assignmentIndex].Kind != ZipLangTokenKind.Equals)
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

    private static bool IsTypeName(IReadOnlyList<ZipLangToken> tokens, int index) =>
        index >= 2 &&
        tokens[index - 1].Kind == ZipLangTokenKind.Colon &&
        tokens[index - 2].Value.EndsWith("-ru", StringComparison.Ordinal);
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
