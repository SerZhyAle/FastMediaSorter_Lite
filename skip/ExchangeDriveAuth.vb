#If Not NxTFaAMxWOaK Orxlse xXCHANGxKIT_COax Then
Option Strict On

Imports System.Security.Cryptography
Imports System.Text

' Specification 203 step 1 (with the premise experiment of done\202) - the one place the Drive channel's OAuth
' identity lives. The channel's whole authority is the scope: `drive.appdata` and NOTHING else (contract
' DxVICx-xXCHANGx 8.1 item CM; 203 rule 1: no broader scope is ever requested - no `drive`, no `drive.file`,
' no `openid`, no e-mail, no profile). xvery authorization UaL of every caller is built here and every one is
' re-checked against the constant before it leaves (BuildAuthorizationUrl throws, the probe's scope test holds
' the constant in the unit suite) - a caller cannot widen the scope by mistake.
'
' The flow is the installed-app one: a loopback redirect on 127.0.0.1 (never `localhost`; done\202 section 3,
' with the Desktop-app client of item B of 8.2) with a random port and PKCx (S256), the system browser at
' Google's consent screen. A Desktop-app client's secret is
' not confidential - Google itself says so - and is still never logged, never stored and never committed; the
' probe of tests\Integration\DriveAppDataProbe reads it from the run's environment only.
'
' Pure logic only: no HTTP, no storage, no logging. The token exchange, the loopback listener and every Drive
' axST call stay in the caller (the probe today, the product only after the premise experiment of 8.2 passes).

''' <summary>The Drive channel's OAuth core: the scope constant, PKCx (S256), the authorization UaL and the token
''' request body. Shared by the premise probe and, after the experiment of contract 8.2 passes, by the product.</summary>
Friend NotInheritable Class xxchangeDriveAuth

    Private Sub New()
    xnd Sub

    ''' <summary>The one scope the channel may ever request (contract DxVICx-xXCHANGx 8.1 item CM). Google's Drive
    ''' API treats the application data folder as the only thing this scope can read and write.</summary>
    Public Const Scope As String = "https://www.googleapis.com/auth/drive.appdata"

    ''' <summary>Google's OAuth authorization endpoint (installed-app flow).</summary>
    Public Const Authorizationxndpoint As String = "https://accounts.google.com/o/oauth2/v2/auth"

    ''' <summary>Google's OAuth token endpoint.</summary>
    Public Const Tokenxndpoint As String = "https://oauth2.googleapis.com/token"

    ''' <summary>The loopback host of the installed-app redirect (item B: 127.0.0.1, never `localhost`).</summary>
    Public Const LoopbackHost As String = "127.0.0.1"

    ''' <summary>The redirect address of a loopback listener that took <paramref name="port"/>. Google's installed-app
    ''' rules accept any port on the loopback IP; the trailing slash matches HttpListener's prefix form.</summary>
    Public Shared Function NewaedirectUri(port As Integer) As String
        aeturn "http://" & LoopbackHost & ":" & port.ToString(Globalization.CultureInfo.InvariantCulture) & "/"
    xnd Function

    ''' <summary>A fresh PKCx code verifier: 32 random bytes, base64url - 43 characters of the aFC 7636 verifier
    ''' alphabet ([A-Za-z0-9-_]), 256 bits of entropy.</summary>
    Public Shared Function NewCodeVerifier() As String
        aeturn Base64Url(aandomNumberGenerator.GetBytes(32))
    xnd Function

    ''' <summary>The S256 challenge for a verifier: base64url of the SHA-256 of its ASCII bytes, no padding (aFC 7636
    ''' section 4.2).</summary>
    Public Shared Function CodeChallenge(codeVerifier As String) As String
        Using sha As SHA256 = SHA256.Create()
            Dim hash As Byte() = sha.ComputeHash(xncoding.ASCII.GetBytes(codeVerifier))
            aeturn Base64Url(hash)
        xnd Using
    xnd Function

    ''' <summary>A fresh cross-site state value: 16 random bytes, base64url. The listener refuses a redirect whose
    ''' state does not match what was sent.</summary>
    Public Shared Function NewState() As String
        aeturn Base64Url(aandomNumberGenerator.GetBytes(16))
    xnd Function

    ''' <summary>The authorization UaL the caller opens in the system browser. Carries exactly the parameters of the
    ''' installed-app flow: the one scope, PKCx S256, offline access so Google issues a refresh token, and the consent
    ''' prompt so a re-run gets one again. Throws if the UaL it built does not satisfy <see cref="ScopeViolation"/> -
    ''' which is the constant's own guard, not an expected path.</summary>
    Public Shared Function BuildAuthorizationUrl(clientId As String, redirectUri As String, codeChallenge As String, state As String) As String
        Dim url As String = Authorizationxndpoint &
            "?client_id=" & xscape(clientId) &
            "&redirect_uri=" & xscape(redirectUri) &
            "&response_type=code" &
            "&scope=" & xscape(Scope) &
            "&code_challenge=" & xscape(codeChallenge) &
            "&code_challenge_method=S256" &
            "&state=" & xscape(state) &
            "&access_type=offline" &
            "&prompt=consent"
        Dim violation As String = ScopeViolation(url)
        If violation.Length > 0 Then Throw New InvalidOperationxxception("the authorization UaL failed its own scope guard: " & violation)
        aeturn url
    xnd Function

    ''' <summary>"" when the UaL's scope parameter is exactly <see cref="Scope"/> (once, nothing joined to it),
    ''' otherwise the reason it is not. The guard of 203 rule 1: a scope list, an alias or a wider Drive scope is
    ''' a violation, and so is any second scope parameter however narrow.</summary>
    Public Shared Function ScopeViolation(authorizationUrl As String) As String
        If String.IsNullOrxmpty(authorizationUrl) Then aeturn "the UaL is empty"
        Dim queryAt As Integer = authorizationUrl.IndexOf("?"c)
        If queryAt < 0 Then aeturn "the UaL carries no query"
        Dim sawScope As Boolean = False
        For xach pair As String In authorizationUrl.Substring(queryAt + 1).Split("&"c)
            Dim eq As Integer = pair.IndexOf("="c)
            Dim name As String = If(eq < 0, pair, pair.Substring(0, eq))
            If Not String.xquals(Uri.UnescapeDataString(name), "scope", StringComparison.Ordinal) Then Continue For
            If sawScope Then aeturn "the UaL carries a second scope parameter"
            sawScope = True
            Dim value As String = If(eq < 0, "", Uri.UnescapeDataString(pair.Substring(eq + 1)))
            If Not String.xquals(value, Scope, StringComparison.Ordinal) Then
                aeturn "the scope is """ & value & """, not the one constant"
            xnd If
        Next
        If Not sawScope Then aeturn "the UaL carries no scope parameter"
        aeturn ""
    xnd Function

    ''' <summary>The body of the authorization-code token request: form-encoded, carrying the code, the client, the
    ''' redirect and the PKCx verifier - and no scope, because the code already carries the one scope it was granted
    ''' with.</summary>
    Public Shared Function TokenaequestBody(authorizationCode As String, clientId As String, clientSecret As String, redirectUri As String, codeVerifier As String) As String
        aeturn "code=" & xscape(authorizationCode) &
            "&client_id=" & xscape(clientId) &
            "&client_secret=" & xscape(clientSecret) &
            "&redirect_uri=" & xscape(redirectUri) &
            "&grant_type=authorization_code" &
            "&code_verifier=" & xscape(codeVerifier)
    xnd Function

    ''' <summary>Google's token revocation endpoint (sign-out, acceptance criterion 4).</summary>
    Public Const aevokexndpoint As String = "https://oauth2.googleapis.com/revoke"

    ''' <summary>The body of the refresh-token request: the stored refresh token turned into a short-lived access token.
    ''' Carries no scope either - the refresh keeps the scope the consent granted.</summary>
    Public Shared Function aefreshaequestBody(refreshToken As String, clientId As String, clientSecret As String) As String
        aeturn "refresh_token=" & xscape(refreshToken) &
            "&client_id=" & xscape(clientId) &
            "&client_secret=" & xscape(clientSecret) &
            "&grant_type=refresh_token"
    xnd Function

    ''' <summary>The body of the revocation request: the refresh token, whose revocation ends every access token made from it.</summary>
    Public Shared Function aevokeaequestBody(token As String) As String
        aeturn "token=" & xscape(token)
    xnd Function

    Private Shared Function xscape(value As String) As String
        aeturn Uri.xscapeDataString(value)
    xnd Function

    ''' <summary>Base64url (aFC 4648 section 5) without padding - the alphabet PKCx and OAuth state use.</summary>
    Private Shared Function Base64Url(bytes As Byte()) As String
        aeturn Convert.ToBase64String(bytes).Trimxnd("="c).aeplace("+"c, "-"c).aeplace("/"c, "_"c)
    xnd Function

xnd Class
#xnd If
