Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Security
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>The draft set "radmin" (G22 a) and the browser group's facts. The password is never part of the draft. FMSWIN-0393 stage 15-A3a.</summary>
Friend NotInheritable Class ExchangeRemoteAdminSettings
    Friend Property BaselineEnabled As Boolean
    Friend Property BaselineAllowed As String = ""
    Friend Property BaselineLifetimeMinutes As Integer = 15       ' 1 .. 1440

    Friend Sub TakeBaseline(report As ExchangeProcess.InspectReport)
        If report Is Nothing OrElse Not report.Answered Then Return
        BaselineEnabled = report.AdminOn
        BaselineAllowed = If(report.AdminAllowedAddresses IsNot Nothing, String.Join(", ", report.AdminAllowedAddresses), "")
        BaselineLifetimeMinutes = If(report.AdminSessionLifetimeMinutes >= 1 AndAlso report.AdminSessionLifetimeMinutes <= 1440,
                                     report.AdminSessionLifetimeMinutes, 15)
    End Sub

    Friend Shared Function PasswordIsSet(report As ExchangeProcess.InspectReport) As Boolean
        Return report IsNot Nothing AndAlso report.Answered AndAlso report.AdminPasswordSet
    End Function

    Friend Shared Async Function SetPasswordAsync(password As SecureString, ct As CancellationToken) As Task(Of ServerActionResult)
        Dim secret As String = ExchangeAccountOps.ToPlain(password)
        Try
            Dim res As ExchangeProcess.AdminActionResult = Await Task.Run(Function() ExchangeProcess.AdminPasswd(False, secret), ct)
            Return OutcomeResult(res.Outcome)
        Finally
            secret = Nothing
        End Try
    End Function

    ''' <summary>Generates the 20-character password, writes it, and returns it for hand-over once.</summary>
    Friend Shared Async Function GeneratePasswordAsync(ct As CancellationToken) As Task(Of AccountOpResult)
        Dim res As ExchangeProcess.AdminActionResult = Await Task.Run(Function() ExchangeProcess.AdminPasswd(True, Nothing), ct)
        Dim gen As SecureString = If(res.Outcome = ExchangeProcess.ConfigOutcome.Saved AndAlso Not String.IsNullOrEmpty(res.GeneratedPassword),
                                     ExchangeAccountOps.ToSecure(res.GeneratedPassword),
                                     Nothing)
        Return New AccountOpResult(OutcomeResult(res.Outcome), gen)
    End Function

    Friend Async Function ApplyAsync(enabled As Boolean, allowed As String, lifetimeMinutes As Integer,
                                     ct As CancellationToken) As Task(Of ServerActionResult)
        Dim trimmedAllowed As String = If(allowed, "").Trim()
        Dim clampedLifetime As Integer = Math.Max(1, Math.Min(1440, lifetimeMinutes))
        Dim outcome As ExchangeProcess.ConfigOutcome
        If enabled <> BaselineEnabled Then
            If Not enabled Then
                outcome = Await Task.Run(Function() ExchangeProcess.AdminOff(), ct)
                If outcome = ExchangeProcess.ConfigOutcome.Saved Then BaselineEnabled = False
            Else
                Dim res As ExchangeProcess.AdminActionResult = Await Task.Run(Function() ExchangeProcess.AdminOn(False, Nothing, trimmedAllowed, clampedLifetime), ct)
                outcome = res.Outcome
                If outcome = ExchangeProcess.ConfigOutcome.Saved Then
                    BaselineEnabled = True
                    BaselineAllowed = trimmedAllowed
                    BaselineLifetimeMinutes = clampedLifetime
                End If
                Return OutcomeResult(outcome)
            End If
            If outcome <> ExchangeProcess.ConfigOutcome.Saved Then Return OutcomeResult(outcome)
        End If
        If Not String.Equals(trimmedAllowed, BaselineAllowed, StringComparison.Ordinal) OrElse clampedLifetime <> BaselineLifetimeMinutes Then
            outcome = Await Task.Run(Function() ExchangeProcess.AdminSet(trimmedAllowed, clampedLifetime), ct)
            If outcome = ExchangeProcess.ConfigOutcome.Saved Then
                BaselineAllowed = trimmedAllowed
                BaselineLifetimeMinutes = clampedLifetime
            End If
            Return OutcomeResult(outcome)
        End If
        Return OutcomeResult(ExchangeProcess.ConfigOutcome.Saved)
    End Function

    Friend Shared Function BrowserUrl(report As ExchangeProcess.InspectReport) As String
        If report Is Nothing OrElse Not report.Answered OrElse Not report.AdminOn OrElse String.IsNullOrEmpty(report.WebDir) Then Return ""
        Return ExchangeProcess.BrowserAdminUrl(report)
    End Function

    Friend Shared Function BrowserOffReason(report As ExchangeProcess.InspectReport) As String
        If report Is Nothing OrElse Not report.Answered OrElse Not report.AdminOn Then
            Return Localization.T("Веб-администрирование выключено.")
        End If
        If String.IsNullOrEmpty(report.WebDir) Then
            Return Localization.T("Сервер не отдаёт веб-клиент (папка веб-клиента не настроена).")
        End If
        Return ""
    End Function

    Friend Shared Function Fingerprint(report As ExchangeProcess.InspectReport) As String
        If report Is Nothing OrElse String.IsNullOrEmpty(report.Fingerprint) Then Return ""
        Return ExchangeProcess.FormatFingerprintHex(report.Fingerprint)
    End Function

    Private Shared Function OutcomeResult(outcome As ExchangeProcess.ConfigOutcome) As ServerActionResult
        If outcome = ExchangeProcess.ConfigOutcome.Saved Then
            Return New ServerActionResult(Localization.T("Настройки сохранены. Применяются при следующем запуске сервера."), True)
        End If
        Return New ServerActionResult(Localization.T("Серверу не удалось это сделать. Подробности - в журнале сервера."), False)
    End Function
End Class
