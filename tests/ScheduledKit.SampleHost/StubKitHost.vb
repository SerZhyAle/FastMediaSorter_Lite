Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports Sza.UiKit.Host

''' <summary>The smallest kit host a program can bring: one light theme, English words, nothing stored.</summary>
Friend NotInheritable Class StubKitHost
    Implements IKitHost, IInstalledParts

    Public ReadOnly Property Strings As IKitStrings = New StubKitStrings() Implements IKitHost.Strings

    Public ReadOnly Property LanguageCode As String Implements IKitHost.LanguageCode
        Get
            Return "en"
        End Get
    End Property

    Public ReadOnly Property UiCulture As CultureInfo Implements IKitHost.UiCulture
        Get
            Return CultureInfo.InvariantCulture
        End Get
    End Property

    Public ReadOnly Property IsRightToLeft As Boolean Implements IKitHost.IsRightToLeft
        Get
            Return False
        End Get
    End Property

    Public ReadOnly Property FontFamilyName As String Implements IKitHost.FontFamilyName
        Get
            Return "Segoe UI"
        End Get
    End Property

    Public Event LanguageChanged As EventHandler Implements IKitHost.LanguageChanged
    Public Event ThemeChanged As EventHandler Implements IKitHost.ThemeChanged
    Public Event ScaleChanged As EventHandler Implements IKitHost.ScaleChanged
    Public Event PartsChanged As EventHandler Implements IKitHost.PartsChanged

    Public Function Palette() As KitPalette Implements IKitHost.Palette
        Return Sza.UiKit.Theme.KitThemes.For("light")
    End Function

    Public ReadOnly Property IsHighContrast As Boolean Implements IKitHost.IsHighContrast
        Get
            Return False
        End Get
    End Property

    Public Function Metrics() As KitMetrics Implements IKitHost.Metrics
        Return KitMetrics.ForProfile(KitProfile.Ordinary, 1.0)
    End Function

    Public ReadOnly Property Profile As KitProfile Implements IKitHost.Profile
        Get
            Return KitProfile.Ordinary
        End Get
    End Property

    Public ReadOnly Property Parts As IInstalledParts Implements IKitHost.Parts
        Get
            Return Me
        End Get
    End Property

    Public ReadOnly Property SetId As String Implements IInstalledParts.SetId
        Get
            Return "scheduled-sample"
        End Get
    End Property

    Public Function Has(partId As String) As Boolean Implements IInstalledParts.Has
        Return True
    End Function

    Public Function OpenAsset(logicalName As String) As Stream Implements IKitHost.OpenAsset
        Return Nothing
    End Function

    Public Function HelpExists(surfaceId As String, anchor As String) As Boolean Implements IKitHost.HelpExists
        Return False
    End Function

    Public Sub OpenHelp(surfaceId As String, anchor As String) Implements IKitHost.OpenHelp
    End Sub

    Public Function LoadNavState(contextKey As String) As NavState Implements IKitHost.LoadNavState
        Return Nothing
    End Function

    Public Sub SaveNavState(contextKey As String, state As NavState) Implements IKitHost.SaveNavState
    End Sub

    Public Function LoadListState(contextKey As String, listId As String) As ListState Implements IKitHost.LoadListState
        Return Nothing
    End Function

    Public Sub SaveListState(contextKey As String, listId As String, state As ListState) Implements IKitHost.SaveListState
    End Sub

    Public Function LoadPlacement(placementKey As String) As KitPlacement Implements IKitHost.LoadPlacement
        Return Nothing
    End Function

    Public Sub SavePlacement(placementKey As String, placement As KitPlacement) Implements IKitHost.SavePlacement
    End Sub

    Public Function SearchMatches(query As String, caption As String, hint As String,
                                  options As IEnumerable(Of String)) As Boolean Implements IKitHost.SearchMatches
        Return If(caption, "").Contains(If(query, ""), StringComparison.OrdinalIgnoreCase)
    End Function

    Public Function TimingBegin() As Long Implements IKitHost.TimingBegin
        Return 0
    End Function

    Public Sub TimingComplete(name As String, kind As KitTimingKind, startTicks As Long) Implements IKitHost.TimingComplete
    End Sub

    Public Sub ApplyTitleBar(hwnd As IntPtr) Implements IKitHost.ApplyTitleBar
    End Sub

    Public Sub EnableModelessKeyboard(window As System.Windows.Window) Implements IKitHost.EnableModelessKeyboard
    End Sub

    Public Sub PrepareDialog(dialogHwnd As IntPtr, ownerHwnd As IntPtr) Implements IKitHost.PrepareDialog
    End Sub

    Public Function IdentityInk(name As String) As System.Windows.Media.Color? Implements IKitHost.IdentityInk
        Return Nothing
    End Function
End Class

''' <summary>The kit's own words in English.</summary>
Friend NotInheritable Class StubKitStrings
    Implements IKitStrings

    Public ReadOnly Property Search As String = "Search" Implements IKitStrings.Search
    Public ReadOnly Property Help As String = "Help" Implements IKitStrings.Help
    Public ReadOnly Property More As String = "More" Implements IKitStrings.More
    Public ReadOnly Property Loading As String = "Loading.." Implements IKitStrings.Loading
    Public ReadOnly Property Close As String = "Close" Implements IKitStrings.Close
    Public ReadOnly Property Cancel As String = "Cancel" Implements IKitStrings.Cancel
    Public ReadOnly Property Ok As String = "OK" Implements IKitStrings.Ok
    Public ReadOnly Property Apply As String = "Apply" Implements IKitStrings.Apply
    Public ReadOnly Property Retry As String = "Retry" Implements IKitStrings.Retry
    Public ReadOnly Property Reset As String = "Reset" Implements IKitStrings.Reset
    Public ReadOnly Property ExpandAll As String = "Expand all" Implements IKitStrings.ExpandAll
    Public ReadOnly Property CollapseAll As String = "Collapse all" Implements IKitStrings.CollapseAll
    Public ReadOnly Property Browse As String = "Browse" Implements IKitStrings.Browse
    Public ReadOnly Property Copy As String = "Copy" Implements IKitStrings.Copy
    Public ReadOnly Property Columns As String = "Columns" Implements IKitStrings.Columns
    Public ReadOnly Property NothingFound As String = "Nothing found" Implements IKitStrings.NothingFound
    Public ReadOnly Property OpensWindow As String = "Opens a window" Implements IKitStrings.OpensWindow
    Public ReadOnly Property Pending As String = "Pending" Implements IKitStrings.Pending
    Public ReadOnly Property CommandFailed As String = "The command failed" Implements IKitStrings.CommandFailed
    Public ReadOnly Property PageHelpTip As String = "Help for this page" Implements IKitStrings.PageHelpTip
    Public ReadOnly Property SearchPrompt As String = "Search" Implements IKitStrings.SearchPrompt
    Public ReadOnly Property ClearSearch As String = "Clear search" Implements IKitStrings.ClearSearch
    Public ReadOnly Property NavigationName As String = "Navigation" Implements IKitStrings.NavigationName

    Public Function OpensWindowTip(windowTitle As String) As String Implements IKitStrings.OpensWindowTip
        Return "Opens " & windowTitle
    End Function

    Public ReadOnly Property OptionalStep As String = "Optional" Implements IKitStrings.OptionalStep
    Public ReadOnly Property ChangeShortcut As String = "Change shortcut" Implements IKitStrings.ChangeShortcut
    Public ReadOnly Property PressChord As String = "Press the keys" Implements IKitStrings.PressChord
    Public ReadOnly Property SecretSet As String = "Set" Implements IKitStrings.SecretSet
    Public ReadOnly Property Clear As String = "Clear" Implements IKitStrings.Clear
    Public ReadOnly Property OpenInExplorer As String = "Open in Explorer" Implements IKitStrings.OpenInExplorer
    Public ReadOnly Property PathNotFound As String = "Path not found" Implements IKitStrings.PathNotFound
    Public ReadOnly Property ValueNotUnderstood As String = "Value not understood" Implements IKitStrings.ValueNotUnderstood
    Public ReadOnly Property RevertDraft As String = "Revert" Implements IKitStrings.RevertDraft
    Public ReadOnly Property StateOff As String = "Off" Implements IKitStrings.StateOff
    Public ReadOnly Property StateBroken As String = "Broken" Implements IKitStrings.StateBroken
    Public ReadOnly Property StateRestricted As String = "Restricted" Implements IKitStrings.StateRestricted
    Public ReadOnly Property Refresh As String = "Refresh" Implements IKitStrings.Refresh
    Public ReadOnly Property Filter As String = "Filter" Implements IKitStrings.Filter

    Public Function SelectedCount(selected As Integer, total As Integer) As String Implements IKitStrings.SelectedCount
        Return selected & " of " & total
    End Function

    Public ReadOnly Property NothingSelected As String = "Nothing selected" Implements IKitStrings.NothingSelected

    Public Function SelectedItems(count As Integer) As String Implements IKitStrings.SelectedItems
        Return count & " selected"
    End Function

    Public ReadOnly Property LoadFailed As String = "Loading failed" Implements IKitStrings.LoadFailed
    Public ReadOnly Property DetailsPane As String = "Details" Implements IKitStrings.DetailsPane
    Public ReadOnly Property ViewDetails As String = "Details" Implements IKitStrings.ViewDetails
    Public ReadOnly Property ViewCompact As String = "Compact" Implements IKitStrings.ViewCompact
    Public ReadOnly Property ViewTiles As String = "Tiles" Implements IKitStrings.ViewTiles
    Public ReadOnly Property Save As String = "Save" Implements IKitStrings.Save
    Public ReadOnly Property Back As String = "Back" Implements IKitStrings.Back
    Public ReadOnly Property [Next] As String = "Next" Implements IKitStrings.Next
    Public ReadOnly Property Finish As String = "Finish" Implements IKitStrings.Finish
    Public ReadOnly Property Skip As String = "Skip" Implements IKitStrings.Skip

    Public Function StepOf(index As Integer, count As Integer) As String Implements IKitStrings.StepOf
        Return "Step " & index & " of " & count
    End Function

    Public ReadOnly Property SaveToFile As String = "Save to file" Implements IKitStrings.SaveToFile
    Public ReadOnly Property Checking As String = "Checking.." Implements IKitStrings.Checking
    Public ReadOnly Property SecretRepeat As String = "Repeat" Implements IKitStrings.SecretRepeat
    Public ReadOnly Property SecretMismatch As String = "The values differ" Implements IKitStrings.SecretMismatch

    Public Function SecretTooShort(minLength As Integer) As String Implements IKitStrings.SecretTooShort
        Return "At least " & minLength & " characters"
    End Function

    Public Function ExpiresIn(remaining As String) As String Implements IKitStrings.ExpiresIn
        Return "Expires in " & remaining
    End Function

    Public ReadOnly Property Copied As String = "Copied" Implements IKitStrings.Copied
End Class
