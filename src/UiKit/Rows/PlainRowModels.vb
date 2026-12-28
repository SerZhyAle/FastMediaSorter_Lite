Imports System.Collections.ObjectModel
Imports System.Diagnostics
Imports System.Globalization
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Data
Imports System.Windows.Threading
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Namespace Rows

    Friend NotInheritable Class InfoRowModel
        Inherits RowModel

        Private _info As InfoSetting
        Private ReadOnly _timer As DispatcherTimer
        Private _running As CancellationTokenSource
        Private _text As String = ""
        Private _tone As Tone
        Private _closed As Boolean

        Public Sub New(setting As InfoSetting, scope As RowScope)
            MyBase.New(setting, scope)
            _info = setting
            _timer = New DispatcherTimer With {.Interval = TimeSpan.FromMilliseconds(250)}
            AddHandler _timer.Tick, AddressOf OnTick
            InitializeModel()
        End Sub

        Public Overrides ReadOnly Property Arrangement As RowArrangement
            Get
                Return RowArrangement.Stacked
            End Get
        End Property

        Public ReadOnly Property Text As String
            Get
                Return _text
            End Get
        End Property

        Public ReadOnly Property Tone As Tone
            Get
                Return _tone
            End Get
        End Property

        ''' <summary>The value carries a left-to-right mark: the row draws it in the box that can hold runs.</summary>
        Public ReadOnly Property HasMarks As Boolean
            Get
                Return KitBidi.HasMarks(_text)
            End Get
        End Property

        ''' <summary>The caption; a note without a caption is named by what it says.</summary>
        Public Overrides ReadOnly Property AccessibleName As String
            Get
                Return If(String.IsNullOrWhiteSpace(PlainCaption), KitBidi.Plain(_text), PlainCaption)
            End Get
        End Property

        Public ReadOnly Property IsData As Boolean
            Get
                Return _info.IsData
            End Get
        End Property

        Public ReadOnly Property LtrValue As Boolean
            Get
                Return _info.LtrValue
            End Get
        End Property

        Public ReadOnly Property Monospace As Boolean
            Get
                Return _info.Monospace
            End Get
        End Property

        Friend Overrides Sub Rebind(setting As SettingBase)
            Dim fresh As InfoSetting = TryCast(setting, InfoSetting)
            If fresh Is Nothing OrElse Object.ReferenceEquals(fresh, _info) Then Return
            _info = fresh
            Adopt(fresh)
            RaiseChanged(NameOf(IsData))
            RaiseChanged(NameOf(LtrValue))
            RaiseChanged(NameOf(Monospace))
            RaiseChanged(NameOf(AccessibleName))
        End Sub

        Protected Overrides Sub ReadValue()
            If _info.Value IsNot Nothing AndAlso _running Is Nothing AndAlso _text.Length = 0 Then
                Show(_info.Value.Invoke())
            End If
            Dim toneVal As Tone = If(_info.Tone Is Nothing, Model.Tone.Neutral, _info.Tone.Invoke())
            If toneVal <> _tone Then
                _tone = toneVal
                RaiseChanged(NameOf(Me.Tone))
            End If
        End Sub

        ''' <summary>Called after every commit and every draft edit of the page or dialog: restart the 250 ms wait.</summary>
        Public Overrides Sub Reevaluate()
            MyBase.Reevaluate()
            If _closed Then Return
            If _info.Compute Is Nothing Then
                If _info.Value IsNot Nothing Then Show(_info.Value.Invoke())
                Dim toneVal As Tone = If(_info.Tone Is Nothing, Model.Tone.Neutral, _info.Tone.Invoke())
                If toneVal <> _tone Then
                    _tone = toneVal
                    RaiseChanged(NameOf(Me.Tone))
                End If
                If IsShown AndAlso IsBlankNote() Then
                    IsShown = False
                End If
                Return
            End If
            _timer.Stop()
            _timer.Start()
        End Sub

        Private Function IsBlankNote() As Boolean
            Return Not HasCaption AndAlso
                   String.IsNullOrEmpty(_text) AndAlso
                   String.IsNullOrEmpty(Description) AndAlso
                   String.IsNullOrEmpty(StateText) AndAlso
                   Command Is Nothing
        End Function

        Friend Overrides Sub Close()
            _closed = True
            _timer.Stop()
            RemoveHandler _timer.Tick, AddressOf OnTick
            If _running IsNot Nothing Then
                Try
                    _running.Cancel()
                Catch
                End Try
            End If
        End Sub

        Private Async Sub OnTick(sender As Object, e As EventArgs)
            _timer.Stop()
            If _closed OrElse _info.Compute Is Nothing Then Return
            If _running IsNot Nothing Then
                Try
                    _running.Cancel()
                Catch
                End Try
            End If
            Dim mine As New CancellationTokenSource()
            _running = mine
            Try
                Dim computed As String = Await Task.Run(Function() _info.Compute.Invoke(mine.Token), mine.Token)
                If Not _closed AndAlso Not mine.IsCancellationRequested Then Show(computed)
            Catch ex As OperationCanceledException
            Catch ex As Exception
                Trace.TraceWarning("InfoSetting.Compute failed for " & Id & ": " & ex.GetType().Name)
            Finally
                If Object.ReferenceEquals(_running, mine) Then _running = Nothing
                mine.Dispose()
            End Try
        End Sub

        Private Sub Show(text As String)
            Dim shown As String = If(text, "")
            If String.Equals(shown, _text, StringComparison.Ordinal) Then Return
            _text = shown
            RaiseChanged(NameOf(Me.Text))
            RaiseChanged(NameOf(Me.HasMarks))
            RaiseChanged(NameOf(Me.AccessibleName))
        End Sub

    End Class

    Friend NotInheritable Class StateRowModel
        Inherits RowModel

        Private _stateSetting As StateSetting
        Private _mark As String = "status.unknown"
        Private _markTone As Tone = Tone.Neutral
        Private _isBusy As Boolean
        Private _words As String = ""
        Private _repair As KitCommand
        Private _line As RowCommandStrip

        Public Sub New(setting As StateSetting, scope As RowScope)
            MyBase.New(setting, scope)
            _stateSetting = setting
            FollowCommand = New DelegateUiCommand(Sub(p) Follow(), Function(p) IsLink)
            InitializeModel()
        End Sub

        Public Overrides ReadOnly Property Arrangement As RowArrangement
            Get
                Return RowArrangement.Wide
            End Get
        End Property

        Public ReadOnly Property Mark As String
            Get
                Return _mark
            End Get
        End Property

        Public ReadOnly Property MarkTone As Tone
            Get
                Return _markTone
            End Get
        End Property

        Public Overloads ReadOnly Property IsBusy As Boolean
            Get
                Return _isBusy
            End Get
        End Property

        Public ReadOnly Property Words As String
            Get
                Return _words
            End Get
        End Property

        Public ReadOnly Property Repair As KitCommand
            Get
                Return _repair
            End Get
        End Property

        Public ReadOnly Property IsLink As Boolean
            Get
                Return _stateSetting.FollowAction IsNot Nothing OrElse
                       Not String.IsNullOrEmpty(_stateSetting.TargetPage) OrElse Not String.IsNullOrEmpty(_stateSetting.TargetWindow)
            End Get
        End Property

        Public ReadOnly Property FollowCommand As DelegateUiCommand

        Friend Overrides Sub Rebind(setting As SettingBase)
            Dim fresh As StateSetting = TryCast(setting, StateSetting)
            If fresh Is Nothing OrElse Object.ReferenceEquals(fresh, _stateSetting) Then Return
            Dim wasLink As Boolean = IsLink
            _stateSetting = fresh
            Adopt(fresh)
            If wasLink <> IsLink Then
                RaiseChanged(NameOf(IsLink))
                FollowCommand.RaiseCanExecuteChanged()
            End If
            SyncLine()
        End Sub

        ''' <summary>Hands the buttons already drawn their new commands; a different set of buttons draws a new line.</summary>
        Private Sub SyncLine()
            Dim line As List(Of KitCommand) = LineCommands()
            If _line Is Nothing AndAlso line.Count = 0 Then Return
            If _line IsNot Nothing AndAlso line.Count > 0 AndAlso _line.Retarget(line) Then Return
            _line = Nothing
            RaiseChanged(NameOf(RepairHost))
        End Sub

        Public Sub Follow()
            If Scope.Session Is Nothing Then Return
            If _stateSetting.FollowAction IsNot Nothing Then
                _stateSetting.FollowAction.Invoke(Scope.Session)
            ElseIf Not String.IsNullOrEmpty(_stateSetting.TargetPage) Then
                Scope.Session.Navigate(_stateSetting.TargetPage, _stateSetting.TargetRow)
            ElseIf Not String.IsNullOrEmpty(_stateSetting.TargetWindow) Then
                Scope.Session.OpenWindow(_stateSetting.TargetWindow)
            End If
        End Sub

        Protected Overrides Sub ReadValue()
            Dim avail As Availability = If(_stateSetting.State Is Nothing, Availability.Ready, If(_stateSetting.State.Invoke(), Availability.Ready))
            Dim toneVal As Tone = If(_stateSetting.Tone IsNot Nothing, _stateSetting.Tone.Invoke(), PartStateRules.ToneOf(avail.State))
            Dim markGlyph As String = GlyphForTone(toneVal)
            Dim busyVal As Boolean = _stateSetting.Busy IsNot Nothing AndAlso _stateSetting.Busy.Invoke()
            Dim textVal As String = If(_stateSetting.Text IsNot Nothing, If(_stateSetting.Text.Invoke(), ""), If(avail.Reason, ""))

            If toneVal <> _markTone Then
                _markTone = toneVal
                RaiseChanged(NameOf(MarkTone))
            End If
            If Not String.Equals(markGlyph, _mark, StringComparison.Ordinal) Then
                _mark = markGlyph
                RaiseChanged(NameOf(Mark))
            End If
            If busyVal <> _isBusy Then
                _isBusy = busyVal
                MyBase.IsBusy = busyVal
                RaiseChanged(NameOf(IsBusy))
            End If
            If Not String.Equals(textVal, _words, StringComparison.Ordinal) Then
                _words = textVal
                RaiseChanged(NameOf(Words))
            End If
            If Not Object.ReferenceEquals(avail.Repair, _repair) Then
                _repair = avail.Repair
                RaiseChanged(NameOf(Repair))
                SyncLine()
            Else
                _line?.RefreshEnabled()
            End If
        End Sub

        Public Overrides ReadOnly Property FrameCommand As KitCommand
            Get
                Return Nothing
            End Get
        End Property

        ''' <summary>The buttons of the state line: the declared command and the repair of the state, each once.</summary>
        Public ReadOnly Property RepairHost As Object
            Get
                Dim line As List(Of KitCommand) = LineCommands()
                If line.Count = 0 Then
                    _line = Nothing
                ElseIf _line Is Nothing OrElse System.Windows.Media.VisualTreeHelper.GetParent(_line) IsNot Nothing Then
                    ' The template reads this twice (visibility and content), so a strip that is not drawn yet is
                    ' handed out again: the one on screen must be the one SyncLine retargets.
                    _line = New RowCommandStrip(line, Scope.CommandContext, Scope.Host.Parts)
                End If
                Return _line
            End Get
        End Property

        Private Function LineCommands() As List(Of KitCommand)
            Dim line As New List(Of KitCommand)()
            If Command IsNot Nothing Then line.Add(Command)
            If _repair IsNot Nothing AndAlso Not Object.ReferenceEquals(_repair, Command) Then line.Add(_repair)
            Return line
        End Function

        Private Shared Function GlyphForTone(tone As Tone) As String
            Select Case tone
                Case Tone.Ok
                    Return "status.ok"
                Case Tone.Warning
                    Return "status.warning"
                Case Tone.Danger
                    Return "status.error"
                Case Else
                    Return "status.unknown"
            End Select
        End Function

    End Class

    Friend NotInheritable Class StepRowModel
        Inherits RowModel

        Private _step As StepSetting
        Private _isDone As Boolean
        Private _strip As RowCommandStrip
        Private _commandVisible As Boolean

        Public Sub New(setting As StepSetting, scope As RowScope)
            MyBase.New(setting, scope)
            _step = setting
            InitializeModel()
        End Sub

        Friend Overrides Sub Rebind(setting As SettingBase)
            Dim fresh As StepSetting = TryCast(setting, StepSetting)
            If fresh Is Nothing OrElse Object.ReferenceEquals(fresh, _step) Then Return
            _step = fresh
            _strip = Nothing
            Adopt(fresh)
            _commandVisible = CommandIsVisible()
            RaiseChanged(NameOf(IsOptional))
            RaiseChanged(NameOf(StepCommandHost))
        End Sub

        Public Overrides ReadOnly Property Arrangement As RowArrangement
            Get
                Return RowArrangement.Wide
            End Get
        End Property

        Public ReadOnly Property IsDone As Boolean
            Get
                Return _isDone
            End Get
        End Property

        Public ReadOnly Property IsOptional As Boolean
            Get
                Return _step.Optional
            End Get
        End Property

        Public ReadOnly Property OptionalText As String
            Get
                Return If(Scope.Host.Strings IsNot Nothing, Scope.Host.Strings.OptionalStep, "optional")
            End Get
        End Property

        Public Overrides ReadOnly Property FrameCommand As KitCommand
            Get
                Return Nothing
            End Get
        End Property

        Private Function CommandIsVisible() As Boolean
            Return Command IsNot Nothing AndAlso
                   ModelWalk.CommandIsVisible(Command) AndAlso
                   ModelWalk.StateOf(Command, Scope.Host.Parts).State <> PartState.Absent
        End Function

        Public ReadOnly Property StepCommandHost As Object
            Get
                If Not CommandIsVisible() Then Return Nothing
                If _strip Is Nothing OrElse System.Windows.Media.VisualTreeHelper.GetParent(_strip) IsNot Nothing Then
                    _strip = New RowCommandStrip(New KitCommand() {Command}, Scope.CommandContext, Scope.Host.Parts)
                End If
                Return _strip
            End Get
        End Property

        Public Overrides Sub Reevaluate()
            MyBase.Reevaluate()
            Dim visibleNow As Boolean = CommandIsVisible()
            _strip?.RefreshEnabled()
            If visibleNow <> _commandVisible Then
                _commandVisible = visibleNow
                RaiseChanged(NameOf(StepCommandHost))
            End If
        End Sub

        Friend Overrides Sub Close()
            _strip = Nothing
            MyBase.Close()
        End Sub

        Protected Overrides Sub ReadValue()
            Dim doneVal As Boolean = _step.Done IsNot Nothing AndAlso _step.Done.Invoke()
            If doneVal <> _isDone Then
                _isDone = doneVal
                RaiseChanged(NameOf(IsDone))
            End If
        End Sub

    End Class

    Friend NotInheritable Class ActionRowModel
        Inherits RowModel

        Private _action As ActionSetting
        Private _commands As IReadOnlyList(Of KitCommand)
        Private _strip As RowCommandStrip

        Public Sub New(setting As ActionSetting, scope As RowScope)
            MyBase.New(setting, scope)
            _action = setting
            _commands = If(setting.Commands IsNot Nothing,
                           New ReadOnlyCollection(Of KitCommand)(setting.Commands.ToArray()),
                           New ReadOnlyCollection(Of KitCommand)(Array.Empty(Of KitCommand)()))
            InitializeModel()
        End Sub

        Friend Overrides Sub Rebind(setting As SettingBase)
            Dim fresh As ActionSetting = TryCast(setting, ActionSetting)
            If fresh Is Nothing OrElse Object.ReferenceEquals(fresh, _action) Then Return
            _action = fresh
            _commands = If(fresh.Commands IsNot Nothing,
                           New ReadOnlyCollection(Of KitCommand)(fresh.Commands.ToArray()),
                           New ReadOnlyCollection(Of KitCommand)(Array.Empty(Of KitCommand)()))
            Adopt(fresh)
            RaiseChanged(NameOf(Commands))
            RaiseChanged(NameOf(MenuCaption))
            RaiseChanged(NameOf(HasCaption))
            RaiseChanged(NameOf(AccessibleName))
            If _strip IsNot Nothing Then
                If Not _strip.Retarget(_commands) Then
                    _strip = Nothing
                    RaiseChanged(NameOf(CommandBarHost))
                End If
            End If
        End Sub

        Public Overrides ReadOnly Property Arrangement As RowArrangement
            Get
                Return RowArrangement.Stacked
            End Get
        End Property

        Public ReadOnly Property Commands As IReadOnlyList(Of KitCommand)
            Get
                Return _commands
            End Get
        End Property

        Public ReadOnly Property MenuCaption As String
            Get
                If Not String.IsNullOrEmpty(_action.MenuCaption) Then Return _action.MenuCaption
                Return If(Scope.Host.Strings IsNot Nothing, Scope.Host.Strings.More, "More")
            End Get
        End Property

        Public Overrides ReadOnly Property HasCaption As Boolean
            Get
                Return Not _action.SearchOnlyCaption AndAlso MyBase.HasCaption
            End Get
        End Property

        ''' <summary>The caption; a row without one is named by the single command it draws.</summary>
        Public Overrides ReadOnly Property AccessibleName As String
            Get
                If Not String.IsNullOrWhiteSpace(PlainCaption) Then Return PlainCaption
                Dim drawn As KitCommand() = _commands.Concat(New KitCommand() {FrameCommand}).Where(AddressOf DrawsCommand).Distinct().ToArray()
                If drawn.Length <> 1 Then Return ""
                Return KitText.PlainText(If(drawn(0).LiveCaption?.Invoke(), drawn(0).Caption))
            End Get
        End Property

        Protected Overrides Function HasVisibleContent() As Boolean
            Return _commands.Any(AddressOf DrawsCommand) OrElse DrawsCommand(FrameCommand)
        End Function

        Private Function DrawsCommand(command As KitCommand) As Boolean
            Return ModelWalk.CommandIsVisible(command) AndAlso
                   ModelWalk.StateOf(command, Scope.Host.Parts).State <> PartState.Absent
        End Function

        Public ReadOnly Property CommandBarHost As Object
            Get
                If _strip Is Nothing OrElse System.Windows.Media.VisualTreeHelper.GetParent(_strip) IsNot Nothing Then
                    _strip = New RowCommandStrip(_commands, Scope.CommandContext, Scope.Host.Parts)
                End If
                Return _strip
            End Get
        End Property

        Protected Overrides Sub ReadValue()
        End Sub

        Public Overrides Sub Reevaluate()
            MyBase.Reevaluate()
            _strip?.RefreshEnabled()
        End Sub

    End Class

    Friend NotInheritable Class LinkRowModel
        Inherits RowModel

        Private _link As LinkSetting

        Public Sub New(setting As LinkSetting, scope As RowScope)
            MyBase.New(setting, scope)
            _link = setting
            FollowCommand = New DelegateUiCommand(Sub(p) Follow())
            InitializeModel()
        End Sub

        Friend Overrides Sub Rebind(setting As SettingBase)
            Dim fresh As LinkSetting = TryCast(setting, LinkSetting)
            If fresh Is Nothing OrElse Object.ReferenceEquals(fresh, _link) Then Return
            _link = fresh
            Adopt(fresh)
        End Sub

        Public Overrides ReadOnly Property Arrangement As RowArrangement
            Get
                Return RowArrangement.Stacked
            End Get
        End Property

        Public ReadOnly Property FollowCommand As DelegateUiCommand

        Public Sub Follow()
            If Scope.Session Is Nothing Then Return
            Scope.Session.Navigate(_link.TargetPage, _link.TargetRow)
        End Sub

        Protected Overrides Sub ReadValue()
        End Sub

    End Class

    ''' <summary>An embedded list (KIT_API.md 2.5): its own command bar above a <see cref="Sza.UiKit.Controls.KitList"/> that is as
    ''' tall as its rows up to <c>MaxRows</c>. The element is built once, when the row is first drawn; every later read of the row
    ''' reloads the list.</summary>
    Friend NotInheritable Class ListRowModel
        Inherits RowModel

        Private ReadOnly _listSetting As ListSetting
        Private _created As Boolean
        Private _element As FrameworkElement
        Private _control As Sza.UiKit.Controls.KitList
        Private _bar As Sza.UiKit.Controls.KitCommandBar

        Public Sub New(setting As ListSetting, scope As RowScope)
            MyBase.New(setting, scope)
            _listSetting = setting
            Me.List = setting.List
            Me.MaxRows = If(setting.MaxRows > 0, setting.MaxRows, 8)
            InitializeModel()
        End Sub

        Public Overrides ReadOnly Property Arrangement As RowArrangement
            Get
                Return RowArrangement.Wide
            End Get
        End Property

        Public Overrides ReadOnly Property HasCaption As Boolean
            Get
                Return Not _listSetting.SearchOnlyCaption AndAlso MyBase.HasCaption
            End Get
        End Property

        Public ReadOnly Property List As ListSpec
        Public ReadOnly Property MaxRows As Integer

        ''' <summary>The list control; Nothing until <see cref="Element"/> has been read.</summary>
        Friend ReadOnly Property Control As Sza.UiKit.Controls.KitList
            Get
                Return _control
            End Get
        End Property

        Friend ReadOnly Property CommandBar As Sza.UiKit.Controls.KitCommandBar
            Get
                Return _bar
            End Get
        End Property

        Public ReadOnly Property Element As FrameworkElement
            Get
                If Not _created Then
                    _created = True
                    Try
                        _element = Build()
                    Catch ex As Exception
                        ' A binding swallows what a getter throws, so the fault is said in the row and traced.
                        Trace.TraceError("ListRowModel {0}: {1}", Id, ex)
                        _element = Nothing
                        Refuse(If(Scope.Host.Strings IsNot Nothing, Scope.Host.Strings.CommandFailed, "Failed"))
                    End Try
                End If
                Return _element
            End Get
        End Property

        Private Function Build() As FrameworkElement
            If List Is Nothing Then Throw New InvalidOperationException("ListSetting has no List: " & Id)

            _control = New Sza.UiKit.Controls.KitList(List, Scope.Session, Nothing, Scope.Host) With {.MaxRows = Me.MaxRows}
            System.Windows.Automation.AutomationProperties.SetName(_control, PlainCaption)

            Dim panel As New System.Windows.Controls.StackPanel()
            Dim commands = List.Commands
            If commands IsNot Nothing AndAlso commands.Any(Function(c) (c.Place And CommandPlace.Bar) <> 0) Then
                _bar = New Sza.UiKit.Controls.KitCommandBar(commands, AddressOf _control.Context) With {
                    .Wraps = True,
                    .Look = Sza.UiKit.Controls.CommandLook.Flat
                }
                _bar.Attach(_control.Runner)
                _control.OnCommandBarRefreshHook = AddressOf RefreshBar
                AddHandler _control.Selection.Changed, AddressOf OnListChanged
                AddHandler _control.Core.RowsChanged, AddressOf OnListChanged
                panel.Children.Add(_bar)
                _bar.Refresh()
            End If
            panel.Children.Add(_control)

            Dim unused = _control.RefreshAsync()
            Return panel
        End Function

        Private Sub RefreshBar()
            _bar?.Refresh()
        End Sub

        Private Sub OnListChanged(sender As Object, e As EventArgs)
            RefreshBar()
        End Sub

        Protected Overrides Sub ReadValue()
            If _control Is Nothing Then Return
            Dim unused = _control.RefreshAsync()
        End Sub

        Friend Overrides Sub Close()
            If _control IsNot Nothing Then
                If _bar IsNot Nothing Then
                    _control.OnCommandBarRefreshHook = Nothing
                    RemoveHandler _control.Selection.Changed, AddressOf OnListChanged
                    RemoveHandler _control.Core.RowsChanged, AddressOf OnListChanged
                End If
                _control.StopLoading()
            End If
            MyBase.Close()
        End Sub

    End Class

    Friend NotInheritable Class CustomRowModel
        Inherits RowModel

        Private ReadOnly _custom As CustomSetting
        Private _created As Boolean
        Private _element As FrameworkElement

        Public Sub New(setting As CustomSetting, scope As RowScope)
            MyBase.New(setting, scope)
            _custom = setting
            InitializeModel()
        End Sub

        Public Overrides ReadOnly Property Arrangement As RowArrangement
            Get
                Return If(_custom.Arrangement = CustomRowArrangement.Inline, RowArrangement.Stacked, RowArrangement.Wide)
            End Get
        End Property

        Public ReadOnly Property Element As FrameworkElement
            Get
                If Not _created Then
                    _created = True
                    If _custom.Create IsNot Nothing Then
                        Try
                            _element = _custom.Create.Invoke()
                        Catch
                            _element = Nothing
                            Refuse(If(Scope.Host.Strings IsNot Nothing, Scope.Host.Strings.CommandFailed, "Failed"))
                        End Try
                    End If
                End If
                Return _element
            End Get
        End Property

        Protected Overrides Sub ReadValue()
        End Sub

    End Class

    Friend MustInherit Class CustomValueRowModel
        Inherits RowModel

        Protected Sub New(setting As SettingBase, scope As RowScope)
            MyBase.New(setting, scope)
        End Sub

        Public MustOverride ReadOnly Property Element As FrameworkElement
    End Class

    Friend NotInheritable Class CustomValueRowModel(Of T)
        Inherits CustomValueRowModel

        Private ReadOnly _setting As CustomValueSetting(Of T)
        Private ReadOnly _slot As ValueSlot(Of T)
        Private _value As T
        Private _created As Boolean
        Private _element As FrameworkElement

        Public Sub New(setting As CustomValueSetting(Of T), scope As RowScope)
            MyBase.New(setting, scope)
            _setting = setting
            _slot = New ValueSlot(Of T)(Me)
            InitializeModel()
        End Sub

        Public ReadOnly Property Value As T
            Get
                Return _value
            End Get
        End Property

        Public ReadOnly Property Slot As IValueSlot(Of T)
            Get
                Return _slot
            End Get
        End Property

        Public Overrides ReadOnly Property Arrangement As RowArrangement
            Get
                Return If(_setting.Arrangement = CustomRowArrangement.Inline, RowArrangement.Stacked, RowArrangement.Wide)
            End Get
        End Property

        Public Overrides ReadOnly Property Element As FrameworkElement
            Get
                If Not _created Then
                    _created = True
                    If _setting.Create IsNot Nothing Then
                        Try
                            _element = _setting.Create.Invoke(_slot)
                        Catch
                            _element = Nothing
                            Refuse(If(Scope.Host.Strings IsNot Nothing, Scope.Host.Strings.CommandFailed, "Failed"))
                        End Try
                    End If
                End If
                Return _element
            End Get
        End Property

        Protected Overrides Sub RegisterWithDrafts()
            Dim drafts As DraftSession = Scope.Drafts
            If drafts IsNot Nothing AndAlso drafts.IsDraft(Setting) Then
                drafts.Register(Me, Function() If(_setting.Read Is Nothing, CObj(Nothing), CObj(_setting.Read.Invoke())))
            End If
        End Sub

        Friend Sub CommitValue(val As T)
            Dim drafts As DraftSession = Scope.Drafts
            If drafts IsNot Nothing AndAlso drafts.IsDraft(Setting) Then
                drafts.SetPending(Me, val)
                _value = val
                Dim check = _setting.Validate
                Dim msg As String = If(check Is Nothing, Nothing, check.Invoke(val))
                If String.IsNullOrEmpty(msg) Then ClearRefusal() Else Refuse(msg)
                IsPending = drafts.IsChanged(Me)
                _slot.RaiseChanged()
                Dim again = Scope.Reevaluate
                If again IsNot Nothing Then again.Invoke()
                Return
            End If

            Dim validate = _setting.Validate
            CommitPipeline.Run(Me,
                Function() If(validate Is Nothing, Nothing, validate.Invoke(val)),
                Sub()
                    If _setting.Write IsNot Nothing Then _setting.Write.Invoke(val)
                End Sub,
                Sub() ReadValue())
        End Sub

        Protected Overrides Sub ReadValue()
            Dim drafts As DraftSession = Scope.Drafts
            If drafts IsNot Nothing AndAlso drafts.IsDraft(Setting) Then
                _value = drafts.Current(Of T)(Me)
                IsPending = drafts.IsChanged(Me)
            Else
                _value = If(_setting.Read Is Nothing, Nothing, _setting.Read.Invoke())
                IsPending = False
            End If
            _slot.RaiseChanged()
        End Sub

        Protected Overrides Sub OnEnabledChanged()
            MyBase.OnEnabledChanged()
            If _slot IsNot Nothing Then _slot.RaiseChanged()
        End Sub

        Friend Overrides Function Revalidate() As Boolean
            Dim check = _setting.Validate
            If check Is Nothing Then
                ClearRefusal()
                Return True
            End If
            Dim msg As String = check.Invoke(_value)
            If String.IsNullOrEmpty(msg) Then
                ClearRefusal()
                Return True
            End If
            Refuse(msg)
            Return False
        End Function

    End Class

    Friend NotInheritable Class ValueSlot(Of T)
        Implements IValueSlot(Of T)

        Private ReadOnly _row As CustomValueRowModel(Of T)

        Friend Sub New(row As CustomValueRowModel(Of T))
            _row = row
        End Sub

        Public ReadOnly Property Value As T Implements IValueSlot(Of T).Value
            Get
                Return _row.Value
            End Get
        End Property

        Public Sub Commit(value As T) Implements IValueSlot(Of T).Commit
            _row.CommitValue(value)
        End Sub

        Public ReadOnly Property IsEnabled As Boolean Implements IValueSlot(Of T).IsEnabled
            Get
                Return _row.IsEnabled
            End Get
        End Property

        Public ReadOnly Property Session As IPageSession Implements IValueSlot(Of T).Session
            Get
                Return _row.Scope.Session
            End Get
        End Property

        Public Event Changed As EventHandler Implements IValueSlot(Of T).Changed

        Friend Sub RaiseChanged()
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

    End Class

    ''' <summary>Polls a 0..1 level value while the row is shown and formats the accompanying word count.</summary>
    Friend NotInheritable Class LevelMeterRowModel
        Inherits RowModel

        Private _meter As LevelMeterSetting
        Private ReadOnly _timer As DispatcherTimer
        Private _level As Double
        Private _valueText As String = ""
        Private _closed As Boolean

        Public Sub New(setting As LevelMeterSetting, scope As RowScope)
            MyBase.New(setting, scope)
            _meter = setting
            If setting.RefreshEvery > TimeSpan.Zero Then
                _timer = New DispatcherTimer With {.Interval = setting.RefreshEvery}
                AddHandler _timer.Tick, AddressOf OnTick
            End If
            InitializeModel()
        End Sub

        Friend Overrides Sub Rebind(setting As SettingBase)
            Dim fresh As LevelMeterSetting = TryCast(setting, LevelMeterSetting)
            If fresh Is Nothing OrElse Object.ReferenceEquals(fresh, _meter) Then Return
            _meter = fresh
            Adopt(fresh)
        End Sub

        Public Overrides ReadOnly Property Arrangement As RowArrangement
            Get
                Return RowArrangement.Stacked
            End Get
        End Property

        Public ReadOnly Property Level As Double
            Get
                Return _level
            End Get
        End Property

        Public ReadOnly Property ValueText As String
            Get
                Return _valueText
            End Get
        End Property

        Protected Overrides Sub ReadValue()
            Dim raw As Double = If(_meter.Level IsNot Nothing, _meter.Level.Invoke(), 0.0)
            If Double.IsNaN(raw) OrElse Double.IsInfinity(raw) Then raw = 0.0
            Dim clamped As Double = Math.Max(0.0, Math.Min(1.0, raw))
            Dim textVal As String
            If _meter.ValueText IsNot Nothing Then
                textVal = If(_meter.ValueText.Invoke(clamped), "")
            Else
                Dim culture As CultureInfo = If(Scope.Host.UiCulture, CultureInfo.InvariantCulture)
                textVal = String.Format(culture, "{0} %", CInt(Math.Round(clamped * 100.0)))
            End If
            If Math.Abs(clamped - _level) >= 0.0001 Then
                _level = clamped
                RaiseChanged(NameOf(Level))
            End If
            If Not String.Equals(textVal, _valueText, StringComparison.Ordinal) Then
                _valueText = textVal
                RaiseChanged(NameOf(ValueText))
            End If
        End Sub

        Public Overrides Sub Reevaluate()
            MyBase.Reevaluate()
            SyncTimer()
        End Sub

        Friend Overrides Sub Close()
            _closed = True
            If _timer IsNot Nothing Then
                _timer.Stop()
                RemoveHandler _timer.Tick, AddressOf OnTick
            End If
            MyBase.Close()
        End Sub

        Private Sub SyncTimer()
            If _timer Is Nothing Then Return
            If Not _closed AndAlso IsShown AndAlso _meter.Level IsNot Nothing Then
                If Not _timer.IsEnabled Then _timer.Start()
            ElseIf _timer.IsEnabled Then
                _timer.Stop()
            End If
        End Sub

        Private Sub OnTick(sender As Object, e As EventArgs)
            If _closed OrElse Not IsShown Then
                _timer?.Stop()
                Return
            End If
            ReadValue()
        End Sub

    End Class

    Friend NotInheritable Class RowKindConverter
        Implements IValueConverter

        Public Shared ReadOnly IsLink As IValueConverter = New RowKindConverter(Function(v) TypeOf v Is LinkRowModel)
        Public Shared ReadOnly IsCheck As IValueConverter = New RowKindConverter(Function(v) TypeOf v Is BoolRowModel)
        Public Shared ReadOnly DrawsOwnCaption As IValueConverter =
            New RowKindConverter(Function(v) TypeOf v Is StateRowModel OrElse TypeOf v Is StepRowModel)

        Private ReadOnly _isKind As Func(Of Object, Boolean)

        Private Sub New(isKind As Func(Of Object, Boolean))
            _isKind = isKind
        End Sub

        Public Function Convert(value As Object, targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IValueConverter.Convert
            Return _isKind(value)
        End Function

        Public Function ConvertBack(value As Object, targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IValueConverter.ConvertBack
            Return Binding.DoNothing
        End Function
    End Class

End Namespace
