Imports System.Globalization
Imports System.IO
Imports System.Text
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Automation.Peers
Imports System.Windows.Automation.Provider
Imports System.Windows.Controls
Imports System.Windows.Media
Imports System.Windows.Threading
Imports Fms.UiKit.Host
Imports Fms.UiKit.Lists
Imports Fms.UiKit.Model
Imports Microsoft.Win32

Namespace Dialogs

    ''' <summary>D8 - show-once hand-over dialog (secret, invitation, QR, expiry).</summary>
    Friend NotInheritable Class HandOverView
        Implements IDialogView

        Private Const QrEdgeUnits As Double = 160.0
        Private Const MaskedPlaceholder As String = "●●●●-●●●●-●●●●-●●●●"

        ''' <summary>Text -> QR picture of the given edge in device pixels. Set once by the adapter; Nothing =
        ''' ShowQr draws nothing.</summary>
        Friend Shared Property QrProvider As Func(Of String, Integer, ImageSource)
            Get
                Return KitDialogs.QrProvider
            End Get
            Set(value As Func(Of String, Integer, ImageSource))
                KitDialogs.QrProvider = value
            End Set
        End Property

        ''' <summary>True while the probe or the capture runner builds frames: a secret value is drawn as a
        ''' fixed placeholder. Set by specification 05's runner.</summary>
        Friend Shared Property MaskSecrets As Boolean

        Private ReadOnly _spec As HandOverDialog
        Private ReadOnly _host As IKitHost
        Private ReadOnly _root As StackPanel
        Private ReadOnly _valueBox As HandOverValueBox
        Private ReadOnly _qrHost As Border
        Private ReadOnly _expiryText As TextBlock
        Private ReadOnly _answers As DialogAnswer()
        Private _dialog As KitDialog
        Private _expiryTimer As DispatcherTimer
        Private _expired As Boolean

        Public Event AnswersChanged As EventHandler Implements IDialogView.AnswersChanged

        Friend Sub New(spec As HandOverDialog, host As IKitHost)
            If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
            _spec = spec
            _host = host
            _answers = BuildAnswers()

            Dim m = CurrentMetrics()
            _root = New StackPanel()

            If Not String.IsNullOrEmpty(spec.Subject) Then
                Dim subj As New TextBlock With {
                    .Text = spec.Subject,
                    .TextWrapping = TextWrapping.Wrap,
                    .Margin = New Thickness(0, 0, 0, m.GroupGap)
                }
                _root.Children.Add(subj)
            End If

            _valueBox = New HandOverValueBox(spec.IsSecret) With {
                .IsReadOnly = True,
                .FlowDirection = FlowDirection.LeftToRight,
                .FontFamily = New FontFamily("Consolas"),
                .TextWrapping = TextWrapping.Wrap,
                .MinHeight = m.ControlHeight,
                .Margin = New Thickness(0, 0, 0, m.GroupGap)
            }
            _valueBox.SetResourceReference(FrameworkElement.StyleProperty, "Dialog.HandOverValue")
            AutomationProperties.SetAutomationId(_valueBox, "handover-value")
            AutomationProperties.SetName(_valueBox, KitText.PlainText(If(spec.Subject, spec.Title)))
            _root.Children.Add(_valueBox)

            If Not String.IsNullOrEmpty(spec.Warning) Then
                Dim warn As New NoteLine(If(host, Shell.KitApp.Host)) With {
                    .Tone = Tone.Warning,
                    .Text = spec.Warning,
                    .Margin = New Thickness(0, 0, 0, m.GroupGap)
                }
                _root.Children.Add(warn)
            End If

            If spec.ShowQr Then
                Dim side As Double = QrEdgeUnits * m.Factor
                _qrHost = New Border With {
                    .Width = side,
                    .Height = side,
                    .HorizontalAlignment = HorizontalAlignment.Center,
                    .Margin = New Thickness(0, 0, 0, m.GroupGap)
                }
                _qrHost.SetResourceReference(Border.BorderThicknessProperty, "Metric.BorderThickness")
                _qrHost.SetResourceReference(Border.BorderBrushProperty, "Theme.Border")
                _qrHost.SetResourceReference(Border.BackgroundProperty, "Theme.SurfaceRaised")
                _root.Children.Add(_qrHost)
            End If

            If spec.ExpiresAt IsNot Nothing Then
                _expiryText = New TextBlock With {
                    .TextWrapping = TextWrapping.Wrap
                }
                _expiryText.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                _root.Children.Add(_expiryText)
            End If

            PopulateValueAndQr()
            UpdateExpiry()
        End Sub

        Friend ReadOnly Property ValueBox As TextBox
            Get
                Return _valueBox
            End Get
        End Property

        Friend ReadOnly Property IsExpired As Boolean
            Get
                Return _expired
            End Get
        End Property

        Public ReadOnly Property Content As FrameworkElement Implements IDialogView.Content
            Get
                Return _root
            End Get
        End Property

        Public ReadOnly Property Answers As IReadOnlyList(Of DialogAnswer) Implements IDialogView.Answers
            Get
                Return _answers
            End Get
        End Property

        Public ReadOnly Property LeadingCommands As IReadOnlyList(Of FrameworkElement) Implements IDialogView.LeadingCommands
            Get
                Return Array.Empty(Of FrameworkElement)()
            End Get
        End Property

        Public ReadOnly Property InitialFocus As IInputElement Implements IDialogView.InitialFocus
            Get
                Return _valueBox
            End Get
        End Property

        Public ReadOnly Property Resizable As Boolean Implements IDialogView.Resizable
            Get
                Return False
            End Get
        End Property

        Public Function AnswerAsync(answer As DialogAnswer) As Task(Of DialogOutcome) Implements IDialogView.AnswerAsync
            If String.Equals(answer.Id, "copy", StringComparison.Ordinal) Then
                If _expired Then Return Task.FromResult(Of DialogOutcome)(Nothing)
                Dim raw = If(_spec.Value?.Invoke(), "")
                Try
                    Clipboard.SetText(raw)
                Catch
                End Try
                _dialog?.ShowLine(If(_host?.Strings?.Copied, "Copied"), Tone.Ok)
                Return Task.FromResult(Of DialogOutcome)(Nothing)
            End If

            If String.Equals(answer.Id, "save", StringComparison.Ordinal) Then
                If _expired Then Return Task.FromResult(Of DialogOutcome)(Nothing)
                Dim dlg As New SaveFileDialog With {
                    .FileName = If(_spec.SaveFileName, "value.txt")
                }
                Dim ok As Boolean? = If(_dialog IsNot Nothing, dlg.ShowDialog(_dialog), dlg.ShowDialog())
                If ok.GetValueOrDefault() AndAlso Not String.IsNullOrEmpty(dlg.FileName) Then
                    Dim raw = If(_spec.Value?.Invoke(), "")
                    File.WriteAllText(dlg.FileName, raw, New UTF8Encoding(False))
                End If
                Return Task.FromResult(Of DialogOutcome)(Nothing)
            End If

            Return Task.FromResult(New DialogOutcome(answer.Id, answer.Role, False, Nothing, Nothing))
        End Function

        Public Sub Opened(dialog As KitDialog) Implements IDialogView.Opened
            _dialog = dialog
            SyncActionButtons()
            If _spec.ExpiresAt IsNot Nothing AndAlso Not _expired Then
                _expiryTimer = New DispatcherTimer With {.Interval = TimeSpan.FromSeconds(1)}
                AddHandler _expiryTimer.Tick, Sub(s, e) UpdateExpiry()
                _expiryTimer.Start()
            End If
        End Sub

        Public Sub Closed() Implements IDialogView.Closed
            If _expiryTimer IsNot Nothing Then
                _expiryTimer.Stop()
                _expiryTimer = Nothing
            End If
            _valueBox.Text = ""
            If _qrHost IsNot Nothing Then _qrHost.Child = Nothing
        End Sub

        Private Sub PopulateValueAndQr()
            Dim raw = If(_spec.Value?.Invoke(), "")
            Dim mask As Boolean = _spec.IsSecret AndAlso MaskSecrets
            _valueBox.Text = If(mask, MaskedPlaceholder, raw)

            If _qrHost Is Nothing Then Return
            If mask Then
                _qrHost.Child = New Border()
                _qrHost.Visibility = Visibility.Visible
                Return
            End If
            If QrProvider Is Nothing OrElse String.IsNullOrEmpty(raw) Then
                _qrHost.Visibility = Visibility.Collapsed
                Return
            End If
            Dim m = CurrentMetrics()
            Dim edgePx As Integer = Math.Max(41, CInt(Math.Round(QrEdgeUnits * m.Factor)))
            Dim imgSource = QrProvider.Invoke(raw, edgePx)
            If imgSource Is Nothing Then
                _qrHost.Visibility = Visibility.Collapsed
                Return
            End If
            Dim img As New Image With {
                .Source = imgSource,
                .Stretch = Stretch.Uniform
            }
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor)
            _qrHost.Child = img
            _qrHost.Visibility = Visibility.Visible
        End Sub

        Private Sub UpdateExpiry()
            If _spec.ExpiresAt Is Nothing Then Return
            Dim target = _spec.ExpiresAt.Invoke()
            If Not target.HasValue Then Return

            Dim remaining As TimeSpan = target.Value - DateTime.Now
            If remaining <= TimeSpan.Zero Then
                _expired = True
                If _expiryTimer IsNot Nothing Then
                    _expiryTimer.Stop()
                    _expiryTimer = Nothing
                End If
                _valueBox.Text = ""
                If _qrHost IsNot Nothing Then
                    _qrHost.Child = Nothing
                    _qrHost.Visibility = Visibility.Collapsed
                End If
                If _expiryText IsNot Nothing Then
                    _expiryText.Text = FormatExpiresText(TimeSpan.Zero)
                End If
                SyncActionButtons()
                Return
            End If

            If _expiryText IsNot Nothing Then
                _expiryText.Text = FormatExpiresText(remaining)
            End If
        End Sub

        Private Function FormatExpiresText(remaining As TimeSpan) As String
            Dim totalSeconds As Integer = Math.Max(0, CInt(Math.Floor(remaining.TotalSeconds)))
            Dim mins As Integer = totalSeconds \ 60
            Dim secs As Integer = totalSeconds Mod 60
            Dim formatted As String = String.Format(CultureInfo.InvariantCulture, "{0}:{1:D2}", mins, secs)
            Return If(_host?.Strings IsNot Nothing, _host.Strings.ExpiresIn(formatted), "Valid for another " & formatted)
        End Function

        Private Sub SyncActionButtons()
            If _dialog Is Nothing Then Return
            _dialog.Bar.SetAnswerEnabled("copy", Not _expired)
            _dialog.Bar.SetAnswerEnabled("save", Not _expired)
        End Sub

        Private Function BuildAnswers() As DialogAnswer()
            Dim strings = _host?.Strings
            Dim list As New List(Of DialogAnswer) From {
                New DialogAnswer("copy", If(strings?.Copy, "Copy"), AnswerRole.Other)
            }
            If Not String.IsNullOrEmpty(_spec.SaveFileName) Then
                list.Add(New DialogAnswer("save", If(strings?.SaveToFile, "Save to file.."), AnswerRole.Other))
            End If
            list.Add(New DialogAnswer("close", If(strings?.Close, "Close"), AnswerRole.Cancel) With {.IsDefault = True})
            Return list.ToArray()
        End Function

        Private Function CurrentMetrics() As KitMetrics
            Return If(_host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
        End Function

        Private NotInheritable Class HandOverValueBox
            Inherits TextBox

            Private ReadOnly _isSecret As Boolean

            Friend Sub New(isSecret As Boolean)
                _isSecret = isSecret
            End Sub

            Protected Overrides Function OnCreateAutomationPeer() As AutomationPeer
                If _isSecret Then Return New SecretValueTextBoxPeer(Me)
                Return MyBase.OnCreateAutomationPeer()
            End Function
        End Class

        Private NotInheritable Class SecretValueTextBoxPeer
            Inherits TextBoxAutomationPeer
            Implements IValueProvider

            Friend Sub New(owner As TextBox)
                MyBase.New(owner)
            End Sub

            Public Overrides Function GetPattern(patternInterface As PatternInterface) As Object
                If patternInterface = PatternInterface.Value Then Return Me
                ' The base peer would expose the real text through TextPattern.
                If patternInterface = PatternInterface.Text Then Return Nothing
                Return MyBase.GetPattern(patternInterface)
            End Function

            Private ReadOnly Property ValueProviderValue As String Implements IValueProvider.Value
                Get
                    Return ""
                End Get
            End Property

            Private ReadOnly Property ValueProviderIsReadOnly As Boolean Implements IValueProvider.IsReadOnly
                Get
                    Return True
                End Get
            End Property

            Private Sub ValueProviderSetValue(value As String) Implements IValueProvider.SetValue
            End Sub
        End Class

    End Class

End Namespace
