Option Strict On

Imports System.Reflection
Imports System.Security
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation.Peers
Imports System.Windows.Automation.Provider
Imports System.Windows.Controls
Imports System.Windows.Media
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows
Imports Ui.Tests.Fixtures
Imports Ui.Tests.Rows
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class PickFacts

    <Fact>
    Public Sub Path_secret_pick_and_shortcut_enforce_validation_security_and_capture_rules()
        Sta.Run(
            Sub()
                Dim pathVal As String = ""
                Dim pathWrites As Integer = 0
                Dim hasSecret As Boolean = False
                Dim secretWritten As String = Nothing
                Dim secretCleared As Integer = 0
                Dim pickedVal As String = "one"
                Dim pickWrites As Integer = 0
                Dim shortcutVal As String = "Ctrl+S"
                Dim shortcutWrites As Integer = 0

                Dim grp As New SettingGroup("g1", "Paths & keys") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New PathSetting("p1", "Folder") With {
                            .PathKind = PathKind.Folder,
                            .MustExist = True,
                            .Read = Function() pathVal,
                            .Write = Sub(v)
                                         pathWrites += 1
                                         pathVal = v
                                     End Sub
                        },
                        New SecretSetting("sec1", "PIN") With {
                            .HasValue = Function() hasSecret,
                            .Write = Sub(s)
                                         secretWritten = s
                                         hasSecret = True
                                     End Sub,
                            .Clear = Sub()
                                         secretCleared += 1
                                         hasSecret = False
                                     End Sub
                        },
                        New PickSetting(Of String)("pk1", "Target") With {
                            .Read = Function() pickedVal,
                            .Write = Sub(v)
                                         pickWrites += 1
                                         pickedVal = v
                                     End Sub,
                            .Display = Function(v) If(v, ""),
                            .Parse = Nothing,
                            .Pickers = New ValuePicker(Of String)() {
                                New ValuePicker(Of String)("p_a", "Pick A", Function(sess, cur) Task.FromResult(Of String)(Nothing)),
                                New ValuePicker(Of String)("p_b", "Pick B", Function(sess, cur) Task.FromResult("two")),
                                New ValuePicker(Of String)("p_c", "Pick C", Function(sess, cur) Task.FromResult("three"))
                            }
                        },
                        New ShortcutSetting("sc1", "Save key") With {
                            .Read = Function() shortcutVal,
                            .Write = Sub(v)
                                         shortcutWrites += 1
                                         shortcutVal = v
                                     End Sub,
                            .Format = Function(ch) If(ch.VirtualKey = &H41, "Ctrl+A", ""),
                            .Check = Function(combo) If(combo = "Ctrl+A", "Already used by Select All", Nothing),
                            .Clear = Sub() shortcutVal = "",
                            .Reset = Sub() shortcutVal = "Ctrl+S"
                        }
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 744.0)

                ' Path MustExist refuses non-existent path without calling Write
                Dim pm As PathRowModel = DirectCast(bench.Groups(0).Find("p1"), PathRowModel)
                pm.Text = "Z:\definitely_does_not_exist_fms_0396"
                pm.CommitEdit()
                Assert.Equal(0, pathWrites)
                Assert.Equal(bench.Host.Strings.PathNotFound, pm.StateText)

                ' Existing folder commits
                Dim existingDir As String = Environment.GetFolderPath(Environment.SpecialFolder.Windows)
                pm.Text = existingDir
                pm.CommitEdit()
                Assert.Equal(1, pathWrites)
                Assert.Equal(existingDir, pathVal)

                ' SecretRowModel exposes no property holding typed secret
                For Each prop As PropertyInfo In GetType(SecretRowModel).GetProperties(BindingFlags.Public Or BindingFlags.Instance Or BindingFlags.DeclaredOnly)
                    Assert.NotEqual(GetType(SecureString), prop.PropertyType)
                    Assert.False(prop.Name.Contains("Password", StringComparison.OrdinalIgnoreCase))
                    Assert.False(prop.Name.Contains("Value", StringComparison.OrdinalIgnoreCase) AndAlso prop.PropertyType Is GetType(String))
                Next

                Dim pb = TryCast(bench.Editor("sec1"), PasswordBox)
                Assert.NotNull(pb)
                Dim peer = UIElementAutomationPeer.CreatePeerForElement(pb)
                Assert.True(peer.IsPassword())

                Dim sm As SecretRowModel = DirectCast(bench.Groups(0).Find("sec1"), SecretRowModel)
                pb.Password = "9876"
                ' WPF's native PasswordBox advertises Value for writing and returns an empty read.
                Dim valueProvider = Assert.IsAssignableFrom(Of IValueProvider)(peer.GetPattern(PatternInterface.Value))
                Assert.Empty(valueProvider.Value)
                sm.CommitSecret(pb)
                Assert.Equal("9876", secretWritten)
                Assert.Equal(0, pb.SecurePassword.Length)
                Assert.True(sm.HasValue)

                sm.ClearSecret()
                Assert.Equal(1, secretCleared)
                Assert.False(sm.HasValue)

                ' Pick row with Parse = Nothing is read-only; 3 pickers -> 1 direct + 2 overflow
                Dim pkBox = TryCast(bench.Editor("pk1"), TextBox)
                Assert.NotNull(pkBox)
                Assert.True(pkBox.IsReadOnly)
                Dim pkModel As PickRowModel = DirectCast(bench.Groups(0).Find("pk1"), PickRowModel)
                Assert.Single(pkModel.DirectPickers)
                Assert.Equal(2, pkModel.OverflowPickers.Count)
                Assert.True(pkModel.HasOverflowPickers)
                pkModel.DirectPickers(0).Run.Invoke().GetAwaiter().GetResult()
                Assert.Equal(0, pickWrites)

                ' Shortcut capture: empty Format continues capture; Check shows warning; Esc cancels; Enter commits once
                Dim scModel As ShortcutRowModel = DirectCast(bench.Groups(0).Find("sc1"), ShortcutRowModel)
                scModel.BeginCapture()
                Assert.True(scModel.IsCapturing)
                scModel.TakeChord(New KeyChord With {.VirtualKey = &H99})
                Assert.True(scModel.IsCapturing)
                Assert.Equal("Ctrl+S", scModel.Shown)

                scModel.TakeChord(New KeyChord With {.VirtualKey = &H41, .Control = True})
                Assert.Equal("Ctrl+A", scModel.Shown)
                Assert.Equal("Already used by Select All", scModel.StateText)
                Assert.Equal(Tone.Warning, scModel.StateTone)

                scModel.CancelCapture()
                Assert.False(scModel.IsCapturing)
                Assert.Equal("Ctrl+S", shortcutVal)
                Assert.Equal(0, shortcutWrites)

                scModel.BeginCapture()
                scModel.TakeChord(New KeyChord With {.VirtualKey = &H41, .Control = True})
                scModel.AcceptPending()
                Assert.Equal(1, shortcutWrites)
                Assert.Equal("Ctrl+A", shortcutVal)
            End Sub)
    End Sub

    <Fact>
    Public Sub Pick_row_keeps_unparsed_text_refused_across_save_until_resolved_or_reverted()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()

                ' 1. EditorDialog save path: unparsed text stays refused across repeated Save clicks until changed back
                Dim saveCalls1 As Integer = 0
                Dim savedValue1 As String = Nothing
                Dim setting1 As New PickSetting(Of String)("pk_parse", "Target") With {
                    .Read = Function() "D:\Allowed",
                    .Display = Function(v) If(v, ""),
                    .Parse = Function(t) If(t = "D:\Allowed" OrElse t = "D:\Other", t, Nothing),
                    .Pickers = New ValuePicker(Of String)() {
                        New ValuePicker(Of String)("p_other", "Other", Function(s, cur) Task.FromResult(Of String)("D:\Other"))
                    }
                }
                Dim grp1 As New SettingGroup("g1", "Destination") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {setting1}
                }
                Dim spec1 As New EditorDialog("pick-unparsed", "Target", New SettingGroup() {grp1},
                    Function(values, cancel)
                        saveCalls1 += 1
                        savedValue1 = values.Get(Of String)("pk_parse")
                        Return Task.FromResult(DraftResult.Applied)
                    End Function)
                Dim dlg1 = KitDialogs.Build(spec1, host)
                dlg1.Left = -20000
                dlg1.Top = -20000
                dlg1.ShowActivated = False
                dlg1.Show()
                Try
                    ListTestHost.Pump(dlg1.Dispatcher)
                    Dim view = Assert.IsType(Of EditorView)(dlg1.View)
                    Dim tb = view.FindRowTextBox("pk_parse")
                    Assert.NotNull(tb)
                    Dim row = DirectCast(view.RowsControl.Stack.FindRow("pk_parse"), PickRowModel)

                    tb.Text = "nowhere"
                    ListTestHost.Pump(dlg1.Dispatcher)
                    Dim save1 = dlg1.PressAnswerForTestAsync("save")
                    ListTestHost.WaitFor(save1, dlg1.Dispatcher)
                    Assert.Null(save1.Result)
                    Assert.Equal(0, saveCalls1)
                    Assert.True(row.IsRefused)
                    Assert.Equal(host.Strings.ValueNotUnderstood, row.StateText)
                    Assert.Equal("nowhere", row.Text)

                    Dim save2 = dlg1.PressAnswerForTestAsync("save")
                    ListTestHost.WaitFor(save2, dlg1.Dispatcher)
                    Assert.Null(save2.Result)
                    Assert.Equal(0, saveCalls1)
                    Assert.True(row.IsRefused)

                    tb.Text = "D:\Allowed"
                    ListTestHost.Pump(dlg1.Dispatcher)
                    Dim save3 = dlg1.PressAnswerForTestAsync("save")
                    ListTestHost.WaitFor(save3, dlg1.Dispatcher)
                    Assert.NotNull(save3.Result)
                    Assert.True(save3.Result.IsAffirmative)
                    Assert.Equal(1, saveCalls1)
                    Assert.Equal("D:\Allowed", savedValue1)
                    Assert.False(row.IsRefused)
                Finally
                    If dlg1.IsLoaded Then dlg1.Close()
                End Try

                ' 2. EditorDialog resolving to a new valid value after refusal
                Dim saveCalls2 As Integer = 0
                Dim savedValue2 As String = Nothing
                Dim setting2 As New PickSetting(Of String)("pk_parse", "Target") With {
                    .Read = Function() "D:\Allowed",
                    .Display = Function(v) If(v, ""),
                    .Parse = Function(t) If(t = "D:\Allowed" OrElse t = "D:\Other", t, Nothing),
                    .Pickers = New ValuePicker(Of String)() {
                        New ValuePicker(Of String)("p_other", "Other", Function(s, cur) Task.FromResult(Of String)("D:\Other"))
                    }
                }
                Dim grp2 As New SettingGroup("g2", "Destination") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {setting2}
                }
                Dim spec2 As New EditorDialog("pick-resolve", "Target", New SettingGroup() {grp2},
                    Function(values, cancel)
                        saveCalls2 += 1
                        savedValue2 = values.Get(Of String)("pk_parse")
                        Return Task.FromResult(DraftResult.Applied)
                    End Function)
                Dim dlg2 = KitDialogs.Build(spec2, host)
                dlg2.Left = -20000
                dlg2.Top = -20000
                dlg2.ShowActivated = False
                dlg2.Show()
                Try
                    ListTestHost.Pump(dlg2.Dispatcher)
                    Dim view2 = Assert.IsType(Of EditorView)(dlg2.View)
                    Dim tb2 = view2.FindRowTextBox("pk_parse")
                    Assert.NotNull(tb2)

                    tb2.Text = "nowhere"
                    ListTestHost.Pump(dlg2.Dispatcher)
                    Dim badSave = dlg2.PressAnswerForTestAsync("save")
                    ListTestHost.WaitFor(badSave, dlg2.Dispatcher)
                    Assert.Null(badSave.Result)
                    Assert.Equal(0, saveCalls2)

                    tb2.Text = "D:\Other"
                    ListTestHost.Pump(dlg2.Dispatcher)
                    Dim goodSave = dlg2.PressAnswerForTestAsync("save")
                    ListTestHost.WaitFor(goodSave, dlg2.Dispatcher)
                    Assert.NotNull(goodSave.Result)
                    Assert.True(goodSave.Result.IsAffirmative)
                    Assert.Equal(1, saveCalls2)
                    Assert.Equal("D:\Other", savedValue2)
                Finally
                    If dlg2.IsLoaded Then dlg2.Close()
                End Try

                ' 3. DraftSession direct ApplyAsync, non-round-tripping Display changed back, picker recovery, CancelEdit
                Dim applyCalls As Integer = 0
                Dim storedDraft As String = "display-only"
                Dim session As New FakeSession()
                Dim draftSet As New DraftSet("s1", "Apply",
                    Function(vals)
                        applyCalls += 1
                        storedDraft = vals.Get(Of String)("pk_draft")
                        Return Task.FromResult(DraftResult.Applied)
                    End Function)
                Dim draftPick As New PickSetting(Of String)("pk_draft", "Target") With {
                    .Apply = ApplyMode.Draft,
                    .DraftSet = "s1",
                    .Read = Function() storedDraft,
                    .Display = Function(v) If(v = "display-only", "Display Only", If(v, "")),
                    .Parse = Function(t) If(t = "D:\Other", t, Nothing),
                    .Pickers = New ValuePicker(Of String)() {
                        New ValuePicker(Of String)("p_other", "Other", Function(s, cur) Task.FromResult(Of String)("D:\Other"))
                    }
                }
                Dim draftGrp As New SettingGroup("g3", "Draft") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {draftPick}
                }
                Dim scope As New RowScope(host, session, "draft")
                Dim ds As New DraftSession(New DraftSet() {draftSet}, scope)
                scope.Drafts = ds
                Dim stack As GroupStack = Nothing
                scope.Reevaluate = Sub() If stack IsNot Nothing Then stack.Reevaluate()
                stack = New GroupStack(New SettingGroup() {draftGrp}, scope, Nothing)
                stack.Refresh()

                Dim pickRow = DirectCast(stack.FindRow("pk_draft"), PickRowModel)
                pickRow.Text = "nowhere"
                Assert.False(ds.ApplyAsync("s1").GetAwaiter().GetResult())
                Assert.Equal(0, applyCalls)
                Assert.True(pickRow.IsRefused)
                Assert.Equal(host.Strings.ValueNotUnderstood, pickRow.StateText)

                pickRow.Text = "Display Only"
                pickRow.CommitEdit()
                Assert.False(pickRow.IsRefused)
                Assert.True(pickRow.Revalidate())

                pickRow.Text = "nowhere"
                pickRow.CommitEdit()
                Assert.True(pickRow.IsRefused)
                pickRow.DirectPickers(0).Run.Invoke().GetAwaiter().GetResult()
                Assert.False(pickRow.IsRefused)
                Assert.Equal("D:\Other", pickRow.Text)
                Assert.True(ds.ApplyAsync("s1").GetAwaiter().GetResult())
                Assert.Equal(1, applyCalls)

                pickRow.Text = "nowhere"
                pickRow.CommitEdit()
                Assert.True(pickRow.IsRefused)
                pickRow.CancelEdit()
                Assert.False(pickRow.IsRefused)
                Assert.Equal("D:\Other", pickRow.Text)
            End Sub)
    End Sub

    <Fact>
    Public Sub ShortcutBox_splits_chord_keeping_literal_plus_keys()
        Assert.Empty(ShortcutBox.SplitChord(Nothing))
        Assert.Empty(ShortcutBox.SplitChord(""))
        Assert.Empty(ShortcutBox.SplitChord("   "))
        Assert.Equal(New String() {"Right"}, ShortcutBox.SplitChord("Right"))
        Assert.Equal(New String() {"Shift", "PgUp"}, ShortcutBox.SplitChord("Shift+PgUp"))
        Assert.Equal(New String() {"Ctrl", "Shift", "Delete"}, ShortcutBox.SplitChord("Ctrl+Shift+Delete"))
        Assert.Equal(New String() {"+"}, ShortcutBox.SplitChord("+"))
        Assert.Equal(New String() {"Num +"}, ShortcutBox.SplitChord("Num +"))
        Assert.Equal(New String() {"Ctrl", "Num +"}, ShortcutBox.SplitChord("Ctrl+Num +"))
        Assert.Equal(New String() {"Ctrl", "+"}, ShortcutBox.SplitChord("Ctrl++"))
        Assert.Equal(New String() {"Ctrl", "Shift", "Right"}, ShortcutBox.SplitChord("Ctrl + Shift + Right"))
        Assert.Equal(New String() {"Shift", "Num -"}, ShortcutBox.SplitChord("Shift+Num -"))
    End Sub

    <Fact>
    Public Sub ShortcutBox_draws_key_caps_ltr_in_both_directions_and_keeps_prompt_focus_and_peer()
        Sta.Run(
            Sub()
                For Each isRtl As Boolean In New Boolean() {False, True}
                    Dim chordVal As String = "Shift+PgUp"
                    Dim grp As New SettingGroup("g1", "Hotkeys") With {
                        .InitiallyOpen = True,
                        .Rows = New SettingBase() {
                            New ShortcutSetting("sc_caps", "Back 100") With {
                                .Read = Function() chordVal,
                                .Write = Sub(v) chordVal = v,
                                .Format = Function(ch) "Ctrl+K",
                                .Clear = Sub() chordVal = "",
                                .Reset = Sub() chordVal = "Shift+PgUp"
                            }
                        }
                    }

                    Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 744.0, rtl:=isRtl, cultureName:=If(isRtl, "ar", "en"))
                    Dim box As ShortcutBox = Assert.IsType(Of ShortcutBox)(bench.Editor("sc_caps"))
                    Assert.Equal(2, box.KeyCaps.Count)
                    Assert.Equal("Shift", box.KeyCaps(0).Text)
                    Assert.False(box.KeyCaps(0).HasJoiner)
                    Assert.Equal("PgUp", box.KeyCaps(1).Text)
                    Assert.True(box.KeyCaps(1).HasJoiner)

                    Dim capBorders As Border() = RowBench.Descendants(Of Border)(box).
                        Where(Function(b) b.Name <> "OuterFrame" AndAlso b.Child IsNot Nothing AndAlso TypeOf b.Child Is TextBlock).
                        ToArray()
                    Assert.Equal(2, capBorders.Length)
                    For Each cb As Border In capBorders
                        Assert.Equal(18.0, cb.ActualHeight, 1)
                        Assert.True(cb.ActualWidth >= 18.0)
                    Next

                    Dim visibleTexts As TextBlock() = RowBench.Descendants(Of TextBlock)(box).
                        Where(Function(tb) tb.Visibility = Visibility.Visible AndAlso tb.ActualWidth > 0.0 AndAlso Not String.IsNullOrEmpty(tb.Text)).
                        ToArray()
                    Assert.Equal(New String() {"Shift", "+", "PgUp"}, visibleTexts.Select(Function(tb) tb.Text).ToArray())

                    ' Visual X order on screen: Shift < + < PgUp in both LTR and RTL.
                    Dim screenLeft As Func(Of FrameworkElement, Double) =
                        Function(el)
                            Dim r As Rect = el.TransformToAncestor(bench.Root).TransformBounds(New Rect(0.0, 0.0, el.ActualWidth, el.ActualHeight))
                            Return If(isRtl, bench.Root.ActualWidth - r.Right, r.Left)
                        End Function
                    Assert.True(screenLeft(visibleTexts(0)) < screenLeft(visibleTexts(1)))
                    Assert.True(screenLeft(visibleTexts(1)) < screenLeft(visibleTexts(2)))

                    ' Peer stays read-only Edit with chord/prompt value and no leaked cap children.
                    Dim peer = UIElementAutomationPeer.CreatePeerForElement(box)
                    Assert.NotNull(peer)
                    Assert.Equal(AutomationControlType.Edit, peer.GetAutomationControlType())
                    Assert.Empty(peer.GetChildren())
                    Dim vp = Assert.IsAssignableFrom(Of IValueProvider)(peer.GetPattern(PatternInterface.Value))
                    Assert.True(vp.IsReadOnly)
                    Assert.Equal("Shift+PgUp", vp.Value)

                    ' Capture prompt and AccentRing focus frame remain intact when capturing an empty binding.
                    Dim model As ShortcutRowModel = DirectCast(bench.Groups(0).Find("sc_caps"), ShortcutRowModel)
                    model.ClearBinding()
                    model.BeginCapture()
                    bench.Relayout()
                    Dim prompt As TextBlock = TryCast(box.Template.FindName("PART_Prompt", box), TextBlock)
                    Dim outer As Border = TryCast(box.Template.FindName("OuterFrame", box), Border)
                    Assert.NotNull(prompt)
                    Assert.NotNull(outer)
                    Assert.Equal(Visibility.Visible, prompt.Visibility)
                    Assert.Empty(box.KeyCaps)
                    Assert.Equal(bench.Host.Palette().ColorOf("AccentRing"), DirectCast(outer.BorderBrush, SolidColorBrush).Color)
                    Assert.Equal(box.PromptText, vp.Value)
                Next
            End Sub)
    End Sub

    <Fact>
    Public Sub Shortcut_row_hides_reset_button_while_at_default_and_shows_when_changed()
        Sta.Run(
            Sub()
                Dim current As String = "Ctrl+S"
                Dim grp As New SettingGroup("g_sc_def", "Keys") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New ShortcutSetting("sc_def", "Save key") With {
                            .Read = Function() current,
                            .Write = Sub(v) current = v,
                            .Format = Function(ch) If(ch.VirtualKey = &H41, "Ctrl+A", ""),
                            .Clear = Sub() current = "",
                            .Reset = Sub() current = "Ctrl+S",
                            .IsDefault = Function() String.Equals(current, "Ctrl+S", StringComparison.Ordinal)
                        }
                    }
                }

                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 744.0)
                Dim model As ShortcutRowModel = DirectCast(bench.Groups(0).Find("sc_def"), ShortcutRowModel)
                Assert.False(model.CanReset)

                model.BeginCapture()
                model.TakeChord(New KeyChord With {.VirtualKey = &H41, .Control = True})
                model.AcceptPending()
                Assert.True(model.CanReset)

                model.ResetToDefault()
                Assert.False(model.CanReset)
            End Sub)
    End Sub

    <Fact>
    Public Sub Pick_row_stretches_path_input_across_available_width_and_stays_unclipped_when_compact()
        Sta.Run(
            Sub()
                Dim pickedVal As String = "C:\A"
                Dim makeGroup = Function() As SettingGroup
                                    Return New SettingGroup("g_pick_wide", "Paths") With {
                                        .InitiallyOpen = True,
                                        .Flow = GroupFlow.OneColumn,
                                        .Rows = New SettingBase() {
                                            New PickSetting(Of String)("pk_wide", "Source") With {
                                                .LtrValue = True,
                                                .Read = Function() pickedVal,
                                                .Write = Sub(v) pickedVal = v,
                                                .Display = Function(v) If(v, ""),
                                                .Parse = Function(t) t,
                                                .Pickers = New ValuePicker(Of String)() {
                                                    New ValuePicker(Of String)("p_browse", "Browse..", Function(s, cur) Task.FromResult(Of String)(Nothing)),
                                                    New ValuePicker(Of String)("p_res", "Resource..", Function(s, cur) Task.FromResult(Of String)(Nothing)),
                                                    New ValuePicker(Of String)("p_drive", "Drive", Function(s, cur) Task.FromResult(Of String)(Nothing))
                                                }
                                            }
                                        }
                                    }
                                End Function

                ' Wide row: path TextBox stretches well past EditorMaxWidth with no unused right-side whitespace
                Dim wideBench As RowBench = RowBench.Show(New SettingGroup() {makeGroup()}, 744.0, rtl:=False, cultureName:="en")
                Dim wideBox As TextBox = Assert.IsType(Of TextBox)(wideBench.Editor("pk_wide"))
                Dim wideCap As CappedWidth = FindAncestorOfType(Of CappedWidth)(wideBox)
                Assert.NotNull(wideCap)
                Dim wideDirect As Button = RowBench.Descendants(Of Button)(wideCap).
                    Single(Function(b) String.Equals(System.Windows.Automation.AutomationProperties.GetAutomationId(b), "p_browse", StringComparison.Ordinal))
                Dim wideMore As Button = RowBench.Descendants(Of Button)(wideCap).
                    Single(Function(b) String.Equals(b.Name, "PART_MorePickers", StringComparison.Ordinal))

                Dim expectedCap As Double = wideBench.Host.Metrics().EditorMaxWidth
                Assert.True(wideBox.ActualWidth > expectedCap + 1.0,
                    $"Expected wide PickRowModel TextBox ({wideBox.ActualWidth}) to exceed EditorMaxWidth ({expectedCap}).")
                Dim wideCapRect As Rect = wideCap.TransformToAncestor(wideBench.Root).TransformBounds(New Rect(0.0, 0.0, wideCap.ActualWidth, wideCap.ActualHeight))
                Dim wideBoxRect As Rect = wideBox.TransformToAncestor(wideBench.Root).TransformBounds(New Rect(0.0, 0.0, wideBox.ActualWidth, wideBox.ActualHeight))
                Dim wideDirectRect As Rect = wideDirect.TransformToAncestor(wideBench.Root).TransformBounds(New Rect(0.0, 0.0, wideDirect.ActualWidth, wideDirect.ActualHeight))
                Dim wideMoreRect As Rect = wideMore.TransformToAncestor(wideBench.Root).TransformBounds(New Rect(0.0, 0.0, wideMore.ActualWidth, wideMore.ActualHeight))
                Assert.True(wideBoxRect.Right <= wideDirectRect.Left + 1.0,
                    $"Wide TextBox ({wideBoxRect}) overlapped direct picker ({wideDirectRect}).")
                Assert.True(wideDirectRect.Right <= wideMoreRect.Left + 1.0,
                    $"Wide direct picker ({wideDirectRect}) overlapped overflow button ({wideMoreRect}).")
                Assert.True(Math.Abs(wideCapRect.Right - wideMoreRect.Right) <= 1.5,
                    $"Expected overflow button right edge ({wideMoreRect.Right}) to flush with row edge ({wideCapRect.Right}).")

                ' Compact row: TextBox and picker buttons remain visible and unclipped on one row
                Dim compactBench As RowBench = RowBench.Show(New SettingGroup() {makeGroup()}, 420.0, rtl:=False, cultureName:="en")
                Dim compactBox As TextBox = Assert.IsType(Of TextBox)(compactBench.Editor("pk_wide"))
                Dim compactCap As CappedWidth = FindAncestorOfType(Of CappedWidth)(compactBox)
                Assert.NotNull(compactCap)
                Dim compactDirect As Button = RowBench.Descendants(Of Button)(compactCap).
                    Single(Function(b) String.Equals(System.Windows.Automation.AutomationProperties.GetAutomationId(b), "p_browse", StringComparison.Ordinal))
                Dim compactMore As Button = RowBench.Descendants(Of Button)(compactCap).
                    Single(Function(b) String.Equals(b.Name, "PART_MorePickers", StringComparison.Ordinal))
                Assert.True(compactBox.ActualWidth > 0.0, "Compact TextBox collapsed to zero width.")
                Assert.True(compactDirect.ActualWidth > 0.0, "Compact direct picker collapsed.")
                Assert.True(compactMore.ActualWidth > 0.0, "Compact overflow picker collapsed.")
                Dim compactCapRect As Rect = compactCap.TransformToAncestor(compactBench.Root).TransformBounds(New Rect(0.0, 0.0, compactCap.ActualWidth, compactCap.ActualHeight))
                Dim compactMoreRect As Rect = compactMore.TransformToAncestor(compactBench.Root).TransformBounds(New Rect(0.0, 0.0, compactMore.ActualWidth, compactMore.ActualHeight))
                Assert.True(compactMoreRect.Right <= compactCapRect.Right + 1.5,
                    $"Compact overflow button ({compactMoreRect.Right}) clipped past row edge ({compactCapRect.Right}).")
            End Sub)
    End Sub

    Private Shared Function FindAncestorOfType(Of T As DependencyObject)(element As DependencyObject) As T
        Dim cur As DependencyObject = element
        While cur IsNot Nothing
            Dim typed = TryCast(cur, T)
            If typed IsNot Nothing Then Return typed
            cur = VisualTreeHelper.GetParent(cur)
        End While
        Return Nothing
    End Function

End Class
