#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Runtime.InteropServices
Imports System.Windows.Forms

''' <summary>
''' The one painted control inside a chrome host (002 section 2.2): it paints every item of its panel
''' itself - rounded fills, glyphs, captions, a focus ring - tracks hover and press, and turns a click
''' into the item's action. It is never selectable, so a click on it cannot take the keyboard focus
''' from the viewer (invariant 2); keyboard use is the deliberate focus mode of section 5, driven from
''' the main window.
'''
''' It owns no fonts and no theme: the controller hands them over, so a language or colour-scheme
''' change is one call and nothing here caches a colour of a previous scheme.
''' </summary>
Friend NotInheritable Class ChromeSurface
    Inherits Control

    Private ReadOnly itemList As New List(Of ChromeItem)()
    Private ReadOnly accessibleChildren As New Dictionary(Of ChromeItem, ItemAccessibleObject)()
    Private ReadOnly toolTip As New ToolTip() With {.ShowAlways = True, .OwnerDraw = True}

    Private chromeTheme As ChromeTheme = ChromeTheme.FromScheme(PanelColourMetrics.InitialPanelFill, PanelColourMetrics.InkOnDark, False)
    Private currentScale As Single = 1.0F
    Private isRightToLeft As Boolean
    Private textFont As Font
    Private symbolFont As Font
    Private animated As Boolean = True
    Private inkExternalMode As Boolean
    Private inkPainting As Boolean
    Private scrimOpacityValue As Double = 1.0R

    ''' <summary>Raised at the end of a paint while the ink is external: the host then redraws its ink layer
    ''' from the same state, so the two never disagree.</summary>
    Friend Event InkNeeded As EventHandler

    ''' <summary>True while the glyphs and captions are drawn by the host's ink layer
    ''' (<see cref="PaintInk"/>) instead of here: the fills stay translucent with the window, the ink does not.</summary>
    <System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Friend Property InkExternal As Boolean
        Get
            Return inkExternalMode
        End Get
        Set(value As Boolean)
            If inkExternalMode = value Then Return
            inkExternalMode = value
            For Each child As Control In Controls
                Dim source As IChromeInkSource = TryCast(child, IChromeInkSource)
                If source IsNot Nothing Then source.InkModeChanged(value)
            Next
            Invalidate(True)
        End Set
    End Property

    ''' <summary>The opacity the panel's fills rest at while the ink is external (L0303 R-10): below what an
    ''' item's ink needs over any picture, <see cref="PaintInk"/> lays the item's own fill under the ink as a
    ''' scrim. 1 (the default) means no scrim.</summary>
    <System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Friend Property ScrimOpacity As Double
        Get
            Return scrimOpacityValue
        End Get
        Set(value As Double)
            scrimOpacityValue = Math.Max(0.0R, Math.Min(1.0R, value))
        End Set
    End Property

    ''' <summary>True while a native edit inside the panel draws its own text (the path box or the document
    ''' panel's editor being typed in): the panel then rests at least at the whole-window floor (R-11).</summary>
    Friend ReadOnly Property HasNativeEdit As Boolean
        Get
            For Each child As Control In Controls
                Dim source As IChromeInkSource = TryCast(child, IChromeInkSource)
                If source IsNot Nothing AndAlso child.Visible AndAlso source.EditsNatively Then Return True
            Next
            Return False
        End Get
    End Property

    <System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Public Property VerticalLayout As Boolean
    <System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Public Property StatusLayout As Boolean
    ''' <summary>The corner pin sits at the panel's physical START edge instead of its end (188 §3.1):
    ''' the window-controls panel keeps Minimize, Maximize/Restore and Close in physical order with
    ''' Close rightmost, so its pin leads the row whatever the reading direction.</summary>
    <System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Public Property PinAtStart As Boolean
    ''' <summary>Extra logical padding at a horizontal panel's START/END edges (188 §3.1): the
    ''' window-controls panel's free background is its drag grip, so it breathes wider than the
    ''' toolbar rows. Vertical breathing is <see cref="ExtraPaddingVertical"/> and stays at zero,
    ''' so panels standing at the same top edge keep one height.</summary>
    <System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Public Property ExtraPadding As Integer

    ''' <summary>Extra logical padding at a horizontal panel's top and bottom edges. Zero - the
    ''' standard padding - keeps the height every other panel at that edge shows.</summary>
    <System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Public Property ExtraPaddingVertical As Integer
    <System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Public Property OverflowId As String = "btn_Overflow"
    ''' <summary>The "»" button stands at the end of the row even when nothing collapsed, as the door to the
    ''' captioned list of the panel's commands: the touch profile's naming route (<c>BUTTONS</c> 2.3 section 11).
    ''' Takes effect at the next layout; a status strip and a popup menu never set it.</summary>
    <System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Public Property AlwaysShowMore As Boolean
    ''' <summary>The pin button of this panel's corner (the end of the row, the start edge in a
    ''' right-to-left language), or Nothing for a panel with none. It is laid out apart from the row, so
    ''' the row's overflow never takes it into the "more" menu.</summary>
    <System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Public Property PinItem As ChromeItem
        Get
            Return pinButton
        End Get
        Set(value As ChromeItem)
            If ReferenceEquals(pinButton, value) Then Return
            If pinButton IsNot Nothing Then itemList.Remove(pinButton)
            pinButton = value
        End Set
    End Property
    Private pinButton As ChromeItem
    ''' <summary>Asked before an item's action runs, from the mouse and from the keyboard; False: the action does not run now.</summary>
    <System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Public Property ActionGate As Func(Of ChromeItem, Action, Boolean)
    ''' <summary>The move handle of a movable floating panel (L0281 T-3a), or Nothing for a panel that cannot be moved
    ''' (the default: such a panel is laid out exactly as it always was). A <see cref="ChromeMetrics.MinTarget"/>-wide
    ''' slot beside the corner pin - on the row's side of it, in the corner itself when the panel has no pin - laid out
    ''' apart from the row like the pin, so the row's overflow never takes it. The setter marks the item
    ''' <see cref="ChromeItem.IsPanelHandle"/>; <see cref="CreatePanelHandleItem"/> builds a ready one.</summary>
    <System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Public Property PanelHandleItem As ChromeItem
        Get
            Return panelHandleButton
        End Get
        Set(value As ChromeItem)
            If ReferenceEquals(panelHandleButton, value) Then Return
            EndPanelMoveMode()
            ClearHandlePress()
            If panelHandleButton IsNot Nothing Then itemList.Remove(panelHandleButton)
            panelHandleButton = value
            If panelHandleButton IsNot Nothing Then panelHandleButton.IsPanelHandle = True
        End Set
    End Property
    Private panelHandleButton As ChromeItem
    Private overflowItem As New ChromeItem("btn_Overflow", ChromeItemKind.MenuButton) With {.Caption = "»"}
    Private ReadOnly overflowList As New List(Of ChromeItem)()
    Public Event OverflowRequested As EventHandler
    Public Event LayoutChanged As EventHandler
    Public ReadOnly Property OverflowItems As IReadOnlyList(Of ChromeItem)
        Get
            Return overflowList
        End Get
    End Property

    ''' <summary>The menu button whose popup is open right now (BUTTONS 2.0 section 2 rule 5: a menu button exposes popup AND expanded;
    ''' 243 T-9). Set when an action of a menu button leaves a popup on screen, released when the last popup closes.</summary>
    Private menuOwner As ChromeItem

    Private hotItem As ChromeItem
    Private pressedItem As ChromeItem
    Private focusedItem As ChromeItem
    Private inKeyboardMode As Boolean
    Private shownTip As String = ""
    Private holdElapsed As Integer
    Private holdInvoked As Boolean
    ''' <summary>The press that is running came from a touch screen or a pen, so a long press may fire the
    ''' secondary action (125 Q125-1). A mouse press never does: it has the right button.</summary>
    Private holdArmed As Boolean
    ' A menu's scrolled window onto this surface (set by ChromeMenu): where the visible part starts and
    ' how tall it is, so the scroll cues can be painted at its edges (125 UX-329).
    Private viewOffset As Integer
    Private viewHeight As Integer

    ''' <summary>A test seam: what the pointer says about where the press came from. Nothing = ask Windows.</summary>
    <System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Friend Property PressExtraInfo As Func(Of Long)

    <DllImport("user32.dll")>
    Private Shared Function GetMessageExtraInfo() As IntPtr
    End Function

    ''' <summary>Raised after an item's action ran, so the owner can re-assert z-order or reposition.</summary>
    Public Event ItemInvoked As EventHandler(Of ChromeItem)

    ''' <summary>A left press on the panel's free background - no item under the pointer. The
    ''' window-controls panel turns it into a native window move (188 §5); nothing else listens.</summary>
    Public Event MoveGripPress As EventHandler

    ''' <summary>The second background press of a double click, near the first. The window-controls
    ''' panel toggles maximize with it (188 §5); the first press has already run its own event.</summary>
    Public Event MoveGripDoubleClick As EventHandler

    ''' <summary>The last move-grip press (free background or a grip slot), for the double-click
    ''' rule: its tick (<see cref="Integer.MinValue"/> when there was none in memory) and its
    ''' screen position.</summary>
    Private lastMovePressTick As Integer = Integer.MinValue
    Private lastMovePressScreen As Point

    ' --- the move handle (L0281 T-3a): the owner moves the host, the surface only reports the gesture -------

    ''' <summary>A left press on the move handle, the surface holding the mouse capture. <see cref="PanelHandleEventArgs.ScreenPoint"/>
    ''' is the pointer. It is NOT <see cref="MoveGripPress"/> (that drags the window), and the host is never activated.</summary>
    Public Event PanelHandlePress As EventHandler(Of PanelHandleEventArgs)

    ''' <summary>The pointer moved while the handle is held, after its travel from the press exceeded the system drag size
    ''' (<see cref="ExceedsDragSize"/>); raised on every such move, with the pointer's screen position.</summary>
    Public Event PanelHandleDrag As EventHandler(Of PanelHandleEventArgs)

    ''' <summary>The button went up after a drag (screen position), or the capture was lost mid-drag
    ''' (<see cref="PanelHandleEventArgs.Canceled"/>): the owner finishes the move.</summary>
    Public Event PanelHandleRelease As EventHandler(Of PanelHandleEventArgs)

    ''' <summary>The button went up on the handle without the pointer travelling past the drag size: a click (the handle's menu).
    ''' Also raised by an assistive technology's default action on the handle.</summary>
    Public Event PanelHandleClick As EventHandler(Of PanelHandleEventArgs)

    ''' <summary>An arrow key in the keyboard move mode: <see cref="PanelHandleEventArgs.StepsX"/> and
    ''' <see cref="PanelHandleEventArgs.StepsY"/> are -1 / 0 / +1 (physical directions, never mirrored in a right-to-left
    ''' language) times 1, or times <see cref="PanelMoveBigSteps"/> with Shift. One step is <see cref="PanelMoveStepPixels"/>.</summary>
    Public Event PanelHandleKeyMove As EventHandler(Of PanelHandleEventArgs)

    ''' <summary>The keyboard move mode was entered or left; read <see cref="IsPanelMoveMode"/>.</summary>
    Public Event PanelHandleMoveModeChanged As EventHandler

    ''' <summary>Shift with an arrow in the keyboard move mode moves this many steps at once.</summary>
    Public Const PanelMoveBigSteps As Integer = 5

    Private handlePressActive As Boolean
    Private handleDragging As Boolean
    Private handlePressScreen As Point
    Private panelMoveMode As Boolean

    ''' <summary>A test seam: where the pointer is on the screen. Nothing = ask Windows.</summary>
    <System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Friend Property PointerScreenPosition As Func(Of Point)

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.UserPaint Or
                 ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        ' Never selectable: a click here must not take the keyboard from the viewer.
        SetStyle(ControlStyles.Selectable, False)
        TabStop = False
        Dock = DockStyle.Fill
        overflowItem.Action = Sub() RaiseEvent OverflowRequested(Me, EventArgs.Empty)
        AddHandler toolTip.Popup, Sub(sender, args)
                                     args.ToolTipSize = TextRenderer.MeasureText(shownTip, If(textFont, Font),
                                         New Size(Px(ChromeMetrics.TooltipWidth), Integer.MaxValue), TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix) +
                                         New Size(2 * PanelPadding(), 2 * PanelPadding())
                                 End Sub
        AddHandler toolTip.Draw, Sub(sender, args)
                                    args.Graphics.Clear(chromeTheme.PanelFill)
                                    Using pen As New Pen(chromeTheme.Hairline)
                                        args.Graphics.DrawRectangle(pen, 0, 0, args.Bounds.Width - 1, args.Bounds.Height - 1)
                                    End Using
                                    Dim area As Rectangle = Rectangle.Inflate(args.Bounds, -PanelPadding(), -PanelPadding())
                                    TextRenderer.DrawText(args.Graphics, args.ToolTipText, If(textFont, Font), area, chromeTheme.Foreground,
                                        TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix Or If(isRightToLeft, TextFormatFlags.RightToLeft, TextFormatFlags.Default))
                                End Sub
    End Sub

    ' --- state handed over by the controller --------------------------------------------------

    Public ReadOnly Property Items As IReadOnlyList(Of ChromeItem)
        Get
            Return itemList
        End Get
    End Property

    Public ReadOnly Property Theme As ChromeTheme
        Get
            Return chromeTheme
        End Get
    End Property

    Public ReadOnly Property ScaleFactor As Single
        Get
            Return currentScale
        End Get
    End Property

    Public ReadOnly Property KeyboardMode As Boolean
        Get
            Return inKeyboardMode
        End Get
    End Property

    Public Sub SetItems(newItems As IEnumerable(Of ChromeItem))
        overflowItem = New ChromeItem(OverflowId, ChromeItemKind.MenuButton) With {.Caption = "»", .Action = Sub() RaiseEvent OverflowRequested(Me, EventArgs.Empty)}
        EndPanelMoveMode()
        itemList.Clear()
        accessibleChildren.Clear()
        hotItem = Nothing
        pressedItem = Nothing
        focusedItem = Nothing
        If newItems IsNot Nothing Then itemList.AddRange(newItems)
        LayoutItems()
    End Sub

    ''' <summary>Theme, scale, direction and fonts in one call: they only ever change together.</summary>
    Public Sub Configure(theme As ChromeTheme, scale As Single, rightToLeft As Boolean,
                         font As Font, symbols As Font)
        chromeTheme = If(theme, chromeTheme)
        currentScale = If(scale > 0.0F, scale, 1.0F)
        isRightToLeft = rightToLeft
        textFont = font
        symbolFont = symbols
        animated = chromeTheme.AllowsAnimation
        LayoutItems()
        Invalidate()
    End Sub

    ''' <summary>A colour-only change (L0303 R-14): the new theme is painted on the next frame; no item is
    ''' measured or moved. Scale, direction and fonts stay as the last <see cref="Configure"/> left them.</summary>
    Public Sub ApplyTheme(theme As ChromeTheme)
        If theme Is Nothing OrElse Object.ReferenceEquals(theme, chromeTheme) Then Return
        chromeTheme = theme
        animated = animated AndAlso chromeTheme.AllowsAnimation
        Invalidate()
    End Sub

    ''' <summary>The user asked for no motion, or the theme forbids it: levels then jump to their targets.</summary>
    Public Sub SetAnimationEnabled(enabled As Boolean)
        animated = enabled AndAlso chromeTheme.AllowsAnimation
        If Not animated Then SettleLevels()
    End Sub

    ' --- measuring and layout ---------------------------------------------------------------

    Private Function Px(logical As Integer) As Integer
        Return UiScale.Px(logical, currentScale)
    End Function

    ''' <summary>How wide an item wants to be: the item height for a picture (square, never below the
    ''' pointer minimum), the measured caption plus padding for a word (a German caption is 30-40 %
    ''' longer than a Russian one, so it is measured, never assumed).</summary>
    Public Function MeasureItemWidth(item As ChromeItem) As Integer
        If item.IsSeparator Then Return 0
        Dim square As Integer = Math.Max(Px(ChromeMetrics.ItemHeight), MinTargetPx())
        If item.PreferredWidth > 0 Then Return Px(item.PreferredWidth)
        Dim chevron As Integer = If(ShowsMenuChevron(item), ChevronStrip(), 0)
        ' A text that reserves a width (a zoom value that is not on screen right now) is measured, not a bare square.
        If Not VerticalLayout AndAlso Not item.ShowCaptionWithGlyph AndAlso
           (item.Image IsNot Nothing OrElse item.GlyphId.Length > 0 OrElse (item.Caption.Length = 0 AndAlso item.ReservedText.Length = 0 AndAlso item.ReservedTexts.Count = 0)) Then Return square + chevron
        Dim font As Font = FontFor(item)
        If font Is Nothing Then Return square
        Dim flags As TextFormatFlags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix
        Dim text As Integer = TextRenderer.MeasureText(item.Caption, font, New Size(Integer.MaxValue, Integer.MaxValue), flags).Width
        If item.ReservedText.Length > 0 Then
            text = Math.Max(text, TextRenderer.MeasureText(item.ReservedText, font, New Size(Integer.MaxValue, Integer.MaxValue), flags).Width)
        End If
        ' Every state's text (the sort order's name): the item keeps the room of the widest, so a change of state moves no neighbour.
        For Each reserved As String In item.ReservedTexts
            If String.IsNullOrEmpty(reserved) Then Continue For
            text = Math.Max(text, TextRenderer.MeasureText(reserved, font, New Size(Integer.MaxValue, Integer.MaxValue), flags).Width)
        Next
        ' A menu row also carries its key hint and, for a submenu, the chevron, at its end.
        Dim tail As Integer = 0
        If VerticalLayout Then
            If item.Hint.Length > 0 Then tail += TextRenderer.MeasureText(item.Hint, font, New Size(Integer.MaxValue, Integer.MaxValue), flags).Width + 2 * Px(ChromeMetrics.CaptionPadding)
            If item.Chevron Then tail += ChevronStrip()
        End If
        ' A menu row keeps the glyph column for an ink shape too (the window commands in the "»" list).
        Return Math.Max(square, text + tail + 2 * Px(ChromeMetrics.CaptionPadding) + chevron +
                        If((VerticalLayout OrElse item.ShowCaptionWithGlyph) AndAlso (item.Image IsNot Nothing OrElse item.GlyphId.Length > 0 OrElse
                           (VerticalLayout AndAlso (item.Checked OrElse item.CustomGlyph <> ChromeCustomGlyph.None))), square, 0))
    End Function

    ''' <summary>The smallest a hit target gets: <see cref="ChromeMetrics.MinTarget"/> scaled, but never under
    ''' the logical floor itself - the "small" panel size shrinks the look, not the 28 px that ICON-RENDER 0.15
    ''' rule 5 asks of a mouse target (125 UX-313e).</summary>
    Private Function MinTargetPx() As Integer
        Return Math.Max(ChromeMetrics.MinTarget, Px(ChromeMetrics.MinTarget))
    End Function

    ''' <summary>The "▾" of a menu button, at the end of its row: the item opens a menu (125 UX-305).</summary>
    Private Function ShowsMenuChevron(item As ChromeItem) As Boolean
        Return Not VerticalLayout AndAlso item.Kind = ChromeItemKind.MenuButton AndAlso item.Id <> OverflowId AndAlso item IsNot overflowItem
    End Function

    Private Function ChevronStrip() As Integer
        Return Px(ChromeMetrics.ChevronWidth)
    End Function

    Public Function ItemHeight() As Integer
        Return Math.Max(Math.Max(Px(ChromeMetrics.ItemHeight), MinTargetPx()), If(textFont Is Nothing, 0, textFont.Height + 2 * Px(ChromeMetrics.Gap)))
    End Function

    ''' <summary>The height of one row of a vertical layout: a separator is a hairline's worth.</summary>
    Private Function RowHeight(item As ChromeItem) As Integer
        Return If(item.IsSeparator, ChromeMenuRules.SeparatorHeight(Px(ChromeMetrics.Gap)), ItemHeight())
    End Function

    Public Function PanelPadding() As Integer
        Return Px(ChromeMetrics.PanelPadding + Math.Max(0, ExtraPadding))
    End Function

    ''' <summary>The padding at a horizontal panel's top and bottom edges.</summary>
    Public Function PanelPaddingVertical() As Integer
        Return Px(ChromeMetrics.PanelPadding + Math.Max(0, ExtraPaddingVertical))
    End Function

    ''' <summary>The width the corner pin takes out of a row, gap included; 0 when there is none (or in
    ''' a popup menu, which has no corner).</summary>
    Private Function PinReserve() As Integer
        If PinItem Is Nothing OrElse VerticalLayout Then Return 0
        Return MinTargetPx() + Px(ChromeMetrics.Gap)
    End Function

    ''' <summary>The width the move handle takes out of a row, gap included; 0 when the panel has none (or in a popup menu).</summary>
    Private Function HandleStrip() As Integer
        If PanelHandleItem Is Nothing OrElse VerticalLayout Then Return 0
        Return MinTargetPx() + Px(ChromeMetrics.Gap)
    End Function

    ''' <summary>The whole strip the row gives up at its corner: the pin's slot and the move handle's, gaps included.</summary>
    Private Function CornerStrip() As Integer
        Return PinReserve() + HandleStrip()
    End Function

    ''' <summary>The size a panel with these items wants: one row, padded. The height comes from
    ''' the VERTICAL padding, so the window-controls panel - wider, but with the standard vertical
    ''' breathing - stands exactly as tall as the toolbar rows beside it (2026-10-12).</summary>
    Public Function PreferredPanelSize() As Size
        Dim slots As List(Of ChromeSlot) = BuildSlots(Nothing)
        Dim pad As Integer = PanelPadding()
        Dim verticalPad As Integer = PanelPaddingVertical()
        If VerticalLayout Then
            Dim heights As New List(Of Integer)()
            For Each item As ChromeItem In itemList
                If item.Visible AndAlso item IsNot overflowItem AndAlso item IsNot pinButton AndAlso item IsNot panelHandleButton Then heights.Add(RowHeight(item))
            Next
            Dim total As Integer = 0
            ChromeMenuRules.StackRows(heights, pad, total)
            Return New Size(If(slots.Count = 0, Px(ChromeMetrics.MenuMinWidth), slots.Max(Function(slot) slot.Width)) + 2 * pad, total)
        End If
        Dim standing As Integer = If(AlwaysShowMore AndAlso slots.Count > 0, ItemHeight() + Px(ChromeMetrics.Gap), 0)
        Return New Size(ChromeLayout.NaturalWidth(slots, Px(ChromeMetrics.Gap)) + standing + CornerStrip() + 2 * pad, ItemHeight() + 2 * verticalPad)
    End Function

    ''' <summary>The narrowest this horizontal row may get without losing its priority core (188 §3.5):
    ''' <see cref="ChromeLayout.PinnedCoreWidth"/> over the panel's own slots, plus the move handle's slot when
    ''' the panel has one (L0281 T-3a: the handle is never overflowed, so it is part of what must stay whole). A host
    ''' narrower than this has hidden pinned content; the placer wraps the row below an obstacle instead.</summary>
    Public Function MinimumRowWidth() As Integer
        If VerticalLayout Then Return 0
        Return ChromeLayout.PinnedCoreWidth(BuildSlots(Nothing), Px(ChromeMetrics.Gap), ItemHeight(), AlwaysShowMore) + HandleStrip()
    End Function

    Private Function BuildSlots(indexMap As List(Of ChromeItem)) As List(Of ChromeSlot)
        Dim slots As New List(Of ChromeSlot)()
        For Each item As ChromeItem In itemList
            If item Is overflowItem OrElse item Is pinButton OrElse item Is panelHandleButton Then Continue For
            ' A conditional button that is away still holds its place (empty air) in a horizontal row (125 UX-313b).
            Dim away As Boolean = Not item.Visible
            If away AndAlso (Not item.KeepsSlotWhenHidden OrElse VerticalLayout) Then Continue For
            slots.Add(New ChromeSlot(item.Id, MeasureItemWidth(item), If(item.MinimumWidth > 0, Px(item.MinimumWidth), -1),
                pinned:=Not away AndAlso (item.NeverOverflows OrElse item.Id = "cmbox_Media_Folder" OrElse item.Id = "chkbox_Top_Most" OrElse item.Id = "cmbox_Sort"),
                soft:=away))
            If indexMap IsNot Nothing Then indexMap.Add(item)
        Next
        ' Air with no visible item after it holds nothing in place: it is not kept (and so never widens the row).
        While slots.Count > 0 AndAlso slots(slots.Count - 1).Soft
            slots.RemoveAt(slots.Count - 1)
            If indexMap IsNot Nothing Then indexMap.RemoveAt(indexMap.Count - 1)
        End While
        Return slots
    End Function

    ''' <summary>Places every visible item. Called when the items, the scale, the fonts or the size change.</summary>
    Public Sub LayoutItems()
        PanelColourTiming.NoteLayout()
        itemList.Remove(overflowItem)
        itemList.RemoveAll(Function(item) item.IsPin OrElse item.IsPanelHandle)
        overflowList.Clear()
        Dim order As New List(Of ChromeItem)()
        Dim slots As List(Of ChromeSlot) = BuildSlots(order)
        For Each item As ChromeItem In itemList
            item.Bounds = Rectangle.Empty
        Next
        If PinItem IsNot Nothing Then PinItem.Bounds = Rectangle.Empty
        If PanelHandleItem IsNot Nothing Then PanelHandleItem.Bounds = Rectangle.Empty
        If order.Count = 0 Then
            RaiseEvent LayoutChanged(Me, EventArgs.Empty)
            Return
        End If

        Dim pad As Integer = PanelPadding()
        Dim verticalPad As Integer = PanelPaddingVertical()
        Dim pinStrip As Integer = PinReserve()
        Dim cornerReserve As Integer = CornerStrip()
        Dim available As Integer = Math.Max(0, ClientSize.Width - 2 * pad - cornerReserve)
        ' The row sits beside the corner pin: after it in a right-to-left panel (the pin is on the left),
        ' and always after it when the pin leads the row (the window-controls panel, 188 §3.1).
        Dim rowStart As Integer = pad + If(PinAtStart OrElse isRightToLeft, cornerReserve, 0)
        If VerticalLayout Then
            Dim heights As New List(Of Integer)()
            For Each entry As ChromeItem In order
                heights.Add(RowHeight(entry))
            Next
            Dim stackTotal As Integer = 0
            Dim tops As Integer() = ChromeMenuRules.StackRows(heights, pad, stackTotal)
            For index As Integer = 0 To order.Count - 1
                order(index).Bounds = New Rectangle(pad, tops(index), available, heights(index))
            Next
            Invalidate()
            RaiseEvent LayoutChanged(Me, EventArgs.Empty)
            Return
        End If
        Dim row As ChromeRowLayout = ChromeLayout.ArrangeRow(slots, available, ItemHeight(), Px(ChromeMetrics.Gap),
                                                              ItemHeight(), isRightToLeft, AlwaysShowMore)
        If StatusLayout AndAlso slots.Count = 2 Then
            Dim contentWidth As Integer = Math.Max(0, available - Px(ChromeMetrics.Gap))
            Dim captionPad As Integer = 2 * Px(ChromeMetrics.CaptionPadding)
            Dim statusWidth As Integer = ChromeLayout.StatusCellWidth(contentWidth,
                TextRenderer.MeasureText(order(0).Caption, If(textFont, Font)).Width + captionPad,
                TextRenderer.MeasureText(order(1).Caption, If(textFont, Font)).Width + captionPad)
            Dim fileWidth As Integer = contentWidth - statusWidth
            slots = New List(Of ChromeSlot) From {
                New ChromeSlot(order(0).Id, fileWidth), New ChromeSlot(order(1).Id, statusWidth)}
            row = ChromeLayout.ArrangeRow(slots, available, ItemHeight(), Px(ChromeMetrics.Gap), ItemHeight(), isRightToLeft)
        End If
        Dim top As Integer = Math.Max(verticalPad, (ClientSize.Height - ItemHeight()) \ 2)
        For i As Integer = 0 To order.Count - 1
            ' A kept place (the item is away) is air: no bounds, never in the menu.
            If Not order(i).Visible Then Continue For
            If row.Overflowed(i) Then
                overflowList.Add(order(i))
                Continue For
            End If
            Dim r As Rectangle = row.Rects(i)
            order(i).Bounds = New Rectangle(rowStart + r.X, top, r.Width, r.Height)
        Next
        If row.HasOverflow Then
            overflowItem.Bounds = New Rectangle(rowStart + row.OverflowButton.X, top, row.OverflowButton.Width, row.OverflowButton.Height)
            ' A standing button lists every icon command by name, not only what did not fit.
            overflowItem.AccessibleName = If(AlwaysShowMore, Localization.T("Ещё"), Localization.T("Ещё - кнопки, не поместившиеся в строку."))
            overflowItem.Tooltip = overflowItem.AccessibleName
            itemList.Add(overflowItem)
        End If
        ' The move handle (L0281 T-3a) stands on the row's side of the pin - in the corner itself when there is no pin -
        ' and is listed before the pin, so the keyboard ring reads: the row, the handle, the pin.
        If PanelHandleItem IsNot Nothing AndAlso cornerReserve > pinStrip Then
            Dim handleWidth As Integer = cornerReserve - pinStrip - Px(ChromeMetrics.Gap)
            If PinAtStart OrElse isRightToLeft Then
                PanelHandleItem.Bounds = New Rectangle(pad + pinStrip, top, handleWidth, ItemHeight())
            Else
                PanelHandleItem.Bounds = New Rectangle(ClientSize.Width - pad - pinStrip - handleWidth, top, handleWidth, ItemHeight())
            End If
            itemList.Add(PanelHandleItem)
        End If
        If PinItem IsNot Nothing AndAlso pinStrip > 0 Then
            Dim pinWidth As Integer = pinStrip - Px(ChromeMetrics.Gap)
            If PinAtStart Then
                PinItem.Bounds = New Rectangle(pad, top, pinWidth, ItemHeight())
            Else
                PinItem.Bounds = New Rectangle(If(isRightToLeft, pad, ClientSize.Width - pad - pinWidth), top, pinWidth, ItemHeight())
            End If
            itemList.Add(PinItem)
        End If
        ' The tick that synced a toggle's checked state ends here: tell the readers who already looked at it.
        ReportAccessibleStateChanges()
        Invalidate()
        RaiseEvent LayoutChanged(Me, EventArgs.Empty)
    End Sub

    Protected Overrides Sub OnResize(e As EventArgs)
        MyBase.OnResize(e)
        LayoutItems()
    End Sub

    Private Function FontFor(item As ChromeItem) As Font
        Return If(item.CaptionIsSymbol, If(symbolFont, textFont), textFont)
    End Function

    ' --- painting ---------------------------------------------------------------------------

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g As Graphics = e.Graphics
        g.SmoothingMode = SmoothingMode.AntiAlias
        g.PixelOffsetMode = PixelOffsetMode.HighQuality
        g.Clear(chromeTheme.PanelFill)

        ' The hairline: the panel's edge. The host clips the corners with the same radius.
        Dim corner As Integer = Px(chromeTheme.PanelCornerRadius)
        Using path As GraphicsPath = RoundedRect(New RectangleF(0.5F, 0.5F, Width - 1.0F, Height - 1.0F), corner)
            Using pen As New Pen(chromeTheme.Hairline, 1.0F)
                g.DrawPath(pen, path)
            End Using
        End Using

        For Each item As ChromeItem In itemList
            If item.Visible AndAlso Not item.Bounds.IsEmpty Then
                PaintItemFill(g, item)
                ' The path field owns its text. GDI captions underneath it can spill past the child
                ' window's edge, leaving a second line of fragments below the folder address.
                If Not inkExternalMode AndAlso Not IsCoveredByInkChild(item.Bounds) Then PaintItemInk(g, item)
            End If
        Next
        If Not inkExternalMode Then PaintScrollCues(g)
        If inkExternalMode Then RaiseEvent InkNeeded(Me, EventArgs.Empty)
    End Sub

    ''' <summary>A menu taller than its window scrolls; this tells it where the visible part is, so a cue
    ''' (a small arrow at the edge that has more behind it) can be painted (125 UX-329).</summary>
    Public Sub SetViewport(offset As Integer, height As Integer)
        If offset = viewOffset AndAlso height = viewHeight Then Return
        viewOffset = offset
        viewHeight = height
        Invalidate()
    End Sub

    Private Sub PaintScrollCues(g As Graphics)
        If Not VerticalLayout OrElse viewHeight <= 0 Then Return
        Dim above As Boolean
        Dim below As Boolean
        ChromeMenuRules.ScrollCues(viewOffset, Height, viewHeight, above, below)
        If Not above AndAlso Not below Then Return
        Dim cue As Integer = Px(ChromeMetrics.ScrollCueHeight)
        Dim ink As Color = chromeTheme.Foreground
        If above Then PaintScrollCue(g, New Rectangle(0, viewOffset, Width, cue), ChrW(&H25B4), ink)
        If below Then PaintScrollCue(g, New Rectangle(0, viewOffset + viewHeight - cue, Width, cue), ChrW(&H25BE), ink)
    End Sub

    Private Sub PaintScrollCue(g As Graphics, area As Rectangle, symbol As Char, ink As Color)
        Using brush As New SolidBrush(chromeTheme.PanelFill)
            g.FillRectangle(brush, area)
        End Using
        PaintAccessory(g, symbol, area, ink)
    End Sub

    ''' <summary>
    ''' Everything the panel shows that is NOT fill: glyphs, captions, the focus ring. Drawn onto a
    ''' transparent surface with per-pixel alpha, origin at this control's top-left, so the host can
    ''' present it fully opaque over a translucent panel. Items an own-painting child control sits
    ''' on (the path box) are skipped in both paint modes: the child owns their text.
    ''' </summary>
    Friend Sub PaintInk(g As Graphics)
        g.SmoothingMode = SmoothingMode.AntiAlias
        g.PixelOffsetMode = PixelOffsetMode.HighQuality
        ' GDI text writes no alpha, so the layered paint uses GDI+'s own grayscale antialiasing.
        g.TextRenderingHint = Drawing.Text.TextRenderingHint.AntiAliasGridFit
        inkPainting = True
        Try
            For Each item As ChromeItem In itemList
                If item.Visible AndAlso Not item.Bounds.IsEmpty AndAlso Not IsCoveredByInkChild(item.Bounds) Then
                    If Not item.IsSeparator Then PaintScrim(g, item.Bounds, CurrentFill(item), ScrimInk(item), ScrimFloor(item))
                    PaintItemInk(g, item)
                End If
            Next
            PaintScrollCues(g)
            For Each child As Control In Controls
                Dim source As IChromeInkSource = TryCast(child, IChromeInkSource)
                If source Is Nothing OrElse Not child.Visible Then Continue For
                ' A native edit being typed in shows its own text through the window; a scrim would veil it.
                If Not source.EditsNatively Then PaintScrim(g, child.Bounds, chromeTheme.PanelFill, chromeTheme.Foreground, PanelColourMetrics.TextFloor)
                Dim state As GraphicsState = g.Save()
                Try
                    g.TranslateTransform(child.Left, child.Top)
                    g.IntersectClip(New Rectangle(0, 0, child.Width, child.Height))
                    source.PaintInk(g)
                Finally
                    g.Restore(state)
                End Try
            Next
        Finally
            inkPainting = False
        End Try
    End Sub

    ''' <summary>L0303 R-10: the item's current fill once more under its ink, inside its rounded rectangle, at
    ''' the smallest byte alpha that lifts the effective opacity to what the pair needs over any content.
    ''' Nothing at or above that opacity, nothing under high contrast.</summary>
    Private Sub PaintScrim(g As Graphics, area As Rectangle, fill As Color, ink As Color, floor As Double)
        If chromeTheme.IsHighContrast OrElse scrimOpacityValue >= 1.0R OrElse area.Width <= 0 OrElse area.Height <= 0 Then Return
        Dim solid As Color = Color.FromArgb(255, fill)
        Dim alpha As Integer = CInt(Math.Round(PanelColourModel.ScrimAlpha(solid, Color.FromArgb(255, ink), floor, scrimOpacityValue) * 255.0R))
        If alpha <= 0 Then Return
        Using path As GraphicsPath = RoundedRect(New RectangleF(area.X, area.Y, area.Width, area.Height), Px(ChromeMetrics.ItemCorner))
            Using brush As New SolidBrush(Color.FromArgb(Math.Min(255, alpha), solid))
                g.FillPath(brush, path)
            End Using
        End Using
    End Sub

    ''' <summary>The floor an item's ink is held to over the content: text 4.5:1, a glyph 3:1, a disabled
    ''' caption 3:1 (WINDOWS-UI section 6 item 4).</summary>
    Private Function ScrimFloor(item As ChromeItem) As Double
        If Not item.Enabled Then Return PanelColourMetrics.DisabledContrast
        If item.IsPin OrElse item.IsPanelHandle Then Return PanelColourMetrics.GlyphFloor
        Return If(ShowsText(item), PanelColourMetrics.TextFloor, PanelColourMetrics.GlyphFloor)
    End Function

    ''' <summary>True when <see cref="PaintItemInk"/> writes text for the item (a caption or a menu row's hint),
    ''' not only a glyph.</summary>
    Private Function ShowsText(item As ChromeItem) As Boolean
        If VerticalLayout AndAlso item.Hint.Length > 0 Then Return True
        If item.Caption.Length = 0 Then Return False
        If VerticalLayout OrElse item.ShowCaptionWithGlyph Then Return True
        Return item.CustomGlyph = ChromeCustomGlyph.None AndAlso item.Image Is Nothing AndAlso item.GlyphId.Length = 0
    End Function

    ''' <summary>The ink the item's glyph or caption is painted in.</summary>
    Private Function ScrimInk(item As ChromeItem) As Color
        Return If(item.IsPin, PinInk(item), ItemInk(item))
    End Function

    Private Function IsCoveredByInkChild(bounds As Rectangle) As Boolean
        For Each child As Control In Controls
            If child.Visible AndAlso TypeOf child Is IChromeInkSource AndAlso child.Bounds = bounds Then Return True
        Next
        Return False
    End Function

    Private Sub PaintItemFill(g As Graphics, item As ChromeItem)
        Dim r As Rectangle = item.Bounds
        Dim itemCorner As Integer = Px(ChromeMetrics.ItemCorner)

        If item.IsPin Then
            ' The pin in the panel's corner is an ambient, low-profile control:
            ' no bright accent fill at rest, only a small subtle hover/press cue.
            If item.HoverLevel <= 0.0F AndAlso item.PressLevel <= 0.0F Then Return
            Dim size As Integer = Math.Min(r.Width, Math.Min(r.Height, Px(ChromeMetrics.PinButtonSize)))
            Dim box As New Rectangle(r.X + (r.Width - size) \ 2, r.Y + (r.Height - size) \ 2, size, size)
            Dim pinFill As Color = chromeTheme.ItemHover
            If item.PressLevel > 0.0F Then
                pinFill = ChromeTheme.Blend(pinFill, chromeTheme.ItemPressed, item.PressLevel)
            End If
            pinFill = ChromeTheme.Blend(chromeTheme.PanelFill, pinFill, Math.Max(item.HoverLevel, item.PressLevel))
            Using path As GraphicsPath = RoundedRect(New RectangleF(box.X, box.Y, box.Width, box.Height), itemCorner)
                Using brush As New SolidBrush(pinFill)
                    g.FillPath(brush, path)
                End Using
            End Using
            Return
        End If

        Dim touched As Boolean
        Dim fill As Color = CurrentFill(item, touched)
        If touched Then
            Using path As GraphicsPath = RoundedRect(New RectangleF(r.X, r.Y, r.Width, r.Height), itemCorner)
                Using brush As New SolidBrush(fill)
                    g.FillPath(brush, path)
                End Using
            End Using
        End If
    End Sub

    ''' <summary>The fill an item wears right now (rest, hover, pressed, checked, destructive, blended by its
    ''' animation levels); the panel's own fill when the item has none. For the pin: its hover cue or the panel.</summary>
    Private Function CurrentFill(item As ChromeItem) As Color
        Dim touched As Boolean
        Return CurrentFill(item, touched)
    End Function

    Private Function CurrentFill(item As ChromeItem, ByRef touched As Boolean) As Color
        touched = False
        If item.IsPin Then
            If item.HoverLevel <= 0.0F AndAlso item.PressLevel <= 0.0F Then Return chromeTheme.PanelFill
            Dim pinFill As Color = chromeTheme.ItemHover
            If item.PressLevel > 0.0F Then pinFill = ChromeTheme.Blend(pinFill, chromeTheme.ItemPressed, item.PressLevel)
            touched = True
            Return ChromeTheme.Blend(chromeTheme.PanelFill, pinFill, Math.Max(item.HoverLevel, item.PressLevel))
        End If
        Dim rest As Color = chromeTheme.FillFor(item.Enabled, item.Checked, item.Destructive, False, False)
        Dim hot As Color = chromeTheme.FillFor(item.Enabled, item.Checked, item.Destructive, True, False)
        Dim down As Color = chromeTheme.FillFor(item.Enabled, item.Checked, item.Destructive, True, True)
        Dim fill As Color = If(rest.IsEmpty, chromeTheme.PanelFill, rest)
        touched = Not rest.IsEmpty
        If item.HoverLevel > 0.0F AndAlso Not hot.IsEmpty Then
            fill = ChromeTheme.Blend(fill, hot, item.HoverLevel) : touched = True
        End If
        If item.PressLevel > 0.0F AndAlso Not down.IsEmpty Then
            fill = ChromeTheme.Blend(fill, down, item.PressLevel) : touched = True
        End If
        Return fill
    End Function

    ''' <summary>The ink of an ordinary item: its state's ink, a status role, the move handle's quiet ink.</summary>
    Private Function ItemInk(item As ChromeItem) As Color
        Dim ink As Color = chromeTheme.InkFor(item.Enabled, item.Checked, item.Destructive, item.HoverLevel > 0.5F)
        ' A status line that carries a warning or an error is written in the theme's role colour, contrast-checked
        ' against the panel (124 UX-206, Q124-2); under high contrast the system pair is left alone.
        If item.Tone <> NotifyLevel.Info AndAlso item.Enabled AndAlso Not chromeTheme.IsHighContrast Then
            ' L0303 R-7: a theme from the panel colour model carries the role ink solved against the worst backdrop.
            Dim solvedTone As Color = chromeTheme.ToneInk(item.Tone)
            ink = If(solvedTone.IsEmpty, NotifyRules.InkOnSurface(item.Tone, chromeTheme.PanelFill, chromeTheme.Foreground), solvedTone)
        End If
        ' The move handle is an ambient control like the pin: it rests in the pin's quiet ink and warms to the foreground
        ' under the pointer. Under high contrast the system pair the ordinary button already wears is left alone.
        If item.IsPanelHandle AndAlso item.Enabled AndAlso Not chromeTheme.IsHighContrast Then
            Dim restInk As Color = chromeTheme.PinRestInk(False)
            ink = If(item.HoverLevel > 0.0F, ChromeTheme.Blend(restInk, chromeTheme.Foreground, item.HoverLevel), restInk)
        End If
        Return ink
    End Function

    ''' <summary>The corner pin's ink: quiet at rest, the foreground under the pointer; the system pair under high contrast.</summary>
    Private Function PinInk(item As ChromeItem) As Color
        If chromeTheme.IsHighContrast Then Return If(item.Checked, SystemColors.HighlightText, SystemColors.WindowText)
        Dim restInk As Color = chromeTheme.PinRestInk(item.Checked)
        Return If(item.HoverLevel > 0.0F, ChromeTheme.Blend(restInk, chromeTheme.Foreground, item.HoverLevel), restInk)
    End Function

    Private Sub PaintItemInk(g As Graphics, item As ChromeItem)
        Dim bounds As Rectangle = item.Bounds
        If item.IsSeparator Then
            PaintSeparator(g, bounds)
            Return
        End If
        ' What the glyph or caption is laid out in: the item, less the strip a menu button keeps for its chevron.
        Dim r As Rectangle = bounds
        Dim chevronRoom As Integer = If(ShowsMenuChevron(item), ChevronStrip(), 0)
        If chevronRoom > 0 AndAlso r.Width > chevronRoom Then r = New Rectangle(If(isRightToLeft, r.X + chevronRoom, r.X), r.Y, r.Width - chevronRoom, r.Height)
        Dim itemCorner As Integer = Px(ChromeMetrics.ItemCorner)
        Dim ink As Color = ItemInk(item)
        Dim drawn As Boolean = False
        ' An ink shape fills a toolbar button, and the glyph column of a menu row (the caption stands beside it).
        Dim shape As Rectangle = If(VerticalLayout, New Rectangle(If(isRightToLeft, r.Right - ItemHeight(), r.X), r.Y, ItemHeight(), r.Height), r)
        If item.IsPin Then
            PaintPin(g, item.Checked, r, PinInk(item), currentScale)
            drawn = True
        ElseIf item.CustomGlyph = ChromeCustomGlyph.OnTop Then
            PaintOnTop(g, item.Checked, shape, ink, currentScale)
            drawn = True
        ElseIf item.CustomGlyph = ChromeCustomGlyph.WindowMinimize Then
            PaintWindowMinimize(g, shape, ink, currentScale)
            drawn = True
        ElseIf item.CustomGlyph = ChromeCustomGlyph.WindowMaximize Then
            PaintWindowMaximize(g, shape, ink, currentScale, False)
            drawn = True
        ElseIf item.CustomGlyph = ChromeCustomGlyph.WindowRestore Then
            PaintWindowMaximize(g, shape, ink, currentScale, True)
            drawn = True
        ElseIf item.CustomGlyph = ChromeCustomGlyph.WindowClose Then
            PaintWindowClose(g, shape, ink, currentScale)
            drawn = True
        ElseIf item.Kind = ChromeItemKind.Toggle AndAlso item.GlyphId.Length = 0 AndAlso item.Caption.Length = 0 Then
            Dim side As Integer = Px(ChromeMetrics.GlyphSize)
            Dim box As New Rectangle(r.X + (r.Width - side) \ 2, r.Y + (r.Height - side) \ 2, side, side)
            Using pen As New Pen(ink, Math.Max(1, Px(ChromeMetrics.FocusRingWidth)))
                g.DrawRectangle(pen, box)
                If item.Checked Then
                    g.DrawLine(pen, box.Left, box.Top + side \ 2, box.Left + side \ 3, box.Bottom)
                    g.DrawLine(pen, box.Left + side \ 3, box.Bottom, box.Right, box.Top)
                End If
            End Using
            drawn = True
        End If
        If item.Image IsNot Nothing Then
            Dim size As Integer = Px(ChromeMetrics.GlyphSize)
            g.DrawImage(item.Image, New Rectangle(If(VerticalLayout, If(isRightToLeft, r.Right - ItemHeight(), r.Left) + (ItemHeight() - size) \ 2, r.X + (r.Width - size) \ 2), r.Y + (r.Height - size) \ 2, size, size))
            drawn = True
        End If
        If Not drawn AndAlso item.GlyphId.Length > 0 Then drawn = PaintGlyph(g, item, r, ink)
        If Not drawn AndAlso VerticalLayout AndAlso item.Checked Then
            PaintMenuCheckMark(g, r, ink, currentScale, ItemHeight(), isRightToLeft)
            drawn = True
        End If
        If VerticalLayout AndAlso (item.Hint.Length > 0 OrElse item.Chevron) Then r = PaintMenuRowTail(g, item, r, ink)
        If (VerticalLayout OrElse item.ShowCaptionWithGlyph) AndAlso drawn Then
            Dim glyphWidth As Integer = ItemHeight()
            Dim captionRect As New Rectangle(r.X + If(isRightToLeft, 0, glyphWidth), r.Y, Math.Max(0, r.Width - glyphWidth), r.Height)
            PaintCaption(g, item, captionRect, ink)
        ElseIf Not drawn AndAlso item.Caption.Length > 0 Then
            PaintCaption(g, item, r, ink)
        End If
        If chevronRoom > 0 Then PaintMarker(g, ChromeMetrics.MenuMarkerGlyph, New Rectangle(If(isRightToLeft, bounds.X, bounds.Right - chevronRoom), bounds.Y, chevronRoom, bounds.Height), ink, False, ChrW(&H25BE))

        ' A checked toggle says so without colour (BUTTONS 2.0 section 3 rule 5): exactly one mark, chosen by
        ' CheckedMarkFor - the bar in the item's own ink, the high-contrast frame, or the check box the item already is.
        Select Case CheckedMarkFor(item, chromeTheme.IsHighContrast)
            Case ChromeCheckedMark.Frame
                Using pen As New Pen(chromeTheme.Foreground, Math.Max(1, Px(ChromeMetrics.FocusRingWidth)))
                    Dim box As Rectangle = Rectangle.Inflate(r, -Px(ChromeMetrics.FocusRingInset), -Px(ChromeMetrics.FocusRingInset))
                    g.DrawRectangle(pen, box)
                End Using
            Case ChromeCheckedMark.Bar
                Dim bar As Rectangle = CheckedBarBounds(bounds, currentScale, VerticalLayout OrElse item.ShowCaptionWithGlyph, ItemHeight(), isRightToLeft)
                If Not bar.IsEmpty Then
                    Using brush As New SolidBrush(ink)
                        g.FillRectangle(brush, bar)
                    End Using
                End If
        End Select
        If item.SecondaryAction IsNot Nothing Then PaintSecondaryMark(g, bounds, ink, currentScale, isRightToLeft)
        If inKeyboardMode AndAlso item Is focusedItem Then
            Dim inset As Integer = Px(ChromeMetrics.FocusRingInset)
            Dim ring As Rectangle = Rectangle.Inflate(bounds, -inset + 1, -inset + 1)
            Dim ringWidth As Integer = Math.Max(1, Px(ChromeMetrics.FocusRingWidth))
            ' Two contours (UX-105 of 123): the foreground ink outside and the accent inside. A checked button
            ' (the slideshow, "on top") is filled with the accent and a bluish panel scheme is close to it, so
            ' a lone accent ring merged with the fill or the panel and the focus vanished; the ink contour
            ' always differs from both.
            Using outerPath As GraphicsPath = RoundedRect(New RectangleF(ring.X, ring.Y, ring.Width, ring.Height), itemCorner)
                Using pen As New Pen(chromeTheme.Foreground, ringWidth)
                    g.DrawPath(pen, outerPath)
                End Using
            End Using
            Dim innerRing As Rectangle = Rectangle.Inflate(ring, -ringWidth, -ringWidth)
            If innerRing.Width > 2 AndAlso innerRing.Height > 2 Then
                Using innerPath As GraphicsPath = RoundedRect(New RectangleF(innerRing.X, innerRing.Y, innerRing.Width, innerRing.Height), Math.Max(0, itemCorner - ringWidth))
                    Using pen As New Pen(chromeTheme.FocusRing, ringWidth)
                        g.DrawPath(pen, innerPath)
                    End Using
                End Using
            End If
        End If
    End Sub

    ''' <summary>Which non-colour mark a CHECKED toggle wears (BUTTONS 2.0 section 3 rule 5; 243 T-9). Pure. The corner pin keeps its
    ''' own picture (upright and filled against tilted and outlined) and, under high contrast, the frame it always had; a toggle
    ''' with neither glyph nor caption IS a check box, its tick is the mark (the high-contrast frame is not stacked on it); high
    ''' contrast keeps the system-colour frame (no accent fill there); every other toggle gets the bar. One mark per item.</summary>
    Friend Shared Function CheckedMarkFor(item As ChromeItem, highContrast As Boolean) As ChromeCheckedMark
        If item Is Nothing OrElse Not item.Checked OrElse item.Kind <> ChromeItemKind.Toggle Then Return ChromeCheckedMark.None
        ' The corner pin keeps what it had: its own picture, and under high contrast the frame.
        If item.IsPin Then Return If(highContrast, ChromeCheckedMark.Frame, ChromeCheckedMark.None)
        ' The same test PaintItemInk uses to draw the box and the tick.
        If item.GlyphId.Length = 0 AndAlso item.Caption.Length = 0 AndAlso item.CustomGlyph = ChromeCustomGlyph.None Then Return ChromeCheckedMark.OwnTick
        Return If(highContrast, ChromeCheckedMark.Frame, ChromeCheckedMark.Bar)
    End Function

    ''' <summary>Where the checked bar sits inside an item: along the bottom edge, clear of the focus contours, a glyph's width long,
    ''' centred on the item - or, in a menu row / an item that shows its caption beside the glyph, centred under the glyph column
    ''' (<paramref name="glyphColumn"/> wide, at the start side). A bottom bar, so the mark is the same under right-to-left reading in
    ''' a toolbar; it never leaves <paramref name="bounds"/>, so a state change moves nothing. Empty when the item is too small.</summary>
    Friend Shared Function CheckedBarBounds(bounds As Rectangle, scale As Single, startAligned As Boolean, glyphColumn As Integer,
                                            rightToLeft As Boolean) As Rectangle
        Dim thickness As Integer = Math.Max(1, UiScale.Px(ChromeMetrics.CheckedMarkThickness, scale))
        Dim inset As Integer = UiScale.Px(ChromeMetrics.CheckedMarkInset, scale)
        Dim edge As Integer = UiScale.Px(ChromeMetrics.FocusRingInset, scale)
        If bounds.Height < 2 * (inset + thickness) OrElse bounds.Width < 2 * edge + 1 Then Return Rectangle.Empty
        Dim length As Integer = Math.Min(UiScale.Px(ChromeMetrics.CheckedMarkLength, scale), bounds.Width - 2 * edge)
        Dim x As Integer
        If startAligned Then
            Dim column As Integer = Math.Max(length, Math.Min(glyphColumn, bounds.Width))
            Dim start As Integer = If(rightToLeft, bounds.Right - column, bounds.Left)
            x = start + (column - length) \ 2
        Else
            x = bounds.Left + (bounds.Width - length) \ 2
        End If
        Return New Rectangle(x, bounds.Bottom - inset - thickness, length, thickness)
    End Function

    ''' <summary>The check mark of a ticked menu row, centred in the row's leading glyph column in the item's own ink.</summary>
    Friend Shared Sub PaintMenuCheckMark(g As Graphics, r As Rectangle, ink As Color, scale As Single,
                                         glyphColumn As Integer, rightToLeft As Boolean)
        Dim side As Integer = UiScale.Px(ChromeMetrics.GlyphSize, scale)
        Dim unit As Single = side / 16.0F
        Dim column As Integer = Math.Max(side, Math.Min(glyphColumn, r.Width))
        Dim cx As Single = If(rightToLeft, r.Right - column / 2.0F, r.Left + column / 2.0F)
        Dim cy As Single = r.Y + r.Height / 2.0F
        Dim previousSmoothing As SmoothingMode = g.SmoothingMode
        g.SmoothingMode = SmoothingMode.AntiAlias
        Try
            Using pen As New Pen(ink, Math.Max(1.5F, 1.8F * unit)) With {
                .StartCap = LineCap.Round, .EndCap = LineCap.Round, .LineJoin = LineJoin.Round}
                g.DrawLines(pen, New PointF() {
                    New PointF(cx - 4.5F * unit, cy + 0.5F * unit),
                    New PointF(cx - 1.0F * unit, cy + 4.0F * unit),
                    New PointF(cx + 5.0F * unit, cy - 3.5F * unit)})
            End Using
        Finally
            g.SmoothingMode = previousSmoothing
        End Try
    End Sub

    ''' <summary>The corner tick of an item that answers a right click (125 UX-306). Shared with the path box,
    ''' whose element is covered by a control of its own.</summary>
    Friend Shared Sub PaintSecondaryMark(g As Graphics, r As Rectangle, ink As Color, scale As Single, rightToLeft As Boolean)
        Dim size As Integer = UiScale.Px(ChromeMetrics.SecondaryMarkSize, scale)
        Dim gap As Integer = UiScale.Px(ChromeMetrics.Gap, scale)
        Dim x As Integer = If(rightToLeft, r.Left + gap \ 2, r.Right - size - gap \ 2)
        Dim y As Integer = r.Bottom - size - gap \ 2
        Using pen As New Pen(ink, Math.Max(1.0F, scale))
            g.DrawLine(pen, x, y, x + size \ 2, y + size \ 2)
            g.DrawLine(pen, x + size \ 2, y + size \ 2, x + size, y)
        End Using
    End Sub

    ''' <summary>A catalog marker glyph (BUTTONS 2.0 section 2 rule 3: a menu's downward marker, a submenu row's
    ''' reading-direction chevron) centred in a strip, in one ink. Shared with the path box. False when the glyph
    ''' cannot be drawn, so the caller can fall back to a font character instead of leaving the marker out.</summary>
    Friend Shared Function PaintMarkerGlyph(g As Graphics, glyphId As String, area As Rectangle, ink As Color, sizePx As Integer, mirror As Boolean) As Boolean
        If area.Width <= 0 OrElse area.Height <= 0 OrElse sizePx <= 0 Then Return False
        Dim bitmap As Bitmap = Nothing
        Try
            bitmap = GlyphRenderer.Render(glyphId, sizePx, ink, AddressOf RuntimeBootstrap.OpenBundledAsset)
            Dim x As Integer = area.X + (area.Width - sizePx) \ 2
            Dim y As Integer = area.Y + (area.Height - sizePx) \ 2
            If mirror Then
                Dim state As GraphicsState = g.Save()
                g.TranslateTransform(x + sizePx, y)
                g.ScaleTransform(-1.0F, 1.0F)
                g.DrawImage(bitmap, 0, 0, sizePx, sizePx)
                g.Restore(state)
            Else
                g.DrawImage(bitmap, x, y, sizePx, sizePx)
            End If
            Return True
        Catch ex As Exception
            ' A marker that cannot be drawn must not take the panel down: the font character stands in.
            Debug.WriteLine("chrome marker " & glyphId & " failed: " & ex.Message)
            Return False
        Finally
            If bitmap IsNot Nothing Then bitmap.Dispose()
        End Try
    End Function

    ''' <summary>"Always on top" from lines: two stacked windows, the front one filled while the mode is on
    ''' and only outlined while it is off. The catalogue has no glyph for it yet (125 UX-311).</summary>
    Friend Shared Sub PaintOnTop(g As Graphics, onTop As Boolean, r As Rectangle, ink As Color, scale As Single)
        Dim side As Integer = UiScale.Px(ChromeMetrics.GlyphSize, scale)
        Dim unit As Single = side / 16.0F
        Dim cx As Single = r.X + r.Width / 2.0F
        Dim cy As Single = r.Y + r.Height / 2.0F
        Dim back As New RectangleF(cx - 7.0F * unit, cy - 7.0F * unit, 10.0F * unit, 9.0F * unit)
        Dim front As New RectangleF(cx - 3.0F * unit, cy - 2.0F * unit, 10.0F * unit, 9.0F * unit)
        Using pen As New Pen(ink, Math.Max(1.0F, 1.2F * unit))
            g.DrawRectangle(pen, back.X, back.Y, back.Width, back.Height)
            If onTop Then
                Using brush As New SolidBrush(ink)
                    g.FillRectangle(brush, front)
                End Using
            Else
                g.DrawRectangle(pen, front.X, front.Y, front.Width, front.Height)
            End If
        End Using
    End Sub

    ''' <summary>The caption row's commands, drawn from lines like <see cref="PaintOnTop"/> (the catalogue
    ''' has no glyphs for them yet, 188 §5). They mean the physical window, so nothing here mirrors.</summary>
    Friend Shared Sub PaintWindowMinimize(g As Graphics, r As Rectangle, ink As Color, scale As Single)
        Dim side As Integer = UiScale.Px(ChromeMetrics.GlyphSize, scale)
        Dim unit As Single = side / 16.0F
        Dim cx As Single = r.X + r.Width / 2.0F
        Dim cy As Single = r.Y + r.Height / 2.0F
        Using pen As New Pen(ink, Math.Max(1.0F, 1.4F * unit))
            g.DrawLine(pen, cx - 5.0F * unit, cy + 4.0F * unit, cx + 5.0F * unit, cy + 4.0F * unit)
        End Using
    End Sub

    ''' <summary>Maximize: one square. <paramref name="restored"/> draws the restore pair instead -
    ''' the front square outlined in full, the back one as its top and right edges, so the pair reads
    ''' without any occlusion fill (188 §5).</summary>
    Friend Shared Sub PaintWindowMaximize(g As Graphics, r As Rectangle, ink As Color, scale As Single, restored As Boolean)
        Dim side As Integer = UiScale.Px(ChromeMetrics.GlyphSize, scale)
        Dim unit As Single = side / 16.0F
        Dim cx As Single = r.X + r.Width / 2.0F
        Dim cy As Single = r.Y + r.Height / 2.0F
        Using pen As New Pen(ink, Math.Max(1.0F, 1.2F * unit))
            If Not restored Then
                g.DrawRectangle(pen, cx - 5.0F * unit, cy - 5.0F * unit, 10.0F * unit, 10.0F * unit)
                Return
            End If
            Dim backX As Single = cx - 3.0F * unit
            Dim backY As Single = cy - 6.0F * unit
            Dim backRight As Single = cx + 5.0F * unit
            Dim backBottom As Single = cy + 2.0F * unit
            g.DrawLine(pen, backX, backY, backRight, backY)
            g.DrawLine(pen, backRight, backY, backRight, backBottom)
            g.DrawRectangle(pen, cx - 5.0F * unit, cy - 4.0F * unit, 8.0F * unit, 8.0F * unit)
        End Using
    End Sub

    ''' <summary>Close: the diagonal cross.</summary>
    Friend Shared Sub PaintWindowClose(g As Graphics, r As Rectangle, ink As Color, scale As Single)
        Dim side As Integer = UiScale.Px(ChromeMetrics.GlyphSize, scale)
        Dim unit As Single = side / 16.0F
        Dim cx As Single = r.X + r.Width / 2.0F
        Dim cy As Single = r.Y + r.Height / 2.0F
        Using pen As New Pen(ink, Math.Max(1.0F, 1.4F * unit))
            g.DrawLine(pen, cx - 4.5F * unit, cy - 4.5F * unit, cx + 4.5F * unit, cy + 4.5F * unit)
            g.DrawLine(pen, cx + 4.5F * unit, cy - 4.5F * unit, cx - 4.5F * unit, cy + 4.5F * unit)
        End Using
    End Sub

    Private Sub PaintSeparator(g As Graphics, r As Rectangle)
        Dim inset As Integer = Px(ChromeMetrics.CaptionPadding)
        Dim y As Integer = r.Y + r.Height \ 2
        Using pen As New Pen(chromeTheme.Hairline, 1.0F)
            g.DrawLine(pen, r.Left + inset, y, r.Right - inset, y)
        End Using
    End Sub

    ''' <summary>A menu button's downward marker or a submenu row's chevron: the catalog glyph, and only when it cannot be
    ''' drawn the font character <paramref name="fallback"/> (BUTTONS 2.0 section 2 rule 3; 279 T-3).</summary>
    Private Sub PaintMarker(g As Graphics, glyphId As String, area As Rectangle, ink As Color, mirror As Boolean, fallback As Char)
        If Not PaintMarkerGlyph(g, glyphId, area, ink, Px(ChromeMetrics.GlyphSize), mirror) Then PaintAccessory(g, fallback, area, ink)
    End Sub

    ''' <summary>A small symbol in the symbol font, centred in a strip: the scroll cue of a long menu, and the
    ''' stand-in of a marker glyph that cannot be drawn.</summary>
    Private Sub PaintAccessory(g As Graphics, symbol As Char, area As Rectangle, ink As Color)
        Dim font As Font = If(symbolFont, textFont)
        If font Is Nothing OrElse area.Width <= 0 Then Return
        If inkPainting Then
            DrawCaptionWithAlpha(g, symbol.ToString(), font, area, ink, True, False)
        Else
            TextRenderer.DrawText(g, symbol.ToString(), font, area, ink, TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix)
        End If
    End Sub

    ''' <summary>Paints a menu row's key hint (dimmed) and its submenu arrow at the end of the row, and returns
    ''' the part of the row left for the caption.</summary>
    Private Function PaintMenuRowTail(g As Graphics, item As ChromeItem, r As Rectangle, ink As Color) As Rectangle
        Dim font As Font = FontFor(item)
        Dim pad As Integer = Px(ChromeMetrics.CaptionPadding)
        Dim remaining As Rectangle = r
        If item.Chevron Then
            Dim strip As Integer = ChevronStrip()
            Dim arrow As Char = If(isRightToLeft, ChrW(&H25C2), ChrW(&H25B8))
            PaintMarker(g, ChromeMetrics.SubmenuMarkerGlyph, New Rectangle(If(isRightToLeft, r.Left, r.Right - strip), r.Y, strip, r.Height), ink, isRightToLeft, arrow)
            remaining = New Rectangle(If(isRightToLeft, r.X + strip, r.X), r.Y, Math.Max(0, r.Width - strip), r.Height)
        End If
        If item.Hint.Length > 0 AndAlso font IsNot Nothing Then
            Dim hintWidth As Integer = TextRenderer.MeasureText(item.Hint, font, New Size(Integer.MaxValue, Integer.MaxValue),
                TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix).Width
            Dim hintInk As Color = If(item.Enabled, ChromeTheme.Blend(If(item.Destructive, chromeTheme.DestructiveForeground, chromeTheme.Foreground), chromeTheme.PanelFill, 0.45F), ink)
            Dim hintRect As New Rectangle(If(isRightToLeft, remaining.Left + pad, remaining.Right - pad - hintWidth), r.Y, hintWidth, r.Height)
            If inkPainting Then
                DrawCaptionWithAlpha(g, item.Hint, font, hintRect, hintInk, False, False)
            Else
                TextRenderer.DrawText(g, item.Hint, font, hintRect, hintInk, TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix Or TextFormatFlags.SingleLine)
            End If
            remaining = New Rectangle(If(isRightToLeft, remaining.X + hintWidth + 2 * pad, remaining.X), remaining.Y, Math.Max(0, remaining.Width - hintWidth - 2 * pad), remaining.Height)
        End If
        Return remaining
    End Function

    ''' <summary>The catalog's push-pin, in the item's ink, centred in <paramref name="r"/>: the filled
    ''' <c>action.pin</c> while the panel is pinned and its outlined state variant <c>action.pin--off</c>
    ''' while it is free (ICON-SET: "an outlined pin means it is not pinned"). Upright in both states: the
    ''' line-drawn pin this replaced was tilted 45 degrees while free, which on a small button is the very
    ''' picture of the edit pencil beside it on the recipients table's header. Shared so the recipients
    ''' overlay's own pin button draws the very same glyph.</summary>
    Friend Shared Sub PaintPin(g As Graphics, pinned As Boolean, r As Rectangle, ink As Color, scale As Single)
        Dim size As Integer = Math.Max(8, UiScale.Px(ChromeMetrics.PinGlyphSize, scale))
        Dim glyphId As String = If(pinned, "action.pin", "action.pin--off")
        Try
            Using glyph As Bitmap = GlyphRenderer.Render(glyphId, size, ink, AddressOf RuntimeBootstrap.OpenBundledAsset)
                Dim x As Integer = r.X + (r.Width - size) \ 2
                Dim y As Integer = r.Y + (r.Height - size) \ 2
                g.DrawImage(glyph, New Rectangle(x, y, size, size), 0, 0, glyph.Width, glyph.Height, GraphicsUnit.Pixel)
            End Using
        Catch ex As Exception
            ' A glyph that cannot be drawn must not take the panel down; the button simply paints nothing.
            Debug.WriteLine("w2600: chrome glyph " & glyphId & " failed: " & ex.Message)
        End Try
    End Sub

    Private Function PaintGlyph(g As Graphics, item As ChromeItem, r As Rectangle, ink As Color) As Boolean
        Dim size As Integer = Px(ChromeMetrics.GlyphSize)
        Dim bitmap As Bitmap = Nothing
        Try
            bitmap = GlyphRenderer.Render(item.GlyphId, size, ink, AddressOf RuntimeBootstrap.OpenBundledAsset)
            Dim x As Integer = If(VerticalLayout OrElse item.ShowCaptionWithGlyph, If(isRightToLeft, r.Right - ItemHeight(), r.Left) + (ItemHeight() - size) \ 2, r.X + (r.Width - size) \ 2)
            Dim y As Integer = r.Y + (r.Height - size) \ 2
            If item.MirrorInRtl AndAlso isRightToLeft Then
                ' "Back" and "forward" follow the reading direction; every other glyph is left alone.
                Dim state As GraphicsState = g.Save()
                g.TranslateTransform(x + size, y)
                g.ScaleTransform(-1.0F, 1.0F)
                g.DrawImage(bitmap, 0, 0, size, size)
                g.Restore(state)
            Else
                g.DrawImage(bitmap, x, y, size, size)
            End If
            Return True
        Catch ex As Exception
            ' A glyph that cannot be drawn must not take the panel down: the caption stands in.
            Debug.WriteLine("w2600: chrome glyph " & item.GlyphId & " failed: " & ex.Message)
            Return False
        Finally
            If bitmap IsNot Nothing Then bitmap.Dispose()
        End Try
    End Function

    Private Sub PaintCaption(g As Graphics, item As ChromeItem, r As Rectangle, ink As Color)
        Dim font As Font = FontFor(item)
        If font Is Nothing Then Return
        Dim isLeftAligned As Boolean = item.AlignLeft OrElse VerticalLayout OrElse item.ShowCaptionWithGlyph
        Dim flags As TextFormatFlags = TextFormatFlags.VerticalCenter Or
                                       TextFormatFlags.NoPrefix Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or
                                       TextFormatFlags.NoPadding
        If isLeftAligned Then
            flags = flags Or If(isRightToLeft, TextFormatFlags.Right, TextFormatFlags.Left)
        Else
            flags = flags Or TextFormatFlags.HorizontalCenter
        End If
        If isRightToLeft AndAlso Not item.CaptionIsSymbol Then flags = flags Or TextFormatFlags.RightToLeft

        Dim textRect As Rectangle = r
        If item.AlignLeft AndAlso Not item.ShowCaptionWithGlyph Then
            Dim hPad As Integer = Px(ChromeMetrics.CaptionPadding)
            textRect = New Rectangle(r.X + hPad, r.Y, Math.Max(0, r.Width - 2 * hPad), r.Height)
        End If

        If inkPainting Then
            DrawCaptionWithAlpha(g, item.Caption, font, textRect, ink, (flags And TextFormatFlags.HorizontalCenter) <> 0,
                                 (flags And TextFormatFlags.RightToLeft) <> 0)
            Return
        End If
        TextRenderer.DrawText(g, item.Caption, font, textRect, ink, flags)
    End Sub

    ''' <summary>The caption on a transparent surface: GDI text (TextRenderer) leaves the alpha channel
    ''' empty, so it would vanish there. Same placement as the ordinary paint - centred, or on the
    ''' start edge in the reading direction; one line, ellipsis at the end, no prefix, no padding.</summary>
    Private Sub DrawCaptionWithAlpha(g As Graphics, text As String, font As Font, r As Rectangle, ink As Color,
                                     centered As Boolean, readsRightToLeft As Boolean)
        Using format As New StringFormat(StringFormat.GenericTypographic)
            format.FormatFlags = StringFormatFlags.NoWrap Or StringFormatFlags.LineLimit
            If readsRightToLeft Then format.FormatFlags = format.FormatFlags Or StringFormatFlags.DirectionRightToLeft
            format.Trimming = StringTrimming.EllipsisCharacter
            format.HotkeyPrefix = Drawing.Text.HotkeyPrefix.None
            format.LineAlignment = StringAlignment.Center
            ' In a right-to-left StringFormat "near" is the right edge; the ordinary paint puts a
            ' start-aligned caption on the right in a right-to-left panel and on the left otherwise.
            If centered Then
                format.Alignment = StringAlignment.Center
            ElseIf isRightToLeft Then
                format.Alignment = If(readsRightToLeft, StringAlignment.Near, StringAlignment.Far)
            Else
                format.Alignment = StringAlignment.Near
            End If
            Using brush As New SolidBrush(ink)
                g.DrawString(text, font, brush, New RectangleF(r.X, r.Y, r.Width, r.Height), format)
            End Using
        End Using
    End Sub

    Friend Shared Function RoundedRect(r As RectangleF, radius As Integer) As GraphicsPath
        Dim path As New GraphicsPath()
        Dim d As Single = Math.Min(radius * 2.0F, Math.Min(r.Width, r.Height))
        If d <= 0.0F Then
            path.AddRectangle(r)
            Return path
        End If
        path.AddArc(r.X, r.Y, d, d, 180, 90)
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90)
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90)
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90)
        path.CloseFigure()
        Return path
    End Function

    ' --- pointer ----------------------------------------------------------------------------

    Public Function HitTest(point As Point) As ChromeItem
        For Each item As ChromeItem In itemList
            If item.Visible AndAlso Not item.IsSeparator AndAlso Not item.Bounds.IsEmpty AndAlso item.Bounds.Contains(point) Then Return item
        Next
        Return Nothing
    End Function

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        ' While the move handle is held the pointer belongs to the drag: no hover, no tooltip, and the panel moves under it.
        If handlePressActive Then
            TrackHandleDrag()
            Return
        End If
        Dim item As ChromeItem = HitTest(e.Location)
        ' A move grip is empty panel (188): it drags on press, but shows no hover fill and no tooltip.
        If item IsNot Nothing AndAlso item.IsMoveGrip Then item = Nothing
        SetHot(If(item IsNot Nothing AndAlso item.Enabled, item, Nothing))
        ' Disabled actions still explain their purpose, without a hover animation.
        UpdateTip(item)
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        If pressedItem Is Nothing Then SetHot(Nothing)
    End Sub

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        MyBase.OnMouseDown(e)
        If e.Button <> MouseButtons.Left Then Return
        Dim item As ChromeItem = HitTest(e.Location)
        ' The move handle (L0281): the press is the start of a gesture the owner finishes - capture, no action, and it is
        ' not a move-grip press (that drags the WINDOW). The host is not activated: this surface is not selectable and the
        ' ChromeHost answers WM_MOUSEACTIVATE with MA_NOACTIVATE, exactly as for any other item.
        If item IsNot Nothing AndAlso item.IsPanelHandle Then
            BeginHandlePress(item)
            Return
        End If
        ' A press on the free background or on a move-grip slot belongs to the panel's owner -
        ' the window drag (188 §5): no capture, no press level, no action, and the second press
        ' of a double click is told apart by the shared rule.
        If item Is Nothing OrElse item.IsMoveGrip Then
            NoteMoveGripPress()
            Return
        End If
        If Not item.Enabled Then Return
        pressedItem = item
        holdElapsed = 0
        holdInvoked = False
        ' A slow mouse click is not a different command (125 UX-307): the long press is for touch and pen.
        holdArmed = ChromeMenuRules.IsTouchOrPenExtraInfo(If(PressExtraInfo Is Nothing, GetMessageExtraInfo().ToInt64(), PressExtraInfo.Invoke()))
        item.IsPressed = True
        Capture = True
        RefreshLevels()
    End Sub

    ''' <summary>One press meant for the owner's move grip: a plain press or, within the system's
    ''' double-click time and rectangle of the previous one, the double click.</summary>
    Private Sub NoteMoveGripPress()
        Dim nowTick As Integer = Environment.TickCount
        Dim nowScreen As Point = Cursor.Position
        Dim isDoubleClick As Boolean = ChromeMenuRules.IsDoubleClickPress(
            lastMovePressTick, nowTick, nowScreen.X - lastMovePressScreen.X, nowScreen.Y - lastMovePressScreen.Y)
        lastMovePressTick = nowTick
        lastMovePressScreen = nowScreen
        If isDoubleClick Then
            RaiseEvent MoveGripDoubleClick(Me, EventArgs.Empty)
        Else
            RaiseEvent MoveGripPress(Me, EventArgs.Empty)
        End If
    End Sub

    ' --- the move handle's pointer gesture (L0281 T-3a) --------------------------------------------------------

    Private Function PointerScreen() As Point
        Return If(PointerScreenPosition Is Nothing, Cursor.Position, PointerScreenPosition.Invoke())
    End Function

    ''' <summary>True when the pointer has left the rectangle of the system drag size (<see cref="SystemInformation.DragSize"/>)
    ''' centred on the press point - Windows' own rule for "this press became a drag", so the travel is half the size on
    ''' each side. Pure.</summary>
    Friend Shared Function ExceedsDragSize(pressed As Point, current As Point, dragSize As Size) As Boolean
        Return Math.Abs(current.X - pressed.X) > dragSize.Width \ 2 OrElse Math.Abs(current.Y - pressed.Y) > dragSize.Height \ 2
    End Function

    Private Sub BeginHandlePress(item As ChromeItem)
        If Not item.Enabled Then Return
        EndPanelMoveMode()
        pressedItem = item
        holdElapsed = 0
        holdInvoked = False
        holdArmed = False
        item.IsPressed = True
        handlePressActive = True
        handleDragging = False
        handlePressScreen = PointerScreen()
        Capture = True
        RefreshLevels()
        RaiseEvent PanelHandlePress(Me, New PanelHandleEventArgs(handlePressScreen))
    End Sub

    Private Sub TrackHandleDrag()
        Dim here As Point = PointerScreen()
        If Not handleDragging Then
            If Not ExceedsDragSize(handlePressScreen, here, SystemInformation.DragSize) Then Return
            handleDragging = True
            UpdateTip(Nothing)
        End If
        RaiseEvent PanelHandleDrag(Me, New PanelHandleEventArgs(here))
    End Sub

    ''' <summary>The button went up on the handle: the end of a drag, or - the pointer never travelled - a click.</summary>
    Private Sub FinishHandleGesture(dragged As Boolean)
        If panelHandleButton IsNot Nothing Then panelHandleButton.IsPressed = False
        If dragged Then
            RaiseEvent PanelHandleRelease(Me, New PanelHandleEventArgs(PointerScreen()))
        Else
            RaiseEvent PanelHandleClick(Me, New PanelHandleEventArgs(PointerScreen()))
        End If
    End Sub

    Private Sub RaisePanelHandleClick()
        RaiseEvent PanelHandleClick(Me, New PanelHandleEventArgs(PointerScreen()))
    End Sub

    ''' <summary>Forgets a handle press that is running (the handle was replaced under it).</summary>
    Private Sub ClearHandlePress()
        handlePressActive = False
        handleDragging = False
        If panelHandleButton IsNot Nothing Then panelHandleButton.IsPressed = False
    End Sub

    ''' <summary>The capture went elsewhere while the handle was held (a dialog, Alt+Tab, the host hidden): the gesture
    ''' ends here. A drag in progress is reported as a release flagged <see cref="PanelHandleEventArgs.Canceled"/>, so the
    ''' owner can finish its move; a press that never became a drag just ends, with no click.</summary>
    Protected Overrides Sub OnMouseCaptureChanged(e As EventArgs)
        MyBase.OnMouseCaptureChanged(e)
        If Not handlePressActive OrElse Capture Then Return
        Dim dragged As Boolean = handleDragging
        handlePressActive = False
        handleDragging = False
        pressedItem = Nothing
        If panelHandleButton IsNot Nothing Then panelHandleButton.IsPressed = False
        RefreshLevels()
        If dragged Then RaiseEvent PanelHandleRelease(Me, New PanelHandleEventArgs(PointerScreen(), canceled:=True))
    End Sub

    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        MyBase.OnMouseUp(e)
        Dim item As ChromeItem = HitTest(e.Location)

        If e.Button = MouseButtons.Left Then
            Dim pressed As ChromeItem = pressedItem
            pressedItem = Nothing
            ' The handle gesture ends BEFORE the capture goes, so the capture-lost notification below finds nothing to cancel.
            Dim handleGesture As Boolean = handlePressActive
            Dim handleDragged As Boolean = handleDragging
            handlePressActive = False
            handleDragging = False
            Capture = False
            If pressed IsNot Nothing Then pressed.IsPressed = False
            RefreshLevels()
            If handleGesture Then
                FinishHandleGesture(handleDragged)
            ElseIf Not holdInvoked AndAlso pressed IsNot Nothing AndAlso pressed Is item AndAlso pressed.Enabled Then
                ' A press that slid off the item is not a click, exactly like a Button.
                RunAction(pressed, pressed.Action)
            End If
        ElseIf e.Button = MouseButtons.Right Then
            If item IsNot Nothing AndAlso item.Enabled AndAlso item.SecondaryAction IsNot Nothing Then RunAction(item, item.SecondaryAction)
        End If

        ' After the press the pointer may no longer be over anything (the action moved the panel).
        ' The action may also have disposed this very surface (closing its panel) - then there
        ' is nothing left to update, and PointToClient would throw ObjectDisposedException
        ' into the user's face as an "Internal error" line.
        If pressedItem Is Nothing AndAlso Not IsDisposed Then
            Dim under As ChromeItem = HitTest(PointToClient(Cursor.Position))
            SetHot(If(under IsNot Nothing AndAlso under.Enabled, under, Nothing))
            UpdateTip(under)
        End If
    End Sub

    Private Sub RunAction(item As ChromeItem, act As Action)
        If act Is Nothing Then Return
        Try
            If ActionGate IsNot Nothing AndAlso Not ActionGate(item, act) Then Return
            act()
        Catch ex As Exception
            AppFileLogger.LogException("Chrome item " & item.Id, ex)
        End Try
        ' A menu button whose action left a popup on screen is expanded until that popup goes.
        If item.Kind = ChromeItemKind.MenuButton AndAlso Not VerticalLayout AndAlso ChromeMenu.PopupVisible Then NoteMenuOpened(item)
        RaiseEvent ItemInvoked(Me, item)
    End Sub

    Private Sub NoteMenuOpened(item As ChromeItem)
        If IsDisposed Then Return
        If menuOwner Is Nothing Then AddHandler ChromeMenu.PopupVisibilityChanged, AddressOf PopupVisibilityChanged
        menuOwner = item
        ReportAccessibleStateChanges()
    End Sub

    Private Sub PopupVisibilityChanged()
        If menuOwner Is Nothing OrElse ChromeMenu.PopupVisible Then Return
        ReleaseMenuOwner()
    End Sub

    Private Sub ReleaseMenuOwner()
        If menuOwner Is Nothing Then Return
        RemoveHandler ChromeMenu.PopupVisibilityChanged, AddressOf PopupVisibilityChanged
        menuOwner = Nothing
        If Not IsDisposed Then ReportAccessibleStateChanges()
    End Sub

    ''' <summary>True while the popup this menu button opened is on screen.</summary>
    Friend Function IsMenuOpenFor(item As ChromeItem) As Boolean
        Return menuOwner IsNot Nothing AndAlso ReferenceEquals(menuOwner, item) AndAlso ChromeMenu.PopupVisible
    End Function

    ''' <summary>Tells screen readers about every item whose checked / expanded / unavailable state changed since they last
    ''' looked. Only items a client has already asked about are examined, so a surface nobody inspects pays nothing.</summary>
    Friend Sub ReportAccessibleStateChanges()
        If accessibleChildren.Count = 0 OrElse Not IsHandleCreated Then Return
        Dim visible As List(Of ChromeItem) = AccessibleItems()
        For index As Integer = 0 To visible.Count - 1
            Dim known As ItemAccessibleObject = Nothing
            If accessibleChildren.TryGetValue(visible(index), known) AndAlso known.TakeStateChange() Then
                AccessibilityNotifyClients(AccessibleEvents.StateChange, index)
            End If
        Next
    End Sub

    Private Sub SetHot(item As ChromeItem)
        If item Is hotItem Then Return
        If hotItem IsNot Nothing Then hotItem.IsHot = False
        hotItem = item
        If hotItem IsNot Nothing Then hotItem.IsHot = True
        RefreshLevels()
        UpdateTip(item)
    End Sub

    Private Sub UpdateTip(item As ChromeItem)
        Dim text As String = If(item Is Nothing, "", item.Tooltip)
        If text = shownTip Then Return
        shownTip = text
        ' The one ToolTip keeps showing its old text while the pointer moves between two items: hide it, so
        ' the next one is raised with the new words (125 UX-313f).
        toolTip.Hide(Me)
        toolTip.SetToolTip(Me, text)
    End Sub

    ' --- easing -----------------------------------------------------------------------------

    ''' <summary>True while any item's hover or press level has not reached its target.</summary>
    Public ReadOnly Property NeedsAnimation As Boolean
        Get
            If pressedItem IsNot Nothing AndAlso pressedItem.SecondaryAction IsNot Nothing AndAlso holdArmed AndAlso Not holdInvoked Then Return True
            For Each item As ChromeItem In itemList
                If item.HoverLevel <> HoverTarget(item) OrElse item.PressLevel <> PressTarget(item) Then Return True
            Next
            Return False
        End Get
    End Property

    Private Shared Function HoverTarget(item As ChromeItem) As Single
        Return If(item.IsHot OrElse item.IsPressed, 1.0F, 0.0F)
    End Function

    Private Shared Function PressTarget(item As ChromeItem) As Single
        Return If(item.IsPressed, 1.0F, 0.0F)
    End Function

    Private Sub RefreshLevels()
        If Not animated Then SettleLevels()
        Invalidate()
    End Sub

    Private Sub SettleLevels()
        For Each item As ChromeItem In itemList
            item.HoverLevel = HoverTarget(item)
            item.PressLevel = PressTarget(item)
        Next
        Invalidate()
    End Sub

    ''' <summary>One step of the ease: every level moves toward its target by elapsed / ease time.</summary>
    Public Sub Animate(elapsedMilliseconds As Integer)
        If pressedItem IsNot Nothing AndAlso pressedItem.SecondaryAction IsNot Nothing AndAlso holdArmed AndAlso Not holdInvoked Then
            holdElapsed += Math.Max(0, elapsedMilliseconds)
            If holdElapsed >= ChromeMetrics.HoldMilliseconds Then
                holdInvoked = True
                Dim source As ChromeItem = pressedItem
                RunAction(source, source.SecondaryAction)
            End If
        End If
        If Not animated Then
            SettleLevels()
            Return
        End If
        Dim stepSize As Single = Math.Max(0.0F, elapsedMilliseconds) / CSng(ChromeMetrics.PressEaseMilliseconds)
        For Each item As ChromeItem In itemList
            item.HoverLevel = Approach(item.HoverLevel, HoverTarget(item), stepSize)
            item.PressLevel = Approach(item.PressLevel, PressTarget(item), stepSize)
        Next
        Invalidate()
    End Sub

    Private Shared Function Approach(current As Single, target As Single, stepSize As Single) As Single
        If current < target Then Return Math.Min(target, current + stepSize)
        If current > target Then Return Math.Max(target, current - stepSize)
        Return current
    End Function

    ' --- the keyboard (focus mode, 002 section 5) ------------------------------------------------

    Private Function IsReachable(item As ChromeItem) As Boolean
        Return item.Kind <> ChromeItemKind.Text AndAlso Not item.IsSeparator AndAlso item.Visible AndAlso item.Enabled AndAlso Not item.Bounds.IsEmpty
    End Function

    ''' <summary>Puts the focus ring on the first (or last) reachable item. False when there is none.</summary>
    Public Function EnterKeyboardMode(Optional last As Boolean = False) As Boolean
        EndPanelMoveMode()
        inKeyboardMode = True
        focusedItem = Nothing
        Dim found As Boolean = If(last, MoveFocus(False), MoveFocus(True))
        Invalidate()
        Return found
    End Function

    Public Sub LeaveKeyboardMode()
        EndPanelMoveMode()
        inKeyboardMode = False
        focusedItem = Nothing
        Invalidate()
    End Sub

    ''' <summary>The item that has the keyboard ring now, or Nothing (no ring, or none put on an item yet).</summary>
    Public ReadOnly Property FocusedRow As ChromeItem
        Get
            Return If(inKeyboardMode, focusedItem, Nothing)
        End Get
    End Property

    Public ReadOnly Property HasFocusedItem As Boolean
        Get
            Return inKeyboardMode AndAlso focusedItem IsNot Nothing
        End Get
    End Property

    ''' <summary>Puts the keyboard ring on one given item (type-ahead in a menu).</summary>
    Public Sub FocusItem(item As ChromeItem)
        If item Is Nothing OrElse Not IsReachable(item) Then Return
        EndPanelMoveMode()
        inKeyboardMode = True
        focusedItem = item
        Invalidate()
        NotifyFocusChanged(item)
    End Sub

    ''' <summary>Moves the ring to the next or previous reachable item in reading order. False when it
    ''' would leave the panel (the controller then moves on to the next panel, or wraps).</summary>
    Public Function MoveFocus(forward As Boolean) As Boolean
        Dim index As Integer = If(focusedItem Is Nothing, If(forward, -1, itemList.Count), itemList.IndexOf(focusedItem))
        Dim stepBy As Integer = If(forward, 1, -1)
        Dim i As Integer = index + stepBy
        While i >= 0 AndAlso i < itemList.Count
            If IsReachable(itemList(i)) Then
                EndPanelMoveMode()
                focusedItem = itemList(i)
                Invalidate()
                NotifyFocusChanged(focusedItem)
                Return True
            End If
            i += stepBy
        End While
        Return False
    End Function

    ''' <summary>Runs the focused item's action. False when nothing is focused.</summary>
    Public Function ActivateFocused() As Boolean
        If focusedItem Is Nothing OrElse Not focusedItem.Enabled Then Return False
        ' The move handle has no action: Enter / Space on it toggles the keyboard move mode (L0281 T-3a, section 3.6).
        If focusedItem.IsPanelHandle Then
            SetPanelMoveMode(Not panelMoveMode)
            Return True
        End If
        RunAction(focusedItem, focusedItem.Action)
        Return True
    End Function

    ' --- the keyboard move mode of the move handle (L0281 T-3a, section 3.6 / Q281-5) --------------------------

    ''' <summary>True while the move handle is in its keyboard move mode: the arrow keys move the panel instead of stepping
    ''' the ring, and Enter, Space or Escape ends it. Left whenever the ring moves off the handle or leaves the panel.</summary>
    Public ReadOnly Property IsPanelMoveMode As Boolean
        Get
            Return panelMoveMode
        End Get
    End Property

    ''' <summary>How far one arrow press moves the panel in the keyboard move mode: one minimum hit target, in pixels.</summary>
    Public Function PanelMoveStepPixels() As Integer
        Return MinTargetPx()
    End Function

    ''' <summary>The key routing of the move handle, for the owner to call BEFORE it steps the ring (this surface cannot see
    ''' the keyboard: it is never selectable). With the handle focused in the ring, Enter or Space enters the move mode;
    ''' in it, an arrow raises <see cref="PanelHandleKeyMove"/> (Shift: <see cref="PanelMoveBigSteps"/> steps) and Enter,
    ''' Space or Escape leaves it. True = the key was the handle's and goes no further. Every other key, a Ctrl or Alt
    ''' chord and any key while the handle is not the focused item answer False.</summary>
    Public Function HandlePanelMoveKey(keyData As Keys) As Boolean
        If panelHandleButton Is Nothing OrElse Not inKeyboardMode Then Return False
        Dim code As Keys = keyData And Keys.KeyCode
        Dim modifiers As Keys = keyData And Keys.Modifiers
        If (modifiers And (Keys.Control Or Keys.Alt)) <> Keys.None Then Return False
        If Not ReferenceEquals(focusedItem, panelHandleButton) Then
            EndPanelMoveMode()
            Return False
        End If
        If Not panelMoveMode Then
            If modifiers = Keys.None AndAlso (code = Keys.Enter OrElse code = Keys.Space) AndAlso panelHandleButton.Enabled Then
                SetPanelMoveMode(True)
                Return True
            End If
            Return False
        End If
        Dim stepsX As Integer
        Dim stepsY As Integer
        If PanelKeySteps(code, (modifiers And Keys.Shift) = Keys.Shift, stepsX, stepsY) Then
            RaiseEvent PanelHandleKeyMove(Me, New PanelHandleEventArgs(Point.Empty, stepsX, stepsY))
            Return True
        End If
        If code = Keys.Enter OrElse code = Keys.Space OrElse code = Keys.Escape Then
            SetPanelMoveMode(False)
            Return True
        End If
        Return False
    End Function

    ''' <summary>An arrow key as steps of the keyboard move mode: Left / Right are -1 / +1 on X, Up / Down are -1 / +1 on Y,
    ''' each times <see cref="PanelMoveBigSteps"/> when <paramref name="bigStep"/> is set (Shift). Physical directions: a
    ''' place does not mirror with the reading direction. False (both zero) for any other key. Pure.</summary>
    Friend Shared Function PanelKeySteps(code As Keys, bigStep As Boolean, ByRef stepsX As Integer, ByRef stepsY As Integer) As Boolean
        Dim count As Integer = If(bigStep, PanelMoveBigSteps, 1)
        stepsX = 0
        stepsY = 0
        Select Case code
            Case Keys.Left : stepsX = -count
            Case Keys.Right : stepsX = count
            Case Keys.Up : stepsY = -count
            Case Keys.Down : stepsY = count
            Case Else : Return False
        End Select
        Return True
    End Function

    ''' <summary>The catalog glyph of the move handle (<c>action.reorder</c>, "Drag to reorder": two bars).</summary>
    Friend Const PanelHandleGlyphId As String = "action.reorder"

    ''' <summary>A ready move-handle item for the panel called <paramref name="panelName"/>: the catalog glyph, the
    ''' <see cref="ChromeItem.IsPanelHandle"/> flag, and the localized words for "move panel" as both tooltip and accessible name.
    ''' Assign it to <see cref="PanelHandleItem"/>; it carries no action (the surface turns its press into events).</summary>
    Friend Shared Function CreatePanelHandleItem(panelName As String) As ChromeItem
        Dim words As String = Localization.T("Переместить панель")
        Return New ChromeItem("chrome_handle_" & panelName, ChromeItemKind.Button) With {
            .GlyphId = PanelHandleGlyphId,
            .IsPanelHandle = True,
            .AccessibleName = words,
            .Tooltip = words}
    End Function

    ''' <summary>Enters or leaves the keyboard move mode. While in it the handle is drawn in its pressed state (and an
    ''' assistive technology reads it as pressed), the mode's visible and spoken cue.</summary>
    Private Sub SetPanelMoveMode(enabled As Boolean)
        If panelMoveMode = enabled Then Return
        panelMoveMode = enabled
        If panelHandleButton IsNot Nothing Then panelHandleButton.IsPressed = enabled
        RefreshLevels()
        RaiseEvent PanelHandleMoveModeChanged(Me, EventArgs.Empty)
    End Sub

    Private Sub EndPanelMoveMode()
        SetPanelMoveMode(False)
    End Sub

    ''' <summary>Leaves the keyboard move mode from outside - a command that returns the panels to their places ends the
    ''' move that was in progress. The mode-changed event is raised as for any other end.</summary>
    Friend Sub LeavePanelMoveMode()
        EndPanelMoveMode()
    End Sub

    Public Function ActivateFocusedSecondary() As Boolean
        If focusedItem Is Nothing OrElse Not focusedItem.Enabled OrElse focusedItem.SecondaryAction Is Nothing Then Return False
        RunAction(focusedItem, focusedItem.SecondaryAction)
        Return True
    End Function

    Private Sub NotifyFocusChanged(item As ChromeItem)
        If IsHandleCreated AndAlso item IsNot Nothing Then
            ' The child index is the one GetChild hands out - the list without hidden and overflowed items -
            ' not the position in the full list (125 UX-313g).
            Dim index As Integer = AccessibleItems().IndexOf(item)
            If index >= 0 Then AccessibilityNotifyClients(AccessibleEvents.Focus, index)
        End If
    End Sub

    ' --- accessibility (002 section 5) -------------------------------------------------------------

    Protected Overrides Function CreateAccessibilityInstance() As AccessibleObject
        Return New SurfaceAccessibleObject(Me)
    End Function

    Friend Function AccessibleItems() As List(Of ChromeItem)
        Dim result As New List(Of ChromeItem)()
        For Each item As ChromeItem In itemList
            If item.Visible AndAlso Not item.Bounds.IsEmpty Then result.Add(item)
        Next
        Return result
    End Function

    Friend Function AccessibleFor(item As ChromeItem) As ItemAccessibleObject
        Dim existing As ItemAccessibleObject = Nothing
        If Not accessibleChildren.TryGetValue(item, existing) Then
            existing = New ItemAccessibleObject(Me, item)
            accessibleChildren(item) = existing
        End If
        Return existing
    End Function

    Friend Function IsFocusedItem(item As ChromeItem) As Boolean
        Return inKeyboardMode AndAlso item Is focusedItem
    End Function

    Private NotInheritable Class SurfaceAccessibleObject
        Inherits Control.ControlAccessibleObject

        Private ReadOnly surface As ChromeSurface

        Public Sub New(owner As ChromeSurface)
            MyBase.New(owner)
            surface = owner
        End Sub

        Public Overrides ReadOnly Property Role As AccessibleRole
            Get
                Return If(surface.VerticalLayout, AccessibleRole.MenuPopup, AccessibleRole.ToolBar)
            End Get
        End Property

        Public Overrides Function GetChildCount() As Integer
            Return surface.AccessibleItems().Count
        End Function

        Public Overrides Function GetChild(index As Integer) As AccessibleObject
            Dim visible As List(Of ChromeItem) = surface.AccessibleItems()
            If index < 0 OrElse index >= visible.Count Then Return Nothing
            Return surface.AccessibleFor(visible(index))
        End Function

        Public Overrides Function HitTest(x As Integer, y As Integer) As AccessibleObject
            Dim item As ChromeItem = surface.HitTest(surface.PointToClient(New Point(x, y)))
            Return If(item Is Nothing, MyBase.HitTest(x, y), surface.AccessibleFor(item))
        End Function
    End Class

    ''' <summary>An item as a screen reader sees it: the localized name, a role that says whether it is
    ''' pressed or toggled, its screen rectangle, and the old control's Name as its description (the
    ''' stable id automation addresses it by).</summary>
    Friend NotInheritable Class ItemAccessibleObject
        Inherits AccessibleObject

        Private ReadOnly surface As ChromeSurface
        Private ReadOnly item As ChromeItem

        ''' <summary>The states a screen reader hears about when they flip; focus and pressing have their own events.</summary>
        Private Const ReportedStates As AccessibleStates = AccessibleStates.Checked Or AccessibleStates.Expanded Or
            AccessibleStates.Collapsed Or AccessibleStates.Unavailable
        Private reported As AccessibleStates

        Public Sub New(owner As ChromeSurface, owned As ChromeItem)
            surface = owner
            item = owned
            reported = State And ReportedStates
        End Sub

        ''' <summary>True once per change of the reported states since the last call.</summary>
        Friend Function TakeStateChange() As Boolean
            Dim now As AccessibleStates = State And ReportedStates
            If now = reported Then Return False
            reported = now
            Return True
        End Function

        Public Overrides Property Name As String
            Get
                Return If(item.AccessibleName.Length > 0, item.AccessibleName, item.Caption)
            End Get
            Set(value As String)
            End Set
        End Property

        ''' <summary>The longer text (the tooltip, which carries the key), not the technical id a screen reader
        ''' would spell out ("btn_Prev_File") - 125 UX-313g.</summary>
        Public Overrides ReadOnly Property Description As String
            Get
                Dim spoken As String = If(item.AccessibleName.Length > 0, item.AccessibleName, item.Caption)
                Return If(item.Tooltip = spoken, "", item.Tooltip)
            End Get
        End Property

        Public Overrides ReadOnly Property Role As AccessibleRole
            Get
                If surface.VerticalLayout Then Return AccessibleRole.MenuItem
                Select Case item.Kind
                    Case ChromeItemKind.Toggle : Return AccessibleRole.CheckButton
                    Case ChromeItemKind.MenuButton : Return AccessibleRole.ButtonDropDown
                    Case ChromeItemKind.Text : Return AccessibleRole.StaticText
                    Case Else : Return AccessibleRole.PushButton
                End Select
            End Get
        End Property

        Public Overrides ReadOnly Property State As AccessibleStates
            Get
                Dim s As AccessibleStates = AccessibleStates.None
                If item.Kind <> ChromeItemKind.Text Then s = s Or AccessibleStates.Focusable
                If Not item.Enabled Then s = s Or AccessibleStates.Unavailable
                If item.Checked Then s = s Or AccessibleStates.Checked
                ' A menu button always has a popup and says whether it is open (BUTTONS 2.0 section 2 rule 5; 243 T-9).
                If item.Kind = ChromeItemKind.MenuButton AndAlso Not surface.VerticalLayout Then
                    s = s Or AccessibleStates.HasPopup Or If(surface.IsMenuOpenFor(item), AccessibleStates.Expanded, AccessibleStates.Collapsed)
                End If
                If item.IsPressed Then s = s Or AccessibleStates.Pressed
                If surface.IsFocusedItem(item) Then s = s Or AccessibleStates.Focused
                If Not item.Visible Then s = s Or AccessibleStates.Invisible
                Return s
            End Get
        End Property

        Public Overrides ReadOnly Property Bounds As Rectangle
            Get
                Return surface.RectangleToScreen(item.Bounds)
            End Get
        End Property

        Public Overrides ReadOnly Property Parent As AccessibleObject
            Get
                Return surface.AccessibilityObject
            End Get
        End Property

        Public Overrides ReadOnly Property DefaultAction As String
            Get
                Return If(item.Kind = ChromeItemKind.Text, "", If(item.Kind = ChromeItemKind.Toggle, Localization.T("Переключить"), Localization.T("Нажать")))
            End Get
        End Property

        Public Overrides Sub DoDefaultAction()
            If Not item.Enabled OrElse Not item.Visible Then Return
            ' The move handle has no action; its default action is its click (the handle's menu), for a reader with no pointer.
            If item.IsPanelHandle Then
                surface.RaisePanelHandleClick()
            Else
                surface.RunAction(item, item.Action)
            End If
        End Sub

        Public Overrides Function Navigate(navdir As AccessibleNavigation) As AccessibleObject
            Dim visible As List(Of ChromeItem) = surface.AccessibleItems()
            Dim at As Integer = visible.IndexOf(item)
            Select Case navdir
                Case AccessibleNavigation.Next, AccessibleNavigation.Right, AccessibleNavigation.Down
                    If at >= 0 AndAlso at < visible.Count - 1 Then Return surface.AccessibleFor(visible(at + 1))
                Case AccessibleNavigation.Previous, AccessibleNavigation.Left, AccessibleNavigation.Up
                    If at > 0 Then Return surface.AccessibleFor(visible(at - 1))
            End Select
            Return Nothing
        End Function
    End Class

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            If menuOwner IsNot Nothing Then
                RemoveHandler ChromeMenu.PopupVisibilityChanged, AddressOf PopupVisibilityChanged
                menuOwner = Nothing
            End If
            toolTip.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

End Class

''' <summary>What the surface says about a move-handle gesture (L0281 T-3a). <see cref="ScreenPoint"/> is the pointer on the
''' screen for the pointer events (empty for a key move); <see cref="StepsX"/> and <see cref="StepsY"/> are the keyboard
''' move in whole steps (-1, 0 or +1, times the big-step count with Shift), zero for the pointer events;
''' <see cref="Canceled"/> marks a release that is not a button-up but a lost mouse capture.</summary>
Friend NotInheritable Class PanelHandleEventArgs
    Inherits EventArgs

    Public Sub New(screenPoint As Point, Optional stepsX As Integer = 0, Optional stepsY As Integer = 0, Optional canceled As Boolean = False)
        Me.ScreenPoint = screenPoint
        Me.StepsX = stepsX
        Me.StepsY = stepsY
        Me.Canceled = canceled
    End Sub

    Public ReadOnly Property ScreenPoint As Point
    Public ReadOnly Property StepsX As Integer
    Public ReadOnly Property StepsY As Integer
    Public ReadOnly Property Canceled As Boolean
End Class
#End If

