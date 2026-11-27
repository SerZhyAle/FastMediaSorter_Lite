#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Windows.Forms
Imports Fms.UiKit.Model

''' <summary>Today's Ask entry points on kit frames (KIT_API.md 5.6). Names only types both programs compile:
''' AskSpec, PromptSpec, AskRules - never AskSpecs, AskDialogs or ManagerBox.</summary>
Friend NotInheritable Class KitAsk
    Private Sub New()
    End Sub

    Friend Shared Function ToQuestion(spec As AskSpec) As QuestionDialog
        Return KitAskConvert.ToQuestion(spec)
    End Function

    Friend Shared Function ToEditor(spec As PromptSpec) As EditorDialog
        Return KitAskConvert.ToEditor(spec)
    End Function

    Friend Shared Function Choose(owner As IWin32Window, spec As AskSpec) As Integer
        Return KitAskConvert.IndexOf(spec, KitDialogHost.Show(owner, KitAskConvert.ToQuestion(spec)))
    End Function

    Friend Shared Function Prompt(owner As IWin32Window, spec As PromptSpec) As String
        If spec.IsPassword Then
            Dim accepted As String = Nothing
            Dim outcome = KitDialogHost.Show(owner, KitAskConvert.ToSecret(spec, Sub(text) accepted = text))
            Return If(outcome IsNot Nothing AndAlso outcome.IsAffirmative, accepted, Nothing)
        End If
        Dim result = KitDialogHost.Show(owner, KitAskConvert.ToEditor(spec))
        If result Is Nothing OrElse Not result.IsAffirmative Then Return Nothing
        Return result.Values.Get(Of String)(KitAskConvert.PromptRowId)
    End Function
End Class
#End If
