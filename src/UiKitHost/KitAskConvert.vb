#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Threading.Tasks
Imports Fms.UiKit.Model

''' <summary>Today's question model as kit frames. Pure: no window, no host.</summary>
Friend NotInheritable Class KitAskConvert
    Private Sub New()
    End Sub

    Friend Const AnswerPrefix As String = "a"
    Friend Const PromptRowId As String = "value"

    Friend Shared Function ToQuestion(spec As AskSpec, Optional id As String = "ask") As QuestionDialog
        Dim answers(spec.Buttons.Count - 1) As DialogAnswer
        Dim affirmativeGiven As Boolean = False
        For i = 0 To spec.Buttons.Count - 1
            Dim button = spec.Buttons(i)
            Dim role As AnswerRole
            If button.Destructive Then
                role = AnswerRole.Destructive
            ElseIf button.IsOther Then
                role = AnswerRole.Other
            ElseIf i = spec.CancelIndex Then
                role = AnswerRole.Cancel
            ElseIf Not affirmativeGiven Then
                role = AnswerRole.Affirmative
                affirmativeGiven = True
            Else
                role = AnswerRole.Negative
            End If
            answers(i) = New DialogAnswer(AnswerPrefix & i.ToString(), button.Caption, role) With {
                .Glyph = If(role = AnswerRole.Other AndAlso Not String.IsNullOrEmpty(button.GlyphId), button.GlyphId, Nothing),
                .IsDefault = (i = spec.DefaultIndex AndAlso Not button.Destructive)}
        Next
        Dim resolvedId As String = If(String.IsNullOrEmpty(spec.Id), id, spec.Id)
        Dim q As New QuestionDialog(resolvedId, spec.Title, spec.Body) With {
            .Severity = ToneOf(spec.Icon),
            .Answers = answers}
        If spec.Items IsNot Nothing Then
            q.Detail = If(String.IsNullOrEmpty(spec.LeadDetail), Nothing, spec.LeadDetail)
            Dim items = spec.Items
            q.Details = Function() items
        Else
            q.Detail = If(String.IsNullOrEmpty(spec.Detail), Nothing, spec.Detail)
        End If
        Return q
    End Function

    Friend Shared Function ToneOf(icon As AskIcon) As Tone
        Select Case icon
            Case AskIcon.Info : Return Tone.Info
            Case AskIcon.Warning : Return Tone.Warning
            Case AskIcon.Error : Return Tone.Danger
            Case Else : Return Tone.Neutral
        End Select
    End Function

    ''' <summary>The index today's callers expect: the pressed button, or the closing answer of the old rules.</summary>
    Friend Shared Function IndexOf(spec As AskSpec, outcome As DialogOutcome) As Integer
        Dim index As Integer
        If outcome IsNot Nothing AndAlso outcome.AnswerId IsNot Nothing AndAlso
           outcome.AnswerId.StartsWith(AnswerPrefix, StringComparison.Ordinal) AndAlso
           Integer.TryParse(outcome.AnswerId.Substring(AnswerPrefix.Length), index) AndAlso
           index >= 0 AndAlso index < spec.Buttons.Count Then
            Return index
        End If
        Return AskRules.ClosingAnswer(spec)
    End Function

    Friend Shared Function ToEditor(spec As PromptSpec, Optional id As String = "ask-prompt") As EditorDialog
        Dim resolvedId As String = If(String.IsNullOrEmpty(spec.Id), id, spec.Id)
        Dim row As New TextSetting(PromptRowId, spec.Body) With {
            .Read = Function() spec.InitialText,
            .Description = If(String.IsNullOrEmpty(spec.Hint), Nothing, spec.Hint),
            .Validate = Function(text) If(spec.Validator Is Nothing, Nothing, NothingIfEmpty(spec.Validator(text)))}
        Return New EditorDialog(
            resolvedId, spec.Title,
            {New SettingGroup("prompt", "") With {.Collapsible = False, .Rows = {row}}},
            Function(values, cancel) Task.FromResult(DraftResult.Applied)) With {
            .SaveCaption = If(String.IsNullOrEmpty(spec.OkCaption), Nothing, spec.OkCaption),
            .InitialFocus = PromptRowId,
            .SelectAllOnFocus = spec.SelectAll,
            .Draft = New DraftValues()}
    End Function

    ''' <summary>accepted receives the text the check let through; the outcome never carries it.</summary>
    Friend Shared Function ToSecret(spec As PromptSpec, accepted As Action(Of String),
                                    Optional id As String = "ask-secret") As SecretDialog
        Return New SecretDialog(
            id, spec.Title, spec.Body,
            Function(text, cancel)
                Dim problem = If(spec.Validator Is Nothing, Nothing, NothingIfEmpty(spec.Validator(text)))
                If problem Is Nothing Then accepted(text)
                Return Task.FromResult(problem)
            End Function) With {
            .Hint = If(String.IsNullOrEmpty(spec.Hint), Nothing, spec.Hint)}
    End Function

    Private Shared Function NothingIfEmpty(text As String) As String
        Return If(String.IsNullOrEmpty(text), Nothing, text)
    End Function
End Class
#End If
