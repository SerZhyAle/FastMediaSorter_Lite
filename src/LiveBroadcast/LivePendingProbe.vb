#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Net
Imports System.Net.Http
Imports System.Threading
Imports System.Threading.Tasks

' LIVE-BROADCAST 1.4 item S (consumer half), ticket FMSWIN-0514: while a pending descriptor is on screen the viewer asks the
' RELAY URL, no oftener than every 30 s, whether the broadcast has begun. The question is one GET whose answer is only the
' status line - the body is never read and the connection is closed at once, so waiting spends no listener slot.
' Pure data and one network call; no WinForms. Playing is never started from here.

''' <summary>What a probe of a pending link's RELAY URL says.</summary>
Friend Enum LivePendingState
    ''' <summary>Unreadable answer or a network error: keep waiting.</summary>
    Unknown = 0
    ''' <summary>404 - the broadcast has not started.</summary>
    NotStarted = 1
    ''' <summary>503 - started, no upload yet.</summary>
    StartedNoUpload = 2
    ''' <summary>200 or 401 - started.</summary>
    Started = 3
End Enum

Friend NotInheritable Class LivePendingProbe

    ''' <summary>The shortest period between two probes (item S: "no shorter than 30 s").</summary>
    Public Const IntervalMs As Integer = 30000

    Private Const RequestTimeoutMs As Integer = 10000

    Private Sub New()
    End Sub

    ''' <summary>The one place a probe status line becomes a state. Anything not named by item S is "keep waiting".</summary>
    Public Shared Function Classify(httpStatus As Integer) As LivePendingState
        Select Case httpStatus
            Case 404
                Return LivePendingState.NotStarted
            Case 503
                Return LivePendingState.StartedNoUpload
            Case 200, 401
                Return LivePendingState.Started
            Case Else
                Return LivePendingState.Unknown
        End Select
    End Function

    ''' <summary>True once the link's deadline has passed. A descriptor without a readable <c>until</c> never expires.</summary>
    Public Shared Function IsExpired(until As DateTimeOffset?, now As DateTimeOffset) As Boolean
        Return until.HasValue AndAlso now >= until.Value
    End Function

    ''' <summary>True when a probe may run now: the waiting surface is visible and 30 s passed since the last one
    ''' (<paramref name="lastProbeMs"/> is Nothing before the first).</summary>
    Public Shared Function MayProbe(surfaceVisible As Boolean, lastProbeMs As Long?, nowMs As Long) As Boolean
        If Not surfaceVisible Then Return False
        If Not lastProbeMs.HasValue Then Return True
        Return nowMs - lastProbeMs.Value >= IntervalMs
    End Function

    ''' <summary>One GET of <paramref name="url"/>, headers only. No redirect, proxy, cookie or credential is used; a network
    ''' error, a timeout or a non-HTTP address is <see cref="LivePendingState.Unknown"/>. Never throws.</summary>
    Public Shared Async Function ProbeAsync(url As String, cancellationToken As CancellationToken) As Task(Of LivePendingState)
        Dim uri As Uri = Nothing
        If Not Uri.TryCreate(url, UriKind.Absolute, uri) OrElse (uri.Scheme <> Uri.UriSchemeHttp AndAlso uri.Scheme <> Uri.UriSchemeHttps) Then
            Return LivePendingState.Unknown
        End If
        Try
            Using handler As New HttpClientHandler() With {.AllowAutoRedirect = False, .UseProxy = False, .UseCookies = False}
                Using client As New HttpClient(handler) With {.Timeout = TimeSpan.FromMilliseconds(RequestTimeoutMs)}
                    Using request As New HttpRequestMessage(HttpMethod.Get, uri)
                        Using response As HttpResponseMessage = Await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(True)
                            Return Classify(CInt(response.StatusCode))
                        End Using
                    End Using
                End Using
            End Using
        Catch ex As OperationCanceledException
            Return LivePendingState.Unknown
        Catch ex As HttpRequestException
            Return LivePendingState.Unknown
        Catch ex As InvalidOperationException
            Return LivePendingState.Unknown
        End Try
    End Function

End Class
#End If
