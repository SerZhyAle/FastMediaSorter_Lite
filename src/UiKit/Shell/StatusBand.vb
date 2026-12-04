Imports System.Windows
Imports System.Windows.Automation.Peers
Imports System.Windows.Controls
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Namespace Shell

    Friend NotInheritable Class StatusBand
        Inherits Control

        Private _spec As WindowSpec
        Private _session As PageSession
        Private _host As IKitHost
        Private _lastCommand As KitCommand

        Shared Sub New()
            DefaultStyleKeyProperty.OverrideMetadata(GetType(StatusBand),
                                                     New FrameworkPropertyMetadata(GetType(StatusBand)))
            FocusableProperty.OverrideMetadata(GetType(StatusBand), New FrameworkPropertyMetadata(False))
            IsTabStopProperty.OverrideMetadata(GetType(StatusBand), New FrameworkPropertyMetadata(False))
        End Sub

        Private Shared ReadOnly HasContentPropertyKey As DependencyPropertyKey = DependencyProperty.RegisterReadOnly(
            NameOf(HasContent), GetType(Boolean), GetType(StatusBand), New FrameworkPropertyMetadata(False))
        Public Shared ReadOnly HasContentProperty As DependencyProperty = HasContentPropertyKey.DependencyProperty

        Private Shared ReadOnly TextPropertyKey As DependencyPropertyKey = DependencyProperty.RegisterReadOnly(
            NameOf(Text), GetType(String), GetType(StatusBand), New FrameworkPropertyMetadata(Nothing))
        Public Shared ReadOnly TextProperty As DependencyProperty = TextPropertyKey.DependencyProperty

        Private Shared ReadOnly GlyphPropertyKey As DependencyPropertyKey = DependencyProperty.RegisterReadOnly(
            NameOf(Glyph), GetType(String), GetType(StatusBand), New FrameworkPropertyMetadata(Nothing))
        Public Shared ReadOnly GlyphProperty As DependencyProperty = GlyphPropertyKey.DependencyProperty

        Private Shared ReadOnly TonePropertyKey As DependencyPropertyKey = DependencyProperty.RegisterReadOnly(
            NameOf(Tone), GetType(Tone), GetType(StatusBand), New FrameworkPropertyMetadata(Tone.Neutral))
        Public Shared ReadOnly ToneProperty As DependencyProperty = TonePropertyKey.DependencyProperty

        Private Shared ReadOnly HasProgressPropertyKey As DependencyPropertyKey = DependencyProperty.RegisterReadOnly(
            NameOf(HasProgress), GetType(Boolean), GetType(StatusBand), New FrameworkPropertyMetadata(False))
        Public Shared ReadOnly HasProgressProperty As DependencyProperty = HasProgressPropertyKey.DependencyProperty

        Private Shared ReadOnly IsIndeterminatePropertyKey As DependencyPropertyKey = DependencyProperty.RegisterReadOnly(
            NameOf(IsIndeterminate), GetType(Boolean), GetType(StatusBand), New FrameworkPropertyMetadata(False))
        Public Shared ReadOnly IsIndeterminateProperty As DependencyProperty = IsIndeterminatePropertyKey.DependencyProperty

        Private Shared ReadOnly FractionPropertyKey As DependencyPropertyKey = DependencyProperty.RegisterReadOnly(
            NameOf(Fraction), GetType(Double), GetType(StatusBand), New FrameworkPropertyMetadata(0.0))
        Public Shared ReadOnly FractionProperty As DependencyProperty = FractionPropertyKey.DependencyProperty

        Private Shared ReadOnly ProgressDetailPropertyKey As DependencyPropertyKey = DependencyProperty.RegisterReadOnly(
            NameOf(ProgressDetail), GetType(String), GetType(StatusBand), New FrameworkPropertyMetadata(Nothing))
        Public Shared ReadOnly ProgressDetailProperty As DependencyProperty = ProgressDetailPropertyKey.DependencyProperty

        Private Shared ReadOnly CommandBarPropertyKey As DependencyPropertyKey = DependencyProperty.RegisterReadOnly(
            NameOf(CommandBar), GetType(Object), GetType(StatusBand), New FrameworkPropertyMetadata(Nothing))
        Public Shared ReadOnly CommandBarProperty As DependencyProperty = CommandBarPropertyKey.DependencyProperty

        Public ReadOnly Property HasContent As Boolean
            Get
                Return CBool(GetValue(HasContentProperty))
            End Get
        End Property

        Public ReadOnly Property Text As String
            Get
                Return DirectCast(GetValue(TextProperty), String)
            End Get
        End Property

        Public ReadOnly Property Glyph As String
            Get
                Return DirectCast(GetValue(GlyphProperty), String)
            End Get
        End Property

        Public ReadOnly Property Tone As Tone
            Get
                Return DirectCast(GetValue(ToneProperty), Tone)
            End Get
        End Property

        Public ReadOnly Property HasProgress As Boolean
            Get
                Return CBool(GetValue(HasProgressProperty))
            End Get
        End Property

        Public ReadOnly Property IsIndeterminate As Boolean
            Get
                Return CBool(GetValue(IsIndeterminateProperty))
            End Get
        End Property

        Public ReadOnly Property Fraction As Double
            Get
                Return CDbl(GetValue(FractionProperty))
            End Get
        End Property

        Public ReadOnly Property ProgressDetail As String
            Get
                Return DirectCast(GetValue(ProgressDetailProperty), String)
            End Get
        End Property

        Public ReadOnly Property CommandBar As Object
            Get
                Return GetValue(CommandBarProperty)
            End Get
        End Property

        Friend ReadOnly Property ActiveCommand As KitCommand
            Get
                Return _lastCommand
            End Get
        End Property

        Friend Sub Bind(spec As WindowSpec, session As PageSession, host As IKitHost)
            If _session IsNot Nothing Then
                RemoveHandler _session.StatusChanged, AddressOf OnSessionStatusChanged
            End If
            _spec = spec
            _session = session
            _host = host
            If _session IsNot Nothing Then
                AddHandler _session.StatusChanged, AddressOf OnSessionStatusChanged
            End If
            Refresh()
        End Sub

        Friend Sub Refresh()
            Dim declared As StatusLine = Nothing
            If _spec IsNot Nothing AndAlso _spec.StatusLine IsNot Nothing Then
                Try
                    declared = _spec.StatusLine.Invoke()
                Catch
                    declared = Nothing
                End Try
            End If

            Dim notice As StatusLine = If(_session IsNot Nothing, _session.Notice, Nothing)
            Dim pageStatus As StatusLine = If(_session IsNot Nothing, _session.PageStatus, Nothing)
            Dim running As StatusLine = If(_session IsNot Nothing, _session.Running, Nothing)
            Dim merged As StatusLine = Merge(declared, notice, running, pageStatus)

            Dim oldText As String = Text

            If merged Is Nothing Then
                SetValue(HasContentPropertyKey, False)
                SetValue(TextPropertyKey, Nothing)
                SetValue(GlyphPropertyKey, Nothing)
                SetValue(TonePropertyKey, Tone.Neutral)
                SetValue(HasProgressPropertyKey, False)
                SetValue(IsIndeterminatePropertyKey, False)
                SetValue(FractionPropertyKey, 0.0)
                SetValue(ProgressDetailPropertyKey, Nothing)
                _lastCommand = Nothing
                SetValue(CommandBarPropertyKey, Nothing)
            Else
                SetValue(HasContentPropertyKey, True)
                SetValue(TextPropertyKey, merged.Text)
                SetValue(TonePropertyKey, merged.Tone)
                SetValue(GlyphPropertyKey, ToneGlyph(merged.Tone))

                If merged.Fraction.HasValue Then
                    Dim f As Double = merged.Fraction.Value
                    SetValue(HasProgressPropertyKey, True)
                    If f < 0.0 Then
                        SetValue(IsIndeterminatePropertyKey, True)
                        SetValue(FractionPropertyKey, 0.0)
                    Else
                        SetValue(IsIndeterminatePropertyKey, False)
                        SetValue(FractionPropertyKey, Math.Max(0.0, Math.Min(1.0, f)))
                    End If
                    SetValue(ProgressDetailPropertyKey, If(running IsNot Nothing AndAlso _session IsNot Nothing, _session.RunningDetail, Nothing))
                Else
                    SetValue(HasProgressPropertyKey, False)
                    SetValue(IsIndeterminatePropertyKey, False)
                    SetValue(FractionPropertyKey, 0.0)
                    SetValue(ProgressDetailPropertyKey, Nothing)
                End If

                If Not Object.ReferenceEquals(_lastCommand, merged.Command) Then
                    _lastCommand = merged.Command
                    If merged.Command IsNot Nothing Then
                        Dim ctxFactory As Func(Of CommandContext) = If(_session IsNot Nothing, AddressOf _session.NewContext, Function() New CommandContext(Nothing, Nothing, Nothing))
                        SetValue(CommandBarPropertyKey, New ShellCommandHost(New KitCommand() {merged.Command}, ctxFactory))
                    Else
                        SetValue(CommandBarPropertyKey, Nothing)
                    End If
                Else
                    Dim hostBar As ShellCommandHost = TryCast(CommandBar, ShellCommandHost)
                    If hostBar IsNot Nothing Then hostBar.RefreshEnabled()
                End If
            End If

            If Not String.Equals(oldText, Text, StringComparison.Ordinal) Then
                Dim peer As StatusBandPeer = TryCast(UIElementAutomationPeer.FromElement(Me), StatusBandPeer)
                If peer IsNot Nothing Then
                    peer.NotifyLiveRegionChanged()
                End If
            End If
        End Sub

        Friend Function FocusCommand() As Boolean
            Dim hostBar As ShellCommandHost = TryCast(CommandBar, ShellCommandHost)
            If hostBar Is Nothing Then Return False
            Return hostBar.FocusFirstEnabled()
        End Function

        Friend Shared Function Merge(declared As StatusLine, notice As StatusLine, running As StatusLine,
                                     Optional pageStatus As StatusLine = Nothing) As StatusLine
            Dim baseLine As StatusLine = If(pageStatus, declared)
            Dim primary As StatusLine = If(running, If(notice, baseLine))
            If primary Is Nothing Then Return Nothing
            Dim cmd As KitCommand = If(running IsNot Nothing AndAlso running.Command IsNot Nothing,
                                       running.Command,
                                       If(baseLine IsNot Nothing AndAlso baseLine.Command IsNot Nothing,
                                          baseLine.Command,
                                          If(declared IsNot Nothing, declared.Command, Nothing)))
            Return New StatusLine With {
                .Text = primary.Text,
                .Tone = primary.Tone,
                .Fraction = primary.Fraction,
                .Command = cmd
            }
        End Function

        Friend Shared Function ToneGlyph(tone As Tone) As String
            Select Case tone
                Case Tone.Ok : Return "status.ok"
                Case Tone.Info : Return "app.info"
                Case Tone.Warning : Return "status.warning"
                Case Tone.Danger : Return "status.error"
                Case Else : Return Nothing
            End Select
        End Function

        Protected Overrides Function OnCreateAutomationPeer() As AutomationPeer
            Return New StatusBandPeer(Me)
        End Function

        Private Sub OnSessionStatusChanged(sender As Object, e As EventArgs)
            Refresh()
        End Sub

    End Class

End Namespace
