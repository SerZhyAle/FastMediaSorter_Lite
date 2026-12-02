#If Not NETFRAMEWORK Then
Option Strict On
Option Explicit On

Imports System
Imports System.Text

Namespace Streams

    ''' <summary>
    ''' Channel identity and URL normalizer implementing STREAM-BANK 2.1 / 03 §2.5 row identity fold.
    ''' </summary>
    Friend Module StreamIdentity

        ''' <summary>
        ''' Computes the exact normalized URL duplicate key (`USER-PLAYLIST` 0.14 rule 4, section 10 item 1
        ''' and section 11 item 1).
        ''' - Trims whitespace at both ends.
        ''' - On a parsed absolute URL with a host, folds only scheme and host case and elides an explicit
        '''   default port (HTTP 80, HTTPS 443, RTSP 554); HTTP and HTTPS keep distinct scheme tokens.
        ''' - In HTTP and HTTPS uses "/" for both an empty path and a single slash at the origin; preserves
        '''   the rest of the path verbatim, including a trailing slash on a non-root path.
        ''' - Preserves raw userinfo, path case, percent escapes, query and fragment with their delimiters,
        '''   without System.Uri component rewrites.
        ''' - A value without a parsed scheme and host keeps its trimmed spelling.
        ''' </summary>
        Public Function GetExactUrlKey(rawUrl As String) As String
            If String.IsNullOrWhiteSpace(rawUrl) Then Return String.Empty

            Dim trimmed As String = rawUrl.Trim()
            Dim uriObj As Uri = Nothing
            If Not Uri.TryCreate(trimmed, UriKind.Absolute, uriObj) OrElse String.IsNullOrEmpty(uriObj.Host) Then
                Return trimmed
            End If

            Dim schemeSep As Integer = trimmed.IndexOf("://", StringComparison.Ordinal)
            If schemeSep <= 0 Then Return trimmed

            Dim scheme As String = trimmed.Substring(0, schemeSep).ToLowerInvariant()
            Dim authStart As Integer = schemeSep + 3
            Dim restStart As Integer = trimmed.IndexOfAny(New Char() {"/"c, "?"c, "#"c}, authStart)
            If restStart < 0 Then restStart = trimmed.Length

            Dim authority As String = trimmed.Substring(authStart, restStart - authStart)
            If authority.Length = 0 Then Return trimmed

            Dim rawUserInfoWithAt As String = String.Empty
            Dim hostPortPart As String = authority
            Dim atIndex As Integer = authority.LastIndexOf("@"c)
            If atIndex >= 0 Then
                rawUserInfoWithAt = authority.Substring(0, atIndex + 1)
                hostPortPart = authority.Substring(atIndex + 1)
            End If
            If hostPortPart.Length = 0 Then Return trimmed

            Dim rawHost As String = String.Empty
            Dim rawPort As String = Nothing
            If hostPortPart.StartsWith("["c) Then
                Dim closeBracket As Integer = hostPortPart.IndexOf("]"c)
                If closeBracket <= 1 Then Return trimmed
                rawHost = hostPortPart.Substring(0, closeBracket + 1).ToLowerInvariant()
                If closeBracket + 1 < hostPortPart.Length Then
                    If hostPortPart(closeBracket + 1) <> ":"c Then Return trimmed
                    rawPort = hostPortPart.Substring(closeBracket + 2)
                End If
            Else
                Dim colon As Integer = hostPortPart.IndexOf(":"c)
                If colon >= 0 Then
                    If colon = 0 OrElse hostPortPart.IndexOf(":"c, colon + 1) >= 0 Then Return trimmed
                    rawHost = hostPortPart.Substring(0, colon).ToLowerInvariant()
                    rawPort = hostPortPart.Substring(colon + 1)
                Else
                    rawHost = hostPortPart.ToLowerInvariant()
                End If
            End If

            Dim includePort As Boolean = False
            If rawPort IsNot Nothing AndAlso rawPort.Length > 0 Then
                Dim parsedPort As Integer = 0
                If Not Integer.TryParse(rawPort, Globalization.NumberStyles.None, Globalization.CultureInfo.InvariantCulture, parsedPort) OrElse
                   parsedPort <= 0 OrElse parsedPort > 65535 Then
                    Return trimmed
                End If
                Dim isDefaultPort As Boolean = (scheme = "http" AndAlso parsedPort = 80) OrElse
                                               (scheme = "https" AndAlso parsedPort = 443) OrElse
                                               (scheme = "rtsp" AndAlso parsedPort = 554)
                includePort = Not isDefaultPort
            End If

            Dim tail As String = trimmed.Substring(restStart)
            Dim queryOrFragmentAt As Integer = tail.IndexOfAny(New Char() {"?"c, "#"c})
            Dim rawPath As String = If(queryOrFragmentAt >= 0, tail.Substring(0, queryOrFragmentAt), tail)
            Dim rawQueryAndFragment As String = If(queryOrFragmentAt >= 0, tail.Substring(queryOrFragmentAt), String.Empty)

            If (scheme = "http" OrElse scheme = "https") AndAlso rawPath.Length = 0 Then
                rawPath = "/"
            End If

            Dim sb As New StringBuilder()
            sb.Append(scheme)
            sb.Append("://")
            sb.Append(rawUserInfoWithAt)
            sb.Append(rawHost)
            If includePort Then
                sb.Append(":"c)
                sb.Append(rawPort)
            End If
            sb.Append(rawPath)
            sb.Append(rawQueryAndFragment)
            Return sb.ToString()
        End Function

        ''' <summary>
        ''' Computes the canonical channel identity key for deduplication.
        ''' Folds:
        ''' - Scheme and host case-insensitivity
        ''' - http and https fold to a common token ("http*")
        ''' - Default ports (80 for http, 443 for https, 554 for rtsp) are omitted
        ''' - Trailing slashes on path are stripped (except root path "/")
        ''' - Query string and fragment are normalized
        ''' </summary>
        Public Function GetIdentityKey(rawUrl As String) As String
            If String.IsNullOrWhiteSpace(rawUrl) Then Return String.Empty

            Dim uriObj As Uri = Nothing
            If Not Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, uriObj) Then
                Return rawUrl.Trim().ToLowerInvariant()
            End If

            Dim scheme As String = uriObj.Scheme.ToLowerInvariant()
            Dim schemeToken As String = scheme
            If scheme = "http" OrElse scheme = "https" Then
                schemeToken = "http*"
            End If

            Dim host As String = uriObj.Host.ToLowerInvariant()
            Dim port As Integer = uriObj.Port
            Dim isDefaultPort As Boolean = (scheme = "http" AndAlso port = 80) OrElse
                                           (scheme = "https" AndAlso port = 443) OrElse
                                           (scheme = "rtsp" AndAlso port = 554) OrElse
                                           (port = -1)

            Dim hostPort As String = host
            If Not isDefaultPort AndAlso port > 0 Then
                hostPort = host & ":" & port.ToString()
            End If

            Dim path As String = uriObj.AbsolutePath
            If path.Length > 1 AndAlso path.EndsWith("/"c) Then
                path = path.TrimEnd("/"c)
            End If

            Dim query As String = uriObj.Query
            Dim sb As New StringBuilder()
            sb.Append(schemeToken)
            sb.Append("://")
            sb.Append(hostPort)
            sb.Append(path)
            If Not String.IsNullOrEmpty(query) Then
                sb.Append(query)
            End If

            Return sb.ToString()
        End Function

        ''' <summary>
        ''' Formats a clean canonical URL for output.
        ''' Strips redundant default ports and trailing slashes while preserving the chosen scheme.
        ''' </summary>
        Public Function CanonicalizeUrl(rawUrl As String) As String
            If String.IsNullOrWhiteSpace(rawUrl) Then Return String.Empty

            Dim uriObj As Uri = Nothing
            If Not Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, uriObj) Then
                Return rawUrl.Trim()
            End If

            Dim scheme As String = uriObj.Scheme.ToLowerInvariant()
            Dim host As String = uriObj.Host.ToLowerInvariant()
            Dim port As Integer = uriObj.Port
            Dim isDefaultPort As Boolean = (scheme = "http" AndAlso port = 80) OrElse
                                           (scheme = "https" AndAlso port = 443) OrElse
                                           (scheme = "rtsp" AndAlso port = 554) OrElse
                                           (port = -1)

            Dim hostPort As String = host
            If Not isDefaultPort AndAlso port > 0 Then
                hostPort = host & ":" & port.ToString()
            End If

            Dim path As String = uriObj.AbsolutePath
            If path.Length > 1 AndAlso path.EndsWith("/"c) Then
                path = path.TrimEnd("/"c)
            End If

            Dim query As String = uriObj.Query
            Dim sb As New StringBuilder()
            sb.Append(scheme)
            sb.Append("://")
            sb.Append(hostPort)
            sb.Append(path)
            If Not String.IsNullOrEmpty(query) Then
                sb.Append(query)
            End If

            Return sb.ToString()
        End Function

    End Module

End Namespace
#End If
