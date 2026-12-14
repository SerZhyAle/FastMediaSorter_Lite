#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Threading

''' <summary>
''' Pure planning, sizing, and memory-budget rules for background folder resolution and multi-position
''' media preloading (FMSWIN-0791). Modern-only, shared with Lite.Tests.
''' </summary>
Friend Module BackgroundPreloadPlan

    Friend Const DefaultEnabled As Boolean = True
    Friend Const BufferSizeMin As Integer = 1
    Friend Const BufferSizeMax As Integer = 20
    Friend Const DefaultBufferSize As Integer = 6

    Friend Const MinMemoryBudgetBytes As Long = 64L * 1024L * 1024L
    Friend Const DefaultMemoryBudgetBytes As Long = 256L * 1024L * 1024L
    Friend Const MaxMemoryBudgetBytes As Long = 512L * 1024L * 1024L
    Friend Const BytesPerBufferedFile As Long = 48L * 1024L * 1024L

    Friend Const PaceDelayMs As Integer = 15
    Friend Const ForegroundYieldSliceMs As Integer = 25
    Friend Const HighMemoryLoadRatio As Double = 0.85R

    ''' <summary>
    ''' Computes the priority-ordered list of neighbor indices around <paramref name="currentIndex"/>
    ''' to preload in the background. Alternates forward and backward steps starting with the current
    ''' travel direction (<c>+1, -1, +2, -2, ...</c> or <c>-1, +1, -2, +2, ...</c> when going backwards),
    ''' wrapping modulo <paramref name="totalCount"/> and never emitting duplicates or the current index.
    ''' </summary>
    Friend Function BuildTargetIndices(currentIndex As Integer, totalCount As Integer, bufferSize As Integer,
                                       backwards As Boolean, isRandomMode As Boolean) As List(Of Integer)
        Dim result As New List(Of Integer)()
        If totalCount <= 1 OrElse bufferSize <= 0 OrElse isRandomMode Then Return result

        Dim at As Integer = Math.Min(Math.Max(currentIndex, 0), totalCount - 1)
        Dim limit As Integer = Math.Min(bufferSize, totalCount - 1)
        Dim seen As New HashSet(Of Integer)()
        seen.Add(at)

        Dim primarySign As Integer = If(backwards, -1, 1)
        Dim secondarySign As Integer = -primarySign

        For stepDist As Integer = 1 To totalCount - 1
            If result.Count >= limit Then Exit For

            Dim primaryIdx As Integer = WrapIndex(at + primarySign * stepDist, totalCount)
            If seen.Add(primaryIdx) Then
                result.Add(primaryIdx)
                If result.Count >= limit Then Exit For
            End If

            Dim secondaryIdx As Integer = WrapIndex(at + secondarySign * stepDist, totalCount)
            If seen.Add(secondaryIdx) Then
                result.Add(secondaryIdx)
            End If
        Next

        Return result
    End Function

    Private Function WrapIndex(index As Integer, totalCount As Integer) As Integer
        Dim m As Integer = index Mod totalCount
        If m < 0 Then m += totalCount
        Return m
    End Function

    ''' <summary>
    ''' Entry capacity for <see cref="MediaCache"/>: keeps the default 5 when disabled, or
    ''' <c>clampedBufferSize + 2</c> (at least 5) so all buffered neighbors plus recently left frames fit.
    ''' </summary>
    Friend Function ComputeCacheCapacity(preloadEnabled As Boolean, bufferSize As Integer) As Integer
        If Not preloadEnabled Then Return MediaCache.DefaultCapacity
        Dim clamped As Integer = Math.Min(BufferSizeMax, Math.Max(BufferSizeMin, bufferSize))
        Return Math.Max(MediaCache.DefaultCapacity, clamped + 2)
    End Function

    ''' <summary>
    ''' Pixel-byte memory ceiling for <see cref="MediaCache"/>, bounded between 64 MB and 512 MB and
    ''' capped at 1/8 of <paramref name="totalAvailableMemoryBytes"/> when known.
    ''' </summary>
    Friend Function ComputeMemoryBudgetBytes(bufferSize As Integer, totalAvailableMemoryBytes As Long) As Long
        Dim clamped As Integer = Math.Min(BufferSizeMax, Math.Max(BufferSizeMin, bufferSize))
        Dim desired As Long = Math.Min(MaxMemoryBudgetBytes,
                                       Math.Max(DefaultMemoryBudgetBytes, CLng(clamped) * BytesPerBufferedFile))
        If totalAvailableMemoryBytes <= 0 Then Return desired
        Dim ramShare As Long = Math.Max(MinMemoryBudgetBytes, totalAvailableMemoryBytes \ 8L)
        Return Math.Max(MinMemoryBudgetBytes, Math.Min(desired, ramShare))
    End Function

    ''' <summary>
    ''' True when system/GC memory load has reached or exceeded 85% of the high-memory load threshold.
    ''' </summary>
    Friend Function IsMemoryPressureHigh(memoryLoadBytes As Long, highMemoryLoadThresholdBytes As Long) As Boolean
        If highMemoryLoadThresholdBytes <= 0 Then Return False
        Return (CDbl(memoryLoadBytes) / CDbl(highMemoryLoadThresholdBytes)) >= HighMemoryLoadRatio
    End Function

    ''' <summary>
    ''' Locates <paramref name="anchorPath"/> in <paramref name="paths"/> (exact ordinal match first,
    ''' then case-insensitive ordinal). Returns -1 if absent.
    ''' </summary>
    Friend Function FindAnchorIndex(paths As IList(Of String), anchorPath As String) As Integer
        If paths Is Nothing OrElse String.IsNullOrEmpty(anchorPath) Then Return -1
        For i As Integer = 0 To paths.Count - 1
            If String.Equals(paths(i), anchorPath, StringComparison.Ordinal) Then Return i
        Next
        For i As Integer = 0 To paths.Count - 1
            If String.Equals(paths(i), anchorPath, StringComparison.OrdinalIgnoreCase) Then Return i
        Next
        Return -1
    End Function

End Module

''' <summary>
''' Thread-safe single-claim handoff box between a background worker and the UI thread. Whoever
''' loses the claim (or runs cleanup if the UI never executes the continuation) sees <c>Nothing</c>,
''' while the winner owns and disposes the payload.
''' </summary>
Friend NotInheritable Class OneShotDelivery(Of T As Class)

    Private _value As T

    Friend Sub New(value As T)
        _value = value
    End Sub

    Friend Function TryClaim() As T
        Return Interlocked.Exchange(_value, Nothing)
    End Function

End Class
#End If
