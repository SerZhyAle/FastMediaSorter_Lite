Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Diagnostics
Imports System.Globalization
Imports System.Text.RegularExpressions
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Media
Imports Fms.UiKit.Host

Namespace Probe

    ''' <summary>Collects WPF data-binding and resource-lookup trace messages while it is alive.</summary>
    Friend NotInheritable Class BindingTrace
        Inherits TraceListener
        Implements IDisposable

        Private ReadOnly _messages As New List(Of String)()
        Private ReadOnly _seen As New HashSet(Of String)(StringComparer.Ordinal)
        Private ReadOnly _pending As New System.Text.StringBuilder()
        Private ReadOnly _prevDataLevel As SourceLevels
        Private ReadOnly _prevResourceLevel As SourceLevels
        Private _disposed As Boolean

        Private Sub New()
            PresentationTraceSources.Refresh()
            _prevDataLevel = PresentationTraceSources.DataBindingSource.Switch.Level
            _prevResourceLevel = PresentationTraceSources.ResourceDictionarySource.Switch.Level
            PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Warning
            PresentationTraceSources.ResourceDictionarySource.Switch.Level = SourceLevels.Warning
            PresentationTraceSources.DataBindingSource.Listeners.Add(Me)
            PresentationTraceSources.ResourceDictionarySource.Listeners.Add(Me)
        End Sub

        Friend Shared Function Begin() As BindingTrace
            Return New BindingTrace()
        End Function

        Friend ReadOnly Property Messages As IReadOnlyList(Of String)
            Get
                Return _messages
            End Get
        End Property

        Public Overrides Sub Write(message As String)
            If Not String.IsNullOrEmpty(message) Then
                _pending.Append(message)
            End If
        End Sub

        Public Overrides Sub WriteLine(message As String)
            If Not String.IsNullOrEmpty(message) Then
                _pending.Append(message)
            End If
            Dim full As String = _pending.ToString().Trim()
            _pending.Clear()
            Record(full)
        End Sub

        Private Sub Record(message As String)
            If String.IsNullOrWhiteSpace(message) Then Return
            Dim cleaned As String = message.Trim()
            If cleaned.StartsWith("System.Windows.", StringComparison.Ordinal) OrElse
               cleaned.IndexOf("Error:", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
               cleaned.IndexOf("Warning:", StringComparison.OrdinalIgnoreCase) >= 0 Then
                If _seen.Add(cleaned) Then
                    _messages.Add(cleaned)
                End If
            End If
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If Not _disposed Then
                _disposed = True
                If disposing Then
                    PresentationTraceSources.DataBindingSource.Listeners.Remove(Me)
                    PresentationTraceSources.ResourceDictionarySource.Listeners.Remove(Me)
                    PresentationTraceSources.DataBindingSource.Switch.Level = _prevDataLevel
                    PresentationTraceSources.ResourceDictionarySource.Switch.Level = _prevResourceLevel
                End If
            End If
            MyBase.Dispose(disposing)
        End Sub

    End Class

    Friend NotInheritable Class PrecisionRules

        Private Shared ReadOnly TargetNameRx As New Regex("target element is '[^']+'\s*\(Name='([^']+)'\)", RegexOptions.Compiled)
        Private Shared ReadOnly DeviceGridEpsilon As Double = 0.01

        Private Sub New()
        End Sub

        Friend Shared Sub TraceErrors(stage As ProbeStage, sink As ProbeSink)
            If stage.Trace Is Nothing Then Return
            For Each msg As String In stage.Trace.Messages
                Dim elemId As String = stage.PageId
                Dim m = TargetNameRx.Match(msg)
                If m.Success AndAlso Not String.IsNullOrEmpty(m.Groups(1).Value) Then
                    elemId = m.Groups(1).Value
                End If
                sink.Add(FaultCode.F10, elemId, msg)
            Next
        End Sub

        Friend Shared Sub OffGrid(stage As ProbeStage, walk As ProbeWalk, sink As ProbeSink, options As ProbeOptions)
            Dim d As Double = stage.Scene.Dpi
            Dim metrics As KitMetrics = stage.Host.Metrics()

            For Each e As ProbeElement In walk.Elements
                If (e.Allow And ProbeAllow.OffGrid) <> 0 Then Continue For
                If e.UnderRenderTransform Then Continue For

                Dim token As String = ProbeHint.GetSizeToken(e.Element)
                If Not String.IsNullOrEmpty(token) Then
                    CheckSizeToken(e, token, metrics, d, sink)
                End If

                Dim brd = TryCast(e.Element, Border)
                If brd IsNot Nothing AndAlso HasVisibleBrush(brd.BorderBrush) Then
                    Dim minUnit As Double = (1.0 / d) - DeviceGridEpsilon
                    Dim bt As Thickness = brd.BorderThickness
                    If (bt.Left > 0 AndAlso bt.Left < minUnit) OrElse
                       (bt.Top > 0 AndAlso bt.Top < minUnit) OrElse
                       (bt.Right > 0 AndAlso bt.Right < minUnit) OrElse
                       (bt.Bottom > 0 AndAlso bt.Bottom < minUnit) Then
                        sink.Add(FaultCode.F11, e, String.Format(CultureInfo.InvariantCulture,
                            "border thickness {0:0.###},{1:0.###},{2:0.###},{3:0.###} is thinner than 1 device pixel at D={4:0.##}",
                            bt.Left, bt.Top, bt.Right, bt.Bottom, d))
                    End If
                End If

                If Not e.HasOwnAutomationId AndAlso Not e.HasContent Then Continue For
                ' Check pixel grid alignment of Bounds edges at D
                Dim b As Rect = e.Bounds
                If Not IsOnDevicePixel(b.Left, d) OrElse Not IsOnDevicePixel(b.Top, d) OrElse
                   Not IsOnDevicePixel(b.Right, d) OrElse Not IsOnDevicePixel(b.Bottom, d) Then
                    sink.Add(FaultCode.F11, e, String.Format(CultureInfo.InvariantCulture,
                        "bounds {0:0.###},{1:0.###} {2:0.###}x{3:0.###} off device pixel grid at D={4:0.##}",
                        b.X, b.Y, b.Width, b.Height, d))
                End If
            Next
        End Sub

        Private Shared Sub CheckSizeToken(e As ProbeElement, token As String, metrics As KitMetrics, d As Double, sink As ProbeSink)
            Dim expected As Double
            Dim checkWidth As Boolean = False
            Select Case token
                Case "RowHeight" : expected = metrics.RowHeight
                Case "EditorRowHeight" : expected = metrics.EditorRowHeight
                Case "ControlHeight" : expected = metrics.ControlHeight
                Case "GroupHeaderHeight" : expected = metrics.GroupHeaderHeight
                Case "CheckSize" : expected = metrics.CheckSize : checkWidth = True
                Case "Glyph" : expected = metrics.Glyph : checkWidth = True
                Case "HeaderGlyph" : expected = metrics.HeaderGlyph : checkWidth = True
                Case Else
                    sink.Add(FaultCode.F11, e, "unknown size token " & token)
                    Return
            End Select

            ' Rounded as WPF layout rounding does it (half to even): 52.5 device pixels are laid out as 52.
            Dim rounded As Double = Math.Round(expected * d, MidpointRounding.ToEven) / d
            If Math.Abs(e.Element.ActualHeight - rounded) > DeviceGridEpsilon Then
                sink.Add(FaultCode.F11, e, String.Format(CultureInfo.InvariantCulture,
                    "size token {0} expects height {1:0.###}, got {2:0.###}",
                    token, rounded, e.Element.ActualHeight))
            End If
            If checkWidth AndAlso Math.Abs(e.Element.ActualWidth - rounded) > DeviceGridEpsilon Then
                sink.Add(FaultCode.F11, e, String.Format(CultureInfo.InvariantCulture,
                    "size token {0} expects width {1:0.###}, got {2:0.###}",
                    token, rounded, e.Element.ActualWidth))
            End If
        End Sub

        Private Shared Function IsOnDevicePixel(units As Double, d As Double) As Boolean
            Dim px As Double = units * d
            Return Math.Abs(px - Math.Round(px)) <= DeviceGridEpsilon
        End Function

        Private Shared Function HasVisibleBrush(brush As Brush) As Boolean
            If brush Is Nothing Then Return False
            Dim solid = TryCast(brush, SolidColorBrush)
            If solid IsNot Nothing AndAlso solid.Color.A = 0 Then Return False
            Return True
        End Function

    End Class

End Namespace
