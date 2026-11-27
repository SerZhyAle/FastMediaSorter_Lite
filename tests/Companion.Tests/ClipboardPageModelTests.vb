Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>Part 13-C1 of ticket FMSWIN-0393 (child FMSWIN-0402): the server clipboard block's model, the received-files folder
''' rule and the ticket folder probe that the settings partials stopped owning. Every coordinator here is NOT offered, so no
''' clipboard is read and no server is called; a measurement reads a fake list of targets.</summary>
<Collection(UiLanguageCollection.Name)>
<Trait("Kind", "Unit")>
Public Class ClipboardPageModelTests

    ' --- ClipboardSettings.IsUsableFolderText ---------------------------------------------------------------------

    <Theory>
    <InlineData("", True)>
    <InlineData("   ", True)>
    <InlineData("C:\x", True)>
    <InlineData(" C:\x ", True)>
    <InlineData("x", False)>
    <InlineData("C:\a|b", False)>
    Public Sub A_folder_text_is_usable_when_empty_or_rooted_without_an_invalid_character(text As String, expected As Boolean)
        Assert.Equal(expected, ClipboardSettings.IsUsableFolderText(text))
    End Sub

    <Fact>
    Public Sub No_folder_text_at_all_is_the_default_and_usable()
        Assert.True(ClipboardSettings.IsUsableFolderText(Nothing))
    End Sub

    ' --- ClipboardPageModel ---------------------------------------------------------------------------------------

    <Fact>
    Public Sub Before_anything_runs_the_size_is_unknown_and_nothing_is_busy()
        Using rig As New ClipboardTestRig(), model As New ClipboardPageModel(NotOffered(rig), rig.Exchange())
            Assert.Equal(ClipboardPageModel.UnknownSizeText(), model.SizeText)
            Assert.Null(model.LastResult)
            Assert.False(model.IsBusy())
            Assert.Equal("", model.ProgressText)
            Assert.Equal("", model.MeasureFailure)
        End Using
    End Sub

    <Fact>
    Public Sub A_measurement_shows_its_lines_and_a_finished_transfer_makes_the_size_unknown_again()
        WithoutContext(
            Sub()
                Using rig As New ClipboardTestRig()
                    Dim coordinator As ClipboardCoordinator = NotOffered(rig)
                    Using model As New ClipboardPageModel(coordinator, rig.Exchange())
                        model.MeasureAsync(CancellationToken.None).GetAwaiter().GetResult()
                        ' no account and no Drive sign-in in the rig: the one "no server" line
                        Assert.Equal(ClipboardMessages.TextOf(New ClipboardLine(ClipboardLineCode.NoServer)), model.SizeText)
                        Assert.False(model.IsBusy())

                        coordinator.RunAsync(True).GetAwaiter().GetResult()
                        Assert.Equal(ClipboardPageModel.UnknownSizeText(), model.SizeText)
                        Assert.NotNull(model.LastResult)
                        Assert.False(model.LastResult.Succeeded)
                        Assert.Equal(0, rig.Port.Reads)
                        Assert.Equal(0, rig.Port.Places)
                    End Using
                End Using
            End Sub)
    End Sub

    <Fact>
    Public Sub A_measurement_a_transfer_overtakes_is_dropped_when_it_returns()
        WithoutContext(
            Sub()
                Using rig As New ClipboardTestRig()
                    Dim coordinator As ClipboardCoordinator = NotOffered(rig)
                    Dim model As ClipboardPageModel = Nothing
                    Dim busyDuringRead As Boolean
                    ' The targets are read inside the measurement: a transfer that finishes right then stales its token.
                    Dim exchange As ClipboardExchange = ExchangeOver(rig,
                        Function()
                            busyDuringRead = model.IsBusy()
                            coordinator.RunAsync(False).GetAwaiter().GetResult()
                            Return New List(Of ClipboardTarget)()
                        End Function)
                    model = New ClipboardPageModel(coordinator, exchange)
                    Using model
                        model.MeasureAsync(CancellationToken.None).GetAwaiter().GetResult()
                        Assert.True(busyDuringRead)
                        Assert.NotNull(model.LastResult)
                        Assert.Equal(ClipboardPageModel.UnknownSizeText(), model.SizeText)
                        Assert.False(model.IsBusy())
                        Assert.Equal("", model.MeasureFailure)
                    End Using
                End Using
            End Sub)
    End Sub

    <Fact>
    Public Sub A_measurement_that_fails_is_a_sentence_and_the_size_stays_unknown()
        WithoutContext(
            Sub()
                Using rig As New ClipboardTestRig()
                    Dim exchange As ClipboardExchange = ExchangeOver(rig,
                        Function() As List(Of ClipboardTarget)
                            Throw New InvalidOperationException("planted")
                        End Function)
                    Using model As New ClipboardPageModel(NotOffered(rig), exchange)
                        model.MeasureAsync(CancellationToken.None).GetAwaiter().GetResult()
                        Assert.Equal(ClipboardMessages.TextOf(New ClipboardLine(ClipboardLineCode.ClipboardUnreadable)), model.MeasureFailure)
                        Assert.DoesNotContain("planted", model.MeasureFailure)
                        Assert.Equal(ClipboardPageModel.UnknownSizeText(), model.SizeText)
                        Assert.False(model.IsBusy())
                    End Using
                End Using
            End Sub)
    End Sub

    <Fact>
    Public Sub A_subscriber_hears_each_result_until_it_leaves_and_a_disposed_model_hears_nothing()
        WithoutContext(
            Sub()
                Using rig As New ClipboardTestRig()
                    Dim coordinator As ClipboardCoordinator = NotOffered(rig)
                    Dim model As New ClipboardPageModel(coordinator, rig.Exchange())
                    Dim calls As Integer = 0
                    Dim seen As ClipboardFinishedEventArgs = Nothing
                    Dim subscription As IDisposable = model.Subscribe(
                        Sub()
                            calls += 1
                            seen = model.LastResult
                        End Sub)
                    coordinator.RunAsync(True).GetAwaiter().GetResult()
                    Assert.Equal(1, calls)
                    Assert.Same(model.LastResult, seen)
                    subscription.Dispose()
                    subscription.Dispose()
                    coordinator.RunAsync(True).GetAwaiter().GetResult()
                    Assert.Equal(1, calls)
                    Dim second As ClipboardFinishedEventArgs = model.LastResult
                    Assert.NotSame(seen, second)
                    model.Dispose()
                    model.Dispose()
                    coordinator.RunAsync(False).GetAwaiter().GetResult()
                    Assert.Same(second, model.LastResult)
                    ' a disposed model measures nothing
                    model.MeasureAsync(CancellationToken.None).GetAwaiter().GetResult()
                    Assert.Equal(ClipboardPageModel.UnknownSizeText(), model.SizeText)
                End Using
            End Sub)
    End Sub

    ' --- TicketFolderProbe ----------------------------------------------------------------------------------------

    <Fact>
    Public Async Function A_present_folder_answers_true_and_a_missing_or_relative_one_false() As Task
        Dim folder As String = Path.Combine(Path.GetTempPath(), "fms-ticket-probe-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(folder)
        Try
            Assert.True(Await TicketFolderProbe.ExistsAsync(folder))
            Assert.False(Await TicketFolderProbe.ExistsAsync(Path.Combine(folder, "missing")))
            Assert.False(Await TicketFolderProbe.ExistsAsync("relative"))
            Assert.False(Await TicketFolderProbe.ExistsAsync(""))
            Assert.False(Await TicketFolderProbe.ExistsAsync(Nothing))
        Finally
            Directory.Delete(folder, True)
        End Try
    End Function

    <Fact>
    Public Sub The_probe_waits_three_seconds_at_most()
        Assert.Equal(3000, TicketFolderProbe.ProbeMs)
    End Sub

    ' --- helpers --------------------------------------------------------------------------------------------------

    ''' <summary>A coordinator that is not offered: a run reads nothing and raises its one result at once.</summary>
    Private Shared Function NotOffered(rig As ClipboardTestRig) As ClipboardCoordinator
        Return New ClipboardCoordinator(rig.Exchange(), Function() False)
    End Function

    ''' <summary>A metadata reader over the rig's fake clipboard whose list of targets is the test's own.</summary>
    Private Shared Function ExchangeOver(rig As ClipboardTestRig, targets As Func(Of List(Of ClipboardTarget))) As ClipboardExchange
        Return New ClipboardExchange(New ClipboardExchangePorts With {
            .Targets = targets,
            .Port = rig.Port,
            .ProductVersion = "26.10.16.1",
            .ReceivedFolder = Function() rig.Folder,
            .Log = Sub(line)
                   End Sub,
            .Drive = Function() Nothing})
    End Function

    ''' <summary>Runs the body with no synchronization context, so the coordinator raises its events on the calling thread at once
    ''' and an awaited measurement resumes on the pool.</summary>
    Private Shared Sub WithoutContext(body As Action)
        Dim saved As SynchronizationContext = SynchronizationContext.Current
        SynchronizationContext.SetSynchronizationContext(Nothing)
        Try
            body.Invoke()
        Finally
            SynchronizationContext.SetSynchronizationContext(saved)
        End Try
    End Sub

End Class
