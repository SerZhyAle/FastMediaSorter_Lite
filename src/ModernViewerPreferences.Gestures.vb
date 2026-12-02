#If Not NETFRAMEWORK Then
Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System.Globalization
Imports System.Text.Json
Imports System.Collections.Generic
Imports fmsl.Gestures

Partial Public NotInheritable Class ModernViewerPreferences

    Public Const GesturesThresholdMin As Integer = 15
    Public Const GesturesThresholdMax As Integer = 60

    Public Property GesturesEnabled As Boolean = True
    Public Property GesturesTriggerButton As String = "Right"
    Public Property GesturesThreshold As Integer = 25
    Public Property GesturesShowHud As Boolean = True
    Public Property GesturesShowTrail As Boolean = True
    Public Property GesturesMapJson As String = ""

    Friend Shared ReadOnly GesturePreferenceNames As String() = {
        "GesturesEnabled", "GesturesTriggerButton", "GesturesThreshold",
        "GesturesShowHud", "GesturesShowTrail", "GesturesMapJson"
    }

    Private Sub LoadGesturePreferences()
        GesturesEnabled = ReadBool("GesturesEnabled", True)
        GesturesTriggerButton = ReadString("GesturesTriggerButton", "Right")
        GesturesThreshold = ReadInt("GesturesThreshold", 25, GesturesThresholdMin, GesturesThresholdMax)
        GesturesShowHud = ReadBool("GesturesShowHud", True)
        GesturesShowTrail = ReadBool("GesturesShowTrail", True)
        GesturesMapJson = ReadString("GesturesMapJson", "")
        NormalizeGesturePreferences()
    End Sub

    Private Sub SaveGesturePreferences()
        NormalizeGesturePreferences()
        WriteBool("GesturesEnabled", GesturesEnabled)
        WriteString("GesturesTriggerButton", GesturesTriggerButton)
        WriteString("GesturesThreshold", GesturesThreshold.ToString(CultureInfo.InvariantCulture))
        WriteBool("GesturesShowHud", GesturesShowHud)
        WriteBool("GesturesShowTrail", GesturesShowTrail)
        WriteString("GesturesMapJson", GesturesMapJson)
    End Sub

    Friend Sub NormalizeGesturePreferences()
        GesturesThreshold = Clamp(GesturesThreshold, GesturesThresholdMin, GesturesThresholdMax)
        GesturesTriggerButton = Choice(GesturesTriggerButton, "Right", "Right", "Left", "Middle")
        GesturesMapJson = NormalizeGestureMapJson(GesturesMapJson)
    End Sub

    Private Shared Function NormalizeGestureMapJson(value As String) As String
        If String.IsNullOrWhiteSpace(value) Then Return String.Empty
        Try
            Using doc As JsonDocument = JsonDocument.Parse(value)
                If doc.RootElement.ValueKind = JsonValueKind.Object Then Return doc.RootElement.GetRawText()
            End Using
        Catch
        End Try
        Return String.Empty
    End Function

    Public Function GetGestureBindings() As Dictionary(Of String, String)
        Dim defaults = GestureActionCatalog.GetDefaultBindings()
        If String.IsNullOrWhiteSpace(GesturesMapJson) Then Return defaults

        Try
            Dim loaded = JsonSerializer.Deserialize(Of Dictionary(Of String, String))(GesturesMapJson)
            If loaded IsNot Nothing Then
                For Each kvp In loaded
                    If Not String.IsNullOrWhiteSpace(kvp.Key) AndAlso Not String.IsNullOrWhiteSpace(kvp.Value) Then
                        defaults(kvp.Key.ToUpperInvariant()) = kvp.Value
                    End If
                Next
            End If
        Catch ex As Exception
            ' Fallback to defaults on parse failure
        End Try

        Return defaults
    End Function

    Public Sub SetGestureBindings(bindings As Dictionary(Of String, String))
        If bindings Is Nothing Then
            GesturesMapJson = ""
            Return
        End If
        Try
            GesturesMapJson = JsonSerializer.Serialize(bindings)
        Catch ex As Exception
            GesturesMapJson = ""
        End Try
    End Sub

    Public Function GetActionForGesture(gestureCode As String) As String
        If String.IsNullOrWhiteSpace(gestureCode) Then Return "None"
        Dim map = GetGestureBindings()
        Dim action As String = Nothing
        If map.TryGetValue(gestureCode.ToUpperInvariant(), action) Then
            Return action
        End If
        Return "None"
    End Function

End Class
#End If
