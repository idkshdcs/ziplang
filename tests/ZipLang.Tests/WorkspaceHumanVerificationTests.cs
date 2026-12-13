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
        Assert.InRange(challenge.RotatingNumber, 0, 18);

        var answer = $"{challenge.Letter} {WorkspaceHumanVerification.SpellNumber(challenge.RotatingNumber)}";
        var result = service.Verify(challenge.Token, answer);

        Assert.True(result.Verified);
        Assert.True(service.IsSessionValid(result.SessionToken));
        Assert.False(service.Verify(challenge.Token, answer).Verified);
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
