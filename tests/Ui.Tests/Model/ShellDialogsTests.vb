Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports System.Linq
Imports FastMediaSorterCompanion
Imports Sza.UiKit.Model
Imports Xunit

''' <summary>Pure model facts for slice 10-E1 (<see cref="ShellDialogs"/>, <see cref="ShellDialogScenes"/>).</summary>
<Collection("UiSerial")>
Public Class ShellDialogsTests

    <Fact>
    Public Sub DraftLeave_and_ExitBusy_and_CountersReset_never_make_destructive_default()
        Using SceneLanguage.Apply("ru")
            Dim onePage As QuestionDialog = ShellDialogs.DraftLeave({Localization.T("Сеть")})
            Assert.Equal("draft-leave", onePage.Id)
            Assert.Null(onePage.Details)
            Assert.Equal("stay", onePage.Answers.Single(Function(a) a.IsDefault).Id)
            Assert.All(onePage.Answers, Sub(a) Assert.False(a.IsDefault AndAlso a.Role = AnswerRole.Destructive))

            Dim manyPages As QuestionDialog = ShellDialogs.DraftLeave({Localization.T("Сеть"), Localization.T("Хостинг")})
            Assert.NotNull(manyPages.Details)
            Assert.Equal(2, manyPages.Details.Invoke().Count)

            Dim busy As QuestionDialog = ShellDialogs.ExitBusy({"item"})
            Assert.Equal("exit-busy", busy.Id)
            Assert.Equal("stay", busy.Answers.Single(Function(a) a.IsDefault).Id)
            Assert.Equal(AnswerRole.Affirmative, busy.Answers.Single(Function(a) a.Id = "exit").Role)

            Dim reset As QuestionDialog = ShellDialogs.CountersReset()
            Assert.Equal("counters-reset", reset.Id)
            Assert.Equal("stay", reset.Answers.Single(Function(a) a.IsDefault).Id)
            Assert.Equal(AnswerRole.Destructive, reset.Answers.Single(Function(a) a.Id = "reset").Role)
        End Using
    End Sub

    <Fact>
    Public Sub ExitBusy_states_whether_folders_stay_open_and_offers_to_close_them_when_worker_runs()
        Using SceneLanguage.Apply("ru")
            Assert.Equal(Localization.T("Общие папки останутся открыты в этой сети после выхода, пока их не закрыть."),
                         ShellDialogs.ExitFoldersLine(workerRunning:=True))
            Assert.Equal(Localization.T("Общие папки закрыты."),
                         ShellDialogs.ExitFoldersLine(workerRunning:=False))

            Dim sharingOnly As QuestionDialog = ShellDialogs.ExitBusy(Array.Empty(Of String)(), workerRunning:=True)
            Assert.Equal("exit-busy", sharingOnly.Id)
            Assert.Equal(ShellDialogs.ExitFoldersLine(True), sharingOnly.Message)
            Assert.Null(sharingOnly.Details)
            Assert.Equal("stay", sharingOnly.Answers.Single(Function(a) a.IsDefault).Id)
            Assert.Equal({"stay", "exit", "exit-stop"}, sharingOnly.Answers.Select(Function(a) a.Id).ToArray())
            Assert.Equal(AnswerRole.Negative, sharingOnly.Answers.Single(Function(a) a.Id = "exit").Role)
            Assert.Equal(AnswerRole.Affirmative, sharingOnly.Answers.Single(Function(a) a.Id = "exit-stop").Role)

            Dim sharingAndBusy As QuestionDialog = ShellDialogs.ExitBusy({"item"}, workerRunning:=True)
            Assert.NotNull(sharingAndBusy.Details)
            Assert.Equal(ShellDialogs.ExitFoldersLine(True), sharingAndBusy.Detail)
            Assert.Equal({"stay", "exit", "exit-stop"}, sharingAndBusy.Answers.Select(Function(a) a.Id).ToArray())

            Dim stoppedBusy As QuestionDialog = ShellDialogs.ExitBusy({"item"}, workerRunning:=False)
            Assert.Equal(ShellDialogs.ExitFoldersLine(False), stoppedBusy.Detail)
            Assert.Equal({"stay", "exit"}, stoppedBusy.Answers.Select(Function(a) a.Id).ToArray())
        End Using
    End Sub

    <Fact>
    Public Sub BuildBusyItems_orders_broadcast_then_operations_then_clipboard()
        Using SceneLanguage.Apply("ru")
            Dim items = ShellDialogs.BuildBusyItems(True, "Screen 1", {"Backup", "Archive"}, True)
            Assert.Equal(4, items.Count)
            Assert.Equal(Localization.TF("Живая трансляция: {0}", "Screen 1"), items(0))
            Assert.Equal(Localization.TF("Операция по расписанию: {0}", "Backup"), items(1))
            Assert.Equal(Localization.TF("Операция по расписанию: {0}", "Archive"), items(2))
            Assert.Equal(Localization.T("Обмен буфером обмена"), items(3))
        End Using
    End Sub

    <Fact>
    Public Sub All_shell_dialogs_are_registered_in_catalog_scenes()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim cat As KitCatalog = ManagerUiCatalog.Catalog(ctx)
            Dim ids = cat.Dialogs.Select(Function(d) d.Id).ToHashSet(StringComparer.Ordinal)

            Assert.Contains("draft-leave", ids)
            Assert.Contains("exit-busy", ids)
            Assert.Contains("counters-reset", ids)
            Assert.Contains("qr-zoom", ids)
            Assert.Contains("camera-scan", ids)
        End Using
    End Sub

    <Fact>
    Public Sub QrZoomDialog_spec_and_report_follow_contract()
        Using SceneLanguage.Apply("ru")
            Dim plain As HandOverDialog = QrZoomDialog.Spec(
                Localization.T("QR-код подключения к серверу"),
                AddressOf QrZoomDialog.SamplePicture,
                carriesAccess:=False)
            Assert.Equal("qr-zoom", plain.Id)
            Assert.True(plain.ShowQr)
            Assert.False(plain.ValueVisible)
            Assert.False(plain.IsSecret)
            Assert.Null(plain.Warning)
            Assert.Null(plain.SaveFileName)
            Assert.Null(plain.HelpSurface)
            Assert.Equal(Localization.T("Сохранить файл"), plain.SaveCaption)
            Assert.Equal(Localization.T("QR-код - клик сохраняет и копирует; Esc закрывает"), plain.Description)

            Dim secret As HandOverDialog = QrZoomDialog.Spec(
                Localization.T("QR-код для телефона"),
                AddressOf QrZoomDialog.SamplePicture,
                carriesAccess:=True)
            Assert.True(secret.IsSecret)
            Assert.Equal(Localization.T("Изображение содержит доступ к вашим папкам - не публикуйте его."), secret.Warning)

            Dim both = QrZoomDialog.FormatReport(True, False, "fms-qr.png", True, True, Nothing)
            Assert.Equal(Tone.Ok, both.Tone)
            Assert.Contains("fms-qr.png", both.Text)

            Dim fallback = QrZoomDialog.FormatReport(True, False, "fms-qr.png", False, True, "C:\Temp")
            Assert.Equal(Tone.Warning, fallback.Tone)
            Assert.Contains("C:\Temp", fallback.Text)

            Dim failed = QrZoomDialog.FormatReport(True, True, Nothing, True, False, Nothing)
            Assert.Equal(Tone.Danger, failed.Tone)
            Assert.Contains(Localization.T("Не удалось сохранить изображение"), failed.Text)
            Assert.Contains(Localization.T("Не удалось скопировать в буфер обмена"), failed.Text)
        End Using
    End Sub

    <Fact>
    Public Sub CameraScanDialog_spec_and_frame_conversion_are_valid()
        Using SceneLanguage.Apply("ru")
            Dim spec As PickerDialog = CameraScanDialog.Spec(Nothing)
            Assert.Equal("camera-scan", spec.Id)
            Assert.Equal(PickerKind.LivePreview, spec.Kind)
            Assert.Equal("camera-scan", spec.HelpSurface)
            Assert.Equal(Localization.T("Наведите камеру на QR-код телефона"), spec.StatusText)

            Assert.Null(CameraScanDialog.FrameToImageSource(Nothing))
            Assert.Null(CameraScanDialog.FrameToImageSource(New LiveVideoFrame With {.Width = 2, .Height = 2, .Pixels = New Byte(3) {}}))

            Dim valid As New LiveVideoFrame With {.Width = 2, .Height = 2, .Pixels = New Byte(15) {}}
            Dim img = CameraScanDialog.FrameToImageSource(valid)
            Assert.NotNull(img)
            Assert.True(img.IsFrozen)
        End Using
    End Sub

    <Fact>
    Public Sub ShareMain_opens_by_default_and_no_code_opens_old_qr_or_camera_forms()
        Dim companionDir As String = RepoRoot.Combine("src", "FastMediaSorterCompanion")
        Dim tray As String = File.ReadAllText(Path.Combine(companionDir, "TrayContext.vb"))
        Assert.DoesNotContain("KitSwitch.UseKit(""share-main"")", tray)
        Assert.DoesNotContain("KitSwitch.UseKit(ServerWindowSpec.WindowId)", tray)
        Assert.Contains("ShowExchangeServerKit(landing.NodeId)", tray)
        Assert.Contains("ShowShareMainKit(", tray)

        For Each vbPath As String In Directory.EnumerateFiles(companionDir, "*.vb", SearchOption.AllDirectories)
            Dim name As String = Path.GetFileName(vbPath)
            If String.Equals(name, "Qr_Zoom_Form.vb", StringComparison.OrdinalIgnoreCase) OrElse
               String.Equals(name, "Camera_Scan_Form.vb", StringComparison.OrdinalIgnoreCase) Then
                Continue For
            End If
            Dim text As String = File.ReadAllText(vbPath)
            Assert.DoesNotContain("Qr_Zoom_Form.ShowImage(", text)
            Assert.DoesNotContain("New Camera_Scan_Form(", text)
        Next
    End Sub

End Class
