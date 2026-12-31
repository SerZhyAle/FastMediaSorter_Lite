#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq

' FMSWIN-1318 (DEVICE-EXCHANGE 1.43 P6; REMOTE-CONTROL 0.29 rules 32, 35; WINDOW.md 0.29 sections 3 and 4a):
' Pure read model, join-notice coalescer, and personal-mode folder policy for the modern viewer's "My devices" surface.
' Whole-file "#If Not NETFRAMEWORK": net48 x86 fallback untouched. Zero WinForms/WPF, zero I/O, zero secrets.

''' <summary>One non-self account device rendered in the viewer's "My devices" surface.</summary>
Friend NotInheritable Class ViewerMyDeviceItem

    Friend Sub New(entryId As String,
                   deviceId As String,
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
        Me.EntryId = If(entryId, String.Empty)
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

    Friend ReadOnly Property EntryId As String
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

    ''' <summary>Presence line using WINDOW.md section 6 words (`online`, `offline-since`, or `last-seen`).</summary>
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

''' <summary>Immutable snapshot consumed by the viewer's "My devices" group on DevicesPage.</summary>
Friend NotInheritable Class ViewerMyDevicesSnapshot

    Friend Shared ReadOnly Empty As New ViewerMyDevicesSnapshot(
        0, False, RemoteControlAccessMode.Strict, False, False,
        Array.Empty(Of ViewerMyDeviceItem)(), Array.Empty(Of ViewerMyDeviceItem)(), String.Empty, String.Empty)

    Friend Sub New(entriesCount As Integer,
                   anyCircleActive As Boolean,
                   accessMode As RemoteControlAccessMode,
                   serverNeedsUpdate As Boolean,
                   showUpgradeOffer As Boolean,
                   linkedMembers As IReadOnlyList(Of ViewerMyDeviceItem),
                   unlinkedPeers As IReadOnlyList(Of ViewerMyDeviceItem),
                   primaryEntryId As String,
                   Optional ownDeviceName As String = "",
                   Optional isFallenOut As Boolean = False,
                   Optional shareManagerAccountMismatch As Boolean = False,
                   Optional showRelinkNote As Boolean? = Nothing,
                   Optional shareManagerSignedOut As Boolean = False)
        Me.EntriesCount = entriesCount
        Me.AnyCircleActive = anyCircleActive
        Me.AccessMode = accessMode
        Me.ServerNeedsUpdate = serverNeedsUpdate
        Me.ShowUpgradeOffer = showUpgradeOffer
        Me.LinkedMembers = If(linkedMembers, Array.Empty(Of ViewerMyDeviceItem)())
        Me.UnlinkedPeers = If(unlinkedPeers, Array.Empty(Of ViewerMyDeviceItem)())
        Me.PrimaryEntryId = If(primaryEntryId, String.Empty)
        Me.OwnDeviceName = If(ownDeviceName, String.Empty)
        Me.IsFallenOut = isFallenOut
        Me.ShareManagerAccountMismatch = shareManagerAccountMismatch
        Me.ShowRelinkNote = If(showRelinkNote.HasValue, showRelinkNote.Value, isFallenOut)
        Me.ShareManagerSignedOut = shareManagerSignedOut
    End Sub

    Friend ReadOnly Property EntriesCount As Integer
    Friend ReadOnly Property AnyCircleActive As Boolean
    Friend ReadOnly Property AccessMode As RemoteControlAccessMode
    Friend ReadOnly Property ServerNeedsUpdate As Boolean
    Friend ReadOnly Property ShowUpgradeOffer As Boolean
    Friend ReadOnly Property LinkedMembers As IReadOnlyList(Of ViewerMyDeviceItem)
    Friend ReadOnly Property UnlinkedPeers As IReadOnlyList(Of ViewerMyDeviceItem)
    Friend ReadOnly Property PrimaryEntryId As String
    Friend ReadOnly Property OwnDeviceName As String
    Friend ReadOnly Property IsFallenOut As Boolean
    Friend ReadOnly Property ShareManagerAccountMismatch As Boolean
    Friend ReadOnly Property ShowRelinkNote As Boolean
    Friend ReadOnly Property ShareManagerSignedOut As Boolean

End Class

''' <summary>Quiet notice raised when circle peers join or a same-PC sibling joins automatically.</summary>
Friend NotInheritable Class ViewerJoinNotice

    Friend Sub New(elementId As String,
                   text As String,
                   actionElementId As String,
                   actionCaption As String,
                   entryId As String,
                   targetDeviceId As String,
                   isSamePc As Boolean,
                   Optional targetDeviceName As String = "")
        Me.ElementId = If(elementId, String.Empty)
        Me.Text = If(text, String.Empty)
        Me.ActionElementId = If(actionElementId, String.Empty)
        Me.ActionCaption = If(actionCaption, String.Empty)
        Me.EntryId = If(entryId, String.Empty)
        Me.TargetDeviceId = If(targetDeviceId, String.Empty)
        Me.IsSamePc = isSamePc
        Me.TargetDeviceName = If(targetDeviceName, String.Empty)
    End Sub

    Friend ReadOnly Property ElementId As String
    Friend ReadOnly Property Text As String
    Friend ReadOnly Property ActionElementId As String
    Friend ReadOnly Property ActionCaption As String
    Friend ReadOnly Property EntryId As String
    Friend ReadOnly Property TargetDeviceId As String
    Friend ReadOnly Property IsSamePc As Boolean
    Friend ReadOnly Property TargetDeviceName As String

End Class

''' <summary>Pure classifier mapping directory snapshots and circle state to viewer "My devices" rows.</summary>
Friend NotInheritable Class ViewerCircleModel

    Private Sub New()
    End Sub

    Friend Shared Function ClassifySnapshot(entryId As String,
                                            snapshot As ExchangeDirectorySnapshot,
                                            ownDeviceId As String,
                                            localState As ExchangeCircleState,
                                            scopeBytes As Byte(),
                                            trustStore As IExchangeSealedTrustStore,
                                            serverOffersCircle As Boolean,
                                            accessMode As RemoteControlAccessMode,
                                            Optional ownDeviceName As String = "",
                                            Optional isOnline As Boolean = True,
                                            Optional stoppedForRemoved As Boolean = False) As ViewerMyDevicesSnapshot
        Dim linked As New List(Of ViewerMyDeviceItem)()
        Dim unlinked As New List(Of ViewerMyDeviceItem)()
        Dim isCircleActive As Boolean = (localState IsNot Nothing)
        Dim resolvedOwnName As String = If(ownDeviceName, String.Empty).Trim()

        If snapshot IsNot Nothing Then
            Dim classified As IReadOnlyList(Of ExchangeKitMyDevice) = ExchangeKitClient.ClassifyMyDevices(
                snapshot, ownDeviceId, localState, scopeBytes, trustStore, serverInboxAvailable:=True)
            Dim recById As New Dictionary(Of String, ExchangeDeviceRecord)(StringComparer.Ordinal)
            For Each r As ExchangeDeviceRecord In snapshot.Devices
                If r IsNot Nothing AndAlso Not String.IsNullOrEmpty(r.DeviceId) Then
                    recById(r.DeviceId) = r
                End If
            Next
            If resolvedOwnName.Length = 0 AndAlso Not String.IsNullOrEmpty(ownDeviceId) Then
                Dim selfRec As ExchangeDeviceRecord = Nothing
                If recById.TryGetValue(ownDeviceId, selfRec) AndAlso selfRec IsNot Nothing Then
                    resolvedOwnName = If(selfRec.DeviceName, String.Empty).Trim()
                End If
            End If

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

                Dim item As New ViewerMyDeviceItem(
                    entryId, d.DeviceId, d.Name, d.Product, d.Presence, lastSeen,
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

        Dim serverNeedsUpdate As Boolean = Not serverOffersCircle
        Dim showUpgradeOffer As Boolean = (accessMode = RemoteControlAccessMode.Strict) AndAlso
                                          (Not isCircleActive) AndAlso
                                          serverOffersCircle
        Dim fallenCheck As ExchangeCircleFallenOutCheck =
            If(isOnline AndAlso isCircleActive,
               ExchangeCircleLocalRepair.CheckFallenOut(localState, scopeBytes, snapshot, ownDeviceId, trustStore),
               New ExchangeCircleFallenOutCheck(False, 0UI, 0UI, 0, False, True))

        Return New ViewerMyDevicesSnapshot(
            1, isCircleActive, accessMode, serverNeedsUpdate, showUpgradeOffer,
            linked.AsReadOnly(), unlinked.AsReadOnly(), If(entryId, String.Empty), resolvedOwnName,
            isFallenOut:=fallenCheck.IsFallenOut, showRelinkNote:=fallenCheck.ShowRelinkNote OrElse stoppedForRemoved)
    End Function

    Friend Shared Function MergeSnapshots(entriesCount As Integer,
                                          accessMode As RemoteControlAccessMode,
                                          perEntry As IEnumerable(Of ViewerMyDevicesSnapshot),
                                          Optional shareManagerAccountMismatch As Boolean = False,
                                          Optional shareManagerSignedOut As Boolean = False) As ViewerMyDevicesSnapshot
        If entriesCount <= 0 OrElse perEntry Is Nothing Then
            Return New ViewerMyDevicesSnapshot(
                Math.Max(0, entriesCount), False, accessMode, False, False,
                Array.Empty(Of ViewerMyDeviceItem)(), Array.Empty(Of ViewerMyDeviceItem)(), String.Empty, String.Empty,
                shareManagerAccountMismatch:=shareManagerAccountMismatch,
                shareManagerSignedOut:=shareManagerSignedOut)
        End If
        Dim list As List(Of ViewerMyDevicesSnapshot) = perEntry.Where(Function(s) s IsNot Nothing).ToList()
        If list.Count = 0 Then
            Return New ViewerMyDevicesSnapshot(
                entriesCount, False, accessMode, False, False,
                Array.Empty(Of ViewerMyDeviceItem)(), Array.Empty(Of ViewerMyDeviceItem)(), String.Empty, String.Empty,
                shareManagerAccountMismatch:=shareManagerAccountMismatch,
                shareManagerSignedOut:=shareManagerSignedOut)
        End If

        Dim anyActive As Boolean = list.Any(Function(s) s.AnyCircleActive)
        Dim anyFallenOut As Boolean = list.Any(Function(s) s.IsFallenOut)
        Dim anyShowRelinkNote As Boolean = list.Any(Function(s) s.ShowRelinkNote)
        Dim anyMismatch As Boolean = shareManagerAccountMismatch OrElse list.Any(Function(s) s.ShareManagerAccountMismatch)
        Dim anyManagerSignedOut As Boolean = shareManagerSignedOut OrElse list.Any(Function(s) s.ShareManagerSignedOut)
        Dim serverNeedsUpdate As Boolean = list.Any(Function(s) s.ServerNeedsUpdate)
        Dim showUpgrade As Boolean = (accessMode = RemoteControlAccessMode.Strict) AndAlso
                                     (Not anyActive) AndAlso
                                     list.Any(Function(s) s.ShowUpgradeOffer)
        Dim linked As New List(Of ViewerMyDeviceItem)()
        Dim unlinked As New List(Of ViewerMyDeviceItem)()
        Dim primaryEntry As String = String.Empty
        Dim ownName As String = String.Empty
        For Each s As ViewerMyDevicesSnapshot In list
            If primaryEntry.Length = 0 AndAlso s.PrimaryEntryId.Length > 0 Then primaryEntry = s.PrimaryEntryId
            If ownName.Length = 0 AndAlso Not String.IsNullOrWhiteSpace(s.OwnDeviceName) Then ownName = s.OwnDeviceName.Trim()
            linked.AddRange(s.LinkedMembers)
            unlinked.AddRange(s.UnlinkedPeers)
        Next
        linked.Sort(AddressOf CompareItems)
        unlinked.Sort(AddressOf CompareItems)

        Return New ViewerMyDevicesSnapshot(
            entriesCount, anyActive, accessMode, serverNeedsUpdate, showUpgrade,
            linked.AsReadOnly(), unlinked.AsReadOnly(), primaryEntry, ownName,
            isFallenOut:=anyFallenOut, shareManagerAccountMismatch:=anyMismatch, showRelinkNote:=anyShowRelinkNote,
            shareManagerSignedOut:=anyManagerSignedOut)
    End Function

    ''' <summary>Maps a viewer snapshot onto the shared "My devices" list model (REMOTE-CONTROL 0.35, WINDOW.md 0.35 section 4a):
    ''' linked members grouped by computer (this computer first, then by name; programs by name inside), every other record in NotLinked.</summary>
    Friend Shared Function GroupSnapshot(snap As ViewerMyDevicesSnapshot,
                                         Optional thisComputer As String = "") As MyDevicesList(Of ViewerMyDeviceItem)
        Dim items As New List(Of ViewerMyDeviceItem)()
        Dim own As String = If(thisComputer, String.Empty)
        If snap IsNot Nothing Then
            items.AddRange(snap.LinkedMembers)
            items.AddRange(snap.UnlinkedPeers)
            If Not String.IsNullOrWhiteSpace(snap.OwnDeviceName) Then own = snap.OwnDeviceName
        End If
        Return MyDevicesListModel.Build(Of ViewerMyDeviceItem)(
            items,
            Function(i) i.DeviceId,
            Function(i) i.DeviceName,
            Function(i) ExternalControlWords.ProgramDisplayName(i.Product),
            Function(i) i.Status = ExchangeKitMyDeviceStatus.LinkedMember OrElse i.Status = ExchangeKitMyDeviceStatus.PendingSecretUpdate,
            own,
            Function(i) i.IsOnline,
            Function(i) i.LastSeen)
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

    Private Shared Function CompareItems(a As ViewerMyDeviceItem, b As ViewerMyDeviceItem) As Integer
        Dim cmp As Integer = StringComparer.CurrentCultureIgnoreCase.Compare(a.DeviceName, b.DeviceName)
        If cmp <> 0 Then Return cmp
        Return StringComparer.Ordinal.Compare(a.DeviceId, b.DeviceId)
    End Function

End Class

''' <summary>Tracks seen linked members per entry and coalesces join notices (WINDOW.md 0.29 section 4a).</summary>
Friend NotInheritable Class ViewerJoinNoticeCoalescer

    Private ReadOnly _gate As New Object()
    Private ReadOnly _seenByEntry As New Dictionary(Of String, HashSet(Of String))(StringComparer.Ordinal)
    Private ReadOnly _circleIdByEntry As New Dictionary(Of String, String)(StringComparer.Ordinal)

    ''' <summary>First observation for an entry seeds the known set silently (including unverified same-circle records);
    ''' subsequent newly verified members emit one quiet notice (words by computer count; Remove for 1 record, Show for 2+).</summary>
    Friend Function Observe(entryId As String,
                            linkedMembers As IReadOnlyList(Of ViewerMyDeviceItem),
                            Optional knownMemberIds As IEnumerable(Of String) = Nothing,
                            Optional circleId As String = "",
                            Optional knownStore As IExchangeCircleKnownMembersStore = Nothing,
                            Optional sameCircleMemberIds As IEnumerable(Of String) = Nothing,
                            Optional removedMemberIds As IEnumerable(Of String) = Nothing,
                            Optional ownComputerName As String = "") As ViewerJoinNotice
        If String.IsNullOrEmpty(entryId) Then Return Nothing
        Dim current As New List(Of ViewerMyDeviceItem)()
        If linkedMembers IsNot Nothing Then
            For Each m As ViewerMyDeviceItem In linkedMembers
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
        For Each m As ViewerMyDeviceItem In current
            If Not removedSet.Contains(m.DeviceId) Then presentSet.Add(m.DeviceId)
        Next

        Dim ownComputer As String = MyDevicesListModel.ComputerName(If(ownComputerName, String.Empty))
        Dim added As New List(Of ViewerMyDeviceItem)()
        SyncLock _gate
            Dim prevCircleId As String = String.Empty
            If Not String.IsNullOrEmpty(circleId) Then
                If _circleIdByEntry.TryGetValue(entryId, prevCircleId) AndAlso
                   Not String.IsNullOrEmpty(prevCircleId) AndAlso
                   Not String.Equals(prevCircleId, circleId, StringComparison.Ordinal) Then
                    _seenByEntry.Remove(entryId)
                End If
                _circleIdByEntry(entryId) = circleId
            End If
            Dim hasPersisted As Boolean = (knownStore IsNot Nothing AndAlso Not String.IsNullOrEmpty(circleId) AndAlso knownStore.HasMemory(circleId))
            Dim seen As HashSet(Of String) = Nothing
            Dim inMemorySeeded As Boolean = _seenByEntry.TryGetValue(entryId, seen)
            If (knownStore IsNot Nothing AndAlso Not String.IsNullOrEmpty(circleId) AndAlso Not hasPersisted) OrElse
               (knownStore Is Nothing AndAlso Not inMemorySeeded) Then
                seen = New HashSet(Of String)(StringComparer.Ordinal)
                If knownMemberIds IsNot Nothing Then
                    For Each id As String In knownMemberIds
                        If Not String.IsNullOrEmpty(id) AndAlso Not removedSet.Contains(id) Then seen.Add(id)
                    Next
                End If
                If sameCircleMemberIds IsNot Nothing Then
                    For Each id As String In sameCircleMemberIds
                        If Not String.IsNullOrEmpty(id) AndAlso Not removedSet.Contains(id) Then seen.Add(id)
                    Next
                End If
                For Each m As ViewerMyDeviceItem In current
                    If Not removedSet.Contains(m.DeviceId) Then seen.Add(m.DeviceId)
                Next
                _seenByEntry(entryId) = seen
                If knownStore IsNot Nothing AndAlso Not String.IsNullOrEmpty(circleId) Then
                    knownStore.Save(circleId, seen)
                End If
                Return Nothing
            End If

            If Not inMemorySeeded Then
                seen = New HashSet(Of String)(StringComparer.Ordinal)
                For Each id As String In knownStore.Load(circleId)
                    If Not String.IsNullOrEmpty(id) Then seen.Add(id)
                Next
                _seenByEntry(entryId) = seen
            End If

            Dim changed As Boolean = False
            For Each rId As String In removedSet
                If seen.Remove(rId) Then changed = True
            Next
            If hasSameCircleSnapshot Then
                Dim gone As New List(Of String)()
                For Each id As String In seen
                    If Not presentSet.Contains(id) Then gone.Add(id)
                Next
                For Each id As String In gone
                    If seen.Remove(id) Then changed = True
                Next
            End If
            If knownStore Is Nothing AndAlso knownMemberIds IsNot Nothing Then
                For Each id As String In knownMemberIds
                    If Not String.IsNullOrEmpty(id) AndAlso Not removedSet.Contains(id) Then seen.Add(id)
                Next
            End If
            For Each m As ViewerMyDeviceItem In current
                If removedSet.Contains(m.DeviceId) Then Continue For
                If m.Status = ExchangeKitMyDeviceStatus.PendingSecretUpdate Then
                    If seen.Add(m.DeviceId) Then changed = True
                ElseIf seen.Add(m.DeviceId) Then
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
                knownStore.Save(circleId, seen)
            End If
        End SyncLock

        If added.Count = 0 Then Return Nothing

        Dim computerByKey As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        For Each m As ViewerMyDeviceItem In added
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
            Dim item As ViewerMyDeviceItem = added(0)
            Dim targetName As String = If(String.IsNullOrWhiteSpace(item.DeviceName), item.DisplayLabel(), item.DeviceName.Trim())
            Return New ViewerJoinNotice(
                elementId,
                text,
                ExternalControlElementIds.NoticeDeviceAddedRemove,
                ExternalControlWords.Text(ExternalControlKeys.NoticeDeviceAddedRemove),
                entryId,
                item.DeviceId,
                isSamePc:=False,
                targetDeviceName:=targetName)
        End If

        Return New ViewerJoinNotice(
            elementId,
            text,
            ExternalControlElementIds.NoticeDevicesAddedShow,
            ExternalControlWords.Text(ExternalControlKeys.NoticeDevicesAddedShow),
            entryId,
            String.Empty,
            isSamePc:=False)
    End Function

    Friend Sub Forget(entryId As String, deviceId As String)
        If String.IsNullOrEmpty(entryId) OrElse String.IsNullOrEmpty(deviceId) Then Return
        SyncLock _gate
            Dim seen As HashSet(Of String) = Nothing
            If _seenByEntry.TryGetValue(entryId, seen) AndAlso seen IsNot Nothing Then
                seen.Remove(deviceId)
            End If
        End SyncLock
    End Sub

    Friend Sub Reset(entryId As String)
        If String.IsNullOrEmpty(entryId) Then Return
        SyncLock _gate
            _seenByEntry.Remove(entryId)
            _circleIdByEntry.Remove(entryId)
        End SyncLock
    End Sub

    ''' <summary>Quiet notice raised after automatic same-PC sibling join (DEVICE-EXCHANGE 1.43 P6).</summary>
    Friend Shared Function BuildSamePcJoinedNotice(entryId As String, programName As String) As ViewerJoinNotice
        Dim shown As String = If(String.IsNullOrWhiteSpace(programName), ProductNames.Compact, programName.Trim())
        Return New ViewerJoinNotice(
            ExternalControlElementIds.NoticeSamePcJoined,
            ExternalControlWords.TextF(ExternalControlKeys.NoticeSamePcJoined, shown),
            ExternalControlElementIds.NoticeSamePcUndo,
            ExternalControlWords.Text(ExternalControlKeys.NoticeSamePcUndo),
            entryId,
            String.Empty,
            isSamePc:=True)
    End Function

End Class

''' <summary>The buttons and links of the surface when no folder is open.</summary>
<Flags>
Friend Enum ViewerStartActions
    None = 0
    OpenFolder = 1
    OtherComputerFiles = 2
    ShortcutsLink = 4
End Enum

''' <summary>FMSWIN-1460: how the viewer reaches the person's other computers at once. Pure decisions.</summary>
Friend NotInheritable Class ViewerReachPolicy

    Private Sub New()
    End Sub

    ''' <summary>The add command lists the linked computers' folders instead of asking to sign in.</summary>
    Friend Shared Function AddCommandShowsFolders(accessMode As RemoteControlAccessMode, hasActiveCircle As Boolean) As Boolean
        Return accessMode = RemoteControlAccessMode.Personal AndAlso hasActiveCircle
    End Function

    Friend Shared Function StartActions(folderOpen As Boolean, exchangeOn As Boolean) As ViewerStartActions
        If folderOpen Then Return ViewerStartActions.None
        Dim actions As ViewerStartActions = ViewerStartActions.OpenFolder Or ViewerStartActions.ShortcutsLink
        If exchangeOn Then actions = actions Or ViewerStartActions.OtherComputerFiles
        Return actions
    End Function

    ''' <summary>FMSWIN-1495: the modern viewer opens on the empty start screen with buttons and the F1 shortcuts
    ''' link from the very first start, never the legacy full-surface help wall.</summary>
    Friend Shared Function ShowLegacyFirstRunHelpWall(firstRunSetting As String, hasFileArgument As Boolean) As Boolean
        Return False
    End Function

    ''' <summary>FMSWIN-1495: true when a launch with no open folder and no file argument lands on the start screen
    ''' even on a brand-new profile where FirstRun is unset or "1".</summary>
    Friend Shared Function FirstStartShowsStartScreen(hasOpenFolder As Boolean, hasFileArgument As Boolean, firstRunSetting As String) As Boolean
        Return Not hasOpenFolder AndAlso Not hasFileArgument AndAlso Not ShowLegacyFirstRunHelpWall(firstRunSetting, hasFileArgument)
    End Function

End Class

''' <summary>Pure policy deciding when peer folders auto-attach and open without manual confirmation.</summary>
Friend NotInheritable Class ViewerCircleFolderPolicy

    Private Sub New()
    End Sub

    Friend Shared Function ShouldAutoAttachInPersonalMode(accessMode As RemoteControlAccessMode,
                                                          hasActiveCircle As Boolean,
                                                          entryAutoAttach As Boolean) As Boolean
        Return (accessMode = RemoteControlAccessMode.Personal AndAlso hasActiveCircle) OrElse entryAutoAttach
    End Function

    Friend Shared Function ShouldSkipManualAttachConfirm(accessMode As RemoteControlAccessMode,
                                                         hasActiveCircle As Boolean,
                                                         isVerifiedMember As Boolean,
                                                         isPinProtected As Boolean) As Boolean
        Return accessMode = RemoteControlAccessMode.Personal AndAlso
               hasActiveCircle AndAlso
               isVerifiedMember AndAlso
               Not isPinProtected
    End Function

    ''' <summary>Selects online, supported, authorized, non-PIN resources owned by verified linked circle members.</summary>
    Friend Shared Function SelectAutoAttachResourceIds(snapshot As ExchangeDirectorySnapshot,
                                                       ownDeviceId As String,
                                                       localState As ExchangeCircleState,
                                                       scopeBytes As Byte(),
                                                       trustStore As IExchangeSealedTrustStore) As HashSet(Of String)
        Dim ids As New HashSet(Of String)(StringComparer.Ordinal)
        If snapshot Is Nothing OrElse localState Is Nothing OrElse scopeBytes Is Nothing OrElse scopeBytes.Length = 0 Then
            Return ids
        End If
        Dim classified As IReadOnlyList(Of ExchangeKitMyDevice) = ExchangeKitClient.ClassifyMyDevices(
            snapshot, ownDeviceId, localState, scopeBytes, trustStore, serverInboxAvailable:=True)
        Dim verifiedMembers As New HashSet(Of String)(StringComparer.Ordinal)
        For Each d As ExchangeKitMyDevice In classified
            If d IsNot Nothing AndAlso Not d.IsThisDevice AndAlso d.Status = ExchangeKitMyDeviceStatus.LinkedMember Then
                verifiedMembers.Add(d.DeviceId)
            End If
        Next
        If verifiedMembers.Count = 0 Then Return ids

        For Each r As ExchangeResourceRecord In snapshot.Resources
            If r Is Nothing OrElse String.IsNullOrEmpty(r.ResourceId) Then Continue For
            If Not verifiedMembers.Contains(r.DeviceId) Then Continue For
            If Not r.IsSupportedKind OrElse Not r.CanAuthorize OrElse r.IsProtected Then Continue For
            If Not String.Equals(r.Presence, ExchangeWire.PresenceOnline, StringComparison.Ordinal) Then Continue For
            ids.Add(r.ResourceId)
        Next
        Return ids
    End Function

End Class
#End If
