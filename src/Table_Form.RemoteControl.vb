#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
Imports System.Windows.Forms

Partial Public Class Table_Form
    Private Sub AddRemoteCommandSettings(flow As FlowLayoutPanel)
        Dim button As New Button With {.Name = "settingsRemoteControl", .AutoSize = True, .Margin = New Padding(Sp(12), 0, Sp(12), Sp(6))}
        Dim localize As Action = Sub() button.Text = Localization.T("Команды с других устройств") & ".."
        localize.Invoke()
        expandedRefreshActions.Add(localize)
        AddHandler button.Click, AddressOf OpenRemoteCommandSettings
        flow.Controls.Add(button)
    End Sub

    Private Sub OpenRemoteCommandSettings(sender As Object, e As EventArgs)
        Dim host As ExchangeCommandHost = ExchangeViewerCommands.Current()
        If host Is Nothing Then Return
        Using dialog As New RemoteControlSettingsForm(ExchangeCommandSwitches.Viewer,
            Function() host.Entries().Select(Function(entry) ViewerRemoteControlAccount(host, entry)).ToArray(),
            AddressOf host.LastLines)
            DialogLayer.ShowViewerDialog(dialog, Me)
        End Using
    End Sub

    Private Shared Function ViewerRemoteControlAccount(host As ExchangeCommandHost, entry As ExchangeCommandEntryInfo) As RemoteControlSettingsAccount
        Return New RemoteControlSettingsAccount(entry.EntryId, entry.DisplayName,
            Function() host.Controllers(entry.EntryId).Select(
                Function(device) RemoteControlGrant.NewController(device.DeviceId, device.KeyId,
                    If(String.IsNullOrWhiteSpace(device.DeviceName), device.DeviceId, device.DeviceName))).ToArray(),
            Function() host.Snapshot(entry.EntryId),
            Function(edit) host.UpdateSettings(entry.EntryId, edit))
    End Function
End Class
#End If
