Option Strict On

Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports fmsl
Imports Fms.UiKit.Model
Imports Ui.Tests.Fixtures
Imports Xunit

' FMSWIN-0476 (21-D2): page `gestures` of the window `settings`.
<Trait("Kind", "UiKit")>
Public NotInheritable Class GesturesPageTests

    Private Shared Function BuildPage(fixture As ViewerFixture) As SettingsPage
        Return CType(GesturesPage.Node(fixture.Context()).Content.Invoke(), SettingsPage)
    End Function

    <Fact>
    Public Sub Page_Has_Two_Groups_Five_Options_And_Sixteen_Actions()
        Dim fixture As New ViewerFixture()
        fixture.Preferences.GesturesEnabled = False
        Dim node As PageNode = GesturesPage.Node(fixture.Context())
        Assert.Equal("gestures", node.Id)
        Assert.Equal("settings.gestures", node.HelpId)

        Dim page As SettingsPage = BuildPage(fixture)
        Assert.Equal(New String() {"gestures", "gesture-actions"}, page.Groups.Select(Function(g) g.Id).ToArray())
        Assert.Equal(5, page.Groups(0).Rows.Length)
        Assert.Equal(16, page.Groups(1).Rows.Length)

        For Each row As ChoiceSetting In page.Groups(1).Rows.Cast(Of ChoiceSetting)()
            Dim items = row.Choices.Invoke()
            Assert.Contains(items, Function(it) it.Id = GestureBindings.NoAction)
            Assert.False(row.EnabledWhen.Invoke())
        Next
    End Sub

    <Fact>
    Public Sub Picking_Action_Stores_Binding_And_Reset_Restores_Defaults()
        Dim fixture As New ViewerFixture()
        fixture.Preferences.GesturesEnabled = True
        Dim page As SettingsPage = BuildPage(fixture)
        Dim ud As ChoiceSetting = DirectCast(page.Groups(1).Rows.First(Function(r) r.Id = "gesture_UD"), ChoiceSetting)
        Assert.True(ud.EnabledWhen.Invoke())

        ud.Write.Invoke("ZoomFit")
        Assert.Equal("ZoomFit", GestureBindings.ActionOf(fixture.Preferences.GetGestureBindings(), "UD"))
        Assert.Equal("ZoomFit", ud.Read.Invoke())

        Dim reset As KitCommand = page.Groups(1).Commands.First(Function(c) c.Id = "gestures.reset")
        Assert.Equal(CommandRank.Destructive, reset.Rank)
        Dim q As QuestionDialog = reset.Confirm.Invoke(New CommandContext(Nothing, Nothing, Nothing))
        Assert.NotNull(q)
        Assert.Equal(AnswerRole.Cancel, q.Answers.First(Function(a) a.IsDefault).Role)

        reset.Run.Invoke(New CommandContext(Nothing, Nothing, New StubSession())).GetAwaiter().GetResult()
        Assert.Equal(GestureBindings.ActionOf(GestureBindings.Defaults(), "UD"), ud.Read.Invoke())
    End Sub

    Private NotInheritable Class StubSession
        Implements IPageSession

        Public ReadOnly Property OwnerHandle As IntPtr Implements IPageSession.OwnerHandle
            Get
                Return IntPtr.Zero
            End Get
        End Property

        Public ReadOnly Property Cancel As CancellationToken Implements IPageSession.Cancel
            Get
                Return CancellationToken.None
            End Get
        End Property

        Public Sub Navigate(pageId As String, Optional rowId As String = Nothing) Implements IPageSession.Navigate
        End Sub

        Public Sub OpenWindow(windowId As String, Optional pageId As String = Nothing) Implements IPageSession.OpenWindow
        End Sub

        Public Sub Notify(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.Notify
        End Sub

        Public Function RefreshAsync() As Task Implements IPageSession.RefreshAsync
            Return Task.CompletedTask
        End Function

        Public Function ShowAsync(dialog As DialogSpec) As Task(Of DialogOutcome) Implements IPageSession.ShowAsync
            Return Task.FromResult(Of DialogOutcome)(Nothing)
        End Function

        Public Function RunAsync(job As ProgressDialog) As Task(Of DialogOutcome) Implements IPageSession.RunAsync
            Return Task.FromResult(Of DialogOutcome)(Nothing)
        End Function

        Public Sub CloseWindow(Optional result As Object = Nothing) Implements IPageSession.CloseWindow
        End Sub

        Public Function RunInStatusAsync(caption As String, work As Func(Of IProgressSink, CancellationToken, Task)) As Task Implements IPageSession.RunInStatusAsync
            Return Task.CompletedTask
        End Function

        Public Sub SetTitleDetail(text As String) Implements IPageSession.SetTitleDetail
        End Sub

        Public Sub SetStatus(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.SetStatus
        End Sub
    End Class

End Class
