Namespace Host

    ''' <summary>Optional additive strings for the handle between a list and its details pane. Hosts that do not
    ''' implement this interface fall back to <see cref="IKitStrings.DetailsPane"/>.</summary>
    Public Interface IKitDetailsStrings
        ReadOnly Property DetailsResizeName As String
    End Interface

End Namespace
