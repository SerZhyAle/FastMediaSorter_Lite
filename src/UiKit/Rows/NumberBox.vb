Imports System.Globalization
Imports System.Windows
Imports System.Windows.Automation.Peers
Imports System.Windows.Automation.Provider
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports System.Windows.Input

Namespace Rows

    Friend Class NumberBox
        Inherits Control

        Private _textBox As TextBox
        Private _upButton As RepeatButton
        Private _downButton As RepeatButton
        Private _syncingText As Boolean

        Shared Sub New()
            DefaultStyleKeyProperty.OverrideMetadata(GetType(NumberBox),
                                                     New FrameworkPropertyMetadata(GetType(NumberBox)))
        End Sub

        Public Shared ReadOnly ValueProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(Value), GetType(Decimal?), GetType(NumberBox),
                                        New FrameworkPropertyMetadata(Nothing, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, AddressOf OnValueChanged))

        Public Shared ReadOnly MinimumProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(Minimum), GetType(Decimal), GetType(NumberBox),
                                        New FrameworkPropertyMetadata(0D))

        Public Shared ReadOnly MaximumProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(Maximum), GetType(Decimal), GetType(NumberBox),
                                        New FrameworkPropertyMetadata(100D))

        Public Shared ReadOnly IncrementProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(Increment), GetType(Decimal), GetType(NumberBox),
                                        New FrameworkPropertyMetadata(1D))

        Public Shared ReadOnly DecimalsProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(Decimals), GetType(Integer), GetType(NumberBox),
                                        New FrameworkPropertyMetadata(0, AddressOf OnFormatChanged))

        Public Shared ReadOnly MinDigitsProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(MinDigits), GetType(Integer), GetType(NumberBox),
                                        New FrameworkPropertyMetadata(1, AddressOf OnFormatChanged))

        Private Shared ReadOnly HasUncommittedTextPropertyKey As DependencyPropertyKey =
            DependencyProperty.RegisterReadOnly(NameOf(HasUncommittedText), GetType(Boolean), GetType(NumberBox),
                                                New FrameworkPropertyMetadata(False))

        Public Shared ReadOnly HasUncommittedTextProperty As DependencyProperty = HasUncommittedTextPropertyKey.DependencyProperty

        Public Property Value As Decimal?
            Get
                Return CType(GetValue(ValueProperty), Decimal?)
            End Get
            Set(value As Decimal?)
                SetValue(ValueProperty, value)
            End Set
        End Property

        Public Property Minimum As Decimal
            Get
                Return CDec(GetValue(MinimumProperty))
            End Get
            Set(value As Decimal)
                SetValue(MinimumProperty, value)
            End Set
        End Property

        Public Property Maximum As Decimal
            Get
                Return CDec(GetValue(MaximumProperty))
            End Get
            Set(value As Decimal)
                SetValue(MaximumProperty, value)
            End Set
        End Property

        Public Property Increment As Decimal
            Get
                Return CDec(GetValue(IncrementProperty))
            End Get
            Set(value As Decimal)
                SetValue(IncrementProperty, value)
            End Set
        End Property

        Public Property Decimals As Integer
            Get
                Return CInt(GetValue(DecimalsProperty))
            End Get
            Set(value As Integer)
                SetValue(DecimalsProperty, value)
            End Set
        End Property

        Public Property MinDigits As Integer
            Get
                Return CInt(GetValue(MinDigitsProperty))
            End Get
            Set(value As Integer)
                SetValue(MinDigitsProperty, value)
            End Set
        End Property

        Public ReadOnly Property HasUncommittedText As Boolean
            Get
                Return CBool(GetValue(HasUncommittedTextProperty))
            End Get
        End Property

        Public Event Committed As EventHandler
        Public Event Cancelled As EventHandler

        Public Overrides Sub OnApplyTemplate()
            MyBase.OnApplyTemplate()
            DetachParts()
            _textBox = TryCast(GetTemplateChild("PART_Text"), TextBox)
            _upButton = TryCast(GetTemplateChild("PART_Up"), RepeatButton)
            _downButton = TryCast(GetTemplateChild("PART_Down"), RepeatButton)
            AttachParts()
            SyncTextFromValue()
        End Sub

        Protected Overrides Function OnCreateAutomationPeer() As AutomationPeer
            Return New NumberBoxAutomationPeer(Me)
        End Function

        Friend Sub StepBy(delta As Decimal)
            Dim baseVal As Decimal = If(Value.HasValue, Value.Value, Minimum)
            Dim nextVal As Decimal = ClampAndRound(baseVal + delta)
            Value = nextVal
            SyncTextFromValue()
            SetValue(HasUncommittedTextPropertyKey, False)
            RaiseEvent Committed(Me, EventArgs.Empty)
        End Sub

        Friend Function FormatNumber(val As Decimal?) As String
            If Not val.HasValue Then Return ""
            Dim culture As CultureInfo = ResolveCulture()
            Dim dec As Integer = Math.Max(0, Decimals)
            If dec = 0 AndAlso MinDigits > 1 Then
                Return CInt(Math.Truncate(val.Value)).ToString("D" & MinDigits.ToString(CultureInfo.InvariantCulture), culture)
            End If
            Return val.Value.ToString("F" & dec.ToString(CultureInfo.InvariantCulture), culture)
        End Function

        Friend Function TryAcceptText(raw As String) As Boolean
            If String.IsNullOrEmpty(raw) Then Return True
            Dim culture As CultureInfo = ResolveCulture()
            Dim sep As String = culture.NumberFormat.NumberDecimalSeparator
            For Each ch As Char In raw
                If Char.IsDigit(ch) Then Continue For
                If ch = "-"c AndAlso Minimum < 0D Then Continue For
                If Decimals > 0 AndAlso sep.Length > 0 AndAlso ch = sep(0) Then Continue For
                Return False
            Next
            Return True
        End Function

        Friend Sub SetTypedText(text As String)
            If _textBox Is Nothing Then ApplyTemplate()
            If _textBox IsNot Nothing Then
                _textBox.Text = text
            Else
                ParseAndAssignText(text)
            End If
        End Sub

        Friend Function GetDisplayedText() As String
            If _textBox Is Nothing Then ApplyTemplate()
            Return If(_textBox IsNot Nothing, _textBox.Text, FormatNumber(Value))
        End Function

        Private Sub AttachParts()
            If _textBox IsNot Nothing Then
                AddHandler _textBox.PreviewTextInput, AddressOf OnTextPreviewInput
                AddHandler _textBox.TextChanged, AddressOf OnTextChanged
                AddHandler _textBox.PreviewKeyDown, AddressOf OnTextKeyDown
                AddHandler _textBox.LostKeyboardFocus, AddressOf OnTextLostFocus
                AddHandler _textBox.PreviewMouseWheel, AddressOf OnTextMouseWheel
            End If
            If _upButton IsNot Nothing Then
                AddHandler _upButton.Click, AddressOf OnUpClick
            End If
            If _downButton IsNot Nothing Then
                AddHandler _downButton.Click, AddressOf OnDownClick
            End If
        End Sub

        Private Sub DetachParts()
            If _textBox IsNot Nothing Then
                RemoveHandler _textBox.PreviewTextInput, AddressOf OnTextPreviewInput
                RemoveHandler _textBox.TextChanged, AddressOf OnTextChanged
                RemoveHandler _textBox.PreviewKeyDown, AddressOf OnTextKeyDown
                RemoveHandler _textBox.LostKeyboardFocus, AddressOf OnTextLostFocus
                RemoveHandler _textBox.PreviewMouseWheel, AddressOf OnTextMouseWheel
            End If
            If _upButton IsNot Nothing Then
                RemoveHandler _upButton.Click, AddressOf OnUpClick
            End If
            If _downButton IsNot Nothing Then
                RemoveHandler _downButton.Click, AddressOf OnDownClick
            End If
        End Sub

        Private Sub OnUpClick(sender As Object, e As RoutedEventArgs)
            Dim stepVal As Decimal = If(Increment > 0D, Increment, 1D)
            StepBy(stepVal)
        End Sub

        Private Sub OnDownClick(sender As Object, e As RoutedEventArgs)
            Dim stepVal As Decimal = If(Increment > 0D, Increment, 1D)
            StepBy(-stepVal)
        End Sub

        Private Sub OnTextPreviewInput(sender As Object, e As TextCompositionEventArgs)
            If Not TryAcceptText(e.Text) Then
                e.Handled = True
            End If
        End Sub

        Private Sub OnTextChanged(sender As Object, e As TextChangedEventArgs)
            If _syncingText OrElse _textBox Is Nothing Then Return
            ParseAndAssignText(_textBox.Text)
        End Sub

        Private Sub ParseAndAssignText(raw As String)
            SetValue(HasUncommittedTextPropertyKey, True)
            If String.IsNullOrWhiteSpace(raw) Then
                _syncingText = True
                Try
                    Value = Nothing
                Finally
                    _syncingText = False
                End Try
                Return
            End If
            Dim culture As CultureInfo = ResolveCulture()
            Dim parsed As Decimal
            If Decimal.TryParse(raw.Trim(), NumberStyles.Number, culture, parsed) Then
                _syncingText = True
                Try
                    Value = parsed
                Finally
                    _syncingText = False
                End Try
            End If
        End Sub

        Private Sub OnTextKeyDown(sender As Object, e As KeyEventArgs)
            Dim stepVal As Decimal = If(Increment > 0D, Increment, 1D)
            Select Case e.Key
                Case Key.Up
                    StepBy(stepVal)
                    e.Handled = True
                Case Key.Down
                    StepBy(-stepVal)
                    e.Handled = True
                Case Key.Enter
                    CommitFromText()
                    e.Handled = True
                Case Key.Escape
                    If HasUncommittedText Then
                        SetValue(HasUncommittedTextPropertyKey, False)
                        RaiseEvent Cancelled(Me, EventArgs.Empty)
                        SyncTextFromValue()
                        e.Handled = True
                    End If
            End Select
        End Sub

        Private Sub OnTextLostFocus(sender As Object, e As KeyboardFocusChangedEventArgs)
            If HasUncommittedText Then
                CommitFromText()
            End If
        End Sub

        Private Sub OnTextMouseWheel(sender As Object, e As MouseWheelEventArgs)
            If Not IsKeyboardFocusWithin Then Return
            Dim stepVal As Decimal = If(Increment > 0D, Increment, 1D)
            StepBy(If(e.Delta > 0, stepVal, -stepVal))
            e.Handled = True
        End Sub

        Private Sub CommitFromText()
            If _textBox IsNot Nothing Then
                ParseAndAssignText(_textBox.Text)
            End If
            SetValue(HasUncommittedTextPropertyKey, False)
            RaiseEvent Committed(Me, EventArgs.Empty)
            SyncTextFromValue()
        End Sub

        Private Function ClampAndRound(raw As Decimal) As Decimal
            Dim clamped As Decimal = Math.Max(Minimum, Math.Min(Maximum, raw))
            Dim dec As Integer = Math.Max(0, Decimals)
            Return Math.Round(clamped, dec, MidpointRounding.AwayFromZero)
        End Function

        Private Function ResolveCulture() As CultureInfo
            Try
                If Language IsNot Nothing AndAlso Not String.IsNullOrEmpty(Language.IetfLanguageTag) Then
                    Return Language.GetSpecificCulture()
                End If
            Catch
            End Try
            Return CultureInfo.CurrentUICulture
        End Function

        Private Sub SyncTextFromValue()
            If _textBox Is Nothing Then Return
            _syncingText = True
            Try
                _textBox.Text = FormatNumber(Value)
            Finally
                _syncingText = False
            End Try
        End Sub

        Private Shared Sub OnValueChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim nb As NumberBox = TryCast(d, NumberBox)
            If nb Is Nothing OrElse nb._syncingText Then Return
            nb.SyncTextFromValue()
        End Sub

        Private Shared Sub OnFormatChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim nb As NumberBox = TryCast(d, NumberBox)
            If nb Is Nothing Then Return
            nb.SyncTextFromValue()
        End Sub

    End Class

    Friend NotInheritable Class NumberBoxAutomationPeer
        Inherits FrameworkElementAutomationPeer
        Implements IRangeValueProvider

        Public Sub New(owner As NumberBox)
            MyBase.New(owner)
        End Sub

        Protected Overrides Function GetAutomationControlTypeCore() As AutomationControlType
            Return AutomationControlType.Spinner
        End Function

        Public Overrides Function GetPattern(patternInterface As PatternInterface) As Object
            If patternInterface = PatternInterface.RangeValue Then Return Me
            Return MyBase.GetPattern(patternInterface)
        End Function

        Public ReadOnly Property IsReadOnly As Boolean Implements IRangeValueProvider.IsReadOnly
            Get
                Return Not Owner.IsEnabled
            End Get
        End Property

        Public ReadOnly Property LargeChange As Double Implements IRangeValueProvider.LargeChange
            Get
                Dim nb As NumberBox = DirectCast(Owner, NumberBox)
                Return CDbl(If(nb.Increment > 0D, nb.Increment * 5D, 5D))
            End Get
        End Property

        Public ReadOnly Property Maximum As Double Implements IRangeValueProvider.Maximum
            Get
                Return CDbl(DirectCast(Owner, NumberBox).Maximum)
            End Get
        End Property

        Public ReadOnly Property Minimum As Double Implements IRangeValueProvider.Minimum
            Get
                Return CDbl(DirectCast(Owner, NumberBox).Minimum)
            End Get
        End Property

        Public ReadOnly Property SmallChange As Double Implements IRangeValueProvider.SmallChange
            Get
                Return CDbl(DirectCast(Owner, NumberBox).Increment)
            End Get
        End Property

        Public ReadOnly Property Value As Double Implements IRangeValueProvider.Value
            Get
                Dim v As Decimal? = DirectCast(Owner, NumberBox).Value
                Return If(v.HasValue, CDbl(v.Value), 0.0)
            End Get
        End Property

        Public Sub SetValue(value As Double) Implements IRangeValueProvider.SetValue
            Dim nb As NumberBox = DirectCast(Owner, NumberBox)
            nb.Value = CDec(value)
            nb.StepBy(0D)
        End Sub

    End Class

End Namespace
