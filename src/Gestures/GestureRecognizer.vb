Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System.Drawing
Imports System.Windows.Forms
Imports System.Collections.Generic

Namespace Gestures

    Public NotInheritable Class GestureRecognizer

        Public Const DefaultMinDistance As Integer = 25

        Private trackingActive As Boolean = False
        Private startPoint As Point
        Private pivotPoint As Point
        Private step1 As GestureDirection = GestureDirection.None
        Private step2 As GestureDirection = GestureDirection.None
        Private gestureTriggerButton As MouseButtons = MouseButtons.Right
        Private ReadOnly recordedPoints As New List(Of Point)()

        Public Property MinDistance As Integer = DefaultMinDistance

        Public Property TriggerButton As MouseButtons
            Get
                Return gestureTriggerButton
            End Get
            Set(value As MouseButtons)
                gestureTriggerButton = value
            End Set
        End Property

        Public ReadOnly Property IsActive As Boolean
            Get
                Return trackingActive AndAlso (step1 <> GestureDirection.None)
            End Get
        End Property

        Public ReadOnly Property IsTracking As Boolean
            Get
                Return trackingActive
            End Get
        End Property

        Public ReadOnly Property CurrentGestureCode As String
            Get
                Return GetGestureCode()
            End Get
        End Property

        Public ReadOnly Property Points As IReadOnlyList(Of Point)
            Get
                Return recordedPoints
            End Get
        End Property

        Public Sub OnMouseDown(button As MouseButtons, location As Point)
            If button <> gestureTriggerButton Then Return
            trackingActive = True
            startPoint = location
            pivotPoint = location
            step1 = GestureDirection.None
            step2 = GestureDirection.None
            recordedPoints.Clear()
            recordedPoints.Add(location)
        End Sub

        Public Function OnMouseMove(location As Point, ByRef recognizedCode As String) As Boolean
            If Not trackingActive Then
                recognizedCode = String.Empty
                Return False
            End If

            recordedPoints.Add(location)

            If step1 = GestureDirection.None Then
                Dim dx As Integer = location.X - startPoint.X
                Dim dy As Integer = location.Y - startPoint.Y
                Dim distance As Double = Math.Sqrt(dx * dx + dy * dy)

                If distance >= MinDistance Then
                    step1 = VectorToDirection(dx, dy)
                    pivotPoint = location
                End If
            ElseIf step2 = GestureDirection.None Then
                Dim dx As Integer = location.X - pivotPoint.X
                Dim dy As Integer = location.Y - pivotPoint.Y
                Dim distance As Double = Math.Sqrt(dx * dx + dy * dy)

                If distance >= MinDistance Then
                    Dim candidate As GestureDirection = VectorToDirection(dx, dy)
                    If candidate <> step1 Then
                        step2 = candidate
                        pivotPoint = location
                    Else
                        ' Continuing in same direction - update pivot point to extend baseline
                        pivotPoint = location
                    End If
                End If
            End If

            recognizedCode = GetGestureCode()
            Return (step1 <> GestureDirection.None)
        End Function

        Public Function OnMouseUp(button As MouseButtons, location As Point, ByRef executedCode As String) As Boolean
            If Not trackingActive OrElse button <> gestureTriggerButton Then
                executedCode = String.Empty
                Return False
            End If

            trackingActive = False
            executedCode = GetGestureCode()
            Dim wasGesture As Boolean = (step1 <> GestureDirection.None)

            ' Reset state
            step1 = GestureDirection.None
            step2 = GestureDirection.None
            recordedPoints.Clear()

            Return wasGesture
        End Function

        Public Sub Cancel()
            trackingActive = False
            step1 = GestureDirection.None
            step2 = GestureDirection.None
            recordedPoints.Clear()
        End Sub

        Private Function GetGestureCode() As String
            If step1 = GestureDirection.None Then Return String.Empty
            Dim s1 = GestureDirectionExtensions.ToCode(step1)
            Dim s2 = If(step2 <> GestureDirection.None, GestureDirectionExtensions.ToCode(step2), "")
            Return s1 & s2
        End Function

        Public Shared Function VectorToDirection(dx As Integer, dy As Integer) As GestureDirection
            ' Angle in degrees (-180 to +180). Screen Y increases downwards.
            Dim angle As Double = Math.Atan2(dy, dx) * (180.0 / Math.PI)
            If angle >= -45.0 AndAlso angle < 45.0 Then
                Return GestureDirection.Right
            ElseIf angle >= 45.0 AndAlso angle < 135.0 Then
                Return GestureDirection.Down
            ElseIf angle >= -135.0 AndAlso angle < -45.0 Then
                Return GestureDirection.Up
            Else
                Return GestureDirection.Left
            End If
        End Function

    End Class

End Namespace
