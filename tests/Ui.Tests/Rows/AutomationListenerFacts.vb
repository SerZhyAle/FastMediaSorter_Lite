Option Strict On

Imports System.Reflection
Imports System.Runtime.InteropServices
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Automation.Peers
Imports System.Windows.Interop
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows
Imports Sza.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Ui.Tests.Rows
Imports Xunit

''' <summary>A UI Automation client that listens for events (a screen reader, a keyboard tool) makes WPF walk
''' the peer tree while a row's template is still loading. A peer cache reset inside GetChildrenCore then
''' re-entered its own peer and ended the process: "Recursive call to Automation Peer API is not valid".</summary>
<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class AutomationListenerFacts

    Private Const WmGetObject As Integer = &H3D
    Private Const UiaRootObjectId As Integer = -25

    <DllImport("user32.dll", EntryPoint:="SendMessageW")>
    Private Shared Function SendMessage(hwnd As IntPtr, message As Integer, wParam As IntPtr, lParam As IntPtr) As IntPtr
    End Function

    <Fact>
    Public Sub A_choice_row_loads_while_an_automation_client_is_listening()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim showLate As Boolean = False
                Dim late As ChoiceSetting = Choice("late")
                late.VisibleWhen = Function() showLate
                Dim content As New SettingsPage With {
                    .Groups = New SettingGroup() {
                        New SettingGroup("appearance", "Appearance") With {
                            .InitiallyOpen = True,
                            .Rows = New SettingBase() {Choice("theme"), Choice("language"), Choice("scale")}
                        },
                        New SettingGroup("startup", "Startup") With {
                            .InitiallyOpen = True,
                            .Rows = New SettingBase() {Choice("open"), Choice("tray"), late}
                        }
                    },
                    .Refresh = Function(token) Task.CompletedTask
                }
                Dim page As New PageNode("startup", "Startup", "app.settings") With {
                    .Purpose = "Startup",
                    .Content = Function() content
                }
                Dim spec As New WindowSpec("share-settings", Function() "Settings", Function() NavTree.Single(page))
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))

                Dim window As New Window With {
                    .Width = 800, .Height = 600, .Left = -4000, .Top = -4000,
                    .ShowInTaskbar = False, .ShowActivated = False
                }
                Dim events As Integer() = {
                    AutomationElementIdentifiers.StructureChangedEvent.Id,
                    AutomationElementIdentifiers.AutomationPropertyChangedEvent.Id,
                    AutomationElementIdentifiers.AutomationFocusChangedEvent.Id,
                    SelectionPatternIdentifiers.InvalidatedEvent.Id,
                    SelectionItemPatternIdentifiers.ElementSelectedEvent.Id,
                    SelectionItemPatternIdentifiers.ElementAddedToSelectionEvent.Id,
                    SelectionItemPatternIdentifiers.ElementRemovedFromSelectionEvent.Id}
                Try
                    window.Show()
                    ' What a client's first request does: it ties the window's root peer to the window handle.
                    SendMessage(New WindowInteropHelper(window).Handle, WmGetObject, IntPtr.Zero, New IntPtr(UiaRootObjectId))
                    SetListening(events, True)
                    Dim root As AutomationPeer = UIElementAutomationPeer.CreatePeerForElement(window)
                    Walk(root)
                    Dim body As IPageBody = SettingsPageBody.Create(page, content, New FakeSession(), host)
                    window.Content = body.Root
                    window.UpdateLayout()
                    Sta.PumpDispatcher()
                    Walk(root)
                    ' A row that appears later goes through GroupBlock's own peer reset.
                    For Each visible As Boolean In {True, False, True}
                        showLate = visible
                        body.RefreshInPlace().GetAwaiter().GetResult()
                        Sta.PumpDispatcher()
                        window.UpdateLayout()
                        Sta.PumpDispatcher()
                        Walk(root)
                        Assert.Equal(visible, Exposes(root, "late"))
                    Next
                Finally
                    SetListening(events, False)
                    window.Close()
                End Try
            End Sub)
    End Sub

    Private Shared Function Choice(id As String) As ChoiceSetting
        Return New ChoiceSetting(id, id) With {
            .Choices = Function() New ChoiceItem() {New ChoiceItem("a", "First"), New ChoiceItem("b", "Second")},
            .Read = Function() "b",
            .Write = Sub(v)
                     End Sub
        }
    End Function

    Private Shared Function Exposes(peer As AutomationPeer, automationId As String) As Boolean
        If String.Equals(peer.GetAutomationId(), automationId, StringComparison.Ordinal) Then Return True
        Dim children As List(Of AutomationPeer) = peer.GetChildren()
        Return children IsNot Nothing AndAlso children.Any(Function(child) Exposes(child, automationId))
    End Function

    Private Shared Sub Walk(peer As AutomationPeer)
        peer.ResetChildrenCache()
        Dim children As List(Of AutomationPeer) = peer.GetChildren()
        If children Is Nothing Then Return
        For Each child As AutomationPeer In children
            Walk(child)
        Next
    End Sub

    ' WPF registers a listener only when a real client subscribes; the table it keeps is internal.
    Private Shared Sub SetListening(eventIds As Integer(), listening As Boolean)
        Dim map As Type = GetType(UIElement).Assembly.GetType("MS.Internal.Automation.EventMap", throwOnError:=True)
        Dim method As MethodInfo = map.GetMethod(If(listening, "AddEvent", "RemoveEvent"), BindingFlags.Static Or BindingFlags.NonPublic)
        For Each id As Integer In eventIds
            method.Invoke(Nothing, New Object() {id})
        Next
    End Sub

End Class
