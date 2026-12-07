using System.Text;
using PcControl.Core;

namespace PcControl.Tests;

public class NativeMessageFramingTests
{
    [Fact]
    public async Task RoundTripAndCleanEndOfStream()
    {
        using var stream = new MemoryStream();
        var payload = Encoding.UTF8.GetBytes("{\"message\":\"Следующая серия\"}");
        await NativeMessageFraming.WriteAsync(stream, payload, default);
        stream.Position = 0;
        Assert.Equal(payload, await NativeMessageFraming.ReadAsync(stream, default));
        Assert.Null(await NativeMessageFraming.ReadAsync(stream, default));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(65537)]
    public async Task RejectsInvalidLength(int length)
    {
        using var stream = new MemoryStream(BitConverter.GetBytes(length));
        await Assert.ThrowsAsync<IOException>(() => NativeMessageFraming.ReadAsync(stream, default));
    }

    [Fact]
    public async Task RejectsTruncatedMessage()
    {
        using var stream = new MemoryStream(new byte[] { 4, 0, 0, 0, 123 });
        await Assert.ThrowsAsync<EndOfStreamException>(() => NativeMessageFraming.ReadAsync(stream, default));
    }
}
