using System.Text.Json.Serialization;

namespace DynamicPdfForms.Model;

public sealed class FillData
{
    [JsonPropertyName("fields")]
    public Dictionary<string, string> Fields { get; set; } = new();

    [JsonPropertyName("metadata")]
    public Dictionary<string, string> Metadata { get; set; } = new();
}
