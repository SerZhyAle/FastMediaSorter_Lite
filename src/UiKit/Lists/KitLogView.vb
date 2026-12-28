Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Data
Imports System.Windows.Input
Imports System.Windows.Threading
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell

Namespace Controls

    ''' <summary>The live output of a long run: lines in a fixed-width font, drawn only where they are seen, at most
    ''' <see cref="MaxLines"/> of them held, the oldest dropped first. While the view stands at the end it stays there;
    ''' once the user scrolls up, the same lines stay in sight until they scroll back down. Ctrl+C copies the selected
    ''' lines; the context menu also copies everything.
    ''' Call KitApp.Ensure first. <see cref="Append"/> and <see cref="AppendLines"/> may be called from any thread and
    ''' the lines appear within a few hundredths of a second; every other member belongs to the UI thread.</summary>
    Public NotInheritable Class KitLogView
        Inherits UserControl

        Public Const DefaultMaxLines As Integer = 10000

        ' However often lines are appended, the view takes them in at this pace, so the window keeps answering.
        Private Shared ReadOnly Pace As TimeSpan = TimeSpan.FromMilliseconds(50)
        Private Shared ReadOnly LineBreaks As String() = {vbCrLf, vbLf, vbCr}
        Private Shared ReadOnly LineBreakChars As Char() = {ChrW(10), ChrW(13)}

        Private ReadOnly _host As IKitHost
        Private ReadOnly _buffer As New LogBuffer(DefaultMaxLines)
        Private ReadOnly _list As New ListBox()
        Private ReadOnly _timer As DispatcherTimer

        ' What was appended and is not shown yet. The three fields are used under _gate, from any thread.
        Private ReadOnly _gate As New Object()
        Private ReadOnly _waiting As New Queue(Of String)()
        Private _waitingLimit As Integer = DefaultMaxLines
        Private _scheduled As Boolean

        Private _followsTail As Boolean = True
        Private _copyCaption As String
        Private _copyAllCaption As String

        Public Sub New()
            Me.New("Log")
        End Sub

        ''' <param name="accessibleName">What assistive technology calls the view, for example "Output of the copy
        ''' run". AutomationProperties.Name on the view changes it later.</param>
        Public Sub New(accessibleName As String)
            If accessibleName Is Nothing Then Throw New ArgumentNullException(NameOf(accessibleName))
            _host = KitApp.Host
            If _host Is Nothing Then Throw New InvalidOperationException("KitApp.Ensure must be called before a KitLogView is created.")

            _timer = New DispatcherTimer(DispatcherPriority.Background, Dispatcher) With {.Interval = Pace}
            AddHandler _timer.Tick, AddressOf OnTick

            _list.SetResourceReference(StyleProperty, "Kit.LogList")
            _list.SelectionMode = SelectionMode.Extended
            _list.IsSynchronizedWithCurrentItem = False
            ' Command output, paths and numbers read left to right in every language.
            _list.FlowDirection = FlowDirection.LeftToRight
            _list.ItemsSource = _buffer
            _list.SetBinding(AutomationProperties.NameProperty,
                New Binding() With {.Source = Me, .Path = New PropertyPath(AutomationProperties.NameProperty)})
            AutomationProperties.SetName(Me, accessibleName)
            _list.AddHandler(ScrollViewer.ScrollChangedEvent, New ScrollChangedEventHandler(AddressOf OnScrollChanged))
            _list.ContextMenu = KitMenus.Create(MenuCommands())
            CommandBindings.Add(New CommandBinding(ApplicationCommands.Copy, AddressOf OnCopy, AddressOf OnCanCopy))
            Content = _list
        End Sub

        ''' <summary>How many lines are held; the oldest go once there are more.</summary>
        Public Property MaxLines As Integer
            Get
                Return _buffer.Limit
            End Get
            Set(value As Integer)
                If value < 1 Then Throw New ArgumentOutOfRangeException(NameOf(value))
                SyncLock _gate
                    _waitingLimit = value
                    TrimWaiting()
                End SyncLock
                Change(Function() _buffer.SetLimit(value))
            End Set
        End Property

        ''' <summary>How many lines the view holds now.</summary>
        Public ReadOnly Property LineCount As Integer
            Get
                Return _buffer.Count
            End Get
        End Property

        ''' <summary>True while new lines pull the view to the end; False after the user scrolled up.</summary>
        Public ReadOnly Property FollowsTail As Boolean
            Get
                Return _followsTail
            End Get
        End Property

        ''' <summary>The menu's word for copying the selected lines; the host's Copy unless set.</summary>
        Public Property CopyCaption As String
            Get
                Return If(_copyCaption, If(_host.Strings?.Copy, "Copy"))
            End Get
            Set(value As String)
                _copyCaption = value
            End Set
        End Property

        ''' <summary>The menu's words for copying every line; set it in the program's language.</summary>
        Public Property CopyAllCaption As String
            Get
                Return If(_copyAllCaption, "Copy all")
            End Get
            Set(value As String)
                _copyAllCaption = value
            End Set
        End Property

        ''' <summary>Adds a line, or several when the text holds line breaks; a break at the very end adds no empty
        ''' line. Nothing adds nothing. Any thread.</summary>
        Public Sub Append(text As String)
            If text Is Nothing Then Return
            Enqueue(SplitLines(text))
        End Sub

        ''' <summary>Adds these in order, each as <see cref="Append"/> would. Cheaper than one call per line. Any
        ''' thread.</summary>
        Public Sub AppendLines(lines As IEnumerable(Of String))
            If lines Is Nothing Then Throw New ArgumentNullException(NameOf(lines))
            Dim all As New List(Of String)()
            For Each text As String In lines
                If text IsNot Nothing Then all.AddRange(SplitLines(text))
            Next
            Enqueue(all)
        End Sub

        ''' <summary>Drops every line and follows the end again.</summary>
        Public Sub Clear()
            SyncLock _gate
                _waiting.Clear()
            End SyncLock
            _followsTail = True
            _buffer.Clear()
        End Sub

        ''' <summary>Goes to the newest line and follows from there.</summary>
        Public Sub ScrollToEnd()
            _followsTail = True
            Scroller()?.ScrollToBottom()
        End Sub

        Public Sub SelectAll()
            Flush()
            _list.SelectAll()
        End Sub

        ''' <summary>Every held line, oldest first, one per row.</summary>
        Public Function GetAllText() As String
            Flush()
            Return String.Join(Environment.NewLine, _buffer.WholeLines())
        End Function

        ''' <summary>The selected lines in the order of the log, however they were picked; "" with no selection.</summary>
        Public Function GetSelectedText() As String
            Return String.Join(Environment.NewLine,
                _list.SelectedItems.Cast(Of LogLine)().OrderBy(Function(line) line.Number).Select(Function(line) line.Whole))
        End Function

        Private _copyFailure As String = ""
        Private _copyVersion As Integer

        ''' <summary>Why the last copy put nothing on the clipboard; "" after a copy that landed.</summary>
        Public ReadOnly Property LastCopyFailure As String
            Get
                Return _copyFailure
            End Get
        End Property

        ''' <summary>Puts the selected lines on the clipboard. False when nothing reached it.</summary>
        Public Function CopySelection() As Boolean
            _copyVersion += 1
            Return KitClipboard.TrySetText(GetSelectedText(), isSecret:=False, failure:=_copyFailure)
        End Function

        ''' <summary>Puts every held line on the clipboard. False when nothing reached it.</summary>
        Public Function CopyAll() As Boolean
            _copyVersion += 1
            Return KitClipboard.TrySetText(GetAllText(), isSecret:=False, failure:=_copyFailure)
        End Function

        Private Async Function CopyTextAsync(text As String) As Task(Of Boolean)
            _copyVersion += 1
            Dim version As Integer = _copyVersion
            Dim res = Await KitClipboard.TrySetTextAsync(text, isSecret:=False)
            If version = _copyVersion Then _copyFailure = res.Failure
            Return res.Succeeded
        End Function

        Private Function CopySelectionAsync() As Task(Of Boolean)
            Return CopyTextAsync(GetSelectedText())
        End Function

        Private Function CopyAllAsync() As Task(Of Boolean)
            Return CopyTextAsync(GetAllText())
        End Function

        ''' <summary>The list that draws the lines.</summary>
        Friend ReadOnly Property ListControl As ListBox
            Get
                Return _list
            End Get
        End Property

        ''' <summary>Shows what is waiting now instead of at the next tick.</summary>
        Friend Sub Flush()
            Dim lines As String()
            SyncLock _gate
                _scheduled = False
                If _waiting.Count = 0 Then Return
                lines = _waiting.ToArray()
                _waiting.Clear()
            End SyncLock
            Change(Function() _buffer.Append(lines))
        End Sub

        Friend Shared Function SplitLines(text As String) As String()
            If text.IndexOfAny(LineBreakChars) < 0 Then Return {text}
            Dim parts As String() = text.Split(LineBreaks, StringSplitOptions.None)
            If parts(parts.Length - 1).Length = 0 Then Array.Resize(parts, parts.Length - 1)
            Return parts
        End Function

        Private Sub Enqueue(lines As IReadOnlyList(Of String))
            If lines.Count = 0 Then Return
            SyncLock _gate
                For Each line As String In lines
                    _waiting.Enqueue(line)
                Next
                TrimWaiting()
                If _scheduled Then Return
                _scheduled = True
            End SyncLock
            Dispatcher.BeginInvoke(DispatcherPriority.Background, New Action(AddressOf _timer.Start))
        End Sub

        ' A producer faster than the screen never piles up more than the view would hold. Called under _gate.
        Private Sub TrimWaiting()
            While _waiting.Count > _waitingLimit
                _waiting.Dequeue()
            End While
        End Sub

        Private Sub OnTick(sender As Object, e As EventArgs)
            _timer.Stop()
            Flush()
        End Sub

        ''' <summary>Runs a change of the held lines and leaves the view where the user had it.</summary>
        ''' <param name="apply">Returns how many lines it dropped from the start.</param>
        Private Sub Change(apply As Func(Of Integer))
            Dim scroller As ScrollViewer = Me.Scroller()
            Dim offset As Double = If(scroller Is Nothing, 0.0, scroller.VerticalOffset)
            Dim focused As ListBoxItem = TryCast(Keyboard.FocusedElement, ListBoxItem)
            If focused IsNot Nothing AndAlso Not _list.IsAncestorOf(focused) Then focused = Nothing

            Dim gone As Integer = apply()

            If scroller IsNot Nothing Then
                If _followsTail Then
                    ' Not ScrollToEnd: that one also throws away the sideways position.
                    scroller.ScrollToBottom()
                Else
                    ' The offset counts lines, so the lines in sight stay when the ones above them are dropped.
                    scroller.ScrollToVerticalOffset(Math.Max(0.0, offset - gone))
                End If
            End If

            ' A reset throws the rows away, the one with the keyboard focus too.
            If focused IsNot Nothing Then
                _list.UpdateLayout()
                If Not (_list.IsAncestorOf(focused) AndAlso focused.IsKeyboardFocused) Then _list.Focus()
            End If
        End Sub

        Private Function Scroller() As ScrollViewer
            _list.ApplyTemplate()
            Return TryCast(_list.Template?.FindName("PART_ScrollViewer", _list), ScrollViewer)
        End Function

        Private Sub OnScrollChanged(sender As Object, e As ScrollChangedEventArgs)
            Dim scroller As ScrollViewer = TryCast(e.OriginalSource, ScrollViewer)
            If scroller Is Nothing Then Return
            Dim atEnd As Boolean = e.VerticalOffset + e.ViewportHeight >= e.ExtentHeight - 0.5

            If e.ExtentHeightChange = 0 AndAlso e.VerticalChange < 0 AndAlso Not atEnd Then
                _followsTail = False            ' up, with the same lines: the user did that
            ElseIf atEnd Then
                If e.VerticalChange > 0 Then _followsTail = True
            ElseIf _followsTail Then
                scroller.ScrollToBottom()       ' the view got shorter or the lines more
            End If
        End Sub

        Private Sub OnCanCopy(sender As Object, e As CanExecuteRoutedEventArgs)
            e.CanExecute = _list.SelectedItems.Count > 0
            e.Handled = True
        End Sub

        Private Async Sub OnCopy(sender As Object, e As ExecutedRoutedEventArgs)
            e.Handled = True
            Try
                Await CopySelectionAsync()
            Catch ex As Exception
                _copyFailure = "clipboard write failed: " & ex.GetType().Name
                System.Diagnostics.Trace.TraceWarning("Clipboard write failed: {0}", _copyFailure)
            End Try
        End Sub

        Private Function MenuCommands() As KitCommand()
            Dim copy As New KitCommand("log.copy", "Copy",
                Function(context) CopySelectionAsync()) With {
                .Glyph = "action.copy",
                .Shortcut = "Ctrl+C",
                .LiveCaption = Function() CopyCaption,
                .CanRun = Function(context) _list.SelectedItems.Count > 0
            }
            Dim copyEverything As New KitCommand("log.copy-all", "Copy all",
                Function(context) CopyAllAsync()) With {
                .LiveCaption = Function() CopyAllCaption,
                .CanRun = Function(context) _buffer.Count > 0
            }
            Return {copy, copyEverything}
        End Function

    End Class

End Namespace
