Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading.Tasks

''' <summary>
''' The phone-code hand-over of spec 227 (ticket FMSWIN-0400, slice 11-B1; moved from the main window): a code
''' read by a scan, a paste or a file goes to the viewer over the mirror-image wake; the fallback is the clipboard
''' door with its privacy markers - never a second importer in this program. The code is never logged. The
''' caller shows the sentence <see cref="OutcomeText"/> gives; this class shows nothing.
''' </summary>
Friend NotInheritable Class PhoneCodeHandOver

    Private ReadOnly _viewerExePath As Func(Of String)

    Friend Sub New(viewerExePath As Func(Of String))
        _viewerExePath = viewerExePath
    End Sub

    ''' <summary>Hands the trimmed code to the viewer, off the calling thread.</summary>
    Friend Function RelayAsync(code As String) As Task(Of PhoneCodeRelay.RelayOutcome)
        Dim payload As String = If(code, "").Trim()
        Return Task.Run(Function() New PhoneCodeRelay(_viewerExePath).RelayCode(payload))
    End Function

    ''' <summary>The one sentence that says what became of the code.</summary>
    Friend Shared Function OutcomeText(outcome As PhoneCodeRelay.RelayOutcome) As String
        Select Case outcome
            Case PhoneCodeRelay.RelayOutcome.Delivered
                Return Localization.T("Код передан: подтвердите добавление в окне Fast Media Sorter.")
            Case PhoneCodeRelay.RelayOutcome.NoViewer
                Return Localization.T("Fast Media Sorter не найден на этом компьютере. Код помещён в буфер обмена - установите программу и вставьте код через «Импорт из буфера» в панели ресурсов.")
            Case Else
                Return Localization.T("Не удалось передать код: Fast Media Sorter старой версии или не ответил. Код помещён в буфер обмена - вставьте его через «Импорт из буфера» в панели ресурсов.")
        End Select
    End Function

    ''' <summary>False when the clipboard is held by another program (the caller then says
    ''' «Буфер обмена занят другой программой»).</summary>
    Friend Shared Function ClipboardFallback(code As String) As Boolean
        Return SecureClipboard.SetSecret(If(code, "").Trim())
    End Function

    Friend Shared Function ClipboardBusyText() As String
        Return Localization.T("Буфер обмена занят другой программой")
    End Function

End Class
