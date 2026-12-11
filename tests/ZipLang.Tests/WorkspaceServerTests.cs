using System.Text;
using Xunit;

public sealed class WorkspaceServerTests
{
    [Fact]
    public async Task BoundedBodyReaderAcceptsBodyAtLimit()
    {
        var expected = Encoding.UTF8.GetBytes("{\"path\":\"a.zl\"}");
        using var input = new MemoryStream(expected);

        var actual = await WorkspaceServer.ReadBoundedBodyAsync(input, expected.Length);

        Assert.Equal(expected, actual);
    }

    [Fact]
    public async Task BoundedBodyReaderHonorsReadDeadlineCancellation()
    {
        using var input = new MemoryStream(new byte[] { 1, 2, 3 });
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAsync<WorkspaceServer.RequestBodyTimeoutException>(
            () => WorkspaceServer.ReadBoundedBodyAsync(input, 128, cancellation.Token));
    }

    [Fact]
    public async Task BoundedBodyReaderRejectsOversizedStreamingBody()
    {
        // A stream without Content-Length models chunked/unknown-length input.
        using var input = new MemoryStream(new byte[1024]);

        var exception = await Assert.ThrowsAsync<WorkspaceServer.RequestBodyTooLargeException>(
            () => WorkspaceServer.ReadBoundedBodyAsync(input, 128));

        Assert.Contains("exceeds", exception.Message, StringComparison.OrdinalIgnoreCase);
    }
}
