# SOURCEFORGE-CHANNEL - pointer

| | |
| --- | --- |
| **Id** | `SOURCEFORGE-CHANNEL` |
| **Version** | 0.1 (draft, read 2026-11-21 in ticket FMSWIN-0382) |
| **Home** | `sourceforge/README.md` in the shared contracts catalog |
| **Role here** | **consumer** - SourceForge project listing, one-time Files and Git imports, metadata, and SHA-256 download integrity check (`FMSWIN-0207` T-10, `FMSWIN-0382`) |

## What this repository holds

- **Eligibility (`SOURCEFORGE-CHANNEL` rule 1):** public repository `SerZhyAle/FastMediaSorter_Lite` under MIT (`LICENSE`), Windows desktop GUI shape (`W`).
- **Outreach draft (`FMSWIN-0382`):** `docs/specifications/done/207_promotion/outreach/sourceforge.md` holds the URL name (`fastmediasorter-lite`, with `_` -> `-` for rule 3), Short Summary (< 70 bytes), Full Description (<= 1000 characters, rule 12), homepage, issue-tracker support URL, `assets/icons/store-icon-256.png` from `assets/identity/identity-manifest.json` (rule 13), categories, default download (`FastMediaSorter-<version>-windows-x64-setup.exe`, rule 15), Files/Git@git import settings (rules 6, 8-11), executor tags, and the SHA-256 verification script (rules 16-17, adapted to the `vYY.M.D.HHmm` tag pattern).
- **Live state:** creation, imports, metadata save, and live integrity verification wait for the owner's SourceForge browser session and explicit go (`FMSWIN-0382`, `BlockQuestions`).

## Conformance rules held at the live sitting

- Never use the project-creating importer (rule 4: use `add_project` first); expect an empty Git tool at `code` and import Git at mount point `git` (rule 6).
- Use the Files one-time `"the import form"` and never `"Set up"` (rule 9); keep Tickets and Wiki on GitHub (rule 11).
- Record all five live read-back items of `SOURCEFORGE-CHANNEL` section 4 in `FMSWIN-0207` and `207_promotion/outreach/sourceforge.md` when the sitting completes.
