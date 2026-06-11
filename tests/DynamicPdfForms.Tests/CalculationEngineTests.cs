using DynamicPdfForms.Model;
using DynamicPdfForms.Rules;
using FluentAssertions;
using Xunit;

namespace DynamicPdfForms.Tests;

public sealed class CalculationEngineTests
{
    private readonly CalculationEngine _engine = new();

    [Fact]
    public void RunCalculations_UpdatesFieldValue_ForSupportedScript()
    {
        var model = new DynamicFormModel();
        var qty = new FormField { Name = "quantity", SomPath = "form.quantity", FieldType = FormFieldType.Numeric };
        var price = new FormField { Name = "unitPrice", SomPath = "form.unitPrice", FieldType = FormFieldType.Numeric };
        var total = new FormField
        {
            Name = "total",
            SomPath = "form.total",
            FieldType = FormFieldType.Numeric,
            CalculateScript = "quantity * unitPrice",
        };
        model.Fields.AddRange(new[] { qty, price, total });
        model.AllScripts.Add(new ScriptBlock
        {
            OwnerPath = "form.total",
            ScriptType = "calculate",
            Language = ScriptLanguage.FormCalc,
            RawScript = "quantity * unitPrice",
        });

        var currentValues = new Dictionary<string, string>
        {
            ["quantity"] = "3",
            ["unitPrice"] = "15.00",
        };

        var results = _engine.RunCalculations(model, currentValues);

        total.CurrentValue.Should().NotBeNull();
        double.TryParse(total.CurrentValue, out double val);
        val.Should().BeApproximately(45.0, 0.01);
    }

    [Fact]
    public void RunCalculations_MarksFieldUncertain_ForUnsupportedScript()
    {
        var model = new DynamicFormModel();
        var field = new FormField
        {
            Name = "result",
            SomPath = "form.result",
            CalculateScript = "eval(someJavaScriptExpression())",
        };
        model.Fields.Add(field);
        model.AllScripts.Add(new ScriptBlock
        {
            OwnerPath = "form.result",
            ScriptType = "calculate",
            RawScript = "eval(someJavaScriptExpression())",
        });

        _engine.RunCalculations(model, new Dictionary<string, string>());

        field.HasUnsupportedCalculation.Should().BeTrue();
    }

    [Fact]
    public void RunCalculations_ClassifiesScripts_IntoSupportedUnsupported()
    {
        var model = new DynamicFormModel();
        model.Fields.Add(new FormField { Name = "a", SomPath = "a", CalculateScript = "1 + 2" });
        model.Fields.Add(new FormField { Name = "b", SomPath = "b", CalculateScript = "eval('bad')" });
        model.AllScripts.AddRange(new[]
        {
            new ScriptBlock { OwnerPath = "a", ScriptType = "calculate", RawScript = "1 + 2" },
            new ScriptBlock { OwnerPath = "b", ScriptType = "calculate", RawScript = "eval('bad')" },
        });

        _engine.RunCalculations(model, new Dictionary<string, string>());

        model.SupportedCalculations.Should().HaveCount(1);
        model.UnsupportedCalculations.Should().HaveCount(1);
    }
}
