#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Drawing
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Text.Json
Imports System.Windows.Forms
Imports Fms.UiKit.Host
Imports Microsoft.Win32

''' <summary>IKitHost over the services both modern programs share. One instance per process.</summary>
Friend MustInherit Class KitHost
    Implements IKitHost

    Private Const ViewGroupPrefix As String = "@view:"

    Private Shared _current As KitHost
    Private Shared ReadOnly CurrentLock As New Object()

    Private ReadOnly _strings As IKitStrings = New KitStrings()
    Private _lastTextFactor As Single = UiSizing.CurrentTextFactor()
    Private _lastHighContrast As Boolean = SystemInformation.HighContrast

    Protected Sub New()
        AddHandler ThemeService.Changed, AddressOf OnThemeServiceChanged
        AddHandler Localization.CodeChanged, AddressOf OnLocalizationCodeChanged
        AddHandler SystemEvents.UserPreferenceChanged, AddressOf OnUserPreferenceChanged
        AddHandler Application.ApplicationExit, AddressOf OnApplicationExit
    End Sub

    Friend Shared ReadOnly Property Current As KitHost
        Get
            SyncLock CurrentLock
                If _current Is Nothing Then _current = KitHostProgram.CreateHost()
                Return _current
            End SyncLock
        End Get
    End Property

    Public ReadOnly Property Strings As IKitStrings Implements IKitHost.Strings
        Get
            Return _strings
        End Get
    End Property

    Public ReadOnly Property LanguageCode As String Implements IKitHost.LanguageCode
        Get
            Return Localization.CurrentCode
        End Get
    End Property

    Public ReadOnly Property UiCulture As CultureInfo Implements IKitHost.UiCulture
        Get
            Dim code As String = Localization.CurrentCode
            If String.Equals(code, "pt", StringComparison.OrdinalIgnoreCase) Then code = "pt-BR"
            Try
                Return New CultureInfo(code)
            Catch
                Return CultureInfo.InvariantCulture
            End Try
        End Get
    End Property

    Public ReadOnly Property IsRightToLeft As Boolean Implements IKitHost.IsRightToLeft
        Get
            Return Localization.IsRightToLeft()
        End Get
    End Property

    Public ReadOnly Property FontFamilyName As String Implements IKitHost.FontFamilyName
        Get
            Return Localization.FontFamily()
        End Get
    End Property

    Public Event LanguageChanged As EventHandler Implements IKitHost.LanguageChanged

    Public Function Palette() As KitPalette Implements IKitHost.Palette
        Dim src As ThemePalette = ThemeService.Palette
        Dim hc As Boolean = SystemInformation.HighContrast
        Dim base As New Dictionary(Of String, System.Windows.Media.Color)(18, StringComparer.Ordinal)

        For Each roleObj As Object In [Enum].GetValues(GetType(ThemeRole))
            Dim role As ThemeRole = DirectCast(roleObj, ThemeRole)
            If role = ThemeRole.None Then Continue For
            Dim c As Color = src.ColorOf(role)
            base(role.ToString()) = System.Windows.Media.Color.FromArgb(c.A, c.R, c.G, c.B)
        Next

        If Not src.IsDark AndAlso Not hc Then
            base("SurfaceSelected") = System.Windows.Media.Color.FromRgb(&HCC, &HE4, &HF7)
            base("Warning") = System.Windows.Media.Color.FromRgb(&HC7, &H5B, &H0)
        End If

        Return New KitPalette(src.IsDark, hc, base)
    End Function

    Public ReadOnly Property IsHighContrast As Boolean Implements IKitHost.IsHighContrast
        Get
            Return SystemInformation.HighContrast
        End Get
    End Property

    Public Event ThemeChanged As EventHandler Implements IKitHost.ThemeChanged

    Public Function Metrics() As KitMetrics Implements IKitHost.Metrics
        Dim factor As Double = InterfaceFactor() * CDbl(UiSizing.CurrentTextFactor())
        Dim m As KitMetrics = KitMetrics.ForProfile(Profile, factor)
        If Profile = KitProfile.Ordinary Then
            Dim tok As UiSizeTokens = UiSizing.Tokens(UiInputProfile.Pointer, UiDensity.Ordinary)
            m.ControlHeight = tok.Target * factor
            m.RowHeight = tok.Target * factor
            m.EditorRowHeight = tok.Target * factor
            m.GroupHeaderHeight = tok.Target * factor
            m.CheckSize = tok.CheckBox * factor
            m.ButtonPadX = tok.PaddingX * factor
        End If
        Return m
    End Function

    Public Event ScaleChanged As EventHandler Implements IKitHost.ScaleChanged

    Public Function HelpExists(surfaceId As String, anchor As String) As Boolean Implements IKitHost.HelpExists
        If String.IsNullOrWhiteSpace(surfaceId) Then Return False
        Dim inv = ContextHelp.Inventory
        If inv Is Nothing OrElse inv.surfaces Is Nothing Then Return False
        Dim surface = inv.surfaces.FirstOrDefault(Function(s) String.Equals(s.id, surfaceId, StringComparison.Ordinal))
        If surface Is Nothing Then Return False
        If String.IsNullOrEmpty(anchor) Then Return True
        If surface.elements IsNot Nothing AndAlso
           surface.elements.Any(Function(el) el IsNot Nothing AndAlso String.Equals(el.anchor, anchor, StringComparison.Ordinal)) Then
            Return True
        End If
        If surface.pages IsNot Nothing AndAlso
           surface.pages.Any(Function(pg) pg IsNot Nothing AndAlso String.Equals(pg.anchor, anchor, StringComparison.Ordinal)) Then
            Return True
        End If
        Return False
    End Function

    Public Sub OpenHelp(surfaceId As String, anchor As String) Implements IKitHost.OpenHelp
        If String.IsNullOrWhiteSpace(surfaceId) Then Return
        ContextHelp.Open(surfaceId, LanguageCode, anchor)
    End Sub

    Public Function LoadNavState(contextKey As String) As NavState Implements IKitHost.LoadNavState
        Dim result As New NavState With {
            .LastPageId = "",
            .Pages = New Dictionary(Of String, PageState)(StringComparer.Ordinal)
        }
        If String.IsNullOrWhiteSpace(contextKey) Then Return result
        Dim invalid As Boolean = False
        Dim ctx As SettingsUiContext = SettingsUiContext.Read(ReadStoredText(contextKey), invalid)
        result.LastPageId = ctx.LastPageId
        For Each kv As KeyValuePair(Of String, SettingsPageContext) In ctx.Pages
            Dim ps As New PageState With {
                .Groups = New Dictionary(Of String, Boolean)(StringComparer.Ordinal),
                .AnchorId = kv.Value.AnchorId,
                .AnchorOffset = kv.Value.AnchorOffsetLogical,
                .FocusId = kv.Value.FocusId,
                .View = ""
            }
            For Each g As KeyValuePair(Of String, Boolean) In kv.Value.Groups
                If g.Key.StartsWith(ViewGroupPrefix, StringComparison.Ordinal) Then
                    If String.IsNullOrEmpty(ps.View) AndAlso g.Value Then
                        ps.View = g.Key.Substring(ViewGroupPrefix.Length)
                    End If
                Else
                    ps.Groups(g.Key) = g.Value
                End If
            Next
            result.Pages(kv.Key) = ps
        Next
        Return result
    End Function

    Public Sub SaveNavState(contextKey As String, state As NavState) Implements IKitHost.SaveNavState
        If String.IsNullOrWhiteSpace(contextKey) OrElse state Is Nothing Then Return
        Dim invalid As Boolean = False
        Dim existing As SettingsUiContext = SettingsUiContext.Read(ReadStoredText(contextKey), invalid)
        Dim outCtx As New SettingsUiContext With {.LastPageId = If(state.LastPageId, "")}
        ' Mapping point 1: keep unvisited pages from existing stored context.
        For Each kv As KeyValuePair(Of String, SettingsPageContext) In existing.Pages
            outCtx.Pages(kv.Key) = kv.Value
        Next
        If state.Pages IsNot Nothing Then
            For Each kv As KeyValuePair(Of String, PageState) In state.Pages
                Dim prev As SettingsPageContext = Nothing
                existing.Pages.TryGetValue(kv.Key, prev)
                Dim offsetClamped As Integer = Math.Max(-4096, Math.Min(4096, CInt(Math.Round(kv.Value.AnchorOffset))))
                Dim pageCtx As New SettingsPageContext With {
                    .NavExpanded = If(prev IsNot Nothing, prev.NavExpanded, False),
                    .AnchorId = If(kv.Value.AnchorId, ""),
                    .AnchorOffsetLogical = offsetClamped,
                    .FocusId = If(kv.Value.FocusId, "")
                }
                If kv.Value.Groups IsNot Nothing Then
                    Dim orderedKeys As List(Of String) = kv.Value.Groups.Keys.OrderBy(Function(k) k, StringComparer.Ordinal).Take(63).ToList()
                    For Each gKey As String In orderedKeys
                        pageCtx.Groups(gKey) = kv.Value.Groups(gKey)
                    Next
                End If
                If Not String.IsNullOrEmpty(kv.Value.View) Then
                    pageCtx.Groups(ViewGroupPrefix & kv.Value.View) = True
                End If
                outCtx.Pages(kv.Key) = pageCtx
            Next
        End If
        WriteStoredText(contextKey, outCtx.ToJson())
    End Sub

    Public Function LoadListState(contextKey As String, listId As String) As ListState Implements IKitHost.LoadListState
        If String.IsNullOrWhiteSpace(contextKey) OrElse String.IsNullOrWhiteSpace(listId) Then Return Nothing
        Dim raw As String = ReadStoredText(contextKey & "_Lists")
        If String.IsNullOrWhiteSpace(raw) Then Return Nothing
        Try
            Dim map = JsonSerializer.Deserialize(Of Dictionary(Of String, ListState))(raw)
            Dim found As ListState = Nothing
            If map IsNot Nothing AndAlso map.TryGetValue(listId, found) Then Return found
        Catch
        End Try
        Return Nothing
    End Function

    Public Sub SaveListState(contextKey As String, listId As String, state As ListState) Implements IKitHost.SaveListState
        If String.IsNullOrWhiteSpace(contextKey) OrElse String.IsNullOrWhiteSpace(listId) OrElse state Is Nothing Then Return
        Dim key As String = contextKey & "_Lists"
        Dim map As Dictionary(Of String, ListState) = Nothing
        Dim raw As String = ReadStoredText(key)
        If Not String.IsNullOrWhiteSpace(raw) Then
            Try
                map = JsonSerializer.Deserialize(Of Dictionary(Of String, ListState))(raw)
            Catch
            End Try
        End If
        If map Is Nothing Then map = New Dictionary(Of String, ListState)(StringComparer.Ordinal)
        map(listId) = state
        Try
            WriteStoredText(key, JsonSerializer.Serialize(map))
        Catch ex As Exception
            AppFileLogger.LogException("KitHost save list state", ex)
        End Try
    End Sub

    Public Overridable Function LoadPlacement(placementKey As String) As KitPlacement Implements IKitHost.LoadPlacement
        Dim empty As New KitPlacement With {.IsEmpty = True}
        If String.IsNullOrWhiteSpace(placementKey) Then Return empty
        Dim raw As String = ReadStoredText(placementKey)
        If String.IsNullOrWhiteSpace(raw) Then Return empty
        Dim parts As String() = raw.Split(","c)
        If parts.Length < 6 Then Return empty
        Dim leftVal, topVal, widthVal, heightVal, dpiVal As Integer
        If Not Integer.TryParse(parts(0), NumberStyles.Integer, CultureInfo.InvariantCulture, leftVal) Then Return empty
        If Not Integer.TryParse(parts(1), NumberStyles.Integer, CultureInfo.InvariantCulture, topVal) Then Return empty
        If Not Integer.TryParse(parts(2), NumberStyles.Integer, CultureInfo.InvariantCulture, widthVal) Then Return empty
        If Not Integer.TryParse(parts(3), NumberStyles.Integer, CultureInfo.InvariantCulture, heightVal) Then Return empty
        If Not Integer.TryParse(parts(4), NumberStyles.Integer, CultureInfo.InvariantCulture, dpiVal) Then Return empty
        If widthVal <= 0 OrElse heightVal <= 0 Then Return empty
        Dim stateText As String = parts(5).Trim()
        Dim placed As Rectangle = WindowPlacement.Place(New Rectangle(leftVal, topVal, widthVal, heightVal), WindowPlacement.CurrentWorkAreas())
        Return New KitPlacement With {
            .IsEmpty = False,
            .Left = placed.Left,
            .Top = placed.Top,
            .Width = placed.Width,
            .Height = placed.Height,
            .Maximized = String.Equals(stateText, WindowPlacement.StateMaximized, StringComparison.OrdinalIgnoreCase)
        }
    End Function

    Public Overridable Sub SavePlacement(placementKey As String, placement As KitPlacement) Implements IKitHost.SavePlacement
        If String.IsNullOrWhiteSpace(placementKey) OrElse placement Is Nothing OrElse placement.IsEmpty Then Return
        Dim stateText As String = If(placement.Maximized, WindowPlacement.StateMaximized, WindowPlacement.StateNormal)
        Dim text As String = String.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3},0,{4}",
                                           placement.Left, placement.Top, placement.Width, placement.Height, stateText)
        WriteStoredText(placementKey, text)
    End Sub

    Public Function SearchMatches(query As String, caption As String, hint As String,
                                  options As IEnumerable(Of String)) As Boolean Implements IKitHost.SearchMatches
        Dim opts As IEnumerable(Of String) = If(options, Array.Empty(Of String)())
        Return SettingsSearchRules.Matches(If(query, ""), If(caption, ""), If(hint, ""), opts, UiCulture)
    End Function

    Public Function TimingBegin() As Long Implements IKitHost.TimingBegin
        Return UiTiming.Begin()
    End Function

    Public Sub TimingComplete(name As String, kind As KitTimingKind, startTicks As Long) Implements IKitHost.TimingComplete
        Dim mapped As UiTimingKind
        Select Case kind
            Case KitTimingKind.FirstVisit : mapped = UiTimingKind.PageFirst
            Case KitTimingKind.RepeatVisit : mapped = UiTimingKind.PageRepeat
            Case Else : mapped = UiTimingKind.Dialog
        End Select
        UiTiming.CompleteNow(name, mapped, startTicks)
    End Sub

    Public Sub ApplyTitleBar(hwnd As IntPtr) Implements IKitHost.ApplyTitleBar
        ThemeApplier.ApplyTitleBar(hwnd, ThemeService.IsDark)
    End Sub

    Public Sub EnableModelessKeyboard(window As System.Windows.Window) Implements IKitHost.EnableModelessKeyboard
        If window Is Nothing Then Return
        System.Windows.Forms.Integration.ElementHost.EnableModelessKeyboardInterop(window)
    End Sub

    Public Function IdentityInk(name As String) As System.Windows.Media.Color? Implements IKitHost.IdentityInk
        If String.IsNullOrEmpty(name) Then Return Nothing
        Dim ink As System.Drawing.Color
        If Not SettingsNavIconPalette.TryGetInk(name, ThemeService.IsDark, ink) Then Return Nothing
        Return System.Windows.Media.Color.FromArgb(ink.A, ink.R, ink.G, ink.B)
    End Function

    Protected Sub OnScaleChanged()
        RaiseEvent ScaleChanged(Me, EventArgs.Empty)
    End Sub

    Private Sub OnThemeServiceChanged(sender As Object, e As EventArgs)
        RaiseEvent ThemeChanged(Me, EventArgs.Empty)
    End Sub

    Private Sub OnLocalizationCodeChanged(sender As Object, e As EventArgs)
        RaiseEvent LanguageChanged(Me, EventArgs.Empty)
    End Sub

    Private Sub OnUserPreferenceChanged(sender As Object, e As UserPreferenceChangedEventArgs)
        Dim hcNow As Boolean = SystemInformation.HighContrast
        If hcNow <> _lastHighContrast Then
            _lastHighContrast = hcNow
            RaiseEvent ThemeChanged(Me, EventArgs.Empty)
        End If
        Dim tfNow As Single = UiSizing.CurrentTextFactor()
        If Math.Abs(tfNow - _lastTextFactor) > 0.001F Then
            _lastTextFactor = tfNow
            OnScaleChanged()
        End If
    End Sub

    Private Sub OnApplicationExit(sender As Object, e As EventArgs)
        Fms.UiKit.Shell.KitApp.CloseAll()
    End Sub

    Public MustOverride ReadOnly Property Profile As KitProfile Implements IKitHost.Profile
    Public MustOverride ReadOnly Property Parts As IInstalledParts Implements IKitHost.Parts
    Public MustOverride Function OpenAsset(logicalName As String) As Stream Implements IKitHost.OpenAsset
    Public MustOverride Sub PrepareDialog(dialogHwnd As IntPtr, ownerHwnd As IntPtr) Implements IKitHost.PrepareDialog
    Protected MustOverride Function InterfaceFactor() As Double
    Protected MustOverride Function ReadStoredText(name As String) As String
    Protected MustOverride Sub WriteStoredText(name As String, value As String)

End Class
#End If
