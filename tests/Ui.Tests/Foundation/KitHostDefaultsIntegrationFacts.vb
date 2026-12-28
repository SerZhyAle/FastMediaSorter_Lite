Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports System.IO
Imports System.Text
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
Imports Ui.Tests.Fixtures
Imports Xunit

''' <summary>
''' Combined integration facts for FMSWIN-1368: exercises all five W5 Sza.UiKit defaults
''' (13-language KitDefaultStrings, KitPaletteBridge, embedded KitGlyphPack, KitHelpMap/KitHelpBinding,
''' and KitProductIdentity/KitAboutView) together in a single minimal host and with custom host overrides.
''' </summary>
<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class KitHostDefaultsIntegrationFacts

    Private Const CombinedHelpJson As String =
        "{""schemaVersion"":1,""product"":""combined-host"",""index"":""index"",""sourceLocale"":""en""," &
        """surfaces"":[" &
        "{""id"":""settings"",""name"":""Settings"",""form"":""page"",""help"":""settings-main"",""elements"":[{""control"":""theme.mode"",""anchor"":""theme""}]}," &
        "{""id"":""about"",""name"":""About"",""form"":""inherit"",""parent"":""settings"",""anchor"":""about""}," &
        "{""id"":""silent"",""name"":""Silent"",""form"":""page"",""help"":""silent-help"",""ask"":""off""}" &
        "]}"

    Private Const CombinedIdentityJson As String =
        "{""schemaVersion"":1,""product"":""Combined Kit Host"",""generator"":""fmswin-1368""," &
        """renditions"":[{""surface"":""app.about"",""path"":""assets/about.png"",""format"":""png"",""width"":128,""height"":128,""sha256"":""bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb""}]}"

    Private NotInheritable Class AllInstalledParts
        Implements IInstalledParts

        Public ReadOnly Property SetId As String Implements IInstalledParts.SetId
            Get
                Return "combined"
            End Get
        End Property

        Public Function Has(partId As String) As Boolean Implements IInstalledParts.Has
            Return True
        End Function
    End Class

    Private NotInheritable Class CombinedMinimalHost
        Implements IKitHost
        Implements IKitPaletteBridge
        Implements IKitGlyphProvider

        Private ReadOnly _strings As KitDefaultStrings
        Private ReadOnly _bridge As KitPaletteBridge
        Private ReadOnly _helpMap As KitHelpMap
        Private ReadOnly _glyphOverride As Func(Of String, Geometry)
        Private ReadOnly _assetOverride As Func(Of String, Stream)
        Private ReadOnly _helpExistsOverride As Func(Of String, String, Boolean)
        Private ReadOnly _helpOpenOverride As Action(Of String, String)
        Private ReadOnly _parts As IInstalledParts = New AllInstalledParts()

        Public ReadOnly OpenedHelp As New List(Of String)()

        Public Sub New(strings As KitDefaultStrings,
                       bridge As KitPaletteBridge,
                       helpMap As KitHelpMap,
                       Optional glyphOverride As Func(Of String, Geometry) = Nothing,
                       Optional assetOverride As Func(Of String, Stream) = Nothing,
                       Optional helpExistsOverride As Func(Of String, String, Boolean) = Nothing,
                       Optional helpOpenOverride As Action(Of String, String) = Nothing)
            _strings = strings
            _bridge = bridge
            _helpMap = helpMap
            _glyphOverride = glyphOverride
            _assetOverride = assetOverride
            _helpExistsOverride = helpExistsOverride
            _helpOpenOverride = helpOpenOverride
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
            Return If(_assetOverride IsNot Nothing, _assetOverride.Invoke(logicalName), Nothing)
        End Function
        Public Function TryGetGlyphGeometry(glyphId As String) As Geometry Implements IKitGlyphProvider.TryGetGlyphGeometry
            Return If(_glyphOverride IsNot Nothing, _glyphOverride.Invoke(glyphId), Nothing)
        End Function
        Public Function HelpExists(surfaceId As String, anchor As String) As Boolean Implements IKitHost.HelpExists
            If _helpExistsOverride IsNot Nothing Then Return _helpExistsOverride.Invoke(surfaceId, anchor)
            Return _helpMap IsNot Nothing AndAlso _helpMap.HasTarget(surfaceId, anchor)
        End Function
        Public Sub OpenHelp(surfaceId As String, anchor As String) Implements IKitHost.OpenHelp
            OpenedHelp.Add(surfaceId & If(String.IsNullOrEmpty(anchor), "", "#" & anchor))
            If _helpOpenOverride IsNot Nothing Then _helpOpenOverride.Invoke(surfaceId, anchor)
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

    <Fact>
    Public Sub Minimal_host_runs_all_five_defaults_together()
        Sta.Run(
            Sub()
                Dim strings As New KitDefaultStrings("en")
                Dim bridge As New KitPaletteBridge(includeAppStyleAliases:=True)
                Dim helpMap As KitHelpMap = KitHelpMap.Parse(CombinedHelpJson)
                Assert.True(helpMap.IsLoaded)
                Assert.Empty(helpMap.Problems)

                Dim host As New CombinedMinimalHost(strings, bridge, helpMap)

                ' 1. All 13 languages + RTL + live switching
                Assert.Equal(13, KitLanguages.Codes.Count)
                For Each code As String In KitLanguages.Codes
                    strings.LanguageCode = code
                    Assert.Equal(code, host.LanguageCode)
                    Assert.False(String.IsNullOrWhiteSpace(strings.Search))
                    Assert.False(String.IsNullOrWhiteSpace(strings.Close))
                    Assert.False(String.IsNullOrWhiteSpace(strings.RailResizeName))
                    Assert.False(String.IsNullOrWhiteSpace(strings.DetailsResizeName))
                    Assert.Equal(code = "ar" OrElse code = "ur", host.IsRightToLeft)
                Next
                strings.LanguageCode = "en"

                ' 2. Palette bridge across light/dark/high-contrast + APP-STYLE aliases
                bridge.SetState(KitThemeMode.Dark, systemAppsUseLight:=True, highContrast:=False)
                Assert.Equal("dark", bridge.CurrentThemeName)
                Assert.True(host.Palette().IsDark)
                bridge.SetState(KitThemeMode.Light, systemAppsUseLight:=True, highContrast:=True)
                Assert.Equal("contrast", bridge.CurrentThemeName)
                Assert.True(host.IsHighContrast)
                bridge.SetState(KitThemeMode.System, systemAppsUseLight:=True, highContrast:=False)
                Dim themeDict As ResourceDictionary = bridge.BuildResources()
                Assert.True(themeDict.Contains("Theme.SurfaceWindow"))
                Assert.True(themeDict.Contains("selection.fill"))

                ' 3. Embedded glyph pack (zero disk/network lookup)
                Dim glyphs As New GlyphCatalog(host)
                Assert.True(glyphs.Exists("nav.menu"))
                Assert.True(glyphs.Exists("app.schedule"))
                Assert.True(glyphs.Exists("app.info"))
                Assert.True(KitGlyphPack.Default.MirrorsInRtl("media.to-start"))
                Assert.False(KitGlyphPack.Default.MirrorsInRtl("media.play"))
                Assert.Null(glyphs.Find("missing.glyph.key"))

                ' 4. Help map + F1/button binding
                Dim opened As New List(Of KitHelpTarget)()
                Dim root As New StackPanel()
                Dim helpBtn As New Button()
                Using KitHelpBinding.Attach(root, helpMap, "about", Sub(t) opened.Add(t), helpBtn)
                    helpBtn.RaiseEvent(New RoutedEventArgs(Button.ClickEvent))
                End Using
                Assert.Single(opened)
                Assert.Equal("settings-main", opened(0).HelpId)
                Assert.Equal("about", opened(0).Anchor)
                Assert.True(helpMap.IsAskDisabled("silent"))

                ' 5. About identity + view rendering
                Dim identity As KitProductIdentity = KitProductIdentity.Parse(CombinedIdentityJson)
                Assert.True(identity.IsLoaded)
                Assert.Equal("Combined Kit Host", identity.Product)
                Assert.NotNull(identity.FindAboutRendition())

                Dim model As New KitAboutModel With {
                    .Identity = identity,
                    .Version = "26.1227.1748+buildmeta",
                    .AuthorName = "Test Author",
                    .Links = New KitAboutLink() {New KitAboutLink("Docs", "https://example.invalid/docs")}
                }
                Assert.Equal("26.1227.1748", model.EffectiveVersion())
                Dim view As New KitAboutView(model)
                view.Resources.MergedDictionaries.Add(themeDict)
                view.Resources.MergedDictionaries.Add(MetricResources.Build(host.Metrics()))
                view.Measure(New Size(600.0, 500.0))
                view.Arrange(New Rect(0.0, 0.0, 600.0, 500.0))
                view.UpdateLayout()
                Assert.True(view.DesiredSize.Width > 0 AndAlso view.DesiredSize.Height > 0)
            End Sub)
    End Sub

    <Fact>
    Public Sub Custom_overrides_win_over_all_five_defaults_with_clean_fallback()
        Sta.Run(
            Sub()
                Dim customStrings As New KitDefaultStrings(
                    "uk",
                    New Dictionary(Of String, String)(StringComparer.Ordinal) From {{"Help", "Довідка (Custom)"}})
                Assert.Equal("Довідка (Custom)", customStrings.Help)
                Assert.False(String.IsNullOrWhiteSpace(customStrings.Search))
                Assert.NotEqual("Search", customStrings.Search)

                Dim overrideAccent As Color = Color.FromRgb(&H11, &H66, &HAA)
                Dim bridge As New KitPaletteBridge(
                    keyMap:=New Dictionary(Of String, String)(StringComparer.Ordinal) From {{"Custom.Accent", "Accent"}},
                    roleOverrides:=New Dictionary(Of String, Color)(StringComparer.Ordinal) From {{"Accent", overrideAccent}})
                bridge.SetState(KitThemeMode.Light, systemAppsUseLight:=True, highContrast:=False)
                Assert.Equal(overrideAccent, bridge.Palette().ColorOf("Accent"))
                Assert.Equal(KitThemes.For("light").ColorOf("SurfaceWindow"), bridge.Palette().ColorOf("SurfaceWindow"))
                Assert.True(bridge.BuildResources().Contains("Custom.Accent"))

                Dim customGeo As Geometry = Geometry.Parse("M 1,1 L 23,23")
                customGeo.Freeze()
                Dim customSvg As String = "<svg viewBox=""0 0 24 24""><path d=""M 2,2 L 22,2 L 12,22 Z"" fill=""currentColor""/></svg>"
                Dim host As New CombinedMinimalHost(
                    customStrings,
                    bridge,
                    helpMap:=Nothing,
                    glyphOverride:=Function(id) If(id = "app.schedule", customGeo, Nothing),
                    assetOverride:=Function(name) If(name = "glyphs/nav.menu.svg", New MemoryStream(New UTF8Encoding(False).GetBytes(customSvg)), Nothing),
                    helpExistsOverride:=Function(s, a) s = "custom-topic")

                Dim glyphs As New GlyphCatalog(host)
                Assert.Same(customGeo, glyphs.Find("app.schedule"))
                Dim assetGeo As Geometry = glyphs.Find("nav.menu")
                Assert.NotNull(assetGeo)
                Assert.NotEqual(KitGlyphPack.Default.TryGetGlyphGeometry("nav.menu").Bounds, assetGeo.Bounds)
                Assert.True(glyphs.Exists("app.info"))

                Dim panel As New StackPanel()
                Dim helpBtn As New Button()
                Using KitHelpBinding.Attach(panel, host, "custom-topic", helpBtn)
                    helpBtn.RaiseEvent(New RoutedEventArgs(Button.ClickEvent))
                End Using
                Assert.Equal(New String() {"custom-topic"}, host.OpenedHelp)

                Dim customModel As New KitAboutModel With {
                    .ProductName = "Override App",
                    .Version = "1.2.3+meta",
                    .Labels = New KitAboutLabels With {.About = "Custom About", .Version = "Rev"}
                }
                Dim page As PageNode = KitAboutView.CreatePage(customModel)
                Assert.Equal("Custom About", page.Caption)
            End Sub)
    End Sub

End Class
