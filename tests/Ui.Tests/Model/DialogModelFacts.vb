Imports Fms.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
Public NotInheritable Class DialogModelFacts
    <Theory>
    <InlineData(AnswerRole.Affirmative, True)>
    <InlineData(AnswerRole.Apply, True)>
    <InlineData(AnswerRole.Destructive, True)>
    <InlineData(AnswerRole.Cancel, False)>
    <InlineData(AnswerRole.Negative, False)>
    <InlineData(AnswerRole.Other, False)>
    Public Sub OutcomeClassifiesAnswerRole(role As AnswerRole, affirmative As Boolean)
        Assert.Equal(affirmative, New DialogOutcome("answer", role, False, Nothing, Nothing).IsAffirmative)
    End Sub

    <Fact>
    Public Sub JobResultsKeepTheirKindAndPayload()
        Dim done As JobResult = JobResult.Done("Finished")
        Dim failed As JobResult = JobResult.Failed("Failed")

        Assert.Equal(JobResultKind.Done, done.Kind)
        Assert.Equal("Finished", done.Text)
        Assert.Null(done.Report)
        Assert.Equal(JobResultKind.Failed, failed.Kind)
        Assert.Equal("Failed", failed.Text)
        Assert.True(failed.CanRetry)
        Assert.Equal(JobResultKind.Cancelled, JobResult.Cancelled.Kind)
        Assert.Same(JobResult.Cancelled, JobResult.Cancelled)
    End Sub

    <Fact>
    Public Sub DescriptorDefaultsKeepOptionalArraysUnset()
        Dim editor As New EditorDialog("editor", "Editor", Nothing, Nothing)
        Dim progress As New ProgressDialog("progress", "Progress", Nothing)
        Dim notice As New NoticeSpec("notice", NoticeKind.Toast, Function() "Done")

        Assert.Equal(GroupFlow.Auto, editor.Flow)
        Assert.Null(editor.Groups)
        Assert.Null(editor.Answers)
        Assert.True(progress.CanCancel)
        Assert.Null(progress.Stages)
        Assert.Equal(TimeSpan.Zero, notice.Timeout)
    End Sub
End Class
