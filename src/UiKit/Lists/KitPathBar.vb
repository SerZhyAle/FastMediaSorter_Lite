Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports System.Windows.Input
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell

Namespace Controls

    ''' <summary>Breadcrumb path bar with start-edge overflow into a leading ".." menu and inline Alt+D editing.
    ''' Paths are always drawn LeftToRight in every language.</summary>
    Public NotInheritable Class KitPathBar
        Inherits Control

        Private ReadOnly _spec As PathBarSpec
        Private ReadOnly _host As IKitHost
        Private _crumbsPanel As StackPanel
        Private _editBox As TextBox
        Private _errorHost As ContentControl
        Private _errorLine As NoteLine
        Private _isEditing As Boolean
        Private _visibleCrumbs As PathCrumb() = Array.Empty(Of PathCrumb)()
        Private _collapsedCrumbs As PathCrumb() = Array.Empty(Of PathCrumb)()
        Private _overflowButton As Button

        Shared Sub New()
            DefaultStyleKeyProperty.OverrideMetadata(GetType(KitPathBar), New FrameworkPropertyMetadata(GetType(KitPathBar)))
        End Sub

        Public Sub New(spec As PathBarSpec)
            Me.New(spec, KitApp.Host)
        End Sub

        Friend Sub New(spec As PathBarSpec, host As IKitHost)
            If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
            _spec = spec
            _host = host
            Focusable = False
            FlowDirection = FlowDirection.LeftToRight
            AutomationProperties.SetAutomationId(Me, "path-bar")
            AddHandler SizeChanged, AddressOf OnPathBarSizeChanged
            AddHandler PreviewKeyDown, AddressOf OnPathBarPreviewKeyDown
        End Sub

        Public Sub Edit()
            If _editBox Is Nothing Then Return
            _isEditing = True
            _editBox.Text = If(_spec.EditText?.Invoke(), BuildFallbackEditText())
            _editBox.Visibility = Visibility.Visible
            If _crumbsPanel IsNot Nothing Then _crumbsPanel.Visibility = Visibility.Collapsed
            _editBox.Focus()
            _editBox.SelectAll()
        End Sub

        Friend ReadOnly Property IsEditing As Boolean
            Get
                Return _isEditing
            End Get
        End Property

        Friend ReadOnly Property HasOverflowMenu As Boolean
            Get
                Return _collapsedCrumbs.Length > 0 AndAlso _overflowButton IsNot Nothing
            End Get
        End Property

        Friend ReadOnly Property VisibleCrumbCount As Integer
            Get
                Return _visibleCrumbs.Length
            End Get
        End Property

        Friend ReadOnly Property CollapsedCrumbCount As Integer
            Get
                Return _collapsedCrumbs.Length
            End Get
        End Property

        Friend ReadOnly Property ErrorMessage As String
            Get
                Return If(_errorLine?.Text, "")
            End Get
        End Property

        Friend Async Function SubmitPathAsync(text As String) As Task(Of String)
            Dim problem As String = Nothing
            If _spec.Go IsNot Nothing Then
                Try
                    problem = Await _spec.Go.Invoke(If(text, ""))
                Catch ex As OperationCanceledException
                    Return Nothing
                Catch ex As Exception
                    ' A throwing navigation callback becomes the generic failure line, never an unobserved Async Sub exception.
                    problem = If(_host?.Strings?.CommandFailed, "Command failed.")
                End Try
            End If
            ShowError(problem)
            If String.IsNullOrEmpty(problem) Then
                CancelEdit()
                RebuildCrumbs()
            End If
            Return problem
        End Function

        Public Overrides Sub OnApplyTemplate()
            MyBase.OnApplyTemplate()
            _crumbsPanel = TryCast(GetTemplateChild("PART_Crumbs"), StackPanel)
            _editBox = TryCast(GetTemplateChild("PART_EditBox"), TextBox)
            _errorHost = TryCast(GetTemplateChild("PART_ErrorHost"), ContentControl)

            If _editBox IsNot Nothing Then
                AddHandler _editBox.PreviewKeyDown, AddressOf OnEditBoxPreviewKeyDown
            End If
            Dim freeHit = TryCast(GetTemplateChild("PART_FreeSpace"), Border)
            If freeHit IsNot Nothing Then
                AddHandler freeHit.MouseLeftButtonDown, Sub(s, e)
                                                            e.Handled = True
                                                            Edit()
                                                        End Sub
            End If
            RebuildCrumbs()
        End Sub

        Friend Sub Refresh()
            RebuildCrumbs()
        End Sub

        Private Sub CancelEdit()
            _isEditing = False
            If _editBox IsNot Nothing Then _editBox.Visibility = Visibility.Collapsed
            If _crumbsPanel IsNot Nothing Then _crumbsPanel.Visibility = Visibility.Visible
        End Sub

        Private Sub ShowError(message As String)
            If _errorHost Is Nothing Then Return
            If String.IsNullOrEmpty(message) Then
                If _errorLine IsNot Nothing Then _errorLine.Text = ""
                _errorHost.Visibility = Visibility.Collapsed
                Return
            End If
            If _errorLine Is Nothing AndAlso _host IsNot Nothing Then
                _errorLine = New NoteLine(_host) With {.Tone = Tone.Danger}
                _errorHost.Content = _errorLine
            End If
            If _errorLine IsNot Nothing Then
                _errorLine.Text = message
                _errorHost.Visibility = Visibility.Visible
            End If
        End Sub

        Private Sub OnPathBarSizeChanged(sender As Object, e As SizeChangedEventArgs)
            If Not _isEditing Then RebuildCrumbs()
        End Sub

        Private Sub OnPathBarPreviewKeyDown(sender As Object, e As KeyEventArgs)
            Dim k = If(e.Key = Key.System, e.SystemKey, e.Key)
            If k = Key.D AndAlso (Keyboard.Modifiers And ModifierKeys.Alt) <> 0 Then
                e.Handled = True
                Edit()
            End If
        End Sub

        Private Async Sub OnEditBoxPreviewKeyDown(sender As Object, e As KeyEventArgs)
            If e.Key = Key.Escape Then
                e.Handled = True
                ShowError(Nothing)
                CancelEdit()
            ElseIf e.Key = Key.Enter Then
                e.Handled = True
                Await SubmitPathAsync(_editBox.Text)
            End If
        End Sub

        Private Sub RebuildCrumbs()
            If _crumbsPanel Is Nothing Then Return
            _crumbsPanel.Children.Clear()
            _overflowButton = Nothing

            Dim allCrumbs = If(_spec.Crumbs?.Invoke(), Array.Empty(Of PathCrumb)())
            If allCrumbs.Length = 0 Then
                _visibleCrumbs = Array.Empty(Of PathCrumb)()
                _collapsedCrumbs = Array.Empty(Of PathCrumb)()
                Return
            End If

            Dim m = If(_host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
            Dim avail As Double = If(ActualWidth > 0, ActualWidth, If(Width > 0 AndAlso Not Double.IsNaN(Width), Width, 600.0))
            Dim overflowWidth As Double = 32.0 * Math.Max(0.5, m.Factor)

            Dim widths(allCrumbs.Length - 1) As Double
            For i As Integer = 0 To allCrumbs.Length - 1
                widths(i) = EstimateCrumbWidth(allCrumbs(i), m)
            Next

            Dim startIdx As Integer = 0
            Dim sum As Double = widths.Sum()
            If sum > avail AndAlso allCrumbs.Length > 1 Then
                Dim keptSum As Double = overflowWidth
                startIdx = allCrumbs.Length - 1
                keptSum += widths(startIdx)
                While startIdx > 0 AndAlso keptSum + widths(startIdx - 1) <= avail
                    startIdx -= 1
                    keptSum += widths(startIdx)
                End While
            End If

            _collapsedCrumbs = allCrumbs.Take(startIdx).ToArray()
            _visibleCrumbs = allCrumbs.Skip(startIdx).ToArray()

            If _collapsedCrumbs.Length > 0 Then
                _overflowButton = New Button With {
                    .Content = "..",
                    .MinHeight = m.ControlHeight,
                    .MinWidth = m.TargetMin,
                    .Padding = New Thickness(m.ToolbarPadX, 0, m.ToolbarPadX, 0)
                }
                _overflowButton.SetResourceReference(StyleProperty, "Kit.FlatCommand")
                AutomationProperties.SetAutomationId(_overflowButton, "path-overflow")
                AutomationProperties.SetName(_overflowButton, "..")
                Dim menu As New ContextMenu()
                menu.SetResourceReference(FrameworkElement.StyleProperty, "Kit.CommandMenu")
                For Each collapsed As PathCrumb In _collapsedCrumbs
                    Dim captured = collapsed
                    Dim mi As New MenuItem With {.Header = LiteralLabel(collapsed.Caption)}
                    mi.SetResourceReference(FrameworkElement.StyleProperty, "Kit.CommandMenuItem")
                    AutomationProperties.SetName(mi, If(collapsed.Caption, ""))
                    AddHandler mi.Click, Async Sub(s, e)
                                             e.Handled = True
                                             Await SubmitPathAsync(captured.Path)
                                         End Sub
                    menu.Items.Add(mi)
                Next
                _overflowButton.ContextMenu = menu
                AddHandler _overflowButton.Click, Sub(s, e)
                                                      menu.PlacementTarget = _overflowButton
                                                      menu.Placement = PlacementMode.Bottom
                                                      menu.IsOpen = True
                                                  End Sub
                _crumbsPanel.Children.Add(_overflowButton)
            End If

            For i As Integer = 0 To _visibleCrumbs.Length - 1
                Dim crumb = _visibleCrumbs(i)
                Dim captured = crumb
                Dim btn As New Button With {
                    .Content = LiteralLabel(crumb.Caption),
                    .MinHeight = m.ControlHeight,
                    .Padding = New Thickness(m.ToolbarPadX, 0, m.ToolbarPadX, 0)
                }
                btn.SetResourceReference(StyleProperty, "Kit.FlatCommand")
                AutomationProperties.SetName(btn, If(crumb.Caption, ""))
                AddHandler btn.Click, Async Sub(s, e)
                                          e.Handled = True
                                          Await SubmitPathAsync(captured.Path)
                                      End Sub
                _crumbsPanel.Children.Add(btn)

                If _spec.Siblings IsNot Nothing Then
                    Dim dropBtn As New Button With {
                        .Content = ChrW(&H25B8),
                        .MinWidth = m.TargetMin,
                        .MinHeight = m.ControlHeight,
                        .Padding = New Thickness(2, 0, 2, 0)
                    }
                    dropBtn.SetResourceReference(StyleProperty, "Kit.FlatCommand")
                    AddHandler dropBtn.Click,
                        Async Sub(s, e)
                            e.Handled = True
                            Dim sibs As PathCrumb() = Nothing
                            Try
                                sibs = Await _spec.Siblings.Invoke(captured.Path, CancellationToken.None)
                            Catch ex As OperationCanceledException
                                Return
                            Catch ex As Exception
                                ShowError(If(_host?.Strings?.CommandFailed, "Command failed."))
                                Return
                            End Try
                            If sibs Is Nothing OrElse sibs.Length = 0 Then Return
                            Dim sibMenu As New ContextMenu()
                            sibMenu.SetResourceReference(FrameworkElement.StyleProperty, "Kit.CommandMenu")
                            For Each sib As PathCrumb In sibs
                                Dim capSib = sib
                                Dim item As New MenuItem With {.Header = LiteralLabel(sib.Caption)}
                                item.SetResourceReference(FrameworkElement.StyleProperty, "Kit.CommandMenuItem")
                                AutomationProperties.SetName(item, If(sib.Caption, ""))
                                AddHandler item.Click, Async Sub(s2, e2)
                                                           Await SubmitPathAsync(capSib.Path)
                                                       End Sub
                                sibMenu.Items.Add(item)
                            Next
                            sibMenu.PlacementTarget = dropBtn
                            sibMenu.Placement = PlacementMode.Bottom
                            sibMenu.IsOpen = True
                        End Sub
                    _crumbsPanel.Children.Add(dropBtn)
                End If
            Next
        End Sub

        Private Shared Function LiteralLabel(text As String) As TextBlock
            Return New TextBlock With {.Text = If(text, "")}
        End Function

        Private Shared Function EstimateCrumbWidth(crumb As PathCrumb, m As KitMetrics) As Double
            Dim textLen As Integer = If(crumb?.Caption, "").Length
            Return (textLen * 7.5 + 22.0) * Math.Max(0.5, m.Factor)
        End Function

        Private Function BuildFallbackEditText() As String
            Dim all = If(_spec.Crumbs?.Invoke(), Array.Empty(Of PathCrumb)())
            Dim last = all.LastOrDefault()
            Return If(last?.Path, "")
        End Function

    End Class

End Namespace
