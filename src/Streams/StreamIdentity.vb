#If Not NETFRAMEWORK Then
Option Strict On
Option Explicit On

Imports System
Imports System.Text
Imports Sza.StreamsKit

Namespace Streams

    ''' <summary>
    ''' Channel identity and URL normalizer implementing STREAM-BANK 2.1 / 03 §2.5 row identity fold.
    ''' Duplicate and channel identity keys delegate to <see cref="CatalogUrlIdentity"/>; canonical output
    ''' formatting stays local (no contract defines it, STRWIN-0784 section 3.4).
    ''' </summary>
    Friend Module StreamIdentity

        ''' <summary>
        ''' Computes the exact normalized URL duplicate key (`USER-PLAYLIST` section 11 item 1).
        ''' </summary>
        Public Function GetExactUrlKey(rawUrl As String) As String
            Return CatalogUrlIdentity.DuplicateKey(If(rawUrl, String.Empty))
        End Function

        ''' <summary>
        ''' Computes the canonical channel identity key for deduplication across files and churn guard
        ''' (`STREAM-BANK` section 2.5).
        ''' </summary>
        Public Function GetIdentityKey(rawUrl As String) As String
            Return CatalogUrlIdentity.ChannelKey(If(rawUrl, String.Empty))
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
