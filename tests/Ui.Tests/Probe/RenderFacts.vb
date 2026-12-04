Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports System.Windows.Controls
Imports System.Windows.Media.Imaging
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
                    Dim host = FixtureHost.ForViewer()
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
                    Dim host = FixtureHost.ForViewer()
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
                    Dim host = FixtureHost.ForViewer()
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

End Class
