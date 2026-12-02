#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit

Public Class FilePanelRulesTests
    Private Shared Function Resource() As ResourceDescriptor
        Return New ResourceDescriptor With {.Id = "one", .Kind = ResourceKind.Sftp, .RootPath = "/root", .Host = "host"}
    End Function

    <Fact>
    Public Sub Drive_keeps_capabilities_and_destination_identity()
        Dim place As ManagerPlace = ManagerPlace.ForDrive("D:\", "D")
        Dim caps As New ProviderCapabilities()
        Assert.Same(caps, ManagerPolicyProjection.Project(place, caps, New List(Of ResourceDescriptor), Nothing, Nothing, False))
        Assert.Same(place, ManagerDestinationPlaces.Titled(place, Nothing))
        Assert.Single(ManagerDestinationPlaces.Allowed({place}, New List(Of ResourceDescriptor), Nothing))
    End Sub

    <Fact>
    Public Sub Command_availability_uses_the_planner_for_each_kind()
        Dim place As ManagerPlace = ManagerPlace.ForDrive("D:\MOV", "root")
        Dim location As ManagerLocation = ManagerLocation.AtRoot(place)
        Dim path As String = "D:\MOV\photo.jpg"
        Dim file As New ManagerEntry(ManagerEntry.IdOf(place, path), "photo.jpg", path,
                                     False, False, False, False, 1, DateTime.MinValue, path)
        Dim caps As New ProviderCapabilities(canWrite:=True, canDelete:=True, canRename:=True, canCreateFolder:=True)

        For Each kind As ManagerCommandKind In [Enum].GetValues(GetType(ManagerCommandKind))
            Assert.Equal(ManagerCommandPlanner.Allows(kind, caps, {file}, location),
                         ManagerPolicyProjection.Allows(kind, caps, {file}, location))
            Assert.Equal(ManagerCommandPlanner.Allows(kind, caps, Array.Empty(Of ManagerEntry)(), location),
                         ManagerPolicyProjection.Allows(kind, caps, Array.Empty(Of ManagerEntry)(), location))
        Next
    End Sub

    <Theory>
    <InlineData("missing")>
    <InlineData("pin")>
    <InlineData("changed")>
    <InlineData("unsupported")>
    <InlineData("connected")>
    Public Sub Unsafe_resource_is_refused(reason As String)
        Dim descriptor As ResourceDescriptor = Resource()
        Dim place As ManagerPlace = ManagerPlace.ForResource(descriptor)
        Dim resources As New List(Of ResourceDescriptor) From {descriptor}
        Dim connected As ResourceDescriptor = Nothing
        Select Case reason
            Case "missing" : resources.Clear()
            Case "pin" : descriptor.PinRequired = True
            Case "changed" : descriptor.PinChanged = True
            Case "unsupported" : descriptor.ProtectionUnsupported = True
            Case "connected" : connected = Resource() : connected.Host = "other"
        End Select
        Dim errorValue As ManagerCommandException = Assert.Throws(Of ManagerCommandException)(Sub() ManagerPolicyProjection.Project(place, New ProviderCapabilities(), resources, Nothing, connected, False))
        Assert.Equal(ManagerFailure.Permission, errorValue.Reason)
        If reason <> "connected" Then Assert.Empty(ManagerDestinationPlaces.Allowed({place}, resources, Nothing))
    End Sub

    <Fact>
    Public Sub Read_only_resource_strips_mutations_but_keeps_cost_facts()
        Dim descriptor As ResourceDescriptor = Resource()
        descriptor.ReadOnlyHint = True
        Dim place As ManagerPlace = ManagerPlace.ForResource(descriptor)
        Dim caps As New ProviderCapabilities(needsMaterialisation:=True, isMetered:=True, costHint:=ProviderCostHint.Slow)
        Dim result As ProviderCapabilities = ManagerPolicyProjection.Project(place, caps, {descriptor}, Nothing, Nothing, False)
        Assert.False(result.CanWrite OrElse result.CanDelete OrElse result.CanRename OrElse result.CanCreateFolder OrElse result.HasRecycleBin)
        Assert.Equal(caps.NeedsMaterialisation, result.NeedsMaterialisation)
        Assert.Equal(caps.IsMetered, result.IsMetered)
        Assert.Equal(caps.CostHint, result.CostHint)
        Assert.Empty(ManagerDestinationPlaces.Allowed({place}, {descriptor}, Nothing))
    End Sub

    <Theory>
    <InlineData("D:\MOV\..\outside", False)>
    <InlineData("D:\MOV2", False)>
    <InlineData("D:\MOV\inside", True)>
    Public Sub Destination_stays_under_its_root(path As String, valid As Boolean)
        Dim place As ManagerPlace = ManagerPlace.ForDrive("D:\MOV", "root")
        Dim normalized As String = Nothing
        Dim refusal As String = ManagerDestinationRules.Validate(place, path, normalized)
        Assert.Equal(valid, refusal Is Nothing)
        If valid Then Assert.Equal(path, normalized)
    End Sub

    <Fact>
    Public Sub Destination_refuses_nul()
        Dim normalized As String = Nothing
        Assert.NotNull(ManagerDestinationRules.Validate(ManagerPlace.ForDrive("D:\MOV", "root"), "D:\MOV\" & ChrW(0), normalized))
    End Sub

    <Fact>
    Public Sub Extraction_requires_one_archive_and_a_writable_destination()
        Dim archive As New ManagerEntry("one", "Pictures.ZIP", "D:\Pictures.ZIP", False, False, False, False, 1, DateTime.MinValue, "")
        Dim folder As New ManagerEntry("folder", "Folder.zip", "D:\Folder.zip", True, False, False, False, 0, DateTime.MinValue, "")
        Dim photo As New ManagerEntry("photo", "photo.jpg", "D:\photo.jpg", False, False, False, False, 1, DateTime.MinValue, "")

        Assert.True(ManagerArchiveRules.Allowed(True, True, {archive}, True))
        Assert.False(ManagerArchiveRules.Allowed(True, False, {archive}, True))
        Assert.False(ManagerArchiveRules.Allowed(True, True, {archive}, False))
        Assert.False(ManagerArchiveRules.Allowed(True, True, {archive, photo}, True))
        Assert.False(ManagerArchiveRules.Allowed(True, True, {folder}, True))
        Assert.False(ManagerArchiveRules.Allowed(True, True, {photo}, True))
        Assert.Null(ManagerArchiveRules.ExtractRefusal({archive}))
        Assert.Equal(Localization.T("Выберите один архив"), ManagerArchiveRules.ExtractRefusal({photo}))

        Assert.True(ManagerArchiveRules.Allowed(False, True, {photo}, False))
        Assert.False(ManagerArchiveRules.Allowed(False, False, {photo}, False))
    End Sub

    <Fact>
    Public Sub Archive_names_follow_the_destination_leaf_rules_and_zip_extension()
        Assert.Equal("Archive-20261125-101112.zip", ManagerArchiveRules.DefaultName(New DateTime(2026, 11, 25, 10, 11, 12)))
        Assert.Null(ManagerArchiveRules.ValidName(ResourceKind.Drive, "Pictures.ZIP"))
        Dim refusal As String = ManagerCommandPlanner.ReasonText(ManagerFailure.InvalidName)
        For Each name As String In {"", "CON.zip", "Archive.zip.", "Archive.zip ", "Archive.7z"}
            Assert.Equal(refusal, ManagerArchiveRules.ValidName(ResourceKind.Drive, name))
        Next
    End Sub

    <Fact>
    Public Sub Listing_outcomes_keep_the_existing_sentences()
        Dim messages As New Dictionary(Of ManagerStatusKind, String) From {
            {ManagerStatusKind.Ok, "Это место недоступно"},
            {ManagerStatusKind.Truncated, "Показана только часть папки - список неполный"},
            {ManagerStatusKind.Missing, "Папка не найдена"},
            {ManagerStatusKind.NotADirectory, "Это не папка"},
            {ManagerStatusKind.Denied, "Нет доступа к папке"},
            {ManagerStatusKind.Disconnected, "Нет связи с ресурсом"},
            {ManagerStatusKind.Cancelled, "Чтение папки отменено"},
            {ManagerStatusKind.OutsideRoot, "Путь выходит за пределы этого места"},
            {ManagerStatusKind.SignInNeeded, "Для этого ресурса нужен пароль - подключитесь к нему в главном окне"},
            {ManagerStatusKind.HostKeyUnknown, "Ключ сервера не подтверждён - подключитесь к нему в главном окне"},
            {ManagerStatusKind.Unavailable, "Это место недоступно"}
        }

        For Each message In messages
            Dim result As New ManagerListingResult(1, ManagerIntent.Go, Nothing, message.Key, Nothing, Nothing)
            Assert.Equal(Localization.T(message.Value), ManagerListingText.Describe(result))
        Next
    End Sub

    <Fact>
    Public Sub Slot_keys_distinguish_the_top_row_from_the_numpad()
        Dim topRow As Boolean
        For digit As Integer = 0 To 9
            Dim slot As Integer = If(digit = 0, 10, digit)
            Assert.Equal(slot, PanelKeys.SlotFromVirtualKey(&H30 + digit, topRow))
            Assert.True(topRow)
            Assert.Equal(slot, PanelKeys.SlotFromVirtualKey(&H60 + digit, topRow))
            Assert.False(topRow)
        Next

        For Each key As Integer In {&H23, &H41}
            topRow = True
            Assert.Equal(-1, PanelKeys.SlotFromVirtualKey(key, topRow))
            Assert.False(topRow)
        Next
    End Sub

    <Fact>
    Public Sub Report_line_adds_the_details_hint_for_a_failed_item()
        Dim report As New BatchReport With {.Kind = BatchRunKind.Move}
        Assert.False(PanelReportLine.IsClickable(report))
        report.Results.Add(New BatchItemResult With {.State = BatchItemState.Done})
        Assert.Equal(report.SummaryLine(), PanelReportLine.Compose(report))
        Assert.True(PanelReportLine.IsClickable(report))

        report.Results.Add(New BatchItemResult With {.State = BatchItemState.Failed})
        Assert.EndsWith(Localization.T("нажмите, чтобы увидеть подробности"), PanelReportLine.Compose(report))
        Assert.True(PanelReportLine.IsClickable(report))
    End Sub

    <Fact>
    Public Sub BuildRequest_carries_collision_policy_unchanged()
        Dim place As ManagerPlace = ManagerPlace.ForDrive("D:\MOV", "D")
        Dim prefs As New ModernViewerPreferences With {.NameCollisionPolicy = "rename"}
        Using req As ManagerCommandRequest = ManagerCommandLauncher.BuildRequest(
            ManagerCommandKind.Copy, ManagerLocation.AtRoot(place), 3, Array.Empty(Of ManagerEntry)(),
            Nothing, Nothing, "D:\Out", "", prefs)
            Assert.Equal("rename", req.CollisionPolicy)
        End Using
    End Sub

    <Fact>
    Public Sub BuildRequest_carries_confirm_delete_unchanged()
        Dim place As ManagerPlace = ManagerPlace.ForDrive("D:\MOV", "D")
        Dim prefs As New ModernViewerPreferences With {.ConfirmDelete = "permanentOnly"}
        Using req As ManagerCommandRequest = ManagerCommandLauncher.BuildRequest(
            ManagerCommandKind.Delete, ManagerLocation.AtRoot(place), 4, Array.Empty(Of ManagerEntry)(),
            Nothing, Nothing, "", "", prefs)
            Assert.Equal("permanentOnly", req.ConfirmDelete)
        End Using
    End Sub

    <Fact>
    Public Sub BuildRequest_carries_delete_to_recycle_bin_unchanged()
        Dim place As ManagerPlace = ManagerPlace.ForDrive("D:\MOV", "D")
        Dim prefs As New ModernViewerPreferences With {.DeleteToRecycleBin = False}
        Using req As ManagerCommandRequest = ManagerCommandLauncher.BuildRequest(
            ManagerCommandKind.Delete, ManagerLocation.AtRoot(place), 5, Array.Empty(Of ManagerEntry)(),
            Nothing, Nothing, "", "", prefs)
            Assert.False(req.UseRecycleBin)
        End Using
    End Sub

    <Fact>
    Public Sub ContentMode_respects_override_descriptor_and_stored_preference()
        Dim descAll As ResourceDescriptor = Resource()
        descAll.AllFiles = True
        Dim descMedia As ResourceDescriptor = Resource()
        descMedia.AllFiles = False
        Dim remoteAll As ManagerPlace = ManagerPlace.ForResource(descAll)
        Dim remoteMedia As ManagerPlace = ManagerPlace.ForResource(descMedia)

        Assert.Equal(ManagerContentMode.Documents, ManagerViewState.ContentMode(ManagerContentMode.Documents, remoteAll, {descAll}, "media"))
        Assert.Equal(ManagerContentMode.All, ManagerViewState.ContentMode(Nothing, remoteAll, {descAll}, "media"))
        Assert.Equal(ManagerContentMode.Media, ManagerViewState.ContentMode(Nothing, remoteMedia, {descMedia}, "all"))
        Assert.Equal(ManagerContentMode.Documents, ManagerViewState.ContentMode(Nothing, Nothing, Array.Empty(Of ResourceDescriptor)(), "documents"))
        Assert.Equal(ManagerContentMode.All, ManagerViewState.ContentMode(Nothing, Nothing, Array.Empty(Of ResourceDescriptor)(), "all"))
        Assert.Equal(ManagerContentMode.Media, ManagerViewState.ContentMode(Nothing, Nothing, Array.Empty(Of ResourceDescriptor)(), "x"))
    End Sub

    <Fact>
    Public Sub ShowHidden_respects_override_descriptor_and_stored_preference()
        Dim desc As ResourceDescriptor = Resource()
        desc.ShowHiddenFiles = True
        Dim remote As ManagerPlace = ManagerPlace.ForResource(desc)

        Assert.False(ManagerViewState.ShowHidden(False, remote, {desc}, True))
        Assert.True(ManagerViewState.ShowHidden(Nothing, remote, {desc}, False))
        Assert.True(ManagerViewState.ShowHidden(Nothing, Nothing, Array.Empty(Of ResourceDescriptor)(), True))
        Assert.False(ManagerViewState.ShowHidden(Nothing, Nothing, Array.Empty(Of ResourceDescriptor)(), False))
    End Sub

    <Fact>
    Public Sub PanelListModel_loads_sorts_removes_and_lists_missing_metadata()
        Dim model As New PanelListModel(StringComparer.OrdinalIgnoreCase)
        Dim changedCount As Integer = 0
        AddHandler model.Changed, Sub() changedCount += 1

        Dim rowB As New PanelFileRow With {.Path = "D:\Pics\b.jpg", .SizeBytes = 200, .Modified = New DateTime(2026, 1, 2)}
        Dim rowA As New PanelFileRow With {.Path = "D:\Pics\a.jpg", .SizeBytes = -1}
        Dim rowC As New PanelFileRow With {.Path = "D:\Pics\c.jpg", .SizeBytes = -1}

        model.Load({rowB, rowA, rowC})
        model.SetSort(PanelSortColumn.Name, False)
        Assert.Equal(New String() {"a.jpg", "b.jpg", "c.jpg"}, model.Display.Select(Function(r) r.Name).ToArray())
        Assert.Same(rowB, model.Find("D:\PICS\B.JPG"))
        Assert.Single(model.MissingMetadata(1))

        Dim removed As Integer = model.RemovePaths({"d:\pics\b.jpg"})
        Assert.Equal(1, removed)
        Assert.Equal(2, model.Rows.Count)
        Assert.Equal(New String() {"a.jpg", "c.jpg"}, model.Display.Select(Function(r) r.Name).ToArray())
        Assert.Null(model.Find("D:\Pics\b.jpg"))
        Assert.True(changedCount >= 3)
    End Sub

    <Fact>
    Public Async Function PlaceFreeSpace_returns_nothing_for_remote_place() As Task
        Dim remote As ManagerPlace = ManagerPlace.ForResource(Resource())
        Dim freeBytes As Long? = Await PlaceFreeSpace.ReadAsync(remote, CancellationToken.None)
        Assert.False(freeBytes.HasValue)
    End Function
End Class
#End If
