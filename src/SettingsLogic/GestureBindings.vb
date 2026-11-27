#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports fmsl.Gestures

''' <summary>
''' The gesture map the gestures dialog edits (gesture code -> action id of <c>GestureActionCatalog</c>): the 16
''' gestures in their order, the defaults, the action of one gesture and the map after a pick. Moved out of
''' <c>Gestures_Form</c> so the kit page and the old dialog run one implementation (FMSWIN-0393 specs/21 slice
''' 21-A1). Pure: the stored map is what <c>ModernViewerPreferences.SetGestureBindings</c> takes.
''' </summary>
Friend NotInheritable Class GestureBindings

    Private Sub New()
    End Sub

    ''' <summary>The action id that stands for "no action".</summary>
    Friend Const NoAction As String = "None"

    ''' <summary>The 16 gestures, four one-step ones then the twelve two-step ones.</summary>
    Friend Shared Function Rows() As MouseGesture()
        Return MouseGesture.StandardGestures().ToArray()
    End Function

    ''' <summary>The factory map; a gesture it does not name has no action.</summary>
    Friend Shared Function Defaults() As Dictionary(Of String, String)
        Return GestureActionCatalog.GetDefaultBindings()
    End Function

    ''' <summary>The action of <paramref name="gestureCode"/> in <paramref name="map"/>, or <see cref="NoAction"/>
    ''' when the map has none (the reading of <c>Gestures_Form.Fill</c>).</summary>
    Friend Shared Function ActionOf(map As Dictionary(Of String, String), gestureCode As String) As String
        If map Is Nothing OrElse String.IsNullOrEmpty(gestureCode) Then Return NoAction
        Dim actionId As String = Nothing
        For Each pair As KeyValuePair(Of String, String) In map
            If String.Equals(pair.Key, gestureCode, StringComparison.OrdinalIgnoreCase) Then
                actionId = pair.Value
                Exit For
            End If
        Next
        Return If(String.IsNullOrEmpty(actionId), NoAction, actionId)
    End Function

    ''' <summary>A copy of <paramref name="map"/> in which <paramref name="gestureCode"/> does
    ''' <paramref name="actionId"/> - the full map is stored, as the dialog always stored it.</summary>
    Friend Shared Function WithAction(map As Dictionary(Of String, String), gestureCode As String, actionId As String) As Dictionary(Of String, String)
        Dim copy As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        If map IsNot Nothing Then
            For Each pair As KeyValuePair(Of String, String) In map
                copy(pair.Key) = pair.Value
            Next
        End If
        If Not String.IsNullOrEmpty(gestureCode) Then copy(gestureCode) = If(String.IsNullOrEmpty(actionId), NoAction, actionId)
        Return copy
    End Function

End Class
#End If
