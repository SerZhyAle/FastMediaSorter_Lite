Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports FastMediaSorterCompanion
Imports FastMediaSorterCompanion.AppCommands
Imports Xunit

''' <summary>`exchange ask` / `exchange ask-cancel` (FMSWIN-0803, REMOTE-CONTROL 0.25 rule 30): argument checks, device
''' matching and the outcome-to-exit mapping, all without a manager, an agent or a network.</summary>
Public Class ShareManagerAskCliTests

    Private Shared Function Parse(ParamArray words As String()) As ParsedCommand
        Dim parsed As ParsedCommand = Nothing
        Assert.Null(CommandLineParser.Parse(words, ShareManagerCommandTable.Build(), parsed))
        Return parsed
    End Function

    Private Shared Function Refused(ParamArray words As String()) As String
        Dim refusal As ParseRefusal = Nothing
        If ShareManagerAskCli.ValidateArguments(Parse(words), refusal) Then Return Nothing
        Return refusal.Token
    End Function

    Private Shared Function Dev(id As String, name As String, Optional product As String = "fms-android") As RemoteControlTargetDevice
        Return New RemoteControlTargetDevice(id, name, product, RemoteControlTransportKind.Server, True, "", "kem")
    End Function

    <Fact>
    Public Sub A_question_with_two_to_four_distinct_answers_passes()
        Assert.Null(Refused("exchange", "ask", "--device", "Phone", "--question", "Which view?", "--option", "grid", "--option", "list"))
        Assert.Null(Refused("exchange", "ask", "--device", "Phone", "--device", "Tablet", "--question", "Go?", "--option", "yes",
                            "--option", "no", "--option", "later", "--option", "never", "--timeout", "480", "--default", "later",
                            "--question-id", "build-42"))
    End Sub

    <Fact>
    Public Sub Out_of_bounds_arguments_are_refused_by_name()
        Assert.Equal("--option", Refused("exchange", "ask", "--device", "P", "--question", "Q", "--option", "one"))
        Assert.Equal("--option", Refused("exchange", "ask", "--device", "P", "--question", "Q", "--option", "a", "--option", "a"))
        Assert.Equal("--option", Refused("exchange", "ask", "--device", "P", "--question", "Q", "--option", "a", "--option", "b",
                                         "--option", "c", "--option", "d", "--option", "e"))
        Assert.Equal("--option", Refused("exchange", "ask", "--device", "P", "--question", "Q", "--option", New String("x"c, 41), "--option", "b"))
        Assert.Equal("--question", Refused("exchange", "ask", "--device", "P", "--question", New String("q"c, 201), "--option", "a", "--option", "b"))
        Assert.Equal("--timeout", Refused("exchange", "ask", "--device", "P", "--question", "Q", "--option", "a", "--option", "b", "--timeout", "481"))
        Assert.Equal("--timeout", Refused("exchange", "ask", "--device", "P", "--question", "Q", "--option", "a", "--option", "b", "--timeout", "9"))
        Assert.Equal("--default", Refused("exchange", "ask", "--device", "P", "--question", "Q", "--option", "a", "--option", "b", "--default", "c"))
        Assert.Equal("--question-id", Refused("exchange", "ask", "--device", "P", "--question", "Q", "--option", "a", "--option", "b",
                                              "--question-id", "no spaces"))
        Assert.Equal("--question-id", Refused("exchange", "ask-cancel", "--question-id", "bad/id"))
        Assert.Null(Refused("exchange", "ask-cancel", "--question-id", "build-42", "--device", "Phone"))
    End Sub

    <Fact>
    Public Sub The_longest_question_still_fits_one_command()
        Assert.True(ShareManagerAskCli.CapMs(ShareManagerCommandTable.AskMaxTimeoutSeconds) < CommandBounds.MaxCompletionMs)
        Assert.Equal(390000, ShareManagerAskCli.CapMs(300))
    End Sub

    <Fact>
    Public Sub Devices_match_by_id_then_name_then_unique_part()
        Dim list As New List(Of RemoteControlTargetDevice) From {Dev("id-1", "Pixel 9"), Dev("id-2", "Pixel Watch"), Dev("id-3", "Tablet")}
        Dim candidates As List(Of RemoteControlTargetDevice) = Nothing
        Assert.Equal("id-2", ShareManagerAskCli.ResolveDevice(list, "id-2", candidates).DeviceId)
        Assert.Equal("id-1", ShareManagerAskCli.ResolveDevice(list, "pixel 9", candidates).DeviceId)
        Assert.Equal("id-3", ShareManagerAskCli.ResolveDevice(list, "tab", candidates).DeviceId)
        Assert.Null(ShareManagerAskCli.ResolveDevice(list, "Pixel", candidates))
        Assert.Equal(2, candidates.Count)
        Assert.Null(ShareManagerAskCli.ResolveDevice(list, "Laptop", candidates))
        Assert.Empty(candidates)
    End Sub

    Private Shared Function Question() As RemoteControlPhoneQuestion
        Dim q As RemoteControlPhoneQuestion = Nothing
        Assert.Null(RemoteControlPhoneQuestion.TryCreate("q-1", "Go?", {"yes", "no"}, 60, q))
        Return q
    End Function

    Private Shared Function Result(outcome As String, Optional answer As String = Nothing, Optional index As Integer? = Nothing,
                                   Optional by As RemoteControlTargetDevice = Nothing) As PhoneQuestionResult
        Dim targets As New List(Of PhoneQuestionTarget) From {New PhoneQuestionTarget("id-1", "Pixel 9", outcome, product:="fms-android")}
        Return New PhoneQuestionResult(outcome, answer, index, by, targets, Nothing)
    End Function

    <Fact>
    Public Sub Outcomes_map_to_the_table_exit_codes()
        Dim answered As CommandResponse = ShareManagerAskCli.Answer("r", Question(), Nothing,
                                                                    Result(PhoneQuestionOutcomes.Answered, "no", 1, Dev("id-1", "Pixel 9")))
        Assert.Equal(0, answered.ExitCode)
        Assert.Equal("no", answered.Data.GetString("answer"))
        Assert.Equal("id-1", answered.Data.GetString("deviceId"))
        Assert.Contains("Pixel 9 - Fast Media Sorter & Organizer for Android", answered.Message)
        Dim rawDevices As Object = Nothing
        Assert.True(answered.Data.TryGet("devices", rawDevices))
        Dim deviceRow As JsonObject = DirectCast(DirectCast(rawDevices, List(Of Object))(0), JsonObject)
        Assert.Equal("fms-android", deviceRow.GetString("product"))
        Dim ambLabels As String = ShareManagerAskCli.Labels(New List(Of RemoteControlTargetDevice) From {
            Dev("id-a", "Phone (Work)", "fms-android"),
            Dev("id-b", "Phone (Work)", "fms-windows")})
        Assert.Contains("Phone (Work) - Fast Media Sorter & Organizer for Android (id-a)", ambLabels)
        Assert.Contains("Phone (Work) - " & ProductNames.Full & " (id-b)", ambLabels)

        Dim defaulted As CommandResponse = ShareManagerAskCli.Answer("r", Question(), "yes", Result(PhoneQuestionOutcomes.NoReply))
        Assert.Equal(0, defaulted.ExitCode)
        Assert.Equal("yes", defaulted.Data.GetString("answer"))
        Assert.Equal(PhoneQuestionOutcomes.NoReply, defaulted.Data.GetString("outcome"))

        Assert.Equal(2, ShareManagerAskCli.Answer("r", Question(), Nothing, Result(PhoneQuestionOutcomes.NoReply)).ExitCode)
        Assert.Equal(16, ShareManagerAskCli.Answer("r", Question(), "yes", Result(PhoneQuestionOutcomes.Withdrawn)).ExitCode)
        Assert.Equal(15, ShareManagerAskCli.Answer("r", Question(), Nothing, Result(PhoneQuestionOutcomes.Unreachable)).ExitCode)
        Assert.Equal(1, ShareManagerAskCli.Answer("r", Question(), Nothing, Result(PhoneQuestionOutcomes.Failed)).ExitCode)
    End Sub

    <Fact>
    Public Sub Nothing_waits_for_an_unknown_question()
        Assert.False(ShareManagerAskCli.StopWaiting("never-asked"))
    End Sub

End Class
