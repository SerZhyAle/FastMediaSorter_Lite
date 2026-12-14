#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks

' Background folder resolution on external single-file launches and bounded multi-position
' neighbor preloading (FMSWIN-0791). Modern-only.
'
' External single-file launches open as a one-file list so the first picture/video appears at
' once. Once the window is shown and the current file is on screen, StartBackgroundFolderResolve
' enumerates, filters, and sorts the folder on a BelowNormal pool task, locates the shown file,
' and installs the sorted list (updating the counter and arming the watcher) without blocking
' the UI. If the user flips before resolution finishes, EnsureFolderList adopts the in-flight
' enumeration task rather than starting a second scan.
'
' Once the folder list is loaded, StartBackgroundBufferPreload feeds BackgroundPreloadRunner with
' neighboring image paths in alternating travel-direction priority (+1, -1, +2, -2, ...). The
' cache capacity and pixel-byte ceiling are bounded automatically, high memory pressure stops
' preloading early, and foreground decodes pause the background loop.
Partial Public Class Main_Form

    Private NotInheritable Class BackgroundFolderResolveResult
        Public Folder As String = ""
        Public SortLabel As String = ""
        Public IsArrayActive As Boolean
        Public FilesArray As String()
        Public FilesList As List(Of String)
        Public FileMeta As Dictionary(Of String, FileMetaInfo)
        Public SortKind As LiveSortKind = LiveSortKind.Unordered
        Public SortFacts As Dictionary(Of String, LiveFileFact)
        Public AnchorIndex As Integer = -1
        Public IsEmptyFolder As Boolean
        Public IsCancelled As Boolean
        Public Failure As Exception
    End Class

    Private background_Preload_Window_Shown As Boolean = False
    Private background_Preload_Deferred As Boolean = False
    Private foreground_Decode_Active As Integer = 0
    Private background_Preload_Runner As BackgroundPreloadRunner(Of MediaEntry)

    Private ReadOnly bg_Folder_Resolve_Requests As New OpenRequestSequence()
    Private bg_Folder_Resolve_Cts As CancellationTokenSource
    Private bg_Folder_Resolve_Folder As String = ""
    Private bg_Folder_Resolve_RawTask As Task(Of FolderScanResult)

    Private Function IsBackgroundPreloadEnabled() As Boolean
        If Is_No_Background_Tasks Then Return False
        Return modern_Preferences Is Nothing OrElse modern_Preferences.BackgroundPreload
    End Function

    Private Function BackgroundPreloadBufferSize() As Integer
        If modern_Preferences Is Nothing Then Return BackgroundPreloadPlan.DefaultBufferSize
        Return Math.Min(ModernViewerPreferences.BackgroundPreloadBufferSizeMax,
                        Math.Max(ModernViewerPreferences.BackgroundPreloadBufferSizeMin,
                                 modern_Preferences.BackgroundPreloadBufferSize))
    End Function

    ''' <summary>
    ''' External single-file opens in a plain folder resolve the full folder list via
    ''' <see cref="StartBackgroundFolderResolve"/>, so BgWorker does not need a duplicate count scan.
    ''' </summary>
    Private Function ShouldSuppressBgWorkerFolderCount() As Boolean
        Return IsBackgroundPreloadEnabled() AndAlso was_External_Input_Previously AndAlso CanScanInBackground()
    End Function

    ''' <summary>
    ''' Plain local/UNC image neighbors are handled by <see cref="background_Preload_Runner"/> into
    ''' <see cref="media_Cache"/>; archives, remote resources, and .fd-sec containers keep BgWorker's
    ''' single-neighbor path. When BackgroundPreload is disabled, suppress BgWorker neighbor decode too.
    ''' </summary>
    Private Function ShouldDeferNextDecodeToPreloadBuffer(nextPath As String) As Boolean
        If Not IsBackgroundPreloadEnabled() Then Return True
        If String.IsNullOrEmpty(nextPath) Then Return True
        If archive_Session IsNot Nothing OrElse ActiveResourceSession() IsNot Nothing Then Return False
        If IsSecureContainerExtension(NavigationRules.ExtensionKey(nextPath)) Then Return False
        Return True
    End Function

    ''' <summary>Updates <see cref="media_Cache"/> capacity and RAM ceiling from the current preferences.</summary>
    Private Sub ApplyMediaCacheLimits()
        Dim enabled As Boolean = IsBackgroundPreloadEnabled()
        Dim bufferSize As Integer = BackgroundPreloadBufferSize()
        Dim capacity As Integer = BackgroundPreloadPlan.ComputeCacheCapacity(enabled, bufferSize)
        Dim availableRam As Long = 0L
        Try
            availableRam = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes
        Catch
        End Try
        Dim budgetBytes As Long = BackgroundPreloadPlan.ComputeMemoryBudgetBytes(bufferSize, availableRam)
        media_Cache.Configure(capacity, budgetBytes)
    End Sub

    Private Shared Function IsSystemMemoryPressureHigh() As Boolean
        Try
            Dim info As GCMemoryInfo = GC.GetGCMemoryInfo()
            Return BackgroundPreloadPlan.IsMemoryPressureHigh(info.MemoryLoadBytes, info.HighMemoryLoadThresholdBytes)
        Catch
            Return False
        End Try
    End Function

    ''' <summary>Called once from Main_Form_Shown after the first window paint.</summary>
    Private Sub ResumeDeferredBackgroundPreload()
        background_Preload_Window_Shown = True
        If background_Preload_Deferred Then
            background_Preload_Deferred = False
            ScheduleBackgroundPreload()
        End If
    End Sub

    ''' <summary>
    ''' Schedules either background folder resolution (for an external single-file launch) or
    ''' multi-position neighbor preloading (once the folder list is loaded).
    ''' </summary>
    Private Sub ScheduleBackgroundPreload()
        If IsDisposed OrElse is_Form_Closed Then Return
        If Not IsBackgroundPreloadEnabled() Then
            CancelBackgroundPreload()
            Return
        End If
        If Not background_Preload_Window_Shown Then
            background_Preload_Deferred = True
            Return
        End If
        If total_File_Count <= 0 OrElse String.IsNullOrEmpty(Current_Folder_Path) Then
            CancelBackgroundBufferPreload()
            Return
        End If

        If was_External_Input_Previously AndAlso CanScanInBackground() Then
            StartBackgroundFolderResolve()
        ElseIf Not was_External_Input_Previously AndAlso IsFolderListLoaded() Then
            StartBackgroundBufferPreload()
        End If
    End Sub

    ' -------------------------------------------------- background folder resolution ----

    Private Sub StartBackgroundFolderResolve()
        Dim folder As String = Current_Folder_Path
        If String.IsNullOrEmpty(folder) Then Return
        If bg_Folder_Resolve_RawTask IsNot Nothing AndAlso
           Not bg_Folder_Resolve_RawTask.IsCompleted AndAlso
           String.Equals(bg_Folder_Resolve_Folder, folder, StringComparison.OrdinalIgnoreCase) Then
            Return
        End If

        CancelBackgroundFolderResolve()

        Dim ticket As Integer = bg_Folder_Resolve_Requests.Accept()
        Dim cts As New CancellationTokenSource()
        bg_Folder_Resolve_Cts = cts
        bg_Folder_Resolve_Folder = folder

        Dim anchorFile As String = Current_File_Name
        Dim sortLabel As String = If(cmbox_Sort.SelectedItem?.ToString(), "")
        Dim nameComparer As StringComparer = FolderLiveList.NameSortComparer()
        Dim supported As New HashSet(Of String)(all_Supported_Extensions, StringComparer.OrdinalIgnoreCase)
        Dim listGen As Integer = file_List_Generation
        Dim maxListLimit As Integer = max_Number_Of_Files_For_List
        Dim factsCap As Integer = folder_Watch_Facts_Cap

        Dim rawTask As Task(Of FolderScanResult) =
            Task.Run(Function() ListFolderInBackgroundLowPriority(folder, cts.Token))
        bg_Folder_Resolve_RawTask = rawTask

        FinishBackgroundFolderResolveAsync(rawTask, cts, ticket, folder, anchorFile, sortLabel,
                                           nameComparer, supported, listGen, maxListLimit, factsCap)
    End Sub

    Private Function ListFolderInBackgroundLowPriority(folder As String, token As CancellationToken) As FolderScanResult
        Dim previous As ThreadPriority = Thread.CurrentThread.Priority
        Try
            Try
                Thread.CurrentThread.Priority = ThreadPriority.BelowNormal
            Catch
            End Try
            Return ListFolderInBackground(folder, token)
        Finally
            Try
                Thread.CurrentThread.Priority = previous
            Catch
            End Try
        End Try
    End Function

    Private Async Sub FinishBackgroundFolderResolveAsync(rawTask As Task(Of FolderScanResult),
                                                          cts As CancellationTokenSource,
                                                          ticket As Integer,
                                                          folder As String,
                                                          anchorFile As String,
                                                          sortLabel As String,
                                                          nameComparer As StringComparer,
                                                          supported As HashSet(Of String),
                                                          listGen As Integer,
                                                          maxListLimit As Integer,
                                                          factsCap As Integer)
        Dim resolved As BackgroundFolderResolveResult = Nothing
        Try
            Dim raw As FolderScanResult = Await rawTask
            If bg_Folder_Resolve_Requests.IsCurrent(ticket) AndAlso raw IsNot Nothing AndAlso
               Not raw.IsCancelled AndAlso raw.Failure Is Nothing AndAlso raw.Listing IsNot Nothing Then
                resolved = Await Task.Run(Function() BuildResolvedFolderResult(
                    folder, anchorFile, sortLabel, nameComparer, supported, maxListLimit, factsCap,
                    raw.Listing, cts.Token))
            ElseIf raw IsNot Nothing Then
                resolved = New BackgroundFolderResolveResult With {
                    .Folder = folder,
                    .IsCancelled = raw.IsCancelled,
                    .Failure = raw.Failure
                }
            End If
        Catch ex As OperationCanceledException
            resolved = New BackgroundFolderResolveResult With {.Folder = folder, .IsCancelled = True}
        Catch ex As Exception
            AppFileLogger.LogException("Background folder resolve failed: " & folder, ex)
            resolved = New BackgroundFolderResolveResult With {.Folder = folder, .Failure = ex}
        End Try

        If Not bg_Folder_Resolve_Requests.IsCurrent(ticket) Then Return

        bg_Folder_Resolve_RawTask = Nothing
        bg_Folder_Resolve_Cts = Nothing
        bg_Folder_Resolve_Folder = ""
        Try
            cts.Dispose()
        Catch
        End Try

        If resolved Is Nothing OrElse resolved.IsCancelled OrElse resolved.Failure IsNot Nothing Then Return
        If IsDisposed OrElse is_Form_Closed Then Return
        If Not IsBackgroundPreloadEnabled() Then Return
        If Not was_External_Input_Previously Then Return
        If listGen <> file_List_Generation Then Return
        If Not String.Equals(Current_Folder_Path, folder, StringComparison.OrdinalIgnoreCase) Then Return
        If Not String.Equals(If(cmbox_Sort.SelectedItem?.ToString(), ""), sortLabel, StringComparison.Ordinal) Then Return
        If IsFolderScanRunning() OrElse BatchBusy() Then Return
        If file_Op_Queue IsNot Nothing AndAlso file_Op_Queue.PendingCount > 0 Then Return

        Try
            If resolved.IsEmptyFolder Then
                ' Keep the externally opened one-file list intact if navigation filter excluded it.
                was_External_Input_Previously = False
                folder_List_Loaded_For = folder
                Return
            End If

            If resolved.IsArrayActive Then
                files_Array = resolved.FilesArray
                files_List = Nothing
                is_Files_Array_Active = True
                total_File_Count = files_Array.Length
            Else
                files_List = resolved.FilesList
                files_Array = Nothing
                is_Files_Array_Active = False
                total_File_Count = files_List.Count
            End If

            file_Meta = resolved.FileMeta
            pending_Sort_Kind = resolved.SortKind
            pending_Sort_Facts = resolved.SortFacts
            current_File_Index = Math.Max(0, Math.Min(resolved.AnchorIndex, total_File_Count - 1))
            ClearExternalInputState()
            MarkFolderListLoaded()

            lbl_File_Number.Text = Localization.TF("{0} из {1}", current_File_Index + 1, total_File_Count)
            If Is_Show_Info_Overlay Then
                Dim box As PictureBox = If(is_PictureBox2_Visible, Picture_Box_2,
                                           If(is_PictureBox1_Visible, Picture_Box_1, Nothing))
                box?.Invalidate()
            End If

            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1120: background folder resolved (" &
                            total_File_Count.ToString() & " files, index=" & current_File_Index.ToString() & ")")
            StartBackgroundBufferPreload()
        Catch ex As Exception
            AppFileLogger.LogException("Applying background folder resolve: " & folder, ex)
        End Try
    End Sub

    Private Shared Function BuildResolvedFolderResult(folder As String,
                                                      anchorFile As String,
                                                      sortLabel As String,
                                                      nameComparer As StringComparer,
                                                      supported As HashSet(Of String),
                                                      maxListLimit As Integer,
                                                      factsCap As Integer,
                                                      listed As IReadOnlyList(Of ResourceEntry),
                                                      ct As CancellationToken) As BackgroundFolderResolveResult
        Dim previous As ThreadPriority = Thread.CurrentThread.Priority
        Try
            Try
                Thread.CurrentThread.Priority = ThreadPriority.BelowNormal
            Catch
            End Try

            Dim rows As New List(Of FileEntry)(listed.Count)
            For i As Integer = 0 To listed.Count - 1
                If (i And 255) = 0 Then ct.ThrowIfCancellationRequested()
                Dim entry As ResourceEntry = listed(i)
                If entry.IsDirectory OrElse Not MediaBrowsing.IsEligible(entry.Name, supported) Then Continue For
                rows.Add(New FileEntry With {
                    .FilePath = entry.LocalPath,
                    .FileSize = entry.Length,
                    .FileName = entry.Name,
                    .FileDate = entry.LastWriteUtc.ToLocalTime()
                })
            Next

            ct.ThrowIfCancellationRequested()
            If rows.Count = 0 Then
                Return New BackgroundFolderResolveResult With {.Folder = folder, .IsEmptyFolder = True}
            End If

            Dim meta As New Dictionary(Of String, FileMetaInfo)(rows.Count, StringComparer.OrdinalIgnoreCase)
            For i As Integer = 0 To rows.Count - 1
                If (i And 255) = 0 Then ct.ThrowIfCancellationRequested()
                Dim row As FileEntry = rows(i)
                If row.FilePath IsNot Nothing Then
                    meta(row.FilePath) = New FileMetaInfo With {.SizeBytes = row.FileSize, .Modified = row.FileDate}
                End If
            Next

            Dim ordered As IEnumerable(Of FileEntry)
            Select Case sortLabel
                Case "abc"
                    ordered = rows.OrderBy(Function(f) f.FileName, nameComparer)
                Case "xyz"
                    ordered = rows.OrderByDescending(Function(f) f.FileName, nameComparer)
                Case "rnd"
                    ordered = rows.OrderBy(Function(f) Guid.NewGuid())
                Case ">size"
                    ordered = rows.OrderByDescending(Function(f) f.FileSize)
                Case "<size"
                    ordered = rows.OrderBy(Function(f) f.FileSize)
                Case ">time"
                    ordered = rows.OrderByDescending(Function(f) f.FileDate)
                Case "<time"
                    ordered = rows.OrderBy(Function(f) f.FileDate)
                Case "<0123"
                    ordered = rows.OrderBy(Function(f) f.FileName, New NaturalFilenameComparer())
                Case ">3210"
                    ordered = rows.OrderByDescending(Function(f) f.FileName, New NaturalFilenameComparer())
                Case Else
                    ordered = rows.OrderBy(Function(f) f.FilePath)
            End Select

            Dim sortedPaths As New List(Of String)(rows.Count)
            Dim stepCount As Integer = 0
            For Each entry As FileEntry In ordered
                If (stepCount And 255) = 0 Then ct.ThrowIfCancellationRequested()
                sortedPaths.Add(entry.FilePath)
                stepCount += 1
            Next

            Dim sortKind As LiveSortKind = FolderLiveList.SortKindOf(sortLabel)
            Dim sortFacts As Dictionary(Of String, LiveFileFact) = Nothing
            If FolderLiveList.NeedsMetadata(sortKind) AndAlso rows.Count <= factsCap Then
                sortFacts = New Dictionary(Of String, LiveFileFact)(rows.Count, StringComparer.OrdinalIgnoreCase)
                For i As Integer = 0 To rows.Count - 1
                    If (i And 255) = 0 Then ct.ThrowIfCancellationRequested()
                    Dim entry As FileEntry = rows(i)
                    sortFacts(entry.FilePath) = New LiveFileFact(entry.FilePath, entry.FileSize, entry.FileDate)
                Next
            End If

            Dim anchorIndex As Integer = BackgroundPreloadPlan.FindAnchorIndex(sortedPaths, anchorFile)
            If anchorIndex < 0 AndAlso Not String.IsNullOrEmpty(anchorFile) Then
                sortedPaths.Insert(0, anchorFile)
                anchorIndex = 0
            ElseIf anchorIndex < 0 Then
                anchorIndex = 0
            End If

            Dim overLimit As Boolean = sortedPaths.Count >= maxListLimit
            Return New BackgroundFolderResolveResult With {
                .Folder = folder,
                .SortLabel = sortLabel,
                .IsArrayActive = overLimit,
                .FilesArray = If(overLimit, sortedPaths.ToArray(), Nothing),
                .FilesList = If(overLimit, Nothing, sortedPaths),
                .FileMeta = meta,
                .SortKind = sortKind,
                .SortFacts = sortFacts,
                .AnchorIndex = anchorIndex
            }
        Finally
            Try
                Thread.CurrentThread.Priority = previous
            Catch
            End Try
        End Try
    End Function

    ''' <summary>
    ''' Hands the in-flight background enumeration task to <see cref="EnsureFolderList"/> if the user
    ''' navigates before background folder resolution finishes, avoiding a second directory walk.
    ''' </summary>
    Private Function TryAdoptBackgroundFolderResolve(folder As String,
                                                   ByRef adoptedTask As Task(Of FolderScanResult),
                                                   ByRef adoptedCts As CancellationTokenSource) As Boolean
        adoptedTask = Nothing
        adoptedCts = Nothing
        If String.IsNullOrEmpty(folder) OrElse bg_Folder_Resolve_RawTask Is Nothing OrElse bg_Folder_Resolve_Cts Is Nothing Then
            Return False
        End If
        If Not String.Equals(bg_Folder_Resolve_Folder, folder, StringComparison.OrdinalIgnoreCase) Then Return False
        If bg_Folder_Resolve_Cts.IsCancellationRequested Then Return False

        bg_Folder_Resolve_Requests.Invalidate()
        adoptedTask = bg_Folder_Resolve_RawTask
        adoptedCts = bg_Folder_Resolve_Cts
        bg_Folder_Resolve_RawTask = Nothing
        bg_Folder_Resolve_Cts = Nothing
        bg_Folder_Resolve_Folder = ""
        Return True
    End Function

    Private Sub CancelBackgroundFolderResolve()
        bg_Folder_Resolve_Requests.Invalidate()
        bg_Folder_Resolve_RawTask = Nothing
        bg_Folder_Resolve_Folder = ""
        Dim cts As CancellationTokenSource = bg_Folder_Resolve_Cts
        bg_Folder_Resolve_Cts = Nothing
        If cts IsNot Nothing Then
            Try
                cts.Cancel()
            Catch
            End Try
            Try
                cts.Dispose()
            Catch
            End Try
        End If
    End Sub

    ' -------------------------------------------------- multi-position buffer preload ----

    Private Sub StartBackgroundBufferPreload()
        If IsDisposed OrElse is_Form_Closed Then Return
        If Not IsBackgroundPreloadEnabled() Then
            CancelBackgroundBufferPreload()
            Return
        End If
        If archive_Session IsNot Nothing OrElse ActiveResourceSession() IsNot Nothing Then
            CancelBackgroundBufferPreload()
            Return
        End If

        ApplyMediaCacheLimits()
        If total_File_Count <= 1 OrElse is_Slide_Show_Random_Mode Then
            CancelBackgroundBufferPreload()
            Return
        End If

        Dim indices As List(Of Integer) = BackgroundPreloadPlan.BuildTargetIndices(
            current_File_Index, total_File_Count, BackgroundPreloadBufferSize(),
            is_Nav_Backwards, is_Slide_Show_Random_Mode)
        If indices.Count = 0 Then
            CancelBackgroundBufferPreload()
            Return
        End If

        Dim protectedPaths As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        If Not String.IsNullOrEmpty(Current_File_Name) Then protectedPaths.Add(Current_File_Name)

        Dim targets As New List(Of String)(indices.Count)
        For Each idx As Integer In indices
            If idx < 0 OrElse idx >= total_File_Count Then Continue For
            Dim p As String = If(is_Files_Array_Active, files_Array(idx), files_List(idx))
            If String.IsNullOrEmpty(p) Then Continue For
            protectedPaths.Add(p)
            Dim ext As String = NavigationRules.ExtensionKey(p)
            If IsSecureContainerExtension(ext) Then Continue For
            If Not SortableContentKinds.CanDecodeImage(p, Image_File_Extensions) Then Continue For
            If IsPathLoadedInPictureBox(p) Then Continue For
            If media_Cache.ContainsPath(p) Then Continue For
            targets.Add(p)
        Next

        If targets.Count = 0 Then
            CancelBackgroundBufferPreload()
            Return
        End If

        EnsureBackgroundPreloadRunner()
        background_Preload_Runner.Submit(New BackgroundPreloadJob With {
            .Generation = media_Generation,
            .ListGeneration = file_List_Generation,
            .ExifAutoRotate = Is_Exif_AutoRotate,
            .TargetPaths = targets,
            .ProtectedPaths = protectedPaths
        })
    End Sub

    Private Sub EnsureBackgroundPreloadRunner()
        If background_Preload_Runner IsNot Nothing Then Return
        background_Preload_Runner = New BackgroundPreloadRunner(Of MediaEntry)(
            decodeItem:=AddressOf DecodePreloadItem,
            deliverItem:=AddressOf DeliverPreloadItem,
            disposeItem:=Sub(entry) entry?.Dispose(),
            isAlreadyCached:=Nothing,
            isForegroundBusy:=Function() Threading.Volatile.Read(foreground_Decode_Active) > 0,
            isMemoryPressureHigh:=AddressOf IsSystemMemoryPressureHigh,
            paceDelayMs:=BackgroundPreloadPlan.PaceDelayMs,
            foregroundYieldMs:=BackgroundPreloadPlan.ForegroundYieldSliceMs,
            logException:=AddressOf AppFileLogger.LogException)
    End Sub

    Private Function DecodePreloadItem(filePath As String, job As BackgroundPreloadJob,
                                       ct As CancellationToken) As MediaEntry
        If ct.IsCancellationRequested OrElse Is_No_Background_Tasks Then Return Nothing
        Dim info As FileInfo
        Try
            info = New FileInfo(filePath)
            If Not info.Exists OrElse info.Length <= 0 Then Return Nothing
        Catch
            Return Nothing
        End Try

        ' Stamp taken before decode (invariant of 014 U-01): a rewrite during decode misses later.
        Dim writeTimeUtc As DateTime = info.LastWriteTimeUtc
        Dim length As Long = info.Length

        Dim failure As PathFailureKind = PathFailureKind.Content
        Dim loaded As Tuple(Of Image, IO.MemoryStream) = LoadImageStaged(filePath, failure, ImageLoadStage.Staged)
        If loaded Is Nothing OrElse loaded.Item1 Is Nothing Then
            loaded?.Item1?.Dispose()
            loaded?.Item2?.Dispose()
            Return Nothing
        End If

        If ct.IsCancellationRequested OrElse Is_No_Background_Tasks Then
            loaded.Item1.Dispose()
            loaded.Item2?.Dispose()
            Return Nothing
        End If

        ' Animated pictures and first-frame stand-ins are never stored in MediaCache.
        If AnimationStaging.InfoOf(loaded.Item1) IsNot Nothing OrElse MediaCache.IsAnimatedFormat(loaded.Item1) Then
            loaded.Item1.Dispose()
            loaded.Item2?.Dispose()
            Return Nothing
        End If

        Return New MediaEntry With {
            .Path = filePath,
            .WriteTimeUtc = writeTimeUtc,
            .Length = length,
            .ExifAutoRotate = job.ExifAutoRotate,
            .Picture = loaded.Item1,
            .Data = loaded.Item2
        }
    End Function

    Private Function DeliverPreloadItem(job As BackgroundPreloadJob, path As String,
                                        entry As MediaEntry, ct As CancellationToken) As BackgroundPreloadDeliveryOutcome
        If entry Is Nothing Then Return BackgroundPreloadDeliveryOutcome.Dropped
        If ct.IsCancellationRequested OrElse IsDisposed OrElse is_Form_Closed OrElse Not IsHandleCreated Then
            entry.Dispose()
            Return BackgroundPreloadDeliveryOutcome.Dropped
        End If

        Dim delivery As New OneShotDelivery(Of MediaEntry)(entry)
        Dim outcome As BackgroundPreloadDeliveryOutcome = BackgroundPreloadDeliveryOutcome.Dropped
        Using ack As New ManualResetEventSlim(False)
            Try
                BeginInvoke(New Action(
                    Sub()
                        Try
                            Dim claimed As MediaEntry = delivery.TryClaim()
                            If claimed Is Nothing OrElse ct.IsCancellationRequested OrElse
                               IsDisposed OrElse is_Form_Closed OrElse
                               Not IsBackgroundPreloadEnabled() OrElse
                               job.Generation <> media_Generation OrElse
                               job.ListGeneration <> file_List_Generation OrElse
                               job.ExifAutoRotate <> Is_Exif_AutoRotate OrElse
                               IsPathLoadedInPictureBox(path) OrElse
                               media_Cache.ContainsFresh(path, claimed.WriteTimeUtc, claimed.Length, claimed.ExifAutoRotate) Then
                                claimed?.Dispose()
                                outcome = BackgroundPreloadDeliveryOutcome.Dropped
                            ElseIf media_Cache.OfferPreloaded(claimed, job.ProtectedPaths) Then
                                outcome = BackgroundPreloadDeliveryOutcome.Accepted
                            Else
                                outcome = BackgroundPreloadDeliveryOutcome.BudgetFull
                            End If
                        Catch ex As Exception
                            AppFileLogger.LogException("Accepting background preloaded picture", ex)
                            outcome = BackgroundPreloadDeliveryOutcome.Dropped
                        Finally
                            Try
                                ack.Set()
                            Catch
                            End Try
                        End Try
                    End Sub))

                WaitHandle.WaitAny(New WaitHandle() {ack.WaitHandle, ct.WaitHandle}, 5000)
            Catch ex As Exception
                AppFileLogger.LogException("Posting background preloaded picture", ex)
                outcome = BackgroundPreloadDeliveryOutcome.Dropped
            Finally
                Dim leftover As MediaEntry = delivery.TryClaim()
                If leftover IsNot Nothing Then leftover.Dispose()
            End Try
        End Using
        Return outcome
    End Function

    Private Function IsPathLoadedInPictureBox(filePath As String) As Boolean
        If String.IsNullOrEmpty(filePath) Then Return False
        If String.Equals(filePath, Current_File_Name, StringComparison.OrdinalIgnoreCase) Then Return True
        If String.Equals(filePath, current_Loaded_File_Name, StringComparison.OrdinalIgnoreCase) Then Return True
        If Picture_Box_1 IsNot Nothing AndAlso Picture_Box_1.Image IsNot Nothing AndAlso
           box1_Origin IsNot Nothing AndAlso String.Equals(filePath, box1_Origin.Path, StringComparison.OrdinalIgnoreCase) Then
            Return True
        End If
        If Picture_Box_2 IsNot Nothing AndAlso Picture_Box_2.Image IsNot Nothing AndAlso
           box2_Origin IsNot Nothing AndAlso String.Equals(filePath, box2_Origin.Path, StringComparison.OrdinalIgnoreCase) Then
            Return True
        End If
        If bgWorker_Result = "LOADED" AndAlso
           String.Equals(filePath, current_Second_File_Name, StringComparison.OrdinalIgnoreCase) Then
            Return True
        End If
        Return False
    End Function

    Private Sub CancelBackgroundBufferPreload()
        If background_Preload_Runner IsNot Nothing Then background_Preload_Runner.CancelCurrent()
    End Sub

    Private Sub CancelBackgroundPreload()
        CancelBackgroundFolderResolve()
        CancelBackgroundBufferPreload()
    End Sub

    Private Sub ShutdownBackgroundPreload()
        CancelBackgroundFolderResolve()
        Dim runner As BackgroundPreloadRunner(Of MediaEntry) = background_Preload_Runner
        background_Preload_Runner = Nothing
        If runner IsNot Nothing Then runner.Shutdown(400)
    End Sub

End Class
#End If
