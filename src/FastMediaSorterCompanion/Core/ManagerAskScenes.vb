Option Strict On

Imports System.Windows.Forms
Imports Fms.UiKit.Model

Friend NotInheritable Class ManagerAskScenes
    Private Sub New()
    End Sub

    Friend Shared Function All() As DialogScene()
        Return {
            New DialogScene("ask-manager-warning", "ask",
                            Function(state)
                                Dim text = Localization.T("Отозвать это гостевое приглашение?")
                                Dim title = ProductNames.ShareManager
                                Return KitAskConvert.ToQuestion(
                                    ViewerBoxMapping.SpecFor(text, title, MessageBoxButtons.OKCancel,
                                                             MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1),
                                    "ask-manager-warning")
                            End Function) With {.States = {"default"}},
            New DialogScene("ask-manager-error", "ask",
                            Function(state)
                                Dim text = Localization.T("Отозвать это гостевое приглашение?")
                                Dim title = ProductNames.ShareManager
                                Return KitAskConvert.ToQuestion(
                                    ViewerBoxMapping.SpecFor(text, title, MessageBoxButtons.YesNo,
                                                             MessageBoxIcon.Error, MessageBoxDefaultButton.Button2),
                                    "ask-manager-error")
                            End Function) With {.States = {"default"}},
            New DialogScene("ask-manager-info", "ask",
                            Function(state)
                                Dim text = Localization.T("Отозвать это гостевое приглашение?")
                                Dim title = ProductNames.ShareManager
                                Dim spec As New AskSpec(title, text, AskIcon.Info,
                                                        {New AskButton(Localization.T("Закрыть"))}, 0, -1)
                                Return KitAskConvert.ToQuestion(spec, "ask-manager-info")
                            End Function) With {.States = {"default"}}
        }
    End Function
End Class
