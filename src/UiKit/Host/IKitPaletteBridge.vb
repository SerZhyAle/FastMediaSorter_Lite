Namespace Host

    ''' <summary>Optional bridge for native WPF hosts to alias neutral kit theme keys onto host-specific
    ''' ResourceDictionary keys and populate host-specific extra resources during ThemeResources.Build.</summary>
    Public Interface IKitPaletteBridge
        ''' <summary>Optional map from host ResourceDictionary key (for example "WindowBackground") to a
        ''' KitPalette base or derived role name (for example "SurfaceWindow").</summary>
        Function PaletteKeyMap() As IReadOnlyDictionary(Of String, String)

        ''' <summary>Optional hook called after building the standard Theme.* and bridged entries so a host
        ''' can inject its own product-specific resources into the theme ResourceDictionary.</summary>
        Sub PopulateExtraResources(palette As KitPalette, target As System.Windows.ResourceDictionary)
    End Interface

End Namespace
