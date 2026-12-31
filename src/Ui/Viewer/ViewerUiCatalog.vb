#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Linq
Imports System.Windows.Forms
Imports Sza.UiKit.Model

Friend NotInheritable Class ViewerUiCatalog

    ''' <summary>Sample targets of the two Defender questions; the scene reads no disk.</summary>
    Private Shared Function DefenderSceneTargets() As AntivirusExclusionTargets
        Const Folder As String = "C:\Program Files\FastMediaSorter"
        Return New AntivirusExclusionTargets(
            New String() {Folder},
            New String() {Folder & "\FastMediaSorter_LITE.exe", Folder & "\FastMediaSorterCompanion.exe"})
    End Function

    Private Sub New()
    End Sub

    Friend Shared Function Catalog(ctx As ViewerPageContext) As KitCatalog
        Return New KitCatalog("viewer", New WindowSpec() {Settings(ctx), MyDevices(ctx), ExternalControl(ctx), EditorWindow.Window(ctx, EditorDocument.Probe()), FilePanelWindow.Window(ctx), PhotoCompareWindow.Window(ctx, PhotoCompareDocument.Probe())}, Scenes())
    End Function

    ''' <summary>The D1 frames the pages name (probe scenes, KIT 8.2). Each page slice adds its rows here.</summary>
    Friend Shared Function Scenes() As DialogScene()
        Dim pageScenes As DialogScene() = {
            New DialogScene("q.settings-export-personal", SettingsWindow.Id, Function(state) GeneralPage.ExportPersonalQuestion()),
            New DialogScene("q.settings-defaults", SettingsWindow.Id, Function(state) GeneralPage.DefaultsQuestion()),
            New DialogScene("q.settings-write-failed", SettingsWindow.Id,
                            Function(state) GeneralPage.WriteFailedQuestion(
                                Localization.TF("Записать настройки не удалось - изменения отменены, запись прежних значений будет повторена автоматически. Резервная копия: {0}",
                                                Localization.LtrValue("C:\Users\user\AppData\Local\FastMediaSorter\backup.json")))),
            New DialogScene("q.profile-reset-nothing", SettingsWindow.Id, Function(state) GeneralPage.ResetNothingQuestion()),
            New DialogScene("q.profile-reset-failed", SettingsWindow.Id,
                            Function(state) GeneralPage.ResetFailedQuestion("Access denied")),
            New DialogScene("q.send-logs", SettingsWindow.Id,
                            Function(state)
                                Dim oversize As Boolean = String.Equals(state, "oversize", StringComparison.Ordinal)
                                Return SendLogsDialogs.Consent(New LogPackage.LogPackageResult With {
                                    .Path = "C:\Users\user\AppData\Local\Temp\fms-logs-sample.zip",
                                    .SizeBytes = If(oversize, LogPackage.MaxPackageBytes + 1048576L, 524288L),
                                    .OverSizeLimit = oversize,
                                    .Entries = New List(Of String) From {"FastMediaSorter.log", "FastMediaSorter.prev.log"}},
                                    Sub() Return)
                            End Function) With {.States = {"default", "oversize"}},
            New DialogScene("q.defender-exclusion", SettingsWindow.Id,
                            Function(state) AboutPage.DefenderExclusionQuestion(DefenderSceneTargets(), remove:=False)),
            New DialogScene("q.defender-exclusion-remove", SettingsWindow.Id,
                            Function(state) AboutPage.DefenderExclusionQuestion(DefenderSceneTargets(), remove:=True)),
            New DialogScene("q.video-replace", "ask",
                            Function(state) VideoConvertDialogs.ReplaceQuestion("sample.webp", "sample.mp4",
                                                                                String.Equals(state, "alpha", StringComparison.Ordinal))) With {
                .States = {"default", "alpha"}},
            New DialogScene("resource-password", "ask",
                            Function(state) ResourceCredentialDialogs.Password("NAS Photos", "alex",
                                                                               String.Equals(state, "retry", StringComparison.Ordinal),
                                                                               showRemember:=True,
                                                                               accepted:=New Runtime.CompilerServices.StrongBox(Of String)())) With {
                .States = {"default", "retry"}},
            New DialogScene("resource-pin", "ask",
                            Function(state) ResourceCredentialDialogs.Pin("Phone Share",
                                                                          String.Equals(state, "retry", StringComparison.Ordinal),
                                                                          accepted:=New Runtime.CompilerServices.StrongBox(Of String)())) With {
                .States = {"default", "retry"}},
            New DialogScene("secure-password", "ask",
                            Function(state) SecurePasswordDialogs.Prompt("archive.fd-sec",
                                                                         String.Equals(state, "retry", StringComparison.Ordinal),
                                                                         accepted:=New Runtime.CompilerServices.StrongBox(Of String)())) With {
                .States = {"default", "retry"}},
            New DialogScene("pdf-password", "ask",
                            Function(state) PdfPasswordDialogs.Prompt(Localization.T("Неверный пароль"),
                                                                      Function(p, ct) Threading.Tasks.Task.FromResult(Of String)(Nothing))) With {
                .States = {"default"}},
            New DialogScene("live-password", "ask",
                            Function(state) LivePasswordDialogs.Prompt(New Runtime.CompilerServices.StrongBox(Of String)())) With {
                .States = {"default"}},
            New DialogScene(LiveCastDialogs.DialogId, "ask",
                            Function(state) LiveCastDialogs.IncomingQuestion("Pixel 9", "Kitchen")) With {
                .States = {"default"}},
            New DialogScene("q.download-retry", "ask",
                            Function(state) KitAskConvert.ToQuestion(
                                ViewerBoxAnswerSets.SpecForSet("AS-RETRY", "q.download-retry",
                                                               Localization.TF("Не удалось загрузить «{0}».", "FFmpeg"),
                                                               Localization.T("Загрузка компонента"),
                                                               MessageBoxButtons.RetryCancel,
                                                               MessageBoxIcon.Warning,
                                                               MessageBoxDefaultButton.Button1), "q.download-retry")) With {
                .States = {"default"}},
            New DialogScene(RecipientsPage.ResourcePickerDialogId, SettingsWindow.Id,
                            Function(state) RecipientsPage.SampleResourcePickerDialog()),
            New DialogScene("res_Edit", SettingsWindow.Id,
                            Function(state)
                                Dim sampleSource As New ResourceListSource(readValue:=Function(k) String.Empty, writeValue:=Sub(k, v) Return)
                                Dim existing As ResourceDescriptor = Nothing
                                If String.Equals(state, "edit-sftp", StringComparison.Ordinal) Then
                                    existing = New ResourceDescriptor With {
                                        .Id = "res-1", .Kind = ResourceKind.Sftp, .DisplayName = "NAS Photos",
                                        .Host = "nas.local", .Port = 22, .UserName = "alex", .RootPath = "/photos",
                                        .SecretHandle = "h1", .PinnedFingerprint = "SHA256:sample-fingerprint"}
                                ElseIf String.Equals(state, "smb", StringComparison.Ordinal) Then
                                    existing = New ResourceDescriptor With {
                                        .Id = "res-2", .Kind = ResourceKind.Smb, .DisplayName = "Office Share",
                                        .RootPath = "\\server\photos", .UserName = "alex", .SecretHandle = "h2"}
                                End If
                                Return ResourceEditDialog.Create(sampleSource, existing, Nothing, Sub(d) Return)
                            End Function) With {.States = {"default", "edit-sftp", "smb"}},
            New DialogScene("q.devices-update-address", SettingsWindow.Id,
                            Function(state) DevicesPage.UpdateAddressQuestion("old.example.org:443", "new.example.org:443")),
            New DialogScene("q.devices-sign-out", SettingsWindow.Id,
                            Function(state) DevicesPage.SignOutQuestion("Home Exchange", "alex")),
            New DialogScene("devices-attach-report", SettingsWindow.Id,
                            Function(state) DevicesPage.SampleAttachAllReport()),
            New DialogScene("dlg-ec-always", ExternalControlPage.WindowId,
                            Function(state) ExternalControlPage.AlwaysQuestion("Phone")),
            New DialogScene(ExternalControlDialogs.RemoveMyDeviceDialogId, ExternalControlPage.WindowId,
                            Function(state) ExternalControlDialogs.RemoveMyDeviceQuestion("STAGING (FMS Viewer)")),
            New DialogScene("dlg-ec-bulk-always", ExternalControlPage.WindowId,
                            Function(state) ExternalControlDialogs.BulkAlwaysQuestion("Phone", New String() {Localization.T("Безопасные команды")})),
            New DialogScene("dlg-ec-bulk-all-to-all", ExternalControlPage.WindowId,
                            Function(state) ExternalControlDialogs.BulkAllToAllQuestion(New String() {Localization.T("Команды, которые управляют питанием и экраном этого устройства"), Localization.T("Команды, которые выполняют ваш текст терминала на этом устройстве")})),
            New DialogScene("dlg-ec-first-signin", ExternalControlPage.WindowId,
                            Function(state) ExternalControlDialogs.FirstSignInQuestion()),
            New DialogScene("dlg-ec-new-device", ExternalControlPage.WindowId,
                            Function(state) ExternalControlDialogs.NewDeviceJoinedQuestion("Pixel 8")),
            New DialogScene("exchange-trust-confirm", "ask",
                            Function(state) ExchangeAccountDialogs.ConfirmTrust(Nothing, Localization.T("Доверять этому серверу?"), "SHA256:sample-fingerprint")),
            New DialogScene("exchange-pin-mismatch", "ask",
                            Function(state) ExchangeAccountDialogs.PinMismatchDialog(Nothing, Localization.T("Код проверки сервера не совпал."), "SHA256:expected", "SHA256:received")),
            New DialogScene("dlg-ec-send", ExternalControlPage.WindowId,
                            Function(state) ExternalControlDialogs.SendQuestion(
                                ExternalControlModel.VerbLabel("device restart", "", AddressOf RemoteConsentPrompt.VerbWords),
                                "Home PC", RemoteControlRisk.DevicePower, "device restart", "after-sign-in")),
            New DialogScene("dlg-ec-log", ExternalControlPage.WindowId,
                            Function(state)
                                Dim lines As String() = If(String.Equals(state, "empty", StringComparison.Ordinal),
                                    Array.Empty(Of String)(),
                                    New String() {
                                        "2026-11-25T13:10:00Z | id=c01 | controller=Pixel 8 (dev-pixel) | verb=show | outcome=done",
                                        "2026-11-25T13:20:00Z | id=c02 | controller=Travel laptop (dev-laptop) | verb=status | outcome=refused/declined"})
                                Return ExternalControlPage.LogDialog(New ExternalControlPorts With {
                                    .VerbSummary = AddressOf RemoteConsentPrompt.VerbWords,
                                    .ReadLog = Function(tail) lines})
                            End Function) With {.States = {"default", "empty"}},
            New DialogScene("exchange-password-change", "ask",
                            Function(state) ExchangeAccountDialogs.PasswordChange("Home Exchange (alex)",
                                                                                  New Runtime.CompilerServices.StrongBox(Of ExchangePasswordChangeAnswer)())),
            New DialogScene("exchange-connect", "ask",
                            Function(state)
                                Dim initial As String = If(String.Equals(state, "register", StringComparison.Ordinal),
                                                           "FMSEXCH1:x=exchange.example.org:443&n=Home&i=AAAAAAAAAAAAAAAAAAAAAA",
                                                           "exchange.example.org:443")
                                Return ExchangeAccountDialogs.Connect(initial, Nothing,
                                                                      New Runtime.CompilerServices.StrongBox(Of ExchangeEntry)())
                            End Function) With {.States = {"default", "register"}},
            New DialogScene("exchange-standard-save", "ask",
                            Function(state) ExchangeAccountDialogs.Standard(save:=True, serverName:="Home Exchange",
                                                                            accepted:=New Runtime.CompilerServices.StrongBox(Of IReadOnlyList(Of String))())),
            New DialogScene("exchange-standard-read", "ask",
                            Function(state) ExchangeAccountDialogs.Standard(save:=False, serverName:="Home Exchange",
                                                                            accepted:=New Runtime.CompilerServices.StrongBox(Of IReadOnlyList(Of String))())),
            New DialogScene("video-convert", "ask",
                            Function(state) VideoConvertDialogs.Progress(
                                New VideoConvertJob(Not String.Equals(state, "indeterminate", StringComparison.Ordinal),
                                                    Function(p, ct) Threading.Tasks.Task.FromResult(New AnimationToVideo.EncoderRun())))) With {
                .States = {"default", "indeterminate"}},
            New DialogScene("download-progress", "ask",
                            Function(state)
                                Dim job As New DownloadJob(Of Boolean)(
                                    Function(p, ct) Threading.Tasks.Task.FromResult(True), "FFmpeg", True)
                                Dim dlg = DownloadDialogs.Progress(Localization.T("Загрузка компонента"), "FFmpeg", job)
                                If String.Equals(state, "failed", StringComparison.Ordinal) Then
                                    dlg.ProbeFailure = JobResult.Failed(Localization.TF("Не удалось загрузить «{0}».", "FFmpeg"), canRetry:=True)
                                End If
                                Return dlg
                            End Function) With {.States = {"default", "failed"}},
            New DialogScene("diagnosis-run", "ask",
                            Function(state) ConnectionDiagnosisDialogs.Run(Nothing, New Runtime.CompilerServices.StrongBox(Of ConnectionDiagnosisResult)())),
            New DialogScene("diagnosis-verdict", "ask",
                            Function(state)
                                Dim res As New ConnectionDiagnosisResult(ConnectionDiagnosisMessages.UnreachableServer,
                                                                         ConnectionDiagnosisTarget.Server,
                                                                         ConnectionDiagnosisApplies.Network)
                                res.WalkedSteps.Add(ConnectionDiagnosisStep.WindowsPublicNetwork)
                                res.WalkedSteps.Add(ConnectionDiagnosisStep.DeviceClock)
                                res.FirstFailedStep = ConnectionDiagnosisStep.WindowsPublicNetwork
                                Return ConnectionDiagnosisDialogs.Verdict(res)
                            End Function),
            New DialogScene("batch-report", "ask",
                            Function(state)
                                Dim rep As New BatchReport()
                                If Not String.Equals(state, "empty", StringComparison.Ordinal) Then
                                    rep.Results.Add(New BatchItemResult With {
                                        .Path = "C:\Photos\photo_01.jpg",
                                        .State = BatchItemState.Failed, .Detail = "Access denied"})
                                    rep.Results.Add(New BatchItemResult With {
                                        .Path = "C:\Photos\photo_02.jpg",
                                        .State = BatchItemState.Done})
                                End If
                                Return BatchReportDialogs.Report(rep)
                            End Function) With {.States = {"default", "empty"}},
            New DialogScene("file-details", "ask",
                            Function(state) FileDetailsDialogs.Details("sample_photo.jpg", Nothing, ViewerDialogDoors.SampleFileDetailSections())),
            New DialogScene("live-open", "ask",
                            Function(state)
                                Dim rows As IReadOnlyList(Of LiveRecentRow) = Array.Empty(Of LiveRecentRow)()
                                If Not String.Equals(state, "empty", StringComparison.Ordinal) Then
                                    rows = New LiveRecentRow() {
                                        New LiveRecentRow("r:0", "Phone Mic", "192.168.1.24:8768", "http://192.168.1.24:8768/live", Nothing)}
                                End If
                                Return LiveOpenDialogs.Editor(New Runtime.CompilerServices.StrongBox(Of LiveOpenAnswer)(), rows, exchangeEnabledOverride:=True)
                            End Function) With {.States = {"default", "empty"}},
            New DialogScene("doc-convert", "ask",
                            Function(state) DocumentConvertDialogs.Editor(
                                "report.pdf", "1.4.0",
                                If(String.Equals(state, "paid", StringComparison.Ordinal), DocHtmlJobArguments.ModePaid, DocHtmlJobArguments.ModeBrowser),
                                opensInViewer:=True, recognitionForced:=False, scopeNote:="",
                                chosen:=New Runtime.CompilerServices.StrongBox(Of String)())) With {.States = {"default", "paid"}},
            New DialogScene("prompt-goto-line", "ask",
                            Function(state) KitAskConvert.ToEditor(
                                New PromptSpec(Localization.T("Перейти к строке"), Localization.TF("Номер строки от {0} до {1}", 1, 200),
                                               "", Localization.T("Перейти"), Nothing) With {.Id = "prompt-goto-line"})),
            New DialogScene("text-encoding", "ask",
                            Function(state)
                                Dim bytes As Byte() = System.Text.Encoding.UTF8.GetBytes("Sample line 1" & Environment.NewLine & "Sample line 2")
                                Return TextEncodingDialogs.Picker("notes.txt", bytes, bytes.Length, False, 65001,
                                                                  canDetect:=String.Equals(state, "override", StringComparison.Ordinal))
                            End Function) With {.States = {"default", "override"}},
            New DialogScene("welcome", "ask",
                            Function(state) WelcomeDialogs.Wizard(New SampleWelcomeHost(), isPackaged:=False)),
            New DialogScene("resource-export", "ask",
                            Function(state)
                                Dim desc As New ResourceDescriptor With {
                                    .Id = "res-sample", .Kind = ResourceKind.Sftp, .DisplayName = "NAS Photos",
                                    .Host = "nas.local", .Port = 22, .UserName = "alex", .RootPath = "/photos",
                                    .PinnedFingerprint = "SHA256:sample-fingerprint"}
                                Return ResourceHandOverDialogs.ExportDialog(desc, New EmptySecretStore(),
                                                                            hasPasswordOverride:=String.Equals(state, "with-password", StringComparison.Ordinal))
                            End Function) With {.States = {"default", "with-password"}},
            New DialogScene("phone-code", "ask",
                            Function(state) ResourceHandOverDialogs.PhoneCodeDialog(
                                "http://127.0.0.1:45678/fms-intake?token=sample",
                                Function(ct) Threading.Tasks.Task.FromResult(Of String)(Nothing))),
            New DialogScene("q.editor_unsaved", EditorWindow.Id,
                            Function(state) EditorWindow.Unsaved()) With {.States = {"default"}},
            New DialogScene("q.jpeg_recompress", EditorWindow.Id,
                            Function(state) EditorWindow.JpegRecompress()) With {.States = {"default"}},
            New DialogScene("d.editor_text", EditorWindow.Id,
                            Function(state) EditorWindow.PlaceText(40, New EditorTextEntry())) With {.States = {"default"}},
            New DialogScene(FilePanelWindow.ExchangeAttachDialogId, FilePanelWindow.WindowId,
                            Function(state) FilePanelWindow.ExchangeAttachQuestion("Camera")) With {.States = {"default"}},
            New DialogScene(FilePanelCommands.PropertiesDialogId, FilePanelWindow.WindowId,
                            Function(state) FilePanelCommands.PropertiesDialog("photo-2026.jpg", "/srv/photo/photo-2026.jpg", 1536000, #2026-11-25 10:11:12#)) With {.States = {"default"}},
            New DialogScene(LinkScreenDialogs.ChooseComputerId, "ask",
                            Function(state) LinkScreenDialogs.SampleChooseComputerDialog()) With {.States = {"default"}}}
        Return pageScenes.Concat(FilePanelDialogs.Scenes()).Concat(AskScenes.All()).ToArray()
    End Function

    ''' <summary>FMSWIN-0393 20-B1: the Settings window of the mainline viewer (the tree grows page by page).</summary>
    Friend Shared Function Settings(ctx As ViewerPageContext) As WindowSpec
        Return SettingsWindow.Spec(ctx)
    End Function

    ''' <summary>FMSWIN-1488: the standalone My devices window of the mainline viewer.</summary>
    Friend Shared Function MyDevices(ctx As ViewerPageContext) As WindowSpec
        Return MyDevicesPage.Window(ctx)
    End Function

    ''' <summary>FMSWIN-0778: the standalone External control window of the mainline viewer (REMOTE-CONTROL 0.21, WINDOW.md section 3).</summary>
    Friend Shared Function ExternalControl(ctx As ViewerPageContext) As WindowSpec
        Return ExternalControlPage.Window(ctx)
    End Function

    Private NotInheritable Class SampleWelcomeHost
        Implements IWelcomeHost

        Public ReadOnly Property CurrentLanguage As String Implements IWelcomeHost.CurrentLanguage
            Get
                Return Localization.CurrentCode
            End Get
        End Property

        Public ReadOnly Property UiTheme As ThemeMode Implements IWelcomeHost.UiTheme
            Get
                Return ThemeService.Mode
            End Get
        End Property

        Public ReadOnly Property ColorScheme As Integer Implements IWelcomeHost.ColorScheme
            Get
                Return WelcomeRules.DefaultColorScheme
            End Get
        End Property

        Public ReadOnly Property WheelZooms As Boolean Implements IWelcomeHost.WheelZooms
            Get
                Return False
            End Get
        End Property

        Public ReadOnly Property KeyOneFolder As String Implements IWelcomeHost.KeyOneFolder
            Get
                Return String.Empty
            End Get
        End Property

        Public ReadOnly Property DeleteToRecycleBin As Boolean Implements IWelcomeHost.DeleteToRecycleBin
            Get
                Return True
            End Get
        End Property

        Public Sub SetUiLanguage(code As String) Implements IWelcomeHost.SetUiLanguage
        End Sub

        Public Sub SaveSettingsNow() Implements IWelcomeHost.SaveSettingsNow
        End Sub

        Public Sub ApplyUiTheme(mode As ThemeMode) Implements IWelcomeHost.ApplyUiTheme
        End Sub

        Public Sub ApplyAppearance(scheme As Integer, wheelZooms As Boolean) Implements IWelcomeHost.ApplyAppearance
        End Sub

        Public Sub ApplyKeyOne(folder As String) Implements IWelcomeHost.ApplyKeyOne
        End Sub

        Public Sub ApplyDeleteToRecycleBin(toBin As Boolean) Implements IWelcomeHost.ApplyDeleteToRecycleBin
        End Sub

        Public Sub RegisterImages() Implements IWelcomeHost.RegisterImages
        End Sub

        Public Function ServerBlock() As IReadOnlyList(Of WelcomeServerRow) Implements IWelcomeHost.ServerBlock
            Return WelcomeRules.ServerBlock(shareInstalled:=True, shareUp:=True, exchangeInstalled:=False, exchangeUp:=Nothing)
        End Function

        Public Sub OpenServerManager(act As ServerAct) Implements IWelcomeHost.OpenServerManager
        End Sub

        Public Sub RecordExit() Implements IWelcomeHost.RecordExit
        End Sub
    End Class

    Private NotInheritable Class EmptySecretStore
        Implements IResourceSecretStore

        Public Sub PutBlob(handle As String, protectedBlob As String) Implements IResourceSecretStore.PutBlob
        End Sub

        Public Function GetBlob(handle As String) As String Implements IResourceSecretStore.GetBlob
            Return Nothing
        End Function

        Public Sub DeleteBlob(handle As String) Implements IResourceSecretStore.DeleteBlob
        End Sub

        Public Function AllHandles() As IReadOnlyList(Of String) Implements IResourceSecretStore.AllHandles
            Return Array.Empty(Of String)()
        End Function
    End Class

End Class
#End If
