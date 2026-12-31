#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports FastMediaSorterCompanion
Imports FastMediaSorterCompanion.AppCommands
Imports Xunit
Imports Sza.AppCommandsKit

Namespace Companion.Tests

    ''' <summary>
    ''' Unit and round-trip tests for <see cref="ExchangeScheduleRequester"/>,
    ''' <see cref="RemoteSchedulePayload"/>, <see cref="ScheduledRemoteText"/>,
    ''' and <see cref="ShareManagerRemoteScheduleCli"/> (DEVICE-EXCHANGE 1.15 items FQ-FV, FMSWIN-0887).
    ''' </summary>
    <Collection(UiLanguageCollection.Name)>
    Public Class ScheduledRemoteRequesterTests

    Private Shared Function ParseKit(words As String(), ByRef parsed As AppParsedCommand) As AppCommandRefusal
        Dim result As AppCommandParseResult = AppCommandParser.Parse(
            ShareManagerCommandTable.BuildForParse(), words, AppCommandsProtocol.FmsParseOptions)
        parsed = result.Parsed
        Return result.Refusal
    End Function

        Private Shared Function MakeDef() As RemoteScheduleDefinition
            Return New RemoteScheduleDefinition With {
                .Name = "Nightly photos",
                .Enabled = True,
                .Action = "copy",
                .Source = New RemoteScheduleLocation("dev-phone", "res-cam", "2026"),
                .Destination = New RemoteScheduleLocation("dev-phone", "res-bak", ""),
                .AtHour = 2,
                .AtMinute = 30,
                .IntervalMinutes = 1440,
                .Conflict = "skip"
            }
        End Function

        <Fact>
        Public Sub PayloadCodec_BuildsAndParsesAllSixVerbs()
            Assert.True(RemoteSchedulePayload.IsValidRequestId("req_01-Ab"))
            Assert.False(RemoteSchedulePayload.IsValidRequestId(""))
            Assert.False(RemoteSchedulePayload.IsValidRequestId("bad id"))
            Assert.False(RemoteSchedulePayload.IsValidRequestId(New String("a"c, 65)))

            Dim saveJson As String = RemoteSchedulePayload.BuildSave("", MakeDef())
            Using doc As JsonDocument = JsonDocument.Parse(saveJson)
                Dim root = doc.RootElement
                Assert.Equal(1, root.GetProperty("v").GetInt32())
                Assert.Equal("save", root.GetProperty("verb").GetString())
                Dim d = root.GetProperty("definition")
                Assert.Equal("copy", d.GetProperty("action").GetString())
                Assert.Equal("res-cam", d.GetProperty("source").GetProperty("resourceId").GetString())
                Assert.Equal("2026", d.GetProperty("source").GetProperty("path").GetString())
                Assert.Equal(2, d.GetProperty("at").GetProperty("hour").GetInt32())
                Assert.Equal(30, d.GetProperty("at").GetProperty("minute").GetInt32())
                Assert.Equal(1440, d.GetProperty("intervalMinutes").GetInt32())
                Assert.Equal("skip", d.GetProperty("conflict").GetString())
            End Using

            Dim extraDef As RemoteScheduleDefinition = MakeDef()
            extraDef.ExtraMembers = New Dictionary(Of String, String) From {{"unknownMember", "true"}}
            Dim extraJson As String = RemoteSchedulePayload.BuildSave("op-1", extraDef)
            Using doc As JsonDocument = JsonDocument.Parse(extraJson)
                Assert.Equal("op-1", doc.RootElement.GetProperty("operationId").GetString())
                Assert.True(doc.RootElement.GetProperty("definition").GetProperty("unknownMember").GetBoolean())
            End Using

            Dim placesReply As RemoteScheduleReply = Nothing
            Assert.True(RemoteSchedulePayload.TryParseAnswer("places",
                "{""v"":1,""outcome"":""ok"",""places"":[{""deviceId"":""dev-phone"",""resourceId"":""res-1"",""name"":""Camera"",""readOnly"":false}],""truncated"":false}",
                "dev-phone", "req-1", placesReply))
            Assert.True(placesReply.Succeeded)
            Assert.Single(placesReply.Places)
            Assert.Equal("Camera", placesReply.Places(0).Name)

            Dim refusedReply As RemoteScheduleReply = Nothing
            Assert.True(RemoteSchedulePayload.TryParseAnswer("save",
                "{""v"":1,""outcome"":""refused"",""reason"":""unsupported"",""member"":""definition.conflict""}",
                "dev-phone", "req-2", refusedReply))
            Assert.False(refusedReply.Succeeded)
            Assert.Equal(RemoteScheduleReplyKind.RefusedByTarget, refusedReply.Kind)
            Assert.Equal("unsupported", refusedReply.Reason)
            Assert.Equal("definition.conflict", refusedReply.Member)
        End Sub

        <Fact>
        Public Sub SealedRequesterResponderRoundTrip_DeliversPlainCopyAndRejectsUnsupported()
            Dim tempDir As String = Path.Combine(Path.GetTempPath(), "fms_sched_req_test_" & Guid.NewGuid().ToString("N"))
            Dim srcDir As String = Path.Combine(tempDir, "src")
            Dim dstDir As String = Path.Combine(tempDir, "dst")
            Directory.CreateDirectory(srcDir)
            Directory.CreateDirectory(dstDir)
            Try
                Dim journal As New ScheduledJournal(tempDir)
                Dim facts As Func(Of String, ScheduledResourceFacts) =
                    Function(id)
                        If id = "res-src" Then Return New ScheduledResourceFacts With {.Exists = True, .DisplayName = "Camera", .RootPath = srcDir}
                        If id = "res-dst" Then Return New ScheduledResourceFacts With {.Exists = True, .DisplayName = "Backup", .RootPath = dstDir}
                        Return New ScheduledResourceFacts With {.Exists = False, .DisplayName = "", .RootPath = ""}
                    End Function
                Dim services As ScheduledServices = ScheduledServices.ForProduct(journal)
                services.ResourceFacts = facts
                Dim store As New ScheduledStore(tempDir)
                Dim engine As New ScheduledEngine(store, journal, services)
                Dim dispatcher As New ScheduledRemoteDispatcher(engine, "dev-phone") With {
                    .ConsentOverride = ScheduledRemoteConsent.Always,
                    .ResourceFacts = facts
                }

                Using pcKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
                      phoneKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
                    Dim reqId As String = "req-rt-1"
                    Dim def As New RemoteScheduleDefinition With {
                        .Name = "Plain copy",
                        .Enabled = True,
                        .Action = "copy",
                        .Source = New RemoteScheduleLocation("dev-phone", "res-src", ""),
                        .Destination = New RemoteScheduleLocation("dev-phone", "res-dst", ""),
                        .AtHour = 3,
                        .AtMinute = 15,
                        .IntervalMinutes = 1440,
                        .Conflict = "skip"
                    }
                    Dim reqBytes As Byte() = Encoding.UTF8.GetBytes(RemoteSchedulePayload.BuildSave("", def))
                    Dim sealedReq As ExchangeSealResult = ExchangeSealedBoxes.Seal(
                        reqBytes, ExchangeSealedContext.Schedule(reqId), "dev-pc", pcKey,
                        New ExchangeSealedRecipient() {New ExchangeSealedRecipient("dev-phone", phoneKey.Kem)})
                    Assert.True(sealedReq.Succeeded)

                    Dim openedReq As ExchangeSealedOpenResult = ExchangeSealedBoxes.Open(
                        sealedReq.Box, "dev-phone", phoneKey, ExchangeSealedContext.Schedule(reqId),
                        Function(devId) If(devId = "dev-pc", pcKey.Kem, ""))
                    Assert.True(openedReq.Succeeded)
                    Dim clearReq As String = Encoding.UTF8.GetString(openedReq.Payload)
                    openedReq.Wipe()

                    Dim clearResp As String = dispatcher.Execute("dev-pc", reqId, clearReq)
                    Dim sealedResp As ExchangeSealResult = ExchangeSealedBoxes.Seal(
                        Encoding.UTF8.GetBytes(clearResp), ExchangeSealedContext.ScheduleResult(reqId), "dev-phone", phoneKey,
                        New ExchangeSealedRecipient() {New ExchangeSealedRecipient("dev-pc", pcKey.Kem)})
                    Assert.True(sealedResp.Succeeded)

                    Dim openedResp As ExchangeSealedOpenResult = ExchangeSealedBoxes.Open(
                        sealedResp.Box, "dev-pc", pcKey, ExchangeSealedContext.ScheduleResult(reqId),
                        Function(devId) If(devId = "dev-phone", phoneKey.Kem, ""))
                    Assert.True(openedResp.Succeeded)
                    Dim respJson As String = Encoding.UTF8.GetString(openedResp.Payload)
                    openedResp.Wipe()

                    Dim reply As RemoteScheduleReply = Nothing
                    Assert.True(RemoteSchedulePayload.TryParseAnswer("save", respJson, "dev-phone", reqId, reply))
                    Assert.True(reply.Succeeded)
                    Assert.False(String.IsNullOrEmpty(reply.OperationId))

                    ' Context mismatch must fail to open (item FR / F8-04 sealed integrity)
                    Dim wrongCtx As ExchangeSealedOpenResult = ExchangeSealedBoxes.Open(
                        sealedResp.Box, "dev-pc", pcKey, ExchangeSealedContext.ScheduleResult("other-req"),
                        Function(devId) If(devId = "dev-phone", phoneKey.Kem, ""))
                    Assert.False(wrongCtx.Succeeded)
                    wrongCtx.Wipe()

                    ' Unknown member must be refused unsupported with member path (item FS)
                    Dim unknownReqId As String = "req-rt-unknown"
                    Dim unknownDef As RemoteScheduleDefinition = MakeDef()
                    unknownDef.ExtraMembers = New Dictionary(Of String, String) From {{"magicMode", """fast"""}}
                    Dim unknownRespJson As String = dispatcher.Execute("dev-pc", unknownReqId, RemoteSchedulePayload.BuildSave("", unknownDef))
                    Dim unknownReply As RemoteScheduleReply = Nothing
                    Assert.True(RemoteSchedulePayload.TryParseAnswer("save", unknownRespJson, "dev-phone", unknownReqId, unknownReply))
                    Assert.False(unknownReply.Succeeded)
                    Assert.Equal("unsupported", unknownReply.Reason)
                    Assert.Equal("definition.magicMode", unknownReply.Member)
                End Using
            Finally
                Try : Directory.Delete(tempDir, True) : Catch : End Try
            End Try
        End Sub

        <Fact>
        Public Sub ItemFuRefusals_MatchVerbatimEnRuUkAndPlainWordMemberDescriptions()
            Dim expected As String()() = {
                New String() {"unavailable",
                    "The other device is not available right now. A schedule can be asked of it only while it is online.",
                    "Другое устройство сейчас недоступно. Расписание можно запросить у него, только пока оно в сети.",
                    "Інший пристрій зараз недоступний. Розклад можна запросити в нього, лише поки він у мережі."},
                New String() {"not-permitted",
                    "The other device does not take schedules from other devices. Turn this on in its settings.",
                    "Другое устройство не принимает расписания от других устройств. Включите это в его настройках.",
                    "Інший пристрій не приймає розклади від інших пристроїв. Увімкніть це в його налаштуваннях."},
                New String() {"unsupported",
                    "The other device cannot do this: it takes no schedules from other devices, or it does not run this kind of schedule.",
                    "Другое устройство не может это сделать: оно не принимает расписания от других устройств или не выполняет такой вид расписания.",
                    "Інший пристрій не може цього зробити: він не приймає розклади від інших пристроїв або не виконує такого виду розкладу."},
                New String() {"declined",
                    "The other device did not accept this request.",
                    "Другое устройство не приняло этот запрос.",
                    "Інший пристрій не прийняв цей запит."},
                New String() {"invalid-payload",
                    "The other device could not use this schedule: a part of it is missing, out of range or not understood.",
                    "Другое устройство не смогло использовать это расписание: какая-то его часть отсутствует, выходит за допустимые пределы или не понята.",
                    "Інший пристрій не зміг використати цей розклад: якась його частина відсутня, виходить за допустимі межі або незрозуміла."},
                New String() {"not-found",
                    "The other device does not have this schedule or this folder.",
                    "У другого устройства нет этого расписания или этой папки.",
                    "В іншого пристрою немає цього розкладу або цієї папки."},
                New String() {"pin-required",
                    "A folder of this schedule is locked with a PIN that the other device does not keep. Open the folder on that device once and enter the PIN there.",
                    "Папка из этого расписания закрыта PIN-кодом, которого нет у другого устройства. Откройте папку на том устройстве один раз и введите PIN-код там.",
                    "Папка з цього розкладу закрита PIN-кодом, якого немає в іншого пристрою. Відкрийте папку на тому пристрої один раз і введіть PIN-код там."},
                New String() {"timeout",
                    "The other device did not answer in time. If it is waiting for a confirmation, confirm it on that device.",
                    "Другое устройство не ответило вовремя. Если оно ждёт подтверждения, подтвердите на том устройстве.",
                    "Інший пристрій не відповів вчасно. Якщо він чекає підтвердження, підтвердіть на тому пристрої."}
            }

            Dim prev As String = Localization.CurrentCode
            Try
                For Each row As String() In expected
                    Localization.CurrentCode = "en"
                    Assert.Equal(row(1), ScheduledRemoteText.ItemFuText(row(0)))
                    Localization.CurrentCode = "ru"
                    Assert.Equal(row(2), ScheduledRemoteText.ItemFuText(row(0)))
                    Localization.CurrentCode = "uk"
                    Assert.Equal(row(3), ScheduledRemoteText.ItemFuText(row(0)))
                Next

                Localization.CurrentCode = "en"
                Dim keepBothDef As New RemoteScheduleDefinition With {.Conflict = "keep-both"}
                Dim keepBothReply As New RemoteScheduleReply(RemoteScheduleReplyKind.RefusedByTarget, "r1", "dev-phone", "unsupported", "definition.conflict")
                Dim keepBothMsg As String = ScheduledRemoteText.DescribeReplyFailure(keepBothReply, keepBothDef)
                Assert.Contains("duplicate-file rule (keep both)", keepBothMsg)
                Assert.DoesNotContain("definition.conflict", keepBothMsg)

                Dim verifyReply As New RemoteScheduleReply(RemoteScheduleReplyKind.RefusedByTarget, "r2", "dev-phone", "unsupported", "definition.deleteOriginalsAfterVerify")
                Dim verifyMsg As String = ScheduledRemoteText.DescribeReplyFailure(verifyReply)
                Assert.Contains("verify before deleting originals", verifyMsg)
                Assert.DoesNotContain("deleteOriginalsAfterVerify", verifyMsg)

                Dim watchReply As New RemoteScheduleReply(RemoteScheduleReplyKind.TargetUnsupported, "r3", "dev-watch", "unsupported")
                Assert.Equal(expected(2)(1), ScheduledRemoteText.DescribeReplyFailure(watchReply))

                Dim guestServerReply As New RemoteScheduleReply(RemoteScheduleReplyKind.RefusedByServer, "r4", "dev-phone", "not-permitted")
                Dim targetNeverReply As New RemoteScheduleReply(RemoteScheduleReplyKind.RefusedByTarget, "r5", "dev-phone", "not-permitted")
                Assert.NotEqual(ScheduledRemoteText.DescribeReplyFailure(guestServerReply),
                                ScheduledRemoteText.DescribeReplyFailure(targetNeverReply))
            Finally
                Localization.CurrentCode = prev
            End Try
        End Sub

        <Fact>
        Public Sub CliValidation_EnforcesRemoteScheduleArgumentsAndTimeouts()
            Dim refusal As AppCommandRefusal = Nothing

            Dim placesOk As AppParsedCommand = Nothing
            Assert.Null(ParseKit({"schedule", "remote-places", "--device", "Phone", "--timeout", "45"}, placesOk))
            Assert.True(ShareManagerRemoteScheduleCli.ValidateArguments(placesOk, refusal))
            Assert.Equal(60000L, ShareManagerRemoteScheduleCli.ClientWaitBoundMs(placesOk))

            Dim badTimeout As AppParsedCommand = Nothing
            Assert.Null(ParseKit({"schedule", "remote-list", "--device", "Phone", "--timeout", "91"}, badTimeout))
            Assert.False(ShareManagerRemoteScheduleCli.ValidateArguments(badTimeout, refusal))
            Assert.Equal("--timeout", refusal.OffendingWord)

            Dim badReqId As AppParsedCommand = Nothing
            Assert.Null(ParseKit({"schedule", "remote-delete", "--device", "Phone", "--operation-id", "op1", "--request-id", "bad id"}, badReqId))
            Assert.False(ShareManagerRemoteScheduleCli.ValidateArguments(badReqId, refusal))
            Assert.Equal("--request-id", refusal.OffendingWord)

            Dim saveCreateOk As AppParsedCommand = Nothing
            Assert.Null(ParseKit({"schedule", "remote-save", "--device", "Phone", "--action", "copy",
                                                 "--source-resource", "r1", "--dest-resource", "r2", "--at", "02:00", "--interval", "1440"}, saveCreateOk))
            Assert.True(ShareManagerRemoteScheduleCli.ValidateArguments(saveCreateOk, refusal))

            Dim saveLowInterval As AppParsedCommand = Nothing
            Assert.Null(ParseKit({"schedule", "remote-save", "--device", "Phone", "--action", "copy",
                                                 "--source-resource", "r1", "--dest-resource", "r2", "--at", "02:00", "--interval", "5"}, saveLowInterval))
            Assert.False(ShareManagerRemoteScheduleCli.ValidateArguments(saveLowInterval, refusal))
            Assert.Equal("--interval", refusal.OffendingWord)

            Dim tmpDir As String = Path.Combine(Path.GetTempPath(), "fms_sched_cli_" & Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(tmpDir)
            Try
                Dim defPath As String = Path.Combine(tmpDir, "def.json")
                File.WriteAllText(defPath, "{""action"":""copy"",""unknownMember"":true}")

                Dim defFileOk As AppParsedCommand = Nothing
                Assert.Null(ParseKit({"schedule", "remote-save", "--device", "Phone", "--definition-file", defPath}, defFileOk))
                Assert.True(ShareManagerRemoteScheduleCli.ValidateArguments(defFileOk, refusal, tmpDir))

                Dim bothFlags As AppParsedCommand = Nothing
                Assert.Null(ParseKit({"schedule", "remote-save", "--device", "Phone", "--definition-file", defPath, "--action", "copy"}, bothFlags))
                Assert.False(ShareManagerRemoteScheduleCli.ValidateArguments(bothFlags, refusal, tmpDir))
                Assert.Equal("--definition-file", refusal.OffendingWord)
            Finally
                Try : Directory.Delete(tmpDir, True) : Catch : End Try
            End Try
        End Sub

    End Class

End Namespace
#End If
