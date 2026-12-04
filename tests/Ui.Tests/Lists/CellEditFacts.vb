Option Strict On

Imports System.Threading.Tasks
Imports System.Windows.Automation
Imports System.Windows.Automation.Peers
Imports System.Windows.Controls
Imports System.Windows.Input
Imports Fms.UiKit.Controls
Imports Fms.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class CellEditFacts

    <Fact>
    Public Sub Text_cell_edit_validates_commits_and_cancels_cleanly()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim data = ListFixtures.Rows(5)
                Dim ran As New List(Of String)()
                Dim spec = ListFixtures.Editable(data, ran)
                spec.DefaultSort = Nothing
                Dim list As New KitList(spec, New FixtureSession(), Nothing, host)
                Dim win = ListTestHost.Show(list, 900, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    list.Selection.[Select]({"op00001"})
                    ListTestHost.Pump(win.Dispatcher)

                    list.TriggerKeyForTest(Key.F2)
                    ListTestHost.Pump(win.Dispatcher)

                    Assert.True(list.CellEditor.IsEditing)
                    Assert.NotNull(list.CellEditor.ActiveTextBox)
                    Assert.Equal(data(1).Name, list.CellEditor.ActiveTextBox.Text)

                    ' Empty name is refused and keeps editor open
                    list.CellEditor.ActiveTextBox.Text = ""
                    Dim emptyCommit = list.CellEditor.CommitAsync()
                    ListTestHost.WaitFor(emptyCommit, win.Dispatcher)
                    Assert.False(emptyCommit.Result)
                    Assert.True(list.CellEditor.IsEditing)
                    Assert.Equal("Введите название.", list.CellEditor.ActiveError)

                    ' Escape restores without load
                    list.CellEditor.Cancel()
                    Assert.False(list.CellEditor.IsEditing)
                    Assert.Equal("Копирование фото 2", list.Core.Rows(1).Cell("name").Text)

                    ' Valid text commits and updates row
                    list.BeginEdit("op00001", "name")
                    list.CellEditor.ActiveTextBox.Text = "Новое имя операции"
                    Dim okCommit = list.CellEditor.CommitAsync()
                    ListTestHost.WaitFor(okCommit, win.Dispatcher)
                    Assert.True(okCommit.Result)
                    Assert.False(list.CellEditor.IsEditing)
                    Assert.Equal("Новое имя операции", list.Core.Rows(1).Cell("name").Text)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Shortcut_cell_ignores_modifier_only_and_commits_chord()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim data = ListFixtures.Rows(5)
                Dim ran As New List(Of String)()
                Dim spec = ListFixtures.Editable(data, ran)
                spec.DefaultSort = Nothing
                Dim list As New KitList(spec, New FixtureSession(), Nothing, host)
                Dim win = ListTestHost.Show(list, 900, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    list.Selection.[Select]({"op00002"})
                    list.BeginEdit("op00002", "id")
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.True(list.CellEditor.IsEditing)

                    Dim modOnly = list.CellEditor.HandleShortcutKeyAsync(Key.LeftCtrl, ModifierKeys.Control)
                    ListTestHost.WaitFor(modOnly, win.Dispatcher)
                    Assert.False(modOnly.Result)
                    Assert.True(list.CellEditor.IsEditing)

                    Dim chordTask = list.CellEditor.HandleShortcutKeyAsync(Key.K, ModifierKeys.Control Or ModifierKeys.Shift)
                    ListTestHost.WaitFor(chordTask, win.Dispatcher)
                    Assert.True(chordTask.Result)
                    Assert.False(list.CellEditor.IsEditing)
                    Assert.Contains("shortcut:op00002:Ctrl+Shift+K", ran)
                    Assert.Equal("op00002", list.Selection.CursorKey)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Choice_cell_edit_combo_items_announce_visible_text()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim data = ListFixtures.Rows(3)
                Dim ran As New List(Of String)()
                Dim spec = ListFixtures.Operations(data, ran)
                spec.DefaultSort = Nothing
                Dim nameCol = spec.Columns.First(Function(c) c.Id = "name")
                nameCol.Editor = New ChoiceCellEditor(Of FixtureOperation) With {
                    .Choices = Function(r) New ChoiceItem() {
                        New ChoiceItem("c1", "First choice"),
                        New ChoiceItem("c2", "Second choice")
                    },
                    .Selected = Function(r) "c1",
                    .Commit = Function(r, val) Task.FromResult(Of String)(Nothing)
                }

                Dim list As New KitList(spec, New FixtureSession(), Nothing, host)
                Dim win = ListTestHost.Show(list, 900, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    list.Selection.[Select]({"op00001"})
                    list.BeginEdit("op00001", "name")
                    ListTestHost.Pump(win.Dispatcher)

                    Dim combo = list.CellEditor.ActiveComboBox
                    Assert.NotNull(combo)
                    Try
                        Dim expected As String() = {"First choice", "Second choice"}
                        For i As Integer = 0 To expected.Length - 1
                            Dim item = TryCast(combo.ItemContainerGenerator.ContainerFromIndex(i), ComboBoxItem)
                            Assert.NotNull(item)
                            Assert.Equal(expected(i), AutomationProperties.GetName(item))
                            Dim itemPeer = UIElementAutomationPeer.CreatePeerForElement(item)
                            Assert.NotNull(itemPeer)
                            Assert.Equal(expected(i), itemPeer.GetName())
                        Next
                    Finally
                        list.CellEditor.Cancel()
                        ListTestHost.Pump(win.Dispatcher)
                    End Try
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

End Class
