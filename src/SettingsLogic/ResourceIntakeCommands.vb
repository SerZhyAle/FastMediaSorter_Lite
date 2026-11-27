#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic

' FMSWIN-0393 specs/21 slice 21-A3 (structure 15 item 14): what the intake commands of the resource list decide, moved
' from Resource_List_Panel (OnImportClipboard, ImportAndRefresh). The system dialogs, the clipboard read and the import
' flow's owner window stay with the page: the flow is injected, so this file names no WinForms type.

''' <summary>What an intake came to, as one line for the status row: how many resources were stored, the sentence
''' and whether it is a warning (a success has <see cref="IsWarning"/> False and a non-empty text).</summary>
Friend NotInheritable Class IntakeResult

    Friend Sub New(storedCount As Integer, text As String, isWarning As Boolean)
        Me.StoredCount = storedCount
        Me.Text = If(text, "")
        Me.IsWarning = isWarning
    End Sub

    Friend ReadOnly Property StoredCount As Integer
    Friend ReadOnly Property Text As String
    Friend ReadOnly Property IsWarning As Boolean

End Class

Friend NotInheritable Class ResourceIntakeCommands

    Private Sub New()
    End Sub

    ''' <summary>Runs the import flow over what was read and says how many resources it stored. A count above 0 is
    ''' a success sentence; 0 gives an empty text (the flow has said its own reason, nothing is refilled).</summary>
    ''' <param name="run">The page's <c>Function(r) ResourceImportFlow.Run(owner, r)</c>: it needs a window owner, so it is injected.</param>
    Friend Shared Function Import(read As FmsConfigReadResult,
                                  run As Func(Of FmsConfigReadResult, IReadOnlyList(Of String))) As IntakeResult
        Dim stored As IReadOnlyList(Of String) = If(run Is Nothing, Nothing, run(read))
        Dim count As Integer = If(stored Is Nothing, 0, stored.Count)
        If count > 0 Then
            Return New IntakeResult(count, Localization.TF("Добавлено или обновлено ресурсов: {0}", count), False)
        End If
        Return New IntakeResult(0, "", False)
    End Function

    ''' <summary>The test of "import from the clipboard": nothing read, or an empty clipboard, is a warning - an image
    ''' that held no QR, or too many, carries the decoder's own sentence in <c>Detail</c>; only a clipboard with neither
    ''' text nor a picture gets the generic one. Any other read gives Nothing: go on to <see cref="Import"/>.</summary>
    Friend Shared Function ClipboardRefusal(read As FmsConfigReadResult) As IntakeResult
        If read Is Nothing OrElse (Not read.Succeeded AndAlso read.Failure = FmsConfigFailure.Empty) Then
            Dim sentence As String = If(read IsNot Nothing AndAlso Not String.IsNullOrEmpty(read.Detail), read.Detail,
                                        Localization.T("В буфере обмена нет текста или изображения"))
            Return New IntakeResult(0, sentence, True)
        End If
        Return Nothing
    End Function

End Class
#End If
