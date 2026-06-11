namespace DynamicPdfForms.Model;

public sealed class ScriptBlock
{
    public string OwnerPath { get; set; } = string.Empty;
    public string ScriptType { get; set; } = string.Empty; // "calculate", "validate", "event"
    public ScriptLanguage Language { get; set; }
    public string RawScript { get; set; } = string.Empty;
    public bool IsSupported { get; set; }
    public string? TranslatedExpression { get; set; }
    public string? UnsupportedReason { get; set; }
}
