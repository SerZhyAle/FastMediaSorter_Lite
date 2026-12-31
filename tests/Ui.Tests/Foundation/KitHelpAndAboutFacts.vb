Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports System.IO
Imports System.Reflection
Imports System.Text
Imports System.Threading
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports System.Windows.Input
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports Sza.UiKit.About
Imports Sza.UiKit.Help
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows
Imports Sza.UiKit.Shell
Imports Sza.UiKit.Theme
Imports Xunit

''' <summary>
''' Targeted unit and STA facts for FMSWIN-1367: KitHelpMap (union schema, safe degradation,
''' validation, inheritance, anchors), KitHelpBinding (F1/button parity, host callbacks, rebind
''' single-open, dynamic surfaces, ask="off"), KitProductIdentity, KitAboutVersion, and KitAboutView
''' (two distinct product fixtures, optional fields, keyboard traversal, RTL, host overrides, themes).
''' </summary>
<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class KitHelpAndAboutFacts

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

    Private Shared Function MakeSwatchLogo(r As Byte, g As Byte, b As Byte) As ImageSource
        Dim pixels As Byte() = {b, g, r, 255}
        Dim bmp As BitmapSource = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, Nothing, pixels, 4)
        bmp.Freeze()
        Return bmp
    End Function

    Private Shared Sub EnsureResources(target As FrameworkElement, mode As KitThemeMode, rtl As Boolean,
                                       Optional highContrast As Boolean = False)
        Dim bridge As New KitPaletteBridge()
        bridge.SetState(mode, systemAppsUseLight:=(mode <> KitThemeMode.Dark), highContrast:=highContrast)
        Dim host As New MinimalTestHost(bridge, rtl)
        target.Resources.MergedDictionaries.Clear()
        KitApp.MergeBaseDictionaries(target.Resources, host)
        target.FlowDirection = If(rtl, FlowDirection.RightToLeft, FlowDirection.LeftToRight)
    End Sub

    Private Shared Function Descendants(root As DependencyObject) As List(Of DependencyObject)
        Dim result As New List(Of DependencyObject)()
        CollectDescendants(root, result)
        Return result
    End Function

    Private Shared Sub CollectDescendants(node As DependencyObject, acc As List(Of DependencyObject))
        If node Is Nothing Then Return
        acc.Add(node)
        If TypeOf node Is Visual OrElse TypeOf node Is Media3D.Visual3D Then
            Dim count As Integer = VisualTreeHelper.GetChildrenCount(node)
            If count > 0 Then
                For i As Integer = 0 To count - 1
                    CollectDescendants(VisualTreeHelper.GetChild(node, i), acc)
                Next
                Return
            End If
        End If
        For Each child As Object In LogicalTreeHelper.GetChildren(node)
            Dim dep As DependencyObject = TryCast(child, DependencyObject)
            If dep IsNot Nothing Then CollectDescendants(dep, acc)
        Next
    End Sub

    Private Shared Function FindByAutomationId(Of T As FrameworkElement)(root As DependencyObject, automationId As String) As T
        For Each node As DependencyObject In Descendants(root)
            Dim el As T = TryCast(node, T)
            If el IsNot Nothing AndAlso String.Equals(AutomationProperties.GetAutomationId(el), automationId, StringComparison.Ordinal) Then
                Return el
            End If
        Next
        Return Nothing
    End Function

    Private Shared Function RaiseF1(target As UIElement, source As UIElement) As KeyEventArgs
        Dim existing As PresentationSource = PresentationSource.FromVisual(target)
        Dim owned As System.Windows.Interop.HwndSource = Nothing
        Try
            Sta.SetKeysDown()
            Dim src As PresentationSource = existing
            If src Is Nothing Then
                owned = New System.Windows.Interop.HwndSource(New System.Windows.Interop.HwndSourceParameters("fms1367-test") With {
                    .Width = 400,
                    .Height = 300
                })
                src = owned
            End If
            Dim args As New KeyEventArgs(Keyboard.PrimaryDevice, src, 0, Key.F1) With {
                .RoutedEvent = UIElement.PreviewKeyDownEvent
            }
            source.RaiseEvent(args)
            Return args
        Finally
            If owned IsNot Nothing Then owned.Dispose()
        End Try
    End Function

    Private NotInheritable Class MinimalTestHost
        Implements IKitHost
        Implements IKitPaletteBridge

        Private ReadOnly _bridge As KitPaletteBridge
        Private ReadOnly _strings As IKitStrings
        Private ReadOnly _rtl As Boolean

        Public ReadOnly Property Existing As New HashSet(Of String)(StringComparer.Ordinal)
        Public ReadOnly Property Opened As New List(Of Tuple(Of String, String))()

        Public Sub New(Optional bridge As KitPaletteBridge = Nothing, Optional rtl As Boolean = False)
            _bridge = If(bridge, New KitPaletteBridge())
            _rtl = rtl
            _strings = New KitDefaultStrings(If(rtl, "ar", "en"))
        End Sub

        Public Sub AddHelp(surfaceId As String, Optional anchor As String = Nothing)
            Existing.Add(surfaceId & "|" & If(anchor, ""))
        End Sub

        Public Function HelpExists(surfaceId As String, anchor As String) As Boolean Implements IKitHost.HelpExists
            Return Existing.Contains(surfaceId & "|" & If(anchor, ""))
        End Function

        Public Sub OpenHelp(surfaceId As String, anchor As String) Implements IKitHost.OpenHelp
            Opened.Add(Tuple.Create(surfaceId, anchor))
        End Sub

        Public ReadOnly Property Strings As IKitStrings Implements IKitHost.Strings
            Get
                Return _strings
            End Get
        End Property

        Public ReadOnly Property LanguageCode As String Implements IKitHost.LanguageCode
            Get
                Return If(_rtl, "ar", "en")
            End Get
        End Property

        Public ReadOnly Property UiCulture As CultureInfo Implements IKitHost.UiCulture
            Get
                Return CultureInfo.GetCultureInfo(If(_rtl, "ar", "en"))
            End Get
        End Property

        Public ReadOnly Property IsRightToLeft As Boolean Implements IKitHost.IsRightToLeft
            Get
                Return _rtl
            End Get
        End Property

        Public ReadOnly Property FontFamilyName As String Implements IKitHost.FontFamilyName
            Get
                Return Nothing
            End Get
        End Property

        Public Event LanguageChanged As EventHandler Implements IKitHost.LanguageChanged
        Public Event ThemeChanged As EventHandler Implements IKitHost.ThemeChanged
        Public Event ScaleChanged As EventHandler Implements IKitHost.ScaleChanged
        Public Event PartsChanged As EventHandler Implements IKitHost.PartsChanged

        Public Function Palette() As KitPalette Implements IKitHost.Palette
            Return _bridge.Palette()
        End Function

        Public ReadOnly Property IsHighContrast As Boolean Implements IKitHost.IsHighContrast
            Get
                Return _bridge.IsHighContrast
            End Get
        End Property

        Public Function Metrics() As KitMetrics Implements IKitHost.Metrics
            Return KitMetrics.ForProfile(KitProfile.Ordinary, 1.0)
        End Function

        Public ReadOnly Property Profile As KitProfile Implements IKitHost.Profile
            Get
                Return KitProfile.Ordinary
            End Get
        End Property

        Public ReadOnly Property Parts As IInstalledParts Implements IKitHost.Parts
            Get
                Return Nothing
            End Get
        End Property

        Public Function OpenAsset(logicalName As String) As Stream Implements IKitHost.OpenAsset
            Return Nothing
        End Function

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
            Return New KitPlacement() With {.IsEmpty = True}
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

    Private Const UnionHelpMapJson As String = "{
        // Comment allowed per StreamsPlayer HelpMap.cs
        ""schemaVersion"": 1,
        ""product"": ""SampleUnion"",
        ""index"": ""home"",
        ""sourceLocale"": ""en"",
        ""extraFutureField"": true,
        ""surfaces"": [
            {
                ""id"": ""main"",
                ""name"": ""Main"",
                ""type"": ""Sample.MainForm"",
                ""class"": ""MainWindow"",
                ""form"": ""page"",
                ""help"": ""main-help"",
                ""slice"": ""S1"",
                ""elements"": [
                    { ""control"": ""btn_play"", ""anchor"": ""playback"" },
                    { ""control"": ""check.internet"", ""anchor"": ""internet-check"" }
                ]
            },
            {
                ""id"": ""settings"",
                ""name"": ""Settings"",
                ""window"": ""settings"",
                ""form"": ""both"",
                ""help"": ""settings"",
                ""pages"": [
                    { ""id"": ""settings.audio"", ""name"": ""Audio"", ""nameKey"": ""PageAudio"", ""anchor"": ""audio"" },
                    { ""id"": ""settings.about"", ""name"": ""About"", ""anchor"": ""about"" }
                ],
                ""elements"": [
                    { ""control"": ""volume_slider"", ""anchor"": ""volume"" }
                ]
            },
            {
                ""id"": ""rename"",
                ""name"": ""Rename"",
                ""form"": ""inherit"",
                ""parent"": ""main"",
                ""anchor"": ""rename-step"",
                ""reason"": ""Explained on the main page.""
            },
            {
                ""id"": ""preview"",
                ""name"": ""Preview"",
                ""form"": ""inherit"",
                ""parent"": ""main"",
                ""ask"": ""off"",
                ""reason"": ""Full-screen surface takes no help chrome.""
            },
            {
                ""id"": ""confirm"",
                ""name"": ""Confirm"",
                ""form"": ""none"",
                ""reason"": ""Self-explanatory dialog.""
            }
        ]
    }"

    <Fact>
    Public Sub HelpMap_supports_union_schema_inherit_pages_elements_and_validation()
        Dim map As KitHelpMap = KitHelpMap.Parse(UnionHelpMapJson)
        Assert.True(map.IsLoaded)
        Assert.Empty(map.Validate())
        Assert.Equal("SampleUnion", map.Product)
        Assert.Equal("home", map.Index)
        Assert.Equal("main", map.FindByType("Sample.MainForm")?.Id)
        Assert.Equal("main", map.FindByClass("MainWindow")?.Id)
        Assert.Equal("settings", map.FindByWindow("settings")?.Id)

        Assert.True(map.HasTarget("main"))
        Assert.True(map.HasTarget("main", "playback"))
        Assert.True(map.HasTarget("main", "btn_play"))
        Assert.False(map.HasTarget("main", "missing_anchor"))
        Assert.Equal(New KitHelpTarget("main", "main-help", "playback"), map.Resolve("main", "btn_play"))
        Assert.Equal(New KitHelpTarget("main", "main-help", "internet-check"), map.Resolve("main", "check.internet"))
        Assert.Equal(New KitHelpTarget("main", "main-help", Nothing), map.Resolve("main", "unmapped_control"))

        Assert.True(map.HasTarget("settings.audio"))
        Assert.True(map.HasTarget("settings.audio", "volume"))
        Assert.Equal(New KitHelpTarget("settings.audio", "settings", "audio"), map.Resolve("settings.audio"))
        Assert.Equal(New KitHelpTarget("settings.audio", "settings", "volume"), map.Resolve("settings.audio", "volume_slider"))
        Assert.Equal(New KitHelpTarget("settings.audio", "settings", "audio"), map.Resolve("settings.audio", "bad anchor!"))

        Assert.Equal(New KitHelpTarget("rename", "main-help", "rename-step"), map.Resolve("rename"))
        Assert.True(map.IsAskDisabled("preview"))
        Assert.Null(map.Resolve("confirm"))
        Assert.False(map.HasTarget("confirm"))
        Assert.Null(map.Resolve("does-not-exist"))

        Dim brokenJson As String = "{
            ""schemaVersion"": 1,
            ""surfaces"": [
                { ""id"": ""dup"", ""form"": ""page"", ""help"": ""h1"" },
                { ""id"": ""dup"", ""form"": ""page"", ""help"": ""h2"" },
                { ""id"": ""badForm"", ""form"": ""bogus"" },
                { ""id"": ""noHelp"", ""form"": ""page"" },
                { ""id"": ""noReason"", ""form"": ""none"" },
                { ""id"": ""cycA"", ""form"": ""inherit"", ""parent"": ""cycB"", ""reason"": ""r"" },
                { ""id"": ""cycB"", ""form"": ""inherit"", ""parent"": ""cycA"", ""reason"": ""r"" },
                { ""id"": ""missingParent"", ""form"": ""inherit"", ""parent"": ""ghost"", ""reason"": ""r"" },
                { ""id"": ""elemOnNone"", ""form"": ""none"", ""reason"": ""r"", ""elements"": [{ ""control"": ""x"", ""anchor"": ""y"" }] }
            ]
        }"
        Dim broken As KitHelpMap = KitHelpMap.Parse(brokenJson)
        Assert.True(broken.IsLoaded)
        Assert.Null(broken.Resolve("cycA"))
        Assert.Null(broken.Resolve("badForm"))
        Dim problems As IReadOnlyList(Of String) = broken.Validate()
        Assert.Contains(problems, Function(p) p.Contains("more than once"))
        Assert.Contains(problems, Function(p) p.Contains("unknown form"))
        Assert.Contains(problems, Function(p) p.Contains("no help id"))
        Assert.Contains(problems, Function(p) p.Contains("no reason"))
        Assert.Contains(problems, Function(p) p.Contains("cycle"))
        Assert.Contains(problems, Function(p) p.Contains("does not exist"))
        Assert.Contains(problems, Function(p) p.Contains("should not declare elements"))

        ' Verify repository's real help-map.json parses cleanly without modifying it.
        Dim realMapPath As String = Path.Combine(FindRepoRoot(), "help-map.json")
        Dim realMap As KitHelpMap = KitHelpMap.LoadFromFile(realMapPath)
        Assert.True(realMap.IsLoaded)
        Assert.True(realMap.Surfaces.Count > 0)
        Assert.True(realMap.HasTarget("settings.about"))
    End Sub

    <Fact>
    Public Sub Missing_or_malformed_help_maps_degrade_safely()
        Dim cases As KitHelpMap() = {
            KitHelpMap.Parse(Nothing),
            KitHelpMap.Parse(""),
            KitHelpMap.Parse("   "),
            KitHelpMap.Parse("{not json"),
            KitHelpMap.Parse("[1,2,3]"),
            KitHelpMap.Parse("{""schemaVersion"":2,""surfaces"":[]}"),
            KitHelpMap.Parse("{""schemaVersion"":0,""surfaces"":[]}"),
            KitHelpMap.LoadFromStream(Nothing),
            KitHelpMap.LoadFromFile(Path.Combine(Path.GetTempPath(), "fms1367-nonexistent-" & Guid.NewGuid().ToString("N") & ".json")),
            KitHelpMap.LoadFromResource(GetType(KitHelpMap).Assembly, "missing-help-map.json")
        }

        For Each map As KitHelpMap In cases
            Assert.False(map.IsLoaded)
            Assert.NotEmpty(map.Problems)
            Assert.Empty(map.Surfaces)
            Assert.False(map.HasTarget("main"))
            Assert.Null(map.Resolve("main"))
        Next

        ' Non-object surface entries inside a valid v1 map are skipped safely.
        Dim partialMap As KitHelpMap = KitHelpMap.Parse("{""schemaVersion"":1,""surfaces"":[42,{""id"":""ok"",""form"":""page"",""help"":""ok-help""}]}")
        Assert.True(partialMap.IsLoaded)
        Assert.NotEmpty(partialMap.Problems)
        Assert.Equal(New KitHelpTarget("ok", "ok-help", Nothing), partialMap.Resolve("ok"))
    End Sub

    <Fact>
    Public Sub A_key_held_at_the_desk_does_not_reach_a_fact()
        RunOnSta(Sub()
                     Sta.SetKeysDown(&HA0) ' the left Shift: Keyboard.Modifiers asks for the two sides, not for VK_SHIFT
                     Assert.Equal(ModifierKeys.Shift, Keyboard.Modifiers)
                 End Sub)
        RunOnSta(Sub() Assert.Equal(ModifierKeys.None, Keyboard.Modifiers))
    End Sub

    <Fact>
    Public Sub F1_and_help_button_resolve_same_topic_and_rebind_never_double_opens()
        RunOnSta(
            Sub()
                Dim map As KitHelpMap = KitHelpMap.Parse(UnionHelpMapJson)
                Dim root As New Grid()
                Dim playBtn As New Button With {.Name = "btn_play"}
                Dim otherBtn As New Button With {.Name = "unmapped_btn"}
                Dim helpBtn As New Button With {.Name = KitHelpMap.DefaultHelpButtonName}
                Dim anchoredBox As New TextBox()
                RowHelp.SetAnchor(anchoredBox, "volume_slider")

                root.Children.Add(playBtn)
                root.Children.Add(otherBtn)
                root.Children.Add(helpBtn)
                root.Children.Add(anchoredBox)

                Dim opened As New List(Of KitHelpTarget)()
                Dim currentSurface As String = "main"

                Dim firstHandle As IDisposable = KitHelpBinding.Attach(root, map, Function() currentSurface, Sub(t) opened.Add(t), helpBtn)
                Assert.True(KitHelpBinding.IsAttached(root))
                Assert.True(helpBtn.IsEnabled)

                ' F1 on unmapped control and clicking help button resolve the exact same topic and anchor.
                RaiseF1(root, otherBtn)
                helpBtn.RaiseEvent(New RoutedEventArgs(ButtonBase.ClickEvent))
                Assert.Equal(2, opened.Count)
                Assert.Equal(opened(0), opened(1))
                Assert.Equal(New KitHelpTarget("main", "main-help", Nothing), opened(0))

                ' F1 on focused mapped control hits its anchor; F1 on help button opens page top.
                RaiseF1(root, playBtn)
                Assert.Equal(New KitHelpTarget("main", "main-help", "playback"), opened(2))
                RaiseF1(root, helpBtn)
                Assert.Equal(New KitHelpTarget("main", "main-help", Nothing), opened(3))

                ' Dynamic surface switch works with RowHelp.Anchor.
                currentSurface = "settings.audio"
                KitHelpBinding.Refresh(root)
                RaiseF1(root, anchoredBox)
                Assert.Equal(New KitHelpTarget("settings.audio", "settings", "volume"), opened(4))
                helpBtn.RaiseEvent(New RoutedEventArgs(ButtonBase.ClickEvent))
                Assert.Equal(New KitHelpTarget("settings.audio", "settings", "audio"), opened(5))

                ' ask: "off" disables button and skips opening on F1 and Click.
                currentSurface = "preview"
                KitHelpBinding.Refresh(root)
                Assert.False(helpBtn.IsEnabled)
                Dim countBefore As Integer = opened.Count
                Dim previewArgs As KeyEventArgs = RaiseF1(root, playBtn)
                Assert.False(previewArgs.Handled)
                helpBtn.RaiseEvent(New RoutedEventArgs(ButtonBase.ClickEvent))
                Assert.Equal(countBefore, opened.Count)

                ' Rebinding twice must not double-open, and disposing the stale handle must not detach the active binding.
                currentSurface = "settings.about"
                Dim reopened As New List(Of KitHelpTarget)()
                KitHelpBinding.Attach(root, map, "settings.about", Sub(t) reopened.Add(t), helpBtn)
                KitHelpBinding.Attach(root, map, "settings.about", Sub(t) reopened.Add(t), helpBtn)
                firstHandle.Dispose()

                RaiseF1(root, otherBtn)
                Assert.Single(reopened)
                Assert.Equal(New KitHelpTarget("settings.about", "settings", "about"), reopened(0))
                helpBtn.RaiseEvent(New RoutedEventArgs(ButtonBase.ClickEvent))
                Assert.Equal(2, reopened.Count)
                Assert.Equal(reopened(0), reopened(1))

                ' Moving helpBtn to a second root detaches it cleanly from the first.
                Dim root2 As New Grid()
                Dim secondOpened As New List(Of KitHelpTarget)()
                Using KitHelpBinding.Attach(root2, map, "rename", Sub(t) secondOpened.Add(t), helpBtn)
                    helpBtn.RaiseEvent(New RoutedEventArgs(ButtonBase.ClickEvent))
                    Assert.Single(secondOpened)
                    Assert.Equal(2, reopened.Count)
                    Assert.Equal(New KitHelpTarget("rename", "main-help", "rename-step"), secondOpened(0))
                End Using

                ' Host IKitHost.HelpExists / OpenHelp callback mode.
                Dim host As New MinimalTestHost()
                host.AddHelp("dialog-help")
                host.AddHelp("dialog-help", "field_a")
                Dim hostRoot As New Grid()
                Dim fieldA As New TextBox With {.Name = "field_a"}
                Dim hostBtn As New Button()
                hostRoot.Children.Add(fieldA)
                hostRoot.Children.Add(hostBtn)

                Using KitHelpBinding.Attach(hostRoot, host, "dialog-help", hostBtn)
                    RaiseF1(hostRoot, fieldA)
                    hostBtn.RaiseEvent(New RoutedEventArgs(ButtonBase.ClickEvent))
                    Assert.Equal(2, host.Opened.Count)
                    Assert.Equal(Tuple.Create("dialog-help", "field_a"), host.Opened(0))
                    Assert.Equal(Tuple.Create("dialog-help", CType(Nothing, String)), host.Opened(1))
                End Using
            End Sub)
    End Sub

    <Fact>
    Public Sub ProductIdentity_and_AboutVersion_parse_safely_and_strip_build_metadata()
        Dim manifestJson As String = "{
            ""schemaVersion"": 1,
            ""product"": ""Widget Studio"",
            ""family"": ""widgets"",
            ""master"": { ""svg"": ""assets/mark.svg"", ""background"": ""#112233"", ""sha256"": ""abc"" },
            ""generator"": ""build.ps1"",
            ""unknownFutureKey"": 123,
            ""renditions"": [
                { ""surface"": ""app.about"", ""path"": ""assets/about.png"", ""format"": ""png"", ""width"": 64, ""height"": 64, ""sha256"": ""def"" },
                { ""surface"": ""other.custom"", ""path"": ""assets/c.png"", ""format"": ""png"", ""source"": ""own"", ""licence"": ""MIT"", ""sha256"": ""xyz"" }
            ]
        }"
        Dim identity As KitProductIdentity = KitProductIdentity.Parse(manifestJson)
        Assert.True(identity.IsLoaded)
        Assert.Empty(identity.Problems)
        Assert.Equal("Widget Studio", identity.Product)
        Assert.Equal("assets/about.png", identity.FindAboutRendition()?.Path)
        Assert.Equal(64, identity.FindAboutRendition()?.Width)
        Assert.Equal("MIT", identity.FindRendition("other.custom")?.Licence)

        Dim futureIdentity As KitProductIdentity = KitProductIdentity.Parse("{""schemaVersion"":2,""product"":""X""}")
        Assert.False(futureIdentity.IsLoaded)
        Assert.Contains(futureIdentity.Problems, Function(p) p.Contains("PRODUCT-IDENTITY"))

        Assert.False(KitProductIdentity.Parse("{bad").IsLoaded)
        Assert.False(KitProductIdentity.LoadFromFile(Path.Combine(Path.GetTempPath(), "missing-id-" & Guid.NewGuid().ToString("N") & ".json")).IsLoaded)

        ' Real repo manifest parses strictly read-only.
        Dim repoManifest As KitProductIdentity = KitProductIdentity.LoadFromFile(Path.Combine(FindRepoRoot(), "assets", "identity", "identity-manifest.json"))
        Assert.True(repoManifest.IsLoaded)
        Assert.False(String.IsNullOrWhiteSpace(repoManifest.Product))

        Assert.Equal("26.1227.1730", KitAboutVersion.Normalize("26.1227.1730+abc123"))
        Assert.Equal("", KitAboutVersion.FromAssembly(Nothing))
        Assert.False(String.IsNullOrWhiteSpace(KitAboutVersion.FromAssembly(GetType(KitAboutView).Assembly)))
    End Sub

    <Fact>
    Public Sub AboutView_renders_two_distinct_products_with_author_above_links_and_host_open_policy()
        RunOnSta(
            Sub()
                Dim alphaOpened As New List(Of String)()
                Dim alphaLogo As ImageSource = MakeSwatchLogo(10, 120, 220)
                Dim alphaModel As New KitAboutModel With {
                    .Identity = KitProductIdentity.Parse("{""schemaVersion"":1,""product"":""Alpha Studio"",""renditions"":[{""surface"":""app.about"",""path"":""alpha.png"",""format"":""png"",""width"":48,""height"":48,""sha256"":""1""}]}"),
                    .LogoProvider = Function(r) alphaLogo,
                    .Description = "Desktop catalog utility.",
                    .Version = "26.1227.1000+deadbeef",
                    .AuthorName = "Author One",
                    .AuthorUrl = "https://alpha.example",
                    .WebsiteLink = New KitAboutLink("Alpha site", "https://alpha.example/app", "alpha.site"),
                    .HelpLinks = New KitAboutLink() {New KitAboutLink("Alpha help", "https://alpha.example/help", "alpha.help")},
                    .Links = New KitAboutLink() {
                        New KitAboutLink("MIT License", "https://alpha.example/license", "alpha.license"),
                        New KitAboutLink("Ignored dead link", "")
                    },
                    .Credits = New KitAboutCredit() {New KitAboutCredit("Core Icons", "Artwork", "MIT")},
                    .Companions = New KitAboutLink() {
                        New KitAboutLink("Alpha Watch", Nothing) With {.Description = "Companion watch app (text only)."}
                    },
                    .OpenLink = Sub(link) alphaOpened.Add(link.Address)
                }

                Dim betaOpened As New List(Of Uri)()
                Dim betaLogo As ImageSource = MakeSwatchLogo(200, 60, 40)
                Dim betaModel As New KitAboutModel With {
                    .ProductName = "Beta Player",
                    .Logo = betaLogo,
                    .LogoProvider = Function(r) alphaLogo, ' Explicit Logo must win over LogoProvider.
                    .Description = "Streaming player.",
                    .Version = "25.0401.0915",
                    .AuthorName = "Author Two",
                    .AuthorUrl = "https://beta.example",
                    .WebsiteLink = New KitAboutLink("Beta site", "https://beta.example/player", "beta.site"),
                    .Links = New KitAboutLink() {New KitAboutLink("Beta source", "https://beta.example/src", "beta.src")},
                    .Credits = New KitAboutCredit() {New KitAboutCredit("AudioLib", "Library", "Apache-2.0")},
                    .OpenUrl = Sub(uri) betaOpened.Add(uri)
                }

                Dim viewAlpha As New KitAboutView(alphaModel)
                EnsureResources(viewAlpha, KitThemeMode.Light, rtl:=False)
                viewAlpha.Measure(New Size(640, 800))
                viewAlpha.Arrange(New Rect(0, 0, 640, 800))
                viewAlpha.UpdateLayout()

                Dim viewBeta As New KitAboutView(betaModel)
                EnsureResources(viewBeta, KitThemeMode.Dark, rtl:=False)
                viewBeta.Measure(New Size(640, 800))
                viewBeta.Arrange(New Rect(0, 0, 640, 800))
                viewBeta.UpdateLayout()

                ' Zero network/link opening on render.
                Assert.Empty(alphaOpened)
                Assert.Empty(betaOpened)

                ' Distinct names, versions, logos (PRODUCT-IDENTITY rule 11: empty alt beside name), authors, credits.
                Assert.Equal("Alpha Studio", FindByAutomationId(Of TextBlock)(viewAlpha, "about.product-name").Text)
                Assert.Equal("Beta Player", FindByAutomationId(Of TextBlock)(viewBeta, "about.product-name").Text)
                Assert.Equal("26.1227.1000", FindByAutomationId(Of TextBox)(viewAlpha, "about.version.value").Text)
                Assert.Equal("25.0401.0915", FindByAutomationId(Of TextBox)(viewBeta, "about.version.value").Text)
                Assert.Same(alphaLogo, FindByAutomationId(Of Image)(viewAlpha, "about.logo").Source)
                Assert.Same(betaLogo, FindByAutomationId(Of Image)(viewBeta, "about.logo").Source)
                Assert.Equal("", AutomationProperties.GetName(FindByAutomationId(Of Image)(viewAlpha, "about.logo")))
                Assert.Equal("Author One", FindByAutomationId(Of TextBlock)(viewAlpha, "about.author-name").Text)
                Assert.Equal("Author Two", FindByAutomationId(Of TextBlock)(viewBeta, "about.author-name").Text)

                ' Dead link omitted, linkless companion kept as text.
                Assert.Null(FindByAutomationId(Of Button)(viewAlpha, "Ignored dead link"))
                Dim alphaText As String = String.Join("|", Descendants(viewAlpha).OfType(Of TextBlock)().Select(Function(t) t.Text))
                Assert.Contains("Core Icons", alphaText)
                Assert.Contains("Alpha Watch", alphaText)
                Assert.DoesNotContain("Ignored dead link", alphaText)
                Assert.Contains("AudioLib", String.Join("|", Descendants(viewBeta).OfType(Of TextBlock)().Select(Function(t) t.Text)))

                ' ABOUT-PAGE rule 3: author block sits ABOVE links, credits, and companions.
                Dim authorBlock As FrameworkElement = FindByAutomationId(Of FrameworkElement)(viewAlpha, "about.author")
                Dim linksBlock As FrameworkElement = FindByAutomationId(Of FrameworkElement)(viewAlpha, "about.links")
                Dim creditsBlock As FrameworkElement = FindByAutomationId(Of FrameworkElement)(viewAlpha, "about.credits")
                Dim compBlock As FrameworkElement = FindByAutomationId(Of FrameworkElement)(viewAlpha, "about.companions")
                Dim rootStack As StackPanel = CType(CType(viewAlpha.Content, ScrollViewer).Content, StackPanel)
                Assert.True(rootStack.Children.IndexOf(authorBlock) < rootStack.Children.IndexOf(linksBlock))
                Assert.True(rootStack.Children.IndexOf(linksBlock) < rootStack.Children.IndexOf(creditsBlock))
                Assert.True(rootStack.Children.IndexOf(creditsBlock) < rootStack.Children.IndexOf(compBlock))

                ' Clicking invokes host opener callbacks only.
                FindByAutomationId(Of Button)(viewAlpha, "about.author-url").RaiseEvent(New RoutedEventArgs(ButtonBase.ClickEvent))
                FindByAutomationId(Of Button)(viewAlpha, "alpha.help").RaiseEvent(New RoutedEventArgs(ButtonBase.ClickEvent))
                Assert.Equal(New String() {"https://alpha.example", "https://alpha.example/help"}, alphaOpened.ToArray())

                FindByAutomationId(Of Button)(viewBeta, "beta.site").RaiseEvent(New RoutedEventArgs(ButtonBase.ClickEvent))
                Assert.Single(betaOpened)
                Assert.Equal(New Uri("https://beta.example/player"), betaOpened(0))

                ' CreatePage wraps view cleanly for KitWindow NavTree.
                Dim node As PageNode = KitAboutView.CreatePage(alphaModel, "about", "settings.about")
                Assert.Equal("about", node.Id)
                Assert.Equal("settings.about", node.HelpId)
                Assert.IsType(Of CustomPage)(node.Content.Invoke())
            End Sub)
    End Sub

    <Fact>
    Public Sub AboutView_handles_optional_fields_keyboard_traversal_rtl_and_host_overrides()
        RunOnSta(
            Sub()
                ' Minimal fixture hides all optional sections.
                Dim minimalView As New KitAboutView(New KitAboutModel With {.ProductName = "Bare App"})
                EnsureResources(minimalView, KitThemeMode.System, rtl:=False, highContrast:=True)
                minimalView.Measure(New Size(480, 400))
                minimalView.Arrange(New Rect(0, 0, 480, 400))
                Assert.NotNull(FindByAutomationId(Of TextBlock)(minimalView, "about.product-name"))
                Assert.Null(FindByAutomationId(Of FrameworkElement)(minimalView, "about.version"))
                Assert.Null(FindByAutomationId(Of FrameworkElement)(minimalView, "about.author"))
                Assert.Null(FindByAutomationId(Of FrameworkElement)(minimalView, "about.links"))
                Assert.Null(FindByAutomationId(Of FrameworkElement)(minimalView, "about.credits"))
                Assert.Null(FindByAutomationId(Of FrameworkElement)(minimalView, "about.companions"))
                Assert.Null(FindByAutomationId(Of FrameworkElement)(minimalView, "about.extra"))

                ' No opener callback renders author URL as selectable read-only text (never a dead button).
                Dim noOpenerView As New KitAboutView(New KitAboutModel With {
                    .ProductName = "Offline Tool",
                    .AuthorName = "Maker",
                    .AuthorUrl = "https://offline.example"
                })
                EnsureResources(noOpenerView, KitThemeMode.Light, rtl:=False)
                Assert.IsType(Of TextBox)(FindByAutomationId(Of FrameworkElement)(noOpenerView, "about.author-url"))

                ' RTL + custom label overrides + link-level OpenAction precedence + ExtraContent + keyboard tab order.
                Dim actionOverrideHits As Integer = 0
                Dim fallbackHits As Integer = 0
                Dim extraBtn As New Button With {.Content = "Diagnostics"}
                Dim rtlModel As New KitAboutModel With {
                    .ProductName = "تطبيق",
                    .Version = "26.1227.1700",
                    .AuthorLabel = "المؤلف",
                    .AuthorName = "Latin Author",
                    .AuthorUrl = "https://rtl.example",
                    .WebsiteLink = New KitAboutLink("الموقع", "https://rtl.example/app", "rtl.site") With {
                        .OpenAction = Sub() actionOverrideHits += 1
                    },
                    .Links = New KitAboutLink() {
                        New KitAboutLink("المساعدة", "https://rtl.example/help", "rtl.help")
                    },
                    .Labels = New KitAboutLabels With {
                        .Version = "الإصدار",
                        .Links = "روابط"
                    },
                    .ExtraContentTitle = "أدوات",
                    .ExtraContent = Function() extraBtn,
                    .OpenLink = Sub(link) fallbackHits += 1
                }

                Dim rtlView As New KitAboutView(rtlModel)
                EnsureResources(rtlView, KitThemeMode.Dark, rtl:=True)
                rtlView.Measure(New Size(600, 700))
                rtlView.Arrange(New Rect(0, 0, 600, 700))
                rtlView.UpdateLayout()

                Assert.Equal(FlowDirection.RightToLeft, rtlView.FlowDirection)
                Assert.Equal(FlowDirection.LeftToRight, FindByAutomationId(Of TextBox)(rtlView, "about.version.value").FlowDirection)
                Assert.Equal(FlowDirection.LeftToRight, FindByAutomationId(Of TextBlock)(rtlView, "about.author-name").FlowDirection)
                Assert.Equal(FlowDirection.LeftToRight, FindByAutomationId(Of Button)(rtlView, "about.author-url").FlowDirection)

                Dim labelsSeen As String = String.Join("|", Descendants(rtlView).OfType(Of TextBlock)().Select(Function(t) t.Text))
                Assert.Contains("المؤلف", labelsSeen)
                Assert.Contains("الإصدار", labelsSeen)
                Assert.Contains("روابط", labelsSeen)
                Assert.Contains("أدوات", labelsSeen)

                ' Keyboard traversal: ScrollViewer is not a tab stop; tab stops appear in top-to-bottom order.
                Dim scroller As ScrollViewer = CType(rtlView.Content, ScrollViewer)
                Assert.False(scroller.IsTabStop)
                Dim tabStops As List(Of FrameworkElement) = Descendants(scroller).
                    OfType(Of Control)().
                    Where(Function(c) c.IsTabStop AndAlso c.IsEnabled AndAlso c.Visibility = Visibility.Visible).
                    Cast(Of FrameworkElement)().
                    ToList()
                Assert.True(tabStops.Count >= 4)
                Assert.Equal("about.version.value", AutomationProperties.GetAutomationId(tabStops(0)))
                Assert.Equal("about.author-url", AutomationProperties.GetAutomationId(tabStops(1)))
                Assert.Equal("rtl.site", AutomationProperties.GetAutomationId(tabStops(2)))
                Assert.Equal("rtl.help", AutomationProperties.GetAutomationId(tabStops(3)))

                ' Link-level OpenAction overrides model OpenLink.
                FindByAutomationId(Of Button)(rtlView, "rtl.site").RaiseEvent(New RoutedEventArgs(ButtonBase.ClickEvent))
                Assert.Equal(1, actionOverrideHits)
                Assert.Equal(0, fallbackHits)
                FindByAutomationId(Of Button)(rtlView, "rtl.help").RaiseEvent(New RoutedEventArgs(ButtonBase.ClickEvent))
                Assert.Equal(1, fallbackHits)
            End Sub)
    End Sub

End Class
