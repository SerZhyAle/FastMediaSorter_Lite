#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Windows.Forms

' FMSWIN-0387 P4 (D5, WINDOW.md section 2): the viewer's one door to the External control window is ONE settings group on the Server and
' resources page, id "resources/external-control", titled by the key `name`, holding exactly two rows in this order:
'   external_control_switch   a checkbox (Name settingsExternalControlSwitch): the viewer's switch, `switch` with `switch-note` under it
'   external_control_open     a button (Name settingsExternalControlOpen): `open`, always enabled
' Every word comes from ExternalControlWords (the group caption "Внешнее управление" is its `name` row, spelled once in
' Table_Form.SettingsGroups.vb because the group scan of the tests reads a literal). The switch is shared with the External control
' window and with the Share Manager's twin only through the registry value behind ExchangeCommandSwitches.Viewer (REMOTE-CONTROL rule 8):
' this window writes it ONLY through SetByPerson and follows its Changed event live.
'
' Whole-file "#If Not NETFRAMEWORK": the feature is not in the x86 fallback, and the net48 project does not list this file.

Partial Public Class Table_Form

    ''' <summary>Builds the two rows of the group "external-control" into the Server and resources page: the switch, then the button that
    ''' opens the External control window. Called once, from the page builder; the rows are placed by <c>AddSettingsGroup</c>.</summary>
    Private Sub AddExternalControlRows(flow As FlowLayoutPanel)
        Dim commandSwitch As ExchangeRegistryCommandSwitch = ExchangeCommandSwitches.Viewer

        ' ---- the switch ------------------------------------------------------------------------------------------------------
        Dim check As New CheckBox With {.Name = "settingsExternalControlSwitch", .AutoSize = True}
        Dim isUpdating As Boolean = False
        Dim refresh As Action =
            Sub()
                isUpdating = True
                Try
                    check.Checked = commandSwitch.IsOn
                Finally
                    isUpdating = False
                End Try
            End Sub
        refresh()

        AddHandler check.CheckedChanged,
            Sub()
                If isUpdating Then Return
                Dim wanted As Boolean = check.Checked
                Dim stored As Boolean = False
                Try
                    stored = commandSwitch.SetByPerson(wanted)
                Catch ex As Exception
                    AppFileLogger.LogException("External control switch", ex)
                End Try
                If Not stored Then
                    ' The choice could not be kept: the box shows what is stored, not what was clicked.
                    refresh()
                    Return
                End If
                ' ON leads the person on to the list of devices; OFF opens nothing.
                If wanted Then ExternalControlViewerHost.Open(Me, True)
            End Sub

        ' The switch also changes from the External control window: follow it live. Changed arrives on the caller's thread.
        Dim follow As EventHandler =
            Sub(sender As Object, e As EventArgs)
                If IsDisposed Then Return
                If InvokeRequired Then
                    Try
                        BeginInvoke(New MethodInvoker(Sub() If Not IsDisposed Then refresh()))
                    Catch ex As InvalidOperationException
                        ' The window is closing: nothing to show.
                    End Try
                Else
                    refresh()
                End If
            End Sub
        AddHandler commandSwitch.Changed, follow
        AddHandler Disposed, Sub() RemoveHandler commandSwitch.Changed, follow
        expandedRefreshActions.Add(refresh)
        AddSettingRow(flow, "external_control_switch", check, 34, True)

        ' ---- the door -------------------------------------------------------------------------------------------------------
        Dim openButton As New Button With {.Name = "settingsExternalControlOpen", .AutoSize = True}
        Dim localize As Action = Sub() openButton.Text = ExternalControlWords.Text(ExternalControlKeys.Open)
        localize.Invoke()
        expandedRefreshActions.Add(localize)
        ' Always enabled (WINDOW.md section 2): with the switch off the window itself says what is missing.
        AddHandler openButton.Click, Sub() ExternalControlViewerHost.Open(Me, False)
        AddSettingRow(flow, "external_control_open", openButton, 230, True)
    End Sub
End Class
#End If
