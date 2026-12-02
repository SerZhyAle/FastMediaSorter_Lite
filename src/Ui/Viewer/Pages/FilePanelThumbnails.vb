#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Runtime.InteropServices
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports Gdi = System.Drawing
Imports GdiImaging = System.Drawing.Imaging

''' <summary>The pictures of the tiles of window <c>files</c> (slice 23-R), over the existing thumbnail pipeline:
''' <see cref="ThumbnailService"/> on the STA workers of <see cref="PanelThumbnailLoader"/>. A picture is made and
''' converted on a worker, kept frozen under a byte budget, and never started once nobody waits for it. Nothing here
''' blocks the UI thread.</summary>
Friend NotInheritable Class FilePanelThumbnails
    Implements IDisposable

    Private Const MemoryBudgetBytes As Long = 96L * 1024L * 1024L

    Private ReadOnly _host As IViewerFileHost
    Private ReadOnly _sample As Func(Of PanelFileRow, Integer, ImageSource)
    Private ReadOnly _gate As New Object()
    ' All by the row's identity, compared exactly: two remote names that differ only by case are two pictures.
    Private ReadOnly _waiting As New Dictionary(Of String, Job)(StringComparer.Ordinal)
    Private ReadOnly _askedKeys As New Dictionary(Of String, String)(StringComparer.Ordinal)
    ' By the picture's key: identity, size and the file's version.
    Private ReadOnly _kept As New Dictionary(Of String, LinkedListNode(Of Picture))(StringComparer.Ordinal)
    Private ReadOnly _recent As New LinkedList(Of Picture)()
    Private ReadOnly _none As New HashSet(Of String)(StringComparer.Ordinal)

    Private _loader As PanelThumbnailLoader
    Private _loaderPx As Integer
    Private _generation As Integer
    Private _sequence As Long
    Private _keptBytes As Long
    Private _disposed As Boolean

    Friend Sub New(host As IViewerFileHost)
        _host = host
    End Sub

    ''' <summary>For a scene of the layout probe: every picture is generated in memory and no file is read.</summary>
    Friend Sub New(host As IViewerFileHost, sample As Func(Of PanelFileRow, Integer, ImageSource))
        Me.New(host)
        _sample = sample
    End Sub

    Friend ReadOnly Property IsDisposed As Boolean
        Get
            SyncLock _gate
                Return _disposed
            End SyncLock
        End Get
    End Property

    ''' <summary>The rows somebody is waiting for now.</summary>
    Friend ReadOnly Property WaitingCount As Integer
        Get
            SyncLock _gate
                Return _waiting.Count
            End SyncLock
        End Get
    End Property

    ''' <summary>The picture of a row, or Nothing when there is none to show; cancelled when the cell leaves.</summary>
    ''' <param name="edge">The edge the list draws at: the picture is never made smaller than the chosen size or it.</param>
    Friend Function ImageAsync(row As PanelFileRow, edge As Integer, ct As CancellationToken) As Task(Of ImageSource)
        If row Is Nothing OrElse Not row.AllowThumbnail Then Return NoImage()
        If ct.IsCancellationRequested Then Return Task.FromCanceled(Of ImageSource)(ct)
        Dim prefs As ModernViewerPreferences = Preferences()
        Dim px As Integer = ModernViewerPreferences.SnapPanelThumbnailSize(Math.Max(ResolveSize(prefs), edge))
        Dim waiter As New TaskCompletionSource(Of ImageSource)(TaskCreationOptions.RunContinuationsAsynchronously)
        Dim identity As String = row.Identity
        SyncLock _gate
            If _disposed Then Return NoImage()
            If _sample IsNot Nothing Then Return Task.FromResult(_sample.Invoke(row, px))
            If row.Path.Length = 0 Then Return NoImage()

            Dim key As String = KeyOf(row, px)
            Dim made As ImageSource = Kept(key)
            If made IsNot Nothing Then Return Task.FromResult(made)
            If _none.Contains(key) Then Return NoImage()

            EnsureLoader(prefs, px)
            Dim job As Job = Nothing
            If Not _waiting.TryGetValue(identity, job) Then
                _sequence += 1
                job = New Job With {.Order = _sequence}
                _waiting(identity) = job
            End If
            job.Row = row
            job.Waiters.Add(waiter)
            _askedKeys(identity) = key
            _loader.SetWanted(Wanted())
        End SyncLock

        If ct.CanBeCanceled Then
            Dim registration As CancellationTokenRegistration = ct.Register(Sub() Withdraw(identity, waiter, ct))
            Dim unused As Task = waiter.Task.ContinueWith(Sub(done) registration.Unregister(), TaskScheduler.Default)
        End If
        Return waiter.Task
    End Function

    ''' <summary>The card side: the user's choice here, else the legacy card-size setting rounded to one of the four
    ''' tiers.</summary>
    Friend Shared Function ResolveSize(prefs As ModernViewerPreferences) As Integer
        Dim chosen As Integer = ModernViewerPreferences.SnapPanelThumbnailSize(prefs.PanelThumbnailSize)
        If chosen > 0 Then Return chosen
        Return ModernViewerPreferences.SnapPanelThumbnailSize(Math.Max(Picture_Box_Width_At_Panel, Picture_Box_Height_At_Panel))
    End Function

    ''' <summary>A frozen copy of the bitmap's pixels, usable on any thread. One copy of the locked bits: measured
    ''' faster than the road over a GDI handle, and it keeps the transparency. The bitmap stays the caller's.</summary>
    Friend Shared Function ToImageSource(bitmap As Gdi.Bitmap) As ImageSource
        If bitmap Is Nothing Then Throw New ArgumentNullException(NameOf(bitmap))
        Dim area As New Gdi.Rectangle(0, 0, bitmap.Width, bitmap.Height)
        Dim rowBytes As Integer = area.Width * 4
        Dim data As GdiImaging.BitmapData = bitmap.LockBits(area, GdiImaging.ImageLockMode.ReadOnly,
                                                           GdiImaging.PixelFormat.Format32bppPArgb)
        Try
            Dim source As BitmapSource
            If data.Stride >= rowBytes Then
                source = BitmapSource.Create(area.Width, area.Height, 96.0, 96.0, PixelFormats.Pbgra32, Nothing,
                                             data.Scan0, data.Stride * area.Height, data.Stride)
            Else
                ' A bottom-up bitmap: its rows are copied in screen order first.
                Dim pixels(rowBytes * area.Height - 1) As Byte
                For y As Integer = 0 To area.Height - 1
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), pixels, y * rowBytes, rowBytes)
                Next
                source = BitmapSource.Create(area.Width, area.Height, 96.0, 96.0, PixelFormats.Pbgra32, Nothing,
                                             pixels, rowBytes)
            End If
            source.Freeze()
            Return source
        Finally
            bitmap.UnlockBits(data)
        End Try
    End Function

    ''' <summary>The generated picture of a probe scene: a ramp whose third channel follows the row's name.</summary>
    Friend Shared Function SamplePicture(row As PanelFileRow, edge As Integer) As ImageSource
        Dim width As Integer = Math.Max(16, edge)
        Dim height As Integer = Math.Max(12, width * 3 \ 4)
        Dim shade As Integer = 0
        For Each letter As Char In row.Name
            shade = (shade * 31 + AscW(letter)) Mod 192
        Next
        Dim pixels(width * height * 4 - 1) As Byte
        For y As Integer = 0 To height - 1
            For x As Integer = 0 To width - 1
                Dim at As Integer = (y * width + x) * 4
                pixels(at) = CByte(x * 255 \ width)
                pixels(at + 1) = CByte(y * 255 \ height)
                pixels(at + 2) = CByte(shade + 32)
                pixels(at + 3) = Byte.MaxValue
            Next
        Next
        Dim source As BitmapSource = BitmapSource.Create(width, height, 96.0, 96.0, PixelFormats.Bgra32, Nothing,
                                                         pixels, width * 4)
        source.Freeze()
        Return source
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        Dim left As List(Of TaskCompletionSource(Of ImageSource))
        SyncLock _gate
            If _disposed Then Return
            _disposed = True
            left = _waiting.Values.SelectMany(Function(job) job.Waiters).ToList()
            _waiting.Clear()
            _askedKeys.Clear()
            _kept.Clear()
            _recent.Clear()
            _none.Clear()
            _keptBytes = 0
            ' Does not wait: a worker finishes the decode it is in, drops the result and ends.
            _loader?.Dispose()
            _loader = Nothing
        End SyncLock
        For Each waiter As TaskCompletionSource(Of ImageSource) In left
            waiter.TrySetResult(Nothing)
        Next
    End Sub

    Private Shared Function NoImage() As Task(Of ImageSource)
        Return Task.FromResult(Of ImageSource)(Nothing)
    End Function

    Private Function Preferences() As ModernViewerPreferences
        Return If(_host?.Preferences(), New ModernViewerPreferences())
    End Function

    Private Shared Function KeyOf(row As PanelFileRow, px As Integer) As String
        Return String.Join("|", px.ToString(CultureInfo.InvariantCulture),
                           row.Modified.Ticks.ToString(CultureInfo.InvariantCulture),
                           row.SizeBytes.ToString(CultureInfo.InvariantCulture), row.Identity)
    End Function

    ''' <summary>A loader renders at one size. A new size takes a new one, and whoever still waits moves to it.
    ''' Caller holds the gate.</summary>
    Private Sub EnsureLoader(prefs As ModernViewerPreferences, px As Integer)
        If _loader IsNot Nothing AndAlso _loaderPx = px Then Return
        _loader?.Dispose()
        _generation += 1
        _loaderPx = px
        For Each pair As KeyValuePair(Of String, Job) In _waiting
            _askedKeys(pair.Key) = KeyOf(pair.Value.Row, px)
        Next
        Dim mine As Integer = _generation
        _loader = New PanelThumbnailLoader(NewThumbnailService(prefs), px,
                                           Sub(identity, bitmap) Deliver(mine, identity, bitmap),
                                           comparer:=StringComparer.Ordinal)
    End Sub

    ''' <summary>The recipe the panel has always used: the disk cache, and an entry of an open archive is made to
    ''' exist by the viewer, on the worker.</summary>
    Private Function NewThumbnailService(prefs As ModernViewerPreferences) As ThumbnailService
        Dim host As IViewerFileHost = _host
        Dim maxEntry As Long = CLng(prefs.ArchiveMaxEntryMb) * 1024L * 1024L
        Dim maxCache As Long = CLng(prefs.ArchiveCacheMaxMb) * 1024L * 1024L
        Dim materialize As Func(Of String, Boolean) = Nothing
        If host IsNot Nothing Then materialize = Function(path) host.MaterializeForThumbnail(path, maxEntry, maxCache)
        Return New ThumbnailService(New ThumbnailCacheStore(ThumbnailCacheStore.DefaultDirectory(), prefs.PanelThumbCacheMb),
                                    materialize)
    End Function

    ''' <summary>The loader's queue, in the order the cells asked. Caller holds the gate.</summary>
    Private Function Wanted() As List(Of PanelFileRow)
        Return _waiting.Values.OrderBy(Function(job) job.Order).Select(Function(job) job.Row).ToList()
    End Function

    ''' <summary>On a loader thread.</summary>
    Private Sub Deliver(generation As Integer, identity As String, bitmap As Gdi.Bitmap)
        Dim made As ImageSource = Nothing
        Try
            If bitmap IsNot Nothing Then made = ToImageSource(bitmap)
        Catch ex As Exception
            AppFileLogger.LogException("Panel thumbnail conversion: " & identity, ex)
        Finally
            bitmap?.Dispose()
        End Try

        Dim job As Job = Nothing
        SyncLock _gate
            If _disposed OrElse generation <> _generation Then Return
            ' Kept also when the cell left while it was being made: the user may scroll back.
            Dim key As String = Nothing
            If _askedKeys.Remove(identity, key) Then
                If made Is Nothing Then _none.Add(key) Else Keep(key, made)
            End If
            _waiting.Remove(identity, job)
            _loader.SetWanted(Wanted())
        End SyncLock
        If job Is Nothing Then Return
        For Each waiter As TaskCompletionSource(Of ImageSource) In job.Waiters
            waiter.TrySetResult(made)
        Next
    End Sub

    Private Sub Withdraw(identity As String, waiter As TaskCompletionSource(Of ImageSource), ct As CancellationToken)
        SyncLock _gate
            Dim job As Job = Nothing
            If Not _disposed AndAlso _waiting.TryGetValue(identity, job) AndAlso job.Waiters.Remove(waiter) AndAlso
               job.Waiters.Count = 0 Then
                _waiting.Remove(identity)
                _loader?.SetWanted(Wanted())
            End If
        End SyncLock
        waiter.TrySetCanceled(ct)
    End Sub

    ''' <summary>The kept picture, marked as just used. Caller holds the gate.</summary>
    Private Function Kept(key As String) As ImageSource
        Dim node As LinkedListNode(Of Picture) = Nothing
        If Not _kept.TryGetValue(key, node) Then Return Nothing
        _recent.Remove(node)
        _recent.AddFirst(node)
        Return node.Value.Source
    End Function

    ''' <summary>The least recently used leave until the budget holds, never the one just added. Caller holds the
    ''' gate.</summary>
    Private Sub Keep(key As String, source As ImageSource)
        Dim old As LinkedListNode(Of Picture) = Nothing
        If _kept.TryGetValue(key, old) Then Drop(old)
        Dim bitmap As BitmapSource = TryCast(source, BitmapSource)
        Dim bytes As Long = If(bitmap Is Nothing, 0L, CLng(bitmap.PixelWidth) * bitmap.PixelHeight * 4L)
        _kept(key) = _recent.AddFirst(New Picture With {.Key = key, .Source = source, .Bytes = bytes})
        _keptBytes += bytes
        While _keptBytes > MemoryBudgetBytes AndAlso _recent.Count > 1
            Drop(_recent.Last)
        End While
    End Sub

    Private Sub Drop(node As LinkedListNode(Of Picture))
        _recent.Remove(node)
        _kept.Remove(node.Value.Key)
        _keptBytes -= node.Value.Bytes
    End Sub

    Private NotInheritable Class Job
        Friend Row As PanelFileRow
        Friend Order As Long
        Friend ReadOnly Waiters As New List(Of TaskCompletionSource(Of ImageSource))()
    End Class

    Private NotInheritable Class Picture
        Friend Key As String
        Friend Source As ImageSource
        Friend Bytes As Long
    End Class

End Class
#End If
