using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

return await Cli.MainAsync(args);

static class Cli
{
    public static async Task<int> MainAsync(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Length == 0 || args[0] is "help" or "--help" or "-h") { Help(); return 0; }
        try
        {
            switch (args[0].ToLowerInvariant())
            {
                case "version": Console.WriteLine("ZipLang 0.2.1"); return 0;
                case "check":
                {
                    var source = args.Length > 1 ? args[1] : "main.zl";
                    if (!File.Exists(source)) throw new FileNotFoundException($"Không tìm thấy file: {source}");
                    await ZipLangSyntax.CheckAsync(Path.GetFullPath(source));
                    Console.WriteLine($"✓ Syntax OK: {Path.GetFullPath(source)}");
                    return 0;
                }
                case "ui":
                {
                    if (args.Length == 2 && args[1] == "components") await ZipLangThemes.ComponentsAsync();
                    else if (args.Length == 3 && args[1] == "theme" && args[2] == "list") await ZipLangThemes.ListAsync();
                    else if (args.Length == 4 && args[1] == "theme" && args[2] == "use") await ZipLangThemes.UseAsync(args[3]);
                    else if (args.Length == 3 && args[1] == "theme" && args[2] == "show") await ZipLangThemes.ShowAsync();
                    else throw new ArgumentException("Usage: ziplang ui components | ui theme list | ui theme use <name> | ui theme show");
                    return 0;
                }
                case "pkg":
                case "package":
                    if (args.Length >= 4 && args[1] == "add") await ZipLangPackages.AddAsync(args[2], args[3]);
                    else if (args.Length == 2 && args[1] == "list") await ZipLangPackages.ListAsync();
                    else if (args.Length >= 2 && args[1] == "search") await ZipLangCommunityRegistry.SearchAsync(string.Join(" ", args.Skip(2)));
                    else if (args.Length == 3 && args[1] == "info") await ZipLangCommunityRegistry.InfoAsync(args[2]);
                    else if (args.Length == 2 && args[1] == "verify") await ZipLangPackages.VerifyAsync(null);
                    else if (args.Length == 3 && args[1] == "verify") await ZipLangPackages.VerifyAsync(args[2]);
                    else if (args.Length == 3 && args[1] == "install") await ZipLangPackages.InstallAsync(args[2]);
                    else if (args.Length == 2 && args[1] == "install") await ZipLangPackages.InstallAsync(null);
                    else if (args.Length == 3 && args[1] == "remove") await ZipLangPackages.RemoveAsync(args[2]);
                    else if (args.Length == 3 && args[1] == "uninstall") await ZipLangPackages.UninstallAsync(args[2], false);
                    else if (args.Length == 4 && args[1] == "uninstall" && args[3] == "--yes") await ZipLangPackages.UninstallAsync(args[2], true);
                    else throw new ArgumentException("Usage: ziplang pkg search [query] | pkg info <name> | pkg add <name> <github-url> | pkg install [name] | pkg list | pkg verify [name] | pkg remove <name> | pkg uninstall <name> [--yes]");
                    return 0;
                case "registry":
                    if (args.Length == 3 && args[1] == "set") await ZipLangRegistry.SetRegistryAsync(args[2]);
                    else throw new ArgumentException("Usage: ziplang registry set <github-repository-url>");
                    return 0;
                case "branch":
                    if (args.Length >= 2 && args[1] == "add") await ZipLangRegistry.AddFileAsync(args);
                    else if (args.Length == 2 && args[1] == "list") await ZipLangRegistry.ListAsync();
                    else throw new ArgumentException("Usage: ziplang branch add <file> <lang-branch> <source-path> | ziplang branch list");
                    return 0;
                case "sync":
                    await ZipLangRegistry.SyncAsync(); return 0;
                case "key":
                    await ZipLangRegistry.ShowKeyAsync(); return 0;
                case "secure-pack":
                    if (args.Length != 3) throw new ArgumentException("Usage: ziplang secure-pack <input.zip> <output.zlp>");
                    await ZipLangRegistry.SecurePackAsync(args[1], args[2]); return 0;
                case "secure-unpack":
                    if (args.Length != 3) throw new ArgumentException("Usage: ziplang secure-unpack <input.zlp> <output.zip>");
                    await ZipLangRegistry.SecureUnpackAsync(args[1], args[2]); return 0;
                case "init": Init(args.Length > 1 ? args[1] : "ZipLangProject"); return 0;
                case "run":
                case "build":
                case "pack":
                {
                    var file = args.Length > 1 ? args[1] : "main.zl";
                    if (!File.Exists(file)) throw new FileNotFoundException($"Không tìm thấy file: {file}");
                    var target = ArgValue(args, "--target") ?? "both";
                    await ZipLangSyntax.CheckAsync(Path.GetFullPath(file));
                    var result = await new ZipLangInterpreter().ExecuteAsync(Path.GetFullPath(file), target);
                    if (args[0] == "run") Console.WriteLine("✓ Đã chạy ZipLang và tạo output.");
                    if (args[0] == "build") Console.WriteLine("✓ Build hoàn tất trong thư mục dist/.");
                    if (args[0] == "pack")
                    {
                        var zipName = ArgValue(args, "--name") ?? result.NameZip;
                        var zipPath = Path.GetFullPath(zipName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? zipName : zipName + ".zip");
                        await LimitClient.CheckAsync();
                        var tempZip = Path.Combine(Path.GetTempPath(), $"ziplang-{Guid.NewGuid():N}.zip");
                        if (File.Exists(zipPath)) File.Delete(zipPath);
                        using (var archive = ZipFile.Open(tempZip, ZipArchiveMode.Create))
                        {
                            var root = Directory.GetCurrentDirectory();
                            foreach (var source in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
                            {
                                var relative = Path.GetRelativePath(root, source);
                                var parts = relative.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.None);
                                if (parts.Any(x => x is ".git" or "bin" or "obj" or ".vs")) continue;
                                if (relative.Replace('\\', '/').Equals(".ziplang/secret.key", StringComparison.OrdinalIgnoreCase)) continue;
                                if (Path.GetExtension(source).Equals(".zip", StringComparison.OrdinalIgnoreCase)) continue;
                                if (Path.GetFullPath(source).Equals(zipPath, StringComparison.OrdinalIgnoreCase)) continue;
                                archive.CreateEntryFromFile(source, relative.Replace(Path.DirectorySeparatorChar, '/'), CompressionLevel.Optimal);
                            }
                        }
                        Directory.CreateDirectory(Path.GetDirectoryName(zipPath)!);
                        File.Move(tempZip, zipPath, true);
                        var webOut = Path.Combine(Directory.GetCurrentDirectory(), "dist", "web");
                        if (Directory.Exists(webOut))
                        {
                            File.Copy(zipPath, Path.Combine(webOut, Path.GetFileName(zipPath)), true);
                            var indexPath = Path.Combine(webOut, "index.html");
                            if (File.Exists(indexPath))
                            {
                                var html = await File.ReadAllTextAsync(indexPath);
                                html = html.Replace(result.NameZip + ".zip", Path.GetFileName(zipPath), StringComparison.Ordinal);
                                await File.WriteAllTextAsync(indexPath, html, new UTF8Encoding(false));
                            }
                        }
                        Console.WriteLine($"✓ ZIP created: {zipPath}");
                    }
                    return 0;
                }
                case "vault":
                {
                    if (args.Length < 4 || args[1] is not ("encrypt" or "decrypt"))
                        throw new ArgumentException("Usage: ziplang vault encrypt|decrypt <input> <output>");
                    var password = Environment.GetEnvironmentVariable("ZIPLANG_VAULT_PASSWORD");
                    if (string.IsNullOrEmpty(password))
                        throw new ArgumentException("Hãy đặt ZIPLANG_VAULT_PASSWORD (ít nhất 12 ký tự) trước khi dùng Vault.");
                    if (args[1] == "encrypt")
                        await ZipLangVault.EncryptAsync(args[2], args[3], password);
                    else
                        await ZipLangVault.DecryptAsync(args[2], args[3], password);
                    Console.WriteLine(args[1] == "encrypt" ? "✓ Đã mã hóa ZipLang Vault." : "✓ Đã giải mã ZipLang Vault.");
                    return 0;
                }
                case "workspace":
                    await WorkspaceServer.RunAsync(args.Skip(1).ToArray());
                    return 0;
                case "preview":
                {
                    var file = args.Skip(1).FirstOrDefault(x => !x.StartsWith("--", StringComparison.Ordinal)) ?? "main.zl";
                    if (!File.Exists(file)) throw new FileNotFoundException($"Không tìm thấy file: {file}");
                    await ZipLangSyntax.CheckAsync(Path.GetFullPath(file));
                    await new ZipLangInterpreter().ExecuteAsync(Path.GetFullPath(file), "web");
                    await PreviewServer.RunAsync(args.Skip(1).ToArray());
                    return 0;
                }
                case "import":
                case "use":
                    if (args.Length < 2) throw new ArgumentException("Usage: ziplang use <github-url> [destination] [--template]");
                    var destination = args.Skip(2).FirstOrDefault(x => !x.StartsWith("--", StringComparison.Ordinal));
                    var extractTemplate = args.Contains("--template", StringComparer.OrdinalIgnoreCase);
                    await GitHubImporter.ImportAsync(args[1], destination, extractTemplate);
                    return 0;
                case "push":
                    await Git.PushAsync(args.Length > 1 ? string.Join(' ', args.Skip(1)) : "Update from ZipLang"); return 0;
                default:
                    if (Uri.TryCreate(args[0], UriKind.Absolute, out var registryUri) && registryUri.Scheme == Uri.UriSchemeHttps && registryUri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase))
                    {
                        await ZipLangRegistry.InitializeAsync(args[0]);
                        return 0;
                    }
                    throw new ArgumentException($"Lệnh không được hỗ trợ: {args[0]}");
            }
        }
        catch (Exception ex) { Console.Error.WriteLine("[ZipLang Error] " + ex.Message); return 1; }
    }

    static string? ArgValue(string[] args, string key)
    { var i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }

    static void Init(string name)
    {
        Directory.CreateDirectory(name);
        File.WriteAllText(Path.Combine(name, "main.zl"), Examples.Starter, new UTF8Encoding(false));
        Console.WriteLine($"✓ Đã tạo {name}/main.zl");
    }

    static void Help() => Console.WriteLine("""
ZipLang 0.2.1 — Python-like project & UI language

  ziplang "<github-repository-url>" Khởi tạo registry, Project ID và secret key ngẫu nhiên
  ziplang branch add <file> <branch> <source-path>  Gán một file vào branch riêng
  ziplang branch list               Liệt kê mapping file/branch
  ziplang sync                      Tải từng file từ branch đã chọn
  ziplang registry set <url>        Đổi GitHub registry
  ziplang ui components            Liệt kê UI components tích hợp
  ziplang ui theme list             Liệt kê theme có sẵn
  ziplang ui theme use <name>       Chọn theme cho project hiện tại
  ziplang ui theme show             Xem theme đang chọn
  ziplang pkg search [query]       Tìm thư viện trong Community Registry
  ziplang pkg info <name>          Xem thông tin và trạng thái xác minh
  ziplang pkg add <name> <github-url>  Đăng ký package cộng đồng
  ziplang pkg install [name]        Cài package vào packages/ (không tên = cài tất cả)
  ziplang pkg list                  Liệt kê package và trạng thái xác minh
  ziplang pkg verify [name]         Kiểm tra repository package; bỏ tên = kiểm tra tất cả
  ziplang pkg remove <name>         Bỏ đăng ký package (giữ lại file đã cài)\n  ziplang pkg uninstall <name>      Gỡ file package đã cài, xác nhận trước khi xóa\n  ziplang pkg uninstall <name> --yes  Gỡ package không hỏi (dành cho AI/automation)
  ziplang key                       Hiển thị secret key để chia sẻ riêng
  ziplang secure-pack <zip> <zlp>   Mã hóa ZIP thành gói .zlp
  ziplang secure-unpack <zlp> <zip> Giải mã gói .zlp
  ziplang init [folder]             Tạo project mẫu
  ziplang check [file.zl]           Kiểm tra cú pháp ZipLang
  ziplang run [file.zl]             Chạy và sinh file/UI
  ziplang build [file.zl]           Build output (mặc định both)
  ziplang build main.zl --target web|desktop|both
  ziplang pack [file.zl] --name MyProject.zip
  ziplang use <github-url> [dir] [--template] Import a GitHub branch; extract language starter files
  ziplang import <github-url> [dir] Alias of use (no git required)
  ziplang vault encrypt|decrypt <input> <output>  AES-256-GCM protected ZLV1 file
  ziplang workspace [--port 4783]   Open local GitHub Import + file editor + ZIP export
  ziplang preview [file.zl]         Build web UI and serve it on localhost
    Add --lan to share the preview with devices on the same trusted Wi-Fi.
  ziplang push [commit message]     Commit và push repository hiện tại
  ziplang version

Environment:
  ZIPLANG_LIMIT_URL   URL dịch vụ giới hạn ZIP (ví dụ https://host/api/zip/consume)
  GITHUB_TOKEN        Token GitHub fine-grained để push qua HTTPS (không ghi vào source)
  ZIPLANG_VAULT_PASSWORD  Mật khẩu Vault (>=12 ký tự; không truyền trên command line)
""");
}

static class Examples
{
    public const string Starter = """"
    # ZipLang starter — Python-like syntax
    namezip = "MyProject"

    createfolder "src"
    createfile "src/main.py"
    addfile "src/main.py" = """
    print("Hello from ZipLang!")
    """

    window "My ZipLang App":
        theme = "dark"
        background = "#10131c"
        width = 960
        height = 640
        text "Welcome to ZipLang!"
        button "Download ZIP":
            color = "#7857ff"
            icon = "download"
            action = "downloadzip"
        embed "ProjectInfo":
            title = "My Project"
            description = "Built with ZipLang"
            color = "#7857ff"
            footer = "ZipLang 0.1.0"

    buttondownloadzip = True
    """";
}

static class Git
{
    public static Task RunAsync(params string[] args) => ProcessAsync("git", args);
    public static async Task PushAsync(string message)
    {
        await ProcessAsync("git", "add", "-A");
        await ProcessAsync("git", "commit", "-m", message);
        var token = Environment.GetEnvironmentVariable("GITHUB_TOKEN");
        if (string.IsNullOrWhiteSpace(token)) { await ProcessAsync("git", "push"); return; }
        var auth = Convert.ToBase64String(Encoding.UTF8.GetBytes("x-access-token:" + token));
        await ProcessAsync("git", "-c", "http.extraheader=AUTHORIZATION: basic " + auth, "push");
    }
    static async Task ProcessAsync(string exe, params string[] args)
    {
        var p = new Process { StartInfo = new ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false } };
        foreach (var a in args) p.StartInfo.ArgumentList.Add(a);
        p.Start(); var stdout = p.StandardOutput.ReadToEndAsync(); var stderr = p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync(); var o = await stdout; var e = await stderr;
        if (!string.IsNullOrWhiteSpace(o)) Console.Write(o);
        if (p.ExitCode != 0) throw new Exception(string.IsNullOrWhiteSpace(e) ? $"{exe} exited with {p.ExitCode}" : e.Trim());
    }
}

static class LimitClient
{
    public static async Task CheckAsync()
    {
        var url = Environment.GetEnvironmentVariable("ZIPLANG_LIMIT_URL");
        if (string.IsNullOrWhiteSpace(url)) { Console.WriteLine("[Info] Chưa cấu hình ZIPLANG_LIMIT_URL; bỏ qua giới hạn server ở môi trường local."); return; }
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        using var response = await client.PostAsync(url, JsonContent.Create(new { purpose = "zip-export" }));
        if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
            throw new Exception("Bạn đã dùng hết 10 lượt xuất ZIP trong 1 giờ cho IP này. Hãy thử lại sau.");
        if (!response.IsSuccessStatusCode) throw new Exception($"Limit server trả về {(int)response.StatusCode}. Không thể xuất ZIP.");
    }
}

sealed class ZipLangInterpreter
{
    readonly string _root = Directory.GetCurrentDirectory();
    string _nameZip = "Project";
    readonly List<UiNode> _nodes = [];
    readonly Dictionary<string, string> _uiProperties = new(StringComparer.OrdinalIgnoreCase);
    bool _downloadButton;
    bool _hasDownloadAction;

    public async Task<BuildResult> ExecuteAsync(string sourcePath, string target)
    {
        await ZipLangThemes.ApplyAsync(_uiProperties);
        var lines = await File.ReadAllLinesAsync(sourcePath);
        var i = 0;
        while (i < lines.Length)
        {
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
        var dist = Path.Combine(_root, "dist"); Directory.CreateDirectory(dist);
        if (target is "web" or "both" or "desktop") await WriteWebAsync(Path.Combine(dist, "web"));
        if (target is "desktop" or "both") await WriteDesktopAsync(Path.Combine(dist, "desktop"));
        return new BuildResult(_nameZip);
    }

    int ReadUiBlock(string[] lines, int index)
    {
        while (index < lines.Length)
        {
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

    string SafePath(string relative)
    {
        var full = Path.GetFullPath(Path.Combine(_root, relative));
        if (!full.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && full != _root)
            throw new InvalidOperationException("Không được ghi file ra ngoài thư mục project.");
        return full;
    }

    static string ValueAfterEquals(string s) => Unquote(s[(s.IndexOf('=') + 1)..].Trim());
    static string Unquote(string s) { s = s.Trim(); if (s.Length >= 2 && ((s[0] == '"' && s[^1] == '"') || (s[0] == '\'' && s[^1] == '\''))) return Regex.Unescape(s[1..^1]); return s; }
    static Exception Syntax(int line, string message) => new InvalidOperationException($"Dòng {line}: {message}");

    async Task WriteWebAsync(string folder)
    {
        Directory.CreateDirectory(folder);
        var body = new StringBuilder();
        foreach (var n in _nodes) RenderNode(n, body);
        if (_downloadButton && !_hasDownloadAction) body.Append("<button data-action='downloadzip'>Download ZIP</button>");
        var html = $$$$"""
        <!doctype html>
        <html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>{{{{E(_nameZip)}}}}</title><style>
        :root{color-scheme:{{{{E(_uiProperties.GetValueOrDefault("theme", "dark"))}}}};--bg:{{{{E(_uiProperties.GetValueOrDefault("background", "#10131c"))}}}};--panel:{{{{E(_uiProperties.GetValueOrDefault("panel", "#1b2030"))}}}};--accent:{{{{E(_uiProperties.GetValueOrDefault("accent", "#7857ff"))}}}};--text:{{{{E(_uiProperties.GetValueOrDefault("color", "#f4f5fb"))}}}};--muted:#aab0c0;--radius:{{{{E(_uiProperties.GetValueOrDefault("radius", "14"))}}}}px}*{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--text);font:16px {{{{E(_uiProperties.GetValueOrDefault("font", "Inter,system-ui,sans-serif"))}}}};padding:32px}.app{max-width:{{{{E(_uiProperties.GetValueOrDefault("maxwidth", "960"))}}}}px;margin:auto}.panel{background:var(--panel);border:1px solid #30364a;border-radius:var(--radius);padding:20px;margin:12px 0}.muted{color:var(--muted)}.zl-image,.zl-video{display:block;max-width:100%;height:auto;border-radius:var(--radius);margin:12px 0}.zl-video{width:100%;background:#000}.zl-link{display:inline-block;color:var(--accent);font-weight:650;margin:8px 0}.zl-badge{display:inline-block;padding:4px 10px;border-radius:999px;background:var(--accent);color:#fff;font-size:12px;font-weight:700;margin:4px 0}.zl-divider{border:0;border-top:1px solid #48506a;margin:20px 0}button{background:var(--accent);color:white;border:0;border-radius:var(--radius);padding:11px 17px;font-weight:650;cursor:pointer}input{padding:11px;border-radius:9px;border:1px solid #48506a;background:#111522;color:white}h1{margin-top:0}
        </style></head><body><main class="app">{{{{body}}}}</main><script>document.querySelectorAll('button[data-action]').forEach(b=>b.addEventListener('click',()=>{const action=b.dataset.action;if(action==='downloadzip'){const a=document.createElement('a');a.href='{{{{E(_nameZip)}}}}.zip';a.download='{{{{E(_nameZip)}}}}.zip';a.click();}else if(action==='alert'){alert(b.dataset.message||'ZipLang action');}else if(action==='openurl'&&b.dataset.url){window.open(b.dataset.url,'_blank','noopener');}}));</script></body></html>
        """;
        await File.WriteAllTextAsync(Path.Combine(folder, "index.html"), html, new UTF8Encoding(false));
    }

    void RenderNode(UiNode n, StringBuilder b)
    {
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
        Directory.CreateDirectory(folder);
        var project = """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>WinExe</OutputType><TargetFramework>net10.0-windows</TargetFramework><UseWPF>true</UseWPF><Nullable>enable</Nullable></PropertyGroup><ItemGroup><PackageReference Include="Microsoft.Web.WebView2" Version="1.0.2903.40" /><Content Include="web\index.html" CopyToOutputDirectory="PreserveNewest" /></ItemGroup></Project>""";
        await File.WriteAllTextAsync(Path.Combine(folder, "ZipLangDesktop.csproj"), project);
        await File.WriteAllTextAsync(Path.Combine(folder, "App.xaml"), "<Application x:Class=\"ZipLangDesktop.App\" xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><Application.StartupUri>MainWindow.xaml</Application.StartupUri></Application>");
        await File.WriteAllTextAsync(Path.Combine(folder, "App.xaml.cs"), "namespace ZipLangDesktop; public partial class App : System.Windows.Application { }");
        await File.WriteAllTextAsync(Path.Combine(folder, "MainWindow.xaml"), "<Window x:Class=\"ZipLangDesktop.MainWindow\" xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" xmlns:wv2=\"clr-namespace:Microsoft.Web.WebView2.Wpf;assembly=Microsoft.Web.WebView2.Wpf\" Title=\"ZipLang App\" Width=\"1000\" Height=\"720\"><Grid><wv2:WebView2 x:Name=\"Browser\" /></Grid></Window>");
        Directory.CreateDirectory(Path.Combine(folder, "web"));
        var webIndex = Path.Combine(_root, "dist", "web", "index.html");
        if (File.Exists(webIndex)) File.Copy(webIndex, Path.Combine(folder, "web", "index.html"), true);
        await File.WriteAllTextAsync(Path.Combine(folder, "MainWindow.xaml.cs"), "using System; using System.IO; using System.Windows; namespace ZipLangDesktop; public partial class MainWindow : Window { public MainWindow(){ InitializeComponent(); Loaded += async (_,__) => { var p=Path.Combine(AppContext.BaseDirectory, \"web\", \"index.html\"); if(File.Exists(p)){ await Browser.EnsureCoreWebView2Async(); Browser.Source=new Uri(p); } }; } }");
        await File.WriteAllTextAsync(Path.Combine(folder, "README.md"), "# ZipLang Desktop output\nBuild on Windows 10/11 with .NET 10 SDK: `dotnet build -c Release`. Requires WebView2 Runtime. Copy `dist/web` next to the desktop output as documented in the root README.\n");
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
