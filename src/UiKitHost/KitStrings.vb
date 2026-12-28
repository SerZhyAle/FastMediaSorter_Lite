#If Not NETFRAMEWORK Then
Option Strict On

Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

''' <summary>Thin host adapter delegating all six kit string interfaces to <see cref="KitDefaultStrings"/>
''' while tracking the active <see cref="Localization.CurrentCode"/> dynamically.</summary>
Friend NotInheritable Class KitStrings
    Implements IKitStrings
    Implements IKitRailStrings
    Implements IKitDetailsStrings
    Implements IKitKeyTesterStrings
    Implements IKitResetStrings
    Implements IKitTransferStrings

    Private ReadOnly _defaults As New KitDefaultStrings(Function() Localization.CurrentCode)

    ' --- IKitStrings -----------------------------------------------------------------------

    Public ReadOnly Property Search As String Implements IKitStrings.Search
        Get
            Return _defaults.Search
        End Get
    End Property

    Public ReadOnly Property Help As String Implements IKitStrings.Help
        Get
            Return _defaults.Help
        End Get
    End Property

    Public ReadOnly Property More As String Implements IKitStrings.More
        Get
            Return _defaults.More
        End Get
    End Property

    Public ReadOnly Property Loading As String Implements IKitStrings.Loading
        Get
            Return _defaults.Loading
        End Get
    End Property

    Public ReadOnly Property Close As String Implements IKitStrings.Close
        Get
            Return _defaults.Close
        End Get
    End Property

    Public ReadOnly Property Cancel As String Implements IKitStrings.Cancel
        Get
            Return _defaults.Cancel
        End Get
    End Property

    Public ReadOnly Property Ok As String Implements IKitStrings.Ok
        Get
            Return _defaults.Ok
        End Get
    End Property

    Public ReadOnly Property Apply As String Implements IKitStrings.Apply
        Get
            Return _defaults.Apply
        End Get
    End Property

    Public ReadOnly Property Retry As String Implements IKitStrings.Retry
        Get
            Return _defaults.Retry
        End Get
    End Property

    Public ReadOnly Property Reset As String Implements IKitStrings.Reset
        Get
            Return _defaults.Reset
        End Get
    End Property

    Public ReadOnly Property ExpandAll As String Implements IKitStrings.ExpandAll
        Get
            Return _defaults.ExpandAll
        End Get
    End Property

    Public ReadOnly Property CollapseAll As String Implements IKitStrings.CollapseAll
        Get
            Return _defaults.CollapseAll
        End Get
    End Property

    Public ReadOnly Property Browse As String Implements IKitStrings.Browse
        Get
            Return _defaults.Browse
        End Get
    End Property

    Public ReadOnly Property Copy As String Implements IKitStrings.Copy
        Get
            Return _defaults.Copy
        End Get
    End Property

    Public ReadOnly Property Columns As String Implements IKitStrings.Columns
        Get
            Return _defaults.Columns
        End Get
    End Property

    Public ReadOnly Property NothingFound As String Implements IKitStrings.NothingFound
        Get
            Return _defaults.NothingFound
        End Get
    End Property

    Public ReadOnly Property OpensWindow As String Implements IKitStrings.OpensWindow
        Get
            Return _defaults.OpensWindow
        End Get
    End Property

    Public ReadOnly Property Pending As String Implements IKitStrings.Pending
        Get
            Return _defaults.Pending
        End Get
    End Property

    Public ReadOnly Property CommandFailed As String Implements IKitStrings.CommandFailed
        Get
            Return _defaults.CommandFailed
        End Get
    End Property

    Public ReadOnly Property PageHelpTip As String Implements IKitStrings.PageHelpTip
        Get
            Return _defaults.PageHelpTip
        End Get
    End Property

    Public ReadOnly Property SearchPrompt As String Implements IKitStrings.SearchPrompt
        Get
            Return _defaults.SearchPrompt
        End Get
    End Property

    Public ReadOnly Property ClearSearch As String Implements IKitStrings.ClearSearch
        Get
            Return _defaults.ClearSearch
        End Get
    End Property

    Public ReadOnly Property NavigationName As String Implements IKitStrings.NavigationName
        Get
            Return _defaults.NavigationName
        End Get
    End Property

    Public Function OpensWindowTip(windowTitle As String) As String Implements IKitStrings.OpensWindowTip
        Return _defaults.OpensWindowTip(windowTitle)
    End Function

    Public ReadOnly Property OptionalStep As String Implements IKitStrings.OptionalStep
        Get
            Return _defaults.OptionalStep
        End Get
    End Property

    Public ReadOnly Property ChangeShortcut As String Implements IKitStrings.ChangeShortcut
        Get
            Return _defaults.ChangeShortcut
        End Get
    End Property

    Public ReadOnly Property PressChord As String Implements IKitStrings.PressChord
        Get
            Return _defaults.PressChord
        End Get
    End Property

    Public ReadOnly Property SecretSet As String Implements IKitStrings.SecretSet
        Get
            Return _defaults.SecretSet
        End Get
    End Property

    Public ReadOnly Property Clear As String Implements IKitStrings.Clear
        Get
            Return _defaults.Clear
        End Get
    End Property

    Public ReadOnly Property OpenInExplorer As String Implements IKitStrings.OpenInExplorer
        Get
            Return _defaults.OpenInExplorer
        End Get
    End Property

    Public ReadOnly Property PathNotFound As String Implements IKitStrings.PathNotFound
        Get
            Return _defaults.PathNotFound
        End Get
    End Property

    Public ReadOnly Property ValueNotUnderstood As String Implements IKitStrings.ValueNotUnderstood
        Get
            Return _defaults.ValueNotUnderstood
        End Get
    End Property

    Public ReadOnly Property RevertDraft As String Implements IKitStrings.RevertDraft
        Get
            Return _defaults.RevertDraft
        End Get
    End Property

    Public ReadOnly Property StateOff As String Implements IKitStrings.StateOff
        Get
            Return _defaults.StateOff
        End Get
    End Property

    Public ReadOnly Property StateBroken As String Implements IKitStrings.StateBroken
        Get
            Return _defaults.StateBroken
        End Get
    End Property

    Public ReadOnly Property StateRestricted As String Implements IKitStrings.StateRestricted
        Get
            Return _defaults.StateRestricted
        End Get
    End Property

    Public ReadOnly Property Refresh As String Implements IKitStrings.Refresh
        Get
            Return _defaults.Refresh
        End Get
    End Property

    Public ReadOnly Property Filter As String Implements IKitStrings.Filter
        Get
            Return _defaults.Filter
        End Get
    End Property

    Public Function SelectedCount(selected As Integer, total As Integer) As String Implements IKitStrings.SelectedCount
        Return _defaults.SelectedCount(selected, total)
    End Function

    Public ReadOnly Property NothingSelected As String Implements IKitStrings.NothingSelected
        Get
            Return _defaults.NothingSelected
        End Get
    End Property

    Public Function SelectedItems(count As Integer) As String Implements IKitStrings.SelectedItems
        Return _defaults.SelectedItems(count)
    End Function

    Public ReadOnly Property LoadFailed As String Implements IKitStrings.LoadFailed
        Get
            Return _defaults.LoadFailed
        End Get
    End Property

    Public ReadOnly Property DetailsPane As String Implements IKitStrings.DetailsPane
        Get
            Return _defaults.DetailsPane
        End Get
    End Property

    Public ReadOnly Property ViewDetails As String Implements IKitStrings.ViewDetails
        Get
            Return _defaults.ViewDetails
        End Get
    End Property

    Public ReadOnly Property ViewCompact As String Implements IKitStrings.ViewCompact
        Get
            Return _defaults.ViewCompact
        End Get
    End Property

    Public ReadOnly Property ViewTiles As String Implements IKitStrings.ViewTiles
        Get
            Return _defaults.ViewTiles
        End Get
    End Property

    Public ReadOnly Property Save As String Implements IKitStrings.Save
        Get
            Return _defaults.Save
        End Get
    End Property

    Public ReadOnly Property Back As String Implements IKitStrings.Back
        Get
            Return _defaults.Back
        End Get
    End Property

    Public ReadOnly Property [Next] As String Implements IKitStrings.[Next]
        Get
            Return _defaults.[Next]
        End Get
    End Property

    Public ReadOnly Property Finish As String Implements IKitStrings.Finish
        Get
            Return _defaults.Finish
        End Get
    End Property

    Public ReadOnly Property Skip As String Implements IKitStrings.Skip
        Get
            Return _defaults.Skip
        End Get
    End Property

    Public Function StepOf(index As Integer, count As Integer) As String Implements IKitStrings.StepOf
        Return _defaults.StepOf(index, count)
    End Function

    Public ReadOnly Property SaveToFile As String Implements IKitStrings.SaveToFile
        Get
            Return _defaults.SaveToFile
        End Get
    End Property

    Public ReadOnly Property Checking As String Implements IKitStrings.Checking
        Get
            Return _defaults.Checking
        End Get
    End Property

    Public ReadOnly Property SecretRepeat As String Implements IKitStrings.SecretRepeat
        Get
            Return _defaults.SecretRepeat
        End Get
    End Property

    Public ReadOnly Property SecretMismatch As String Implements IKitStrings.SecretMismatch
        Get
            Return _defaults.SecretMismatch
        End Get
    End Property

    Public Function SecretTooShort(minLength As Integer) As String Implements IKitStrings.SecretTooShort
        Return _defaults.SecretTooShort(minLength)
    End Function

    Public Function ExpiresIn(remaining As String) As String Implements IKitStrings.ExpiresIn
        Return _defaults.ExpiresIn(remaining)
    End Function

    Public ReadOnly Property Copied As String Implements IKitStrings.Copied
        Get
            Return _defaults.Copied
        End Get
    End Property

    ' --- IKitRailStrings -------------------------------------------------------------------

    Public ReadOnly Property RailResizeName As String Implements IKitRailStrings.RailResizeName
        Get
            Return _defaults.RailResizeName
        End Get
    End Property

    ' --- IKitDetailsStrings ----------------------------------------------------------------

    Public ReadOnly Property DetailsResizeName As String Implements IKitDetailsStrings.DetailsResizeName
        Get
            Return _defaults.DetailsResizeName
        End Get
    End Property

    ' --- IKitKeyTesterStrings --------------------------------------------------------------

    Public ReadOnly Property TesterPrompt As String Implements IKitKeyTesterStrings.TesterPrompt
        Get
            Return _defaults.TesterPrompt
        End Get
    End Property

    Public Function TesterNothing(key As String) As String Implements IKitKeyTesterStrings.TesterNothing
        Return _defaults.TesterNothing(key)
    End Function

    Public ReadOnly Property TesterUnreadable As String Implements IKitKeyTesterStrings.TesterUnreadable
        Get
            Return _defaults.TesterUnreadable
        End Get
    End Property

    ' --- IKitResetStrings ------------------------------------------------------------------

    Public ReadOnly Property ResetPage As String Implements IKitResetStrings.ResetPage
        Get
            Return _defaults.ResetPage
        End Get
    End Property

    Public ReadOnly Property UndoReset As String Implements IKitResetStrings.UndoReset
        Get
            Return _defaults.UndoReset
        End Get
    End Property

    Public Function ResetQuestion(count As Integer) As String Implements IKitResetStrings.ResetQuestion
        Return _defaults.ResetQuestion(count)
    End Function

    Public Function ResetChange(caption As String, current As String, target As String) As String Implements IKitResetStrings.ResetChange
        Return _defaults.ResetChange(caption, current, target)
    End Function

    Public ReadOnly Property ResetNothing As String Implements IKitResetStrings.ResetNothing
        Get
            Return _defaults.ResetNothing
        End Get
    End Property

    Public Function ResetDone(count As Integer) As String Implements IKitResetStrings.ResetDone
        Return _defaults.ResetDone(count)
    End Function

    Public Function UndoDone(restored As Integer, total As Integer) As String Implements IKitResetStrings.UndoDone
        Return _defaults.UndoDone(restored, total)
    End Function

    Public ReadOnly Property ValueOn As String Implements IKitResetStrings.ValueOn
        Get
            Return _defaults.ValueOn
        End Get
    End Property

    Public ReadOnly Property ValueOff As String Implements IKitResetStrings.ValueOff
        Get
            Return _defaults.ValueOff
        End Get
    End Property

    Public ReadOnly Property ValueEmpty As String Implements IKitResetStrings.ValueEmpty
        Get
            Return _defaults.ValueEmpty
        End Get
    End Property

    ' --- IKitTransferStrings ---------------------------------------------------------------

    Public ReadOnly Property ExportCaption As String Implements IKitTransferStrings.ExportCaption
        Get
            Return _defaults.ExportCaption
        End Get
    End Property

    Public ReadOnly Property ImportCaption As String Implements IKitTransferStrings.ImportCaption
        Get
            Return _defaults.ImportCaption
        End Get
    End Property

    Public ReadOnly Property UndoImportCaption As String Implements IKitTransferStrings.UndoImportCaption
        Get
            Return _defaults.UndoImportCaption
        End Get
    End Property

    Public ReadOnly Property ExportTitle As String Implements IKitTransferStrings.ExportTitle
        Get
            Return _defaults.ExportTitle
        End Get
    End Property

    Public ReadOnly Property ExportSubject As String Implements IKitTransferStrings.ExportSubject
        Get
            Return _defaults.ExportSubject
        End Get
    End Property

    Public ReadOnly Property ExportNothing As String Implements IKitTransferStrings.ExportNothing
        Get
            Return _defaults.ExportNothing
        End Get
    End Property

    Public Function ExportDone(count As Integer) As String Implements IKitTransferStrings.ExportDone
        Return _defaults.ExportDone(count)
    End Function

    Public ReadOnly Property ExportFailed As String Implements IKitTransferStrings.ExportFailed
        Get
            Return _defaults.ExportFailed
        End Get
    End Property

    Public ReadOnly Property ImportPickTitle As String Implements IKitTransferStrings.ImportPickTitle
        Get
            Return _defaults.ImportPickTitle
        End Get
    End Property

    Public ReadOnly Property ImportPickSubject As String Implements IKitTransferStrings.ImportPickSubject
        Get
            Return _defaults.ImportPickSubject
        End Get
    End Property

    Public Function Refused(fault As Sza.UiKit.Model.SettingsDocumentFault, detail As String) As String Implements IKitTransferStrings.Refused
        Return _defaults.Refused(fault, detail)
    End Function

    Public ReadOnly Property ImportTitle As String Implements IKitTransferStrings.ImportTitle
        Get
            Return _defaults.ImportTitle
        End Get
    End Property

    Public Function SourceLine(producer As String, exportedAt As String) As String Implements IKitTransferStrings.SourceLine
        Return _defaults.SourceLine(producer, exportedAt)
    End Function

    Public ReadOnly Property ImportNothing As String Implements IKitTransferStrings.ImportNothing
        Get
            Return _defaults.ImportNothing
        End Get
    End Property

    Public ReadOnly Property ModeCaption As String Implements IKitTransferStrings.ModeCaption
        Get
            Return _defaults.ModeCaption
        End Get
    End Property

    Public ReadOnly Property ModeMerge As String Implements IKitTransferStrings.ModeMerge
        Get
            Return _defaults.ModeMerge
        End Get
    End Property

    Public ReadOnly Property ModeReplace As String Implements IKitTransferStrings.ModeReplace
        Get
            Return _defaults.ModeReplace
        End Get
    End Property

    Public ReadOnly Property PartsCaption As String Implements IKitTransferStrings.PartsCaption
        Get
            Return _defaults.PartsCaption
        End Get
    End Property

    Public Function PartCaption(title As String, count As Integer) As String Implements IKitTransferStrings.PartCaption
        Return _defaults.PartCaption(title, count)
    End Function

    Public Function ChangeLine(caption As String, current As String, target As String) As String Implements IKitTransferStrings.ChangeLine
        Return _defaults.ChangeLine(caption, current, target)
    End Function

    Public Function ReplaceOnlyLine(caption As String, current As String, target As String) As String Implements IKitTransferStrings.ReplaceOnlyLine
        Return _defaults.ReplaceOnlyLine(caption, current, target)
    End Function

    Public ReadOnly Property SkippedCaption As String Implements IKitTransferStrings.SkippedCaption
        Get
            Return _defaults.SkippedCaption
        End Get
    End Property

    Public Function SkipText(reason As Sza.UiKit.Model.SkipReason, subject As String) As String Implements IKitTransferStrings.SkipText
        Return _defaults.SkipText(reason, subject)
    End Function

    Public Function ImportButton(count As Integer) As String Implements IKitTransferStrings.ImportButton
        Return _defaults.ImportButton(count)
    End Function

    Public Function ImportDone(count As Integer) As String Implements IKitTransferStrings.ImportDone
        Return _defaults.ImportDone(count)
    End Function

    Public ReadOnly Property ImportFailed As String Implements IKitTransferStrings.ImportFailed
        Get
            Return _defaults.ImportFailed
        End Get
    End Property

    Public Function UndoImportDone(restored As Integer, total As Integer) As String Implements IKitTransferStrings.UndoImportDone
        Return _defaults.UndoImportDone(restored, total)
    End Function

End Class
#End If
