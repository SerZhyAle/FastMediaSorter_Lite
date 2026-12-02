Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports System.Windows.Forms
Imports Fms.UiKit.Model

''' <summary>
''' System file dialogs and the shared viewer connection diagnosis dialog opened by the kit exchange account pages
''' (kept outside Ui/ for scan S3, like <see cref="CameraScan"/>). Nothing here logs: a connection string may carry a
''' one-time invitation.
''' </summary>
Friend NotInheritable Class AccountWindows

    Private Sub New()
    End Sub

    ''' <summary>Asks for a connection file and answers the string it holds. Nothing = cancelled, or a file with no usable
    ''' string, which <paramref name="session"/> is then told in the words of today's sign-in window.</summary>
    Friend Shared Function ReadConnectionFile(session As IPageSession) As String
        Dim path As String
        Using dlg As New OpenFileDialog With {.Filter = ExchangeJoinText.OpenFileFilter(), .CheckFileExists = True, .Multiselect = False}
            If dlg.ShowDialog(OwnerOf(session.OwnerHandle)) <> DialogResult.OK Then Return Nothing
            path = dlg.FileName
        End Using
        Dim refusal As String = Nothing
        Dim text As String = ConnectionText(path, refusal)
        If refusal IsNot Nothing Then session.Notify(refusal, Tone.Warning)
        Return text
    End Function

    ''' <summary>The connection diagnosis, modal over <paramref name="owner"/>.</summary>
    Friend Shared Function RunDiagnosisAsync(owner As IntPtr, context As ConnectionDiagnosisContext) As Task
        Return Connection_Diagnosis_Dialog.RunAndShowAsync(OwnerOf(owner), context)
    End Function

    ''' <summary>Saves a link's .fmscfg JSON through the system save dialog over <paramref name="owner"/> (K-15 fallback).
    ''' Returns the outcome sentence, or Nothing when cancelled.</summary>
    Friend Shared Function SaveLinkFile(owner As IntPtr, fileName As String, content As String) As String
        Using dlg As New SaveFileDialog With {
            .Filter = ExchangePublishText.SaveFilter(),
            .DefaultExt = "fmscfg",
            .AddExtension = True,
            .FileName = If(String.IsNullOrEmpty(fileName), "share.fmscfg", fileName),
            .OverwritePrompt = True}
            If dlg.ShowDialog(OwnerOf(owner)) <> DialogResult.OK Then Return Nothing
            Try
                ShareConfigBuilder.WriteConfigFile(dlg.FileName, content)
                Return ExchangePublishText.FileSaved(dlg.FileName)
            Catch ex As Exception When TypeOf ex Is ConfigWriteRefusedException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                AppFileLogger.WriteLine("Exchange link: the .fmscfg could not be saved - " & ex.GetType().Name)
                Return ExchangePublishText.FileNotSaved()
            End Try
        End Using
    End Function

    ''' <summary>An image is read as a QR code; anything else as a connection file of at most
    ''' <see cref="ExchangeConnectionString.MaxFile"/> bytes (one byte more is read, so a larger file is refused).</summary>
    Private Shared Function ConnectionText(path As String, ByRef refusal As String) As String
        If ExchangeQrDecoder.IsImageFile(path) Then
            Dim decoded As QrDecodeResult = QrCodeDecoder.DecodeFile(path)
            If decoded.Succeeded Then Return decoded.Text
            refusal = decoded.FailureMessage
            Return Nothing
        End If
        Dim bytes As Byte()
        Try
            Using fs As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                Dim buffer(ExchangeConnectionString.MaxFile) As Byte
                Dim total As Integer = 0
                While total < buffer.Length
                    Dim n As Integer = fs.Read(buffer, total, buffer.Length - total)
                    If n <= 0 Then Exit While
                    total += n
                End While
                bytes = New Byte(total - 1) {}
                Array.Copy(buffer, bytes, total)
            End Using
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            bytes = New Byte() {}
        End Try
        Dim input As ExchangeConnectInput = ExchangeConnectInput.ClassifyFile(bytes)
        If input.Kind = ExchangeConnectInputKind.Refused Then
            refusal = ExchangeJoinText.InputRefusal(input.Reason, input.Looks)
            Return Nothing
        End If
        Return System.Text.Encoding.UTF8.GetString(bytes).Trim().TrimStart(ChrW(65279)).Trim()
    End Function

    Private Shared Function OwnerOf(handle As IntPtr) As IWin32Window
        Return If(handle = IntPtr.Zero, Nothing, New HandleOwner(handle))
    End Function

    ''' <summary>A kit window's handle as the owner of a WinForms dialog. Wraps the handle; never subclasses the
    ''' window.</summary>
    Private NotInheritable Class HandleOwner
        Implements IWin32Window

        Private ReadOnly _handle As IntPtr

        Friend Sub New(handle As IntPtr)
            _handle = handle
        End Sub

        Public ReadOnly Property Handle As IntPtr Implements IWin32Window.Handle
            Get
                Return _handle
            End Get
        End Property
    End Class

End Class
