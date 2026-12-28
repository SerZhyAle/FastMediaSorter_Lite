Option Strict On

Imports System.Globalization
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Interop
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class EditorDialogFacts

    <Fact>
    Public Sub Rename_editor_validates_refuses_taken_saves_free_and_enforces_destructive_and_nesting_rules()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim taken As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"taken.jpg"}
                Dim spec = DialogFixtures.RenameFile("photo.jpg", taken)
                Dim dlg = KitDialogs.Build(spec, host)
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.ShowActivated = False
                dlg.Show()
                Try
                    ListTestHost.Pump(dlg.Dispatcher)
                    Dim view = Assert.IsType(Of EditorView)(dlg.View)
                    Dim tb = view.FindRowTextBox("name")
                    Assert.NotNull(tb)
                    Assert.Equal("photo.jpg", tb.Text)

                    ' Empty name blocked by row validation
                    tb.Text = ""
                    ListTestHost.Pump(dlg.Dispatcher)
                    Dim emptySave = dlg.PressAnswerForTestAsync("save")
                    ListTestHost.WaitFor(emptySave, dlg.Dispatcher)
                    Assert.Null(emptySave.Result)

                    ' Taken name refused by Save with RowId
                    tb.Text = "taken.jpg"
                    ListTestHost.Pump(dlg.Dispatcher)
                    Dim takenSave = dlg.PressAnswerForTestAsync("save")
                    ListTestHost.WaitFor(takenSave, dlg.Dispatcher)
                    Assert.Null(takenSave.Result)
                    Assert.Equal("Файл с таким именем уже есть.", dlg.LineText)

                    ' EditorSession forbids nested EditorDialog
                    Dim nested = DialogFixtures.RenameFile("other.jpg", taken)
                    Assert.Throws(Of InvalidOperationException)(Sub()
                                                                    Dim unused = view.Session.ShowAsync(nested)
                                                                End Sub)

                    ' Free name saves and returns Values
                    tb.Text = "renamed.jpg"
                    ListTestHost.Pump(dlg.Dispatcher)
                    Dim okSave = dlg.PressAnswerForTestAsync("save")
                    ListTestHost.WaitFor(okSave, dlg.Dispatcher)
                    Assert.NotNull(okSave.Result)
                    Assert.True(okSave.Result.IsAffirmative)
                    Assert.Equal("renamed.jpg", okSave.Result.Values.Get(Of String)("name"))
                Finally
                    If dlg.IsLoaded Then dlg.Close()
                End Try

                ' SaveIsDestructive = True makes Cancel default and Save destructive
                Dim destructiveSpec = DialogFixtures.RenameFile("photo.jpg", taken)
                destructiveSpec.SaveIsDestructive = Function(v) True
                Dim dlg2 = KitDialogs.Build(destructiveSpec, host)
                dlg2.Left = -20000
                dlg2.Top = -20000
                dlg2.ShowActivated = False
                dlg2.Show()
                Try
                    ListTestHost.Pump(dlg2.Dispatcher)
                    Assert.Same(dlg2.Bar.ButtonFor("cancel"), dlg2.Bar.DefaultButton)
                    Dim saveAns = dlg2.Bar.Answers.First(Function(a) a.Id = "save")
                    Assert.Equal(AnswerRole.Destructive, saveAns.Role)
                Finally
                    If dlg2.IsLoaded Then dlg2.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Editor_and_wizard_skip_readonly_info_rows_for_initial_focus()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()

                ' Editor with leading unlabeled InfoSetting focuses the following TextBox, not the read-only note.
                Dim edGroup As New SettingGroup("g1", "") With {
                    .Collapsible = False,
                    .Rows = New SettingBase() {
                        New InfoSetting("intro", "") With {.Value = Function() "Introductory explanation."},
                        New TextSetting("target", "Value") With {.Read = Function() "hello"}
                    }
                }
                Dim edSpec As New EditorDialog("ed-focus-skip", "Editor focus", New SettingGroup() {edGroup},
                                               Function(v, ct) Task.FromResult(DraftResult.Applied)) With {
                    .Draft = New DraftValues()
                }
                Dim edDlg = KitDialogs.Build(edSpec, host)
                edDlg.Left = -20000
                edDlg.Top = -20000
                edDlg.ShowActivated = False
                edDlg.Show()
                Try
                    ListTestHost.Pump(edDlg.Dispatcher)
                    Dim view = Assert.IsType(Of EditorView)(edDlg.View)
                    Dim focusTarget = Assert.IsType(Of TextBox)(view.InitialFocus)
                    Assert.False(focusTarget.IsReadOnly)
                    Assert.Same(view.FindRowTextBox("target"), focusTarget)
                Finally
                    If edDlg.IsLoaded Then edDlg.Close()
                End Try

                ' Editor with only a read-only InfoSetting returns Nothing so KitDialog focuses its default button.
                Dim infoOnlyGroup As New SettingGroup("g_info", "") With {
                    .Collapsible = False,
                    .Rows = New SettingBase() {
                        New InfoSetting("only_info", "Note") With {.Value = Function() "Read-only details."}
                    }
                }
                Dim infoOnlySpec As New EditorDialog("ed-focus-info-only", "Info only", New SettingGroup() {infoOnlyGroup},
                                                     Function(v, ct) Task.FromResult(DraftResult.Applied)) With {
                    .Draft = New DraftValues()
                }
                Dim infoDlg = KitDialogs.Build(infoOnlySpec, host)
                infoDlg.Left = -20000
                infoDlg.Top = -20000
                infoDlg.ShowActivated = False
                infoDlg.Show()
                Try
                    ListTestHost.Pump(infoDlg.Dispatcher)
                    Dim infoView = Assert.IsType(Of EditorView)(infoDlg.View)
                    Assert.Null(infoView.InitialFocus)
                Finally
                    If infoDlg.IsLoaded Then infoDlg.Close()
                End Try

                ' Wizard step with leading InfoSetting rows focuses the interactive ComboBox instead of the first InfoSetting.
                Dim wizGuide As New SettingGroup("guide", "") With {
                    .Collapsible = False,
                    .Rows = New SettingBase() {
                        New InfoSetting("what", "What it is") With {.Value = Function() "Description text."}
                    }
                }
                Dim wizChoice As New SettingGroup("choice", "") With {
                    .Collapsible = False,
                    .Rows = New SettingBase() {
                        New ChoiceSetting("lang", "Language") With {
                            .Style = ChoiceStyle.DropDown,
                            .Read = Function() "en",
                            .Choices = Function() New ChoiceItem() {New ChoiceItem("en", "English")}
                        }
                    }
                }
                Dim wizStep As New WizardStep("step1", "Step 1", New SettingGroup() {wizGuide, wizChoice})
                Dim wizSpec As New WizardDialog("wiz-focus-skip", "Welcome", New WizardStep() {wizStep},
                                                Function(v, ct) Task.FromResult(DraftResult.Applied)) With {
                    .Draft = New DraftValues()
                }
                Dim wizDlg = KitDialogs.Build(wizSpec, host)
                wizDlg.Left = -20000
                wizDlg.Top = -20000
                wizDlg.ShowActivated = False
                wizDlg.Show()
                Try
                    ListTestHost.Pump(wizDlg.Dispatcher)
                    Dim wizView = Assert.IsType(Of WizardView)(wizDlg.View)
                    Assert.IsType(Of ComboBox)(wizView.InitialFocus)
                Finally
                    If wizDlg.IsLoaded Then wizDlg.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Centered_size_to_content_dialog_reclamps_inside_work_area_when_expanding_to_max_height()
        ' Pure geometry: FMSWIN-1048 repro (100%), 150% DPI, center-below-bottom, width overflow,
        ' taller-than-work, negative secondary monitor, and off-screen test host.
        Assert.Equal(New Int32Rect(640, 103, 640, 929),
                     KitDialog.ClampRectToWorkArea(New Int32Rect(640, 172, 640, 929), New Int32Rect(0, 0, 1920, 1032)))
        Assert.Equal(New Int32Rect(480, 101, 960, 907),
                     KitDialog.ClampRectToWorkArea(New Int32Rect(480, 154, 960, 907), New Int32Rect(0, 0, 1920, 1008)))
        Assert.Equal(New Int32Rect(640, 132, 640, 900),
                     KitDialog.ClampRectToWorkArea(New Int32Rect(640, 750, 640, 900), New Int32Rect(0, 0, 1920, 1032)))
        Assert.Equal(New Int32Rect(1120, 100, 800, 500),
                     KitDialog.ClampRectToWorkArea(New Int32Rect(1400, 100, 800, 500), New Int32Rect(0, 0, 1920, 1032)))
        Assert.Equal(New Int32Rect(300, 0, 640, 900),
                     KitDialog.ClampRectToWorkArea(New Int32Rect(300, 100, 640, 900), New Int32Rect(0, 0, 1280, 672)))
        Assert.Equal(New Int32Rect(-1280, -977, 640, 929),
                     KitDialog.ClampRectToWorkArea(New Int32Rect(-1280, -900, 640, 929), New Int32Rect(-1920, -1080, 1920, 1032)))
        Assert.Equal(New Int32Rect(-20000, -20000, 640, 688),
                     KitDialog.ClampRectToWorkArea(New Int32Rect(-20000, -20000, 640, 688), New Int32Rect(0, 0, 1920, 1032)))

        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim work As New Int32Rect(0, 0, 1920, 1032)
                Dim moved As New List(Of Int32Rect)()
                Dim topPx As Integer = 172
                Dim expandedRows As New List(Of SettingBase)()
                For i As Integer = 1 To 40
                    Dim idx As String = i.ToString(CultureInfo.InvariantCulture)
                    expandedRows.Add(New InfoSetting("item_" & idx, "Item " & idx) With {
                        .Value = Function() "Preview row detail line for work-area clamping check."
                    })
                Next
                Dim mainGroup As New SettingGroup("main", "Main") With {
                    .Collapsible = False,
                    .Rows = New SettingBase() {
                        New TextSetting("name", "Name") With {.Read = Function() "Test"}
                    }
                }
                Dim extraGroup As New SettingGroup("preview", "Preview") With {
                    .Collapsible = True,
                    .InitiallyOpen = False,
                    .Rows = expandedRows.ToArray()
                }
                Dim spec As New EditorDialog("ed-reclamp", "Expand", New SettingGroup() {mainGroup, extraGroup},
                                             Function(v, ct) Task.FromResult(DraftResult.Applied)) With {
                    .Draft = New DraftValues(),
                    .Width = DialogWidth.Wide,
                    .Flow = GroupFlow.OneColumn
                }
                Dim dlg = KitDialogs.Build(spec, host)
                dlg.WindowStartupLocation = WindowStartupLocation.Manual
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.ShowActivated = False
                dlg.WorkAreaReader = Function(hwnd) work
                dlg.WindowRectReader = Function(hwnd)
                                           Dim s As Double = ShellNative.DpiScaleOf(hwnd)
                                           Dim wPx As Integer = Math.Max(1, CInt(Math.Round(dlg.ActualWidth * s)))
                                           Dim hPx As Integer = Math.Max(1, CInt(Math.Round(dlg.ActualHeight * s)))
                                           Return New Int32Rect(640, topPx, wPx, hPx)
                                       End Function
                dlg.WindowMover = Sub(hwnd, rect)
                                      topPx = rect.Y
                                      moved.Add(rect)
                                  End Sub
                dlg.Show()
                Try
                    ListTestHost.Pump(dlg.Dispatcher)
                    Assert.Equal(SizeToContent.Height, dlg.SizeToContent)
                    Dim s As Double = ShellNative.DpiScaleOf(New WindowInteropHelper(dlg).Handle)
                    Dim beforeH As Integer = CInt(Math.Round(dlg.ActualHeight * s))
                    topPx = Math.Max(work.Y, (work.Height - beforeH) \ 2)
                    moved.Clear()

                    Dim view = Assert.IsType(Of EditorView)(dlg.View)
                    Dim previewGroup = view.RowsControl.Stack.FindGroup("preview")
                    Assert.NotNull(previewGroup)
                    previewGroup.OpenForVisit()
                    ListTestHost.Pump(dlg.Dispatcher)

                    Dim afterH As Integer = CInt(Math.Round(dlg.ActualHeight * s))
                    Assert.True(afterH > beforeH, "Expected expanding preview group to increase dialog height.")
                    Assert.NotEmpty(moved)
                    Assert.True(topPx >= work.Y, "Dialog top moved above work area.")
                    Assert.True(topPx + afterH <= work.Y + work.Height, "Dialog bottom remained past work area.")
                Finally
                    If dlg.IsLoaded Then dlg.Close()
                End Try
            End Sub)
    End Sub

End Class
