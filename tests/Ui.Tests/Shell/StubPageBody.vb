Option Strict On

Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Controls
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model
Imports Fms.UiKit.Rows

Namespace ShellTests

    Friend NotInheritable Class StubPageBody
        Implements IPageBody

        Private ReadOnly _root As Border
        Public Property HasCollapsibleGroups As Boolean = False
        Public Property AllExpanded As Boolean = True
        Public Property AllCollapsed As Boolean = True
        Public Property HasPendingDraft As Boolean = False
        Public Property CapturedState As PageState = New PageState With {.Groups = New Dictionary(Of String, Boolean)(StringComparer.Ordinal)}
        Public Property LastRestoredState As PageState
        Public Property RestoreStateCalls As Integer
        Public Property SetAllGroupsCalls As Integer
        Public Property LastSetAllExpanded As Boolean?
        Public Property RevealedIds As New List(Of String)()
        Public Property RefreshCalls As Integer
        Public Property ActiveCalls As New List(Of Boolean)()
        Public Property ApplyDraftCalls As Integer
        Public Property DiscardDraftCalls As Integer
        Public Property CloseCalls As Integer
        Public Property RefreshFailure As Exception
        Public Property ApplyResult As Boolean = True
        Public Property ResolvesDraft As Boolean      ' a successful apply and a discard end the draft

        Public Sub New(Optional page As PageNode = Nothing, Optional content As PageContent = Nothing)
            _root = New Border With {.Focusable = True}
            Dim sp As SettingsPage = TryCast(content, SettingsPage)
            If sp IsNot Nothing AndAlso sp.Groups IsNot Nothing AndAlso sp.Groups.Length > 0 Then
                Dim collapsible As Integer = 0
                For Each g As SettingGroup In sp.Groups
                    If g IsNot Nothing AndAlso g.Collapsible Then collapsible += 1
                Next
                HasCollapsibleGroups = (collapsible > 0)
                AllExpanded = False
                AllCollapsed = False
            End If
        End Sub

        Public ReadOnly Property Root As FrameworkElement Implements IPageBody.Root
            Get
                Return _root
            End Get
        End Property

        Private ReadOnly Property IPageBody_HasCollapsibleGroups As Boolean Implements IPageBody.HasCollapsibleGroups
            Get
                Return HasCollapsibleGroups
            End Get
        End Property

        Private ReadOnly Property IPageBody_AllExpanded As Boolean Implements IPageBody.AllExpanded
            Get
                Return AllExpanded
            End Get
        End Property

        Private ReadOnly Property IPageBody_AllCollapsed As Boolean Implements IPageBody.AllCollapsed
            Get
                Return AllCollapsed
            End Get
        End Property

        Private ReadOnly Property IPageBody_HasPendingDraft As Boolean Implements IPageBody.HasPendingDraft
            Get
                Return HasPendingDraft
            End Get
        End Property

        Public Event StateChanged As EventHandler Implements IPageBody.StateChanged

        Public Sub RaiseStateChanged()
            RaiseEvent StateChanged(Me, EventArgs.Empty)
        End Sub

        Public Sub SetAllGroups(expanded As Boolean) Implements IPageBody.SetAllGroups
            SetAllGroupsCalls += 1
            LastSetAllExpanded = expanded
            AllExpanded = expanded
            AllCollapsed = Not expanded
        End Sub

        Public Function Reveal(rowId As String) As Boolean Implements IPageBody.Reveal
            RevealedIds.Add(rowId)
            Return Not String.IsNullOrEmpty(rowId)
        End Function

        Public Function RefreshInPlace() As Task Implements IPageBody.RefreshInPlace
            RefreshCalls += 1
            If RefreshFailure IsNot Nothing Then Return Task.FromException(RefreshFailure)
            Return Task.CompletedTask
        End Function

        Public Function CaptureState() As PageState Implements IPageBody.CaptureState
            Return CapturedState
        End Function

        Public Sub RestoreState(state As PageState) Implements IPageBody.RestoreState
            RestoreStateCalls += 1
            LastRestoredState = state
        End Sub

        Public Sub SetActive(active As Boolean) Implements IPageBody.SetActive
            ActiveCalls.Add(active)
        End Sub

        Public Function ApplyDraftsAsync() As Task(Of Boolean) Implements IPageBody.ApplyDraftsAsync
            ApplyDraftCalls += 1
            If ApplyResult AndAlso ResolvesDraft Then HasPendingDraft = False
            Return Task.FromResult(ApplyResult)
        End Function

        Public Sub DiscardDrafts() Implements IPageBody.DiscardDrafts
            DiscardDraftCalls += 1
            If ResolvesDraft Then HasPendingDraft = False
        End Sub

        Public Sub Close() Implements IPageBody.Close
            CloseCalls += 1
        End Sub

    End Class

End Namespace
