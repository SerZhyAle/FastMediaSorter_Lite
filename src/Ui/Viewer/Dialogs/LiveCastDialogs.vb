#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Threading
Imports System.Windows.Forms
Imports Sza.UiKit.Model

''' <summary>Outcome of the incoming live-cast prompt (FMSWIN-0884).</summary>
Friend Structure LiveCastPromptOutcome
    Friend ReadOnly Accepted As Boolean
    Friend ReadOnly AlwaysAccept As Boolean
    Friend ReadOnly TimedOut As Boolean

    Friend Sub New(accepted As Boolean, alwaysAccept As Boolean, timedOut As Boolean)
        Me.Accepted = accepted
        Me.AlwaysAccept = alwaysAccept
        Me.TimedOut = timedOut
    End Sub
End Structure

''' <summary>Incoming live-broadcast cast prompt (q.live-cast-offer, FMSWIN-0884): names the asking device and
''' offered broadcast in plain words, offers an inline "always accept" option, and auto-dismisses when the
''' 60-second cast timeout expires.</summary>
Friend NotInheritable Class LiveCastDialogs

    Friend Const DialogId As String = "q.live-cast-offer"
    Friend Const AcceptAnswerId As String = "accept"
    Friend Const DeclineAnswerId As String = "decline"

    Private Sub New()
    End Sub

    Friend Shared Function FormatBody(senderName As String, broadcastTitle As String) As String
        Dim who As String = If(senderName, String.Empty).Trim()
        Dim title As String = If(broadcastTitle, String.Empty).Trim()
        If who.Length > 0 AndAlso title.Length > 0 Then
            Return Localization.TF("{0} предлагает воспроизвести трансляцию «{1}» на этом экране.",
                                   Localization.LtrValue(who), Localization.LtrValue(title))
        End If
        If who.Length > 0 Then
            Return Localization.TF("{0} предлагает воспроизвести трансляцию на этом экране.",
                                   Localization.LtrValue(who))
        End If
        If title.Length > 0 Then
            Return Localization.TF("Другое ваше устройство предлагает воспроизвести трансляцию «{0}» на этом экране.",
                                   Localization.LtrValue(title))
        End If
        Return Localization.T("Принять входящую трансляцию?")
    End Function

    Friend Shared Function IncomingQuestion(senderName As String, broadcastTitle As String) As QuestionDialog
        Return New QuestionDialog(DialogId,
                                  Localization.T("Входящая трансляция"),
                                  FormatBody(senderName, broadcastTitle)) With {
            .Width = DialogWidth.Medium,
            .Severity = Tone.Info,
            .Option = New DialogOption(Localization.T("Всегда принимать входящие трансляции")),
            .Answers = {
                New DialogAnswer(DeclineAnswerId, Localization.T("Отклонить"), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer(AcceptAnswerId, Localization.T("Воспроизвести"), AnswerRole.Affirmative)}}
    End Function

    Friend Shared Function EvaluateOutcome(outcome As DialogOutcome, timedOut As Boolean) As LiveCastPromptOutcome
        Dim accepted As Boolean = outcome IsNot Nothing AndAlso
            String.Equals(outcome.AnswerId, AcceptAnswerId, StringComparison.Ordinal)
        If accepted Then
            Return New LiveCastPromptOutcome(accepted:=True, alwaysAccept:=outcome.OptionChecked, timedOut:=False)
        End If
        Return New LiveCastPromptOutcome(accepted:=False, alwaysAccept:=False, timedOut:=timedOut)
    End Function

    Friend Shared Function AskIncoming(owner As IWin32Window, senderName As String, broadcastTitle As String,
                                       timeoutMs As Integer, Optional ct As CancellationToken = Nothing) As LiveCastPromptOutcome
        Dim effectiveTimeout As Integer = ExchangeCastOffer.ResolveTimeoutMs(If(timeoutMs > 0, CType(timeoutMs, Integer?), Nothing))
        Dim timedOut As Boolean = False
        Dim outcome As DialogOutcome = KitDialogHost.ShowWithTimeout(
            owner, IncomingQuestion(senderName, broadcastTitle), effectiveTimeout, timedOut, ct, bringToForeground:=True)
        Return EvaluateOutcome(outcome, timedOut)
    End Function

End Class
#End If
