Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Namespace Gestures

    Public Enum GestureDirection
        None = 0
        Up
        Down
        Left
        Right
    End Enum

    Public Module GestureDirectionExtensions

        Public Function ToGlyph(direction As GestureDirection) As String
            Select Case direction
                Case GestureDirection.Up : Return "↑"
                Case GestureDirection.Down : Return "↓"
                Case GestureDirection.Left : Return "←"
                Case GestureDirection.Right : Return "→"
                Case Else : Return ""
            End Select
        End Function

        Public Function ToCode(direction As GestureDirection) As String
            Select Case direction
                Case GestureDirection.Up : Return "U"
                Case GestureDirection.Down : Return "D"
                Case GestureDirection.Left : Return "L"
                Case GestureDirection.Right : Return "R"
                Case Else : Return ""
            End Select
        End Function

        Public Function FromCode(code As Char) As GestureDirection
            Select Case Char.ToUpperInvariant(code)
                Case "U"c : Return GestureDirection.Up
                Case "D"c : Return GestureDirection.Down
                Case "L"c : Return GestureDirection.Left
                Case "R"c : Return GestureDirection.Right
                Case Else : Return GestureDirection.None
            End Select
        End Function

        Public Function ToLocalizedName(direction As GestureDirection) As String
            Select Case direction
                Case GestureDirection.Up : Return "Вверх"
                Case GestureDirection.Down : Return "Вниз"
                Case GestureDirection.Left : Return "Влево"
                Case GestureDirection.Right : Return "Вправо"
                Case Else : Return ""
            End Select
        End Function

    End Module

End Namespace
