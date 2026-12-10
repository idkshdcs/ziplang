internal static class ZipLangVersion
{
    public static string Current { get; } = Load();

    private static string Load()
    {
        using var stream = typeof(ZipLangVersion).Assembly.GetManifestResourceStream("ZipLang.Version.txt")
            ?? throw new InvalidOperationException("ZipLang VERSION resource is missing.");
        using var reader = new StreamReader(stream);
        var version = reader.ReadToEnd().Trim();
        if (string.IsNullOrWhiteSpace(version))
            throw new InvalidOperationException("ZipLang VERSION resource is empty.");
        return version;
    }
}
