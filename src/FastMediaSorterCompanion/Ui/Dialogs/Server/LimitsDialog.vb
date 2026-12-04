Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>D5 account and server-policy limits editor (structure/sm-server.md 9.3). FMSWIN-0393 stages 15-G2 / 15-H.
''' Local target edits clipboard in MB (0 = server default, preserving untouched non-MB byte values);
''' remote target uses optional whole numbers (unset = server default / unchanged) with bytes for clipboard until Q-1 is reversed.</summary>
Friend NotInheritable Class LimitsDialog
    Private Sub New()
    End Sub

    Friend Const DialogId As String = "exchange.account.limits"
    Private Const BytesPerMb As Long = 1024L * 1024L

    Friend Shared Function Build(target As ServerTarget, login As String, current As ExchangeAccountLimits,
                                 save As Func(Of DraftValues, CancellationToken, Task(Of DraftResult)),
                                 Optional isServerPolicy As Boolean = False,
                                 Optional currentMaxAccounts As Integer? = Nothing) As EditorDialog
        Dim draft As New DraftValues()
        Dim isLocal As Boolean = (target = ServerTarget.Local)

        Dim title As String = If(isServerPolicy,
                                 Localization.T("Лимиты и правила сервера"),
                                 Localization.TF("Лимиты учётной записи: {0}", Localization.LtrValue(If(login, ""))))
        Dim introText As String = If(isServerPolicy,
                                     Localization.T("Правила сервера. Пустое поле оставляет значение без изменений."),
                                     If(isLocal,
                                        Localization.T("Индивидуальные ограничения для данной учётной записи. Значение 0 означает использование настроек сервера по умолчанию."),
                                        Localization.T("Индивидуальные ограничения для данной учётной записи. Пустое значение означает использование настроек сервера по умолчанию.")))

        Dim rows As New List(Of SettingBase) From {
            New InfoSetting("limits.intro", "") With {.Value = Function() introText}}

        If isLocal Then
            Dim devVal As Integer = If(current IsNot Nothing AndAlso current.DevicesPerAccount.HasValue, current.DevicesPerAccount.Value, 0)
            Dim resVal As Integer = If(current IsNot Nothing AndAlso current.ResourcesPerAccount.HasValue, current.ResourcesPerAccount.Value, 0)
            Dim bcastVal As Integer = If(current IsNot Nothing AndAlso current.BroadcastsPerAccount.HasValue, current.BroadcastsPerAccount.Value, 0)
            Dim bcastDevVal As Integer = If(current IsNot Nothing AndAlso current.BroadcastsPerDevice.HasValue, current.BroadcastsPerDevice.Value, 0)
            Dim clipInitial As Integer = InitialClipboardFieldValue(target, current)

            rows.Add(New NumberSetting("limits.devices", Localization.T("Максимум устройств")) With {
                .Minimum = 0, .Maximum = Math.Max(1000, devVal), .Increment = 1, .Read = Function() devVal})
            rows.Add(New NumberSetting("limits.resources", Localization.T("Максимум ресурсов")) With {
                .Minimum = 0, .Maximum = Math.Max(10000, resVal), .Increment = 1, .Read = Function() resVal})
            rows.Add(New NumberSetting("limits.broadcasts", Localization.T("Максимум трансляций")) With {
                .Minimum = 0, .Maximum = Math.Max(1000, bcastVal), .Increment = 1, .Read = Function() bcastVal})
            rows.Add(New NumberSetting("limits.broadcasts.perdevice", Localization.T("Максимум трансляций на устройство")) With {
                .Minimum = 0, .Maximum = Math.Max(1000, bcastDevVal), .Increment = 1, .Read = Function() bcastDevVal})
            rows.Add(New NumberSetting("limits.clipboard", Localization.T("Лимит буфера, МБ")) With {
                .Minimum = 0,
                .Maximum = Math.Max(1048576, clipInitial),
                .Increment = 1,
                .Unit = Localization.T("МБ"),
                .Read = Function() clipInitial})
        Else
            If isServerPolicy Then
                Dim maxInit As Integer? = currentMaxAccounts
                rows.Add(New OptionalNumberSetting("limits.maxaccounts", Localization.T("Максимум аккаунтов на сервере:")) With {
                    .Minimum = 1,
                    .Maximum = Math.Max(10000, If(maxInit.HasValue, maxInit.Value, 10)),
                    .Increment = 1,
                    .ValueWhenTicked = Math.Max(1, If(maxInit.HasValue, maxInit.Value, 10)),
                    .Read = Function() maxInit})
            End If
            Dim devOpt As Integer? = If(current IsNot Nothing, current.DevicesPerAccount, Nothing)
            Dim resOpt As Integer? = If(current IsNot Nothing, current.ResourcesPerAccount, Nothing)
            Dim bcastOpt As Integer? = If(current IsNot Nothing, current.BroadcastsPerAccount, Nothing)
            Dim bcastDevOpt As Integer? = If(current IsNot Nothing, current.BroadcastsPerDevice, Nothing)
            Dim clipOpt As Integer? = If(current IsNot Nothing AndAlso current.ClipboardMaxBytes.HasValue,
                                         CType(CInt(Math.Min(Integer.MaxValue, Math.Max(0L, current.ClipboardMaxBytes.Value))), Integer?),
                                         Nothing)

            rows.Add(New OptionalNumberSetting("limits.devices", Localization.T("Максимум устройств")) With {
                .Minimum = 0, .Maximum = Math.Max(1000, If(devOpt.HasValue, devOpt.Value, 10)), .Increment = 1,
                .ValueWhenTicked = If(devOpt.HasValue, devOpt.Value, 10), .Read = Function() devOpt})
            rows.Add(New OptionalNumberSetting("limits.resources", Localization.T("Максимум ресурсов")) With {
                .Minimum = 0, .Maximum = Math.Max(10000, If(resOpt.HasValue, resOpt.Value, 100)), .Increment = 1,
                .ValueWhenTicked = If(resOpt.HasValue, resOpt.Value, 100), .Read = Function() resOpt})
            rows.Add(New OptionalNumberSetting("limits.broadcasts", Localization.T("Максимум трансляций")) With {
                .Minimum = 0, .Maximum = Math.Max(1000, If(bcastOpt.HasValue, bcastOpt.Value, 4)), .Increment = 1,
                .ValueWhenTicked = If(bcastOpt.HasValue, bcastOpt.Value, 4), .Read = Function() bcastOpt})
            rows.Add(New OptionalNumberSetting("limits.broadcasts.perdevice", Localization.T("Максимум трансляций на устройство")) With {
                .Minimum = 0, .Maximum = Math.Max(1000, If(bcastDevOpt.HasValue, bcastDevOpt.Value, 2)), .Increment = 1,
                .ValueWhenTicked = If(bcastDevOpt.HasValue, bcastDevOpt.Value, 2), .Read = Function() bcastDevOpt})
            rows.Add(New OptionalNumberSetting("limits.clipboard", Localization.T("Размер буфера обмена, байт")) With {
                .Minimum = 0, .Maximum = Integer.MaxValue, .Increment = 1024, .Unit = Localization.T("байт"),
                .ValueWhenTicked = If(clipOpt.HasValue, clipOpt.Value, 1048576), .Read = Function() clipOpt})
        End If

        Dim group As New SettingGroup("limits.main", String.Empty) With {
            .Collapsible = False,
            .Rows = rows.ToArray()}

        Return New EditorDialog(DialogId, title, New SettingGroup() {group}, save) With {
            .Draft = draft,
            .SaveCaption = Localization.T("Сохранить"),
            .HelpSurface = "exchange-server-settings",
            .HelpAnchor = "exchange-account-admin",
            .Width = DialogWidth.Medium}
    End Function

    ''' <summary>Reads remote optional limits from the saved draft. Unchanged rows keep their original nullable value.</summary>
    Friend Shared Function ExtractRemoteLimits(d As DraftValues, original As ExchangeAccountLimits) As ExchangeAccountLimits
        Dim orig As ExchangeAccountLimits = If(original, New ExchangeAccountLimits())
        If d Is Nothing Then Return orig
        Dim dev As Integer? = If(d.IsChanged("limits.devices"), d.Get(Of Integer?)("limits.devices"), orig.DevicesPerAccount)
        Dim res As Integer? = If(d.IsChanged("limits.resources"), d.Get(Of Integer?)("limits.resources"), orig.ResourcesPerAccount)
        Dim bcast As Integer? = If(d.IsChanged("limits.broadcasts"), d.Get(Of Integer?)("limits.broadcasts"), orig.BroadcastsPerAccount)
        Dim bcastDev As Integer? = If(d.IsChanged("limits.broadcasts.perdevice"), d.Get(Of Integer?)("limits.broadcasts.perdevice"), orig.BroadcastsPerDevice)
        Dim clipBytes As Long?
        If d.IsChanged("limits.clipboard") Then
            Dim clipOpt As Integer? = d.Get(Of Integer?)("limits.clipboard")
            clipBytes = If(clipOpt.HasValue, CType(CLng(clipOpt.Value), Long?), Nothing)
        Else
            clipBytes = orig.ClipboardMaxBytes
        End If
        Return New ExchangeAccountLimits With {
            .DevicesPerAccount = dev,
            .ResourcesPerAccount = res,
            .BroadcastsPerAccount = bcast,
            .BroadcastsPerDevice = bcastDev,
            .ClipboardMaxBytes = clipBytes}
    End Function

    Friend Shared Function ExtractRemoteMaxAccounts(d As DraftValues, original As Integer?) As Integer?
        If d Is Nothing OrElse Not d.IsChanged("limits.maxaccounts") Then Return original
        Return d.Get(Of Integer?)("limits.maxaccounts")
    End Function

    ''' <summary>Reads the local-target limits from the saved draft. Untouched clipboard MB keeps the exact stored byte
    ''' count (e.g. a 512 KB CLI-set limit shown as 0 MB). Always returns a non-Nothing object on Save so callers can
    ''' distinguish "clear all overrides" from dialog Cancel (Nothing).</summary>
    Friend Shared Function ExtractLocalLimits(d As DraftValues, original As ExchangeAccountLimits) As ExchangeAccountLimits
        If d Is Nothing Then Return New ExchangeAccountLimits()
        Dim dev As Integer = d.Get(Of Integer)("limits.devices")
        Dim res As Integer = d.Get(Of Integer)("limits.resources")
        Dim bcast As Integer = d.Get(Of Integer)("limits.broadcasts")
        Dim bcastDev As Integer = d.Get(Of Integer)("limits.broadcasts.perdevice")
        Dim clipMb As Integer = d.Get(Of Integer)("limits.clipboard")

        Dim origBytes As Long = If(original IsNot Nothing AndAlso original.ClipboardMaxBytes.HasValue, original.ClipboardMaxBytes.Value, 0L)
        Dim origMb As Integer = InitialClipboardFieldValue(ServerTarget.Local, original)
        Dim clipBytes As Long = CLng(clipMb) * BytesPerMb
        If clipMb = origMb AndAlso origBytes > 0 Then clipBytes = origBytes

        Dim updated As New ExchangeAccountLimits()
        If dev > 0 Then updated.DevicesPerAccount = dev
        If res > 0 Then updated.ResourcesPerAccount = res
        If bcast > 0 Then updated.BroadcastsPerAccount = bcast
        If bcastDev > 0 Then updated.BroadcastsPerDevice = bcastDev
        If clipBytes > 0 Then updated.ClipboardMaxBytes = clipBytes
        Return updated
    End Function

    Private Shared Function InitialClipboardFieldValue(target As ServerTarget, current As ExchangeAccountLimits) As Integer
        If current Is Nothing OrElse Not current.ClipboardMaxBytes.HasValue Then Return 0
        Dim raw As Long = Math.Max(0L, current.ClipboardMaxBytes.Value)
        If target = ServerTarget.Local Then
            Return CInt(Math.Min(Integer.MaxValue, raw \ BytesPerMb))
        End If
        Return CInt(Math.Min(Integer.MaxValue, raw))
    End Function
End Class
