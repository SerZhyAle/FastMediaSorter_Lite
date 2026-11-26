Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

Namespace Gestures

    ''' <summary>
    ''' Modern, flicker-free on-screen display (HUD) shown centered over media when a mouse gesture is being recognized.
    ''' </summary>
    Public Class GestureFeedbackOverlay
        Inherits Control

        Private Const LogicalWidth As Integer = 280
        Private Const LogicalHeight As Integer = 110

        Private gestureGlyphValue As String = String.Empty
        Private gestureNameValue As String = String.Empty
        Private actionTitleValue As String = String.Empty
        Private uiScale As Single = 1.0F

        Public Sub New()
            ' SupportsTransparentBackColor is what makes BackColor = Transparent legal: without it the setter throws
            ' ArgumentException ("Control does not support transparent background colors") and the viewer, which
            ' creates this control in a field initializer, would not start.
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                     ControlStyles.SupportsTransparentBackColor, True)
            SetStyle(ControlStyles.Selectable, False)
            TabStop = False
            Visible = False
            Size = New Size(LogicalWidth, LogicalHeight)
            BackColor = Color.Transparent
        End Sub

        Protected Overrides ReadOnly Property CreateParams As CreateParams
            Get
                Dim cp As CreateParams = MyBase.CreateParams
                ' WS_EX_NOACTIVATE (0x08000000) so it never steals focus from the viewer
                cp.ExStyle = cp.ExStyle Or &H8000000
                Return cp
            End Get
        End Property

        Protected Overrides Sub WndProc(ByRef m As Message)
            ' WM_NCHITTEST -> HTTRANSPARENT: the card is only to be looked at, a press goes to the media under it.
            If m.Msg = &H84 Then
                m.Result = New IntPtr(-1)
                Return
            End If
            MyBase.WndProc(m)
        End Sub

        Public Sub ShowFeedback(parent As Control, gestureCode As String, actionTitle As String)
            If parent Is Nothing Then Return

            Dim g = MouseGesture.FromCode(gestureCode)
            If g Is Nothing Then
                HideFeedback()
                Return
            End If

            Dim glyph As String = g.Glyph
            Dim name As String = g.LocalizedDisplayName
            Dim title As String = If(String.IsNullOrEmpty(actionTitle), Localization.T("Не назначено"), actionTitle)

            ' Called on every mouse move of the stroke: nothing that is already on screen is touched again
            ' (a BringToFront and an Invalidate per move made the card flicker over a playing video).
            If Visible AndAlso Me.Parent Is parent AndAlso
               String.Equals(glyph, gestureGlyphValue, StringComparison.Ordinal) AndAlso
               String.Equals(name, gestureNameValue, StringComparison.Ordinal) AndAlso
               String.Equals(title, actionTitleValue, StringComparison.Ordinal) Then Return

            gestureGlyphValue = glyph
            gestureNameValue = name
            actionTitleValue = title

            If Me.Parent IsNot parent Then
                Me.Parent = parent
            End If

            uiScale = Math.Max(1.0F, parent.DeviceDpi / 96.0F)
            Dim wanted As New Size(CInt(LogicalWidth * uiScale), CInt(LogicalHeight * uiScale))
            If Size <> wanted Then Size = wanted

            ' Center in parent
            Dim cx As Integer = (parent.ClientSize.Width - Me.Width) \ 2
            Dim cy As Integer = (parent.ClientSize.Height - Me.Height) \ 2
            Location = New Point(Math.Max(10, cx), Math.Max(10, cy))

            If Not Visible Then
                BringToFront()
                Visible = True
            End If
            Invalidate()
        End Sub

        Public Sub HideFeedback()
            If Visible Then
                Visible = False
            End If
            gestureGlyphValue = String.Empty
            gestureNameValue = String.Empty
            actionTitleValue = String.Empty
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            MyBase.OnPaint(e)
            Dim g As Graphics = e.Graphics
            g.SmoothingMode = SmoothingMode.AntiAlias
            g.TextRenderingHint = Drawing.Text.TextRenderingHint.ClearTypeGridFit
            Dim s As Single = uiScale

            Dim rect As New Rectangle(0, 0, Width - 1, Height - 1)

            ' Rounded card background
            Using path As GraphicsPath = CreateRoundedRectangle(rect, CInt(16 * s))
                Using bgBrush As New SolidBrush(Color.FromArgb(220, 20, 22, 28))
                    g.FillPath(bgBrush, path)
                End Using
                Using borderPen As New Pen(Color.FromArgb(160, 80, 120, 200), 1.5F)
                    g.DrawPath(borderPen, path)
                End Using
            End Using

            ' Draw Arrows Glyph
            ' Fonts are in points, which the Graphics already turns into pixels at the monitor's dpi: only the
            ' layout (the card's size and the text rows) is scaled by hand.
            Using glyphFont As New Font("Segoe UI", 24.0F, FontStyle.Bold)
                Using glyphBrush As New SolidBrush(Color.FromArgb(255, 100, 180, 255))
                    Using sf As New StringFormat With {.Alignment = StringAlignment.Center, .LineAlignment = StringAlignment.Near}
                        g.DrawString(gestureGlyphValue, glyphFont, glyphBrush, New RectangleF(0, 8 * s, Width, 38 * s), sf)
                    End Using
                End Using
            End Using

            ' Draw Action Title
            Using titleFont As New Font("Segoe UI", 11.0F, FontStyle.Bold)
                Using titleBrush As New SolidBrush(Color.White)
                    Using sf As New StringFormat With {.Alignment = StringAlignment.Center, .LineAlignment = StringAlignment.Center, .Trimming = StringTrimming.EllipsisCharacter}
                        g.DrawString(actionTitleValue, titleFont, titleBrush, New RectangleF(10 * s, 48 * s, Width - 20 * s, 30 * s), sf)
                    End Using
                End Using
            End Using

            ' Draw Gesture Subtitle (Direction name)
            Using subFont As New Font("Segoe UI", 8.5F, FontStyle.Regular)
                Using subBrush As New SolidBrush(Color.FromArgb(180, 200, 210))
                    Using sf As New StringFormat With {.Alignment = StringAlignment.Center, .LineAlignment = StringAlignment.Near}
                        g.DrawString(gestureNameValue, subFont, subBrush, New RectangleF(10 * s, 80 * s, Width - 20 * s, 22 * s), sf)
                    End Using
                End Using
            End Using
        End Sub

        Private Shared Function CreateRoundedRectangle(rect As Rectangle, radius As Integer) As GraphicsPath
            Dim path As New GraphicsPath()
            Dim d As Integer = radius * 2
            path.AddArc(rect.X, rect.Y, d, d, 180, 90)
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90)
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90)
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90)
            path.CloseFigure()
            Return path
        End Function

    End Class

    ''' <summary>
    ''' The trail of the pointer while a mouse-gesture stroke is drawn (the "cursor trail" setting). The control is
    ''' as large as its parent and clipped to the stroke itself (a window <see cref="Region"/> made of the widened
    ''' polyline), so it paints nothing but the line, also over the native LibVLC window where a transparent
    ''' back colour cannot show what is below. Hit-testing passes through it.
    ''' </summary>
    Public NotInheritable Class GestureTrailOverlay
        Inherits Control

        ''' <summary>Logical (96-dpi) distance between two kept points: a hand shake of a pixel or two draws nothing.</summary>
        Private Const MinStepLogical As Integer = 3
        ''' <summary>The oldest points go first, so a very long stroke leaves a tail that ends.</summary>
        Private Const MaxPoints As Integer = 400
        Private Const PenWidthLogical As Single = 4.0F

        Private ReadOnly trailPoints As New List(Of Point)()

        Public Sub New()
            SetStyle(ControlStyles.Selectable, False)
            TabStop = False
            Visible = False
            BackColor = Color.FromArgb(255, 100, 180, 255)
        End Sub

        Protected Overrides Sub WndProc(ByRef m As Message)
            ' WM_NCHITTEST -> HTTRANSPARENT: the line is only to be looked at.
            If m.Msg = &H84 Then
                m.Result = New IntPtr(-1)
                Return
            End If
            MyBase.WndProc(m)
        End Sub

        ''' <summary>Adds the pointer position (in <paramref name="parent"/>'s client coordinates) to the trail and
        ''' redraws it. Nothing is drawn before the second point.</summary>
        Public Sub Extend(parent As Control, location As Point)
            If parent Is Nothing Then Return

            If trailPoints.Count = 0 Then
                trailPoints.Add(location)
                Return
            End If

            Dim scale As Single = Math.Max(1.0F, parent.DeviceDpi / 96.0F)
            Dim minStep As Integer = Math.Max(2, CInt(MinStepLogical * scale))
            Dim last As Point = trailPoints(trailPoints.Count - 1)
            Dim dx As Integer = location.X - last.X
            Dim dy As Integer = location.Y - last.Y
            If dx * dx + dy * dy < minStep * minStep Then Return

            trailPoints.Add(location)
            If trailPoints.Count > MaxPoints Then trailPoints.RemoveAt(0)

            Rebuild(parent, scale)
        End Sub

        Public Sub Clear()
            trailPoints.Clear()
            If Visible Then Visible = False
            ReplaceRegion(Nothing)
        End Sub

        Private Sub Rebuild(parent As Control, scale As Single)
            If Me.Parent IsNot parent Then Me.Parent = parent
            Bounds = parent.ClientRectangle

            Using path As New GraphicsPath()
                path.AddLines(trailPoints.ToArray())
                Using pen As New Pen(Color.Black, Math.Max(2.0F, PenWidthLogical * scale))
                    pen.LineJoin = LineJoin.Round
                    pen.StartCap = LineCap.Round
                    pen.EndCap = LineCap.Round
                    path.Widen(pen)
                End Using
                ReplaceRegion(New Region(path))
            End Using

            If Not Visible Then
                BringToFront()
                Visible = True
            End If
        End Sub

        Private Sub ReplaceRegion(replacement As Region)
            Dim old As Region = Region
            Region = replacement
            If old IsNot Nothing Then old.Dispose()
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then
                Dim old As Region = Region
                If old IsNot Nothing Then
                    Region = Nothing
                    old.Dispose()
                End If
            End If
            MyBase.Dispose(disposing)
        End Sub

    End Class

End Namespace
