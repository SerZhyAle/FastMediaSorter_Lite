#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Drawing
Imports System.Windows.Forms

' NOT IN THE x86 VIEWER (owner decision, 2026-07-16). Share cannot work there at all:
' the Companion app this button opens is net10.0-windows x64 and does not start on
' Windows 7/8.1 or 32-bit Windows - the very machines the x86 exe serves. See the
' header of Main_Form.ShareLauncher.vb for why the gate is NETFRAMEWORK rather than a
' separate FEATURE_FULL constant.

' The modern layout moves this runtime button into its Server and resources page.
Partial Public Class Table_Form

    Private btn_Share_Manager As Button
    Private _shareLauncherBuilt As Boolean

    ''' <summary>Adds the button once. Called from PrepareForDisplay.</summary>
    Private Sub BuildShareLauncherButtonIfNeeded()
        If _shareLauncherBuilt Then Return
        If grp_Integration Is Nothing Then Return
        _shareLauncherBuilt = True

        grp_Integration.Height = 150

        btn_Share_Manager = New Button With {
            .Location = New Point(16, 100),
            .Size = New Size(624, 34),
            .UseVisualStyleBackColor = True
        }
        AddHandler btn_Share_Manager.Click, AddressOf OnShareManagerClick
        grp_Integration.Controls.Add(btn_Share_Manager)
    End Sub

    Private Sub OnShareManagerClick(sender As Object, e As EventArgs)
        Try
            Main_Form.OpenShareManagerWindow()
        Catch ex As Exception
            AppFileLogger.LogException("Table_Form share-manager click", ex)
        End Try
    End Sub

    ''' <summary>Re-localizes the button text. Called from PrepareForDisplay (which
    ''' LngCh already re-runs on every language switch).</summary>
    Private Sub LocalizeShareLauncherButton()
        If btn_Share_Manager Is Nothing Then Return
        btn_Share_Manager.Text = Localization.T("Общий доступ, расписание и обмен..")
    End Sub

    Private Function FitShareLauncherColumn(row As ModernSettingRow, rowWidth As Integer, columnWidth As Integer) As Integer
        ' The launcher names three destinations. Let its wrapping description use less of the row
        ' when the translated command needs more room than the shared grid reserves.
        Const minimumCaptionWidth As Integer = 96
        Dim spaceForButton As Integer = rowWidth - Sp(SettingsRowGridRules.RowColumnInsets + minimumCaptionWidth)
        Return Math.Max(columnWidth, Math.Min(MeasureModernEditorControl(row), spaceForButton))
    End Function

End Class
#End If
