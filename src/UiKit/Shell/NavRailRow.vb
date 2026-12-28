Imports System.ComponentModel
Imports System.Windows.Media
Imports Sza.UiKit.Model

Namespace Shell

    Friend Enum RailRowKind
        Heading = 0
        Page = 1
        ChildPage = 2
        Jump = 3
        Hit = 4
    End Enum

    ''' <summary>One drawn row of the tree. A row of a part that is not installed is never built.</summary>
    Friend NotInheritable Class NavRailRow
        Implements INotifyPropertyChanged

        Private _isOpen As Boolean
        Private _isExpanded As Boolean = True
        Private _holdsOpenPage As Boolean

        Public Sub New(kind As RailRowKind, id As String, caption As String)
            Me.Kind = kind
            Me.Id = If(id, "")
            Me.Caption = If(caption, "")
        End Sub

        Public ReadOnly Property Kind As RailRowKind
        Public ReadOnly Property Id As String
        Public ReadOnly Property Caption As String
        Public Property Glyph As String
        Public Property Entry As NavEntry
        Public ReadOnly Property IdentityInk As String
            Get
                Return TryCast(Entry, PageNode)?.IdentityInk
            End Get
        End Property

        Public ReadOnly Property IdentityGlyphInk As Brush
            Get
                Return _identityGlyphInk
            End Get
        End Property
        Private _identityGlyphInk As Brush

        Public ReadOnly Property HoveredIdentityGlyphInk As Brush
            Get
                Return _hoveredIdentityGlyphInk
            End Get
        End Property
        Private _hoveredIdentityGlyphInk As Brush

        Public ReadOnly Property SelectedIdentityGlyphInk As Brush
            Get
                Return _selectedIdentityGlyphInk
            End Get
        End Property
        Private _selectedIdentityGlyphInk As Brush

        Friend Sub SetIdentityGlyphInks(normal As Brush, hovered As Brush, selected As Brush)
            If normal Is Nothing AndAlso IdentityGlyphInk Is Nothing Then Return
            _identityGlyphInk = normal
            _hoveredIdentityGlyphInk = hovered
            _selectedIdentityGlyphInk = selected
            RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(NameOf(IdentityGlyphInk)))
            RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(NameOf(HoveredIdentityGlyphInk)))
            RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(NameOf(SelectedIdentityGlyphInk)))
        End Sub
        Public Property State As PartState
        Public Property Reason As String
        Public Property Badge As String
        Public Property BadgeTone As Tone
        Public Property Tip As String
        Public Property IsCollapsible As Boolean
        Public Property IsIndented As Boolean
        Public Property SectionId As String

        ''' <summary>The pages of a heading's section, children included, drawn or folded away; Nothing on every
        ''' other row.</summary>
        Public Property PageIds As IReadOnlyList(Of String)

        ''' <summary>A folded heading whose section holds the open page: it draws a mark of its own and takes
        ''' neither the selected nor the open state (SETTINGS-NAVIGATION 2.8 item X).</summary>
        Public Property HoldsOpenPage As Boolean
            Get
                Return _holdsOpenPage
            End Get
            Set(value As Boolean)
                If _holdsOpenPage = value Then Return
                _holdsOpenPage = value
                RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(NameOf(HoldsOpenPage)))
            End Set
        End Property

        ''' <summary>True for a folded heading whose section holds this page.</summary>
        Friend Function FoldsAway(pageId As String) As Boolean
            Return Kind = RailRowKind.Heading AndAlso IsCollapsible AndAlso Not IsExpanded AndAlso
                   Not String.IsNullOrEmpty(pageId) AndAlso PageIds IsNot Nothing AndAlso
                   PageIds.Contains(pageId, StringComparer.Ordinal)
        End Function

        Public Property IsExpanded As Boolean
            Get
                Return _isExpanded
            End Get
            Set(value As Boolean)
                If _isExpanded = value Then Return
                _isExpanded = value
                RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(NameOf(IsExpanded)))
            End Set
        End Property

        ' 02-G search-hit metadata
        Public Property Hit As SearchHit
        Public Property MarkStart As Integer
        Public Property MarkLength As Integer
        Public Property DetailPage As String
        Public Property DetailGroup As String

        Public ReadOnly Property DetailText As String
            Get
                Dim page As String = If(DetailPage, "").Trim()
                Dim group As String = If(DetailGroup, "").Trim()
                If String.IsNullOrEmpty(group) Then Return page
                If String.IsNullOrEmpty(page) Then Return group
                If String.Equals(page, group, StringComparison.CurrentCultureIgnoreCase) Then Return page
                Return page & " " & ChrW(&HB7) & " " & group
            End Get
        End Property

        Public Property IsOpen As Boolean
            Get
                Return _isOpen
            End Get
            Set(value As Boolean)
                If _isOpen = value Then Return
                _isOpen = value
                RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(NameOf(IsOpen)))
            End Set
        End Property

        Public ReadOnly Property MarkGlyph As String
            Get
                ' A Jump row carries its "opens a window" glyph on the left (Glyph), not here.
                If State = PartState.Broken Then Return "status.error"
                If State = PartState.Restricted Then Return "status.locked"
                Return Nothing
            End Get
        End Property

        Public ReadOnly Property RowToolTip As String
            Get
                If Kind = RailRowKind.Jump Then Return Tip
                If Kind = RailRowKind.Hit AndAlso Hit IsNot Nothing Then Return Hit.Reason
                If State = PartState.Broken OrElse State = PartState.Restricted Then Return Reason
                Return Nothing
            End Get
        End Property

        Public ReadOnly Property Signature As String
            Get
                Return String.Concat(
                    CInt(Kind).ToString(Globalization.CultureInfo.InvariantCulture), "|",
                    Id, "|",
                    Caption, "|",
                    If(Glyph, ""), "|",
                    If(IdentityInk, ""), "|",
                    CInt(State).ToString(Globalization.CultureInfo.InvariantCulture), "|",
                    If(Badge, ""), "|",
                    CInt(BadgeTone).ToString(Globalization.CultureInfo.InvariantCulture), "|",
                    If(Tip, ""), "|",
                    If(IsCollapsible, "1", "0"),
                    If(IsExpanded, "1", "0"),
                    If(IsIndented, "1", "0"), "|",
                    If(PageIds Is Nothing, "", String.Join(",", PageIds)))
            End Get
        End Property

        Public Event PropertyChanged As PropertyChangedEventHandler Implements INotifyPropertyChanged.PropertyChanged

    End Class

End Namespace
