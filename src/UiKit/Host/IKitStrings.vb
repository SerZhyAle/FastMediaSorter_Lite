Namespace Host

    Public Interface IKitStrings
        ReadOnly Property Search As String
        ReadOnly Property Help As String
        ReadOnly Property More As String
        ReadOnly Property Loading As String
        ReadOnly Property Close As String
        ReadOnly Property Cancel As String
        ReadOnly Property Ok As String
        ReadOnly Property Apply As String
        ReadOnly Property Retry As String
        ReadOnly Property Reset As String
        ReadOnly Property ExpandAll As String
        ReadOnly Property CollapseAll As String
        ReadOnly Property Browse As String
        ReadOnly Property Copy As String
        ReadOnly Property Columns As String
        ReadOnly Property NothingFound As String
        ReadOnly Property OpensWindow As String
        ReadOnly Property Pending As String
        ReadOnly Property CommandFailed As String
        ReadOnly Property PageHelpTip As String
        ReadOnly Property SearchPrompt As String
        ReadOnly Property ClearSearch As String
        ReadOnly Property NavigationName As String
        Function OpensWindowTip(windowTitle As String) As String
        ReadOnly Property OptionalStep As String
        ReadOnly Property ChangeShortcut As String
        ReadOnly Property PressChord As String
        ReadOnly Property SecretSet As String
        ReadOnly Property Clear As String
        ReadOnly Property OpenInExplorer As String
        ReadOnly Property PathNotFound As String
        ReadOnly Property ValueNotUnderstood As String
        ReadOnly Property RevertDraft As String
        ReadOnly Property StateOff As String
        ReadOnly Property StateBroken As String
        ReadOnly Property StateRestricted As String
        ReadOnly Property Refresh As String
        ReadOnly Property Filter As String
        Function SelectedCount(selected As Integer, total As Integer) As String
        ReadOnly Property NothingSelected As String
        Function SelectedItems(count As Integer) As String
        ReadOnly Property LoadFailed As String
        ReadOnly Property DetailsPane As String
        ReadOnly Property ViewDetails As String
        ReadOnly Property ViewCompact As String
        ReadOnly Property ViewTiles As String
        ReadOnly Property Save As String
        ReadOnly Property Back As String
        ReadOnly Property [Next] As String
        ReadOnly Property Finish As String
        ReadOnly Property Skip As String
        Function StepOf(index As Integer, count As Integer) As String
        ReadOnly Property SaveToFile As String
        ReadOnly Property Checking As String
        ReadOnly Property SecretRepeat As String
        ReadOnly Property SecretMismatch As String
        Function SecretTooShort(minLength As Integer) As String
        Function ExpiresIn(remaining As String) As String
        ReadOnly Property Copied As String
    End Interface

End Namespace
