Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic

Namespace Gestures

    Public NotInheritable Class MouseGesture

        Public ReadOnly Property Step1 As GestureDirection
        Public ReadOnly Property Step2 As GestureDirection
        Public ReadOnly Property Code As String
        Public ReadOnly Property Glyph As String
        Public ReadOnly Property DisplayName As String

        Public Sub New(first As GestureDirection, Optional second As GestureDirection = GestureDirection.None)
            Step1 = first
            Step2 = second

            Dim c1 = GestureDirectionExtensions.ToCode(first)
            Dim c2 = If(second <> GestureDirection.None, GestureDirectionExtensions.ToCode(second), "")
            Code = c1 & c2

            Dim g1 = GestureDirectionExtensions.ToGlyph(first)
            Dim g2 = If(second <> GestureDirection.None, " " & GestureDirectionExtensions.ToGlyph(second), "")
            Glyph = g1 & g2

            Dim n1 = GestureDirectionExtensions.ToLocalizedName(first)
            Dim n2 = If(second <> GestureDirection.None, "-" & GestureDirectionExtensions.ToLocalizedName(second), "")
            DisplayName = n1 & n2
        End Sub

        Public Shared Function FromCode(code As String) As MouseGesture
            If String.IsNullOrEmpty(code) Then Return Nothing
            Dim trimmed = code.Trim().ToUpperInvariant()
            If trimmed.Length = 1 Then
                Dim d1 = GestureDirectionExtensions.FromCode(trimmed(0))
                If d1 <> GestureDirection.None Then Return New MouseGesture(d1)
            ElseIf trimmed.Length = 2 Then
                Dim d1 = GestureDirectionExtensions.FromCode(trimmed(0))
                Dim d2 = GestureDirectionExtensions.FromCode(trimmed(1))
                If d1 <> GestureDirection.None AndAlso d2 <> GestureDirection.None Then
                    Return New MouseGesture(d1, d2)
                End If
            End If
            Return Nothing
        End Function

        Public Shared Function StandardGestures() As IReadOnlyList(Of MouseGesture)
            Dim list As New List(Of MouseGesture)()
            ' 1-step gestures
            list.Add(New MouseGesture(GestureDirection.Right))
            list.Add(New MouseGesture(GestureDirection.Left))
            list.Add(New MouseGesture(GestureDirection.Up))
            list.Add(New MouseGesture(GestureDirection.Down))

            ' 2-step gestures
            Dim directions = {GestureDirection.Up, GestureDirection.Down, GestureDirection.Left, GestureDirection.Right}
            For Each d1 In directions
                For Each d2 In directions
                    If d1 <> d2 Then
                        list.Add(New MouseGesture(d1, d2))
                    End If
                Next
            Next
            Return list
        End Function

        ''' <summary>The direction names in the interface language, joined with a hyphen (a screen shows this;
        ''' <see cref="DisplayName"/> is the Russian source text, which is the localization key).</summary>
        Public ReadOnly Property LocalizedDisplayName As String
            Get
                Dim n1 As String = Localization.T(GestureDirectionExtensions.ToLocalizedName(Step1))
                If Step2 = GestureDirection.None Then Return n1
                Dim n2 As String = Localization.T(GestureDirectionExtensions.ToLocalizedName(Step2))
                Return String.Join("-", n1, n2)
            End Get
        End Property

        Public Overrides Function ToString() As String
            Return Glyph & "  " & LocalizedDisplayName & " (" & Code & ")"
        End Function

    End Class

End Namespace
