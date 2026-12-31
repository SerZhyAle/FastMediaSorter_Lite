Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Threading

''' <summary>
''' Transport layer used to fulfill a <see cref="FileEngineClient"/> call.
''' </summary>
Public Enum FileEngineTransportKind
    None = 0
    TierB = 1
    TierA = 2
    Fallback = 3
End Enum

''' <summary>
''' Options controlling <see cref="FileEngineClient"/> discovery, isolation, and Tier B preference.
''' </summary>
Public NotInheritable Class FileEngineClientOptions
    Public Property DiscoveryOptions As FileEngineDiscoveryOptions
    Public Property Isolation As FileEngineIsolationOptions
    Public Property SessionOptions As FileEngineTierBSessionOptions
    Public Property PreferTierB As Boolean = True
    Public Property WorkingDirectory As String = ""
End Class

''' <summary>
''' Result of one call routed through <see cref="FileEngineClient"/> with transport provenance.
''' </summary>
Public NotInheritable Class FileEngineClientCallResult
    Public Property Result As FileEngineExecutionResult
    Public Property TransportUsed As FileEngineTransportKind = FileEngineTransportKind.None
    Public Property DowngradedToTierA As Boolean
    Public Property TierBFailureKind As FileEngineTierBFailureKind = FileEngineTierBFailureKind.None
    Public Property ChildCleanedUp As Boolean
End Class

''' <summary>
''' Unified FileDO client coordinating discovery, Tier B resident stdio NDJSON session,
''' transparent automatic downgrade to Tier A on absence/crash/malformed NDJSON/timeout
''' (before mutation), and in-process fallback boundaries (WINDOWS-FILE-ENGINE v0.1 rules 8-9).
''' </summary>
Public NotInheritable Class FileEngineClient
    Implements IDisposable

    Private ReadOnly _discovery As FileEngineDiscovery
    Private ReadOnly _tierARunner As FileEngineTierARunner
    Private ReadOnly _session As FileEngineTierBSession
    Private ReadOnly _clientOptions As FileEngineClientOptions
    Private _disposed As Boolean

    Public Sub New(
        Optional clientOptions As FileEngineClientOptions = Nothing,
        Optional discovery As FileEngineDiscovery = Nothing,
        Optional tierATransport As IFileEngineProcessTransport = Nothing,
        Optional sessionProcessFactory As IFileEngineSessionProcessFactory = Nothing)

        _clientOptions = If(clientOptions, New FileEngineClientOptions())
        _discovery = If(discovery, New FileEngineDiscovery())
        _tierARunner = New FileEngineTierARunner(_discovery, tierATransport)

        Dim sessionOpts As FileEngineTierBSessionOptions = If(_clientOptions.SessionOptions, New FileEngineTierBSessionOptions())
        If sessionOpts.Isolation Is Nothing Then
            sessionOpts.Isolation = _clientOptions.Isolation
        End If
        If String.IsNullOrWhiteSpace(sessionOpts.WorkingDirectory) Then
            sessionOpts.WorkingDirectory = If(_clientOptions.WorkingDirectory, "")
        End If
        _session = New FileEngineTierBSession(sessionOpts, sessionProcessFactory)
    End Sub

    Public ReadOnly Property Session As FileEngineTierBSession
        Get
            Return _session
        End Get
    End Property

    Public ReadOnly Property Discovery As FileEngineDiscovery
        Get
            Return _discovery
        End Get
    End Property

    Public Function Execute(
        options As FileEngineRunOptions,
        Optional timeoutMs As Integer = 0,
        Optional streamEvents As Boolean = False,
        Optional cancellationToken As CancellationToken = Nothing,
        Optional isMutatingOperation As Boolean? = Nothing) As FileEngineClientCallResult

        If options Is Nothing Then Throw New ArgumentNullException(NameOf(options))
        If _disposed Then
            Return New FileEngineClientCallResult With {
                .TransportUsed = FileEngineTransportKind.Fallback,
                .TierBFailureKind = FileEngineTierBFailureKind.Disposed,
                .Result = FileEngineFallbackPolicy.CreateFallbackResult(
                    FileEngineFallbackKind.StartFailed,
                    "client-disposed",
                    options.OperationName,
                    cancellationToken.IsCancellationRequested)
            }
        End If

        Dim discOpts As FileEngineDiscoveryOptions = BuildDiscoveryOptions(options)
        Dim resolved As FileEngineDiscoveryResult = _discovery.Resolve(discOpts)
        If Not resolved.Resolved Then
            Return New FileEngineClientCallResult With {
                .TransportUsed = FileEngineTransportKind.Fallback,
                .Result = FileEngineFallbackPolicy.CreateFallbackResult(
                    resolved.FallbackKind,
                    resolved.DiagnosticToken,
                    options.OperationName,
                    cancellationToken.IsCancellationRequested)
            }
        End If

        Dim effectiveRunOpts As FileEngineRunOptions = WithDefaults(options)

        ' Per-call variables belong only to the one-shot child, even when a session is already running.
        If _clientOptions.PreferTierB AndAlso If(effectiveRunOpts.ExtraEnvironment?.Count, 0) = 0 Then
            Dim tierBOutcome As FileEngineTierBCallOutcome = _session.ExecuteCall(
                resolved.ExePath,
                resolved.Manifest,
                effectiveRunOpts,
                timeoutMs,
                streamEvents,
                cancellationToken,
                isMutatingOperation)

            If tierBOutcome.FailureKind = FileEngineTierBFailureKind.None Then
                Dim usedKind As FileEngineTransportKind =
                    If(tierBOutcome.Result IsNot Nothing AndAlso tierBOutcome.Result.ShouldFallback,
                       FileEngineTransportKind.Fallback,
                       FileEngineTransportKind.TierB)
                Return New FileEngineClientCallResult With {
                    .Result = tierBOutcome.Result,
                    .TransportUsed = usedKind,
                    .DowngradedToTierA = False,
                    .TierBFailureKind = FileEngineTierBFailureKind.None,
                    .ChildCleanedUp = tierBOutcome.ChildCleanedUp
                }
            End If

            ' Never downgrade/retry on schemaVersion refusal, cancel grace expiry, or post-mutation failures.
            If Not tierBOutcome.ShouldDowngradeToTierA Then
                Dim noRetryResult As FileEngineExecutionResult = tierBOutcome.Result
                If noRetryResult Is Nothing Then
                    noRetryResult = New FileEngineExecutionResult With {
                        .Started = True,
                        .UsableAnswer = False,
                        .Succeeded = False,
                        .ShouldFallback = False,
                        .FallbackKind = FileEngineFallbackKind.None,
                        .OutcomeKind = FileEngineOutcomeKind.OperationalFailure,
                        .Command = If(options.OperationName, "").Trim(),
                        .Verdict = FileEngineVerdict.NotProven,
                        .VerdictRaw = "Not proven",
                        .StopRequested = tierBOutcome.CancelFrameSent,
                        .DiagnosticToken = FileEngineFallbackPolicy.SanitizeDiagnosticToken(tierBOutcome.FailureKind.ToString(), "tier-b-failure")
                    }
                End If
                Return New FileEngineClientCallResult With {
                    .Result = noRetryResult,
                    .TransportUsed = FileEngineTransportKind.TierB,
                    .DowngradedToTierA = False,
                    .TierBFailureKind = tierBOutcome.FailureKind,
                    .ChildCleanedUp = tierBOutcome.ChildCleanedUp
                }
            End If

            ' Transparent automatic downgrade to Tier A baseline.
            Dim tierAResult As FileEngineExecutionResult = _tierARunner.RunWithResolvedEngine(
                resolved.ExePath,
                resolved.Manifest,
                effectiveRunOpts,
                cancellationToken)
            Return New FileEngineClientCallResult With {
                .Result = tierAResult,
                .TransportUsed = If(tierAResult.ShouldFallback, FileEngineTransportKind.Fallback, FileEngineTransportKind.TierA),
                .DowngradedToTierA = True,
                .TierBFailureKind = tierBOutcome.FailureKind,
                .ChildCleanedUp = tierBOutcome.ChildCleanedUp
            }
        End If

        Dim directResult As FileEngineExecutionResult = _tierARunner.RunWithResolvedEngine(
            resolved.ExePath,
            resolved.Manifest,
            effectiveRunOpts,
            cancellationToken)
        Return New FileEngineClientCallResult With {
            .Result = directResult,
            .TransportUsed = If(directResult.ShouldFallback, FileEngineTransportKind.Fallback, FileEngineTransportKind.TierA),
            .DowngradedToTierA = False,
            .TierBFailureKind = FileEngineTierBFailureKind.None,
            .ChildCleanedUp = False
        }
    End Function

    Public Function Run(
        options As FileEngineRunOptions,
        Optional timeoutMs As Integer = 0,
        Optional streamEvents As Boolean = False,
        Optional cancellationToken As CancellationToken = Nothing,
        Optional isMutatingOperation As Boolean? = Nothing) As FileEngineExecutionResult

        Return Execute(options, timeoutMs, streamEvents, cancellationToken, isMutatingOperation).Result
    End Function

    Private Function BuildDiscoveryOptions(options As FileEngineRunOptions) As FileEngineDiscoveryOptions
        Dim baseOpts As FileEngineDiscoveryOptions = If(options.DiscoveryOptions, _clientOptions.DiscoveryOptions)
        If baseOpts Is Nothing Then
            Return New FileEngineDiscoveryOptions With {
                .RequiredOperation = options.OperationName,
                .RequiredOptions = options.RequiredOptions
            }
        End If
        If Not String.IsNullOrWhiteSpace(baseOpts.RequiredOperation) Then
            Return baseOpts
        End If
        Return New FileEngineDiscoveryOptions With {
            .AppEnvPrefix = baseOpts.AppEnvPrefix,
            .MinCliVersion = baseOpts.MinCliVersion,
            .RealAppDirectory = baseOpts.RealAppDirectory,
            .RequiredOperation = options.OperationName,
            .RequiredOptions = If(baseOpts.RequiredOptions, options.RequiredOptions),
            .ProbeTimeoutMs = baseOpts.ProbeTimeoutMs
        }
    End Function

    Private Function WithDefaults(options As FileEngineRunOptions) As FileEngineRunOptions
        Return New FileEngineRunOptions With {
            .OperationName = options.OperationName,
            .Arguments = options.Arguments,
            .RequiredOptions = options.RequiredOptions,
            .DiscoveryOptions = options.DiscoveryOptions,
            .Isolation = If(options.Isolation, _clientOptions.Isolation),
            .WorkingDirectory = If(Not String.IsNullOrWhiteSpace(options.WorkingDirectory), options.WorkingDirectory, _clientOptions.WorkingDirectory),
            .EventsFilePath = options.EventsFilePath,
            .StopFilePath = options.StopFilePath,
            .StopGraceMs = options.StopGraceMs,
            .PollIntervalMs = options.PollIntervalMs,
            .ExtraEnvironment = options.ExtraEnvironment,
            .OnEvent = options.OnEvent,
            .EnsureJsonFlag = options.EnsureJsonFlag,
            .SourceSeen = options.SourceSeen,
            .ControlledFolderAccessProbe = options.ControlledFolderAccessProbe
        }
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        If _disposed Then Return
        _disposed = True
        _session.Dispose()
    End Sub

End Class
