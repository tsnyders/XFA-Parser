using System.CommandLine;
using System.Text.Json;
using DynamicPdfForms.Core;
using DynamicPdfForms.Core.Reports;
using DynamicPdfForms.Export;
using DynamicPdfForms.Model;
using DynamicPdfForms.Pdf;
using DynamicPdfForms.Rules;
using DynamicPdfForms.Xfa;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;

var loggerFactory = LoggerFactory.Create(b => b
    .AddConsole(o => o.FormatterName = "simple")
    .SetMinimumLevel(LogLevel.Warning));

var rootCmd = new RootCommand("dynpdf - Dynamic PDF Forms CLI tool");

// ── inspect ──────────────────────────────────────────────────────────────────
var inspectCmd = new Command("inspect", "Inspect a PDF file for XFA and AcroForm content");
var inspectFile = new Argument<FileInfo>("input", "Input PDF file");
var inspectJson = new Option<bool>("--json", "Output as JSON");
inspectCmd.AddArgument(inspectFile);
inspectCmd.AddOption(inspectJson);
inspectCmd.SetHandler((FileInfo file, bool json) =>
{
    var inspector = new PdfInspector(loggerFactory.CreateLogger<PdfInspector>());
    var pipeline = new XfaImportPipeline(inspector, null, loggerFactory.CreateLogger<XfaImportPipeline>());
    var result = pipeline.Import(file.FullName);

    if (json)
    {
        Console.WriteLine(JsonSerializer.Serialize(result.Report, new JsonSerializerOptions { WriteIndented = true }));
        return;
    }

    Console.WriteLine($"File:              {file.Name}");
    Console.WriteLine($"Valid PDF:         {result.Inspection?.IsValidPdf ?? false}");
    Console.WriteLine($"PDF Version:       {result.Inspection?.PdfVersion ?? "unknown"}");
    Console.WriteLine($"File Size:         {result.Inspection?.FileSizeBytes ?? 0:N0} bytes");
    Console.WriteLine($"Pages:             {result.Report.PageCount}");
    Console.WriteLine($"Has AcroForm:      {result.Report.HadAcroForm}");
    Console.WriteLine($"Has XFA:           {result.Report.HadXfa}");
    Console.WriteLine($"XFA Packets:       {result.Report.XfaPacketsFound}");
    if (result.Report.XfaPacketNames.Count > 0)
        Console.WriteLine($"Packet Names:      {string.Join(", ", result.Report.XfaPacketNames)}");
    Console.WriteLine($"Fields:            {result.Report.FieldsFound}");
    Console.WriteLine($"Visible Fields:    {result.Report.VisibleFieldsFound}");
    Console.WriteLine($"Hidden Fields:     {result.Report.HiddenFieldsFound}");
    Console.WriteLine($"Hidden Tables:     {result.Report.HiddenTablesFound}");
    Console.WriteLine($"Hidden Columns:    {result.Report.HiddenColumnsFound}");
    Console.WriteLine($"Hidden Subforms:   {result.Report.HiddenSubformsFound}");
    Console.WriteLine($"Calculations:      {result.Report.CalculationsFound}");
    Console.WriteLine($"Unsupported:       {result.Report.UnsupportedFeatures.Count}");
    if (result.Report.Warnings.Count > 0)
    {
        Console.WriteLine("Warnings:");
        foreach (var w in result.Report.Warnings) Console.WriteLine($"  ! {w}");
    }
    if (result.Errors.Count > 0)
    {
        Console.WriteLine("Errors:");
        foreach (var e in result.Errors) Console.WriteLine($"  X {e.Message}");
    }
}, inspectFile, inspectJson);
rootCmd.AddCommand(inspectCmd);

// ── extract-xfa ───────────────────────────────────────────────────────────────
var extractCmd = new Command("extract-xfa", "Extract XFA XML from a PDF");
var extractFile = new Argument<FileInfo>("input", "Input PDF file");
var extractOut = new Option<FileInfo?>("--out", "Output XML file path");
extractCmd.AddArgument(extractFile);
extractCmd.AddOption(extractOut);
extractCmd.SetHandler((FileInfo file, FileInfo? outFile) =>
{
    var inspector = new PdfInspector(loggerFactory.CreateLogger<PdfInspector>());
    var packetsResult = inspector.ExtractXfaPackets(file.FullName);
    if (!packetsResult.IsSuccess || packetsResult.Value == null)
    {
        Console.Error.WriteLine("Failed to extract XFA packets.");
        foreach (var e in packetsResult.Errors) Console.Error.WriteLine($"  {e.Message}");
        Environment.Exit(1);
        return;
    }

    var packets = packetsResult.Value;
    if (packets.Count == 0)
    {
        Console.WriteLine("No XFA packets found in this PDF.");
        return;
    }

    Console.WriteLine($"Found {packets.Count} XFA packet(s):");
    foreach (var p in packets) Console.WriteLine($"  [{p.Name}] {p.Content.Length} chars");

    var xml = inspector.ReconstructXdpXml(packets);
    if (outFile != null)
    {
        var dir = outFile.DirectoryName;
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(outFile.FullName, xml);
        Console.WriteLine($"XFA XML written to: {outFile.FullName}");
    }
    else
    {
        Console.WriteLine("--- XFA XML ---");
        Console.WriteLine(xml.Length > 5000 ? xml[..5000] + "\n... (truncated, use --out to save full)" : xml);
    }
}, extractFile, extractOut);
rootCmd.AddCommand(extractCmd);

// ── list-fields ───────────────────────────────────────────────────────────────
var listCmd = new Command("list-fields", "List all form fields");
var listFile = new Argument<FileInfo>("input", "Input PDF file");
var listShowHidden = new Option<bool>("--show-hidden", "Include hidden fields");
var listShowCalcs = new Option<bool>("--show-calculations", "Include calculations");
var listJson = new Option<bool>("--json", "Output as JSON");
listCmd.AddArgument(listFile);
listCmd.AddOption(listShowHidden);
listCmd.AddOption(listShowCalcs);
listCmd.AddOption(listJson);
listCmd.SetHandler((FileInfo file, bool showHidden, bool showCalcs, bool json) =>
{
    var inspector = new PdfInspector(loggerFactory.CreateLogger<PdfInspector>());
    var pipeline = new XfaImportPipeline(inspector, null, loggerFactory.CreateLogger<XfaImportPipeline>());
    var result = pipeline.Import(file.FullName);
    var model = result.Model;
    if (model == null) { Console.Error.WriteLine("Import failed."); Environment.Exit(1); return; }

    if (json)
    {
        var output = new
        {
            visible = model.Fields,
            hidden = showHidden ? model.HiddenFields : null,
            calculations = showCalcs ? model.AllScripts.Where(s => s.ScriptType == "calculate") : null,
        };
        Console.WriteLine(JsonSerializer.Serialize(output, new JsonSerializerOptions { WriteIndented = true }));
        return;
    }

    Console.WriteLine($"=== Fields in {file.Name} ===\n");
    Console.WriteLine($"Visible Fields ({model.Fields.Count}):");
    foreach (var f in model.Fields)
    {
        var value = f.CurrentValue ?? f.DefaultValue ?? f.DatasetValue ?? "(empty)";
        Console.WriteLine($"  {f.SomPath} [{f.FieldType}] = {value}");
        if (!string.IsNullOrEmpty(f.Caption)) Console.WriteLine($"    Caption: {f.Caption}");
        if (!string.IsNullOrEmpty(f.BindRef)) Console.WriteLine($"    Bind: {f.BindRef}");
    }

    if (showHidden)
    {
        Console.WriteLine($"\nHidden Fields ({model.HiddenFields.Count}):");
        foreach (var f in model.HiddenFields)
        {
            Console.WriteLine($"  [HIDDEN] {f.SomPath} [{f.FieldType}] presence={f.Presence}");
        }
        Console.WriteLine($"\nHidden Subforms ({model.HiddenSubforms.Count}):");
        foreach (var s in model.HiddenSubforms)
            Console.WriteLine($"  [HIDDEN SUBFORM] {s.SomPath}");
        Console.WriteLine($"\nHidden Tables ({model.HiddenTables.Count}):");
        foreach (var t in model.HiddenTables)
            Console.WriteLine($"  [HIDDEN TABLE] {t.SomPath}");
    }

    if (showCalcs)
    {
        Console.WriteLine($"\nCalculations ({model.AllScripts.Count(s => s.ScriptType == "calculate")}):");
        foreach (var s in model.AllScripts.Where(s => s.ScriptType == "calculate"))
        {
            Console.WriteLine($"  {s.OwnerPath}: [{s.Language}] {s.RawScript[..Math.Min(80, s.RawScript.Length)]}");
            if (!s.IsSupported && !string.IsNullOrEmpty(s.UnsupportedReason))
                Console.WriteLine($"    UNSUPPORTED: {s.UnsupportedReason}");
        }
    }
}, listFile, listShowHidden, listShowCalcs, listJson);
rootCmd.AddCommand(listCmd);

// ── fill ─────────────────────────────────────────────────────────────────────
var fillCmd = new Command("fill", "Fill form fields and export PDF");
var fillInput = new Argument<FileInfo>("input", "Input PDF file");
var fillData = new Option<FileInfo?>("--data", "JSON fill data file");
var fillSet = new Option<string[]>("--set", "Set field value: 'path=value'") { AllowMultipleArgumentsPerToken = false, Arity = ArgumentArity.ZeroOrMore };
var fillOut = new Option<FileInfo>("--out", "Output PDF file") { IsRequired = true };
var fillReport = new Option<FileInfo?>("--report", "Export report JSON file");
fillCmd.AddArgument(fillInput);
fillCmd.AddOption(fillData);
fillCmd.AddOption(fillSet);
fillCmd.AddOption(fillOut);
fillCmd.AddOption(fillReport);
fillCmd.SetHandler((FileInfo input, FileInfo? dataFile, string[] sets, FileInfo outFile, FileInfo? reportFile) =>
{
    var inspector = new PdfInspector(loggerFactory.CreateLogger<PdfInspector>());
    var pipeline = new XfaImportPipeline(inspector, null, loggerFactory.CreateLogger<XfaImportPipeline>());
    var importResult = pipeline.Import(input.FullName);
    var model = importResult.Model ?? new DynamicFormModel { SourceFile = input.FullName };

    // Build fill data
    var fillValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    if (dataFile != null && dataFile.Exists)
    {
        var json = File.ReadAllText(dataFile.FullName);
        var parsed = JsonSerializer.Deserialize<FillData>(json);
        if (parsed?.Fields != null)
            foreach (var kv in parsed.Fields) fillValues[kv.Key] = kv.Value;
    }
    foreach (var set in sets ?? Array.Empty<string>())
    {
        var eqIdx = set.IndexOf('=');
        if (eqIdx > 0) fillValues[set[..eqIdx]] = set[(eqIdx + 1)..];
    }

    // Run calculations
    var calcEngine = new CalculationEngine(loggerFactory.CreateLogger<CalculationEngine>());
    calcEngine.RunCalculations(model, fillValues);

    // Export
    var exporter = new PdfExporter(loggerFactory.CreateLogger<PdfExporter>());
    var xfaPackets = importResult.XfaPackets
        .Select(p => new XfaPacketInfo { Name = p.Name, Content = p.Content, SizeBytes = p.Content.Length })
        .ToList();
    var exportResult = exporter.Export(input.FullName, outFile.FullName, model, fillValues, xfaPackets);

    if (!exportResult.IsSuccess || exportResult.Value == null)
    {
        Console.Error.WriteLine("Export failed:");
        foreach (var e in exportResult.Errors) Console.Error.WriteLine($"  {e.Message}");
        Environment.Exit(1);
        return;
    }

    var report = exportResult.Value;
    Console.WriteLine($"Export complete: {outFile.FullName}");
    Console.WriteLine($"  Values applied:   {report.ValuesApplied}/{report.ValuesApplied + report.ValuesNotApplied}");
    Console.WriteLine($"  Pages:            {report.PageCountBefore} → {report.PageCountAfter}");
    Console.WriteLine($"  Dynamic package:  {(report.DynamicPackageEmbedded ? "embedded" : "not embedded")}");
    if (report.NonFatalWarnings.Count > 0)
    {
        Console.WriteLine($"  Warnings ({report.NonFatalWarnings.Count}):");
        foreach (var w in report.NonFatalWarnings.Take(10)) Console.WriteLine($"    ! {w}");
    }

    if (reportFile != null)
    {
        var dir = reportFile.DirectoryName;
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(reportFile.FullName, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"  Report written:   {reportFile.FullName}");
    }
}, fillInput, fillData, fillSet, fillOut, fillReport);
rootCmd.AddCommand(fillCmd);

// ── validate ─────────────────────────────────────────────────────────────────
var validateCmd = new Command("validate", "Validate an exported PDF");
var validateFile = new Argument<FileInfo>("input", "PDF file to validate");
validateCmd.AddArgument(validateFile);
validateCmd.SetHandler((FileInfo file) =>
{
    if (!file.Exists) { Console.Error.WriteLine($"File not found: {file.FullName}"); Environment.Exit(1); return; }

    var inspector = new PdfInspector(loggerFactory.CreateLogger<PdfInspector>());
    var inspResult = inspector.InspectFile(file.FullName);

    Console.WriteLine($"Validating: {file.Name}");
    Console.WriteLine($"  Readable as PDF: {(inspResult.IsSuccess && inspResult.Value?.IsValidPdf == true ? "YES" : "NO")}");
    Console.WriteLine($"  Page count:      {inspResult.Value?.PageCount ?? 0}");
    Console.WriteLine($"  File size:       {file.Length:N0} bytes");

    // Check for embedded dynamic package
    var pdfBytes = File.ReadAllBytes(file.FullName);
    var rawText = System.Text.Encoding.Latin1.GetString(pdfBytes);
    bool hasPackage = rawText.Contains(ToolVersion.DynamicPackageFileName) ||
                      rawText.Contains("dynamic-form-package");
    Console.WriteLine($"  Dynamic package: {(hasPackage ? "FOUND" : "NOT FOUND")}");

    if (hasPackage)
    {
        // Try to extract and parse the package
        var pkgStart = rawText.IndexOf("{\"FormatName\"", StringComparison.Ordinal);
        if (pkgStart < 0) pkgStart = rawText.IndexOf("{\"formatName\"", StringComparison.Ordinal);
        if (pkgStart >= 0)
        {
            // Find end of JSON
            int depth = 0;
            int pkgEnd = pkgStart;
            for (int i = pkgStart; i < rawText.Length; i++)
            {
                if (rawText[i] == '{') depth++;
                else if (rawText[i] == '}') { depth--; if (depth == 0) { pkgEnd = i + 1; break; } }
            }
            var pkgJson = rawText[pkgStart..pkgEnd];
            try
            {
                var pkg = JsonSerializer.Deserialize<DynamicPackage>(pkgJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                Console.WriteLine($"  Package format:  {pkg?.FormatName} v{pkg?.FormatVersion}");
                Console.WriteLine($"  Tool version:    {pkg?.ToolVersion}");
                Console.WriteLine($"  Parseable JSON:  YES");
            }
            catch
            {
                Console.WriteLine($"  Parseable JSON:  NO (package found but could not parse)");
            }
        }
    }

    bool hasWarnings = inspResult.Value?.Warnings.Count > 0;
    Console.WriteLine($"\nValidation result: {(inspResult.IsSuccess && inspResult.Value?.IsValidPdf == true ? "PASS" : "FAIL")}");
}, validateFile);
rootCmd.AddCommand(validateCmd);

// ── roundtrip ─────────────────────────────────────────────────────────────────
var roundtripCmd = new Command("roundtrip", "Full roundtrip: inspect → fill → export → validate");
var rtInput = new Argument<FileInfo>("input", "Input PDF file");
var rtData = new Option<FileInfo?>("--data", "JSON fill data file");
var rtOut = new Option<FileInfo>("--out", "Output PDF file") { IsRequired = true };
roundtripCmd.AddArgument(rtInput);
roundtripCmd.AddOption(rtData);
roundtripCmd.AddOption(rtOut);
roundtripCmd.SetHandler((FileInfo input, FileInfo? dataFile, FileInfo outFile) =>
{
    Console.WriteLine($"=== Roundtrip Test: {input.Name} ===\n");

    // Step 1: Inspect
    Console.WriteLine("Step 1: Inspecting PDF...");
    var inspector = new PdfInspector(loggerFactory.CreateLogger<PdfInspector>());
    var pipeline = new XfaImportPipeline(inspector, null, loggerFactory.CreateLogger<XfaImportPipeline>());
    var importResult = pipeline.Import(input.FullName);
    Console.WriteLine($"  Pages: {importResult.Report.PageCount}, XFA: {importResult.Report.HadXfa}, Fields: {importResult.Report.FieldsFound}");

    // Step 2: Build fill data
    var fillValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    if (dataFile != null && dataFile.Exists)
    {
        var parsed = JsonSerializer.Deserialize<FillData>(File.ReadAllText(dataFile.FullName));
        if (parsed?.Fields != null) foreach (var kv in parsed.Fields) fillValues[kv.Key] = kv.Value;
    }
    Console.WriteLine($"  Fill values: {fillValues.Count}");

    // Step 3: Fill and export
    Console.WriteLine("\nStep 2: Filling and exporting...");
    var model = importResult.Model ?? new DynamicFormModel { SourceFile = input.FullName };
    var calcEngine = new CalculationEngine(loggerFactory.CreateLogger<CalculationEngine>());
    calcEngine.RunCalculations(model, fillValues);

    var exporter = new PdfExporter(loggerFactory.CreateLogger<PdfExporter>());
    var xfaPackets = importResult.XfaPackets
        .Select(p => new XfaPacketInfo { Name = p.Name, Content = p.Content, SizeBytes = p.Content.Length })
        .ToList();
    var exportResult = exporter.Export(input.FullName, outFile.FullName, model, fillValues, xfaPackets);
    if (!exportResult.IsSuccess)
    {
        Console.Error.WriteLine("Export failed!");
        foreach (var e in exportResult.Errors) Console.Error.WriteLine($"  {e.Message}");
        Environment.Exit(1);
        return;
    }
    var report = exportResult.Value!;
    Console.WriteLine($"  Output: {outFile.FullName} ({new FileInfo(outFile.FullName).Length:N0} bytes)");

    // Step 4: Reopen and validate
    Console.WriteLine("\nStep 3: Validating output...");
    var reInspect = inspector.InspectFile(outFile.FullName);
    Console.WriteLine($"  Valid PDF:       {reInspect.Value?.IsValidPdf ?? false}");
    Console.WriteLine($"  Pages:           {reInspect.Value?.PageCount ?? 0} (was {report.PageCountBefore})");

    var pdfBytes = File.ReadAllBytes(outFile.FullName);
    var rawText = System.Text.Encoding.Latin1.GetString(pdfBytes);
    bool hasPackage = rawText.Contains(ToolVersion.DynamicPackageFileName) || rawText.Contains("dynamic-form-package");
    Console.WriteLine($"  Dynamic package: {(hasPackage ? "FOUND" : "NOT FOUND")}");

    Console.WriteLine($"\n=== Summary ===");
    Console.WriteLine($"  Values applied:       {report.ValuesApplied}/{report.ValuesApplied + report.ValuesNotApplied}");
    Console.WriteLine($"  Calculations run:     {report.CalculationsSupported} supported, {report.CalculationsUnsupported} unsupported");
    Console.WriteLine($"  Hidden fields:        {report.HiddenFieldsFound} preserved in package");
    Console.WriteLine($"  Unsupported features: {report.UnsupportedFeatures.Count}");
    Console.WriteLine($"\nRoundtrip result: {(reInspect.IsSuccess && hasPackage ? "PASS" : "PARTIAL")}");
}, rtInput, rtData, rtOut);
rootCmd.AddCommand(roundtripCmd);

return await rootCmd.InvokeAsync(args);
