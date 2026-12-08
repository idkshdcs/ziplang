using System.Text.Json;
using System.Text.RegularExpressions;

static class ZipLangThemes
{
    private const string ConfigPath = ".ziplang/theme.json";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly Dictionary<string, Dictionary<string, string>> Presets =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["midnight"] = new()
            {
                ["theme"] = "dark", ["background"] = "#10131c", ["panel"] = "#1b2030",
                ["accent"] = "#7857ff", ["color"] = "#f4f5fb", ["font"] = "Inter,system-ui,sans-serif",
                ["radius"] = "14", ["maxwidth"] = "960"
            },
            ["ocean"] = new()
            {
                ["theme"] = "dark", ["background"] = "#071b2c", ["panel"] = "#102b42",
                ["accent"] = "#22b8cf", ["color"] = "#e8f7ff", ["font"] = "Inter,system-ui,sans-serif",
                ["radius"] = "16", ["maxwidth"] = "1040"
            },
            ["forest"] = new()
            {
                ["theme"] = "dark", ["background"] = "#101d18", ["panel"] = "#1b3026",
                ["accent"] = "#55b879", ["color"] = "#effaf1", ["font"] = "Inter,system-ui,sans-serif",
                ["radius"] = "12", ["maxwidth"] = "1000"
            },
            ["sunrise"] = new()
            {
                ["theme"] = "light", ["background"] = "#fff7ed", ["panel"] = "#ffffff",
                ["accent"] = "#ea580c", ["color"] = "#292524", ["font"] = "Inter,system-ui,sans-serif",
                ["radius"] = "18", ["maxwidth"] = "960"
            },
            ["minimal"] = new()
            {
                ["theme"] = "light", ["background"] = "#f5f6f8", ["panel"] = "#ffffff",
                ["accent"] = "#2563eb", ["color"] = "#111827", ["font"] = "Arial,system-ui,sans-serif",
                ["radius"] = "8", ["maxwidth"] = "880"
            }
        };

    public static Task ListAsync()
    {
        Console.WriteLine("ZipLang UI themes");
        foreach (var preset in Presets.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            Console.WriteLine($"  {preset}");
        Console.WriteLine("\nDùng: ziplang ui theme use <name>");
        return Task.CompletedTask;
    }

    public static async Task UseAsync(string name)
    {
        if (!Presets.TryGetValue(name, out var properties))
            throw new ArgumentException($"Theme '{name}' không tồn tại. Chạy 'ziplang ui theme list' để xem danh sách.");

        var document = new ThemeDocument { Name = name, Properties = new Dictionary<string, string>(properties) };
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
        var temp = ConfigPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(document, JsonOptions));
            File.Move(temp, ConfigPath, true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
        Console.WriteLine($"✓ Đã chọn theme '{name}' cho project hiện tại.");
        Console.WriteLine("Build lại project để áp dụng: ziplang build main.zl");
    }

    public static async Task ShowAsync()
    {
        if (!File.Exists(ConfigPath))
        {
            Console.WriteLine("Project đang dùng theme mặc định (midnight).");
            return;
        }

        var document = await ReadAsync();
        Console.WriteLine($"Theme: {document.Name}");
        foreach (var pair in document.Properties.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
            Console.WriteLine($"  {pair.Key} = {pair.Value}");
    }

    public static async Task ApplyAsync(Dictionary<string, string> target)
    {
        if (!File.Exists(ConfigPath)) return;
        var document = await ReadAsync();
        foreach (var pair in document.Properties)
            target[pair.Key] = pair.Value;
    }

    public static Task ComponentsAsync()
    {
        Console.WriteLine("Built-in ZipLang UI components");
        Console.WriteLine("  window  — app/page container (theme, background, width, height)");
        Console.WriteLine("  text    — text content");
        Console.WriteLine("  button  — clickable action (color, icon, action)");
        Console.WriteLine("  card    — content panel");
        Console.WriteLine("  input   — text input");
        Console.WriteLine("  embed   — titled content/embed panel (title, description, color, footer, image, url)");
        Console.WriteLine("  image   — responsive image (src, alt)");
        Console.WriteLine("  video   — native video player (src, poster, controls)");
        Console.WriteLine("  link    — safe external link (url)");
        Console.WriteLine("  badge   — compact status/label");
        Console.WriteLine("  divider — visual section separator");
        Console.WriteLine("\nMedia and link URLs must use http:// or https://.");
        Console.WriteLine("Components are declarative and rendered by the ZipLang runtime.");
        Console.WriteLine("Usage examples: see examples/hello.zl and the Language Guide in the Wiki.");
        return Task.CompletedTask;
    }

    private static async Task<ThemeDocument> ReadAsync()
    {
        await using var stream = File.OpenRead(ConfigPath);
        var document = await JsonSerializer.DeserializeAsync<ThemeDocument>(stream, JsonOptions)
            ?? throw new InvalidDataException("Theme config rỗng hoặc không hợp lệ.");
        if (document.Properties is null || document.Properties.Count > 16)
            throw new InvalidDataException("Theme config có danh sách thuộc tính không hợp lệ.");

        var allowed = new HashSet<string>(
            ["theme", "background", "panel", "accent", "color", "font", "radius", "maxwidth"],
            StringComparer.OrdinalIgnoreCase);
        foreach (var pair in document.Properties)
        {
            if (!allowed.Contains(pair.Key) || !IsSafeValue(pair.Key, pair.Value))
                throw new InvalidDataException($"Theme config chứa giá trị không hợp lệ: {pair.Key}.");
        }
        return document;
    }

    private static bool IsSafeValue(string key, string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 100) return false;
        return key.ToLowerInvariant() switch
        {
            "theme" => value is "light" or "dark",
            "background" or "panel" or "accent" or "color" => Regex.IsMatch(value, "^#[0-9a-fA-F]{6}([0-9a-fA-F]{2})?$"),
            "font" => Regex.IsMatch(value, "^[A-Za-z0-9 ,_-]{1,80}$"),
            "radius" => int.TryParse(value, out var radius) && radius is >= 0 and <= 32,
            "maxwidth" => int.TryParse(value, out var width) && width is >= 320 and <= 1920,
            _ => false
        };
    }

    private sealed class ThemeDocument
    {
        public string Name { get; set; } = "custom";
        public Dictionary<string, string> Properties { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }
}
