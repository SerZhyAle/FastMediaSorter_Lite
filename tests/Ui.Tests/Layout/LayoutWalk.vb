Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports System.Text
Imports System.Text.Json
Imports Fms.UiKit.Model
Imports Fms.UiKit.Probe
Imports Fms.UiKit.Shell
Imports Xunit

<Collection("UiSerial")>
Public Class LayoutWalk

    Private Shared ReadOnly Utf8NoBom As New UTF8Encoding(False)

    ''' <summary>One row per page and per dialog scene of a window: {entry}, entry = "&lt;page id&gt;" or "dialog:&lt;id&gt;".</summary>
    Public Shared Function Entries(windowId As String) As IEnumerable(Of Object())
        Dim rows As New List(Of Object())()
        Using SceneLanguage.Apply("ru")
            Dim program As String = Catalogs.ProgramOf(windowId)
            Dim cat As KitCatalog = Catalogs.Build(program, "default")
            Dim spec As WindowSpec = cat.Find(windowId)
            If spec IsNot Nothing Then
                Dim tree As NavTree = If(spec.Tree IsNot Nothing, spec.Tree.Invoke(), Nothing)
                For Each page As PageNode In ModelWalk.Pages(tree)
                    If page IsNot Nothing AndAlso Not String.IsNullOrEmpty(page.Id) Then
                        rows.Add(New Object() {page.Id})
                    End If
                Next
            End If
            If cat.Dialogs IsNot Nothing Then
                For Each dlg As DialogScene In cat.Dialogs
                    If dlg IsNot Nothing AndAlso String.Equals(dlg.WindowId, windowId, StringComparison.Ordinal) Then
                        rows.Add(New Object() {"dialog:" & dlg.Id})
                    End If
                Next
            End If
        End Using
        If rows.Count = 0 Then
            rows.Add(New Object() {"-"})
        End If
        Return rows
    End Function

    <StaTheory> <MemberData(NameOf(Entries), "settings")>
    <Trait("Kind", "UiLayout")> <Trait("Window", "settings")>
    Public Sub Settings(entry As String)
        Walk("settings", entry)
    End Sub

    <StaTheory> <MemberData(NameOf(Entries), "files")>
    <Trait("Kind", "UiLayout")> <Trait("Window", "files")>
    Public Sub Files(entry As String)
        Walk("files", entry)
    End Sub

    <StaTheory> <MemberData(NameOf(Entries), "editor")>
    <Trait("Kind", "UiLayout")> <Trait("Window", "editor")>
    Public Sub Editor(entry As String)
        Walk("editor", entry)
    End Sub

    <StaTheory> <MemberData(NameOf(Entries), "ask")>
    <Trait("Kind", "UiLayout")> <Trait("Window", "ask")>
    Public Sub Ask(entry As String)
        Walk("ask", entry)
    End Sub

    <StaTheory> <MemberData(NameOf(Entries), "share-main")>
    <Trait("Kind", "UiLayout")> <Trait("Window", "share-main")>
    Public Sub ShareMain(entry As String)
        Walk("share-main", entry)
    End Sub

    <StaTheory> <MemberData(NameOf(Entries), "scheduled-manager")>
    <Trait("Kind", "UiLayout")> <Trait("Window", "scheduled-manager")>
    Public Sub ScheduledManager(entry As String)
        Walk("scheduled-manager", entry)
    End Sub

    <StaTheory> <MemberData(NameOf(Entries), "exchange-server")>
    <Trait("Kind", "UiLayout")> <Trait("Window", "exchange-server")>
    Public Sub ExchangeServer(entry As String)
        Walk("exchange-server", entry)
    End Sub

    <StaTheory> <MemberData(NameOf(Entries), "hotkeys")>
    <Trait("Kind", "UiLayout")> <Trait("Window", "hotkeys")>
    Public Sub Hotkeys(entry As String)
        Walk("hotkeys", entry)
    End Sub

    <StaTheory> <MemberData(NameOf(Entries), "spike-text")>
    <Trait("Kind", "UiLayout")> <Trait("Window", "spike-text")>
    Public Sub SpikeText(entry As String)
        Walk("spike-text", entry)
    End Sub

    <StaTheory> <MemberData(NameOf(Entries), "kit-fixture")>
    <Trait("Kind", "UiLayout")> <Trait("Window", "kit-fixture")>
    Public Sub KitFixture(entry As String)
        Walk("kit-fixture", entry)
    End Sub

    Private Shared Sub Walk(windowId As String, entry As String)
        Sta.Run(
            Sub()
                Dim request As ProbeRequest = ProbeRequest.Load()
                If String.Equals(entry, "-", StringComparison.Ordinal) Then
                    AppendSummary(request, windowId, entry, 0, 0, 0, 1)
                    Return
                End If

                Dim isDialog As Boolean = entry.StartsWith("dialog:", StringComparison.Ordinal)
                Dim targetId As String = If(isDialog, entry.Substring("dialog:".Length), entry)

                If Not EntryMatchesRequest(request, isDialog, targetId) Then
                    Return
                End If

                Dim program As String = Catalogs.ProgramOf(windowId)
                Dim baseHost = Catalogs.Host(program)
                Dim initialCatalog As KitCatalog
                Using SceneLanguage.Apply("ru")
                    initialCatalog = Catalogs.Build(program, "default")
                End Using
                KitApp.EnsureForTest(baseHost, initialCatalog)

                Dim setsWithWindow As List(Of String) = ResolveSetsWithEntry(initialCatalog, windowId, isDialog, targetId)
                Dim declaredStates As List(Of String) = ResolveDeclaredStates(initialCatalog, windowId, isDialog, targetId)
                Dim scenes As List(Of ProbeScene) = ProbeMatrix.Scenes(request, SceneLanguage.Codes, setsWithWindow, declaredStates, isDialog)

                If scenes.Count = 0 Then
                    AppendSummary(request, windowId, entry, 0, 0, 0, 1)
                    Return
                End If

                Dim allFaults As New List(Of String)()
                Dim evaluatedScenes As Integer = 0
                Dim faultScenes As Integer = 0
                Dim notApplicable As Integer = 0

                For Each scene As ProbeScene In scenes
                    Using SceneLanguage.Apply(scene.Language)
                        Dim dataState As String = If(Catalogs.Produces(program, scene.State), scene.State, "default")
                        Dim cat As KitCatalog = Catalogs.Build(program, dataState)
                        Dim opts As New ProbeOptions With {.DataState = Catalogs.Produces(program, scene.State)}
                        Dim applicable As Boolean = False
                        Dim faults As List(Of ProbeFault)

                        If isDialog Then
                            Dim dlgScene As DialogScene = FindDialog(cat, windowId, targetId)
                            If dlgScene Is Nothing OrElse dlgScene.Build Is Nothing Then
                                notApplicable += 1
                                Continue For
                            End If
                            Dim dlgSpec As DialogSpec = dlgScene.Build.Invoke(scene.State)
                            If dlgSpec Is Nothing Then
                                notApplicable += 1
                                Continue For
                            End If
                            faults = LayoutProbe.CheckDialog(dlgSpec, scene, baseHost, opts, applicable)
                        Else
                            Dim spec As WindowSpec = cat.Find(windowId)
                            If spec Is Nothing Then
                                notApplicable += 1
                                Continue For
                            End If
                            faults = LayoutProbe.Check(spec, targetId, scene, baseHost, opts, applicable)
                        End If

                        If Not applicable Then
                            notApplicable += 1
                            Continue For
                        End If

                        evaluatedScenes += 1
                        If faults.Count > 0 Then
                            faultScenes += 1
                            For Each f As ProbeFault In faults
                                allFaults.Add(f.ToString())
                            Next
                        End If
                    End Using
                Next

                AppendFaults(request, allFaults)
                AppendSummary(request, windowId, entry, evaluatedScenes, faultScenes, allFaults.Count, notApplicable)

                Assert.True(allFaults.Count = 0,
                            String.Join(Environment.NewLine, allFaults.Take(5)) &
                            If(allFaults.Count > 5, Environment.NewLine & $".. and {allFaults.Count - 5} more", ""))
            End Sub)
    End Sub

    Private Shared Function EntryMatchesRequest(request As ProbeRequest, isDialog As Boolean, targetId As String) As Boolean
        Dim hasPages As Boolean = request.Pages IsNot Nothing AndAlso request.Pages.Length > 0
        Dim hasDialogs As Boolean = request.Dialogs IsNot Nothing AndAlso request.Dialogs.Length > 0
        If Not hasPages AndAlso Not hasDialogs Then Return True
        If isDialog Then
            If Not hasDialogs Then Return False
            Return request.Dialogs.Any(Function(d) String.Equals(d, "all", StringComparison.OrdinalIgnoreCase) OrElse
                                                   String.Equals(d, targetId, StringComparison.Ordinal))
        Else
            If Not hasPages Then Return False
            Return request.Pages.Any(Function(p) String.Equals(p, "all", StringComparison.OrdinalIgnoreCase) OrElse
                                                 String.Equals(p, targetId, StringComparison.Ordinal))
        End If
    End Function

    Private Shared Function ResolveSetsWithEntry(catalog As KitCatalog, windowId As String,
                                                 isDialog As Boolean, targetId As String) As List(Of String)
        Dim sets As New List(Of String)()
        Dim spec As WindowSpec = catalog.Find(windowId)
        If isDialog Then
            For Each s As String In SceneSets.Ids
                If spec Is Nothing OrElse WindowPresentInSet(spec, s) Then
                    sets.Add(s)
                End If
            Next
            Return sets
        End If
        If spec Is Nothing Then Return sets
        Dim tree As NavTree = If(spec.Tree IsNot Nothing, spec.Tree.Invoke(), Nothing)
        For Each s As String In SceneSets.Ids
            Dim parts = SceneSets.Parts(s)
            If ModelWalk.Entries(tree, parts).Any(Function(e) String.Equals(e.Id, targetId, StringComparison.Ordinal)) Then
                sets.Add(s)
            End If
        Next
        Return sets
    End Function

    Private Shared Function WindowPresentInSet(spec As WindowSpec, setId As String) As Boolean
        Dim tree As NavTree = If(spec.Tree IsNot Nothing, spec.Tree.Invoke(), Nothing)
        If tree Is Nothing Then Return True
        Return ModelWalk.Entries(tree, SceneSets.Parts(setId)).Count > 0
    End Function

    Private Shared Function ResolveDeclaredStates(catalog As KitCatalog, windowId As String,
                                                  isDialog As Boolean, targetId As String) As List(Of String)
        Dim states As New List(Of String)()
        If isDialog Then Return states
        Dim spec As WindowSpec = catalog.Find(windowId)
        If spec Is Nothing Then Return states
        Dim tree As NavTree = If(spec.Tree IsNot Nothing, spec.Tree.Invoke(), Nothing)
        Dim page = ModelWalk.Pages(tree).FirstOrDefault(Function(p) String.Equals(p.Id, targetId, StringComparison.Ordinal))
        If page Is Nothing OrElse page.Content Is Nothing Then Return states
        Dim content = page.Content.Invoke()
        Dim cp = TryCast(content, CustomPage)
        If cp IsNot Nothing AndAlso cp.Scenes IsNot Nothing Then
            For Each sc As ProbeSceneSpec In cp.Scenes
                If sc IsNot Nothing AndAlso Not String.IsNullOrEmpty(sc.State) AndAlso Not states.Contains(sc.State) Then
                    states.Add(sc.State)
                End If
            Next
        End If
        Dim lp = TryCast(content, ListPage)
        If lp IsNot Nothing AndAlso lp.Views IsNot Nothing Then
            For Each v As ListPageView In lp.Views
                If v IsNot Nothing AndAlso Not String.IsNullOrEmpty(v.Id) Then
                    Dim st As String = "view:" & v.Id
                    If Not states.Contains(st) Then states.Add(st)
                End If
            Next
        End If
        Return states
    End Function

    Private Shared Function FindDialog(catalog As KitCatalog, windowId As String, dialogId As String) As DialogScene
        If catalog Is Nothing OrElse catalog.Dialogs Is Nothing Then Return Nothing
        Return catalog.Dialogs.FirstOrDefault(Function(d) d IsNot Nothing AndAlso
                                                          String.Equals(d.WindowId, windowId, StringComparison.Ordinal) AndAlso
                                                          String.Equals(d.Id, dialogId, StringComparison.Ordinal))
    End Function

    Private Shared Sub AppendFaults(request As ProbeRequest, faults As List(Of String))
        If faults.Count = 0 OrElse String.IsNullOrWhiteSpace(request.FaultFile) Then Return
        Dim dir As String = Path.GetDirectoryName(request.FaultFile)
        If Not String.IsNullOrEmpty(dir) Then Directory.CreateDirectory(dir)
        File.AppendAllLines(request.FaultFile, faults, Utf8NoBom)
    End Sub

    Private Shared Sub AppendSummary(request As ProbeRequest, windowId As String, entry As String,
                                     scenes As Integer, faultScenes As Integer, faults As Integer,
                                     notApplicable As Integer)
        If String.IsNullOrWhiteSpace(request.SummaryFile) Then Return
        Dim dir As String = Path.GetDirectoryName(request.SummaryFile)
        If Not String.IsNullOrEmpty(dir) Then Directory.CreateDirectory(dir)
        Dim line As String = JsonSerializer.Serialize(New Dictionary(Of String, Object) From {
            {"window", windowId},
            {"entry", entry},
            {"scenes", scenes},
            {"faultScenes", faultScenes},
            {"faults", faults},
            {"notApplicable", notApplicable}
        })
        File.AppendAllText(request.SummaryFile, line & Environment.NewLine, Utf8NoBom)
    End Sub

End Class
