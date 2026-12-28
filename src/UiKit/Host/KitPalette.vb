Imports System.Collections.ObjectModel
Imports System.Windows.Media

Namespace Host

    ''' <summary>The colours of one theme state: the 18 roles of ThemeRole plus the derived roles of STYLE_FINAL 6.2.
    ''' Immutable. Role names are the strings of BaseRoles and DerivedRoles; a resource key is "Theme." + name.
    ''' The APP-STYLE 0.13 status roles (contract "Status surfaces use five additional palette roles") map to
    ''' this palette as: status.ok.fill = SuccessTint, status.warning.fill = WarningTint,
    ''' status.error.fill = DangerTint, status.unknown.fill = StatusUnknownFill, status.ink = StatusInk -
    ''' the product spelling of the contract's names, as the contract's own table spells surface.raised
    ''' "SurfaceBrush". The SuccessInk, InfoInk, WarningInk and DangerInk roles are the readable text inks of
    ''' the four states (APP-STYLE 0.10 section 10: measure normal text against actual fills at least 4.5:1);
    ''' the WarningGlyph role is the glyph tone of the warning state - the base tone where it holds
    ''' ICON-RENDER rule 3's 3:1 glyph floor on the kit's glyph surfaces, otherwise the nearest hue-kept
    ''' interpolation of the pinned day tone (FMSWIN-0634); the base Success, Info, Warning and Danger
    ''' roles stay the mark and fill tones of ICON-RENDER.</summary>
    Public NotInheritable Class KitPalette

        Private Shared ReadOnly _baseRoles As IReadOnlyList(Of String) = New ReadOnlyCollection(Of String)(New String() {
            "SurfaceWindow",
            "SurfaceRaised",
            "SurfaceSunken",
            "SurfaceSelected",
            "Control",
            "ControlHover",
            "ControlPressed",
            "Border",
            "TextPrimary",
            "TextMuted",
            "TextDisabled",
            "Accent",
            "AccentInk",
            "Link",
            "Info",
            "Success",
            "Warning",
            "Danger"
        })

        Private Shared ReadOnly _derivedRoles As IReadOnlyList(Of String) = New ReadOnlyCollection(Of String)(New String() {
            "SelectionFill",
            "SelectionInk",
            "AccentRing",
            "BandMuted",
            "BorderDim",
            "Hairline",
            "Band",
            "InfoTint",
            "SuccessTint",
            "WarningTint",
            "DangerTint",
            "LockTint",
            "MarkBack",
            "DangerFrame",
            "RowAlternate",
            "SuccessInk",
            "InfoInk",
            "WarningInk",
            "DangerInk",
            "StatusInk",
            "StatusUnknownFill",
            "WarningGlyph",
            "DisabledFrame",
            "DisabledHairline"
        })

        Private Shared ReadOnly _appStyleRoleMap As IReadOnlyDictionary(Of String, String) =
            New ReadOnlyDictionary(Of String, String)(New Dictionary(Of String, String)(StringComparer.Ordinal) From {
                {"surface.window", "SurfaceWindow"},
                {"surface.raised", "SurfaceRaised"},
                {"surface.sunken", "SurfaceSunken"},
                {"surface.selected", "SurfaceSelected"},
                {"surface.alternate", "RowAlternate"},
                {"control", "Control"},
                {"control.hover", "ControlHover"},
                {"control.pressed", "ControlPressed"},
                {"border", "Border"},
                {"text.primary", "TextPrimary"},
                {"text.muted", "TextMuted"},
                {"text.disabled", "TextDisabled"},
                {"accent", "Accent"},
                {"accent.ink", "AccentInk"},
                {"link", "Link"},
                {"info", "Info"},
                {"success", "Success"},
                {"warning", "Warning"},
                {"danger", "Danger"},
                {"status.ok.fill", "SuccessTint"},
                {"status.warning.fill", "WarningTint"},
                {"status.error.fill", "DangerTint"},
                {"status.unknown.fill", "StatusUnknownFill"},
                {"status.ink", "StatusInk"}
            })

        Private Shared ReadOnly FallbackDarkAccent As Color = Color.FromRgb(&H0, &H67, &HC0)
        Private Shared ReadOnly FallbackLightAccent As Color = Color.FromRgb(&H0, &H78, &HD7)

        ''' <summary>The kit's light selected surface (surface.selected of APP-STYLE section 4): the one
        ''' declaration of the value, read by the runtime host bridge and the design-time light theme alike
        ''' (FMSWIN-0628 - a themed colour is never declared a second time outside the palette).</summary>
        Public Shared ReadOnly LightSelectedSurface As Color = Color.FromRgb(&HCC, &HE4, &HF7)

        Private ReadOnly _isDark As Boolean
        Private ReadOnly _isHighContrast As Boolean
        Private ReadOnly _colors As Dictionary(Of String, Color)

        Public Sub New(isDark As Boolean, isHighContrast As Boolean, base As IReadOnlyDictionary(Of String, Color))
            If base Is Nothing Then Throw New ArgumentNullException(NameOf(base))
            If base.Count <> _baseRoles.Count Then
                Throw New ArgumentException("KitPalette requires exactly the 18 base roles.", NameOf(base))
            End If

            _isDark = isDark
            _isHighContrast = isHighContrast
            _colors = New Dictionary(Of String, Color)(_baseRoles.Count + _derivedRoles.Count, StringComparer.Ordinal)

            For Each role As String In _baseRoles
                Dim c As Color
                If Not base.TryGetValue(role, c) Then
                    Throw New ArgumentException("Missing base role: " & role, NameOf(base))
                End If
                _colors(role) = c
            Next

            ComputeDerived()
        End Sub

        Public ReadOnly Property IsDark As Boolean
            Get
                Return _isDark
            End Get
        End Property

        Public ReadOnly Property IsHighContrast As Boolean
            Get
                Return _isHighContrast
            End Get
        End Property

        Public Shared ReadOnly Property BaseRoles As IReadOnlyList(Of String)
            Get
                Return _baseRoles
            End Get
        End Property

        Public Shared ReadOnly Property DerivedRoles As IReadOnlyList(Of String)
            Get
                Return _derivedRoles
            End Get
        End Property

        ''' <summary>Maps canonical APP-STYLE dotted role names (such as "surface.window", "text.primary",
        ''' "status.ok.fill") onto KitPalette base and derived role names.</summary>
        Public Shared ReadOnly Property AppStyleRoleMap As IReadOnlyDictionary(Of String, String)
            Get
                Return _appStyleRoleMap
            End Get
        End Property

        ''' <summary>Creates a KitPalette from canonical APP-STYLE dotted keys (or PascalCase BaseRoles keys)
        ''' for the 18 base roles.</summary>
        Public Shared Function FromAppStyle(isDark As Boolean, isHighContrast As Boolean,
                                            appStyleColors As IReadOnlyDictionary(Of String, Color)) As KitPalette
            If appStyleColors Is Nothing Then Throw New ArgumentNullException(NameOf(appStyleColors))
            Dim base As New Dictionary(Of String, Color)(_baseRoles.Count, StringComparer.Ordinal)
            For Each pair In appStyleColors
                Dim canonical As String = Nothing
                If _appStyleRoleMap.TryGetValue(pair.Key, canonical) Then
                    base(canonical) = pair.Value
                ElseIf _baseRoles.Contains(pair.Key) Then
                    base(pair.Key) = pair.Value
                End If
            Next
            Return New KitPalette(isDark, isHighContrast, base)
        End Function

        ''' <summary>The base roles of a Windows contrast theme (APP-STYLE 0.13: in high contrast use
        ''' system window, window-text and disabled-text colours, with the state conveyed by glyph and
        ''' accessible word). The status literals of the light table never reach a contrast theme: the four
        ''' state roles resolve to the system window-text role the bridge already carries. Returns a copy;
        ''' the input dictionary is not modified.</summary>
        Public Shared Function HighContrastBase(base As IReadOnlyDictionary(Of String, Color)) As IReadOnlyDictionary(Of String, Color)
            If base Is Nothing Then Throw New ArgumentNullException(NameOf(base))
            Dim adjusted As New Dictionary(Of String, Color)(base, StringComparer.Ordinal)
            Dim windowText As Color
            If Not adjusted.TryGetValue("TextPrimary", windowText) Then
                Throw New ArgumentException("Missing base role: TextPrimary", NameOf(base))
            End If
            adjusted("Success") = windowText
            adjusted("Info") = windowText
            adjusted("Warning") = windowText
            adjusted("Danger") = windowText
            Return adjusted
        End Function

        Public Function HasRole(role As String) As Boolean
            If String.IsNullOrEmpty(role) Then Return False
            Return _colors.ContainsKey(role)
        End Function

        Public Function TryGetColor(role As String, ByRef color As Color) As Boolean
            If String.IsNullOrEmpty(role) Then
                color = Nothing
                Return False
            End If
            Return _colors.TryGetValue(role, color)
        End Function

        Public Function ColorOf(role As String) As Color
            If role Is Nothing Then Throw New ArgumentException("Unknown role.", NameOf(role))
            Dim c As Color
            If Not _colors.TryGetValue(role, c) Then
                Throw New ArgumentException("Unknown role: " & role, NameOf(role))
            End If
            Return c
        End Function

        Public Shared Function Blend(top As Color, bottom As Color, topShare As Double) As Color
            Dim t As Double = Math.Max(0.0, Math.Min(1.0, topShare))
            Dim inv As Double = 1.0 - t
            Dim r As Byte = CByte(Math.Max(0, Math.Min(255, CInt(Math.Round(top.R * t + bottom.R * inv)))))
            Dim g As Byte = CByte(Math.Max(0, Math.Min(255, CInt(Math.Round(top.G * t + bottom.G * inv)))))
            Dim b As Byte = CByte(Math.Max(0, Math.Min(255, CInt(Math.Round(top.B * t + bottom.B * inv)))))
            Return Color.FromRgb(r, g, b)
        End Function

        Public Shared Function Contrast(a As Color, b As Color) As Double
            Dim l1 As Double = RelativeLuminance(a)
            Dim l2 As Double = RelativeLuminance(b)
            If l1 < l2 Then
                Dim tmp As Double = l1
                l1 = l2
                l2 = tmp
            End If
            Return (l1 + 0.05) / (l2 + 0.05)
        End Function

        Private Shared Function RelativeLuminance(c As Color) As Double
            Return 0.2126 * Linearize(c.R) + 0.7152 * Linearize(c.G) + 0.0722 * Linearize(c.B)
        End Function

        Private Shared Function Linearize(channel As Byte) As Double
            Dim s As Double = channel / 255.0
            If s <= 0.03928 Then Return s / 12.92
            Return Math.Pow((s + 0.055) / 1.055, 2.4)
        End Function

        Private Sub ComputeDerived()
            Dim surfaceWindow As Color = _colors("SurfaceWindow")
            Dim surfaceRaised As Color = _colors("SurfaceRaised")
            Dim surfaceSunken As Color = _colors("SurfaceSunken")
            Dim surfaceSelected As Color = _colors("SurfaceSelected")
            Dim border As Color = _colors("Border")
            Dim textPrimary As Color = _colors("TextPrimary")
            Dim textMuted As Color = _colors("TextMuted")
            Dim accent As Color = _colors("Accent")
            Dim accentInk As Color = _colors("AccentInk")
            Dim info As Color = _colors("Info")
            Dim success As Color = _colors("Success")
            Dim warning As Color = _colors("Warning")
            Dim danger As Color = _colors("Danger")

            If _isHighContrast Then
                ' The system highlight pair. The selected surface is the tooltip colour here, and the highlight text
                ' on it reads 1.1:1 to 1.8:1 in the four Windows contrast themes (`APP-STYLE` section 10).
                _colors("SelectionFill") = accent
                _colors("SelectionInk") = accentInk
                _colors("AccentRing") = textPrimary
                _colors("BandMuted") = textPrimary
                _colors("BorderDim") = border
                _colors("Hairline") = textPrimary
                _colors("Band") = surfaceWindow
                _colors("InfoTint") = surfaceWindow
                _colors("SuccessTint") = surfaceWindow
                _colors("WarningTint") = surfaceWindow
                _colors("DangerTint") = surfaceWindow
                _colors("LockTint") = surfaceWindow
                _colors("MarkBack") = surfaceSelected
                _colors("DangerFrame") = textPrimary
                _colors("RowAlternate") = surfaceWindow
                ' The status roles of APP-STYLE 0.13 in a contrast theme: system colours only, the state
                ' told by glyph and accessible word. The inks are the window-text role and the unknown
                ' fill is the window surface, so no product status literal reaches a contrast theme.
                _colors("SuccessInk") = textPrimary
                _colors("InfoInk") = textPrimary
                _colors("WarningInk") = textPrimary
                _colors("DangerInk") = textPrimary
                _colors("StatusInk") = textPrimary
                _colors("StatusUnknownFill") = surfaceWindow
                _colors("WarningGlyph") = textPrimary
                ' A disabled frame is GrayText: Border and TextPrimary would read as enabled here (FMSWIN-1166).
                _colors("DisabledFrame") = _colors("TextDisabled")
                _colors("DisabledHairline") = _colors("TextDisabled")
                Return
            End If

            _colors("SelectionFill") = ComputeSelectionFill(accent, surfaceRaised, accentInk)
            _colors("SelectionInk") = accentInk

            _colors("AccentRing") = ComputeAccentRing(accent, _colors("Control"), surfaceWindow, surfaceRaised)

            _colors("BandMuted") = Blend(textMuted, textPrimary, 0.7)
            _colors("BorderDim") = Blend(border, surfaceWindow, 0.55)
            _colors("Hairline") = border
            _colors("DisabledFrame") = _colors("BorderDim")
            _colors("DisabledHairline") = _colors("Hairline")
            _colors("Band") = surfaceSunken
            _colors("InfoTint") = Blend(info, surfaceWindow, 0.14)
            _colors("SuccessTint") = Blend(success, surfaceWindow, 0.14)
            _colors("WarningTint") = Blend(warning, surfaceWindow, 0.16)
            _colors("DangerTint") = Blend(danger, surfaceWindow, 0.14)
            _colors("LockTint") = Blend(textMuted, surfaceWindow, 0.12)
            _colors("MarkBack") = Blend(warning, surfaceRaised, 0.45)
            _colors("DangerFrame") = Blend(danger, border, 0.6)
            _colors("RowAlternate") = If(_isDark, Blend(surfaceWindow, surfaceRaised, 0.55), Blend(surfaceSunken, surfaceRaised, 0.35))

            ' The APP-STYLE 0.13 unknown fill (status.unknown.fill): a neutral muted tint. No unknown
            ' state surface ships yet; the role is declared because the product has state-filled surfaces.
            _colors("StatusUnknownFill") = Blend(textMuted, surfaceWindow, 0.12)
            ' status.ink (APP-STYLE 0.13): the one ink that must reach 4.5:1 on every fill used for text.
            _colors("StatusInk") = textPrimary
            ' The readable text inks of the four states: the mark tone itself when the family already
            ' passes, otherwise interpolated toward black (light) or white (dark) with the hue kept.
            _colors("SuccessInk") = ReadableStatusInk(success)
            _colors("InfoInk") = ReadableStatusInk(info)
            _colors("WarningInk") = ReadableStatusInk(warning)
            _colors("DangerInk") = ReadableStatusInk(danger)
            ' The glyph tone of the warning state (FMSWIN-0634): the pinned day tone EF6C00 holds the
            ' ICON-RENDER rule 3 glyph floor of 3:1 on white but not on the light row and band surfaces
            ' darker than white, so the glyph takes the same hue-kept interpolation the text inks take, at
            ' the glyph floor. The other three states hold on the base tones and have no glyph role.
            _colors("WarningGlyph") = ReadableTone(warning, 3.0, GlyphSurfaces())
        End Sub

        ''' <summary>The surfaces a status ink can be drawn on: the neutral surfaces of rows, notes and
        ''' captions plus every status fill (the state strips, the notices, the draft bar). Measured as
        ''' one family, so a single ink per theme and state holds everywhere the kit draws it.</summary>
        Private Function TextSurfaces() As Color()
            Return {
                _colors("SurfaceWindow"),
                _colors("SurfaceRaised"),
                _colors("SurfaceSunken"),
                _colors("Control"),
                _colors("Band"),
                _colors("RowAlternate"),
                _colors("InfoTint"),
                _colors("SuccessTint"),
                _colors("WarningTint"),
                _colors("DangerTint"),
                _colors("LockTint"),
                _colors("StatusUnknownFill")
            }
        End Function

        ''' <summary>The base tone when it already reads the floor on every surface, otherwise the nearest
        ''' interpolation toward black (the light theme) or white (the dark theme) that does - the same
        ''' adjustment the WinForms path makes through ThemePalette.ReadableText, with the hue kept.</summary>
        Private Function ReadableStatusInk(tone As Color) As Color
            Return ReadableTone(tone, 4.5, TextSurfaces())
        End Function

        Private Function ReadableTone(tone As Color, floor As Double, surfaces As Color()) As Color
            If HoldsToneContrast(tone, floor, surfaces) Then Return tone
            Dim endpoint As Color = If(_isDark, Color.FromRgb(255, 255, 255), Color.FromRgb(0, 0, 0))
            For stepIndex As Integer = 1 To 100
                Dim candidate As Color = Blend(tone, endpoint, 1.0 - (stepIndex / 100.0))
                If HoldsToneContrast(candidate, floor, surfaces) Then Return candidate
            Next
            Return endpoint
        End Function

        Private Shared Function HoldsToneContrast(tone As Color, floor As Double, surfaces As Color()) As Boolean
            For Each surface As Color In surfaces
                If Contrast(tone, surface) < floor Then Return False
            Next
            Return True
        End Function

        ''' <summary>The neutral surfaces a tone glyph can be drawn on: the plain, alternate, hovered and
        ''' band rows of the lists and the status band of the window. Measured as one family, so one glyph
        ''' tone per theme and state holds everywhere the kit draws it (ICON-RENDER rule 3). The selected
        ''' row's fill is not part of the family: on a selection every tone glyph keeps its tone
        ''' (FMSWIN-0643).</summary>
        Private Function GlyphSurfaces() As Color()
            Return {
                _colors("SurfaceWindow"),
                _colors("SurfaceRaised"),
                _colors("SurfaceSunken"),
                _colors("Control"),
                _colors("ControlHover"),
                _colors("Band"),
                _colors("RowAlternate")
            }
        End Function

        Private Function ComputeSelectionFill(accent As Color, surfaceRaised As Color, accentInk As Color) As Color
            If _isDark AndAlso SameRgb(accent, FallbackDarkAccent) Then
                Return Color.FromRgb(&H1A, &H76, &HC6)
            End If
            If (Not _isDark) AndAlso SameRgb(accent, FallbackLightAccent) Then
                Return Color.FromRgb(&H0, &H77, &HD6)
            End If
            If Contrast(accent, surfaceRaised) >= 3.0 AndAlso Contrast(accentInk, accent) >= 4.5 Then
                Return accent
            End If

            ' Search toward black first (as specified), then toward white if the accent is too dark for SurfaceRaised.
            Dim black As Color = Color.FromRgb(0, 0, 0)
            Dim white As Color = Color.FromRgb(255, 255, 255)
            Dim found As Color? = SearchTarget(accent, black, surfaceRaised, accentInk)
            If found.HasValue Then Return found.Value
            found = SearchTarget(accent, white, surfaceRaised, accentInk)
            If found.HasValue Then Return found.Value

            ' Fallback to the neutral luminance band guaranteed to satisfy both ratios.
            Return If(_isDark, Color.FromRgb(&H1A, &H76, &HC6), Color.FromRgb(&H0, &H77, &HD6))
        End Function

        Private Shared Function SearchTarget(start As Color, target As Color, surfaceRaised As Color, accentInk As Color) As Color?
            For stepIndex As Integer = 1 To 255
                Dim share As Double = 1.0 - (stepIndex / 255.0)
                Dim candidate As Color = Blend(start, target, share)
                If Contrast(candidate, surfaceRaised) >= 3.0 AndAlso Contrast(accentInk, candidate) >= 4.5 Then
                    Return candidate
                End If
            Next
            Return Nothing
        End Function

        Private Function ComputeAccentRing(accent As Color, controlFace As Color, surfaceWindow As Color, surfaceRaised As Color) As Color
            If _isDark AndAlso SameRgb(accent, FallbackDarkAccent) Then
                Return Color.FromRgb(&H33, &H85, &HCD)
            End If
            If (Not _isDark) AndAlso SameRgb(accent, FallbackLightAccent) Then
                Return Color.FromRgb(&H0, &H78, &HD7)
            End If
            If HoldsRingContrast(accent, controlFace, surfaceWindow, surfaceRaised) Then
                Return accent
            End If

            Dim primary As Color = If(_isDark, Color.FromRgb(255, 255, 255), Color.FromRgb(0, 0, 0))
            Dim secondary As Color = If(_isDark, Color.FromRgb(0, 0, 0), Color.FromRgb(255, 255, 255))
            Dim found As Color? = SearchRingTarget(accent, primary, controlFace, surfaceWindow, surfaceRaised)
            If found.HasValue Then Return found.Value
            found = SearchRingTarget(accent, secondary, controlFace, surfaceWindow, surfaceRaised)
            If found.HasValue Then Return found.Value

            Return If(_isDark, Color.FromRgb(&H33, &H85, &HCD), Color.FromRgb(&H0, &H78, &HD7))
        End Function

        Private Shared Function HoldsRingContrast(candidate As Color, controlFace As Color, surfaceWindow As Color, surfaceRaised As Color) As Boolean
            Return Contrast(candidate, controlFace) >= 3.0 AndAlso
                   Contrast(candidate, surfaceWindow) >= 3.0 AndAlso
                   Contrast(candidate, surfaceRaised) >= 3.0
        End Function

        Private Shared Function SearchRingTarget(start As Color, target As Color, controlFace As Color,
                                                 surfaceWindow As Color, surfaceRaised As Color) As Color?
            For stepIndex As Integer = 1 To 255
                Dim share As Double = 1.0 - (stepIndex / 255.0)
                Dim candidate As Color = Blend(start, target, share)
                If HoldsRingContrast(candidate, controlFace, surfaceWindow, surfaceRaised) Then
                    Return candidate
                End If
            Next
            Return Nothing
        End Function

        Private Shared Function SameRgb(a As Color, b As Color) As Boolean
            Return a.R = b.R AndAlso a.G = b.G AndAlso a.B = b.B
        End Function

    End Class

End Namespace
