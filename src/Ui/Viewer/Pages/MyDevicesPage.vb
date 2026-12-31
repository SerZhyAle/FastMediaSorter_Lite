#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Threading
Imports Sza.UiKit.Model

''' <summary>Standalone "My devices" window of the viewer (FMSWIN-1488), titled "My devices",
''' hosting linked devices grouped by computer, folded not-linked records, and folded older duplicates.</summary>
Friend NotInheritable Class MyDevicesPage

    Private Sub New()
    End Sub

    Friend Const WindowId As String = ExternalControlElementIds.MyDevices
    Private Const PlacementKey As String = "MyDevices_Bounds"

    Private Shared Function W(key As String) As String
        Return ExternalControlWords.Text(key)
    End Function

    Friend Shared Function Window(ctx As ViewerPageContext) As WindowSpec
        Return New WindowSpec(WindowId, Function() W(ExternalControlKeys.MyDevices), Function() NavTree.[Single](Node(ctx))) With {
            .Kind = WindowKind.SinglePage,
            .Modal = False,
            .CloseOnEscape = True,
            .DefaultWidth = 720,
            .DefaultHeight = 600,
            .MinWidth = 560,
            .MinHeight = 480,
            .PlacementKey = PlacementKey,
            .HelpSurface = "viewer-external-control",
            .Searchable = False,
            .FirstPage = WindowId}
    End Function

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode(WindowId, W(ExternalControlKeys.MyDevices), "content.devices") With {
            .IdentityInk = "settingsNavResources",
            .Purpose = Localization.T("Ваши связанные компьютеры и телефоны, добавление устройства и доступ к их файлам."),
            .HelpId = "settings.devices",
            .Content = Function() Build(ctx, ctx.Host.CreateDevicesBackend(), ctx.Host.CreateExternalControlPorts())}
    End Function

    Friend Shared Function Build(ctx As ViewerPageContext, backend As IDevicesPageBackend,
                                 Optional ports As ExternalControlPorts = Nothing) As SettingsPage
        Dim resolvedPorts As ExternalControlPorts = If(ports, ctx.Host.CreateExternalControlPorts())
        Return New SettingsPage With {
            .RefreshEvery = TimeSpan.FromSeconds(3),
            .Subscribe = Function(changed) Subscribe(backend, resolvedPorts, changed),
            .Commands = New KitCommand() {
                New KitCommand(ExternalControlKeys.Close, W(ExternalControlKeys.Close),
                    Function(c)
                        c.Session.CloseWindow(Nothing)
                        Return Task.CompletedTask
                    End Function) With {.Glyph = "action.cancel"}},
            .Groups = New SettingGroup() {
                BuildMyDevicesGroup(backend, resolvedPorts),
                BuildNotLinkedGroup(backend),
                BuildOlderDuplicatesGroup(backend)}}
    End Function

    Private Shared Function Subscribe(backend As IDevicesPageBackend, ports As ExternalControlPorts, changed As Action) As IDisposable
        If changed Is Nothing Then Return Nothing
        Dim inner As IDisposable = If(backend Is Nothing, Nothing, backend.Subscribe(changed))
        Dim disp As Dispatcher = Dispatcher.CurrentDispatcher
        Dim post As Action = Sub()
                                 Try
                                     disp.BeginInvoke(changed)
                                 Catch
                                 End Try
                             End Sub
        Dim onMode As EventHandler = Sub(s, e) post()
        If ports IsNot Nothing AndAlso ports.AccessMode IsNot Nothing Then AddHandler ports.AccessMode.Changed, onMode
        Dim circleSub As IDisposable = If(backend Is Nothing, Nothing, backend.SubscribeCircle(post))
        Return New Unsubscribe(Sub()
                                   If ports IsNot Nothing AndAlso ports.AccessMode IsNot Nothing Then RemoveHandler ports.AccessMode.Changed, onMode
                                   circleSub?.Dispose()
                                   inner?.Dispose()
                               End Sub)
    End Function

    Private NotInheritable Class Unsubscribe
        Implements IDisposable
        Private _undo As Action
        Friend Sub New(undo As Action)
            _undo = undo
        End Sub
        Public Sub Dispose() Implements IDisposable.Dispose
            Interlocked.Exchange(_undo, Nothing)?.Invoke()
        End Sub
    End Class

    Private Shared Function BuildMyDevicesGroup(backend As IDevicesPageBackend,
                                                ports As ExternalControlPorts) As SettingGroup
        Dim addCmd As New KitCommand(ExternalControlElementIds.MyDevicesAdd, W(ExternalControlKeys.MyDevicesAdd),
            Function(c) If(backend Is Nothing, Task.CompletedTask, backend.OpenLinkScreenAsync(c.Session))) With {
            .Rank = CommandRank.Primary,
            .Glyph = "action.add",
            .Visible = Function() Not If(backend?.GetMyDevicesSnapshot(), ViewerMyDevicesSnapshot.Empty).IsFallenOut}

        Dim logCmd As New KitCommand(ExternalControlElementIds.MyDevicesLog, W(ExternalControlKeys.MyDevicesLog),
            Function(c) c.Session.ShowAsync(ExternalControlPage.LogDialog(ports))) With {
            .Glyph = "nav.forward"}

        Dim signOutCmd As New KitCommand("my-devices-sign-out", ExternalControlWords.SignOutOnThisDeviceText(),
            Function(c) If(backend Is Nothing, Task.CompletedTask, backend.SignOutThisDeviceAsync(c.Session))) With {
            .Glyph = "nav.exit",
            .Visible = Function() If(backend?.GetMyDevicesSnapshot(), ViewerMyDevicesSnapshot.Empty).EntriesCount > 0}

        Return New SettingGroup(ExternalControlElementIds.MyDevices, W(ExternalControlKeys.MyDevices)) With {
            .InitiallyOpen = True,
            .Flow = GroupFlow.OneColumn,
            .ShowRowCount = False,
            .Commands = New KitCommand() {addCmd, logCmd, signOutCmd},
            .DynamicRows = Function() BuildMyDevicesRows(backend)}
    End Function

    Private Shared Function LongUnseenPeers(backend As IDevicesPageBackend) As IReadOnlyList(Of ViewerMyDeviceItem)
        Dim snap As ViewerMyDevicesSnapshot = If(backend?.GetMyDevicesSnapshot(), ViewerMyDevicesSnapshot.Empty)
        Dim list As MyDevicesList(Of ViewerMyDeviceItem) = ViewerCircleModel.GroupSnapshot(snap, Environment.MachineName)
        Return MyDevicesListModel.LongUnseenOf(list.NotLinked, Function(p) p.IsOnline, Function(p) p.LastSeen, DateTimeOffset.UtcNow)
    End Function

    Private Shared Function BuildNotLinkedGroup(backend As IDevicesPageBackend) As SettingGroup
        Dim cleanOldCmd As New KitCommand(ExternalControlElementIds.MyDevicesCleanOld,
                                          W(ExternalControlKeys.MyDevicesCleanOld),
                                          Function(c)
                                              Dim targets As KeyValuePair(Of String, String)() = LongUnseenPeers(backend).
                                                  Select(Function(p) New KeyValuePair(Of String, String)(p.EntryId, p.DeviceId)).ToArray()
                                              If backend Is Nothing OrElse targets.Length = 0 Then Return Task.CompletedTask
                                              Return backend.RemoveLongOfflineUnlinkedAsync(targets, c.Session)
                                          End Function) With {
            .Rank = CommandRank.Destructive,
            .Glyph = "action.delete",
            .Visible = Function() LongUnseenPeers(backend).Count > 0,
            .Confirm = Function(c) ExternalControlDialogs.CleanOldUnlinkedQuestion(
                LongUnseenPeers(backend).Select(Function(p) ExternalControlDialogs.CleanOldItemLine(p.DisplayLabel(), p.PresenceText())).ToArray())}

        Return New SettingGroup(ExternalControlElementIds.MyDevicesUnlinked, W(ExternalControlKeys.MyDevicesUnlinked)) With {
            .InitiallyOpen = False,
            .Flow = GroupFlow.OneColumn,
            .HideWhenEmpty = True,
            .Commands = New KitCommand() {cleanOldCmd},
            .DynamicRows = Function() BuildNotLinkedRows(backend)}
    End Function

    Private Shared Function BuildOlderDuplicatesGroup(backend As IDevicesPageBackend) As SettingGroup
        Return New SettingGroup(ExternalControlElementIds.MyDevicesDuplicates, W(ExternalControlKeys.MyDevicesDuplicates)) With {
            .InitiallyOpen = False,
            .Flow = GroupFlow.OneColumn,
            .HideWhenEmpty = True,
            .DynamicRows = Function() BuildOlderDuplicateRows(backend)}
    End Function

    Private Shared Function BuildOlderDuplicateRows(backend As IDevicesPageBackend) As SettingBase()
        Dim snap As ViewerMyDevicesSnapshot = If(backend?.GetMyDevicesSnapshot(), ViewerMyDevicesSnapshot.Empty)
        Dim list As MyDevicesList(Of ViewerMyDeviceItem) = ViewerCircleModel.GroupSnapshot(snap, Environment.MachineName)
        Dim rows As New List(Of SettingBase)()
        For n As Integer = 0 To list.FoldedDuplicates.Count - 1
            Dim member As ViewerMyDeviceItem = list.FoldedDuplicates(n)
            Dim devIdCtrl As String = member.DeviceId
            Dim entryIdRm As String = member.EntryId
            Dim devIdRm As String = member.DeviceId
            Dim removeName As String = ExternalControlDialogs.DeviceNameForRemove(member.DeviceName, member.DisplayLabel())
            Dim cmds As KitCommand() = {
                New KitCommand(Numbered(ExternalControlElementIds.MyDevicesDuplicates & ".control", n + 1),
                               W(ExternalControlKeys.MyDevicesControl),
                               Function(c)
                                   backend?.OpenPeerControl(devIdCtrl)
                                   Return Task.CompletedTask
                               End Function) With {
                    .Glyph = "action.adjust"},
                New KitCommand(Numbered(ExternalControlElementIds.MyDevicesDuplicates & ".remove", n + 1),
                               W(ExternalControlKeys.MyDevicesRemove),
                               Function(c) If(backend Is Nothing, Task.CompletedTask, backend.RemoveCircleMemberAsync(entryIdRm, devIdRm, c.Session, removeName))) With {
                    .Rank = CommandRank.Destructive,
                    .Glyph = "action.delete",
                    .Confirm = Function(c) ExternalControlDialogs.RemoveMyDeviceQuestion(removeName)}}
            rows.Add(New ActionSetting(Numbered(ExternalControlElementIds.MyDevicesDuplicates & ".row", n + 1), member.DisplayLabel()) With {
                .Description = member.PresenceText(),
                .Commands = cmds})
        Next
        Return rows.ToArray()
    End Function

    Private Shared Function BuildMyDevicesRows(backend As IDevicesPageBackend) As SettingBase()
        Dim snap As ViewerMyDevicesSnapshot = If(backend?.GetMyDevicesSnapshot(), ViewerMyDevicesSnapshot.Empty)
        Dim rows As New List(Of SettingBase)()

        If snap.ShowUpgradeOffer Then
            rows.Add(New ActionSetting(ExternalControlElementIds.MyDevicesUpgradeOffer,
                                       W(ExternalControlKeys.MyDevicesUpgradeOffer)) With {
                .Commands = New KitCommand() {
                    New KitCommand(ExternalControlElementIds.MyDevicesUpgradeOffer & ".action",
                                   W(ExternalControlKeys.MyDevicesAdd),
                                   Function(c) If(backend Is Nothing, Task.CompletedTask, backend.OpenLinkScreenAsync(c.Session))) With {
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
                                          Function(c) If(backend Is Nothing, Task.CompletedTask, backend.OpenLinkScreenAsync(c.Session))) With {
                    .Rank = CommandRank.Primary,
                    .Glyph = "action.add"}})
        End If

        If snap.ShareManagerAccountMismatch Then
            rows.Add(New InfoSetting(ExternalControlElementIds.MyDevicesAccountMismatchNote, String.Empty) With {
                .Value = Function() W(ExternalControlKeys.MyDevicesAccountMismatchNote),
                .Tone = Function() Tone.Warning,
                .Command = New KitCommand(ExternalControlElementIds.MyDevicesUseHereToo,
                                          W(ExternalControlKeys.MyDevicesUseHereToo),
                                          Function(c) If(backend Is Nothing, Task.CompletedTask, backend.SwitchShareManagerToMyDevicesAsync(c.Session))) With {
                    .Rank = CommandRank.Primary,
                    .Glyph = "action.add"}})
        ElseIf snap.ShareManagerSignedOut Then
            rows.Add(New InfoSetting("my-devices-manager-signed-out", String.Empty) With {
                .Value = Function() ExternalControlWords.ShareManagerSignedOutBannerText(),
                .Tone = Function() Tone.Warning,
                .Command = New KitCommand("my-devices-manager-signed-out-action",
                                          ExternalControlWords.SignOutOnThisDeviceText(),
                                          Function(c) If(backend Is Nothing, Task.CompletedTask, backend.SignOutThisDeviceAsync(c.Session))) With {
                    .Glyph = "nav.exit"}})
        End If

        Dim list As MyDevicesList(Of ViewerMyDeviceItem) = ViewerCircleModel.GroupSnapshot(snap, Environment.MachineName)
        Dim computers As IReadOnlyList(Of LinkedComputer(Of ViewerMyDeviceItem)) =
            LinkScreenDialogs.OtherComputers(
                list,
                Function(m As ViewerMyDeviceItem) m.DisplayLabel(),
                Function(m As ViewerMyDeviceItem) m.PresenceText(),
                Function(m As ViewerMyDeviceItem) m.IsOnline,
                Function(m As ViewerMyDeviceItem) m.HasOfferedStorage,
                foldersOnlyCount:=Function(m As ViewerMyDeviceItem) m.FoldersOnlyCount,
                hasOpenDrive:=Function(m As ViewerMyDeviceItem) m.OfferedDriveCount > 0,
                offeredDriveCount:=Function(m As ViewerMyDeviceItem) m.OfferedDriveCount,
                offeredFolderCount:=Function(m As ViewerMyDeviceItem) m.OfferedFolderCount,
                isPendingOffline:=Function(m As ViewerMyDeviceItem) m.Status = ExchangeKitMyDeviceStatus.PendingSecretUpdate AndAlso Not m.IsOnline)

        Dim nowUtc As DateTimeOffset = DateTimeOffset.UtcNow
        Dim tooOldPeers As IReadOnlyList(Of ViewerMyDeviceItem) = TooOldCirclePeers(list, nowUtc)
        If computers.Count = 0 AndAlso Not snap.ShowRelinkNote AndAlso tooOldPeers.Count = 0 Then
            rows.Add(New InfoSetting(ExternalControlElementIds.MyDevicesEmpty, String.Empty) With {
                .Value = Function() W(ExternalControlKeys.MyDevicesEmpty)})
        End If

        For i As Integer = 0 To computers.Count - 1
            Dim idx As Integer = i + 1
            Dim comp As LinkedComputer(Of ViewerMyDeviceItem) = computers(i)
            Dim cmds As New List(Of KitCommand)()
            If comp.OffersStorage AndAlso comp.StorageMember IsNot Nothing Then
                Dim entryIdOpen As String = comp.StorageMember.EntryId
                Dim devIdOpen As String = comp.StorageMember.DeviceId
                cmds.Add(New KitCommand(ExternalControlElementIds.MyDeviceOpenFiles(idx),
                                        W(ExternalControlKeys.MyDevicesOpenFiles),
                                        Function(c) If(backend Is Nothing, Task.CompletedTask, backend.OpenPeerFilesAsync(entryIdOpen, devIdOpen, c.Session))) With {
                    .Glyph = "content.folder"})
            End If
            Dim capturedIdx As Integer = idx
            Dim capturedComp As LinkedComputer(Of ViewerMyDeviceItem) = comp
            Dim capturedDuplicates As IReadOnlyList(Of ViewerMyDeviceItem) = list.FoldedDuplicates
            Dim moreCmd As New KitCommand(ExternalControlElementIds.MyDevice(idx) & ".more",
                                          W(ExternalControlKeys.More),
                                          Function(c) KitAnchoredMenu.Show(BuildComputerMenuCommands(capturedIdx, capturedComp, backend, capturedDuplicates), c)) With {
                .Glyph = "nav.more",
                .HideCaption = True}

            rows.Add(New ActionSetting(ExternalControlElementIds.MyDevice(idx), comp.Name) With {
                .Description = comp.RowSummaryText(),
                .Commands = cmds.ToArray(),
                .Command = moreCmd})
        Next

        ' DEVICE-EXCHANGE 1.57 item JZ: keep older-build circle peers visible directly in "My devices".
        For i As Integer = 0 To tooOldPeers.Count - 1
            Dim peer As ViewerMyDeviceItem = tooOldPeers(i)
            rows.Add(New InfoSetting(Numbered(ExternalControlElementIds.MyDevicesUpdateDevice, i + 1), peer.DisplayLabel()) With {
                .Value = Function() W(ExternalControlKeys.MyDevicesUpdateDevice),
                .Tone = Function() Tone.Warning})
        Next

        Return rows.ToArray()
    End Function

    Private Shared Function TooOldCirclePeers(list As MyDevicesList(Of ViewerMyDeviceItem),
                                              nowUtc As DateTimeOffset) As IReadOnlyList(Of ViewerMyDeviceItem)
        Dim result As New List(Of ViewerMyDeviceItem)()
        For Each peer As ViewerMyDeviceItem In list.NotLinked
            If peer.InOwnCircleWithoutCapability AndAlso
               MyDevicesListModel.ShouldShowUpdateHint(peer.Status = ExchangeKitMyDeviceStatus.UpdateNeeded, peer.IsOnline, peer.LastSeen, nowUtc) Then
                result.Add(peer)
            End If
        Next
        Return result.AsReadOnly()
    End Function

    ''' <summary>FMSWIN-1540 / FMSWIN-1595: builds the "Manage", "Remove" (whole computer incl. folded duplicates)
    ''' and optional "Remove one program" submenu commands shown in a computer row's More menu.</summary>
    Friend Shared Function BuildComputerMenuCommands(idx As Integer,
                                                     comp As LinkedComputer(Of ViewerMyDeviceItem),
                                                     backend As IDevicesPageBackend,
                                                     Optional foldedDuplicates As IReadOnlyList(Of ViewerMyDeviceItem) = Nothing) As KitCommand()
        Dim members As IReadOnlyList(Of ViewerMyDeviceItem) = If(comp Is Nothing, Array.Empty(Of ViewerMyDeviceItem)(), comp.Members)
        Dim controllable As List(Of ViewerMyDeviceItem) = members.Where(Function(m) m IsNot Nothing AndAlso m.OffersCommand).ToList()
        If controllable.Count = 0 Then
            controllable = members.Where(Function(m) m IsNot Nothing).ToList()
        End If

        Dim manageCmd As KitCommand
        If controllable.Count > 1 Then
            Dim subItems As List(Of ViewerMyDeviceItem) = controllable
            manageCmd = New KitCommand(ExternalControlElementIds.MyDeviceControl(idx),
                                       W(ExternalControlKeys.MyDevicesControl),
                                       Nothing) With {
                .Glyph = "action.adjust",
                .Submenu = Function() subItems.Select(
                    Function(m, subIdx)
                        Dim devIdSub As String = m.DeviceId
                        Dim prog As String = ExternalControlWords.ProgramDisplayName(m.Product)
                        Dim label As String = If(prog.Length > 0, prog, m.DisplayLabel())
                        Return New KitCommand(ExternalControlElementIds.MyDeviceControl(idx) & "." & (subIdx + 1).ToString(CultureInfo.InvariantCulture),
                                              label,
                                              Function(c)
                                                  backend?.OpenPeerControl(devIdSub)
                                                  Return Task.CompletedTask
                                              End Function) With {.Glyph = "action.adjust"}
                    End Function).ToArray()}
        Else
            Dim devIdCtrl As String = If(controllable.Count = 1, controllable(0).DeviceId, String.Empty)
            manageCmd = New KitCommand(ExternalControlElementIds.MyDeviceControl(idx),
                                       W(ExternalControlKeys.MyDevicesControl),
                                       Function(c)
                                           If devIdCtrl.Length > 0 Then backend?.OpenPeerControl(devIdCtrl)
                                           Return Task.CompletedTask
                                       End Function) With {
                .Glyph = "action.adjust",
                .CanRun = Function(c) devIdCtrl.Length > 0}
        End If

        Dim allTargetList As New List(Of ViewerMyDeviceItem)()
        Dim seenTargetIds As New HashSet(Of String)(StringComparer.Ordinal)
        For Each m As ViewerMyDeviceItem In members
            If m IsNot Nothing AndAlso seenTargetIds.Add(m.DeviceId) Then
                allTargetList.Add(m)
            End If
        Next
        Dim compName As String = If(comp?.Name, String.Empty).Trim()
        If foldedDuplicates IsNot Nothing AndAlso compName.Length > 0 Then
            For Each dup As ViewerMyDeviceItem In foldedDuplicates
                If dup Is Nothing Then Continue For
                Dim dupComp As String = MyDevicesListModel.ComputerName(dup.DeviceName)
                If dupComp.Length > 0 AndAlso String.Equals(dupComp, compName, StringComparison.OrdinalIgnoreCase) AndAlso seenTargetIds.Add(dup.DeviceId) Then
                    allTargetList.Add(dup)
                End If
            Next
        End If

        Dim removeName As String = ExternalControlDialogs.DeviceNameForRemove(compName, compName)
        Dim allTargets As ViewerMyDeviceItem() = allTargetList.ToArray()
        Dim allTargetLabels As String() = allTargets.Select(Function(m) m.DisplayLabel()).ToArray()
        Dim removeCmd As New KitCommand(ExternalControlElementIds.MyDeviceRemove(idx),
                                        W(ExternalControlKeys.MyDevicesRemove),
                                        Async Function(c)
                                            If backend Is Nothing OrElse allTargets.Length = 0 Then Return
                                            If allTargets.Length = 1 Then
                                                Await backend.RemoveCircleMemberAsync(allTargets(0).EntryId, allTargets(0).DeviceId, c.Session, removeName)
                                            Else
                                                Dim pairs As KeyValuePair(Of String, String)() = allTargets.
                                                    Select(Function(t) New KeyValuePair(Of String, String)(t.EntryId, t.DeviceId)).ToArray()
                                                Await backend.RemoveCircleMembersAsync(pairs, c.Session, removeName)
                                            End If
                                        End Function) With {
            .Rank = CommandRank.Destructive,
            .Glyph = "action.delete",
            .Confirm = Function(c) ExternalControlDialogs.RemoveComputerQuestion(removeName, allTargetLabels)}

        Dim resultCmds As New List(Of KitCommand) From {manageCmd, removeCmd}
        If members.Count > 1 Then
            Dim visibleMembers As ViewerMyDeviceItem() = members.Where(Function(m) m IsNot Nothing).ToArray()
            Dim removeOneCmd As New KitCommand(ExternalControlElementIds.MyDeviceRemove(idx) & ".program",
                                               ExternalControlDialogs.RemoveOneProgramCaption(),
                                               Nothing) With {
                .Rank = CommandRank.Destructive,
                .Glyph = "action.delete",
                .Submenu = Function() visibleMembers.Select(
                    Function(m, subIdx)
                        Dim entryIdSub As String = m.EntryId
                        Dim devIdSub As String = m.DeviceId
                        Dim prog As String = ExternalControlWords.ProgramDisplayName(m.Product)
                        Dim label As String = If(prog.Length > 0, prog, m.DisplayLabel())
                        Dim progRemoveName As String = ExternalControlDialogs.DeviceNameForRemove(m.DeviceName, m.DisplayLabel())
                        Return New KitCommand(ExternalControlElementIds.MyDeviceRemove(idx) & ".program." & (subIdx + 1).ToString(CultureInfo.InvariantCulture),
                                              label,
                                              Function(c) If(backend Is Nothing, Task.CompletedTask, backend.RemoveCircleMemberAsync(entryIdSub, devIdSub, c.Session, progRemoveName))) With {
                            .Rank = CommandRank.Destructive,
                            .Glyph = "action.delete",
                            .Confirm = Function(c) ExternalControlDialogs.RemoveMyDeviceQuestion(progRemoveName)}
                    End Function).ToArray()}
            resultCmds.Add(removeOneCmd)
        End If

        Return resultCmds.ToArray()
    End Function

    Private Shared Function BuildNotLinkedRows(backend As IDevicesPageBackend) As SettingBase()
        Dim nowUtc As DateTimeOffset = DateTimeOffset.UtcNow
        Dim snap As ViewerMyDevicesSnapshot = If(backend?.GetMyDevicesSnapshot(), ViewerMyDevicesSnapshot.Empty)
        Dim list As MyDevicesList(Of ViewerMyDeviceItem) = ViewerCircleModel.GroupSnapshot(snap, Environment.MachineName)
        Dim rows As New List(Of SettingBase)()
        Dim updateIdx As Integer = TooOldCirclePeers(list, nowUtc).Count
        For n As Integer = 0 To list.NotLinked.Count - 1
            Dim peer As ViewerMyDeviceItem = list.NotLinked(n)
            Dim entryIdRm As String = peer.EntryId
            Dim devIdRm As String = peer.DeviceId
            Dim name As String = peer.DisplayLabel()
            Dim removeName As String = ExternalControlDialogs.DeviceNameForRemove(peer.DeviceName, name)
            Dim cmds As KitCommand() = {
                New KitCommand(Numbered(ExternalControlElementIds.MyDevicesRemove, n + 1),
                               W(ExternalControlKeys.MyDevicesRemove),
                               Function(c) If(backend Is Nothing, Task.CompletedTask, backend.RemoveAccountDeviceAsync(entryIdRm, devIdRm, c.Session, removeName))) With {
                    .Rank = CommandRank.Destructive,
                    .Glyph = "action.delete",
                    .Confirm = Function(c) ExternalControlDialogs.RemoveMyDeviceQuestion(removeName)}}
            If Not peer.InOwnCircleWithoutCapability AndAlso
               MyDevicesListModel.ShouldShowUpdateHint(peer.Status = ExchangeKitMyDeviceStatus.UpdateNeeded, peer.IsOnline, peer.LastSeen, nowUtc) Then
                updateIdx += 1
                rows.Add(New InfoSetting(Numbered(ExternalControlElementIds.MyDevicesUpdateDevice, updateIdx), name) With {
                    .Value = Function() W(ExternalControlKeys.MyDevicesUpdateDevice),
                    .Tone = Function() Tone.Warning})
            End If
            rows.Add(New ActionSetting(Numbered(ExternalControlElementIds.MyDevicesUnlinked & ".row", n + 1), name) With {
                .Description = peer.PresenceText(),
                .Commands = cmds})
        Next
        Return rows.ToArray()
    End Function

    Private Shared Function Numbered(id As String, n As Integer) As String
        Return If(n = 1, id, id & "." & n.ToString(CultureInfo.InvariantCulture))
    End Function

End Class
#End If
