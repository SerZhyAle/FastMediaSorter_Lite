Imports System.Windows
Imports System.Windows.Documents
Imports System.Windows.Media

Namespace Glyphs

    ''' <summary>One glyph, drawn as a filled geometry in one ink. Never mirrored by FlowDirection.</summary>
    Public NotInheritable Class KitGlyph
        Inherits FrameworkElement

        ''' <summary>All ICON-SET glyph ids marked rtl: "mirror" in the embedded pack.</summary>
        Public Shared ReadOnly Property MirroredGlyphIds As IReadOnlyList(Of String)
            Get
                Return KitGlyphPack.Default.MirroredGlyphIds
            End Get
        End Property

        ''' <summary>True when <paramref name="glyphId"/> mirrors horizontally in a right-to-left layout (ICON-RENDER rule 7).</summary>
        Public Shared Function MirrorsInRtl(glyphId As String) As Boolean
            Return KitGlyphPack.Default.MirrorsInRtl(glyphId)
        End Function

        Public Shared ReadOnly GlyphIdProperty As DependencyProperty = DependencyProperty.Register(
            NameOf(GlyphId), GetType(String), GetType(KitGlyph),
            New FrameworkPropertyMetadata(Nothing, FrameworkPropertyMetadataOptions.AffectsRender))

        Public Shared ReadOnly InkProperty As DependencyProperty = DependencyProperty.Register(
            NameOf(Ink), GetType(Brush), GetType(KitGlyph),
            New FrameworkPropertyMetadata(Nothing, FrameworkPropertyMetadataOptions.AffectsRender))

        Public Shared ReadOnly SideProperty As DependencyProperty = DependencyProperty.Register(
            NameOf(Side), GetType(Double), GetType(KitGlyph),
            New FrameworkPropertyMetadata(Double.NaN,
                                          FrameworkPropertyMetadataOptions.AffectsMeasure Or FrameworkPropertyMetadataOptions.AffectsRender))

        Public Sub New()
            FlowDirection = FlowDirection.LeftToRight
            IsHitTestVisible = False
            SnapsToDevicePixels = True
            UseLayoutRounding = True
        End Sub

        Public Property GlyphId As String
            Get
                Return DirectCast(GetValue(GlyphIdProperty), String)
            End Get
            Set(value As String)
                SetValue(GlyphIdProperty, value)
            End Set
        End Property

        Public Property Ink As Brush
            Get
                Return DirectCast(GetValue(InkProperty), Brush)
            End Get
            Set(value As Brush)
                SetValue(InkProperty, value)
            End Set
        End Property

        Public Property Side As Double
            Get
                Return CDbl(GetValue(SideProperty))
            End Get
            Set(value As Double)
                SetValue(SideProperty, value)
            End Set
        End Property

        Private Function ResolvedSide() As Double
            Dim s As Double = Side
            If Not Double.IsNaN(s) AndAlso s > 0.0 Then Return s
            Dim res As Object = TryFindResource("Metric.Glyph")
            If TypeOf res Is Double Then
                Dim d As Double = CDbl(res)
                If d > 0.0 Then Return d
            End If
            Return 16.0
        End Function

        Protected Overrides Function MeasureOverride(availableSize As Size) As Size
            Dim s As Double = ResolvedSide()
            Return New Size(s, s)
        End Function

        Protected Overrides Sub OnRender(drawingContext As DrawingContext)
            MyBase.OnRender(drawingContext)
            Dim id As String = GlyphId
            If String.IsNullOrWhiteSpace(id) Then Return
            Dim catalog As GlyphCatalog = GlyphCatalog.Current
            If catalog Is Nothing Then Return
            Dim geo As Geometry = catalog.Find(id)
            If geo Is Nothing Then Return
            Dim brush As Brush = Ink
            If brush Is Nothing Then brush = TextElement.GetForeground(Me)
            If brush Is Nothing Then Return

            Dim s As Double = ResolvedSide()
            Dim scale As Double = s / catalog.ViewBox
            Dim mirror As Boolean = MirrorsInRtl(id) AndAlso IsAncestorRightToLeft()
            If mirror Then
                Dim mt As New MatrixTransform(-scale, 0.0, 0.0, scale, s, 0.0)
                mt.Freeze()
                drawingContext.PushTransform(mt)
            Else
                Dim st As New ScaleTransform(scale, scale)
                st.Freeze()
                drawingContext.PushTransform(st)
            End If
            drawingContext.DrawGeometry(brush, Nothing, geo)
            drawingContext.Pop()
        End Sub

        Private Function IsAncestorRightToLeft() As Boolean
            Dim cur As DependencyObject = VisualTreeHelper.GetParent(Me)
            While cur IsNot Nothing
                Dim fe As FrameworkElement = TryCast(cur, FrameworkElement)
                If fe IsNot Nothing Then
                    Return fe.FlowDirection = FlowDirection.RightToLeft
                End If
                cur = VisualTreeHelper.GetParent(cur)
            End While
            Return False
        End Function

    End Class

End Namespace
