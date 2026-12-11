using ZipLang.Runtime;
using System.Collections;
using System.Diagnostics;

internal static class CliCommandHandlers
{
    internal static async Task<int> DoeaklandAsync(string[] args)
    {
        if (args.Length < 2 || args[1] is not ("run" or "check" or "version" or "library" or "sandbox"))
            throw new ArgumentException("Usage: ziplang doeakland run <file.doe> | check <file.doe> | version | library ... | sandbox ...");

        var info = new ProcessStartInfo
        {
            FileName = OperatingSystem.IsWindows() ? "doeakland.exe" : "doeakland",
            WorkingDirectory = Directory.GetCurrentDirectory(),
            UseShellExecute = false
        };
        ApplyDoeaklandEnvironment(info);
        foreach (var argument in args.Skip(1))
            info.ArgumentList.Add(argument);

        using var process = Process.Start(info)
            ?? throw new InvalidOperationException("Could not start Doeakland CLI. Install Doeakland and ensure 'doeakland' is on PATH.");
        await process.WaitForExitAsync();
        return process.ExitCode;
    }

    internal static async Task<int> SandboxAsync(string[] args)
    {
        if (args.Length < 4 || !args[1].Equals("run", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Usage: ziplang sandbox run --language <python|nodejs|java|c|cpp|go> <source-file> [--timeout 1-60]");

        var info = new ProcessStartInfo
        {
            FileName = OperatingSystem.IsWindows() ? "doeakland.exe" : "doeakland",
            WorkingDirectory = Directory.GetCurrentDirectory(),
            UseShellExecute = false
        };
        ApplyDoeaklandEnvironment(info);
        foreach (var argument in args.Skip(1))
            info.ArgumentList.Add(argument);

        using var process = Process.Start(info)
            ?? throw new InvalidOperationException("Could not start Doeakland CLI. Install Doeakland 0.202 and ensure 'doeakland' is on PATH.");
        await process.WaitForExitAsync();
        return process.ExitCode;
    }

    internal static async Task<int> ZipAsync(string[] args)
    {
        if (args.Length < 2)
            throw new ArgumentException("Usage: ziplang zip <folder> [--output file.zip] [--force]");

        var outputIndex = Array.IndexOf(args, "--output");
        if (outputIndex >= 0 && (outputIndex + 1 >= args.Length || args[outputIndex + 1].StartsWith("--", StringComparison.Ordinal)))
            throw new ArgumentException("--output requires a ZIP file path.");

        var output = Value(args, "--output");
        if (output is null)
        {
            var folder = new DirectoryInfo(Path.GetFullPath(args[1])).Name;
            output = (string.IsNullOrWhiteSpace(folder) ? "Project" : folder) + ".zip";
        }

        for (var i = 2; i < args.Length; i++)
        {
            if (args[i].Equals("--output", StringComparison.OrdinalIgnoreCase)) { i++; continue; }
            if (!args[i].Equals("--force", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException($"Unknown zip option: {args[i]}");
        }

        await ZipLangPacker.PackDirectoryAsync(args[1], output, args.Contains("--force", StringComparer.OrdinalIgnoreCase));
        return 0;
    }

    internal static async Task<int> BuildAsync(string[] args)
    {
        var command = args[0].ToLowerInvariant();
        var file = args.Length > 1 ? args[1] : "main.zl";
        if (!File.Exists(file)) throw new FileNotFoundException($"Không tìm thấy file: {file}");

        var fullPath = Path.GetFullPath(file);
        var source = await File.ReadAllTextAsync(fullPath);
        if (command == "run" && ZipLangV03Runtime.IsV03Source(source))
        {
            using var monitor = new ZipLangSourceMonitor(fullPath);
            new ZipLangV03Runtime().Execute(source, cancellationToken: monitor.Token, fileName: fullPath);
            return 0;
        }

        if (ZipLangV03Runtime.IsV03Source(source))
            throw new InvalidOperationException("ZipLang 0.3.0 runtime source is executable with 'ziplang run'; declarative UI build targets remain on the compatible 0.2 project pipeline.");

        await ZipLangSyntax.CheckAsync(fullPath);
        var result = await new ZipLangInterpreter().ExecuteAsync(fullPath, Value(args, "--target") ?? "both");

        if (command == "run") Console.WriteLine("✓ Đã chạy ZipLang and generated output.");
        else if (command == "build") Console.WriteLine("✓ Build hoàn tất trong thư mục dist/.");
        else if (command == "pack")
            await ZipLangPacker.PackAsync(Value(args, "--name") ?? result.NameZip, result.NameZip);

        return 0;
    }

    internal static async Task<int> ImportAsync(string[] args)
    {
        if (args.Length < 2)
            throw new ArgumentException("Usage: ziplang use <github-url> [destination] [--template]");

        var destination = args.Skip(2).FirstOrDefault(x => !x.StartsWith("--", StringComparison.Ordinal));
        await GitHubImporter.ImportAsync(args[1], destination, args.Contains("--template", StringComparer.OrdinalIgnoreCase));
        return 0;
    }

    private static void ApplyDoeaklandEnvironment(ProcessStartInfo info)
    {
        var inherited = Environment.GetEnvironmentVariables()
            .Cast<DictionaryEntry>()
            .Select(entry => new KeyValuePair<string, string?>(
                Convert.ToString(entry.Key) ?? "",
                Convert.ToString(entry.Value)));

        info.Environment.Clear();
        foreach (var pair in DoeaklandExternalRuntime.BuildDoeaklandCliEnvironment(inherited))
            info.Environment[pair.Key] = pair.Value;
    }

    private static string? Value(string[] args, string option)
    {
        var index = Array.IndexOf(args, option);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}
