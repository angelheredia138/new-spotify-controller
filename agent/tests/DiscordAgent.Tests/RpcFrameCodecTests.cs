using DiscordAgent.Rpc;

namespace DiscordAgent.Tests;

/// <summary>
/// The codec must be indifferent to how the pipe slices its bytes: a read can return part
/// of a frame or several frames at once.
/// </summary>
public class RpcFrameCodecTests
{
    [Fact]
    public async Task RoundTripsAFrame()
    {
        var frame = new RpcFrame(RpcOpcode.Frame, """{"cmd":"DISPATCH","evt":"READY","data":{"v":1}}""");
        using var stream = new MemoryStream(RpcFrameCodec.Encode(frame));

        var read = await RpcFrameCodec.ReadAsync(stream, CancellationToken.None);

        Assert.Equal(frame, read);
    }

    [Fact]
    public async Task RoundTripsMultiByteUtf8()
    {
        // The header carries the byte length, not the character count.
        var frame = new RpcFrame(RpcOpcode.Frame, """{"title":"grömpüs 🎧"}""");
        using var stream = new MemoryStream(RpcFrameCodec.Encode(frame));

        Assert.Equal(frame, await RpcFrameCodec.ReadAsync(stream, CancellationToken.None));
    }

    [Fact]
    public async Task ReassemblesAFrameSplitAcrossManyReads()
    {
        var frame = new RpcFrame(RpcOpcode.Frame, """{"cmd":"GET_VOICE_SETTINGS","nonce":"1"}""");
        using var stream = new TrickleStream(RpcFrameCodec.Encode(frame), chunkSize: 1);

        Assert.Equal(frame, await RpcFrameCodec.ReadAsync(stream, CancellationToken.None));
    }

    [Fact]
    public async Task SeparatesFramesCoalescedIntoOneRead()
    {
        var first = new RpcFrame(RpcOpcode.Ping, """{"n":1}""");
        var second = new RpcFrame(RpcOpcode.Frame, """{"n":2}""");
        var bytes = RpcFrameCodec.Encode(first).Concat(RpcFrameCodec.Encode(second)).ToArray();
        using var stream = new MemoryStream(bytes);

        Assert.Equal(first, await RpcFrameCodec.ReadAsync(stream, CancellationToken.None));
        Assert.Equal(second, await RpcFrameCodec.ReadAsync(stream, CancellationToken.None));
        Assert.Null(await RpcFrameCodec.ReadAsync(stream, CancellationToken.None));
    }

    [Fact]
    public async Task ReturnsNullOnCleanEndOfStream()
    {
        using var stream = new MemoryStream();

        Assert.Null(await RpcFrameCodec.ReadAsync(stream, CancellationToken.None));
    }

    [Fact]
    public async Task ThrowsOnATruncatedFrame()
    {
        var bytes = RpcFrameCodec.Encode(new RpcFrame(RpcOpcode.Frame, """{"cut":"short"}"""));
        using var stream = new MemoryStream(bytes[..^3]);

        await Assert.ThrowsAsync<EndOfStreamException>(() => RpcFrameCodec.ReadAsync(stream, CancellationToken.None));
    }

    [Fact]
    public async Task ThrowsOnATruncatedHeader()
    {
        using var stream = new MemoryStream(new byte[] { 1, 0, 0 });

        await Assert.ThrowsAsync<EndOfStreamException>(() => RpcFrameCodec.ReadAsync(stream, CancellationToken.None));
    }

    [Fact]
    public async Task RejectsAnImpossibleLength()
    {
        var header = new byte[8];
        BitConverter.GetBytes(1).CopyTo(header, 0);
        BitConverter.GetBytes(int.MaxValue).CopyTo(header, 4);
        using var stream = new MemoryStream(header);

        await Assert.ThrowsAsync<InvalidDataException>(() => RpcFrameCodec.ReadAsync(stream, CancellationToken.None));
    }

    /// <summary>
    /// A stream that returns at most <c>chunkSize</c> bytes per read, like a busy pipe.
    /// </summary>
    private sealed class TrickleStream : MemoryStream
    {
        private readonly int ChunkSize;

        public TrickleStream(byte[] buffer, int chunkSize)
            : base(buffer)
        {
            ChunkSize = chunkSize;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            return base.ReadAsync(buffer[..Math.Min(ChunkSize, buffer.Length)], cancellationToken);
        }
    }
}
