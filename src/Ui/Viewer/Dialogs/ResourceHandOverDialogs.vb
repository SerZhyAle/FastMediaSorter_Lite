#If Not NETFRAMEWORK Then
Option Strict On

Imports System.IO
Imports System.Linq
Imports System.Runtime.CompilerServices
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Fms.UiKit.Model

''' <summary>resource-export and phone-code (structure/v-dialogs.md 8.1-8.2, 22-J2): kit D8 hand-over dialogs.</summary>
Friend NotInheritable Class ResourceHandOverDialogs

    Private Sub New()
    End Sub

    Friend Shared Function DefaultExportFileName(displayName As String) As String
        Dim invalid As Char() = Path.GetInvalidFileNameChars()
        Dim safe As New String(If(displayName, String.Empty).Select(Function(c) If(invalid.Contains(c), "_"c, c)).ToArray())
        safe = safe.Trim()
        If safe.Length > 80 Then safe = safe.Substring(0, 80)
        If safe.Length = 0 Then safe = "resource"
        Return safe
    End Function

    Friend Shared Function SaveVerdict(outcome As ExportWriteOutcome, path As String) As String
        AppFileLogger.WriteLine("Resource: export " & outcome.ToString())
        Select Case outcome
            Case ExportWriteOutcome.Saved
                Return Localization.TF("Сохранено: {0}", path)
            Case ExportWriteOutcome.RefusedNoAcls
                Return Localization.T("Здесь нельзя сохранить: диск (FAT/exFAT или сетевой) не умеет закрывать файл от других пользователей. Выберите папку на диске NTFS.")
            Case ExportWriteOutcome.RefusedUnsafeTarget
                Return Localization.T("Здесь нельзя сохранить: эту папку могут менять другие пользователи или она перенаправлена. Выберите свою папку.")
            Case Else
                Return Localization.T("Не удалось сохранить файл. Ничего не потеряно: прежний файл остался как был.")
        End Select
    End Function

    Friend Shared Function ExportDialog(resource As ResourceDescriptor, secretStore As IResourceSecretStore,
                                        Optional ownerHandle As IntPtr = Nothing,
                                        Optional hasPasswordOverride As Boolean? = Nothing) As HandOverDialog
        Dim hasPassword As Boolean = If(hasPasswordOverride.HasValue,
                                        hasPasswordOverride.Value,
                                        ResourceCommit.ReadCredential(resource, secretStore).Outcome = CredentialReadOutcome.Ok)
        Dim includePassword As New StrongBox(Of Boolean)(False)

        Dim mode As New ChoiceSetting("mode", String.Empty) With {
            .Style = ChoiceStyle.Radio,
            .Choices = Function() {
                New ChoiceItem("no-password", Localization.T("Без пароля")) With {
                    .Description = If(hasPassword, Nothing, Localization.T("Пароль не сохранён - файл будет без пароля."))},
                New ChoiceItem("with-password", Localization.T("С паролем"))},
            .Read = Function() If(includePassword.Value, "with-password", "no-password"),
            .Write = Sub(v) includePassword.Value = String.Equals(v, "with-password", StringComparison.Ordinal),
            .EnabledWhen = Function() hasPassword}

        Dim produced As Func(Of String) =
            Function()
                Dim res As FmsExportResult = FmsConfigExport.Export(resource, includePassword.Value, secretStore)
                If res.Succeeded Then Return res.Json
                Return String.Empty
            End Function

        Dim defaultFile As String = DefaultExportFileName(resource.DisplayName)
        Dim handOff As Func(Of HandOffParts, HandOffReport) =
            Function(parts As HandOffParts) As HandOffReport
                Dim res As FmsExportResult = FmsConfigExport.Export(resource, includePassword.Value, secretStore)
                If Not res.Succeeded Then
                    If res.SelfCheckFailure <> FmsConfigFailure.None Then
                        AppFileLogger.WriteLine("Resource: export self-check failed - " & res.SelfCheckFailure.ToString())
                    Else
                        AppFileLogger.WriteLine("Resource: export refused - " & res.Refusal.ToString())
                    End If
                    Return New HandOffReport(ResourceMessages.ExportRefusalText(res), Tone.Danger)
                End If
                If (parts And HandOffParts.Save) = HandOffParts.Save Then
                    Dim path As String = ViewerDialogDoors.PickSaveFile(
                        ownerHandle,
                        Localization.T("Экспорт ресурса"),
                        defaultFile,
                        Localization.T("Файл настроек ресурса (*.fmscfg)|*.fmscfg"),
                        ".fmscfg")
                    If String.IsNullOrEmpty(path) Then Return Nothing
                    Dim outcome As ExportWriteOutcome = ExportWriter.Publish(path, res.Json)
                    Return New HandOffReport(SaveVerdict(outcome, path), If(outcome = ExportWriteOutcome.Saved, Tone.Ok, Tone.Danger))
                End If
                If SecretClipboard.SetSecret(res.Json) Then
                    AppFileLogger.WriteLine("Resource: export copied")
                    Return New HandOffReport(Localization.T("Скопировано. Это ключ доступа: вставьте его только туда, куда нужно."), Tone.Ok)
                End If
                AppFileLogger.WriteLine("Resource: export clipboard failed")
                Return New HandOffReport(Localization.T("Буфер обмена занят другой программой. Повторите."), Tone.Danger)
            End Function

        Return New HandOverDialog("resource-export", Localization.T("Экспорт ресурса"), resource.DisplayName, produced) With {
            .Width = DialogWidth.Medium,
            .IsSecret = True,
            .Mode = mode,
            .SaveFileName = defaultFile & ".fmscfg",
            .SaveCaption = Localization.T("Сохранить в файл.."),
            .HandOff = handOff,
            .Warning = Localization.T("Файл содержит ключ доступа к серверу. Передавайте его только владельцу и не оставляйте на общих дисках."),
            .CopiedLine = Localization.T("Скопировано. Это ключ доступа: вставьте его только туда, куда нужно."),
            .CopyFailedLine = Localization.T("Буфер обмена занят другой программой. Повторите."),
            .HelpSurface = "resource-export"}
    End Function

    Friend Shared Function PhoneCodeDialog(intake As PhoneCodeIntake) As HandOverDialog
        Return PhoneCodeDialog(intake.Url, AddressOf intake.ReceiveAsync)
    End Function

    Friend Shared Function PhoneCodeDialog(intakeUrl As String,
                                           receive As Func(Of CancellationToken, Task(Of String))) As HandOverDialog
        Dim pasteFromClipboard As Func(Of Task(Of HandOverReceiveResult)) =
            Async Function() As Task(Of HandOverReceiveResult)
                Dim qr As QrDecodeResult = Await QrCodeDecoder.DecodeClipboardAsync().ConfigureAwait(True)
                If Not qr.Succeeded Then Return HandOverReceiveResult.Refused(qr.FailureMessage)
                Dim read As FmsConfigReadResult = PhoneCodeIntake.Accept(qr.Text)
                If Not read.Succeeded Then Return HandOverReceiveResult.Refused(ResourceMessages.ImportFailureText(read))
                Return HandOverReceiveResult.Accepted(qr.Text.Trim())
            End Function

        Return New HandOverDialog("phone-code",
                                  Localization.T("Подключение телефона"),
                                  Localization.T("Отсканируйте этот QR-код телефоном, чтобы передать настройки папки"),
                                  Function() intakeUrl) With {
            .Width = DialogWidth.Medium,
            .IsSecret = False,
            .ShowQr = True,
            .Receive = receive,
            .WaitingText = Localization.T("Ожидание подключения телефона.."),
            .ReceiveCommandCaption = Localization.T("Вставить из буфера.."),
            .ReceiveFromClipboard = pasteFromClipboard,
            .CopyFailedLine = Localization.T("Буфер обмена занят другой программой"),
            .HelpSurface = "resource-phone-code"}
    End Function

    Friend Shared Sub ExportKit(owner As IWin32Window, resource As ResourceDescriptor, secretStore As IResourceSecretStore)
        Dim handle As IntPtr = If(owner IsNot Nothing, owner.Handle, IntPtr.Zero)
        Dim unused As DialogOutcome = KitDialogHost.Show(owner, ExportDialog(resource, secretStore, handle))
    End Sub

    Friend Shared Function ReceivePhoneCodeKit(owner As IWin32Window) As String
        Dim intake As PhoneCodeIntake = Nothing
        Try
            intake = PhoneCodeIntake.Start()
        Catch ex As Exception
            AppFileLogger.LogException("Phone code intake start", ex)
            ViewerBox.ShowNamed(owner, "AS-OK", "q.phone-code-start-failed",
                                Localization.T("Не удалось запустить локальный приём"),
                                Localization.T("Подключение телефона"),
                                MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return Nothing
        End Try
        Try
            Dim outcome As DialogOutcome = KitDialogHost.Show(owner, PhoneCodeDialog(intake))
            If outcome.IsAffirmative AndAlso Not String.IsNullOrWhiteSpace(outcome.Picked) Then
                Return outcome.Picked
            End If
            Return Nothing
        Finally
            intake.Dispose()
        End Try
    End Function

End Class
#End If
