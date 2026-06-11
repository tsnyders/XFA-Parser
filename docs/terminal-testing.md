# Terminal Testing Guide

All functionality can be tested from the terminal without a GUI.

## Prerequisites

```bash
dotnet --info   # Should show .NET 8.0
cd /path/to/XFA-Parser
dotnet build
dotnet test
```

## Test commands

### 1. Inspect a PDF

```bash
dotnet run --project src/DynamicPdfForms.Cli -- inspect examples/sample-xfa.pdf
```

Expected output:
```
File:              sample-xfa.pdf
Valid PDF:         True
Pages:             1
Has AcroForm:      True
Has XFA:           True
XFA Packets:       1
Fields:            ...
Hidden Fields:     ...
```

### 2. Extract XFA XML

```bash
mkdir -p artifacts
dotnet run --project src/DynamicPdfForms.Cli -- extract-xfa examples/sample-xfa.pdf \
  --out artifacts/extracted-xfa.xml
```

### 3. List fields

```bash
# Visible fields only
dotnet run --project src/DynamicPdfForms.Cli -- list-fields examples/sample-xfa.pdf

# Include hidden fields and calculations
dotnet run --project src/DynamicPdfForms.Cli -- list-fields examples/sample-xfa.pdf \
  --show-hidden --show-calculations

# JSON output
dotnet run --project src/DynamicPdfForms.Cli -- list-fields examples/sample-xfa.pdf \
  --show-hidden --json
```

### 4. Fill from JSON

```bash
dotnet run --project src/DynamicPdfForms.Cli -- fill examples/sample-xfa.pdf \
  --data examples/fill-data.json \
  --out artifacts/filled-output.pdf \
  --report artifacts/export-report.json
```

### 5. Fill from command-line values

```bash
dotnet run --project src/DynamicPdfForms.Cli -- fill examples/sample-xfa.pdf \
  --set "customerName=Alice Smith" \
  --set "invoiceNumber=INV-2024-999" \
  --set "quantity=5" \
  --set "unitPrice=99.00" \
  --out artifacts/filled-cli.pdf
```

### 6. Validate output

```bash
dotnet run --project src/DynamicPdfForms.Cli -- validate artifacts/filled-output.pdf
```

### 7. Full roundtrip

```bash
dotnet run --project src/DynamicPdfForms.Cli -- roundtrip examples/sample-xfa.pdf \
  --data examples/fill-data.json \
  --out artifacts/roundtrip-output.pdf
```

## Running tests

```bash
# All tests
dotnet test

# With verbose output
dotnet test --logger "console;verbosity=detailed"

# Specific test class
dotnet test --filter "FullyQualifiedName~XfaParserTests"
dotnet test --filter "FullyQualifiedName~ExpressionEvaluatorTests"
dotnet test --filter "FullyQualifiedName~PdfInspectorTests"
dotnet test --filter "FullyQualifiedName~IntegrationTests"
```

## Building the desktop app

```bash
# Build only (no display required)
dotnet build src/DynamicPdfForms.Desktop

# Run (requires display on Linux)
DISPLAY=:0 dotnet run --project src/DynamicPdfForms.Desktop
```

## Expected artifacts

After running all commands above, `artifacts/` should contain:
- `extracted-xfa.xml` — Extracted XFA XML from the sample PDF
- `filled-output.pdf` — PDF filled from JSON data
- `filled-cli.pdf` — PDF filled from CLI values
- `export-report.json` — Detailed export report
- `roundtrip-output.pdf` — Roundtrip test output
