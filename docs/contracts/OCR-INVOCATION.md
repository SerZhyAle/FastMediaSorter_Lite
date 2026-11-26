# Pointer - `OCR-INVOCATION`

| | |
| --- | --- |
| **Id** | `OCR-INVOCATION` |
| **Version** | **2026-11-26, FMSWIN-0415 catch-up (slice S6):** every registry row of this product named here is at the catalog's current version. `OCR-INVOCATION` 1.2 - row reads `1.2`: read 1.1 -> 1.2; item C rule 3 and item D conform (DocHtmlResultReader.vb), items B, E-H as read 2026-11-15. Nothing open. Code written, build and test wait for the release (FMSWIN-0330). Earlier reading (as written before 2026-11-26): 1.2, active (implements 1.1, read at 1.2 on 2026-11-15, L0323 catch-up; 1.1 of 2026-09-25 changed no flag, default or exit code - a caller built against 1.0 keeps working, and the launcher already omits `-ocr-lang` on `auto` and treats the 1.1 no-plates stop as success; the document route already cites the 1.2 conversion profile items B, C, D, G and H in code). 1.2 item C rule 3 is implemented since 2026-11-15 (ticket L0330, compiled, not tested until the release): a record that cannot be parsed, is not the converter's or names another source is its own outcome and is not an unfinished run, and the newer-schema log line names `OCR-INVOCATION 1.2` and the schema it read. The registry row moves from 1.1 to 1.2 with the release run of the document tests. Owner: doc-html-translate |
| **Home** | `ocr-overlay/integration-image-translate.md` in the shared contracts catalog |
| **Role here** | consumer - the "translate in the browser" button, `src/DocHtmlTranslateLauncher.vb` |

## What this repository must do to stay conformant

- Pass the image path **positionally and last**, behind `-ocr-lang`, `-force` and `-folder`; the flag
  spellings are frozen by the producing product and must not be changed here.
- Keep the detection order, including the `%LOCALAPPDATA%\Microsoft\WinGet\Links` absolute path: a process
  started before the install cannot see the new PATH alias, which is the contract's own warning.
- Treat a non-zero exit as a failure to report, never to swallow.
- Never point `-folder` at the user's own picture folder.
- Send `-ocr-lang` only for a language the user chose. With the source language on `auto` the flag is
  omitted, so the producer runs its own script detection; sending this product's assumed ladder as if it
  were a choice switched that off (ticket 033 Ф-7, 2026-09-25). The command line is built by
  `DocHtmlTranslate.BuildArguments` and held by `DocHtmlTranslateArgumentsTests`.
- Refuse the launch for a secure container: the only path to hand over is the sealed file.
- **Document route, item C rule 3.** `DocHtmlResultReader` says which not-completed case a record was: a record that
  cannot be parsed, is not the converter's or names another source (`DocHtmlRecordFault`) is reported apart from the
  run that never wrote `complete`, and a newer `schemaVersion` is logged with `OCR-INVOCATION 1.2` and the schema read.
  The log line carries constants and numbers only - never a path or the record's text.

Two documented departures, neither a deviation: the output always goes to a cache under `%LOCALAPPDATA%`,
and the direct-download ZIP fallback of section 4 is not implemented - winget plus the Store page is the
whole install offer.
