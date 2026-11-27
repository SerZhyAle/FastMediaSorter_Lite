Option Strict On

Imports System.IO

''' <summary>N-10 (ticket FMSWIN-0402, part 13-B2): one link hand-over - the FMSSFTP2 code, the .fmscfg JSON, the QR picture and the file name
''' of ONE published share. A plain value: no System.Windows.Forms and no System.Windows type, so the QR is a PNG byte array, not an Image.
'''
''' SECRETS: <see cref="Code"/> is the outsider link code. It is never logged, never drawn as text and never put in an exception text; the
''' window that holds it copies it only through the guarded clipboard door and drops it when it closes. <see cref="ToString"/> names the type
''' only, so an interpolation can not leak it.</summary>
Friend NotInheritable Class LinkHandOver

    Friend Sub New(code As String, fileContent As String, qrPng As Byte(), fileName As String, fingerprintInvalid As Boolean)
        Me.Code = If(code, "")
        Me.FileContent = If(fileContent, "")
        Me.QrPng = qrPng
        Me.FileName = If(fileName, "")
        Me.FingerprintInvalid = fingerprintInvalid
    End Sub

    ''' <summary>The FMSSFTP2 text; "" when the share has no code. Never logged, never drawn as text.</summary>
    Friend ReadOnly Property Code As String

    ''' <summary>The .fmscfg JSON of this share alone (<c>ExchangePublisher.BuildLinkExport</c>); "" when there is none.</summary>
    Friend ReadOnly Property FileContent As String

    ''' <summary>The QR picture of <see cref="Code"/> as PNG bytes; Nothing when there is no code or it is too large for a QR.</summary>
    Friend ReadOnly Property QrPng As Byte()

    ''' <summary>The suggested file name: <c>SafeFileName(name) &amp; ".fmscfg"</c>.</summary>
    Friend ReadOnly Property FileName As String

    ''' <summary>True when no file could be built because the worker status carries a fingerprint that is no SSH fingerprint; the window says
    ''' so (the old text «Отпечаток ключа сервера неверен..»).</summary>
    Friend ReadOnly Property FingerprintInvalid As Boolean

    Public Overrides Function ToString() As String
        Return NameOf(LinkHandOver)
    End Function

End Class

''' <summary>The code text, the file content, the QR bytes and the safe file name of one link (N-10), moved out of
''' <c>Folder_Outside_Access_Form.OnShowLinkQrClicked</c>, <c>Share_Settings_Form.ShowLinkWindowAsync</c> and
''' <c>Exchange_Link_Form.SafeFileName</c>. It makes no link and so reads no gate (making one is the model of 13-B1 and the windows).</summary>
Friend NotInheritable Class LinkHandOverModel

    Private Sub New()
    End Sub

    ''' <summary>Builds the hand-over of the share <paramref name="name"/>. Nothing when there is no publisher, or when
    ''' <c>TryGetLinkCode</c> has no code for the share and <paramref name="requireCode"/> is True (the outside-access window: no link, no
    ''' window). The producer page passes False: it opens the window on a file alone and says "no code" itself when both are empty.
    ''' <paramref name="status"/> is the WORKER status (<c>ShareController.GetStatusAsync</c>; Nothing when it could not be read), which
    ''' <c>BuildLinkExport</c> needs. A failure while the file is built is logged by its type and leaves <see cref="LinkHandOver.FileContent"/>
    ''' empty; the code is kept.</summary>
    Friend Shared Function Build(publisher As ExchangePublisher, status As WorkerStatus, name As String, Optional requireCode As Boolean = True) As LinkHandOver
        If publisher Is Nothing Then Return Nothing
        Dim code As String = ""
        Dim hasCode As Boolean = publisher.TryGetLinkCode(name, code)
        If Not hasCode Then
            code = ""
            If requireCode Then Return Nothing
        End If
        Dim configJson As String = ""
        Dim invalid As Boolean = False
        Try
            Dim built As ShareConfigResult = publisher.BuildLinkExport(name, status)
            If built Is Nothing AndAlso ShareConfigBuilder.HasInvalidFingerprint(status) Then invalid = True
            If built IsNot Nothing Then configJson = built.ConfigJson
        Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
            AppFileLogger.LogException("Exchange link: building the link file", ex)
        End Try
        Dim qr As Byte() = ShareConfigBuilder.QrPngForText(code)
        Return New LinkHandOver(code, configJson, qr, SafeFileName(name) & ".fmscfg", invalid)
    End Function

    ''' <summary>A share name is a folder name, but a file name must not carry what Windows refuses: such a character becomes "_", the
    ''' text is trimmed, and an empty result is "share".</summary>
    Friend Shared Function SafeFileName(name As String) As String
        Dim sb As New System.Text.StringBuilder()
        For Each c As Char In If(name, "")
            If Array.IndexOf(Path.GetInvalidFileNameChars(), c) >= 0 Then sb.Append("_"c) Else sb.Append(c)
        Next
        Dim s As String = sb.ToString().Trim()
        Return If(s.Length = 0, "share", s)
    End Function

End Class
