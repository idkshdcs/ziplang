using System.Reflection;

internal static class WorkspaceAssets
{
    private static readonly Lazy<string> HtmlPage = new(LoadHtmlPage, LazyThreadSafetyMode.ExecutionAndPublication);

    public static string Html => HtmlPage.Value;

    private static string LoadHtmlPage()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ZipLang.Workspace.index.html")
            ?? throw new InvalidOperationException("Embedded ZipLang Workspace page is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
