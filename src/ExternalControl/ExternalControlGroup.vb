#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Drawing
Imports System.Windows.Forms

' FMSWIN-0387 P2: the titled, collapsible group of WINDOW.md section 4 ("each section is a titled group"). One small control for the
' External control window (the five sections T1..T5 and, inside T3, one group per device). It draws the shared GroupMarker triangle
' (COLLAPSIBLE-GROUP section 3: right when collapsed, down when open, left when collapsed under right-to-left reading, in the caption's own
' ink) and holds a Body that the window fills; there is no second shared group control that both programs compile, so this one is written
' here once. It names no viewer-only and no Share Manager-only type, so the one file serves both programs and the viewer's test project.
'
' Authoring units: every size set in a constructor is in 96-dpi pixels and is scaled by DialogLayout.ApplyAutoScale of the window; what is
' measured at paint or layout time (the marker cell, the caption block) is read from DeviceDpi, because by then the window has scaled itself.
'
' Whole-file "#If Not NETFRAMEWORK": the feature is not in the x86 fallback, and no net48 project lists this file.

''' <summary>A group of the External control window: a header (marker and caption; Enter, Space or a click toggles it) over a body.</summary>
Friend NotInheritable Class ExternalControlGroup
    Inherits TableLayoutPanel

    Private ReadOnly _header As GroupHeader
    Private _expanded As Boolean

    ''' <summary>Raised after the group opened or closed by the person or by <see cref="Expanded"/>.</summary>
    Public Event ExpandedChanged As EventHandler

    ''' <summary>The panel the window fills; hidden while the group is collapsed.</summary>
    Public ReadOnly Property Body As TableLayoutPanel

    Public Sub New(name As String, caption As String, expanded As Boolean)
        Me.Name = name
        AutoSize = True
        AutoSizeMode = AutoSizeMode.GrowAndShrink
        ColumnCount = 1
        RowCount = 2
        Margin = New Padding(0, 0, 0, 8)
        Dock = DockStyle.Fill
        ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100.0F))
        RowStyles.Add(New RowStyle(SizeType.AutoSize))
        RowStyles.Add(New RowStyle(SizeType.AutoSize))

        _header = New GroupHeader With {.Name = name & ".header", .Text = caption, .Dock = DockStyle.Fill, .Margin = Padding.Empty}
        _header.AccessibleName = caption
        _header.AccessibleRole = AccessibleRole.PushButton
        Body = New TableLayoutPanel With {
            .Name = name & ".body", .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .ColumnCount = 1,
            .Dock = DockStyle.Fill, .Margin = Padding.Empty,
            .Padding = If(Localization.IsRightToLeft(), New Padding(0, 4, 24, 4), New Padding(24, 4, 0, 4))}
        Body.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100.0F))
        Controls.Add(_header, 0, 0)
        Controls.Add(Body, 0, 1)

        _expanded = expanded
        _header.Expanded = expanded
        Body.Visible = expanded
        AddHandler _header.Toggled, Sub() Expanded = Not _expanded
    End Sub

    ''' <summary>The caption shown in the header; also its accessible name.</summary>
    <System.ComponentModel.Browsable(False), System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Public Property Caption As String
        Get
            Return _header.Text
        End Get
        Set(value As String)
            If String.Equals(_header.Text, value, StringComparison.Ordinal) Then Return
            _header.Text = value
            _header.AccessibleName = value
            _header.Invalidate()
            PerformLayout()
        End Set
    End Property

    ''' <summary>True while the body is shown. Setting it raises <see cref="ExpandedChanged"/> when the value changes.</summary>
    <System.ComponentModel.Browsable(False), System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Public Property Expanded As Boolean
        Get
            Return _expanded
        End Get
        Set(value As Boolean)
            If _expanded = value Then Return
            _expanded = value
            _header.Expanded = value
            Body.Visible = value
            RaiseEvent ExpandedChanged(Me, EventArgs.Empty)
        End Set
    End Property

    ''' <summary>The header control, for focus and for the window's tab order.</summary>
    Public ReadOnly Property HeaderControl As Control
        Get
            Return _header
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return NameOf(ExternalControlGroup)
    End Function

    ''' <summary>The clickable bar: the marker, then the caption that wraps in the rest of the bar and is never cut.</summary>
    Private NotInheritable Class GroupHeader
        Inherits Control

        Private _expanded As Boolean

        Public Event Toggled As EventHandler

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                     ControlStyles.ResizeRedraw Or ControlStyles.Selectable Or ControlStyles.StandardClick, True)
            TabStop = True
            AutoSize = True
            Cursor = Cursors.Hand
        End Sub

        <System.ComponentModel.Browsable(False), System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
        Public Property Expanded As Boolean
            Get
                Return _expanded
            End Get
            Set(value As Boolean)
                If _expanded = value Then Return
                _expanded = value
                Invalidate()
            End Set
        End Property

        Private Function Factor() As Single
            Return Math.Max(1.0F, DeviceDpi / 96.0F)
        End Function

        Private Function Px(logical As Integer) As Integer
            Return CInt(Math.Round(logical * Factor()))
        End Function

        Private Function TextFlags() As TextFormatFlags
            Dim flags As TextFormatFlags = TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix Or TextFormatFlags.Left Or TextFormatFlags.Top
            If RightToLeft = RightToLeft.Yes Then flags = flags Or TextFormatFlags.RightToLeft Or TextFormatFlags.Right
            Return flags
        End Function

        ''' <summary>The room the marker and its gap take at the start edge.</summary>
        Private Function MarkerZone() As Integer
            Return Px(4) + GroupMarker.CellPx(Factor()) + GroupMarker.GapPx(Factor())
        End Function

        Private Function CaptionSize(width As Integer) As Size
            Dim room As Integer = Math.Max(Px(40), width - MarkerZone() - Px(4))
            Return TextRenderer.MeasureText(If(Text, String.Empty), Font, New Size(room, 0), TextFlags())
        End Function

        Public Overrides Function GetPreferredSize(proposedSize As Size) As Size
            Dim width As Integer = proposedSize.Width
            If width <= 0 OrElse width >= Integer.MaxValue \ 2 Then
                width = If(Parent IsNot Nothing AndAlso Parent.ClientSize.Width > 0, Parent.ClientSize.Width, Px(300))
            End If
            Dim measured As Size = CaptionSize(width)
            Dim height As Integer = Math.Max(GroupMarker.CellPx(Factor()), measured.Height) + 2 * Px(6)
            Return New Size(width, height)
        End Function

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Using back As New SolidBrush(BackColor)
                e.Graphics.FillRectangle(back, ClientRectangle)
            End Using
            Dim rtl As Boolean = RightToLeft = RightToLeft.Yes
            Dim cellSide As Integer = GroupMarker.CellPx(Factor())
            Dim zone As Integer = MarkerZone()
            Dim textWidth As Integer = Math.Max(Px(40), Width - zone - Px(4))
            Dim measured As Size = TextRenderer.MeasureText(If(Text, String.Empty), Font, New Size(textWidth, 0), TextFlags())
            Dim lineHeight As Integer = TextRenderer.MeasureText("Ag", Font, New Size(Width, 0), TextFlags()).Height
            Dim textTop As Integer = Math.Max(0, (Height - measured.Height) \ 2)
            Dim textLeft As Integer = If(rtl, Px(4), zone)
            TextRenderer.DrawText(e.Graphics, If(Text, String.Empty), Font, New Rectangle(textLeft, textTop, textWidth, Math.Max(1, Height - textTop)), ForeColor, TextFlags())
            Dim centre As Integer = GroupMarker.FirstLineCentre(0, Height, measured.Height, lineHeight)
            Dim cellX As Integer = If(rtl, Width - Px(4) - cellSide, Px(4))
            Dim cell As New Rectangle(cellX, centre - cellSide \ 2, cellSide, cellSide)
            GroupMarker.Fill(e.Graphics, ForeColor, GroupMarker.DirectionFor(_expanded, rtl), cell)
            If Focused AndAlso ShowFocusCues Then
                ControlPaint.DrawFocusRectangle(e.Graphics, New Rectangle(0, 0, Width, Height))
            End If
        End Sub

        Protected Overrides Sub OnClick(e As EventArgs)
            MyBase.OnClick(e)
            Focus()
            RaiseEvent Toggled(Me, EventArgs.Empty)
        End Sub

        Protected Overrides Function IsInputKey(keyData As Keys) As Boolean
            Return keyData = Keys.Space OrElse keyData = Keys.Enter OrElse MyBase.IsInputKey(keyData)
        End Function

        Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
            MyBase.OnKeyDown(e)
            If e.KeyCode = Keys.Space OrElse e.KeyCode = Keys.Enter Then
                e.Handled = True
                e.SuppressKeyPress = True
                RaiseEvent Toggled(Me, EventArgs.Empty)
            End If
        End Sub

        Protected Overrides Sub OnGotFocus(e As EventArgs)
            MyBase.OnGotFocus(e)
            Invalidate()
        End Sub

        Protected Overrides Sub OnLostFocus(e As EventArgs)
            MyBase.OnLostFocus(e)
            Invalidate()
        End Sub

        Protected Overrides Sub OnTextChanged(e As EventArgs)
            MyBase.OnTextChanged(e)
            Invalidate()
        End Sub

        Public Overrides Function ToString() As String
            Return NameOf(GroupHeader)
        End Function

    End Class

End Class
#End If
