#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Windows
Imports Sza.UiKit.Model

''' <summary>
''' Named layout-probe scenes for window <c>editor</c> (slice 23-O).
''' </summary>
Friend NotInheritable Class EditorScenes

    Private Sub New()
    End Sub

    Friend Shared ReadOnly StateNames As String() = {
        "default", "changed", "crop", "refused", "saving", "failed", "steps-dropped", "adjust"
    }

    Friend Shared Function All() As ProbeSceneSpec()
        Dim list(StateNames.Length - 1) As ProbeSceneSpec
        For i As Integer = 0 To StateNames.Length - 1
            Dim state As String = StateNames(i)
            list(i) = New ProbeSceneSpec(state,
                Sub(el As FrameworkElement)
                    Dim body As EditorBody = TryCast(el, EditorBody)
                    If body IsNot Nothing Then body.ApplyProbeScene(state)
                End Sub)
        Next
        Return list
    End Function

End Class
#End If
