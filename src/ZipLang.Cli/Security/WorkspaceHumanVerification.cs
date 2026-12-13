using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Globalization;
using System.Net;
using System.Text;

public sealed record HumanVerificationChallenge(string Token, string Expression, string Letter, int RotatingNumber, DateTimeOffset ExpiresAtUtc);
public sealed record HumanVerificationResult(bool Verified, int AttemptsRemaining, string Message, string? SessionToken = null);

public sealed class WorkspaceHumanVerification
{
    private sealed record State(string Letter, int Result, DateTimeOffset ExpiresAtUtc, int Attempts);
    private readonly ConcurrentDictionary<string, State> _challenges = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, object> _challengeGates = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _sessions = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, (DateTimeOffset StartedUtc, int Count)> _issueRates = new(StringComparer.Ordinal);
    private readonly TimeProvider _timeProvider;
    // Per-process pepper prevents practical precomputation of hashes for common client IPs.
    // Fingerprints are intentionally ephemeral: rate-limit state is in-memory and resets on restart.
    private static readonly byte[] ClientFingerprintPepper = RandomNumberGenerator.GetBytes(32);
    private static readonly string[] SmallNumbers =
    [
        "không", "một", "hai", "ba", "bốn", "năm", "sáu", "bảy", "tám", "chín",
        "mười", "mười một", "mười hai", "mười ba", "mười bốn", "mười lăm",
        "mười sáu", "mười bảy", "mười tám"
    ];

    public WorkspaceHumanVerification(TimeProvider? timeProvider = null)
        => _timeProvider = timeProvider ?? TimeProvider.System;

    /// <summary>
    /// Creates an opaque, process-local client fingerprint using Base64 followed by SHA-256.
    /// The random process pepper makes the digest harder to enumerate from the small IP address space.
    /// This is pseudonymization for rate-limit keys, not encryption or a durable client identity.
    /// </summary>
    public static string CreateClientFingerprint(IPAddress? clientAddress)
    {
        if (clientAddress is null) return "local";

        var normalizedAddress = clientAddress.IsIPv4MappedToIPv6
            ? clientAddress.MapToIPv4()
            : clientAddress;
        var input = Encoding.UTF8.GetBytes(
            Convert.ToHexString(ClientFingerprintPepper) + ":" + normalizedAddress);
        var base64Layer = Convert.ToBase64String(input);
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(base64Layer));
        return Convert.ToHexString(digest);
    }

    public HumanVerificationChallenge Create(string? clientKey = null)
    {
        PruneExpired();
        var rateKey = string.IsNullOrWhiteSpace(clientKey) ? "local" : clientKey;
        var now = _timeProvider.GetUtcNow();
        var rate = _issueRates.AddOrUpdate(rateKey, _ => (now, 1), (_, current) =>
            now - current.StartedUtc >= TimeSpan.FromMinutes(1) ? (now, 1) : (current.StartedUtc, current.Count + 1));
        if (rate.Count > 10) throw new InvalidOperationException("Đã tạo quá nhiều challenge. Hãy đợi một phút rồi thử lại.");
        var left = RandomNumberGenerator.GetInt32(1, 10);
        var right = RandomNumberGenerator.GetInt32(1, 10);
        var subtract = RandomNumberGenerator.GetInt32(0, 2) == 1;
        if (subtract && right > left) (left, right) = (right, left);
        var result = subtract ? left - right : left + right;
        var letter = ((char)('A' + RandomNumberGenerator.GetInt32(0, 26))).ToString();
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var expires = now.AddMinutes(2);
        _challenges[token] = new State(letter, result, expires, 0);
        return new HumanVerificationChallenge(token, $"{left} {(subtract ? "-" : "+")} {right} = ?", letter, result, expires);
    }

    public HumanVerificationResult Verify(string? token, string? answer)
    {
        if (string.IsNullOrWhiteSpace(token))
            return new(false, 0, "Challenge không hợp lệ hoặc đã được sử dụng.");

        var gate = _challengeGates.GetOrAdd(token, _ => new object());
        lock (gate)
        {
            if (!_challenges.TryGetValue(token, out var state))
            {
                _challengeGates.TryRemove(token, out _);
                return new(false, 0, "Challenge không hợp lệ hoặc đã được sử dụng.");
            }
            if (_timeProvider.GetUtcNow() >= state.ExpiresAtUtc)
            {
                _challenges.TryRemove(token, out _);
                _challengeGates.TryRemove(token, out _);
                return new(false, 0, "Challenge đã hết hạn. Hãy tạo câu hỏi mới.");
            }

            var expected = $"{state.Letter} {SpellNumber(state.Result)}";
            if (Normalize(answer) == Normalize(expected))
            {
                _challenges.TryRemove(token, out _);
                _challengeGates.TryRemove(token, out _);
                var sessionToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
                _sessions[sessionToken] = _timeProvider.GetUtcNow().AddMinutes(10);
                return new(true, 0, "Xác minh thành công.", sessionToken);
            }

            var remaining = 2 - state.Attempts;
            if (remaining <= 0)
            {
                _challenges.TryRemove(token, out _);
                _challengeGates.TryRemove(token, out _);
                return new(false, 0, "Đã vượt quá số lần thử. Hãy tạo câu hỏi mới.");
            }
            _challenges[token] = state with { Attempts = state.Attempts + 1 };
            return new(false, remaining, "Sai đáp án. Hãy thử lại.");
        }
    }

    public bool IsSessionValid(string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || !_sessions.TryGetValue(token, out var expires))
            return false;
        if (_timeProvider.GetUtcNow() < expires) return true;
        _sessions.TryRemove(token, out _);
        return false;
    }

    public static string SpellNumber(int value)
        => value is >= 0 and < 19 ? SmallNumbers[value] : throw new ArgumentOutOfRangeException(nameof(value));

    private void PruneExpired()
    {
        var now = _timeProvider.GetUtcNow();
        foreach (var item in _challenges)
            if (item.Value.ExpiresAtUtc <= now)
            {
                _challenges.TryRemove(item.Key, out _);
                _challengeGates.TryRemove(item.Key, out _);
            }
        foreach (var item in _sessions)
            if (item.Value <= now) _sessions.TryRemove(item.Key, out _);
        if (_challenges.Count > 4096)
            foreach (var item in _challenges.Take(_challenges.Count - 4096))
                _challenges.TryRemove(item.Key, out _);
    }

    private static string Normalize(string? value)
    {
        var compact = string.Join(' ', (value ?? string.Empty)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .ToLowerInvariant()
            .Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(compact.Length);
        foreach (var character in compact)
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
                builder.Append(character);
        return builder.ToString().Normalize(NormalizationForm.FormC).Replace('đ', 'd');
    }
}
