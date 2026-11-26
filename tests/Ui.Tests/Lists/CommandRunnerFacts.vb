Imports System.Threading.Tasks
Imports Fms.UiKit.Lists
Imports Fms.UiKit.Model
Imports Ui.Tests.Fixtures
Imports Xunit

<Trait("Kind", "UiKit")>
Public NotInheritable Class CommandRunnerFacts
    <Fact>
    Public Sub SingleSelectionCommandEnablesOnlyForOneKey()
        Dim session As New FixtureSession()
        Dim runner As New CommandRunner(session, New ShellFixtureHost())
        Dim edit = ListFixtures.Operations(ListFixtures.Rows(0), New List(Of String)()).Commands(1)

        Assert.False(runner.IsEnabled(edit, New CommandContext(Nothing, Nothing, session)))
        Assert.False(runner.IsEnabled(edit, New CommandContext({"a", "b"}, Nothing, session)))
        Assert.True(runner.IsEnabled(edit, New CommandContext({"a"}, Nothing, session)))
        Assert.NotEmpty(runner.ReasonOf(edit, New CommandContext(Nothing, Nothing, session)))
    End Sub

    <Theory>
    <InlineData("cancel", False)>
    <InlineData("delete", True)>
    Public Async Function CommandRunsOnlyAfterAffirmativeAnswer(answer As String, runs As Boolean) As Task
        Dim ran As New List(Of String)()
        Dim session As New FixtureSession()
        Dim runner As New CommandRunner(session, New ShellFixtureHost())
        Dim command = ListFixtures.Operations(ListFixtures.Rows(0), ran).Commands.Last()
        session.QueueOutcome(answer)

        Await runner.RunAsync(command, New CommandContext({"a"}, Nothing, session))

        Assert.Single(session.Dialogs)
        Assert.Equal(runs, ran.Contains("delete:a"))
        Assert.False(runner.IsBusy(command))
    End Function

    <Fact>
    Public Async Function FailureNotifiesOnceAndClearsBusyState() As Task
        Dim session As New FixtureSession()
        Dim host As New ShellFixtureHost()
        Dim runner As New CommandRunner(session, host)
        Dim command As New KitCommand("failure", "Fail", Function(context) Task.FromException(New InvalidOperationException("Internal detail")))

        Await runner.RunAsync(command, New CommandContext(Nothing, Nothing, session))

        Assert.Equal((host.Strings.CommandFailed, Tone.Danger), Assert.Single(session.Notices))
        Assert.False(runner.IsBusy(command))
    End Function

    <Fact>
    Public Async Function BusyCommandDoesNotStartAgain() As Task
        Dim session As New FixtureSession()
        Dim runner As New CommandRunner(session, New ShellFixtureHost())
        Dim work As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
        Dim count As Integer
        Dim command As New KitCommand("work", "Work",
            Function(context)
                count += 1
                Return work.Task
            End Function)
        Dim args As New CommandContext(Nothing, Nothing, session)
        Dim first = runner.RunAsync(command, args)
        Assert.True(runner.IsBusy(command))

        Await runner.RunAsync(command, args)
        work.SetResult(True)
        Await first

        Assert.Equal(1, count)
        Assert.False(runner.IsBusy(command))
    End Function
End Class
