Imports System.Threading.Tasks
Imports System.Windows
Imports Fms.UiKit.Host

Namespace Rows

    Friend Interface IPageBody
        ReadOnly Property Root As FrameworkElement
        ReadOnly Property HasCollapsibleGroups As Boolean
        ReadOnly Property AllExpanded As Boolean
        ReadOnly Property AllCollapsed As Boolean
        ReadOnly Property HasPendingDraft As Boolean
        Event StateChanged As EventHandler
        Sub SetAllGroups(expanded As Boolean)
        Function Reveal(rowId As String) As Boolean
        Function RefreshInPlace() As Task
        Function CaptureState() As PageState
        Sub RestoreState(state As PageState)
        Sub SetActive(active As Boolean)
        Function ApplyDraftsAsync() As Task(Of Boolean)
        Sub DiscardDrafts()
        Sub Close()
    End Interface

    ''' <summary>A page body that can hand its bar line to the page header.</summary>
    Friend Interface IHeaderToolsBody
        ''' <summary>The element the header draws beside the title, the same one on every call; Nothing when the page
        ''' keeps its own bar line.</summary>
        Function TakeHeaderTools() As FrameworkElement
    End Interface

End Namespace
