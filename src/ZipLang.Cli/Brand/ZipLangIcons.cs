using System.Reflection;

internal static class ZipLangIcons
{
    private static readonly Lazy<string> AvatarDataUri = new(LoadAvatarDataUri, LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly IReadOnlyDictionary<string, string> Paths = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["dashboard"] = "<path d=\"M3 3v18h18\"/><path d=\"M18 17V9M13 17V5M8 17v-3\"/>",
        ["community"] = "<path d=\"M16 21v-2a4 4 0 0 0-4-4H8a4 4 0 0 0-4 4v2\"/><circle cx=\"10\" cy=\"7\" r=\"4\"/><path d=\"M20 21v-2a4 4 0 0 0-3-3.87M16 3.13a4 4 0 0 1 0 7.75\"/>",
        ["download"] = "<path d=\"M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4\"/><path d=\"m7 10 5 5 5-5M12 15V3\"/>",
        ["external-link"] = "<path d=\"M15 3h6v6M10 14 21 3\"/><path d=\"M18 13v6a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2h6\"/>",
        ["refresh"] = "<path d=\"M20 7v5h-5M4 17v-5h5\"/><path d=\"M5.6 9a7 7 0 0 1 11.55-2.6L20 12M4 12l2.85 5.6A7 7 0 0 0 18.4 15\"/>",
        ["close"] = "<path d=\"m18 6-12 12M6 6l12 12\"/>",
        ["file"] = "<path d=\"M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z\"/><path d=\"M14 2v6h6M8 13h8M8 17h8\"/>",
        ["plus"] = "<path d=\"M12 5v14M5 12h14\"/>",
        ["folder"] = "<path d=\"M3 6a2 2 0 0 1 2-2h5l2 2h7a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z\"/>",
        ["archive"] = "<path d=\"M3 4h18v4H3zM5 8v12h14V8M10 12h4\"/>",
        ["package"] = "<path d=\"m12 3 9 5-9 5-9-5 9-5Z\"/><path d=\"M3 8v8l9 5 9-5V8M12 13v8\"/>",
        ["check"] = "<path d=\"m5 12 4 4L19 6\"/>",
        ["trash"] = "<path d=\"M3 6h18M8 6V4h8v2m3 0-1 14H6L5 6m4 4v6m6-6v6\"/>",
        ["search"] = "<circle cx=\"11\" cy=\"11\" r=\"7\"/><path d=\"m20 20-4-4\"/>",
        ["settings"] = "<circle cx=\"12\" cy=\"12\" r=\"3\"/><path d=\"m19.4 15 .1.1 1.4 1.1-1.4 2.4-1.7-.7a8 8 0 0 1-1.7 1l-.3 1.8h-2.8l-.3-1.8a8 8 0 0 1-1.7-1l-1.7.7-1.4-2.4 1.4-1.1a8 8 0 0 1 0-2l-1.4-1.1 1.4-2.4 1.7.7a8 8 0 0 1 1.7-1l.3-1.8h2.8l.3 1.8a8 8 0 0 1 1.7 1l1.7-.7 1.4 2.4-1.4 1.1a8 8 0 0 1 0 2Z\"/>"
    };

    public static string ApplyToWorkspace(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        html = html.Replace("{{avatar}}", AvatarDataUri.Value, StringComparison.Ordinal);
        foreach (var (name, path) in Paths)
            html = html.Replace("{{icon:" + name + "}}", Render(path), StringComparison.Ordinal);
        return html;
    }

    private static string Render(string path) =>
        "<svg class=\"zl-icon\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"1.8\" stroke-linecap=\"round\" stroke-linejoin=\"round\" aria-hidden=\"true\">" +
        path + "</svg>";

    private static string LoadAvatarDataUri()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ZipLang.Brand.Avatar.svg")
            ?? throw new InvalidOperationException("Embedded ZipLang avatar asset is missing.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return "data:image/svg+xml;base64," + Convert.ToBase64String(memory.ToArray());
    }
}