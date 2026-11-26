#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Drawing
Imports System.Linq
Imports System.Windows.Forms

' FMSWIN-0387 P2: the full log behind the T5 action open-log (WINDOW.md section 4: "the product's log view or the log file on Windows").
' A read-only window with the person's whole log in the line shape of T5, newest first. It has no Clear and no Save: the log is the person's
' record of what was asked (rule 11), and the file itself stays where it is. One small window for both programs; the lines come from the
' same ExternalControlPorts.ReadLog the main window uses.
'
' Whole-file "#If Not NETFRAMEWORK": the feature is not in the x86 fallback, and no net48 project lists this file.

''' <summary>A read-only window that lists every line of the log, newest first. Escape and the single close button close it.</summary>
Friend NotInheritable Class ExternalControlLogForm
    Inherits Form

    Private ReadOnly _text As New TextBox With {
        .Name = "externalControlLogText", .Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Both, .WordWrap = False,
        .Dock = DockStyle.Fill, .TabStop = True}

    Public Sub New(lines As IReadOnlyList(Of String))
        Name = "ExternalControlLogForm"
        Text = ExternalControlWords.Text(ExternalControlKeys.T5)
        ShowInTaskbar = False
        MinimizeBox = False
        StartPosition = FormStartPosition.CenterParent
        ClientSize = New Size(640, 420)
        MinimumSize = New Size(360, 240)
        If Localization.IsRightToLeft() Then RightToLeft = RightToLeft.Yes
        Dim family As String = Localization.FontFamily()
        If family IsNot Nothing Then
            Dim scriptFont As New Font(family, Font.Size)
            Font = scriptFont
            AddHandler Disposed, Sub() scriptFont.Dispose()
        End If

        _text.AccessibleName = Text
        Dim shown As IReadOnlyList(Of String) = If(lines, Array.Empty(Of String)())
        _text.Lines = If(shown.Count > 0, shown.ToArray(), {ExternalControlWords.Text(ExternalControlKeys.T5Empty)})

        Dim closeButton As New Button With {
            .Name = "externalControlLogClose", .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink,
            .Text = ExternalControlWords.Text(ExternalControlKeys.Close), .DialogResult = DialogResult.Cancel, .Anchor = AnchorStyles.Right}
        ButtonGlyphs.Apply(closeButton, "nav.close", ButtonGlyphRole.Dismissing)
        Dim bar As New TableLayoutPanel With {
            .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .ColumnCount = 2, .RowCount = 1,
            .Dock = DockStyle.Bottom, .Padding = New Padding(12, 8, 12, 8)}
        bar.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100.0F))
        bar.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        bar.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        bar.Controls.Add(closeButton, 1, 0)
        CancelButton = closeButton

        Dim body As New Panel With {.Dock = DockStyle.Fill, .Padding = New Padding(12, 12, 12, 0)}
        body.Controls.Add(_text)
        Controls.Add(body)
        Controls.Add(bar)
        DialogLayout.ApplyAutoScale(Me)
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        DialogLayout.ClampToWorkingArea(Me)
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(ExternalControlLogForm)
    End Function

End Class
#End If
