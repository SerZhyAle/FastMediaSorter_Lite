Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

''' <summary>The lines of the network page that depend on the worker's state, as pure functions (ticket FMSWIN-0401,
''' slice 12-A2; structure/sm-settings 8.3.3). The "pending" line belongs to the draft row, not to this module.</summary>
Friend Module NetworkStateText

    ''' <summary>The port the server is actually on, or 0.</summary>
    Friend Function LivePort(status As WorkerStatus) As Integer
        If status Is Nothing OrElse Not status.Running Then Return 0
        Return status.ListenPort
    End Function

    ''' <summary>Either the honest verdict on a port that is not serving, or the re-export reminder once the
    ''' number really moved; "" when there is nothing to say.</summary>
    Friend Function PortLine(status As WorkerStatus, baseline As NetworkPolicyBaseline, openedWithPort As Integer) As String
        Dim warn As String = ShareController.PortWarning(status)
        If warn <> "" Then Return warn
        Dim live As Integer = LivePort(status)
        If live > 0 AndAlso live <> openedWithPort Then Return ShareText.PortReexportHint()
        Return ""
    End Function

    ''' <summary>The line under the LAN-only switch: only the older-worker refusal has anything to say.</summary>
    Friend Function LanOnlyLine() As String
        Return ShareController.PolicyWarning()
    End Function

End Module
