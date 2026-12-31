Option Strict On

Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Automation.Peers
Imports System.Windows.Automation.Provider
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class HandOverFacts

    <Fact>
    Public Sub HandOver_is_readonly_hides_secret_peer_masks_when_requested_and_handles_expiry_and_copy()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim prevMask = HandOverView.MaskSecrets
                Dim prevWriter = KitClipboard.Writer
                Try
                    KitClipboard.Writer = Function(data) True   ' never the owner's clipboard
                    ' Normal secret mode: read-only, peer exposes empty value, Copy stays open
                    HandOverView.MaskSecrets = False
                    Dim dlg = KitDialogs.Build(DialogFixtures.Invitation(), host)
                    dlg.Left = -20000
                    dlg.Top = -20000
                    dlg.ShowActivated = False
                    dlg.Show()
                    Try
                        ListTestHost.Pump(dlg.Dispatcher)
                        Dim view = Assert.IsType(Of HandOverView)(dlg.View)
                        Assert.True(view.ValueBox.IsReadOnly)
                        Assert.Contains("9A4F", view.ValueBox.Text)

                        Dim peer = UIElementAutomationPeer.CreatePeerForElement(view.ValueBox)
                        Dim vp = TryCast(peer?.GetPattern(PatternInterface.Value), IValueProvider)
                        Assert.NotNull(vp)
                        Assert.Equal("", vp.Value)

                        Dim copyRes = dlg.PressAnswerForTestAsync("copy")
                        ListTestHost.WaitFor(copyRes, dlg.Dispatcher)
                        Assert.Null(copyRes.Result)
                        Assert.True(dlg.IsLoaded)
                    Finally
                        If dlg.IsLoaded Then dlg.Close()
                    End Try

                    ' MaskSecrets hides the real value
                    HandOverView.MaskSecrets = True
                    Dim maskedDlg = KitDialogs.Build(DialogFixtures.Invitation(), host)
                    Dim maskedView = Assert.IsType(Of HandOverView)(maskedDlg.View)
                    Assert.DoesNotContain("9A4F", maskedView.ValueBox.Text)

                    ' Expired value clears text and disables Copy and Save
                    HandOverView.MaskSecrets = False
                    Dim expiredDlg = KitDialogs.Build(DialogFixtures.Invitation(DateTime.Now.AddSeconds(-5)), host)
                    expiredDlg.Left = -20000
                    expiredDlg.Top = -20000
                    expiredDlg.ShowActivated = False
                    expiredDlg.Show()
                    Try
                        ListTestHost.Pump(expiredDlg.Dispatcher)
                        Dim expiredView = Assert.IsType(Of HandOverView)(expiredDlg.View)
                        Assert.True(expiredView.IsExpired)
                        Assert.Equal("", expiredView.ValueBox.Text)
                        Assert.False(expiredDlg.Bar.ButtonFor("copy").IsEnabled)
                        Assert.False(expiredDlg.Bar.ButtonFor("save").IsEnabled)
                    Finally
                        If expiredDlg.IsLoaded Then expiredDlg.Close()
                    End Try
                Finally
                    HandOverView.MaskSecrets = prevMask
                    KitClipboard.Writer = prevWriter
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub RemainingUntil_compares_utc_targets_against_utc_clock_and_local_against_local()
        Dim nowUtc As New DateTime(2026, 12, 29, 10, 0, 0, DateTimeKind.Utc)
        Dim targetUtc As DateTime = nowUtc.AddMinutes(10)

        ' Ahead of UTC (+3h and +5:30)
        Dim ahead3 As DateTime = DateTime.SpecifyKind(nowUtc.AddHours(3), DateTimeKind.Local)
        Assert.Equal(TimeSpan.FromMinutes(10), HandOverView.RemainingUntil(targetUtc, nowUtc, ahead3))
        Assert.Equal(TimeSpan.FromMinutes(10), HandOverView.RemainingUntil(ahead3.AddMinutes(10), nowUtc, ahead3))
        Assert.Equal(TimeSpan.FromMinutes(10), HandOverView.RemainingUntil(DateTime.SpecifyKind(ahead3.AddMinutes(10), DateTimeKind.Unspecified), nowUtc, ahead3))

        Dim ahead530 As DateTime = DateTime.SpecifyKind(nowUtc.AddHours(5).AddMinutes(30), DateTimeKind.Local)
        Assert.Equal(TimeSpan.FromMinutes(10), HandOverView.RemainingUntil(targetUtc, nowUtc, ahead530))
        Assert.Equal(TimeSpan.FromMinutes(10), HandOverView.RemainingUntil(ahead530.AddMinutes(10), nowUtc, ahead530))

        ' Behind UTC (-5h and -8h)
        Dim behind5 As DateTime = DateTime.SpecifyKind(nowUtc.AddHours(-5), DateTimeKind.Local)
        Assert.Equal(TimeSpan.FromMinutes(10), HandOverView.RemainingUntil(targetUtc, nowUtc, behind5))
        Assert.Equal(TimeSpan.FromMinutes(10), HandOverView.RemainingUntil(behind5.AddMinutes(10), nowUtc, behind5))
        Assert.Equal(TimeSpan.FromMinutes(10), HandOverView.RemainingUntil(DateTime.SpecifyKind(behind5.AddMinutes(10), DateTimeKind.Unspecified), nowUtc, behind5))

        Dim behind8 As DateTime = DateTime.SpecifyKind(nowUtc.AddHours(-8), DateTimeKind.Local)
        Assert.Equal(TimeSpan.FromMinutes(10), HandOverView.RemainingUntil(targetUtc, nowUtc, behind8))
        Assert.Equal(TimeSpan.FromMinutes(10), HandOverView.RemainingUntil(behind8.AddMinutes(10), nowUtc, behind8))
    End Sub

    <Fact>
    Public Sub HandOver_expired_shows_message_and_refreshes_in_place()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim prevMask = HandOverView.MaskSecrets
                Dim prevClock = HandOverView.ClockProvider
                Dim prevQr = HandOverView.QrProvider
                Dim nowUtc As New DateTime(2026, 12, 29, 10, 0, 0, DateTimeKind.Utc)
                Dim nowLocal As DateTime = DateTime.SpecifyKind(nowUtc.AddHours(3), DateTimeKind.Local)
                Dim currentValue As String = "old-secret"
                Dim currentExpiry As DateTime = nowUtc.AddMinutes(-1)
                Dim attempt As Integer = 0
                Try
                    HandOverView.MaskSecrets = False
                    HandOverView.ClockProvider = Function() (Utc:=nowUtc, Local:=nowLocal)
                    HandOverView.QrProvider = Function(text As String, side As Integer) As ImageSource
                                                  Dim pixels As Byte() = {0, 255, 255, 0}
                                                  Dim bmp = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Gray8, Nothing, pixels, 2)
                                                  bmp.Freeze()
                                                  Return bmp
                                              End Function

                    Dim spec As New HandOverDialog("fixture-handover-refresh", "Invite", "Scan this.", Function() currentValue) With {
                        .IsSecret = True,
                        .ShowQr = True,
                        .SaveFileName = "invite.txt",
                        .ExpiresAt = Function() currentExpiry,
                        .ExpiredText = "Expired custom notice.",
                        .RefreshCaption = "New code",
                        .RefreshOnExpired = Async Function(ct As CancellationToken) As Task(Of String)
                                                attempt += 1
                                                Await Task.Yield()
                                                If attempt = 1 Then Return "Server unreachable."
                                                currentValue = "fresh-secret"
                                                currentExpiry = nowUtc.AddMinutes(10)
                                                Return Nothing
                                            End Function}

                    Dim dlg = KitDialogs.Build(spec, host)
                    dlg.Left = -20000
                    dlg.Top = -20000
                    dlg.ShowActivated = False
                    dlg.Show()
                    Try
                        ListTestHost.Pump(dlg.Dispatcher)
                        Dim view = Assert.IsType(Of HandOverView)(dlg.View)
                        Assert.True(view.IsExpired)
                        Assert.Equal("Expired custom notice.", view.ExpiredNoteText)
                        Assert.Equal("", view.ExpiryText)
                        Assert.Equal("", view.ValueBox.Text)
                        Assert.False(view.QrHostVisible)
                        Assert.False(dlg.Bar.ButtonFor("copy").IsEnabled)
                        Assert.False(dlg.Bar.ButtonFor("save").IsEnabled)
                        Dim refreshBtn = dlg.Bar.ButtonFor("refresh")
                        Assert.NotNull(refreshBtn)
                        Assert.True(refreshBtn.IsEnabled)
                        Assert.Same(refreshBtn, dlg.Bar.DefaultButton)

                        ' First refresh fails: stays expired and reports the failure line.
                        Dim failPress = dlg.PressAnswerForTestAsync("refresh")
                        ListTestHost.WaitFor(failPress, dlg.Dispatcher)
                        Assert.Null(failPress.Result)
                        Assert.True(view.IsExpired)
                        Assert.Equal("Server unreachable.", dlg.LineText)
                        Assert.True(dlg.Bar.ButtonFor("refresh").IsEnabled)

                        ' Second refresh succeeds: restores value, QR, countdown, and removes refresh button.
                        Dim okPress = dlg.PressAnswerForTestAsync("refresh")
                        ListTestHost.WaitFor(okPress, dlg.Dispatcher)
                        Assert.Null(okPress.Result)
                        Assert.False(view.IsExpired)
                        Assert.Equal("", dlg.LineText)
                        Assert.Equal("", view.ExpiredNoteText)
                        Assert.Contains("10:00", view.ExpiryText)
                        Assert.Equal("fresh-secret", view.ValueBox.Text)
                        Assert.True(view.QrHostVisible)
                        Assert.True(dlg.Bar.ButtonFor("copy").IsEnabled)
                        Assert.True(dlg.Bar.ButtonFor("save").IsEnabled)
                        Assert.Null(dlg.Bar.ButtonFor("refresh"))
                    Finally
                        If dlg.IsLoaded Then dlg.Close()
                    End Try
                Finally
                    HandOverView.MaskSecrets = prevMask
                    HandOverView.ClockProvider = prevClock
                    HandOverView.QrProvider = prevQr
                End Try
            End Sub)
    End Sub

End Class
