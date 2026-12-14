#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO

''' <summary>
''' Drawing and crop tools offered by the image editor. Shared between the legacy form and the kit window.
''' </summary>
Friend Enum EditorTool
    Brush = 0
    RectangleOutline
    RectangleFilled
    EllipseOutline
    EllipseFilled
    Crop
    Text
    Eraser
End Enum

''' <summary>
''' Pure save availability, formatting and filter rules for the image editor (slice 23-E).
''' </summary>
Friend NotInheritable Class EditorSaveRules

    Private Sub New()
    End Sub

    Friend Shared Function CanSaveOver(refusal As ImageFileWriter.ReplaceRefusal,
                                       changed As Boolean, saving As Boolean) As Boolean
        Return refusal = ImageFileWriter.ReplaceRefusal.None AndAlso changed AndAlso Not saving
    End Function

    Friend Shared Function CanSaveAs(saving As Boolean) As Boolean
        Return Not saving
    End Function

    Friend Shared Function CanClose(saving As Boolean) As Boolean
        Return Not saving
    End Function

    Friend Shared Function CanUndo(canUndoStep As Boolean, saving As Boolean) As Boolean
        Return canUndoStep AndAlso Not saving
    End Function

    Friend Shared Function CanRedo(canRedoStep As Boolean, saving As Boolean) As Boolean
        Return canRedoStep AndAlso Not saving
    End Function

    Friend Shared Function CanApplyCrop(hasCropFrame As Boolean, saving As Boolean) As Boolean
        Return hasCropFrame AndAlso Not saving
    End Function

    Friend Shared Function SaveDisabledTooltip(refusal As ImageFileWriter.ReplaceRefusal,
                                               changed As Boolean) As String
        If refusal = ImageFileWriter.ReplaceRefusal.None AndAlso Not changed Then
            Return Localization.T("Нечего сохранять: изображение не изменено")
        End If
        If refusal <> ImageFileWriter.ReplaceRefusal.None Then
            Return Localization.TF("Поверх оригинала нельзя: {0}. Доступно «Сохранить как..»",
                                   RefusalReason(refusal))
        End If
        Return ""
    End Function

    Friend Shared Function SizeText(width As Integer, height As Integer,
                                    Optional changed As Boolean = False,
                                    Optional undoCount As Integer = 0,
                                    Optional editsMade As Integer = 0,
                                    Optional stepsDropped As Boolean = False) As String
        If width <= 0 OrElse height <= 0 Then Return ""
        Dim size As String = width.ToString() & " × " & height.ToString()
        If Not changed Then Return size
        Dim text As String = Localization.TF("{0} · {1}", size, Localization.T("изменено"))
        If editsMade > 0 Then
            text &= " · " & Localization.TF("Шаг {0} из {1}", undoCount, editsMade)
            If stepsDropped Then
                text &= " · " & Localization.T("Старые шаги отброшены: лимит памяти")
            End If
        End If
        Return text
    End Function

    Friend Shared Function StatusLine(width As Integer, height As Integer,
                                      refusal As ImageFileWriter.ReplaceRefusal,
                                      changed As Boolean, undoCount As Integer,
                                      editsMade As Integer, stepsDropped As Boolean) As String
        Dim size As String = SizeText(width, height, changed, undoCount, editsMade, stepsDropped)
        If refusal = ImageFileWriter.ReplaceRefusal.None Then Return size
        Dim message As String = Localization.TF("Поверх оригинала нельзя: {0}. Доступно «Сохранить как..»",
                                                RefusalReason(refusal))
        If String.IsNullOrEmpty(size) Then Return message
        Return size & " - " & message
    End Function

    Friend Shared Function RefusalReason(refusal As ImageFileWriter.ReplaceRefusal) As String
        Select Case refusal
            Case ImageFileWriter.ReplaceRefusal.FormatNotWritable
                Return Localization.T("этот формат не записывается")
            Case ImageFileWriter.ReplaceRefusal.ReadOnlyAttribute
                Return Localization.T("файл только для чтения")
            Case ImageFileWriter.ReplaceRefusal.AccessDenied
                Return Localization.T("нет прав на запись")
            Case ImageFileWriter.ReplaceRefusal.Locked
                Return Localization.T("файл занят другой программой")
            Case ImageFileWriter.ReplaceRefusal.MultiFrame
                Return Localization.T("в файле несколько страниц или кадров, правится только первый")
            Case ImageFileWriter.ReplaceRefusal.InsideArchive
                Return Localization.T("это файл внутри архива")
            Case Else
                Return Localization.T("файл не найден")
        End Select
    End Function

    Friend Shared Function NeedsJpegConfirmation(targetPath As String,
                                                 questionOffForRun As Boolean,
                                                 confirmationsOff As Boolean) As Boolean
        If String.IsNullOrEmpty(targetPath) Then Return False
        Dim extension As String = Path.GetExtension(targetPath).ToLowerInvariant()
        If extension <> ".jpg" AndAlso extension <> ".jpeg" Then Return False
        If questionOffForRun OrElse confirmationsOff Then Return False
        Return True
    End Function

    ''' <summary>
    ''' Writable format filter for the Save As dialog, with the picture's own format listed first.
    ''' </summary>
    Friend Shared Function SaveFilter(preferredExtension As String) As String
        Dim entries As New List(Of String)()
        Dim add As Action(Of String, String) =
            Sub(label As String, pattern As String)
                Dim entry As String = label & " (" & pattern & ")|" & pattern
                If entries.Contains(entry) Then Return
                entries.Add(entry)
            End Sub

        Dim normalized As String = If(preferredExtension, "").Trim().ToLowerInvariant()
        Select Case normalized
            Case ".jpg", ".jpeg" : add("JPEG", "*.jpg;*.jpeg")
            Case ".bmp" : add("BMP", "*.bmp")
            Case ".tiff" : add("TIFF", "*.tiff")
            Case ".webp" : add("WebP", "*.webp")
            Case Else : add("PNG", "*.png")
        End Select
        add("PNG", "*.png")
        add("JPEG", "*.jpg;*.jpeg")
        add("BMP", "*.bmp")
        add("TIFF", "*.tiff")
        add("WebP", "*.webp")

        Return String.Join("|", entries)
    End Function

    Friend Shared Function PreferredExtension(sourcePath As String) As String
        If String.IsNullOrEmpty(sourcePath) Then Return ".png"
        Dim originalExtension As String = Path.GetExtension(sourcePath).ToLowerInvariant()
        Return If(ImageEncoderProvider.IsWritableExtension(sourcePath), originalExtension, ".png")
    End Function

    Friend Shared Function DefaultSaveAsFileName(sourcePath As String, saveAsStem As String) As String
        Dim stem As String = If(String.IsNullOrEmpty(saveAsStem),
                                If(String.IsNullOrEmpty(sourcePath), "image", Path.GetFileNameWithoutExtension(sourcePath)),
                                saveAsStem)
        Return Localization.TF("{0} (ред.){1}", stem, PreferredExtension(sourcePath))
    End Function

End Class

''' <summary>
''' Pure tool metadata, shortcuts and colour swatches for the image editor (slice 23-E).
''' </summary>
Friend NotInheritable Class EditorToolCatalog

    Private Sub New()
    End Sub

    ''' <summary>Black, white, red, yellow, lime, blue, magenta, gray.</summary>
    Friend Shared ReadOnly Swatches As Color() = {
        Color.Black, Color.White, Color.Red, Color.Yellow,
        Color.Lime, Color.Blue, Color.Magenta, Color.Gray}

    Private Shared ReadOnly Swatch_Keys As String() = {
        "Чёрный", "Белый", "Красный", "Жёлтый",
        "Лаймовый", "Синий", "Пурпурный", "Серый"}

    Friend Shared Function Name(tool As EditorTool) As String
        Select Case tool
            Case EditorTool.RectangleOutline : Return Localization.T("Прямоугольник")
            Case EditorTool.RectangleFilled : Return Localization.T("Залитый прямоугольник")
            Case EditorTool.EllipseOutline : Return Localization.T("Овал")
            Case EditorTool.EllipseFilled : Return Localization.T("Залитый овал")
            Case EditorTool.Crop : Return Localization.T("Обрезка")
            Case EditorTool.Text : Return Localization.T("Текст")
            Case EditorTool.Eraser : Return Localization.T("Ластик")
            Case Else : Return Localization.T("Кисть")
        End Select
    End Function

    Friend Shared Function KeyOf(tool As EditorTool) As String
        Select Case tool
            Case EditorTool.Crop : Return "C"
            Case EditorTool.Brush : Return "B"
            Case EditorTool.RectangleOutline : Return "R"
            Case EditorTool.EllipseOutline : Return "O"
            Case EditorTool.Text : Return "T"
            Case EditorTool.Eraser : Return "E"
            Case Else : Return ""
        End Select
    End Function

    ''' <summary>True for the tools drawn by dragging from one corner to the other.</summary>
    Friend Shared Function IsShape(tool As EditorTool) As Boolean
        Return tool = EditorTool.RectangleOutline OrElse tool = EditorTool.RectangleFilled OrElse
               tool = EditorTool.EllipseOutline OrElse tool = EditorTool.EllipseFilled
    End Function

    Friend Shared Function Hint(tool As EditorTool) As String
        Dim toolName As String = Name(tool)
        Dim key As String = KeyOf(tool)

        If tool = EditorTool.Crop Then
            Return Localization.TF("{0} (клавиша {1}; Enter - применить, Esc - снять рамку)", toolName, key)
        End If
        If tool = EditorTool.Text Then
            Return Localization.TF("{0} (клавиша {1}; щелчок - ввести текст)", toolName, key)
        End If
        If tool = EditorTool.Eraser Then
            Return Localization.TF("{0} (клавиша {1}; стирает только нарисованное)", toolName, key)
        End If
        If Not String.IsNullOrEmpty(key) Then
            If tool = EditorTool.RectangleOutline OrElse tool = EditorTool.EllipseOutline Then
                Return Localization.TF("{0} (клавиша {1}; с Shift - квадрат или круг)", toolName, key)
            End If
            Return Localization.TF("{0} (клавиша {1})", toolName, key)
        End If
        Return Localization.TF("{0} (с Shift - квадрат или круг)", toolName)
    End Function

    Friend Shared Function SwatchName(index As Integer) As String
        If index < 0 OrElse index >= Swatch_Keys.Length Then
            Return Localization.T("Быстрый выбор цвета")
        End If
        Return Localization.T(Swatch_Keys(index))
    End Function

End Class
#End If
