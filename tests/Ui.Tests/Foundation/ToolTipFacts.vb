Option Strict On

Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Media
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model
Imports Fms.UiKit.Shell
Imports Fms.UiKit.Theme
Imports Ui.Tests.Fixtures
Imports Xunit

''' <summary>The unified kit tooltip style (FMSWIN-0533, STYLE_FINAL 8.13, UI-33): raised surface, Border
''' frame, TextPrimary ink, 6x2 padding, up to 480 wide, wrapping, and bidi-aware across all kit windows.</summary>
<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class ToolTipFacts

    Private Const OpenMark As Char = ChrW(&H202A)
    Private Const CloseMark As Char = ChrW(&H202C)

    <Theory>
    <InlineData(1.0)>
    <InlineData(1.5)>
    <InlineData(1.75)>
    Public Sub MetricResources_publishes_tip_padding_and_width(factor As Double)
        Dim m As KitMetrics = KitMetrics.ForProfile(KitProfile.Compact, factor)
        Dim dict As ResourceDictionary = MetricResources.Build(m)

        Assert.Equal(Math.Round(480.0 * factor * 2.0, MidpointRounding.AwayFromZero) / 2.0,
                     Assert.IsType(Of Double)(dict("Metric.TipMaxWidth")))
        Dim pad As Thickness = Assert.IsType(Of Thickness)(dict("Metric.TipPadding"))
        Dim expectedX As Double = Math.Round(6.0 * factor * 2.0, MidpointRounding.AwayFromZero) / 2.0
        Dim expectedY As Double = Math.Round(2.0 * factor * 2.0, MidpointRounding.AwayFromZero) / 2.0
        Assert.Equal(New Thickness(expectedX, expectedY, expectedX, expectedY), pad)
    End Sub

    <Fact>
    Public Sub Implicit_and_named_tooltip_styles_apply_kit_surface_border_ink_and_metrics()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost(dark:=True, factor:=1.5)
                Dim spec As New WindowSpec("tip-test", Function() "Tip", Function() New NavTree())
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))

                Dim app As Application = Application.Current
                Assert.NotNull(app)
                Dim namedStyle = TryCast(app.TryFindResource("Kit.ToolTip"), Style)
                Dim implicitStyle = TryCast(app.TryFindResource(GetType(ToolTip)), Style)
                Assert.NotNull(namedStyle)
                Assert.NotNull(implicitStyle)
                Assert.Same(namedStyle, implicitStyle.BasedOn)

                ' WPF coerces HasDropShadow to False until a popup exists and supports shadows.
                Dim shadowSetter As Setter = Assert.Single(namedStyle.Setters.OfType(Of Setter)(),
                                                           Function(setter) setter.Property Is ToolTip.HasDropShadowProperty)
                Assert.True(Assert.IsType(Of Boolean)(shadowSetter.Value))

                Dim tip As New ToolTip With {.Content = "Tooltip sample line"}
                tip.ApplyTemplate()
                tip.Measure(New Size(1000.0, 200.0))
                tip.Arrange(New Rect(0.0, 0.0, tip.DesiredSize.Width, tip.DesiredSize.Height))
                tip.UpdateLayout()

                Dim darkPalette As KitPalette = host.Palette()
                Assert.Equal(darkPalette.ColorOf("SurfaceRaised"), Assert.IsType(Of SolidColorBrush)(tip.Background).Color)
                Assert.Equal(darkPalette.ColorOf("Border"), Assert.IsType(Of SolidColorBrush)(tip.BorderBrush).Color)
                Assert.Equal(darkPalette.ColorOf("TextPrimary"), Assert.IsType(Of SolidColorBrush)(tip.Foreground).Color)
                Assert.Equal(720.0, tip.MaxWidth)
                Assert.Equal(New Thickness(9.0, 3.0, 9.0, 3.0), tip.Padding)
                Assert.Equal(18.0, tip.FontSize)
                Assert.NotNull(TryCast(tip.Template.FindName("PART_Border", tip), Border))
                Assert.NotNull(TryCast(tip.Template.FindName("PART_Content", tip), ContentPresenter))

                ' Live theme switch updates the tooltip's DynamicResource brushes immediately.
                host.SetPalette(New KitPalette(False, False, HostTypeFacts.LightBaseColors()))
                host.RaiseThemeChanged()
                Dim lightPalette As KitPalette = host.Palette()
                Assert.Equal(lightPalette.ColorOf("SurfaceRaised"), Assert.IsType(Of SolidColorBrush)(tip.Background).Color)
                Assert.Equal(lightPalette.ColorOf("Border"), Assert.IsType(Of SolidColorBrush)(tip.BorderBrush).Color)
                Assert.Equal(lightPalette.ColorOf("TextPrimary"), Assert.IsType(Of SolidColorBrush)(tip.Foreground).Color)
            End Sub)
    End Sub

    <Fact>
    Public Sub ToolTipContentSelector_selects_string_template_and_passes_elements_through()
        Sta.Run(
            Sub()
                Dim tpl As New DataTemplate()
                Dim selector As New ToolTipContentSelector With {.StringTemplate = tpl}

                Assert.Same(tpl, selector.SelectTemplate("plain text", Nothing))
                Assert.Null(selector.SelectTemplate(New TextBlock With {.Text = "element"}, Nothing))
                Assert.Null(selector.SelectTemplate(Nothing, Nothing))
            End Sub)
    End Sub

    <Fact>
    Public Sub KitBidi_ToolTipText_wraps_marked_content_and_clears_when_empty()
        Sta.Run(
            Sub()
                Dim target As New Border()
                KitBidi.SetToolTipText(target, "Plain tooltip")
                Assert.Equal("Plain tooltip", Assert.IsType(Of String)(target.ToolTip))

                KitBidi.SetToolTipText(target, "العنوان " & OpenMark & "D:\Media\2026\" & CloseMark)
                Dim block As TextBlock = Assert.IsType(Of TextBlock)(target.ToolTip)
                Assert.Equal(TextWrapping.Wrap, block.TextWrapping)
                Assert.Equal(2, block.Inlines.Count)

                KitBidi.SetToolTipText(target, "")
                Assert.Null(target.ToolTip)

                KitBidi.SetToolTipText(target, "Again")
                Assert.Equal("Again", target.ToolTip)
                KitBidi.SetToolTipText(target, Nothing)
                Assert.Null(target.ToolTip)
            End Sub)
    End Sub

End Class
