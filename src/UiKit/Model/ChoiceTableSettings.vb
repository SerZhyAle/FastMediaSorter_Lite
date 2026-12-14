Imports System.Threading.Tasks

Namespace Model

    ''' <summary>One fixed choice column in a <see cref="ChoiceTableSetting"/>.</summary>
    Public NotInheritable Class ChoiceTableColumn

        Public Sub New(id As String, heading As String, Optional accessibleLabel As String = Nothing)
            If String.IsNullOrWhiteSpace(id) Then Throw New ArgumentException("Column id is required.", NameOf(id))
            Me.Id = id
            Me.Heading = If(heading, "")
            Dim spoken As String = If(String.IsNullOrWhiteSpace(accessibleLabel), Me.Heading, accessibleLabel)
            Me.AccessibleLabel = If(String.IsNullOrWhiteSpace(spoken), id, spoken)
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Heading As String
        Public ReadOnly Property AccessibleLabel As String
        ''' <summary>Optional UI Automation AutomationId for this column heading (for example <c>col-none</c>); separate from <see cref="Id"/>.</summary>
        Public Property AutomationId As String

    End Class

    ''' <summary>One selectable data row inside a <see cref="ChoiceTableGroup"/>.</summary>
    Public NotInheritable Class ChoiceTableRow

        Public Sub New(id As String, caption As String)
            If String.IsNullOrWhiteSpace(id) Then Throw New ArgumentException("Row id is required.", NameOf(id))
            Me.Id = id
            Me.Caption = If(caption, "")
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Caption As String
        Public Property Description As String
        Public Property SelectedColumnId As String
        Public Property Badge As String
        Public Property BadgeTone As Tone = Tone.Warning
        Public Property UnavailableColumns As String()
        Public Property IsEnabled As Boolean = True
        ''' <summary>Optional UI Automation AutomationId for this row container (for example <c>row.device-volume-set</c>).</summary>
        Public Property AutomationId As String
        ''' <summary>Optional UI Automation prefix for this row's cells; when set, each cell publishes <c>&lt;CellIdPrefix&gt;.&lt;columnId&gt;</c>.</summary>
        Public Property CellIdPrefix As String

    End Class

    ''' <summary>One group heading row and its child rows in a <see cref="ChoiceTableSetting"/>.</summary>
    Public NotInheritable Class ChoiceTableGroup

        Public Sub New(id As String, caption As String)
            If String.IsNullOrWhiteSpace(id) Then Throw New ArgumentException("Group id is required.", NameOf(id))
            Me.Id = id
            Me.Caption = If(caption, "")
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Caption As String
        Public Property Description As String
        Public Property SelectedColumnId As String
        Public Property Badge As String
        Public Property BadgeTone As Tone = Tone.Warning
        Public Property UnavailableColumns As String()
        Public Property Selectable As Boolean = True
        Public Property IsEnabled As Boolean = True
        ''' <summary>Optional UI Automation AutomationId for this group heading row (for example <c>class-device-power</c>).</summary>
        Public Property AutomationId As String
        ''' <summary>Optional UI Automation prefix for this group row's cells; when set, each cell publishes <c>&lt;CellIdPrefix&gt;.&lt;columnId&gt;</c>.</summary>
        Public Property CellIdPrefix As String
        Public Property Rows As ChoiceTableRow()

    End Class

    ''' <summary>Complete snapshot read by a <see cref="ChoiceTableSetting"/>.</summary>
    Public NotInheritable Class ChoiceTableData

        Public Property CaptionHeading As String
        ''' <summary>Optional UI Automation AutomationId for the caption column heading (for example <c>col-command</c>).</summary>
        Public Property CaptionHeadingAutomationId As String
        Public Property Columns As ChoiceTableColumn()
        Public Property Groups As ChoiceTableGroup()
        Public Property EmptyText As String

    End Class

    ''' <summary>Selection event payload passed to <see cref="ChoiceTableSetting.SelectCell"/>.</summary>
    Public NotInheritable Class ChoiceTableSelection

        Public Sub New(isGroup As Boolean, groupId As String, rowId As String, columnId As String, session As IPageSession)
            Me.IsGroup = isGroup
            Me.GroupId = groupId
            Me.RowId = rowId
            Me.ColumnId = columnId
            Me.Session = session
        End Sub

        Public ReadOnly Property IsGroup As Boolean
        Public ReadOnly Property GroupId As String
        Public ReadOnly Property RowId As String
        Public ReadOnly Property ColumnId As String
        Public ReadOnly Property Session As IPageSession

    End Class

    ''' <summary>A grouped multi-column choice table with sticky column headings and single-mark rows.</summary>
    Public NotInheritable Class ChoiceTableSetting
        Inherits SettingBase

        Public Sub New(id As String, caption As String)
            MyBase.New(id, caption)
        End Sub

        Public Property Read As Func(Of ChoiceTableData)
        Public Property SelectCell As Func(Of ChoiceTableSelection, Task)

        Friend Overrides Function CreateRowModel(scope As Rows.RowScope) As Rows.RowModel
            Return New Rows.ChoiceTableRowModel(Me, scope)
        End Function

    End Class

End Namespace
