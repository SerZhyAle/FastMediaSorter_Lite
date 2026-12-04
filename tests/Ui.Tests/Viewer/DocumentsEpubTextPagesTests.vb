Option Strict On

Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports fmsl
Imports Sza.UiKit.Model
Imports Ui.Tests.Fixtures
Imports Xunit

' FMSWIN-0477 (21-C2): pages `documents-epub` and `documents-text` of the window `settings`.
<Collection("UiSerial")>
<Trait("Kind", "UiKit")>
Public NotInheritable Class DocumentsEpubTextPagesTests

    <Fact>
    Public Sub DocumentsEpub_Has_Sixteen_Rows_Keeps_ColumnWidth_55_And_Respects_HostAvailable()
        Dim fixture As New ViewerFixture()
        fixture.Preferences.EpubColumnWidth = 55
        Dim node As PageNode = DocumentsEpubPage.Node(fixture.Context())
        Assert.Equal("documents-epub", node.Id)
        Assert.Equal("settings.documents-epub", node.HelpId)

        Dim page As SettingsPage = CType(node.Content.Invoke(), SettingsPage)
        Assert.Equal(New String() {"epub.reading", "epub.text", "epub.styles"}, page.Groups.Select(Function(g) g.Id).ToArray())
        Assert.Equal(16, page.Groups.Sum(Function(g) g.Rows.Length))
        Assert.False(page.Groups(2).InitiallyOpen)

        Dim colWidth = DirectCast(page.Groups(1).Rows.First(Function(r) r.Id = "doc_EpubColumnWidth"), ChoiceSetting)
        Assert.Equal("55", colWidth.Read.Invoke())
        Assert.Contains(colWidth.Choices.Invoke(), Function(c) c.Id = "55")

        Dim fullEpub = page.Groups(0).Rows.First(Function(r) r.Id = "doc_FullEpubReader")
        Dim saved As Func(Of Boolean) = DocumentsEpubPage.HostAvailable
        Try
            DocumentsEpubPage.HostAvailable = Function() False
            Dim avail As Availability = fullEpub.Availability.Invoke()
            Assert.Equal(PartState.Restricted, avail.State)
            Assert.Equal(Localization.T("Чтение EPUB недоступно"), avail.Reason)

            DocumentsEpubPage.HostAvailable = Function() True
            Assert.Equal(PartState.Ready, fullEpub.Availability.Invoke().State)
        Finally
            DocumentsEpubPage.HostAvailable = saved
        End Try

        fixture.Preferences.FullEpubReader = True
        fixture.Preferences.EpubFontSize = 30
        Dim resetCmd As KitCommand = DirectCast(page.Groups(2).Rows.First(Function(r) r.Id = "doc_reset_epub"), ActionSetting).Commands.Single()
        Dim q As QuestionDialog = resetCmd.Confirm.Invoke(New CommandContext(Nothing, Nothing, Nothing))
        Assert.Equal(AnswerRole.Cancel, q.Answers.First(Function(a) a.IsDefault).Role)
        resetCmd.Run.Invoke(New CommandContext(Nothing, Nothing, New StubSession())).GetAwaiter().GetResult()
        Assert.True(fixture.Preferences.FullEpubReader)
        Assert.Equal(18, fixture.Preferences.EpubFontSize)
        Assert.Equal(1, fixture.AppliedCount)
    End Sub

    <Fact>
    Public Sub DocumentsText_Has_TwentyNine_Rows_Four_Groups_Conditions_And_Safety_Summary()
        Dim fixture As New ViewerFixture()
        fixture.Preferences.FullTextReaderEnabled = False
        Dim node As PageNode = DocumentsTextPage.Node(fixture.Context())
        Assert.Equal("documents-text", node.Id)
        Assert.Equal("settings.documents-text", node.HelpId)

        Dim page As SettingsPage = CType(node.Content.Invoke(), SettingsPage)
        Assert.Equal(New String() {"text.basic", "text.appearance", "text.encoding", "text.safety"},
                     page.Groups.Select(Function(g) g.Id).ToArray())
        Assert.Equal(29, page.Groups.Sum(Function(g) g.Rows.Length))
        Assert.True(page.Groups(0).InitiallyOpen)
        Assert.False(page.Groups(1).InitiallyOpen)
        Assert.False(page.Groups(2).InitiallyOpen)
        Assert.False(page.Groups(3).InitiallyOpen)

        For Each id As String In {"textdoc_editing", "textdoc_translation", "textdoc_translation_scope"}
            Dim row As SettingBase = page.Groups(0).Rows.First(Function(r) r.Id = id)
            Assert.False(row.EnabledWhen.Invoke())
            Assert.Equal(Localization.T("Включите полное чтение текстовых файлов."), row.DisabledReason.Invoke())
        Next

        fixture.Preferences.FullTextReaderEnabled = True
        For Each id As String In {"textdoc_editing", "textdoc_translation", "textdoc_translation_scope"}
            Dim row As SettingBase = page.Groups(0).Rows.First(Function(r) r.Id = id)
            Assert.True(row.EnabledWhen.Invoke())
        Next

        Dim safetySummary As String = page.Groups(3).Summary.Invoke()
        Assert.Equal(String.Join(" · ",
            Localization.TF("{0} МБ", 16),
            Localization.TF("{0}: {1}", Localization.T("черновики"), Localization.T("вкл.")),
            Localization.TF("{0}: {1}", Localization.T("копия"), Localization.T("вкл."))),
            safetySummary)

        Dim clearCmd As KitCommand = DirectCast(page.Groups(0).Rows.First(Function(r) r.Id = "textdoc_clear_history"), ActionSetting).Commands.Single()
        Assert.Equal(CommandRank.Destructive, clearCmd.Rank)
        Dim q As QuestionDialog = clearCmd.Confirm.Invoke(New CommandContext(Nothing, Nothing, Nothing))
        Assert.Equal(AnswerRole.Cancel, q.Answers.First(Function(a) a.IsDefault).Role)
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
