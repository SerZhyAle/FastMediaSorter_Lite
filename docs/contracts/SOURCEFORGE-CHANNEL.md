# SOURCEFORGE-CHANNEL - pointer

| | |
| --- | --- |
| **Id** | `SOURCEFORGE-CHANNEL` |
| **Version** | **2026-11-26, FMSWIN-0415 catch-up (slice S2):** every registry row of this product named here is at the catalog's current version. `SOURCEFORGE-CHANNEL` 0.1 - row `partial 0.1`: read 0.1 at 0.1; eligibility, outreach draft and pointer hold, rule 3 slug exception of 2026-11-22 stands. Open: live sitting for rules 4-17 and the section 4 read-backs, needs the owner's browser (FMSWIN-0382). Earlier reading (as written before 2026-11-26): 0.1 (draft, read 2026-11-21 in ticket FMSWIN-0382; rule-3 exception recorded 2026-11-22) |
| **Home** | `sourceforge/README.md` in the shared contracts catalog |
| **Role here** | **consumer** - SourceForge project listing, one-time Files and Git imports, metadata, and SHA-256 download integrity check (`FMSWIN-0207` T-10, `FMSWIN-0382`) |

## What this repository holds

- **Eligibility (`SOURCEFORGE-CHANNEL` rule 1):** public repository `SerZhyAle/FastMediaSorter_Lite` under MIT (`LICENSE`), Windows desktop GUI shape (`W`).
- **Outreach draft (`FMSWIN-0382`):** `docs/specifications/done/207_promotion/outreach/sourceforge.md` holds the URL name (`fastmediasorter`, under the dated rule-3 exception below), Short Summary (< 70 bytes), Full Description (<= 1000 characters, rule 12), homepage, issue-tracker support URL, `assets/icons/store-icon-256.png` from `assets/identity/identity-manifest.json` (rule 13), categories, default download (`FastMediaSorter-<version>-windows-x64-setup.exe`, rule 15), Files/Git@git import settings (rules 6, 8-11), executor tags, and the SHA-256 verification script (rules 16-17, adapted to the `vYY.M.D.HHmm` tag pattern).
- **Live state:** on 2026-11-22 (quiz in `FMSWIN-0382`), the owner chose `fastmediasorter` and authorized Create, one-time Files/Git@git imports, and Metadata save. On 2026-11-25 (quiz) the owner cancelled the earlier deferral of the live sitting, so it waits on no release. It has not run: it needs an attended session in the owner's browser (`BlockQuestions` on that `DO:`).

## Dated exceptions

- **2026-11-22 - `SOURCEFORGE-CHANNEL` rule 3 (URL name `fastmediasorter` instead of `fastmediasorter-lite`):** Rule 3 specifies the lower-case repository slug (`fastmediasorter-lite` with `_` -> `-`). By owner quiz decision in `FMSWIN-0382` (2026-11-22), this product uses `fastmediasorter` because `docs/guides/PRODUCT_NAMING.md` section 1 and rule 3.4 retire `"Lite"` from visible text, a new public SourceForge URL is not a frozen technical anchor, and `fastmediasorter` matches the winget `Moniker`. Compensating behaviour: `Full Description` names `https://github.com/SerZhyAle/FastMediaSorter_Lite` as the development home, and the create sitting checks 404 at `/projects/fastmediasorter/` and `/p/fastmediasorter/` before Create. Recorded in the shared catalog registry (`Section 3. Exceptions`); review condition: when the live SourceForge project is created, or if `fastmediasorter` is already taken on SourceForge.

## Conformance rules held at the live sitting

- Never use the project-creating importer (rule 4: use `add_project` first); expect an empty Git tool at `code` and import Git at mount point `git` (rule 6).
- Use the Files one-time `"the import form"` and never `"Set up"` (rule 9); keep Tickets and Wiki on GitHub (rule 11).
- Record all five live read-back items of `SOURCEFORGE-CHANNEL` section 4 in `FMSWIN-0207` and `207_promotion/outreach/sourceforge.md` when the sitting completes.
