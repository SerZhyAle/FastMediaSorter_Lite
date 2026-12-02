Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>
''' The outside probe of the shared port without a window (ticket FMSWIN-0400, part 11-F1): one
''' <see cref="SftpProbe.ProbeAsync"/> run from this PC against the external address, the answer and its time, and the words
''' and the tone that say it. It never starts by itself - a caller runs it on a command. One probe at a time; the instance
''' belongs to the thread that runs it (the UI thread in the product).
''' </summary>
Friend NotInheritable Class InternetProbe

    ''' <summary>The tone names of <see cref="VerdictTone"/> and <see cref="InternetAccessModel.SummaryTone"/>.</summary>
    Friend Const ToneSuccess As String = "Success"
    Friend Const ToneWarning As String = "Warning"
    Friend Const ToneDanger As String = "Danger"
    Friend Const ToneNeutral As String = "Neutral"

    Private ReadOnly _probe As Func(Of String, Integer, Task(Of SftpProbe.ProbeResult))
    Private ReadOnly _clock As Func(Of DateTime)
    Private _pending As Task(Of SftpProbe.ProbeResult)
    Private _busy As Boolean
    Private _runningEndpoint As String = ""
    Private _lastEndpoint As String = ""
    Private _last As SftpProbe.ProbeResult?
    Private _lastAt As DateTime?

    Friend Sub New()
        Me.New(Nothing, Nothing)
    End Sub

    ''' <summary>The same with the network step and the clock replaceable (a fixture or a fact hands in its own; the product
    ''' passes Nothing).</summary>
    Friend Sub New(probe As Func(Of String, Integer, Task(Of SftpProbe.ProbeResult)), clock As Func(Of DateTime))
        _probe = probe
        If _probe Is Nothing Then _probe = Function(host, port) SftpProbe.ProbeAsync(host, port)
        _clock = clock
        If _clock Is Nothing Then _clock = Function() DateTime.Now
    End Sub

    ''' <summary>The answer of the last finished run; Nothing until one finished and after a run that failed.</summary>
    Friend ReadOnly Property Last As SftpProbe.ProbeResult?
        Get
            Return _last
        End Get
    End Property

    ''' <summary>When <see cref="Last"/> arrived.</summary>
    Friend ReadOnly Property LastAt As DateTime?
        Get
            Return _lastAt
        End Get
    End Property

    Friend ReadOnly Property IsBusy As Boolean
        Get
            Return _busy
        End Get
    End Property

    ''' <summary>Probes <paramref name="endpoint"/> - "host:port" as the address row shows it, or the bare host - on
    ''' <paramref name="port"/>. A call made while a run is in flight returns that run. A run that fails unexpectedly is
    ''' logged and leaves <see cref="Last"/> empty: a caller reads <see cref="Last"/> to tell a verdict from a failed run,
    ''' and the returned value means nothing then. A cancellation passes through and keeps the previous answer.</summary>
    Friend Function RunAsync(endpoint As String, port As Integer,
                             Optional ct As CancellationToken = Nothing) As Task(Of SftpProbe.ProbeResult)
        If _pending IsNot Nothing Then Return _pending
        Dim run As Task(Of SftpProbe.ProbeResult) = RunOnceAsync(HostOf(endpoint, port), port, ct)
        If Not run.IsCompleted Then _pending = run
        Return run
    End Function

    Private Async Function RunOnceAsync(host As String, port As Integer,
                                        ct As CancellationToken) As Task(Of SftpProbe.ProbeResult)
        ct.ThrowIfCancellationRequested()
        Dim shown As String = host & ":" & port.ToString(CultureInfo.InvariantCulture)
        _busy = True
        _runningEndpoint = shown
        Try
            ' No ConfigureAwait(False): the answer is stored on the thread that asked.
            Dim res As SftpProbe.ProbeResult = Await _probe(host, port).WaitAsync(ct)
            _last = res
            _lastAt = _clock()
            _lastEndpoint = shown
            Return res
        Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
            ' SftpProbe maps every network failure to a ProbeResult itself, so this is only the truly unexpected - no verdict
            ' is guessed for it.
            AppFileLogger.LogException("Internet probe", ex)
            _last = Nothing
            _lastAt = Nothing
            Return SftpProbe.ProbeResult.BadInput
        Finally
            _busy = False
            _pending = Nothing
        End Try
    End Function

    ''' <summary>The host of an endpoint: the text without its trailing ":port". A suffix that is the end of an IPv6
    ''' literal ("2001:db8::2222" on port 2222) stays.</summary>
    Friend Shared Function HostOf(endpoint As String, port As Integer) As String
        Dim text As String = If(endpoint, "").Trim()
        Dim suffix As String = ":" & port.ToString(CultureInfo.InvariantCulture)
        If Not text.EndsWith(suffix, StringComparison.Ordinal) Then Return text
        Dim host As String = text.Substring(0, text.Length - suffix.Length)
        Return If(host.EndsWith(":"c), text, host)
    End Function

    ''' <summary>Success only for an answer from an SSH server; Warning for "something is there but it is not us" and for a
    ''' peer that hung up before any banner (SHARE-SESSION 1.3 (iii): undetermined); Neutral for the inconclusive negative -
    ''' the probe leaves from this same PC, so a danger tone would overstate what it knows.</summary>
    Friend Shared Function VerdictTone(res As SftpProbe.ProbeResult) As String
        Select Case res
            Case SftpProbe.ProbeResult.SshOk
                Return ToneSuccess
            Case SftpProbe.ProbeResult.PortOpen, SftpProbe.ProbeResult.ClosedBeforeBanner
                Return ToneWarning
            Case Else
                Return ToneNeutral
        End Select
    End Function

    ''' <summary>The one-line verdict of the old port-forward window's own "Тест" button, which words it with the endpoint.</summary>
    Friend Shared Function BriefLine(res As SftpProbe.ProbeResult, endpoint As String) As String
        Select Case res
            Case SftpProbe.ProbeResult.SshOk
                Return Localization.TF("SFTP-сервер доступен: {0}", endpoint)
            Case SftpProbe.ProbeResult.PortOpen
                Return Localization.TF("Порт открыт, но SFTP не ответил: {0}", endpoint)
            Case SftpProbe.ProbeResult.ClosedBeforeBanner
                ' SHARE-SESSION 1.3 (iii): hung up before any banner - undetermined, never "not SFTP"
                Return Localization.T("Сервер закрыл соединение, не успев ответить. Возможно, достигнут предел подключений; повторите через минуту.")
            Case SftpProbe.ProbeResult.Timeout, SftpProbe.ProbeResult.Refused
                Return Localization.TF("С этого ПК не отвечает ({0}). Роутер может не пускать на свой внешний адрес изнутри - проверьте с телефона по мобильной сети.", endpoint)
            Case Else
                Return Localization.T("Адрес некорректен.")
        End Select
    End Function

    ''' <summary>The probe row: the running line, the verdict with its time, or "not checked yet".</summary>
    Friend Function ResultLine() As String
        If _busy Then Return ShareText.AccessTestRunningLine(_runningEndpoint)
        If Not _last.HasValue OrElse Not _lastAt.HasValue Then Return Localization.T("ещё не проверялось")
        Return Localization.TF("{0}, {1:t}", ShareText.AccessTestResultLine(_last.Value, _lastEndpoint), _lastAt.Value)
    End Function

    ''' <summary>Under the probe row: the address while it runs, then what the verdict means; "" until a run finished.</summary>
    Friend Function DetailText() As String
        If _busy Then Return ShareText.AccessTestTargetLine(_runningEndpoint)
        If Not _last.HasValue Then Return ""
        Return ShareText.AccessPageTestDetail(_last.Value)
    End Function

End Class
