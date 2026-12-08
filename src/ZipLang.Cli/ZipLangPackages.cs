using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

static class ZipLangPackages
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static readonly Regex NamePattern = new("^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$", RegexOptions.CultureInvariant);
    private static readonly string Root = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, ".ziplang"));
    private static readonly string Manifest = Path.Combine(Root, "packages.json");
    private static readonly string InstallRoot = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "packages"));

    private sealed class PackageManifest
    {
        public int Version { get; set; } = 1;
        public SortedDictionary<string, PackageEntry> Packages { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class PackageEntry
    {
        public string Repository { get; set; } = "";
        public string? InstalledAtUtc { get; set; }
        public string VerificationStatus { get; set; } = "NOT VERIFIED";
        public string? VerifiedAtUtc { get; set; }
        public string? VerifiedFingerprint { get; set; }
        public string? VerificationReport { get; set; }
    }

    public static async Task AddAsync(string name, string repository)
    {
        ValidateName(name);
        ValidateRepository(repository);
        var manifest = await ReadAsync();
        if (manifest.Packages.ContainsKey(name))
            throw new InvalidOperationException($"Package '{name}' đã có trong manifest. Dùng 'ziplang pkg remove {name}' trước khi thêm lại.");
        manifest.Packages.Add(name, new PackageEntry { Repository = repository });
        await WriteAsync(manifest);
        Console.WriteLine($"✓ Đã thêm {name} → {repository}");
        Console.WriteLine($"  Cài bằng: ziplang pkg install {name}");
    }

    public static async Task InstallAsync(string? name)
    {
        var manifest = await ReadAsync();
        var selected = string.IsNullOrWhiteSpace(name)
            ? manifest.Packages.ToArray()
            : manifest.Packages.Where(x => x.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (selected.Length == 0 && !string.IsNullOrWhiteSpace(name))
        {
            var catalogPackage = await ZipLangCommunityRegistry.FindAsync(name);
            if (catalogPackage is null)
                throw new InvalidOperationException($"Không tìm thấy '{name}' trong project hoặc Community Registry. Dùng 'ziplang pkg search <từ-khóa>'.");
            ValidateRepository(catalogPackage.Repository);
            if (!manifest.Packages.ContainsKey(catalogPackage.Name))
            {
                manifest.Packages.Add(catalogPackage.Name, new PackageEntry { Repository = catalogPackage.Repository });
                await WriteAsync(manifest);
            }
            manifest = await ReadAsync();
            selected = manifest.Packages.Where(x => x.Key.Equals(catalogPackage.Name, StringComparison.OrdinalIgnoreCase)).ToArray();
        }
        if (selected.Length == 0)
            throw new InvalidOperationException("Chưa có package nào. Dùng 'ziplang pkg add <name> <github-url>'.");

        Directory.CreateDirectory(InstallRoot);
        foreach (var item in selected)
        {
            var target = Path.GetFullPath(Path.Combine(InstallRoot, item.Key));
            if (!target.StartsWith(InstallRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Package path không hợp lệ.");
            if (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any())
                throw new IOException($"Thư mục package đã tồn tại và không trống: {target}. Hãy di chuyển hoặc xóa thư mục này trước khi cài lại.");

            Console.WriteLine($"[ZipLang] Đang cài {item.Key}...");
            await GitHubImporter.ImportAsync(item.Value.Repository, target);
            item.Value.InstalledAtUtc = DateTimeOffset.UtcNow.ToString("O");
            await WriteAsync(manifest);
            Console.WriteLine($"✓ Đã cài {item.Key} vào packages/{item.Key}/");
        }
    }

    public static async Task VerifyAsync(string? name)
    {
        var manifest = await ReadAsync();
        var selected = string.IsNullOrWhiteSpace(name)
            ? manifest.Packages.ToArray()
            : manifest.Packages.Where(x => x.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (selected.Length == 0)
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(name)
                ? "Chưa có package nào để xác minh."
                : $"Không tìm thấy package '{name}' trong manifest.");

        foreach (var item in selected)
        {
            var temp = Path.Combine(Path.GetTempPath(), "ziplang-verify-" + Guid.NewGuid().ToString("N"));
            item.Value.VerificationStatus = "VERIFYING";
            item.Value.VerificationReport = "Đang tải và kiểm tra cấu trúc repository.";
            await WriteAsync(manifest);
            try
            {
                await GitHubImporter.ImportAsync(item.Value.Repository, temp);
                var files = Directory.EnumerateFiles(temp, "*", SearchOption.AllDirectories).ToArray();
                if (files.Length == 0)
                    throw new InvalidDataException("Repository không chứa file nào.");

                using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(
                    System.Security.Cryptography.HashAlgorithmName.SHA256);
                foreach (var file in files.OrderBy(x => Path.GetRelativePath(temp, x), StringComparer.Ordinal))
                {
                    var relative = Path.GetRelativePath(temp, file).Replace('\\', '/');
                    hash.AppendData(Encoding.UTF8.GetBytes(relative + "\\0"));
                    await using var stream = File.OpenRead(file);
                    var buffer = new byte[81920];
                    int read;
                    while ((read = await stream.ReadAsync(buffer)) > 0)
                        hash.AppendData(buffer.AsSpan(0, read));
                }

                var fingerprint = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
                var warnings = files.Where(x => new[] { ".exe", ".dll", ".ps1", ".bat", ".cmd", ".sh" }
                    .Contains(Path.GetExtension(x), StringComparer.OrdinalIgnoreCase)).ToArray();
                item.Value.VerificationStatus = "VERIFIED";
                item.Value.VerifiedAtUtc = DateTimeOffset.UtcNow.ToString("O");
                item.Value.VerifiedFingerprint = fingerprint;
                item.Value.VerificationReport = $"Archive hợp lệ; {files.Length} file; SHA-256 fingerprint đã ghi nhận."
                    + (warnings.Length > 0 ? $" Có {warnings.Length} file thực thi/script cần review thủ công." : " Không phát hiện đuôi file thực thi/script phổ biến.");
                Console.WriteLine($"✓ {item.Key}: VERIFIED");
                Console.WriteLine($"  {item.Value.VerificationReport}");
                Console.WriteLine($"  Fingerprint: {fingerprint}");
            }
            catch (Exception ex)
            {
                item.Value.VerificationStatus = "VERIFICATION FAILED";
                item.Value.VerifiedAtUtc = DateTimeOffset.UtcNow.ToString("O");
                item.Value.VerifiedFingerprint = null;
                item.Value.VerificationReport = ex.Message;
                Console.WriteLine($"✗ {item.Key}: VERIFICATION FAILED — {ex.Message}");
            }
            finally
            {
                if (Directory.Exists(temp)) Directory.Delete(temp, true);
                await WriteAsync(manifest);
            }
        }
    }

    public static async Task ListAsync()
    {
        var manifest = await ReadAsync();
        if (manifest.Packages.Count == 0)
        {
            Console.WriteLine("Chưa có package. Thêm package bằng: ziplang pkg add <name> <github-url>");
            return;
        }

        Console.WriteLine("ZipLang packages:");
        foreach (var item in manifest.Packages)
        {
            var installed = !string.IsNullOrWhiteSpace(item.Value.InstalledAtUtc);
            Console.WriteLine($"  {item.Key}  [{(installed ? "installed" : "registered")}]  [{item.Value.VerificationStatus}]");
            if (!string.IsNullOrWhiteSpace(item.Value.VerificationReport))
                Console.WriteLine($"    Verify: {item.Value.VerificationReport}");
            Console.WriteLine($"    {item.Value.Repository}");
        }
    }

    public static async Task RemoveAsync(string name)
    {
        ValidateName(name);
        var manifest = await ReadAsync();
        var existing = manifest.Packages.Keys.FirstOrDefault(x => x.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (existing is null) throw new InvalidOperationException($"Không tìm thấy package '{name}'.");
        manifest.Packages.Remove(existing);
        await WriteAsync(manifest);
        Console.WriteLine($"✓ Đã xóa đăng ký package '{existing}'.");
        var installedPath = Path.Combine(InstallRoot, existing);
        if (Directory.Exists(installedPath))
            Console.WriteLine($"  Các file đã cài vẫn được giữ tại packages/{existing}/; hãy xóa thư mục đó nếu không cần nữa.");
    }

    private static void ValidateName(string name)
    {
        if (!NamePattern.IsMatch(name) || name is "." or "..")
            throw new ArgumentException("Tên package chỉ được chứa chữ, số, dấu chấm, gạch ngang hoặc gạch dưới (tối đa 64 ký tự).");
    }

    private static void ValidateRepository(string repository)
    {
        if (!Uri.TryCreate(repository, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Package source phải là URL HTTPS công khai trên github.com.");
        var parts = uri.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2 || parts[0] is "." or ".." || parts[1] is "." or "..")
            throw new ArgumentException("URL package cần dạng https://github.com/owner/repository hoặc /tree/branch.");
    }

    private static async Task<PackageManifest> ReadAsync()
    {
        if (!File.Exists(Manifest)) return new PackageManifest();
        await using var stream = File.OpenRead(Manifest);
        var manifest = await JsonSerializer.DeserializeAsync<PackageManifest>(stream, JsonOptions)
            ?? throw new InvalidDataException("Package manifest bị lỗi hoặc rỗng.");
        if (manifest.Version != 1 || manifest.Packages is null)
            throw new InvalidDataException("Phiên bản package manifest không được hỗ trợ.");
        return manifest;
    }

    private static async Task WriteAsync(PackageManifest manifest)
    {
        Directory.CreateDirectory(Root);
        var temp = Manifest + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await JsonSerializer.SerializeAsync(stream, manifest, JsonOptions);
            File.Move(temp, Manifest, true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
