Namespace Model

    Public Enum GroupFlow
        Auto = 0         ' short rows flow into columns when the page is wide (G43)
        OneColumn = 1
    End Enum

    Public NotInheritable Class SettingGroup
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
        ''' <summary>FMSWIN-0982: False hides the visible-row count beside the header (a group whose rows are not
        ''' items, e.g. the account's device list, must not read as a count of items). Default True keeps today.</summary>
        Public Property ShowRowCount As Boolean = True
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
