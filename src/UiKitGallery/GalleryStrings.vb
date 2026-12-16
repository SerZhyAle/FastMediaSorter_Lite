Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports Sza.UiKit.Host

''' <summary>The gallery's chrome strings (FMSWIN-0576 P3): the words the kit itself draws - search,
''' buttons, states - supplied by the host the way a second project supplies them. English only: the
''' gallery is a reference application, not a localized product, and the kit takes every word it
''' shows from this one place.</summary>
Public NotInheritable Class GalleryStrings
    Implements IKitStrings
    Implements IKitRailStrings

    Public ReadOnly Property Search As String Implements IKitStrings.Search
        Get
            Return "Search pages (Ctrl+F)"
        End Get
    End Property

    Public ReadOnly Property Help As String Implements IKitStrings.Help
        Get
            Return "Help"
        End Get
    End Property

    Public ReadOnly Property More As String Implements IKitStrings.More
        Get
            Return "More"
        End Get
    End Property

    Public ReadOnly Property Loading As String Implements IKitStrings.Loading
        Get
            Return "Loading.."
        End Get
    End Property

    Public ReadOnly Property Close As String Implements IKitStrings.Close
        Get
            Return "Close"
        End Get
    End Property

    Public ReadOnly Property Cancel As String Implements IKitStrings.Cancel
        Get
            Return "Cancel"
        End Get
    End Property

    Public ReadOnly Property Ok As String Implements IKitStrings.Ok
        Get
            Return "OK"
        End Get
    End Property

    Public ReadOnly Property Apply As String Implements IKitStrings.Apply
        Get
            Return "Apply"
        End Get
    End Property

    Public ReadOnly Property Retry As String Implements IKitStrings.Retry
        Get
            Return "Retry"
        End Get
    End Property

    Public ReadOnly Property Reset As String Implements IKitStrings.Reset
        Get
            Return "Reset"
        End Get
    End Property

    Public ReadOnly Property ExpandAll As String Implements IKitStrings.ExpandAll
        Get
            Return "Expand all"
        End Get
    End Property

    Public ReadOnly Property CollapseAll As String Implements IKitStrings.CollapseAll
        Get
            Return "Collapse all"
        End Get
    End Property

    Public ReadOnly Property Browse As String Implements IKitStrings.Browse
        Get
            Return "Browse.."
        End Get
    End Property

    Public ReadOnly Property Copy As String Implements IKitStrings.Copy
        Get
            Return "Copy"
        End Get
    End Property

    Public ReadOnly Property Columns As String Implements IKitStrings.Columns
        Get
            Return "Columns"
        End Get
    End Property

    Public ReadOnly Property NothingFound As String Implements IKitStrings.NothingFound
        Get
            Return "Nothing found"
        End Get
    End Property

    Public ReadOnly Property OpensWindow As String Implements IKitStrings.OpensWindow
        Get
            Return "Opens a window"
        End Get
    End Property

    Public ReadOnly Property Pending As String Implements IKitStrings.Pending
        Get
            Return "Pending"
        End Get
    End Property

    Public ReadOnly Property CommandFailed As String Implements IKitStrings.CommandFailed
        Get
            Return "The command failed"
        End Get
    End Property

    Public ReadOnly Property PageHelpTip As String Implements IKitStrings.PageHelpTip
        Get
            Return "Open the help of this page"
        End Get
    End Property

    Public ReadOnly Property SearchPrompt As String Implements IKitStrings.SearchPrompt
        Get
            Return "Type to find a page"
        End Get
    End Property

    Public ReadOnly Property ClearSearch As String Implements IKitStrings.ClearSearch
        Get
            Return "Clear search"
        End Get
    End Property

    Public ReadOnly Property NavigationName As String Implements IKitStrings.NavigationName
        Get
            Return "Pages"
        End Get
    End Property

    Public ReadOnly Property RailResizeName As String Implements IKitRailStrings.RailResizeName
        Get
            Return "Width of the section list"
        End Get
    End Property

    Public Function OpensWindowTip(windowTitle As String) As String Implements IKitStrings.OpensWindowTip
        Return "Opens " & If(windowTitle, "")
    End Function

    Public ReadOnly Property OptionalStep As String Implements IKitStrings.OptionalStep
        Get
            Return "Optional step"
        End Get
    End Property

    Public ReadOnly Property ChangeShortcut As String Implements IKitStrings.ChangeShortcut
        Get
            Return "Change.."
        End Get
    End Property

    Public ReadOnly Property PressChord As String Implements IKitStrings.PressChord
        Get
            Return "Press the key chord"
        End Get
    End Property

    Public ReadOnly Property SecretSet As String Implements IKitStrings.SecretSet
        Get
            Return "Set"
        End Get
    End Property

    Public ReadOnly Property Clear As String Implements IKitStrings.Clear
        Get
            Return "Clear"
        End Get
    End Property

    Public ReadOnly Property OpenInExplorer As String Implements IKitStrings.OpenInExplorer
        Get
            Return "Open in Explorer"
        End Get
    End Property

    Public ReadOnly Property PathNotFound As String Implements IKitStrings.PathNotFound
        Get
            Return "The folder does not exist"
        End Get
    End Property

    Public ReadOnly Property ValueNotUnderstood As String Implements IKitStrings.ValueNotUnderstood
        Get
            Return "This value is not understood"
        End Get
    End Property

    Public ReadOnly Property RevertDraft As String Implements IKitStrings.RevertDraft
        Get
            Return "Revert"
        End Get
    End Property

    Public ReadOnly Property StateOff As String Implements IKitStrings.StateOff
        Get
            Return "Off"
        End Get
    End Property

    Public ReadOnly Property StateBroken As String Implements IKitStrings.StateBroken
        Get
            Return "Broken"
        End Get
    End Property

    Public ReadOnly Property StateRestricted As String Implements IKitStrings.StateRestricted
        Get
            Return "Restricted"
        End Get
    End Property

    Public ReadOnly Property Refresh As String Implements IKitStrings.Refresh
        Get
            Return "Refresh"
        End Get
    End Property

    Public ReadOnly Property Filter As String Implements IKitStrings.Filter
        Get
            Return "Filter"
        End Get
    End Property

    Public Function SelectedCount(selected As Integer, total As Integer) As String Implements IKitStrings.SelectedCount
        Return String.Format(Globalization.CultureInfo.InvariantCulture, "Selected {0} of {1}", selected, total)
    End Function

    Public ReadOnly Property NothingSelected As String Implements IKitStrings.NothingSelected
        Get
            Return "Nothing selected"
        End Get
    End Property

    Public Function SelectedItems(count As Integer) As String Implements IKitStrings.SelectedItems
        Return String.Format(Globalization.CultureInfo.InvariantCulture, "{0} selected", count)
    End Function

    Public ReadOnly Property LoadFailed As String Implements IKitStrings.LoadFailed
        Get
            Return "Could not load"
        End Get
    End Property

    Public ReadOnly Property DetailsPane As String Implements IKitStrings.DetailsPane
        Get
            Return "Details"
        End Get
    End Property

    Public ReadOnly Property ViewDetails As String Implements IKitStrings.ViewDetails
        Get
            Return "Details"
        End Get
    End Property

    Public ReadOnly Property ViewCompact As String Implements IKitStrings.ViewCompact
        Get
            Return "Compact"
        End Get
    End Property

    Public ReadOnly Property ViewTiles As String Implements IKitStrings.ViewTiles
        Get
            Return "Tiles"
        End Get
    End Property

    Public ReadOnly Property Save As String Implements IKitStrings.Save
        Get
            Return "Save"
        End Get
    End Property

    Public ReadOnly Property Back As String Implements IKitStrings.Back
        Get
            Return "Back"
        End Get
    End Property

    Public ReadOnly Property [Next] As String Implements IKitStrings.Next
        Get
            Return "Next"
        End Get
    End Property

    Public ReadOnly Property Finish As String Implements IKitStrings.Finish
        Get
            Return "Finish"
        End Get
    End Property

    Public ReadOnly Property Skip As String Implements IKitStrings.Skip
        Get
            Return "Skip"
        End Get
    End Property

    Public Function StepOf(index As Integer, count As Integer) As String Implements IKitStrings.StepOf
        Return String.Format(Globalization.CultureInfo.InvariantCulture, "Step {0} of {1}", index, count)
    End Function

    Public ReadOnly Property SaveToFile As String Implements IKitStrings.SaveToFile
        Get
            Return "Save to file.."
        End Get
    End Property

    Public ReadOnly Property Checking As String Implements IKitStrings.Checking
        Get
            Return "Checking.."
        End Get
    End Property

    Public ReadOnly Property SecretRepeat As String Implements IKitStrings.SecretRepeat
        Get
            Return "Repeat"
        End Get
    End Property

    Public ReadOnly Property SecretMismatch As String Implements IKitStrings.SecretMismatch
        Get
            Return "The two values do not match"
        End Get
    End Property

    Public Function SecretTooShort(minLength As Integer) As String Implements IKitStrings.SecretTooShort
        Return String.Format(Globalization.CultureInfo.InvariantCulture, "At least {0} characters", minLength)
    End Function

    Public Function ExpiresIn(remaining As String) As String Implements IKitStrings.ExpiresIn
        Return "Expires in " & If(remaining, "")
    End Function

    Public ReadOnly Property Copied As String Implements IKitStrings.Copied
        Get
            Return "Copied"
        End Get
    End Property

End Class
