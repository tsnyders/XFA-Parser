using System.Xml;
using DynamicPdfForms.Core.Errors;
using DynamicPdfForms.Core.Limits;
using DynamicPdfForms.Model;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DynamicPdfForms.Xfa;

public sealed class XfaParser
{
    private readonly ILogger<XfaParser> _logger;

    public XfaParser(ILogger<XfaParser>? logger = null)
    {
        _logger = logger ?? NullLogger<XfaParser>.Instance;
    }

    public Result<DynamicFormModel> Parse(string xmlContent, string sourceFile = "")
    {
        if (string.IsNullOrWhiteSpace(xmlContent))
            return Result<DynamicFormModel>.Fail(new DynPdfError(ErrorCode.InvalidXfa, "XFA XML content is empty"));

        if (xmlContent.Length > ResourceLimits.MaxXmlSizeBytes)
            return Result<DynamicFormModel>.Fail(new DynPdfError(ErrorCode.XmlSizeExceeded, $"XFA XML too large: {xmlContent.Length} bytes"));

        var model = new DynamicFormModel { SourceFile = sourceFile };

        try
        {
            var settings = new XmlReaderSettings
            {
                IgnoreWhitespace = false,
                IgnoreComments = true,
                DtdProcessing = DtdProcessing.Ignore,
                MaxCharactersFromEntities = 10_000,
                MaxCharactersInDocument = ResourceLimits.MaxXmlSizeBytes,
            };

            using var stringReader = new StringReader(xmlContent);
            using var reader = XmlReader.Create(stringReader, settings);

            var doc = new XmlDocument();
            doc.Load(reader);

            ParseDocument(doc, model);

            // If the full XDP parse yielded nothing, try extracting the template directly
            if (model.Fields.Count + model.HiddenFields.Count == 0)
                TryParseTemplateFallback(xmlContent, model);

            return Result<DynamicFormModel>.OkWithWarnings(model,
                model.Warnings.Select(w => new DynPdfError(ErrorCode.ParseError, w, ErrorSeverity.Warning)));
        }
        catch (XmlException ex)
        {
            _logger.LogError(ex, "XML parsing failed");
            model.Warnings.Add($"XML parse warning: {ex.Message}");
            // Attempt direct template extraction on parse failure
            TryParseTemplateFallback(xmlContent, model);
            return Result<DynamicFormModel>.OkWithWarnings(model,
                new[] { new DynPdfError(ErrorCode.InvalidXml, ex.Message, ErrorSeverity.Warning) });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "XFA parsing failed");
            return Result<DynamicFormModel>.Fail(new DynPdfError(ErrorCode.InvalidXfa, ex.Message, Exception: ex));
        }
    }

    private void TryParseTemplateFallback(string xmlContent, DynamicFormModel model)
    {
        // Find the outermost <template ...> element and extract it as standalone XML
        int templateStart = xmlContent.IndexOf("<template", StringComparison.Ordinal);
        if (templateStart < 0) return;

        int templateClose = xmlContent.LastIndexOf("</template>", StringComparison.Ordinal);
        if (templateClose < templateStart) return;

        var templateXml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>"
                          + xmlContent[templateStart..(templateClose + 11)];
        try
        {
            var doc2 = new XmlDocument();
            using var reader2 = XmlReader.Create(new StringReader(templateXml), new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Ignore,
                MaxCharactersFromEntities = 10_000,
            });
            doc2.Load(reader2);
            var root = doc2.DocumentElement;
            if (root?.LocalName == "template")
            {
                ParseTemplate(root, model);
                _logger.LogDebug("Template fallback: found {Count} fields",
                    model.Fields.Count + model.HiddenFields.Count);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Template fallback parsing also failed");
        }
    }

    private void ParseDocument(XmlDocument doc, DynamicFormModel model)
    {
        var root = doc.DocumentElement;
        if (root == null) return;

        // Handle xdp:xdp wrapper
        if (root.LocalName == "xdp")
        {
            foreach (XmlNode child in root.ChildNodes)
            {
                if (child is not XmlElement element) continue;
                switch (child.LocalName)
                {
                    case "template":
                        ParseTemplate(element, model);
                        break;
                    case "datasets":
                        ParseDatasets(element, model);
                        break;
                    case "config":
                        // config parsing — skip for MVP
                        break;
                }
            }
        }
        else if (root.LocalName == "template")
        {
            ParseTemplate(root, model);
        }
        else if (root.LocalName == "datasets")
        {
            ParseDatasets(root, model);
        }
        else
        {
            // Try to find template/datasets anywhere
            var templateNode = doc.GetElementsByTagName("template").OfType<XmlElement>().FirstOrDefault()
                ?? doc.GetElementsByTagName("xfa:template").OfType<XmlElement>().FirstOrDefault();
            if (templateNode != null) ParseTemplate(templateNode, model);

            var datasetsNode = doc.GetElementsByTagName("datasets").OfType<XmlElement>().FirstOrDefault()
                ?? doc.GetElementsByTagName("xfa:datasets").OfType<XmlElement>().FirstOrDefault();
            if (datasetsNode != null) ParseDatasets(datasetsNode, model);
        }

        _logger.LogDebug("Parsed XFA: {Fields} fields, {Hidden} hidden, {Scripts} scripts",
            model.Fields.Count, model.HiddenFields.Count, model.AllScripts.Count);
    }

    private void ParseTemplate(XmlElement template, DynamicFormModel model)
    {
        foreach (XmlNode child in template.ChildNodes)
        {
            if (child is XmlElement element && element.LocalName == "subform")
                ParseSubform(element, model, parentPath: "", depth: 0);
        }
    }

    private void ParseSubform(XmlElement subformEl, DynamicFormModel model, string parentPath, int depth)
    {
        if (depth > ResourceLimits.MaxXmlNestingDepth)
        {
            model.Warnings.Add($"Maximum nesting depth reached at {parentPath}");
            return;
        }

        var name = subformEl.GetAttribute("name");
        var somPath = string.IsNullOrEmpty(parentPath) ? name : $"{parentPath}.{name}";
        var presence = ParsePresence(subformEl);

        var subform = new FormSubform
        {
            Name = name,
            SomPath = somPath,
            Presence = presence,
        };

        // Check for occur (repeat)
        var occurEl = subformEl.ChildNodes.OfType<XmlElement>().FirstOrDefault(e => e.LocalName == "occur");
        if (occurEl != null)
        {
            subform.IsRepeating = true;
            if (int.TryParse(occurEl.GetAttribute("min"), out int min)) subform.MinOccur = min;
            if (int.TryParse(occurEl.GetAttribute("max"), out int max)) subform.MaxOccur = max;
        }

        // Check if layout indicates a table
        var layoutAttr = subformEl.GetAttribute("layout");
        subform.IsTable = layoutAttr == "table" || layoutAttr == "row";

        foreach (XmlNode child in subformEl.ChildNodes)
        {
            if (child is not XmlElement el) continue;
            switch (el.LocalName)
            {
                case "field":
                    var field = ParseField(el, somPath, model);
                    if (field.Presence == FieldPresence.Hidden || field.Presence == FieldPresence.Invisible || field.Presence == FieldPresence.Inactive)
                    {
                        model.HiddenFields.Add(field);
                        subform.Fields.Add(field);
                    }
                    else
                    {
                        model.Fields.Add(field);
                        subform.Fields.Add(field);
                    }
                    break;
                case "subform":
                    ParseSubform(el, model, somPath, depth + 1);
                    break;
                case "script":
                    var script = ParseScript(el, somPath, "event");
                    subform.Scripts.Add(script);
                    model.AllScripts.Add(script);
                    break;
                case "calculate":
                    var calcScript = ParseCalculateBlock(el, somPath);
                    subform.Scripts.Add(calcScript);
                    model.AllScripts.Add(calcScript);
                    break;
                case "column":
                    var col = ParseColumn(el, somPath, model);
                    subform.Columns.Add(col);
                    if (col.Presence == FieldPresence.Hidden || col.Presence == FieldPresence.Invisible)
                        model.HiddenColumns.Add(col);
                    break;
            }
        }

        // Classify subform
        if (presence == FieldPresence.Hidden || presence == FieldPresence.Invisible || presence == FieldPresence.Inactive)
        {
            if (subform.IsTable)
                model.HiddenTables.Add(subform);
            else
                model.HiddenSubforms.Add(subform);
        }
        else
        {
            model.Subforms.Add(subform);
        }
    }

    private FormField ParseField(XmlElement fieldEl, string parentPath, DynamicFormModel model)
    {
        var name = fieldEl.GetAttribute("name");
        var somPath = string.IsNullOrEmpty(parentPath) ? name : $"{parentPath}.{name}";
        var presence = ParsePresence(fieldEl);
        var fieldType = ParseFieldType(fieldEl);

        var field = new FormField
        {
            Name = name,
            SomPath = somPath,
            Presence = presence,
            FieldType = fieldType,
        };

        // Parse bind element for SOM ref
        var bindEl = fieldEl.ChildNodes.OfType<XmlElement>().FirstOrDefault(e => e.LocalName == "bind");
        if (bindEl != null)
        {
            field.BindRef = bindEl.GetAttribute("ref");
            if (string.IsNullOrEmpty(field.BindRef))
                field.BindRef = bindEl.GetAttribute("match");
        }

        // Parse caption
        var captionEl = fieldEl.ChildNodes.OfType<XmlElement>().FirstOrDefault(e => e.LocalName == "caption");
        if (captionEl != null)
        {
            var valueEl = captionEl.ChildNodes.OfType<XmlElement>().FirstOrDefault(e => e.LocalName == "value");
            if (valueEl != null)
            {
                var textEl = valueEl.ChildNodes.OfType<XmlElement>().FirstOrDefault(e => e.LocalName == "text");
                field.Caption = textEl?.InnerText.Trim() ?? valueEl.InnerText.Trim();
            }
            else
            {
                field.Caption = captionEl.InnerText.Trim();
            }
        }

        // Parse value/default
        var valueNode = fieldEl.ChildNodes.OfType<XmlElement>().FirstOrDefault(e => e.LocalName == "value");
        if (valueNode != null)
        {
            field.DefaultValue = ExtractTextValue(valueNode);
        }

        // Parse ui element for field type refinement and font
        var uiEl = fieldEl.ChildNodes.OfType<XmlElement>().FirstOrDefault(e => e.LocalName == "ui");
        if (uiEl != null)
        {
            RefinFieldType(uiEl, field);
            var fontEl = uiEl.ChildNodes.OfType<XmlElement>().FirstOrDefault(e => e.LocalName == "font");
            if (fontEl != null)
            {
                field.FontFamily = fontEl.GetAttribute("typeface");
                if (double.TryParse(fontEl.GetAttribute("size"), out double fs)) field.FontSize = fs;
            }
        }

        // Parse calculate
        var calcEl = fieldEl.ChildNodes.OfType<XmlElement>().FirstOrDefault(e => e.LocalName == "calculate");
        if (calcEl != null)
        {
            var scriptBlock = ParseCalculateBlock(calcEl, somPath);
            field.Scripts.Add(scriptBlock);
            field.CalculateScript = scriptBlock.RawScript;
            model.AllScripts.Add(scriptBlock);
        }

        // Parse validate
        var validateEl = fieldEl.ChildNodes.OfType<XmlElement>().FirstOrDefault(e => e.LocalName == "validate");
        if (validateEl != null)
        {
            var scriptBlock = ParseScript(validateEl, somPath, "validate");
            field.Scripts.Add(scriptBlock);
            model.AllScripts.Add(scriptBlock);
        }

        // Parse position from margin/para/layout
        ParseFieldPosition(fieldEl, field);

        return field;
    }

    private FormColumn ParseColumn(XmlElement colEl, string parentPath, DynamicFormModel model)
    {
        var name = colEl.GetAttribute("name");
        var presence = ParsePresence(colEl);
        var col = new FormColumn
        {
            Name = name,
            Presence = presence,
        };
        if (double.TryParse(colEl.GetAttribute("columnWidths"), out double w))
            col.Width = w;
        return col;
    }

    private ScriptBlock ParseScript(XmlElement scriptEl, string ownerPath, string scriptType)
    {
        var lang = scriptEl.GetAttribute("contentType") ?? scriptEl.GetAttribute("language") ?? "";
        return new ScriptBlock
        {
            OwnerPath = ownerPath,
            ScriptType = scriptType,
            Language = DetermineLanguage(lang),
            RawScript = scriptEl.InnerText.Trim(),
        };
    }

    private ScriptBlock ParseCalculateBlock(XmlElement calcEl, string ownerPath)
    {
        var scriptEl = calcEl.ChildNodes.OfType<XmlElement>().FirstOrDefault(e => e.LocalName == "script");
        if (scriptEl != null)
            return ParseScript(scriptEl, ownerPath, "calculate");

        // Inline script
        return new ScriptBlock
        {
            OwnerPath = ownerPath,
            ScriptType = "calculate",
            Language = ScriptLanguage.FormCalc,
            RawScript = calcEl.InnerText.Trim(),
        };
    }

    private static ScriptLanguage DetermineLanguage(string hint)
    {
        if (string.IsNullOrEmpty(hint)) return ScriptLanguage.Unknown;
        if (hint.Contains("formcalc", StringComparison.OrdinalIgnoreCase) || hint.Contains("FormCalc", StringComparison.Ordinal))
            return ScriptLanguage.FormCalc;
        if (hint.Contains("javascript", StringComparison.OrdinalIgnoreCase))
            return ScriptLanguage.JavaScript;
        return ScriptLanguage.Unknown;
    }

    private static FieldPresence ParsePresence(XmlElement el)
    {
        // Check direct presence attribute
        var presence = el.GetAttribute("presence");
        if (!string.IsNullOrEmpty(presence))
            return presence.ToLowerInvariant() switch
            {
                "hidden" => FieldPresence.Hidden,
                "invisible" => FieldPresence.Invisible,
                "inactive" => FieldPresence.Inactive,
                "visible" => FieldPresence.Visible,
                _ => FieldPresence.Unknown,
            };

        // Check in para/margin/layout children
        foreach (XmlNode child in el.ChildNodes)
        {
            if (child is not XmlElement childEl) continue;
            if (childEl.LocalName == "para" || childEl.LocalName == "margin")
            {
                var childPresence = childEl.GetAttribute("presence");
                if (!string.IsNullOrEmpty(childPresence))
                    return childPresence.ToLowerInvariant() switch
                    {
                        "hidden" => FieldPresence.Hidden,
                        "invisible" => FieldPresence.Invisible,
                        "inactive" => FieldPresence.Inactive,
                        "visible" => FieldPresence.Visible,
                        _ => FieldPresence.Unknown,
                    };
            }
            // Check relevant attribute for conditional visibility
            if (childEl.LocalName == "relevant")
            {
                var rel = childEl.InnerText.Trim();
                if (rel.StartsWith("-") || rel == "hidden")
                    return FieldPresence.Hidden;
                if (!string.IsNullOrEmpty(rel))
                    return FieldPresence.ConditionallyVisible;
            }
        }

        return FieldPresence.Visible;
    }

    private static FormFieldType ParseFieldType(XmlElement fieldEl)
    {
        var uiEl = fieldEl.ChildNodes.OfType<XmlElement>().FirstOrDefault(e => e.LocalName == "ui");
        if (uiEl == null) return FormFieldType.Text;

        foreach (XmlNode child in uiEl.ChildNodes)
        {
            if (child is not XmlElement el) continue;
            return el.LocalName switch
            {
                "textEdit" => FormFieldType.Text,
                "numericEdit" => FormFieldType.Numeric,
                "dateTimeEdit" => FormFieldType.DateTime,
                "dateEdit" => FormFieldType.Date,
                "timeEdit" => FormFieldType.Time,
                "checkButton" => FormFieldType.Checkbox,
                "choiceList" => FormFieldType.DropDown,
                "listBox" => FormFieldType.ListBox,
                "button" => FormFieldType.Button,
                "signature" => FormFieldType.Signature,
                "imageEdit" => FormFieldType.Image,
                "barcode" => FormFieldType.Unknown,
                "passwordEdit" => FormFieldType.Text,
                _ => FormFieldType.Text,
            };
        }
        return FormFieldType.Text;
    }

    private static void RefinFieldType(XmlElement uiEl, FormField field)
    {
        foreach (XmlNode child in uiEl.ChildNodes)
        {
            if (child is not XmlElement el) continue;
            field.FieldType = el.LocalName switch
            {
                "textEdit" => FormFieldType.Text,
                "numericEdit" => FormFieldType.Numeric,
                "dateTimeEdit" => FormFieldType.DateTime,
                "dateEdit" => FormFieldType.Date,
                "timeEdit" => FormFieldType.Time,
                "checkButton" => FormFieldType.Checkbox,
                "choiceList" => FormFieldType.DropDown,
                "listBox" => FormFieldType.ListBox,
                "button" => FormFieldType.Button,
                "signature" => FormFieldType.Signature,
                "imageEdit" => FormFieldType.Image,
                _ => field.FieldType,
            };
            // Read allowed values for dropdowns
            if (el.LocalName == "choiceList" || el.LocalName == "listBox")
            {
                foreach (XmlElement item in el.ChildNodes.OfType<XmlElement>().Where(e => e.LocalName == "items"))
                {
                    foreach (XmlElement itemEl in item.ChildNodes.OfType<XmlElement>())
                        field.AllowedValues.Add(itemEl.InnerText.Trim());
                }
            }
        }
    }

    private static void ParseFieldPosition(XmlElement fieldEl, FormField field)
    {
        // Look for position in para
        var paraEl = fieldEl.ChildNodes.OfType<XmlElement>().FirstOrDefault(e => e.LocalName == "para");
        if (paraEl != null)
        {
            // XFA uses various measurement units; we store raw values
        }

        // Look for margin
        var marginEl = fieldEl.ChildNodes.OfType<XmlElement>().FirstOrDefault(e => e.LocalName == "margin");
        if (marginEl != null)
        {
            // Parse margin values
        }

        // Direct attributes
        var xAttr = fieldEl.GetAttribute("x");
        var yAttr = fieldEl.GetAttribute("y");
        var wAttr = fieldEl.GetAttribute("w");
        var hAttr = fieldEl.GetAttribute("h");

        if (double.TryParse(ParseMeasurement(xAttr), out double x)) field.XfaX = x;
        if (double.TryParse(ParseMeasurement(yAttr), out double y)) field.XfaY = y;
        if (double.TryParse(ParseMeasurement(wAttr), out double w)) field.XfaWidth = w;
        if (double.TryParse(ParseMeasurement(hAttr), out double h)) field.XfaHeight = h;
    }

    private static string ParseMeasurement(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        // Strip units (mm, pt, in, cm)
        return value.TrimEnd('m', 'p', 't', 'i', 'n', 'c');
    }

    private static string? ExtractTextValue(XmlElement valueEl)
    {
        // Look for text child
        foreach (XmlNode child in valueEl.ChildNodes)
        {
            if (child is XmlElement el)
            {
                if (el.LocalName == "text" || el.LocalName == "integer" || el.LocalName == "decimal" || el.LocalName == "date" || el.LocalName == "float")
                    return el.InnerText.Trim();
            }
            if (child is XmlText textNode)
                return textNode.Value?.Trim();
        }
        return valueEl.InnerText.Trim();
    }

    private void ParseDatasets(XmlElement datasetsEl, DynamicFormModel model)
    {
        // Find data element
        var dataEl = datasetsEl.ChildNodes.OfType<XmlElement>().FirstOrDefault(e => e.LocalName == "data");
        if (dataEl == null) return;

        ExtractDataValues(dataEl, "", model.DatasetValues);
    }

    private static void ExtractDataValues(XmlElement el, string path, Dictionary<string, string> values)
    {
        var currentPath = string.IsNullOrEmpty(path) ? el.LocalName : $"{path}.{el.LocalName}";

        // If leaf node with text content
        if (!el.ChildNodes.OfType<XmlElement>().Any() && !string.IsNullOrWhiteSpace(el.InnerText))
        {
            values[currentPath] = el.InnerText.Trim();
            return;
        }

        // Recurse
        foreach (XmlElement child in el.ChildNodes.OfType<XmlElement>())
            ExtractDataValues(child, currentPath, values);
    }
}
