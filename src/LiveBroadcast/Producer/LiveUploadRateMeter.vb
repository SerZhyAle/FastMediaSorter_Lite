#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

' FMSWIN-0883: rolling outbound upload-rate meter for the live broadcast producer.
' Counts actual wire bytes written to streaming LAN/tunnel listeners and the sealed exchange relay
' upload over a 2-second sliding window (20 x 100 ms buckets, allocation-free, injected clock).
' Pure and thread-safe; nothing is written to disk.

Friend NotInheritable Class LiveUploadRateMeter

    Public Const WindowMs As Integer = 2000
    Private Const BucketMs As Integer = 100
    Private Const BucketCount As Integer = 20
    Private Const MinSpanMs As Long = 1000L

    Private Structure Bucket
        Public Slot As Long
        Public Bytes As Long
    End Structure

    Private ReadOnly _clockMs As Func(Of Long)
    Private ReadOnly _lock As New Object()
    Private ReadOnly _buckets(BucketCount - 1) As Bucket
    Private _firstSampleMs As Long = Long.MinValue
    Private _totalBytes As Long

    Public Sub New(Optional clockMs As Func(Of Long) = Nothing)
        _clockMs = If(clockMs, AddressOf DefaultClockMs)
        ClearBucketsLocked()
    End Sub

    Private Shared Function DefaultClockMs() As Long
        Return CLng((System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0) / CDbl(System.Diagnostics.Stopwatch.Frequency))
    End Function

    Public ReadOnly Property TotalBytes As Long
        Get
            SyncLock _lock
                Return _totalBytes
            End SyncLock
        End Get
    End Property

    ''' <summary>Records <paramref name="byteCount"/> wire bytes sent at the current clock reading.</summary>
    Public Sub Record(byteCount As Integer)
        If byteCount <= 0 Then Return
        Dim nowMs As Long = _clockMs.Invoke()
        Dim slot As Long = SlotOf(nowMs)
        Dim index As Integer = BucketIndex(slot)
        SyncLock _lock
            If _firstSampleMs = Long.MinValue OrElse nowMs < _firstSampleMs Then
                _firstSampleMs = nowMs
            End If
            If _buckets(index).Slot <> slot Then
                _buckets(index).Slot = slot
                _buckets(index).Bytes = 0L
            End If
            _buckets(index).Bytes += CLng(byteCount)
            _totalBytes += CLng(byteCount)
        End SyncLock
    End Sub

    ''' <summary>Measured outbound upload rate in bytes per second over the active sliding window,
    ''' decaying to 0 once no bytes have been sent for the window duration.</summary>
    Public Function BytesPerSecond() As Long
        Dim nowMs As Long = _clockMs.Invoke()
        Dim currentSlot As Long = SlotOf(nowMs)
        Dim minSlot As Long = currentSlot - BucketCount + 1
        Dim sum As Long = 0L
        Dim elapsedMs As Long
        SyncLock _lock
            If _firstSampleMs = Long.MinValue Then Return 0L
            For i As Integer = 0 To BucketCount - 1
                Dim s As Long = _buckets(i).Slot
                If s >= minSlot AndAlso s <= currentSlot Then
                    sum += _buckets(i).Bytes
                End If
            Next
            If sum <= 0L Then Return 0L
            elapsedMs = nowMs - _firstSampleMs
        End SyncLock
        If elapsedMs < MinSpanMs Then elapsedMs = MinSpanMs
        If elapsedMs > CLng(WindowMs) Then elapsedMs = CLng(WindowMs)
        Return CLng(Math.Round((sum * 1000.0) / CDbl(elapsedMs)))
    End Function

    Public Sub Reset()
        SyncLock _lock
            ClearBucketsLocked()
            _firstSampleMs = Long.MinValue
            _totalBytes = 0L
        End SyncLock
    End Sub

    Private Sub ClearBucketsLocked()
        For i As Integer = 0 To BucketCount - 1
            _buckets(i).Slot = Long.MinValue
            _buckets(i).Bytes = 0L
        Next
    End Sub

    Private Shared Function SlotOf(nowMs As Long) As Long
        If nowMs >= 0L Then Return nowMs \ CLng(BucketMs)
        Return CLng(Math.Floor(nowMs / CDbl(BucketMs)))
    End Function

    Private Shared Function BucketIndex(slot As Long) As Integer
        Dim r As Long = slot Mod CLng(BucketCount)
        If r < 0L Then r += CLng(BucketCount)
        Return CInt(r)
    End Function

End Class
#End If
