Option Strict On

Imports System.Globalization
Imports System.IO
Imports System.Windows
Imports System.Windows.Media
Imports Sza.UiKit.Host

Namespace Fixtures

    Friend NotInheritable Class ShellFixtureStrings
        Implements IKitStrings
        Implements IKitRailStrings

        Public ReadOnly Property Search As String Implements IKitStrings.Search
            Get
                Return NameOf(Search)
            End Get
        End Property
        Public ReadOnly Property Help As String Implements IKitStrings.Help
            Get
                Return NameOf(Help)
            End Get
        End Property
        Public ReadOnly Property More As String Implements IKitStrings.More
            Get
                Return NameOf(More)
            End Get
        End Property
        Public ReadOnly Property Loading As String Implements IKitStrings.Loading
            Get
                Return NameOf(Loading)
            End Get
        End Property
        Public ReadOnly Property Close As String Implements IKitStrings.Close
            Get
                Return NameOf(Close)
            End Get
        End Property
        Public ReadOnly Property Cancel As String Implements IKitStrings.Cancel
            Get
                Return NameOf(Cancel)
            End Get
        End Property
        Public ReadOnly Property Ok As String Implements IKitStrings.Ok
            Get
                Return NameOf(Ok)
            End Get
        End Property
        Public ReadOnly Property Apply As String Implements IKitStrings.Apply
            Get
                Return NameOf(Apply)
            End Get
        End Property
        Public ReadOnly Property Retry As String Implements IKitStrings.Retry
            Get
                Return NameOf(Retry)
            End Get
        End Property
        Public ReadOnly Property Reset As String Implements IKitStrings.Reset
            Get
                Return NameOf(Reset)
            End Get
        End Property
        Public Property ExpandAllOverride As String
        Public Property CollapseAllOverride As String
        Public ReadOnly Property ExpandAll As String Implements IKitStrings.ExpandAll
            Get
                Return If(ExpandAllOverride, NameOf(ExpandAll))
            End Get
        End Property
        Public ReadOnly Property CollapseAll As String Implements IKitStrings.CollapseAll
            Get
                Return If(CollapseAllOverride, NameOf(CollapseAll))
            End Get
        End Property
        Public ReadOnly Property Browse As String Implements IKitStrings.Browse
            Get
                Return NameOf(Browse)
            End Get
        End Property
        Public ReadOnly Property Copy As String Implements IKitStrings.Copy
            Get
                Return NameOf(Copy)
            End Get
        End Property
        Public ReadOnly Property Columns As String Implements IKitStrings.Columns
            Get
                Return NameOf(Columns)
            End Get
        End Property
        Public ReadOnly Property NothingFound As String Implements IKitStrings.NothingFound
            Get
                Return NameOf(NothingFound)
            End Get
        End Property
        Public ReadOnly Property OpensWindow As String Implements IKitStrings.OpensWindow
            Get
                Return NameOf(OpensWindow)
            End Get
        End Property
        Public ReadOnly Property Pending As String Implements IKitStrings.Pending
            Get
                Return NameOf(Pending)
            End Get
        End Property
        Public ReadOnly Property CommandFailed As String Implements IKitStrings.CommandFailed
            Get
                Return NameOf(CommandFailed)
            End Get
        End Property
        Public ReadOnly Property PageHelpTip As String Implements IKitStrings.PageHelpTip
            Get
                Return NameOf(PageHelpTip)
            End Get
        End Property
        Public ReadOnly Property SearchPrompt As String Implements IKitStrings.SearchPrompt
            Get
                Return NameOf(SearchPrompt)
            End Get
        End Property
        Public ReadOnly Property ClearSearch As String Implements IKitStrings.ClearSearch
            Get
                Return NameOf(ClearSearch)
            End Get
        End Property
        Public ReadOnly Property NavigationName As String Implements IKitStrings.NavigationName
            Get
                Return NameOf(NavigationName)
            End Get
        End Property
        Public ReadOnly Property RailResizeName As String Implements IKitRailStrings.RailResizeName
            Get
                Return NameOf(RailResizeName)
            End Get
        End Property
        Public Function OpensWindowTip(windowTitle As String) As String Implements IKitStrings.OpensWindowTip
            Return NameOf(OpensWindowTip) & " " & If(windowTitle, "")
        End Function
        Public ReadOnly Property OptionalStep As String Implements IKitStrings.OptionalStep
            Get
                Return NameOf(OptionalStep)
            End Get
        End Property
        Public ReadOnly Property ChangeShortcut As String Implements IKitStrings.ChangeShortcut
            Get
                Return NameOf(ChangeShortcut)
            End Get
        End Property
        Public ReadOnly Property PressChord As String Implements IKitStrings.PressChord
            Get
                Return NameOf(PressChord)
            End Get
        End Property
        Public ReadOnly Property SecretSet As String Implements IKitStrings.SecretSet
            Get
                Return NameOf(SecretSet)
            End Get
        End Property
        Public ReadOnly Property Clear As String Implements IKitStrings.Clear
            Get
                Return NameOf(Clear)
            End Get
        End Property
        Public ReadOnly Property OpenInExplorer As String Implements IKitStrings.OpenInExplorer
            Get
                Return NameOf(OpenInExplorer)
            End Get
        End Property
        Public ReadOnly Property PathNotFound As String Implements IKitStrings.PathNotFound
            Get
                Return NameOf(PathNotFound)
            End Get
        End Property
        Public ReadOnly Property ValueNotUnderstood As String Implements IKitStrings.ValueNotUnderstood
            Get
                Return NameOf(ValueNotUnderstood)
            End Get
        End Property
        Public ReadOnly Property RevertDraft As String Implements IKitStrings.RevertDraft
            Get
                Return NameOf(RevertDraft)
            End Get
        End Property
        Public ReadOnly Property StateOff As String Implements IKitStrings.StateOff
            Get
                Return NameOf(StateOff)
            End Get
        End Property
        Public ReadOnly Property StateBroken As String Implements IKitStrings.StateBroken
            Get
                Return NameOf(StateBroken)
            End Get
        End Property
        Public ReadOnly Property StateRestricted As String Implements IKitStrings.StateRestricted
            Get
                Return NameOf(StateRestricted)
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
            Return $"Selected {selected} of {total}"
        End Function

        Public ReadOnly Property NothingSelected As String Implements IKitStrings.NothingSelected
            Get
                Return "Nothing selected"
            End Get
        End Property

        Public Function SelectedItems(count As Integer) As String Implements IKitStrings.SelectedItems
            Return $"Items selected: {count}"
        End Function

        Public ReadOnly Property LoadFailed As String Implements IKitStrings.LoadFailed
            Get
                Return "The list could not be loaded."
            End Get
        End Property

        Public ReadOnly Property DetailsPane As String Implements IKitStrings.DetailsPane
            Get
                Return "Details"
            End Get
        End Property

        Public ReadOnly Property ViewDetails As String Implements IKitStrings.ViewDetails
            Get
                Return "Table"
            End Get
        End Property

        Public ReadOnly Property ViewCompact As String Implements IKitStrings.ViewCompact
            Get
                Return "List"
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

        Public ReadOnly Property [Next] As String Implements IKitStrings.[Next]
            Get
                Return "Next"
            End Get
        End Property

        Public ReadOnly Property Finish As String Implements IKitStrings.Finish
            Get
                Return "Done"
            End Get
        End Property

        Public ReadOnly Property Skip As String Implements IKitStrings.Skip
            Get
                Return "Skip"
            End Get
        End Property

        Public Function StepOf(index As Integer, count As Integer) As String Implements IKitStrings.StepOf
            Return $"Step {index} of {count}"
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
                Return "Type it again"
            End Get
        End Property

        Public ReadOnly Property SecretMismatch As String Implements IKitStrings.SecretMismatch
            Get
                Return "The two entries do not match."
            End Get
        End Property

        Public Function SecretTooShort(minLength As Integer) As String Implements IKitStrings.SecretTooShort
            Return $"Minimum length: {minLength}."
        End Function

        Public Function ExpiresIn(remaining As String) As String Implements IKitStrings.ExpiresIn
            Return $"Valid for another {remaining}"
        End Function

        Public ReadOnly Property Copied As String Implements IKitStrings.Copied
            Get
                Return "Copied"
            End Get
        End Property

    End Class

    Friend NotInheritable Class ShellFixtureParts
        Implements IInstalledParts

        Private ReadOnly _parts As New HashSet(Of String)(StringComparer.Ordinal)

        Public Sub New(Optional setId As String = "server-exchange", Optional partIds As IEnumerable(Of String) = Nothing)
            Me.SetId = setId
            If partIds IsNot Nothing Then
                For Each p As String In partIds
                    _parts.Add(p)
                Next
            End If
        End Sub

        Public Property SetId As String

        Private ReadOnly Property IInstalledParts_SetId As String Implements IInstalledParts.SetId
            Get
                Return SetId
            End Get
        End Property

        Public Sub SetParts(ParamArray partIds As String())
            _parts.Clear()
            If partIds IsNot Nothing Then
                For Each p As String In partIds
                    _parts.Add(p)
                Next
            End If
        End Sub

        Public Sub AddPart(partId As String)
            _parts.Add(partId)
        End Sub

        Public Sub RemovePart(partId As String)
            _parts.Remove(partId)
        End Sub

        Public Function Has(partId As String) As Boolean Implements IInstalledParts.Has
            Return _parts.Contains(partId)
        End Function

        Friend Shared Function ForNamedSet(setName As String) As ShellFixtureParts
            Select Case setName
                Case "viewer-only"
                    Return New ShellFixtureParts(setName, {"viewer"})
                Case "scheduling-only"
                    Return New ShellFixtureParts(setName, {"viewer", "scheduling"})
                Case "sharing"
                    Return New ShellFixtureParts(setName, {"viewer", "sharing", "scheduling"})
                Case "sharing-filedo"
                    Return New ShellFixtureParts(setName, {"viewer", "sharing", "scheduling", "filedo"})
                Case "exchange-client"
                    Return New ShellFixtureParts(setName, {"viewer", "sharing", "scheduling", "exchange-account"})
                Case "server-exchange"
                    Return New ShellFixtureParts(setName, {"viewer", "sharing", "scheduling", "exchange-account", "exchange-server", "filedo", "service", "remote-admin"})
                Case "store"
                    Return New ShellFixtureParts(setName, {"viewer", "sharing", "scheduling"})
                Case Else
                    Return New ShellFixtureParts(setName, {"viewer", "sharing", "scheduling", "exchange-account", "exchange-server"})
            End Select
        End Function
    End Class

    Friend NotInheritable Class ShellFixtureHost
        Implements IKitHost

        Private ReadOnly _glyphsDir As String
        Private ReadOnly _strings As IKitStrings = New ShellFixtureStrings()
        Private ReadOnly _parts As ShellFixtureParts
        Private _palette As KitPalette
        Private _metrics As KitMetrics

        Public Property LanguageCode As String = "ru"
        Public Property UiCulture As CultureInfo = New CultureInfo("ru")
        Public Property IsRightToLeft As Boolean = False
        Public Property FontFamilyName As String = "Segoe UI"
        Public Property IsHighContrast As Boolean = False
        Public Property Profile As KitProfile = KitProfile.Compact
        Public Property HelpExistsAnswer As Boolean = True

        Public ReadOnly Property IdentityInks As New Dictionary(Of String, Color)(StringComparer.Ordinal) From {
            {"sample", Color.FromRgb(&HC2, &H41, &HC)}
        }

        Public ReadOnly Property NavStates As New Dictionary(Of String, NavState)(StringComparer.Ordinal)
        Public ReadOnly Property ListStates As New Dictionary(Of String, ListState)(StringComparer.Ordinal)
        Public ReadOnly Property Placements As New Dictionary(Of String, KitPlacement)(StringComparer.Ordinal)
        Public ReadOnly Property Timings As New List(Of Tuple(Of String, KitTimingKind, Double))()
        Public ReadOnly Property HelpCalls As New List(Of Tuple(Of String, String))()
        Public Property SaveNavStateCalls As Integer
        Public Property SavePlacementCalls As Integer
        Public Property ApplyTitleBarCalls As Integer
        Public Property EnableModelessKeyboardCalls As Integer
        Public Property PrepareDialogCalls As Integer

        Public Sub New(Optional dark As Boolean = True, Optional factor As Double = 1.0)
            _glyphsDir = Path.Combine(HostTypeFacts.FindRepoRoot(), "assets", "glyphs")
            _parts = ShellFixtureParts.ForNamedSet("server-exchange")
            _palette = New KitPalette(dark, False, If(dark, HostTypeFacts.DarkBaseColors(), HostTypeFacts.LightBaseColors()))
            _metrics = KitMetrics.ForProfile(KitProfile.Compact, factor)
        End Sub

        Public ReadOnly Property FixtureParts As ShellFixtureParts
            Get
                Return _parts
            End Get
        End Property

        Public Sub SetPalette(palette As KitPalette)
            _palette = palette
        End Sub

        Public Sub SetMetrics(metrics As KitMetrics)
            _metrics = metrics
        End Sub

        Public Sub RaiseThemeChanged()
            RaiseEvent ThemeChanged(Me, EventArgs.Empty)
        End Sub

        Public Sub RaiseScaleChanged()
            RaiseEvent ScaleChanged(Me, EventArgs.Empty)
        End Sub

        Public Sub RaiseLanguageChanged()
            RaiseEvent LanguageChanged(Me, EventArgs.Empty)
        End Sub

        Public Sub RaisePartsChanged()
            RaiseEvent PartsChanged(Me, EventArgs.Empty)
        End Sub

        Public ReadOnly Property Strings As IKitStrings Implements IKitHost.Strings
            Get
                Return _strings
            End Get
        End Property

        Private ReadOnly Property IKitHost_LanguageCode As String Implements IKitHost.LanguageCode
            Get
                Return LanguageCode
            End Get
        End Property

        Private ReadOnly Property IKitHost_UiCulture As CultureInfo Implements IKitHost.UiCulture
            Get
                Return UiCulture
            End Get
        End Property

        Private ReadOnly Property IKitHost_IsRightToLeft As Boolean Implements IKitHost.IsRightToLeft
            Get
                Return IsRightToLeft
            End Get
        End Property

        Private ReadOnly Property IKitHost_FontFamilyName As String Implements IKitHost.FontFamilyName
            Get
                Return FontFamilyName
            End Get
        End Property

        Public Event LanguageChanged As EventHandler Implements IKitHost.LanguageChanged

        Public Function Palette() As KitPalette Implements IKitHost.Palette
            Return _palette
        End Function

        Private ReadOnly Property IKitHost_IsHighContrast As Boolean Implements IKitHost.IsHighContrast
            Get
                Return IsHighContrast
            End Get
        End Property

        Public Event ThemeChanged As EventHandler Implements IKitHost.ThemeChanged

        Public Function Metrics() As KitMetrics Implements IKitHost.Metrics
            Return _metrics
        End Function

        Private ReadOnly Property IKitHost_Profile As KitProfile Implements IKitHost.Profile
            Get
                Return Profile
            End Get
        End Property

        Public Event ScaleChanged As EventHandler Implements IKitHost.ScaleChanged

        Public Event PartsChanged As EventHandler Implements IKitHost.PartsChanged

        Private ReadOnly Property IKitHost_Parts As IInstalledParts Implements IKitHost.Parts
            Get
                Return _parts
            End Get
        End Property

        Public Function OpenAsset(logicalName As String) As Stream Implements IKitHost.OpenAsset
            If String.Equals(logicalName, "glyphs/exchange-mark.svg", StringComparison.Ordinal) Then
                Dim markPath As String = Path.Combine(HostTypeFacts.FindRepoRoot(), "assets", "exchange-mark", "svg", "exchange-mark-mono.svg")
                If File.Exists(markPath) Then Return File.OpenRead(markPath)
            End If
            If logicalName IsNot Nothing AndAlso logicalName.StartsWith("glyphs/", StringComparison.Ordinal) Then
                Dim p As String = Path.Combine(_glyphsDir, logicalName.Substring("glyphs/".Length))
                If File.Exists(p) Then Return File.OpenRead(p)
            End If
            Return Nothing
        End Function

        Public Function HelpExists(surfaceId As String, anchor As String) As Boolean Implements IKitHost.HelpExists
            Return HelpExistsAnswer
        End Function

        Public Sub OpenHelp(surfaceId As String, anchor As String) Implements IKitHost.OpenHelp
            HelpCalls.Add(Tuple.Create(surfaceId, anchor))
        End Sub

        Public Function LoadNavState(contextKey As String) As NavState Implements IKitHost.LoadNavState
            Dim st As NavState = Nothing
            If contextKey IsNot Nothing AndAlso NavStates.TryGetValue(contextKey, st) Then Return st
            Return New NavState With {.Pages = New Dictionary(Of String, PageState)(StringComparer.Ordinal)}
        End Function

        Public Sub SaveNavState(contextKey As String, state As NavState) Implements IKitHost.SaveNavState
            SaveNavStateCalls += 1
            If contextKey IsNot Nothing AndAlso state IsNot Nothing Then NavStates(contextKey) = state
        End Sub

        Public LoadListStateCalls As Integer
        Public SaveListStateCalls As Integer

        Public Function LoadListState(contextKey As String, listId As String) As ListState Implements IKitHost.LoadListState
            LoadListStateCalls += 1
            Dim st As ListState = Nothing
            If ListStates.TryGetValue(contextKey & "|" & listId, st) Then Return st
            Return Nothing
        End Function

        Public Sub SaveListState(contextKey As String, listId As String, state As ListState) Implements IKitHost.SaveListState
            SaveListStateCalls += 1
            ListStates(contextKey & "|" & listId) = state
        End Sub

        Public Function LoadPlacement(placementKey As String) As KitPlacement Implements IKitHost.LoadPlacement
            Dim p As KitPlacement = Nothing
            If placementKey IsNot Nothing AndAlso Placements.TryGetValue(placementKey, p) Then Return p
            Return New KitPlacement With {.IsEmpty = True}
        End Function

        Public Sub SavePlacement(placementKey As String, placement As KitPlacement) Implements IKitHost.SavePlacement
            SavePlacementCalls += 1
            If placementKey IsNot Nothing AndAlso placement IsNot Nothing Then Placements(placementKey) = placement
        End Sub

        Public Function SearchMatches(query As String, caption As String, hint As String, options As IEnumerable(Of String)) As Boolean Implements IKitHost.SearchMatches
            If String.IsNullOrWhiteSpace(query) Then Return False
            Dim q As String = query.Trim()
            If caption IsNot Nothing AndAlso caption.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 Then Return True
            If hint IsNot Nothing AndAlso hint.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 Then Return True
            If options IsNot Nothing Then
                For Each opt As String In options
                    If opt IsNot Nothing AndAlso opt.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 Then Return True
                Next
            End If
            Return False
        End Function

        Public Function TimingBegin() As Long Implements IKitHost.TimingBegin
            Return System.Diagnostics.Stopwatch.GetTimestamp()
        End Function

        Public Sub TimingComplete(name As String, kind As KitTimingKind, startTicks As Long) Implements IKitHost.TimingComplete
            Dim ms As Double = (System.Diagnostics.Stopwatch.GetTimestamp() - startTicks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency
            Timings.Add(Tuple.Create(name, kind, ms))
        End Sub

        Public Sub ApplyTitleBar(hwnd As IntPtr) Implements IKitHost.ApplyTitleBar
            ApplyTitleBarCalls += 1
        End Sub

        Public Sub EnableModelessKeyboard(window As Window) Implements IKitHost.EnableModelessKeyboard
            EnableModelessKeyboardCalls += 1
        End Sub

        Public Sub PrepareDialog(dialogHwnd As IntPtr, ownerHwnd As IntPtr) Implements IKitHost.PrepareDialog
            PrepareDialogCalls += 1
        End Sub

        Public Function IdentityInk(name As String) As Color? Implements IKitHost.IdentityInk
            Dim c As Color
            If Not String.IsNullOrEmpty(name) AndAlso IdentityInks.TryGetValue(name, c) Then Return c
            Return Nothing
        End Function

    End Class

End Namespace
