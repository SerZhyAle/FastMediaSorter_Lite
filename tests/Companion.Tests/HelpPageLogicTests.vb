Option Strict On

Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' Ticket FMSWIN-0401, part 12-A5: the help-page logic moved out of the old window (About texts). No address is opened
''' by a fact: OpenProductLink, OpenAddress and OpenSearchAsync are not called here.
''' </summary>
Public Class HelpPageLogicTests

    <Fact>
    Public Sub Version_has_no_build_metadata()
        Assert.DoesNotContain("+", AboutText.Version())
    End Sub

    <Fact>
    Public Sub License_name_is_MIT()
        Assert.Equal("MIT", AboutText.LicenseName)
    End Sub

    <Fact>
    Public Sub NotInstalledList_is_empty_when_every_part_is_installed()
        Assert.Equal("", AboutText.NotInstalledList(Function(id As String) True))
    End Sub

    <Fact>
    Public Sub NotInstalledList_names_missing_parts_in_positioning_order()
        Dim missing As String = AboutText.NotInstalledList(Function(id As String) id = "scheduling")
        Assert.Equal("viewer, sharing", missing)
    End Sub

    <Fact>
    Public Sub NotInstalledList_names_only_scheduling_when_only_it_is_missing()
        Assert.Equal("scheduling", AboutText.NotInstalledList(Function(id As String) id <> "scheduling"))
    End Sub

    <Fact>
    Public Sub Description_is_empty_when_neither_part_is_installed()
        Assert.Equal("", AboutText.Description(Function(id As String) False))
    End Sub
End Class
