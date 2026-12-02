#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading.Tasks
Imports Fms.UiKit.Model

''' <summary>Slice 23-Q: the second pane and the transfer into the other pane. Pane B exists always and is laid out
''' only while two panes are on; commands read the active pane's selection only.</summary>
Partial Friend NotInheritable Class FilePanelController

    Private _twoPanes As Boolean

    ''' <summary>The second pane appeared or went: the body lays the panes area out again.</summary>
    Friend Event PanesChanged As EventHandler

    ''' <summary>The commands now belong to the other pane: the bar is built again.</summary>
    Friend Event ActivePaneChanged As EventHandler

    Friend ReadOnly Property PaneB As PaneModel
        Get
            Return _paneB
        End Get
    End Property

    Friend ReadOnly Property TwoPanes As Boolean
        Get
            Return _twoPanes
        End Get
    End Property

    Friend Function OtherPane(pane As PaneModel) As PaneModel
        Return If(Object.ReferenceEquals(pane, _paneB), _paneA, _paneB)
    End Function

    ''' <summary>Writes <c>FilesTwoPanes</c>; the pane switched off while active hands over to pane A.</summary>
    Friend Sub SetTwoPanes(value As Boolean)
        If _twoPanes = value Then Return
        If Not _isProbe Then Preferences().FilesTwoPanes = value
        ArrangePanes(value)
    End Sub

    Private Sub ArrangePanes(value As Boolean)
        _twoPanes = value
        If Not value AndAlso Object.ReferenceEquals(_activePane, _paneB) Then SetActive(_paneA)
        If _statusIsRefusal Then ClearStatus()
        RaiseEvent PanesChanged(Me, EventArgs.Empty)
        RaiseStateChanged()
    End Sub

    ''' <summary>With two panes both show a place before anything crosses over; with one pane the command is the
    ''' folder command, rule included.</summary>
    Friend Function ToOtherRefusal(pane As PaneModel, kind As ManagerCommandKind) As String
        If Not _twoPanes Then Return KindRefusal(pane, kind)
        Dim other As PaneModel = OtherPane(pane)
        If pane Is Nothing OrElse Not pane.IsManagerMode OrElse Not other.IsManagerMode Then
            Return Localization.T("Доступно в местах, а не в списке просмотра")
        End If
        If other.CurrentLocation Is Nothing Then Return Localization.T("Это место недоступно")
        Return KindRefusal(pane, kind)
    End Function

    ''' <summary>A move needs everything a copy needs and the right to move.</summary>
    Friend Function ToOtherMoveRefusal(pane As PaneModel) As String
        Return If(ToOtherRefusal(pane, ManagerCommandKind.Copy), ToOtherRefusal(pane, ManagerCommandKind.Move))
    End Function

    Friend Async Function RunToOtherAsync(pane As PaneModel, kind As ManagerCommandKind, session As IPageSession) As Task
        Dim refusal As String = If(kind = ManagerCommandKind.Move, ToOtherMoveRefusal(pane), ToOtherRefusal(pane, kind))
        If refusal IsNot Nothing Then
            Refuse(refusal)
            Return
        End If
        Refuse(Await TransferAsync(pane, kind, pane.SelectedEntries(), OtherPane(pane).CurrentLocation, "", session))
    End Function

    ''' <summary>A command by id, a child of a menu parent included: <c>cmd.to_other.move</c> lives under
    ''' <c>cmd.to_other</c>; the rows of the view menu keep their own <c>view.*</c> ids under <c>cmd.view</c>.</summary>
    Private Shared Function FindCommand(commands As KitCommand(), commandId As String) As KitCommand
        Dim found As KitCommand = commands.FirstOrDefault(
            Function(item) String.Equals(item.Id, commandId, StringComparison.Ordinal))
        If found IsNot Nothing OrElse commandId Is Nothing Then Return found
        For Each parent As KitCommand In commands
            Dim prefix As String = If(String.Equals(parent.Id, "cmd.view", StringComparison.Ordinal), "view.", parent.Id & ".")
            If parent.Submenu Is Nothing OrElse Not commandId.StartsWith(prefix, StringComparison.Ordinal) Then Continue For
            Return FindCommand(parent.Submenu.Invoke(), commandId)
        Next
        Return Nothing
    End Function

End Class

''' <summary>Slice 23-Q: what one of two panes keeps for itself - its selection and its name filter.</summary>
Partial Friend NotInheritable Class PaneModel

    Private _selectedRows As IReadOnlyList(Of Object) = Array.Empty(Of Object)()
    Private _filterText As String = ""
    Private _filterShown As Action

    Friend ReadOnly Property SelectionKeys As IReadOnlyList(Of String)
        Get
            Return _selectedKeys
        End Get
    End Property

    Friend ReadOnly Property SelectionRows As IReadOnlyList(Of Object)
        Get
            Return _selectedRows
        End Get
    End Property

    Friend Sub SetSelectionRows(rows As IReadOnlyList(Of Object))
        _selectedRows = If(rows Is Nothing, DirectCast(Array.Empty(Of Object)(), IReadOnlyList(Of Object)), rows.ToArray())
    End Sub

    Friend ReadOnly Property FilterText As String
        Get
            Return _filterText
        End Get
    End Property

    ''' <summary>Called after the filtered rows are on screen: the box follows the text, the selection follows the
    ''' rows.</summary>
    Friend Sub BindFilter(shown As Action)
        _filterShown = shown
    End Sub

    ''' <summary>The rows the list shows: the display order, narrowed by the name filter.</summary>
    Friend Function VisibleRows() As IReadOnlyList(Of PanelFileRow)
        If _filterText.Length = 0 Then Return _listModel.Display
        Return _listModel.Display.Where(
            Function(row) row.Name.IndexOf(_filterText, StringComparison.OrdinalIgnoreCase) >= 0).ToArray()
    End Function

    ''' <summary>Narrows this pane's rows as typed; no subfolder is searched.</summary>
    Friend Async Function SetFilterAsync(text As String) As Task
        Dim wanted As String = If(text, "")
        If String.Equals(wanted, _filterText, StringComparison.Ordinal) Then Return
        _filterText = wanted
        UpdateStatusText(_selectedCount)
        If _refreshListAsync IsNot Nothing Then Await _refreshListAsync.Invoke()
        _filterShown?.Invoke()
        _controller.RaiseStateChanged()
    End Function

    ''' <summary>Probe scenes: a filter that keeps some rows, or none.</summary>
    Friend Sub ApplyProbeFilter(state As String)
        Select Case If(state, "")
            Case "filter" : _filterText = "CLIP"
            Case "filter-empty" : _filterText = "zzz"
            Case Else : _filterText = ""
        End Select
        _filterShown?.Invoke()
        UpdateStatusText(_selectedCount)
    End Sub

    ''' <summary>«Нет файлов по фильтру» when the filter, not the folder, is why the list is empty.</summary>
    Private Function FilterEmptyState() As EmptyState
        If _filterText.Length = 0 OrElse _listModel.Rows.Count = 0 Then Return Nothing
        Dim clear As New KitCommand("cmd.clear_filter", Localization.T("Сбросить фильтр"),
                                    Function(c) SetFilterAsync("")) With {.Glyph = "action.clear"}
        Return New EmptyState(Localization.T("Нет файлов по фильтру")) With {.Command = clear, .Glyph = "view.grid"}
    End Function

End Class
#End If
