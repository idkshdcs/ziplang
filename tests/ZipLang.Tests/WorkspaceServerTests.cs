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
    [Fact]
    public async Task BoundedBodyReaderStopsAStalledStreamAtDeadline()
    {
        using var input = new StalledReadStream();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAsync<WorkspaceServer.RequestBodyTimeoutException>(
            () => WorkspaceServer.ReadBoundedBodyAsync(input, 128, cancellation.Token));
    }

    private sealed class StalledReadStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }
    }

}
