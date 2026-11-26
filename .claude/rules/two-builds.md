---
paths:
  - "src/*.vbproj"
  - "src/Modern/**"
  - "src/FastMediaSorterCompanion/*.vbproj"
  - "src/Application_Events.vb"
  - "src/OptionalRuntimeManager.vb"
  - "src/Translate/OllamaTranslator.vb"
  - "src/**/*ShareLauncher.vb"
---

# Two builds, one source tree - the full rules

> Area rules for the paths above (auto-loaded). Index and the always-on rules: CLAUDE.md, which carries the
> build table, "Clarify ambiguity first" and the "Maintenance policy". Moved verbatim from CLAUDE.md on 2026-11-25.

Design: `SPECIFICATION_DOTNET10_MODERN_BUILD.md` (local specification); journal: [PROGRESS_DOTNET10_MODERN_BUILD.md](../../docs/guides/PROGRESS_DOTNET10_MODERN_BUILD.md).

## Build matrix

| | **Mainline** | **Fallback** |
|---|---|---|
| Exe | `FastMediaSorter_LITE.exe` (frozen anchor) | `FastMediaSorter_x86.exe` (new name) |
| Project | [src/Modern/FastMediaSorter.Modern.vbproj](../../src/Modern/FastMediaSorter.Modern.vbproj) (SDK-style) | [src/FastMediaSorter.vbproj](../../src/FastMediaSorter.vbproj) (old-style) |
| Target | `net10.0-windows`, x64, self-contained single-file | net48, genuinely `PlatformTarget=x86` (32-bit process) |
| Built by | `dotnet publish` | `msbuild` |
| Runs on | Windows 10 1607+ / 11 / Server 2016+ | Windows 7/8.1 and 32-bit Windows |
| Video | **LibVLC only** | IE WebBrowser (H.264) + LibVLC fallback |
| Images | Magick.NET 15 (Q8, no licence key) | WIC + libwebp 1.6 decoder for WEBP |
| Managed deps | NuGet `PackageReference`; publish lays them down | `packages.config`; every managed dep embedded as a `FmsPayloadmanaged/*.dll` resource, resolved by `RuntimeBootstrap` `AssemblyResolve` (ILMerge is imported but never runs) |

## Rules - do not "fix" these away

- **Shared Windows UI (owner decision):** adopt `WINDOWS-UI` 0.1, `APP-SETTINGS` 0.2 section 8 and `APP-STYLE` 0.12 section 10 from the shared catalog. The modern viewer/settings are the reference for navigation, independent groups/context, side-by-side editors, conventional left checkboxes, readable native numeric controls, complete live theme coverage, DPI and floating viewer chrome; secondary windows follow the same control conventions. `ICON-RENDER` 0.16 section 11 permits navigation identity inks. See [APP-UX pointer](../../docs/contracts/APP-UX.md); normative rules stay in the catalog. Other products need their own implementation and conformance audit; the net48 fallback stays under the maintenance policy above.
- **One app, not two**: one folder, one mutex `FastMediaSorterSingleInstanceMutex`, one registry hive `SZA\FastMediaSorter`. Launching either exe while the other runs forwards the file to the running window - so [Application_Events.vb](../../src/Application_Events.vb) searches **both** process names (`Viewer_Process_Names`): `GetProcessesByName` matches on name only, so searching just our own name finds nothing when the sibling is the one running and cancels the launch **silently**, with no window and no file opened.
- **Both projects compile the SAME sources**, but a NEW file has to be added to the net48 list BY HAND: the modern vbproj links `..\**\*.vb` (picked up automatically), while the old-style [src/FastMediaSorter.vbproj](../../src/FastMediaSorter.vbproj) carries an explicit `<Compile Include="..">` list. A `.vb` dropped under `src/` is seen only by the mainline - the x86 build then fails on the first thing that references it (`BC30451: '..' is not declared`), which is the *good* case; a file nothing references yet is silently not in that exe. Add the `<Compile Include>` entry (with `<DependentUpon>Main_Form.vb</DependentUpon>` for a `Main_Form.*.vb` partial) in the same commit. Divergences live behind `#If NETFRAMEWORK` / `#If Not NETFRAMEWORK` seams, never in per-project file lists, and a change to shared code must make sense on both runtimes.
- **`NETFRAMEWORK` is defined BY HAND**: old-style projects do **not** define it, so [src/FastMediaSorter.vbproj](../../src/FastMediaSorter.vbproj) sets `<DefineConstants>NETFRAMEWORK=True</DefineConstants>` in **both** configurations. Delete or typo it and every seam silently compiles the wrong branch - no error, just a modern-only code path inside the net48 exe.
- **Never delete a seam to "simplify"** - each exists because the two runtimes genuinely differ. There is no seam list here (a hand-kept one drifted four-fifths behind the tree); the tree answers in one line: `grep -rlE '#If (Not )?NETFRAMEWORK' src/ --include=*.vb`. Whole-file seams (the file is one runtime's only) are worth knowing by shape: [src/Imaging/](../../src/Imaging) decoders and encoders, `Main_Form.Zoom.vb` + `ZoomMath.vb`, `Main_Form.PerspectiveHalo.vb`, both `*.ShareLauncher.vb`.
- **Shared adjacent libraries, resolved per process bitness** out of the same tree: `libvlc\win-x64` vs `libvlc\win-x86`, `x64\tesseract50.dll` vs `x86\` (`CurrentArchFolder()`/`CurrentVlcArchFolder()` in [OptionalRuntimeManager.vb](../../src/OptionalRuntimeManager.vb)). This needed no code change - don't "unify" it.
- **The x86 build keeps OCR and translation; only Share is cut** (owner decision). Share cannot work there: the Companion it wakes is `net10.0-windows` **x64**, so it does not start on Windows 7/8.1 or 32-bit Windows - exactly the machines the x86 exe exists for. `Main_Form.ShareLauncher.vb` and `Table_Form.ShareLauncher.vb` are whole-file `#If Not NETFRAMEWORK`, and the installer's `share` component carries `MinVersion: 10.0.14393`. **There is no `FEATURE_FULL` constant and no stripped build configuration** (epic O-7): there is exactly ONE net48 build and it IS the x86 fallback, so `NETFRAMEWORK` already names it - a second constant would only add a way for the two to disagree. The epic's section 1.1 still describes a leaner legacy without OCR/translate; that predates the two-exe directive and is superseded.

**Modern-only compatibility pins** (each deliberate; removing one is a visible regression):
- `ApplyApplicationDefaults` in [Application_Events.vb](../../src/Application_Events.vb) selects `HighDpiMode.PerMonitorV2` + `Microsoft Sans Serif` 8.25 for the modern viewer. The **shipped net48 exe never embedded `app.manifest`**, so DPI-unaware IS the reference behavior; .NET would otherwise default to `SystemAware` + Segoe UI 9pt and shift the pixel-tuned Designer layout.
- The modern vbproj sets `System.Globalization.UseNls=true` so `abc`/`xyz` file sorting matches net48 (.NET 5+ uses ICU, net48 uses NLS).
- Tesseract's loader needs `InteropDotNet.LibraryLoader.Instance.CustomSearchPath` under single-file publish (`Assembly.Location` is `""` there).
- A portable JSON facade in `TranslateHttp` ([src/Translate/OllamaTranslator.vb](../../src/Translate/OllamaTranslator.vb)) keeps `JavaScriptSerializer` on net48 and uses `System.Text.Json` on modern, shaped to the same untyped graph so the **OCR disk cache stays compatible** across both exes.
