Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' Ticket FMSWIN-0400, slice 11-B2: the folder commands over an in-memory store. No fact reads or writes the
''' registry and none reaches the worker: the serve step is a recorder that serves exactly what it is given.
''' </summary>
Public Class FolderCommandsTests

    Private NotInheritable Class MemoryStore
        Implements IFolderStore

        Friend ReadOnly Stored As New Dictionary(Of String, ShareRootParams)(StringComparer.OrdinalIgnoreCase)
        Friend ReadOnly ServedHosts As New List(Of String)()
        Friend ReadOnly KnownHosts As New List(Of String)()
        Friend RefuseWrites As Boolean

        Public Function GetParams(folder As String) As ShareRootParams Implements IFolderStore.GetParams
            Dim value As ShareRootParams = Nothing
            Return If(Stored.TryGetValue(folder, value), value.Clone(), New ShareRootParams())
        End Function

        Public Function TrySetParams(folder As String, p As ShareRootParams) As Boolean Implements IFolderStore.TrySetParams
            If RefuseWrites Then Return False
            Stored(folder) = p.Clone()
            Return True
        End Function

        Public Sub RemoveParams(folder As String) Implements IFolderStore.RemoveParams
            Stored.Remove(folder)
        End Sub

        Public Function Served() As IReadOnlyList(Of String) Implements IFolderStore.Served
            Return ServedHosts.ToList()
        End Function

        Public Function Known() As IReadOnlyList(Of String) Implements IFolderStore.Known
            Return KnownHosts.ToList()
        End Function

        Public Sub AddKnown(folder As String) Implements IFolderStore.AddKnown
            If Not KnownHosts.Contains(folder, StringComparer.OrdinalIgnoreCase) Then KnownHosts.Add(folder)
        End Sub

        Public Sub RemoveKnown(folder As String) Implements IFolderStore.RemoveKnown
            KnownHosts.RemoveAll(Function(k) String.Equals(k, folder, StringComparison.OrdinalIgnoreCase))
        End Sub
    End Class

    ''' <summary>What the serve step was handed, call by call.</summary>
    Private NotInheritable Class ServeLog
        Friend ReadOnly Sets As New List(Of List(Of String))()
        Friend ReadOnly Starts As New List(Of Boolean)()
    End Class

    Private Shared Function CommandsOver(store As MemoryStore, log As ServeLog, Optional serving As ShareServing = Nothing,
                                         Optional notifyPublished As Action = Nothing) As FolderCommands
        Return New FolderCommands(store,
            Function(served As IEnumerable(Of String), startServing As Boolean) As Task(Of ServeOutcome)
                Dim sent As List(Of String) = served.ToList()
                log.Sets.Add(sent)
                log.Starts.Add(startServing)
                store.ServedHosts.Clear()
                store.ServedHosts.AddRange(sent)
                Return Task.FromResult(New ServeOutcome With {.Kind = ServeOutcomeKind.Applied})
            End Function,
            If(serving, New ShareServing()), Nothing, notifyPublished)
    End Function

    Private Shared Function Params(Optional pin As String = "", Optional readOnlyRoot As Boolean = False) As ShareRootParams
        Return New ShareRootParams With {.Profile = "all_files", .AccessPin = pin, .IsReadOnly = readOnlyRoot}
    End Function

    <Fact>
    Public Async Function A_duplicate_is_refused_with_the_list_sentence_and_nothing_changes() As Task
        Dim store As New MemoryStore()
        store.ServedHosts.Add("D:\Photos")
        Dim log As New ServeLog()
        Dim result As FolderCommandResult = Await CommandsOver(store, log).AddAsync("d:\photos", Params(), startServing:=True)
        Assert.False(result.Done)
        Assert.Equal(Localization.T("Эта папка уже в списке."), result.Refusal)
        Assert.Empty(log.Sets)
        Assert.Empty(store.Stored)
    End Function

    <Fact>
    Public Async Function A_store_failure_refuses_the_add_before_the_caller_step_and_the_worker() As Task
        Dim store As New MemoryStore With {.RefuseWrites = True}
        Dim log As New ServeLog()
        Dim stepRan As Boolean = False
        Dim result As FolderCommandResult = Await CommandsOver(store, log).AddAsync("D:\New", Params(), True,
                                                                                    Function()
                                                                                        stepRan = True
                                                                                        Return True
                                                                                    End Function)
        Assert.False(result.Done)
        Assert.Equal("", result.Refusal)
        Assert.False(stepRan)
        Assert.Empty(log.Sets)
    End Function

    <Theory>
    <InlineData(True)>
    <InlineData(False)>
    Public Async Function Add_passes_startServing_as_given_and_serves_the_new_folder_last(startServing As Boolean) As Task
        Dim store As New MemoryStore()
        store.ServedHosts.Add("D:\Old")
        store.KnownHosts.Add("D:\New")
        Dim log As New ServeLog()
        Dim result As FolderCommandResult = Await CommandsOver(store, log).AddAsync("D:\New", Params(pin:="1234"), startServing)
        Assert.True(result.Done)
        Assert.False(result.ApplyFailed)
        Assert.Equal(startServing, Assert.Single(log.Starts))
        Assert.Equal({"D:\Old", "D:\New"}, log.Sets(0).ToArray())
        Assert.Equal("1234", store.Stored("D:\New").AccessPin)
        Assert.Empty(store.KnownHosts)
    End Function

    <Fact>
    Public Async Function The_caller_step_runs_after_the_store_and_can_stop_the_add_before_the_worker() As Task
        Dim store As New MemoryStore()
        Dim log As New ServeLog()
        Dim storedWhenAsked As Boolean = False
        Dim result As FolderCommandResult = Await CommandsOver(store, log).AddAsync("D:\New", Params(), True,
                                                                                    Function()
                                                                                        storedWhenAsked = store.Stored.ContainsKey("D:\New")
                                                                                        Return False
                                                                                    End Function)
        Assert.True(storedWhenAsked)
        Assert.False(result.Done)
        Assert.Empty(log.Sets)
    End Function

    <Fact>
    Public Async Function A_failed_serve_step_leaves_the_added_folder_in_the_list() As Task
        Dim store As New MemoryStore()
        Dim commands As New FolderCommands(store,
            Function(served As IEnumerable(Of String), startServing As Boolean) As Task(Of ServeOutcome)
                Throw New InvalidOperationException("worker gone")
            End Function, New ShareServing())
        Dim result As FolderCommandResult = Await commands.AddAsync("D:\New", Params(), True)
        Assert.True(result.Done)
        Assert.True(result.ApplyFailed)
        Assert.True(store.Stored.ContainsKey("D:\New"))
    End Function

    <Fact>
    Public Async Function Unticking_keeps_the_parameters_and_puts_the_folder_into_the_known_list() As Task
        Dim store As New MemoryStore()
        store.ServedHosts.AddRange({"D:\A", "D:\B"})
        store.Stored("D:\A") = Params(pin:="4321")
        Dim log As New ServeLog()
        Dim result As FolderCommandResult = Await CommandsOver(store, log).SetServedAsync("D:\A", False)
        Assert.True(result.Done)
        Assert.Equal("4321", store.Stored("D:\A").AccessPin)
        Assert.Equal({"D:\A"}, store.Known().ToArray())
        Assert.Equal({"D:\B"}, Assert.Single(log.Sets).ToArray())
        Assert.True(Assert.Single(log.Starts))
    End Function

    <Fact>
    Public Async Function Ticking_takes_the_folder_out_of_the_known_list_and_serves_it() As Task
        Dim store As New MemoryStore()
        store.ServedHosts.Add("D:\B")
        store.KnownHosts.Add("D:\A")
        store.Stored("D:\A") = Params()
        Dim log As New ServeLog()
        Await CommandsOver(store, log).SetServedAsync("D:\A", True)
        Assert.Empty(store.Known())
        Assert.True(store.Stored.ContainsKey("D:\A"))
        Assert.Equal({"D:\B", "D:\A"}, Assert.Single(log.Sets).ToArray())
    End Function

    <Fact>
    Public Async Function Remove_drops_the_parameters_and_the_known_entry_and_serves_the_rest() As Task
        Dim store As New MemoryStore()
        store.ServedHosts.AddRange({"D:\A", "D:\B"})
        store.KnownHosts.Add("D:\A")
        store.Stored("D:\A") = Params(pin:="1111")
        Dim log As New ServeLog()
        Dim stepRan As Boolean = False
        Dim result As FolderCommandResult = Await CommandsOver(store, log).RemoveAsync("D:\A",
                                                                                       Function()
                                                                                           stepRan = Not store.Stored.ContainsKey("D:\A")
                                                                                           Return True
                                                                                       End Function)
        Assert.True(result.Done)
        Assert.True(stepRan)
        Assert.False(store.Stored.ContainsKey("D:\A"))
        Assert.Empty(store.Known())
        Assert.Equal({"D:\B"}, Assert.Single(log.Sets).ToArray())
    End Function

    <Fact>
    Public Async Function A_requested_folder_gets_the_all_files_profile_and_a_served_one_is_left_alone() As Task
        Dim store As New MemoryStore()
        store.KnownHosts.Add("D:\Asked")
        Dim log As New ServeLog()
        Dim commands As FolderCommands = CommandsOver(store, log)
        Dim first As FolderCommandResult = Await commands.AddFromProposalAsync("D:\Asked")
        Assert.True(first.Done)
        Assert.Equal("all_files", store.Stored("D:\Asked").Profile)
        Assert.Empty(store.Known())
        Assert.Equal({"D:\Asked"}, Assert.Single(log.Sets).ToArray())
        Dim again As FolderCommandResult = Await commands.AddFromProposalAsync("d:\asked")
        Assert.False(again.Done)
        Assert.Single(log.Sets)
    End Function

    <Fact>
    Public Async Function Edit_save_serves_again_only_a_served_folder_of_a_running_server_whose_access_changed() As Task
        Dim store As New MemoryStore()
        store.ServedHosts.Add("D:\A")
        Dim serving As New ShareServing With {.LastStatus = New WorkerStatus With {.Running = True}}
        Dim log As New ServeLog()
        Dim commands As FolderCommands = CommandsOver(store, log, serving)

        Dim labelOnly As ShareRootParams = Params(pin:="1234")
        labelOnly.Label = "Holiday"
        Await commands.SaveParamsAsync("D:\A", Params(pin:="1234"), labelOnly)
        Assert.Empty(log.Sets)
        Assert.Equal("Holiday", store.Stored("D:\A").Label)

        Await commands.SaveParamsAsync("D:\A", Params(pin:="1234"), Params(pin:="1234", readOnlyRoot:=True))
        Assert.Single(log.Sets)

        Await commands.SaveParamsAsync("D:\Unserved", Params(), Params(readOnlyRoot:=True))
        Assert.Single(log.Sets)

        serving.LastStatus = New WorkerStatus With {.Running = False}
        Await commands.SaveParamsAsync("D:\A", Params(pin:="1234", readOnlyRoot:=True), Params(pin:="9999", readOnlyRoot:=True))
        Assert.Single(log.Sets)
    End Function

    <Fact>
    Public Async Function Clearing_a_pin_is_remembered_until_a_new_pin_is_set() As Task
        Dim store As New MemoryStore()
        Dim serving As New ShareServing()
        Dim commands As FolderCommands = CommandsOver(store, New ServeLog(), serving)
        Await commands.SaveParamsAsync("D:\A", Params(pin:="1234"), Params())
        Assert.Equal("D:\A", serving.PinClearedHost)
        Await commands.SaveParamsAsync("D:\A", Params(), Params(pin:="5678"))
        Assert.Null(serving.PinClearedHost)
    End Function

    <Fact>
    Public Sub The_worker_list_sends_an_empty_pin_for_a_cleared_one_none_for_no_pin_and_unique_names()
        Dim stored As New Dictionary(Of String, ShareRootParams)(StringComparer.OrdinalIgnoreCase) From {
            {"D:\One\Photos", Params(pin:="1234")},
            {"E:\Two\Photos", Params(readOnlyRoot:=True)},
            {"F:\Cleared", Params()}}
        Dim folders As List(Of ShareFolder) = ShareServing.FoldersFor(
            {"D:\One\Photos", "E:\Two\Photos", "F:\Cleared"}, {"Photos", "Photos", "Cleared"},
            Function(host As String) stored(host), "f:\cleared")
        Assert.Equal(3, folders.Count)
        Assert.Equal("1234", folders(0).accessPin)
        Assert.Null(folders(1).accessPin)
        Assert.Equal("", folders(2).accessPin)
        Assert.False(folders(0).readOnly)
        Assert.True(folders(1).readOnly)
        Assert.NotEqual(folders(0).name, folders(1).name)
    End Sub

    <Fact>
    Public Async Function A_label_only_save_on_a_served_running_folder_notifies_publisher_without_reapplying_worker() As Task
        Dim store As New MemoryStore()
        store.ServedHosts.Add("D:\LAB Evening")
        Dim log As New ServeLog()
        Dim serving As New ShareServing With {.LastStatus = New WorkerStatus With {.Running = True}}
        Dim notifications As Integer = 0
        Dim commands As FolderCommands = CommandsOver(store, log, serving, Sub() notifications += 1)

        Dim before As ShareRootParams = Params()
        before.Label = "LAB Evening"
        Dim after As ShareRootParams = Params()
        after.Label = "LAB Pictures"
        Dim result As FolderCommandResult = Await commands.SaveParamsAsync("D:\LAB Evening", before, after)
        Assert.True(result.Done)
        Assert.Empty(log.Sets)
        Assert.Equal(1, notifications)
        Assert.Equal("LAB Pictures", store.Stored("D:\LAB Evening").Label)

        ' Unchanged label does not notify again
        Await commands.SaveParamsAsync("D:\LAB Evening", after, after.Clone())
        Assert.Equal(1, notifications)
    End Function

End Class
