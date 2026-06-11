using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using DynamicPdfForms.Core;
using DynamicPdfForms.Model;

namespace DynamicPdfForms.Export;

public sealed class DynamicPackageBuilder
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public DynamicPackage Build(
        DynamicFormModel model,
        List<XfaPacketInfo> xfaPackets,
        Dictionary<string, string> currentData,
        string sourcePdfPath)
    {
        string fingerprint;
        try { fingerprint = ComputeFileFingerprint(sourcePdfPath); }
        catch { fingerprint = "unknown"; }

        return new DynamicPackage
        {
            FormatName = ToolVersion.FormatName,
            FormatVersion = ToolVersion.FormatVersion,
            SourcePdfFingerprint = fingerprint,
            SourceHadXfa = model.HadXfa,
            ExtractedXfaPackets = xfaPackets,
            NormalizedFormModel = model,
            CurrentData = currentData,
            HiddenFields = model.HiddenFields,
            HiddenTables = model.HiddenTables,
            HiddenColumns = model.HiddenColumns,
            HiddenSubforms = model.HiddenSubforms,
            Calculations = model.AllScripts.Where(s => s.ScriptType == "calculate").ToList(),
            Validations = model.AllScripts.Where(s => s.ScriptType == "validate").ToList(),
            UnsupportedFeatures = model.UnsupportedFeatures,
            ImportWarnings = model.Warnings,
            ExportWarnings = new List<string>(),
            CreatedAt = DateTime.UtcNow,
            ModifiedAt = DateTime.UtcNow,
            ToolVersion = ToolVersion.Version,
        };
    }

    public string Serialize(DynamicPackage package) =>
        JsonSerializer.Serialize(package, JsonOpts);

    public DynamicPackage? Deserialize(string json)
    {
        try { return JsonSerializer.Deserialize<DynamicPackage>(json, JsonOpts); }
        catch { return null; }
    }

    private static string ComputeFileFingerprint(string filePath)
    {
        if (!File.Exists(filePath)) return "missing";
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(filePath);
        var hash = sha.ComputeHash(stream);
        return Convert.ToHexString(hash).ToLowerInvariant()[..16];
    }
}
