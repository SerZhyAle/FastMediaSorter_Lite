Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports Sza.UiKit.Model

Namespace Probe

    Friend NotInheritable Class ProbeOptions
        Friend Property Tolerance As Double = 0.5
        Friend Property FrameWidth As Double = 16.0
        Friend Property FrameHeight As Double = 39.0
        Friend Property BlankShare As Double = 1.0 / 3.0
        Friend Property AssertRemeasure As Boolean = False
        Friend Property DataState As Boolean = False
        Friend Property AfterAnswer As Boolean
        Friend Property AnswerTimeout As TimeSpan = TimeSpan.FromSeconds(2)

        Friend Function BuildDialog(scene As DialogScene, state As String) As DialogSpec
            Dim scripted As DialogSpec = Nothing
            If Not String.IsNullOrEmpty(state) AndAlso state <> "default" Then
                scripted = scene.BuildAfterAnswer?.Invoke(state)
            End If
            AfterAnswer = scripted IsNot Nothing
            Return If(scripted, scene.Build?.Invoke(state))
        End Function

        Friend Shared ReadOnly Property [Default] As ProbeOptions
            Get
                Return New ProbeOptions()
            End Get
        End Property

        Friend Function Clone() As ProbeOptions
            Return DirectCast(MemberwiseClone(), ProbeOptions)
        End Function
    End Class

End Namespace
