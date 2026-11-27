Option Strict On
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' The editor's model of scheduled operations (ticket FMSWIN-0403, slice 14-A2): the draft and its round trip, the choice lists,
''' the visibility matrix of structure/sm-scheduled.md 5.2, the location edits, the picker defaults and the live notes. All of it is
''' pure over its arguments - the machine is a fake probe - so nothing here opens a window or reads a real folder.
''' </summary>
<Collection(ScheduledCollection.Name)>
Public Class ScheduledEditorModelTests

    ' --- a fake machine ---------------------------------------------------------------------------------

    Private NotInheritable Class FakeProbe
        Implements IVolumeProbe

        Friend FillVolumeCalls As Integer
        Friend FileDoCalls As Integer
        Friend VerdictCalls As Integer
        Friend Volume As New FillVolumeInfo()
        Friend FileDoThere As Boolean = True

        Public Function FillVolume(path As String) As FillVolumeInfo Implements IVolumeProbe.FillVolume
            FillVolumeCalls += 1
            Return Volume
        End Function

        Public Function FileDoPresent() As Boolean Implements IVolumeProbe.FileDoPresent
            FileDoCalls += 1
            Return FileDoThere
        End Function

        Public Function DeleteVerdict(location As ScheduledLocation) As String Implements IVolumeProbe.DeleteVerdict
            VerdictCalls += 1
            Return "verdict-of-" & location.Describe()
        End Function
    End Class

    ' --- the draft: one operation per action, a round trip ---------------------------------------------

    Private Shared Function Sample(action As ScheduledAction) As ScheduledOperation
        Dim op As New ScheduledOperation With {
            .Id = "0a1b2c3d4e5f",
            .Name = "Sample " & action.ToString(),
            .Enabled = False,
            .Action = action,
            .AnchorMinutes = 95,
            .StartDate = New DateTime(2026, 10, 1),
            .IntervalMinutes = 360,
            .Conflict = ScheduledConflict.Overwrite,
            .ShowBalloonOnError = True}
        op.RetryMissedRunsAtStart = False
        op.Source = New ScheduledLocation With {.Kind = ScheduledLocationKind.Path, .Path = "C:\data\in", .Recursive = False}
        If op.NeedsDestination Then
            op.Destination = New ScheduledLocation With {.Kind = ScheduledLocationKind.Resource, .ResourceId = "res-1",
                .ResourceName = "NAS", .Path = "/backup"}
        End If
        op.Conditions = New ScheduledConditions With {
            .TypeMask = ScheduledTypeMask.Images Or ScheduledTypeMask.Video,
            .TimeFilter = ScheduledTimeFilter.LastDay,
            .NameMask = "*.jpg;IMG_??.png",
            .ExcludeMask = "*.tmp",
            .MinAgeHours = 50,
            .MaxAgeHours = 500,
            .MinSizeBytes = 10L * 1024L * 1024L,
            .MaxSizeBytes = 200L * 1024L * 1024L,
            .IncludeHidden = True}
        Select Case action
            Case ScheduledAction.Archive
                op.DeleteOriginalsAfterVerify = True
            Case ScheduledAction.FillFreeSpace
                op.ChunkSizeMb = 2000
            Case ScheduledAction.Backup
                op.BackupRetention = BackupRetentionMode.Dated
                op.BackupKeepDays = 30
                op.BackupKeepCount = 12
                op.BackupKeepMonthly = True
                op.BackupSkipLinks = True
                op.BackupSealed = True
        End Select
        Return op
    End Function

    <Theory>
    <InlineData(0)>
    <InlineData(1)>
    <InlineData(2)>
    <InlineData(3)>
    <InlineData(4)>
    <InlineData(5)>
    Public Sub An_operation_survives_the_trip_through_the_draft(actionIndex As Integer)
        Dim op As ScheduledOperation = Sample(CType(actionIndex, ScheduledAction))
        Dim back As ScheduledOperation = ScheduledOperationDraft.FromOperation(op).ToOperation(op)
        Assert.Equal(ScheduledJson.Serialize(op), ScheduledJson.Serialize(back))
    End Sub

    <Fact>
    Public Sub A_hidden_rows_value_survives_an_action_switch()
        Dim op As ScheduledOperation = Sample(ScheduledAction.Copy)
        Dim draft As ScheduledOperationDraft = ScheduledOperationDraft.FromOperation(op)
        draft.Action = ScheduledAction.Delete
        Dim asDelete As ScheduledOperation = draft.ToOperation(op)
        Assert.True(asDelete.Destination.IsEmpty)
        draft.Action = ScheduledAction.Copy
        Dim again As ScheduledOperation = draft.ToOperation(asDelete)
        Assert.Equal("res-1", again.Destination.ResourceId)
        Assert.Equal("/backup", again.Destination.Path)
    End Sub

    <Fact>
    Public Sub A_hidden_backup_row_is_written_only_for_a_backup()
        Dim op As ScheduledOperation = Sample(ScheduledAction.Copy)
        Dim draft As ScheduledOperationDraft = ScheduledOperationDraft.FromOperation(op)
        draft.Sealed = True
        draft.SkipLinks = True
        draft.DeleteOriginals = True
        draft.ChunkSizeMb = 5000
        Dim written As ScheduledOperation = draft.ToOperation(op)
        Assert.False(written.BackupSealed)
        Assert.False(written.BackupSkipLinks)
        Assert.False(written.DeleteOriginalsAfterVerify)
        Assert.Equal(op.ChunkSizeMb, written.ChunkSizeMb)
        draft.Action = ScheduledAction.Archive
        Assert.True(draft.ToOperation(op).DeleteOriginalsAfterVerify)
    End Sub

    <Fact>
    Public Sub The_keep_count_and_the_keep_days_are_two_values()
        Dim op As ScheduledOperation = Sample(ScheduledAction.Backup)
        Dim draft As ScheduledOperationDraft = ScheduledOperationDraft.FromOperation(op)
        Assert.Equal(30, draft.KeepDays)
        Assert.Equal(12, draft.KeepCount)
        draft.Retention = BackupRetentionMode.Generations
        draft.KeepMonthly = True
        Dim written As ScheduledOperation = draft.ToOperation(op)
        Assert.Equal(12, written.BackupKeepCount)
        Assert.Equal(30, written.BackupKeepDays)
        Assert.False(written.BackupKeepMonthly)
        op.BackupKeepCount = 0
        Assert.Equal(ScheduledValidation.NormalizeKeepCount(0), ScheduledOperationDraft.FromOperation(op).KeepCount)
    End Sub

    <Fact>
    Public Sub The_conditions_convert_between_hours_megabytes_and_the_stored_units()
        Dim op As ScheduledOperation = Sample(ScheduledAction.Copy)
        Dim draft As ScheduledOperationDraft = ScheduledOperationDraft.FromOperation(op)
        Assert.Equal(50, draft.OlderThanHours.Value)
        Assert.Equal(500, draft.YoungerThanHours.Value)
        Assert.Equal(10, draft.LargerThanMb.Value)
        Assert.Equal(200, draft.SmallerThanMb.Value)
        draft.OlderThanHours = 3 * 24 + 5
        draft.LargerThanMb = Nothing
        Dim written As ScheduledOperation = draft.ToOperation(op)
        Assert.Equal(77L, written.Conditions.MinAgeHours.Value)
        Assert.False(written.Conditions.MinSizeBytes.HasValue)
        Assert.Equal(200L * 1024L * 1024L, written.Conditions.MaxSizeBytes.Value)
    End Sub

    <Fact>
    Public Sub The_default_conditions_are_recognised()
        Assert.True(New ScheduledOperationDraft().ConditionsAreDefault())
        For which As Integer = 0 To 8
            Dim other As New ScheduledOperationDraft()
            Select Case which
                Case 0 : other.Types = ScheduledTypeMask.Images
                Case 1 : other.TimeFilter = ScheduledTimeFilter.LastHour
                Case 2 : other.Masks = "*.a"
                Case 3 : other.ExcludeMasks = "*.b"
                Case 4 : other.OlderThanHours = 0
                Case 5 : other.YoungerThanHours = 1
                Case 6 : other.LargerThanMb = 0
                Case 7 : other.SmallerThanMb = 1
                Case Else : other.Hidden = True
            End Select
            Assert.False(other.ConditionsAreDefault(), "condition " & which.ToString())
        Next
    End Sub

    <Fact>
    Public Sub A_new_draft_is_a_daily_copy_starting_now_with_the_prefill_as_its_source()
        Dim now As New DateTime(2026, 11, 26, 14, 35, 0)
        Dim draft As ScheduledOperationDraft = ScheduledOperationDraft.NewDefault("D:\photos", now)
        Assert.Equal(ScheduledAction.Copy, draft.Action)
        Assert.Equal(14 * 60 + 35, draft.AnchorMinutes)
        Assert.Equal(ScheduleMath.DefaultIntervalMinutes, draft.IntervalMinutes)
        Assert.True(draft.Enabled)
        Assert.True(draft.Retry)
        Assert.Equal(ScheduledLocationKind.Path, draft.Source.Kind)
        Assert.Equal("D:\photos", draft.Source.Path)
        Assert.True(ScheduledOperationDraft.NewDefault("  ", now).Source.IsEmpty)
    End Sub

    ' --- the choice lists -------------------------------------------------------------------------------

    <Fact>
    Public Sub The_choice_lists_hold_every_member_in_enum_order_with_the_words_of_the_text_module()
        Dim actions = ScheduledChoiceLists.Actions()
        Assert.Equal(6, actions.Count)
        For index As Integer = 0 To actions.Count - 1
            Assert.Equal(index, CInt(actions(index).Key))
            Assert.Equal(ScheduledText.ActionName(actions(index).Key), actions(index).Value)
        Next
        Dim conflicts = ScheduledChoiceLists.Conflicts()
        Assert.Equal(3, conflicts.Count)
        For index As Integer = 0 To conflicts.Count - 1
            Assert.Equal(index, CInt(conflicts(index).Key))
            Assert.Equal(ScheduledText.ConflictName(conflicts(index).Key), conflicts(index).Value)
        Next
        Dim filters = ScheduledChoiceLists.TimeFilters()
        Assert.Equal(4, filters.Count)
        For index As Integer = 0 To filters.Count - 1
            Assert.Equal(index, CInt(filters(index).Key))
            Assert.Equal(ScheduledText.TimeFilterName(filters(index).Key), filters(index).Value)
        Next
        Dim retentions = ScheduledChoiceLists.Retentions()
        Assert.Equal(2, retentions.Count)
        Assert.Equal(BackupRetentionMode.Generations, retentions(0).Key)
        Assert.Equal(BackupRetentionMode.Dated, retentions(1).Key)
        Assert.Equal(ScheduledOperation.ChunkSizesMb, ScheduledChoiceLists.FillChunks().ToArray())
    End Sub

    <Fact>
    Public Sub The_choice_id_of_every_member_gives_the_member_back()
        Assert.Equal("copy", ScheduledChoiceLists.IdOf(ScheduledAction.Copy))
        Assert.Equal("fillfreespace", ScheduledChoiceLists.IdOf(ScheduledAction.FillFreeSpace))
        For Each member As ScheduledAction In [Enum].GetValues(GetType(ScheduledAction))
            Assert.Equal(member, ScheduledChoiceLists.FromId(ScheduledChoiceLists.IdOf(member), ScheduledAction.Copy))
            Assert.Equal(member, ScheduledChoiceLists.FromId(ScheduledChoiceLists.IdOf(member), ScheduledAction.Backup))
        Next
        For Each member As ScheduledConflict In [Enum].GetValues(GetType(ScheduledConflict))
            Assert.Equal(member, ScheduledChoiceLists.FromId(ScheduledChoiceLists.IdOf(member), ScheduledConflict.KeepBoth))
            Assert.Equal(member, ScheduledChoiceLists.FromId(ScheduledChoiceLists.IdOf(member), ScheduledConflict.Skip))
        Next
        For Each member As ScheduledTimeFilter In [Enum].GetValues(GetType(ScheduledTimeFilter))
            Assert.Equal(member, ScheduledChoiceLists.FromId(ScheduledChoiceLists.IdOf(member), ScheduledTimeFilter.LastDay))
            Assert.Equal(member, ScheduledChoiceLists.FromId(ScheduledChoiceLists.IdOf(member), ScheduledTimeFilter.All))
        Next
        For Each member As BackupRetentionMode In [Enum].GetValues(GetType(BackupRetentionMode))
            Assert.Equal(member, ScheduledChoiceLists.FromId(ScheduledChoiceLists.IdOf(member), BackupRetentionMode.Dated))
            Assert.Equal(member, ScheduledChoiceLists.FromId(ScheduledChoiceLists.IdOf(member), BackupRetentionMode.Generations))
        Next
    End Sub

    <Fact>
    Public Sub An_unknown_choice_id_gives_the_fallback()
        Assert.Equal(ScheduledAction.Move, ScheduledChoiceLists.FromId("nonsense", ScheduledAction.Move))
        Assert.Equal(ScheduledAction.Move, ScheduledChoiceLists.FromId("", ScheduledAction.Move))
        Assert.Equal(ScheduledAction.Move, ScheduledChoiceLists.FromId(Nothing, ScheduledAction.Move))
    End Sub

    ' --- the shape: structure/sm-scheduled.md 5.2 -------------------------------------------------------

    ''' <summary>Rows of the matrix, then one letter per action in the order Copy, Move, Delete, Archive, Fill, Backup (Y = shown).</summary>
    Private Shared ReadOnly Matrix As String()() = {
        New String() {"recursive", "YYYY--"},
        New String() {"destination", "YY-Y-Y"},
        New String() {"conflict", "YY----"},
        New String() {"delete-originals", "---Y--"},
        New String() {"fill", "----Y-"},
        New String() {"backup", "-----Y"},
        New String() {"conditions", "YYYY--"},
        New String() {"preview", "YYYY--"},
        New String() {"source-resource", "YYY--Y"},
        New String() {"source-drive", "YY-Y--"},
        New String() {"destination-resource", "YY---Y"},
        New String() {"destination-drive", "YY-Y--"},
        New String() {"verdict", "--YY--"}}

    Public Shared Function MatrixCells() As IEnumerable(Of Object())
        Dim cells As New List(Of Object())()
        For Each row As String() In Matrix
            For action As Integer = 0 To 5
                cells.Add(New Object() {action, row(0), row(1)(action) = "Y"c})
            Next
        Next
        Return cells
    End Function

    Private Shared Function Shown(shape As ScheduledEditorShape, action As ScheduledAction, row As String) As Boolean
        Select Case row
            Case "recursive" : Return shape.ShowsRecursive
            Case "destination" : Return shape.ShowsDestination
            Case "conflict" : Return shape.ShowsConflict
            Case "delete-originals" : Return shape.ShowsDeleteOriginals
            Case "fill" : Return shape.ShowsFill
            Case "backup" : Return shape.ShowsBackup
            Case "conditions" : Return shape.ShowsConditions
            Case "preview" : Return shape.ShowsPreview
            Case "source-resource" : Return shape.Offers(False, ScheduledPickerWay.Resource)
            Case "source-drive" : Return shape.Offers(False, ScheduledPickerWay.Drive)
            Case "destination-resource" : Return shape.Offers(True, ScheduledPickerWay.Resource)
            Case "destination-drive" : Return shape.Offers(True, ScheduledPickerWay.Drive)
            Case "verdict" : Return ScheduledEditorShape.Removes(action, True)
            Case Else : Throw New ArgumentException("no such row: " & row)
        End Select
    End Function

    <Theory>
    <MemberData(NameOf(MatrixCells))>
    Public Sub Each_action_shows_the_rows_of_the_matrix(actionIndex As Integer, row As String, expected As Boolean)
        Dim action As ScheduledAction = CType(actionIndex, ScheduledAction)
        Dim shape As ScheduledEditorShape = ScheduledEditorShape.For(action, ScheduledLocationKind.Path, ScheduledLocationKind.Path, True)
        Assert.True(expected = Shown(shape, action, row), action.ToString() & " / " & row & ": expected " & expected.ToString())
    End Sub

    <Fact>
    Public Sub A_folder_is_offered_on_a_side_the_action_has_and_nowhere_else()
        For Each action As ScheduledAction In [Enum].GetValues(GetType(ScheduledAction))
            Dim shape As ScheduledEditorShape = ScheduledEditorShape.For(action, ScheduledLocationKind.Path, ScheduledLocationKind.Path, False)
            Assert.True(shape.Offers(False, ScheduledPickerWay.Folder))
            Assert.Equal(shape.ShowsDestination, shape.Offers(True, ScheduledPickerWay.Folder))
        Next
    End Sub

    <Fact>
    Public Sub Google_Drive_is_offered_while_signed_in_or_while_the_side_already_holds_it()
        Dim signedOut As ScheduledEditorShape = ScheduledEditorShape.For(ScheduledAction.Copy, ScheduledLocationKind.Path, ScheduledLocationKind.Path, False)
        Assert.False(signedOut.Offers(False, ScheduledPickerWay.Drive))
        Assert.False(signedOut.Offers(True, ScheduledPickerWay.Drive))
        Dim held As ScheduledEditorShape = ScheduledEditorShape.For(ScheduledAction.Copy, ScheduledLocationKind.Drive, ScheduledLocationKind.Drive, False)
        Assert.True(held.Offers(False, ScheduledPickerWay.Drive))
        Assert.True(held.Offers(True, ScheduledPickerWay.Drive))
        ' A Drive source that stays after the action became a delete, a fill or a backup is not offered again.
        For Each action As ScheduledAction In {ScheduledAction.Delete, ScheduledAction.FillFreeSpace, ScheduledAction.Backup}
            Dim shape As ScheduledEditorShape = ScheduledEditorShape.For(action, ScheduledLocationKind.Drive, ScheduledLocationKind.Drive, True)
            Assert.False(shape.Offers(False, ScheduledPickerWay.Drive), action.ToString())
        Next
    End Sub

    <Fact>
    Public Sub Only_a_delete_or_an_archive_with_delete_originals_removes_files()
        For Each action As ScheduledAction In [Enum].GetValues(GetType(ScheduledAction))
            For Each deleteOriginals As Boolean In {False, True}
                Dim expected As Boolean = action = ScheduledAction.Delete OrElse (action = ScheduledAction.Archive AndAlso deleteOriginals)
                Assert.Equal(expected, ScheduledEditorShape.Removes(action, deleteOriginals))
            Next
        Next
    End Sub

    ' --- the locations ----------------------------------------------------------------------------------

    <Fact>
    Public Sub A_location_shows_as_its_text_and_reads_back_as_a_folder_only_when_typeable()
        Dim folder As ScheduledLocation = ScheduledLocationEditor.Parse("  C:\data  ", False)
        Assert.Equal(ScheduledLocationKind.Path, folder.Kind)
        Assert.Equal("C:\data", folder.Path)
        Assert.False(folder.Recursive)
        Assert.True(ScheduledLocationEditor.IsTypeable(folder))
        Assert.Equal("C:\data", ScheduledLocationEditor.Display(folder))
        Assert.Equal("", ScheduledLocationEditor.Parse(Nothing, True).Path)

        Dim resource As ScheduledLocation = ScheduledLocationEditor.WithResource(
            New ResourceDescriptor With {.Id = "r1", .DisplayName = "NAS", .RootPath = "/"}, "/photos", True)
        Assert.Equal(ScheduledLocationKind.Resource, resource.Kind)
        Assert.Equal("r1", resource.ResourceId)
        Assert.Equal("NAS", resource.ResourceName)
        Assert.Equal("/photos", resource.Path)
        Assert.False(ScheduledLocationEditor.IsTypeable(resource))
        Assert.Equal(resource.Describe(), ScheduledLocationEditor.Display(resource))

        Dim drive As ScheduledLocation = ScheduledLocationEditor.WithDrive(New ScheduledDriveChoice("dev-1", "Phone", "res-9", "Phone: DCIM"))
        Assert.Equal(ScheduledLocationKind.Drive, drive.Kind)
        Assert.Equal("dev-1", drive.ResourceId)
        Assert.Equal("res-9", drive.DriveResourceId)
        Assert.Equal("Phone", drive.DriveDeviceName)
        Assert.Equal("Phone: DCIM", drive.ResourceName)
        Assert.Equal("", drive.Path)
        Assert.False(ScheduledLocationEditor.IsTypeable(drive))
        Assert.Equal(ScheduledText.ShortLocation(drive), ScheduledLocationEditor.Display(drive))

        Dim replaced As ScheduledLocation = ScheduledLocationEditor.WithFolder("E:\x", True)
        Assert.Equal(ScheduledLocationKind.Path, replaced.Kind)
        Assert.Equal("", replaced.ResourceId)
        Assert.Equal("", replaced.DriveResourceId)
    End Sub

    ' --- the pickers ------------------------------------------------------------------------------------

    <Fact>
    Public Sub The_resource_picker_starts_on_the_held_resource_and_its_folder()
        Dim offered As New List(Of ResourceDescriptor) From {
            New ResourceDescriptor With {.Id = "a", .DisplayName = "A", .RootPath = "/a"},
            New ResourceDescriptor With {.Id = "B", .DisplayName = "B", .RootPath = "/b"}}
        Dim held As New ScheduledLocation With {.Kind = ScheduledLocationKind.Resource, .ResourceId = "b", .Path = "/b/sub"}
        Dim chosen As ResourceDescriptor = ScheduledSidePickerModel.DefaultResource(offered, held)
        Assert.Same(offered(1), chosen)
        Assert.Equal("/b/sub", ScheduledSidePickerModel.DefaultFolder(chosen, held))
        Assert.Equal("/a", ScheduledSidePickerModel.DefaultFolder(offered(0), held))

        Dim none As New ScheduledLocation()
        Assert.Same(offered(0), ScheduledSidePickerModel.DefaultResource(offered, none))
        Assert.Equal("/a", ScheduledSidePickerModel.DefaultFolder(offered(0), none))
        Assert.Null(ScheduledSidePickerModel.DefaultResource(New List(Of ResourceDescriptor)(), none))
        Assert.Equal("", ScheduledSidePickerModel.DefaultFolder(Nothing, none))
    End Sub

    <Fact>
    Public Sub DriveChoices_keeps_a_held_choice_that_is_not_listed()
        Dim listed As New List(Of ScheduledDriveChoice) From {New ScheduledDriveChoice("", "", "", ""), New ScheduledDriveChoice("d1", "One", "", "One")}
        Dim held As New ScheduledLocation With {.Kind = ScheduledLocationKind.Drive, .ResourceId = "gone", .DriveDeviceName = "Gone", .ResourceName = "Gone"}
        Dim choices = ScheduledSidePickerModel.DriveChoices(listed, held)
        Assert.Equal(3, choices.Count)
        Assert.Equal("gone", choices(2).DeviceId)
        Assert.Equal("gone|", ScheduledSidePickerModel.DriveChoiceId(held, choices))
        ' A listed one is not added twice, and a side that is not Drive adds nothing.
        Dim listedHeld As New ScheduledLocation With {.Kind = ScheduledLocationKind.Drive, .ResourceId = "d1"}
        Assert.Equal(2, ScheduledSidePickerModel.DriveChoices(listed, listedHeld).Count)
        Assert.Equal("d1|", ScheduledSidePickerModel.DriveChoiceId(listedHeld, listed))
        Assert.Equal(2, ScheduledSidePickerModel.DriveChoices(listed, New ScheduledLocation()).Count)
        Assert.Equal(2, listed.Count)
    End Sub

    <Fact>
    Public Sub The_drive_choice_id_names_the_device_and_the_resource()
        Dim anyDevice As New ScheduledDriveChoice("", "", "", "")
        Assert.Equal("|", ScheduledSidePickerModel.DriveChoiceId(anyDevice))
        Assert.Equal("d|r", ScheduledSidePickerModel.DriveChoiceId(New ScheduledDriveChoice("d", "D", "r", "D: R")))
        Dim choices As New List(Of ScheduledDriveChoice) From {anyDevice, New ScheduledDriveChoice("d", "D", "r", "D: R")}
        Assert.Equal("|", ScheduledSidePickerModel.DriveChoiceId(New ScheduledLocation(), choices))
        Assert.Equal("", ScheduledSidePickerModel.DriveChoiceId(New ScheduledLocation(), New List(Of ScheduledDriveChoice)()))
    End Sub

    <Fact>
    Public Sub The_drive_choice_text_is_its_label_or_the_words_of_its_side()
        Dim anyDevice As New ScheduledDriveChoice("", "", "", "")
        Assert.Equal(Localization.T("Что другие устройства присылают на этот ПК"), ScheduledSidePickerModel.DriveChoiceText(anyDevice, "source"))
        Assert.Equal(Localization.T("Любое из моих устройств"), ScheduledSidePickerModel.DriveChoiceText(anyDevice, "destination"))
        Assert.Equal("D: R", ScheduledSidePickerModel.DriveChoiceText(New ScheduledDriveChoice("d", "D", "r", "D: R"), "source"))
    End Sub

    ' --- the live notes ---------------------------------------------------------------------------------

    <Fact>
    Public Sub A_network_path_is_recognised_and_no_probe_is_called_for_it()
        Assert.True(ScheduledEditorNotes.LooksLikeNetworkPath("\\server\share"))
        Assert.False(ScheduledEditorNotes.LooksLikeNetworkPath("\\?\C:\data"))
        Assert.False(ScheduledEditorNotes.LooksLikeNetworkPath("\\.\pipe\x"))
        Assert.False(ScheduledEditorNotes.LooksLikeNetworkPath("C:\data"))
        Assert.False(ScheduledEditorNotes.LooksLikeNetworkPath(Nothing))
        Dim probe As New FakeProbe()
        Dim notes As New ScheduledEditorNotes(probe)
        Dim draft As New ScheduledOperationDraft With {.Action = ScheduledAction.FillFreeSpace}
        draft.Source.Path = "\\server\share"
        Dim lines = notes.FillVolumeLines(draft)
        Assert.Single(lines)
        Assert.Equal(Localization.T("Заполнение свободного места работает только с локальным диском или папкой на нём."), lines(0))
        Assert.Equal(0, probe.FillVolumeCalls)
    End Sub

    <Fact>
    Public Sub A_fill_note_names_the_volume_and_ends_with_the_ssd_line()
        Dim probe As New FakeProbe()
        probe.Volume = New FillVolumeInfo With {.Known = True, .Root = "C:\", .TotalBytes = 100L * 1024L * 1024L * 1024L,
            .FreeBytes = 40L * 1024L * 1024L * 1024L, .IsSystemVolume = True}
        Dim notes As New ScheduledEditorNotes(probe)
        Dim draft As New ScheduledOperationDraft With {.Action = ScheduledAction.FillFreeSpace}
        draft.Source.Path = "C:\fill"
        Dim volume = notes.FillVolumeLines(draft)
        Assert.Equal(3, volume.Count)
        Assert.Contains("C", volume(0))
        Dim all = notes.FillLines(draft)
        Assert.Equal(4, all.Count)
        Assert.Equal(ScheduledEditorNotes.SsdLine(), all(3))
        Assert.Equal(2, probe.FillVolumeCalls)

        ' An empty source: only the caveat.
        Dim empty As New ScheduledOperationDraft With {.Action = ScheduledAction.FillFreeSpace}
        Assert.Empty(notes.FillVolumeLines(empty))
        Assert.Single(notes.FillLines(empty))
        ' A folder that is not a path is refused without a probe.
        Dim remote As New ScheduledOperationDraft With {.Action = ScheduledAction.FillFreeSpace,
            .Source = New ScheduledLocation With {.Kind = ScheduledLocationKind.Resource, .ResourceId = "r", .Path = "/x"}}
        Assert.Single(notes.FillVolumeLines(remote))
    End Sub

    <Fact>
    Public Sub The_volume_name_is_the_drive_letter_or_the_mount_folder()
        Assert.Equal("C", ScheduledEditorNotes.VolumeName("C:\"))
        Assert.Equal("D", ScheduledEditorNotes.VolumeName("d:\"))
        Assert.Equal("\\?\Volume{1}", ScheduledEditorNotes.VolumeName("\\?\Volume{1}\"))
        Assert.Equal("", ScheduledEditorNotes.VolumeName(""))
    End Sub

    <Fact>
    Public Sub A_backup_note_follows_the_retention_the_seal_and_the_links()
        Dim notes As New ScheduledEditorNotes(New FakeProbe())
        Dim draft As New ScheduledOperationDraft With {.Action = ScheduledAction.Backup, .KeepCount = 5, .KeepDays = 30}
        Dim numbered = notes.BackupLines(draft, "photos-0a1b")
        Assert.Equal(2, numbered.Count)
        Assert.Contains("photos-0a1b_001.zip", numbered(1))
        draft.Retention = BackupRetentionMode.Dated
        draft.KeepMonthly = True
        draft.SkipLinks = True
        draft.Sealed = True
        Dim dated = notes.BackupLines(draft, "photos-0a1b")
        Assert.Equal(4, dated.Count)
        Assert.Contains("photos-0a1b-2611171300.fd-sec", dated(2))
        Assert.Equal(Localization.T("Символические ссылки и точки соединения пропускаются и записываются в журнал."), dated(3))
        ' The password sentence is not part of the note: it belongs to the password row.
        For Each line As String In dated
            Assert.DoesNotContain(Localization.T("Пароль хранится только на этом компьютере и не попадает в экспорт настроек. Без пароля копию открыть нельзя."), line)
        Next
    End Sub

    <Fact>
    Public Sub The_verdict_is_empty_unless_files_are_removed_and_asks_the_probe_for_a_known_source()
        Dim probe As New FakeProbe()
        Dim notes As New ScheduledEditorNotes(probe)
        Dim draft As New ScheduledOperationDraft With {.Action = ScheduledAction.Copy}
        draft.Source.Path = "C:\data"
        Assert.Equal("", notes.VerdictLine(draft))
        draft.Action = ScheduledAction.Archive
        Assert.Equal("", notes.VerdictLine(draft))
        draft.DeleteOriginals = True
        draft.Action = ScheduledAction.Delete
        Assert.Contains("verdict-of-", notes.VerdictLine(draft))
        Assert.Equal(1, probe.VerdictCalls)

        draft.Source = New ScheduledLocation()
        Assert.Equal(Localization.T("Удаление: куда пойдут файлы, станет известно, когда будет указан источник."), notes.VerdictLine(draft))
        Assert.Equal(1, probe.VerdictCalls)

        draft.Source = New ScheduledLocation With {.Kind = ScheduledLocationKind.Resource, .ResourceId = "r", .Path = "/x"}
        Assert.Contains("verdict-of-", notes.VerdictLine(draft))
        Assert.Equal(2, probe.VerdictCalls)
    End Sub

    <Fact>
    Public Sub FileDO_is_looked_for_once()
        Dim probe As New FakeProbe() With {.FileDoThere = False}
        Dim notes As New ScheduledEditorNotes(probe)
        Assert.True(notes.FileDoMissing())
        Assert.True(notes.FileDoMissing())
        Assert.Equal(1, probe.FileDoCalls)
        Dim found As New FakeProbe()
        Assert.False(New ScheduledEditorNotes(found).FileDoMissing())
    End Sub

End Class
