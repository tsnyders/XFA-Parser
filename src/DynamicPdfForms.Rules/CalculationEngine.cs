using DynamicPdfForms.Model;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DynamicPdfForms.Rules;

public sealed class CalculationResult
{
    public string FieldPath { get; set; } = string.Empty;
    public string? NewValue { get; set; }
    public bool Succeeded { get; set; }
    public bool WasUnsupported { get; set; }
    public string? ErrorOrReason { get; set; }
}

public sealed class CalculationEngine
{
    private readonly ExpressionEvaluator _evaluator = new();
    private readonly ILogger<CalculationEngine> _logger;

    public CalculationEngine(ILogger<CalculationEngine>? logger = null)
        => _logger = logger ?? NullLogger<CalculationEngine>.Instance;

    public List<CalculationResult> RunCalculations(DynamicFormModel model, Dictionary<string, string> currentValues)
    {
        var results = new List<CalculationResult>();
        var ctx = new EvaluationContext(new Dictionary<string, string>(currentValues, StringComparer.OrdinalIgnoreCase));

        // Apply dataset values
        foreach (var kv in model.DatasetValues)
            ctx.SetValue(kv.Key, kv.Value);

        // First pass: evaluate supported calculations
        foreach (var field in model.AllFields())
        {
            if (field.CalculateScript == null) continue;

            var result = new CalculationResult { FieldPath = field.SomPath };
            var evalResult = _evaluator.Evaluate(field.CalculateScript, ctx);

            if (evalResult.Success)
            {
                result.Succeeded = true;
                result.NewValue = evalResult.Value;
                ctx.SetValue(field.SomPath, evalResult.Value ?? "");
                ctx.SetValue(field.Name, evalResult.Value ?? "");
                field.CurrentValue = evalResult.Value;
                _logger.LogDebug("Calculated {Field} = {Value}", field.SomPath, evalResult.Value);
            }
            else
            {
                result.WasUnsupported = true;
                result.ErrorOrReason = evalResult.Error;
                field.HasUnsupportedCalculation = true;
                _logger.LogDebug("Unsupported calculation for {Field}: {Error}", field.SomPath, evalResult.Error);
            }

            results.Add(result);
        }

        // Second pass: update model.SupportedCalculations and UnsupportedCalculations
        model.SupportedCalculations.Clear();
        model.UnsupportedCalculations.Clear();
        foreach (var script in model.AllScripts.Where(s => s.ScriptType == "calculate"))
        {
            var evalResult = _evaluator.Evaluate(script.RawScript, ctx);
            script.IsSupported = evalResult.Success;
            script.UnsupportedReason = evalResult.Error;
            if (evalResult.Success)
                model.SupportedCalculations.Add(script);
            else
                model.UnsupportedCalculations.Add(script);
        }

        return results;
    }
}
