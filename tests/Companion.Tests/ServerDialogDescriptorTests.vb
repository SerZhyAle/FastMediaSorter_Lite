Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Reflection
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Sza.UiKit.Model
Imports Xunit

''' <summary>Descriptor, secret-handling and contract facts for W3 dialogs D4-D8 (FMSWIN-0393 stages 15-G1, 15-G2).</summary>
<Collection(UiLanguageCollection.Name)>
<Trait("Kind", "UiModel")>
Public Class ServerDialogDescriptorTests

    Private Shared Function AllScenes() As DialogScene()
        Return ServerDialogs.Scenes(New ManagerPageContext())
    End Function

    <Fact>
    Public Sub NoW3HandOverShowsAPassword()
        Dim scenes As DialogScene() = AllScenes()
        Assert.NotEmpty(scenes)
        Dim sawPasswordScene As Boolean = False
        For Each sc As DialogScene In scenes
            For Each state As String In If(sc.States, New String() {"default"})
                Dim spec As DialogSpec = sc.Build(state)
                Assert.NotNull(spec)
                Dim ho As HandOverDialog = TryCast(spec, HandOverDialog)
                If ho IsNot Nothing Then
                    Assert.False(ho.IsSecret, $"HandOverDialog '{ho.Id}' must have IsSecret = False")
                End If
                If String.Equals(sc.Id, HandOverDialogs.PasswordId, StringComparison.Ordinal) Then
                    sawPasswordScene = True
                    Dim ed As EditorDialog = Assert.IsType(Of EditorDialog)(spec)
                    For Each g As SettingGroup In ed.Groups
                        For Each r As SettingBase In g.Rows
                            Dim info As InfoSetting = TryCast(r, InfoSetting)
                            If info IsNot Nothing AndAlso info.Value IsNot Nothing Then
                                Dim text As String = If(info.Value.Invoke(), "")
                                Assert.DoesNotContain(ServerDialogs.FixtureSecretPlaceholder, text, StringComparison.Ordinal)
                            End If
                        Next
                    Next
                End If
            Next
        Next
        Assert.True(sawPasswordScene)
    End Sub

    <Fact>
    Public Sub EverySecretRowIsWriteOnly()
        Dim scenes As DialogScene() = AllScenes()
        Dim secretCount As Integer = 0
        For Each sc As DialogScene In scenes
            Dim spec As DialogSpec = sc.Build("default")
            Dim ed As EditorDialog = TryCast(spec, EditorDialog)
            If ed Is Nothing Then Continue For
            For Each g As SettingGroup In ed.Groups
                For Each r As SettingBase In g.Rows
                    If TypeOf r Is SecretSetting Then
                        secretCount += 1
                        Assert.Null(r.GetType().GetProperty("Read", BindingFlags.Public Or BindingFlags.Instance))
                    End If
                Next
            Next
        Next
        Assert.True(secretCount >= 3, $"Expected at least 3 SecretSetting rows across W3 dialogs, found {secretCount}")
    End Sub

    <Fact>
    Public Sub SetupWizardHasThreeSteps()
        Dim holder As New ServerSetupDialog.Holder()
        Dim wiz As WizardDialog = ServerSetupDialog.Build(ServerDialogs.FixturePorts.Instance, "anna", False, True, holder)
        Assert.Equal(ServerSetupDialog.DialogId, wiz.Id)
        Assert.Equal(New String() {"account", "start", "result"}, wiz.Steps.Select(Function(s) s.Id).ToArray())
        Assert.NotNull(wiz.Draft)
        ' Password fact row on step 3 never exposes a plaintext password.
        Dim factGroup As SettingGroup = wiz.Steps(2).Groups.Single()
        Dim pwRow As InfoSetting = Assert.IsType(Of InfoSetting)(factGroup.Rows.Single(Function(r) r.Id = "setup.fact.password"))
        holder.Result = New ExchangeWizardResult With {.Login = "anna", .Password = "Secret123456!"}
        Assert.DoesNotContain("Secret123456!", pwRow.Value.Invoke(), StringComparison.Ordinal)

        ' Step 3 offers opening address settings by default when PublicEndpoint is unset and not first-run.
        Dim openNetRow As BoolSetting = Assert.IsType(Of BoolSetting)(factGroup.Rows.Single(Function(r) r.Id = "setup.fact.open-network"))
        Assert.True(holder.OpenAddressSettings)
        Assert.False(openNetRow.VisibleWhen.Invoke())
        holder.Result = New ExchangeWizardResult With {.Login = "anna", .AccountCreated = True, .PublicEndpoint = ""}
        Assert.True(openNetRow.VisibleWhen.Invoke())
        openNetRow.Write.Invoke(False)
        Assert.False(holder.OpenAddressSettings)
        holder.Result = New ExchangeWizardResult With {.Login = "anna", .AccountCreated = True, .PublicEndpoint = "203.0.113.7:22022"}
        Assert.False(openNetRow.VisibleWhen.Invoke())
    End Sub

    <Fact>
    Public Sub ResetIsDestructive()
        Dim noop As Func(Of DraftValues, CancellationToken, Task(Of DraftResult)) = Function(d, ct) Task.FromResult(DraftResult.Applied)
        Dim resetDlg As EditorDialog = AccountDialog.Build(AccountDialogMode.Reset, ServerTarget.Local, "anna", False, noop)
        Assert.Equal(AccountDialog.ResetId, resetDlg.Id)
        Assert.NotNull(resetDlg.SaveIsDestructive)
        Assert.True(resetDlg.SaveIsDestructive(New DraftValues()))

        Dim addDlg As EditorDialog = AccountDialog.Build(AccountDialogMode.Add, ServerTarget.Local, "", False, noop)
        Assert.Null(addDlg.SaveIsDestructive)
    End Sub

    <Fact>
    Public Sub AccountAddEmptyLoginRefusesWithSpecificMessage()
        Dim noop As Func(Of DraftValues, CancellationToken, Task(Of DraftResult)) = Function(d, ct) Task.FromResult(DraftResult.Applied)
        Dim addDlg As EditorDialog = AccountDialog.Build(AccountDialogMode.Add, ServerTarget.Local, "", False, noop)
        Dim loginRow As TextSetting = Assert.IsType(Of TextSetting)(addDlg.Groups(0).Rows.Single(Function(r) r.Id = "account.login"))

        Dim emptyRowErr As String = loginRow.Validate.Invoke("")
        Assert.Equal(ExchangeAdminText.LoginRequired(), emptyRowErr)
        Assert.NotEqual(loginRow.Description, emptyRowErr)
        Assert.Equal(ExchangeAdminText.LoginRequired(), loginRow.Validate.Invoke("   "))
        Assert.Equal(ExchangeAdminText.LoginHint(), loginRow.Validate.Invoke("ab"))
        Assert.Null(loginRow.Validate.Invoke("anna"))

        Dim emptyDraft As New DraftValues()
        Dim refused As DraftResult = addDlg.Validate.Invoke(emptyDraft)
        Assert.False(refused.IsApplied)
        Dim issue As RowIssue = Assert.Single(refused.Issues)
        Assert.Equal("account.login", issue.RowId)
        Assert.Equal(ExchangeAdminText.LoginRequired(), issue.Message)
    End Sub

    <Fact>
    Public Sub AccountDialogGroupOmitsRepeatingTitle()
        Dim noop As Func(Of DraftValues, CancellationToken, Task(Of DraftResult)) = Function(d, ct) Task.FromResult(DraftResult.Applied)
        Dim dialogs As EditorDialog() = {
            AccountDialog.Build(AccountDialogMode.Add, ServerTarget.Local, "", False, noop, firstAccount:=False),
            AccountDialog.Build(AccountDialogMode.Add, ServerTarget.Local, "", False, noop, firstAccount:=True),
            AccountDialog.Build(AccountDialogMode.Add, ServerTarget.Remote, "", True, noop, offeredOverride:=True),
            AccountDialog.Build(AccountDialogMode.Reset, ServerTarget.Local, "anna", False, noop),
            AccountDialog.Build(AccountDialogMode.Kind, ServerTarget.Remote, "anna", False, noop, offeredOverride:=True)
        }
        For Each dlg As EditorDialog In dialogs
            Dim group As SettingGroup = Assert.Single(dlg.Groups)
            Assert.False(group.Collapsible)
            Assert.True(String.IsNullOrEmpty(group.Caption))
            Assert.True(group.HeaderCommands Is Nothing OrElse group.HeaderCommands.Count = 0)
        Next
    End Sub

    <Fact>
    Public Sub Single_group_server_editors_omit_repeating_bands()
        Dim groupIds As String() = {
            "limits.main",
            "inv.create.main",
            "shared.main",
            "remote.target.main",
            "handover.password",
            "connstring.main"}
        Dim found As New HashSet(Of String)(StringComparer.Ordinal)

        For Each scene As DialogScene In AllScenes()
            For Each state As String In If(scene.States, New String() {"default"})
                Dim editor As EditorDialog = TryCast(scene.Build(state), EditorDialog)
                If editor Is Nothing Then Continue For

                For Each group As SettingGroup In editor.Groups
                    If Not groupIds.Contains(group.Id, StringComparer.Ordinal) Then Continue For
                    Assert.False(group.Collapsible, $"Group '{group.Id}' must not be collapsible")
                    Assert.True(String.IsNullOrEmpty(group.Caption), $"Group '{group.Id}' must not have a caption")
                    Assert.True(group.HeaderCommands Is Nothing OrElse group.HeaderCommands.Count = 0)
                    found.Add(group.Id)
                Next
            Next
        Next

        For Each groupId As String In groupIds
            Assert.Contains(groupId, found)
        Next
    End Sub

    <Fact>
    Public Sub PickerAffirmativeIsJoin()
        Dim dlg As PickerDialog = LocalAccountPickerDialog.Build(New String() {"bob", "anna"}, "anna")
        Assert.Equal(LocalAccountPickerDialog.DialogId, dlg.Id)
        Assert.Equal(PickerKind.Candidates, dlg.Kind)
        Dim def As DialogAnswer = dlg.Answers.Single(Function(a) a.IsDefault)
        Assert.Equal("join", def.Id)
        Assert.Equal(AnswerRole.Affirmative, def.Role)
    End Sub

    <Fact>
    Public Sub AllThirteenW3DialogScenesAreRegistered()
        Dim ids As HashSet(Of String) = AllScenes().Select(Function(s) s.Id).ToHashSet(StringComparer.Ordinal)
        Dim expected As String() = {
            ServerSetupDialog.DialogId,
            HandOverDialogs.PasswordId,
            HandOverDialogs.ConnectionStringId,
            HandOverDialogs.ConnectionStringQrId,
            AccountDialog.AddId,
            AccountDialog.ResetId,
            AccountDialog.KindId,
            LimitsDialog.DialogId,
            InvitationDialogs.CreateId,
            InvitationDialogs.SharedCodeId,
            InvitationDialogs.CreatedId,
            InvitationDialogs.NoAddressId,
            HandOverDialogs.AdminPasswordId,
            LocalAccountPickerDialog.DialogId
        }
        For Each id As String In expected
            Assert.Contains(id, ids)
        Next
    End Sub

    <Fact>
    Public Sub AdminPasswordConfirmAndAnswersFollowSignInMode()
        Dim noop As Func(Of String, CancellationToken, Task(Of String)) = Function(s, ct) Task.FromResult(Of String)(Nothing)
        Dim signIn As SecretDialog = HandOverDialogs.AdminPassword(isSignIn:=True, check:=noop)
        Assert.False(signIn.Confirm)
        Assert.Equal(1, signIn.MinLength)
        Assert.Equal(Localization.T("Войти"), signIn.Answers.Single(Function(a) a.Role = AnswerRole.Affirmative).Caption)

        Dim setPw As SecretDialog = HandOverDialogs.AdminPassword(isSignIn:=False, check:=noop)
        Assert.True(setPw.Confirm)
        Assert.Equal(ExchangePasswordPolicy.MinLength, setPw.MinLength)
        Assert.Equal(Localization.T("Задать"), setPw.Answers.Single(Function(a) a.Role = AnswerRole.Affirmative).Caption)
    End Sub

    <Fact>
    Public Sub LimitsExtractPreservesSubMbBytesWhenUntouched()
        Dim original As New ExchangeAccountLimits With {
            .DevicesPerAccount = 3,
            .ClipboardMaxBytes = 512L * 1024L
        }
        Dim dlg As EditorDialog = LimitsDialog.Build(ServerTarget.Local, "anna", original,
                                                     Function(d, ct) Task.FromResult(DraftResult.Applied))
        ' Draft has no pending edits; bind readers would provide 0 MB for clipboard -> preserves original 512 KB.
        Dim extracted As ExchangeAccountLimits = LimitsDialog.ExtractLocalLimits(dlg.Draft, original)
        Assert.NotNull(extracted)
        Assert.Equal(512L * 1024L, extracted.ClipboardMaxBytes)
    End Sub

    <Fact>
    Public Sub ServerSetupDialogsAdminUsesKitImplementation()
        Assert.IsType(Of KitServerSetupDialogs)(ServerSetupDialogs.Admin)
    End Sub

End Class
