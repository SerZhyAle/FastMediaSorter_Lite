Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>The stock Windows folder and file dialogs of structure/sm-scheduled.md 7.5 (ticket FMSWIN-0403, slices 14-D
''' and 14-F): the folder picker of D5 and the export / import file dialogs of page scheduled.</summary>
Friend NotInheritable Class ScheduledFileDialogs

    Private Sub New()
    End Sub

    ''' <summary>Stock folder dialog over <paramref name="owner"/>; Nothing = no change. A chosen folder replaces a
    ''' resource or Google Drive location.</summary>
    Friend Shared Function PickFolderAsync(owner As IntPtr, current As ScheduledLocation,
                                           recursive As Boolean) As Task(Of ScheduledLocation)
        Using dialog As New FolderBrowserDialog()
            If current IsNot Nothing AndAlso current.Kind = ScheduledLocationKind.Path AndAlso
               Not String.IsNullOrWhiteSpace(current.Path) AndAlso Directory.Exists(current.Path.Trim()) Then
                dialog.SelectedPath = current.Path.Trim()
            End If
            If dialog.ShowDialog(New ScheduledPage.OwnerWindowHandle(owner)) <> DialogResult.OK Then
                Return Task.FromResult(Of ScheduledLocation)(Nothing)
            End If
            Return Task.FromResult(ScheduledLocationEditor.WithFolder(dialog.SelectedPath, recursive))
        End Using
    End Function

    ''' <summary>Stock save dialog for «Экспорт..»; "" on cancel.</summary>
    Friend Shared Function AskExportPath(owner As IntPtr) As String
        Using dialog As New SaveFileDialog With {
            .Title = Localization.T("Экспорт операций по расписанию"),
            .Filter = "JSON (*.json)|*.json",
            .DefaultExt = "json",
            .FileName = "scheduled-operations.json"}
            Return If(dialog.ShowDialog(New ScheduledPage.OwnerWindowHandle(owner)) = DialogResult.OK, dialog.FileName, "")
        End Using
    End Function

    ''' <summary>Stock open dialog for «Импорт..»; "" on cancel.</summary>
    Friend Shared Function AskImportPath(owner As IntPtr) As String
        Using dialog As New OpenFileDialog With {
            .Title = Localization.T("Импорт операций по расписанию"),
            .Filter = "JSON (*.json)|*.json"}
            Return If(dialog.ShowDialog(New ScheduledPage.OwnerWindowHandle(owner)) = DialogResult.OK, dialog.FileName, "")
        End Using
    End Function

End Class
