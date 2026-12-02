Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>List refresh, degraded state, gateway switch, rescan and revoke for the broadcasts page (FMSWIN-0393
''' stage 16-A2, structure/sm-broadcasts.md 10.3). No UI or kit type.</summary>
Friend NotInheritable Class BroadcastsPageModel

    Private ReadOnly _getStatusAsync As Func(Of Task(Of WorkerStatus))
    Private ReadOnly _listAsync As Func(Of Task(Of WorkerResponse))
    Private ReadOnly _setPolicyAsync As Func(Of Boolean, Task(Of WorkerResponse))
    Private ReadOnly _refreshBroadcastAsync As Func(Of String, Task(Of WorkerResponse))
    Private ReadOnly _revokeBroadcastAsync As Func(Of String, Task(Of WorkerResponse))
    Private _refreshInFlight As Boolean

    Friend Sub New(Optional initialStatus As WorkerStatus = Nothing,
                   Optional getStatusAsync As Func(Of Task(Of WorkerStatus)) = Nothing,
                   Optional listAsync As Func(Of Task(Of WorkerResponse)) = Nothing,
                   Optional setPolicyAsync As Func(Of Boolean, Task(Of WorkerResponse)) = Nothing,
                   Optional refreshBroadcastAsync As Func(Of String, Task(Of WorkerResponse)) = Nothing,
                   Optional revokeBroadcastAsync As Func(Of String, Task(Of WorkerResponse)) = Nothing)
        Me.Status = initialStatus
        If getStatusAsync IsNot Nothing Then
            _getStatusAsync = getStatusAsync
        Else
            _getStatusAsync = Function() ShareController.GetStatusAsync()
        End If
        If listAsync IsNot Nothing Then
            _listAsync = listAsync
        Else
            _listAsync = Function() BroadcastController.ListBroadcastsAsync()
        End If
        If setPolicyAsync IsNot Nothing Then
            _setPolicyAsync = setPolicyAsync
        Else
            _setPolicyAsync = Function(enabled As Boolean) BroadcastController.SetBroadcastPolicyAsync(enabled)
        End If
        If refreshBroadcastAsync IsNot Nothing Then
            _refreshBroadcastAsync = refreshBroadcastAsync
        Else
            _refreshBroadcastAsync = Function(id As String) BroadcastController.RefreshBroadcastAsync(id)
        End If
        If revokeBroadcastAsync IsNot Nothing Then
            _revokeBroadcastAsync = revokeBroadcastAsync
        Else
            _revokeBroadcastAsync = Function(id As String) BroadcastController.RevokeBroadcastAsync(id)
        End If
    End Sub

    Friend Property Status As WorkerStatus
    Friend Property Rows As IReadOnlyList(Of BroadcastRow) = Array.Empty(Of BroadcastRow)()
    Friend Property Degraded As Boolean
    Friend Property DegradedText As String = ""
    Friend Property PendingCreateTarget As String = ""

    Friend ReadOnly Property CanExport As Boolean
        Get
            Return Not Degraded AndAlso Status IsNot Nothing AndAlso Status.BroadcastEnabled AndAlso Status.BroadcastPort > 0
        End Get
    End Property

    Friend Function GatewayOn() As Boolean
        Return Status IsNot Nothing AndAlso Status.BroadcastEnabled
    End Function

    Friend Function GatewayText() As String
        If GatewayOn() Then
            Return Localization.TF("Шлюз трансляций включён (порт {0})", Status.BroadcastPort)
        End If
        Return Localization.T("Шлюз трансляций выключен")
    End Function

    Friend Function TakePendingCreateTarget() As String
        If Degraded Then Return ""
        Dim target As String = If(PendingCreateTarget, "")
        PendingCreateTarget = ""
        Return target
    End Function

    ''' <summary>Fetches status and the broadcast list with an in-flight guard, applying the degraded rules of
    ''' Share_Broadcasts_Form.RefreshStatusAndListAsync.</summary>
    Friend Async Function RefreshAsync(ct As CancellationToken) As Task(Of IReadOnlyList(Of BroadcastRow))
        If _refreshInFlight Then Return Rows
        _refreshInFlight = True
        Try
            Dim statusResp As WorkerStatus = Await _getStatusAsync()
            If ct.IsCancellationRequested Then Return Rows
            Status = statusResp
            If Status Is Nothing Then
                AppFileLogger.WriteLine("Broadcasts: the worker's status is unavailable")
                Degraded = True
                DegradedText = BroadcastMessages.Text(BroadcastNoticeReason.Failed)
                Return Rows
            End If

            If Not BroadcastController.IsSupported(Status) Then
                AppFileLogger.WriteLine("Broadcasts: the worker does not report broadcastSupported")
                Degraded = True
                DegradedText = BroadcastMessages.Text(BroadcastNoticeReason.WorkerTooOld)
                Return Rows
            End If

            Dim listResp As WorkerResponse = Await _listAsync()
            If ct.IsCancellationRequested Then Return Rows
            If listResp IsNot Nothing AndAlso listResp.Ok Then
                Dim items As List(Of WorkerBroadcast) = If(listResp.Broadcasts, New List(Of WorkerBroadcast)())
                Rows = items.Select(Function(b) BroadcastRow.From(b)).ToArray()
                Degraded = False
                DegradedText = ""
            Else
                ReportFailure(listResp, gatewayRequest:=False, action:="ListBroadcasts")
            End If
        Catch ex As Exception
            AppFileLogger.LogException("BroadcastsPageModel.RefreshAsync", ex)
        Finally
            _refreshInFlight = False
        End Try
        Return Rows
    End Function

    Friend Async Function SetGatewayAsync(enabled As Boolean) As Task(Of String)
        If Degraded Then Return DegradedText
        Dim resp As WorkerResponse = Await _setPolicyAsync(enabled)
        If resp IsNot Nothing AndAlso resp.Ok Then
            Await RefreshAsync(CancellationToken.None)
            Return ""
        End If
        Return ReportFailure(resp, gatewayRequest:=True, action:="SetBroadcastPolicy")
    End Function

    Friend Async Function RefreshBroadcastAsync(id As String) As Task(Of String)
        If String.IsNullOrEmpty(id) Then Return ""
        Dim resp As WorkerResponse = Await _refreshBroadcastAsync(id)
        If resp IsNot Nothing AndAlso resp.Ok Then Return ""
        Return ReportFailure(resp, gatewayRequest:=False, action:="RefreshBroadcast")
    End Function

    Friend Async Function RevokeAsync(id As String) As Task(Of String)
        If String.IsNullOrEmpty(id) Then Return ""
        Dim resp As WorkerResponse = Await _revokeBroadcastAsync(id)
        If resp IsNot Nothing AndAlso resp.Ok Then Return ""
        Return ReportFailure(resp, gatewayRequest:=False, action:="RevokeBroadcast")
    End Function

    ''' <summary>Logs one failed request, marks the page degraded on WorkerTooOld and returns the sentence.</summary>
    Friend Function ReportFailure(resp As WorkerResponse, gatewayRequest As Boolean, action As String) As String
        Dim reason As BroadcastNoticeReason = BroadcastMessages.ReasonFor(resp, gatewayRequest)
        Dim detail As String = "no answer"
        If resp IsNot Nothing Then
            detail = If(resp.IsProblem, "exchange problem " & resp.Problem.ToString(), If(resp.Error, ""))
        End If
        AppFileLogger.WriteLine("Broadcasts: " & action & " failed (" & reason.ToString() & "): " & detail)
        Dim sentence As String = BroadcastMessages.Text(reason, If(resp Is Nothing, "", resp.Error))
        If reason = BroadcastNoticeReason.WorkerTooOld Then
            Degraded = True
            DegradedText = sentence
        End If
        Return sentence
    End Function

    ''' <summary>Fixture seam: populates status, rows and degraded state without touching any worker.</summary>
    Friend Sub SeedForTest(status As WorkerStatus,
                           rows As IEnumerable(Of WorkerBroadcast),
                           Optional degraded As Boolean = False,
                           Optional degradedText As String = "")
        Me.Status = status
        Me.Rows = If(rows Is Nothing, Array.Empty(Of BroadcastRow)(), rows.Select(Function(b) BroadcastRow.From(b)).ToArray())
        Me.Degraded = degraded
        Me.DegradedText = If(degradedText, "")
    End Sub

End Class
