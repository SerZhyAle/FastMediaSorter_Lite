#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Drawing
Imports System.Linq
Imports System.Windows.Forms

''' <summary>
''' What a batch did to each file (005_SPECIFICATION_THUMBNAIL_GRID_TRIAGE_DOTNET10.md PG-6): the
''' one place where a SkipReason or a failure category is spelled out per file. Opened from the
''' report line at the bottom of the F3 panel - never by itself, because a modal window that
''' appears when a run ends is exactly the interruption the strip was built to avoid.
'''
''' Since 126 UX-610 the report can be copied: Ctrl+C or the "Копировать" button puts the full
''' path of every selected row (all rows when none is selected) on the clipboard - the path used
''' to live in a tooltip only - and "Показать в проводнике" opens a folder window on the first
''' selected row's file.
''' </summary>
Friend NotInheritable Class Batch_Report_Form
    Inherits Form

    Private ReadOnly list As New ListView()
    Private ReadOnly summary As New Label()
    Private ReadOnly close_Button As New Button()
    Private ReadOnly copy_Button As New Button()
    Private ReadOnly folder_Button As New Button()
    Private answerRow As DialogButtonRow

    Friend Sub New(report As BatchReport)
        Text = Localization.T("Отчёт об операции")
        StartPosition = FormStartPosition.CenterParent
        FormBorderStyle = FormBorderStyle.SizableToolWindow
        ShowInTaskbar = False
        MinimumSize = New Size(480, 260)
        Size = New Size(720, 460)
        KeyPreview = True

        Dim family As String = Localization.FontFamily()
        Font = New Font(family, 9.0F)
        If Localization.IsRightToLeft() Then RightToLeft = RightToLeft.Yes

        ' The summary strip is as tall as the help badge and leaves its corner free (right, or left under right-to-left reading):
        ' the badge lay over the Details header and over the start of the Arabic summary.
        summary.Dock = DockStyle.Top
        summary.Height = ContextHelpUi.BadgeEdge
        summary.Padding = ContextHelpUi.ClearOfBadge(New Padding(10, 12, 10, 0), RightToLeft = RightToLeft.Yes)
        summary.Text = report.SummaryLine()
        summary.AutoEllipsis = True

        close_Button.Text = Localization.T("Закрыть")
        close_Button.DialogResult = DialogResult.OK

        copy_Button.Text = Localization.T("Копировать")
        AddHandler copy_Button.Click, Sub(s, e) CopyRows()

        folder_Button.Text = Localization.T("Показать в проводнике")
        folder_Button.Enabled = False
        AddHandler folder_Button.Click, Sub(s, e) ShowFirstSelectedInFolder()

        ' The buttons ride one bottom row, against the reading end like the panel's own strip (ticket 243 T-8a,
        ' BUTTONS 2.0 sections 3 and 4): widths follow the caption and the glyph in front of it, a button that does
        ' not fit moves whole to a second line, and the two commands read first, in the order they had on the screen
        ' (Show in Explorer, Copy), the dismissing answer after them.
        answerRow = New DialogButtonRow() With {.Dock = DockStyle.Bottom, .Name = "batch_Buttons", .Padding = New Padding(8, 4, 8, 4)}
        answerRow.Add(folder_Button, DialogButtonRole.Command, "content.folder")
        answerRow.Add(copy_Button, DialogButtonRole.Command, "action.copy")
        ' Accept and Cancel at once: the one way out of the report, so it is the dismissing answer.
        answerRow.Add(close_Button, DialogButtonRole.Dismissing, "nav.close")
        answerRow.Bind(Me)

        list.Dock = DockStyle.Fill
        list.View = View.Details
        list.FullRowSelect = True
        list.HideSelection = False
        list.MultiSelect = True
        list.Columns.Add(Localization.T("Файл"), 280)
        list.Columns.Add(Localization.T("Состояние"), 100)
        list.Columns.Add(Localization.T("Подробности"), 300)
        AddHandler list.SelectedIndexChanged, Sub(s, e) folder_Button.Enabled = list.SelectedItems.Count > 0

        ' Worst first: the failures and the skipped are what somebody opens this for; the
        ' hundred that simply went through follow.
        Dim ordered = report.RowsWorstFirst()
        list.BeginUpdate()
        For Each result As BatchItemResult In ordered
            Dim item As New ListViewItem(result.Name)
            item.SubItems.Add(BatchReport.StateText(result.State))
            item.SubItems.Add(BatchReport.DetailText(result))
            item.ToolTipText = result.Path
            item.Tag = result
            list.Items.Add(item)
        Next
        list.EndUpdate()

        Controls.Add(list)
        Controls.Add(answerRow)
        Controls.Add(summary)

        ' LAST line of the builder: scaling touches only the children that exist by now (124 UX-202).
        DialogLayout.ApplyAutoScale(Me)
    End Sub

    ''' <summary>Ctrl+C: the report's whole point since 126 UX-610. The form carries the
    ''' chord (KeyPreview is on), so it copies whatever holds focus - the list, or one of
    ''' the buttons after a tab.</summary>
    Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
        MyBase.OnKeyDown(e)
        If e.Control AndAlso Not e.Alt AndAlso e.KeyCode = Keys.C Then
            e.Handled = True
            CopyRows()
        End If
    End Sub

    ''' <summary>The full path of every selected row, one per line - or of every row when
    ''' the selection is empty, which is what "send the list of problem files" means. The
    ''' clipboard can be held by another process; a refusal here is logged, not thrown.</summary>
    Private Sub CopyRows()
        Dim selected = list.SelectedItems.Cast(Of ListViewItem)().Select(Function(item) DirectCast(item.Tag, BatchItemResult)).ToArray()
        Dim all = If(selected.Length = 0,
                     list.Items.Cast(Of ListViewItem)().Select(Function(item) DirectCast(item.Tag, BatchItemResult)).ToArray(),
                     Array.Empty(Of BatchItemResult)())
        Dim text As String = BatchReportCommands.CopyText(selected, all)
        If text.Length = 0 Then Return

        Try
            Clipboard.SetText(text)
        Catch ex As Exception
            AppFileLogger.LogException("Batch report: copying to the clipboard", ex)
        End Try
    End Sub

    ''' <summary>Opens a folder window on the first selected row's file. A row whose file
    ''' has already gone somewhere else falls back to its folder; a row from nowhere
    ''' stays a click that does nothing but log.</summary>
    Private Sub ShowFirstSelectedInFolder()
        If list.SelectedItems.Count > 0 Then
            BatchReportCommands.ShowInFolder(DirectCast(list.SelectedItems(0).Tag, BatchItemResult))
        End If
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        ' WinForms never scales a ListView's column widths; they are logical 96-dpi pixels until the window has its DPI.
        list.Columns(0).Width = DialogLayout.Device(list, 280)
        list.Columns(1).Width = DialogLayout.Device(list, 100)
        list.Columns(2).Width = DialogLayout.Device(list, 300)
        ' The window is 720 x 460 logical pixels: on a small laptop screen at a high scale that is larger than the
        ' monitor, so it is kept on the working area (the row below wraps its buttons to the width left).
        DialogLayout.ClampToWorkingArea(Me)
    End Sub

End Class
#End If
