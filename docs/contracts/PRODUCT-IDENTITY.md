# Pointer - `PRODUCT-IDENTITY`

| | |
| --- | --- |
| **Id** | `PRODUCT-IDENTITY` |
| **Version** | 0.4 (draft). Windows adopts the family master in section 3.3, added in 0.2. The registry records conformance evidence and release checks. |
| **Home** | `product-identity/README.md` in the shared contracts catalog |
| **Role here** | consumer - the program and installer icon, the MSIX and Microsoft Store logos, the site, the README head, the help pages, the social cards and the family-map card |

## What this repository holds

- The generator `tools/Build-ProductIdentity.ps1` composes the Windows vector master and its renditions from
  `assets/identity/family/fastmediasorter/`. Its `-Check` compares generated files and the resx copy with a fresh
  generation, verifies the two winget icon declarations and compares `family.sha256` with the shared catalog.
  Choose the catalog with `-CatalogRoot`, `SZA_CONTRACTS_ROOT` or `FMS_CONTRACTS_ROOT`.
- The surface paths and hashes are in `assets/identity/identity-manifest.json`. The release viewer ICO goes into
  both viewer builds. Modern debug builds use the debug drawing. The Share Manager embeds its own window icon and
  both mono tray renditions. The MSIX build stages the manifest's viewer and Share Manager logos.
- `tools/New-SocialCard.ps1` uses the dark master and the Manrope ExtraBold outlines in
  `assets/identity/master/wordmark.svg`. To refresh the outlines after a naming change, run
  `python tools/Build-IdentityWordmark.py <Manrope.ttf>` with FontTools and the pinned variable font from
  [the Manrope upstream](https://raw.githubusercontent.com/aaronbell/manrope/6f81ebecdf65e4463b798cc07b16a4f8d5216917/fonts/variable/Manrope%5Bwght%5D.ttf).
  The family typeface record identifies the SIL Open Font License 1.1. The output contains the name's outlines.
- Store screenshots come from `publishing/store/make-store-screenshots.ps1` (rule 7). The release updates the
  site, Store listing, GitHub social preview and hub card together with the packages.
