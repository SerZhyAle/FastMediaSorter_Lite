Imports System.Collections.ObjectModel
Imports System.IO
Imports System.Text
Imports System.Text.Json

Namespace About

    ''' <summary>One rendition row of a PRODUCT-IDENTITY schemaVersion 1 manifest.</summary>
    Public NotInheritable Class KitIdentityRendition

        Public Sub New(surface As String, path As String, format As String,
                       width As Integer?, height As Integer?, sha256 As String,
                       buildOnly As Boolean, renderedFrom As String,
                       source As String, licence As String)
            Me.Surface = If(surface, "")
            Me.Path = If(path, "")
            Me.Format = If(format, "")
            Me.Width = width
            Me.Height = height
            Me.Sha256 = If(sha256, "")
            Me.BuildOnly = buildOnly
            Me.RenderedFrom = renderedFrom
            Me.Source = source
            Me.Licence = licence
        End Sub

        Public ReadOnly Property Surface As String
        Public ReadOnly Property Path As String
        Public ReadOnly Property Format As String
        Public ReadOnly Property Width As Integer?
        Public ReadOnly Property Height As Integer?
        Public ReadOnly Property Sha256 As String
        Public ReadOnly Property BuildOnly As Boolean
        Public ReadOnly Property RenderedFrom As String
        Public ReadOnly Property Source As String
        Public ReadOnly Property Licence As String

    End Class

    ''' <summary>Tolerant read-only loader for PRODUCT-IDENTITY identity-manifest.json (schemaVersion 1).
    ''' Ignores unknown fields and unknown surface ids, refuses higher schema versions gracefully,
    ''' and performs zero network calls.</summary>
    Public NotInheritable Class KitProductIdentity

        Public Const SupportedSchemaVersion As Integer = 1
        Public Const AboutSurfaceId As String = "app.about"

        Private Shared ReadOnly JsonOptions As New JsonDocumentOptions With {
            .CommentHandling = JsonCommentHandling.Skip,
            .AllowTrailingCommas = True,
            .MaxDepth = 32
        }

        Private Sub New(schemaVersion As Integer, product As String, family As String, familySha256 As String,
                        masterSvg As String, masterRaster As String, masterSmall As String, masterMono As String,
                        masterBackground As String, masterSha256 As String, generator As String,
                        renditions As IReadOnlyList(Of KitIdentityRendition),
                        isLoaded As Boolean, problems As IReadOnlyList(Of String),
                        Optional parts As IReadOnlyList(Of KitProductIdentity) = Nothing,
                        Optional exe As String = Nothing, Optional multiWindow As Boolean = False)
            Me.SchemaVersion = schemaVersion
            Me.Product = If(product, "")
            Me.Family = family
            Me.FamilySha256 = familySha256
            Me.MasterSvg = masterSvg
            Me.MasterRaster = masterRaster
            Me.MasterSmall = masterSmall
            Me.MasterMono = masterMono
            Me.MasterBackground = masterBackground
            Me.MasterSha256 = masterSha256
            Me.Generator = If(generator, "")
            Me.Renditions = renditions
            Me.IsLoaded = isLoaded
            Me.Problems = problems
            Me.Parts = If(parts, Array.Empty(Of KitProductIdentity)())
            Me.Exe = exe
            Me.MultiWindow = multiWindow
        End Sub

        Public ReadOnly Property SchemaVersion As Integer
        Public ReadOnly Property Product As String
        Public ReadOnly Property Family As String
        Public ReadOnly Property FamilySha256 As String
        Public ReadOnly Property MasterSvg As String
        Public ReadOnly Property MasterRaster As String
        Public ReadOnly Property MasterSmall As String
        Public ReadOnly Property MasterMono As String
        Public ReadOnly Property MasterBackground As String
        Public ReadOnly Property MasterSha256 As String
        Public ReadOnly Property Generator As String
        Public ReadOnly Property Renditions As IReadOnlyList(Of KitIdentityRendition)
        Public ReadOnly Property IsLoaded As Boolean
        Public ReadOnly Property Problems As IReadOnlyList(Of String)

        ''' <summary>Declared parts in manifest order. Each part's Product is its canonical name.
        ''' Assign FindPart's result to KitAboutModel.Identity to use the part's own artwork.</summary>
        Public ReadOnly Property Parts As IReadOnlyList(Of KitProductIdentity)
        Public ReadOnly Property Exe As String
        Public ReadOnly Property MultiWindow As Boolean

        ''' <summary>Returns the first part matching its name or executable filename, or Nothing.</summary>
        Public Function FindPart(nameOrExe As String) As KitProductIdentity
            If String.IsNullOrWhiteSpace(nameOrExe) Then Return Nothing
            For Each part As KitProductIdentity In Parts
                If String.Equals(part.Product, nameOrExe, StringComparison.OrdinalIgnoreCase) OrElse
                   String.Equals(part.Exe, nameOrExe, StringComparison.OrdinalIgnoreCase) Then Return part
            Next
            Return Nothing
        End Function

        ''' <summary>Returns the first rendition matching <paramref name="surfaceId"/>, or Nothing.</summary>
        Public Function FindRendition(surfaceId As String) As KitIdentityRendition
            If String.IsNullOrEmpty(surfaceId) Then Return Nothing
            For Each r As KitIdentityRendition In Renditions
                If String.Equals(r.Surface, surfaceId, StringComparison.Ordinal) Then Return r
            Next
            Return Nothing
        End Function

        ''' <summary>Returns the app.about rendition declared by the manifest, or Nothing.</summary>
        Public Function FindAboutRendition() As KitIdentityRendition
            Return FindRendition(AboutSurfaceId)
        End Function

        Public Shared Function EmptyDegraded(Optional problem As String = Nothing) As KitProductIdentity
            Dim list As New List(Of String)()
            If Not String.IsNullOrWhiteSpace(problem) Then list.Add(problem)
            Return New KitProductIdentity(
                schemaVersion:=0,
                product:="",
                family:=Nothing,
                familySha256:=Nothing,
                masterSvg:=Nothing,
                masterRaster:=Nothing,
                masterSmall:=Nothing,
                masterMono:=Nothing,
                masterBackground:=Nothing,
                masterSha256:=Nothing,
                generator:="",
                renditions:=New ReadOnlyCollection(Of KitIdentityRendition)(Array.Empty(Of KitIdentityRendition)()),
                isLoaded:=False,
                problems:=New ReadOnlyCollection(Of String)(list))
        End Function

        ''' <summary>Parses a PRODUCT-IDENTITY manifest JSON string. Never throws.</summary>
        Public Shared Function Parse(json As String) As KitProductIdentity
            If String.IsNullOrWhiteSpace(json) Then
                Return EmptyDegraded("PRODUCT-IDENTITY manifest JSON is empty.")
            End If

            Try
                Using doc As JsonDocument = JsonDocument.Parse(json, JsonOptions)
                    Dim root As JsonElement = doc.RootElement
                    If root.ValueKind <> JsonValueKind.Object Then
                        Return EmptyDegraded("PRODUCT-IDENTITY manifest root must be a JSON object.")
                    End If

                    Dim schemaVersion As Integer = 0
                    Dim schemaProp As JsonElement
                    If root.TryGetProperty("schemaVersion", schemaProp) AndAlso schemaProp.ValueKind = JsonValueKind.Number Then
                        schemaProp.TryGetInt32(schemaVersion)
                    End If
                    If schemaVersion <> SupportedSchemaVersion Then
                        Return EmptyDegraded("Unsupported PRODUCT-IDENTITY schemaVersion: " &
                                             schemaVersion.ToString(Globalization.CultureInfo.InvariantCulture) & ".")
                    End If

                    Return ReadIdentity(root, schemaVersion, ReadString(root, "product"))
                End Using
            Catch ex As JsonException
                Return EmptyDegraded("Malformed PRODUCT-IDENTITY manifest JSON: " & ex.Message)
            Catch ex As Exception
                Return EmptyDegraded("Failed to parse PRODUCT-IDENTITY manifest: " & ex.Message)
            End Try
        End Function

        Private Shared Function ReadIdentity(root As JsonElement, schemaVersion As Integer, product As String,
                                             Optional exe As String = Nothing) As KitProductIdentity
            Dim problems As New List(Of String)()
            Dim parts As IReadOnlyList(Of KitProductIdentity) = Array.Empty(Of KitProductIdentity)()
            If exe Is Nothing Then parts = ReadParts(root, schemaVersion, problems)

            Dim masterSvg As String = Nothing
            Dim masterRaster As String = Nothing
            Dim masterSmall As String = Nothing
            Dim masterMono As String = Nothing
            Dim masterBackground As String = Nothing
            Dim masterSha As String = Nothing
            Dim masterProp As JsonElement
            If root.TryGetProperty("master", masterProp) AndAlso masterProp.ValueKind = JsonValueKind.Object Then
                masterSvg = ReadOptionalString(masterProp, "svg")
                masterRaster = ReadOptionalString(masterProp, "raster")
                masterSmall = ReadOptionalString(masterProp, "small")
                masterMono = ReadOptionalString(masterProp, "mono")
                masterBackground = ReadOptionalString(masterProp, "background")
                masterSha = ReadOptionalString(masterProp, "sha256")
            End If

            Dim renditions As New List(Of KitIdentityRendition)()
            Dim renditionsProp As JsonElement
            If root.TryGetProperty("renditions", renditionsProp) Then
                If renditionsProp.ValueKind = JsonValueKind.Array Then
                    For Each item As JsonElement In renditionsProp.EnumerateArray()
                        If item.ValueKind <> JsonValueKind.Object Then
                            problems.Add("Skipped non-object rendition entry.")
                            Continue For
                        End If
                        renditions.Add(New KitIdentityRendition(
                            surface:=ReadString(item, "surface"),
                            path:=ReadString(item, "path"),
                            format:=ReadString(item, "format"),
                            width:=ReadOptionalInt(item, "width"),
                            height:=ReadOptionalInt(item, "height"),
                            sha256:=ReadString(item, "sha256"),
                            buildOnly:=ReadOptionalBool(item, "buildOnly"),
                            renderedFrom:=ReadOptionalString(item, "renderedFrom"),
                            source:=ReadOptionalString(item, "source"),
                            licence:=ReadOptionalString(item, "licence")))
                    Next
                Else
                    problems.Add("Property 'renditions' must be an array.")
                End If
            End If

            Return New KitProductIdentity(
                schemaVersion:=schemaVersion,
                product:=product,
                exe:=exe,
                multiWindow:=exe IsNot Nothing AndAlso ReadOptionalBool(root, "multiWindow"),
                parts:=parts,
                family:=ReadOptionalString(root, "family"),
                familySha256:=ReadOptionalString(root, "family.sha256"),
                masterSvg:=masterSvg,
                masterRaster:=masterRaster,
                masterSmall:=masterSmall,
                masterMono:=masterMono,
                masterBackground:=masterBackground,
                masterSha256:=masterSha,
                generator:=ReadString(root, "generator"),
                renditions:=New ReadOnlyCollection(Of KitIdentityRendition)(renditions),
                isLoaded:=True,
                problems:=New ReadOnlyCollection(Of String)(problems))
        End Function

        Private Shared Function ReadParts(root As JsonElement, schemaVersion As Integer,
                                          problems As List(Of String)) As IReadOnlyList(Of KitProductIdentity)
            Dim entries As JsonElement
            If Not root.TryGetProperty("parts", entries) Then Return Array.Empty(Of KitProductIdentity)()
            If entries.ValueKind <> JsonValueKind.Array Then
                problems.Add("Property 'parts' must be an array.")
                Return Array.Empty(Of KitProductIdentity)()
            End If

            Dim parts As New List(Of KitProductIdentity)()
            For Each entry As JsonElement In entries.EnumerateArray()
                If entry.ValueKind <> JsonValueKind.Object Then
                    problems.Add("Skipped non-object part entry.")
                    Continue For
                End If
                Dim name As String = ReadString(entry, "name")
                Dim exe As String = ReadString(entry, "exe")
                If String.IsNullOrWhiteSpace(name) AndAlso String.IsNullOrWhiteSpace(exe) Then
                    problems.Add("Skipped part without a name or executable.")
                    Continue For
                End If
                Dim part As KitProductIdentity = ReadIdentity(entry, schemaVersion, name, exe)
                parts.Add(part)
                For Each problem As String In part.Problems
                    problems.Add("Part '" & If(String.IsNullOrWhiteSpace(name), exe, name) & "': " & problem)
                Next
            Next
            Return parts.AsReadOnly()
        End Function

        ''' <summary>Reads a PRODUCT-IDENTITY manifest from <paramref name="stream"/> without closing it. Never throws.</summary>
        Public Shared Function LoadFromStream(stream As Stream) As KitProductIdentity
            If stream Is Nothing Then Return EmptyDegraded("PRODUCT-IDENTITY manifest stream is null.")
            Try
                Using reader As New StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks:=True, bufferSize:=4096, leaveOpen:=True)
                    Return Parse(reader.ReadToEnd())
                End Using
            Catch ex As Exception
                Return EmptyDegraded("Failed to read PRODUCT-IDENTITY manifest stream: " & ex.Message)
            End Try
        End Function

        ''' <summary>Reads a PRODUCT-IDENTITY manifest from disk. Never throws.</summary>
        Public Shared Function LoadFromFile(path As String) As KitProductIdentity
            If String.IsNullOrWhiteSpace(path) Then Return EmptyDegraded("PRODUCT-IDENTITY manifest path is empty.")
            Try
                If Not File.Exists(path) Then
                    Return EmptyDegraded("PRODUCT-IDENTITY manifest file not found: " & path)
                End If
                Return Parse(File.ReadAllText(path, Encoding.UTF8))
            Catch ex As Exception
                Return EmptyDegraded("Failed to read PRODUCT-IDENTITY manifest file: " & ex.Message)
            End Try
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

        Private Shared Function ReadOptionalInt(obj As JsonElement, propertyName As String) As Integer?
            Dim value As JsonElement
            Dim parsed As Integer
            If obj.TryGetProperty(propertyName, value) AndAlso value.ValueKind = JsonValueKind.Number AndAlso value.TryGetInt32(parsed) Then
                Return parsed
            End If
            Return Nothing
        End Function

        Private Shared Function ReadOptionalBool(obj As JsonElement, propertyName As String) As Boolean
            Dim value As JsonElement
            If obj.TryGetProperty(propertyName, value) Then
                If value.ValueKind = JsonValueKind.True Then Return True
                If value.ValueKind = JsonValueKind.False Then Return False
            End If
            Return False
        End Function

    End Class

End Namespace
