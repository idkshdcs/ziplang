using System.Diagnostics;
using System.Collections;
using System.Text;
using System.Text.Json;

internal static class DoeaklandExternalRuntime
{
    private sealed record Adapter(
        string Id, string[] Executables, int TimeoutSeconds, int MaxSourceBytes,
        int MaxOutputBytesPerStream, string SourceTransport, string Repository, string BranchUrl);

    private static readonly string[] SupportedLanguages = ["python", "nodejs", "java", "c", "cpp", "go"];

    public static IReadOnlyList<string> VerifyRegistry(string workingDirectory)
    {
        var registryPath = Environment.GetEnvironmentVariable("DOEAKLAND_REGISTRY_PATH");
        if (string.IsNullOrWhiteSpace(registryPath))
        {
            var candidates = new[]
            {
                Path.Combine(workingDirectory, ".doeakland", "registry", "languages.json"),
                Path.Combine(workingDirectory, "registry", "languages.json")
            };
            registryPath = candidates.FirstOrDefault(File.Exists);
        }
        if (string.IsNullOrWhiteSpace(registryPath) || !File.Exists(registryPath))
            throw new InvalidOperationException("Doeakland registry is required. Place languages.json in .doeakland/registry; ZipLang will not fetch it online.");
        if (new FileInfo(registryPath).Length > 1024 * 1024)
            throw new InvalidDataException("Doeakland registry exceeds the 1 MiB size limit.");

        using (var document = JsonDocument.Parse(File.ReadAllText(registryPath), new JsonDocumentOptions { MaxDepth = 16 }))
        {
            var root = document.RootElement;
            if (root.GetProperty("schemaVersion").GetInt32() != 2 ||
                RequiredString(root, "version") != "0.202" ||
                RequiredString(root, "registry") != "Doeakland" ||
                !root.TryGetProperty("languages", out var languages) ||
                languages.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("Unsupported Doeakland 0.202 registry format.");

            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in languages.EnumerateArray())
            {
                var id = RequiredString(item, "id");
                if (!System.Text.RegularExpressions.Regex.IsMatch(id, "^[a-z][a-z0-9_-]*$") || !ids.Add(id))
                    throw new InvalidDataException($"Invalid or duplicate Doeakland language id '{id}'.");
            }
            if (!ids.SetEquals(SupportedLanguages))
                throw new InvalidDataException("Doeakland 0.202 must contain exactly the six supported language adapters: Python, Node.js, Java, C, C++, and Go.");
        }

        foreach (var language in SupportedLanguages)
            _ = Load(language, workingDirectory);
        return SupportedLanguages;
    }

    public static void Execute(string language, string code, TextWriter output, CancellationToken cancellationToken, string workingDirectory)
    {
        var adapter = Load(language, workingDirectory);
        if (Encoding.UTF8.GetByteCount(code) > adapter.MaxSourceBytes)
            throw new InvalidOperationException($"{language} code snippets are limited to {adapter.MaxSourceBytes / 1024} KiB.");
        cancellationToken.ThrowIfCancellationRequested();
        var tempRoot = Path.Combine(Path.GetTempPath(), "ziplang-" + language + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        try
        {
            var sourcePath = Path.Combine(tempRoot, language switch
            {
                "java" => "Main.java",
                "c" => "main.c",
                "cpp" => "main.cpp",
                "go" => "main.go",
                _ => "source.txt"
            });
            var outputPath = Path.Combine(tempRoot, OperatingSystem.IsWindows() ? "program.exe" : "program");
            if (adapter.SourceTransport == "temporary-file")
                File.WriteAllText(sourcePath, code, new UTF8Encoding(false));

            var deadline = DateTime.UtcNow.AddSeconds(adapter.TimeoutSeconds);
            var executables = adapter.Executables;
            var primary = executables[0];
            ProcessResult result;
            try
            {
                switch (language)
                {
                case "python":
                    result = RunWithFallback(executables, new[] { "-c", code }, workingDirectory, deadline, cancellationToken, adapter.MaxOutputBytesPerStream);
                    break;
                case "nodejs":
                    result = Run(primary, new[] { "-e", code }, workingDirectory, deadline, cancellationToken, adapter.MaxOutputBytesPerStream);
                    break;
                case "java":
                    result = Run(primary, new[] { "-Dfile.encoding=UTF-8", sourcePath }, workingDirectory, deadline, cancellationToken, adapter.MaxOutputBytesPerStream);
                    break;
                case "go":
                    result = Run(primary, new[] { "run", sourcePath }, workingDirectory, deadline, cancellationToken, adapter.MaxOutputBytesPerStream);
                    break;
                case "c":
                case "cpp":
                {
                    var compileArgs = language == "c"
                        ? new[] { sourcePath, "-o", outputPath }
                        : new[] { "-std=c++20", sourcePath, "-o", outputPath };
                    var compilerResult = RunWithFallback(executables, compileArgs, workingDirectory, deadline, cancellationToken, adapter.MaxOutputBytesPerStream);
                    if (compilerResult.ExitCode != 0)
                        throw new InvalidOperationException($"{language} compilation failed with code {compilerResult.ExitCode}: {compilerResult.Stderr.Trim()}");
                    result = Run(outputPath, Array.Empty<string>(), workingDirectory, deadline, cancellationToken, adapter.MaxOutputBytesPerStream);
                    break;
                }
                default:
                    throw new InvalidOperationException($"Unsupported Doeakland language adapter '{language}'.");
                }
            }
            catch (TimeoutException ex)
            {
                throw new TimeoutException($"Doeakland {language} code exceeded the {adapter.TimeoutSeconds}-second execution limit (source: {adapter.Repository}, branch: {adapter.BranchUrl}).", ex);
            }

            if (result.ExitCode != 0)
                throw new InvalidOperationException($"{language} exited with code {result.ExitCode}: {result.Stderr.Trim()}");
            output.Write(result.Stdout);
            if (!string.IsNullOrWhiteSpace(result.Stderr))
                output.Write(result.Stderr);
        }
        finally
        {
            try { Directory.Delete(tempRoot, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private sealed record ProcessResult(int ExitCode, string Stdout, string Stderr);

    private static ProcessResult RunWithFallback(
        IReadOnlyList<string> executables, IReadOnlyList<string> arguments, string workingDirectory,
        DateTime deadline, CancellationToken cancellationToken, int maxOutputBytes)
    {
        System.ComponentModel.Win32Exception? lastError = null;
        foreach (var executable in executables)
        {
            try { return Run(executable, arguments, workingDirectory, deadline, cancellationToken, maxOutputBytes); }
            catch (System.ComponentModel.Win32Exception ex) { lastError = ex; }
        }
        throw new InvalidOperationException("Required local runtime or toolchain was not found on PATH. Install it manually; ZipLang never downloads it.", lastError);
    }

    private static ProcessResult Run(
        string executable, IReadOnlyList<string> arguments, string workingDirectory,
        DateTime deadline, CancellationToken cancellationToken, int maxOutputBytes)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var remaining = deadline - DateTime.UtcNow;
        if (remaining <= TimeSpan.Zero)
            throw new TimeoutException("Doeakland execution exceeded its configured time limit.");

        var info = new ProcessStartInfo
        {
            FileName = executable,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            CreateNoWindow = true
        };
        var inheritedEnvironment = Environment.GetEnvironmentVariables()
            .Cast<DictionaryEntry>()
            .Select(entry => new KeyValuePair<string, string?>(
                Convert.ToString(entry.Key) ?? "",
                Convert.ToString(entry.Value)));
        info.Environment.Clear();
        foreach (var pair in BuildRuntimeEnvironment(executable, inheritedEnvironment))
            info.Environment[pair.Key] = pair.Value;
        foreach (var argument in arguments)
            info.ArgumentList.Add(argument);

        using var process = new Process { StartInfo = info };
        try
        {
            if (!process.Start())
                throw new InvalidOperationException($"Could not start local executable '{executable}'.");
        }
        catch (System.ComponentModel.Win32Exception)
        {
            throw;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(remaining);
        var stdoutTask = ReadBoundedAsync(process.StandardOutput, timeout.Token, maxOutputBytes);
        var stderrTask = ReadBoundedAsync(process.StandardError, timeout.Token, maxOutputBytes);
        var exitTask = process.WaitForExitAsync(timeout.Token);
        try
        {
            var firstCompleted = Task.WhenAny(exitTask, stdoutTask, stderrTask).GetAwaiter().GetResult();
            if (firstCompleted != exitTask)
                firstCompleted.GetAwaiter().GetResult();

            exitTask.GetAwaiter().GetResult();
            return new ProcessResult(process.ExitCode, stdoutTask.GetAwaiter().GetResult(), stderrTask.GetAwaiter().GetResult());
        }
        catch (OperationCanceledException)
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
            try { process.WaitForExit(5000); } catch (InvalidOperationException) { }
            Observe(stdoutTask, stderrTask, exitTask);
            if (cancellationToken.IsCancellationRequested)
                throw;
            throw new TimeoutException("Doeakland execution exceeded its configured time limit.");
        }
        catch
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
            try { process.WaitForExit(5000); } catch (InvalidOperationException) { }
            Observe(stdoutTask, stderrTask, exitTask);
            throw;
        }
    }

    private static readonly HashSet<string> RuntimeEnvironmentAllowlist = new(
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal)
    {
        "PATH", "PATHEXT", "SystemRoot", "WINDIR", "COMSPEC",
        "TEMP", "TMP", "TMPDIR",
        "HOME", "USERPROFILE", "HOMEDRIVE", "HOMEPATH",
        "APPDATA", "LOCALAPPDATA",
        "LANG", "LC_ALL", "LC_CTYPE", "TZ", "TERM",
        "JAVA_HOME", "GOROOT", "GOPATH", "GOCACHE",
        "CC", "CXX", "AR", "SDKROOT", "DEVELOPER_DIR",
        "INCLUDE", "LIB", "LIBPATH",
        "DOTNET_ROOT", "DOTNET_ROOT_X64", "DOTNET_ROOT_X86"
    };

    internal static Dictionary<string, string> BuildRuntimeEnvironment(
        string executable, IEnumerable<KeyValuePair<string, string?>> variables)
    {
        var environment = FilterRuntimeEnvironment(variables);
        if (executable.Equals("go", StringComparison.Ordinal))
        {
            environment["GOTOOLCHAIN"] = "local";
            environment["GOPROXY"] = "off";
            environment["GOSUMDB"] = "off";
        }
        if (executable is "python" or "python3")
        {
            environment["PYTHONIOENCODING"] = "utf-8";
            environment["PYTHONUTF8"] = "1";
        }
        return environment;
    }

    internal static Dictionary<string, string> FilterRuntimeEnvironment(
        IEnumerable<KeyValuePair<string, string?>> variables)
    {
        var filtered = new Dictionary<string, string>(
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (var (key, value) in variables)
        {
            if (value is not null && RuntimeEnvironmentAllowlist.Contains(key))
                filtered[key] = value;
        }
        return filtered;
    }

    internal static Dictionary<string, string> BuildDoeaklandCliEnvironment(
        IEnumerable<KeyValuePair<string, string?>> variables)
    {
        var source = variables.ToArray();
        var environment = FilterRuntimeEnvironment(source);
        var comparer = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        foreach (var key in new[] { "PRODUCT_KEY_ISSUER_URL", "DOEAKLAND_LICENSE_ISSUER_URL", "DOEAKLAND_LICENSE_PUBLIC_KEY", "DOEAKLAND_REGISTRY_PATH" })
        {
            var value = source.FirstOrDefault(pair => pair.Key.Equals(key, comparer)).Value;
            if (!string.IsNullOrWhiteSpace(value))
                environment[key] = value;
        }

        return environment;
    }

    private static async Task<string> ReadBoundedAsync(StreamReader reader, CancellationToken token, int maximumBytes)
    {
        var builder = new StringBuilder();
        var buffer = new char[8192];
        var bytes = 0;
        while (true)
        {
            var count = await reader.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false);
            if (count == 0) return builder.ToString();
            bytes += Encoding.UTF8.GetByteCount(buffer, 0, count);
            if (bytes > maximumBytes)
                throw new InvalidOperationException($"Doeakland stdout/stderr exceeded the {maximumBytes / (1024 * 1024)} MiB per-stream UTF-8 output limit.");
            builder.Append(buffer, 0, count);
        }
    }

    private static void Observe(params Task[] tasks)
    {
        try { Task.WhenAll(tasks).GetAwaiter().GetResult(); }
        catch (OperationCanceledException) { }
        catch (InvalidOperationException) { }
        catch (IOException) { }
    }

    private static Adapter Load(string language, string projectRoot)
    {
        var registryPath = Environment.GetEnvironmentVariable("DOEAKLAND_REGISTRY_PATH");
        if (string.IsNullOrWhiteSpace(registryPath))
        {
            var candidates = new[]
            {
                Path.Combine(projectRoot, ".doeakland", "registry", "languages.json"),
                Path.Combine(projectRoot, "registry", "languages.json")
            };
            registryPath = candidates.FirstOrDefault(File.Exists);
        }
        if (string.IsNullOrWhiteSpace(registryPath) || !File.Exists(registryPath))
            throw new InvalidOperationException($"Doeakland registry entry '{language}' is required. Place languages.json in .doeakland/registry; ZipLang will not fetch it online.");
        if (new FileInfo(registryPath).Length > 1024 * 1024)
            throw new InvalidDataException("Doeakland registry exceeds the 1 MiB size limit.");

        using var document = JsonDocument.Parse(File.ReadAllText(registryPath), new JsonDocumentOptions { MaxDepth = 16 });
        var root = document.RootElement;
        if (root.GetProperty("schemaVersion").GetInt32() != 2 ||
            RequiredString(root, "version") != "0.202" ||
            root.GetProperty("registry").GetString() != "Doeakland" ||
            !root.TryGetProperty("languages", out var languages) ||
            languages.ValueKind != JsonValueKind.Array || languages.GetArrayLength() > 128)
            throw new InvalidDataException("Unsupported Doeakland registry format.");

        JsonElement entry = default;
        var found = false;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in languages.EnumerateArray())
        {
            var id = RequiredString(item, "id");
            if (!System.Text.RegularExpressions.Regex.IsMatch(id, "^[a-z][a-z0-9_-]*$") || !ids.Add(id))
                throw new InvalidDataException($"Invalid or duplicate Doeakland language id '{id}'.");
            if (id == language) { entry = item; found = true; }
        }
        if (!found)
            throw new InvalidDataException($"Doeakland registry has no '{language}' adapter.");

        var expected = language switch
        {
            "python" => ("https://github.com/python/cpython", "main", new[] { "-c", "{code}" }),
            "nodejs" => ("https://github.com/nodejs/node", "main", new[] { "-e", "{code}" }),
            "java" => ("https://github.com/openjdk/jdk", "master", new[] { "-Dfile.encoding=UTF-8", "{source}" }),
            "c" => ("https://github.com/gcc-mirror/gcc", "master", new[] { "{source}", "-o", "{output}" }),
            "cpp" => ("https://github.com/gcc-mirror/gcc", "master", new[] { "-std=c++20", "{source}", "-o", "{output}" }),
            "go" => ("https://github.com/golang/go", "master", new[] { "run", "{source}" }),
            _ => throw new InvalidOperationException($"Unsupported Doeakland language adapter '{language}'.")
        };

        var status = RequiredString(entry, "status");
        if (status != "supported")
            throw new InvalidDataException($"Doeakland {language} adapter is not supported by this runtime.");
        var upstream = entry.GetProperty("upstream");
        var repository = RequiredString(upstream, "repository");
        var branch = RequiredString(upstream, "branch");
        var branchUrl = RequiredString(upstream, "branchUrl");
        if (repository != expected.Item1 || branch != expected.Item2 ||
            branchUrl != repository + "/tree/" + branch)
            throw new InvalidDataException($"Doeakland {language} upstream provenance is invalid.");

        var ziplang = entry.GetProperty("ziplang");
        if (RequiredString(ziplang, "syntax") != $"calcutol:{language}(code)" ||
            RequiredString(ziplang, "adapterStatus") != "supported" ||
            RequiredString(ziplang, "minimumVersion") != ZipLangVersion.Current)
            throw new InvalidDataException($"Doeakland {language} ZipLang adapter metadata is unsupported.");
        var documentation = RequiredString(entry, "documentation");
        var expectedDocumentation = $"https://github.com/idkshdcs/doeakland/blob/main/adapters/{language}/README.md";
        if (documentation != expectedDocumentation)
            throw new InvalidDataException($"Doeakland {language} documentation provenance is invalid.");

        var runtime = entry.GetProperty("runtime");
        if (runtime.GetProperty("automaticInstall").GetBoolean())
            throw new InvalidDataException("Doeakland adapters must not install runtimes automatically.");
        var args = runtime.GetProperty("arguments").EnumerateArray().Select(x => x.GetString() ?? "").ToArray();
        if (!args.SequenceEqual(expected.Item3, StringComparer.Ordinal))
            throw new InvalidDataException($"Doeakland {language} argument contract is invalid.");
        var sourceTransport = RequiredString(runtime, "sourceTransport");
        var expectedTransport = language is "python" or "nodejs" ? "argument" : "temporary-file";
        if (sourceTransport != expectedTransport)
            throw new InvalidDataException($"Doeakland {language} source transport contract is invalid.");

        var os = OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "linux";
        var executables = runtime.GetProperty("executables").GetProperty(os).EnumerateArray()
            .Select(x => x.GetString() ?? "").ToArray();
        var allowed = language switch
        {
            "python" => OperatingSystem.IsWindows() ? new[] { "python" } : new[] { "python3", "python" },
            "nodejs" => new[] { "node" },
            "java" => new[] { "java" },
            "go" => new[] { "go" },
            "c" => new[] { "gcc", "clang" },
            "cpp" => new[] { "g++", "clang++" },
            _ => Array.Empty<string>()
        };
        if (executables.Length == 0 || executables.Any(x => !allowed.Contains(x, StringComparer.Ordinal)))
            throw new InvalidDataException($"Doeakland {language} executable allowlist is invalid for {os}.");

        var execution = entry.GetProperty("execution");
        if (RequiredString(execution, "mode") != "local-child-process" ||
            execution.GetProperty("shell").GetBoolean() ||
            !execution.GetProperty("supportsCancellation").GetBoolean() ||
            !execution.GetProperty("inheritsUserPermissions").GetBoolean())
            throw new InvalidDataException($"Doeakland {language} execution policy is unsafe.");
        var captures = execution.GetProperty("captures").EnumerateArray().Select(x => x.GetString()).ToArray();
        if (!captures.Contains("stdout") || !captures.Contains("stderr"))
            throw new InvalidDataException($"Doeakland {language} must capture stdout and stderr.");
        var timeout = execution.GetProperty("timeoutSeconds").GetInt32();
        if (timeout is < 1 or > 30)
            throw new InvalidDataException($"Doeakland {language} timeout must be between 1 and 30 seconds.");
        var maxSourceBytes = execution.GetProperty("maxSourceBytes").GetInt32();
        var maxOutputBytes = execution.GetProperty("maxOutputBytesPerStream").GetInt32();
        if (maxSourceBytes != 65536 || maxOutputBytes != 1048576 ||
            RequiredString(execution, "outputEncoding") != "utf-8" ||
            RequiredString(execution, "workingDirectory") != "project")
            throw new InvalidDataException($"Doeakland {language} resource and encoding contract is unsupported.");

        return new Adapter(language, executables, timeout, maxSourceBytes, maxOutputBytes,
            sourceTransport, repository, branchUrl);
    }

    private static string RequiredString(JsonElement parent, string name)
    {
        var value = parent.GetProperty(name);
        if (value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
            throw new InvalidDataException($"Doeakland field '{name}' must be a non-empty string.");
        return value.GetString()!;
    }
}
