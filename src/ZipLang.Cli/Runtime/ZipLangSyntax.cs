static class ZipLangSyntax
{
    public static async Task CheckAsync(string path)
    {
        var source = await File.ReadAllTextAsync(path);
        try
        {
            _ = ZipLangParser.Parse(source, path);
        }
        catch (ZipLangLexException ex)
        {
            throw new InvalidOperationException(
                $"ZipLang syntax error at line {ex.Line}, column {ex.Column}: {ex.Message}", ex);
        }
        catch (ZipLangParseException ex)
        {
            throw new InvalidOperationException(
                $"ZipLang syntax error at line {ex.Line}, column {ex.Column}: {ex.Message}", ex);
        }
    }
}
