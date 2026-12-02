Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports System.Windows

Namespace Dialogs

    ''' <summary>The one door a hand-over value takes onto the clipboard (contract CLIPBOARD-GUARD rules 2 and 6,
    ''' ticket FMSWIN-0463). A secret carries the three privacy formats that tell Windows to keep it out of the
    ''' Win+V history and the cloud clipboard. UI thread only, like every clipboard call.</summary>
    Friend NotInheritable Class KitClipboard

        Private Sub New()
        End Sub

        ''' <summary>The formats every secret carries, each a DWORD 0.</summary>
        Friend Shared ReadOnly PrivacyFormats As String() = {
            "ExcludeClipboardContentFromMonitorProcessing",
            "CanIncludeInClipboardHistory",
            "CanUploadToCloudClipboard"
        }

        ''' <summary>Test seam: takes the built object and says whether it landed. Nothing = the system clipboard.</summary>
        Friend Shared Property Writer As Func(Of DataObject, Boolean)

        Friend Shared Function BuildText(text As String, isSecret As Boolean) As DataObject
            Dim data As New DataObject()
            data.SetData(DataFormats.UnicodeText, text)
            If isSecret Then
                For Each format As String In PrivacyFormats
                    ' A stream reaches the clipboard as its raw bytes.
                    data.SetData(format, New MemoryStream(New Byte() {0, 0, 0, 0}), False)
                Next
            End If
            Return data
        End Function

        ''' <summary>False when nothing reached the clipboard; the caller says so on screen.</summary>
        Friend Shared Function TrySetText(text As String, isSecret As Boolean) As Boolean
            If String.IsNullOrEmpty(text) Then Return False
            Try
                Dim data As DataObject = BuildText(text, isSecret)
                If Writer IsNot Nothing Then Return Writer.Invoke(data)
                ' Flushed, so the value survives this process closing; WPF retries while the clipboard is held.
                Clipboard.SetDataObject(data, True)
                Return True
            Catch ex As Exception
                ' The type only: a message could quote the value.
                System.Diagnostics.Trace.TraceWarning("Clipboard write failed: {0}", ex.GetType().Name)
                Return False
            End Try
        End Function

    End Class

End Namespace
