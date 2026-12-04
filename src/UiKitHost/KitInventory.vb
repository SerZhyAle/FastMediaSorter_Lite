#If Not NETFRAMEWORK Then
Option Strict On

Imports System.IO
Imports System.Text
Imports System.Text.Json
Imports Sza.UiKit.Model

Friend NotInheritable Class KitInventory

    Private Sub New()
    End Sub

    ''' <summary>One JSON object per line: window, page, group, row, kind, key, apply, part, default, caption.</summary>
    Friend Shared Function Export(catalog As KitCatalog) As String
        Dim lines = ModelInventory.Lines(catalog)
        Dim sb As New StringBuilder()
        For Each line As InventoryLine In lines
            Using ms As New MemoryStream()
                Using writer As New Utf8JsonWriter(ms)
                    writer.WriteStartObject()
                    writer.WriteString("window", If(line.WindowId, ""))
                    writer.WriteString("page", If(line.PageId, ""))
                    writer.WriteString("group", If(line.GroupId, ""))
                    writer.WriteString("row", If(line.RowId, ""))
                    writer.WriteString("kind", If(line.Kind, ""))
                    writer.WriteString("key", If(line.Key, ""))
                    writer.WriteString("apply", line.Apply.ToString())
                    writer.WriteString("part", If(line.Part, ""))
                    writer.WriteString("default", If(line.DefaultText, ""))
                    writer.WriteString("caption", If(line.Caption, ""))
                    writer.WriteEndObject()
                End Using
                sb.AppendLine(Encoding.UTF8.GetString(ms.ToArray()))
            End Using
        Next
        Return sb.ToString()
    End Function

End Class
#End If
