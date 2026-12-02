#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Drawing
Imports System.IO
Imports System.Windows.Forms

' The viewer's side of the image editor (SPECIFICATION_IMAGE_EDITOR_DOTNET10.md §2, §9.7):
' a toolbar button, a menu entry, and what the list does once a file has been written.
'
' Everything else lives in Image_Editor_Form. This partial deliberately knows nothing
' about encoders, EXIF or temporary files - it hands over a path and gets one back
' (invariant 6), which is what keeps the editor out of the navigation code and the file
' list out of the editor.
'
' Modern-only, like the editor itself: the x86 viewer gets neither button nor menu entry.
Partial Public Class Main_Form

    Private WithEvents btn_Edit As Button

    ''' <summary>Creates the "Edit" toolbar button. Called from BuildModernLayout right
    ''' after the translate buttons, so it inherits the uniform chrome and joins the
    ''' overflow set.
    '''
    ''' The button's picture and accessible name both come from IconMap.</summary>
    Friend Sub BuildImageEditorToolbarControls(host As Panel)
        If btn_Edit IsNot Nothing OrElse host Is Nothing Then Return
        btn_Edit = New Button With {
            .Name = "btn_Edit",
            .Text = "",
            .AutoSize = True,
            .TabStop = False,
            .Visible = False,
            .AccessibleName = Localization.T("Редактировать")
        }
        host.Controls.Add(btn_Edit)
        ApplyCatalogGlyph(btn_Edit, 20)
        ' Collapsed until something editable is actually on screen. Visible = False on
        ' its own would not survive the first LayoutToolbar (PlaceControl force-shows
        ' whatever it lays out), so the button has to start in the hidden set.
        SetToolbarItemHidden(btn_Edit, True)
    End Sub

    ''' <summary>Re-applies the button's language-dependent text. Called from
    ''' InitializeTooltips and LngCh.</summary>
    Friend Sub LocalizeImageEditor()
        If btn_Edit Is Nothing Then Return
        btn_Edit.AccessibleName = Localization.T("Редактировать")
        If toolTip IsNot Nothing Then
            toolTip.SetToolTip(btn_Edit, Localization.T("Открыть изображение в редакторе"))
        End If
    End Sub

    ''' <summary>
    ''' Opens the editor on the current file. Modal (ShowDialog): while an edit is in
    ''' progress the slideshow or a stray key must not move the file out from under it.
    ''' </summary>
    Friend Sub ShowImageEditor()
        If Not IsCurrentStillImage() Then Return
        ' The editor button is hidden for a container, but the middle-click menu and a
        ' hotkey reach this directly. Saving means re-packing, which is the deferred
        ' writer (026_SPECIFICATION_SECURE_CONTAINER_FD_SEC_DOTNET10.md §7).
        If SecureBlocksWritingAction() Then Return
        Dim filePath As String = Current_File_Name
        If String.IsNullOrEmpty(filePath) Then Return

        SlideShowStop()

        Dim refusal As String = Nothing
        Dim document As EditorDocument = EditorDocument.TryLoad(filePath, Is_Exif_AutoRotate, refusal)
        If document Is Nothing Then
            lbl_Status.Text = Localization.T("Не удалось открыть изображение для правки")
            Return
        End If
        If IsArchiveMode() Then document.SetSaveAsDefaults(archive_Return_Folder, ArchiveDisplayName(filePath))
        Dim result As EditorResult = TryCast(KitWindows.OpenModal(Me, EditorWindow.Window(ViewerPageContext.Current, document)), EditorResult)
        document.Dispose()
        If result Is Nothing OrElse String.IsNullOrEmpty(result.SavedPath) Then Return
        AfterEditorSaved(result.SavedPath, result.SavedOverOriginal)
    End Sub

    ''' <summary>
    ''' What the viewer does with a file the editor just wrote (§9.7).
    '''
    ''' Three cases, and they differ only in what the file list already knows:
    '''   * over the original - the list is right, the pixels on screen are stale;
    '''   * a new file in the same folder - the list has never heard of it;
    '''   * a new file elsewhere - not this folder's business, just say where it went.
    ''' </summary>
    Private Sub AfterEditorSaved(savedPath As String, savedOverOriginal As Boolean)
        If savedOverOriginal Then
            ' Release the image AND its stream before re-reading (ReleaseActiveMedia also
            ' clears current_Loaded_File_Name, without which the dispatcher would decide
            ' the file is already loaded and skip the redraw).
            ReleaseActiveMedia()
            ' The pixel grid may have changed; cached OCR boxes no longer line up. Same
            ' reset the rotate hotkey does.
            current_Overlay_Document = Nothing
            ReadShowMediaFile(Mode_SetFile)
            lbl_Status.Text = Localization.TF("Сохранено: {0}", Path.GetFileName(savedPath))
            Return
        End If

        Dim savedFolder As String = Path.GetDirectoryName(savedPath)
        If String.Equals(savedFolder, Current_Folder_Path, StringComparison.OrdinalIgnoreCase) Then
            ' The folder gained a file the list does not have. Re-read it and land on
            ' what was just made - showing anything else would be the surprising answer.
            ProcessArgument(savedPath)
            lbl_Status.Text = Localization.TF("Сохранено: {0}", Path.GetFileName(savedPath))
            Return
        End If

        lbl_Status.Text = Localization.TF("Сохранено в: {0}", savedPath)
    End Sub

    Private Sub btn_Edit_Click(sender As Object, e As EventArgs) Handles btn_Edit.Click
        ShowImageEditor()
    End Sub

End Class

''' <summary>
''' System common-dialog host for the kit image editor (colour picker and Save As dialog, structure 6.5).
''' Kept outside <c>src/Ui</c> so declarations stay free of WinForms dialog types (S3/S6).
''' </summary>
Friend NotInheritable Class EditorSystemDialogs

    Private Shared _sessionCustomColors As Integer()

    Private Sub New()
    End Sub

    Friend Shared Function PickColor(ownerHandle As IntPtr, current As Color) As Color?
        Using dialog As New ColorDialog()
            dialog.FullOpen = True
            dialog.AnyColor = True
            dialog.Color = current
            If _sessionCustomColors IsNot Nothing Then dialog.CustomColors = _sessionCustomColors
            Dim result As DialogResult = If(ownerHandle <> IntPtr.Zero,
                                            dialog.ShowDialog(New HandleOwner(ownerHandle)),
                                            dialog.ShowDialog())
            If result <> DialogResult.OK Then Return Nothing
            _sessionCustomColors = dialog.CustomColors
            Return dialog.Color
        End Using
    End Function

    Friend Shared Function PickSavePath(ownerHandle As IntPtr, initialDirectory As String,
                                        fileName As String, filter As String) As String
        Using dialog As New SaveFileDialog()
            dialog.Title = Localization.T("Сохранить как..")
            If Not String.IsNullOrEmpty(initialDirectory) AndAlso Directory.Exists(initialDirectory) Then
                dialog.InitialDirectory = initialDirectory
            End If
            dialog.FileName = If(fileName, "")
            dialog.OverwritePrompt = True
            dialog.AddExtension = True
            dialog.Filter = If(filter, EditorSaveRules.SaveFilter(".png"))
            dialog.FilterIndex = 1
            Dim result As DialogResult = If(ownerHandle <> IntPtr.Zero,
                                            dialog.ShowDialog(New HandleOwner(ownerHandle)),
                                            dialog.ShowDialog())
            If result <> DialogResult.OK Then Return ""
            Return dialog.FileName
        End Using
    End Function

    Private NotInheritable Class HandleOwner
        Implements IWin32Window

        Private ReadOnly _handle As IntPtr

        Friend Sub New(handle As IntPtr)
            _handle = handle
        End Sub

        Public ReadOnly Property Handle As IntPtr Implements IWin32Window.Handle
            Get
                Return _handle
            End Get
        End Property
    End Class

End Class
#End If
