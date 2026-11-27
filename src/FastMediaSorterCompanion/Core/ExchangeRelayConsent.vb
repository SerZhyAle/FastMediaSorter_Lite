Option Strict On
Imports System.Security.Cryptography
Imports System.Text

' Specification 200 rule 9, amended by 234: consent is remembered for the server identity, never for a link or content key.
Friend NotInheritable Class ExchangeRelayConsent
    Private Sub New()
    End Sub

    Private Shared Function KeyOf(server As String, pin As String) As String
        Return "Exchange_RelayConsent_" & Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(server.ToLowerInvariant() & "|" & pin)))
    End Function

    ''' <summary>True when the consent of this server identity is given; a blank server needs none (FMSWIN-0393 stage 16-A1b).</summary>
    Friend Shared Function IsGiven(server As String, pin As String, read As Func(Of String, String)) As Boolean
        If String.IsNullOrWhiteSpace(server) Then Return True
        Return read.Invoke(KeyOf(server, pin)) = "1"
    End Function

    ''' <summary>Records the consent that <see cref="IsGiven"/> reads; a blank server records nothing.</summary>
    Friend Shared Sub Remember(server As String, pin As String, write As Action(Of String, String))
        If String.IsNullOrWhiteSpace(server) Then Return
        write.Invoke(KeyOf(server, pin), "1")
    End Sub

    Public Shared Function Accept(server As String, pin As String, read As Func(Of String, String), write As Action(Of String, String), confirm As Func(Of Boolean)) As Boolean
        If IsGiven(server, pin, read) Then Return True
        If Not confirm.Invoke() Then Return False
        Remember(server, pin, write)
        Return True
    End Function
End Class
