Option Strict On

Imports System.Threading
Imports FastMediaSorterCompanion
Imports Xunit

    ''' <summary>FMSWIN-0393 stage 15-A1: the Core classes the exchange server window and its kit successor share.</summary>
<Collection(UiLanguageCollection.Name)>
Public Class ServerAdminStateTests
        <Fact>
        Public Sub HostSettings_TakeBaseline_ClampsTheReport()
            Dim h As New ExchangeHostSettings()
            h.TakeBaseline(New ExchangeProcess.InspectReport With {.KeepAwake = True, .LogRetentionDays = 0, .MaxAccounts = 99999})
            Assert.True(h.BaselineAwake)
            Assert.Equal(1, h.BaselineDays)
            Assert.Equal(1000, h.BaselineMaxAccounts)
            h.TakeBaseline(New ExchangeProcess.InspectReport With {.LogRetentionDays = 99999, .MaxAccounts = 0})
            Assert.Equal(36500, h.BaselineDays)
            Assert.Equal(1, h.BaselineMaxAccounts)
        End Sub

        <Fact>
        Public Sub HostSettings_IsPending_ComparesEachField()
            Dim h As New ExchangeHostSettings()
            Assert.False(h.IsPending(False, 31, 10))
            Assert.True(h.IsPending(True, 31, 10))
            Assert.True(h.IsPending(False, 30, 10))
            Assert.True(h.IsPending(False, 31, 11))
        End Sub

        <Fact>
        Public Sub RunController_StopAndStart_UseTheDelegates()
            Dim run As New ExchangeRunController(Nothing,
                Function() ExchangeProcess.StartOutcome.AlreadyRunning,
                Function() ExchangeProcess.StopOutcome.NotRunning)
            Dim started As ServerActionResult = run.StartAsync(8443, CancellationToken.None).GetAwaiter().GetResult()
            Assert.True(started.Ok)
            Assert.Equal(ExchangeText.StartResult(ExchangeProcess.StartOutcome.AlreadyRunning, 8443), started.Text)
            Dim stopped As ServerActionResult = run.StopAsync(CancellationToken.None).GetAwaiter().GetResult()
            Assert.True(stopped.Ok)
            Assert.Equal(ExchangeText.StopResult(ExchangeProcess.StopOutcome.NotRunning), stopped.Text)
        End Sub

        <Theory>
        <InlineData("exchange.run", "NotConfigured", "Disabled", 7)>
        <InlineData("exchange.run", "Stopped", "Enabled", 0)>
        <InlineData("exchange.run", "Unreadable", "Disabled", 2)>
        <InlineData("exchange.run", "ServiceRunning", "Disabled", 1)>
        <InlineData("exchange.run", "RunningConsole", "Enabled", 0)>
        <InlineData("exchange.server.setup", "ServiceStopped", "Hidden", 0)>
        <InlineData("exchange.server.setup", "NotConfigured", "Enabled", 0)>
        <InlineData("exchange.server.setup", "Stopped", "Hidden", 0)>
        <InlineData("exchange.cert.replace", "ServiceRunning", "Disabled", 4)>
        <InlineData("exchange.cert.replace", "Unreadable", "Disabled", 2)>
        <InlineData("exchange.devices.revoke", "Stopped", "Disabled", 3)>
        <InlineData("exchange.devices.revoke", "RunningConsole", "Enabled", 0)>
        <InlineData("exchange.server.keep", "ServiceRunning", "Disabled", 1)>
        <InlineData("exchange.server.reach", "Stopped", "Hidden", 0)>
        <InlineData("exchange.server.reach", "RunningConsole", "Enabled", 0)>
        <InlineData("exchange.unknown.row", "Unreadable", "Enabled", 0)>
        Public Sub PageState_Row_FollowsTheStatesColumn(rowId As String, kindName As String, gateName As String, reason As Integer)
            Dim m As New ExchangeGroupModel With {.Kind = CType([Enum].Parse(GetType(ExchangeRunKind), kindName), ExchangeRunKind), .Fingerprint = "AB", .ShowFingerprint = True, .PublicEndpoint = "h:1"}
            Dim snap As New ExchangeSnapshot With {.Report = New ExchangeProcess.InspectReport()}
            Dim a As RowAvailability = ExchangeServerPageState.Row(rowId, snap, m)
            Assert.Equal(gateName, a.Gate.ToString())
            Assert.Equal(If(reason = 0, "", ExchangeServerPageState.ReasonText(reason)), a.Reason)
        End Sub

        <Fact>
        Public Sub PageState_ConnectionStringAndFingerprint_FollowTheCertificate()
            Dim snap As New ExchangeSnapshot With {.Report = New ExchangeProcess.InspectReport()}
            Dim noEndpoint As New ExchangeGroupModel With {.Kind = ExchangeRunKind.Stopped, .ShowFingerprint = True}
            Assert.Equal(ExchangeServerPageState.ReasonText(5), ExchangeServerPageState.Row("exchange.server.connstring", snap, noEndpoint).Reason)
            Dim noCert As New ExchangeGroupModel With {.Kind = ExchangeRunKind.Stopped}
            Assert.Equal(RowGate.Hidden, ExchangeServerPageState.Row("exchange.server.connstring", snap, noCert).Gate)
            Assert.Equal(ExchangeServerPageState.ReasonText(6), ExchangeServerPageState.Row("exchange.cert.fingerprint", snap, noCert).Reason)
            ' The probe-free pass (no report) is never Broken.
            Dim unread As New ExchangeGroupModel With {.Kind = ExchangeRunKind.Unreadable}
            Assert.Equal(RowGate.Enabled, ExchangeServerPageState.Row("exchange.inv.create", New ExchangeSnapshot(), unread).Gate)
            Assert.Equal(ServerSituation.Broken, ExchangeServerPageState.Situation(unread))
        End Sub
    End Class
