namespace DynamicPdfForms.Pdf;

public sealed class PdfInspectionResult
{
    public bool IsValidPdf { get; set; }
    public int PageCount { get; set; }
    public bool HasAcroForm { get; set; }
    public bool HasXfa { get; set; }
    public bool XfaIsArray { get; set; }
    public List<string> XfaPacketNames { get; set; } = new();
    public long FileSizeBytes { get; set; }
    public string PdfVersion { get; set; } = string.Empty;
    public string Fingerprint { get; set; } = string.Empty;
    public List<string> Warnings { get; set; } = new();
}
