Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports System.IO
Imports System.Reflection
Imports System.Text
Imports System.Text.Json
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Media
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell
Imports Sza.UiKit.Theme
Imports Xunit

''' <summary>
''' Targeted unit and STA facts for FMSWIN-1364: KitLanguages, KitDefaultStrings (all 13 languages
''' across all 6 IKit*Strings interfaces, RTL, runtime switching, overrides/fallbacks), and
''' KitPaletteBridge (APP-SETTINGS theme mode resolution, uikit-tokens.json parity across light/dark/
''' contrast before and after switching, APP-STYLE aliases, and override precedence).
''' </summary>
<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class KitDefaultsFacts

    Private Shared Function FindRepoRoot() As String
        Dim dir As New DirectoryInfo(AppContext.BaseDirectory)
        While dir IsNot Nothing
            If File.Exists(Path.Combine(dir.FullName, "FastMediaSorter.sln")) Then
                Return dir.FullName
            End If
            dir = dir.Parent
        End While
        Throw New DirectoryNotFoundException("Could not locate FastMediaSorter.sln above " & AppContext.BaseDirectory)
    End Function

    Private Shared Sub RunOnSta(action As Action)
        Sta.Run(action)
    End Sub

    Private Shared Function HexOf(color As Color) As String
        Return "#" & color.R.ToString("X2", CultureInfo.InvariantCulture) &
                      color.G.ToString("X2", CultureInfo.InvariantCulture) &
                      color.B.ToString("X2", CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Minimal host using only KitDefaultStrings and KitPaletteBridge (zero copied tables).</summary>
    Private NotInheritable Class MinimalHost
        Implements IKitHost
        Implements IKitPaletteBridge

        Private ReadOnly _strings As KitDefaultStrings
        Private ReadOnly _bridge As KitPaletteBridge

        Public Sub New(languageCode As String, bridge As KitPaletteBridge)
            _strings = New KitDefaultStrings(languageCode)
            _bridge = bridge
            AddHandler _strings.LanguageChanged, Sub(s, e) RaiseEvent LanguageChanged(Me, EventArgs.Empty)
            AddHandler _bridge.ThemeChanged, Sub(s, e) RaiseEvent ThemeChanged(Me, EventArgs.Empty)
        End Sub

        Public ReadOnly Property DefaultStrings As KitDefaultStrings
            Get
                Return _strings
            End Get
        End Property

        Public ReadOnly Property Bridge As KitPaletteBridge
            Get
                Return _bridge
            End Get
        End Property

        Public ReadOnly Property Strings As IKitStrings Implements IKitHost.Strings
            Get
                Return _strings
            End Get
        End Property

        Public ReadOnly Property LanguageCode As String Implements IKitHost.LanguageCode
            Get
                Return _strings.LanguageCode
            End Get
        End Property

        Public ReadOnly Property UiCulture As CultureInfo Implements IKitHost.UiCulture
            Get
                Return _strings.UiCulture
            End Get
        End Property

        Public ReadOnly Property IsRightToLeft As Boolean Implements IKitHost.IsRightToLeft
            Get
                Return _strings.IsRightToLeft
            End Get
        End Property

        Public ReadOnly Property FontFamilyName As String Implements IKitHost.FontFamilyName
            Get
                Return _strings.FontFamilyName
            End Get
        End Property

        Public Event LanguageChanged As EventHandler Implements IKitHost.LanguageChanged

        Public Function Palette() As KitPalette Implements IKitHost.Palette
            Return _bridge.Palette()
        End Function

        Public ReadOnly Property IsHighContrast As Boolean Implements IKitHost.IsHighContrast
            Get
                Return _bridge.IsHighContrast
            End Get
        End Property

        Public Event ThemeChanged As EventHandler Implements IKitHost.ThemeChanged

        Public Function Metrics() As KitMetrics Implements IKitHost.Metrics
            Return KitMetrics.ForProfile(KitProfile.Ordinary, 1.0)
        End Function

        Public ReadOnly Property Profile As KitProfile Implements IKitHost.Profile
            Get
                Return KitProfile.Ordinary
            End Get
        End Property

        Public Event ScaleChanged As EventHandler Implements IKitHost.ScaleChanged
        Public Event PartsChanged As EventHandler Implements IKitHost.PartsChanged

        Public ReadOnly Property Parts As IInstalledParts Implements IKitHost.Parts
            Get
                Return Nothing
            End Get
        End Property

        Public Function OpenAsset(logicalName As String) As Stream Implements IKitHost.OpenAsset
            Return Nothing
        End Function

        Public Function HelpExists(surfaceId As String, anchor As String) As Boolean Implements IKitHost.HelpExists
            Return False
        End Function

        Public Sub OpenHelp(surfaceId As String, anchor As String) Implements IKitHost.OpenHelp
        End Sub

        Public Function LoadNavState(contextKey As String) As NavState Implements IKitHost.LoadNavState
            Return New NavState With {.Pages = New Dictionary(Of String, PageState)(StringComparer.Ordinal)}
        End Function

        Public Sub SaveNavState(contextKey As String, state As NavState) Implements IKitHost.SaveNavState
        End Sub

        Public Function LoadListState(contextKey As String, listId As String) As ListState Implements IKitHost.LoadListState
            Return Nothing
        End Function

        Public Sub SaveListState(contextKey As String, listId As String, state As ListState) Implements IKitHost.SaveListState
        End Sub

        Public Function LoadPlacement(placementKey As String) As KitPlacement Implements IKitHost.LoadPlacement
            Return New KitPlacement With {.IsEmpty = True}
        End Function

        Public Sub SavePlacement(placementKey As String, placement As KitPlacement) Implements IKitHost.SavePlacement
        End Sub

        Public Function SearchMatches(query As String, caption As String, hint As String, options As IEnumerable(Of String)) As Boolean Implements IKitHost.SearchMatches
            Return False
        End Function

        Public Function TimingBegin() As Long Implements IKitHost.TimingBegin
            Return 0L
        End Function

        Public Sub TimingComplete(name As String, kind As KitTimingKind, startTicks As Long) Implements IKitHost.TimingComplete
        End Sub

        Public Sub ApplyTitleBar(hwnd As IntPtr) Implements IKitHost.ApplyTitleBar
        End Sub

        Public Sub EnableModelessKeyboard(window As Window) Implements IKitHost.EnableModelessKeyboard
        End Sub

        Public Sub PrepareDialog(dialogHwnd As IntPtr, ownerHwnd As IntPtr) Implements IKitHost.PrepareDialog
        End Sub

        Public Function IdentityInk(name As String) As Color? Implements IKitHost.IdentityInk
            Return Nothing
        End Function

        Public Function PaletteKeyMap() As IReadOnlyDictionary(Of String, String) Implements IKitPaletteBridge.PaletteKeyMap
            Return _bridge.PaletteKeyMap()
        End Function

        Public Sub PopulateExtraResources(palette As KitPalette, target As ResourceDictionary) Implements IKitPaletteBridge.PopulateExtraResources
            _bridge.PopulateExtraResources(palette, target)
        End Sub
    End Class

    Private NotInheritable Class PartialResetHost
        Implements IKitStrings
        Implements IKitResetStrings

        Public ReadOnly Property Search As String Implements IKitStrings.Search
            Get
                Return "Find item"
            End Get
        End Property
        Public ReadOnly Property Help As String Implements IKitStrings.Help
            Get
                Return ""
            End Get
        End Property
        Public ReadOnly Property More As String Implements IKitStrings.More
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property Loading As String Implements IKitStrings.Loading
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property Close As String Implements IKitStrings.Close
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property Cancel As String Implements IKitStrings.Cancel
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property Ok As String Implements IKitStrings.Ok
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property Apply As String Implements IKitStrings.Apply
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property Retry As String Implements IKitStrings.Retry
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property Reset As String Implements IKitStrings.Reset
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property ExpandAll As String Implements IKitStrings.ExpandAll
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property CollapseAll As String Implements IKitStrings.CollapseAll
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property Browse As String Implements IKitStrings.Browse
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property Copy As String Implements IKitStrings.Copy
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property Columns As String Implements IKitStrings.Columns
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property NothingFound As String Implements IKitStrings.NothingFound
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property OpensWindow As String Implements IKitStrings.OpensWindow
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property Pending As String Implements IKitStrings.Pending
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property CommandFailed As String Implements IKitStrings.CommandFailed
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property PageHelpTip As String Implements IKitStrings.PageHelpTip
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property SearchPrompt As String Implements IKitStrings.SearchPrompt
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property ClearSearch As String Implements IKitStrings.ClearSearch
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property NavigationName As String Implements IKitStrings.NavigationName
            Get
                Return Nothing
            End Get
        End Property
        Public Function OpensWindowTip(windowTitle As String) As String Implements IKitStrings.OpensWindowTip
            Return Nothing
        End Function
        Public ReadOnly Property OptionalStep As String Implements IKitStrings.OptionalStep
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property ChangeShortcut As String Implements IKitStrings.ChangeShortcut
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property PressChord As String Implements IKitStrings.PressChord
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property SecretSet As String Implements IKitStrings.SecretSet
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property Clear As String Implements IKitStrings.Clear
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property OpenInExplorer As String Implements IKitStrings.OpenInExplorer
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property PathNotFound As String Implements IKitStrings.PathNotFound
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property ValueNotUnderstood As String Implements IKitStrings.ValueNotUnderstood
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property RevertDraft As String Implements IKitStrings.RevertDraft
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property StateOff As String Implements IKitStrings.StateOff
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property StateBroken As String Implements IKitStrings.StateBroken
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property StateRestricted As String Implements IKitStrings.StateRestricted
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property Refresh As String Implements IKitStrings.Refresh
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property Filter As String Implements IKitStrings.Filter
            Get
                Return Nothing
            End Get
        End Property
        Public Function SelectedCount(selected As Integer, total As Integer) As String Implements IKitStrings.SelectedCount
            Return Nothing
        End Function
        Public ReadOnly Property NothingSelected As String Implements IKitStrings.NothingSelected
            Get
                Return Nothing
            End Get
        End Property
        Public Function SelectedItems(count As Integer) As String Implements IKitStrings.SelectedItems
            Return Nothing
        End Function
        Public ReadOnly Property LoadFailed As String Implements IKitStrings.LoadFailed
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property DetailsPane As String Implements IKitStrings.DetailsPane
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property ViewDetails As String Implements IKitStrings.ViewDetails
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property ViewCompact As String Implements IKitStrings.ViewCompact
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property ViewTiles As String Implements IKitStrings.ViewTiles
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property Save As String Implements IKitStrings.Save
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property Back As String Implements IKitStrings.Back
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property [Next] As String Implements IKitStrings.[Next]
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property Finish As String Implements IKitStrings.Finish
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property Skip As String Implements IKitStrings.Skip
            Get
                Return Nothing
            End Get
        End Property
        Public Function StepOf(index As Integer, count As Integer) As String Implements IKitStrings.StepOf
            Return Nothing
        End Function
        Public ReadOnly Property SaveToFile As String Implements IKitStrings.SaveToFile
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property Checking As String Implements IKitStrings.Checking
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property SecretRepeat As String Implements IKitStrings.SecretRepeat
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property SecretMismatch As String Implements IKitStrings.SecretMismatch
            Get
                Return Nothing
            End Get
        End Property
        Public Function SecretTooShort(minLength As Integer) As String Implements IKitStrings.SecretTooShort
            Return Nothing
        End Function
        Public Function ExpiresIn(remaining As String) As String Implements IKitStrings.ExpiresIn
            Return Nothing
        End Function
        Public ReadOnly Property Copied As String Implements IKitStrings.Copied
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property ResetPage As String Implements IKitResetStrings.ResetPage
            Get
                Return "Restore defaults"
            End Get
        End Property
        Public ReadOnly Property UndoReset As String Implements IKitResetStrings.UndoReset
            Get
                Return ""
            End Get
        End Property
        Public Function ResetQuestion(count As Integer) As String Implements IKitResetStrings.ResetQuestion
            Return Nothing
        End Function
        Public Function ResetChange(caption As String, current As String, target As String) As String Implements IKitResetStrings.ResetChange
            Return Nothing
        End Function
        Public ReadOnly Property ResetNothing As String Implements IKitResetStrings.ResetNothing
            Get
                Return Nothing
            End Get
        End Property
        Public Function ResetDone(count As Integer) As String Implements IKitResetStrings.ResetDone
            Return Nothing
        End Function
        Public Function UndoDone(restored As Integer, total As Integer) As String Implements IKitResetStrings.UndoDone
            Return Nothing
        End Function
        Public ReadOnly Property ValueOn As String Implements IKitResetStrings.ValueOn
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property ValueOff As String Implements IKitResetStrings.ValueOff
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property ValueEmpty As String Implements IKitResetStrings.ValueEmpty
            Get
                Return Nothing
            End Get
        End Property
    End Class

    <Fact>
    Public Sub KitLanguages_declares_13_endonyms_rtl_fonts_and_culture_mapping()
        Assert.Equal(13, KitLanguages.Codes.Count)
        Assert.Equal(13, KitLanguages.Names.Count)
        Assert.Equal(13, KitLanguages.RightToLeftByCode.Count)
        Assert.Equal(13, KitLanguages.Names.Distinct(StringComparer.Ordinal).Count())
        Assert.Equal("Русский", KitLanguages.NameOfCode("ru"))
        Assert.Equal("Українська", KitLanguages.NameOfCode("uk"))

        Assert.True(KitLanguages.IsRightToLeft("ar"))
        Assert.True(KitLanguages.IsRightToLeft("ur"))
        For Each code As String In KitLanguages.Codes
            If code <> "ar" AndAlso code <> "ur" Then
                Assert.False(KitLanguages.IsRightToLeft(code), code & " should be LTR")
            End If
        Next

        Assert.Equal("Nirmala UI", KitLanguages.FontFamilyFor("hi"))
        Assert.Equal("Nirmala UI", KitLanguages.FontFamilyFor("bn"))
        Assert.Equal("Microsoft YaHei UI", KitLanguages.FontFamilyFor("zh"))
        Assert.Equal("Segoe UI", KitLanguages.FontFamilyFor("ar"))
        Assert.Equal("Segoe UI", KitLanguages.FontFamilyFor("ur"))
        Assert.Null(KitLanguages.FontFamilyFor("en"))

        Assert.Equal("pt-BR", KitLanguages.CultureFor("pt").Name)
        Assert.Equal("en", KitLanguages.Normalize("xx-unknown"))
        Assert.Equal("de", KitLanguages.Normalize("de-AT"))
        Assert.Equal("en", KitLanguages.DefaultCode(CultureInfo.GetCultureInfo("ja-JP"), CultureInfo.GetCultureInfo("ko-KR")))
        Assert.Equal("uk", KitLanguages.DefaultCode(CultureInfo.GetCultureInfo("uk-UA"), CultureInfo.GetCultureInfo("en-US")))
    End Sub

    <Fact>
    Public Sub KitDefaultStrings_resolves_all_required_keys_in_all_13_languages()
        Dim keys As IReadOnlyList(Of String) = KitDefaultStrings.RequiredKeys
        Assert.True(keys.Count >= 120, $"Expected >=120 keys, found {keys.Count}")

        Dim smartQuoteCount As Integer = 0
        Dim leakedCyrillic As New List(Of String)()
        For Each code As String In KitLanguages.Codes
            Dim s As New KitDefaultStrings(code)
            Assert.Equal(code, s.LanguageCode)

            For Each key As String In keys
                Assert.True(KitDefaultStrings.HasKey(code, key), $"Missing {code}/{key}")
                Dim value As String = s.Resolve(key)
                Assert.False(String.IsNullOrWhiteSpace(value), $"Blank {code}/{key}")
                If value.Contains(ChrW(&H201C)) OrElse value.Contains(ChrW(&H201D)) Then
                    smartQuoteCount += 1
                End If
                If code <> "ru" AndAlso code <> "uk" AndAlso Regex.IsMatch(value, "[\u0400-\u04FF]") Then
                    leakedCyrillic.Add($"{code}/{key}")
                End If
            Next

            ' Exercise all 6 interface contracts (including parameterized members and enums).
            Assert.False(String.IsNullOrWhiteSpace(s.Search))
            Assert.False(String.IsNullOrWhiteSpace(s.RailResizeName))
            Assert.False(String.IsNullOrWhiteSpace(s.DetailsResizeName))
            Assert.Contains("F5", s.TesterNothing("F5"))
            Assert.Contains("Win", s.OpensWindowTip("Win"))
            Assert.Contains("2", s.SelectedCount(2, 5))
            Assert.Contains("3", s.SelectedItems(3))
            Assert.Contains("1", s.StepOf(1, 4))
            Assert.Contains("8", s.SecretTooShort(8))
            Assert.Contains("5m", s.ExpiresIn("5m"))
            Assert.Contains("3", s.ResetQuestion(3))
            Assert.Contains("A", s.ResetChange("A", "B", "C"))
            Assert.Contains("2", s.ResetDone(2))
            Assert.Contains("1", s.UndoDone(1, 2))
            Assert.Contains("2", s.UndoDone(2, 2))
            Assert.Contains("2", s.ExportDone(2))
            Assert.Contains("p", s.SourceLine("p", "2026-12-27"))
            Assert.Contains("p", s.SourceLine("p", Nothing))
            Assert.Contains("2026", s.SourceLine(Nothing, "2026-12-27"))
            Assert.False(String.IsNullOrWhiteSpace(s.SourceLine(Nothing, Nothing)))
            Assert.Contains("4", s.PartCaption("G", 4))
            Assert.Contains("C", s.ChangeLine("K", "B", "C"))
            Assert.Contains("C", s.ReplaceOnlyLine("K", "B", "C"))
            Assert.Contains("2", s.ImportButton(2))
            Assert.Contains("2", s.ImportDone(2))
            Assert.Contains("1", s.UndoImportDone(1, 2))

            For Each fault As SettingsDocumentFault In [Enum].GetValues(GetType(SettingsDocumentFault))
                Assert.False(String.IsNullOrWhiteSpace(s.Refused(fault, "d")), $"{code}/{fault}")
            Next
            For Each reason As SkipReason In [Enum].GetValues(GetType(SkipReason))
                Assert.Contains("subj", s.SkipText(reason, "subj"), StringComparison.Ordinal)
            Next
        Next

        Assert.Equal(0, smartQuoteCount)
        Assert.Empty(leakedCyrillic)
    End Sub

    <Fact>
    Public Sub KitDefaultStrings_overrides_win_and_missing_fall_back_with_safe_format()
        Dim customOverrides As New Dictionary(Of String, String)(StringComparer.Ordinal) From {
            {"Search", "Custom Search"},
            {"Help", ""},
            {"OpensWindowTip", "Launch {0}!"},
            {"SelectedCount", "Bad {0} {5"}
        }
        Dim host As New PartialResetHost()
        Dim strings As New KitDefaultStrings("de", customOverrides, host)

        Assert.Equal("Custom Search", strings.Search)
        Assert.Equal("Hilfe", strings.Help)
        Assert.Equal("Restore defaults", strings.ResetPage)
        Assert.Equal("Zurücksetzen rückgängig machen", strings.UndoReset)
        Assert.Equal("Launch Demo!", strings.OpensWindowTip("Demo"))
        Assert.Equal("Bad {0} {5", strings.SelectedCount(2, 5))

        ' Missing host interface falls back to active language default.
        Dim enDefault As New KitDefaultStrings("de")
        Assert.Equal(enDefault.DetailsResizeName, strings.DetailsResizeName)
        Assert.Equal(enDefault.TesterPrompt, strings.TesterPrompt)
        Assert.Equal(enDefault.ExportCaption, strings.ExportCaption)
    End Sub

    <Fact>
    Public Sub Minimal_host_switches_language_and_rtl_live_in_KitWindow()
        RunOnSta(
            Sub()
                KitApp.CloseAll()
                Dim bridge As New KitPaletteBridge(includeAppStyleAliases:=True)
                Dim host As New MinimalHost("en", bridge)
                Dim changedCount As Integer = 0
                AddHandler host.LanguageChanged, Sub(s, e) changedCount += 1

                Dim p1 As New PageNode("p1", "General", "app.settings") With {.Content = Function() New SettingsPage()}
                Dim spec As New WindowSpec("min-win", Function() "Minimal",
                    Function() New NavTree With {.Sections = New NavSection() {New NavSection("s", "S") With {.Entries = New NavEntry() {p1}}}}) With {
                    .Searchable = True
                }

                KitApp.EnsureForTest(host, New KitCatalog("minimal", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Dim w As New KitWindow(spec, host)
                Assert.Equal(FlowDirection.LeftToRight, w.FlowDirection)
                Assert.Equal("Search (Ctrl+F)", w.SearchBoxControl.Prompt)
                Assert.Equal("Sections", w.View.DrawerToggleName)

                ' Same code (different case) does not fire LanguageChanged.
                host.DefaultStrings.LanguageCode = "EN"
                Assert.Equal(0, changedCount)

                ' Live switch to Arabic flips RTL, font, culture, and shell strings.
                host.DefaultStrings.LanguageCode = "ar"
                Assert.Equal(1, changedCount)
                w.ApplyLanguage()
                Assert.Equal(FlowDirection.RightToLeft, w.FlowDirection)
                Assert.Equal("ar", w.Language.IetfLanguageTag)
                Assert.Equal("Segoe UI", w.FontFamily.Source)
                Assert.Equal(host.DefaultStrings.SearchPrompt, w.SearchBoxControl.Prompt)
                Assert.Equal(host.DefaultStrings.NavigationName, w.View.DrawerToggleName)
                Assert.Equal(host.DefaultStrings.RailResizeName, w.View.RailHandleName)
                Assert.Equal(host.DefaultStrings.NavigationName, AutomationProperties.GetName(w.Rail))

                ' Switch to Russian restores LTR and updates text.
                host.DefaultStrings.LanguageCode = "ru"
                Assert.Equal(2, changedCount)
                w.ApplyLanguage()
                Assert.Equal(FlowDirection.LeftToRight, w.FlowDirection)
                Assert.Equal("Поиск (Ctrl+F)", w.SearchBoxControl.Prompt)
            End Sub)
    End Sub

    <Fact>
    Public Sub KitPaletteBridge_resolves_modes_and_high_contrast_precedence()
        Assert.Equal(KitThemeMode.System, KitPaletteBridge.ParseMode(Nothing))
        Assert.Equal(KitThemeMode.System, KitPaletteBridge.ParseMode("future-mode"))
        Assert.Equal(KitThemeMode.Light, KitPaletteBridge.ParseMode(" Light "))
        Assert.Equal(KitThemeMode.Dark, KitPaletteBridge.ParseMode("DARK"))
        Assert.Equal("system", KitPaletteBridge.ModeToSetting(KitThemeMode.System))
        Assert.Equal("light", KitPaletteBridge.ModeToSetting(KitThemeMode.Light))
        Assert.Equal("dark", KitPaletteBridge.ModeToSetting(KitThemeMode.Dark))

        Assert.Equal("light", KitPaletteBridge.ResolveThemeName(KitThemeMode.System, True, False))
        Assert.Equal("dark", KitPaletteBridge.ResolveThemeName(KitThemeMode.System, False, False))
        Assert.Equal("light", KitPaletteBridge.ResolveThemeName(KitThemeMode.Light, False, False))
        Assert.Equal("dark", KitPaletteBridge.ResolveThemeName(KitThemeMode.Dark, True, False))

        ' APP-SETTINGS rule 6: high contrast wins over every mode.
        Assert.Equal("contrast", KitPaletteBridge.ResolveThemeName(KitThemeMode.System, True, True))
        Assert.Equal("contrast", KitPaletteBridge.ResolveThemeName(KitThemeMode.Light, True, True))
        Assert.Equal("contrast", KitPaletteBridge.ResolveThemeName(KitThemeMode.Dark, False, True))
    End Sub

    <Fact>
    Public Sub KitPaletteBridge_matches_uikit_tokens_json_across_theme_switches()
        Dim tokensPath As String = Path.Combine(FindRepoRoot(), "dist", "nuget", "uikit-tokens.json")
        Assert.True(File.Exists(tokensPath), "Missing uikit-tokens.json at " & tokensPath)
        Dim jsonText As String = File.ReadAllText(tokensPath, Encoding.UTF8)

        Dim extraHits As Integer = 0
        Dim keyMap As New Dictionary(Of String, String)(StringComparer.Ordinal) From {
            {"WindowBackground", "surface.window"},
            {"TextBrush", "TextPrimary"}
        }
        Dim bridge As KitPaletteBridge = KitPaletteBridge.FromTokensJson(
            jsonText,
            keyMap:=keyMap,
            extraResources:=Sub(pal, dict)
                                extraHits += 1
                                dict("Host.ExtraMarker") = If(pal.IsHighContrast, "hc", If(pal.IsDark, "dark", "light"))
                            End Sub,
            includeAppStyleAliases:=True)

        Assert.Equal(28, KitPaletteBridge.AppStyleRoleAliases.Count)

        Dim events As Integer = 0
        AddHandler bridge.ThemeChanged, Sub(s, e) events += 1

        Using doc As JsonDocument = JsonDocument.Parse(jsonText)
            Dim themesEl As JsonElement = doc.RootElement.GetProperty("themes")
            Dim sequence As (Mode As KitThemeMode, SysLight As Boolean, Hc As Boolean, Expected As String)() = {
                (KitThemeMode.Light, False, False, "light"),
                (KitThemeMode.Dark, True, False, "dark"),
                (KitThemeMode.Dark, False, True, "contrast"),
                (KitThemeMode.Light, True, False, "light")
            }

            Dim prevDict As ResourceDictionary = Nothing
            For i As Integer = 0 To sequence.Length - 1
                Dim stepItem = sequence(i)
                bridge.SetState(stepItem.Mode, stepItem.SysLight, stepItem.Hc, force:=(i = 0))
                Assert.Equal(stepItem.Expected, bridge.CurrentThemeName)
                Dim dict As ResourceDictionary = bridge.BuildResources()
                Dim pal As KitPalette = bridge.Palette()
                Dim expectedTheme As JsonElement = themesEl.GetProperty(stepItem.Expected)
                Assert.Equal(expectedTheme.GetProperty("isDark").GetBoolean(), pal.IsDark)
                Assert.Equal(expectedTheme.GetProperty("isHighContrast").GetBoolean(), pal.IsHighContrast)

                For Each roleProp As JsonProperty In expectedTheme.GetProperty("roles").EnumerateObject()
                    Dim brush = TryCast(dict(ThemeResources.Key(roleProp.Name)), SolidColorBrush)
                    Assert.NotNull(brush)
                    Assert.True(brush.IsFrozen)
                    Assert.Equal(roleProp.Value.GetString(), HexOf(brush.Color))
                    Assert.Equal(roleProp.Value.GetString(), HexOf(DirectCast(dict(ThemeResources.Key(roleProp.Name) & ".Color"), Color)))
                Next

                Assert.Same(dict("Theme.SurfaceWindow"), dict("WindowBackground"))
                Assert.Same(dict("Theme.TextPrimary"), dict("TextBrush"))
                Assert.Same(dict("Theme.SelectionFill"), dict("selection.fill"))
                Assert.Same(dict("Theme.InfoTint"), dict("status.info.fill"))
                Assert.Same(dict("Theme.LockTint"), dict("status.locked.fill"))
                Assert.Equal(If(stepItem.Hc, "hc", If(stepItem.Expected = "dark", "dark", "light")), CStr(dict("Host.ExtraMarker")))

                If prevDict IsNot Nothing Then
                    Assert.NotSame(prevDict("Theme.SurfaceWindow"), dict("Theme.SurfaceWindow"))
                End If
                prevDict = dict
            Next
        End Using

        Assert.Equal(4, events)
        Assert.Equal(4, extraHits)
    End Sub

    <Fact>
    Public Sub KitPaletteBridge_overrides_win_without_leaking_into_high_contrast()
        Dim customAccent As Color = Color.FromRgb(&H12, &H34, &H56)
        Dim customHcWindow As Color = Color.FromRgb(&H10, &H10, &H20)
        Dim globalOver As New Dictionary(Of String, Color)(StringComparer.Ordinal) From {
            {"accent", customAccent}
        }
        Dim themeOver As New Dictionary(Of String, IReadOnlyDictionary(Of String, Color))(StringComparer.Ordinal) From {
            {"contrast", New Dictionary(Of String, Color)(StringComparer.Ordinal) From {{"SurfaceWindow", customHcWindow}}}
        }
        Dim bridge As New KitPaletteBridge(roleOverrides:=globalOver, themeRoleOverrides:=themeOver)

        Dim light As KitPalette = bridge.PaletteFor("light")
        Dim dark As KitPalette = bridge.PaletteFor("dark")
        Dim contrast As KitPalette = bridge.PaletteFor("contrast")

        Assert.Equal(customAccent, light.ColorOf("Accent"))
        Assert.Equal(customAccent, dark.ColorOf("Accent"))
        ' Missing overrides fall back to kit defaults.
        Assert.Equal(KitThemes.For("light").ColorOf("SurfaceWindow"), light.ColorOf("SurfaceWindow"))
        Assert.Equal(KitThemes.For("dark").ColorOf("SurfaceWindow"), dark.ColorOf("SurfaceWindow"))
        ' High contrast ignores global brand accent override, honors explicit contrast override.
        Assert.Equal(KitThemes.For("contrast").ColorOf("Accent"), contrast.ColorOf("Accent"))
        Assert.Equal(customHcWindow, contrast.ColorOf("SurfaceWindow"))
        Assert.Equal(contrast.ColorOf("TextPrimary"), contrast.ColorOf("Danger"))

        ' Partial/future tokens JSON falls back missing roles and rejects malformed hex.
        Dim partialJson As String = "{""themes"":{""light"":{""roles"":{""surface.window"":""#ABCDEF"",""future.role"":""#112233""}}}}"
        Dim partialBridge As KitPaletteBridge = KitPaletteBridge.FromTokensJson(partialJson)
        Dim partialLight As KitPalette = partialBridge.PaletteFor("light")
        Assert.Equal(Color.FromRgb(&HAB, &HCD, &HEF), partialLight.ColorOf("SurfaceWindow"))
        Assert.Equal(KitThemes.For("light").ColorOf("TextPrimary"), partialLight.ColorOf("TextPrimary"))

        Dim badHexJson As String = "{""themes"":{""light"":{""roles"":{""SurfaceWindow"":""not-a-color""}}}}"
        Assert.Throws(Of FormatException)(Function() KitPaletteBridge.FromTokensJson(badHexJson))
    End Sub

End Class
