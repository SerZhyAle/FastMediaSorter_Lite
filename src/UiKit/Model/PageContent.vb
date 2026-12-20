Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows

Namespace Model

    Public MustInherit Class PageContent
        ''' <summary>Re-reads live state into what Read / Load return. Nothing = a static page.</summary>
        Public Property Refresh As Func(Of CancellationToken, Task)
        Public Property RefreshEvery As TimeSpan          ' Zero = on activation and on demand only
        ''' <summary>Subscribes the page to a change event of its engine; the kit disposes the result on close.</summary>
        Public Property Subscribe As Func(Of Action, IDisposable)
        ''' <summary>Page-level Off or Broken state: the state strip under the header.</summary>
        Public Property State As Func(Of Availability)
        Public Property Commands As KitCommand()
        ''' <summary>When what the page shows was taken (the time of the cached snapshot).</summary>
        Public Property AsOf As Func(Of DateTime?)
    End Class

    Public NotInheritable Class SettingsPage
        Inherits PageContent

        Public Property Groups As SettingGroup()
        Public Property DraftSets As DraftSet()
        ''' <summary>Runs after every at-once commit with the id of the committed row.</summary>
        Public Property AfterCommit As Action(Of String)
        ''' <summary>The drawn order of the groups, by id; Nothing = the declared order.</summary>
        Public Property GroupOrder As Func(Of String())
        ''' <summary>True = the page header carries "Reset this page" (and, after a reset, "Undo reset"): one
        ''' confirmation listing what will change, then every at-once row with a stated DefaultValue returns to it.
        ''' See <see cref="PageReset"/> for which rows take part.</summary>
        Public Property ResetThisPage As Boolean

        ''' <summary>The header commands of the reset, created once per page so the undo outlives a page switch.</summary>
        Friend Property ResetCommands As KitCommand()
    End Class

    ''' <summary>One named view of a list page: its own list and its own groups above it.</summary>
    Public NotInheritable Class ListPageView
        Public Sub New(id As String, caption As String, list As ListSpec)
            Me.Id = id
            Me.Caption = caption
            Me.List = list
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Caption As String
        Public ReadOnly Property List As ListSpec
        Public Property Above As SettingGroup()
        Public Property Glyph As String
    End Class

    Public NotInheritable Class ListPage
        Inherits PageContent

        Public Property List As ListSpec
        Public Property Above As SettingGroup()
        Public Property Views As ListPageView()
        Public Property [Shared] As SettingGroup()
        ''' <summary>The facets of the list and the command bar line stand in the page header row, so one row is
        ''' above the list. For a page with few commands: the header measures the bar unbounded, so a long bar does
        ''' not move into the overflow menu for width. A window with no page header keeps the bar on the page.</summary>
        Public Property ToolsInHeader As Boolean
    End Class

    Public NotInheritable Class CustomPage
        Inherits PageContent

        Public Property Create As Func(Of IPageSession, FrameworkElement)
        Public Property Scenes As ProbeSceneSpec()
    End Class

End Namespace
