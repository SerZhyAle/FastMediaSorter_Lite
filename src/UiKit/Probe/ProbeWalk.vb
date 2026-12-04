Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports System.Windows.Media
Imports System.Windows.Shapes
Imports Sza.UiKit.Glyphs

Namespace Probe

    Friend NotInheritable Class ProbeElement
        Friend Sub New(element As FrameworkElement, id As String, nearestAncestorId As String,
                       bounds As Rect, clipRect As Rect, scrollsX As Boolean, scrollsY As Boolean,
                       hasContent As Boolean, allow As ProbeAllow, depth As Integer,
                       parent As ProbeElement, underRenderTransform As Boolean,
                       inAdornerOrPopup As Boolean, hasOwnAutomationId As Boolean)
            Me.Element = element
            Me.Id = id
            Me.NearestAncestorId = nearestAncestorId
            Me.Bounds = bounds
            Me.ClipRect = clipRect
            Me.ScrollsX = scrollsX
            Me.ScrollsY = scrollsY
            Me.HasContent = hasContent
            Me.Allow = allow
            Me.Depth = depth
            Me.Parent = parent
            Me.UnderRenderTransform = underRenderTransform
            Me.InAdornerOrPopup = inAdornerOrPopup
            Me.HasOwnAutomationId = hasOwnAutomationId
        End Sub

        Friend ReadOnly Property Element As FrameworkElement
        Friend ReadOnly Property Id As String
        Friend ReadOnly Property NearestAncestorId As String
        Friend ReadOnly Property Bounds As Rect
        Friend ReadOnly Property ClipRect As Rect
        Friend ReadOnly Property ScrollsX As Boolean
        Friend ReadOnly Property ScrollsY As Boolean
        Friend ReadOnly Property HasContent As Boolean
        Friend ReadOnly Property Allow As ProbeAllow
        Friend ReadOnly Property Depth As Integer
        Friend ReadOnly Property Parent As ProbeElement
        Friend ReadOnly Property UnderRenderTransform As Boolean
        Friend ReadOnly Property InAdornerOrPopup As Boolean
        Friend ReadOnly Property HasOwnAutomationId As Boolean
    End Class

    Friend NotInheritable Class ProbeWalk
        Private ReadOnly _elements As List(Of ProbeElement)
        Private ReadOnly _byId As Dictionary(Of String, ProbeElement)

        Private Sub New(elements As List(Of ProbeElement))
            _elements = elements
            _byId = New Dictionary(Of String, ProbeElement)(StringComparer.Ordinal)
            For Each e As ProbeElement In elements
                If Not _byId.ContainsKey(e.Id) Then
                    _byId(e.Id) = e
                End If
            Next
        End Sub

        Friend ReadOnly Property Elements As IReadOnlyList(Of ProbeElement)
            Get
                Return _elements
            End Get
        End Property

        Friend Function Find(id As String) As ProbeElement
            If String.IsNullOrEmpty(id) Then Return Nothing
            Dim found As ProbeElement = Nothing
            If _byId.TryGetValue(id, found) Then Return found
            Return Nothing
        End Function

        Friend Shared Function Over(stage As ProbeStage) As ProbeWalk
            ArgumentNullException.ThrowIfNull(stage)
            Dim list As New List(Of ProbeElement)()
            Dim rootRect As New Rect(0.0, 0.0, stage.Root.ActualWidth, stage.Root.ActualHeight)
            If rootRect.Width <= 0 OrElse rootRect.Height <= 0 Then
                rootRect = New Rect(0.0, 0.0, stage.WidthUnits, stage.HeightUnits)
            End If
            Visit(stage.Root, stage.Root, Nothing, stage.PageId, rootRect, False, False, False, False, 0, list)
            Return New ProbeWalk(list)
        End Function

        Private Shared Sub Visit(node As DependencyObject, root As Visual, parent As ProbeElement,
                                 ancestorId As String, clipRect As Rect, scrollsX As Boolean, scrollsY As Boolean,
                                 underTransform As Boolean, inOverlay As Boolean, depth As Integer,
                                 output As List(Of ProbeElement))
            If node Is Nothing Then Return
            Dim fe As FrameworkElement = TryCast(node, FrameworkElement)
            Dim nextParent As ProbeElement = parent
            Dim nextAncestorId As String = ancestorId
            Dim nextClip As Rect = clipRect
            Dim nextScrollsX As Boolean = scrollsX
            Dim nextScrollsY As Boolean = scrollsY
            Dim nextTransform As Boolean = underTransform
            Dim nextOverlay As Boolean = inOverlay OrElse TypeOf node Is Popup OrElse TypeOf node Is Documents.AdornerLayer

            If fe IsNot Nothing Then
                If fe.Visibility <> Visibility.Visible Then Return
                If fe.ActualWidth <= 0.0 OrElse fe.ActualHeight <= 0.0 Then Return

                Dim bounds As Rect = BoundsInRoot(fe, root)
                Dim ownAutoId As String = AutomationProperties.GetAutomationId(fe)
                Dim hasOwnId As Boolean = Not String.IsNullOrWhiteSpace(ownAutoId)
                Dim effectiveId As String
                If hasOwnId Then
                    effectiveId = ownAutoId
                Else
                    Dim idx As Integer = SiblingTypeIndex(fe)
                    effectiveId = ancestorId & "/" & fe.GetType().Name & "[" & idx.ToString(CultureInfo.InvariantCulture) & "]"
                End If

                Dim hasRt As Boolean = fe.RenderTransform IsNot Nothing AndAlso Not fe.RenderTransform.Value.IsIdentity
                Dim isUnderRt As Boolean = underTransform OrElse hasRt
                Dim allow As ProbeAllow = ProbeHint.GetAllow(fe)
                Dim hasContent As Boolean = ComputeHasContent(fe)

                Dim pe As New ProbeElement(fe, effectiveId, ancestorId, bounds, clipRect,
                                           scrollsX, scrollsY, hasContent, allow, depth,
                                           parent, isUnderRt, nextOverlay, hasOwnId)
                output.Add(pe)
                nextParent = pe
                If hasOwnId Then nextAncestorId = ownAutoId
                nextTransform = isUnderRt

                If fe.ClipToBounds OrElse TypeOf fe Is ScrollContentPresenter Then
                    nextClip = Rect.Intersect(clipRect, bounds)
                End If

                Dim sv As ScrollViewer = TryCast(fe, ScrollViewer)
                If sv IsNot Nothing Then
                    nextScrollsX = sv.ScrollableWidth > 0.0 OrElse sv.HorizontalScrollBarVisibility <> ScrollBarVisibility.Disabled
                    nextScrollsY = sv.ScrollableHeight > 0.0 OrElse sv.VerticalScrollBarVisibility <> ScrollBarVisibility.Disabled
                End If
            End If

            Dim count As Integer = VisualTreeHelper.GetChildrenCount(node)
            For i As Integer = 0 To count - 1
                Visit(VisualTreeHelper.GetChild(node, i), root, nextParent, nextAncestorId,
                      nextClip, nextScrollsX, nextScrollsY, nextTransform, nextOverlay, depth + 1, output)
            Next
        End Sub

        Private Shared Function BoundsInRoot(fe As FrameworkElement, root As Visual) As Rect
            Dim rootFe = TryCast(root, FrameworkElement)
            Dim rect As Rect
            If Object.ReferenceEquals(fe, root) Then
                rect = New Rect(0.0, 0.0, fe.ActualWidth, fe.ActualHeight)
            Else
                Try
                    Dim t = fe.TransformToAncestor(root)
                    rect = t.TransformBounds(New Rect(0.0, 0.0, fe.ActualWidth, fe.ActualHeight))
                Catch
                    rect = New Rect(0.0, 0.0, fe.ActualWidth, fe.ActualHeight)
                End Try
            End If
            If rootFe IsNot Nothing AndAlso rootFe.FlowDirection = FlowDirection.RightToLeft AndAlso Not Object.ReferenceEquals(fe, root) Then
                Dim rootW As Double = rootFe.ActualWidth
                If rootW > 0.0 Then
                    rect = New Rect(rootW - rect.Right, rect.Y, rect.Width, rect.Height)
                End If
            End If
            Return rect
        End Function

        Private Shared Function SiblingTypeIndex(fe As FrameworkElement) As Integer
            Dim p As DependencyObject = VisualTreeHelper.GetParent(fe)
            If p Is Nothing Then Return 1
            Dim targetType As Type = fe.GetType()
            Dim idx As Integer = 0
            Dim n As Integer = VisualTreeHelper.GetChildrenCount(p)
            For i As Integer = 0 To n - 1
                Dim ch As DependencyObject = VisualTreeHelper.GetChild(p, i)
                If Object.ReferenceEquals(ch.GetType(), targetType) Then
                    idx += 1
                    If Object.ReferenceEquals(ch, fe) Then Return idx
                End If
            Next
            Return 1
        End Function

        Private Shared Function ComputeHasContent(fe As FrameworkElement) As Boolean
            Dim tb = TryCast(fe, TextBlock)
            If tb IsNot Nothing Then
                Return Not String.IsNullOrEmpty(Host.KitBidi.ShownText(tb))   ' a marked line is drawn as runs
            End If
            If TypeOf fe Is Image OrElse TypeOf fe Is Shape OrElse TypeOf fe Is KitGlyph Then
                Return fe.ActualWidth > 0.0 AndAlso fe.ActualHeight > 0.0
            End If
            Dim ctl = TryCast(fe, Control)
            If ctl IsNot Nothing AndAlso ctl.Focusable AndAlso ctl.IsEnabled Then
                If TypeOf ctl Is ScrollViewer Then Return False
                Return Not HasFocusableDescendant(ctl)
            End If
            Return False
        End Function

        Private Shared Function HasFocusableDescendant(root As DependencyObject) As Boolean
            Dim n As Integer = VisualTreeHelper.GetChildrenCount(root)
            For i As Integer = 0 To n - 1
                Dim ch As DependencyObject = VisualTreeHelper.GetChild(root, i)
                Dim fe = TryCast(ch, FrameworkElement)
                If fe IsNot Nothing AndAlso fe.Visibility <> Visibility.Visible Then Continue For
                Dim ctl = TryCast(ch, Control)
                If ctl IsNot Nothing AndAlso ctl.Focusable AndAlso ctl.IsEnabled AndAlso Not (TypeOf ctl Is ScrollViewer) Then
                    Return True
                End If
                If HasFocusableDescendant(ch) Then Return True
            Next
            Return False
        End Function

    End Class

    ''' <summary>Collects faults of one scene; drops an exact repeat (same code, element, message).</summary>
    Friend NotInheritable Class ProbeSink
        Private ReadOnly _windowId As String
        Private ReadOnly _pageId As String
        Private ReadOnly _scene As ProbeScene
        Private ReadOnly _seen As New HashSet(Of String)(StringComparer.Ordinal)

        Friend Sub New(windowId As String, pageId As String, scene As ProbeScene)
            _windowId = If(windowId, "")
            _pageId = If(pageId, "")
            _scene = scene
            Faults = New List(Of ProbeFault)()
        End Sub

        Friend ReadOnly Property Faults As List(Of ProbeFault)

        Friend Sub Add(code As FaultCode, element As ProbeElement, message As String)
            Add(code, If(element IsNot Nothing, element.Id, _pageId), message)
        End Sub

        Friend Sub Add(code As FaultCode, elementId As String, message As String)
            Dim id As String = If(String.IsNullOrEmpty(elementId), _pageId, elementId)
            Dim msg As String = If(message, "")
            Dim key As String = CInt(code).ToString(CultureInfo.InvariantCulture) & "|" & id & "|" & msg
            If _seen.Add(key) Then
                Faults.Add(New ProbeFault(code, _windowId, _pageId, id, msg, _scene))
            End If
        End Sub
    End Class

End Namespace
