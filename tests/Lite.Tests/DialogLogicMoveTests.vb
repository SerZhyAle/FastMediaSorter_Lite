#If Not NETFRAMEWORK Then
Imports System.IO
Imports System.Net
Imports fmsl
Imports Xunit

Public NotInheritable Class DialogLogicMoveTests
    <Fact>
    Public Sub Percent_is_clamped()
        Assert.Equal(VideoConvertText.Percent(0), VideoConvertText.Percent(-1))
        Assert.Equal(VideoConvertText.Percent(100), VideoConvertText.Percent(101))
    End Sub

    <Fact>
    Public Sub Download_detail_prefers_the_works_own_line()
        Assert.Equal("Preparing", DownloadProgressText.Detail(New DownloadReport With {
            .BytesDone = 1024, .BytesTotal = 2048, .Detail = "Preparing"
        }))
    End Sub

    <Fact>
    Public Sub Download_detail_without_total_shows_done_only()
        Dim report As New DownloadReport With {.BytesDone = 1024L * 1024L}
        Assert.Equal(Localization.TF("{0} МБ", DownloadProgressText.Megabytes(report.BytesDone)), DownloadProgressText.Detail(report))
        Assert.Null(DownloadProgressText.Detail(New DownloadReport()))
    End Sub

    <Fact>
    Public Sub Batch_rows_are_worst_first_and_stable()
        Dim report As New BatchReport()
        report.Results.Add(New BatchItemResult With {.Path = "done", .State = BatchItemState.Done})
        report.Results.Add(New BatchItemResult With {.Path = "first", .State = BatchItemState.Failed})
        report.Results.Add(New BatchItemResult With {.Path = "second", .State = BatchItemState.Failed})
        Assert.Equal("first" & Environment.NewLine & "second" & Environment.NewLine & "done",
                     BatchReportCommands.CopyText(Array.Empty(Of BatchItemResult)(), report.RowsWorstFirst()))
    End Sub

    <Fact>
    Public Sub Batch_copy_takes_every_row_when_none_is_selected()
        Dim first As New BatchItemResult With {.Path = "first"}
        Dim second As New BatchItemResult With {.Path = "second"}
        Assert.Equal("first" & Environment.NewLine & "second",
                     BatchReportCommands.CopyText(Array.Empty(Of BatchItemResult)(), {first, second}))
        Assert.Equal("second", BatchReportCommands.CopyText({second}, {first, second}))
    End Sub

    <Fact>
    Public Sub File_details_line_drops_an_empty_value()
        Assert.Equal("Name", FileDetailsReport.LineOf("Name", ""))
    End Sub

    <Fact>
    Public Sub File_details_text_has_the_shape_the_form_writes()
        Dim root As New DirectoryInfo(AppContext.BaseDirectory)
        While root IsNot Nothing AndAlso Not File.Exists(Path.Combine(root.FullName, "src", "File_Details_Form.vb"))
            root = root.Parent
        End While
        Assert.NotNull(root)
        Dim form As String = File.ReadAllText(Path.Combine(root.FullName, "src", "File_Details_Form.vb"))
        Assert.Contains("Localization.TF(""{0}: {1}"", Localization.T(row.LabelKey), Localization.LtrValue(row.Value))", form)
        Assert.Contains("Localization.PlainValue(box.Text)", form)

        Dim section As New FileDetailSection("Section")
        section.Add("Label", "Value")
        Dim expected As String = String.Join(Environment.NewLine,
            {Localization.T(section.TitleKey), Localization.TF("{0}: {1}", Localization.T("Label"), "Value"), "", ""})
        Assert.Equal(expected, FileDetailsReport.ToText({section}))
    End Sub

    <Fact>
    Public Sub Diagnosis_settings_step_prefers_the_marked_step()
        Dim result As New ConnectionDiagnosisResult(Nothing, ConnectionDiagnosisTarget.Server, ConnectionDiagnosisApplies.Network)
        result.WalkedSteps.Add(ConnectionDiagnosisStep.WindowsPublicNetwork)
        result.WalkedSteps.Add(ConnectionDiagnosisStep.DeviceClock)
        Assert.Equal(Of ConnectionDiagnosisStep?)(ConnectionDiagnosisStep.WindowsPublicNetwork, ConnectionDiagnosisActions.SettingsStep(result))
        result.FirstFailedStep = ConnectionDiagnosisStep.DeviceClock
        Assert.Equal(Of ConnectionDiagnosisStep?)(ConnectionDiagnosisStep.DeviceClock, ConnectionDiagnosisActions.SettingsStep(result))
    End Sub

    <Fact>
    Public Sub Pin_refusal_is_a_sentence()
        Assert.Equal(Localization.T("Введите PIN-код"), ResourceCredentialRules.Check("", pinMode:=True))
    End Sub

    <Fact>
    Public Sub Password_is_never_trimmed()
        Assert.Null(ResourceCredentialRules.Check(" ", pinMode:=False))
    End Sub

    <Fact>
    Public Sub Password_verdict_counts_code_points()
        Assert.Equal(0, ExchangePasswordVerdict.Of("Aa123456" & Char.ConvertFromUtf32(&H1F600)))
        Assert.Equal(-1, ExchangePasswordVerdict.Of("Aa1234567" & Char.ConvertFromUtf32(&H1F600)))
    End Sub

    <Fact>
    Public Sub Live_open_refuses_an_empty_input()
        Dim request = LiveOpenFlow.Classify(" ", isLive:=False)
        Assert.Equal(Localization.T("Введите адрес или код трансляции"), request.Refusal)
        Assert.Null(request.Descriptor)
        Assert.Null(request.OnDemandUrl)
    End Sub

    <Fact>
    Public Sub Encoding_verdict_counts()
        Assert.Equal(Localization.TF("Не читаются в этой кодировке: {0} знаков в начале файла", "3"),
                     TextEncodingChoice.VerdictText(3))
    End Sub

    <Fact>
    Public Sub Phone_intake_url_can_use_loopback_for_local_testing()
        Using intake = PhoneCodeIntake.Start(IPAddress.Loopback)
            Assert.True(New Uri(intake.Url).IsLoopback)
        End Using
    End Sub

    <Fact>
    Public Sub Doors_are_empty_by_default()
        Assert.Null(ViewerDialogDoors.AskPasswordDoor)
        Assert.Null(ViewerDialogDoors.ChangePasswordDoor)
        Assert.Null(ViewerDialogDoors.StandardDoor)
        Assert.Null(ViewerDialogDoors.ConnectDoor)
        Assert.Null(ViewerDialogDoors.ReceivePhoneCodeDoor)
        Assert.Null(ViewerDialogDoors.ExportDoor)
        Assert.Null(Download_Progress_Form.KitDoor)
        Assert.Null(Connection_Diagnosis_Dialog.KitDoor)
        Assert.Null(ResourcePinPromptUi.KitDoor)
    End Sub

    <Fact>
    Public Sub Secret_answer_to_string_names_no_secret()
        Dim answer As New SecretAnswer("top-secret-password", True)
        Assert.DoesNotContain("top-secret-password", answer.ToString(), StringComparison.Ordinal)
        Assert.Equal("SecretAnswer", answer.ToString())
    End Sub
End Class
#End If
