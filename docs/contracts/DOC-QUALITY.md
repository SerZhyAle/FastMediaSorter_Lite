# Pointer - `DOC-INTERNAL-QUALITY` and `DOC-EXTERNAL-QUALITY`

| | |
| --- | --- |
| **Ids** | `DOC-INTERNAL-QUALITY`, `DOC-EXTERNAL-QUALITY` |
| **Version** | **2026-11-26, FMSWIN-0415 catch-up (slice S1):** every registry row of this product named here is at the catalog's current version. `DOC-INTERNAL-QUALITY` 0.13 - row `partial 0.13`: re-read at 0.13; item W form 2 for docs/help now holds (ignore reason names generator and Build-ContextHelp -Check in Run-AllTests); registry check PASS. **FMSWIN-0417 (2026-11-26):** the 0.10 local corpus has its own registry and check (see below). `DOC-EXTERNAL-QUALITY` 0.14 - row `0.14`, unchanged since 2026-11-15. Earlier reading (as written before 2026-11-26): read on 2026-11-15 (L0323 catch-up) at `DOC-INTERNAL-QUALITY` 0.13 and `DOC-EXTERNAL-QUALITY` 0.14, draft, the current catalog versions. Internal: partial - item W form 2 for `docs/help/` (the ignore reason in `docs/document-registry-policy.json` names neither the generator `tools/Build-ContextHelp.ps1` nor a check, and no check proves the committed pages equal its output; ticket L0331) and the full-run acceptance of ticket 058, which needs `Run-AllTests.ps1` at the release. External: every entry conforms or is not applicable; the design record on the locale sets of topics, glossary, support and whats-new needs rewriting (see "0.10 to 0.12" below). Dated 2026-11-15 in the registry. Earlier reading: catalog 0.10 / 0.12 (read 2026-10-20, specification 244; the text below was written against 0.9 / 0.10, read 2026-10-02 and 2026-10-07). 0.10 of the internal contract (2026-10-17) lets an internal corpus be local and gitignored with its own registry, the tracked registry indexing only documents a forker can open, and both corpora checked independently. 0.11 of the external one (2026-10-14) adds section 9 F to I (the three languages of a page are one set written whole, an English original rebuilt before release, one corpus with several writers and one publisher, schemes with one look and labels in the page's language); 0.12 (2026-10-17) sets the `lang` query with the legacy `l` reader for a single-URL translated document and has `hreflang` list only translated addressable URLs. The external 0.10 additions only widen what the gates already hold: the search-index threshold is met by holding the index against the sitemap page set (item B); the per-locale hreflang check and the `x-default` check are implemented (item D); the length limits count Unicode code points after entity decoding, exactly, since 2026-10-07 (item C; before it the count was UTF-16 units, the same for every character the thirteen locales use); item A holds by the guides' task sections and item E applies to no page of this site. Owner: FastMediaSorter Android |
| **Home** | `documentation-quality/README.md` in the shared contracts catalog |
| **Role here** | consumer of both, adopted 2026-09-26 - the internal corpus (`CLAUDE.md`, `docs/guides/`, `docs/contracts/`, the READMEs, `CHANGELOG.md`) and the published site at the repository root (41 pages in `sitemap.xml`, 2026-10-20) |

## What this repository does to stay conformant

- **Internal rules 1-3, 5-7:** [the document registry](../DOCUMENT_REGISTRY.jsonl) and
  [its policy](../document-registry-policy.json) are checked by
  [Test-DocRegistry.ps1](../../tools/Test-DocRegistry.ps1), an `agent-closure` check in
  `Run-AllTests.ps1`. It checks coverage in both directions, relative links and heading anchors,
  tracked image assets, prose style and offline safety. Local specification links are forbidden;
  cite the ticket or filename in plain text. `docs/specifications/` is outside this tracked corpus; it is a
  corpus of its own (next item).
- **The local corpus (internal 0.10, since 2026-11-26, FMSWIN-0417).** The Git-ignored ticket workspace
  `docs/specifications/` carries its own `DOCUMENT_REGISTRY.jsonl`, judged by
  [Test-LocalDocRegistry.ps1](../../tools/Test-LocalDocRegistry.ps1): every document matches exactly one record and
  every named file exists; links, images and anchors of the active documents resolve, with offline-safe
  references; the tracked registry names no file of that folder. The `done/` archive is declared frozen: its
  documents must be declared, their links are not judged. `temp/` is scratch and belongs to neither corpus. The
  check is hand-run, because a fresh clone holds no such corpus; its fixture is
  [LocalDocRegistry.ps1](../../tests/Integration/LocalDocRegistry.ps1).
- **Internal rule 4:** the former canon mirrors are pointers. Settings page counts and the viewer
  warning-list parity claim in `CLAUDE.md` are checked against code by the registry gate; the warning
  list itself is read from the project files. Generated site pages, `robots.txt`, `sitemap.xml`
  (`Build-SitePages.ps1 -Check`) and glyph imports (`Sync-IconGlyphs.ps1 -Check`) stay in the release
  preflight. Render records name their generator; rendered HTML belongs to the published-site gate.
- **Gate verification:** [DocRegistry.ps1](../../tests/Integration/DocRegistry.ps1) plants missing
  declarations, targets, anchors and assets, style defects, unsafe links and code-fact drift in a
  temporary repository, and checks failure verdicts and missing-input verdicts.
- **External rules 1-7 (ticket 059, gated 2026-10-01):** [Test-SiteQuality.ps1](../../tools/Test-SiteQuality.ps1)
  holds every rule over the page set the sitemap announces - it runs in `Run-AllTests.ps1` and in the
  release preflight beside `Build-SitePages.ps1 -Check`. Rule 1: [topics.html](../../topics.html) links
  every root page and [glossary.html](../../glossary.html) defines every termbase term, both directions.
  Rule 2: `search-index.json` is rendered with the sitemap over the same page set. Rule 3: every locale's
  freshness record in [translation-fingerprints.json](../../tools/translation-fingerprints.json) must
  match the English it was translated from; a stale locale is named, and `-Record` re-stamps after a
  translation fan-out. Rule 4: [site-termbase.json](../../tools/site-termbase.json) pins approved forms
  and forbidden variants for 13 locales. Rule 5: the full SEO block - title, description, canonical,
  Open Graph, Twitter, JSON-LD, `hreflang`/`x-default` - with the 60/160 length limits. Rule 6: a guide
  declaring `data-ui-steps` carries its `assets/guides/` screenshots with alt text and true pixel sizes.
  Rule 7: every link, anchor and image resolves, and references are https-only.
- **Capture tool:** [Capture-GuideScreens.ps1](../../tools/Capture-GuideScreens.ps1) is the hand-run
  regenerator of the guide screenshots (viewer + Share Manager driven by posted keys and UI
  Automation, no focus taken; the interface language is borrowed to English and the destination rows
  to sample paths, both restored).

- **0.10 to 0.12, read 2026-10-20.** The tracked `docs/DOCUMENT_REGISTRY.jsonl` indexes only documents a forker can
  open (internal 0.10): a row for a file not yet tracked waits for its commit. Whether the gitignored specification
  queue is an "internal engineering corpus" that needs its own local registry was open on that date; since
  2026-11-26 it is read as one and has one (above). External 0.11 section 9 F and G bind a corpus that declares en/ru/uk: the release-history entries are
  English-only inside a Russian and Ukrainian page and need a declared reason (9 F). A single-URL page takes `?lang`
  with the legacy `?l` reader (0.12): two pages read `?lang` and none reads `?l`; the freshness of the in-page
  en/ru/ua blocks is gated by block count only. **Read again 2026-11-15:** the `?lang` and `?l` readers are closed
  (2026-10-30), and the twelve formerly in-page pages now have sibling pages `lang/ru/<page>.html` and
  `lang/uk/<page>.html`, so the in-page remarks above are history; the registry's design record on those locale
  sets is out of date and gets rewritten, with no new deviation.

The gate does not infer Russian diacritics or the language of source comments. Those remain review
obligations under internal rule 5. HTTPS references are checked syntactically, without network access.

## Verification on 2026-10-01 (ticket 058)

- `pwsh -NoProfile -File tools/Test-DocRegistry.ps1`: PASS (90 documents, 329 links,
  source facts agree).
- `pwsh -NoProfile -File tests/Integration/DocRegistry.ps1`: PASS (20 behavior fixtures).
- `pwsh -NoProfile -File tools/Build-SitePages.ps1 -Check`: PASS (27 render targets).
- `pwsh -NoProfile -File tools/Run-AllTests.ps1`: FAIL in the current shared working tree.
  Final rerun: viewer net48 has five failures (515 passed), net10 has six (1317 passed), in
  `LifecycleAuditFollowupTests` and `WaveParticlesSessionTests`; Share Manager passes (228 passed,
  one skipped); the Go worker passes (five packages); placement and documentation both pass.
  Verdict: `Run-AllTests: FAIL (failed: viewer, 4 passed)`.
- `pwsh -NoProfile -File tools/Sync-IconGlyphs.ps1 -Check`: FAIL (four provenance/vocabulary drift
  findings against the current catalog).

The implementation is present; the catalog exception remains open for full-run acceptance and
existing glyph drift. No release or full-corpus acceptance is claimed by a focused PASS.

## Verification on 2026-10-03 (ticket 059, external; re-verified after the 10-01 page set was recreated)

- `pwsh -NoProfile -File tools/Test-SiteQuality.ps1`: PASS (37 pages, 1817 links, 35 images,
  13 locales, rules 1-7 held). Planted defects each failed with a named finding: a stale
  freshness fingerprint (three locales named), a 66-char title, a false `hreflang`, a missing
  target, an `http://` link, a missing anchor, and a search-index title drift.
- `pwsh -NoProfile -File tools/Build-SitePages.ps1 -Check`: PASS (29 render targets and
  11 conformance checks passed).
- `pwsh -NoProfile -File tools/Test-CheckPlacement.ps1`: PASS (24 records, 4 runners,
  16 verdict scripts; per-change runner: none (declared)).
- Rule 6's screenshots were captured the same date from the built viewer
  (`tools/Capture-GuideScreens.ps1`): `settings-files`, `settings-ocr`, `settings-sftp`,
  `ocr-overlay`, `viewer-main` under `assets/guides/`, embedded in `how-to-setup`,
  `how-to-ocr` and `how-to-sftp`. The Share Manager's main window was deliberately left out
  of the corpus: it shows this machine's real shared folders, LAN address and port, and
  blanking it would mean reconfiguring the live share service.
- The external dated exception in the catalog registry (until 2026-12-31) is closed with the
  command output above; rules 2, 3, 5 and 7 are gated in the release preflight.

## Verification on 2026-10-07 (specification 181, after the kit re-vendor, the copy-button words and the sibling label)

- `pwsh -NoProfile -File tools/Test-SiteQuality.ps1`: PASS (39 pages, 2344 links, 36 images, 13 locales, rules 1-7,
  the guides' interface words, the full-width rule and the keyboard-and-landmarks rule held), exit 0; the title and
  description limits now count code points.
- `pwsh -NoProfile -File tools/Build-SitePages.ps1 -Check`: PASS (30 render targets and 14 conformance checks
  passed), exit 0, the kit pinned to the catalog's current file.
- `pwsh -NoProfile -File tools/Test-DocRegistry.ps1`: PASS (111 documents, 401 links, source facts agree), exit 0 before
  the first edit of the day, and PASS (112 documents, 405 links) after the pointer edits. One run in between reported
  a defect that was not this ticket's: a `docs/contracts/` pointer written by a parallel contract-sync auditor and
  not yet declared in `docs/DOCUMENT_REGISTRY.jsonl`.
- Not run: `tools/Run-AllTests.ps1` (other sessions were building and editing the shared tree), so the full-run
  acceptance recorded for ticket 058 is neither confirmed nor withdrawn.
