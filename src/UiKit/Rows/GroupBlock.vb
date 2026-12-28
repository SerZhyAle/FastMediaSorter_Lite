Imports System.Collections.ObjectModel
Imports System.ComponentModel
Imports System.Globalization
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Automation.Peers
Imports System.Windows.Automation.Provider
Imports System.Windows.Controls
Imports System.Windows.Input
Imports System.Windows.Media
Imports System.Windows.Threading
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Namespace Rows

    Friend NotInheritable Class GroupModel
        Implements INotifyPropertyChanged

        Private ReadOnly _scope As RowScope
        Private ReadOnly _rowScope As RowScope
        Private ReadOnly _remembered As Func(Of String, Boolean?)
        Private _isOpen As Boolean
        Private _rememberedOpen As Boolean
        Private _isOpenedForVisit As Boolean
        Private _isShown As Boolean = True
        Private _isStateFixed As Boolean
        Private _lastOpenWhen As Boolean?
        Private _openWhenOverridden As Boolean
        Private _state As Availability = Availability.Ready
        Private _areRowsDrawn As Boolean = True
        Private _rowCountText As String = "0"
        Private _caption As String = ""
        Private _summaryText As String = ""
        Private ReadOnly _readers As New ReadGuard()

        Public Sub New(group As SettingGroup, scope As RowScope, Optional remembered As Func(Of String, Boolean?) = Nothing)
            If group Is Nothing Then Throw New ArgumentNullException(NameOf(group))
            If scope Is Nothing Then Throw New ArgumentNullException(NameOf(scope))
            Me.Group = group
            _scope = scope
            _remembered = remembered
            Me.Id = group.Id
            _caption = KitText.PlainText(group.Caption)
            Me.Description = group.Description
            Me.ShowHeader = group.ShowHeader
            Me.Collapsible = group.Collapsible AndAlso group.ShowHeader
            Me.ShowRowCount = group.ShowRowCount AndAlso scope.ShowRowCounts
            Me.Rows = New ObservableCollection(Of RowModel)()
            Me.DraftBars = New ObservableCollection(Of DraftBarRowModel)()
            Me.HeaderCommands = If(group.HeaderCommands IsNot Nothing,
                                   New ReadOnlyCollection(Of KitCommand)(group.HeaderCommands.Take(2).ToArray()),
                                   New ReadOnlyCollection(Of KitCommand)(Array.Empty(Of KitCommand)()))
            Me.Commands = If(group.Commands IsNot Nothing,
                             New ReadOnlyCollection(Of KitCommand)(group.Commands.ToArray()),
                             New ReadOnlyCollection(Of KitCommand)(Array.Empty(Of KitCommand)()))

            _rowScope = New RowScope(scope.Host, scope.Session, scope.PageId) With {
                .AfterCommit = scope.AfterCommit,
                .Reevaluate = scope.Reevaluate,
                .CommandContext = scope.CommandContext,
                .Reveal = scope.Reveal,
                .Drafts = scope.Drafts,
                .ShowPendingLine = scope.ShowPendingLine,
                .Container = AddressOf EffectiveContainerState
            }

            InitOpenState()
            SyncRows()
            ReevaluateCore(False)
        End Sub

        Public ReadOnly Property Group As SettingGroup
        Public ReadOnly Property Scope As RowScope
            Get
                Return _scope
            End Get
        End Property
        Public ReadOnly Property Id As String
        Public ReadOnly Property Caption As String
            Get
                Return _caption
            End Get
        End Property
        Public ReadOnly Property Description As String
        ''' <summary>False collapses the group header band while keeping Caption for search and accessibility.</summary>
        Public ReadOnly Property ShowHeader As Boolean
        Public ReadOnly Property Collapsible As Boolean
        ''' <summary>FMSWIN-0982: False collapses the header's visible-row count (copied once from the declaration).</summary>
        Public ReadOnly Property ShowRowCount As Boolean
        Public ReadOnly Property Rows As ObservableCollection(Of RowModel)
        Public ReadOnly Property DraftBars As ObservableCollection(Of DraftBarRowModel)
        Public ReadOnly Property HeaderCommands As IReadOnlyList(Of KitCommand)
        Public ReadOnly Property Commands As IReadOnlyList(Of KitCommand)

        Public ReadOnly Property RowCountText As String
            Get
                Return _rowCountText
            End Get
        End Property

        Public Property IsOpen As Boolean
            Get
                Return _isOpen
            End Get
            Set(value As Boolean)
                Dim target As Boolean = If(Not Collapsible, True, value)
                If _isOpen = target Then Return
                _isOpen = target
                _isOpenedForVisit = False
                _rememberedOpen = target
                If _lastOpenWhen.HasValue Then
                    _openWhenOverridden = (target <> _lastOpenWhen.Value)
                End If
                RaiseChanged(NameOf(IsOpen))
                UpdateSummary()
                RaiseEvent OpenStateChanged(Me, EventArgs.Empty)
            End Set
        End Property

        Friend ReadOnly Property CapturedOpen As Boolean
            Get
                If _isOpenedForVisit Then Return _rememberedOpen
                Return _isOpen
            End Get
        End Property

        Public ReadOnly Property SummaryText As String
            Get
                Return _summaryText
            End Get
        End Property

        Public Overrides Function ToString() As String
            Return If(Not String.IsNullOrWhiteSpace(Caption), Caption, If(Id, ""))
        End Function

        Friend Event VisibilityChanged As EventHandler

        Public Property IsShown As Boolean
            Get
                Return _isShown
            End Get
            Set(value As Boolean)
                If _isShown = value Then Return
                _isShown = value
                RaiseChanged(NameOf(IsShown))
                RaiseEvent VisibilityChanged(Me, EventArgs.Empty)
            End Set
        End Property

        Public ReadOnly Property IsStateFixed As Boolean
            Get
                Return _isStateFixed
            End Get
        End Property

        Public ReadOnly Property State As Availability
            Get
                Return _state
            End Get
        End Property

        Public ReadOnly Property AreRowsDrawn As Boolean
            Get
                Return _areRowsDrawn
            End Get
        End Property

        Public Sub OpenForVisit()
            If _isOpen Then Return
            If Not _isOpenedForVisit Then
                _rememberedOpen = _isOpen
            End If
            _isOpenedForVisit = True
            _isOpen = True
            RaiseChanged(NameOf(IsOpen))
            UpdateSummary()
        End Sub

        Friend Sub ApplyRemembered(remembered As Boolean?)
            If Not Collapsible Then
                SetOpenInternal(True, recordRemembered:=True)
                Return
            End If
            Dim forced As Boolean? = EvaluateOpenWhen()
            If forced.HasValue Then
                _isStateFixed = True
                If Not _openWhenOverridden Then
                    SetOpenInternal(forced.Value, recordRemembered:=False)
                End If
                Return
            End If
            _isStateFixed = False
            Dim target As Boolean = If(remembered.HasValue, remembered.Value, Group.InitiallyOpen)
            SetOpenInternal(target, recordRemembered:=True)
        End Sub

        Public Function Find(rowId As String) As RowModel
            If String.IsNullOrEmpty(rowId) Then Return Nothing
            For Each r As RowModel In Rows
                If String.Equals(r.Id, rowId, StringComparison.Ordinal) Then Return r
            Next
            Return Nothing
        End Function

        ''' <summary>Re-reads the group. What its declaration throws is logged and leaves the group as it was drawn; a
        ''' page that is being built has no such guard, so a broken page still fails as a page (FMSWIN-0779).</summary>
        Public Sub Refresh()
            ReadAgain(AddressOf SyncRows)
            Dim visibilityChanged As Boolean = False
            For Each r As RowModel In Rows
                Dim wasShown As Boolean = r.IsShown
                r.Refresh()
                If r.IsShown <> wasShown Then visibilityChanged = True
            Next
            ReadAgain(Sub() ReevaluateCore(visibilityChanged))
        End Sub

        Public Sub Reevaluate()
            ReadAgain(Sub() ReevaluateCore(False))
        End Sub

        Private Sub ReadAgain(read As Action)
            _readers.Run("group " & _scope.PageId & "/" & Id, read)
        End Sub

        Private Sub ReevaluateCore(alreadyChanged As Boolean)
            Dim own As Availability = ModelWalk.StateOf(Group, _scope.Host.Parts)
            If own.State <> _state.State OrElse Not String.Equals(own.Reason, _state.Reason, StringComparison.Ordinal) OrElse Not Object.ReferenceEquals(own.Repair, _state.Repair) Then
                _state = own
                RaiseChanged(NameOf(State))
            End If

            Dim rowsDrawn As Boolean = (own.State <> PartState.Absent AndAlso own.State <> PartState.Off)
            If rowsDrawn <> _areRowsDrawn Then
                _areRowsDrawn = rowsDrawn
                RaiseChanged(NameOf(AreRowsDrawn))
            End If

            If Group.OpenWhen IsNot Nothing Then
                Dim forced As Boolean? = EvaluateOpenWhen()
                If forced.HasValue Then
                    If Not _isStateFixed Then
                        _isStateFixed = True
                        RaiseChanged(NameOf(IsStateFixed))
                    End If
                    If Not _openWhenOverridden Then
                        SetOpenInternal(forced.Value, recordRemembered:=False)
                    End If
                ElseIf _isStateFixed Then
                    _isStateFixed = False
                    RaiseChanged(NameOf(IsStateFixed))
                End If
            End If

            Dim shownCount As Integer = 0
            Dim visibilityChanged As Boolean = alreadyChanged
            For Each r As RowModel In Rows
                Dim wasShown As Boolean = r.IsShown
                r.ReevaluateGuarded()
                If r.IsShown <> wasShown Then visibilityChanged = True
                If r.IsShown Then shownCount += 1
            Next

            Dim culture As CultureInfo = If(_scope.Host.UiCulture, CultureInfo.InvariantCulture)
            Dim countStr As String = shownCount.ToString(culture)
            If Not String.Equals(_rowCountText, countStr, StringComparison.Ordinal) Then
                _rowCountText = countStr
                RaiseChanged(NameOf(RowCountText))
            End If

            Dim visible As Boolean = True
            If own.State = PartState.Absent Then
                visible = False
            ElseIf own.State = PartState.Ready Then
                If Group.VisibleWhen IsNot Nothing AndAlso Not Group.VisibleWhen.Invoke() Then
                    visible = False
                ElseIf Group.HideWhenEmpty AndAlso shownCount = 0 Then
                    visible = False
                End If
            End If
            IsShown = visible
            UpdateCaption()
            UpdateSummary()
            RaiseEvent Refreshed(Me, EventArgs.Empty)
            If visibilityChanged Then RaiseEvent RowVisibilityChanged(Me, EventArgs.Empty)
        End Sub

        Friend Sub Close()
            For Each r As RowModel In Rows
                r.Close()
            Next
            Rows.Clear()
            DraftBars.Clear()
        End Sub

        Private Sub InitOpenState()
            If Not Collapsible Then
                _isOpen = True
                _rememberedOpen = True
                Return
            End If
            Dim forced As Boolean? = EvaluateOpenWhen()
            If forced.HasValue Then
                _isStateFixed = True
                _isOpen = forced.Value
                _rememberedOpen = forced.Value
                Return
            End If
            Dim remVal As Boolean? = If(_remembered IsNot Nothing, _remembered.Invoke(Id), Nothing)
            _isOpen = If(remVal.HasValue, remVal.Value, Group.InitiallyOpen)
            _rememberedOpen = _isOpen
        End Sub

        Private Function EvaluateOpenWhen() As Boolean?
            If Group.OpenWhen Is Nothing Then
                _lastOpenWhen = Nothing
                _openWhenOverridden = False
                Return Nothing
            End If
            Dim forced As Boolean? = Group.OpenWhen.Invoke()
            If Not Nullable.Equals(forced, _lastOpenWhen) Then
                _lastOpenWhen = forced
                _openWhenOverridden = False
            End If
            Return forced
        End Function

        Private Sub SetOpenInternal(open As Boolean, recordRemembered As Boolean)
            Dim target As Boolean = If(Not Collapsible, True, open)
            If recordRemembered Then
                _rememberedOpen = target
                _isOpenedForVisit = False
            End If
            If _isOpen = target Then Return
            _isOpen = target
            RaiseChanged(NameOf(IsOpen))
            UpdateSummary()
        End Sub

        Private Sub SyncRows()
            Dim desired = ModelWalk.Rows(Group)
            Dim kept As New List(Of RowModel)()
            Dim existingById As New Dictionary(Of String, RowModel)(StringComparer.Ordinal)
            For Each r As RowModel In Rows
                If Not existingById.ContainsKey(r.Id) Then existingById(r.Id) = r
            Next

            For Each setting As SettingBase In desired
                If ModelWalk.StateOf(setting, _scope.Host.Parts).State = PartState.Absent Then Continue For
                Dim existing As RowModel = Nothing
                If existingById.TryGetValue(setting.Id, existing) AndAlso SameRowKind(existing.Setting, setting) Then
                    existing.Rebind(setting)
                    kept.Add(existing)
                    existingById.Remove(setting.Id)
                Else
                    kept.Add(RowModelFactory.Create(setting, _rowScope))
                End If
            Next

            For Each obsolete As RowModel In existingById.Values
                obsolete.Close()
            Next

            ' Update ObservableCollection in place so surviving elements keep their visual instances
            For i As Integer = Rows.Count - 1 To 0 Step -1
                If Not kept.Contains(Rows(i)) Then
                    Rows.RemoveAt(i)
                End If
            Next
            For i As Integer = 0 To kept.Count - 1
                Dim target As RowModel = kept(i)
                If i < Rows.Count AndAlso Object.ReferenceEquals(Rows(i), target) Then Continue For
                Dim oldIdx As Integer = Rows.IndexOf(target)
                If oldIdx >= 0 Then
                    Rows.Move(oldIdx, i)
                Else
                    Rows.Insert(i, target)
                End If
            Next
        End Sub

        Private Shared Function SameRowKind(existing As SettingBase, fresh As SettingBase) As Boolean
            If existing Is Nothing OrElse fresh Is Nothing Then Return False
            If Not Object.ReferenceEquals(existing.GetType(), fresh.GetType()) Then Return False
            Dim existingChoice As ChoiceSetting = TryCast(existing, ChoiceSetting)
            If existingChoice IsNot Nothing Then
                Dim freshChoice As ChoiceSetting = DirectCast(fresh, ChoiceSetting)
                If existingChoice.Style <> freshChoice.Style Then Return False
            End If
            Return True
        End Function

        Private Function EffectiveContainerState() As Availability
            Dim outer As Availability = If(_scope.Container Is Nothing, Availability.Ready, If(_scope.Container.Invoke(), Availability.Ready))
            If _state.State = PartState.Restricted OrElse _state.State = PartState.Off OrElse _state.State = PartState.Broken Then
                Return _state
            End If
            Return outer
        End Function

        Private Sub UpdateCaption()
            Dim raw As String = Group.Caption
            If Group.DynamicCaption IsNot Nothing Then
                Try
                    Dim dyn As String = Group.DynamicCaption.Invoke()
                    If Not String.IsNullOrEmpty(dyn) Then raw = dyn
                Catch
                    raw = Group.Caption
                End Try
            End If
            Dim text As String = KitText.PlainText(raw)
            If Not String.Equals(_caption, text, StringComparison.Ordinal) Then
                _caption = text
                RaiseChanged(NameOf(Caption))
            End If
        End Sub

        Private Sub UpdateSummary()
            Dim text As String = ""
            If Not _isOpen AndAlso Group.Summary IsNot Nothing Then
                Try
                    text = If(Group.Summary.Invoke(), "")
                Catch
                    text = ""
                End Try
            End If
            If Not String.Equals(_summaryText, text, StringComparison.Ordinal) Then
                _summaryText = text
                RaiseChanged(NameOf(SummaryText))
            End If
        End Sub

        Private Sub RaiseChanged(name As String)
            RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(name))
        End Sub

        Friend Event OpenStateChanged As EventHandler
        Friend Event RowVisibilityChanged As EventHandler
        Friend Event Refreshed As EventHandler
        Public Event PropertyChanged As PropertyChangedEventHandler Implements INotifyPropertyChanged.PropertyChanged

    End Class

    Friend Class GroupBlock
        Inherits Control

        Private _headerBand As UIElement
        Private _headerCommandsHost As ContentControl
        Private _commandsHost As ContentControl
        Private _groupStrip As Controls.KitStateStrip
        Private _rowsControl As ItemsControl
        Private _marker As UIElement
        Private _model As GroupModel
        Private _lastNotifiedOpen As Boolean?
        Private _rowsPeerResetQueued As Boolean

        Shared Sub New()
            DefaultStyleKeyProperty.OverrideMetadata(GetType(GroupBlock),
                                                     New FrameworkPropertyMetadata(GetType(GroupBlock)))
            FlowDirectionProperty.OverrideMetadata(GetType(GroupBlock),
                                                   New FrameworkPropertyMetadata(FlowDirection.LeftToRight, AddressOf OnFlowDirectionChanged))
            FocusableProperty.OverrideMetadata(GetType(GroupBlock), New FrameworkPropertyMetadata(False))
            IsTabStopProperty.OverrideMetadata(GetType(GroupBlock), New FrameworkPropertyMetadata(False))
        End Sub

        Public Shared ReadOnly ModelProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(Model), GetType(GroupModel), GetType(GroupBlock),
                                        New FrameworkPropertyMetadata(Nothing, AddressOf OnModelChanged))

        Private Shared ReadOnly MarkerAnglePropertyKey As DependencyPropertyKey =
            DependencyProperty.RegisterReadOnly(NameOf(MarkerAngle), GetType(Double), GetType(GroupBlock),
                                                New FrameworkPropertyMetadata(0.0))

        Public Shared ReadOnly MarkerAngleProperty As DependencyProperty = MarkerAnglePropertyKey.DependencyProperty

        Public Property Model As GroupModel
            Get
                Return TryCast(GetValue(ModelProperty), GroupModel)
            End Get
            Set(value As GroupModel)
                SetValue(ModelProperty, value)
            End Set
        End Property

        Public ReadOnly Property MarkerAngle As Double
            Get
                Return CDbl(GetValue(MarkerAngleProperty))
            End Get
        End Property

        Public Overrides Sub OnApplyTemplate()
            MyBase.OnApplyTemplate()
            If _headerBand IsNot Nothing Then
                RemoveHandler _headerBand.MouseLeftButtonUp, AddressOf OnHeaderClick
                RemoveHandler _headerBand.KeyDown, AddressOf OnHeaderKeyDown
            End If
            _headerBand = TryCast(GetTemplateChild("PART_Header"), UIElement)
            If _headerBand IsNot Nothing Then
                AddHandler _headerBand.MouseLeftButtonUp, AddressOf OnHeaderClick
                AddHandler _headerBand.KeyDown, AddressOf OnHeaderKeyDown
            End If
            _headerCommandsHost = TryCast(GetTemplateChild("PART_HeaderCommands"), ContentControl)
            _commandsHost = TryCast(GetTemplateChild("PART_Commands"), ContentControl)
            _groupStrip = TryCast(GetTemplateChild("PART_GroupStrip"), Controls.KitStateStrip)
            _rowsControl = TryCast(GetTemplateChild("PART_Rows"), ItemsControl)
            _marker = TryCast(GetTemplateChild("PART_Marker"), UIElement)
            SyncCommandHosts()
            UpdateMarkerAngle()
        End Sub

        Protected Overrides Function OnCreateAutomationPeer() As AutomationPeer
            Return New GroupBlockAutomationPeer(Me)
        End Function

        Private Shared Sub OnModelChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim block As GroupBlock = TryCast(d, GroupBlock)
            If block Is Nothing Then Return
            If block._model IsNot Nothing Then
                RemoveHandler block._model.PropertyChanged, AddressOf block.OnModelPropertyChanged
                RemoveHandler block._model.RowVisibilityChanged, AddressOf block.OnRowVisibilityChanged
                RemoveHandler block._model.Refreshed, AddressOf block.OnModelRefreshed
            End If
            block._model = TryCast(e.NewValue, GroupModel)
            block._lastNotifiedOpen = If(block._model IsNot Nothing, block._model.IsOpen, CType(Nothing, Boolean?))
            block.DataContext = block._model
            If block._model IsNot Nothing Then
                AddHandler block._model.PropertyChanged, AddressOf block.OnModelPropertyChanged
                AddHandler block._model.RowVisibilityChanged, AddressOf block.OnRowVisibilityChanged
                AddHandler block._model.Refreshed, AddressOf block.OnModelRefreshed
                If block._model.Group.CaptionMinWidth > 0.0 Then
                    SettingRow.SetCaptionMinWidth(block, block._model.Group.CaptionMinWidth)
                Else
                    block.ClearValue(SettingRow.CaptionMinWidthProperty)
                End If
                If block._model.Group.ChoiceMinWidth > 0.0 Then
                    SettingRow.SetChoiceMinWidth(block, block._model.Group.ChoiceMinWidth)
                Else
                    block.ClearValue(SettingRow.ChoiceMinWidthProperty)
                End If
            Else
                block.ClearValue(SettingRow.CaptionMinWidthProperty)
                block.ClearValue(SettingRow.ChoiceMinWidthProperty)
            End If
            block.SyncCommandHosts()
            block.UpdateMarkerAngle()
        End Sub

        Private Shared Sub OnFlowDirectionChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim block As GroupBlock = TryCast(d, GroupBlock)
            If block IsNot Nothing Then block.UpdateMarkerAngle()
        End Sub

        Private Sub OnModelPropertyChanged(sender As Object, e As PropertyChangedEventArgs)
            If String.Equals(e.PropertyName, NameOf(GroupModel.IsOpen), StringComparison.Ordinal) OrElse String.IsNullOrEmpty(e.PropertyName) Then
                UpdateMarkerAngle()
                NotifyExpandCollapseChanged()
            End If
            If String.Equals(e.PropertyName, NameOf(GroupModel.IsShown), StringComparison.Ordinal) OrElse String.IsNullOrEmpty(e.PropertyName) Then
                QueueRowsPeerReset()
            End If
        End Sub

        Private Sub OnRowVisibilityChanged(sender As Object, e As EventArgs)
            QueueRowsPeerReset()
        End Sub

        Friend Sub QueueRowsPeerReset()
            If _rowsPeerResetQueued Then Return
            _rowsPeerResetQueued = True
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, New Action(AddressOf ResetRowsAutomationPeer))
        End Sub

        Private Sub OnModelRefreshed(sender As Object, e As EventArgs)
            Dim headerStrip As RowCommandStrip = TryCast(_headerCommandsHost?.Content, RowCommandStrip)
            headerStrip?.RefreshEnabled()
            Dim commandStrip As RowCommandStrip = TryCast(_commandsHost?.Content, RowCommandStrip)
            commandStrip?.RefreshEnabled()
        End Sub

        Private Sub ResetRowsAutomationPeer()
            _rowsPeerResetQueued = False
            Dim blockPeer As AutomationPeer = UIElementAutomationPeer.FromElement(Me)
            If blockPeer IsNot Nothing Then blockPeer.ResetChildrenCache()
            If _rowsControl Is Nothing Then Return
            Dim peer As AutomationPeer = UIElementAutomationPeer.FromElement(_rowsControl)
            If peer Is Nothing Then Return
            peer.ResetChildrenCache()
            Dim children As List(Of AutomationPeer) = peer.GetChildren()
            If children IsNot Nothing Then
                For Each child As AutomationPeer In children
                    child.ResetChildrenCache()
                Next
            End If
        End Sub

        Private Sub OnHeaderClick(sender As Object, e As MouseButtonEventArgs)
            If _model Is Nothing OrElse Not _model.Collapsible Then Return
            If _headerCommandsHost IsNot Nothing AndAlso _headerCommandsHost.IsMouseOver Then Return
            ToggleByUser()
            e.Handled = True
        End Sub

        Private Sub OnHeaderKeyDown(sender As Object, e As KeyEventArgs)
            If _model Is Nothing OrElse Not _model.Collapsible Then Return
            If e.Key = Key.Space OrElse e.Key = Key.Enter Then
                ToggleByUser()
                e.Handled = True
            End If
        End Sub

        ''' <summary>Flips the group the way the user (mouse, keyboard or automation) asked. A collapse leaves the
        ''' keyboard focus on the header, never inside the rows that just left the tree (WINDOWS-UI 3.2).</summary>
        Friend Sub ToggleByUser()
            If _model Is Nothing OrElse Not _model.Collapsible Then Return
            SetOpenByUser(Not _model.IsOpen)
        End Sub

        Friend Sub SetOpenByUser(open As Boolean)
            If _model Is Nothing OrElse Not _model.Collapsible Then Return
            _model.IsOpen = open
            If Not open AndAlso _headerBand IsNot Nothing AndAlso _headerBand.Focusable Then _headerBand.Focus()
        End Sub

        Private Sub SyncCommandHosts()
            If _model Is Nothing Then Return
            If _groupStrip IsNot Nothing Then
                _groupStrip.HostOverride = _model.Scope.Host
                _groupStrip.CommandContext = _model.Scope.CommandContext
            End If
            If _headerCommandsHost IsNot Nothing Then
                If _model.HeaderCommands.Count > 0 Then
                    _headerCommandsHost.Content = New RowCommandStrip(_model.HeaderCommands, _model.Scope.CommandContext, _model.Scope.Host.Parts, glyphOnly:=True)
                Else
                    _headerCommandsHost.Content = Nothing
                End If
            End If
            If _commandsHost IsNot Nothing Then
                If _model.Commands.Count > 0 Then
                    _commandsHost.Content = New RowCommandStrip(_model.Commands, _model.Scope.CommandContext, _model.Scope.Host.Parts, glyphOnly:=False)
                Else
                    _commandsHost.Content = Nothing
                End If
            End If
        End Sub

        Friend Sub UpdateMarkerAngle()
            Dim open As Boolean = _model Is Nothing OrElse _model.IsOpen
            Dim angle As Double
            If open Then
                angle = 0.0
            ElseIf FlowDirection = FlowDirection.RightToLeft Then
                angle = 90.0
            Else
                angle = -90.0
            End If
            SetValue(MarkerAnglePropertyKey, angle)
            ' Turned here, not by a template binding on a RotateTransform: a Freezable in a template has no
            ' governing element when the template first loads, and WPF reports a binding error.
            If _marker IsNot Nothing Then _marker.RenderTransform = New System.Windows.Media.RotateTransform(angle)
        End Sub

        Private Sub NotifyExpandCollapseChanged()
            If _model Is Nothing OrElse Not _model.Collapsible Then Return
            Dim isOpen As Boolean = _model.IsOpen
            If _lastNotifiedOpen.HasValue AndAlso _lastNotifiedOpen.Value = isOpen Then Return
            Dim oldState As ExpandCollapseState = If(_lastNotifiedOpen.GetValueOrDefault(Not isOpen), ExpandCollapseState.Expanded, ExpandCollapseState.Collapsed)
            Dim newState As ExpandCollapseState = If(isOpen, ExpandCollapseState.Expanded, ExpandCollapseState.Collapsed)
            _lastNotifiedOpen = isOpen
            If _headerBand IsNot Nothing Then
                Dim headerPeer As AutomationPeer = UIElementAutomationPeer.FromElement(_headerBand)
                If headerPeer IsNot Nothing Then
                    headerPeer.RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, oldState, newState)
                End If
            End If
            Dim blockPeer As AutomationPeer = UIElementAutomationPeer.FromElement(Me)
            If blockPeer IsNot Nothing Then
                blockPeer.RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, oldState, newState)
            End If
        End Sub

    End Class

    Friend NotInheritable Class GroupBlockAutomationPeer
        Inherits FrameworkElementAutomationPeer
        Implements IExpandCollapseProvider

        Public Sub New(owner As GroupBlock)
            MyBase.New(owner)
        End Sub

        Protected Overrides Function GetAutomationControlTypeCore() As AutomationControlType
            Return AutomationControlType.Group
        End Function

        Private Function IsGroupVisible() As Boolean
            Dim block As GroupBlock = DirectCast(Owner, GroupBlock)
            If block.Visibility <> Visibility.Visible Then Return False
            If block.Model IsNot Nothing AndAlso Not block.Model.IsShown Then Return False
            Return True
        End Function

        Protected Overrides Function IsControlElementCore() As Boolean
            If Not IsGroupVisible() Then Return False
            Return MyBase.IsControlElementCore()
        End Function

        Protected Overrides Function IsContentElementCore() As Boolean
            If Not IsGroupVisible() Then Return False
            Return MyBase.IsContentElementCore()
        End Function

        Protected Overrides Function GetChildrenCore() As List(Of AutomationPeer)
            If Not IsGroupVisible() Then Return New List(Of AutomationPeer)()
            Return MyBase.GetChildrenCore()
        End Function

        Protected Overrides Function GetAutomationIdCore() As String
            Dim block As GroupBlock = DirectCast(Owner, GroupBlock)
            If block.Model IsNot Nothing AndAlso Not String.IsNullOrEmpty(block.Model.Id) Then
                Return "group:" & block.Model.Id
            End If
            Return MyBase.GetAutomationIdCore()
        End Function

        Protected Overrides Function GetNameCore() As String
            Dim block As GroupBlock = DirectCast(Owner, GroupBlock)
            Return If(block.Model IsNot Nothing, block.Model.Caption, MyBase.GetNameCore())
        End Function

        Public Overrides Function GetPattern(patternInterface As PatternInterface) As Object
            If patternInterface = PatternInterface.ExpandCollapse Then Return Me
            Return MyBase.GetPattern(patternInterface)
        End Function

        Public ReadOnly Property ExpandCollapseState As ExpandCollapseState Implements IExpandCollapseProvider.ExpandCollapseState
            Get
                Dim block As GroupBlock = DirectCast(Owner, GroupBlock)
                If block.Model Is Nothing Then Return ExpandCollapseState.LeafNode
                If Not block.Model.Collapsible Then Return ExpandCollapseState.LeafNode
                Return If(block.Model.IsOpen, ExpandCollapseState.Expanded, ExpandCollapseState.Collapsed)
            End Get
        End Property

        Public Sub Collapse() Implements IExpandCollapseProvider.Collapse
            Dim block As GroupBlock = DirectCast(Owner, GroupBlock)
            block.SetOpenByUser(False)
        End Sub

        Public Sub Expand() Implements IExpandCollapseProvider.Expand
            Dim block As GroupBlock = DirectCast(Owner, GroupBlock)
            If block.Model IsNot Nothing AndAlso block.Model.Collapsible Then
                block.Model.IsOpen = True
            End If
        End Sub

    End Class

    Friend NotInheritable Class GroupHeaderBand
        Inherits Border

        Protected Overrides Function OnCreateAutomationPeer() As AutomationPeer
            Return New GroupHeaderAutomationPeer(Me)
        End Function

    End Class

    Friend NotInheritable Class GroupHeaderAutomationPeer
        Inherits FrameworkElementAutomationPeer
        Implements IExpandCollapseProvider

        Public Sub New(owner As GroupHeaderBand)
            MyBase.New(owner)
        End Sub

        Private Function ResolveModel() As GroupModel
            Dim fe As FrameworkElement = DirectCast(Owner, FrameworkElement)
            Dim model As GroupModel = TryCast(fe.DataContext, GroupModel)
            If model IsNot Nothing Then Return model
            Dim block As GroupBlock = TryCast(fe.TemplatedParent, GroupBlock)
            Return If(block IsNot Nothing, block.Model, Nothing)
        End Function

        Protected Overrides Function GetClassNameCore() As String
            Return NameOf(GroupHeaderBand)
        End Function

        Protected Overrides Function IsControlElementCore() As Boolean
            Dim m As GroupModel = ResolveModel()
            Return m IsNot Nothing AndAlso m.Collapsible
        End Function

        Protected Overrides Function IsContentElementCore() As Boolean
            Dim m As GroupModel = ResolveModel()
            Return m IsNot Nothing AndAlso m.Collapsible
        End Function

        Protected Overrides Function GetAutomationControlTypeCore() As AutomationControlType
            Dim m As GroupModel = ResolveModel()
            Return If(m IsNot Nothing AndAlso m.Collapsible, AutomationControlType.Button, AutomationControlType.Header)
        End Function

        Protected Overrides Function GetAutomationIdCore() As String
            Dim m As GroupModel = ResolveModel()
            If m IsNot Nothing AndAlso Not String.IsNullOrEmpty(m.Id) Then Return m.Id
            Return MyBase.GetAutomationIdCore()
        End Function

        Protected Overrides Function GetNameCore() As String
            Dim m As GroupModel = ResolveModel()
            If m IsNot Nothing AndAlso Not String.IsNullOrEmpty(m.Caption) Then Return m.Caption
            Return MyBase.GetNameCore()
        End Function

        Protected Overrides Function GetHelpTextCore() As String
            Dim m As GroupModel = ResolveModel()
            If m IsNot Nothing AndAlso Not m.IsOpen AndAlso Not String.IsNullOrEmpty(m.SummaryText) Then Return m.SummaryText
            Return MyBase.GetHelpTextCore()
        End Function

        Public Overrides Function GetPattern(patternInterface As PatternInterface) As Object
            Dim m As GroupModel = ResolveModel()
            If patternInterface = PatternInterface.ExpandCollapse AndAlso m IsNot Nothing AndAlso m.Collapsible Then Return Me
            Return MyBase.GetPattern(patternInterface)
        End Function

        Public ReadOnly Property ExpandCollapseState As ExpandCollapseState Implements IExpandCollapseProvider.ExpandCollapseState
            Get
                Dim m As GroupModel = ResolveModel()
                If m Is Nothing OrElse Not m.Collapsible Then Return ExpandCollapseState.LeafNode
                Return If(m.IsOpen, ExpandCollapseState.Expanded, ExpandCollapseState.Collapsed)
            End Get
        End Property

        Public Sub Expand() Implements IExpandCollapseProvider.Expand
            Dim m As GroupModel = ResolveModel()
            If m IsNot Nothing AndAlso m.Collapsible Then m.IsOpen = True
        End Sub

        Public Sub Collapse() Implements IExpandCollapseProvider.Collapse
            Dim m As GroupModel = ResolveModel()
            Dim block As GroupBlock = TryCast(DirectCast(Owner, FrameworkElement).TemplatedParent, GroupBlock)
            If block IsNot Nothing Then
                block.SetOpenByUser(False)
            ElseIf m IsNot Nothing AndAlso m.Collapsible Then
                m.IsOpen = False
            End If
        End Sub

    End Class

    ''' <summary>ItemsControl for a group's setting rows whose automation peer omits hidden rows. The row peers'
    ''' child caches are reset by GroupBlock after a container flips from Collapsed to Visible.</summary>
    Friend NotInheritable Class RowsItemsControl
        Inherits ItemsControl

        Protected Overrides Function OnCreateAutomationPeer() As AutomationPeer
            Return New RowsItemsControlAutomationPeer(Me)
        End Function

    End Class

    Friend NotInheritable Class RowsItemsControlAutomationPeer
        Inherits ItemsControlAutomationPeer

        Public Sub New(owner As ItemsControl)
            MyBase.New(owner)
        End Sub

        Protected Overrides Function CreateItemAutomationPeer(item As Object) As ItemAutomationPeer
            Return New RowItemAutomationPeer(item, Me)
        End Function

        ' Never call ResetChildrenCache from here: it raises events that walk the tree back into this peer, and
        ' with a listening automation client that ends the process ("Recursive call to Automation Peer API").
        Protected Overrides Function GetChildrenCore() As List(Of AutomationPeer)
            Dim children As List(Of AutomationPeer) = MyBase.GetChildrenCore()
            If children Is Nothing Then Return Nothing
            Dim shown As New List(Of AutomationPeer)(children.Count)
            For Each peer As AutomationPeer In children
                Dim row As RowModel = TryCast(TryCast(peer, ItemAutomationPeer)?.Item, RowModel)
                If row IsNot Nothing AndAlso Not row.IsShown Then Continue For
                shown.Add(peer)
            Next
            Return shown
        End Function

    End Class

    Friend NotInheritable Class RowItemAutomationPeer
        Inherits ItemAutomationPeer

        Public Sub New(item As Object, itemsControlAutomationPeer As ItemsControlAutomationPeer)
            MyBase.New(item, itemsControlAutomationPeer)
        End Sub

        Protected Overrides Function GetAutomationControlTypeCore() As AutomationControlType
            Return AutomationControlType.DataItem
        End Function

        Protected Overrides Function GetClassNameCore() As String
            Return "ContentPresenter"
        End Function

        Protected Overrides Function GetNameCore() As String
            Dim row As RowModel = TryCast(Item, RowModel)
            If row IsNot Nothing Then Return row.AccessibleName
            Return MyBase.GetNameCore()
        End Function

        Protected Overrides Function GetChildrenCore() As List(Of AutomationPeer)
            Dim ic As ItemsControl = TryCast(ItemsControlAutomationPeer?.Owner, ItemsControl)
            If ic Is Nothing Then Return Nothing
            Dim container As DependencyObject = ic.ItemContainerGenerator.ContainerFromItem(Item)
            If container Is Nothing Then Return Nothing
            Dim ui As UIElement = TryCast(container, UIElement)
            If ui IsNot Nothing AndAlso ui.Visibility <> Visibility.Visible Then Return Nothing
            Dim result As New List(Of AutomationPeer)()
            CollectChildPeers(container, result)
            Return result
        End Function

        Private Shared Sub CollectChildPeers(parent As DependencyObject, result As List(Of AutomationPeer))
            Dim count As Integer = VisualTreeHelper.GetChildrenCount(parent)
            For i As Integer = 0 To count - 1
                Dim child As DependencyObject = VisualTreeHelper.GetChild(parent, i)
                Dim ui As UIElement = TryCast(child, UIElement)
                If ui IsNot Nothing Then
                    If ui.Visibility <> Visibility.Visible Then Continue For
                    Dim peer As AutomationPeer = UIElementAutomationPeer.CreatePeerForElement(ui)
                    If peer IsNot Nothing Then
                        result.Add(peer)
                        Continue For
                    End If
                End If
                CollectChildPeers(child, result)
            Next
        End Sub

    End Class

    ''' <summary>ItemsControl for a stack of setting groups whose automation peer omits hidden groups.</summary>
    Friend NotInheritable Class GroupsItemsControl
        Inherits ItemsControl

        Protected Overrides Function OnCreateAutomationPeer() As AutomationPeer
            Return New GroupsItemsControlAutomationPeer(Me)
        End Function

    End Class

    Friend NotInheritable Class GroupsItemsControlAutomationPeer
        Inherits ItemsControlAutomationPeer

        Public Sub New(owner As ItemsControl)
            MyBase.New(owner)
        End Sub

        Protected Overrides Function CreateItemAutomationPeer(item As Object) As ItemAutomationPeer
            Return New GroupItemAutomationPeer(item, Me)
        End Function

        ' Never call ResetChildrenCache from here: KitRows resets it asynchronously after IsShown flips.
        Protected Overrides Function GetChildrenCore() As List(Of AutomationPeer)
            Dim children As List(Of AutomationPeer) = MyBase.GetChildrenCore()
            If children Is Nothing Then Return Nothing
            Dim shown As New List(Of AutomationPeer)(children.Count)
            For Each peer As AutomationPeer In children
                Dim group As GroupModel = TryCast(TryCast(peer, ItemAutomationPeer)?.Item, GroupModel)
                If group IsNot Nothing AndAlso Not group.IsShown Then Continue For
                shown.Add(peer)
            Next
            Return shown
        End Function

    End Class

    Friend NotInheritable Class GroupItemAutomationPeer
        Inherits ItemAutomationPeer

        Public Sub New(item As Object, itemsControlAutomationPeer As ItemsControlAutomationPeer)
            MyBase.New(item, itemsControlAutomationPeer)
        End Sub

        Protected Overrides Function GetAutomationControlTypeCore() As AutomationControlType
            Return AutomationControlType.DataItem
        End Function

        Protected Overrides Function GetClassNameCore() As String
            Return "ItemsControlItem"
        End Function

        Protected Overrides Function GetNameCore() As String
            Dim group As GroupModel = TryCast(Item, GroupModel)
            If group IsNot Nothing Then Return group.Caption
            Return MyBase.GetNameCore()
        End Function

        Protected Overrides Function GetChildrenCore() As List(Of AutomationPeer)
            Dim group As GroupModel = TryCast(Item, GroupModel)
            If group IsNot Nothing AndAlso Not group.IsShown Then Return New List(Of AutomationPeer)()
            Dim ic As ItemsControl = TryCast(ItemsControlAutomationPeer?.Owner, ItemsControl)
            If ic Is Nothing Then Return Nothing
            Dim container As DependencyObject = ic.ItemContainerGenerator.ContainerFromItem(Item)
            If container Is Nothing Then Return Nothing
            Dim ui As UIElement = TryCast(container, UIElement)
            If ui IsNot Nothing AndAlso ui.Visibility <> Visibility.Visible Then Return New List(Of AutomationPeer)()
            Return MyBase.GetChildrenCore()
        End Function

    End Class

End Namespace
