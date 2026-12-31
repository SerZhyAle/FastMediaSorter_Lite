Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports System.Text
Imports System.Text.Json
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Probe
Imports Sza.UiKit.Shell
Imports Xunit

Friend NotInheritable Class CaptureRequest
    Public Property Window As String
    Public Property Pages As String() = Array.Empty(Of String)()
    Public Property Dialogs As String() = Array.Empty(Of String)()
    Public Property Themes As String() = {"light"}
    Public Property Scales As Integer() = {100}
    Public Property Languages As String() = {"ru"}
    Public Property Sets As String() = Array.Empty(Of String)()
    Public Property States As String() = {"default"}
    Public Property Size As String = "default"
    Public Property Profile As String = "compact"
    Public Property [Interface] As Integer = 100
    Public Property Text As Integer = 100
    Public Property Shown As Boolean
    Public Property OutDir As String
    Public Property ResultFile As String
    Public Property TreeLabel As String
    ''' <summary>Several requests served by one test host; when set, the outer fields are not read.</summary>
    Public Property Batch As CaptureRequest() = Array.Empty(Of CaptureRequest)()

    Private Shared ReadOnly JsonOptions As New JsonSerializerOptions With {
        .PropertyNameCaseInsensitive = True,
        .PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    }

    Friend Shared Function Load() As CaptureRequest
        Dim path As String = Environment.GetEnvironmentVariable("FMS_UI_CAPTURE_REQUEST")
        If String.IsNullOrWhiteSpace(path) OrElse Not File.Exists(path) Then
            Return Nothing
        End If
        Dim json As String = File.ReadAllText(path)
        Dim req As CaptureRequest = JsonSerializer.Deserialize(Of CaptureRequest)(json, JsonOptions)
        If req Is Nothing Then Return Nothing
        req.Normalize()
        If req.Batch Is Nothing Then req.Batch = Array.Empty(Of CaptureRequest)()
        For Each part As CaptureRequest In req.Batch
            part.Normalize()
        Next
        Return req
    End Function

    Private Sub Normalize()
        Dim req As CaptureRequest = Me
        If req.Pages Is Nothing Then req.Pages = Array.Empty(Of String)()
        If req.Dialogs Is Nothing Then req.Dialogs = Array.Empty(Of String)()
        If req.Themes Is Nothing OrElse req.Themes.Length = 0 Then req.Themes = {"light"}
        If req.Scales Is Nothing OrElse req.Scales.Length = 0 Then req.Scales = {100}
        If req.Languages Is Nothing OrElse req.Languages.Length = 0 Then req.Languages = {"ru"}
        If req.Sets Is Nothing Then req.Sets = Array.Empty(Of String)()
        If req.States Is Nothing OrElse req.States.Length = 0 Then req.States = {"default"}
        If String.IsNullOrWhiteSpace(req.Size) Then req.Size = "default"
        If String.IsNullOrWhiteSpace(req.Profile) Then req.Profile = "compact"
        If req.[Interface] <= 0 Then req.[Interface] = 100
        If req.Text <= 0 Then req.Text = 100
    End Sub

    Friend Shared Sub AppendResult(resultFile As String, filePath As String, status As String, Optional detail As String = Nothing)
        If String.IsNullOrWhiteSpace(resultFile) Then Return
        Dim dir As String = Path.GetDirectoryName(resultFile)
        If Not String.IsNullOrEmpty(dir) Then Directory.CreateDirectory(dir)
        Dim payload As New Dictionary(Of String, Object) From {
            {"file", If(filePath, "")},
            {"status", status}
        }
        If Not String.IsNullOrEmpty(detail) Then
            payload("detail") = detail
        End If
        File.AppendAllText(resultFile, JsonSerializer.Serialize(payload) & Environment.NewLine, New UTF8Encoding(False))
    End Sub
End Class

<Collection("UiSerial")>
Public Class ReviewCapture

    ''' <summary>The entry the capture script runs. Without FMS_UI_CAPTURE_REQUEST it does nothing and passes.</summary>
    <StaFact> <Trait("Kind", "UiLayout")>
    Public Sub Render()
        Dim req As CaptureRequest = CaptureRequest.Load()
        If req Is Nothing OrElse req.Shown Then Return

        Sta.Run(
            Sub()
                Dim hadError As Boolean = False
                Dim firstError As String = Nothing
                Dim programs As String() = Catalogs.ProgramsOf(req.Window)

                Dim entries As List(Of Tuple(Of Boolean, String, String)) = ResolveEntries(programs, req)
                Dim unknown As List(Of String) = FindUnknownEntries(req, entries)
                If unknown.Count > 0 Then
                    Dim message As String = $"unknown capture target(s) for {req.Window}: {String.Join(", ", unknown)}"
                    CaptureRequest.AppendResult(req.ResultFile, "", "error", message)
                    Assert.Fail(message)
                    Return
                End If
                If entries.Count = 0 Then
                    CaptureRequest.AppendResult(req.ResultFile, "", "not-applicable")
                    Return
                End If

                Dim sets As List(Of String) = ResolveSets(programs, req)
                If sets.Count = 0 Then
                    CaptureRequest.AppendResult(req.ResultFile, "", "not-applicable")
                    Return
                End If

                Dim prof As KitProfile = If(String.Equals(req.Profile, "touch", StringComparison.OrdinalIgnoreCase), KitProfile.Touch,
                                            If(String.Equals(req.Profile, "ordinary", StringComparison.OrdinalIgnoreCase), KitProfile.Ordinary, KitProfile.Compact))

                For Each entryPair In entries
                    Dim isDialog As Boolean = entryPair.Item1
                    Dim entryId As String = entryPair.Item2
                    ' KIT_API 7.2: a window id may belong to both programs ("ask"); each entry renders
                    ' against the catalog and host of the program that declares it.
                    Dim program As String = entryPair.Item3
                    Dim baseHost = Catalogs.Host(program)

                    Dim initialCatalog As KitCatalog
                    Using SceneLanguage.Apply("ru")
                        initialCatalog = Catalogs.Build(program, "default")
                    End Using
                    KitApp.EnsureForTest(baseHost, initialCatalog)

                    For Each st As String In req.States
                        For Each setId As String In sets
                            For Each lang As String In req.Languages
                                For Each theme As String In req.Themes
                                    For Each sc As Integer In req.Scales
                                        Dim scene As New ProbeScene With {
                                            .Language = lang,
                                            .ScalePercent = sc,
                                            .InterfacePercent = req.[Interface],
                                            .TextPercent = req.Text,
                                            .Profile = prof,
                                            .Theme = theme,
                                            .SetId = setId,
                                            .Size = req.Size,
                                            .State = st
                                        }
                                        Dim outPath As String = Path.Combine(req.OutDir, CaptureName.FileName(req.Window, entryId, scene))
                                        Try
                                            Using SceneLanguage.Apply(lang)
                                                Using ManagerAccount.EnterStateScope(program, st)
                                                    Dim dataState As String = If(Catalogs.Produces(program, st), st, "default")
                                                    Dim cat As KitCatalog = Catalogs.Build(program, dataState, setId)
                                                    Dim opts As New ProbeOptions With {.DataState = Catalogs.Produces(program, st)}
                                                    If isDialog Then
                                                        Dim dlgScene = FindDialog(cat, req.Window, entryId)
                                                        If dlgScene Is Nothing Then
                                                            CaptureRequest.AppendResult(req.ResultFile, outPath, "not-applicable")
                                                            Continue For
                                                        End If
                                                        Dim dlgSpec = opts.BuildDialog(dlgScene, st)
                                                        If dlgSpec Is Nothing Then
                                                            CaptureRequest.AppendResult(req.ResultFile, outPath, "not-applicable")
                                                            Continue For
                                                        End If
                                                        PageRenderer.SaveDialogPng(dlgSpec, scene, baseHost, outPath, opts)
                                                    Else
                                                        Dim spec = cat.Find(req.Window)
                                                        If spec Is Nothing Then
                                                            CaptureRequest.AppendResult(req.ResultFile, outPath, "not-applicable")
                                                            Continue For
                                                        End If
                                                        PageRenderer.SavePng(spec, entryId, scene, baseHost, outPath, opts)
                                                    End If
                                                End Using
                                            End Using
                                            CaptureRequest.AppendResult(req.ResultFile, outPath, "ok")
                                        Catch ex As BlankRenderException
                                            CaptureRequest.AppendResult(req.ResultFile, outPath, "blank", ex.Message)
                                        Catch ex As InvalidOperationException
                                            CaptureRequest.AppendResult(req.ResultFile, outPath, "not-applicable", ex.Message)
                                        Catch ex As Exception
                                            hadError = True
                                            If firstError Is Nothing Then firstError = ex.Message
                                            CaptureRequest.AppendResult(req.ResultFile, outPath, "error", ex.Message)
                                        End Try
                                    Next
                                Next
                            Next
                        Next
                    Next
                Next

                Assert.False(hadError, If(firstError, "Review capture error"))
            End Sub)
    End Sub

    ''' <summary>Resolves the requested entries across every program of the window (KIT_API 7.2: a window id may
    ''' belong to both programs). Each entry is (dialog?, id, program), the program being the catalog that
    ''' declares it; callers check <see cref="FindUnknownEntries"/> to refuse any requested id no catalog declares.</summary>
    Friend Shared Function ResolveEntries(programs As String(), req As CaptureRequest) As List(Of Tuple(Of Boolean, String, String))
        Dim result As New List(Of Tuple(Of Boolean, String, String))()
        Dim hasPages As Boolean = req.Pages IsNot Nothing AndAlso req.Pages.Length > 0
        Dim hasDialogs As Boolean = req.Dialogs IsNot Nothing AndAlso req.Dialogs.Length > 0

        For Each program As String In programs
            Dim catalog As KitCatalog = Catalogs.Build(program, "default")
            Dim spec As WindowSpec = catalog.Find(req.Window)

            If Not hasPages AndAlso Not hasDialogs Then
                If spec IsNot Nothing Then
                    Dim tree As NavTree = If(spec.Tree IsNot Nothing, spec.Tree.Invoke(), Nothing)
                    Dim firstId As String = spec.FirstPage
                    If String.IsNullOrEmpty(firstId) Then
                        Dim firstPage = ModelWalk.Pages(tree).FirstOrDefault()
                        If firstPage IsNot Nothing Then firstId = firstPage.Id
                    End If
                    If Not String.IsNullOrEmpty(firstId) Then
                        result.Add(Tuple.Create(False, firstId, program))
                    End If
                ElseIf catalog.Dialogs IsNot Nothing Then
                    Dim firstDlg = catalog.Dialogs.FirstOrDefault(Function(d) d IsNot Nothing AndAlso String.Equals(d.WindowId, req.Window, StringComparison.Ordinal))
                    If firstDlg IsNot Nothing Then
                        result.Add(Tuple.Create(True, firstDlg.Id, program))
                    End If
                End If
                If result.Count > 0 Then Return result
                Continue For
            End If

            If hasPages AndAlso spec IsNot Nothing Then
                Dim tree As NavTree = If(spec.Tree IsNot Nothing, spec.Tree.Invoke(), Nothing)
                Dim allPages = ModelWalk.Pages(tree)
                If req.Pages.Any(Function(p) String.Equals(p, "all", StringComparison.OrdinalIgnoreCase)) Then
                    For Each p As PageNode In allPages
                        If p IsNot Nothing AndAlso Not String.IsNullOrEmpty(p.Id) Then
                            result.Add(Tuple.Create(False, p.Id, program))
                        End If
                    Next
                Else
                    For Each reqId As String In req.Pages
                        If allPages.Any(Function(p) p IsNot Nothing AndAlso String.Equals(p.Id, reqId, StringComparison.Ordinal)) Then
                            result.Add(Tuple.Create(False, reqId, program))
                        End If
                    Next
                End If
            End If

            If hasDialogs AndAlso catalog.Dialogs IsNot Nothing Then
                Dim winDialogs = catalog.Dialogs.Where(Function(d) d IsNot Nothing AndAlso String.Equals(d.WindowId, req.Window, StringComparison.Ordinal)).ToList()
                If req.Dialogs.Any(Function(d) String.Equals(d, "all", StringComparison.OrdinalIgnoreCase)) Then
                    For Each d As DialogScene In winDialogs
                        result.Add(Tuple.Create(True, d.Id, program))
                    Next
                Else
                    For Each reqId As String In req.Dialogs
                        If winDialogs.Any(Function(d) String.Equals(d.Id, reqId, StringComparison.Ordinal)) Then
                            result.Add(Tuple.Create(True, reqId, program))
                        End If
                    Next
                End If
            End If
        Next

        ' The file name carries no program: an entry both programs declare is captured once, the last one winning, which is
        ' the picture that used to survive (FMSWIN-1622).
        Return result.GroupBy(Function(e) Tuple.Create(e.Item1, e.Item2)).Select(Function(g) g.Last()).ToList()
    End Function

    ''' <summary>Returns requested page and dialog ids (ignoring "all") that were not resolved by any catalog of the
    ''' window, so a typo beside a valid id is refused instead of silently dropped.</summary>
    Friend Shared Function FindUnknownEntries(req As CaptureRequest, resolved As List(Of Tuple(Of Boolean, String, String))) As List(Of String)
        Dim unknown As New List(Of String)()
        If req Is Nothing Then Return unknown
        If req.Pages IsNot Nothing AndAlso req.Pages.Length > 0 Then
            For Each reqId As String In req.Pages
                If String.IsNullOrEmpty(reqId) OrElse String.Equals(reqId, "all", StringComparison.OrdinalIgnoreCase) Then Continue For
                Dim found As Boolean = resolved IsNot Nothing AndAlso
                    resolved.Any(Function(e) Not e.Item1 AndAlso String.Equals(e.Item2, reqId, StringComparison.Ordinal))
                If Not found Then
                    Dim label As String = $"page '{reqId}'"
                    If Not unknown.Contains(label) Then unknown.Add(label)
                End If
            Next
        End If
        If req.Dialogs IsNot Nothing AndAlso req.Dialogs.Length > 0 Then
            For Each reqId As String In req.Dialogs
                If String.IsNullOrEmpty(reqId) OrElse String.Equals(reqId, "all", StringComparison.OrdinalIgnoreCase) Then Continue For
                Dim found As Boolean = resolved IsNot Nothing AndAlso
                    resolved.Any(Function(e) e.Item1 AndAlso String.Equals(e.Item2, reqId, StringComparison.Ordinal))
                If Not found Then
                    Dim label As String = $"dialog '{reqId}'"
                    If Not unknown.Contains(label) Then unknown.Add(label)
                End If
            Next
        End If
        Return unknown
    End Function

    Friend Shared Function ResolveSets(programs As String(), req As CaptureRequest) As List(Of String)
        If req.Sets IsNot Nothing AndAlso req.Sets.Length > 0 Then
            Return req.Sets.ToList()
        End If
        For Each program As String In programs
            Dim catalog As KitCatalog = Catalogs.Build(program, "default")
            Dim spec As WindowSpec = catalog.Find(req.Window)
            If spec Is Nothing Then Continue For
            Dim tree As NavTree = If(spec.Tree IsNot Nothing, spec.Tree.Invoke(), Nothing)
            For Each s As String In SceneSets.Ids
                If tree Is Nothing OrElse ModelWalk.Entries(tree, SceneSets.Parts(s)).Count > 0 Then
                    Return New List(Of String) From {s}
                End If
            Next
        Next
        Return New List(Of String)()
    End Function

    Friend Shared Function FindDialog(catalog As KitCatalog, windowId As String, dialogId As String) As DialogScene
        If catalog Is Nothing OrElse catalog.Dialogs Is Nothing Then Return Nothing
        Return catalog.Dialogs.FirstOrDefault(Function(d) d IsNot Nothing AndAlso
                                                          String.Equals(d.WindowId, windowId, StringComparison.Ordinal) AndAlso
                                                          String.Equals(d.Id, dialogId, StringComparison.Ordinal))
    End Function

End Class
