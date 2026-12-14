# UI standard matrix - every window and dialog against the inventory rows

> Status: **stage A of FMSWIN-0523, written 2026-12-02 (ticket FMSWIN-0527), updated 2026-12-03 by FMSWIN-0537 on local build `26.12.3.0551`. All Stage A-5 defects (`FMSWIN-0552`..`0556`, `FMSWIN-0564`, `FMSWIN-0565`) are verified fixed (`1470/1470` non-desktop `Ui.Tests` pass, 0 layout faults across all 8 window groups / 25,896 scenes, `editor` re-verified with 480 scenes and 16 fresh captures on `26.12.3.0551`). Only `WinSta0\Default` live `product-exe` captures (`-Shown -Set live`), `NavRailFacts.K1_OpenRowIsPixelIdentical`, and live walkthroughs (`FMSWIN-0542`, `FMSWIN-0549` tray menu) stay ahead of Stage B owner acceptance by eye.**
> The rows are [UI_STANDARD_INVENTORY](UI_STANDARD_INVENTORY.md) (UI-01..UI-54). The evidence (file and line for every
> mark and every finding) is in the working files of tickets `FMSWIN-0527` (`matrix/kit-windows.md`,
> `matrix/dialogs.md`, `matrix/winforms-chrome.md`) and `FMSWIN-0537` (`evidence/log.md`) (cited by ticket id, not
> linked: a ticket folder moves when its status changes).
> This guide holds the result: the window list, the marks, the findings, the families a removal followed, and the built-program verification ledger.

## 1. How to read it

- **C** conforms: the window or dialog is declared on the kit, and a scan of its own files found no construct of its own.
  **H** hand-made: its code builds the control or the arrangement itself where the inventory has a form. **D** deviates:
  the standard element is used but a local override differs. **-** the window does not use the row.
- A kit-declared window can only draw kit rows (the model offers no other way), so C there is strong for the window and
  says nothing about the kit's own rendering; the checks M1-M25 and K1-K7 hold the model and the kit, and the built
  check (A-5) holds the look.
- A finding key says which slice found it: **K-nn** the seven kit windows, **Q-nn** the dialogs, **W-nn** the WinForms
  and floating chrome. The slice file holds the same finding under its own number (K = F-nn of `kit-windows.md`,
  Q = the numbered row of `dialogs.md`, W = D-nn of `winforms-chrome.md`).

## 2. The window list, checked against the source

| Group | What | How it was checked | Count |
| --- | --- | --- | --- |
| Kit windows | viewer: `settings`, `editor`, `files`; Share Manager: `share-main`, `scheduled-manager`, `scheduled-history`, `exchange-server` | `Grep New WindowSpec(` over `src` finds exactly seven constructions (`ViewerUiCatalog.vb:14`, `ManagerUiCatalog.vb:27` and the `ServerWindowSpec.vb:22` spec) | 7 |
| Kit dialogs | the nine frames D1..D9; 134 construction sites in 69 files, 93 viewer scenes, 80 Share Manager scenes in seven lists, and 32 server-window scenes (`ServerWindowSpec` / `ServerDialogs` / `RemoteDialogs`) | `Grep` of the frame constructors and `New DialogScene(`; no dialog has a hand-written view (`ExtraViewFactory` is assigned nowhere) | 9 frames |
| Not on the kit | the viewer's own frame, floating toolbars, status panel, window-controls panel, popup menus and context menus, path box, recipients overlay, F1 card, tray menu and balloons, three system-box residues (24 surfaces in all) | read in `winforms-chrome.md` and closed in `FMSWIN-0537` (native `ContextMenuStrip` paths and `OptionHelpUi` verified unreachable on mainline). Check: `Grep Inherits Form / ChromeHost / UserControl` over `src` finds 13 classes - `Main_Form`, the two `ChromeHost` forms and `ChromeMenu`, the recipients overlay (`ChromeHost` on mainline; the second `Form` at `Main_Form.RecipientsOverlay.vb:1597` is the `#Else` net48-only branch, verified in `FMSWIN-0535`), `Ask_Dialog`, `OptionHelpUi`, the net48-only `Table_Form`, `Image_Panel_Form`, `File_Details_Form`, and the two HTML document hosts (`HtmlDocumentHost`, `HtmlRestrictedHost`, user controls that host reader content, not interface, and not marked) | 24 |
| Not in scope | the .NET Framework 4.8 fallback forms (`Table_Form`, `Image_Panel_Form`, `File_Details_Form`, `About_Window_x86`, `InputBox` branches); the media view with its overlays (owner decision 2026-12-02) | whole-file `#If NETFRAMEWORK` and the call-site branches | - |

## 3. The seven kit windows

Columns: settings, editor, files, share-main, scheduled-manager, scheduled-history, exchange-server. A mark followed by
`F` is a finding (section 6, keys K-nn).

| Row | settings | editor | files | share-main | sched-mgr | sched-hist | exch-server |
| --- | --- | --- | --- | --- | --- | --- | --- |
| UI-01 Window shell | C | C | C | C | C | C | C |
| UI-02 Left menu tree | C | - | - | C | - | - | C |
| UI-03 Menu groups (0522) | C | - | - | C | - | - | C |
| UI-04 Jump row | - | - | - | C | - | - | - |
| UI-05 Data tree (places) | - | - | C | - | - | - | - |
| UI-06 Page header | C | - | - | C | C | C | C |
| UI-07 Search boxes | C | - | - | C | - | - | C |
| UI-08 Status line | C | C | C | C | C | - | - |
| UI-09 Sparse-page flow | C | - | - | C | - | - | C |
| UI-10 Collapsible group | C | - | - | C | C | - | C |
| UI-11 Setting row, description, hint | C | C | - | C | C | - | C |
| UI-12 Apply modes, validation | C | C | - | C | C | - | C |
| UI-13 Check box, on/off | C | - | - | C | C | - | C |
| UI-14 Choice editor | C | - | - | C | - | - | C |
| UI-15 Text, read-only text, path | C | - | C | C | - | - | C |
| UI-16 Number editor | C | C | - | C | - | - | C |
| UI-17 Shortcut editor | C | - | - | - | - | - | - |
| UI-18 Secret editor | C | - | - | C | - | - | C |
| UI-19 Editor states | C | C | C | C | C | - | C |
| UI-20 Buttons | C | C | C | C | C | C | C |
| UI-21 Glyph-only controls, names | C | C | C | C | C | C | C |
| UI-22 Command bar | C | C | C | C | C | C | C |
| UI-23 Menus, context menus | C | - | C | C | C | C | C |
| UI-24 Link, shortcut text, rule | C | - | - | C | - | - | C |
| UI-25 List with columns | C | - | C | C | C | C | C |
| UI-26 Selection | C | C | C | C | C | C | C |
| UI-27 Details pane | C | - | C | C | C | C | C |
| UI-28 Placeholder, empty, loading, error | C | - | C | C | C | C | C |
| UI-29 Hand-written body rules | - | C | C | - | - | - | - |
| UI-30 State and lock bars | C | - | - | C | C | C | C |
| UI-31 Four part states | C | - | - | C | C | C | C |
| UI-32 Progress | - | - | - | C | - | - | - |
| UI-33 Tooltips | C | C | C | C | C | C | C |
| UI-34 Tabs | - | - | - | - | - | - | - |
| UI-35 Scroll bars | K-12 | - | K-12 | K-12 | K-12 | K-12 | K-12 |
| UI-36 Floating notice, on-air chip | - | - | - | C | - | - | - |
| UI-40 Opening a window | C | C | C | C | C | C | C |
| UI-41 Glyph set | C | C | C | C | C | C | C |
| UI-42 Glyphs in the tree | C | - | - | C | - | - | C |
| UI-43 Glyph in a page header | C | - | - | C | C | C | C |
| UI-44 Status glyphs and tones | C | C | C | C | C | C | C |
| UI-45 Glyph direction | C | C | C | C | C | C | C |
| UI-46 Colour roles and themes | C | C | C | C | C | C | C |
| UI-47 Sizes, type, spacing | C | C | C | C | C | C | C |
| UI-48 Scale | C | C | C | C | C | C | C |
| UI-49 Right-to-left | C | C | C | C | C | C | C |
| UI-50 Keyboard and focus | C | C | C | C | C | C | C |
| UI-51 Screen-reader names | C | C | C | C | C | C | C |
| UI-52 Strings and languages | C | C | C | C | C | C | C |
| UI-53 Window placement | C | C | C | C | C | C | C |
| UI-54 Help route | C | C | C | C | C | C | C |

Rows UI-37..39 are dialog rows (section 4). A C in a row every declared window shares (UI-19, UI-21, UI-26, UI-41,
UI-44 to UI-54) says only "the window adds nothing of its own".

## 4. Dialogs

Every dialog is a declared kit frame; the marks below are per group and say "built from the frame and the definition
file sets no colour, font, spacing, pixel size or answer order against the accepted form". Whether the kit frame itself
obeys UI-37 was not re-audited (the check M21 holds it).

| Group | Frame | UI-37 | UI-38 | UI-39 | UI-20 | Other rows | Finding |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Questions: every `AskScenes`, `ViewerBox` and `ManagerBox` question and OK notice (63 sites) | D1 | C | C | C | C | UI-44 C | - |
| Prompts (rename, jump, open URL, go to line) | D5 | C | C | - | C | UI-15 C | - |
| Password prompts and secrets (9 sites) | D4 | C | C | - | C | UI-18 C | - |
| Editor "save changes" questions (`q.editor_unsaved`, `ask-text-edit-unsaved`; duplicate `EditorUnsavedClose` retired) | D1 | C | C | C | C | resolved in `FMSWIN-0534` | Q-04, Q-07 |
| Devices questions "update address", "sign out" | D1 | C | C | C | C | named verbs (`FMSWIN-0534`) | Q-05 |
| Question answers (text-only reading-end answers; glyphs on `AnswerRole.Other` only) | D1 | C | C | C | C | UI-41 C (`AnswerRules.Problems`, `FMSWIN-0534`) | Q-08 |
| Progress (6 sites) | D2 | C | C | - | - | UI-32 C | - |
| Reports (8 sites) | D3 | C | C | - | - | UI-25 C | - |
| Item editors (23 sites) | D5 | C | C | - | C | UI-13..18 C | - |
| Scheduled-operation editor with a hosted list | D5 | C | C | - | C | UI-25 C, UI-47 C, UI-29 C | Q-06 (= K-11, resolved) |
| Pickers (11 sites) | D6 | C | C | - | - | UI-25 C, UI-15 C | - |
| Wizards (viewer welcome, server setup) | D7 | C | C | - | - | UI-13..17 C | - |
| Hand-overs (12 sites) | D8 | C | C | - | - | UI-18 C (by frame only) | - |
| Floating notices and chips (7 sites) | D9 | - | C | - | - | UI-36 C, UI-44 C | - |
| Batch name collision (`AskSpecs.BatchNameCollision`, `q.batch-collision`) | D1 | C | C | C | C | UI-44 C, UI-40 C, UI-46 C (per-answer explanations in `Detail`, `FMSWIN-0534`) | Q-01 |
| Share Manager start-up notices (3, routed through `ManagerBox` + `KitDialogHost`) | D1 | C | C | C | C | UI-40 C, UI-46 C (`FMSWIN-0534`) | Q-02 |
| `Ask_Dialog` fallback form | retired from mainline builds | - | - | - | - | `ViewerDialogPrep.Install()` (`Application_Events.vb:360`) and `ManagerAskKitSeam.Install()` (`Program.vb:129`) run before any dialog/question path (`FMSWIN-0534`, pre-seam verified in `FMSWIN-0537`) | Q-03 |
| Server window dialogs (32 scenes: D1 x16, D4 x1, D5 x8, D6 x1, D7 x1, D8 x5) | D1, D4, D5, D6, D7, D8 | C | C | C | C | UI-20 C, UI-41 C (0 `ExtraViewFactory`, named verbs, glyphs on `AnswerRole.Other` only in `HandOverDialogs.Password:68`, verified in `FMSWIN-0537`) | - |
| System file and folder pickers (about 30 sites) | system common dialogs | not scored | | | | the one allowed exception | - |

## 5. Surfaces that are not on the kit

Marks per surface (24 rows in `winforms-chrome.md`). Reachable on the .NET 10 x64 build unless stated.

| Surface | Rows and marks | Findings |
| --- | --- | --- |
| Main window frame (borderless, own window-controls panel) | UI-01 H, UI-50 D | W-12 |
| Floating toolbar rows 1 and 2 | UI-20 H, UI-22 H, UI-21 C, UI-41 C and H, UI-45 D, UI-46 H, UI-47 D, UI-33 C | W-06, W-07, W-08, W-09, W-10 |
| Status panel and status line | UI-08 H, UI-46 H | W-09 |
| Window-controls panel | UI-20 H, UI-41 H | W-07 |
| Video transport bar | UI-20 H (`NonFocusButton`/`FlatSlider`/`BarLabel`), UI-22 H, UI-41 C (`GlyphRenderer`), UI-45 D (`RightToLeft.No` per `APP-BEHAVIOUR` rule 8), UI-46 H (`PanelColourModel`, `APP-STYLE` rule 5), UI-47 D (`ChromeMetrics.Transport*`), UI-33 C (`ChromeToolTip`), UI-23 H (`ChromeMenu`), UI-50 H (dotted inset focus rectangle) | W-20 (`FMSWIN-0542`, awaiting live proof) |
| Document panel (`chrome_Document`) | shares `ChromePanel` / `ChromeHost` / `ChromeSurface` + `ChromeEditBox` engine; inherits `FMSWIN-0530`..`0533` fixes (`UI-15`, `UI-20`, `UI-22`, `UI-23`, `UI-33`, `UI-41`, `UI-45`, `UI-46`, `UI-50`) | - |
| Audio visualiser plate and OCR overlay | `PaintAudioSurface` (`AudioOverlayColours`, `WAVE-PARTICLES`, `APP-STYLE` rule 5) and `PaintOcrOverlay` / `PaintInfoOverlay` (`OCR-OVERLAY`) on `HqPictureBox.MediaPaint` inside the media-view-with-overlays exception (`FMSWIN-0523` Q523-11 / `FMSWIN-0535`) | - |
| Popup menu `ChromeMenu` (root, submenu, scroll cue) | UI-23 H, UI-26 D, UI-47 D, UI-46 D, UI-41 C and H, UI-33 C | W-01, W-02, W-03, W-04, W-05 |
| Folder-box context menu; media menus; menu-button popups | UI-23 H, UI-22 H | W-04 |
| Folder path box with suggestions | UI-15 H, UI-23 H | W-11 |
| Native `ContextMenuStrip`s still built in code | unreachable on mainline (`#If NETFRAMEWORK`, data-only containers rendered via `ChromeMenu`, dead `UiLanguage.ShowLanguageMenu`, or `HelpCardPanel.fullHelpLink` inside `W-13` media-view exception; verified in `FMSWIN-0537`); the `ClipboardOneShot` tray popup menu is reachable and is a `UI-SIZING` section 8 variant (`FMSWIN-0549`) | W-17 (closed) |
| Recipients overlay | UI-46 H (exception), UI-33 C, UI-20 H (exception), UI-41 C | W-09, W-10 (`FMSWIN-0535`: recorded inside the media-view exception, assumed, owner may overrule) |
| Hotkey help card (F1) | UI-54 D (exception), UI-46 C, UI-24 H (exception), UI-35 C | W-13 (`FMSWIN-0535`: recorded inside the media-view exception, assumed, owner may overrule) |
| Tooltips of the chrome | UI-33 C | W-10 |
| Toast | UI-36 C (kit) | - |
| File details | UI-38 C (kit D3) | - |
| System-box residue (`ViewerBox`, `ManagerBox`) | UI-38 C (`FMSWIN-0534`: `ShowSystem` and `ManagerBox.Notice` removed; mainline routes all supported sets to kit D1) | W-16, W-18 |
| Share Manager tray menus (resident manager, clipboard shortcut) | UI-23 H (system-menu variant) | W-14 (`FMSWIN-0549`, owner decision 2026-12-02: permanent `UI-SIZING` section 8 variant) |
| Share Manager tray notifications | UI-36 H (exception) | W-15 (`FMSWIN-0535`: recorded native shell exception, assumed, owner may overrule) |
| `OptionHelpUi` | unreachable on mainline (0 live UI construction sites in `src/`, `TallDialogScroll` calls `KeepScrollExtent` only; verified in `FMSWIN-0537`) | W-17 (closed) |
| `Image_Panel_Form`, `Table_Form`, `File_Details_Form`, `Ask_Dialog` (dead on mainline) | n/a (net48 only or retired from mainline builds; seven empty `Table_Form.*` stubs kept for net48/source tests, `FMSWIN-0534`) | W-19 |

## 6. Findings

Keys and one line each; the slice files hold file, line and the removal.

| Key | Finding | Rows |
| --- | --- | --- |
| K-01 | Resolved (`FMSWIN-0528`, awaiting release build/layout proof): `EditorBody` now uses `KitCommandBar(Wraps:=True)` with `KitCommand.Swatch`, `HideCaption` and `Visible` | UI-20, 22, 29 |
| K-02 | Resolved (`FMSWIN-0528`, awaiting release build/layout proof): `KitAnswerRow` exposed as public kit control; `EditorBody` uses it for its five footer answers | UI-20, 37, 29 |
| K-03 | Resolved (`FMSWIN-0530`, awaiting release build/layout proof): `KitPalette` adds derived roles `PhotoSurround`, `CropFrameInk`, `CropShade`, `CropOutlineLight`, `CropOutlineDark` (HC uses base roles); `EditorBody` and `EditorCanvas` read them via `ThemeResources`; swatches and gesture preview recorded as content-colour exception (assumed, owner may overrule) | UI-46, 29 |
| K-04 | Resolved (`FMSWIN-0528`, awaiting release build/layout proof): `KitCommandButton` renders `KitCommand.Checked` (`IsChecked`, `Theme.SurfaceSelected`, `Theme.Accent`) and `EditorWindow` sets `Checked` on tools | UI-20, 29 |
| K-05 | Resolved (`FMSWIN-0528`, awaiting release build/layout proof): `IPageSession.SetStatus` added beneath `Notify` and `RunInStatusAsync`; `EditorBody` pushes status to the window status line | UI-08, 29 |
| K-06 | Resolved (`FMSWIN-0528`, awaiting release build/layout proof): `KitBarSurface` (`Theme.SurfaceRaised`, `Theme.Border`, top/bottom hairline) used in all five places (`EditorBody` x2, `FilePanelBody` x2, `FilePanelPaneView` x1) | UI-29, 08 |
| K-07 | Resolved (`FMSWIN-0528`, awaiting release build/layout proof): per-pane status inside `KitBarSurface(True)` recorded in `KIT_API` 3.7 and `UI_STANDARD_INVENTORY` UI-08 as a recognised per-pane form beside the window status line | UI-08, 29 |
| K-08 | Resolved (`FMSWIN-0529`, awaiting release build/layout proof): public `KitTextBox` with `Placeholder` wired to `Kit.TextBox` used by `ListToolRow` and `FilePanelPaneView` | UI-15, 29 |
| K-09 | Resolved (`FMSWIN-0529`, awaiting release build/layout proof): `NumberRangeSetting` / `NumberRange` (`NumberBox` pair + validation) used by `PortRangeEditor` | UI-16 |
| K-10 | Resolved (`FMSWIN-0529`, awaiting release build/layout proof): `Kit.ProgressTrack` + `LevelMeterSetting` / `LevelMeterRowModel` with value in words used by `LivePage` `air_level` | UI-32 |
| K-11 | Resolved (`FMSWIN-0529`, awaiting release build/layout proof): `preview-list` uses `ListSetting` (`ListRowModel`, `MaxRows = 8` from metrics) in `ScheduledEditorSides`; QR picture row (`PhonePage.vb:158-180`) recorded as an accepted content exception (assumed, owner may overrule) | UI-25, 47 |
| K-12 | Resolved (`FMSWIN-0533`, awaiting release build/layout proof): `Kit.ToolTip` and implicit `ToolTip` style added in `src/UiKit/Themes/Generic.xaml` (`SurfaceRaised`, `Border`, `TextPrimary`, `TipPadding` 6x2, `TipMaxWidth` 480, `ToolTipContentSelector` + `KitBidi.ToolTipText` wrapping); scroll bars keep the system bar per design; no window uses tabs | UI-33, 35, 34 |
| Q-01 | Resolved (`FMSWIN-0534`, awaiting release build/layout proof): `AskBatchCollision` now uses kit D1 `AskSpecs.BatchNameCollision` (`q.batch-collision`) with per-answer explanations in `Detail` (assumed, owner may overrule); `TaskDialog` removed from `Main_Form.Batch.vb` and `DialogLayerTests` | UI-37..40, 20, 44, 46 |
| Q-02 | Resolved (`FMSWIN-0534`, awaiting release build/layout proof): `ManagerBox` routes `OK` and `RetryCancel` through the kit D1 seam (`q.manager-notice`, `q.manager-retry`), `Program.EnsureUiInitialized()` prepares UI before start-up notices, and `KitDialogHost.Show` handles pre-run STA UI threads | UI-37..40, 20, 46 |
| Q-03 | Resolved (`FMSWIN-0534`, awaiting release build/layout proof): `ViewerDialogPrep.Install()` runs at `MyApplication_Startup` before `Main_Form`, `AskDialogs`/`ManagerBox` drop the `Ask_Dialog` fallback and keep `KitChoose`/`KitPrompt` as the kit/test seam, and `Ask_Dialog.vb` is excluded from both mainline `.vbproj`s | all |
| Q-04 | Resolved (`FMSWIN-0534`, awaiting release build/layout proof): "Сохранить" uses `AnswerRole.Affirmative` (`destructive:=False`), "Не сохранять" stays `Destructive`, and "Отмена" stays default across `EditorWindow.Unsaved` and `AskSpecs.TextEditUnsaved` (assumed, owner may overrule) | UI-20 |
| Q-05 | Resolved (`FMSWIN-0534`, awaiting release build/layout proof): `DevicesPage.UpdateAddressQuestion` and `SignOutQuestion` use "Отмена" and named verbs (`ExchangeEntryText.UpdateAddressButton()`, `SignOutButton()`) instead of "Да" / "Нет" | UI-20 |
| Q-06 | Same as K-11 (resolved in `FMSWIN-0529`, awaiting release build/layout proof) | UI-25, 47 |
| Q-07 | Resolved (`FMSWIN-0534`, awaiting release build/layout proof): `AboutPage.ConsentQuestion` delegates to `SendLogsDialogs.Consent`, `ExternalControlPage.AlwaysQuestion` in both viewer and Share Manager delegates to `src/Ui/Shared/ExternalControlDialogs.vb`, and duplicate `AskSpecs.EditorUnsavedClose` is retired | UI-37 |
| Q-08 | Resolved (`FMSWIN-0534`, awaiting release build/layout proof): reading-end answers (`Cancel`, `Negative`, `Apply`, `Affirmative`, `Destructive`) are text-only across D1-D8 while reading-start `AnswerRole.Other` commands keep action glyphs, enforced by `AnswerRules.Problems` and `KitAskConvert.ToQuestion` (assumed, owner may overrule) | UI-20, 41 |
| W-01 | Resolved (`FMSWIN-0531`, awaiting release build/layout proof): `ChromeMetrics` adds `MenuRowHeight = 24`, `MenuMinWidth = 176`, `MenuPanelCorner = 0`, `MenuItemCorner = 0`, `MenuPanelPadding = 2`, `MenuRowPaddingY = 2`, and `ChromeSurface` applies them in `VerticalLayout` | UI-23, 47 |
| W-02 | Resolved (`FMSWIN-0531`, awaiting release build/layout proof): `ChromeTheme.ForMenu` / `InkFor` / `FillFor` and `Kit.CommandMenuItem` / `Kit.SubmenuItem` / `Kit.DestructiveMenuItem` both paint the current row (pointer hover or keyboard focus) with solid `SelectionFill` + `SelectionInk`, and checked rows stay on the neutral face at rest | UI-23, 26 |
| W-03 | Resolved (`FMSWIN-0530`, awaiting release build/layout proof): `ChromeTheme` (`ForMenu`, `FromScheme`, `FromColours`, `FillFor`) and `PanelColourModel` now draw destructive menu items and toolbar/overlay buttons with Danger role ink on the neutral face (no dark-red fill); fixed destructive literals retired from `PanelColourMetrics` and `ChromeMetrics` | UI-23, 20 |
| W-04 | Resolved (`FMSWIN-0531`, awaiting release build/layout proof): `ChromeMenu` stays the WinForms host (WPF `ContextMenu` cannot satisfy non-topmost z-order band or non-activating path completion; assumed, owner may overrule) and aligns `MenuRowInfo` / `ChromeSurface` layout (uniform glyph slot, muted shortcut column, 1-unit full-width hairline separator) with `KitMenus` / `UI-23` | UI-23, 24 |
| W-05 | Resolved (`FMSWIN-0531` resolved menu half; `FMSWIN-0532` resolved toolbar `nav.more` overflow glyph, awaiting release build/layout proof): `ChromeSurface` scroll cues use `nav.collapse`/`nav.expand`, checked menu rows use `action.confirm`, and `ChromeSurface.overflowItem` sets `GlyphId = "nav.more"` | UI-23, 41 |
| W-06 | Resolved (`FMSWIN-0532`, awaiting release build/layout proof): `ChromeMetrics` sets `ItemHeight = 24`, `RowHeight = 24`, `MinTarget = 24`, `ItemCorner = 2`, `DefaultRingWidth = 2`, `CheckedMarkInset = 1`; `ChromeItem.IsDefault` draws 2-unit `AccentRing`; `ChromeTheme` + `ChromeSurface` draw checked toggles as neutral held control face (`ItemHover` + `Hairline` frame + 2-unit bottom `AccentRing` bar) | UI-20, 22 |
| W-07 | Resolved (`FMSWIN-0532`, awaiting release build/layout proof): `ChromeCustomGlyph` and line-drawn `PaintOnTop`/`PaintWindow*` removed; `win_Minimize` adopts `nav.minimize`, `win_Close` uses `nav.close`, and `nav.maximize`, `nav.restore`, `view.always-on-top` (+ `--off`) ship provisionally under `ICON-SET` section 15 (`PROPOSAL-2026-12-02-fms-chrome-window-and-ontop-glyphs.md`) | UI-41 |
| W-08 | Resolved (`FMSWIN-0532`, awaiting release build/layout proof): `Main_Form.Chrome.vb` hand-written `MirrorInRtl` control list removed; `IconMap.RtlMirroredGlyphIds` / `IconMap.MirrorsInRtl` drives RTL mirroring in `ChromeSurface.PaintGlyph` and `DocumentPanelRules.MirrorsInRtl` from vocabulary `"rtl": "mirror"` | UI-45 |
| W-09 | Resolved (`FMSWIN-0530`, awaiting release build/layout proof): floating panels' translucent content-tinted fill recorded as an exception under `APP-STYLE` rule 5 (assumed, owner may overrule), while inks and destructive colour come from the palette roles | UI-46 |
| W-10 | Resolved (`FMSWIN-0533`, awaiting release build/layout proof): `ChromeToolTip` (`src/Chrome/ChromeToolTip.vb`) paints `SurfaceRaised`, `Border` frame, `TextPrimary` ink, 6x2 padding, 480 max width, and RTL alignment for `ChromeSurface`, `ChromePathBox`, `Main_Form.RecipientsOverlay`, and `Main_Form.Lifecycle` (video controls) | UI-33 |
| W-11 | Partial (`FMSWIN-0531` aligned the suggestion list `ChromeMenu` look, awaiting release build/layout proof; path edit itself belongs to `CHROME-BTN`): `ChromePathBox` keeps its native edit in a painted frame with its suggestion list rendered by the unified `ChromeMenu` | UI-15, 23 |
| W-12 | Resolved (`FMSWIN-0532`, awaiting release build/layout proof): `ChromeSurface.FocusRectBounds` draws the 1-unit dotted focus rectangle (`DashPattern = {1, 2}`, `FocusRingInset = 3`) instead of the 2-unit rounded focus ring | UI-50 |
| W-13 | Resolved (`FMSWIN-0535`, recorded exception, assumed, owner may overrule): F1 hotkey help card (`HelpCardPanel.vb`) recorded inside the media-view exception ("the media view with its overlays") because it sits on the media area without taking focus (`Selectable = False`) so viewer hotkeys and Escape keep working; it reads `ThemeService.Palette`, uses system `VScrollBar`, and opens `main-viewer` via `ContextHelp.Open` while `Main_Form` stays skipped by the `?` route. The contract round of 2026-12-11 accepted the card as the window's F1 help (`CONTEXT-HELP` 0.9 section 14 item T); `FMSWIN-0721` added a visible route: Help in the picture and video menus, and a Help-only menu from the same button where no media menu applies | UI-54, 24 |
| W-14 | Resolved (`FMSWIN-0549`, owner decision 2026-12-02; replaces the `FMSWIN-0535` native shell exception): both Share Manager tray popup menus (`TrayContext.CreateMenuShell`, `ClipboardOneShot`) are the permanent `UI-SIZING` section 8 system-menu variant - system menu font and platform geometry, themed via `ToolStripManager.Renderer`; the bold first row is removed and the clipboard cold start initialises the theme. The record, naming each menu, is in [UNIFIED_UI_CONTRACTS](UNIFIED_UI_CONTRACTS.md) section 2; `STRUCTURE_SM.md` 7.1 decides menu content only. Awaiting release build and a live look | UI-23 |
| W-15 | Resolved (`FMSWIN-0535`, recorded exception, assumed, owner may overrule): Share Manager tray notifications (`TrayContext.vb:193,552,804,823,895,1044,1056`) recorded as a native shell exception (`NotifyIcon.ShowBalloonTip` OS shell notifications when no window is open; `UI-36` covers kit D9 floating notices) | UI-36 |
| W-16 | Resolved (`FMSWIN-0534`, awaiting release build/layout proof): `ViewerBox.ShowSystem` and `ManagerBox.Notice` (`MessageBox.Show`) removed; mainline routes all supported sets to kit D1 (`AbortRetryIgnore` throws `NotSupportedException`) | UI-38 |
| W-17 | Resolved (`FMSWIN-0531` retired main-window native `ContextMenuStrip` paths on mainline; `FMSWIN-0537` verified `ButtonLNG_Click`/`btn_RecentFiles_Click`/`overflow_Menu` are `#If NETFRAMEWORK`, `OpenUrl` uses `ChromeMenuItem`, `FolderMenu`/`BrowserTranslate`/`VideoMenu`/`ImageMenu`/`VideoTracks`/`VideoControls` feed `ChromeMenu`, `UiLanguage.ShowLanguageMenu` has 0 callers, `ClipboardOneShot` is native `NotifyIcon` (its tray menu is a `UI-SIZING` section 8 variant since `FMSWIN-0549`), `ContextHelpUi.AttachGuideMenu` is on `HelpCardPanel.fullHelpLink` inside `W-13`, and `OptionHelpUi` has 0 live UI creation sites) | UI-23 |
| W-18 | Resolved (`FMSWIN-0534`, awaiting release build/layout proof): `ViewerBox.vb` header comment updated to match routed mainline sets (`OK`, `RetryCancel`, `OKCancel`, `YesNo`, `YesNoCancel`) and retired `ShowSystem` | UI-38 |
| W-19 | Resolved (`FMSWIN-0534`, awaiting release build/layout proof): `Ask_Dialog.vb` excluded from both mainline `.vbproj`s (`FastMediaSorter.Modern.vbproj` and `FastMediaSorterCompanion.vbproj`); the seven empty `Table_Form.*` stubs stay for net48/source tests (`SettingsFlipSourceTests`, `LogPackageTests`, `ProfileResetWiringTests`) | UI-38, 40 |
| K-13 | Resolved (`FMSWIN-0539`, verified on build `26.12.2.2311`): `settings/documents-converter` has 0 layout faults across `light`/`dark`/`contrast`, `100`/`175`, `ru`/`ar` (confirmed visually), and `NumberFacts` passes | UI-16, 47 |
| K-14 | Resolved (`FMSWIN-0540`, `FMSWIN-0541`, and `FMSWIN-0552` verified on build `26.12.3.0432`: `ToolTipFacts` passes including live dark-to-light theme switch `#FFFFFFFF`) | UI-01..54, 23, 33 |
| K-15 | Resolved (`FMSWIN-0553`, verified on build `26.12.3.0432`: `PickerShapeFacts` passes inside `Ui.Tests`) | UI-25, D6 |
| K-16 | Resolved (`FMSWIN-0554`, verified on build `26.12.3.0432`; follow-up `FMSWIN-0565` verified on build `26.12.3.0551`): `Test-UiLayout.ps1 -All` completes all 8 window groups / 259 pages / 25,896 scenes with exit 0 and 0 host aborts | UI-01..54, 15 |
| K-17 | Resolved (`FMSWIN-0555`, verified on build `26.12.3.0432`: `-Shown` `ar` captures across all 7 windows render un-mirrored RTL text and layout matching `ReviewCapture`) | UI-49 |
| Q-09 | Resolved (`FMSWIN-0556`, verified on build `26.12.3.0432`: `ProgressReportFacts` passes inside full non-layout `Ui.Tests`) | UI-37, D2, D3 |
| K-18 | Resolved (`FMSWIN-0564`, verified on build `26.12.3.0551`): `SourceScans.S3_DeclarationsAreData` passes (`EditorBody.vb` `ButtonBase` replaced with `Button`), and `editor` passes `Test-UiLayout` (480 scenes) + 16 fresh captures | UI-22 |
| K-19 | Resolved (`FMSWIN-0565`, verified on build `26.12.3.0551`): `ProbeStageFacts.WrappedInfoTextSurvivesDpiTransitionUnderDisplayMode` passes inside full non-layout `Ui.Tests` | UI-15 |
| W-20 | Resolved in source (`FMSWIN-0542`, awaiting `WinSta0\Default` live walkthrough): video transport controls use the `W-12` dotted, inset focus rectangle | UI-50 |

Counts: 19 kit-window findings (19 resolved), 9 dialog findings (9 resolved, one repeats a kit finding), 20 chrome findings (19 resolved + 1 partial); 47 distinct.

## 7. Families a removal would follow

One family is one control family fixed once for every window that has it (stage A-3). Findings repeat across slices, so
the family is the unit of work, not the window.

| Family | Findings | What changes | Needs from the owner |
| --- | --- | --- | --- |
| BAR - bars and answer rows of a hand-written body | K-01, K-02, K-04, K-05, K-06, K-07, K-18 | Resolved in `FMSWIN-0528` and `FMSWIN-0564` (verified on build `26.12.3.0551`: `SourceScans.S3_DeclarationsAreData`, `editor` layout 480 scenes, `ReviewCapture`, and `-Shown` pass) | Window status line chosen for editor status; per-pane status kept as recognised per-pane form (`FMSWIN-0528` assumed, owner may overrule) |
| ROW - rows and small controls | K-08, K-09, K-10, K-11 (Q-06), K-13, K-16, K-19 | Resolved in `FMSWIN-0529`, `FMSWIN-0539`, `FMSWIN-0554`, and `FMSWIN-0565` (verified on build `26.12.3.0551`: full `Test-UiLayout -All` 25,896 scenes exit 0 and `ProbeStageFacts.WrappedInfoTextSurvivesDpiTransitionUnderDisplayMode` passes) | QR picture row recorded as content exception (`FMSWIN-0529` assumed, owner may overrule) |
| COLOUR - colour sources | K-03, W-03, W-09 | Resolved in `FMSWIN-0530` (awaiting live `product-exe` proof): `PhotoSurround` and crop roles added to `KitPalette` and read by `EditorBody`/`EditorCanvas`; chrome destructive items use `ThemePalette.Danger` ink on neutral face | Editor swatches/gesture preview recorded as content-colour exception; floating panels' translucent fill/tint recorded as exception under `APP-STYLE` rule 5 while inks and destructive colour use roles (`FMSWIN-0530` assumed, owner may overrule) |
| MENU - popup menus and context menus | W-01, W-02, W-03, W-04, W-05 (menu half), W-17 (native strips), K-14 (part) | Resolved in `FMSWIN-0531` + `W-17` reachability closed in `FMSWIN-0537`; `FMSWIN-0540` verified resolved on build `26.12.2.2311` (`S2` `IsHighlighted` and `S4` net48 pass): `Kit.CommandMenu` and `ChromeMenu` align to 24-high rows, 176 min width, square corners, solid `SelectionFill` + `SelectionInk`, `Danger` ink at rest, `action.confirm` check mark, `nav.collapse`/`nav.expand` scroll cues, and 1-unit separator | `ChromeMenu` kept as WinForms host aligned to kit menu measures (`FMSWIN-0531` assumed, owner may overrule); `btn_choose_file` right-click routed through `ChromeShowOpenUrlMenu` (`FMSWIN-0531` assumed, owner may overrule) |
| CHROME-BTN - floating toolbar anatomy | W-06, W-12, W-20 | Resolved in `FMSWIN-0532` for `ChromeSurface` and `FMSWIN-0542` in source for the video transport bar (awaiting live walkthrough): `ChromeMetrics` 24-high items (`MinTarget = 24`, `ItemCorner = 2`), 2-unit `AccentRing`, held toggles on `ItemHover` + `Hairline` + bottom bar, and 1-unit dotted focus rectangle inset by 3 | Floating chrome shell (`ChromeHost` + `ChromeSurface` + `ChromeInkWindow`) stays over media with unified measures, states, focus rectangle, and glyphs (`FMSWIN-0532` assumed, owner may overrule) |
| GLYPH - glyph set only | W-05, W-07, W-08 | Resolved in `FMSWIN-0532` (`FMSWIN-0550` open for catalog sync): `ChromeCustomGlyph` retired; `win_Minimize`/`win_Close` use `nav.minimize`/`nav.close`, `overflowItem` uses `nav.more`, `nav.maximize`/`nav.restore`/`view.always-on-top` (+ `--off`) filed under `ICON-SET` section 15, and RTL mirroring reads `IconMap.MirrorsInRtl` | - |
| TIP - tooltips | K-12, W-10, K-14 (part) | Resolved (`FMSWIN-0533` and `FMSWIN-0552`, verified on build `26.12.3.0432`: `ToolTipFacts` passes including live dark-to-light theme switch): `Kit.ToolTip` + implicit `ToolTip` style in `Themes/Generic.xaml` and shared WinForms `ChromeToolTip` | Kit tooltip style adopted over system tooltip (`FMSWIN-0533` assumed, owner may overrule) |
| DIALOG - dialogs off the kit | Q-01, Q-02, Q-03, Q-07, Q-08, W-16, W-18, W-19, K-15, Q-09 | Resolved (`FMSWIN-0534`, `FMSWIN-0553`, `FMSWIN-0556`, verified on build `26.12.3.0432` across `ReviewCapture` D1..D8, `PickerShapeFacts`, and full `Ui.Tests` `ProgressReportFacts`) | Per-answer explanations placed in `QuestionDialog.Detail`; text-only reading-end answers with glyphs on `AnswerRole.Other` only (`FMSWIN-0534` assumed, owner may overrule) |
| ANSWER - answer roles and wording | Q-04, Q-05 | Resolved in `FMSWIN-0534` (awaiting release build/layout proof): Save is `AnswerRole.Affirmative` (`destructive:=False`) across unsaved-changes questions; `DevicesPage` answers use "Отмена" and named verbs instead of "Да" / "Нет" | Save treated as safe `Affirmative` answer while Discard carries `Destructive` (`FMSWIN-0534` assumed, owner may overrule) |
| TRAY - tray and native shell surfaces | W-14, W-15 | Recorded in `FMSWIN-0535`, reworked for the menus in `FMSWIN-0549`: both Share Manager tray popup menus (`W-14`) are the permanent `UI-SIZING` section 8 system-menu variant; tray balloons (`NotifyIcon.ShowBalloonTip`, `W-15`) stay a recorded native Windows shell exception; `STRUCTURE_SM.md` 7.1 decides tray menu content only | Answered 2026-12-02: the system menu for the tray menus, a recorded native exception for the balloons |
| OVERLAY - overlays | W-13 and the recipients overlay | Resolved in `FMSWIN-0535` (recorded exceptions, no code change): recipients overlay (`RecipientsOverlayWindow`) and F1 hotkey help card (`HelpCardPanel`, `W-13`) recorded inside the media-view exception ("the media view with its overlays") | Both surfaces kept inside the media-view exception (`FMSWIN-0535` assumed, owner may overrule) |

## 8. What the matrix does not say

- Headless `ReviewCapture` (252 PNGs across all 7 windows + D1..D8 dialogs) and `-Shown` test-host (`RenderMode.SoftwareOnly`, 32 PNGs across all 7 windows at 175% with un-mirrored `ar` RTL) rendered non-black on build `26.12.3.0432` and were visually inspected; live `product-exe` (`-Shown -Set live`) captures and `NavRailFacts.K1_OpenRowIsPixelIdentical` require an interactive `WinSta0\Default` desktop outside the robot's isolated `exebox-*` desktop (and Share Manager live capture requires closing the running tray `FastMediaSorterCompanion.exe --tray`).
- Live Windows High Contrast (`SystemInformation.HighContrast = False` on the test host) and interactive live walkthroughs of WinForms floating toolbars, menus, tooltips, the `FMSWIN-0542` video transport bar F10 focus, and the `FMSWIN-0549` tray menu remain unverified until `WinSta0\Default` / Stage B.
- On build `26.12.3.0551`, `FMSWIN-0564` and `FMSWIN-0565` are verified fixed (`1470/1470` non-desktop `Ui.Tests` pass, with `NavRailFacts.K1_OpenRowIsPixelIdentical` being the sole failure due to `exebox-*`; `editor` passes `Test-UiLayout` 480 scenes and 16 fresh captures), completing all automated non-desktop Stage A-5 checks after the five prior blockers (`FMSWIN-0552`..`0556`) verified on `26.12.3.0432`.

## 9. Seen on (A-5 builds 26.12.3.0432 / 26.12.3.0551, 2026-12-03)

Local mainline publish (`FastMediaSorter_LITE.exe` + `FastMediaSorterCompanion.exe`, `Test-ArtifactVersion: PASS` at `26.12.3.0551`), `Test-UiStandard: PASS` (148 files), `Test-UiLayout -Window editor` (4 pages, 480 scenes, 0 faults on `26.12.3.0551`, with the remaining 7 unchanged window groups / 25,416 scenes carried forward from `26.12.3.0432` for 25,896 scenes total), `Ui.Tests` non-layout (`1470 passed, 1 failed`: `NavRailFacts.K1` on `exebox-*`), and `Capture-UiWindow.ps1` (12 headless `ReviewCapture` + 4 `-Shown` test-host PNGs for `editor` on `26.12.3.0551`, alongside the 240 + 28 PNGs of the unchanged windows/dialogs from `26.12.3.0432`).

| Surface | Seen on build / date | `Test-UiLayout` result | Pixel capture (`ReviewCapture` / `-Shown` test-host / live) | Open items and new findings |
| --- | --- | --- | --- | --- |
| `settings` | `26.12.3.0432`, 2026-12-03 | 0 layout faults (37 entries, 3,864 scenes across `light`/`dark`/`contrast`, `100`/`175`, `ru`/`ar`) | 24 `ReviewCapture` PNGs (`general`, `documents-converter`, `res_Edit`) + 8 `-Shown` test-host PNGs inspected (`ar` un-mirrored); live `product-exe` blocked on `exebox-*` | `FMSWIN-0555` verified fixed on `ar` `-Shown`; live `WinSta0\Default` capture |
| `editor` | `26.12.3.0551`, 2026-12-03 | 0 layout faults (4 entries, 480 scenes) | 12 `ReviewCapture` PNGs + 4 `-Shown` test-host PNGs (`ru`/`ar` `light`/`dark` 175%) inspected (`ru` light 100% and `ar` dark 175% un-mirrored) | `FMSWIN-0564` verified fixed; live walkthrough on `WinSta0\Default` |
| `files` | `26.12.3.0432`, 2026-12-03 | 0 layout faults (7 entries, 948 scenes) | 12 `ReviewCapture` PNGs + 4 `-Shown` test-host PNGs inspected | Live walkthrough on `WinSta0\Default` |
| `share-main` | `26.12.3.0432`, 2026-12-03 | 0 layout faults (86 entries, 8,736 scenes, 0 host aborts) | 12 `ReviewCapture` (`overview`) + 4 `-Shown` test-host PNGs inspected (`ar` un-mirrored) | `FMSWIN-0554` layout walk and `FMSWIN-0555` `ar` `-Shown` verified; live capture needs `WinSta0\Default` + tray app closed |
| `scheduled-manager` | `26.12.3.0432`, 2026-12-03 | 0 layout faults (7 entries, 828 scenes) | 12 `ReviewCapture` (`scheduled`) + 12 (`scheduled-operation`) + 4 `-Shown` test-host PNGs inspected | `FMSWIN-0554` full `-All` pass verified; live capture needs `WinSta0\Default` + tray app closed |
| `scheduled-history` | `26.12.3.0432`, 2026-12-03 | 0 layout faults (2 entries, 180 scenes) | 12 `ReviewCapture` + 4 `-Shown` test-host PNGs inspected | `FMSWIN-0554` full `-All` pass verified; live capture needs `WinSta0\Default` + tray app closed |
| `exchange-server` | `26.12.3.0432`, 2026-12-03 | 0 layout faults (39 entries, 3,432 scenes) | 12 `ReviewCapture` (`exchange`) + 48 (`D4`/`D6`/`D7`/`D8`) + 4 `-Shown` test-host PNGs (`server-exchange`) inspected | `FMSWIN-0555` verified on `ar` `-Shown`; live capture needs `WinSta0\Default` + tray app closed |
| Dialogs D1..D9 (`ask` + window scenes) | `26.12.3.0432` / `26.12.3.0551`, 2026-12-03 | 0 layout faults (`ask`: 77 entries, 7,428 scenes; all window dialogs 0 faults); `PickerShapeFacts` and `ProbeStageFacts` passed | 84 `ReviewCapture` PNGs on `ask` (`D1..D4`, D6..D8) + `settings:res_Edit` (`D5`) + `scheduled-manager:scheduled-operation` (`D5`) + `exchange-server` (`D4`/`D6`/`D7`/`D8`) inspected; D9 is floating toast/chip without `DialogScene` | `FMSWIN-0552`, `FMSWIN-0553`, `FMSWIN-0556`, and `FMSWIN-0565` verified fixed |
| Floating chrome, video transport, document panel | `26.12.3.0432`, 2026-12-03 | n/a (WinForms chrome, source verified) | Pending `WinSta0\Default` live walkthrough | `FMSWIN-0542` (transport focus fix awaiting live check), `FMSWIN-0549` (tray menu bold font removed in source, awaiting live check) |

### 9.1 Gallery study (FMSWIN-0573, build 26.12.3.1718, 2026-12-03)

The live `product-exe` reference gallery of `FMSWIN-0572` (192 pictures, `ru`/`ar`, `light`/`dark`, 100/175 %) compared family by family. What differs and what is the same: the `findings.md` of `FMSWIN-0573`. No scale-rounding difference was seen at 175 % apart from the cut dialog row of `FMSWIN-0595`.

| Surface | Pictured | Differences found by the study | Filed earlier on the same pictures |
| --- | --- | --- | --- |
| `settings` | yes | `FMSWIN-0598`, `0599`, `0600`, `0601`, `0604`, `0605`, `0608` | `FMSWIN-0594`, `0595` |
| `share-main` | yes | `FMSWIN-0598`, `0599`, `0600`, `0602`, `0603`, `0604`, `0605` | `FMSWIN-0594`, `0595` |
| `scheduled-manager` | yes | `FMSWIN-0604`, `0605` | `FMSWIN-0594` |
| `scheduled-history` | yes | `FMSWIN-0598` | `FMSWIN-0594` |
| `exchange-server` | yes | `FMSWIN-0603`, `0605`, `0606`, `0607` | `FMSWIN-0595` |
| Dialogs (`ask` and window dialogs) | yes | `FMSWIN-0598`, `0599`, `0604`, `0607` | `FMSWIN-0594`, `0595` |
| `editor`, `files`, floating chrome, video transport, document panel | no | not studied | `FMSWIN-0597` (archived 2026-12-03; `files` and `editor` still have no picture) |
| Media view, tray, overlays | no | accepted exceptions (rows `MEDIA`, `TRAY`, `OVERLAY`), not filed | - |
