#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Drawing.Imaging
Imports System.Globalization
Imports System.IO

''' <summary>One loaded (or gracefully failed) photo side of a side-by-side comparison (FMSWIN-0823).
''' Copies decoded pixels into an independent 32bppArgb bitmap and releases file handles immediately.</summary>
Friend NotInheritable Class PhotoCompareSide
    Implements IDisposable

    Private _disposed As Boolean

    Private Sub New(filePath As String, fileName As String, fileSizeBytes As Long,
                    pixelWidth As Integer, pixelHeight As Integer, bitmap As Bitmap,
                    failureKind As PathFailureKind)
        Me.FilePath = If(filePath, "")
        Me.FileName = If(fileName, "")
        Me.FileSizeBytes = fileSizeBytes
        Me.PixelWidth = pixelWidth
        Me.PixelHeight = pixelHeight
        Me.Bitmap = bitmap
        Me.FailureKind = failureKind
    End Sub

    Friend ReadOnly Property FilePath As String
    Friend ReadOnly Property FileName As String
    Friend ReadOnly Property FileSizeBytes As Long
    Friend ReadOnly Property PixelWidth As Integer
    Friend ReadOnly Property PixelHeight As Integer
    Friend Property Bitmap As Bitmap
    Friend ReadOnly Property FailureKind As PathFailureKind

    Friend ReadOnly Property IsLoaded As Boolean
        Get
            Return Not _disposed AndAlso Bitmap IsNot Nothing AndAlso PixelWidth > 0 AndAlso PixelHeight > 0
        End Get
    End Property

    Friend Function FailureTitle() As String
        Return Localization.TF("Файл «{0}» недоступен", Localization.LtrValue(FileName))
    End Function

    Friend Function FailureDetail() As String
        Select Case FailureKind
            Case PathFailureKind.Missing
                Return Localization.T("Файл был удалён или перемещён.")
            Case PathFailureKind.Denied
                Return Localization.T("Нет доступа к этому файлу.")
            Case PathFailureKind.Locked
                Return Localization.T("Файл сейчас используется другой программой.")
            Case Else
                Return Localization.T("Не удалось открыть изображение.")
        End Select
    End Function

    Friend Function HeaderLine() As String
        Dim nameText As String = Localization.LtrValue(FileName)
        If IsLoaded AndAlso FileSizeBytes >= 0 Then
            Return Localization.TF("{0} - {1} x {2} - {3}",
                                   nameText,
                                   PixelWidth.ToString(CultureInfo.InvariantCulture),
                                   PixelHeight.ToString(CultureInfo.InvariantCulture),
                                   PanelText.FormatSize(FileSizeBytes))
        End If
        Return nameText
    End Function

    Friend Shared Function Load(filePath As String) As PhotoCompareSide
        Dim safePath As String = If(filePath, "")
        Dim fileName As String = SafeFileName(safePath)
        Dim sizeBytes As Long = -1L

        If Not PhotoComparePolicy.IsLocalDiskPath(safePath) Then
            Return Failed(safePath, fileName, -1L, PathFailureKind.Invalid)
        End If

        Try
            If Not File.Exists(safePath) Then
                Return Failed(safePath, fileName, -1L, PathFailureKind.Missing)
            End If
            Dim info As New FileInfo(safePath)
            sizeBytes = info.Length
        Catch ex As Exception
            Dim attrFailure As PathFailureKind = PathFailure.Classify(ex)
            AppFileLogger.LogException("PhotoCompareSide.Load stat: " & safePath, ex)
            Return Failed(safePath, fileName, -1L, If(attrFailure = PathFailureKind.None, PathFailureKind.Content, attrFailure))
        End Try

        Dim failure As PathFailureKind = PathFailureKind.None
        Dim loaded As Tuple(Of Image, MemoryStream) = Nothing
        Try
            loaded = FileManager.LoadImageStaged(safePath, failure, ImageLoadStage.FirstFrame)
            If loaded Is Nothing OrElse loaded.Item1 Is Nothing Then
                Dim resolvedFailure As PathFailureKind = If(failure = PathFailureKind.None, PathFailureKind.Content, failure)
                Return Failed(safePath, fileName, sizeBytes, resolvedFailure)
            End If
            Dim standalone As Bitmap = ToStandaloneCopy(loaded.Item1)
            Return New PhotoCompareSide(safePath, fileName, sizeBytes, standalone.Width, standalone.Height,
                                        standalone, PathFailureKind.None)
        Catch ex As Exception
            AppFileLogger.LogException("PhotoCompareSide.Load decode: " & safePath, ex)
            Dim classified As PathFailureKind = PathFailure.Classify(ex)
            If classified = PathFailureKind.None OrElse classified = PathFailureKind.Unknown Then
                classified = PathFailureKind.Content
            End If
            Return Failed(safePath, fileName, sizeBytes, classified)
        Finally
            loaded?.Item1?.Dispose()
            loaded?.Item2?.Dispose()
        End Try
    End Function

    Friend Shared Function FromBitmap(bitmap As Bitmap, Optional fileName As String = "sample.jpg",
                                      Optional fileSizeBytes As Long = 102400L) As PhotoCompareSide
        If bitmap Is Nothing Then Throw New ArgumentNullException(NameOf(bitmap))
        Dim copy As Bitmap = ToStandaloneCopy(bitmap)
        Return New PhotoCompareSide(fileName, fileName, fileSizeBytes, copy.Width, copy.Height, copy, PathFailureKind.None)
    End Function

    Friend Shared Function Failed(filePath As String, Optional fileName As String = Nothing,
                                  Optional fileSizeBytes As Long = -1L,
                                  Optional failureKind As PathFailureKind = PathFailureKind.Missing) As PhotoCompareSide
        Dim resolvedName As String = If(String.IsNullOrEmpty(fileName), SafeFileName(filePath), fileName)
        Return New PhotoCompareSide(filePath, resolvedName, fileSizeBytes, 0, 0, Nothing, failureKind)
    End Function

    Private Shared Function SafeFileName(filePath As String) As String
        If String.IsNullOrEmpty(filePath) Then Return ""
        Try
            Dim name As String = Path.GetFileName(filePath)
            Return If(String.IsNullOrEmpty(name), filePath, name)
        Catch
            Return filePath
        End Try
    End Function

    Private Shared Function ToStandaloneCopy(source As Image) As Bitmap
        Dim copy As New Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb)
        Try
            Using g As Graphics = Graphics.FromImage(copy)
                g.CompositingMode = CompositingMode.SourceCopy
                g.DrawImage(source, 0, 0, source.Width, source.Height)
            End Using
        Catch
            copy.Dispose()
            Throw
        End Try
        Return copy
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        If _disposed Then Return
        _disposed = True
        If Bitmap IsNot Nothing Then
            Bitmap.Dispose()
            Bitmap = Nothing
        End If
    End Sub

End Class

''' <summary>Pair of photos opened for side-by-side comparison (FMSWIN-0823).</summary>
Friend NotInheritable Class PhotoCompareDocument
    Implements IDisposable

    Private _disposed As Boolean

    Friend Sub New(left As PhotoCompareSide, right As PhotoCompareSide)
        If left Is Nothing Then Throw New ArgumentNullException(NameOf(left))
        If right Is Nothing Then Throw New ArgumentNullException(NameOf(right))
        Me.Left = left
        Me.Right = right
    End Sub

    Friend ReadOnly Property Left As PhotoCompareSide
    Friend ReadOnly Property Right As PhotoCompareSide

    ''' <summary>Loads left then right sequentially to keep transient decode memory bounded.</summary>
    Friend Shared Function Open(leftPath As String, rightPath As String) As PhotoCompareDocument
        Dim leftSide As PhotoCompareSide = PhotoCompareSide.Load(leftPath)
        Dim rightSide As PhotoCompareSide = PhotoCompareSide.Load(rightPath)
        Return New PhotoCompareDocument(leftSide, rightSide)
    End Function

    ''' <summary>In-memory synthetic pair for layout probe scenes and catalog inspection (zero disk I/O).</summary>
    Friend Shared Function Probe(Optional state As String = "default") As PhotoCompareDocument
        Dim leftBmp As New Bitmap(640, 480, PixelFormat.Format32bppArgb)
        Try
            Using g As Graphics = Graphics.FromImage(leftBmp)
                g.Clear(Color.FromArgb(255, 44, 68, 92))
                Using accent As New SolidBrush(Color.FromArgb(255, 224, 168, 84))
                    g.FillEllipse(accent, 90, 80, 180, 180)
                End Using
            End Using
            Dim leftSide As PhotoCompareSide = PhotoCompareSide.FromBitmap(leftBmp, "IMG_0001.jpg", 2450120L)
            If String.Equals(state, "one-missing", StringComparison.Ordinal) Then
                Return New PhotoCompareDocument(leftSide, PhotoCompareSide.Failed("IMG_0002.jpg", "IMG_0002.jpg", -1L, PathFailureKind.Missing))
            End If

            Dim rightBmp As New Bitmap(480, 360, PixelFormat.Format32bppArgb)
            Try
                Using g As Graphics = Graphics.FromImage(rightBmp)
                    g.Clear(Color.FromArgb(255, 58, 76, 62))
                    Using accent As New SolidBrush(Color.FromArgb(255, 212, 130, 96))
                        g.FillRectangle(accent, 110, 70, 190, 150)
                    End Using
                End Using
                Return New PhotoCompareDocument(leftSide, PhotoCompareSide.FromBitmap(rightBmp, "IMG_0002.jpg", 3120450L))
            Finally
                rightBmp.Dispose()
            End Try
        Finally
            leftBmp.Dispose()
        End Try
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        If _disposed Then Return
        _disposed = True
        Left.Dispose()
        Right.Dispose()
    End Sub

End Class
#End If
