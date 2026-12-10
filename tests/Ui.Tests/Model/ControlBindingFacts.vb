Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections
Imports System.IO
Imports System.Reflection
Imports System.Text.RegularExpressions
Imports Sza.UiKit.Model
Imports Xunit

''' <summary>
''' FMSWIN-0666: proves that every declared control, command, link, list and dialog across both programs
''' (viewer and Share Manager) reaches real behavior or its named refusal, and that UI declarations
''' carry no NotImplementedException or retired helper references.
''' </summary>
<Collection("UiSerial")>
Public Class ControlBindingFacts

    Private Shared ReadOnly RetiredReferenceRx As New Regex(
        "\b(?:NotImplementedException|OpenOldOutsideAccess|OldWindowRoutes|LocationHeader|ManagerSettingRow|ListColumnScale|TallDialogScroll|OptionRows|SettingsOptionHelp|SettingsCollapsibleGroup|SettingsGroupCard|RowFittingComboBox|DialogButtonRow|SettingsRail)\b",
        RegexOptions.Compiled)

    <Theory> <MemberData(NameOf(ModelRun.Cases), MemberType:=GetType(ModelRun))>
    <Trait("Kind", "UiModel")>
    Public Sub CB01_EveryRowAndCommandReachesBehaviorOrRefusal(program As String, setId As String)
        Dim faults As New List(Of String)()
        Using SceneLanguage.Apply("ru")
            Dim parts = ModelRun.Parts(setId)
            Dim cat = ModelRun.Catalog(program)
            Dim windowIds As New HashSet(Of String)(
                cat.Windows.Where(Function(w) w IsNot Nothing).Select(Function(w) w.Id),
                StringComparer.Ordinal)

            For Each window As WindowSpec In cat.Windows
                If window Is Nothing Then Continue For
                Dim tree = ModelRun.SafeTree(window)
                If tree Is Nothing Then Continue For
                Dim pageIds As New HashSet(Of String)(StringComparer.Ordinal)
                For Each entry As NavEntry In ModelWalk.Entries(tree, parts)
                    Dim p = TryCast(entry, PageNode)
                    If p IsNot Nothing Then pageIds.Add(p.Id)
                Next

                For Each entry As NavEntry In ModelWalk.Entries(tree, parts)
                    Dim page = TryCast(entry, PageNode)
                    If page Is Nothing Then Continue For
                    Dim content = ModelRun.SafeContent(page)
                    If content Is Nothing Then
                        faults.Add(ModelRun.Line("CB01", window.Id, page.Id, setId, page.Id, "page has no content"))
                        Continue For
                    End If

                    Dim draftIds As New HashSet(Of String)(StringComparer.Ordinal)
                    Dim sp = TryCast(content, SettingsPage)
                    If sp IsNot Nothing AndAlso sp.DraftSets IsNot Nothing Then
                        For Each ds As DraftSet In sp.DraftSets
                            If ds Is Nothing Then Continue For
                            If ds.Apply Is Nothing Then
                                faults.Add(ModelRun.Line("CB01", window.Id, page.Id, setId, ds.Id, "DraftSet.Apply is Nothing"))
                            ElseIf Not String.IsNullOrEmpty(ds.Id) Then
                                draftIds.Add(ds.Id)
                            End If
                        Next
                    End If

                    CheckCommands(faults, window.Id, page.Id, setId, content.Commands, 0)

                    For Each g As SettingGroup In ModelWalk.GroupsOf(content)
                        CheckCommands(faults, window.Id, page.Id, setId, g.Commands, 0)
                        CheckCommands(faults, window.Id, page.Id, setId, g.HeaderCommands, 0)
                        For Each row As SettingBase In ModelWalk.Rows(g)
                            Dim inDraft As Boolean = Not String.IsNullOrEmpty(row.DraftSet) AndAlso draftIds.Contains(row.DraftSet)
                            CheckRow(faults, window.Id, page.Id, setId, row, pageIds, windowIds, inDraft)
                        Next
                    Next

                    For Each list As ListSpec In ModelRun.AllListsOf(content)
                        CheckList(faults, window.Id, page.Id, setId, list)
                    Next
                Next
            Next
        End Using
        ModelRun.Report(faults)
    End Sub

    <Theory> <MemberData(NameOf(ModelRun.Cases), MemberType:=GetType(ModelRun))>
    <Trait("Kind", "UiModel")>
    Public Sub CB02_EveryDialogControlIsBound(program As String, setId As String)
        Dim faults As New List(Of String)()
        Using SceneLanguage.Apply("ru")
            Dim cat = ModelRun.Catalog(program)
            Dim windowIds As New HashSet(Of String)(
                cat.Windows.Where(Function(w) w IsNot Nothing).Select(Function(w) w.Id),
                StringComparer.Ordinal)

            For Each scene As DialogScene In cat.Dialogs
                If scene Is Nothing OrElse scene.Build Is Nothing Then Continue For
                Dim states As String() = If(scene.States IsNot Nothing AndAlso scene.States.Length > 0,
                                            scene.States,
                                            New String() {"default"})
                For Each state As String In states
                    Dim spec As DialogSpec = scene.Build.Invoke(state)
                    If spec Is Nothing Then Continue For
                    CheckDialog(faults, scene.WindowId, scene.Id & ":" & state, setId, spec, windowIds)
                Next
            Next
        End Using
        ModelRun.Report(faults)
    End Sub

    <Fact> <Trait("Kind", "UiScan")>
    Public Sub CB03_UiDeclarationsHaveNoUnimplementedOrRetiredReferences()
        Dim faults As New List(Of String)()
        Dim roots As String() = {"src/Ui", "src/FastMediaSorterCompanion/Ui"}
        For Each root As String In roots
            For Each rel As String In ScanFiles.Under(root, ".vb")
                Dim lines As String() = ScanFiles.Lines(rel)
                For i As Integer = 0 To lines.Length - 1
                    Dim trimmed As String = lines(i).TrimStart()
                    If trimmed.StartsWith("'", StringComparison.Ordinal) Then Continue For
                    Dim m As Match = RetiredReferenceRx.Match(lines(i))
                    If m.Success Then
                        faults.Add($"{rel}:{i + 1}: forbidden or retired reference '{m.Value}'")
                    End If
                Next
            Next
        Next
        ModelRun.Report(faults)
    End Sub

    Private Shared Sub CheckRow(faults As List(Of String), windowId As String, pageId As String, setId As String,
                                row As SettingBase, pageIds As HashSet(Of String), windowIds As HashSet(Of String),
                                commitsThroughDraft As Boolean)
        If row Is Nothing Then Return
        If row.Command IsNot Nothing Then
            CheckCommand(faults, windowId, pageId, setId, row.Command, 0)
        End If

        If TypeOf row Is ChoiceSetting Then
            Dim cs = DirectCast(row, ChoiceSetting)
            If cs.Read Is Nothing Then faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, row.Id, "ChoiceSetting.Read is Nothing"))
            If Not commitsThroughDraft AndAlso cs.Write Is Nothing Then
                faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, row.Id, "ChoiceSetting.Write is Nothing"))
            End If
            If cs.Choices Is Nothing Then faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, row.Id, "ChoiceSetting.Choices is Nothing"))
            Return
        End If

        If TypeOf row Is SecretSetting Then
            Dim ss = DirectCast(row, SecretSetting)
            If ss.HasValue Is Nothing Then faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, row.Id, "SecretSetting.HasValue is Nothing"))
            If Not commitsThroughDraft AndAlso ss.Write Is Nothing AndAlso row.Command Is Nothing Then
                faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, row.Id, "SecretSetting has neither Write nor Command"))
            End If
            Return
        End If

        If TypeOf row Is PickSettingBase Then
            Dim t As Type = row.GetType()
            If PropObj(row, t, "Read") Is Nothing Then faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, row.Id, "PickSetting.Read is Nothing"))
            If Not commitsThroughDraft AndAlso PropObj(row, t, "Write") Is Nothing Then
                faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, row.Id, "PickSetting.Write is Nothing"))
            End If
            If PropObj(row, t, "Display") Is Nothing Then faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, row.Id, "PickSetting.Display is Nothing"))
            Dim parse = PropObj(row, t, "Parse")
            Dim pickers = TryCast(PropObj(row, t, "Pickers"), IEnumerable)
            Dim pickerCount As Integer = 0
            If pickers IsNot Nothing Then
                For Each p As Object In pickers
                    If p Is Nothing Then Continue For
                    pickerCount += 1
                    If PropObj(p, p.GetType(), "Pick") Is Nothing Then
                        faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, row.Id, "ValuePicker.Pick is Nothing"))
                    End If
                Next
            End If
            If parse Is Nothing AndAlso pickerCount = 0 Then
                faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, row.Id, "PickSetting has neither Parse nor Pickers"))
            End If
            Return
        End If

        If TypeOf row Is ActionSetting Then
            Dim act = DirectCast(row, ActionSetting)
            If act.Commands Is Nothing OrElse act.Commands.Length = 0 Then
                faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, row.Id, "ActionSetting has no Commands"))
            Else
                CheckCommands(faults, windowId, pageId, setId, act.Commands, 0)
            End If
            Return
        End If

        If TypeOf row Is LinkSetting Then
            Dim lnk = DirectCast(row, LinkSetting)
            If String.IsNullOrEmpty(lnk.TargetPage) Then
                faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, row.Id, "LinkSetting.TargetPage is empty"))
            ElseIf pageIds IsNot Nothing AndAlso pageIds.Count > 0 AndAlso Not pageIds.Contains(lnk.TargetPage) Then
                faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, row.Id, $"LinkSetting.TargetPage '{lnk.TargetPage}' not in window tree"))
            End If
            Return
        End If

        If TypeOf row Is StateSetting Then
            Dim st = DirectCast(row, StateSetting)
            If st.Text Is Nothing AndAlso st.State Is Nothing Then
                faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, row.Id, "StateSetting has neither Text nor State"))
            End If
            If Not String.IsNullOrEmpty(st.TargetWindow) AndAlso Not windowIds.Contains(st.TargetWindow) Then
                faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, row.Id, $"StateSetting.TargetWindow '{st.TargetWindow}' not in catalog"))
            End If
            Return
        End If

        If TypeOf row Is InfoSetting Then
            Dim info = DirectCast(row, InfoSetting)
            If info.Value Is Nothing AndAlso info.Compute Is Nothing Then
                faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, row.Id, "InfoSetting has neither Value nor Compute"))
            End If
            Return
        End If

        If TypeOf row Is StepSetting Then
            Dim stp = DirectCast(row, StepSetting)
            If stp.Done Is Nothing Then
                faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, row.Id, "StepSetting.Done is Nothing"))
            End If
            Return
        End If

        If TypeOf row Is LevelMeterSetting Then
            Dim lm = DirectCast(row, LevelMeterSetting)
            If lm.Level Is Nothing Then
                faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, row.Id, "LevelMeterSetting.Level is Nothing"))
            End If
            Return
        End If

        If TypeOf row Is CustomSetting Then
            Dim cust = DirectCast(row, CustomSetting)
            If cust.Create Is Nothing Then
                faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, row.Id, "CustomSetting.Create is Nothing"))
            End If
            Return
        End If

        If TypeOf row Is ListSetting Then
            Dim ls = DirectCast(row, ListSetting)
            If ls.List Is Nothing Then
                faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, row.Id, "ListSetting.List is Nothing"))
            End If
            Return
        End If

        ' Any ValueSetting(Of T) subclass (Bool, Text, Path, Slider, Number, Decimal, OptionalNumber, Time, Duration, NumberRange, Shortcut, CustomValue).
        Dim rowType As Type = row.GetType()
        If IsValueSetting(rowType) Then
            If PropObj(row, rowType, "Read") Is Nothing Then
                faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, row.Id, $"{rowType.Name}.Read is Nothing"))
            End If
            Dim isCustomValue As Boolean = rowType.IsGenericType AndAlso rowType.GetGenericTypeDefinition() Is GetType(CustomValueSetting(Of ))
            If isCustomValue Then
                If PropObj(row, rowType, "Create") Is Nothing Then
                    faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, row.Id, "CustomValueSetting.Create is Nothing"))
                End If
                ' A CustomValueSetting may be a read-only visual (e.g. phone.code.qr) when it carries Read + Create + Command.
                If Not commitsThroughDraft AndAlso PropObj(row, rowType, "Write") Is Nothing AndAlso row.Command Is Nothing Then
                    faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, row.Id, "CustomValueSetting has neither Write nor Command"))
                End If
            ElseIf Not commitsThroughDraft AndAlso PropObj(row, rowType, "Write") Is Nothing Then
                faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, row.Id, $"{rowType.Name}.Write is Nothing"))
            End If
        End If
    End Sub

    Private Shared Sub CheckList(faults As List(Of String), windowId As String, pageId As String, setId As String, list As ListSpec)
        If list Is Nothing Then Return
        Dim t As Type = list.GetType()
        If PropObj(list, t, "Load") Is Nothing Then
            faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, list.Id, "ListSpec.Load is Nothing"))
        End If
        If PropObj(list, t, "Key") Is Nothing Then
            faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, list.Id, "ListSpec.Key is Nothing"))
        End If
        CheckCommands(faults, windowId, pageId, setId, list.Commands, 0)
        CheckCommands(faults, windowId, pageId, setId, list.EmptyAreaCommands, 0)
        If Not String.IsNullOrEmpty(list.DefaultCommand) Then
            Dim exists As Boolean = list.Commands IsNot Nothing AndAlso
                list.Commands.Any(Function(c) c IsNot Nothing AndAlso String.Equals(c.Id, list.DefaultCommand, StringComparison.Ordinal))
            If Not exists Then
                faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, list.Id, $"ListSpec.DefaultCommand '{list.DefaultCommand}' not found in Commands"))
            End If
        End If
    End Sub

    Private Shared Sub CheckCommands(faults As List(Of String), windowId As String, pageId As String, setId As String,
                                     commands As KitCommand(), depth As Integer)
        If commands Is Nothing Then Return
        For Each cmd As KitCommand In commands
            CheckCommand(faults, windowId, pageId, setId, cmd, depth)
        Next
    End Sub

    Private Shared Sub CheckCommand(faults As List(Of String), windowId As String, pageId As String, setId As String,
                                    cmd As KitCommand, depth As Integer)
        If cmd Is Nothing Then Return
        If cmd.Submenu IsNot Nothing Then
            If depth < 3 Then
                Dim children As KitCommand() = cmd.Submenu.Invoke()
                If children Is Nothing OrElse children.Length = 0 Then
                    faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, cmd.Id, "Submenu returned no children"))
                Else
                    CheckCommands(faults, windowId, pageId, setId, children, depth + 1)
                End If
            End If
            Return
        End If
        If cmd.Run Is Nothing Then
            faults.Add(ModelRun.Line("CB01", windowId, pageId, setId, cmd.Id, "KitCommand has neither Run nor Submenu"))
        End If
    End Sub

    Private Shared Sub CheckDialog(faults As List(Of String), windowId As String, sceneId As String, setId As String,
                                   spec As DialogSpec, windowIds As HashSet(Of String))
        Dim commitsThroughDraft As Boolean = False
        If TypeOf spec Is QuestionDialog Then
            Dim q = DirectCast(spec, QuestionDialog)
            If String.IsNullOrEmpty(q.Message) AndAlso q.Details Is Nothing Then
                faults.Add(ModelRun.Line("CB02", windowId, sceneId, setId, spec.Id, "QuestionDialog has neither Message nor Details"))
            End If
        ElseIf TypeOf spec Is ProgressDialog Then
            Dim p = DirectCast(spec, ProgressDialog)
            If p.Run Is Nothing AndAlso p.ProbeFailure Is Nothing Then
                faults.Add(ModelRun.Line("CB02", windowId, sceneId, setId, spec.Id, "ProgressDialog.Run is Nothing"))
            End If
        ElseIf TypeOf spec Is ReportDialog Then
            Dim r = DirectCast(spec, ReportDialog)
            If String.IsNullOrEmpty(r.Summary) AndAlso r.Sections Is Nothing AndAlso r.Source Is Nothing AndAlso r.Table Is Nothing Then
                faults.Add(ModelRun.Line("CB02", windowId, sceneId, setId, spec.Id, "ReportDialog has no body"))
            End If
            CheckCommands(faults, windowId, sceneId, setId, r.Commands, 0)
            If r.Table IsNot Nothing Then CheckList(faults, windowId, sceneId, setId, r.Table)
        ElseIf TypeOf spec Is SecretDialog Then
            Dim s = DirectCast(spec, SecretDialog)
            If s.Check Is Nothing Then
                faults.Add(ModelRun.Line("CB02", windowId, sceneId, setId, spec.Id, "SecretDialog.Check is Nothing"))
            End If
        ElseIf TypeOf spec Is EditorDialog Then
            Dim ed = DirectCast(spec, EditorDialog)
            If ed.Save Is Nothing Then
                faults.Add(ModelRun.Line("CB02", windowId, sceneId, setId, spec.Id, "EditorDialog.Save is Nothing"))
            Else
                commitsThroughDraft = True
            End If
            If ed.Commands IsNot Nothing Then
                For Each ec As EditorCommand In ed.Commands
                    If ec IsNot Nothing AndAlso ec.Run Is Nothing Then
                        faults.Add(ModelRun.Line("CB02", windowId, sceneId, setId, ec.Id, "EditorCommand.Run is Nothing"))
                    End If
                Next
            End If
        ElseIf TypeOf spec Is PickerDialog Then
            Dim pk = DirectCast(spec, PickerDialog)
            If pk.Kind = PickerKind.Candidates AndAlso pk.Candidates Is Nothing Then
                faults.Add(ModelRun.Line("CB02", windowId, sceneId, setId, spec.Id, "PickerDialog(Candidates) has no Candidates list"))
            ElseIf pk.Kind = PickerKind.Candidates Then
                CheckList(faults, windowId, sceneId, setId, pk.Candidates)
            End If
        ElseIf TypeOf spec Is WizardDialog Then
            Dim wiz = DirectCast(spec, WizardDialog)
            If wiz.Finish Is Nothing Then
                faults.Add(ModelRun.Line("CB02", windowId, sceneId, setId, spec.Id, "WizardDialog.Finish is Nothing"))
            Else
                commitsThroughDraft = True
            End If
            If wiz.Steps Is Nothing OrElse wiz.Steps.Length = 0 Then
                faults.Add(ModelRun.Line("CB02", windowId, sceneId, setId, spec.Id, "WizardDialog has no Steps"))
            End If
        ElseIf TypeOf spec Is HandOverDialog Then
            Dim ho = DirectCast(spec, HandOverDialog)
            If ho.Value Is Nothing AndAlso ho.QrImage Is Nothing AndAlso ho.Receive Is Nothing Then
                faults.Add(ModelRun.Line("CB02", windowId, sceneId, setId, spec.Id, "HandOverDialog has neither Value, QrImage nor Receive"))
            End If
        End If

        For Each g As SettingGroup In ModelRun.AllGroupsOfDialog(spec)
            CheckCommands(faults, windowId, sceneId, setId, g.Commands, 0)
            CheckCommands(faults, windowId, sceneId, setId, g.HeaderCommands, 0)
            For Each row As SettingBase In ModelWalk.Rows(g)
                CheckRow(faults, windowId, sceneId, setId, row, Nothing, windowIds, commitsThroughDraft)
            Next
        Next
    End Sub

    Private Shared Function IsValueSetting(t As Type) As Boolean
        Dim cur As Type = t
        While cur IsNot Nothing AndAlso cur IsNot GetType(Object)
            If cur.IsGenericType AndAlso cur.GetGenericTypeDefinition() Is GetType(ValueSetting(Of )) Then Return True
            cur = cur.BaseType
        End While
        Return False
    End Function

    Private Shared Function PropObj(instance As Object, t As Type, name As String) As Object
        Dim prop As PropertyInfo = t.GetProperty(name, BindingFlags.Public Or BindingFlags.Instance)
        If prop Is Nothing Then Return Nothing
        Return prop.GetValue(instance)
    End Function

End Class
