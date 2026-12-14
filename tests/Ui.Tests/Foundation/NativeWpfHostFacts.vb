Option Strict On

Imports System.Globalization
Imports System.IO
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Media
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell
Imports Sza.UiKit.Theme
Imports Ui.Tests.Fixtures
Imports Ui.Tests.ShellTests
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class NativeWpfHostFacts

    <Fact>
    Public Sub ApplyBaseDictionaries_and_LiveSwitch_preserve_host_merged_dictionaries()
        Sta.Run(
            Sub()
                KitApp.CloseAll()
                Dim app As Application = Application.Current
                If app Is Nothing Then
                    app = New Application With {.ShutdownMode = ShutdownMode.OnExplicitShutdown}
                End If

                Dim locDict As New ResourceDictionary()
                locDict("Host.Title") = "StreamsPlayer"
                Dim glyphsDict As New ResourceDictionary()
                glyphsDict("Host.GlyphMarker") = "precompiled"
                Dim stylesDict As New ResourceDictionary()
                stylesDict("Host.StyleMarker") = "app-styles"

                app.Resources.MergedDictionaries.Clear()
                app.Resources.MergedDictionaries.Add(locDict)
                app.Resources.MergedDictionaries.Add(glyphsDict)
                app.Resources.MergedDictionaries.Add(stylesDict)

                Dim host As New ShellFixtureHost(dark:=True, factor:=1.0)
                KitApp.EnsureForTest(host, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))

                Assert.True(app.Resources.MergedDictionaries.Count >= 6)
                Assert.Same(locDict, app.Resources.MergedDictionaries(0))
                Assert.Same(glyphsDict, app.Resources.MergedDictionaries(1))
                Assert.Same(stylesDict, app.Resources.MergedDictionaries(2))
                Assert.Equal("StreamsPlayer", CStr(app.TryFindResource("Host.Title")))

                Dim countAfterEnsure As Integer = app.Resources.MergedDictionaries.Count

                host.SetPalette(New KitPalette(False, False, HostTypeFacts.LightBaseColors()))
                host.RaiseThemeChanged()
                Sta.PumpDispatcher()

                host.SetMetrics(KitMetrics.ForProfile(KitProfile.Touch, 1.25, 1.5))
                host.RaiseScaleChanged()
                Sta.PumpDispatcher()

                Assert.Equal(countAfterEnsure, app.Resources.MergedDictionaries.Count)
                Assert.Same(locDict, app.Resources.MergedDictionaries(0))
                Assert.Same(glyphsDict, app.Resources.MergedDictionaries(1))
                Assert.Same(stylesDict, app.Resources.MergedDictionaries(2))
                Assert.Equal(host.Palette().ColorOf("SurfaceWindow"),
                             DirectCast(app.Resources("Theme.SurfaceWindow"), SolidColorBrush).Color)
                Assert.Equal(60.0, CDbl(app.Resources("Metric.TargetMin")))
            End Sub)
    End Sub

    <Fact>
    Public Sub KitMetrics_Touch_profile_and_independent_TextScaleFactor()
        Dim touch As KitMetrics = KitMetrics.ForProfile(KitProfile.Touch, 1.0)
        Assert.Equal(48.0, touch.ControlHeight)
        Assert.Equal(48.0, touch.RowHeight)
        Assert.Equal(48.0, touch.EditorRowHeight)
        Assert.Equal(48.0, touch.GroupHeaderHeight)
        Assert.Equal(48.0, touch.HeadHeight)
        Assert.Equal(48.0, touch.TargetMin)
        Assert.Equal(20.0, touch.Glyph)
        Assert.Equal(24.0, touch.HeaderGlyph)
        Assert.Equal(20.0, touch.CheckSize)
        Assert.Equal(12.0, touch.ButtonPadX)
        Assert.Equal(4.0, touch.Radius)
        Assert.Equal(720.0, touch.DrawerBreakpoint)

        Dim scaled As KitMetrics = KitMetrics.ForProfile(KitProfile.Ordinary, 1.0, 1.4)
        Assert.Equal(1.4, scaled.TextScaleFactor)
        Assert.Equal(16.8, scaled.Text, 5)
        Assert.Equal(1.2, KitMetrics.GlyphScaleFor(1.4), 5)
        Assert.Equal(19.2, scaled.Glyph, 5)

        Dim capped As KitMetrics = KitMetrics.ForProfile(KitProfile.Touch, 1.0, 2.25)
        Assert.Equal(27.0, capped.Text, 5)
        Assert.Equal(1.5, KitMetrics.GlyphScaleFor(2.25), 5)
        Assert.Equal(30.0, capped.Glyph, 5)
        Assert.Equal(36.0, capped.HeaderGlyph, 5)
    End Sub

    <Fact>
    Public Sub ShellView_narrow_width_switches_to_collapsible_drawer_and_restores_wide()
        Sta.Run(
            Sub()
                KitApp.CloseAll()
                Dim host As New ShellFixtureHost(dark:=True, factor:=1.0)
                PageHost.RegisterBody(GetType(SettingsPage), Function(p, c, s, h) New StubPageBody(p, c))

                Dim p1 As New PageNode("p1", "Page 1", "app.settings") With {.Content = Function() New SettingsPage()}
                Dim p2 As New PageNode("p2", "Page 2", "app.info") With {.Content = Function() New SettingsPage()}
                Dim spec As New WindowSpec("drawer-win", Function() "Drawer",
                    Function() New NavTree With {.Sections = New NavSection() {New NavSection("s", "S") With {.Entries = New NavEntry() {p1, p2}}}})

                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Dim w As New KitWindow(spec, host)
                w.View.ApplyTemplate()
                w.View.Measure(New Size(600.0, 600.0))
                w.View.Arrange(New Rect(0.0, 0.0, 600.0, 600.0))
                w.View.UpdateLayout()

                Dim toggleBtn = TryCast(w.View.Template.FindName("PART_DrawerToggle", w.View), Button)
                Dim treePane = TryCast(w.View.Template.FindName("PART_TreePane", w.View), Border)
                Dim backdrop = TryCast(w.View.Template.FindName("PART_DrawerBackdrop", w.View), Border)
                Assert.NotNull(toggleBtn)
                Assert.NotNull(treePane)
                Assert.NotNull(backdrop)

                Assert.True(w.IsNarrowMode)
                Assert.False(w.IsDrawerOpen)
                Assert.Equal(Visibility.Visible, toggleBtn.Visibility)
                Assert.Equal(Visibility.Collapsed, treePane.Visibility)
                Assert.Equal(Visibility.Collapsed, backdrop.Visibility)

                w.IsDrawerOpen = True
                w.View.UpdateLayout()
                Assert.True(w.IsDrawerOpen)
                Assert.Equal(Visibility.Visible, treePane.Visibility)
                Assert.Equal(Visibility.Visible, backdrop.Visibility)

                Dim secondRow = w.Rail.Rows.First(Function(r) r.Id = "p2")
                w.Rail.Activate(secondRow)
                w.View.UpdateLayout()
                Assert.False(w.IsDrawerOpen)
                Assert.Equal(Visibility.Collapsed, treePane.Visibility)

                w.View.Measure(New Size(800.0, 600.0))
                w.View.Arrange(New Rect(0.0, 0.0, 800.0, 600.0))
                w.View.UpdateLayout()
                Assert.False(w.IsNarrowMode)
                Assert.False(w.IsDrawerOpen)
                Assert.Equal(Visibility.Collapsed, toggleBtn.Visibility)
                Assert.Equal(Visibility.Visible, treePane.Visibility)
            End Sub)
    End Sub

    <Fact>
    Public Sub KitPalette_is_neutral_and_ThemeResources_bridges_native_keys()
        For Each removed As String In {"PhotoSurround", "CropFrameInk", "CropShade", "CropOutlineLight", "CropOutlineDark"}
            Assert.DoesNotContain(removed, KitPalette.DerivedRoles)
        Next

        Dim appColors As New Dictionary(Of String, Color)(StringComparer.Ordinal) From {
            {"surface.window", Color.FromRgb(&H1E, &H1E, &H1E)},
            {"surface.raised", Color.FromRgb(&H28, &H28, &H28)},
            {"surface.sunken", Color.FromRgb(&H14, &H14, &H14)},
            {"surface.selected", Color.FromRgb(&H25, &H42, &H62)},
            {"control", Color.FromRgb(&H34, &H34, &H34)},
            {"control.hover", Color.FromRgb(&H42, &H42, &H42)},
            {"control.pressed", Color.FromRgb(&H50, &H50, &H50)},
            {"border", Color.FromRgb(&H58, &H58, &H58)},
            {"text.primary", Color.FromRgb(&HF2, &HF2, &HF2)},
            {"text.muted", Color.FromRgb(&HAA, &HAA, &HAA)},
            {"text.disabled", Color.FromRgb(&H88, &H88, &H88)},
            {"accent", Color.FromRgb(&H0, &H67, &HC0)},
            {"accent.ink", Color.FromRgb(&HFF, &HFF, &HFF)},
            {"link", Color.FromRgb(&H7D, &HB9, &HFA)},
            {"info", Color.FromRgb(&H6E, &HAF, &HEB)},
            {"success", Color.FromRgb(&H6C, &HCB, &H76)},
            {"warning", Color.FromRgb(&HF0, &HB2, &H52)},
            {"danger", Color.FromRgb(&HFF, &H8C, &H82)}
        }
        Dim palette As KitPalette = KitPalette.FromAppStyle(True, False, appColors)
        Assert.Equal(Color.FromRgb(&H1E, &H1E, &H1E), palette.ColorOf("SurfaceWindow"))

        Dim bridge As New TestBridge()
        Dim dict As ResourceDictionary = ThemeResources.Build(palette, bridge)
        Assert.Same(dict("Theme.SurfaceWindow"), dict("WindowBackground"))
        Assert.Same(dict("Theme.SurfaceRaised"), dict("SurfaceBrush"))
        Assert.Same(dict("Theme.TextPrimary"), dict("TextBrush"))
        Assert.Equal("extra-ok", CStr(dict("CustomHostKey")))
    End Sub

    <Fact>
    Public Sub GlyphCatalog_uses_precompiled_provider_before_svg_and_has_no_exchange_mark_hardcoding()
        Dim precompiled As New RectangleGeometry(New Rect(0, 0, 20, 20))
        Dim recordingHost As New RecordingGlyphHost(precompiled)
        Dim catalog As New GlyphCatalog(recordingHost)

        Dim resolved As Geometry = catalog.Find("custom.precompiled")
        Assert.NotNull(resolved)
        Assert.True(resolved.IsFrozen)
        Assert.Empty(recordingHost.RequestedAssets)

        Assert.Null(catalog.Find("exchange-mark"))
        Assert.Single(recordingHost.RequestedAssets)
        Assert.Equal("glyphs/exchange-mark.svg", recordingHost.RequestedAssets(0))

        Dim directCatalog As New GlyphCatalog(recordingHost,
            Function(id) If(String.Equals(id, "via.delegate", StringComparison.Ordinal), precompiled, Nothing))
        Dim viaDelegate As Geometry = directCatalog.Find("via.delegate")
        Assert.NotNull(viaDelegate)
        Assert.True(viaDelegate.IsFrozen)
    End Sub

    Private NotInheritable Class TestBridge
        Implements IKitPaletteBridge

        Public Function PaletteKeyMap() As IReadOnlyDictionary(Of String, String) Implements IKitPaletteBridge.PaletteKeyMap
            Return New Dictionary(Of String, String)(StringComparer.Ordinal) From {
                {"WindowBackground", "SurfaceWindow"},
                {"SurfaceBrush", "SurfaceRaised"},
                {"TextBrush", "TextPrimary"}
            }
        End Function

        Public Sub PopulateExtraResources(palette As KitPalette, target As ResourceDictionary) Implements IKitPaletteBridge.PopulateExtraResources
            target("CustomHostKey") = "extra-ok"
        End Sub
    End Class

    Private NotInheritable Class RecordingGlyphHost
        Implements IKitHost
        Implements IKitGlyphProvider

        Private ReadOnly _precompiled As Geometry
        Public ReadOnly Property RequestedAssets As New List(Of String)()

        Public Sub New(precompiled As Geometry)
            _precompiled = precompiled
        End Sub

        Public Function TryGetGlyphGeometry(glyphId As String) As Geometry Implements IKitGlyphProvider.TryGetGlyphGeometry
            If String.Equals(glyphId, "custom.precompiled", StringComparison.Ordinal) Then Return _precompiled
            Return Nothing
        End Function

        Public Function OpenAsset(logicalName As String) As Stream Implements IKitHost.OpenAsset
            RequestedAssets.Add(logicalName)
            Return Nothing
        End Function

        Public ReadOnly Property Strings As IKitStrings Implements IKitHost.Strings
            Get
                Return Nothing
            End Get
        End Property
        Public ReadOnly Property LanguageCode As String Implements IKitHost.LanguageCode
            Get
                Return "en"
            End Get
        End Property
        Public ReadOnly Property UiCulture As CultureInfo Implements IKitHost.UiCulture
            Get
                Return CultureInfo.InvariantCulture
            End Get
        End Property
        Public ReadOnly Property IsRightToLeft As Boolean Implements IKitHost.IsRightToLeft
            Get
                Return False
            End Get
        End Property
        Public ReadOnly Property FontFamilyName As String Implements IKitHost.FontFamilyName
            Get
                Return "Segoe UI"
            End Get
        End Property
        Public Event LanguageChanged As EventHandler Implements IKitHost.LanguageChanged
        Public Function Palette() As KitPalette Implements IKitHost.Palette
            Return KitThemes.For("dark")
        End Function
        Public ReadOnly Property IsHighContrast As Boolean Implements IKitHost.IsHighContrast
            Get
                Return False
            End Get
        End Property
        Public Event ThemeChanged As EventHandler Implements IKitHost.ThemeChanged
        Public Function Metrics() As KitMetrics Implements IKitHost.Metrics
            Return KitMetrics.ForProfile(KitProfile.Touch, 1.0)
        End Function
        Public ReadOnly Property Profile As KitProfile Implements IKitHost.Profile
            Get
                Return KitProfile.Touch
            End Get
        End Property
        Public Event ScaleChanged As EventHandler Implements IKitHost.ScaleChanged
        Public Event PartsChanged As EventHandler Implements IKitHost.PartsChanged
        Public ReadOnly Property Parts As IInstalledParts Implements IKitHost.Parts
            Get
                Return Nothing
            End Get
        End Property
        Public Function HelpExists(surfaceId As String, anchor As String) As Boolean Implements IKitHost.HelpExists
            Return False
        End Function
        Public Sub OpenHelp(surfaceId As String, anchor As String) Implements IKitHost.OpenHelp
        End Sub
        Public Function LoadNavState(contextKey As String) As NavState Implements IKitHost.LoadNavState
            Return New NavState()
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
    End Class

End Class
