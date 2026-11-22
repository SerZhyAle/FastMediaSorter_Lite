Option Strict On

Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks

Partial Friend NotInheritable Class ExchangeDeviceAgent

    Private ReadOnly _accountMutationGate As New SemaphoreSlim(1, 1)

    Friend Async Function DeleteAccountAsync(expected As ExchangeDeviceStatus, password As String,
                                            ct As CancellationToken) As Task(Of ExchangeAccountDeleteResult)
        If String.IsNullOrEmpty(password) OrElse ct.IsCancellationRequested OrElse Not _accountMutationGate.Wait(0) Then
            Return New ExchangeAccountDeleteResult(ExchangeAccountDeleteOutcome.Unconfirmed)
        End If
        Try
            Dim account As ExchangeAccount = _ports.Accounts.Load()
            Dim session As ExchangeControlSession
            SyncLock _gate
                session = _session
            End SyncLock
            Dim address As ExchangeServerAddress = Nothing
            If Not MatchesDeletionTarget(account, expected) OrElse Not account.TryGetAddress(address) OrElse
                session Is Nothing OrElse session.State <> ExchangeAgentState.Online OrElse
                session.ConnectionOptions.Credentials.DeviceId <> account.DeviceId OrElse
                Not String.Equals(session.ConnectionOptions.Server.ToString(), address.ToString(), StringComparison.OrdinalIgnoreCase) Then
                Return New ExchangeAccountDeleteResult(ExchangeAccountDeleteOutcome.Unconfirmed)
            End If

            Dim result As ExchangeAccountDeleteResult = Await session.DeleteAccountAsync(password, ct).ConfigureAwait(False)
            password = ""
            If result.Outcome <> ExchangeAccountDeleteOutcome.Deleted Then Return result
            If Not MatchesDeletionTarget(_ports.Accounts.Load(), expected) Then
                Return New ExchangeAccountDeleteResult(ExchangeAccountDeleteOutcome.CleanupIncomplete)
            End If

            Dim pinsRemoved As Boolean = _ports.ForgetAccountPins.Invoke(account)
            Dim localCleared As Boolean = Await ForgetLocalAccountAsync().ConfigureAwait(False)
            Return If(pinsRemoved AndAlso localCleared, result, New ExchangeAccountDeleteResult(ExchangeAccountDeleteOutcome.CleanupIncomplete))
        Finally
            _accountMutationGate.Release()
        End Try
    End Function

    Private Shared Function MatchesDeletionTarget(account As ExchangeAccount, expected As ExchangeDeviceStatus) As Boolean
        Return account IsNot Nothing AndAlso expected IsNot Nothing AndAlso expected.Configured AndAlso
            account.DeviceId = expected.DeviceId AndAlso account.Server = expected.Server AndAlso account.Login = expected.Login
    End Function

    Friend Shared Function ForgetAccountPins(account As ExchangeAccount) As Boolean
        Try
            Dim entry As ExchangeEntry = ExchangeEntryStore.CreateDefault().FindByIdentity(account.Server, account.Login)
            Return entry Is Nothing OrElse ResourceCommit.ForgetEntryPins(entry.Id, ResourceRegistry.Parse(ResourceRegistry.HiveRead("Resources")),
                                                                          New RegistryResourceSecretStore())
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is Security.SecurityException
            AppFileLogger.WriteLine("Exchange agent: could not clear the account's cached PINs (" & ex.GetType().Name & ")")
            Return False
        End Try
    End Function

End Class
