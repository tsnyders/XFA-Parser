using System.Text;

namespace DynamicPdfForms.Pdf;

/// <summary>
/// Minimal PDF byte-level tokenizer for extracting object dictionaries and stream offsets.
/// Not a full PDF parser — handles enough to locate XFA packets and AcroForm fields.
/// </summary>
internal static class PdfTokenizer
{
    private static readonly byte[] StreamKeyword = "stream"u8.ToArray();
    private static readonly byte[] EndStreamKeyword = "endstream"u8.ToArray();
    private static readonly byte[] ObjKeyword = "obj"u8.ToArray();
    private static readonly byte[] EndObjKeyword = "endobj"u8.ToArray();

    public static int FindBytes(ReadOnlySpan<byte> haystack, ReadOnlySpan<byte> needle, int startOffset = 0)
    {
        if (needle.Length == 0) return startOffset;
        var h = haystack.Slice(startOffset);
        for (int i = 0; i <= h.Length - needle.Length; i++)
        {
            if (h.Slice(i, needle.Length).SequenceEqual(needle))
                return startOffset + i;
        }
        return -1;
    }

    public static bool IsWhitespace(byte b) => b == 0x20 || b == 0x09 || b == 0x0A || b == 0x0D || b == 0x00 || b == 0x0C;
    public static bool IsDelimiter(byte b) => b == (byte)'(' || b == (byte)')' || b == (byte)'<' || b == (byte)'>'
        || b == (byte)'[' || b == (byte)']' || b == (byte)'{' || b == (byte)'}' || b == (byte)'/' || b == (byte)'%';

    public static string ReadPdfString(ReadOnlySpan<byte> data, ref int pos)
    {
        if (pos >= data.Length) return string.Empty;
        var sb = new StringBuilder();
        // Skip whitespace
        while (pos < data.Length && IsWhitespace(data[pos])) pos++;
        if (pos >= data.Length) return string.Empty;

        if (data[pos] == (byte)'(')
        {
            // Literal string
            pos++;
            int depth = 1;
            while (pos < data.Length && depth > 0)
            {
                byte b = data[pos++];
                if (b == (byte)'\\' && pos < data.Length) { pos++; continue; }
                if (b == (byte)'(') depth++;
                else if (b == (byte)')') { depth--; if (depth == 0) break; }
                else sb.Append((char)b);
            }
        }
        else if (data[pos] == (byte)'<')
        {
            pos++;
            if (pos < data.Length && data[pos] == (byte)'<')
            {
                // Dictionary — return empty
                return string.Empty;
            }
            // Hex string
            while (pos < data.Length && data[pos] != (byte)'>') pos++;
            if (pos < data.Length) pos++;
        }
        return sb.ToString();
    }

    public static string ReadName(ReadOnlySpan<byte> data, ref int pos)
    {
        while (pos < data.Length && IsWhitespace(data[pos])) pos++;
        if (pos >= data.Length || data[pos] != (byte)'/') return string.Empty;
        pos++; // skip '/'
        var sb = new StringBuilder();
        while (pos < data.Length && !IsWhitespace(data[pos]) && !IsDelimiter(data[pos]))
            sb.Append((char)data[pos++]);
        return sb.ToString();
    }

    public static long ReadInteger(ReadOnlySpan<byte> data, ref int pos)
    {
        while (pos < data.Length && IsWhitespace(data[pos])) pos++;
        long val = 0;
        bool negative = false;
        if (pos < data.Length && data[pos] == (byte)'-') { negative = true; pos++; }
        while (pos < data.Length && data[pos] >= (byte)'0' && data[pos] <= (byte)'9')
            val = val * 10 + (data[pos++] - (byte)'0');
        return negative ? -val : val;
    }

    // Skip a PDF object value (dict, array, string, name, number, keyword)
    public static void SkipValue(ReadOnlySpan<byte> data, ref int pos)
    {
        while (pos < data.Length && IsWhitespace(data[pos])) pos++;
        if (pos >= data.Length) return;
        byte b = data[pos];
        if (b == (byte)'/')
        {
            ReadName(data, ref pos);
        }
        else if (b == (byte)'<' && pos + 1 < data.Length && data[pos + 1] == (byte)'<')
        {
            // nested dict — skip it
            pos += 2;
            int depth = 1;
            while (pos < data.Length && depth > 0)
            {
                if (data[pos] == (byte)'<' && pos + 1 < data.Length && data[pos + 1] == (byte)'<') { depth++; pos += 2; }
                else if (data[pos] == (byte)'>' && pos + 1 < data.Length && data[pos + 1] == (byte)'>') { depth--; pos += 2; }
                else pos++;
            }
        }
        else if (b == (byte)'(')
        {
            int p = pos;
            ReadPdfString(data, ref p);
            pos = p;
        }
        else if (b == (byte)'[')
        {
            pos++;
            while (pos < data.Length && data[pos] != (byte)']') { SkipValue(data, ref pos); while (pos < data.Length && IsWhitespace(data[pos])) pos++; }
            if (pos < data.Length) pos++;
        }
        else
        {
            while (pos < data.Length && !IsWhitespace(data[pos]) && !IsDelimiter(data[pos])) pos++;
        }
    }
}
