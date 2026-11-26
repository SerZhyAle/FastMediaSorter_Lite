Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Drawing
Imports System.IO
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>
''' Ticket FMSWIN-0389 R2b (DEVICE-EXCHANGE 1.21 item GM): the three rows of the Exchange account page that switch on receiving
''' tickets from the person's phone through the account and name the folder they are put into - the switch, the inbox folder
''' (a read-only path and a browse button) and one explanation. They sit in the page's ordinary group (<c>account</c>), right
''' before the clipboard block, and like that block they are drawn only while an account exists (an account is what makes them
''' mean anything).
'''
''' Receiving is OFF until the person turns it on, and it cannot be on without an existing folder: ticking the box with no
''' usable folder opens the folder picker, and a cancelled picker leaves the box off. Every write goes through
''' <see cref="TicketReceiveSettings"/> (it raises <c>Changed</c>); this window reads the store back after each write, so a box
''' never claims what was not stored. Opening the page reads the store only - nothing is created or written by looking.
''' </summary>
Partial Public NotInheritable Class Share_Settings_Form

    ''' <summary>The path box's width in 96-dpi design units; the window scales it with everything else.</summary>
    Private Const TicketFolderBoxWidth As Integer = 180

    ''' <summary>The three rows, so one call shows or hides the whole block.</summary>
    Private ReadOnly _ticketRows As New List(Of Control)()
    Private _chkTicketReceive As CheckBox
    Private _txtTicketFolder As TextBox
    ''' <summary>Set while the page puts the stored values into the controls: the change handler does nothing then.</summary>
    Private _ticketApplying As Boolean
    ''' <summary>The store the window writes through: the process-wide instance the device agent listens to, so a change here
    ''' raises the agent's <c>Changed</c> handler at once (re-declaration of the role, item GI).</summary>
    Private _ticketSettings As TicketReceiveSettings
    Private _btnTicketBrowse As Button
    ''' <summary>True while a folder probe or the picker of the ticket rows is under way: the box and the button are off meanwhile,
    ''' so a second click cannot start a second flow.</summary>
    Private _ticketBusy As Boolean

    ''' <summary>The longest the window waits for a folder to answer. A folder on a drive that does not answer in this time is
    ''' "not reachable now": the same path as a folder that is not there.</summary>
    Private Const TicketFolderProbeMs As Integer = 3000

    Private Sub BuildTicketReceiveRows(sec As CollapsibleSection)
        _ticketSettings = ExchangeTicketReceive.Settings
        Dim explanation As String = Localization.T("Тикеты с телефона приходят в эту папку через ваш сервер обмена. Сервер хранит их запечатанными и не может прочитать; компьютер проверяет каждый файл, кладёт тикет в папку и отправляет телефону результат.")

        ' (1) the switch: a conventional boolean option row (a box at the reading start, the caption beside it)
        _chkTicketReceive = New CheckBox With {.Name = NameOf(_chkTicketReceive), .AutoSize = True, .Margin = New Padding(0, 6, 0, 2),
            .Text = Localization.T("Принимать тикеты с телефона")}
        AddHandler _chkTicketReceive.CheckedChanged, AddressOf OnTicketReceiveChanged
        Dim receiveRow As OptionRowHost = OptionRows.InFlow(_chkTicketReceive)
        receiveRow.Margin = New Padding(0, 6, 0, 2)
        ' The settings search shows this as the row's hint, and a screen reader reads it after the caption.
        _chkTicketReceive.AccessibleDescription = explanation
        AddTicketRow(sec, receiveRow)

        ' (2) the folder: caption on the reading side, the editor (a read-only path and the browse button) in the trailing column
        _txtTicketFolder = New TextBox With {.Name = NameOf(_txtTicketFolder), .ReadOnly = True, .Width = TicketFolderBoxWidth,
            .Margin = New Padding(0, 2, 6, 0), .AccessibleName = Localization.T("Папка входящих тикетов")}
        Dim browse As Button = AccButton(Localization.T("Выбрать.."), AddressOf OnTicketBrowse, "action.choose-folder")
        browse.Name = "managerTicketFolderBrowse"
        _btnTicketBrowse = browse
        Dim editor As FlowLayoutPanel = AccFlow()
        editor.Controls.Add(_txtTicketFolder)
        editor.Controls.Add(browse)
        Dim folderRow As ManagerSettingRow = DirectCast(SettingsEditorRow(
            New Label With {.AutoSize = True, .Text = Localization.T("Папка входящих тикетов")}, editor, New Padding(0, 2, 0, 2)), ManagerSettingRow)
        AddTicketRow(sec, folderRow)

        ' (3) the one explanation, in the present tense
        Dim note As Label = AccNote(explanation)
        note.Name = "managerTicketReceiveNote"
        AddTicketRow(sec, note)
    End Sub

    Private Sub AddTicketRow(sec As CollapsibleSection, row As Control)
        _ticketRows.Add(row)
        sec.AddBodyRow(row)
    End Sub

    ''' <summary>Draws the block while an account exists and puts the stored values into the controls. Reads the store only (the box
    ''' follows the switch, not the file system: a folder on a drive that is off must not stall this window's thread on every
    ''' status change); the folder's existence is judged when the person ticks the box.</summary>
    Private Sub ApplyTicketReceiveRows(accountConfigured As Boolean)
        If _chkTicketReceive Is Nothing OrElse _ticketSettings Is Nothing Then Return
        For Each row As Control In _ticketRows
            row.Visible = accountConfigured
        Next
        ShowTicketState()
    End Sub

    ''' <summary>The box and the path as the store has them; the handlers stay quiet meanwhile.</summary>
    Private Sub ShowTicketState()
        Dim folder As String = _ticketSettings.InboxFolder()
        Dim was As Boolean = _ticketApplying
        _ticketApplying = True
        Try
            _txtTicketFolder.Text = folder
            toolTip.SetToolTip(_txtTicketFolder, folder)
            _chkTicketReceive.Checked = _ticketSettings.IsEnabled()
        Finally
            _ticketApplying = was
        End Try
    End Sub

    Private Async Sub OnTicketReceiveChanged(sender As Object, e As EventArgs)
        If _loading OrElse _ticketApplying OrElse _ticketBusy Then Return
        If Not _chkTicketReceive.Checked Then
            _ticketSettings.SetEnabled(False)
            ShowTicketState()
            Return
        End If
        ' Receiving needs a folder that exists. The probe runs off this thread (a folder on a drive that is off must not freeze the
        ' window): with no usable folder the person is asked for one now, and a cancelled picker leaves the box off.
        SetTicketBusy(True)
        Try
            Dim usable As Boolean = Await TicketFolderExistsAsync(_ticketSettings.InboxFolder())
            If IsDisposed OrElse Disposing Then Return
            If Not usable Then
                Dim chosen As Boolean = Await PickTicketFolderAsync()
                If IsDisposed OrElse Disposing Then Return
                If Not chosen Then
                    SetTicketBusy(False)
                    ShowTicketState()
                    Return
                End If
            End If
            SetTicketBusy(False)
            _ticketSettings.SetEnabled(True)
            ShowTicketState()
        Finally
            If Not IsDisposed AndAlso Not Disposing Then SetTicketBusy(False)
        End Try
    End Sub

    Private Async Sub OnTicketBrowse()
        If _ticketBusy Then Return
        SetTicketBusy(True)
        Try
            Await PickTicketFolderAsync()
        Finally
            If Not IsDisposed AndAlso Not Disposing Then SetTicketBusy(False)
        End Try
        If Not IsDisposed AndAlso Not Disposing Then ShowTicketState()
    End Sub

    ''' <summary>The box and the browse button are off while a probe or the picker is under way.</summary>
    Private Sub SetTicketBusy(busy As Boolean)
        _ticketBusy = busy
        If _chkTicketReceive IsNot Nothing Then _chkTicketReceive.Enabled = Not busy
        If _btnTicketBrowse IsNot Nothing Then _btnTicketBrowse.Enabled = Not busy
    End Sub

    ''' <summary>Asks for the inbox folder and stores it. True when the store holds the folder the person chose; False for a cancelled
    ''' picker, an answer that is not an existing folder (or one that does not answer in time), or a refused write.</summary>
    Private Async Function PickTicketFolderAsync() As Task(Of Boolean)
        Dim current As String = _ticketSettings.InboxFolder()
        Dim currentUsable As Boolean = Await TicketFolderExistsAsync(current)
        If IsDisposed OrElse Disposing Then Return False
        Dim picked As String = ""
        Using dialog As New FolderBrowserDialog()
            If currentUsable Then dialog.SelectedPath = current
            dialog.Description = Localization.T("Папка входящих тикетов")
            If dialog.ShowDialog(Me) <> DialogResult.OK Then Return False
            picked = dialog.SelectedPath
        End Using
        Dim pickedUsable As Boolean = Await TicketFolderExistsAsync(picked)
        If IsDisposed OrElse Disposing OrElse Not pickedUsable Then Return False
        _ticketSettings.SetInboxFolder(picked)
        Return String.Equals(_ticketSettings.InboxFolder(), picked.Trim(), StringComparison.Ordinal)
    End Function

    ''' <summary>A folder the receiver can use as the inbox root: fully qualified (a relative path would resolve against whatever
    ''' directory the program was started in; judged on the text alone, no file system access) and present. The existence probe is the
    ''' only file system access and it runs on a worker, bounded by <see cref="TicketFolderProbeMs"/>: a folder that has not answered by
    ''' then counts as not reachable (the worker is left to end by itself; <c>Directory.Exists</c> never throws).</summary>
    Private Shared Async Function TicketFolderExistsAsync(folder As String) As Task(Of Boolean)
        If String.IsNullOrWhiteSpace(folder) OrElse Not Path.IsPathFullyQualified(folder) Then Return False
        Dim probe As Task(Of Boolean) = Task.Run(Function() Directory.Exists(folder))
        Dim finished As Task = Await Task.WhenAny(probe, Task.Delay(TicketFolderProbeMs))
        If Not Object.ReferenceEquals(finished, probe) Then Return False
        Return Await probe
    End Function

End Class
