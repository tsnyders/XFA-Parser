namespace DynamicPdfForms.Model;

public sealed class FormColumn
{
    public string Name { get; set; } = string.Empty;
    public FieldPresence Presence { get; set; }
    public double? Width { get; set; }
    public List<FormField> Fields { get; set; } = new();
}
