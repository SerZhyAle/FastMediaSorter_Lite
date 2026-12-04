Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports System.Reflection
Imports System.Text.RegularExpressions
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Probe
Imports Xunit

Friend NotInheritable Class ModelRun

    Private Shared ReadOnly BracketMarkRx As New Regex("[\[(]\s*[?!i]\s*[\])]", RegexOptions.Compiled)
    Private Shared ReadOnly IdAlphabetRx As New Regex("^[A-Za-z0-9._-]+$", RegexOptions.Compiled)
    Private Shared ReadOnly CyrillicRx As New Regex("[\u0400-\u04FF]", RegexOptions.Compiled)

    Private Sub New()
    End Sub

    ''' <summary>{program, set id}: both programs x the seven named sets - the rows of every model theory.</summary>
    Public Shared Function Cases() As IEnumerable(Of Object())
        Dim rows As New List(Of Object())()
        For Each program As String In {Catalogs.Viewer, Catalogs.Manager}
            For Each setId As String In SceneSets.Ids
                rows.Add(New Object() {program, setId})
            Next
        Next
        Return rows
    End Function

    Friend Shared Function Catalog(program As String, Optional state As String = "default") As KitCatalog
        Return Catalogs.Build(program, state)
    End Function

    Friend Shared Function Parts(setId As String) As IInstalledParts
        Return SceneSets.Parts(setId)
    End Function

    ''' <summary>"M3 settings/video sharing video_autoplay: no glyph" - the one form of a model fault.</summary>
    Friend Shared Function Line(check As String, windowId As String, pageId As String, setId As String,
                                descriptorId As String, message As String) As String
        Dim w As String = If(String.IsNullOrEmpty(windowId), "-", windowId)
        Dim p As String = If(String.IsNullOrEmpty(pageId), "-", pageId)
        Dim s As String = If(String.IsNullOrEmpty(setId), "-", setId)
        Dim d As String = If(String.IsNullOrEmpty(descriptorId), "-", descriptorId)
        Return $"{check} {w}/{p} {s} {d}: {message}"
    End Function

    ''' <summary>Fails with every line (at most 40, then the count) when the list is not empty.</summary>
    Friend Shared Sub Report(lines As IReadOnlyList(Of String))
        If lines Is Nothing OrElse lines.Count = 0 Then Return
        Dim shown = lines.Take(40).ToList()
        Dim msg As String = String.Join(Environment.NewLine, shown)
        If lines.Count > 40 Then
            msg &= Environment.NewLine & $".. and {lines.Count - 40} more ({lines.Count} total)"
        End If
        Assert.Fail(msg)
    End Sub

    ''' <summary>Design rule 9 (ticket section 6) as text: True for a typed mark or a decorative arrow.</summary>
    Friend Shared Function IsTypedMark(text As String, isCaption As Boolean) As Boolean
        If String.IsNullOrWhiteSpace(text) Then Return False
        Dim trimmed As String = text.Trim()
        If BracketMarkRx.IsMatch(trimmed) Then Return True
        If isCaption Then
            If trimmed.StartsWith("->", StringComparison.Ordinal) OrElse
               trimmed.EndsWith("->", StringComparison.Ordinal) OrElse
               trimmed.StartsWith("=>", StringComparison.Ordinal) OrElse
               trimmed.EndsWith("=>", StringComparison.Ordinal) OrElse
               trimmed.StartsWith(">>", StringComparison.Ordinal) OrElse
               trimmed.EndsWith(">>", StringComparison.Ordinal) OrElse
               trimmed.StartsWith("»", StringComparison.Ordinal) OrElse
               (trimmed.EndsWith("»", StringComparison.Ordinal) AndAlso Not trimmed.Contains("«", StringComparison.Ordinal)) Then
                Return True
            End If
            For Each ch As Char In trimmed
                Dim code As Integer = AscW(ch)
                If (code >= &H2190 AndAlso code <= &H21FF) OrElse
                   code = &H25B6 OrElse code = &H25BA OrElse
                   (code >= &H27A1 AndAlso code <= &H27BF) Then
                    Return True
                End If
            Next
        End If
        Return False
    End Function

    Friend Shared Function IsValidId(id As String) As Boolean
        If String.IsNullOrEmpty(id) Then Return False
        If id.Contains("__", StringComparison.Ordinal) Then Return False
        Return IdAlphabetRx.IsMatch(id)
    End Function

    Friend Shared Function HasCyrillic(text As String) As Boolean
        Return Not String.IsNullOrEmpty(text) AndAlso CyrillicRx.IsMatch(text)
    End Function

    Friend Shared Function SafeTree(window As WindowSpec) As NavTree
        If window Is Nothing OrElse window.Tree Is Nothing Then Return Nothing
        Return window.Tree.Invoke()
    End Function

    Friend Shared Function SafeContent(page As PageNode) As PageContent
        If page Is Nothing OrElse page.Content Is Nothing Then Return Nothing
        Return page.Content.Invoke()
    End Function

    Friend Shared Function AllListsOf(content As PageContent) As List(Of ListSpec)
        Dim lists As New List(Of ListSpec)()
        If content Is Nothing Then Return lists
        Dim lp = TryCast(content, ListPage)
        If lp IsNot Nothing Then
            If lp.List IsNot Nothing Then lists.Add(lp.List)
            If lp.Views IsNot Nothing Then
                For Each v As ListPageView In lp.Views
                    If v IsNot Nothing AndAlso v.List IsNot Nothing Then lists.Add(v.List)
                Next
            End If
        End If
        For Each g As SettingGroup In ModelWalk.GroupsOf(content)
            For Each r As SettingBase In ModelWalk.Rows(g)
                Dim ls = TryCast(r, ListSetting)
                If ls IsNot Nothing AndAlso ls.List IsNot Nothing Then lists.Add(ls.List)
            Next
        Next
        Return lists
    End Function

    Friend Shared Function AllGroupsOfDialog(spec As DialogSpec) As List(Of SettingGroup)
        Dim groups As New List(Of SettingGroup)()
        If spec Is Nothing Then Return groups
        Dim ed = TryCast(spec, EditorDialog)
        If ed IsNot Nothing AndAlso ed.Groups IsNot Nothing Then
            For Each g As SettingGroup In ed.Groups
                If g IsNot Nothing Then groups.Add(g)
            Next
        End If
        Dim wiz = TryCast(spec, WizardDialog)
        If wiz IsNot Nothing AndAlso wiz.Steps IsNot Nothing Then
            For Each st As WizardStep In wiz.Steps
                If st IsNot Nothing AndAlso st.Groups IsNot Nothing Then
                    For Each g As SettingGroup In st.Groups
                        If g IsNot Nothing Then groups.Add(g)
                    Next
                End If
            Next
        End If
        Return groups
    End Function

    Friend Shared Function ColumnsOf(list As ListSpec) As List(Of Object)
        Dim result As New List(Of Object)()
        If list Is Nothing Then Return result
        Dim prop As PropertyInfo = list.GetType().GetProperty("Columns", BindingFlags.Public Or BindingFlags.Instance)
        If prop Is Nothing Then Return result
        Dim raw = TryCast(prop.GetValue(list), IEnumerable)
        If raw Is Nothing Then Return result
        For Each item As Object In raw
            If item IsNot Nothing Then result.Add(item)
        Next
        Return result
    End Function

    Friend Shared Function FacetsOf(list As ListSpec) As List(Of Object)
        Dim result As New List(Of Object)()
        If list Is Nothing Then Return result
        Dim prop As PropertyInfo = list.GetType().GetProperty("Facets", BindingFlags.Public Or BindingFlags.Instance)
        If prop Is Nothing Then Return result
        Dim raw = TryCast(prop.GetValue(list), IEnumerable)
        If raw Is Nothing Then Return result
        For Each item As Object In raw
            If item IsNot Nothing Then result.Add(item)
        Next
        Return result
    End Function

    Friend Shared Function PropString(obj As Object, name As String) As String
        If obj Is Nothing Then Return Nothing
        Dim prop = obj.GetType().GetProperty(name, BindingFlags.Public Or BindingFlags.Instance)
        If prop Is Nothing Then Return Nothing
        Return TryCast(prop.GetValue(obj), String)
    End Function

    Friend Shared Function PropValue(Of T)(obj As Object, name As String, fallback As T) As T
        If obj Is Nothing Then Return fallback
        Dim prop = obj.GetType().GetProperty(name, BindingFlags.Public Or BindingFlags.Instance)
        If prop Is Nothing Then Return fallback
        Dim raw = prop.GetValue(obj)
        If raw Is Nothing Then Return fallback
        Return CType(raw, T)
    End Function

    Private Shared _glyphIds As HashSet(Of String)

    Friend Shared Function KnownGlyphs() As HashSet(Of String)
        If _glyphIds IsNot Nothing Then Return _glyphIds
        Dim result As New HashSet(Of String)(StringComparer.Ordinal)
        Dim dir As String = RepoRoot.Combine("assets", "glyphs")
        If Directory.Exists(dir) Then
            For Each f As String In Directory.GetFiles(dir, "*.svg")
                result.Add(Path.GetFileNameWithoutExtension(f))
            Next
        End If
        _glyphIds = result
        Return result
    End Function

End Class
