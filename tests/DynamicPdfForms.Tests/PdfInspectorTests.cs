using DynamicPdfForms.Pdf;
using FluentAssertions;
using System.Text;
using Xunit;

namespace DynamicPdfForms.Tests;

public sealed class PdfInspectorTests
{
    private readonly PdfInspector _inspector = new();

    [Fact]
    public void InspectFile_ReturnsFail_ForNonExistentFile()
    {
        var result = _inspector.InspectFile("/nonexistent/path/to/file.pdf");
        result.IsSuccess.Should().BeFalse();
        result.Errors.Should().NotBeEmpty();
    }

    [Fact]
    public void InspectFile_ReturnsFail_ForNonPdfFile()
    {
        var tmpFile = Path.GetTempFileName();
        File.WriteAllText(tmpFile, "This is not a PDF file");
        try
        {
            var result = _inspector.InspectFile(tmpFile);
            result.IsSuccess.Should().BeFalse();
        }
        finally { File.Delete(tmpFile); }
    }

    [Fact]
    public void InspectFile_DetectsValidPdf()
    {
        var tmpFile = Path.GetTempFileName();
        File.WriteAllBytes(tmpFile, CreateMinimalPdf());
        try
        {
            var result = _inspector.InspectFile(tmpFile);
            result.IsSuccess.Should().BeTrue();
            result.Value!.IsValidPdf.Should().BeTrue();
        }
        finally { File.Delete(tmpFile); }
    }

    [Fact]
    public void InspectFile_DetectsXfaFlag()
    {
        var tmpFile = Path.GetTempFileName();
        File.WriteAllBytes(tmpFile, CreatePdfWithXfaFlag());
        try
        {
            var result = _inspector.InspectFile(tmpFile);
            result.IsSuccess.Should().BeTrue();
            result.Value!.HasXfa.Should().BeTrue();
        }
        finally { File.Delete(tmpFile); }
    }

    [Fact]
    public void InspectFile_DetectsAcroForm()
    {
        var tmpFile = Path.GetTempFileName();
        File.WriteAllBytes(tmpFile, CreatePdfWithAcroForm());
        try
        {
            var result = _inspector.InspectFile(tmpFile);
            result.IsSuccess.Should().BeTrue();
            result.Value!.HasAcroForm.Should().BeTrue();
        }
        finally { File.Delete(tmpFile); }
    }

    [Fact]
    public void ExtractXfaPackets_ReturnsEmpty_ForPdfWithoutXfa()
    {
        var tmpFile = Path.GetTempFileName();
        File.WriteAllBytes(tmpFile, CreateMinimalPdf());
        try
        {
            var result = _inspector.ExtractXfaPackets(tmpFile);
            result.IsSuccess.Should().BeTrue();
            result.Value.Should().BeEmpty();
        }
        finally { File.Delete(tmpFile); }
    }

    [Fact]
    public void ExtractXfaPackets_ExtractsPacket_WhenXmlPresent()
    {
        var tmpFile = Path.GetTempFileName();
        File.WriteAllBytes(tmpFile, CreatePdfWithEmbeddedXfa());
        try
        {
            var result = _inspector.ExtractXfaPackets(tmpFile);
            result.IsSuccess.Should().BeTrue();
            result.Value.Should().NotBeEmpty();
            result.Value!.Should().Contain(p => p.Content.Contains("<template"));
        }
        finally { File.Delete(tmpFile); }
    }

    private static byte[] CreateMinimalPdf()
    {
        var content = "%PDF-1.4\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n" +
                      "2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n" +
                      "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>\nendobj\n" +
                      "xref\n0 4\n0000000000 65535 f \n0000000009 00000 n \n0000000058 00000 n \n0000000115 00000 n \n" +
                      "trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n185\n%%EOF";
        return Encoding.Latin1.GetBytes(content);
    }

    private static byte[] CreatePdfWithXfaFlag()
    {
        var content = "%PDF-1.4\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R /AcroForm << /XFA 5 0 R >> >>\nendobj\n" +
                      "2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n" +
                      "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>\nendobj\n" +
                      "xref\n0 4\n0000000000 65535 f \n0000000009 00000 n \n0000000081 00000 n \n0000000138 00000 n \n" +
                      "trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n208\n%%EOF";
        return Encoding.Latin1.GetBytes(content);
    }

    private static byte[] CreatePdfWithAcroForm()
    {
        var content = "%PDF-1.4\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [] >> >>\nendobj\n" +
                      "2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n" +
                      "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>\nendobj\n" +
                      "xref\n0 4\n0000000000 65535 f \n0000000009 00000 n \n0000000079 00000 n \n0000000136 00000 n \n" +
                      "trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n206\n%%EOF";
        return Encoding.Latin1.GetBytes(content);
    }

    private static byte[] CreatePdfWithEmbeddedXfa()
    {
        var xfaXml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <xdp:xdp xmlns:xdp="http://ns.adobe.com/xdp/">
              <template xmlns="http://www.xfa.org/schema/xfa-template/3.0/">
                <subform name="form">
                  <field name="name"><ui><textEdit/></ui></field>
                </subform>
              </template>
            </xdp:xdp>
            """;

        var sb = new StringBuilder();
        sb.Append("%PDF-1.4\n");
        sb.Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R /AcroForm << /XFA 5 0 R >> >>\nendobj\n");
        sb.Append("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");
        sb.Append("3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>\nendobj\n");
        sb.Append($"5 0 obj\n<< /Length {xfaXml.Length} >>\nstream\n{xfaXml}\nendstream\nendobj\n");
        sb.Append("xref\n0 4\n0000000000 65535 f \n0000000009 00000 n \n0000000082 00000 n \n0000000139 00000 n \n");
        sb.Append("trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n209\n%%EOF");
        return Encoding.Latin1.GetBytes(sb.ToString());
    }
}
