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
Imports Fms.UiKit.Model

''' <summary>
''' View-model state and interaction coordinator for the kit image editor window (slice 23-O).
''' Owns save workflow, close confirmation, escape peeling and status messages over <see cref="EditorDocument"/>.
''' </summary>
Friend NotInheritable Class EditorModel

    Private Shared _sessionJpegConfirmed As Boolean

    Private ReadOnly _ctx As ViewerPageContext
    Private _document As EditorDocument
    Private _saving As Boolean
    Private _statusOverride As String = ""
    Private _savedPath As String = ""
    Private _savedOverOriginal As Boolean
    Private _discardConfirmed As Boolean
    Private _closeQuestionOpen As Boolean
    Private _isolatedJpegConfirmed As Boolean

    Friend Sub New(ctx As ViewerPageContext, document As EditorDocument)
        If document Is Nothing Then Throw New ArgumentNullException(NameOf(document))
        _ctx = ctx
        _document = document
        ConfirmationsOffProvider = Function() Is_no_request_before_file_operation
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

    Friend Property JpegConfirmed As Boolean
        Get
            Return If(UseIsolatedJpegSession, _isolatedJpegConfirmed, _sessionJpegConfirmed)
        End Get
        Set(value As Boolean)
            If UseIsolatedJpegSession Then
                _isolatedJpegConfirmed = value
            Else
                _sessionJpegConfirmed = value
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
        Return EditorSaveRules.CanSaveOver(_document.ReplaceRefusal, _document.Changed, _saving)
    End Function

    Friend Function CanSaveAs() As Boolean
        Return EditorSaveRules.CanSaveAs(_saving)
    End Function

    Friend Function CanClose() As Boolean
        Return EditorSaveRules.CanClose(_saving)
    End Function

    Friend Function CanUndo() As Boolean
        Return EditorSaveRules.CanUndo(_document.CanUndo, _saving)
    End Function

    Friend Function CanRedo() As Boolean
        Return EditorSaveRules.CanRedo(_document.CanRedo, _saving)
    End Function

    Friend Function CanApplyCrop() As Boolean
        Return EditorSaveRules.CanApplyCrop(_document.HasCropFrame, _saving)
    End Function

    Friend Function SaveDisabledReason() As String
        If _saving Then Return Localization.T("Сохраняю..")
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

    Friend Function TitleDetailText() As String
        If String.IsNullOrEmpty(_document.SourcePath) Then Return ""
        Return Localization.TF("Правка: {0}", Path.GetFileName(_document.SourcePath))
    End Function

    Friend Sub SelectTool(tool As EditorTool)
        If _saving Then Return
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
        If _saving Then Return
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
        If _saving OrElse Not _document.HasCropFrame Then Return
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
        If _saving Then Return
        _document.DrawBrush(points)
        _statusOverride = ""
        RaisePixelsChanged()
        RaiseStateChanged()
    End Sub

    Friend Sub CommitShape(tool As EditorTool, anchor As Point, current As Point, squared As Boolean)
        If _saving Then Return
        _document.DrawShape(tool, anchor, current, squared)
        _statusOverride = ""
        RaisePixelsChanged()
        RaiseStateChanged()
    End Sub

    Friend Sub Rotate(clockwise As Boolean)
        If _saving Then Return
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
        If _saving Then Return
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
        If _saving Then Return
        If ActiveGestureCancel IsNot Nothing Then ActiveGestureCancel.Invoke()
        If _document.Undo() Then
            _statusOverride = ""
            RaisePixelsChanged()
            RaiseStateChanged()
        End If
    End Sub

    Friend Sub Redo()
        If _saving Then Return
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
        If _saving OrElse SaveFilePicker Is Nothing Then Return False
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
        Return Await WriteToAsync(target, overOriginal, session)
    End Function

    Friend Async Function ConfirmJpegIfNeededAsync(targetPath As String, session As IPageSession) As Task(Of Boolean)
        If Not EditorSaveRules.NeedsJpegConfirmation(targetPath, JpegConfirmed, ConfirmationsOff) Then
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
        JpegConfirmed = True
        Return True
    End Function

    ''' <summary>Peels one layer on Escape: gesture in flight -> crop frame -> close request.
    ''' Returns True when an inner layer was peeled (window stays open).</summary>
    Friend Function HandleEscapePeel() As Boolean
        If _saving Then Return True
        If ActiveGestureCancel IsNot Nothing AndAlso ActiveGestureCancel.Invoke() Then Return True
        If ClearCropFrameIfAny() Then Return True
        Return False
    End Function

    ''' <summary>Whether the window may close right now without cancelling and asking a question.</summary>
    Friend Function CanCloseImmediately() As Boolean
        If _saving Then Return False
        If Not _document.Changed Then Return True
        If Not String.IsNullOrEmpty(_savedPath) Then Return True
        If _discardConfirmed Then Return True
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
