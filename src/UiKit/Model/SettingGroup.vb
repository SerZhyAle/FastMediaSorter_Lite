Namespace Model

    Public Enum GroupFlow
        Auto = 0         ' short rows flow into columns when the page is wide (G43)
        OneColumn = 1
    End Enum

    Public NotInheritable Class SettingGroup
        Private _captionMinWidth As Double
        Private _choiceMinWidth As Double

        Public Sub New(id As String, caption As String)
            Me.Id = id
            Me.Caption = caption
        End Sub

        Public ReadOnly Property Id As String             ' the id the remembered "expanded" flag is stored under
        Public ReadOnly Property Caption As String
        Public Property DynamicCaption As Func(Of String) ' optional live caption overriding Caption on refresh
        Public Property Description As String             ' visible under the header while the group is open
        Public Property InitiallyOpen As Boolean          ' used only when nothing is remembered
        Public Property Collapsible As Boolean = True
        ''' <summary>False hides the group header band while keeping Caption for search and accessibility; also keeps
        ''' the group open and non-collapsible. Default True keeps today.</summary>
        Public Property ShowHeader As Boolean = True
        ''' <summary>FMSWIN-0982: False hides the visible-row count beside the header (a group whose rows are not
        ''' items, e.g. the account's device list, must not read as a count of items). Default True keeps today.</summary>
        Public Property ShowRowCount As Boolean = True
        ''' <summary>Minimum width of the shared caption column in logical 96-DPI units (0 = automatic; overrides the
        ''' page setting when positive). Dropped automatically when the row is too narrow.</summary>
        Public Property CaptionMinWidth As Double
            Get
                Return _captionMinWidth
            End Get
            Set(value As Double)
                If Not Double.IsFinite(value) OrElse value < 0.0 Then Throw New ArgumentOutOfRangeException(NameOf(value))
                _captionMinWidth = value
            End Set
        End Property
        ''' <summary>Minimum width of dropdown choice editors in logical 96-DPI units (0 = automatic; overrides the
        ''' page setting when positive).</summary>
        Public Property ChoiceMinWidth As Double
            Get
                Return _choiceMinWidth
            End Get
            Set(value As Double)
                If Not Double.IsFinite(value) OrElse value < 0.0 Then Throw New ArgumentOutOfRangeException(NameOf(value))
                _choiceMinWidth = value
            End Set
        End Property
        Public Property Summary As Func(Of String)        ' shown in the header only while collapsed (G47)
        Public Property Flow As GroupFlow = GroupFlow.Auto
        Public Property Part As String
        Public Property Availability As Func(Of Availability)
        Public Property VisibleWhen As Func(Of Boolean)
        Public Property Rows As SettingBase()
        Public Property DynamicRows As Func(Of SettingBase())
        Public Property HideWhenEmpty As Boolean
        Public Property OpenWhen As Func(Of Boolean?)
        Public Property Commands As KitCommand()          ' one wrapping row under the rows (G46)
        Public Property HeaderCommands As KitCommand()    ' at most two, in the header band
    End Class

End Namespace
