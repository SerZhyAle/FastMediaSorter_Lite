Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Media
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Host
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model

Namespace Probe

    ''' <summary>One column as the list laid it out.</summary>
    Friend Structure ProbeColumn
        Friend Id As String
        Friend Width As Double
        Friend ContentWidth As Double
        Friend Trim As Boolean
    End Structure

    ''' <summary>What a list tells the probe about itself.</summary>
    Friend Interface IProbeList
        ReadOnly Property ProbeId As String
        ReadOnly Property ProbePresentation As ListPresentation
        ReadOnly Property ProbeSizing As ColumnSizing
        ReadOnly Property ProbeFitsRows As Boolean
        ReadOnly Property ProbeRowCount As Integer
        ReadOnly Property ProbeMaxRows As Integer
        ReadOnly Property ProbeRowHeight As Double
        ReadOnly Property ProbeHeaderHeight As Double
        ReadOnly Property ProbeViewportWidth As Double
        ''' <summary>The natural height of the empty-state message the list shows instead of rows; 0 when it shows none.</summary>
        ReadOnly Property ProbeStateHeight As Double
        Function ProbeColumns() As IReadOnlyList(Of ProbeColumn)
    End Interface

    Friend NotInheritable Class ListRules

        Private Sub New()
        End Sub

        Friend Shared Function ListsOf(walk As ProbeWalk, metrics As KitMetrics) As List(Of Tuple(Of ProbeElement, IProbeList))
            Dim result As New List(Of Tuple(Of ProbeElement, IProbeList))()
            For Each e As ProbeElement In walk.Elements
                Dim direct = TryCast(e.Element, IProbeList)
                If direct IsNot Nothing Then
                    result.Add(Tuple.Create(e, direct))
                    Continue For
                End If
                Dim kl = TryCast(e.Element, KitList)
                If kl IsNot Nothing Then
                    result.Add(Tuple.Create(e, DirectCast(New KitListProbe(kl, metrics), IProbeList)))
                End If
            Next
            Return result
        End Function

        Friend Shared Sub HorizontalScroll(stage As ProbeStage, walk As ProbeWalk, sink As ProbeSink,
                                           options As ProbeOptions, lists As List(Of Tuple(Of ProbeElement, IProbeList)))
            Dim t As Double = options.Tolerance
            Dim isWideScene As Boolean = String.Equals(stage.Scene.State, "columns:wide", StringComparison.Ordinal)

            For Each e As ProbeElement In walk.Elements
                Dim sv = TryCast(e.Element, ScrollViewer)
                If sv Is Nothing Then Continue For
                If (e.Allow And ProbeAllow.HScroll) <> 0 Then Continue For
                If sv.ViewportWidth <= 0.0 Then Continue For
                If sv.ExtentWidth <= sv.ViewportWidth + t Then Continue For
                If IsOwnTextScroll(sv) Then Continue For

                Dim ownerList As IProbeList = FindOwningList(e, lists)
                If ownerList IsNot Nothing Then
                    If ownerList.ProbePresentation = ListPresentation.Compact Then Continue For
                    If ownerList.ProbeSizing = ColumnSizing.User AndAlso isWideScene Then Continue For
                End If

                sink.Add(FaultCode.F4, e, String.Format(CultureInfo.InvariantCulture,
                    "horizontal scroll extent {0:0.#} exceeds viewport {1:0.#}",
                    sv.ExtentWidth, sv.ViewportWidth))
            Next
        End Sub

        ''' <summary>KIT_API 7.4, F4: the content host of a text box that draws no horizontal bar scrolls the box's own
        ''' value with the caret; nothing is cut, so it is not a fault. A drawn bar still is.</summary>
        Friend Shared Function IsOwnTextScroll(sv As ScrollViewer) As Boolean
            Dim owner As DependencyObject = sv.TemplatedParent
            If Not (TypeOf owner Is Primitives.TextBoxBase OrElse TypeOf owner Is PasswordBox) Then Return False
            Return sv.ComputedHorizontalScrollBarVisibility <> Visibility.Visible
        End Function

        Friend Shared Sub CutColumns(stage As ProbeStage, walk As ProbeWalk, sink As ProbeSink,
                                     options As ProbeOptions, lists As List(Of Tuple(Of ProbeElement, IProbeList)),
                                     cachedColumns As Dictionary(Of IProbeList, IReadOnlyList(Of ProbeColumn)))
            Dim t As Double = options.Tolerance
            Dim isWideScene As Boolean = String.Equals(stage.Scene.State, "columns:wide", StringComparison.Ordinal)

            For Each pair In lists
                Dim el As ProbeElement = pair.Item1
                Dim lst As IProbeList = pair.Item2
                If lst.ProbePresentation <> ListPresentation.Details Then Continue For

                Dim cols As IReadOnlyList(Of ProbeColumn) = Nothing
                If Not cachedColumns.TryGetValue(lst, cols) Then
                    cols = If(lst.ProbeColumns(), Array.Empty(Of ProbeColumn)())
                    cachedColumns(lst) = cols
                End If
                If cols.Count = 0 Then Continue For

                Dim sumW As Double = 0.0
                For Each col As ProbeColumn In cols
                    sumW += col.Width
                Next
                Dim vp As Double = lst.ProbeViewportWidth
                Dim free As Double = vp - sumW
                Dim id As String = If(String.IsNullOrEmpty(lst.ProbeId), el.Id, lst.ProbeId)

                If lst.ProbeSizing = ColumnSizing.User AndAlso isWideScene Then
                    For Each col As ProbeColumn In cols
                        If Not col.Trim AndAlso col.Width < col.ContentWidth - t Then
                            sink.Add(FaultCode.F5, id, String.Format(CultureInfo.InvariantCulture,
                                "column {0} is cut by {1:0.#}", col.Id, col.ContentWidth - col.Width))
                        End If
                    Next
                Else
                    Dim reportedCut As Boolean = False
                    If free > t Then
                        For Each col As ProbeColumn In cols
                            If Not col.Trim AndAlso col.Width < col.ContentWidth - t Then
                                sink.Add(FaultCode.F5, id, String.Format(CultureInfo.InvariantCulture,
                                    "column {0} is cut by {1:0.#} while {2:0.#} is free",
                                    col.Id, col.ContentWidth - col.Width, free))
                                reportedCut = True
                            End If
                        Next
                        If Not reportedCut Then
                            sink.Add(FaultCode.F5, id, String.Format(CultureInfo.InvariantCulture,
                                "blank band of {0:0.#} after the last column", free))
                        End If
                    End If
                End If
            Next
        End Sub

        Friend Shared Sub Stretched(stage As ProbeStage, walk As ProbeWalk, sink As ProbeSink,
                                    options As ProbeOptions, lists As List(Of Tuple(Of ProbeElement, IProbeList)))
            Dim t As Double = options.Tolerance
            Dim border As Double = stage.Host.Metrics().Border
            ' A fitted list measures itself on the scene's device grid (KitList.MeasureOverride rounds
            ' the border and the row height to whole device pixels and ceils the total), so the expected
            ' maximum is computed on the same grid: raw DIP arithmetic faults a list whose 1-unit border
            ' rounded one device pixel up at a fractional scale (150 %).
            Dim dpi As Double = stage.Scene.Dpi
            If dpi <= 0.0 Then dpi = 1.0
            Dim roundedBorder As Double = Math.Round(border * dpi, MidpointRounding.AwayFromZero) / dpi

            For Each pair In lists
                Dim el As ProbeElement = pair.Item1
                Dim lst As IProbeList = pair.Item2
                If Not lst.ProbeFitsRows Then Continue For

                Dim rows As Integer = Math.Max(1, lst.ProbeRowCount)
                If lst.ProbeMaxRows > 0 Then
                    rows = Math.Min(rows, lst.ProbeMaxRows)
                End If
                Dim kitList = TryCast(el.Element, KitList)
                Dim rowsHeight As Double
                If kitList IsNot Nothing AndAlso lst.ProbeRowCount > 0 Then
                    rowsHeight = kitList.TotalVisibleRowsHeight(rows, dpi)
                Else
                    Dim roundedRow As Double = Math.Round(lst.ProbeRowHeight * dpi, MidpointRounding.AwayFromZero) / dpi
                    rowsHeight = rows * roundedRow
                End If
                Dim expectedMax As Double = lst.ProbeHeaderHeight + rowsHeight + (2.0 * roundedBorder)
                expectedMax = Math.Ceiling(expectedMax * dpi) / dpi
                ' A list with no rows may be as tall as the message it shows instead, never taller.
                If lst.ProbeRowCount = 0 Then expectedMax = Math.Max(expectedMax, lst.ProbeStateHeight)
                If el.Element.ActualHeight > expectedMax + t Then
                    Dim id As String = If(String.IsNullOrEmpty(lst.ProbeId), el.Id, lst.ProbeId)
                    sink.Add(FaultCode.F6, id, String.Format(CultureInfo.InvariantCulture,
                        "list height {0:0.#} exceeds rows height {1:0.#}",
                        el.Element.ActualHeight, expectedMax))
                End If
            Next
        End Sub

        Friend Shared Function IsTrimCell(element As DependencyObject,
                                          lists As List(Of Tuple(Of ProbeElement, IProbeList)),
                                          cachedColumns As Dictionary(Of IProbeList, IReadOnlyList(Of ProbeColumn))) As Boolean
            If element Is Nothing Then Return False
            Dim cur As DependencyObject = element
            Dim prev As DependencyObject = Nothing
            While cur IsNot Nothing
                Dim gvrp = TryCast(cur, GridViewRowPresenter)
                If gvrp IsNot Nothing AndAlso prev IsNot Nothing Then
                    Dim colIdx As Integer = ChildIndexOf(gvrp, prev)
                    Return IsColumnTrimmedAt(gvrp, colIdx, lists, cachedColumns)
                End If
                Dim krp = TryCast(cur, KitRowPresenter)
                If krp IsNot Nothing AndAlso prev IsNot Nothing Then
                    Dim colIdx As Integer = ChildIndexOf(krp, prev)
                    If krp.Layout IsNot Nothing AndAlso krp.Layout.HasCheckColumn Then
                        colIdx -= 1
                    End If
                    Return IsColumnTrimmedAt(krp, colIdx, lists, cachedColumns)
                End If
                prev = cur
                cur = VisualTreeHelper.GetParent(cur)
            End While
            Return False
        End Function

        Private Shared Function IsColumnTrimmedAt(presenter As DependencyObject, colIdx As Integer,
                                                  lists As List(Of Tuple(Of ProbeElement, IProbeList)),
                                                  cachedColumns As Dictionary(Of IProbeList, IReadOnlyList(Of ProbeColumn))) As Boolean
            If colIdx < 0 Then Return False
            Dim cur As DependencyObject = presenter
            While cur IsNot Nothing
                For Each pair In lists
                    If Object.ReferenceEquals(pair.Item1.Element, cur) Then
                        Dim cols As IReadOnlyList(Of ProbeColumn) = Nothing
                        If Not cachedColumns.TryGetValue(pair.Item2, cols) Then
                            cols = If(pair.Item2.ProbeColumns(), Array.Empty(Of ProbeColumn)())
                            cachedColumns(pair.Item2) = cols
                        End If
                        If colIdx < cols.Count Then Return cols(colIdx).Trim
                        Return False
                    End If
                Next
                cur = VisualTreeHelper.GetParent(cur)
            End While
            Return False
        End Function

        Private Shared Function ChildIndexOf(parent As DependencyObject, child As DependencyObject) As Integer
            Dim n As Integer = VisualTreeHelper.GetChildrenCount(parent)
            For i As Integer = 0 To n - 1
                If Object.ReferenceEquals(VisualTreeHelper.GetChild(parent, i), child) Then Return i
            Next
            Return -1
        End Function

        Private Shared Function FindOwningList(e As ProbeElement, lists As List(Of Tuple(Of ProbeElement, IProbeList))) As IProbeList
            Dim cur As ProbeElement = e.Parent
            While cur IsNot Nothing
                For Each pair In lists
                    If Object.ReferenceEquals(pair.Item1.Element, cur.Element) Then Return pair.Item2
                Next
                cur = cur.Parent
            End While
            Return Nothing
        End Function

    End Class

    ''' <summary>Reads a real KitList for the layout probe.</summary>
    Friend NotInheritable Class KitListProbe
        Implements IProbeList

        Private ReadOnly _list As KitList
        Private ReadOnly _metrics As KitMetrics

        Friend Sub New(list As KitList, metrics As KitMetrics)
            ArgumentNullException.ThrowIfNull(list)
            _list = list
            _metrics = If(metrics, KitMetrics.ForProfile(KitProfile.Compact, 1.0))
        End Sub

        Public ReadOnly Property ProbeId As String Implements IProbeList.ProbeId
            Get
                Dim autoId = AutomationProperties.GetAutomationId(_list)
                Return If(String.IsNullOrEmpty(autoId), _list.ProbeId, autoId)
            End Get
        End Property

        Public ReadOnly Property ProbePresentation As ListPresentation Implements IProbeList.ProbePresentation
            Get
                Return _list.ProbePresentation
            End Get
        End Property

        Public ReadOnly Property ProbeSizing As ColumnSizing Implements IProbeList.ProbeSizing
            Get
                Return _list.ProbeSizing
            End Get
        End Property

        Public ReadOnly Property ProbeFitsRows As Boolean Implements IProbeList.ProbeFitsRows
            Get
                Return _list.ProbeFitsRows
            End Get
        End Property

        Public ReadOnly Property ProbeRowCount As Integer Implements IProbeList.ProbeRowCount
            Get
                Return _list.ProbeRowCount
            End Get
        End Property

        Public ReadOnly Property ProbeMaxRows As Integer Implements IProbeList.ProbeMaxRows
            Get
                Return _list.ProbeMaxRows
            End Get
        End Property

        Public ReadOnly Property ProbeRowHeight As Double Implements IProbeList.ProbeRowHeight
            Get
                Return _list.ProbeRowHeight
            End Get
        End Property

        Public ReadOnly Property ProbeHeaderHeight As Double Implements IProbeList.ProbeHeaderHeight
            Get
                Return _list.ProbeHeaderHeight
            End Get
        End Property

        Public ReadOnly Property ProbeStateHeight As Double Implements IProbeList.ProbeStateHeight
            Get
                Return _list.ProbeStateHeight
            End Get
        End Property

        Public ReadOnly Property ProbeViewportWidth As Double Implements IProbeList.ProbeViewportWidth
            Get
                Dim vp As Double = _list.ProbeViewportWidth
                If _list.Source.HasCheckColumn Then
                    vp = Math.Max(0.0, vp - _metrics.StateColumnWidth)
                End If
                Return vp
            End Get
        End Property

        Public Function ProbeColumns() As IReadOnlyList(Of ProbeColumn) Implements IProbeList.ProbeColumns
            If _list.ProbePresentation <> ListPresentation.Details Then
                Return Array.Empty(Of ProbeColumn)()
            End If
            Dim visCols = _list.VisibleColumns
            Dim widths = _list.ColumnWidths
            Dim result As New List(Of ProbeColumn)()
            If visCols Is Nothing OrElse widths Is Nothing Then Return result

            Dim count As Integer = Math.Min(visCols.Count, widths.Length)
            Dim factor As Double = Math.Max(0.5, _metrics.Factor)
            For i As Integer = 0 To count - 1
                Dim col = visCols(i)
                Dim w = widths(i)
                If w.Left OrElse w.Width <= 0 Then Continue For
                Dim contentW As Double = _list.EstimateColumnContentPixels(col, factor)
                result.Add(New ProbeColumn With {
                    .Id = col.Id,
                    .Width = w.Width,
                    .ContentWidth = contentW,
                    .Trim = (col.Trim = ColumnTrim.End OrElse col.Trim = ColumnTrim.Middle)
                })
            Next
            Return result
        End Function

    End Class

End Namespace
