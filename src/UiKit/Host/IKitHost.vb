Namespace Host

    Public Enum KitTimingKind
        FirstVisit = 0
        RepeatVisit = 1
        Dialog = 2
    End Enum

    Public Enum KitProfile
        Compact = 0
        Ordinary = 1
        Touch = 2
    End Enum

    Public Interface IKitHost
        ReadOnly Property Strings As IKitStrings
        ReadOnly Property LanguageCode As String
        ReadOnly Property UiCulture As System.Globalization.CultureInfo
        ReadOnly Property IsRightToLeft As Boolean
        ReadOnly Property FontFamilyName As String
        Event LanguageChanged As EventHandler
        Function Palette() As KitPalette
        ReadOnly Property IsHighContrast As Boolean
        Event ThemeChanged As EventHandler
        Function Metrics() As KitMetrics
        ReadOnly Property Profile As KitProfile
        Event ScaleChanged As EventHandler
        ReadOnly Property Parts As IInstalledParts
        ''' <summary>Raised after the installed parts or a feature gate changed; open windows rebuild.</summary>
        Event PartsChanged As EventHandler
        Function OpenAsset(logicalName As String) As System.IO.Stream
        Function HelpExists(surfaceId As String, anchor As String) As Boolean
        Sub OpenHelp(surfaceId As String, anchor As String)
        Function LoadNavState(contextKey As String) As NavState
        Sub SaveNavState(contextKey As String, state As NavState)
        Function LoadListState(contextKey As String, listId As String) As ListState
        Sub SaveListState(contextKey As String, listId As String, state As ListState)
        Function LoadPlacement(placementKey As String) As KitPlacement
        Sub SavePlacement(placementKey As String, placement As KitPlacement)
        Function SearchMatches(query As String, caption As String, hint As String,
                               options As IEnumerable(Of String)) As Boolean
        Function TimingBegin() As Long
        Sub TimingComplete(name As String, kind As KitTimingKind, startTicks As Long)
        Sub ApplyTitleBar(hwnd As IntPtr)
        Sub EnableModelessKeyboard(window As System.Windows.Window)
        Sub PrepareDialog(dialogHwnd As IntPtr, ownerHwnd As IntPtr)
        Function IdentityInk(name As String) As System.Windows.Media.Color?
    End Interface

    Public Interface IInstalledParts
        ReadOnly Property SetId As String
        Function Has(partId As String) As Boolean
    End Interface

End Namespace
