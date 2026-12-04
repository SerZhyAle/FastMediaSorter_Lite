Option Strict On

Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports fmsl
Imports Sza.UiKit.Model
Imports Ui.Tests.Fixtures
Imports Xunit

' FMSWIN-0477 (21-C1): pages `documents` and `documents-pdf` of the window `settings`.
<Trait("Kind", "UiKit")>
Public NotInheritable Class DocumentsPagesTests

    <Fact>
    Public Sub Documents_Section_Has_General_And_Five_Format_Pages_In_Order_And_Nine_Basic_Rows()
        Dim fixture As New ViewerFixture()
        Dim ctx As ViewerPageContext = fixture.Context()
        Dim node As PageNode = DocumentsPage.Node(ctx)
        Assert.Equal("documents", node.Id)
        Assert.Equal(Localization.T("Общие"), node.Caption)
        Assert.Equal("settings.documents", node.HelpId)
        Assert.True(node.Children Is Nothing OrElse node.Children.Length = 0)
        Assert.Contains(Localization.T("Документы"), node.Keywords)

        Dim docSection As NavSection = SettingsWindow.Spec(ctx).Tree.Invoke().Sections.First(Function(s) s.Id = "sec-documents")
        Assert.Equal(New String() {"documents", "documents-pdf", "documents-epub", "documents-text", "documents-html", "documents-converter"},
                     docSection.Entries.Select(Function(c) c.Id).ToArray())

        Dim page As SettingsPage = CType(node.Content.Invoke(), SettingsPage)
        Assert.Single(page.Groups)
        Assert.Equal("basic", page.Groups(0).Id)
        Assert.False(page.Groups(0).Collapsible)
        Assert.Equal(New String() {
            "doc_RememberDocumentPosition",
            "doc_RememberDocumentAppearance",
            "doc_DocumentBoundaryNavigation",
            "doc_DocumentTtsEnabled",
            "doc_DocumentTtsVoice",
            "doc_DocumentTtsRate",
            "doc_DocumentMemoryCacheMb",
            "doc_clear_history",
            "doc_keys_note"},
            page.Groups(0).Rows.Select(Function(r) r.Id).ToArray())
    End Sub

    <Fact>
    Public Sub Documents_TtsVoice_Disabled_When_Tts_Off_And_Cache_Write_Applies_Once()
        Dim fixture As New ViewerFixture()
        fixture.Preferences.DocumentTtsEnabled = False
        Dim page As SettingsPage = CType(DocumentsPage.Node(fixture.Context()).Content.Invoke(), SettingsPage)
        Dim rows = page.Groups(0).Rows

        Dim voice = DirectCast(rows.First(Function(r) r.Id = "doc_DocumentTtsVoice"), ChoiceSetting)
        Dim rate = DirectCast(rows.First(Function(r) r.Id = "doc_DocumentTtsRate"), DecimalSetting)
        Assert.False(voice.EnabledWhen.Invoke())
        Assert.False(rate.EnabledWhen.Invoke())
        Assert.Equal(Localization.T("Включите чтение вслух."), voice.DisabledReason.Invoke())

        fixture.Preferences.DocumentTtsEnabled = True
        Assert.True(voice.EnabledWhen.Invoke())
        Assert.True(rate.EnabledWhen.Invoke())

        Dim cache = DirectCast(rows.First(Function(r) r.Id = "doc_DocumentMemoryCacheMb"), NumberSetting)
        cache.Write.Invoke(300)
        Assert.Equal(300, fixture.Preferences.DocumentMemoryCacheMb)
        Assert.Equal(1, fixture.AppliedCount)

        Dim clearRow = DirectCast(rows.First(Function(r) r.Id = "doc_clear_history"), ActionSetting)
        Dim clearCmd As KitCommand = clearRow.Commands.Single()
        Assert.Equal(CommandRank.Destructive, clearCmd.Rank)
        Dim q As QuestionDialog = clearCmd.Confirm.Invoke(New CommandContext(Nothing, Nothing, Nothing))
        Assert.Equal(AnswerRole.Cancel, q.Answers.First(Function(a) a.IsDefault).Role)

        fixture.Preferences.DocumentPageHistory = "[{""Path"":""C:\\a.pdf""}]"
        clearCmd.Run.Invoke(New CommandContext(Nothing, Nothing, New StubSession())).GetAwaiter().GetResult()
        Assert.Equal("[]", fixture.Preferences.DocumentPageHistory)
        Assert.Equal(2, fixture.AppliedCount)
    End Sub

    <Fact>
    Public Sub DocumentsPdf_Has_Three_Groups_Sixteen_Rows_Conditions_And_Reset()
        Dim fixture As New ViewerFixture()
        Dim node As PageNode = DocumentsPdfPage.Node(fixture.Context())
        Assert.Equal("documents-pdf", node.Id)
        Assert.Equal("settings.documents-pdf", node.HelpId)

        Dim page As SettingsPage = CType(node.Content.Invoke(), SettingsPage)
        Assert.Equal(New String() {"pdf.reading", "pdf.panels", "pdf.quality"}, page.Groups.Select(Function(g) g.Id).ToArray())
        Assert.Equal(7, page.Groups(0).Rows.Length)
        Assert.Equal(5, page.Groups(1).Rows.Length)
        Assert.Equal(4, page.Groups(2).Rows.Length)
        Assert.True(page.Groups(0).InitiallyOpen)
        Assert.True(page.Groups(1).InitiallyOpen)
        Assert.False(page.Groups(2).InitiallyOpen)

        Dim summary As String = page.Groups(2).Summary.Invoke()
        Assert.Equal(3, summary.Split(New String() {" · "}, StringSplitOptions.None).Length)

        Dim firstAlone = page.Groups(0).Rows.First(Function(r) r.Id = "doc_PdfFirstPageAlone")
        Dim spreadDir = page.Groups(0).Rows.First(Function(r) r.Id = "doc_PdfSpreadDirection")
        Dim zoomPct = page.Groups(0).Rows.First(Function(r) r.Id = "doc_PdfZoomPercent")
        Assert.False(firstAlone.EnabledWhen.Invoke())
        Assert.False(spreadDir.EnabledWhen.Invoke())
        Assert.False(zoomPct.EnabledWhen.Invoke())

        fixture.Preferences.PdfLayout = "spread"
        fixture.Preferences.PdfZoom = "manual"
        Assert.True(firstAlone.EnabledWhen.Invoke())
        Assert.True(spreadDir.EnabledWhen.Invoke())
        Assert.True(zoomPct.EnabledWhen.Invoke())

        fixture.Preferences.FullPdfReader = True
        fixture.Preferences.PdfZoomPercent = 175
        Dim resetRow = DirectCast(page.Groups(2).Rows.First(Function(r) r.Id = "doc_reset_pdf"), ActionSetting)
        Dim resetCmd As KitCommand = resetRow.Commands.Single()
        Dim q As QuestionDialog = resetCmd.Confirm.Invoke(New CommandContext(Nothing, Nothing, Nothing))
        Assert.Equal(AnswerRole.Cancel, q.Answers.First(Function(a) a.IsDefault).Role)

        Dim session As New StubSession()
        resetCmd.Run.Invoke(New CommandContext(Nothing, Nothing, session)).GetAwaiter().GetResult()
        Assert.True(fixture.Preferences.FullPdfReader)
        Assert.Equal(100, fixture.Preferences.PdfZoomPercent)
        Assert.Equal(1, fixture.AppliedCount)
        Assert.Equal(1, session.RefreshCount)
    End Sub

    Private NotInheritable Class StubSession
        Implements IPageSession

        Friend RefreshCount As Integer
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
            RefreshCount += 1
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
