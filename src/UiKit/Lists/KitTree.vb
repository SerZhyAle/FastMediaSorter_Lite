Imports System.Collections.ObjectModel
Imports System.ComponentModel
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Input
Imports System.Windows.Media
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell

Namespace Controls

    ''' <summary>Virtualized data tree built over a flat ListBox (never WPF TreeView; avoids RTL mirroring faults).</summary>
    Public NotInheritable Class KitTree
        Inherits Control

        Friend NotInheritable Class TreeFlatNode
            Implements INotifyPropertyChanged

            Friend ReadOnly Spec As TreeNodeSpec
            Friend ReadOnly ParentId As String
            Friend ReadOnly Level As Integer
            Private _isExpanded As Boolean
            Private _isLoading As Boolean
            Private _childrenLoaded As Boolean
            Private _children As TreeFlatNode()

            Friend Sub New(spec As TreeNodeSpec, parentId As String, level As Integer)
                Me.Spec = spec
                Me.ParentId = parentId
                Me.Level = level
            End Sub

            Public ReadOnly Property Id As String
                Get
                    Return Spec.Id
                End Get
            End Property

            Public ReadOnly Property Caption As String
                Get
                    Return Spec.Caption
                End Get
            End Property

            Public ReadOnly Property Glyph As String
                Get
                    Return Spec.Glyph
                End Get
            End Property

            Public ReadOnly Property IsHeading As Boolean
                Get
                    Return Spec.IsHeading
                End Get
            End Property

            Public ReadOnly Property HasChildren As Boolean
                Get
                    Return Spec.HasChildren AndAlso Not Spec.IsHeading
                End Get
            End Property

            Public Property IsExpanded As Boolean
                Get
                    Return _isExpanded
                End Get
                Set(value As Boolean)
                    If _isExpanded = value Then Return
                    _isExpanded = value
                    RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(NameOf(IsExpanded)))
                End Set
            End Property

            Public Property IsLoading As Boolean
                Get
                    Return _isLoading
                End Get
                Set(value As Boolean)
                    If _isLoading = value Then Return
                    _isLoading = value
                    RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(NameOf(IsLoading)))
                End Set
            End Property

            Friend Property ChildrenLoaded As Boolean
                Get
                    Return _childrenLoaded
                End Get
                Set(value As Boolean)
                    _childrenLoaded = value
                End Set
            End Property

            Friend Property LoadedChildren As TreeFlatNode()
                Get
                    Return _children
                End Get
                Set(value As TreeFlatNode())
                    _children = value
                End Set
            End Property

            Public Overrides Function ToString() As String
                Return If(Not String.IsNullOrWhiteSpace(Caption), Caption, If(Id, ""))
            End Function

            Public Event PropertyChanged As PropertyChangedEventHandler Implements INotifyPropertyChanged.PropertyChanged
        End Class

        Private ReadOnly _spec As TreeSpec
        Private ReadOnly _session As IPageSession
        Private ReadOnly _host As IKitHost
        Private ReadOnly _runner As CommandRunner
        Private ReadOnly _visible As New ObservableCollection(Of TreeFlatNode)()
        Private ReadOnly _byId As New Dictionary(Of String, TreeFlatNode)(StringComparer.Ordinal)
        Private _roots As TreeFlatNode() = Array.Empty(Of TreeFlatNode)()
        Private _listBox As ListBox
        Private _selectedId As String
        Private _subscription As IDisposable
        Private _syncing As Boolean
        Private _reloadVersion As Integer
        Private _pressedSelectedId As String    ' the left press began on the selected node

        Shared Sub New()
            DefaultStyleKeyProperty.OverrideMetadata(GetType(KitTree), New FrameworkPropertyMetadata(GetType(KitTree)))
        End Sub

        Public Sub New(spec As TreeSpec, session As IPageSession)
            Me.New(spec, session, KitApp.Host)
        End Sub

        Friend Sub New(spec As TreeSpec, session As IPageSession, host As IKitHost)
            If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
            _spec = spec
            _session = session
            _host = host
            _runner = New CommandRunner(session, host)
            Focusable = False
            FlowDirection = If(If(host?.IsRightToLeft, False), FlowDirection.RightToLeft, FlowDirection.LeftToRight)
            AutomationProperties.SetAutomationId(Me, spec.Id)

            ReloadRoots()
            If spec.Subscribe IsNot Nothing Then
                _subscription = spec.Subscribe.Invoke(Sub() Dispatcher.BeginInvoke(New Action(AddressOf ReloadRoots)))
            End If
            AddHandler Unloaded, AddressOf OnTreeUnloaded
        End Sub

        Public Property SelectedId As String
            Get
                Return _selectedId
            End Get
            Set(value As String)
                If String.Equals(_selectedId, value, StringComparison.Ordinal) Then Return
                Dim node As TreeFlatNode = Nothing
                If value IsNot Nothing AndAlso _byId.TryGetValue(value, node) AndAlso node.IsHeading Then Return
                _selectedId = value
                SyncListBoxSelection()
                RaiseEvent SelectedChanged(Me, EventArgs.Empty)
            End Set
        End Property

        Public Event SelectedChanged As EventHandler

        ''' <summary>The person asked again for the node that is already selected, by a click or Enter: the selection
        ''' does not change, SelectedId names the node.</summary>
        Public Event SelectedActivated As EventHandler

        ''' <summary>The id of the node drawn under <paramref name="element"/>, an event's original source; Nothing
        ''' outside every node. A host that takes drops on the tree asks it.</summary>
        Public Function NodeIdOf(element As DependencyObject) As String
            Return NodeUnder(element)?.Id
        End Function

        Public Sub Reveal(id As String)
            Dim unused = RevealAsync(id)
        End Sub

        Friend Async Function RevealAsync(id As String) As Task(Of Boolean)
            If String.IsNullOrEmpty(id) Then Return False
            Dim existing As TreeFlatNode = Nothing
            If _byId.TryGetValue(id, existing) Then
                EnsureAncestorsExpanded(existing)
                SelectedId = id
                Return True
            End If

            ' Breadth-first expansion to locate descendant id
            Dim queue As New Queue(Of TreeFlatNode)(_roots)
            While queue.Count > 0
                Dim current = queue.Dequeue()
                If String.Equals(current.Id, id, StringComparison.Ordinal) Then
                    EnsureAncestorsExpanded(current)
                    SelectedId = id
                    Return True
                End If
                If current.HasChildren Then
                    Dim ok = Await ExpandNodeAsync(current)
                    If ok AndAlso current.LoadedChildren IsNot Nothing Then
                        For Each ch As TreeFlatNode In current.LoadedChildren
                            If String.Equals(ch.Id, id, StringComparison.Ordinal) Then
                                EnsureAncestorsExpanded(ch)
                                SelectedId = id
                                Return True
                            End If
                            queue.Enqueue(ch)
                        Next
                    End If
                End If
            End While
            Return False
        End Function

        Friend ReadOnly Property VisibleNodes As IReadOnlyList(Of TreeFlatNode)
            Get
                Return _visible
            End Get
        End Property

        Friend Async Function ExpandAsync(nodeId As String) As Task(Of Boolean)
            Dim node As TreeFlatNode = Nothing
            If Not _byId.TryGetValue(nodeId, node) Then Return False
            Return Await ExpandNodeAsync(node)
        End Function

        Friend Sub Collapse(nodeId As String)
            Dim node As TreeFlatNode = Nothing
            If Not _byId.TryGetValue(nodeId, node) Then Return
            If Not node.IsExpanded Then Return
            node.IsExpanded = False
            RebuildVisible()
        End Sub

        Friend Function FindRowElement(nodeId As String) As FrameworkElement
            If _listBox Is Nothing Then Return Nothing
            For i As Integer = 0 To _visible.Count - 1
                If String.Equals(_visible(i).Id, nodeId, StringComparison.Ordinal) Then
                    Return TryCast(_listBox.ItemContainerGenerator.ContainerFromIndex(i), FrameworkElement)
                End If
            Next
            Return Nothing
        End Function

        Public Overrides Sub OnApplyTemplate()
            MyBase.OnApplyTemplate()
            _listBox = TryCast(GetTemplateChild("PART_TreeList"), ListBox)
            If _listBox IsNot Nothing Then
                _listBox.ItemsSource = _visible
                _listBox.ItemTemplate = BuildRowTemplate()
                AddHandler _listBox.SelectionChanged, AddressOf OnListBoxSelectionChanged
                AddHandler _listBox.PreviewKeyDown, AddressOf OnListBoxPreviewKeyDown
                AddHandler _listBox.PreviewMouseRightButtonDown, AddressOf OnListBoxPreviewRightButtonDown
                AddHandler _listBox.PreviewMouseRightButtonUp, AddressOf OnListBoxPreviewRightButtonUp
                AddHandler _listBox.PreviewMouseLeftButtonDown, AddressOf OnListBoxPreviewLeftButtonDown
                AddHandler _listBox.PreviewMouseLeftButtonUp, AddressOf OnListBoxPreviewLeftButtonUp
                AddHandler _listBox.ContextMenuOpening, AddressOf OnListBoxContextMenuOpening
                SyncListBoxSelection()
            End If
        End Sub

        Private Sub ReloadRoots()
            _reloadVersion += 1
            Dim version As Integer = _reloadVersion
            Dim expandedIds As New HashSet(Of String)(StringComparer.Ordinal)
            Dim prevChildren As New Dictionary(Of String, TreeFlatNode())(StringComparer.Ordinal)
            Dim visited As New HashSet(Of String)(StringComparer.Ordinal)
            CollectExpandedSnapshot(_roots, expandedIds, prevChildren, visited)

            Dim rootSpecs = If(_spec.Roots?.Invoke(), Array.Empty(Of TreeNodeSpec)())
            _byId.Clear()
            Dim nextRoots As New List(Of TreeFlatNode)(rootSpecs.Length)
            Dim toRefresh As New List(Of TreeFlatNode)()
            For Each rs As TreeNodeSpec In rootSpecs
                If rs Is Nothing Then Continue For
                Dim node As New TreeFlatNode(rs, Nothing, 0)
                _byId(node.Id) = node
                nextRoots.Add(node)
            Next
            ' Attach provisional expanded subtrees only after all roots are registered so a stale child id
            ' cannot overwrite a root node in _byId.
            For Each node As TreeFlatNode In nextRoots
                If node.HasChildren AndAlso expandedIds.Contains(node.Id) Then
                    node.IsExpanded = True
                    Dim oldKids As TreeFlatNode() = Nothing
                    If prevChildren.TryGetValue(node.Id, oldKids) Then
                        AttachProvisionalChildren(node, oldKids, expandedIds, prevChildren)
                    End If
                    toRefresh.Add(node)
                End If
            Next
            _roots = nextRoots.ToArray()
            RebuildVisible()

            If toRefresh.Count > 0 AndAlso _spec.Children IsNot Nothing Then
                Dim unused = RefreshExpandedAsync(toRefresh, version)
            End If
        End Sub

        Private Shared Sub CollectExpandedSnapshot(nodes As TreeFlatNode(),
                                                   expandedIds As HashSet(Of String),
                                                   prevChildren As Dictionary(Of String, TreeFlatNode()),
                                                   visited As HashSet(Of String))
            If nodes Is Nothing Then Return
            For Each n As TreeFlatNode In nodes
                If n Is Nothing OrElse Not n.IsExpanded Then Continue For
                If Not visited.Add(n.Id) Then Continue For
                expandedIds.Add(n.Id)
                If n.ChildrenLoaded AndAlso n.LoadedChildren IsNot Nothing Then
                    prevChildren(n.Id) = n.LoadedChildren
                    CollectExpandedSnapshot(n.LoadedChildren, expandedIds, prevChildren, visited)
                End If
            Next
        End Sub

        Private Sub AttachProvisionalChildren(parent As TreeFlatNode,
                                              oldKids As TreeFlatNode(),
                                              expandedIds As HashSet(Of String),
                                              prevChildren As Dictionary(Of String, TreeFlatNode()))
            If oldKids Is Nothing Then Return
            Dim list As New List(Of TreeFlatNode)(oldKids.Length)
            For Each oldCh As TreeFlatNode In oldKids
                If oldCh Is Nothing OrElse oldCh.Spec Is Nothing Then Continue For
                If _byId.ContainsKey(oldCh.Id) Then Continue For
                Dim ch As New TreeFlatNode(oldCh.Spec, parent.Id, parent.Level + 1)
                _byId(ch.Id) = ch
                list.Add(ch)
                If ch.HasChildren AndAlso expandedIds.Contains(ch.Id) Then
                    ch.IsExpanded = True
                    Dim grandKids As TreeFlatNode() = Nothing
                    If prevChildren.TryGetValue(ch.Id, grandKids) Then
                        AttachProvisionalChildren(ch, grandKids, expandedIds, prevChildren)
                    End If
                End If
            Next
            parent.LoadedChildren = list.ToArray()
            parent.ChildrenLoaded = True
        End Sub

        Private Function IsCurrentNode(node As TreeFlatNode) As Boolean
            If node Is Nothing Then Return False
            Dim current As TreeFlatNode = Nothing
            Return _byId.TryGetValue(node.Id, current) AndAlso Object.ReferenceEquals(current, node)
        End Function

        Private Sub RemoveSubtreeFromIndex(nodes As TreeFlatNode(), Optional visited As HashSet(Of TreeFlatNode) = Nothing)
            If nodes Is Nothing OrElse nodes.Length = 0 Then Return
            If visited Is Nothing Then visited = New HashSet(Of TreeFlatNode)()
            For Each n As TreeFlatNode In nodes
                If n Is Nothing OrElse Not visited.Add(n) Then Continue For
                RemoveSubtreeFromIndex(n.LoadedChildren, visited)
                Dim current As TreeFlatNode = Nothing
                If _byId.TryGetValue(n.Id, current) AndAlso Object.ReferenceEquals(current, n) Then
                    _byId.Remove(n.Id)
                End If
            Next
        End Sub

        Private Async Function RefreshExpandedAsync(initialNodes As List(Of TreeFlatNode), version As Integer) As Task
            Dim queue As New Queue(Of TreeFlatNode)(initialNodes)
            Dim refreshedIds As New HashSet(Of String)(StringComparer.Ordinal)
            Dim cancel = If(_session IsNot Nothing, _session.Cancel, CancellationToken.None)
            While queue.Count > 0
                If version <> _reloadVersion OrElse cancel.IsCancellationRequested Then Return
                If Dispatcher.HasShutdownStarted OrElse Dispatcher.HasShutdownFinished Then Return
                Dim node = queue.Dequeue()
                If node Is Nothing OrElse Not node.HasChildren OrElse Not node.IsExpanded Then Continue While
                If Not refreshedIds.Add(node.Id) Then Continue While
                If Not IsCurrentNode(node) Then Continue While

                Dim loadedSpecs As TreeNodeSpec()
                Try
                    loadedSpecs = Await Task.Run(Function() _spec.Children.Invoke(node.Id, cancel), cancel)
                Catch ex As OperationCanceledException
                    If cancel.IsCancellationRequested Then Return
                    System.Diagnostics.Trace.TraceError("KitTree {0}/{1}: {2}", _spec.Id, node.Id, ex.GetType().Name)
                    Continue While
                Catch ex As Exception
                    System.Diagnostics.Trace.TraceError("KitTree {0}/{1}: {2}", _spec.Id, node.Id, ex.GetType().Name)
                    ' Keep the node expanded with its existing children on a transient refresh failure.
                    Continue While
                End Try

                If version <> _reloadVersion OrElse cancel.IsCancellationRequested Then Return
                If Dispatcher.HasShutdownStarted OrElse Dispatcher.HasShutdownFinished Then Return
                If Not IsCurrentNode(node) Then Continue While
                If Not node.IsExpanded Then
                    ' User collapsed this node while the refresh was in flight: keep it collapsed and drop stale cache.
                    RemoveSubtreeFromIndex(node.LoadedChildren)
                    node.LoadedChildren = Nothing
                    node.ChildrenLoaded = False
                    Continue While
                End If

                ' Read the live expanded state of this node's subtree so mid-refresh user collapses/expands win.
                Dim subExpanded As New HashSet(Of String)(StringComparer.Ordinal)
                Dim subPrevChildren As New Dictionary(Of String, TreeFlatNode())(StringComparer.Ordinal)
                Dim subVisited As New HashSet(Of String)(StringComparer.Ordinal)
                CollectExpandedSnapshot(node.LoadedChildren, subExpanded, subPrevChildren, subVisited)

                RemoveSubtreeFromIndex(node.LoadedChildren)

                Dim childList As New List(Of TreeFlatNode)()
                If loadedSpecs IsNot Nothing Then
                    For Each cs As TreeNodeSpec In loadedSpecs
                        If cs Is Nothing OrElse _byId.ContainsKey(cs.Id) Then Continue For
                        Dim ch As New TreeFlatNode(cs, node.Id, node.Level + 1)
                        _byId(ch.Id) = ch
                        childList.Add(ch)
                    Next
                End If
                For Each ch As TreeFlatNode In childList
                    If ch.HasChildren AndAlso subExpanded.Contains(ch.Id) Then
                        ch.IsExpanded = True
                        Dim oldGrandKids As TreeFlatNode() = Nothing
                        If subPrevChildren.TryGetValue(ch.Id, oldGrandKids) Then
                            AttachProvisionalChildren(ch, oldGrandKids, subExpanded, subPrevChildren)
                        End If
                        queue.Enqueue(ch)
                    End If
                Next
                node.LoadedChildren = childList.ToArray()
                node.ChildrenLoaded = True
                RebuildVisible()
            End While
        End Function

        Private Async Function ExpandNodeAsync(node As TreeFlatNode) As Task(Of Boolean)
            If node Is Nothing OrElse Not node.HasChildren Then Return False
            If node.IsExpanded Then Return True

            If Not node.ChildrenLoaded Then
                If _spec.Children Is Nothing Then Return False
                node.IsLoading = True
                Try
                    Dim cancel = If(_session IsNot Nothing, _session.Cancel, CancellationToken.None)
                    Dim loadedSpecs As TreeNodeSpec() = Await Task.Run(
                        Function() _spec.Children.Invoke(node.Id, cancel), cancel)
                    If Not IsCurrentNode(node) Then Return False
                    Dim childList As New List(Of TreeFlatNode)()
                    If loadedSpecs IsNot Nothing Then
                        For Each cs As TreeNodeSpec In loadedSpecs
                            If cs Is Nothing OrElse _byId.ContainsKey(cs.Id) Then Continue For
                            Dim ch As New TreeFlatNode(cs, node.Id, node.Level + 1)
                            _byId(ch.Id) = ch
                            childList.Add(ch)
                        Next
                    End If
                    node.LoadedChildren = childList.ToArray()
                    node.ChildrenLoaded = True
                Catch ex As Exception
                    System.Diagnostics.Trace.TraceError("KitTree {0}/{1}: {2}", _spec.Id, node.Id, ex.GetType().Name)
                    If IsCurrentNode(node) Then node.IsExpanded = False
                    Return False
                Finally
                    node.IsLoading = False
                End Try
            End If

            If Not IsCurrentNode(node) Then Return False
            node.IsExpanded = True
            RebuildVisible()
            Return True
        End Function

        Private Sub EnsureAncestorsExpanded(node As TreeFlatNode)
            Dim curParentId = node.ParentId
            While Not String.IsNullOrEmpty(curParentId)
                Dim parent As TreeFlatNode = Nothing
                If Not _byId.TryGetValue(curParentId, parent) Then Exit While
                parent.IsExpanded = True
                curParentId = parent.ParentId
            End While
            RebuildVisible()
        End Sub

        Private Sub RebuildVisible()
            If _syncing Then
                RebuildVisibleItems()
                Return
            End If
            _syncing = True
            Try
                RebuildVisibleItems()
            Finally
                _syncing = False
            End Try
            SyncListBoxSelection()
        End Sub

        Private Sub RebuildVisibleItems()
            _visible.Clear()
            For Each r As TreeFlatNode In _roots
                AppendVisible(r)
            Next
        End Sub

        Private Sub AppendVisible(node As TreeFlatNode)
            _visible.Add(node)
            If node.IsExpanded AndAlso node.LoadedChildren IsNot Nothing Then
                For Each ch As TreeFlatNode In node.LoadedChildren
                    AppendVisible(ch)
                Next
            End If
        End Sub

        Private Function BuildRowTemplate() As DataTemplate
            Dim m = If(_host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
            Dim factory As New FrameworkElementFactory(GetType(TreeNodeVisualHost))
            factory.SetBinding(TreeNodeVisualHost.NodeProperty, New Data.Binding())
            factory.SetBinding(TreeNodeVisualHost.OwnerTreeProperty,
                               New Data.Binding() With {
                                   .RelativeSource = New Data.RelativeSource(Data.RelativeSourceMode.FindAncestor, GetType(KitTree), 1)
                               })
            factory.SetValue(FrameworkElement.MinHeightProperty, m.RowHeight)
            Return New DataTemplate With {.VisualTree = factory}
        End Function

        Friend Sub OnExpanderClick(node As TreeFlatNode)
            If node Is Nothing OrElse Not node.HasChildren Then Return
            If node.IsExpanded Then
                Collapse(node.Id)
            Else
                Dim unused = ExpandNodeAsync(node)
            End If
        End Sub

        Friend Function MetricsNow() As KitMetrics
            Return If(_host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
        End Function

        Private Sub SyncListBoxSelection()
            If _listBox Is Nothing OrElse _syncing Then Return
            _syncing = True
            Try
                Dim target = _visible.FirstOrDefault(Function(n) Not n.IsHeading AndAlso String.Equals(n.Id, _selectedId, StringComparison.Ordinal))
                If Not Object.ReferenceEquals(_listBox.SelectedItem, target) Then
                    _listBox.SelectedItem = target
                End If
            Finally
                _syncing = False
            End Try
        End Sub

        Private Sub OnListBoxSelectionChanged(sender As Object, e As SelectionChangedEventArgs)
            If _syncing Then Return
            Dim chosen = TryCast(_listBox.SelectedItem, TreeFlatNode)
            If chosen IsNot Nothing AndAlso chosen.IsHeading Then
                SyncListBoxSelection()
                Return
            End If
            Dim nextId As String = chosen?.Id
            If Not String.Equals(_selectedId, nextId, StringComparison.Ordinal) Then
                _selectedId = nextId
                RaiseEvent SelectedChanged(Me, EventArgs.Empty)
            End If
        End Sub

        Private Async Sub OnListBoxPreviewKeyDown(sender As Object, e As KeyEventArgs)
            Dim chosen = TryCast(_listBox?.SelectedItem, TreeFlatNode)
            Dim k = If(e.Key = Key.System, e.SystemKey, e.Key)
            Dim isMenuKey As Boolean = k = Key.Apps OrElse (k = Key.F10 AndAlso Keyboard.Modifiers = ModifierKeys.Shift)
            If isMenuKey OrElse (k = Key.Return AndAlso Keyboard.Modifiers = ModifierKeys.None) Then
                Dim source = TryCast(e.OriginalSource, DependencyObject)
                ' Both keys act on the node that has the focus; Enter on the expander stays the expander's.
                If Not isMenuKey AndAlso IsOnButton(source) Then Return
                Dim node = If(NodeUnder(source), chosen)
                If node Is Nothing OrElse node.IsHeading Then Return
                e.Handled = True
                If isMenuKey Then
                    OpenNodeMenu(node)
                ElseIf String.Equals(node.Id, _selectedId, StringComparison.Ordinal) Then
                    RaiseEvent SelectedActivated(Me, EventArgs.Empty)
                Else
                    SelectedId = node.Id
                End If
                Return
            End If
            If chosen Is Nothing Then Return
            If k = Key.Right AndAlso chosen.HasChildren AndAlso Not chosen.IsExpanded Then
                e.Handled = True
                Await ExpandNodeAsync(chosen)
            ElseIf k = Key.Left Then
                If chosen.IsExpanded Then
                    e.Handled = True
                    Collapse(chosen.Id)
                ElseIf Not String.IsNullOrEmpty(chosen.ParentId) Then
                    e.Handled = True
                    SelectedId = chosen.ParentId
                End If
            End If
        End Sub

        Private Function NodeUnder(source As DependencyObject) As TreeFlatNode
            If _listBox Is Nothing OrElse Not TypeOf source Is Visual Then Return Nothing
            Dim item = TryCast(ItemsControl.ContainerFromElement(_listBox, source), ListBoxItem)
            Return TryCast(item?.DataContext, TreeFlatNode)
        End Function

        Private Shared Function IsOnButton(source As DependencyObject) As Boolean
            Dim current = source
            While TypeOf current Is Visual AndAlso Not TypeOf current Is ListBoxItem
                If TypeOf current Is Primitives.ButtonBase Then Return True
                current = VisualTreeHelper.GetParent(current)
            End While
            Return False
        End Function

        Private Sub OnListBoxPreviewRightButtonDown(sender As Object, e As MouseButtonEventArgs)
            ' A right click asks for the node's menu only: the item must not take the selection.
            If NodeUnder(TryCast(e.OriginalSource, DependencyObject)) IsNot Nothing Then e.Handled = True
        End Sub

        Private Sub OnListBoxPreviewRightButtonUp(sender As Object, e As MouseButtonEventArgs)
            Dim node = NodeUnder(TryCast(e.OriginalSource, DependencyObject))
            If node Is Nothing OrElse node.IsHeading Then Return
            e.Handled = True
            OpenNodeMenu(node)
        End Sub

        Private Sub OnListBoxPreviewLeftButtonDown(sender As Object, e As MouseButtonEventArgs)
            _pressedSelectedId = Nothing
            Dim source = TryCast(e.OriginalSource, DependencyObject)
            Dim node = NodeUnder(source)
            If node Is Nothing OrElse node.IsHeading OrElse e.ClickCount > 1 OrElse IsOnButton(source) Then Return
            If String.Equals(node.Id, _selectedId, StringComparison.Ordinal) Then _pressedSelectedId = node.Id
        End Sub

        Private Sub OnListBoxPreviewLeftButtonUp(sender As Object, e As MouseButtonEventArgs)
            Dim pressed = _pressedSelectedId
            _pressedSelectedId = Nothing
            If pressed Is Nothing OrElse Not String.Equals(pressed, _selectedId, StringComparison.Ordinal) Then Return
            Dim node = NodeUnder(TryCast(e.OriginalSource, DependencyObject))
            If node IsNot Nothing AndAlso String.Equals(node.Id, pressed, StringComparison.Ordinal) Then
                RaiseEvent SelectedActivated(Me, EventArgs.Empty)
            End If
        End Sub

        Private Sub OnListBoxContextMenuOpening(sender As Object, e As ContextMenuEventArgs)
            Dim source = TryCast(e.OriginalSource, DependencyObject)
            Dim node = If(source Is _listBox, TryCast(_listBox.SelectedItem, TreeFlatNode), NodeUnder(source))
            If node Is Nothing OrElse node.IsHeading Then Return
            e.Handled = True
            OpenNodeMenu(node)
        End Sub

        Private Sub OpenNodeMenu(node As TreeFlatNode)
            If _spec.Commands Is Nothing Then Return
            Dim cmds = _spec.Commands.Invoke(node.Id)
            If cmds Is Nothing OrElse cmds.Length = 0 Then Return
            Dim menu = KitMenus.Build(cmds, Nothing,
                                      Function() New CommandContext({node.Id}, {node.Spec}, _session),
                                      _runner, _host)
            menu.PlacementTarget = _listBox
            menu.IsOpen = True
            OpenedMenu = menu
        End Sub

        ''' <summary>The last node menu the tree opened; the tests read it and close it.</summary>
        Friend Property OpenedMenu As ContextMenu

        Private Sub OnTreeUnloaded(sender As Object, e As RoutedEventArgs)
            If _subscription IsNot Nothing Then
                _subscription.Dispose()
                _subscription = Nothing
            End If
        End Sub

        Friend NotInheritable Class TreeNodeVisualHost
            Inherits Grid

            Public Shared ReadOnly NodeProperty As DependencyProperty =
                DependencyProperty.Register(NameOf(Node), GetType(TreeFlatNode), GetType(TreeNodeVisualHost),
                                            New FrameworkPropertyMetadata(Nothing, AddressOf OnChanged))

            Public Shared ReadOnly OwnerTreeProperty As DependencyProperty =
                DependencyProperty.Register(NameOf(OwnerTree), GetType(KitTree), GetType(TreeNodeVisualHost),
                                            New FrameworkPropertyMetadata(Nothing, AddressOf OnChanged))

            Public Property Node As TreeFlatNode
                Get
                    Return TryCast(GetValue(NodeProperty), TreeFlatNode)
                End Get
                Set(value As TreeFlatNode)
                    SetValue(NodeProperty, value)
                End Set
            End Property

            Public Property OwnerTree As KitTree
                Get
                    Return TryCast(GetValue(OwnerTreeProperty), KitTree)
                End Get
                Set(value As KitTree)
                    SetValue(OwnerTreeProperty, value)
                End Set
            End Property

            Private Shared Sub OnChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
                Dim h = TryCast(d, TreeNodeVisualHost)
                h?.Rebuild()
            End Sub

            Private Sub Rebuild()
                Children.Clear()
                ColumnDefinitions.Clear()
                Dim n = Node
                Dim tree = OwnerTree
                If n Is Nothing OrElse tree Is Nothing Then Return

                Dim m = tree.MetricsNow()
                AutomationProperties.SetAutomationId(Me, n.Id)
                AutomationProperties.SetName(Me, If(n.Caption, n.Id))

                Dim rowDock As New DockPanel With {
                    .LastChildFill = True,
                    .Margin = New Thickness(m.RailInset + (n.Level * m.RailIndent), 0, m.RailInset, 0),
                    .VerticalAlignment = VerticalAlignment.Center
                }

                If n.HasChildren Then
                    Dim expSide As Double = Math.Max(m.Glyph, m.TargetMin)
                    Dim expBtn As New Button With {
                        .Name = "PART_Expander",
                        .Focusable = False,
                        .Width = expSide,
                        .Height = expSide,
                        .Background = Brushes.Transparent,
                        .BorderThickness = New Thickness(0),
                        .Padding = New Thickness(0),
                        .Margin = New Thickness(0, 0, m.ToolbarGap, 0),
                        .Content = New TextBlock With {
                            .Text = If(n.IsExpanded, ChrW(&H25BE), ChrW(&H25B8)),
                            .HorizontalAlignment = HorizontalAlignment.Center,
                            .VerticalAlignment = VerticalAlignment.Center
                        }
                    }
                    AutomationProperties.SetAutomationId(expBtn, "expander:" & n.Id)
                    AddHandler expBtn.Click, Sub(s, e)
                                                 e.Handled = True
                                                 tree.OnExpanderClick(n)
                                             End Sub
                    DockPanel.SetDock(expBtn, Dock.Left)
                    rowDock.Children.Add(expBtn)
                ElseIf Not n.IsHeading Then
                    Dim spacer As New Border With {.Width = m.Glyph + m.ToolbarGap}
                    DockPanel.SetDock(spacer, Dock.Left)
                    rowDock.Children.Add(spacer)
                End If

                If Not String.IsNullOrEmpty(n.Glyph) AndAlso Not n.IsHeading Then
                    Dim gl As New KitGlyph With {
                        .GlyphId = n.Glyph,
                        .Side = m.Glyph,
                        .VerticalAlignment = VerticalAlignment.Center,
                        .Margin = New Thickness(0, 0, m.Gap, 0)
                    }
                    Probe.ProbeHint.SetAllow(gl, Probe.ProbeAllow.Decorative)
                    DockPanel.SetDock(gl, Dock.Left)
                    rowDock.Children.Add(gl)
                End If

                Dim tb As New TextBlock With {
                    .Text = If(n.Caption, ""),
                    .VerticalAlignment = VerticalAlignment.Center,
                    .TextTrimming = TextTrimming.CharacterEllipsis,
                    .FontWeight = If(n.IsHeading, FontWeights.SemiBold, FontWeights.Normal)
                }
                If n.IsHeading Then
                    tb.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                End If
                rowDock.Children.Add(tb)
                Children.Add(rowDock)
            End Sub
        End Class

    End Class

End Namespace
