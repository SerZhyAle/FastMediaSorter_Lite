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
                   declaresCircle As Boolean)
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
        Dim p As ExternalControlPresence = ExternalControlModel.PresenceOf(IsOnline, LastSeen)
        If p.IsOnline Then Return ExternalControlWords.Text(ExternalControlKeys.Online)
        If p.OfflineSince.HasValue Then
            Dim key As String = If(OffersCommand, ExternalControlKeys.OfflineSince, ExternalControlKeys.LastSeen)
            Return ExternalControlWords.TextF(key, p.OfflineSince.Value.ToLocalTime().ToString("g", CultureInfo.CurrentCulture))
        End If
        Return Localization.T("не в сети")
    End Function

End Class

''' <summary>Immutable snapshot consumed by the viewer's "My devices" group on DevicesPage.</summary>
Friend NotInheritable Class ViewerMyDevicesSnapshot

    Friend Shared ReadOnly Empty As New ViewerMyDevicesSnapshot(
        0, False, RemoteControlAccessMode.Strict, False, False,
        Array.Empty(Of ViewerMyDeviceItem)(), Array.Empty(Of ViewerMyDeviceItem)(), String.Empty)

    Friend Sub New(entriesCount As Integer,
                   anyCircleActive As Boolean,
                   accessMode As RemoteControlAccessMode,
                   serverNeedsUpdate As Boolean,
                   showUpgradeOffer As Boolean,
                   linkedMembers As IReadOnlyList(Of ViewerMyDeviceItem),
                   unlinkedPeers As IReadOnlyList(Of ViewerMyDeviceItem),
                   primaryEntryId As String)
        Me.EntriesCount = entriesCount
        Me.AnyCircleActive = anyCircleActive
        Me.AccessMode = accessMode
        Me.ServerNeedsUpdate = serverNeedsUpdate
        Me.ShowUpgradeOffer = showUpgradeOffer
        Me.LinkedMembers = If(linkedMembers, Array.Empty(Of ViewerMyDeviceItem)())
        Me.UnlinkedPeers = If(unlinkedPeers, Array.Empty(Of ViewerMyDeviceItem)())
        Me.PrimaryEntryId = If(primaryEntryId, String.Empty)
    End Sub

    Friend ReadOnly Property EntriesCount As Integer
    Friend ReadOnly Property AnyCircleActive As Boolean
    Friend ReadOnly Property AccessMode As RemoteControlAccessMode
    Friend ReadOnly Property ServerNeedsUpdate As Boolean
    Friend ReadOnly Property ShowUpgradeOffer As Boolean
    Friend ReadOnly Property LinkedMembers As IReadOnlyList(Of ViewerMyDeviceItem)
    Friend ReadOnly Property UnlinkedPeers As IReadOnlyList(Of ViewerMyDeviceItem)
    Friend ReadOnly Property PrimaryEntryId As String

End Class

''' <summary>Quiet notice raised when circle peers join or a same-PC sibling joins automatically.</summary>
Friend NotInheritable Class ViewerJoinNotice

    Friend Sub New(elementId As String,
                   text As String,
                   actionElementId As String,
                   actionCaption As String,
                   entryId As String,
                   targetDeviceId As String,
                   isSamePc As Boolean)
        Me.ElementId = If(elementId, String.Empty)
        Me.Text = If(text, String.Empty)
        Me.ActionElementId = If(actionElementId, String.Empty)
        Me.ActionCaption = If(actionCaption, String.Empty)
        Me.EntryId = If(entryId, String.Empty)
        Me.TargetDeviceId = If(targetDeviceId, String.Empty)
        Me.IsSamePc = isSamePc
    End Sub

    Friend ReadOnly Property ElementId As String
    Friend ReadOnly Property Text As String
    Friend ReadOnly Property ActionElementId As String
    Friend ReadOnly Property ActionCaption As String
    Friend ReadOnly Property EntryId As String
    Friend ReadOnly Property TargetDeviceId As String
    Friend ReadOnly Property IsSamePc As Boolean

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
                                            accessMode As RemoteControlAccessMode) As ViewerMyDevicesSnapshot
        Dim linked As New List(Of ViewerMyDeviceItem)()
        Dim unlinked As New List(Of ViewerMyDeviceItem)()
        Dim isCircleActive As Boolean = (localState IsNot Nothing)

        If snapshot IsNot Nothing Then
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
                Dim primaryResId As String = FindPrimaryOfferedResourceId(snapshot, d.DeviceId)
                Dim hasStorage As Boolean = primaryResId.Length > 0

                Dim item As New ViewerMyDeviceItem(
                    entryId, d.DeviceId, d.Name, d.Product, d.Presence, lastSeen,
                    d.Status, d.CircleEpoch, hasStorage, primaryResId, offersCommand, declaresCircle)
                If d.Status = ExchangeKitMyDeviceStatus.LinkedMember Then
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

        Return New ViewerMyDevicesSnapshot(
            1, isCircleActive, accessMode, serverNeedsUpdate, showUpgradeOffer,
            linked.AsReadOnly(), unlinked.AsReadOnly(), If(entryId, String.Empty))
    End Function

    Friend Shared Function MergeSnapshots(entriesCount As Integer,
                                          accessMode As RemoteControlAccessMode,
                                          perEntry As IEnumerable(Of ViewerMyDevicesSnapshot)) As ViewerMyDevicesSnapshot
        If entriesCount <= 0 OrElse perEntry Is Nothing Then
            Return New ViewerMyDevicesSnapshot(
                Math.Max(0, entriesCount), False, accessMode, False, False,
                Array.Empty(Of ViewerMyDeviceItem)(), Array.Empty(Of ViewerMyDeviceItem)(), String.Empty)
        End If
        Dim list As List(Of ViewerMyDevicesSnapshot) = perEntry.Where(Function(s) s IsNot Nothing).ToList()
        If list.Count = 0 Then
            Return New ViewerMyDevicesSnapshot(
                entriesCount, False, accessMode, False, False,
                Array.Empty(Of ViewerMyDeviceItem)(), Array.Empty(Of ViewerMyDeviceItem)(), String.Empty)
        End If

        Dim anyActive As Boolean = list.Any(Function(s) s.AnyCircleActive)
        Dim serverNeedsUpdate As Boolean = list.Any(Function(s) s.ServerNeedsUpdate)
        Dim showUpgrade As Boolean = (accessMode = RemoteControlAccessMode.Strict) AndAlso
                                     (Not anyActive) AndAlso
                                     list.Any(Function(s) s.ShowUpgradeOffer)
        Dim linked As New List(Of ViewerMyDeviceItem)()
        Dim unlinked As New List(Of ViewerMyDeviceItem)()
        Dim primaryEntry As String = String.Empty
        For Each s As ViewerMyDevicesSnapshot In list
            If primaryEntry.Length = 0 AndAlso s.PrimaryEntryId.Length > 0 Then primaryEntry = s.PrimaryEntryId
            linked.AddRange(s.LinkedMembers)
            unlinked.AddRange(s.UnlinkedPeers)
        Next
        linked.Sort(AddressOf CompareItems)
        unlinked.Sort(AddressOf CompareItems)

        Return New ViewerMyDevicesSnapshot(
            entriesCount, anyActive, accessMode, serverNeedsUpdate, showUpgrade,
            linked.AsReadOnly(), unlinked.AsReadOnly(), primaryEntry)
    End Function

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

    ''' <summary>First observation for an entry seeds the known set silently; subsequent newly verified members emit
    ''' one quiet notice (`notice-device-added` with Remove, or coalesced `notice-devices-added`).</summary>
    Friend Function Observe(entryId As String, linkedMembers As IReadOnlyList(Of ViewerMyDeviceItem)) As ViewerJoinNotice
        If String.IsNullOrEmpty(entryId) Then Return Nothing
        Dim current As New List(Of ViewerMyDeviceItem)()
        If linkedMembers IsNot Nothing Then
            For Each m As ViewerMyDeviceItem In linkedMembers
                If m IsNot Nothing AndAlso Not String.IsNullOrEmpty(m.DeviceId) Then current.Add(m)
            Next
        End If
        Dim added As New List(Of ViewerMyDeviceItem)()
        SyncLock _gate
            Dim seen As HashSet(Of String) = Nothing
            If Not _seenByEntry.TryGetValue(entryId, seen) Then
                seen = New HashSet(Of String)(StringComparer.Ordinal)
                For Each m As ViewerMyDeviceItem In current
                    seen.Add(m.DeviceId)
                Next
                _seenByEntry(entryId) = seen
                Return Nothing
            End If
            Dim currentIds As New HashSet(Of String)(StringComparer.Ordinal)
            For Each m As ViewerMyDeviceItem In current
                currentIds.Add(m.DeviceId)
                If seen.Add(m.DeviceId) Then added.Add(m)
            Next
            seen.IntersectWith(currentIds)
        End SyncLock

        If added.Count = 0 Then Return Nothing
        If added.Count = 1 Then
            Dim item As ViewerMyDeviceItem = added(0)
            Dim label As String = If(String.IsNullOrWhiteSpace(item.DeviceName), item.DisplayLabel(), item.DeviceName.Trim())
            Return New ViewerJoinNotice(
                ExternalControlElementIds.NoticeDeviceAdded,
                ExternalControlWords.TextF(ExternalControlKeys.NoticeDeviceAdded, label),
                ExternalControlElementIds.NoticeDeviceAddedRemove,
                ExternalControlWords.Text(ExternalControlKeys.NoticeDeviceAddedRemove),
                entryId,
                item.DeviceId,
                isSamePc:=False)
        End If

        Return New ViewerJoinNotice(
            ExternalControlElementIds.NoticeDevicesAdded,
            ExternalControlWords.TextF(ExternalControlKeys.NoticeDevicesAdded, added.Count),
            String.Empty,
            String.Empty,
            entryId,
            String.Empty,
            isSamePc:=False)
    End Function

    Friend Sub Reset(entryId As String)
        If String.IsNullOrEmpty(entryId) Then Return
        SyncLock _gate
            _seenByEntry.Remove(entryId)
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
