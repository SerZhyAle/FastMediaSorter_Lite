#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Drawing
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Text.Json
Imports System.Windows.Forms
Imports Sza.UiKit.About
Imports Sza.UiKit.Help
Imports Sza.UiKit.Host
Imports Sza.UiKit.Theme
Imports Microsoft.Win32

''' <summary>IKitHost over the services both modern programs share. One instance per process.</summary>
Friend MustInherit Class KitHost
    Implements IKitHost
    Implements IKitPaletteBridge

    Private Const ViewGroupPrefix As String = "@view:"

    Private Shared _current As KitHost
    Private Shared ReadOnly CurrentLock As New Object()
    Private Shared ReadOnly ShippedHelpMap As New Lazy(Of KitHelpMap)(AddressOf LoadHelpMap)
    Private Shared ReadOnly ShippedIdentity As New Lazy(Of KitProductIdentity)(AddressOf LoadProductIdentity)

    Friend Shared ReadOnly Property HelpMap As KitHelpMap
        Get
            Return ShippedHelpMap.Value
        End Get
    End Property

    Friend Shared ReadOnly Property ProductIdentity As KitProductIdentity
        Get
            Return ShippedIdentity.Value
        End Get
    End Property

    Friend Shared Function ProductDisplayName() As String
        Dim identity As KitProductIdentity = ShippedIdentity.Value
        If identity.IsLoaded AndAlso Not String.IsNullOrWhiteSpace(identity.Product) Then
            Return identity.Product.Trim()
        End If
        Return ProductNames.Full
    End Function

    Private Shared Function LoadHelpMap() As KitHelpMap
        Dim map As KitHelpMap = KitHelpMap.LoadFromResource(GetType(KitHost).Assembly, KitHelpMap.DefaultResourceName)
        If map.IsLoaded Then Return map
        Dim diskPath As String = ContextHelp.FindHelpMapFile()
        If Not String.IsNullOrEmpty(diskPath) Then
            Return KitHelpMap.LoadFromFile(diskPath)
        End If
        Return map
    End Function

    Private Shared Function LoadProductIdentity() As KitProductIdentity
        Dim asm As System.Reflection.Assembly = GetType(KitHost).Assembly
        Using stream As Stream = asm.GetManifestResourceStream("identity-manifest.json")
            If stream IsNot Nothing Then Return KitProductIdentity.LoadFromStream(stream)
        End Using
        Return KitProductIdentity.EmptyDegraded("Embedded identity manifest resource not found: identity-manifest.json")
    End Function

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
        Return BuildPaletteBridge().Palette()
    End Function

    ''' <summary>The live bridge behind <see cref="Palette"/> (FMSWIN-1414): the 18 base roles of every
    ''' resolved theme come from the WinForms <see cref="ThemePalette"/> table - live SystemColors in
    ''' light and in a contrast session, the charcoal ladder with the darkened accent in dark - while the
    ''' kit owns the assembly (mode resolution, the contrast state mapping, derived roles). Rebuilt per
    ''' call so a system colour change is read the moment a surface paints, exactly as the WinForms
    ''' ThemeService reads its table live.</summary>
    Private Function BuildPaletteBridge() As KitPaletteBridge
        Dim perTheme As New Dictionary(Of String, IReadOnlyDictionary(Of String, System.Windows.Media.Color))(StringComparer.Ordinal)
        perTheme("light") = LiveThemeRoles(ThemePalette.Light, useLightSelected:=True, statusRolesAsTextPrimary:=False)
        perTheme("dark") = LiveThemeRoles(ThemePalette.Dark, useLightSelected:=False, statusRolesAsTextPrimary:=False)
        ' High contrast always resolves to the system colours (spec 060 rule 6): the live SystemColors
        ' of the contrast session themselves, and the four state roles take the live window-text colour
        ' (APP-STYLE 0.13 - a contrast theme never sees the product status literals; the state is told
        ' by glyph and accessible word). The host maps them itself because the bridge applies
        ' HighContrastBase before the per-theme overrides.
        perTheme("contrast") = LiveThemeRoles(ThemePalette.Light, useLightSelected:=False, statusRolesAsTextPrimary:=True)
        Dim bridge As New KitPaletteBridge(keyMap:=Nothing,
                                           themeRoleOverrides:=perTheme,
                                           extraResources:=AddressOf FmsEditorPalette.Populate)
        Dim mode As KitThemeMode
        Select Case ThemeService.Mode
            Case ThemeMode.Light : mode = KitThemeMode.Light
            Case ThemeMode.Dark : mode = KitThemeMode.Dark
            Case Else : mode = KitThemeMode.System
        End Select
        bridge.SetState(mode, Not ThemeService.IsDark, SystemInformation.HighContrast, force:=True)
        Return bridge
    End Function

    ''' <summary>The live base roles of one WinForms palette column, converted once to WPF colours.
    ''' The light column also takes the kit's selected surface (FMSWIN-0628: the value's one declaration
    ''' is <see cref="KitPalette.LightSelectedSurface"/>). A contrast column passes the live window-text
    ''' colour in the four state roles.</summary>
    Private Shared Function LiveThemeRoles(src As ThemePalette, useLightSelected As Boolean, statusRolesAsTextPrimary As Boolean) As IReadOnlyDictionary(Of String, System.Windows.Media.Color)
        Dim roles As New Dictionary(Of String, System.Windows.Media.Color)(18, StringComparer.Ordinal)
        Dim windowText As System.Drawing.Color = src.ColorOf(ThemeRole.TextPrimary)
        For Each roleObj As Object In [Enum].GetValues(GetType(ThemeRole))
            Dim role As ThemeRole = DirectCast(roleObj, ThemeRole)
            If role = ThemeRole.None Then Continue For
            Dim c As System.Drawing.Color = src.ColorOf(role)
            If statusRolesAsTextPrimary AndAlso
               (role = ThemeRole.Success OrElse role = ThemeRole.Info OrElse
                role = ThemeRole.Warning OrElse role = ThemeRole.Danger) Then
                c = windowText
            End If
            roles(role.ToString()) = System.Windows.Media.Color.FromArgb(c.A, c.R, c.G, c.B)
        Next
        If useLightSelected Then roles("SurfaceSelected") = KitPalette.LightSelectedSurface
        Return roles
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

    Public Event PartsChanged As EventHandler Implements IKitHost.PartsChanged

    Public Function HelpExists(surfaceId As String, anchor As String) As Boolean Implements IKitHost.HelpExists
        Return ShippedHelpMap.Value.HasTarget(surfaceId, anchor)
    End Function

    Public Sub OpenHelp(surfaceId As String, anchor As String) Implements IKitHost.OpenHelp
        If String.IsNullOrWhiteSpace(surfaceId) Then Return
        Dim target As KitHelpTarget = ShippedHelpMap.Value.Resolve(surfaceId, anchor)
        If target Is Nothing Then Return
        Dim hasLocal As Boolean = False
        Dim resolvedPage As String = ContextHelp.ResolveTopicRelative(target.HelpId, LanguageCode, target.Anchor, hasLocal)
        ' Device-check probe: delete when FMSWIN-0465 leaves BlockNeedUserTest.
        AppFileLogger.WriteLine($"FMSWIN-0465 help: surface={surfaceId} anchor={anchor} page={resolvedPage}")
        ContextHelp.OpenResolved(resolvedPage, hasLocal)
    End Sub

    Public Function LoadNavState(contextKey As String) As NavState Implements IKitHost.LoadNavState
        Dim result As New NavState With {
            .LastPageId = "",
            .Pages = New Dictionary(Of String, PageState)(StringComparer.Ordinal),
            .Sections = New Dictionary(Of String, Boolean)(StringComparer.Ordinal)
        }
        If String.IsNullOrWhiteSpace(contextKey) Then Return result
        Dim invalid As Boolean = False
        Dim ctx As SettingsUiContext = SettingsUiContext.Read(ReadStoredText(contextKey), invalid)
        result.LastPageId = ctx.LastPageId
        result.RailWidthUnits = Math.Max(0, ctx.RailWidthUnits)
        If ctx.NavSections IsNot Nothing Then
            For Each kv As KeyValuePair(Of String, Boolean) In ctx.NavSections
                If Not String.IsNullOrEmpty(kv.Key) Then
                    result.Sections(kv.Key) = kv.Value
                End If
            Next
        End If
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
        Dim outCtx As New SettingsUiContext With {
            .LastPageId = If(state.LastPageId, ""),
            .RailWidthUnits = Math.Max(0, state.RailWidthUnits)
        }
        ' Mapping point 1: keep unvisited pages from existing stored context.
        For Each kv As KeyValuePair(Of String, SettingsPageContext) In existing.Pages
            outCtx.Pages(kv.Key) = kv.Value
        Next
        If existing.NavSections IsNot Nothing Then
            For Each kv As KeyValuePair(Of String, Boolean) In existing.NavSections
                If Not String.IsNullOrEmpty(kv.Key) Then
                    outCtx.NavSections(kv.Key) = kv.Value
                End If
            Next
        End If
        If state.Sections IsNot Nothing Then
            For Each kv As KeyValuePair(Of String, Boolean) In state.Sections
                If Not String.IsNullOrEmpty(kv.Key) Then
                    outCtx.NavSections(kv.Key) = kv.Value
                End If
            Next
        End If
        If outCtx.NavSections.Count > 64 Then
            Dim capped As New Dictionary(Of String, Boolean)(64, StringComparer.Ordinal)
            For Each secKey As String In outCtx.NavSections.Keys.OrderBy(Function(k) k, StringComparer.Ordinal).Take(64)
                capped(secKey) = outCtx.NavSections(secKey)
            Next
            outCtx.NavSections = capped
        End If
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

    ''' <summary>The two panes of window «Файлы» keep one column set (spec 04, slice 23-Q): every state id
    ''' <c>files.pane.*</c> is the one list of the record <c>files_Lists</c>. True when it mapped.</summary>
    Private Shared Function MapFilePaneState(ByRef contextKey As String, ByRef listId As String) As Boolean
        If Not contextKey.StartsWith("files.pane.", StringComparison.Ordinal) Then Return False
        contextKey = "files"
        listId = "files.pane.list"
        Return True
    End Function

    Public Function LoadListState(contextKey As String, listId As String) As ListState Implements IKitHost.LoadListState
        If String.IsNullOrWhiteSpace(contextKey) OrElse String.IsNullOrWhiteSpace(listId) Then Return Nothing
        Dim isFilePane As Boolean = MapFilePaneState(contextKey, listId)
        Dim raw As String = ReadStoredText(contextKey & "_Lists")
        If String.IsNullOrWhiteSpace(raw) Then Return Nothing
        Try
            Dim map = JsonSerializer.Deserialize(Of Dictionary(Of String, ListState))(raw)
            Dim found As ListState = Nothing
            If map IsNot Nothing AndAlso map.TryGetValue(listId, found) Then
                ' Each pane has its own view mode, held in the program's preferences.
                If isFilePane AndAlso found IsNot Nothing Then found.Presentation = Nothing
                Return found
            End If
        Catch
        End Try
        Return Nothing
    End Function

    Public Sub SaveListState(contextKey As String, listId As String, state As ListState) Implements IKitHost.SaveListState
        If String.IsNullOrWhiteSpace(contextKey) OrElse String.IsNullOrWhiteSpace(listId) OrElse state Is Nothing Then Return
        If MapFilePaneState(contextKey, listId) Then
            ' The panes' columns are computed, so no width is stored; the caller keeps its own object untouched.
            state = New ListState With {
                .Visible = state.Visible,
                .Order = state.Order,
                .SortColumn = state.SortColumn,
                .SortDescending = state.SortDescending,
                .Facets = state.Facets
            }
        End If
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
        If String.Equals(placementKey, "Editor", StringComparison.Ordinal) Then
            Return LoadEditorPlacement(empty)
        End If
        If String.Equals(placementKey, "PicturePanel", StringComparison.Ordinal) Then
            Return LoadPicturePanelPlacement(empty)
        End If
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
        If String.Equals(placementKey, "Editor", StringComparison.Ordinal) Then
            SaveEditorPlacement(placement)
            Return
        End If
        If String.Equals(placementKey, "PicturePanel", StringComparison.Ordinal) Then
            SavePicturePanelPlacement(placement)
            Return
        End If
        Dim stateText As String = If(placement.Maximized, WindowPlacement.StateMaximized, WindowPlacement.StateNormal)
        Dim text As String = String.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3},0,{4}",
                                           placement.Left, placement.Top, placement.Width, placement.Height, stateText)
        WriteStoredText(placementKey, text)
    End Sub

    Private Function LoadEditorPlacement(empty As KitPlacement) As KitPlacement
        Dim widthVal, heightVal, leftVal, topVal As Integer
        If Not Integer.TryParse(ReadStoredText("EditorWidth"), NumberStyles.Integer, CultureInfo.InvariantCulture, widthVal) OrElse
           Not Integer.TryParse(ReadStoredText("EditorHeight"), NumberStyles.Integer, CultureInfo.InvariantCulture, heightVal) OrElse
           widthVal <= 0 OrElse heightVal <= 0 Then
            Return empty
        End If
        If Not Integer.TryParse(ReadStoredText("EditorLeft"), NumberStyles.Integer, CultureInfo.InvariantCulture, leftVal) OrElse
           Not Integer.TryParse(ReadStoredText("EditorTop"), NumberStyles.Integer, CultureInfo.InvariantCulture, topVal) Then
            Return empty
        End If

        Dim savedDpi As Integer = WindowPlacement.ParseDpi(ReadStoredText("EditorDpi"))
        Dim targetDpi As Integer = EffectivePlacementDpi()
        Dim scaled As Size = WindowPlacement.SizeForDpi(widthVal, heightVal, savedDpi, targetDpi)
        Dim rect As New Rectangle(leftVal, topVal, scaled.Width, scaled.Height)
        If Not SystemInformation.VirtualScreen.IntersectsWith(rect) Then Return empty

        Dim placed As Rectangle = WindowPlacement.Place(rect, WindowPlacement.CurrentWorkAreas())
        Return New KitPlacement With {
            .IsEmpty = False,
            .Left = placed.Left,
            .Top = placed.Top,
            .Width = placed.Width,
            .Height = placed.Height,
            .Maximized = False
        }
    End Function

    Private Sub SaveEditorPlacement(placement As KitPlacement)
        WriteStoredText("EditorLeft", placement.Left.ToString(CultureInfo.InvariantCulture))
        WriteStoredText("EditorTop", placement.Top.ToString(CultureInfo.InvariantCulture))
        WriteStoredText("EditorWidth", placement.Width.ToString(CultureInfo.InvariantCulture))
        WriteStoredText("EditorHeight", placement.Height.ToString(CultureInfo.InvariantCulture))
        WriteStoredText("EditorDpi", EffectivePlacementDpi().ToString(CultureInfo.InvariantCulture))
    End Sub

    Private Function LoadPicturePanelPlacement(empty As KitPlacement) As KitPlacement
        Dim widthVal, heightVal, leftVal, topVal As Integer
        If Not Integer.TryParse(ReadStoredText("PicturePanelWidth"), NumberStyles.Integer, CultureInfo.InvariantCulture, widthVal) OrElse
           Not Integer.TryParse(ReadStoredText("PicturePanelHeight"), NumberStyles.Integer, CultureInfo.InvariantCulture, heightVal) OrElse
           widthVal < 320 OrElse heightVal < 200 Then
            Return empty
        End If
        If Not Integer.TryParse(ReadStoredText("PicturePanelLeft"), NumberStyles.Integer, CultureInfo.InvariantCulture, leftVal) OrElse
           Not Integer.TryParse(ReadStoredText("PicturePanelTop"), NumberStyles.Integer, CultureInfo.InvariantCulture, topVal) Then
            Return empty
        End If

        Dim savedDpi As Integer = WindowPlacement.ParseDpi(ReadStoredText("PicturePanelDpi"))
        Dim targetDpi As Integer = EffectivePlacementDpi()
        Dim scaled As Size = WindowPlacement.SizeForDpi(widthVal, heightVal, savedDpi, targetDpi)
        Dim rect As New Rectangle(leftVal, topVal, scaled.Width, scaled.Height)
        If Not SystemInformation.VirtualScreen.IntersectsWith(rect) Then Return empty

        Dim placed As Rectangle = WindowPlacement.Place(rect, WindowPlacement.CurrentWorkAreas())
        Return New KitPlacement With {
            .IsEmpty = False,
            .Left = placed.Left,
            .Top = placed.Top,
            .Width = placed.Width,
            .Height = placed.Height,
            .Maximized = False
        }
    End Function

    Private Sub SavePicturePanelPlacement(placement As KitPlacement)
        WriteStoredText("PicturePanelLeft", placement.Left.ToString(CultureInfo.InvariantCulture))
        WriteStoredText("PicturePanelTop", placement.Top.ToString(CultureInfo.InvariantCulture))
        If placement.Width >= 320 Then WriteStoredText("PicturePanelWidth", placement.Width.ToString(CultureInfo.InvariantCulture))
        If placement.Height >= 200 Then WriteStoredText("PicturePanelHeight", placement.Height.ToString(CultureInfo.InvariantCulture))
        WriteStoredText("PicturePanelDpi", EffectivePlacementDpi().ToString(CultureInfo.InvariantCulture))
    End Sub

    Private Function EffectivePlacementDpi() As Integer
        Dim baseDpi As Double = 96.0
        Try
            Using g As Graphics = Graphics.FromHwnd(IntPtr.Zero)
                If g.DpiX > 0.0F Then baseDpi = CDbl(g.DpiX)
            End Using
        Catch
        End Try
        Dim factor As Double = Math.Max(0.5, InterfaceFactor() * CDbl(UiSizing.CurrentTextFactor()))
        Return Math.Max(72, CInt(Math.Round(baseDpi * factor)))
    End Function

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

    Public Function PaletteKeyMap() As IReadOnlyDictionary(Of String, String) Implements IKitPaletteBridge.PaletteKeyMap
        ' The live bridge carries no host key aliases (FMSWIN-1414): every WPF surface reads Theme.* names.
        Return BuildPaletteBridge().PaletteKeyMap()
    End Function

    Public Sub PopulateExtraResources(palette As KitPalette, target As System.Windows.ResourceDictionary) Implements IKitPaletteBridge.PopulateExtraResources
        ' The FMS editor surround (FMSWIN-0715) rides the bridge's one configuration point
        ' (extraResources in BuildPaletteBridge); the kit reaches it through this host-as-bridge method.
        BuildPaletteBridge().PopulateExtraResources(palette, target)
    End Sub

    Protected Sub OnScaleChanged()
        RaiseEvent ScaleChanged(Me, EventArgs.Empty)
    End Sub

    ''' <summary>The program calls it after it changed an installed part or a feature gate.</summary>
    Public Sub ReportPartsChanged()
        RaiseEvent PartsChanged(Me, EventArgs.Empty)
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
        Sza.UiKit.Shell.KitApp.CloseAll()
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
