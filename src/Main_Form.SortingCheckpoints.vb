#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text.Json
Imports System.Threading
Imports System.Windows.Forms

Partial Public Class Main_Form
    Private Const SortingCheckpointKey As String = "SortingCheckpoints"

    Public NotInheritable Class SortingCheckpoint
        Public Property FilePath As String
        Public Property SavedUtc As DateTimeOffset
    End Class

    Private Shared Function CheckpointFolder(filePath As String) As String
        If String.IsNullOrEmpty(filePath) OrElse Not Path.IsPathFullyQualified(filePath) Then Return Nothing
        Dim kind = MediaKindClassifier.KindOf(filePath)
        If kind <> MediaKind.Image AndAlso kind <> MediaKind.Video Then Return Nothing
        Try
            Dim fullPath = Path.GetFullPath(filePath)
            Dim root = Path.GetPathRoot(fullPath)
            If root.Length <> 3 OrElse root(1) <> ":"c Then Return Nothing
            If New DriveInfo(root).DriveType = DriveType.Network Then Return Nothing
            Return Path.GetDirectoryName(fullPath)
        Catch ex As ArgumentException
            Return Nothing
        Catch ex As IOException
            Return Nothing
        End Try
    End Function

    Private Shared Function ReadSortingCheckpoints() As List(Of SortingCheckpoint)
        Dim stored = GetSetting(App_name, Second_App_Name, SortingCheckpointKey, "[]")
        Try
            Dim entries = JsonSerializer.Deserialize(Of List(Of SortingCheckpoint))(stored)
            If entries IsNot Nothing Then
                Return entries.Where(Function(entry) entry IsNot Nothing AndAlso CheckpointFolder(entry.FilePath) IsNot Nothing).
                    OrderByDescending(Function(entry) entry.SavedUtc).
                    DistinctBy(Function(entry) CheckpointFolder(entry.FilePath), StringComparer.OrdinalIgnoreCase).ToList()
            End If
        Catch ex As JsonException
            AppFileLogger.LogException("Reading sorting checkpoints", ex)
        End Try
        Return New List(Of SortingCheckpoint)()
    End Function

    Private Sub ChangeSortingCheckpoints(change As Func(Of List(Of SortingCheckpoint), Boolean), Optional onSaved As Action(Of Boolean) = Nothing)
        Try
            Using gate As New Mutex(False, "Local\SZA.FastMediaSorter.SortingCheckpoints")
                Try
                    If Not gate.WaitOne(0) Then
                        Notify(Localization.T("Не удалось изменить точки сортировки"), NotifyLevel.Warning)
                        Return
                    End If
                Catch ex As AbandonedMutexException
                    ' A previous writer exited. The registry value is replaced in a single write.
                End Try
                Dim replaced As Boolean
                Try
                    Dim entries = ReadSortingCheckpoints()
                    replaced = change(entries)
                    SaveSetting(App_name, Second_App_Name, SortingCheckpointKey, JsonSerializer.Serialize(entries))
                Finally
                    gate.ReleaseMutex()
                End Try
                onSaved?.Invoke(replaced)
            End Using
        Catch ex As Exception When TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is ArgumentException OrElse TypeOf ex Is System.Security.SecurityException
            AppFileLogger.LogException("Writing sorting checkpoints", ex)
            Notify(Localization.T("Не удалось изменить точки сортировки"), NotifyLevel.Warning)
        End Try
    End Sub

    Private Function CurrentCheckpointFolder() As String
        If IsArchiveMode() OrElse IsArchiveOpenPending() OrElse IsResourceMode() OrElse
           resource_Pending IsNot Nothing OrElse IsSecureContentOnScreen() OrElse IsLiveBroadcastActive() Then Return Nothing
        Return CheckpointFolder(Current_Image_Path)
    End Function

    Private Sub SaveCurrentSortingCheckpoint()
        Dim folder = CurrentCheckpointFolder()
        Dim filePath = Current_Image_Path
        If folder Is Nothing OrElse Not File.Exists(filePath) Then Return
        Dim entry As New SortingCheckpoint With {.FilePath = Path.GetFullPath(filePath), .SavedUtc = DateTimeOffset.UtcNow}
        ChangeSortingCheckpoints(
            Function(entries)
                Dim replaced = entries.RemoveAll(Function(item) SameCheckpointFolder(item, folder)) > 0
                entries.Add(entry)
                Return replaced
            End Function,
            Sub(replaced)
                Dim caption = If(replaced,
                                 Localization.TF("Точка сортировки заменена: {0} / {1}", Localization.LtrValue(CheckpointFolderName(folder)), Localization.LtrValue(Path.GetFileName(filePath))),
                                 Localization.TF("Точка сортировки сохранена: {0} / {1}", Localization.LtrValue(CheckpointFolderName(folder)), Localization.LtrValue(Path.GetFileName(filePath))))
                Notify(caption, NotifyLevel.Info)
            End Sub)
    End Sub

    Private Shared Function SameCheckpointFolder(entry As SortingCheckpoint, folder As String) As Boolean
        Return String.Equals(CheckpointFolder(entry.FilePath), folder, StringComparison.OrdinalIgnoreCase)
    End Function

    Private Shared Function CheckpointFolderName(folder As String) As String
        Dim name = Path.GetFileName(folder)
        Return If(name.Length = 0, folder, name)
    End Function

    Private Sub PopulateSortingCheckpointMenu(menu As ToolStripMenuItem)
        While menu.DropDownItems.Count > 0
            Dim item = menu.DropDownItems(0)
            menu.DropDownItems.RemoveAt(0)
            item.Dispose()
        End While
        Dim entries = ReadSortingCheckpoints()
        If entries.Count = 0 Then
            menu.DropDownItems.Add(New ToolStripMenuItem(Localization.T("Откройте медиафайл и сохраните первую точку сортировки.")) With {.Enabled = False})
            Return
        End If

        Dim removeMenu As New ToolStripMenuItem(Localization.T("Удалить"))
        For Each entry In entries
            Dim folder = CheckpointFolder(entry.FilePath)
            Dim label = String.Join(" · ", Localization.LtrValue(CheckpointFolderName(folder)),
                                    Localization.LtrValue(Path.GetFileName(entry.FilePath)), entry.SavedUtc.ToLocalTime().ToString("g"))
            Dim openItem As New ToolStripMenuItem(label) With {.ToolTipText = Localization.LtrValue(folder)}
            AddHandler openItem.Click, Sub() OpenSortingCheckpoint(entry)
            menu.DropDownItems.Add(openItem)

            Dim removeItem As New ToolStripMenuItem(label) With {.ToolTipText = Localization.LtrValue(folder)}
            AddHandler removeItem.Click, Sub() RemoveSortingCheckpoint(entry)
            removeMenu.DropDownItems.Add(removeItem)
        Next
        menu.DropDownItems.Add(New ToolStripSeparator())
        menu.DropDownItems.Add(removeMenu)
        Dim clearItem As New ToolStripMenuItem(Localization.T("Очистить точки сортировки"))
        AddHandler clearItem.Click, Sub() ClearSortingCheckpoints()
        menu.DropDownItems.Add(clearItem)
    End Sub

    Private Sub RemoveSortingCheckpoint(entry As SortingCheckpoint)
        ChangeSortingCheckpoints(Function(entries) entries.RemoveAll(
            Function(item) SameCheckpointFolder(item, CheckpointFolder(entry.FilePath)) AndAlso item.SavedUtc = entry.SavedUtc) > 0)
    End Sub

    Private Sub ClearSortingCheckpoints()
        If AskDialogs.Choose(Me, AskSpecs.ClearSortingCheckpoints()) <> 0 Then Return
        ChangeSortingCheckpoints(Function(entries)
                                     entries.Clear()
                                     Return False
                                 End Function)
    End Sub

    Private Sub OpenSortingCheckpoint(entry As SortingCheckpoint)
        Dim folder = CheckpointFolder(entry.FilePath)
        If folder Is Nothing Then Return
        If File.Exists(entry.FilePath) Then
            ProcessArgument(entry.FilePath)
            Return
        End If

        Dim folderExists = Directory.Exists(folder)
        Dim result = AskDialogs.Choose(Me, AskSpecs.MissingSortingCheckpoint(entry.FilePath, folder, folderExists))
        If result = If(folderExists, 1, 0) Then RemoveSortingCheckpoint(entry)
        If folderExists AndAlso result = 0 Then ProcessArgument(folder)
    End Sub
End Class
#End If
