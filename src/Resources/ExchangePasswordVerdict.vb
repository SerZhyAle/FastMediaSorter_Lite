#If Not NETFRAMEWORK Then
''' <summary>The server's password policy (the contract's floor, ticket 138), mirrored for IMMEDIATE feedback only - the server
''' has the last word. Counted in characters (Unicode code points), the classes ASCII-only, exactly as the Go rule counts.</summary>
Friend NotInheritable Class ExchangePasswordVerdict

    Private Sub New()
    End Sub

    Public Const MinLength As Integer = 10

    ''' <summary>-1 when the password passes; 0-3 the reason it does not (too short, no upper-case Latin letter, no lower-case one, no digit).</summary>
    Public Shared Function [Of](password As String) As Integer
        Dim text As String = If(password, "")
        Dim count As Integer = 0
        Dim up As Boolean = False, low As Boolean = False, dig As Boolean = False
        For Each rune As System.Text.Rune In text.EnumerateRunes()
            count += 1
            Dim code As Integer = rune.Value
            If code >= AscW("A"c) AndAlso code <= AscW("Z"c) Then
                up = True
            ElseIf code >= AscW("a"c) AndAlso code <= AscW("z"c) Then
                low = True
            ElseIf code >= AscW("0"c) AndAlso code <= AscW("9"c) Then
                dig = True
            End If
        Next
        If count < MinLength Then Return 0
        If Not up Then Return 1
        If Not low Then Return 2
        If Not dig Then Return 3
        Return -1
    End Function

End Class
#End If
