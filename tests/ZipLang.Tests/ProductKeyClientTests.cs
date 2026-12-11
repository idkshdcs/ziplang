using System.Net;
using System.Net.Http.Headers;
using Xunit;

public sealed class ProductKeyClientTests
{
    [Fact]
    public void RateLimitResponseExplainsRetryAfterWithoutCallingKeyInvalid()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(45));

        var message = ProductKeyClient.DescribeIssuerFailure(response, "verifying the ZipLang key");

        Assert.Contains("rate limit", message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("45 seconds", message);
        Assert.Contains("does not mean the key is invalid or revoked", message);
    }

    [Fact]
    public void RateLimitResponseUsesSafeDefaultWhenRetryAfterIsMissing()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);

        var message = ProductKeyClient.DescribeIssuerFailure(response, "verifying the ZipLang key");

        Assert.Contains("60 seconds", message);
    }

    [Fact]
    public void ServiceUnavailableExplainsFailClosedIssuerState()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);

        var message = ProductKeyClient.DescribeIssuerFailure(response, "verifying the Doeakland key");

        Assert.Contains("HTTP 503", message);
        Assert.Contains("fails closed", message);
        Assert.Contains("rate-limit configuration", message);
    }

    [Fact]
    public void OtherIssuerErrorsRetainTheirHttpStatus()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.Forbidden);

        var message = ProductKeyClient.DescribeIssuerFailure(response, "verifying the ZipLang key");

        Assert.Contains("HTTP 403", message);
    }
}
