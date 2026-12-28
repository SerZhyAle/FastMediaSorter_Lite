Imports System.Threading.Tasks
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Namespace Lists
    Friend NotInheritable Class CommandRunner
        Private ReadOnly _session As IPageSession
        Private ReadOnly _host As IKitHost
        Private ReadOnly _pending As New HashSet(Of String)(StringComparer.Ordinal)
        Private ReadOnly _busy As New HashSet(Of String)(StringComparer.Ordinal)
        Private ReadOnly _ask As Func(Of QuestionDialog, Task(Of DialogOutcome))

        ''' <param name="ask">How a confirming command asks when there is no page session: a menu that
        ''' belongs to no page.</param>
        Friend Sub New(session As IPageSession, host As IKitHost,
                       Optional ask As Func(Of QuestionDialog, Task(Of DialogOutcome)) = Nothing)
            _session = session
            _host = host
            _ask = ask
        End Sub

        Friend ReadOnly Property Host As IKitHost
            Get
                Return _host
            End Get
        End Property

        Friend Event StateChanged As EventHandler

        Friend Function IsBusy(command As KitCommand) As Boolean
            Return _busy.Contains(command.Id)
        End Function

        Friend Function IsEnabled(command As KitCommand, context As CommandContext) As Boolean
            Dim reason As String = Nothing
            Return Evaluate(command, context, reason)
        End Function

        Friend Function ReasonOf(command As KitCommand, context As CommandContext) As String
            Dim reason As String = Nothing
            Evaluate(command, context, reason)
            Return If(reason, "")
        End Function

        Friend Function Evaluate(command As KitCommand, context As CommandContext, ByRef reason As String) As Boolean
            reason = Nothing
            If _pending.Contains(command.Id) Then Return False

            Try
                Dim available = command.Availability?.Invoke()
                If available IsNot Nothing AndAlso available.State <> PartState.Ready Then
                    reason = available.Reason
                    Return False
                End If
                If (command.NeedsSelection AndAlso context.SelectedKeys.Count = 0) OrElse
                    (command.SingleSelection AndAlso context.SelectedKeys.Count > 1) OrElse
                    Not If(command.CanRun?.Invoke(context), True) Then
                    reason = command.DisabledReason?.Invoke(context)
                    Return False
                End If
                Return command.Run IsNot Nothing OrElse command.Submenu IsNot Nothing
            Catch ex As Exception
                reason = KitErrorReporting.ReportCommandFailure(_host, $"Command {command.Id} availability", command.Id, ex, Nothing)
                Return False
            End Try
        End Function

        Friend Async Function RunAsync(command As KitCommand, context As CommandContext) As Task
            If command Is Nothing OrElse command.Run Is Nothing OrElse Not ModelWalk.CommandIsVisible(command) OrElse Not IsEnabled(command, context) OrElse Not _pending.Add(command.Id) Then Return
            Dim session = If(context.Session, _session)
            Try
                If Not Await ConfirmAsync(command, context, session, _ask) Then Return
                If command.Visible IsNot Nothing AndAlso Not ModelWalk.CommandIsVisible(command) Then Return

                If session IsNot Nothing Then session.Cancel.ThrowIfCancellationRequested()
                _busy.Add(command.Id)
                RaiseEvent StateChanged(Me, EventArgs.Empty)
                Await command.Run.Invoke(context)
            Catch ex As OperationCanceledException
                Return
            Catch ex As Exception
                Dim failureMessage As String = KitErrorReporting.ReportCommandFailure(_host, $"Command {command.Id}", command.Id, ex, "")
                If session IsNot Nothing Then session.Notify(failureMessage, Tone.Danger)
            Finally
                _pending.Remove(command.Id)
                If _busy.Remove(command.Id) Then RaiseEvent StateChanged(Me, EventArgs.Empty)
            End Try
        End Function

        Friend Shared Async Function ConfirmAsync(command As KitCommand, context As CommandContext, session As IPageSession,
                                                  Optional ask As Func(Of QuestionDialog, Task(Of DialogOutcome)) = Nothing) As Task(Of Boolean)
            Dim question As QuestionDialog = command.Confirm?.Invoke(context)
            If question Is Nothing Then Return True
            Dim outcome As DialogOutcome
            If session IsNot Nothing Then
                outcome = Await session.ShowAsync(question)
            ElseIf ask IsNot Nothing Then
                outcome = Await ask(question)
            Else
                Throw New InvalidOperationException("A confirming command needs a page session.")
            End If
            Return outcome IsNot Nothing AndAlso outcome.IsAffirmative
        End Function
    End Class
End Namespace
