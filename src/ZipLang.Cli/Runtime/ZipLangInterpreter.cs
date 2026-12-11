using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ZipLang.Runtime;

sealed class ZipLangInterpreter
{
    readonly string _root = Directory.GetCurrentDirectory();
    string _nameZip = "Project";
    readonly List<UiNode> _nodes = [];
    readonly Dictionary<string, string> _uiProperties = new(StringComparer.OrdinalIgnoreCase);
    bool _downloadButton;
    bool _hasDownloadAction;
    private CancellationToken _sourceChangeToken;
    private string _activeSourcePath = string.Empty;

    public async Task<BuildResult> ExecuteAsync(string sourcePath, string target)
    {
        _activeSourcePath = Path.GetFullPath(sourcePath);
        using var sourceMonitor = new ZipLangSourceMonitor(_activeSourcePath);
        _sourceChangeToken = sourceMonitor.Token;
        EnsureSourceUnchanged();

        await ZipLangThemes.ApplyAsync(_uiProperties);
        EnsureSourceUnchanged();
        var lines = await File.ReadAllLinesAsync(_activeSourcePath);
        EnsureSourceUnchanged();
        var i = 0;
        while (i < lines.Length)
        {
            EnsureSourceUnchanged();
            var raw = lines[i]; var line = raw.Trim(); i++;
            if (line.Length == 0 || line.StartsWith('#')) continue;
            if (line.StartsWith("namezip", StringComparison.Ordinal)) { _nameZip = ValueAfterEquals(line); continue; }
            if (line.StartsWith("codezip") && line.Contains('{')) { i = ReadCodeZip(lines, i); continue; }
            if (line.StartsWith("ui") && line.Contains('{')) { i = ReadUiBlock(lines, i); continue; }
            if (line.StartsWith("createfolder ")) { Directory.CreateDirectory(SafePath(Unquote(line[12..].Trim()))); continue; }
            if (line.StartsWith("createfile ")) { var p = SafePath(Unquote(line[11..].Trim())); Directory.CreateDirectory(Path.GetDirectoryName(p)!); if (!File.Exists(p)) await File.WriteAllTextAsync(p, ""); continue; }
            if (line.StartsWith("addfile "))
            {
                var match = Regex.Match(line, "^addfile\\s+(.+?)\\s*=\\s*(.*)$");
                if (!match.Success) throw Syntax(i, "Cú pháp: addfile \"path\" = \"content\"");
                var path = SafePath(Unquote(match.Groups[1].Value.Trim())); var value = match.Groups[2].Value.Trim();
                string content;
                if (value.StartsWith("\"\"\""))
                {
                    var rest = value[3..]; var sb = new StringBuilder();
                    if (rest.EndsWith("\"\"\"")) content = rest[..^3];
                    else { if (rest.Length > 0) sb.AppendLine(rest); var closed = false;
                        while (i < lines.Length) { var l = lines[i++]; var end = l.IndexOf("\"\"\"", StringComparison.Ordinal); if (end >= 0) { sb.Append(l[..end]); closed = true; break; } sb.AppendLine(l); }
                        if (!closed) throw Syntax(i, "Chuỗi nhiều dòng thiếu dấu đóng triple-quote."); content = sb.ToString(); }
                }
                else content = Unquote(value);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!); await File.WriteAllTextAsync(path, content, new UTF8Encoding(false)); continue;
            }
            if (line.StartsWith("window ")) { var n = new UiNode("window", Unquote(line[7..].TrimEnd(':').Trim())); _nodes.Add(n); i = ReadBlock(lines, i, raw.Length - raw.TrimStart().Length, n); continue; }
            if (line.StartsWith("button ")) { var n = new UiNode("button", Unquote(line[7..].TrimEnd(':').Trim())); _nodes.Add(n); i = ReadBlock(lines, i, raw.Length - raw.TrimStart().Length, n); continue; }
            if (line.StartsWith("embed ")) { var n = new UiNode("embed", Unquote(line[6..].TrimEnd(':').Trim())); _nodes.Add(n); i = ReadBlock(lines, i, raw.Length - raw.TrimStart().Length, n); continue; }
            if (line.StartsWith("image ")) { var n = new UiNode("image", Unquote(line[6..].TrimEnd(':').Trim())); _nodes.Add(n); if (line.EndsWith(':')) i = ReadBlock(lines, i, raw.Length - raw.TrimStart().Length, n); continue; }
            if (line.StartsWith("video ")) { var n = new UiNode("video", Unquote(line[6..].TrimEnd(':').Trim())); _nodes.Add(n); if (line.EndsWith(':')) i = ReadBlock(lines, i, raw.Length - raw.TrimStart().Length, n); continue; }
            if (line.StartsWith("link ")) { var n = new UiNode("link", Unquote(line[5..].TrimEnd(':').Trim())); _nodes.Add(n); if (line.EndsWith(':')) i = ReadBlock(lines, i, raw.Length - raw.TrimStart().Length, n); continue; }
            if (line.StartsWith("badge ")) { var n = new UiNode("badge", Unquote(line[6..].TrimEnd(':').Trim())); _nodes.Add(n); if (line.EndsWith(':')) i = ReadBlock(lines, i, raw.Length - raw.TrimStart().Length, n); continue; }
            if (line == "divider") { _nodes.Add(new UiNode("divider", "")); continue; }
            if (line.StartsWith("text ")) { _nodes.Add(new UiNode("text", Unquote(line[5..].Trim()))); continue; }
            if (line.StartsWith("card ")) { var n = new UiNode("card", Unquote(line[5..].TrimEnd(':').Trim())); _nodes.Add(n); if (line.EndsWith(':')) i = ReadBlock(lines, i, raw.Length - raw.TrimStart().Length, n); continue; }
            if (line.StartsWith("input ")) { _nodes.Add(new UiNode("input", Unquote(line[6..].Trim()))); continue; }
            if (line.StartsWith("buttondownloadzip")) { _downloadButton = ValueAfterEquals(line).Equals("True", StringComparison.OrdinalIgnoreCase); continue; }
            if (line.StartsWith("github =") || line.StartsWith("githubimport") || line.StartsWith("githubpush")) continue; // Git operations use explicit CLI commands.
            if (line.StartsWith("theme =") || line.StartsWith("ui =") || line.StartsWith("output =")) continue;
            throw Syntax(i, $"Lệnh chưa hỗ trợ: {line}");
        }
        if (target is not ("web" or "desktop" or "both")) throw new ArgumentException("--target chỉ nhận web, desktop hoặc both.");
        EnsureSourceUnchanged();
        var dist = Path.Combine(_root, "dist"); Directory.CreateDirectory(dist);
        if (target is "web" or "both" or "desktop") await WriteWebAsync(Path.Combine(dist, "web"));
        EnsureSourceUnchanged();
        if (target is "desktop" or "both") await WriteDesktopAsync(Path.Combine(dist, "desktop"));
        EnsureSourceUnchanged();
        return new BuildResult(_nameZip);
    }

    int ReadUiBlock(string[] lines, int index)
    {
        while (index < lines.Length)
        {
            EnsureSourceUnchanged();
            var line = lines[index++].Trim();
            if (line == "}" || line == "},") break;
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var match = Regex.Match(line, "^([A-Za-z_][A-Za-z0-9_]*)\\s*=\\s*(.*?)(,)?$");
            if (!match.Success) throw Syntax(index, "ui block cần các dòng key = value.");
            _uiProperties[match.Groups[1].Value] = Unquote(match.Groups[2].Value.Trim().TrimEnd(','));
        }
        return index;
    }

    int ReadCodeZip(string[] lines, int index)
    {
        while (index < lines.Length)
        {
            EnsureSourceUnchanged();
            var line = lines[index++].Trim();
            if (line == "}" || line == "},") break;
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var match = Regex.Match(line, @"^""(.+?)""\s*:\s*(.*?)(,)?$");
            if (!match.Success) throw Syntax(index, "codezip cần dạng \"path\": \"content\" hoặc triple-quoted content.");
            var relative = match.Groups[1].Value;
            var value = match.Groups[2].Value.Trim();
            string content;
            if (value.StartsWith("\"\"\""))
            {
                var rest = value[3..]; var sb = new StringBuilder();
                if (rest.EndsWith("\"\"\"")) content = rest[..^3];
                else
                {
                    if (rest.Length > 0) sb.AppendLine(rest);
                    var closed = false;
                    while (index < lines.Length) { var part = lines[index++]; var end = part.IndexOf("\"\"\"", StringComparison.Ordinal); if (end >= 0) { sb.Append(part[..end]); closed = true; break; } sb.AppendLine(part); }
                    if (!closed) throw Syntax(index, "codezip triple-quote chưa đóng.");
                    content = sb.ToString();
                }
            }
            else content = Unquote(value.TrimEnd(','));
            var path = SafePath(relative); Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllText(path, content, new UTF8Encoding(false));
        }
        return index;
    }

    int ReadBlock(string[] lines, int index, int parentIndent, UiNode node)
    {
        while (index < lines.Length)
        {
            EnsureSourceUnchanged();
            var raw = lines[index]; if (string.IsNullOrWhiteSpace(raw) || raw.TrimStart().StartsWith('#')) { index++; continue; }
            var indent = raw.Length - raw.TrimStart().Length; if (indent <= parentIndent) break;
            var line = raw.Trim(); index++;
            var m = Regex.Match(line, "^([A-Za-z_][A-Za-z0-9_]*)\\s*=\\s*(.*)$");
            if (m.Success) node.Properties[m.Groups[1].Value] = Unquote(m.Groups[2].Value.Trim());
            else if (line.StartsWith("text ")) node.Children.Add(new UiNode("text", Unquote(line[5..].Trim())));
            else if (line.StartsWith("button ")) { var child = new UiNode("button", Unquote(line[7..].TrimEnd(':').Trim())); node.Children.Add(child); index = ReadBlock(lines, index, indent, child); }
            else if (line.StartsWith("embed ")) { var child = new UiNode("embed", Unquote(line[6..].TrimEnd(':').Trim())); node.Children.Add(child); index = ReadBlock(lines, index, indent, child); }
            else if (line.StartsWith("image ")) { var child = new UiNode("image", Unquote(line[6..].TrimEnd(':').Trim())); node.Children.Add(child); if (line.EndsWith(':')) index = ReadBlock(lines, index, indent, child); }
            else if (line.StartsWith("video ")) { var child = new UiNode("video", Unquote(line[6..].TrimEnd(':').Trim())); node.Children.Add(child); if (line.EndsWith(':')) index = ReadBlock(lines, index, indent, child); }
            else if (line.StartsWith("link ")) { var child = new UiNode("link", Unquote(line[5..].TrimEnd(':').Trim())); node.Children.Add(child); if (line.EndsWith(':')) index = ReadBlock(lines, index, indent, child); }
            else if (line.StartsWith("badge ")) { var child = new UiNode("badge", Unquote(line[6..].TrimEnd(':').Trim())); node.Children.Add(child); if (line.EndsWith(':')) index = ReadBlock(lines, index, indent, child); }
            else if (line == "divider") node.Children.Add(new UiNode("divider", ""));
            else if (line.StartsWith("card ")) { var child = new UiNode("card", Unquote(line[5..].TrimEnd(':').Trim())); node.Children.Add(child); index = ReadBlock(lines, index, indent, child); }
            else if (line.StartsWith("input ")) node.Children.Add(new UiNode("input", Unquote(line[6..].Trim())));
            else throw Syntax(index, $"Không hiểu nội dung block: {line}");
        }
        return index;
    }

    private void EnsureSourceUnchanged()
    {
        if (_sourceChangeToken.IsCancellationRequested)
            throw new InvalidOperationException(
                $"ZipLang execution stopped because the source file changed: {_activeSourcePath}");
    }

    string SafePath(string relative) =>
        ZipLangPathGuard.EnsureWithinRoot(_root, Path.Combine(_root, relative));

    static string ValueAfterEquals(string s) => Unquote(s[(s.IndexOf('=') + 1)..].Trim());
    static string Unquote(string s) { s = s.Trim(); if (s.Length >= 2 && ((s[0] == '"' && s[^1] == '"') || (s[0] == '\'' && s[^1] == '\''))) return Regex.Unescape(s[1..^1]); return s; }
    static Exception Syntax(int line, string message) => new InvalidOperationException($"Dòng {line}: {message}");

    async Task WriteWebAsync(string folder)
    {
        folder = ZipLangPathGuard.EnsureWithinRoot(_root, folder);
        Directory.CreateDirectory(folder);
        folder = ZipLangPathGuard.EnsureWithinRoot(_root, folder);
        var body = new StringBuilder();
        foreach (var n in _nodes)
        {
            EnsureSourceUnchanged();
            RenderNode(n, body);
        }
        if (_downloadButton && !_hasDownloadAction) body.Append("<button data-action='downloadzip'>Download ZIP</button>");
        var html = $$$$"""
        <!doctype html>
        <html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>{{{{E(_nameZip)}}}}</title><style>
        :root{color-scheme:{{{{E(_uiProperties.GetValueOrDefault("theme", "dark"))}}}};--bg:{{{{E(_uiProperties.GetValueOrDefault("background", "#10131c"))}}}};--panel:{{{{E(_uiProperties.GetValueOrDefault("panel", "#1b2030"))}}}};--accent:{{{{E(_uiProperties.GetValueOrDefault("accent", "#7857ff"))}}}};--text:{{{{E(_uiProperties.GetValueOrDefault("color", "#f4f5fb"))}}}};--muted:#aab0c0;--radius:{{{{E(_uiProperties.GetValueOrDefault("radius", "14"))}}}}px}*{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--text);font:16px {{{{E(_uiProperties.GetValueOrDefault("font", "Inter,system-ui,sans-serif"))}}}};padding:32px}.app{max-width:{{{{E(_uiProperties.GetValueOrDefault("maxwidth", "960"))}}}}px;margin:auto}.panel{background:var(--panel);border:1px solid #30364a;border-radius:var(--radius);padding:20px;margin:12px 0}.muted{color:var(--muted)}.zl-image,.zl-video{display:block;max-width:100%;height:auto;border-radius:var(--radius);margin:12px 0}.zl-video{width:100%;background:#000}.zl-link{display:inline-block;color:var(--accent);font-weight:650;margin:8px 0}.zl-badge{display:inline-block;padding:4px 10px;border-radius:999px;background:var(--accent);color:#fff;font-size:12px;font-weight:700;margin:4px 0}.zl-divider{border:0;border-top:1px solid #48506a;margin:20px 0}button{background:var(--accent);color:white;border:0;border-radius:var(--radius);padding:11px 17px;font-weight:650;cursor:pointer}input{padding:11px;border-radius:9px;border:1px solid #48506a;background:#111522;color:white}h1{margin-top:0}
        </style></head><body><main class="app">{{{{body}}}}</main><script>document.querySelectorAll('button[data-action]').forEach(b=>b.addEventListener('click',()=>{const action=b.dataset.action;if(action==='downloadzip'){const a=document.createElement('a');a.href='{{{{E(_nameZip)}}}}.zip';a.download='{{{{E(_nameZip)}}}}.zip';a.click();}else if(action==='alert'){alert(b.dataset.message||'ZipLang action');}else if(action==='openurl'&&b.dataset.url){window.open(b.dataset.url,'_blank','noopener');}}));</script></body></html>
        """;
        EnsureSourceUnchanged();
        var indexPath = ZipLangPathGuard.EnsureWithinRoot(_root, Path.Combine(folder, "index.html"));
        await File.WriteAllTextAsync(indexPath, html, new UTF8Encoding(false));
        EnsureSourceUnchanged();
    }

    void RenderNode(UiNode n, StringBuilder b)
    {
        EnsureSourceUnchanged();
        string prop(string k, string fallback = "") => n.Properties.TryGetValue(k, out var v) ? v : fallback;
        switch (n.Kind)
        {
            case "window": b.Append("<section class='panel' style='max-width:").Append(E(prop("width", "960"))).Append("px;min-height:").Append(E(prop("height", "auto"))).Append(prop("height").Length > 0 ? "px" : "").Append(";background:").Append(E(prop("background", "var(--panel)"))).Append("'><h1>").Append(E(n.Title)).Append("</h1>"); foreach (var c in n.Children) RenderNode(c, b); b.Append("</section>"); break;
            case "text": b.Append("<p>").Append(E(n.Title)).Append("</p>"); break;
            case "button": if (prop("action").Equals("downloadzip", StringComparison.OrdinalIgnoreCase)) _hasDownloadAction = true; b.Append("<button style='background:").Append(E(prop("color", "var(--accent)"))).Append(";color:").Append(E(prop("textcolor", "white"))).Append(";border-radius:").Append(E(prop("radius", "var(--radius)"))).Append("' data-action='").Append(E(prop("action"))).Append("' data-message='").Append(E(prop("message"))).Append("' data-url='").Append(E(prop("url"))).Append("'>"); if (prop("icon").Length > 0) b.Append("<span>").Append(E(prop("icon"))).Append(" </span>"); b.Append(E(n.Title)).Append("</button>"); break;
            case "embed": b.Append("<article class='panel' style='border-left:4px solid ").Append(E(prop("color", "var(--accent)"))).Append("'>"); if (prop("image").Length > 0) b.Append("<img alt='' style='max-width:100%;border-radius:10px' src='").Append(E(prop("image"))).Append("'>"); b.Append("<h2>").Append(E(prop("title", n.Title))).Append("</h2><p class='muted'>").Append(E(prop("description"))).Append("</p>"); if (prop("url").Length > 0) b.Append("<a href='").Append(E(prop("url"))).Append("' target='_blank' rel='noopener'>Open link</a>"); b.Append("<small class='muted'>").Append(E(prop("footer"))).Append("</small></article>"); break;
            case "card": b.Append("<article class='panel'><h2>").Append(E(n.Title)).Append("</h2>"); foreach (var c in n.Children) RenderNode(c, b); b.Append("</article>"); break;
            case "input": b.Append("<label>").Append(E(n.Title)).Append(" <input placeholder='").Append(E(n.Title)).Append("'></label>"); break;
            case "image": { var src = SafeHttpUrl(prop("src", n.Title), "image src"); b.Append("<img class='zl-image' loading='lazy' decoding='async' src='").Append(E(src)).Append("' alt='").Append(E(prop("alt"))).Append("'>"); break; }
            case "video": { var src = SafeHttpUrl(prop("src", n.Title), "video src"); b.Append("<video class='zl-video' controls playsinline preload='metadata' src='").Append(E(src)).Append("'"); if (prop("poster").Length > 0) b.Append(" poster='").Append(E(SafeHttpUrl(prop("poster"), "video poster"))).Append("'"); b.Append("></video>"); break; }
            case "link": { var url = SafeHttpUrl(prop("url"), "link url"); b.Append("<a class='zl-link' href='").Append(E(url)).Append("' target='_blank' rel='noopener noreferrer'>").Append(E(n.Title)).Append("</a>"); break; }
            case "badge": b.Append("<span class='zl-badge'>").Append(E(n.Title)).Append("</span>"); break;
            case "divider": b.Append("<hr class='zl-divider'>"); break;
        }
    }
    static string SafeHttpUrl(string value, string field)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException($"{field} phải là URL đầy đủ bắt đầu bằng http:// hoặc https://.");
        return uri.AbsoluteUri;
    }
    static string E(string s) => System.Net.WebUtility.HtmlEncode(s);

    async Task WriteDesktopAsync(string folder)
    {
        EnsureSourceUnchanged();
        folder = ZipLangPathGuard.EnsureWithinRoot(_root, folder);
        Directory.CreateDirectory(folder);
        folder = ZipLangPathGuard.EnsureWithinRoot(_root, folder);
        string SafeOutput(string name) => ZipLangPathGuard.EnsureWithinRoot(_root, Path.Combine(folder, name));
        var project = """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>WinExe</OutputType><TargetFramework>net10.0-windows</TargetFramework><UseWPF>true</UseWPF><Nullable>enable</Nullable></PropertyGroup><ItemGroup><PackageReference Include="Microsoft.Web.WebView2" Version="1.0.2903.40" /><Content Include="web\index.html" CopyToOutputDirectory="PreserveNewest" /></ItemGroup></Project>""";
        await File.WriteAllTextAsync(SafeOutput("ZipLangDesktop.csproj"), project);
        EnsureSourceUnchanged();
        await File.WriteAllTextAsync(SafeOutput("App.xaml"), "<Application x:Class=\"ZipLangDesktop.App\" xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><Application.StartupUri>MainWindow.xaml</Application.StartupUri></Application>");
        await File.WriteAllTextAsync(SafeOutput("App.xaml.cs"), "namespace ZipLangDesktop; public partial class App : System.Windows.Application { }");
        await File.WriteAllTextAsync(SafeOutput("MainWindow.xaml"), "<Window x:Class=\"ZipLangDesktop.MainWindow\" xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" xmlns:wv2=\"clr-namespace:Microsoft.Web.WebView2.Wpf;assembly=Microsoft.Web.WebView2.Wpf\" Title=\"ZipLang App\" Width=\"1000\" Height=\"720\"><Grid><wv2:WebView2 x:Name=\"Browser\" /></Grid></Window>");
        var webFolder = ZipLangPathGuard.EnsureWithinRoot(_root, Path.Combine(folder, "web"));
        Directory.CreateDirectory(webFolder);
        webFolder = ZipLangPathGuard.EnsureWithinRoot(_root, webFolder);
        var webIndex = ZipLangPathGuard.EnsureWithinRoot(_root, Path.Combine(_root, "dist", "web", "index.html"));
        var desktopWebIndex = ZipLangPathGuard.EnsureWithinRoot(_root, Path.Combine(webFolder, "index.html"));
        if (File.Exists(webIndex)) File.Copy(webIndex, desktopWebIndex, true);
        await File.WriteAllTextAsync(SafeOutput("MainWindow.xaml.cs"), "using System; using System.IO; using System.Windows; namespace ZipLangDesktop; public partial class MainWindow : Window { public MainWindow(){ InitializeComponent(); Loaded += async (_,__) => { var p=Path.Combine(AppContext.BaseDirectory, \"web\", \"index.html\"); if(File.Exists(p)){ await Browser.EnsureCoreWebView2Async(); Browser.Source=new Uri(p); } }; } }");
        await File.WriteAllTextAsync(SafeOutput("README.md"), "# ZipLang Desktop output\nBuild on Windows 10/11 with .NET 10 SDK: `dotnet build -c Release`. Requires WebView2 Runtime. Copy `dist/web` next to the desktop output as documented in the root README.\n");
        EnsureSourceUnchanged();
    }
}

sealed class UiNode(string kind, string title)
{
    public string Kind { get; } = kind;
    public string Title { get; } = title;
    public Dictionary<string, string> Properties { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<UiNode> Children { get; } = [];
}
record BuildResult(string NameZip);
