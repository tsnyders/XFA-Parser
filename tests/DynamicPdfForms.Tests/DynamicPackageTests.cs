using DynamicPdfForms.Export;
using DynamicPdfForms.Model;
using FluentAssertions;
using System.Text.Json;
using Xunit;

namespace DynamicPdfForms.Tests;

public sealed class DynamicPackageTests
{
    private readonly DynamicPackageBuilder _builder = new();

    [Fact]
    public void Build_CreatesPackageWithCorrectFormat()
    {
        var model = new DynamicFormModel { HadXfa = true, HadAcroForm = false };
        var tmpPdf = Path.GetTempFileName();
        File.WriteAllText(tmpPdf, "%PDF-1.4 dummy");
        try
        {
            var package = _builder.Build(model, new List<XfaPacketInfo>(), new Dictionary<string, string>(), tmpPdf);
            package.FormatName.Should().Be("DynamicPdfForms");
            package.FormatVersion.Should().Be("1.0");
            package.ToolVersion.Should().NotBeNullOrEmpty();
        }
        finally { File.Delete(tmpPdf); }
    }

    [Fact]
    public void Serialize_ProducesValidJson()
    {
        var model = new DynamicFormModel();
        var tmpPdf = Path.GetTempFileName();
        File.WriteAllText(tmpPdf, "%PDF-1.4 dummy");
        try
        {
            var package = _builder.Build(model, new List<XfaPacketInfo>(), new Dictionary<string, string>(), tmpPdf);
            var json = _builder.Serialize(package);
            json.Should().NotBeNullOrEmpty();
            // Should be valid JSON
            var act = () => JsonDocument.Parse(json);
            act.Should().NotThrow();
        }
        finally { File.Delete(tmpPdf); }
    }

    [Fact]
    public void Deserialize_RoundTripsPackage()
    {
        var model = new DynamicFormModel { HadXfa = true };
        model.Fields.Add(new FormField { Name = "testField", SomPath = "form.testField" });

        var tmpPdf = Path.GetTempFileName();
        File.WriteAllText(tmpPdf, "%PDF-1.4 dummy");
        try
        {
            var package = _builder.Build(model, new List<XfaPacketInfo>(),
                new Dictionary<string, string> { ["testField"] = "testValue" }, tmpPdf);
            var json = _builder.Serialize(package);
            var deserialized = _builder.Deserialize(json);

            deserialized.Should().NotBeNull();
            deserialized!.SourceHadXfa.Should().BeTrue();
            deserialized.CurrentData.Should().ContainKey("testField");
            deserialized.CurrentData["testField"].Should().Be("testValue");
        }
        finally { File.Delete(tmpPdf); }
    }

    [Fact]
    public void Package_ContainsHiddenFields()
    {
        var model = new DynamicFormModel();
        model.HiddenFields.Add(new FormField { Name = "hiddenField", Presence = FieldPresence.Hidden });

        var tmpPdf = Path.GetTempFileName();
        File.WriteAllText(tmpPdf, "%PDF-1.4 dummy");
        try
        {
            var package = _builder.Build(model, new List<XfaPacketInfo>(), new Dictionary<string, string>(), tmpPdf);
            package.HiddenFields.Should().Contain(f => f.Name == "hiddenField");
        }
        finally { File.Delete(tmpPdf); }
    }
}
