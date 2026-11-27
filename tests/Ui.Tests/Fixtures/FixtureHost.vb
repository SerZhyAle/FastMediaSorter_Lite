Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports System.IO
Imports System.Text.Json
Imports System.Windows
Imports System.Windows.Media
Imports Fms.UiKit.Host
Imports Fms.UiKit.Probe
Imports Fms.UiKit.Spike

Friend NotInheritable Class FixtureHost
    Implements IKitHost
    Implements IDisposable

    Private Shared ReadOnly HelpLock As New Object()
    Private Shared _helpSurfaces As Dictionary(Of String, HashSet(Of String))

    Private ReadOnly _glyphsDir As String
    Private ReadOnly _prevViewerLang As String
    Private ReadOnly _prevManagerLang As String
    Private ReadOnly _useLiveLocalization As Boolean
    Private ReadOnly _isManager As Boolean
    Private ReadOnly _navStates As New Dictionary(Of String, NavState)(StringComparer.Ordinal)
    Private ReadOnly _listStates As New Dictionary(Of String, ListState)(StringComparer.Ordinal)
    Private ReadOnly _placements As New Dictionary(Of String, KitPlacement)(StringComparer.Ordinal)
    Private ReadOnly _scratchDirs As New List(Of String)()
    Private ReadOnly _strings As IKitStrings
    Private ReadOnly _parts As IInstalledParts
    Private _language As String = "ru"
    Private _theme As String = "dark"
    Private _factor As Double = 1.0

    Public ReadOnly Property Timings As New List(Of Tuple(Of String, KitTimingKind, Double))()
    Friend ReadOnly Property Saved As New List(Of String)()
    Friend ReadOnly Property HelpOpened As New List(Of String)()

    Public Sub New(Optional theme As String = "dark", Optional factor As Double = 1.0, Optional language As String = "ru")
        _glyphsDir = RepoRoot.Combine("assets", "glyphs")
        _prevViewerLang = Global.fmsl.Localization.CurrentCode
        _prevManagerLang = Global.FastMediaSorterCompanion.Localization.CurrentCode
        _strings = New Global.fmsl.KitStrings()
        _parts = New FixtureParts()
        _theme = theme
        _factor = factor
        Me.Language = language
        SpikeOptions.Parse(Environment.GetEnvironmentVariable("FMS_UI_SPIKE"))
    End Sub

    Private Sub New(isManager As Boolean)
        _glyphsDir = RepoRoot.Combine("assets", "glyphs")
        _prevViewerLang = Global.fmsl.Localization.CurrentCode
        _prevManagerLang = Global.FastMediaSorterCompanion.Localization.CurrentCode
        _useLiveLocalization = True
        _isManager = isManager
        _strings = If(isManager, DirectCast(New Global.FastMediaSorterCompanion.KitStrings(), IKitStrings), New Global.fmsl.KitStrings())
        _parts = SceneSets.Parts("sharing-exchange")
        _theme = "light"
        _factor = 1.0
    End Sub

    Friend Shared Function ForViewer() As FixtureHost
        Return New FixtureHost(isManager:=False)
    End Function

    Friend Shared Function ForManager() As FixtureHost
        Return New FixtureHost(isManager:=True)
    End Function

    Public Property Theme As String
        Get
            Return _theme
        End Get
        Set(value As String)
            _theme = If(value, "dark")
            RaiseEvent ThemeChanged(Me, EventArgs.Empty)
        End Set
    End Property

    Public Property Factor As Double
        Get
            Return _factor
        End Get
        Set(value As Double)
            _factor = value
            RaiseEvent ScaleChanged(Me, EventArgs.Empty)
        End Set
    End Property

    Public Property Language As String
        Get
            Return If(_useLiveLocalization, CurrentProgramLanguage(), _language)
        End Get
        Set(value As String)
            _language = If(value, "ru")
            Global.fmsl.Localization.CurrentCode = _language
            Global.FastMediaSorterCompanion.Localization.CurrentCode = _language
            RaiseEvent LanguageChanged(Me, EventArgs.Empty)
        End Set
    End Property

    Public ReadOnly Property Strings As IKitStrings Implements IKitHost.Strings
        Get
            Return _strings
        End Get
    End Property

    Public ReadOnly Property LanguageCode As String Implements IKitHost.LanguageCode
        Get
            Return If(_useLiveLocalization, CurrentProgramLanguage(), _language)
        End Get
    End Property

    Public ReadOnly Property UiCulture As CultureInfo Implements IKitHost.UiCulture
        Get
            Dim code As String = LanguageCode
            Try
                Return CultureInfo.GetCultureInfo(If(String.Equals(code, "pt", StringComparison.OrdinalIgnoreCase), "pt-BR", code))
            Catch
                Return CultureInfo.InvariantCulture
            End Try
        End Get
    End Property

    Public ReadOnly Property IsRightToLeft As Boolean Implements IKitHost.IsRightToLeft
        Get
            Return If(_isManager, Global.FastMediaSorterCompanion.Localization.IsRightToLeft(), Global.fmsl.Localization.IsRightToLeft())
        End Get
    End Property

    Public ReadOnly Property FontFamilyName As String Implements IKitHost.FontFamilyName
        Get
            Return If(_isManager, Global.FastMediaSorterCompanion.Localization.FontFamily(), Global.fmsl.Localization.FontFamily())
        End Get
    End Property

    Public Event LanguageChanged As EventHandler Implements IKitHost.LanguageChanged

    Public Function Palette() As KitPalette Implements IKitHost.Palette
        If _useLiveLocalization Then
            Return ScenePalettes.For("light")
        End If
        Select Case _theme.ToLowerInvariant()
            Case "light"
                Return ScenePalettes.For("light")
            Case "contrast"
                Return ScenePalettes.For("contrast")
            Case Else
                Return ScenePalettes.For("dark")
        End Select
    End Function

    Public ReadOnly Property IsHighContrast As Boolean Implements IKitHost.IsHighContrast
        Get
            Return Not _useLiveLocalization AndAlso String.Equals(_theme, "contrast", StringComparison.OrdinalIgnoreCase)
        End Get
    End Property

    Public Event ThemeChanged As EventHandler Implements IKitHost.ThemeChanged

    Public Function Metrics() As KitMetrics Implements IKitHost.Metrics
        Return KitMetrics.ForProfile(KitProfile.Compact, _factor)
    End Function

    Public ReadOnly Property Profile As KitProfile Implements IKitHost.Profile
        Get
            Return KitProfile.Compact
        End Get
    End Property

    Public Event ScaleChanged As EventHandler Implements IKitHost.ScaleChanged

    Public ReadOnly Property Parts As IInstalledParts Implements IKitHost.Parts
        Get
            Return _parts
        End Get
    End Property

    Public Function OpenAsset(logicalName As String) As Stream Implements IKitHost.OpenAsset
        If String.IsNullOrEmpty(logicalName) Then Return Nothing
        Dim candidate As String
        If logicalName.StartsWith("glyphs/", StringComparison.Ordinal) Then
            candidate = Path.Combine(_glyphsDir, logicalName.Substring("glyphs/".Length))
        Else
            Dim fileName As String = If(logicalName.EndsWith(".svg", StringComparison.OrdinalIgnoreCase), logicalName, logicalName & ".svg")
            candidate = Path.Combine(_glyphsDir, fileName)
        End If
        If File.Exists(candidate) Then Return File.OpenRead(candidate)
        Return Nothing
    End Function

    Public Function HelpExists(surfaceId As String, anchor As String) As Boolean Implements IKitHost.HelpExists
        If String.IsNullOrEmpty(surfaceId) Then Return False
        If Not _useLiveLocalization Then Return True
        Dim map = LoadHelpSurfaces()
        Dim anchors As HashSet(Of String) = Nothing
        If Not map.TryGetValue(surfaceId, anchors) Then Return False
        If String.IsNullOrEmpty(anchor) Then Return True
        Return anchors.Contains(anchor)
    End Function

    Public Sub OpenHelp(surfaceId As String, anchor As String) Implements IKitHost.OpenHelp
        Dim entry As String = If(String.IsNullOrEmpty(anchor), If(surfaceId, ""), If(surfaceId, "") & "#" & anchor)
        HelpOpened.Add(entry)
    End Sub

    Public Function LoadNavState(contextKey As String) As NavState Implements IKitHost.LoadNavState
        If _useLiveLocalization Then Return Nothing
        Dim st As NavState = Nothing
        If contextKey IsNot Nothing AndAlso _navStates.TryGetValue(contextKey, st) Then Return st
        Return New NavState With {.Pages = New Dictionary(Of String, PageState)(StringComparer.Ordinal)}
    End Function

    Public Sub SaveNavState(contextKey As String, state As NavState) Implements IKitHost.SaveNavState
        Saved.Add("nav:" & If(contextKey, ""))
        If Not _useLiveLocalization AndAlso contextKey IsNot Nothing AndAlso state IsNot Nothing Then
            _navStates(contextKey) = state
        End If
    End Sub

    Public Function LoadListState(contextKey As String, listId As String) As ListState Implements IKitHost.LoadListState
        If _useLiveLocalization Then Return Nothing
        Dim st As ListState = Nothing
        If _listStates.TryGetValue(contextKey & "|" & listId, st) Then Return st
        Return Nothing
    End Function

    Public Sub SaveListState(contextKey As String, listId As String, state As ListState) Implements IKitHost.SaveListState
        Saved.Add("list:" & If(listId, ""))
        If Not _useLiveLocalization Then
            _listStates(contextKey & "|" & listId) = state
        End If
    End Sub

    Public Function LoadPlacement(placementKey As String) As KitPlacement Implements IKitHost.LoadPlacement
        If _useLiveLocalization Then Return Nothing
        Dim p As KitPlacement = Nothing
        If placementKey IsNot Nothing AndAlso _placements.TryGetValue(placementKey, p) Then Return p
        Return New KitPlacement With {.IsEmpty = True}
    End Function

    Public Sub SavePlacement(placementKey As String, placement As KitPlacement) Implements IKitHost.SavePlacement
        Saved.Add("placement:" & If(placementKey, ""))
        If Not _useLiveLocalization AndAlso placementKey IsNot Nothing AndAlso placement IsNot Nothing Then
            _placements(placementKey) = placement
        End If
    End Sub

    Public Function SearchMatches(query As String, caption As String, hint As String, options As IEnumerable(Of String)) As Boolean Implements IKitHost.SearchMatches
        If _useLiveLocalization Then
            If String.IsNullOrWhiteSpace(query) Then Return False
            Dim q As String = query.Trim()
            Dim ci = CultureInfo.InvariantCulture.CompareInfo
            If caption IsNot Nothing AndAlso ci.IndexOf(caption, q, CompareOptions.IgnoreCase) >= 0 Then Return True
            If hint IsNot Nothing AndAlso ci.IndexOf(hint, q, CompareOptions.IgnoreCase) >= 0 Then Return True
            If options IsNot Nothing Then
                For Each opt As String In options
                    If opt IsNot Nothing AndAlso ci.IndexOf(opt, q, CompareOptions.IgnoreCase) >= 0 Then Return True
                Next
            End If
            Return False
        End If
        Return Global.fmsl.SettingsSearchRules.Matches(If(query, ""), If(caption, ""), If(hint, ""), If(options, Array.Empty(Of String)()), UiCulture)
    End Function

    Public Function TimingBegin() As Long Implements IKitHost.TimingBegin
        Return System.Diagnostics.Stopwatch.GetTimestamp()
    End Function

    Public Sub TimingComplete(name As String, kind As KitTimingKind, startTicks As Long) Implements IKitHost.TimingComplete
        Dim ms As Double = (System.Diagnostics.Stopwatch.GetTimestamp() - startTicks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency
        Timings.Add(Tuple.Create(name, kind, ms))
    End Sub

    Public Sub ApplyTitleBar(hwnd As IntPtr) Implements IKitHost.ApplyTitleBar
    End Sub

    Public Sub EnableModelessKeyboard(window As Window) Implements IKitHost.EnableModelessKeyboard
    End Sub

    Public Sub PrepareDialog(dialogHwnd As IntPtr, ownerHwnd As IntPtr) Implements IKitHost.PrepareDialog
    End Sub

    Public Function IdentityInk(name As String) As Color? Implements IKitHost.IdentityInk
        Return Nothing
    End Function

    Public Function ManagerContext(state As String) As Global.FastMediaSorterCompanion.ManagerPageContext
        Dim folder As String = Path.Combine(Path.GetTempPath(), "fms-ui-spike-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(folder)
        _scratchDirs.Add(folder)
        Dim srcDir As String = Path.Combine(folder, "src")
        Dim dstDir As String = Path.Combine(folder, "dst")
        Directory.CreateDirectory(srcDir)
        Directory.CreateDirectory(dstDir)

        Dim engine As New Global.FastMediaSorterCompanion.ScheduledEngine(
            New Global.FastMediaSorterCompanion.ScheduledStore(folder),
            New Global.FastMediaSorterCompanion.ScheduledJournal(folder),
            New Global.FastMediaSorterCompanion.ScheduledServices With {
                .Clock = Function() New DateTime(2026, 11, 25, 12, 0, 0, DateTimeKind.Unspecified)
            })

        Dim featureOn As Boolean = Not String.Equals(state, "off", StringComparison.OrdinalIgnoreCase)

        If String.Equals(state, "filled", StringComparison.OrdinalIgnoreCase) Then
            Dim actions As Global.FastMediaSorterCompanion.ScheduledAction() = {
                Global.FastMediaSorterCompanion.ScheduledAction.Copy,
                Global.FastMediaSorterCompanion.ScheduledAction.Move,
                Global.FastMediaSorterCompanion.ScheduledAction.Backup,
                Global.FastMediaSorterCompanion.ScheduledAction.Copy,
                Global.FastMediaSorterCompanion.ScheduledAction.Move,
                Global.FastMediaSorterCompanion.ScheduledAction.Backup
            }
            For i As Integer = 0 To 5
                Dim op As New Global.FastMediaSorterCompanion.ScheduledOperation With {
                    .Id = "op-" & (i + 1).ToString(CultureInfo.InvariantCulture),
                    .Name = "Scheduled task " & (i + 1).ToString(CultureInfo.InvariantCulture),
                    .Enabled = (i < 4),
                    .Action = actions(i),
                    .Source = New Global.FastMediaSorterCompanion.ScheduledLocation With {.Path = srcDir},
                    .Destination = New Global.FastMediaSorterCompanion.ScheduledLocation With {.Path = dstDir}
                }
                engine.Upsert(op)
            Next
        End If

        Return New Global.FastMediaSorterCompanion.ManagerPageContext With {
            .Engine = engine,
            .AutostartEnabled = Function() True,
            .FeatureEnabled = Function() featureOn,
            .SetFeatureEnabled = Sub(v) featureOn = v,
            .Parts = _parts,
            .Snapshot = Global.FastMediaSorterCompanion.ManagerSnapshotService.ForTests(
                ManagerFixture.BuildSnapshot("default", _parts, "sharing-exchange"))
        }
    End Function

    Public Function ViewerContext() As Global.fmsl.ViewerPageContext
        Dim prefs As New Global.fmsl.ModernViewerPreferences()
        Return New Global.fmsl.ViewerPageContext With {
            .Preferences = Function() prefs,
            .Applied = Sub() Return
        }
    End Function

    Public Shared Function TenThousandRows() As List(Of Object)
        Dim list As New List(Of Object)(10000)
        For i As Integer = 0 To 9999
            list.Add(New BenchRow With {
                .Id = "row-" & i.ToString(CultureInfo.InvariantCulture),
                .Group = "Group " & (i Mod 40).ToString("D2", CultureInfo.InvariantCulture),
                .C1 = "Item " & i.ToString(CultureInfo.InvariantCulture),
                .C2 = "Action " & (i Mod 5).ToString(CultureInfo.InvariantCulture),
                .C3 = "C:\Media\Folder_" & (i Mod 100).ToString(CultureInfo.InvariantCulture) & "\File_" & i.ToString(CultureInfo.InvariantCulture) & ".jpg",
                .C4 = "Daily 09:00",
                .C5 = "OK (0 errors)",
                .C6 = "Tomorrow 09:00"
            })
        Next
        Return list
    End Function

    Public NotInheritable Class BenchRow
        Public Property Id As String
        Public Property Group As String
        Public Property C1 As String
        Public Property C2 As String
        Public Property C3 As String
        Public Property C4 As String
        Public Property C5 As String
        Public Property C6 As String
    End Class

    Private Function CurrentProgramLanguage() As String
        Return If(_isManager, Global.FastMediaSorterCompanion.Localization.CurrentCode, Global.fmsl.Localization.CurrentCode)
    End Function

    Private Shared Function LoadHelpSurfaces() As Dictionary(Of String, HashSet(Of String))
        SyncLock HelpLock
            If _helpSurfaces IsNot Nothing Then Return _helpSurfaces
            Dim map As New Dictionary(Of String, HashSet(Of String))(StringComparer.Ordinal)
            Dim helpPath As String = RepoRoot.Combine("help-map.json")
            If File.Exists(helpPath) Then
                Using doc As JsonDocument = JsonDocument.Parse(File.ReadAllText(helpPath))
                    Dim surfacesEl As JsonElement
                    If doc.RootElement.TryGetProperty("surfaces", surfacesEl) AndAlso surfacesEl.ValueKind = JsonValueKind.Array Then
                        For Each item As JsonElement In surfacesEl.EnumerateArray()
                            Dim idEl As JsonElement
                            If Not item.TryGetProperty("id", idEl) OrElse idEl.ValueKind <> JsonValueKind.String Then Continue For
                            Dim id As String = idEl.GetString()
                            If String.IsNullOrEmpty(id) Then Continue For
                            Dim anchors As New HashSet(Of String)(StringComparer.Ordinal)
                            Dim pagesEl As JsonElement
                            If item.TryGetProperty("pages", pagesEl) AndAlso pagesEl.ValueKind = JsonValueKind.Array Then
                                For Each p As JsonElement In pagesEl.EnumerateArray()
                                    Dim pidEl As JsonElement
                                    If p.TryGetProperty("id", pidEl) AndAlso pidEl.ValueKind = JsonValueKind.String Then
                                        anchors.Add(pidEl.GetString())
                                    End If
                                Next
                            End If
                            Dim elemsEl As JsonElement
                            If item.TryGetProperty("elements", elemsEl) AndAlso elemsEl.ValueKind = JsonValueKind.Array Then
                                For Each el As JsonElement In elemsEl.EnumerateArray()
                                    Dim aEl As JsonElement
                                    If el.TryGetProperty("anchor", aEl) AndAlso aEl.ValueKind = JsonValueKind.String Then
                                        anchors.Add(aEl.GetString())
                                    End If
                                Next
                            End If
                            map(id) = anchors
                        Next
                    End If
                End Using
            End If
            _helpSurfaces = map
            Return _helpSurfaces
        End SyncLock
    End Function

    Private NotInheritable Class FixtureParts
        Implements IInstalledParts
        Public ReadOnly Property SetId As String Implements IInstalledParts.SetId
            Get
                Return "fixture"
            End Get
        End Property
        Public Function Has(partId As String) As Boolean Implements IInstalledParts.Has
            Return True
        End Function
    End Class

    Public Sub Dispose() Implements IDisposable.Dispose
        If Not _useLiveLocalization Then
            Global.fmsl.Localization.CurrentCode = _prevViewerLang
            Global.FastMediaSorterCompanion.Localization.CurrentCode = _prevManagerLang
        End If
        For Each d As String In _scratchDirs
            Try
                If Directory.Exists(d) Then Directory.Delete(d, True)
            Catch
            End Try
        Next
    End Sub

End Class
