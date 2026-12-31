Imports System.Reflection
Imports System.Windows

Namespace Theme

    Public NotInheritable Class MetricResources

        Private Shared ReadOnly SpacingSteps As Double() = {2.0, 4.0, 6.0, 8.0, 12.0, 16.0, 24.0}

        Private Sub New()
        End Sub

        ''' <summary>One Double per Double member of KitMetrics under "Metric.&lt;member&gt;", plus the composed
        ''' values.</summary>
        Public Shared Function Build(metrics As Global.Sza.UiKit.Host.KitMetrics) As ResourceDictionary
            If metrics Is Nothing Then Throw New ArgumentNullException(NameOf(metrics))
            Dim dict As New ResourceDictionary()

            For Each prop As PropertyInfo In GetType(Global.Sza.UiKit.Host.KitMetrics).GetProperties(BindingFlags.Public Or BindingFlags.Instance)
                If prop.PropertyType IsNot GetType(Double) Then Continue For
                Dim raw As Double = CDbl(prop.GetValue(metrics))
                Dim value As Double
                If String.Equals(prop.Name, NameOf(Global.Sza.UiKit.Host.KitMetrics.Factor), StringComparison.Ordinal) OrElse
                   String.Equals(prop.Name, NameOf(Global.Sza.UiKit.Host.KitMetrics.TextScaleFactor), StringComparison.Ordinal) Then
                    value = raw
                ElseIf String.Equals(prop.Name, NameOf(Global.Sza.UiKit.Host.KitMetrics.Border), StringComparison.Ordinal) Then
                    value = Math.Max(1.0, RoundHalf(raw))
                Else
                    value = RoundHalf(raw)
                End If
                dict(Key(prop.Name)) = value
            Next

            Dim borderVal As Double = Math.Max(1.0, RoundHalf(metrics.Border))
            Dim hair2Val As Double = RoundHalf(metrics.Hair2)
            Dim padX As Double = RoundHalf(metrics.ButtonPadX)
            Dim radiusVal As Double = RoundHalf(metrics.Radius)
            Dim factor As Double = If(metrics.Factor > 0.0, metrics.Factor, 1.0)

            dict(Key("BorderThickness")) = New Thickness(borderVal)
            dict(Key("BorderThickness.Top")) = New Thickness(0.0, borderVal, 0.0, 0.0)
            dict(Key("BorderThickness.Bottom")) = New Thickness(0.0, 0.0, 0.0, borderVal)
            dict(Key("BorderThickness.Left")) = New Thickness(borderVal, 0.0, 0.0, 0.0)
            dict(Key("BorderThickness.Right")) = New Thickness(0.0, 0.0, borderVal, 0.0)
            dict(Key("BorderThickness.LeftBottom")) = New Thickness(borderVal, 0.0, 0.0, borderVal)
            dict(Key("BorderThickness.TopBottom")) = New Thickness(0.0, borderVal, 0.0, borderVal)
            ' Raised by its top rule so a header directly under a page header does not double the hairline already there.
            dict(Key("GroupHeaderMargin")) = New Thickness(0.0, -borderVal, 0.0, 0.0)
            dict(Key("ButtonPadding")) = New Thickness(padX, 0.0, padX, 0.0)
            dict(Key("TipPadding")) = New Thickness(RoundHalf(metrics.TipPadX), RoundHalf(metrics.TipPadY),
                                                    RoundHalf(metrics.TipPadX), RoundHalf(metrics.TipPadY))
            dict(Key("CornerRadius")) = New CornerRadius(radiusVal)
            dict(Key("FocusRectMargin")) = New Thickness(hair2Val, borderVal, hair2Val, borderVal)
            dict(Key("FocusMarkMargin")) = New Thickness(hair2Val)
            ' The gap around the frame of a rail row that is drawn as a button (a Jump row).
            dict(Key("RailButtonMargin")) = New Thickness(RoundHalf(metrics.RailInset), RoundHalf(metrics.Hair2),
                                                          RoundHalf(metrics.RailInset), RoundHalf(metrics.Hair2))
            ' Inner margin applied to PART_RowContent on a Jump row so wrapped captions and badges stay inside PART_JumpFrame.
            Dim railContentX As Double = RoundHalf(metrics.RailInset) + borderVal
            Dim railContentY As Double = RoundHalf(metrics.Hair2) + borderVal + RoundHalf(metrics.Hair2)
            dict(Key("RailButtonContentMargin")) = New Thickness(railContentX, railContentY, railContentX, railContentY)
            ' Vertical breathing room and end-side gap for page header subtitles (inline and wrapped below)
            ' and bottom viewport/content inset for scrollable settings pages.
            Dim groupGapVal As Double = RoundHalf(metrics.GroupGap)
            Dim gapVal As Double = RoundHalf(metrics.Gap)
            Dim gutterVal As Double = RoundHalf(metrics.Gutter)
            dict(Key("PurposeInlineMargin")) = New Thickness(0.0, groupGapVal, gapVal, groupGapVal)
            dict(Key("PurposeBelowMargin")) = New Thickness(0.0, hair2Val, 0.0, groupGapVal)
            dict(Key("ScrollBodyPadding")) = New Thickness(0.0, 0.0, 0.0, groupGapVal)
            dict(Key("PageBottomPadding")) = New Thickness(0.0, 0.0, 0.0, gutterVal)

            For i As Integer = 0 To SpacingSteps.Length - 1
                dict(Key("Sp" & (i + 1).ToString(Globalization.CultureInfo.InvariantCulture))) = RoundHalf(SpacingSteps(i) * factor)
            Next

            Return dict
        End Function

        Public Shared Function Key(member As String) As String
            Return "Metric." & member
        End Function

        Private Shared Function RoundHalf(value As Double) As Double
            Return Math.Round(value * 2.0, MidpointRounding.AwayFromZero) / 2.0
        End Function

    End Class

End Namespace
