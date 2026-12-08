using System.Text.RegularExpressions;

internal sealed class ZipLangIgnoreRules
{
    private static readonly HashSet<string> ExcludedDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", ".vs", "bin", "obj", "node_modules", ".venv", "venv",
        "__pycache__", ".pytest_cache", ".mypy_cache", ".ruff_cache", ".ssh", ".gnupg", ".aws"
    };

    private static readonly HashSet<string> AllowedEnvironmentExamples = new(StringComparer.OrdinalIgnoreCase)
    {
        ".env.example", ".env.sample", ".env.template"
    };

    private static readonly HashSet<string> SensitiveFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "id_rsa", "id_ed25519", "id_ecdsa", "id_dsa", ".npmrc", ".pypirc", ".netrc"
    };

    private static readonly HashSet<string> SensitiveExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pem", ".p12", ".pfx", ".key", ".jks", ".keystore"
    };

    private readonly IReadOnlyList<Regex> _patterns;

    private ZipLangIgnoreRules(IReadOnlyList<Regex> patterns) => _patterns = patterns;

    public static ZipLangIgnoreRules Load(string root)
    {
        var ignorePath = Path.Combine(root, ".ziplangignore");
        if (!File.Exists(ignorePath))
            return new ZipLangIgnoreRules([]);

        if ((File.GetAttributes(ignorePath) & FileAttributes.ReparsePoint) != 0)
            return new ZipLangIgnoreRules([]);

        var patterns = new List<Regex>();
        var lines = File.ReadAllLines(ignorePath);
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;
            if (line.StartsWith('!'))
                throw new InvalidOperationException($".ziplangignore line {i + 1}: negation patterns are not supported.");
            patterns.Add(CompilePattern(line, i + 1));
        }

        return new ZipLangIgnoreRules(patterns);
    }

    public bool ShouldExclude(string relativePath)
    {
        var normalized = relativePath.Replace('\\', '/').TrimStart('/');
        var parts = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            return true;

        if (parts.Any(ExcludedDirectories.Contains))
            return true;

        if (normalized.Equals(".ziplang/secret.key", StringComparison.OrdinalIgnoreCase))
            return true;

        foreach (var part in parts)
        {
            if (part.Equals(".env", StringComparison.OrdinalIgnoreCase) ||
                (part.StartsWith(".env.", StringComparison.OrdinalIgnoreCase) &&
                 !AllowedEnvironmentExamples.Contains(part)))
                return true;

            if (SensitiveFileNames.Contains(part))
                return true;

            if (SensitiveExtensions.Contains(Path.GetExtension(part)))
                return true;
        }

        return _patterns.Any(pattern => pattern.IsMatch(normalized));
    }

    private static Regex CompilePattern(string rawPattern, int lineNumber)
    {
        var pattern = rawPattern.Replace('\\', '/');
        var rooted = pattern.StartsWith('/');
        pattern = pattern.TrimStart('/').TrimEnd('/');
        if (pattern.Length == 0 ||
            pattern.Split('/').Any(part => part is "." or ".."))
            throw new InvalidOperationException($".ziplangignore line {lineNumber}: expected a relative path or glob pattern.");

        var escaped = Regex.Escape(pattern)
            .Replace(@"\*\*", ".*")
            .Replace(@"\*", "[^/]*")
            .Replace(@"\?", "[^/]");
        var prefix = rooted ? "^" : "(?:^|.*/)";
        var expression = prefix + escaped + "(?:/.*)?$";

        try
        {
            return new Regex(expression, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }
        catch (ArgumentException ex)
        {
            throw new InvalidOperationException($".ziplangignore line {lineNumber}: invalid pattern.", ex);
        }
    }
}
