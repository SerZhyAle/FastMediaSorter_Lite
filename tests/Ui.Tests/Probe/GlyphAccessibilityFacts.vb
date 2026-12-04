Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports Fms.UiKit.Glyphs
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model
Imports Fms.UiKit.Probe
Imports Fms.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Xunit

''' <summary>
''' F9 accessibility checks for glyphs: a glyph inside a disabled named focusable control inherits its ancestor's
''' accessible name, a decorative glyph marked <see cref="ProbeAllow.Decorative"/> is exempt, and an unmarked
''' standalone glyph fails F9 (FMSWIN-0486).
''' </summary>
<Collection("UiSerial")>
<Trait("Kind", "UiKit")>
Public NotInheritable Class GlyphAccessibilityFacts

    Private Shared Function CheckNoNameFaults(buildContent As Func(Of FrameworkElement)) As IReadOnlyList(Of ProbeFault)
        Using SceneLanguage.Apply("en")
            Dim host = FixtureHost.ForViewer()
            Dim page As New PageNode("glyph-probe", "Glyph probe", "media.play") With {
                .Purpose = "Glyph probe",
                .Content = Function() New CustomPage With {.Create = Function(session) buildContent()}
            }
            Dim spec As New WindowSpec("glyph-probe-win", Function() "Glyph probe",
                                       Function() New NavTree With {
                                           .Sections = {New NavSection("s", "") With {.Entries = New NavEntry() {page}}}
                                       }) With {
                .Kind = WindowKind.SinglePage,
                .Searchable = False,
                .FirstPage = "glyph-probe"
            }
            KitApp.EnsureForTest(host, New KitCatalog("fixture", {spec}, Array.Empty(Of DialogScene)()))
            Dim scene As New ProbeScene With {.Language = "en", .ScalePercent = 100, .SetId = "viewer-only"}
            Dim sceneHost As New SceneHost(host, scene, SceneSets.Parts("viewer-only"))
            Using stage = ProbeStage.ForPage(spec, "glyph-probe", scene, sceneHost, ProbeOptions.Default)
                Dim walk = ProbeWalk.Over(stage)
                Dim sink As New ProbeSink(spec.Id, "glyph-probe", scene)
                InteractionRules.NoName(walk, sink)
                Return sink.Faults
            End Using
        End Using
    End Function

    <StaFact>
    Public Sub KitGlyph_inside_disabled_named_button_produces_no_F9_fault()
        Sta.Run(
            Sub()
                Dim faults = CheckNoNameFaults(
                    Function()
                        Dim btn As New Button With {
                            .IsEnabled = False,
                            .MinWidth = 24,
                            .MinHeight = 24,
                            .HorizontalAlignment = HorizontalAlignment.Left,
                            .Content = New KitGlyph With {.GlyphId = "action.undo", .Side = 16.0}
                        }
                        AutomationProperties.SetName(btn, "Undo")
                        Dim panel As New StackPanel()
                        panel.Children.Add(btn)
                        Return panel
                    End Function)
                Assert.DoesNotContain(faults, Function(f) f.Code = FaultCode.F9)
            End Sub)
    End Sub

    <StaFact>
    Public Sub Standalone_KitGlyph_marked_decorative_produces_no_F9_fault()
        Sta.Run(
            Sub()
                Dim faults = CheckNoNameFaults(
                    Function()
                        Dim glyph As New KitGlyph With {
                            .GlyphId = "status.ok",
                            .Side = 16.0,
                            .HorizontalAlignment = HorizontalAlignment.Left
                        }
                        ProbeHint.SetAllow(glyph, ProbeAllow.Decorative)
                        Dim panel As New StackPanel()
                        panel.Children.Add(glyph)
                        Return panel
                    End Function)
                Assert.DoesNotContain(faults, Function(f) f.Code = FaultCode.F9)
            End Sub)
    End Sub

    <StaFact>
    Public Sub Standalone_KitGlyph_without_name_or_decorative_produces_F9_fault()
        Sta.Run(
            Sub()
                Dim faults = CheckNoNameFaults(
                    Function()
                        Dim glyph As New KitGlyph With {
                            .GlyphId = "status.ok",
                            .Side = 16.0,
                            .HorizontalAlignment = HorizontalAlignment.Left
                        }
                        Dim panel As New StackPanel()
                        panel.Children.Add(glyph)
                        Return panel
                    End Function)
                Dim f9 = Assert.Single(faults, Function(f) f.Code = FaultCode.F9)
                Assert.Contains("KitGlyph", f9.ElementId, StringComparison.Ordinal)
            End Sub)
    End Sub

End Class
