Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' Pure mapping of <see cref="ScheduledIssue"/> to D5 rows and groups (ticket FMSWIN-0403, slices 14-D and 14-E;
''' structure/sm-scheduled.md 5.3, 6.1, 6.2).
''' </summary>
<Collection(ScheduledCollection.Name)>
Public Class ScheduledIssueRowsTests

    Private Shared Function PathDraft() As ScheduledOperationDraft
        Return New ScheduledOperationDraft With {
            .Action = ScheduledAction.Copy,
            .Source = New ScheduledLocation With {.Kind = ScheduledLocationKind.Path, .Path = "C:\in"},
            .Destination = New ScheduledLocation With {.Kind = ScheduledLocationKind.Path, .Path = "D:\out"}}
    End Function

    Private Shared Function ResourceDraft(sourceResource As Boolean, destinationResource As Boolean) As ScheduledOperationDraft
        Return New ScheduledOperationDraft With {
            .Action = ScheduledAction.Copy,
            .Source = If(sourceResource,
                         New ScheduledLocation With {.Kind = ScheduledLocationKind.Resource, .ResourceId = "res-1", .Path = "/a"},
                         New ScheduledLocation With {.Kind = ScheduledLocationKind.Path, .Path = "C:\in"}),
            .Destination = If(destinationResource,
                              New ScheduledLocation With {.Kind = ScheduledLocationKind.Resource, .ResourceId = "res-2", .Path = "/b"},
                              New ScheduledLocation With {.Kind = ScheduledLocationKind.Path, .Path = "D:\out"})}
    End Function

    <Theory>
    <InlineData(CInt(ScheduledIssueCode.SourceMissing), "source")>
    <InlineData(CInt(ScheduledIssueCode.SourceNotAbsolute), "source")>
    <InlineData(CInt(ScheduledIssueCode.DestinationMissing), "destination")>
    <InlineData(CInt(ScheduledIssueCode.DestinationNotAbsolute), "destination")>
    <InlineData(CInt(ScheduledIssueCode.DestinationInsideSource), "destination")>
    <InlineData(CInt(ScheduledIssueCode.SourceProtected), "source")>
    <InlineData(CInt(ScheduledIssueCode.DestinationProtected), "destination")>
    <InlineData(CInt(ScheduledIssueCode.TypeMaskEmpty), "type-all")>
    <InlineData(CInt(ScheduledIssueCode.AgeBoundsContradict), "younger-than")>
    <InlineData(CInt(ScheduledIssueCode.SizeBoundsContradict), "smaller-than")>
    <InlineData(CInt(ScheduledIssueCode.NegativeBound), "older-than")>
    <InlineData(CInt(ScheduledIssueCode.SameResourceFolder), "destination")>
    <InlineData(CInt(ScheduledIssueCode.DefinitionUnreadable), "name")>
    <InlineData(CInt(ScheduledIssueCode.DriveBothSides), "destination")>
    <InlineData(CInt(ScheduledIssueCode.DriveDeleteUnsupported), "source")>
    <InlineData(CInt(ScheduledIssueCode.LocalStorageRequired), "source")>
    <InlineData(CInt(ScheduledIssueCode.BackupNeedsPaths), "source")>
    <InlineData(CInt(ScheduledIssueCode.BackupPasswordMissing), "backup-password")>
    Public Sub Non_resource_codes_map_to_expected_rows(codeValue As Integer, expectedRow As String)
        Dim actual As String = ScheduledIssueRows.RowOf(New ScheduledIssue(CType(codeValue, ScheduledIssueCode)), PathDraft())
        Assert.Equal(expectedRow, actual)
    End Sub

    <Theory>
    <InlineData(CInt(ScheduledIssueCode.ResourceReadOnly))>
    <InlineData(CInt(ScheduledIssueCode.ResourcePinLocked))>
    <InlineData(CInt(ScheduledIssueCode.ResourceMissing))>
    <InlineData(CInt(ScheduledIssueCode.ResourceUnsupported))>
    Public Sub Resource_pick_issues_route_to_side_resource_pick_when_side_is_resource(codeValue As Integer)
        Dim code As ScheduledIssueCode = CType(codeValue, ScheduledIssueCode)
        Dim bothResources As ScheduledOperationDraft = ResourceDraft(True, True)
        Assert.Equal("source-resource-pick",
                     ScheduledIssueRows.RowOf(New ScheduledIssue(code, "", ScheduledIssueSide.Source), bothResources))
        Assert.Equal("destination-resource-pick",
                     ScheduledIssueRows.RowOf(New ScheduledIssue(code, "", ScheduledIssueSide.Destination), bothResources))

        ' Side = None falls back to whichever side in the draft is a Resource.
        Assert.Equal("destination-resource-pick",
                     ScheduledIssueRows.RowOf(New ScheduledIssue(code, "", ScheduledIssueSide.None), ResourceDraft(False, True)))
        Assert.Equal("source-resource-pick",
                     ScheduledIssueRows.RowOf(New ScheduledIssue(code, "", ScheduledIssueSide.None), ResourceDraft(True, False)))

        ' When the side is not a Resource, falls back to the main side row.
        Assert.Equal("source",
                     ScheduledIssueRows.RowOf(New ScheduledIssue(code, "", ScheduledIssueSide.Source), PathDraft()))
        Assert.Equal("destination",
                     ScheduledIssueRows.RowOf(New ScheduledIssue(code, "", ScheduledIssueSide.Destination), PathDraft()))
    End Sub

    <Fact>
    Public Sub Resource_folder_outside_root_routes_to_side_resource_folder()
        Dim bothResources As ScheduledOperationDraft = ResourceDraft(True, True)
        Assert.Equal("source-resource-folder",
                     ScheduledIssueRows.RowOf(New ScheduledIssue(ScheduledIssueCode.ResourceFolderOutsideRoot, "", ScheduledIssueSide.Source), bothResources))
        Assert.Equal("destination-resource-folder",
                     ScheduledIssueRows.RowOf(New ScheduledIssue(ScheduledIssueCode.ResourceFolderOutsideRoot, "", ScheduledIssueSide.Destination), bothResources))
        Assert.Equal("destination-resource-folder",
                     ScheduledIssueRows.RowOf(New ScheduledIssue(ScheduledIssueCode.ResourceFolderOutsideRoot, "", ScheduledIssueSide.None), ResourceDraft(False, True)))
        Assert.Equal("source-resource-folder",
                     ScheduledIssueRows.RowOf(New ScheduledIssue(ScheduledIssueCode.ResourceFolderOutsideRoot, "", ScheduledIssueSide.Source), Nothing))
        Assert.Equal("destination",
                     ScheduledIssueRows.RowOf(New ScheduledIssue(ScheduledIssueCode.ResourceFolderOutsideRoot, "", ScheduledIssueSide.Destination), PathDraft()))
    End Sub

    <Fact>
    Public Sub Drive_age_unsupported_uses_younger_than_only_when_older_than_is_unset()
        Dim issue As New ScheduledIssue(ScheduledIssueCode.DriveAgeUnsupported)

        Dim youngerOnly As ScheduledOperationDraft = PathDraft()
        youngerOnly.YoungerThanHours = 24
        Assert.Equal("younger-than", ScheduledIssueRows.RowOf(issue, youngerOnly))

        Dim olderOnly As ScheduledOperationDraft = PathDraft()
        olderOnly.OlderThanHours = 48
        Assert.Equal("older-than", ScheduledIssueRows.RowOf(issue, olderOnly))

        Dim both As ScheduledOperationDraft = PathDraft()
        both.OlderThanHours = 12
        both.YoungerThanHours = 48
        Assert.Equal("older-than", ScheduledIssueRows.RowOf(issue, both))

        Assert.Equal("older-than", ScheduledIssueRows.RowOf(issue, PathDraft()))
    End Sub

    <Fact>
    Public Sub Every_defined_issue_code_and_unknown_fallback_resolve_to_a_valid_row_and_group()
        Dim draft As ScheduledOperationDraft = ResourceDraft(True, True)
        For Each code As ScheduledIssueCode In [Enum].GetValues(Of ScheduledIssueCode)()
            Dim rowId As String = ScheduledIssueRows.RowOf(New ScheduledIssue(code), draft)
            Assert.False(String.IsNullOrEmpty(rowId), code.ToString())
            Assert.False(String.IsNullOrEmpty(ScheduledIssueRows.GroupOf(rowId)), rowId)
        Next
        Assert.Equal("name", ScheduledIssueRows.RowOf(Nothing, draft))
        Assert.Equal("name", ScheduledIssueRows.RowOf(New ScheduledIssue(CType(9999, ScheduledIssueCode)), draft))
    End Sub

    <Theory>
    <InlineData("name", "what")>
    <InlineData("source", "what")>
    <InlineData("destination", "what")>
    <InlineData("verdict", "what")>
    <InlineData("source-resource-pick", "source-resource")>
    <InlineData("source-resource-folder", "source-resource")>
    <InlineData("destination-resource-pick", "destination-resource")>
    <InlineData("destination-resource-folder", "destination-resource")>
    <InlineData("source-drive-pick", "source-drive")>
    <InlineData("destination-drive-pick", "destination-drive")>
    <InlineData("fill-chunk", "fill")>
    <InlineData("fill-filedo", "fill")>
    <InlineData("backup-password", "backup")>
    <InlineData("keep-days", "backup")>
    <InlineData("type-all", "conditions")>
    <InlineData("older-than", "conditions")>
    <InlineData("younger-than", "conditions")>
    <InlineData("smaller-than", "conditions")>
    <InlineData("preview-summary", "preview")>
    <InlineData("preview-list", "preview")>
    <InlineData("interval", "schedule")>
    <InlineData("autostart", "schedule")>
    <InlineData("", "what")>
    <InlineData("unknown-row", "what")>
    Public Sub GroupOf_maps_every_row_to_its_owning_group(rowId As String, expectedGroup As String)
        Assert.Equal(expectedGroup, ScheduledIssueRows.GroupOf(rowId))
    End Sub

End Class
