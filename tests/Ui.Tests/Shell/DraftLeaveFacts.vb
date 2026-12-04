Option Strict On

Imports System.Threading.Tasks
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Ui.Tests.ShellTests
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class DraftLeaveFacts

    <Fact>
    Public Sub PageChange_AsksOnce_AndOnlyApplyOrDiscardLeaveThePage()
        WithWindow("leave-page",
            Sub(w, host, stubs, asked, answer)
                ' No draft: no question.
                w.UserNavigate("folders", Nothing)
                Sta.PumpDispatcher()
                Assert.Equal("folders", w.CurrentPageId)
                Assert.Empty(asked)

                Dim folders = stubs("folders")
                folders.HasPendingDraft = True
                folders.ResolvesDraft = True

                ' Any other answer keeps the user, the draft and the rail row.
                answer.Value = "cancel"
                w.UserNavigate("overview", Nothing)
                Sta.PumpDispatcher()
                Assert.Equal("folders", w.CurrentPageId)
                Assert.Equal("folders", w.Rail.OpenPageId)
                Assert.Equal(DraftLeaveKind.PageChange, asked.Single().Kind)
                Assert.Equal("folders", asked.Single().Left.Id)
                Assert.Equal({"Folders"}, asked.Single().PageCaptions)
                Assert.Equal(0, folders.ApplyDraftCalls + folders.DiscardDraftCalls)

                ' A refused apply stays on the page.
                answer.Value = "apply"
                folders.ApplyResult = False
                w.UserNavigate("overview", Nothing)
                Sta.PumpDispatcher()
                Assert.Equal("folders", w.CurrentPageId)
                Assert.Equal(1, folders.ApplyDraftCalls)
                Assert.False(w.IsLeaving)

                folders.ApplyResult = True
                w.UserNavigate("overview", Nothing)
                Sta.PumpDispatcher()
                Assert.Equal("overview", w.CurrentPageId)
                Assert.Equal(2, folders.ApplyDraftCalls)

                ' Discard, asked through the page's own link.
                w.UserNavigate("folders", Nothing)
                folders.HasPendingDraft = True
                answer.Value = "discard"
                w.Session.Navigate("overview")
                Sta.PumpDispatcher()
                Assert.Equal("overview", w.CurrentPageId)
                Assert.Equal(1, folders.DiscardDraftCalls)
                Assert.Equal(4, asked.Count)
            End Sub)
    End Sub

    <Fact>
    Public Sub OutsideNavigation_AsksNothing_AndNoQuestionMeansNoStop()
        WithWindow("leave-outside",
            Sub(w, host, stubs, asked, answer)
                w.Navigate("folders")
                stubs("folders").HasPendingDraft = True
                w.Navigate("overview")
                Assert.Equal("overview", w.CurrentPageId)
                Assert.Empty(asked)

                w.Navigate("folders")
                w.Spec.DraftQuestion = Function(leave) CType(Nothing, QuestionDialog)
                w.UserNavigate("overview", Nothing)
                Assert.Equal("overview", w.CurrentPageId)
                Assert.Empty(asked)

                w.Navigate("folders")
                w.Spec.DraftQuestion = Function(leave) As QuestionDialog
                                           Throw New InvalidOperationException("boom")
                                       End Function
                w.UserNavigate("overview", Nothing)
                Sta.PumpDispatcher()
                Assert.Equal("folders", w.CurrentPageId)
                Assert.Equal(host.Strings.CommandFailed, DirectCast(w.Session, PageSession).Notice.Text)

                w.Spec.DraftQuestion = Nothing
                stubs("folders").HasPendingDraft = False
            End Sub)
    End Sub

    <Fact>
    Public Sub WhileTheQuestionIsOpen_CloseAndPageChangeWait()
        WithWindow("leave-busy",
            Sub(w, host, stubs, asked, answer)
                w.Navigate("folders")
                stubs("folders").HasPendingDraft = True
                stubs("folders").ResolvesDraft = True
                Dim pending As New TaskCompletionSource(Of DialogOutcome)()
                Dim questions As Integer = 0
                w.DraftAsker = Function(q)
                                   questions += 1
                                   Return pending.Task
                               End Function

                w.UserNavigate("overview", Nothing)
                Sta.PumpDispatcher()
                Assert.True(w.IsLeaving)
                w.Close()
                w.UserNavigate("overview", Nothing)
                Sta.PumpDispatcher()
                Assert.Contains(w, KitApp.OpenWindows)
                Assert.Equal("folders", w.CurrentPageId)
                Assert.Equal(1, questions)

                pending.SetResult(Outcome("discard"))
                Sta.PumpDispatcher()
                Assert.False(w.IsLeaving)
                Assert.Equal("overview", w.CurrentPageId)
            End Sub)
    End Sub

    <Theory>
    <InlineData("apply")>
    <InlineData("discard")>
    Public Sub Close_NamesEveryDraftPageInRailOrder_ThenCloses(chosen As String)
        WithWindow("leave-close-" & chosen,
            Sub(w, host, stubs, asked, answer)
                ' Visited in the reverse of the rail order.
                w.Navigate("folders")
                w.Navigate("overview")
                For Each st In stubs.Values
                    st.HasPendingDraft = True
                    st.ResolvesDraft = True
                Next

                answer.Value = "cancel"
                w.Close()
                Sta.PumpDispatcher()
                Assert.Contains(w, KitApp.OpenWindows)

                answer.Value = chosen
                w.Close()
                Sta.PumpDispatcher()

                Assert.Equal(DraftLeaveKind.Close, asked.Last().Kind)
                Assert.Equal({"overview", "folders"}, asked.Last().Pages.Select(Function(p) p.Id))
                Assert.Equal("overview", asked.Last().Left.Id)
                Assert.DoesNotContain(w, KitApp.OpenWindows)
                Dim expected As Integer = 1
                Assert.All(stubs.Values, Sub(st) Assert.Equal(expected, If(chosen = "apply", st.ApplyDraftCalls, st.DiscardDraftCalls)))
            End Sub)
    End Sub

    <Fact>
    Public Sub Close_RefusedApply_KeepsTheWindowOnTheRefusingPage()
        WithWindow("leave-refused",
            Sub(w, host, stubs, asked, answer)
                w.Navigate("folders")
                w.Navigate("overview")
                For Each st In stubs.Values
                    st.HasPendingDraft = True
                    st.ResolvesDraft = True
                Next
                stubs("folders").ApplyResult = False

                answer.Value = "apply"
                w.Close()
                Sta.PumpDispatcher()

                Assert.Contains(w, KitApp.OpenWindows)
                Assert.Equal("folders", w.CurrentPageId)
                Assert.False(stubs("overview").HasPendingDraft)
                Assert.True(stubs("folders").HasPendingDraft)
            End Sub)
    End Sub

    Private NotInheritable Class Answer
        Public Property Value As String = "cancel"
    End Class

    Private Shared Function Outcome(id As String) As DialogOutcome
        Return New DialogOutcome(id, AnswerRole.Other, False, Nothing, Nothing)
    End Function

    Private Shared Sub WithWindow(id As String,
                                  body As Action(Of KitWindow, ShellFixtureHost, Dictionary(Of String, StubPageBody),
                                                 List(Of DraftLeave), Answer))
        Sta.Run(
            Sub()
                KitApp.CloseAll()
                Dim host As New ShellFixtureHost()
                Dim stubs As New Dictionary(Of String, StubPageBody)(StringComparer.Ordinal)
                PageHost.RegisterBody(GetType(SettingsPage),
                                      Function(p, c, s, h)
                                          Dim st As New StubPageBody(p, c)
                                          stubs(p.Id) = st
                                          Return st
                                      End Function)
                Dim p1 As New PageNode("overview", "Overview", "app.info") With {.Content = Function() New SettingsPage()}
                Dim p2 As New PageNode("folders", "Folders", "content.folder") With {.Content = Function() New SettingsPage()}
                Dim tree As New NavTree With {.Sections = New NavSection() {New NavSection("s", "S") With {.Entries = New NavEntry() {p1, p2}}}}
                Dim asked As New List(Of DraftLeave)()
                Dim spec As New WindowSpec(id, Function() id, Function() tree) With {
                    .ContextKey = "Ctx_" & id,
                    .PlacementKey = "Pl_" & id,
                    .FirstPage = "overview",
                    .DraftQuestion = Function(leave)
                                         asked.Add(leave)
                                         Return New QuestionDialog("draft", "Draft", "Leave?")
                                     End Function
                }
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Dim w As KitWindow = KitApp.OpenWindow(spec, IntPtr.Zero)
                w.Left = -32000
                Dim answer As New Answer()
                w.DraftAsker = Function(q) Task.FromResult(Outcome(answer.Value))
                Try
                    body(w, host, stubs, asked, answer)
                Finally
                    KitApp.CloseAll()
                End Try
            End Sub)
    End Sub

End Class
