using ZipLang.Runtime;
using System.Text;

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
                case "version": Console.WriteLine($"ZipLang {ZipLangVersion.Current}"); return 0;
                case "key":
                {
                    if (args.Contains("--doeakland", StringComparer.OrdinalIgnoreCase)) throw new ArgumentException("Manage Doeakland keys with the Doeakland CLI: doeakland key install|status|remove.");
                    var product = "ziplang";
                    var action = args.Length > 1 ? args[1].ToLowerInvariant() : "status";
                    if (action == "install") await ProductKeyClient.InstallAsync(product);
                    else if (action == "status") await ProductKeyClient.StatusAsync(product);
                    else if (action == "remove") ProductKeyClient.Remove(product);
                    else throw new ArgumentException("Usage: ziplang key install|status|remove [--doeakland]");
                    return 0;
                }
                case "createkey":
                {
                    var scope = args.Skip(1).Where(x => x is "--zipland" or "--doeakland").ToArray();
                    if (scope.Length != 1 || args.Length != 2) throw new ArgumentException("Usage: createkey --zipland | createkey --doeakland");
                    var product = scope[0] == "--zipland" ? "ziplang" : "doeakland";
                    var repo = product == "ziplang" ? "https://github.com/idkshdcs/ziplang" : "https://github.com/idkshdcs/doeakland";
                    await ProductKeyClient.CreateKeyAsync(product, repo, false);
                    return 0;
                }
                case "resetkey":
                {
                    if (args.Length != 3 || args[1] != "--cd") throw new ArgumentException("Usage: resetkey --cd <canonical GitHub repository URL>");
                    await ProductKeyClient.ResetFromRepositoryAsync(args[2]);
                    return 0;
                }
                case "run-v03":
                {
                    var source = args.Length > 1 ? args[1] : "main.zl";
                    if (!File.Exists(source)) throw new FileNotFoundException($"Không tìm thấy file: {source}");
                    var fullPath = Path.GetFullPath(source);
                    var program = await File.ReadAllTextAsync(fullPath);
                    if (!program.Contains("calcutol:", StringComparison.Ordinal)) await ProductKeyClient.EnsureValidAsync("ziplang");
                    using var monitor = new ZipLangSourceMonitor(fullPath);
                    new ZipLangV03Runtime().Execute(program, cancellationToken: monitor.Token, fileName: fullPath);
                    return 0;
                }
                case "analyze":
                {
                    var source = args.Length > 1 ? args[1] : "main.zl";
                    if (!File.Exists(source)) throw new FileNotFoundException($"Không tìm thấy file: {source}");
                    var fullPath = Path.GetFullPath(source);
                    var text = await File.ReadAllTextAsync(fullPath);
                    ZipLangV03Runtime.Validate(text, fullPath);
                    Console.WriteLine($"✓ ZipLang 0.3.1 analysis OK: {fullPath}");
                    return 0;
                }
                case "check":
                {
                    var source = args.Length > 1 ? args[1] : "main.zl";
                    if (!File.Exists(source)) throw new FileNotFoundException($"Không tìm thấy file: {source}");
                    var fullPath = Path.GetFullPath(source);
                    var sourceText = await File.ReadAllTextAsync(fullPath);
                    if (ZipLangV03Runtime.IsV03Source(sourceText))
                        ZipLangV03Runtime.Validate(sourceText, fullPath);
                    else
                        await ZipLangSyntax.CheckAsync(fullPath);
                    Console.WriteLine($"✓ Syntax OK: {fullPath}");
                    return 0;
                }
                case "ui":
                {
                    await ProductKeyClient.EnsureValidAsync("ziplang");
                    if (args.Length == 2 && args[1] == "components") await ZipLangThemes.ComponentsAsync();
                    else if (args.Length == 3 && args[1] == "theme" && args[2] == "list") await ZipLangThemes.ListAsync();
                    else if (args.Length == 4 && args[1] == "theme" && args[2] == "use") await ZipLangThemes.UseAsync(args[3]);
                    else if (args.Length == 3 && args[1] == "theme" && args[2] == "show") await ZipLangThemes.ShowAsync();
                    else throw new ArgumentException("Usage: ziplang ui components | ui theme list | ui theme use <name> | ui theme show");
                    return 0;
                }
                case "pkg":
                case "package":
                    await ProductKeyClient.EnsureValidAsync("ziplang");
                    if (args.Length == 4 && args[1] == "add") await ZipLangPackages.AddAsync(args[2], args[3]);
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
                case "sandbox": return await CliCommandHandlers.SandboxAsync(args);
                case "doeakland": return await CliCommandHandlers.DoeaklandAsync(args);
                case "registry":
                    if (args.Length == 2 && args[1] == "verify")
                    {
                        var verified = DoeaklandExternalRuntime.VerifyRegistry(Directory.GetCurrentDirectory());
                        Console.WriteLine($"✓ Doeakland 0.202 registry contract verified ({verified.Count} adapters): {string.Join(", ", verified)}");
                    }
                    else if (args.Length == 3 && args[1] == "set")
                        await ZipLangRegistry.SetRegistryAsync(args[2]);
                    else
                        throw new ArgumentException("Usage: ziplang registry verify | registry set <github-repository-url>");
                    return 0;
                case "branch":
                    if (args.Length >= 2 && args[1] == "add") await ZipLangRegistry.AddFileAsync(args);
                    else if (args.Length == 2 && args[1] == "list") await ZipLangRegistry.ListAsync();
                    else throw new ArgumentException("Usage: ziplang branch add <file> <lang-branch> <source-path> | ziplang branch list");
                    return 0;
                case "sync":
                    await ZipLangRegistry.SyncAsync(); return 0;
                case "project-key":
                    await ZipLangRegistry.ShowKeyAsync(); return 0;
                case "secure-pack":
                    if (args.Length != 3) throw new ArgumentException("Usage: ziplang secure-pack <input.zip> <output.zlp>");
                    await ZipLangRegistry.SecurePackAsync(args[1], args[2]); return 0;
                case "secure-unpack":
                    if (args.Length != 3) throw new ArgumentException("Usage: ziplang secure-unpack <input.zlp> <output.zip>");
                    await ZipLangRegistry.SecureUnpackAsync(args[1], args[2]); return 0;
                case "init": await ProductKeyClient.EnsureValidAsync("ziplang"); Init(args.Length > 1 ? args[1] : "ZipLangProject"); return 0;
                case "verify":
                {
                    await ProductKeyClient.EnsureValidAsync("ziplang");
                    if (args.Length is < 2 or > 3 ||
                        (args.Length == 3 && args[2] is not ("--require-manifest" or "--allow-legacy")))
                        throw new ArgumentException("Usage: ziplang verify <archive.zip> [--allow-legacy]");
                    var requireManifest = !args.Contains("--allow-legacy", StringComparer.Ordinal) ||
                        args.Contains("--require-manifest", StringComparer.Ordinal);
                    var result = ZipLangArchiveVerifier.Verify(args[1], requireManifest);
                    Console.WriteLine($"✓ ZIP verified: {Path.GetFullPath(args[1])}");
                    Console.WriteLine($"  Entries: {result.EntryCount}");
                    Console.WriteLine($"  Uncompressed size: {FormatBytes(result.UncompressedBytes)}");
                    Console.WriteLine(result.ManifestVerified
                        ? $"  SHA-256 manifest: VERIFIED ({result.HashedEntryCount} files)"
                        : "  SHA-256 manifest: not present (legacy structural verification only)");
                    return 0;
                }
                case "zip": await ProductKeyClient.EnsureValidAsync("ziplang"); return await CliCommandHandlers.ZipAsync(args);
                case "run":
                    if (args.Length > 1 && File.Exists(args[1]))
                    {
                        var sourceText = await File.ReadAllTextAsync(args[1]);
                        if (!sourceText.Contains("calcutol:", StringComparison.Ordinal)) await ProductKeyClient.EnsureValidAsync("ziplang");
                    }
                    else await ProductKeyClient.EnsureValidAsync("ziplang");
                    return await CliCommandHandlers.BuildAsync(args);
                case "build":
                case "pack":
                    await ProductKeyClient.EnsureValidAsync("ziplang");
                    return await CliCommandHandlers.BuildAsync(args);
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
                case "sentinel":
                {
                    var action = args.Length > 1 ? args[1].ToLowerInvariant() : "scan";
                    var root = args.Length > 2 ? args[2] : Directory.GetCurrentDirectory();
                    if (action == "init")
                    {
                        if (args.Length > 4 || (args.Length == 4 && !int.TryParse(args[3], out _)))
                            throw new ArgumentException("Usage: ziplang sentinel init [project-root] [marker-count]");
                        var count = args.Length == 4 ? int.Parse(args[3]) : 8;
                        var created = ZipLangSentinel.Initialize(root, count);
                        Console.WriteLine($"✓ Security Sentinel initialized: {created} local canary markers.");
                    }
                    else if (action == "scan")
                    {
                        if (args.Length > 3) throw new ArgumentException("Usage: ziplang sentinel scan [project-root]");
                        var result = ZipLangSentinel.Scan(root);
                        Console.WriteLine($"Sentinel scan: {result.ScannedFiles} files, {result.ScannedBytes} bytes.");
                        if (result.Findings.Count == 0) Console.WriteLine("✓ No canary integrity changes detected.");
                        foreach (var finding in result.Findings)
                            Console.WriteLine($"[ALERT] {finding.Kind}: {finding.RelativePath}" + (finding.Count > 1 ? $" ({finding.Count} copies)" : ""));
                        return result.Findings.Count == 0 ? 0 : 2;
                    }
                    else throw new ArgumentException("Usage: ziplang sentinel init [project-root] [marker-count] | sentinel scan [project-root]");
                    return 0;
                }
                case "workspace":
                    await ProductKeyClient.EnsureValidAsync("ziplang");
                    await WorkspaceServer.RunAsync(args.Skip(1).ToArray());
                    return 0;
                case "preview":
                {
                    await ProductKeyClient.EnsureValidAsync("ziplang");
                    var file = args.Skip(1).FirstOrDefault(x => !x.StartsWith("--", StringComparison.Ordinal)) ?? "main.zl";
                    if (!File.Exists(file)) throw new FileNotFoundException($"Không tìm thấy file: {file}");
                    var fullPath = Path.GetFullPath(file);
                    await ZipLangSyntax.CheckAsync(fullPath);
                    await new ZipLangInterpreter().ExecuteAsync(fullPath, "web");
                    await PreviewServer.RunAsync(args.Skip(1).ToArray());
                    return 0;
                }
                case "import":
                case "use": await ProductKeyClient.EnsureValidAsync("ziplang"); return await CliCommandHandlers.ImportAsync(args);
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

    static void Init(string name)
    {
        Directory.CreateDirectory(name);
        File.WriteAllText(Path.Combine(name, "main.zl"), Examples.Starter, new UTF8Encoding(false));
        Console.WriteLine($"✓ Đã tạo {name}/main.zl");
    }

    static string FormatBytes(long bytes) => bytes < 1024 ? $"{bytes} B" : bytes < 1024 * 1024 ? $"{bytes / 1024d:0.##} KB" : $"{bytes / (1024d * 1024):0.##} MB";

    static void Help()
    {
        Console.WriteLine($"ZipLang {ZipLangVersion.Current} — local-first project builder, language runtime, and ZIP verification");
        Console.WriteLine("""
  ziplang "<github-repository-url>" Khởi tạo registry, Project ID và secret key ngẫu nhiên
  ziplang analyze [file.zl]          Phân tích ngữ nghĩa source ZipLang 0.3.1
  ziplang run-v03 [file.zl]          Alias tương thích cho runtime 0.3.1
  ziplang branch add <file> <branch> <source-path>  Gán một file vào branch riêng
  ziplang branch list               Liệt kê mapping file/branch
  ziplang sync                      Tải từng file từ branch đã chọn
  ziplang registry verify          Verify the complete Doeakland 0.202 adapter contract
  ziplang sandbox run --language <id> <source>  Run foreign code in Doeakland Docker sandbox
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
  ziplang key install|status|remove [--doeakland]  Quản lý key tháng trong Credential Manager\n  createkey --zipland|--doeakland  Cấp key (chỉ maintainer có admin secret)\n  resetkey --cd <GitHub repo URL>  Thu hồi key cũ và cấp lại
  ziplang secure-pack <zip> <zlp>   Mã hóa ZIP thành gói .zlp
  ziplang secure-unpack <zlp> <zip> Giải mã gói .zlp
  ziplang init [folder]             Tạo project mẫu
  ziplang check [file.zl]           Tự nhận diện và kiểm tra cú pháp 0.2/0.3
  ziplang run [file.zl]             Tự nhận diện: chạy 0.3 runtime hoặc project 0.2
  ziplang build [file.zl]           Build output (mặc định both)
  ziplang build main.zl --target web|desktop|both
  ziplang pack [file.zl] --name MyProject.zip
  ziplang zip <folder> [--output file.zip] [--force]  Create a ZIP without a .zl file
  ziplang verify <archive.zip> [--allow-legacy]  Strictly verify ZIP paths, content, and SHA-256 manifest
  ziplang use <github-url> [dir] [--template] Import a GitHub branch; extract language starter files
  ziplang import <github-url> [dir] Alias of use (no git required)
  ziplang vault encrypt|decrypt <input> <output>  AES-256-GCM protected ZLV1 file
  ziplang sentinel init [root] [count]  Create local integrity canaries (1-32)\n  ziplang sentinel scan [root]       Detect missing, modified, or copied canaries\n  ziplang workspace [--port 4783]   Open local GitHub Import + file editor + ZIP export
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
}

