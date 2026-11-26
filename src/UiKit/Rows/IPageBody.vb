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

End Namespace
