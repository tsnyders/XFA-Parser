using System.Text;
using System.Text.Json;
using DynamicPdfForms.Core;
using DynamicPdfForms.Core.Errors;
using DynamicPdfForms.Core.Reports;
using DynamicPdfForms.Model;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DynamicPdfForms.Export;

/// <summary>
/// Exports a filled PDF by:
/// 1. Preserving the original PDF bytes as the visual base.
/// 2. Embedding filled values via AcroForm field updates (low-level PDF manipulation).
/// 3. Embedding our dynamic package as a file attachment.
/// </summary>
public sealed class PdfExporter
{
    private readonly ILogger<PdfExporter> _logger;
    private readonly DynamicPackageBuilder _packageBuilder;

    public PdfExporter(ILogger<PdfExporter>? logger = null)
    {
        _logger = logger ?? NullLogger<PdfExporter>.Instance;
        _packageBuilder = new DynamicPackageBuilder();
    }

    public Result<ExportReport> Export(
        string inputPdfPath,
        string outputPdfPath,
        DynamicFormModel model,
        Dictionary<string, string> fillData,
        List<XfaPacketInfo> xfaPackets,
        ExportOptions? options = null)
    {
        options ??= new ExportOptions();
        var report = new ExportReport
        {
            InputFile = inputPdfPath,
            OutputFile = outputPdfPath,
            HadXfa = model.HadXfa,
            HadAcroForm = model.HadAcroForm,
            FieldsFound = model.Fields.Count + model.HiddenFields.Count,
            VisibleFieldsFound = model.Fields.Count,
            HiddenFieldsFound = model.HiddenFields.Count,
            HiddenTablesFound = model.HiddenTables.Count,
            HiddenColumnsFound = model.HiddenColumns.Count,
            HiddenSubformsFound = model.HiddenSubforms.Count,
            CalculationsFound = model.AllScripts.Count(s => s.ScriptType == "calculate"),
            CalculationsSupported = model.SupportedCalculations.Count,
            CalculationsUnsupported = model.UnsupportedCalculations.Count,
        };

        try
        {
            var pdfBytes = File.ReadAllBytes(inputPdfPath);
            report.PageCountBefore = EstimatePageCount(pdfBytes);

            // Apply fill data
            var applied = 0;
            foreach (var kv in fillData)
            {
                var field = model.FindField(kv.Key);
                if (field != null)
                {
                    field.CurrentValue = kv.Value;
                    applied++;
                }
                else
                {
                    report.NonFatalWarnings.Add($"Field not found for fill key: {kv.Key}");
                }
            }
            report.ValuesApplied = applied;
            report.ValuesNotApplied = fillData.Count - applied;

            // Build modified PDF with appended update
            var modifiedPdf = BuildModifiedPdf(pdfBytes, model, fillData, report);

            // Embed dynamic package
            var package = _packageBuilder.Build(model, xfaPackets, fillData, inputPdfPath);
            var packageJson = _packageBuilder.Serialize(package);
            var finalPdf = EmbedDynamicPackage(modifiedPdf, packageJson, report);

            // Write output
            var outputDir = Path.GetDirectoryName(outputPdfPath);
            if (!string.IsNullOrEmpty(outputDir))
                Directory.CreateDirectory(outputDir);
            File.WriteAllBytes(outputPdfPath, finalPdf);

            report.PageCountAfter = EstimatePageCount(finalPdf);
            report.DynamicPackageEmbedded = true;
            report.UnsupportedFeatures.AddRange(model.UnsupportedFeatures);

            _logger.LogInformation("Exported PDF to {Path} ({Size} bytes)", outputPdfPath, finalPdf.Length);
            return Result<ExportReport>.Ok(report);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Export failed");
            report.FatalErrors.Add(ex.Message);
            return Result<ExportReport>.Fail(new DynPdfError(ErrorCode.ExportFailed, ex.Message, Exception: ex));
        }
    }

    private byte[] BuildModifiedPdf(byte[] originalPdf, DynamicFormModel model, Dictionary<string, string> fillData, ExportReport report)
    {
        // Strategy: append an incremental update to the PDF that updates AcroForm field values
        // This preserves the original visual appearance entirely.

        // Find existing AcroForm widget annotations and update their values
        var rawText = Encoding.Latin1.GetString(originalPdf);

        // For MVP: create a simple appended update section
        // We find field dictionaries in the PDF and update their /V entries
        var updates = new List<(int ObjNum, string DictContent)>();

        // Scan for field objects to update
        var objPattern = " obj\n";
        int searchPos = 0;
        int objsFound = 0;

        while (objsFound < 500)
        {
            int objIdx = rawText.IndexOf(" obj", searchPos, StringComparison.Ordinal);
            if (objIdx < 0) break;

            // Get object number
            int numStart = objIdx;
            while (numStart > 0 && (char.IsDigit(rawText[numStart - 1]) || rawText[numStart - 1] == ' ')) numStart--;
            var numPart = rawText.Substring(numStart, objIdx - numStart).Trim().Split(' ');
            if (!int.TryParse(numPart.Length > 0 ? numPart[0] : "", out int objNum))
            {
                searchPos = objIdx + 4;
                continue;
            }

            // Get the dict
            int dictStart = rawText.IndexOf("<<", objIdx, StringComparison.Ordinal);
            int dictEnd = -1;
            if (dictStart >= 0 && dictStart - objIdx < 100)
            {
                int depth = 0;
                int p = dictStart;
                while (p < rawText.Length && p - dictStart < 10000)
                {
                    if (rawText[p] == '<' && p + 1 < rawText.Length && rawText[p + 1] == '<') { depth++; p += 2; }
                    else if (rawText[p] == '>' && p + 1 < rawText.Length && rawText[p + 1] == '>') { depth--; p += 2; if (depth == 0) { dictEnd = p; break; } }
                    else p++;
                }
            }

            if (dictEnd > 0)
            {
                var dictContent = rawText.Substring(dictStart, dictEnd - dictStart);
                // Check if this is a field widget
                if (dictContent.Contains("/Widget") || dictContent.Contains("/FT"))
                {
                    // Try to find field name
                    int tIdx = dictContent.IndexOf("/T (", StringComparison.Ordinal);
                    if (tIdx >= 0)
                    {
                        int tStart = tIdx + 4;
                        int tEnd = dictContent.IndexOf(')', tStart);
                        if (tEnd > tStart)
                        {
                            var fieldName = dictContent.Substring(tStart, tEnd - tStart);
                            if (fillData.TryGetValue(fieldName, out var fillValue) ||
                                fillData.TryGetValue(fieldName.Split('.').Last(), out fillValue))
                            {
                                // Generate updated dict with /V entry
                                var updatedDict = UpdateFieldValue(dictContent, fillValue);
                                updates.Add((objNum, updatedDict));
                                report.VisualOverlayWarnings.Add($"Updated AcroForm field: {fieldName}");
                            }
                        }
                    }
                }
            }

            objsFound++;
            searchPos = objIdx + 4;
        }

        if (updates.Count == 0)
        {
            // No AcroForm fields found to update, just return original
            return originalPdf;
        }

        // Build incremental update
        return AppendIncrementalUpdate(originalPdf, updates);
    }

    private static string UpdateFieldValue(string dictContent, string value)
    {
        // Remove existing /V entry
        var result = System.Text.RegularExpressions.Regex.Replace(dictContent, @"/V\s*(\([^)]*\)|/\S+)", "");
        // Add /V with escaped value
        var escaped = EscapePdfString(value);
        result = result.TrimEnd('>') + $"/V ({escaped})>>";
        return result;
    }

    private static string EscapePdfString(string s) =>
        s.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)").Replace("\r", "\\r").Replace("\n", "\\n");

    private byte[] AppendIncrementalUpdate(byte[] originalPdf, List<(int ObjNum, string DictContent)> updates)
    {
        var sb = new StringBuilder();
        sb.Append("\n");

        var offsets = new Dictionary<int, long>();
        long baseOffset = originalPdf.Length + 1; // +1 for the \n
        long currentOffset = baseOffset;

        foreach (var (objNum, dictContent) in updates)
        {
            offsets[objNum] = currentOffset;
            var objText = $"{objNum} 0 obj\n{dictContent}\nendobj\n";
            sb.Append(objText);
            currentOffset += Encoding.Latin1.GetByteCount(objText);
        }

        // Build xref table for updated objects
        if (offsets.Count > 0)
        {
            var xrefOffset = currentOffset;
            sb.Append("xref\n");
            foreach (var kv in offsets.OrderBy(x => x.Key))
            {
                sb.Append($"{kv.Key} 1\n");
                sb.Append($"{kv.Value:0000000000} 00000 n \n");
            }
            sb.Append("trailer\n<< /Size 1 >>\n");
            sb.Append($"startxref\n{xrefOffset}\n%%EOF\n");
        }

        var updateBytes = Encoding.Latin1.GetBytes(sb.ToString());
        var result = new byte[originalPdf.Length + updateBytes.Length];
        originalPdf.CopyTo(result, 0);
        updateBytes.CopyTo(result, originalPdf.Length);
        return result;
    }

    private byte[] EmbedDynamicPackage(byte[] pdfBytes, string packageJson, ExportReport report)
    {
        var packageBytes = Encoding.UTF8.GetBytes(packageJson);

        // Embed as PDF embedded file annotation
        // Use PDF incremental update to add the attachment
        var sb = new StringBuilder();
        sb.Append("\n");

        // Get next available object number (rough estimate)
        var rawText = Encoding.Latin1.GetString(pdfBytes);
        int maxObj = FindMaxObjectNumber(rawText);
        int fileStreamObj = maxObj + 1;
        int fileSpecObj = maxObj + 2;

        long baseOffset = pdfBytes.Length + 1;
        long currentOffset = baseOffset;
        var offsets = new Dictionary<int, long>();

        // File stream object
        var packageBase64 = Convert.ToBase64String(packageBytes);
        offsets[fileStreamObj] = currentOffset;
        var streamContent = $"{packageBytes.Length} 0 obj\n<< /Type /EmbeddedFile /Subtype /application#2Fvnd.dynamic-pdf-form+json /Length {packageBytes.Length} >>\nstream\n";
        // We'll use Latin-1 encoding for the PDF structure and raw bytes for content

        var header = $"{fileStreamObj} 0 obj\n<< /Type /EmbeddedFile /Length {packageBytes.Length} >>\nstream\n";
        var footer = "\nendstream\nendobj\n";
        var headerBytes = Encoding.Latin1.GetBytes(header);
        var footerBytes = Encoding.Latin1.GetBytes(footer);

        // File spec object
        offsets[fileSpecObj] = currentOffset + headerBytes.Length + packageBytes.Length + footerBytes.Length;
        var fileSpecText = $"{fileSpecObj} 0 obj\n<< /Type /Filespec /F ({ToolVersion.DynamicPackageFileName}) /EF << /F {fileStreamObj} 0 R >> >>\nendobj\n";

        var xrefOffset = offsets[fileSpecObj] + Encoding.Latin1.GetByteCount(fileSpecText);

        var xrefText = $"xref\n{fileStreamObj} 2\n{offsets[fileStreamObj]:0000000000} 00000 n \n{offsets[fileSpecObj]:0000000000} 00000 n \ntrailer\n<< /Size {fileSpecObj + 1} >>\nstartxref\n{xrefOffset}\n%%EOF\n";

        // Assemble final PDF
        var xrefBytes = Encoding.Latin1.GetBytes(xrefText);
        var fileSpecBytes = Encoding.Latin1.GetBytes(fileSpecText);

        var result = new byte[pdfBytes.Length + 1 + headerBytes.Length + packageBytes.Length + footerBytes.Length + fileSpecBytes.Length + xrefBytes.Length];
        int pos = 0;
        pdfBytes.CopyTo(result, pos); pos += pdfBytes.Length;
        result[pos++] = (byte)'\n';
        headerBytes.CopyTo(result, pos); pos += headerBytes.Length;
        packageBytes.CopyTo(result, pos); pos += packageBytes.Length;
        footerBytes.CopyTo(result, pos); pos += footerBytes.Length;
        fileSpecBytes.CopyTo(result, pos); pos += fileSpecBytes.Length;
        xrefBytes.CopyTo(result, pos);

        _logger.LogDebug("Embedded dynamic package ({Size} bytes)", packageBytes.Length);
        return result;
    }

    private static int FindMaxObjectNumber(string rawText)
    {
        int max = 10;
        int searchPos = 0;
        while (true)
        {
            int objIdx = rawText.IndexOf(" obj", searchPos, StringComparison.Ordinal);
            if (objIdx < 0) break;
            int numStart = objIdx - 1;
            while (numStart >= 0 && char.IsDigit(rawText[numStart])) numStart--;
            numStart++;
            if (numStart < objIdx && int.TryParse(rawText[numStart..objIdx], out int num))
                max = Math.Max(max, num);
            searchPos = objIdx + 4;
            if (searchPos > rawText.Length - 4) break;
        }
        return max;
    }

    private static int EstimatePageCount(byte[] pdfBytes)
    {
        var text = Encoding.Latin1.GetString(pdfBytes);
        int count = 0;
        int idx = 0;
        while (true)
        {
            idx = text.IndexOf("/Type /Page", idx, StringComparison.Ordinal);
            if (idx < 0) break;
            if (idx + 11 < text.Length && text[idx + 11] != 's') count++;
            idx += 11;
        }
        return Math.Max(1, count);
    }
}

public sealed class ExportOptions
{
    public bool PreserveXfa { get; set; } = true;
    public bool FlattenFields { get; set; } = false;
    public bool EmbedDynamicPackage { get; set; } = true;
}
