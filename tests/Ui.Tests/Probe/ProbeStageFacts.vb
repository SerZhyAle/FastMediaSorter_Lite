Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports Fms.UiKit.Host
Imports Fms.UiKit.Model
Imports Fms.UiKit.Probe
Imports Fms.UiKit.Rows
Imports Fms.UiKit.Shell
Imports Xunit

<Collection("UiSerial")>
<Trait("Kind", "UiKit")>
Public NotInheritable Class ProbeStageFacts

    <StaFact>
    Public Sub CleanWindowLaysOutAtFourScales()
        Sta.Run(
            Sub()
                Using SceneLanguage.Apply("ru")
                    Dim host = FixtureHost.ForViewer()
                    Dim spec = FixtureWindows.Clean(New FixtureWindows.Store())
                    KitApp.EnsureForTest(host, New KitCatalog("fixture", {spec}, Array.Empty(Of DialogScene)()))
                    For Each scale As Integer In {100, 150, 175, 200}
                        Dim scene As New ProbeScene With {.Language = "ru", .ScalePercent = scale, .SetId = "viewer-only"}
                        Dim sh As New SceneHost(host, scene, SceneSets.Parts("viewer-only"))
                        Using stage = ProbeStage.ForPage(spec, FixtureWindows.PageId, scene, sh, ProbeOptions.Default)
                            Assert.True(stage.StateApplied)
                            Dim expectedW As Integer = CInt(Math.Round(stage.WidthUnits * (scale / 100.0), MidpointRounding.AwayFromZero))
                            Dim expectedH As Integer = CInt(Math.Round(stage.HeightUnits * (scale / 100.0), MidpointRounding.AwayFromZero))
                            Assert.Equal(expectedW, stage.PixelWidth)
                            Assert.Equal(expectedH, stage.PixelHeight)
                        End Using
                    Next
                End Using
            End Sub)
    End Sub

    <StaFact>
    Public Sub MetricsFollowTheScene()
        Sta.Run(
            Sub()
                Using SceneLanguage.Apply("ru")
                    Dim host = FixtureHost.ForViewer()
                    Dim spec = FixtureWindows.Clean(New FixtureWindows.Store())
                    KitApp.EnsureForTest(host, New KitCatalog("fixture", {spec}, Array.Empty(Of DialogScene)()))

                    For Each pair In {
                        Tuple.Create(KitProfile.Compact, 100),
                        Tuple.Create(KitProfile.Compact, 150),
                        Tuple.Create(KitProfile.Ordinary, 100)
                    }
                        Dim scene As New ProbeScene With {
                            .Language = "ru",
                            .ScalePercent = 100,
                            .InterfacePercent = pair.Item2,
                            .Profile = pair.Item1,
                            .SetId = "viewer-only"
                        }
                        Dim sh As New SceneHost(host, scene, SceneSets.Parts("viewer-only"))
                        Using stage = ProbeStage.ForPage(spec, FixtureWindows.PageId, scene, sh, ProbeOptions.Default)
                            Dim walk = ProbeWalk.Over(stage)
                            Dim autoplay = walk.Find("probe_autoplay")
                            Dim delay = walk.Find("probe_delay")
                            Assert.NotNull(autoplay)
                            Assert.NotNull(delay)
                            Dim expectedMetrics = KitMetrics.ForProfile(pair.Item1, pair.Item2 / 100.0)
                            Dim expectedDelayRow As Double = Math.Max(expectedMetrics.EditorRowHeight,
                                                                      expectedMetrics.ControlHeight + 2.0 * expectedMetrics.Hair2)
                            Assert.True(Math.Abs(autoplay.Element.ActualHeight - expectedMetrics.RowHeight) <= 1.0,
                                        $"Expected RowHeight {expectedMetrics.RowHeight}, got {autoplay.Element.ActualHeight}")
                            Assert.True(Math.Abs(delay.Element.ActualHeight - expectedDelayRow) <= 1.0,
                                        $"Expected EditorRowHeight {expectedDelayRow}, got {delay.Element.ActualHeight}")
                        End Using
                    Next
                End Using
            End Sub)
    End Sub

    <StaFact>
    Public Sub RightToLeftMirrors()
        Sta.Run(
            Sub()
                Using SceneLanguage.Apply("ar")
                    Dim host = FixtureHost.ForViewer()
                    Dim spec = FixtureWindows.Clean(New FixtureWindows.Store())
                    KitApp.EnsureForTest(host, New KitCatalog("fixture", {spec}, Array.Empty(Of DialogScene)()))
                    Dim scene As New ProbeScene With {.Language = "ar", .ScalePercent = 100, .SetId = "viewer-only"}
                    Dim sh As New SceneHost(host, scene, SceneSets.Parts("viewer-only"))
                    Using stage = ProbeStage.ForPage(spec, FixtureWindows.PageId, scene, sh, ProbeOptions.Default)
                        Assert.Equal(System.Windows.FlowDirection.RightToLeft, stage.Root.FlowDirection)
                        Dim walk = ProbeWalk.Over(stage)
                        Dim delayRow = walk.Find("probe_delay")
                        Assert.NotNull(delayRow)
                        Dim caption = walk.Elements.FirstOrDefault(Function(e) TypeOf e.Element Is System.Windows.Controls.TextBlock AndAlso
                                                                                 Object.ReferenceEquals(e.Parent?.Parent?.Element, delayRow.Element) OrElse
                                                                                 (TypeOf e.Element Is System.Windows.Controls.TextBlock AndAlso
                                                                                  e.Id.StartsWith("probe_delay/", StringComparison.Ordinal)))
                        Dim editor = walk.Elements.FirstOrDefault(Function(e) TypeOf e.Element Is NumberBox AndAlso
                                                                                e.Bounds.Top >= delayRow.Bounds.Top - 1 AndAlso
                                                                                e.Bounds.Bottom <= delayRow.Bounds.Bottom + 1)
                        Assert.NotNull(caption)
                        Assert.NotNull(editor)
                        Assert.True(caption.Bounds.Left > editor.Bounds.Left,
                                    $"Expected RTL caption left ({caption.Bounds.Left}) > editor left ({editor.Bounds.Left})")
                    End Using
                End Using
            End Sub)
    End Sub

    <StaFact>
    Public Sub ExpandedOpensEveryGroup()
        Sta.Run(
            Sub()
                Using SceneLanguage.Apply("ru")
                    Dim host = FixtureHost.ForViewer()
                    Dim store As New FixtureWindows.Store()
                    Dim page As New PageNode("p", "P", "media.play") With {
                        .Purpose = "P",
                        .Content = Function() New SettingsPage With {
                            .Groups = {
                                New SettingGroup("g1", "G1") With {
                                    .InitiallyOpen = False,
                                    .Rows = {New BoolSetting("r1", "R1") With {.Read = Function() True, .Write = Sub(v) Return}}
                                },
                                New SettingGroup("g2", "G2") With {
                                    .InitiallyOpen = False,
                                    .Rows = {New BoolSetting("r2", "R2") With {.Read = Function() False, .Write = Sub(v) Return}}
                                }
                            }
                        }
                    }
                    Dim spec As New WindowSpec("test-exp", Function() "Test", Function() NavTree.Single(page)) With {.Kind = WindowKind.SinglePage}
                    KitApp.EnsureForTest(host, New KitCatalog("fixture", {spec}, Array.Empty(Of DialogScene)()))
                    Dim scene As New ProbeScene With {.Language = "ru", .SetId = "viewer-only", .State = "expanded"}
                    Dim sh As New SceneHost(host, scene, SceneSets.Parts("viewer-only"))
                    Using stage = ProbeStage.ForPage(spec, "p", scene, sh, ProbeOptions.Default)
                        Assert.True(stage.StateApplied)
                        Dim blocks = ProbeStage.FindAllVisuals(Of GroupBlock)(stage.PageBody)
                        Assert.Equal(2, blocks.Count)
                        Assert.All(blocks, Sub(b) Assert.True(b.Model.IsOpen))
                    End Using
                End Using
            End Sub)
    End Sub

    <StaFact>
    Public Sub UnknownStateIsNotApplicable()
        Sta.Run(
            Sub()
                Using SceneLanguage.Apply("ru")
                    Dim host = FixtureHost.ForViewer()
                    Dim spec = FixtureWindows.Clean(New FixtureWindows.Store())
                    KitApp.EnsureForTest(host, New KitCatalog("fixture", {spec}, Array.Empty(Of DialogScene)()))
                    Dim scene As New ProbeScene With {.Language = "ru", .SetId = "viewer-only", .State = "no-such-state"}
                    Dim applicable As Boolean = True
                    Dim faults = LayoutProbe.Check(spec, FixtureWindows.PageId, scene, host, ProbeOptions.Default, applicable)
                    Assert.False(applicable)
                    Assert.Empty(faults)
                End Using
            End Sub)
    End Sub

    <StaFact>
    Public Sub NothingIsSaved()
        Sta.Run(
            Sub()
                Using SceneLanguage.Apply("ru")
                    Dim host = FixtureHost.ForViewer()
                    Dim spec = FixtureWindows.Clean(New FixtureWindows.Store())
                    KitApp.EnsureForTest(host, New KitCatalog("fixture", {spec}, Array.Empty(Of DialogScene)()))
                    Dim scene As New ProbeScene With {.Language = "ru", .SetId = "viewer-only"}
                    Dim sh As New SceneHost(host, scene, SceneSets.Parts("viewer-only"))
                    Using stage = ProbeStage.ForPage(spec, FixtureWindows.PageId, scene, sh, ProbeOptions.Default)
                        Assert.True(stage.StateApplied)
                    End Using
                    Assert.Empty(host.Saved)
                End Using
            End Sub)
    End Sub

End Class
