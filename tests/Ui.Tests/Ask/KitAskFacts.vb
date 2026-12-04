Option Strict On

Imports System.Threading
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
Public NotInheritable Class KitAskFacts

    <Fact>
    Public Sub K4_AllAskSpecs_Convert_Cleanly_With_Valid_AnswerRules_And_Indices()
        Dim specs As New List(Of Global.fmsl.AskSpec)(Global.fmsl.AskSpecs.All())
        specs.Add(Global.fmsl.AskSpecs.TextOpenBinary("data.bin"))

        For Each spec As Global.fmsl.AskSpec In specs
            Dim q As QuestionDialog = Global.fmsl.KitAskConvert.ToQuestion(spec)
            Assert.Equal(spec.Buttons.Count, q.Answers.Length)
            Assert.Empty(AnswerRules.Problems(q.Answers))

            Dim expectedDefault As Integer = If(spec.DefaultIndex >= 0 AndAlso spec.DefaultIndex < spec.Buttons.Count AndAlso
                                                Not spec.Buttons(spec.DefaultIndex).Destructive,
                                                spec.DefaultIndex,
                                                AnswerRules.DefaultIndex(q.Answers))
            Assert.Equal(expectedDefault, AnswerRules.DefaultIndex(q.Answers))

            If spec.Buttons.Count = 1 Then
                Assert.True(spec.CancelIndex = -1 OrElse spec.CancelIndex = 0)
            Else
                Assert.Equal(spec.CancelIndex, AnswerRules.CancelIndex(q.Answers))
            End If

            If spec.Buttons.Count > 1 Then
                Dim secondOutcome As New DialogOutcome("a1", AnswerRole.Cancel, False, Nothing, Nothing)
                Assert.Equal(1, Global.fmsl.KitAskConvert.IndexOf(spec, secondOutcome))
            End If
            Assert.Equal(Global.fmsl.AskRules.ClosingAnswer(spec), Global.fmsl.KitAskConvert.IndexOf(spec, Nothing))
        Next
    End Sub

    <Fact>
    Public Sub K4_ToneOf_Maps_All_Five_Icons()
        Assert.Equal(Tone.Neutral, Global.fmsl.KitAskConvert.ToneOf(Global.fmsl.AskIcon.None))
        Assert.Equal(Tone.Neutral, Global.fmsl.KitAskConvert.ToneOf(Global.fmsl.AskIcon.Question))
        Assert.Equal(Tone.Info, Global.fmsl.KitAskConvert.ToneOf(Global.fmsl.AskIcon.Info))
        Assert.Equal(Tone.Warning, Global.fmsl.KitAskConvert.ToneOf(Global.fmsl.AskIcon.Warning))
        Assert.Equal(Tone.Danger, Global.fmsl.KitAskConvert.ToneOf(Global.fmsl.AskIcon.Error))
    End Sub

    <Fact>
    Public Sub K4_ToEditor_And_ToSecret_Preserve_Validation_And_Hide_Secret_From_Outcome()
        Dim promptSpec As New Global.fmsl.PromptSpec(
            "Rename", "Enter name:", "photo", "Rename",
            Function(t) If(String.IsNullOrWhiteSpace(t), "Name required.", ""))
        Dim editor As EditorDialog = Global.fmsl.KitAskConvert.ToEditor(promptSpec)
        Assert.Single(editor.Groups)
        Assert.Single(editor.Groups(0).Rows)
        Dim textRow = Assert.IsType(Of TextSetting)(editor.Groups(0).Rows(0))
        Assert.Equal("Name required.", textRow.Validate.Invoke(""))
        Assert.Null(textRow.Validate.Invoke("ok.jpg"))

        Dim captured As String = Nothing
        Dim secretSpec As New Global.fmsl.PromptSpec(
            "Password", "Enter password:", "", "OK",
            Function(t) If(t = "s3cr3t", "", "Wrong")) With {.IsPassword = True}
        Dim secret As SecretDialog = Global.fmsl.KitAskConvert.ToSecret(secretSpec, Sub(s) captured = s)
        Assert.Equal("Wrong", secret.Check.Invoke("bad", CancellationToken.None).GetAwaiter().GetResult())
        Assert.Null(captured)
        Assert.Null(secret.Check.Invoke("s3cr3t", CancellationToken.None).GetAwaiter().GetResult())
        Assert.Equal("s3cr3t", captured)
    End Sub

    <Fact>
    Public Sub K4_SceneList_CoversAll()
        Dim scenes = Global.fmsl.AskScenes.All()
        Assert.Equal(50, scenes.Length)
        Dim ids As New HashSet(Of String)(StringComparer.Ordinal)
        Dim questionCount As Integer = 0
        For Each sc As DialogScene In scenes
            Assert.True(ids.Add(sc.Id), "Duplicate scene id: " & sc.Id)
            Dim built = sc.Build.Invoke("default")
            Assert.NotNull(built)
            If TypeOf built Is QuestionDialog Then questionCount += 1
        Next
        Assert.Equal(Global.fmsl.AskSpecs.All().Count + 1, questionCount)

        Dim mgrScenes = Global.FastMediaSorterCompanion.ManagerAskScenes.All()
        Assert.Equal(3, mgrScenes.Length)
        For Each sc As DialogScene In mgrScenes
            Dim built = sc.Build.Invoke("default")
            Assert.IsType(Of QuestionDialog)(built)
        Next
    End Sub

End Class
