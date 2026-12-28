Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.IO
Imports System.IO.Compression
Imports System.Net.Http
Imports System.Security.Cryptography
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

' Ticket 199 section 4: the encoder engine of the working assumption (Q199-1, candidate a) - the pinned
' FFmpeg runtime the viewer already downloads on first use, "shared on disk with the Share Manager".
' FMSWIN-0835: Share Manager can also download the same pinned archive directly into the shared folder
' using the single constant set in RuntimeInstallPlan.vb, so a user who opened only Share Manager
' gets a one-button download without being sent to the viewer.

''' <summary>Where the shared FFmpeg runtime lives, and its on-demand downloader for live broadcasts.</summary>
Public Module LiveFfmpegRuntime

    Private Const DownloadInactivityTimeoutMs As Integer = 60000
    Private ReadOnly Http As New HttpClient() With {.Timeout = Timeout.InfiniteTimeSpan}

    ''' <summary>Approximate download size in megabytes, for the confirmation prompt.</summary>
    Friend Const DownloadMb As Integer = RuntimeInstallPlan.FfmpegDownloadMb

    ''' <summary>The exe-adjacent form (a future offline packaging option), then the shared downloaded
    ''' tree. The whole-tree marker ("IsDownloadedTreeWhole" in the viewer's manager) must sit beside
    ''' the exe: a truncated download is never run.</summary>
    Public Function GetFfmpegPath() As String
        Dim local As String = Path.Combine(AppContext.BaseDirectory, "ffmpeg", RuntimeInstallPlan.FfmpegExeName)
        If File.Exists(local) Then Return local

        Dim root As String = SharedRoot()
        If Not Directory.Exists(root) Then Return ""

        Dim best As String = ""
        Dim bestVersion As Version = Nothing
        For Each dir As String In Directory.EnumerateDirectories(root)
            Dim exe As String = Path.Combine(dir, RuntimeInstallPlan.FfmpegExeName)
            If Not File.Exists(exe) Then Continue For
            If Not File.Exists(Path.Combine(dir, RuntimeInstallPlan.CompleteMarkerName)) Then Continue For
            Dim nameVersion As String = Path.GetFileName(dir)
            Dim parsed As Version = Nothing
            If Not System.Version.TryParse(nameVersion, parsed) Then parsed = Nothing
            If best.Length = 0 OrElse (parsed IsNot Nothing AndAlso (bestVersion Is Nothing OrElse parsed > bestVersion)) Then
                best = exe
                bestVersion = parsed
            End If
        Next
        Return best
    End Function

    Public Function HasRuntime() As Boolean
        Return GetFfmpegPath().Length > 0
    End Function

    ''' <summary>Downloads, verifies (SHA-256), and installs the pinned FFmpeg runtime into the shared
    ''' %LOCALAPPDATA%\SZA\FastMediaSorter\ffmpeg\&lt;version&gt; folder (FMSWIN-0835).</summary>
    Friend Async Function DownloadAsync(Optional onProgress As Action(Of Integer) = Nothing,
                                        Optional cancel As CancellationToken = Nothing) As Task
        If HasRuntime() Then Return

        Dim parentDir As String = SharedRoot()
        Directory.CreateDirectory(parentDir)
        RuntimeInstallPlan.SweepStaging(parentDir)

        Dim runtimeDir As String = Path.Combine(parentDir, RuntimeInstallPlan.FfmpegVersion)
        Dim tempFile As String = Path.Combine(Path.GetTempPath(), "fms-runtime-" & Guid.NewGuid().ToString("N") & ".zip")
        Dim staging As String = Path.Combine(parentDir, RuntimeInstallPlan.FfmpegVersion & RuntimeInstallPlan.StagingInfix & Guid.NewGuid().ToString("N"))

        Try
            Await DownloadWithInactivityTimeoutAsync(RuntimeInstallPlan.FfmpegUrl, tempFile, onProgress, cancel).ConfigureAwait(False)

            Dim actualHash As String = Sha256OfFile(tempFile, cancel)
            If Not String.Equals(actualHash, RuntimeInstallPlan.FfmpegSha256, StringComparison.OrdinalIgnoreCase) Then
                Throw New InvalidDataException("Checksum mismatch.")
            End If

            Directory.CreateDirectory(staging)
            Dim extracted As Integer = 0
            Using archive As ZipArchive = ZipFile.OpenRead(tempFile)
                For Each entry As ZipArchiveEntry In archive.Entries
                    Dim relative As String = RuntimeInstallPlan.MapEntry(OptionalRuntimeKind.Ffmpeg, entry.FullName, Environment.Is64BitProcess)
                    If relative.Length = 0 Then Continue For

                    Dim destination As String = RuntimeInstallPlan.ContainedDestination(staging, relative)
                    If destination Is Nothing Then
                        Throw New InvalidDataException("The package contains an entry outside its folder.")
                    End If
                    Dim destinationDir As String = Path.GetDirectoryName(destination)
                    If Not String.IsNullOrEmpty(destinationDir) Then Directory.CreateDirectory(destinationDir)

                    Using src As Stream = entry.Open()
                        Using dst As New FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None)
                            src.CopyTo(dst)
                        End Using
                    End Using
                    extracted += 1
                Next
            End Using
            If extracted = 0 Then Throw New InvalidDataException("The package holds nothing for this architecture.")

            RuntimeInstallPlan.WriteCompleteMarker(staging)
            If Directory.Exists(runtimeDir) Then Directory.Delete(runtimeDir, True)
            Directory.Move(staging, runtimeDir)
        Finally
            Try
                If File.Exists(tempFile) Then File.Delete(tempFile)
            Catch
            End Try
            Try
                If Directory.Exists(staging) Then Directory.Delete(staging, True)
            Catch
            End Try
        End Try
    End Function

    Private Function SharedRoot() As String
        Return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SZA", "FastMediaSorter", "ffmpeg")
    End Function

    Private Async Function DownloadWithInactivityTimeoutAsync(url As String, destinationFile As String,
                                                            onProgress As Action(Of Integer),
                                                            cancel As CancellationToken) As Task
        Using watchdog As New CancellationTokenSource(DownloadInactivityTimeoutMs)
            Using linked As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(watchdog.Token, cancel)
                Using response As HttpResponseMessage = Await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, linked.Token).ConfigureAwait(False)
                    response.EnsureSuccessStatusCode()
                    Dim total As Long = If(response.Content.Headers.ContentLength, -1L)
                    Using source As Stream = Await response.Content.ReadAsStreamAsync(linked.Token).ConfigureAwait(False)
                        Using dest As New FileStream(destinationFile, FileMode.Create, FileAccess.Write, FileShare.None)
                            Dim buffer(81919) As Byte
                            Dim done As Long = 0
                            Dim lastPercent As Integer = -1
                            Do
                                Dim read As Integer = Await source.ReadAsync(buffer, 0, buffer.Length, linked.Token).ConfigureAwait(False)
                                If read <= 0 Then Exit Do
                                Await dest.WriteAsync(buffer, 0, read, linked.Token).ConfigureAwait(False)
                                watchdog.CancelAfter(DownloadInactivityTimeoutMs)
                                done += read
                                If onProgress IsNot Nothing AndAlso total > 0 Then
                                    Dim percent As Integer = CInt(Math.Min(100L, (done * 100L) \ total))
                                    If percent <> lastPercent Then
                                        lastPercent = percent
                                        onProgress(percent)
                                    End If
                                End If
                            Loop
                        End Using
                    End Using
                End Using
            End Using
        End Using
    End Function

    Friend Function Sha256OfFile(filePath As String, Optional ct As CancellationToken = Nothing) As String
        If Environment.Is64BitProcess Then
            Return Convert.ToHexString(FileEngineBridge.ComputeFileSha256(filePath, ct)).ToLowerInvariant()
        End If
        Using hasher As SHA256 = SHA256.Create()
            Using stream As New FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read)
                Dim digest As Byte() = hasher.ComputeHash(stream)
                Dim builder As New StringBuilder(digest.Length * 2)
                For Each b As Byte In digest
                    builder.Append(b.ToString("x2"))
                Next
                Return builder.ToString()
            End Using
        End Using
    End Function

End Module
