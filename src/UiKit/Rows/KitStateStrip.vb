Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Media
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows

Namespace Controls

    Public Class KitStateStrip
        Inherits Control

        Private _stripe As Border
        Private _repairHost As ContentControl
        Private _helpButton As Button
        Private _subscribedHost As IKitHost

        Shared Sub New()
            DefaultStyleKeyProperty.OverrideMetadata(GetType(KitStateStrip),
                                                     New FrameworkPropertyMetadata(GetType(KitStateStrip)))
        End Sub

        Public Sub New()
            AddHandler Loaded, AddressOf OnLoaded
            AddHandler Unloaded, AddressOf OnUnloaded
        End Sub

        Public Shared ReadOnly StateProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(State), GetType(Availability), GetType(KitStateStrip),
                                        New FrameworkPropertyMetadata(Nothing, AddressOf OnStateRelatedChanged))

        Public Shared ReadOnly CommandContextProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(CommandContext), GetType(Func(Of CommandContext)), GetType(KitStateStrip),
                                        New FrameworkPropertyMetadata(Nothing, AddressOf OnStateRelatedChanged))

        Public Shared ReadOnly OpenHelpProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(OpenHelp), GetType(Action), GetType(KitStateStrip),
                                        New FrameworkPropertyMetadata(Nothing, AddressOf OnStateRelatedChanged))

        Private Shared ReadOnly IsActivePropertyKey As DependencyPropertyKey =
            DependencyProperty.RegisterReadOnly(NameOf(IsActive), GetType(Boolean), GetType(KitStateStrip),
                                                New FrameworkPropertyMetadata(False))
        Public Shared ReadOnly IsActiveProperty As DependencyProperty = IsActivePropertyKey.DependencyProperty

        Private Shared ReadOnly PartStateValuePropertyKey As DependencyPropertyKey =
            DependencyProperty.RegisterReadOnly(NameOf(PartStateValue), GetType(PartState), GetType(KitStateStrip),
                                                New FrameworkPropertyMetadata(PartState.Ready))
        Public Shared ReadOnly PartStateValueProperty As DependencyProperty = PartStateValuePropertyKey.DependencyProperty

        Private Shared ReadOnly GlyphIdPropertyKey As DependencyPropertyKey =
            DependencyProperty.RegisterReadOnly(NameOf(GlyphId), GetType(String), GetType(KitStateStrip),
                                                New FrameworkPropertyMetadata(Nothing))
        Public Shared ReadOnly GlyphIdProperty As DependencyProperty = GlyphIdPropertyKey.DependencyProperty

        Private Shared ReadOnly StateWordPropertyKey As DependencyPropertyKey =
            DependencyProperty.RegisterReadOnly(NameOf(StateWord), GetType(String), GetType(KitStateStrip),
                                                New FrameworkPropertyMetadata(""))
        Public Shared ReadOnly StateWordProperty As DependencyProperty = StateWordPropertyKey.DependencyProperty

        Private Shared ReadOnly ReasonTextPropertyKey As DependencyPropertyKey =
            DependencyProperty.RegisterReadOnly(NameOf(ReasonText), GetType(String), GetType(KitStateStrip),
                                                New FrameworkPropertyMetadata(""))
        Public Shared ReadOnly ReasonTextProperty As DependencyProperty = ReasonTextPropertyKey.DependencyProperty

        Private Shared ReadOnly HelpCaptionPropertyKey As DependencyPropertyKey =
            DependencyProperty.RegisterReadOnly(NameOf(HelpCaption), GetType(String), GetType(KitStateStrip),
                                                New FrameworkPropertyMetadata(""))
        Public Shared ReadOnly HelpCaptionProperty As DependencyProperty = HelpCaptionPropertyKey.DependencyProperty

        Public Property State As Availability
            Get
                Return TryCast(GetValue(StateProperty), Availability)
            End Get
            Set(value As Availability)
                SetValue(StateProperty, value)
            End Set
        End Property

        Public Property CommandContext As Func(Of CommandContext)
            Get
                Return TryCast(GetValue(CommandContextProperty), Func(Of CommandContext))
            End Get
            Set(value As Func(Of CommandContext))
                SetValue(CommandContextProperty, value)
            End Set
        End Property

        Public Property OpenHelp As Action
            Get
                Return TryCast(GetValue(OpenHelpProperty), Action)
            End Get
            Set(value As Action)
                SetValue(OpenHelpProperty, value)
            End Set
        End Property

        Public ReadOnly Property IsActive As Boolean
            Get
                Return CBool(GetValue(IsActiveProperty))
            End Get
        End Property

        Public ReadOnly Property PartStateValue As PartState
            Get
                Return CType(GetValue(PartStateValueProperty), PartState)
            End Get
        End Property

        Public ReadOnly Property GlyphId As String
            Get
                Return TryCast(GetValue(GlyphIdProperty), String)
            End Get
        End Property

        Public ReadOnly Property StateWord As String
            Get
                Return TryCast(GetValue(StateWordProperty), String)
            End Get
        End Property

        Public ReadOnly Property ReasonText As String
            Get
                Return TryCast(GetValue(ReasonTextProperty), String)
            End Get
        End Property

        Public ReadOnly Property HelpCaption As String
            Get
                Return TryCast(GetValue(HelpCaptionProperty), String)
            End Get
        End Property

        Private _hostOverride As IKitHost
        Friend Property HostOverride As IKitHost
            Get
                Return _hostOverride
            End Get
            Set(value As IKitHost)
                _hostOverride = value
                RefreshState()
            End Set
        End Property

        Public Overrides Sub OnApplyTemplate()
            MyBase.OnApplyTemplate()
            If _helpButton IsNot Nothing Then
                RemoveHandler _helpButton.Click, AddressOf OnHelpClick
            End If
            _stripe = TryCast(GetTemplateChild("PART_Stripe"), Border)
            _repairHost = TryCast(GetTemplateChild("PART_Repair"), ContentControl)
            _helpButton = TryCast(GetTemplateChild("PART_Help"), Button)
            If _helpButton IsNot Nothing Then
                AddHandler _helpButton.Click, AddressOf OnHelpClick
            End If
            UpdateStripeWidth()
            RefreshState()
        End Sub

        Private Sub OnLoaded(sender As Object, e As RoutedEventArgs)
            SubscribeHost()
            UpdateStripeWidth()
            RefreshState()
        End Sub

        Private Sub OnUnloaded(sender As Object, e As RoutedEventArgs)
            UnsubscribeHost()
        End Sub

        Private Sub OnScaleChanged(sender As Object, e As EventArgs)
            UpdateStripeWidth()
        End Sub

        Private Sub OnHelpClick(sender As Object, e As RoutedEventArgs)
            Dim act As Action = OpenHelp
            If act IsNot Nothing Then act.Invoke()
        End Sub

        Private Function EffectiveHost() As IKitHost
            Return If(_hostOverride, Shell.KitApp.Host)
        End Function

        Private Sub SubscribeHost()
            UnsubscribeHost()
            Dim host As IKitHost = EffectiveHost()
            If host IsNot Nothing Then
                _subscribedHost = host
                AddHandler host.ScaleChanged, AddressOf OnScaleChanged
            End If
        End Sub

        Private Sub UnsubscribeHost()
            If _subscribedHost IsNot Nothing Then
                RemoveHandler _subscribedHost.ScaleChanged, AddressOf OnScaleChanged
                _subscribedHost = Nothing
            End If
        End Sub

        Private Sub UpdateStripeWidth()
            If _stripe Is Nothing Then Return
            Dim host As IKitHost = EffectiveHost()
            Dim borderPx As Double = If(host IsNot Nothing AndAlso host.Metrics() IsNot Nothing, host.Metrics().Border, 1.0)
            _stripe.Width = Math.Max(1.0, borderPx) * 2.0
        End Sub

        Private Sub RefreshState()
            Dim st As Availability = State
            Dim active As Boolean = st IsNot Nothing AndAlso (st.State = PartState.Off OrElse st.State = PartState.Broken OrElse st.State = PartState.Restricted)
            SetValue(IsActivePropertyKey, active)
            Visibility = If(active, Visibility.Visible, Visibility.Collapsed)

            If Not active Then
                SetValue(PartStateValuePropertyKey, PartState.Ready)
                SetValue(GlyphIdPropertyKey, Nothing)
                SetValue(StateWordPropertyKey, "")
                SetValue(ReasonTextPropertyKey, "")
                If _repairHost IsNot Nothing Then _repairHost.Content = Nothing
                AutomationProperties.SetName(Me, "")
                Return
            End If

            SetValue(PartStateValuePropertyKey, st.State)
            SetValue(GlyphIdPropertyKey, PartStateRules.GlyphOf(st.State))
            SetValue(ReasonTextPropertyKey, If(st.Reason, ""))

            Dim host As IKitHost = EffectiveHost()
            Dim strings As IKitStrings = If(host IsNot Nothing, host.Strings, Nothing)
            Dim word As String = ""
            If strings IsNot Nothing Then
                Select Case st.State
                    Case PartState.Off
                        word = strings.StateOff
                    Case PartState.Broken
                        word = strings.StateBroken
                    Case PartState.Restricted
                        word = strings.StateRestricted
                End Select
                SetValue(HelpCaptionPropertyKey, strings.Help)
            Else
                SetValue(HelpCaptionPropertyKey, "")
            End If
            SetValue(StateWordPropertyKey, If(word, ""))

            Dim fullName As String = If(String.IsNullOrEmpty(word), If(st.Reason, ""), word & ": " & If(st.Reason, ""))
            AutomationProperties.SetName(Me, fullName)
            AutomationProperties.SetLiveSetting(Me, AutomationLiveSetting.Polite)

            If _repairHost IsNot Nothing Then
                If st.State <> PartState.Restricted AndAlso st.Repair IsNot Nothing Then
                    Dim parts As IInstalledParts = If(host IsNot Nothing, host.Parts, Nothing)
                    _repairHost.Content = New RowCommandStrip(New KitCommand() {st.Repair}, CommandContext, parts)
                Else
                    _repairHost.Content = Nothing
                End If
            End If
        End Sub

        Private Shared Sub OnStateRelatedChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim strip As KitStateStrip = TryCast(d, KitStateStrip)
            If strip IsNot Nothing Then strip.RefreshState()
        End Sub

    End Class

End Namespace
