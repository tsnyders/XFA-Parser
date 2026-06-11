using System.Text.Json.Serialization;

namespace DynamicPdfForms.Model;

public sealed class FormField
{
    public string Name { get; set; } = string.Empty;
    public string SomPath { get; set; } = string.Empty;
    public string BindRef { get; set; } = string.Empty;
    public string? Caption { get; set; }
    public FormFieldType FieldType { get; set; }
    public FieldPresence Presence { get; set; }
    public string? DefaultValue { get; set; }
    public string? CurrentValue { get; set; }
    public string? DatasetValue { get; set; }
    public bool IsRequired { get; set; }
    public bool IsReadOnly { get; set; }
    public List<string> AllowedValues { get; set; } = new();
    public List<ScriptBlock> Scripts { get; set; } = new();
    public string? CalculateScript { get; set; }
    public bool HasUnsupportedCalculation { get; set; }
    public string? FontFamily { get; set; }
    public double? FontSize { get; set; }
    // PDF widget rectangle if available: x, y, w, h in page coords
    public double? RectX { get; set; }
    public double? RectY { get; set; }
    public double? RectW { get; set; }
    public double? RectH { get; set; }
    public int? PageNumber { get; set; }
    // XFA layout position
    public double? XfaX { get; set; }
    public double? XfaY { get; set; }
    public double? XfaWidth { get; set; }
    public double? XfaHeight { get; set; }
}
