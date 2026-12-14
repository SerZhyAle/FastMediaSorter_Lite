Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell

Namespace Controls

    ''' <summary>The empty state of a list or a body: one sentence, one muted detail line, at most one command.</summary>
    Public NotInheritable Class KitEmptyState
        Inherits Control

        Public Shared ReadOnly StateProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(State), GetType(EmptyState), GetType(KitEmptyState),
                                        New FrameworkPropertyMetadata(Nothing, AddressOf OnStateChanged))

        Public Shared ReadOnly ContextProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(Context), GetType(Func(Of CommandContext)), GetType(KitEmptyState),
                                        New FrameworkPropertyMetadata(Nothing, AddressOf OnStateChanged))

        Private _runner As CommandRunner
        Private _hostOverride As IKitHost
        Private _contentHost As ContentControl

        Shared Sub New()
            DefaultStyleKeyProperty.OverrideMetadata(GetType(KitEmptyState),
                                                     New FrameworkPropertyMetadata(GetType(KitEmptyState)))
        End Sub

        Public Sub New()
            Focusable = False
            Visibility = Visibility.Collapsed
        End Sub

        Public Property State As EmptyState
            Get
                Return TryCast(GetValue(StateProperty), EmptyState)
            End Get
            Set(value As EmptyState)
                SetValue(StateProperty, value)
            End Set
        End Property

        Public Property Context As Func(Of CommandContext)
            Get
                Return TryCast(GetValue(ContextProperty), Func(Of CommandContext))
            End Get
            Set(value As Func(Of CommandContext))
                SetValue(ContextProperty, value)
            End Set
        End Property

        Friend Property HostOverride As IKitHost
            Get
                Return _hostOverride
            End Get
            Set(value As IKitHost)
                _hostOverride = value
                Rebuild()
            End Set
        End Property

        Friend Sub Attach(runner As CommandRunner)
            _runner = runner
            Rebuild()
        End Sub

        Public Overrides Sub OnApplyTemplate()
            MyBase.OnApplyTemplate()
            _contentHost = TryCast(GetTemplateChild("PART_EmptyContent"), ContentControl)
            Rebuild()
        End Sub

        Friend Function FindActionButton() As Button
            If _contentHost Is Nothing Then Return Nothing
            Return KitListBox.FindVisualChild(Of Button)(_contentHost)
        End Function

        Private Shared Sub OnStateChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim ctrl = TryCast(d, KitEmptyState)
            If ctrl IsNot Nothing Then ctrl.Rebuild()
        End Sub

        Private Sub Rebuild()
            Dim st = State
            If st Is Nothing Then
                Visibility = Visibility.Collapsed
                ClearValue(AutomationProperties.AutomationIdProperty)
                If _contentHost IsNot Nothing Then _contentHost.Content = Nothing
                Return
            End If

            Visibility = Visibility.Visible
            AutomationProperties.SetName(Me, If(st.Text, ""))
            If Not String.IsNullOrEmpty(st.AutomationId) Then
                AutomationProperties.SetAutomationId(Me, st.AutomationId)
            Else
                ClearValue(AutomationProperties.AutomationIdProperty)
            End If
            If _contentHost Is Nothing Then Return

            Dim host = If(_hostOverride, KitApp.Host)
            Dim m = If(host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
            Dim panel As New StackPanel With {
                .Orientation = Orientation.Vertical,
                .Margin = New Thickness(m.Gutter, m.Gap, m.Gutter, m.Gap),
                .HorizontalAlignment = HorizontalAlignment.Left
            }

            Dim titleRow As New StackPanel With {
                .Orientation = Orientation.Horizontal,
                .VerticalAlignment = VerticalAlignment.Center
            }
            If Not String.IsNullOrEmpty(st.Glyph) Then
                Dim g As New KitGlyph With {
                    .GlyphId = st.Glyph,
                    .Side = m.Glyph,
                    .VerticalAlignment = VerticalAlignment.Center,
                    .Margin = New Thickness(0, 0, m.Gap, 0)
                }
                g.SetResourceReference(KitGlyph.InkProperty, "Theme.TextMuted")
                Probe.ProbeHint.SetAllow(g, Probe.ProbeAllow.Decorative)
                titleRow.Children.Add(g)
            End If

            Dim titleTb As New TextBlock With {
                .TextWrapping = TextWrapping.Wrap,
                .VerticalAlignment = VerticalAlignment.Center
            }
            KitBidi.SetText(titleTb, If(st.Text, ""))
            titleTb.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
            titleRow.Children.Add(titleTb)
            panel.Children.Add(titleRow)

            If Not String.IsNullOrEmpty(st.Detail) Then
                Dim detailTb As New TextBlock With {
                    .TextWrapping = TextWrapping.Wrap,
                    .Margin = New Thickness(0, m.GroupGap, 0, 0)
                }
                KitBidi.SetText(detailTb, st.Detail)
                detailTb.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                panel.Children.Add(detailTb)
            End If

            If st.Command IsNot Nothing Then
                Dim ctxFactory As Func(Of CommandContext) = If(Context, Function() New CommandContext(Nothing, Nothing, Nothing))
                Dim runner = If(_runner, New CommandRunner(ctxFactory()?.Session, host))
                Dim btn As New KitCommandButton(st.Command, ctxFactory, runner, CommandLook.Framed) With {
                    .HorizontalAlignment = HorizontalAlignment.Left,
                    .Margin = New Thickness(0, m.Gap, 0, 0)
                }
                panel.Children.Add(btn)
            End If

            _contentHost.Content = panel
        End Sub

    End Class

End Namespace
