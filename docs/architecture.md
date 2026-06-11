# Architecture

## Why normal PDF viewers cannot execute dynamic XFA behavior

XFA (XML Forms Architecture) is an Adobe-proprietary format that embeds XML describing
dynamic form behavior — calculations, visibility rules, data bindings, and layout —
inside a PDF file. Only Adobe Acrobat and Adobe Reader implement the full XFA runtime.

**Normal PDF viewers (Chrome, Firefox, Preview, Foxit, PDF.js, etc.) do not support XFA.**
They either:
- Show the page content as a static image (the static "appearance stream")
- Show an error ("This PDF contains a form that is not supported")
- Show an empty page if no static appearance was generated

Our exported PDFs work in normal viewers because we:
1. Preserve the original PDF pages as the visual base layer.
2. Add AcroForm-compatible field overlays where possible.
3. **Never** depend on XFA execution for the static appearance.

## Import path

```
Input PDF
    ↓
PDF Catalog → locate /AcroForm → detect /XFA
    ↓
Extract XFA stream(s) or array of named packets
    ↓
Decompress if zlib-compressed (FlateDecode)
    ↓
Reconstruct XDP XML (preamble + config + template + datasets + postamble)
    ↓
Parse XFA XML:
  - template → fields, subforms, tables, columns, calculations
  - datasets  → pre-filled data values
    ↓
Build normalized DynamicFormModel
    ↓
ImportReport (fields, hidden fields, calculations, warnings)
```

## Visual preservation strategy

Rather than trying to re-render XFA layout from scratch (which would require
a full XFA engine), we:

1. **Keep the original PDF pages byte-for-byte** as the visual foundation.
2. Use an incremental PDF update to append:
   - Updated AcroForm widget values (where the PDF already has widget annotations)
   - Our dynamic package attachment
3. Do **not** re-render fonts, images, or layout from XFA XML.

This means the exported PDF looks identical to the original in normal viewers,
with the addition of filled-in field values where AcroForm widgets exist.

## Hidden fields and calculations

XFA forms often contain:
- **Hidden fields** (`presence="hidden"` or `presence="invisible"`) — form data that is
  not shown to the user but participates in calculations and data binding.
- **Hidden subforms/tables/columns** — entire sections hidden conditionally.
- **Calculations** — scripts (FormCalc or JavaScript) that compute field values
  from other fields.

We:
1. Extract all hidden fields, subforms, tables, and columns.
2. Preserve them in our dynamic package even if they are not visually rendered.
3. Run a safe subset of FormCalc calculations.
4. Report unsupported calculations clearly — never silently drop them.

## Export path

```
DynamicFormModel + fill data
    ↓
Apply fill values to visible and bound fields
    ↓
Run supported calculations (safe FormCalc subset)
    ↓
Mark fields with unsupported calculations as uncertain
    ↓
Build updated PDF:
  - Original PDF bytes (unchanged visual layer)
  - Incremental update: AcroForm field values
  - Embedded dynamic-form-package.json
    ↓
Output PDF (opens everywhere, looks like original, has filled values)
    ↓
ExportReport (values applied, unsupported features, warnings)
```

## Dynamic package

The `dynamic-form-package.json` embedded in the output PDF is our proprietary
data layer. It contains:
- The full normalized form model (all fields, including hidden ones)
- All XFA packet content
- Current field values
- Calculation scripts (supported and unsupported)
- Import and export warnings

When our desktop application opens the exported PDF, it reads this package
and can restore dynamic behavior — calculations, visibility rules, data binding.
Normal PDF viewers ignore the attachment entirely.

## Why dynamic behavior requires our desktop app

Dynamic XFA behavior (conditional visibility, real-time calculations, data binding)
requires executing XFA scripts and responding to field change events. This is
inherently interactive and runtime-dependent. Normal PDF viewers do not expose
a scripting API for this purpose.

Our desktop app (Avalonia UI) loads the dynamic package, re-instantiates the
form model, and can execute our safe expression engine in real time as the user
fills the form. The result is then exported to a new PDF with updated values.
