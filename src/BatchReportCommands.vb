#If Not NETFRAMEWORK Then
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Linq

Friend NotInheritable Class BatchReportCommands
    Private Sub New()
    End Sub

    Friend Shared Function CopyText(selected As IReadOnlyList(Of BatchItemResult), all As IReadOnlyList(Of BatchItemResult)) As String
        Dim rows = If(selected.Count > 0, selected, all)
        Return String.Join(Environment.NewLine, rows.Select(Function(row) row.Path).Where(Function(path) Not String.IsNullOrEmpty(path)))
    End Function

    Friend Shared Sub ShowInFolder(result As BatchItemResult)
        Dim filePath As String = result?.Path
        If String.IsNullOrEmpty(filePath) Then Return
        Try
            If File.Exists(filePath) Then
                Process.Start(New ProcessStartInfo("explorer.exe", "/select,""" & filePath & """") With {.UseShellExecute = True})?.Dispose()
            ElseIf Directory.Exists(Path.GetDirectoryName(filePath)) Then
                Process.Start(New ProcessStartInfo("explorer.exe", """" & Path.GetDirectoryName(filePath) & """") With {.UseShellExecute = True})?.Dispose()
            End If
        Catch ex As Exception
            AppFileLogger.LogException("Batch report: show in Explorer", ex)
        End Try
    End Sub

    Friend Shared Function Rank(state As BatchItemState) As Integer
        Select Case state
            Case BatchItemState.Failed : Return 0
            Case BatchItemState.NotStarted : Return 1
            Case BatchItemState.Skipped : Return 2
            Case Else : Return 3
        End Select
    End Function
End Class
#End If
