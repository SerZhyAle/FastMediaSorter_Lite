Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Security.Cryptography
Imports System.Text

''' <summary>
''' Pure helpers for WORKER-IPC 0.19 per-grant logins (FMSWIN-0735, DEVICE-EXCHANGE items BD and BE).
''' </summary>
Friend NotInheritable Class GrantLoginHelper

    Public Const MinGuestPasswordLength As Integer = 24
    Public Const MinLinkPasswordLength As Integer = 8

    Private Sub New()
    End Sub

    Friend Shared Function GuestLoginName(grantId As String) As String
        If Not ExchangeIds.IsValidId(grantId) Then Return ""
        Return "g-" & grantId
    End Function

    Friend Shared Function LinkLoginName(grantId As String) As String
        If Not ExchangeIds.IsValidId(grantId) Then Return ""
        Return "l-" & grantId
    End Function

    ''' <summary>Counts Unicode scalar values (runes), matching the worker's <c>utf8.RuneCountInString</c> policy check.</summary>
    Friend Shared Function PasswordRuneCount(password As String) As Integer
        If String.IsNullOrEmpty(password) Then Return 0
        Dim count As Integer = 0
        For Each ignored As Rune In password.EnumerateRunes()
            count += 1
        Next
        Return count
    End Function

    ''' <summary>True when <paramref name="password"/> meets the worker's 8-character minimum in Unicode scalar values.</summary>
    Friend Shared Function MeetsLinkPasswordPolicy(password As String) As Boolean
        Return PasswordRuneCount(password) >= MinLinkPasswordLength
    End Function

    ''' <summary>Generates a random 32-character (>= 24) password for a guest grant login.</summary>
    Friend Shared Function GenerateGuestPassword() As String
        Dim bytes As Byte() = New Byte(23) {}
        RandomNumberGenerator.Fill(bytes)
        Return Convert.ToBase64String(bytes).Replace("+"c, "-"c).Replace("/"c, "_"c).TrimEnd("="c)
    End Function

    ''' <summary>Normalizes a virtual root path ("/Photos" or "\Photos\") to the bare root name expected by WORKER-IPC 0.19.</summary>
    Friend Shared Function NormalizeVirtualRoot(root As String) As String
        If String.IsNullOrWhiteSpace(root) Then Return ""
        Return root.Trim().Replace("\"c, "/"c).Trim("/"c)
    End Function

    ''' <summary>Replaces the shared SFTP credentials inside <paramref name="accessJson"/> with a confined per-grant login and password.</summary>
    Friend Shared Function ReplaceAccessCredentials(accessJson As String, fallbackName As String, login As String, password As String,
                                                  ByRef grantedAccessJson As String) As Boolean
        grantedAccessJson = ""
        If String.IsNullOrEmpty(login) OrElse String.IsNullOrEmpty(password) Then Return False
        Dim info As ExchangeAccessInfo = Nothing
        If Not ExchangeResourceAccess.TryRead(accessJson, fallbackName, info) Then Return False
        Dim code As New FmsSftpCode(info.Code.Hosts, info.Code.Port, login, password, info.Code.Fingerprint,
                                    info.Code.Exchange, info.Code.ShareId, info.Code.Drive)
        Return ExchangeResourceAccess.TryBuild(code, info.Root, grantedAccessJson)
    End Function

    ''' <summary>True when a RevokeGrantLogin response succeeded or reported the login already absent (WORKER-IPC 0.19 item B).</summary>
    Friend Shared Function IsRevokeSucceeded(resp As WorkerResponse) As Boolean
        If resp Is Nothing Then Return False
        If resp.Ok Then Return True
        Return String.Equals(resp.ErrorKind, GrantLoginErrorKinds.UnknownLogin, StringComparison.Ordinal)
    End Function

End Class
