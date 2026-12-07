using System.Text.Json;
using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

var builder = WebApplication.CreateBuilder(args);
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    var forwardLimitText = Environment.GetEnvironmentVariable("ZIPLANG_FORWARD_LIMIT");
    options.ForwardLimit = int.TryParse(forwardLimitText, out var forwardLimit) ? Math.Clamp(forwardLimit, 1, 5) : 1;
    var trustedProxies = Environment.GetEnvironmentVariable("ZIPLANG_TRUSTED_PROXY");
    if (!string.IsNullOrWhiteSpace(trustedProxies))
    {
        foreach (var value in trustedProxies.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (IPAddress.TryParse(value, out var proxyIp)) options.KnownProxies.Add(proxyIp);
    }
});
var app = builder.Build();
app.UseForwardedHeaders();
var gate = new SemaphoreSlim(1, 1);
var storePath = Environment.GetEnvironmentVariable("ZIPLANG_LIMIT_STORE") ?? Path.Combine(AppContext.BaseDirectory, "zip-limit-store.json");
const int MaxExports = 10;
var window = TimeSpan.FromHours(1);

app.MapGet("/health", () => Results.Ok(new { service = "ZipLang Limit Server", status = "ok", maxExports = MaxExports, windowHours = 1 }));
app.MapPost("/api/zip/consume", ConsumeAsync);

async Task<IResult> ConsumeAsync(HttpContext context)
{
    var remoteIp = context.Connection.RemoteIpAddress;
    var ip = remoteIp is null ? null : (remoteIp.IsIPv4MappedToIPv6 ? remoteIp.MapToIPv4().ToString() : remoteIp.ToString());
    if (string.IsNullOrWhiteSpace(ip)) return Results.BadRequest(new { error = "Cannot determine client IP." });
    await gate.WaitAsync();
    try
    {
        Dictionary<string, List<DateTimeOffset>> state;
        if (File.Exists(storePath))
        {
            await using var read = File.OpenRead(storePath);
            state = await JsonSerializer.DeserializeAsync<Dictionary<string, List<DateTimeOffset>>>(read) ?? new();
        }
        else state = new();
        var now = DateTimeOffset.UtcNow;
        if (!state.TryGetValue(ip, out var events)) state[ip] = events = new();
        events.RemoveAll(t => now - t >= window);
        if (events.Count >= MaxExports)
        {
            var retry = window - (now - events.Min());
            return Results.Json(new { allowed = false, limit = MaxExports, remaining = 0, retryAfterSeconds = Math.Max(1, (int)retry.TotalSeconds) }, statusCode: 429);
        }
        events.Add(now);
        var storeDirectory = Path.GetDirectoryName(storePath);
        if (!string.IsNullOrWhiteSpace(storeDirectory)) Directory.CreateDirectory(storeDirectory);
        await using (var write = File.Create(storePath)) await JsonSerializer.SerializeAsync(write, state, new JsonSerializerOptions { WriteIndented = true });
        return Results.Ok(new { allowed = true, limit = MaxExports, remaining = MaxExports - events.Count, resetAt = events.Min().Add(window) });
    }
    finally { gate.Release(); }
}

app.Run();
