using System.Buffers.Binary;

namespace PcControl.Core;

public static class NativeMessageFraming
{
    public const int MaximumBytes = 65536;
    public static async Task<byte[]?> ReadAsync(Stream input, CancellationToken token)
    {
        var header = new byte[4];
        var first = await input.ReadAsync(header.AsMemory(0, 1), token);
        if (first == 0) return null;
        await input.ReadExactlyAsync(header.AsMemory(1), token);
        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length is <= 0 or > MaximumBytes) throw new IOException("Invalid native message length.");
        var bytes = new byte[length];
        await input.ReadExactlyAsync(bytes, token);
        return bytes;
    }

    public static async Task WriteAsync(Stream output, byte[] bytes, CancellationToken token)
    {
        if (bytes.Length is <= 0 or > MaximumBytes) throw new IOException("Invalid native message length.");
        var header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, bytes.Length);
        await output.WriteAsync(header, token);
        await output.WriteAsync(bytes, token);
        await output.FlushAsync(token);
    }
}
