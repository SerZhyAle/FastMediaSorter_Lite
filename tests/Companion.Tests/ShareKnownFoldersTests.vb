Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports FastMediaSorterCompanion
Imports Xunit

Public Class ShareKnownFoldersTests
    <Fact>
    Public Sub Empty_and_invalid_json_produce_empty_lists()
        Assert.Empty(ShareKnownFolders.Parse(""))
        Assert.Empty(ShareKnownFolders.Parse("not json"))
    End Sub

    <Fact>
    Public Sub Adding_a_path_twice_ignores_case()
        Dim paths = ShareKnownFolders.WithAdded(New List(Of String)(), "C:\Photos")
        paths = ShareKnownFolders.WithAdded(paths, "c:\photos")
        Assert.Equal(New String() {"C:\Photos"}, paths)
    End Sub

    <Fact>
    Public Sub Removing_an_absent_path_preserves_the_list()
        Dim paths = ShareKnownFolders.WithRemoved(New String() {"C:\Photos"}, "D:\Other")
        Assert.Equal(New String() {"C:\Photos"}, paths)
    End Sub
End Class
