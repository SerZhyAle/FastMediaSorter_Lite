Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>The draft set "network" (decision S-8): port, address for clients, third-party range, applied in that order
''' by one «Применить». FMSWIN-0393 stage 15-A2.</summary>
Friend NotInheritable Class ExchangeNetworkSettings
    Private ReadOnly _settings As ExchangeSettings
    Private ReadOnly _setListen As Func(Of String, ExchangeProcess.ListenOutcome)
    Private ReadOnly _setEndpoint As Func(Of String, ExchangeProcess.ConfigOutcome)
    Private ReadOnly _setRange As Func(Of String, ExchangeProcess.ConfigOutcome)
    Private ReadOnly _stopServer As Func(Of ExchangeProcess.StopOutcome)
    Private ReadOnly _startServer As Func(Of ExchangeProcess.StartOutcome)
    Private _listenBaseline As String = ""

    Friend Sub New(settings As ExchangeSettings)
        Me.New(settings,
               Function(listen) ExchangeProcess.SetListen(listen),
               Function(endpoint) ExchangeProcess.SetEndpoint(endpoint),
               Function(range) ExchangeProcess.SetPortRange(range),
               Function() ExchangeProcess.StopServer(),
               Function() ExchangeProcess.Start())
    End Sub

    ''' <summary>Test seam: replaces the binary write / restart calls.</summary>
    Friend Sub New(settings As ExchangeSettings,
                   setListen As Func(Of String, ExchangeProcess.ListenOutcome),
                   setEndpoint As Func(Of String, ExchangeProcess.ConfigOutcome),
                   setRange As Func(Of String, ExchangeProcess.ConfigOutcome),
                   stopServer As Func(Of ExchangeProcess.StopOutcome),
                   startServer As Func(Of ExchangeProcess.StartOutcome))
        _settings = settings
        _setListen = setListen
        _setEndpoint = setEndpoint
        _setRange = setRange
        _stopServer = stopServer
        _startServer = startServer
    End Sub

    ''' <summary>Raised after ListenPort is saved into ExchangeSettings.</summary>
    Friend Event SettingsSaved As EventHandler

    Friend Property BaselinePort As Integer = ExchangeSettings.DefaultPort
    Friend Property BaselineEndpoint As String = ""
    Friend Property BaselineRangeLow As Integer = 40000
    Friend Property BaselineRangeHigh As Integer = 40100

    Friend Sub TakeBaseline(model As ExchangeGroupModel, report As ExchangeProcess.InspectReport)
        If model IsNot Nothing Then
            BaselinePort = Math.Max(ExchangeSettings.MinPort, Math.Min(ExchangeSettings.MaxPort, model.ShownPort()))
            BaselineEndpoint = If(model.PublicEndpoint, "")
        End If
        If report IsNot Nothing AndAlso report.Answered Then
            _listenBaseline = If(report.Listen, "")
            If report.Port > 0 Then
                BaselinePort = Math.Max(ExchangeSettings.MinPort, Math.Min(ExchangeSettings.MaxPort, report.Port))
            End If
            BaselineEndpoint = If(report.PublicEndpoint, "")
            Dim lo As Integer = 0
            Dim hi As Integer = 0
            If ExchangePortRangeRules.TryParse(report.PortRange, lo, hi) Then
                BaselineRangeLow = Math.Max(ExchangeSettings.MinPort, Math.Min(ExchangeSettings.MaxPort, lo))
                BaselineRangeHigh = Math.Max(ExchangeSettings.MinPort, Math.Min(ExchangeSettings.MaxPort, hi))
            End If
        End If
    End Sub

    ''' <summary>The question of ApplyExchangePortAsync (Exchange.vb:482-485) is needed: a console or a service runs and
    ''' the port changed. The kit page shows ExchangeText.PortQuestion(port, consoleRunning) in the draft bar.</summary>
    Friend Function NeedsPortQuestion(port As Integer, model As ExchangeGroupModel) As Boolean
        If port = BaselinePort OrElse model Is Nothing Then Return False
        Return model.Kind = ExchangeRunKind.RunningConsole OrElse
               model.Kind = ExchangeRunKind.ServiceRunning OrElse
               model.Kind = ExchangeRunKind.ServiceStarting OrElse
               model.Kind = ExchangeRunKind.ServiceStopped OrElse
               model.Kind = ExchangeRunKind.ServiceStopping
    End Function

    ''' <summary>Validation of the range row: "" when valid, else the message of ExchangeAdminText.RangeVerdict.</summary>
    Friend Shared Function ValidateRange(low As Integer, high As Integer, Optional listenPort As Integer = 0) As String
        Dim verdict As ExchangePortRangeRules.Verdict = ExchangePortRangeRules.Check(low, high, listenPort)
        Return ExchangeAdminText.RangeVerdict(verdict)
    End Function

    ''' <summary>Validation of the client endpoint row: "" when empty or accepted, else ExchangeAdminText.EndpointVerdict.</summary>
    Friend Shared Function ValidateEndpoint(endpoint As String) As String
        Dim trimmed As String = If(endpoint, "").Trim()
        If trimmed.Length = 0 Then Return ""
        Dim verdict As ExchangeOperatorEndpoint.Verdict = ExchangeOperatorEndpoint.Check(trimmed)
        If verdict = ExchangeOperatorEndpoint.Verdict.Accepted OrElse verdict = ExchangeOperatorEndpoint.Verdict.Empty Then Return ""
        Return ExchangeAdminText.EndpointVerdict(verdict)
    End Function

    ''' <summary>Suggests host:port from known public host or local IPv4, with no external lookup.</summary>
    Friend Shared Function SuggestEndpoint(externalHost As String, localIpv4 As String, port As Integer) As String
        Try
            Return ExchangeOperatorEndpoint.Suggest(If(externalHost, ""), If(localIpv4, ""), port)
        Catch ex As Exception When TypeOf ex Is System.Net.NetworkInformation.NetworkInformationException OrElse TypeOf ex Is InvalidOperationException
            Return ""
        End Try
    End Function

    ''' <summary>Writes the changed values in the order port, endpoint, range; stops at the first refusal; one line per
    ''' changed value. Restarts a running console after a saved port, as ApplyExchangePortAsync does.</summary>
    Friend Async Function ApplyAsync(port As Integer, endpoint As String, rangeLow As Integer, rangeHigh As Integer,
                                     model As ExchangeGroupModel, ct As CancellationToken) As Task(Of IReadOnlyList(Of ServerActionResult))
        Dim results As New List(Of ServerActionResult)()
        Dim trimmedEndpoint As String = If(endpoint, "").Trim()

        ' 1. Listen port
        If port <> BaselinePort Then
            Dim consoleRunning As Boolean = model IsNot Nothing AndAlso model.Kind = ExchangeRunKind.RunningConsole
            Dim listen As String = ExchangeProcess.WithPort(_listenBaseline, port)
            Dim outcome As ExchangeProcess.ListenOutcome = Await Task.Run(Function() _setListen(listen), ct)
            Dim restarted As Boolean = False
            If outcome = ExchangeProcess.ListenOutcome.Saved Then
                If _settings IsNot Nothing Then
                    _settings.ListenPort = port
                    Try
                        _settings.Save()
                        RaiseEvent SettingsSaved(Me, EventArgs.Empty)
                    Catch ex As Exception
                        AppFileLogger.LogException("Exchange: save after port", ex)
                    End Try
                End If
                BaselinePort = port
                _listenBaseline = listen
                If consoleRunning Then
                    Await Task.Run(Function() _stopServer(), ct)
                    Dim started As ExchangeProcess.StartOutcome = Await Task.Run(Function() _startServer(), ct)
                    restarted = (started = ExchangeProcess.StartOutcome.Started)
                End If
            End If
            Dim ok As Boolean = (outcome = ExchangeProcess.ListenOutcome.Saved)
            results.Add(New ServerActionResult(ExchangeText.PortResult(outcome, restarted), ok, "exchange.ports.port"))
            If Not ok Then Return results
        End If

        ' 2. Public endpoint
        If Not String.Equals(trimmedEndpoint, BaselineEndpoint, StringComparison.Ordinal) Then
            Dim epErr As String = ValidateEndpoint(trimmedEndpoint)
            If epErr.Length > 0 Then
                results.Add(New ServerActionResult(epErr, False, "exchange.ports.endpoint"))
                Return results
            End If
            Dim outcome As ExchangeProcess.ConfigOutcome = Await Task.Run(Function() _setEndpoint(trimmedEndpoint), ct)
            Dim ok As Boolean = (outcome = ExchangeProcess.ConfigOutcome.Saved)
            If ok Then BaselineEndpoint = trimmedEndpoint
            Dim savedText As String = If(trimmedEndpoint.Length = 0, ExchangeAdminText.EndpointCleared(), ExchangeAdminText.EndpointSaved())
            results.Add(New ServerActionResult(ExchangeAdminText.ConfigResult(outcome, savedText), ok, "exchange.ports.endpoint"))
            If Not ok Then Return results
        End If

        ' 3. Third-party port range
        If rangeLow <> BaselineRangeLow OrElse rangeHigh <> BaselineRangeHigh Then
            Dim listenPort As Integer = If(port > 0, port, If(model IsNot Nothing, model.ShownPort(), ExchangeSettings.DefaultPort))
            Dim rangeErr As String = ValidateRange(rangeLow, rangeHigh, listenPort)
            If rangeErr.Length > 0 Then
                results.Add(New ServerActionResult(rangeErr, False, "exchange.ports.range"))
                Return results
            End If
            Dim formatted As String = ExchangePortRangeRules.Format(rangeLow, rangeHigh)
            Dim outcome As ExchangeProcess.ConfigOutcome = Await Task.Run(Function() _setRange(formatted), ct)
            Dim ok As Boolean = (outcome = ExchangeProcess.ConfigOutcome.Saved)
            If ok Then
                BaselineRangeLow = rangeLow
                BaselineRangeHigh = rangeHigh
            End If
            results.Add(New ServerActionResult(ExchangeAdminText.ConfigResult(outcome, ExchangeAdminText.RangeSaved()), ok, "exchange.ports.range"))
            If Not ok Then Return results
        End If

        Return results
    End Function
End Class
