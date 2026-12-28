Option Strict On

Imports System.Runtime.InteropServices
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation.Peers
Imports System.Windows.Interop
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows
Imports Sza.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Ui.Tests.Rows
Imports Xunit

''' <summary>A button that appears after its row was read has to reach a client with no event subscription,
''' and a captionless action row is never named by its setting id (FMSWIN-1195).</summary>
<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class ActionRowAutomationFacts

    Private Const WmGetObject As Integer = &H3D
    Private Const UiaRootObjectId As Integer = -25

    <DllImport("user32.dll", EntryPoint:="SendMessageW")>
    Private Shared Function SendMessage(hwnd As IntPtr, message As Integer, wParam As IntPtr, lParam As IntPtr) As IntPtr
    End Function

    <Fact>
    Public Sub A_captionless_action_row_exposes_a_button_shown_after_it_was_read()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim showLate As Boolean = False
                Dim content As New SettingsPage With {
                    .Groups = New SettingGroup() {
                        New SettingGroup("transfer", "Settings transfer") With {
                            .InitiallyOpen = True,
                            .Rows = New SettingBase() {
                                New ActionSetting("setting.export", "") With {
                                    .Commands = New KitCommand() {
                                        New KitCommand("export", "Export..", Function(c) Task.CompletedTask),
                                        New KitCommand("late", "Late", Function(c) Task.CompletedTask) With {
                                            .Visible = Function() showLate
                                        }
                                    }
                                }
                            }
                        }
                    },
                    .Refresh = Function(token) Task.CompletedTask
                }
                Dim page As New PageNode("general", "General", "app.settings") With {
                    .Purpose = "General",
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

                    Dim root As AutomationPeer = UIElementAutomationPeer.CreatePeerForElement(window)
                    AssertButton(root, "export", "Export..")
                    Assert.Null(Find(root, "late"))
                    Assert.DoesNotContain("setting.export", Names(root))

                    showLate = True
                    body.RefreshInPlace().GetAwaiter().GetResult()
                    Settle(window)
                    AssertButton(root, "late", "Late")
                Finally
                    window.Close()
                End Try
            End Sub)
    End Sub

    Private Shared Sub AssertButton(root As AutomationPeer, id As String, caption As String)
        Dim button As AutomationPeer = Find(root, id)
        Assert.True(button IsNot Nothing, id & " is missing")
        Assert.Equal(AutomationControlType.Button, button.GetAutomationControlType())
        Assert.Equal(caption, button.GetName())
    End Sub

    Private Shared Sub Settle(window As Window)
        Sta.PumpDispatcher()
        window.UpdateLayout()
        Sta.PumpDispatcher()
    End Sub

    ' Reads the cached tree as a client does: no ResetChildrenCache, which would hide a stale cache.
    Private Shared Function Find(peer As AutomationPeer, automationId As String) As AutomationPeer
        If String.Equals(peer.GetAutomationId(), automationId, StringComparison.Ordinal) Then Return peer
        Dim children As List(Of AutomationPeer) = peer.GetChildren()
        If children Is Nothing Then Return Nothing
        For Each child As AutomationPeer In children
            Dim found As AutomationPeer = Find(child, automationId)
            If found IsNot Nothing Then Return found
        Next
        Return Nothing
    End Function

    Private Shared Function Names(peer As AutomationPeer) As List(Of String)
        Dim result As New List(Of String) From {peer.GetName()}
        Dim children As List(Of AutomationPeer) = peer.GetChildren()
        If children IsNot Nothing Then
            For Each child As AutomationPeer In children
                result.AddRange(Names(child))
            Next
        End If
        Return result
    End Function

End Class
