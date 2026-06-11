using DynamicPdfForms.Core.Errors;
using DynamicPdfForms.Core.Reports;
using DynamicPdfForms.Model;
using DynamicPdfForms.Pdf;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DynamicPdfForms.Xfa;

public sealed class XfaImportPipeline
{
    private readonly PdfInspector _inspector;
    private readonly XfaParser _parser;
    private readonly ILogger<XfaImportPipeline> _logger;

    public XfaImportPipeline(
        PdfInspector? inspector = null,
        XfaParser? parser = null,
        ILogger<XfaImportPipeline>? logger = null)
    {
        _inspector = inspector ?? new PdfInspector();
        _parser = parser ?? new XfaParser();
        _logger = logger ?? NullLogger<XfaImportPipeline>.Instance;
    }

    public ImportPipelineResult Import(string pdfPath)
    {
        var result = new ImportPipelineResult
        {
            Report = new ImportReport { InputFile = pdfPath },
        };

        // Step 1: Inspect PDF
        var inspectResult = _inspector.InspectFile(pdfPath);
        if (!inspectResult.IsSuccess || inspectResult.Value == null)
        {
            result.Errors.AddRange(inspectResult.Errors);
            return result;
        }

        var inspection = inspectResult.Value;
        result.Inspection = inspection;
        result.Report.HadXfa = inspection.HasXfa;
        result.Report.HadAcroForm = inspection.HasAcroForm;
        result.Report.PageCount = inspection.PageCount;

        if (!inspection.HasXfa)
        {
            result.Report.Warnings.Add("PDF does not contain XFA data.");
            // Still import as AcroForm only
            result.Model = new DynamicFormModel
            {
                SourceFile = pdfPath,
                HadXfa = false,
                HadAcroForm = inspection.HasAcroForm,
                PageCount = inspection.PageCount,
            };
            result.Success = true;
            return result;
        }

        // Step 2: Extract XFA packets
        var xfaResult = _inspector.ExtractXfaPackets(pdfPath);
        if (!xfaResult.IsSuccess || xfaResult.Value == null)
        {
            result.Report.Warnings.Add("Could not extract XFA packets.");
            result.Report.Errors.AddRange(xfaResult.Errors.Select(e => e.Message));
            result.Model = new DynamicFormModel
            {
                SourceFile = pdfPath,
                HadXfa = true,
                HadAcroForm = inspection.HasAcroForm,
                PageCount = inspection.PageCount,
            };
            result.Success = true;
            return result;
        }

        result.XfaPackets = xfaResult.Value;
        result.Report.XfaPacketsFound = result.XfaPackets.Count;
        result.Report.XfaPacketNames.AddRange(result.XfaPackets.Select(p => p.Name));

        // Step 3: Reconstruct XDP XML
        result.ReconstructedXml = _inspector.ReconstructXdpXml(result.XfaPackets);

        if (string.IsNullOrWhiteSpace(result.ReconstructedXml))
        {
            result.Report.Warnings.Add("Could not reconstruct XFA/XDP XML from packets.");
            result.Model = new DynamicFormModel
            {
                SourceFile = pdfPath,
                HadXfa = true,
                HadAcroForm = inspection.HasAcroForm,
                PageCount = inspection.PageCount,
            };
            result.Success = true;
            return result;
        }

        // Step 4: Parse XFA XML
        var parseResult = _parser.Parse(result.ReconstructedXml, pdfPath);
        if (!parseResult.IsSuccess || parseResult.Value == null)
        {
            result.Report.Errors.AddRange(parseResult.Errors.Select(e => e.Message));
            result.Model = new DynamicFormModel
            {
                SourceFile = pdfPath,
                HadXfa = true,
                HadAcroForm = inspection.HasAcroForm,
                PageCount = inspection.PageCount,
            };
            result.Success = true;
            return result;
        }

        result.Model = parseResult.Value;
        result.Model.SourceFile = pdfPath;
        result.Model.HadXfa = true;
        result.Model.HadAcroForm = inspection.HasAcroForm;
        result.Model.PageCount = inspection.PageCount;

        // Add warnings from parse
        result.Report.Warnings.AddRange(parseResult.Errors
            .Where(e => e.Severity == ErrorSeverity.Warning)
            .Select(e => e.Message));

        // Populate report
        result.Report.FieldsFound = result.Model.Fields.Count + result.Model.HiddenFields.Count;
        result.Report.VisibleFieldsFound = result.Model.Fields.Count;
        result.Report.HiddenFieldsFound = result.Model.HiddenFields.Count;
        result.Report.HiddenTablesFound = result.Model.HiddenTables.Count;
        result.Report.HiddenColumnsFound = result.Model.HiddenColumns.Count;
        result.Report.HiddenSubformsFound = result.Model.HiddenSubforms.Count;
        result.Report.CalculationsFound = result.Model.AllScripts.Count(s => s.ScriptType == "calculate");
        result.Report.UnsupportedFeatures.AddRange(result.Model.UnsupportedFeatures);

        result.Success = true;
        return result;
    }
}

public sealed class ImportPipelineResult
{
    public bool Success { get; set; }
    public ImportReport Report { get; set; } = new();
    public PdfInspectionResult? Inspection { get; set; }
    public List<XfaPacket> XfaPackets { get; set; } = new();
    public string ReconstructedXml { get; set; } = string.Empty;
    public DynamicFormModel? Model { get; set; }
    public List<DynPdfError> Errors { get; set; } = new();
}
