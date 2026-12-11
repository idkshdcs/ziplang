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
        if ((File.GetAttributes(InstallRoot) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Refusing to install packages into a linked packages/ directory.");
        foreach (var item in selected)
        {
            var target = Path.GetFullPath(Path.Combine(InstallRoot, item.Key));
            if (!target.StartsWith(InstallRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Package path không hợp lệ.");
            if (Directory.Exists(target) && (File.GetAttributes(target) & FileAttributes.ReparsePoint) != 0)
                throw new IOException($"Refusing to install package '{item.Key}' into a linked destination.");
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

    public static async Task UninstallAsync(string name, bool assumeYes)
    {
        ValidateName(name);
        var manifest = await ReadAsync();
        var existing = manifest.Packages.Keys.FirstOrDefault(x => x.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
            throw new InvalidOperationException($"Không tìm thấy package '{name}' trong manifest.");

        var entry = manifest.Packages[existing];
        if (string.IsNullOrWhiteSpace(entry.InstalledAtUtc))
            throw new InvalidOperationException($"Package '{existing}' mới được đăng ký, chưa cài đặt. Dùng 'ziplang pkg remove {existing}' để bỏ đăng ký.");

        if (Directory.Exists(InstallRoot) && (File.GetAttributes(InstallRoot) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Refusing to uninstall through a linked packages/ directory.");

        var target = Path.GetFullPath(Path.Combine(InstallRoot, existing));
        var installPrefix = InstallRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        if (!target.StartsWith(installPrefix, StringComparison.OrdinalIgnoreCase)
            || !Path.GetDirectoryName(target)!.Equals(InstallRoot, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Từ chối gỡ: đường dẫn package nằm ngoài vùng packages/.");

        if (Directory.Exists(target))
        {
            var rootAttributes = File.GetAttributes(target);
            if ((rootAttributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Từ chối gỡ package vì thư mục gốc là symbolic link/reparse point.");
        }
        else if (File.Exists(target))
        {
            throw new IOException("Từ chối gỡ package vì đường dẫn cài đặt là file, không phải thư mục.");
        }

        Console.WriteLine($"Package: {existing}");
        Console.WriteLine($"Install path: packages/{existing}/");
        if (!assumeYes)
        {
            Console.Write($"Gỡ package này và chỉ các file bên trong thư mục trên? (y/N): ");
            var answer = Console.ReadLine();
            if (!string.Equals(answer, "y", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(answer, "yes", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("Đã hủy Uninstall. Không có file nào bị thay đổi.");
                return;
            }
        }

        if (Directory.Exists(target))
        {
            var files = new List<string>();
            var directories = new List<string>();
            CollectInstallEntries(target, files, directories);
            var total = files.Count + directories.Count;
            var completed = 0;

            foreach (var file in files)
            {
                File.Delete(file);
                completed++;
                PrintUninstallProgress(completed, total);
            }

            foreach (var directory in directories.OrderByDescending(x => x.Length))
            {
                var attributes = File.GetAttributes(directory);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    Directory.Delete(directory);
                else
                    Directory.Delete(directory, false);
                completed++;
                PrintUninstallProgress(completed, total);
            }

            // The package root itself is intentionally not part of the recursive
            // entry list; remove it explicitly after every owned child is gone.
            Directory.Delete(target, false);
            if (total == 0) PrintUninstallProgress(1, 1);
            Console.WriteLine();
        }

        // Remove the manifest entry only after filesystem cleanup succeeds.
        manifest.Packages.Remove(existing);
        await WriteAsync(manifest);
        Console.WriteLine($"✓ Đã gỡ package '{existing}'.");
        Console.WriteLine("  File ZIP, source code và cấu hình khác của project được giữ nguyên.");
    }

    private static void CollectInstallEntries(string directory, List<string> files, List<string> directories)
    {
        foreach (var path in Directory.EnumerateFileSystemEntries(directory))
        {
            var attributes = File.GetAttributes(path);
            var isDirectory = (attributes & FileAttributes.Directory) != 0;
            var isLink = (attributes & FileAttributes.ReparsePoint) != 0;
            if (isDirectory)
            {
                if (!isLink) CollectInstallEntries(path, files, directories);
                directories.Add(path);
            }
            else
            {
                files.Add(path);
            }
        }
    }

    private static void PrintUninstallProgress(int completed, int total)
    {
        var percent = total <= 0 ? 100 : (int)Math.Round(completed * 100d / total);
        const int width = 24;
        var filled = percent * width / 100;
        Console.Write($"\rUninstalling [{new string('#', filled)}{new string('-', width - filled)}] {percent,3}%");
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

    internal static void EnsureManifestLocationSafe(string root, string manifest)
    {
        var fullRoot = Path.GetFullPath(root);
        var fullManifest = Path.GetFullPath(manifest);
        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        if (!string.Equals(Path.GetDirectoryName(fullManifest), fullRoot, comparison))
            throw new InvalidOperationException("Package manifest must be a direct child of the project .ziplang directory.");

        // Reject a linked .ziplang directory or linked manifest before reading,
        // creating temporary files, or atomically replacing the manifest.
        _ = ZipLangPathGuard.EnsureWithinRoot(fullRoot, fullManifest);
    }

    private static async Task<PackageManifest> ReadAsync()
    {
        EnsureManifestLocationSafe(Root, Manifest);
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
        EnsureManifestLocationSafe(Root, Manifest);
        Directory.CreateDirectory(Root);
        EnsureManifestLocationSafe(Root, Manifest);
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
