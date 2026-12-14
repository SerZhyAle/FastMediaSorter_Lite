#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Windows
Imports Sza.UiKit.Model

''' <summary>Named layout-probe scenes for window <c>photo-compare</c> (FMSWIN-0823).</summary>
Friend NotInheritable Class PhotoCompareScenes

    Private Sub New()
    End Sub

    Friend Shared ReadOnly StateNames As String() = {
        "default", "unlinked", "one-missing"
    }

    Friend Shared Function All() As ProbeSceneSpec()
        Dim list(StateNames.Length - 1) As ProbeSceneSpec
        For i As Integer = 0 To StateNames.Length - 1
            Dim state As String = StateNames(i)
            list(i) = New ProbeSceneSpec(state,
                Sub(el As FrameworkElement)
                    Dim body As PhotoCompareBody = TryCast(el, PhotoCompareBody)
                    If body IsNot Nothing Then body.ApplyProbeScene(state)
                End Sub)
        Next
        Return list
    End Function

End Class
#End If
