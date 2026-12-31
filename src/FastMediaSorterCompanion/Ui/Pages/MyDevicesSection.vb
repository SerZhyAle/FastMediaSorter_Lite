Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>
''' "My devices" of the Share Manager (REMOTE-CONTROL 0.35; WINDOW.md 0.35 section 4a): the top section of the
''' External control window, open when first shown and usable with no account, with the folded list of records that
''' are not linked. The exchange connection page holds the one action that opens it and the advanced access mode.
''' </summary>
Friend NotInheritable Class MyDevicesSection

    Friend Const PreLinkDrivesOfferRowId As String = "my-devices.pre-link-drives-offer"
    Friend Const PreLinkDrivesOfferOpenCommandId As String = "my-devices-pre-link-drives-open"
    Friend Const PreLinkDrivesOfferKeepCommandId As String = "my-devices-pre-link-drives-keep"

    Private Sub New()
    End Sub

    ''' <summary>FMSWIN-1493: one-time inline offer for a computer whose offered list originated from pre-link folders
    ''' with no open drives yet. Returns Nothing when the offer does not apply.</summary>
    Friend Shared Function BuildPreLinkDrivesOfferRow(ctx As ManagerPageContext,
                                                      Optional rowId As String = PreLinkDrivesOfferRowId) As SettingBase
        If ctx Is Nothing OrElse ctx.OfferedFolders Is Nothing Then Return Nothing
        Dim model As PersonalOfferedManager = ctx.OfferedFolders
        Dim folderCount As Integer = model.PreLinkDrivesOfferFolderCount()
        If folderCount <= 0 Then Return Nothing
        Dim needsFirewallNote As Boolean = ctx IsNot Nothing AndAlso Not ctx.IsFixture AndAlso
            Not ServerFeatures.HasFirewallPreparedMarker() AndAlso Not ServerFeatures.IsStrictEnabled()
        Return New ActionSetting(rowId, ExternalControlWords.PreLinkDrivesOfferPrompt(folderCount)) With {
            .Description = If(needsFirewallNote,
                              Localization.T("Windows может спросить, разрешить ли программе fms-share-worker доступ к сети - нажмите «Разрешить», чтобы другие ваши устройства могли подключаться напрямую."),
                              Nothing),
            .Commands = New KitCommand() {
                New KitCommand(PreLinkDrivesOfferOpenCommandId,
                               ExternalControlWords.PreLinkDrivesOfferOpenButton(),
                               Async Function(c)
                                   Dim res As PersonalOfferedEditResult = Await model.AcceptPreLinkDrivesOfferAsync()
                                   If Not res.Ok AndAlso res.ErrorText.Length > 0 Then c.Session?.Notify(res.ErrorText, Tone.Warning)
                                   If c.Session IsNot Nothing Then Await c.Session.RefreshAsync()
                               End Function) With {
                    .Rank = CommandRank.Primary,
                    .Glyph = "action.add"},
                New KitCommand(PreLinkDrivesOfferKeepCommandId,
                               ExternalControlWords.PreLinkDrivesOfferKeepButton(),
                               Async Function(c)
                                   Dim res As PersonalOfferedEditResult = Await model.DismissPreLinkDrivesOfferAsync()
                                   If Not res.Ok AndAlso res.ErrorText.Length > 0 Then c.Session?.Notify(res.ErrorText, Tone.Warning)
                                   If c.Session IsNot Nothing Then Await c.Session.RefreshAsync()
                               End Function) With {
                    .Glyph = "action.cancel"}}}
    End Function

    Private Shared Function W(key As String) As String
        Return ExternalControlWords.Text(key)
    End Function

    ''' <summary>The section of linked devices, grouped by computer.</summary>
    Friend Shared Function DevicesGroup(ctx As ManagerPageContext) As SettingGroup
        Dim addCmd As New KitCommand(ExternalControlElementIds.MyDevicesAdd, W(ExternalControlKeys.MyDevicesAdd),
            Function(c) ctx.OpenLinkScreenAsync(c.Session)) With {
            .Rank = CommandRank.Primary,
            .Glyph = "action.add",
            .Visible = Function() Not SnapshotOf(ctx).IsFallenOut}

        Dim offeredCmd As New KitCommand(ExternalControlElementIds.OfferedScreen, W(ExternalControlKeys.OfferedScreen),
            Function(c)
                ctx.OpenOfferedFolders(c.Session)
                Return Task.CompletedTask
            End Function) With {
            .Glyph = "content.folder"}

        Dim logCmd As New KitCommand(ExternalControlElementIds.MyDevicesLog, W(ExternalControlKeys.MyDevicesLog),
            Function(c) c.Session.ShowAsync(ExternalControlPage.LogDialog(ctx.ExternalControlPorts()))) With {
            .Glyph = "nav.forward"}

        Return New SettingGroup(ExternalControlElementIds.MyDevices, W(ExternalControlKeys.MyDevices)) With {
            .InitiallyOpen = True,
            .Flow = GroupFlow.OneColumn,
            .ShowRowCount = False,
            .Commands = New KitCommand() {addCmd, offeredCmd, logCmd},
            .DynamicRows = Function() LinkedRows(ctx)}
    End Function

    Private Shared Function LongUnseenPeers(ctx As ManagerPageContext) As IReadOnlyList(Of ManagerMyDeviceItem)
        Dim list As MyDevicesList(Of ManagerMyDeviceItem) = ListOf(ctx, SnapshotOf(ctx))
        Return MyDevicesListModel.LongUnseenOf(list.NotLinked, Function(p) p.IsOnline, Function(p) p.LastSeen, DateTimeOffset.UtcNow)
    End Function

    ''' <summary>The records without verified circle membership: folded when first shown, absent when empty.</summary>
    Friend Shared Function NotLinkedGroup(ctx As ManagerPageContext) As SettingGroup
        Dim cleanOldCmd As New KitCommand(ExternalControlElementIds.MyDevicesCleanOld,
                                          W(ExternalControlKeys.MyDevicesCleanOld),
                                          Function(c)
                                              Dim ids As String() = LongUnseenPeers(ctx).Select(Function(p) p.DeviceId).ToArray()
                                              If ids.Length = 0 Then Return Task.CompletedTask
                                              Return ctx.CleanLongOfflineUnlinkedAsync(ids, c.Session)
                                          End Function) With {
            .Rank = CommandRank.Destructive,
            .Glyph = "action.delete",
            .Visible = Function() LongUnseenPeers(ctx).Count > 0,
            .Confirm = Function(c) ExternalControlDialogs.CleanOldUnlinkedQuestion(
                LongUnseenPeers(ctx).Select(Function(p) ExternalControlDialogs.CleanOldItemLine(p.DisplayLabel(), p.PresenceText())).ToArray())}

        Return New SettingGroup(ExternalControlElementIds.MyDevicesUnlinked, W(ExternalControlKeys.MyDevicesUnlinked)) With {
            .InitiallyOpen = False,
            .Flow = GroupFlow.OneColumn,
            .HideWhenEmpty = True,
            .Commands = New KitCommand() {cleanOldCmd},
            .DynamicRows = Function() NotLinkedRows(ctx)}
    End Function

    ''' <summary>Older offline duplicate rows sharing the same computer and program name as a visible row.</summary>
    Friend Shared Function OlderDuplicatesGroup(ctx As ManagerPageContext) As SettingGroup
        Return New SettingGroup(ExternalControlElementIds.MyDevicesDuplicates, W(ExternalControlKeys.MyDevicesDuplicates)) With {
            .InitiallyOpen = False,
            .Flow = GroupFlow.OneColumn,
            .HideWhenEmpty = True,
            .DynamicRows = Function() OlderDuplicateRows(ctx)}
    End Function

    Private Shared Function OlderDuplicateRows(ctx As ManagerPageContext) As SettingBase()
        Dim list As MyDevicesList(Of ManagerMyDeviceItem) = ListOf(ctx, SnapshotOf(ctx))
        Dim rows As New List(Of SettingBase)()
        For n As Integer = 0 To list.FoldedDuplicates.Count - 1
            Dim member As ManagerMyDeviceItem = list.FoldedDuplicates(n)
            Dim controlDeviceId As String = member.DeviceId
            Dim removeDeviceId As String = member.DeviceId
            Dim removeName As String = ExternalControlDialogs.DeviceNameForRemove(member.DeviceName, member.DisplayLabel())
            Dim cmds As KitCommand() = {
                New KitCommand(Numbered(ExternalControlElementIds.MyDevicesDuplicates & ".control", n + 1),
                               W(ExternalControlKeys.MyDevicesControl),
                               Function(c)
                                   ctx.OpenPeerControl(controlDeviceId)
                                   Return Task.CompletedTask
                               End Function) With {
                    .Glyph = "action.adjust"},
                New KitCommand(Numbered(ExternalControlElementIds.MyDevicesDuplicates & ".remove", n + 1),
                               W(ExternalControlKeys.MyDevicesRemove),
                               Function(c) ctx.RemoveCircleMemberAsync(removeDeviceId, c.Session, removeName)) With {
                    .Rank = CommandRank.Destructive,
                    .Glyph = "action.delete",
                    .Confirm = Function(c) ExternalControlDialogs.RemoveMyDeviceQuestion(removeName)}}
            rows.Add(New ActionSetting(Numbered(ExternalControlElementIds.MyDevicesDuplicates & ".row", n + 1), member.DisplayLabel()) With {
                .Description = member.PresenceText(),
                .Commands = cmds})
        Next
        Return rows.ToArray()
    End Function

    ''' <summary>The name of this computer in the account, or the Windows name before the account knows one.</summary>
    Friend Shared Function OwnName(ctx As ManagerPageContext) As String
        Dim own As String = ctx.AccountStatus()?.DeviceName
        Return If(String.IsNullOrWhiteSpace(own), Environment.MachineName, own)
    End Function

    ''' <summary>FMSWIN-1489: the other linked computers, for the window after a successful link.</summary>
    Friend Shared Function OtherComputers(ctx As ManagerPageContext) As IReadOnlyList(Of LinkedComputer(Of ManagerMyDeviceItem))
        Return LinkScreenDialogs.OtherComputers(ListOf(ctx, SnapshotOf(ctx)),
            Function(m As ManagerMyDeviceItem) m.DisplayLabel(),
            Function(m As ManagerMyDeviceItem) m.PresenceText(),
            Function(m As ManagerMyDeviceItem) m.IsOnline,
            Function(m As ManagerMyDeviceItem) m.HasOfferedStorage,
            foldersOnlyCount:=Function(m As ManagerMyDeviceItem) m.FoldersOnlyCount,
            hasOpenDrive:=Function(m As ManagerMyDeviceItem) m.OfferedDriveCount > 0,
            offeredDriveCount:=Function(m As ManagerMyDeviceItem) m.OfferedDriveCount,
            offeredFolderCount:=Function(m As ManagerMyDeviceItem) m.OfferedFolderCount,
            isPendingOffline:=Function(m As ManagerMyDeviceItem) m.Status = ExchangeKitMyDeviceStatus.PendingSecretUpdate AndAlso Not m.IsOnline)
    End Function

    Private Shared Function ListOf(ctx As ManagerPageContext, snap As ManagerMyDevicesSnapshot) As MyDevicesList(Of ManagerMyDeviceItem)
        Dim items As New List(Of ManagerMyDeviceItem)(snap.LinkedMembers)
        items.AddRange(snap.UnlinkedPeers)
        Return MyDevicesListModel.Build(Of ManagerMyDeviceItem)(
            items,
            Function(i) i.DeviceId,
            Function(i) i.DeviceName,
            Function(i) ExternalControlWords.ProgramDisplayName(i.Product),
            Function(i) i.Status = ExchangeKitMyDeviceStatus.LinkedMember OrElse i.Status = ExchangeKitMyDeviceStatus.PendingSecretUpdate,
            OwnName(ctx),
            Function(i) i.IsOnline,
            Function(i) i.LastSeen)
    End Function

    Private Shared Function SnapshotOf(ctx As ManagerPageContext) As ManagerMyDevicesSnapshot
        Return If(ctx.MyDevicesSnapshot(), ManagerMyDevicesSnapshot.Empty)
    End Function

    Private Shared Function LinkedRows(ctx As ManagerPageContext) As SettingBase()
        Dim snap As ManagerMyDevicesSnapshot = SnapshotOf(ctx)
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

        If snap.ShowRelinkNote Then
            rows.Add(New InfoSetting(ExternalControlElementIds.MyDevicesRelinkNote, String.Empty) With {
                .Value = Function() W(ExternalControlKeys.MyDevicesRelinkNote),
                .Tone = Function() Tone.Warning,
                .Command = New KitCommand(ExternalControlElementIds.MyDevicesRelink,
                                          W(ExternalControlKeys.MyDevicesRelink),
                                          Function(c) ctx.OpenLinkScreenAsync(c.Session)) With {
                    .Rank = CommandRank.Primary,
                    .Glyph = "action.add"}})
        End If

        If snap.ViewerAccountMismatch Then
            rows.Add(New InfoSetting(ExternalControlElementIds.MyDevicesAccountMismatchNote, String.Empty) With {
                .Value = Function() W(ExternalControlKeys.MyDevicesAccountMismatchNote),
                .Tone = Function() Tone.Warning,
                .Command = New KitCommand(ExternalControlElementIds.MyDevicesUseHereToo,
                                          W(ExternalControlKeys.MyDevicesUseHereToo),
                                          Function(c) ctx.SwitchToViewerAccountAsync(c.Session)) With {
                    .Rank = CommandRank.Primary,
                    .Glyph = "action.add"}})
        End If

        Dim offerRow As SettingBase = BuildPreLinkDrivesOfferRow(ctx)
        If offerRow IsNot Nothing Then rows.Add(offerRow)

        Dim nowUtc As DateTimeOffset = DateTimeOffset.UtcNow
        Dim list As MyDevicesList(Of ManagerMyDeviceItem) = ListOf(ctx, snap)
        Dim tooOldPeers As IReadOnlyList(Of ManagerMyDeviceItem) = TooOldCirclePeers(list, nowUtc)
        If list.Groups.Count = 0 AndAlso Not snap.ShowRelinkNote AndAlso tooOldPeers.Count = 0 Then
            rows.Add(New InfoSetting(ExternalControlElementIds.MyDevicesEmpty, String.Empty) With {
                .Value = Function() W(ExternalControlKeys.MyDevicesEmpty)})
        End If

        Dim idx As Integer = 0
        For g As Integer = 0 To list.Groups.Count - 1
            Dim computer As MyDevicesGroup(Of ManagerMyDeviceItem) = list.Groups(g)
            Dim title As String = If(computer.Title.Length > 0, computer.Title, computer.Members(0).DisplayLabel())
            Dim allComputerItems As New List(Of ManagerMyDeviceItem)()
            Dim seenIds As New HashSet(Of String)(StringComparer.Ordinal)
            For Each member As ManagerMyDeviceItem In computer.Members
                If member IsNot Nothing AndAlso seenIds.Add(member.DeviceId) Then
                    allComputerItems.Add(member)
                End If
            Next
            If computer.Title.Length > 0 Then
                For Each dup As ManagerMyDeviceItem In list.FoldedDuplicates
                    If dup Is Nothing Then Continue For
                    Dim dupComputer As String = MyDevicesListModel.ComputerName(dup.DeviceName)
                    If dupComputer.Length > 0 AndAlso String.Equals(dupComputer, computer.Title, StringComparison.OrdinalIgnoreCase) AndAlso seenIds.Add(dup.DeviceId) Then
                        allComputerItems.Add(dup)
                    End If
                Next
            End If
            If allComputerItems.Count > 1 Then
                Dim allComputerIds As String() = allComputerItems.Select(Function(m) m.DeviceId).ToArray()
                Dim allComputerLabels As String() = allComputerItems.Select(Function(m) m.DisplayLabel()).ToArray()
                rows.Add(New ActionSetting(ExternalControlElementIds.MyDevicesComputer(g + 1), title) With {
                    .Commands = New KitCommand() {
                        New KitCommand(ExternalControlElementIds.MyDevicesComputer(g + 1) & ".remove",
                                       W(ExternalControlKeys.MyDevicesRemove),
                                       Function(c) ctx.RemoveComputerMembersAsync(allComputerIds, c.Session, title)) With {
                            .Rank = CommandRank.Destructive,
                            .Glyph = "action.delete",
                            .Confirm = Function(c) ExternalControlDialogs.RemoveComputerQuestion(title, allComputerLabels)}}})
            Else
                rows.Add(New InfoSetting(ExternalControlElementIds.MyDevicesComputer(g + 1), title) With {
                    .Value = Function() String.Empty})
            End If

            ' The red button stands once per computer; removing a single program of it is the rare step.
            Dim programRemoveRank As CommandRank = If(allComputerItems.Count > 1, CommandRank.Normal, CommandRank.Destructive)
            For Each member As ManagerMyDeviceItem In computer.Members
                idx += 1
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
                Dim removeName As String = ExternalControlDialogs.DeviceNameForRemove(member.DeviceName, member.DisplayLabel())
                cmds.Add(New KitCommand(ExternalControlElementIds.MyDeviceRemove(idx),
                                        W(ExternalControlKeys.MyDevicesRemove),
                                        Function(c) ctx.RemoveCircleMemberAsync(removeDeviceId, c.Session, removeName)) With {
                    .Rank = programRemoveRank,
                    .Glyph = "action.delete",
                    .Confirm = Function(c) ExternalControlDialogs.RemoveMyDeviceQuestion(removeName)})

                rows.Add(New ActionSetting(ExternalControlElementIds.MyDevice(idx), member.DisplayLabel()) With {
                    .Description = member.RowDescriptionText(),
                    .Commands = cmds.ToArray()})
            Next
        Next

        ' DEVICE-EXCHANGE 1.57 item JZ: keep older-build circle peers visible directly in "My devices".
        For i As Integer = 0 To tooOldPeers.Count - 1
            Dim peer As ManagerMyDeviceItem = tooOldPeers(i)
            rows.Add(New InfoSetting(Numbered(ExternalControlElementIds.MyDevicesUpdateDevice, i + 1), peer.DisplayLabel()) With {
                .Value = Function() W(ExternalControlKeys.MyDevicesUpdateDevice),
                .Tone = Function() Tone.Warning})
        Next

        Return rows.ToArray()
    End Function

    Private Shared Function TooOldCirclePeers(list As MyDevicesList(Of ManagerMyDeviceItem),
                                              nowUtc As DateTimeOffset) As IReadOnlyList(Of ManagerMyDeviceItem)
        Dim result As New List(Of ManagerMyDeviceItem)()
        For Each peer As ManagerMyDeviceItem In list.NotLinked
            If peer.InOwnCircleWithoutCapability AndAlso
               MyDevicesListModel.ShouldShowUpdateHint(peer.Status = ExchangeKitMyDeviceStatus.UpdateNeeded, peer.IsOnline, peer.LastSeen, nowUtc) Then
                result.Add(peer)
            End If
        Next
        Return result.AsReadOnly()
    End Function

    Private Shared Function NotLinkedRows(ctx As ManagerPageContext) As SettingBase()
        Dim nowUtc As DateTimeOffset = DateTimeOffset.UtcNow
        Dim list As MyDevicesList(Of ManagerMyDeviceItem) = ListOf(ctx, SnapshotOf(ctx))
        Dim rows As New List(Of SettingBase)()
        Dim updateIdx As Integer = TooOldCirclePeers(list, nowUtc).Count
        For n As Integer = 0 To list.NotLinked.Count - 1
            Dim peer As ManagerMyDeviceItem = list.NotLinked(n)
            Dim removeDeviceId As String = peer.DeviceId
            Dim name As String = peer.DisplayLabel()
            Dim removeName As String = ExternalControlDialogs.DeviceNameForRemove(peer.DeviceName, name)
            Dim cmds As New List(Of KitCommand)() From {
                New KitCommand(Numbered(ExternalControlElementIds.MyDevicesRemove, n + 1),
                               W(ExternalControlKeys.MyDevicesRemove),
                               Function(c) ctx.RemoveAccountDeviceAsync(removeDeviceId, c.Session, removeName)) With {
                    .Rank = CommandRank.Destructive,
                    .Glyph = "action.delete",
                    .Confirm = Function(c) ExternalControlDialogs.RemoveMyDeviceQuestion(removeName)}}
            Dim description As String = peer.PresenceText()
            If Not peer.InOwnCircleWithoutCapability AndAlso
               MyDevicesListModel.ShouldShowUpdateHint(peer.Status = ExchangeKitMyDeviceStatus.UpdateNeeded, peer.IsOnline, peer.LastSeen, nowUtc) Then
                updateIdx += 1
                rows.Add(New InfoSetting(Numbered(ExternalControlElementIds.MyDevicesUpdateDevice, updateIdx), name) With {
                    .Value = Function() W(ExternalControlKeys.MyDevicesUpdateDevice),
                    .Tone = Function() Tone.Warning})
            End If
            rows.Add(New ActionSetting(Numbered(ExternalControlElementIds.MyDevicesUnlinked & ".row", n + 1), name) With {
                .Description = description,
                .Commands = cmds.ToArray()})
        Next
        Return rows.ToArray()
    End Function

    ''' <summary>The first of a repeated element carries the contract id, the next ones a ".n" suffix.</summary>
    Private Shared Function Numbered(id As String, n As Integer) As String
        Return If(n = 1, id, id & "." & n.ToString(CultureInfo.InvariantCulture))
    End Function

    ''' <summary>The one action of the exchange connection page; offered with no account too.</summary>
    Friend Shared Function OpenGroup(ctx As ManagerPageContext) As SettingGroup
        Return New SettingGroup("my-devices-open", String.Empty) With {
            .Collapsible = False,
            .InitiallyOpen = True,
            .DynamicRows = Function() New SettingBase() {
                New ActionSetting("my-devices-row", W(ExternalControlKeys.MyDevices)) With {
                    .Commands = New KitCommand() {
                        New KitCommand(ExternalControlElementIds.MyDevices, W(ExternalControlKeys.MyDevices),
                            Function(c)
                                If c IsNot Nothing AndAlso c.Session IsNot Nothing AndAlso ctx.OpenMyDevicesAction Is Nothing Then
                                    c.Session.Navigate(ExternalControlElementIds.MyDevices, Nothing)
                                Else
                                    ctx.OpenMyDevices()
                                End If
                                Return Task.CompletedTask
                            End Function) With {.Glyph = "nav.forward"}}}}}
    End Function

    ''' <summary>FMSWIN-1488: the link group inside the separate External control window that opens the dedicated
    ''' "My devices" page in share-main.</summary>
    Friend Shared Function LinkToDevicesGroup(ctx As ManagerPageContext) As SettingGroup
        Return New SettingGroup("my-devices-link", String.Empty) With {
            .Collapsible = False,
            .InitiallyOpen = True,
            .DynamicRows = Function() New SettingBase() {
                New ActionSetting("my-devices-link-row", W(ExternalControlKeys.MyDevices)) With {
                    .Commands = New KitCommand() {
                        New KitCommand(ExternalControlElementIds.MyDevices, W(ExternalControlKeys.MyDevices),
                            Function(c)
                                If c IsNot Nothing AndAlso c.Session IsNot Nothing AndAlso ctx.OpenMyDevicesAction Is Nothing Then
                                    c.Session.OpenWindow("share-main", ExternalControlElementIds.MyDevices)
                                Else
                                    ctx.OpenMyDevices()
                                End If
                                Return Task.CompletedTask
                            End Function) With {.Glyph = "nav.forward"}}}}}
    End Function

    ''' <summary>The local-only access mode switch, folded (advanced).</summary>
    Friend Shared Function AccessModeGroup(ctx As ManagerPageContext) As SettingGroup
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

        Return New SettingGroup("access-mode-advanced", W(ExternalControlKeys.AccessMode)) With {
            .InitiallyOpen = False,
            .Flow = GroupFlow.OneColumn,
            .Rows = New SettingBase() {modeChoice},
            .DynamicRows = Function() New SettingBase() {
                New InfoSetting(ExternalControlElementIds.AccessModeNote, String.Empty) With {
                    .Value = Function() W(ExternalControlKeys.AccessModeNote)}}}
    End Function

End Class
