Option Strict On

Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports System.Windows.Media
Imports Fms.UiKit.Glyphs

Friend NotInheritable Class SpikeProbe

    Private Sub New()
    End Sub

    Friend Shared Function Walk(root As FrameworkElement, scale As Double) As List(Of String)
        Dim faults As New List(Of String)()
        If root Is Nothing Then Return faults
        Dim s As Double = Math.Max(0.5, scale)
        Visit(root, root, "root", s, faults)
        Return faults
    End Function

    Private Shared Sub Visit(node As DependencyObject, root As FrameworkElement, path As String, scale As Double, faults As List(Of String))
        If node Is Nothing Then Return

        Dim fe As FrameworkElement = TryCast(node, FrameworkElement)
        If fe IsNot Nothing AndAlso fe.Visibility <> Visibility.Visible Then Return

        If fe IsNot Nothing Then
            ' F11: fractional margin not aligned to 0.5 units
            CheckMargin(fe, path, faults)

            ' F10: missing DynamicResource marker (explicit UnsetValue on Background/Foreground/BorderBrush or probe tag)
            If Object.ReferenceEquals(fe.ReadLocalValue(FrameworkElement.TagProperty), "F10-MissingResource") OrElse
               HasMissingResource(fe) Then
                faults.Add($"F10 {path} unresolved DynamicResource")
            End If

            ' F1: child arranged outside clipping ancestor
            If fe.ClipToBounds Then
                CheckClippingChildren(fe, path, faults)
            End If
        End If

        ' F2: unwrapped, untrimmed TextBlock wider than its arranged width (excluding Margin)
        Dim tb As TextBlock = TryCast(node, TextBlock)
        If tb IsNot Nothing AndAlso tb.ActualWidth > 0 AndAlso
           tb.TextWrapping = TextWrapping.NoWrap AndAlso tb.TextTrimming = TextTrimming.None AndAlso
           Not String.IsNullOrEmpty(tb.Text) Then
            Dim ft As New FormattedText(
                tb.Text,
                Globalization.CultureInfo.CurrentUICulture,
                tb.FlowDirection,
                New Typeface(tb.FontFamily, tb.FontStyle, tb.FontWeight, tb.FontStretch),
                tb.FontSize,
                Brushes.Black,
                VisualTreeHelper.GetDpi(tb).PixelsPerDip)
            Dim visibleWidth As Double = tb.ActualWidth
            Dim clipGeo As Geometry = LayoutInformation.GetLayoutClip(tb)
            If clipGeo IsNot Nothing AndAlso Not clipGeo.Bounds.IsEmpty Then
                visibleWidth = Math.Min(visibleWidth, clipGeo.Bounds.Width)
            End If
            Dim innerWidth As Double = visibleWidth - tb.Padding.Left - tb.Padding.Right
            If ft.Width > innerWidth + 1.5 Then
                faults.Add($"F2 {path} text clipped desired={ft.Width:F1} actual={innerWidth:F1}")
            End If
        End If

        ' F4: ScrollViewer horizontal overflow (exclude DataGrid internal scroll viewer, which scrolls wide tables by design)
        Dim sv As ScrollViewer = TryCast(node, ScrollViewer)
        If sv IsNot Nothing AndAlso Not IsInsideDataGrid(sv) AndAlso sv.ViewportWidth > 0 AndAlso sv.ExtentWidth > sv.ViewportWidth + 1.5 Then
            faults.Add($"F4 {path} horizontal overflow extent={sv.ExtentWidth:F1} viewport={sv.ViewportWidth:F1}")
        End If

        ' F5 & F6: DataGrid column utilization and over-tall list
        Dim dg As DataGrid = TryCast(node, DataGrid)
        If dg IsNot Nothing AndAlso dg.ActualWidth > 0 Then
            Dim sumW As Double = 0.0
            Dim hasAtMin As Boolean = False
            For Each col As DataGridColumn In dg.Columns
                If col.Visibility <> Visibility.Visible Then Continue For
                sumW += col.ActualWidth
                If col.MinWidth > 0 AndAlso col.ActualWidth <= col.MinWidth + 0.5 Then hasAtMin = True
            Next
            If hasAtMin AndAlso sumW > 0 AndAlso dg.ActualWidth - sumW > 48.0 Then
                faults.Add($"F5 {path} column at minimum while free width={(dg.ActualWidth - sumW):F1}")
            End If
            If Not Double.IsNaN(dg.Height) AndAlso dg.Items.Count > 0 AndAlso dg.ActualHeight > (dg.Items.Count * 24.0 + 36.0) * 1.9 Then
                faults.Add($"F6 {path} list stretched height={dg.ActualHeight:F1} for {dg.Items.Count} rows")
            End If
        End If

        ' F7: open group with zero rows
        Dim sp As StackPanel = TryCast(node, StackPanel)
        If sp IsNot Nothing AndAlso sp.Resources.Contains("SetExpanded") AndAlso sp.Children.Count >= 2 Then
            Dim bodyPanel As Panel = TryCast(sp.Children(1), Panel)
            If bodyPanel IsNot Nothing AndAlso bodyPanel.Visibility = Visibility.Visible AndAlso bodyPanel.Children.Count = 0 Then
                faults.Add($"F7 {path} open group has zero rows")
            End If
        End If

        ' F8 & F9: Button target size and accessible name for glyph-only button
        Dim btn As ButtonBase = TryCast(node, ButtonBase)
        If btn IsNot Nothing AndAlso btn.IsEnabled AndAlso btn.ActualWidth > 0 AndAlso btn.ActualHeight > 0 Then
            Dim isSpin As Boolean = (btn.FontSize <= 10.0 AndAlso Not btn.Focusable)
            Dim isExpanderToggle As Boolean = TypeOf btn Is ToggleButton AndAlso IsInsideExpander(btn)
            If Not isSpin AndAlso Not isExpanderToggle Then
                Dim minTarget As Double = 20.0 * scale - 0.5
                If btn.ActualWidth < minTarget OrElse btn.ActualHeight < minTarget Then
                    faults.Add($"F8 {path} small target {btn.ActualWidth:F1}x{btn.ActualHeight:F1}")
                End If
            End If
            If TypeOf btn.Content Is KitGlyph Then
                Dim accName As String = AutomationProperties.GetName(btn)
                Dim tt As String = TryCast(btn.ToolTip, String)
                If String.IsNullOrWhiteSpace(accName) AndAlso String.IsNullOrWhiteSpace(tt) Then
                    faults.Add($"F9 {path} glyph-only button has no accessible name")
                End If
            End If
        End If

        ' F3 & F12: sibling overlap and TabIndex order inside a Panel
        Dim panel As Panel = TryCast(node, Panel)
        If panel IsNot Nothing AndAlso panel.Children.Count >= 2 Then
            CheckSiblings(panel, path, faults)
        End If

        Dim childCount As Integer = VisualTreeHelper.GetChildrenCount(node)
        For i As Integer = 0 To childCount - 1
            Dim child As DependencyObject = VisualTreeHelper.GetChild(node, i)
            Dim childName As String = child.GetType().Name & "[" & i.ToString(Globalization.CultureInfo.InvariantCulture) & "]"
            Visit(child, root, path & "/" & childName, scale, faults)
        Next
    End Sub

    Private Shared Sub CheckMargin(fe As FrameworkElement, path As String, faults As List(Of String))
        Dim m As Thickness = fe.Margin
        If Not IsHalfAligned(m.Left) OrElse Not IsHalfAligned(m.Top) OrElse Not IsHalfAligned(m.Right) OrElse Not IsHalfAligned(m.Bottom) Then
            faults.Add($"F11 {path} non-half-unit margin {m.Left},{m.Top},{m.Right},{m.Bottom}")
        End If
    End Sub

    Private Shared Function IsHalfAligned(v As Double) As Boolean
        If Double.IsNaN(v) OrElse Double.IsInfinity(v) Then Return True
        Dim doubled As Double = v * 2.0
        Return Math.Abs(doubled - Math.Round(doubled)) < 0.01
    End Function

    Private Shared Function HasMissingResource(fe As FrameworkElement) As Boolean
        Dim rv As Object = fe.ReadLocalValue(Control.BackgroundProperty)
        If TypeOf rv Is DynamicResourceExtension Then
            Dim key = DirectCast(rv, DynamicResourceExtension).ResourceKey
            If fe.TryFindResource(key) Is Nothing Then Return True
        End If
        Dim expr As String = TryCast(fe.Tag, String)
        If expr IsNot Nothing AndAlso expr.StartsWith("CheckResource:", StringComparison.Ordinal) Then
            Dim keyName As String = expr.Substring("CheckResource:".Length)
            If fe.TryFindResource(keyName) Is Nothing Then Return True
        End If
        Return False
    End Function

    Private Shared Sub CheckClippingChildren(clipper As FrameworkElement, path As String, faults As List(Of String))
        Dim clipRect As New Rect(0, 0, clipper.ActualWidth, clipper.ActualHeight)
        If clipRect.Width <= 0 OrElse clipRect.Height <= 0 Then Return
        Dim count As Integer = VisualTreeHelper.GetChildrenCount(clipper)
        For i As Integer = 0 To count - 1
            Dim child As FrameworkElement = TryCast(VisualTreeHelper.GetChild(clipper, i), FrameworkElement)
            If child Is Nothing OrElse child.Visibility <> Visibility.Visible Then Continue For
            Dim pt As Point = child.TranslatePoint(New Point(0, 0), clipper)
            Dim childRect As New Rect(pt.X, pt.Y, child.ActualWidth, child.ActualHeight)
            If childRect.Right > clipRect.Right + 1.5 OrElse childRect.Bottom > clipRect.Bottom + 1.5 OrElse
               childRect.Left < clipRect.Left - 1.5 OrElse childRect.Top < clipRect.Top - 1.5 Then
                faults.Add($"F1 {path} child outside clip rect ({childRect.Right:F1}>{clipRect.Right:F1})")
            End If
        Next
    End Sub

    Private Shared Sub CheckSiblings(panel As Panel, path As String, faults As List(Of String))
        Dim boxes As New List(Of Tuple(Of FrameworkElement, Rect))()
        Dim tabItems As New List(Of Tuple(Of Control, Double, Double, Integer))()

        For Each childObj As UIElement In panel.Children
            Dim child As FrameworkElement = TryCast(childObj, FrameworkElement)
            If child Is Nothing OrElse child.Visibility <> Visibility.Visible Then Continue For
            If child.ActualWidth <= 0 OrElse child.ActualHeight <= 0 Then Continue For

            Dim pt As Point = child.TranslatePoint(New Point(0, 0), panel)
            Dim r As New Rect(pt.X, pt.Y, child.ActualWidth, child.ActualHeight)

            ' F3: only check leaf interactive/text controls against each other inside same non-overlay panel
            If TypeOf child Is TextBlock OrElse TypeOf child Is Control Then
                For Each prev In boxes
                    Dim inter As Rect = Rect.Intersect(prev.Item2, r)
                    If Not inter.IsEmpty AndAlso inter.Width > 1.5 AndAlso inter.Height > 1.5 Then
                        faults.Add($"F3 {path} sibling overlap {prev.Item1.GetType().Name} & {child.GetType().Name}")
                    End If
                Next
                boxes.Add(Tuple.Create(child, r))
            End If

            Dim ctl As Control = TryCast(child, Control)
            If ctl IsNot Nothing AndAlso ctl.TabIndex <> Integer.MaxValue Then
                tabItems.Add(Tuple.Create(ctl, pt.Y, pt.X, ctl.TabIndex))
            End If
        Next

        If tabItems.Count >= 2 Then
            Dim ordered = tabItems.OrderBy(Function(t) t.Item2).ThenBy(Function(t) t.Item3).ToList()
            For i As Integer = 1 To ordered.Count - 1
                If ordered(i).Item4 < ordered(i - 1).Item4 Then
                    faults.Add($"F12 {path} TabIndex out of reading order ({ordered(i - 1).Item4} then {ordered(i).Item4})")
                    Exit For
                End If
            Next
        End If
    End Sub

    Private Shared Function IsInsideDataGrid(d As DependencyObject) As Boolean
        Dim cur As DependencyObject = VisualTreeHelper.GetParent(d)
        While cur IsNot Nothing
            If TypeOf cur Is DataGrid Then Return True
            cur = VisualTreeHelper.GetParent(cur)
        End While
        Return False
    End Function

    Private Shared Function IsInsideExpander(d As DependencyObject) As Boolean
        Dim cur As DependencyObject = VisualTreeHelper.GetParent(d)
        While cur IsNot Nothing
            If TypeOf cur Is Expander Then Return True
            cur = VisualTreeHelper.GetParent(cur)
        End While
        Return False
    End Function

End Class
