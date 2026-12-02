#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Windows.Forms

''' <summary>Viewer-only routing and named answer sets (FMSWIN-0478, slice 22-C): extends ViewerBoxMapping with
''' OK and RetryCancel and maps structure/v-dialogs.md 1.3 set ids to AskSpec without altering Share Manager's
''' ViewerBoxMapping.</summary>
Friend NotInheritable Class ViewerBoxAnswerSets

    Private Sub New()
    End Sub

    ''' <summary>Every viewer MessageBoxButtons set except AbortRetryIgnore (unused in src/) routes to the
    ''' product-owned question frame on the mainline.</summary>
    Friend Shared Function IsRouted(buttons As MessageBoxButtons) As Boolean
        Return ViewerBoxMapping.IsQuestion(buttons) OrElse
               buttons = MessageBoxButtons.OK OrElse
               buttons = MessageBoxButtons.RetryCancel
    End Function

    ''' <summary>Answers in spec order, matching the count and order of SpecForSet.</summary>
    Friend Shared Function AnswersOf(buttons As MessageBoxButtons) As DialogResult()
        Select Case buttons
            Case MessageBoxButtons.OK : Return New DialogResult() {DialogResult.OK}
            Case MessageBoxButtons.RetryCancel : Return New DialogResult() {DialogResult.Retry, DialogResult.Cancel}
            Case Else : Return ViewerBoxMapping.AnswersOf(buttons)
        End Select
    End Function

    ''' <summary>Maps a pressed answer index back to the DialogResult the caller tests; out-of-range yields the
    ''' last (cancel / single OK) answer.</summary>
    Friend Shared Function AnswerOf(buttons As MessageBoxButtons, index As Integer) As DialogResult
        Dim answers As DialogResult() = AnswersOf(buttons)
        If answers.Length = 0 Then Return DialogResult.None
        If index < 0 OrElse index >= answers.Length Then Return answers(answers.Length - 1)
        Return answers(index)
    End Function

    ''' <summary>Default spec for a stock ViewerBox.Show call.</summary>
    Friend Shared Function StockSpecFor(text As String, caption As String, buttons As MessageBoxButtons,
                                        icon As MessageBoxIcon, defaultButton As MessageBoxDefaultButton) As AskSpec
        If buttons = MessageBoxButtons.OK Then
            Return SpecForSet("AS-OK", Nothing, text, caption, buttons, icon, defaultButton)
        End If
        If buttons = MessageBoxButtons.RetryCancel Then
            Return SpecForSet("AS-RETRY", Nothing, text, caption, buttons, icon, defaultButton)
        End If
        Return ViewerBoxMapping.SpecFor(text, caption, buttons, icon, defaultButton)
    End Function

    ''' <summary>The named answer sets of structure/v-dialogs.md 1.3. Same count and order as AnswersOf(buttons),
    ''' so AnswerOf maps the pressed index back to the DialogResult the caller tests.</summary>
    Friend Shared Function SpecForSet(setId As String, questionId As String, text As String, caption As String,
                                      buttons As MessageBoxButtons, icon As MessageBoxIcon,
                                      defaultButton As MessageBoxDefaultButton) As AskSpec
        Dim cancel As New AskButton(Localization.T("Отмена"), role:=ButtonGlyphRole.Dismissing, glyphId:="action.cancel")
        Dim answers As AskButton()
        Dim defaultIndex As Integer
        Select Case setId
            Case "AS-OK"
                answers = {New AskButton(Localization.T("ОК"), role:=ButtonGlyphRole.Affirmative)}
                defaultIndex = 0
            Case "AS-RETRY"
                answers = {New AskButton(Localization.T("Повторить"), role:=ButtonGlyphRole.Affirmative, glyphId:="action.refresh"), cancel}
                defaultIndex = 0
            Case "AS-DELETE"
                answers = {New AskButton(Localization.T("Удалить"), destructive:=True, glyphId:="action.delete"), cancel}
                defaultIndex = 1
            Case "AS-CONTINUE-SAFE"
                answers = {New AskButton(Localization.T("Продолжить"), role:=ButtonGlyphRole.Affirmative), cancel}
                defaultIndex = 1
            Case "AS-CONTINUE"
                answers = {New AskButton(Localization.T("Продолжить"), role:=ButtonGlyphRole.Affirmative), cancel}
                defaultIndex = 0
            Case "AS-OPEN"
                answers = {New AskButton(Localization.T("Открыть"), role:=ButtonGlyphRole.Affirmative, glyphId:="nav.open-external"), cancel}
                defaultIndex = 0
            Case "AS-YESNO"
                answers = {New AskButton(Localization.T("Да"), role:=ButtonGlyphRole.Affirmative),
                           New AskButton(Localization.T("Нет"), role:=ButtonGlyphRole.Dismissing)}
                defaultIndex = ViewerBoxMapping.DefaultIndexOf(buttons, defaultButton)
            Case "AS-OK-CANCEL"
                answers = {New AskButton(Localization.T("ОК"), role:=ButtonGlyphRole.Affirmative), cancel}
                defaultIndex = 0
            Case Else
                Throw New ArgumentException("Unknown answer set: " & setId, NameOf(setId))
        End Select
        If answers.Length <> AnswersOf(buttons).Length Then
            Throw New ArgumentException(setId & " does not pair with " & buttons.ToString(), NameOf(buttons))
        End If
        Dim title As String = If(String.IsNullOrEmpty(caption), ProductNames.Full, caption)
        ' The last answer is the one Escape and the close box give: «Отмена» / «Нет», or the single «ОК».
        Return New AskSpec(title, text, ViewerBoxMapping.IconOf(icon), answers, defaultIndex, answers.Length - 1) With {.Id = questionId}
    End Function

End Class
#End If
