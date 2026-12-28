Imports System.Collections.ObjectModel
Imports System.IO
Imports System.Text
Imports System.Text.Json
Imports System.Windows.Media
Imports Sza.UiKit.Host

Namespace Glyphs

    ''' <summary>Embedded ICON-SET single-colour glyph pack implementing <see cref="IKitGlyphProvider"/>
    ''' with zero filesystem or network lookup. Brand/fixed multi-colour marks, partial-opacity level
    ''' glyphs, and product branding (such as exchange-mark) are intentionally excluded so hosts supply
    ''' them via overrides.</summary>
    Public NotInheritable Class KitGlyphPack
        Implements Global.Sza.UiKit.Host.IKitGlyphProvider

        Public Const ResourceName As String = "Sza.UiKit.uikit-glyphs.json"

        Private Shared ReadOnly Utf8NoBom As New UTF8Encoding(encoderShouldEmitUTF8Identifier:=False)
        Private Shared ReadOnly DefaultLock As New Object()
        Private Shared _default As KitGlyphPack

        Private ReadOnly _entries As Dictionary(Of String, GlyphEntry)
        Private ReadOnly _glyphIds As IReadOnlyList(Of String)
        Private ReadOnly _mirroredGlyphIds As IReadOnlyList(Of String)
        Private ReadOnly _mirroredSet As HashSet(Of String)
        Private ReadOnly _geometryCache As New Dictionary(Of String, Geometry)(StringComparer.Ordinal)
        Private ReadOnly _cacheLock As New Object()

        Private NotInheritable Class GlyphEntry
            Public Sub New(svg As String, sha256 As String, colour As String, rtl As String)
                Me.Svg = svg
                Me.Sha256 = sha256
                Me.Colour = colour
                Me.Rtl = rtl
            End Sub

            Public ReadOnly Property Svg As String
            Public ReadOnly Property Sha256 As String
            Public ReadOnly Property Colour As String
            Public ReadOnly Property Rtl As String
        End Class

        Private Sub New(iconSetVersion As String, catalogVersions As String, vocabularySha256 As String,
                        entries As Dictionary(Of String, GlyphEntry), mirroredSet As HashSet(Of String))
            Me.IconSetVersion = If(iconSetVersion, "")
            Me.CatalogVersions = If(catalogVersions, "")
            Me.VocabularySha256 = If(vocabularySha256, "")
            _entries = entries
            _mirroredSet = mirroredSet

            Dim ids As New List(Of String)(entries.Keys)
            ids.Sort(StringComparer.Ordinal)
            _glyphIds = New ReadOnlyCollection(Of String)(ids)

            Dim mirrored As New List(Of String)(mirroredSet)
            mirrored.Sort(StringComparer.Ordinal)
            _mirroredGlyphIds = New ReadOnlyCollection(Of String)(mirrored)
        End Sub

        ''' <summary>Lazily loaded default embedded pack shipped inside Sza.UiKit.</summary>
        Public Shared ReadOnly Property [Default] As KitGlyphPack
            Get
                If _default IsNot Nothing Then Return _default
                SyncLock DefaultLock
                    If _default IsNot Nothing Then Return _default
                    Dim asm = GetType(KitGlyphPack).Assembly
                    Using stream As Stream = asm.GetManifestResourceStream(ResourceName)
                        If stream Is Nothing Then
                            Throw New InvalidOperationException("Embedded resource missing: " & ResourceName)
                        End If
                        _default = Load(stream)
                    End Using
                    Return _default
                End SyncLock
            End Get
        End Property

        Public ReadOnly Property IconSetVersion As String
        Public ReadOnly Property CatalogVersions As String
        Public ReadOnly Property VocabularySha256 As String

        Public ReadOnly Property GlyphIds As IReadOnlyList(Of String)
            Get
                Return _glyphIds
            End Get
        End Property

        Public ReadOnly Property Count As Integer
            Get
                Return _entries.Count
            End Get
        End Property

        ''' <summary>All embedded glyph ids marked rtl: "mirror" in ICON-SET.</summary>
        Public ReadOnly Property MirroredGlyphIds As IReadOnlyList(Of String)
            Get
                Return _mirroredGlyphIds
            End Get
        End Property

        Public Function Contains(glyphId As String) As Boolean
            If String.IsNullOrWhiteSpace(glyphId) Then Return False
            Return _entries.ContainsKey(glyphId)
        End Function

        Public Function TryGetSvg(glyphId As String, ByRef svg As String) As Boolean
            Dim entry As GlyphEntry = Nothing
            If Not String.IsNullOrWhiteSpace(glyphId) AndAlso _entries.TryGetValue(glyphId, entry) Then
                svg = entry.Svg
                Return True
            End If
            svg = Nothing
            Return False
        End Function

        ''' <summary>Opens the embedded SVG as a UTF-8 memory stream, or returns Nothing if absent.</summary>
        Public Function OpenStream(glyphId As String) As Stream
            Dim svg As String = Nothing
            If Not TryGetSvg(glyphId, svg) Then Return Nothing
            Return New MemoryStream(Utf8NoBom.GetBytes(svg), writable:=False)
        End Function

        Public Function TryGetSha256(glyphId As String, ByRef sha256 As String) As Boolean
            Dim entry As GlyphEntry = Nothing
            If Not String.IsNullOrWhiteSpace(glyphId) AndAlso _entries.TryGetValue(glyphId, entry) Then
                sha256 = entry.Sha256
                Return True
            End If
            sha256 = Nothing
            Return False
        End Function

        Public Function TryGetColourRole(glyphId As String, ByRef role As String) As Boolean
            Dim entry As GlyphEntry = Nothing
            If Not String.IsNullOrWhiteSpace(glyphId) AndAlso _entries.TryGetValue(glyphId, entry) Then
                role = entry.Colour
                Return True
            End If
            role = Nothing
            Return False
        End Function

        ''' <summary>ICON-RENDER colour role ("content", "accent", "category", "state"); unknown defaults to "content" (ICON-SET section 5).</summary>
        Public Function ColourRoleOf(glyphId As String) As String
            Dim role As String = Nothing
            If TryGetColourRole(glyphId, role) Then Return role
            Return "content"
        End Function

        ''' <summary>Default Theme.* brush key matching the glyph's ICON-RENDER role. Callers supply item-specific
        ''' category or status ink when painting state/category glyphs.</summary>
        Public Function RoleResourceKey(glyphId As String) As String
            If String.Equals(ColourRoleOf(glyphId), "accent", StringComparison.Ordinal) Then
                Return "Theme.Accent"
            End If
            Return "Theme.TextPrimary"
        End Function

        ''' <summary>True when the embedded ICON-SET record declares rtl: "mirror"; unknown defaults to False (ICON-SET section 5).</summary>
        Public Function MirrorsInRtl(glyphId As String) As Boolean
            If String.IsNullOrWhiteSpace(glyphId) Then Return False
            Return _mirroredSet.Contains(glyphId)
        End Function

        ''' <summary>Parses and caches the frozen WPF <see cref="Geometry"/> for an embedded glyph, or Nothing when absent.</summary>
        Public Function TryGetGlyphGeometry(glyphId As String) As Geometry Implements Global.Sza.UiKit.Host.IKitGlyphProvider.TryGetGlyphGeometry
            If String.IsNullOrWhiteSpace(glyphId) Then Return Nothing
            Dim entry As GlyphEntry = Nothing
            If Not _entries.TryGetValue(glyphId, entry) Then Return Nothing

            SyncLock _cacheLock
                Dim cached As Geometry = Nothing
                If _geometryCache.TryGetValue(glyphId, cached) Then Return cached

                Dim parsed As Geometry = Nothing
                Try
                    parsed = GlyphCatalog.ParseSvg(entry.Svg)
                    If parsed IsNot Nothing AndAlso Not parsed.IsFrozen Then
                        Dim frozen As Geometry = parsed.Clone()
                        If frozen.CanFreeze Then frozen.Freeze()
                        parsed = frozen
                    End If
                Catch
                    parsed = Nothing
                End Try
                _geometryCache(glyphId) = parsed
                Return parsed
            End SyncLock
        End Function

        Friend Shared Function FromJson(json As String) As KitGlyphPack
            If String.IsNullOrWhiteSpace(json) Then
                Throw New ArgumentException("Glyph pack JSON is empty.", NameOf(json))
            End If
            Using stream As New MemoryStream(Utf8NoBom.GetBytes(json), writable:=False)
                Return Load(stream)
            End Using
        End Function

        Private Shared Function Load(stream As Stream) As KitGlyphPack
            Using doc As JsonDocument = JsonDocument.Parse(stream)
                Dim root As JsonElement = doc.RootElement
                Dim iconSetVer As String = ReadOptionalString(root, "iconSetVersion")
                Dim catVers As String = ReadOptionalString(root, "catalogVersions")
                Dim vocabSha As String = ReadOptionalString(root, "vocabularySha256")
                Dim entries As New Dictionary(Of String, GlyphEntry)(StringComparer.Ordinal)
                Dim mirrored As New HashSet(Of String)(StringComparer.Ordinal)

                Dim glyphsObj As JsonElement
                If root.TryGetProperty("glyphs", glyphsObj) AndAlso glyphsObj.ValueKind = JsonValueKind.Object Then
                    For Each prop As JsonProperty In glyphsObj.EnumerateObject()
                        Dim id As String = prop.Name
                        If String.IsNullOrWhiteSpace(id) OrElse prop.Value.ValueKind <> JsonValueKind.Object Then Continue For
                        Dim svg As String = ReadOptionalString(prop.Value, "svg")
                        If String.IsNullOrWhiteSpace(svg) Then Continue For
                        Dim sha As String = ReadOptionalString(prop.Value, "sha256")
                        Dim colour As String = NormalizeColourRole(ReadOptionalString(prop.Value, "colour"))
                        Dim rtl As String = If(String.Equals(ReadOptionalString(prop.Value, "rtl"), "mirror", StringComparison.Ordinal), "mirror", "fixed")
                        entries(id) = New GlyphEntry(svg, sha, colour, rtl)
                        If String.Equals(rtl, "mirror", StringComparison.Ordinal) Then
                            mirrored.Add(id)
                        End If
                    Next
                End If

                Return New KitGlyphPack(iconSetVer, catVers, vocabSha, entries, mirrored)
            End Using
        End Function

        Private Shared Function NormalizeColourRole(raw As String) As String
            Select Case raw
                Case "content", "accent", "category", "state"
                    Return raw
                Case Else
                    Return "content"
            End Select
        End Function

        Private Shared Function ReadOptionalString(obj As JsonElement, propertyName As String) As String
            Dim value As JsonElement
            If obj.TryGetProperty(propertyName, value) AndAlso value.ValueKind = JsonValueKind.String Then
                Return If(value.GetString(), "")
            End If
            Return ""
        End Function

    End Class

End Namespace
