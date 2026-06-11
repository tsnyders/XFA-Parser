// Standalone tool to generate examples/sample-xfa.pdf for CLI testing
using System.Text;

var xfaXml = File.ReadAllText("examples/sample-xfa.xml");

var outPath = args.Length > 0 ? args[0] : "examples/sample-xfa.pdf";
Directory.CreateDirectory(Path.GetDirectoryName(outPath) ?? ".");

var sb = new StringBuilder();
sb.Append("%PDF-1.4\n");

// Catalog (obj 1) - references Pages (2) and AcroForm with XFA (5)
sb.Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R /AcroForm << /XFA 5 0 R /Fields [] >> >>\nendobj\n");

// Pages (obj 2)
sb.Append("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");

// Page (obj 3) - A4-ish in points
sb.Append("3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>\nendobj\n");

// Page content (obj 4) - simple placeholder showing "XFA Form"
var pageContent = "BT /F1 14 Tf 200 700 Td (XFA Form - use dynpdf to fill) Tj ET";
sb.Append($"4 0 obj\n<< /Length {pageContent.Length} >>\nstream\n{pageContent}\nendstream\nendobj\n");

// XFA stream (obj 5)
var xfaBytes = Encoding.UTF8.GetBytes(xfaXml);
sb.Append($"5 0 obj\n<< /Length {xfaBytes.Length} >>\nstream\n{xfaXml}\nendstream\nendobj\n");

// Compute xref
var rawSoFar = Encoding.Latin1.GetBytes(sb.ToString());
int xrefOffset = rawSoFar.Length;

sb.Append("xref\n0 6\n");
sb.Append("0000000000 65535 f \n");

// Recompute actual byte offsets
var lines = new[]
{
    "%PDF-1.4\n",
    "1 0 obj\n<< /Type /Catalog /Pages 2 0 R /AcroForm << /XFA 5 0 R /Fields [] >> >>\nendobj\n",
    "2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n",
    "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>\nendobj\n",
    $"4 0 obj\n<< /Length {pageContent.Length} >>\nstream\n{pageContent}\nendstream\nendobj\n",
    $"5 0 obj\n<< /Length {xfaBytes.Length} >>\nstream\n{xfaXml}\nendstream\nendobj\n",
};

var offsets = new long[6];
long pos = 0;
offsets[0] = 0;
for (int i = 0; i < lines.Length; i++)
{
    if (i > 0) offsets[i] = pos;
    pos += Encoding.Latin1.GetByteCount(lines[i]);
}

// Rebuild with correct offsets
var finalSb = new StringBuilder();
foreach (var line in lines) finalSb.Append(line);

long realXrefOffset = Encoding.Latin1.GetByteCount(finalSb.ToString());

finalSb.Append("xref\n0 6\n");
finalSb.Append($"{offsets[0]:0000000000} 65535 f \n");
for (int i = 1; i < 6; i++)
    finalSb.Append($"{offsets[i]:0000000000} 00000 n \n");

finalSb.Append("trailer\n<< /Size 6 /Root 1 0 R >>\n");
finalSb.Append($"startxref\n{realXrefOffset}\n%%EOF\n");

var finalBytes = Encoding.Latin1.GetBytes(finalSb.ToString());
File.WriteAllBytes(outPath, finalBytes);

Console.WriteLine($"Created sample PDF: {outPath} ({finalBytes.Length:N0} bytes)");
Console.WriteLine($"  - Contains XFA XML ({xfaBytes.Length:N0} bytes)");
Console.WriteLine($"  - XFA has: visible fields, hidden fields, hidden subform, calculations, datasets");
