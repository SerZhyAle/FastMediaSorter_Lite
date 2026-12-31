Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Text.Json
Imports FastMediaSorterCompanion
Imports Sza.ClipboardGuard
Imports Xunit

''' <summary>A fact that needs the contract catalog; skipped by name without SZA_CONTRACTS_ROOT.</summary>
Public NotInheritable Class ClipboardCatalogFactAttribute
    Inherits FactAttribute

    Public Sub New()
        If ClipboardGuardVectorTests.Folder().Length = 0 Then Skip = "SZA_CONTRACTS_ROOT names no catalog with clipboard-guard vectors."
    End Sub
End Class

''' <summary>
''' CLIPBOARD-GUARD 0.13 catalog vectors against this product: the Share Manager's exchange read, the viewer's
''' paste reader where a case is about it, and the backup engine of the pinned library. No Win32 clipboard.
''' </summary>
Public NotInheritable Class ClipboardGuardVectorTests

    Private Const UnknownFormat As UInteger = &HC900UI

    Friend Shared Function Folder() As String
        Dim root As String = If(Environment.GetEnvironmentVariable("SZA_CONTRACTS_ROOT"), "")
        If root.Length = 0 Then Return ""
        Dim vectors As String = Path.Combine(root, "clipboard-guard", "vectors")
        Return If(Directory.Exists(vectors), vectors, "")
    End Function

    <ClipboardCatalogFact>
    Public Sub BackupVectorsMatchThePinnedLibrary()
        Dim failures As New List(Of String)()
        Dim cases = LoadCases("backup.json")
        For Each item In cases
            Try
                RunBackupCase(item)
            Catch ex As Exception
                failures.Add(TextOf(item, "name") & ": " & ex.Message)
            End Try
        Next
        Assert.Equal(27, cases.Count)
        Assert.True(failures.Count = 0, String.Join(Environment.NewLine, failures))
    End Sub

    <ClipboardCatalogFact>
    Public Sub ReadOrderVectorsMatchTheShareManagerRead()
        Dim failures As New List(Of String)()
        Dim cases = LoadCases("read-order.json")
        Dim work As String = Directory.CreateTempSubdirectory("fms-cbg-").FullName
        Try
            For index As Integer = 0 To cases.Count - 1
                Try
                    RunReadOrderCase(cases(index), Path.Combine(work, index.ToString(Globalization.CultureInfo.InvariantCulture)))
                Catch ex As Exception
                    failures.Add(TextOf(cases(index), "name") & ": " & ex.Message)
                End Try
            Next
        Finally
            Directory.Delete(work, recursive:=True)
        End Try
        Assert.Equal(20, cases.Count)
        Assert.True(failures.Count = 0, String.Join(Environment.NewLine, failures))
    End Sub

    ''' <summary>
    ''' The viewer reads a code or a connection string, from a CF_DIB picture or from text, so only the cases made of
    ''' those formats speak about it. One of them is left out: a picture that is no code gives way to the text there.
    ''' </summary>
    <ClipboardCatalogFact>
    Public Sub ReadOrderVectorsMatchTheViewerPasteReaderWhereTheyApply()
        Dim ran As Integer = 0
        For Each item In LoadCases("read-order.json")
            Dim names = item.GetProperty("formats").EnumerateArray().Select(Function(f) TextOf(f, "format")).ToList()
            If item.GetProperty("locked").GetBoolean() Then Continue For
            If names.Any(Function(n) n = "CF_HDROP" OrElse n = "PNG" OrElse n = "CF_DIBV5") Then Continue For
            If TextOf(item, "name") = "unconvertible picture does not fall back to text" Then Continue For

            Dim clip = Stage(item, "")
            Dim result = ClipboardPaste.ReadFromReader(clip)
            Dim expect = item.GetProperty("expect")
            Dim want As ClipboardPasteOutcome
            Select Case TextOf(expect, "kind")
                Case "image" : want = ClipboardPasteOutcome.Image
                Case "text" : want = ClipboardPasteOutcome.Text
                Case Else
                    want = If(TextOf(expect, "reason") = "overCap", ClipboardPasteOutcome.TextTooLarge, ClipboardPasteOutcome.Empty)
            End Select
            Assert.True(want = result.Outcome, TextOf(item, "name") & ": " & result.Outcome.ToString())
            ran += 1
        Next
        Assert.Equal(5, ran)
    End Sub

    Private Shared Sub RunReadOrderCase(item As JsonElement, work As String)
        Directory.CreateDirectory(work)
        Dim capBytes As Long = item.GetProperty("capBytes").GetInt64()
        Dim snapshot = ClipboardWin32.ReadFrom(Stage(item, work), capBytes)
        Dim expect = item.GetProperty("expect")

        If TextOf(expect, "kind") = "refused" Then
            Dim reason As String = TextOf(expect, "reason")
            Dim library = ClipboardExchangeReader.Read(Stage(item, work), capBytes, New ProductCodec(), ClipboardFormatIds.Win32)
            Assert.False(library.Succeeded)
            Assert.Equal(ReasonOf(reason), library.FailureReason)
            Assert.Equal(KindOfRefusal(reason), snapshot.Kind)
            Return
        End If

        Select Case TextOf(expect, "kind")
            Case "file"
                Assert.Equal(ClipboardReadKind.OneFile, snapshot.Kind)
            Case "image"
                Assert.Equal(ClipboardReadKind.Image, snapshot.Kind)
                ' Each picture form is staged with its own width, so the bytes that came out name their source.
                Using decoded As Image = Image.FromStream(New MemoryStream(snapshot.Content))
                    Assert.Equal(WidthOf(TextOf(expect, "source")), decoded.Width)
                End Using
            Case "text"
                Assert.Equal(ClipboardReadKind.Text, snapshot.Kind)
            Case Else
                Throw New InvalidDataException("Unknown expected kind.")
        End Select
    End Sub

    Private Shared Sub RunBackupCase(item As JsonElement)
        Dim clip As New VectorClipboard With {.Locked = item.GetProperty("locked").GetBoolean()}
        Dim staged As New Dictionary(Of UInteger, Byte())()
        For Each f In item.GetProperty("formats").EnumerateArray()
            Dim format As String = TextOf(f, "format")
            Dim id As UInteger = FormatId(format)
            If TextOf(f, "state") = "fails" Then
                clip.Failing(id)
                Continue For
            End If
            Dim size As Integer = f.GetProperty("size").GetInt32()
            Dim cap As Integer
            Select Case format
                Case "CF_UNICODETEXT" : cap = ClipboardBackupEngine.MaxBackupTextBytes
                Case "CF_DIB" : cap = ClipboardBackupEngine.MaxBackupImageBytes
                Case "CF_HDROP" : cap = ClipboardBackupEngine.MaxBackupFilesBytes
                Case Else : cap = ClipboardBackupEngine.MaxCompanionBytes
            End Select
            If size > cap Then
                clip.WithVirtualSize(id, size)
            Else
                staged(id) = Pattern(size, CByte(id And &HFFUI))
                clip.Add(id, staged(id))
            End If
        Next

        Dim backup = ClipboardBackupEngine.Capture(clip, ClipboardFormatIds.Win32)
        Dim expect = item.GetProperty("expect")
        Assert.Equal(expect.GetProperty("unreadable").GetBoolean(), backup.Unreadable)
        If backup.Unreadable Then Return
        Assert.Equal(expect.GetProperty("wasEmpty").GetBoolean(), backup.WasEmpty)
        Assert.Equal(expect.GetProperty("hasContent").GetBoolean(), backup.HasContent)
        Dim payloads = backup.BuildRestorePayloads()
        Dim restored = expect.GetProperty("restored").EnumerateArray().ToList()
        Assert.Equal(restored.Count, payloads.Count)
        For i As Integer = 0 To restored.Count - 1
            Assert.Equal(FormatId(TextOf(restored(i), "format")), payloads(i).Key)
            Select Case TextOf(restored(i), "bytes")
                Case "same" : Assert.Equal(staged(payloads(i).Key), payloads(i).Value)
                Case "dword0" : Assert.Equal(New Byte() {0, 0, 0, 0}, payloads(i).Value)
                Case Else : Throw New InvalidDataException("Unknown bytes expectation.")
            End Select
        Next
    End Sub

    ''' <summary>A read-order case on a fake clipboard. Real pictures and, under <paramref name="work"/>, real files.</summary>
    Private Shared Function Stage(item As JsonElement, work As String) As VectorClipboard
        Dim clip As New VectorClipboard With {.Locked = item.GetProperty("locked").GetBoolean()}
        Dim capBytes As Long = item.GetProperty("capBytes").GetInt64()
        For Each f In item.GetProperty("formats").EnumerateArray()
            Dim format As String = TextOf(f, "format")
            Dim id As UInteger = FormatId(format)
            If TextOf(f, "state") = "fails" Then
                clip.Failing(id)
                Continue For
            End If
            Dim size As Integer = f.GetProperty("size").GetInt32()
            Dim invalid As Boolean = TextOf(f, "content") = "invalid"
            If format = "CF_HDROP" Then
                clip.Add(id, If(invalid, Pattern(size, &H5A), DropOf(f, work)))
            ElseIf size > capBytes Then
                clip.WithVirtualSize(id, size)
            ElseIf format = "CF_UNICODETEXT" Then
                clip.Add(id, Encoding.Unicode.GetBytes("hello" & ChrW(0)))
            ElseIf invalid OrElse (format <> "PNG" AndAlso format <> "CF_DIB" AndAlso format <> "CF_DIBV5") Then
                clip.Add(id, Pattern(size, &H5A))
            Else
                Dim png As Byte() = PngOfWidth(WidthOf(format))
                clip.Add(id, If(format = "PNG", png, ClipboardImages.PngToDib(png)))
            End If
        Next
        Return clip
    End Function

    Private Shared Function DropOf(format As JsonElement, work As String) As Byte()
        Dim paths As New List(Of String)()
        For Each entry In format.GetProperty("entries").EnumerateArray()
            Dim target As String = Path.Combine(work, "entry" & paths.Count.ToString(Globalization.CultureInfo.InvariantCulture))
            If TextOf(entry, "kind") = "folder" Then
                Directory.CreateDirectory(target)
            Else
                File.WriteAllBytes(target, New Byte(CInt(entry.GetProperty("bytes").GetInt64()) - 1) {})
            End If
            paths.Add(target)
        Next
        Return ClipboardExchangeReader.BuildDropFiles(paths.ToArray())
    End Function

    Private Shared Function WidthOf(format As String) As Integer
        Select Case format
            Case "PNG" : Return 4
            Case "CF_DIBV5" : Return 6
            Case Else : Return 8
        End Select
    End Function

    Private Shared Function PngOfWidth(width As Integer) As Byte()
        Using bitmap As New Bitmap(width, 4, PixelFormat.Format32bppArgb)
            Using stream As New MemoryStream()
                bitmap.Save(stream, ImageFormat.Png)
                Return stream.ToArray()
            End Using
        End Using
    End Function

    Private Shared Function Pattern(size As Integer, seed As Byte) As Byte()
        Dim data(size - 1) As Byte
        For i As Integer = 0 To size - 1
            data(i) = CByte((seed + i * 31L) And &HFFL)
        Next
        Return data
    End Function

    Private Shared Function FormatId(name As String) As UInteger
        Dim ids As ClipboardFormatIds = ClipboardFormatIds.Win32
        Select Case name
            Case "CF_UNICODETEXT" : Return ClipboardFormats.CfUnicodeText
            Case "CF_DIB" : Return ClipboardFormats.CfDib
            Case "CF_DIBV5" : Return ClipboardFormats.CfDibV5
            Case "CF_HDROP" : Return ClipboardFormats.CfHDrop
            Case "CF_LOCALE" : Return ClipboardFormats.CfLocale
            Case "ExcludeClipboardContentFromMonitorProcessing" : Return ids.ExcludeFromMonitor
            Case "Clipboard Viewer Ignore" : Return ids.ViewerIgnore
            Case "CanIncludeInClipboardHistory" : Return ids.CanIncludeInHistory
            Case "CanUploadToCloudClipboard" : Return ids.CanUploadToCloud
            Case "Preferred DropEffect" : Return ids.PreferredDropEffect
            Case "Shell IDList Array" : Return ids.ShellIdListArray
            Case "PNG" : Return ids.Png
            Case Else : Return UnknownFormat
        End Select
    End Function

    Private Shared Function ReasonOf(reason As String) As ClipboardFailureReason
        Select Case reason
            Case "busy" : Return ClipboardFailureReason.ClipboardBusy
            Case "severalObjects" : Return ClipboardFailureReason.SeveralObjects
            Case "ownerDidNotRender" : Return ClipboardFailureReason.OwnerDidNotRender
            Case "unconvertible" : Return ClipboardFailureReason.Unconvertible
            Case "overCap" : Return ClipboardFailureReason.OverCap
            Case "nothingToSend" : Return ClipboardFailureReason.NothingToSend
            Case "unreadableFileList" : Return ClipboardFailureReason.UnreadableFileList
            Case Else : Throw New InvalidDataException("Unknown reason " & reason)
        End Select
    End Function

    Private Shared Function KindOfRefusal(reason As String) As ClipboardReadKind
        Select Case reason
            Case "busy" : Return ClipboardReadKind.Busy
            Case "severalObjects" : Return ClipboardReadKind.NotOneObject
            Case "overCap" : Return ClipboardReadKind.TooLarge
            Case "nothingToSend" : Return ClipboardReadKind.Empty
            Case Else : Return ClipboardReadKind.Failed
        End Select
    End Function

    Private Shared Function LoadCases(file As String) As List(Of JsonElement)
        Using doc = JsonDocument.Parse(IO.File.ReadAllText(Path.Combine(Folder(), file), Encoding.UTF8))
            Assert.Equal("CLIPBOARD-GUARD 0.13", doc.RootElement.GetProperty("contract").GetString())
            Return doc.RootElement.GetProperty("cases").EnumerateArray().Select(Function(c) c.Clone()).ToList()
        End Using
    End Function

    Private Shared Function TextOf(owner As JsonElement, name As String) As String
        Dim value As JsonElement = Nothing
        Return If(owner.TryGetProperty(name, value), If(value.GetString(), ""), "")
    End Function

    Private NotInheritable Class ProductCodec
        Implements IClipboardImageCodec

        Public Function IsValidPng(png As Byte()) As Boolean Implements IClipboardImageCodec.IsValidPng
            Return ClipboardImageCodec.Default.IsValidPng(png)
        End Function

        Public Function DibToPng(dib As Byte()) As Byte() Implements IClipboardImageCodec.DibToPng
            Return ClipboardImages.DibToPng(dib)
        End Function
    End Class

    Private NotInheritable Class VectorClipboard
        Implements IClipboardReader

        Private ReadOnly _formats As New Dictionary(Of UInteger, Byte())()
        Private ReadOnly _sizes As New Dictionary(Of UInteger, Integer)()

        Public Property Locked As Boolean

        Public Sub Add(format As UInteger, data As Byte())
            _formats(format) = data
        End Sub

        Public Sub Failing(format As UInteger)
            _formats(format) = Nothing
        End Sub

        Public Sub WithVirtualSize(format As UInteger, size As Integer)
            _formats(format) = Array.Empty(Of Byte)()
            _sizes(format) = size
        End Sub

        Public Function Open() As Boolean Implements IClipboardSession.Open
            Return Not Locked
        End Function

        Public Sub Close() Implements IClipboardSession.Close
        End Sub

        Public Function Sequence() As UInteger Implements IClipboardSession.Sequence
            Return 100UI
        End Function

        Public Function CountFormats() As Integer Implements IClipboardReader.CountFormats
            Return _formats.Count
        End Function

        Public Function IsAvailable(format As UInteger) As Boolean Implements IClipboardReader.IsAvailable
            Return format <> 0UI AndAlso _formats.ContainsKey(format)
        End Function

        Public Function Read(format As UInteger, maxBytes As Integer, ByRef data As Byte()) As ClipboardReadStatus Implements IClipboardReader.Read
            data = Nothing
            Dim stored As Byte() = Nothing
            If Not _formats.TryGetValue(format, stored) OrElse stored Is Nothing Then Return ClipboardReadStatus.Failed
            Dim size As Integer = 0
            If Not _sizes.TryGetValue(format, size) Then size = stored.Length
            If size = 0 Then Return ClipboardReadStatus.Empty
            If size > maxBytes Then Return ClipboardReadStatus.TooLarge
            data = If(_sizes.ContainsKey(format), New Byte(size - 1) {}, DirectCast(stored.Clone(), Byte()))
            Return ClipboardReadStatus.Ok
        End Function
    End Class

End Class
