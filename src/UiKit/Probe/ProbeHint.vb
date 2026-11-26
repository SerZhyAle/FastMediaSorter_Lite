Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Windows

Namespace Probe

    <Flags>
    Public Enum ProbeAllow
        None = 0
        Trim = 1
        Overlap = 2
        SmallTarget = 4
        HScroll = 8
        OffGrid = 16
        Decorative = 32
    End Enum

    ''' <summary>Template annotations read by the layout probe.</summary>
    Public NotInheritable Class ProbeHint
        Public Shared ReadOnly AllowProperty As DependencyProperty =
            DependencyProperty.RegisterAttached("Allow", GetType(ProbeAllow), GetType(ProbeHint),
                New FrameworkPropertyMetadata(ProbeAllow.None, FrameworkPropertyMetadataOptions.Inherits))

        Public Shared ReadOnly SizeTokenProperty As DependencyProperty =
            DependencyProperty.RegisterAttached("SizeToken", GetType(String), GetType(ProbeHint),
                New FrameworkPropertyMetadata(String.Empty))

        Private Sub New()
        End Sub

        Public Shared Function GetAllow(element As DependencyObject) As ProbeAllow
            Return DirectCast(element.GetValue(AllowProperty), ProbeAllow)
        End Function

        Public Shared Sub SetAllow(element As DependencyObject, value As ProbeAllow)
            element.SetValue(AllowProperty, value)
        End Sub

        Public Shared Function GetSizeToken(element As DependencyObject) As String
            Return DirectCast(element.GetValue(SizeTokenProperty), String)
        End Function

        Public Shared Sub SetSizeToken(element As DependencyObject, value As String)
            element.SetValue(SizeTokenProperty, value)
        End Sub
    End Class

End Namespace
