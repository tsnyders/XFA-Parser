# Dynamic Package Format

The `dynamic-form-package.json` file is embedded as an attachment in every
exported PDF produced by DynamicPdfForms.

## Purpose

Normal PDF viewers open the exported PDF and see only static content.
Our desktop application reads the embedded `dynamic-form-package.json` to:
- Restore the full dynamic form model
- Re-enable calculations
- Re-enable conditional visibility
- Allow re-editing and re-exporting

## File location inside the PDF

The package is embedded as a PDF EmbeddedFile stream attachment with:
- File name: `dynamic-form-package.json`
- MIME type: `application/vnd.dynamic-pdf-form+json`

## Schema

```json
{
  "formatName": "DynamicPdfForms",
  "formatVersion": "1.0",
  "sourcePdfFingerprint": "sha256-prefix-16-hex-chars",
  "sourceHadXfa": true,
  "extractedXfaPackets": [
    {
      "name": "template",
      "content": "<template>...</template>",
      "sizeBytes": 12345
    }
  ],
  "normalizedFormModel": {
    "sourceFile": "/path/to/input.pdf",
    "hadXfa": true,
    "hadAcroForm": true,
    "pageCount": 2,
    "fields": [ ... ],
    "subforms": [ ... ],
    "hiddenFields": [ ... ],
    "hiddenSubforms": [ ... ],
    "hiddenTables": [ ... ],
    "hiddenColumns": [ ... ],
    "allScripts": [ ... ],
    "supportedCalculations": [ ... ],
    "unsupportedCalculations": [ ... ],
    "unsupportedFeatures": [ ... ],
    "warnings": [ ... ],
    "datasetValues": { "key": "value" }
  },
  "currentData": {
    "fieldName": "fieldValue"
  },
  "hiddenFields": [ ... ],
  "hiddenTables": [ ... ],
  "hiddenColumns": [ ... ],
  "hiddenSubforms": [ ... ],
  "calculations": [ ... ],
  "validations": [ ... ],
  "unsupportedFeatures": [ "feature1", "feature2" ],
  "importWarnings": [ "warning1" ],
  "exportWarnings": [ "warning1" ],
  "createdAt": "2024-06-15T12:00:00Z",
  "modifiedAt": "2024-06-15T12:01:00Z",
  "toolVersion": "0.1.0-mvp"
}
```

## Field model

Each field in `normalizedFormModel.fields` and `hiddenFields` has:

```json
{
  "name": "customerName",
  "somPath": "root.billTo.customerName",
  "bindRef": "$data.customer.name",
  "caption": "Customer Name",
  "fieldType": "Text",
  "presence": "Visible",
  "defaultValue": null,
  "currentValue": "Alice Johnson",
  "datasetValue": null,
  "isRequired": false,
  "isReadOnly": false,
  "allowedValues": [],
  "scripts": [],
  "calculateScript": null,
  "hasUnsupportedCalculation": false
}
```

## Script block model

```json
{
  "ownerPath": "root.totals.total",
  "scriptType": "calculate",
  "language": "FormCalc",
  "rawScript": "subtotal + taxAmount",
  "isSupported": true,
  "translatedExpression": null,
  "unsupportedReason": null
}
```

## Versioning

The `formatVersion` field allows our application to detect and migrate older packages.
The `toolVersion` records which version of DynamicPdfForms produced the file.
