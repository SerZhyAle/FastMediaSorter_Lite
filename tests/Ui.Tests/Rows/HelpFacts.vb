Option Strict On

Imports System.Windows
Imports System.Windows.Controls
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows
Imports Ui.Tests.Fixtures
Imports Ui.Tests.Rows
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class HelpFacts

    Private NotInheritable Class HelpMapHost
        Implements IKitHost

        Private ReadOnly _inner As New ShellFixtureHost()
        Public ReadOnly Property Existing As New HashSet(Of String)(StringComparer.Ordinal)
        Public ReadOnly Property Opened As New List(Of Tuple(Of String, String))()

        Public Sub AddEntry(surfaceId As String, anchor As String)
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
                Return _inner.Strings
            End Get
        End Property
        Public ReadOnly Property LanguageCode As String Implements IKitHost.LanguageCode
            Get
                Return _inner.LanguageCode
            End Get
        End Property
        Public ReadOnly Property UiCulture As Globalization.CultureInfo Implements IKitHost.UiCulture
            Get
                Return _inner.UiCulture
            End Get
        End Property
        Public ReadOnly Property IsRightToLeft As Boolean Implements IKitHost.IsRightToLeft
            Get
                Return _inner.IsRightToLeft
            End Get
        End Property
        Public ReadOnly Property FontFamilyName As String Implements IKitHost.FontFamilyName
            Get
                Return _inner.FontFamilyName
            End Get
        End Property
        Public Event LanguageChanged As EventHandler Implements IKitHost.LanguageChanged
        Public Function Palette() As KitPalette Implements IKitHost.Palette
            Return _inner.Palette()
        End Function
        Public ReadOnly Property IsHighContrast As Boolean Implements IKitHost.IsHighContrast
            Get
                Return _inner.IsHighContrast
            End Get
        End Property
        Public Event ThemeChanged As EventHandler Implements IKitHost.ThemeChanged
        Public Function Metrics() As KitMetrics Implements IKitHost.Metrics
            Return _inner.Metrics()
        End Function
        Public ReadOnly Property Profile As KitProfile Implements IKitHost.Profile
            Get
                Return _inner.Profile
            End Get
        End Property
        Public Event ScaleChanged As EventHandler Implements IKitHost.ScaleChanged
        Public Event PartsChanged As EventHandler Implements IKitHost.PartsChanged
        Public ReadOnly Property Parts As IInstalledParts Implements IKitHost.Parts
            Get
                Return _inner.FixtureParts
            End Get
        End Property
        Public Function OpenAsset(logicalName As String) As IO.Stream Implements IKitHost.OpenAsset
            Return _inner.OpenAsset(logicalName)
        End Function
        Public Function LoadNavState(contextKey As String) As NavState Implements IKitHost.LoadNavState
            Return _inner.LoadNavState(contextKey)
        End Function
        Public Sub SaveNavState(contextKey As String, state As NavState) Implements IKitHost.SaveNavState
            _inner.SaveNavState(contextKey, state)
        End Sub
        Public Function LoadListState(contextKey As String, listId As String) As ListState Implements IKitHost.LoadListState
            Return _inner.LoadListState(contextKey, listId)
        End Function
        Public Sub SaveListState(contextKey As String, listId As String, state As ListState) Implements IKitHost.SaveListState
            _inner.SaveListState(contextKey, listId, state)
        End Sub
        Public Function LoadPlacement(placementKey As String) As KitPlacement Implements IKitHost.LoadPlacement
            Return _inner.LoadPlacement(placementKey)
        End Function
        Public Sub SavePlacement(placementKey As String, placement As KitPlacement) Implements IKitHost.SavePlacement
            _inner.SavePlacement(placementKey, placement)
        End Sub
        Public Function SearchMatches(query As String, caption As String, hint As String, options As IEnumerable(Of String)) As Boolean Implements IKitHost.SearchMatches
            Return _inner.SearchMatches(query, caption, hint, options)
        End Function
        Public Function TimingBegin() As Long Implements IKitHost.TimingBegin
            Return _inner.TimingBegin()
        End Function
        Public Sub TimingComplete(name As String, kind As KitTimingKind, startTicks As Long) Implements IKitHost.TimingComplete
            _inner.TimingComplete(name, kind, startTicks)
        End Sub
        Public Sub ApplyTitleBar(hwnd As IntPtr) Implements IKitHost.ApplyTitleBar
        End Sub
        Public Sub EnableModelessKeyboard(window As Window) Implements IKitHost.EnableModelessKeyboard
        End Sub
        Public Sub PrepareDialog(dialogHwnd As IntPtr, ownerHwnd As IntPtr) Implements IKitHost.PrepareDialog
        End Sub
        Public Function IdentityInk(name As String) As Media.Color? Implements IKitHost.IdentityInk
            Return _inner.IdentityInk(name)
        End Function
    End Class

    <Fact>
    Public Sub Row_help_anchor_inherits_and_HelpRoute_resolves_dotted_fallback_and_validation()
        Sta.Run(
            Sub()
                Dim grp As New SettingGroup("g1", "Video") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New BoolSetting("video_autoplay", "Autoplay") With {
                            .Read = Function() True,
                            .Write = Sub(v)
                                     End Sub
                        },
                        New BoolSetting("video_custom", "Custom") With {
                            .HelpAnchor = "autoplay",
                            .Read = Function() True,
                            .Write = Sub(v)
                                     End Sub
                        }
                    }
                }
                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 744.0)
                Dim editorAuto = bench.Editor("video_autoplay")
                Dim editorCustom = bench.Editor("video_custom")
                Assert.Equal("video_autoplay", HelpRoute.AnchorOf(editorAuto))
                Assert.Equal("autoplay", HelpRoute.AnchorOf(editorCustom))
                Assert.Null(HelpRoute.AnchorOf(New TextBlock()))

                Dim page As New PageNode("video", "Video", "media.video")
                Dim win As New WindowSpec("settings", Function() "Settings", Function() NavTree.Single(page)) With {
                    .HelpSurface = "settings"
                }

                Dim host As New HelpMapHost()
                host.AddEntry("settings.video", Nothing)
                host.AddEntry("settings.video", "video_autoplay")

                HelpRoute.Open(host, win, page, editorAuto)
                Assert.Equal(Tuple.Create("settings.video", "video_autoplay"), host.Opened.Last())

                ' Missing element anchor falls back to dotted page
                HelpRoute.Open(host, win, page, editorCustom)
                Assert.Equal(Tuple.Create("settings.video", CType(Nothing, String)), host.Opened.Last())

                ' Nothing focused opens page
                HelpRoute.Open(host, win, page, Nothing)
                Assert.Equal(Tuple.Create("settings.video", CType(Nothing, String)), host.Opened.Last())

                ' Invalid anchor shape ("a b") never passed
                HelpRoute.OpenAnchor(host, win, page, "a b")
                Assert.Equal(Tuple.Create("settings.video", CType(Nothing, String)), host.Opened.Last())

                ' Missing dotted page falls back to bare surface
                host.Existing.Clear()
                HelpRoute.Open(host, win, page, editorAuto)
                Assert.Equal(Tuple.Create("settings", CType(Nothing, String)), host.Opened.Last())

                ' A row that names a help topic of its own opens that topic, not a section of the page
                host.AddEntry("settings.video", Nothing)
                host.AddEntry("settings.video", "autoplay")
                host.AddEntry("autoplay", Nothing)
                HelpRoute.Open(host, win, page, editorCustom)
                Assert.Equal(Tuple.Create("autoplay", CType(Nothing, String)), host.Opened.Last())
            End Sub)
    End Sub

    <Fact>
    Public Sub PageHelpId_takes_the_dotted_page_row_then_the_help_id_then_the_surface()
        Dim page As New PageNode("disks", "Disks", "content.disk-container") With {.HelpId = "share-disks"}
        Dim win As New WindowSpec("share-main", Function() "Share Manager", Function() NavTree.Single(page)) With {
            .HelpSurface = "share-main"
        }
        Dim host As New HelpMapHost()
        host.AddEntry("share-main", Nothing)
        Assert.Equal("share-main", HelpRoute.PageHelpId(host, win, page))
        host.AddEntry("share-disks", Nothing)
        Assert.Equal("share-disks", HelpRoute.PageHelpId(host, win, page))
        host.AddEntry("share-main.share-disks", Nothing)
        Assert.Equal("share-main.share-disks", HelpRoute.PageHelpId(host, win, page))
    End Sub

    <Fact>
    Public Sub A_dialog_opens_its_section_else_the_top_of_its_topic_and_is_silent_only_without_a_topic()
        Dim host As New HelpMapHost()
        host.AddEntry("disk-options", Nothing)
        host.AddEntry("disk-options", "size")

        Assert.True(HelpRoute.OpenDialog(host, "disk-options", "size", Nothing))
        Assert.Equal(Tuple.Create("disk-options", "size"), host.Opened.Last())
        Assert.True(HelpRoute.OpenDialog(host, "disk-options", "unknown", Nothing))
        Assert.Equal(Tuple.Create("disk-options", CType(Nothing, String)), host.Opened.Last())
        Assert.False(HelpRoute.OpenDialog(host, "no-such-surface", "size", Nothing))
        Assert.False(HelpRoute.OpenDialog(host, "", Nothing, Nothing))
        Assert.Equal(2, host.Opened.Count)

        host.AddEntry("exchange-server-settings", Nothing)
        host.AddEntry("exchange-connection-string", Nothing)
        Assert.True(HelpRoute.OpenDialog(host, "exchange-server-settings", "exchange-connection-string", Nothing))
        Assert.Equal(Tuple.Create("exchange-connection-string", CType(Nothing, String)), host.Opened.Last())
        Assert.Equal(3, host.Opened.Count)
    End Sub

    <Fact>
    Public Sub The_shipped_map_answers_surfaces_page_rows_and_declared_sections_only()
        Dim map = FixtureHost.RepositoryHelpMap()
        Assert.True(Global.fmsl.ContextHelp.HasTarget(map, "share-overview"))
        Assert.True(Global.fmsl.ContextHelp.HasTarget(map, "share-overview", "overview-checks"))
        Assert.False(Global.fmsl.ContextHelp.HasTarget(map, "share-overview", "no-such-section"))
        Assert.True(Global.fmsl.ContextHelp.HasTarget(map, "share-main.internet"))
        Assert.False(Global.fmsl.ContextHelp.HasTarget(map, "share-main.no-such-page"))
        Assert.False(Global.fmsl.ContextHelp.HasTarget(map, "installer"))

        Assert.Equal("en/share-overview.html#overview-checks",
                     Global.fmsl.ContextHelp.Resolve("share-overview", "en", "overview-checks"))
        Assert.Equal("en/share-main.html#internet-access", Global.fmsl.ContextHelp.Resolve("share-main.internet", "en"))
    End Sub

End Class
