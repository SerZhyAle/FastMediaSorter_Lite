Option Strict On

Imports System.Windows.Automation.Peers
Imports System.Windows.Automation.Provider
Imports Sza.UiKit.Dialogs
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

End Class
