#If Not NETFRAMEWORK Then
Option Strict On

Imports System.IO
Imports System.Text.RegularExpressions
Imports System.Windows.Forms
Imports fmsl
Imports Xunit

Public NotInheritable Class ViewerBoxAnswerSetsTests

    <Fact>
    Public Sub Ok_and_retry_are_routed_and_abort_is_not()
        Assert.True(ViewerBoxAnswerSets.IsRouted(MessageBoxButtons.OK))
        Assert.True(ViewerBoxAnswerSets.IsRouted(MessageBoxButtons.RetryCancel))
        Assert.True(ViewerBoxAnswerSets.IsRouted(MessageBoxButtons.YesNo))
        Assert.True(ViewerBoxAnswerSets.IsRouted(MessageBoxButtons.OKCancel))
        Assert.True(ViewerBoxAnswerSets.IsRouted(MessageBoxButtons.YesNoCancel))
        Assert.False(ViewerBoxAnswerSets.IsRouted(MessageBoxButtons.AbortRetryIgnore))
    End Sub

    <Theory>
    <InlineData("AS-OK", MessageBoxButtons.OK, DialogResult.OK)>
    <InlineData("AS-RETRY", MessageBoxButtons.RetryCancel, DialogResult.Retry)>
    <InlineData("AS-DELETE", MessageBoxButtons.YesNo, DialogResult.Yes)>
    <InlineData("AS-CONTINUE-SAFE", MessageBoxButtons.YesNo, DialogResult.Yes)>
    <InlineData("AS-CONTINUE", MessageBoxButtons.YesNo, DialogResult.Yes)>
    <InlineData("AS-OPEN", MessageBoxButtons.OKCancel, DialogResult.OK)>
    <InlineData("AS-YESNO", MessageBoxButtons.YesNo, DialogResult.Yes)>
    <InlineData("AS-OK-CANCEL", MessageBoxButtons.OKCancel, DialogResult.OK)>
    Public Sub Every_answer_set_pairs_with_its_stock_set(setId As String, buttons As MessageBoxButtons, firstResult As DialogResult)
        Dim spec = ViewerBoxAnswerSets.SpecForSet(setId, "q.test", "Question?", "Title", buttons, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1)
        Assert.Empty(AskRules.Problems(spec))
        Assert.Equal("q.test", spec.Id)
        Assert.Equal(firstResult, ViewerBoxAnswerSets.AnswerOf(buttons, 0))
    End Sub

    <Fact>
    Public Sub A_wrong_pairing_throws()
        Dim okDelete = ViewerBoxAnswerSets.SpecForSet("AS-DELETE", "q.del", "Delete?", "Title", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2)
        Assert.Equal(2, okDelete.Buttons.Count)
        Assert.Throws(Of ArgumentException)(
            Function() ViewerBoxAnswerSets.SpecForSet("AS-OK", "q.bad", "Body", "Title", MessageBoxButtons.YesNo, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1))
        Assert.Throws(Of ArgumentException)(
            Function() ViewerBoxAnswerSets.SpecForSet("AS-UNKNOWN", "q.bad", "Body", "Title", MessageBoxButtons.OK, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1))
    End Sub

    <Fact>
    Public Sub A_destructive_set_answer_is_not_the_default()
        Dim spec = ViewerBoxAnswerSets.SpecForSet("AS-DELETE", "q.del", "Delete?", "Title", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1)
        Assert.True(AskRules.DefaultIsSafe(spec))
        Assert.Equal(1, spec.DefaultIndex)
    End Sub

    <Fact>
    Public Sub Escape_of_a_single_ok_presses_ok()
        Dim spec = ViewerBoxAnswerSets.SpecForSet("AS-OK", "q.ok", "Done.", "Title", MessageBoxButtons.OK, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1)
        Assert.Equal(0, spec.CancelIndex)
        Assert.Equal(0, AskRules.ClosingAnswer(spec))
        Assert.Equal(DialogResult.OK, ViewerBoxAnswerSets.AnswerOf(MessageBoxButtons.OK, AskRules.ClosingAnswer(spec)))
    End Sub

    <Fact>
    Public Sub Every_plain_ViewerBox_overload_is_routed()
        Dim dir As New DirectoryInfo(AppContext.BaseDirectory)
        Dim text As String = Nothing
        While dir IsNot Nothing
            Dim candidate As String = Path.Combine(dir.FullName, "src", "ViewerBox.vb")
            If File.Exists(candidate) Then
                text = File.ReadAllText(candidate)
                Exit While
            End If
            dir = dir.Parent
        End While
        Assert.NotNull(text)
        Dim count As Integer = Regex.Matches(text, "Ask\([^\r\n]*MessageBoxButtons\.OK,\s*MessageBoxIcon\.None,\s*MessageBoxDefaultButton\.Button1\)").Count
        Assert.Equal(4, count)
    End Sub

End Class
#End If
