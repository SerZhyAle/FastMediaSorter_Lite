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

        Private Shared ReadOnly IsNarrowPropertyKey As DependencyPropertyKey =
            DependencyProperty.RegisterReadOnly(NameOf(IsNarrow), GetType(Boolean), GetType(SettingRow),
                                                New FrameworkPropertyMetadata(False))

        Public Shared ReadOnly IsNarrowProperty As DependencyProperty = IsNarrowPropertyKey.DependencyProperty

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

        Protected Overrides Function MeasureOverride(constraint As Size) As Size
            Dim m As RowModel = Model
            If m IsNot Nothing AndAlso m.Arrangement = RowArrangement.Stacked AndAlso m.HasCaption AndAlso Not Double.IsInfinity(constraint.Width) Then
                If Double.IsNaN(_lastWidth) OrElse Math.Abs(constraint.Width - _lastWidth) > 0.5 Then
                    _lastWidth = constraint.Width
                    Dim capLimit As Double = GetCaptionLimit(Me)
                    Dim gap As Double = ReadMetric("Metric.Gap", 8.0)
                    Dim textSize As Double = ReadMetric("Metric.Text", 12.0)
                    Dim capDesired As Double = MeasureSingleLineWidth(m.PlainCaption, textSize)
                    If Not Double.IsInfinity(capLimit) AndAlso capLimit > 0.0 Then
                        capDesired = Math.Min(capDesired, capLimit)
                    End If
                    Dim editorMin As Double = 80.0 * ReadMetric("Metric.Factor", 1.0)
                    Dim narrow As Boolean = constraint.Width < (capDesired + gap + editorMin)
                    If narrow <> IsNarrow Then
                        SetValue(IsNarrowPropertyKey, narrow)
                    End If
                End If
            ElseIf IsNarrow Then
                SetValue(IsNarrowPropertyKey, False)
            End If
            Return MyBase.MeasureOverride(constraint)
        End Function

        Private Shared Sub OnModelChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim row As SettingRow = TryCast(d, SettingRow)
            If row Is Nothing Then Return
            row.DataContext = e.NewValue
            row._lastWidth = Double.NaN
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
