Option Strict On

Imports System.Linq
Imports Sza.UiKit.Model
Imports Xunit

''' <summary>FMSWIN-0884: incoming cast prompt dialog shape, plain-language wording, inline always-accept option, and outcome mapping.</summary>
Public Class LiveCastDialogsTests

    <Fact>
    Public Sub IncomingQuestion_Names_Device_And_Broadcast_With_Inline_Always_Option_And_Safe_Default()
        Dim q As QuestionDialog = Global.fmsl.LiveCastDialogs.IncomingQuestion("Pixel 9", "Kitchen")

        Assert.Equal(Global.fmsl.LiveCastDialogs.DialogId, q.Id)
        Assert.Equal(Tone.Info, q.Severity)
        Assert.Contains("Pixel 9", q.Message)
        Assert.Contains("Kitchen", q.Message)
        Assert.NotNull(q.Option)
        Assert.False(q.Option.InitialChecked)
        Assert.False(String.IsNullOrWhiteSpace(q.Option.Caption))

        Assert.Equal(2, q.Answers.Length)
        Dim decline As DialogAnswer = q.Answers.Single(Function(a) a.Id = Global.fmsl.LiveCastDialogs.DeclineAnswerId)
        Dim accept As DialogAnswer = q.Answers.Single(Function(a) a.Id = Global.fmsl.LiveCastDialogs.AcceptAnswerId)
        Assert.Equal(AnswerRole.Cancel, decline.Role)
        Assert.True(decline.IsDefault)
        Assert.Equal(AnswerRole.Affirmative, accept.Role)
        Assert.False(accept.IsDefault)
    End Sub

    <Fact>
    Public Sub FormatBody_Handles_Missing_Sender_Or_Title_Gracefully()
        Dim both As String = Global.fmsl.LiveCastDialogs.FormatBody("Pixel 9", "Kitchen")
        Assert.Contains("Pixel 9", both)
        Assert.Contains("Kitchen", both)

        Dim senderOnly As String = Global.fmsl.LiveCastDialogs.FormatBody("Pixel 9", "")
        Assert.Contains("Pixel 9", senderOnly)
        Assert.DoesNotContain("«»", senderOnly)

        Dim titleOnly As String = Global.fmsl.LiveCastDialogs.FormatBody("", "Kitchen")
        Assert.Contains("Kitchen", titleOnly)

        Dim neither As String = Global.fmsl.LiveCastDialogs.FormatBody("", "")
        Assert.False(String.IsNullOrWhiteSpace(neither))
    End Sub

    <Fact>
    Public Sub EvaluateOutcome_Reports_Timeout_And_Never_Accepts_On_Null_Outcome()
        Dim timedOut = Global.fmsl.LiveCastDialogs.EvaluateOutcome(Nothing, timedOut:=True)
        Assert.False(timedOut.Accepted)
        Assert.False(timedOut.AlwaysAccept)
        Assert.True(timedOut.TimedOut)

        Dim cancelled = Global.fmsl.LiveCastDialogs.EvaluateOutcome(Nothing, timedOut:=False)
        Assert.False(cancelled.Accepted)
        Assert.False(cancelled.AlwaysAccept)
        Assert.False(cancelled.TimedOut)
    End Sub

    <Fact>
    Public Sub IncomingQuestion_Is_Registered_In_ViewerUiCatalog_Scenes()
        Dim scenes = Global.fmsl.ViewerUiCatalog.Scenes()
        Dim scene = scenes.Single(Function(s) s.Id = Global.fmsl.LiveCastDialogs.DialogId)
        Assert.Equal(Global.fmsl.LiveCastDialogs.DialogId, scene.Build.Invoke("default").Id)
    End Sub

End Class
