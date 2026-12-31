Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports System.Windows.Documents
Imports System.Windows.Media
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows

Namespace Probe

    Friend NotInheritable Class GeometryRules

        Private Sub New()
        End Sub

        Friend Shared Sub Clipped(walk As ProbeWalk, sink As ProbeSink, options As ProbeOptions)
            For Each e As ProbeElement In walk.Elements
                If Not e.HasContent Then Continue For
                Dim b As Rect = e.Bounds
                Dim c As Rect = e.ClipRect
                If c.IsEmpty Then Continue For
                If IsWhollyOutsideVirtualizingViewport(e) Then Continue For

                Dim t As Double = options.Tolerance
                Dim cutX As Boolean = b.Left < c.Left - t OrElse b.Right > c.Right + t
                Dim cutY As Boolean = b.Top < c.Top - t OrElse b.Bottom > c.Bottom + t
                If e.ScrollsX Then cutX = False
                If e.ScrollsY Then cutY = False
                If cutX OrElse cutY Then
                    sink.Add(FaultCode.F1, e, String.Format(CultureInfo.InvariantCulture,
                        "bounds {0:0.#},{1:0.#} {2:0.#}x{3:0.#} leave the visible area {4:0.#},{5:0.#} {6:0.#}x{7:0.#}",
                        b.X, b.Y, b.Width, b.Height, c.X, c.Y, c.Width, c.Height))
                End If
            Next
        End Sub

        ''' <summary>The size the runs of a line want when laid out the way the line itself draws them.</summary>
        Private Shared Function MeasureRuns(source As TextBlock, width As Double, dpi As Double) As Size
            Dim copy As New TextBlock With {
                .FontFamily = source.FontFamily, .FontStyle = source.FontStyle, .FontWeight = source.FontWeight,
                .FontStretch = source.FontStretch, .FontSize = source.FontSize, .Language = source.Language,
                .FlowDirection = source.FlowDirection, .TextWrapping = source.TextWrapping,
                .UseLayoutRounding = source.UseLayoutRounding}
            TextOptions.SetTextFormattingMode(copy, TextOptions.GetTextFormattingMode(source))
            VisualTreeHelper.SetRootDpi(copy, New DpiScale(dpi, dpi))
            For Each r As Run In source.Inlines.OfType(Of Run)()
                Dim run As New Run(r.Text)
                Dim own As Object = r.ReadLocalValue(Inline.FlowDirectionProperty)
                If own IsNot DependencyProperty.UnsetValue Then run.FlowDirection = r.FlowDirection
                copy.Inlines.Add(run)
            Next
            copy.Measure(New Size(width, Double.PositiveInfinity))
            Return copy.DesiredSize
        End Function

        Friend Shared Sub CutText(stage As ProbeStage, walk As ProbeWalk, sink As ProbeSink, options As ProbeOptions)
            Dim t As Double = options.Tolerance
            Dim dpi As Double = stage.Scene.Dpi
            Dim culture As CultureInfo = If(stage.Host.UiCulture, CultureInfo.InvariantCulture)

            For Each e As ProbeElement In walk.Elements
                If (e.Allow And ProbeAllow.Trim) <> 0 Then Continue For
                If IsInsideTextInput(e) Then Continue For

                Dim tb As TextBlock = TryCast(e.Element, TextBlock)
                If tb Is Nothing Then Continue For
                Dim text As String = Host.KitBidi.ShownText(tb)   ' a marked line is drawn as runs
                If String.IsNullOrEmpty(text) Then Continue For
                If IsInsideAccessText(e) Then Continue For

                Dim visW As Double = tb.ActualWidth
                Dim visH As Double = tb.ActualHeight
                Dim clipGeo As Geometry = LayoutInformation.GetLayoutClip(tb)
                If clipGeo IsNot Nothing AndAlso Not clipGeo.Bounds.IsEmpty Then
                    visW = Math.Min(visW, clipGeo.Bounds.Width)
                    visH = Math.Min(visH, clipGeo.Bounds.Height)
                End If
                If Not Double.IsNaN(tb.Width) AndAlso tb.Width > 0.0 Then
                    visW = Math.Min(visW, tb.Width)
                End If
                Dim innerW As Double = Math.Max(0.0, visW - tb.Padding.Left - tb.Padding.Right)
                Dim innerH As Double = Math.Max(0.0, visH - tb.Padding.Top - tb.Padding.Bottom)
                Dim tf As New Typeface(tb.FontFamily, tb.FontStyle, tb.FontWeight, tb.FontStretch)
                Dim mode As TextFormattingMode = TextOptions.GetTextFormattingMode(tb)
                Dim tbCulture As CultureInfo = ResolveCulture(tb, culture)
                Dim numSub As New NumberSubstitution(
                    NumberSubstitution.GetCultureSource(tb),
                    NumberSubstitution.GetCultureOverride(tb),
                    NumberSubstitution.GetSubstitution(tb))
                Dim ft As New FormattedText(text, tbCulture, tb.FlowDirection, tf, tb.FontSize, Brushes.Black, numSub, mode, dpi)

                ' A right-to-left line with digits, or one split into runs of their own direction, is drawn wider or
                ' narrower than FormattedText says: measure it with the element that draws it.
                Dim asRuns As Boolean = tb.FlowDirection = FlowDirection.RightToLeft AndAlso
                    tb.Inlines.Count > 0 AndAlso tb.Inlines.All(Function(i) TypeOf i Is Run)

                If tb.TextWrapping = TextWrapping.NoWrap Then
                    Dim neededW As Double = ft.Width
                    If tb.TextTrimming = TextTrimming.None AndAlso Double.IsNaN(tb.Width) AndAlso
                       Double.IsInfinity(tb.MaxWidth) AndAlso clipGeo Is Nothing AndAlso tb.DesiredSize.Width > 0.0 Then
                        neededW = Math.Min(neededW, Math.Max(0.0, tb.DesiredSize.Width - tb.Padding.Left - tb.Padding.Right))
                    End If
                    If asRuns AndAlso neededW > innerW + t Then
                        neededW = Math.Min(neededW, MeasureRuns(tb, Double.PositiveInfinity, dpi).Width)
                    End If
                    If neededW > innerW + t Then
                        sink.Add(FaultCode.F2, e, String.Format(CultureInfo.InvariantCulture,
                            "text needs {0:0.#} of {1:0.#} units", neededW, innerW))
                    End If
                Else
                    If innerW > 0.0 Then
                        ft.MaxTextWidth = innerW + t
                    End If
                    Dim neededH As Double = ft.Height
                    If asRuns AndAlso innerW > 0.0 AndAlso neededH > innerH + t Then
                        neededH = Math.Min(neededH, MeasureRuns(tb, innerW + t, dpi).Height)
                    End If
                    If neededH > innerH + t Then
                        sink.Add(FaultCode.F2, e, String.Format(CultureInfo.InvariantCulture,
                            "wrapped text needs height {0:0.#} of {1:0.#} units", neededH, innerH))
                    End If
                End If
            Next

            For Each e As ProbeElement In walk.Elements
                If (e.Allow And ProbeAllow.Trim) <> 0 Then Continue For
                Dim at As AccessText = TryCast(e.Element, AccessText)
                If at Is Nothing OrElse String.IsNullOrEmpty(at.Text) Then Continue For
                Dim plain As String = Host.KitText.PlainText(at.Text)
                If String.IsNullOrEmpty(plain) Then Continue For
                Dim tf As New Typeface(at.FontFamily, at.FontStyle, at.FontWeight, at.FontStretch)
                Dim mode As TextFormattingMode = TextOptions.GetTextFormattingMode(at)
                Dim ft As New FormattedText(plain, culture, at.FlowDirection, tf, at.FontSize, Brushes.Black, Nothing, mode, dpi)
                If at.TextWrapping = TextWrapping.NoWrap Then
                    If ft.Width > at.ActualWidth + t Then
                        sink.Add(FaultCode.F2, e, String.Format(CultureInfo.InvariantCulture,
                            "access text needs {0:0.#} of {1:0.#} units", ft.Width, at.ActualWidth))
                    End If
                Else
                    If at.ActualWidth > 0.0 Then ft.MaxTextWidth = at.ActualWidth + t
                    If ft.Height > at.ActualHeight + t Then
                        sink.Add(FaultCode.F2, e, String.Format(CultureInfo.InvariantCulture,
                            "wrapped access text needs height {0:0.#} of {1:0.#} units", ft.Height, at.ActualHeight))
                    End If
                End If
            Next
        End Sub

        Friend Shared Sub Overlap(walk As ProbeWalk, sink As ProbeSink, options As ProbeOptions)
            Dim t As Double = options.Tolerance

            ' (1) Pairs of HasContent elements sharing the same nearest ancestor with an automation id
            Dim contentByAncestor As New Dictionary(Of String, List(Of ProbeElement))(StringComparer.Ordinal)
            For Each e As ProbeElement In walk.Elements
                If Not e.HasContent Then Continue For
                If e.InAdornerOrPopup Then Continue For
                If (e.Allow And ProbeAllow.Overlap) <> 0 Then Continue For
                Dim key As String = If(e.NearestAncestorId, "")
                Dim grp As List(Of ProbeElement) = Nothing
                If Not contentByAncestor.TryGetValue(key, grp) Then
                    grp = New List(Of ProbeElement)()
                    contentByAncestor(key) = grp
                End If
                grp.Add(e)
            Next

            For Each grp As List(Of ProbeElement) In contentByAncestor.Values
                CheckOverlapGroup(grp, t, sink)
            Next

            ' (2) Pairs of elements with automation ids under the same Panel
            Dim rowsByPanel As New Dictionary(Of Panel, List(Of ProbeElement))()
            For Each e As ProbeElement In walk.Elements
                If Not e.HasOwnAutomationId Then Continue For
                If e.InAdornerOrPopup Then Continue For
                If (e.Allow And ProbeAllow.Overlap) <> 0 Then Continue For
                Dim p = TryCast(VisualTreeHelper.GetParent(e.Element), Panel)
                If p Is Nothing Then Continue For
                Dim grp As List(Of ProbeElement) = Nothing
                If Not rowsByPanel.TryGetValue(p, grp) Then
                    grp = New List(Of ProbeElement)()
                    rowsByPanel(p) = grp
                End If
                grp.Add(e)
            Next

            For Each grp As List(Of ProbeElement) In rowsByPanel.Values
                CheckOverlapGroup(grp, t, sink)
            Next
        End Sub

        Friend Shared Sub Blank(stage As ProbeStage, walk As ProbeWalk, sink As ProbeSink, options As ProbeOptions)
            ' (1) PageBody holds no HasContent element
            Dim hasAnyContent As Boolean = False
            For Each e As ProbeElement In walk.Elements
                If Not e.HasContent Then Continue For
                If IsDescendantOrSelf(e.Element, stage.PageBody) Then
                    hasAnyContent = True
                    Exit For
                End If
            Next

            If Not hasAnyContent Then
                sink.Add(FaultCode.F7, stage.PageId, "page body has no visible content")
                Return
            End If

            ' (2) Open groups on a SettingsPage
            Dim sp = TryCast(stage.ContentSpec, SettingsPage)
            If sp Is Nothing Then Return

            Dim groupBlocks = ProbeStage.FindAllVisuals(Of GroupBlock)(stage.PageBody)
            Dim firstTop As Double = Double.PositiveInfinity
            Dim lastBottom As Double = Double.NegativeInfinity

            For Each gb As GroupBlock In groupBlocks
                If gb.Visibility <> Visibility.Visible OrElse gb.ActualHeight <= 0 Then Continue For
                Dim gm = gb.Model
                If gm Is Nothing OrElse Not gm.IsShown Then Continue For

                Dim pe = walk.Elements.FirstOrDefault(Function(x) Object.ReferenceEquals(x.Element, gb))
                If pe IsNot Nothing Then
                    firstTop = Math.Min(firstTop, pe.Bounds.Top)
                    lastBottom = Math.Max(lastBottom, pe.Bounds.Bottom)
                End If

                If gm.IsOpen AndAlso gm.AreRowsDrawn Then
                    Dim visibleRows As Integer = 0
                    For Each sr As SettingRow In ProbeStage.FindAllVisuals(Of SettingRow)(gb)
                        If sr.Visibility = Visibility.Visible AndAlso sr.ActualHeight > 0 Then
                            visibleRows += 1
                        End If
                    Next
                    If visibleRows = 0 AndAlso gm.Commands.Count = 0 Then
                        sink.Add(FaultCode.F7, gm.Id, "open group has no visible row")
                    End If
                End If
            Next

            ' (3) Sparse page rule: SettingsPage at Size = "default" and State = "expanded"
            Dim state As String = If(stage.Scene.State, "default")
            Dim isSparseExemptState As Boolean = String.Equals(state, "empty", StringComparison.Ordinal) OrElse
                                                 String.Equals(state, "loading", StringComparison.Ordinal) OrElse
                                                 String.Equals(state, "failed", StringComparison.Ordinal) OrElse
                                                 String.Equals(state, "off", StringComparison.Ordinal) OrElse
                                                 String.Equals(state, "broken", StringComparison.Ordinal)

            If Not isSparseExemptState AndAlso
               String.Equals(stage.Scene.Size, "default", StringComparison.OrdinalIgnoreCase) AndAlso
               String.Equals(state, "expanded", StringComparison.Ordinal) AndAlso
               stage.PageBody.ActualHeight > 0 AndAlso
               Not Double.IsInfinity(firstTop) AndAlso Not Double.IsInfinity(lastBottom) Then
                Dim covered As Double = Math.Max(0.0, lastBottom - firstTop)
                Dim required As Double = stage.PageBody.ActualHeight * options.BlankShare
                If covered < required - options.Tolerance Then
                    sink.Add(FaultCode.F7, stage.PageId, String.Format(CultureInfo.InvariantCulture,
                        "content height {0:0.#} is under {1:0.#} of page body {2:0.#}",
                        covered, required, stage.PageBody.ActualHeight))
                End If
            End If
        End Sub

        Private Shared Sub CheckOverlapGroup(grp As List(Of ProbeElement), tolerance As Double, sink As ProbeSink)
            If grp.Count < 2 Then Return
            For i As Integer = 0 To grp.Count - 2
                Dim a As ProbeElement = grp(i)
                Dim ra As Rect = Rect.Intersect(a.Bounds, a.ClipRect)
                If ra.IsEmpty OrElse ra.Width <= 0 OrElse ra.Height <= 0 Then Continue For
                For j As Integer = i + 1 To grp.Count - 1
                    Dim b As ProbeElement = grp(j)
                    If IsAncestorOf(a, b) OrElse IsAncestorOf(b, a) Then Continue For
                    If a.Element.TemplatedParent IsNot Nothing AndAlso
                       Object.ReferenceEquals(a.Element.TemplatedParent, b.Element.TemplatedParent) Then
                        Continue For
                    End If
                    Dim rb As Rect = Rect.Intersect(b.Bounds, b.ClipRect)
                    If rb.IsEmpty OrElse rb.Width <= 0 OrElse rb.Height <= 0 Then Continue For
                    Dim inter As Rect = Rect.Intersect(ra, rb)
                    If Not inter.IsEmpty AndAlso inter.Width > tolerance AndAlso inter.Height > tolerance Then
                        sink.Add(FaultCode.F3, a, String.Format(CultureInfo.InvariantCulture,
                            "overlaps {0} by {1:0.#}x{2:0.#}", b.Id, inter.Width, inter.Height))
                    End If
                Next
            Next
        End Sub

        Private Shared Function IsAncestorOf(maybeAncestor As ProbeElement, node As ProbeElement) As Boolean
            Dim cur As ProbeElement = node.Parent
            While cur IsNot Nothing
                If Object.ReferenceEquals(cur, maybeAncestor) Then Return True
                cur = cur.Parent
            End While
            Return False
        End Function

        Private Shared Function IsDescendantOrSelf(node As DependencyObject, ancestor As DependencyObject) As Boolean
            Dim cur As DependencyObject = node
            While cur IsNot Nothing
                If Object.ReferenceEquals(cur, ancestor) Then Return True
                cur = VisualTreeHelper.GetParent(cur)
            End While
            Return False
        End Function

        Private Shared Function IsInsideTextInput(e As ProbeElement) As Boolean
            Dim cur As ProbeElement = e.Parent
            While cur IsNot Nothing
                If TypeOf cur.Element Is TextBoxBase OrElse TypeOf cur.Element Is PasswordBox Then Return True
                cur = cur.Parent
            End While
            Return False
        End Function

        Private Shared Function IsInsideAccessText(e As ProbeElement) As Boolean
            Dim cur As ProbeElement = e.Parent
            While cur IsNot Nothing
                If TypeOf cur.Element Is AccessText Then Return True
                cur = cur.Parent
            End While
            Return False
        End Function

        Private Shared Function IsWhollyOutsideVirtualizingViewport(e As ProbeElement) As Boolean
            Dim cur As ProbeElement = e.Parent
            Dim inVirtual As Boolean = False
            While cur IsNot Nothing
                If TypeOf cur.Element Is VirtualizingPanel Then
                    inVirtual = True
                    Exit While
                End If
                cur = cur.Parent
            End While
            If Not inVirtual Then Return False
            Dim inter As Rect = Rect.Intersect(e.Bounds, e.ClipRect)
            Return inter.IsEmpty OrElse inter.Width <= 0 OrElse inter.Height <= 0
        End Function

        Private Shared Function ResolveCulture(el As FrameworkElement, fallback As CultureInfo) As CultureInfo
            Try
                If el.Language IsNot Nothing Then
                    Dim c As CultureInfo = el.Language.GetSpecificCulture()
                    If c IsNot Nothing Then Return c
                End If
            Catch
            End Try
            Return fallback
        End Function

    End Class

End Namespace
