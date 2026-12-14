Imports System.Globalization
Imports System.IO
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Windows
Imports System.Windows.Media
Imports System.Xml.Linq

Namespace Glyphs

    ''' <summary>The vendored glyphs as frozen geometries, read once each through IKitHost.OpenAsset("glyphs/&lt;id&gt;.svg").</summary>
    Public NotInheritable Class GlyphCatalog

        Private Shared ReadOnly TransformPattern As New Regex("([a-zA-Z]+)\s*\(([^)]*)\)", RegexOptions.Compiled)
        Private Shared ReadOnly NumberPattern As New Regex("[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?", RegexOptions.Compiled)

        Private ReadOnly _host As Global.Sza.UiKit.Host.IKitHost
        Private ReadOnly _geometryProvider As Func(Of String, Geometry)
        Private ReadOnly _cache As New Dictionary(Of String, Geometry)(StringComparer.Ordinal)
        Private ReadOnly _sync As New Object()

        Public Sub New(host As Global.Sza.UiKit.Host.IKitHost)
            Me.New(host, Nothing)
        End Sub

        Public Sub New(host As Global.Sza.UiKit.Host.IKitHost, geometryProvider As Func(Of String, Geometry))
            If host Is Nothing Then Throw New ArgumentNullException(NameOf(host))
            _host = host
            _geometryProvider = geometryProvider
        End Sub

        Public ReadOnly Property ViewBox As Double
            Get
                Return 24.0
            End Get
        End Property

        Public Shared Property Current As GlyphCatalog

        Public Function Find(glyphId As String) As Geometry
            If String.IsNullOrWhiteSpace(glyphId) Then Return Nothing
            SyncLock _sync
                Dim cached As Geometry = Nothing
                If _cache.TryGetValue(glyphId, cached) Then Return cached
                Dim loaded As Geometry = LoadGeometry(glyphId)
                _cache(glyphId) = loaded
                Return loaded
            End SyncLock
        End Function

        Public Function Exists(glyphId As String) As Boolean
            Return Find(glyphId) IsNot Nothing
        End Function

        ''' <summary>True when <paramref name="glyphId"/> has the ICON-SET &lt;group&gt;.&lt;name&gt; shape.</summary>
        Public Shared Function IsVocabularyId(glyphId As String) As Boolean
            If String.IsNullOrWhiteSpace(glyphId) Then Return False
            Dim dotIdx As Integer = glyphId.IndexOf("."c)
            If dotIdx <= 0 OrElse dotIdx >= glyphId.Length - 1 Then Return False
            For i As Integer = 0 To glyphId.Length - 1
                Dim ch As Char = glyphId(i)
                If ch = "."c Then
                    If i <> dotIdx Then Return False
                ElseIf ch = "-"c OrElse (ch >= "a"c AndAlso ch <= "z"c) OrElse (ch >= "0"c AndAlso ch <= "9"c) Then
                    Continue For
                Else
                    Return False
                End If
            Next
            Return True
        End Function

        Private Function LoadGeometry(glyphId As String) As Geometry
            Try
                Dim precompiled As Geometry = ResolvePrecompiledGeometry(glyphId)
                If precompiled IsNot Nothing Then
                    If precompiled.IsFrozen Then Return precompiled
                    Dim copy As Geometry = precompiled.Clone()
                    If copy.CanFreeze Then copy.Freeze()
                    Return copy
                End If
                Using stream As Stream = _host.OpenAsset("glyphs/" & glyphId & ".svg")
                    If stream Is Nothing Then Return Nothing
                    Using reader As New StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks:=True)
                        Return ParseSvg(reader.ReadToEnd())
                    End Using
                End Using
            Catch
                Return Nothing
            End Try
        End Function

        Private Function ResolvePrecompiledGeometry(glyphId As String) As Geometry
            If _geometryProvider IsNot Nothing Then
                Return _geometryProvider.Invoke(glyphId)
            End If
            Dim provider As Global.Sza.UiKit.Host.IKitGlyphProvider = TryCast(_host, Global.Sza.UiKit.Host.IKitGlyphProvider)
            If provider IsNot Nothing Then
                Return provider.TryGetGlyphGeometry(glyphId)
            End If
            Return Nothing
        End Function

        Friend Shared Function ParseSvg(svg As String) As Geometry
            If String.IsNullOrWhiteSpace(svg) Then Return Nothing
            Dim doc As XDocument = XDocument.Parse(svg)
            If doc.Root Is Nothing Then Return Nothing

            Dim shapes As New List(Of Geometry)()
            Walk(doc.Root, Matrix.Identity, shapes)
            If shapes.Count = 0 Then Return Nothing

            Dim combined As Geometry = shapes(0)
            For i As Integer = 1 To shapes.Count - 1
                combined = Geometry.Combine(combined, shapes(i), GeometryCombineMode.Union, Nothing)
            Next

            If combined.CanFreeze Then combined.Freeze()
            Return combined
        End Function

        Private Shared Sub Walk(element As XElement, parent As Matrix, shapes As List(Of Geometry))
            Dim m As Matrix = parent
            Dim transformText As String = Attr(element, "transform")
            If transformText.Length > 0 Then
                ApplyTransform(m, transformText)
            End If

            If String.Equals(element.Name.LocalName, "path", StringComparison.Ordinal) Then
                Dim d As String = Attr(element, "d")
                If d.Length > 0 Then
                    Dim fill As String = Inherited(element, "fill")
                    Dim stroke As String = Inherited(element, "stroke")
                    Dim fills As Boolean = Not String.Equals(fill, "none", StringComparison.OrdinalIgnoreCase)
                    Dim strokeWidth As Double = 0.0
                    If stroke.Length > 0 AndAlso Not String.Equals(stroke, "none", StringComparison.OrdinalIgnoreCase) Then
                        Dim w As String = Inherited(element, "stroke-width")
                        strokeWidth = If(w.Length > 0, ParseNumber(w), 1.0)
                    End If

                    Dim parsed As Geometry = Geometry.Parse(d)
                    Dim pg As PathGeometry = PathGeometry.CreateFromGeometry(parsed)
                    pg.FillRule = If(String.Equals(Inherited(element, "fill-rule"), "evenodd", StringComparison.OrdinalIgnoreCase),
                                     FillRule.EvenOdd, FillRule.Nonzero)
                    If Not m.IsIdentity Then
                        Dim mt As New MatrixTransform(m)
                        mt.Freeze()
                        pg.Transform = mt
                    End If

                    If fills Then
                        Dim fillGeo As Geometry = pg.Clone()
                        If fillGeo.CanFreeze Then fillGeo.Freeze()
                        shapes.Add(fillGeo)
                    End If

                    If strokeWidth > 0.0 Then
                        Dim det As Double = Math.Abs(m.M11 * m.M22 - m.M12 * m.M21)
                        Dim scale As Double = Math.Sqrt(det)
                        If scale <= 0.0 Then scale = 1.0
                        Dim pen As New Pen(Brushes.Black, strokeWidth * scale)
                        pen.Freeze()
                        Dim widened As PathGeometry = pg.GetWidenedPathGeometry(pen)
                        If widened.CanFreeze Then widened.Freeze()
                        shapes.Add(widened)
                    End If
                End If
            End If

            For Each child As XElement In element.Elements()
                Walk(child, m, shapes)
            Next
        End Sub

        Private Shared Sub ApplyTransform(ByRef m As Matrix, transform As String)
            For Each op As Match In TransformPattern.Matches(transform)
                Dim args As New List(Of Double)()
                For Each n As Match In NumberPattern.Matches(op.Groups(2).Value)
                    args.Add(ParseNumber(n.Value))
                Next
                Select Case op.Groups(1).Value.ToLowerInvariant()
                    Case "translate"
                        If args.Count >= 1 Then
                            m.TranslatePrepend(args(0), If(args.Count >= 2, args(1), 0.0))
                        End If
                    Case "scale"
                        If args.Count >= 1 Then
                            m.ScalePrepend(args(0), If(args.Count >= 2, args(1), args(0)))
                        End If
                    Case "rotate"
                        If args.Count >= 3 Then
                            m.RotateAtPrepend(args(0), args(1), args(2))
                        ElseIf args.Count >= 1 Then
                            m.RotatePrepend(args(0))
                        End If
                    Case "matrix"
                        If args.Count >= 6 Then
                            Dim op6 As New Matrix(args(0), args(1), args(2), args(3), args(4), args(5))
                            m.Prepend(op6)
                        End If
                End Select
            Next
        End Sub

        Private Shared Function Inherited(element As XElement, name As String) As String
            Dim e As XElement = element
            While e IsNot Nothing
                Dim v As String = Attr(e, name)
                If v.Length > 0 Then Return v
                e = e.Parent
            End While
            Return ""
        End Function

        Private Shared Function Attr(element As XElement, name As String) As String
            Dim a As XAttribute = element.Attribute(name)
            Return If(a Is Nothing, "", a.Value.Trim())
        End Function

        Private Shared Function ParseNumber(text As String) As Double
            Dim v As Double
            If Double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, v) Then Return v
            Return 0.0
        End Function

    End Class

End Namespace
