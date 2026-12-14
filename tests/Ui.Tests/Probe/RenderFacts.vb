Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports System.IO
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Data
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Probe
Imports Sza.UiKit.Shell
Imports Xunit

<Collection("UiSerial")>
<Trait("Kind", "UiKit")>
Public NotInheritable Class RenderFacts

    <StaFact>
    Public Sub CleanWindowHasTheStagePixelSize()
        Sta.Run(
            Sub()
                Using SceneLanguage.Apply("ru")
                    Dim host = New CustomPartsHost(FixtureHost.ForViewer(), helpExists:=True)
                    Dim spec = FixtureWindows.Clean(New FixtureWindows.Store())
                    KitApp.EnsureForTest(host, New KitCatalog("fixture", {spec}, Array.Empty(Of DialogScene)()))

                    Dim outDir As String = Path.Combine(Path.GetTempPath(), "fms-tests", "render-size-" & Guid.NewGuid().ToString("N"))
                    Try
                        For Each scale As Integer In {100, 175}
                            Dim scene As New ProbeScene With {.Language = "ru", .ScalePercent = scale, .Theme = "light", .SetId = "viewer-only"}
                            Dim sh As New SceneHost(host, scene, SceneSets.Parts("viewer-only"))
                            Dim expectedW As Integer
                            Dim expectedH As Integer
                            Using stage = ProbeStage.ForPage(spec, FixtureWindows.PageId, scene, sh, ProbeOptions.Default)
                                expectedW = stage.PixelWidth
                                expectedH = stage.PixelHeight
                            End Using

                            Dim png As String = Path.Combine(outDir, CaptureName.FileName(spec.Id, FixtureWindows.PageId, scene))
                            PageRenderer.SavePng(spec, FixtureWindows.PageId, scene, host, png)
                            Assert.True(File.Exists(png))
                            Using fs As New FileStream(png, FileMode.Open, FileAccess.Read, FileShare.Read)
                                Dim dec As New PngBitmapDecoder(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad)
                                Dim frame = dec.Frames(0)
                                Assert.Equal(expectedW, frame.PixelWidth)
                                Assert.Equal(expectedH, frame.PixelHeight)
                            End Using
                        Next
                    Finally
                        Try
                            If Directory.Exists(outDir) Then Directory.Delete(outDir, recursive:=True)
                        Catch
                        End Try
                    End Try
                End Using
            End Sub)
    End Sub

    <StaFact>
    Public Sub RenderHasMoreThanOneColour()
        Sta.Run(
            Sub()
                Using SceneLanguage.Apply("ru")
                    Dim host = New CustomPartsHost(FixtureHost.ForViewer(), helpExists:=True)
                    Dim spec = FixtureWindows.Clean(New FixtureWindows.Store())
                    KitApp.EnsureForTest(host, New KitCatalog("fixture", {spec}, Array.Empty(Of DialogScene)()))
                    Dim scene As New ProbeScene With {.Language = "ru", .ScalePercent = 100, .Theme = "light", .SetId = "viewer-only"}
                    Dim sh As New SceneHost(host, scene, SceneSets.Parts("viewer-only"))
                    Using stage = ProbeStage.ForPage(spec, FixtureWindows.PageId, scene, sh, ProbeOptions.Default)
                        Dim bmp = PageRenderer.Render(stage)
                        Assert.True(RenderCheck.DistinctColours(bmp, 2) >= 2,
                                    "Expected at least 2 distinct colours in rendered fixture page.")
                    End Using
                End Using
            End Sub)
    End Sub

    <StaFact>
    Public Sub EmptyRootIsRefusedAndNoFileIsWritten()
        Sta.Run(
            Sub()
                Using SceneLanguage.Apply("ru")
                    Dim host = FixtureHost.ForViewer()
                    Dim emptyPage As New PageNode("empty_only", "", "media.play") With {
                        .Content = Function() New CustomPage With {.Create = Function(s) New Grid()}
                    }
                    Dim spec As New WindowSpec("empty-win", Function() "", Function() NavTree.Single(emptyPage)) With {
                        .Kind = WindowKind.Canvas
                    }
                    KitApp.EnsureForTest(host, New KitCatalog("fixture", {spec}, Array.Empty(Of DialogScene)()))
                    Dim scene As New ProbeScene With {.Language = "ru", .ScalePercent = 100, .Theme = "light", .SetId = "viewer-only"}
                    Dim png As String = Path.Combine(Path.GetTempPath(), "fms-tests", "render-blank-" & Guid.NewGuid().ToString("N") & ".png")
                    Try
                        Assert.Throws(Of BlankRenderException)(Sub() PageRenderer.SavePng(spec, "empty_only", scene, host, png))
                        Assert.False(File.Exists(png))
                    Finally
                        Try
                            If File.Exists(png) Then File.Delete(png)
                        Catch
                        End Try
                    End Try
                End Using
            End Sub)
    End Sub

    <StaFact>
    Public Sub DarkDiffersFromLight()
        Sta.Run(
            Sub()
                Using SceneLanguage.Apply("ru")
                    Dim host = New CustomPartsHost(FixtureHost.ForViewer(), helpExists:=True)
                    Dim spec = FixtureWindows.Clean(New FixtureWindows.Store())
                    KitApp.EnsureForTest(host, New KitCatalog("fixture", {spec}, Array.Empty(Of DialogScene)()))

                    Dim lightScene As New ProbeScene With {.Language = "ru", .ScalePercent = 100, .Theme = "light", .SetId = "viewer-only"}
                    Dim darkScene As New ProbeScene With {.Language = "ru", .ScalePercent = 100, .Theme = "dark", .SetId = "viewer-only"}

                    Dim lightPx(3) As Byte
                    Using stage = ProbeStage.ForPage(spec, FixtureWindows.PageId, lightScene, New SceneHost(host, lightScene, SceneSets.Parts("viewer-only")), ProbeOptions.Default)
                        Dim bmp = PageRenderer.Render(stage)
                        bmp.CopyPixels(New System.Windows.Int32Rect(0, 0, 1, 1), lightPx, 4, 0)
                    End Using

                    Dim darkPx(3) As Byte
                    Using stage = ProbeStage.ForPage(spec, FixtureWindows.PageId, darkScene, New SceneHost(host, darkScene, SceneSets.Parts("viewer-only")), ProbeOptions.Default)
                        Dim bmp = PageRenderer.Render(stage)
                        bmp.CopyPixels(New System.Windows.Int32Rect(0, 0, 1, 1), darkPx, 4, 0)
                    End Using

                    Assert.False(lightPx(0) = darkPx(0) AndAlso lightPx(1) = darkPx(1) AndAlso lightPx(2) = darkPx(2),
                                 "Expected dark and light renders to have different corner background colours.")
                End Using
            End Sub)
    End Sub

    <Fact>
    Public Sub NameHasEightFields()
        Dim scene As New ProbeScene With {
            .Language = "ru",
            .ScalePercent = 175,
            .Theme = "dark",
            .SetId = "sharing",
            .State = "default",
            .Profile = KitProfile.Compact
        }
        Dim name As String = CaptureName.FileName("settings", "video", scene)
        Assert.Equal("settings__video__default__sharing__ru__dark__175__compact.png", name)
        Dim parts = Path.GetFileNameWithoutExtension(name).Split(New String() {"__"}, StringSplitOptions.None)
        Assert.Equal(8, parts.Length)
    End Sub

    <Fact>
    Public Sub NameRoundTrips()
        Dim scene As New ProbeScene With {
            .Language = "ar",
            .ScalePercent = 100,
            .Theme = "contrast",
            .SetId = "viewer-only",
            .State = "view:queue",
            .Profile = KitProfile.Ordinary
        }
        Dim name As String = CaptureName.FileName("files", "main", scene)
        Dim fields As String() = Nothing
        Assert.True(CaptureName.TryParse(name, fields))
        Assert.Equal(8, fields.Length)
        Assert.Equal("files", fields(0))
        Assert.Equal("main", fields(1))
        Assert.Equal("view-queue", fields(2))
        Assert.Equal("viewer-only", fields(3))
        Assert.Equal("ar", fields(4))
        Assert.Equal("contrast", fields(5))
        Assert.Equal("100", fields(6))
        Assert.Equal("ordinary", fields(7))
    End Sub

    <Fact>
    Public Sub SizeAndFactorSuffixes()
        Dim scene As New ProbeScene With {
            .Language = "ru",
            .ScalePercent = 150,
            .Theme = "light",
            .SetId = "sharing",
            .State = "default",
            .Size = "minimum",
            .InterfacePercent = 150,
            .TextPercent = 125,
            .Profile = KitProfile.Compact
        }
        Dim name As String = CaptureName.FileName("settings", "general", scene)
        Assert.Equal("settings__general__default-min-u150-t125__sharing__ru__light__150__compact.png", name)

        Dim customSize As New ProbeScene With {
            .Language = "ru",
            .ScalePercent = 100,
            .Theme = "light",
            .SetId = "sharing",
            .State = "expanded",
            .Size = "800x600",
            .Profile = KitProfile.Compact
        }
        Assert.Equal("settings__general__expanded-800x600__sharing__ru__light__100__compact.png",
                     CaptureName.FileName("settings", "general", customSize))
    End Sub

    <StaFact>
    Public Sub RenderPageReturnsImageElementBoundsAndVocabularyGlyphs()
        Sta.Run(
            Sub()
                Using SceneLanguage.Apply("ru")
                    Dim host = New CustomPartsHost(FixtureHost.ForViewer(), helpExists:=True)
                    Dim spec = FixtureWindows.Clean(New FixtureWindows.Store())
                    KitApp.EnsureForTest(host, New KitCatalog("fixture", {spec}, Array.Empty(Of DialogScene)()))

                    Dim scene As New ProbeScene With {.Language = "ru", .ScalePercent = 100, .Theme = "light", .SetId = "viewer-only"}
                    Dim rendered = PageRenderer.RenderPage(spec, FixtureWindows.PageId, scene, host)

                    Assert.NotNull(rendered.Image)
                    Assert.True(rendered.Image.IsFrozen)
                    Assert.True(rendered.PixelWidth > 0)
                    Assert.True(rendered.PixelHeight > 0)
                    Assert.Equal(rendered.PixelWidth, rendered.Image.PixelWidth)
                    Assert.Equal(rendered.PixelHeight, rendered.Image.PixelHeight)
                    Assert.True(rendered.ClientSize.Width > 0.0)
                    Assert.True(rendered.ClientSize.Height > 0.0)
                    Assert.Equal(1.0, rendered.DpiScale)
                    Assert.NotEmpty(rendered.Elements)
                    Assert.Equal(rendered.Elements.Count, rendered.ElementBounds.Count)

                    Dim helpEl = rendered.Find("help")
                    Assert.NotNull(helpEl)
                    Assert.True(helpEl.Bounds.Width > 0.0 AndAlso helpEl.Bounds.Height > 0.0)
                    Assert.Contains("app.help", helpEl.GlyphIds)
                    Assert.Contains("app.help", rendered.GlyphIds)
                    Assert.Equal(helpEl.Bounds, rendered.ElementBounds("help"))

                    Dim png As String = Path.Combine(Path.GetTempPath(), "fms-tests", "render-page-" & Guid.NewGuid().ToString("N") & ".png")
                    Try
                        rendered.SavePng(png)
                        Assert.True(File.Exists(png))
                        Using fs As New FileStream(png, FileMode.Open, FileAccess.Read, FileShare.Read)
                            Dim dec As New PngBitmapDecoder(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad)
                            Assert.Equal(rendered.PixelWidth, dec.Frames(0).PixelWidth)
                            Assert.Equal(rendered.PixelHeight, dec.Frames(0).PixelHeight)
                        End Using
                    Finally
                        If File.Exists(png) Then File.Delete(png)
                    End Try
                End Using
            End Sub)
    End Sub

    <StaFact>
    Public Sub RenderPageExcludesPrivateAndClippedElementsAndHandlesRtl()
        Sta.Run(
            Sub()
                Dim host = New CustomPartsHost(FixtureHost.ForViewer(), helpExists:=True)
                Dim page As New PageNode("probe-vis", "Visibility", "app.help") With {
                    .Purpose = "Visibility",
                    .Content = Function() New CustomPage With {
                        .Create = Function(session)
                                      Dim root As New StackPanel()
                                      Dim visBtn As New Button() With {.Height = 32.0, .HorizontalAlignment = HorizontalAlignment.Left}
                                      AutomationProperties.SetAutomationId(visBtn, "vis-btn")
                                      visBtn.Content = New KitGlyph() With {.GlyphId = "action.run", .Side = 16.0}
                                      root.Children.Add(visBtn)

                                      Dim privMark As New KitGlyph() With {.GlyphId = "exchange-mark", .Side = 16.0}
                                      AutomationProperties.SetAutomationId(privMark, "priv-mark")
                                      root.Children.Add(privMark)

                                      Dim missingMark As New KitGlyph() With {.GlyphId = "action.no-such-glyph", .Side = 16.0}
                                      AutomationProperties.SetAutomationId(missingMark, "missing-mark")
                                      root.Children.Add(missingMark)

                                      Dim scroller As New ScrollViewer() With {.Height = 40.0}
                                      Dim stack As New StackPanel()
                                      Dim topItem As New Border() With {.Height = 40.0, .Child = New TextBlock() With {.Text = "Top"}}
                                      AutomationProperties.SetAutomationId(topItem, "top-item")
                                      stack.Children.Add(topItem)

                                      Dim offItem As New Border() With {.Height = 40.0}
                                      AutomationProperties.SetAutomationId(offItem, "off-item")
                                      offItem.Child = New KitGlyph() With {.GlyphId = "action.upload", .Side = 16.0}
                                      stack.Children.Add(offItem)

                                      scroller.Content = stack
                                      root.Children.Add(scroller)
                                      Return root
                                  End Function
                    }
                }
                Dim spec As New WindowSpec("probe-vis-win", Function() "Visibility", Function() NavTree.Single(page)) With {
                    .Kind = WindowKind.SinglePage,
                    .Searchable = False
                }
                KitApp.EnsureForTest(host, New KitCatalog("fixture", {spec}, Array.Empty(Of DialogScene)()))

                Using SceneLanguage.Apply("ru")
                    Dim ltrScene As New ProbeScene With {.Language = "ru", .ScalePercent = 100, .Theme = "light", .SetId = "viewer-only"}
                    Dim ltr = PageRenderer.RenderPage(spec, "probe-vis", ltrScene, host)
                    Dim visEl = ltr.Find("vis-btn")
                    Assert.NotNull(visEl)
                    Assert.Contains("action.run", visEl.GlyphIds)
                    Assert.Contains("action.run", ltr.GlyphIds)
                    Assert.DoesNotContain("exchange-mark", ltr.GlyphIds)
                    Assert.DoesNotContain("action.no-such-glyph", ltr.GlyphIds)
                    Assert.Null(ltr.Find("off-item"))
                    Assert.False(ltr.ElementBounds.ContainsKey("off-item"))
                    Assert.DoesNotContain("action.upload", ltr.GlyphIds)
                    Assert.True(ltr.Find("help").Bounds.Left > ltr.ClientSize.Width / 2.0)
                End Using

                Using SceneLanguage.Apply("ar")
                    Dim rtlScene As New ProbeScene With {.Language = "ar", .ScalePercent = 100, .Theme = "light", .SetId = "viewer-only"}
                    Dim rtl = PageRenderer.RenderPage(spec, "probe-vis", rtlScene, host)
                    Assert.True(rtl.Find("help").Bounds.Left < rtl.ClientSize.Width / 2.0)
                End Using
            End Sub)
    End Sub

    <StaFact>
    Public Sub RenderPageRendersTemplateBindingsAndAcceptsExternalHostParts()
        Sta.Run(
            Sub()
                Using SceneLanguage.Apply("ru")
                    Dim baseHost = FixtureHost.ForViewer()
                    Dim extHost As New CustomPartsHost(baseHost, "custom-app")
                    Dim page As New PageNode("tpl-page", "Template", "action.run") With {
                        .Purpose = "Template",
                        .Content = Function() New CustomPage With {
                            .Create = Function(session)
                                          Dim ctl As New ContentControl() With {
                                              .Tag = "action.run",
                                              .Content = "Run template",
                                              .Width = 140.0,
                                              .Height = 36.0,
                                              .HorizontalAlignment = HorizontalAlignment.Left
                                          }
                                          AutomationProperties.SetAutomationId(ctl, "tpl-target")

                                          Dim tpl As New ControlTemplate(GetType(ContentControl))
                                          Dim panelFactory As New FrameworkElementFactory(GetType(StackPanel))
                                          panelFactory.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal)

                                          Dim glyphFactory As New FrameworkElementFactory(GetType(KitGlyph))
                                          glyphFactory.SetBinding(KitGlyph.GlyphIdProperty, New Binding("Tag") With {
                                              .RelativeSource = New RelativeSource(RelativeSourceMode.FindAncestor, GetType(ContentControl), 1)
                                          })
                                          glyphFactory.SetValue(KitGlyph.SideProperty, 16.0)
                                          glyphFactory.SetResourceReference(KitGlyph.InkProperty, "Theme.TextPrimary")
                                          panelFactory.AppendChild(glyphFactory)

                                          Dim textFactory As New FrameworkElementFactory(GetType(TextBlock))
                                          textFactory.SetBinding(TextBlock.TextProperty, New Binding("Content") With {
                                              .RelativeSource = New RelativeSource(RelativeSourceMode.TemplatedParent)
                                          })
                                          panelFactory.AppendChild(textFactory)

                                          tpl.VisualTree = panelFactory
                                          ctl.Template = tpl
                                          Dim sp As New StackPanel()
                                          sp.Children.Add(ctl)
                                          Return sp
                                      End Function
                        }
                    }
                    Dim spec As New WindowSpec("custom-win", Function() "Custom", Function() NavTree.Single(page)) With {
                        .Kind = WindowKind.SinglePage,
                        .Searchable = False
                    }
                    KitApp.EnsureForTest(extHost, New KitCatalog("custom", {spec}, Array.Empty(Of DialogScene)()))

                    Dim scene As New ProbeScene With {.Language = "ru", .ScalePercent = 150, .Theme = "light", .SetId = "custom-app"}
                    Dim rendered = PageRenderer.RenderPage(spec, "tpl-page", scene, extHost)

                    Dim target = rendered.Find("tpl-target")
                    Assert.NotNull(target)
                    Assert.Contains("action.run", target.GlyphIds)
                    Assert.Contains("action.run", rendered.GlyphIds)

                    Dim pxX As Integer = Math.Max(0, CInt(Math.Floor(target.Bounds.Left * rendered.DpiScale)))
                    Dim pxY As Integer = Math.Max(0, CInt(Math.Floor(target.Bounds.Top * rendered.DpiScale)))
                    Dim pxW As Integer = Math.Max(1, Math.Min(rendered.PixelWidth - pxX, CInt(Math.Ceiling(target.Bounds.Width * rendered.DpiScale))))
                    Dim pxH As Integer = Math.Max(1, Math.Min(rendered.PixelHeight - pxY, CInt(Math.Ceiling(target.Bounds.Height * rendered.DpiScale))))
                    Dim pxRect As New Int32Rect(pxX, pxY, pxW, pxH)
                    Dim crop As New CroppedBitmap(rendered.Image, pxRect)
                    Assert.True(RenderCheck.DistinctColours(crop, 2) >= 2,
                                "Expected template-bound glyph and text to paint inside target bounds.")
                End Using
            End Sub)
    End Sub

    <StaFact>
    Public Sub RenderDialogReturnsImageBoundsAndGlyphs()
        Sta.Run(
            Sub()
                Using SceneLanguage.Apply("ru")
                    Dim host = FixtureHost.ForViewer()
                    KitApp.EnsureForTest(host, New KitCatalog("fixture", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                    Dim dlg As New QuestionDialog("q-probe", "Probe title", "Probe body") With {
                        .HeaderMark = "app.help",
                        .Answers = {New DialogAnswer("ans-ok", "OK", AnswerRole.Affirmative) With {.Glyph = "action.confirm", .IsDefault = True}}
                    }
                    Dim scene As New ProbeScene With {.Language = "ru", .ScalePercent = 100, .Theme = "light", .SetId = "viewer-only"}
                    Dim rendered = PageRenderer.RenderDialog(dlg, scene, host)

                    Assert.NotNull(rendered.Image)
                    Assert.True(rendered.Image.IsFrozen)
                    Dim ans = rendered.Find("ans-ok")
                    Assert.NotNull(ans)
                    Assert.True(ans.Bounds.Width > 0.0 AndAlso ans.Bounds.Height > 0.0)
                    Assert.Contains("action.confirm", ans.GlyphIds)
                    Assert.Contains("app.help", rendered.GlyphIds)
                    Assert.Contains("action.confirm", rendered.GlyphIds)
                End Using
            End Sub)
    End Sub

    <Fact>
    Public Sub IsVocabularyIdAcceptsVocabularyAndRejectsPrivateMarks()
        Assert.True(GlyphCatalog.IsVocabularyId("app.help"))
        Assert.True(GlyphCatalog.IsVocabularyId("view.always-on-top--off"))
        Assert.False(GlyphCatalog.IsVocabularyId("exchange-mark"))
        Assert.False(GlyphCatalog.IsVocabularyId(""))
        Assert.False(GlyphCatalog.IsVocabularyId(Nothing))
        Assert.False(GlyphCatalog.IsVocabularyId("a.b.c"))
        Assert.False(GlyphCatalog.IsVocabularyId("App.Help"))
        Assert.False(GlyphCatalog.IsVocabularyId(".help"))
        Assert.False(GlyphCatalog.IsVocabularyId("app."))
    End Sub

    Private NotInheritable Class CustomPartsHost
        Implements IKitHost

        Private ReadOnly _inner As IKitHost
        Private ReadOnly _parts As IInstalledParts
        Private ReadOnly _helpExists As Boolean?

        Public Sub New(inner As IKitHost, Optional setId As String = Nothing, Optional helpExists As Boolean? = Nothing)
            _inner = inner
            _parts = If(String.IsNullOrEmpty(setId), inner.Parts, DirectCast(New CustomParts(setId), IInstalledParts))
            _helpExists = helpExists
        End Sub

        Public ReadOnly Property Strings As IKitStrings Implements IKitHost.Strings
            Get
                Return _inner.Strings
            End Get
        End Property
        Public ReadOnly Property LanguageCode As String Implements IKitHost.LanguageCode
            Get
                Return _inner.LanguageCode
            End Get
        End Property
        Public ReadOnly Property UiCulture As CultureInfo Implements IKitHost.UiCulture
            Get
                Return _inner.UiCulture
            End Get
        End Property
        Public ReadOnly Property IsRightToLeft As Boolean Implements IKitHost.IsRightToLeft
            Get
                Return _inner.IsRightToLeft
            End Get
        End Property
        Public ReadOnly Property FontFamilyName As String Implements IKitHost.FontFamilyName
            Get
                Return _inner.FontFamilyName
            End Get
        End Property
        Public Event LanguageChanged As EventHandler Implements IKitHost.LanguageChanged
        Public Function Palette() As KitPalette Implements IKitHost.Palette
            Return _inner.Palette()
        End Function
        Public ReadOnly Property IsHighContrast As Boolean Implements IKitHost.IsHighContrast
            Get
                Return _inner.IsHighContrast
            End Get
        End Property
        Public Event ThemeChanged As EventHandler Implements IKitHost.ThemeChanged
        Public Function Metrics() As KitMetrics Implements IKitHost.Metrics
            Return _inner.Metrics()
        End Function
        Public ReadOnly Property Profile As KitProfile Implements IKitHost.Profile
            Get
                Return _inner.Profile
            End Get
        End Property
        Public Event ScaleChanged As EventHandler Implements IKitHost.ScaleChanged
        Public ReadOnly Property Parts As IInstalledParts Implements IKitHost.Parts
            Get
                Return _parts
            End Get
        End Property
        Public Event PartsChanged As EventHandler Implements IKitHost.PartsChanged
        Public Function OpenAsset(logicalName As String) As Stream Implements IKitHost.OpenAsset
            Return _inner.OpenAsset(logicalName)
        End Function
        Public Function HelpExists(surfaceId As String, anchor As String) As Boolean Implements IKitHost.HelpExists
            If _helpExists.HasValue Then Return _helpExists.Value
            Return _inner.HelpExists(surfaceId, anchor)
        End Function
        Public Sub OpenHelp(surfaceId As String, anchor As String) Implements IKitHost.OpenHelp
            _inner.OpenHelp(surfaceId, anchor)
        End Sub
        Public Function LoadNavState(contextKey As String) As NavState Implements IKitHost.LoadNavState
            Return _inner.LoadNavState(contextKey)
        End Function
        Public Sub SaveNavState(contextKey As String, state As NavState) Implements IKitHost.SaveNavState
            _inner.SaveNavState(contextKey, state)
        End Sub
        Public Function LoadListState(contextKey As String, listId As String) As ListState Implements IKitHost.LoadListState
            Return _inner.LoadListState(contextKey, listId)
        End Function
        Public Sub SaveListState(contextKey As String, listId As String, state As ListState) Implements IKitHost.SaveListState
            _inner.SaveListState(contextKey, listId, state)
        End Sub
        Public Function LoadPlacement(placementKey As String) As KitPlacement Implements IKitHost.LoadPlacement
            Return _inner.LoadPlacement(placementKey)
        End Function
        Public Sub SavePlacement(placementKey As String, placement As KitPlacement) Implements IKitHost.SavePlacement
            _inner.SavePlacement(placementKey, placement)
        End Sub
        Public Function SearchMatches(query As String, caption As String, hint As String, options As IEnumerable(Of String)) As Boolean Implements IKitHost.SearchMatches
            Return _inner.SearchMatches(query, caption, hint, options)
        End Function
        Public Function TimingBegin() As Long Implements IKitHost.TimingBegin
            Return _inner.TimingBegin()
        End Function
        Public Sub TimingComplete(name As String, kind As KitTimingKind, startTicks As Long) Implements IKitHost.TimingComplete
            _inner.TimingComplete(name, kind, startTicks)
        End Sub
        Public Sub ApplyTitleBar(hwnd As IntPtr) Implements IKitHost.ApplyTitleBar
            _inner.ApplyTitleBar(hwnd)
        End Sub
        Public Sub EnableModelessKeyboard(window As Window) Implements IKitHost.EnableModelessKeyboard
            _inner.EnableModelessKeyboard(window)
        End Sub
        Public Sub PrepareDialog(dialogHwnd As IntPtr, ownerHwnd As IntPtr) Implements IKitHost.PrepareDialog
            _inner.PrepareDialog(dialogHwnd, ownerHwnd)
        End Sub
        Public Function IdentityInk(name As String) As Color? Implements IKitHost.IdentityInk
            Return _inner.IdentityInk(name)
        End Function

        Private NotInheritable Class CustomParts
            Implements IInstalledParts
            Public Sub New(setId As String)
                Me.SetId = setId
            End Sub
            Public ReadOnly Property SetId As String Implements IInstalledParts.SetId
            Public Function Has(partId As String) As Boolean Implements IInstalledParts.Has
                Return True
            End Function
        End Class
    End Class

End Class
