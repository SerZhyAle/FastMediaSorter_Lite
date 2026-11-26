Option Strict On

Imports System.Windows.Forms

''' <summary>
''' FMSWIN-0387 P4 (D5, WINDOW.md section 2): the Share Manager's one door to the External control window is ONE group of the Exchange
''' account page, id "external-control", titled by the key `name` of <see cref="ExternalControlKeys"/>, holding exactly two rows in this order:
'''   settingsExternalControlSwitch   a conventional option row: the Share Manager's switch, `switch` with `switch-note` under it
'''   settingsExternalControlOpen     a button: `open`, always enabled
''' Every word comes from <see cref="ExternalControlWords"/>; this file spells none. The switch is written ONLY through
''' <see cref="ExchangeRegistryCommandSwitch.SetByPerson"/> (REMOTE-CONTROL rule 8) and follows its <c>Changed</c> event live, so the box says
''' what the External control window says at once, whichever of the two changed it. Turning it ON leads on to the list of devices
''' (<c>ExternalControlLauncher.Open(Me, True)</c>); OFF opens nothing.
'''
''' The rows stand between the ticket-receive rows and the clipboard rows of the page (the three groups are contiguous runs, see
''' <c>BuildContractGroups</c>), and the page is built only while the exchange client is offered, as the button they replace was.
''' </summary>
Partial Public NotInheritable Class Share_Settings_Form

    ''' <summary>The two rows, so the group classifier names them (<c>BuildContractGroups</c>).</summary>
    Private ReadOnly _extRows As New List(Of Control)()
    Private _chkExternalControl As CheckBox
    Private _btnExternalControlOpen As Button
    ''' <summary>Set while the page puts the stored value into the box: the change handler does nothing then.</summary>
    Private _extApplying As Boolean

    Private Sub BuildExternalControlRows(sec As CollapsibleSection)
        Dim note As String = ExternalControlWords.Text(ExternalControlKeys.SwitchNote)

        ' (1) the switch: a box at the reading start, the caption beside it, the note under it
        _chkExternalControl = New CheckBox With {.Name = "settingsExternalControlSwitch", .AutoSize = True, .Margin = New Padding(0, 6, 0, 2),
            .Text = ExternalControlWords.Text(ExternalControlKeys.Switch)}
        ' The settings search shows this as the row's hint, and a screen reader reads it after the caption.
        _chkExternalControl.AccessibleDescription = note
        AddHandler _chkExternalControl.CheckedChanged, AddressOf OnExternalControlSwitchChanged
        Dim switchRow As OptionRowHost = OptionRows.InFlow(_chkExternalControl, OptionHint(_chkExternalControl, note))
        switchRow.Margin = New Padding(0, 6, 0, 2)
        AddExternalControlRow(sec, switchRow)

        ' (2) the door: always enabled (WINDOW.md section 2) - with the switch off the window itself says what is missing
        _btnExternalControlOpen = AccButton(ExternalControlWords.Text(ExternalControlKeys.Open), AddressOf OnExternalControlOpen, "action.adjust")
        _btnExternalControlOpen.Name = "settingsExternalControlOpen"
        Dim openRow As FlowLayoutPanel = AccFlow()
        openRow.Controls.Add(_btnExternalControlOpen)
        AddExternalControlRow(sec, openRow)

        ShowExternalControlState()
        AddHandler ExchangeCommandSwitches.ShareManager.Changed, AddressOf OnExternalControlSwitchFollowed
        AddHandler Disposed, Sub() RemoveHandler ExchangeCommandSwitches.ShareManager.Changed, AddressOf OnExternalControlSwitchFollowed
    End Sub

    Private Sub AddExternalControlRow(sec As CollapsibleSection, row As Control)
        _extRows.Add(row)
        sec.AddBodyRow(row)
    End Sub

    ''' <summary>The box as the switch has it; the handler stays quiet meanwhile. A pure read of the registry value.</summary>
    Private Sub ShowExternalControlState()
        If _chkExternalControl Is Nothing Then Return
        Dim was As Boolean = _extApplying
        _extApplying = True
        Try
            _chkExternalControl.Checked = ExchangeCommandSwitches.ShareManager.IsOn
        Finally
            _extApplying = was
        End Try
    End Sub

    Private Sub OnExternalControlSwitchChanged(sender As Object, e As EventArgs)
        If _loading OrElse _extApplying Then Return
        Dim wanted As Boolean = _chkExternalControl.Checked
        Dim stored As Boolean = False
        Try
            stored = ExchangeCommandSwitches.ShareManager.SetByPerson(wanted)
        Catch ex As Exception
            AppFileLogger.LogException("External control switch", ex)
        End Try
        If Not stored Then
            ' The choice could not be kept: the box shows what is stored, not what was clicked.
            ShowExternalControlState()
            Return
        End If
        ' ON leads the person on to the list of devices; OFF opens nothing.
        If wanted Then ExternalControlLauncher.Open(Me, True)
    End Sub

    ''' <summary>The switch also changes from the External control window: follow it live. <c>Changed</c> arrives on the caller's thread.</summary>
    Private Sub OnExternalControlSwitchFollowed(sender As Object, e As EventArgs)
        If IsDisposed OrElse Disposing Then Return
        If InvokeRequired Then
            Try
                BeginInvoke(New MethodInvoker(Sub() If Not IsDisposed AndAlso Not Disposing Then ShowExternalControlState()))
            Catch ex As InvalidOperationException
                ' The window is closing: nothing to show.
            End Try
        Else
            ShowExternalControlState()
        End If
    End Sub

    ''' <summary>FMSWIN-0387 P2: opens the shared External control window (non-modal, one per program, no owner so that it outlives this
    ''' window).</summary>
    Private Sub OnExternalControlOpen()
        ExternalControlLauncher.Open(Me, False)
    End Sub

End Class
