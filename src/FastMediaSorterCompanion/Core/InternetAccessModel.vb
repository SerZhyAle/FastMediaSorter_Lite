Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading
Imports System.Threading.Tasks

''' <summary>
''' The "reachable from the internet" state without a window (ticket FMSWIN-0400, part 11-F1): the worker status and its
''' reachability, the firewall verdict of the listen port, the router, and the words that say them. The old port-forward
''' window and the page <c>internet</c> both read it. It never probes the address (<see cref="InternetProbe"/> does, on a
''' command) and never runs the firewall check: it reads the verdict <see cref="SharePortCheck"/> already has. The instance
''' belongs to the thread that refreshes it.
''' </summary>
Friend NotInheritable Class InternetAccessModel

    ''' <summary>How long a refresh waits for the worker to finish determining the reachability: one read a second.</summary>
    Friend Const PollAttempts As Integer = 15
    Private Const PollDelayMs As Integer = 1000

    Private ReadOnly _readStatus As Func(Of Task(Of WorkerStatus))
    Private ReadOnly _verdictFor As Func(Of Integer, PortVerdict)
    Private ReadOnly _gatewayIp As Func(Of String)
    Private ReadOnly _localIp As Func(Of String)
    Private ReadOnly _detectRouter As Func(Of RouterIdentity)
    Private ReadOnly _wait As Func(Of Integer, CancellationToken, Task)
    Private ReadOnly _exchangeSharingLive As Func(Of Boolean)
    Private _status As WorkerStatus
    Private _router As RouterIdentity

    Friend Sub New()
        Me.New(Nothing, Nothing, Nothing, Nothing, Nothing, Nothing, AddressOf ShareManagerObserve.IsExchangeSharingLive)
    End Sub

    ''' <summary>The same with the outside reads replaceable (a fixture or a fact hands in its own; the product passes
    ''' Nothing). <paramref name="detectRouter"/> is run off the calling thread.</summary>
    Friend Sub New(readStatus As Func(Of Task(Of WorkerStatus)),
                   verdictFor As Func(Of Integer, PortVerdict),
                   gatewayIp As Func(Of String),
                   localIp As Func(Of String),
                   detectRouter As Func(Of RouterIdentity),
                   wait As Func(Of Integer, CancellationToken, Task),
                   Optional exchangeSharingLive As Func(Of Boolean) = Nothing)
        _readStatus = readStatus
        If _readStatus Is Nothing Then _readStatus = Function() ShareController.GetStatusAsync()
        _verdictFor = verdictFor
        If _verdictFor Is Nothing Then _verdictFor = Function(port) SharePortCheck.VerdictFor(port)
        _gatewayIp = gatewayIp
        If _gatewayIp Is Nothing Then _gatewayIp = Function() NetworkInfo.DefaultGatewayIp()
        _localIp = localIp
        If _localIp Is Nothing Then _localIp = Function() NetworkInfo.LocalIPv4()
        _detectRouter = detectRouter
        If _detectRouter Is Nothing Then _detectRouter = Function() RouterInfo.Detect()
        _wait = wait
        If _wait Is Nothing Then _wait = Function(milliseconds, ct) Task.Delay(milliseconds, ct)
        _exchangeSharingLive = If(exchangeSharingLive, Function() False)
    End Sub

    ' --- values -----------------------------------------------------------------

    ''' <summary>The last status taken; Nothing until the first one.</summary>
    Friend ReadOnly Property Status As WorkerStatus
        Get
            Return _status
        End Get
    End Property

    Friend ReadOnly Property Running As Boolean
        Get
            Return _status IsNot Nothing AndAlso _status.Running
        End Get
    End Property

    Friend ReadOnly Property Reach As WorkerReachability
        Get
            Return _status?.Reachability
        End Get
    End Property

    Friend ReadOnly Property ListenPort As Integer
        Get
            Return If(_status IsNot Nothing, _status.ListenPort, 0)
        End Get
    End Property

    ''' <summary>The port the outside world uses: the mapped external port when there is one, else the listen port.</summary>
    Friend ReadOnly Property ExternalPort As Integer
        Get
            Dim r As WorkerReachability = Reach
            Return If(r IsNot Nothing AndAlso r.ExternalPort > 0, r.ExternalPort, ListenPort)
        End Get
    End Property

    ''' <summary>The outside host as the worker reports it, "" when it reports none.</summary>
    Friend ReadOnly Property ExternalHost As String
        Get
            Return If(Reach?.ExternalHost, "")
        End Get
    End Property

    ''' <summary>True when there is an address to probe or copy: the server runs, no CGNAT, the outside host is known.</summary>
    Friend ReadOnly Property HasOutsideAddress As Boolean
        Get
            Return PhoneAccessValues.InternetAddress(_status).Length > 0
        End Get
    End Property

    ''' <summary>The firewall check's last answer for the listen port.</summary>
    Friend ReadOnly Property Verdict As PortVerdict
        Get
            Return If(ListenPort > 0, _verdictFor(ListenPort), PortVerdict.NotChecked)
        End Get
    End Property

    ''' <summary>The router's address (the default gateway), "" when unknown. Read on every call.</summary>
    Friend ReadOnly Property RouterAddress As String
        Get
            Return If(_gatewayIp(), "")
        End Get
    End Property

    ''' <summary>"Vendor Model" of the router, "" until it was detected or when nothing could be determined.</summary>
    Friend ReadOnly Property RouterModel As String
        Get
            Return If(_router IsNot Nothing, _router.DisplayName(), "")
        End Get
    End Property

    ''' <summary>The last detected router identity, Nothing before detection.</summary>
    Friend ReadOnly Property Router As RouterIdentity
        Get
            Return _router
        End Get
    End Property

    ''' <summary>This PC's address in the home network: the worker's, else this program's own guess.</summary>
    Friend Function LanAddress() As String
        Dim reported As String = If(Reach?.LanAddress, "")
        Return If(reported.Length > 0, reported, If(_localIp(), ""))
    End Function

    ''' <summary>True only when the home network works and the outside check got an answer.</summary>
    Friend ReadOnly Property WorksBothWays As Boolean
        Get
            Return SummaryTone() = InternetProbe.ToneSuccess
        End Get
    End Property

    ' --- reading ----------------------------------------------------------------

    ''' <summary>Takes a status somebody else already read; Nothing keeps the last one.</summary>
    Friend Sub Apply(status As WorkerStatus)
        If status IsNot Nothing Then _status = status
    End Sub

    ''' <summary>The page's refresh: takes <paramref name="status"/>, reads the worker until the reachability is determined,
    ''' then detects the router once.</summary>
    Friend Async Function RefreshAsync(status As WorkerStatus, ct As CancellationToken) As Task
        Apply(status)
        Await ReadStatusAsync(poll:=True, ct:=ct)
        ct.ThrowIfCancellationRequested()
        Await GetRouterAsync().WaitAsync(ct)
    End Function

    ''' <summary>One status read and, with <paramref name="poll"/>, up to <see cref="PollAttempts"/> more while a running
    ''' server has no reachability yet. <paramref name="changed"/> runs after every read; <paramref name="abandoned"/>
    ''' answering True ends the reading without taking anything more (a closed window).</summary>
    Friend Async Function ReadStatusAsync(poll As Boolean,
                                          Optional changed As Action = Nothing,
                                          Optional abandoned As Func(Of Boolean) = Nothing,
                                          Optional ct As CancellationToken = Nothing) As Task
        If Not Await ReadOnceAsync(changed, abandoned, ct) Then Return
        If Not poll OrElse Not IsDetermining() Then Return
        For attempt As Integer = 1 To PollAttempts
            Await _wait(PollDelayMs, ct)
            If abandoned IsNot Nothing AndAlso abandoned() Then Return
            If Not Await ReadOnceAsync(changed, abandoned, ct) Then Return
            If Not IsDetermining() Then Exit For
        Next
    End Function

    Private Async Function ReadOnceAsync(changed As Action, abandoned As Func(Of Boolean),
                                         ct As CancellationToken) As Task(Of Boolean)
        ct.ThrowIfCancellationRequested()
        ' No ConfigureAwait(False): the status is stored, and changed runs, on the thread that asked.
        Dim read As WorkerStatus = Await _readStatus().WaitAsync(ct)
        If abandoned IsNot Nothing AndAlso abandoned() Then Return False
        Apply(read)
        changed?.Invoke()
        Return True
    End Function

    Private Function IsDetermining() As Boolean
        Return Running AndAlso Reach Is Nothing
    End Function

    ''' <summary>The router's identity, detected once per instance.</summary>
    Friend Async Function GetRouterAsync() As Task(Of RouterIdentity)
        If _router Is Nothing Then _router = Await Task.Run(_detectRouter)
        Return _router
    End Function

    ' --- words ------------------------------------------------------------------

    ''' <summary>The state row: what works right now.</summary>
    Friend Function SummaryText() As String
        If _status IsNot Nothing AndAlso Not _status.Running Then Return StoppedText()
        Return ShareText.AccessStateLine(Reach, ExternalPort, Verdict, ListenPort, _exchangeSharingLive())
    End Function

    ''' <summary>The tone of <see cref="SummaryText"/>, down the same ladder: Danger for a closed firewall, Success for a
    ''' confirmed outside answer, Warning where only the home network works, Neutral otherwise.</summary>
    Friend Function SummaryTone() As String
        Dim r As WorkerReachability = Reach
        If Not Running OrElse r Is Nothing Then Return InternetProbe.ToneNeutral
        If Verdict = PortVerdict.Blocked Then Return InternetProbe.ToneDanger
        If r.IsCgnat Then Return InternetProbe.ToneWarning
        If r.ExternalPortChecked Then
            Return If(r.ExternalPortOpen, InternetProbe.ToneSuccess, InternetProbe.ToneWarning)
        End If
        If Not String.IsNullOrEmpty(r.ExternalHost) Then Return InternetProbe.ToneWarning
        If Not String.IsNullOrEmpty(r.Ipv6Address) Then Return InternetProbe.ToneNeutral
        Return If(String.IsNullOrEmpty(r.LanAddress), InternetProbe.ToneNeutral, InternetProbe.ToneWarning)
    End Function

    ''' <summary>The next step under the state row, "" while there is no honest advice.</summary>
    Friend Function NextStepText() As String
        If Not Running Then Return ""
        Return ShareText.AccessPageNextStepLine(Reach, Verdict)
    End Function

    ''' <summary>The address row: "host:port", or why there is none.</summary>
    Friend Function AddressText() As String
        Return PhoneAccessValues.InternetDisplay(_status)
    End Function

    ''' <summary>The outside port and how the router lets it through, "-" while unknown.</summary>
    Friend Function PortText() As String
        Dim r As WorkerReachability = Reach
        If Not Running OrElse r Is Nothing OrElse ExternalPort <= 0 Then Return "-"
        If String.IsNullOrEmpty(r.PortMapMethod) Then Return Localization.TF("{0}, вручную на роутере", ExternalPort)
        Return Localization.TF("{0}, автоматически (UPnP)", ExternalPort)
    End Function

    ''' <summary>The firewall row.</summary>
    Friend Function FirewallText() As String
        Select Case Verdict
            Case PortVerdict.Open
                Return Localization.TF("Порт {0} открыт в брандмауэре Windows", ListenPort)
            Case PortVerdict.Blocked
                Return ShareText.FirewallBlockedLine(ListenPort, _exchangeSharingLive())
            Case PortVerdict.Unknown
                Return Localization.T("Проверить брандмауэр Windows не удалось - проверьте подключение с телефона.")
            Case PortVerdict.NotListening
                Return ShareText.PortNotAcceptingLine(ListenPort)
            Case Else
                Return Localization.T("не проверялось")
        End Select
    End Function

    ''' <summary>The page's router instruction for the case at hand, without the security warning (its own row).</summary>
    Friend Function RouterSteps() As String
        If Not Running Then Return StoppedText()
        If Reach Is Nothing Then Return Localization.T("Определяем внешний адрес..")
        Return CaseText(AddressOf ShareText.PagePortForwardText)
    End Function

    ''' <summary>The old port-forward window's status line.</summary>
    Friend Function HeadlineText() As String
        If Not Running Then Return StoppedText()
        Dim r As WorkerReachability = Reach
        If r Is Nothing Then Return Localization.T("Определяем внешний адрес..")
        If r.IsCgnat Then Return Localization.T("За CGNAT - извне недоступно.")
        If Not String.IsNullOrEmpty(r.PortMapMethod) Then
            Return Localization.TF("Доступно из интернета: {0}", ExternalHost & ":" & ExternalPort.ToString())
        End If
        If ExternalHost.Length > 0 Then
            Return Localization.TF("Внешний адрес: {0} (нужен проброс порта)", ExternalHost & ":" & ListenPort.ToString())
        End If
        Return Localization.T("Внешний адрес неизвестен - узнайте в роутере.")
    End Function

    ''' <summary>The old port-forward window's text box: the security warning and the instruction; "" while there is
    ''' nothing to advise.</summary>
    Friend Function GuidanceText() As String
        If Not Running OrElse Reach Is Nothing Then Return ""
        Return ShareText.SecurityText() & Environment.NewLine & Environment.NewLine &
               CaseText(AddressOf ShareText.PortForwardText)
    End Function

    ''' <summary>CGNAT, a mapping the router already made (confirmed or not), or the manual forward in the caller's
    ''' wording. Needs a reachability.</summary>
    Private Function CaseText(forward As Func(Of String, Integer, String, Integer, String)) As String
        Dim r As WorkerReachability = Reach
        If r.IsCgnat Then Return ShareText.CgnatText()
        If Not String.IsNullOrEmpty(r.PortMapMethod) Then
            If Not r.ExternalVerified Then Return ShareText.ExternalUnverifiedText()
            Return Localization.T("Порт открыт автоматически (UPnP) - настраивать роутер не нужно. Адрес уже в QR-коде и файле .fmscfg. Учтите: это не подтверждает работу извне - точный тест только с телефона по мобильной сети. При долгой работе общего доступа проверка может устареть; если телефон не подключается, отключите и снова включите общий доступ.")
        End If
        Dim routerIp As String = RouterAddress
        Dim lanIp As String = LanAddress()
        Dim routerText As String = If(routerIp.Length > 0, "http://" & routerIp, Localization.T("адрес роутера"))
        Dim lanText As String = If(lanIp.Length > 0, lanIp, Localization.T("IP этого ПК"))
        Return forward(routerText, ListenPort, lanText, ListenPort)
    End Function

    Private Shared Function StoppedText() As String
        Return Localization.T("Запустите общий доступ, чтобы настроить интернет.")
    End Function

End Class
