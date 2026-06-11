using System.Text.Json.Serialization;

namespace DynamicPdfForms.Model;

public sealed class DynamicPackage
{
    public string FormatName { get; set; } = "DynamicPdfForms";
    public string FormatVersion { get; set; } = "1.0";
    public string SourcePdfFingerprint { get; set; } = string.Empty;
    public bool SourceHadXfa { get; set; }
    public List<XfaPacketInfo> ExtractedXfaPackets { get; set; } = new();
    public DynamicFormModel? NormalizedFormModel { get; set; }
    public Dictionary<string, string> CurrentData { get; set; } = new();
    public List<FormField> HiddenFields { get; set; } = new();
    public List<FormSubform> HiddenTables { get; set; } = new();
    public List<FormColumn> HiddenColumns { get; set; } = new();
    public List<FormSubform> HiddenSubforms { get; set; } = new();
    public List<ScriptBlock> Calculations { get; set; } = new();
    public List<ScriptBlock> Validations { get; set; } = new();
    public List<string> UnsupportedFeatures { get; set; } = new();
    public List<string> ImportWarnings { get; set; } = new();
    public List<string> ExportWarnings { get; set; } = new();
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ModifiedAt { get; set; } = DateTime.UtcNow;
    public string ToolVersion { get; set; } = "0.1.0-mvp";
}

public sealed class XfaPacketInfo
{
    public string Name { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public int SizeBytes { get; set; }
}
