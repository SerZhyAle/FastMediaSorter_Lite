Imports System.Threading
Imports System.Threading.Tasks

Namespace Model

    Public Enum DetailsPlace
        None = 0
        Below = 1
        Beside = 2
    End Enum

    Public NotInheritable Class EmptyState
        Public Sub New(text As String)
            Me.Text = text
        End Sub

        Public ReadOnly Property Text As String
        Public Property Detail As String
        Public Property Command As KitCommand
        Public Property Glyph As String
        ''' <summary>Optional UI Automation AutomationId published on KitEmptyState when shown.</summary>
        Public Property AutomationId As String
    End Class

    ''' <summary>What a page or a row holds: the part of a list that does not depend on the row type.</summary>
    Public MustInherit Class ListSpec
        Protected Sub New(id As String)
            If id Is Nothing Then Throw New ArgumentNullException(NameOf(id))
            Me.Id = id
        End Sub

        Public ReadOnly Property Id As String
        Public Property Commands As KitCommand()
        Public Property DefaultCommand As String
        Public Property Empty As Func(Of EmptyState)
        Public Property MultiSelect As Boolean
        Public Property RowRule As Boolean
        Public Property Filter As Boolean
        Public Property DetailsPlace As DetailsPlace = DetailsPlace.None
        Public Property CheckCaption As String
        Public Property DefaultSort As String
        Public Property DefaultSortDescending As Boolean
        Public Property Sizing As ColumnSizing = ColumnSizing.Computed
        Public Property Presentations As ListPresentation = ListPresentation.Details
        Public Property DefaultPresentation As ListPresentation = ListPresentation.Details
        ''' <summary>False hides the switcher of the tool row: the page offers the presentations in its own menu.</summary>
        Public Property PresentationSwitch As Boolean = True
        Public Property MarkMode As Boolean
        Public Property RubberBand As Boolean
        ''' <summary>The menu of the space below the last row and of the list with no rows.</summary>
        Public Property EmptyAreaCommands As KitCommand()
        ''' <summary>With a caption, the column chooser offers the load order next to the column sorts.</summary>
        Public Property UnsortedCaption As String
        Public Property Unsorted As Action
        ''' <summary>Told once, on the UI thread, when the user chooses a column sort in the header: (column id,
        ''' descending). A sort the program shows with KitList.ShowSort is not told.</summary>
        Public Property SortChosen As Action(Of String, Boolean)
        ''' <summary>What a target of a drag from this list may do with the data. A list whose files another program
        ''' may only copy narrows it to Copy.</summary>
        Public Property DragEffects As System.Windows.DragDropEffects = System.Windows.DragDropEffects.Copy Or System.Windows.DragDropEffects.Move
        Friend MustOverride Function CreateSource() As Lists.IListSource
    End Class

    Public Enum ColumnSizing
        Computed = 0
        User = 1
    End Enum

    <Flags>
    Public Enum ListPresentation
        Details = 1
        Compact = 2
        Tiles = 4
    End Enum

    Public NotInheritable Class ListSpec(Of TRow)
        Inherits ListSpec
        Public Sub New(id As String, key As Func(Of TRow, String),
                       load As Func(Of CancellationToken, Task(Of IReadOnlyList(Of TRow))))
            MyBase.New(id)
            If key Is Nothing Then Throw New ArgumentNullException(NameOf(key))
            If load Is Nothing Then Throw New ArgumentNullException(NameOf(load))
            Me.Key = key
            Me.Load = load
        End Sub

        Public ReadOnly Property Key As Func(Of TRow, String)
        Public ReadOnly Property Load As Func(Of CancellationToken, Task(Of IReadOnlyList(Of TRow)))
        Public Property Columns As ListColumn(Of TRow)()
        Public Property Checked As Func(Of TRow, Boolean)
        Public Property SetChecked As Action(Of TRow, Boolean)
        Public Property RowTone As Func(Of TRow, Tone)
        Public Property Same As Func(Of TRow, TRow, Boolean)
        Public Property FilterText As Func(Of TRow, String)
        Public Property Details As Func(Of TRow, SettingGroup())
        Public Property GroupKey As Func(Of TRow, String)
        Public Property GroupCaption As Func(Of String, String)
        Public Property GroupOrder As Func(Of String())
        Public Property Facets As ListFacet(Of TRow)()
        Public Property ExternalSort As Func(Of String, Boolean, IComparer(Of TRow))
        Public Property Image As Func(Of TRow, Integer, CancellationToken, Task(Of System.Windows.Media.ImageSource))
        Public Property TileCaption As Func(Of TRow, String)
        ''' <summary>The picture edge of a tile, in WPF units at 100% interface scale; Nothing keeps the kit's 96.
        ''' Read each time the tiles are laid out, so a changed size shows after the presentation is applied again.
        ''' <see cref="Image"/> is asked for the same edge in device pixels.</summary>
        Public Property TileEdge As Func(Of Integer)
        Public Property DragOut As Func(Of IReadOnlyList(Of TRow), System.Windows.IDataObject)
        Public Property DropOn As Func(Of TRow, System.Windows.IDataObject, DropOffer)
        Friend Overrides Function CreateSource() As Lists.IListSource
            Return New Lists.ListSource(Of TRow)(Me)
        End Function
    End Class

    ''' <summary>One choice filter over a list.</summary>
    Public NotInheritable Class ListFacet(Of TRow)
        Public Sub New(id As String, caption As String, choices As Func(Of ChoiceItem()),
                       matches As Func(Of TRow, String, Boolean))
            If id Is Nothing Then Throw New ArgumentNullException(NameOf(id))
            Me.Id = id
            Me.Caption = caption
            Me.Choices = choices
            Me.Matches = matches
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Caption As String
        Public ReadOnly Property Choices As Func(Of ChoiceItem())
        Public ReadOnly Property Matches As Func(Of TRow, String, Boolean)
    End Class

    Public NotInheritable Class DropOffer
        Public Shared ReadOnly Property Refuse As DropOffer = New DropOffer(Nothing, Nothing)

        Private Sub New(caption As String, run As Func(Of Task))
            Me.Caption = caption
            Me.Run = run
        End Sub

        Public Shared Function Accept(caption As String, run As Func(Of Task)) As DropOffer
            If caption Is Nothing Then Throw New ArgumentNullException(NameOf(caption))
            If run Is Nothing Then Throw New ArgumentNullException(NameOf(run))
            Return New DropOffer(caption, run)
        End Function

        Friend ReadOnly Property Caption As String
        Friend ReadOnly Property Run As Func(Of Task)
    End Class

End Namespace
