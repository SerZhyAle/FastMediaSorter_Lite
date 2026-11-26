#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Drawing
Imports System.Windows.Forms

' FMSWIN-0387 P3: the confirmation of REMOTE-CONTROL rule 10 on the target, as WINDOW.md section 5 words it for Windows: a small topmost
' window of its own, non-modal, that does not take the focus from the program the person is typing in. It replaces the modal question box the
' consent prompt used to show; the same request is listed in T2 of the External control window through ExternalControlPendingList, and an
' answer in either place answers both.
'
' What it shows (the words come from ExternalControlWords, composed by RemoteConsentPrompt): the title (prompt-title), what is asked (the
' verb's summary and its arguments - data of another device, already cleaned), the kind line, the countdown, and the two buttons.
'
' Rules this file keeps:
'   * It never takes the focus by itself. ShowWithoutActivation shows it without activating, and WS_EX_TOPMOST comes from CreateParams (the
'     TopMost property set after the handle exists calls SetWindowPos without SWP_NOACTIVATE and could take the focus). WS_EX_NOACTIVATE is
'     NOT used on purpose: such a window never becomes the foreground window, so after a click into it Enter and Escape would still go to
'     the other program, and WINDOW.md section 7 asks for a prompt the keyboard reaches. A click (or Alt+Tab) activates it normally; from then on
'     Decline, which is the AcceptButton, the CancelButton and the first focus, answers Enter and Escape.
'   * It has no owner and no taskbar button: an owned window is hidden with a minimised owner, and the person may have minimised the program.
'   * The 60 seconds are NOT decided here. The window shows the time left from the moment the request was asked; the command host decides when
'     the time is over (Task.Delay of ConsentWindow in the host) and cancels the question, and the prompt then withdraws this window. A
'     second timer that declined by itself could disagree with the host.
'   * Closing the window by its close box, by Escape or by Decline is the answer "decline"; only the buttons Allow answers yes.
'   * Placement (specification 0387 A5): the lower-right corner of the work area of the screen that holds the program's main window; several
'     open requests stack upwards in the order they came and slide down when one goes. Every call is on the UI thread.
'
' Whole-file "#If Not NETFRAMEWORK": the feature is not in the x86 fallback, and no net48 project lists this file.

''' <summary>The consent window of one open request. Open it with <see cref="Open"/>, on the UI thread.</summary>
Friend NotInheritable Class RemoteConsentWindow
    Inherits Form

    ''' <summary>The width of the text column in characters of the window's font.</summary>
    Private Const ContentChars As Integer = 50

    ''' <summary>Distance from the work area's edge and between stacked windows, in 96-dpi pixels.</summary>
    Private Const EdgeMargin As Integer = 12
    Private Const StackGap As Integer = 8

    Private Const ExTopmost As Integer = &H8
    Private Const WrapTag As String = "remote-consent-wrap"

    ''' <summary>The open windows, oldest first. UI thread only.</summary>
    Private Shared ReadOnly OpenWindows As New List(Of RemoteConsentWindow)()

    Private ReadOnly _answer As Action(Of Boolean)
    Private ReadOnly _startedAt As Long
    Private ReadOnly _totalSeconds As Integer
    Private ReadOnly _area As Rectangle
    Private ReadOnly _stack As New TableLayoutPanel With {
        .Name = "remoteConsentStack", .ColumnCount = 1, .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink,
        .Dock = DockStyle.Fill, .Padding = New Padding(12)}
    Private ReadOnly _countdown As Label
    Private ReadOnly _decline As Button
    Private ReadOnly _tick As New System.Windows.Forms.Timer With {.Interval = 1000}
    Private _answered As Boolean

    ''' <summary>Shows the window for one open request and returns it (the caller withdraws it when the request ends another way).</summary>
    ''' <param name="words">The composed words of the request (its <c>Id</c> is not used here).</param>
    ''' <param name="startedAt"><c>Environment.TickCount64</c> of the moment the question was asked: the countdown counts from there.</param>
    ''' <param name="totalSeconds">The length of the window in seconds, as the host has it (<c>RemoteControlLimits.ConsentWindowSeconds</c>).</param>
    ''' <param name="answer">Called once with the person's answer; the window does not answer anything else.</param>
    ''' <param name="mainWindow">The program's main window, for the screen it is on; Nothing, hidden or disposed: the screen under the pointer.</param>
    Friend Shared Function Open(words As ExternalControlPendingRequest, startedAt As Long, totalSeconds As Integer,
                                answer As Action(Of Boolean), mainWindow As Form) As RemoteConsentWindow
        If words Is Nothing Then Throw New ArgumentNullException(NameOf(words))
        If answer Is Nothing Then Throw New ArgumentNullException(NameOf(answer))
        Dim window As New RemoteConsentWindow(words, startedAt, totalSeconds, answer, WorkingAreaOf(mainWindow))
        OpenWindows.Add(window)
        ThemeService.Attach(window)
        window.Show()
        Return window
    End Function

    Private Sub New(words As ExternalControlPendingRequest, startedAt As Long, totalSeconds As Integer,
                    answer As Action(Of Boolean), area As Rectangle)
        _answer = answer
        _startedAt = startedAt
        _totalSeconds = Math.Max(1, totalSeconds)
        _area = area

        Name = "RemoteConsentWindow"
        Text = W(ExternalControlKeys.Name)
        AccessibleName = words.Title
        FormBorderStyle = FormBorderStyle.FixedToolWindow
        StartPosition = FormStartPosition.Manual
        ShowInTaskbar = False
        MinimizeBox = False
        MaximizeBox = False
        AutoSize = True
        AutoSizeMode = AutoSizeMode.GrowAndShrink
        If Localization.IsRightToLeft() Then RightToLeft = RightToLeft.Yes
        Dim family As String = Localization.FontFamily()
        If family IsNot Nothing Then
            Dim scriptFont As New Font(family, Font.Size)
            Font = scriptFont
            AddHandler Disposed, Sub() scriptFont.Dispose()
        End If

        _stack.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100.0F))
        _stack.Controls.Add(Bolden(NewText(words.Title, "remoteConsentTitle")))
        If words.Detail.Length > 0 Then _stack.Controls.Add(NewText(words.Detail, "remoteConsentDetail"))
        If words.Kind.Length > 0 Then _stack.Controls.Add(NewText(words.Kind, "remoteConsentKind"))
        _countdown = NewText(String.Empty, "remoteConsentCountdown")
        _stack.Controls.Add(_countdown)

        Dim allow As New Button With {
            .Name = "remoteConsentAllow", .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .Text = W(ExternalControlKeys.Allow), .TabIndex = 0}
        _decline = New Button With {
            .Name = "remoteConsentDecline", .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .Text = W(ExternalControlKeys.Decline), .TabIndex = 1}
        allow.AccessibleName = W(ExternalControlKeys.Allow) & ", " & words.Title
        _decline.AccessibleName = W(ExternalControlKeys.Decline) & ", " & words.Title
        ButtonGlyphs.Apply(allow, "action.confirm", ButtonGlyphRole.Affirmative)
        ButtonGlyphs.Apply(_decline, "action.cancel", ButtonGlyphRole.Dismissing)
        Dim buttons As New FlowLayoutPanel With {
            .Name = "remoteConsentButtons", .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .Dock = DockStyle.Fill,
            .WrapContents = True, .Margin = New Padding(0, 6, 0, 0)}
        buttons.Controls.Add(allow)
        buttons.Controls.Add(_decline)
        _stack.Controls.Add(buttons)
        Controls.Add(_stack)

        ' Decline: the first focus, the answer to Enter and the answer to Escape (WINDOW.md section 5).
        AcceptButton = _decline
        CancelButton = _decline
        ActiveControl = _decline

        AddHandler allow.Click, Sub() Deliver(True, True)
        AddHandler _decline.Click, Sub() Deliver(False, True)
        AddHandler _tick.Tick, Sub() UpdateCountdown()
        AddHandler Disposed, Sub() _tick.Dispose()
        UpdateCountdown()
        DialogLayout.ApplyAutoScale(Me)
    End Sub

    ' ---- activation and place -----------------------------------------------------------------------------------------------

    ''' <summary>Shown without activation: the person keeps typing in the program that has the focus.</summary>
    Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
        Get
            Return True
        End Get
    End Property

    ''' <summary>Topmost from the first moment (see the header: not the TopMost property, not WS_EX_NOACTIVATE).</summary>
    Protected Overrides ReadOnly Property CreateParams As CreateParams
        Get
            Dim parameters As CreateParams = MyBase.CreateParams
            parameters.ExStyle = parameters.ExStyle Or ExTopmost
            Return parameters
        End Get
    End Property

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        ' The wrap width is measured now, after the window scaled itself: it follows the font the person reads (interface scale, script font).
        Dim sample As String = "0000000000"
        Dim digit As Integer = Math.Max(1, TextRenderer.MeasureText(sample, Font, New Size(Integer.MaxValue, Integer.MaxValue), TextFormatFlags.NoPadding).Width \ sample.Length)
        Dim width As Integer = digit * ContentChars
        _stack.SuspendLayout()
        For Each child As Control In _stack.Controls
            Dim label As Label = TryCast(child, Label)
            If label IsNot Nothing AndAlso String.Equals(TryCast(label.Tag, String), WrapTag, StringComparison.Ordinal) Then
                label.MaximumSize = New Size(width, 0)
            End If
        Next
        _stack.ResumeLayout(True)
        PerformLayout()
        Restack()
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        UpdateCountdown()
        _tick.Start()
        Restack()
    End Sub

    Protected Overrides Sub OnSizeChanged(e As EventArgs)
        MyBase.OnSizeChanged(e)
        If IsHandleCreated AndAlso OpenWindows.Contains(Me) Then Restack()
    End Sub

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        MyBase.OnFormClosing(e)
        ' The close box, Alt+F4 and anything else that closes the window before an answer is the answer "decline".
        If Not e.Cancel AndAlso Not _answered Then Deliver(False, False)
    End Sub

    Protected Overrides Sub OnFormClosed(e As FormClosedEventArgs)
        _tick.Stop()
        OpenWindows.Remove(Me)
        MyBase.OnFormClosed(e)
        Restack()
    End Sub

    ''' <summary>Closes the window without answering: the request ended in another place (T2, the host's time limit, the program closing).
    ''' Safe to call twice and after the window is gone. UI thread.</summary>
    Friend Sub Withdraw()
        If IsDisposed Then Return
        _answered = True
        Close()
    End Sub

    Private Sub Deliver(allow As Boolean, thenClose As Boolean)
        If _answered Then Return
        _answered = True
        Try
            _answer.Invoke(allow)
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is ObjectDisposedException
            AppFileLogger.WriteLine("Remote command: the answer of the confirmation window was not delivered: " & ex.GetType().Name)
        End Try
        If thenClose AndAlso Not IsDisposed Then Close()
    End Sub

    ''' <summary>The time left, from the moment the question was asked. It is only shown: the host decides when the time is over.</summary>
    Private Sub UpdateCountdown()
        Dim elapsedMs As Long = Environment.TickCount64 - _startedAt
        Dim left As Integer = CInt(Math.Ceiling((_totalSeconds * 1000.0 - elapsedMs) / 1000.0))
        left = Math.Max(0, Math.Min(_totalSeconds, left))
        Dim text As String = ExternalControlWords.TextF(ExternalControlKeys.PromptCountdown, left)
        If Not String.Equals(_countdown.Text, text, StringComparison.Ordinal) Then _countdown.Text = text
    End Sub

    ' ---- placement ----------------------------------------------------------------------------------------------------------

    ''' <summary>The corner a window of <paramref name="size"/> takes in <paramref name="area"/> with <paramref name="offset"/> pixels of
    ''' windows below it: the lower-right corner, an edge margin in, moved up by the offset, and never above the top of the area.</summary>
    Friend Shared Function PlaceFor(area As Rectangle, size As Size, offset As Integer, margin As Integer) As Point
        Dim x As Integer = Math.Max(area.Left, area.Right - margin - size.Width)
        Dim y As Integer = Math.Max(area.Top, area.Bottom - margin - Math.Max(0, offset) - size.Height)
        Return New Point(x, y)
    End Function

    ''' <summary>The work area of the screen that holds the program's main window; the screen under the pointer when there is none (a tray program
    ''' with its window closed).</summary>
    Private Shared Function WorkingAreaOf(mainWindow As Form) As Rectangle
        Try
            If mainWindow IsNot Nothing AndAlso Not mainWindow.IsDisposed AndAlso mainWindow.IsHandleCreated Then
                Dim bounds As Rectangle = If(mainWindow.WindowState = FormWindowState.Minimized, mainWindow.RestoreBounds, mainWindow.Bounds)
                Return Screen.FromRectangle(bounds).WorkingArea
            End If
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is ObjectDisposedException
            ' The window went away between the check and the read: the pointer's screen answers.
        End Try
        Return Screen.FromPoint(Cursor.Position).WorkingArea
    End Function

    ''' <summary>Puts every open window in its place: per screen, the oldest nearest the corner and the newer ones above it.</summary>
    Private Shared Sub Restack()
        Dim used As New Dictionary(Of Rectangle, Integer)()
        For Each window As RemoteConsentWindow In OpenWindows.ToArray()
            If window.IsDisposed OrElse Not window.IsHandleCreated Then Continue For
            Dim offset As Integer = 0
            used.TryGetValue(window._area, offset)
            Dim place As Point = PlaceFor(window._area, window.Size, offset, window.Scaled(EdgeMargin))
            If window.Location <> place Then window.Location = place
            used(window._area) = offset + window.Height + window.Scaled(StackGap)
        Next
    End Sub

    Private Function Scaled(logical As Integer) As Integer
        Return CInt(Math.Round(logical * DeviceDpi / 96.0))
    End Function

    ' ---- building blocks ----------------------------------------------------------------------------------------------------

    Private Shared Function NewText(text As String, name As String) As Label
        Return New Label With {
            .Name = name, .AutoSize = True, .Dock = DockStyle.Fill, .Text = If(text, String.Empty), .Margin = New Padding(0, 2, 0, 2),
            .Tag = WrapTag, .UseMnemonic = False}
    End Function

    Private Function Bolden(label As Label) As Label
        Dim bold As New Font(Font, FontStyle.Bold)
        label.Font = bold
        AddHandler label.Disposed, Sub() bold.Dispose()
        Return label
    End Function

    Private Shared Function W(key As String) As String
        Return ExternalControlWords.Text(key)
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(RemoteConsentWindow)
    End Function

End Class
#End If
