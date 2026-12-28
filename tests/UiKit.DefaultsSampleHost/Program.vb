Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Reflection
Imports System.Text
Imports System.Threading
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Media
Imports Sza.UiKit.About
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Help
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell
Imports Sza.UiKit.Theme

''' <summary>
''' Standalone minimal WPF host proving all five W5 Sza.UiKit defaults work together out of the box
''' and with custom host overrides (FMSWIN-1368). Runs strictly offscreen without Show().
''' </summary>
Module Program

    Private Const SampleHelpMapJson As String =
        "{""schemaVersion"":1,""product"":""minimal-host"",""index"":""index"",""sourceLocale"":""en""," &
        """surfaces"":[" &
        "{""id"":""settings"",""name"":""Settings"",""form"":""page"",""help"":""settings-main"",""elements"":[{""control"":""theme.mode"",""anchor"":""theme""}]}," &
        "{""id"":""about"",""name"":""About"",""form"":""inherit"",""parent"":""settings"",""anchor"":""about""}," &
        "{""id"":""quiet"",""name"":""Quiet"",""form"":""page"",""help"":""quiet-help"",""ask"":""off""}" &
        "]}"

    Private Const SampleIdentityJson As String =
        "{""schemaVersion"":1,""product"":""Minimal Demo Host"",""generator"":""test-fixture""," &
        """renditions"":[{""surface"":""app.about"",""path"":""assets/logo-about.png"",""format"":""png"",""width"":128,""height"":128,""sha256"":""aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa""}]}"

    Private NotInheritable Class EmptyParts
        Implements IInstalledParts

        Public ReadOnly Property SetId As String Implements IInstalledParts.SetId
            Get
                Return "minimal"
            End Get
        End Property

        Public Function Has(partId As String) As Boolean Implements IInstalledParts.Has
            Return True
        End Function
    End Class

    Private NotInheritable Class CustomGlyphOverrideProvider
        Implements IKitGlyphProvider

        Private ReadOnly _overrideGeometry As Geometry

        Public Sub New(overrideGeometry As Geometry)
            _overrideGeometry = overrideGeometry
        End Sub

        Public Function TryGetGlyphGeometry(glyphId As String) As Geometry Implements IKitGlyphProvider.TryGetGlyphGeometry
            If String.Equals(glyphId, "app.schedule", StringComparison.Ordinal) Then
                Return _overrideGeometry
            End If
            Return Nothing
        End Function
    End Class

    Private NotInheritable Class DefaultsMinimalHost
        Implements IKitHost
        Implements IKitPaletteBridge
        Implements IKitGlyphProvider

        Private ReadOnly _strings As KitDefaultStrings
        Private ReadOnly _bridge As KitPaletteBridge
        Private ReadOnly _glyphOverride As IKitGlyphProvider
        Private ReadOnly _openAssetOverride As Func(Of String, Stream)
        Private ReadOnly _helpMap As KitHelpMap
        Private ReadOnly _customHelpExists As Func(Of String, String, Boolean)
        Private ReadOnly _customHelpOpen As Action(Of String, String)
        Private ReadOnly _parts As IInstalledParts = New EmptyParts()

        Public ReadOnly OpenedHelpCalls As New List(Of String)()

        Public Sub New(strings As KitDefaultStrings,
                       bridge As KitPaletteBridge,
                       helpMap As KitHelpMap,
                       Optional glyphOverride As IKitGlyphProvider = Nothing,
                       Optional openAssetOverride As Func(Of String, Stream) = Nothing,
                       Optional customHelpExists As Func(Of String, String, Boolean) = Nothing,
                       Optional customHelpOpen As Action(Of String, String) = Nothing)
            _strings = strings
            _bridge = bridge
            _helpMap = helpMap
            _glyphOverride = glyphOverride
            _openAssetOverride = openAssetOverride
            _customHelpExists = customHelpExists
            _customHelpOpen = customHelpOpen
            AddHandler _strings.LanguageChanged, Sub(s, e) RaiseEvent LanguageChanged(Me, EventArgs.Empty)
            AddHandler _bridge.ThemeChanged, Sub(s, e) RaiseEvent ThemeChanged(Me, EventArgs.Empty)
        End Sub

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
                Return KitLanguages.CultureFor(_strings.LanguageCode)
            End Get
        End Property
        Public ReadOnly Property IsRightToLeft As Boolean Implements IKitHost.IsRightToLeft
            Get
                Return KitLanguages.IsRightToLeft(_strings.LanguageCode)
            End Get
        End Property
        Public ReadOnly Property FontFamilyName As String Implements IKitHost.FontFamilyName
            Get
                Return If(KitLanguages.FontFamilyFor(_strings.LanguageCode), "Segoe UI")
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
        Public ReadOnly Property Parts As IInstalledParts Implements IKitHost.Parts
            Get
                Return _parts
            End Get
        End Property
        Public Event PartsChanged As EventHandler Implements IKitHost.PartsChanged

        Public Function OpenAsset(logicalName As String) As Stream Implements IKitHost.OpenAsset
            If _openAssetOverride IsNot Nothing Then
                Return _openAssetOverride.Invoke(logicalName)
            End If
            Return Nothing
        End Function

        Public Function TryGetGlyphGeometry(glyphId As String) As Geometry Implements IKitGlyphProvider.TryGetGlyphGeometry
            If _glyphOverride IsNot Nothing Then
                Return _glyphOverride.TryGetGlyphGeometry(glyphId)
            End If
            Return Nothing
        End Function

        Public Function HelpExists(surfaceId As String, anchor As String) As Boolean Implements IKitHost.HelpExists
            If _customHelpExists IsNot Nothing Then
                Return _customHelpExists.Invoke(surfaceId, anchor)
            End If
            Return _helpMap IsNot Nothing AndAlso _helpMap.HasTarget(surfaceId, anchor)
        End Function

        Public Sub OpenHelp(surfaceId As String, anchor As String) Implements IKitHost.OpenHelp
            OpenedHelpCalls.Add(surfaceId & If(String.IsNullOrEmpty(anchor), "", "#" & anchor))
            If _customHelpOpen IsNot Nothing Then
                _customHelpOpen.Invoke(surfaceId, anchor)
            End If
        End Sub

        Public Function LoadNavState(contextKey As String) As NavState Implements IKitHost.LoadNavState
            Return Nothing
        End Function
        Public Sub SaveNavState(contextKey As String, state As NavState) Implements IKitHost.SaveNavState
        End Sub
        Public Function LoadListState(contextKey As String, listId As String) As ListState Implements IKitHost.LoadListState
            Return Nothing
        End Function
        Public Sub SaveListState(contextKey As String, listId As String, state As ListState) Implements IKitHost.SaveListState
        End Sub
        Public Function LoadPlacement(placementKey As String) As KitPlacement Implements IKitHost.LoadPlacement
            Return Nothing
        End Function
        Public Sub SavePlacement(placementKey As String, placement As KitPlacement) Implements IKitHost.SavePlacement
        End Sub
        Public Function SearchMatches(query As String, caption As String, hint As String, options As IEnumerable(Of String)) As Boolean Implements IKitHost.SearchMatches
            Return True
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

    Private Sub Require(condition As Boolean, message As String)
        If Not condition Then
            Throw New InvalidOperationException("DefaultsSampleHost check failed: " & message)
        End If
    End Sub

    Private Function NormalizeVersion(raw As String) As String
        If String.IsNullOrWhiteSpace(raw) Then Return ""
        Dim trimmed As String = raw.Trim()
        Dim plusIdx As Integer = trimmed.IndexOf("+"c)
        If plusIdx >= 0 Then trimmed = trimmed.Substring(0, plusIdx)
        Dim parts As String() = trimmed.Split("."c)
        Dim normalized As New List(Of String)(parts.Length)
        For Each p As String In parts
            Dim s As String = p.TrimStart("0"c)
            normalized.Add(If(s.Length > 0, s, "0"))
        Next
        Return String.Join(".", normalized)
    End Function

    Function Main(args As String()) As Integer
        Dim expectVersion As String = ""
        Dim mode As String = "all"
        Dim i As Integer = 0
        While i < args.Length
            If String.Equals(args(i), "--expect-version", StringComparison.OrdinalIgnoreCase) AndAlso i + 1 < args.Length Then
                expectVersion = args(i + 1)
                i += 2
            ElseIf String.Equals(args(i), "--mode", StringComparison.OrdinalIgnoreCase) AndAlso i + 1 < args.Length Then
                mode = args(i + 1).Trim().ToLowerInvariant()
                i += 2
            Else
                Console.Error.WriteLine("Unknown argument: " & args(i))
                Return 2
            End If
        End While

        If mode <> "all" AndAlso mode <> "defaults" AndAlso mode <> "overrides" Then
            Console.Error.WriteLine("Invalid --mode: " & mode)
            Return 2
        End If

        Dim failure As Exception = Nothing
        Dim worker As New Thread(
            Sub()
                Try
                    RunScenario(expectVersion, mode)
                Catch ex As Exception
                    failure = ex
                End Try
            End Sub)
        worker.SetApartmentState(ApartmentState.STA)
        worker.IsBackground = True
        worker.Start()
        If Not worker.Join(TimeSpan.FromSeconds(30)) Then
            Console.Error.WriteLine("UiKit.DefaultsSampleHost: FAIL - STA verification timed out")
            Return 1
        End If
        If failure IsNot Nothing Then
            Console.Error.WriteLine("UiKit.DefaultsSampleHost: FAIL - " & failure.Message)
            Return 1
        End If
        Console.WriteLine("UiKit.DefaultsSampleHost: PASS (" & mode & ")")
        Return 0
    End Function

    Private Sub RunScenario(expectVersion As String, mode As String)
        Dim kitAsm As Assembly = GetType(KitDefaultStrings).Assembly
        Dim loadedVersion As String = KitAboutVersion.FromAssembly(kitAsm)
        Console.WriteLine("Loaded Sza.UiKit: " & loadedVersion & " (" & kitAsm.Location & ")")
        If expectVersion.Length > 0 Then
            Require(String.Equals(NormalizeVersion(loadedVersion), NormalizeVersion(expectVersion), StringComparison.Ordinal),
                    "loaded version '" & loadedVersion & "' != expected '" & expectVersion & "'")
        End If

        If mode = "all" OrElse mode = "defaults" Then
            RunDefaultsMode()
        End If
        If mode = "all" OrElse mode = "overrides" Then
            RunOverridesMode()
        End If
    End Sub

    Private Sub RunDefaultsMode()
        Dim strings As New KitDefaultStrings("en")
        Dim bridge As New KitPaletteBridge(includeAppStyleAliases:=True)
        Dim helpMap As KitHelpMap = KitHelpMap.Parse(SampleHelpMapJson)
        Require(helpMap.IsLoaded AndAlso helpMap.Problems.Count = 0, "Sample help map loaded cleanly")

        Dim host As New DefaultsMinimalHost(strings, bridge, helpMap)

        ' 1. All 13 languages + RTL + runtime switching
        Require(KitLanguages.Codes.Count = 13, "13 shipped languages")
        Dim langEvents As Integer = 0
        AddHandler host.LanguageChanged, Sub(s, e) langEvents += 1
        For Each code As String In KitLanguages.Codes
            strings.LanguageCode = code
            Require(String.Equals(host.LanguageCode, code, StringComparison.Ordinal), "active code " & code)
            Require(Not String.IsNullOrWhiteSpace(strings.Search), "Search in " & code)
            Require(Not String.IsNullOrWhiteSpace(strings.Help), "Help in " & code)
            Require(Not String.IsNullOrWhiteSpace(strings.Close), "Close in " & code)
            Require(Not String.IsNullOrWhiteSpace(strings.RailResizeName), "RailResizeName in " & code)
            Require(Not String.IsNullOrWhiteSpace(strings.DetailsResizeName), "DetailsResizeName in " & code)
            Dim expectRtl As Boolean = (code = "ar" OrElse code = "ur")
            Require(host.IsRightToLeft = expectRtl, "RTL flag for " & code)
        Next
        Require(langEvents >= 12, "LanguageChanged fired on switches")
        strings.LanguageCode = "en"

        ' 2. Palette selection across System/Light/Dark/HighContrast + APP-STYLE aliases
        Dim themeEvents As Integer = 0
        AddHandler host.ThemeChanged, Sub(s, e) themeEvents += 1
        bridge.SetState(KitThemeMode.Dark, systemAppsUseLight:=True, highContrast:=False)
        Require(bridge.CurrentThemeName = "dark" AndAlso host.Palette().IsDark, "dark theme active")
        bridge.SetState(KitThemeMode.Light, systemAppsUseLight:=False, highContrast:=True)
        Require(bridge.CurrentThemeName = "contrast" AndAlso host.IsHighContrast, "high contrast wins over mode")
        bridge.SetState(KitThemeMode.System, systemAppsUseLight:=True, highContrast:=False)
        Require(bridge.CurrentThemeName = "light" AndAlso Not host.Palette().IsDark, "system light active")
        Dim res As ResourceDictionary = bridge.BuildResources()
        Require(res.Contains("Theme.SurfaceWindow") AndAlso res.Contains("selection.fill"), "palette resources + APP-STYLE alias")
        Require(themeEvents >= 3, "ThemeChanged fired across switches")

        ' 3. Embedded glyph pack (zero disk/network lookup)
        Dim catalog As New GlyphCatalog(host)
        For Each glyphId As String In New String() {"nav.menu", "nav.back", "app.info", "app.schedule", "action.search", "content.document", "content.folder"}
            Require(catalog.Exists(glyphId), "embedded glyph " & glyphId)
        Next
        Require(KitGlyphPack.Default.MirrorsInRtl("media.to-start") AndAlso KitGlyphPack.Default.MirrorsInRtl("nav.back"), "RTL mirror flags")
        Require(Not KitGlyphPack.Default.MirrorsInRtl("media.play"), "fixed transport glyph")
        Require(catalog.Find("nonexistent.glyph.id") Is Nothing, "missing glyph returns Nothing")

        ' 4. Help map + F1 / help-button resolution
        Dim controlTarget As KitHelpTarget = helpMap.ResolveFromControls("settings", New String() {"theme.mode"})
        Require(controlTarget IsNot Nothing AndAlso controlTarget.HelpId = "settings-main" AndAlso controlTarget.Anchor = "theme", "control anchor resolved")
        Dim inheritedTarget As KitHelpTarget = helpMap.Resolve("about", Nothing)
        Require(inheritedTarget IsNot Nothing AndAlso inheritedTarget.HelpId = "settings-main" AndAlso inheritedTarget.Anchor = "about", "inherited help resolved")
        Require(helpMap.IsAskDisabled("quiet"), "ask=off honoured")

        Dim rootPanel As New StackPanel()
        Dim helpBtn As New Button()
        Dim openedTargets As New List(Of KitHelpTarget)()
        Dim binding1 As IDisposable = KitHelpBinding.Attach(rootPanel, helpMap, "settings", Sub(t) openedTargets.Add(t), helpBtn)
        Dim binding2 As IDisposable = KitHelpBinding.Attach(rootPanel, helpMap, "about", Sub(t) openedTargets.Add(t), helpBtn)
        helpBtn.RaiseEvent(New RoutedEventArgs(Button.ClickEvent))
        Require(openedTargets.Count = 1 AndAlso openedTargets(0).HelpId = "settings-main" AndAlso openedTargets(0).Anchor = "about", "rebound help button opened once")
        binding1.Dispose()
        binding2.Dispose()

        ' 5. About identity + view layout
        Dim identity As KitProductIdentity = KitProductIdentity.Parse(SampleIdentityJson)
        Require(identity.IsLoaded AndAlso identity.Product = "Minimal Demo Host", "identity loaded")
        Require(identity.FindAboutRendition() IsNot Nothing AndAlso identity.FindAboutRendition().Width.GetValueOrDefault() = 128, "app.about rendition found")

        Dim openedUris As New List(Of Uri)()
        Dim aboutModel As New KitAboutModel With {
            .Identity = identity,
            .Assembly = GetType(Program).Assembly,
            .AuthorName = "Demo Author",
            .AuthorUrl = "https://example.invalid/author",
            .Links = New KitAboutLink() {New KitAboutLink("Website", "https://example.invalid/site")},
            .Credits = New KitAboutCredit() {New KitAboutCredit("Sza.UiKit", "UI Kit", "MIT")},
            .Companions = New KitAboutLink() {New KitAboutLink("Companion Tool")},
            .OpenUrl = Sub(u) openedUris.Add(u)
        }
        Dim kitCatalog As New KitCatalog("defaults-minimal", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)())
        KitApp.Ensure(host, kitCatalog)
        Dim aboutPage As PageNode = KitAboutView.CreatePage(aboutModel)
        Require(aboutPage IsNot Nothing AndAlso aboutPage.Id = "about", "About page node created")

        Dim aboutView As New KitAboutView(aboutModel)
        aboutView.Resources.MergedDictionaries.Add(res)
        aboutView.Resources.MergedDictionaries.Add(MetricResources.Build(host.Metrics()))
        aboutView.Measure(New Size(600.0, 500.0))
        aboutView.Arrange(New Rect(0.0, 0.0, 600.0, 500.0))
        aboutView.UpdateLayout()
        Require(Double.IsFinite(aboutView.DesiredSize.Width) AndAlso aboutView.DesiredSize.Width > 0, "About view width > 0")
        Require(Double.IsFinite(aboutView.DesiredSize.Height) AndAlso aboutView.DesiredSize.Height > 0, "About view height > 0")
        Console.WriteLine("Defaults mode verified: 13 languages, 3 themes, " & CStr(KitGlyphPack.Default.Count) & " glyphs, help map, About view (" &
                          aboutView.DesiredSize.Width.ToString("0.##", CultureInfo.InvariantCulture) & "x" &
                          aboutView.DesiredSize.Height.ToString("0.##", CultureInfo.InvariantCulture) & ")")
    End Sub

    Private Sub RunOverridesMode()
        ' 1. Custom string override wins while non-overridden keys fall back to 13-language defaults
        Dim customDict As New Dictionary(Of String, String)(StringComparer.Ordinal) From {
            {"Search", "Custom Find"}
        }
        Dim strings As New KitDefaultStrings("de", customDict)
        Require(strings.Search = "Custom Find", "custom string override wins")
        Require(strings.Close <> "" AndAlso strings.Close <> "Close", "non-overridden key falls back to German default")

        ' 2. Custom palette role override wins on light/dark, falls back on missing roles, preserves contrast unless scoped
        Dim customAccent As Color = Color.FromRgb(&H12, &H34, &H56)
        Dim customContrastAccent As Color = Color.FromRgb(&HFE, &HDC, &H10)
        Dim globalOverrides As New Dictionary(Of String, Color)(StringComparer.Ordinal) From {
            {"Accent", customAccent}
        }
        Dim contrastScoped As New Dictionary(Of String, IReadOnlyDictionary(Of String, Color))(StringComparer.OrdinalIgnoreCase) From {
            {"contrast", New Dictionary(Of String, Color)(StringComparer.Ordinal) From {{"Accent", customContrastAccent}}}
        }
        Dim customKeyMap As New Dictionary(Of String, String)(StringComparer.Ordinal) From {
            {"Host.BrandAccent", "Accent"}
        }
        Dim bridge As New KitPaletteBridge(keyMap:=customKeyMap, roleOverrides:=globalOverrides, themeRoleOverrides:=contrastScoped)
        bridge.SetState(KitThemeMode.Light, systemAppsUseLight:=True, highContrast:=False)
        Require(bridge.Palette().ColorOf("Accent") = customAccent, "custom light Accent override")
        Require(bridge.Palette().ColorOf("SurfaceWindow") = KitThemes.For("light").ColorOf("SurfaceWindow"), "unoverridden light role fallback")
        Dim lightRes As ResourceDictionary = bridge.BuildResources("light")
        Require(lightRes.Contains("Host.BrandAccent"), "custom key alias emitted")
        bridge.SetState(KitThemeMode.Light, systemAppsUseLight:=True, highContrast:=True)
        Require(bridge.Palette().ColorOf("Accent") = customContrastAccent, "scoped contrast override wins")

        ' 3. Custom glyph provider + OpenAsset override win over embedded KitGlyphPack.Default
        Dim customGeo As Geometry = Geometry.Parse("M 0,0 L 24,24")
        customGeo.Freeze()
        Dim customSvg As String = "<svg viewBox=""0 0 24 24""><path d=""M 2,2 L 22,2 L 22,22 Z"" fill=""currentColor""/></svg>"
        Dim openAssetProvider As Func(Of String, Stream) =
            Function(logicalName)
                If String.Equals(logicalName, "glyphs/nav.menu.svg", StringComparison.Ordinal) Then
                    Return New MemoryStream(New UTF8Encoding(False).GetBytes(customSvg))
                End If
                Return Nothing
            End Function
        Dim customHelpOpened As New List(Of String)()
        Dim host As New DefaultsMinimalHost(
            strings,
            bridge,
            helpMap:=Nothing,
            glyphOverride:=New CustomGlyphOverrideProvider(customGeo),
            openAssetOverride:=openAssetProvider,
            customHelpExists:=Function(s, a) s = "custom-surface",
            customHelpOpen:=Sub(s, a) customHelpOpened.Add(s & If(String.IsNullOrEmpty(a), "", "#" & a)))

        Dim catalog As New GlyphCatalog(host)
        Dim resolvedProviderGeo As Geometry = catalog.Find("app.schedule")
        Require(resolvedProviderGeo IsNot Nothing AndAlso Object.ReferenceEquals(resolvedProviderGeo, customGeo), "IKitGlyphProvider override wins")
        Dim resolvedAssetGeo As Geometry = catalog.Find("nav.menu")
        Dim embeddedMenuGeo As Geometry = KitGlyphPack.Default.TryGetGlyphGeometry("nav.menu")
        Require(resolvedAssetGeo IsNot Nothing AndAlso Not resolvedAssetGeo.Bounds.Equals(embeddedMenuGeo.Bounds), "OpenAsset override wins over embedded")
        Require(catalog.Exists("app.info"), "non-overridden glyph falls back to embedded pack")

        ' 4. Custom host HelpExists/OpenHelp override via KitHelpBinding
        Dim target As KitHelpTarget = KitHelpBinding.ResolveTarget(host, "custom-surface", focused:=Nothing)
        Require(target IsNot Nothing AndAlso target.HelpId = "custom-surface", "custom host help callback resolved")
        Dim panel As New StackPanel()
        Dim btn As New Button()
        Using KitHelpBinding.Attach(panel, host, "custom-surface", btn)
            btn.RaiseEvent(New RoutedEventArgs(Button.ClickEvent))
        End Using
        Require(customHelpOpened.Count = 1 AndAlso customHelpOpened(0) = "custom-surface", "custom host OpenHelp invoked")

        ' 5. Custom About labels + link action override
        Dim linkActionClicks As Integer = 0
        Dim customLabels As New KitAboutLabels With {.About = "Über Custom", .Version = "Build"}
        Dim customAbout As New KitAboutModel With {
            .ProductName = "Custom Branded App",
            .Version = "99.1.2+ignoredmeta",
            .AuthorName = "Custom Org",
            .Labels = customLabels,
            .Links = New KitAboutLink() {
                New KitAboutLink("Docs", "https://example.invalid/docs") With {.OpenAction = Sub() linkActionClicks += 1}
            }
        }
        Require(customAbout.EffectiveVersion() = "99.1.2", "custom About version normalized")
        Dim customView As New KitAboutView(customAbout)
        customView.Resources.MergedDictionaries.Add(lightRes)
        customView.Resources.MergedDictionaries.Add(MetricResources.Build(host.Metrics()))
        customView.Measure(New Size(600.0, 500.0))
        customView.Arrange(New Rect(0.0, 0.0, 600.0, 500.0))
        customView.UpdateLayout()
        Require(customView.DesiredSize.Width > 0 AndAlso customView.DesiredSize.Height > 0, "custom About view rendered")
        Console.WriteLine("Overrides mode verified: custom strings/palette/glyphs/help/About win while missing items fall back to defaults.")
    End Sub

End Module
