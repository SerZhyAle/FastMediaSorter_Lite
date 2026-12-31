Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System
Imports System.IO
Imports System.Reflection
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports FastMediaSorterCompanion.AppCommands
Imports Xunit
Imports Sza.AppCommandsKit

''' <summary>`exchange ask --stop-file` (FMSWIN-1360): what the watch does today, frozen before the shared command
''' library's watcher replaces it. The method is reached by name, so the swap keeps that name over the library.</summary>
Public Class ShareManagerAskStopFileTests

    Private Shared Function ParseKit(words As String(), ByRef parsed As AppParsedCommand) As AppCommandRefusal
        Dim result As AppCommandParseResult = AppCommandParser.Parse(
            ShareManagerCommandTable.BuildForParse(), words, AppCommandsProtocol.FmsParseOptions)
        parsed = result.Parsed
        Return result.Refusal
    End Function

    Private Const LimitMs As Integer = 3000

    Private Shared Function Watch(path As String, stopper As CancellationTokenSource, ended As CancellationToken) As Task
        Dim method As MethodInfo = GetType(ShareManagerAskCli).GetMethod("WatchStopFileAsync", BindingFlags.NonPublic Or BindingFlags.Static)
        Assert.NotNull(method)
        Return DirectCast(method.Invoke(Nothing, New Object() {path, stopper, ended}), Task)
    End Function

    Private Shared Function NewFolder() As String
        Dim folder As String = Path.Combine(Path.GetTempPath(), "FMSWIN-1360-stop-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(folder)
        Return folder
    End Function

    <Fact>
    Public Async Function A_stop_file_already_there_stops_at_once_and_is_neither_changed_nor_removed() As Task
        Dim folder As String = NewFolder()
        Try
            Dim stopPath As String = Path.Combine(folder, "stop")
            File.WriteAllText(stopPath, "content is never read")
            Using stopper As New CancellationTokenSource(), ended As New CancellationTokenSource()
                Dim running As Task = Watch(stopPath, stopper, ended.Token)
                Assert.True(running.IsCompleted)
                Await running
                Assert.True(stopper.IsCancellationRequested)
                Assert.Equal("content is never read", File.ReadAllText(stopPath))
            End Using
        Finally
            Directory.Delete(folder, True)
        End Try
    End Function

    <Fact>
    Public Async Function A_stop_file_made_while_waiting_is_noticed() As Task
        Dim folder As String = NewFolder()
        Try
            Dim stopPath As String = Path.Combine(folder, "stop")
            Using stopper As New CancellationTokenSource(), ended As New CancellationTokenSource(LimitMs)
                Dim running As Task = Watch(stopPath, stopper, ended.Token)
                Assert.False(stopper.IsCancellationRequested)
                File.WriteAllText(stopPath, String.Empty)
                Await running
                Assert.True(stopper.IsCancellationRequested)
            End Using
        Finally
            Directory.Delete(folder, True)
        End Try
    End Function

    <Fact>
    Public Async Function A_folder_or_a_missing_parent_is_not_a_stop_and_the_watch_ends_quietly() As Task
        Dim folder As String = NewFolder()
        Try
            For Each stopPath As String In {folder, Path.Combine(folder, "absent", "stop")}
                Using stopper As New CancellationTokenSource(), ended As New CancellationTokenSource()
                    Dim running As Task = Watch(stopPath, stopper, ended.Token)
                    ended.CancelAfter(700)
                    Await running
                    Assert.False(stopper.IsCancellationRequested)
                End Using
            Next
        Finally
            Directory.Delete(folder, True)
        End Try
    End Function

    <Fact>
    Public Sub A_blank_stop_file_is_refused_as_a_bad_value()
        Dim parsed As AppParsedCommand = Nothing
        Assert.Null(ParseKit({"exchange", "ask", "--device", "Phone", "--question", "Go?", "--option", "yes",
                                             "--option", "no", "--stop-file", "  "}, parsed))
        Dim refusal As AppCommandRefusal = Nothing
        Assert.False(ShareManagerAskCli.ValidateArguments(parsed, refusal))
        Assert.Equal("bad-argument/bad-value/--stop-file", refusal.Reason & "/" & AppCommandsProtocol.MapParseDetail(refusal) & "/" & refusal.OffendingWord)
    End Sub
End Class
