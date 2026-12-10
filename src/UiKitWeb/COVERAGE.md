# Coverage - every family of the accepted inventory as its web form

Every row of `docs/guides/UI_STANDARD_INVENTORY.md` (UI-01..UI-54, owner acceptance 2026-12-04)
appears here exactly once, mapped to the web component that implements its accepted form, or named
with the reason it has no web meaning. The demo of every row lives in `gallery.html`; the numbers,
states and measures are cited by the inventory row, never restated.

| Id | Row | Web form (class, element, or the reason it has none) |
| --- | --- | --- |
| UI-01 | Window shell | `.uk-shell`, `.uk-rail`, `.uk-page`, `.uk-status-line` - the rail + page + status structure; the native caption bar belongs to the browser |
| UI-02 | Left menu tree | `.uk-rail`, `.uk-nav-row` (glyph, caption, count or state mark; the open page marked by selection ink and weight 600), `.uk-nav-search` |
| UI-03 | Menu groups | `.uk-group` in the rail: native `details`, a rotating triangle, whole-band toggle by click, Enter or Space |
| UI-04 | Jump row | `.uk-nav-row` with the `nav.open-external` mark and a tooltip naming the target |
| UI-05 | Data tree (places) | `.uk-nav-row` with an expander slot (a 20 x 20 hit area), indented children, a per-node state mark |
| UI-06 | Page header | `.uk-page-header`: 32-unit band, `.uk-page-glyph` in the identity ink, title, purpose, commands in fixed order |
| UI-07 | Search boxes | `.uk-input` in the rail search band (UI-02) and the page search command (UI-06) |
| UI-08 | Status line | `.uk-status-line`: hairline above, cells divided by a rule, the first cell takes the free width |
| UI-09 | Sparse-page flow | `.uk-flow`: fold first, then flow columns, top and reading-start aligned |
| UI-10 | Collapsible group | `.uk-group` (native `details`): triangle, title, count, summary while collapsed, `.uk-group-body` with the gutter, `.uk-group-commands` |
| UI-11 | Setting row, description and hint | `.uk-row` (caption column, editor, `.uk-row-desc` muted, `.uk-row-state` for a refused or locked row), variants wide and dependent, `data-disabled` keeps the place and says why |
| UI-12 | Apply modes and validation | `.uk-row` with an Apply command; a refused value shows the `.uk-input[data-state="error"]` frame, the mark and the state line, and nothing is written |
| UI-13 | Check box and other on/off options | `.uk-check` + `.uk-checkbox` (14-unit square, tick, `:indeterminate` mixed state), `.uk-radio-set` + `.uk-radio` (round boxes behind a heading), dependent rows indented |
| UI-14 | Choice editor | `.uk-select`: 24-high drop-down, caret drawn in the end slot, no native appearance |
| UI-15 | Text editor, read-only text, path | `.uk-input` (placeholder muted), `.uk-textarea`, `.uk-readonly` (selectable), `.uk-path-row` + `.uk-path` (left-to-right edit plus a browse button) |
| UI-16 | Number editor | `.uk-number` (72 wide, tabular figures) + `.uk-spin` (two halves), `.uk-unit` muted outside, `.uk-slider` |
| UI-17 | Shortcut editor | `.uk-keycaps` + `.uk-keycap` (caps joined by plus, always left to right) with «Изменить..» and «Сбросить» buttons |
| UI-18 | Secret editor (PIN, password) | `input[type=password].uk-password` - masked dots only; a stored secret is the `status.ok` mark with the word «задан» |
| UI-19 | Editor states | the generated focus frame (`:focus-visible`), `.uk-input[data-state="error"]`, the disabled fill, frame and ink |
| UI-20 | Buttons | `.uk-btn` (24, glyph or `.uk-btn-swatch`), `.uk-btn-primary` (the ringed default, one per bar), `.uk-btn-destructive` (danger ink and frame on the neutral face), `.uk-btn-flat`, `.uk-btn-toggle` (held), `.uk-btn-answer` (at least 72 wide) |
| UI-21 | Glyph-only controls and their names | `.uk-btn-icon` with `data-uk-tip` and `aria-label` - a captionless control owes both |
| UI-22 | Command bar | `.uk-command-bar`: 28 high, the ringed primary first, flat commands, «Ещё» menu, the destructive command set apart, the count and refresh at the reading end |
| UI-23 | Menus and context menus | `sza-menu` + `.uk-menu-list`: rows 24, min 176, square corners, glyph slot, muted shortcut, current row in `SelectionFill`, destructive item, separator; arrows, Enter and Esc |
| UI-24 | Link, shortcut text, rule | `.uk-link`, `.uk-keycaps` (shortcut text as key caps), `.uk-rule` (hairline) |
| UI-25 | List with columns | `table.uk-list` in `.uk-list-frame`: header 24 with sort triangle, zebra rows without grid lines, `.uk-cell-state` glyph column, `.uk-num` end-aligned tabular figures, ellipsis on user data |
| UI-26 | Selection | `tr[data-selected]`, `tr[data-selected][data-focused]`, hover fill; the open page is marked by more than colour (weight 600 in the rail) |
| UI-27 | Details pane | `.uk-details`: selected name in weight 600, muted keys, selectable values, one muted line when nothing is selected |
| UI-28 | Placeholder, empty, loading, error | `.uk-empty` (muted line plus the one command), `.uk-loading-bar` + words, the error bar with its one command |
| UI-29 | Controls of a hand-written body | the library's own composition rule: a page body composes only from the public controls of this table (the gallery section composes one) |
| UI-30 | Information, success, warning, error and lock bars | `.uk-notice` with the tone classes: 2-unit line at the reading start, tint, glyph, text, at most one button and one link |
| UI-31 | The four part states | `.uk-part[data-part="off|broken|restricted"]` - glyph and word together, never colour alone; absent shows nothing and says nothing |
| UI-32 | Progress | `.uk-progress` + `.uk-progress-fill` + `.uk-progress-words` (120 x 8, always with its count in words), `[data-indeterminate]` |
| UI-33 | Tooltips | `data-uk-tip` + `.uk-tip` (raised surface, 1-unit border, 6 x 2 padding, up to 480, wrapping, bidi-aware); the `title` attribute remains the no-script fallback |
| UI-34 | Tabs | no component - UI-34 has no user among the seven windows and was confirmed N/A at the owner acceptance of 2026-12-04; the library names it the same way |
| UI-35 | Scroll bars | no component - the accepted form is the system bar; on the web the browser owns the scroll bar |
| UI-36 | Floating notice and on-air chip | `SzaUiKit.notice()` + `.uk-notice-chip`: glyph, words, elapsed time, one button |
| UI-37 | Dialog frame | `sza-dialog` + `.uk-dialog`: caption with the close button only, body 12 padding, `.uk-answer-row` 40 with a hairline, answers at the reading end, the ringed default, the destructive variant |
| UI-38 | The nine dialog frames | the `.uk-dialog` frame carries D1 question (shown), D2 progress, D3 report, D4 secret (`.uk-password`), D5 item editor, D6 picker, D7 wizard, D8 hand-over, D9 floating notice (`.uk-notice-chip`) - the page-level dialog patterns of the library |
| UI-39 | Message inside a dialog | `.uk-dialog-message`: status glyph, the question itself as a weight-600 heading, the consequences in the detail ink |
| UI-40 | Opening a window | `sza-dialog.open()/close()`: one opener, the overlay owns the z-order, Esc and the overlay click close, focus stays inside |
| UI-41 | Glyph set | `glyphs.css` (generated): the vendored set of 136 meanings as masks, one single-colour silhouette each, currentColor |
| UI-42 | Glyphs in the tree | `.gi` at 16 units, monochrome in the row's ink (selection ink on the open row) - shown in UI-02 |
| UI-43 | Glyph in a page header | `.uk-page-glyph .gi-lg` at 20 units in the identity ink of the page - shown in UI-01 |
| UI-44 | Status glyphs and tones | `.gi-status-*` with `.uk-part` words: ok, warning, error, locked, info, unknown - a tone never stands alone |
| UI-45 | Glyph direction | the generated `[dir="rtl"]` mirror rule, read from `IconMap.RtlMirroredGlyphIds` (nav.back and its kin mirror; the rest do not) |
| UI-46 | Colour roles and themes | `tokens.css` (generated): one palette of roles in dark, light and contrast, switching on the `data-theme` hook the kit stylesheet already reads |
| UI-47 | Sizes, type and spacing | `tokens.css` (generated): both size profiles as `--uk-m-*` properties; nothing is a device pixel |
| UI-48 | Scale | `--uk-scale` multiplies every generated metric (the gallery shows 100% and 175%) |
| UI-49 | Right-to-left | logical CSS edges (`inline-start`/`inline-end`), the whole layout mirrors under `dir="rtl"`; paths and key chords stay left to right (`.uk-path`, `.uk-keycaps`) |
| UI-50 | Keyboard and focus | a visible 1-unit dotted focus rectangle (inset on buttons) or the editor frame; keyboard order follows the reading order |
| UI-51 | Screen-reader names | every glyph-only control carries `aria-label`; the dialog is `aria-modal` with an accessible name; the collapsible group exposes expand and collapse |
| UI-52 | Strings and languages | `SzaUiKit.strings` keyed by the Russian source string with an English column; `lang` selects the table; the product's 13-language rule belongs to the product, the consumer extends the table |
| UI-53 | Window placement | no web meaning - a browser page owns no window placement; size, position and monitors are the browser's, so the library ships nothing for this row |
| UI-54 | Help route | the help mark of the page header (UI-06) links the page's help surface; F1 is the Windows route, the link is the web one |

Desktop kit gaps FileDO named are reference only and add no Windows requirement (FMSWIN-0620): the
Windows program, the kit and the net48 fallback change not at all.
