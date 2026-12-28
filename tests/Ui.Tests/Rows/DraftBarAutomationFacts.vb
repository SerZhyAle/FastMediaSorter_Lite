Option Strict On

Imports System.Runtime.InteropServices
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Automation.Peers
Imports System.Windows.Controls
Imports System.Windows.Input
Imports System.Windows.Interop
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows
Imports Sza.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Ui.Tests.Rows
Imports Xunit

''' <summary>The pending-changes bar is drawn collapsed and shown later; a screen reader has to reach Apply and the
''' revert button, also on a page that was read, left and opened again before the edit (FMSWIN-1103).</summary>
<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class DraftBarAutomationFacts

    Private Const WmGetObject As Integer = &H3D
    Private Const UiaRootObjectId As Integer = -25

    <DllImport("user32.dll", EntryPoint:="SendMessageW")>
    Private Shared Function SendMessage(hwnd As IntPtr, message As Integer, wParam As IntPtr, lParam As IntPtr) As IntPtr
    End Function

    <Fact>
    Public Sub The_pending_bar_exposes_its_buttons_after_it_appears()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim flag As Boolean = False
                Dim content As New SettingsPage With {
                    .Groups = New SettingGroup() {
                        New SettingGroup("net", "Network") With {
                            .InitiallyOpen = True,
                            .Rows = New SettingBase() {
                                New BoolSetting("flag", "Local network only") With {
                                    .Apply = ApplyMode.Draft,
                                    .DraftSet = "net",
                                    .Read = Function() flag,
                                    .Write = Sub(v) flag = v
                                }
                            }
                        }
                    },
                    .DraftSets = New DraftSet() {
                        New DraftSet("net", "Apply", Function(v) Task.FromResult(DraftResult.Applied))
                    },
                    .Refresh = Function(token) Task.CompletedTask
                }
                Dim page As New PageNode("network", "Network", "app.settings") With {
                    .Purpose = "Network",
                    .Content = Function() content
                }
                Dim spec As New WindowSpec("share-settings", Function() "Settings", Function() NavTree.Single(page))
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))

                Dim window As New Window With {
                    .Width = 800, .Height = 600, .Left = -4000, .Top = -4000,
                    .ShowInTaskbar = False, .ShowActivated = False
                }
                Try
                    window.Show()
                    ' No event subscription: a plain FindAll client gets no layout-driven cache invalidation.
                    SendMessage(New WindowInteropHelper(window).Handle, WmGetObject, IntPtr.Zero, New IntPtr(UiaRootObjectId))
                    Dim body As IPageBody = SettingsPageBody.Create(page, content, New FakeSession(), host)
                    window.Content = body.Root
                    Settle(window)

                    ' A client that read the page before the edit leaves every child cache filled.
                    Dim root As AutomationPeer = UIElementAutomationPeer.CreatePeerForElement(window)
                    Assert.Null(Find(root, "net.apply"))
                    Assert.Null(Find(root, "net.revert"))

                    ' Leaving the page and opening it again refreshes it, and the client reads it once more.
                    window.Content = Nothing
                    Settle(window)
                    window.Content = body.Root
                    body.RefreshInPlace().GetAwaiter().GetResult()
                    Settle(window)
                    Assert.Null(Find(root, "net.apply"))

                    Dim toggle = DirectCast(Find(root, "flag").GetPattern(PatternInterface.Toggle), Provider.IToggleProvider)
                    For round As Integer = 1 To 2
                        toggle.Toggle()
                        Settle(window)
                        For Each id As String In {"net.revert", "net.apply"}
                            Dim button As AutomationPeer = Find(root, id)
                            Assert.True(button IsNot Nothing, id & " is missing, round " & round.ToString())
                            Assert.Equal(AutomationControlType.Button, button.GetAutomationControlType())
                            Assert.True(button.IsControlElement())
                            Assert.True(button.IsKeyboardFocusable())
                            Assert.False(String.IsNullOrEmpty(button.GetName()))
                        Next

                        DirectCast(Find(root, "net.revert").GetPattern(PatternInterface.Invoke), Provider.IInvokeProvider).Invoke()
                        Settle(window)
                        Assert.Null(Find(root, "net.apply"))
                    Next
                Finally
                    window.Close()
                End Try
            End Sub)
    End Sub

    Private Shared Sub Settle(window As Window)
        Sta.PumpDispatcher()
        window.UpdateLayout()
        Sta.PumpDispatcher()
    End Sub

    ' Reads the cached tree as a client does: no ResetChildrenCache, which would hide a stale cache.
    Private Shared Function Find(peer As AutomationPeer, automationId As String) As AutomationPeer
        If String.Equals(peer.GetAutomationId(), automationId, StringComparison.Ordinal) AndAlso peer.IsControlElement() Then Return peer
        Dim children As List(Of AutomationPeer) = peer.GetChildren()
        If children Is Nothing Then Return Nothing
        For Each child As AutomationPeer In children
            Dim found As AutomationPeer = Find(child, automationId)
            If found IsNot Nothing Then Return found
        Next
        Return Nothing
    End Function

End Class
