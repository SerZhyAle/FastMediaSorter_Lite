Option Strict On

Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Input
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows
Imports Xunit

''' <summary>FMSWIN-1153: a shortcut captured in an EditorDialog is saved, and the well owns Enter and Esc while it listens.</summary>
<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class ShortcutEditorFacts

    Private Shared Function ChordA() As KeyChord
        Return New KeyChord With {.VirtualKey = &H41, .Control = True}
    End Function

    Private Shared Sub WithEditor(warning As String,
                                  body As Action(Of KitDialog, ShortcutRowModel, ShortcutBox, List(Of Boolean), Func(Of String)))
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim captures As New List(Of Boolean)()
                Dim saved As String = Nothing
                Dim setting As New ShortcutSetting("sc", "Key") With {
                    .Read = Function() "Ctrl+S",
                    .Format = Function(ch) "Ctrl+A",
                    .Check = Function(combo) warning,
                    .CaptureChanged = Sub(on_) captures.Add(on_)
                }
                Dim group As New SettingGroup("g", "") With {.Collapsible = False, .Rows = New SettingBase() {setting}}
                Dim spec As New EditorDialog("sc_editor", "Shortcut", New SettingGroup() {group},
                    Function(values As DraftValues, ct As CancellationToken)
                        saved = values.Get(Of String)("sc")
                        Return Task.FromResult(DraftResult.Applied)
                    End Function)

                Dim dlg = KitDialogs.Build(spec, host)
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.Show()
                Try
                    ListTestHost.Pump(dlg.Dispatcher)
                    Dim view = Assert.IsType(Of EditorView)(dlg.View)
                    Dim model As ShortcutRowModel = DirectCast(view.RowsControl.Stack.FindGroup("g").Find("sc"), ShortcutRowModel)
                    model.BeginCapture()
                    ListTestHost.Pump(dlg.Dispatcher)
                    Dim box As ShortcutBox = KitListBox.FindVisualChild(Of ShortcutBox)(view.RowsControl)
                    Assert.NotNull(box)
                    box.Focus()
                    body(dlg, model, box, captures, Function() saved)
                Finally
                    If dlg.IsLoaded Then dlg.Close()
                End Try
            End Sub)
    End Sub

    Private Shared Sub Press(box As ShortcutBox, key As Key)
        Assert.True(box.IsKeyboardFocused, "The well must hold the keyboard focus for the dialog to see it.")
        Dim args As New KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(box), 0, key) With {
            .RoutedEvent = Keyboard.PreviewKeyDownEvent
        }
        box.RaiseEvent(args)
    End Sub

    Private Shared Sub Save(dlg As KitDialog)
        Dim answer = dlg.PressAnswerForTestAsync("save")
        ListTestHost.WaitFor(answer, dlg.Dispatcher)
        Assert.NotNull(answer.Result)
    End Sub

    <Fact>
    Public Sub One_clean_chord_is_taken_at_once_and_OK_saves_it()
        WithEditor(Nothing,
            Sub(dlg, model, box, captures, saved)
                model.TakeChord(ChordA())
                Assert.False(model.IsCapturing)
                Assert.Equal(New Boolean() {True, False}, captures.ToArray())
                Save(dlg)
                Assert.Equal("Ctrl+A", saved())
            End Sub)
    End Sub

    <Fact>
    Public Sub Warned_chord_stays_open_and_Enter_confirms_it_without_pressing_OK()
        WithEditor("Already used",
            Sub(dlg, model, box, captures, saved)
                model.TakeChord(ChordA())
                Assert.True(model.IsCapturing)
                Press(box, Key.Enter)
                ListTestHost.Pump(dlg.Dispatcher)
                Assert.True(dlg.IsLoaded)
                Assert.Null(saved())
                Assert.False(model.IsCapturing)
                Assert.Equal("Ctrl+A", model.Shown)
            End Sub)
    End Sub

    <Fact>
    Public Sub Escape_cancels_the_capture_and_keeps_the_dialog_open()
        WithEditor("Already used",
            Sub(dlg, model, box, captures, saved)
                model.TakeChord(ChordA())
                Press(box, Key.Escape)
                ListTestHost.Pump(dlg.Dispatcher)
                Assert.True(dlg.IsLoaded)
                Assert.False(model.IsCapturing)
                Assert.Equal("Ctrl+S", model.Shown)
                Assert.Equal(New Boolean() {True, False}, captures.ToArray())
            End Sub)
    End Sub

    <Fact>
    Public Sub A_new_chord_takes_the_refusal_line_away()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim setting As New ShortcutSetting("sc", "Key") With {
                    .Read = Function() "Ctrl+S",
                    .Format = Function(ch) "Ctrl+A"
                }
                Dim group As New SettingGroup("g", "") With {.Collapsible = False, .Rows = New SettingBase() {setting}}
                Dim spec As New EditorDialog("sc_refused", "Shortcut", New SettingGroup() {group},
                    Function(values As DraftValues, ct As CancellationToken)
                        Return Task.FromResult(DraftResult.Refused("Taken", "sc"))
                    End Function)

                Dim dlg = KitDialogs.Build(spec, host)
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.Show()
                Try
                    ListTestHost.Pump(dlg.Dispatcher)
                    Dim view = Assert.IsType(Of EditorView)(dlg.View)
                    Dim model As ShortcutRowModel = DirectCast(view.RowsControl.Stack.FindGroup("g").Find("sc"), ShortcutRowModel)
                    ListTestHost.WaitFor(dlg.PressAnswerForTestAsync("save"), dlg.Dispatcher)
                    Assert.Equal("Taken", dlg.LineText)
                    model.BeginCapture()
                    model.TakeChord(ChordA())
                    Assert.Equal("", dlg.LineText)
                Finally
                    If dlg.IsLoaded Then dlg.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Closing_the_dialog_ends_the_capture()
        WithEditor(Nothing,
            Sub(dlg, model, box, captures, saved)
                dlg.Close()
                ListTestHost.Pump(dlg.Dispatcher)
                Assert.False(model.IsCapturing)
                Assert.Equal(New Boolean() {True, False}, captures.ToArray())
            End Sub)
    End Sub

End Class
