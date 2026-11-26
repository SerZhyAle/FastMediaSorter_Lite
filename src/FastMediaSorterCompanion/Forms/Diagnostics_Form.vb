Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Drawing
Imports System.Runtime.InteropServices
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>
''' "Проверить, всё ли работает" (ticket FMSWIN-0379 P2, Q379-3): a modeless window, one per main window, that lists per
''' installed part each check of table 3.2 with its verdict, the reason in words and at most one action. The run reads
''' only (<see cref="DiagnosticsRunner"/>); every action is raised to the main window, which maps it to an entry point
''' that already exists. The connect-back test has its own button and is never part of the run.
'''
''' No exception text reaches the window: a failure is logged and a fixed sentence is shown.
''' </summary>
Public NotInheritable Class Diagnostics_Form
    Inherits Form

    ''' <summary>A line's action button was pressed; the main window runs the action.</summary>
    Friend Event ActionRequested(line As DiagnosticLine)

    Private ReadOnly _scroll As Panel
    Private ReadOnly _list As TableLayoutPanel
    Private ReadOnly _lblState As Label
    Private ReadOnly _commands As FlowLayoutPanel
    Private ReadOnly _btnRunAgain As Button
    Private ReadOnly _btnInternet As Button
    Private ReadOnly _btnCopy As Button
    Private ReadOnly _answerRow As DialogButtonRow
    Private ReadOnly _reasonLabels As New List(Of Label)()
    Private ReadOnly _partHeadings As New Dictionary(Of DiagnosticPart, Control)()
    Private _boldFont As Font
    Private _iconHandle As IntPtr

    Private _lines As New List(Of DiagnosticLine)()
    Private _internetLine As DiagnosticLine
    Private _running As Boolean
    Private _internetHost As String = ""
    Private _internetPort As Integer
    Private _focusPart As DiagnosticPart?

    ''' <summary>The status the last run read (Nothing when the worker did not answer or was not asked).</summary>
    Friend ReadOnly Property LastStatus As WorkerStatus

    Friend Sub New()
        ' Script font + text direction for the active language, before any control exists.
        UiLanguage.ApplyTo(Me)
        Text = Localization.T("Проверка работы")
        Name = "Diagnostics_Form"
        Icon = ShareIcons.CreateIcon(_iconHandle)
        FormBorderStyle = FormBorderStyle.Sizable
        MinimizeBox = False
        MaximizeBox = True
        ShowInTaskbar = False
        StartPosition = FormStartPosition.Manual
        ClientSize = New Size(640, 560)
        MinimumSize = New Size(420, 320)

        _boldFont = New Font(Font, FontStyle.Bold)

        _lblState = New Label With {.Name = "diagState", .AutoSize = True, .Dock = DockStyle.Top, .UseMnemonic = False,
            .Padding = New Padding(14, 10, 14, 4), .Text = ""}

        _list = New TableLayoutPanel With {.Name = "diagLines", .Dock = DockStyle.Top, .AutoSize = True,
            .AutoSizeMode = AutoSizeMode.GrowAndShrink, .ColumnCount = 1, .Padding = New Padding(14, 4, 14, 10)}
        _list.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100.0F))
        _scroll = New Panel With {.Name = "diagScroll", .Dock = DockStyle.Fill, .AutoScroll = True}
        _scroll.Controls.Add(_list)
        AddHandler _scroll.Resize, Sub() FitReasons()

        _btnRunAgain = CommandButton("diagRunAgain", Localization.T("Проверить снова"), "action.refresh")
        AddHandler _btnRunAgain.Click, Sub() StartRun()
        _btnInternet = CommandButton("diagInternet", Localization.T("Проверить доступ из интернета"), "system.internet")
        _btnInternet.Visible = False
        AddHandler _btnInternet.Click, AddressOf OnInternetTest
        _btnCopy = CommandButton("diagCopy", Localization.T("Копировать для поддержки"), "action.copy")
        AddHandler _btnCopy.Click, AddressOf OnCopy
        _commands = New FlowLayoutPanel With {.Name = "diagCommands", .Dock = DockStyle.Bottom, .AutoSize = True,
            .AutoSizeMode = AutoSizeMode.GrowAndShrink, .WrapContents = True, .Padding = New Padding(14, 6, 14, 0)}
        _commands.Controls.Add(_btnRunAgain)
        _commands.Controls.Add(_btnInternet)
        _commands.Controls.Add(_btnCopy)

        ' Close is the window's one answer and Escape's target (BUTTONS 2.0 sections 3 and 4). A modeless window is not
        ' closed by a DialogResult, so the button closes it itself.
        Dim close As New Button With {.Name = "diagClose", .Text = Localization.T("Закрыть")}
        AddHandler close.Click, Sub() Me.Close()
        _answerRow = New DialogButtonRow() With {.Dock = DockStyle.Bottom, .Name = "diagButtons", .Padding = New Padding(14, 4, 14, 10)}
        DpiLayout.AddAnswer(_answerRow, close, DialogButtonRole.Dismissing, "nav.close")

        Controls.Add(_scroll)
        Controls.Add(_lblState)
        Controls.Add(_commands)
        ' Last in the collection: the docked row takes its edge first.
        Controls.Add(_answerRow)
        _answerRow.Bind(Me, bindAccept:=False)

        AddHandler FormClosed, Sub()
                                   ShareIcons.FreeIcon(Icon, _iconHandle)
                                   _iconHandle = IntPtr.Zero
                                   If _boldFont IsNot Nothing Then _boldFont.Dispose()
                                   _boldFont = Nothing
                               End Sub

        ThemeService.Attach(Me)
        DpiLayout.ApplyAutoScale(Me)   ' last, once every child exists - see DpiLayout
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        DpiLayout.CenterOnOwner(Me)
        DpiLayout.ClampToWorkingArea(Me)
    End Sub

    Private Shared Function CommandButton(name As String, caption As String, glyph As String) As Button
        Dim b As New Button With {.Name = name, .Text = caption, .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink,
            .Padding = New Padding(8, 2, 8, 2), .Margin = New Padding(0, 0, 6, 4)}
        ButtonGlyphs.Apply(b, glyph)
        Return b
    End Function

    ' --- the run ---------------------------------------------------------------------------------------

    ''' <summary>Starts a run unless one is going. The internet line belongs to the last connect-back test and is
    ''' dropped with the old result.</summary>
    Friend Sub StartRun()
        If _running OrElse IsDisposed Then Return
        Dim t As Task = RunAsync()
    End Sub

    ''' <summary>After the next run lands, scrolls to this part's heading ("С телефона не подключается": SFTP first).</summary>
    Friend Sub FocusPartAfterRun(part As DiagnosticPart)
        _focusPart = part
        If Not _running Then ApplyFocusPart()
    End Sub

    Private Async Function RunAsync() As Task
        _running = True
        _btnRunAgain.Enabled = False
        _btnInternet.Visible = False
        _internetLine = Nothing
        _lblState.Text = Localization.T("Идёт проверка..")
        ShowLines(New List(Of DiagnosticLine)())
        Dim runner As New DiagnosticsRunner()
        Dim finished As Boolean = False
        Try
            Await runner.RunAsync(Sub()
                                      If IsDisposed Then Return
                                      ShowLines(runner.CompletedLines())
                                  End Sub)
            finished = True
        Catch ex As Exception
            AppFileLogger.LogException("Diagnostics: the run", ex)
        Finally
            _running = False
        End Try
        If IsDisposed Then Return
        _btnRunAgain.Enabled = True
        If finished Then
            ShowLines(runner.CompletedLines())
            _LastStatus = runner.Status
            SetInternetTarget(runner.Readings.SftpInstalled, runner.Status)
            _lblState.Text = Localization.T("Проверка закончена.")
        Else
            _lblState.Text = Localization.T("Не удалось выполнить проверку.")
        End If
        RememberEnvelope()
        ApplyFocusPart()
    End Function

    ''' <summary>The connect-back button's condition is the main window's own (<c>RefreshTestButton</c>): the SFTP part is
    ''' installed and the last status runs with a known external address that is not behind a carrier NAT.</summary>
    Private Sub SetInternetTarget(sftpInstalled As Boolean, st As WorkerStatus)
        _internetHost = ""
        _internetPort = 0
        Dim reach As WorkerReachability = If(st IsNot Nothing, st.Reachability, Nothing)
        If sftpInstalled AndAlso st IsNot Nothing AndAlso st.Running AndAlso reach IsNot Nothing AndAlso
           Not reach.IsCgnat AndAlso Not String.IsNullOrEmpty(reach.ExternalHost) Then
            _internetHost = reach.ExternalHost
            _internetPort = If(reach.ExternalPort > 0, reach.ExternalPort, st.ListenPort)
        End If
        _btnInternet.Visible = _internetHost.Length > 0 AndAlso _internetPort > 0
    End Sub

    ''' <summary>The test seam and the run's own painter: shows <paramref name="lines"/> as they are, without reading
    ''' anything. <paramref name="internetOffered"/> shows the connect-back button (the test sets it; a run decides it
    ''' from the status it read).</summary>
    Friend Sub ShowLinesForTest(lines As IEnumerable(Of DiagnosticLine), internetOffered As Boolean)
        ShowLines(New List(Of DiagnosticLine)(lines))
        _btnInternet.Visible = internetOffered
        _lblState.Text = Localization.T("Проверка закончена.")
    End Sub

    Private Sub ShowLines(lines As List(Of DiagnosticLine))
        _lines = If(lines, New List(Of DiagnosticLine)())
        Render()
    End Sub

    ''' <summary>The lines of the window: the run's, with the connect-back line after the last SFTP line.</summary>
    Private Function AllLines() As List(Of DiagnosticLine)
        Dim result As New List(Of DiagnosticLine)(_lines)
        If _internetLine IsNot Nothing Then
            ' The list is in the parts' order: the line goes after the last line of Background or SFTP.
            Dim at As Integer = 0
            For i As Integer = 0 To result.Count - 1
                If result(i).Part <= DiagnosticPart.Sftp Then at = i + 1
            Next
            result.Insert(at, _internetLine)
        End If
        Return result
    End Function

    ' --- rendering -------------------------------------------------------------------------------------

    Private Sub Render()
        If IsDisposed Then Return
        Dim palette As ThemePalette = ThemeService.Palette
        _scroll.SuspendLayout()
        _list.SuspendLayout()
        Try
            Dim old As New List(Of Control)()
            For Each c As Control In _list.Controls
                old.Add(c)
            Next
            _list.Controls.Clear()
            _list.RowStyles.Clear()
            For Each c As Control In old
                c.Dispose()
            Next
            _reasonLabels.Clear()
            _partHeadings.Clear()

            Dim row As Integer = 0
            Dim lastPart As Integer = -1
            For Each line As DiagnosticLine In AllLines()
                If CInt(line.Part) <> lastPart Then
                    lastPart = CInt(line.Part)
                    Dim heading As New Label With {.Name = "diagPart_" & DiagnosticsModel.PartToken(line.Part), .AutoSize = True,
                        .Font = _boldFont, .UseMnemonic = False, .Text = DiagnosticsModel.PartTitle(line.Part),
                        .Margin = New Padding(0, LogicalToDeviceUnits(If(row > 0, 12, 2)), 0, LogicalToDeviceUnits(4))}
                    _partHeadings(line.Part) = heading
                    AddRow(heading, row)
                End If
                AddRow(BuildLine(line, palette), row)
            Next
        Finally
            _list.ResumeLayout(True)
            _scroll.ResumeLayout(True)
        End Try
        FitReasons()
    End Sub

    Private Sub AddRow(c As Control, ByRef row As Integer)
        _list.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        _list.RowCount = row + 1
        _list.Controls.Add(c, 0, row)
        row += 1
    End Sub

    Private Function BuildLine(line As DiagnosticLine, palette As ThemePalette) As Control
        Dim t As New TableLayoutPanel With {.AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .Dock = DockStyle.Fill,
            .ColumnCount = 3, .Margin = New Padding(0, 0, 0, LogicalToDeviceUnits(8))}
        t.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100.0F))
        t.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))

        Dim ink As Color = VerdictColor(line.Verdict, palette)
        Dim mark As New Label With {.AutoSize = True, .Text = VerdictMark(line.Verdict), .ForeColor = ink,
            .Margin = New Padding(0, 0, LogicalToDeviceUnits(6), 0)}
        Dim title As New Label With {.AutoSize = True, .Text = line.Title, .UseMnemonic = False,
            .Margin = New Padding(0, 0, LogicalToDeviceUnits(12), 0)}
        Dim verdict As New Label With {.AutoSize = True, .Text = DiagnosticsModel.VerdictCaption(line.Verdict), .ForeColor = ink,
            .Font = _boldFont, .UseMnemonic = False, .Margin = New Padding(0)}
        t.Controls.Add(mark, 0, 0)
        t.Controls.Add(title, 1, 0)
        t.Controls.Add(verdict, 2, 0)
        _reasonLabels.Add(title)

        Dim nextRow As Integer = 1
        If Not String.IsNullOrWhiteSpace(line.Reason) Then
            Dim reason As New Label With {.AutoSize = True, .Text = line.Reason, .UseMnemonic = False,
                .ForeColor = palette.TextMuted, .Margin = New Padding(0, LogicalToDeviceUnits(2), 0, 0)}
            t.Controls.Add(reason, 1, nextRow)
            t.SetColumnSpan(reason, 2)
            _reasonLabels.Add(reason)
            nextRow += 1
        End If

        If line.Action <> DiagnosticAction.None AndAlso Not String.IsNullOrEmpty(line.ActionText) Then
            Dim captured As DiagnosticLine = line
            Dim button As New Button With {.Name = "diagAction_" & DiagnosticsModel.CheckToken(line.Check), .AutoSize = True,
                .AutoSizeMode = AutoSizeMode.GrowAndShrink, .Text = line.ActionText,
                .Padding = New Padding(LogicalToDeviceUnits(8), LogicalToDeviceUnits(2), LogicalToDeviceUnits(8), LogicalToDeviceUnits(2)),
                .Margin = New Padding(0, LogicalToDeviceUnits(4), 0, 0)}
            ButtonGlyphs.Apply(button, ActionGlyph(line.Action))
            AddHandler button.Click, Sub() RaiseEvent ActionRequested(captured)
            Dim holder As New FlowLayoutPanel With {.AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .WrapContents = True,
                .Dock = DockStyle.Fill, .Margin = New Padding(0)}
            holder.Controls.Add(button)
            t.Controls.Add(holder, 1, nextRow)
            t.SetColumnSpan(holder, 2)
        End If
        Return t
    End Function

    ''' <summary>The title and the reason wrap at the width the list has, so nothing reaches past the window's edge.</summary>
    Private Sub FitReasons()
        If _scroll Is Nothing OrElse IsDisposed Then Return
        Dim width As Integer = Math.Max(LogicalToDeviceUnits(200), _scroll.ClientSize.Width - _list.Padding.Horizontal - LogicalToDeviceUnits(140))
        For Each l As Label In _reasonLabels
            Dim limit As New Size(width, 0)
            If l.MaximumSize <> limit Then l.MaximumSize = limit
        Next
    End Sub

    Private Sub ApplyFocusPart()
        If Not _focusPart.HasValue OrElse IsDisposed Then Return
        Dim heading As Control = Nothing
        If _partHeadings.TryGetValue(_focusPart.Value, heading) Then
            _scroll.ScrollControlIntoView(heading)
            _focusPart = Nothing
        End If
    End Sub

    Private Shared Function VerdictMark(verdict As DiagnosticVerdict) As String
        Select Case verdict
            Case DiagnosticVerdict.Works : Return ChrW(&H25CF)    ' black circle
            Case DiagnosticVerdict.Fails : Return ChrW(&H25A0)    ' black square
            Case Else : Return ChrW(&H25CB)                       ' white circle
        End Select
    End Function

    Private Shared Function VerdictColor(verdict As DiagnosticVerdict, palette As ThemePalette) As Color
        Select Case verdict
            Case DiagnosticVerdict.Works : Return palette.Success
            Case DiagnosticVerdict.Fails : Return palette.Danger
            Case Else : Return palette.TextMuted
        End Select
    End Function

    Private Shared Function ActionGlyph(action As DiagnosticAction) As String
        Select Case action
            Case DiagnosticAction.EnableAutostart, DiagnosticAction.EnableServerFeatures, DiagnosticAction.ResumeSchedule : Return "action.run"
            Case DiagnosticAction.PortRepair : Return "action.share"
            Case DiagnosticAction.RevealNetworkPort, DiagnosticAction.InternetInstructions : Return "system.internet"
            Case DiagnosticAction.WorkerDetails : Return "app.help"
            Case Else : Return "nav.forward"
        End Select
    End Function

    ' --- the connect-back (own button) -----------------------------------------------------------------

    Private Sub OnInternetTest(sender As Object, e As EventArgs)
        If _running OrElse _internetHost.Length = 0 OrElse _internetPort <= 0 Then Return
        Dim verdict As DiagnosticVerdict = DiagnosticVerdict.NotChecked
        Dim reason As String = ""
        Try
            Using dlg As New Share_Access_Test_Form(_internetHost, _internetPort)
                dlg.ShowDialog(Me)
                reason = dlg.ResultLine
                verdict = InternetVerdict(dlg.Outcome)
            End Using
        Catch ex As Exception
            AppFileLogger.LogException("Diagnostics: the internet access test", ex)
            verdict = DiagnosticVerdict.NotChecked
            reason = ""
        End Try
        If IsDisposed Then Return
        _internetLine = DiagnosticsModel.InternetLine(verdict, reason)
        Render()
        RememberEnvelope()
    End Sub

    ''' <summary>Only the server's own SSH answer is a pass; a refused or unanswered connect is a failure; anything that
    ''' answers but is not the server, a peer that hung up before the banner, or a test that did not finish is "could not
    ''' check" (the probe leaves from this PC, SHARE-SESSION 1.3 (iii)).</summary>
    Friend Shared Function InternetVerdict(outcome As SftpProbe.ProbeResult?) As DiagnosticVerdict
        If Not outcome.HasValue Then Return DiagnosticVerdict.NotChecked
        Select Case outcome.Value
            Case SftpProbe.ProbeResult.SshOk : Return DiagnosticVerdict.Works
            Case SftpProbe.ProbeResult.Refused, SftpProbe.ProbeResult.Timeout : Return DiagnosticVerdict.Fails
            Case Else : Return DiagnosticVerdict.NotChecked
        End Select
    End Function

    ' --- the support copy ------------------------------------------------------------------------------

    Private Function EnvelopeJson() As String
        Dim os As String = ""
        Dim arch As String = ""
        Try
            os = Environment.OSVersion.VersionString
            arch = RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant()
        Catch
        End Try
        Return DiagnosticsModel.ToEnvelopeJson(AllLines(), AppFileLogger.VersionText(), EditionToken(), DateTime.UtcNow,
                                               os, arch, Localization.CurrentCode)
    End Function

    ''' <summary>The send-logs flow (P3) attaches the last completed result of this session.</summary>
    Private Sub RememberEnvelope()
        Try
            DiagnosticsModel.LastEnvelopeJson = EnvelopeJson()
        Catch ex As Exception
            AppFileLogger.LogException("Diagnostics: building the report", ex)
        End Try
    End Sub

    Private Shared Function EditionToken() As String
        Try
            If AutostartManager.IsPackaged() Then Return "store"
            Return If(ServiceControl.IsOrdinaryEdition(), "user", "server")
        Catch
            Return ""
        End Try
    End Function

    Private Sub OnCopy(sender As Object, e As EventArgs)
        Dim ok As Boolean = False
        Try
            Dim json As String = EnvelopeJson()
            DiagnosticsModel.LastEnvelopeJson = json
            ok = SecureClipboard.TrySetDataObject(New DataObject(DataFormats.UnicodeText, json))
        Catch ex As Exception
            AppFileLogger.LogException("Diagnostics: copying the report", ex)
        End Try
        _lblState.Text = If(ok,
            Localization.T("Результат скопирован в буфер обмена. Вставьте его в письмо в поддержку."),
            Localization.T("Не удалось скопировать результат."))
    End Sub

End Class
