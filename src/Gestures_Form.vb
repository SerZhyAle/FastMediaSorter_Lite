#If Not NETFRAMEWORK Then
Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Drawing
Imports System.Windows.Forms
Imports fmsl.Gestures

''' <summary>
''' Interactive settings dialog for configuring single-step and two-step mouse gestures.
''' </summary>
Public NotInheritable Class Gestures_Form
    Inherits Form

    Private ReadOnly grid As New ListView()
    Private ReadOnly cmbActions As New ComboBox()
    Private ReadOnly lblAction As New Label()
    Private ReadOnly btnAssign As New Button()
    Private ReadOnly btnResetAll As New Button()
    Private ReadOnly btnOk As New Button()
    Private ReadOnly btnCancel As New Button()

    Private ReadOnly working As Dictionary(Of String, String)
    Private ui_Font As Font

    Public ReadOnly Property Result As Dictionary(Of String, String)
        Get
            Return working
        End Get
    End Property

    Public Sub New(current As Dictionary(Of String, String))
        working = New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        If current IsNot Nothing Then
            For Each pair In current
                working(pair.Key) = pair.Value
            Next
        Else
            Dim defaults = GestureActionCatalog.GetDefaultBindings()
            For Each pair In defaults
                working(pair.Key) = pair.Value
            Next
        End If

        Build()
        Fill()
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        MyBase.Dispose(disposing)
        If disposing AndAlso ui_Font IsNot Nothing Then
            ui_Font.Dispose()
            ui_Font = Nothing
        End If
    End Sub

    Private Sub Build()
        Me.Text = Localization.T("Настройка жестов мыши")
        Me.FormBorderStyle = FormBorderStyle.FixedDialog
        Me.MaximizeBox = False
        Me.MinimizeBox = False
        Me.ShowInTaskbar = False
        Me.StartPosition = FormStartPosition.CenterParent
        Me.ClientSize = New Size(540, 480)

        ui_Font = New Font(SystemFonts.MessageBoxFont.FontFamily, 9.0F)
        Me.Font = ui_Font

        grid.View = View.Details
        grid.FullRowSelect = True
        grid.MultiSelect = False
        grid.HideSelection = False
        grid.HeaderStyle = ColumnHeaderStyle.Nonclickable
        grid.Bounds = New Rectangle(16, 16, 508, 330)
        grid.Columns.Add(Localization.T("Жест"), 180)
        grid.Columns.Add(Localization.T("Назначенное действие"), 300)
        AddHandler grid.SelectedIndexChanged, AddressOf OnGridSelectionChanged

        lblAction.Text = Localization.T("Действие для выбранного жеста:")
        lblAction.Bounds = New Rectangle(16, 355, 300, 20)

        cmbActions.DropDownStyle = ComboBoxStyle.DropDownList
        cmbActions.Bounds = New Rectangle(16, 378, 380, 26)
        For Each spec In GestureActionCatalog.AllActions()
            cmbActions.Items.Add(spec)
        Next
        AddHandler cmbActions.SelectedIndexChanged, AddressOf OnActionSelected

        btnAssign.Text = Localization.T("Назначить")
        btnAssign.Bounds = New Rectangle(404, 377, 120, 28)
        AddHandler btnAssign.Click, AddressOf OnAssignClicked

        btnResetAll.Text = Localization.T("По умолчанию")
        btnResetAll.Bounds = New Rectangle(16, 430, 140, 30)
        AddHandler btnResetAll.Click, AddressOf OnResetAllClicked

        btnOk.Text = Localization.T("ОК")
        btnOk.DialogResult = DialogResult.OK
        btnOk.Bounds = New Rectangle(336, 430, 90, 30)

        btnCancel.Text = Localization.T("Отмена")
        btnCancel.DialogResult = DialogResult.Cancel
        btnCancel.Bounds = New Rectangle(434, 430, 90, 30)

        Me.AcceptButton = btnOk
        Me.CancelButton = btnCancel

        Me.Controls.AddRange({grid, lblAction, cmbActions, btnAssign, btnResetAll, btnOk, btnCancel})
    End Sub

    Private Sub Fill()
        grid.BeginUpdate()
        grid.Items.Clear()

        Dim gestures = GestureBindings.Rows()
        For Each g In gestures
            Dim item As New ListViewItem(g.ToString())
            item.Tag = g

            Dim actionId As String = GestureBindings.ActionOf(working, g.Code)
            Dim title = GestureActionCatalog.GetActionTitle(actionId)
            item.SubItems.Add(title)

            grid.Items.Add(item)
        Next

        grid.EndUpdate()
        If grid.Items.Count > 0 Then grid.Items(0).Selected = True
    End Sub

    Private Sub OnGridSelectionChanged(sender As Object, e As EventArgs)
        If grid.SelectedItems.Count = 0 Then Return
        Dim item = grid.SelectedItems(0)
        Dim g = TryCast(item.Tag, MouseGesture)
        If g Is Nothing Then Return

        Dim actionId As String = Nothing
        If Not working.TryGetValue(g.Code, actionId) Then actionId = "None"

        For i As Integer = 0 To cmbActions.Items.Count - 1
            Dim spec = TryCast(cmbActions.Items(i), GestureActionSpec)
            If spec IsNot Nothing AndAlso String.Equals(spec.Id, actionId, StringComparison.OrdinalIgnoreCase) Then
                cmbActions.SelectedIndex = i
                Exit For
            End If
        Next
    End Sub

    Private Sub OnActionSelected(sender As Object, e As EventArgs)
        ' Auto-assign on combo pick
        AssignSelectedAction()
    End Sub

    Private Sub OnAssignClicked(sender As Object, e As EventArgs)
        AssignSelectedAction()
    End Sub

    Private Sub AssignSelectedAction()
        If grid.SelectedItems.Count = 0 Then Return
        Dim item = grid.SelectedItems(0)
        Dim g = TryCast(item.Tag, MouseGesture)
        If g Is Nothing Then Return

        Dim selectedSpec = TryCast(cmbActions.SelectedItem, GestureActionSpec)
        If selectedSpec Is Nothing Then Return

        ' The class returns the stored map as a copy; `working` is the one map Result hands out, so it takes the copy's entries.
        Dim stored = GestureBindings.WithAction(working, g.Code, selectedSpec.Id)
        working.Clear()
        For Each kvp In stored
            working(kvp.Key) = kvp.Value
        Next
        item.SubItems(1).Text = selectedSpec.LocalizedTitle
    End Sub

    Private Sub OnResetAllClicked(sender As Object, e As EventArgs)
        working.Clear()
        Dim defaults = GestureBindings.Defaults()
        For Each kvp In defaults
            working(kvp.Key) = kvp.Value
        Next
        Fill()
    End Sub

End Class
#End If
