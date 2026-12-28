Option Strict On

Imports System.Collections.Generic

' FMSWIN-1211: public, read-only connection state and change event per signed-in entry (DEVICE-EXCHANGE 1.41 item IK).

''' <summary>The connection state of one signed-in entry's control stream.</summary>
Public Enum ExchangeKitConnectionState
    ''' <summary>No entry id was supplied.</summary>
    NotConfigured = ExchangeAgentState.NotConfigured
    ''' <summary>Opening the control stream.</summary>
    Connecting = ExchangeAgentState.Connecting
    ''' <summary>The control stream is up.</summary>
    Online = ExchangeAgentState.Online
    ''' <summary>Waiting out a back-off after a lost stream, a replaced session, or a retryable refusal.</summary>
    Reconnecting = ExchangeAgentState.Reconnecting
    ''' <summary>The token is missing or no longer accepted, or the device was revoked: sign in again.</summary>
    SignInAgain = ExchangeAgentState.SignInAgain
    ''' <summary>The server's certificate does not match the entry's pin.</summary>
    PinMismatch = ExchangeAgentState.PinMismatch
    ''' <summary>The server and this kit speak incompatible exchange versions.</summary>
    UpdateNeeded = ExchangeAgentState.UpdateNeeded
    ''' <summary>An unexpected internal failure stopped the session.</summary>
    Defect = ExchangeAgentState.Defect
    ''' <summary>No active control stream (idle or closed).</summary>
    Stopped = ExchangeAgentState.Stopped
End Enum

''' <summary>Immutable connection state snapshot for one signed-in entry.</summary>
Public NotInheritable Class ExchangeKitConnectionStatus
    Public ReadOnly Property EntryId As String
    Public ReadOnly Property State As ExchangeKitConnectionState
    ''' <summary>Canonical wire or state reason code (for example "session-replaced", "lost", "bad-credentials"), else "".</summary>
    Public ReadOnly Property ReasonCode As String

    Friend Sub New(entryId As String, state As ExchangeKitConnectionState, Optional reasonCode As String = "")
        Me.EntryId = If(entryId, "")
        Me.State = state
        Me.ReasonCode = If(reasonCode, "")
    End Sub

    Public Overrides Function ToString() As String
        Return If(ReasonCode.Length > 0, State.ToString() & ":" & ReasonCode, State.ToString())
    End Function
End Class

''' <summary>Raised when a signed-in entry's connection state or reason code changes.</summary>
Public NotInheritable Class ExchangeKitConnectionStateChangedEventArgs
    Inherits EventArgs

    Public ReadOnly Property Status As ExchangeKitConnectionStatus

    Friend Sub New(status As ExchangeKitConnectionStatus)
        Me.Status = status
    End Sub
End Class

Partial Public NotInheritable Class ExchangeKitClient

    Private ReadOnly _connectionStateGate As New Object()
    Private ReadOnly _connectionStates As New Dictionary(Of String, ExchangeKitConnectionStatus)(StringComparer.Ordinal)

    ''' <summary>Raised (off the UI thread) when an entry's connection state or reason code changes,
    ''' including transitions into and out of <c>session-replaced</c>.</summary>
    Public Event ConnectionStateChanged As EventHandler(Of ExchangeKitConnectionStateChangedEventArgs)

    ''' <summary>Returns the current read-only connection state for <paramref name="entryId"/> without opening a session
    ''' or making a network call.</summary>
    Public Function GetConnectionState(entryId As String) As ExchangeKitConnectionStatus
        If String.IsNullOrEmpty(entryId) Then
            Return New ExchangeKitConnectionStatus("", ExchangeKitConnectionState.NotConfigured, "")
        End If
        SyncLock _connectionStateGate
            Dim current As ExchangeKitConnectionStatus = Nothing
            If _connectionStates.TryGetValue(entryId, current) Then Return current
        End SyncLock
        Return New ExchangeKitConnectionStatus(entryId, ExchangeKitConnectionState.Stopped, "")
    End Function

    Friend Sub RecordConnectionState(entryId As String, info As ExchangeAgentStateInfo)
        If String.IsNullOrEmpty(entryId) OrElse info Is Nothing Then Return
        Dim nextStatus As New ExchangeKitConnectionStatus(entryId, CType(info.State, ExchangeKitConnectionState), info.LastReason)
        Dim emit As Boolean = False
        SyncLock _connectionStateGate
            Dim current As ExchangeKitConnectionStatus = Nothing
            If Not _connectionStates.TryGetValue(entryId, current) OrElse
               current.State <> nextStatus.State OrElse
               Not String.Equals(current.ReasonCode, nextStatus.ReasonCode, StringComparison.Ordinal) Then
                _connectionStates(entryId) = nextStatus
                emit = True
            End If
        End SyncLock
        If emit Then RaiseConnectionStateChanged(nextStatus)
    End Sub

    Friend Sub ClearConnectionState(entryId As String)
        If String.IsNullOrEmpty(entryId) Then Return
        Dim emit As Boolean = False
        SyncLock _connectionStateGate
            Dim current As ExchangeKitConnectionStatus = Nothing
            If _connectionStates.TryGetValue(entryId, current) Then
                _connectionStates.Remove(entryId)
                emit = current.State <> ExchangeKitConnectionState.Stopped OrElse current.ReasonCode.Length > 0
            End If
        End SyncLock
        If emit Then RaiseConnectionStateChanged(New ExchangeKitConnectionStatus(entryId, ExchangeKitConnectionState.Stopped, ""))
    End Sub

    Private Sub RaiseConnectionStateChanged(status As ExchangeKitConnectionStatus)
        Try
            RaiseEvent ConnectionStateChanged(Me, New ExchangeKitConnectionStateChangedEventArgs(status))
        Catch ex As Exception When Not TypeOf ex Is OutOfMemoryException
            _ports.Log.Invoke("Exchange kit: a connection-state handler failed (" & ex.GetType().Name & ")")
        End Try
    End Sub

End Class
