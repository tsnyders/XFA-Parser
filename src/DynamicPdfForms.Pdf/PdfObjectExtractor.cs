using System.IO.Compression;
using System.Text;
using DynamicPdfForms.Core.Limits;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DynamicPdfForms.Pdf;

/// <summary>
/// Low-level PDF object extractor. Handles:
/// - Raw uncompressed XFA streams
/// - FlateDecode (zlib) compressed XFA streams
/// - XFA stored inside ObjStm (PDF 1.5+ compressed object streams)
/// - XFA packet arrays with indirect object references
/// </summary>
public sealed class PdfObjectExtractor
{
    private readonly ILogger<PdfObjectExtractor> _logger;

    private static readonly byte[] PdfHeader = "%PDF-"u8.ToArray();

    public PdfObjectExtractor(ILogger<PdfObjectExtractor>? logger = null)
    {
        _logger = logger ?? NullLogger<PdfObjectExtractor>.Instance;
    }

    public PdfInspectionResult Inspect(byte[] pdfBytes)
    {
        var result = new PdfInspectionResult { FileSizeBytes = pdfBytes.Length };

        if (pdfBytes.Length < 5 || !pdfBytes.AsSpan(0, 5).SequenceEqual(PdfHeader))
        {
            result.Warnings.Add("File does not start with %PDF-");
            return result;
        }

        result.IsValidPdf = true;

        int versionEnd = Array.IndexOf(pdfBytes, (byte)'\n', 0);
        if (versionEnd < 0) versionEnd = Math.Min(20, pdfBytes.Length);
        result.PdfVersion = Encoding.ASCII.GetString(pdfBytes, 0, versionEnd).Trim();
        result.Fingerprint = ComputeFingerprint(pdfBytes);

        var rawText = Encoding.Latin1.GetString(pdfBytes);

        // Quick scan of raw bytes first
        result.HasAcroForm = rawText.Contains("/AcroForm");
        result.PageCount = CountPages(rawText);

        // XFA might be in uncompressed text OR inside ObjStm
        if (rawText.Contains("/XFA"))
        {
            result.HasXfa = true;
            result.XfaPacketNames = FindXfaPacketNames(rawText);
            result.XfaIsArray = IsXfaArray(rawText);
        }
        else
        {
            // Check inside compressed object streams (ObjStm)
            var objStmText = DecompressAllObjStm(pdfBytes);
            if (objStmText.Contains("/XFA"))
            {
                result.HasXfa = true;
                result.XfaPacketNames = FindXfaPacketNames(objStmText);
                result.XfaIsArray = IsXfaArray(objStmText);
            }
        }

        return result;
    }

    /// <summary>Decompresses all ObjStm and FlateDecode streams and concatenates their text content.</summary>
    private string DecompressAllObjStm(byte[] pdfBytes)
    {
        var sb = new StringBuilder();
        var streams = FindAllCompressedStreams(pdfBytes);
        foreach (var (compressed, _) in streams)
        {
            try
            {
                var text = TryDecompress(compressed);
                if (text != null) sb.Append(text).Append('\n');
            }
            catch { }
        }
        return sb.ToString();
    }

    public List<XfaPacket> ExtractXfaPackets(byte[] pdfBytes)
    {
        var packets = new List<XfaPacket>();
        var rawText = Encoding.Latin1.GetString(pdfBytes);

        // Find all decompressed streams and their content
        var allStreams = FindAllCompressedStreams(pdfBytes);
        var decompressed = new List<(byte[] Raw, string? Text)>();
        foreach (var (raw, _) in allStreams)
        {
            string? text = null;
            try { text = TryDecompress(raw); } catch { }
            decompressed.Add((raw, text));
        }

        // Build a combined text from ObjStm streams to find the XFA array
        string? xfaArrayText = null;
        if (rawText.Contains("/XFA"))
            xfaArrayText = rawText;
        else
        {
            foreach (var (_, text) in decompressed)
                if (text != null && text.Contains("/XFA")) { xfaArrayText = text; break; }
        }

        if (xfaArrayText != null)
        {
            // Extract packet names from the XFA array declaration
            var packetNames = FindXfaPacketNames(xfaArrayText);
            _logger.LogDebug("XFA packet names from array: {Names}", string.Join(", ", packetNames));
        }

        // Scan all decompressed streams for XFA XML content
        var seenHashes = new HashSet<int>();
        foreach (var (raw, text) in decompressed)
        {
            if (text == null || text.Length < 50) continue;
            if (!IsXfaXml(text)) continue;
            if (text.Length > ResourceLimits.MaxXmlSizeBytes) continue;

            var trimmed = text.Trim();
            // Deduplicate by content hash (same bytes = same packet extracted twice)
            var hash = trimmed.GetHashCode();
            if (!seenHashes.Add(hash)) continue;

            var name = DeterminePacketName(trimmed);
            packets.Add(new XfaPacket { Name = name, Content = trimmed, RawBytes = raw, WasCompressed = true });
            _logger.LogDebug("Extracted XFA packet '{Name}' ({Size} bytes decompressed)", name, trimmed.Length);
        }

        // Also try raw (uncompressed) stream scan for older PDFs
        if (packets.Count == 0)
        {
            TryExtractRawXmlStreams(rawText, pdfBytes, packets);
        }

        // Sort into logical XDP order
        packets = OrderPackets(packets);
        return packets;
    }

    private void TryExtractRawXmlStreams(string rawText, byte[] pdfBytes, List<XfaPacket> packets)
    {
        var xmlStarts = new[] { "<?xml", "<xdp:", "<xfa:", "<template ", "<datasets ", "<config " };
        foreach (var xmlStart in xmlStarts)
        {
            int xmlIdx = rawText.IndexOf(xmlStart, StringComparison.OrdinalIgnoreCase);
            if (xmlIdx < 0) continue;

            int streamStart = rawText.LastIndexOf("stream", xmlIdx, StringComparison.Ordinal);
            if (streamStart < 0) streamStart = xmlIdx;
            else
            {
                streamStart += 6;
                if (streamStart < rawText.Length && rawText[streamStart] == '\r') streamStart++;
                if (streamStart < rawText.Length && rawText[streamStart] == '\n') streamStart++;
            }

            int streamEnd = rawText.IndexOf("endstream", xmlIdx, StringComparison.Ordinal);
            if (streamEnd < 0) streamEnd = rawText.Length;

            var xmlContent = rawText.Substring(streamStart, streamEnd - streamStart).Trim();
            if (xmlContent.Length > ResourceLimits.MaxXmlSizeBytes) continue;

            if (xmlContent.Length > 100 && IsXfaXml(xmlContent))
            {
                var name = DeterminePacketName(xmlContent);
                if (!packets.Any(p => p.Name == name))
                    packets.Add(new XfaPacket { Name = name, Content = xmlContent, RawBytes = Encoding.UTF8.GetBytes(xmlContent) });
            }
        }
    }

    /// <summary>
    /// Finds all compressed (FlateDecode / ObjStm) stream byte ranges in the PDF.
    /// Handles both '\nstream\n' and '>>stream\r\n' line ending variants.
    /// </summary>
    private List<(byte[] Compressed, int Offset)> FindAllCompressedStreams(byte[] pdfBytes)
    {
        var result = new List<(byte[], int)>();
        var text = Encoding.Latin1.GetString(pdfBytes);

        // Search for "stream" keyword with any preceding context (handles >>stream\r\n and \nstream\n)
        int pos = 0;
        int iterations = 0;
        while (pos < text.Length - 10 && iterations++ < 10000)
        {
            int streamIdx = text.IndexOf("stream", pos, StringComparison.Ordinal);
            if (streamIdx < 0) break;

            // Verify the preceding character is valid (>>, \n, \r, space, or start)
            // and the following character is \r or \n (this is the stream data keyword, not "endstream")
            char charBefore = streamIdx > 0 ? text[streamIdx - 1] : '\0';
            char charAfter = streamIdx + 6 < text.Length ? text[streamIdx + 6] : '\0';

            bool isEndStream = streamIdx >= 3 && text.Substring(streamIdx - 3, 3) == "end";
            bool validSuffix = charAfter == '\r' || charAfter == '\n';

            if (isEndStream || !validSuffix)
            {
                pos = streamIdx + 6;
                continue;
            }

            // Skip "stream\r\n" or "stream\n"
            int dataStart = streamIdx + 6;
            if (dataStart < text.Length && text[dataStart] == '\r') dataStart++;
            if (dataStart < text.Length && text[dataStart] == '\n') dataStart++;

            // Find endstream — strip trailing \r\n from compressed data
            int dataEnd = text.IndexOf("endstream", dataStart, StringComparison.Ordinal);
            if (dataEnd < 0) { pos = streamIdx + 6; continue; }
            if (dataEnd <= dataStart) { pos = streamIdx + 6; continue; }
            while (dataEnd > dataStart && (text[dataEnd - 1] == '\r' || text[dataEnd - 1] == '\n'))
                dataEnd--;

            // Look back for the stream dictionary to check for FlateDecode / ObjStm
            int dictStart = text.LastIndexOf("<<", streamIdx, StringComparison.Ordinal);
            if (dictStart >= 0 && streamIdx - dictStart < 5000)
            {
                var dictSnip = text.Substring(dictStart, streamIdx - dictStart);
                bool isFlate = dictSnip.Contains("/FlateDecode") || dictSnip.Contains("/Fl ");
                bool isObjStm = dictSnip.Contains("/ObjStm");

                if (isFlate || isObjStm)
                {
                    var compressed = pdfBytes[dataStart..dataEnd];
                    if (compressed.Length > 2)
                        result.Add((compressed, dataStart));
                }
            }

            pos = dataEnd + 9;
        }

        _logger.LogDebug("Found {Count} compressed streams in PDF", result.Count);
        return result;
    }

    private static string? TryDecompress(byte[] data)
    {
        if (data.Length < 3) return null;

        // Try zlib (2-byte header: CMF + FLG)
        if (data.Length > 2)
        {
            try
            {
                using var ms = new MemoryStream(data, 2, data.Length - 2);
                using var ds = new DeflateStream(ms, CompressionMode.Decompress);
                using var outMs = new MemoryStream();
                ds.CopyTo(outMs);
                if (outMs.Length > 0)
                    return Encoding.UTF8.GetString(outMs.ToArray());
            }
            catch { }
        }

        // Try raw deflate (no header)
        try
        {
            using var ms = new MemoryStream(data);
            using var ds = new DeflateStream(ms, CompressionMode.Decompress);
            using var outMs = new MemoryStream();
            ds.CopyTo(outMs);
            if (outMs.Length > 0)
                return Encoding.UTF8.GetString(outMs.ToArray());
        }
        catch { }

        return null;
    }

    private static bool IsXfaXml(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        // Must start with '<' — real XML does; PDF dictionaries/ObjStm headers start with digits
        var trimmed = text.TrimStart();
        if (trimmed.Length == 0 || trimmed[0] != '<') return false;
        return trimmed.Contains("xdp:") || trimmed.Contains("xfa:") ||
               trimmed.Contains("<template") || trimmed.Contains("<datasets") ||
               trimmed.Contains("<config") || trimmed.Contains("<form") ||
               trimmed.Contains("<localeSet") || trimmed.Contains("<sourceSet") ||
               trimmed.Contains("xfa.org/schema");
    }

    private static string DeterminePacketName(string content)
    {
        // Identify packet type by the root element name, not by substring scan.
        // Strip leading XML declaration first.
        var trimmed = content.TrimStart();
        if (trimmed.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase))
        {
            int end = trimmed.IndexOf("?>", StringComparison.Ordinal);
            if (end >= 0) trimmed = trimmed[(end + 2)..].TrimStart();
        }

        if (trimmed.StartsWith("<xdp:xdp", StringComparison.Ordinal)) return "xdp";
        if (trimmed.StartsWith("</xdp", StringComparison.Ordinal)) return "postamble";
        if (trimmed.StartsWith("<config", StringComparison.Ordinal)) return "config";
        if (trimmed.StartsWith("<template", StringComparison.Ordinal)) return "template";
        if (trimmed.StartsWith("<xfa:datasets", StringComparison.Ordinal) ||
            trimmed.StartsWith("<datasets", StringComparison.Ordinal)) return "datasets";
        if (trimmed.StartsWith("<localeSet", StringComparison.Ordinal)) return "localeSet";
        if (trimmed.StartsWith("<sourceSet", StringComparison.Ordinal)) return "sourceSet";
        if (trimmed.StartsWith("<form", StringComparison.Ordinal)) return "form";
        if (trimmed.StartsWith("<x:xmpmeta", StringComparison.Ordinal) ||
            trimmed.StartsWith("<xmpmeta", StringComparison.Ordinal)) return "xmpmeta";
        if (trimmed.StartsWith("<xfdf", StringComparison.Ordinal)) return "xfdf";
        if (content.Contains("xdp:") || content.Contains("xfa:")) return "xfa";
        return "unknown";
    }

    private static List<XfaPacket> OrderPackets(List<XfaPacket> packets)
    {
        var order = new[] { "xdp", "config", "template", "localeSet", "sourceSet", "xmpmeta", "xfdf", "datasets", "form", "postamble", "xfa", "unknown" };
        return packets.OrderBy(p => Array.IndexOf(order, p.Name) is int i && i >= 0 ? i : 99).ToList();
    }

    public string ReconstructXdpXml(List<XfaPacket> packets)
    {
        if (packets.Count == 0) return string.Empty;
        if (packets.Count == 1) return packets[0].Content;

        // Check for explicit XDP preamble packet (just the opening <xdp:xdp ...> element)
        var preamble = packets.FirstOrDefault(p => p.Name == "xdp");

        var sb = new StringBuilder();
        sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");

        if (preamble != null)
        {
            // Use the preamble as the document root element opener
            var preambleContent = StripXmlDeclaration(preamble.Content.Trim());
            sb.AppendLine(preambleContent);

            // Append inner packets (skip xdp preamble and postamble)
            foreach (var packet in packets.Where(p => p.Name != "xdp" && p.Name != "postamble"))
            {
                var content = StripXmlDeclaration(packet.Content.Trim());
                if (!string.IsNullOrWhiteSpace(content))
                    sb.AppendLine(content);
            }

            // Close the document — use explicit postamble if present, otherwise synthesize it
            sb.Append("</xdp:xdp>");
        }
        else
        {
            // No preamble detected — wrap all packets in a synthetic XDP envelope
            sb.AppendLine("<xdp:xdp xmlns:xdp=\"http://ns.adobe.com/xdp/\" xmlns=\"http://www.xfa.org/schema/xfa-template/3.0/\">");
            foreach (var packet in packets.Where(p => p.Name != "postamble"))
            {
                var content = StripXmlDeclaration(packet.Content.Trim());
                if (!string.IsNullOrWhiteSpace(content))
                    sb.AppendLine(content);
            }
            sb.Append("</xdp:xdp>");
        }

        return sb.ToString();
    }

    private static string StripXmlDeclaration(string xml)
    {
        var trimmed = xml.TrimStart();
        if (trimmed.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase))
        {
            int end = trimmed.IndexOf("?>", StringComparison.Ordinal);
            if (end >= 0) trimmed = trimmed[(end + 2)..].TrimStart();
        }
        return trimmed;
    }

    private static int CountPages(string rawText)
    {
        int count = 0;
        int idx = 0;
        while (true)
        {
            idx = rawText.IndexOf("/Type /Page", idx, StringComparison.Ordinal);
            if (idx < 0) break;
            if (idx + 11 < rawText.Length && rawText[idx + 11] != 's') count++;
            idx += 11;
        }
        if (count == 0)
        {
            int countIdx = rawText.IndexOf("/Count ", StringComparison.Ordinal);
            if (countIdx >= 0)
            {
                int start = countIdx + 7;
                while (start < rawText.Length && (rawText[start] == ' ' || rawText[start] == '\t')) start++;
                var numSb = new StringBuilder();
                while (start < rawText.Length && char.IsDigit(rawText[start])) numSb.Append(rawText[start++]);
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
                    var sb = new StringBuilder();
                    while (pos < rawText.Length && rawText[pos] != ')') sb.Append(rawText[pos++]);
                    if (pos < rawText.Length) pos++;
                    var name = sb.ToString();
                    if (!string.IsNullOrWhiteSpace(name) && !name.StartsWith("</")) names.Add(name);
                }
                else
                {
                    while (pos < rawText.Length && rawText[pos] != ' ' && rawText[pos] != '\n' && rawText[pos] != '\r' && rawText[pos] != ']' && rawText[pos] != '(') pos++;
                }
            }
        }

        if (names.Count == 0)
        {
            var standard = new[] { "preamble", "config", "template", "datasets", "postamble", "localeSet", "form" };
            foreach (var s in standard)
                if (rawText.Contains(s, StringComparison.OrdinalIgnoreCase)) names.Add(s);
        }

        return names;
    }

    private static string ComputeFingerprint(byte[] data)
    {
        if (data.Length == 0) return "empty";
        long hash = data.Length;
        var step = Math.Max(1, data.Length / 1024);
        for (int i = 0; i < data.Length; i += step)
            hash = hash * 31 + data[i];
        return Math.Abs(hash).ToString("x16");
    }
}
