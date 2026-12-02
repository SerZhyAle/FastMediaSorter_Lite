#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Text.RegularExpressions

''' <summary>Whether a window opens as its kit version. Read once per process from FMS_UI_KIT.</summary>
Friend NotInheritable Class KitSwitch

    Private Shared ReadOnly ValidId As New Regex("^[a-z0-9.-]+$", RegexOptions.Compiled)
    Private Shared ReadOnly EnabledIds As HashSet(Of String) = Parse(Environment.GetEnvironmentVariable("FMS_UI_KIT"))

    Private Sub New()
    End Sub

    ''' <summary>True when FMS_UI_KIT names the id or is "all". Honoured in every build configuration.</summary>
    Friend Shared Function UseKit(windowId As String) As Boolean
        If String.IsNullOrWhiteSpace(windowId) Then Return False
        If EnabledIds.Contains("all") Then Return True
        Return EnabledIds.Contains(windowId.Trim().ToLowerInvariant())
    End Function

    ''' <summary>Pure: the ids of a variable value. Separators comma, semicolon, space; lower-cased; an id outside
    ''' [a-z0-9-] is dropped; "all" yields the one element "all"; Nothing or "" yields the empty set.</summary>
    Friend Shared Function Parse(value As String) As HashSet(Of String)
        Dim result As New HashSet(Of String)(StringComparer.Ordinal)
        If String.IsNullOrWhiteSpace(value) Then Return result
        Dim tokens As String() = value.Split(New Char() {","c, ";"c, " "c, ChrW(9), ChrW(10), ChrW(13)}, StringSplitOptions.RemoveEmptyEntries)
        For Each raw As String In tokens
            Dim id As String = raw.Trim().ToLowerInvariant()
            If Not ValidId.IsMatch(id) Then Continue For
            If String.Equals(id, "all", StringComparison.Ordinal) Then
                result.Clear()
                result.Add("all")
                Return result
            End If
            result.Add(id)
        Next
        Return result
    End Function

End Class
#End If
