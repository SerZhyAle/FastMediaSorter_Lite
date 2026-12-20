Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

' FMSWIN-0942: the folder rule of the scheduled-operations library. It moved here from the Share Manager's activation
' parser (CompanionCommand.CanonicalFolder), which now asks this one, so a location and a shared folder are judged alike.

Friend Module ScheduledPaths

    ''' <summary>The canonical spelling of a folder path, or "" when it is not an acceptable one.</summary>
    Friend Function CanonicalFolder(raw As String) As String
        If String.IsNullOrWhiteSpace(raw) Then Return ""
        Dim path As String = raw.Trim()
        If path.Length = 3 AndAlso
           ((path(0) >= "A"c AndAlso path(0) <= "Z"c) OrElse (path(0) >= "a"c AndAlso path(0) <= "z"c)) AndAlso
           path(1) = ":"c AndAlso path(2) = """"c Then
            path = path.Substring(0, 2) & "\"
        End If
        If path.StartsWith("\\?\", StringComparison.Ordinal) OrElse path.StartsWith("\\.\", StringComparison.Ordinal) Then Return ""
        If path.IndexOfAny(New Char() {"*"c, "?"c, "<"c, ">"c, "|"c, """"c}) >= 0 Then Return ""
        Dim isDrive As Boolean = path.Length >= 3 AndAlso Char.IsLetter(path(0)) AndAlso path(1) = ":"c AndAlso (path(2) = "\"c OrElse path(2) = "/"c)
        Dim isUnc As Boolean = path.StartsWith("\\", StringComparison.Ordinal) AndAlso path.Length > 2 AndAlso path(2) <> "\"c
        If Not isDrive AndAlso Not isUnc Then Return ""
        If path.IndexOf(":"c, If(isDrive, 2, 0)) >= 0 OrElse path.Any(Function(c) Char.IsControl(c)) Then Return ""
        If isUnc AndAlso path.Substring(2).Split(New Char() {"\"c, "/"c}, StringSplitOptions.RemoveEmptyEntries).Length < 2 Then Return ""
        For Each segment As String In path.Split("\"c, "/"c)
            If segment = ".." Then Return ""
        Next
        Try
            Dim full As String = System.IO.Path.GetFullPath(path)
            ' A bare root ("D:\") keeps its separator: it is the folder, not an empty name.
            Dim root As String = System.IO.Path.GetPathRoot(full)
            If full.Length > root.Length Then full = full.TrimEnd("\"c)
            Return full
        Catch ex As Exception
            Return ""
        End Try
    End Function

End Module
