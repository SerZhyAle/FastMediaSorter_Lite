Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports System.Threading.Tasks
Imports System.Windows.Controls
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Probe
Imports Sza.UiKit.Rows
Imports Sza.UiKit.Shell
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
    Public Sub RegisterDialogFitsItsStageBeforeAndAfterOtherScenes()
        Sta.Run(
            Sub()
                Using SceneLanguage.Apply("de")
                    Dim host = Catalogs.Host(Catalogs.Manager)
                    KitApp.EnsureForTest(host, Catalogs.Build(Catalogs.Manager, "default", "sharing"))

                    Dim firstHeight = ProbeSignInScene(host, "register", 175)
                    ProbeSignInScene(host, "default", 100)
                    ProbeSignInScene(host, "untrusted", 200)
                    Assert.Equal(firstHeight, ProbeSignInScene(host, "register", 175))
                End Using
            End Sub)
    End Sub

    Private Shared Function ProbeSignInScene(host As IKitHost, state As String, scale As Integer) As Double
        Dim scene As New ProbeScene With {
            .Language = "de", .State = state, .ScalePercent = scale, .SetId = "sharing"
        }
        Dim catalog = Catalogs.Build(Catalogs.Manager, state, scene.SetId)
        Dim dialog = catalog.Dialogs.Single(Function(d) d.WindowId = "share-main" AndAlso d.Id = "dlg-signin")
        Dim options As New ProbeOptions With {.DataState = True}
        Using stage = ProbeStage.ForDialog(dialog.Build.Invoke(state), scene, LayoutProbe.WrapHost(host, scene), options)
            Assert.True(stage.StateApplied)
            If state = "register" Then
                Dim scroll = DirectCast(stage.Body, Grid).Children.OfType(Of ScrollViewer)().Single()
                Assert.True(scroll.ExtentHeight > 0.0)
                Assert.True(scroll.ExtentHeight <= scroll.ViewportHeight + options.Tolerance,
                            $"Body extent {scroll.ExtentHeight} exceeds viewport {scroll.ViewportHeight}")
                Dim walk = ProbeWalk.Over(stage)
                Dim lastRow = walk.Find("si-autostart")
                Dim command = walk.Find("cmd:si-check")
                Assert.NotNull(lastRow)
                Assert.NotNull(command)
                Assert.True(lastRow.Bounds.Bottom <= command.Bounds.Top + options.Tolerance)
                Assert.DoesNotContain(LayoutProbe.Judge(stage, "dialog", dialog.Id, options),
                                      Function(fault) fault.Code = FaultCode.F12)
            End If
            Return stage.HeightUnits
        End Using
    End Function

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

    <StaTheory>
    <InlineData(True)>
    <InlineData(False)>
    Public Sub ScriptedAnswerDrawsRefusalInProbeAndCapture(isEditor As Boolean)
        Sta.Run(
            Sub()
                Using SceneLanguage.Apply("ru")
                    Dim host = ListTestHost.EnsureHost()
                    Const refusal As String = "Scripted refusal."
                    Dim calls As Integer = 0
                    Dim draft As DraftValues = Nothing
                    Dim dialogue As New DialogScene("scripted", "test",
                        Function(state) New SecretDialog("scripted", "Test", "Subject",
                            Function(value, token)
                                calls += 1
                                Return Task.FromResult(refusal)
                            End Function))
                    dialogue.BuildAfterAnswer =
                        Function(state) As DialogSpec
                            If state <> "refused" Then Return Nothing
                            If isEditor Then
                                draft = New DraftValues()
                                Dim group As New SettingGroup("fields", "Fields") With {
                                    .Rows = {New SecretSetting("password", "Password"), New SecretSetting("repeat", "Repeat")}
                                }
                                Return New EditorDialog("scripted", "Test", {group},
                                    Async Function(values, token)
                                        Await Task.Yield()
                                        Using password = values.TakeSecret("password")
                                            Assert.NotNull(password)
                                            Assert.True(password.Length > 0)
                                        End Using
                                        calls += 1
                                        Return DraftResult.Refused(refusal, "password")
                                    End Function) With {.Draft = draft}
                            End If
                            Return New SecretDialog("scripted", "Test", "Subject",
                                Async Function(value, token)
                                    Await Task.Yield()
                                    Assert.NotEmpty(value)
                                    calls += 1
                                    Return refusal
                                End Function) With {.Confirm = True}
                        End Function

                    Dim scene As New ProbeScene With {.Language = "ru", .SetId = "viewer-only"}
                    Dim options = ProbeOptions.Default
                    For Each state In {"default", "unknown", "refused"}
                        scene.State = state
                        Dim spec = options.BuildDialog(dialogue, state)
                        Using stage = ProbeStage.ForDialog(spec, scene, LayoutProbe.WrapHost(host, scene), options)
                            Assert.Equal(state <> "unknown", stage.StateApplied)
                            Assert.Equal(If(state = "refused", 1, 0), calls)
                            If state = "refused" Then
                                Assert.Contains(ProbeStage.FindAllVisuals(Of TextBlock)(stage.Body),
                                                Function(text) text.Text.Contains(refusal, StringComparison.Ordinal))
                            End If
                        End Using
                    Next
                    If isEditor Then Assert.Null(draft.TakeSecret("repeat"))

                    Dim applicable As Boolean = False
                    LayoutProbe.CheckDialog(options.BuildDialog(dialogue, scene.State), scene, host, options, applicable)
                    Assert.True(applicable)

                    Dim path = IO.Path.Combine(IO.Path.GetTempPath(), Guid.NewGuid().ToString("N") & ".png")
                    Try
                        PageRenderer.SaveDialogPng(options.BuildDialog(dialogue, scene.State), scene, host, path, options)
                        Assert.True(New FileInfo(path).Length > 0)
                        Assert.Equal(3, calls)
                        If isEditor Then Assert.Null(draft.TakeSecret("repeat"))
                    Finally
                        File.Delete(path)
                    End Try
                End Using
            End Sub)
    End Sub

    <StaFact>
    Public Sub ScriptedAnswerTimeoutCancelsTheCheck()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim pending As New TaskCompletionSource(Of String)(TaskCreationOptions.RunContinuationsAsynchronously)
                Dim cancelled As Boolean
                Dim dialogue As New DialogScene("scripted", "test", Nothing) With {
                    .BuildAfterAnswer = Function(state) New SecretDialog("scripted", "Test", "Subject",
                        Function(value, token)
                            token.Register(Sub()
                                               cancelled = True
                                               pending.TrySetCanceled(token)
                                           End Sub)
                            Return pending.Task
                        End Function)
                }
                Dim scene As New ProbeScene With {.State = "refused", .SetId = "viewer-only"}
                Dim options As New ProbeOptions With {.AnswerTimeout = TimeSpan.FromMilliseconds(100)}
                Dim spec = options.BuildDialog(dialogue, scene.State)
                Assert.Throws(Of TimeoutException)(
                    Sub()
                        Using stage = ProbeStage.ForDialog(spec, scene, LayoutProbe.WrapHost(host, scene), options)
                        End Using
                    End Sub)
                Assert.True(cancelled)
            End Sub)
    End Sub

    ''' <summary>Call 1 is the probe reading the declaration, call 2 the window building the body.</summary>
    <StaTheory>
    <InlineData(1)>
    <InlineData(2)>
    Public Sub PageThatThrowsIsF13AndIsNotRendered(failingCall As Integer)
        Sta.Run(
            Sub()
                Using SceneLanguage.Apply("ru")
                    Dim host = FixtureHost.ForViewer()
                    Dim calls As Integer = 0
                    Dim page As New PageNode("p", "P", "media.play") With {
                        .Purpose = "P",
                        .Content = Function() As PageContent
                                       calls += 1
                                       ' The probe and the capture each start a run of two calls.
                                       If (calls - 1) Mod failingCall = failingCall - 1 Then
                                           Throw New InvalidOperationException("seeded page failure")
                                       End If
                                       Return New SettingsPage With {.Groups = Array.Empty(Of SettingGroup)()}
                                   End Function
                    }
                    Dim spec As New WindowSpec("test-throws", Function() "Test", Function() NavTree.Single(page)) With {.Kind = WindowKind.SinglePage}
                    KitApp.EnsureForTest(host, New KitCatalog("fixture", {spec}, Array.Empty(Of DialogScene)()))
                    Dim scene As New ProbeScene With {.Language = "ru", .SetId = "viewer-only"}

                    Dim applicable As Boolean = False
                    Dim faults = LayoutProbe.Check(spec, "p", scene, host, ProbeOptions.Default, applicable)

                    Assert.True(applicable)
                    Dim fault = Assert.Single(faults)
                    Assert.Equal(FaultCode.F13, fault.Code)
                    Dim png As String = IO.Path.Combine(IO.Path.GetTempPath(), "fms-probe-throws-" & Guid.NewGuid().ToString("N") & ".png")
                    Assert.Throws(Of PageRenderException)(Sub() PageRenderer.SavePng(spec, "p", scene, host, png))
                    Assert.False(IO.File.Exists(png))
                End Using
            End Sub)
    End Sub

    <StaFact>
    Public Sub WrappedInfoTextSurvivesDpiTransitionUnderDisplayMode()
        Sta.Run(
            Sub()
                Dim host = FixtureHost.ForViewer()
                Dim page As New PageNode("p", "P", "app.info") With {
                    .Purpose = "P",
                    .Content = Function() New SettingsPage With {
                        .Groups = {
                            New SettingGroup("g", "G") With {
                                .InitiallyOpen = True,
                                .Rows = {
                                    New InfoSetting("info-wrap", "Wrapped info") With {
                                        .Value = Function() "A moderately long sentence that wraps across lines when constrained by a narrow width in WPF TextBoxView during multi-scale layout"
                                    }
                                }
                            }
                        }
                    }
                }
                Dim spec As New WindowSpec("test-textbox-dpi", Function() "Test", Function() NavTree.Single(page)) With {.Kind = WindowKind.SinglePage}
                KitApp.EnsureForTest(host, New KitCatalog("fixture", {spec}, Array.Empty(Of DialogScene)()))

                Using SceneLanguage.Apply("ru")
                    Dim scene100 As New ProbeScene With {.Language = "ru", .ScalePercent = 100, .SetId = "viewer-only"}
                    Dim sh100 As New SceneHost(host, scene100, SceneSets.Parts("viewer-only"))
                    Using stage = ProbeStage.ForPage(spec, "p", scene100, sh100, ProbeOptions.Default)
                        Assert.True(stage.StateApplied)
                        Dim boxes = ProbeStage.FindAllVisuals(Of TextBox)(stage.PageBody)
                        Assert.NotEmpty(boxes)

                        For width As Integer = 360 To 460 Step 5
                            System.Windows.Media.VisualTreeHelper.SetRootDpi(stage.Root, New System.Windows.DpiScale(1.0, 1.0))
                            EditorHooks.ResetTextBoxLineMetrics(stage.Root)
                            stage.Root.Measure(New System.Windows.Size(width, stage.HeightUnits))

                            System.Windows.Media.VisualTreeHelper.SetRootDpi(stage.Root, New System.Windows.DpiScale(1.75, 1.75))
                            EditorHooks.ResetTextBoxLineMetrics(stage.Root)
                            stage.Root.Measure(New System.Windows.Size(width, stage.HeightUnits))
                            stage.Root.Arrange(New System.Windows.Rect(0.0, 0.0, width, stage.HeightUnits))
                        Next

                        For Each tb As TextBox In boxes
                            Assert.Equal(System.Windows.TextWrapping.Wrap, tb.TextWrapping)
                            Assert.Equal(System.Windows.Media.TextFormattingMode.Display,
                                         System.Windows.Media.TextOptions.GetTextFormattingMode(tb))
                            Assert.Equal(System.Windows.BaseValueSource.Inherited,
                                         System.Windows.DependencyPropertyHelper.GetValueSource(
                                             tb, System.Windows.Media.TextOptions.TextFormattingModeProperty).BaseValueSource)
                        Next
                    End Using
                End Using

                Using SceneLanguage.Apply("ar")
                    Dim scene175 As New ProbeScene With {.Language = "ar", .ScalePercent = 175, .SetId = "viewer-only"}
                    Dim sh175 As New SceneHost(host, scene175, SceneSets.Parts("viewer-only"))
                    Using stage = ProbeStage.ForPage(spec, "p", scene175, sh175, ProbeOptions.Default)
                        Assert.True(stage.StateApplied)
                    End Using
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
