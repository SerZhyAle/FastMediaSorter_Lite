#If Not NETFRAMEWORK Then
Option Strict On
Option Explicit On

Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Linq
Imports System.Reflection
Imports System.Text
Imports System.Text.Json
Imports System.Text.RegularExpressions
Imports System.Windows.Forms

''' <summary>
''' CONTEXT-HELP rules 3, 12, 17: in-app context help resolver and launcher.
''' Both F1 and the corner '?' button resolve through the shipped help map.
''' </summary>
Public NotInheritable Class ContextHelp

    Private Sub New()
    End Sub

    Public Class SurfaceEntry
        Public Property id As String = ""
        Public Property name As String = ""
        Public Property type As String = ""
        ''' <summary>The kit window id this row belongs to; a row carries <c>type</c> or <c>window</c>, never both.</summary>
        Public Property window As String = ""
        Public Property form As String = ""
        Public Property help As String = ""
        Public Property parent As String = ""
        ''' <summary>"off" on an inherit row whose surface may take no added control (CONTEXT-HELP 0.2 section 7 item B).</summary>
        Public Property ask As String = ""
        Public Property reason As String = ""
        Public Property pages As List(Of SubordinatePage)
        ''' <summary>CONTEXT-HELP rule 3, second sentence: the controls of this window that have an entry of their own on its page.
        ''' A control not listed here opens the top of the page. Only a <c>page</c> or <c>both</c> row can carry it: an
        ''' <c>inherit</c> row has no page of its own to anchor into.</summary>
        Public Property elements As List(Of ElementEntry)
    End Class

    ''' <summary>One control and the section of the help page that explains it: <c>control</c> is <c>Control.Name</c> (in a row with
    ''' <c>window</c>, the id or the help anchor of a kit row), <c>anchor</c> the id of a section of the topic named by the row's
    ''' <c>help</c> (a section id of scripts/settings-help-copy.json).</summary>
    Public Class ElementEntry
        Public Property control As String = ""
        Public Property anchor As String = ""
    End Class

    Public Class SubordinatePage
        Public Property id As String = ""
        Public Property name As String = ""
        Public Property anchor As String = ""
    End Class

    Public Class HelpMap
        Public Property schemaVersion As Integer
        Public Property product As String = ""
        Public Property helpRoot As String = ""
        Public Property pageTemplate As String = ""
        Public Property index As String = ""
        Public Property surfaces As List(Of SurfaceEntry) = New List(Of SurfaceEntry)()
    End Class

    Private Shared ReadOnly ShippedMap As New Lazy(Of HelpMap)(AddressOf LoadMap)

    Private Shared Function LoadMap() As HelpMap
        Dim stream As Stream = Nothing
        Try
            ' 1. Try manifest resource from executing or calling assembly
            Dim asm = Assembly.GetExecutingAssembly()
            stream = asm.GetManifestResourceStream("help-map.json")
            If stream Is Nothing Then
                For Each res In asm.GetManifestResourceNames()
                    If res.EndsWith("help-map.json", StringComparison.OrdinalIgnoreCase) Then
                        stream = asm.GetManifestResourceStream(res)
                        Exit For
                    End If
                Next
            End If
            If stream IsNot Nothing Then
                Using reader As New StreamReader(stream, Encoding.UTF8)
                    Return ReadMap(reader.ReadToEnd())
                End Using
            End If

            ' 2. Fall back to local file on disk
            Dim diskPath As String = FindHelpMapFile()
            If Not String.IsNullOrEmpty(diskPath) Then
                Return ReadMap(File.ReadAllText(diskPath, Encoding.UTF8))
            End If
        Catch ex As Exception
            AppFileLogger.LogException("ContextHelp.LoadMap", ex)
        Finally
            If stream IsNot Nothing Then stream.Dispose()
        End Try
        Return New HelpMap() With {.schemaVersion = 1}
    End Function

    ''' <summary>Finds a local help-map.json fallback on disk beside the executable or repo root.</summary>
    Friend Shared Function FindHelpMapFile() As String
        Dim candidates As String() = {
            Path.Combine(AppContext.BaseDirectory, "help-map.json"),
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "help-map.json"),
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "help-map.json"),
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "help-map.json"),
            Path.Combine(Environment.CurrentDirectory, "help-map.json")
        }
        For Each candidate In candidates
            If File.Exists(candidate) Then Return candidate
        Next
        Return Nothing
    End Function

    Public Shared ReadOnly Property Inventory As HelpMap
        Get
            Return ShippedMap.Value
        End Get
    End Property

    Public Shared Function ReadMap(json As String) As HelpMap
        If String.IsNullOrWhiteSpace(json) Then Throw New InvalidDataException("Help map is empty.")
        Dim opts As New JsonSerializerOptions With {.PropertyNameCaseInsensitive = True}
        Dim map = JsonSerializer.Deserialize(Of HelpMap)(json, opts)
        If map Is Nothing OrElse map.schemaVersion <> 1 Then
            Throw New InvalidDataException("Unsupported help map version.")
        End If
        Return map
    End Function

    Public Shared Property Launch As Action(Of String) = Sub(path)
        Process.Start(New ProcessStartInfo(path) With {.UseShellExecute = True})
    End Sub

    Friend Shared Property BaseDirectoryOverride As String = Nothing

    Private Shared Function CandidatePaths(relativeFile As String) As String()
        Dim baseDir As String = If(String.IsNullOrEmpty(BaseDirectoryOverride), AppContext.BaseDirectory, BaseDirectoryOverride)
        Dim paths As New List(Of String) From {
            Path.Combine(baseDir, "help", relativeFile),
            Path.Combine(baseDir, "docs", "help", relativeFile),
            Path.Combine(baseDir, "..", "..", "docs", "help", relativeFile),
            Path.Combine(baseDir, "..", "..", "..", "docs", "help", relativeFile),
            Path.Combine(baseDir, "..", "..", "..", "..", "docs", "help", relativeFile),
            Path.Combine(baseDir, "..", "..", "..", "..", "..", "docs", "help", relativeFile)
        }
        If String.IsNullOrEmpty(BaseDirectoryOverride) Then
            paths.Add(Path.Combine(Environment.CurrentDirectory, "docs", "help", relativeFile))
        End If
        Return paths.ToArray()
    End Function

    Public Shared Function SurfaceId(form As Form) As String
        If form Is Nothing Then Return "index"
        Dim formType = form.GetType()
        Dim typeName = formType.Name

        If typeName = "Table_Form" Then
            Dim prop = formType.GetProperty("ActiveHelpPageId", BindingFlags.Public Or BindingFlags.NonPublic Or BindingFlags.Instance)
            If prop IsNot Nothing Then
                Dim val = TryCast(prop.GetValue(form), String)
                If Not String.IsNullOrEmpty(val) Then Return "settings." & val
            End If
        ElseIf typeName = "Share_Settings_Form" Then
            Dim prop = formType.GetProperty("ActiveHelpPageId", BindingFlags.Public Or BindingFlags.NonPublic Or BindingFlags.Instance)
            If prop IsNot Nothing Then
                Dim val = TryCast(prop.GetValue(form), String)
                If Not String.IsNullOrEmpty(val) Then Return "share-settings." & val
            End If
        End If

        Dim fullName = formType.FullName
        Dim surface = Inventory.surfaces.FirstOrDefault(Function(s) String.Equals(s.type, fullName, StringComparison.Ordinal))
        If surface IsNot Nothing Then Return surface.id
        Return "index"
    End Function

    ''' <summary>The row whose page answers <paramref name="id"/>: the surface itself, or its parent along an inherit chain; for a
    ''' page id, the row that declares the page (returned in <paramref name="pageRow"/>). Nothing when no row answers: an unknown
    ''' id, form <c>none</c> or <c>layer</c>.</summary>
    Private Shared Function OwningSurface(map As HelpMap, id As String, ByRef pageRow As SubordinatePage) As SurfaceEntry
        pageRow = Nothing
        If map Is Nothing OrElse String.IsNullOrEmpty(id) Then Return Nothing
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        Dim currentId As String = id

        While True
            Dim surface = map.surfaces.FirstOrDefault(Function(s) String.Equals(s.id, currentId, StringComparison.Ordinal))
            If surface Is Nothing Then
                For Each s In map.surfaces
                    If s.pages IsNot Nothing Then
                        Dim subPage = s.pages.FirstOrDefault(Function(p) String.Equals(p.id, currentId, StringComparison.Ordinal))
                        If subPage IsNot Nothing Then
                            pageRow = subPage
                            Return s
                        End If
                    End If
                Next
                Return Nothing
            End If
            If Not seen.Add(currentId) Then Throw New InvalidDataException("Cyclic help inheritance.")
            If surface.form = "none" OrElse surface.form = "layer" Then Return Nothing
            If surface.form <> "inherit" Then Return surface
            currentId = surface.parent
        End While
        Return Nothing
    End Function

    ''' <summary>Whether the map answers <paramref name="id"/> (a surface or one of its pages) and, with an
    ''' <paramref name="anchor"/>, whether the page that answers declares it: the anchor of a page row, or the anchor or control of
    ''' an element row. The program and the kit's tests ask this one question (CONTEXT-HELP rule 17).</summary>
    Public Shared Function HasTarget(map As HelpMap, id As String, Optional anchor As String = Nothing) As Boolean
        Dim pageRow As SubordinatePage = Nothing
        Dim surface = OwningSurface(map, id, pageRow)
        If surface Is Nothing Then Return False
        If String.IsNullOrEmpty(anchor) Then Return True
        If surface.pages IsNot Nothing AndAlso
           surface.pages.Any(Function(p) String.Equals(p.anchor, anchor, StringComparison.Ordinal)) Then Return True
        Return surface.elements IsNot Nothing AndAlso
               surface.elements.Any(Function(e) String.Equals(e.anchor, anchor, StringComparison.Ordinal) OrElse
                                                String.Equals(e.control, anchor, StringComparison.Ordinal))
    End Function

    ''' <summary>The section id the page of <paramref name="surface"/> knows <paramref name="element"/> by: an element row's
    ''' anchor when <paramref name="element"/> names its control, else <paramref name="element"/> itself.</summary>
    Private Shared Function AnchorFor(surface As SurfaceEntry, element As String) As String
        If String.IsNullOrEmpty(element) OrElse surface.elements Is Nothing Then Return element
        Dim hit = surface.elements.FirstOrDefault(Function(e) String.Equals(e.control, element, StringComparison.Ordinal))
        Return If(hit Is Nothing OrElse String.IsNullOrEmpty(hit.anchor), element, hit.anchor)
    End Function

    Public Shared Function Resolve(id As String, languageCode As String, Optional element As String = Nothing) As String
        Return ResolveRelative(id, languageCode, element)
    End Function

    Friend Shared Function ResolveRelative(id As String, languageCode As String, Optional element As String = Nothing, Optional ByRef hasLocalAsset As Boolean = False) As String
        hasLocalAsset = False
        Dim pageRow As SubordinatePage = Nothing
        Dim surface = OwningSurface(Inventory, id, pageRow)
        If surface Is Nothing Then Return Nothing

        element = AnchorFor(surface, element)
        If String.IsNullOrEmpty(element) AndAlso pageRow IsNot Nothing Then element = pageRow.anchor

        Dim helpName As String = If(Not String.IsNullOrEmpty(surface.help), surface.help, "index")
        Return ResolveTopicRelative(helpName, languageCode, element, hasLocalAsset)
    End Function

    ''' <summary>Resolves a permanent topic id and optional section anchor to a localized relative HTML path,
    ''' checking local disk/embedded resources before falling back to English.</summary>
    Friend Shared Function ResolveTopicRelative(helpName As String, languageCode As String, anchor As String,
                                                ByRef hasLocalAsset As Boolean) As String
        hasLocalAsset = False
        Dim topic As String = If(Not String.IsNullOrEmpty(helpName), helpName, "index")
        Dim locale As String = If(String.IsNullOrEmpty(languageCode), "en", languageCode.ToLowerInvariant())
        If Not IsSupportedLocale(locale) Then locale = "en"

        Dim preferred As String = locale & "/" & topic & ".html"
        Dim target As String = preferred
        If HasAsset(preferred) Then
            hasLocalAsset = True
        ElseIf HasAsset("en/" & topic & ".html") Then
            target = "en/" & topic & ".html"
            hasLocalAsset = True
        ElseIf HasAsset("en/index.html") Then
            target = "en/index.html"
            hasLocalAsset = True
        End If

        If Not String.IsNullOrEmpty(anchor) AndAlso Regex.IsMatch(anchor, "\A[a-zA-Z0-9_\-]+\z") Then
            target &= "#" & anchor
        End If
        Return target
    End Function

    Public Shared Function OnlineUrl(relative As String) As String
        If String.IsNullOrWhiteSpace(relative) Then Return ""
        If relative.Contains("..") Then Return ""
        Dim normalized As String = relative.Replace("\"c, "/"c).TrimStart("/"c)
        If normalized.Length = 0 Then Return ""
        Return SitePages.SiteRoot & "docs/help/" & normalized
    End Function

    Private Shared Function IsSupportedLocale(code As String) As Boolean
        Return Localization.Codes.Contains(code)
    End Function

    Private Shared Function HasAsset(relative As String) As Boolean
        Dim relativeFile As String = relative.Replace("/"c, Path.DirectorySeparatorChar)
        For Each c In CandidatePaths(relativeFile)
            If File.Exists(c) Then Return True
        Next
        ' Check manifest resource
        Dim asm = Assembly.GetExecutingAssembly()
        Return asm.GetManifestResourceNames().Any(Function(n) n.EndsWith(relative.Replace("\"c, "/"c).Replace("/"c, "."), StringComparison.OrdinalIgnoreCase))
    End Function

    ''' <summary>The Control.Name of the help button. It is never an element with an entry of its own: pressing it, or F1 while
    ''' it has the focus, opens the beginning of the help (CONTEXT-HELP 0.3 item K).</summary>
    Public Const HelpButtonName As String = "contextHelp"

    ''' <summary>CONTEXT-HELP rule 3, second sentence: the anchor of the entry that explains the control that has the focus, or
    ''' Nothing when it has none (the top of the surface's help). <paramref name="controlNames"/> is the focused control's
    ''' <c>Name</c> first, then those of its parents outwards, so the innermost control with an entry wins.</summary>
    Public Shared Function ElementFor(map As HelpMap, surfaceId As String, controlNames As IEnumerable(Of String)) As String
        If map Is Nothing OrElse controlNames Is Nothing OrElse String.IsNullOrEmpty(surfaceId) Then Return Nothing
        Dim surface = map.surfaces.FirstOrDefault(Function(row) String.Equals(row.id, surfaceId, StringComparison.Ordinal))
        If surface Is Nothing OrElse surface.elements Is Nothing OrElse surface.elements.Count = 0 Then Return Nothing
        If surface.form <> "page" AndAlso surface.form <> "both" Then Return Nothing
        Dim chain As List(Of String) = controlNames.Where(Function(n) Not String.IsNullOrEmpty(n)).ToList()
        If chain.Contains(HelpButtonName, StringComparer.Ordinal) Then Return Nothing
        For Each controlName As String In chain
            Dim name As String = controlName
            Dim hit = surface.elements.FirstOrDefault(Function(e) String.Equals(e.control, name, StringComparison.Ordinal))
            If hit IsNot Nothing AndAlso Not String.IsNullOrEmpty(hit.anchor) Then Return hit.anchor
        Next
        Return Nothing
    End Function

    ''' <summary>Opens the help of a window; <paramref name="element"/> is the anchor of the entry of the control that had the
    ''' focus when F1 was pressed (<see cref="ElementFor"/>), Nothing for the beginning of the page.</summary>
    Public Shared Sub Open(form As Form, Optional element As String = Nothing)
        If form Is Nothing Then Return
        Dim id = SurfaceId(form)
        Dim s = Inventory.surfaces.FirstOrDefault(Function(row) String.Equals(row.id, id, StringComparison.Ordinal))
        If s IsNot Nothing AndAlso s.form = "layer" Then
            Return
        End If
        Dim lang = Localization.CurrentCode
        Open(id, lang, element)
    End Sub

    Public Shared Sub Open(id As String, language As String, Optional element As String = Nothing)
        Dim hasLocal As Boolean = False
        Dim relative = ResolveRelative(id, language, element, hasLocal)
        OpenResolved(relative, hasLocal)
    End Sub

    ''' <summary>Opens a permanent help topic id resolved outside ContextHelp (for example through KitHelpMap).</summary>
    Friend Shared Sub OpenTopic(helpName As String, language As String, Optional anchor As String = Nothing)
        Dim hasLocal As Boolean = False
        Dim relative As String = ResolveTopicRelative(helpName, language, anchor, hasLocal)
        OpenResolved(relative, hasLocal)
    End Sub

    ''' <summary>Extracts and launches a resolved local help asset, falling back to its published online URL.</summary>
    Friend Shared Sub OpenResolved(relative As String, hasLocal As Boolean)
        If String.IsNullOrEmpty(relative) Then Return
        Try
            Dim target As String = If(hasLocal, Extract(relative), OnlineUrl(relative))
            If hasLocal AndAlso String.IsNullOrEmpty(target) Then target = OnlineUrl(relative)
            If String.IsNullOrEmpty(target) Then Return
            Launch.Invoke(target)
        Catch ex As Exception
            AppFileLogger.LogException("ContextHelp Open failed", ex)
        End Try
    End Sub

    Private Shared ReadOnly ExtractionLock As New Object()

    Public Shared Function Extract(target As String, Optional cacheRoot As String = Nothing) As String
        SyncLock ExtractionLock
            Return ExtractCore(target, cacheRoot)
        End SyncLock
    End Function

    Private Shared Function ExtractCore(target As String, cacheRoot As String) As String
        Dim parts = target.Split("#"c, 2)
        Dim relativeFile = parts(0).Replace("/"c, Path.DirectorySeparatorChar)
        Dim fragment = If(parts.Length > 1, "#" & parts(1), "")

        ' Check traversal
        Dim fullRelative = Path.GetFullPath(Path.Combine("C:\dummy", relativeFile))
        If Not fullRelative.StartsWith("C:\dummy", StringComparison.OrdinalIgnoreCase) Then
            Throw New InvalidDataException("Invalid help asset path.")
        End If

        ' Find source candidate
        Dim existingSource As String = Nothing
        For Each cand In CandidatePaths(relativeFile)
            If File.Exists(cand) Then
                existingSource = Path.GetFullPath(cand)
                Exit For
            End If
        Next

        If Not String.IsNullOrEmpty(cacheRoot) Then
            ' When cacheRoot is explicitly specified, copy existing source or extract resource to cacheRoot
            Directory.CreateDirectory(cacheRoot)
            Dim destFile = Path.Combine(cacheRoot, relativeFile)
            Directory.CreateDirectory(Path.GetDirectoryName(destFile))
            If existingSource IsNot Nothing Then
                File.Copy(existingSource, destFile, True)
            Else
                Dim asm = Assembly.GetExecutingAssembly()
                Dim resName = asm.GetManifestResourceNames().FirstOrDefault(Function(n) n.EndsWith(parts(0).Replace("/"c, "."), StringComparison.OrdinalIgnoreCase))
                If resName IsNot Nothing Then
                    Using stream = asm.GetManifestResourceStream(resName)
                        Using fs As New FileStream(destFile, FileMode.Create, FileAccess.Write, FileShare.Read)
                            stream.CopyTo(fs)
                        End Using
                    End Using
                End If
            End If
            Return (New Uri(destFile)).AbsoluteUri & fragment
        End If

        ' If on disk directly, return directly
        If existingSource IsNot Nothing Then
            Return (New Uri(existingSource)).AbsoluteUri & fragment
        End If

        ' Extract from resources to local appdata cache only when the asset exists.
        Dim asmDef = Assembly.GetExecutingAssembly()
        Dim resDef = asmDef.GetManifestResourceNames().FirstOrDefault(Function(n) n.EndsWith(parts(0).Replace("/"c, "."), StringComparison.OrdinalIgnoreCase))
        If resDef Is Nothing Then Return ""

        Dim root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SZA", "FastMediaSorter", "Help")
        Directory.CreateDirectory(root)
        Dim defaultDest = Path.Combine(root, relativeFile)
        Directory.CreateDirectory(Path.GetDirectoryName(defaultDest))

        Using stream = asmDef.GetManifestResourceStream(resDef)
            Using fs As New FileStream(defaultDest, FileMode.Create, FileAccess.Write, FileShare.Read)
                stream.CopyTo(fs)
            End Using
        End Using

        Return (New Uri(defaultDest)).AbsoluteUri & fragment
    End Function

End Class
#End If
