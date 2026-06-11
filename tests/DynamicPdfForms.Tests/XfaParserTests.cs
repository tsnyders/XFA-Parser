using DynamicPdfForms.Model;
using DynamicPdfForms.Xfa;
using FluentAssertions;
using Xunit;

namespace DynamicPdfForms.Tests;

public sealed class XfaParserTests
{
    private readonly XfaParser _parser = new();

    private const string MinimalXfaTemplate = """
        <?xml version="1.0" encoding="UTF-8"?>
        <xdp:xdp xmlns:xdp="http://ns.adobe.com/xdp/">
          <template xmlns="http://www.xfa.org/schema/xfa-template/3.0/">
            <subform name="root">
              <subform name="page1">
                <field name="customerName">
                  <ui><textEdit/></ui>
                  <caption><value><text>Customer Name</text></value></caption>
                  <value><text>Alice</text></value>
                  <bind ref="$data.customerName"/>
                </field>
                <field name="amount" presence="visible">
                  <ui><numericEdit/></ui>
                  <caption><value><text>Amount</text></value></caption>
                  <value><text>100</text></value>
                  <calculate>
                    <script contentType="application/x-formcalc">quantity * unitPrice</script>
                  </calculate>
                </field>
                <field name="hiddenRef" presence="hidden">
                  <ui><textEdit/></ui>
                  <value><text>secret</text></value>
                </field>
              </subform>
              <subform name="hiddenSection" presence="invisible">
                <field name="internalNote">
                  <ui><textEdit/></ui>
                </field>
              </subform>
            </subform>
          </template>
          <datasets xmlns="http://www.xfa.org/schema/xfa-data/1.0/">
            <data>
              <customerName>Bob</customerName>
              <amount>250</amount>
            </data>
          </datasets>
        </xdp:xdp>
        """;

    [Fact]
    public void Parse_ReturnsSuccess_ForValidXfa()
    {
        var result = _parser.Parse(MinimalXfaTemplate);
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().NotBeNull();
    }

    [Fact]
    public void Parse_ExtractsVisibleFields()
    {
        var result = _parser.Parse(MinimalXfaTemplate);
        result.Value!.Fields.Should().HaveCountGreaterThanOrEqualTo(1);
        result.Value.Fields.Should().Contain(f => f.Name == "customerName");
    }

    [Fact]
    public void Parse_ExtractsHiddenFields()
    {
        var result = _parser.Parse(MinimalXfaTemplate);
        result.Value!.HiddenFields.Should().Contain(f => f.Name == "hiddenRef");
        result.Value.HiddenFields.Any(f => f.Presence == FieldPresence.Hidden).Should().BeTrue();
    }

    [Fact]
    public void Parse_ExtractsHiddenSubforms()
    {
        var result = _parser.Parse(MinimalXfaTemplate);
        result.Value!.HiddenSubforms.Should().Contain(s => s.Name == "hiddenSection");
    }

    [Fact]
    public void Parse_ExtractsCaptions()
    {
        var result = _parser.Parse(MinimalXfaTemplate);
        var field = result.Value!.Fields.FirstOrDefault(f => f.Name == "customerName");
        field.Should().NotBeNull();
        field!.Caption.Should().Be("Customer Name");
    }

    [Fact]
    public void Parse_ExtractsDefaultValues()
    {
        var result = _parser.Parse(MinimalXfaTemplate);
        var field = result.Value!.Fields.FirstOrDefault(f => f.Name == "customerName");
        field!.DefaultValue.Should().Be("Alice");
    }

    [Fact]
    public void Parse_ExtractsBindRef()
    {
        var result = _parser.Parse(MinimalXfaTemplate);
        var field = result.Value!.Fields.FirstOrDefault(f => f.Name == "customerName");
        field!.BindRef.Should().Be("$data.customerName");
    }

    [Fact]
    public void Parse_ExtractsCalculations()
    {
        var result = _parser.Parse(MinimalXfaTemplate);
        var calcScripts = result.Value!.AllScripts.Where(s => s.ScriptType == "calculate").ToList();
        calcScripts.Should().NotBeEmpty();
        calcScripts.Should().Contain(s => s.RawScript.Contains("quantity"));
    }

    [Fact]
    public void Parse_ExtractsDatasetValues()
    {
        var result = _parser.Parse(MinimalXfaTemplate);
        result.Value!.DatasetValues.Should().ContainKey("data.customerName");
        result.Value.DatasetValues["data.customerName"].Should().Be("Bob");
    }

    [Fact]
    public void Parse_ReturnsFailure_ForEmptyXml()
    {
        var result = _parser.Parse("");
        result.IsSuccess.Should().BeFalse();
    }

    [Fact]
    public void Parse_DetectsFieldType_Checkbox()
    {
        var xml = """
            <?xml version="1.0"?>
            <xdp:xdp xmlns:xdp="http://ns.adobe.com/xdp/">
              <template xmlns="http://www.xfa.org/schema/xfa-template/3.0/">
                <subform name="form">
                  <field name="agree"><ui><checkButton/></ui></field>
                </subform>
              </template>
            </xdp:xdp>
            """;
        var result = _parser.Parse(xml);
        result.Value!.Fields.FirstOrDefault(f => f.Name == "agree")?.FieldType
            .Should().Be(FormFieldType.Checkbox);
    }

    [Fact]
    public void Parse_HandlesRepeatingSubform()
    {
        var xml = """
            <?xml version="1.0"?>
            <xdp:xdp xmlns:xdp="http://ns.adobe.com/xdp/">
              <template xmlns="http://www.xfa.org/schema/xfa-template/3.0/">
                <subform name="form">
                  <subform name="items">
                    <occur min="0" max="-1"/>
                    <field name="itemName"><ui><textEdit/></ui></field>
                  </subform>
                </subform>
              </template>
            </xdp:xdp>
            """;
        var result = _parser.Parse(xml);
        var items = result.Value!.Subforms.FirstOrDefault(s => s.Name == "items");
        items.Should().NotBeNull();
        items!.IsRepeating.Should().BeTrue();
    }
}
