Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports fmsl
Imports Fms.UiKit.Model
Imports Ui.Tests.Fixtures
Imports Xunit

' FMSWIN-0476 (21-F): page `history` of the window `settings`.
<Trait("Kind", "UiKit")>
Public NotInheritable Class HistoryPageTests

    Private Shared Function BuildPage(fixture As ViewerFixture) As ListPage
        Return CType(HistoryPage.Node(fixture.Context()).Content.Invoke(), ListPage)
    End Function

    <Fact>
    Public Sub Views_Order_Remove_Clear_Open_And_Empty_Detail_Work()
        Dim prevProbe = HistoryProbe.ExistsFunc
        HistoryProbe.ExistsFunc = Function(p) True
        Try
            Dim fixture As New ViewerFixture()
            fixture.SettingsHost.RecentFiles = New List(Of String) From {"C:\a\old.jpg", "C:\a\new.jpg"}
            fixture.SettingsHost.RecentFolders = New List(Of String) From {"C:\newest", "C:\older"}

            Dim node As PageNode = HistoryPage.Node(fixture.Context())
            Assert.Equal("history", node.Id)
            Assert.Equal("source.recent", node.Glyph)
            Assert.Equal("settings.history", node.HelpId)

            Dim page As ListPage = BuildPage(fixture)
            Assert.Equal(New String() {"files", "folders"}, page.Views.Select(Function(v) v.Id).ToArray())
            Assert.Single(page.Shared)
            Assert.Equal(New String() {"recent_files_limit", "recent_folders_limit"},
                         page.Shared(0).Rows.Select(Function(r) r.Id).ToArray())

            Dim filesList As ListSpec(Of HistoryRow) = DirectCast(page.Views(0).List, ListSpec(Of HistoryRow))
            Dim foldersList As ListSpec(Of HistoryRow) = DirectCast(page.Views(1).List, ListSpec(Of HistoryRow))

            ' Stored files are newest last; displayed newest first.
            Dim fileRows = filesList.Load.Invoke(CancellationToken.None).GetAwaiter().GetResult()
            Assert.Equal(New String() {"C:\a\new.jpg", "C:\a\old.jpg"}, fileRows.Select(Function(r) r.Path).ToArray())

            Dim session As New StubSession()
            Dim openCmd As KitCommand = filesList.Commands.First(Function(c) c.Id = "history-open")
            openCmd.Run.Invoke(New CommandContext({"C:\a\new.jpg"}, {fileRows(0)}, session)).GetAwaiter().GetResult()
            Assert.Contains("OpenHistoryEntry:C:\a\new.jpg", fixture.SettingsHost.Calls)

            Dim removeCmd As KitCommand = filesList.Commands.First(Function(c) c.Id = "history-remove")
            removeCmd.Run.Invoke(New CommandContext({"C:\a\new.jpg"}, {fileRows(0)}, session)).GetAwaiter().GetResult()
            Assert.Equal(New String() {"C:\a\old.jpg"}, fixture.SettingsHost.RecentFiles.ToArray())
            Assert.Equal(2, fixture.SettingsHost.RecentFolders.Count)

            Dim clearCmd As KitCommand = filesList.Commands.First(Function(c) c.Id = "history-clear")
            Assert.True(clearCmd.CanRun.Invoke(New CommandContext(Nothing, Nothing, session)))
            Dim confirm = clearCmd.Confirm.Invoke(New CommandContext(Nothing, Nothing, session))
            Assert.NotNull(confirm)
            Assert.Equal(AnswerRole.Cancel, confirm.Answers.First(Function(a) a.IsDefault).Role)
            clearCmd.Run.Invoke(New CommandContext(Nothing, Nothing, session)).GetAwaiter().GetResult()
            Assert.Empty(fixture.SettingsHost.RecentFiles)
            Assert.Equal(2, fixture.SettingsHost.RecentFolders.Count)
            Assert.False(clearCmd.CanRun.Invoke(New CommandContext(Nothing, Nothing, session)))

            fixture.Preferences.RecentFilesLimit = 0
            Dim emptyState = filesList.Empty.Invoke()
            Assert.Equal(Localization.T("Недавних файлов нет."), emptyState.Text)
            Assert.Equal(Localization.T("Сохранение отключено: размер списка равен 0."), emptyState.Detail)

            Assert.Equal(2, foldersList.Load.Invoke(CancellationToken.None).GetAwaiter().GetResult().Count)
        Finally
            HistoryProbe.ExistsFunc = prevProbe
            HistoryProbe.Forget()
        End Try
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
