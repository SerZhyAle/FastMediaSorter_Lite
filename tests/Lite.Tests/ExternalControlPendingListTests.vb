#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit

''' <summary>
''' FMSWIN-0387 P3: the pure registry of the open consent requests (src\ExternalControl\ExternalControlPendingList.vb), which the consent window
''' and T2 of the External control window answer together (WINDOW.md section 4 "T2"). Held here: the first answer wins and the callback runs
''' once; an answer to an id that is not open is nothing; Remove ends a request without answering it; Changed is raised after each real change
''' and never for an unknown id; a snapshot is a copy; many threads answering one id still complete it once.
''' </summary>
Public Class ExternalControlPendingListTests

    Private NotInheritable Class Probe
        Public ReadOnly Answers As New List(Of Boolean)()
        Public Changes As Integer

        Public Sub OnChanged(sender As Object, e As EventArgs)
            Interlocked.Increment(Changes)
        End Sub

        Public Sub Complete(allow As Boolean)
            SyncLock Answers
                Answers.Add(allow)
            End SyncLock
        End Sub
    End Class

    Private Shared Function Open(list As ExternalControlPendingList, probe As Probe, Optional title As String = "Bob asks X") As String
        Return list.Add(title, "show the window", "Kind: Safe commands", AddressOf probe.Complete)
    End Function

    <Fact>
    Public Sub An_added_request_is_listed_with_its_words_oldest_first()
        Dim list As New ExternalControlPendingList()
        Dim probe As New Probe()
        Dim first As String = Open(list, probe, "first")
        Dim second As String = Open(list, probe, "second")

        Assert.NotEqual(first, second)
        Dim snapshot As IReadOnlyList(Of ExternalControlPendingRequest) = list.Snapshot()
        Assert.Equal(2, snapshot.Count)
        Assert.Equal(first, snapshot(0).Id)
        Assert.Equal("first", snapshot(0).Title)
        Assert.Equal("show the window", snapshot(0).Detail)
        Assert.Equal("Kind: Safe commands", snapshot(0).Kind)
        Assert.Equal(second, snapshot(1).Id)
        Assert.True(list.IsOpen(first))
    End Sub

    <Fact>
    Public Sub The_first_answer_wins_and_the_callback_runs_once()
        Dim list As New ExternalControlPendingList()
        Dim probe As New Probe()
        Dim id As String = Open(list, probe)

        list.Answer(id, True)
        list.Answer(id, False)
        list.Answer(id, True)

        Assert.Equal({True}, probe.Answers.ToArray())
        Assert.Empty(list.Snapshot())
        Assert.False(list.IsOpen(id))
    End Sub

    <Fact>
    Public Sub A_decline_is_delivered_as_false()
        Dim list As New ExternalControlPendingList()
        Dim probe As New Probe()
        Dim id As String = Open(list, probe)

        list.Answer(id, False)

        Assert.Equal({False}, probe.Answers.ToArray())
    End Sub

    <Fact>
    Public Sub Answering_an_unknown_or_empty_id_is_a_no_op_and_raises_nothing()
        Dim list As New ExternalControlPendingList()
        Dim probe As New Probe()
        Dim id As String = Open(list, probe)
        AddHandler list.Changed, AddressOf probe.OnChanged

        list.Answer("r999", True)
        list.Answer(String.Empty, True)
        list.Answer(Nothing, True)

        Assert.Empty(probe.Answers)
        Assert.Equal(0, probe.Changes)
        Assert.True(list.IsOpen(id))
        Assert.Single(list.Snapshot())
    End Sub

    <Fact>
    Public Sub Remove_ends_a_request_without_answering_it()
        Dim list As New ExternalControlPendingList()
        Dim probe As New Probe()
        Dim id As String = Open(list, probe)
        Dim other As String = Open(list, probe)
        AddHandler list.Changed, AddressOf probe.OnChanged

        Assert.True(list.Remove(id))
        Assert.False(list.Remove(id))
        list.Answer(id, True)

        Assert.Empty(probe.Answers)
        Assert.Equal(1, probe.Changes)
        Assert.Equal(other, Assert.Single(list.Snapshot()).Id)
    End Sub

    <Fact>
    Public Sub Changed_is_raised_after_an_add_an_answer_and_a_remove()
        Dim list As New ExternalControlPendingList()
        Dim probe As New Probe()
        AddHandler list.Changed, AddressOf probe.OnChanged

        Dim answered As String = Open(list, probe)
        Assert.Equal(1, probe.Changes)
        list.Answer(answered, True)
        Assert.Equal(2, probe.Changes)
        Dim removed As String = Open(list, probe)
        Assert.Equal(3, probe.Changes)
        list.Remove(removed)
        Assert.Equal(4, probe.Changes)
    End Sub

    <Fact>
    Public Sub The_row_is_gone_when_Changed_is_raised_for_an_answer()
        Dim list As New ExternalControlPendingList()
        Dim probe As New Probe()
        Dim id As String = Open(list, probe)
        Dim openAtChange As Boolean = True
        AddHandler list.Changed, Sub(sender As Object, e As EventArgs) openAtChange = list.IsOpen(id)

        list.Answer(id, True)

        Assert.False(openAtChange)
    End Sub

    <Fact>
    Public Sub A_snapshot_is_a_copy_that_later_changes_do_not_touch()
        Dim list As New ExternalControlPendingList()
        Dim probe As New Probe()
        Dim id As String = Open(list, probe)
        Dim before As IReadOnlyList(Of ExternalControlPendingRequest) = list.Snapshot()

        list.Answer(id, True)
        Open(list, probe)

        Assert.Single(before)
        Assert.Equal(id, before(0).Id)
    End Sub

    <Fact>
    Public Sub A_callback_that_throws_still_removes_the_request_and_raises_Changed()
        Dim list As New ExternalControlPendingList()
        Dim probe As New Probe()
        Dim id As String = list.Add("t", "d", "k", Sub(allow) Throw New InvalidOperationException("boom"))
        AddHandler list.Changed, AddressOf probe.OnChanged

        Assert.Throws(Of InvalidOperationException)(Sub() list.Answer(id, True))

        Assert.False(list.IsOpen(id))
        Assert.Equal(1, probe.Changes)
        list.Answer(id, True)
        Assert.Equal(1, probe.Changes)
    End Sub

    <Fact>
    Public Sub Many_threads_answering_one_request_complete_it_once()
        Dim list As New ExternalControlPendingList()
        Dim probe As New Probe()
        Dim id As String = Open(list, probe)

        Parallel.For(0, 64, Sub(index) list.Answer(id, index Mod 2 = 0))

        Assert.Single(probe.Answers)
        Assert.Empty(list.Snapshot())
    End Sub

    <Fact>
    Public Sub A_request_needs_a_callback_and_the_process_list_is_one_instance()
        Dim list As New ExternalControlPendingList()
        Assert.Throws(Of ArgumentNullException)(Sub() list.Add("t", "d", "k", Nothing))
        Assert.Same(ExternalControlPendingList.Current, ExternalControlPendingList.Current)
    End Sub

End Class
#End If
