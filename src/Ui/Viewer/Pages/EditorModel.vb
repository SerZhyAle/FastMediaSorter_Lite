#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>
''' View-model state and interaction coordinator for the kit image editor window (slice 23-O).
''' Owns save workflow, close confirmation, escape peeling and status messages over <see cref="EditorDocument"/>.
''' </summary>
Friend NotInheritable Class EditorModel

    Private Shared _sessionJpegQuestionOff As Boolean

    ''' <summary>The longer side of the picture the colour preview is computed on.</summary>
    Friend Const Preview_Max_Side As Integer = 1600

    Private ReadOnly _ctx As ViewerPageContext
    Private _adjusting As Boolean
    Private _pending As EditorAdjustment = EditorAdjustment.Neutral
    Private _previewSource As Bitmap
    Private _preview As Bitmap
    Private _textSize As Integer
    Private _textDialogOpen As Boolean
    Private _document As EditorDocument
    Private _saving As Boolean
    Private _statusOverride As String = ""
    Private _savedPath As String = ""
    Private _savedOverOriginal As Boolean
    Private _discardConfirmed As Boolean
    Private _closeQuestionOpen As Boolean
    Private _isolatedJpegQuestionOff As Boolean

    Friend Sub New(ctx As ViewerPageContext, document As EditorDocument)
        If document Is Nothing Then Throw New ArgumentNullException(NameOf(document))
        _ctx = ctx
        _document = document
        ConfirmationsOffProvider = Function() Is_no_request_before_jpeg_recompress
        ColorPicker = AddressOf EditorSystemDialogs.PickColor
        SaveFilePicker = AddressOf EditorSystemDialogs.PickSavePath
    End Sub

    Friend ReadOnly Property Context As ViewerPageContext
        Get
            Return _ctx
        End Get
    End Property

    Friend ReadOnly Property Document As EditorDocument
        Get
            Return _document
        End Get
    End Property

    Friend ReadOnly Property Saving As Boolean
        Get
            Return _saving
        End Get
    End Property

    Friend ReadOnly Property SavedPath As String
        Get
            Return _savedPath
        End Get
    End Property

    Friend ReadOnly Property SavedOverOriginal As Boolean
        Get
            Return _savedOverOriginal
        End Get
    End Property

    Friend Property UseIsolatedJpegSession As Boolean

    ''' <summary>The user ticked «do not ask until the program closes» inside the JPEG question. Answering the question
    ''' alone never sets it (APP-BEHAVIOUR rule 5: only the user's choice switches a confirmation off).</summary>
    Friend Property JpegQuestionOffForRun As Boolean
        Get
            Return If(UseIsolatedJpegSession, _isolatedJpegQuestionOff, _sessionJpegQuestionOff)
        End Get
        Set(value As Boolean)
            If UseIsolatedJpegSession Then
                _isolatedJpegQuestionOff = value
            Else
                _sessionJpegQuestionOff = value
            End If
        End Set
    End Property

    Friend Property ConfirmationsOffProvider As Func(Of Boolean)
    Friend Property ColorPicker As Func(Of IntPtr, Color, Color?)
    Friend Property SaveFilePicker As Func(Of IntPtr, String, String, String, String)
    Friend Property ActiveGestureCancel As Func(Of Boolean)
    Friend Property IsProbeSession As Boolean

    Friend Event StateChanged As EventHandler
    Friend Event PixelsChanged As EventHandler
    Friend Event ThicknessExternalChanged As EventHandler
    ''' <summary>The adjustment panel opened, closed or was reset: its rows have to be built anew.</summary>
    Friend Event AdjustmentPanelChanged As EventHandler

    ''' <summary>The adjustment panel is open; drawing, cropping, turning, history and saving wait for it.</summary>
    Friend ReadOnly Property Adjusting As Boolean
        Get
            Return _adjusting
        End Get
    End Property

    Friend ReadOnly Property PendingAdjustment As EditorAdjustment
        Get
            Return _pending
        End Get
    End Property

    ''' <summary>What the canvas shows instead of the picture while values are pending; Nothing otherwise.</summary>
    Friend ReadOnly Property PreviewBitmap As Bitmap
        Get
            Return _preview
        End Get
    End Property

    Friend ReadOnly Property HasPendingAdjustment As Boolean
        Get
            Return _adjusting AndAlso Not _pending.IsNeutral
        End Get
    End Property

    ''' <summary>True while a command may change the picture.</summary>
    Friend ReadOnly Property CanEdit As Boolean
        Get
            Return Not _saving AndAlso Not _adjusting
        End Get
    End Property

    ''' <summary>Why an editing command is off while the adjustment panel is open; empty otherwise.</summary>
    Friend Function EditBlockedReason() As String
        If _adjusting Then Return Localization.T("Сначала примените или отмените коррекцию")
        Return ""
    End Function

    Friend ReadOnly Property ConfirmationsOff As Boolean
        Get
            Return If(ConfirmationsOffProvider IsNot Nothing, ConfirmationsOffProvider.Invoke(), False)
        End Get
    End Property

    Friend ReadOnly Property HasCropFrame As Boolean
        Get
            Return _document.HasCropFrame
        End Get
    End Property

    Friend ReadOnly Property CurrentTool As EditorTool
        Get
            Return _document.CurrentTool
        End Get
    End Property

    Friend ReadOnly Property CurrentColor As Color
        Get
            Return _document.CurrentColor
        End Get
    End Property

    Friend ReadOnly Property Thickness As Integer
        Get
            Return _document.Thickness
        End Get
    End Property

    Friend Function CanSaveOver() As Boolean
        Return Not _adjusting AndAlso
               EditorSaveRules.CanSaveOver(_document.ReplaceRefusal, _document.Changed, _saving)
    End Function

    Friend Function CanSaveAs() As Boolean
        Return Not _adjusting AndAlso EditorSaveRules.CanSaveAs(_saving)
    End Function

    Friend Function CanClose() As Boolean
        Return EditorSaveRules.CanClose(_saving)
    End Function

    Friend Function CanUndo() As Boolean
        Return Not _adjusting AndAlso EditorSaveRules.CanUndo(_document.CanUndo, _saving)
    End Function

    Friend Function CanRedo() As Boolean
        Return Not _adjusting AndAlso EditorSaveRules.CanRedo(_document.CanRedo, _saving)
    End Function

    Friend Function CanApplyCrop() As Boolean
        Return Not _adjusting AndAlso EditorSaveRules.CanApplyCrop(_document.HasCropFrame, _saving)
    End Function

    Friend Function SaveDisabledReason() As String
        If _saving Then Return Localization.T("Сохраняю..")
        If _adjusting Then Return EditBlockedReason()
        Return EditorSaveRules.SaveDisabledTooltip(_document.ReplaceRefusal, _document.Changed)
    End Function

    Friend Function CurrentStatusText() As String
        If Not String.IsNullOrEmpty(_statusOverride) Then Return _statusOverride
        If _document.HasCropFrame Then
            Return Localization.TF("обрезка: {0} × {1}", _document.CropRect.Width, _document.CropRect.Height)
        End If
        Return EditorSaveRules.StatusLine(_document.Width, _document.Height, _document.ReplaceRefusal,
                                          _document.Changed, _document.UndoCount, _document.EditsMade,
                                          _document.StepsWereDropped)
    End Function

    Friend Function CurrentStatusTone() As Tone
        If _saving Then Return Tone.Info
        If Not String.IsNullOrEmpty(_statusOverride) Then Return Tone.Danger
        Return Tone.Neutral
    End Function

    Friend Function TitleDetailText() As String
        If String.IsNullOrEmpty(_document.SourcePath) Then Return ""
        Return Localization.TF("Правка: {0}", Path.GetFileName(_document.SourcePath))
    End Function

    Friend Sub SelectTool(tool As EditorTool)
        If Not CanEdit Then Return
        _document.CurrentTool = tool
        If tool <> EditorTool.Crop AndAlso _document.HasCropFrame Then
            _document.ClearCropFrame()
        End If
        _statusOverride = ""
        RaiseStateChanged()
    End Sub

    Friend Sub SelectColor(value As Color)
        If _saving Then Return
        _document.CurrentColor = value
        RaiseStateChanged()
    End Sub

    Friend Sub PickColor(ownerHandle As IntPtr)
        If _saving OrElse ColorPicker Is Nothing Then Return
        Dim picked As Color? = ColorPicker.Invoke(ownerHandle, _document.CurrentColor)
        If picked.HasValue Then
            _document.CurrentColor = picked.Value
            RaiseStateChanged()
        End If
    End Sub

    Friend Sub SetThickness(value As Integer)
        If _saving Then Return
        Dim clamped As Integer = Math.Max(EditorDocument.Min_Thickness, Math.Min(EditorDocument.Max_Thickness, value))
        If clamped = _document.Thickness Then Return
        _document.Thickness = clamped
        RaiseStateChanged()
    End Sub

    Friend Sub StepThickness(delta As Integer)
        If _saving Then Return
        Dim nextVal As Integer = Math.Max(EditorDocument.Min_Thickness,
                                          Math.Min(EditorDocument.Max_Thickness, _document.Thickness + delta))
        If nextVal = _document.Thickness Then Return
        _document.Thickness = nextVal
        RaiseEvent ThicknessExternalChanged(Me, EventArgs.Empty)
        RaiseStateChanged()
    End Sub

    Friend Sub UpdateCropFrame(rect As Rectangle)
        If Not CanEdit Then Return
        _statusOverride = ""
        _document.SetCropFrame(rect)
        RaiseStateChanged()
    End Sub

    Friend Function ClearCropFrameIfAny() As Boolean
        If Not _document.HasCropFrame Then Return False
        _document.ClearCropFrame()
        _statusOverride = ""
        RaiseStateChanged()
        Return True
    End Function

    Friend Sub ApplyCrop()
        If Not CanEdit OrElse Not _document.HasCropFrame Then Return
        Dim err As String = Nothing
        If _document.ApplyCrop(err) Then
            _statusOverride = ""
            RaisePixelsChanged()
            RaiseStateChanged()
        ElseIf Not String.IsNullOrEmpty(err) Then
            _statusOverride = err
            RaiseStateChanged()
        Else
            _statusOverride = ""
            RaiseStateChanged()
        End If
    End Sub

    Friend Sub CommitBrush(points As IReadOnlyList(Of Point))
        If Not CanEdit Then Return
        _document.DrawBrush(points)
        _statusOverride = ""
        RaisePixelsChanged()
        RaiseStateChanged()
    End Sub

    Friend Sub CommitShape(tool As EditorTool, anchor As Point, current As Point, squared As Boolean)
        If Not CanEdit Then Return
        _document.DrawShape(tool, anchor, current, squared)
        _statusOverride = ""
        RaisePixelsChanged()
        RaiseStateChanged()
    End Sub

    ''' <summary>The picture without drawings, for the eraser's live preview; Nothing (with the reason in the
    ''' status line) when it cannot be built.</summary>
    Friend Function EraserUnderlay() As Bitmap
        If Not CanEdit Then Return Nothing
        Dim err As String = Nothing
        Dim underneath As Bitmap = _document.BasePicture(err)
        If underneath Is Nothing Then ReportEdit(False, err)
        Return underneath
    End Function

    Friend Sub CommitErase(points As IReadOnlyList(Of Point))
        If Not CanEdit Then Return
        Dim err As String = Nothing
        Dim erased As Boolean = _document.EraseStroke(points, err)
        ReportEdit(erased, err)
    End Sub

    ''' <summary>Asks for a line of text and places it at <paramref name="origin"/>; a cancelled or blank
    ''' answer leaves the picture alone.</summary>
    Friend Async Function PlaceTextAsync(session As IPageSession, origin As Point) As Task
        If Not CanEdit OrElse session Is Nothing OrElse _textDialogOpen Then Return

        Dim offered As Integer = If(_textSize > 0, _textSize, EditorImageOps.DefaultTextSize(_document.Height))
        Dim entry As New EditorTextEntry()
        _textDialogOpen = True
        Try
            Await session.ShowAsync(EditorWindow.PlaceText(offered, entry))
        Finally
            _textDialogOpen = False
        End Try
        If Not CanEdit OrElse String.IsNullOrWhiteSpace(entry.Text) Then Return

        _textSize = entry.Size
        Dim err As String = Nothing
        Dim placed As Boolean = _document.DrawText(entry.Text, origin, entry.Size, err)
        ReportEdit(placed, err)
    End Function

    Friend Sub RotateHalf()
        If Not CanEdit Then Return
        If ActiveGestureCancel IsNot Nothing Then ActiveGestureCancel.Invoke()
        Dim err As String = Nothing
        Dim turned As Boolean = _document.RotateHalf(err)
        ReportEdit(turned, err)
    End Sub

    Friend Sub OpenAdjustments()
        If Not CanEdit OrElse _document.Bitmap Is Nothing Then Return
        If ActiveGestureCancel IsNot Nothing Then ActiveGestureCancel.Invoke()
        _document.ClearCropFrame()

        Try
            _previewSource = EditorImageOps.ReducedCopy(_document.Bitmap, Preview_Max_Side)
        Catch ex As Exception
            AppFileLogger.LogException("Image editor: preparing the colour preview", ex)
            ReportEdit(False, Localization.TF("Не удалось изменить цвета: {0}", FailureText.Describe(ex)))
            Return
        End Try

        _adjusting = True
        _pending = EditorAdjustment.Neutral
        _statusOverride = ""
        RaiseEvent AdjustmentPanelChanged(Me, EventArgs.Empty)
        RaiseStateChanged()
    End Sub

    Friend Sub SetAdjustment(values As EditorAdjustment)
        If Not _adjusting OrElse _saving OrElse values Is Nothing Then Return
        _pending = values
        _statusOverride = ""
        _preview?.Dispose()
        _preview = Nothing
        If Not values.IsNeutral Then
            Try
                _preview = EditorImageOps.Adjust(_previewSource, values)
            Catch ex As Exception
                AppFileLogger.LogException("Image editor: computing the colour preview", ex)
                _statusOverride = Localization.TF("Не удалось изменить цвета: {0}", FailureText.Describe(ex))
            End Try
        End If
        RaisePixelsChanged()
        RaiseStateChanged()
    End Sub

    Friend Sub ResetAdjustment()
        If Not _adjusting OrElse _saving Then Return
        SetAdjustment(EditorAdjustment.Neutral)
        RaiseEvent AdjustmentPanelChanged(Me, EventArgs.Empty)
    End Sub

    ''' <summary>Closes the panel and leaves the picture and its history as they were.</summary>
    Friend Function CancelAdjustments() As Boolean
        If Not _adjusting OrElse _saving Then Return False
        CloseAdjustments()
        Return True
    End Function

    ''' <summary>Applies the pending values as one history step and closes the panel. On a failure the panel
    ''' stays open with its values and the status line says why.</summary>
    Friend Function ApplyAdjustments() As Boolean
        If Not _adjusting OrElse _saving Then Return False
        Dim err As String = Nothing
        If Not _pending.IsNeutral AndAlso Not _document.ApplyAdjustment(_pending, err) Then
            ReportEdit(False, err)
            Return False
        End If
        CloseAdjustments()
        Return True
    End Function

    ''' <summary>Frees the preview pictures; the window calls it when it closes.</summary>
    Friend Sub ReleasePreview()
        _adjusting = False
        _pending = EditorAdjustment.Neutral
        _preview?.Dispose()
        _preview = Nothing
        _previewSource?.Dispose()
        _previewSource = Nothing
    End Sub

    Private Sub CloseAdjustments()
        ReleasePreview()
        _statusOverride = ""
        RaiseEvent AdjustmentPanelChanged(Me, EventArgs.Empty)
        RaisePixelsChanged()
        RaiseStateChanged()
    End Sub

    Private Sub ReportEdit(changed As Boolean, errorText As String)
        If changed Then
            _statusOverride = ""
            RaisePixelsChanged()
            RaiseStateChanged()
        ElseIf Not String.IsNullOrEmpty(errorText) Then
            _statusOverride = errorText
            RaiseStateChanged()
        End If
    End Sub

    Friend Sub Rotate(clockwise As Boolean)
        If Not CanEdit Then Return
        If ActiveGestureCancel IsNot Nothing Then ActiveGestureCancel.Invoke()
        Dim err As String = Nothing
        If _document.Rotate(clockwise, err) Then
            _statusOverride = ""
            RaisePixelsChanged()
            RaiseStateChanged()
        ElseIf Not String.IsNullOrEmpty(err) Then
            _statusOverride = err
            RaiseStateChanged()
        End If
    End Sub

    Friend Sub Flip(horizontal As Boolean)
        If Not CanEdit Then Return
        If ActiveGestureCancel IsNot Nothing Then ActiveGestureCancel.Invoke()
        Dim err As String = Nothing
        If _document.Flip(horizontal, err) Then
            _statusOverride = ""
            RaisePixelsChanged()
            RaiseStateChanged()
        ElseIf Not String.IsNullOrEmpty(err) Then
            _statusOverride = err
            RaiseStateChanged()
        End If
    End Sub

    Friend Sub Undo()
        If Not CanEdit Then Return
        If ActiveGestureCancel IsNot Nothing Then ActiveGestureCancel.Invoke()
        If _document.Undo() Then
            _statusOverride = ""
            RaisePixelsChanged()
            RaiseStateChanged()
        End If
    End Sub

    Friend Sub Redo()
        If Not CanEdit Then Return
        If ActiveGestureCancel IsNot Nothing Then ActiveGestureCancel.Invoke()
        If _document.Redo() Then
            _statusOverride = ""
            RaisePixelsChanged()
            RaiseStateChanged()
        End If
    End Sub

    Friend Async Function SaveOverAsync(session As IPageSession) As Task(Of Boolean)
        If Not CanSaveOver() Then
            _statusOverride = ""
            RaiseStateChanged()
            Return False
        End If
        If Not Await ConfirmJpegIfNeededAsync(_document.SourcePath, session) Then Return False
        Return Await WriteToAsync(_document.SourcePath, overOriginal:=True, session:=session)
    End Function

    Friend Async Function SaveAsAsync(session As IPageSession) As Task(Of Boolean)
        If Not CanEdit OrElse SaveFilePicker Is Nothing Then Return False
        Dim ownerHandle As IntPtr = If(session IsNot Nothing, session.OwnerHandle, IntPtr.Zero)
        Dim initialDir As String = If(String.IsNullOrEmpty(_document.SaveAsFolder),
                                      If(String.IsNullOrEmpty(_document.SourcePath), "", Path.GetDirectoryName(_document.SourcePath)),
                                      _document.SaveAsFolder)
        Dim defaultName As String = EditorSaveRules.DefaultSaveAsFileName(_document.SourcePath, _document.SaveAsStem)
        Dim filter As String = EditorSaveRules.SaveFilter(EditorSaveRules.PreferredExtension(_document.SourcePath))

        Dim target As String = SaveFilePicker.Invoke(ownerHandle, initialDir, defaultName, filter)
        If String.IsNullOrEmpty(target) Then Return False
        If ArchivePaths.IsUnderArchiveCache(target) Then
            _statusOverride = Localization.T("Сюда сохранить нельзя: это временная папка архива")
            RaiseStateChanged()
            Return False
        End If

        Dim overOriginal As Boolean = String.Equals(target, _document.SourcePath, StringComparison.OrdinalIgnoreCase)
        ' Picking the original in the file dialog re-compresses it as "Save" does, and the system's
        ' "replace?" does not say that quality is lost.
        If overOriginal AndAlso Not Await ConfirmJpegIfNeededAsync(target, session) Then Return False
        Return Await WriteToAsync(target, overOriginal, session)
    End Function

    Friend Async Function ConfirmJpegIfNeededAsync(targetPath As String, session As IPageSession) As Task(Of Boolean)
        If Not EditorSaveRules.NeedsJpegConfirmation(targetPath, JpegQuestionOffForRun, ConfirmationsOff) Then
            Return True
        End If
        If session Is Nothing Then Return False

        Dim question As QuestionDialog = EditorWindow.JpegRecompress(_ctx, Me)
        If question.SkipWhen IsNot Nothing AndAlso question.SkipWhen.Invoke() Then
            Return String.Equals(question.SkippedAnswer, "save", StringComparison.Ordinal)
        End If

        Dim outcome As DialogOutcome = Await session.ShowAsync(question)
        If outcome Is Nothing OrElse Not String.Equals(outcome.AnswerId, "save", StringComparison.Ordinal) Then
            Return False
        End If
        If outcome.OptionChecked Then JpegQuestionOffForRun = True
        Return True
    End Function

    ''' <summary>Peels one layer on Escape: gesture in flight -> adjustment panel -> crop frame -> close request.
    ''' Returns True when an inner layer was peeled (window stays open).</summary>
    Friend Function HandleEscapePeel() As Boolean
        If _saving Then Return True
        If ActiveGestureCancel IsNot Nothing AndAlso ActiveGestureCancel.Invoke() Then Return True
        If CancelAdjustments() Then Return True
        If ClearCropFrameIfAny() Then Return True
        Return False
    End Function

    ''' <summary>Whether the window may close right now without cancelling and asking a question.</summary>
    Friend Function CanCloseImmediately() As Boolean
        If _saving Then Return False
        If _discardConfirmed Then Return True
        If HasPendingAdjustment Then Return False
        If Not _document.Changed Then Return True
        If Not String.IsNullOrEmpty(_savedPath) Then Return True
        Return False
    End Function

    Friend Function BuildResult() As EditorResult
        If String.IsNullOrEmpty(_savedPath) Then Return Nothing
        Return New EditorResult(_savedPath, _savedOverOriginal)
    End Function

    Friend Async Function RequestCloseAsync(session As IPageSession) As Task
        If _saving Then Return
        If CanCloseImmediately() Then
            session?.CloseWindow(BuildResult())
            Return
        End If
        If _closeQuestionOpen OrElse session Is Nothing Then Return

        _closeQuestionOpen = True
        Dim outcome As DialogOutcome
        Try
            outcome = Await session.ShowAsync(EditorWindow.Unsaved())
        Finally
            _closeQuestionOpen = False
        End Try

        Dim answerId As String = If(outcome?.AnswerId, "cancel")
        Select Case answerId
            Case "save"
                If _adjusting AndAlso Not ApplyAdjustments() Then Return
                If _document.ReplaceRefusal = ImageFileWriter.ReplaceRefusal.None Then
                    Await SaveOverAsync(session)
                Else
                    Await SaveAsAsync(session)
                End If
            Case "discard"
                _discardConfirmed = True
                session.CloseWindow(Nothing)
        End Select
    End Function

    Friend Sub ApplyProbeScene(state As String)
        IsProbeSession = True
        _saving = False
        _statusOverride = ""
        _discardConfirmed = False
        _savedPath = ""
        _savedOverOriginal = False
        ReleasePreview()

        Dim replacement As EditorDocument = Nothing
        Select Case If(state, "default")
            Case "changed"
                replacement = EditorDocument.Probe()
                replacement.DrawBrush(New Point() {New Point(120, 120), New Point(420, 260)})
                replacement.DrawShape(EditorTool.RectangleOutline, New Point(500, 180), New Point(900, 520), squared:=False)
            Case "crop"
                replacement = EditorDocument.Probe()
                replacement.CurrentTool = EditorTool.Crop
                replacement.SetCropFrame(New Rectangle(200, 150, 900, 560))
            Case "refused"
                replacement = EditorDocument.Probe()
                replacement.ReplaceRefusal = ImageFileWriter.ReplaceRefusal.ReadOnlyAttribute
            Case "saving"
                replacement = EditorDocument.Probe()
                replacement.DrawBrush(New Point() {New Point(120, 120), New Point(320, 200)})
                _saving = True
                _statusOverride = Localization.T("Сохраняю..")
            Case "failed"
                replacement = EditorDocument.Probe()
                replacement.DrawBrush(New Point() {New Point(120, 120), New Point(320, 200)})
                _statusOverride = Localization.TF("Не удалось сохранить: {0}", Localization.T("нет прав на запись"))
            Case "steps-dropped"
                Using baseBmp As New Bitmap(1600, 1000, System.Drawing.Imaging.PixelFormat.Format32bppArgb)
                    Using g As Graphics = Graphics.FromImage(baseBmp)
                        Using bg As New SolidBrush(Color.FromArgb(255, 48, 72, 96))
                            g.FillRectangle(bg, 0, 0, baseBmp.Width, baseBmp.Height)
                        End Using
                    End Using
                    Dim tightStack As New EditorUndoStack(maxSteps:=2, maxBytes:=EditorUndoStack.Default_Max_Bytes)
                    replacement = EditorDocument.FromBitmap(baseBmp, "sample.jpg",
                                                            ImageFileWriter.ReplaceRefusal.None,
                                                            exifAutoRotate:=True,
                                                            undoHistory:=tightStack)
                End Using
                replacement.DrawBrush(New Point() {New Point(100, 100), New Point(200, 100)})
                replacement.DrawBrush(New Point() {New Point(100, 200), New Point(200, 200)})
                replacement.DrawBrush(New Point() {New Point(100, 300), New Point(200, 300)})
            Case Else
                replacement = EditorDocument.Probe()
        End Select

        Dim old As EditorDocument = _document
        _document = replacement
        old?.Dispose()
        If String.Equals(state, "adjust", StringComparison.Ordinal) Then
            OpenAdjustments()
            SetAdjustment(New EditorAdjustment(brightness:=20, contrastPercent:=120))
        Else
            RaiseEvent AdjustmentPanelChanged(Me, EventArgs.Empty)
        End If
        RaisePixelsChanged()
        RaiseStateChanged()
    End Sub

    Private Async Function WriteToAsync(targetPath As String, overOriginal As Boolean,
                                        session As IPageSession) As Task(Of Boolean)
        _saving = True
        _statusOverride = Localization.T("Сохраняю..")
        RaiseStateChanged()

        Dim ct As CancellationToken = If(session IsNot Nothing, session.Cancel, CancellationToken.None)
        Dim errorText As String = Await _document.SaveAsync(targetPath, overOriginal, ct)
        _saving = False

        If Not String.IsNullOrEmpty(errorText) Then
            _statusOverride = errorText
            RaiseStateChanged()
            Return False
        End If

        _statusOverride = ""
        _savedPath = targetPath
        _savedOverOriginal = overOriginal
        RaiseStateChanged()
        session?.CloseWindow(BuildResult())
        Return True
    End Function

    Private Sub RaiseStateChanged()
        RaiseEvent StateChanged(Me, EventArgs.Empty)
    End Sub

    Private Sub RaisePixelsChanged()
        RaiseEvent PixelsChanged(Me, EventArgs.Empty)
    End Sub

End Class
#End If
