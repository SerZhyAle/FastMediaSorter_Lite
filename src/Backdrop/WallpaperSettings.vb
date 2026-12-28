#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Globalization
Imports Microsoft.Win32

''' <summary>Theme selection for the desktop live wallpaper (WAVE-PARTICLES rule 7).</summary>
Friend Enum WallpaperThemeMode
    Auto = 0
    Dark = 1
    Light = 2
End Enum

''' <summary>Profile selection for the desktop live wallpaper (WAVE-PARTICLES rule 13).</summary>
Friend Enum WallpaperProfileMode
    Auto = 0
    Full = 1
    Reduced = 2
End Enum

''' <summary>
''' Per-user settings for the WAVE-PARTICLES 0.16 desktop live wallpaper, persisted under
''' <c>HKCU\Software\SZA\FastMediaSorter\Wallpaper</c>. Mainline only; the x86 fallback compiles
''' this file to nothing (maintenance policy, CLAUDE.md "Two builds, one source tree").
''' </summary>
Friend NotInheritable Class WallpaperSettings

    Friend Const RegistrySubKeyPath As String = "Software\SZA\FastMediaSorter\Wallpaper"

    Friend Const PaletteValueName As String = "Palette"
    Friend Const IntensityValueName As String = "Intensity"
    Friend Const SpeedValueName As String = "Speed"
    Friend Const DensityValueName As String = "Density"
    Friend Const ThemeModeValueName As String = "ThemeMode"
    Friend Const ProfileModeValueName As String = "ProfileMode"
    Friend Const AutostartValueName As String = "Autostart"

    Private _palette As WaveParticlesPalette = WaveParticlesPalette.Dynamic
    Private _intensity As Double = WaveParticlesConstants.IntensityDefault
    Private _speed As Double = WaveParticlesConstants.SpeedDefault
    Private _density As Double = WaveParticlesConstants.DensityDefault
    Private _themeMode As WallpaperThemeMode = WallpaperThemeMode.Auto
    Private _profileMode As WallpaperProfileMode = WallpaperProfileMode.Auto

    Friend Property Palette As WaveParticlesPalette
        Get
            Return _palette
        End Get
        Set(value As WaveParticlesPalette)
            _palette = If([Enum].IsDefined(GetType(WaveParticlesPalette), value), value, WaveParticlesPalette.Dynamic)
        End Set
    End Property

    Friend Property Intensity As Double
        Get
            Return _intensity
        End Get
        Set(value As Double)
            _intensity = WaveParticlesSession.ClampIntensity(value)
        End Set
    End Property

    Friend Property Speed As Double
        Get
            Return _speed
        End Get
        Set(value As Double)
            _speed = WaveParticlesSession.ClampSpeed(value)
        End Set
    End Property

    Friend Property Density As Double
        Get
            Return _density
        End Get
        Set(value As Double)
            _density = WaveParticlesSession.ClampDensity(value)
        End Set
    End Property

    Friend Property ThemeMode As WallpaperThemeMode
        Get
            Return _themeMode
        End Get
        Set(value As WallpaperThemeMode)
            _themeMode = If([Enum].IsDefined(GetType(WallpaperThemeMode), value), value, WallpaperThemeMode.Auto)
        End Set
    End Property

    Friend Property ProfileMode As WallpaperProfileMode
        Get
            Return _profileMode
        End Get
        Set(value As WallpaperProfileMode)
            _profileMode = If([Enum].IsDefined(GetType(WallpaperProfileMode), value), value, WallpaperProfileMode.Auto)
        End Set
    End Property

    Friend Property Autostart As Boolean

    Friend Shared Function CreateDefault() As WallpaperSettings
        Return New WallpaperSettings()
    End Function

    ''' <summary>Loads settings from HKCU under <paramref name="subKeyPath"/>, clamping numeric
    ''' tuning values and falling back to defaults when the key or any value is missing or invalid.</summary>
    Friend Shared Function Load(Optional subKeyPath As String = RegistrySubKeyPath) As WallpaperSettings
        If String.IsNullOrWhiteSpace(subKeyPath) Then Throw New ArgumentException("Registry subkey path must not be empty.", NameOf(subKeyPath))
        Dim settings As WallpaperSettings = CreateDefault()
        Using key As RegistryKey = Registry.CurrentUser.OpenSubKey(subKeyPath, False)
            If key Is Nothing Then Return settings
            settings.Palette = WaveParticlesSession.ParsePalette(TryCast(key.GetValue(PaletteValueName), String))
            settings.Intensity = ReadClampedDouble(key, IntensityValueName, WaveParticlesConstants.IntensityDefault, AddressOf WaveParticlesSession.ClampIntensity)
            settings.Speed = ReadClampedDouble(key, SpeedValueName, WaveParticlesConstants.SpeedDefault, AddressOf WaveParticlesSession.ClampSpeed)
            settings.Density = ReadClampedDouble(key, DensityValueName, WaveParticlesConstants.DensityDefault, AddressOf WaveParticlesSession.ClampDensity)
            settings.ThemeMode = ParseThemeMode(TryCast(key.GetValue(ThemeModeValueName), String))
            settings.ProfileMode = ParseProfileMode(TryCast(key.GetValue(ProfileModeValueName), String))
            settings.Autostart = ReadBoolean(key, AutostartValueName, False)
        End Using
        Return settings
    End Function

    ''' <summary>Persists settings under HKCU at <paramref name="subKeyPath"/> using invariant
    ''' numeric strings and a DWORD autostart flag.</summary>
    Friend Sub Save(Optional subKeyPath As String = RegistrySubKeyPath)
        If String.IsNullOrWhiteSpace(subKeyPath) Then Throw New ArgumentException("Registry subkey path must not be empty.", NameOf(subKeyPath))
        Using key As RegistryKey = Registry.CurrentUser.CreateSubKey(subKeyPath)
            If key Is Nothing Then Throw New InvalidOperationException("Unable to open or create HKCU\" & subKeyPath)
            key.SetValue(PaletteValueName, WaveParticlesSession.PaletteKey(Palette), RegistryValueKind.String)
            key.SetValue(IntensityValueName, Intensity.ToString("R", CultureInfo.InvariantCulture), RegistryValueKind.String)
            key.SetValue(SpeedValueName, Speed.ToString("R", CultureInfo.InvariantCulture), RegistryValueKind.String)
            key.SetValue(DensityValueName, Density.ToString("R", CultureInfo.InvariantCulture), RegistryValueKind.String)
            key.SetValue(ThemeModeValueName, ThemeModeKey(ThemeMode), RegistryValueKind.String)
            key.SetValue(ProfileModeValueName, ProfileModeKey(ProfileMode), RegistryValueKind.String)
            key.SetValue(AutostartValueName, If(Autostart, 1, 0), RegistryValueKind.DWord)
        End Using
    End Sub

    Friend Shared Function ResolveProfile(mode As WallpaperProfileMode, isLowMemory As Boolean) As WaveParticlesProfile
        Select Case mode
            Case WallpaperProfileMode.Full : Return WaveParticlesProfile.Full
            Case WallpaperProfileMode.Reduced : Return WaveParticlesProfile.Reduced
            Case Else : Return If(isLowMemory, WaveParticlesProfile.Reduced, WaveParticlesProfile.Full)
        End Select
    End Function

    Friend Shared Function ThemeModeKey(mode As WallpaperThemeMode) As String
        Select Case mode
            Case WallpaperThemeMode.Dark : Return "DARK"
            Case WallpaperThemeMode.Light : Return "LIGHT"
            Case Else : Return "AUTO"
        End Select
    End Function

    Friend Shared Function ParseThemeMode(raw As String) As WallpaperThemeMode
        If String.IsNullOrWhiteSpace(raw) Then Return WallpaperThemeMode.Auto
        Select Case raw.Trim().ToUpperInvariant()
            Case "DARK" : Return WallpaperThemeMode.Dark
            Case "LIGHT" : Return WallpaperThemeMode.Light
            Case Else : Return WallpaperThemeMode.Auto
        End Select
    End Function

    Friend Shared Function ProfileModeKey(mode As WallpaperProfileMode) As String
        Select Case mode
            Case WallpaperProfileMode.Full : Return "FULL"
            Case WallpaperProfileMode.Reduced : Return "REDUCED"
            Case Else : Return "AUTO"
        End Select
    End Function

    Friend Shared Function ParseProfileMode(raw As String) As WallpaperProfileMode
        If String.IsNullOrWhiteSpace(raw) Then Return WallpaperProfileMode.Auto
        Select Case raw.Trim().ToUpperInvariant()
            Case "FULL" : Return WallpaperProfileMode.Full
            Case "REDUCED" : Return WallpaperProfileMode.Reduced
            Case Else : Return WallpaperProfileMode.Auto
        End Select
    End Function

    Private Shared Function ReadClampedDouble(key As RegistryKey, valueName As String, fallback As Double, clamp As Func(Of Double, Double)) As Double
        Dim raw As Object = key.GetValue(valueName)
        If raw Is Nothing Then Return fallback
        Dim parsed As Double
        If TypeOf raw Is String Then
            If Not Double.TryParse(DirectCast(raw, String), NumberStyles.Float, CultureInfo.InvariantCulture, parsed) Then
                Return fallback
            End If
        ElseIf TypeOf raw Is Integer Then
            parsed = CDbl(DirectCast(raw, Integer))
        ElseIf TypeOf raw Is Long Then
            parsed = CDbl(DirectCast(raw, Long))
        ElseIf TypeOf raw Is Double Then
            parsed = DirectCast(raw, Double)
        Else
            Return fallback
        End If
        Return clamp(parsed)
    End Function

    Private Shared Function ReadBoolean(key As RegistryKey, valueName As String, fallback As Boolean) As Boolean
        Dim raw As Object = key.GetValue(valueName)
        If raw Is Nothing Then Return fallback
        If TypeOf raw Is Integer Then Return DirectCast(raw, Integer) <> 0
        If TypeOf raw Is Long Then Return DirectCast(raw, Long) <> 0L
        If TypeOf raw Is String Then
            Dim text As String = DirectCast(raw, String).Trim()
            If text = "1" OrElse String.Equals(text, "true", StringComparison.OrdinalIgnoreCase) Then Return True
            If text = "0" OrElse String.Equals(text, "false", StringComparison.OrdinalIgnoreCase) Then Return False
        End If
        Return fallback
    End Function
End Class
#End If
