Option Strict On

Imports System.Globalization
Imports System.IO
Imports System.Reflection
Imports System.Windows
Imports System.Windows.Media
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Theme
Imports Xunit

<Trait("Kind", "UiKit")>
Public NotInheritable Class HostTypeFacts

    Friend Shared Function FindRepoRoot() As String
        Dim dir As DirectoryInfo = New DirectoryInfo(AppContext.BaseDirectory)
        While dir IsNot Nothing
            If File.Exists(Path.Combine(dir.FullName, "FastMediaSorter.sln")) Then
                Return dir.FullName
            End If
            dir = dir.Parent
        End While
        Throw New DirectoryNotFoundException("Could not locate FastMediaSorter.sln above " & AppContext.BaseDirectory)
    End Function

    Friend Shared Function DarkBaseColors() As Dictionary(Of String, Color)
        Return New Dictionary(Of String, Color)(StringComparer.Ordinal) From {
            {"SurfaceWindow", Color.FromRgb(&H20, &H20, &H20)},
            {"SurfaceRaised", Color.FromRgb(&H2B, &H2B, &H2B)},
            {"SurfaceSunken", Color.FromRgb(&H1A, &H1A, &H1A)},
            {"SurfaceSelected", Color.FromRgb(&H26, &H42, &H60)},
            {"Control", Color.FromRgb(&H37, &H37, &H37)},
            {"ControlHover", Color.FromRgb(&H44, &H44, &H44)},
            {"ControlPressed", Color.FromRgb(&H52, &H52, &H52)},
            {"Border", Color.FromRgb(&H55, &H55, &H55)},
            {"TextPrimary", Color.FromRgb(&HF0, &HF0, &HF0)},
            {"TextMuted", Color.FromRgb(&HAA, &HAA, &HAA)},
            {"TextDisabled", Color.FromRgb(&H8C, &H8C, &H8C)},
            {"Accent", Color.FromRgb(&H0, &H67, &HC0)},
            {"AccentInk", Color.FromRgb(&HFF, &HFF, &HFF)},
            {"Link", Color.FromRgb(&H7D, &HB9, &HFA)},
            {"Info", Color.FromRgb(&H6E, &HAF, &HEB)},
            {"Success", Color.FromRgb(&H6C, &HCB, &H76)},
            {"Warning", Color.FromRgb(&HF0, &HB2, &H52)},
            {"Danger", Color.FromRgb(&HFF, &H8C, &H82)}
        }
    End Function

    Friend Shared Function LightBaseColors() As Dictionary(Of String, Color)
        Return New Dictionary(Of String, Color)(StringComparer.Ordinal) From {
            {"SurfaceWindow", Color.FromRgb(&HF0, &HF0, &HF0)},
            {"SurfaceRaised", Color.FromRgb(&HFF, &HFF, &HFF)},
            {"SurfaceSunken", Color.FromRgb(&HE3, &HE3, &HE3)},
            {"SurfaceSelected", Color.FromRgb(&HCC, &HE4, &HF7)},
            {"Control", Color.FromRgb(&HF0, &HF0, &HF0)},
            {"ControlHover", Color.FromRgb(&HE3, &HE3, &HE3)},
            {"ControlPressed", Color.FromRgb(&HA0, &HA0, &HA0)},
            {"Border", Color.FromRgb(&HA0, &HA0, &HA0)},
            {"TextPrimary", Color.FromRgb(&H0, &H0, &H0)},
            {"TextMuted", Color.FromRgb(&H6D, &H6D, &H6D)},
            {"TextDisabled", Color.FromRgb(&H6D, &H6D, &H6D)},
            {"Accent", Color.FromRgb(&H0, &H78, &HD7)},
            {"AccentInk", Color.FromRgb(&HFF, &HFF, &HFF)},
            {"Link", Color.FromRgb(&H0, &H66, &HCC)},
            {"Info", Color.FromRgb(&H0, &H66, &HCC)},
            {"Success", Color.FromRgb(&H22, &H8B, &H22)},
            {"Warning", Color.FromRgb(&HEF, &H6C, &H0)},
            {"Danger", Color.FromRgb(&HB2, &H22, &H22)}
        }
    End Function

    <Fact>
    Public Sub KitText_access_text_vectors()
        Assert.Equal("_Файл", KitText.ToAccessText("&Файл"))
        Assert.Equal("A & B", KitText.ToAccessText("A && B"))
        Assert.Equal("my__file", KitText.ToAccessText("my_file"))
        Assert.Equal("&_x", KitText.ToAccessText("&&&x"))
        Assert.Equal("", KitText.ToAccessText(Nothing))
        Assert.Equal("", KitText.ToAccessText(""))
    End Sub

    <Fact>
    Public Sub KitText_plain_text_vectors()
        Assert.Equal("Файл", KitText.PlainText("&Файл"))
        Assert.Equal("A & B", KitText.PlainText("A && B"))
        Assert.Equal("my_file", KitText.PlainText("my_file"))
        Assert.Equal("", KitText.PlainText(Nothing))
    End Sub

    <Fact>
    Public Sub KitText_keeps_an_ampersand_that_marks_nothing()
        Const title As String = "Manager - Sorter & Sharing"
        Assert.Equal(title, KitText.PlainText(title))
        Assert.Equal(title, KitText.ToAccessText(title))
        Assert.Equal("A &", KitText.PlainText("A &"))
    End Sub

    <Fact>
    Public Sub KeyChord_key_data_layout()
        Dim chord As New KeyChord With {
            .VirtualKey = &H71,
            .Control = True,
            .Shift = True,
            .Alt = False,
            .Windows = True
        }
        Assert.Equal(&H20000 Or &H10000 Or &H71, chord.ToKeyData())
    End Sub

    <Fact>
    Public Sub KitPalette_needs_exactly_the_eighteen_roles()
        Dim ok As New KitPalette(True, False, DarkBaseColors())
        Assert.True(ok.IsDark)

        Dim fewer = DarkBaseColors()
        fewer.Remove("Danger")
        Assert.Throws(Of ArgumentException)(Function() New KitPalette(True, False, fewer))

        Dim extra = DarkBaseColors()
        extra("ExtraRole") = Colors.Magenta
        Assert.Throws(Of ArgumentException)(Function() New KitPalette(True, False, extra))
    End Sub

    <Fact>
    Public Sub KitPalette_derived_roles_hold_their_contrast()
        For Each dark As Boolean In {True, False}
            Dim base = If(dark, DarkBaseColors(), LightBaseColors())
            Dim pal As New KitPalette(dark, False, base)
            Assert.True(KitPalette.Contrast(pal.ColorOf("SelectionFill"), pal.ColorOf("SurfaceRaised")) >= 3.0)
            Assert.True(KitPalette.Contrast(pal.ColorOf("SelectionInk"), pal.ColorOf("SelectionFill")) >= 4.5)
            Assert.True(KitPalette.Contrast(pal.ColorOf("AccentRing"), pal.ColorOf("Control")) >= 3.0)
            Assert.True(KitPalette.Contrast(pal.ColorOf("AccentRing"), pal.ColorOf("SurfaceWindow")) >= 3.0)
            Assert.True(KitPalette.Contrast(pal.ColorOf("AccentRing"), pal.ColorOf("SurfaceRaised")) >= 3.0)
            Assert.True(KitPalette.Contrast(pal.ColorOf("BandMuted"), pal.ColorOf("Band")) >= 4.5)
            If dark Then
                Assert.Equal(Color.FromRgb(&H33, &H85, &HCD), pal.ColorOf("AccentRing"))
            Else
                Assert.Equal(Color.FromRgb(&H0, &H78, &HD7), pal.ColorOf("AccentRing"))
            End If

            Dim customAccents As Color() = {
                Color.FromRgb(19, 54, 98),
                Color.FromRgb(&HFF, &H0, &H0),
                Color.FromRgb(&HFF, &HFF, &H0),
                Color.FromRgb(&H0, &HFF, &H0),
                Color.FromRgb(&HAD, &HD8, &HE6),
                Color.FromRgb(&H0, &H0, &H0),
                Color.FromRgb(&HFF, &HFF, &HFF)
            }
            For Each acc As Color In customAccents
                Dim customBase = If(dark, DarkBaseColors(), LightBaseColors())
                customBase("Accent") = acc
                Dim cp As New KitPalette(dark, False, customBase)
                Assert.True(KitPalette.Contrast(cp.ColorOf("SelectionFill"), cp.ColorOf("SurfaceRaised")) >= 3.0,
                            $"dark={dark} accent={acc} vs SurfaceRaised")
                Assert.True(KitPalette.Contrast(cp.ColorOf("SelectionInk"), cp.ColorOf("SelectionFill")) >= 4.5,
                            $"dark={dark} accent={acc} vs SelectionInk")
                Assert.True(KitPalette.Contrast(cp.ColorOf("AccentRing"), cp.ColorOf("Control")) >= 3.0,
                            $"dark={dark} accent={acc} AccentRing vs Control")
                Assert.True(KitPalette.Contrast(cp.ColorOf("AccentRing"), cp.ColorOf("SurfaceWindow")) >= 3.0,
                            $"dark={dark} accent={acc} AccentRing vs SurfaceWindow")
                Assert.True(KitPalette.Contrast(cp.ColorOf("AccentRing"), cp.ColorOf("SurfaceRaised")) >= 3.0,
                            $"dark={dark} accent={acc} AccentRing vs SurfaceRaised")
            Next
        Next
    End Sub

    <Fact>
    Public Sub KitPalette_high_contrast_uses_no_blend()
        Dim base = LightBaseColors()
        Dim baseSet As New HashSet(Of Color)(base.Values)
        Dim hc As New KitPalette(False, True, base)
        For Each role As String In KitPalette.DerivedRoles
            Assert.Contains(hc.ColorOf(role), baseSet)
        Next
        ' The selection is the system highlight under its own ink, never the selected surface under that ink.
        Assert.Equal(base("Accent"), hc.ColorOf("SelectionFill"))
        Assert.Equal(base("AccentInk"), hc.ColorOf("SelectionInk"))
    End Sub

    <Fact>
    Public Sub ThemeResources_has_a_frozen_brush_per_role()
        Dim pal As New KitPalette(True, False, DarkBaseColors())
        Dim dict As ResourceDictionary = ThemeResources.Build(pal)
        Dim allRoles As New List(Of String)(KitPalette.BaseRoles)
        allRoles.AddRange(KitPalette.DerivedRoles)
        Assert.Equal(42, allRoles.Count)

        For Each role As String In allRoles
            Dim key As String = ThemeResources.Key(role)
            Assert.True(dict.Contains(key), "Missing brush key " & key)
            Dim brush As SolidColorBrush = TryCast(dict(key), SolidColorBrush)
            Assert.NotNull(brush)
            Assert.True(brush.IsFrozen, "Brush not frozen: " & key)
            Dim colorKey As String = key & ".Color"
            Assert.True(dict.Contains(colorKey), "Missing color key " & colorKey)
            Assert.Equal(pal.ColorOf(role), DirectCast(dict(colorKey), Color))
        Next
    End Sub

    <Fact>
    Public Sub MetricResources_has_a_key_per_member()
        Dim m As KitMetrics = KitMetrics.ForProfile(KitProfile.Compact, 1.0)
        Dim dict As ResourceDictionary = MetricResources.Build(m)
        For Each prop As PropertyInfo In GetType(KitMetrics).GetProperties(BindingFlags.Public Or BindingFlags.Instance)
            If prop.PropertyType IsNot GetType(Double) Then Continue For
            Dim k As String = MetricResources.Key(prop.Name)
            Assert.True(dict.Contains(k), "Missing metric key " & k)
        Next
    End Sub

    <Theory>
    <InlineData(KitProfile.Compact, 1.0, 1.0)>
    <InlineData(KitProfile.Ordinary, 1.0, 1.0)>
    <InlineData(KitProfile.Touch, 1.5, 1.0)>
    <InlineData(KitProfile.Compact, 1.0, 2.0)>
    Public Sub MetricResources_publishes_group_header_top_bottom_rule_and_lift_margin(profile As KitProfile, factor As Double, border As Double)
        Dim m As KitMetrics = KitMetrics.ForProfile(profile, factor)
        m.Border = border
        Dim dict As ResourceDictionary = MetricResources.Build(m)

        Dim topBottomKey As String = MetricResources.Key("BorderThickness.TopBottom")
        Dim marginKey As String = MetricResources.Key("GroupHeaderMargin")
        Assert.True(dict.Contains(topBottomKey), "Missing metric key " & topBottomKey)
        Assert.True(dict.Contains(marginKey), "Missing metric key " & marginKey)

        Dim rule As Thickness = Assert.IsType(Of Thickness)(dict(topBottomKey))
        Dim lift As Thickness = Assert.IsType(Of Thickness)(dict(marginKey))
        Assert.Equal(New Thickness(0.0, border, 0.0, border), rule)
        Assert.Equal(New Thickness(0.0, -border, 0.0, 0.0), lift)
        Assert.Equal(-rule.Top, lift.Top)
    End Sub

    <Fact>
    Public Sub MetricResources_publishes_focus_rect_and_mark_margins()
        Dim d1 As ResourceDictionary = MetricResources.Build(KitMetrics.ForProfile(KitProfile.Compact, 1.0))
        Assert.Equal(New Thickness(2.0, 1.0, 2.0, 1.0), Assert.IsType(Of Thickness)(d1(MetricResources.Key("FocusRectMargin"))))
        Assert.Equal(New Thickness(2.0), Assert.IsType(Of Thickness)(d1(MetricResources.Key("FocusMarkMargin"))))

        Dim d15 As ResourceDictionary = MetricResources.Build(KitMetrics.ForProfile(KitProfile.Compact, 1.5))
        Assert.Equal(New Thickness(3.0, 1.0, 3.0, 1.0), Assert.IsType(Of Thickness)(d15(MetricResources.Key("FocusRectMargin"))))
        Assert.Equal(New Thickness(3.0), Assert.IsType(Of Thickness)(d15(MetricResources.Key("FocusMarkMargin"))))
    End Sub

    <Fact>
    Public Sub MetricResources_publishes_purpose_and_scroll_body_margins()
        Dim d1 As ResourceDictionary = MetricResources.Build(KitMetrics.ForProfile(KitProfile.Compact, 1.0))
        Assert.Equal(New Thickness(0.0, 4.0, 8.0, 4.0), Assert.IsType(Of Thickness)(d1(MetricResources.Key("PurposeInlineMargin"))))
        Assert.Equal(New Thickness(0.0, 2.0, 0.0, 4.0), Assert.IsType(Of Thickness)(d1(MetricResources.Key("PurposeBelowMargin"))))
        Assert.Equal(New Thickness(0.0, 0.0, 0.0, 4.0), Assert.IsType(Of Thickness)(d1(MetricResources.Key("ScrollBodyPadding"))))
        Assert.Equal(New Thickness(0.0, 0.0, 0.0, 12.0), Assert.IsType(Of Thickness)(d1(MetricResources.Key("PageBottomPadding"))))

        Dim d15 As ResourceDictionary = MetricResources.Build(KitMetrics.ForProfile(KitProfile.Compact, 1.5))
        Assert.Equal(New Thickness(0.0, 6.0, 12.0, 6.0), Assert.IsType(Of Thickness)(d15(MetricResources.Key("PurposeInlineMargin"))))
        Assert.Equal(New Thickness(0.0, 3.0, 0.0, 6.0), Assert.IsType(Of Thickness)(d15(MetricResources.Key("PurposeBelowMargin"))))
        Assert.Equal(New Thickness(0.0, 0.0, 0.0, 6.0), Assert.IsType(Of Thickness)(d15(MetricResources.Key("ScrollBodyPadding"))))
        Assert.Equal(New Thickness(0.0, 0.0, 0.0, 18.0), Assert.IsType(Of Thickness)(d15(MetricResources.Key("PageBottomPadding"))))
    End Sub

    <Fact>
    Public Sub KitMetrics_compact_numbers()
        Dim m1 As KitMetrics = KitMetrics.ForProfile(KitProfile.Compact, 1.0)
        Dim expected As Double() = {12, 12, 24, 20, 28, 24, 14, 16, 20, 8, 4, 8, 72, 2, 1, 12, 20}
        Dim actual As Double() = {
            m1.Text, m1.TextSmall, m1.ControlHeight, m1.RowHeight, m1.EditorRowHeight,
            m1.GroupHeaderHeight, m1.CheckSize, m1.Glyph, m1.HeaderGlyph, m1.Gap,
            m1.GroupGap, m1.ButtonPadX, m1.AnswerMinWidth, m1.Radius, m1.Border,
            m1.RailIndent, m1.TargetMin
        }
        Assert.Equal(expected, actual)

        Dim m15 As KitMetrics = KitMetrics.ForProfile(KitProfile.Compact, 1.5)
        Assert.Equal(1.0, m15.Border)
        Assert.Equal(30.0, m15.RowHeight)
    End Sub

    <Fact>
    Public Sub KitCatalog_find_is_ordinal()
        Dim spec As New WindowSpec("hotkeys", Function() "Hotkeys", Nothing)
        Dim cat As New KitCatalog("viewer", New WindowSpec() {spec}, Array.Empty(Of DialogScene)())
        Assert.Same(spec, cat.Find("hotkeys"))
        Assert.Null(cat.Find("Hotkeys"))
    End Sub

    <Fact>
    Public Sub Glyphs_use_no_opacity()
        Dim glyphsDir As String = Path.Combine(FindRepoRoot(), "assets", "glyphs")
        Dim files As String() = Directory.GetFiles(glyphsDir, "*.svg")
        Assert.NotEmpty(files)
        For Each f As String In files
            Dim content As String = File.ReadAllText(f)
            Assert.DoesNotContain("opacity", content, StringComparison.OrdinalIgnoreCase)
        Next
    End Sub

    <Fact>
    Public Sub Every_glyph_has_a_geometry()
        Dim glyphsDir As String = Path.Combine(FindRepoRoot(), "assets", "glyphs")
        Dim catalog As New GlyphCatalog(New RepoAssetHost(glyphsDir))
        Dim files As String() = Directory.GetFiles(glyphsDir, "*.svg")
        Assert.NotEmpty(files)
        For Each f As String In files
            Dim id As String = Path.GetFileNameWithoutExtension(f)
            Dim geo As Geometry = catalog.Find(id)
            Assert.NotNull(geo)
            Assert.False(geo.IsEmpty(), "Empty geometry for glyph " & id)
            Assert.True(geo.IsFrozen, "Geometry not frozen for glyph " & id)
        Next
    End Sub

    Private NotInheritable Class RepoAssetHost
        Implements IKitHost

        Private ReadOnly _glyphsDir As String

        Public Sub New(glyphsDir As String)
            _glyphsDir = glyphsDir
        End Sub

        Public ReadOnly Property Strings As IKitStrings Implements IKitHost.Strings
            Get
                Return Nothing
            End Get
        End Property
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
        Public Function Palette() As KitPalette Implements IKitHost.Palette
            Return New KitPalette(True, False, DarkBaseColors())
        End Function
        Public ReadOnly Property IsHighContrast As Boolean Implements IKitHost.IsHighContrast
            Get
                Return False
            End Get
        End Property
        Public Event ThemeChanged As EventHandler Implements IKitHost.ThemeChanged
        Public Function Metrics() As KitMetrics Implements IKitHost.Metrics
            Return KitMetrics.ForProfile(KitProfile.Compact, 1.0)
        End Function
        Public ReadOnly Property Profile As KitProfile Implements IKitHost.Profile
            Get
                Return KitProfile.Compact
            End Get
        End Property
        Public Event ScaleChanged As EventHandler Implements IKitHost.ScaleChanged
        Public Event PartsChanged As EventHandler Implements IKitHost.PartsChanged
        Public ReadOnly Property Parts As IInstalledParts Implements IKitHost.Parts
            Get
                Return Nothing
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
            Return False
        End Function
        Public Sub OpenHelp(surfaceId As String, anchor As String) Implements IKitHost.OpenHelp
        End Sub
        Public Function LoadNavState(contextKey As String) As NavState Implements IKitHost.LoadNavState
            Return New NavState()
        End Function
        Public Sub SaveNavState(contextKey As String, state As NavState) Implements IKitHost.SaveNavState
        End Sub
        Public Function LoadListState(contextKey As String, listId As String) As ListState Implements IKitHost.LoadListState
            Return Nothing
        End Function
        Public Sub SaveListState(contextKey As String, listId As String, state As ListState) Implements IKitHost.SaveListState
        End Sub
        Public Function LoadPlacement(placementKey As String) As KitPlacement Implements IKitHost.LoadPlacement
            Return New KitPlacement With {.IsEmpty = True}
        End Function
        Public Sub SavePlacement(placementKey As String, placement As KitPlacement) Implements IKitHost.SavePlacement
        End Sub
        Public Function SearchMatches(query As String, caption As String, hint As String, options As IEnumerable(Of String)) As Boolean Implements IKitHost.SearchMatches
            Return False
        End Function
        Public Function TimingBegin() As Long Implements IKitHost.TimingBegin
            Return 0L
        End Function
        Public Sub TimingComplete(name As String, kind As KitTimingKind, startTicks As Long) Implements IKitHost.TimingComplete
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
    End Class

End Class
