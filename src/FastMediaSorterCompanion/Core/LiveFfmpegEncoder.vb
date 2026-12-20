Option Strict On

Imports System.Diagnostics
Imports System.IO
Imports System.Threading

' Ticket 199 section 4: the encoder engine of the working assumption (Q199-1, candidate a) - FFmpeg as
' a child process fed raw PCM (and raw video, in the video modes) over pipes and writing ADTS or
' MPEG-TS to the hub. The pure argument builders are LiveFfmpegArgs (tested there); this wrapper is
' only the process, the stdin pipe and the stdout reader, and it exists once.
'
' Safety rule 3 (no recording): the child writes to the pipe only. Nothing here opens a file for
' writing, and the wrapper refuses to run a runtime that is not the shared pinned one
' (LiveFfmpegRuntime resolves it; the version pin and the SHA-256 are the viewer manager's).
'
' Stop discipline (acceptance 3): Stop() closes stdin (FFmpeg flushes and exits), waits briefly, kills
' the child when it lingers, and joins both reader threads - no process remains.

''' <summary>FFmpeg as the live-broadcast encoder, one instance per broadcast.</summary>
Friend NotInheritable Class LiveFfmpegEncoder
    Implements ILiveEncoder

    Private _process As Process
    Private _stdoutReader As Thread
    Private _audioPipe As System.IO.Pipes.NamedPipeServerStream
    Private _audioWriter As Thread
    Private _options As LiveEncoderOptions
    Private _output As Action(Of Byte())
    Private _mkvWriter As LiveMkvRawWriter
    Private _keyframeRequested As Integer
    Private _lastForcedTickMs As Long = Long.MinValue
    Private ReadOnly _stdinLock As New Object()
    Private _stopped As Boolean
    ' FMSWIN-0828: the tail of FFmpeg's stderr, kept for the one log line a death writes.
    Private _stderrTail As String = ""
    Private _endedNotified As Integer

    ''' <summary>FMSWIN-0828: the process died or its reader failed mid-broadcast; the argument is the
    ''' reason code "encoder-ended", never a sentence.</summary>
    Public Event Ended As Action(Of String) Implements ILiveEncoder.Ended

    Public Function Start(options As LiveEncoderOptions, output As Action(Of Byte()), ByRef reason As String) As Boolean Implements ILiveEncoder.Start
        If options Is Nothing OrElse output Is Nothing Then
            reason = "no options"
            Return False
        End If
        Dim ffmpegExe As String = LiveFfmpegRuntime.GetFfmpegPath()
        If ffmpegExe.Length = 0 Then
            reason = "ffmpeg runtime not downloaded"
            Return False
        End If

        Dim arguments As String
        If options.WithVideo AndAlso options.WithAudio Then
            ' The video modes feed raw frames on stdin and PCM through a named pipe the wrapper owns;
            ' the pipe path is passed to FFmpeg as the second input's file name.
            Dim pipeName As String = "fms-live-" & Guid.NewGuid().ToString("N")
            _audioPipe = New System.IO.Pipes.NamedPipeServerStream(pipeName, System.IO.Pipes.PipeDirection.Out, 1,
                                                                  System.IO.Pipes.PipeTransmissionMode.Byte,
                                                                  System.IO.Pipes.PipeOptions.Asynchronous)
            arguments = LiveFfmpegArgs.VideoToMpegts(options, "\\.\pipe\" & pipeName)
        ElseIf options.WithVideo Then
            arguments = LiveFfmpegArgs.VideoToMpegts(options, "")
        Else
            arguments = LiveFfmpegArgs.AudioToAdts(options)
        End If

        _options = options
        _output = output
        _mkvWriter = If(options.WithVideo, New LiveMkvRawWriter(options.EffectiveInputVideoWidth, options.EffectiveInputVideoHeight, options.VideoFps), Nothing)
        Interlocked.Exchange(_keyframeRequested, 0)
        _lastForcedTickMs = Long.MinValue

        Dim info As New ProcessStartInfo(ffmpegExe, arguments) With {
            .UseShellExecute = False,
            .RedirectStandardInput = True,
            .RedirectStandardOutput = True,
            .RedirectStandardError = True,
            .CreateNoWindow = True
        }
        Try
            _process = Process.Start(info)
            ' Drain stderr continuously: a full redirected pipe otherwise stalls the encoder.
            ' FMSWIN-0828: the drain keeps the tail as well, so a death can log what FFmpeg said.
            AddHandler _process.ErrorDataReceived, Sub(sender, e) OnStderrLine(e.Data)
            _process?.BeginErrorReadLine()
        Catch
            ' The window shows one sentence for EncoderUnavailable; the exception's own words go to
            ' the log, not to the user (APP-BEHAVIOUR rule 6).
            reason = "encoder process did not start"
            Return False
        End Try
        If _process Is Nothing Then
            reason = "ffmpeg did not start"
            Return False
        End If

        If _mkvWriter IsNot Nothing Then
            ' Write the Matroska EBML/Info/Tracks header up front so FFmpeg parses the video track and
            ' opens the audio named pipe immediately without waiting for the first captured frame.
            Try
                SyncLock _stdinLock
                    Dim stdin As Stream = _process?.StandardInput.BaseStream
                    If stdin IsNot Nothing Then
                        _mkvWriter.WriteHeader(stdin)
                        stdin.Flush()
                    End If
                End SyncLock
            Catch
            End Try
        End If

        _stdoutReader = New Thread(AddressOf ReadStdout) With {.IsBackground = True, .Name = "LiveFfmpegEncoder.stdout"}
        _stdoutReader.Start()

        If _audioPipe IsNot Nothing Then
            _audioWriter = New Thread(AddressOf ConnectAudioPipe) With {.IsBackground = True, .Name = "LiveFfmpegEncoder.audiopipe"}
            _audioWriter.Start()
        End If
        Return True
    End Function

    Public Sub RequestKeyframe() Implements ILiveEncoder.RequestKeyframe
        If _stopped OrElse _options Is Nothing OrElse Not _options.WithVideo Then Return
        Interlocked.Exchange(_keyframeRequested, 1)
    End Sub

    Public Sub WritePcm(chunk As LivePcmChunk) Implements ILiveEncoder.WritePcm
        If chunk Is Nothing OrElse chunk.Data Is Nothing OrElse chunk.Data.Length = 0 Then Return
        If _stopped Then Return
        Try
            If _options.WithVideo Then
                ' The video modes carry audio through the named pipe (a second stdin is not a thing).
                If _audioPipe IsNot Nothing AndAlso _audioPipe.IsConnected Then
                    _audioPipe.Write(chunk.Data, 0, chunk.Data.Length)
                    _audioPipe.Flush()
                End If
            Else
                Dim stdin As Stream = _process?.StandardInput.BaseStream
                stdin?.Write(chunk.Data, 0, chunk.Data.Length)
                stdin?.Flush()
            End If
        Catch
            ' The child died: the reader thread notices through the process exit and the controller's
            ' stop path cleans up. A dropped chunk is not worth an exception on the capture thread.
        End Try
    End Sub

    Public Sub WriteVideo(frame As LiveVideoFrame) Implements ILiveEncoder.WriteVideo
        If frame Is Nothing OrElse frame.Pixels Is Nothing OrElse frame.Pixels.Length = 0 Then Return
        If _stopped OrElse Not _options.WithVideo OrElse _mkvWriter Is Nothing Then Return
        Dim forceKeyframe As Boolean = False
        If Volatile.Read(_keyframeRequested) <> 0 Then
            Dim nowMs As Long = Environment.TickCount64
            If _lastForcedTickMs = Long.MinValue OrElse (nowMs - _lastForcedTickMs) >= LiveProducerContract.OnDemandKeyframeCooldownMs Then
                Interlocked.Exchange(_keyframeRequested, 0)
                _lastForcedTickMs = nowMs
                forceKeyframe = True
            End If
        End If
        Try
            SyncLock _stdinLock
                If _stopped Then Return
                Dim stdin As Stream = _process?.StandardInput.BaseStream
                If stdin Is Nothing Then Return
                _mkvWriter.WriteFrame(stdin, frame.Pixels, forceKeyframe)
                stdin.Flush()
            End SyncLock
        Catch
        End Try
    End Sub

    Public Sub [Stop]() Implements ILiveEncoder.Stop
        If _stopped Then Return
        _stopped = True
        Try
            ' Close stdin outside _stdinLock so a blocked WriteVideo on the capture thread never stalls Stop().
            _process?.StandardInput.Close()
        Catch
        End Try
        Try
            If _process IsNot Nothing AndAlso Not _process.WaitForExit(1500) Then
                _process.Kill()
            End If
        Catch
        End Try
        Try
            _audioPipe?.Dispose()
        Catch
        End Try
        Try
            _stdoutReader?.Join(1000)
        Catch
        End Try
        Try
            _process?.Dispose()
        Catch
        End Try
        _process = Nothing
        _audioPipe = Nothing
        _mkvWriter = Nothing
    End Sub

    Private Sub ReadStdout()
        Dim p As Process = _process
        If p Is Nothing Then Return
        ' FMSWIN-0828: the reader is the one place that learns the encoder is gone. Before it, the
        ' catch swallowed the death and the loop just ended - the page kept saying on air while no
        ' byte reached a listener. Now the reason (EOF or the failing read) goes to companion.log
        ' together with FFmpeg's own stderr, and ILiveEncoder.Ended tells the controller to stop.
        Dim endedDetail As String = ""
        Try
            Using stdout As Stream = p.StandardOutput.BaseStream
                Dim framer As New LiveEncodedFramer(_options.WithVideo)
                Dim buffer(16383) As Byte
                While Not _stopped
                    Dim read As Integer = stdout.Read(buffer, 0, buffer.Length)
                    If read <= 0 Then
                        endedDetail = "the process closed its output"
                        Exit While
                    End If
                    Dim data(read - 1) As Byte
                    Array.Copy(buffer, data, read)
                    Dim complete As Byte() = framer.Feed(data)
                    If complete.Length > 0 Then _output?.Invoke(complete)
                End While
            End Using
        Catch ex As Exception
            If Not _stopped Then
                AppFileLogger.LogException("Live broadcast: reading encoder output", ex)
                endedDetail = ex.GetType().Name
            End If
        End Try
        If Not _stopped Then NotifyEnded(endedDetail)
    End Sub

    ''' <summary>Keeps the last stretch of FFmpeg's stderr for the death log line; bounded so a chatty
    ''' failure cannot grow it for ever.</summary>
    Private Sub OnStderrLine(line As String)
        If String.IsNullOrEmpty(line) Then Return
        Dim tail As String = _stderrTail & line & Environment.NewLine
        If tail.Length > 2000 Then tail = tail.Substring(tail.Length - 2000)
        _stderrTail = tail
    End Sub

    ''' <summary>Writes the death with FFmpeg's own words to companion.log and raises
    ''' <see cref="Ended"/> once; the controller stops the broadcast through its ordinary stop.</summary>
    Private Sub NotifyEnded(detail As String)
        If Interlocked.Exchange(_endedNotified, 1) <> 0 Then Return
        Dim stderr As String = If(String.IsNullOrWhiteSpace(_stderrTail), "(no stderr output)", _stderrTail.TrimEnd())
        Try
            AppFileLogger.WriteLine("Live broadcast: the encoder ended on its own (" &
                                   If(String.IsNullOrEmpty(detail), "no detail", detail) & "). FFmpeg: " & stderr)
        Catch
        End Try
        RaiseEvent Ended("encoder-ended")
    End Sub

    ''' <summary>Waits for FFmpeg to connect to the audio pipe. The connect blocks until the child
    ''' opens its second input; if it never does, Stop() disposes the pipe and the wait ends.</summary>
    Private Sub ConnectAudioPipe()
        Try
            _audioPipe?.WaitForConnection()
        Catch
        End Try
    End Sub

End Class
