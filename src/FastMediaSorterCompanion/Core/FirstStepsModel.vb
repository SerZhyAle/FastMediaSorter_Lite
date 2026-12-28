Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic

''' <summary>Stable step kinds of the "Первые шаги" group (structure/sm-shell.md section 6).</summary>
Friend Enum FirstStepKind
    ServerFeatures = 0
    FirstFolder = 1
    ConnectPhone = 2
    Autostart = 3
    FirstOperation = 4
    ExchangeAccount = 5
    ExchangeServer = 6
End Enum

''' <summary>One evaluated step row for the "Первые шаги" group.</summary>
Friend NotInheritable Class FirstStep
    Friend Property Kind As FirstStepKind
    Friend Property Id As String = ""
    Friend Property IsOptional As Boolean
    Friend Property Done As Boolean
    Friend Property Action As ShellAction
    Friend Property CommandEnabled As Boolean = True
End Class

''' <summary>Evaluated summary state of the "Первые шаги" group (structure/sm-shell.md 4.2, 6.4).</summary>
Friend NotInheritable Class FirstStepsState
    Friend Property Dismissed As Boolean
    Friend Property Complete As Boolean
    Friend Property NoStepDone As Boolean
    Friend Property Required As Integer
    Friend Property DoneRequired As Integer
End Class

''' <summary>
''' Pure rules for "Первые шаги" (structure/sm-shell.md section 6, spec 10-A2): which steps are drawn per
''' installed set, completion and next-step rules, one-time seed from the legacy welcome flags and the
''' one-time first-start landing write (<c>Welcome_ManagerDone = landed</c>).
''' </summary>
Friend Module FirstStepsModel

    Friend Const StepServerFeaturesId As String = "step.server-features"
    Friend Const StepFirstFolderId As String = "step.first-folder"
    Friend Const StepConnectPhoneId As String = "step.connect-phone"
    Friend Const StepAutostartId As String = "step.autostart"
    Friend Const StepFirstOperationId As String = "step.first-operation"
    Friend Const StepExchangeAccountId As String = "step.exchange-account"
    Friend Const StepExchangeServerId As String = "step.exchange-server"

    Friend Function ServerFeaturesCommandIsVisible(facts As StepFacts) As Boolean
        Dim f As StepFacts = If(facts, New StepFacts())
        Return Not f.ServerFeaturesOn
    End Function

    Friend Function AutostartIsDone(facts As StepFacts) As Boolean
        Dim f As StepFacts = If(facts, New StepFacts())
        Return f.AutostartOn OrElse f.AutostartPackaged
    End Function

    Friend Function AutostartCommandIsVisible(facts As StepFacts) As Boolean
        Return Not AutostartIsDone(facts)
    End Function

    ''' <summary>The steps drawn for <paramref name="parts"/> and <paramref name="facts"/> in declaration order
    ''' (structure/sm-shell.md 6.2 and 6.3b).</summary>
    Friend Function StepsFor(parts As Func(Of String, Boolean), facts As StepFacts) As IReadOnlyList(Of FirstStep)
        Dim hasPart As Func(Of String, Boolean) = If(parts, Function(id) False)
        Dim f As StepFacts = If(facts, New StepFacts())
        Dim list As New List(Of FirstStep)(7)

        Dim hasSharing As Boolean = hasPart("sharing")
        If hasSharing AndAlso Not f.AutostartPackaged Then
            list.Add(New FirstStep With {
                .Kind = FirstStepKind.ServerFeatures,
                .Id = StepServerFeaturesId,
                .IsOptional = False,
                .Done = f.ServerFeaturesOn,
                .Action = ShellAction.EnableServerFeatures,
                .CommandEnabled = True})
        End If
        If hasSharing Then
            list.Add(New FirstStep With {
                .Kind = FirstStepKind.FirstFolder,
                .Id = StepFirstFolderId,
                .IsOptional = False,
                .Done = f.AnyFolder,
                .Action = ShellAction.AddFolder,
                .CommandEnabled = f.ServerFeaturesOn})
            list.Add(New FirstStep With {
                .Kind = FirstStepKind.ConnectPhone,
                .Id = StepConnectPhoneId,
                .IsOptional = False,
                .Done = f.AnyConnectionSeen,
                .Action = ShellAction.ConnectPhone,
                .CommandEnabled = f.ServerFeaturesOn})
        End If

        list.Add(New FirstStep With {
            .Kind = FirstStepKind.Autostart,
            .Id = StepAutostartId,
            .IsOptional = False,
            .Done = f.AutostartOn OrElse f.AutostartPackaged,
            .Action = ShellAction.EnableAutostart,
            .CommandEnabled = Not f.AutostartPackaged})

        If hasPart("scheduling") Then
            list.Add(New FirstStep With {
                .Kind = FirstStepKind.FirstOperation,
                .Id = StepFirstOperationId,
                .IsOptional = False,
                .Done = f.AnyOperation,
                .Action = ShellAction.AddScheduledOperation,
                .CommandEnabled = True})
        End If
        If hasPart("exchange-account") Then
            list.Add(New FirstStep With {
                .Kind = FirstStepKind.ExchangeAccount,
                .Id = StepExchangeAccountId,
                .IsOptional = True,
                .Done = f.AccountStored,
                .Action = ShellAction.SignIn,
                .CommandEnabled = True})
        End If
        If hasPart("exchange-server") Then
            list.Add(New FirstStep With {
                .Kind = FirstStepKind.ExchangeServer,
                .Id = StepExchangeServerId,
                .IsOptional = True,
                .Done = f.LocalServerHasAccount.GetValueOrDefault(),
                .Action = ShellAction.SetUpExchangeServer,
                .CommandEnabled = True})
        End If

        Return list
    End Function

    ''' <summary>The first drawn required step not yet done, else the first drawn optional step not yet done, else Nothing.</summary>
    Friend Function NextStepFor(parts As Func(Of String, Boolean), facts As StepFacts) As FirstStep
        Dim steps As IReadOnlyList(Of FirstStep) = StepsFor(parts, facts)
        For Each s As FirstStep In steps
            If Not s.IsOptional AndAlso Not s.Done Then Return s
        Next
        For Each s As FirstStep In steps
            If Not s.Done Then Return s
        Next
        Return Nothing
    End Function

    ''' <summary>True when every drawn required step is done and its backing reads actually answered
    ''' (structure/sm-shell.md 6.4; CHECK-VERDICT: unknown facts never count as complete).</summary>
    Friend Function IsComplete(parts As Func(Of String, Boolean), facts As StepFacts) As Boolean
        Dim f As StepFacts = If(facts, New StepFacts())
        Dim steps As IReadOnlyList(Of FirstStep) = StepsFor(parts, f)
        Dim hasRequired As Boolean = False
        For Each s As FirstStep In steps
            If s.IsOptional Then Continue For
            hasRequired = True
            If (s.Kind = FirstStepKind.FirstFolder OrElse s.Kind = FirstStepKind.ConnectPhone) AndAlso Not f.WorkerAnswered Then
                Return False
            End If
            If s.Kind = FirstStepKind.FirstOperation AndAlso Not f.OperationsRead Then
                Return False
            End If
            If Not s.Done Then Return False
        Next
        Return hasRequired
    End Function

    ''' <summary>True when no drawn step is done yet (first-start group ordering, structure/sm-shell.md 4.2).</summary>
    Friend Function NoStepDone(parts As Func(Of String, Boolean), facts As StepFacts) As Boolean
        For Each s As FirstStep In StepsFor(parts, facts)
            If s.Done Then Return False
        Next
        Return True
    End Function

    ''' <summary>Evaluated counts and booleans for the overview header, summary and group ordering.</summary>
    Friend Function StateFor(parts As Func(Of String, Boolean), facts As StepFacts) As FirstStepsState
        Dim f As StepFacts = If(facts, New StepFacts())
        Dim steps As IReadOnlyList(Of FirstStep) = StepsFor(parts, f)
        Dim requiredCount As Integer = 0
        Dim doneRequiredCount As Integer = 0
        For Each s As FirstStep In steps
            If s.IsOptional Then Continue For
            requiredCount += 1
            If s.Done Then doneRequiredCount += 1
        Next
        Return New FirstStepsState With {
            .Dismissed = f.Dismissed,
            .Complete = IsComplete(parts, f),
            .NoStepDone = NoStepDone(parts, f),
            .Required = requiredCount,
            .DoneRequired = doneRequiredCount}
    End Function

    ''' <summary>Pure seed decision from the two legacy welcome flags (structure/sm-shell.md 6.5).</summary>
    Friend Function ShouldSeedDismissed(managerWelcomeState As String, welcomeShareDismissed As Boolean) As Boolean
        Return managerWelcomeState = ManagerWelcomeModel.Done OrElse welcomeShareDismissed
    End Function

    ''' <summary>Seeds <c>Share_FirstStepsDismissed</c> once when absent and returns its current value.</summary>
    Friend Function Seed() As Boolean
        If ShareSettings.HasFirstStepsDismissed() Then
            Dim settings As New ShareSettings()
            settings.Load()
            Return settings.FirstStepsDismissed
        End If
        Dim existing As New ShareSettings()
        existing.Load()
        Dim dismissed As Boolean = ShouldSeedDismissed(ManagerWelcomeStore.State(), existing.WelcomeShareDismissed)
        ShareSettings.WriteFirstStepsDismissed(dismissed)
        Return dismissed
    End Function

    ''' <summary>Share half of the legacy server welcome decision (spec 10-A2 M9).</summary>
    Friend Function ServerFeaturesStepDue(serverFeaturesOn As Boolean, welcomeShareDismissed As Boolean, workerAvailable As Boolean) As Boolean
        Return ServerWelcomeModel.ShouldOpen(WelcomeHalf.Share, serverFeaturesOn, welcomeShareDismissed, workerAvailable, True)
    End Function

    ''' <summary>Records the one-time first-start landing in <c>Welcome_ManagerDone</c> (<c>landed</c>).</summary>
    Friend Sub FirstStartLanding()
        Dim current As String = ManagerWelcomeStore.State()
        If current = ManagerWelcomeModel.Done OrElse current = ManagerWelcomeModel.Landed Then Return
        ManagerWelcomeStore.SetState(ManagerWelcomeModel.Landed)
    End Sub

    Friend Sub WriteLanded()
        FirstStartLanding()
    End Sub

    ' --- legacy ManagerWelcomeModel forwarders (kept until 10-J) ----------------------------------------

    Friend Function LegacySteps() As IReadOnlyList(Of ManagerWelcomeStep)
        Return New List(Of ManagerWelcomeStep) From {
            ManagerWelcomeStep.Introduction,
            ManagerWelcomeStep.Enable,
            ManagerWelcomeStep.Folder,
            ManagerWelcomeStep.Port,
            ManagerWelcomeStep.Basics,
            ManagerWelcomeStep.Finish}
    End Function

    Friend Function LegacyCanAdvance(stepKind As ManagerWelcomeStep, enabled As Boolean, folderCount As Integer) As Boolean
        Select Case stepKind
            Case ManagerWelcomeStep.Enable : Return enabled
            Case ManagerWelcomeStep.Folder : Return folderCount > 0
            Case Else : Return True
        End Select
    End Function

    Friend Function LegacyStartStep(enabled As Boolean, green As Boolean) As ManagerWelcomeStep
        If green Then Return ManagerWelcomeStep.Finish
        Return If(enabled, ManagerWelcomeStep.Folder, ManagerWelcomeStep.Introduction)
    End Function

End Module
