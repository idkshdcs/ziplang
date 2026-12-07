using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

static class CommunityService
{
    private static readonly HttpClient Client = CreateClient();
    public const string SubmitUrl = "https://github.com/idkshdcs/ziplang/issues/new?template=share-project.yml";
    public static readonly string[] Languages = { "Python", "JavaScript", "TypeScript", "HTML/CSS", "C#", "Java", "Go", "Rust", "PHP", "Ruby", "Kotlin", "Swift" };
    public static double PythonLanguageSharePercent => 100d / Languages.Length;
    private static readonly SemaphoreSlim CacheGate = new(1, 1);
    private static IReadOnlyList<CommunityProject> CachedProjects = Array.Empty<CommunityProject>();
    private static DateTimeOffset CacheExpiresAt = DateTimeOffset.MinValue;

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ZipLang-Workspace", "0.3"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        var token = Environment.GetEnvironmentVariable("GITHUB_TOKEN");
        if (!string.IsNullOrWhiteSpace(token)) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public static async Task<IReadOnlyList<CommunityProject>> GetProjectsAsync()
    {
        await CacheGate.WaitAsync();
        try
        {
            if (DateTimeOffset.UtcNow < CacheExpiresAt) return CachedProjects;
            try
            {
                var projects = new List<CommunityProject>();
                for (var page = 1; page <= 3; page++)
                {
                    using var response = await Client.GetAsync($"https://api.github.com/repos/idkshdcs/ziplang/issues?state=open&per_page=100&page={page}");
                    if (!response.IsSuccessStatusCode)
                        throw new InvalidOperationException("GitHub Community feed is unavailable (HTTP " + (int)response.StatusCode + ").");
                    using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
                    var items = json.RootElement.EnumerateArray().ToArray();
                    foreach (var issue in items)
                    {
                        if (issue.TryGetProperty("pull_request", out _)) continue;
                        var title = issue.TryGetProperty("title", out var titleNode) ? titleNode.GetString() ?? "Community project" : "Community project";
                        if (!title.StartsWith("Community:", StringComparison.OrdinalIgnoreCase)) continue;
                        var body = issue.TryGetProperty("body", out var bodyNode) ? bodyNode.GetString() ?? "" : "";
                        var author = issue.TryGetProperty("user", out var userNode) && userNode.TryGetProperty("login", out var login) ? login.GetString() ?? "community member" : "community member";
                        var issueUrl = issue.TryGetProperty("html_url", out var urlNode) ? urlNode.GetString() ?? "https://github.com/idkshdcs/ziplang/issues" : "https://github.com/idkshdcs/ziplang/issues";
                        var created = issue.TryGetProperty("created_at", out var createdNode) && DateTimeOffset.TryParse(createdNode.GetString(), out var date) ? date : DateTimeOffset.UtcNow;
                        var projectUrl = ExtractField(body, "Project URL");
                        var language = ExtractField(body, "Language");
                        if (!IsPublicGitHubRepo(projectUrl)) projectUrl = "";
                        if (!Languages.Contains(language, StringComparer.OrdinalIgnoreCase) && !language.Equals("Other", StringComparison.OrdinalIgnoreCase)) language = "Other";
                        var cleanTitle = ExtractField(body, "Project name");
                        if (string.IsNullOrWhiteSpace(cleanTitle)) cleanTitle = title["Community:".Length..].Trim();
                        projects.Add(new CommunityProject(cleanTitle.Length > 0 ? cleanTitle : "Community project", ExtractDescription(body), author, issueUrl, projectUrl, language, created));
                    }
                    if (items.Length < 100) break;
                }
                CachedProjects = projects;
                CacheExpiresAt = DateTimeOffset.UtcNow.AddSeconds(45);
                return CachedProjects;
            }
            catch when (CachedProjects.Count > 0)
            {
                CacheExpiresAt = DateTimeOffset.UtcNow.AddSeconds(15);
                return CachedProjects;
            }
        }
        finally { CacheGate.Release(); }
    }

    private static bool IsPublicGitHubRepo(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || !uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)) return false;
        var parts = uri.AbsolutePath.Trim((char)47).Split((char)47);
        return parts.Length >= 2 && parts[0].Length > 0 && parts[1].Length > 0 && !parts[0].Equals("settings", StringComparison.OrdinalIgnoreCase);
    }

    private static string ExtractField(string body, string heading)
    {
        var match = Regex.Match(body, @"###\s+" + Regex.Escape(heading) + @"\s*\r?\n(?<value>.*?)(?=\r?\n###|$)", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        return match.Success ? match.Groups["value"].Value.Trim().Trim('"') : "";
    }

    private static string ExtractDescription(string body)
    {
        var description = ExtractField(body, "Project description");
        if (string.IsNullOrWhiteSpace(description)) return "Shared by the ZipLang community.";
        return description.Length > 220 ? description[..220] + "…" : description;
    }
    public sealed record CommunityProject(string Title, string Description, string Author, string IssueUrl, string ProjectUrl, string Language, DateTimeOffset CreatedAt);
}