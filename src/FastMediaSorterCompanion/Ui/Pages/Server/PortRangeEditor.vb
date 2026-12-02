Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports Fms.UiKit.Model

''' <summary>Third-party port range value for `exchange.ports.range` (FMSWIN-0393 stage 15-C, decision S-10).</summary>
Friend Structure PortRange
    Implements IEquatable(Of PortRange)

    Public ReadOnly Low As Integer
    Public ReadOnly High As Integer

    Public Sub New(low As Integer, high As Integer)
        Me.Low = low
        Me.High = high
    End Sub

    Public Overloads Function Equals(other As PortRange) As Boolean Implements IEquatable(Of PortRange).Equals
        Return Low = other.Low AndAlso High = other.High
    End Function

    Public Overrides Function Equals(obj As Object) As Boolean
        Return TypeOf obj Is PortRange AndAlso Equals(DirectCast(obj, PortRange))
    End Function

    Public Overrides Function GetHashCode() As Integer
        Return (Low * 397) Xor High
    End Function

    Public Shared Operator =(a As PortRange, b As PortRange) As Boolean
        Return a.Equals(b)
    End Operator

    Public Shared Operator <>(a As PortRange, b As PortRange) As Boolean
        Return Not a.Equals(b)
    End Operator
End Structure

''' <summary>Composite two-number editor for `exchange.ports.range` (FMSWIN-0393 stage 15-C). Uses kit resource tokens only.</summary>
Friend NotInheritable Class PortRangeEditor
    Private Sub New()
    End Sub

    Friend Shared Function CreateSetting(s As ServerAdminContext) As CustomValueSetting(Of PortRange)
        Return New CustomValueSetting(Of PortRange)("exchange.ports.range", ExchangeAdminText.RangeLabel()) With {
            .Description = ExchangeAdminText.RangeNote(),
            .Apply = ApplyMode.Draft,
            .DraftSet = "network",
            .Read = Function() If(s.InvalidRangeOverride.HasValue, s.InvalidRangeOverride.Value, New PortRange(s.Network.BaselineRangeLow, s.Network.BaselineRangeHigh)),
            .DefaultValue = Function() New PortRange(40000, 40100),
            .Validate = Function(v) ExchangeNetworkSettings.ValidateRange(v.Low, v.High, s.Network.BaselinePort),
            .Availability = Function() s.Row("exchange.ports.range"),
            .Scenes = New ProbeSceneSpec() {New ProbeSceneSpec("default", Nothing), New ProbeSceneSpec("invalid", Nothing)},
            .Create = Function(slot)
                          Dim panel As New System.Windows.Controls.StackPanel With {
                              .Orientation = System.Windows.Controls.Orientation.Horizontal,
                              .VerticalAlignment = System.Windows.VerticalAlignment.Center
                          }

                          Dim lblFrom As New System.Windows.Controls.TextBlock With {
                              .Text = ExchangeAdminText.RangeFrom(),
                              .VerticalAlignment = System.Windows.VerticalAlignment.Center
                          }
                          lblFrom.SetResourceReference(System.Windows.FrameworkElement.StyleProperty, "Kit.UnitText")

                          Dim gap1 As New System.Windows.Controls.Border With {.IsHitTestVisible = False}
                          gap1.SetResourceReference(System.Windows.FrameworkElement.WidthProperty, "Metric.Gap")

                          Dim txtLow As New System.Windows.Controls.TextBox With {
                              .MaxLength = 5,
                              .FlowDirection = System.Windows.FlowDirection.LeftToRight
                          }
                          txtLow.SetResourceReference(System.Windows.FrameworkElement.StyleProperty, "Kit.TextBox")
                          txtLow.SetResourceReference(System.Windows.FrameworkElement.WidthProperty, "Metric.NumberWidth")
                          System.Windows.Automation.AutomationProperties.SetAutomationId(txtLow, "exchange.ports.range.low")
                          System.Windows.Automation.AutomationProperties.SetName(txtLow, ExchangeAdminText.RangeFrom())

                          Dim gap2 As New System.Windows.Controls.Border With {.IsHitTestVisible = False}
                          gap2.SetResourceReference(System.Windows.FrameworkElement.WidthProperty, "Metric.Gap")

                          Dim lblTo As New System.Windows.Controls.TextBlock With {
                              .Text = ExchangeAdminText.RangeTo(),
                              .VerticalAlignment = System.Windows.VerticalAlignment.Center
                          }
                          lblTo.SetResourceReference(System.Windows.FrameworkElement.StyleProperty, "Kit.UnitText")

                          Dim gap3 As New System.Windows.Controls.Border With {.IsHitTestVisible = False}
                          gap3.SetResourceReference(System.Windows.FrameworkElement.WidthProperty, "Metric.Gap")

                          Dim txtHigh As New System.Windows.Controls.TextBox With {
                              .MaxLength = 5,
                              .FlowDirection = System.Windows.FlowDirection.LeftToRight
                          }
                          txtHigh.SetResourceReference(System.Windows.FrameworkElement.StyleProperty, "Kit.TextBox")
                          txtHigh.SetResourceReference(System.Windows.FrameworkElement.WidthProperty, "Metric.NumberWidth")
                          System.Windows.Automation.AutomationProperties.SetAutomationId(txtHigh, "exchange.ports.range.high")
                          System.Windows.Automation.AutomationProperties.SetName(txtHigh, ExchangeAdminText.RangeTo())

                          Dim syncing As Boolean = False
                          Dim syncFromSlot As Action =
                              Sub()
                                  syncing = True
                                  Try
                                      Dim cur As PortRange = slot.Value
                                      txtLow.Text = cur.Low.ToString(CultureInfo.InvariantCulture)
                                      txtHigh.Text = cur.High.ToString(CultureInfo.InvariantCulture)
                                      txtLow.IsEnabled = slot.IsEnabled
                                      txtHigh.IsEnabled = slot.IsEnabled
                                  Finally
                                      syncing = False
                                  End Try
                              End Sub

                          Dim commitFromBoxes As Action =
                              Sub()
                                  If syncing Then Return
                                  Dim lo As Integer
                                  Dim hi As Integer
                                  If Not Integer.TryParse(txtLow.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, lo) Then lo = slot.Value.Low
                                  If Not Integer.TryParse(txtHigh.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, hi) Then hi = slot.Value.High
                                  slot.Commit(New PortRange(lo, hi))
                              End Sub

                          AddHandler txtLow.LostFocus, Sub(sender, e) commitFromBoxes()
                          AddHandler txtHigh.LostFocus, Sub(sender, e) commitFromBoxes()
                          AddHandler txtLow.KeyDown, Sub(sender, e)
                                                         If e.Key = System.Windows.Input.Key.Enter Then commitFromBoxes()
                                                     End Sub
                          AddHandler txtHigh.KeyDown, Sub(sender, e)
                                                          If e.Key = System.Windows.Input.Key.Enter Then commitFromBoxes()
                                                      End Sub
                          AddHandler slot.Changed, Sub(sender, e) syncFromSlot()

                          syncFromSlot()
                          panel.Children.Add(lblFrom)
                          panel.Children.Add(gap1)
                          panel.Children.Add(txtLow)
                          panel.Children.Add(gap2)
                          panel.Children.Add(lblTo)
                          panel.Children.Add(gap3)
                          panel.Children.Add(txtHigh)
                          Return panel
                      End Function}
    End Function
End Class
