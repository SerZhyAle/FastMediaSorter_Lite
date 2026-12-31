Option Strict On

Imports System.Collections.ObjectModel
Imports System.ComponentModel
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Security.Principal
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports Microsoft.Win32
Imports System.Diagnostics

Partial Public Class Main_Form

    ''' <summary>Everything the prefetch worker needs, as a snapshot taken on the UI
    ''' thread. The worker used to read live fields instead (which folder, which picture
    ''' box) and write shared ones back, so a flip in mid-decode could land the finished
    ''' image in the box the user was looking at.</summary>
    Private NotInheritable Class PrefetchRequest
        Public Property CurrentFile As String = ""
        Public Property NextFile As String = ""
        Public Property FolderPath As String = ""
        ''' <summary>Which box this decode is FOR, decided when the job was queued.</summary>
        Public Property TargetIsBox1 As Boolean
        ''' <summary>media_Generation the request was made for (audit 048, A-01/A-15): the
        ''' result and every progress report are accepted only while it is still current.</summary>
        Public Property Generation As Integer
        Public Property CountFolder As Boolean
        Public Property IsRandomMode As Boolean
#If Not NETFRAMEWORK Then
        ''' <summary>The open archive, or Nothing for an ordinary folder. Part of the
        ''' snapshot for the same reason as everything else here: the worker must not read
        ''' a live field that the UI thread can change mid-decode.</summary>
        Public Property Archive As ArchiveSession
        ''' <summary>The open resource, or Nothing for a plain folder - which is always, until
        ''' ticket 007 ships a provider that has to materialise.</summary>
        Public Property Resource As ResourceSession
        ''' <summary>The files to materialise ahead of the one on screen (006 PV-6), decided
        ''' on the UI thread; empty for a plain folder.</summary>
        Public Property AheadFiles As List(Of String)
#End If
    End Class

    ''' <summary>What the worker decoded, and what it was decoded for.</summary>
    Private NotInheritable Class PrefetchResult
        Public Property NextFile As String = ""
        Public Property TargetIsBox1 As Boolean
        Public Property Generation As Integer
        Public Property Picture As Image
        Public Property Data As IO.MemoryStream
#If Not NETFRAMEWORK Then
        ''' <summary>Where the picture was read from, taken BEFORE the decode (014 U-01): what the
        ''' box will remember, so that the picture can be offered to the cache - and recognised as
        ''' stale - once the user has paged past it. Nothing when the file could not be asked about.</summary>
        Public Property Origin As PictureOrigin
#End If
    End Class

    Private Sub BgWorker_DoWork(sender As Object, e As DoWorkEventArgs) Handles BgWorker.DoWork
        Dim worker As BackgroundWorker = DirectCast(sender, BackgroundWorker)

        Dim request As PrefetchRequest = TryCast(e.Argument, PrefetchRequest)
        If request Is Nothing Then
            e.Cancel = True
            bgworker_Done.Set()
            Return
        End If
        Dim current_File_Name_in_worker As String = request.CurrentFile
        Dim next_File_After_Current_in_worker As String = request.NextFile

        Try
            If Is_No_Background_Tasks OrElse
            worker.CancellationPending Then

                e.Cancel = True
                Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0050: BgWorker got cancellation")
                ' Actually stop. Setting the flag and carrying on regardless meant a
                ' cancelled worker kept pulling an image off a slow share, and the
                ' shutdown path waited for it in vain.
                Return
            End If

            If current_File_Name_in_worker = "" OrElse
                Not My.Computer.FileSystem.FileExists(current_File_Name_in_worker) Then

#If Not NETFRAMEWORK Then
                Dim remote_Entry As ResourceEntry = If(request.Resource IsNot Nothing AndAlso request.Resource.NeedsMaterialisation,
                                                       request.Resource.EntryAt(current_File_Name_in_worker), Nothing)
                If remote_Entry IsNot Nothing Then
                    Dim remote_Meta_State As New Dictionary(Of String, String)
                    remote_Meta_State("fileName") = current_File_Name_in_worker
                    remote_Meta_State(Progress_Generation_Key) = request.Generation.ToString()
                    If Is_to_show_file_sizes AndAlso remote_Entry.Length >= 0 Then
                        remote_Meta_State("fileSizeText") = PanelText.FormatSize(remote_Entry.Length)
                    End If
                    If Is_to_show_file_datetime AndAlso remote_Entry.LastWriteUtc <> Date.MinValue Then
                        remote_Meta_State("fileTimeText") = remote_Entry.LastWriteUtc.ToLocalTime().ToString("yyMMdd HH:mm")
                    End If
                    DirectCast(sender, BackgroundWorker).ReportProgress(0, remote_Meta_State)
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0061: BgWorker used remote listing metadata")
                Else
#End If
                ' Through ReportProgress: touching the label straight from the pool
                ' thread threw InvalidOperationException, the catch-all below swallowed
                ' it, and the whole prefetch went down with it - on exactly the path
                ' (the file vanished from under us) where it is needed most.
                worker.ReportProgress(0, New Dictionary(Of String, String) From {
                    {"clearCurrentFile", "1"}, {Progress_Generation_Key, request.Generation.ToString()}})
                Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0060: File is lost for BgWorker size calculation")
#If Not NETFRAMEWORK Then
                End If
#End If
            Else
                Dim file_Meta_State As New Dictionary(Of String, String)

                file_Meta_State("fileName") = current_File_Name_in_worker
                file_Meta_State(Progress_Generation_Key) = request.Generation.ToString()

                If Is_to_show_file_sizes OrElse
                        Is_to_show_picture_sizes OrElse
                        Is_to_show_file_datetime Then

                    Dim current_File_Info = My.Computer.FileSystem.GetFileInfo(current_File_Name_in_worker)
                    If Is_to_show_file_sizes Then
                        Dim current_File_Size = current_File_Info.Length
                        Dim current_File_Size_Text As String

#If NETFRAMEWORK Then
                        ' KiB/MiB are powers of 1024 by definition; the maths divided by
                        ' 1000, so a 10 MiB file read "10.5MiB" - number and unit from
                        ' two different systems, matching neither Explorer nor decimal MB.
                        If current_File_Size < 1024 Then
                            current_File_Size_Text = current_File_Size.ToString & "B"
                        ElseIf current_File_Size >= 1024L * 1024L Then
                            current_File_Size_Text = (current_File_Size / (1024.0 * 1024.0)).ToString("F1") + "MiB"
                        Else
                            current_File_Size_Text = (current_File_Size / 1024.0).ToString("F1") + "KiB"
                        End If
#Else
                        current_File_Size_Text = PanelText.FormatSize(current_File_Size)
#End If

                        file_Meta_State("fileSizeText") = current_File_Size_Text
                    End If

                    If Is_to_show_file_datetime Then
                        file_Meta_State("fileTimeText") = current_File_Info.LastWriteTime.ToString("yyMMdd HH:mm")
                    End If

                    If Is_to_show_picture_sizes Then
                        Dim fileExtension As String = current_File_Info.Extension.ToLowerInvariant()
#If NETFRAMEWORK Then
                        If Image_File_Extensions.Contains(fileExtension) Then
#Else
                        If SortableContentKinds.CanDecodeImage(current_File_Name_in_worker, Image_File_Extensions) Then
#End If
                            ' Header-only read (no GDI+) on the worker-local file. Using
                            ' Image.FromFile(Current_File_Name) here was a double bug: it
                            ' read the shared global instead of this worker's file, and it
                            ' decoded via GDI+ on a background thread concurrently with the
                            ' UI thread's GetPixel, corrupting GDI+ state on slow shares.
                            Dim dims As Size = GetImageDimensions(current_File_Name_in_worker)
                            If Not dims.IsEmpty Then
                                file_Meta_State("imageWidth") = dims.Width.ToString()
                                file_Meta_State("imageHeight") = dims.Height.ToString()
                            Else
                                file_Meta_State("imageWidth") = "?"
                                file_Meta_State("imageHeight") = "?"
                            End If
                        End If
                    End If
                End If

                DirectCast(sender, BackgroundWorker).ReportProgress(0, file_Meta_State)

                Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0070: BgWorker reported file info")
            End If

            If request.CountFolder Then
                Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0080: folder files going be counted on background..")
                ' Same filter GetFiles uses. A raw EnumerateFiles.Count counts the txt
                ' and zip files too, and that number was then written over
                ' total_File_Count - so "1 из 150" became "2 из 100" on the next flip,
                ' and End walked off the end of the real list.
#If Not NETFRAMEWORK Then
                Dim background_Total_File_Count As Integer = CountProviderFiles(request.FolderPath, request.Resource)
#Else
                Dim background_Total_File_Count As Integer = CountConfiguredFiles(request.FolderPath)
#End If

                ' -1: the folder could not be counted. Say nothing rather than "0" - and do
                ' not let it take the prefetch below down with it.
                If background_Total_File_Count >= 0 Then
                    Dim folder_File_Count_State As New Dictionary(Of String, String)
                    folder_File_Count_State("totalFilesCountText") = background_Total_File_Count.ToString
                    folder_File_Count_State(Progress_Generation_Key) = request.Generation.ToString()
                    DirectCast(sender, BackgroundWorker).ReportProgress(0, folder_File_Count_State)
                End If

                Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0090: folder files: " & background_Total_File_Count)
            End If

            If Not request.IsRandomMode AndAlso
                Not next_File_After_Current_in_worker = "" AndAlso
                Not next_File_After_Current_in_worker = current_File_Name_in_worker Then

                Dim SecondFileExtension = NavigationRules.ExtensionKey(next_File_After_Current_in_worker)

#If Not NETFRAMEWORK Then
                ' Inside an archive the neighbour is not on disk yet, and the decode below
                ' would simply find nothing - so the prefetch would silently never happen
                ' and every flip would pay full extraction + decode. Refusals are ignored
                ' here on purpose: this is a guess about the next picture, and the display
                ' path will report the reason if the user actually gets there.
                If request.Archive IsNot Nothing Then
                    Dim ahead As Integer = request.Archive.IndexOfTempPath(next_File_After_Current_in_worker)
                    ' Only a picture of modest size (audit 052 G-14): this worker decodes
                    ' nothing else, and extracting a 500 MB video ahead held the extraction
                    ' lock the UI thread needs for the entry the user actually went to.
                    If ahead >= 0 AndAlso Not ArchiveEntryFilter.ShouldPrefetch(
                            SortableContentKinds.CanDecodeImage(next_File_After_Current_in_worker, Image_File_Extensions),
                            request.Archive.Entries(ahead).Size) Then
                        ahead = -1
                    End If
                    If ahead >= 0 Then
                        Dim ignored As ArchiveSession.EntryRefusal
                        ' Same settings-derived ceilings as the UI path (Main_Form.Archive.vb,
                        ' EnsureArchiveEntryOnDisk) - a prefetch that ignored them could grow
                        ' the session past the budget the user just set, right before the
                        ' UI-path extraction evicts it back down again.
                        Dim archivePrefs As ModernViewerPreferences = GetModernPreferences()
                        ' allowSlow:=False - on a solid archive an entry that is not on disk
                        ' costs a scan from the start, which a guess must never hold the
                        ' extraction lock for (the sequential pass already stored what fits).
                        request.Archive.TryEnsureExtracted(ahead, ignored,
                            CLng(archivePrefs.ArchiveMaxEntryMb) * 1024L * 1024L,
                            CLng(archivePrefs.ArchiveCacheMaxMb) * 1024L * 1024L,
                            allowSlow:=False)
                    End If
                End If

                ' A resource that has to materialise fetches before anything is decoded
                ' (006 PV-6): the next file and, on a fast link, a couple beyond it. Only
                ' kinds this worker decodes - on a remote link fetching a video nobody asked
                ' for is the difference between navigating and waiting. The fetch honours the
                ' session's token, which leaving the resource cancels. Failures are left to
                ' the display path, which reports them if the user actually gets there.
                If request.Resource IsNot Nothing AndAlso request.AheadFiles IsNot Nothing Then
                    Dim depth As Integer = Math.Max(1, RemoteCacheStore.PrefetchDepth(request.Resource.Provider.Capabilities))
                    For Each ahead_File As String In request.AheadFiles
                        If worker.CancellationPending OrElse Is_No_Background_Tasks Then Exit For
                        If Not SortableContentKinds.CanDecodeImage(ahead_File, Image_File_Extensions) Then Continue For
                        If request.Resource.TryEnsureLocal(ahead_File, protectAround:=depth, prefetch:=True) = EnsureLocalOutcome.Cancelled Then Exit For
                    Next
                End If
#End If

#If Not NETFRAMEWORK Then
                ' A secure container is UNSEALED here, not decoded: the expensive part of
                ' opening one is the Argon2id derivation, and warming it is the whole of
                ' what a prefetch can usefully do for a file whose contents the display path
                ' must classify for itself. It runs only while a session credential is held
                ' - without one the answer would be a modal dialog from a pool thread - and
                ' only for this ONE file, which is all the prefetch ever looks at
                ' (026_SPECIFICATION_SECURE_CONTAINER_FD_SEC_DOTNET10.md §6).
                If IsSecureContainerExtension(SecondFileExtension) Then
                    PrefetchSecureContainer(next_File_After_Current_in_worker)
                End If
#End If

#If NETFRAMEWORK Then
                If Image_File_Extensions.Contains(SecondFileExtension) Then
#Else
                If SortableContentKinds.CanDecodeImage(next_File_After_Current_in_worker, Image_File_Extensions) Then
#End If
#If Not NETFRAMEWORK Then
                    ' Asked BEFORE the decode, never after: a file rewritten in between must make
                    ' the stamp OLDER than the pixels (a miss later), not newer (a stale hit).
                    Dim next_Origin As PictureOrigin = OriginOf(next_File_After_Current_in_worker)
#End If
                    ' sza250609 - GIF fix
#If NETFRAMEWORK Then
                    Dim next_Image_Data As Tuple(Of Image, IO.MemoryStream) = LoadImageWithStream(next_File_After_Current_in_worker)
#Else
                    ' A long animation is prefetched as its first frame only (spec 241 rule 14): the
                    ' whole transcode starts when the user actually flips to it, never unasked.
                    Dim prefetch_Failure As PathFailureKind = PathFailureKind.Content
                    Dim next_Image_Data As Tuple(Of Image, IO.MemoryStream) =
                        LoadImageStaged(next_File_After_Current_in_worker, prefetch_Failure, ImageLoadStage.Staged)
#End If
                    If next_Image_Data IsNot Nothing Then
                        ' Everything the completion needs travels in the result - the
                        ' worker no longer writes current_Second_File_Name (read by the
                        ' UI thread to decide "prefetch ready") nor reads the live
                        ' target-box flag, which by now could mean the visible box.
                        Dim prefetched As New PrefetchResult With {
                            .NextFile = next_File_After_Current_in_worker,
                            .TargetIsBox1 = request.TargetIsBox1,
                            .Generation = request.Generation,
                            .Picture = next_Image_Data.Item1,
                            .Data = next_Image_Data.Item2
                        }
#If Not NETFRAMEWORK Then
                        ' No origin for a first-frame stand-in (spec 241 rule 12): it is never offered back.
                        If AnimationStaging.InfoOf(next_Image_Data.Item1) Is Nothing Then prefetched.Origin = next_Origin
#End If
                        e.Result = prefetched
                        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0100: BgWorker loaded image into memory: " & next_File_After_Current_in_worker.ToString)
                    Else
                        e.Cancel = True
                    End If
                Else
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0110: Next file is not image, backload is cancelled")
                    e.Cancel = True
                End If
            Else
                Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0120: No needs for the Next file, backload is cancelled; isSlideShowRandom " & request.IsRandomMode.ToString & " nextAfterCurrentFileName = " & next_File_After_Current_in_worker)
                e.Cancel = True
            End If
        Catch ex As Exception
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0041: ERR BCK! " & ex.Message)
            ' Debug is stripped in Release (audit 057.S01-4): without this a prefetch that
            ' died - and took the size/date line with it - left no trail at all.
            AppFileLogger.LogException("Prefetch worker failed for: " & next_File_After_Current_in_worker, ex)
        Finally
            ' Whoever is waiting to close needs to know we have actually left.
            bgworker_Done.Set()
        End Try
    End Sub

    ''' <summary>The key under which every progress report carries its request's generation.</summary>
    Private Const Progress_Generation_Key As String = "generation"

    ''' <summary>
    ''' The name the status bar shows for a file: the path itself, or - on the mainline - the
    ''' archive entry's own name, the resource file's own name, or an open container's sealed
    ''' true name, never a temporary or cache path. Shared by the synchronous write in the
    ''' display path and the worker's size/date/dimensions report (audit 048, A-15).
    ''' </summary>
    Private Function CurrentFileDisplayName(file_Path As String) As String
        Dim display_Text As String = If(file_Path, "")
#If Not NETFRAMEWORK Then
        ' Inside an archive show the entry's own name ("1998/03/foto12.jpg"), never the
        ' path in the temporary directory - which the user is not shown anywhere (§2.2)
        ' and which would be meaningless to copy or read out.
        Dim entry_Name As String = ArchiveDisplayName(display_Text)
        If entry_Name.Length > 0 Then display_Text = entry_Name
        ' The same for a file of a remote resource: its own name, not the cache path.
        Dim resource_Name As String = ResourceDisplayName(If(file_Path, ""))
        If resource_Name.Length > 0 Then display_Text = resource_Name

        ' And an open container shows its sealed true name, on the same setting that
        ' governs every other surface (026_SPECIFICATION_SECURE_CONTAINER_FD_SEC_DOTNET10.md §9).
        Dim sealed_Name As String = SecureDisplayName(If(file_Path, ""))
        If sealed_Name.Length > 0 Then display_Text = sealed_Name
#End If
        Return display_Text
    End Function

    Private Sub BgWorker_ProgressChanged(sender As Object, e As ProgressChangedEventArgs) Handles BgWorker.ProgressChanged
        Dim file_Meta_State As Dictionary(Of String, String) = DirectCast(e.UserState, Dictionary(Of String, String))

        ' A report about media the user has already left must not touch the screen (audit
        ' 048, A-15): requests run one after another, so a slow decode of the previous
        ' request's "next" used to leave the label naming the PREVIOUS file, and a late
        ' folder count wrote the total of a folder the user had left into the counter.
        Dim report_Generation As Integer
        If Not file_Meta_State.ContainsKey(Progress_Generation_Key) OrElse
           Not Integer.TryParse(file_Meta_State(Progress_Generation_Key), report_Generation) OrElse
           Not NavigationRules.IsReportCurrent(report_Generation, media_Generation) Then
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0165: stale BgWorker progress dropped")
            Return
        End If

        If file_Meta_State.ContainsKey("clearCurrentFile") Then
            lbl_Current_File.Text = ""

        ElseIf file_Meta_State.ContainsKey("fileName") Then

            Dim current_File_Display_Text As String = CurrentFileDisplayName(file_Meta_State("fileName"))

#If NETFRAMEWORK Then
            If Is_to_show_file_datetime AndAlso
                    file_Meta_State.ContainsKey("fileTimeText") Then

                Dim file_DateTime_Text As String = file_Meta_State("fileTimeText")

                If Not file_DateTime_Text = Nothing Then
                    current_File_Display_Text = current_File_Display_Text & " (" & file_DateTime_Text & ")"
                End If
            End If

            If Is_to_show_picture_sizes AndAlso
                file_Meta_State.ContainsKey("imageWidth") Then

                Dim image_Width_Text As String = file_Meta_State("imageWidth")

                If Not image_Width_Text = Nothing Then
                    current_File_Display_Text = current_File_Display_Text & " (" & image_Width_Text & "x" & file_Meta_State("imageHeight") & ")"
                End If
            End If

            If Is_to_show_file_sizes AndAlso
                        file_Meta_State.ContainsKey("fileSizeText") Then

                Dim file_Size_Text As String = file_Meta_State("fileSizeText")

                If Not file_Size_Text = Nothing Then
                    current_File_Display_Text = current_File_Display_Text & " " & file_Size_Text
                End If
            End If
#Else
            Dim file_DateTime_Text As String = Nothing
            If Is_to_show_file_datetime AndAlso file_Meta_State.ContainsKey("fileTimeText") Then
                file_DateTime_Text = file_Meta_State("fileTimeText")
            End If

            Dim image_Width_Text As String = Nothing
            Dim image_Height_Text As String = Nothing
            If Is_to_show_picture_sizes AndAlso file_Meta_State.ContainsKey("imageWidth") Then
                image_Width_Text = file_Meta_State("imageWidth")
                If file_Meta_State.ContainsKey("imageHeight") Then
                    image_Height_Text = file_Meta_State("imageHeight")
                End If
            End If

            Dim file_Size_Text As String = Nothing
            If Is_to_show_file_sizes AndAlso file_Meta_State.ContainsKey("fileSizeText") Then
                file_Size_Text = file_Meta_State("fileSizeText")
            End If

            current_File_Display_Text = PanelText.FormatCurrentFileStatus(
                current_File_Display_Text, file_DateTime_Text, image_Width_Text, image_Height_Text, file_Size_Text)
#End If

            lbl_Current_File.Text = current_File_Display_Text
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0170: BgWorker size and time calculated")

        ElseIf file_Meta_State.ContainsKey("totalFilesCountText") Then
            If is_Explicit_File_List_Active Then Return
            total_Files_Count_Text = file_Meta_State("totalFilesCountText")

            If Not total_Files_Count_Text = Nothing Then
                ' The real position, not a hard-coded "1". And the LABEL only: writing
                ' this count into total_File_Count left the counter describing a folder
                ' while files_List still held the single externally-opened file - End
                ' then indexed past the list and DEL emptied it outright. The real list
                ' arrives on the next flip, through LoadFilesForExternalInput.
                Dim shown_Number As Integer = current_File_Index + 1
                lbl_File_Number.Text = Localization.TF("{0} из {1}", shown_Number, total_Files_Count_Text)
                Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0175: BgWorker files count calculated: " & total_Files_Count_Text)
            Else
                lbl_File_Number.Text = Localization.TF("Файлов: {0}", 0)
                Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0180: BgWorker files count calculated: " & total_Files_Count_Text)
            End If
        Else
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0190: BgWorker reported wrong progress!")
        End If

    End Sub

    Private Sub BgWorker_RunWorkerCompleted(sender As Object, e As RunWorkerCompletedEventArgs) Handles BgWorker.RunWorkerCompleted
        is_BgWorker_Online = False

        ' Check for cancellation or error BEFORE accessing e.Result
        If e.Cancelled Then
            bgWorker_Result = "CANCELLED"
            current_Second_File_Name = ""
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0201: BgWorker cancelled")
        ElseIf e.Error IsNot Nothing Then
            bgWorker_Result = "ERR: " & e.Error.Message
            current_Second_File_Name = ""
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0205: BgWorker error: " & e.Error.Message)
        ElseIf e.Result IsNot Nothing Then
            ' Only access e.Result if operation completed successfully
            Try
                Dim result As PrefetchResult = DirectCast(e.Result, PrefetchResult)

                ' The one decision, made here on the UI thread against the position the
                ' user is at NOW. While we decoded, they may have flipped on: such a
                ' result describes a file that is no longer "the next one", and taking
                ' it used to mean writing the image into whichever box the live flags
                ' pointed at - occasionally the visible one, swapping the picture under
                ' the user's eyes while the name and counter said something else.
                ' The name alone was not enough (audit 048, A-01): a request queued while the
                ' worker was busy survives a box swap, and a back-and-forth between two photos
                ' landed "the next file" in the box that had become the VISIBLE one. So the
                ' result must also be for the media generation still on screen and aimed at
                ' the box that is still hidden.
                If Not NavigationRules.IsPrefetchCurrent(result.Generation, media_Generation,
                                                         result.TargetIsBox1, is_Second_PictureBox_Active,
                                                         result.NextFile, next_File_After_Current) Then
                    result.Picture?.Dispose()
                    result.Data?.Dispose()
                    bgWorker_Result = "SKIPED"
                    current_Second_File_Name = ""
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0206: stale prefetch dropped: " & result.NextFile)
                Else
                    ' Success - transfer ownership to UI controls
                    If result.TargetIsBox1 Then
#If Not NETFRAMEWORK Then
                        ' What the hidden box held - a picture the user left, or a prefetch they
                        ' never reached - goes to the cache instead of the bin (014 U-01).
                        RetireBoxPicture(1)
#Else
                        If Picture_Box_1.Image IsNot Nothing Then Picture_Box_1.Image?.Dispose()
                        If pictureBox1_Stream IsNot Nothing Then pictureBox1_Stream?.Dispose()
#End If
                        Picture_Box_1.Image = result.Picture
                        pictureBox1_Stream = result.Data
#If Not NETFRAMEWORK Then
                        box1_Origin = result.Origin
#End If

                        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0210: bgWorker: P1 is loaded")
                    Else
#If Not NETFRAMEWORK Then
                        RetireBoxPicture(2)
#Else
                        If Picture_Box_2.Image IsNot Nothing Then Picture_Box_2.Image?.Dispose()
                        If pictureBox2_Stream IsNot Nothing Then pictureBox2_Stream?.Dispose()
#End If
                        Picture_Box_2.Image = result.Picture
                        pictureBox2_Stream = result.Data
#If Not NETFRAMEWORK Then
                        box2_Origin = result.Origin
#End If

                        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0220: bgWorker: P2 is loaded")
                    End If

                    ' Both halves of the verdict are set together, on this thread.
                    current_Second_File_Name = result.NextFile
                    bgWorker_Result = "LOADED"
                End If
            Catch ex As Exception
                Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0203: Error handling BgWorker result: " & ex.Message)
                AppFileLogger.LogException("Prefetch result not applied", ex)
                bgWorker_Result = "ERR: " & ex.Message
                current_Second_File_Name = ""
            End Try
        Else
            ' Completed successfully but no result
            bgWorker_Result = "SKIPED"
            current_Second_File_Name = ""
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0208: BgWorker completed with no result")
        End If

        ' Check if there's a pending operation to start
        If bgWorker_Has_Pending_Operation AndAlso bgWorker_Pending_Args IsNot Nothing Then
            bgWorker_Has_Pending_Operation = False
            Dim pending_Args As PrefetchRequest = bgWorker_Pending_Args
            bgWorker_Pending_Args = Nothing

            ' Start the pending operation
            If Not Is_No_Background_Tasks Then
                is_BgWorker_Online = True
                bgworker_Done.Reset()
                BgWorker.RunWorkerAsync(pending_Args)
                Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0235: BgWorker started pending operation")
            End If
        End If

        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0230: bgWorkerResult: " & bgWorker_Result)
    End Sub

    Private Structure FileEntry
        Public Property FilePath As String
        Public Property FileSize As Long
        Public Property FileName As String
        Public Property FileDate As Date
    End Structure

    ''' <summary>Reads the folder. Returns Nothing both when the folder is EMPTY and
    ''' when it could not be read - is_Read_Error tells the two apart, because the
    ''' callers used to treat an empty folder as a failure and wipe Current_Folder_Path
    ''' and the combo box, i.e. throw the session away over a perfectly valid folder
    ''' the user had just finished sorting.</summary>
    Private Function GetFiles(ByRef is_Read_Error As Boolean) As Object
        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1095: GetFiles..")
        is_Read_Error = False

        Try
            ' An open archive supplies the rows instead of the file system (Nothing when
            ' this is an ordinary folder). Everything below - the sort, the list/array
            ' split, the callers - is unchanged: the rows carry paths inside the session's
            ' temporary directory, and the file at each path appears when it is displayed.
            Dim file_Entry_List As List(Of FileEntry) = Nothing
#If Not NETFRAMEWORK Then
            file_Entry_List = ArchiveFileEntries()
            ' Otherwise the provider layer (006 PV-4): the open resource's listing, or the
            ' plain folder's scan through LocalProvider - the same scan, moved.
            If file_Entry_List Is Nothing Then file_Entry_List = ProviderFileEntries(Current_Folder_Path)
#Else
            If file_Entry_List Is Nothing Then
                file_Entry_List = EnumerateConfiguredFiles(Current_Folder_Path) _
                .Where(Function(f) all_Supported_Extensions.Contains(f.Extension.ToLowerInvariant())) _
                .Select(Function(f) New FileEntry With {
                    .FilePath = f.FullName,
                    .FileSize = f.Length,
                    .FileName = f.Name,
                    .FileDate = f.LastWriteTime
                }).ToList()
            End If
#End If

            If file_Entry_List.Count = 0 Then
                Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1096: Files count=0")
#If Not NETFRAMEWORK Then
                lbl_Status.Text = EmptyStateRules.StatusText(CurrentEmptyFolderHiddenSummary())
#Else
                lbl_Status.Text = Localization.T("Папка пустая")
#End If
                Return Nothing
            End If

#If Not NETFRAMEWORK Then
            ' Size and date ride beside the list of paths for the F3 panel (005 PG-2), which
            ' used to stat the whole folder again to sort by them.
            RememberFileMeta(file_Entry_List)
#End If

            Dim is_Over_Limit As Boolean = file_Entry_List.Count >= max_Number_Of_Files_For_List
#If NETFRAMEWORK Then
            If is_Over_Limit Then
                ' x86 (a 32-bit process, memory to match): past the limit the order of the file
                ' system is kept, as it always was (020 section 4).
                Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1109:  too mant files - just array, no sorting !")
                is_Files_Array_Active = True
                files_List = Nothing ' Clear list when using array
                Return file_Entry_List.ToArray()
            End If
#End If
            Dim sort_Label As String = cmbox_Sort.SelectedItem?.ToString()
            Dim orderedEntries As IEnumerable(Of FileEntry)
            Select Case sort_Label
                Case "abc"
#If NETFRAMEWORK Then
                    orderedEntries = file_Entry_List.OrderBy(Function(f) f.FileName)
#Else
                    orderedEntries = file_Entry_List.OrderBy(Function(f) f.FileName, FolderLiveList.NameSortComparer())
#End If
                Case "xyz"
#If NETFRAMEWORK Then
                    orderedEntries = file_Entry_List.OrderByDescending(Function(f) f.FileName)
#Else
                    orderedEntries = file_Entry_List.OrderByDescending(Function(f) f.FileName, FolderLiveList.NameSortComparer())
#End If
                Case "rnd"
                    orderedEntries = file_Entry_List.OrderBy(Function(f) Guid.NewGuid())
                Case ">size"
                    orderedEntries = file_Entry_List.OrderByDescending(Function(f) f.FileSize)
                Case "<size"
                    orderedEntries = file_Entry_List.OrderBy(Function(f) f.FileSize)
                Case ">time"
                    orderedEntries = file_Entry_List.OrderByDescending(Function(f) f.FileDate)
                Case "<time"
                    orderedEntries = file_Entry_List.OrderBy(Function(f) f.FileDate)
                Case "<0123"
                    orderedEntries = file_Entry_List.OrderBy(Function(f) f.FileName, New NaturalFilenameComparer())
                Case ">3210"
                    orderedEntries = file_Entry_List.OrderByDescending(Function(f) f.FileName, New NaturalFilenameComparer())
                Case Else
                    orderedEntries = file_Entry_List.OrderBy(Function(f) f.FilePath)
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1107:  sort is lost?!")
            End Select

#If Not NETFRAMEWORK Then
            ' What the live folder list (U-04) places a newcomer against when the order is by size
            ' or time. Handed to the list that is accepted (MarkFolderListLoaded), not set on the
            ' list here: a scan whose result is thrown away must leave nothing behind.
            pending_Sort_Kind = FolderLiveList.SortKindOf(sort_Label)
            pending_Sort_Facts = Nothing
            If FolderLiveList.NeedsMetadata(pending_Sort_Kind) AndAlso file_Entry_List.Count <= folder_Watch_Facts_Cap Then
                pending_Sort_Facts = New Dictionary(Of String, LiveFileFact)(file_Entry_List.Count, StringComparer.OrdinalIgnoreCase)
                For Each entry As FileEntry In file_Entry_List
                    pending_Sort_Facts(entry.FilePath) = New LiveFileFact(entry.FilePath, entry.FileSize, entry.FileDate)
                Next
            End If
#End If

            If is_Over_Limit Then
                ' Past the limit the result is an array - and, on the mainline, a SORTED one (the
                ' limit is a leftover of weak hardware: ordering 100k names costs tens of
                ' milliseconds, and the sort box silently lied about the order of a big folder).
                Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1109:  big folder - array, sorted")
                is_Files_Array_Active = True
                files_List = Nothing ' Clear list when using array
                Return orderedEntries.ToArray()
            End If

            is_Files_Array_Active = False
            files_Array = Nothing ' Clear array when using list
            Dim file_Paths_List As List(Of String) = orderedEntries.Select(Function(f) f.FilePath).ToList()
            Return file_Paths_List

        Catch ex As Exception
            ' The folder itself could not be read (the scan throws for its root since audit
            ' 048 A-07): an honest error, not "empty", and - because the callers return
            ' before the recent-folders insert on a read error - no recent entry for it.
            is_Read_Error = True
            lbl_Status.Text = FolderReadFailureText(ex, Current_Folder_Path)
            AppFileLogger.LogException("Folder scan failed: " & Current_Folder_Path, ex)
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1110: Error reading files: " & ex.Message)
            Return Nothing
        End Try
    End Function

    ''' <summary>The folder scan of the x86 build: FolderScan.EnumerateFiles, shared with the
    ''' mainline's LocalProvider.ListEntries (006 PV-4). The x86 build never scans subfolders.
    ''' A root that cannot be read throws (audit 048, A-07); GetFiles classifies it.</summary>
#If NETFRAMEWORK Then
    Private Function EnumerateConfiguredFiles(root As String) As IEnumerable(Of FileInfo)
        Return FolderScan.EnumerateFiles(root, False, Threading.CancellationToken.None)
    End Function

    ''' <summary>The background count: a failure here only means no count, never a read error.</summary>
    Private Function CountConfiguredFiles(root As String) As Integer
        Try
            Return EnumerateConfiguredFiles(root).Count(Function(f) all_Supported_Extensions.Contains(f.Extension.ToLowerInvariant()))
        Catch ex As Exception
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0085: background count failed: " & ex.Message)
            Return -1
        End Try
    End Function
#End If

    ''' <summary>
    ''' The status line for a folder that could not be read at all (audit 048, A-07) - in
    ''' the slot-health vocabulary, naming the folder: "not found", "no access" or "no
    ''' connection", never "the folder is empty". The x86 build keeps its historical line.
    ''' </summary>
    Private Shared Function FolderReadFailureText(ex As Exception, folder_Path As String) As String
#If NETFRAMEWORK Then
        Return Localization.T("! Ошибка чтения файлов")
#Else
        Select Case PathFailure.Classify(ex)
            Case PathFailureKind.Missing
                Return Localization.TF("! Каталог не найден: {0}", folder_Path)
            Case PathFailureKind.Denied
                Return Localization.TF("! Нет доступа к каталогу: {0}", folder_Path)
            Case PathFailureKind.Transport
                Return Localization.TF("! Нет связи с каталогом: {0}", folder_Path)
            Case PathFailureKind.Invalid
                Return Localization.TF("! Недопустимый путь: {0}", folder_Path)
            Case Else
                Return Localization.T("! Ошибка чтения файлов")
        End Select
#End If
    End Function

End Class
