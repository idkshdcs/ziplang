using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

static class ZipLangRegistry
{
    private sealed class Manifest
    {
        public int Version { get; set; } = 1;
        public string ProjectId { get; set; } = "";
        public string Registry { get; set; } = "";
        public List<FileSource> Files { get; set; } = [];
    }
    private sealed class FileSource
    {
        public string File { get; set; } = "";
        public string Branch { get; set; } = "";
        public string Path { get; set; } = "";
    }

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static string Meta => Path.Combine(Directory.GetCurrentDirectory(), ".ziplang");
    private static string ManifestPath => Path.Combine(Meta, "manifest.json");
    private static string KeyPath => Path.Combine(Meta, "secret.key");

    public static async Task InitializeAsync(string url)
    {
        var (owner, repo) = ParseRepo(url);
        if (File.Exists(ManifestPath)) throw new IOException("Project đã có registry. Dùng 'ziplang registry set <url>' để đổi.");
        Directory.CreateDirectory(Meta);
        var manifest = new Manifest { ProjectId = "ZL-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(5)), Registry = "https://github.com/" + owner + "/" + repo };
        await Save(manifest);
        if (!File.Exists(KeyPath)) await File.WriteAllTextAsync(KeyPath, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) + Environment.NewLine);
        IgnoreSecret();
        Console.WriteLine("✓ Registry: " + manifest.Registry);
        Console.WriteLine("✓ Project ID: " + manifest.ProjectId);
        Console.WriteLine("✓ Secret key đã tạo ngẫu nhiên tại .ziplang/secret.key (đã thêm vào .gitignore).");
        Console.WriteLine("Thêm file/branch: ziplang branch add <file> <lang-branch> <source-path>");
    }

    public static async Task SetRegistryAsync(string url)
    {
        var m = await Load();
        var (owner, repo) = ParseRepo(url);
        m.Registry = "https://github.com/" + owner + "/" + repo;
        await Save(m);
        Console.WriteLine("✓ Registry: " + m.Registry);
    }

    public static async Task AddFileAsync(string[] args)
    {
        if (args.Length < 5) throw new ArgumentException("Usage: ziplang branch add <local-file> <branch> <source-path>");
        var m = await Load();
        var file = SafeRelative(args[2]);
        var branch = args[3];
        var source = SafeRelative(args[4]);
        if (!branch.StartsWith("lang/", StringComparison.Ordinal)) throw new ArgumentException("Branch phải có dạng lang/python, lang/javascript...");
        var item = new FileSource { File = file, Branch = branch, Path = source };
        var old = m.Files.FindIndex(x => x.File.Equals(file, StringComparison.OrdinalIgnoreCase));
        if (old >= 0) m.Files[old] = item; else m.Files.Add(item);
        if (m.Files.Count > 200) throw new InvalidOperationException("Project tối đa 200 file mapping.");
        await Save(m);
        Console.WriteLine("✓ " + file + " <= " + branch + ":" + source);
    }

    public static async Task ListAsync()
    {
        var m = await Load();
        Console.WriteLine("Project ID: " + m.ProjectId);
        Console.WriteLine("Registry: " + m.Registry);
        foreach (var f in m.Files) Console.WriteLine(f.File + " <= " + f.Branch + ":" + f.Path);
        if (m.Files.Count == 0) Console.WriteLine("Chưa có file mapping.");
    }

    public static async Task SyncAsync()
    {
        var m = await Load();
        if (m.Files.Count == 0) throw new InvalidOperationException("Chưa có mapping. Dùng ziplang branch add ...");
        var (owner, repo) = ParseRepo(m.Registry);
        foreach (var f in m.Files)
        {
            var b = string.Join("/", f.Branch.Split('/').Select(Uri.EscapeDataString));
            var p = string.Join("/", f.Path.Split('/').Select(Uri.EscapeDataString));
            var url = "https://raw.githubusercontent.com/" + owner + "/" + repo + "/" + b + "/" + p;
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            var token = Environment.GetEnvironmentVariable("GITHUB_TOKEN");
            if (!string.IsNullOrWhiteSpace(token)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound) throw new InvalidOperationException("Không tìm thấy " + f.Path + " trên " + f.Branch);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is long len && len > 10 * 1024 * 1024) throw new InvalidOperationException("File vượt quá 10 MB: " + f.Path);
            await using var input = await response.Content.ReadAsStreamAsync();
            using var memory = new MemoryStream();
            var buffer = new byte[81920];
            int read;
            while ((read = await input.ReadAsync(buffer)) > 0)
            {
                if (memory.Length + read > 10 * 1024 * 1024) throw new InvalidOperationException("File vượt quá 10 MB: " + f.Path);
                await memory.WriteAsync(buffer.AsMemory(0, read));
            }
            var projectRoot = Path.GetFullPath(Directory.GetCurrentDirectory());
            var destination = ResolveSafeSyncDestination(projectRoot, f.File);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            // Revalidate after directory creation and immediately before writing. This
            // rejects pre-existing linked parents and linked destination files.
            destination = ResolveSafeSyncDestination(projectRoot, f.File);
            var temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
            ZipLangPathGuard.EnsureWithinRoot(projectRoot, temp);
            try
            {
                await File.WriteAllBytesAsync(temp, memory.ToArray());
                ZipLangPathGuard.EnsureWithinRoot(projectRoot, destination);
                File.Move(temp, destination, true);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
            Console.WriteLine("✓ " + f.File + " [" + f.Branch + "]");
        }
        Console.WriteLine("✓ Sync hoàn tất: " + m.Files.Count + " file.");
    }

    public static async Task ShowKeyAsync()
    {
        if (!File.Exists(KeyPath)) throw new FileNotFoundException("Chưa có secret key. Khởi tạo registry trước.");
        Console.WriteLine("Project ID: " + (await Load()).ProjectId);
        Console.WriteLine("SECRET KEY — giữ riêng, không commit lên GitHub:");
        Console.WriteLine((await File.ReadAllTextAsync(KeyPath)).Trim());
    }

    public static async Task SecurePackAsync(string input, string output)
    {
        var key = File.Exists(KeyPath) ? (await File.ReadAllTextAsync(KeyPath)).Trim() : throw new FileNotFoundException("Không có .ziplang/secret.key");
        await ZipLangVault.EncryptAsync(input, output, key);
        Console.WriteLine("✓ Đã mã hóa thành " + output + ". Chia sẻ secret key riêng cho người nhận.");
    }

    public static async Task SecureUnpackAsync(string input, string output)
    {
        var key = Environment.GetEnvironmentVariable("ZIPLANG_PROJECT_KEY");
        if (string.IsNullOrWhiteSpace(key) && File.Exists(KeyPath)) key = (await File.ReadAllTextAsync(KeyPath)).Trim();
        if (string.IsNullOrWhiteSpace(key)) throw new InvalidOperationException("Đặt ZIPLANG_PROJECT_KEY bằng secret key của người gửi.");
        await ZipLangVault.DecryptAsync(input, output, key);
        Console.WriteLine("✓ Đã giải mã thành " + output);
    }

    private static async Task<Manifest> Load()
    {
        if (!File.Exists(ManifestPath)) throw new FileNotFoundException("Chưa khởi tạo project. Chạy: ziplang \"https://github.com/idkshdcs/ziplang\"");
        return JsonSerializer.Deserialize<Manifest>(await File.ReadAllTextAsync(ManifestPath)) ?? throw new InvalidDataException("Manifest rỗng.");
    }
    private static Task Save(Manifest m)
    {
        Directory.CreateDirectory(Meta);
        return File.WriteAllTextAsync(ManifestPath, JsonSerializer.Serialize(m, JsonOptions), new UTF8Encoding(false));
    }
    private static string SafeRelative(string value)
    {
        var p = value.Replace('\\', '/').Trim();
        if (string.IsNullOrWhiteSpace(p) || p.StartsWith('/') || p.Contains(':') || p.Split('/').Any(x => x is "" or "." or ".."))
            throw new ArgumentException("Đường dẫn phải là relative path an toàn.");
        return p;
    }
    internal static string ResolveSafeSyncDestination(string root, string relative)
    {
        var fullRoot = Path.GetFullPath(root);
        var full = Path.Combine(fullRoot, SafeRelative(relative).Replace('/', Path.DirectorySeparatorChar));
        return ZipLangPathGuard.EnsureWithinRoot(fullRoot, full);
    }
    private static (string Owner, string Repo) ParseRepo(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != "https" || uri.Host != "github.com")
            throw new ArgumentException("Dùng URL HTTPS https://github.com/owner/repository");
        var parts = uri.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2) throw new ArgumentException("Nhập URL repository gốc, không thêm /tree/branch.");
        var repo = parts[1].EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? parts[1][..^4] : parts[1];
        if (!System.Text.RegularExpressions.Regex.IsMatch(parts[0], "^[A-Za-z0-9-]+$") || !System.Text.RegularExpressions.Regex.IsMatch(repo, "^[A-Za-z0-9_.-]+$"))
            throw new ArgumentException("Owner/repository không hợp lệ.");
        return (parts[0], repo);
    }
    private static void IgnoreSecret()
    {
        var path = Path.Combine(Directory.GetCurrentDirectory(), ".gitignore");
        var current = File.Exists(path) ? File.ReadAllText(path) : "";
        if (!current.Split('\n').Any(x => x.Trim() == ".ziplang/secret.key"))
            File.AppendAllText(path, (current.Length > 0 && !current.EndsWith('\n') ? Environment.NewLine : "") + ".ziplang/secret.key" + Environment.NewLine);
    }
}
