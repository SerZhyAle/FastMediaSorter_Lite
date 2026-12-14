Option Strict On

Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' Ticket FMSWIN-0400, slice 11-A1: the rows of the shared-folder list and the serve rule. No fact reads or
''' writes the registry: the parameter source is a lambda.
''' </summary>
Public Class FolderListSourceTests

    Private Shared Function NoParams(path As String) As ShareRootParams
        Return New ShareRootParams()
    End Function

    Private Shared Function Root(host As String, Optional owner As String = "fms", Optional name As String = "") As ShareFolder
        Return New ShareFolder With {.hostPath = host, .owner = owner, .name = name}
    End Function

    Private Shared Function MergeOf(roots As List(Of ShareFolder), stored As IEnumerable(Of String)) As List(Of FolderRow)
        Return FolderListSource.Merge(roots, stored, Nothing, Nothing, AddressOf NoParams)
    End Function

    <Fact>
    Public Sub An_unticked_stored_path_is_an_unserved_row()
        Dim rows As List(Of FolderRow) = MergeOf(New List(Of ShareFolder) From {Root("D:\Served")}, {"D:\Kept"})
        Assert.Equal(2, rows.Count)
        Assert.True(rows(0).Served)
        Assert.Equal("D:\Kept", rows(1).HostPath)
        Assert.False(rows(1).Served)
    End Sub

    <Fact>
    Public Sub A_root_present_in_both_appears_once()
        Dim rows As List(Of FolderRow) = MergeOf(New List(Of ShareFolder) From {Root("D:\Photos")}, {"d:\photos"})
        Assert.Single(rows)
        Assert.True(rows(0).Served)
    End Sub

    <Fact>
    Public Sub An_empty_host_path_and_a_foreign_root_are_skipped()
        Dim rows As List(Of FolderRow) = MergeOf(New List(Of ShareFolder) From {Root(""), Root("D:\Other", owner:="service")}, Nothing)
        Assert.Empty(rows)
    End Sub

    <Fact>
    Public Sub Flags_come_from_the_two_sets()
        Dim blocked As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"D:\A"}
        Dim network As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"\\nas\b"}
        Dim rows As List(Of FolderRow) = FolderListSource.Merge(New List(Of ShareFolder) From {Root("D:\A"), Root("\\nas\b")}, Nothing,
                                                                blocked, network, AddressOf NoParams)
        Assert.True(rows(0).ServiceBlocked)
        Assert.False(rows(0).NetworkInService)
        Assert.True(rows(1).NetworkInService)
        Assert.Equal("Danger", FolderText.StateTone(rows(0), True))
    End Sub

    <Fact>
    Public Sub WillStopServer_only_for_the_last_served_row_of_a_running_server()
        Dim rows As New List(Of FolderRow) From {
            New FolderRow With {.HostPath = "D:\A", .Served = True},
            New FolderRow With {.HostPath = "D:\B", .Served = False}
        }
        Assert.True(FolderServeRules.WillStopServer(rows, "d:\a", serverRuns:=True, hasExternalRoots:=False))
        Assert.False(FolderServeRules.WillStopServer(rows, "D:\A", serverRuns:=True, hasExternalRoots:=True))
        Assert.False(FolderServeRules.WillStopServer(rows, "D:\A", serverRuns:=False, hasExternalRoots:=False))
        Assert.False(FolderServeRules.WillStopServer(rows, "D:\B", serverRuns:=True, hasExternalRoots:=False))
        rows(1).Served = True
        Assert.False(FolderServeRules.WillStopServer(rows, "D:\A", serverRuns:=True, hasExternalRoots:=False))
    End Sub

    <Fact>
    Public Sub SameAs_compares_by_value()
        Dim a As New FolderRow With {.HostPath = "D:\A", .Name = "A", .Params = New ShareRootParams(), .Served = True}
        Dim b As New FolderRow With {.HostPath = "d:\a", .Name = "A", .Params = New ShareRootParams(), .Served = True}
        Assert.True(FolderRow.SameAs(a, b))
        b.Served = False
        Assert.False(FolderRow.SameAs(a, b))
    End Sub

    <Fact>
    Public Sub A_served_root_uses_the_saved_label_when_set_and_falls_back_to_worker_name()
        Dim stored As New Dictionary(Of String, ShareRootParams)(StringComparer.OrdinalIgnoreCase) From {
            {"D:\LAB Evening", New ShareRootParams With {.Label = "  LAB Pictures  "}},
            {"D:\Plain", New ShareRootParams With {.Label = "   "}}
        }
        Dim rows As List(Of FolderRow) = FolderListSource.Merge(
            New List(Of ShareFolder) From {Root("D:\LAB Evening", name:="LAB Evening"), Root("D:\Plain", name:="Plain")},
            Nothing, Nothing, Nothing,
            Function(host)
                Dim p As ShareRootParams = Nothing
                Return If(stored.TryGetValue(host, p), p, New ShareRootParams())
            End Function)
        Assert.Equal(2, rows.Count)
        Assert.Equal("LAB Pictures", rows(0).Name)
        Assert.True(rows(0).Served)
        Assert.Equal("Plain", rows(1).Name)
        Assert.True(rows(1).Served)
    End Sub

End Class
