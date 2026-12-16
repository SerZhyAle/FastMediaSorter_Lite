# UI standard owner acceptance - family checklist and window walk

> Status: **stage B of FMSWIN-0523 (criterion B-5, ticket `FMSWIN-0575`). Owner acceptance sitting held 2026-12-04: all nine families (UI-01..UI-54) and the live window walk accepted; no rejection, no assumption overruled (see Recorded outcome below).**
> Once a row is accepted here and recorded in [UI_STANDARD_INVENTORY](UI_STANDARD_INVENTORY.md), the form of that control changes only by a new owner decision made in this same place, and the inventory is updated in the same step. The source-scan check `scripts/Test-UiStandard.ps1` (`FMSWIN-0536`, `Invoke-Tests.ps1 -Fast -Area ui`) refuses any private variant of an accepted control.
> Companion guides: [UI_STANDARD_INVENTORY](UI_STANDARD_INVENTORY.md) (54 rows `UI-01`..`UI-54`), [UI_STANDARD_MATRIX](UI_STANDARD_MATRIX.md) (window coverage and findings), [UI_STANDARD_BEHAVIOUR](UI_STANDARD_BEHAVIOUR.md) (interaction trials and B-4 open items), and [UNIFIED_UI_CONTRACTS](UNIFIED_UI_CONTRACTS.md) (contracts and size-profile record). Study findings live in ticket `FMSWIN-0573` (`findings.md`).

## How to run the acceptance sitting

Acceptance runs in two parts (owner decision `Q523-4`, 2026-12-02: family by family from one reference gallery, then a live walk through each window):

1. **Open the built-program reference gallery** (generated from `scripts/ui-standard-gallery.json`, build `26.12.3.1718`, kept locally on this machine and never committed):
   - Primary gallery (`FMSWIN-0597`, 207 pictures, 50 of 54 inventory rows, includes `viewer/floating-chrome`, `settings/recipients`, `share-main/mounted-disk`, `settings/resources` open menu, `settings/general` tooltip, and `exchange.account.add` error state):
     `temp\FMSWIN-0597\gallery\index.html`
   - Complete 24-target gallery (`FMSWIN-0572`, 192 pictures, 47 of 54 inventory rows, includes `settings/q.send-logs` which is absent from the 207-picture set):
     `temp\FMSWIN-0572\gallery2\index.html`
   - Rebuild either page from its folder at any time with:
     `pwsh -NoProfile -File .\scripts\Build-UiGallery.ps1 -ReferenceManifest .\scripts\ui-standard-gallery.json -Dir <gallery-folder>`
2. **Walk Part A (families 1..9, rows `UI-01`..`UI-54`)**: inspect each family in the gallery, note any open defects already queued (column 4) and any `assumed (owner may overrule)` exceptions so they can be confirmed or overruled in the same sitting, and mark `[x] Accept` or `[x] Reject` with date and accepted screenshot name.
3. **Walk Part B (live window walk)**: launch each window of the built program (`bin\Release\FastMediaSorter_LITE.exe` and `bin\Release\FastMediaSorterCompanion.exe`) via the `APP-COMMANDS` lines in Part B below, checking especially the 3 live-only rows with no gallery picture (`UI-05`, `UI-29`, `UI-36`), the `files` and `editor` windows, floating chrome/menus/transport bar, and the Share Manager tray menus.
4. **Record the outcome (Part C)**: copy each accepted date and screenshot name into the `Owner acceptance` column of [UI_STANDARD_INVENTORY](UI_STANDARD_INVENTORY.md), and file one `bugfix-` ticket with the owner's rejection words verbatim for every rejected family (leaving its row `-` until a re-shown capture is accepted).

Coverage summary on build `26.12.3.1718`:
- **50 of 54 rows** have live built-program pictures across the two local galleries (`temp\FMSWIN-0597\gallery` + `temp\FMSWIN-0572\gallery2`).
- **3 rows** are inspected live in Part B (no gallery picture): `UI-05` (Data tree in `files`), `UI-29` (hand-written bodies `files` and `editor`), and `UI-36` (D9 floating notice / on-air chip).
- **1 row** is N/A: `UI-34` (Tabs - zero windows in the product use tabs).
- **Not checkable on this machine (B-4 open items, [UI_STANDARD_BEHAVIOUR](UI_STANDARD_BEHAVIOUR.md))**: physical other-scale / mixed-DPI monitors, live Windows High Contrast (`SystemInformation.HighContrast = True`), spoken screen-reader output, and touch-profile hardware / tray menu OS-version DPI measurement.

---

## Part A - Family-by-family acceptance (`UI-01`..`UI-54`)

Every row matches [UI_STANDARD_INVENTORY](UI_STANDARD_INVENTORY.md) in family order. Picture labels use `<window>/<entry>[<state>]` matching `scripts/ui-standard-gallery.json` (`0572` = `temp\FMSWIN-0572\gallery2`, `0597` = `temp\FMSWIN-0597\gallery`). Defects already filed as `Draft` or `Partial` are listed so they are not filed twice; defects already `Implemented` after build `26.12.3.1718` (`FMSWIN-0584`, `0588`, `0589`, `0590`, `0592`, `0594`, `0598`) are visible on the current `bin\Release` build in Part B.

## 1. Window and navigation

| Id | Control | Gallery pictures (build `26.12.3.1718`) | Open defects / recorded exceptions | Decision | Date & accepted screenshot | Notes / rejection (verbatim) |
| --- | --- | --- | --- | --- | --- | --- |
| UI-01 | Window shell | `settings/general`, `share-main/overview`, `scheduled-manager/scheduled`, `scheduled-history/scheduled-history`, `exchange-server/exchange` (`0572`, `0597`) | `FMSWIN-0596` (`BlockNeedUserTest`, viewer `quit`); `files` and `editor` shells live in Part B | `[x] Accept` | 2026-12-04, settings/general | - |
| UI-02 | Left menu tree | `settings/general`, `share-main/overview`, `exchange-server/exchange` (`0572`, `0597`) | `FMSWIN-0614` (`Draft`, jump-row badge inset) | `[x] Accept` | 2026-12-04, settings/general | - |
| UI-03 | Menu groups (FMSWIN-0522) | `settings/general`, `share-main/overview`, `exchange-server/exchange` (`0572`, `0597`) | `FMSWIN-0601` (`Draft`, Settings group headings in upper case); `Q523-5` assumed (every group folds, general page only with own content) | `[x] Accept` | 2026-12-04, settings/general | - |
| UI-04 | Jump row | `share-main/overview`, `exchange-server/exchange` (`0572`, `0597`) | `FMSWIN-0595` (`Partial`, jump text clip), `FMSWIN-0614` (`Draft`, jump badge clipped) | `[x] Accept` | 2026-12-04, share-main/overview | - |
| UI-05 | Data tree (places) | None in gallery (`files` window not captured) - inspect live in Part B | None open | `[x] Accept` | 2026-12-04, live build 26.12.3.2332 | - |
| UI-06 | Page header | `settings/general`, `share-main/overview`, `scheduled-manager/scheduled`, `scheduled-history/scheduled-history`, `exchange-server/exchange` (`0572`, `0597`) | `FMSWIN-0618` (`Draft`, overview header/checks polish) | `[x] Accept` | 2026-12-04, settings/general | - |
| UI-07 | Search boxes | `settings/general`, `share-main/overview`, `exchange-server/exchange` (`0572`, `0597`) | None open (`FMSWIN-0585` fixed in source) | `[x] Accept` | 2026-12-04, settings/general | - |
| UI-08 | Status line | `settings/general`, `share-main/overview`, `scheduled-manager/scheduled` (`0572`, `0597`); `viewer/floating-chrome` (`0597`) | `FMSWIN-0618` (`Draft`, Share Manager status polish); `FMSWIN-0528` assumed (editor uses window status line, per-pane status kept in `KitBarSurface`) | `[x] Accept` | 2026-12-04, settings/general | - |
| UI-09 | Sparse-page flow | `settings/general` (`0572`, `0597`) | `FMSWIN-0602` (`Draft`, wide rows centred above 832 units), `FMSWIN-0607` (`Draft`, `account.add` group band) | `[x] Accept` | 2026-12-04, settings/general | - |

## 2. Groups and rows

| Id | Control | Gallery pictures (build `26.12.3.1718`) | Open defects / recorded exceptions | Decision | Date & accepted screenshot | Notes / rejection (verbatim) |
| --- | --- | --- | --- | --- | --- | --- |
| UI-10 | Collapsible group | `settings/general`, `share-main/live`, `share-main/network`, `exchange-server/exchange` (`0572`, `0597`) | `FMSWIN-0605` (`Draft`, group command labels/glyphs), `FMSWIN-0607` (`Draft`, `account.add`), `FMSWIN-0617` (`Draft`), `FMSWIN-0618` (`Draft`, overview `Проверки` collapsed by default) | `[x] Accept` | 2026-12-04, settings/general | - |
| UI-11 | Setting row, description and hint | `settings/general`, `share-main/live`, `share-main/network`, `exchange-server/exchange` (`0572`, `0597`) | `FMSWIN-0595` (`Partial`), `FMSWIN-0602` (`Draft`, wide row alignment), `FMSWIN-0617` (`Draft`, duplicate `welcome_replay` caption/button) | `[x] Accept` | 2026-12-04, settings/general | - |
| UI-12 | Apply modes and validation | `settings/general`, `share-main/network` (`0572`, `0597`); `exchange-server/exchange.account.add[error]` (`0597`) | `FMSWIN-0615` (`Draft`, validation error duplicates description hint) | `[x] Accept` | 2026-12-04, settings/general | - |

## 3. Editors

| Id | Control | Gallery pictures (build `26.12.3.1718`) | Open defects / recorded exceptions | Decision | Date & accepted screenshot | Notes / rejection (verbatim) |
| --- | --- | --- | --- | --- | --- | --- |
| UI-13 | Check box and other on/off options | `settings/general`, `share-main/live`, `scheduled-manager/scheduled-operation` (`0572`, `0597`); `settings/recipients` (`0597`) | None open (`FMSWIN-0594` RTL check mark fixed in source) | `[x] Accept` | 2026-12-04, settings/general | - |
| UI-14 | Choice editor | `settings/general`, `share-main/live`, `scheduled-manager/scheduled-operation`, `exchange-server/exchange.account.add` (`0572`, `0597`); `settings/recipients`, `exchange.account.add[error]` (`0597`) | None open (`FMSWIN-0587` UIA item names fixed in source) | `[x] Accept` | 2026-12-04, settings/general | - |
| UI-15 | Text editor, read-only text, path | `settings/documents-converter`, `settings/res_Edit`, `scheduled-manager/scheduled-operation`, `exchange-server/exchange.account.add` (`0572`, `0597`); `exchange.account.add[error]`, `viewer/floating-chrome` (`0597`) | `FMSWIN-0599` (`BlockNeedUserTest`, read-only box focus frame), `FMSWIN-0605` (`Draft`, «Выбрать..» vs «Обзор..»), `FMSWIN-0613` (`Draft`, text vs secret width) | `[x] Accept` | 2026-12-04, settings/documents-converter | - |
| UI-16 | Number editor | `settings/documents-converter`, `share-main/network`, `scheduled-manager/scheduled-operation` (`0572`, `0597`); `settings/recipients` (`0597`) | `FMSWIN-0600` (`Draft`, unthemed system slider); `FMSWIN-0584`, `0589`, `0590` fixed in source | `[x] Accept` | 2026-12-04, settings/documents-converter | - |
| UI-17 | Shortcut editor | `settings/hotkeys` (`0572`, `0597`) | `FMSWIN-0595` (`Partial`, `BracketLeft`), `FMSWIN-0608` (`Draft`, key caps joined by `+`), `FMSWIN-0618` (`Draft`, hotkeys polish) | `[x] Accept` | 2026-12-04, settings/hotkeys | - |
| UI-18 | Secret editor (PIN, password) | `settings/resources`, `settings/res_Edit`, `ask/phone-code`, `share-main/dlg-password-change`, `exchange-server/exchange.account.add` (`0572`, `0597`); `exchange.account.add[error]` (`0597`) | `FMSWIN-0599` (`BlockNeedUserTest`, password focus frame), `FMSWIN-0613` (`Draft`, secret vs text width) | `[x] Accept` | 2026-12-04, settings/resources | - |
| UI-19 | Editor states | `exchange-server/exchange.account.add[error]`, `settings/recipients` (`0597`) | `FMSWIN-0599` (`BlockNeedUserTest`), `FMSWIN-0611` (`Draft`, disabled answer border), `FMSWIN-0615` (`Draft`, validation hint); `FMSWIN-0588` dark accent fixed in source | `[x] Accept` | 2026-12-04, exchange-server/exchange.account.add[error] | - |

## 4. Buttons and commands

| Id | Control | Gallery pictures (build `26.12.3.1718`) | Open defects / recorded exceptions | Decision | Date & accepted screenshot | Notes / rejection (verbatim) |
| --- | --- | --- | --- | --- | --- | --- |
| UI-20 | Buttons | `settings/general`, `settings/hotkeys`, `settings/q.settings-defaults`, `share-main/hosting`, `share-main/dlg-disconnect`, `scheduled-history/sched-clear-history` (`0572`, `0597`); `settings/recipients`, `viewer/floating-chrome` (`0597`) | `FMSWIN-0605` (`Draft`, command glyphs/labels), `FMSWIN-0611` (`Draft`, disabled answer frame); `FMSWIN-0532` (floating chrome shell stays) and `FMSWIN-0534` (text-only reading-end answers; Save is `Affirmative`) assumed, owner may overrule | `[x] Accept` | 2026-12-04, settings/general | - |
| UI-21 | Glyph-only controls and their names | `settings/general` (`0572`, `0597`); `settings/general[tooltip]`, `viewer/floating-chrome` (`0597`) | None open | `[x] Accept` | 2026-12-04, settings/general | - |
| UI-22 | Command bar | `settings/resources`, `share-main/overview`, `share-main/hosting`, `scheduled-manager/scheduled`, `scheduled-history/scheduled-history`, `exchange-server/exchange-accounts` (`0572`, `0597`); `settings/recipients`, `viewer/floating-chrome` (`0597`) | `FMSWIN-0618` (`Draft`, scheduled list commands) | `[x] Accept` | 2026-12-04, settings/resources | - |
| UI-23 | Menus and context menus | `ask/phone-code`, `scheduled-history/sched-clear-history` (`0572`, `0597`); `settings/resources[menu-open]` (`0597`) | `FMSWIN-0612` (`Draft`, menu item alignment without glyph); `FMSWIN-0531` (`ChromeMenu` stays WinForms host aligned to kit metrics) assumed, owner may overrule; `FMSWIN-0549` (Share Manager tray menus stay permanent `UI-SIZING` section 8 system-menu variant, owner decision 2026-12-02) | `[x] Accept` | 2026-12-04, ask/phone-code | - |
| UI-24 | Link, shortcut text, rule | `settings/documents-converter`, `settings/about` (`0572`, `0597`) | `FMSWIN-0605` (`Draft`, portal link/button); `FMSWIN-0535` (F1 `HelpCardPanel` native `LinkLabel`s inside media-view exception) assumed, owner may overrule | `[x] Accept` | 2026-12-04, settings/documents-converter | - |

## 5. Lists and details

| Id | Control | Gallery pictures (build `26.12.3.1718`) | Open defects / recorded exceptions | Decision | Date & accepted screenshot | Notes / rejection (verbatim) |
| --- | --- | --- | --- | --- | --- | --- |
| UI-25 | List with columns | `settings/hotkeys`, `settings/resources`, `share-main/overview`, `share-main/dlg-ec-log`, `scheduled-manager/scheduled`, `scheduled-manager/scheduled-operation`, `scheduled-history/scheduled-history`, `exchange-server/exchange-accounts` (`0572`, `0597`); `settings/recipients`, `share-main/mounted-disk` (`0597`) | `FMSWIN-0595` (`Partial`, truncated «Тип» cell), `FMSWIN-0617` (`Draft`, `RecipientsPage` headers/175 % overflow), `FMSWIN-0618` (`Draft`); `FMSWIN-0529` (QR picture row content exception) assumed, owner may overrule | `[x] Accept` | 2026-12-04, settings/hotkeys | - |
| UI-26 | Selection | `settings/resources`, `share-main/overview`, `scheduled-manager/scheduled`, `scheduled-history/scheduled-history`, `exchange-server/exchange-accounts` (`0572`, `0597`); `settings/recipients`, `settings/resources[menu-open]` (`0597`) | `FMSWIN-0573` assumed (light uses system selection colour, dark uses darkened Windows accent; owner may overrule) | `[x] Accept` | 2026-12-04, settings/resources | - |
| UI-27 | Details pane | `settings/resources`, `share-main/overview`, `scheduled-manager/scheduled`, `scheduled-history/scheduled-history`, `exchange-server/exchange-accounts` (`0572`, `0597`); `settings/recipients` (`0597`) | None open | `[x] Accept` | 2026-12-04, settings/resources | - |
| UI-28 | Placeholder, empty, loading, error | `settings/resources`, `share-main/overview`, `scheduled-manager/scheduled`, `scheduled-history/scheduled-history`, `exchange-server/exchange-accounts` (`0572`, `0597`); `share-main/mounted-disk` (`0597`) | `FMSWIN-0603` (`Draft`, loading list missing indeterminate bar), `FMSWIN-0616` (`Draft`, `dlg-ec-log` empty state) | `[x] Accept` | 2026-12-04, settings/resources | - |
| UI-29 | Controls of a hand-written body | None in gallery (`files` and `editor` not captured) - inspect live in Part B | None open | `[x] Accept` | 2026-12-04, live build 26.12.3.2332 | - |

## 6. Feedback and status

| Id | Control | Gallery pictures (build `26.12.3.1718`) | Open defects / recorded exceptions | Decision | Date & accepted screenshot | Notes / rejection (verbatim) |
| --- | --- | --- | --- | --- | --- | --- |
| UI-30 | Information, success, warning, error and lock bars | `settings/resources`, `settings/about`, `share-main/overview`, `share-main/hosting`, `exchange-server/exchange` (`0572`, `0597`) | `FMSWIN-0606` (`Draft`, exchange offline note drawn as plain link text), `FMSWIN-0616` (`Draft`, warning bars on Network/General) | `[x] Accept` | 2026-12-04, settings/resources | - |
| UI-31 | The four part states | `settings/resources`, `share-main/overview`, `share-main/hosting`, `exchange-server/exchange` (`0572`, `0597`) | `FMSWIN-0602` (`Draft`, status row gap), `FMSWIN-0616` (`Draft`, Hosting/Resources status tones) | `[x] Accept` | 2026-12-04, settings/resources | - |
| UI-32 | Progress | `share-main/live` (`0572`, `0597`) | D2 progress dialogs live only (not captured in gallery) | `[x] Accept` | 2026-12-04, share-main/live | - |
| UI-33 | Tooltips | `settings/general[tooltip]` (`0597`); WinForms `ChromeToolTip` live in Part B | `FMSWIN-0533` (kit tooltip style adopted over system tooltip) assumed, owner may overrule | `[x] Accept` | 2026-12-04, settings/general[tooltip] | - |
| UI-34 | Tabs | None (`N/A` - zero windows in the product use tabs) | Confirm N/A status (no window declares tabs in [UI_STANDARD_MATRIX](UI_STANDARD_MATRIX.md) section 3) | `[x] N/A` | 2026-12-04, N/A (no user) | - |
| UI-35 | Scroll bars | `settings/general` (`0572`, `0597`) | `FMSWIN-0610` (`Draft`, dark-theme unthemed scroll bars) | `[x] Accept` | 2026-12-04, settings/general | - |
| UI-36 | Floating notice and on-air chip | None in gallery (D9 not captured) - inspect live in Part B | `FMSWIN-0609` (`Draft`, missing `FloatingNotice` theme keys); `FMSWIN-0535` (Share Manager tray balloons stay native OS shell notifications) assumed, owner may overrule | `[x] Accept` | 2026-12-04, live build 26.12.3.2332 | - |

## 7. Dialogs

| Id | Control | Gallery pictures (build `26.12.3.1718`) | Open defects / recorded exceptions | Decision | Date & accepted screenshot | Notes / rejection (verbatim) |
| --- | --- | --- | --- | --- | --- | --- |
| UI-37 | Dialog frame | `settings/res_Edit`, `settings/q.settings-defaults`, `ask/welcome`, `ask/phone-code`, `share-main/dlg-password-change`, `share-main/dlg-ec-log`, `share-main/dlg-disconnect`, `scheduled-manager/scheduled-operation`, `scheduled-history/sched-clear-history`, `exchange-server/exchange.account.add` (`0572`, `0597`); `settings/q.send-logs` (`0572`); `exchange.account.add[error]`, `share-main/mounted-disk` (`0597`) | `FMSWIN-0595` (`Partial`, cut `q.send-logs` row at 175 %), `FMSWIN-0604` (`Draft`, resizable dialogs show min/max buttons), `FMSWIN-0607` (`Draft`, `account.add` group band), `FMSWIN-0611` (`Draft`, disabled answer border); `FMSWIN-0534` (text-only reading-end answers) assumed, owner may overrule | `[x] Accept` | 2026-12-04, settings/res_Edit | - |
| UI-38 | The nine dialog frames | Same targets as `UI-37` (D1, D3, D4, D5, D6, D7, D8 pictured; D2 and D9 live in Part B) | `FMSWIN-0592` (`Implemented`, welcome dark step names), `FMSWIN-0598` (`Implemented`, D1/D3 heading/glyph), `FMSWIN-0617` (`Draft`); `FMSWIN-0534` (`q.batch-collision` explanations in `Detail`) assumed, owner may overrule | `[x] Accept` | 2026-12-04, settings/res_Edit | - |
| UI-39 | Message inside a dialog | `settings/q.settings-defaults`, `share-main/dlg-disconnect`, `scheduled-history/sched-clear-history` (`0572`, `0597`); `settings/q.send-logs` (`0572`) | `FMSWIN-0598` (`Implemented` after build `26.12.3.1718`, check live in Part B) | `[x] Accept` | 2026-12-04, settings/q.settings-defaults | - |
| UI-40 | Opening a window | `settings/general`, `settings/res_Edit` (`0572`, `0597`) | None open (`FMSWIN-0583` viewer panels over Settings fixed in source) | `[x] Accept` | 2026-12-04, settings/general | - |

## 8. Icons

| Id | Control | Gallery pictures (build `26.12.3.1718`) | Open defects / recorded exceptions | Decision | Date & accepted screenshot | Notes / rejection (verbatim) |
| --- | --- | --- | --- | --- | --- | --- |
| UI-41 | Glyph set | `settings/general` (`0572`, `0597`); `settings/resources[menu-open]`, `viewer/floating-chrome` (`0597`) | `FMSWIN-0605` (`Draft`, glyph consistency across windows), `FMSWIN-0612` (`Draft`, menu glyph column alignment) | `[x] Accept` | 2026-12-04, settings/general | - |
| UI-42 | Glyphs in the tree | `settings/general`, `share-main/overview`, `exchange-server/exchange` (`0572`, `0597`) | None open | `[x] Accept` | 2026-12-04, settings/general | - |
| UI-43 | Glyph in a page header | `settings/general`, `share-main/overview`, `exchange-server/exchange` (`0572`, `0597`) | None open (`FMSWIN-0588` dark accent contrast fixed in source - check live in Part B) | `[x] Accept` | 2026-12-04, settings/general | - |
| UI-44 | Status glyphs and tones | `settings/q.settings-defaults`, `share-main/overview`, `exchange-server/exchange` (`0572`, `0597`); `exchange-server/exchange.account.add[error]` (`0597`) | `FMSWIN-0606` (`Draft`, offline note tone), `FMSWIN-0616` (`Draft`, status tones) | `[x] Accept` | 2026-12-04, settings/q.settings-defaults | - |
| UI-45 | Glyph direction | `viewer/floating-chrome` (`0597`, `ru` and `ar`); kit glyphs also visible across `ar` captures | None open (`FMSWIN-0594` RTL check mark mirroring fixed in source) | `[x] Accept` | 2026-12-04, viewer/floating-chrome | - |

## 9. Cross-cutting approaches

| Id | Control | Gallery pictures (build `26.12.3.1718`) | Open defects / recorded exceptions | Decision | Date & accepted screenshot | Notes / rejection (verbatim) |
| --- | --- | --- | --- | --- | --- | --- |
| UI-46 | Colour roles and themes | `settings/general` (`0572`, `0597`); `viewer/floating-chrome` (`0597`) | `FMSWIN-0600` (`Draft`, slider), `FMSWIN-0610` (`Draft`, dark scroll bars); `FMSWIN-0530` (editor swatches/gesture preview; translucent floating panels under `APP-STYLE` rule 5) and `FMSWIN-0535` (`RecipientsOverlayWindow` inside media-view exception) assumed, owner may overrule; live High Contrast is B-4 open | `[x] Accept` | 2026-12-04, settings/general | - |
| UI-47 | Sizes, type and spacing | `settings/general`, `settings/documents-converter` (`0572`, `0597`); `viewer/floating-chrome` (`0597`) | `FMSWIN-0613` (`Draft`, text vs secret editor width); 24-unit compact profile exception in [UNIFIED_UI_CONTRACTS](UNIFIED_UI_CONTRACTS.md) section 2 | `[x] Accept` | 2026-12-04, settings/general | - |
| UI-48 | Scale | `settings/general` (`0572`, `0597`); `viewer/floating-chrome` (`0597`) - `100 %` and `175 %` | `FMSWIN-0595` (`Partial`, `q.send-logs` at `175 %`); physical other-scale / mixed-DPI monitors are B-4 open | `[x] Accept` | 2026-12-04, settings/general | - |
| UI-49 | Right-to-left | `settings/general` (`0572`, `0597`); `viewer/floating-chrome` (`0597`) - `ar` captures | `FMSWIN-0594` (`Implemented` after build `26.12.3.1718` - verify live in Part B if needed) | `[x] Accept` | 2026-12-04, settings/general | - |
| UI-50 | Keyboard and focus | `settings/general` (`0572`, `0597`); `exchange-server/exchange.account.add[error]`, `viewer/floating-chrome` (`0597`) | `FMSWIN-0542` (`BlockNeedUserTest`, video transport focus rect live check), `FMSWIN-0599` (`BlockNeedUserTest`, password/read-only focus frame) | `[x] Accept` | 2026-12-04, settings/general | - |
| UI-51 | Screen-reader names | `settings/general` (`0572`, `0597`) | Spoken screen-reader output is B-4 open (`FMSWIN-0586`, `0587` UIA fixes implemented) | `[x] Accept` | 2026-12-04, settings/general | - |
| UI-52 | Strings and languages | `settings/general` (`0572`, `0597`) | `FMSWIN-0595` (`Partial`, plural/label fixes), `FMSWIN-0617` (`Draft`), `FMSWIN-0618` (`Draft`) | `[x] Accept` | 2026-12-04, settings/general | - |
| UI-53 | Window placement | `settings/general` (`0572`, `0597`) | Check close/reopen placement live in Part B | `[x] Accept` | 2026-12-04, settings/general | - |
| UI-54 | Help route | `settings/general` (`0572`, `0597`) | `FMSWIN-0535` (`Main_Form` skipped by `?` route; F1 opens `HelpCardPanel` overlay inside media-view exception) assumed, owner may overrule | `[x] Accept` | 2026-12-04, settings/general | - |

---

## Part B - Live window walk (`APP-COMMANDS`)

Run from the repository root against the built mainline executables in `bin\Release\` (`FastMediaSorter_LITE.exe` and `FastMediaSorterCompanion.exe`; command reference in [CLI.md](../CLI.md)). Use `Start-Process -Wait -PassThru` in PowerShell or `start /wait` in `cmd`.

### 1. Viewer Settings (`settings`)

```powershell
Start-Process .\bin\Release\FastMediaSorter_LITE.exe -ArgumentList 'settings open general' -Wait -PassThru
Start-Process .\bin\Release\FastMediaSorter_LITE.exe -ArgumentList 'settings open documents-converter' -Wait -PassThru
Start-Process .\bin\Release\FastMediaSorter_LITE.exe -ArgumentList 'settings open hotkeys' -Wait -PassThru
Start-Process .\bin\Release\FastMediaSorter_LITE.exe -ArgumentList 'settings open resources' -Wait -PassThru
Start-Process .\bin\Release\FastMediaSorter_LITE.exe -ArgumentList 'settings open recipients' -Wait -PassThru
Start-Process .\bin\Release\FastMediaSorter_LITE.exe -ArgumentList 'settings open about' -Wait -PassThru
```

Check: left menu groups (`UI-02`, `UI-03`), `Ctrl+F` search (`UI-07`), collapsible groups (`UI-10`), editors and states (`UI-13`..`UI-19`), tooltips (`UI-33`), `F1`/`?` help (`UI-54`), live light/dark switch (`UI-46`), and D1/D5 dialogs (`res_Edit`, `q.settings-defaults`, `q.send-logs`).

### 2. Viewer main window, floating chrome, video transport, `files` and `editor`

```powershell
# Open a scratch image or folder (avoid real user folders during acceptance checks):
Start-Process .\bin\Release\FastMediaSorter_LITE.exe -ArgumentList 'open <path-to-sample-image>' -Wait -PassThru
# Open a scratch video to check the video transport bar and F10 focus (FMSWIN-0542):
Start-Process .\bin\Release\FastMediaSorter_LITE.exe -ArgumentList 'open <path-to-sample-video>' -Wait -PassThru
```

- **Main window chrome (`Main_Form`)**: check floating toolbar buttons and held toggles (`UI-20`, `UI-22`), `ChromeMenu` popups (`UI-23`), `ChromePathBox` (`UI-15`), `ChromeToolTip` (`UI-33`), F1 `HelpCardPanel` (`UI-24`, `UI-54`), and `F10` focus navigation on chrome and video transport (`UI-50`, `FMSWIN-0542`).
- **File panel (`files`, no standalone CLI verb per 2026-12-01 decision)**: with the viewer open on a folder, press `F3` (or click the File Panel button on row 1) to inspect `UI-05` (places data tree) and `UI-29` (hand-written body: `KitTree`, `KitPathBar`, `KitBarSurface`, `KitList`, `DetailsPane`, `KitTextBox`).
- **Image editor (`editor`, no standalone CLI verb per 2026-12-01 decision)**: with the viewer open on an image, click Edit on row 2 (or press its hotkey) to inspect `UI-29` (`KitCommandBar` wrapping/swatches/toggles, `KitAnswerRow`, window status line, `PhotoSurround` and crop roles).

### 3. Share Manager main window (`share-main`)

```powershell
Start-Process .\bin\Release\FastMediaSorterCompanion.exe -ArgumentList 'show --page overview' -Wait -PassThru
Start-Process .\bin\Release\FastMediaSorterCompanion.exe -ArgumentList 'show --page live' -Wait -PassThru
Start-Process .\bin\Release\FastMediaSorterCompanion.exe -ArgumentList 'show --page network' -Wait -PassThru
Start-Process .\bin\Release\FastMediaSorterCompanion.exe -ArgumentList 'show --page hosting' -Wait -PassThru
Start-Process .\bin\Release\FastMediaSorterCompanion.exe -ArgumentList 'show --page disks' -Wait -PassThru
Start-Process .\bin\Release\FastMediaSorterCompanion.exe -ArgumentList 'show --page exchange-account' -Wait -PassThru
Start-Process .\bin\Release\FastMediaSorterCompanion.exe -ArgumentList 'broadcast open' -Wait -PassThru
```

Check: jump rows (`UI-04`), state/lock bars and part states (`UI-30`, `UI-31`), level meter (`UI-32`), D1/D4/D5/D6/D8 dialogs (`MountedDisk`, `dlg-password-change`, `dlg-disconnect`, `dlg-ec-log`), and D9 floating notice / on-air chip (`UI-36`).

### 4. Scheduled operations (`scheduled-manager`) and history (`scheduled-history`)

```powershell
Start-Process .\bin\Release\FastMediaSorterCompanion.exe -ArgumentList 'schedule open' -Wait -PassThru
Start-Process .\bin\Release\FastMediaSorterCompanion.exe -ArgumentList 'show --page scheduled-history' -Wait -PassThru
```

Check: `SinglePage` shell (`UI-01`), page header (`UI-06`), list + command bar + details pane (`UI-22`, `UI-25`, `UI-27`, `UI-28`), and the operation editor dialog (`scheduled-operation`, D5 with hosted `ListSetting`).

### 5. Media Exchange Server (`exchange-server`)

```powershell
Start-Process .\bin\Release\FastMediaSorterCompanion.exe -ArgumentList 'show --page exchange' -Wait -PassThru
Start-Process .\bin\Release\FastMediaSorterCompanion.exe -ArgumentList 'show --page exchange-accounts' -Wait -PassThru
```

Check: shell, left menu groups, jump row, status/offline note (`UI-30`), accounts list and command bar (`UI-22`, `UI-25`), and `exchange.account.add` dialog (`UI-12`, `UI-18`, `UI-19`, `UI-37`).

### 6. Share Manager tray menus (`FMSWIN-0549`)

```powershell
Start-Process .\bin\Release\FastMediaSorterCompanion.exe -ArgumentList 'start --silent' -Wait -PassThru
```

Check: right-click the Share Manager tray icon in light and dark themes (`UI-23` permanent `UI-SIZING` section 8 system-menu variant: no bold first row, themed palette roles, system menu font and geometry).

### Window walk sign-off

| Window / surface | Launch command (`APP-COMMANDS`) | Live-only items to verify | Verdict | Notes |
| --- | --- | --- | --- | --- |
| `settings` | `FastMediaSorter_LITE.exe settings open general` | Hover, tooltips, live theme/RTL switch, placement (`UI-33`, `UI-46`, `UI-53`) | `[x] Pass` | Passed 2026-12-04 |
| `Main_Form` (floating chrome, menus, transport) | `FastMediaSorter_LITE.exe open <sample>` | `ChromeMenu`, `ChromeToolTip`, `HelpCardPanel`, transport `F10` (`UI-23`, `UI-33`, `UI-50`) | `[x] Pass` | Passed 2026-12-04 |
| `files` | `FastMediaSorter_LITE.exe open <folder>` + `F3` | `UI-05` places tree, `UI-29` hand-written body (no gallery picture) | `[x] Pass` | Passed 2026-12-04 |
| `editor` | `FastMediaSorter_LITE.exe open <image>` + Edit | `UI-29` hand-written body, swatches, answer row, status line (no gallery picture) | `[x] Pass` | Passed 2026-12-04 |
| `share-main` | `FastMediaSorterCompanion.exe show --page overview` | Jump rows, dialogs D1/D4/D5/D6/D8, D9 toast/on-air chip (`UI-36`) | `[x] Pass` | Passed 2026-12-04 |
| `scheduled-manager` | `FastMediaSorterCompanion.exe schedule open` | Operation list, D5 editor with hosted list | `[x] Pass` | Passed 2026-12-04 |
| `scheduled-history` | `FastMediaSorterCompanion.exe show --page scheduled-history` | Two-line history rows, clear-history dialog | `[x] Pass` | Passed 2026-12-04 |
| `exchange-server` | `FastMediaSorterCompanion.exe show --page exchange` | Accounts list, `account.add` validation/focus | `[x] Pass` | Passed 2026-12-04 |
| Share Manager tray menus | `FastMediaSorterCompanion.exe start --silent` | `FMSWIN-0549` system-menu variant in light and dark (`UI-23`) | `[x] Pass` | Passed 2026-12-04 |

---

## Part C - Recording the outcome and change control

1. **Accepted rows**: write `<yyyy-MM-dd>, <accepted-screenshot-name>` (or `<yyyy-MM-dd>, live build <version>` for `UI-05`, `UI-29`, `UI-36`; `<yyyy-MM-dd>, N/A (no user)` for `UI-34`) into the `Owner acceptance` column of [UI_STANDARD_INVENTORY](UI_STANDARD_INVENTORY.md), and update its header status from awaiting acceptance to accepted.
2. **Rejected families or rows**: for each rejected family, file a `bugfix-` Draft ticket against that family carrying the owner's rejection words verbatim; keep its row `-` in [UI_STANDARD_INVENTORY](UI_STANDARD_INVENTORY.md) until a re-shown capture is accepted.
3. **Overruled assumptions**: record any overruled `assumed (owner may overrule)` item beside its row and file a follow-up ticket for the change.
4. **Governance after acceptance**: once accepted, the form of an accepted control changes only by a new decision of the owner recorded in this guide and in [UI_STANDARD_INVENTORY](UI_STANDARD_INVENTORY.md) in the same step; `scripts/Test-UiStandard.ps1` (`FMSWIN-0536`) continues to refuse any private variant of an accepted control.
5. **Stage C gate**: Stage C tickets (`FMSWIN-0576`..`0581`: kit packaging, web component library, contract proposals, technical documentation and starting guide) begin only after `FMSWIN-0575` records owner acceptance.

---

## Recorded outcome (2026-12-04)

Owner acceptance sitting held 2026-12-04 (attended quiz sitting, ticket FMSWIN-0575). The two reference
galleries (build 26.12.3.1718) were opened for the owner; the live part ran on `bin\Release` build `26.12.3.2332`
(viewer on generated samples, the Share Manager overview and the scheduled operations window).

- All nine families, every row `UI-01`..`UI-54`, accepted, whole family each. No family or row rejected;
  no `bugfix-` ticket to file.
- Every `assumed (owner may overrule)` exception listed in Part A was confirmed in the same sitting; none overruled.
- `UI-05`, `UI-29`, `UI-36` accepted live (no gallery picture), recorded as `2026-12-04, live build 26.12.3.2332`;
  `UI-34` confirmed N/A. Every window of the Part B walk passed.
- Open defect tickets listed in Part A stay queued as filed; the B-4 items that cannot be checked on this
  machine (live High Contrast, physical mixed-DPI monitors, spoken screen-reader output) stay open in
  [UI_STANDARD_BEHAVIOUR](UI_STANDARD_BEHAVIOUR.md).
- Per-row verdicts are recorded in the `Date & accepted screenshot` column of Part A, the Part B sign-off
  table, and the `Owner acceptance` column of [UI_STANDARD_INVENTORY](UI_STANDARD_INVENTORY.md).
- This record satisfies the Stage C gate of Part C item 5; from this date the post-acceptance change control
  of Part C applies.
