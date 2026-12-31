#If Not NETFRAMEWORK Then
Option Strict On

Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>Outcome of attempting to prepare a direct remote LibVLC stream (FMSWIN-1511).</summary>
Friend Enum RemoteStreamPrepareOutcome
    ''' <summary>The file should go through the normal local/download display path.</summary>
    NotEligible = 0
    ''' <summary>A seekable StreamMediaInput is prepared and ready for CreateVlcMedia.</summary>
    Ready = 1
    ''' <summary>Streaming could not be opened; fall back to the download question and EnsureEntryLocal.</summary>
    FallbackToDownload = 2
    ''' <summary>The user cancelled or moved on to another file/resource.</summary>
    Cancelled = 3
End Enum

Partial Public Class Main_Form

    Private NotInheritable Class RemoteStreamHandle
        Implements IDisposable

        Private ReadOnly backing_Stream As Stream
        Private ReadOnly vlc_Input As LibVLCSharp.Shared.StreamMediaInput
        Private disposed_Flag As Integer

        Friend Sub New(path As String, backingStream As Stream, vlcInput As LibVLCSharp.Shared.StreamMediaInput)
            Me.Path = path
            backing_Stream = backingStream
            vlc_Input = vlcInput
        End Sub

        Friend ReadOnly Property Path As String

        Friend ReadOnly Property Input As LibVLCSharp.Shared.StreamMediaInput
            Get
                If Volatile.Read(disposed_Flag) <> 0 Then Return Nothing
                Return vlc_Input
            End Get
        End Property

        Public Sub Dispose() Implements IDisposable.Dispose
            If Interlocked.Exchange(disposed_Flag, 1) <> 0 Then Return
            Try
                vlc_Input?.Dispose()
            Catch ex As Exception
                AppFileLogger.LogException("Remote stream: releasing media input", ex)
            End Try
            Try
                backing_Stream?.Dispose()
            Catch ex As Exception
                AppFileLogger.LogException("Remote stream: releasing backing stream", ex)
            End Try
        End Sub
    End Class

    Private remote_Stream_Handle As RemoteStreamHandle
    Private remote_Stream_Open_Cancel As CancellationTokenSource
    Private remote_Stream_Cancelled_By_User As CancellationTokenSource

    ''' <summary>Prepared StreamMediaInput for <paramref name="filePath"/>, or Nothing.</summary>
    Friend Function RemoteStreamInputFor(filePath As String) As LibVLCSharp.Shared.StreamMediaInput
        Dim handle As RemoteStreamHandle = remote_Stream_Handle
        If handle Is Nothing OrElse String.IsNullOrEmpty(filePath) Then Return Nothing
        If Not String.Equals(handle.Path, filePath, StringComparison.OrdinalIgnoreCase) Then Return Nothing
        Return handle.Input
    End Function

    ''' <summary>True when a remote stream input is prepared for <paramref name="filePath"/>.</summary>
    Friend Function IsRemoteStreamReadyFor(filePath As String) As Boolean
        Return RemoteStreamInputFor(filePath) IsNot Nothing
    End Function

    ''' <summary>True when <paramref name="filePath"/> belongs to an open materialising resource
    ''' and does not exist in remote-cache on disk.</summary>
    Friend Function IsUncachedRemoteEntry(filePath As String) As Boolean
        If String.IsNullOrEmpty(filePath) Then Return False
        Dim session As ResourceSession = ActiveResourceSession()
        If session Is Nothing OrElse Not session.NeedsMaterialisation Then Return False
        If Not session.OwnsLocalPath(filePath) Then Return False
        Return Not File.Exists(filePath)
    End Function

    Friend Sub CancelRemoteStreamOpen()
        remote_Stream_Open_Cancel?.Cancel()
    End Sub

    ''' <summary>Detaches the active remote stream handle so a stop task can dispose it
    ''' only after LibVLC has stopped reading from it.</summary>
    Friend Function DetachRemoteStreamHandle() As IDisposable
        Dim handle As RemoteStreamHandle = remote_Stream_Handle
        remote_Stream_Handle = Nothing
        Return handle
    End Function

    ''' <summary>Disposes <paramref name="handle"/> after any in-flight LibVLC stop completes.</summary>
    Friend Sub DisposeRemoteStreamAfterPendingStop(handle As IDisposable)
        If handle Is Nothing Then Return
        Dim pending As Task = vlc_Pending_Stop
        If pending IsNot Nothing AndAlso Not pending.IsCompleted Then
            pending.ContinueWith(Sub(t) handle.Dispose(), TaskScheduler.Default)
        Else
            handle.Dispose()
        End If
    End Sub

    ''' <summary>Cancels any pending stream open and disposes the active handle immediately.
    ''' Callers must only invoke this once LibVLC has stopped.</summary>
    Friend Sub DisposeRemoteStreamNow()
        CancelRemoteStreamOpen()
        Dim handle As IDisposable = DetachRemoteStreamHandle()
        handle?.Dispose()
    End Sub

    ''' <summary>Releases any active or pending remote stream before switching to other media.
    ''' When LibVLC is playing, disposal is chained behind StopVlcPlaybackAsync's stop task.</summary>
    Friend Sub ReleaseRemoteStreamBeforeNextMedia()
        CancelRemoteStreamOpen()
        If remote_Stream_Handle Is Nothing Then Return
        If is_Vlc_Playing Then
            StopVlcPlaybackAsync()
        Else
            DisposeRemoteStreamAfterPendingStop(DetachRemoteStreamHandle())
        End If
    End Sub

    ''' <summary>
    ''' Opens a seekable remote read stream off the UI thread when <paramref name="filePath"/>
    ''' is eligible, bypassing EnsureEntryLocal and writing 0 bytes to remote-cache.
    ''' </summary>
    Friend Async Function TryPrepareRemoteStreamAsync(filePath As String) As Task(Of RemoteStreamPrepareOutcome)
        If text_As_Text_Path.Length > 0 AndAlso String.Equals(text_As_Text_Path, filePath, StringComparison.OrdinalIgnoreCase) Then
            Return RemoteStreamPrepareOutcome.NotEligible
        End If
        Dim session As ResourceSession = ActiveResourceSession()
        If Not RemoteStreamRules.ShouldStream(session, filePath) Then
            Return RemoteStreamPrepareOutcome.NotEligible
        End If

        Dim generation As Integer = media_Generation
        CancelRemoteStreamOpen()
        CloseDownloadQuestion()

        Dim cancel As New CancellationTokenSource()
        remote_Stream_Open_Cancel = cancel
        Dim deferCancelDispose As Boolean = False
        Dim watch As Diagnostics.Stopwatch = Diagnostics.Stopwatch.StartNew()
        Dim savedStatus As String = Nothing
        Dim openedStream As Stream = Nothing

        Try
            Dim token As CancellationToken = cancel.Token
            Dim entry As ResourceEntry = session.EntryAt(filePath)
            Dim totalBytes As Long = If(entry IsNot Nothing AndAlso entry.Length > 0, entry.Length, 0L)
            Dim openTask As Task(Of Stream) = Task.Run(
                Function() As Stream
                    Dim s As Stream = Nothing
                    If session.TryOpenReadStream(filePath, token, s) Then Return s
                    Return Nothing
                End Function)

            Dim frame As Integer = 0
            While Not openTask.IsCompleted
                If generation <> media_Generation OrElse session IsNot ActiveResourceSession() OrElse IsDisposed Then
                    cancel.Cancel()
                    Exit While
                End If
                If remote_Stream_Cancelled_By_User Is cancel Then Exit While
                If watch.ElapsedMilliseconds >= loading_Badge_Delay_Ms Then
                    If savedStatus Is Nothing Then savedStatus = ShowLoadingStatus(filePath)
                    If totalBytes <= 0 Then totalBytes = If(session.EntryAt(filePath)?.Length, 0L)
                    ShowLoadingBadge(filePath, totalBytes, watch.Elapsed, frame)
                    frame += 1
                End If
                Await Task.WhenAny(openTask, Task.Delay(loading_Badge_Frame_Ms))
            End While

            If Not openTask.IsCompleted Then
                deferCancelDispose = True
                openTask.ContinueWith(
                    Sub(t)
                        If t.Status = TaskStatus.RanToCompletion AndAlso t.Result IsNot Nothing Then
                            Try : t.Result.Dispose() : Catch : End Try
                        End If
                        cancel.Dispose()
                    End Sub,
                    TaskScheduler.Default)
                If remote_Stream_Cancelled_By_User Is cancel Then
                    ShowDownloadCancelled(filePath)
                    savedStatus = Nothing
                End If
                Return RemoteStreamPrepareOutcome.Cancelled
            End If

            openedStream = Await openTask
            If remote_Stream_Cancelled_By_User Is cancel Then
                openedStream?.Dispose()
                openedStream = Nothing
                ShowDownloadCancelled(filePath)
                savedStatus = Nothing
                Return RemoteStreamPrepareOutcome.Cancelled
            End If
            If generation <> media_Generation OrElse session IsNot ActiveResourceSession() OrElse IsDisposed Then
                openedStream?.Dispose()
                openedStream = Nothing
                Return RemoteStreamPrepareOutcome.Cancelled
            End If
            If openedStream Is Nothing Then
                AppFileLogger.WriteLine("Remote stream: open failed, falling back to download: " & ResourceDisplayName(filePath))
                Return RemoteStreamPrepareOutcome.FallbackToDownload
            End If

            Dim vlcInput As LibVLCSharp.Shared.StreamMediaInput
            Try
                vlcInput = New LibVLCSharp.Shared.StreamMediaInput(openedStream)
            Catch ex As Exception
                AppFileLogger.LogException("Remote stream: creating StreamMediaInput", ex)
                openedStream.Dispose()
                openedStream = Nothing
                Return RemoteStreamPrepareOutcome.FallbackToDownload
            End Try

            DisposeRemoteStreamAfterPendingStop(DetachRemoteStreamHandle())
            remote_Stream_Handle = New RemoteStreamHandle(filePath, openedStream, vlcInput)
            openedStream = Nothing
            Return RemoteStreamPrepareOutcome.Ready
        Catch ex As OperationCanceledException
            openedStream?.Dispose()
            openedStream = Nothing
            If remote_Stream_Cancelled_By_User Is cancel Then
                ShowDownloadCancelled(filePath)
                savedStatus = Nothing
            End If
            Return RemoteStreamPrepareOutcome.Cancelled
        Catch ex As Exception
            openedStream?.Dispose()
            openedStream = Nothing
            AppFileLogger.LogException("Remote stream: opening failed", ex)
            If generation <> media_Generation OrElse session IsNot ActiveResourceSession() OrElse IsDisposed Then
                Return RemoteStreamPrepareOutcome.Cancelled
            End If
            Return RemoteStreamPrepareOutcome.FallbackToDownload
        Finally
            If remote_Stream_Open_Cancel Is cancel Then
                remote_Stream_Open_Cancel = Nothing
                HideLoadingBadge()
                RestoreLoadingStatus(savedStatus)
            End If
            If remote_Stream_Cancelled_By_User Is cancel Then
                remote_Stream_Cancelled_By_User = Nothing
            End If
            If Not deferCancelDispose Then
                cancel.Dispose()
            End If
        End Try
    End Function

End Class
#End If
