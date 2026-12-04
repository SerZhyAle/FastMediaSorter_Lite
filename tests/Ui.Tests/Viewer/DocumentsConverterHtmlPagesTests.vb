Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports fmsl
Imports Sza.UiKit.Model
Imports Ui.Tests.Fixtures
Imports Xunit

' FMSWIN-0477 (21-C3): pages `documents-converter` and `documents-html` of the window `settings`.
<Collection("UiSerial")>
<Trait("Kind", "UiKit")>
Public NotInheritable Class DocumentsConverterHtmlPagesTests

    <Fact>
    Public Sub DocumentsConverter_Has_Eighteen_Rows_Collapsed_Ocr_Path_Validation_And_Clear()
        Dim fixture As New ViewerFixture()
        fixture.SettingsHost.ClearDocumentResultsResult = (3, 1)
        Dim node As PageNode = DocumentsConverterPage.Node(fixture.Context())
        Assert.Equal("documents-converter", node.Id)
        Assert.Equal("settings.documents-converter", node.HelpId)

        Dim page As SettingsPage = CType(node.Content.Invoke(), SettingsPage)
        Assert.Equal(New String() {"converter.run", "converter.ocr", "converter.pages"},
                     page.Groups.Select(Function(g) g.Id).ToArray())
        Assert.Equal(18, page.Groups.Sum(Function(g) g.Rows.Length))
        Assert.True(page.Groups(0).InitiallyOpen)
        Assert.False(page.Groups(1).InitiallyOpen)
        Assert.False(page.Groups(2).InitiallyOpen)

        Dim loc = DirectCast(page.Groups(0).Rows.First(Function(r) r.Id = "doc_converter_location"), PathSetting)
        Assert.Null(loc.Validate.Invoke(String.Empty))
        Assert.Null(loc.Validate.Invoke("C:\Tools\doc-html-translate.exe"))
        Assert.Equal(Localization.T("Нужен полный путь к doc-html-translate.exe."), loc.Validate.Invoke("C:\Tools\other.exe"))
        Assert.Equal(Localization.T("Нужен полный путь к doc-html-translate.exe."), loc.Validate.Invoke("doc-html-translate.exe"))

        Dim clearCmd As KitCommand = DirectCast(page.Groups(2).Rows.First(Function(r) r.Id = "doc_converter_clear"), ActionSetting).Commands.Single()
        Assert.Equal(CommandRank.Destructive, clearCmd.Rank)
        Dim q As QuestionDialog = clearCmd.Confirm.Invoke(New CommandContext(Nothing, Nothing, Nothing))
        Assert.Equal(AnswerRole.Cancel, q.Answers.First(Function(a) a.IsDefault).Role)

        Dim session As New StubSession()
        clearCmd.Run.Invoke(New CommandContext(Nothing, Nothing, session)).GetAwaiter().GetResult()
        Assert.Contains("ClearDocumentResultsAsync", fixture.SettingsHost.Calls)
        Assert.Single(session.Notifications)
        Assert.Equal(Tone.Warning, session.Notifications(0).Tone)
    End Sub

    <Fact>
    Public Sub DocumentsHtml_Has_TwentyFour_Rows_Four_Groups_Conditions_And_Actions()
        Dim fixture As New ViewerFixture()
        fixture.Preferences.HtmlViewerEnabled = False
        Dim node As PageNode = DocumentsHtmlPage.Node(fixture.Context())
        Assert.Equal("documents-html", node.Id)
        Assert.Equal("settings.documents-html", node.HelpId)

        Dim page As SettingsPage = CType(node.Content.Invoke(), SettingsPage)
        Assert.Equal(New String() {"html.basic", "html.appearance", "html.navigation", "html.storage"},
                     page.Groups.Select(Function(g) g.Id).ToArray())
        Assert.Equal(24, page.Groups.Sum(Function(g) g.Rows.Length))
        Assert.True(page.Groups(0).InitiallyOpen)
        Assert.False(page.Groups(1).InitiallyOpen)
        Assert.False(page.Groups(2).InitiallyOpen)
        Assert.False(page.Groups(3).InitiallyOpen)

        Dim online = page.Groups(2).Rows.First(Function(r) r.Id = "html_online_enabled")
        Assert.False(online.EnabledWhen.Invoke())
        Assert.Equal(Localization.T("Включите просмотр HTML-страниц."), online.DisabledReason.Invoke())
        fixture.Preferences.HtmlViewerEnabled = True
        Assert.True(online.EnabledWhen.Invoke())

        Dim repairCmd As KitCommand = DirectCast(page.Groups(0).Rows.First(Function(r) r.Id = "html_runtime_repair"), ActionSetting).Commands.Single()
        Dim opened As String = Nothing
        Dim savedOpen = DocumentsHtmlPage.OpenLink
        Try
            DocumentsHtmlPage.OpenLink = Function(url)
                                             opened = url
                                             Return Nothing
                                         End Function
            repairCmd.Run.Invoke(New CommandContext(Nothing, Nothing, New StubSession())).GetAwaiter().GetResult()
            Assert.Equal(DocumentsHtmlPage.HtmlRepairAddress, opened)
        Finally
            DocumentsHtmlPage.OpenLink = savedOpen
        End Try

        Dim clearHistoryCmd As KitCommand = DirectCast(page.Groups(3).Rows.First(Function(r) r.Id = "html_clear_history"), ActionSetting).Commands.Single()
        Assert.Equal(CommandRank.Destructive, clearHistoryCmd.Rank)
        Assert.NotNull(clearHistoryCmd.Confirm)

        Dim clearRuntimeCmd As KitCommand = DirectCast(page.Groups(3).Rows.First(Function(r) r.Id = "html_clear_runtime"), ActionSetting).Commands.Single()
        Assert.Equal(CommandRank.Destructive, clearRuntimeCmd.Rank)
        Assert.Null(clearRuntimeCmd.Confirm)

        Dim resetAppCmd As KitCommand = DirectCast(page.Groups(1).Rows.First(Function(r) r.Id = "html_reset_appearance"), ActionSetting).Commands.Single()
        Assert.NotNull(resetAppCmd.Confirm)
        Assert.Equal(AnswerRole.Cancel, resetAppCmd.Confirm.Invoke(New CommandContext(Nothing, Nothing, Nothing)).Answers.First(Function(a) a.IsDefault).Role)
    End Sub

    Private NotInheritable Class StubSession
        Implements IPageSession

        Friend Notifications As New List(Of (Text As String, Tone As Tone))()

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
            Notifications.Add((text, tone))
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
