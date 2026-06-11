namespace DynamicPdfForms.Core.Utilities;

public static class StreamExtensions
{
    public static byte[] ReadAllBytes(this Stream stream)
    {
        if (stream is MemoryStream ms) return ms.ToArray();
        using var memStream = new MemoryStream();
        stream.CopyTo(memStream);
        return memStream.ToArray();
    }

    public static async Task<byte[]> ReadAllBytesAsync(this Stream stream, CancellationToken ct = default)
    {
        if (stream is MemoryStream ms) return ms.ToArray();
        using var memStream = new MemoryStream();
        await stream.CopyToAsync(memStream, ct);
        return memStream.ToArray();
    }
}
