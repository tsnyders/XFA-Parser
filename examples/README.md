# Examples

This directory contains sample files for testing DynamicPdfForms.

## Files

- `sample-xfa.xml` — A realistic XFA XDP document (invoice form) containing:
  - Visible text fields
  - Numeric fields with calculations
  - Date fields
  - A checkbox
  - A hidden subform (`internalData`)
  - An invisible subform (`discountSection`)
  - A repeating table (`lineItems`)
  - Hidden columns (`itemCode`)
  - Calculations (`lineTotal`, `subtotal`, `taxAmount`, `totalDue`)
  - Dataset values

- `fill-data.json` — Sample fill data for the invoice form

- `sample-field-mapping.json` — Example of how PDF widget names map to XFA SOM paths

## Generating the sample PDF

The sample XFA XML is embedded inside a minimal test PDF by the CLI and test suite.
To create a sample PDF from the XML for testing:

```bash
# The CLI tests use in-memory PDFs constructed from this XML.
# For a real XFA PDF, you would need Adobe LiveCycle or another XFA authoring tool.
# This project can then import, parse, fill, and export that PDF.
```

## Testing commands

See `docs/terminal-testing.md` for exact test commands.
