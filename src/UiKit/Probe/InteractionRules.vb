Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports System.Windows
Imports System.Windows.Automation.Peers
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports System.Windows.Input
Imports System.Windows.Media
Imports Sza.UiKit.Glyphs

Namespace Probe

    Friend NotInheritable Class InteractionRules

        Private Sub New()
        End Sub

        Friend Shared Sub SmallTargets(stage As ProbeStage, walk As ProbeWalk, sink As ProbeSink,
                                       options As ProbeOptions)
            Dim minTarget As Double = stage.Host.Metrics().TargetMin - options.Tolerance

            For Each e As ProbeElement In walk.Elements
                If (e.Allow And ProbeAllow.SmallTarget) <> 0 Then Continue For
                Dim fe = e.Element
                If Not fe.IsEnabled Then Continue For
                If Not IsInteractiveTarget(e) Then Continue For

                Dim smaller As Double = Math.Min(fe.ActualWidth, fe.ActualHeight)
                If smaller < minTarget Then
                    sink.Add(FaultCode.F8, e, String.Format(CultureInfo.InvariantCulture,
                        "target {0:0.#}x{1:0.#} is smaller than TargetMin {2:0.#}",
                        fe.ActualWidth, fe.ActualHeight, stage.Host.Metrics().TargetMin))
                End If
            Next
        End Sub

        Friend Shared Sub NoName(walk As ProbeWalk, sink As ProbeSink)
            For Each e As ProbeElement In walk.Elements
                If (e.Allow And ProbeAllow.Decorative) <> 0 Then Continue For
                Dim fe = e.Element
                If TypeOf fe Is TextBlock OrElse TypeOf fe Is ScrollViewer OrElse TypeOf fe Is ScrollBar Then Continue For
                If IsInsideScrollBar(e) Then Continue For

                Dim needsName As Boolean = False
                If fe.Focusable AndAlso fe.IsEnabled AndAlso Not IsStructuralContainer(fe) Then
                    needsName = True
                ElseIf (TypeOf fe Is Image OrElse TypeOf fe Is KitGlyph) AndAlso Not IsInsideFocusableAncestor(e) Then
                    needsName = True
                End If
                If Not needsName Then Continue For

                Dim peer As AutomationPeer = UIElementAutomationPeer.CreatePeerForElement(fe)
                If peer Is Nothing AndAlso fe.Focusable Then
                    ' A focusable element without a peer is invisible to UIA however it is named.
                    sink.Add(FaultCode.F9, e, "focusable element has no automation peer")
                    Continue For
                End If
                Dim name As String = If(peer IsNot Nothing, peer.GetName(), Nothing)
                If String.IsNullOrWhiteSpace(name) Then
                    name = System.Windows.Automation.AutomationProperties.GetName(fe)
                End If
                If String.IsNullOrWhiteSpace(name) Then
                    Dim tp = TryCast(fe.TemplatedParent, UIElement)
                    If tp IsNot Nothing Then
                        Dim tpPeer As AutomationPeer = UIElementAutomationPeer.CreatePeerForElement(tp)
                        If tpPeer IsNot Nothing Then
                            name = tpPeer.GetName()
                        End If
                        If String.IsNullOrWhiteSpace(name) Then
                            name = System.Windows.Automation.AutomationProperties.GetName(tp)
                        End If
                    End If
                End If
                If String.IsNullOrWhiteSpace(name) Then
                    sink.Add(FaultCode.F9, e, "element has no accessible name")
                End If
            Next
        End Sub

        Friend Shared Sub FocusOrder(stage As ProbeStage, walk As ProbeWalk, sink As ProbeSink,
                                     options As ProbeOptions)
            Dim sequence As List(Of FrameworkElement) = TabSequence(stage.Root)
            Dim byElement As New Dictionary(Of FrameworkElement, ProbeElement)()
            For Each e As ProbeElement In walk.Elements
                byElement(e.Element) = e
            Next

            Dim rtl As Boolean = stage.Host.IsRightToLeft
            Dim bandTolerance As Double = stage.Host.Metrics().RowHeight / 2.0

            ' (a) Reading order inside each tab region
            Dim byRegion As New Dictionary(Of DependencyObject, List(Of ProbeElement))()
            For Each fe As FrameworkElement In sequence
                Dim pe As ProbeElement = Nothing
                If Not byElement.TryGetValue(fe, pe) Then Continue For
                If IsListOrTreeRow(fe) Then Continue For
                Dim region As DependencyObject = TabRegionOf(fe, stage.Root)
                Dim list As List(Of ProbeElement) = Nothing
                If Not byRegion.TryGetValue(region, list) Then
                    list = New List(Of ProbeElement)()
                    byRegion(region) = list
                End If
                list.Add(pe)
            Next

            For Each stops As List(Of ProbeElement) In byRegion.Values
                For i As Integer = 1 To stops.Count - 1
                    Dim prev As ProbeElement = stops(i - 1)
                    Dim cur As ProbeElement = stops(i)
                    If PrecedesInReadingOrder(cur, prev, bandTolerance, rtl) Then
                        sink.Add(FaultCode.F12, prev, String.Format(CultureInfo.InvariantCulture,
                            "tab stop comes before {0} which precedes it in reading order", cur.Id))
                    End If
                Next
            Next

            ' (b) Enabled visible interactive controls must be in TabSequence unless inside a TabNavigation=Once container with a stop
            Dim inSeq As New HashSet(Of FrameworkElement)(sequence)
            For Each e As ProbeElement In walk.Elements
                Dim fe = e.Element
                If Not fe.IsEnabled OrElse Not fe.Focusable OrElse fe.Visibility <> Visibility.Visible Then Continue For
                If Not IsExpectedTabControl(fe) Then Continue For
                If IsInsideScrollBar(e) OrElse IsInsideComboOrTextBoxTemplate(e) Then Continue For
                If IsListOrTreeRow(fe) Then Continue For
                If inSeq.Contains(fe) Then Continue For
                If IsInsideOnceContainerWithStop(fe, stage.Root, inSeq) Then Continue For
                If Not KeyboardNavigation.GetIsTabStop(fe) Then Continue For
                sink.Add(FaultCode.F12, e, "enabled interactive control is missing from tab sequence")
            Next

            ' (c) Clipped-to-empty stop outside a scroll viewer
            For Each fe As FrameworkElement In sequence
                Dim pe As ProbeElement = Nothing
                If Not byElement.TryGetValue(fe, pe) Then Continue For
                If pe.ScrollsX OrElse pe.ScrollsY Then Continue For
                Dim visibleRect As Rect = Rect.Intersect(pe.Bounds, pe.ClipRect)
                If visibleRect.IsEmpty OrElse visibleRect.Width <= 0.0 OrElse visibleRect.Height <= 0.0 Then
                    sink.Add(FaultCode.F12, pe, "tab stop is clipped to empty outside a scroll viewer")
                End If
            Next

            ' (d) A kit wrapper is never a tab stop; the tab-sequence walk skips it, so check it here
            For Each e As ProbeElement In walk.Elements
                Dim fe = e.Element
                If Not IsKitWrapper(fe) Then Continue For
                If Not fe.IsEnabled OrElse Not fe.Focusable OrElse fe.Visibility <> Visibility.Visible Then Continue For
                If Not KeyboardNavigation.GetIsTabStop(fe) Then Continue For
                sink.Add(FaultCode.F12, e, "structural wrapper is a tab stop")
            Next
        End Sub

        ''' <summary>The Tab sequence computed from the tree, without moving focus.</summary>
        Friend Shared Function TabSequence(root As FrameworkElement) As List(Of FrameworkElement)
            Dim result As New List(Of FrameworkElement)()
            If root Is Nothing Then Return result
            CollectTabStops(root, result)
            Return result
        End Function

        Private Shared Sub CollectTabStops(container As DependencyObject, output As List(Of FrameworkElement))
            Dim raw As New List(Of Tuple(Of Integer, Integer, FrameworkElement))()
            Dim orderCounter As Integer = 0
            GatherContainerItems(container, raw, orderCounter)
            raw.Sort(Function(a, b)
                         Dim c As Integer = a.Item1.CompareTo(b.Item1)
                         If c <> 0 Then Return c
                         Return a.Item2.CompareTo(b.Item2)
                     End Function)
            For Each item In raw
                output.Add(item.Item3)
            Next
        End Sub

        Private Shared Sub GatherContainerItems(node As DependencyObject,
                                                bucket As List(Of Tuple(Of Integer, Integer, FrameworkElement)),
                                                ByRef orderCounter As Integer)
            Dim count As Integer = VisualTreeHelper.GetChildrenCount(node)
            For i As Integer = 0 To count - 1
                Dim ch As DependencyObject = VisualTreeHelper.GetChild(node, i)
                Dim fe = TryCast(ch, FrameworkElement)
                If fe IsNot Nothing Then
                    If fe.Visibility <> Visibility.Visible OrElse Not fe.IsEnabled Then Continue For
                    If fe.Focusable AndAlso KeyboardNavigation.GetIsTabStop(fe) AndAlso Not IsStructuralContainer(fe) Then
                        Dim idx As Integer = KeyboardNavigation.GetTabIndex(fe)
                        orderCounter += 1
                        bucket.Add(Tuple.Create(idx, orderCounter, fe))
                    End If

                    Dim navMode As KeyboardNavigationMode = KeyboardNavigation.GetTabNavigation(fe)
                    If navMode = KeyboardNavigationMode.None Then Continue For

                    If navMode = KeyboardNavigationMode.Once Then
                        Dim inner As New List(Of FrameworkElement)()
                        CollectTabStops(fe, inner)
                        If inner.Count > 0 Then
                            Dim idx As Integer = KeyboardNavigation.GetTabIndex(fe)
                            orderCounter += 1
                            bucket.Add(Tuple.Create(idx, orderCounter, inner(0)))
                        End If
                    ElseIf navMode = KeyboardNavigationMode.Local Then
                        Dim inner As New List(Of FrameworkElement)()
                        CollectTabStops(fe, inner)
                        Dim baseIdx As Integer = KeyboardNavigation.GetTabIndex(fe)
                        For Each item As FrameworkElement In inner
                            orderCounter += 1
                            bucket.Add(Tuple.Create(baseIdx, orderCounter, item))
                        Next
                    Else
                        GatherContainerItems(fe, bucket, orderCounter)
                    End If
                Else
                    GatherContainerItems(ch, bucket, orderCounter)
                End If
            Next
        End Sub

        Private Shared Function PrecedesInReadingOrder(a As ProbeElement, b As ProbeElement,
                                                       bandTolerance As Double, rtl As Boolean) As Boolean
            Dim flowPanel As Rows.FlowRowsPanel = CommonMultiColumnFlowPanel(a.Element, b.Element)
            If flowPanel IsNot Nothing Then
                Dim colA As Integer = flowPanel.ColumnIndexOf(a.Element)
                Dim colB As Integer = flowPanel.ColumnIndexOf(b.Element)
                If colA >= 0 AndAlso colB >= 0 AndAlso colA <> colB Then
                    ' FlowRowsPanel arranges rows down each column, then across columns (FlowFacts).
                    Return colA < colB
                End If
            End If
            Dim cyA As Double = a.Bounds.Top + (a.Bounds.Height / 2.0)
            Dim cyB As Double = b.Bounds.Top + (b.Bounds.Height / 2.0)
            If Math.Abs(cyA - cyB) < bandTolerance Then
                If ArrangingFlowIsRtl(a.Element, b.Element, rtl) Then
                    Return a.Bounds.Right > b.Bounds.Right + 0.5
                Else
                    Return a.Bounds.Left < b.Bounds.Left - 0.5
                End If
            End If
            Return cyA < cyB - bandTolerance
        End Function

        ''' <summary>
        ''' The direction two controls of one row are arranged in: the FlowDirection of their nearest common ancestor,
        ''' because that is the panel that places them side by side. A control's own FlowDirection only turns its
        ''' content, so a number box pinned left to right inside a right-to-left row (a port range, FMSWIN-0486) still
        ''' sits to the right of the box that follows it in tab order. Without a common ancestor the window's direction
        ''' decides.
        ''' </summary>
        Friend Shared Function ArrangingFlowIsRtl(a As DependencyObject, b As DependencyObject, windowIsRtl As Boolean) As Boolean
            Dim cur As DependencyObject = VisualTreeHelper.GetParent(a)
            While cur IsNot Nothing
                If IsDescendant(b, cur) Then
                    Dim host = TryCast(cur, FrameworkElement)
                    If host IsNot Nothing Then Return host.FlowDirection = FlowDirection.RightToLeft
                End If
                cur = VisualTreeHelper.GetParent(cur)
            End While
            Return windowIsRtl
        End Function

        Private Shared Function CommonMultiColumnFlowPanel(a As DependencyObject, b As DependencyObject) As Rows.FlowRowsPanel
            Dim cur As DependencyObject = VisualTreeHelper.GetParent(a)
            While cur IsNot Nothing
                Dim panel As Rows.FlowRowsPanel = TryCast(cur, Rows.FlowRowsPanel)
                If panel IsNot Nothing AndAlso panel.ComputedColumns > 1 AndAlso IsDescendant(b, panel) Then
                    Return panel
                End If
                cur = VisualTreeHelper.GetParent(cur)
            End While
            Return Nothing
        End Function

        Private Shared Function TabRegionOf(fe As DependencyObject, root As FrameworkElement) As DependencyObject
            Dim cur As DependencyObject = VisualTreeHelper.GetParent(fe)
            While cur IsNot Nothing AndAlso Not Object.ReferenceEquals(cur, root)
                Dim mode As KeyboardNavigationMode = KeyboardNavigation.GetTabNavigation(cur)
                If mode <> KeyboardNavigationMode.Continue Then Return cur
                cur = VisualTreeHelper.GetParent(cur)
            End While
            Return root
        End Function

        Private Shared Function IsInteractiveTarget(e As ProbeElement) As Boolean
            Dim fe = e.Element
            If IsInsideScrollBar(e) Then Return False
            If TypeOf fe Is Thumb Then
                Return Not IsInsideSlider(e)
            End If
            If TypeOf fe Is ButtonBase OrElse TypeOf fe Is ComboBox OrElse TypeOf fe Is TextBoxBase OrElse
               TypeOf fe Is PasswordBox OrElse TypeOf fe Is Slider OrElse
               TypeOf fe Is ListBoxItem OrElse TypeOf fe Is TreeViewItem Then
                If TypeOf fe Is ToggleButton AndAlso IsInsideComboBox(e) Then Return False
                If TypeOf fe Is RepeatButton AndAlso TypeOf fe.TemplatedParent Is Rows.NumberBox Then Return False
                Return True
            End If
            Dim ctl = TryCast(fe, Control)
            If ctl IsNot Nothing AndAlso ctl.Focusable AndAlso e.HasContent Then
                Return True
            End If
            Return False
        End Function

        Private Shared Function IsStructuralContainer(fe As FrameworkElement) As Boolean
            If TypeOf fe Is Shell.ShellView OrElse TypeOf fe Is Shell.PageHeader OrElse
               TypeOf fe Is Shell.StatusBand OrElse TypeOf fe Is Rows.GroupBlock OrElse
               TypeOf fe Is Rows.SettingRow OrElse TypeOf fe Is Rows.ChoiceTableView OrElse
               TypeOf fe Is UserControl Then
                Return True
            End If
            If Object.ReferenceEquals(fe.GetType(), GetType(ContentControl)) Then Return True
            Return False
        End Function

        Friend Shared Function IsKitWrapper(fe As FrameworkElement) As Boolean
            Return TypeOf fe Is Shell.ShellView OrElse TypeOf fe Is Shell.PageHeader OrElse
                   TypeOf fe Is Shell.StatusBand OrElse TypeOf fe Is Rows.GroupBlock OrElse
                   TypeOf fe Is Rows.SettingRow OrElse TypeOf fe Is Rows.ChoiceTableView OrElse
                   TypeOf fe Is Rows.NumberBox OrElse TypeOf fe Is Lists.NoteLine
        End Function

        Private Shared Function IsExpectedTabControl(fe As FrameworkElement) As Boolean
            Return TypeOf fe Is TextBoxBase OrElse TypeOf fe Is PasswordBox OrElse TypeOf fe Is ToggleButton OrElse
                   TypeOf fe Is ComboBox OrElse TypeOf fe Is Slider OrElse TypeOf fe Is ButtonBase
        End Function

        Private Shared Function IsListOrTreeRow(fe As FrameworkElement) As Boolean
            Return TypeOf fe Is ListBoxItem OrElse TypeOf fe Is TreeViewItem
        End Function

        Private Shared Function IsInsideScrollBar(e As ProbeElement) As Boolean
            Dim cur As ProbeElement = e.Parent
            While cur IsNot Nothing
                If TypeOf cur.Element Is ScrollBar Then Return True
                cur = cur.Parent
            End While
            Return False
        End Function

        Private Shared Function IsInsideSlider(e As ProbeElement) As Boolean
            Dim cur As ProbeElement = e.Parent
            While cur IsNot Nothing
                If TypeOf cur.Element Is Slider Then Return True
                cur = cur.Parent
            End While
            Return False
        End Function

        Private Shared Function IsInsideComboBox(e As ProbeElement) As Boolean
            Dim cur As ProbeElement = e.Parent
            While cur IsNot Nothing
                If TypeOf cur.Element Is ComboBox Then Return True
                cur = cur.Parent
            End While
            Return False
        End Function

        Private Shared Function IsInsideComboOrTextBoxTemplate(e As ProbeElement) As Boolean
            Dim cur As ProbeElement = e.Parent
            While cur IsNot Nothing
                If TypeOf cur.Element Is ComboBox OrElse TypeOf cur.Element Is TextBoxBase OrElse
                   TypeOf cur.Element Is PasswordBox OrElse TypeOf cur.Element Is Slider Then
                    Return True
                End If
                cur = cur.Parent
            End While
            Return False
        End Function

        Private Shared Function IsInsideFocusableAncestor(e As ProbeElement) As Boolean
            Dim cur As ProbeElement = e.Parent
            While cur IsNot Nothing
                If cur.Element.Focusable AndAlso Not (TypeOf cur.Element Is ScrollViewer) Then
                    Return True
                End If
                cur = cur.Parent
            End While
            Return False
        End Function

        Private Shared Function IsInsideOnceContainerWithStop(fe As FrameworkElement, root As FrameworkElement,
                                                              inSeq As HashSet(Of FrameworkElement)) As Boolean
            Dim cur As DependencyObject = VisualTreeHelper.GetParent(fe)
            While cur IsNot Nothing AndAlso Not Object.ReferenceEquals(cur, root)
                If KeyboardNavigation.GetTabNavigation(cur) = KeyboardNavigationMode.Once Then
                    For Each stopEl As FrameworkElement In inSeq
                        If IsDescendant(stopEl, cur) Then Return True
                    Next
                End If
                cur = VisualTreeHelper.GetParent(cur)
            End While
            Return False
        End Function

        Private Shared Function IsDescendant(node As DependencyObject, ancestor As DependencyObject) As Boolean
            Dim cur As DependencyObject = node
            While cur IsNot Nothing
                If Object.ReferenceEquals(cur, ancestor) Then Return True
                cur = VisualTreeHelper.GetParent(cur)
            End While
            Return False
        End Function

    End Class

End Namespace
