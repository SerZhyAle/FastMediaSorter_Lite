Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports System.Text.RegularExpressions
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Probe
Imports Xunit

<Collection("UiSerial")>
Public Class ModelChecksA

    Private Shared ReadOnly SentenceSplitRx As New Regex("(?<=[.!?])\s+", RegexOptions.Compiled)
    ' FMSWIN-0778: the standalone external-control window intentionally shares one id across viewer and manager.
    Private Shared ReadOnly SharedWindowIds As New HashSet(Of String)(StringComparer.Ordinal) From {"external-control"}

    <Theory> <MemberData(NameOf(ModelRun.Cases), MemberType:=GetType(ModelRun))>
    <Trait("Kind", "UiModel")>
    Public Sub M01_Ids(program As String, setId As String)
        Dim lines As New List(Of String)()
        Using SceneLanguage.Apply("ru")
            Dim parts = ModelRun.Parts(setId)
            Dim cat = ModelRun.Catalog(program)
            Dim otherProg = If(String.Equals(program, Catalogs.Viewer, StringComparison.Ordinal), Catalogs.Manager, Catalogs.Viewer)
            Dim otherCat = ModelRun.Catalog(otherProg)

            Dim otherWindows As New HashSet(Of String)(StringComparer.Ordinal)
            For Each ow In otherCat.Windows
                If ow IsNot Nothing AndAlso Not String.IsNullOrEmpty(ow.Id) Then otherWindows.Add(ow.Id)
            Next

            Dim winSeen As New HashSet(Of String)(StringComparer.Ordinal)
            For Each window In cat.Windows
                If window Is Nothing Then Continue For
                If Not ModelRun.IsValidId(window.Id) Then
                    lines.Add(ModelRun.Line("M1", window.Id, "-", setId, window.Id, "invalid window id"))
                Else
                    If Not winSeen.Add(window.Id) Then
                        lines.Add(ModelRun.Line("M1", window.Id, "-", setId, window.Id, "duplicate window id"))
                    End If
                    If otherWindows.Contains(window.Id) AndAlso Not SharedWindowIds.Contains(window.Id) Then
                        lines.Add(ModelRun.Line("M1", window.Id, "-", setId, window.Id, "window id duplicates other program"))
                    End If
                End If

                Dim tree = ModelRun.SafeTree(window)
                If tree Is Nothing Then Continue For

                Dim entrySeen As New HashSet(Of String)(StringComparer.Ordinal)
                For Each entry As NavEntry In ModelWalk.Entries(tree, parts)
                    If Not ModelRun.IsValidId(entry.Id) Then
                        lines.Add(ModelRun.Line("M1", window.Id, entry.Id, setId, entry.Id, "invalid entry id"))
                    ElseIf Not entrySeen.Add(entry.Id) Then
                        lines.Add(ModelRun.Line("M1", window.Id, entry.Id, setId, entry.Id, "duplicate entry id in window"))
                    End If

                    Dim page = TryCast(entry, PageNode)
                    If page Is Nothing Then Continue For
                    Dim content = ModelRun.SafeContent(page)
                    If content Is Nothing Then Continue For

                    CheckGroupsAndRowsIds(lines, window.Id, page.Id, setId, ModelWalk.GroupsOf(content))

                    Dim lp = TryCast(content, ListPage)
                    If lp IsNot Nothing AndAlso lp.Views IsNot Nothing Then
                        Dim viewSeen As New HashSet(Of String)(StringComparer.Ordinal)
                        For Each v As ListPageView In lp.Views
                            If v Is Nothing Then Continue For
                            If Not ModelRun.IsValidId(v.Id) Then
                                lines.Add(ModelRun.Line("M1", window.Id, page.Id, setId, v.Id, "invalid view id"))
                            ElseIf Not viewSeen.Add(v.Id) Then
                                lines.Add(ModelRun.Line("M1", window.Id, page.Id, setId, v.Id, "duplicate view id"))
                            End If
                        Next
                    End If

                    For Each list As ListSpec In ModelRun.AllListsOf(content)
                        CheckListIds(lines, window.Id, page.Id, setId, list)
                    Next
                Next
            Next

            Dim dlgSeen As New HashSet(Of String)(StringComparer.Ordinal)
            For Each dlgScene As DialogScene In cat.Dialogs
                If dlgScene Is Nothing Then Continue For
                If Not ModelRun.IsValidId(dlgScene.Id) Then
                    lines.Add(ModelRun.Line("M1", dlgScene.WindowId, dlgScene.Id, setId, dlgScene.Id, "invalid dialog id"))
                ElseIf Not dlgSeen.Add(dlgScene.Id) Then
                    lines.Add(ModelRun.Line("M1", dlgScene.WindowId, dlgScene.Id, setId, dlgScene.Id, "duplicate dialog id in catalog"))
                End If
                If dlgScene.Build IsNot Nothing Then
                    Dim spec = dlgScene.Build.Invoke("default")
                    If spec IsNot Nothing Then
                        CheckGroupsAndRowsIds(lines, dlgScene.WindowId, dlgScene.Id, setId, ModelRun.AllGroupsOfDialog(spec))
                    End If
                End If
            Next
        End Using
        ModelRun.Report(lines)
    End Sub

    <Theory> <MemberData(NameOf(ModelRun.Cases), MemberType:=GetType(ModelRun))>
    <Trait("Kind", "UiModel")>
    Public Sub M02_ChildPageHasNoChildren(program As String, setId As String)
        Dim lines As New List(Of String)()
        Using SceneLanguage.Apply("ru")
            Dim parts = ModelRun.Parts(setId)
            For Each window In ModelRun.Catalog(program).Windows
                Dim tree = ModelRun.SafeTree(window)
                If tree Is Nothing Then Continue For
                If tree.Sections IsNot Nothing Then
                    For Each sec In tree.Sections
                        If sec Is Nothing OrElse String.IsNullOrEmpty(sec.Caption) OrElse Not sec.Collapsible OrElse sec.Entries Is Nothing Then Continue For
                        For Each secEntry In sec.Entries
                            Dim secPage = TryCast(secEntry, PageNode)
                            If secPage IsNot Nothing AndAlso secPage.Children IsNot Nothing AndAlso secPage.Children.Length > 0 Then
                                lines.Add(ModelRun.Line("M2", window.Id, sec.Id, setId, secPage.Id,
                                                        "collapsible section cannot contain a parent page with children"))
                            End If
                        Next
                    Next
                End If
                For Each entry In ModelWalk.Entries(tree, parts)
                    Dim page = TryCast(entry, PageNode)
                    If page Is Nothing OrElse page.Children Is Nothing Then Continue For
                    For Each child In page.Children
                        Dim childPage = TryCast(child, PageNode)
                        If childPage IsNot Nothing AndAlso childPage.Children IsNot Nothing AndAlso
                           childPage.Children.Length > 0 Then
                            lines.Add(ModelRun.Line("M2", window.Id, page.Id, setId, childPage.Id,
                                                    "a child page has children"))
                        End If
                    Next
                Next
            Next
        End Using
        ModelRun.Report(lines)
    End Sub

    <Theory> <MemberData(NameOf(ModelRun.Cases), MemberType:=GetType(ModelRun))>
    <Trait("Kind", "UiModel")>
    Public Sub M03_GlyphAndPurpose(program As String, setId As String)
        Dim lines As New List(Of String)()
        Dim glyphs = ModelRun.KnownGlyphs()
        Using SceneLanguage.Apply("ru")
            Dim parts = ModelRun.Parts(setId)
            For Each window In ModelRun.Catalog(program).Windows
                Dim tree = ModelRun.SafeTree(window)
                If tree Is Nothing Then Continue For
                For Each entry In ModelWalk.Entries(tree, parts)
                    If String.IsNullOrWhiteSpace(entry.Glyph) Then
                        lines.Add(ModelRun.Line("M3", window.Id, entry.Id, setId, entry.Id, "no glyph"))
                    ElseIf Not glyphs.Contains(entry.Glyph) Then
                        lines.Add(ModelRun.Line("M3", window.Id, entry.Id, setId, entry.Id, $"unknown glyph '{entry.Glyph}'"))
                    End If
                    Dim page = TryCast(entry, PageNode)
                    If page IsNot Nothing AndAlso String.IsNullOrWhiteSpace(page.Purpose) Then
                        lines.Add(ModelRun.Line("M3", window.Id, page.Id, setId, page.Id, "page has no Purpose"))
                    End If
                Next
            Next
        End Using
        ModelRun.Report(lines)
    End Sub

    <Theory> <MemberData(NameOf(ModelRun.Cases), MemberType:=GetType(ModelRun))>
    <Trait("Kind", "UiModel")>
    Public Sub M04_OnePrimary(program As String, setId As String)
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
                    CheckPrimaryCommands(lines, window.Id, page.Id, setId, page.Id, content.Commands)
                    For Each g As SettingGroup In ModelWalk.GroupsOf(content)
                        CheckPrimaryCommands(lines, window.Id, page.Id, setId, g.Id, g.Commands)
                        CheckPrimaryCommands(lines, window.Id, page.Id, setId, g.Id & ".header", g.HeaderCommands)
                        For Each r As SettingBase In ModelWalk.Rows(g)
                            Dim act = TryCast(r, ActionSetting)
                            If act IsNot Nothing Then
                                CheckPrimaryCommands(lines, window.Id, page.Id, setId, act.Id, act.Commands)
                            End If
                        Next
                    Next
                    For Each list As ListSpec In ModelRun.AllListsOf(content)
                        CheckPrimaryCommands(lines, window.Id, page.Id, setId, list.Id, list.Commands)
                    Next
                Next
            Next
        End Using
        ModelRun.Report(lines)
    End Sub

    <Theory>
    <InlineData("viewer")>
    <InlineData("manager")>
    <Trait("Kind", "UiModel")>
    Public Sub M05_ThirteenLanguages(program As String)
        Dim lines As New List(Of String)()
        Dim ruStrings As Dictionary(Of String, String)
        Using SceneLanguage.Apply("ru")
            ruStrings = CollectVisibleStrings(ModelRun.Catalog(program))
        End Using

        Dim enStrings As Dictionary(Of String, String)
        Using SceneLanguage.Apply("en")
            enStrings = CollectVisibleStrings(ModelRun.Catalog(program))
        End Using

        For Each lang As String In SceneLanguage.Codes
            If String.Equals(lang, "ru", StringComparison.Ordinal) Then Continue For
            Dim otherStrings As Dictionary(Of String, String)
            If String.Equals(lang, "en", StringComparison.Ordinal) Then
                otherStrings = enStrings
            Else
                Using SceneLanguage.Apply(lang)
                    otherStrings = CollectVisibleStrings(ModelRun.Catalog(program))
                End Using
            End If
            For Each kv In ruStrings
                If Not ModelRun.HasCyrillic(kv.Value) Then Continue For
                If IsLanguageEndonym(kv.Value) Then Continue For
                Dim translated As String = Nothing
                If otherStrings.TryGetValue(kv.Key, translated) AndAlso
                   String.Equals(translated, kv.Value, StringComparison.Ordinal) AndAlso
                   ModelRun.HasCyrillic(translated) Then
                    ' Ukrainian uses Cyrillic and shares cognates with Russian (e.g. Список, Показ, Запуск).
                    ' When English resolved the same key, the table entry exists for all 13 languages.
                    If String.Equals(lang, "uk", StringComparison.Ordinal) Then
                        Dim enVal As String = Nothing
                        If enStrings.TryGetValue(kv.Key, enVal) AndAlso
                           Not String.Equals(enVal, kv.Value, StringComparison.Ordinal) Then
                            Continue For
                        End If
                    End If
                    lines.Add($"M5 {program}/{kv.Key} {lang}: unresolved Russian string '{kv.Value}'")
                End If
            Next
        Next
        ModelRun.Report(lines)
    End Sub

    <Theory> <MemberData(NameOf(ModelRun.Cases), MemberType:=GetType(ModelRun))>
    <Trait("Kind", "UiModel")>
    Public Sub M06_Drafts(program As String, setId As String)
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

                    Dim declared As New HashSet(Of String)(StringComparer.Ordinal)
                    If sp.DraftSets IsNot Nothing Then
                        For Each ds As DraftSet In sp.DraftSets
                            If ds IsNot Nothing AndAlso Not String.IsNullOrEmpty(ds.Id) Then declared.Add(ds.Id)
                        Next
                    End If

                    Dim referenced As New HashSet(Of String)(StringComparer.Ordinal)
                    For Each g As SettingGroup In ModelWalk.Groups(sp)
                        For Each r As SettingBase In ModelWalk.Rows(g)
                            If r.Apply = ApplyMode.Draft Then
                                If String.IsNullOrEmpty(r.DraftSet) OrElse Not declared.Contains(r.DraftSet) Then
                                    lines.Add(ModelRun.Line("M6", window.Id, page.Id, setId, r.Id,
                                                            $"Draft row names undeclared DraftSet '{If(r.DraftSet, "")}'"))
                                Else
                                    referenced.Add(r.DraftSet)
                                End If
                            End If
                        Next
                    Next

                    For Each dsId As String In declared
                        If Not referenced.Contains(dsId) Then
                            lines.Add(ModelRun.Line("M6", window.Id, page.Id, setId, dsId,
                                                    "DraftSet has no Draft row on page"))
                        End If
                    Next
                Next
            Next
        End Using
        ModelRun.Report(lines)
    End Sub

    <Theory> <MemberData(NameOf(ModelRun.Cases), MemberType:=GetType(ModelRun))>
    <Trait("Kind", "UiModel")>
    Public Sub M07_PageHasWork(program As String, setId As String)
        Dim lines As New List(Of String)()
        Using SceneLanguage.Apply("ru")
            Dim parts = ModelRun.Parts(setId)
            For Each window In ModelRun.Catalog(program).Windows
                Dim tree = ModelRun.SafeTree(window)
                If tree Is Nothing Then Continue For
                For Each entry In ModelWalk.Entries(tree, parts)
                    Dim page = TryCast(entry, PageNode)
                    If page Is Nothing Then Continue For
                    Dim pageState = ModelWalk.StateOf(page, parts)
                    If pageState.State <> PartState.Ready Then Continue For

                    Dim content = ModelRun.SafeContent(page)
                    If content Is Nothing Then
                        lines.Add(ModelRun.Line("M7", window.Id, page.Id, setId, page.Id, "page has no Content"))
                        Continue For
                    End If
                    If content.State IsNot Nothing AndAlso ModelWalk.Resolve(page.Part, content.State, parts).State <> PartState.Ready Then
                        Continue For
                    End If
                    If TypeOf content Is ListPage OrElse TypeOf content Is CustomPage Then Continue For

                    Dim sp = TryCast(content, SettingsPage)
                    If sp Is Nothing Then Continue For

                    Dim interactiveCount As Integer = 0
                    Dim totalRows As Integer = 0
                    Dim singleButtonOnly As Boolean = True
                    If sp.Commands IsNot Nothing AndAlso sp.Commands.Length > 0 Then
                        interactiveCount += sp.Commands.Length
                        singleButtonOnly = False
                    End If

                    For Each g As SettingGroup In ModelWalk.Groups(sp)
                        If ModelWalk.StateOf(g, parts).State = PartState.Absent Then Continue For
                        If g.Commands IsNot Nothing AndAlso g.Commands.Length > 0 Then
                            interactiveCount += g.Commands.Length
                            If g.Commands.Length > 1 Then singleButtonOnly = False
                        End If
                        If g.HeaderCommands IsNot Nothing AndAlso g.HeaderCommands.Length > 0 Then
                            interactiveCount += g.HeaderCommands.Length
                            singleButtonOnly = False
                        End If
                        For Each r As SettingBase In ModelWalk.Rows(g)
                            If ModelWalk.StateOf(r, parts).State = PartState.Absent Then Continue For
                            totalRows += 1
                            Dim enabled As Boolean = r.EnabledWhen Is Nothing OrElse r.EnabledWhen.Invoke()
                            If Not enabled Then Continue For
                            If TypeOf r Is ActionSetting Then
                                Dim act = DirectCast(r, ActionSetting)
                                Dim cnt = If(act.Commands IsNot Nothing, act.Commands.Length, 0)
                                interactiveCount += cnt
                                If cnt <> 1 Then singleButtonOnly = False
                            ElseIf Not (TypeOf r Is InfoSetting) Then
                                interactiveCount += 1
                                singleButtonOnly = False
                            End If
                        Next
                    Next

                    If interactiveCount = 0 Then
                        lines.Add(ModelRun.Line("M7", window.Id, page.Id, setId, page.Id, "drawn page has no enabled interactive element"))
                    ElseIf singleButtonOnly AndAlso totalRows <= 1 AndAlso interactiveCount = 1 Then
                        lines.Add(ModelRun.Line("M7", window.Id, page.Id, setId, page.Id, "page content is only one caption and one button"))
                    End If
                Next
            Next
        End Using
        ModelRun.Report(lines)
    End Sub

    <Theory> <MemberData(NameOf(ModelRun.Cases), MemberType:=GetType(ModelRun))>
    <Trait("Kind", "UiModel")>
    Public Sub M08_ChoiceReadIsAChoice(program As String, setId As String)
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
                            Dim cs = TryCast(r, ChoiceSetting)
                            If cs Is Nothing OrElse cs.Choices Is Nothing Then Continue For
                            Dim items = cs.Choices.Invoke()
                            Dim ids As New HashSet(Of String)(StringComparer.Ordinal)
                            If items IsNot Nothing Then
                                For Each it As ChoiceItem In items
                                    If it IsNot Nothing AndAlso it.Id IsNot Nothing Then ids.Add(it.Id)
                                Next
                            End If
                            If cs.Read IsNot Nothing Then
                                Dim cur As String = cs.Read.Invoke()
                                If cur IsNot Nothing AndAlso Not ids.Contains(cur) Then
                                    lines.Add(ModelRun.Line("M8", window.Id, page.Id, setId, cs.Id,
                                                            $"Read() returned '{cur}' which is not in Choices()"))
                                End If
                            End If
                            If cs.DefaultValue IsNot Nothing Then
                                Dim defVal As String = cs.DefaultValue.Invoke()
                                If defVal IsNot Nothing AndAlso Not ids.Contains(defVal) Then
                                    lines.Add(ModelRun.Line("M8", window.Id, page.Id, setId, cs.Id,
                                                            $"DefaultValue() returned '{defVal}' which is not in Choices()"))
                                End If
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
    Public Sub M09_NumberRange(program As String, setId As String)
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
                            Dim num = TryCast(r, NumberSetting)
                            If num IsNot Nothing Then
                                If num.Minimum >= num.Maximum Then
                                    lines.Add(ModelRun.Line("M9", window.Id, page.Id, setId, num.Id, $"Minimum {num.Minimum} >= Maximum {num.Maximum}"))
                                ElseIf num.DefaultValue IsNot Nothing Then
                                    Dim d = num.DefaultValue.Invoke()
                                    If d < num.Minimum OrElse d > num.Maximum Then
                                        lines.Add(ModelRun.Line("M9", window.Id, page.Id, setId, num.Id, $"DefaultValue {d} outside [{num.Minimum}, {num.Maximum}]"))
                                    End If
                                End If
                            End If
                            Dim dec = TryCast(r, DecimalSetting)
                            If dec IsNot Nothing Then
                                If dec.Minimum >= dec.Maximum Then
                                    lines.Add(ModelRun.Line("M9", window.Id, page.Id, setId, dec.Id, $"Minimum {dec.Minimum} >= Maximum {dec.Maximum}"))
                                ElseIf dec.DefaultValue IsNot Nothing Then
                                    Dim d = dec.DefaultValue.Invoke()
                                    If d < dec.Minimum OrElse d > dec.Maximum Then
                                        lines.Add(ModelRun.Line("M9", window.Id, page.Id, setId, dec.Id, $"DefaultValue {d} outside [{dec.Minimum}, {dec.Maximum}]"))
                                    End If
                                End If
                            End If
                            Dim opt = TryCast(r, OptionalNumberSetting)
                            If opt IsNot Nothing Then
                                If opt.Minimum >= opt.Maximum Then
                                    lines.Add(ModelRun.Line("M9", window.Id, page.Id, setId, opt.Id, $"Minimum {opt.Minimum} >= Maximum {opt.Maximum}"))
                                ElseIf opt.DefaultValue IsNot Nothing Then
                                    Dim d = opt.DefaultValue.Invoke()
                                    If d.HasValue AndAlso (d.Value < opt.Minimum OrElse d.Value > opt.Maximum) Then
                                        lines.Add(ModelRun.Line("M9", window.Id, page.Id, setId, opt.Id, $"DefaultValue {d.Value} outside [{opt.Minimum}, {opt.Maximum}]"))
                                    End If
                                End If
                            End If
                            Dim sld = TryCast(r, SliderSetting)
                            If sld IsNot Nothing Then
                                If sld.Minimum >= sld.Maximum Then
                                    lines.Add(ModelRun.Line("M9", window.Id, page.Id, setId, sld.Id, $"Minimum {sld.Minimum} >= Maximum {sld.Maximum}"))
                                ElseIf sld.DefaultValue IsNot Nothing Then
                                    Dim d = sld.DefaultValue.Invoke()
                                    If d < sld.Minimum OrElse d > sld.Maximum Then
                                        lines.Add(ModelRun.Line("M9", window.Id, page.Id, setId, sld.Id, $"DefaultValue {d} outside [{sld.Minimum}, {sld.Maximum}]"))
                                    End If
                                End If
                            End If
                            Dim rng = TryCast(r, NumberRangeSetting)
                            If rng IsNot Nothing Then
                                If rng.Minimum >= rng.Maximum Then
                                    lines.Add(ModelRun.Line("M9", window.Id, page.Id, setId, rng.Id, $"Minimum {rng.Minimum} >= Maximum {rng.Maximum}"))
                                ElseIf rng.DefaultValue IsNot Nothing Then
                                    Dim d = rng.DefaultValue.Invoke()
                                    If d.Low < rng.Minimum OrElse d.Low > rng.Maximum OrElse d.High < rng.Minimum OrElse d.High > rng.Maximum Then
                                        lines.Add(ModelRun.Line("M9", window.Id, page.Id, setId, rng.Id, $"DefaultValue {d} outside [{rng.Minimum}, {rng.Maximum}]"))
                                    End If
                                End If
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
    Public Sub M10_Help(program As String, setId As String)
        Dim lines As New List(Of String)()
        Dim map = FixtureHost.RepositoryHelpMap()
        Using SceneLanguage.Apply("ru")
            Dim parts = ModelRun.Parts(setId)
            For Each window In ModelRun.Catalog(program).Windows
                If window Is Nothing Then Continue For
                If Not Global.fmsl.ContextHelp.HasTarget(map, window.HelpSurface) Then
                    lines.Add(ModelRun.Line("M10", window.Id, "-", setId, window.Id,
                                            $"HelpSurface '{If(window.HelpSurface, "")}' is not in help-map.json"))
                    Continue For
                End If
                Dim tree = ModelRun.SafeTree(window)
                If tree Is Nothing Then Continue For
                Dim pages = ModelWalk.Entries(tree, parts).OfType(Of PageNode)().ToList()
                ' The only page of a window may be explained by the window's own topic.
                If pages.Count < 2 Then Continue For
                For Each page In pages
                    Dim key As String = If(String.IsNullOrEmpty(page.HelpId), page.Id, page.HelpId)
                    If Not Global.fmsl.ContextHelp.HasTarget(map, window.HelpSurface & "." & key) AndAlso
                       Not Global.fmsl.ContextHelp.HasTarget(map, page.HelpId) Then
                        lines.Add(ModelRun.Line("M10", window.Id, page.Id, setId, key,
                                                $"page has no help row of its own under surface '{window.HelpSurface}' in help-map.json"))
                    End If
                Next
            Next
        End Using
        ModelRun.Report(lines)
    End Sub

    <Theory> <MemberData(NameOf(ModelRun.Cases), MemberType:=GetType(ModelRun))>
    <Trait("Kind", "UiModel")>
    Public Sub M11_NoRepeatedSentence(program As String, setId As String)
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

                    Dim seenSentences As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
                    AddSentences(lines, seenSentences, window.Id, page.Id, setId, page.Id, page.Purpose)

                    For Each g As SettingGroup In ModelWalk.GroupsOf(content)
                        If ModelWalk.StateOf(g, parts).State = PartState.Absent Then Continue For
                        AddSentences(lines, seenSentences, window.Id, page.Id, setId, g.Id, g.Description)
                        For Each r As SettingBase In ModelWalk.Rows(g)
                            If ModelWalk.StateOf(r, parts).State = PartState.Absent Then Continue For
                            If Not String.IsNullOrWhiteSpace(r.Description) AndAlso
                               String.Equals(r.Description.Trim(), If(r.Caption, "").Trim(), StringComparison.OrdinalIgnoreCase) Then
                                lines.Add(ModelRun.Line("M11", window.Id, page.Id, setId, r.Id, "row description equals its caption"))
                            End If
                            AddSentences(lines, seenSentences, window.Id, page.Id, setId, r.Id, r.Description)
                        Next
                    Next
                Next
            Next
        End Using
        ModelRun.Report(lines)
    End Sub

    <Theory> <MemberData(NameOf(ModelRun.Cases), MemberType:=GetType(ModelRun))>
    <Trait("Kind", "UiModel")>
    Public Sub M11_NoTypedMark(program As String, setId As String)
        Dim lines As New List(Of String)()
        Using SceneLanguage.Apply("ru")
            Dim parts = ModelRun.Parts(setId)
            Dim cat = ModelRun.Catalog(program)
            For Each window In cat.Windows
                If window Is Nothing Then Continue For
                If window.Title IsNot Nothing Then
                    CheckTypedMark(lines, window.Id, "-", setId, window.Id, window.Title.Invoke(), True)
                End If
                Dim tree = ModelRun.SafeTree(window)
                If tree Is Nothing Then Continue For
                For Each entry In ModelWalk.Entries(tree, parts)
                    CheckTypedMark(lines, window.Id, entry.Id, setId, entry.Id, entry.Caption, True)
                    Dim page = TryCast(entry, PageNode)
                    If page Is Nothing Then Continue For
                    CheckTypedMark(lines, window.Id, page.Id, setId, page.Id, page.Purpose, False)
                    Dim content = ModelRun.SafeContent(page)
                    If content Is Nothing Then Continue For
                    CheckCommandsTypedMark(lines, window.Id, page.Id, setId, content.Commands)
                    For Each g As SettingGroup In ModelWalk.GroupsOf(content)
                        CheckTypedMark(lines, window.Id, page.Id, setId, g.Id, g.Caption, True)
                        CheckTypedMark(lines, window.Id, page.Id, setId, g.Id, g.Description, False)
                        CheckCommandsTypedMark(lines, window.Id, page.Id, setId, g.Commands)
                        CheckCommandsTypedMark(lines, window.Id, page.Id, setId, g.HeaderCommands)
                        For Each r As SettingBase In ModelWalk.Rows(g)
                            CheckTypedMark(lines, window.Id, page.Id, setId, r.Id, r.Caption, True)
                            CheckTypedMark(lines, window.Id, page.Id, setId, r.Id, r.Description, False)
                            Dim cs = TryCast(r, ChoiceSetting)
                            If cs IsNot Nothing AndAlso cs.Choices IsNot Nothing Then
                                Dim items = cs.Choices.Invoke()
                                If items IsNot Nothing Then
                                    For Each it As ChoiceItem In items
                                        If it Is Nothing Then Continue For
                                        CheckTypedMark(lines, window.Id, page.Id, setId, $"{r.Id}.{it.Id}", it.Text, True)
                                        CheckTypedMark(lines, window.Id, page.Id, setId, $"{r.Id}.{it.Id}", it.Description, False)
                                    Next
                                End If
                            End If
                            Dim act = TryCast(r, ActionSetting)
                            If act IsNot Nothing Then
                                CheckCommandsTypedMark(lines, window.Id, page.Id, setId, act.Commands)
                            End If
                        Next
                    Next
                Next
            Next

            For Each dlgScene As DialogScene In cat.Dialogs
                If dlgScene Is Nothing OrElse dlgScene.Build Is Nothing Then Continue For
                Dim spec = dlgScene.Build.Invoke("default")
                If spec Is Nothing Then Continue For
                CheckTypedMark(lines, dlgScene.WindowId, dlgScene.Id, setId, dlgScene.Id, spec.Title, True)
                If spec.Answers IsNot Nothing Then
                    For Each a As DialogAnswer In spec.Answers
                        If a IsNot Nothing Then
                            CheckTypedMark(lines, dlgScene.WindowId, dlgScene.Id, setId, a.Id, a.Caption, True)
                        End If
                    Next
                End If
                Dim qd = TryCast(spec, QuestionDialog)
                If qd IsNot Nothing Then
                    CheckTypedMark(lines, dlgScene.WindowId, dlgScene.Id, setId, dlgScene.Id, qd.Message, False)
                    CheckTypedMark(lines, dlgScene.WindowId, dlgScene.Id, setId, dlgScene.Id, qd.Detail, False)
                End If
            Next
        End Using
        ModelRun.Report(lines)
    End Sub

    <Theory> <Trait("Kind", "UiModel")>
    <InlineData("Справка [?]", True, True)> <InlineData("[i] Сведения", True, True)>
    <InlineData("Далее →", True, True)> <InlineData("-> Открыть", True, True)> <InlineData("Папки »", True, True)>
    <InlineData("Сервер обмена", True, False)>
    <InlineData("Откройте «Файл» → «Папка».", False, False)> <InlineData("Подробнее (?)", False, True)>
    <InlineData("Файл(ы) не найден(ы)", False, False)>
    Public Sub M11_TypedMarkPatternIsRight(text As String, isCaption As Boolean, isFault As Boolean)
        Assert.Equal(isFault, ModelRun.IsTypedMark(text, isCaption))
    End Sub

    <Theory> <MemberData(NameOf(ModelRun.Cases), MemberType:=GetType(ModelRun))>
    <Trait("Kind", "UiModel")>
    Public Sub M12_KeyIsClassified(program As String, setId As String)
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
                            If String.IsNullOrWhiteSpace(r.Key) Then Continue For
                            Dim classified As Boolean
                            If String.Equals(program, Catalogs.Viewer, StringComparison.Ordinal) Then
                                classified = Not String.Equals(Global.fmsl.ProfileResetScope.Classify(r.Key), "Unclassified", StringComparison.Ordinal) OrElse
                                             Global.fmsl.LogPackage.SafeSettingNames.Contains(r.Key)
                            Else
                                classified = Global.FastMediaSorterCompanion.LogPackage.SafeSettingNames.Contains(r.Key) OrElse
                                             Not String.Equals(Global.fmsl.ProfileResetScope.Classify(r.Key), "Unclassified", StringComparison.Ordinal)
                            End If
                            If Not classified Then
                                lines.Add(ModelRun.Line("M12", window.Id, page.Id, setId, r.Id,
                                                        $"Key '{r.Key}' is not classified in ProfileResetScope or SafeSettingNames"))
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
    Public Sub M13_PageSize(program As String, setId As String)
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

                    Dim sp = TryCast(content, SettingsPage)
                    If sp IsNot Nothing Then
                        Dim rowCount As Integer = 0
                        For Each g As SettingGroup In ModelWalk.Groups(sp)
                            rowCount += ModelWalk.Rows(g).Count
                        Next
                        If rowCount > 80 Then
                            lines.Add(ModelRun.Line("M13", window.Id, page.Id, setId, page.Id,
                                                    $"SettingsPage has {rowCount} rows (limit 80)"))
                        End If
                    End If

                    Dim lp = TryCast(content, ListPage)
                    If lp IsNot Nothing Then
                        Dim above As Integer = If(lp.Above Is Nothing, 0, lp.Above.Where(Function(g) Not ModelChecksB.IsNoticeStrip(g)).Count())
                        If above > 2 Then
                            lines.Add(ModelRun.Line("M13", window.Id, page.Id, setId, page.Id,
                                                    $"ListPage.Above has {above} groups (limit 2)"))
                        End If
                        If lp.Views IsNot Nothing Then
                            For Each v As ListPageView In lp.Views
                                Dim viewAbove As Integer = If(v Is Nothing OrElse v.Above Is Nothing, 0, v.Above.Where(Function(g) Not ModelChecksB.IsNoticeStrip(g)).Count())
                                If viewAbove > 2 Then
                                    lines.Add(ModelRun.Line("M13", window.Id, page.Id, setId, v.Id,
                                                            $"ListPageView.Above has {viewAbove} groups (limit 2)"))
                                End If
                            Next
                        End If
                    End If
                Next
            Next
        End Using
        ModelRun.Report(lines)
    End Sub

    Private Shared Sub CheckGroupsAndRowsIds(lines As List(Of String), windowId As String, pageId As String,
                                             setId As String, groups As IEnumerable(Of SettingGroup))
        Dim groupSeen As New HashSet(Of String)(StringComparer.Ordinal)
        Dim rowSeen As New HashSet(Of String)(StringComparer.Ordinal)
        For Each g As SettingGroup In groups
            If g Is Nothing Then Continue For
            If Not ModelRun.IsValidId(g.Id) Then
                lines.Add(ModelRun.Line("M1", windowId, pageId, setId, g.Id, "invalid group id"))
            ElseIf Not groupSeen.Add(g.Id) Then
                lines.Add(ModelRun.Line("M1", windowId, pageId, setId, g.Id, "duplicate group id"))
            End If
            For Each r As SettingBase In ModelWalk.Rows(g)
                If Not ModelRun.IsValidId(r.Id) Then
                    lines.Add(ModelRun.Line("M1", windowId, pageId, setId, r.Id, "invalid row id"))
                ElseIf Not rowSeen.Add(r.Id) Then
                    lines.Add(ModelRun.Line("M1", windowId, pageId, setId, r.Id, "duplicate row id"))
                End If
            Next
        Next
    End Sub

    Private Shared Sub CheckListIds(lines As List(Of String), windowId As String, pageId As String,
                                    setId As String, list As ListSpec)
        If Not ModelRun.IsValidId(list.Id) Then
            lines.Add(ModelRun.Line("M1", windowId, pageId, setId, list.Id, "invalid list id"))
        End If
        Dim cmdSeen As New HashSet(Of String)(StringComparer.Ordinal)
        If list.Commands IsNot Nothing Then
            For Each c As KitCommand In list.Commands
                If c Is Nothing Then Continue For
                If Not ModelRun.IsValidId(c.Id) Then
                    lines.Add(ModelRun.Line("M1", windowId, pageId, setId, c.Id, "invalid command id"))
                ElseIf Not cmdSeen.Add(c.Id) Then
                    lines.Add(ModelRun.Line("M1", windowId, pageId, setId, c.Id, "duplicate command id in list"))
                End If
            Next
        End If
        Dim colSeen As New HashSet(Of String)(StringComparer.Ordinal)
        For Each colObj As Object In ModelRun.ColumnsOf(list)
            Dim cid As String = ModelRun.PropString(colObj, "Id")
            If Not ModelRun.IsValidId(cid) Then
                lines.Add(ModelRun.Line("M1", windowId, pageId, setId, cid, "invalid column id"))
            ElseIf Not colSeen.Add(cid) Then
                lines.Add(ModelRun.Line("M1", windowId, pageId, setId, cid, "duplicate column id in list"))
            End If
        Next
        Dim facetSeen As New HashSet(Of String)(StringComparer.Ordinal)
        For Each fObj As Object In ModelRun.FacetsOf(list)
            Dim fid As String = ModelRun.PropString(fObj, "Id")
            If Not ModelRun.IsValidId(fid) Then
                lines.Add(ModelRun.Line("M1", windowId, pageId, setId, fid, "invalid facet id"))
            ElseIf Not facetSeen.Add(fid) Then
                lines.Add(ModelRun.Line("M1", windowId, pageId, setId, fid, "duplicate facet id in list"))
            End If
        Next
    End Sub

    Private Shared Sub CheckPrimaryCommands(lines As List(Of String), windowId As String, pageId As String,
                                            setId As String, scopeId As String, commands As KitCommand())
        If commands Is Nothing Then Return
        Dim primaries As Integer = 0
        For Each c As KitCommand In commands
            If c IsNot Nothing AndAlso c.Rank = CommandRank.Primary Then primaries += 1
        Next
        If primaries > 1 Then
            lines.Add(ModelRun.Line("M4", windowId, pageId, setId, scopeId, $"{primaries} Primary commands declared (at most 1)"))
        End If
    End Sub

    Private Shared Sub CheckCommandsTypedMark(lines As List(Of String), windowId As String, pageId As String,
                                              setId As String, commands As KitCommand())
        If commands Is Nothing Then Return
        For Each c As KitCommand In commands
            If c IsNot Nothing Then
                CheckTypedMark(lines, windowId, pageId, setId, c.Id, c.Caption, True)
            End If
        Next
    End Sub

    Private Shared Sub CheckTypedMark(lines As List(Of String), windowId As String, pageId As String,
                                      setId As String, descriptorId As String, text As String, isCaption As Boolean)
        If ModelRun.IsTypedMark(text, isCaption) Then
            lines.Add(ModelRun.Line("M11", windowId, pageId, setId, descriptorId, $"typed mark or decorative arrow in '{text}'"))
        End If
    End Sub

    Private Shared Sub AddSentences(lines As List(Of String), seen As Dictionary(Of String, String),
                                    windowId As String, pageId As String, setId As String,
                                    descriptorId As String, text As String)
        If String.IsNullOrWhiteSpace(text) Then Return
        For Each part As String In SentenceSplitRx.Split(text.Trim())
            Dim s As String = part.Trim()
            If s.Length < 12 Then Continue For
            Dim first As String = Nothing
            If seen.TryGetValue(s, first) Then
                If Not String.Equals(first, descriptorId, StringComparison.Ordinal) Then
                    lines.Add(ModelRun.Line("M11", windowId, pageId, setId, descriptorId,
                                            $"sentence repeats '{first}': '{s}'"))
                End If
            Else
                seen(s) = descriptorId
            End If
        Next
    End Sub

    Private Shared Function CollectVisibleStrings(cat As KitCatalog) As Dictionary(Of String, String)
        Dim map As New Dictionary(Of String, String)(StringComparer.Ordinal)
        For Each window In cat.Windows
            If window Is Nothing Then Continue For
            If window.Title IsNot Nothing Then
                map($"{window.Id}.Title") = window.Title.Invoke()
            End If
            Dim tree = ModelRun.SafeTree(window)
            If tree Is Nothing Then Continue For
            For Each page As PageNode In ModelWalk.Pages(tree)
                map($"{window.Id}/{page.Id}.Caption") = page.Caption
                If Not String.IsNullOrEmpty(page.Purpose) Then map($"{window.Id}/{page.Id}.Purpose") = page.Purpose
                Dim content = ModelRun.SafeContent(page)
                If content Is Nothing Then Continue For
                For Each g As SettingGroup In ModelWalk.GroupsOf(content)
                    map($"{window.Id}/{page.Id}/{g.Id}.Caption") = g.Caption
                    If Not String.IsNullOrEmpty(g.Description) Then map($"{window.Id}/{page.Id}/{g.Id}.Desc") = g.Description
                    For Each r As SettingBase In ModelWalk.Rows(g)
                        map($"{window.Id}/{page.Id}/{r.Id}.Caption") = r.Caption
                        If Not String.IsNullOrEmpty(r.Description) Then map($"{window.Id}/{page.Id}/{r.Id}.Desc") = r.Description
                        Dim cs = TryCast(r, ChoiceSetting)
                        If cs IsNot Nothing AndAlso cs.Choices IsNot Nothing Then
                            Dim items = cs.Choices.Invoke()
                            If items IsNot Nothing Then
                                For Each it As ChoiceItem In items
                                    If it IsNot Nothing AndAlso Not String.IsNullOrEmpty(it.Text) Then
                                        map($"{window.Id}/{page.Id}/{r.Id}.{it.Id}.Text") = it.Text
                                    End If
                                Next
                            End If
                        End If
                    Next
                Next
            Next
        Next
        Return map
    End Function

    Private Shared Function IsLanguageEndonym(text As String) As Boolean
        Dim t As String = If(text, "").Trim()
        Return String.Equals(t, "Русский", StringComparison.Ordinal) OrElse
               String.Equals(t, "Українська", StringComparison.Ordinal) OrElse
               String.Equals(t, "Беларуская", StringComparison.Ordinal) OrElse
               String.Equals(t, "Български", StringComparison.Ordinal)
    End Function

End Class
