Namespace Host

    ''' <summary>Optional precompiled vector Geometry provider for native WPF hosts that already store
    ''' compiled Geometry resources and want to serve glyphs without runtime SVG XML parsing.</summary>
    Public Interface IKitGlyphProvider
        Function TryGetGlyphGeometry(glyphId As String) As System.Windows.Media.Geometry
    End Interface

End Namespace
