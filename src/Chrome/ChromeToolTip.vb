#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Drawing
Imports System.Windows.Forms

''' <summary>The tooltip colour triple for WinForms chrome and overlays (STYLE_FINAL 8.13, UI-33):
''' opaque SurfaceRaised fill, Border frame, TextPrimary ink, matching Kit.ToolTip.</summary>
Friend Structure ChromeToolTipColors

    Public ReadOnly Surface As Color
    Public ReadOnly Border As Color
    Public ReadOnly Ink As Color

    Public Sub New(surface As Color, border As Color, ink As Color)
        Me.Surface = surface
        Me.Border = border
        Me.Ink = ink
    End Sub

End Structure

''' <summary>Shared owner-drawn tooltip look for WinForms floating chrome, path box, video controls
''' and recipients overlay (FMSWIN-0533, UI-33, STYLE_FINAL 8.13): raised surface, 1-px Border frame,
''' 6x2 logical padding, up to 480 logical px wide, TextPrimary ink, RTL-aware.</summary>
Friend NotInheritable Class ChromeToolTip

    Private Sub New()
    End Sub

    ''' <summary>Live application-theme palette provider set by the viewer host (ThemeService.Palette).
    ''' When Nothing (e.g. standalone unit tests without ThemeService), falls back to the panel tone.</summary>
    Public Shared Property PaletteProvider As Func(Of ThemePalette)

    Public Shared Function ResolvePalette(theme As ChromeTheme) As ThemePalette
        Dim live As ThemePalette = If(PaletteProvider IsNot Nothing, PaletteProvider.Invoke(), Nothing)
        If live IsNot Nothing Then Return live
        Dim isDark As Boolean = If(theme IsNot Nothing, ChromeTheme.IsDark(theme.PanelFill), True)
        Return ThemePalette.ForDark(isDark)
    End Function

    Public Shared Function ColorsFor(palette As ThemePalette, highContrast As Boolean) As ChromeToolTipColors
        If highContrast Then
            Return New ChromeToolTipColors(SystemColors.Window, SystemColors.WindowText, SystemColors.WindowText)
        End If
        Dim active As ThemePalette = If(palette, ThemePalette.Dark)
        Return New ChromeToolTipColors(active.SurfaceRaised, active.Border, active.TextPrimary)
    End Function

    Public Shared Function TextFlags(rightToLeft As Boolean) As TextFormatFlags
        Dim flags As TextFormatFlags = TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix Or TextFormatFlags.TextBoxControl
        If rightToLeft Then
            flags = flags Or TextFormatFlags.RightToLeft Or TextFormatFlags.Right
        End If
        Return flags
    End Function

    Public Shared Function MeasureBounds(text As String, font As Font, scale As Single, rightToLeft As Boolean) As Size
        Dim padX As Integer = UiScale.Px(ChromeMetrics.TooltipPaddingX, scale)
        Dim padY As Integer = UiScale.Px(ChromeMetrics.TooltipPaddingY, scale)
        Dim border As Integer = ChromeMetrics.TooltipBorderWidth
        Dim maxOuter As Integer = UiScale.Px(ChromeMetrics.TooltipWidth, scale)
        Dim chromeW As Integer = 2 * (padX + border)
        Dim chromeH As Integer = 2 * (padY + border)
        Dim maxTextW As Integer = Math.Max(1, maxOuter - chromeW)
        Dim measured As Size = TextRenderer.MeasureText(If(text, ""), If(font, SystemFonts.MessageBoxFont),
                                                        New Size(maxTextW, Integer.MaxValue), TextFlags(rightToLeft))
        Dim width As Integer = Math.Min(maxOuter, Math.Max(1, measured.Width) + chromeW)
        Dim height As Integer = Math.Max(1, measured.Height) + chromeH
        Return New Size(width, height)
    End Function

    Public Shared Function TextArea(bounds As Rectangle, scale As Single) As Rectangle
        Dim insetX As Integer = UiScale.Px(ChromeMetrics.TooltipPaddingX, scale) + ChromeMetrics.TooltipBorderWidth
        Dim insetY As Integer = UiScale.Px(ChromeMetrics.TooltipPaddingY, scale) + ChromeMetrics.TooltipBorderWidth
        Dim area As Rectangle = Rectangle.Inflate(bounds, -insetX, -insetY)
        If area.Width < 1 Then area.Width = 1
        If area.Height < 1 Then area.Height = 1
        Return area
    End Function

    Public Shared Sub Paint(g As Graphics, bounds As Rectangle, text As String, font As Font,
                            scale As Single, rightToLeft As Boolean, colors As ChromeToolTipColors)
        If g Is Nothing OrElse bounds.Width <= 0 OrElse bounds.Height <= 0 Then Return
        Using fill As New SolidBrush(colors.Surface)
            g.FillRectangle(fill, bounds)
        End Using
        Using pen As New Pen(colors.Border, ChromeMetrics.TooltipBorderWidth)
            g.DrawRectangle(pen, bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1)
        End Using
        Dim area As Rectangle = TextArea(bounds, scale)
        TextRenderer.DrawText(g, If(text, ""), If(font, SystemFonts.MessageBoxFont), area, colors.Ink, TextFlags(rightToLeft))
    End Sub

    Public Shared Sub Attach(tip As ToolTip,
                             fontProvider As Func(Of Font),
                             scaleProvider As Func(Of Single),
                             rightToLeftProvider As Func(Of Boolean),
                             paletteProvider As Func(Of ThemePalette),
                             highContrastProvider As Func(Of Boolean))
        If tip Is Nothing Then Return
        tip.OwnerDraw = True
        AddHandler tip.Popup, Sub(sender, args)
                                  Dim control As Control = args.AssociatedControl
                                  Dim text As String = If(control IsNot Nothing, tip.GetToolTip(control), "")
                                  Dim font As Font = ResolveFont(fontProvider, control)
                                  Dim scale As Single = ResolveScale(scaleProvider)
                                  Dim rtl As Boolean = ResolveBool(rightToLeftProvider)
                                  args.ToolTipSize = MeasureBounds(text, font, scale, rtl)
                              End Sub
        AddHandler tip.Draw, Sub(sender, args)
                                 Dim font As Font = ResolveFont(fontProvider, args.AssociatedControl)
                                 Dim scale As Single = ResolveScale(scaleProvider)
                                 Dim rtl As Boolean = ResolveBool(rightToLeftProvider)
                                 Dim palette As ThemePalette = If(paletteProvider IsNot Nothing, paletteProvider.Invoke(), ResolvePalette(Nothing))
                                 Dim highContrast As Boolean = ResolveBool(highContrastProvider)
                                 Paint(args.Graphics, args.Bounds, args.ToolTipText, font, scale, rtl, ColorsFor(palette, highContrast))
                             End Sub
    End Sub

    Private Shared Function ResolveFont(provider As Func(Of Font), associated As Control) As Font
        Dim font As Font = If(provider IsNot Nothing, provider.Invoke(), Nothing)
        If font IsNot Nothing Then Return font
        If associated IsNot Nothing AndAlso associated.Font IsNot Nothing Then Return associated.Font
        Return SystemFonts.MessageBoxFont
    End Function

    Private Shared Function ResolveScale(provider As Func(Of Single)) As Single
        Dim scale As Single = If(provider IsNot Nothing, provider.Invoke(), 1.0F)
        Return If(scale > 0.0F, scale, 1.0F)
    End Function

    Private Shared Function ResolveBool(provider As Func(Of Boolean)) As Boolean
        Return provider IsNot Nothing AndAlso provider.Invoke()
    End Function

End Class
#End If
