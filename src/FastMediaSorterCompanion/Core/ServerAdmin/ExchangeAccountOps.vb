Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Net
Imports System.Security
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>Result of an add or reset: the outcome line, and the generated password to hand over once (Nothing when
''' the person typed it). FMSWIN-0393 stage 15-A3a.</summary>
Friend NotInheritable Class AccountOpResult
    Friend Sub New(result As ServerActionResult, Optional generated As SecureString = Nothing, Optional kept As Boolean = False)
        Me.Result = result
        Me.Generated = generated
        Me.Kept = kept
    End Sub
    Friend ReadOnly Property Result As ServerActionResult
    Friend ReadOnly Property Generated As SecureString
    Friend ReadOnly Property Kept As Boolean
End Class

''' <summary>The account and device operations of Share_Settings_Form.ExchangeAdmin.vb without their dialogs. FMSWIN-0393 stage 15-A3a.</summary>
Friend NotInheritable Class ExchangeAccountOps
    Private Sub New()
    End Sub

    Friend Shared Async Function AddAsync(login As String, kind As String, password As SecureString,
                                          ct As CancellationToken,
                                          Optional settings As ExchangeSettings = Nothing,
                                          Optional enrollThisPc As Boolean = True) As Task(Of AccountOpResult)
        Dim generated As Boolean = (password Is Nothing)
        Dim secret As String = If(generated, ExchangePasswordPolicy.Generate(), ToPlain(password))
        Dim generatedCopy As SecureString = Nothing
        Try
            Dim reply As ExchangeAdminReply = Await ExchangeAdmin.AddAccountAsync(login, secret, ct)
            If Not reply.Ok Then
                Return New AccountOpResult(New ServerActionResult(ExchangeAdminText.Failure(reply.Code), False))
            End If
            Dim keepOn As Boolean = settings IsNot Nothing AndAlso settings.KeepAccountPasswords
            Dim kept As Boolean = keepOn AndAlso ExchangeAccountPasswordStore.CreateDefault().Save(login, secret)
            Dim keepFailed As Boolean = keepOn AndAlso Not kept
            Dim thisPc As (Text As String, Ok As Boolean) = If(enrollThisPc, Await EnrollThisPcAsFirstDeviceAsync(login, secret, ct), ("", True))
            Dim text As String = ExchangeAdminText.AccountAdded(login) &
                                 If(keepFailed, " " & ExchangeAdminText.KeepFailed(), "") &
                                 If(thisPc.Text.Length > 0, " " & thisPc.Text, "")
            If generated Then generatedCopy = ToSecure(secret)
            Return New AccountOpResult(New ServerActionResult(text, Not keepFailed AndAlso thisPc.Ok), generatedCopy, kept)
        Finally
            secret = Nothing
        End Try
    End Function

    Friend Shared Async Function ResetPasswordAsync(login As String, password As SecureString, signOutEverywhere As Boolean,
                                                    ct As CancellationToken,
                                                    Optional settings As ExchangeSettings = Nothing,
                                                    Optional enrollThisPc As Boolean = True) As Task(Of AccountOpResult)
        Dim generated As Boolean = (password Is Nothing)
        Dim secret As String = If(generated, ExchangePasswordPolicy.Generate(), ToPlain(password))
        Dim generatedCopy As SecureString = Nothing
        Try
            Dim reply As ExchangeAdminReply = Await ExchangeAdmin.ResetPasswordAsync(login, secret, signOutEverywhere, ct)
            If Not reply.Ok Then
                Return New AccountOpResult(New ServerActionResult(ExchangeAdminText.Failure(reply.Code), False))
            End If
            Dim keepOn As Boolean = settings IsNot Nothing AndAlso settings.KeepAccountPasswords
            Dim kept As Boolean = keepOn AndAlso ExchangeAccountPasswordStore.CreateDefault().Save(login, secret)
            Dim keepFailed As Boolean = keepOn AndAlso Not kept
            Dim thisPc As (Text As String, Ok As Boolean) = If(enrollThisPc, Await EnrollThisPcAsFirstDeviceAsync(login, secret, ct), ("", True))
            Dim text As String = ExchangeAdminText.PasswordReset(login, signOutEverywhere) &
                                 If(keepFailed, " " & ExchangeAdminText.KeepFailed(), "") &
                                 If(thisPc.Text.Length > 0, " " & thisPc.Text, "")
            If generated Then generatedCopy = ToSecure(secret)
            Return New AccountOpResult(New ServerActionResult(text, Not keepFailed AndAlso thisPc.Ok), generatedCopy, kept)
        Finally
            secret = Nothing
        End Try
    End Function

    Friend Shared Async Function SetLimitsAsync(login As String, limits As ExchangeAccountLimits, ct As CancellationToken) As Task(Of ServerActionResult)
        Dim reply As ExchangeAdminReply = Await ExchangeAdmin.SetAccountLimitsAsync(login, limits, ct)
        Return New ServerActionResult(If(reply.Ok, Localization.TF("Лимиты аккаунта {0} сохранены.", login), ExchangeAdminText.Failure(reply.Code)), reply.Ok)
    End Function

    Friend Shared Async Function RemoveAsync(login As String, ct As CancellationToken) As Task(Of ServerActionResult)
        Dim reply As ExchangeAdminReply = Await ExchangeAdmin.RemoveAccountAsync(login, ct)
        If reply.Ok AndAlso Not ExchangeAccountPasswordStore.CreateDefault().Remove(login) Then
            AppFileLogger.WriteLine("Exchange admin: the kept password of a removed account could not be removed")
        End If
        Return New ServerActionResult(If(reply.Ok, ExchangeAdminText.AccountRemoved(login), ExchangeAdminText.Failure(reply.Code)), reply.Ok)
    End Function

    Friend Shared Async Function RevokeDeviceAsync(login As String, deviceId As String, ct As CancellationToken,
                                                   Optional deviceName As String = "") As Task(Of ServerActionResult)
        Dim shown As String = If(String.IsNullOrEmpty(deviceName), deviceId, deviceName)
        Dim reply As ExchangeAdminReply = Await ExchangeAdmin.RevokeDeviceAsync(login, deviceId, ct)
        Return New ServerActionResult(If(reply.Ok, ExchangeAdminText.DeviceRevoked(shown), ExchangeAdminText.Failure(reply.Code)), reply.Ok)
    End Function

    Friend Shared Async Function UnpublishResourceAsync(login As String, resourceId As String, ct As CancellationToken,
                                                        Optional resourceName As String = "") As Task(Of ServerActionResult)
        Dim shown As String = If(String.IsNullOrEmpty(resourceName), resourceId, resourceName)
        Dim reply As ExchangeAdminReply = Await ExchangeAdmin.UnpublishResourceAsync(login, resourceId, ct)
        Return New ServerActionResult(If(reply.Ok, Localization.TF("Ресурс «{0}» снят с публикации.", shown), ExchangeAdminText.Failure(reply.Code)), reply.Ok)
    End Function

    Friend Shared Async Function StopBroadcastAsync(login As String, broadcastId As String, ct As CancellationToken) As Task(Of ServerActionResult)
        Dim reply As ExchangeAdminReply = Await ExchangeAdmin.EndBroadcastAsync(login, broadcastId, ct)
        Return New ServerActionResult(If(reply.Ok, Localization.TF("Трансляция «{0}» остановлена.", broadcastId), ExchangeAdminText.Failure(reply.Code)), reply.Ok)
    End Function

    Friend Shared Async Function ClearClipboardAsync(login As String, ct As CancellationToken) As Task(Of ServerActionResult)
        Dim reply As ExchangeAdminReply = Await ExchangeAdmin.EraseClipboardAsync(login, ct)
        Return New ServerActionResult(If(reply.Ok, Localization.TF("Буфер обмена учётной записи «{0}» очищен.", login), ExchangeAdminText.Failure(reply.Code)), reply.Ok)
    End Function

    ''' <summary>The kept password, for hand-over only; Nothing when none is kept.</summary>
    Friend Shared Function KeptPassword(login As String) As SecureString
        If String.IsNullOrEmpty(login) Then Return Nothing
        Dim kept As String = ""
        If Not ExchangeAccountPasswordStore.CreateDefault().TryLoad(login, kept) Then Return Nothing
        Try
            Return ToSecure(kept)
        Finally
            kept = Nothing
        End Try
    End Function

    Friend Shared Function HasKeptPassword(login As String) As Boolean
        If String.IsNullOrEmpty(login) Then Return False
        Dim kept As String = ""
        Dim found As Boolean = ExchangeAccountPasswordStore.CreateDefault().TryLoad(login, kept)
        kept = Nothing
        Return found
    End Function

    ''' <summary>The keeping switch and, when it goes off, the wipe of every kept password.</summary>
    Friend Shared Sub SetKeepPasswords(value As Boolean, settings As ExchangeSettings)
        If Not value Then ExchangeAccountPasswordStore.CreateDefault().Clear()
        If settings IsNot Nothing Then
            settings.KeepAccountPasswords = value
            Try
                settings.Save()
            Catch ex As Exception
                AppFileLogger.LogException("Exchange: save keep-passwords", ex)
            End Try
        End If
    End Sub

    Friend Shared Function ToSecure(text As String) As SecureString
        Dim s As New SecureString()
        If text IsNot Nothing Then
            For Each ch As Char In text
                s.AppendChar(ch)
            Next
        End If
        s.MakeReadOnly()
        Return s
    End Function

    Friend Shared Function ToPlain(secure As SecureString) As String
        If secure Is Nothing Then Return ""
        Return New NetworkCredential(String.Empty, secure).Password
    End Function

    Private Shared Async Function EnrollThisPcAsFirstDeviceAsync(login As String, secret As String, ct As CancellationToken) As Task(Of (Text As String, Ok As Boolean))
        Try
            If Not ExchangeFeatures.IsEnabled() Then Return ("", True)
            If ExchangeDeviceHost.ProductionPorts().Accounts.IsConfigured() Then Return ("", True)
            Dim result As ExchangeWizardResult = Await ExchangeServerWizard.EnrollThisPcAsync(login, secret, New ExchangeWizardPorts(), Nothing, ct)
            Return (ExchangeAdminText.ThisPcEnrolment(result), result.Outcome = ExchangeWizardOutcome.Done OrElse result.Outcome = ExchangeWizardOutcome.DoneNoAgent)
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is OperationCanceledException
            AppFileLogger.LogException("Exchange: enrolling this PC as the first device", ex)
            Return ("", True)
        End Try
    End Function
End Class
