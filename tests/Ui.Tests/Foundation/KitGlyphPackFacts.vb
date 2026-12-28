Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell
Imports Sza.UiKit.Theme
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class KitGlyphPackFacts

    <Fact>
    Public Sub Embedded_pack_resource_is_present_matches_vendored_assets_and_excludes_branding()
        Dim asm = GetType(KitGlyphPack).Assembly
        Dim resources As String() = asm.GetManifestResourceNames()
        Assert.Contains(KitGlyphPack.ResourceName, resources)

        Dim pack As KitGlyphPack = KitGlyphPack.Default
        Assert.Equal("0.55", pack.IconSetVersion)
        Assert.Contains("ICON-SET 0.55", pack.CatalogVersions, StringComparison.Ordinal)
        Assert.Equal(385, pack.Count)
        Assert.Equal(pack.Count, pack.GlyphIds.Count)

        Dim repoRoot As String = HostTypeFacts.FindRepoRoot()
        Dim vocabPath As String = Path.Combine(repoRoot, "tests", "Lite.Tests", "TestData", "icon-vocabulary", "vocabulary.jsonl")
        Dim vocabBytes As Byte() = File.ReadAllBytes(vocabPath)
        Dim expectedVocabSha As String = ComputeSha256(vocabBytes)
        Assert.Equal(expectedVocabSha, pack.VocabularySha256)

        Dim assetsDir As String = Path.Combine(repoRoot, "assets", "glyphs")
        Dim vendoredFiles As String() = Directory.GetFiles(assetsDir, "*.svg")
        Assert.NotEmpty(vendoredFiles)
        For Each filePath As String In vendoredFiles
            Dim id As String = Path.GetFileNameWithoutExtension(filePath)
            Assert.True(pack.Contains(id), "Missing vendored glyph in embedded pack: " & id)
            Dim sha As String = Nothing
            Assert.True(pack.TryGetSha256(id, sha), "Missing SHA-256 for: " & id)
            Assert.Equal(ComputeSha256(File.ReadAllBytes(filePath)), sha)
        Next

        Dim allowedRoles As New HashSet(Of String)(StringComparer.Ordinal) From {"content", "accent", "category", "state"}
        For Each id As String In pack.GlyphIds
            Assert.False(id.StartsWith("brand.", StringComparison.Ordinal), "Brand glyph must stay outside embedded pack: " & id)
            Assert.NotEqual("feature.game", id)
            Assert.NotEqual("exchange-mark", id)
            Dim svg As String = Nothing
            Assert.True(pack.TryGetSvg(id, svg))
            Assert.DoesNotContain("opacity", svg, StringComparison.OrdinalIgnoreCase)
            Assert.True(allowedRoles.Contains(pack.ColourRoleOf(id)), "Unexpected colour role for " & id)
            Using stream As Stream = pack.OpenStream(id)
                Assert.NotNull(stream)
                Assert.True(stream.Length > 0)
            End Using
        Next

        For Each excludedId As String In {"brand.android", "brand.google-drive", "feature.game", "exchange-mark",
                                          "system.mobile-network--level-0", "system.mobile-network--level-3"}
            Assert.False(pack.Contains(excludedId), "Excluded glyph should not be embedded: " & excludedId)
        Next
    End Sub

    <Fact>
    Public Sub Minimal_offline_host_resolves_every_kit_glyph_including_dialogs_and_rail()
        Dim host As New MinimalOfflineHost()
        Dim catalog As New GlyphCatalog(host)

        Dim kitGlyphIds As New List(Of String) From {
            "action.choose-file", "action.choose-folder", "action.clear-input", "action.confirm",
            "action.copy", "action.paste", "action.redo", "action.refresh", "action.search",
            "action.undo", "app.help", "app.info", "app.schedule", "content.document",
            "content.folder", "nav.back", "nav.collapse", "nav.dropdown", "nav.exit",
            "nav.expand", "nav.forward", "nav.go-to", "nav.menu", "nav.more", "nav.open-external",
            "status.error", "status.locked", "status.ok", "status.unknown", "status.warning"
        }

        ' Indirect helpers used by dialogs, status band, and rail state rows (FloatingNotice uses the same four tone ids).
        For Each tone As Tone In [Enum].GetValues(Of Tone)()
            Dim qg As String = QuestionView.SeverityGlyph(tone)
            If Not String.IsNullOrEmpty(qg) Then kitGlyphIds.Add(qg)
            Dim sg As String = StatusBand.ToneGlyph(tone)
            If Not String.IsNullOrEmpty(sg) Then kitGlyphIds.Add(sg)
        Next
        For Each st As PartState In [Enum].GetValues(Of PartState)()
            Dim pg As String = PartStateRules.GlyphOf(st)
            If Not String.IsNullOrEmpty(pg) Then kitGlyphIds.Add(pg)
        Next

        For Each id As String In kitGlyphIds.Distinct(StringComparer.Ordinal)
            Dim geo As Geometry = catalog.Find(id)
            Assert.NotNull(geo)
            Assert.False(geo.IsEmpty(), "Empty geometry for kit glyph: " & id)
            Assert.True(geo.IsFrozen, "Geometry not frozen for kit glyph: " & id)
        Next

        ' A throwing OpenAsset must still fall back to the embedded pack.
        Dim throwingCatalog As New GlyphCatalog(New MinimalOfflineHost(throwOnOpenAsset:=True))
        Dim recovered As Geometry = throwingCatalog.Find("app.help")
        Assert.NotNull(recovered)
        Assert.False(recovered.IsEmpty())
        Assert.True(recovered.IsFrozen)

        ' ShellView picks nav.menu when available through the embedded pack (instead of falling back to nav.more).
        Sta.Run(
            Sub()
                KitApp.CloseAll()
                KitApp.EnsureForTest(host, New KitCatalog("offline", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                Dim view As New ShellView()
                view.RefreshDrawerGlyph()
                Assert.Equal("nav.menu", view.EffectiveDrawerGlyph)
            End Sub)

        ' Verify no dead nav.file / nav.folder fallback strings remain in KitListBox / PickerView.
        Dim repoRoot As String = HostTypeFacts.FindRepoRoot()
        Assert.DoesNotContain("""nav.file""", File.ReadAllText(Path.Combine(repoRoot, "src", "UiKit", "Lists", "KitListBox.vb")), StringComparison.Ordinal)
        Assert.DoesNotContain("""nav.folder""", File.ReadAllText(Path.Combine(repoRoot, "src", "UiKit", "Dialogs", "PickerView.vb")), StringComparison.Ordinal)
    End Sub

    <Fact>
    Public Sub Transitive_scheduled_kit_glyphs_including_cyrflip_0488_resolve_and_render_offline()
        Dim host As New MinimalOfflineHost()
        Dim catalog As New GlyphCatalog(host)

        ' Includes app.schedule (CYRFLP-0488) and all other glyphs referenced by Sza.ScheduledKit plus content.history.
        Dim transitiveIds As String() = {
            "app.schedule", "action.add", "action.choose-folder", "action.clear-all", "action.delete",
            "action.edit", "action.export", "action.import", "action.run", "action.search",
            "action.unarchive", "content.devices", "content.folder", "content.history",
            "media.play", "source.recent", "source.resource", "status.error", "status.warning",
            "system.internet"
        }

        For Each id As String In transitiveIds
            Dim geo As Geometry = catalog.Find(id)
            Assert.NotNull(geo)
            Assert.False(geo.IsEmpty(), "Empty transitive geometry: " & id)
            Assert.True(geo.IsFrozen, "Unfrozen transitive geometry: " & id)
        Next

        ' Every single embedded glyph parses cleanly to non-empty frozen Geometry.
        For Each id As String In KitGlyphPack.Default.GlyphIds
            Dim geo As Geometry = KitGlyphPack.Default.TryGetGlyphGeometry(id)
            Assert.NotNull(geo)
            Assert.False(geo.IsEmpty(), "Empty embedded geometry: " & id)
            Assert.True(geo.IsFrozen, "Unfrozen embedded geometry: " & id)
        Next

        Sta.Run(
            Sub()
                KitApp.CloseAll()
                KitApp.EnsureForTest(host, New KitCatalog("offline", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                Dim ink As Color = KitThemes.For("dark").ColorOf("TextPrimary")
                Dim schedPixels As Byte() = RenderGlyphPixels("app.schedule", ink, rtl:=False, size:=24)
                Assert.True(CountOpaquePixels(schedPixels, 24, 24, 128) > 40, "app.schedule rendered too few opaque pixels")

                ' Outline glyph stays hollow in the center.
                Dim rectPixels As Byte() = RenderGlyphPixels("tool.rectangle", ink, rtl:=False, size:=24)
                Assert.True(PixelAt(rectPixels, 24, 12, 12).A < 16, "tool.rectangle center must stay hollow")
                Assert.True(PixelAt(rectPixels, 24, 3, 12).A > 128, "tool.rectangle edge must be inked")

                ' Stroked outline with group transform stays hollow.
                Dim pinOffPixels As Byte() = RenderGlyphPixels("action.pin--off", ink, rtl:=False, size:=24)
                Assert.True(PixelAt(pinOffPixels, 24, 12, 7).A < 64, "action.pin--off head must stay hollow")

                ' Group transform keeps top row empty for action.paste.
                Dim pastePixels As Byte() = RenderGlyphPixels("action.paste", ink, rtl:=False, size:=24)
                Dim topRowInk As Integer = 0
                For x As Integer = 0 To 23
                    If PixelAt(pastePixels, 24, x, 0).A > 128 Then topRowInk += 1
                Next
                Assert.Equal(0, topRowInk)

                ' Stroke linecap=round renders feature.live-broadcast cleanly.
                Dim livePixels As Byte() = RenderGlyphPixels("feature.live-broadcast", ink, rtl:=False, size:=24)
                Assert.True(CountOpaquePixels(livePixels, 24, 24, 128) > 30, "feature.live-broadcast rendered too few opaque pixels")
            End Sub)
    End Sub

    <Fact>
    Public Sub Missing_keys_return_nothing_without_throwing_and_respect_opt_out()
        Dim host As New MinimalOfflineHost()
        Dim catalog As New GlyphCatalog(host)
        Dim pack As KitGlyphPack = KitGlyphPack.Default

        For Each missing As String In {Nothing, "", "   ", "missing.glyph", "exchange-mark", "nav.file", "nav.folder"}
            Assert.Null(catalog.Find(missing))
            Assert.False(catalog.Exists(missing))
            Assert.Null(pack.TryGetGlyphGeometry(missing))
            Assert.False(pack.Contains(missing))
            Assert.Null(pack.OpenStream(missing))
            Assert.False(pack.MirrorsInRtl(missing))
            Assert.Equal("content", pack.ColourRoleOf(missing))
        Next

        Dim optOutCatalog As New GlyphCatalog(host, Nothing, useEmbeddedDefaults:=False)
        Assert.Null(optOutCatalog.Find("app.help"))
        Assert.False(optOutCatalog.Exists("app.help"))

        ' Malformed/unknown metadata defaults safely per ICON-SET section 5.
        Dim custom As KitGlyphPack = KitGlyphPack.FromJson("{""glyphs"":{""test.x"":{""svg"":""<svg viewBox=\""0 0 24 24\""><path d=\""M2 2h4v4H2z\"" fill=\""currentColor\""/></svg>"",""colour"":""unknown"",""rtl"":""weird""}}}")
        Assert.Equal("content", custom.ColourRoleOf("test.x"))
        Assert.False(custom.MirrorsInRtl("test.x"))
    End Sub

    <Fact>
    Public Sub Product_override_precedence_wins_over_embedded_pack()
        Dim delegateGeo As New RectangleGeometry(New Rect(1, 1, 10, 10))
        Dim providerGeo As New RectangleGeometry(New Rect(2, 2, 12, 12))
        Const customSvg As String = "<svg xmlns=""http://www.w3.org/2000/svg"" width=""24"" height=""24"" viewBox=""0 0 24 24""><path d=""M3 3h18v18H3z"" fill=""currentColor""/></svg>"

        Dim host As New OverrideHost(
            providerMap:=New Dictionary(Of String, Geometry)(StringComparer.Ordinal) From {
                {"app.help", providerGeo},
                {"action.copy", providerGeo}
            },
            svgMap:=New Dictionary(Of String, String)(StringComparer.Ordinal) From {
                {"action.copy", customSvg},
                {"app.info", customSvg},
                {"exchange-mark", customSvg}
            })

        Dim catalog As New GlyphCatalog(host,
            Function(id) If(String.Equals(id, "app.help", StringComparison.Ordinal), delegateGeo, Nothing))

        ' 1. Delegate beats host provider, OpenAsset, and embedded pack.
        Dim helpGeo As Geometry = catalog.Find("app.help")
        Assert.Equal(delegateGeo.Bounds, helpGeo.Bounds)
        Assert.DoesNotContain("glyphs/app.help.svg", host.RequestedAssets)

        ' 2. Host IKitGlyphProvider beats OpenAsset and embedded pack.
        Dim copyGeo As Geometry = catalog.Find("action.copy")
        Assert.Equal(providerGeo.Bounds, copyGeo.Bounds)
        Assert.DoesNotContain("glyphs/action.copy.svg", host.RequestedAssets)

        ' 3. Host OpenAsset SVG beats embedded pack.
        Dim infoGeo As Geometry = catalog.Find("app.info")
        Assert.Equal(New Rect(3, 3, 18, 18), infoGeo.Bounds)
        Assert.Contains("glyphs/app.info.svg", host.RequestedAssets)

        ' 4. Product branding via OpenAsset works without hardcoding in Sza.UiKit.
        Dim brandGeo As Geometry = catalog.Find("exchange-mark")
        Assert.Equal(New Rect(3, 3, 18, 18), brandGeo.Bounds)
        Assert.Contains("glyphs/exchange-mark.svg", host.RequestedAssets)

        ' 5. Non-overridden glyph falls back to embedded pack.
        Dim schedGeo As Geometry = catalog.Find("app.schedule")
        Assert.NotNull(schedGeo)
        Assert.False(schedGeo.IsEmpty())
        Assert.Contains("glyphs/app.schedule.svg", host.RequestedAssets)
    End Sub

    <Fact>
    Public Sub Mirrored_directions_match_vocabulary_and_flip_only_mirror_glyphs_in_rtl()
        Dim repoRoot As String = HostTypeFacts.FindRepoRoot()
        Dim vocabPath As String = Path.Combine(repoRoot, "tests", "Lite.Tests", "TestData", "icon-vocabulary", "vocabulary.jsonl")
        Dim expectedMirrored As New SortedSet(Of String)(StringComparer.Ordinal)
        For Each line As String In File.ReadAllLines(vocabPath, Encoding.UTF8)
            If String.IsNullOrWhiteSpace(line) Then Continue For
            Using doc As JsonDocument = JsonDocument.Parse(line)
                Dim root = doc.RootElement
                Dim rtlEl As JsonElement
                If root.TryGetProperty("rtl", rtlEl) AndAlso String.Equals(rtlEl.GetString(), "mirror", StringComparison.Ordinal) Then
                    Dim id As String = root.GetProperty("id").GetString()
                    If Not String.IsNullOrEmpty(id) Then expectedMirrored.Add(id)
                End If
            End Using
        Next

        Assert.Equal(9, expectedMirrored.Count)
        Assert.Equal(expectedMirrored.ToArray(), KitGlyphPack.Default.MirroredGlyphIds.ToArray())
        Assert.Equal(expectedMirrored.ToArray(), KitGlyph.MirroredGlyphIds.ToArray())
        For Each id As String In expectedMirrored
            Assert.True(KitGlyph.MirrorsInRtl(id), "Expected RTL mirror for " & id)
        Next
        Assert.True(KitGlyph.MirrorsInRtl("media.to-start"))
        Assert.True(KitGlyph.MirrorsInRtl("media.to-end"))

        For Each fixedId As String In {"media.previous", "media.next", "media.play", "app.schedule", "nav.dropdown", "nav.more"}
            Assert.False(KitGlyph.MirrorsInRtl(fixedId), "Expected fixed direction for " & fixedId)
        Next

        Sta.Run(
            Sub()
                KitApp.CloseAll()
                Dim host As New MinimalOfflineHost()
                KitApp.EnsureForTest(host, New KitCatalog("rtl-test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                Dim ink As Color = KitThemes.For("dark").ColorOf("TextPrimary")

                For Each mirrorId As String In {"nav.back", "media.to-start"}
                    Dim ltr As Byte() = RenderGlyphPixels(mirrorId, ink, rtl:=False, size:=24)
                    Dim rtl As Byte() = RenderGlyphPixels(mirrorId, ink, rtl:=True, size:=24)
                    Assert.False(ltr.SequenceEqual(rtl), "Expected mirrored pixels to differ for " & mirrorId)
                    Assert.True(IsHorizontallyMirrored(ltr, rtl, 24, 24), "Pixels were not horizontally mirrored for " & mirrorId)
                Next

                For Each fixedId As String In {"media.play", "media.previous"}
                    Dim ltr As Byte() = RenderGlyphPixels(fixedId, ink, rtl:=False, size:=24)
                    Dim rtl As Byte() = RenderGlyphPixels(fixedId, ink, rtl:=True, size:=24)
                    Assert.True(ltr.SequenceEqual(rtl), "Fixed glyph must not mirror in RTL: " & fixedId)
                Next
            End Sub)
    End Sub

    <Fact>
    Public Sub Themed_rendering_uses_single_theme_ink_and_preserves_icon_render_roles()
        Dim pack As KitGlyphPack = KitGlyphPack.Default
        Assert.Equal("content", pack.ColourRoleOf("app.help"))
        Assert.Equal("Theme.TextPrimary", pack.RoleResourceKey("app.help"))
        Assert.Equal("category", pack.ColourRoleOf("content.document"))
        Assert.Equal("state", pack.ColourRoleOf("status.ok"))
        Assert.Equal("accent", pack.ColourRoleOf("app.logo"))
        Assert.Equal("Theme.Accent", pack.RoleResourceKey("app.logo"))

        Sta.Run(
            Sub()
                KitApp.CloseAll()
                Dim host As New MinimalOfflineHost()
                KitApp.EnsureForTest(host, New KitCatalog("theme-test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))

                For Each themeName As String In {"light", "dark", "contrast"}
                    Dim pal As KitPalette = KitThemes.For(themeName)
                    Dim bg As Color = pal.ColorOf("SurfaceWindow")
                    Dim textInk As Color = pal.ColorOf("TextPrimary")
                    Dim warnInk As Color = If(themeName = "contrast", pal.ColorOf("TextPrimary"), pal.ColorOf("WarningGlyph"))

                    Assert.True(KitPalette.Contrast(textInk, bg) >= 3.0, $"Text ink contrast below 3:1 in {themeName}")
                    Assert.True(KitPalette.Contrast(warnInk, bg) >= 3.0, $"Warning glyph contrast below 3:1 in {themeName}")

                    For Each pair As Tuple(Of String, Color) In {Tuple.Create("app.help", textInk), Tuple.Create("status.warning", warnInk)}
                        Dim pixels As Byte() = RenderGlyphPixels(pair.Item1, pair.Item2, rtl:=False, size:=24)
                        Dim inked As Integer = 0
                        For y As Integer = 0 To 23
                            For x As Integer = 0 To 23
                                Dim px As Color = PixelAt(pixels, 24, x, y)
                                If px.A < 64 Then Continue For
                                inked += 1
                                Assert.InRange(Math.Abs(CInt(px.R) - pair.Item2.R), 0, 3)
                                Assert.InRange(Math.Abs(CInt(px.G) - pair.Item2.G), 0, 3)
                                Assert.InRange(Math.Abs(CInt(px.B) - pair.Item2.B), 0, 3)
                            Next
                        Next
                        Assert.True(inked > 20, $"Too few inked pixels for {pair.Item1} in {themeName}")
                    Next
                Next
            End Sub)
    End Sub

    Private Shared Function RenderGlyphPixels(glyphId As String, ink As Color, rtl As Boolean, size As Integer) As Byte()
        Dim brush As New SolidColorBrush(ink)
        brush.Freeze()
        Dim glyph As New KitGlyph With {
            .GlyphId = glyphId,
            .Ink = brush,
            .Side = size,
            .Width = size,
            .Height = size
        }
        Dim container As New Border With {
            .Width = size,
            .Height = size,
            .FlowDirection = If(rtl, FlowDirection.RightToLeft, FlowDirection.LeftToRight),
            .Child = glyph
        }
        container.Measure(New Size(size, size))
        container.Arrange(New Rect(0, 0, size, size))
        container.UpdateLayout()

        Dim rtb As New RenderTargetBitmap(size, size, 96.0, 96.0, PixelFormats.Pbgra32)
        rtb.Render(container)
        Dim pixels(size * size * 4 - 1) As Byte
        rtb.CopyPixels(pixels, size * 4, 0)
        Return pixels
    End Function

    Private Shared Function PixelAt(pixels As Byte(), width As Integer, x As Integer, y As Integer) As Color
        Dim idx As Integer = (y * width + x) * 4
        Dim b As Byte = pixels(idx)
        Dim g As Byte = pixels(idx + 1)
        Dim r As Byte = pixels(idx + 2)
        Dim a As Byte = pixels(idx + 3)
        If a = 0 Then Return Color.FromArgb(0, 0, 0, 0)
        Return Color.FromArgb(
            a,
            CByte(Math.Min(255, CInt(Math.Round(r * 255.0 / a)))),
            CByte(Math.Min(255, CInt(Math.Round(g * 255.0 / a)))),
            CByte(Math.Min(255, CInt(Math.Round(b * 255.0 / a)))))
    End Function

    Private Shared Function CountOpaquePixels(pixels As Byte(), width As Integer, height As Integer, minAlpha As Byte) As Integer
        Dim count As Integer = 0
        For y As Integer = 0 To height - 1
            For x As Integer = 0 To width - 1
                If pixels((y * width + x) * 4 + 3) >= minAlpha Then count += 1
            Next
        Next
        Return count
    End Function

    Private Shared Function IsHorizontallyMirrored(ltr As Byte(), rtl As Byte(), width As Integer, height As Integer) As Boolean
        Dim compared As Integer = 0
        Dim mirrorMismatch As Integer = 0
        Dim sameMismatch As Integer = 0
        For y As Integer = 0 To height - 1
            For x As Integer = 0 To width - 1
                Dim aL As Integer = ltr((y * width + x) * 4 + 3)
                Dim aR As Integer = rtl((y * width + (width - 1 - x)) * 4 + 3)
                Dim aRSame As Integer = rtl((y * width + x) * 4 + 3)
                If aL > 0 OrElse aR > 0 Then
                    compared += 1
                    If Math.Abs(aL - aR) > 12 Then mirrorMismatch += 1
                End If
                If (aL > 0 OrElse aRSame > 0) AndAlso Math.Abs(aL - aRSame) > 12 Then sameMismatch += 1
            Next
        Next
        ' Allow minor negative-scale diagonal AA rounding while ensuring the silhouette flipped horizontally.
        Return compared > 0 AndAlso mirrorMismatch <= Math.Max(4, CInt(compared * 0.15)) AndAlso sameMismatch >= Math.Max(1, CInt(compared * 0.5))
    End Function

    Private Shared Function ComputeSha256(bytes As Byte()) As String
        Return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()
    End Function

    Private NotInheritable Class MinimalOfflineHost
        Implements IKitHost

        Private ReadOnly _throwOnOpenAsset As Boolean

        Public Sub New(Optional throwOnOpenAsset As Boolean = False)
            _throwOnOpenAsset = throwOnOpenAsset
        End Sub

        Public ReadOnly Property Strings As IKitStrings Implements IKitHost.Strings
            Get
                Return New KitDefaultStrings()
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
            Return KitThemes.For("dark")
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
            If _throwOnOpenAsset Then Throw New IOException("Offline host has no filesystem asset: " & logicalName)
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

    Private NotInheritable Class OverrideHost
        Implements IKitHost
        Implements IKitGlyphProvider

        Private ReadOnly _providerMap As IReadOnlyDictionary(Of String, Geometry)
        Private ReadOnly _svgMap As IReadOnlyDictionary(Of String, String)
        Public ReadOnly Property RequestedAssets As New List(Of String)()

        Public Sub New(providerMap As IReadOnlyDictionary(Of String, Geometry),
                       svgMap As IReadOnlyDictionary(Of String, String))
            _providerMap = providerMap
            _svgMap = svgMap
        End Sub

        Public Function TryGetGlyphGeometry(glyphId As String) As Geometry Implements IKitGlyphProvider.TryGetGlyphGeometry
            Dim geo As Geometry = Nothing
            If glyphId IsNot Nothing AndAlso _providerMap.TryGetValue(glyphId, geo) Then Return geo
            Return Nothing
        End Function

        Public Function OpenAsset(logicalName As String) As Stream Implements IKitHost.OpenAsset
            RequestedAssets.Add(logicalName)
            If logicalName IsNot Nothing AndAlso logicalName.StartsWith("glyphs/", StringComparison.Ordinal) AndAlso logicalName.EndsWith(".svg", StringComparison.Ordinal) Then
                Dim id As String = logicalName.Substring("glyphs/".Length, logicalName.Length - "glyphs/".Length - ".svg".Length)
                Dim svg As String = Nothing
                If _svgMap.TryGetValue(id, svg) Then
                    Return New MemoryStream(Encoding.UTF8.GetBytes(svg), writable:=False)
                End If
            End If
            Return Nothing
        End Function

        Public ReadOnly Property Strings As IKitStrings Implements IKitHost.Strings
            Get
                Return New KitDefaultStrings()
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
            Return KitThemes.For("dark")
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
