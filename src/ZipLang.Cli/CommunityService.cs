using System.Net.Http.Headers;
using System.Text.Json;

static class CommunityService
{
    private static readonly HttpClient Client = CreateClient();
    public const string SubmitUrl = "https://github.com/idkshdcs/ziplang/issues/new?template=share-project.yml";

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ZipLang-Workspace", "0.2"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public static async Task<IReadOnlyList<CommunityProject>> GetProjectsAsync()
    {
        using var response = await Client.GetAsync("https://api.github.com/repos/idkshdcs/ziplang/issues?state=open&per_page=50");
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException("GitHub Community feed is unavailable (HTTP " + (int)response.StatusCode + ").");

        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var projects = new List<CommunityProject>();
        foreach (var issue in json.RootElement.EnumerateArray())
        {
            if (issue.TryGetProperty("pull_request", out _)) continue;
            var hasLabel = issue.TryGetProperty("labels", out var labels) &&
                labels.EnumerateArray().Any(label =>
                    label.TryGetProperty("name", out var name) &&
                    string.Equals(name.GetString(), "community-share", StringComparison.OrdinalIgnoreCase));
            if (!hasLabel) continue;

            var title = issue.TryGetProperty("title", out var titleNode) ? titleNode.GetString() ?? "Community project" : "Community project";
            var body = issue.TryGetProperty("body", out var bodyNode) ? bodyNode.GetString() ?? "" : "";
            var author = issue.TryGetProperty("user", out var userNode) && userNode.TryGetProperty("login", out var login)
                ? login.GetString() ?? "community member" : "community member";
            var url = issue.TryGetProperty("html_url", out var urlNode) ? urlNode.GetString() ?? "https://github.com/idkshdcs/ziplang/issues" : "https://github.com/idkshdcs/ziplang/issues";
            var created = issue.TryGetProperty("created_at", out var createdNode) && DateTimeOffset.TryParse(createdNode.GetString(), out var date)
                ? date : DateTimeOffset.UtcNow;
            projects.Add(new CommunityProject(title, ExtractDescription(body), author, url, created));
        }
        return projects;
    }

    private static string ExtractDescription(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return "Shared by the ZipLang community.";
        var lines = body.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var useful = lines.FirstOrDefault(line => !line.StartsWith("###", StringComparison.Ordinal) &&
            !line.StartsWith("http", StringComparison.OrdinalIgnoreCase) &&
            !line.StartsWith("-", StringComparison.Ordinal));
        return useful is null ? "Shared by the ZipLang community." : useful.Length > 220 ? useful[..220] + "…" : useful;
    }

    public sealed record CommunityProject(string Title, string Description, string Author, string Url, DateTimeOffset CreatedAt);
}
