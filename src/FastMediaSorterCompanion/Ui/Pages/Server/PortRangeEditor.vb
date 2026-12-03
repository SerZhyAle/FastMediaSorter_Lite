Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports Fms.UiKit.Model

''' <summary>Composite two-number editor for `exchange.ports.range` (FMSWIN-0393 stage 15-C, FMSWIN-0529).</summary>
Friend NotInheritable Class PortRangeEditor
    Private Sub New()
    End Sub

    Friend Shared Function CreateSetting(s As ServerAdminContext) As NumberRangeSetting
        Return New NumberRangeSetting("exchange.ports.range", ExchangeAdminText.RangeLabel()) With {
            .Description = ExchangeAdminText.RangeNote(),
            .Minimum = ExchangeSettings.MinPort,
            .Maximum = ExchangeSettings.MaxPort,
            .Increment = 1,
            .LowLabel = ExchangeAdminText.RangeFrom(),
            .HighLabel = ExchangeAdminText.RangeTo(),
            .Apply = ApplyMode.Draft,
            .DraftSet = "network",
            .Read = Function() If(s.InvalidRangeOverride.HasValue, s.InvalidRangeOverride.Value, New NumberRange(s.Network.BaselineRangeLow, s.Network.BaselineRangeHigh)),
            .DefaultValue = Function() New NumberRange(40000, 40100),
            .Validate = Function(v) ExchangeNetworkSettings.ValidateRange(v.Low, v.High, s.Network.BaselinePort),
            .Availability = Function() s.Row("exchange.ports.range")}
    End Function
End Class
