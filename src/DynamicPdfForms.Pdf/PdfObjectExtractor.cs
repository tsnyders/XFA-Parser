using System.IO.Compression;
using System.Text;
using DynamicPdfForms.Core.Limits;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DynamicPdfForms.Pdf;

/// <summary>
/// Low-level PDF object extractor that reads raw PDF bytes to find the catalog,
/// AcroForm, and XFA data without requiring a full PDF rendering engine.
/// </summary>
public sealed class PdfObjectExtractor
{
    private readonly ILogger<PdfObjectExtractor> _logger;

    private static readonly byte[] PdfHeader = "%PDF-"u8.ToArray();
    private static readonly byte[] XrefKeyword = "xref"u8.ToArray();
    private static readonly byte[] StartXrefKeyword = "startxref"u8.ToArray();
    private static readonly byte[] TrailerKeyword = "trailer"u8.ToArray();
    private static readonly byte[] ObjStart = " obj"u8.ToArray();
    private static readonly byte[] StreamKw = "stream"u8.ToArray();
    private static readonly byte[] EndStreamKw = "endstream"u8.ToArray();
    private static readonly byte[] FlateDecode = "/FlateDecode"u8.ToArray();

    public PdfObjectExtractor(ILogger<PdfObjectExtractor>? logger = null)
    {
        _logger = logger ?? NullLogger<PdfObjectExtractor>.Instance;
    }

    public PdfInspectionResult Inspect(byte[] pdfBytes)
    {
        var result = new PdfInspectionResult
        {
            FileSizeBytes = pdfBytes.Length,
        };

        if (pdfBytes.Length < 5 || !pdfBytes.AsSpan(0, 5).SequenceEqual(PdfHeader))
        {
            result.Warnings.Add("File does not start with %PDF-");
            return result;
        }

        result.IsValidPdf = true;

        // Extract PDF version
        int versionEnd = Array.IndexOf(pdfBytes, (byte)'\n', 0);
        if (versionEnd < 0) versionEnd = Math.Min(20, pdfBytes.Length);
        result.PdfVersion = Encoding.ASCII.GetString(pdfBytes, 0, versionEnd).Trim();

        // Compute fingerprint (MD5-like hash of file)
        result.Fingerprint = ComputeFingerprint(pdfBytes);

        // Scan for catalog
        var rawText = Encoding.Latin1.GetString(pdfBytes);

        result.HasAcroForm = rawText.Contains("/AcroForm");
        result.HasXfa = rawText.Contains("/XFA");

        // Count pages by scanning for /Type /Page entries
        result.PageCount = CountPages(pdfBytes, rawText);

        // Find XFA packet names
        if (result.HasXfa)
        {
            result.XfaPacketNames = FindXfaPacketNames(rawText);
            result.XfaIsArray = rawText.Contains("[/xdp:xdp") || rawText.Contains("[ /xdp:xdp") ||
                                IsXfaArray(rawText);
        }

        return result;
    }

    private int CountPages(byte[] pdfBytes, string rawText)
    {
        // Count /Type /Page occurrences (not /Pages)
        int count = 0;
        int idx = 0;
        while (true)
        {
            idx = rawText.IndexOf("/Type /Page", idx, StringComparison.Ordinal);
            if (idx < 0) break;
            // Make sure it's not /Pages
            if (idx + 11 < rawText.Length && rawText[idx + 11] != 's')
                count++;
            idx += 11;
        }
        // If none found by above method, try /Count
        if (count == 0)
        {
            int countIdx = rawText.IndexOf("/Count ", StringComparison.Ordinal);
            if (countIdx >= 0)
            {
                int start = countIdx + 7;
                while (start < rawText.Length && (rawText[start] == ' ' || rawText[start] == '\t')) start++;
                var numSb = new System.Text.StringBuilder();
                while (start < rawText.Length && char.IsDigit(rawText[start]))
                    numSb.Append(rawText[start++]);
                if (int.TryParse(numSb.ToString(), out int cnt)) count = cnt;
            }
        }
        return Math.Max(1, count);
    }

    private static bool IsXfaArray(string rawText)
    {
        int xfaIdx = rawText.IndexOf("/XFA", StringComparison.Ordinal);
        if (xfaIdx < 0) return false;
        int afterXfa = xfaIdx + 4;
        while (afterXfa < rawText.Length && (rawText[afterXfa] == ' ' || rawText[afterXfa] == '\t' || rawText[afterXfa] == '\r' || rawText[afterXfa] == '\n'))
            afterXfa++;
        return afterXfa < rawText.Length && rawText[afterXfa] == '[';
    }

    private static List<string> FindXfaPacketNames(string rawText)
    {
        var names = new List<string>();
        // XFA array format: /XFA [(name) objref R (name) objref R ...]
        int xfaIdx = rawText.IndexOf("/XFA", StringComparison.Ordinal);
        if (xfaIdx < 0) return names;

        int pos = xfaIdx + 4;
        while (pos < rawText.Length && (rawText[pos] == ' ' || rawText[pos] == '\t')) pos++;
        if (pos >= rawText.Length) return names;

        if (rawText[pos] == '[')
        {
            pos++;
            while (pos < rawText.Length && rawText[pos] != ']')
            {
                while (pos < rawText.Length && (rawText[pos] == ' ' || rawText[pos] == '\n' || rawText[pos] == '\r' || rawText[pos] == '\t')) pos++;
                if (pos >= rawText.Length || rawText[pos] == ']') break;
                if (rawText[pos] == '(')
                {
                    pos++;
                    var sb = new System.Text.StringBuilder();
                    while (pos < rawText.Length && rawText[pos] != ')') sb.Append(rawText[pos++]);
                    if (pos < rawText.Length) pos++;
                    var name = sb.ToString();
                    if (!string.IsNullOrWhiteSpace(name)) names.Add(name);
                }
                else
                {
                    // skip number or R
                    while (pos < rawText.Length && rawText[pos] != ' ' && rawText[pos] != '\n' && rawText[pos] != '\r' && rawText[pos] != ']') pos++;
                }
            }
        }

        // Add standard known names if none found
        if (names.Count == 0)
        {
            var standard = new[] { "preamble", "config", "template", "datasets", "postamble", "xdp" };
            foreach (var s in standard)
                if (rawText.Contains("/" + s, StringComparison.OrdinalIgnoreCase))
                    names.Add(s);
        }

        return names;
    }

    public List<XfaPacket> ExtractXfaPackets(byte[] pdfBytes)
    {
        var packets = new List<XfaPacket>();
        var rawText = Encoding.Latin1.GetString(pdfBytes);

        // Strategy 1: Look for XDP XML embedded directly
        TryExtractXdpXml(rawText, pdfBytes, packets);

        if (packets.Count == 0)
        {
            // Strategy 2: Find stream objects that contain XFA XML
            ExtractXmlStreams(rawText, pdfBytes, packets);
        }

        return packets;
    }

    private void TryExtractXdpXml(string rawText, byte[] pdfBytes, List<XfaPacket> packets)
    {
        // Look for XDP/XFA XML start
        var xmlStarts = new[] { "<?xml", "<xdp:", "<xfa:", "<template ", "<datasets ", "<config " };

        foreach (var xmlStart in xmlStarts)
        {
            int xmlIdx = rawText.IndexOf(xmlStart, StringComparison.OrdinalIgnoreCase);
            if (xmlIdx < 0) continue;

            // Extract XML content from this position
            // Find the enclosing stream boundaries
            int streamStart = rawText.LastIndexOf("stream", xmlIdx, StringComparison.Ordinal);
            if (streamStart < 0) streamStart = xmlIdx;
            else
            {
                // Skip to after "stream\n" or "stream\r\n"
                streamStart += 6;
                if (streamStart < rawText.Length && rawText[streamStart] == '\r') streamStart++;
                if (streamStart < rawText.Length && rawText[streamStart] == '\n') streamStart++;
            }

            int streamEnd = rawText.IndexOf("endstream", xmlIdx, StringComparison.Ordinal);
            if (streamEnd < 0) streamEnd = rawText.Length;

            var xmlContent = rawText.Substring(streamStart, streamEnd - streamStart).Trim();

            if (xmlContent.Length > ResourceLimits.MaxXmlSizeBytes)
            {
                _logger.LogWarning("XFA content exceeds size limit, truncating");
                xmlContent = xmlContent.Substring(0, ResourceLimits.MaxXmlSizeBytes);
            }

            if (xmlContent.Length > 100 && (xmlContent.Contains("<template") || xmlContent.Contains("xdp:") || xmlContent.Contains("<xfa:")))
            {
                var name = DeterminePacketName(xmlContent, xmlStart);
                if (!packets.Any(p => p.Name == name))
                {
                    packets.Add(new XfaPacket { Name = name, Content = xmlContent, RawBytes = Encoding.UTF8.GetBytes(xmlContent) });
                    _logger.LogDebug("Extracted XFA packet '{Name}' ({Size} bytes)", name, xmlContent.Length);
                }
            }
        }
    }

    private void ExtractXmlStreams(string rawText, byte[] pdfBytes, List<XfaPacket> packets)
    {
        // Find stream objects and try to decompress/read them
        int pos = 0;
        int streamsChecked = 0;
        while (streamsChecked < 200) // limit iterations
        {
            int streamIdx = rawText.IndexOf("\nstream", pos, StringComparison.Ordinal);
            if (streamIdx < 0) break;
            streamsChecked++;

            // Find end of stream marker
            int dataStart = streamIdx + 7; // "\nstream" = 7 chars
            if (dataStart < rawText.Length && rawText[dataStart] == '\r') dataStart++;
            if (dataStart < rawText.Length && rawText[dataStart] == '\n') dataStart++;

            int dataEnd = rawText.IndexOf("endstream", dataStart, StringComparison.Ordinal);
            if (dataEnd < 0) { pos = streamIdx + 7; continue; }

            // Check if stream has FlateDecode filter
            int dictStart = rawText.LastIndexOf("<<", streamIdx, StringComparison.Ordinal);
            if (dictStart >= 0)
            {
                var dictText = rawText.Substring(dictStart, streamIdx - dictStart);
                bool hasFlate = dictText.Contains("/FlateDecode") || dictText.Contains("/Fl ");

                // Extract raw stream bytes
                var streamBytes = pdfBytes.Skip(dataStart).Take(dataEnd - dataStart).ToArray();

                string? xmlContent = null;

                if (hasFlate && streamBytes.Length > 0)
                {
                    try
                    {
                        xmlContent = DecompressZlib(streamBytes);
                    }
                    catch
                    {
                        // Not valid zlib
                    }
                }
                else if (streamBytes.Length > 0)
                {
                    // Try raw
                    xmlContent = Encoding.UTF8.GetString(streamBytes).Trim();
                    if (!xmlContent.Contains("<") || !xmlContent.Contains(">"))
                        xmlContent = null;
                }

                if (xmlContent != null && IsXfaXml(xmlContent))
                {
                    var name = DeterminePacketName(xmlContent, "stream");
                    if (!packets.Any(p => p.Content == xmlContent))
                    {
                        packets.Add(new XfaPacket { Name = name, Content = xmlContent, RawBytes = streamBytes, WasCompressed = hasFlate });
                        _logger.LogDebug("Found XFA XML in stream at offset {Offset}", dataStart);
                    }
                }
            }

            pos = dataEnd + 9;
        }
    }

    private static bool IsXfaXml(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        return text.Contains("xdp:") || text.Contains("xfa:") ||
               text.Contains("<template") || text.Contains("<datasets") ||
               text.Contains("<config") || text.Contains("<form");
    }

    private static string DeterminePacketName(string content, string hint)
    {
        if (content.Contains("<xdp:xdp") || content.Contains("<?xdp")) return "xdp";
        if (content.Contains("<template")) return "template";
        if (content.Contains("<datasets")) return "datasets";
        if (content.Contains("<config")) return "config";
        if (content.Contains("<localeSet")) return "localeSet";
        if (content.Contains("<sourceSet")) return "sourceSet";
        if (content.Contains("xdp:") || content.Contains("xfa:")) return "xfa";
        return "unknown";
    }

    private static string DecompressZlib(byte[] data)
    {
        // Try with zlib header (2 bytes)
        if (data.Length > 2)
        {
            try
            {
                using var ms = new MemoryStream(data, 2, data.Length - 2);
                using var ds = new DeflateStream(ms, CompressionMode.Decompress);
                using var outMs = new MemoryStream();
                ds.CopyTo(outMs);
                return Encoding.UTF8.GetString(outMs.ToArray());
            }
            catch { }
        }
        // Try without header
        using var ms2 = new MemoryStream(data);
        using var ds2 = new DeflateStream(ms2, CompressionMode.Decompress);
        using var outMs2 = new MemoryStream();
        ds2.CopyTo(outMs2);
        return Encoding.UTF8.GetString(outMs2.ToArray());
    }

    public string ReconstructXdpXml(List<XfaPacket> packets)
    {
        if (packets.Count == 0) return string.Empty;

        // If we have a full XDP document, return it
        var xdpPacket = packets.FirstOrDefault(p => p.Name == "xdp" || p.Content.Contains("<xdp:xdp"));
        if (xdpPacket != null) return xdpPacket.Content;

        // If single packet, return it
        if (packets.Count == 1) return packets[0].Content;

        // Reconstruct from named packets
        var sb = new StringBuilder();
        sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        sb.AppendLine("<xdp:xdp xmlns:xdp=\"http://ns.adobe.com/xdp/\">");
        foreach (var packet in packets)
        {
            sb.AppendLine($"  <!-- packet: {packet.Name} -->");
            sb.AppendLine(packet.Content);
        }
        sb.AppendLine("</xdp:xdp>");
        return sb.ToString();
    }

    private static string ComputeFingerprint(byte[] data)
    {
        // Simple fingerprint: XOR hash of sampled bytes
        if (data.Length == 0) return "empty";
        long hash = data.Length;
        var step = Math.Max(1, data.Length / 1024);
        for (int i = 0; i < data.Length; i += step)
            hash = hash * 31 + data[i];
        return Math.Abs(hash).ToString("x16");
    }
}
