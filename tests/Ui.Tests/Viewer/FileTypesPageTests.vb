Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports fmsl
Imports Fms.UiKit.Model
Imports Ui.Tests.Fixtures
Imports Xunit

' FMSWIN-0476 (21-E): page `file-types` of the window `settings`.
<Trait("Kind", "UiKit")>
Public NotInheritable Class FileTypesPageTests

    Private Shared Function BuildPage(fixture As ViewerFixture) As ListPage
        Return CType(FileTypesPage.Node(fixture.Context()).Content.Invoke(), ListPage)
    End Function

    Private Shared Function RowOf(page As ListPage, id As String) As SettingBase
        Return page.Above.SelectMany(Function(g) g.Rows).First(Function(r) r.Id = id)
    End Function

    <Fact>
    Public Sub Last_Tick_Refused_And_Bulk_Commands_Store_And_Notify()
        Dim fixture As New ViewerFixture()
        Dim page As ListPage = BuildPage(fixture)
        Dim list As ListSpec(Of ExtensionRow) = DirectCast(page.List, ListSpec(Of ExtensionRow))
        Dim rows = list.Load.Invoke(CancellationToken.None).GetAwaiter().GetResult()
        Assert.True(rows.Count >= 10)

        ' Untick everything except rows(0)
        For i As Integer = 1 To rows.Count - 1
            list.SetChecked.Invoke(rows(i), False)
        Next
        Assert.True(list.Checked.Invoke(rows(0)))
        Dim beforeCount As Integer = fixture.AppliedCount
        list.SetChecked.Invoke(rows(0), False)
        Assert.True(list.Checked.Invoke(rows(0)))
        Assert.Equal(beforeCount, fixture.AppliedCount)

        Dim session As New RecordingSession()
        Dim selectAll As KitCommand = list.Commands.First(Function(c) c.Id = "extensions-select-all")
        Dim selectNone As KitCommand = list.Commands.First(Function(c) c.Id = "extensions-select-none")

        Dim emptyCtx As New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), session)
        Assert.True(selectAll.CanRun.Invoke(emptyCtx))
        Assert.False(selectNone.CanRun.Invoke(emptyCtx))

        selectAll.Run.Invoke(emptyCtx).GetAwaiter().GetResult()
        Assert.Equal(String.Empty, fixture.Preferences.IncludedExtensionsForEditing())
        Assert.Contains(Localization.TF("Отмечено {0} из {1}.", rows.Count, rows.Count), session.Notices)

        Dim subsetCtx As New CommandContext({rows(0).Extension, rows(1).Extension}, {rows(0), rows(1)}, session)
        Assert.True(selectNone.CanRun.Invoke(subsetCtx))
        selectNone.Run.Invoke(subsetCtx).GetAwaiter().GetResult()
        Assert.False(list.Checked.Invoke(rows(0)))
        Assert.False(list.Checked.Invoke(rows(1)))
        Assert.Contains(Localization.TF("Отмечено {0} из {1}.", rows.Count - 2, rows.Count), session.Notices)
    End Sub

    <Fact>
    Public Sub Validation_Reapply_Gate_And_AssociationText_Work()
        Dim fixture As New ViewerFixture()
        Dim page As ListPage = BuildPage(fixture)

        Dim docExts As TextSetting = DirectCast(RowOf(page, "document_extensions"), TextSetting)
        Assert.NotNull(docExts.Validate.Invoke("pdf;;"))
        Assert.Null(docExts.Validate.Invoke(String.Empty))
        Assert.Null(docExts.Validate.Invoke(".pdf;.txt"))

        fixture.SettingsHost.Calls.Clear()
        DirectCast(RowOf(page, "include_subfolders"), BoolSetting).Write.Invoke(True)
        DirectCast(RowOf(page, "text_preview_max_kb"), NumberSetting).Write.Invoke(1024)
        Assert.DoesNotContain("ApplyMediaKindNavigation", fixture.SettingsHost.Calls)

        DirectCast(RowOf(page, "include_document_navigation"), BoolSetting).Write.Invoke(True)
        DirectCast(RowOf(page, "sort_other_files"), BoolSetting).Write.Invoke(True)
        docExts.Write.Invoke(".pdf")
        DirectCast(RowOf(page, "other_extensions"), TextSetting).Write.Invoke(".bin")
        Assert.Equal(4, Enumerable.Count(fixture.SettingsHost.Calls, Function(c) c = "ApplyMediaKindNavigation"))

        Dim liveOpen = RowOf(page, "live_open_with")
        Assert.Null(liveOpen.VisibleWhen)
        Dim liveAuto = RowOf(page, "live_auto_cast")
        Assert.Equal(ExchangeFeatures.IsEnabled(), liveAuto.VisibleWhen.Invoke())

        Assert.NotEqual(
            FileTypesPage.AssociationText(AssociationMode.OpenWindowsSettings, False),
            FileTypesPage.AssociationText(AssociationMode.RegisterForCurrentUser, False))
        Assert.NotEqual(
            FileTypesPage.AssociationText(AssociationMode.OpenWindowsSettings, True),
            FileTypesPage.AssociationText(AssociationMode.RegisterForCurrentUser, True))
    End Sub

    Private NotInheritable Class RecordingSession
        Implements IPageSession

        Friend ReadOnly Notices As New List(Of String)()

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
            Notices.Add(text)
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
