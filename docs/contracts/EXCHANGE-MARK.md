# Pointer - `EXCHANGE-MARK`

| | |
| --- | --- |
| **Id** | `EXCHANGE-MARK` |
| **Version** | **2026-11-26, FMSWIN-0415 catch-up (slice S8):** every registry row of this product named here is at the catalog's current version. `EXCHANGE-MARK` 0.7 - row `partial 0.7`: read 0.6 -> 0.7; artwork unchanged, help head image alt holds the full name (Build-ContextHelp.ps1); 0.4 pixel copy and README title now hold. FMSWIN-0424 applies rule 14 to dedicated server help across all 13 locales. The release gates are the context-help drift and anatomy checks. Rung 3 on-screen evidence remains pending. |
| **Home** | `exchange-mark/README.md` in the shared contracts catalog |
| **Role here** | consumer - modern viewer, Share Manager, exchange server, help and site |

Artwork is imported byte for byte by `tools/Sync-ExchangeMark.ps1` into
`assets/exchange-mark/`; `-Check` compares the files and provenance against the catalog.
The shared `ExchangeMark` helper selects DPI sizes and the high-contrast glyph.
The help map declares head and inline images; the generator and `Test-ContextHelp.ps1`
hold their placement and accessible names. Specification 248 records the surface walk
and the remaining visual evidence. Fixed-layout dialogs without room retain their names
under rule 8. The product's launcher and window icons remain its own under rule 12.
