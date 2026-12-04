Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Model

''' <summary>D8 qr-zoom (structure/sm-shell.md 9.5, slice 10-E2). The picture is the caller's (K-4); the payload text
''' is never drawn (K-5); save and copy ride QrHandOver (K-6).</summary>
Friend NotInheritable Class QrZoomDialog

    Private Sub New()
    End Sub

    Friend Shared Function Spec(subject As String, qrImage As Func(Of ImageSource), carriesAccess As Boolean,
                                Optional handOff As Func(Of HandOffParts, HandOffReport) = Nothing) As HandOverDialog
        Return New HandOverDialog("qr-zoom", Localization.T("QR-код крупно"), subject, Function() Nothing) With {
            .ShowQr = True,
            .QrImage = qrImage,
            .ValueVisible = False,
            .IsSecret = carriesAccess,
            .SaveFileName = Nothing,
            .SaveCaption = Localization.T("Сохранить файл"),
            .Description = Localization.T("QR-код - клик увеличивает, сохраняет и копирует; Esc закрывает"),
            .Warning = If(carriesAccess, Localization.T("Изображение содержит доступ к вашим папкам - не публикуйте его."), Nothing),
            .Width = DialogWidth.Wide,
            .HandOff = handOff}
    End Function

    ''' <summary>Shows a cloned copy of <paramref name="image"/> modally over <paramref name="ownerHandle"/>.</summary>
    Friend Shared Sub Show(ownerHandle As IntPtr, subject As String, image As Image,
                           Optional baseName As String = Nothing, Optional carriesAccess As Boolean = True)
        If image Is Nothing Then Return
        Dim clone As Bitmap
        Try
            clone = New Bitmap(image)
        Catch
            Return
        End Try
        Using clone
            Dim picture As ImageSource = ToImageSource(clone)
            If picture Is Nothing Then Return
            Dim session As New HandOffSession(clone, baseName)
            Dim dialogSpec As HandOverDialog = Spec(subject, Function() picture, carriesAccess, AddressOf session.Execute)
            KitWindows.EnsureApp()
            KitDialogs.Show(ownerHandle, dialogSpec)
        End Using
    End Sub

    ''' <summary>Shows PNG bytes modally over <paramref name="ownerHandle"/>.</summary>
    Friend Shared Sub ShowPng(ownerHandle As IntPtr, subject As String, png As Byte(),
                              Optional baseName As String = Nothing, Optional carriesAccess As Boolean = True)
        If png Is Nothing OrElse png.Length = 0 Then Return
        Try
            Using ms As New MemoryStream(png)
                Using bmp As Image = Image.FromStream(ms)
                    Show(ownerHandle, subject, bmp, baseName, carriesAccess)
                End Using
            End Using
        Catch ex As Exception
            AppFileLogger.LogException("QR zoom: decode PNG", ex)
        End Try
    End Sub

    ''' <summary>Frozen WPF image source from a GDI+ image; Nothing on failure.</summary>
    Friend Shared Function ToImageSource(image As Image) As ImageSource
        If image Is Nothing Then Return Nothing
        Try
            Using ms As New MemoryStream()
                image.Save(ms, ImageFormat.Png)
                ms.Position = 0
                Dim bmp As New BitmapImage()
                bmp.BeginInit()
                bmp.CacheOption = BitmapCacheOption.OnLoad
                bmp.StreamSource = ms
                bmp.EndInit()
                bmp.Freeze()
                Return bmp
            End Using
        Catch
            Return Nothing
        End Try
    End Function

    ''' <summary>Pure in-memory checker picture for the qr-zoom probe and capture scenes.</summary>
    Friend Shared Function SamplePicture() As ImageSource
        Dim pixels As Byte() = {0, 255, 0, 255, 255, 0, 255, 0, 0, 255, 0, 255, 255, 0, 255, 0}
        Dim source = BitmapSource.Create(4, 4, 96, 96, PixelFormats.Gray8, Nothing, pixels, 4)
        source.Freeze()
        Return source
    End Function

    ''' <summary>Pure formatter for the hand-off result line (structure/sm-shell.md 9.5).</summary>
    Friend Shared Function FormatReport(saveFile As Boolean, saveFailed As Boolean, savedName As String,
                                        copyClipboard As Boolean, copied As Boolean,
                                        fallbackDir As String) As HandOffReport
        Dim lines As New List(Of String)()
        If saveFile AndAlso Not saveFailed Then
            If copyClipboard AndAlso copied Then
                lines.Add(Localization.TF("Сохранено и скопировано: {0}", savedName))
            Else
                lines.Add(Localization.TF("Сохранено: {0}", savedName))
            End If
        ElseIf copyClipboard AndAlso copied Then
            lines.Add(Localization.T("Скопировано в буфер обмена"))
        End If
        If saveFailed Then lines.Add(Localization.T("Не удалось сохранить изображение"))
        If copyClipboard AndAlso Not copied Then lines.Add(Localization.T("Не удалось скопировать в буфер обмена"))
        If Not String.IsNullOrEmpty(fallbackDir) Then
            lines.Add(Localization.TF("Папка «Изображения» недоступна - сохранено в {0}", fallbackDir))
        End If
        Dim tone As Tone = Tone.Ok
        If saveFailed OrElse (copyClipboard AndAlso Not copied) Then
            tone = Tone.Danger
        ElseIf Not String.IsNullOrEmpty(fallbackDir) Then
            tone = Tone.Warning
        End If
        Return New HandOffReport(String.Join(" ", lines), tone)
    End Function

    Private NotInheritable Class HandOffSession
        Private ReadOnly _source As Bitmap
        Private ReadOnly _baseName As String
        Private _fileName As String
        Private _savedPath As String

        Friend Sub New(source As Bitmap, baseName As String)
            _source = source
            _baseName = baseName
        End Sub

        Friend Function Execute(parts As HandOffParts) As HandOffReport
            Dim saveFile As Boolean = (parts And HandOffParts.Save) <> 0
            Dim copyClipboard As Boolean = (parts And HandOffParts.Copy) <> 0
            Dim bmp As Bitmap = QrHandOver.RenderForOutput(_source)
            If bmp Is Nothing Then Return Nothing
            Using bmp
                Dim savedName As String = Nothing
                Dim saveFailed As Boolean = False
                Dim fallbackDir As String = Nothing

                If saveFile Then
                    Try
                        If _fileName Is Nothing Then _fileName = QrHandOver.OutputFileName(_baseName, DateTime.Now)
                        Dim fellBack As Boolean = False
                        Dim written As String = QrHandOver.SavePng(bmp, _fileName, fellBack)
                        _savedPath = written
                        savedName = Path.GetFileName(written)
                        If fellBack Then fallbackDir = Path.GetDirectoryName(written)
                        AppFileLogger.WriteLine("QR image saved: " & savedName)
                    Catch
                        saveFailed = True
                    End Try
                End If

                Dim copied As Boolean = True
                If copyClipboard Then copied = QrHandOver.CopyToClipboard(bmp, _savedPath)

                Return FormatReport(saveFile, saveFailed, savedName, copyClipboard, copied, fallbackDir)
            End Using
        End Function
    End Class

End Class
