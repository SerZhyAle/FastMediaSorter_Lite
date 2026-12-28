Imports System.Collections.ObjectModel
Imports System.Globalization
Imports System.IO
Imports System.Text.Json
Imports System.Windows
Imports System.Windows.Media
Imports Sza.UiKit.Host

Namespace Theme

    ''' <summary>The three APP-STYLE / APP-SETTINGS theme modes. System is the default.</summary>
    Public Enum KitThemeMode
        System = 0
        Light = 1
        Dark = 2
    End Enum

    ''' <summary>Default reusable <see cref="IKitPaletteBridge"/> implementing APP-SETTINGS rule 6 and
    ''' APP-STYLE 0.17 over <see cref="KitThemes"/> or a parsed <c>uikit-tokens.json</c> document.
    ''' High contrast always wins over mode selection. Explicit role overrides win for light/dark (and
    ''' <c>themeRoleOverrides("contrast")</c> for high contrast); missing roles and overrides fall back
    ''' to kit defaults.</summary>
    Public NotInheritable Class KitPaletteBridge
        Implements IKitPaletteBridge

        ''' <summary>Shared setting key name matching ThemeModes.SettingValue ("UiTheme").</summary>
        Public Const SettingValue As String = "UiTheme"

        Private Shared ReadOnly _appStyleAliases As IReadOnlyDictionary(Of String, String) = BuildAppStyleAliases()

        Private ReadOnly _tokenPalettes As Dictionary(Of String, TokenThemeEntry)
        Private ReadOnly _keyMap As IReadOnlyDictionary(Of String, String)
        Private ReadOnly _globalRoleOverrides As Dictionary(Of String, Color)
        Private ReadOnly _themeRoleOverrides As Dictionary(Of String, Dictionary(Of String, Color))
        Private ReadOnly _extraResources As Action(Of KitPalette, ResourceDictionary)

        Private _mode As KitThemeMode = KitThemeMode.System
        Private _systemAppsUseLight As Boolean = True
        Private _isHighContrast As Boolean = False
        Private _resolvedThemeName As String = "light"

        ''' <summary>Raised when the resolved theme name changes or <see cref="SetState"/> passes <c>force:=True</c>.</summary>
        Public Event ThemeChanged As EventHandler

        Private NotInheritable Class TokenThemeEntry
            Public ReadOnly IsDark As Boolean
            Public ReadOnly IsHighContrast As Boolean
            Public ReadOnly BaseRoles As Dictionary(Of String, Color)

            Public Sub New(isDark As Boolean, isHighContrast As Boolean, baseRoles As Dictionary(Of String, Color))
                Me.IsDark = isDark
                Me.IsHighContrast = isHighContrast
                Me.BaseRoles = baseRoles
            End Sub
        End Class

        Public Sub New(Optional keyMap As IReadOnlyDictionary(Of String, String) = Nothing,
                       Optional roleOverrides As IReadOnlyDictionary(Of String, Color) = Nothing,
                       Optional themeRoleOverrides As IReadOnlyDictionary(Of String, IReadOnlyDictionary(Of String, Color)) = Nothing,
                       Optional extraResources As Action(Of KitPalette, ResourceDictionary) = Nothing,
                       Optional includeAppStyleAliases As Boolean = False)
            Me.New(Nothing, keyMap, roleOverrides, themeRoleOverrides, extraResources, includeAppStyleAliases)
        End Sub

        Private Sub New(tokenPalettes As Dictionary(Of String, TokenThemeEntry),
                        keyMap As IReadOnlyDictionary(Of String, String),
                        roleOverrides As IReadOnlyDictionary(Of String, Color),
                        themeRoleOverrides As IReadOnlyDictionary(Of String, IReadOnlyDictionary(Of String, Color)),
                        extraResources As Action(Of KitPalette, ResourceDictionary),
                        includeAppStyleAliases As Boolean)
            _tokenPalettes = tokenPalettes
            _keyMap = MergeKeyMaps(includeAppStyleAliases, keyMap)
            _globalRoleOverrides = NormalizeRoleOverrides(roleOverrides)
            _themeRoleOverrides = NormalizeThemeRoleOverrides(themeRoleOverrides)
            _extraResources = extraResources
            _resolvedThemeName = ResolveThemeName(_mode, _systemAppsUseLight, _isHighContrast)
        End Sub

        ''' <summary>Canonical APP-STYLE dotted role names (the 24 entries of <see cref="KitPalette.AppStyleRoleMap"/>
        ''' plus APP-STYLE 0.16 aliases selection.fill, selection.ink, status.info.fill, status.locked.fill)
        ''' mapped onto the existing 42 <see cref="KitPalette"/> role names.</summary>
        Public Shared ReadOnly Property AppStyleRoleAliases As IReadOnlyDictionary(Of String, String)
            Get
                Return _appStyleAliases
            End Get
        End Property

        Private Shared Function BuildAppStyleAliases() As IReadOnlyDictionary(Of String, String)
            Dim map As New Dictionary(Of String, String)(StringComparer.Ordinal)
            For Each pair As KeyValuePair(Of String, String) In KitPalette.AppStyleRoleMap
                map(pair.Key) = pair.Value
            Next
            map("selection.fill") = "SelectionFill"
            map("selection.ink") = "SelectionInk"
            map("status.info.fill") = "InfoTint"
            map("status.locked.fill") = "LockTint"
            Return New ReadOnlyDictionary(Of String, String)(map)
        End Function

        Private Shared Function MergeKeyMaps(includeAppStyleAliases As Boolean,
                                             customKeyMap As IReadOnlyDictionary(Of String, String)) As IReadOnlyDictionary(Of String, String)
            If Not includeAppStyleAliases AndAlso (customKeyMap Is Nothing OrElse customKeyMap.Count = 0) Then
                Return Nothing
            End If
            Dim merged As New Dictionary(Of String, String)(StringComparer.Ordinal)
            If includeAppStyleAliases Then
                For Each pair As KeyValuePair(Of String, String) In _appStyleAliases
                    merged(pair.Key) = pair.Value
                Next
            End If
            If customKeyMap IsNot Nothing Then
                For Each pair As KeyValuePair(Of String, String) In customKeyMap
                    If Not String.IsNullOrWhiteSpace(pair.Key) AndAlso Not String.IsNullOrWhiteSpace(pair.Value) Then
                        merged(pair.Key) = ResolveAnyRoleName(pair.Value)
                    End If
                Next
            End If
            Return If(merged.Count = 0, Nothing, New ReadOnlyDictionary(Of String, String)(merged))
        End Function

        Private Shared Function ResolveAnyRoleName(name As String) As String
            Dim mapped As String = Nothing
            If _appStyleAliases.TryGetValue(name, mapped) Then Return mapped
            Return name
        End Function

        Private Shared Function ResolveBaseRoleName(name As String) As String
            If String.IsNullOrWhiteSpace(name) Then Return Nothing
            Dim candidate As String = ResolveAnyRoleName(name.Trim())
            For Each role As String In KitPalette.BaseRoles
                If String.Equals(role, candidate, StringComparison.Ordinal) Then
                    Return role
                End If
            Next
            Return Nothing
        End Function

        Private Shared Function NormalizeRoleOverrides(source As IReadOnlyDictionary(Of String, Color)) As Dictionary(Of String, Color)
            If source Is Nothing OrElse source.Count = 0 Then Return Nothing
            Dim normalized As New Dictionary(Of String, Color)(StringComparer.Ordinal)
            For Each pair As KeyValuePair(Of String, Color) In source
                Dim role As String = ResolveBaseRoleName(pair.Key)
                If role IsNot Nothing Then
                    normalized(role) = pair.Value
                End If
            Next
            Return If(normalized.Count = 0, Nothing, normalized)
        End Function

        Private Shared Function NormalizeThemeRoleOverrides(
            source As IReadOnlyDictionary(Of String, IReadOnlyDictionary(Of String, Color))) As Dictionary(Of String, Dictionary(Of String, Color))
            If source Is Nothing OrElse source.Count = 0 Then Return Nothing
            Dim normalized As New Dictionary(Of String, Dictionary(Of String, Color))(StringComparer.OrdinalIgnoreCase)
            For Each pair As KeyValuePair(Of String, IReadOnlyDictionary(Of String, Color)) In source
                If String.IsNullOrWhiteSpace(pair.Key) Then Continue For
                Dim inner As Dictionary(Of String, Color) = NormalizeRoleOverrides(pair.Value)
                If inner IsNot Nothing Then
                    normalized(pair.Key.Trim().ToLowerInvariant()) = inner
                End If
            Next
            Return If(normalized.Count = 0, Nothing, normalized)
        End Function

        ''' <summary>Parses a stored <c>UiTheme</c> string; empty or unknown values default to <see cref="KitThemeMode.System"/>.</summary>
        Public Shared Function ParseMode(stored As String) As KitThemeMode
            Select Case If(stored, "").Trim().ToLowerInvariant()
                Case "light" : Return KitThemeMode.Light
                Case "dark" : Return KitThemeMode.Dark
                Case Else : Return KitThemeMode.System
            End Select
        End Function

        ''' <summary>Serializes a <see cref="KitThemeMode"/> to its stored string.</summary>
        Public Shared Function ModeToSetting(mode As KitThemeMode) As String
            Select Case mode
                Case KitThemeMode.Light : Return "light"
                Case KitThemeMode.Dark : Return "dark"
                Case Else : Return "system"
            End Select
        End Function

        ''' <summary>Resolves the active kit theme name ("light", "dark", or "contrast").
        ''' High contrast always wins over every mode (APP-SETTINGS rule 6).</summary>
        Public Shared Function ResolveThemeName(mode As KitThemeMode, systemAppsUseLight As Boolean, highContrast As Boolean) As String
            If highContrast Then Return "contrast"
            Select Case mode
                Case KitThemeMode.Light : Return "light"
                Case KitThemeMode.Dark : Return "dark"
                Case Else : Return If(systemAppsUseLight, "light", "dark")
            End Select
        End Function

        ''' <summary>Builds a bridge from a <c>uikit-tokens.json</c> payload. Missing themes or missing base roles
        ''' fall back to <see cref="KitThemes"/>; unknown future roles are ignored.</summary>
        Public Shared Function FromTokensJson(
            json As String,
            Optional keyMap As IReadOnlyDictionary(Of String, String) = Nothing,
            Optional roleOverrides As IReadOnlyDictionary(Of String, Color) = Nothing,
            Optional themeRoleOverrides As IReadOnlyDictionary(Of String, IReadOnlyDictionary(Of String, Color)) = Nothing,
            Optional extraResources As Action(Of KitPalette, ResourceDictionary) = Nothing,
            Optional includeAppStyleAliases As Boolean = False) As KitPaletteBridge
            If json Is Nothing Then Throw New ArgumentNullException(NameOf(json))
            Dim parsed As New Dictionary(Of String, TokenThemeEntry)(StringComparer.OrdinalIgnoreCase)
            Using doc As JsonDocument = JsonDocument.Parse(json)
                Dim themesEl As JsonElement
                If doc.RootElement.TryGetProperty("themes", themesEl) AndAlso themesEl.ValueKind = JsonValueKind.Object Then
                    For Each themeName As String In KitThemes.Names
                        Dim themeEl As JsonElement
                        If Not themesEl.TryGetProperty(themeName, themeEl) OrElse themeEl.ValueKind <> JsonValueKind.Object Then
                            Continue For
                        End If
                        Dim fallback As KitPalette = KitThemes.For(themeName)
                        Dim isDarkEl As JsonElement
                        Dim isDark As Boolean = If(themeEl.TryGetProperty("isDark", isDarkEl) AndAlso
                                                   (isDarkEl.ValueKind = JsonValueKind.True OrElse isDarkEl.ValueKind = JsonValueKind.False),
                                                   isDarkEl.GetBoolean(), fallback.IsDark)
                        Dim isHcEl As JsonElement
                        Dim isHc As Boolean = If(themeEl.TryGetProperty("isHighContrast", isHcEl) AndAlso
                                                 (isHcEl.ValueKind = JsonValueKind.True OrElse isHcEl.ValueKind = JsonValueKind.False),
                                                 isHcEl.GetBoolean(), fallback.IsHighContrast)
                        Dim baseRoles As Dictionary(Of String, Color) = CopyBaseColors(fallback)
                        Dim rolesEl As JsonElement
                        If themeEl.TryGetProperty("roles", rolesEl) AndAlso rolesEl.ValueKind = JsonValueKind.Object Then
                            For Each roleProp As JsonProperty In rolesEl.EnumerateObject()
                                Dim roleName As String = ResolveBaseRoleName(roleProp.Name)
                                If roleName Is Nothing Then Continue For
                                Dim hexText As String = roleProp.Value.GetString()
                                baseRoles(roleName) = ParseHexColor(hexText, themeName & "." & roleProp.Name)
                            Next
                        End If
                        parsed(themeName) = New TokenThemeEntry(isDark, isHc, baseRoles)
                    Next
                End If
            End Using
            Return New KitPaletteBridge(parsed, keyMap, roleOverrides, themeRoleOverrides, extraResources, includeAppStyleAliases)
        End Function

        ''' <summary>Loads a bridge from a <c>uikit-tokens.json</c> file on disk.</summary>
        Public Shared Function FromTokensFile(
            path As String,
            Optional keyMap As IReadOnlyDictionary(Of String, String) = Nothing,
            Optional roleOverrides As IReadOnlyDictionary(Of String, Color) = Nothing,
            Optional themeRoleOverrides As IReadOnlyDictionary(Of String, IReadOnlyDictionary(Of String, Color)) = Nothing,
            Optional extraResources As Action(Of KitPalette, ResourceDictionary) = Nothing,
            Optional includeAppStyleAliases As Boolean = False) As KitPaletteBridge
            If String.IsNullOrWhiteSpace(path) Then Throw New ArgumentException("Token file path is empty.", NameOf(path))
            Return FromTokensJson(File.ReadAllText(path, Text.Encoding.UTF8), keyMap, roleOverrides, themeRoleOverrides,
                                  extraResources, includeAppStyleAliases)
        End Function

        Private Shared Function CopyBaseColors(palette As KitPalette) As Dictionary(Of String, Color)
            Dim copy As New Dictionary(Of String, Color)(KitPalette.BaseRoles.Count, StringComparer.Ordinal)
            For Each role As String In KitPalette.BaseRoles
                copy(role) = palette.ColorOf(role)
            Next
            Return copy
        End Function

        Private Shared Function ParseHexColor(text As String, label As String) As Color
            If String.IsNullOrWhiteSpace(text) Then
                Throw New FormatException($"Empty hex colour value for '{label}'.")
            End If
            Dim s As String = text.Trim()
            If Not s.StartsWith("#", StringComparison.Ordinal) Then
                Throw New FormatException($"Invalid hex colour '{text}' for '{label}'.")
            End If
            Dim digits As String = s.Substring(1)
            Dim a As Byte = 255
            Dim r As Byte
            Dim g As Byte
            Dim b As Byte
            Try
                Select Case digits.Length
                    Case 3
                        r = ExpandNibble(digits(0))
                        g = ExpandNibble(digits(1))
                        b = ExpandNibble(digits(2))
                    Case 4
                        a = ExpandNibble(digits(0))
                        r = ExpandNibble(digits(1))
                        g = ExpandNibble(digits(2))
                        b = ExpandNibble(digits(3))
                    Case 6
                        r = Byte.Parse(digits.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                        g = Byte.Parse(digits.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                        b = Byte.Parse(digits.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                    Case 8
                        a = Byte.Parse(digits.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                        r = Byte.Parse(digits.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                        g = Byte.Parse(digits.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                        b = Byte.Parse(digits.Substring(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                    Case Else
                        Throw New FormatException($"Invalid hex colour length '{text}' for '{label}'.")
                End Select
            Catch ex As FormatException
                Throw New FormatException($"Invalid hex colour '{text}' for '{label}'.", ex)
            End Try
            Return New Color With {.A = a, .R = r, .G = g, .B = b}
        End Function

        Private Shared Function ExpandNibble(ch As Char) As Byte
            Dim n As Byte = Byte.Parse(ch.ToString(), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
            Return CByte(n * 17)
        End Function

        Public ReadOnly Property Mode As KitThemeMode
            Get
                Return _mode
            End Get
        End Property

        Public ReadOnly Property SystemAppsUseLight As Boolean
            Get
                Return _systemAppsUseLight
            End Get
        End Property

        Public ReadOnly Property IsHighContrast As Boolean
            Get
                Return _isHighContrast
            End Get
        End Property

        Public ReadOnly Property CurrentThemeName As String
            Get
                Return _resolvedThemeName
            End Get
        End Property

        ''' <summary>Updates mode and system state atomically and raises <see cref="ThemeChanged"/> when the
        ''' resolved theme changes (or when <paramref name="force"/> is True).</summary>
        Public Sub SetState(mode As KitThemeMode, systemAppsUseLight As Boolean, highContrast As Boolean,
                            Optional force As Boolean = False)
            _mode = mode
            _systemAppsUseLight = systemAppsUseLight
            _isHighContrast = highContrast
            Dim nextTheme As String = ResolveThemeName(_mode, _systemAppsUseLight, _isHighContrast)
            If Not force AndAlso String.Equals(_resolvedThemeName, nextTheme, StringComparison.Ordinal) Then
                Return
            End If
            _resolvedThemeName = nextTheme
            RaiseEvent ThemeChanged(Me, EventArgs.Empty)
        End Sub

        ''' <summary>Returns the <see cref="KitPalette"/> for the current resolved theme.</summary>
        Public Function Palette() As KitPalette
            Return PaletteFor(_resolvedThemeName)
        End Function

        ''' <summary>Returns the <see cref="KitPalette"/> for a named theme ("light", "dark", or "contrast").
        ''' Global role overrides apply to light and dark only; high contrast applies <see cref="KitPalette.HighContrastBase"/>
        ''' first and then any explicit <c>themeRoleOverrides("contrast")</c> entries.</summary>
        Public Function PaletteFor(themeName As String) As KitPalette
            If themeName Is Nothing Then Throw New ArgumentNullException(NameOf(themeName))
            Dim normalized As String = themeName.Trim().ToLowerInvariant()
            If Not String.Equals(normalized, "light", StringComparison.Ordinal) AndAlso
               Not String.Equals(normalized, "dark", StringComparison.Ordinal) AndAlso
               Not String.Equals(normalized, "contrast", StringComparison.Ordinal) Then
                Throw New ArgumentException($"Unknown theme '{themeName}'.", NameOf(themeName))
            End If

            Dim isDark As Boolean
            Dim isHc As Boolean
            Dim baseColors As Dictionary(Of String, Color)
            Dim entry As TokenThemeEntry = Nothing
            If _tokenPalettes IsNot Nothing AndAlso _tokenPalettes.TryGetValue(normalized, entry) Then
                isDark = entry.IsDark
                isHc = entry.IsHighContrast
                baseColors = New Dictionary(Of String, Color)(entry.BaseRoles, StringComparer.Ordinal)
            Else
                Dim fallback As KitPalette = KitThemes.For(normalized)
                isDark = fallback.IsDark
                isHc = fallback.IsHighContrast
                baseColors = CopyBaseColors(fallback)
            End If

            If isHc Then
                baseColors = New Dictionary(Of String, Color)(KitPalette.HighContrastBase(baseColors), StringComparer.Ordinal)
            ElseIf _globalRoleOverrides IsNot Nothing Then
                For Each pair As KeyValuePair(Of String, Color) In _globalRoleOverrides
                    baseColors(pair.Key) = pair.Value
                Next
            End If

            Dim scoped As Dictionary(Of String, Color) = Nothing
            If _themeRoleOverrides IsNot Nothing AndAlso _themeRoleOverrides.TryGetValue(normalized, scoped) Then
                For Each pair As KeyValuePair(Of String, Color) In scoped
                    baseColors(pair.Key) = pair.Value
                Next
            End If

            Return New KitPalette(isDark, isHc, baseColors)
        End Function

        ''' <summary>Builds a <see cref="ResourceDictionary"/> with all 42 Theme.* roles plus any configured
        ''' APP-STYLE aliases, host key aliases, and extra resources.</summary>
        Public Function BuildResources(Optional themeName As String = Nothing) As ResourceDictionary
            Dim pal As KitPalette = If(String.IsNullOrWhiteSpace(themeName), Palette(), PaletteFor(themeName))
            Return ThemeResources.Build(pal, Me)
        End Function

        Public Function PaletteKeyMap() As IReadOnlyDictionary(Of String, String) Implements IKitPaletteBridge.PaletteKeyMap
            Return _keyMap
        End Function

        Public Sub PopulateExtraResources(palette As KitPalette, target As ResourceDictionary) Implements IKitPaletteBridge.PopulateExtraResources
            If _extraResources IsNot Nothing Then
                _extraResources.Invoke(palette, target)
            End If
        End Sub

    End Class

End Namespace
