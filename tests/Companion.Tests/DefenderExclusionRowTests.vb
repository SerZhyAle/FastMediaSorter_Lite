Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Sza.UiKit.Model
Imports Xunit

''' <summary>The Share Manager's Defender exclusion row (FMSWIN-1476). The engine is replaced by seams: no UAC prompt
''' opens and Defender is never called.</summary>
<Collection(UiLanguageCollection.Name)>
Public Class DefenderExclusionRowTests

    <Fact>
    Public Sub TheHelpPageHoldsTheRowWithBothCommandsInTheAboutGroup()
        Dim node As PageNode = FastMediaSorterCompanion.HelpPage.Node(New ManagerPageContext())
        Dim page As SettingsPage = DirectCast(node.Content.Invoke(), SettingsPage)
        Dim about As SettingGroup = page.Groups.Single(Function(g) g.Id = "about")
        Dim row As ActionSetting = Assert.IsType(Of ActionSetting)(about.Rows.Single(Function(r) r.Id = DefenderExclusionRow.RowId))

        Assert.Equal(New String() {DefenderExclusionRow.RowId, DefenderExclusionRow.RemoveCommandId},
                     row.Commands.Select(Function(c) c.Id).ToArray())
    End Sub

    <Theory>
    <InlineData(False)>
    <InlineData(True)>
    Public Async Function EachCommandCallsItsOwnEngineActionWithTheElevationState(remove As Boolean) As Task
        Dim calls As New List(Of String)()
        Dim told As New List(Of String)()
        Dim oldFolder = DefenderExclusionRow.ResolveFolder
        Dim oldElevated = DefenderExclusionRow.IsCallerElevated
        Dim oldAdd = DefenderExclusionRow.AddExclusion
        Dim oldRemove = DefenderExclusionRow.RemoveExclusion
        Try
            DefenderExclusionRow.ResolveFolder = Function() "C:\Apps\Fms"
            DefenderExclusionRow.IsCallerElevated = Function() True
            DefenderExclusionRow.AddExclusion = Function(folder, elevated) Answered(calls, "add", folder, elevated)
            DefenderExclusionRow.RemoveExclusion = Function(folder, elevated) Answered(calls, "remove", folder, elevated)

            Await DefenderExclusionRow.RunAsync(remove, Sub(text, tone) told.Add(text))

            Assert.Equal(New String() {If(remove, "remove", "add") & "|C:\Apps\Fms|True"}, calls.ToArray())
            Assert.Equal(New String() {DefenderExclusionRow.Answer(AntivirusExclusionOutcome.Done, remove).Text}, told.ToArray())
        Finally
            DefenderExclusionRow.ResolveFolder = oldFolder
            DefenderExclusionRow.IsCallerElevated = oldElevated
            DefenderExclusionRow.AddExclusion = oldAdd
            DefenderExclusionRow.RemoveExclusion = oldRemove
        End Try
    End Function

    <Fact>
    Public Sub EveryOutcomeHasItsOwnSentenceAndOnlyDoneIsOk()
        Dim texts As New HashSet(Of String)(StringComparer.Ordinal)
        For Each outcome As AntivirusExclusionOutcome In [Enum].GetValues(Of AntivirusExclusionOutcome)()
            Dim answer = DefenderExclusionRow.Answer(outcome, remove:=False)
            Assert.True(texts.Add(answer.Text), outcome.ToString())
            Assert.Equal(If(outcome = AntivirusExclusionOutcome.Done, Tone.Ok, Tone.Warning), answer.Tone)
        Next
        Assert.NotEqual(DefenderExclusionRow.Answer(AntivirusExclusionOutcome.Done, remove:=False).Text,
                        DefenderExclusionRow.Answer(AntivirusExclusionOutcome.Done, remove:=True).Text)
    End Sub

    <Fact>
    Public Sub TheQuestionNamesEveryTarget()
        Dim targets As New AntivirusExclusionTargets(New String() {"C:\Apps\Fms"},
                                                     New String() {"C:\Apps\Fms\FastMediaSorterCompanion.exe"})
        For Each remove As Boolean In New Boolean() {False, True}
            Dim question As QuestionDialog = DefenderExclusionRow.Question(targets, remove)
            Dim message As String = Localization.PlainValue(question.Message)
            Assert.Contains("C:\Apps\Fms" & vbLf, message)
            Assert.Contains("C:\Apps\Fms\FastMediaSorterCompanion.exe", message)
        Next
    End Sub

    Private Shared Function Answered(calls As List(Of String), verb As String, folder As String,
                                     elevated As Boolean) As AntivirusExclusionResult
        calls.Add(verb & "|" & folder & "|" & elevated.ToString())
        Return New AntivirusExclusionResult(AntivirusExclusionOutcome.Done, AntivirusExclusionState.Unknown,
                                            AntivirusExclusionTargets.Empty)
    End Function

End Class
