using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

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
                case "version": Console.WriteLine("ZipLang 0.2.2"); return 0;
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
                            foreach (var source in ZipLangPathGuard.EnumerateFilesWithoutLinks(root))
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
ZipLang 0.2.2 — local-first project builder and ZIP packaging tool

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
  ziplang pkg remove <name>         Bỏ đăng ký package (giữ lại file đã cài)
  ziplang pkg uninstall <name>      Gỡ file package đã cài, xác nhận trước khi xóa
  ziplang pkg uninstall <name> --yes  Gỡ package không hỏi (dành cho AI/automation)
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

