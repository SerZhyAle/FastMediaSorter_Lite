#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Drawing
Imports System.Globalization
Imports System.Linq
Imports System.Text
Imports System.Threading.Tasks
Imports System.Windows.Forms

' FMSWIN-0387 P2: the External control window (WINDOW.md sections 3, 4 and 7), one class for both Windows programs. It replaces the modal
' RemoteControlSettingsForm of the viewer and the Share Manager: top-level, non-modal, resizable, ONE instance per program, no Save, Apply,
' OK or Refresh button, a single `close`. It keeps itself current: a poll every 3 seconds, the program's own events (the switch changed in
' Settings, a request opened or answered) and a read after each change of its own.
'
' Sections, in the fixed order of WINDOW.md section 4, each a titled collapsible group named externalControlT1 .. externalControlT5 (the names
' are what the help map keys its F1 anchors on):
'   T1 This device           the switch, one state line, at most one action (open-exchange / sign-in)
'   T2 Waiting for answer    hidden unless a request waits; allow / decline
'   T3 Who can control       t3-off alone while the switch is off; else one expandable row per device with the tick and, under a ticked
'                            device, one class row (three-way choice) per class in which the program has a remote verb
'   T4 Commands accepted     collapsed, read-only
'   T5 Recent requests       the 20 newest lines, newest first; open-log shows the whole log in a read-only window
'
' The window names neither the viewer's host nor the Share Manager's agent: everything it reads, writes or asks comes through one
' ExternalControlPorts (ExternalControlPorts.vb). Words come from ExternalControlWords only; the decisions (the state line, the class rows,
' the tick defaults, the always-confirmation, the log lines) are ExternalControlModel's. This file holds what a window holds: layout, focus,
' threading and the order of events.
'
' Rules this file keeps (each was a defect once somewhere in the product):
'   * A read of the host runs on a worker thread; a snapshot is applied on the UI thread, and a result that arrives after the window was
'     closed is dropped. A second request while one runs is remembered and repeated once, never queued in a stack.
'   * T3 is rebuilt only when what it shows changed (a signature of the snapshot), never on every poll, and a rebuild keeps the scroll
'     position and the focused control (by Name). While the person's own change is being written or confirmed, T3 is not rebuilt.
'   * A change that cannot be saved restores the choice shown before it and says save-failed under the row (WINDOW.md T3).
'   * Choosing a device or a class is checked against the directory again on the worker before it is written (a device that left in the
'     meantime is not ticked), as the old dialog did.
'   * The switch is written ONLY through ExternalControlPorts.Switch.SetByPerson, from the person's own click (REMOTE-CONTROL rule 8).
'
' Whole-file "#If Not NETFRAMEWORK": the feature is not in the x86 fallback, and no net48 project lists this file.

''' <summary>The External control window. Open it with <see cref="ShowOrActivate"/>; there is never a second one in a program.</summary>
Friend NotInheritable Class ExternalControlForm
    Inherits Form

    ''' <summary>Default and minimum client size in 96-dpi pixels (the spec's 720 x 600 and 560 x 480).</summary>
    Friend Const DefaultWidth As Integer = 720
    Friend Const DefaultHeight As Integer = 600
    Friend Const MinimumWidth As Integer = 560
    Friend Const MinimumHeight As Integer = 480
    Friend Const PollMilliseconds As Integer = 3000

    Private Const LogTail As Integer = 200
    Private Const FullLogTail As Integer = 5000
    Private Const SummaryCut As Integer = 100
    Private Const WrapTag As String = "external-control-wrap"
    Private Const Separator As String = " - "

    Private Shared _current As ExternalControlForm

    Private ReadOnly _ports As ExternalControlPorts
    Private ReadOnly _scroll As New Panel With {.Name = "externalControlScroll", .Dock = DockStyle.Fill, .AutoScroll = True}
    Private ReadOnly _stack As New TableLayoutPanel With {
        .Name = "externalControlStack", .ColumnCount = 1, .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink,
        .Dock = DockStyle.Top, .Padding = New Padding(12)}
    Private ReadOnly _t1 As ExternalControlGroup
    Private ReadOnly _t2 As ExternalControlGroup
    Private ReadOnly _t3 As ExternalControlGroup
    Private ReadOnly _t4 As ExternalControlGroup
    Private ReadOnly _t5 As ExternalControlGroup
    Private ReadOnly _switch As CheckBox
    Private ReadOnly _state As Label
    Private ReadOnly _t1Feedback As Label
    Private ReadOnly _action As Button
    Private ReadOnly _t5Lines As TableLayoutPanel
    Private ReadOnly _openLog As Button
    Private ReadOnly _watch As New System.Windows.Forms.Timer With {.Interval = PollMilliseconds}
    Private ReadOnly _deviceExpanded As New Dictionary(Of String, Boolean)(StringComparer.Ordinal)

    Private _logWindow As ExternalControlLogForm
    Private _actionKind As ExternalControlActionKind
    Private _glyphKind As ExternalControlActionKind = ExternalControlActionKind.None
    Private _refreshing As Boolean
    Private _again As Boolean
    Private _applying As Boolean
    Private _writing As Boolean
    Private _switchBusy As Boolean
    Private _scrollToT3 As Boolean
    Private _t2Signature As String = Nothing
    Private _t3Signature As String = Nothing
    Private _t4Signature As String = Nothing
    Private _t5Signature As String = Nothing

    ' ---- opening ------------------------------------------------------------------------------------------------------------

    ''' <summary>Shows the window, or brings the open one to the front. <paramref name="atT3"/> scrolls T3 into view (the Settings group's
    ''' entry to the list of devices). <paramref name="owner"/> may be Nothing: the window then has its own taskbar button.</summary>
    Friend Shared Sub ShowOrActivate(owner As IWin32Window, ports As ExternalControlPorts, Optional atT3 As Boolean = False)
        If ports Is Nothing Then Throw New ArgumentNullException(NameOf(ports))
        If ports.Switch Is Nothing OrElse ports.Entries Is Nothing OrElse ports.ReadLog Is Nothing Then
            Throw New ArgumentException("The switch, the entries and the log reader are required.", NameOf(ports))
        End If
        Dim existing As ExternalControlForm = _current
        If existing IsNot Nothing AndAlso Not existing.IsDisposed Then
            If existing.WindowState = FormWindowState.Minimized Then existing.WindowState = FormWindowState.Normal
            existing.Activate()
            If atT3 Then existing.ScrollToT3()
            Return
        End If
        Dim window As New ExternalControlForm(ports, atT3)
        window.ShowInTaskbar = owner Is Nothing
        _current = window
        AddHandler window.FormClosed, Sub()
                                          If ReferenceEquals(_current, window) Then _current = Nothing
                                      End Sub
        If ports.ShowWindow IsNot Nothing Then
            ports.ShowWindow.Invoke(window, owner)
        Else
            window.Show(owner)
        End If
    End Sub

    Private Sub New(ports As ExternalControlPorts, scrollToT3 As Boolean)
        _ports = ports
        _scrollToT3 = scrollToT3
        Name = "ExternalControlForm"
        Text = W(ExternalControlKeys.Name)
        StartPosition = FormStartPosition.CenterParent
        ClientSize = New Size(DefaultWidth, DefaultHeight)
        MinimumSize = New Size(MinimumWidth, MinimumHeight)
        If Localization.IsRightToLeft() Then RightToLeft = RightToLeft.Yes
        Dim family As String = Localization.FontFamily()
        If family IsNot Nothing Then
            Dim scriptFont As New Font(family, Font.Size)
            Font = scriptFont
            AddHandler Disposed, Sub() scriptFont.Dispose()
        End If

        _t1 = New ExternalControlGroup("externalControlT1", W(ExternalControlKeys.T1), True)
        _t2 = New ExternalControlGroup("externalControlT2", W(ExternalControlKeys.T2), True)
        _t3 = New ExternalControlGroup("externalControlT3", W(ExternalControlKeys.T3), True)
        _t4 = New ExternalControlGroup("externalControlT4", W(ExternalControlKeys.T4), False)
        _t5 = New ExternalControlGroup("externalControlT5", W(ExternalControlKeys.T5), True)
        _t2.Visible = False
        _t4.Visible = False

        ' T1: the switch, the state line, at most one action.
        _switch = New CheckBox With {.Name = "externalControlSwitch", .AutoSize = True, .Text = W(ExternalControlKeys.Switch), .Anchor = AnchorStyles.Left}
        _state = NewText(String.Empty)
        _state.Name = "externalControlState"
        _action = New Button With {
            .Name = "externalControlAction", .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .Anchor = AnchorStyles.Left, .Visible = False}
        _t1Feedback = NewText(W(ExternalControlKeys.SaveFailed))
        _t1Feedback.Name = "externalControlT1Feedback"
        _t1Feedback.Visible = False
        _t1.Body.Controls.Add(_switch)
        _t1.Body.Controls.Add(_state)
        _t1.Body.Controls.Add(_action)
        _t1.Body.Controls.Add(_t1Feedback)

        ' T5: the lines (rebuilt) and the action that opens the whole log.
        _t5Lines = New TableLayoutPanel With {
            .Name = "externalControlT5Lines", .ColumnCount = 1, .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink,
            .Dock = DockStyle.Fill, .Margin = Padding.Empty}
        _t5Lines.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100.0F))
        _openLog = New Button With {
            .Name = "externalControlOpenLog", .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .Anchor = AnchorStyles.Left,
            .Text = W(ExternalControlKeys.OpenLog), .Margin = New Padding(0, 6, 0, 0)}
        ButtonGlyphs.Apply(_openLog, "nav.forward")
        _t5.Body.Controls.Add(_t5Lines)
        _t5.Body.Controls.Add(_openLog)

        _stack.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100.0F))
        _stack.Controls.Add(_t1)
        _stack.Controls.Add(_t2)
        _stack.Controls.Add(_t3)
        _stack.Controls.Add(_t4)
        _stack.Controls.Add(_t5)
        _scroll.Controls.Add(_stack)

        Dim closeButton As New Button With {
            .Name = "externalControlClose", .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink,
            .Text = W(ExternalControlKeys.Close), .Anchor = AnchorStyles.Right}
        ButtonGlyphs.Apply(closeButton, "nav.close", ButtonGlyphRole.Dismissing)
        Dim bar As New TableLayoutPanel With {
            .Name = "externalControlBar", .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .ColumnCount = 2, .RowCount = 1,
            .Dock = DockStyle.Bottom, .Padding = New Padding(12, 8, 12, 8)}
        bar.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100.0F))
        bar.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        bar.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        bar.Controls.Add(closeButton, 1, 0)
        CancelButton = closeButton

        ' The fill first, the bar next, the empty top band last: the band takes the top edge first, so the '?' badge sits in it.
        Controls.Add(_scroll)
        Controls.Add(bar)
        Controls.Add(ContextHelpUi.CornerBand())

        AddHandler _switch.CheckedChanged, AddressOf OnSwitchToggled
        AddHandler _action.Click, AddressOf OnActionClick
        AddHandler _openLog.Click, AddressOf OnOpenLog
        AddHandler closeButton.Click, Sub() Close()
        AddHandler _watch.Tick, AddressOf OnWatchTick
        AddHandler _scroll.SizeChanged, Sub() UpdateWrapWidths()
        AddHandler _ports.Switch.Changed, AddressOf OnExternalChange
        If _ports.Pending IsNot Nothing Then AddHandler _ports.Pending.Changed, AddressOf OnExternalChange
        AddHandler Disposed, AddressOf OnDisposedCleanup
        DialogLayout.ApplyAutoScale(Me)
    End Sub

    Private Sub OnDisposedCleanup(sender As Object, e As EventArgs)
        _watch.Stop()
        _watch.Dispose()
        If _ports.Switch IsNot Nothing Then RemoveHandler _ports.Switch.Changed, AddressOf OnExternalChange
        If _ports.Pending IsNot Nothing Then RemoveHandler _ports.Pending.Changed, AddressOf OnExternalChange
    End Sub

    ' ---- window events ------------------------------------------------------------------------------------------------------

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        ApplyRememberedBounds()
        Dim area As Rectangle = Screen.FromControl(Me).WorkingArea
        MinimumSize = WindowPlacement.BoundMinimum(MinimumSize, area)
        DialogLayout.ClampToWorkingArea(Me)
        UpdateWrapWidths()
    End Sub

    Protected Overrides Async Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        Await RefreshAsync()
        If Not IsDisposed Then _watch.Start()
    End Sub

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        MyBase.OnFormClosing(e)
        If e.Cancel OrElse _ports.SaveBounds Is Nothing Then Return
        Try
            Dim normal As Rectangle = WindowPlacement.NormalRectangle(WindowState, Bounds, RestoreBounds)
            Dim inv As CultureInfo = CultureInfo.InvariantCulture
            _ports.SaveBounds.Invoke(String.Join(",", {
                normal.X.ToString(inv), normal.Y.ToString(inv), normal.Width.ToString(inv), normal.Height.ToString(inv),
                DeviceDpi.ToString(inv), If(WindowState = FormWindowState.Maximized, "max", "normal")}))
        Catch ex As Exception When IsExpected(ex)
            AppFileLogger.WriteLine("External control window: the rectangle was not kept: " & ex.GetType().Name)
        End Try
    End Sub

    Protected Overrides Sub OnFormClosed(e As FormClosedEventArgs)
        _watch.Stop()
        If _logWindow IsNot Nothing AndAlso Not _logWindow.IsDisposed Then _logWindow.Close()
        MyBase.OnFormClosed(e)
    End Sub

    ''' <summary>The remembered rectangle (<c>x,y,width,height,dpi,state</c>): the size is applied only now, after the window has scaled itself,
    ''' and kept at its logical size across a change of DPI (WindowPlacement.SizeForDpi); a rectangle that meets no display is moved onto one.</summary>
    Private Sub ApplyRememberedBounds()
        If _ports.LoadBounds Is Nothing Then Return
        Dim saved As String = _ports.LoadBounds.Invoke()
        If String.IsNullOrWhiteSpace(saved) Then Return
        Dim parts As String() = saved.Split(","c)
        If parts.Length < 5 Then Return
        Dim inv As CultureInfo = CultureInfo.InvariantCulture
        Dim x, y, w, h As Integer
        If Not Integer.TryParse(parts(0).Trim(), NumberStyles.Integer, inv, x) OrElse
           Not Integer.TryParse(parts(1).Trim(), NumberStyles.Integer, inv, y) OrElse
           Not Integer.TryParse(parts(2).Trim(), NumberStyles.Integer, inv, w) OrElse
           Not Integer.TryParse(parts(3).Trim(), NumberStyles.Integer, inv, h) Then Return
        If w < 100 OrElse h < 100 Then Return
        Dim size As Size = WindowPlacement.SizeForDpi(w, h, WindowPlacement.ParseDpi(parts(4)), DeviceDpi)
        size = New Size(Math.Max(size.Width, MinimumSize.Width), Math.Max(size.Height, MinimumSize.Height))
        Dim placed As Rectangle = WindowPlacement.Place(New Rectangle(x, y, size.Width, size.Height), WindowPlacement.CurrentWorkAreas())
        StartPosition = FormStartPosition.Manual
        Bounds = placed
        If parts.Length > 5 AndAlso String.Equals(parts(5).Trim(), "max", StringComparison.Ordinal) Then WindowState = FormWindowState.Maximized
    End Sub

    Private Sub ScrollToT3()
        If IsDisposed Then Return
        _scroll.ScrollControlIntoView(_t3)
    End Sub

    ' ---- reading and applying -----------------------------------------------------------------------------------------------

    Private Async Sub OnWatchTick(sender As Object, e As EventArgs)
        Await RefreshAsync()
    End Sub

    ''' <summary>The switch, the controllers or a request changed somewhere (Settings, the consent prompt, the directory): any thread.</summary>
    Private Sub OnExternalChange(sender As Object, e As EventArgs)
        If IsDisposed OrElse Not IsHandleCreated Then Return
        Try
            BeginInvoke(New MethodInvoker(AddressOf RefreshAfterChange))
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is ObjectDisposedException
            ' The window closed between the check and the call: nothing to refresh.
        End Try
    End Sub

    Private Async Sub RefreshAfterChange()
        Await RefreshAsync()
    End Sub

    ''' <summary>One read of everything the window shows, then one apply. A call that comes while a read runs asks for one more read.</summary>
    Private Async Function RefreshAsync() As Task
        If IsDisposed Then Return
        If _refreshing Then
            _again = True
            Return
        End If
        _refreshing = True
        Try
            Do
                _again = False
                Dim snap As Snapshot = Nothing
                Try
                    snap = Await Task.Run(Function() ReadSnapshot())
                Catch ex As Exception When IsExpected(ex)
                    AppFileLogger.WriteLine("External control window: the read failed: " & ex.GetType().Name)
                End Try
                If IsDisposed Then Return
                If snap IsNot Nothing Then ApplySnapshot(snap)
            Loop While _again AndAlso Not IsDisposed
        Finally
            _refreshing = False
        End Try
    End Function

    Private Function ReadSnapshot() As Snapshot
        Dim snap As New Snapshot()
        snap.Listening = _ports.Switch.IsOn
        Dim entries As IReadOnlyList(Of ExternalControlEntry) = _ports.Entries.Invoke()
        If entries IsNot Nothing Then
            For Each entry As ExternalControlEntry In entries
                If entry Is Nothing Then Continue For
                Dim controllers As IReadOnlyList(Of ExternalControlController) = Array.Empty(Of ExternalControlController)()
                If snap.Listening AndAlso entry.Controllers IsNot Nothing Then
                    Dim listed As IReadOnlyList(Of ExternalControlController) = entry.Controllers.Invoke()
                    If listed IsNot Nothing Then controllers = listed
                End If
                Dim settings As RemoteControlSettings = RemoteControlSettings.Off
                If entry.ReadSettings IsNot Nothing Then
                    Dim read As RemoteControlSettings = entry.ReadSettings.Invoke()
                    If read IsNot Nothing Then settings = read
                End If
                Dim needsSignIn As Boolean = entry.NeedsSignIn IsNot Nothing AndAlso entry.NeedsSignIn.Invoke()
                Dim hasStream As Boolean = entry.HasLiveStream IsNot Nothing AndAlso entry.HasLiveStream.Invoke()
                snap.Entries.Add(New EntryView(entry, controllers, settings, needsSignIn, hasStream))
            Next
        End If
        Dim verbs As IReadOnlyList(Of RemoteControlVerbInfo) = Nothing
        If _ports.Verbs IsNot Nothing Then verbs = _ports.Verbs.Invoke()
        snap.Verbs = If(verbs, Array.Empty(Of RemoteControlVerbInfo)())
        snap.ClassRows = ExternalControlModel.ClassRows(snap.Verbs, _ports.VerbSummary)
        Dim raw As IReadOnlyList(Of String) = _ports.ReadLog.Invoke(LogTail)
        snap.Lines = ExternalControlModel.RecentLines(If(raw, Array.Empty(Of String)()), ExternalControlWords.LineWords(_ports.VerbSummary))
        If _ports.Pending IsNot Nothing Then
            Dim waiting As IReadOnlyList(Of ExternalControlPendingRequest) = _ports.Pending.Snapshot()
            If waiting IsNot Nothing Then snap.Pending = waiting
        End If
        Return snap
    End Function

    Private Sub ApplySnapshot(snap As Snapshot)
        ApplyT1(snap)
        ApplyT2(snap)
        If Not _writing Then ApplyT3(snap)
        ApplyT4(snap)
        ApplyT5(snap)
        UpdateWrapWidths()
        If _scrollToT3 Then
            _scrollToT3 = False
            ScrollToT3()
        End If
    End Sub

    ' ---- T1 -----------------------------------------------------------------------------------------------------------------

    Private Sub ApplyT1(snap As Snapshot)
        If Not _switchBusy Then
            _applying = True
            Try
                _switch.Checked = snap.Listening
            Finally
                _applying = False
            End Try
        End If
        Dim anyNeedsSignIn As Boolean = snap.Entries.Any(Function(view) view.NeedsSignIn)
        Dim anyLive As Boolean = snap.Entries.Any(Function(view) view.HasLiveStream)
        Dim choice As ExternalControlStateChoice = ExternalControlModel.ChooseState(snap.Listening, snap.Entries.Count, anyNeedsSignIn, anyLive)
        SetText(_state, W(choice.StateKey))
        Dim hasAction As Boolean = (choice.ActionKind = ExternalControlActionKind.OpenExchange AndAlso _ports.OpenExchangeSettings IsNot Nothing) OrElse
                                   (choice.ActionKind = ExternalControlActionKind.SignIn AndAlso _ports.SignIn IsNot Nothing)
        _actionKind = If(hasAction, choice.ActionKind, ExternalControlActionKind.None)
        _action.Visible = hasAction
        If hasAction Then
            Dim caption As String = W(choice.ActionKey)
            If Not String.Equals(_action.Text, caption, StringComparison.Ordinal) Then _action.Text = caption
            If _glyphKind <> choice.ActionKind Then
                _glyphKind = choice.ActionKind
                ButtonGlyphs.Apply(_action, If(choice.ActionKind = ExternalControlActionKind.OpenExchange, "app.settings", "nav.forward"))
            End If
        End If
    End Sub

    Private Async Sub OnSwitchToggled(sender As Object, e As EventArgs)
        If _applying Then Return
        Dim wanted As Boolean = _switch.Checked
        _switchBusy = True
        _switch.Enabled = False
        Dim saved As Boolean = False
        Try
            saved = Await Task.Run(Function() _ports.Switch.SetByPerson(wanted))
        Catch ex As Exception When IsExpected(ex)
            AppFileLogger.WriteLine("External control window: the switch was not written: " & ex.GetType().Name)
        End Try
        _switchBusy = False
        If IsDisposed Then Return
        _switch.Enabled = True
        _t1Feedback.Visible = Not saved
        UpdateWrapWidths()
        Await RefreshAsync()
    End Sub

    Private Sub OnActionClick(sender As Object, e As EventArgs)
        Try
            If _actionKind = ExternalControlActionKind.OpenExchange AndAlso _ports.OpenExchangeSettings IsNot Nothing Then
                _ports.OpenExchangeSettings.Invoke()
            ElseIf _actionKind = ExternalControlActionKind.SignIn AndAlso _ports.SignIn IsNot Nothing Then
                _ports.SignIn.Invoke()
            End If
        Catch ex As Exception When IsExpected(ex)
            AppFileLogger.WriteLine("External control window: the action failed: " & ex.GetType().Name)
        End Try
    End Sub

    ' ---- T2 -----------------------------------------------------------------------------------------------------------------

    Private Sub ApplyT2(snap As Snapshot)
        _t2.Visible = snap.Pending.Count > 0
        Dim signature As String = String.Join("|", snap.Pending.Select(Function(request) request.Id & "~" & request.Title & "~" & request.Detail & "~" & request.Kind))
        If String.Equals(signature, _t2Signature, StringComparison.Ordinal) Then Return
        _t2Signature = signature
        ReplaceContent(_t2.Body,
            Sub()
                For Each request As ExternalControlPendingRequest In snap.Pending
                    Dim id As String = request.Id
                    Dim row As New TableLayoutPanel With {
                        .ColumnCount = 1, .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .Dock = DockStyle.Fill, .Margin = New Padding(0, 0, 0, 8)}
                    row.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100.0F))
                    row.Controls.Add(Bolden(NewText(request.Title)))
                    If request.Detail.Length > 0 Then row.Controls.Add(NewText(request.Detail))
                    If request.Kind.Length > 0 Then row.Controls.Add(NewText(request.Kind))
                    Dim buttons As New FlowLayoutPanel With {
                        .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .Dock = DockStyle.Fill, .WrapContents = True, .Margin = Padding.Empty}
                    Dim allow As New Button With {
                        .Name = "externalControlAllow." & id, .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .Text = W(ExternalControlKeys.Allow)}
                    Dim decline As New Button With {
                        .Name = "externalControlDecline." & id, .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .Text = W(ExternalControlKeys.Decline)}
                    allow.AccessibleName = W(ExternalControlKeys.Allow) & ", " & request.Title
                    decline.AccessibleName = W(ExternalControlKeys.Decline) & ", " & request.Title
                    ButtonGlyphs.Apply(allow, "action.confirm", ButtonGlyphRole.Affirmative)
                    ButtonGlyphs.Apply(decline, "action.cancel", ButtonGlyphRole.Dismissing)
                    AddHandler allow.Click, Sub() AnswerRequest(id, True)
                    AddHandler decline.Click, Sub() AnswerRequest(id, False)
                    buttons.Controls.Add(allow)
                    buttons.Controls.Add(decline)
                    row.Controls.Add(buttons)
                    _t2.Body.Controls.Add(row)
                Next
            End Sub)
    End Sub

    Private Async Sub AnswerRequest(id As String, allow As Boolean)
        Try
            If _ports.Pending IsNot Nothing Then _ports.Pending.Answer(id, allow)
        Catch ex As Exception When IsExpected(ex)
            AppFileLogger.WriteLine("External control window: the answer was not delivered: " & ex.GetType().Name)
        End Try
        If Not IsDisposed Then Await RefreshAsync()
    End Sub

    ' ---- T3 -----------------------------------------------------------------------------------------------------------------

    Private Sub ApplyT3(snap As Snapshot)
        Dim signature As String = T3Signature(snap)
        If String.Equals(signature, _t3Signature, StringComparison.Ordinal) Then Return
        _t3Signature = signature
        Dim focusName As String = FocusedControlName()
        Dim scrollY As Integer = -_scroll.AutoScrollPosition.Y
        ReplaceContent(_t3.Body,
            Sub()
                If Not snap.Listening Then
                    _t3.Body.Controls.Add(NewText(W(ExternalControlKeys.T3Off)))
                    Return
                End If
                Dim any As Boolean = False
                For Each view As EntryView In snap.Entries
                    If view.Controllers.Count = 0 Then Continue For
                    any = True
                    If snap.Entries.Count > 1 Then _t3.Body.Controls.Add(Bolden(NewText(view.Entry.DisplayName)))
                    For Each controller As ExternalControlController In view.Controllers
                        _t3.Body.Controls.Add(BuildDevice(snap, view, controller))
                    Next
                Next
                If Not any Then _t3.Body.Controls.Add(NewText(W(ExternalControlKeys.T3Empty)))
            End Sub)
        _scroll.AutoScrollPosition = New Point(0, scrollY)
        If focusName.Length > 0 Then FocusByName(focusName)
    End Sub

    Private Function T3Signature(snap As Snapshot) As String
        Dim sb As New StringBuilder()
        sb.Append(snap.Listening).Append("#").Append(_ports.Ask IsNot Nothing)
        For Each row As ExternalControlClassRow In snap.ClassRows
            sb.Append("|C").Append(CInt(row.Risk)).Append("~").Append(row.SummaryLine(SummaryCut))
        Next
        For Each view As EntryView In snap.Entries
            sb.Append("#E").Append(view.Entry.Id).Append("~").Append(view.Entry.DisplayName)
            For Each controller As ExternalControlController In view.Controllers
                sb.Append("|D").Append(controller.DeviceId).Append("~").Append(controller.KeyId).Append("~").Append(controller.DeviceName)
                sb.Append("~").Append(controller.Program).Append("~").Append(controller.IsOnline)
                sb.Append("~").Append(If(controller.IsOnline, String.Empty, controller.LastSeen))
                Dim grant As RemoteControlGrant = ExternalControlModel.GrantOf(view.Settings, view.Entry.Id, controller.DeviceId, controller.KeyId)
                If grant Is Nothing Then
                    sb.Append("~-")
                Else
                    For Each risk As RemoteControlRisk In RemoteControlRisks.All
                        sb.Append("~").Append(CInt(ExternalControlModel.ChoiceOf(grant, risk)))
                    Next
                End If
            Next
        Next
        Return sb.ToString()
    End Function

    Private Function BuildDevice(snap As Snapshot, view As EntryView, controller As ExternalControlController) As Control
        Dim key As String = DeviceKey(view.Entry.Id, controller.DeviceId)
        Dim grant As RemoteControlGrant = ExternalControlModel.GrantOf(view.Settings, view.Entry.Id, controller.DeviceId, controller.KeyId)
        Dim expanded As Boolean
        If Not _deviceExpanded.TryGetValue(key, expanded) Then
            expanded = ExternalControlModel.HoldsGrants(grant)
            _deviceExpanded(key) = expanded
        End If
        Dim device As New ExternalControlGroup("externalControlDevice." & key, DeviceCaption(controller), expanded)
        device.Margin = New Padding(0, 0, 0, 4)
        AddHandler device.ExpandedChanged, Sub() _deviceExpanded(key) = device.Expanded

        Dim tick As New CheckBox With {
            .Name = "externalControlTick." & key, .AutoSize = True, .Text = W(ExternalControlKeys.AllowDevice),
            .Checked = grant IsNot Nothing, .Anchor = AnchorStyles.Left}
        tick.AccessibleName = W(ExternalControlKeys.AllowDevice) & ", " & DeviceDisplayName(controller)
        Dim feedback As Label = NewText(W(ExternalControlKeys.SaveFailed))
        feedback.Visible = False
        device.Body.Controls.Add(tick)
        device.Body.Controls.Add(feedback)
        If grant IsNot Nothing Then
            For Each row As ExternalControlClassRow In snap.ClassRows
                device.Body.Controls.Add(BuildClassRow(view.Entry, controller, grant, row))
            Next
        End If
        Dim entry As ExternalControlEntry = view.Entry
        AddHandler tick.CheckedChanged, Sub(sender As Object, e As EventArgs) OnTickChanged(entry, controller, tick, feedback)
        Return device
    End Function

    Private Function BuildClassRow(entry As ExternalControlEntry, controller As ExternalControlController, grant As RemoteControlGrant, row As ExternalControlClassRow) As Control
        Dim className As String = ExternalControlWords.ClassName(row.Risk)
        Dim panel As New TableLayoutPanel With {
            .ColumnCount = 1, .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .Dock = DockStyle.Fill, .Margin = New Padding(0, 6, 0, 2)}
        panel.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100.0F))
        panel.Controls.Add(Bolden(NewText(className)))
        Dim summary As String = row.SummaryLine(SummaryCut)
        If summary.Length > 0 Then panel.Controls.Add(NewText(summary))
        Dim shown As ExternalControlChoice = ExternalControlModel.ChoiceOf(grant, row.Risk)
        Dim view As New ClassRowView(shown)
        Dim choices As New FlowLayoutPanel With {
            .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .Dock = DockStyle.Fill, .WrapContents = True, .Margin = Padding.Empty}
        Dim risk As RemoteControlRisk = row.Risk
        For Each choice As ExternalControlChoice In New ExternalControlChoice() {ExternalControlChoice.NoAccess, ExternalControlChoice.Ask, ExternalControlChoice.Always}
            Dim picked As ExternalControlChoice = choice
            Dim radio As New RadioButton With {
                .Name = "externalControlChoice." & DeviceKey(entry.Id, controller.DeviceId) & "." & CInt(risk).ToString(CultureInfo.InvariantCulture) & "." & CInt(picked).ToString(CultureInfo.InvariantCulture),
                .AutoSize = True, .Text = ExternalControlWords.ChoiceText(picked), .Checked = (picked = shown), .Margin = New Padding(0, 0, 16, 0)}
            radio.AccessibleName = className & ", " & radio.Text & ", " & DeviceDisplayName(controller)
            view.Radios(picked) = radio
            AddHandler radio.CheckedChanged, Sub(sender As Object, e As EventArgs)
                                                 If _applying OrElse Not radio.Checked Then Return
                                                 OnChoicePicked(entry, controller, risk, picked, view)
                                             End Sub
            choices.Controls.Add(radio)
        Next
        panel.Controls.Add(choices)
        view.Feedback = NewText(W(ExternalControlKeys.SaveFailed))
        view.Feedback.Visible = False
        panel.Controls.Add(view.Feedback)
        Return panel
    End Function

    Private Async Sub OnChoicePicked(entry As ExternalControlEntry, controller As ExternalControlController, risk As RemoteControlRisk,
                                     choice As ExternalControlChoice, row As ClassRowView)
        If choice = row.Shown Then Return
        If _writing Then
            RestoreChoice(row)
            Return
        End If
        _writing = True
        row.Feedback.Visible = False
        Dim saved As Boolean = False
        Try
            If ExternalControlModel.NeedsAlwaysConfirmation(risk, choice) AndAlso Not ConfirmAlways(controller) Then
                RestoreChoice(row)
                Return
            End If
            saved = Await Task.Run(Function() SaveChoice(entry, controller, risk, choice))
        Catch ex As Exception When IsExpected(ex)
            AppFileLogger.WriteLine("External control window: a choice was not written: " & ex.GetType().Name)
        Finally
            _writing = False
        End Try
        If IsDisposed Then Return
        If saved Then
            row.Shown = choice
            Await RefreshAsync()
        Else
            RestoreChoice(row)
            row.Feedback.Visible = True
            UpdateWrapWidths()
        End If
    End Sub

    Private Sub RestoreChoice(row As ClassRowView)
        Dim radio As RadioButton = Nothing
        If Not row.Radios.TryGetValue(row.Shown, radio) OrElse radio.IsDisposed Then Return
        _applying = True
        Try
            radio.Checked = True
        Finally
            _applying = False
        End Try
    End Sub

    Private Function SaveChoice(entry As ExternalControlEntry, controller As ExternalControlController, risk As RemoteControlRisk, choice As ExternalControlChoice) As Boolean
        If entry.UpdateSettings Is Nothing OrElse Not _ports.Switch.IsOn OrElse Not StillListed(entry, controller) Then Return False
        Return entry.UpdateSettings.Invoke(Function(settings) ExternalControlModel.ApplyChoice(settings, entry.Id, controller.DeviceId, risk, choice))
    End Function

    Private Async Sub OnTickChanged(entry As ExternalControlEntry, controller As ExternalControlController, tick As CheckBox, feedback As Label)
        If _applying Then Return
        If _writing Then
            SetTick(tick, Not tick.Checked)
            Return
        End If
        Dim wanted As Boolean = tick.Checked
        _writing = True
        feedback.Visible = False
        Dim saved As Boolean = False
        Try
            saved = Await Task.Run(Function() SaveTick(entry, controller, wanted))
        Catch ex As Exception When IsExpected(ex)
            AppFileLogger.WriteLine("External control window: a tick was not written: " & ex.GetType().Name)
        Finally
            _writing = False
        End Try
        If IsDisposed Then Return
        If saved Then
            _deviceExpanded(DeviceKey(entry.Id, controller.DeviceId)) = wanted
            Await RefreshAsync()
        Else
            SetTick(tick, Not wanted)
            feedback.Visible = True
            UpdateWrapWidths()
        End If
    End Sub

    Private Sub SetTick(tick As CheckBox, value As Boolean)
        If tick.IsDisposed Then Return
        _applying = True
        Try
            tick.Checked = value
        Finally
            _applying = False
        End Try
    End Sub

    Private Function SaveTick(entry As ExternalControlEntry, controller As ExternalControlController, wanted As Boolean) As Boolean
        If entry.UpdateSettings Is Nothing OrElse Not _ports.Switch.IsOn Then Return False
        If wanted AndAlso Not StillListed(entry, controller) Then Return False
        Return entry.UpdateSettings.Invoke(
            Function(settings) If(wanted,
                ExternalControlModel.Tick(settings, entry.Id, controller.DeviceId, controller.KeyId, controller.DeviceName),
                ExternalControlModel.Untick(settings, entry.Id, controller.DeviceId)))
    End Function

    ''' <summary>The device is still in the account's list with the key the window showed (a device that left, or whose key changed, is never ticked).</summary>
    Private Shared Function StillListed(entry As ExternalControlEntry, controller As ExternalControlController) As Boolean
        If entry.Controllers Is Nothing Then Return False
        Dim listed As IReadOnlyList(Of ExternalControlController) = entry.Controllers.Invoke()
        If listed Is Nothing Then Return False
        Return listed.Any(Function(d) String.Equals(d.DeviceId, controller.DeviceId, StringComparison.Ordinal) AndAlso
                                      String.Equals(d.KeyId, controller.KeyId, StringComparison.Ordinal))
    End Function

    ''' <summary>WINDOW.md T3: choosing always for a class but safe asks always-title / always-body with always and cancel, cancel holding the focus.</summary>
    Private Function ConfirmAlways(controller As ExternalControlController) As Boolean
        If _ports.Ask Is Nothing Then Return False
        Dim buttons As New List(Of AskButton) From {
            New AskButton(W(ExternalControlKeys.Always), False, ButtonGlyphRole.Caution),
            New AskButton(W(ExternalControlKeys.Cancel), False, ButtonGlyphRole.Dismissing)}
        Dim spec As New AskSpec(W(ExternalControlKeys.AlwaysTitle), WF(ExternalControlKeys.AlwaysBody, DeviceDisplayName(controller)),
                                AskIcon.Warning, buttons, 1, 1)
        Try
            Return _ports.Ask.Invoke(Me, spec) = 0
        Catch ex As Exception When IsExpected(ex)
            AppFileLogger.WriteLine("External control window: the question failed: " & ex.GetType().Name)
            Return False
        End Try
    End Function

    Private Shared Function DeviceKey(entryId As String, deviceId As String) As String
        Return entryId & "|" & deviceId
    End Function

    Private Shared Function DeviceDisplayName(controller As ExternalControlController) As String
        Return If(String.IsNullOrWhiteSpace(controller.DeviceName), ExternalControlModel.CutWithDots(controller.DeviceId, 8), controller.DeviceName)
    End Function

    ''' <summary>The header of a device row: its name, its program name and its presence (online, or offline since the last time it was seen).</summary>
    Private Shared Function DeviceCaption(controller As ExternalControlController) As String
        Dim parts As New List(Of String) From {DeviceDisplayName(controller)}
        If controller.Program.Length > 0 Then parts.Add(controller.Program)
        Dim presence As ExternalControlPresence = ExternalControlModel.PresenceOf(controller.IsOnline, controller.LastSeen)
        If presence.IsOnline Then
            parts.Add(W(ExternalControlKeys.Online))
        ElseIf presence.OfflineSince.HasValue Then
            parts.Add(WF(ExternalControlKeys.OfflineSince, presence.OfflineSince.Value.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)))
        End If
        Return String.Join(Separator, parts)
    End Function

    ' ---- T4 and T5 ----------------------------------------------------------------------------------------------------------

    Private Sub ApplyT4(snap As Snapshot)
        _t4.Visible = snap.Verbs.Count > 0
        Dim ordered As List(Of RemoteControlVerbInfo) = snap.Verbs.Where(Function(v) v IsNot Nothing).
            OrderBy(Function(v) CInt(v.Risk)).ThenBy(Function(v) v.Name, StringComparer.Ordinal).ToList()
        Dim signature As String = String.Join("|", ordered.Select(Function(v) v.Name & "~" & CInt(v.Risk) & "~" & CInt(v.Confirm)))
        If String.Equals(signature, _t4Signature, StringComparison.Ordinal) Then Return
        _t4Signature = signature
        ReplaceContent(_t4.Body,
            Sub()
                For Each verb As RemoteControlVerbInfo In ordered
                    Dim parts As New List(Of String) From {VerbSummaryOf(verb.Name), ExternalControlWords.ClassName(verb.Risk)}
                    If verb.Confirm = RemoteControlConfirm.Device Then parts.Add(W(ExternalControlKeys.AsksHere))
                    _t4.Body.Controls.Add(NewText(String.Join(Separator, parts)))
                Next
            End Sub)
    End Sub

    Private Sub ApplyT5(snap As Snapshot)
        Dim signature As String = String.Join(vbLf, snap.Lines)
        If String.Equals(signature, _t5Signature, StringComparison.Ordinal) Then Return
        _t5Signature = signature
        ReplaceContent(_t5Lines,
            Sub()
                If snap.Lines.Count = 0 Then
                    _t5Lines.Controls.Add(NewText(W(ExternalControlKeys.T5Empty)))
                    Return
                End If
                For Each line As String In snap.Lines
                    _t5Lines.Controls.Add(NewText(line))
                Next
            End Sub)
    End Sub

    Private Function VerbSummaryOf(name As String) As String
        If _ports.VerbSummary Is Nothing Then Return name
        Dim summary As String = _ports.VerbSummary.Invoke(name)
        Return If(String.IsNullOrEmpty(summary), name, summary)
    End Function

    Private Async Sub OnOpenLog(sender As Object, e As EventArgs)
        Dim lines As IReadOnlyList(Of String) = Array.Empty(Of String)()
        Try
            lines = Await Task.Run(Function() ExternalControlModel.RecentLines(
                If(_ports.ReadLog.Invoke(FullLogTail), Array.Empty(Of String)()), ExternalControlWords.LineWords(_ports.VerbSummary), Integer.MaxValue))
        Catch ex As Exception When IsExpected(ex)
            AppFileLogger.WriteLine("External control window: the log was not read: " & ex.GetType().Name)
        End Try
        If IsDisposed Then Return
        If _logWindow IsNot Nothing AndAlso Not _logWindow.IsDisposed Then _logWindow.Close()
        Dim window As New ExternalControlLogForm(lines)
        _logWindow = window
        If _ports.ShowWindow IsNot Nothing Then
            _ports.ShowWindow.Invoke(window, Me)
        Else
            window.Show(Me)
        End If
    End Sub

    ' ---- building blocks ----------------------------------------------------------------------------------------------------

    ''' <summary>Replaces the content of one body in one layout pass: every container held, resumed with True (a stale layout of a nested
    ''' autosized panel is the usual cause of a row cut off or a gap left behind).</summary>
    Private Sub ReplaceContent(body As TableLayoutPanel, fill As Action)
        _stack.SuspendLayout()
        body.SuspendLayout()
        Try
            For index As Integer = body.Controls.Count - 1 To 0 Step -1
                Dim child As Control = body.Controls(index)
                body.Controls.RemoveAt(index)
                child.Dispose()
            Next
            body.RowStyles.Clear()
            body.RowCount = 0
            fill.Invoke()
        Finally
            body.ResumeLayout(True)
            _stack.ResumeLayout(True)
        End Try
        UpdateWrapWidths()
    End Sub

    ''' <summary>A label that wraps inside the window: its MaximumSize.Width follows the room its parents leave (<see cref="UpdateWrapWidths"/>).</summary>
    Private Shared Function NewText(text As String) As Label
        Return New Label With {
            .AutoSize = True, .Dock = DockStyle.Fill, .Text = If(text, String.Empty), .Margin = New Padding(0, 2, 0, 2),
            .Tag = WrapTag, .UseMnemonic = False}
    End Function

    Private Function Bolden(label As Label) As Label
        Dim bold As New Font(Font, FontStyle.Bold)
        label.Font = bold
        AddHandler label.Disposed, Sub() bold.Dispose()
        Return label
    End Function

    Private Sub SetText(label As Label, text As String)
        If String.Equals(label.Text, text, StringComparison.Ordinal) Then Return
        label.Text = text
        UpdateWrapWidths()
    End Sub

    Private Sub UpdateWrapWidths()
        If IsDisposed OrElse _scroll.ClientSize.Width <= 0 Then Return
        ApplyWrap(_stack)
    End Sub

    Private Sub ApplyWrap(parent As Control)
        For Each child As Control In parent.Controls
            Dim label As Label = TryCast(child, Label)
            If label IsNot Nothing AndAlso String.Equals(TryCast(label.Tag, String), WrapTag, StringComparison.Ordinal) Then
                Dim width As Integer = WrapWidth(label)
                If label.MaximumSize.Width <> width Then label.MaximumSize = New Size(width, 0)
            ElseIf child.HasChildren Then
                ApplyWrap(child)
            End If
        Next
    End Sub

    ''' <summary>The width a label may take: the scroll area, less the scroll bar and what every parent up to the stack takes in padding and margin.</summary>
    Private Function WrapWidth(label As Label) As Integer
        Dim used As Integer = label.Margin.Horizontal
        Dim parent As Control = label.Parent
        While parent IsNot Nothing AndAlso Not ReferenceEquals(parent, _scroll)
            used += parent.Padding.Horizontal
            If Not ReferenceEquals(parent, _stack) Then used += parent.Margin.Horizontal
            parent = parent.Parent
        End While
        Return Math.Max(80, _scroll.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - used)
    End Function

    ''' <summary>The name of the focused control when it belongs to T3 (rows are rebuilt and the focus goes back by name), else empty.</summary>
    Private Function FocusedControlName() As String
        Dim focused As Control = ActiveControl
        While TypeOf focused Is ContainerControl AndAlso DirectCast(focused, ContainerControl).ActiveControl IsNot Nothing
            focused = DirectCast(focused, ContainerControl).ActiveControl
        End While
        If focused Is Nothing OrElse focused.Name Is Nothing Then Return String.Empty
        Dim inT3 As Boolean = focused.Name.StartsWith("externalControlTick.", StringComparison.Ordinal) OrElse
                              focused.Name.StartsWith("externalControlChoice.", StringComparison.Ordinal) OrElse
                              focused.Name.StartsWith("externalControlDevice.", StringComparison.Ordinal)
        Return If(inT3, focused.Name, String.Empty)
    End Function

    Private Sub FocusByName(name As String)
        Dim found As Control = _t3.Controls.Find(name, True).FirstOrDefault()
        If found IsNot Nothing AndAlso found.CanFocus Then found.Focus()
    End Sub

    Private Shared Function W(key As String) As String
        Return ExternalControlWords.Text(key)
    End Function

    Private Shared Function WF(key As String, ParamArray args As Object()) As String
        Return ExternalControlWords.TextF(key, args)
    End Function

    Private Shared Function IsExpected(ex As Exception) As Boolean
        Return TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is InvalidOperationException OrElse
               TypeOf ex Is ObjectDisposedException
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(ExternalControlForm)
    End Function

    ' ---- values -------------------------------------------------------------------------------------------------------------

    Private NotInheritable Class EntryView
        Public ReadOnly Entry As ExternalControlEntry
        Public ReadOnly Controllers As IReadOnlyList(Of ExternalControlController)
        Public ReadOnly Settings As RemoteControlSettings
        Public ReadOnly NeedsSignIn As Boolean
        Public ReadOnly HasLiveStream As Boolean

        Public Sub New(entry As ExternalControlEntry, controllers As IReadOnlyList(Of ExternalControlController), settings As RemoteControlSettings,
                       needsSignIn As Boolean, hasLiveStream As Boolean)
            Me.Entry = entry
            Me.Controllers = controllers
            Me.Settings = settings
            Me.NeedsSignIn = needsSignIn
            Me.HasLiveStream = hasLiveStream
        End Sub

        Public Overrides Function ToString() As String
            Return NameOf(EntryView)
        End Function
    End Class

    Private NotInheritable Class Snapshot
        Public Listening As Boolean
        Public ReadOnly Entries As New List(Of EntryView)()
        Public Verbs As IReadOnlyList(Of RemoteControlVerbInfo) = Array.Empty(Of RemoteControlVerbInfo)()
        Public ClassRows As IReadOnlyList(Of ExternalControlClassRow) = Array.Empty(Of ExternalControlClassRow)()
        Public Lines As IReadOnlyList(Of String) = Array.Empty(Of String)()
        Public Pending As IReadOnlyList(Of ExternalControlPendingRequest) = Array.Empty(Of ExternalControlPendingRequest)()

        Public Overrides Function ToString() As String
            Return NameOf(Snapshot)
        End Function
    End Class

    ''' <summary>The controls of one class row, for restoring the choice shown before a change that could not be saved.</summary>
    Private NotInheritable Class ClassRowView
        Public Shown As ExternalControlChoice
        Public ReadOnly Radios As New Dictionary(Of ExternalControlChoice, RadioButton)()
        Public Feedback As Label

        Public Sub New(shown As ExternalControlChoice)
            Me.Shown = shown
        End Sub

        Public Overrides Function ToString() As String
            Return NameOf(ClassRowView)
        End Function
    End Class

End Class
#End If
