#If Not NETFRAMEWORK Then
Option Strict On

Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>
''' Random-access read source backing <see cref="RemoteBufferedReadStream"/>.
''' Kept free of transport dependencies so callers can back it with SFTP or in-memory test sources.
''' </summary>
Friend Interface IRandomAccessReadSource
    Inherits IDisposable

    ReadOnly Property Length As Long
    Function ReadAt(position As Long, buffer As Byte(), offset As Integer, count As Integer, ct As CancellationToken) As Integer
End Interface

''' <summary>
''' Thread-safe, seekable, read-only stream with a bounded in-memory read-ahead window (512 KiB default,
''' capped at 1 MiB) and zero disk caching. Designed for native media decoders (such as LibVLC) that read
''' and seek from background threads.
''' </summary>
Friend NotInheritable Class RemoteBufferedReadStream
    Inherits Stream

    Friend Const DefaultWindowSize As Integer = 512 * 1024
    Friend Const MaxWindowSize As Integer = 1024 * 1024

    Private ReadOnly read_Source As IRandomAccessReadSource
    Private ReadOnly total_Length As Long
    Private ReadOnly window_Buffer As Byte()
    Private ReadOnly stream_Cancellation As CancellationToken
    Private ReadOnly internal_Cts As CancellationTokenSource
    Private ReadOnly attached_Lease As IDisposable
    Private ReadOnly gate As New Object()

    Private stream_Position As Long
    Private window_Start As Long = -1
    Private window_Count As Integer
    Private disposed_Flag As Integer

    Friend Sub New(source As IRandomAccessReadSource,
                   Optional windowSize As Integer = DefaultWindowSize,
                   Optional cancellationToken As CancellationToken = Nothing,
                   Optional lease As IDisposable = Nothing)
        If source Is Nothing Then Throw New ArgumentNullException(NameOf(source))
        If windowSize < 1 Then Throw New ArgumentOutOfRangeException(NameOf(windowSize))
        Dim lengthValue As Long = source.Length
        If lengthValue < 0 Then Throw New ArgumentOutOfRangeException(NameOf(source), "Source length must be non-negative.")

        Dim effectiveWindow As Integer = Math.Min(windowSize, MaxWindowSize)
        read_Source = source
        total_Length = lengthValue
        window_Buffer = New Byte(effectiveWindow - 1) {}
        stream_Cancellation = cancellationToken
        internal_Cts = If(cancellationToken.CanBeCanceled,
                          CancellationTokenSource.CreateLinkedTokenSource(cancellationToken),
                          New CancellationTokenSource())
        attached_Lease = lease
    End Sub

    Friend Sub New(backingStream As Stream,
                   Optional lengthHint As Long = -1,
                   Optional windowSize As Integer = DefaultWindowSize,
                   Optional cancellationToken As CancellationToken = Nothing,
                   Optional lease As IDisposable = Nothing,
                   Optional leaveOpen As Boolean = False)
        Me.New(CreateStreamSource(backingStream, lengthHint, leaveOpen), windowSize, cancellationToken, lease)
    End Sub

    Private Shared Function CreateStreamSource(backingStream As Stream, lengthHint As Long, leaveOpen As Boolean) As IRandomAccessReadSource
        If backingStream Is Nothing Then Throw New ArgumentNullException(NameOf(backingStream))
        If Not backingStream.CanRead Then Throw New ArgumentException("Backing stream must be readable.", NameOf(backingStream))
        If Not backingStream.CanSeek Then Throw New ArgumentException("Backing stream must be seekable.", NameOf(backingStream))
        Dim effectiveLength As Long = If(lengthHint >= 0, lengthHint, backingStream.Length)
        Return New StreamRandomAccessReadSource(backingStream, effectiveLength, leaveOpen)
    End Function

    Public Overrides ReadOnly Property CanRead As Boolean
        Get
            Return Volatile.Read(disposed_Flag) = 0
        End Get
    End Property

    Public Overrides ReadOnly Property CanSeek As Boolean
        Get
            Return Volatile.Read(disposed_Flag) = 0
        End Get
    End Property

    Public Overrides ReadOnly Property CanWrite As Boolean
        Get
            Return False
        End Get
    End Property

    Public Overrides ReadOnly Property Length As Long
        Get
            Return total_Length
        End Get
    End Property

    Public Overrides Property Position As Long
        Get
            SyncLock gate
                If Volatile.Read(disposed_Flag) <> 0 Then Throw New ObjectDisposedException(NameOf(RemoteBufferedReadStream))
                Return stream_Position
            End SyncLock
        End Get
        Set(value As Long)
            Seek(value, SeekOrigin.Begin)
        End Set
    End Property

    Public Overrides Function Seek(offset As Long, origin As SeekOrigin) As Long
        SyncLock gate
            If Volatile.Read(disposed_Flag) <> 0 Then Throw New ObjectDisposedException(NameOf(RemoteBufferedReadStream))
            Dim target As Long
            Select Case origin
                Case SeekOrigin.Begin
                    target = offset
                Case SeekOrigin.Current
                    target = stream_Position + offset
                Case SeekOrigin.End
                    target = total_Length + offset
                Case Else
                    Throw New ArgumentOutOfRangeException(NameOf(origin))
            End Select
            If target < 0 Then Throw New IOException("Cannot seek before the start of the stream.")
            ' Seeking past EOF is legal on Stream and yields 0 bytes on Read (matching FdSecStream).
            stream_Position = target
            Return stream_Position
        End SyncLock
    End Function

    Public Overrides Function Read(buffer As Byte(), offset As Integer, count As Integer) As Integer
        ValidateReadArguments(buffer, offset, count)
        Return ReadCore(buffer, offset, count, CancellationToken.None)
    End Function

    Public Overrides Function ReadAsync(buffer As Byte(), offset As Integer, count As Integer, cancellationToken As CancellationToken) As Task(Of Integer)
        ValidateReadArguments(buffer, offset, count)
        If cancellationToken.IsCancellationRequested Then
            Return Task.FromCanceled(Of Integer)(cancellationToken)
        End If
        Return Task.Run(Function() ReadCore(buffer, offset, count, cancellationToken), cancellationToken)
    End Function

    Private Shared Sub ValidateReadArguments(buffer As Byte(), offset As Integer, count As Integer)
        If buffer Is Nothing Then Throw New ArgumentNullException(NameOf(buffer))
        If offset < 0 OrElse count < 0 OrElse count > buffer.Length - offset Then
            Throw New ArgumentOutOfRangeException(NameOf(count))
        End If
    End Sub

    Private Function ReadCore(buffer As Byte(), offset As Integer, count As Integer, callCt As CancellationToken) As Integer
        If Volatile.Read(disposed_Flag) <> 0 Then Throw New ObjectDisposedException(NameOf(RemoteBufferedReadStream))
        callCt.ThrowIfCancellationRequested()
        stream_Cancellation.ThrowIfCancellationRequested()
        If count = 0 Then Return 0

        Try
            SyncLock gate
                If Volatile.Read(disposed_Flag) <> 0 Then Throw New ObjectDisposedException(NameOf(RemoteBufferedReadStream))
                callCt.ThrowIfCancellationRequested()
                stream_Cancellation.ThrowIfCancellationRequested()
                internal_Cts.Token.ThrowIfCancellationRequested()

                If stream_Position >= total_Length Then Return 0

                Dim linkedCts As CancellationTokenSource = Nothing
                Dim effectiveCt As CancellationToken
                If callCt.CanBeCanceled Then
                    linkedCts = CancellationTokenSource.CreateLinkedTokenSource(internal_Cts.Token, callCt)
                    effectiveCt = linkedCts.Token
                Else
                    effectiveCt = internal_Cts.Token
                End If

                Try
                    Dim remaining As Integer = CInt(Math.Min(CLng(count), total_Length - stream_Position))
                    Dim written As Integer = 0
                    While written < remaining
                        If Volatile.Read(disposed_Flag) <> 0 Then Throw New ObjectDisposedException(NameOf(RemoteBufferedReadStream))
                        effectiveCt.ThrowIfCancellationRequested()

                        If window_Count > 0 AndAlso stream_Position >= window_Start AndAlso stream_Position < window_Start + window_Count Then
                            Dim inWindow As Integer = CInt(stream_Position - window_Start)
                            Dim take As Integer = Math.Min(remaining - written, window_Count - inWindow)
                            System.Buffer.BlockCopy(window_Buffer, inWindow, buffer, offset + written, take)
                            written += take
                            stream_Position += take
                        Else
                            Dim toRead As Integer = CInt(Math.Min(CLng(window_Buffer.Length), total_Length - stream_Position))
                            If toRead <= 0 Then Exit While
                            Dim readNow As Integer = read_Source.ReadAt(stream_Position, window_Buffer, 0, toRead, effectiveCt)
                            If readNow <= 0 Then
                                window_Start = -1
                                window_Count = 0
                                Exit While
                            End If
                            If readNow > toRead Then readNow = toRead
                            window_Start = stream_Position
                            window_Count = readNow
                        End If
                    End While
                    Return written
                Finally
                    linkedCts?.Dispose()
                End Try
            End SyncLock
        Catch ex As OperationCanceledException
            If Volatile.Read(disposed_Flag) <> 0 AndAlso
               Not callCt.IsCancellationRequested AndAlso
               Not stream_Cancellation.IsCancellationRequested Then
                Throw New ObjectDisposedException(NameOf(RemoteBufferedReadStream))
            End If
            Throw
        End Try
    End Function

    Public Overrides Sub Flush()
        ' Read-only stream: nothing to flush.
    End Sub

    Public Overrides Sub SetLength(value As Long)
        Throw New NotSupportedException("Remote buffered read stream is read-only.")
    End Sub

    Public Overrides Sub Write(buffer As Byte(), offset As Integer, count As Integer)
        Throw New NotSupportedException("Remote buffered read stream is read-only.")
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If Interlocked.Exchange(disposed_Flag, 1) = 0 Then
            ' Cancel outside gate first so any in-flight ReadAt unwinds without deadlock.
            Try
                internal_Cts.Cancel()
            Catch
            End Try

            SyncLock gate
                window_Start = -1
                window_Count = 0
                If disposing Then
                    Try
                        read_Source.Dispose()
                    Catch
                    End Try
                    Try
                        attached_Lease?.Dispose()
                    Catch
                    End Try
                    Try
                        internal_Cts.Dispose()
                    Catch
                    End Try
                End If
            End SyncLock
        End If
        MyBase.Dispose(disposing)
    End Sub

    Private NotInheritable Class StreamRandomAccessReadSource
        Implements IRandomAccessReadSource

        Private ReadOnly inner_Stream As Stream
        Private ReadOnly file_Length As Long
        Private ReadOnly leave_Open As Boolean
        Private disposed_Flag As Integer

        Friend Sub New(innerStream As Stream, fileLength As Long, leaveOpen As Boolean)
            inner_Stream = innerStream
            file_Length = fileLength
            leave_Open = leaveOpen
        End Sub

        Public ReadOnly Property Length As Long Implements IRandomAccessReadSource.Length
            Get
                Return file_Length
            End Get
        End Property

        Public Function ReadAt(position As Long, buffer As Byte(), offset As Integer, count As Integer, ct As CancellationToken) As Integer Implements IRandomAccessReadSource.ReadAt
            If Volatile.Read(disposed_Flag) <> 0 Then Throw New ObjectDisposedException(NameOf(StreamRandomAccessReadSource))
            ct.ThrowIfCancellationRequested()
            If position >= file_Length OrElse count <= 0 Then Return 0
            If inner_Stream.Position <> position Then
                inner_Stream.Seek(position, SeekOrigin.Begin)
            End If
            Return inner_Stream.Read(buffer, offset, count)
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            If Interlocked.Exchange(disposed_Flag, 1) = 0 Then
                If Not leave_Open Then
                    Try
                        inner_Stream.Dispose()
                    Catch
                    End Try
                End If
            End If
        End Sub
    End Class

End Class
#End If
