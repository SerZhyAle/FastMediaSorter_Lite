Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Fms.UiKit.Model
Imports Xunit

''' <summary>Unit and descriptor tests for FMSWIN-0474 (stage 15-H remote-admin pages/dialogs and 15-I default-on switch).</summary>
<Collection(UiLanguageCollection.Name)>
<Trait("Kind", "UiModel")>
Public Class RemoteAdminKitTests

    Private NotInheritable Class MemoryPort
        Implements IExchangeSettingsPort

        Private ReadOnly _map As New Dictionary(Of String, String)(StringComparer.Ordinal)

        Public Function GetValue(name As String) As String Implements IExchangeSettingsPort.GetValue
            Dim v As String = Nothing
            Return If(_map.TryGetValue(name, v), v, Nothing)
        End Function

        Public Sub SetValue(name As String, value As String) Implements IExchangeSettingsPort.SetValue
            _map(name) = value
        End Sub

        Public Sub DeleteValue(name As String) Implements IExchangeSettingsPort.DeleteValue
            _map.Remove(name)
        End Sub
    End Class

    Private NotInheritable Class StubHandshake
        Implements IExchangeAdminHandshake

        Public Function ProbeAsync(host As String, port As Integer, ct As CancellationToken) As Task(Of ExchangeCertificateInfo) Implements IExchangeAdminHandshake.ProbeAsync
            Throw New InvalidOperationException("StubHandshake never connects.")
        End Function

        Public Function ConnectPinnedAsync(host As String, port As Integer, leafPin As String, keyPin As String,
                                           ct As CancellationToken) As Task(Of ExchangeTlsConnection) Implements IExchangeAdminHandshake.ConnectPinnedAsync
            Throw New InvalidOperationException("StubHandshake never connects.")
        End Function
    End Class

    Private Shared Function MakeRemoteContext(Optional isFixture As Boolean = False) As RemoteExchangeContext
        Dim port As New MemoryPort()
        Dim targets As New ExchangeAdminTargets(port, Function() New DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc))
        Dim controller As New RemoteAdminController(targets, New StubHandshake(), Function() 0L,
                                                    Function(span, ct) Task.CompletedTask, Sub(line)
                                                                                           End Sub)
        Return New RemoteExchangeContext(controller, New RemoteAdminConfirm(port), isFixture:=isFixture)
    End Function

    <Fact>
    Public Sub ExchangeServer_opens_by_default_without_KitSwitch_and_remote_gate_stays_shut()
        Assert.False(ExchangeRemoteAdminFeatures.Offered)
        Assert.True(ManagerUiCatalog.HasWindow(ServerWindowSpec.WindowId))
        Assert.IsType(Of KitServerSetupDialogs)(ServerSetupDialogs.Current)

        Dim root As String = ExchangeTestSupport.CompanionDir()
        For Each rel As String In {"TrayContext.vb", "Ui\ManagerUiCatalog.vb", "Core\ServerAdmin\IServerSetupDialogs.vb"}
            Dim code As String = ExchangeTestSupport.CodeOnly(File.ReadAllText(Path.Combine(root, rel)))
            Assert.DoesNotContain("KitSwitch.UseKit(ServerWindowSpec.WindowId)", code)
            Assert.DoesNotContain("KitSwitch.UseKit(""exchange-server"")", code)
        Next
    End Sub

    <Fact>
    Public Sub ServerWindowSpec_supports_both_set_D_and_remote_only_set_D_prime()
        Dim snap As New ExchangeSnapshot With {.Report = New ExchangeProcess.InspectReport With {.Answered = True, .Accounts = 1}}
        Dim localCtx As New ManagerPageContext With {
            .Server = New ServerAdminContext(New ExchangeSettings(), snap, localInstalledOverride:=True, persistSettings:=False),
            .RemoteExchange = MakeRemoteContext(isFixture:=True)}
        Dim localSpec As WindowSpec = ServerWindowSpec.Build(localCtx)
        Assert.Equal("exchange", localSpec.FirstPage)
        Assert.Equal("exchange-remote-admin", localSpec.Aliases("remote-admin"))
        Dim treeD As NavTree = localSpec.Tree.Invoke()
        Assert.Equal({"local", "remote", "jumps"}, treeD.Sections.Select(Function(s) s.Id).ToArray())
        Dim localIds As String() = treeD.Sections(0).Entries.OfType(Of PageNode)().Select(Function(p) p.Id).ToArray()
        Assert.Contains("exchange-remote-admin", localIds)
        Assert.Equal("remote-admin", treeD.Sections(0).Entries.OfType(Of PageNode)().Single(Function(p) p.Id = "exchange-remote-admin").Part)
        Dim remoteNode As PageNode = Assert.IsType(Of PageNode)(treeD.Sections(1).Entries.Single())
        Assert.Equal("remote-exchange", remoteNode.Id)
        Assert.Equal("remote-admin", remoteNode.Part)

        Dim remoteOnlyCtx As New ManagerPageContext With {
            .Server = New ServerAdminContext(New ExchangeSettings(), snap, localInstalledOverride:=False, persistSettings:=False),
            .RemoteExchange = MakeRemoteContext(isFixture:=True)}
        Dim specDPrime As WindowSpec = ServerWindowSpec.Build(remoteOnlyCtx)
        Assert.Equal("remote-exchange", specDPrime.FirstPage)
        Dim treeDPrime As NavTree = specDPrime.Tree.Invoke()
        Assert.Single(treeDPrime.Sections)
        Assert.Equal("remote-exchange", Assert.IsType(Of PageNode)(treeDPrime.Sections(0).Entries.Single()).Id)
    End Sub

    <Fact>
    Public Sub ExchangeRemoteAdminPage_has_access_and_browser_groups_and_write_only_secret()
        Dim report As New ExchangeProcess.InspectReport With {
            .Answered = True,
            .Accounts = 1,
            .AdminOn = True,
            .AdminPasswordSet = True,
            .AdminAllowedAddresses = New String() {"10.0.0.1"},
            .AdminSessionLifetimeMinutes = 30,
            .WebDir = "C:\web",
            .Listen = ":22022",
            .Fingerprint = "a1b2c3d4"
        }
        Dim ctx As New ManagerPageContext With {
            .Server = New ServerAdminContext(New ExchangeSettings(), New ExchangeSnapshot With {.Report = report},
                                             localInstalledOverride:=True, persistSettings:=False)}
        Dim node As PageNode = ExchangeRemoteAdminPage.Node(ctx)
        Assert.Equal("exchange-remote-admin", node.Id)
        Assert.Equal("remote-admin", node.Part)

        Dim page As SettingsPage = Assert.IsType(Of SettingsPage)(node.Content.Invoke())
        Assert.Equal({"access", "browser"}, page.Groups.Select(Function(g) g.Id).ToArray())
        Assert.Equal("radmin", page.DraftSets.Single().Id)
        Assert.True(page.Groups(1).OpenWhen.Invoke().GetValueOrDefault())

        Dim pwRow As SecretSetting = Assert.IsType(Of SecretSetting)(page.Groups(0).Rows.Single(Function(r) r.Id = "exchange.radmin.password"))
        Assert.Null(pwRow.Write)
        Assert.Null(pwRow.Clear)
        Assert.NotNull(pwRow.Command)
        Assert.Equal("exchange.radmin.password.set", pwRow.Command.Id)
        Assert.True(pwRow.HasValue.Invoke())
    End Sub

    <Fact>
    Public Sub RemoteExchangePage_has_seven_groups_and_live_signin_caption()
        Dim rc As RemoteExchangeContext = MakeRemoteContext(isFixture:=True)
        Dim ctx As New ManagerPageContext With {.RemoteExchange = rc}
        Dim node As PageNode = RemoteExchangePage.Node(ctx)
        Assert.Equal("remote-exchange", node.Id)
        Assert.Equal("remote-admin", node.Part)

        Dim page As SettingsPage = Assert.IsType(Of SettingsPage)(node.Content.Invoke())
        Assert.Equal({"connection", "status", "accounts", "devices", "invitations", "shared-invitation", "limits"},
                     page.Groups.Select(Function(g) g.Id).ToArray())

        Dim signIn As KitCommand = page.Commands.Single()
        Assert.Equal("remote.signin", signIn.Id)
        Assert.Equal(CommandRank.Primary, signIn.Rank)

        rc.FixturePhaseOverride = RemoteAdminPhase.SignedOut
        Assert.Equal(Localization.T("Войти"), signIn.LiveCaption.Invoke())
        rc.FixturePhaseOverride = RemoteAdminPhase.SigningIn
        Assert.Equal(Localization.T("Отмена"), signIn.LiveCaption.Invoke())
        rc.FixturePhaseOverride = RemoteAdminPhase.SignedIn
        Assert.Equal(Localization.T("Выйти"), signIn.LiveCaption.Invoke())
    End Sub

    <Fact>
    Public Sub RemoteExchangeContext_subscribes_and_detaches_system_events_and_clears_on_target_switch()
        Dim before As Integer = RemoteAdminController.AttachedSystemEventHandlers
        Dim rc As RemoteExchangeContext = MakeRemoteContext(isFixture:=False)
        Dim t1 As ExchangeAdminTarget = Nothing
        Dim t2 As ExchangeAdminTarget = Nothing
        Assert.Equal(ExchangeAdminTargetResult.Saved, rc.Controller.Targets.Add("One", "one.example.org:22022", t1))
        Assert.Equal(ExchangeAdminTargetResult.Saved, rc.Controller.Targets.Add("Two", "two.example.org:22022", t2))

        Assert.Null(rc.SelectedTargetIdOrNothing())
        Using rc.Subscribe(Sub()
                           End Sub)
            Assert.Equal(before + 2, RemoteAdminController.AttachedSystemEventHandlers)
            rc.SelectTargetById(t1.Id)
            Assert.Equal(t1.Id, rc.SelectedTargetIdOrNothing())
            rc.SeedStatus(New RemoteAdminStatusView(1, 10, 1, 1, 0, 0, 0, 0, 0L, False, False, 31, True))
            Assert.True(rc.HasStatusRows)

            rc.SelectTargetById(t2.Id)
            Assert.Equal(t2.Id, rc.SelectedTargetIdOrNothing())
            Assert.False(rc.HasStatusRows)
        End Using
        Assert.Equal(before, RemoteAdminController.AttachedSystemEventHandlers)
    End Sub

    <Fact>
    Public Sub RemoteDialogs_confirm_has_safe_default_skip_match_and_scenes_are_registered()
        Dim skipFlag As Boolean = False
        Dim q As QuestionDialog = RemoteDialogs.ConfirmQuestion("Remove?", Localization.T("Удалить"), allowSkip:=True, skipWhen:=Function() skipFlag)
        Assert.Equal(RemoteDialogs.ConfirmId, q.Id)
        Assert.NotNull(q.[Option])
        Assert.False(q.[Option].InitialChecked)
        Assert.Equal(RemoteDialogs.ConfirmAnswerId, q.SkippedAnswer)
        Dim defAnswer As DialogAnswer = q.Answers.Single(Function(a) a.IsDefault)
        Assert.Equal(AnswerRole.Cancel, defAnswer.Role)
        Assert.Contains(q.Answers, Function(a) a.Id = q.SkippedAnswer AndAlso a.Role = AnswerRole.Destructive)

        Dim scenes As HashSet(Of String) = ServerDialogs.Scenes(New ManagerPageContext()).Select(Function(s) s.Id).ToHashSet(StringComparer.Ordinal)
        For Each id As String In {RemoteDialogs.TargetId, RemoteDialogs.ConfirmId, RemoteDialogs.BrowserQrId,
                                  RemoteDialogs.PairingCodeId, RemoteDialogs.TargetForgetConfirmId, RemoteDialogs.TargetRemoveConfirmId}
            Assert.Contains(id, scenes)
        Next
    End Sub

    Private Shared Sub SetDraftPending(d As DraftValues, rowId As String, value As Object)
        Dim m = GetType(DraftValues).GetMethod("SetPending", System.Reflection.BindingFlags.Instance Or System.Reflection.BindingFlags.NonPublic)
        Assert.NotNull(m)
        m.Invoke(d, New Object() {rowId, value})
    End Sub

    <Fact>
    Public Sub Remote_target_and_limits_dialogs_validate_and_extract_correctly()
        Dim port As New MemoryPort()
        Dim targets As New ExchangeAdminTargets(port)
        Dim holder As New RemoteDialogs.TargetHolder()
        Dim dlg As EditorDialog = RemoteDialogs.ServerTarget(targets, Nothing, holder)
        Assert.Equal(RemoteDialogs.TargetId, dlg.Id)

        Dim draft As New DraftValues()
        SetDraftPending(draft, "remote.target.name", "Lab")
        SetDraftPending(draft, "remote.target.address", "bad-address")
        Dim badRes As DraftResult = dlg.Save(draft, CancellationToken.None).GetAwaiter().GetResult()
        Assert.False(badRes.IsApplied)

        SetDraftPending(draft, "remote.target.address", "lab.example.org:22022")
        Dim okRes As DraftResult = dlg.Save(draft, CancellationToken.None).GetAwaiter().GetResult()
        Assert.True(okRes.IsApplied)
        Assert.False(String.IsNullOrEmpty(holder.SavedId))

        Dim orig As New ExchangeAccountLimits With {.DevicesPerAccount = 4, .ClipboardMaxBytes = 2048L}
        Dim limDlg As EditorDialog = LimitsDialog.Build(ServerTarget.Remote, "", orig,
                                                        Function(d, ct) Task.FromResult(DraftResult.Applied),
                                                        isServerPolicy:=True, currentMaxAccounts:=15)
        Assert.Contains(limDlg.Groups(0).Rows, Function(r) r.Id = "limits.maxaccounts" AndAlso TypeOf r Is OptionalNumberSetting)
        Dim limDraft As New DraftValues()
        SetDraftPending(limDraft, "limits.devices", CType(8, Integer?))
        SetDraftPending(limDraft, "limits.maxaccounts", CType(25, Integer?))
        Dim extracted As ExchangeAccountLimits = LimitsDialog.ExtractRemoteLimits(limDraft, orig)
        Assert.Equal(8, extracted.DevicesPerAccount)
        Assert.Equal(2048L, extracted.ClipboardMaxBytes)
        Assert.Equal(25, LimitsDialog.ExtractRemoteMaxAccounts(limDraft, 15))
    End Sub

    <Fact>
    Public Sub Remote_account_and_shared_dialogs_require_typed_password_without_generator()
        Dim noop As Func(Of DraftValues, CancellationToken, Task(Of DraftResult)) = Function(d, ct) Task.FromResult(DraftResult.Applied)
        Dim addDlg As EditorDialog = AccountDialog.Build(AccountDialogMode.Add, ServerTarget.Remote, "", preferTyped:=True, save:=noop)
        Assert.DoesNotContain(addDlg.Groups(0).Rows, Function(r) r.Id = "account.password.mode")
        Assert.Contains(addDlg.Groups(0).Rows, Function(r) r.Id = "account.password" AndAlso TypeOf r Is SecretSetting)

        Dim sharedDlg As EditorDialog = InvitationDialogs.SharedCode(ServerTarget.Remote, InvitationDialogs.KindMember, preferTyped:=True, save:=noop)
        Assert.DoesNotContain(sharedDlg.Groups(0).Rows, Function(r) r.Id = "shared.password.mode")
        Assert.Contains(sharedDlg.Groups(0).Rows, Function(r) r.Id = "shared.password" AndAlso TypeOf r Is SecretSetting)
    End Sub

End Class
