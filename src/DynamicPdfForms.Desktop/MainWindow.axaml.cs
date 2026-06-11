using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using DynamicPdfForms.Pdf;
using DynamicPdfForms.Rules;
using DynamicPdfForms.Xfa;
using DynamicPdfForms.Export;
using DynamicPdfForms.Model;
using System.Collections.ObjectModel;
using System.Text.Json;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace DynamicPdfForms.Desktop;

public partial class MainWindow : Window
{
    private string? _currentPdfPath;
    private ImportPipelineResult? _currentImport;
    private readonly ObservableCollection<FieldDisplayItem> _fields = new();
    private readonly ObservableCollection<string> _warnings = new();

    public MainWindow()
    {
        InitializeComponent();
        FieldList.ItemsSource = _fields;
        WarningList.ItemsSource = _warnings;
    }

    private async void OnOpenPdf(object sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open PDF",
            AllowMultiple = false,
            FileTypeFilter = new[] { new FilePickerFileType("PDF") { Patterns = new[] { "*.pdf" } } }
        });

        if (files.Count == 0) return;
        _currentPdfPath = files[0].Path.LocalPath;
        await LoadPdf(_currentPdfPath);
    }

    private async Task LoadPdf(string path)
    {
        StatusText.Text = "Loading...";
        _fields.Clear();
        _warnings.Clear();

        await Task.Run(() =>
        {
            var inspector = new PdfInspector();
            var pipeline = new XfaImportPipeline(inspector);
            _currentImport = pipeline.Import(path);
        });

        if (_currentImport == null) return;

        var model = _currentImport.Model;
        StatusText.Text = $"Loaded: {System.IO.Path.GetFileName(path)}";
        InfoText.Text = $"Pages: {_currentImport.Report.PageCount} | " +
                        $"Fields: {_currentImport.Report.FieldsFound} | " +
                        $"XFA: {_currentImport.Report.HadXfa} | " +
                        $"AcroForm: {_currentImport.Report.HadAcroForm}";

        if (model != null)
        {
            foreach (var f in model.Fields)
                _fields.Add(new FieldDisplayItem(f.SomPath, f.FieldType.ToString(), f.CurrentValue ?? f.DefaultValue ?? "", false));
            if (ShowHiddenToggle.IsChecked == true)
                foreach (var f in model.HiddenFields)
                    _fields.Add(new FieldDisplayItem(f.SomPath, f.FieldType.ToString(), "(hidden)", true));
        }

        foreach (var w in _currentImport.Report.Warnings)
            _warnings.Add(w);
    }

    private async void OnExportPdf(object sender, RoutedEventArgs e)
    {
        if (_currentPdfPath == null || _currentImport?.Model == null)
        {
            StatusText.Text = "No PDF loaded.";
            return;
        }

        var saveFile = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save Filled PDF",
            DefaultExtension = "pdf",
            FileTypeChoices = new[] { new FilePickerFileType("PDF") { Patterns = new[] { "*.pdf" } } }
        });

        if (saveFile == null) return;

        var fillValues = new System.Collections.Generic.Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (FieldDisplayItem item in _fields)
        {
            if (!string.IsNullOrEmpty(item.Value) && item.Value != "(hidden)")
                fillValues[item.Path] = item.Value;
        }

        var exporter = new PdfExporter();
        var xfaPackets = _currentImport.XfaPackets
            .Select(p => new XfaPacketInfo { Name = p.Name, Content = p.Content, SizeBytes = p.Content.Length })
            .ToList();
        var result = exporter.Export(_currentPdfPath, saveFile.Path.LocalPath, _currentImport.Model, fillValues, xfaPackets);

        StatusText.Text = result.IsSuccess ? $"Exported: {System.IO.Path.GetFileName(saveFile.Path.LocalPath)}" : "Export failed.";
        if (!result.IsSuccess)
            foreach (var err in result.Errors) _warnings.Add(err.Message);
    }

    private void OnShowHiddenChanged(object sender, RoutedEventArgs e)
    {
        if (_currentPdfPath != null)
            _ = LoadPdf(_currentPdfPath);
    }
}

public sealed record FieldDisplayItem(string Path, string Type, string Value, bool IsHidden);
