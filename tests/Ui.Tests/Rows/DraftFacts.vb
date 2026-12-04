Option Strict On

Imports System.Security
Imports System.Threading.Tasks
Imports System.Windows.Controls
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows
Imports Ui.Tests.Fixtures
Imports Ui.Tests.Rows
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class DraftFacts

    <Fact>
    Public Sub Draft_rows_hold_pending_values_validate_reveal_apply_revert_and_wipe_secrets()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim session As New FakeSession()
                Dim port As Integer = 8080
                Dim enabledFlag As Boolean = False
                Dim atOnceVal As Boolean = False
                Dim hiddenInvalid As Integer = 10
                Dim writeCalls As Integer = 0
                Dim applyCalls As Integer = 0
                Dim afterCommitIds As New List(Of String)()
                Dim revealedIds As New List(Of String)()
                Dim capturedSecret As SecureString = Nothing
                Dim nextApplyMode As String = "ok"

                Dim draftVals As New DraftValues()
                Dim draftSet As New DraftSet("net", "Apply network",
                    Function(vals)
                        applyCalls += 1
                        capturedSecret = vals.TakeSecret("pin")
                        If nextApplyMode = "throw" Then Throw New InvalidOperationException("restart failed")
                        If nextApplyMode = "refuse" Then Return Task.FromResult(DraftResult.Refused("Port in use", "port"))
                        port = vals.Get(Of Integer)("port")
                        enabledFlag = vals.Get(Of Boolean)("flag")
                        Return Task.FromResult(DraftResult.Applied)
                    End Function) With {
                    .Values = draftVals,
                    .PendingText = Function(v) "Pending: " & v.ChangedIds.Count.ToString(),
                    .Elevated = True
                }

                Dim grp As New SettingGroup("g_net", "Network") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New BoolSetting("flag", "Enable") With {
                            .Apply = ApplyMode.Draft,
                            .DraftSet = "net",
                            .Read = Function() enabledFlag,
                            .Write = Sub(v) writeCalls += 1
                        },
                        New NumberSetting("port", "Port") With {
                            .Minimum = 1,
                            .Maximum = 65535,
                            .Apply = ApplyMode.Draft,
                            .DraftSet = "net",
                            .EnabledWhen = Function() draftVals.Get(Of Boolean)("flag"),
                            .Read = Function() port,
                            .Write = Sub(v) writeCalls += 1,
                            .Validate = Function(v) If(v < 1024, "Must be >= 1024", Nothing)
                        },
                        New NumberSetting("hidden_num", "Hidden") With {
                            .Minimum = 1,
                            .Maximum = 65535,
                            .Apply = ApplyMode.Draft,
                            .DraftSet = "net",
                            .VisibleWhen = Function() False,
                            .Read = Function() hiddenInvalid,
                            .Write = Sub(v) writeCalls += 1,
                            .Validate = Function(v) "Should not validate hidden row"
                        },
                        New SecretSetting("pin", "PIN") With {
                            .Apply = ApplyMode.Draft,
                            .DraftSet = "net",
                            .HasValue = Function() False,
                            .Write = Sub(s) writeCalls += 1
                        },
                        New BoolSetting("immediate", "Immediate") With {
                            .Apply = ApplyMode.AtOnce,
                            .Read = Function() atOnceVal,
                            .Write = Sub(v) atOnceVal = v
                        }
                    }
                }

                Dim scope As New RowScope(host, session, "net") With {
                    .AfterCommit = Sub(id) afterCommitIds.Add(id),
                    .Reveal = Sub(id) revealedIds.Add(id)
                }
                Dim ds As New DraftSession(New DraftSet() {draftSet}, scope)
                scope.Drafts = ds
                Dim stack As GroupStack = Nothing
                scope.Reevaluate = Sub() If stack IsNot Nothing Then stack.Reevaluate()
                stack = New GroupStack(New SettingGroup() {grp}, scope, Nothing)
                stack.Refresh()

                Dim flagRow = DirectCast(stack.FindRow("flag"), BoolRowModel)
                Dim portRow = DirectCast(stack.FindRow("port"), NumberRowModel)
                Dim pinRow = DirectCast(stack.FindRow("pin"), SecretRowModel)
                Dim immRow = DirectCast(stack.FindRow("immediate"), BoolRowModel)
                Dim bar = ds.BarFor("net")

                Assert.False(bar.IsShown)
                Assert.False(portRow.IsEnabled)

                ' Editing draft row calls no Write; bar appears; EnabledWhen follows draft at once
                flagRow.Checked = True
                Assert.Equal(0, writeCalls)
                Assert.True(bar.IsShown)
                Assert.Equal("Pending: 1", bar.PendingText)
                Assert.True(portRow.IsEnabled)

                ' At-once row still writes at once
                immRow.Checked = True
                Assert.True(atOnceVal)

                ' Invalid pending value refuses ApplyAsync without calling Apply and reveals row
                portRow.Edited = 80D
                portRow.CommitEdit()
                Assert.Equal("Must be >= 1024", portRow.StateText)
                Dim okInvalid As Boolean = ds.ApplyAsync("net").GetAwaiter().GetResult()
                Assert.False(okInvalid)
                Assert.Equal(0, applyCalls)
                Assert.Contains("port", revealedIds)

                ' Fix port, type secret, test Apply refusal -> marks row and keeps pending
                portRow.Edited = 9090D
                portRow.CommitEdit()
                Dim pb As New PasswordBox With {.Password = "4321"}
                pinRow.CommitSecret(pb)
                Assert.Equal(0, pb.SecurePassword.Length)
                Assert.True(pinRow.IsPending)

                nextApplyMode = "refuse"
                Dim okRefuse As Boolean = ds.ApplyAsync("net").GetAwaiter().GetResult()
                Assert.False(okRefuse)
                Assert.Equal("Port in use", portRow.StateText)
                Assert.True(bar.IsShown)
                Assert.NotNull(capturedSecret)
                Assert.Throws(Of ObjectDisposedException)(Function() capturedSecret.Length)

                ' Throwing Apply shows CommandFailed on bar
                nextApplyMode = "throw"
                Dim okThrow As Boolean = ds.ApplyAsync("net").GetAwaiter().GetResult()
                Assert.False(okThrow)
                Assert.Equal(host.Strings.CommandFailed, bar.Message)

                ' Successful Apply clears pending, invokes AfterCommit per changed id, hides bar
                Dim pb2 As New PasswordBox With {.Password = "5678"}
                pinRow.CommitSecret(pb2)
                afterCommitIds.Clear()
                nextApplyMode = "ok"
                Dim okApply As Boolean = ds.ApplyAsync("net").GetAwaiter().GetResult()
                Assert.True(okApply)
                Assert.Equal(9090, port)
                Assert.True(enabledFlag)
                Assert.Empty(draftVals.ChangedIds)
                Assert.False(bar.IsShown)
                Assert.Contains("flag", afterCommitIds)
                Assert.Contains("port", afterCommitIds)
                Assert.Contains("pin", afterCommitIds)
                Assert.Throws(Of ObjectDisposedException)(Function() capturedSecret.Length)

                ' Revert restores editor and hides bar
                portRow.Edited = 7777D
                portRow.CommitEdit()
                Assert.True(bar.IsShown)
                ds.Revert("net")
                Assert.False(bar.IsShown)
                Assert.Equal(9090D, portRow.Edited)
            End Sub)
    End Sub

End Class
