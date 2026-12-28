Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Threading
Imports Sza.UiKit.Model

''' <summary>
''' Unified "My devices" page in Share Manager (REMOTE-CONTROL 0.29 rules 32, 35; WINDOW.md 0.29 sections 3 and 4a).
''' Exposes linked circle members with Open files / Control / Remove, single-act Add device link screen,
''' entry to What is open to my devices (offered-screen), T5 recent requests log, quiet upgrade offer,
''' mixed-account and server update notices, and the collapsed local-only access-mode switch.
''' </summary>
Friend NotInheritable Class MyDevicesPage

    Friend Const PageId As String = ExternalControlElementIds.MyDevices

    Private Sub New()
    End Sub

    Private Shared Function W(key As String) As String
        Return ExternalControlWords.Text(key)
    End Function

    Friend Shared Function Node(ctx As ManagerPageContext) As PageNode
        Return New PageNode(PageId, W(ExternalControlKeys.MyDevices), "content.devices") With {
            .IdentityInk = "settingsNavRecipients",
            .Purpose = W(ExternalControlKeys.LinkOptInNote),
            .Part = "exchange-account",
            .HelpId = "exchange-account",
            .Keywords = New String() {
                W(ExternalControlKeys.MyDevices),
                W(ExternalControlKeys.LinkScreen),
                W(ExternalControlKeys.AccessMode)},
            .Availability = Function() If(ctx.ExchangeGateOpen, Availability.Ready, Availability.Absent),
            .Content = Function() Build(ctx)}
    End Function

    Private Shared Function Build(ctx As ManagerPageContext) As SettingsPage
        Dim addCmd As New KitCommand(ExternalControlElementIds.MyDevicesAdd, W(ExternalControlKeys.MyDevicesAdd),
            Function(c) ctx.OpenLinkScreenAsync(c.Session)) With {
            .Rank = CommandRank.Primary,
            .Glyph = "action.add"}

        Dim offeredCmd As New KitCommand(ExternalControlElementIds.OfferedScreen, W(ExternalControlKeys.OfferedScreen),
            Function(c)
                ctx.OpenOfferedFolders(c.Session)
                Return Task.CompletedTask
            End Function) With {
            .Glyph = "content.folder"}

        Dim logCmd As New KitCommand(ExternalControlElementIds.MyDevicesLog, W(ExternalControlKeys.MyDevicesLog),
            Function(c) c.Session.ShowAsync(ExternalControlPage.LogDialog(ctx.ExternalControlPorts()))) With {
            .Glyph = "nav.forward"}

        Dim myDevicesGroup As New SettingGroup(ExternalControlElementIds.MyDevices, W(ExternalControlKeys.MyDevices)) With {
            .InitiallyOpen = True,
            .Flow = GroupFlow.OneColumn,
            .ShowRowCount = False,
            .Commands = New KitCommand() {addCmd, offeredCmd, logCmd},
            .DynamicRows = Function() BuildDeviceRows(ctx)}

        Dim modeStore As IExchangeAccessModeStore = ctx.AccessMode()
        Dim modeChoice As New ChoiceSetting(ExternalControlElementIds.AccessMode, W(ExternalControlKeys.AccessMode)) With {
            .Key = ExchangeAccessModeNames.ShareManager,
            .Style = ChoiceStyle.Radio,
            .Choices = Function() New ChoiceItem() {
                New ChoiceItem(RemoteControlAccessModes.Token(RemoteControlAccessMode.Personal),
                               W(ExternalControlKeys.AccessModePersonal)) With {
                    .AutomationId = ExternalControlElementIds.AccessModePersonal},
                New ChoiceItem(RemoteControlAccessModes.Token(RemoteControlAccessMode.Strict),
                               W(ExternalControlKeys.AccessModeStrict)) With {
                    .AutomationId = ExternalControlElementIds.AccessModeStrict}},
            .Read = Function() RemoteControlAccessModes.Token(modeStore.Mode),
            .Write = Sub(v)
                         Dim parsed As RemoteControlAccessMode = RemoteControlAccessMode.Strict
                         If RemoteControlAccessModes.TryParse(v, parsed) Then
                             Dim reg As ExchangeRegistryAccessModeStore = TryCast(modeStore, ExchangeRegistryAccessModeStore)
                             If reg IsNot Nothing Then reg.SetLocally(parsed)
                             If Not ctx.IsFixture Then ServerFeatures.Refresh()
                         End If
                     End Sub,
            .DefaultValue = Function() RemoteControlAccessModes.Token(RemoteControlAccessMode.Strict)}

        Dim accessModeGroup As New SettingGroup("access-mode-advanced", W(ExternalControlKeys.AccessMode)) With {
            .InitiallyOpen = False,
            .Flow = GroupFlow.OneColumn,
            .Rows = New SettingBase() {modeChoice},
            .DynamicRows = Function() New SettingBase() {
                New InfoSetting(ExternalControlElementIds.AccessModeNote, String.Empty) With {
                    .Value = Function() W(ExternalControlKeys.AccessModeNote)}}}

        Return New SettingsPage With {
            .Subscribe = Function(changed) SubscribeAll(ctx, changed),
            .Groups = New SettingGroup() {myDevicesGroup, accessModeGroup}}
    End Function

    Private Shared Function BuildDeviceRows(ctx As ManagerPageContext) As SettingBase()
        Dim snap As ManagerMyDevicesSnapshot = If(ctx.MyDevicesSnapshot(), ManagerMyDevicesSnapshot.Empty)
        Dim rows As New List(Of SettingBase)()

        If snap.ShowUpgradeOffer Then
            rows.Add(New ActionSetting(ExternalControlElementIds.MyDevicesUpgradeOffer,
                                       W(ExternalControlKeys.MyDevicesUpgradeOffer)) With {
                .Commands = New KitCommand() {
                    New KitCommand(ExternalControlElementIds.MyDevicesUpgradeOffer & ".action",
                                   W(ExternalControlKeys.MyDevicesAdd),
                                   Function(c) ctx.OpenLinkScreenAsync(c.Session)) With {
                        .Glyph = "action.add"}}})
        End If

        If snap.ServerNeedsUpdate Then
            rows.Add(New InfoSetting(ExternalControlElementIds.MyDevicesServerUpdate, String.Empty) With {
                .Value = Function() W(ExternalControlKeys.MyDevicesServerUpdate),
                .Tone = Function() Tone.Warning})
        End If

        If snap.LinkedMembers.Count = 0 Then
            rows.Add(New InfoSetting(ExternalControlElementIds.MyDevicesEmpty, String.Empty) With {
                .Value = Function() W(ExternalControlKeys.MyDevicesEmpty)})
        Else
            For i As Integer = 0 To snap.LinkedMembers.Count - 1
                Dim idx As Integer = i + 1
                Dim member As ManagerMyDeviceItem = snap.LinkedMembers(i)
                Dim cmds As New List(Of KitCommand)()
                If member.HasOfferedStorage Then
                    Dim openMember As ManagerMyDeviceItem = member
                    cmds.Add(New KitCommand(ExternalControlElementIds.MyDeviceOpenFiles(idx),
                                            W(ExternalControlKeys.MyDevicesOpenFiles),
                                            Function(c) ctx.OpenPeerFilesAsync(openMember, c.Session)) With {
                        .Glyph = "content.folder"})
                End If
                Dim controlDeviceId As String = member.DeviceId
                cmds.Add(New KitCommand(ExternalControlElementIds.MyDeviceControl(idx),
                                        W(ExternalControlKeys.MyDevicesControl),
                                        Function(c)
                                            ctx.OpenPeerControl(controlDeviceId)
                                            Return Task.CompletedTask
                                        End Function) With {
                    .Glyph = "action.adjust"})
                Dim removeDeviceId As String = member.DeviceId
                cmds.Add(New KitCommand(ExternalControlElementIds.MyDeviceRemove(idx),
                                        W(ExternalControlKeys.MyDevicesRemove),
                                        Function(c) ctx.RemoveCircleMemberAsync(removeDeviceId, c.Session)) With {
                    .Rank = CommandRank.Destructive,
                    .Glyph = "action.delete"})

                rows.Add(New ActionSetting(ExternalControlElementIds.MyDevice(idx), member.DisplayLabel()) With {
                    .Description = member.PresenceText(),
                    .Commands = cmds.ToArray()})
            Next
        End If

        Dim updateIdx As Integer = 0
        For Each peer As ManagerMyDeviceItem In snap.UnlinkedPeers
            If peer.Status <> ExchangeKitMyDeviceStatus.UpdateNeeded Then Continue For
            updateIdx += 1
            Dim rowId As String = If(updateIdx = 1,
                                     ExternalControlElementIds.MyDevicesUpdateDevice,
                                     ExternalControlElementIds.MyDevicesUpdateDevice & "." & updateIdx.ToString(CultureInfo.InvariantCulture))
            rows.Add(New InfoSetting(rowId, peer.DisplayLabel()) With {
                .Value = Function() W(ExternalControlKeys.MyDevicesUpdateDevice),
                .Tone = Function() Tone.Warning})
        Next

        Return rows.ToArray()
    End Function

    Private Shared Function SubscribeAll(ctx As ManagerPageContext, changed As Action) As IDisposable
        If changed Is Nothing Then Return Nothing
        Dim disp As Dispatcher = Dispatcher.CurrentDispatcher
        Dim post As Action = Sub()
                                 Try
                                     disp.BeginInvoke(changed)
                                 Catch
                                 End Try
                             End Sub
        Dim accSub As IDisposable = ctx.SubscribeAccount(post)
        Dim circleSub As IDisposable = ctx.SubscribeCircle(post)
        Dim modeSub As IDisposable = ctx.SubscribeAccessMode(post)
        Return New CombinedSub(accSub, circleSub, modeSub)
    End Function

    Private NotInheritable Class CombinedSub
        Implements IDisposable

        Private _items As IDisposable()

        Friend Sub New(ParamArray items As IDisposable())
            _items = items
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            Dim list As IDisposable() = Interlocked.Exchange(_items, Nothing)
            If list Is Nothing Then Return
            For Each d As IDisposable In list
                Try
                    d?.Dispose()
                Catch
                End Try
            Next
        End Sub
    End Class

End Class
