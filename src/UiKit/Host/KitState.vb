Namespace Host

    Public NotInheritable Class NavState
        Public Property LastPageId As String
        Public Property Pages As Dictionary(Of String, PageState)
        Public Property Sections As Dictionary(Of String, Boolean)
        ''' <summary>User-chosen rail width in logical units; 0 means the kit's derived width.</summary>
        Public Property RailWidthUnits As Integer
    End Class

    Public NotInheritable Class PageState
        Public Property Groups As Dictionary(Of String, Boolean)
        Public Property AnchorId As String
        Public Property AnchorOffset As Double
        Public Property FocusId As String
        Public Property View As String
    End Class

    Public NotInheritable Class ListState
        Public Property Visible As String()
        Public Property SortColumn As String
        Public Property SortDescending As Boolean
        Public Property Order As String()
        Public Property Widths As Dictionary(Of String, Double)
        Public Property Presentation As String
        Public Property Facets As Dictionary(Of String, String)
        ''' <summary>User-chosen height of the details pane below the list, in logical units; 0 = automatic.</summary>
        Public Property DetailsHeightUnits As Double
        ''' <summary>User-chosen width of the details pane beside the list, in logical units; 0 = the kit's width.</summary>
        Public Property DetailsWidthUnits As Double
    End Class

    ''' <summary>A window rectangle in device pixels, already validated against the present monitors.</summary>
    Public NotInheritable Class KitPlacement
        Public Property IsEmpty As Boolean
        Public Property Left As Integer
        Public Property Top As Integer
        Public Property Width As Integer
        Public Property Height As Integer
        Public Property Maximized As Boolean
    End Class

End Namespace
