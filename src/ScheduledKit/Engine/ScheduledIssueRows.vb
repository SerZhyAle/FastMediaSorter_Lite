Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

' Scheduled file operations (ticket FMSWIN-0403, slices 14-D and 14-E) - mapping save-time issues to the rows and
' groups of D5 «Операция по расписанию» (structure/sm-scheduled.md 5.3, 6.1, 6.2).
'
' Pure over the issue and the draft: no UI types, no disk or registry reads. Resource issues (codes 12, 13, 14, 16, 17)
' carry their side from 14-A3 (ScheduledValidation.CheckResource) and fall back to the draft's Resource side when Side is
' None; when that side is currently a Resource, they land on its side group's row (-resource-pick / -resource-folder).

Friend NotInheritable Class ScheduledIssueRows

    Private Sub New()
    End Sub

    ''' <summary>The D5 row id that should display <paramref name="issue"/> (structure/sm-scheduled.md 5.3, 6.1, 6.2).</summary>
    Friend Shared Function RowOf(issue As ScheduledIssue, draft As ScheduledOperationDraft) As String
        If issue Is Nothing Then Return "name"
        Select Case issue.Code
            Case ScheduledIssueCode.SourceMissing,
                 ScheduledIssueCode.SourceNotAbsolute,
                 ScheduledIssueCode.SourceProtected,
                 ScheduledIssueCode.DriveDeleteUnsupported,
                 ScheduledIssueCode.LocalStorageRequired,
                 ScheduledIssueCode.BackupNeedsPaths
                Return "source"
            Case ScheduledIssueCode.DestinationMissing,
                 ScheduledIssueCode.DestinationNotAbsolute,
                 ScheduledIssueCode.DestinationInsideSource,
                 ScheduledIssueCode.DestinationProtected,
                 ScheduledIssueCode.SameResourceFolder,
                 ScheduledIssueCode.DriveBothSides
                Return "destination"
            Case ScheduledIssueCode.TypeMaskEmpty
                Return "type-all"
            Case ScheduledIssueCode.AgeBoundsContradict
                Return "younger-than"
            Case ScheduledIssueCode.SizeBoundsContradict
                Return "smaller-than"
            Case ScheduledIssueCode.NegativeBound
                Return "older-than"
            Case ScheduledIssueCode.ResourceReadOnly,
                 ScheduledIssueCode.ResourcePinLocked,
                 ScheduledIssueCode.ResourceMissing,
                 ScheduledIssueCode.ResourceUnsupported
                Dim sideName As String = ResourceSide(issue, draft)
                If SideIsResource(sideName, draft) Then Return sideName & "-resource-pick"
                Return sideName
            Case ScheduledIssueCode.ResourceFolderOutsideRoot
                Dim sideName As String = ResourceSide(issue, draft)
                If draft Is Nothing OrElse SideIsResource(sideName, draft) Then Return sideName & "-resource-folder"
                Return sideName
            Case ScheduledIssueCode.DefinitionUnreadable
                Return "name"
            Case ScheduledIssueCode.DriveAgeUnsupported
                If draft IsNot Nothing AndAlso Not draft.OlderThanHours.HasValue AndAlso draft.YoungerThanHours.HasValue Then
                    Return "younger-than"
                End If
                Return "older-than"
            Case ScheduledIssueCode.BackupPasswordMissing
                Return "backup-password"
            Case ScheduledIssueCode.BackupSetMissing
                Return "backup-set"
            Case Else
                Return "name"
        End Select
    End Function

    ''' <summary>The D5 group id that owns <paramref name="rowId"/>.</summary>
    Friend Shared Function GroupOf(rowId As String) As String
        If String.IsNullOrEmpty(rowId) Then Return "what"
        Select Case rowId
            Case "name", "action", "backup-source", "backup-set", "backup-set-unavailable",
                 "source", "source-recursive", "destination", "conflict", "delete-originals", "verdict"
                Return "what"
            Case "source-resource-none", "source-resource-pick", "source-resource-folder", "source-resource-note"
                Return "source-resource"
            Case "destination-resource-none", "destination-resource-pick", "destination-resource-folder", "destination-resource-note"
                Return "destination-resource"
            Case "source-drive-none", "source-drive-pick", "source-drive-note"
                Return "source-drive"
            Case "destination-drive-none", "destination-drive-pick", "destination-drive-note"
                Return "destination-drive"
            Case "fill-chunk", "fill-volume", "fill-ssd", "fill-filedo"
                Return "fill"
            Case "retention", "keep-count", "keep-days", "keep-monthly", "skip-links", "sealed", "backup-password", "backup-note", "backup-filedo"
                Return "backup"
            Case "type-all", "type-images", "type-audio", "type-video", "type-documents",
                 "time-filter", "older-than", "younger-than", "masks", "exclude-masks",
                 "larger-than", "smaller-than", "hidden"
                Return "conditions"
            Case "preview-summary", "preview-list", "preview-truncated"
                Return "preview"
            Case "anchor", "interval", "next-run", "enabled", "retry", "balloon", "autostart"
                Return "schedule"
            Case Else
                Return "what"
        End Select
    End Function

    Private Shared Function ResourceSide(issue As ScheduledIssue, draft As ScheduledOperationDraft) As String
        If issue.Side = ScheduledIssueSide.Source Then Return "source"
        If issue.Side = ScheduledIssueSide.Destination Then Return "destination"
        If draft IsNot Nothing Then
            If draft.Source IsNot Nothing AndAlso draft.Source.Kind = ScheduledLocationKind.Resource Then Return "source"
            If draft.Destination IsNot Nothing AndAlso draft.Destination.Kind = ScheduledLocationKind.Resource Then Return "destination"
        End If
        Return "source"
    End Function

    Private Shared Function SideIsResource(sideName As String, draft As ScheduledOperationDraft) As Boolean
        If draft Is Nothing Then Return False
        Dim location As ScheduledLocation = If(String.Equals(sideName, "destination", StringComparison.Ordinal), draft.Destination, draft.Source)
        Return location IsNot Nothing AndAlso location.Kind = ScheduledLocationKind.Resource
    End Function

End Class
