Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>Input for creating a StreamsPlayer broadcast (FMSWIN-0393 stage 16-A2 / 16-C, structure/sm-broadcasts.md 4 and 10.3).</summary>
Friend NotInheritable Class BroadcastCreateRequest

    Friend Const Ttl24h As Long = 86400
    Friend Const Ttl1h As Long = 3600
    Friend Const Ttl7d As Long = 604800
    Friend Const TtlUntilRevoked As Long = 0

    Friend Property TargetPath As String = ""
    Friend Property IsFolder As Boolean
    Friend Property Title As String = ""
    Friend Property TtlSeconds As Long = Ttl24h
    Friend Property Recursive As Boolean
    Friend Property IncludeExternal As Boolean

    Friend Shared Function IsFolderTarget(path As String) As Boolean
        Dim trimmed As String = If(path, "").Trim()
        If trimmed.Length = 0 Then Return False
        Return Directory.Exists(trimmed)
    End Function

    Friend Shared Function DefaultTitle(targetPath As String, isFolder As Boolean) As String
        Dim trimmed As String = If(targetPath, "").Trim()
        Dim candidate As String = ""
        If trimmed.Length > 0 Then
            Try
                If isFolder Then
                    candidate = Path.GetFileName(trimmed.TrimEnd("\"c, "/"c))
                Else
                    candidate = Path.GetFileNameWithoutExtension(trimmed)
                End If
            Catch
            End Try
        End If
        If String.IsNullOrWhiteSpace(candidate) Then Return Localization.T("Трансляция")
        Return candidate
    End Function

    ''' <summary>Reads the stored LanOnlyExport preference (16-C, matching Broadcast_Create_Form.vb:67-71).</summary>
    Friend Shared Function LanOnlyDefault() As Boolean
        Dim settings As New ShareSettings()
        settings.Load()
        Return settings.LanOnlyExport
    End Function

End Class

''' <summary>Outcome of <see cref="BroadcastCreateFlow.RunAsync"/>.</summary>
Friend NotInheritable Class BroadcastCreateOutcome
    Friend Property Ok As Boolean
    Friend Property Broadcast As WorkerBroadcast
    Friend Property Refusal As String = ""
    Friend Property WorkerTooOld As Boolean
End Class

''' <summary>Runs the create-broadcast transaction: enables the gateway if needed, creates the broadcast, remembers
''' IncludeExternal (FMSWIN-0393 stage 16-A2, structure/sm-broadcasts.md 4.3 and 10.3). No UI or kit type.</summary>
Friend NotInheritable Class BroadcastCreateFlow

    Private Sub New()
    End Sub

    Friend Shared Function RunAsync(request As BroadcastCreateRequest,
                                    status As WorkerStatus,
                                    ct As CancellationToken) As Task(Of BroadcastCreateOutcome)
        Return RunAsync(request, status, ct,
                        Function(enabled) BroadcastController.SetBroadcastPolicyAsync(enabled),
                        Function(kind, path, recursive, title, ttl) BroadcastController.CreateBroadcastAsync(kind, path, recursive, title, ttl),
                        AddressOf BroadcastExportPreferences.Remember)
    End Function

    Friend Shared Async Function RunAsync(request As BroadcastCreateRequest,
                                          status As WorkerStatus,
                                          ct As CancellationToken,
                                          setPolicyAsync As Func(Of Boolean, Task(Of WorkerResponse)),
                                          createAsync As Func(Of String, String, Boolean, String, Long, Task(Of WorkerResponse)),
                                          rememberExternal As Action(Of String, Boolean)) As Task(Of BroadcastCreateOutcome)
        If request Is Nothing Then
            Return New BroadcastCreateOutcome With {.Ok = False, .Refusal = BroadcastMessages.Text(BroadcastNoticeReason.Failed)}
        End If

        If status Is Nothing OrElse Not status.BroadcastEnabled Then
            Dim policy As WorkerResponse = Await setPolicyAsync(True)
            If ct.IsCancellationRequested Then
                Return New BroadcastCreateOutcome With {.Ok = False, .Refusal = BroadcastMessages.Text(BroadcastNoticeReason.Failed)}
            End If
            If policy Is Nothing OrElse Not policy.Ok Then
                Return RefusedOutcome(policy, gatewayRequest:=True, action:="SetBroadcastPolicy")
            End If
        End If

        Dim kind As String = If(request.IsFolder, "folder", "file")
        Dim createResp As WorkerResponse = Await createAsync(kind, request.TargetPath, request.Recursive, request.Title, request.TtlSeconds)
        If ct.IsCancellationRequested Then
            Return New BroadcastCreateOutcome With {.Ok = False, .Refusal = BroadcastMessages.Text(BroadcastNoticeReason.Failed)}
        End If
        If createResp IsNot Nothing AndAlso createResp.Ok AndAlso createResp.Broadcast IsNot Nothing Then
            rememberExternal?.Invoke(createResp.Broadcast.Id, request.IncludeExternal)
            Return New BroadcastCreateOutcome With {.Ok = True, .Broadcast = createResp.Broadcast}
        End If

        Return RefusedOutcome(createResp, gatewayRequest:=False, action:="CreateBroadcast")
    End Function

    Private Shared Function RefusedOutcome(resp As WorkerResponse, gatewayRequest As Boolean, action As String) As BroadcastCreateOutcome
        Dim reason As BroadcastNoticeReason = BroadcastMessages.ReasonFor(resp, gatewayRequest)
        Dim detail As String = "no answer"
        If resp IsNot Nothing Then
            detail = If(resp.IsProblem, "exchange problem " & resp.Problem.ToString(), If(resp.Error, ""))
        End If
        AppFileLogger.WriteLine("Broadcasts: " & action & " failed (" & reason.ToString() & "): " & detail)
        Return New BroadcastCreateOutcome With {
            .Ok = False,
            .Refusal = BroadcastMessages.Text(reason, If(resp Is Nothing, "", resp.Error)),
            .WorkerTooOld = (reason = BroadcastNoticeReason.WorkerTooOld)
        }
    End Function

End Class
