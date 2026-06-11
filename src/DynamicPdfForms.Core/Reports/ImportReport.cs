using System.Text.Json.Serialization;

namespace DynamicPdfForms.Core.Reports;

public sealed class ImportReport
{
    public string InputFile { get; set; } = string.Empty;
    public bool HadAcroForm { get; set; }
    public bool HadXfa { get; set; }
    public int PageCount { get; set; }
    public int XfaPacketsFound { get; set; }
    public int FieldsFound { get; set; }
    public int VisibleFieldsFound { get; set; }
    public int HiddenFieldsFound { get; set; }
    public int HiddenTablesFound { get; set; }
    public int HiddenColumnsFound { get; set; }
    public int HiddenSubformsFound { get; set; }
    public int CalculationsFound { get; set; }
    public List<string> XfaPacketNames { get; set; } = new();
    public List<string> UnsupportedFeatures { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
    public List<string> Errors { get; set; } = new();
}

public sealed class ExportReport
{
    public string InputFile { get; set; } = string.Empty;
    public string OutputFile { get; set; } = string.Empty;
    public int PageCountBefore { get; set; }
    public int PageCountAfter { get; set; }
    public bool HadXfa { get; set; }
    public bool HadAcroForm { get; set; }
    public int XfaPacketsFound { get; set; }
    public int FieldsFound { get; set; }
    public int VisibleFieldsFound { get; set; }
    public int HiddenFieldsFound { get; set; }
    public int HiddenTablesFound { get; set; }
    public int HiddenColumnsFound { get; set; }
    public int HiddenSubformsFound { get; set; }
    public int CalculationsFound { get; set; }
    public int CalculationsSupported { get; set; }
    public int CalculationsUnsupported { get; set; }
    public int ValuesApplied { get; set; }
    public int ValuesNotApplied { get; set; }
    public List<string> VisualOverlayWarnings { get; set; } = new();
    public List<string> UnsupportedFeatures { get; set; } = new();
    public List<string> FatalErrors { get; set; } = new();
    public List<string> NonFatalWarnings { get; set; } = new();
    public bool DynamicPackageEmbedded { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
