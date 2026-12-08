using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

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
        var environment = new Dictionary<string, string>
        {
            ["GIT_CONFIG_COUNT"] = "1",
            ["GIT_CONFIG_KEY_0"] = "http.extraheader",
            ["GIT_CONFIG_VALUE_0"] = "AUTHORIZATION: basic " + auth
        };
        await ProcessWithEnvironmentAsync("git", environment, "push");
    }
    static Task ProcessAsync(string exe, params string[] args)
        => ProcessWithEnvironmentAsync(exe, null, args);

    static async Task ProcessWithEnvironmentAsync(string exe, IDictionary<string, string>? environment, params string[] args)
    {
        var p = new Process { StartInfo = new ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false } };
        if (environment is not null)
            foreach (var item in environment) p.StartInfo.Environment[item.Key] = item.Value;
        foreach (var a in args) p.StartInfo.ArgumentList.Add(a);
        p.Start(); var stdout = p.StandardOutput.ReadToEndAsync(); var stderr = p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync(); var o = await stdout; var e = await stderr;
        if (!string.IsNullOrWhiteSpace(o)) Console.Write(o);
        if (p.ExitCode != 0) throw new Exception(string.IsNullOrWhiteSpace(e) ? $"{exe} exited with {p.ExitCode}" : e.Trim());
    }
}

