Option Strict On

Imports System.Globalization
Imports System.IO
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports Fms.UiKit.Glyphs
Imports Fms.UiKit.Model
Imports Fms.UiKit.Shell
Imports Fms.UiKit.Spike
Imports Xunit

<Trait("Kind", "UiLayout")>
Public NotInheritable Class SpikeCaptureFacts

    Private Shared ReadOnly CaptureRoot As String = Path.Combine(Path.GetTempPath(), "fms-tests", "ui-captures")

    Private NotInheritable Class SceneDef
        Public ReadOnly WindowId As String
        Public ReadOnly PageId As String
        Public ReadOnly StateId As String
        Public ReadOnly InstalledSet As String
        Public ReadOnly Width As Double
        Public ReadOnly Height As Double

        Public Sub New(windowId As String, pageId As String, stateId As String, installedSet As String, width As Double, height As Double)
            Me.WindowId = windowId
            Me.PageId = pageId
            Me.StateId = stateId
            Me.InstalledSet = installedSet
            Me.Width = width
            Me.Height = height
        End Sub
    End Class

    Private Shared ReadOnly Scenes As SceneDef() = {
        New SceneDef("scheduled-manager", "scheduled", "filled", "scheduling-only", 960, 600),
        New SceneDef("scheduled-manager", "scheduled", "empty", "scheduling-only", 960, 600),
        New SceneDef("scheduled-manager", "scheduled", "off", "scheduling-only", 960, 600),
        New SceneDef("scheduled-manager", "scheduled-history", "filled", "scheduling-only", 960, 600),
        New SceneDef("scheduled-manager", "sched-run-all", "default", "scheduling-only", 400, 160),
        New SceneDef("hotkeys", "hotkeys", "default", "viewer-only", 720, 560),
        New SceneDef("hotkeys", "hotkeys", "editing", "viewer-only", 720, 560),
        New SceneDef("hotkeys", "hotkeys", "view-gestures", "viewer-only", 720, 560),
        New SceneDef("spike-text", "documents-text", "default", "viewer-only", 960, 600),
        New SceneDef("spike-text", "documents-text", "collapsed", "viewer-only", 960, 600)
    }

    Private Shared Function CaptureName(scene As SceneDef, lang As String, theme As String, scale As Integer, Optional suffix As String = "") As String
        Dim baseName As String = $"{scene.WindowId}__{scene.PageId}__{scene.StateId}__{scene.InstalledSet}__{lang}__{theme}__{scale}__compact"
        If Not String.IsNullOrEmpty(suffix) Then baseName &= "__" & suffix
        Return baseName & ".png"
    End Function

    Private Shared Function RenderScene(scene As SceneDef, host As FixtureHost, scale As Integer, idealText As Boolean) As BitmapSource
        Dim prevIdeal As Boolean = SpikeOptions.IdealText
        SpikeOptions.IdealText = idealText
        Try
            If scene.PageId = "sched-run-all" Then
                KitApp.EnsureForTest(host, New KitCatalog("manager", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                SpikeWindows.EnsureSpikeResources()
                Dim panel As New Border With {
                    .Width = scene.Width,
                    .Height = scene.Height,
                    .Padding = New Thickness(12),
                    .FlowDirection = If(host.IsRightToLeft, FlowDirection.RightToLeft, FlowDirection.LeftToRight)
                }
                panel.SetResourceReference(Border.BackgroundProperty, "Theme.SurfaceWindow")
                Dim sp As New StackPanel()
                Dim tb As New TextBlock With {
                    .Text = Global.FastMediaSorterCompanion.Localization.T("Выполнить сейчас все включённые операции?"),
                    .TextWrapping = TextWrapping.Wrap,
                    .Margin = New Thickness(0, 0, 0, 12)
                }
                tb.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
                sp.Children.Add(tb)
                Dim btns As New StackPanel With {.Orientation = Orientation.Horizontal, .HorizontalAlignment = HorizontalAlignment.Right}
                Dim b1 As New Button With {.Content = host.Strings.Cancel, .Margin = New Thickness(0, 0, 8, 0)}
                b1.SetResourceReference(FrameworkElement.StyleProperty, "Spike.Button")
                Dim b2 As New Button With {.Content = Global.FastMediaSorterCompanion.Localization.T("Запустить все сейчас"), .IsDefault = True}
                b2.SetResourceReference(FrameworkElement.StyleProperty, "Spike.Button")
                btns.Children.Add(b1) : btns.Children.Add(b2)
                sp.Children.Add(btns)
                panel.Child = sp
                TextOptions.SetTextFormattingMode(panel, If(idealText, TextFormattingMode.Ideal, TextFormattingMode.Display))
                Return SpikeSceneHost.RenderElement(panel, scene.Width, scene.Height, scale)
            End If

            If scene.WindowId = "scheduled-manager" Then
                Dim ctx = host.ManagerContext(scene.StateId)
                Dim spec = Global.FastMediaSorterCompanion.ManagerUiCatalog.ScheduledManager(ctx)
                Return SpikeSceneHost.RenderWindow(spec, host, scene.Width, scene.Height, scale,
                                                   Sub(w, sh)
                                                       If idealText Then TextOptions.SetTextFormattingMode(w, TextFormattingMode.Ideal)
                                                       sh.Navigate(scene.PageId)
                                                   End Sub).Item2
            End If

            If scene.WindowId = "hotkeys" Then
                Dim ctx = host.ViewerContext()
                Dim spec = Global.fmsl.ViewerUiCatalog.Hotkeys(ctx)
                Return SpikeSceneHost.RenderWindow(spec, host, scene.Width, scene.Height, scale,
                                                   Sub(w, sh)
                                                       If idealText Then TextOptions.SetTextFormattingMode(w, TextFormattingMode.Ideal)
                                                       If scene.StateId = "view-gestures" Then
                                                           sh.ShowView("gestures")
                                                       ElseIf scene.StateId = "editing" Then
                                                           Dim firstId As String = Global.fmsl.CustomHotkeys.Catalog(0).Id
                                                           sh.BeginListEdit(firstId, "combo")
                                                       End If
                                                   End Sub).Item2
            End If

            Dim vwCtx = host.ViewerContext()
            Dim txtSpec = Global.fmsl.ViewerUiCatalog.SpikeTextWindow(vwCtx)
            Return SpikeSceneHost.RenderWindow(txtSpec, host, scene.Width, scene.Height, scale,
                                               Sub(w, sh)
                                                   If idealText Then TextOptions.SetTextFormattingMode(w, TextFormattingMode.Ideal)
                                                   If scene.StateId = "collapsed" Then sh.SetAllGroups(False)
                                               End Sub).Item2
        Finally
            SpikeOptions.IdealText = prevIdeal
        End Try
    End Function

    <Fact>
    Public Sub Generate_review_and_glyph_captures()
        Sta.Run(
            Sub()
                Directory.CreateDirectory(CaptureRoot)
                Dim reviewDir As String = Path.Combine(CaptureRoot, "review")
                Dim accDir As String = Path.Combine(CaptureRoot, "acceptance")
                Dim glyphDir As String = Path.Combine(CaptureRoot, "glyphs")
                Dim ticketCapDir As String = Path.Combine(HostTypeFacts.FindRepoRoot(),
                                                          "docs", "specifications", "FMSWIN-0393_ui-overhaul-all-windows", "captures")
                Dim probeLogPath As String = Path.Combine(Path.GetTempPath(), "fms-tests", "spike-probe.txt")
                Directory.CreateDirectory(Path.GetDirectoryName(probeLogPath))

                If Not SpikeSceneHost.CanRasterizeWpf() Then
                    File.AppendAllText(probeLogPath,
                        $"L1/G1/G2/G3 rasterize=COULD NOT VERIFY (WPF RenderTargetBitmap outputs blank pixels in disconnected RDP session; RenderCapability.Tier=0x{RenderCapability.Tier:X})" & Environment.NewLine)
                    Return
                End If

                Directory.CreateDirectory(reviewDir)
                Directory.CreateDirectory(accDir)
                Directory.CreateDirectory(glyphDir)
                Directory.CreateDirectory(ticketCapDir)

                Dim reviewCount As Integer = 0
                ' 1. Review full: 10 scenes x 3 themes x 4 scales x ru = 120
                For Each theme As String In {"light", "dark", "contrast"}
                    For Each sc As Integer In {100, 150, 175, 225}
                        Using host As New FixtureHost(theme, 1.0, "ru")
                            For Each scene As SceneDef In Scenes
                                Dim bmp = RenderScene(scene, host, sc, idealText:=False)
                                SpikeSceneHost.SavePng(bmp, Path.Combine(reviewDir, CaptureName(scene, "ru", theme, sc)))
                                reviewCount += 1
                            Next
                        End Using
                    Next
                Next

                ' 2. Review scripts: 10 scenes x dark x 100 x (ar, bn, hi, zh) = 40 + 1 ja sample = 41
                For Each lang As String In {"ar", "bn", "hi", "zh"}
                    Using host As New FixtureHost("dark", 1.0, lang)
                        For Each scene As SceneDef In Scenes
                            Dim bmp = RenderScene(scene, host, 100, idealText:=False)
                            SpikeSceneHost.SavePng(bmp, Path.Combine(reviewDir, CaptureName(scene, lang, "dark", 100)))
                            reviewCount += 1
                        Next
                    End Using
                Next
                Using jaHost As New FixtureHost("dark", 1.0, "en")
                    KitApp.EnsureForTest(jaHost, New KitCatalog("ja", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                    SpikeWindows.EnsureSpikeResources()
                    Dim jaRoot As New Border With {.Width = 760, .Height = 280}
                    jaRoot.SetResourceReference(Border.BackgroundProperty, "Theme.SurfaceWindow")
                    jaRoot.Child = SeededFaultPages.ScriptSample_ja(jaHost)
                    Dim jaBmp = SpikeSceneHost.RenderElement(jaRoot, 760, 280, 100)
                    SpikeSceneHost.SavePng(jaBmp, Path.Combine(reviewDir, "spike-script__sample__default__viewer-only__ja__dark__100__compact.png"))
                    reviewCount += 1
                End Using

                ' 3. Review text mode: 3 scenes x dark x 100 x (ru, ar, zh) x (Display, Ideal) = 18
                Dim textScenes As SceneDef() = {Scenes(0), Scenes(5), Scenes(8)}
                For Each lang As String In {"ru", "ar", "zh"}
                    Using host As New FixtureHost("dark", 1.0, lang)
                        For Each scene As SceneDef In textScenes
                            For Each ideal As Boolean In {False, True}
                                Dim bmp = RenderScene(scene, host, 100, idealText:=ideal)
                                SpikeSceneHost.SavePng(bmp, Path.Combine(reviewDir, CaptureName(scene, lang, "dark", 100, If(ideal, "ideal", "display"))))
                                reviewCount += 1
                            Next
                        Next
                    End Using
                Next

                ' 4. Acceptance captures: 10 scenes x (light, dark) x (100, 175, 225) x ru = 60 (saved in temp; key sheets copied to ticket folder)
                Dim accCount As Integer = 0
                For Each theme As String In {"light", "dark"}
                    For Each sc As Integer In {100, 175, 225}
                        Using host As New FixtureHost(theme, 1.0, "ru")
                            For Each scene As SceneDef In Scenes
                                Dim bmp = RenderScene(scene, host, sc, idealText:=False)
                                Dim fname As String = CaptureName(scene, "ru", theme, sc)
                                SpikeSceneHost.SavePng(bmp, Path.Combine(accDir, fname))
                                accCount += 1
                            Next
                        End Using
                    Next
                Next

                ' 5. Glyph sheets (4 sheets: 16/20 x dark/light) + pixel comparison table vs GlyphRenderer (G2)
                Dim glyphsFolder As String = Path.Combine(HostTypeFacts.FindRepoRoot(), "assets", "glyphs")
                Dim glyphIds As String() = Directory.GetFiles(glyphsFolder, "*.svg").
                    Select(Function(p) Path.GetFileNameWithoutExtension(p)).
                    OrderBy(Function(n) n, StringComparer.Ordinal).
                    ToArray()

                Dim diffLines As New List(Of String)()
                diffLines.Add("glyph_id,size,theme,differing_pixels,total_pixels,diff_percent")

                For Each theme As String In {"dark", "light"}
                    Using host As New FixtureHost(theme, 1.0, "ru")
                        KitApp.EnsureForTest(host, New KitCatalog("glyphs", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                        Dim pal = host.Palette()
                        Dim fgColor = pal.ColorOf("TextPrimary")
                        Dim bgColor = pal.ColorOf("SurfaceWindow")
                        Dim fgBrush As New SolidColorBrush(fgColor) : fgBrush.Freeze()
                        Dim bgBrush As New SolidColorBrush(bgColor) : bgBrush.Freeze()
                        Dim drawColor As System.Drawing.Color = System.Drawing.Color.FromArgb(fgColor.A, fgColor.R, fgColor.G, fgColor.B)

                        For Each sz As Integer In {16, 20}
                            Dim cols As Integer = 16
                            Dim rows As Integer = CInt(Math.Ceiling(glyphIds.Length / CDbl(cols)))
                            Dim cellW As Integer = sz * 2 + 12
                            Dim cellH As Integer = sz + 8
                            Dim sheet As New Canvas With {
                                .Width = cols * cellW,
                                .Height = rows * cellH,
                                .Background = bgBrush
                            }
                            For idx As Integer = 0 To glyphIds.Length - 1
                                Dim gid As String = glyphIds(idx)
                                Dim colIdx As Integer = idx Mod cols
                                Dim rowIdx As Integer = idx \ cols
                                Dim gEl As New KitGlyph With {.GlyphId = gid, .Ink = fgBrush, .Side = sz}
                                Canvas.SetLeft(gEl, colIdx * cellW + 4)
                                Canvas.SetTop(gEl, rowIdx * cellH + 4)
                                sheet.Children.Add(gEl)

                                ' Pixel diff against existing GlyphRenderer on dark/16 and dark/20
                                If theme = "dark" Then
                                    Dim diffPx As Integer = CompareGlyphPixels(gid, sz, fgBrush, drawColor, host)
                                    Dim totalPx As Integer = sz * sz
                                    Dim pct As Double = (diffPx * 100.0) / totalPx
                                    diffLines.Add($"{gid},{sz},{theme},{diffPx},{totalPx},{pct.ToString("F1", CultureInfo.InvariantCulture)}")
                                End If
                            Next
                            Dim sheetBmp = SpikeSceneHost.RenderElement(sheet, sheet.Width, sheet.Height, 100)
                            Dim sheetName As String = $"glyphs__{theme}__{sz}.png"
                            SpikeSceneHost.SavePng(sheetBmp, Path.Combine(glyphDir, sheetName))
                            SpikeSceneHost.SavePng(sheetBmp, Path.Combine(ticketCapDir, sheetName))
                        Next
                    End Using
                Next

                File.WriteAllLines(Path.Combine(glyphDir, "glyph-diff.csv"), diffLines)
                File.WriteAllLines(Path.Combine(ticketCapDir, "glyph-diff.csv"), diffLines)

                Assert.Equal(179, reviewCount)
                Assert.Equal(60, accCount)
            End Sub)
    End Sub

    Private Shared Function CompareGlyphPixels(gid As String, sz As Integer, wpfBrush As Brush, gdiColor As System.Drawing.Color, host As FixtureHost) As Integer
        Dim gEl As New KitGlyph With {.GlyphId = gid, .Ink = wpfBrush, .Side = sz}
        Dim rtb As RenderTargetBitmap = SpikeSceneHost.RenderElement(gEl, sz, sz, 100)
        Dim wpfPixels(sz * sz * 4 - 1) As Byte
        rtb.CopyPixels(wpfPixels, sz * 4, 0)

        Dim differing As Integer = 0
        Using gdiBmp As System.Drawing.Bitmap = Global.fmsl.GlyphRenderer.Render(gid, sz, gdiColor, Function(n) host.OpenAsset(n))
            For y As Integer = 0 To sz - 1
                For x As Integer = 0 To sz - 1
                    Dim gdiPx As System.Drawing.Color = gdiBmp.GetPixel(x, y)
                    Dim off As Integer = (y * sz + x) * 4
                    Dim wpfA As Integer = wpfPixels(off + 3)
                    If Math.Abs(CInt(gdiPx.A) - wpfA) > 64 Then
                        differing += 1
                    End If
                Next
            Next
        End Using
        Return differing
    End Function

End Class
