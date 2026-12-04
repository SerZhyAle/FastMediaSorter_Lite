Option Strict On

Imports System.Windows.Controls
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class SecretDialogFacts

    <Fact>
    Public Sub Secret_dialog_uses_PasswordBox_only_validates_and_never_exposes_secret_in_outcome()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim spec = DialogFixtures.ResourcePassword("s3cr3t")
                Dim dlg = KitDialogs.Build(spec, host)
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.ShowActivated = False
                dlg.Show()
                Try
                    Dim view = Assert.IsType(Of SecretView)(dlg.View)
                    Assert.NotNull(KitListBox.FindVisualChild(Of PasswordBox)(view.Content))
                    Assert.Null(KitListBox.FindVisualChild(Of TextBox)(view.Content))

                    view.SecretBox.Password = "wrong"
                    Dim wrongTask = dlg.PressAnswerForTestAsync("ok")
                    ListTestHost.WaitFor(wrongTask, dlg.Dispatcher)
                    Assert.Null(wrongTask.Result)
                    Assert.Equal("Пароль не подходит.", view.ErrorMessage)

                    view.SecretBox.Password = "s3cr3t"
                    Dim okTask = dlg.PressAnswerForTestAsync("ok")
                    ListTestHost.WaitFor(okTask, dlg.Dispatcher)
                    Assert.NotNull(okTask.Result)
                    Assert.True(okTask.Result.IsAffirmative)
                    Assert.Null(okTask.Result.Values)
                    Assert.Null(okTask.Result.Picked)
                Finally
                    If dlg.IsLoaded Then dlg.Close()
                End Try

                ' Confirm mismatch never calls Check
                Dim checkCalled As Boolean = False
                Dim confirmSpec As New SecretDialog(
                    "confirm-secret", "New PIN", "Enter new PIN",
                    Function(secret, cancel)
                        checkCalled = True
                        Return Threading.Tasks.Task.FromResult(Of String)(Nothing)
                    End Function) With {.Confirm = True}
                Dim dlg2 = KitDialogs.Build(confirmSpec, host)
                dlg2.Left = -20000
                dlg2.Top = -20000
                dlg2.ShowActivated = False
                dlg2.Show()
                Try
                    Dim v2 = Assert.IsType(Of SecretView)(dlg2.View)
                    v2.SecretBox.Password = "1234"
                    v2.ConfirmSecretBox.Password = "5678"
                    Dim mismatch = dlg2.PressAnswerForTestAsync("ok")
                    ListTestHost.WaitFor(mismatch, dlg2.Dispatcher)
                    Assert.Null(mismatch.Result)
                    Assert.False(checkCalled)
                    Assert.Equal(host.Strings.SecretMismatch, v2.ErrorMessage)
                Finally
                    If dlg2.IsLoaded Then dlg2.Close()
                End Try
            End Sub)
    End Sub

End Class
