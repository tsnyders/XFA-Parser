namespace DynamicPdfForms.Model;

public sealed class FormSubform
{
    public string Name { get; set; } = string.Empty;
    public string SomPath { get; set; } = string.Empty;
    public FieldPresence Presence { get; set; }
    public bool IsTable { get; set; }
    public bool IsRepeating { get; set; }
    public int? MinOccur { get; set; }
    public int? MaxOccur { get; set; }
    public List<FormField> Fields { get; set; } = new();
    public List<FormSubform> Children { get; set; } = new();
    public List<FormColumn> Columns { get; set; } = new();
    public List<ScriptBlock> Scripts { get; set; } = new();
}
