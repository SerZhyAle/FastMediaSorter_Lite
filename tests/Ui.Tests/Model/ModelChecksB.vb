Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Diagnostics
Imports System.Globalization
Imports System.Reflection
Imports System.Threading
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Sza.UiKit.Probe
Imports Xunit

<Collection("UiSerial")>
Public Class ModelChecksB

    ''' <summary>Fit exception 11-1 of ticket FMSWIN-0393 (structure/sm-account.md 11.5, kit gap K-5): the body of the
    ''' group is one list, so M15 does not count its rows. Each such group is named here as "window/page/group"; a group
    ''' that is not named is judged.</summary>
    Private Shared ReadOnly ListBodyGroups As New HashSet(Of String)(StringComparer.Ordinal) From {
        "settings/recipients/basic",
        "share-main/exchange-account/devices",
        "share-main/exchange-account/name",
        "external-control/external-control/ec-view",
        "external-control/external-control/t4",
        "external-control/external-control/t5",
        "external-control/external-control/c3"}

    ''' <summary>A notice strip: no caption, no rows and no commands, shown only while it has something to say. The kit
    ''' draws its availability as the UI-30 state bar (FMSWIN-0606, FMSWIN-0616), so it is not a group of G27 (M15) and
    ''' does not count toward the groups above a list (M13).</summary>
    Friend Shared Function IsNoticeStrip(g As SettingGroup) As Boolean
        Return String.IsNullOrEmpty(g.Caption) AndAlso (g.Rows Is Nothing OrElse g.Rows.Length = 0) AndAlso
               g.DynamicRows Is Nothing AndAlso g.Commands Is Nothing AndAlso g.HeaderCommands Is Nothing AndAlso
               Not g.Collapsible AndAlso g.Availability IsNot Nothing AndAlso g.VisibleWhen IsNot Nothing
    End Function

    <Theory> <MemberData(NameOf(ModelRun.Cases), MemberType:=GetType(ModelRun))>
    <Trait("Kind", "UiModel")>
    Public Sub M14_LambdaIsQuick(program As String, setId As String)
        Dim lines As New List(Of String)()
        Using SceneLanguage.Apply("ru")
            Dim parts = ModelRun.Parts(setId)
            For Each window In ModelRun.Catalog(program).Windows
                Dim tree = ModelRun.SafeTree(window)
                If tree Is Nothing Then Continue For
                For Each entry In ModelWalk.Entries(tree, parts)
                    TimeLambda(lines, window.Id, entry.Id, setId, entry.Id & ".Availability", entry.Availability)
                    Dim page = TryCast(entry, PageNode)
                    If page Is Nothing Then Continue For
                    Dim content = ModelRun.SafeContent(page)
                    If content Is Nothing Then Continue For
                    TimeLambda(lines, window.Id, page.Id, setId, page.Id & ".State", content.State)
                    TimeCommands(lines, window.Id, page.Id, setId, content.Commands)
                    For Each g As SettingGroup In ModelWalk.GroupsOf(content)
                        TimeLambda(lines, window.Id, page.Id, setId, g.Id & ".Availability", g.Availability)
                        TimeLambda(lines, window.Id, page.Id, setId, g.Id & ".VisibleWhen", g.VisibleWhen)
                        TimeLambda(lines, window.Id, page.Id, setId, g.Id & ".Summary", g.Summary)
                        TimeCommands(lines, window.Id, page.Id, setId, g.Commands)
                        TimeCommands(lines, window.Id, page.Id, setId, g.HeaderCommands)
                        For Each r As SettingBase In ModelWalk.Rows(g)
                            TimeLambda(lines, window.Id, page.Id, setId, r.Id & ".Availability", r.Availability)
                            TimeLambda(lines, window.Id, page.Id, setId, r.Id & ".VisibleWhen", r.VisibleWhen)
                            TimeRowRead(lines, window.Id, page.Id, setId, r)
                        Next
                    Next
                    For Each list As ListSpec In ModelRun.AllListsOf(content)
                        TimeCommands(lines, window.Id, page.Id, setId, list.Commands)
                    Next
                Next
            Next
        End Using
        ModelRun.Report(lines)
    End Sub

    <Theory> <MemberData(NameOf(ModelRun.Cases), MemberType:=GetType(ModelRun))>
    <Trait("Kind", "UiModel")>
    Public Sub M15_GroupHasThreeRows(program As String, setId As String)
        Dim lines As New List(Of String)()
        Using SceneLanguage.Apply("ru")
            Dim parts = ModelRun.Parts(setId)
            For Each window In ModelRun.Catalog(program).Windows
                Dim tree = ModelRun.SafeTree(window)
                If tree Is Nothing Then Continue For
                For Each entry In ModelWalk.Entries(tree, parts)
                    Dim page = TryCast(entry, PageNode)
                    If page Is Nothing Then Continue For
                    Dim sp = TryCast(ModelRun.SafeContent(page), SettingsPage)
                    If sp Is Nothing Then Continue For
                    For Each g As SettingGroup In ModelWalk.Groups(sp)
                        If ModelWalk.StateOf(g, parts).State = PartState.Absent Then Continue For
                        If g.DynamicRows IsNot Nothing Then Continue For
                        If IsNoticeStrip(g) Then Continue For
                        If ListBodyGroups.Contains($"{window.Id}/{page.Id}/{g.Id}") Then Continue For
                        Dim visibleRows As Integer = 0
                        If g.Rows IsNot Nothing Then
                            For Each r As SettingBase In g.Rows
                                If r IsNot Nothing AndAlso ModelWalk.StateOf(r, parts).State <> PartState.Absent Then
                                    visibleRows += 1
                                End If
                            Next
                        End If
                        If visibleRows < 3 Then
                            lines.Add(ModelRun.Line("M15", window.Id, page.Id, setId, g.Id,
                                                    $"SettingsPage group has {visibleRows} rows (minimum 3)"))
                        End If
                    Next
                Next
            Next
        End Using
        ModelRun.Report(lines)
    End Sub

    <Theory> <MemberData(NameOf(ModelRun.Cases), MemberType:=GetType(ModelRun))>
    <Trait("Kind", "UiModel")>
    Public Sub M16_JumpTarget(program As String, setId As String)
        Dim lines As New List(Of String)()
        Using SceneLanguage.Apply("ru")
            Dim parts = ModelRun.Parts(setId)
            Dim cat = ModelRun.Catalog(program)
            For Each window In cat.Windows
                Dim tree = ModelRun.SafeTree(window)
                If tree Is Nothing Then Continue For
                For Each entry In ModelWalk.Entries(tree, parts)
                    Dim jump = TryCast(entry, JumpNode)
                    If jump Is Nothing Then Continue For
                    If String.IsNullOrWhiteSpace(jump.TargetWindow) Then
                        lines.Add(ModelRun.Line("M16", window.Id, "-", setId, jump.Id, "JumpNode declares no TargetWindow"))
                    ElseIf cat.Find(jump.TargetWindow) Is Nothing Then
                        lines.Add(ModelRun.Line("M16", window.Id, "-", setId, jump.Id,
                                                $"JumpNode TargetWindow '{jump.TargetWindow}' is not in catalog"))
                    End If
                Next
            Next
        End Using
        ModelRun.Report(lines)
    End Sub

    <Theory> <MemberData(NameOf(ModelRun.Cases), MemberType:=GetType(ModelRun))>
    <Trait("Kind", "UiModel")>
    Public Sub M17_WriteThenRead(program As String, setId As String)
        Dim lines As New List(Of String)()
        Using SceneLanguage.Apply("ru")
            Dim parts = ModelRun.Parts(setId)
            For Each window In ModelRun.Catalog(program).Windows
                Dim tree = ModelRun.SafeTree(window)
                If tree Is Nothing Then Continue For
                For Each entry In ModelWalk.Entries(tree, parts)
                    Dim page = TryCast(entry, PageNode)
                    If page Is Nothing Then Continue For
                    Dim content = ModelRun.SafeContent(page)
                    If content Is Nothing Then Continue For
                    For Each g As SettingGroup In ModelWalk.GroupsOf(content)
                        For Each r As SettingBase In ModelWalk.Rows(g)
                            If ModelWalk.StateOf(r, parts).State <> PartState.Ready Then Continue For
                            If r.VisibleWhen IsNot Nothing AndAlso Not r.VisibleWhen.Invoke() Then Continue For
                            CheckWriteReadRow(lines, window.Id, page.Id, setId, r)
                        Next
                    Next
                Next
            Next
        End Using
        ModelRun.Report(lines)
    End Sub

    <Theory> <MemberData(NameOf(ModelRun.Cases), MemberType:=GetType(ModelRun))>
    <Trait("Kind", "UiModel")>
    Public Sub M18_OneOffPage(program As String, setId As String)
        Dim lines As New List(Of String)()
        Using SceneLanguage.Apply("ru")
            Dim parts = ModelRun.Parts(setId)
            For Each window In ModelRun.Catalog(program).Windows
                Dim tree = ModelRun.SafeTree(window)
                If tree Is Nothing Then Continue For
                Dim offByPart As New Dictionary(Of String, List(Of String))(StringComparer.Ordinal)
                For Each entry In ModelWalk.Entries(tree, parts)
                    Dim page = TryCast(entry, PageNode)
                    If page Is Nothing OrElse String.IsNullOrEmpty(page.Part) Then Continue For
                    Dim st = ModelWalk.StateOf(page, parts)
                    Dim content = ModelRun.SafeContent(page)
                    If st.State <> PartState.Off AndAlso content IsNot Nothing AndAlso content.State IsNot Nothing Then
                        st = ModelWalk.Resolve(page.Part, content.State, parts)
                    End If
                    If st.State = PartState.Off Then
                        Dim list As List(Of String) = Nothing
                        If Not offByPart.TryGetValue(page.Part, list) Then
                            list = New List(Of String)()
                            offByPart(page.Part) = list
                        End If
                        list.Add(page.Id)
                    End If
                Next
                For Each kv In offByPart
                    If kv.Value.Count > 1 Then
                        lines.Add(ModelRun.Line("M18", window.Id, String.Join(",", kv.Value), setId, kv.Key,
                                                $"part '{kv.Key}' has {kv.Value.Count} Off pages (at most 1)"))
                    End If
                Next
            Next
        End Using
        ModelRun.Report(lines)
    End Sub

    <Theory> <MemberData(NameOf(ModelRun.Cases), MemberType:=GetType(ModelRun))>
    <Trait("Kind", "UiModel")>
    Public Sub M19_SelectionCommandInRowMenu(program As String, setId As String)
        Dim lines As New List(Of String)()
        Using SceneLanguage.Apply("ru")
            Dim parts = ModelRun.Parts(setId)
            For Each window In ModelRun.Catalog(program).Windows
                Dim tree = ModelRun.SafeTree(window)
                If tree Is Nothing Then Continue For
                For Each entry In ModelWalk.Entries(tree, parts)
                    Dim page = TryCast(entry, PageNode)
                    If page Is Nothing Then Continue For
                    Dim content = ModelRun.SafeContent(page)
                    If content Is Nothing Then Continue For
                    For Each list As ListSpec In ModelRun.AllListsOf(content)
                        If list.Commands Is Nothing Then Continue For
                        For Each cmd As KitCommand In list.Commands
                            If cmd IsNot Nothing AndAlso cmd.NeedsSelection AndAlso (cmd.Place And CommandPlace.RowMenu) = 0 Then
                                lines.Add(ModelRun.Line("M19", window.Id, page.Id, setId, cmd.Id,
                                                        "NeedsSelection command is not in RowMenu"))
                            End If
                        Next
                    Next
                Next
            Next
        End Using
        ModelRun.Report(lines)
    End Sub

    <Theory> <MemberData(NameOf(ModelRun.Cases), MemberType:=GetType(ModelRun))>
    <Trait("Kind", "UiModel")>
    Public Sub M20_DetailsPaneIsReadOnly(program As String, setId As String)
        Dim lines As New List(Of String)()
        Using SceneLanguage.Apply("ru")
            Dim parts = ModelRun.Parts(setId)
            For Each window In ModelRun.Catalog(program).Windows
                Dim tree = ModelRun.SafeTree(window)
                If tree Is Nothing Then Continue For
                For Each entry In ModelWalk.Entries(tree, parts)
                    Dim page = TryCast(entry, PageNode)
                    If page Is Nothing Then Continue For
                    Dim content = ModelRun.SafeContent(page)
                    If content Is Nothing Then Continue For
                    For Each list As ListSpec In ModelRun.AllListsOf(content)
                        Dim detailsProp = list.GetType().GetProperty("Details", BindingFlags.Public Or BindingFlags.Instance)
                        If detailsProp Is Nothing Then Continue For
                        Dim detailsDel = TryCast(detailsProp.GetValue(list), [Delegate])
                        If detailsDel Is Nothing Then Continue For
                        Dim src = list.CreateSource()
                        Dim loaded = src.LoadAsync(CancellationToken.None).GetAwaiter().GetResult()
                        If loaded Is Nothing OrElse loaded.Count = 0 Then Continue For
                        Dim groups = TryCast(detailsDel.DynamicInvoke(loaded(0).Source), SettingGroup())
                        If groups Is Nothing Then Continue For
                        For Each g As SettingGroup In groups
                            For Each r As SettingBase In ModelWalk.Rows(g)
                                If IsEditableRow(r) Then
                                    lines.Add(ModelRun.Line("M20", window.Id, page.Id, setId, r.Id,
                                                            $"details pane contains editable row kind {r.GetType().Name}"))
                                End If
                            Next
                        Next
                    Next
                Next
            Next
        End Using
        ModelRun.Report(lines)
    End Sub

    <Theory> <MemberData(NameOf(ModelRun.Cases), MemberType:=GetType(ModelRun))>
    <Trait("Kind", "UiModel")>
    Public Sub M21_AnswerOrder(program As String, setId As String)
        Dim lines As New List(Of String)()
        Using SceneLanguage.Apply("ru")
            Dim host = Catalogs.Host(program)
            For Each dlgScene As DialogScene In ModelRun.Catalog(program).Dialogs
                If dlgScene Is Nothing OrElse dlgScene.Build Is Nothing Then Continue For
                Dim spec = dlgScene.Build.Invoke("default")
                If spec Is Nothing Then Continue For
                Dim answers As DialogAnswer() = If(spec.Answers IsNot Nothing AndAlso spec.Answers.Length > 0,
                                                   spec.Answers,
                                                   AnswerRules.Defaults(spec, host.Strings))
                ' A job that cannot be cancelled draws no answer while it runs: the kit's own default set for it
                ' is empty (AnswerRules.Defaults), and the M21 row of KIT_API does not name an empty set.
                Dim job = TryCast(spec, ProgressDialog)
                Dim answerlessJob = job IsNot Nothing AndAlso Not job.CanCancel AndAlso answers.Length = 0
                If Not answerlessJob Then
                    For Each problem As String In AnswerRules.Problems(answers)
                        lines.Add(ModelRun.Line("M21", dlgScene.WindowId, dlgScene.Id, setId, dlgScene.Id, problem))
                    Next
                End If
                If Not String.Equals(dlgScene.WindowId, "ask", StringComparison.Ordinal) AndAlso
                   spec.Answers IsNot Nothing AndAlso spec.Answers.Length > 1 Then
                    Dim ordered = AnswerRules.Order(spec.Answers)
                    For i As Integer = 0 To ordered.Length - 1
                        If ordered(i) <> i Then
                            lines.Add(ModelRun.Line("M21", dlgScene.WindowId, dlgScene.Id, setId, dlgScene.Id,
                                                    "declared answers break AnswerRules.Order"))
                            Exit For
                        End If
                    Next
                End If
            Next
        End Using
        ModelRun.Report(lines)
    End Sub

    <Theory> <MemberData(NameOf(ModelRun.Cases), MemberType:=GetType(ModelRun))>
    <Trait("Kind", "UiModel")>
    Public Sub M22_FixedColumnsFit(program As String, setId As String)
        Dim lines As New List(Of String)()
        Using SceneLanguage.Apply("ru")
            Dim parts = ModelRun.Parts(setId)
            For Each window In ModelRun.Catalog(program).Windows
                Dim tree = ModelRun.SafeTree(window)
                If tree Is Nothing Then Continue For
                For Each entry In ModelWalk.Entries(tree, parts)
                    Dim page = TryCast(entry, PageNode)
                    If page Is Nothing Then Continue For
                    Dim content = ModelRun.SafeContent(page)
                    If content Is Nothing Then Continue For
                    For Each list As ListSpec In ModelRun.AllListsOf(content)
                        Dim reqs As New List(Of ColumnRequest)()
                        Dim fixedMinSum As Double = 0
                        For Each colObj As Object In ModelRun.ColumnsOf(list)
                            Dim defVis As Boolean = ModelRun.PropValue(colObj, "DefaultVisible", True)
                            If Not defVis Then Continue For
                            Dim priority As Integer = ModelRun.PropValue(colObj, "Priority", 0)
                            Dim required As Boolean = ModelRun.PropValue(colObj, "Required", False)
                            Dim minW As Integer = ModelRun.PropValue(colObj, "MinWidth", 60)
                            Dim maxW As Integer = ModelRun.PropValue(colObj, "MaxWidth", 0)
                            Dim weight As Double = ModelRun.PropValue(colObj, "Weight", 1.0)
                            Dim cid As String = ModelRun.PropString(colObj, "Id")
                            reqs.Add(New ColumnRequest With {
                                .Id = cid,
                                .MinWidth = minW,
                                .MaxWidth = maxW,
                                .Weight = weight,
                                .Priority = priority,
                                .Required = required
                            })
                            If required OrElse priority = 0 Then
                                fixedMinSum += minW
                            End If
                        Next
                        If reqs.Count = 0 Then Continue For
                        Dim dist = ColumnDistributor.Distribute(reqs, window.MinWidth)
                        If fixedMinSum > window.MinWidth Then
                            lines.Add(ModelRun.Line("M22", window.Id, page.Id, setId, list.Id,
                                                    $"fixed columns need {fixedMinSum:0.#} units > MinWidth {window.MinWidth} (distributed sum {dist.Sum(Function(c) c.Width):0.#})"))
                        End If
                    Next
                Next
            Next
        End Using
        ModelRun.Report(lines)
    End Sub

    <Theory> <MemberData(NameOf(ModelRun.Cases), MemberType:=GetType(ModelRun))>
    <Trait("Kind", "UiModel")>
    Public Sub M23_DialogIsInTheCatalog(program As String, setId As String)
        Dim lines As New List(Of String)()
        Using SceneLanguage.Apply("ru")
            Dim cat = ModelRun.Catalog(program)
            Dim catalogIds As New HashSet(Of String)(StringComparer.Ordinal)
            For Each dlgScene As DialogScene In cat.Dialogs
                If dlgScene Is Nothing Then Continue For
                catalogIds.Add(dlgScene.Id)
                If dlgScene.Build IsNot Nothing Then
                    Dim built = dlgScene.Build.Invoke("default")
                    If built IsNot Nothing AndAlso Not String.Equals(built.Id, dlgScene.Id, StringComparison.Ordinal) Then
                        lines.Add(ModelRun.Line("M23", dlgScene.WindowId, dlgScene.Id, setId, dlgScene.Id,
                                                $"DialogScene built dialog with mismatched id '{built.Id}'"))
                    End If
                End If
            Next

            For Each scannedId As String In SourceScans.DialogIds(program)
                If Not catalogIds.Contains(scannedId) Then
                    lines.Add(ModelRun.Line("M23", "-", "-", setId, scannedId,
                                            $"dialog '{scannedId}' in declaration source is not registered in KitCatalog.Dialogs"))
                End If
            Next
        End Using
        ModelRun.Report(lines)
    End Sub

    <Theory> <MemberData(NameOf(ModelRun.Cases), MemberType:=GetType(ModelRun))>
    <Trait("Kind", "UiModel")>
    Public Sub M24_CanvasOnly(program As String, setId As String)
        Dim lines As New List(Of String)()
        Using SceneLanguage.Apply("ru")
            Dim parts = ModelRun.Parts(setId)
            For Each window In ModelRun.Catalog(program).Windows
                If window Is Nothing Then Continue For
                Dim tree = ModelRun.SafeTree(window)
                If tree Is Nothing Then Continue For
                Dim pages = ModelWalk.Pages(tree)

                If window.Kind = WindowKind.Canvas OrElse window.Kind = WindowKind.SinglePage Then
                    If pages.Count <> 1 Then
                        lines.Add(ModelRun.Line("M24", window.Id, "-", setId, window.Id,
                                                $"{window.Kind} window must have exactly 1 PageNode, found {pages.Count}"))
                    ElseIf window.Kind = WindowKind.Canvas Then
                        Dim content = ModelRun.SafeContent(pages(0))
                        If Not (TypeOf content Is CustomPage) Then
                            lines.Add(ModelRun.Line("M24", window.Id, pages(0).Id, setId, pages(0).Id,
                                                    "Canvas window page must be a CustomPage"))
                        End If
                    End If
                End If

                If window.Kind <> WindowKind.Canvas Then
                    For Each entry In ModelWalk.Entries(tree, parts)
                        Dim page = TryCast(entry, PageNode)
                        If page Is Nothing Then Continue For
                        Dim content = ModelRun.SafeContent(page)
                        If content Is Nothing Then Continue For
                        For Each list As ListSpec In ModelRun.AllListsOf(content)
                            If list.Sizing = ColumnSizing.User Then
                                lines.Add(ModelRun.Line("M24", window.Id, page.Id, setId, list.Id, "ColumnSizing.User is Canvas-only"))
                            End If
                            If list.MarkMode Then
                                lines.Add(ModelRun.Line("M24", window.Id, page.Id, setId, list.Id, "MarkMode is Canvas-only"))
                            End If
                            If list.RubberBand Then
                                lines.Add(ModelRun.Line("M24", window.Id, page.Id, setId, list.Id, "RubberBand is Canvas-only"))
                            End If
                            If (list.Presentations And Not ListPresentation.Details) <> 0 OrElse
                               list.DefaultPresentation <> ListPresentation.Details Then
                                lines.Add(ModelRun.Line("M24", window.Id, page.Id, setId, list.Id, "Non-Details presentation is Canvas-only"))
                            End If
                            Dim dragProp = list.GetType().GetProperty("DragOut", BindingFlags.Public Or BindingFlags.Instance)
                            If dragProp IsNot Nothing AndAlso dragProp.GetValue(list) IsNot Nothing Then
                                lines.Add(ModelRun.Line("M24", window.Id, page.Id, setId, list.Id, "DragOut is Canvas-only"))
                            End If
                        Next
                    Next
                End If
            Next
        End Using
        ModelRun.Report(lines)
    End Sub

    <Theory> <MemberData(NameOf(ModelRun.Cases), MemberType:=GetType(ModelRun))>
    <Trait("Kind", "UiModel")>
    Public Sub M25_ListAndDialogShapes(program As String, setId As String)
        Dim lines As New List(Of String)()
        Using SceneLanguage.Apply("ru")
            Dim parts = ModelRun.Parts(setId)
            Dim cat = ModelRun.Catalog(program)
            For Each window In cat.Windows
                Dim tree = ModelRun.SafeTree(window)
                If tree Is Nothing Then Continue For
                Dim allPageIds As New HashSet(Of String)(StringComparer.Ordinal)
                For Each p As PageNode In ModelWalk.Pages(tree)
                    allPageIds.Add(p.Id)
                Next

                For Each entry In ModelWalk.Entries(tree, parts)
                    Dim page = TryCast(entry, PageNode)
                    If page Is Nothing Then Continue For
                    Dim content = ModelRun.SafeContent(page)
                    If content Is Nothing Then Continue For

                    Dim lp = TryCast(content, ListPage)
                    If lp IsNot Nothing AndAlso lp.Views IsNot Nothing AndAlso lp.Views.Length > 0 AndAlso lp.List IsNot Nothing Then
                        lines.Add(ModelRun.Line("M25", window.Id, page.Id, setId, page.Id,
                                                "ListPage sets both Views and List"))
                    End If

                    For Each list As ListSpec In ModelRun.AllListsOf(content)
                        For Each colObj As Object In ModelRun.ColumnsOf(list)
                            Dim edProp = colObj.GetType().GetProperty("Editor", BindingFlags.Public Or BindingFlags.Instance)
                            If edProp Is Nothing OrElse edProp.GetValue(colObj) Is Nothing Then Continue For
                            Dim priority As Integer = ModelRun.PropValue(colObj, "Priority", 0)
                            Dim required As Boolean = ModelRun.PropValue(colObj, "Required", False)
                            If priority > 0 AndAlso Not required Then
                                Dim cid = ModelRun.PropString(colObj, "Id")
                                lines.Add(ModelRun.Line("M25", window.Id, page.Id, setId, cid,
                                                        "ListColumn.Editor sits on a removable column (Priority > 0 and not Required)"))
                            End If
                        Next
                    Next

                    Dim sp = TryCast(content, SettingsPage)
                    If sp IsNot Nothing AndAlso sp.GroupOrder IsNot Nothing Then
                        Dim declaredGroups As New HashSet(Of String)(StringComparer.Ordinal)
                        If sp.Groups IsNot Nothing Then
                            For Each g As SettingGroup In sp.Groups
                                If g IsNot Nothing AndAlso Not String.IsNullOrEmpty(g.Id) Then declaredGroups.Add(g.Id)
                            Next
                        End If
                        Dim order = sp.GroupOrder.Invoke()
                        If order IsNot Nothing Then
                            For Each gid As String In order
                                If Not String.IsNullOrEmpty(gid) AndAlso Not declaredGroups.Contains(gid) Then
                                    lines.Add(ModelRun.Line("M25", window.Id, page.Id, setId, gid,
                                                            $"GroupOrder returned undeclared group id '{gid}'"))
                                End If
                            Next
                        End If
                    End If

                    For Each g As SettingGroup In ModelWalk.GroupsOf(content)
                        For Each r As SettingBase In ModelWalk.Rows(g)
                            Dim st = TryCast(r, StateSetting)
                            If st Is Nothing Then Continue For
                            Dim hasPage As Boolean = Not String.IsNullOrEmpty(st.TargetPage)
                            Dim hasWin As Boolean = Not String.IsNullOrEmpty(st.TargetWindow)
                            If hasPage AndAlso hasWin Then
                                lines.Add(ModelRun.Line("M25", window.Id, page.Id, setId, st.Id,
                                                        "StateSetting sets both TargetPage and TargetWindow"))
                            ElseIf hasWin AndAlso cat.Find(st.TargetWindow) Is Nothing Then
                                lines.Add(ModelRun.Line("M25", window.Id, page.Id, setId, st.Id,
                                                        $"StateSetting TargetWindow '{st.TargetWindow}' is not in catalog"))
                            ElseIf hasPage AndAlso Not allPageIds.Contains(st.TargetPage) Then
                                lines.Add(ModelRun.Line("M25", window.Id, page.Id, setId, st.Id,
                                                        $"StateSetting TargetPage '{st.TargetPage}' is not in window"))
                            End If
                        Next
                    Next
                Next
            Next

            For Each dlgScene As DialogScene In cat.Dialogs
                If dlgScene Is Nothing OrElse dlgScene.Build Is Nothing Then Continue For
                Dim spec = dlgScene.Build.Invoke("default")
                Dim ed = TryCast(spec, EditorDialog)
                If ed IsNot Nothing AndAlso ed.Draft Is Nothing Then
                    For Each g As SettingGroup In ModelRun.AllGroupsOfDialog(ed)
                        For Each r As SettingBase In ModelWalk.Rows(g)
                            If r.Apply = ApplyMode.Draft Then
                                lines.Add(ModelRun.Line("M25", dlgScene.WindowId, dlgScene.Id, setId, r.Id,
                                                        "Draft row inside EditorDialog whose Draft is Nothing"))
                            End If
                        Next
                    Next
                End If
                Dim wiz = TryCast(spec, WizardDialog)
                If wiz IsNot Nothing AndAlso wiz.Draft Is Nothing Then
                    For Each g As SettingGroup In ModelRun.AllGroupsOfDialog(wiz)
                        For Each r As SettingBase In ModelWalk.Rows(g)
                            If r.Apply = ApplyMode.Draft Then
                                lines.Add(ModelRun.Line("M25", dlgScene.WindowId, dlgScene.Id, setId, r.Id,
                                                        "Draft row inside WizardDialog whose Draft is Nothing"))
                            End If
                        Next
                    Next
                End If
            Next
        End Using
        ModelRun.Report(lines)
    End Sub

    Private Shared Sub TimeLambda(Of T)(lines As List(Of String), windowId As String, pageId As String,
                                        setId As String, label As String, fn As Func(Of T))
        If fn Is Nothing Then Return
        ' Warm call
        fn.Invoke()
        Dim samples(4) As Double
        For i As Integer = 0 To 4
            Dim sw = Stopwatch.StartNew()
            fn.Invoke()
            sw.Stop()
            samples(i) = sw.Elapsed.TotalMilliseconds
        Next
        Array.Sort(samples)
        Dim median As Double = samples(2)
        If median > 2.0 Then
            lines.Add(ModelRun.Line("M14", windowId, pageId, setId, label,
                                    String.Format(CultureInfo.InvariantCulture, "median {0:0.###} ms > 2 ms", median)))
        End If
    End Sub

    Private Shared Sub TimeCommands(lines As List(Of String), windowId As String, pageId As String,
                                    setId As String, commands As KitCommand())
        If commands Is Nothing Then Return
        Dim emptyCtx As New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), Nothing)
        For Each cmd As KitCommand In commands
            If cmd Is Nothing Then Continue For
            TimeLambda(lines, windowId, pageId, setId, cmd.Id & ".Availability", cmd.Availability)
            If cmd.CanRun IsNot Nothing Then
                TimeLambda(lines, windowId, pageId, setId, cmd.Id & ".CanRun", Function() cmd.CanRun.Invoke(emptyCtx))
            End If
        Next
    End Sub

    Private Shared Sub TimeRowRead(lines As List(Of String), windowId As String, pageId As String,
                                   setId As String, r As SettingBase)
        Dim info = TryCast(r, InfoSetting)
        If info IsNot Nothing Then
            TimeLambda(lines, windowId, pageId, setId, r.Id & ".Value", info.Value)
            Return
        End If
        Dim st = TryCast(r, StateSetting)
        If st IsNot Nothing Then
            TimeLambda(lines, windowId, pageId, setId, r.Id & ".State", st.State)
            Return
        End If
        Dim cs = TryCast(r, ChoiceSetting)
        If cs IsNot Nothing Then
            TimeLambda(lines, windowId, pageId, setId, r.Id & ".Choices", cs.Choices)
        End If
        Dim readProp = r.GetType().GetProperty("Read", BindingFlags.Public Or BindingFlags.Instance)
        If readProp IsNot Nothing Then
            Dim del = TryCast(readProp.GetValue(r), [Delegate])
            If del IsNot Nothing Then
                TimeLambda(lines, windowId, pageId, setId, r.Id & ".Read", Function() del.DynamicInvoke())
            End If
        End If
    End Sub

    Private Shared Sub CheckWriteReadRow(lines As List(Of String), windowId As String, pageId As String,
                                         setId As String, r As SettingBase)
        If r.Apply = ApplyMode.Draft Then Return
        Dim bs = TryCast(r, BoolSetting)
        If bs IsNot Nothing AndAlso bs.Read IsNot Nothing AndAlso bs.Write IsNot Nothing Then
            Dim orig As Boolean = bs.Read.Invoke()
            Dim alt As Boolean = Not orig
            Try
                bs.Write.Invoke(alt)
                Dim got As Boolean = bs.Read.Invoke()
                If got <> alt Then
                    lines.Add(ModelRun.Line("M17", windowId, pageId, setId, bs.Id, $"Write({alt}) then Read() returned {got}"))
                End If
            Finally
                bs.Write.Invoke(orig)
            End Try
            Return
        End If

        Dim cs = TryCast(r, ChoiceSetting)
        If cs IsNot Nothing AndAlso cs.Read IsNot Nothing AndAlso cs.Write IsNot Nothing AndAlso cs.Choices IsNot Nothing Then
            Dim items = cs.Choices.Invoke()
            If items Is Nothing OrElse items.Length < 2 Then Return
            Dim orig As String = cs.Read.Invoke()
            Dim altItem = items.FirstOrDefault(Function(it) it IsNot Nothing AndAlso Not String.Equals(it.Id, orig, StringComparison.Ordinal))
            If altItem Is Nothing Then Return
            Try
                cs.Write.Invoke(altItem.Id)
                Dim got As String = cs.Read.Invoke()
                If Not String.Equals(got, altItem.Id, StringComparison.Ordinal) Then
                    lines.Add(ModelRun.Line("M17", windowId, pageId, setId, cs.Id, $"Write('{altItem.Id}') then Read() returned '{got}'"))
                End If
            Finally
                cs.Write.Invoke(orig)
            End Try
            Return
        End If

        Dim ns = TryCast(r, NumberSetting)
        If ns IsNot Nothing AndAlso ns.Read IsNot Nothing AndAlso ns.Write IsNot Nothing Then
            Dim orig As Integer = ns.Read.Invoke()
            Dim alt As Integer = If(orig = ns.Maximum, ns.Minimum, ns.Maximum)
            If alt = orig Then Return
            Try
                ns.Write.Invoke(alt)
                Dim got As Integer = ns.Read.Invoke()
                If got <> alt Then
                    lines.Add(ModelRun.Line("M17", windowId, pageId, setId, ns.Id, $"Write({alt}) then Read() returned {got}"))
                End If
            Finally
                ns.Write.Invoke(orig)
            End Try
            Return
        End If

        Dim sl = TryCast(r, SliderSetting)
        If sl IsNot Nothing AndAlso sl.Read IsNot Nothing AndAlso sl.Write IsNot Nothing Then
            Dim orig As Integer = sl.Read.Invoke()
            Dim alt As Integer = If(orig = sl.Maximum, sl.Minimum, sl.Maximum)
            If alt = orig Then Return
            Try
                sl.Write.Invoke(alt)
                Dim got As Integer = sl.Read.Invoke()
                If got <> alt Then
                    lines.Add(ModelRun.Line("M17", windowId, pageId, setId, sl.Id, $"Write({alt}) then Read() returned {got}"))
                End If
            Finally
                sl.Write.Invoke(orig)
            End Try
            Return
        End If

        Dim ts = TryCast(r, TextSetting)
        If ts IsNot Nothing AndAlso ts.Read IsNot Nothing AndAlso ts.Write IsNot Nothing Then
            Dim orig As String = ts.Read.Invoke()
            Dim alt As String = If(String.Equals(orig, "fixture", StringComparison.Ordinal), "fixture2", "fixture")
            If ts.Validate IsNot Nothing AndAlso Not String.IsNullOrEmpty(ts.Validate.Invoke(alt)) Then Return
            Try
                ts.Write.Invoke(alt)
                Dim got As String = ts.Read.Invoke()
                If Not String.Equals(got, alt, StringComparison.Ordinal) Then
                    lines.Add(ModelRun.Line("M17", windowId, pageId, setId, ts.Id, $"Write('{alt}') then Read() returned '{got}'"))
                End If
            Finally
                ts.Write.Invoke(orig)
            End Try
        End If
    End Sub

    Private Shared Function IsEditableRow(r As SettingBase) As Boolean
        If r Is Nothing Then Return False
        Return TypeOf r Is BoolSetting OrElse TypeOf r Is ChoiceSetting OrElse TypeOf r Is TextSetting OrElse
               TypeOf r Is PathSetting OrElse TypeOf r Is SliderSetting OrElse TypeOf r Is NumberSetting OrElse
               TypeOf r Is NumberRangeSetting OrElse TypeOf r Is DecimalSetting OrElse TypeOf r Is OptionalNumberSetting OrElse TypeOf r Is TimeSetting OrElse
               TypeOf r Is DurationSetting OrElse TypeOf r Is SecretSetting OrElse TypeOf r Is ShortcutSetting OrElse
               TypeOf r Is PickSettingBase OrElse r.GetType().Name.StartsWith("CustomValueSetting", StringComparison.Ordinal)
    End Function

End Class
