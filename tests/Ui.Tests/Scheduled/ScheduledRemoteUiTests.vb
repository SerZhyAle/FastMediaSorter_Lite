Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Sza.UiKit.Model
Imports Xunit

''' <summary>
''' UI model facts for the remote-schedule requester button on <see cref="ScheduledPage"/>
''' and guided dialogs in <see cref="ScheduledRemoteDialog"/> (FMSWIN-0887).
''' </summary>
<Collection("UiSerial")>
<Trait("Kind", "UiModel")>
Public Class ScheduledRemoteUiTests

    <Fact>
    Public Sub ScheduledPage_AddsRemoteToolbarButton_AndKeepsHeaderButtonsUnchanged()
        Using SceneLanguage.Apply("en")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim page As ListPage = ScheduledPage.Build(ctx.Scheduled)
            Assert.Equal({"managerSchedJournal", "managerSchedOpenShare"},
                         page.Commands.Select(Function(c) c.Id).ToArray())
            Dim list = DirectCast(page.List, ListSpec(Of ScheduledListRow))
            Assert.Contains(list.Commands, Function(c) c.Id = "managerSchedRemote")
        End Using
    End Sub

    <Fact>
    Public Sub DevicePicker_IncludesWatchWithoutScheduleCapability()
        Using SceneLanguage.Apply("en")
            Dim phone As New ExchangeDeviceRecord("{}", "dev-phone", "Phone", "fms-android", "1.0", "Android",
                                                  Array.Empty(Of String)(), "online", "",
                                                  capabilities:=New String() {"e2e-v1", "schedule-v1"})
            Dim watch As New ExchangeDeviceRecord("{}", "dev-watch", "Watch", "fms-wear", "1.0", "WearOS",
                                                  Array.Empty(Of String)(), "online", "",
                                                  capabilities:=New String() {"e2e-v1"})
            Dim picked As ExchangeDeviceRecord = Nothing
            Dim dlg As EditorDialog = ScheduledRemoteDialog.BuildDevicePicker(
                New ExchangeDeviceRecord() {phone, watch},
                Sub(d) picked = d)
            Dim row As ChoiceSetting = DirectCast(dlg.Groups(0).Rows.Single(Function(r) r.Id = "remote-device-id"), ChoiceSetting)
            Dim ids As String() = row.Choices.Invoke().Select(Function(c) c.Id).ToArray()
            Assert.Equal({"dev-phone", "dev-watch"}, ids)

            dlg.Draft.SetValue("remote-device-id", "dev-watch")
            Dim res As DraftResult = dlg.Save.Invoke(dlg.Draft, CancellationToken.None).GetAwaiter().GetResult()
            Assert.True(res.IsApplied)
            Assert.NotNull(picked)
            Assert.Equal("dev-watch", picked.DeviceId)
        End Using
    End Sub

    <Fact>
    Public Sub DeviceLabel_IncludesProgramLabelEvenWhenNameContainsParentheses()
        Dim prev As Func(Of ExchangeDeviceRecord, String) = ScheduledRemoteDialog.ProgramLabel
        Try
            ScheduledRemoteDialog.ProgramLabel = Function(dev) ExternalControlWords.ProgramDisplayName(dev.Product)
            Dim pc As New ExchangeDeviceRecord("{}", "dev-pc", "MARK (FMS Share)", "fms-windows", "1.0", "Windows",
                                               Array.Empty(Of String)(), "online", "")
            Dim label As String = ScheduledRemoteDialog.DeviceLabel(pc)
            Assert.Contains("MARK (FMS Share)", label)
            Assert.Contains(ProductNames.Full, label)
        Finally
            ScheduledRemoteDialog.ProgramLabel = prev
        End Try
    End Sub

    <Fact>
    Public Async Function OperationEditor_SurfacesPlainWordRefusalsAndSavesPlainCopy() As Task
        Using SceneLanguage.Apply("en")
            Dim phone As New ExchangeDeviceRecord("{}", "dev-phone", "Phone", "fms-android", "1.0", "Android",
                                                  Array.Empty(Of String)(), "online", "",
                                                  capabilities:=New String() {"e2e-v1", "schedule-v1"})
            Dim places As IReadOnlyList(Of RemoteSchedulePlace) = New RemoteSchedulePlace() {
                New RemoteSchedulePlace("dev-phone", "res-1", "Camera", False),
                New RemoteSchedulePlace("dev-phone", "res-2", "Archive", False)}

            Dim editor As EditorDialog = ScheduledRemoteDialog.BuildOperationEditor(
                phone, places, Nothing,
                Function(opId, def, ct)
                    If String.Equals(def.Conflict, "keep-both", StringComparison.Ordinal) Then
                        Return Task.FromResult(New RemoteScheduleReply(
                            RemoteScheduleReplyKind.RefusedByTarget, "r1", phone.DeviceId, "unsupported", "definition.conflict"))
                    End If
                    If def.DeleteOriginalsAfterVerify.GetValueOrDefault(False) Then
                        Return Task.FromResult(New RemoteScheduleReply(
                            RemoteScheduleReplyKind.RefusedByTarget, "r2", phone.DeviceId, "unsupported", "definition.deleteOriginalsAfterVerify"))
                    End If
                    Return Task.FromResult(New RemoteScheduleReply(
                        RemoteScheduleReplyKind.Ok, "r3", phone.DeviceId, operationId:="op-saved"))
                End Function)

            editor.Draft.SetValue("action", "copy")
            editor.Draft.SetValue("conflict", "keep-both")
            Dim keepBothResult As DraftResult = Await editor.Save.Invoke(editor.Draft, CancellationToken.None)
            Assert.False(keepBothResult.IsApplied)
            Assert.Contains("duplicate-file rule (keep both)", keepBothResult.Issues.Single().Message)
            Assert.DoesNotContain("definition.conflict", keepBothResult.Issues.Single().Message)

            editor.Draft.SetValue("action", "archive")
            editor.Draft.SetValue("conflict", "skip")
            editor.Draft.SetValue("verify-before-delete", True)
            Dim verifyResult As DraftResult = Await editor.Save.Invoke(editor.Draft, CancellationToken.None)
            Assert.False(verifyResult.IsApplied)
            Assert.Contains("verify before deleting originals", verifyResult.Issues.Single().Message)

            editor.Draft.SetValue("action", "copy")
            editor.Draft.SetValue("conflict", "skip")
            Dim copyResult As DraftResult = Await editor.Save.Invoke(editor.Draft, CancellationToken.None)
            Assert.True(copyResult.IsApplied)
        End Using
    End Function

End Class
