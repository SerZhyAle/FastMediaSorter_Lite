Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.ObjectModel
Imports System.Windows
Imports System.Windows.Media.Imaging
Imports Sza.UiKit.Glyphs

Namespace Probe

    ''' <summary>Client-relative visible bounds and drawn vocabulary glyphs of one automation-identified element.</summary>
    Public NotInheritable Class RenderedElement

        Friend Sub New(automationId As String, bounds As Rect, glyphIds As IReadOnlyList(Of String))
            Me.AutomationId = automationId
            Me.Bounds = bounds
            Me.GlyphIds = glyphIds
        End Sub

        Public ReadOnly Property AutomationId As String
        Public ReadOnly Property Bounds As Rect
        Public ReadOnly Property GlyphIds As IReadOnlyList(Of String)

    End Class

    ''' <summary>Offscreen render of one page or dialog together with its visible element map and vocabulary glyphs.</summary>
    Public NotInheritable Class RenderedPage

        Private ReadOnly _byId As Dictionary(Of String, RenderedElement)

        Friend Sub New(image As BitmapSource, clientSize As Size, pixelWidth As Integer, pixelHeight As Integer,
                       dpiScale As Double, elements As IReadOnlyList(Of RenderedElement),
                       elementBounds As IReadOnlyDictionary(Of String, Rect), glyphIds As IReadOnlyList(Of String))
            Me.Image = image
            Me.ClientSize = clientSize
            Me.PixelWidth = pixelWidth
            Me.PixelHeight = pixelHeight
            Me.DpiScale = dpiScale
            Me.Elements = elements
            Me.ElementBounds = elementBounds
            Me.GlyphIds = glyphIds
            _byId = New Dictionary(Of String, RenderedElement)(StringComparer.Ordinal)
            For Each item As RenderedElement In elements
                If Not _byId.ContainsKey(item.AutomationId) Then
                    _byId(item.AutomationId) = item
                End If
            Next
        End Sub

        Public ReadOnly Property Image As BitmapSource
        Public ReadOnly Property ClientSize As Size
        Public ReadOnly Property PixelWidth As Integer
        Public ReadOnly Property PixelHeight As Integer
        Public ReadOnly Property DpiScale As Double
        Public ReadOnly Property Elements As IReadOnlyList(Of RenderedElement)
        Public ReadOnly Property ElementBounds As IReadOnlyDictionary(Of String, Rect)
        Public ReadOnly Property GlyphIds As IReadOnlyList(Of String)

        Public Function Find(automationId As String) As RenderedElement
            If String.IsNullOrEmpty(automationId) Then Return Nothing
            Dim found As RenderedElement = Nothing
            If _byId.TryGetValue(automationId, found) Then Return found
            Return Nothing
        End Function

        Public Sub SavePng(path As String)
            PageRenderer.Save(Image, path)
        End Sub

        Friend Shared Function FromStage(stage As ProbeStage, image As BitmapSource) As RenderedPage
            ArgumentNullException.ThrowIfNull(stage)
            ArgumentNullException.ThrowIfNull(image)

            Dim walk As ProbeWalk = ProbeWalk.Over(stage)
            Dim orderedIds As New List(Of String)()
            Dim boundsById As New Dictionary(Of String, Rect)(StringComparer.Ordinal)
            Dim glyphsById As New Dictionary(Of String, List(Of String))(StringComparer.Ordinal)
            Dim pageGlyphs As New List(Of String)()
            Dim pageGlyphSet As New HashSet(Of String)(StringComparer.Ordinal)
            Dim catalog As GlyphCatalog = GlyphCatalog.Current

            For Each pe As ProbeElement In walk.Elements
                Dim visibleBounds As Rect
                If Not IsVisibleInImage(pe, visibleBounds) Then Continue For

                If pe.HasOwnAutomationId AndAlso Not boundsById.ContainsKey(pe.Id) Then
                    orderedIds.Add(pe.Id)
                    boundsById(pe.Id) = visibleBounds
                    glyphsById(pe.Id) = New List(Of String)()
                End If

                Dim glyph = TryCast(pe.Element, KitGlyph)
                If glyph IsNot Nothing Then
                    Dim gid As String = glyph.GlyphId
                    If GlyphCatalog.IsVocabularyId(gid) AndAlso catalog IsNot Nothing AndAlso catalog.Exists(gid) Then
                        If pageGlyphSet.Add(gid) Then
                            pageGlyphs.Add(gid)
                        End If
                        Dim owner As ProbeElement = pe
                        While owner IsNot Nothing AndAlso Not owner.HasOwnAutomationId
                            owner = owner.Parent
                        End While
                        If owner IsNot Nothing Then
                            Dim ownerGlyphs As List(Of String) = Nothing
                            If glyphsById.TryGetValue(owner.Id, ownerGlyphs) AndAlso
                               Not ownerGlyphs.Contains(gid, StringComparer.Ordinal) Then
                                ownerGlyphs.Add(gid)
                            End If
                        End If
                    End If
                End If
            Next

            Dim elementsList As New List(Of RenderedElement)(orderedIds.Count)
            For Each id As String In orderedIds
                Dim gList As IReadOnlyList(Of String) = Array.AsReadOnly(glyphsById(id).ToArray())
                elementsList.Add(New RenderedElement(id, boundsById(id), gList))
            Next

            Dim clientW As Double = If(stage.Root.ActualWidth > 0.0, stage.Root.ActualWidth, stage.WidthUnits)
            Dim clientH As Double = If(stage.Root.ActualHeight > 0.0, stage.Root.ActualHeight, stage.HeightUnits)
            Return New RenderedPage(
                image,
                New Size(clientW, clientH),
                stage.PixelWidth,
                stage.PixelHeight,
                stage.Scene.Dpi,
                New ReadOnlyCollection(Of RenderedElement)(elementsList),
                New ReadOnlyDictionary(Of String, Rect)(boundsById),
                New ReadOnlyCollection(Of String)(pageGlyphs))
        End Function

        Private Shared Function IsVisibleInImage(pe As ProbeElement, ByRef visibleBounds As Rect) As Boolean
            Dim cur As ProbeElement = pe
            While cur IsNot Nothing
                If cur.Element.Opacity <= 0.0 Then
                    visibleBounds = Rect.Empty
                    Return False
                End If
                cur = cur.Parent
            End While
            visibleBounds = Rect.Intersect(pe.Bounds, pe.ClipRect)
            Return Not visibleBounds.IsEmpty AndAlso visibleBounds.Width > 0.0 AndAlso visibleBounds.Height > 0.0
        End Function

    End Class

End Namespace
