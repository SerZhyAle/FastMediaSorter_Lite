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
                   declaresCircle As Boolean)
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

    ''' <summary>Presence line using WINDOW.md section 6 words (online, offline-since, or last-seen).</summary>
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
                   ownDeviceId As String)
        Me.Configured = configured
        Me.IsCircleActive = isCircleActive
        Me.AccessMode = accessMode
        Me.ServerOffersCircle = serverOffersCircle
        Me.ServerNeedsUpdate = serverNeedsUpdate
        Me.ShowUpgradeOffer = showUpgradeOffer
        Me.LinkedMembers = If(linkedMembers, Array.Empty(Of ManagerMyDeviceItem)())
        Me.UnlinkedPeers = If(unlinkedPeers, Array.Empty(Of ManagerMyDeviceItem)())
        Me.OwnDeviceId = If(ownDeviceId, String.Empty)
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

End Class

''' <summary>Quiet notice raised when circle peers join or a same-PC sibling joins over the local pipe.</summary>
Friend NotInheritable Class ManagerJoinNotice

    Friend Sub New(elementId As String,
                   text As String,
                   actionElementId As String,
                   actionCaption As String,
                   targetDeviceId As String,
                   isSamePc As Boolean)
        Me.ElementId = If(elementId, String.Empty)
        Me.Text = If(text, String.Empty)
        Me.ActionElementId = If(actionElementId, String.Empty)
        Me.ActionCaption = If(actionCaption, String.Empty)
        Me.TargetDeviceId = If(targetDeviceId, String.Empty)
        Me.IsSamePc = isSamePc
    End Sub

    Friend ReadOnly Property ElementId As String
    Friend ReadOnly Property Text As String
    Friend ReadOnly Property ActionElementId As String
    Friend ReadOnly Property ActionCaption As String
    Friend ReadOnly Property TargetDeviceId As String
    Friend ReadOnly Property IsSamePc As Boolean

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
                                            accessMode As RemoteControlAccessMode) As ManagerMyDevicesSnapshot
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
                Dim primaryResId As String = FindPrimaryOfferedResourceId(snapshot, d.DeviceId)
                Dim hasStorage As Boolean = primaryResId.Length > 0

                Dim item As New ManagerMyDeviceItem(
                    d.DeviceId, d.Name, d.Product, d.Presence, lastSeen,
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

        Dim serverNeedsUpdate As Boolean = configured AndAlso isOnline AndAlso Not serverOffersCircle
        Dim showUpgradeOffer As Boolean = configured AndAlso
                                          accessMode = RemoteControlAccessMode.Strict AndAlso
                                          Not isCircleActive AndAlso
                                          Not serverNeedsUpdate

        Return New ManagerMyDevicesSnapshot(
            configured, isCircleActive, accessMode, serverOffersCircle, serverNeedsUpdate, showUpgradeOffer,
            linked.AsReadOnly(), unlinked.AsReadOnly(), If(ownDeviceId, String.Empty))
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
    Private _seeded As Boolean

    ''' <summary>First observation seeds known device IDs silently; later newly verified members emit one quiet notice
    ''' (notice-device-added with Remove, or coalesced notice-devices-added).</summary>
    Friend Function Observe(linkedMembers As IReadOnlyList(Of ManagerMyDeviceItem)) As ManagerJoinNotice
        Dim current As New List(Of ManagerMyDeviceItem)()
        If linkedMembers IsNot Nothing Then
            For Each m As ManagerMyDeviceItem In linkedMembers
                If m IsNot Nothing AndAlso Not String.IsNullOrEmpty(m.DeviceId) Then current.Add(m)
            Next
        End If

        Dim added As New List(Of ManagerMyDeviceItem)()
        SyncLock _gate
            If Not _seeded Then
                For Each m As ManagerMyDeviceItem In current
                    _seen.Add(m.DeviceId)
                Next
                _seeded = True
                Return Nothing
            End If
            Dim currentIds As New HashSet(Of String)(StringComparer.Ordinal)
            For Each m As ManagerMyDeviceItem In current
                currentIds.Add(m.DeviceId)
                If _seen.Add(m.DeviceId) Then added.Add(m)
            Next
            _seen.IntersectWith(currentIds)
        End SyncLock

        If added.Count = 0 Then Return Nothing
        If added.Count = 1 Then
            Dim item As ManagerMyDeviceItem = added(0)
            Dim label As String = If(String.IsNullOrWhiteSpace(item.DeviceName), item.DisplayLabel(), item.DeviceName.Trim())
            Return New ManagerJoinNotice(
                ExternalControlElementIds.NoticeDeviceAdded,
                ExternalControlWords.TextF(ExternalControlKeys.NoticeDeviceAdded, label),
                ExternalControlElementIds.NoticeDeviceAddedRemove,
                ExternalControlWords.Text(ExternalControlKeys.NoticeDeviceAddedRemove),
                item.DeviceId,
                isSamePc:=False)
        End If

        Return New ManagerJoinNotice(
            ExternalControlElementIds.NoticeDevicesAdded,
            ExternalControlWords.TextF(ExternalControlKeys.NoticeDevicesAdded, added.Count),
            String.Empty,
            String.Empty,
            String.Empty,
            isSamePc:=False)
    End Function

    Friend Sub Reset()
        SyncLock _gate
            _seen.Clear()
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
