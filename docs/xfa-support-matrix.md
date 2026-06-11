# XFA Feature Support Matrix

| XFA Feature | Detection | Import | Calculation | Render/Export | Notes |
|---|---|---|---|---|---|
| `<template>` root element | ✅ | ✅ | N/A | N/A | Full parsing |
| `<datasets>` element | ✅ | ✅ | N/A | N/A | Values extracted |
| `<config>` element | ✅ | ⚠️ | N/A | N/A | Detected, not parsed |
| `<localeSet>` element | ✅ | ⚠️ | N/A | N/A | Detected, not parsed |
| `<subform>` | ✅ | ✅ | N/A | ⚠️ | Preserved in model; layout not re-rendered |
| Repeating `<subform>` (`<occur>`) | ✅ | ✅ | N/A | ⚠️ | Detected; dynamic repeats require desktop app |
| `<field>` text | ✅ | ✅ | N/A | ✅ | AcroForm update where widget exists |
| `<field>` numeric | ✅ | ✅ | ✅ | ✅ | |
| `<field>` date | ✅ | ✅ | N/A | ✅ | |
| `<field>` checkbox | ✅ | ✅ | N/A | ⚠️ | AcroForm update where widget exists |
| `<field>` radio button | ✅ | ✅ | N/A | ⚠️ | Detected; group logic not implemented |
| `<field>` dropdown | ✅ | ✅ | N/A | ⚠️ | Values listed; AcroForm update where widget exists |
| `<field>` signature | ✅ | ✅ | N/A | ❌ | Detected; not rendered (requires cert) |
| `<field>` image | ✅ | ✅ | N/A | ❌ | Detected; image data not embedded |
| `presence="hidden"` | ✅ | ✅ | ✅ | ✅ | Hidden fields preserved in dynamic package |
| `presence="invisible"` | ✅ | ✅ | ✅ | ✅ | Same as hidden |
| `presence="inactive"` | ✅ | ✅ | N/A | ✅ | Excluded from output |
| Hidden subforms | ✅ | ✅ | N/A | ✅ | Preserved in dynamic package |
| Hidden tables | ✅ | ✅ | N/A | ✅ | Preserved in dynamic package |
| Hidden columns | ✅ | ✅ | N/A | ✅ | Preserved in dynamic package |
| `<calculate>` FormCalc script | ✅ | ✅ | ⚠️ | ⚠️ | Safe subset; unsupported scripts reported |
| `<calculate>` JavaScript | ✅ | ✅ | ❌ | ❌ | Detected, preserved as raw text, NOT executed |
| `<validate>` script | ✅ | ✅ | ❌ | ❌ | Preserved as raw text |
| FormCalc arithmetic | ✅ | ✅ | ✅ | ✅ | +, -, *, / |
| FormCalc `if/then/else` | ✅ | ✅ | ✅ | ✅ | Basic conditions |
| FormCalc `sum()` | ✅ | ✅ | ✅ | ✅ | Sum of literals or field refs |
| FormCalc field references | ✅ | ✅ | ⚠️ | ⚠️ | Simple name refs; SOM path refs partial |
| FormCalc `sum(x[*].y)` | ✅ | ✅ | ❌ | ❌ | Wildcard repeat not implemented in MVP |
| XFA array packets | ✅ | ✅ | N/A | N/A | All named packets extracted |
| Compressed XFA streams | ✅ | ✅ | N/A | N/A | FlateDecode decompression |
| XDP preamble/postamble | ✅ | ⚠️ | N/A | N/A | Detected; not fully parsed |
| `<bind ref="...">` | ✅ | ✅ | N/A | N/A | Refs stored; resolution partial |
| `<bind match="...">` | ✅ | ✅ | N/A | N/A | |
| `<caption>` | ✅ | ✅ | N/A | N/A | Extracted as label |
| AcroForm fields | ✅ | ✅ | N/A | ✅ | /V entry updated in incremental update |
| Digital signatures | ✅ | ⚠️ | N/A | ❌ | Signatures will be invalidated by export |
| Dynamic layout changes | ✅ | ⚠️ | ❌ | ❌ | Requires desktop app runtime |
| Barcode fields | ✅ | ⚠️ | N/A | ❌ | Detected; not rendered |
| Multiple pages | ✅ | ✅ | N/A | ✅ | Pages preserved from original |

**Legend:**
- ✅ Fully supported
- ⚠️ Partial/best-effort
- ❌ Not supported in MVP
- N/A Not applicable
