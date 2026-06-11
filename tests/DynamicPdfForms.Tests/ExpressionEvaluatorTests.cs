using DynamicPdfForms.Rules;
using FluentAssertions;
using Xunit;

namespace DynamicPdfForms.Tests;

public sealed class ExpressionEvaluatorTests
{
    private readonly ExpressionEvaluator _evaluator = new();

    private EvaluationResult Eval(string expr, Dictionary<string, string>? values = null)
        => _evaluator.Evaluate(expr, new EvaluationContext(values));

    [Fact]
    public void Addition_ReturnsCorrectResult()
    {
        var result = Eval("1 + 2");
        result.Success.Should().BeTrue();
        result.Value.Should().Be("3");
    }

    [Fact]
    public void Subtraction_ReturnsCorrectResult()
    {
        var result = Eval("10 - 3");
        result.Success.Should().BeTrue();
        result.Value.Should().Be("7");
    }

    [Fact]
    public void Multiplication_ReturnsCorrectResult()
    {
        var result = Eval("4 * 5");
        result.Success.Should().BeTrue();
        result.Value.Should().Be("20");
    }

    [Fact]
    public void Division_ReturnsCorrectResult()
    {
        var result = Eval("10 / 4");
        result.Success.Should().BeTrue();
        double.TryParse(result.Value, out double val);
        val.Should().BeApproximately(2.5, 0.001);
    }

    [Fact]
    public void Parentheses_AreEvaluatedFirst()
    {
        var result = Eval("(2 + 3) * 4");
        result.Success.Should().BeTrue();
        result.Value.Should().Be("20");
    }

    [Fact]
    public void FieldReference_ResolvesFromContext()
    {
        var result = Eval("quantity", new Dictionary<string, string> { ["quantity"] = "5" });
        result.Success.Should().BeTrue();
        result.Value.Should().Be("5");
    }

    [Fact]
    public void FieldReference_InArithmetic_Works()
    {
        var result = Eval("quantity * unitPrice",
            new Dictionary<string, string> { ["quantity"] = "3", ["unitPrice"] = "10.5" });
        result.Success.Should().BeTrue();
        double.TryParse(result.Value, out double val);
        val.Should().BeApproximately(31.5, 0.001);
    }

    [Fact]
    public void SumFunction_CalculatesTotal()
    {
        var result = Eval("sum(1, 2, 3, 4)");
        result.Success.Should().BeTrue();
        result.Value.Should().Be("10");
    }

    [Fact]
    public void IfThenElse_TakesCorrectBranch()
    {
        var result = Eval("if 5 > 3 then \"yes\" else \"no\" endif");
        result.Success.Should().BeTrue();
        result.Value.Should().Be("yes");
    }

    [Fact]
    public void UnsupportedFunction_ReturnsNotSupported()
    {
        var result = Eval("eval(\"something\")");
        result.Success.Should().BeFalse();
    }

    [Fact]
    public void StringLiteral_ReturnedCorrectly()
    {
        var result = Eval("\"hello world\"");
        result.Success.Should().BeTrue();
        result.Value.Should().Be("hello world");
    }

    [Fact]
    public void Comparison_Equal()
    {
        var result = Eval("5 = 5");
        result.Success.Should().BeTrue();
    }

    [Fact]
    public void EmptyExpression_ReturnsFalse()
    {
        var result = Eval("");
        result.Success.Should().BeFalse();
    }

    [Fact]
    public void Null_FieldReference_ReturnsEmpty()
    {
        var result = Eval("nonexistentField");
        // Should succeed but return null/empty
        result.Success.Should().BeTrue();
    }

    [Fact]
    public void RoundFunction_Works()
    {
        var result = Eval("round(3.14159, 2)");
        result.Success.Should().BeTrue();
        result.Value.Should().Be("3.14");
    }

    [Fact]
    public void StrFunction_ConvertToString()
    {
        var result = Eval("str(42)");
        result.Success.Should().BeTrue();
        result.Value.Should().Be("42");
    }
}
