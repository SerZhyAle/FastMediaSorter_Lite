Option Strict On

Imports System.Threading.Tasks
Imports Fms.UiKit.Dialogs
Imports Fms.UiKit.Model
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

End Class
