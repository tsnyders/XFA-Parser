namespace DynamicPdfForms.Pdf;

public sealed class XfaPacket
{
    public string Name { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public byte[] RawBytes { get; set; } = Array.Empty<byte>();
    public bool WasCompressed { get; set; }
}
