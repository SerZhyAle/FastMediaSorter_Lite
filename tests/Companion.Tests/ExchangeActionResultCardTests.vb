Option Strict On

Imports System.Collections.Generic
Imports System.Drawing
Imports System.Linq
Imports System.Reflection
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Windows.Forms
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' Regression and contract tests for FMSWIN-0391: every action-starting card on the local exchange server
''' settings page owns its own result label so actions started in one card never write into a hidden card.
''' </summary>
<Collection(UiLanguageCollection.Name)>
Public Class ExchangeActionResultCardTests
    Implements IDisposable

    Private ReadOnly _dir As String
    Private ReadOnly _accountLogin As String = "test-0391-" & Guid.NewGuid().ToString("N").Substring(0, 8)

    Public Sub New()
        ExchangeTestSupport.Reset()
        _dir = ExchangeTestSupport.MakeFakeComponent(True, False, False)
        ExchangeProcess.ExeDirectoryOverride = _dir
        ExchangeProcess.RunOverride = AddressOf StandIn
        ExchangeAdmin.PipeNameOverride = "fms-exchange-result-test-" & Guid.NewGuid().ToString("N").Substring(0, 12)
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        ExchangeTestSupport.Reset()
        ExchangeTestSupport.DeleteQuietly(_dir)
    End Sub

    Private Function StandIn(args As String(), stdin As String) As ExchangeProcess.RunResult
        Dim r As New ExchangeProcess.RunResult With {.Started = True}
        Select Case args(0)
            Case "inspect"
                r.StdOut = "{""dataDir"":""C:\\fms-test-no-such-dir"",""configPresent"":true,""accounts"":2,""devices"":2,""certPresent"":true,""fingerprint"":""SHA256:abc"",""listen"":"":22022"",""portRange"":""40000-40100"",""publicEndpoint"":""""}"
            Case "account"
                r.StdOut = "[{""login"":""" & _accountLogin & """,""createdAt"":""2026-10-07T10:00:00Z"",""devices"":2},{""login"":""bob"",""createdAt"":""2026-10-07T11:30:00Z"",""devices"":0}]"
            Case "device"
                r.StdOut = "[]"
            Case "set-endpoint"
                r.ExitCode = 0
        End Select
        Return r
    End Function

    Private Shared Function Field(Of T)(obj As Object, name As String) As T
        Return DirectCast(obj.GetType().GetField(name, BindingFlags.Instance Or BindingFlags.NonPublic).GetValue(obj), T)
    End Function

    Private Shared Sub Pump(until As Func(Of Boolean), what As String)
        Dim deadline As DateTime = DateTime.UtcNow.AddSeconds(15)
        While DateTime.UtcNow < deadline AndAlso Not until()
            Application.DoEvents()
            Thread.Sleep(15)
        End While
        Assert.True(until(), "timed out waiting for " & what)
    End Sub

    <Fact, Trait("Kind", "UiForm"), Trait("Form", "Share_Settings_Form")>
    Public Sub Starting_an_action_in_one_card_shows_result_there_while_other_card_keeps_its_old_line()
        ExchangeTestSupport.OnUi(
            Sub()
                Using form As New Share_Settings_Form(destination:=SettingsDestination.ExchangeServer)
                    form.StartPosition = FormStartPosition.Manual
                    form.Location = New Point(-6000, -6000)
                    form.ShowInTaskbar = False
                    form.Show()
                    form.SelectSettingsPage("exchange")

                    Dim accounts As ListView = Field(Of ListView)(form, "_lvXAccounts")
                    Pump(Function() accounts.Items.Count = 2, "the accounts list")
                    Pump(Function() Not Field(Of Boolean)(form, "_exBusy") AndAlso Not Field(Of Boolean)(form, "_exAccReading"), "initial exchange loads")

                    Dim groups = ExchangeTestSupport.SettingsGroups(form, "exchange")
                    Dim cardServer = groups.Single(Function(g) g.Id = "server").Card
                    Dim cardAccounts = groups.Single(Function(g) g.Id = "accounts").Card
                    Dim cardAdvanced = groups.Single(Function(g) g.Id = "advanced").Card
                    Dim lblServer = Field(Of Label)(form, "_lblXServerResult")
                    Dim lblAccounts = Field(Of Label)(form, "_lblXAccountsResult")
                    Dim lblAdvanced = Field(Of Label)(form, "_lblXResult")

                    ' Action 1 in the Advanced card: apply a public endpoint.
                    form.SelectSettingsPage("exchange", "advanced")
                    Application.DoEvents()
                    Assert.True(cardAdvanced.Visible)
                    Assert.False(cardServer.Visible)

                    Dim txtEndpoint = Field(Of TextBox)(form, "_txtXEndpoint")
                    Dim btnApplyEndpoint = Field(Of Button)(form, "_btnXApplyEndpoint")
                    txtEndpoint.Text = "203.0.113.10:22022"
                    Application.DoEvents()
                    Assert.True(btnApplyEndpoint.Visible)
                    btnApplyEndpoint.PerformClick()
                    Pump(Function() lblAdvanced.Visible AndAlso lblAdvanced.Text.Length > 0 AndAlso Not Field(Of Boolean)(form, "_exBusy"), "advanced endpoint result")

                    Dim advancedLine As String = lblAdvanced.Text
                    Assert.Equal(ExchangeAdminText.ConfigResult(ExchangeProcess.ConfigOutcome.Saved, ExchangeAdminText.EndpointSaved()), advancedLine)
                    Assert.True(cardAdvanced.Contains(lblAdvanced))

                    ' Action 2 in the Server card while Advanced is hidden: click Start (fake exe fails to launch cleanly).
                    form.SelectSettingsPage("exchange", "server")
                    Application.DoEvents()
                    Assert.False(cardAdvanced.Visible)
                    Assert.True(cardServer.Visible)

                    Dim btnStart = Field(Of Button)(form, "_btnXStart")
                    Assert.True(btnStart.Visible AndAlso btnStart.Enabled)
                    btnStart.PerformClick()
                    Pump(Function() lblServer.Visible AndAlso lblServer.Text.Length > 0 AndAlso Not Field(Of Boolean)(form, "_exBusy"), "server start result")

                    Dim serverLine As String = lblServer.Text
                    Assert.Equal(ExchangeText.StartResult(ExchangeProcess.StartOutcome.Failed, 22022), serverLine)
                    Assert.True(cardServer.Contains(lblServer))
                    Assert.Equal(advancedLine, lblAdvanced.Text)

                    ' Action 3 in the Accounts card while Server and Advanced are hidden: show unkept password.
                    form.SelectSettingsPage("exchange", "accounts")
                    Application.DoEvents()
                    Assert.False(cardServer.Visible)
                    Assert.False(cardAdvanced.Visible)
                    Assert.True(cardAccounts.Visible)

                    accounts.Handle.ToString()
                    accounts.Items(0).Selected = True
                    Field(Of ExchangeSettings)(form, "_exSettings").KeepAccountPasswords = True
                    GetType(Share_Settings_Form).GetMethod("ApplyAccountsView", BindingFlags.Instance Or BindingFlags.NonPublic).
                        Invoke(form, New Object() {False})
                    Application.DoEvents()

                    Dim btnShowPw = Field(Of Button)(form, "_btnXShowPw")
                    Assert.True(btnShowPw.Visible)
                    btnShowPw.PerformClick()

                    Assert.True(lblAccounts.Visible)
                    Assert.True(cardAccounts.Contains(lblAccounts))
                    Assert.Equal(ExchangeAdminText.NotKept(_accountLogin), lblAccounts.Text)
                    Assert.Equal(serverLine, lblServer.Text)
                    Assert.Equal(advancedLine, lblAdvanced.Text)
                    form.Hide()
                End Using
            End Sub)
    End Sub

    <Fact>
    Public Sub Every_exchange_action_card_owns_its_result_label_and_every_ShowXResult_names_a_matching_target()
        ExchangeTestSupport.OnUi(
            Sub()
                Using form As New Share_Settings_Form(destination:=SettingsDestination.ExchangeServer)
                    Dim groups = ExchangeTestSupport.SettingsGroups(form, "exchange")
                    Dim expectedCards As New Dictionary(Of String, String)(StringComparer.Ordinal) From {
                        {"server", "_lblXServerResult"},
                        {"accounts", "_lblXAccountsResult"},
                        {"devices", "_lblXDevicesResult"},
                        {"invitations", "_lblXInvitationsResult"},
                        {"advanced", "_lblXResult"}
                    }
                    Assert.Equal(expectedCards.Keys.OrderBy(Function(k) k, StringComparer.Ordinal).ToArray(),
                                 groups.Select(Function(g) g.Id).OrderBy(Function(k) k, StringComparer.Ordinal).ToArray())

                    Dim labels As New Dictionary(Of String, Label)(StringComparer.Ordinal)
                    For Each pair In expectedCards
                        Dim lbl As Label = Field(Of Label)(form, pair.Value)
                        Assert.NotNull(lbl)
                        Assert.False(lbl.Visible)
                        labels(pair.Key) = lbl
                    Next
                    Assert.Equal(5, labels.Values.Distinct().Count())

                    For Each grp In groups
                        Dim ownerId As String = grp.Id
                        For Each pair In labels
                            Assert.Equal(String.Equals(pair.Key, ownerId, StringComparison.Ordinal), grp.Card.Contains(pair.Value))
                        Next
                    Next

                    Dim targetEnum As Type = GetType(Share_Settings_Form).GetNestedType("ExchangeResultTarget", BindingFlags.NonPublic)
                    Assert.NotNull(targetEnum)
                    Dim showResult As MethodInfo = GetType(Share_Settings_Form).GetMethod("ShowXResult", BindingFlags.Instance Or BindingFlags.NonPublic)
                    Assert.NotNull(showResult)

                    Dim targetOrder As New Dictionary(Of String, String)(StringComparer.Ordinal) From {
                        {"Server", "server"},
                        {"Accounts", "accounts"},
                        {"Devices", "devices"},
                        {"Invitations", "invitations"},
                        {"Advanced", "advanced"}
                    }
                    For Each pair In targetOrder
                        Dim enumValue As Object = [Enum].Parse(targetEnum, pair.Key)
                        Dim marker As String = "marker-" & pair.Key
                        showResult.Invoke(form, New Object() {enumValue, marker, True, False})
                        For Each lblPair In labels
                            If String.Equals(lblPair.Key, pair.Value, StringComparison.Ordinal) Then
                                Assert.True(lblPair.Value.Visible)
                                Assert.Equal(marker, lblPair.Value.Text)
                            Else
                                Assert.NotEqual(marker, lblPair.Value.Text)
                            End If
                        Next
                    Next

                    For Each pair In targetOrder
                        showResult.Invoke(form, New Object() {[Enum].Parse(targetEnum, pair.Key), "", True, True})
                        Assert.False(labels(pair.Value).Visible)
                    Next
                End Using
            End Sub)

        Dim handlerTargets As New Dictionary(Of String, Dictionary(Of String, String))(StringComparer.Ordinal) From {
            {"Forms\Share_Settings_Form.Exchange.vb", New Dictionary(Of String, String)(StringComparer.Ordinal) From {
                {"Private Async Function ApplyExchangePortAsync()", "Advanced"},
                {"Private Sub OnXCopyFingerprint()", "Advanced"},
                {"Private Async Sub OnXStart()", "Server"},
                {"Private Async Sub OnXStop()", "Server"},
                {"Private Async Function RunXElevated(", "Advanced"},
                {"Private Async Sub OnXServiceControl(", "Advanced"},
                {"Private Async Function RunXManage(", "Advanced"}
            }},
            {"Forms\Share_Settings_Form.ExchangeAdmin.vb", New Dictionary(Of String, String)(StringComparer.Ordinal) From {
                {"Private Async Function ApplyExchangeEndpointAsync()", "Advanced"},
                {"Private Async Function ApplyExchangeRangeAsync()", "Advanced"},
                {"Private Async Function RunXCertificate(", "Advanced"},
                {"Private Async Sub OnXWizard()", "Server"},
                {"Private Async Sub OnXAddAccount()", "Accounts"},
                {"Private Async Function ResetPasswordFor(", "Accounts"},
                {"Private Sub OnXShowPassword()", "Accounts"},
                {"Private Async Sub OnXRemoveAccount()", "Accounts"},
                {"Private Async Sub OnXRevokeDevice()", "Devices"},
                {"Private Async Sub OnXUnpublishResource()", "Devices"},
                {"Private Async Sub OnXStopBroadcast()", "Devices"},
                {"Private Async Sub OnXClearClipboard()", "Accounts"},
                {"Private Async Sub OnXAccountLimits()", "Accounts"},
                {"Private Async Sub OnXCreateInvitation()", "Invitations"},
                {"Private Async Sub OnXWithdrawInvitation()", "Invitations"},
                {"Private Async Sub DisableSharedInvitation()", "Invitations"},
                {"Private Async Function SetSharedInvitationAsync(", "Invitations"}
            }},
            {"Forms\Share_Settings_Form.ExchangeHost.vb", New Dictionary(Of String, String)(StringComparer.Ordinal) From {
                {"Private Async Function ApplyExchangeHostAsync()", "Advanced"}
            }},
            {"Forms\Share_Settings_Form.ExchangeRemoteAdmin.vb", New Dictionary(Of String, String)(StringComparer.Ordinal) From {
                {"Private Async Sub OnXRemoteAdminCheckChanged(", "Advanced"},
                {"Private Async Sub OnXRemoteAdminSetPassword()", "Advanced"},
                {"Private Async Function SetTypedAdminPasswordAsync()", "Advanced"},
                {"Private Async Sub OnXRemoteAdminApply()", "Advanced"}
            }}
        }

        For Each fileEntry In handlerTargets
            Dim code As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource(fileEntry.Key))
            For Each line As String In code.Split({vbLf}, StringSplitOptions.None)
                Assert.DoesNotMatch("(_lblXResult|_lblXServerResult|_lblXAccountsResult|_lblXDevicesResult|_lblXInvitationsResult)\.Text\s*=",
                                    If(fileEntry.Key.EndsWith("Exchange.vb", StringComparison.Ordinal) AndAlso line.Contains("label.Text"), "", line))
                If line.Contains("ShowXResult(") AndAlso Not line.Contains("Sub ShowXResult(") Then
                    Assert.Matches("ShowXResult\(ExchangeResultTarget\.(Server|Accounts|Devices|Invitations|Advanced),", line)
                End If
            Next

            Dim checkedCallCount As Integer = 0
            For Each methodEntry In fileEntry.Value
                Dim body As String = ExchangeTestSupport.MethodBody(code, methodEntry.Key)
                Dim calls As MatchCollection = Regex.Matches(body, "ShowXResult\(([^,]+),")
                Assert.True(calls.Count > 0, fileEntry.Key & " " & methodEntry.Key & " had no ShowXResult call")
                For Each m As Match In calls
                    Assert.Equal("ExchangeResultTarget." & methodEntry.Value, m.Groups(1).Value.Trim())
                    checkedCallCount += 1
                Next
            Next
            Dim totalCallsInFile As Integer = Regex.Matches(code, "(?<!Sub\s)ShowXResult\(").Count
            Assert.Equal(totalCallsInFile, checkedCallCount)
        Next
    End Sub

End Class
