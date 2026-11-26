# Pointer - `REPO-STAMP`, `HARNESS-PROFILE`, `REPO-LAYOUT` and `RULE-DELIVERY`

| | |
| --- | --- |
| **Ids** | `REPO-STAMP`, `HARNESS-PROFILE`, `REPO-LAYOUT`, `RULE-DELIVERY` |
| **Version** | **2026-11-26:** `REPO-STAMP` 0.14, `HARNESS-PROFILE` 0.23, `REPO-LAYOUT` 0.11, `RULE-DELIVERY` 0.13, all draft, the catalog's current versions (read by the FMSWIN-0415 catch-up). `RULE-DELIVERY` had one open step, the adoption re-sync, run the same day (FMSWIN-0417). Earlier readings: 2026-11-15 (L0323 catch-up) and 2026-10-20 (specification 244). Owner: sza-unified-rules |
| **Home** | `rule-adoption/README.md` in the shared contracts catalog |
| **Role here** | producer of the stamp (`.sza-canon.json`, written by the adoption run, never by hand), consumer of the other three, `HARNESS-PROFILE` included (a bound consumer since 2026-10-29, see below) |

## What this repository must do to stay conformant

- **`REPO-STAMP`.** `.sza-canon.json` stays valid, truthful and written only by an adoption run (rule 8: a
  version-only re-stamp is a hand write too). Since the re-sync of 2026-11-26 it declares canon `2026.11.26.6` with
  its `coreDigest`, the per-document `canon.docDigests` of 0.14, `adoptedOn` 2026-08-18 (the first adoption, which
  no re-sync moves) and `reconciledOn` 2026-11-26; `version`, `coreDigest`, `docDigests` and `reconciledOn` move as
  one write. The optional keys it declares (`docRegistryShape`/`docRegistryFile`, `editions: ["server"]`,
  `ledgerShape: 1` with no `ledgerFile`, `channels`, `site`, `privacy`) were settled by the 2026-10-03 re-sync and
  re-read on 2026-11-26.
- **`RULE-DELIVERY`.** Being behind is the normal state between reconciliations; being behind silently is the
  fault. A differing digest is a warning at any age (`SZA-CANON03`; 0.13 item D, the age is only reported). The
  answer is one `sza:adopt-canon` run that re-reads the changed rule documents - the finding names them from
  `docDigests` - and writes the stamp; the version pair is never typed by hand.
- **`REPO-LAYOUT` rule 1.** Every root agent-rules file carries the canon pointer or delegates wholesale to a
  sibling that does: `CLAUDE.md` carries it, `AGENTS.md` has its own "Canon pointer" section.
- **`REPO-LAYOUT` rule 2.** `docs/contracts/<ID>.md` holds pointers, never copies; a shared file names every
  id inside it (`FDSEC.md`, `AUTOMATED-CHECKS.md`, this file).
- **`REPO-LAYOUT` rule 3.** Tickets are `FMSWIN-####_*`, and older ones `NNN_SPECIFICATION_*`, schemes the
  repository declares, so they sit under the declared-scheme exception. The release package files of the canon's
  `RELEASE_AND_DISTRIBUTION` section 8 are under the third exception: `CLAUDE.md` names them
  (`RELEASE_QUEUE.md`, `RELEASE_READY.md`, `RELEASE_QUEUE_DONE.md`) and its `canon-overlay` rule file says where
  they live - the Git-ignored `docs/specifications/`, rendered from the ledger by the harness's plan tool. No gate
  checks the prefix.
- **`HARNESS-PROFILE` - a bound consumer.** `.sza-profile.json` exists since 2026-10-29 (the
  stamp declares `ledgerShape` 1 with no `ledgerFile`; the repository's ledger is the root `CHANGELOG.md`, and the
  dev-log tools are not used). A project that does not use the dev-log tools sets `paths.changelog` empty, because
  a dev-log target is never derived from another file: the profile carries `"changelog": ""` under `paths` since
  2026-11-15 (ticket L0331; read back through the harness, `paths.changelog` is the empty string).
- Enforcement comes from the `sza` plugin's hooks, never a second local copy of them.
