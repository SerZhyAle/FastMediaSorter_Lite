Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Namespace Probe

    Friend NotInheritable Class ProbeOptions
        Friend Property Tolerance As Double = 0.5
        Friend Property FrameWidth As Double = 16.0
        Friend Property FrameHeight As Double = 39.0
        Friend Property BlankShare As Double = 1.0 / 3.0
        Friend Property AssertRemeasure As Boolean = False
        Friend Property DataState As Boolean = False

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
