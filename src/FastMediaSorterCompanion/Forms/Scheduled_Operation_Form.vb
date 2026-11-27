Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Drawing
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>
''' The editor of one scheduled file operation (ticket 222, section 7.2) - a dialog of the Share Manager,
''' opened from the "Scheduled file operations" page of its settings and never from the viewer.
'''
''' What it does and does not do:
'''   * it shows the DEFINITION; what a run would do is a read-only preview (D6), never a gate;
'''   * a save goes through <see cref="ScheduledEngine.Upsert"/>, which refuses a contradictory definition
'''     with the sentences of <see cref="ScheduledText.IssueText"/> and keeps this dialog open;
'''   * for a delete, and for an archive that removes its originals, the verdict - the Recycle Bin or
'''     permanently, and why - is a read-only line (D3): the run asks nothing, so the editor says it;
'''   * a fill of free space with deletion (L0299) selects no files: the destination, conflict, originals and every
'''     file-selection row hide, the source is a local folder or drive root, and a chunk size plus a read-only note
'''     (volume, free space, SSD caveat, a missing FileDO) take their place;
'''   * nothing is written until Save.
''' </summary>
Friend NotInheritable Class Scheduled_Operation_Form
    Inherits Form

    Private ReadOnly engine As ScheduledEngine
    Private ReadOnly editing As ScheduledOperation
    Private ReadOnly toolTip As New ToolTip()
    Private _page As TableLayoutPanel
    Private _scroller As Panel

    Private txtName As TextBox
    Private cmbAction As ComboBox
    Private txtSource As TextBox
    Private btnSourcePick As Button
    Private btnSourceResource As Button
    Private btnSourceDrive As Button
    ''' <summary>The two sides as chosen: a path typed or picked, or a registered resource and a folder in it.</summary>
    Private sourceLocation As New ScheduledLocation()
    Private destinationLocation As New ScheduledLocation()
    Private btnDestinationResource As Button
    Private btnDestinationDrive As Button
    Private chkRecursive As CheckBox
    Private lblDestination As Label
    Private txtDestination As TextBox
    Private btnDestinationPick As Button
    Private lblConflict As Label
    Private cmbConflict As ComboBox
    Private chkDeleteOriginals As CheckBox
    Private lblVerdict As Label
    ' The empty cell in front of a page row that can hide. Every page control stands in an explicit cell (AddRow), so a hidden
    ' row moves nothing; its spacer hides with it only so the row collapses to no height instead of an empty label's 18 px.
    Private spacerOriginals As Label
    Private spacerVerdict As Label
    Private spacerConditions As Label
    Private spacerConditionsButton As Label
    Private spacerRecursive As Label

    ' L0299, fill free space with deletion (FileDO): the chunk size and the read-only note stand in the page only for that
    ' action, and the rows that do not apply to it (destination, conflict, originals, every file-selection control) hide.
    Private spacerFill As Label
    Private lblChunk As Label
    Private cmbChunk As ComboBox
    Private lblFillNote As Label
    ' L0298, L0346, backup of the folder (FileDO): retention mode (numbered set or dated + first of month),
    ' skip-links switch, seal switch and masked password, and a read-only note. The password is never shown in clear.
    Private lblBackupRetention As Label
    Private cmbBackupRetention As ComboBox
    Private spacerBackupKeep As Label
    Private lblBackupKeep As Label
    Private numBackupKeep As NumericUpDown
    Private spacerBackupKeepMonthly As Label
    Private chkBackupKeepMonthly As CheckBox
    Private spacerBackupSkipLinks As Label
    Private chkBackupSkipLinks As CheckBox
    Private spacerBackupSeal As Label
    Private chkBackupSeal As CheckBox
    Private lblBackupPassword As Label
    Private txtBackupPassword As TextBox
    Private spacerBackupNote As Label
    Private lblBackupNote As Label
    ''' <summary>Whether this operation already has a stored password - an empty box then keeps it.</summary>
    Private backupPasswordStored As Boolean
    ''' <summary>Whether the conditions group is open as the user left it; it stays hidden while the action selects no files.</summary>
    Private conditionsOpen As Boolean
    ''' <summary>The live notes of the page (fill, backup, deletion verdict); it asks the machine once for what does not change (FileDO).</summary>
    Private ReadOnly notes As ScheduledEditorNotes

    Private btnConditions As Button
    Private pnlConditions As TableLayoutPanel
    Private chkAllFiles As CheckBox
    Private chkImages As CheckBox
    Private chkAudio As CheckBox
    Private chkVideo As CheckBox
    Private chkDocuments As CheckBox
    Private cmbTime As ComboBox
    Private txtMask As TextBox
    Private txtExclude As TextBox
    Private chkOlder As CheckBox
    Private numOlderDays As NumericUpDown
    Private numOlderHours As NumericUpDown
    Private chkYounger As CheckBox
    Private numYoungerDays As NumericUpDown
    Private numYoungerHours As NumericUpDown
    Private chkLarger As CheckBox
    Private numLargerMb As NumericUpDown
    Private chkSmaller As CheckBox
    Private numSmallerMb As NumericUpDown
    Private chkHidden As CheckBox

    Private dtpStart As DateTimePicker
    Private numEveryHours As NumericUpDown
    Private numEveryMinutes As NumericUpDown
    Private lblNextRun As Label
    Private chkEnabled As CheckBox
    Private chkRetryMissed As CheckBox
    Private chkBalloonOnError As CheckBox
    Private lblAutostart As Label

    Private btnPreview As Button
    Private btnSave As Button
    Private btnCancel As Button
    Private answerRow As DialogButtonRow
    Private _iconHandle As IntPtr
    Private _loading As Boolean
    Private _previewing As Boolean
    ''' <summary>Cancelled when the dialog closes, so a scan still running stops (it never needs disposing: no wait handle is used).</summary>
    Private ReadOnly previewCancel As New CancellationTokenSource()

    ''' <summary>The id the operation was saved under, or "" when the dialog was cancelled.</summary>
    <System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Friend Property SavedId As String = ""

    ''' <param name="operation">The operation to edit, or Nothing for a new one.</param>
    ''' <param name="prefillSource">A folder to start from (the viewer's launcher), for a new operation.</param>
    Friend Sub New(engine As ScheduledEngine, operation As ScheduledOperation, Optional prefillSource As String = "")
        Me.engine = engine
        notes = New ScheduledEditorNotes(New DefaultVolumeProbe(engine))
        editing = If(operation IsNot Nothing, operation.Clone(), NewDefinition(prefillSource))
        BuildUi()
        LoadFromOperation(editing)
    End Sub

    ''' <summary>FMS_A's defaults, kept: all files, a 24 h interval, start time now, recursive.</summary>
    Private Shared Function NewDefinition(prefillSource As String) As ScheduledOperation
        Dim now As DateTime = DateTime.Now
        Return ScheduledOperationDraft.NewDefault(prefillSource, now).ToOperation(New ScheduledOperation With {.StartDate = now.Date})
    End Function

    ' --- build ---------------------------------------------------------------------------------------

    Private Function Caption(text As String) As Label
        Return New Label With {.Text = text, .AutoSize = True, .Margin = New Padding(0, 8, 8, 0), .Anchor = AnchorStyles.Left Or AnchorStyles.Top}
    End Function

    Private Function Note(text As String) As Label
        Return New Label With {.Text = text, .AutoSize = True, .MaximumSize = New Size(560, 0),
            .ForeColor = ThemeService.Palette.TextMuted, .Margin = New Padding(0, 6, 0, 2)}
    End Function

    Private Shared Function Number(maximum As Integer) As NumericUpDown
        Return New NumericUpDown With {.Minimum = 0, .Maximum = maximum, .Width = 72, .Margin = New Padding(0, 4, 6, 0)}
    End Function

    Private Sub BuildUi()
        SuspendLayout()
        UiLanguage.ApplyTo(Me)
        Text = Localization.T("Операция по расписанию")
        Icon = ShareIcons.CreateIcon(_iconHandle)
        AddHandler FormClosed, Sub()
                                   Try : previewCancel.Cancel() : Catch : End Try
                                   Try : toolTip.Dispose() : Catch : End Try
                                   ShareIcons.FreeIcon(Icon, _iconHandle)
                               End Sub
        FormBorderStyle = FormBorderStyle.Sizable
        MaximizeBox = False
        MinimizeBox = False
        ShowInTaskbar = False
        StartPosition = FormStartPosition.CenterParent
        MinimumSize = New Size(560, 420)
        ClientSize = New Size(640, 640)

        ' The answers ride the shared bottom row (ticket 243 T-8b batch C, BUTTONS 2.0 sections 3 and 4): the read-only preview
        ' is the editor's own COMMAND (first, set apart from the answers, never the default), then Cancel, then Save last.
        ' The pick buttons beside the source and destination fields and the conditions switch are field-local commands and
        ' stay where they are. Escape is Cancel. Enter saves, as before - EXCEPT while the operation deletes files (a
        ' delete, or an archive that removes its originals): then no accept button exists (UpdateVerdict takes it away) and
        ' Enter in a field saves nothing, so arming a deletion is always a deliberate click on Save.
        btnCancel = New Button With {.Text = Localization.T("Отмена"), .DialogResult = DialogResult.Cancel, .Name = "btnSchedCancel"}
        btnSave = New Button With {.Text = Localization.T("Сохранить"), .Name = "btnSchedSave"}
        btnPreview = New Button With {.Text = Localization.T("Что будет выполнено сейчас.."), .Name = "btnSchedPreview"}
        AddHandler btnSave.Click, AddressOf OnSaveClicked
        AddHandler btnPreview.Click, AddressOf OnPreviewClicked
        answerRow = New DialogButtonRow() With {.Dock = DockStyle.Bottom, .Name = "btnSchedButtons", .Padding = New Padding(12, 8, 12, 8)}
        DpiLayout.AddAnswer(answerRow, btnPreview, DialogButtonRole.Command, "action.search")
        DpiLayout.AddAnswer(answerRow, btnCancel, DialogButtonRole.Dismissing, "action.cancel")
        DpiLayout.AddAnswer(answerRow, btnSave, DialogButtonRole.Affirmative, "action.confirm")
        answerRow.Bind(Me, bindAccept:=False)
        AcceptButton = btnSave

        ' The first row starts below the help badge that lies over the top corner (right, or left under right-to-left reading).
        Dim page As New TableLayoutPanel With {.Dock = DockStyle.Top, .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink,
            .ColumnCount = 2, .Padding = New Padding(14, ContextHelpUi.BadgeEdge, 14, 6)}
        _page = page
        page.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        page.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))

        txtName = New TextBox With {.Dock = DockStyle.Top, .Margin = New Padding(0, 4, 0, 0), .MaxLength = 120, .Name = "txtSchedName"}
        AddRow(page, Caption(Localization.T("Название")), txtName)

        cmbAction = New RowFittingComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 220, .Margin = New Padding(0, 4, 0, 0), .Name = "cmbSchedAction"}
        For Each pair As KeyValuePair(Of ScheduledAction, String) In ScheduledChoiceLists.Actions()
            cmbAction.Items.Add(pair.Value)
        Next
        AddHandler cmbAction.SelectedIndexChanged, AddressOf OnShapeChanged
        AddRow(page, Caption(Localization.T("Действие")), cmbAction)

        txtSource = New TextBox With {.Dock = DockStyle.Fill, .Margin = New Padding(0, 4, 6, 0), .Name = "txtSchedSource"}
        btnSourcePick = New Button With {.Text = Localization.T("Выбрать.."), .AutoSize = True, .Name = "btnSchedSourcePick", .Margin = New Padding(0, 2, 0, 0)}
        ButtonGlyphs.Apply(btnSourcePick, "action.choose-folder")
        AddHandler btnSourcePick.Click, Sub() PickFolder(txtSource, sourceLocation)
        AddHandler txtSource.TextChanged, AddressOf OnShapeChanged
        btnSourceResource = New Button With {.Text = Localization.T("Ресурс.."), .AutoSize = True, .Name = "btnSchedSourceResource", .Margin = New Padding(6, 2, 0, 0)}
        ButtonGlyphs.Apply(btnSourceResource, "source.resource")
        AddHandler btnSourceResource.Click, Sub() PickResource(txtSource, sourceLocation)
        btnSourceDrive = New Button With {.Text = Localization.T("Через Google Drive"), .AutoSize = True, .Name = "btnSchedSourceDrive", .Margin = New Padding(6, 2, 0, 0)}
        ButtonGlyphs.Apply(btnSourceDrive, "system.internet")
        AddHandler btnSourceDrive.Click, Sub() PickDrive(txtSource, sourceLocation, True)
        AddRow(page, Caption(Localization.T("Источник")), PairRow(txtSource, btnSourcePick, btnSourceResource, btnSourceDrive))

        chkRecursive = New CheckBox With {.Text = Localization.T("Включая вложенные папки"), .AutoSize = True, .Checked = True,
            .Margin = New Padding(0, 2, 0, 2), .Name = "chkSchedRecursive"}
        spacerRecursive = New Label With {.AutoSize = True, .Margin = New Padding(0)}
        AddRow(page, spacerRecursive, OptionRows.InFlow(chkRecursive))

        lblDestination = Caption(Localization.T("Назначение"))
        txtDestination = New TextBox With {.Dock = DockStyle.Fill, .Margin = New Padding(0, 4, 6, 0), .Name = "txtSchedDestination"}
        btnDestinationPick = New Button With {.Text = Localization.T("Выбрать.."), .AutoSize = True, .Name = "btnSchedDestinationPick", .Margin = New Padding(0, 2, 0, 0)}
        ButtonGlyphs.Apply(btnDestinationPick, "action.choose-folder")
        AddHandler btnDestinationPick.Click, Sub() PickFolder(txtDestination, destinationLocation)
        AddHandler txtDestination.TextChanged, AddressOf OnShapeChanged
        btnDestinationResource = New Button With {.Text = Localization.T("Ресурс.."), .AutoSize = True, .Name = "btnSchedDestinationResource", .Margin = New Padding(6, 2, 0, 0)}
        ButtonGlyphs.Apply(btnDestinationResource, "source.resource")
        AddHandler btnDestinationResource.Click, Sub() PickResource(txtDestination, destinationLocation)
        btnDestinationDrive = New Button With {.Text = Localization.T("Через Google Drive"), .AutoSize = True, .Name = "btnSchedDestinationDrive", .Margin = New Padding(6, 2, 0, 0)}
        ButtonGlyphs.Apply(btnDestinationDrive, "system.internet")
        AddHandler btnDestinationDrive.Click, Sub() PickDrive(txtDestination, destinationLocation, False)
        AddRow(page, lblDestination, PairRow(txtDestination, btnDestinationPick, btnDestinationResource, btnDestinationDrive))

        lblConflict = Caption(Localization.T("Если имя занято"))
        cmbConflict = New RowFittingComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 220, .Margin = New Padding(0, 4, 0, 0), .Name = "cmbSchedConflict"}
        For Each pair As KeyValuePair(Of ScheduledConflict, String) In ScheduledChoiceLists.Conflicts()
            cmbConflict.Items.Add(pair.Value)
        Next
        AddRow(page, lblConflict, cmbConflict)

        chkDeleteOriginals = New CheckBox With {.Text = Localization.T("Удалить исходные файлы после проверки архива"), .AutoSize = True,
            .Margin = New Padding(0, 4, 0, 2), .Name = "chkSchedDeleteOriginals"}
        AddHandler chkDeleteOriginals.CheckedChanged, AddressOf OnShapeChanged
        spacerOriginals = New Label With {.AutoSize = True, .Margin = New Padding(0)}
        AddRow(page, spacerOriginals, OptionRows.InFlow(chkDeleteOriginals))

        lblVerdict = New Label With {.AutoSize = True, .MaximumSize = New Size(560, 0), .Margin = New Padding(0, 4, 0, 2),
            .Name = "lblSchedVerdict", .Font = New Font(Font, FontStyle.Bold)}
        AddHandler lblVerdict.Disposed, Sub() lblVerdict.Font.Dispose()
        spacerVerdict = New Label With {.AutoSize = True, .Margin = New Padding(0)}
        AddRow(page, spacerVerdict, lblVerdict)

        ' --- fill free space with deletion (FileDO), L0299: the chunk size and the read-only note about the volume ---
        lblChunk = Caption(Localization.T("Размер временных файлов (МБ)"))
        lblChunk.Visible = False
        cmbChunk = New RowFittingComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 140, .Margin = New Padding(0, 4, 0, 0),
            .Name = "cmbSchedChunk", .Visible = False}
        ' Bare numbers: the caption already names the unit.
        For Each megabytes As Integer In ScheduledChoiceLists.FillChunks()
            cmbChunk.Items.Add(megabytes.ToString(Globalization.CultureInfo.CurrentCulture))
        Next
        AddRow(page, lblChunk, cmbChunk)
        spacerFill = New Label With {.AutoSize = True, .Margin = New Padding(0), .Visible = False}
        lblFillNote = Note("")
        lblFillNote.Name = "lblSchedFillNote"
        lblFillNote.Visible = False
        AddRow(page, spacerFill, lblFillNote)

        ' --- backup of the folder (FileDO), L0298 + L0346: retention mode, keep count/days, monthly-first, skip-links, seal and password ---
        lblBackupRetention = Caption(Localization.T("Хранение копий"))
        cmbBackupRetention = New RowFittingComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 280, .Margin = New Padding(0, 4, 0, 0),
            .Name = "cmbSchedBackupRetention"}
        For Each pair As KeyValuePair(Of BackupRetentionMode, String) In ScheduledChoiceLists.Retentions()
            cmbBackupRetention.Items.Add(pair.Value)
        Next
        cmbBackupRetention.SelectedIndex = 0
        AddHandler cmbBackupRetention.SelectedIndexChanged, AddressOf OnShapeChanged
        AddRow(page, lblBackupRetention, cmbBackupRetention)

        lblBackupKeep = Caption(Localization.T("Хранить копий"))
        numBackupKeep = New NumericUpDown With {.Minimum = ScheduledOperation.MinBackupKeepCount, .Maximum = ScheduledOperation.MaxBackupKeepCount,
            .Value = ScheduledOperation.DefaultBackupKeepCount, .Width = 72, .Margin = New Padding(0, 4, 6, 0), .Name = "numSchedBackupKeep"}
        AddHandler numBackupKeep.ValueChanged, AddressOf OnShapeChanged
        AddRow(page, lblBackupKeep, numBackupKeep)

        chkBackupKeepMonthly = New CheckBox With {.Text = Localization.T("Всегда сохранять первую копию каждого месяца"), .AutoSize = True,
            .Margin = New Padding(0, 4, 0, 2), .Name = "chkSchedBackupKeepMonthly"}
        AddHandler chkBackupKeepMonthly.CheckedChanged, AddressOf OnShapeChanged
        spacerBackupKeepMonthly = New Label With {.AutoSize = True, .Margin = New Padding(0)}
        AddRow(page, spacerBackupKeepMonthly, OptionRows.InFlow(chkBackupKeepMonthly))

        chkBackupSkipLinks = New CheckBox With {.Text = Localization.T("Пропускать символические ссылки и точки соединения"), .AutoSize = True,
            .Margin = New Padding(0, 4, 0, 2), .Name = "chkSchedBackupSkipLinks"}
        AddHandler chkBackupSkipLinks.CheckedChanged, AddressOf OnShapeChanged
        spacerBackupSkipLinks = New Label With {.AutoSize = True, .Margin = New Padding(0)}
        AddRow(page, spacerBackupSkipLinks, OptionRows.InFlow(chkBackupSkipLinks))

        chkBackupSeal = New CheckBox With {.Text = Localization.T("Защитить копии паролем (контейнер FileDO)"), .AutoSize = True,
            .Margin = New Padding(0, 4, 0, 2), .Name = "chkSchedBackupSeal"}
        AddHandler chkBackupSeal.CheckedChanged, AddressOf OnShapeChanged
        spacerBackupSeal = New Label With {.AutoSize = True, .Margin = New Padding(0)}
        AddRow(page, spacerBackupSeal, OptionRows.InFlow(chkBackupSeal))
        lblBackupPassword = Caption(Localization.T("Пароль"))
        txtBackupPassword = New TextBox With {.UseSystemPasswordChar = True, .Width = 260, .Margin = New Padding(0, 4, 0, 0),
            .MaxLength = 256, .Name = "txtSchedBackupPassword"}
        AddRow(page, lblBackupPassword, txtBackupPassword)
        spacerBackupNote = New Label With {.AutoSize = True, .Margin = New Padding(0)}
        lblBackupNote = Note("")
        lblBackupNote.Name = "lblSchedBackupNote"
        AddRow(page, spacerBackupNote, lblBackupNote)
        SetBackupRowsVisible(False, False, False)

        ' --- conditions (collapsed by default, as in FMS_A) ---
        ' Content-sized both ways, like the pick commands (see PairRow): a grow-only button keeps the size it was measured at
        ' before the window multiplied every size by its composed scale.
        btnConditions = New Button With {.Text = Localization.T("Условия отбора файлов"), .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink,
            .Name = "btnSchedConditions", .Margin = New Padding(0, 10, 0, 2), .Padding = New Padding(10, 4, 10, 4)}
        ButtonGlyphs.Apply(btnConditions, "action.filter")
        AddHandler btnConditions.Click, Sub() SetConditionsOpen(Not conditionsOpen)
        spacerConditionsButton = New Label With {.AutoSize = True, .Margin = New Padding(0)}
        AddRow(page, spacerConditionsButton, btnConditions)

        BuildConditions()
        spacerConditions = New Label With {.AutoSize = True, .Margin = New Padding(0), .Visible = False}
        AddRow(page, spacerConditions, pnlConditions)

        ' --- schedule ---
        dtpStart = New DateTimePicker With {.Format = DateTimePickerFormat.Custom, .CustomFormat = "HH:mm", .ShowUpDown = True,
            .Width = 90, .Margin = New Padding(0, 4, 0, 0), .Name = "dtpSchedStart"}
        AddHandler dtpStart.ValueChanged, AddressOf OnScheduleChanged
        AddRow(page, Caption(Localization.T("Начало в")), dtpStart)

        numEveryHours = Number(24 * 366)
        numEveryMinutes = Number(59)
        numEveryHours.Name = "numSchedEveryHours"
        numEveryMinutes.Name = "numSchedEveryMinutes"
        AddHandler numEveryHours.ValueChanged, AddressOf OnScheduleChanged
        AddHandler numEveryMinutes.ValueChanged, AddressOf OnScheduleChanged
        Dim every As New FlowLayoutPanel With {.AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .WrapContents = False, .Margin = New Padding(0)}
        every.Controls.AddRange({numEveryHours, New Label With {.Text = Localization.T("ч"), .AutoSize = True, .Margin = New Padding(0, 8, 10, 0)},
                                 numEveryMinutes, New Label With {.Text = Localization.T("мин"), .AutoSize = True, .Margin = New Padding(0, 8, 0, 0)}})
        AddRow(page, Caption(Localization.T("Повторять каждые")), every)

        lblNextRun = New Label With {.AutoSize = True, .MaximumSize = New Size(560, 0), .Margin = New Padding(0, 6, 0, 2), .Name = "lblSchedNextRun"}
        AddRow(page, New Label With {.AutoSize = True, .Margin = New Padding(0)}, lblNextRun)

        chkEnabled = New CheckBox With {.Text = Localization.T("Выполнять по расписанию"), .AutoSize = True, .Checked = True,
            .Margin = New Padding(0, 6, 0, 2), .Name = "chkSchedEnabled"}
        AddHandler chkEnabled.CheckedChanged, AddressOf OnScheduleChanged
        AddRow(page, New Label With {.AutoSize = True, .Margin = New Padding(0)}, OptionRows.InFlow(chkEnabled))

        chkRetryMissed = New CheckBox With {.Text = Localization.T("Выполнить пропущенный запуск при старте программы"), .AutoSize = True, .Checked = True,
            .Margin = New Padding(0, 2, 0, 2), .Name = "chkSchedRetryMissed"}
        AddRow(page, New Label With {.AutoSize = True, .Margin = New Padding(0)}, OptionRows.InFlow(chkRetryMissed))

        chkBalloonOnError = New CheckBox With {.Text = Localization.T("Показывать уведомление при ошибке"), .AutoSize = True, .Checked = False,
            .Margin = New Padding(0, 2, 0, 2), .Name = "chkSchedBalloonOnError"}
        AddRow(page, New Label With {.AutoSize = True, .Margin = New Padding(0)}, OptionRows.InFlow(chkBalloonOnError))

        lblAutostart = Note("")
        lblAutostart.Name = "lblSchedAutostart"
        AddRow(page, New Label With {.AutoSize = True, .Margin = New Padding(0)}, lblAutostart)

        Dim scroller As New Panel With {.Dock = DockStyle.Fill, .AutoScroll = True}
        _scroller = scroller
        scroller.Controls.Add(page)
        Controls.Add(scroller)
        ' Last in the collection: the docked row takes its edge first and reads after the fields in the Tab order.
        Controls.Add(answerRow)

        TipFor(chkRecursive, Localization.T("Если выключено, обрабатываются только файлы самой папки."))
        toolTip.SetToolTip(cmbConflict, Localization.T("Что делать, если в папке назначения уже есть файл с таким именем."))
        TipFor(chkDeleteOriginals, Localization.T("Исходные файлы удаляются только после того, как архив прочитан обратно и сверен."))
        toolTip.SetToolTip(btnPreview, Localization.T("Показывает список без каких-либо изменений. Запуск не требует просмотра."))

        ResumeLayout(True)
        DpiLayout.ApplyAutoScale(Me)   ' last, once every child exists - see DpiLayout
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        ' The theme makes the drop-down lists taller. Left to the first paint, that comes after the measure below.
        ThemeService.Attach(Me)
        ' The boolean rows (ticket 243 T-11c-b) are laid out now that the window has its scale; the page makes room for the
        ' taller rows and the body scrolls.
        OptionRows.ArrangeAll(Me)
        FitCombos()
        ' The editor is authored at 640 x 640: at a high scale it must still fit the monitor (the body scrolls, the row does not).
        DpiLayout.ClampToWorkingArea(Me)
        GrowToContent()
    End Sub

    ''' <summary>A drop-down is as wide as its longest entry in the language shown (the fixed authored width cut "Новые с прошлого
    ''' запуска" and its translations), and its list is never narrower than the face.</summary>
    Private Sub FitCombos()
        For Each box As ComboBox In New ComboBox() {cmbAction, cmbConflict, cmbTime, cmbChunk}
            Dim widest As Integer = 0
            For Each item As Object In box.Items
                widest = Math.Max(widest, TextRenderer.MeasureText(Convert.ToString(item), box.Font).Width)
            Next
            Dim wanted As Integer = widest + UiSizing.VerticalScrollBarWidthForDpi(DeviceDpi) + LogicalToDeviceUnits(16)
            If wanted > box.Width Then box.Width = wanted
            box.DropDownWidth = Math.Max(box.Width, wanted)
        Next
    End Sub

    ''' <summary>The page is taller than the window it was authored in (the conditions group, a longer language, a higher scale):
    ''' the window grows by what is missing, as far as its monitor allows; what still does not fit scrolls.</summary>
    Private Sub GrowToContent()
        If _page Is Nothing OrElse _scroller Is Nothing OrElse Not IsHandleCreated Then Return
        _page.PerformLayout()
        Dim missing As Integer = _page.GetPreferredSize(New Size(_scroller.ClientSize.Width, 0)).Height - _scroller.ClientSize.Height
        If missing <= 0 Then Return
        ClientSize = New Size(ClientSize.Width, ClientSize.Height + missing)
        DpiLayout.ClampToWorkingArea(Me)
    End Sub

    ''' <summary>A hint on the check box AND on its row's caption: the pointer rests on the caption now, not on the 32 px box.</summary>
    Private Sub TipFor(check As CheckBox, text As String)
        toolTip.SetToolTip(check, text)
        Dim row As OptionRowHost = OptionRows.RowOf(check)
        If row IsNot Nothing Then toolTip.SetToolTip(row.Caption, text)
    End Sub

    ''' <summary>Opens or folds the conditions group together with the empty cell in front of it (see <see cref="spacerConditions"/>).</summary>
    Private Sub SetConditionsOpen(open As Boolean)
        conditionsOpen = open
        ApplyConditionsVisibility()
        If open AndAlso Not IsFillAction() Then GrowToContent()
    End Sub

    ''' <summary>The conditions group and its switch exist only for an action that selects files; a fill selects none (L0299).
    ''' The open state the user chose is kept in <see cref="conditionsOpen"/>, so it comes back with the next file action.</summary>
    Private Sub ApplyConditionsVisibility()
        Dim selectsFiles As Boolean = CurrentShape().ShowsConditions
        btnConditions.Visible = selectsFiles
        spacerConditionsButton.Visible = selectsFiles
        Dim showGroup As Boolean = selectsFiles AndAlso conditionsOpen
        pnlConditions.Visible = showGroup
        spacerConditions.Visible = showGroup
    End Sub

    ''' <summary>The action chosen in the drop-down (Copy while none is chosen yet); the list is ScheduledChoiceLists.Actions().</summary>
    Private Function CurrentAction() As ScheduledAction
        Dim list As IReadOnlyList(Of KeyValuePair(Of ScheduledAction, String)) = ScheduledChoiceLists.Actions()
        Dim index As Integer = cmbAction.SelectedIndex
        Return If(index >= 0 AndAlso index < list.Count, list(index).Key, ScheduledAction.Copy)
    End Function

    ''' <summary>The rows the chosen action shows (the matrix of structure/sm-scheduled.md 5.2).</summary>
    Private Function CurrentShape() As ScheduledEditorShape
        Return ScheduledEditorShape.For(CurrentAction(), sourceLocation.Kind, destinationLocation.Kind, ScheduledDriveRegistry.IsSignedIn())
    End Function

    Private Function IsFillAction() As Boolean
        Return CurrentAction() = ScheduledAction.FillFreeSpace
    End Function

    Private Function IsBackupDated() As Boolean
        Return CurrentRetention() = BackupRetentionMode.Dated
    End Function

    Private Function CurrentRetention() As BackupRetentionMode
        If cmbBackupRetention Is Nothing Then Return BackupRetentionMode.Generations
        Dim list As IReadOnlyList(Of KeyValuePair(Of BackupRetentionMode, String)) = ScheduledChoiceLists.Retentions()
        Dim index As Integer = cmbBackupRetention.SelectedIndex
        Return If(index >= 0 AndAlso index < list.Count, list(index).Key, BackupRetentionMode.Generations)
    End Function

    ''' <summary>The backup rows (L0298, L0346); monthly-first only while dated retention is on, password only while seal is on.</summary>
    Private Sub SetBackupRowsVisible(isBackup As Boolean, dated As Boolean, sealed As Boolean)
        lblBackupRetention.Visible = isBackup
        cmbBackupRetention.Visible = isBackup
        lblBackupKeep.Text = If(dated, Localization.T("Хранить за дней"), Localization.T("Хранить копий"))
        lblBackupKeep.Visible = isBackup
        numBackupKeep.Visible = isBackup
        OptionRows.RowOf(chkBackupKeepMonthly).Visible = isBackup AndAlso dated
        spacerBackupKeepMonthly.Visible = isBackup AndAlso dated
        OptionRows.RowOf(chkBackupSkipLinks).Visible = isBackup
        spacerBackupSkipLinks.Visible = isBackup
        OptionRows.RowOf(chkBackupSeal).Visible = isBackup
        spacerBackupSeal.Visible = isBackup
        lblBackupPassword.Visible = isBackup AndAlso sealed
        txtBackupPassword.Visible = isBackup AndAlso sealed
        spacerBackupNote.Visible = isBackup
        lblBackupNote.Visible = isBackup
    End Sub

    ''' <summary>The read-only note of a backup (L0298, L0346): what the set holds and names, what is retired, skip-links,
    ''' the seal, and what to install when filedo.exe is not found. Text in the page, never a message box.</summary>
    Private Sub UpdateBackupNote()
        Dim draft As ScheduledOperationDraft = ReadDraft()
        Dim lines As New List(Of String)(notes.BackupLines(draft, draft.ToOperation(editing).BackupStem))
        If chkBackupSeal.Checked Then
            lines.Add(If(backupPasswordStored,
                Localization.T("Пароль сохранён на этом компьютере. Оставьте поле пустым, чтобы не менять его. Без пароля копию открыть нельзя."),
                Localization.T("Пароль хранится только на этом компьютере и не попадает в экспорт настроек. Без пароля копию открыть нельзя.")))
        End If
        If notes.FileDoMissing() Then lines.Add(Localization.T("Для этой операции требуется FileDO. Установите компонент FileDO."))
        lblBackupNote.Text = String.Join(vbCrLf, lines)
    End Sub

    Private Sub BuildConditions()
        pnlConditions = New TableLayoutPanel With {.AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .ColumnCount = 2,
            .Visible = False, .Margin = New Padding(0, 0, 0, 6), .Name = "pnlSchedConditions"}
        pnlConditions.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        pnlConditions.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))

        chkAllFiles = New CheckBox With {.Text = Localization.T("Все файлы"), .AutoSize = True, .Checked = True, .Name = "chkSchedAllFiles"}
        chkImages = New CheckBox With {.Text = Localization.T("Изображения"), .AutoSize = True, .Name = "chkSchedImages"}
        chkAudio = New CheckBox With {.Text = Localization.T("Аудио"), .AutoSize = True, .Name = "chkSchedAudio"}
        chkVideo = New CheckBox With {.Text = Localization.T("Видео"), .AutoSize = True, .Name = "chkSchedVideo"}
        chkDocuments = New CheckBox With {.Text = Localization.T("Документы"), .AutoSize = True, .Name = "chkSchedDocuments"}
        AddHandler chkAllFiles.CheckedChanged, AddressOf OnAllFilesChanged
        Dim types As New FlowLayoutPanel With {.AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .Margin = New Padding(0)}
        types.Controls.AddRange({OptionRows.InFlow(chkAllFiles, Nothing, OptionRowFit.Content), OptionRows.InFlow(chkImages, Nothing, OptionRowFit.Content),
                              OptionRows.InFlow(chkAudio, Nothing, OptionRowFit.Content), OptionRows.InFlow(chkVideo, Nothing, OptionRowFit.Content),
                              OptionRows.InFlow(chkDocuments, Nothing, OptionRowFit.Content)})
        AddRow(pnlConditions, Caption(Localization.T("Типы файлов")), types)

        cmbTime = New RowFittingComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 260, .Margin = New Padding(0, 4, 0, 0), .Name = "cmbSchedTime"}
        For Each pair As KeyValuePair(Of ScheduledTimeFilter, String) In ScheduledChoiceLists.TimeFilters()
            cmbTime.Items.Add(pair.Value)
        Next
        AddRow(pnlConditions, Caption(Localization.T("Время изменения")), cmbTime)

        txtMask = New TextBox With {.Dock = DockStyle.Top, .Margin = New Padding(0, 4, 0, 0), .Name = "txtSchedMask"}
        AddRow(pnlConditions, Caption(Localization.T("Маска имени")), txtMask)
        txtExclude = New TextBox With {.Dock = DockStyle.Top, .Margin = New Padding(0, 4, 0, 0), .Name = "txtSchedExclude"}
        AddRow(pnlConditions, Caption(Localization.T("Исключить по маске")), txtExclude)
        toolTip.SetToolTip(txtMask, Localization.T("Одна или несколько масок через «;», например *.jpg;IMG_??.png. Сравнивается имя файла."))
        toolTip.SetToolTip(txtExclude, Localization.T("Файлы, подходящие под эти маски, не обрабатываются."))

        chkOlder = New CheckBox With {.Text = Localization.T("Старше"), .AutoSize = True, .Name = "chkSchedOlder"}
        numOlderDays = Number(36500) : numOlderDays.Name = "numSchedOlderDays"
        numOlderHours = Number(23) : numOlderHours.Name = "numSchedOlderHours"
        AddRow(pnlConditions, OptionRows.InFlow(chkOlder, Nothing, OptionRowFit.Content), DaysHours(numOlderDays, numOlderHours))
        chkYounger = New CheckBox With {.Text = Localization.T("Младше"), .AutoSize = True, .Name = "chkSchedYounger"}
        numYoungerDays = Number(36500) : numYoungerDays.Name = "numSchedYoungerDays"
        numYoungerHours = Number(23) : numYoungerHours.Name = "numSchedYoungerHours"
        AddRow(pnlConditions, OptionRows.InFlow(chkYounger, Nothing, OptionRowFit.Content), DaysHours(numYoungerDays, numYoungerHours))
        chkLarger = New CheckBox With {.Text = Localization.T("Размер больше"), .AutoSize = True, .Name = "chkSchedLarger"}
        numLargerMb = Number(1000000) : numLargerMb.Name = "numSchedLargerMb"
        AddRow(pnlConditions, OptionRows.InFlow(chkLarger, Nothing, OptionRowFit.Content), MegaBytes(numLargerMb))
        chkSmaller = New CheckBox With {.Text = Localization.T("Размер меньше"), .AutoSize = True, .Name = "chkSchedSmaller"}
        numSmallerMb = Number(1000000) : numSmallerMb.Name = "numSchedSmallerMb"
        AddRow(pnlConditions, OptionRows.InFlow(chkSmaller, Nothing, OptionRowFit.Content), MegaBytes(numSmallerMb))

        chkHidden = New CheckBox With {.Text = Localization.T("Включать скрытые и системные файлы"), .AutoSize = True, .Name = "chkSchedHidden"}
        AddRow(pnlConditions, New Label With {.AutoSize = True, .Margin = New Padding(0)}, OptionRows.InFlow(chkHidden))
    End Sub

    Private Shared Function DaysHours(days As NumericUpDown, hours As NumericUpDown) As Control
        Dim flow As New FlowLayoutPanel With {.AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .WrapContents = False, .Margin = New Padding(0, 4, 0, 0)}
        flow.Controls.AddRange({days, New Label With {.Text = Localization.T("дн."), .AutoSize = True, .Margin = New Padding(0, 8, 10, 0)},
                                hours, New Label With {.Text = Localization.T("ч"), .AutoSize = True, .Margin = New Padding(0, 8, 0, 0)}})
        Return flow
    End Function

    Private Shared Function MegaBytes(box As NumericUpDown) As Control
        Dim flow As New FlowLayoutPanel With {.AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .WrapContents = False, .Margin = New Padding(0, 4, 0, 0)}
        flow.Controls.AddRange({box, New Label With {.Text = Localization.T("МБ"), .AutoSize = True, .Margin = New Padding(0, 8, 0, 0)}})
        Return flow
    End Function

    ''' <summary>One row of a two-column table. Both controls stand in an EXPLICIT cell: a table that places its children itself
    ''' skips a hidden one, so a row that hides (a full-width option row and the empty cell before it) moved every later
    ''' control one cell over - and a full-width row landed in the narrow first column. Every row adds exactly two controls, so
    ''' the row number is half the count so far.</summary>
    Private Shared Sub AddRow(table As TableLayoutPanel, left As Control, right As Control)
        Dim r As Integer = table.Controls.Count \ 2
        table.Controls.Add(left, 0, r)
        table.Controls.Add(right, 1, r)
    End Sub

    ''' <summary>A path field with its pick commands beside it. The buttons are content-sized in BOTH directions
    ''' (<c>GrowAndShrink</c>): they are measured when they are built, at the screen's own scale, and the window then multiplies
    ''' every size by its composed factor once more; a grow-only button keeps that inflated size, so at 175 % display or any
    ''' interface scale the three commands came out two to three times the height of the field and left it no width
    ''' (measured 2026-11-19 with a bare WinForms probe: 72 px tall at M = 1, 123 px at M = 1.5, the field 1 px wide).
    ''' The field stands vertically centred against them, and takes every pixel the commands leave.</summary>
    Private Shared Function PairRow(box As TextBox, pick As Button, resource As Button, drive As Button) As Control
        Dim table As New TableLayoutPanel With {.AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .ColumnCount = 4, .Dock = DockStyle.Top,
            .Margin = New Padding(0)}
        table.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        table.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        table.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        table.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        box.Dock = DockStyle.None
        box.Anchor = AnchorStyles.Left Or AnchorStyles.Right
        box.Margin = New Padding(0, 2, 6, 0)
        For Each command As Button In {pick, resource, drive}
            command.AutoSize = True
            command.AutoSizeMode = AutoSizeMode.GrowAndShrink
            command.Anchor = AnchorStyles.Left
        Next
        table.Controls.Add(box)
        table.Controls.Add(pick)
        table.Controls.Add(resource)
        table.Controls.Add(drive)
        Return table
    End Function

    ' --- model <-> controls ----------------------------------------------------------------------------

    Private Sub LoadFromOperation(op As ScheduledOperation)
        _loading = True
        Try
            Dim draft As ScheduledOperationDraft = ScheduledOperationDraft.FromOperation(op)
            txtName.Text = draft.Name
            cmbAction.SelectedIndex = IndexOfKey(ScheduledChoiceLists.Actions(), draft.Action)
            sourceLocation = draft.Source.Clone()
            destinationLocation = draft.Destination.Clone()
            ShowLocation(txtSource, sourceLocation)
            chkRecursive.Checked = draft.SourceRecursive
            ShowLocation(txtDestination, destinationLocation)
            cmbConflict.SelectedIndex = IndexOfKey(ScheduledChoiceLists.Conflicts(), draft.Conflict)
            chkDeleteOriginals.Checked = draft.DeleteOriginals
            cmbChunk.SelectedIndex = Math.Max(0, ScheduledChoiceLists.FillChunks().ToList().IndexOf(draft.ChunkSizeMb))
            cmbBackupRetention.SelectedIndex = IndexOfKey(ScheduledChoiceLists.Retentions(), draft.Retention)
            numBackupKeep.Value = If(draft.Retention = BackupRetentionMode.Dated, draft.KeepDays, draft.KeepCount)
            chkBackupKeepMonthly.Checked = draft.KeepMonthly
            chkBackupSkipLinks.Checked = draft.SkipLinks
            chkBackupSeal.Checked = draft.Sealed
            txtBackupPassword.Text = ""
            backupPasswordStored = op.Action = ScheduledAction.Backup AndAlso op.Id.Length > 0 AndAlso
                                   engine.StoreInstance.BackupCredentials.Has(op.Id)

            chkAllFiles.Checked = (draft.Types And ScheduledTypeMask.AllFiles) <> 0
            chkImages.Checked = (draft.Types And ScheduledTypeMask.Images) <> 0
            chkAudio.Checked = (draft.Types And ScheduledTypeMask.Audio) <> 0
            chkVideo.Checked = (draft.Types And ScheduledTypeMask.Video) <> 0
            chkDocuments.Checked = (draft.Types And ScheduledTypeMask.Documents) <> 0
            cmbTime.SelectedIndex = IndexOfKey(ScheduledChoiceLists.TimeFilters(), draft.TimeFilter)
            txtMask.Text = draft.Masks
            txtExclude.Text = draft.ExcludeMasks
            ShowAge(chkOlder, numOlderDays, numOlderHours, draft.OlderThanHours)
            ShowAge(chkYounger, numYoungerDays, numYoungerHours, draft.YoungerThanHours)
            ShowSize(chkLarger, numLargerMb, draft.LargerThanMb)
            ShowSize(chkSmaller, numSmallerMb, draft.SmallerThanMb)
            chkHidden.Checked = draft.Hidden
            ' A condition that is set shows the group open; an untouched definition keeps it folded.
            SetConditionsOpen(Not draft.ConditionsAreDefault())

            Dim start As DateTime = DateTime.Today.AddMinutes(draft.AnchorMinutes)
            dtpStart.Value = start
            numEveryHours.Value = Math.Min(numEveryHours.Maximum, draft.IntervalMinutes \ 60)
            numEveryMinutes.Value = draft.IntervalMinutes Mod 60
            chkEnabled.Checked = draft.Enabled
            chkRetryMissed.Checked = draft.Retry
            chkBalloonOnError.Checked = draft.Balloon
        Finally
            _loading = False
        End Try
        OnAllFilesChanged(Nothing, EventArgs.Empty)
        OnShapeChanged(Nothing, EventArgs.Empty)
        OnScheduleChanged(Nothing, EventArgs.Empty)
        lblAutostart.Text = AutostartText()
    End Sub

    ''' <summary>The position of a value in a (value, caption) list; the drop-down holds the captions in that order.</summary>
    Private Shared Function IndexOfKey(Of T)(list As IReadOnlyList(Of KeyValuePair(Of T, String)), value As T) As Integer
        For index As Integer = 0 To list.Count - 1
            If EqualityComparer(Of T).Default.Equals(list(index).Key, value) Then Return index
        Next
        Return 0
    End Function

    Private Shared Sub ShowAge(check As CheckBox, days As NumericUpDown, hours As NumericUpDown, value As Integer?)
        check.Checked = value.HasValue
        Dim total As Long = If(value, 0)
        days.Value = Math.Min(CLng(days.Maximum), total \ 24L)
        hours.Value = CInt(total Mod 24L)
    End Sub

    Private Shared Sub ShowSize(check As CheckBox, megabytes As NumericUpDown, value As Integer?)
        check.Checked = value.HasValue
        megabytes.Value = Math.Min(CLng(megabytes.Maximum), CLng(If(value, 0)))
    End Sub

    ''' <summary>The value of a (value, caption) list the drop-down stands on; an empty choice (-1) is the first.</summary>
    Private Shared Function KeyAt(Of T)(list As IReadOnlyList(Of KeyValuePair(Of T, String)), index As Integer) As T
        Return list(Math.Max(0, Math.Min(index, list.Count - 1))).Key
    End Function

    ''' <summary>The values the dialog holds now (nothing is validated or stored).</summary>
    Private Function ReadDraft() As ScheduledOperationDraft
        Dim mask As ScheduledTypeMask = ScheduledTypeMask.None
        If chkAllFiles.Checked Then
            mask = ScheduledTypeMask.AllFiles
        Else
            If chkImages.Checked Then mask = mask Or ScheduledTypeMask.Images
            If chkAudio.Checked Then mask = mask Or ScheduledTypeMask.Audio
            If chkVideo.Checked Then mask = mask Or ScheduledTypeMask.Video
            If chkDocuments.Checked Then mask = mask Or ScheduledTypeMask.Documents
        End If
        Dim keep As Integer = CInt(numBackupKeep.Value)
        ' One box carries the number of both retention modes in this dialog; the draft keeps it for the mode in use and
        ' ToOperation writes only that one.
        Dim chunks As IReadOnlyList(Of Integer) = ScheduledChoiceLists.FillChunks()
        Return New ScheduledOperationDraft With {
            .Name = txtName.Text.Trim(),
            .Action = CurrentAction(),
            .Source = ReadLocation(txtSource, sourceLocation),
            .SourceRecursive = chkRecursive.Checked,
            .Destination = ReadLocation(txtDestination, destinationLocation),
            .Conflict = KeyAt(ScheduledChoiceLists.Conflicts(), cmbConflict.SelectedIndex),
            .DeleteOriginals = chkDeleteOriginals.Checked,
            .ChunkSizeMb = chunks(Math.Max(0, Math.Min(cmbChunk.SelectedIndex, chunks.Count - 1))),
            .Retention = CurrentRetention(),
            .KeepCount = keep,
            .KeepDays = keep,
            .KeepMonthly = chkBackupKeepMonthly.Checked,
            .SkipLinks = chkBackupSkipLinks.Checked,
            .Sealed = chkBackupSeal.Checked,
            .Types = mask,
            .TimeFilter = KeyAt(ScheduledChoiceLists.TimeFilters(), cmbTime.SelectedIndex),
            .Masks = txtMask.Text.Trim(),
            .ExcludeMasks = txtExclude.Text.Trim(),
            .OlderThanHours = If(chkOlder.Checked, CType(CInt(numOlderDays.Value) * 24 + CInt(numOlderHours.Value), Integer?), Nothing),
            .YoungerThanHours = If(chkYounger.Checked, CType(CInt(numYoungerDays.Value) * 24 + CInt(numYoungerHours.Value), Integer?), Nothing),
            .LargerThanMb = If(chkLarger.Checked, CType(CInt(numLargerMb.Value), Integer?), Nothing),
            .SmallerThanMb = If(chkSmaller.Checked, CType(CInt(numSmallerMb.Value), Integer?), Nothing),
            .Hidden = chkHidden.Checked,
            .AnchorMinutes = dtpStart.Value.Hour * 60 + dtpStart.Value.Minute,
            .IntervalMinutes = CInt(numEveryHours.Value) * 60 + CInt(numEveryMinutes.Value),
            .Enabled = chkEnabled.Checked,
            .Retry = chkRetryMissed.Checked,
            .Balloon = chkBalloonOnError.Checked}
    End Function

    ''' <summary>The operation the dialog describes now (not yet validated or stored).</summary>
    Private Function ReadOperation() As ScheduledOperation
        Return ReadDraft().ToOperation(editing)
    End Function

    ' --- reactions -------------------------------------------------------------------------------------

    Private Sub OnAllFilesChanged(sender As Object, e As EventArgs)
        ' The interlock of FMS_A: all-files switches the other four off.
        For Each box As CheckBox In {chkImages, chkAudio, chkVideo, chkDocuments}
            box.Enabled = Not chkAllFiles.Checked
            If chkAllFiles.Checked Then box.Checked = False
        Next
    End Sub

    ''' <summary>Which rows exist depends on the action: a delete has no destination, only a copy or a move
    ''' has a conflict mode, only an archive offers to remove its originals. A fill of free space (L0299) has none of those and
    ''' selects no files: it takes a local folder or drive root, a chunk size and shows what the volume looks like.</summary>
    Private Sub OnShapeChanged(sender As Object, e As EventArgs)
        If cmbAction.SelectedIndex < 0 Then Return
        Dim action As ScheduledAction = CurrentAction()
        Dim shape As ScheduledEditorShape = ScheduledEditorShape.For(action, sourceLocation.Kind, destinationLocation.Kind,
                                                                      ScheduledDriveRegistry.IsSignedIn())
        Dim isFill As Boolean = shape.ShowsFill
        Dim isBackup As Boolean = shape.ShowsBackup
        Dim hasDestination As Boolean = shape.ShowsDestination
        lblDestination.Visible = hasDestination
        txtDestination.Parent.Visible = hasDestination
        ' A control's own Visible getter answers for its parents too (False while the window is not shown), so the
        ' value is decided once, here, and assigned to both - never read back from the label.
        Dim showConflict As Boolean = shape.ShowsConflict
        lblConflict.Visible = showConflict
        cmbConflict.Visible = showConflict
        ' The row (box, caption) is what stands in the page now, so the row is what hides - the check box inside it hiding
        ' alone would leave the caption behind.
        Dim showOriginals As Boolean = shape.ShowsDeleteOriginals
        OptionRows.RowOf(chkDeleteOriginals).Visible = showOriginals
        spacerOriginals.Visible = showOriginals
        ' An archive takes folders of this PC (or Google Drive) only for now (12.2 default 7).
        ' A fill takes a local folder or a drive root only (the folder-browse button stays): no resource, no Google Drive.
        ' A backup takes a plain folder, an SMB or an SFTP resource on each side (L0298, L0342, L0343); never Google Drive.
        btnSourceResource.Visible = shape.Offers(False, ScheduledPickerWay.Resource)
        btnDestinationResource.Visible = shape.Offers(True, ScheduledPickerWay.Resource)
        btnSourceDrive.Visible = shape.Offers(False, ScheduledPickerWay.Drive)
        btnDestinationDrive.Visible = shape.Offers(True, ScheduledPickerWay.Drive)
        ' No file is selected, so no subfolder option, no conditions and nothing to list ahead of a run; a backup always
        ' takes the whole folder, subfolders included.
        OptionRows.RowOf(chkRecursive).Visible = shape.ShowsRecursive
        spacerRecursive.Visible = shape.ShowsRecursive
        ApplyConditionsVisibility()
        btnPreview.Visible = shape.ShowsPreview
        SetBackupRowsVisible(isBackup, IsBackupDated(), chkBackupSeal.Checked)
        If isBackup Then UpdateBackupNote()
        lblChunk.Visible = isFill
        cmbChunk.Visible = isFill
        spacerFill.Visible = isFill
        lblFillNote.Visible = isFill
        If isFill Then UpdateFillNote()
        UpdateVerdict(action)
    End Sub

    ''' <summary>The read-only note of a fill (L0299): the volume the source stands on, what the run does to its free space, the
    ''' system-volume reserve, the SSD wear caveat (always shown - owner decision Q299-3, no drive-type detection) and, when
    ''' filedo.exe is not found, what to install. It is text in the page, never a message box.</summary>
    Private Sub UpdateFillNote()
        Dim lines As New List(Of String)(notes.FillLines(ReadDraft()))
        If notes.FileDoMissing() Then lines.Add(Localization.T("Для этой операции требуется FileDO. Установите компонент FileDO."))
        lblFillNote.Text = String.Join(vbCrLf, lines)
    End Sub

    ''' <summary>The read-only verdict line (D3): shown only when something is going to be deleted.</summary>
    Private Sub UpdateVerdict(action As ScheduledAction)
        Dim removes As Boolean = ScheduledEditorShape.Removes(action, chkDeleteOriginals.Checked)
        ' The safe default while files are going to be removed: Enter does not save (see BuildUi).
        AcceptButton = If(removes, Nothing, btnSave)
        lblVerdict.Visible = removes
        spacerVerdict.Visible = removes
        If Not removes Then Return
        lblVerdict.Text = notes.VerdictLine(ReadDraft())
    End Sub

    Private Sub OnScheduleChanged(sender As Object, e As EventArgs)
        If _loading Then Return
        Dim op As ScheduledOperation = ReadOperation()
        op.IntervalMinutes = ScheduleMath.NormalizeInterval(op.IntervalMinutes)
        Dim slot As DateTime = ScheduleMath.NextSlot(op.StartDate, op.AnchorMinutes, op.IntervalMinutes, DateTime.Now)
        ' The same function the engine arms from: what is shown here is what will be armed.
        If Not op.Enabled Then
            lblNextRun.Text = Localization.T("Расписание выключено: операция выполняется только вручную.")
        Else
            lblNextRun.Text = Localization.TF("Следующий запуск: {0} ({1})", slot.ToString("g", CultureInfo.CurrentCulture),
                                              ScheduledText.ScheduleText(op))
        End If
    End Sub

    ''' <summary>The autostart setting's state and the warning that goes with it (D2): the schedule works
    ''' only while the Share Manager runs, and nothing here switches the setting.</summary>
    Private Shared Function AutostartText() As String
        Return ScheduledText.AutostartLine(ScheduledAutostartState.Read(), ScheduledSettings.Paused)
    End Function

    ''' <summary>The text box shows a path, or - for a resource or Google Drive - its name and folder, read-only.</summary>
    Private Shared Sub ShowLocation(box As TextBox, location As ScheduledLocation)
        box.Text = ScheduledLocationEditor.Display(location)
        box.ReadOnly = Not ScheduledLocationEditor.IsTypeable(location)
    End Sub

    ''' <summary>What the box means now: the picked resource or Google Drive, or the path typed into it.</summary>
    Private Shared Function ReadLocation(box As TextBox, location As ScheduledLocation) As ScheduledLocation
        If Not ScheduledLocationEditor.IsTypeable(location) Then Return location.Clone()
        Return ScheduledLocationEditor.Parse(box.Text, True)
    End Function

    ''' <summary>Makes <paramref name="target"/> the location <paramref name="source"/> says; the dialog keeps the one object per side.</summary>
    Private Shared Sub Assign(target As ScheduledLocation, source As ScheduledLocation)
        target.Kind = source.Kind
        target.Path = source.Path
        target.ResourceId = source.ResourceId
        target.ResourceName = source.ResourceName
        target.Recursive = source.Recursive
        target.DriveResourceId = source.DriveResourceId
        target.DriveDeviceName = source.DriveDeviceName
    End Sub

    Private Sub PickFolder(target As TextBox, location As ScheduledLocation)
        Using dialog As New FolderBrowserDialog()
            If location.Kind = ScheduledLocationKind.Path AndAlso target.Text.Trim().Length > 0 AndAlso Directory.Exists(target.Text.Trim()) Then
                dialog.SelectedPath = target.Text.Trim()
            End If
            If dialog.ShowDialog(Me) <> DialogResult.OK Then Return
            ' A folder of this PC replaces a resource that was chosen before.
            Assign(location, ScheduledLocationEditor.WithFolder(dialog.SelectedPath, location.Recursive))
            ShowLocation(target, location)
        End Using
    End Sub

    Private Sub PickResource(target As TextBox, location As ScheduledLocation)
        ' Every usable resource is offered on every side that takes one; the backup itself stages an SFTP side (L0343).
        Using dialog As New Scheduled_Resource_Picker_Form(location)
            If dialog.ShowDialog(Me) <> DialogResult.OK Then Return
            Dim chosen As New ResourceDescriptor With {.Id = dialog.ChosenId, .DisplayName = dialog.ChosenName}
            Assign(location, ScheduledLocationEditor.WithResource(chosen, dialog.ChosenFolder, location.Recursive))
            ShowLocation(target, location)
        End Using
    End Sub

    Private Sub PickDrive(target As TextBox, location As ScheduledLocation, isSource As Boolean)
        Using dialog As New Scheduled_Drive_Picker_Form(location, isSource)
            If dialog.ShowDialog(Me) <> DialogResult.OK Then Return
            Dim recursive As Boolean = location.Recursive
            Assign(location, ScheduledLocationEditor.WithDrive(dialog.Chosen))
            location.Recursive = recursive
            ShowLocation(target, location)
            OnShapeChanged(Nothing, EventArgs.Empty)
        End Using
    End Sub

    ' --- save and preview ------------------------------------------------------------------------------

    Private Sub OnSaveClicked(sender As Object, e As EventArgs)
        ' A sealed backup (L0298): a new password replaces the stored one, an empty box keeps it; none at all is refused by
        ' the service before anything is stored, and so is a trivial one. The box text goes over as a SecureString that is
        ' disposed here; an empty box is Nothing (keep what is stored).
        Dim result As ScheduledSaveResult
        Using secret As System.Security.SecureString = SecretOf(txtBackupPassword.Text)
            result = ScheduledSaveService.Save(ReadDraft(), editing, secret, engine)
        End Using
        If result.TrivialPassword Then
            ManagerBox.Show(Me, Localization.T("Пароль слишком простой: нужно не меньше 8 символов, и не один и тот же символ."),
                            Localization.T("Операция по расписанию"), MessageBoxButtons.OK, MessageBoxIcon.Warning)
            txtBackupPassword.Focus()
            Return
        End If
        If result.Issues.Count > 0 Then
            ManagerBox.Show(Me, String.Join(vbCrLf, result.Issues.Select(Function(i) ScheduledText.IssueText(i))),
                            Localization.T("Операция по расписанию"), MessageBoxButtons.OK, MessageBoxIcon.Warning)
            If result.Issues.Any(Function(i) i.Code = ScheduledIssueCode.BackupPasswordMissing) Then txtBackupPassword.Focus()
            Return
        End If
        If result.PasswordStoreFailed Then
            ManagerBox.Show(Me, Localization.T("Не удалось сохранить пароль на этом компьютере. Операция сохранена, но запустится только после того, как пароль будет сохранён."),
                            Localization.T("Операция по расписанию"), MessageBoxButtons.OK, MessageBoxIcon.Warning)
        End If
        txtBackupPassword.Text = ""
        SavedId = result.SavedId
        DialogResult = DialogResult.OK
        Close()
    End Sub

    ''' <summary>The box text as a read-only SecureString; Nothing for an empty box.</summary>
    Private Shared Function SecretOf(text As String) As System.Security.SecureString
        If String.IsNullOrEmpty(text) Then Return Nothing
        Dim secret As New System.Security.SecureString()
        For Each ch As Char In text
            secret.AppendChar(ch)
        Next
        secret.MakeReadOnly()
        Return secret
    End Function

    Private Async Sub OnPreviewClicked(sender As Object, e As EventArgs)
        If _previewing Then Return
        _previewing = True
        btnPreview.Enabled = False
        Try
            Dim outcome As ScheduledPreviewOutcome = Await ScheduledPreviewService.RunAsync(ReadDraft(), editing, engine, previewCancel.Token)
            If IsDisposed Then Return
            ShowPreview(outcome)
        Catch ex As Exception
            AppFileLogger.LogException("Scheduled operations: preview", ex)
        Finally
            _previewing = False
            If Not IsDisposed Then btnPreview.Enabled = True
        End Try
    End Sub

    Private Sub ShowPreview(outcome As ScheduledPreviewOutcome)
        Select Case outcome.Kind
            Case ScheduledPreviewKind.Issues
                ManagerBox.Show(Me, String.Join(vbCrLf, outcome.Issues.Select(Function(i) ScheduledText.IssueText(i))),
                                Localization.T("Что будет выполнено сейчас"), MessageBoxButtons.OK, MessageBoxIcon.Information)
            Case ScheduledPreviewKind.Problem
                ManagerBox.Show(Me, Localization.TF("Папка недоступна: {0}", outcome.Preview.Problem.Detail),
                                Localization.T("Что будет выполнено сейчас"), MessageBoxButtons.OK, MessageBoxIcon.Information)
            Case ScheduledPreviewKind.DriveSource
                ManagerBox.Show(Me, Localization.T("Что придёт через Google Drive, станет известно при запуске."),
                                Localization.T("Что будет выполнено сейчас"), MessageBoxButtons.OK, MessageBoxIcon.Information)
            Case ScheduledPreviewKind.Files
                Using dialog As New Scheduled_Preview_Form(outcome.Preview)
                    dialog.ShowDialog(Me)
                End Using
            Case Else
                ' Failed (already logged by the service) and Cancelled (the dialog closed): nothing is shown, as before.
        End Select
    End Sub

End Class

''' <summary>The read-only "what would run now" list of the editor (D6): a capped listing and a summary line.</summary>
Friend NotInheritable Class Scheduled_Preview_Form
    Inherits Form

    Private _iconHandle As IntPtr

    Friend Sub New(result As ScheduledPreview)
        SuspendLayout()
        UiLanguage.ApplyTo(Me)
        Text = Localization.T("Что будет выполнено сейчас")
        Icon = ShareIcons.CreateIcon(_iconHandle)
        AddHandler FormClosed, Sub() ShareIcons.FreeIcon(Icon, _iconHandle)
        FormBorderStyle = FormBorderStyle.Sizable
        MinimizeBox = False
        MaximizeBox = False
        ShowInTaskbar = False
        StartPosition = FormStartPosition.CenterParent
        ClientSize = New Size(560, 420)

        Dim summary As New Label With {.Dock = DockStyle.Top, .AutoSize = True, .Padding = New Padding(12, 10, 12, 6),
            .Text = Localization.TF("Будет обработано файлов: {0}; будет пропущено: {1}; всего {2} МБ.",
                                    result.WouldAct, result.WouldSkip, CInt(result.Bytes \ (1024L * 1024L)))}
        Dim list As New ListBox With {.Dock = DockStyle.Fill, .IntegralHeight = False, .HorizontalScrollbar = True,
            .Name = "lstSchedPreview", .AccessibleName = Localization.T("Что будет выполнено сейчас")}
        list.Items.AddRange(result.Lines.Cast(Of Object)().ToArray())
        ' The one answer rides the shared bottom row (ticket 243 T-8b batch C); the "first N shown" line is not an answer and
        ' sits above it. Escape and Enter both close, as before - the window changes nothing.
        Dim close As New Button With {.Text = Localization.T("Закрыть"), .DialogResult = DialogResult.Cancel, .Name = "btnSchedPreviewClose"}
        Dim row As New DialogButtonRow() With {.Dock = DockStyle.Bottom, .Name = "btnSchedPreviewButtons", .Padding = New Padding(12, 8, 12, 8)}
        DpiLayout.AddAnswer(row, close, DialogButtonRole.Dismissing, "action.cancel")
        Controls.Add(list)
        Controls.Add(summary)
        If result.Truncated Then
            Controls.Add(New Label With {.Dock = DockStyle.Bottom, .AutoSize = True, .Padding = New Padding(12, 6, 12, 0),
                .Name = "lblSchedPreviewTruncated", .Text = Localization.TF("Показаны первые {0}.", ScheduledExecutor.PreviewLineCap)})
        End If
        Controls.Add(row)
        row.Bind(Me)
        ResumeLayout(True)
        DpiLayout.ApplyAutoScale(Me)
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        DpiLayout.ClampToWorkingArea(Me)
    End Sub

End Class
