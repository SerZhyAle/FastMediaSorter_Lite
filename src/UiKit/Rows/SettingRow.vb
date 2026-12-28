Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Media

Namespace Rows

    Friend Class SettingRow
        Inherits Control

        Shared Sub New()
            DefaultStyleKeyProperty.OverrideMetadata(GetType(SettingRow),
                                                     New FrameworkPropertyMetadata(GetType(SettingRow)))
        End Sub

        Public Shared ReadOnly ModelProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(Model), GetType(RowModel), GetType(SettingRow),
                                        New FrameworkPropertyMetadata(Nothing, AddressOf OnModelChanged))

        Public Shared ReadOnly CaptionLimitProperty As DependencyProperty =
            DependencyProperty.RegisterAttached("CaptionLimit", GetType(Double), GetType(SettingRow),
                                                New FrameworkPropertyMetadata(Double.PositiveInfinity,
                                                                              FrameworkPropertyMetadataOptions.Inherits Or FrameworkPropertyMetadataOptions.AffectsMeasure))

        Public Shared ReadOnly CaptionMinWidthProperty As DependencyProperty =
            DependencyProperty.RegisterAttached("CaptionMinWidth", GetType(Double), GetType(SettingRow),
                                                New FrameworkPropertyMetadata(0.0,
                                                                              FrameworkPropertyMetadataOptions.Inherits Or FrameworkPropertyMetadataOptions.AffectsMeasure))

        Public Shared ReadOnly ChoiceMinWidthProperty As DependencyProperty =
            DependencyProperty.RegisterAttached("ChoiceMinWidth", GetType(Double), GetType(SettingRow),
                                                New FrameworkPropertyMetadata(0.0,
                                                                              FrameworkPropertyMetadataOptions.Inherits Or FrameworkPropertyMetadataOptions.AffectsMeasure))

        Private Shared ReadOnly IsNarrowPropertyKey As DependencyPropertyKey =
            DependencyProperty.RegisterReadOnly(NameOf(IsNarrow), GetType(Boolean), GetType(SettingRow),
                                                New FrameworkPropertyMetadata(False))

        Public Shared ReadOnly IsNarrowProperty As DependencyProperty = IsNarrowPropertyKey.DependencyProperty

        Private Shared ReadOnly EffectiveCaptionMinWidthPropertyKey As DependencyPropertyKey =
            DependencyProperty.RegisterReadOnly(NameOf(EffectiveCaptionMinWidth), GetType(Double), GetType(SettingRow),
                                                New FrameworkPropertyMetadata(0.0))

        Public Shared ReadOnly EffectiveCaptionMinWidthProperty As DependencyProperty = EffectiveCaptionMinWidthPropertyKey.DependencyProperty

        Private Shared ReadOnly EffectiveCaptionLimitPropertyKey As DependencyPropertyKey =
            DependencyProperty.RegisterReadOnly(NameOf(EffectiveCaptionLimit), GetType(Double), GetType(SettingRow),
                                                New FrameworkPropertyMetadata(Double.PositiveInfinity))

        Public Shared ReadOnly EffectiveCaptionLimitProperty As DependencyProperty = EffectiveCaptionLimitPropertyKey.DependencyProperty

        Private Shared ReadOnly EffectiveChoiceMinWidthPropertyKey As DependencyPropertyKey =
            DependencyProperty.RegisterReadOnly(NameOf(EffectiveChoiceMinWidth), GetType(Double), GetType(SettingRow),
                                                New FrameworkPropertyMetadata(0.0))

        Public Shared ReadOnly EffectiveChoiceMinWidthProperty As DependencyProperty = EffectiveChoiceMinWidthPropertyKey.DependencyProperty

        Public Property Model As RowModel
            Get
                Return TryCast(GetValue(ModelProperty), RowModel)
            End Get
            Set(value As RowModel)
                SetValue(ModelProperty, value)
            End Set
        End Property

        Public ReadOnly Property IsNarrow As Boolean
            Get
                Return CBool(GetValue(IsNarrowProperty))
            End Get
        End Property

        Public ReadOnly Property EffectiveCaptionMinWidth As Double
            Get
                Return CDbl(GetValue(EffectiveCaptionMinWidthProperty))
            End Get
        End Property

        Public ReadOnly Property EffectiveCaptionLimit As Double
            Get
                Return CDbl(GetValue(EffectiveCaptionLimitProperty))
            End Get
        End Property

        Public ReadOnly Property EffectiveChoiceMinWidth As Double
            Get
                Return CDbl(GetValue(EffectiveChoiceMinWidthProperty))
            End Get
        End Property

        Public Shared Function GetCaptionLimit(element As DependencyObject) As Double
            If element Is Nothing Then Return Double.PositiveInfinity
            Return CDbl(element.GetValue(CaptionLimitProperty))
        End Function

        Public Shared Sub SetCaptionLimit(element As DependencyObject, value As Object)
            If element Is Nothing Then Return
            If Object.ReferenceEquals(value, DependencyProperty.UnsetValue) Then
                element.ClearValue(CaptionLimitProperty)
            ElseIf TypeOf value Is Double Then
                element.SetValue(CaptionLimitProperty, CDbl(value))
            End If
        End Sub

        Public Shared Function GetCaptionMinWidth(element As DependencyObject) As Double
            If element Is Nothing Then Return 0.0
            Return CDbl(element.GetValue(CaptionMinWidthProperty))
        End Function

        Public Shared Sub SetCaptionMinWidth(element As DependencyObject, value As Double)
            If element Is Nothing Then Return
            element.SetValue(CaptionMinWidthProperty, value)
        End Sub

        Public Shared Function GetChoiceMinWidth(element As DependencyObject) As Double
            If element Is Nothing Then Return 0.0
            Return CDbl(element.GetValue(ChoiceMinWidthProperty))
        End Function

        Public Shared Sub SetChoiceMinWidth(element As DependencyObject, value As Double)
            If element Is Nothing Then Return
            element.SetValue(ChoiceMinWidthProperty, value)
        End Sub

        Friend ReadOnly Property IsCheckOrRadio As Boolean
            Get
                Dim m As RowModel = Model
                Return TypeOf m Is BoolRowModel OrElse TypeOf m Is RadioRowModel
            End Get
        End Property

        Friend Function IsShortAt(columnWidth As Double) As Boolean
            Dim m As RowModel = Model
            If m Is Nothing OrElse Not m.IsShown Then Return False
            If m.Arrangement = RowArrangement.Wide Then Return False

            Dim shortMax As Double = ReadMetric("Metric.ShortEditorMax", 160.0)
            Dim textSmall As Double = ReadMetric("Metric.TextSmall", 12.0)
            Dim singleLineCap As Double = Math.Max(textSmall * 1.65, 22.0)

            If Not String.IsNullOrEmpty(m.Description) Then
                Dim descWidth As Double = Math.Max(40.0, columnWidth - If(m.Arrangement = RowArrangement.CheckFirst, ReadMetric("Metric.RowIndent", 22.0), 0.0))
                If MeasureTextHeight(m.Description, textSmall, descWidth) > singleLineCap Then
                    Return False
                End If
            End If

            If Not String.IsNullOrEmpty(m.StateText) Then
                Dim stateWidth As Double = Math.Max(40.0, columnWidth - If(m.Arrangement = RowArrangement.CheckFirst, ReadMetric("Metric.RowIndent", 22.0), 0.0))
                If MeasureTextHeight(m.StateText, textSmall, stateWidth) > singleLineCap Then
                    Return False
                End If
            End If

            If m.Arrangement = RowArrangement.CheckFirst Then
                Return True
            End If

            If TypeOf m Is ChoiceRowModel AndAlso Not TypeOf m Is RadioRowModel Then
                Dim factor As Double = Math.Max(0.5, ReadMetric("Metric.Factor", 1.0))
                If ScaledChoiceMinWidth(factor) > shortMax Then
                    Return False
                End If
            End If

            ' Stacked row: editor desired width must be at most ShortEditorMax
            ApplyTemplate()
            Dim editorHost As FrameworkElement = TryCast(GetTemplateChild("PART_Editor"), FrameworkElement)
            If editorHost IsNot Nothing Then
                editorHost.Measure(New Size(Double.PositiveInfinity, Double.PositiveInfinity))
                If editorHost.DesiredSize.Width > shortMax Then
                    Return False
                End If
            End If

            Return True
        End Function

        Private _lastWidth As Double = Double.NaN
        Private _lastCapLimit As Double = Double.NaN
        Private _lastCapMin As Double = Double.NaN
        Private _lastChoiceMin As Double = Double.NaN

        Protected Overrides Function MeasureOverride(constraint As Size) As Size
            Dim m As RowModel = Model
            Dim factor As Double = Math.Max(0.5, ReadMetric("Metric.Factor", 1.0))
            Dim capLimit As Double = GetCaptionLimit(Me)
            Dim isDropdown As Boolean = (TypeOf m Is ChoiceRowModel AndAlso Not TypeOf m Is RadioRowModel)
            Dim scaledCapMin As Double = ScaledCaptionMinWidth(factor)
            Dim scaledChoiceMin As Double = If(isDropdown, ScaledChoiceMinWidth(factor), 0.0)
            Dim targetChoiceMin As Double = scaledChoiceMin
            If targetChoiceMin > 0.0 AndAlso Not Double.IsInfinity(constraint.Width) Then
                targetChoiceMin = Math.Min(targetChoiceMin, Math.Max(0.0, constraint.Width))
            End If
            If Not SameDouble(targetChoiceMin, EffectiveChoiceMinWidth) Then
                SetValue(EffectiveChoiceMinWidthPropertyKey, targetChoiceMin)
            End If

            If m IsNot Nothing AndAlso m.Arrangement = RowArrangement.Stacked AndAlso m.HasCaption Then
                If Double.IsInfinity(constraint.Width) Then
                    If IsNarrow Then SetValue(IsNarrowPropertyKey, False)
                    SetCaptionColumnBounds(scaledCapMin, capLimit)
                Else
                    ' A choice or shortcut editor cannot wrap its text, and its width follows the value shown, so
                    ' these rows are judged on every pass. Nothing read here depends on IsNarrow: no layout loop.
                    Dim isFixedEditor As Boolean = isDropdown OrElse TypeOf m Is ShortcutRowModel
                    Dim inputsChanged As Boolean = Double.IsNaN(_lastWidth) OrElse
                                                   Math.Abs(constraint.Width - _lastWidth) > 0.5 OrElse
                                                   Not SameDouble(_lastCapLimit, capLimit) OrElse
                                                   Not SameDouble(_lastCapMin, scaledCapMin) OrElse
                                                   Not SameDouble(_lastChoiceMin, targetChoiceMin)
                    If isFixedEditor OrElse inputsChanged Then
                        _lastWidth = constraint.Width
                        _lastCapLimit = capLimit
                        _lastCapMin = scaledCapMin
                        _lastChoiceMin = targetChoiceMin
                        Dim roomForCapMin As Boolean = scaledCapMin > 0.0 AndAlso constraint.Width >= scaledCapMin * 2.0
                        Dim gap As Double = ReadMetric("Metric.Gap", 8.0)
                        Dim textSize As Double = ReadMetric("Metric.Text", 12.0)
                        Dim capDesired As Double = MeasureSingleLineWidth(m.PlainCaption, textSize)
                        Dim effectiveLimit As Double = If(roomForCapMin AndAlso Not Double.IsInfinity(capLimit) AndAlso capLimit > 0.0,
                                                          Math.Max(capLimit, scaledCapMin),
                                                          capLimit)
                        If Not Double.IsInfinity(effectiveLimit) AndAlso effectiveLimit > 0.0 Then
                            capDesired = Math.Min(capDesired, effectiveLimit)
                        End If
                        If roomForCapMin Then
                            capDesired = Math.Max(capDesired, scaledCapMin)
                        End If
                        Dim editorMin As Double = 80.0 * factor
                        If isFixedEditor Then
                            ' The caption column is shared by the group, so another row may make it wider than this
                            ' caption: 40% of the row (within the limit) until a layout has shown its real width.
                            If Not Double.IsInfinity(effectiveLimit) AndAlso effectiveLimit > 0.0 Then
                                capDesired = Math.Max(capDesired, Math.Min(effectiveLimit, constraint.Width * 0.4))
                            End If
                            Dim column As ColumnDefinition = TryCast(GetTemplateChild("PART_CaptionCol"), ColumnDefinition)
                            If column IsNot Nothing Then capDesired = Math.Max(capDesired, column.ActualWidth)
                            gap = ReadMetric("Metric.Gutter", gap)
                            editorMin = Math.Max(editorMin, MeasureEditorLineWidth())
                            If isDropdown Then editorMin = Math.Max(editorMin, targetChoiceMin)
                        End If
                        Dim narrow As Boolean = constraint.Width < (capDesired + gap + editorMin)
                        If narrow <> IsNarrow Then
                            SetValue(IsNarrowPropertyKey, narrow)
                        End If
                        Dim targetCapMin As Double = If(roomForCapMin AndAlso Not narrow, scaledCapMin, 0.0)
                        SetCaptionColumnBounds(targetCapMin, capLimit)
                    End If
                End If
            Else
                If IsNarrow Then SetValue(IsNarrowPropertyKey, False)
                SetCaptionColumnBounds(0.0, capLimit)
            End If
            Return MyBase.MeasureOverride(constraint)
        End Function

        Private Function ScaledCaptionMinWidth(factor As Double) As Double
            Dim raw As Double = GetCaptionMinWidth(Me)
            If Not Double.IsFinite(raw) OrElse raw <= 0.0 Then Return 0.0
            Return raw * factor
        End Function

        Private Function ScaledChoiceMinWidth(factor As Double) As Double
            Dim raw As Double = GetChoiceMinWidth(Me)
            If Not Double.IsFinite(raw) OrElse raw <= 0.0 Then Return 0.0
            Dim maxChoice As Double = ReadMetric("Metric.PathMaxWidth", 420.0 * factor)
            Return Math.Min(raw * factor, maxChoice)
        End Function

        Private Sub SetCaptionColumnBounds(targetCapMin As Double, capLimit As Double)
            Dim targetCapLimit As Double = If(Not Double.IsInfinity(capLimit) AndAlso capLimit > 0.0 AndAlso targetCapMin > capLimit,
                                              targetCapMin,
                                              capLimit)
            If Not SameDouble(targetCapMin, EffectiveCaptionMinWidth) Then
                SetValue(EffectiveCaptionMinWidthPropertyKey, targetCapMin)
            End If
            If Not SameDouble(targetCapLimit, EffectiveCaptionLimit) Then
                SetValue(EffectiveCaptionLimitPropertyKey, targetCapLimit)
            End If
        End Sub

        Private Shared Function SameDouble(a As Double, b As Double) As Boolean
            If Double.IsNaN(a) AndAlso Double.IsNaN(b) Then Return True
            If Double.IsPositiveInfinity(a) AndAlso Double.IsPositiveInfinity(b) Then Return True
            If Double.IsNegativeInfinity(a) AndAlso Double.IsNegativeInfinity(b) Then Return True
            If Double.IsNaN(a) OrElse Double.IsNaN(b) OrElse Double.IsInfinity(a) OrElse Double.IsInfinity(b) Then Return False
            Return Math.Abs(a - b) <= 0.05
        End Function

        ''' <summary>The width the editor asks for on one line, with what stands beside it.</summary>
        Private Function MeasureEditorLineWidth() As Double
            ApplyTemplate()
            Dim line As RowLinePanel = TryCast(GetTemplateChild("PART_EditorLine"), RowLinePanel)
            If line Is Nothing Then Return 0.0
            Dim unbounded As New Size(Double.PositiveInfinity, Double.PositiveInfinity)
            Dim width As Double = 0.0
            For Each child As UIElement In line.Children
                child.Measure(unbounded)
                width += child.DesiredSize.Width
                ' The probe must not stay as the child's layout: the line measures it again with its real room.
                child.InvalidateMeasure()
            Next
            line.InvalidateMeasure()
            Return width
        End Function

        Private Shared Sub OnModelChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim row As SettingRow = TryCast(d, SettingRow)
            If row Is Nothing Then Return
            row.DataContext = e.NewValue
            row._lastWidth = Double.NaN
            row._lastCapLimit = Double.NaN
            row._lastCapMin = Double.NaN
            row._lastChoiceMin = Double.NaN
        End Sub

        Private Function ReadMetric(key As String, fallback As Double) As Double
            Dim res As Object = TryFindResource(key)
            If TypeOf res Is Double Then Return CDbl(res)
            If Application.Current IsNot Nothing Then
                res = Application.Current.TryFindResource(key)
                If TypeOf res Is Double Then Return CDbl(res)
            End If
            Return fallback
        End Function

        Private Function MeasureTextHeight(text As String, fontSize As Double, maxWidth As Double) As Double
            Dim tb As New TextBlock With {
                .Text = text,
                .FontSize = fontSize,
                .TextWrapping = TextWrapping.Wrap
            }
            If FontFamily IsNot Nothing Then tb.FontFamily = FontFamily
            tb.Measure(New Size(maxWidth, Double.PositiveInfinity))
            Return tb.DesiredSize.Height
        End Function

        Private Function MeasureSingleLineWidth(text As String, fontSize As Double) As Double
            If String.IsNullOrEmpty(text) Then Return 0.0
            Dim tb As New TextBlock With {
                .Text = text,
                .FontSize = fontSize,
                .TextWrapping = TextWrapping.NoWrap
            }
            If FontFamily IsNot Nothing Then tb.FontFamily = FontFamily
            tb.Measure(New Size(Double.PositiveInfinity, Double.PositiveInfinity))
            Return tb.DesiredSize.Width
        End Function

    End Class

End Namespace
