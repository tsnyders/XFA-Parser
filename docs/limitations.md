# Limitations

## This is not a full Adobe XFA engine

DynamicPdfForms implements a best-effort XFA import and safe expression evaluation.
It is **not** a full implementation of the XFA 3.x specification.

Limitations include:

### PDF viewer compatibility

- Normal PDF viewers (Chrome, Firefox, Preview, Foxit, PDF.js, etc.) only show
  the static/fallback appearance of the exported PDF.
- Dynamic XFA behavior (conditional visibility, real-time calculations, data binding)
  requires **our desktop application**.
- If the original XFA PDF relied on dynamic behavior for its visual appearance
  (e.g., tables that expand, fields that appear/disappear), the static export
  may not match what the author intended.

### XFA script execution

- **JavaScript from XFA PDFs is NOT executed.** This is a deliberate security decision.
  XFA JavaScript can access files, network, and system resources.
- **Only a safe subset of FormCalc is supported:** arithmetic, comparisons,
  boolean logic, `if/then/else`, and simple built-in functions (`sum`, `avg`, `min`,
  `max`, `round`, `int`, `str`, `len`, `upper`, `lower`, `trim`, `concat`).
- Unsupported calculations are preserved as raw script text in the dynamic package
  and reported in the export report.
- Fields whose values depend on unsupported calculations are flagged in the report.

### Visual fidelity

- The exported PDF preserves the **original PDF pages as the visual base**.
  We do **not** re-render XFA layout from scratch.
- AcroForm field values are updated where the original PDF contains widget annotations.
- Where the original PDF has no widget annotations (pure XFA without AcroForm fallback),
  filled values may not be visible in normal PDF viewers.
- Font rendering uses the embedded fonts from the original PDF. We do not embed
  additional fonts in MVP.

### Features not supported in MVP

- Full XFA layout engine (dynamic table expansion, conditional layout)
- XFA JavaScript execution
- FormCalc wildcard SOM paths (`field[*]`)
- Barcode generation
- Signature creation or validation (signatures will be invalidated by incremental update)
- Image field population
- XFA localeSet / number formatting
- PDF-UA / accessibility tagging
- FIPS-compliant PDF encryption
- Right-to-left text
- Complex XFA scripting (event bubbling, xfa.host methods, etc.)

### Digital signatures

Appending an incremental update to a signed PDF will invalidate existing signatures.
Do not use DynamicPdfForms to fill signed PDFs if signature validity must be preserved.

### Memory

For very large PDFs (> 500 MB), the file size limit will be enforced.
For very large XFA XML (> 50 MB), the XML size limit will be enforced.

### Security

This tool is designed for trusted input. While we have basic resource limits:
- Do not use it to process untrusted PDFs from the internet in a production environment
  without additional sandboxing.
- XFA JavaScript is never executed, which eliminates the largest attack surface.
- XML entity expansion attacks are mitigated by `MaxCharactersFromEntities` limits.
