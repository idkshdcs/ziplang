using System.Text.RegularExpressions;

static class ZipLangSyntax
{
    private static readonly Regex Assignment = new(@"^[A-Za-z_][A-Za-z0-9_]*\\s*=", RegexOptions.Compiled);
    private static readonly Regex FileCommand = new(@"^(createfolder|createfile)\\s+.+$", RegexOptions.Compiled);
    private static readonly Regex AddFile = new(@"^addfile\\s+.+?\\s*=\\s*.+$", RegexOptions.Compiled);

    public static async Task CheckAsync(string path)
    {
        var lines = await File.ReadAllLinesAsync(path);
        var tripleQuote = false;
        var blockIndent = -1;
        var blockKind = "";
        for (var i = 0; i < lines.Length; i++)
        {
            var raw = lines[i];
            var trimmed = raw.Trim();
            if (trimmed.Length == 0) continue;

            if (tripleQuote)
            {
                if (trimmed.Contains("\\"\\"\\"")) tripleQuote = false;
                continue;
            }

            var code = StripComment(trimmed);
            if (code.Length == 0) continue;
            var indent = raw.Length - raw.TrimStart().Length;

            if (code.StartsWith("addfile ", StringComparison.Ordinal) ||
                (code.StartsWith("\\\"", StringComparison.Ordinal) && blockKind == "codezip"))
            {
                if (code.Contains("\\"\\"\\"")) tripleQuote = true;
                continue;
            }

            if (code.StartsWith("codezip", StringComparison.Ordinal) && code.EndsWith('{'))
            {
                blockKind = "codezip";
                blockIndent = indent;
                continue;
            }
            if (code.StartsWith("ui", StringComparison.Ordinal) && code.EndsWith('{'))
            {
                blockKind = "ui";
                blockIndent = indent;
                continue;
            }
            if (code == "}" || code == "},")
            {
                blockKind = "";
                blockIndent = -1;
                continue;
            }

            if (blockKind.Length > 0 && indent <= blockIndent)
            {
                blockKind = "";
                blockIndent = -1;
            }

            if (blockKind == "codezip")
            {
                if (!Regex.IsMatch(code, @"^""[^""]+""\\s*:\\s*.+,?$"))
                    throw Error(i + 1, "codezip yêu cầu key dạng \\"path\\": value.");
                continue;
            }

            if (blockKind == "ui")
            {
                if (!Assignment.IsMatch(code))
                    throw Error(i + 1, "ui block chỉ nhận thuộc tính dạng name = value.");
                continue;
            }

            if (indent > 0)
                throw Error(i + 1, "Thụt lề không hợp lệ: chỉ dùng thụt lề bên trong window/button/embed/card.");

            if (code.StartsWith("namezip", StringComparison.Ordinal) ||
                code.StartsWith("buttondownloadzip", StringComparison.Ordinal) ||
                code.StartsWith("theme =", StringComparison.Ordinal) ||
                code.StartsWith("ui =", StringComparison.Ordinal) ||
                code.StartsWith("output =", StringComparison.Ordinal) ||
                code.StartsWith("github =", StringComparison.Ordinal) ||
                code.StartsWith("githubimport", StringComparison.Ordinal) ||
                code.StartsWith("githubpush", StringComparison.Ordinal))
            {
                if (!code.Contains('=')) throw Error(i + 1, "Thiếu dấu '=' trong phép gán.");
                continue;
            }

            if (FileCommand.IsMatch(code) || AddFile.IsMatch(code) ||
                IsUiElement(code) || code.StartsWith("text ", StringComparison.Ordinal))
            {
                if (code.StartsWith("addfile ", StringComparison.Ordinal) && code.Contains("\\"\\"\\""))
                    tripleQuote = true;
                continue;
            }

            throw Error(i + 1, $"Không nhận diện được câu lệnh '{code}'.");
        }

        if (tripleQuote) throw Error(lines.Length, "Chuỗi nhiều dòng thiếu dấu đóng triple-quote.");
    }

    private static bool IsUiElement(string line) =>
        (line.StartsWith("window ", StringComparison.Ordinal) ||
         line.StartsWith("button ", StringComparison.Ordinal) ||
         line.StartsWith("embed ", StringComparison.Ordinal) ||
         line.StartsWith("card ", StringComparison.Ordinal) ||
         line.StartsWith("input ", StringComparison.Ordinal)) &&
        (line.EndsWith(':') || !line.StartsWith("window ", StringComparison.Ordinal));

    private static string StripComment(string line)
    {
        var quote = '\\0';
        var escaped = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (escaped) { escaped = false; continue; }
            if (c == '\\\\' && quote != '\\0') { escaped = true; continue; }
            if ((c == '"' || c == '\\'') && (quote == '\\0' || quote == c))
            {
                quote = quote == '\\0' ? c : '\\0';
                continue;
            }
            if (c == '#' && quote == '\\0') return line[..i].TrimEnd();
        }
        return line;
    }

    private static Exception Error(int line, string message) =>
        new InvalidOperationException($"ZipLang syntax error at line {line}: {message}");
}
