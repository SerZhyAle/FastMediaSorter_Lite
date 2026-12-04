Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Data
Imports System.Windows.Media
Imports Sza.UiKit.Model
Imports Sza.UiKit.Probe
Imports fmsl

''' <summary>Windows the probe's own facts lay out: clean fixture window and 12-fault seeded twin.</summary>
Friend NotInheritable Class FixtureWindows

    Friend Const WindowId As String = "kit-fixture"      ' = FixtureCatalog.WindowId
    Friend Const PageId As String = "probe_video"
    Friend Const SeededWindowId As String = "probe-seeded"
    Friend Const SeededPageId As String = "probe_seeded"
    Friend Const BlankPageId As String = "probe_blank"

    Private Sub New()
    End Sub

    ''' <summary>What the fixture rows read and write.</summary>
    Friend NotInheritable Class Store
        Friend Property Autoplay As Boolean = True
        Friend Property EndAction As String = "stay"
        Friend Property DelaySec As Integer = 3
    End Class

    ''' <summary>Test double of IProbeList for F4/F5/F6 unit facts and the F5/F6 seeds.</summary>
    Friend NotInheritable Class FakeList
        Inherits Control
        Implements IProbeList

        Public Property ProbeId As String = "fake-list" Implements IProbeList.ProbeId
        Public Property ProbePresentation As ListPresentation = ListPresentation.Details Implements IProbeList.ProbePresentation
        Public Property ProbeSizing As ColumnSizing = ColumnSizing.Computed Implements IProbeList.ProbeSizing
        Public Property ProbeFitsRows As Boolean = False Implements IProbeList.ProbeFitsRows
        Public Property ProbeRowCount As Integer = 3 Implements IProbeList.ProbeRowCount
        Public Property ProbeMaxRows As Integer = 0 Implements IProbeList.ProbeMaxRows
        Public Property ProbeRowHeight As Double = 20.0 Implements IProbeList.ProbeRowHeight
        Public Property ProbeHeaderHeight As Double = 24.0 Implements IProbeList.ProbeHeaderHeight
        Public Property ProbeViewportWidth As Double = 400.0 Implements IProbeList.ProbeViewportWidth
        Public Property ProbeStateHeight As Double = 0.0 Implements IProbeList.ProbeStateHeight
        Public Property Columns As List(Of ProbeColumn) = New List(Of ProbeColumn)()

        Friend Sub New()
            Focusable = False
            Template = New ControlTemplate(GetType(FakeList)) With {
                .VisualTree = New FrameworkElementFactory(GetType(Border))
            }
        End Sub

        Public Function ProbeColumns() As IReadOnlyList(Of ProbeColumn) Implements IProbeList.ProbeColumns
            Return Columns
        End Function
    End Class

    ''' <summary>The clean window: the probe reports no fault for it in any scene of the standard matrix.</summary>
    Friend Shared Function Clean(store As Store) As WindowSpec
        Return New WindowSpec(WindowId, Function() Global.fmsl.Localization.T("Видео"),
                              Function() NavTree.Single(Page(store))) With {
            .Kind = WindowKind.SinglePage,
            .Searchable = False
        }
    End Function

    ''' <summary>The page alone: FixtureCatalog puts it into the tree of the shared fixture window.</summary>
    Friend Shared Function Page(store As Store) As PageNode
        Return New PageNode(PageId, Global.fmsl.Localization.T("Видео"), "media.play") With {
            .Purpose = Global.fmsl.Localization.T("После окончания видео"),
            .Content = Function() Build(store)}
    End Function

    ''' <summary>The seeded twin: two CustomPage pages that hold exactly one seeded fault per code (F1 - F12).</summary>
    Friend Shared Function Seeded() As WindowSpec
        Dim seededPage As New PageNode(SeededPageId, "Seeded", "media.play") With {
            .Purpose = "Seeded",
            .Content = Function() New CustomPage With {.Create = Function(session) BuildSeededPanel()}
        }
        Dim blankPage As New PageNode(BlankPageId, "Blank", "media.play") With {
            .Purpose = "Blank",
            .Content = Function() New CustomPage With {.Create = Function(session) New Grid()}
        }
        Return New WindowSpec(SeededWindowId, Function() "Seeded",
                              Function() New NavTree With {
                                  .Sections = {
                                      New NavSection("seeds", "") With {.Entries = New NavEntry() {seededPage, blankPage}}
                                  }
                              }) With {
            .Kind = WindowKind.SinglePage,
            .Searchable = False,
            .FirstPage = SeededPageId
        }
    End Function

    Private Shared Function BuildSeededPanel() As FrameworkElement
        Dim panel As New StackPanel With {
            .Orientation = Orientation.Vertical,
            .Margin = New Thickness(8)
        }

        ' F1: Canvas 40 wide with ClipToBounds, TextBlock at Left = 30
        Dim c1 As New Canvas With {.Width = 40, .Height = 24, .ClipToBounds = True, .HorizontalAlignment = HorizontalAlignment.Left}
        Dim tb1 As New TextBlock With {.Text = "Видео", .Height = 20}
        Canvas.SetLeft(tb1, 30)
        Canvas.SetTop(tb1, 2)
        c1.Children.Add(tb1)
        panel.Children.Add(WrapSeed("seed_f1", c1))

        ' F2: TextBlock fixed Width = 20, NoWrap, long caption
        Dim tb2 As New TextBlock With {
            .Width = 20,
            .Height = 20,
            .HorizontalAlignment = HorizontalAlignment.Left,
            .TextWrapping = TextWrapping.NoWrap,
            .TextTrimming = TextTrimming.None,
            .Text = "Запускать видео автоматически"
        }
        panel.Children.Add(WrapSeed("seed_f2", tb2))

        ' F3: two TextBlocks in one cell of a Grid
        Dim g3 As New Grid With {.Height = 24, .HorizontalAlignment = HorizontalAlignment.Left}
        g3.Children.Add(New TextBlock With {.Text = "Alpha", .Width = 80, .Height = 20, .HorizontalAlignment = HorizontalAlignment.Left})
        g3.Children.Add(New TextBlock With {.Text = "Beta", .Width = 80, .Height = 20, .HorizontalAlignment = HorizontalAlignment.Left})
        panel.Children.Add(WrapSeed("seed_f3", g3))

        ' F4: ScrollViewer 200 wide, horizontal bar Auto, Border 2000 wide inside
        Dim sv4 As New ScrollViewer With {
            .Width = 200,
            .Height = 40,
            .HorizontalAlignment = HorizontalAlignment.Left,
            .HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            .VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            .Content = New Border With {.Width = 2000, .Height = 20}
        }
        panel.Children.Add(WrapSeed("seed_f4", sv4))

        ' F5: FakeList in Details, viewport 400, one column Width = 60, ContentWidth = 140
        Dim fl5 As New FakeList With {
            .ProbeId = "seed_f5",
            .ProbePresentation = ListPresentation.Details,
            .ProbeViewportWidth = 400,
            .Width = 400,
            .Height = 48,
            .HorizontalAlignment = HorizontalAlignment.Left,
            .Columns = New List(Of ProbeColumn) From {
                New ProbeColumn With {.Id = "col1", .Width = 60, .ContentWidth = 140, .Trim = False}
            }
        }
        AutomationProperties.SetAutomationId(fl5, "seed_f5")
        panel.Children.Add(fl5)

        ' F6: FakeList with ProbeFitsRows, 2 rows, row height 24, Height = 240
        Dim fl6 As New FakeList With {
            .ProbeId = "seed_f6",
            .ProbeFitsRows = True,
            .ProbeRowCount = 2,
            .ProbeRowHeight = 24,
            .ProbeHeaderHeight = 24,
            .Width = 400,
            .Height = 240,
            .HorizontalAlignment = HorizontalAlignment.Left
        }
        AutomationProperties.SetAutomationId(fl6, "seed_f6")
        panel.Children.Add(fl6)

        ' F8: Button 10 x 10 with AutomationProperties.Name = "x"
        Dim btn8 As New Button With {.Width = 10, .Height = 10, .HorizontalAlignment = HorizontalAlignment.Left}
        AutomationProperties.SetName(btn8, "x")
        panel.Children.Add(WrapSeed("seed_f8", btn8))

        ' F9: Button of full size with no content and no name
        Dim btn9 As New Button With {.Width = 80, .Height = 24, .HorizontalAlignment = HorizontalAlignment.Left}
        panel.Children.Add(WrapSeed("seed_f9", btn9))

        ' F10: TextBlock with Text = {Binding Missing} over a DataContext without that property
        Dim tb10 As New TextBlock With {
            .Name = "seed_f10",
            .Height = 20,
            .DataContext = New Object()
        }
        tb10.SetBinding(TextBlock.TextProperty, New Binding("Missing"))
        panel.Children.Add(WrapSeed("seed_f10", tb10))

        ' F11: Border with UseLayoutRounding = False, Margin = 0.4, Width = 10.3, a TextBlock inside
        Dim b11 As New Border With {
            .UseLayoutRounding = False,
            .Margin = New Thickness(0.4, 0, 0, 0),
            .Width = 10.3,
            .Height = 20,
            .HorizontalAlignment = HorizontalAlignment.Left,
            .Child = New TextBlock With {.Text = "A", .Width = 8, .Height = 16}
        }
        AutomationProperties.SetAutomationId(b11, "seed_f11")
        panel.Children.Add(b11)

        ' F12: two TextBoxes side by side, leading one TabIndex = 2, other TabIndex = 1
        Dim sp12 As New StackPanel With {.Orientation = Orientation.Horizontal, .Height = 24, .HorizontalAlignment = HorizontalAlignment.Left}
        System.Windows.Input.KeyboardNavigation.SetTabNavigation(sp12, System.Windows.Input.KeyboardNavigationMode.Local)
        Dim tx1 As New TextBox With {.Width = 100, .Height = 24, .TabIndex = 2}
        Dim tx2 As New TextBox With {.Width = 100, .Height = 24, .TabIndex = 1, .Margin = New Thickness(8, 0, 0, 0)}
        AutomationProperties.SetName(tx1, "First")
        AutomationProperties.SetName(tx2, "Second")
        sp12.Children.Add(tx1)
        sp12.Children.Add(tx2)
        panel.Children.Add(WrapSeed("seed_f12", sp12))

        Return New ScrollViewer With {
            .VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            .HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            .Content = panel
        }
    End Function

    Private Shared Function WrapSeed(id As String, child As UIElement) As Border
        Dim b As New Border With {
            .Child = child,
            .Margin = New Thickness(0, 0, 0, 4)
        }
        AutomationProperties.SetAutomationId(b, id)
        Return b
    End Function

    Private Shared Function Build(store As Store) As SettingsPage
        Dim playback As New SettingGroup("probe_playback", Global.fmsl.Localization.T("Видео")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {
                New BoolSetting("probe_autoplay", Global.fmsl.Localization.T("Запускать видео автоматически")) With {
                    .Read = Function() store.Autoplay,
                    .Write = Sub(v) store.Autoplay = v,
                    .DefaultValue = Function() True},
                New ChoiceSetting("probe_end_action", Global.fmsl.Localization.T("После окончания видео")) With {
                    .Choices = Function() New ChoiceItem() {
                        New ChoiceItem("stay", Global.fmsl.Localization.T("Проиграть и стоп")),
                        New ChoiceItem("nextFile", Global.fmsl.Localization.T("Автопереход к следующему")),
                        New ChoiceItem("repeat", Global.fmsl.Localization.T("По кругу"))},
                    .Read = Function() store.EndAction,
                    .Write = Sub(v) store.EndAction = v,
                    .DefaultValue = Function() "stay"},
                New NumberSetting("probe_delay",
                                  Global.fmsl.Localization.T("Задержка скрытия панели управления видео, с")) With {
                    .Minimum = 1,
                    .Maximum = 15,
                    .Read = Function() store.DelaySec,
                    .Write = Sub(v) store.DelaySec = v,
                    .DefaultValue = Function() 3}}}
        Return New SettingsPage With {.Groups = New SettingGroup() {playback}}
    End Function

End Class
