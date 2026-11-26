Option Strict On

Imports System.Globalization
Imports System.IO
Imports System.Threading
Imports System.Windows
Imports System.Windows.Media
Imports System.Windows.Threading
Imports Fms.UiKit.Host
Imports Fms.UiKit.Spike
Imports Xunit.Sdk

Friend NotInheritable Class Sta

    Private Shared ReadOnly InitLock As New Object()
    Private Shared _dispatcher As Dispatcher

    Private Shared Function EnsureDispatcher() As Dispatcher
        SyncLock InitLock
            If _dispatcher IsNot Nothing AndAlso Not _dispatcher.HasShutdownStarted AndAlso Not _dispatcher.HasShutdownFinished Then
                Return _dispatcher
            End If
            Dim ready As New ManualResetEventSlim(False)
            Dim worker As New Thread(
                Sub()
                    _dispatcher = Dispatcher.CurrentDispatcher
                    ready.Set()
                    Dispatcher.Run()
                End Sub)
            worker.IsBackground = True
            worker.SetApartmentState(ApartmentState.STA)
            worker.Start()
            ready.Wait()
            Return _dispatcher
        End SyncLock
    End Function

    ''' <summary>Runs the body on the shared WPF STA thread with a live dispatcher and rethrows what it threw.</summary>
    Friend Shared Sub Run(body As Action)
        Dim disp As Dispatcher = EnsureDispatcher()
        Dim failure As Exception = Nothing
        disp.Invoke(
            Sub()
                Try
                    body()
                Catch ex As Exception
                    failure = ex
                End Try
            End Sub)
        If failure IsNot Nothing Then Throw New XunitException(failure.ToString())
    End Sub

    Friend Shared Sub PumpDispatcher()
        Dim frame As New DispatcherFrame()
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, New Action(Sub() frame.Continue = False))
        Dispatcher.PushFrame(frame)
    End Sub
End Class

Friend NotInheritable Class FixtureHost
    Implements IKitHost
    Implements IDisposable

    Private ReadOnly _glyphsDir As String
    Private ReadOnly _prevViewerLang As String
    Private ReadOnly _prevManagerLang As String
    Private ReadOnly _navStates As New Dictionary(Of String, NavState)(StringComparer.Ordinal)
    Private ReadOnly _listStates As New Dictionary(Of String, ListState)(StringComparer.Ordinal)
    Private ReadOnly _placements As New Dictionary(Of String, KitPlacement)(StringComparer.Ordinal)
    Private ReadOnly _scratchDirs As New List(Of String)()
    Private ReadOnly _strings As IKitStrings = New Global.fmsl.KitStrings()
    Private _language As String = "ru"
    Private _theme As String = "dark"
    Private _factor As Double = 1.0

    Public ReadOnly Property Timings As New List(Of Tuple(Of String, KitTimingKind, Double))()

    Public Sub New(Optional theme As String = "dark", Optional factor As Double = 1.0, Optional language As String = "ru")
        _glyphsDir = Path.Combine(HostTypeFacts.FindRepoRoot(), "assets", "glyphs")
        _prevViewerLang = Global.fmsl.Localization.CurrentCode
        _prevManagerLang = Global.FastMediaSorterCompanion.Localization.CurrentCode
        _theme = theme
        _factor = factor
        Me.Language = language
        SpikeOptions.Parse(Environment.GetEnvironmentVariable("FMS_UI_SPIKE"))
    End Sub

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
            Return _language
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
            Return _language
        End Get
    End Property

    Public ReadOnly Property UiCulture As CultureInfo Implements IKitHost.UiCulture
        Get
            Try
                Return New CultureInfo(If(String.Equals(_language, "pt", StringComparison.OrdinalIgnoreCase), "pt-BR", _language))
            Catch
                Return CultureInfo.InvariantCulture
            End Try
        End Get
    End Property

    Public ReadOnly Property IsRightToLeft As Boolean Implements IKitHost.IsRightToLeft
        Get
            Return Global.fmsl.Localization.IsRightToLeft()
        End Get
    End Property

    Public ReadOnly Property FontFamilyName As String Implements IKitHost.FontFamilyName
        Get
            Return Global.fmsl.Localization.FontFamily()
        End Get
    End Property

    Public Event LanguageChanged As EventHandler Implements IKitHost.LanguageChanged

    Public Function Palette() As KitPalette Implements IKitHost.Palette
        Select Case _theme.ToLowerInvariant()
            Case "light"
                Return New KitPalette(False, False, HostTypeFacts.LightBaseColors())
            Case "contrast"
                Return New KitPalette(False, True, HighContrastBaseColors())
            Case Else
                Return New KitPalette(True, False, HostTypeFacts.DarkBaseColors())
        End Select
    End Function

    Private Shared Function HighContrastBaseColors() As Dictionary(Of String, Color)
        Return New Dictionary(Of String, Color)(StringComparer.Ordinal) From {
            {"SurfaceWindow", Color.FromRgb(0, 0, 0)},
            {"SurfaceRaised", Color.FromRgb(0, 0, 0)},
            {"SurfaceSunken", Color.FromRgb(0, 0, 0)},
            {"SurfaceSelected", Color.FromRgb(&H1A, &HEB, &HFF)},
            {"Control", Color.FromRgb(0, 0, 0)},
            {"ControlHover", Color.FromRgb(0, 0, 0)},
            {"ControlPressed", Color.FromRgb(0, 0, 0)},
            {"Border", Color.FromRgb(&HFF, &HFF, &HFF)},
            {"TextPrimary", Color.FromRgb(&HFF, &HFF, &HFF)},
            {"TextMuted", Color.FromRgb(&HFF, &HFF, &HFF)},
            {"TextDisabled", Color.FromRgb(&H3F, &HF2, &H3F)},
            {"Accent", Color.FromRgb(&H1A, &HEB, &HFF)},
            {"AccentInk", Color.FromRgb(0, 0, 0)},
            {"Link", Color.FromRgb(&HFF, &HFF, &H0)},
            {"Info", Color.FromRgb(&HFF, &HFF, &HFF)},
            {"Success", Color.FromRgb(&HFF, &HFF, &HFF)},
            {"Warning", Color.FromRgb(&HFF, &HFF, &HFF)},
            {"Danger", Color.FromRgb(&HFF, &HFF, &HFF)}
        }
    End Function

    Public ReadOnly Property IsHighContrast As Boolean Implements IKitHost.IsHighContrast
        Get
            Return String.Equals(_theme, "contrast", StringComparison.OrdinalIgnoreCase)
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
            Return New FixtureParts()
        End Get
    End Property

    Public Function OpenAsset(logicalName As String) As Stream Implements IKitHost.OpenAsset
        If logicalName IsNot Nothing AndAlso logicalName.StartsWith("glyphs/", StringComparison.Ordinal) Then
            Dim p As String = Path.Combine(_glyphsDir, logicalName.Substring("glyphs/".Length))
            If File.Exists(p) Then Return File.OpenRead(p)
        End If
        Return Nothing
    End Function

    Public Function HelpExists(surfaceId As String, anchor As String) As Boolean Implements IKitHost.HelpExists
        Return Not String.IsNullOrEmpty(surfaceId)
    End Function

    Public Sub OpenHelp(surfaceId As String, anchor As String) Implements IKitHost.OpenHelp
    End Sub

    Public Function LoadNavState(contextKey As String) As NavState Implements IKitHost.LoadNavState
        Dim st As NavState = Nothing
        If contextKey IsNot Nothing AndAlso _navStates.TryGetValue(contextKey, st) Then Return st
        Return New NavState With {.Pages = New Dictionary(Of String, PageState)(StringComparer.Ordinal)}
    End Function

    Public Sub SaveNavState(contextKey As String, state As NavState) Implements IKitHost.SaveNavState
        If contextKey IsNot Nothing AndAlso state IsNot Nothing Then _navStates(contextKey) = state
    End Sub

    Public Function LoadListState(contextKey As String, listId As String) As ListState Implements IKitHost.LoadListState
        Dim st As ListState = Nothing
        If _listStates.TryGetValue(contextKey & "|" & listId, st) Then Return st
        Return Nothing
    End Function

    Public Sub SaveListState(contextKey As String, listId As String, state As ListState) Implements IKitHost.SaveListState
        _listStates(contextKey & "|" & listId) = state
    End Sub

    Public Function LoadPlacement(placementKey As String) As KitPlacement Implements IKitHost.LoadPlacement
        Dim p As KitPlacement = Nothing
        If placementKey IsNot Nothing AndAlso _placements.TryGetValue(placementKey, p) Then Return p
        Return New KitPlacement With {.IsEmpty = True}
    End Function

    Public Sub SavePlacement(placementKey As String, placement As KitPlacement) Implements IKitHost.SavePlacement
        If placementKey IsNot Nothing AndAlso placement IsNot Nothing Then _placements(placementKey) = placement
    End Sub

    Public Function SearchMatches(query As String, caption As String, hint As String, options As IEnumerable(Of String)) As Boolean Implements IKitHost.SearchMatches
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
            .SetFeatureEnabled = Sub(v) featureOn = v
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
        Global.fmsl.Localization.CurrentCode = _prevViewerLang
        Global.FastMediaSorterCompanion.Localization.CurrentCode = _prevManagerLang
        For Each d As String In _scratchDirs
            Try
                If Directory.Exists(d) Then Directory.Delete(d, True)
            Catch
            End Try
        Next
    End Sub

End Class
