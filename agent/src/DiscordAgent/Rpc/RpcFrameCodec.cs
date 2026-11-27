using System.Buffers.Binary;
using System.Text;

namespace DiscordAgent.Rpc;

/// <summary>
/// The opcodes of Discord's IPC framing.
/// </summary>
public enum RpcOpcode
{
    /// <summary>The first frame on a connection, carrying the client ID.</summary>
    Handshake = 0,

    /// <summary>An ordinary command, response or event.</summary>
    Frame = 1,

    /// <summary>The connection is being closed; the body carries a code and message.</summary>
    Close = 2,

    /// <summary>A keep-alive that must be answered with <see cref="Pong"/>.</summary>
    Ping = 3,

    /// <summary>The answer to a <see cref="Ping"/>, echoing its payload.</summary>
    Pong = 4
}

/// <summary>
/// One frame on the Discord IPC pipe.
/// </summary>
/// <param name="Opcode">The frame's opcode.</param>
/// <param name="Json">The frame's UTF-8 JSON body.</param>
public readonly record struct RpcFrame(RpcOpcode Opcode, string Json);

/// <summary>
/// Encodes and decodes Discord IPC frames: a 4-byte little-endian opcode, a 4-byte
/// little-endian body length, then the UTF-8 JSON body.
/// <para>
/// Reads always consume exactly one frame. A pipe read may return part of a frame or
/// several frames at once; reading exact lengths makes both cases indistinguishable from
/// a perfectly aligned read.
/// </para>
/// </summary>
public static class RpcFrameCodec
{
    /// <summary>
    /// Length of the opcode + length header in bytes.
    /// </summary>
    public const int HeaderLength = 8;

    /// <summary>
    /// The largest body accepted. Real frames are a few KB; anything this large means the
    /// stream is out of sync, and allocating for it would be the worse failure.
    /// </summary>
    public const int MaxBodyLength = 16 * 1024 * 1024;

    /// <summary>
    /// Encodes a frame into a single buffer, so it can be written in one call and never
    /// interleaved with another writer's frame.
    /// </summary>
    /// <param name="frame">The frame to encode.</param>
    /// <returns>The encoded bytes.</returns>
    public static byte[] Encode(RpcFrame frame)
    {
        var bodyLength = Encoding.UTF8.GetByteCount(frame.Json);
        var buffer = new byte[HeaderLength + bodyLength];
        BinaryPrimitives.WriteInt32LittleEndian(buffer, (int)frame.Opcode);
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(4), bodyLength);
        Encoding.UTF8.GetBytes(frame.Json, buffer.AsSpan(HeaderLength));
        return buffer;
    }

    /// <summary>
    /// Reads exactly one frame.
    /// </summary>
    /// <param name="stream">The pipe stream.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The frame, or null if the stream ended cleanly on a frame boundary.</returns>
    /// <exception cref="EndOfStreamException">The stream ended part-way through a frame.</exception>
    /// <exception cref="InvalidDataException">The header declared an impossible length.</exception>
    public static async Task<RpcFrame?> ReadAsync(Stream stream, CancellationToken cancellationToken)
    {
        var header = new byte[HeaderLength];
        if (!await ReadExactlyOrEndAsync(stream, header, cancellationToken))
        {
            return null;
        }

        var opcode = (RpcOpcode)BinaryPrimitives.ReadInt32LittleEndian(header);
        var length = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4));

        if (length < 0 || length > MaxBodyLength)
        {
            throw new InvalidDataException($"Discord IPC frame declared an invalid length of {length} bytes.");
        }

        var body = new byte[length];
        if (length > 0 && !await ReadExactlyOrEndAsync(stream, body, cancellationToken))
        {
            throw new EndOfStreamException("Discord IPC stream ended part-way through a frame.");
        }

        return new RpcFrame(opcode, Encoding.UTF8.GetString(body));
    }

    /// <summary>
    /// Fills the buffer completely. Returns false only if the stream ended before the
    /// first byte; ending after that is a truncated frame and throws.
    /// </summary>
    private static async Task<bool> ReadExactlyOrEndAsync(Stream stream, byte[] buffer, CancellationToken cancellationToken)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(offset), cancellationToken);
            if (read == 0)
            {
                if (offset == 0)
                {
                    return false;
                }

                throw new EndOfStreamException("Discord IPC stream ended part-way through a frame.");
            }

            offset += read;
        }

        return true;
    }
}
