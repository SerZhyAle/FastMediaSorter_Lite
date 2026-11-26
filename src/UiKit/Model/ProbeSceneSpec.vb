Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Windows

Namespace Model

    ''' <summary>A named state and its optional UI-thread preparation after the first layout pass.</summary>
    Public NotInheritable Class ProbeSceneSpec
        Public Sub New(state As String, prepare As Action(Of FrameworkElement))
            If String.IsNullOrEmpty(state) Then Throw New ArgumentException("A scene state is required.", NameOf(state))
            Me.State = state
            Me.Prepare = prepare
        End Sub

        Public ReadOnly Property State As String
        Public ReadOnly Property Prepare As Action(Of FrameworkElement)
    End Class

End Namespace
