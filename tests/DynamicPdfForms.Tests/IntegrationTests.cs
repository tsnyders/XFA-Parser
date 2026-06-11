using DynamicPdfForms.Export;
using DynamicPdfForms.Model;
using DynamicPdfForms.Pdf;
using DynamicPdfForms.Rules;
using DynamicPdfForms.Xfa;
using FluentAssertions;
using System.Text;
using System.Text.Json;
using Xunit;

namespace DynamicPdfForms.Tests;

public sealed class IntegrationTests
{
    private static byte[] BuildSampleXfaPdf()
    {
        var xfaXml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <xdp:xdp xmlns:xdp="http://ns.adobe.com/xdp/">
              <template xmlns="http://www.xfa.org/schema/xfa-template/3.0/">
                <subform name="form">
                  <field name="invoiceNumber">
                    <ui><textEdit/></ui>
                    <caption><value><text>Invoice #</text></value></caption>
                    <bind ref="$data.invoiceNumber"/>
                  </field>
                  <field name="customerName">
                    <ui><textEdit/></ui>
                    <caption><value><text>Customer</text></value></caption>
                  </field>
                  <field name="quantity">
                    <ui><numericEdit/></ui>
                    <value><text>1</text></value>
                  </field>
                  <field name="unitPrice">
                    <ui><numericEdit/></ui>
                    <value><text>0</text></value>
                  </field>
                  <field name="total">
                    <ui><numericEdit/></ui>
                    <calculate>
                      <script contentType="application/x-formcalc">quantity * unitPrice</script>
                    </calculate>
                  </field>
                  <field name="internalCode" presence="hidden">
                    <ui><textEdit/></ui>
                    <value><text>INTERNAL-001</text></value>
                  </field>
                  <subform name="hiddenSection" presence="invisible">
                    <field name="auditLog"><ui><textEdit/></ui></field>
                  </subform>
                </subform>
              </template>
              <datasets xmlns="http://www.xfa.org/schema/xfa-data/1.0/">
                <data>
                  <invoiceNumber>INV-2024-001</invoiceNumber>
                </data>
              </datasets>
            </xdp:xdp>
            """;

        var sb = new StringBuilder();
        sb.Append("%PDF-1.4\n");
        sb.Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R /AcroForm << /XFA 5 0 R >> >>\nendobj\n");
        sb.Append("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");
        sb.Append("3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>\nendobj\n");
        sb.Append($"5 0 obj\n<< /Length {xfaXml.Length} >>\nstream\n{xfaXml}\nendstream\nendobj\n");
        sb.Append("xref\n0 6\n0000000000 65535 f \n");
        sb.Append("0000000009 00000 n \n0000000082 00000 n \n0000000139 00000 n \n0000000209 00000 n \n0000000265 00000 n \n");
        sb.Append("trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n300\n%%EOF");
        return Encoding.Latin1.GetBytes(sb.ToString());
    }

    [Fact]
    public void FullPipeline_InspectExtractFillExport_Succeeds()
    {
        var tmpInput = Path.GetTempFileName() + ".pdf";
        var tmpOutput = Path.GetTempFileName() + ".pdf";
        File.WriteAllBytes(tmpInput, BuildSampleXfaPdf());

        try
        {
            // Import
            var inspector = new PdfInspector();
            var pipeline = new XfaImportPipeline(inspector);
            var importResult = pipeline.Import(tmpInput);

            importResult.Success.Should().BeTrue();
            importResult.Model.Should().NotBeNull();
            importResult.Report.HadXfa.Should().BeTrue();
            importResult.Model!.Fields.Count.Should().BeGreaterThan(0);
            importResult.Model.HiddenFields.Count.Should().BeGreaterThan(0, "hidden field 'internalCode' should be found");

            // Fill
            var fillValues = new Dictionary<string, string>
            {
                ["invoiceNumber"] = "INV-2024-999",
                ["customerName"] = "Acme Corp",
                ["quantity"] = "5",
                ["unitPrice"] = "20.00",
            };

            var calcEngine = new CalculationEngine();
            calcEngine.RunCalculations(importResult.Model, fillValues);

            // Export
            var exporter = new PdfExporter();
            var xfaPackets = importResult.XfaPackets
                .Select(p => new XfaPacketInfo { Name = p.Name, Content = p.Content, SizeBytes = p.Content.Length })
                .ToList();
            var exportResult = exporter.Export(tmpInput, tmpOutput, importResult.Model, fillValues, xfaPackets);

            exportResult.IsSuccess.Should().BeTrue();
            File.Exists(tmpOutput).Should().BeTrue();
            new FileInfo(tmpOutput).Length.Should().BeGreaterThan(100);

            // Validate output is readable PDF
            var validateResult = inspector.InspectFile(tmpOutput);
            validateResult.IsSuccess.Should().BeTrue();
            validateResult.Value!.IsValidPdf.Should().BeTrue();

            // Check dynamic package exists in output
            var outputBytes = File.ReadAllBytes(tmpOutput);
            var outputText = Encoding.Latin1.GetString(outputBytes);
            outputText.Contains("dynamic-form-package").Should().BeTrue();
        }
        finally
        {
            if (File.Exists(tmpInput)) File.Delete(tmpInput);
            if (File.Exists(tmpOutput)) File.Delete(tmpOutput);
        }
    }

    [Fact]
    public void HiddenFields_ArePreserved_InDynamicPackage()
    {
        var tmpInput = Path.GetTempFileName() + ".pdf";
        var tmpOutput = Path.GetTempFileName() + ".pdf";
        File.WriteAllBytes(tmpInput, BuildSampleXfaPdf());

        try
        {
            var inspector = new PdfInspector();
            var pipeline = new XfaImportPipeline(inspector);
            var importResult = pipeline.Import(tmpInput);
            var model = importResult.Model!;

            var packageBuilder = new DynamicPackageBuilder();
            var xfaPackets = importResult.XfaPackets
                .Select(p => new XfaPacketInfo { Name = p.Name, Content = p.Content, SizeBytes = p.Content.Length })
                .ToList();
            var package = packageBuilder.Build(model, xfaPackets, new Dictionary<string, string>(), tmpInput);

            package.HiddenFields.Should().Contain(f => f.Name == "internalCode");
            package.HiddenSubforms.Should().Contain(s => s.Name == "hiddenSection");
        }
        finally
        {
            if (File.Exists(tmpInput)) File.Delete(tmpInput);
            if (File.Exists(tmpOutput)) File.Delete(tmpOutput);
        }
    }

    [Fact]
    public void XfaParser_ExtractsCorrectFieldCount_FromSamplePdf()
    {
        var tmpFile = Path.GetTempFileName() + ".pdf";
        File.WriteAllBytes(tmpFile, BuildSampleXfaPdf());
        try
        {
            var inspector = new PdfInspector();
            var packets = inspector.ExtractXfaPackets(tmpFile);
            packets.IsSuccess.Should().BeTrue();
            packets.Value!.Count.Should().BeGreaterThan(0);

            var xml = inspector.ReconstructXdpXml(packets.Value);
            var parser = new XfaParser();
            var model = parser.Parse(xml);

            model.IsSuccess.Should().BeTrue();
            // Should have visible fields
            model.Value!.Fields.Should().NotBeEmpty();
            // Should have hidden field
            model.Value.HiddenFields.Should().Contain(f => f.Name == "internalCode");
        }
        finally { if (File.Exists(tmpFile)) File.Delete(tmpFile); }
    }
}
