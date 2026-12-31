Option Strict On

Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Text
Imports System.Threading
Imports Sza.ClipboardGuard

' Spec 230 T-1 / FMSWIN-1427: the Windows clipboard behind a seam, delegating raw Win32 access,
' exchange read order, unmarked receive writes, drop-file construction, and line-end normalization
' to Sza.ClipboardGuard (CLIPBOARD-GUARD 0.13 section 8, items L-R; section 9, item S; section 10, items U-V;
' DEVICE-EXCHANGE section 22 items BU, CC):
'   - the clipboard is read and written through Sza.ClipboardGuard on a DEDICATED background thread,
'     never on the UI thread, and the caller waits for it under a bound: a program that holds the
'     clipboard, or a delay-rendered owner that never answers, ends in a sentence and an abandoned
'     thread, never in a frozen window (item N);
'   - ONE open per operation, with a bounded retry (12 x 15 ms from Win32Clipboard); the kind, the
'     size and the content (or the path) are read inside that one open and the clipboard is closed
'     BEFORE a byte goes to the network or to the disk (items B, N, O);
'   - the order of the kinds is the contract's: ONE regular file in a file drop, else an image (the
'     registered PNG format, else CF_DIBV5 or CF_DIB converted to PNG, each tried in turn), else
'     Unicode text; several files or a folder, and a file list that cannot be read, are refused;
'   - a received value is placed in one open-empty-set-close pass via ClipboardExchangeWriter, with
'     NO privacy marker: the person asked for it, and the Windows history may keep it (item Q);
'   - nothing here logs a value, a name or a path - the caller logs the kind and a size class only (item R).

''' <summary>What one read of the clipboard found.</summary>
Friend Enum ClipboardReadKind
    ''' <summary>Nothing the exchange can carry (no text, no image, no file).</summary>
    Empty = 0
    Text = 1
    Image = 2
    OneFile = 3
    ''' <summary>A file drop of several files or of a folder: refused with one sentence, nothing is sent.</summary>
    NotOneObject = 4
    ''' <summary>Another program held the clipboard for the whole bounded retry.</summary>
    Busy = 5
    ''' <summary>The read did not return within its bound (a delay-rendered owner that never answered).</summary>
    TimedOut = 6
    ''' <summary>The clipboard could not be read, or a file drop names a file that is not there.</summary>
    Failed = 7
    ''' <summary>A text or an image bigger than this program keeps in memory.</summary>
    TooLarge = 8
End Enum

''' <summary>What was read, without its words in any text a log could print.</summary>
Friend NotInheritable Class ClipboardSnapshot

    Public ReadOnly Kind As ClipboardReadKind
    ''' <summary>Text: UTF-8 without a BOM, line ends LF. Image: PNG bytes. Else Nothing.</summary>
    Public ReadOnly Content As Byte()
    ''' <summary>The file of <see cref="ClipboardReadKind.OneFile"/> (fully qualified). Else "".</summary>
    Public ReadOnly Path As String
    ''' <summary>The bytes that will be sent: the content's length, or the file's length.</summary>
    Public ReadOnly Size As Long

    Public Sub New(kind As ClipboardReadKind, Optional content As Byte() = Nothing, Optional path As String = "", Optional size As Long = 0)
        Me.Kind = kind
        Me.Content = content
        Me.Path = If(path, "")
        Me.Size = size
    End Sub

    Friend Shared Function OfKind(kind As ClipboardReadKind) As ClipboardSnapshot
        Return New ClipboardSnapshot(kind)
    End Function

    ''' <summary>The kind only - never the content and never the path.</summary>
    Public Overrides Function ToString() As String
        Return "ClipboardSnapshot " & Kind.ToString()
    End Function

End Class

Friend Enum ClipboardPlaceOutcome
    Placed = 0
    ''' <summary>Another program held the clipboard for the whole bounded retry.</summary>
    Busy = 1
    TimedOut = 2
    Failed = 3
End Enum

''' <summary>The clipboard as the exchange uses it. A test hands in a fake; production is <see cref="ClipboardWin32"/>.</summary>
Friend Interface IClipboardPort
    ''' <summary>Reads once. Never blocks the caller beyond the port's own bound.</summary>
    Function ReadAsync(ct As CancellationToken) As Task(Of ClipboardSnapshot)
    ''' <summary>Places text (UTF-8, line ends as given): one open-empty-set-close pass, CF_UNICODETEXT.</summary>
    Function PlaceTextAsync(utf8 As Byte(), ct As CancellationToken) As Task(Of ClipboardPlaceOutcome)
    ''' <summary>Places a PNG: the registered PNG format and CF_DIB, in one pass.</summary>
    Function PlaceImageAsync(png As Byte(), ct As CancellationToken) As Task(Of ClipboardPlaceOutcome)
    ''' <summary>Places one file as a file drop with the copy drop effect, in one pass.</summary>
    Function PlaceFileAsync(path As String, ct As CancellationToken) As Task(Of ClipboardPlaceOutcome)
End Interface

''' <summary>The line-end rules of item BX, in one place and free of Win32.</summary>
Friend NotInheritable Class ClipboardText

    Private Sub New()
    End Sub

    ''' <summary>CRLF and a bare CR become LF (the wire form).</summary>
    Public Shared Function ToLf(text As String) As String
        Return ClipboardExchangeReader.NormalizeLineEndsToLf(text)
    End Function

    ''' <summary>LF becomes CRLF (the Windows form); a CRLF already there is not doubled.</summary>
    Public Shared Function ToCrLf(text As String) As String
        Return ClipboardExchangeReader.NormalizeLineEndsToCrlf(text)
    End Function

    ''' <summary>The wire bytes of a text: LF line ends, UTF-8, no BOM.</summary>
    Public Shared Function ToWireBytes(text As String) As Byte()
        Return New UTF8Encoding(False).GetBytes(ToLf(text))
    End Function

End Class

''' <summary>DIB &lt;-&gt; PNG, free of the clipboard so a test can feed it bytes.</summary>
Friend NotInheritable Class ClipboardImages

    Private Sub New()
    End Sub

    Private Const BmpFileHeaderSize As Integer = 14

    ''' <summary>The PNG of a packed DIB (a CF_DIB or CF_DIBV5 payload), or Nothing when the bytes are not a bitmap this program can
    ''' decode.</summary>
    Public Shared Function DibToPng(dib As Byte()) As Byte()
        Try
            If dib Is Nothing OrElse dib.Length < 40 Then Return Nothing
            Dim headerSize As Integer = BitConverter.ToInt32(dib, 0)
            If headerSize < 40 OrElse headerSize > dib.Length Then Return Nothing
            Dim bitCount As Integer = BitConverter.ToInt16(dib, 14)
            Dim compression As Integer = BitConverter.ToInt32(dib, 16)
            Dim colorsUsed As Integer = BitConverter.ToInt32(dib, 32)
            Dim colors As Integer = colorsUsed
            If colors = 0 AndAlso bitCount > 0 AndAlso bitCount <= 8 Then colors = 1 << bitCount
            ' BI_BITFIELDS (3) and BI_ALPHABITFIELDS (6) with a plain 40-byte header carry the masks right after it.
            Dim masks As Integer = 0
            If headerSize = 40 AndAlso compression = 3 Then masks = 12
            If headerSize = 40 AndAlso compression = 6 Then masks = 16
            Dim offBits As Integer = BmpFileHeaderSize + headerSize + masks + colors * 4

            Using bmp As New MemoryStream(BmpFileHeaderSize + dib.Length)
                bmp.WriteByte(CByte(AscW("B"c)))
                bmp.WriteByte(CByte(AscW("M"c)))
                bmp.Write(BitConverter.GetBytes(BmpFileHeaderSize + dib.Length), 0, 4)
                bmp.Write(New Byte(3) {}, 0, 4)
                bmp.Write(BitConverter.GetBytes(offBits), 0, 4)
                bmp.Write(dib, 0, dib.Length)
                bmp.Position = 0
                Using decoded As Image = Image.FromStream(bmp, False, False)
                    Using png As New MemoryStream()
                        decoded.Save(png, ImageFormat.Png)
                        Return png.ToArray()
                    End Using
                End Using
            End Using
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is ExternalException OrElse TypeOf ex Is OutOfMemoryException OrElse TypeOf ex Is IOException
            Return Nothing
        End Try
    End Function

    ''' <summary>The packed DIB (what CF_DIB carries, no file header) of a PNG, or Nothing when the bytes are not an image.</summary>
    Public Shared Function PngToDib(png As Byte()) As Byte()
        Try
            If png Is Nothing OrElse png.Length = 0 Then Return Nothing
            Using source As New MemoryStream(png, False)
                Using decoded As Image = Image.FromStream(source, False, False)
                    Using canvas As New Bitmap(decoded.Width, decoded.Height, PixelFormat.Format32bppArgb)
                        Using g As Graphics = Graphics.FromImage(canvas)
                            g.DrawImage(decoded, 0, 0, decoded.Width, decoded.Height)
                        End Using
                        Using bmp As New MemoryStream()
                            canvas.Save(bmp, ImageFormat.Bmp)
                            Dim all As Byte() = bmp.ToArray()
                            If all.Length <= BmpFileHeaderSize Then Return Nothing
                            Dim dib(all.Length - BmpFileHeaderSize - 1) As Byte
                            Buffer.BlockCopy(all, BmpFileHeaderSize, dib, 0, dib.Length)
                            Return dib
                        End Using
                    End Using
                End Using
            End Using
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is ExternalException OrElse TypeOf ex Is OutOfMemoryException OrElse TypeOf ex Is IOException
            Return Nothing
        End Try
    End Function

    ''' <summary>True when the bytes start with the PNG signature.</summary>
    Public Shared Function LooksLikePng(bytes As Byte()) As Boolean
        If bytes Is Nothing OrElse bytes.Length < 8 Then Return False
        Return bytes(0) = &H89 AndAlso bytes(1) = &H50 AndAlso bytes(2) = &H4E AndAlso bytes(3) = &H47 AndAlso
               bytes(4) = &HD AndAlso bytes(5) = &HA AndAlso bytes(6) = &H1A AndAlso bytes(7) = &HA
    End Function

End Class

''' <summary>The formats of one open clipboard, one at a time: the pure seam of the image-else-text decision
''' (<see cref="ClipboardWin32.ReadImageOrText"/>), so a fake clipboard can prove it without Win32.</summary>
Friend Interface IClipboardFormatSource
    ''' <summary>True when the format is listed.</summary>
    Function IsAvailable(format As UInteger) As Boolean
    ''' <summary>A copy of the format's block, or Nothing when it cannot be read; <paramref name="tooLarge"/> past the memory bound.</summary>
    Function Read(format As UInteger, ByRef tooLarge As Boolean) As Byte()
End Interface

''' <summary>The production port: Sza.ClipboardGuard Win32 access on a dedicated thread, under a bound.</summary>
Friend NotInheritable Class ClipboardWin32
    Implements IClipboardPort

    ''' <summary>The bounded retry of CLIPBOARD-GUARD item B: 12 attempts, 15 ms apart.</summary>
    Friend Const OpenAttempts As Integer = Win32Clipboard.OpenRetryCount
    Friend Const OpenPauseMs As Integer = Win32Clipboard.OpenRetryDelayMs

    ''' <summary>How long a read waits before it is abandoned: the 5 seconds of CLIPBOARD-GUARD item N.</summary>
    Friend Const ReadBoundSeconds As Integer = 5

    ''' <summary>The most a text or an image is kept in memory (a file is streamed from the disk and has no such bound).</summary>
    Friend Const MaxInMemoryBytes As Long = 256L * 1024L * 1024L

    ''' <summary>Pass-through file cap for <see cref="ClipboardExchangeReader.Read"/> so streamed files are judged later by
    ''' <see cref="ClipboardExchange"/> while avoiding overflow in the library's UTF-16 byte limit calculation.</summary>
    Private Const MaxFilePassThroughBytes As Long = 1L << 50

    Private ReadOnly _readBound As TimeSpan
    Private ReadOnly _placeBound As TimeSpan

    Public Sub New(Optional readBound As TimeSpan = Nothing, Optional placeBound As TimeSpan = Nothing)
        _readBound = If(readBound > TimeSpan.Zero, readBound, TimeSpan.FromSeconds(ReadBoundSeconds))
        _placeBound = If(placeBound > TimeSpan.Zero, placeBound, TimeSpan.FromSeconds(8))
    End Sub

    ' --- the port -------------------------------------------------------------------------------------------

    Public Async Function ReadAsync(ct As CancellationToken) As Task(Of ClipboardSnapshot) Implements IClipboardPort.ReadAsync
        Return Await RunBoundedAsync(Function() ReadNow(), ClipboardSnapshot.OfKind(ClipboardReadKind.TimedOut), _readBound, ct).ConfigureAwait(False)
    End Function

    Public Async Function PlaceTextAsync(utf8 As Byte(), ct As CancellationToken) As Task(Of ClipboardPlaceOutcome) Implements IClipboardPort.PlaceTextAsync
        Dim data As Byte() = If(utf8, Array.Empty(Of Byte)())
        Return Await RunBoundedAsync(Function() PlaceNow(ClipboardExchangeKind.Text, data, Nothing, Nothing),
                                     ClipboardPlaceOutcome.TimedOut, _placeBound, ct).ConfigureAwait(False)
    End Function

    Public Async Function PlaceImageAsync(png As Byte(), ct As CancellationToken) As Task(Of ClipboardPlaceOutcome) Implements IClipboardPort.PlaceImageAsync
        Return Await RunBoundedAsync(
            Function()
                Dim dib As Byte() = ClipboardImages.PngToDib(png)
                If dib Is Nothing Then Return ClipboardPlaceOutcome.Failed
                Return PlaceNow(ClipboardExchangeKind.Image, png, dib, Nothing)
            End Function, ClipboardPlaceOutcome.TimedOut, _placeBound, ct).ConfigureAwait(False)
    End Function

    Public Async Function PlaceFileAsync(path As String, ct As CancellationToken) As Task(Of ClipboardPlaceOutcome) Implements IClipboardPort.PlaceFileAsync
        Return Await RunBoundedAsync(
            Function()
                Dim full As String
                Try
                    full = System.IO.Path.GetFullPath(path)
                Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse TypeOf ex Is PathTooLongException
                    Return ClipboardPlaceOutcome.Failed
                End Try
                Return PlaceNow(ClipboardExchangeKind.File, Nothing, Nothing, full)
            End Function, ClipboardPlaceOutcome.TimedOut, _placeBound, ct).ConfigureAwait(False)
    End Function

    ''' <summary>
    ''' Runs <paramref name="work"/> on a thread of its own and waits for it under <paramref name="bound"/>. A thread that
    ''' does not return (a clipboard owner that never renders) is abandoned - it is a background thread, so it ends the
    ''' process nowhere - and <paramref name="whenLate"/> is the answer. The pool is not used: a few such threads must not be
    ''' able to starve it.
    ''' </summary>
    Private Shared Async Function RunBoundedAsync(Of T)(work As Func(Of T), whenLate As T, bound As TimeSpan, ct As CancellationToken) As Task(Of T)
        Dim done As New TaskCompletionSource(Of T)(TaskCreationOptions.RunContinuationsAsynchronously)
        Dim worker As New Thread(
            Sub()
                Try
                    done.TrySetResult(work())
                Catch ex As Exception
                    ' Never an exception text into a log from here; the outcome says "late/failed" through the default.
                    done.TrySetResult(whenLate)
                End Try
            End Sub) With {.IsBackground = True, .Name = "FMS clipboard"}
        worker.Start()
        Using cancelTimer As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct)
            Dim timer As Task = Task.Delay(bound, cancelTimer.Token)
            Dim first As Task = Await Task.WhenAny(done.Task, timer).ConfigureAwait(False)
            If first Is done.Task Then
                cancelTimer.Cancel()
                Return Await done.Task.ConfigureAwait(False)
            End If
            ' Cancelled by the person, not timed out: the coordinator turns this into the Cancelled sentence.
            ct.ThrowIfCancellationRequested()
        End Using
        Return whenLate
    End Function

    ' --- reading (runs on the worker thread) ----------------------------------------------------------------

    Private Shared Function ReadNow() As ClipboardSnapshot
        Return ReadFrom(Win32Clipboard.Default)
    End Function

    ''' <summary>The exchange read over any clipboard, so the catalog vectors run the production path without Win32.</summary>
    Friend Shared Function ReadFrom(clipboard As IClipboardReader,
                                    Optional maxInMemoryBytes As Long = MaxInMemoryBytes) As ClipboardSnapshot
        Dim reader As New CappedClipboardReader(clipboard, maxInMemoryBytes)
        Dim result As ClipboardOperationResult(Of ClipboardExchangePayload) =
            ClipboardExchangeReader.Read(reader, MaxFilePassThroughBytes, New GdiImageCodec(), ClipboardFormatIds.Win32)
        If Not result.Succeeded Then
            Return ClipboardSnapshot.OfKind(ReadKindOf(result.FailureReason))
        End If
        Dim payload As ClipboardExchangePayload = result.Value
        Select Case payload.Kind
            Case ClipboardExchangeKind.File
                Try
                    Return New ClipboardSnapshot(ClipboardReadKind.OneFile, Nothing, Path.GetFullPath(payload.FilePath), payload.ClearSize)
                Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse TypeOf ex Is PathTooLongException
                    Return ClipboardSnapshot.OfKind(ClipboardReadKind.Failed)
                End Try
            Case ClipboardExchangeKind.Image
                If payload.ClearSize > maxInMemoryBytes Then Return ClipboardSnapshot.OfKind(ClipboardReadKind.TooLarge)
                Return New ClipboardSnapshot(ClipboardReadKind.Image, payload.Bytes, "", payload.ClearSize)
            Case ClipboardExchangeKind.Text
                If payload.ClearSize > maxInMemoryBytes Then Return ClipboardSnapshot.OfKind(ClipboardReadKind.TooLarge)
                Return New ClipboardSnapshot(ClipboardReadKind.Text, payload.Bytes, "", payload.ClearSize)
            Case Else
                Return ClipboardSnapshot.OfKind(ClipboardReadKind.Empty)
        End Select
    End Function

    Private Shared Function ReadKindOf(reason As ClipboardFailureReason) As ClipboardReadKind
        Select Case reason
            Case ClipboardFailureReason.ClipboardBusy
                Return ClipboardReadKind.Busy
            Case ClipboardFailureReason.SeveralObjects
                Return ClipboardReadKind.NotOneObject
            Case ClipboardFailureReason.OverCap
                Return ClipboardReadKind.TooLarge
            Case ClipboardFailureReason.NothingToSend
                Return ClipboardReadKind.Empty
            Case Else
                Return ClipboardReadKind.Failed
        End Select
    End Function

    ''' <summary>
    ''' CLIPBOARD-GUARD 0.12 item S (the read order of DEVICE-EXCHANGE item CB), as a pure decision over a format source:
    ''' delegates to <see cref="ClipboardExchangeReader.Read"/> without touching Win32. The kind is decided by the first
    ''' format that is PRESENT and that decision is final: a picture that is listed but cannot be read (a NULL block, bytes
    ''' that are not a PNG and no DIB behind them) fails the read, and the text beside it is never read or sent in its place.
    ''' Returns a snapshot only when the read already has its answer (too large, failed); else Nothing with the bytes set.
    ''' </summary>
    Friend Shared Function ReadImageOrText(source As IClipboardFormatSource, pngFormat As UInteger,
                                           ByRef pngBytes As Byte(), ByRef dibBytes As Byte(), ByRef textBytes As Byte()) As ClipboardSnapshot
        Dim reader As New FormatSourceReader(source)
        Dim codec As New CapturingImageCodec()
        Dim formats As New ClipboardFormatIds(0UI, 0UI, 0UI, 0UI, 0UI, 0UI, pngFormat)
        Dim result As ClipboardOperationResult(Of ClipboardExchangePayload) =
            ClipboardExchangeReader.Read(reader, MaxFilePassThroughBytes, codec, formats)
        If result.Succeeded Then
            If result.Value.Kind = ClipboardExchangeKind.Image AndAlso result.Value.SourceFormat = ClipboardSourceFormat.Png Then
                pngBytes = result.Value.Bytes
                Return Nothing
            End If
            If result.Value.Kind = ClipboardExchangeKind.Text Then
                textBytes = reader.LastTextBytes
                Return Nothing
            End If
            Return Nothing
        End If
        If result.FailureReason = ClipboardFailureReason.OverCap Then Return ClipboardSnapshot.OfKind(ClipboardReadKind.TooLarge)
        If codec.FirstDib IsNot Nothing AndAlso
           (result.FailureReason = ClipboardFailureReason.Unconvertible OrElse result.FailureReason = ClipboardFailureReason.OwnerDidNotRender) Then
            dibBytes = codec.FirstDib
            Return Nothing
        End If
        If result.FailureReason = ClipboardFailureReason.Unconvertible OrElse result.FailureReason = ClipboardFailureReason.OwnerDidNotRender Then
            Return ClipboardSnapshot.OfKind(ClipboardReadKind.Failed)
        End If
        Return Nothing
    End Function

    ''' <summary>Caps non-file clipboard reads at <see cref="MaxInMemoryBytes"/> while leaving <c>CF_HDROP</c> uncapped.</summary>
    Private NotInheritable Class CappedClipboardReader
        Implements IClipboardReader

        Private ReadOnly _inner As IClipboardReader
        Private ReadOnly _maxInMemoryBytes As Long

        Public Sub New(inner As IClipboardReader, maxInMemoryBytes As Long)
            _inner = inner
            _maxInMemoryBytes = maxInMemoryBytes
        End Sub

        Public Function Open() As Boolean Implements IClipboardSession.Open
            Return _inner.Open()
        End Function

        Public Sub Close() Implements IClipboardSession.Close
            _inner.Close()
        End Sub

        Public Function Sequence() As UInteger Implements IClipboardSession.Sequence
            Return _inner.Sequence()
        End Function

        Public Function CountFormats() As Integer Implements IClipboardReader.CountFormats
            Return _inner.CountFormats()
        End Function

        Public Function IsAvailable(format As UInteger) As Boolean Implements IClipboardReader.IsAvailable
            Return _inner.IsAvailable(format)
        End Function

        Public Function Read(format As UInteger, maxBytes As Integer, ByRef data As Byte()) As ClipboardReadStatus Implements IClipboardReader.Read
            Dim effectiveMax As Integer = If(format = ClipboardFormats.CfHDrop,
                                             maxBytes,
                                             CInt(Math.Min(Math.Max(0L, CLng(maxBytes)), _maxInMemoryBytes)))
            Return _inner.Read(format, effectiveMax, data)
        End Function
    End Class

    ''' <summary>Adapts <see cref="IClipboardFormatSource"/> to <see cref="IClipboardReader"/> for <see cref="ReadImageOrText"/>.</summary>
    Private NotInheritable Class FormatSourceReader
        Implements IClipboardReader

        Private ReadOnly _source As IClipboardFormatSource
        Public LastTextBytes As Byte()

        Public Sub New(source As IClipboardFormatSource)
            _source = source
        End Sub

        Public Function Open() As Boolean Implements IClipboardSession.Open
            Return True
        End Function

        Public Sub Close() Implements IClipboardSession.Close
        End Sub

        Public Function Sequence() As UInteger Implements IClipboardSession.Sequence
            Return 0UI
        End Function

        Public Function CountFormats() As Integer Implements IClipboardReader.CountFormats
            Return 0
        End Function

        Public Function IsAvailable(format As UInteger) As Boolean Implements IClipboardReader.IsAvailable
            If format = ClipboardFormats.CfHDrop Then Return False
            Return _source.IsAvailable(format)
        End Function

        Public Function Read(format As UInteger, maxBytes As Integer, ByRef data As Byte()) As ClipboardReadStatus Implements IClipboardReader.Read
            Dim tooLarge As Boolean = False
            Dim bytes As Byte() = _source.Read(format, tooLarge)
            If tooLarge Then
                data = Nothing
                Return ClipboardReadStatus.TooLarge
            End If
            If bytes Is Nothing Then
                data = Nothing
                Return ClipboardReadStatus.Failed
            End If
            If bytes.Length = 0 Then
                data = Nothing
                Return ClipboardReadStatus.Empty
            End If
            If format = ClipboardFormats.CfUnicodeText Then LastTextBytes = bytes
            data = bytes
            Return ClipboardReadStatus.Ok
        End Function
    End Class

    ''' <summary>Validates PNG via <see cref="ClipboardImageCodec.Default"/> and converts DIBs via GDI+ <see cref="ClipboardImages.DibToPng"/>.</summary>
    Private NotInheritable Class GdiImageCodec
        Implements IClipboardImageCodec

        Public Function IsValidPng(png As Byte()) As Boolean Implements IClipboardImageCodec.IsValidPng
            Return ClipboardImageCodec.Default.IsValidPng(png)
        End Function

        Public Function DibToPng(dib As Byte()) As Byte() Implements IClipboardImageCodec.DibToPng
            Return ClipboardImages.DibToPng(dib)
        End Function
    End Class

    ''' <summary>Checks PNG signature only and captures the first DIB for deferred conversion in <see cref="Build"/>.</summary>
    Private NotInheritable Class CapturingImageCodec
        Implements IClipboardImageCodec

        Public FirstDib As Byte()

        Public Function IsValidPng(png As Byte()) As Boolean Implements IClipboardImageCodec.IsValidPng
            Return ClipboardImages.LooksLikePng(png)
        End Function

        Public Function DibToPng(dib As Byte()) As Byte() Implements IClipboardImageCodec.DibToPng
            If FirstDib Is Nothing Then FirstDib = dib
            Return Nothing
        End Function
    End Class

    ''' <summary>The snapshot of what one open copied, built after the close. A DIB that does not convert to PNG fails the read
    ''' (CLIPBOARD-GUARD 0.12 item S): the text beside it was never read, so it cannot be sent in its place.</summary>
    Friend Shared Function Build(png As Byte(), dib As Byte(), textBytes As Byte()) As ClipboardSnapshot
        If png IsNot Nothing Then
            Return New ClipboardSnapshot(ClipboardReadKind.Image, png, "", png.LongLength)
        End If
        If dib IsNot Nothing Then
            Dim converted As Byte() = ClipboardImages.DibToPng(dib)
            If converted Is Nothing Then Return ClipboardSnapshot.OfKind(ClipboardReadKind.Failed)
            Return New ClipboardSnapshot(ClipboardReadKind.Image, converted, "", converted.LongLength)
        End If
        If textBytes IsNot Nothing Then
            ' UTF-16 up to the first NUL.
            Dim units As Integer = 0
            While units + 1 < textBytes.Length AndAlso (textBytes(units) <> 0 OrElse textBytes(units + 1) <> 0)
                units += 2
            End While
            Dim text As String = Encoding.Unicode.GetString(textBytes, 0, units)
            If text.Length = 0 Then Return ClipboardSnapshot.OfKind(ClipboardReadKind.Empty)
            Dim wire As Byte() = ClipboardText.ToWireBytes(text)
            Return New ClipboardSnapshot(ClipboardReadKind.Text, wire, "", wire.LongLength)
        End If
        Return ClipboardSnapshot.OfKind(ClipboardReadKind.Empty)
    End Function

    ' --- placing (runs on the worker thread) ----------------------------------------------------------------

    ''' <summary>Single open-empty-set-close door for received values (CLIPBOARD-GUARD 0.12 item Q: zero privacy markers).</summary>
    Private Shared Function PlaceNow(kind As ClipboardExchangeKind, bytes As Byte(), dib As Byte(), path As String) As ClipboardPlaceOutcome
        Dim result As ClipboardOperationResult
        Select Case kind
            Case ClipboardExchangeKind.Text
                result = ClipboardExchangeWriter.WriteReceivedText(Win32Clipboard.Default, bytes)
            Case ClipboardExchangeKind.Image
                result = ClipboardExchangeWriter.WriteReceivedImage(Win32Clipboard.Default, bytes, dib, ClipboardFormatIds.Win32)
            Case ClipboardExchangeKind.File
                result = ClipboardExchangeWriter.WriteReceivedFile(Win32Clipboard.Default, path, ClipboardFormatIds.Win32)
            Case Else
                Return ClipboardPlaceOutcome.Failed
        End Select
        If result.Succeeded Then Return ClipboardPlaceOutcome.Placed
        If result.FailureReason = ClipboardFailureReason.ClipboardBusy Then Return ClipboardPlaceOutcome.Busy
        Return ClipboardPlaceOutcome.Failed
    End Function

    ''' <summary>DROPFILES (20 bytes: offset, point, non-client flag, wide flag) and one double-NUL-terminated wide path.</summary>
    Friend Shared Function BuildDropFiles(fullPath As String) As Byte()
        Return ClipboardExchangeReader.BuildDropFiles(fullPath)
    End Function

    ' --- Win32 format constants -----------------------------------------------------------------------------

    Friend Const CF_DIB As UInteger = ClipboardFormats.CfDib
    Friend Const CF_UNICODETEXT As UInteger = ClipboardFormats.CfUnicodeText
    Friend Const CF_DIBV5 As UInteger = ClipboardFormats.CfDibV5

End Class
