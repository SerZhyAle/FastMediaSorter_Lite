#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Windows
Imports Fms.UiKit.Model

''' <summary>Named layout-probe scenes for window <c>files</c> (slices 23-H to 23-Q).</summary>
Friend NotInheritable Class FilePanelScenes

    Private Sub New()
    End Sub

    Friend Shared ReadOnly StateNames As String() = {
        "default", "empty", "loading", "failed", "selected", "columns-all",
        "places-devices", "places-loading", "places-hidden", "menu-selection", "disabled-triage",
        "two-panes", "filter", "filter-empty", "mode-list", "menu-view", "mode-thumbs", "mode-thumbs-256",
        "legend-states", "legend-empty", "operation", "report", "busy"
    }

    Friend Shared Function All() As ProbeSceneSpec()
        Dim scenes(StateNames.Length - 1) As ProbeSceneSpec
        For i As Integer = 0 To StateNames.Length - 1
            Dim state As String = StateNames(i)
            scenes(i) = New ProbeSceneSpec(state,
                Sub(el As FrameworkElement)
                    Dim body As FilePanelBody = TryCast(el, FilePanelBody)
                    If body IsNot Nothing Then body.ApplyProbeScene(state)
                End Sub)
        Next
        Return scenes
    End Function

End Class
#End If
