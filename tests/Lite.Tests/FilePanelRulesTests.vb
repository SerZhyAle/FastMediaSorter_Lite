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
    Private NotInheritable Class SceneLanguage
        Implements IDisposable
        Private ReadOnly _previous As String
        Private Sub New(code As String)
            _previous = Localization.CurrentCode
            Localization.CurrentCode = code
        End Sub
        Friend Shared Function Apply(code As String) As IDisposable
            Return New SceneLanguage(code)
        End Function
        Public Sub Dispose() Implements IDisposable.Dispose
            Localization.CurrentCode = _previous
        End Sub
    End Class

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
    Public Sub Report_line_names_single_failed_file_before_manifest_and_keeps_count_for_multiple_failures()
        Using SceneLanguage.Apply("ru")
            Dim singleFailure As New BatchReport With {
                .Kind = BatchRunKind.Manager,
                .ManifestText = ManagerListingText.ManifestText(1, 0, 2576980377L)
            }
            singleFailure.Results.Add(New BatchItemResult With {
                .Path = "/DCIM/big_2400mb.mp4",
                .State = BatchItemState.Failed,
                .Detail = Localization.T("Нет связи с ресурсом")
            })

            Dim singleLine As String = PanelReportLine.Compose(singleFailure)
            Dim errorSegment As String = Localization.TF("ошибок: {0} ({1})", 1, "big_2400mb.mp4")
            Assert.Contains(errorSegment, singleLine)
            Assert.True(singleLine.IndexOf(errorSegment, StringComparison.Ordinal) <
                        singleLine.IndexOf(singleFailure.ManifestText, StringComparison.Ordinal))
            Assert.EndsWith(Localization.T("нажмите, чтобы увидеть подробности"), singleLine)

            Dim multiFailure As New BatchReport With {.Kind = BatchRunKind.Manager}
            multiFailure.Results.Add(New BatchItemResult With {.Path = "/DCIM/a.mp4", .State = BatchItemState.Failed})
            multiFailure.Results.Add(New BatchItemResult With {.Path = "/DCIM/b.mp4", .State = BatchItemState.Failed})
            Dim multiLine As String = PanelReportLine.Compose(multiFailure)
            Assert.Contains(Localization.TF("ошибок: {0}", 2), multiLine)
            Assert.DoesNotContain("a.mp4", multiLine)
        End Using
    End Sub

    <Fact>
    Public Sub FormatBatchProgress_includes_bytes_percent_and_speed_when_total_bytes_known()
        Using SceneLanguage.Apply("ru")
            Assert.Equal(Localization.TF("Файл {0} из {1}: {2}", 2, 5, "IMG_0002.jpg"),
                         PanelText.FormatBatchProgress(2, 5, "IMG_0002.jpg", 0L, 0L, 0.0))

            Dim active As String = PanelText.FormatBatchProgress(1, 1, "big_2400mb.mp4", 338690048L, 2576980377L, 16934502.0)
            Assert.Contains("big_2400mb.mp4", active)
            Assert.Contains("323.0 МБ / 2.4 ГБ (13%)", active)
            Assert.Contains("16.1 МБ/с", active)
        End Using

        Using SceneLanguage.Apply("en")
            Dim active As String = PanelText.FormatBatchProgress(1, 1, "big_2400mb.mp4", 338690048L, 2576980377L, 16934502.0)
            Assert.Contains("323.0 MB / 2.4 GB (13%)", active)
            Assert.Contains("16.1 MB/s", active)
        End Using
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

    <Fact>
    Public Sub Remote_status_text_names_resource_and_folder_and_never_contains_url_scheme()
        Dim phoneRoot As New ManagerPlace("res:phone", "SM-S731B", ResourceKind.Sftp, "/", "phone")
        Dim loc1 As New ManagerLocation(phoneRoot, "/LAB phone/tree-wide")
        Assert.Equal("SM-S731B / LAB phone / tree-wide", ManagerListingText.DisplayLocation(loc1.Place, loc1.DirectoryPath))
        Dim status1 As String = ManagerListingText.ReadingStatus(loc1)
        Assert.Contains("SM-S731B / LAB phone / tree-wide", status1, StringComparison.Ordinal)
        Assert.DoesNotContain("://", status1, StringComparison.Ordinal)

        Dim phoneSub As New ManagerPlace("res:phone2", "SM-S731B / LAB phone", ResourceKind.Sftp, "/LAB phone", "phone2")
        Dim loc2 As New ManagerLocation(phoneSub, "/LAB phone/tree-wide")
        Assert.Equal("SM-S731B / LAB phone / tree-wide", ManagerListingText.DisplayLocation(loc2.Place, loc2.DirectoryPath))
        Assert.DoesNotContain("://", ManagerListingText.ReadingStatus(loc2), StringComparison.Ordinal)

        Dim urlTitle As New ManagerPlace("res:phone3", "sftp://fms@192.168.1.196:2222/LAB%20phone", ResourceKind.Sftp, "/LAB phone", "phone3")
        Dim loc3 As New ManagerLocation(urlTitle, "sftp://fms@192.168.1.196:2222/LAB%20phone/tree-wide")
        Assert.DoesNotContain("://", ManagerListingText.ReadingStatus(loc3), StringComparison.Ordinal)
    End Sub

    <Fact>
    Public Sub Truncated_timeout_listing_reports_arrived_count_and_retry_hint()
        Dim place As New ManagerPlace("res:phone", "SM-S731B", ResourceKind.Sftp, "/", "phone")
        Dim entries As New List(Of ManagerEntry)()
        For i As Integer = 1 To 42
            Dim p As String = $"/f{i}.jpg"
            entries.Add(New ManagerEntry(ManagerEntry.IdOf(place, p), $"f{i}.jpg", p, False, False, False, False, 10, DateTime.MinValue, ""))
        Next
        Dim timedOut As New ManagerListingResult(1, ManagerIntent.Go, New ManagerLocation(place, "/"),
                                                 ManagerStatusKind.Truncated, entries,
                                                 New ResourceFailure(ResourceFailureKind.Timeout))
        Assert.Equal(Localization.TF("Сервер перестал отвечать - показано {0} элементов (F5 - повторить)", 42),
                     ManagerListingText.Describe(timedOut))
    End Sub

    <Fact>
    Public Sub Preparing_files_status_shows_reading_and_found_count()
        Assert.Equal(Localization.T("Чтение списка файлов.."), ManagerListingText.PreparingFilesStatus(0))
        Assert.Equal(Localization.TF("Чтение списка файлов: найдено {0}..", 37), ManagerListingText.PreparingFilesStatus(37))
    End Sub

    <Fact>
    Public Sub Manifest_text_formats_sizes_in_megabytes_and_gigabytes_never_raw_bytes()
        Using SceneLanguage.Apply("ru")
            Dim mbText As String = ManagerListingText.ManifestText(19, 10, 629421146L)
            Assert.Contains("600.3 МБ", mbText, StringComparison.Ordinal)
            Assert.DoesNotContain("629421146", mbText, StringComparison.Ordinal)
            Assert.DoesNotContain("байт", mbText, StringComparison.Ordinal)

            Dim gbText As String = ManagerListingText.ManifestText(1, 0, 2576980377L)
            Assert.Contains("2.4 ГБ", gbText, StringComparison.Ordinal)

            Dim unknownText As String = ManagerListingText.ManifestText(2, 0, -1L, unknownBytes:=True)
            Assert.Contains(Localization.T("Объём передачи неизвестен"), unknownText, StringComparison.Ordinal)
        End Using
    End Sub

    <Fact>
    Public Sub Verifying_files_status_and_waiting_batch_progress_describe_current_work()
        Using SceneLanguage.Apply("ru")
            Assert.Equal(Localization.T("Проверка файлов.."), ManagerListingText.VerifyingFilesStatus(0, 19))
            Assert.Equal(Localization.TF("Проверка файлов: {0} из {1}..", 7, 19), ManagerListingText.VerifyingFilesStatus(7, 19))

            Dim waiting As String = PanelText.FormatBatchProgress(1, 19, "video.mp4", 21000000L, 629421146L, 500000.0, waitingForConnection:=True)
            Assert.Contains("video.mp4", waiting, StringComparison.Ordinal)
            Assert.Contains("20.0 МБ / 600.3 МБ", waiting, StringComparison.Ordinal)
            Assert.Contains(Localization.T("Ожидание связи.."), waiting, StringComparison.Ordinal)
            Assert.DoesNotContain("/с", waiting, StringComparison.Ordinal)
            Assert.DoesNotContain("/s", waiting, StringComparison.Ordinal)
        End Using
    End Sub

    <Fact>
    Public Sub KindName_labels_pdf_distinctly_while_keeping_book_classification_and_other_labels()
        Assert.Equal(MediaKind.Book, MediaKindClassifier.KindOf(".pdf"))

        Dim pdfRow As New PanelFileRow With {.Path = "D:\docs\sample_doc.pdf", .Kind = MediaKind.Book}
        Dim remotePdfRow As New PanelFileRow With {.DisplayName = "sample_doc.PDF", .Path = "", .Kind = MediaKind.Book}
        Dim epubRow As New PanelFileRow With {.Path = "D:\docs\sample_book.epub", .Kind = MediaKind.Book}
        Dim cbzRow As New PanelFileRow With {.Path = "D:\docs\sample_comic.cbz", .Kind = MediaKind.Book}
        Dim txtRow As New PanelFileRow With {.Path = "D:\docs\alpha_note.txt", .Kind = MediaKind.Document}
        Dim dirRow As New PanelFileRow With {.Path = "D:\docs\folder.pdf", .IsDirectory = True, .Kind = MediaKind.Book}

        Using SceneLanguage.Apply("ru")
            Assert.Equal("PDF", PanelText.KindName(pdfRow))
            Assert.Equal("PDF", PanelText.KindName(remotePdfRow))
            Assert.Equal("Книга", PanelText.KindName(epubRow))
            Assert.Equal("Книга", PanelText.KindName(cbzRow))
            Assert.Equal("Документ", PanelText.KindName(txtRow))
            Assert.Equal("Папка", PanelText.KindName(dirRow))
            Assert.Equal("Книга", PanelText.KindName(MediaKind.Book))
        End Using

        Using SceneLanguage.Apply("en")
            Assert.Equal("PDF", PanelText.KindName(pdfRow))
            Assert.Equal("Book", PanelText.KindName(epubRow))
            Assert.Equal("Document", PanelText.KindName(txtRow))
        End Using
    End Sub

    <Fact>
    Public Sub FormatSize_uses_invariant_dot_and_KB_units_across_cultures()
        Dim previousCulture = System.Globalization.CultureInfo.CurrentCulture
        Try
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("ru-RU")
            Using SceneLanguage.Apply("en")
                Assert.Equal("", PanelText.FormatSize(-1L))
                Assert.Equal("0 B", PanelText.FormatSize(0L))
                Assert.Equal("512 B", PanelText.FormatSize(512L))
                Assert.Equal("1.0 KB", PanelText.FormatSize(1024L))
                Assert.Equal("8.5 KB", PanelText.FormatSize(8704L))
                Assert.Equal("1.0 MB", PanelText.FormatSize(1024L * 1024L))
                Assert.Equal("1.0 GB", PanelText.FormatSize(1024L * 1024L * 1024L))
                Assert.Equal("1.0 TB", PanelText.FormatSize(1024L * 1024L * 1024L * 1024L))
                Assert.Equal("1.0 MB/s", PanelText.FormatSpeed(1024.0 * 1024.0))
            End Using

            Using SceneLanguage.Apply("ru")
                Assert.Equal("", PanelText.FormatSize(-1L))
                Assert.Equal("0 Б", PanelText.FormatSize(0L))
                Assert.Equal("512 Б", PanelText.FormatSize(512L))
                Assert.Equal("1.0 КБ", PanelText.FormatSize(1024L))
                Assert.Equal("8.5 КБ", PanelText.FormatSize(8704L))
                Assert.Equal("1.0 МБ", PanelText.FormatSize(1024L * 1024L))
                Assert.Equal("1.0 ГБ", PanelText.FormatSize(1024L * 1024L * 1024L))
                Assert.Equal("1.0 ТБ", PanelText.FormatSize(1024L * 1024L * 1024L * 1024L))
                Assert.Equal("1.0 МБ/с", PanelText.FormatSpeed(1024.0 * 1024.0))
            End Using

            Using SceneLanguage.Apply("fr")
                Assert.Equal("512 o", PanelText.FormatSize(512L))
                Assert.Equal("1.0 Ko", PanelText.FormatSize(1024L))
                Assert.Equal("1.0 Mo", PanelText.FormatSize(1024L * 1024L))
                Assert.Equal("1.0 Go", PanelText.FormatSize(1024L * 1024L * 1024L))
                Assert.Equal("1.0 To", PanelText.FormatSize(1024L * 1024L * 1024L * 1024L))
                Assert.Equal("1.0 Mo/s", PanelText.FormatSpeed(1024.0 * 1024.0))
            End Using
        Finally
            System.Globalization.CultureInfo.CurrentCulture = previousCulture
        End Try
    End Sub

    <Fact>
    Public Sub FormatCurrentFileStatus_keeps_ltr_plain_and_separates_rtl_size_from_prefix()
        Dim samplePath As String = "C:\Users\sza\sample.png"
        Dim lre As String = ChrW(&H202A)
        Dim pdf As String = ChrW(&H202C)
        Dim rlm As String = ChrW(&H200F)

        Using SceneLanguage.Apply("en")
            Dim enText As String = PanelText.FormatCurrentFileStatus(samplePath, "261225 14:21", "320", "240", "3.4 KB")
            Assert.Equal("C:\Users\sza\sample.png (261225 14:21) (320x240) 3.4 KB", enText)
            Assert.DoesNotContain(lre, enText, StringComparison.Ordinal)
            Assert.DoesNotContain(pdf, enText, StringComparison.Ordinal)
            Assert.DoesNotContain(rlm, enText, StringComparison.Ordinal)
        End Using

        Using SceneLanguage.Apply("ru")
            Dim ruText As String = PanelText.FormatCurrentFileStatus(samplePath, "261225 14:21", "320", "240", "3.4 КБ")
            Assert.Equal("C:\Users\sza\sample.png (261225 14:21) (320x240) 3.4 КБ", ruText)
            Assert.DoesNotContain(lre, ruText, StringComparison.Ordinal)
            Assert.DoesNotContain(pdf, ruText, StringComparison.Ordinal)
            Assert.DoesNotContain(rlm, ruText, StringComparison.Ordinal)
        End Using

        Using SceneLanguage.Apply("ar")
            Dim arSize As String = PanelText.FormatSize(3482L)
            Assert.Equal("3.4 كيلوبايت", arSize)

            Dim arText As String = PanelText.FormatCurrentFileStatus(samplePath, "261225 14:21", "320", "240", arSize)
            Assert.Equal(lre & "C:\Users\sza\sample.png (261225 14:21) (320x240)" & pdf & " " & rlm & "3.4 كيلوبايت", arText)
            For Each isolate As Char In New Char() {ChrW(&H2066), ChrW(&H2067), ChrW(&H2068), ChrW(&H2069)}
                Assert.DoesNotContain(isolate.ToString(), arText, StringComparison.Ordinal)
            Next
            Assert.Equal("C:\Users\sza\sample.png (261225 14:21) (320x240) 3.4 كيلوبايت",
                         Localization.PlainValue(arText).Replace(rlm, ""))

            Assert.Equal(lre & "C:\Users\sza\sample.png (261225 14:21) (320x240)" & pdf,
                         PanelText.FormatCurrentFileStatus(samplePath, "261225 14:21", "320", "240", Nothing))
            Assert.Equal(lre & samplePath & pdf & " " & rlm & "3.4 كيلوبايت",
                         PanelText.FormatCurrentFileStatus(samplePath, Nothing, Nothing, Nothing, arSize))
            Assert.Equal(arSize,
                         PanelText.FormatCurrentFileStatus("", Nothing, Nothing, Nothing, arSize))

            Dim arFolderPath As String = "C:\Users\مجلد\صورة.png"
            Assert.Equal(lre & arFolderPath & " (261225 14:21) (320x240)" & pdf & " " & rlm & "3.4 كيلوبايت",
                         PanelText.FormatCurrentFileStatus(arFolderPath, "261225 14:21", "320", "240", arSize))

            Dim uncPath As String = "\\server\share\sample.png"
            Assert.Equal(lre & uncPath & " (261225 14:21) (320x240)" & pdf & " " & rlm & "3.4 كيلوبايت",
                         PanelText.FormatCurrentFileStatus(uncPath, "261225 14:21", "320", "240", arSize))
        End Using

        Using SceneLanguage.Apply("ur")
            Dim urSize As String = PanelText.FormatSize(3482L)
            Assert.Equal("3.4 KB", urSize)
            Dim urText As String = PanelText.FormatCurrentFileStatus(samplePath, "261225 14:21", "320", "240", urSize)
            Assert.Equal(lre & "C:\Users\sza\sample.png (261225 14:21) (320x240)" & pdf & " " & rlm & "3.4 KB", urText)
        End Using
    End Sub
End Class
#End If
