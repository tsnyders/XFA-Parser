namespace DynamicPdfForms.Model;

public sealed class DynamicFormModel
{
    public string SourceFile { get; set; } = string.Empty;
    public bool HadXfa { get; set; }
    public bool HadAcroForm { get; set; }
    public int PageCount { get; set; }
    public List<FormField> Fields { get; set; } = new();
    public List<FormSubform> Subforms { get; set; } = new();
    public List<FormField> HiddenFields { get; set; } = new();
    public List<FormSubform> HiddenSubforms { get; set; } = new();
    public List<FormSubform> HiddenTables { get; set; } = new();
    public List<FormColumn> HiddenColumns { get; set; } = new();
    public List<ScriptBlock> AllScripts { get; set; } = new();
    public List<ScriptBlock> SupportedCalculations { get; set; } = new();
    public List<ScriptBlock> UnsupportedCalculations { get; set; } = new();
    public List<string> UnsupportedFeatures { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
    public Dictionary<string, string> DatasetValues { get; set; } = new();

    public IEnumerable<FormField> AllFields() => Fields.Concat(HiddenFields);

    public FormField? FindField(string nameOrPath)
    {
        return AllFields().FirstOrDefault(f =>
            f.Name == nameOrPath || f.SomPath == nameOrPath || f.BindRef == nameOrPath);
    }
}
