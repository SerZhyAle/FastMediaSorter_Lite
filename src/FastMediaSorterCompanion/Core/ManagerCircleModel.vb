Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq

' FMSWIN-1319 (REMOTE-CONTROL 0.29 rules 32, 35; WINDOW.md 0.29 sections 3 and 4a):
' Pure read model and join-notice coalescer for the Share Manager "My devices" surface.
' Zero WinForms/WPF, zero I/O, zero secrets.

''' <summary>One non-self account device rendered in the Share Manager "My devices" surface.</summary>
Friend NotInheritable Class ManagerMyDeviceItem

    Friend Sub New(deviceId As String,
                   deviceName As String,
                   product As String,
                   presence As String,
                   lastSeen As String,
                   status As ExchangeKitMyDeviceStatus,
                   epoch As UInteger,
                   hasOfferedStorage As Boolean,
                   primaryResourceId As String,
                   offersCommand As Boolean,
                   declaresCircle As Boolean,
                   Optional offeredFolderCount As Integer = 0,
                   Optional offeredDriveCount As Integer = 0,
                   Optional inOwnCircleWithoutCapability As Boolean = False)
        Me.DeviceId = If(deviceId, String.Empty)
        Me.DeviceName = If(deviceName, String.Empty)
        Me.Product = If(product, String.Empty)
        Me.Presence = If(presence, String.Empty)
        Me.LastSeen = If(lastSeen, String.Empty)
        Me.Status = status
        Me.Epoch = epoch
        Me.HasOfferedStorage = hasOfferedStorage
        Me.PrimaryResourceId = If(primaryResourceId, String.Empty)
        Me.OffersCommand = offersCommand
        Me.DeclaresCircle = declaresCircle
        Me.OfferedFolderCount = Math.Max(0, offeredFolderCount)
        Me.OfferedDriveCount = Math.Max(0, offeredDriveCount)
        Me.InOwnCircleWithoutCapability = inOwnCircleWithoutCapability
    End Sub

    Friend ReadOnly Property DeviceId As String
    Friend ReadOnly Property DeviceName As String
    Friend ReadOnly Property Product As String
    Friend ReadOnly Property Presence As String
    Friend ReadOnly Property LastSeen As String
    Friend ReadOnly Property Status As ExchangeKitMyDeviceStatus
    Friend ReadOnly Property Epoch As UInteger
    Friend ReadOnly Property HasOfferedStorage As Boolean
    Friend ReadOnly Property PrimaryResourceId As String
    Friend ReadOnly Property OffersCommand As Boolean
    Friend ReadOnly Property DeclaresCircle As Boolean
    ''' <summary>FMSWIN-1493: count of offered non-drive <c>sftp-share</c> resources.</summary>
    Friend ReadOnly Property OfferedFolderCount As Integer
    ''' <summary>FMSWIN-1493: count of offered whole-drive <c>sftp-share</c> resources (<c>IsDrive = True</c>).</summary>
    Friend ReadOnly Property OfferedDriveCount As Integer
    ''' <summary>FMSWIN-1543: true when the peer carries this circle's record without declaring circle-v1 (DEVICE-EXCHANGE 1.57 item JZ).</summary>
    Friend ReadOnly Property InOwnCircleWithoutCapability As Boolean

    ''' <summary>FMSWIN-1493: folder count when this Windows peer shares only folders with no open drives, else 0.</summary>
    Friend ReadOnly Property FoldersOnlyCount As Integer
        Get
            If OfferedFolderCount > 0 AndAlso OfferedDriveCount = 0 AndAlso ExternalControlWords.IsWindowsProduct(Product) Then
                Return OfferedFolderCount
            End If
            Return 0
        End Get
    End Property

    ''' <summary>FMSWIN-1493: presence line with the folders-only hint when applicable.</summary>
    Friend Function RowDescriptionText() As String
        If Status = ExchangeKitMyDeviceStatus.PendingSecretUpdate AndAlso Not IsOnline Then
            Return PresenceText()
        End If
        Return ExternalControlWords.PresenceWithFoldersHint(PresenceText(), FoldersOnlyCount)
    End Function

    Friend ReadOnly Property IsOnline As Boolean
        Get
            Return String.Equals(Presence, ExchangeWire.PresenceOnline, StringComparison.Ordinal)
        End Get
    End Property

    ''' <summary>Device name plus localized program name (DEVICE-EXCHANGE item CX; never raw product slugs).</summary>
    Friend Function DisplayLabel() As String
        Dim baseName As String = If(String.IsNullOrWhiteSpace(DeviceName),
                                    If(DeviceId.Length > 8, DeviceId.Substring(0, 8) & "..", DeviceId),
                                    DeviceName.Trim())
        Dim programLabel As String = ExternalControlWords.ProgramDisplayName(Product)
        If programLabel.Length = 0 Then Return baseName
        Return baseName & " - " & programLabel
    End Function

    ''' <summary>Presence line using WINDOW.md section 6 words (online, offline-since, or last-seen).</summary>
    Friend Function PresenceText() As String
        If Status = ExchangeKitMyDeviceStatus.PendingSecretUpdate AndAlso Not IsOnline Then
            Return ExternalControlWords.PendingSecretUpdateOfflineText()
        End If
        Dim p As ExternalControlPresence = ExternalControlModel.PresenceOf(IsOnline, LastSeen)
        If p.IsOnline Then Return ExternalControlWords.Text(ExternalControlKeys.Online)
        If p.OfflineSince.HasValue Then
            Dim key As String = If(OffersCommand, ExternalControlKeys.OfflineSince, ExternalControlKeys.LastSeen)
            Return ExternalControlWords.TextF(key, p.OfflineSince.Value.ToLocalTime().ToString("g", CultureInfo.CurrentCulture))
        End If
        Return ExternalControlWords.OfflineText()
    End Function

End Class

''' <summary>Immutable snapshot consumed by the Share Manager "My devices" page.</summary>
Friend NotInheritable Class ManagerMyDevicesSnapshot

    Friend Shared ReadOnly Empty As New ManagerMyDevicesSnapshot(
        False, False, RemoteControlAccessMode.Strict, False, False, False,
        Array.Empty(Of ManagerMyDeviceItem)(), Array.Empty(Of ManagerMyDeviceItem)(), String.Empty)

    Friend Sub New(configured As Boolean,
                   isCircleActive As Boolean,
                   accessMode As RemoteControlAccessMode,
                   serverOffersCircle As Boolean,
                   serverNeedsUpdate As Boolean,
                   showUpgradeOffer As Boolean,
                   linkedMembers As IReadOnlyList(Of ManagerMyDeviceItem),
                   unlinkedPeers As IReadOnlyList(Of ManagerMyDeviceItem),
                   ownDeviceId As String,
                   Optional isFallenOut As Boolean = False,
                   Optional viewerAccountMismatch As Boolean = False,
                   Optional showRelinkNote As Boolean? = Nothing)
        Me.Configured = configured
        Me.IsCircleActive = isCircleActive
        Me.AccessMode = accessMode
        Me.ServerOffersCircle = serverOffersCircle
        Me.ServerNeedsUpdate = serverNeedsUpdate
        Me.ShowUpgradeOffer = showUpgradeOffer
        Me.LinkedMembers = If(linkedMembers, Array.Empty(Of ManagerMyDeviceItem)())
        Me.UnlinkedPeers = If(unlinkedPeers, Array.Empty(Of ManagerMyDeviceItem)())
        Me.OwnDeviceId = If(ownDeviceId, String.Empty)
        Me.IsFallenOut = isFallenOut
        Me.ViewerAccountMismatch = viewerAccountMismatch
        Me.ShowRelinkNote = If(showRelinkNote.HasValue, showRelinkNote.Value, isFallenOut)
    End Sub

    Friend ReadOnly Property Configured As Boolean
    Friend ReadOnly Property IsCircleActive As Boolean
    Friend ReadOnly Property AccessMode As RemoteControlAccessMode
    Friend ReadOnly Property ServerOffersCircle As Boolean
    Friend ReadOnly Property ServerNeedsUpdate As Boolean
    Friend ReadOnly Property ShowUpgradeOffer As Boolean
    Friend ReadOnly Property LinkedMembers As IReadOnlyList(Of ManagerMyDeviceItem)
    Friend ReadOnly Property UnlinkedPeers As IReadOnlyList(Of ManagerMyDeviceItem)
    Friend ReadOnly Property OwnDeviceId As String
    Friend ReadOnly Property IsFallenOut As Boolean
    Friend ReadOnly Property ViewerAccountMismatch As Boolean
    Friend ReadOnly Property ShowRelinkNote As Boolean

End Class

''' <summary>Quiet notice raised when circle peers join or a same-PC sibling joins over the local pipe.</summary>
Friend NotInheritable Class ManagerJoinNotice

    Friend Sub New(elementId As String,
                   text As String,
                   actionElementId As String,
                   actionCaption As String,
                   targetDeviceId As String,
                   isSamePc As Boolean,
                   Optional targetDeviceName As String = "")
        Me.ElementId = If(elementId, String.Empty)
        Me.Text = If(text, String.Empty)
        Me.ActionElementId = If(actionElementId, String.Empty)
        Me.ActionCaption = If(actionCaption, String.Empty)
        Me.TargetDeviceId = If(targetDeviceId, String.Empty)
        Me.IsSamePc = isSamePc
        Me.TargetDeviceName = If(targetDeviceName, String.Empty)
    End Sub

    Friend ReadOnly Property ElementId As String
    Friend ReadOnly Property Text As String
    Friend ReadOnly Property ActionElementId As String
    Friend ReadOnly Property ActionCaption As String
    Friend ReadOnly Property TargetDeviceId As String
    Friend ReadOnly Property IsSamePc As Boolean
    Friend ReadOnly Property TargetDeviceName As String

End Class

''' <summary>Pure classifier mapping directory snapshots and circle state to Share Manager "My devices" rows.</summary>
Friend NotInheritable Class ManagerCircleModel

    Private Sub New()
    End Sub

    Friend Shared Function ClassifySnapshot(configured As Boolean,
                                            isOnline As Boolean,
                                            snapshot As ExchangeDirectorySnapshot,
                                            ownDeviceId As String,
                                            localState As ExchangeCircleState,
                                            scopeBytes As Byte(),
                                            trustStore As IExchangeSealedTrustStore,
                                            serverOffersCircle As Boolean,
                                            accessMode As RemoteControlAccessMode,
                                            Optional viewerAccountMismatch As Boolean = False,
                                            Optional stoppedForRemoved As Boolean = False) As ManagerMyDevicesSnapshot
        Dim linked As New List(Of ManagerMyDeviceItem)()
        Dim unlinked As New List(Of ManagerMyDeviceItem)()
        Dim isCircleActive As Boolean = (localState IsNot Nothing)

        If configured AndAlso snapshot IsNot Nothing Then
            Dim classified As IReadOnlyList(Of ExchangeKitMyDevice) = ExchangeKitClient.ClassifyMyDevices(
                snapshot, ownDeviceId, localState, scopeBytes, trustStore, serverInboxAvailable:=True)
            Dim recById As New Dictionary(Of String, ExchangeDeviceRecord)(StringComparer.Ordinal)
            For Each r As ExchangeDeviceRecord In snapshot.Devices
                If r IsNot Nothing AndAlso Not String.IsNullOrEmpty(r.DeviceId) Then
                    recById(r.DeviceId) = r
                End If
            Next

            For Each d As ExchangeKitMyDevice In classified
                If d Is Nothing OrElse d.IsThisDevice Then Continue For
                Dim rec As ExchangeDeviceRecord = Nothing
                recById.TryGetValue(d.DeviceId, rec)
                Dim lastSeen As String = If(rec Is Nothing, String.Empty, rec.LastSeen)
                Dim offersCommand As Boolean = rec IsNot Nothing AndAlso rec.HasCapability(ExchangeCommandDeclaration.Capability)
                Dim declaresCircle As Boolean = rec IsNot Nothing AndAlso rec.HasCapability(ExchangeCircleConstants.CapabilityCircle)
                Dim isVerifiedCurrent As Boolean = (d.Status = ExchangeKitMyDeviceStatus.LinkedMember)
                Dim isLinkedInGroup As Boolean = isVerifiedCurrent OrElse (d.Status = ExchangeKitMyDeviceStatus.PendingSecretUpdate)
                Dim primaryResId As String = If(isVerifiedCurrent, FindPrimaryOfferedResourceId(snapshot, d.DeviceId), String.Empty)
                Dim hasStorage As Boolean = primaryResId.Length > 0
                Dim offeredFolderCount As Integer = 0
                Dim offeredDriveCount As Integer = 0
                If isVerifiedCurrent Then
                    CountOfferedResources(snapshot, d.DeviceId, offeredFolderCount, offeredDriveCount)
                End If

                Dim item As New ManagerMyDeviceItem(
                    d.DeviceId, d.Name, d.Product, d.Presence, lastSeen,
                    d.Status, d.CircleEpoch, hasStorage, primaryResId, offersCommand, declaresCircle,
                    offeredFolderCount, offeredDriveCount,
                    inOwnCircleWithoutCapability:=d.InOwnCircleWithoutCapability)
                If isLinkedInGroup Then
                    linked.Add(item)
                Else
                    unlinked.Add(item)
                End If
            Next
        End If

        linked.Sort(AddressOf CompareItems)
        unlinked.Sort(AddressOf CompareItems)

        Dim serverNeedsUpdate As Boolean = configured AndAlso isOnline AndAlso Not serverOffersCircle
        Dim showUpgradeOffer As Boolean = configured AndAlso
                                          accessMode = RemoteControlAccessMode.Strict AndAlso
                                          Not isCircleActive AndAlso
                                          Not serverNeedsUpdate
        Dim fallenCheck As ExchangeCircleFallenOutCheck =
            If(configured AndAlso isOnline AndAlso isCircleActive,
               ExchangeCircleLocalRepair.CheckFallenOut(localState, scopeBytes, snapshot, ownDeviceId, trustStore),
               New ExchangeCircleFallenOutCheck(False, 0UI, 0UI, 0, False, True))

        Return New ManagerMyDevicesSnapshot(
            configured, isCircleActive, accessMode, serverOffersCircle, serverNeedsUpdate, showUpgradeOffer,
            linked.AsReadOnly(), unlinked.AsReadOnly(), If(ownDeviceId, String.Empty),
            isFallenOut:=fallenCheck.IsFallenOut, viewerAccountMismatch:=viewerAccountMismatch,
            showRelinkNote:=fallenCheck.ShowRelinkNote OrElse stoppedForRemoved)
    End Function

    Private Shared Sub CountOfferedResources(snapshot As ExchangeDirectorySnapshot, deviceId As String,
                                             ByRef folderCount As Integer, ByRef driveCount As Integer)
        folderCount = 0
        driveCount = 0
        If snapshot Is Nothing OrElse snapshot.Resources Is Nothing OrElse String.IsNullOrEmpty(deviceId) Then Return
        For Each r As ExchangeResourceRecord In snapshot.Resources
            If r Is Nothing OrElse Not String.Equals(r.DeviceId, deviceId, StringComparison.Ordinal) Then Continue For
            If Not r.IsSupportedKind OrElse Not r.CanAuthorize Then Continue For
            If r.IsDrive Then
                driveCount += 1
            Else
                folderCount += 1
            End If
        Next
    End Sub

    Private Shared Function FindPrimaryOfferedResourceId(snapshot As ExchangeDirectorySnapshot, deviceId As String) As String
        If snapshot Is Nothing OrElse snapshot.Resources Is Nothing OrElse String.IsNullOrEmpty(deviceId) Then Return String.Empty
        Dim bestOnline As String = String.Empty
        Dim bestAny As String = String.Empty
        For Each r As ExchangeResourceRecord In snapshot.Resources
            If r Is Nothing OrElse Not String.Equals(r.DeviceId, deviceId, StringComparison.Ordinal) Then Continue For
            If Not r.IsSupportedKind OrElse Not r.CanAuthorize Then Continue For
            If bestAny.Length = 0 Then bestAny = r.ResourceId
            If String.Equals(r.Presence, ExchangeWire.PresenceOnline, StringComparison.Ordinal) Then
                bestOnline = r.ResourceId
                Exit For
            End If
        Next
        Return If(bestOnline.Length > 0, bestOnline, bestAny)
    End Function

    Private Shared Function CompareItems(a As ManagerMyDeviceItem, b As ManagerMyDeviceItem) As Integer
        Dim cmp As Integer = StringComparer.CurrentCultureIgnoreCase.Compare(a.DeviceName, b.DeviceName)
        If cmp <> 0 Then Return cmp
        Return StringComparer.Ordinal.Compare(a.DeviceId, b.DeviceId)
    End Function

End Class

''' <summary>Tracks seen linked members and coalesces quiet join notices (WINDOW.md 0.29 section 4a).</summary>
Friend NotInheritable Class ManagerJoinNoticeCoalescer

    Private ReadOnly _gate As New Object()
    Private ReadOnly _seen As New HashSet(Of String)(StringComparer.Ordinal)
    Private _circleId As String = String.Empty
    Private _seeded As Boolean

    ''' <summary>First observation seeds known device IDs silently (including unverified same-circle records);
    ''' later newly verified members emit one quiet notice (words by computer count; Remove for 1 record, Show for 2+).</summary>
    Friend Function Observe(linkedMembers As IReadOnlyList(Of ManagerMyDeviceItem),
                            Optional knownMemberIds As IEnumerable(Of String) = Nothing,
                            Optional circleId As String = "",
                            Optional knownStore As IExchangeCircleKnownMembersStore = Nothing,
                            Optional sameCircleMemberIds As IEnumerable(Of String) = Nothing,
                            Optional removedMemberIds As IEnumerable(Of String) = Nothing,
                            Optional ownComputerName As String = "") As ManagerJoinNotice
        Dim current As New List(Of ManagerMyDeviceItem)()
        If linkedMembers IsNot Nothing Then
            For Each m As ManagerMyDeviceItem In linkedMembers
                If m IsNot Nothing AndAlso Not String.IsNullOrEmpty(m.DeviceId) Then current.Add(m)
            Next
        End If
        Dim removedSet As New HashSet(Of String)(StringComparer.Ordinal)
        If removedMemberIds IsNot Nothing Then
            For Each id As String In removedMemberIds
                If Not String.IsNullOrEmpty(id) Then removedSet.Add(id)
            Next
        End If
        Dim hasSameCircleSnapshot As Boolean = (sameCircleMemberIds IsNot Nothing)
        Dim presentSet As New HashSet(Of String)(StringComparer.Ordinal)
        If hasSameCircleSnapshot Then
            For Each id As String In sameCircleMemberIds
                If Not String.IsNullOrEmpty(id) AndAlso Not removedSet.Contains(id) Then presentSet.Add(id)
            Next
        End If
        For Each m As ManagerMyDeviceItem In current
            If Not removedSet.Contains(m.DeviceId) Then presentSet.Add(m.DeviceId)
        Next

        Dim ownComputer As String = MyDevicesListModel.ComputerName(If(ownComputerName, String.Empty))
        Dim added As New List(Of ManagerMyDeviceItem)()
        SyncLock _gate
            If Not String.IsNullOrEmpty(circleId) AndAlso Not String.IsNullOrEmpty(_circleId) AndAlso
               Not String.Equals(_circleId, circleId, StringComparison.Ordinal) Then
                _seen.Clear()
                _seeded = False
            End If
            If Not String.IsNullOrEmpty(circleId) Then _circleId = circleId
            Dim hasPersisted As Boolean = (knownStore IsNot Nothing AndAlso Not String.IsNullOrEmpty(circleId) AndAlso knownStore.HasMemory(circleId))
            If (knownStore IsNot Nothing AndAlso Not String.IsNullOrEmpty(circleId) AndAlso Not hasPersisted) OrElse
               (knownStore Is Nothing AndAlso Not _seeded) Then
                _seen.Clear()
                If knownMemberIds IsNot Nothing Then
                    For Each id As String In knownMemberIds
                        If Not String.IsNullOrEmpty(id) AndAlso Not removedSet.Contains(id) Then _seen.Add(id)
                    Next
                End If
                If sameCircleMemberIds IsNot Nothing Then
                    For Each id As String In sameCircleMemberIds
                        If Not String.IsNullOrEmpty(id) AndAlso Not removedSet.Contains(id) Then _seen.Add(id)
                    Next
                End If
                For Each m As ManagerMyDeviceItem In current
                    If Not removedSet.Contains(m.DeviceId) Then _seen.Add(m.DeviceId)
                Next
                _seeded = True
                If knownStore IsNot Nothing AndAlso Not String.IsNullOrEmpty(circleId) Then
                    knownStore.Save(circleId, _seen)
                End If
                Return Nothing
            End If

            If Not _seeded Then
                _seen.Clear()
                For Each id As String In knownStore.Load(circleId)
                    If Not String.IsNullOrEmpty(id) Then _seen.Add(id)
                Next
                _seeded = True
            End If

            Dim changed As Boolean = False
            For Each rId As String In removedSet
                If _seen.Remove(rId) Then changed = True
            Next
            If hasSameCircleSnapshot Then
                Dim gone As New List(Of String)()
                For Each id As String In _seen
                    If Not presentSet.Contains(id) Then gone.Add(id)
                Next
                For Each id As String In gone
                    If _seen.Remove(id) Then changed = True
                Next
            End If
            If knownStore Is Nothing AndAlso knownMemberIds IsNot Nothing Then
                For Each id As String In knownMemberIds
                    If Not String.IsNullOrEmpty(id) AndAlso Not removedSet.Contains(id) Then _seen.Add(id)
                Next
            End If
            For Each m As ManagerMyDeviceItem In current
                If removedSet.Contains(m.DeviceId) Then Continue For
                If m.Status = ExchangeKitMyDeviceStatus.PendingSecretUpdate Then
                    If _seen.Add(m.DeviceId) Then changed = True
                ElseIf _seen.Add(m.DeviceId) Then
                    changed = True
                    Dim memberComputer As String = MyDevicesListModel.ComputerName(m.DeviceName)
                    Dim isOwnComputer As Boolean = ownComputer.Length > 0 AndAlso
                                                   memberComputer.Length > 0 AndAlso
                                                   String.Equals(memberComputer, ownComputer, StringComparison.OrdinalIgnoreCase)
                    If Not isOwnComputer Then
                        added.Add(m)
                    End If
                End If
            Next
            If changed AndAlso knownStore IsNot Nothing AndAlso Not String.IsNullOrEmpty(circleId) Then
                knownStore.Save(circleId, _seen)
            End If
        End SyncLock

        If added.Count = 0 Then Return Nothing

        Dim computerByKey As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        For Each m As ManagerMyDeviceItem In added
            Dim rawTitle As String = MyDevicesListModel.ComputerName(m.DeviceName)
            Dim groupKey As String = If(rawTitle.Length > 0, rawTitle, ChrW(0) & m.DeviceId)
            Dim displayTitle As String = If(rawTitle.Length > 0, rawTitle, m.DisplayLabel())
            If Not computerByKey.ContainsKey(groupKey) Then
                computerByKey(groupKey) = displayTitle
            End If
        Next
        Dim computerTitles As New List(Of String)(computerByKey.Values)
        computerTitles.Sort(StringComparer.CurrentCultureIgnoreCase)

        Dim elementId As String
        Dim text As String
        If computerTitles.Count = 1 Then
            elementId = ExternalControlElementIds.NoticeDeviceAdded
            text = ExternalControlWords.TextF(ExternalControlKeys.NoticeDeviceAdded, Localization.LtrValue(computerTitles(0)))
        Else
            elementId = ExternalControlElementIds.NoticeDevicesAdded
            Dim names As String = String.Join(", ", computerTitles.Select(Function(t) Localization.LtrValue(t)))
            text = ExternalControlWords.TextF(ExternalControlKeys.NoticeDevicesAdded, computerTitles.Count) & Environment.NewLine & names
        End If

        If added.Count = 1 Then
            Dim item As ManagerMyDeviceItem = added(0)
            Dim targetName As String = If(String.IsNullOrWhiteSpace(item.DeviceName), item.DisplayLabel(), item.DeviceName.Trim())
            Return New ManagerJoinNotice(
                elementId,
                text,
                ExternalControlElementIds.NoticeDeviceAddedRemove,
                ExternalControlWords.Text(ExternalControlKeys.NoticeDeviceAddedRemove),
                item.DeviceId,
                isSamePc:=False,
                targetDeviceName:=targetName)
        End If

        Return New ManagerJoinNotice(
            elementId,
            text,
            ExternalControlElementIds.NoticeDevicesAddedShow,
            ExternalControlWords.Text(ExternalControlKeys.NoticeDevicesAddedShow),
            String.Empty,
            isSamePc:=False)
    End Function

    Friend Sub Forget(deviceId As String)
        If String.IsNullOrEmpty(deviceId) Then Return
        SyncLock _gate
            _seen.Remove(deviceId)
        End SyncLock
    End Sub

    Friend Sub Reset()
        SyncLock _gate
            _seen.Clear()
            _circleId = String.Empty
            _seeded = False
        End SyncLock
    End Sub

    ''' <summary>Quiet notice raised when a sibling program on this PC joins over the local handover pipe.</summary>
    Friend Shared Function BuildSamePcJoinedNotice(programName As String, siblingDeviceId As String) As ManagerJoinNotice
        Dim shown As String = If(String.IsNullOrWhiteSpace(programName), ProductNames.Compact, programName.Trim())
        Return New ManagerJoinNotice(
            ExternalControlElementIds.NoticeSamePcJoined,
            ExternalControlWords.TextF(ExternalControlKeys.NoticeSamePcJoined, shown),
            ExternalControlElementIds.NoticeSamePcUndo,
            ExternalControlWords.Text(ExternalControlKeys.NoticeSamePcUndo),
            If(siblingDeviceId, String.Empty),
            isSamePc:=True)
    End Function

End Class
