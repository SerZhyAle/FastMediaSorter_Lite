Option Strict On

Imports System
Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks

' FMSWIN-1512: Public Sza.ExchangeKit surface over the shared REMOTE-CONTROL 0.38 rule 38 peer-copy
' controller client helper in Sza.ExchangeKit.Core.

''' <summary>Pure capability, fallback-classification, and verified-only Move helpers for direct peer-to-peer SFTP copy.</summary>
Public Module ExchangeKitPeerCopy

    ''' <summary>True when a target's remote command list advertises <c>share peer-copy-start</c>.</summary>
    Public Function SupportsPeerCopy(commands As IReadOnlyList(Of ExchangeKitRemoteCommand)) As Boolean
        Return FindStartCommand(commands) IsNot Nothing
    End Function

    ''' <summary>True when a target's remote command list supports the specified direction (<c>"pull"</c> or <c>"push"</c>).</summary>
    Public Function SupportsDirection(commands As IReadOnlyList(Of ExchangeKitRemoteCommand), direction As String) As Boolean
        Dim cmd As ExchangeKitRemoteCommand = FindStartCommand(commands)
        If cmd Is Nothing Then Return False
        If Not RemoteControlPeerCopyValidation.IsValidDirection(direction) Then Return False
        If cmd.Args IsNot Nothing Then
            For Each arg As ExchangeKitCommandArg In cmd.Args
                If arg Is Nothing OrElse Not String.Equals(arg.Name, "direction", StringComparison.Ordinal) Then Continue For
                If arg.Values Is Nothing OrElse arg.Values.Count = 0 Then
                    Return String.Equals(direction, RemoteControlPeerCopyLimits.DirectionPull, StringComparison.Ordinal)
                End If
                For Each value As String In arg.Values
                    If String.Equals(value, direction, StringComparison.Ordinal) Then Return True
                Next
                Return False
            Next
        End If
        Return String.Equals(direction, RemoteControlPeerCopyLimits.DirectionPull, StringComparison.Ordinal)
    End Function

    ''' <summary>Classifies a raw <see cref="ExchangeKitCommandResult"/> according to REMOTE-CONTROL 0.38 rule 38.</summary>
    Public Function ClassifyFallback(result As ExchangeKitCommandResult,
                                     direction As String,
                                     sourceAdvertisesPush As Boolean,
                                     Optional filesDone As Long = 0,
                                     Optional isMidTransfer As Boolean = False) As RemoteControlPeerCopyFallback
        If result Is Nothing Then
            Return RemoteControlPeerCopyClassifier.Classify(
                RemoteControlStatus.Failed, RemoteControlTimeoutAnswer.Reason, direction, sourceAdvertisesPush, filesDone, isMidTransfer)
        End If
        Return RemoteControlPeerCopyClassifier.Classify(
            CType(result.Status, RemoteControlStatus), result.Reason, direction, sourceAdvertisesPush, filesDone, isMidTransfer)
    End Function

    ''' <summary>Returns only requested base names explicitly reported as <c>verified: true</c>.</summary>
    Public Function FilterDeletableMoveItems(requestedItems As IEnumerable(Of String),
                                             completedItems As IEnumerable(Of RemoteControlPeerCopyCompletedItem)) As IReadOnlyList(Of String)
        Return RemoteControlPeerCopyMoveHelper.FilterDeletableItems(requestedItems, completedItems)
    End Function

    ''' <summary>Returns only requested base names explicitly verified in a complete terminal status matching <paramref name="expectedJobId"/>.</summary>
    Public Function FilterDeletableMoveItems(requestedItems As IEnumerable(Of String),
                                             status As RemoteControlPeerCopyStatusResult,
                                             expectedJobId As String) As IReadOnlyList(Of String)
        Return RemoteControlPeerCopyMoveHelper.FilterDeletableItems(requestedItems, status, expectedJobId)
    End Function

    ''' <summary>Deletes source items via the caller's SFTP callback ONLY for items reported <c>verified: true</c>.</summary>
    Public Function DeleteVerifiedSourceItemsAsync(requestedItems As IEnumerable(Of String),
                                                   completedItems As IEnumerable(Of RemoteControlPeerCopyCompletedItem),
                                                   deleteSourceItemAsync As Func(Of String, CancellationToken, Task(Of Boolean)),
                                                   Optional ct As CancellationToken = Nothing) As Task(Of RemoteControlPeerCopyMoveDeleteResult)
        Return RemoteControlPeerCopyMoveHelper.DeleteVerifiedSourceItemsAsync(requestedItems, completedItems, deleteSourceItemAsync, ct)
    End Function

    ''' <summary>Deletes source items ONLY for items verified in a complete terminal status matching <paramref name="expectedJobId"/>.</summary>
    Public Function DeleteVerifiedSourceItemsAsync(requestedItems As IEnumerable(Of String),
                                                   status As RemoteControlPeerCopyStatusResult,
                                                   expectedJobId As String,
                                                   deleteSourceItemAsync As Func(Of String, CancellationToken, Task(Of Boolean)),
                                                   Optional ct As CancellationToken = Nothing) As Task(Of RemoteControlPeerCopyMoveDeleteResult)
        Return RemoteControlPeerCopyMoveHelper.DeleteVerifiedSourceItemsAsync(requestedItems, status, expectedJobId, deleteSourceItemAsync, ct)
    End Function

    Private Function FindStartCommand(commands As IReadOnlyList(Of ExchangeKitRemoteCommand)) As ExchangeKitRemoteCommand
        If commands Is Nothing Then Return Nothing
        For Each cmd As ExchangeKitRemoteCommand In commands
            If cmd IsNot Nothing AndAlso String.Equals(cmd.Name, RemoteControlPeerCopyVerbs.Start, StringComparison.Ordinal) Then
                Return cmd
            End If
        Next
        Return Nothing
    End Function

End Module

Partial Public NotInheritable Class ExchangeKitClient

    ''' <summary>Dispatches <c>share peer-copy-start</c> over the entry's shared control stream with optional single push retry.</summary>
    Public Async Function StartPeerCopyAsync(entryId As String,
                                             destinationDeviceId As String,
                                             request As RemoteControlPeerCopyStartRequest,
                                             timeoutMs As Integer,
                                             Optional sourceDeviceId As String = "",
                                             Optional sourceAdvertisesPush As Boolean = False,
                                             Optional ct As CancellationToken = Nothing) As Task(Of RemoteControlPeerCopyStartResult)
        If request Is Nothing Then Throw New ArgumentNullException(NameOf(request))
        Dim entry As ExchangeEntry = EntryOf(entryId)
        Return Await WithSessionAsync(Of RemoteControlPeerCopyStartResult)(entry, ct, Async Function(session)
            Dim live As ExchangeControlSession = Await LiveAsync(session, timeoutMs, ct).ConfigureAwait(False)
            If live Is Nothing Then
                Dim fb As RemoteControlPeerCopyFallback = RemoteControlPeerCopyClassifier.Classify(
                    RemoteControlStatus.Failed, "unavailable", request.Direction, False, 0, False)
                Return New RemoteControlPeerCopyStartResult(False, String.Empty, RemoteControlPeerCopyState.Unknown,
                                                            request.Direction, String.Empty, If(destinationDeviceId, String.Empty),
                                                            False, RemoteControlStatus.Failed, 1, "unavailable", fb, Nothing)
            End If
            Dim targets As IReadOnlyList(Of RemoteControlTargetDevice) = TargetsOf(live).ToList()
            Dim destinationTarget As RemoteControlTargetDevice = targets.FirstOrDefault(
                Function(d) String.Equals(d.DeviceId, destinationDeviceId, StringComparison.Ordinal))
            Dim sourceTarget As RemoteControlTargetDevice = If(String.IsNullOrEmpty(sourceDeviceId), Nothing,
                targets.FirstOrDefault(Function(d) String.Equals(d.DeviceId, sourceDeviceId, StringComparison.Ordinal)))
            Return Await RemoteControlPeerCopyClient.StartAsync(
                HooksFor(entry.Id).CarrierFor(live), destinationTarget, request, sourceTarget, sourceAdvertisesPush, ct).ConfigureAwait(False)
        End Function).ConfigureAwait(False)
    End Function

    ''' <summary>Fetches one page of <c>share peer-copy-status</c> over the entry's shared control stream.</summary>
    Public Async Function GetPeerCopyStatusAsync(entryId As String,
                                                 executorDeviceId As String,
                                                 request As RemoteControlPeerCopyStatusRequest,
                                                 timeoutMs As Integer,
                                                 Optional ct As CancellationToken = Nothing) As Task(Of RemoteControlPeerCopyStatusResult)
        If request Is Nothing Then Throw New ArgumentNullException(NameOf(request))
        Dim entry As ExchangeEntry = EntryOf(entryId)
        Return Await WithSessionAsync(Of RemoteControlPeerCopyStatusResult)(entry, ct, Async Function(session)
            Dim live As ExchangeControlSession = Await LiveAsync(session, timeoutMs, ct).ConfigureAwait(False)
            If live Is Nothing Then
                Dim fb As New RemoteControlPeerCopyFallback(RemoteControlPeerCopyFallbackAction.SurfaceError, "unavailable")
                Return New RemoteControlPeerCopyStatusResult(False, RemoteControlStatus.Failed, 1, "unavailable",
                                                             request.JobId, RemoteControlPeerCopyState.Unknown, String.Empty,
                                                             String.Empty, String.Empty, 0, 0, 0, 0, String.Empty, 0, 0,
                                                             Nothing, False, Nothing, False, String.Empty, String.Empty, String.Empty, fb)
            End If
            Dim executorTarget As RemoteControlTargetDevice = TargetsOf(live).FirstOrDefault(
                Function(d) String.Equals(d.DeviceId, executorDeviceId, StringComparison.Ordinal))
            If executorTarget Is Nothing Then Throw New ArgumentException("no such command target", NameOf(executorDeviceId))
            Return Await RemoteControlPeerCopyClient.GetStatusPageAsync(
                HooksFor(entry.Id).CarrierFor(live), executorTarget, request, ct).ConfigureAwait(False)
        End Function).ConfigureAwait(False)
    End Function

    ''' <summary>Collects all pages of <c>completedItems[]</c> and <c>failures[]</c> from <c>share peer-copy-status</c>.</summary>
    Public Async Function CollectPeerCopyStatusAsync(entryId As String,
                                                     executorDeviceId As String,
                                                     jobId As String,
                                                     timeoutMs As Integer,
                                                     Optional pageLimit As Integer = RemoteControlPeerCopyLimits.PageLimitDefault,
                                                     Optional ct As CancellationToken = Nothing) As Task(Of RemoteControlPeerCopyStatusResult)
        Dim entry As ExchangeEntry = EntryOf(entryId)
        Return Await WithSessionAsync(Of RemoteControlPeerCopyStatusResult)(entry, ct, Async Function(session)
            Dim live As ExchangeControlSession = Await LiveAsync(session, timeoutMs, ct).ConfigureAwait(False)
            If live Is Nothing Then
                Dim fb As New RemoteControlPeerCopyFallback(RemoteControlPeerCopyFallbackAction.SurfaceError, "unavailable")
                Return New RemoteControlPeerCopyStatusResult(False, RemoteControlStatus.Failed, 1, "unavailable",
                                                             jobId, RemoteControlPeerCopyState.Unknown, String.Empty,
                                                             String.Empty, String.Empty, 0, 0, 0, 0, String.Empty, 0, 0,
                                                             Nothing, False, Nothing, False, String.Empty, String.Empty, String.Empty, fb)
            End If
            Dim executorTarget As RemoteControlTargetDevice = TargetsOf(live).FirstOrDefault(
                Function(d) String.Equals(d.DeviceId, executorDeviceId, StringComparison.Ordinal))
            If executorTarget Is Nothing Then Throw New ArgumentException("no such command target", NameOf(executorDeviceId))
            Return Await RemoteControlPeerCopyClient.CollectStatusAsync(
                HooksFor(entry.Id).CarrierFor(live), executorTarget, jobId, pageLimit, 256, ct).ConfigureAwait(False)
        End Function).ConfigureAwait(False)
    End Function

    ''' <summary>Sends <c>share peer-copy-cancel</c> over the entry's shared control stream.</summary>
    Public Async Function CancelPeerCopyAsync(entryId As String,
                                              executorDeviceId As String,
                                              jobId As String,
                                              timeoutMs As Integer,
                                              Optional ct As CancellationToken = Nothing) As Task(Of RemoteControlPeerCopyCancelResult)
        Dim entry As ExchangeEntry = EntryOf(entryId)
        Return Await WithSessionAsync(Of RemoteControlPeerCopyCancelResult)(entry, ct, Async Function(session)
            Dim live As ExchangeControlSession = Await LiveAsync(session, timeoutMs, ct).ConfigureAwait(False)
            If live Is Nothing Then
                Return New RemoteControlPeerCopyCancelResult(False, jobId, False, RemoteControlStatus.Failed, 1, "unavailable")
            End If
            Dim executorTarget As RemoteControlTargetDevice = TargetsOf(live).FirstOrDefault(
                Function(d) String.Equals(d.DeviceId, executorDeviceId, StringComparison.Ordinal))
            If executorTarget Is Nothing Then Throw New ArgumentException("no such command target", NameOf(executorDeviceId))
            Return Await RemoteControlPeerCopyClient.CancelAsync(
                HooksFor(entry.Id).CarrierFor(live), executorTarget, jobId, ct).ConfigureAwait(False)
        End Function).ConfigureAwait(False)
    End Function

End Class
