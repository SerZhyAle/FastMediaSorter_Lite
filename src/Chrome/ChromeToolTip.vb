#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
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

    Private NotInheritable Class ActiveToolTipEntry
        Public ReadOnly Tip As WeakReference(Of ToolTip)
        Public ReadOnly Target As WeakReference(Of Control)

        Public Sub New(tip As ToolTip, target As Control)
            Me.Tip = New WeakReference(Of ToolTip)(tip)
            Me.Target = New WeakReference(Of Control)(target)
        End Sub
    End Class

    Private Shared ReadOnly activeEntries As New List(Of ActiveToolTipEntry)()

    Private Sub New()
    End Sub

    ''' <summary>Suppresses non-menu chrome tooltips while a <see cref="ChromeMenu"/> chain is open so
    ''' a delayed hover popup on the folder box or toolbar cannot overlap the menu (FMSWIN-1065).</summary>
    Public Shared Function ShouldSuppressPopup(menuVisible As Boolean, associatedInMenu As Boolean) As Boolean
        Return menuVisible AndAlso Not associatedInMenu
    End Function

    Private Shared Function IsInsideChromeMenu(control As Control) As Boolean
        If control Is Nothing OrElse control.IsDisposed Then Return False
        Return TypeOf control.FindForm() Is ChromeMenu
    End Function

    Private Shared Sub RecordActive(tip As ToolTip, control As Control)
        If tip Is Nothing OrElse control Is Nothing Then Return
        For i As Integer = activeEntries.Count - 1 To 0 Step -1
            Dim t As ToolTip = Nothing
            Dim c As Control = Nothing
            If Not activeEntries(i).Tip.TryGetTarget(t) OrElse Not activeEntries(i).Target.TryGetTarget(c) OrElse
               c.IsDisposed OrElse (Object.ReferenceEquals(t, tip) AndAlso Object.ReferenceEquals(c, control)) Then
                activeEntries.RemoveAt(i)
            End If
        Next
        activeEntries.Add(New ActiveToolTipEntry(tip, control))
    End Sub

    ''' <summary>Dismisses every currently shown chrome tooltip immediately (FMSWIN-1065).
    ''' Called when a <see cref="ChromeMenu"/> opens so a topmost hover tooltip never lingers over it.</summary>
    Public Shared Sub DismissAll()
        If activeEntries.Count = 0 Then Return
        Dim snapshot As ActiveToolTipEntry() = activeEntries.ToArray()
        activeEntries.Clear()
        For Each entry As ActiveToolTipEntry In snapshot
            Dim tip As ToolTip = Nothing
            Dim control As Control = Nothing
            If entry.Tip.TryGetTarget(tip) AndAlso entry.Target.TryGetTarget(control) AndAlso
               Not control.IsDisposed AndAlso control.IsHandleCreated Then
                Try
                    tip.Hide(control)
                Catch
                End Try
            End If
        Next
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
                                  If ShouldSuppressPopup(ChromeMenu.PopupVisible, IsInsideChromeMenu(control)) Then
                                      args.Cancel = True
                                      Return
                                  End If
                                  RecordActive(tip, control)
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
