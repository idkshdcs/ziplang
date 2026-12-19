using System.Net;
using Xunit;

public sealed class WorkspaceHumanVerificationTests
{
    [Fact]
    public void ChallengeRequiresLetterAndVietnameseNumberWord_AndIsSingleUse()
    {
        var service = new WorkspaceHumanVerification();
        var challenge = service.Create();

        Assert.Matches("^[A-Z]$", challenge.Letter);
        Assert.Matches(@"^\d+ [+-] \d+ = \?$", challenge.Expression);
        Assert.InRange(GetResult(challenge), 0, 18);

        var answer = $"{challenge.Letter} {WorkspaceHumanVerification.SpellNumber(GetResult(challenge))}";
        var result = service.Verify(challenge.Token, answer);

        Assert.True(result.Verified);
        Assert.True(service.IsSessionValid(result.SessionToken));
        Assert.False(service.Verify(challenge.Token, answer).Verified);
    }

    [Fact]
    public void AcceptsVietnameseNumberWordsWithoutToneMarks()
    {
        var service = new WorkspaceHumanVerification();
        var challenge = service.Create();
        var numberWord = RemoveDiacritics(WorkspaceHumanVerification.SpellNumber(GetResult(challenge)));
        var result = service.Verify(challenge.Token, $"{challenge.Letter.ToLowerInvariant()} {numberWord}");

        Assert.True(result.Verified);
    }

    [Fact]
    public void ChallengePayloadDoesNotExposeTheExpectedResult()
    {
        var challenge = new WorkspaceHumanVerification().Create();
        var json = System.Text.Json.JsonSerializer.Serialize(challenge);

        Assert.DoesNotContain("rotatingNumber", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("result", json, StringComparison.OrdinalIgnoreCase);
    }

    private static int GetResult(HumanVerificationChallenge challenge)
    {
        var parts = challenge.Expression.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var left = int.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture);
        var right = int.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture);
        return parts[1] == "+" ? left + right : left - right;
    }

    private static string RemoveDiacritics(string value)
    {
        var normalized = value.Normalize(System.Text.NormalizationForm.FormD);
        var chars = normalized.Where(character =>
            System.Globalization.CharUnicodeInfo.GetUnicodeCategory(character)
            != System.Globalization.UnicodeCategory.NonSpacingMark);
        return new string(chars.ToArray()).Normalize(System.Text.NormalizationForm.FormC).Replace('đ', 'd');
    }

    [Fact]
    public void ChallengeCanOnlyBeConsumedOnceUnderConcurrentVerification()
    {
        var service = new WorkspaceHumanVerification();
        var challenge = service.Create();
        var answer = $"{challenge.Letter} {WorkspaceHumanVerification.SpellNumber(GetResult(challenge))}";
        var results = new System.Collections.Concurrent.ConcurrentBag<HumanVerificationResult>();

        Parallel.For(0, 16, _ => results.Add(service.Verify(challenge.Token, answer)));

        Assert.Single(results.Where(result => result.Verified));
        Assert.Equal(15, results.Count(result => !result.Verified));
    }

    [Fact]
    public void WrongAnswersAreBoundedToThreeAttempts()
    {
        var service = new WorkspaceHumanVerification();
        var challenge = service.Create();

        Assert.Equal(2, service.Verify(challenge.Token, "wrong").AttemptsRemaining);
        Assert.Equal(1, service.Verify(challenge.Token, "wrong").AttemptsRemaining);
        var locked = service.Verify(challenge.Token, "wrong");
        Assert.False(locked.Verified);
        Assert.Equal(0, locked.AttemptsRemaining);
        Assert.False(service.Verify(challenge.Token, "wrong").Verified);
    }

    [Fact]
    public void ClientIpFingerprintUsesBase64ThenSha256WithoutExposingAddress()
    {
        var address = IPAddress.Parse("203.0.113.42");
        var fingerprint = WorkspaceHumanVerification.CreateClientFingerprint(address);

        Assert.Matches("^[A-F0-9]{64}$", fingerprint);
        Assert.Equal(fingerprint, WorkspaceHumanVerification.CreateClientFingerprint(address));
        Assert.NotEqual(fingerprint, WorkspaceHumanVerification.CreateClientFingerprint(IPAddress.Parse("203.0.113.43")));
        Assert.DoesNotContain("203.0.113.42", fingerprint, StringComparison.Ordinal);
    }

    [Fact]
    public void ClientIpFingerprintNormalizesIpv4MappedIpv6()
    {
        var ipv4 = IPAddress.Parse("192.0.2.10");
        var mapped = IPAddress.Parse("::ffff:192.0.2.10");

        Assert.Equal(
            WorkspaceHumanVerification.CreateClientFingerprint(ipv4),
            WorkspaceHumanVerification.CreateClientFingerprint(mapped));
    }

    [Fact]
    public void ChallengeIssuanceIsRateLimitedPerClient()
    {
        var service = new WorkspaceHumanVerification();
        for (var i = 0; i < 10; i++) service.Create("127.0.0.1");
        Assert.Throws<InvalidOperationException>(() => service.Create("127.0.0.1"));
        Assert.NotNull(service.Create("127.0.0.2"));
    }

    [Fact]
    public void ChallengeExpiresAfterTwoMinutes()
    {
        var clock = new MutableTimeProvider(DateTimeOffset.Parse("2026-12-13T00:00:00Z"));
        var service = new WorkspaceHumanVerification(clock);
        var challenge = service.Create();
        var answer = $"{challenge.Letter} {WorkspaceHumanVerification.SpellNumber(GetResult(challenge))}";

        clock.Advance(TimeSpan.FromMinutes(2));

        Assert.False(service.Verify(challenge.Token, answer).Verified);
    }

    [Fact]
    public void VerificationSessionExpiresAfterTenMinutes()
    {
        var clock = new MutableTimeProvider(DateTimeOffset.Parse("2026-12-13T00:00:00Z"));
        var service = new WorkspaceHumanVerification(clock);
        var challenge = service.Create();
        var answer = $"{challenge.Letter} {WorkspaceHumanVerification.SpellNumber(GetResult(challenge))}";
        var result = service.Verify(challenge.Token, answer);

        Assert.True(service.IsSessionValid(result.SessionToken));
        clock.Advance(TimeSpan.FromMinutes(10));
        Assert.False(service.IsSessionValid(result.SessionToken));
    }

    private sealed class MutableTimeProvider : TimeProvider
    {
        private DateTimeOffset _now;
        public MutableTimeProvider(DateTimeOffset now) => _now = now;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan amount) => _now += amount;
    }

    [Theory]
    [InlineData(0, "không")]
    [InlineData(6, "sáu")]
    [InlineData(10, "mười")]
    [InlineData(14, "mười bốn")]
    [InlineData(15, "mười lăm")]
    [InlineData(18, "mười tám")]
    public void SpellsVietnameseNumbers(int number, string expected)
        => Assert.Equal(expected, WorkspaceHumanVerification.SpellNumber(number));
}
