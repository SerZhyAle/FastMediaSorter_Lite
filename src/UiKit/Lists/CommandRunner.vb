Imports System.Threading.Tasks
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Namespace Lists
    Friend NotInheritable Class CommandRunner
        Private ReadOnly _session As IPageSession
        Private ReadOnly _host As IKitHost
        Private ReadOnly _pending As New HashSet(Of String)(StringComparer.Ordinal)
        Private ReadOnly _busy As New HashSet(Of String)(StringComparer.Ordinal)

        Friend Sub New(session As IPageSession, host As IKitHost)
            _session = session
            _host = host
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
                Return command.Run IsNot Nothing
            Catch ex As Exception
                Diagnostics.Trace.TraceError("Command {0} availability: {1}: {2}", command.Id, ex.GetType().Name, ex.Message)
                reason = _host?.Strings?.CommandFailed
                Return False
            End Try
        End Function

        Friend Async Function RunAsync(command As KitCommand, context As CommandContext) As Task
            If Not IsEnabled(command, context) OrElse Not _pending.Add(command.Id) Then Return
            Dim session = If(context.Session, _session)
            Try
                If Not Await ConfirmAsync(command, context, session) Then Return

                If session IsNot Nothing Then session.Cancel.ThrowIfCancellationRequested()
                _busy.Add(command.Id)
                RaiseEvent StateChanged(Me, EventArgs.Empty)
                Await command.Run.Invoke(context)
            Catch ex As OperationCanceledException
                Return
            Catch ex As Exception
                Diagnostics.Trace.TraceError("Command {0}: {1}: {2}", command.Id, ex.GetType().Name, ex.Message)
                If session IsNot Nothing Then session.Notify(If(_host?.Strings?.CommandFailed, ""), Tone.Danger)
            Finally
                _pending.Remove(command.Id)
                If _busy.Remove(command.Id) Then RaiseEvent StateChanged(Me, EventArgs.Empty)
            End Try
        End Function

        Friend Shared Async Function ConfirmAsync(command As KitCommand, context As CommandContext, session As IPageSession) As Task(Of Boolean)
            Dim question As QuestionDialog = command.Confirm?.Invoke(context)
            If question Is Nothing Then Return True
            If session Is Nothing Then Throw New InvalidOperationException("A confirming command needs a page session.")
            Dim outcome As DialogOutcome = Await session.ShowAsync(question)
            Return outcome IsNot Nothing AndAlso outcome.IsAffirmative
        End Function
    End Class
End Namespace
