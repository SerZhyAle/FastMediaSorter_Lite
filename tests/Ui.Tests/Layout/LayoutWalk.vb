Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports System.IO
Imports System.Text
Imports System.Text.Json
Imports System.Windows
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Probe
Imports Sza.UiKit.Shell
Imports Xunit

<Collection("UiSerial")>
Public Class LayoutWalk

    Private Shared ReadOnly Utf8NoBom As New UTF8Encoding(False)

    ''' <summary>One row per page and per dialog scene of a window: {entry}, entry = "&lt;page id&gt;" or "dialog:&lt;id&gt;".</summary>
    Public Shared Function Entries(windowId As String) As IEnumerable(Of Object())
        Dim rows As New List(Of Object())()
        Using SceneLanguage.Apply("ru")
            For Each program As String In Catalogs.ProgramsOf(windowId)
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
            Next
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

    <StaTheory> <MemberData(NameOf(Entries), "scheduled-history")>
    <Trait("Kind", "UiLayout")> <Trait("Window", "scheduled-history")>
    Public Sub ScheduledHistory(entry As String)
        Walk("scheduled-history", entry)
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

    <StaTheory> <MemberData(NameOf(Entries), "external-control")>
    <Trait("Kind", "UiLayout")> <Trait("Window", "external-control")>
    Public Sub ExternalControl(entry As String)
        Walk("external-control", entry)
    End Sub

    <StaTheory> <MemberData(NameOf(Entries), "photo-compare")>
    <Trait("Kind", "UiLayout")> <Trait("Window", "photo-compare")>
    Public Sub PhotoCompare(entry As String)
        Walk("photo-compare", entry)
    End Sub

    <StaTheory> <MemberData(NameOf(Entries), "my-devices")>
    <Trait("Kind", "UiLayout")> <Trait("Window", "my-devices")>
    Public Sub MyDevices(entry As String)
        Walk("my-devices", entry)
    End Sub

    <StaTheory> <MemberData(NameOf(Entries), "offered-screen")>
    <Trait("Kind", "UiLayout")> <Trait("Window", "offered-screen")>
    Public Sub OfferedScreen(entry As String)
        Walk("offered-screen", entry)
    End Sub

    <StaTheory> <MemberData(NameOf(Entries), "kit-fixture")>
    <Trait("Kind", "UiLayout")> <Trait("Window", "kit-fixture")>
    Public Sub KitFixture(entry As String)
        Walk("kit-fixture", entry)
    End Sub

    ''' <summary>A window, a page or a dialog scene that a catalog declares and no theory above reaches is walked by
    ''' nobody and reported by nobody; this fails on it.</summary>
    <Fact> <Trait("Kind", "UiModel")>
    Public Sub EveryCatalogEntryIsWalked()
        Dim windows As New HashSet(Of String)(StringComparer.Ordinal)
        Dim walked As New HashSet(Of String)(StringComparer.Ordinal)
        For Each method In GetType(LayoutWalk).GetMethods()
            For Each data As MemberDataAttribute In method.GetCustomAttributes(GetType(MemberDataAttribute), False)
                Dim windowId As String = CStr(data.Parameters(0))
                windows.Add(windowId)
                For Each row As Object() In Entries(windowId)
                    walked.Add(windowId & "/" & CStr(row(0)))
                Next
            Next
        Next

        Dim missing As New List(Of String)()
        Using SceneLanguage.Apply("ru")
            For Each program As String In New String() {Catalogs.Viewer, Catalogs.Manager}
                Dim cat As KitCatalog = Catalogs.Build(program, "default")
                For Each spec As WindowSpec In cat.Windows
                    If Not windows.Contains(spec.Id) Then missing.Add($"{program}: window {spec.Id}")
                    Dim tree As NavTree = If(spec.Tree IsNot Nothing, spec.Tree.Invoke(), Nothing)
                    For Each page As PageNode In ModelWalk.Pages(tree)
                        If page IsNot Nothing AndAlso Not String.IsNullOrEmpty(page.Id) AndAlso
                           Not walked.Contains(spec.Id & "/" & page.Id) Then
                            missing.Add($"{program}: page {spec.Id}/{page.Id}")
                        End If
                    Next
                Next
                For Each dlg As DialogScene In cat.Dialogs
                    If dlg IsNot Nothing AndAlso Not walked.Contains(dlg.WindowId & "/dialog:" & dlg.Id) Then
                        missing.Add($"{program}: dialog {dlg.WindowId}/{dlg.Id}")
                    End If
                Next
            Next
        End Using
        Assert.True(missing.Count = 0, "Reached by no LayoutWalk theory: " & String.Join(", ", missing))
    End Sub

    ''' <summary>The longest a layout scene may run (or, before the first scene, the walk may prepare) without finishing.
    ''' A scene takes tens of milliseconds, so a scene still running at this bound is a stall, not slowness (FMSWIN-0451).</summary>
    Private Const SceneStallSeconds As Integer = 30

    Private Shared Sub Walk(windowId As String, entry As String)
        Dim request As ProbeRequest = ProbeRequest.Load()
        ProbeTrail.Reset()
        Try
            Sta.RunBounded(Sub() WalkOnSta(request, windowId, entry),
                           Function(elapsed) StallReport(elapsed))
        Catch stall As StaStallException
            ' A stalled run writes no row of its own and the tools judge from the fault and summary files, so the stall
            ' is written to them before the test fails: Test-UiLayout ends with a verdict, not with a silent pass.
            AppendFaults(request, New List(Of String) From {$"{windowId}/{entry}: {stall.Message}"})
            AppendSummary(request, windowId, entry, 0, 0, 1, 0)
            Throw
        End Try
    End Sub

    ''' <summary>Nothing while the current scene is young; the probe trail once it has run for the bound.</summary>
    Private Shared Function StallReport(elapsed As TimeSpan) As String
        Dim age As Long = ProbeTrail.SceneAgeMs()
        Dim quietMs As Long = If(age >= 0L, age, CLng(elapsed.TotalMilliseconds))
        If quietMs < SceneStallSeconds * 1000L Then Return Nothing
        Return $"layout walk stalled: no scene finished within {SceneStallSeconds} s - {ProbeTrail.Describe()}"
    End Function

    Private Shared Sub WalkOnSta(request As ProbeRequest, windowId As String, entry As String)
        If String.Equals(entry, "-", StringComparison.Ordinal) Then
            AppendSummary(request, windowId, entry, 0, 0, 0, 1)
            Return
        End If

        Dim isDialog As Boolean = entry.StartsWith("dialog:", StringComparison.Ordinal)
        Dim targetId As String = If(isDialog, entry.Substring("dialog:".Length), entry)

        If Not EntryMatchesRequest(request, isDialog, targetId) Then
            Return
        End If

        Dim allFaults As New List(Of String)()
        Dim evaluatedScenes As Integer = 0
        Dim faultScenes As Integer = 0
        Dim skipped As New List(Of ProbeScene)()
        ' Dialog trees already judged; a further set with the same tree text is not judged again.
        Dim judged As New HashSet(Of String)(StringComparer.Ordinal)
        Dim sceneCount As Integer = 0

        For Each program As String In ProgramsDeclaring(windowId, isDialog, targetId)
            Dim initialCatalog As KitCatalog
            Using SceneLanguage.Apply("ru")
                initialCatalog = Catalogs.Build(program, "default")
            End Using
            Dim baseHost = Catalogs.Host(program)
            KitApp.EnsureForTest(baseHost, initialCatalog)

            Dim setsWithWindow As List(Of String) = ResolveSetsWithEntry(initialCatalog, windowId, isDialog, targetId)
            Dim declaredStates As List(Of String) = ResolveDeclaredStates(initialCatalog, windowId, isDialog, targetId)
            Dim scenes As List(Of ProbeScene) = ProbeMatrix.Scenes(request, SceneLanguage.Codes, setsWithWindow, declaredStates, isDialog)
            sceneCount += scenes.Count

            Dim sceneTracePath As String = Environment.GetEnvironmentVariable("FMS_UI_LAYOUT_SCENE_TRACE")
            For Each scene As ProbeScene In scenes
                Dim sceneLabel As String = $"{windowId}/{entry} {scene.LineFields()} interface={scene.InterfacePercent}%"
                ProbeTrail.BeginScene(sceneLabel)
                If Not String.IsNullOrWhiteSpace(sceneTracePath) Then
                    ' Close the file before layout so the scene survives a test-host FailFast.
                    File.AppendAllText(sceneTracePath, sceneLabel & Environment.NewLine, Utf8NoBom)
                End If
                Using SceneLanguage.Apply(scene.Language)
                    Using ManagerAccount.EnterStateScope(program, scene.State)
                        Dim dataState As String = If(Catalogs.Produces(program, scene.State), scene.State, "default")
                        Dim cat As KitCatalog = Catalogs.Build(program, dataState, scene.SetId)
                        Dim opts As New ProbeOptions With {.DataState = Catalogs.Produces(program, scene.State)}
                        Dim applicable As Boolean = False
                        Dim faults As List(Of ProbeFault)

                        If isDialog Then
                            Dim dlgScene As DialogScene = FindDialog(cat, windowId, targetId)
                            If dlgScene Is Nothing Then
                                skipped.Add(scene)
                                Continue For
                            End If
                            ' A state is the fixture's only for a dialog that declares it; for any other the
                            ' default look would pass under the state's name.
                            opts.DataState = opts.DataState AndAlso dlgScene.States IsNot Nothing AndAlso
                                             dlgScene.States.Contains(scene.State, StringComparer.Ordinal)
                            Dim dlgSpec As DialogSpec = opts.BuildDialog(dlgScene, scene.State)
                            If dlgSpec Is Nothing Then
                                skipped.Add(scene)
                                Continue For
                            End If
                            Dim repeated As Boolean = False
                            faults = CheckDialogOnce(dlgSpec, scene, baseHost, opts, judged, applicable, repeated)
                            If repeated Then Continue For
                        Else
                            Dim spec As WindowSpec = cat.Find(windowId)
                            If spec Is Nothing Then
                                skipped.Add(scene)
                                Continue For
                            End If
                            faults = LayoutProbe.Check(spec, targetId, scene, baseHost, opts, applicable)
                        End If

                        If Not applicable Then
                            skipped.Add(scene)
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
                End Using
            Next
        Next

        If sceneCount = 0 Then
            AppendSummary(request, windowId, entry, 0, 0, 0, 1)
            Return
        End If

        AppendFaults(request, allFaults)
        AppendSummary(request, windowId, entry, evaluatedScenes, faultScenes, allFaults.Count, skipped.Count,
                      skipped)

        Assert.True(allFaults.Count = 0,
                    String.Join(Environment.NewLine, allFaults.Take(5)) &
                    If(allFaults.Count > 5, Environment.NewLine & $".. and {allFaults.Count - 5} more", ""))
    End Sub

    ''' <summary>The programs whose catalogs are walked for one entry: every one that declares it, so a window both
    ''' programs declare is judged in each. «ask» keeps its rule of exactly one owner per dialog.</summary>
    Private Shared Function ProgramsDeclaring(windowId As String, isDialog As Boolean, targetId As String) As String()
        Using SceneLanguage.Apply("ru")
            Dim programs As String() = Catalogs.ProgramsOf(windowId)
            If programs.Length = 1 Then Return programs
            If String.Equals(windowId, Catalogs.AskWindow, StringComparison.Ordinal) Then
                Return New String() {Catalogs.ProgramOfDialog(windowId, targetId)}
            End If
            Return programs.Where(
                Function(program)
                    Dim catalog As KitCatalog = Catalogs.Build(program, "default")
                    If isDialog Then Return FindDialog(catalog, windowId, targetId) IsNot Nothing
                    Dim spec As WindowSpec = catalog.Find(windowId)
                    Return spec IsNot Nothing AndAlso ModelWalk.Pages(spec.Tree?.Invoke()).Any(
                        Function(p) String.Equals(p.Id, targetId, StringComparison.Ordinal))
                End Function).ToArray()
        End Using
    End Function

    ''' <summary>LayoutProbe.CheckDialog, except that a set whose built tree reads like one already judged at the same
    ''' axes is reported as repeated and not judged: it cannot add a fault (FMSWIN-1622).</summary>
    Private Shared Function CheckDialogOnce(spec As DialogSpec, scene As ProbeScene, host As IKitHost,
                                            options As ProbeOptions, judged As HashSet(Of String),
                                            ByRef applicable As Boolean, ByRef repeated As Boolean) As List(Of ProbeFault)
        repeated = False
        Using stage As ProbeStage = ProbeStage.ForDialog(spec, scene, LayoutProbe.WrapHost(host, scene), options)
            applicable = stage.StateApplied
            If Not applicable Then Return New List(Of ProbeFault)()
            If Not judged.Add(TreeSignature(stage, spec.Id)) Then
                repeated = True
                Return New List(Of ProbeFault)()
            End If
            Return LayoutProbe.Judge(stage, "dialog", spec.Id, options)
        End Using
    End Function

    ''' <summary>Every scene axis except the set, the binding trace faults and the visible tree: type, id, place,
    ''' state and texts of each element.</summary>
    Private Shared Function TreeSignature(stage As ProbeStage, dialogId As String) As String
        Dim scene As ProbeScene = stage.Scene
        Dim text As New Text.StringBuilder()
        text.Append(String.Join("|", scene.Language, scene.ScalePercent, scene.InterfacePercent, scene.TextPercent,
                    scene.Size, scene.State, scene.Profile, scene.Theme)).Append(ChrW(10))
        Dim trace As New ProbeSink("dialog", dialogId, scene)
        PrecisionRules.TraceErrors(stage, trace)
        For Each fault As ProbeFault In trace.Faults
        text.Append(fault.ToString()).Append(ChrW(10))
        Next
        For Each e As ProbeElement In ProbeWalk.Over(stage).Elements
        Dim fe As FrameworkElement = e.Element
        Dim content As String = ""
        Dim block = TryCast(fe, System.Windows.Controls.TextBlock)
        Dim box = TryCast(fe, System.Windows.Controls.TextBox)
        If block IsNot Nothing Then
            content = New System.Windows.Documents.TextRange(block.ContentStart, block.ContentEnd).Text
        ElseIf box IsNot Nothing Then
            content = box.Text
        End If
        text.Append(String.Join(ChrW(9), fe.GetType().Name, e.Id,
                    e.Bounds.ToString(CultureInfo.InvariantCulture), fe.IsEnabled, fe.Focusable,
                    fe.FlowDirection, content, System.Windows.Automation.AutomationProperties.GetName(fe),
                    System.Windows.Automation.AutomationProperties.GetHelpText(fe), Convert.ToString(fe.ToolTip))).Append(ChrW(10))
        Next
        Return text.ToString()
    End Function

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

    ''' <summary>The states a walk without -States asks for: a dialog's declared ones, «default» and «invalid» when
    ''' it declares none (KIT_API 2.1); a page's probe scenes and list views.</summary>
    Friend Shared Function ResolveDeclaredStates(catalog As KitCatalog, windowId As String,
                                                 isDialog As Boolean, targetId As String) As List(Of String)
        Dim states As New List(Of String)()
        If isDialog Then
            Dim dlgScene As DialogScene = FindDialog(catalog, windowId, targetId)
            If dlgScene IsNot Nothing Then
                states.AddRange(If(dlgScene.States, New String() {"default", "invalid"}))
            End If
            Return states
        End If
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
                                     notApplicable As Integer, Optional skipped As List(Of ProbeScene) = Nothing)
        If String.IsNullOrWhiteSpace(request.SummaryFile) Then Return
        Dim dir As String = Path.GetDirectoryName(request.SummaryFile)
        If Not String.IsNullOrEmpty(dir) Then Directory.CreateDirectory(dir)
        ' KIT_API 7.6: a scene that was not judged is reported by name, so the row says which state in which set.
        Dim skippedNames = If(skipped, New List(Of ProbeScene)()).
            GroupBy(Function(s) Tuple.Create(s.State, s.SetId)).
            Select(Function(g) New Dictionary(Of String, Object) From {
                {"state", g.Key.Item1},
                {"set", g.Key.Item2},
                {"scenes", g.Count()}
            }).
            ToArray()
        Dim line As String = JsonSerializer.Serialize(New Dictionary(Of String, Object) From {
            {"window", windowId},
            {"entry", entry},
            {"scenes", scenes},
            {"faultScenes", faultScenes},
            {"faults", faults},
            {"notApplicable", notApplicable},
            {"notApplicableScenes", skippedNames}
        })
        File.AppendAllText(request.SummaryFile, line & Environment.NewLine, Utf8NoBom)
    End Sub

End Class
