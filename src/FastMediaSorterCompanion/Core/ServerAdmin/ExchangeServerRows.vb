Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>One row of the accounts list on `exchange-accounts`. Carries no password or PIN. FMSWIN-0393 stage 15-A3a.</summary>
Friend NotInheritable Class ExchangeAccountRow
    Friend Property Login As String = ""
    Friend Property Kind As String = "member"
    Friend Property KindText As String = ""
    Friend Property DeviceCount As Integer
    Friend Property Created As DateTime?
    Friend Property CreatedText As String = ""
    Friend Property LimitsText As String = ""
    Friend Property Limits As ExchangeAccountLimits
    Friend Property HasKeptPassword As Boolean
End Class

''' <summary>The four kinds unified into `exchange.devices.list` (structure/sm-server.md 5.1).</summary>
Friend Enum DeviceListKind
    Device = 0
    Resource = 1
    Broadcast = 2
    Clipboard = 3
End Enum

''' <summary>One row of `exchange.devices.list`. Carries no password or PIN. FMSWIN-0393 stage 15-A3a.</summary>
Friend NotInheritable Class ExchangeDeviceListRow
    ''' <summary>kind &amp; "/" &amp; account &amp; "/" &amp; id - stable across refreshes.</summary>
    Friend Property Key As String = ""
    Friend Property Account As String = ""
    Friend Property Kind As DeviceListKind
    Friend Property Name As String = ""
    Friend Property DetailText As String = ""
    Friend Property StateText As String = ""
    Friend Property LastSeen As DateTime?
    Friend Property LastSeenText As String = ""
    ''' <summary>Device id, resource id, broadcast id, or "" for a clipboard row.</summary>
    Friend Property Id As String = ""
End Class

''' <summary>One row of `exchange.inv.list`. Carries only the hash, never the code. FMSWIN-0393 stage 15-A3a.</summary>
Friend NotInheritable Class ExchangeInvitationRow
    Friend Property Hash As String = ""
    Friend Property ShortHash As String = ""
    Friend Property KindText As String = ""
    Friend Property Created As DateTime?
    Friend Property CreatedText As String = ""
    Friend Property StateText As String = ""
    Friend Property Used As Boolean
End Class

''' <summary>Pure builders of W3 list rows from ExchangeAccountsView. FMSWIN-0393 stage 15-A3a.</summary>
Friend NotInheritable Class ExchangeServerRows
    Private Sub New()
    End Sub

    Friend Shared Function KindCaption(kind As String) As String
        Return If(String.Equals(kind, "guest", StringComparison.OrdinalIgnoreCase),
                  Localization.T("Гость"),
                  Localization.T("Своё устройство или семья"))
    End Function

    Friend Shared Function DeviceKindCaption(kind As DeviceListKind) As String
        Select Case kind
            Case DeviceListKind.Device : Return Localization.T("Устройство")
            Case DeviceListKind.Resource : Return Localization.T("Ресурс")
            Case DeviceListKind.Broadcast : Return Localization.T("Трансляция")
            Case Else : Return Localization.T("Буфер обмена")
        End Select
    End Function

    Friend Shared Function FormatLimits(limits As ExchangeAccountLimits) As String
        If limits Is Nothing Then Return ""
        Dim parts As New List(Of String)()
        If limits.DevicesPerAccount.HasValue Then
            parts.Add(Localization.TF("{0}: {1}", Localization.T("Устройств на учётную запись"), limits.DevicesPerAccount.Value.ToString(CultureInfo.CurrentCulture)))
        End If
        If limits.ResourcesPerAccount.HasValue Then
            parts.Add(Localization.TF("{0}: {1}", Localization.T("Ресурсов на учётную запись"), limits.ResourcesPerAccount.Value.ToString(CultureInfo.CurrentCulture)))
        End If
        If limits.BroadcastsPerAccount.HasValue Then
            parts.Add(Localization.TF("{0}: {1}", Localization.T("Трансляций на учётную запись"), limits.BroadcastsPerAccount.Value.ToString(CultureInfo.CurrentCulture)))
        End If
        If limits.BroadcastsPerDevice.HasValue Then
            parts.Add(Localization.TF("{0}: {1}", Localization.T("Трансляций на устройство"), limits.BroadcastsPerDevice.Value.ToString(CultureInfo.CurrentCulture)))
        End If
        If limits.ClipboardMaxBytes.HasValue Then
            parts.Add(Localization.TF("{0}: {1}", Localization.T("Размер буфера обмена, байт"), limits.ClipboardMaxBytes.Value.ToString(CultureInfo.CurrentCulture)))
        End If
        Return String.Join(", ", parts)
    End Function

    Friend Shared Function Accounts(view As ExchangeAccountsView, keptPasswords As Boolean,
                                    Optional hasKeptCheck As Func(Of String, Boolean) = Nothing) As IReadOnlyList(Of ExchangeAccountRow)
        If view Is Nothing OrElse view.Accounts Is Nothing OrElse view.Accounts.Count = 0 Then
            Return Array.Empty(Of ExchangeAccountRow)()
        End If
        Dim checker As Func(Of String, Boolean) = If(hasKeptCheck, AddressOf ExchangeAccountOps.HasKeptPassword)
        Dim list As New List(Of ExchangeAccountRow)(view.Accounts.Count)
        For Each a As ExchangeAdminAccount In view.Accounts
            list.Add(New ExchangeAccountRow With {
                .Login = If(a.Login, ""),
                .Kind = If(a.Kind, "member"),
                .KindText = KindCaption(a.Kind),
                .DeviceCount = a.Devices,
                .Created = ParseTimestamp(a.CreatedAt),
                .CreatedText = ExchangeDeviceText.LastSeen(a.CreatedAt),
                .Limits = a.Limits,
                .LimitsText = FormatLimits(a.Limits),
                .HasKeptPassword = keptPasswords AndAlso checker(a.Login)})
        Next
        Return list
    End Function

    ''' <summary>One list of four kinds, ordered by account, then kind (Device, Resource, Broadcast, Clipboard), then name.
    ''' accountFilter "" = every account.</summary>
    Friend Shared Function Devices(view As ExchangeAccountsView, accountFilter As String) As IReadOnlyList(Of ExchangeDeviceListRow)
        If view Is Nothing Then Return Array.Empty(Of ExchangeDeviceListRow)()
        Return Devices(New ExchangeAccountsView() {view}, accountFilter)
    End Function

    ''' <summary>Merges per-account views into one sorted device/resource/broadcast/clipboard list.</summary>
    Friend Shared Function Devices(views As IEnumerable(Of ExchangeAccountsView), accountFilter As String) As IReadOnlyList(Of ExchangeDeviceListRow)
        If views Is Nothing Then Return Array.Empty(Of ExchangeDeviceListRow)()
        Dim filter As String = If(accountFilter, "").Trim()
        Dim rows As New List(Of ExchangeDeviceListRow)()
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        Dim viewList As List(Of ExchangeAccountsView) = views.ToList()
        Dim deviceProducts As New Dictionary(Of String, String)(StringComparer.Ordinal)
        For Each v As ExchangeAccountsView In viewList
            If v Is Nothing OrElse v.Devices Is Nothing Then Continue For
            For Each d As ExchangeAdminDevice In v.Devices
                If d IsNot Nothing AndAlso Not String.IsNullOrEmpty(d.DeviceId) AndAlso Not String.IsNullOrEmpty(d.Product) Then
                    deviceProducts(d.DeviceId) = ExternalControlWords.ProgramDisplayName(d.Product)
                End If
            Next
        Next

        For Each view As ExchangeAccountsView In viewList
            If view Is Nothing Then Continue For
            Dim defaultAccount As String = If(view.DevicesOf, "")
            Dim allowAccount = Function(acc As String) As Boolean
                                   If filter.Length = 0 Then Return True
                                   Return String.Equals(acc, filter, StringComparison.OrdinalIgnoreCase)
                               End Function

            If view.Devices IsNot Nothing AndAlso allowAccount(defaultAccount) Then
                For Each d As ExchangeAdminDevice In view.Devices
                    Dim programLabel As String = ExternalControlWords.ProgramDisplayName(d.Product)
                    Dim name As String = If(Not String.IsNullOrEmpty(d.Name), d.Name, If(programLabel.Length > 0, programLabel, If(d.DeviceId, "")))
                    Dim productText As String = If(Not String.IsNullOrEmpty(d.ProductVersion),
                                                   If(programLabel.Length > 0, programLabel & " " & d.ProductVersion, d.ProductVersion),
                                                   programLabel)
                    Dim detailParts As New List(Of String)()
                    If productText.Length > 0 Then detailParts.Add(Localization.TF("{0}: {1}", ExchangeAdminText.ColumnProduct(), productText))
                    If Not String.IsNullOrEmpty(d.Platform) Then detailParts.Add(Localization.TF("{0}: {1}", ExchangeAdminText.ColumnPlatform(), d.Platform))
                    Dim key As String = MakeKey(DeviceListKind.Device, defaultAccount, d.DeviceId)
                    If seen.Add(key) Then
                        rows.Add(New ExchangeDeviceListRow With {
                            .Key = key,
                            .Account = defaultAccount,
                            .Kind = DeviceListKind.Device,
                            .Name = name,
                            .DetailText = String.Join(", ", detailParts),
                            .StateText = ExchangeDeviceText.PresenceText(d.Online),
                            .LastSeen = ParseTimestamp(d.LastSeen),
                            .LastSeenText = ExchangeDeviceText.LastSeen(d.LastSeen),
                            .Id = If(d.DeviceId, "")})
                    End If
                Next
            End If

            If view.Resources IsNot Nothing AndAlso allowAccount(defaultAccount) Then
                For Each r As ExchangeAdminResource In view.Resources
                    Dim sourceDev As String = If(Not String.IsNullOrEmpty(r.DeviceName), r.DeviceName, If(r.DeviceId, ""))
                    Dim rProgram As String = ""
                    If Not String.IsNullOrEmpty(r.DeviceId) Then deviceProducts.TryGetValue(r.DeviceId, rProgram)
                    If sourceDev.Length > 0 Then sourceDev = ExternalControlModel.DeviceWithProgram(sourceDev, rProgram)
                    Dim detailParts As New List(Of String)()
                    If sourceDev.Length > 0 Then detailParts.Add(Localization.TF("{0}: {1}", ExchangeAdminText.ColumnSourceDevice(), sourceDev))
                    If r.Channels IsNot Nothing AndAlso r.Channels.Count > 0 Then
                        detailParts.Add(Localization.TF("{0}: {1}", ExchangeAdminText.ColumnChannels(), String.Join(", ", r.Channels)))
                    End If
                    detailParts.Add(Localization.TF("{0}: {1}", ExchangeAdminText.ColumnPinProtected(), If(r.PinProtected, Localization.T("Да"), Localization.T("Нет"))))
                    detailParts.Add(Localization.TF("{0}: {1}", ExchangeAdminText.ColumnSealed(), If(r.Sealed, Localization.T("Да"), Localization.T("Нет"))))
                    Dim key As String = MakeKey(DeviceListKind.Resource, defaultAccount, r.ResourceId)
                    If seen.Add(key) Then
                        rows.Add(New ExchangeDeviceListRow With {
                            .Key = key,
                            .Account = defaultAccount,
                            .Kind = DeviceListKind.Resource,
                            .Name = If(Not String.IsNullOrEmpty(r.Name), r.Name, If(r.ResourceId, "")),
                            .DetailText = String.Join(", ", detailParts),
                            .StateText = "",
                            .LastSeen = Nothing,
                            .LastSeenText = "",
                            .Id = If(r.ResourceId, "")})
                    End If
                Next
            End If

            If view.Broadcasts IsNot Nothing Then
                For Each b As ExchangeAdminBroadcast In view.Broadcasts
                    Dim acc As String = If(Not String.IsNullOrEmpty(b.Account), b.Account, defaultAccount)
                    If Not allowAccount(acc) Then Continue For
                    Dim detailParts As New List(Of String)()
                    If Not String.IsNullOrEmpty(b.Kind) Then detailParts.Add(Localization.TF("{0}: {1}", Localization.T("Тип"), b.Kind))
                    Dim listeners As String = b.ListenersCount.ToString(CultureInfo.CurrentCulture) &
                                              If(b.MaxListeners > 0, " / " & b.MaxListeners.ToString(CultureInfo.CurrentCulture), "")
                    detailParts.Add(Localization.TF("{0}: {1}", ExchangeAdminText.ColumnListeners(), listeners))
                    detailParts.Add(Localization.TF("{0}: {1}", ExchangeAdminText.ColumnDuration(), TimeSpan.FromSeconds(b.ActiveSeconds).ToString("g", CultureInfo.CurrentCulture)))
                    Dim key As String = MakeKey(DeviceListKind.Broadcast, acc, b.BroadcastId)
                    If seen.Add(key) Then
                        rows.Add(New ExchangeDeviceListRow With {
                            .Key = key,
                            .Account = acc,
                            .Kind = DeviceListKind.Broadcast,
                            .Name = If(Not String.IsNullOrEmpty(b.DeviceName), b.BroadcastId & " - " & ExternalControlModel.DeviceWithProgram(b.DeviceName, If(Not String.IsNullOrEmpty(b.DeviceId) AndAlso deviceProducts.ContainsKey(b.DeviceId), deviceProducts(b.DeviceId), "")), If(b.BroadcastId, "")),
                            .DetailText = String.Join(", ", detailParts),
                            .StateText = "",
                            .LastSeen = Nothing,
                            .LastSeenText = "",
                            .Id = If(b.BroadcastId, "")})
                    End If
                Next
            End If

            If view.ClipboardSlot IsNot Nothing AndAlso view.ClipboardSlot.Present AndAlso allowAccount(defaultAccount) Then
                Dim c As ExchangeAdminClipboardInfo = view.ClipboardSlot
                Dim sizeStr As String = ByteSizeText.Format(c.SizeBytes)
                Dim devStr As String = If(Not String.IsNullOrEmpty(c.SourceDeviceName), c.SourceDeviceName, If(c.SourceDeviceId, ""))
                Dim cProgram As String = ""
                If Not String.IsNullOrEmpty(c.SourceDeviceId) Then deviceProducts.TryGetValue(c.SourceDeviceId, cProgram)
                If devStr.Length > 0 Then devStr = ExternalControlModel.DeviceWithProgram(devStr, cProgram)
                Dim detailParts As New List(Of String)()
                detailParts.Add(Localization.TF("Тип: {0} ({1}), Размер: {2}", If(c.Kind, ""), If(String.IsNullOrEmpty(c.MimeType), "unknown", c.MimeType), sizeStr))
                If devStr.Length > 0 Then detailParts.Add(Localization.TF("Источник: {0}", devStr))
                If Not String.IsNullOrEmpty(c.StoredAt) Then detailParts.Add(Localization.TF("Время: {0}", ExchangeDeviceText.LastSeen(c.StoredAt)))
                Dim key As String = MakeKey(DeviceListKind.Clipboard, defaultAccount, "")
                If seen.Add(key) Then
                    rows.Add(New ExchangeDeviceListRow With {
                        .Key = key,
                        .Account = defaultAccount,
                        .Kind = DeviceListKind.Clipboard,
                        .Name = Localization.T("Буфер обмена"),
                        .DetailText = String.Join(", ", detailParts),
                        .StateText = "",
                        .LastSeen = Nothing,
                        .LastSeenText = "",
                        .Id = ""})
                End If
            End If
        Next

        rows.Sort(Function(a, b)
                      Dim cmp As Integer = StringComparer.OrdinalIgnoreCase.Compare(a.Account, b.Account)
                      If cmp <> 0 Then Return cmp
                      cmp = CInt(a.Kind).CompareTo(CInt(b.Kind))
                      If cmp <> 0 Then Return cmp
                      cmp = StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name)
                      If cmp <> 0 Then Return cmp
                      Return StringComparer.Ordinal.Compare(a.Key, b.Key)
                  End Function)
        Return rows
    End Function

    ''' <summary>Reads devices, resources, broadcasts and clipboard across all accounts (or the single filtered account) off the UI thread.</summary>
    Friend Shared Async Function ReadAllDevicesAsync(accountFilter As String, ct As CancellationToken) As Task(Of IReadOnlyList(Of ExchangeDeviceListRow))
        Dim filter As String = If(accountFilter, "").Trim()
        Dim accReply As ExchangeAdminReply = Await ExchangeAdmin.ListAccountsAsync(ct).ConfigureAwait(False)
        If Not accReply.Ok Then Throw New InvalidOperationException("exchange.accounts.unreadable")
        Dim accounts As IReadOnlyList(Of ExchangeAdminAccount) = ExchangeAdminParser.Accounts(accReply.DataJson)
        Dim views As New List(Of ExchangeAccountsView)()
        For Each acc As ExchangeAdminAccount In accounts
            If filter.Length > 0 AndAlso Not String.Equals(acc.Login, filter, StringComparison.OrdinalIgnoreCase) Then Continue For
            Dim v As New ExchangeAccountsView With {.Reached = True, .Route = accReply.Route, .DevicesOf = acc.Login}
            Dim devReply As ExchangeAdminReply = Await ExchangeAdmin.ListDevicesAsync(acc.Login, ct).ConfigureAwait(False)
            If devReply.Ok Then v.Devices = ExchangeAdminParser.Devices(devReply.DataJson)
            Dim resReply As ExchangeAdminReply = Await ExchangeAdmin.ListResourcesAsync(acc.Login, ct).ConfigureAwait(False)
            If resReply.Ok Then v.Resources = ExchangeAdminParser.Resources(resReply.DataJson)
            Dim broReply As ExchangeAdminReply = Await ExchangeAdmin.ListBroadcastsAsync(acc.Login, ct).ConfigureAwait(False)
            If broReply.Ok Then v.Broadcasts = ExchangeAdminParser.Broadcasts(broReply.DataJson)
            Dim clipReply As ExchangeAdminReply = Await ExchangeAdmin.GetClipboardInfoAsync(acc.Login, ct).ConfigureAwait(False)
            If clipReply.Ok Then v.ClipboardSlot = ExchangeAdminParser.Clipboard(clipReply.DataJson)
            views.Add(v)
        Next
        Return Devices(views, filter)
    End Function

    Friend Shared Function Invitations(view As ExchangeAccountsView) As IReadOnlyList(Of ExchangeInvitationRow)
        If view Is Nothing OrElse view.Invitations Is Nothing OrElse view.Invitations.Count = 0 Then
            Return Array.Empty(Of ExchangeInvitationRow)()
        End If
        Dim rows As New List(Of ExchangeInvitationRow)(view.Invitations.Count)
        For Each inv As ExchangeAdminInvitation In view.Invitations
            Dim h As String = If(inv.CodeHash, "")
            rows.Add(New ExchangeInvitationRow With {
                .Hash = h,
                .ShortHash = If(h.Length >= 8, h.Substring(0, 8), h),
                .KindText = KindCaption(inv.Kind),
                .Created = ParseTimestamp(inv.CreatedAt),
                .CreatedText = ExchangeDeviceText.LastSeen(inv.CreatedAt),
                .StateText = If(inv.Used, Localization.T("Использовано"), Localization.T("Активно")),
                .Used = inv.Used})
        Next
        Return rows
    End Function

    Private Shared Function MakeKey(kind As DeviceListKind, account As String, id As String) As String
        Return kind.ToString().ToLowerInvariant() & "/" & If(account, "") & "/" & If(id, "")
    End Function

    Friend Shared Function ParseTimestamp(raw As String) As DateTime?
        If String.IsNullOrWhiteSpace(raw) Then Return Nothing
        Dim parsed As DateTime
        If DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal Or DateTimeStyles.AssumeUniversal, parsed) Then
            Return parsed
        End If
        Return Nothing
    End Function
End Class
