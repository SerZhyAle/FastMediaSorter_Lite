Option Strict On

Imports Xunit

''' <summary>Tests that switch the process-wide language, or compare several localized
''' results, must not overlap other collections that can change Localization.CurrentCode.</summary>
<CollectionDefinition("LocalizationState", DisableParallelization:=True)>
Public NotInheritable Class LocalizationStateCollection
End Class

''' <summary>Tests that build an ExchangeKitClient replace the process-wide ExchangeHost.Current, which any other exchange
''' test may read at that moment (FMSWIN-1613), so they run alone.</summary>
<CollectionDefinition("Exchange device host", DisableParallelization:=True)>
Public NotInheritable Class ExchangeDeviceHostCollection
End Class
