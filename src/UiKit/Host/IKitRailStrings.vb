Namespace Host

    ''' <summary>Optional additive strings for the shell rail resize handle. Hosts that do not implement
    ''' this interface fall back to <see cref="IKitStrings.NavigationName"/>.</summary>
    Public Interface IKitRailStrings
        ReadOnly Property RailResizeName As String
    End Interface

End Namespace
