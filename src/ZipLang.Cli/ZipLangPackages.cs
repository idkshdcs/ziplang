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
        if (selected.Length == 0)
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(name)
                ? "Chưa có package nào. Dùng 'ziplang pkg add <name> <github-url>'."
                : $"Không tìm thấy package '{name}' trong manifest.");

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
            Console.WriteLine($"  {item.Key}  [{(installed ? "installed" : "registered")}]");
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
