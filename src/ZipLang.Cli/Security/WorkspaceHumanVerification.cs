using System.Collections.Concurrent;
using System.Security.Cryptography;

public sealed record HumanVerificationChallenge(string Token, string Expression, string Letter, int RotatingNumber, DateTimeOffset ExpiresAtUtc);
public sealed record HumanVerificationResult(bool Verified, int AttemptsRemaining, string Message);

public sealed class WorkspaceHumanVerification
{
    private sealed record State(string Letter, int Result, DateTimeOffset ExpiresAtUtc, int Attempts);
    private readonly ConcurrentDictionary<string, State> _challenges = new(StringComparer.Ordinal);
    private readonly TimeProvider _timeProvider;
    private static readonly string[] SmallNumbers =
    [
        "không", "một", "hai", "ba", "bốn", "năm", "sáu", "bảy", "tám", "chín",
        "mười", "mười một", "mười hai", "mười ba", "mười bốn", "mười lăm",
        "mười sáu", "mười bảy", "mười tám"
    ];

    public WorkspaceHumanVerification(TimeProvider? timeProvider = null)
        => _timeProvider = timeProvider ?? TimeProvider.System;

    public HumanVerificationChallenge Create()
    {
        PruneExpired();
        var left = RandomNumberGenerator.GetInt32(1, 10);
        var right = RandomNumberGenerator.GetInt32(1, 10);
        var subtract = RandomNumberGenerator.GetInt32(0, 2) == 1;
        if (subtract && right > left) (left, right) = (right, left);
        var result = subtract ? left - right : left + right;
        var letter = ((char)('A' + RandomNumberGenerator.GetInt32(0, 26))).ToString();
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var expires = _timeProvider.GetUtcNow().AddMinutes(2);
        _challenges[token] = new State(letter, result, expires, 0);
        return new HumanVerificationChallenge(token, $"{left} {(subtract ? "-" : "+")} {right} = ?", letter, result, expires);
    }

    public HumanVerificationResult Verify(string? token, string? answer)
    {
        if (string.IsNullOrWhiteSpace(token) || !_challenges.TryGetValue(token, out var state))
            return new(false, 0, "Challenge không hợp lệ hoặc đã được sử dụng.");
        if (_timeProvider.GetUtcNow() >= state.ExpiresAtUtc)
        {
            _challenges.TryRemove(token, out _);
            return new(false, 0, "Challenge đã hết hạn. Hãy tạo câu hỏi mới.");
        }

        var expected = $"{state.Letter} {SpellNumber(state.Result)}";
        if (Normalize(answer) == Normalize(expected))
        {
            _challenges.TryRemove(token, out _);
            return new(true, 0, "Xác minh thành công.");
        }

        var remaining = 2 - state.Attempts;
        if (remaining <= 0)
        {
            _challenges.TryRemove(token, out _);
            return new(false, 0, "Đã vượt quá số lần thử. Hãy tạo câu hỏi mới.");
        }
        _challenges[token] = state with { Attempts = state.Attempts + 1 };
        return new(false, remaining, "Sai đáp án. Hãy thử lại.");
    }

    public static string SpellNumber(int value)
        => value is >= 0 and < 19 ? SmallNumbers[value] : throw new ArgumentOutOfRangeException(nameof(value));

    private void PruneExpired()
    {
        var now = _timeProvider.GetUtcNow();
        foreach (var item in _challenges)
            if (item.Value.ExpiresAtUtc <= now) _challenges.TryRemove(item.Key, out _);
        if (_challenges.Count > 4096)
            foreach (var item in _challenges.Take(_challenges.Count - 4096))
                _challenges.TryRemove(item.Key, out _);
    }

    private static string Normalize(string? value)
        => string.Join(' ', (value ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
}
