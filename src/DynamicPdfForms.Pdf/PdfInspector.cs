using DynamicPdfForms.Core.Errors;
using DynamicPdfForms.Core.Limits;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DynamicPdfForms.Pdf;

public sealed class PdfInspector
{
    private readonly ILogger<PdfInspector> _logger;
    private readonly PdfObjectExtractor _extractor;

    public PdfInspector(ILogger<PdfInspector>? logger = null)
    {
        _logger = logger ?? NullLogger<PdfInspector>.Instance;
        _extractor = new PdfObjectExtractor(NullLogger<PdfObjectExtractor>.Instance);
    }

    public Result<PdfInspectionResult> InspectFile(string filePath)
    {
        if (!File.Exists(filePath))
            return Result<PdfInspectionResult>.Fail(new DynPdfError(ErrorCode.FileNotFound, $"File not found: {filePath}"));

        var fileInfo = new FileInfo(filePath);
        if (fileInfo.Length > ResourceLimits.MaxPdfSizeBytes)
            return Result<PdfInspectionResult>.Fail(new DynPdfError(ErrorCode.InvalidPdf, $"File too large: {fileInfo.Length} bytes (limit: {ResourceLimits.MaxPdfSizeBytes})"));

        try
        {
            var bytes = File.ReadAllBytes(filePath);
            var result = _extractor.Inspect(bytes);
            if (!result.IsValidPdf)
            {
                return Result<PdfInspectionResult>.Fail(new DynPdfError(ErrorCode.InvalidPdf, "File does not appear to be a valid PDF"));
            }
            return Result<PdfInspectionResult>.Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to inspect PDF: {Path}", filePath);
            return Result<PdfInspectionResult>.Fail(new DynPdfError(ErrorCode.InvalidPdf, $"Error reading PDF: {ex.Message}", Exception: ex));
        }
    }

    public Result<List<XfaPacket>> ExtractXfaPackets(string filePath)
    {
        if (!File.Exists(filePath))
            return Result<List<XfaPacket>>.Fail(new DynPdfError(ErrorCode.FileNotFound, $"File not found: {filePath}"));

        try
        {
            var bytes = File.ReadAllBytes(filePath);
            var packets = _extractor.ExtractXfaPackets(bytes);
            return Result<List<XfaPacket>>.Ok(packets);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to extract XFA packets: {Path}", filePath);
            return Result<List<XfaPacket>>.Fail(new DynPdfError(ErrorCode.XfaNotFound, $"Error extracting XFA: {ex.Message}", Exception: ex));
        }
    }

    public string ReconstructXdpXml(List<XfaPacket> packets) =>
        _extractor.ReconstructXdpXml(packets);

    public byte[] ReadPdfBytes(string filePath) => File.ReadAllBytes(filePath);
}
