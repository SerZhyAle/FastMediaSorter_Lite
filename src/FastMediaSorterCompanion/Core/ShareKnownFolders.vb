Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Text.Json

Public Module ShareKnownFolders
    Private Const RegKey As String = "Share_KnownFolders"

    Friend Function Parse(raw As String) As List(Of String)
        If String.IsNullOrWhiteSpace(raw) Then Return New List(Of String)()
        Try
            Return If(JsonSerializer.Deserialize(Of List(Of String))(raw), New List(Of String)())
        Catch ex As JsonException
            Return New List(Of String)()
        End Try
    End Function

    Friend Function WithAdded(items As IEnumerable(Of String), hostPath As String) As List(Of String)
        Dim result As New List(Of String)(items)
        If Not String.IsNullOrEmpty(hostPath) AndAlso Not result.Exists(Function(p) String.Equals(p, hostPath, StringComparison.OrdinalIgnoreCase)) Then
            result.Add(hostPath)
        End If
        Return result
    End Function

    Friend Function WithRemoved(items As IEnumerable(Of String), hostPath As String) As List(Of String)
        Dim result As New List(Of String)(items)
        result.RemoveAll(Function(p) String.Equals(p, hostPath, StringComparison.OrdinalIgnoreCase))
        Return result
    End Function

    Public Function All() As IReadOnlyList(Of String)
        Try
            Return Parse(GetSetting(App_name, Second_App_Name, RegKey, ""))
        Catch ex As Exception
            Return New List(Of String)()
        End Try
    End Function

    Public Sub Add(hostPath As String)
        SaveSetting(App_name, Second_App_Name, RegKey, JsonSerializer.Serialize(WithAdded(All(), hostPath)))
    End Sub

    Public Sub Remove(hostPath As String)
        SaveSetting(App_name, Second_App_Name, RegKey, JsonSerializer.Serialize(WithRemoved(All(), hostPath)))
    End Sub
End Module
