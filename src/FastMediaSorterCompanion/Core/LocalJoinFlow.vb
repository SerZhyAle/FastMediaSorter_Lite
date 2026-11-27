Option Strict On

Imports System.Threading

''' <summary>The quick join to the local exchange server (structure/sm-account.md 10.1), without a control.
''' Used by Share_Settings_Form.PerformLocalJoinAsync until 13-K and by the page of 13-E3.
'''
''' Moved out of Share_Settings_Form.ExchangeAdmin (ticket FMSWIN-0402, part 13-A2): the body of PerformLocalJoinAsync, with the
''' status label, the trigger button and the account picker replaced by sinks. The order of the steps is the old order: busy and the
''' progress line, the list of local accounts (a picker only when more than one exists and none was named), the join, then the line of
''' the outcome and the refresh. Sinks may be called from a worker thread (the awaits do not return to the caller's context, as
''' before); a caller that owns a window marshals inside its sinks. No secret is held or logged here.
''' A plain class: no System.Windows.Forms and no System.Windows type.</summary>
Friend NotInheritable Class LocalJoinFlow
    Private Sub New()
    End Sub

    ''' <summary>The colour class of the line the flow says: the form maps it to its palette.</summary>
    Friend Enum LineTone
        Progress = 0
        Success = 1
        Failure = 2
    End Enum

    ''' <param name="preferredLogin">The account to join as; empty or Nothing = the only local account, or the one the picker returns.</param>
    ''' <param name="say">The status line (an empty string clears it).</param>
    ''' <param name="busy">True while the flow runs; False at the end, whatever happened.</param>
    ''' <param name="pickAccount">Asks which of the local logins to join as; Nothing = cancelled.</param>
    ''' <param name="tone">Called just before <paramref name="say"/> with the colour class of the line (not for the clearing of a cancelled pick).</param>
    ''' <param name="joinedOrFailedRefresh">Called once after the outcome line, when the join was attempted and ended with an outcome (the page
    ''' refreshes its state); not called after a cancelled pick or an exception.</param>
    Friend Shared Async Function RunAsync(preferredLogin As String,
                                          say As Action(Of String),
                                          busy As Action(Of Boolean),
                                          pickAccount As Func(Of IReadOnlyList(Of String), Task(Of String)),
                                          Optional tone As Action(Of LineTone) = Nothing,
                                          Optional joinedOrFailedRefresh As Action = Nothing) As Task
        busy(True)
        If tone IsNot Nothing Then tone(LineTone.Progress)
        say(Localization.T("Подключение.."))

        Try
            Dim ports As New ExchangeLocalJoinPorts()
            Dim explicitLogin As String = If(Not String.IsNullOrEmpty(preferredLogin), preferredLogin.Trim(), Nothing)

            If String.IsNullOrEmpty(explicitLogin) Then
                Dim listed As ExchangeAdminReply = Await ports.ListAccountsAsync(CancellationToken.None).ConfigureAwait(False)
                If listed.Ok AndAlso listed.Route = ExchangeAdminRoute.Pipe Then
                    Dim accountList As List(Of ExchangeAdminAccount) = ExchangeAdminParser.Accounts(listed.DataJson)
                    If accountList.Count > 1 Then
                        Dim logins As List(Of String) = accountList.Select(Function(a) a.Login).ToList()
                        Dim chosenLogin As String = Await pickAccount(logins).ConfigureAwait(False)

                        If String.IsNullOrEmpty(chosenLogin) Then
                            say("")
                            Return
                        End If
                        explicitLogin = chosenLogin
                    End If
                End If
            End If

            Dim outcome As ExchangeLocalJoinOutcome = Await ExchangeLocalJoin.JoinLocalAsync(ports, explicitLogin, CancellationToken.None).ConfigureAwait(False)
            Dim outcomeText As String = ExchangeJoinText.LocalJoinOutcomeText(outcome)
            Dim isSuccess As Boolean = (outcome = ExchangeLocalJoinOutcome.Joined OrElse outcome = ExchangeLocalJoinOutcome.AlreadyJoined)

            If tone IsNot Nothing Then tone(If(isSuccess, LineTone.Success, LineTone.Failure))
            say(outcomeText)
            If joinedOrFailedRefresh IsNot Nothing Then joinedOrFailedRefresh()
        Catch ex As Exception
            AppFileLogger.LogException("Exchange local join", ex)
            If tone IsNot Nothing Then tone(LineTone.Failure)
            say(Localization.T("Не удалось подключиться к локальному серверу."))
        Finally
            busy(False)
        End Try
    End Function

End Class
