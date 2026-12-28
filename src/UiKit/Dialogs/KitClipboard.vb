Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports System.Threading.Tasks
Imports System.Windows
Imports Sza.ClipboardGuard

Namespace Dialogs

    ''' <summary>Outcome of an asynchronous clipboard write; <see cref="Failure"/> is "" after a success and never
    ''' quotes the written value.</summary>
    Friend Structure ClipboardWriteResult
        Friend ReadOnly Succeeded As Boolean
        Friend ReadOnly Failure As String

        Friend Sub New(succeeded As Boolean, failure As String)
            Me.Succeeded = succeeded
            Me.Failure = If(failure, "")
        End Sub
    End Structure

    ''' <summary>The one door a hand-over value takes onto the clipboard (contract CLIPBOARD-GUARD rules 2 and 6,
    ''' ticket FMSWIN-0463). A secret carries the four <see cref="TransientMarks.Secret"/> privacy formats that tell
    ''' Windows and legacy clipboard viewers to keep it out of clipboard monitors, Win+V history, and the cloud
    ''' clipboard. Interactive UI callers use <see cref="TrySetTextAsync"/> so a stalled previous owner's
    ''' <c>WM_DESTROYCLIPBOARD</c> wait runs on a worker thread instead of freezing the window (FMSWIN-1439).</summary>
    Friend NotInheritable Class KitClipboard

        Private Sub New()
        End Sub

        ''' <summary>The formats every secret carries, each a DWORD 0, matching
        ''' <see cref="ClipboardPrivacy.BuildMarkers"/> order.</summary>
        Friend Shared ReadOnly PrivacyFormats As String() = {
            ClipboardPrivacy.ExcludeFromMonitorFormat,
            ClipboardPrivacy.ViewerIgnoreFormat,
            ClipboardPrivacy.CanIncludeInHistoryFormat,
            ClipboardPrivacy.CanUploadToCloudFormat
        }

        ''' <summary>Test seam: takes the built object and says whether it landed. Nothing = the system clipboard.</summary>
        Friend Shared Property Writer As Func(Of DataObject, Boolean)

        ''' <summary>Test seam for the worker-thread Win32 write path: runs on the worker thread and returns "" on
        ''' success or a non-secret failure reason. Nothing = <see cref="Place"/>.</summary>
        Friend Shared Property Placer As Func(Of String, Boolean, String)

        Friend Shared Function BuildText(text As String, isSecret As Boolean) As DataObject
            Dim data As New DataObject()
            data.SetData(DataFormats.UnicodeText, text)
            If isSecret Then
                For Each format As String In PrivacyFormats
                    ' A stream reaches the clipboard as its raw bytes.
                    data.SetData(format, New MemoryStream(Win32Clipboard.DwordBytes(0UI)), False)
                Next
            End If
            Return data
        End Function

        ''' <summary>False when nothing reached the clipboard; the caller says so on screen.</summary>
        Friend Shared Function TrySetText(text As String, isSecret As Boolean) As Boolean
            Dim failure As String = Nothing
            Return TrySetText(text, isSecret, failure)
        End Function

        ''' <summary>As above; <paramref name="failure"/> says why nothing landed and is "" after a success. It never
        ''' quotes the value.</summary>
        Friend Shared Function TrySetText(text As String, isSecret As Boolean, ByRef failure As String) As Boolean
            Dim res As ClipboardWriteResult = If(
                Writer Is Nothing,
                RunPlace(If(Placer, AddressOf Place), text, isSecret),
                RunWriter(Writer, text, isSecret))
            failure = res.Failure
            Return res.Succeeded
        End Function

        ''' <summary>Writes text to the clipboard without blocking the UI thread when Windows waits on a stalled
        ''' previous clipboard owner (FMSWIN-1439). The in-memory <see cref="Writer"/> test seam stays synchronous on
        ''' the caller's thread; the real Win32 write runs on a worker thread.</summary>
        Friend Shared Function TrySetTextAsync(text As String, isSecret As Boolean) As Task(Of ClipboardWriteResult)
            If String.IsNullOrEmpty(text) Then
                Return Task.FromResult(RecordFailure("there is no text to copy"))
            End If
            Dim customWriter As Func(Of DataObject, Boolean) = Writer
            If customWriter IsNot Nothing Then
                Return Task.FromResult(RunWriter(customWriter, text, isSecret))
            End If
            Dim placeWork As Func(Of String, Boolean, String) = If(Placer, AddressOf Place)
            Return Task.Run(Function() RunPlace(placeWork, text, isSecret))
        End Function

        Private Shared Function RunWriter(customWriter As Func(Of DataObject, Boolean), text As String, isSecret As Boolean) As ClipboardWriteResult
            If String.IsNullOrEmpty(text) Then Return RecordFailure("there is no text to copy")
            Dim failure As String = ""
            Try
                If Not customWriter.Invoke(BuildText(text, isSecret)) Then
                    failure = "the clipboard writer refused the value"
                End If
            Catch ex As Exception
                ' The type only: a message could quote the value.
                failure = "clipboard write failed: " & ex.GetType().Name
            End Try
            If failure.Length = 0 Then Return New ClipboardWriteResult(True, "")
            Return RecordFailure(failure)
        End Function

        Private Shared Function RunPlace(placeWork As Func(Of String, Boolean, String), text As String, isSecret As Boolean) As ClipboardWriteResult
            If String.IsNullOrEmpty(text) Then Return RecordFailure("there is no text to copy")
            Dim failure As String = ""
            Try
                failure = If(placeWork.Invoke(text, isSecret), "")
            Catch ex As Exception
                ' The type only: a message could quote the value.
                failure = "clipboard write failed: " & ex.GetType().Name
            End Try
            If failure.Length = 0 Then Return New ClipboardWriteResult(True, "")
            Return RecordFailure(failure)
        End Function

        Private Shared Function RecordFailure(failure As String) As ClipboardWriteResult
            System.Diagnostics.Trace.TraceWarning("Clipboard write failed: {0}", failure)
            Return New ClipboardWriteResult(False, failure)
        End Function

        ''' <summary>One eager open-empty-set-close pass via Sza.ClipboardGuard. Nothing is rendered later, so a
        ''' clipboard listener that reads at once never waits for this thread (FMSWIN-1215). The value is Windows'
        ''' own from then on and survives this process. Returns "" or a non-secret reason why it failed.</summary>
        Private Shared Function Place(text As String, isSecret As Boolean) As String
            Dim result As ClipboardOperationResult = If(
                isSecret,
                ClipboardExchangeWriter.WriteSecretText(Win32Clipboard.Default, text, 0UI, ClipboardFormatIds.Win32),
                Win32Clipboard.WriteText(text, 0UI, TransientMarks.None))
            If result.Succeeded Then Return ""
            If result.FailureReason = ClipboardFailureReason.ClipboardBusy Then
                Return "another program held the clipboard: OpenClipboard"
            End If
            Return "clipboard write failed: " & result.FailureReason.ToString()
        End Function

    End Class

End Namespace
