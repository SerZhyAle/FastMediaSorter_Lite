Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Text

''' <summary>
''' Win32 MSVCRT / CommandLineToArgvW-safe argument quoting for net48 (where ProcessStartInfo.ArgumentList
''' is absent) and ProcessStartInfo.ArgumentList wiring for net8.0-windows / net10.0-windows
''' (WINDOWS-FILE-ENGINE v0.1 rule 8).
''' </summary>
Public NotInheritable Class FileEngineCommandLine

    Private Sub New()
    End Sub

    Public Shared Function QuoteArgument(argument As String) As String
        If String.IsNullOrEmpty(argument) Then
            Return """"""
        End If

        Dim needsQuotes As Boolean = False
        For i As Integer = 0 To argument.Length - 1
            Dim ch As Char = argument(i)
            If ch = " "c OrElse ch = ChrW(9) OrElse ch = ChrW(10) OrElse ch = ChrW(11) OrElse ch = ChrW(13) OrElse ch = """"c Then
                needsQuotes = True
                Exit For
            End If
        Next
        If Not needsQuotes Then
            Return argument
        End If

        Dim sb As New StringBuilder(argument.Length + 8)
        sb.Append(""""c)
        Dim backslashCount As Integer = 0
        For i As Integer = 0 To argument.Length - 1
            Dim ch As Char = argument(i)
            If ch = "\"c Then
                backslashCount += 1
            ElseIf ch = """"c Then
                sb.Append("\"c, backslashCount * 2 + 1)
                sb.Append(""""c)
                backslashCount = 0
            Else
                If backslashCount > 0 Then
                    sb.Append("\"c, backslashCount)
                    backslashCount = 0
                End If
                sb.Append(ch)
            End If
        Next
        If backslashCount > 0 Then
            sb.Append("\"c, backslashCount * 2)
        End If
        sb.Append(""""c)
        Return sb.ToString()
    End Function

    Public Shared Function JoinArguments(arguments As IEnumerable(Of String)) As String
        If arguments Is Nothing Then Return ""
        Dim sb As New StringBuilder()
        Dim first As Boolean = True
        For Each arg As String In arguments
            If Not first Then sb.Append(" "c)
            sb.Append(QuoteArgument(arg))
            first = False
        Next
        Return sb.ToString()
    End Function

    Friend Shared Sub ApplyArguments(startInfo As ProcessStartInfo, arguments As IEnumerable(Of String))
        If startInfo Is Nothing Then Throw New ArgumentNullException(NameOf(startInfo))
#If NETFRAMEWORK Then
        startInfo.Arguments = JoinArguments(arguments)
#Else
        startInfo.ArgumentList.Clear()
        If arguments IsNot Nothing Then
            For Each arg As String In arguments
                startInfo.ArgumentList.Add(If(arg, ""))
            Next
        End If
#End If
    End Sub

End Class
