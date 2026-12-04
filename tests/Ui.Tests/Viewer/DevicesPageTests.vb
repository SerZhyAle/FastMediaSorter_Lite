Option Strict On

Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports fmsl
Imports Sza.UiKit.Model
Imports Ui.Tests.Fixtures
Imports Xunit

''' <summary>FMSWIN-0479 / 20-E1: Devices page gate, columns, commands, details pane and confirmations.</summary>
<Trait("Kind", "UiModel")>
Public NotInheritable Class DevicesPageTests

    <Fact>
    Public Sub Node_is_absent_when_exchange_gate_is_shut_and_ready_when_open()
        Dim fx As New ViewerFixture()
        fx.SettingsHost.ExchangeEnabled = False
        Dim node = DevicesPage.Node(fx.Context())
        Assert.Equal("devices", node.Id)
        Assert.Equal("exchange-account", node.Part)
        Assert.Equal(Availability.Absent, node.Availability.Invoke())

        fx.SettingsHost.ExchangeEnabled = True
        Assert.Equal(Availability.Ready, node.Availability.Invoke())
    End Sub

    <Fact>
    Public Async Function List_declares_ten_commands_three_columns_and_account_details() As Task
        Dim fx As New ViewerFixture()
        Dim backend = fx.SettingsHost.CreateDevicesBackend()
        Dim page = DevicesPage.Build(fx.Context(), backend)
        Dim list = Assert.IsType(Of ListSpec(Of DeviceListRow))(page.List)

        Assert.Equal({"name", "device", "state"}, list.Columns.Select(Function(c) c.Id).ToArray())
        Assert.All(list.Columns, Sub(c) Assert.False(c.Sortable))
        Assert.Equal(
            {"devices_add", "devices_attach_all", "devices_sign_in_again", "devices_diagnose",
             "devices_update_address", "devices_hand_on", "devices_change_password",
             "devices_save_standard", "devices_read_standard", "devices_sign_out"},
            list.Commands.Select(Function(k) k.Id).ToArray())

        Dim rows = Await list.Load.Invoke(CancellationToken.None)
        Assert.Single(rows)
        Assert.True(list.Checked.Invoke(rows(0)))

        Dim details = list.Details.Invoke(rows(0))
        Assert.Single(details)
        Assert.Equal("account", details(0).Id)
        Assert.Equal({"devices_d_server", "devices_d_login", "devices_d_state", "devices_d_auto"},
                     details(0).Rows.Select(Function(r) r.Id).ToArray())

        Dim autoRow = Assert.IsType(Of StateSetting)(details(0).Rows.Single(Function(r) r.Id = "devices_d_auto"))
        Assert.Equal(Localization.T("выключено"), autoRow.Text.Invoke())
        Await autoRow.Command.Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), Nothing))
        Assert.Equal(Localization.T("включено"), autoRow.Text.Invoke())
    End Function

    <Fact>
    Public Sub Confirm_questions_have_expected_defaults_and_named_verbs()
        Dim updateQ = DevicesPage.UpdateAddressQuestion("old:443", "new:443")
        Assert.Equal("q.devices-update-address", updateQ.Id)
        Assert.True(updateQ.Answers.Single(Function(a) a.Id = "ok").IsDefault)
        Assert.Equal(Localization.T("Отмена"), updateQ.Answers.Single(Function(a) a.Id = "cancel").Caption)
        Assert.Equal(ExchangeEntryText.UpdateAddressButton(), updateQ.Answers.Single(Function(a) a.Id = "ok").Caption)
        Assert.DoesNotContain(updateQ.Answers, Function(a) a.Caption = Localization.T("Да") OrElse a.Caption = Localization.T("Нет"))

        Dim signOutQ = DevicesPage.SignOutQuestion("Home", "alex")
        Assert.Equal("q.devices-sign-out", signOutQ.Id)
        Assert.True(signOutQ.Answers.Single(Function(a) a.Id = "cancel").IsDefault)
        Assert.Equal(AnswerRole.Destructive, signOutQ.Answers.Single(Function(a) a.Id = "signout").Role)
        Assert.Equal(Localization.T("Отмена"), signOutQ.Answers.Single(Function(a) a.Id = "cancel").Caption)
        Assert.Equal(ExchangeEntryText.SignOutButton(), signOutQ.Answers.Single(Function(a) a.Id = "signout").Caption)
        Assert.DoesNotContain(signOutQ.Answers, Function(a) a.Caption = Localization.T("Да") OrElse a.Caption = Localization.T("Нет"))
    End Sub

End Class
