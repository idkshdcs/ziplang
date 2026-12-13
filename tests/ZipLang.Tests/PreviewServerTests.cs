using System.Text;
using Xunit;

public sealed class PreviewServerTests
{
    [Fact]
    public async Task ReadsRequestLineWithinLimit()
    {
        await using var stream = new MemoryStream(Encoding.ASCII.GetBytes("GET / HTTP/1.1\r\n"));
        var line = await PreviewServer.ReadBoundedLineAsync(stream, 64, CancellationToken.None);

        Assert.Equal("GET / HTTP/1.1", line);
    }

    [Fact]
    public async Task RejectsRequestLineExceedingLimit()
    {
        await using var stream = new MemoryStream(Encoding.ASCII.GetBytes("GET /" + new string('a', 128) + "\r\n"));

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            PreviewServer.ReadBoundedLineAsync(stream, 32, CancellationToken.None));
    }

    [Fact]
    public async Task AcceptsLineExactlyAtByteLimit()
    {
        await using var stream = new MemoryStream(Encoding.ASCII.GetBytes("12345678\r\n"));

        var line = await PreviewServer.ReadBoundedLineAsync(stream, 8, CancellationToken.None);

        Assert.Equal("12345678", line);
    }

    [Fact]
    public async Task RejectsCarriageReturnInsideLine()
    {
        await using var stream = new MemoryStream(Encoding.ASCII.GetBytes("abc\rXdef\n"));

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            PreviewServer.ReadBoundedLineAsync(stream, 32, CancellationToken.None));
    }

    [Fact]
    public async Task RejectsCarriageReturnAtEndOfStream()
    {
        await using var stream = new MemoryStream(Encoding.ASCII.GetBytes("abc\r"));

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            PreviewServer.ReadBoundedLineAsync(stream, 32, CancellationToken.None));
    }

    [Fact]
    public async Task RejectsBareLineFeed()
    {
        await using var stream = new MemoryStream(Encoding.ASCII.GetBytes("GET / HTTP/1.1\n"));

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            PreviewServer.ReadBoundedLineAsync(stream, 64, CancellationToken.None));
    }

    [Fact]
    public async Task RejectsUnterminatedPartialLineAtEndOfStream()
    {
        await using var stream = new MemoryStream(Encoding.ASCII.GetBytes("GET / HTTP/1.1"));

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            PreviewServer.ReadBoundedLineAsync(stream, 64, CancellationToken.None));
    }

    [Fact]
    public async Task HonorsCancellationWhileWaitingForLine()
    {
        await using var stream = new MemoryStream([]);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            PreviewServer.ReadBoundedLineAsync(stream, 32, cancellation.Token));
    }

    [Fact]
    public async Task ReturnsNullWhenPeerClosesBeforeSendingLine()
    {
        await using var stream = new MemoryStream([]);

        var line = await PreviewServer.ReadBoundedLineAsync(stream, 32, CancellationToken.None);

        Assert.Null(line);
    }

    [Fact]
    public void LimitsConcurrentPreviewClients()
    {
        var acquired = 0;
        try
        {
            while (PreviewServer.TryAcquireClientSlot())
                acquired++;

            Assert.Equal(PreviewServer.MaxConcurrentClients, acquired);
            Assert.False(PreviewServer.TryAcquireClientSlot());
            Assert.InRange(PreviewServer.MaxHeaderBytes, 1024, 64 * 1024);
            Assert.InRange(PreviewServer.MaxRequestLineBytes, 1024, 16 * 1024);
        }
        finally
        {
            for (var i = 0; i < acquired; i++)
                PreviewServer.ReleaseClientSlot();
        }
    }
}
