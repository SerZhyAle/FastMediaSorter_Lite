#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

''' <summary>The pure arithmetic of a resizable list block. A table normally stands at the height of its own rows
''' (the owner decision "no grid stretched past its rows"); the user may override that with the grip below the table, and
''' the override is a logical (96-dpi) size so it survives a monitor or interface-scale change. 0 means "automatic".</summary>
Friend NotInheritable Class ListHeightMath

    Private Sub New()
    End Sub

    ''' <summary>The stored value that means "size to the rows".</summary>
    Friend Const Automatic As Integer = 0

    ''' <summary>A hand-edited registry value can never make a table taller than this, logical px.</summary>
    Friend Const MaximumStoredLogical As Integer = 4000

    ''' <summary>A stored value as it may be used: 0 or less is automatic, anything else is bounded.</summary>
    Friend Shared Function ClampStored(logical As Integer) As Integer
        If logical <= Automatic Then Return Automatic
        Return Math.Min(logical, MaximumStoredLogical)
    End Function

    ''' <summary>The height to lay out, device px: the stored override when there is one, else the automatic height,
    ''' kept between the floor and the ceiling. The floor wins when the ceiling is below it, so a list is never
    ''' squeezed under its minimum rows to make room.</summary>
    Friend Shared Function Resolve(storedPx As Integer, automaticPx As Integer, minimumPx As Integer, maximumPx As Integer) As Integer
        Dim wanted As Integer = If(storedPx > 0, storedPx, automaticPx)
        Dim ceiling As Integer = Math.Max(minimumPx, maximumPx)
        Return Math.Max(minimumPx, Math.Min(wanted, ceiling))
    End Function

    ''' <summary>Device px to the logical size that is stored; at least 1 for a positive size.</summary>
    Friend Shared Function ToLogical(devicePx As Integer, factor As Single) As Integer
        If devicePx <= 0 Then Return Automatic
        Dim scale As Double = SafeFactor(factor)
        Return ClampStored(Math.Max(1, CInt(Math.Round(devicePx / scale, MidpointRounding.AwayFromZero))))
    End Function

    ''' <summary>A stored logical size in device px; 0 stays 0 (automatic).</summary>
    Friend Shared Function ToDevice(logical As Integer, factor As Single) As Integer
        Dim stored As Integer = ClampStored(logical)
        If stored = Automatic Then Return 0
        Return Math.Max(1, CInt(Math.Round(stored * SafeFactor(factor), MidpointRounding.AwayFromZero)))
    End Function

    Private Shared Function SafeFactor(factor As Single) As Double
        If Single.IsNaN(factor) OrElse Single.IsInfinity(factor) OrElse factor <= 0.0F Then Return 1.0
        Return factor
    End Function
End Class

''' <summary>Carries the vertical distance the pointer has moved since the drag started, device px.</summary>
Friend NotInheritable Class ListHeightGripEventArgs
    Inherits EventArgs

    Friend Sub New(delta As Integer)
        Me.Delta = delta
    End Sub

    ''' <summary>Positive when the pointer went down (the table grows).</summary>
    Friend ReadOnly Property Delta As Integer
End Class

''' <summary>The thin handle under a table that lets the user pull the table taller or shorter (the Settings
''' "Resources" table and the Share Manager folder list). It draws a short rounded bar in the control's own ink
''' (<c>SystemColors.GrayText</c>, which the application theme repaints for the dark palette) and takes the strong
''' ink while the pointer is over it or a drag is running. It owns no height: it reports the drag as the distance from
''' the drag's start, in screen px, so the table growing under the pointer cannot feed back into the measurement; the
''' owner decides what that means, keeps it in range and stores it. A double click asks for the automatic height back.
''' Pointer-only on purpose: the arrow keys belong to the window (the Settings window forwards them to the viewer).</summary>
Friend NotInheritable Class ListHeightGrip
    Inherits Control

    ''' <summary>The strip's height in logical px.</summary>
    Friend Const LogicalHeight As Integer = 10

    Private Const BarLogicalWidth As Integer = 40
    Private Const BarLogicalThickness As Integer = 3

    Private _hot As Boolean
    Private _pressed As Boolean
    Private _dragging As Boolean
    Private _startScreenY As Integer

    ''' <summary>A drag began - the pointer, button down, moved past the click jitter; the owner reads the current
    ''' height as its starting point. A plain click or double click never raises this nor <see cref="DragFinished"/>,
    ''' so it cannot turn "automatic" into a stored height.</summary>
    Friend Event DragStarted As EventHandler

    ''' <summary>The pointer moved during a drag; <see cref="ListHeightGripEventArgs.Delta"/> is from the start.</summary>
    Friend Event DragMoved As EventHandler(Of ListHeightGripEventArgs)

    ''' <summary>The drag ended (button released or capture lost); the owner stores the height now.</summary>
    Friend Event DragFinished As EventHandler

    ''' <summary>The user asked for the automatic height back (double click).</summary>
    Friend Event ResetRequested As EventHandler

    Friend Sub New()
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.ResizeRedraw Or ControlStyles.StandardDoubleClick, True)
        SetStyle(ControlStyles.Selectable, False)
        TabStop = False
        Cursor = Cursors.SizeNS
        ForeColor = SystemColors.GrayText
        AccessibleRole = AccessibleRole.Grip
        Height = LogicalHeight
    End Sub

    ''' <summary>The strip's height for <paramref name="owner"/>'s dpi, never smaller than the logical figure.</summary>
    Friend Shared Function HeightFor(owner As Control) As Integer
        If owner Is Nothing Then Return LogicalHeight
        Return Math.Max(LogicalHeight, owner.LogicalToDeviceUnits(LogicalHeight))
    End Function

    Friend ReadOnly Property IsDragging As Boolean
        Get
            Return _dragging
        End Get
    End Property

    Protected Overrides Sub OnMouseEnter(e As EventArgs)
        _hot = True
        Invalidate()
        MyBase.OnMouseEnter(e)
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        _hot = False
        Invalidate()
        MyBase.OnMouseLeave(e)
    End Sub

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        MyBase.OnMouseDown(e)
        If e.Button <> MouseButtons.Left Then Return
        _pressed = True
        _startScreenY = MousePosition.Y
        Capture = True
    End Sub

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        If Not _pressed Then Return
        Dim delta As Integer = MousePosition.Y - _startScreenY
        If Not _dragging Then
            ' A click, or the two clicks of a double click, moves the pointer a pixel or two: only a real pull is a drag.
            If Math.Abs(delta) < Math.Max(2, SystemInformation.DragSize.Height \ 2) Then Return
            _dragging = True
            Invalidate()
            RaiseEvent DragStarted(Me, EventArgs.Empty)
        End If
        RaiseEvent DragMoved(Me, New ListHeightGripEventArgs(delta))
    End Sub

    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        MyBase.OnMouseUp(e)
        If e.Button = MouseButtons.Left Then FinishDrag()
    End Sub

    Protected Overrides Sub OnMouseCaptureChanged(e As EventArgs)
        MyBase.OnMouseCaptureChanged(e)
        If _pressed AndAlso Not Capture Then FinishDrag()
    End Sub

    Protected Overrides Sub OnDoubleClick(e As EventArgs)
        MyBase.OnDoubleClick(e)
        RaiseEvent ResetRequested(Me, EventArgs.Empty)
    End Sub

    Private Sub FinishDrag()
        If Not _pressed Then Return
        _pressed = False
        Dim wasDragging As Boolean = _dragging
        _dragging = False
        Capture = False
        Invalidate()
        If wasDragging Then RaiseEvent DragFinished(Me, EventArgs.Empty)
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        MyBase.OnPaint(e)
        Dim factor As Single = DeviceDpi / 96.0F
        Dim thickness As Integer = Math.Max(2, CInt(Math.Round(BarLogicalThickness * factor)))
        Dim barWidth As Integer = Math.Min(Math.Max(thickness * 2, ClientSize.Width - thickness * 2),
                                           Math.Max(thickness * 2, CInt(Math.Round(BarLogicalWidth * factor))))
        Dim barLeft As Integer = (ClientSize.Width - barWidth) \ 2
        Dim barTop As Integer = (ClientSize.Height - thickness) \ 2
        Dim ink As Color = If(_hot OrElse _dragging, StrongInk(BackColor), ForeColor)
        Dim g As Graphics = e.Graphics
        Dim saved As GraphicsState = g.Save()
        Try
            g.SmoothingMode = SmoothingMode.AntiAlias
            g.PixelOffsetMode = PixelOffsetMode.Half
            Using pen As New Pen(ink, thickness)
                pen.StartCap = LineCap.Round
                pen.EndCap = LineCap.Round
                Dim y As Single = barTop + thickness / 2.0F
                g.DrawLine(pen, barLeft + thickness / 2.0F, y, barLeft + barWidth - thickness / 2.0F, y)
            End Using
        Finally
            g.Restore(saved)
        End Try
    End Sub

    ''' <summary>The high-contrast ink for a background: near-black on a light one, near-white on a dark one - the
    ''' hover and drag state, readable in both themes without reading the palette.</summary>
    Friend Shared Function StrongInk(back As Color) As Color
        Dim luminance As Double = 0.299 * back.R + 0.587 * back.G + 0.114 * back.B
        Return If(luminance > 140.0, Color.FromArgb(32, 32, 32), Color.FromArgb(235, 235, 235))
    End Function
End Class
#End If
