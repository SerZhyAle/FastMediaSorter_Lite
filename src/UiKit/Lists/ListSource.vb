Imports System.Globalization
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Media
Imports Sza.UiKit.Model

Namespace Lists

    ''' <summary>The untyped description of one column, for the header, the distributor and the chooser.</summary>
    Friend NotInheritable Class ColumnInfo
        Friend ReadOnly Property Id As String
        Friend ReadOnly Property Header As String
        Friend ReadOnly Property MinWidth As Integer
        Friend ReadOnly Property MaxWidth As Integer
        Friend ReadOnly Property Weight As Double
        Friend ReadOnly Property Priority As Integer
        Friend ReadOnly Property DefaultVisible As Boolean
        Friend ReadOnly Property Required As Boolean
        Friend ReadOnly Property Trim As Model.ColumnTrim
        Friend ReadOnly Property MaxLines As Integer
        Friend ReadOnly Property Align As Model.ColumnAlign
        Friend ReadOnly Property Sortable As Boolean
        Friend ReadOnly Property HasEditor As Boolean
        Friend ReadOnly Property HasLazyText As Boolean
        Friend ReadOnly Property HasSecondary As Boolean
        Private Sub New(id As String, header As String, minWidth As Integer,
                        maxWidth As Integer, weight As Double, priority As Integer,
                        defaultVisible As Boolean, required As Boolean, trim As Model.ColumnTrim,
                        maxLines As Integer, align As Model.ColumnAlign, sortable As Boolean,
                        hasEditor As Boolean, hasLazyText As Boolean, hasSecondary As Boolean)
            Me.Id = id
            Me.Header = header
            Me.MinWidth = minWidth
            Me.MaxWidth = maxWidth
            Me.Weight = weight
            Me.Priority = priority
            Me.DefaultVisible = defaultVisible
            Me.Required = required
            Me.Trim = trim
            Me.MaxLines = maxLines
            Me.Align = align
            Me.Sortable = sortable
            Me.HasEditor = hasEditor
            Me.HasLazyText = hasLazyText
            Me.HasSecondary = hasSecondary
        End Sub

        Friend Shared Function FromColumn(Of TRow)(column As ListColumn(Of TRow)) As ColumnInfo
            Return New ColumnInfo(column.Id, column.Header, column.MinWidth, column.MaxWidth,
                                  column.Weight, column.Priority, column.DefaultVisible, column.Required,
                                  column.Trim, column.MaxLines, column.Align, column.Sortable,
                                  column.Editor IsNot Nothing, column.LazyText IsNot Nothing,
                                  column.Secondary IsNot Nothing)
        End Function
    End Class

    ''' <summary>Everything the control asks of a typed list. The only implementation is ListSource(Of TRow).</summary>
    Friend Interface IListSource
        ReadOnly Property Spec As Model.ListSpec
        ReadOnly Property Columns As IReadOnlyList(Of ColumnInfo)
        ReadOnly Property HasCheckColumn As Boolean
        ReadOnly Property IsGrouped As Boolean
        ReadOnly Property FacetIds As IReadOnlyList(Of String)
        Function FacetCaption(facetId As String) As String
        Function FacetChoices(facetId As String) As Model.ChoiceItem()
        ''' <summary>Runs ListSpec.Load off the UI thread and wraps every row. The rows come in Load's order.</summary>
        Function LoadAsync(cancel As CancellationToken) As Task(Of IReadOnlyList(Of KitRow))
        Function SameRow(a As KitRow, b As KitRow) As Boolean
        Function Compare(a As KitRow, b As KitRow, columnId As String, descending As Boolean,
                         culture As System.Globalization.CultureInfo) As Integer
        Function FilterText(row As KitRow) As String
        Function MatchesFacet(row As KitRow, facetId As String, choiceId As String) As Boolean
        Function GroupKeyOf(row As KitRow) As String
        Function GroupCaptionOf(groupKey As String) As String
        Function GroupOrder() As String()
        Sub SetChecked(row As KitRow, value As Boolean)
        Function DetailsOf(row As KitRow) As Model.SettingGroup()
        Function LazyTextAsync(row As KitRow, columnId As String, cancel As CancellationToken) As Task(Of String)
        Function EditorOf(columnId As String) As ICellEdit
        Function ImageAsync(row As KitRow, size As Integer, cancel As CancellationToken) _
            As Task(Of System.Windows.Media.ImageSource)
        Function TileCaptionOf(row As KitRow) As String
        ''' <summary>ListSpec.TileEdge, or the kit's default when the spec declares none.</summary>
        ReadOnly Property TileEdge As Integer
        ''' <summary>True only when the spec declares both DragOut and DropOn (KIT_API.md 4.7.8).</summary>
        ReadOnly Property HasDragDrop As Boolean
        ''' <summary>DragOut over the data rows, in the given order; Nothing when drag and drop is off or no data row is given.</summary>
        Function DragDataOf(rows As IReadOnlyList(Of KitRow)) As System.Windows.IDataObject
        ''' <summary>DropOn for one data row; DropOffer.Refuse when drag and drop is off, for a group row and for no data.</summary>
        Function DropOfferOn(row As KitRow, data As System.Windows.IDataObject) As Model.DropOffer
    End Interface

    Friend NotInheritable Class ListSource(Of TRow)
        Implements IListSource

        Private ReadOnly _spec As ListSpec(Of TRow)
        Private ReadOnly _typedColumns As ListColumn(Of TRow)()
        Private ReadOnly _columnsById As Dictionary(Of String, ListColumn(Of TRow))
        Private ReadOnly _facets As Dictionary(Of String, ListFacet(Of TRow))

        Friend Sub New(spec As ListSpec(Of TRow))
            _spec = spec
            _typedColumns = If(spec.Columns, Array.Empty(Of ListColumn(Of TRow))()).ToArray()
            _columnsById = _typedColumns.ToDictionary(Function(column) column.Id, StringComparer.Ordinal)
            Columns = _typedColumns.Select(Function(column) ColumnInfo.FromColumn(column)).ToArray()
            Dim facets = If(spec.Facets, Array.Empty(Of ListFacet(Of TRow))())
            _facets = facets.ToDictionary(Function(facet) facet.Id, StringComparer.Ordinal)
            FacetIds = facets.Select(Function(facet) facet.Id).ToArray()
        End Sub

        Public ReadOnly Property Spec As ListSpec Implements IListSource.Spec
            Get
                Return _spec
            End Get
        End Property

        Public ReadOnly Property Columns As IReadOnlyList(Of ColumnInfo) Implements IListSource.Columns
        Public ReadOnly Property FacetIds As IReadOnlyList(Of String) Implements IListSource.FacetIds

        Public ReadOnly Property HasCheckColumn As Boolean Implements IListSource.HasCheckColumn
            Get
                Return _spec.Checked IsNot Nothing
            End Get
        End Property

        Public ReadOnly Property IsGrouped As Boolean Implements IListSource.IsGrouped
            Get
                Return _spec.GroupKey IsNot Nothing
            End Get
        End Property

        Public Function FacetCaption(facetId As String) As String Implements IListSource.FacetCaption
            Return _facets(facetId).Caption
        End Function

        Public Function FacetChoices(facetId As String) As ChoiceItem() Implements IListSource.FacetChoices
            Return _facets(facetId).Choices.Invoke()
        End Function

        Public Function LoadAsync(cancel As CancellationToken) As Task(Of IReadOnlyList(Of KitRow)) Implements IListSource.LoadAsync
            Return Task.Run(Function() LoadRowsAsync(cancel), cancel)
        End Function

        Private Async Function LoadRowsAsync(cancel As CancellationToken) As Task(Of IReadOnlyList(Of KitRow))
            Dim rows = Await _spec.Load(cancel).ConfigureAwait(False)
            cancel.ThrowIfCancellationRequested()
            If rows Is Nothing Then Return Array.Empty(Of KitRow)()

            Dim wrapped As New List(Of KitRow)(rows.Count)
            For Each row As TRow In rows
                cancel.ThrowIfCancellationRequested()
                wrapped.Add(Wrap(row, cancel))
            Next
            Return wrapped
        End Function

        Private Function Wrap(row As TRow, cancel As CancellationToken) As KitRow
            Dim tone As Tone = If(_spec.RowTone?.Invoke(row), Tone.Neutral)
            Dim cells As New List(Of KitCell)(_typedColumns.Length)
            For Each column As ListColumn(Of TRow) In _typedColumns
                cancel.ThrowIfCancellationRequested()
                Try
                    Dim text = column.Text(row)
                    Dim secondary = column.Secondary?.Invoke(row)
                    Dim glyph = column.Glyph?.Invoke(row)
                    Dim cellTone = If(column.Tone?.Invoke(row), tone)
                    Dim canEdit = column.Editor IsNot Nothing AndAlso If(column.Editor.CanEdit?.Invoke(row), True)
                    Dim sortKey = column.SortKey?.Invoke(row)
                    cells.Add(New KitCell(column.Id, text, secondary, glyph, cellTone, column.LtrValue, canEdit, sortKey))
                Catch ex As OperationCanceledException When cancel.IsCancellationRequested
                    Throw
                Catch ex As Exception
                    Diagnostics.Trace.TraceError("List {0}, column {1}: {2}", _spec.Id, column.Id, ex.GetType().Name)
                    tone = Tone.Danger
                    cells.Add(New KitCell(column.Id, "", Nothing, Nothing, Tone.Danger, column.LtrValue, False, Nothing))
                End Try
            Next

            Return New KitRow(_spec.Key(row), cells, tone, _spec.Checked?.Invoke(row), row)
        End Function

        Public Function SameRow(a As KitRow, b As KitRow) As Boolean Implements IListSource.SameRow
            Return _spec.Same IsNot Nothing AndAlso _spec.Same(DirectCast(a.Source, TRow), DirectCast(b.Source, TRow))
        End Function

        Public Function Compare(a As KitRow, b As KitRow, columnId As String, descending As Boolean,
                                culture As CultureInfo) As Integer Implements IListSource.Compare
            Dim comparer = _spec.ExternalSort?.Invoke(columnId, descending)
            If comparer IsNot Nothing Then Return comparer.Compare(DirectCast(a.Source, TRow), DirectCast(b.Source, TRow))

            Dim left = a.Cell(columnId)
            Dim right = b.Cell(columnId)
            Dim useSortKey = _columnsById(columnId).SortKey IsNot Nothing
            Dim leftKey As IComparable = If(useSortKey, left.SortKey, left.Text)
            Dim rightKey As IComparable = If(useSortKey, right.SortKey, right.Text)
            If leftKey Is Nothing Then Return If(rightKey Is Nothing, 0, 1)
            If rightKey Is Nothing Then Return -1

            Dim result As Integer
            If useSortKey Then
                result = leftKey.CompareTo(rightKey)
            Else
                result = culture.CompareInfo.Compare(left.Text, right.Text, CompareOptions.IgnoreCase)
            End If

            Return If(descending, -Math.Sign(result), result)
        End Function

        Public Function FilterText(row As KitRow) As String Implements IListSource.FilterText
            If _spec.FilterText IsNot Nothing Then Return _spec.FilterText(DirectCast(row.Source, TRow))
            Return String.Join(" ", row.Cells.Where(Function(cell) _columnsById(cell.ColumnId).DefaultVisible).
                                             SelectMany(Function(cell) {cell.Text, cell.Secondary}))
        End Function

        Public Function MatchesFacet(row As KitRow, facetId As String, choiceId As String) As Boolean Implements IListSource.MatchesFacet
            Return String.IsNullOrEmpty(choiceId) OrElse _facets(facetId).Matches(DirectCast(row.Source, TRow), choiceId)
        End Function

        Public Function GroupKeyOf(row As KitRow) As String Implements IListSource.GroupKeyOf
            Return _spec.GroupKey?.Invoke(DirectCast(row.Source, TRow))
        End Function

        Public Function GroupCaptionOf(groupKey As String) As String Implements IListSource.GroupCaptionOf
            Return If(_spec.GroupCaption?.Invoke(groupKey), groupKey)
        End Function

        Public Function GroupOrder() As String() Implements IListSource.GroupOrder
            Return _spec.GroupOrder?.Invoke()
        End Function

        Public Sub SetChecked(row As KitRow, value As Boolean) Implements IListSource.SetChecked
            If _spec.SetChecked Is Nothing Then Return
            _spec.SetChecked.Invoke(DirectCast(row.Source, TRow), value)
            row.IsChecked = _spec.Checked?.Invoke(DirectCast(row.Source, TRow))
        End Sub

        Public Function DetailsOf(row As KitRow) As SettingGroup() Implements IListSource.DetailsOf
            Return _spec.Details?.Invoke(DirectCast(row.Source, TRow))
        End Function

        Public Function LazyTextAsync(row As KitRow, columnId As String, cancel As CancellationToken) As Task(Of String) Implements IListSource.LazyTextAsync
            Dim column = _columnsById(columnId)
            Return If(column.LazyText?.Invoke(DirectCast(row.Source, TRow), cancel), Task.FromResult(row.Cell(columnId).Text))
        End Function

        Public Function EditorOf(columnId As String) As ICellEdit Implements IListSource.EditorOf
            Dim col As ListColumn(Of TRow) = Nothing
            If Not _columnsById.TryGetValue(columnId, col) OrElse col.Editor Is Nothing Then Return Nothing
            Dim textEd = TryCast(col.Editor, TextCellEditor(Of TRow))
            If textEd IsNot Nothing Then Return New TextCellEditAdapter(textEd)
            Dim choiceEd = TryCast(col.Editor, ChoiceCellEditor(Of TRow))
            If choiceEd IsNot Nothing Then Return New ChoiceCellEditAdapter(choiceEd)
            Dim shortcutEd = TryCast(col.Editor, ShortcutCellEditor(Of TRow))
            If shortcutEd IsNot Nothing Then Return New ShortcutCellEditAdapter(shortcutEd)
            Return Nothing
        End Function

        Private NotInheritable Class TextCellEditAdapter
            Implements ICellEdit
            Private ReadOnly _ed As TextCellEditor(Of TRow)
            Friend Sub New(ed As TextCellEditor(Of TRow))
                _ed = ed
            End Sub
            Public ReadOnly Property Kind As CellEditKind Implements ICellEdit.Kind
                Get
                    Return CellEditKind.Text
                End Get
            End Property
            Public Function CanEdit(row As KitRow) As Boolean Implements ICellEdit.CanEdit
                Return If(_ed.CanEdit?.Invoke(DirectCast(row.Source, TRow)), True)
            End Function
            Public Function DisabledReason(row As KitRow) As String Implements ICellEdit.DisabledReason
                Return _ed.DisabledReason?.Invoke(DirectCast(row.Source, TRow))
            End Function
            Public Function Initial(row As KitRow) As String Implements ICellEdit.Initial
                Return If(_ed.Initial?.Invoke(DirectCast(row.Source, TRow)), "")
            End Function
            Public ReadOnly Property SelectStem As Boolean Implements ICellEdit.SelectStem
                Get
                    Return _ed.SelectStem
                End Get
            End Property
            Public Function Choices(row As KitRow) As ChoiceItem() Implements ICellEdit.Choices
                Return Array.Empty(Of ChoiceItem)()
            End Function
            Public Function Format(chord As KeyChord) As String Implements ICellEdit.Format
                Return Nothing
            End Function
            Public Function Check(row As KitRow, value As String) As String Implements ICellEdit.Check
                Return _ed.Check?.Invoke(DirectCast(row.Source, TRow), value)
            End Function
            Public Function CommitAsync(row As KitRow, value As String) As Task(Of String) Implements ICellEdit.CommitAsync
                Return If(_ed.Commit?.Invoke(DirectCast(row.Source, TRow), value), Task.FromResult(Of String)(Nothing))
            End Function
        End Class

        Private NotInheritable Class ChoiceCellEditAdapter
            Implements ICellEdit
            Private ReadOnly _ed As ChoiceCellEditor(Of TRow)
            Friend Sub New(ed As ChoiceCellEditor(Of TRow))
                _ed = ed
            End Sub
            Public ReadOnly Property Kind As CellEditKind Implements ICellEdit.Kind
                Get
                    Return CellEditKind.Choice
                End Get
            End Property
            Public Function CanEdit(row As KitRow) As Boolean Implements ICellEdit.CanEdit
                Return If(_ed.CanEdit?.Invoke(DirectCast(row.Source, TRow)), True)
            End Function
            Public Function DisabledReason(row As KitRow) As String Implements ICellEdit.DisabledReason
                Return _ed.DisabledReason?.Invoke(DirectCast(row.Source, TRow))
            End Function
            Public Function Initial(row As KitRow) As String Implements ICellEdit.Initial
                Return If(_ed.Selected?.Invoke(DirectCast(row.Source, TRow)), "")
            End Function
            Public ReadOnly Property SelectStem As Boolean Implements ICellEdit.SelectStem
                Get
                    Return False
                End Get
            End Property
            Public Function Choices(row As KitRow) As ChoiceItem() Implements ICellEdit.Choices
                Return If(_ed.Choices?.Invoke(DirectCast(row.Source, TRow)), Array.Empty(Of ChoiceItem)())
            End Function
            Public Function Format(chord As KeyChord) As String Implements ICellEdit.Format
                Return Nothing
            End Function
            Public Function Check(row As KitRow, value As String) As String Implements ICellEdit.Check
                Return Nothing
            End Function
            Public Function CommitAsync(row As KitRow, value As String) As Task(Of String) Implements ICellEdit.CommitAsync
                Return If(_ed.Commit?.Invoke(DirectCast(row.Source, TRow), value), Task.FromResult(Of String)(Nothing))
            End Function
        End Class

        Private NotInheritable Class ShortcutCellEditAdapter
            Implements ICellEdit
            Private ReadOnly _ed As ShortcutCellEditor(Of TRow)
            Friend Sub New(ed As ShortcutCellEditor(Of TRow))
                _ed = ed
            End Sub
            Public ReadOnly Property Kind As CellEditKind Implements ICellEdit.Kind
                Get
                    Return CellEditKind.Shortcut
                End Get
            End Property
            Public Function CanEdit(row As KitRow) As Boolean Implements ICellEdit.CanEdit
                Return If(_ed.CanEdit?.Invoke(DirectCast(row.Source, TRow)), True)
            End Function
            Public Function DisabledReason(row As KitRow) As String Implements ICellEdit.DisabledReason
                Return _ed.DisabledReason?.Invoke(DirectCast(row.Source, TRow))
            End Function
            Public Function Initial(row As KitRow) As String Implements ICellEdit.Initial
                Return ""
            End Function
            Public ReadOnly Property SelectStem As Boolean Implements ICellEdit.SelectStem
                Get
                    Return False
                End Get
            End Property
            Public Function Choices(row As KitRow) As ChoiceItem() Implements ICellEdit.Choices
                Return Array.Empty(Of ChoiceItem)()
            End Function
            Public Function Format(chord As KeyChord) As String Implements ICellEdit.Format
                Return _ed.Format?.Invoke(chord)
            End Function
            Public Function Check(row As KitRow, value As String) As String Implements ICellEdit.Check
                Return _ed.Check?.Invoke(DirectCast(row.Source, TRow), value)
            End Function
            Public Function CommitAsync(row As KitRow, value As String) As Task(Of String) Implements ICellEdit.CommitAsync
                Return If(_ed.Commit?.Invoke(DirectCast(row.Source, TRow), value), Task.FromResult(Of String)(Nothing))
            End Function
        End Class

        Public Function ImageAsync(row As KitRow, size As Integer, cancel As CancellationToken) As Task(Of ImageSource) Implements IListSource.ImageAsync
            Return If(_spec.Image?.Invoke(DirectCast(row.Source, TRow), size, cancel), Task.FromResult(Of ImageSource)(Nothing))
        End Function

        Public Function TileCaptionOf(row As KitRow) As String Implements IListSource.TileCaptionOf
            If _spec.TileCaption IsNot Nothing Then Return _spec.TileCaption(DirectCast(row.Source, TRow))
            Return row.Cells.FirstOrDefault()?.Text
        End Function

        Public ReadOnly Property TileEdge As Integer Implements IListSource.TileEdge
            Get
                If _spec.TileEdge Is Nothing Then Return ListLayoutSnapshot.DefaultTileEdge
                Return Math.Max(16, _spec.TileEdge.Invoke())
            End Get
        End Property

        Public ReadOnly Property HasDragDrop As Boolean Implements IListSource.HasDragDrop
            Get
                Return _spec.DragOut IsNot Nothing AndAlso _spec.DropOn IsNot Nothing
            End Get
        End Property

        Public Function DragDataOf(rows As IReadOnlyList(Of KitRow)) As System.Windows.IDataObject Implements IListSource.DragDataOf
            If Not HasDragDrop OrElse rows Is Nothing Then Return Nothing
            Dim typed As TRow() = rows.Where(Function(row) row IsNot Nothing AndAlso Not row.IsGroup).
                                       Select(Function(row) DirectCast(row.Source, TRow)).ToArray()
            If typed.Length = 0 Then Return Nothing
            Return _spec.DragOut(typed)
        End Function

        Public Function DropOfferOn(row As KitRow, data As System.Windows.IDataObject) As DropOffer Implements IListSource.DropOfferOn
            If Not HasDragDrop OrElse row Is Nothing OrElse row.IsGroup OrElse data Is Nothing Then Return DropOffer.Refuse
            Return If(_spec.DropOn(DirectCast(row.Source, TRow), data), DropOffer.Refuse)
        End Function
    End Class

End Namespace
