Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>Pure facts for slice 10-A2 (<see cref="FirstStepsModel"/> and <see cref="ManagerWelcomeModel"/> landing).</summary>
Public Class FirstStepsModelTests

    Private Shared Function PartsOf(ParamArray ids As String()) As Func(Of String, Boolean)
        Dim setIds As New HashSet(Of String)(ids, StringComparer.Ordinal)
        Return Function(id) setIds.Contains(id)
    End Function

    <Fact>
    Public Sub Steps_drawn_match_structure_table_for_every_installed_set_A_through_G()
        Dim openFacts As New StepFacts With {.ServerFeaturesOn = True}
        Dim shutFacts As New StepFacts With {.ServerFeaturesOn = False}
        Dim storeFacts As New StepFacts With {.ServerFeaturesOn = True, .AutostartPackaged = True}

        ' Set A: sharing + scheduling + exchange-account -> 6 steps
        Dim setA = FirstStepsModel.StepsFor(PartsOf("sharing", "scheduling", "exchange-account"), openFacts)
        Assert.Equal(6, setA.Count)
        Assert.Equal(New String() {
            "step.server-features", "step.first-folder", "step.connect-phone",
            "step.autostart", "step.first-operation", "step.exchange-account"},
            setA.Select(Function(s) s.Id).ToArray())

        ' Set B: scheduling + exchange-account -> 3 steps
        Dim setB = FirstStepsModel.StepsFor(PartsOf("scheduling", "exchange-account"), openFacts)
        Assert.Equal(3, setB.Count)
        Assert.Equal(New String() {"step.autostart", "step.first-operation", "step.exchange-account"},
                     setB.Select(Function(s) s.Id).ToArray())

        ' Set C: sharing + exchange-account -> 5 steps
        Dim setC = FirstStepsModel.StepsFor(PartsOf("sharing", "exchange-account"), openFacts)
        Assert.Equal(5, setC.Count)

        ' Set D: A + exchange-server -> 7 steps
        Dim setD = FirstStepsModel.StepsFor(PartsOf("sharing", "scheduling", "exchange-account", "exchange-server"), openFacts)
        Assert.Equal(7, setD.Count)
        Assert.True(setD.Single(Function(s) s.Id = "step.exchange-account").IsOptional)
        Assert.True(setD.Single(Function(s) s.Id = "step.exchange-server").IsOptional)

        ' Set E: Store package (packaged = True) -> 5 steps (no server-features, autostart done & disabled)
        Dim setE = FirstStepsModel.StepsFor(PartsOf("sharing", "scheduling", "exchange-account"), storeFacts)
        Assert.Equal(5, setE.Count)
        Assert.DoesNotContain(setE, Function(s) s.Id = "step.server-features")
        Dim autoStep = setE.Single(Function(s) s.Id = "step.autostart")
        Assert.True(autoStep.Done)
        Assert.False(autoStep.CommandEnabled)

        ' Set F: Server edition without local exchange server -> 6 steps
        Dim setF = FirstStepsModel.StepsFor(PartsOf("sharing", "scheduling", "exchange-account"), openFacts)
        Assert.Equal(6, setF.Count)

        ' Set G: Gate shut -> 6 steps, folder & phone commands disabled
        Dim setG = FirstStepsModel.StepsFor(PartsOf("sharing", "scheduling", "exchange-account"), shutFacts)
        Assert.Equal(6, setG.Count)
        Assert.True(setG.Single(Function(s) s.Id = "step.server-features").CommandEnabled)
        Assert.False(setG.Single(Function(s) s.Id = "step.first-folder").CommandEnabled)
        Assert.False(setG.Single(Function(s) s.Id = "step.connect-phone").CommandEnabled)
    End Sub

    <Fact>
    Public Sub Seed_marks_dismissed_only_when_old_welcome_was_finished_or_share_welcome_dismissed()
        Assert.True(FirstStepsModel.ShouldSeedDismissed(ManagerWelcomeModel.Done, False))
        Assert.True(FirstStepsModel.ShouldSeedDismissed("", True))
        Assert.False(FirstStepsModel.ShouldSeedDismissed("", False))
        Assert.False(FirstStepsModel.ShouldSeedDismissed(ManagerWelcomeModel.Pending, False))
        Assert.False(FirstStepsModel.ShouldSeedDismissed(ManagerWelcomeModel.Landed, False))
    End Sub

    <Fact>
    Public Sub Landed_state_is_never_followed_by_a_second_first_start_landing()
        Assert.False(ManagerWelcomeModel.ShouldOpen(ManagerWelcomeModel.Landed, fresh:=True, silent:=False, folderRequest:=False))
        Assert.False(ManagerWelcomeModel.ShouldOpen(ManagerWelcomeModel.Landed, fresh:=False, silent:=False, folderRequest:=False))
        Assert.True(ManagerWelcomeModel.ShouldOpen(ManagerWelcomeModel.Pending, fresh:=False, silent:=False, folderRequest:=False))
    End Sub

    <Fact>
    Public Sub Completion_requires_known_facts_and_all_required_steps_done()
        Dim parts = PartsOf("sharing", "scheduling", "exchange-account")
        Dim facts As New StepFacts With {
            .ServerFeaturesOn = True,
            .AnyFolder = True,
            .AnyConnectionSeen = True,
            .AutostartOn = True,
            .AnyOperation = True,
            .AccountStored = False,
            .WorkerAnswered = True,
            .OperationsRead = True}

        ' Optional step (exchange-account) does not hold completion back.
        Assert.True(FirstStepsModel.IsComplete(parts, facts))
        Assert.False(FirstStepsModel.NoStepDone(parts, facts))

        ' Unknown worker answer prevents completion (CHECK-VERDICT).
        facts.WorkerAnswered = False
        Assert.False(FirstStepsModel.IsComplete(parts, facts))
        facts.WorkerAnswered = True

        ' Unknown operation list prevents completion.
        facts.OperationsRead = False
        Assert.False(FirstStepsModel.IsComplete(parts, facts))
    End Sub

    <Fact>
    Public Sub NextStepFor_picks_first_required_undone_then_optional_then_nothing()
        Dim parts = PartsOf("scheduling", "exchange-account")
        Dim facts As New StepFacts With {.AutostartOn = False, .AnyOperation = False, .AccountStored = False, .OperationsRead = True}

        Assert.Equal("step.autostart", FirstStepsModel.NextStepFor(parts, facts).Id)
        facts.AutostartOn = True
        Assert.Equal("step.first-operation", FirstStepsModel.NextStepFor(parts, facts).Id)
        facts.AnyOperation = True
        Assert.Equal("step.exchange-account", FirstStepsModel.NextStepFor(parts, facts).Id)
        facts.AccountStored = True
        Assert.Null(FirstStepsModel.NextStepFor(parts, facts))
    End Sub

    <Fact>
    Public Sub ServerFeatures_completion_hides_the_enable_action()
        Assert.True(FirstStepsModel.ServerFeaturesCommandIsVisible(New StepFacts()))
        Assert.False(FirstStepsModel.ServerFeaturesCommandIsVisible(New StepFacts With {.ServerFeaturesOn = True}))
    End Sub

    <Fact>
    Public Sub Autostart_completion_hides_the_enable_action_for_registered_and_packaged_states()
        Assert.True(FirstStepsModel.AutostartCommandIsVisible(New StepFacts()))
        Assert.False(FirstStepsModel.AutostartCommandIsVisible(New StepFacts With {.AutostartOn = True}))
        Assert.False(FirstStepsModel.AutostartCommandIsVisible(New StepFacts With {.AutostartPackaged = True}))
        Assert.False(FirstStepsModel.AutostartIsDone(New StepFacts()))
        Assert.True(FirstStepsModel.AutostartIsDone(New StepFacts With {.AutostartOn = True}))
        Assert.True(FirstStepsModel.AutostartIsDone(New StepFacts With {.AutostartPackaged = True}))
    End Sub

    <Fact>
    Public Sub ServerFeaturesStepDue_matches_legacy_share_half_rule()
        Assert.True(FirstStepsModel.ServerFeaturesStepDue(serverFeaturesOn:=False, welcomeShareDismissed:=False, workerAvailable:=True))
        Assert.False(FirstStepsModel.ServerFeaturesStepDue(serverFeaturesOn:=True, welcomeShareDismissed:=False, workerAvailable:=True))
        Assert.False(FirstStepsModel.ServerFeaturesStepDue(serverFeaturesOn:=False, welcomeShareDismissed:=True, workerAvailable:=True))
        Assert.False(FirstStepsModel.ServerFeaturesStepDue(serverFeaturesOn:=False, welcomeShareDismissed:=False, workerAvailable:=False))
    End Sub

    <Fact>
    Public Sub Scheduled_host_and_live_context_use_AutostartManager_rather_than_saved_preference()
        Dim root As String = ExchangeTestSupport.RepoRoot()
        Dim hostSrc As String = File.ReadAllText(Path.Combine(root, "src", "FastMediaSorterCompanion", "Core", "ScheduledKitProductHost.vb"))
        Dim ctxSrc As String = File.ReadAllText(Path.Combine(root, "src", "FastMediaSorterCompanion", "Ui", "ManagerPageContext.vb"))

        Assert.Contains("Return AutostartManager.IsEnabled()", hostSrc, StringComparison.Ordinal)
        Assert.DoesNotContain("settings.AutostartEnabled", hostSrc, StringComparison.Ordinal)
        Assert.DoesNotContain("ReadAutostart", ctxSrc, StringComparison.Ordinal)
        Assert.DoesNotContain("settings.AutostartEnabled", ctxSrc, StringComparison.Ordinal)
    End Sub

End Class
