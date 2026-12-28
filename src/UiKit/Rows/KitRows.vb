Imports System.Collections.ObjectModel
Imports System.Windows
Imports System.Windows.Automation.Peers
Imports System.Windows.Controls
Imports System.Windows.Threading
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows

Namespace Controls

    Public Class KitRows
        Inherits Control

        Private ReadOnly _groupsInput As SettingGroup()
        Private ReadOnly _session As IPageSession
        Private ReadOnly _host As IKitHost
        Private _scope As RowScope
        Private _stack As GroupStack
        Private _frameDraft As DraftValues
        Private _built As Boolean
        Private _groupsControl As ItemsControl
        Private _groupsPeerResetQueued As Boolean

        Shared Sub New()
            DefaultStyleKeyProperty.OverrideMetadata(GetType(KitRows),
                                                     New FrameworkPropertyMetadata(GetType(KitRows)))
        End Sub

        Public Sub New(groups As SettingGroup(), session As IPageSession)
            Me.New(groups, session, Shell.KitApp.Host)
        End Sub

        Friend Sub New(groups As SettingGroup(), session As IPageSession, host As IKitHost)
            If host Is Nothing Then
                Throw New InvalidOperationException("KitApp.Ensure must be called before constructing KitRows.")
            End If
            _groupsInput = If(groups, Array.Empty(Of SettingGroup)())
            _session = session
            _host = host
            AddHandler SizeChanged, AddressOf OnRowsSizeChanged
        End Sub

        Private Shared ReadOnly GroupsPropertyKey As DependencyPropertyKey =
            DependencyProperty.RegisterReadOnly(NameOf(Groups), GetType(ObservableCollection(Of GroupModel)), GetType(KitRows),
                                                New FrameworkPropertyMetadata(Nothing))
        Friend Shared ReadOnly GroupsProperty As DependencyProperty = GroupsPropertyKey.DependencyProperty

        Friend ReadOnly Property Groups As ObservableCollection(Of GroupModel)
            Get
                EnsureBuilt()
                Return DirectCast(GetValue(GroupsProperty), ObservableCollection(Of GroupModel))
            End Get
        End Property

        Friend Shared ReadOnly GroupColumnsProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(GroupColumns), GetType(Boolean), GetType(KitRows),
                                        New FrameworkPropertyMetadata(False))

        ''' <summary>True = whole groups flow into two columns where there is room (a wide editor dialog).</summary>
        Friend Property GroupColumns As Boolean
            Get
                Return CBool(GetValue(GroupColumnsProperty))
            End Get
            Set(value As Boolean)
                SetValue(GroupColumnsProperty, value)
            End Set
        End Property

        Friend Property FrameDraft As DraftValues
            Get
                Return _frameDraft
            End Get
            Set(value As DraftValues)
                _frameDraft = value
                If _built Then
                    Rebuild()
                End If
            End Set
        End Property

        Friend ReadOnly Property Stack As GroupStack
            Get
                EnsureBuilt()
                Return _stack
            End Get
        End Property

        Public Overrides Sub OnApplyTemplate()
            EnsureBuilt()
            MyBase.OnApplyTemplate()
            _groupsControl = TryCast(GetTemplateChild("PART_Groups"), ItemsControl)
        End Sub

        Friend Function ValidateAll() As Boolean
            EnsureBuilt()
            Dim firstRefused As RowModel = _stack.ValidateAll()
            If firstRefused Is Nothing Then Return True
            Reveal(firstRefused.Id)
            Return False
        End Function

        Friend Function Reveal(rowOrGroupId As String) As Boolean
            EnsureBuilt()
            If String.IsNullOrEmpty(rowOrGroupId) Then Return False
            Dim group As GroupModel = _stack.FindGroup(rowOrGroupId)
            Dim row As RowModel = Nothing
            If group Is Nothing Then
                row = _stack.FindRow(rowOrGroupId)
                If row Is Nothing OrElse Not row.IsShown Then Return False
                group = _stack.Groups.FirstOrDefault(Function(g) g.Rows.Contains(row))
            End If
            If group Is Nothing OrElse Not group.IsShown Then Return False
            group.OpenForVisit()
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded,
                New Action(Sub()
                               UpdateLayout()
                               If row IsNot Nothing Then
                                   Dim sr As SettingRow = SettingsPageBody.FindSettingRow(Me, row.Id)
                                   If sr IsNot Nothing Then
                                       sr.BringIntoView()
                                       Dim el As UIElement = SettingsPageBody.FindFirstFocusableEditor(sr)
                                       If el IsNot Nothing Then el.Focus()
                                   End If
                               End If
                           End Sub))
            Return True
        End Function

        ''' <summary>Re-reads the current setting values while keeping the existing row controls in place.</summary>
        ''' <remarks>Call on the dispatcher that owns this control.</remarks>
        Public Sub RefreshInPlace()
            EnsureBuilt()
            _stack.Refresh()
        End Sub

        Friend Sub Close()
            If _stack IsNot Nothing Then
                RemoveHandler _stack.GroupVisibilityChanged, AddressOf OnGroupVisibilityChanged
                _stack.Close()
            End If
        End Sub

        Private Sub EnsureBuilt()
            If _built Then Return
            Rebuild()
        End Sub

        Private Sub Rebuild()
            If _stack IsNot Nothing Then
                RemoveHandler _stack.GroupVisibilityChanged, AddressOf OnGroupVisibilityChanged
                _stack.Close()
            End If
            _scope = New RowScope(_host, _session, "") With {
                .Reevaluate = Sub() If _stack IsNot Nothing Then _stack.Reevaluate(),
                .Reveal = Sub(id) Reveal(id),
                .CommandContext = Function() New CommandContext(Nothing, Nothing, _session)
            }
            If _frameDraft IsNot Nothing Then
                _scope.Drafts = New DraftSession(_frameDraft, _scope)
                _scope.ShowPendingLine = False
            End If
            _stack = New GroupStack(_groupsInput, _scope, Nothing)
            AddHandler _stack.GroupVisibilityChanged, AddressOf OnGroupVisibilityChanged
            _stack.Refresh()
            SetValue(GroupsPropertyKey, _stack.Groups)
            _built = True
        End Sub

        Private Sub OnGroupVisibilityChanged(sender As Object, e As EventArgs)
            If _groupsControl Is Nothing OrElse _groupsPeerResetQueued Then Return
            _groupsPeerResetQueued = True
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, New Action(AddressOf ResetGroupsAutomationPeer))
        End Sub

        Private Sub ResetGroupsAutomationPeer()
            _groupsPeerResetQueued = False
            If _groupsControl Is Nothing Then Return
            Dim peer As AutomationPeer = UIElementAutomationPeer.FromElement(_groupsControl)
            If peer Is Nothing Then Return
            peer.ResetChildrenCache()
            Dim children As List(Of AutomationPeer) = peer.GetChildren()
            If children IsNot Nothing Then
                For Each child As AutomationPeer In children
                    child.ResetChildrenCache()
                Next
            End If
        End Sub

        Private Sub OnRowsSizeChanged(sender As Object, e As SizeChangedEventArgs)
            If e.NewSize.Width > 0.0 Then
                ' A row of a two-column dialog gets half the width, so its caption share is halved with it.
                Dim columns As Double = If(GroupColumns AndAlso e.NewSize.Width >= _host.Metrics().DialogMedium, 2.0, 1.0)
                SettingRow.SetCaptionLimit(Me, e.NewSize.Width * 0.4 / columns)
            End If
        End Sub

    End Class

End Namespace
