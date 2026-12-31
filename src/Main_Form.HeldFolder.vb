#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic

' FMSWIN-1453: a folder of another computer opened by "Open files" is listed and described, and nothing is
' shown, played or fetched until the person asks. The description is the empty-state text of panel_Media;
' a click on it, Space or "next" shows the first file.
Partial Class Main_Form

    ''' <summary>The folder waiting for the person; it holds only while it is the current folder.</summary>
    Private held_Folder_Path As String = ""
    Private held_Folder_Name As String = ""
    Private held_Computer_Name As String = ""
    Private held_Click_Hooked As Boolean

    Private Function IsFolderHeld() As Boolean
        Return held_Folder_Path <> "" AndAlso String.Equals(held_Folder_Path, Current_Folder_Path, StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>Lists the folder just made current and describes it instead of showing its first file.
    ''' No prefetch starts here: every fetch begins in the display path, which is not entered.</summary>
    Private Sub EnterHeldFolder(resource As ResourceDescriptor)
        CancelFolderScan()
        is_Nav_Backwards = False
        current_File_Index = 0
        Current_File_Name = ""
        Current_Image_Path = ""
        Dim listed As Boolean = LoadFiles()
        If listed Then ClearExternalInputState()

        BlankActiveMediaSurface()
        is_PictureBox1_Visible = False
        is_PictureBox2_Visible = False
        lbl_File_Number.Text = ""
        lbl_Current_File.Text = ""
        UpdateControlVisibility()
        If Not listed Then Return

        lbl_Status.Text = ""
        held_Folder_Path = Current_Folder_Path
        held_Folder_Name = If(resource.DisplayName, "")
        held_Computer_Name = MyDevicesListModel.ComputerName(resource.ExchangeDeviceName)
        If Not held_Click_Hooked AndAlso panel_Media IsNot Nothing Then
            held_Click_Hooked = True
            AddHandler panel_Media.MouseClick, AddressOf HeldSurfaceClicked
        End If
        UpdateContentWindowTitle()
        ShowEmptyState()
    End Sub

    Private Sub ForgetHeldFolder()
        held_Folder_Path = ""
    End Sub

    ''' <summary>Current remote folder surface model when an active resource session matches the open folder.</summary>
    Private Function CurrentRemoteFolderSurfaceModel() As RemoteFolderSurfaceModel
        Dim session As ResourceSession = ActiveResourceSession()
        If session Is Nothing OrElse session.Resource Is Nothing Then Return RemoteFolderSurfaceModel.None
        If Not String.Equals(session.Locator, Current_Folder_Path, StringComparison.OrdinalIgnoreCase) Then
            Return RemoteFolderSurfaceModel.None
        End If
        Return RemoteFolderSurfaceRules.BuildModel(session, total_File_Count, IsFolderHeld())
    End Function

    ''' <summary>Immediate child subfolder count of the active remote folder, or 0 for local/closed folders.</summary>
    Private Function ActiveRemoteSubfolderCount() As Integer
        Return CurrentRemoteFolderSurfaceModel().Subfolders.Count
    End Function

    ''' <summary>The lines of the surface: a held or remote folder's description, else <paramref name="emptyLines"/>.</summary>
    Private Function HeldFolderLines(emptyLines As String()) As String()
        Dim remoteModel As RemoteFolderSurfaceModel = CurrentRemoteFolderSurfaceModel()
        If remoteModel.IsRemote Then
            Return RemoteFolderSurfaceRules.SurfaceLines(remoteModel, CurrentEmptyFolderHiddenSummary())
        End If
        If Not IsFolderHeld() Then Return emptyLines
        Dim lines As New List(Of String) From {held_Folder_Name}
        If held_Computer_Name <> "" Then lines.Add(Localization.TF("Компьютер: {0}", Localization.LtrValue(held_Computer_Name)))
        If total_File_Count > 0 Then
            lines.Add(Localization.TF("Файлов: {0}", total_File_Count))
            lines.Add(Localization.T("Щёлкните здесь или нажмите пробел, чтобы показать первый файл"))
        Else
            lines.AddRange(emptyLines)
        End If
        Return lines.ToArray()
    End Function

    Private Sub HeldSurfaceClicked(sender As Object, e As MouseEventArgs)
        If e.Button <> MouseButtons.Left OrElse Not IsFolderHeld() OrElse total_File_Count <= 0 Then Return
        current_File_Index = 0
        ReadShowMediaFile(Mode_SetFile, bypass_Throttle:=True)
    End Sub

End Class
#End If
