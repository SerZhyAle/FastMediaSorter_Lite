Imports System.Collections.ObjectModel
Imports System.IO
Imports System.Reflection
Imports System.Text
Imports System.Text.Json
Imports System.Text.RegularExpressions

Namespace Help

    ''' <summary>The form of a surface's help (CONTEXT-HELP rule 4).</summary>
    Public Enum KitHelpForm
        Layer = 0
        Page = 1
        Both = 2
        Inherit = 3
        None = 4
    End Enum

    ''' <summary>One subordinate page of a multi-page surface (a section reached by its anchor).</summary>
    Public NotInheritable Class KitHelpPage

        Public Sub New(id As String, name As String, nameKey As String, anchor As String)
            Me.Id = If(id, "")
            Me.Name = If(name, "")
            Me.NameKey = nameKey
            Me.Anchor = If(anchor, "")
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Name As String
        Public ReadOnly Property NameKey As String
        Public ReadOnly Property Anchor As String

    End Class

    ''' <summary>Maps a control or kit row id to an anchor on its owning surface's help topic.</summary>
    Public NotInheritable Class KitHelpElement

        Public Sub New(control As String, anchor As String)
            Me.Control = If(control, "")
            Me.Anchor = If(anchor, "")
        End Sub

        Public ReadOnly Property Control As String
        Public ReadOnly Property Anchor As String

    End Class

    ''' <summary>One surface row of a CONTEXT-HELP map. Accepts both FMS (type/window/ask/elements)
    ''' and StreamsPlayer (class/slice/nameKey/anchor) fields.</summary>
    Public NotInheritable Class KitHelpSurface

        Public Sub New(id As String, name As String, nameKey As String, form As KitHelpForm,
                       help As String, anchor As String, parent As String, reason As String,
                       typeName As String, windowId As String, className As String,
                       ask As String, slice As String,
                       pages As IReadOnlyList(Of KitHelpPage),
                       elements As IReadOnlyList(Of KitHelpElement))
            Me.Id = If(id, "")
            Me.Name = If(name, "")
            Me.NameKey = nameKey
            Me.Form = form
            Me.Help = help
            Me.Anchor = anchor
            Me.Parent = parent
            Me.Reason = reason
            Me.TypeName = typeName
            Me.WindowId = windowId
            Me.ClassName = className
            Me.Ask = ask
            Me.Slice = slice
            Me.Pages = If(pages, New ReadOnlyCollection(Of KitHelpPage)(Array.Empty(Of KitHelpPage)()))
            Me.Elements = If(elements, New ReadOnlyCollection(Of KitHelpElement)(Array.Empty(Of KitHelpElement)()))
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Name As String
        Public ReadOnly Property NameKey As String
        Public ReadOnly Property Form As KitHelpForm
        Public ReadOnly Property Help As String
        Public ReadOnly Property Anchor As String
        Public ReadOnly Property Parent As String
        Public ReadOnly Property Reason As String
        Public ReadOnly Property TypeName As String
        Public ReadOnly Property WindowId As String
        Public ReadOnly Property ClassName As String
        Public ReadOnly Property Ask As String
        Public ReadOnly Property Slice As String
        Public ReadOnly Property Pages As IReadOnlyList(Of KitHelpPage)
        Public ReadOnly Property Elements As IReadOnlyList(Of KitHelpElement)

        ''' <summary>True when the surface opts out of help button and F1 wiring (ask: "off").</summary>
        Public ReadOnly Property IsAskDisabled As Boolean
            Get
                Return String.Equals(Ask, "off", StringComparison.OrdinalIgnoreCase)
            End Get
        End Property

    End Class

    ''' <summary>The resolved destination of a help request: the requested surface id,
    ''' the permanent help topic id, and an optional section anchor.</summary>
    Public NotInheritable Class KitHelpTarget
        Implements IEquatable(Of KitHelpTarget)

        Public Sub New(surfaceId As String, helpId As String, anchor As String)
            Me.SurfaceId = If(surfaceId, "")
            Me.HelpId = If(helpId, "")
            Me.Anchor = If(String.IsNullOrEmpty(anchor), Nothing, anchor)
        End Sub

        Public ReadOnly Property SurfaceId As String
        Public ReadOnly Property HelpId As String
        Public ReadOnly Property Anchor As String

        Public Overloads Function Equals(other As KitHelpTarget) As Boolean Implements IEquatable(Of KitHelpTarget).Equals
            If other Is Nothing Then Return False
            Return String.Equals(SurfaceId, other.SurfaceId, StringComparison.Ordinal) AndAlso
                   String.Equals(HelpId, other.HelpId, StringComparison.Ordinal) AndAlso
                   String.Equals(Anchor, other.Anchor, StringComparison.Ordinal)
        End Function

        Public Overrides Function Equals(obj As Object) As Boolean
            Return Equals(TryCast(obj, KitHelpTarget))
        End Function

        Public Overrides Function GetHashCode() As Integer
            Return HashCode.Combine(
                StringComparer.Ordinal.GetHashCode(SurfaceId),
                StringComparer.Ordinal.GetHashCode(HelpId),
                If(Anchor Is Nothing, 0, StringComparer.Ordinal.GetHashCode(Anchor)))
        End Function

        Public Overrides Function ToString() As String
            If String.IsNullOrEmpty(Anchor) Then Return HelpId
            Return HelpId & "#" & Anchor
        End Function

    End Class

    ''' <summary>Opt-in CONTEXT-HELP schemaVersion 1 map loader, validator, and resolver.
    ''' Supports the union of FMS (type/window/ask/elements) and StreamsPlayer (class/slice/nameKey/anchor)
    ''' JSON shapes, ignores unknown fields, and degrades safely without throwing on missing or malformed inputs.</summary>
    Public NotInheritable Class KitHelpMap

        Public Const SupportedSchemaVersion As Integer = 1
        Public Const MaximumInheritHops As Integer = 8
        Public Const DefaultResourceName As String = "help-map.json"
        Public Const DefaultHelpButtonName As String = "contextHelp"

        Private Shared ReadOnly AnchorShape As New Regex("^[a-zA-Z0-9_\-.]+$", RegexOptions.Compiled)
        Private Shared ReadOnly JsonOptions As New JsonDocumentOptions With {
            .CommentHandling = JsonCommentHandling.Skip,
            .AllowTrailingCommas = True,
            .MaxDepth = 32
        }

        Private ReadOnly _byId As Dictionary(Of String, KitHelpSurface)
        Private ReadOnly _readProblems As IReadOnlyList(Of String)

        Private Sub New(schemaVersion As Integer, product As String, helpRoot As String,
                        pageTemplate As String, index As String, sourceLocale As String,
                        surfaces As IReadOnlyList(Of KitHelpSurface),
                        isLoaded As Boolean,
                        readProblems As IReadOnlyList(Of String))
            Me.SchemaVersion = schemaVersion
            Me.Product = If(product, "")
            Me.HelpRoot = If(helpRoot, "")
            Me.PageTemplate = If(pageTemplate, "")
            Me.Index = If(String.IsNullOrEmpty(index), "index", index)
            Me.SourceLocale = If(String.IsNullOrEmpty(sourceLocale), "en", sourceLocale)
            Me.Surfaces = surfaces
            Me.IsLoaded = isLoaded
            _readProblems = readProblems

            _byId = New Dictionary(Of String, KitHelpSurface)(StringComparer.Ordinal)
            For Each surface As KitHelpSurface In surfaces
                If surface Is Nothing OrElse String.IsNullOrEmpty(surface.Id) Then Continue For
                If Not _byId.ContainsKey(surface.Id) Then
                    _byId(surface.Id) = surface
                End If
            Next
        End Sub

        Public ReadOnly Property SchemaVersion As Integer
        Public ReadOnly Property Product As String
        Public ReadOnly Property HelpRoot As String
        Public ReadOnly Property PageTemplate As String
        Public ReadOnly Property Index As String
        Public ReadOnly Property SourceLocale As String
        Public ReadOnly Property Surfaces As IReadOnlyList(Of KitHelpSurface)
        Public ReadOnly Property IsLoaded As Boolean

        ''' <summary>Problems encountered while loading or parsing the map (empty when cleanly loaded).</summary>
        Public ReadOnly Property Problems As IReadOnlyList(Of String)
            Get
                Return _readProblems
            End Get
        End Property

        ''' <summary>True when the given anchor or control id matches the allowed CONTEXT-HELP shape.</summary>
        Public Shared Function IsValidAnchor(anchor As String) As Boolean
            Return Not String.IsNullOrEmpty(anchor) AndAlso AnchorShape.IsMatch(anchor)
        End Function

        ''' <summary>Returns a degraded empty map recording <paramref name="problem"/>.</summary>
        Public Shared Function EmptyDegraded(Optional problem As String = Nothing) As KitHelpMap
            Dim problems As New List(Of String)()
            If Not String.IsNullOrWhiteSpace(problem) Then problems.Add(problem)
            Return New KitHelpMap(
                schemaVersion:=0,
                product:="",
                helpRoot:="",
                pageTemplate:="",
                index:="index",
                sourceLocale:="en",
                surfaces:=New ReadOnlyCollection(Of KitHelpSurface)(Array.Empty(Of KitHelpSurface)()),
                isLoaded:=False,
                readProblems:=New ReadOnlyCollection(Of String)(problems))
        End Function

        ''' <summary>Parses a help-map JSON string. Never throws; malformed or unsupported maps degrade safely.</summary>
        Public Shared Function Parse(json As String) As KitHelpMap
            If String.IsNullOrWhiteSpace(json) Then
                Return EmptyDegraded("Help map JSON is empty.")
            End If

            Try
                Using doc As JsonDocument = JsonDocument.Parse(json, JsonOptions)
                    Dim root As JsonElement = doc.RootElement
                    If root.ValueKind <> JsonValueKind.Object Then
                        Return EmptyDegraded("Help map root must be a JSON object.")
                    End If

                    Dim readProblems As New List(Of String)()
                    Dim schemaVersion As Integer = 0
                    Dim schemaProp As JsonElement
                    If root.TryGetProperty("schemaVersion", schemaProp) Then
                        If schemaProp.ValueKind = JsonValueKind.Number Then
                            schemaProp.TryGetInt32(schemaVersion)
                        End If
                    End If
                    If schemaVersion <> SupportedSchemaVersion Then
                        Return EmptyDegraded("Unsupported help map schemaVersion: " & schemaVersion.ToString(Globalization.CultureInfo.InvariantCulture) & ".")
                    End If

                    Dim surfaces As New List(Of KitHelpSurface)()
                    Dim rowsProp As JsonElement
                    If root.TryGetProperty("surfaces", rowsProp) Then
                        If rowsProp.ValueKind = JsonValueKind.Array Then
                            For Each item As JsonElement In rowsProp.EnumerateArray()
                                If item.ValueKind <> JsonValueKind.Object Then
                                    readProblems.Add("Skipped non-object surface entry.")
                                    Continue For
                                End If
                                surfaces.Add(ReadSurface(item, readProblems))
                            Next
                        Else
                            readProblems.Add("Property 'surfaces' must be an array.")
                        End If
                    Else
                        readProblems.Add("Property 'surfaces' is missing.")
                    End If

                    Return New KitHelpMap(
                        schemaVersion:=schemaVersion,
                        product:=ReadString(root, "product"),
                        helpRoot:=ReadString(root, "helpRoot"),
                        pageTemplate:=ReadString(root, "pageTemplate"),
                        index:=ReadString(root, "index"),
                        sourceLocale:=ReadString(root, "sourceLocale"),
                        surfaces:=New ReadOnlyCollection(Of KitHelpSurface)(surfaces),
                        isLoaded:=True,
                        readProblems:=New ReadOnlyCollection(Of String)(readProblems))
                End Using
            Catch ex As JsonException
                Return EmptyDegraded("Malformed help map JSON: " & ex.Message)
            Catch ex As Exception
                Return EmptyDegraded("Failed to parse help map: " & ex.Message)
            End Try
        End Function

        ''' <summary>Reads a help map from <paramref name="stream"/> without closing it. Never throws.</summary>
        Public Shared Function LoadFromStream(stream As Stream) As KitHelpMap
            If stream Is Nothing Then Return EmptyDegraded("Help map stream is null.")
            Try
                Using reader As New StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks:=True, bufferSize:=4096, leaveOpen:=True)
                    Return Parse(reader.ReadToEnd())
                End Using
            Catch ex As Exception
                Return EmptyDegraded("Failed to read help map stream: " & ex.Message)
            End Try
        End Function

        ''' <summary>Reads a help map from disk. Never throws on missing or unreadable files.</summary>
        Public Shared Function LoadFromFile(path As String) As KitHelpMap
            If String.IsNullOrWhiteSpace(path) Then Return EmptyDegraded("Help map path is empty.")
            Try
                If Not File.Exists(path) Then
                    Return EmptyDegraded("Help map file not found: " & path)
                End If
                Return Parse(File.ReadAllText(path, Encoding.UTF8))
            Catch ex As Exception
                Return EmptyDegraded("Failed to read help map file: " & ex.Message)
            End Try
        End Function

        ''' <summary>Reads an embedded help map from <paramref name="assembly"/> (exact name, then suffix match). Never throws.</summary>
        Public Shared Function LoadFromResource(assembly As Assembly, Optional resourceName As String = DefaultResourceName) As KitHelpMap
            If assembly Is Nothing Then Return EmptyDegraded("Assembly is null.")
            If String.IsNullOrWhiteSpace(resourceName) Then Return EmptyDegraded("Help map resource name is empty.")
            Try
                Dim stream As Stream = assembly.GetManifestResourceStream(resourceName)
                If stream Is Nothing Then
                    Dim dottedSuffix As String = "." & resourceName
                    For Each candidate As String In assembly.GetManifestResourceNames()
                        If candidate.EndsWith(dottedSuffix, StringComparison.OrdinalIgnoreCase) OrElse
                           candidate.EndsWith(resourceName, StringComparison.OrdinalIgnoreCase) Then
                            stream = assembly.GetManifestResourceStream(candidate)
                            Exit For
                        End If
                    Next
                End If
                If stream Is Nothing Then
                    Return EmptyDegraded("Embedded help map resource not found: " & resourceName)
                End If
                Using owned As Stream = stream
                    Return LoadFromStream(owned)
                End Using
            Catch ex As Exception
                Return EmptyDegraded("Failed to load embedded help map: " & ex.Message)
            End Try
        End Function

        Public Function Find(id As String) As KitHelpSurface
            If String.IsNullOrEmpty(id) Then Return Nothing
            Dim found As KitHelpSurface = Nothing
            If _byId.TryGetValue(id, found) Then Return found
            Return Nothing
        End Function

        Public Function FindByWindow(windowId As String) As KitHelpSurface
            If String.IsNullOrEmpty(windowId) Then Return Nothing
            For Each surface As KitHelpSurface In Surfaces
                If String.Equals(surface.WindowId, windowId, StringComparison.Ordinal) Then Return surface
            Next
            Return Nothing
        End Function

        Public Function FindByType(typeFullName As String) As KitHelpSurface
            If String.IsNullOrEmpty(typeFullName) Then Return Nothing
            For Each surface As KitHelpSurface In Surfaces
                If String.Equals(surface.TypeName, typeFullName, StringComparison.Ordinal) Then Return surface
            Next
            Return Nothing
        End Function

        Public Function FindByClass(className As String) As KitHelpSurface
            If String.IsNullOrEmpty(className) Then Return Nothing
            For Each surface As KitHelpSurface In Surfaces
                If String.Equals(surface.ClassName, className, StringComparison.Ordinal) Then Return surface
            Next
            Return Nothing
        End Function

        Public Function FindPage(pageId As String, ByRef owner As KitHelpSurface) As KitHelpPage
            owner = Nothing
            If String.IsNullOrEmpty(pageId) Then Return Nothing
            For Each surface As KitHelpSurface In Surfaces
                For Each page As KitHelpPage In surface.Pages
                    If String.Equals(page.Id, pageId, StringComparison.Ordinal) Then
                        owner = surface
                        Return page
                    End If
                Next
            Next
            Return Nothing
        End Function

        ''' <summary>True when the requested surface row (or its subordinate page's owner) declares ask: "off".</summary>
        Public Function IsAskDisabled(surfaceId As String) As Boolean
            If String.IsNullOrEmpty(surfaceId) Then Return False
            Dim direct As KitHelpSurface = Find(surfaceId)
            If direct IsNot Nothing Then Return direct.IsAskDisabled
            Dim owner As KitHelpSurface = Nothing
            If FindPage(surfaceId, owner) IsNot Nothing AndAlso owner IsNot Nothing Then
                Return owner.IsAskDisabled
            End If
            Return False
        End Function

        ''' <summary>True when the map answers <paramref name="surfaceId"/> and (when supplied) declares <paramref name="anchor"/>
        ''' as a page anchor, element anchor, element control id, or row anchor.</summary>
        Public Function HasTarget(surfaceId As String, Optional anchor As String = Nothing) As Boolean
            Dim owning As KitHelpSurface = Nothing
            Dim pageRow As KitHelpPage = Nothing
            Dim inheritedAnchor As String = Nothing
            If Not TryResolveOwner(surfaceId, owning, pageRow, inheritedAnchor) Then Return False
            If String.IsNullOrEmpty(anchor) Then Return True
            If Not IsValidAnchor(anchor) Then Return False
            If String.Equals(owning.Anchor, anchor, StringComparison.Ordinal) Then Return True
            If String.Equals(inheritedAnchor, anchor, StringComparison.Ordinal) Then Return True
            For Each p As KitHelpPage In owning.Pages
                If String.Equals(p.Anchor, anchor, StringComparison.Ordinal) Then Return True
            Next
            For Each el As KitHelpElement In owning.Elements
                If String.Equals(el.Anchor, anchor, StringComparison.Ordinal) OrElse
                   String.Equals(el.Control, anchor, StringComparison.Ordinal) Then
                    Return True
                End If
            Next
            Return False
        End Function

        ''' <summary>Resolves <paramref name="surfaceId"/> (or subordinate page id) and optional control/anchor name
        ''' to the permanent help topic id and section anchor. Returns Nothing when no help applies.</summary>
        Public Function Resolve(surfaceId As String, Optional elementOrAnchor As String = Nothing) As KitHelpTarget
            Dim owning As KitHelpSurface = Nothing
            Dim pageRow As KitHelpPage = Nothing
            Dim inheritedAnchor As String = Nothing
            If Not TryResolveOwner(surfaceId, owning, pageRow, inheritedAnchor) Then Return Nothing

            Dim defaultAnchor As String = FirstValidAnchor(
                inheritedAnchor,
                If(pageRow IsNot Nothing, pageRow.Anchor, Nothing),
                owning.Anchor)

            If Not String.IsNullOrEmpty(elementOrAnchor) AndAlso IsValidAnchor(elementOrAnchor) Then
                Dim mapped As String = MatchDeclaredAnchor(owning, elementOrAnchor)
                If mapped IsNot Nothing Then
                    Return New KitHelpTarget(surfaceId, owning.Help, mapped)
                End If
                If String.Equals(inheritedAnchor, elementOrAnchor, StringComparison.Ordinal) Then
                    Return New KitHelpTarget(surfaceId, owning.Help, elementOrAnchor)
                End If
            End If

            Return New KitHelpTarget(surfaceId, owning.Help, defaultAnchor)
        End Function

        ''' <summary>Resolves the first matching control name from <paramref name="controlNames"/> (innermost-first),
        ''' skipping help button names, else returns the top/page target of <paramref name="surfaceId"/>.</summary>
        Public Function ResolveFromControls(surfaceId As String, controlNames As IEnumerable(Of String)) As KitHelpTarget
            Dim owning As KitHelpSurface = Nothing
            Dim pageRow As KitHelpPage = Nothing
            Dim inheritedAnchor As String = Nothing
            If Not TryResolveOwner(surfaceId, owning, pageRow, inheritedAnchor) Then Return Nothing

            Dim defaultAnchor As String = FirstValidAnchor(
                inheritedAnchor,
                If(pageRow IsNot Nothing, pageRow.Anchor, Nothing),
                owning.Anchor)

            If controlNames IsNot Nothing AndAlso (owning.Form = KitHelpForm.Page OrElse owning.Form = KitHelpForm.Both OrElse owning.Form = KitHelpForm.Layer) Then
                For Each rawName As String In controlNames
                    If String.IsNullOrEmpty(rawName) Then Continue For
                    If String.Equals(rawName, DefaultHelpButtonName, StringComparison.Ordinal) OrElse
                       String.Equals(rawName, "PART_Help", StringComparison.Ordinal) Then
                        Return New KitHelpTarget(surfaceId, owning.Help, defaultAnchor)
                    End If
                    If Not IsValidAnchor(rawName) Then Continue For
                    Dim mapped As String = MatchDeclaredAnchor(owning, rawName)
                    If mapped IsNot Nothing Then
                        Return New KitHelpTarget(surfaceId, owning.Help, mapped)
                    End If
                Next
            End If

            Return New KitHelpTarget(surfaceId, owning.Help, defaultAnchor)
        End Function

        ''' <summary>Returns load/parse problems plus structural map problems (empty when sound).</summary>
        Public Function Validate() As IReadOnlyList(Of String)
            Dim result As New List(Of String)(_readProblems)
            If IsLoaded AndAlso SchemaVersion <> SupportedSchemaVersion Then
                result.Add("schemaVersion is " & SchemaVersion.ToString(Globalization.CultureInfo.InvariantCulture) & ", expected 1.")
            End If

            Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
            For Each surface As KitHelpSurface In Surfaces
                If String.IsNullOrEmpty(surface.Id) Then
                    result.Add("Surface entry has empty id.")
                    Continue For
                End If
                If Not seen.Add(surface.Id) Then
                    result.Add("Surface '" & surface.Id & "' appears more than once.")
                End If

                Select Case surface.Form
                    Case KitHelpForm.Inherit
                        If String.IsNullOrWhiteSpace(surface.Reason) Then
                            result.Add("Surface '" & surface.Id & "' is inherit with no reason.")
                        End If
                        If String.IsNullOrEmpty(surface.Parent) OrElse Find(surface.Parent) Is Nothing Then
                            result.Add("Surface '" & surface.Id & "' inherits from '" & If(surface.Parent, "") & "', which does not exist.")
                        ElseIf Resolve(surface.Id) Is Nothing Then
                            result.Add("Surface '" & surface.Id & "' inherits a chain that does not resolve to help (cycle, missing help, or exceeds " &
                                       MaximumInheritHops.ToString(Globalization.CultureInfo.InvariantCulture) & " hops).")
                        End If
                        If surface.Elements.Count > 0 Then
                            result.Add("Surface '" & surface.Id & "' is inherit and should not declare elements.")
                        End If
                    Case KitHelpForm.None
                        If String.IsNullOrWhiteSpace(surface.Reason) Then
                            result.Add("Surface '" & surface.Id & "' is none with no reason.")
                        End If
                        If surface.Elements.Count > 0 Then
                            result.Add("Surface '" & surface.Id & "' is none and should not declare elements.")
                        End If
                    Case Else
                        If String.IsNullOrWhiteSpace(surface.Help) Then
                            result.Add("Surface '" & surface.Id & "' has form " & surface.Form.ToString() & " and no help id.")
                        End If
                End Select

                If Not String.IsNullOrEmpty(surface.Anchor) AndAlso Not IsValidAnchor(surface.Anchor) Then
                    result.Add("Surface '" & surface.Id & "' has invalid anchor '" & surface.Anchor & "'.")
                End If
                For Each el As KitHelpElement In surface.Elements
                    If String.IsNullOrEmpty(el.Control) OrElse String.IsNullOrEmpty(el.Anchor) Then
                        result.Add("Surface '" & surface.Id & "' has an element with missing control or anchor.")
                    ElseIf Not IsValidAnchor(el.Anchor) Then
                        result.Add("Surface '" & surface.Id & "' element '" & el.Control & "' has invalid anchor '" & el.Anchor & "'.")
                    End If
                Next
                For Each page As KitHelpPage In surface.Pages
                    If String.IsNullOrEmpty(page.Id) Then
                        result.Add("Surface '" & surface.Id & "' has a subordinate page with empty id.")
                    End If
                    If Not String.IsNullOrEmpty(page.Anchor) AndAlso Not IsValidAnchor(page.Anchor) Then
                        result.Add("Surface '" & surface.Id & "' page '" & page.Id & "' has invalid anchor '" & page.Anchor & "'.")
                    End If
                Next
            Next

            Return New ReadOnlyCollection(Of String)(result)
        End Function

        Private Function TryResolveOwner(surfaceId As String, ByRef owning As KitHelpSurface,
                                         ByRef pageRow As KitHelpPage, ByRef inheritedAnchor As String) As Boolean
            owning = Nothing
            pageRow = Nothing
            inheritedAnchor = Nothing
            If Not IsLoaded OrElse String.IsNullOrEmpty(surfaceId) Then Return False

            Dim current As KitHelpSurface = Find(surfaceId)
            If current Is Nothing Then
                current = FindPageOwner(surfaceId, pageRow)
                If current Is Nothing Then Return False
            End If

            Dim visited As New HashSet(Of String)(StringComparer.Ordinal)
            For hop As Integer = 0 To MaximumInheritHops
                If current Is Nothing Then Return False
                If Not visited.Add(current.Id) Then Return False

                Select Case current.Form
                    Case KitHelpForm.None
                        Return False
                    Case KitHelpForm.Inherit
                        If inheritedAnchor Is Nothing AndAlso Not String.IsNullOrEmpty(current.Anchor) AndAlso IsValidAnchor(current.Anchor) Then
                            inheritedAnchor = current.Anchor
                        End If
                        If String.IsNullOrEmpty(current.Parent) Then Return False
                        current = Find(current.Parent)
                    Case Else
                        If String.IsNullOrWhiteSpace(current.Help) Then Return False
                        owning = current
                        Return True
                End Select
            Next

            Return False
        End Function

        Private Function FindPageOwner(pageId As String, ByRef pageRow As KitHelpPage) As KitHelpSurface
            Dim owner As KitHelpSurface = Nothing
            pageRow = FindPage(pageId, owner)
            Return owner
        End Function

        Private Shared Function MatchDeclaredAnchor(surface As KitHelpSurface, candidate As String) As String
            For Each el As KitHelpElement In surface.Elements
                If String.Equals(el.Control, candidate, StringComparison.Ordinal) AndAlso IsValidAnchor(el.Anchor) Then
                    Return el.Anchor
                End If
            Next
            For Each el As KitHelpElement In surface.Elements
                If String.Equals(el.Anchor, candidate, StringComparison.Ordinal) Then
                    Return el.Anchor
                End If
            Next
            For Each page As KitHelpPage In surface.Pages
                If String.Equals(page.Anchor, candidate, StringComparison.Ordinal) Then
                    Return page.Anchor
                End If
            Next
            If String.Equals(surface.Anchor, candidate, StringComparison.Ordinal) Then
                Return surface.Anchor
            End If
            Return Nothing
        End Function

        Private Shared Function FirstValidAnchor(ParamArray candidates As String()) As String
            For Each candidate As String In candidates
                If IsValidAnchor(candidate) Then Return candidate
            Next
            Return Nothing
        End Function

        Private Shared Function ReadSurface(row As JsonElement, readProblems As List(Of String)) As KitHelpSurface
            Dim id As String = ReadString(row, "id")
            Dim rawForm As String = ReadString(row, "form")
            Dim form As KitHelpForm
            Select Case rawForm
                Case "layer" : form = KitHelpForm.Layer
                Case "page" : form = KitHelpForm.Page
                Case "both" : form = KitHelpForm.Both
                Case "inherit" : form = KitHelpForm.Inherit
                Case "none" : form = KitHelpForm.None
                Case Else
                    form = KitHelpForm.None
                    readProblems.Add("Surface '" & id & "' has unknown form '" & rawForm & "'; degraded to none.")
            End Select

            Dim pages As New List(Of KitHelpPage)()
            Dim pagesProp As JsonElement
            If row.TryGetProperty("pages", pagesProp) AndAlso pagesProp.ValueKind = JsonValueKind.Array Then
                For Each p As JsonElement In pagesProp.EnumerateArray()
                    If p.ValueKind <> JsonValueKind.Object Then
                        readProblems.Add("Surface '" & id & "' skipped non-object page entry.")
                        Continue For
                    End If
                    pages.Add(New KitHelpPage(
                        ReadString(p, "id"),
                        ReadString(p, "name"),
                        ReadOptionalString(p, "nameKey"),
                        ReadString(p, "anchor")))
                Next
            End If

            Dim elements As New List(Of KitHelpElement)()
            Dim elementsProp As JsonElement
            If row.TryGetProperty("elements", elementsProp) AndAlso elementsProp.ValueKind = JsonValueKind.Array Then
                For Each el As JsonElement In elementsProp.EnumerateArray()
                    If el.ValueKind <> JsonValueKind.Object Then
                        readProblems.Add("Surface '" & id & "' skipped non-object element entry.")
                        Continue For
                    End If
                    elements.Add(New KitHelpElement(
                        ReadString(el, "control"),
                        ReadString(el, "anchor")))
                Next
            End If

            Return New KitHelpSurface(
                id:=id,
                name:=ReadString(row, "name"),
                nameKey:=ReadOptionalString(row, "nameKey"),
                form:=form,
                help:=ReadOptionalString(row, "help"),
                anchor:=ReadOptionalString(row, "anchor"),
                parent:=ReadOptionalString(row, "parent"),
                reason:=ReadOptionalString(row, "reason"),
                typeName:=ReadOptionalString(row, "type"),
                windowId:=ReadOptionalString(row, "window"),
                className:=ReadOptionalString(row, "class"),
                ask:=ReadOptionalString(row, "ask"),
                slice:=ReadOptionalString(row, "slice"),
                pages:=New ReadOnlyCollection(Of KitHelpPage)(pages),
                elements:=New ReadOnlyCollection(Of KitHelpElement)(elements))
        End Function

        Private Shared Function ReadString(obj As JsonElement, propertyName As String) As String
            Dim value As JsonElement
            If obj.TryGetProperty(propertyName, value) AndAlso value.ValueKind = JsonValueKind.String Then
                Return If(value.GetString(), "")
            End If
            Return ""
        End Function

        Private Shared Function ReadOptionalString(obj As JsonElement, propertyName As String) As String
            Dim value As JsonElement
            If obj.TryGetProperty(propertyName, value) AndAlso value.ValueKind = JsonValueKind.String Then
                Return value.GetString()
            End If
            Return Nothing
        End Function

    End Class

End Namespace
