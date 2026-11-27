Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Specialized
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Globalization
Imports System.IO
Imports System.Text
Imports System.Windows.Forms

''' <summary>
''' How a QR picture leaves the Share Manager: rendered at its saved size, written as a PNG, put on the
''' clipboard, named (SPECIFICATION_QR_SAVE_AND_COPY.md; contract <c>CAPTURE-OUTPUT</c>). Moved out of
''' <c>Qr_Zoom_Form</c> (spec 10-A3) so the old window and the kit's hand-over dialog call one code path;
''' no window state lives here.
''' </summary>
Friend Module QrHandOver

    ''' <summary>Floor for the SAVED picture: a code smaller than this is upscaled by a
    ''' whole-number nearest-neighbour factor, because a messenger's own re-compression
    ''' on top of a small code is what makes it unscannable.</summary>
    Friend Const MinSavedSide As Integer = 512
    ''' <summary>Sub-folder created under the user's Pictures folder. An on-disk name, not the product's visible name
    ''' (ProductNames): it is the legacy short name kept so images already saved there are not orphaned, and
    ''' it cannot carry the ampersand of the new name (not allowed in a file name).</summary>
    Private Const OutputFolderName As String = "Fast Media Sorter"
    ''' <summary>Sub-folder of %TEMP% used when Pictures cannot be written.</summary>
    Private Const FallbackFolderName As String = "FastMediaSorter"

    ''' <summary>Renders the code at its saved size: drawn opaque on white (a DIB carrying an
    ''' alpha channel is what pastes as a black rectangle in some receivers) and upscaled to
    ''' the <see cref="MinSavedSide"/> floor by a WHOLE-NUMBER nearest-neighbour factor - the
    ''' same reason the zoom window's picture box overrides OnPaint: smoothing turns hard modules into
    ''' grey gradients, and a messenger's re-compression on top of that is what makes a code
    ''' unreadable. Never downscales; the quiet zone comes from the generator and is never
    ''' cropped. Nothing when there is no usable source.</summary>
    Friend Function RenderForOutput(src As Image) As Bitmap
        If src Is Nothing OrElse src.Width <= 0 OrElse src.Height <= 0 Then Return Nothing

        Dim shortest As Integer = Math.Min(src.Width, src.Height)
        Dim factor As Integer = 1
        If shortest < MinSavedSide Then factor = CInt(Math.Ceiling(MinSavedSide / CDbl(shortest)))

        Dim outBmp As New Bitmap(src.Width * factor, src.Height * factor,
                                 Imaging.PixelFormat.Format24bppRgb)
        Try
            outBmp.SetResolution(96.0F, 96.0F)
            Using g As Graphics = Graphics.FromImage(outBmp)
                g.InterpolationMode = InterpolationMode.NearestNeighbor
                g.PixelOffsetMode = PixelOffsetMode.Half
                g.Clear(Color.White)
                g.DrawImage(src, New Rectangle(0, 0, outBmp.Width, outBmp.Height))
            End Using
        Catch
            outBmp.Dispose()
            Return Nothing
        End Try
        Return outBmp
    End Function

    ''' <summary>Writes the PNG named <paramref name="fileName"/>, preferring Pictures\Fast Media Sorter\ and
    ''' falling back to %TEMP%\FastMediaSorter\ when that folder cannot be created or written. Throws only
    ''' when the fallback fails too.</summary>
    Friend Function SavePng(bmp As Bitmap, fileName As String, ByRef usedFallback As Boolean) As String
        usedFallback = False
        Try
            Dim pics As String = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)
            If Not String.IsNullOrEmpty(pics) Then
                Dim dir As String = Path.Combine(pics, OutputFolderName)
                Directory.CreateDirectory(dir)
                Dim target As String = Path.Combine(dir, fileName)
                bmp.Save(target, Imaging.ImageFormat.Png)
                Return target
            End If
        Catch
        End Try

        usedFallback = True
        Dim tmp As String = Path.Combine(Path.GetTempPath(), FallbackFolderName)
        Directory.CreateDirectory(tmp)
        Dim fallback As String = Path.Combine(tmp, fileName)
        bmp.Save(fallback, Imaging.ImageFormat.Png)
        Return fallback
    End Function

    ''' <summary>One DataObject carrying every form the receiving application might want:
    ''' a plain opaque bitmap (chats, Word), the exact PNG bytes (applications that prefer
    ''' lossless), and - once a file exists - the file itself (Explorer, mail attachments).
    ''' A clipboard held by another process is a real and common Windows failure, so a
    ''' bounded retry, then report and keep the saved file, which is still useful.</summary>
    Friend Function CopyToClipboard(bmp As Bitmap, filePath As String) As Boolean
        Dim data As New DataObject()
        Try
            data.SetData(DataFormats.Bitmap, True, bmp)
            Dim png As New MemoryStream()
            bmp.Save(png, Imaging.ImageFormat.Png)
            png.Position = 0
            data.SetData("PNG", False, png)
            If Not String.IsNullOrEmpty(filePath) AndAlso File.Exists(filePath) Then
                Dim files As New StringCollection()
                files.Add(filePath)
                data.SetFileDropList(files)
            End If
        Catch
            Return False
        End Try

        ' The code opens the shared folders, so it is a credential like the password: kept out
        ' of Win+V history and the cloud clipboard (CLIPBOARD-GUARD rule 6, ticket 041). The
        ' shared write flushes to the OLE clipboard (it survives the Share Manager closing and
        ' lets the bitmap be disposed right after) and retries while another process holds it.
        Try
            SecureClipboard.ApplyPrivacyFlags(data)
        Catch
            Return False
        End Try
        Return SecureClipboard.TrySetDataObject(data)
    End Function

    ''' <summary><c>fms-qr-&lt;yyyyMMdd-HHmm&gt;.png</c>, in local time, with an optional
    ''' sanitized base name in front of the stamp.</summary>
    Friend Function OutputFileName(baseName As String, whenLocal As DateTime) As String
        Dim stamp As String = whenLocal.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture)
        Dim part As String = SanitizeBase(baseName)
        Return If(part.Length = 0, "fms-qr-" & stamp & ".png", "fms-qr-" & part & "-" & stamp & ".png")
    End Function

    ''' <summary>Reduces a caller-supplied name to a safe, short file-name part; an empty
    ''' result falls back to the plain form.</summary>
    Friend Function SanitizeBase(name As String) As String
        If String.IsNullOrWhiteSpace(name) Then Return ""
        Dim sb As New StringBuilder()
        For Each ch As Char In name.Trim()
            If Char.IsLetterOrDigit(ch) Then
                sb.Append(Char.ToLowerInvariant(ch))
            ElseIf sb.Length > 0 AndAlso sb(sb.Length - 1) <> "-"c Then
                sb.Append("-"c)
            End If
            If sb.Length >= 32 Then Exit For
        Next
        Return sb.ToString().Trim("-"c)
    End Function

End Module
