Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Threading.Tasks

''' <summary>One plain choice row for <see cref="LiveSourceCatalog"/> (no UI or kit type).</summary>
Friend NotInheritable Class ChoiceRecord

    Friend Sub New(id As String, text As String)
        Me.Id = If(id, "")
        Me.Text = If(text, "")
    End Sub

    Friend ReadOnly Property Id As String
    Friend ReadOnly Property Text As String

End Class

''' <summary>Device and window lists for the live broadcast page (FMSWIN-0393 stage 16-A1c / 16-D2,
''' structure/sm-broadcasts.md 10.3). Reads nothing at construction and nothing inside getters: every enumeration
''' happens only when a <c>Fill*Async</c> method is called by a person's act.</summary>
Friend NotInheritable Class LiveSourceCatalog

    Private ReadOnly _gate As New Object()
    Private ReadOnly _enumerateMonitors As Func(Of List(Of LiveScreenMonitor))
    Private ReadOnly _enumerateWindows As Func(Of List(Of LiveWindowChoice))
    Private ReadOnly _enumerateCameras As Func(Of List(Of LiveCameraDevice))
    Private ReadOnly _enumerateModes As Func(Of Integer, List(Of LiveCameraMode))

    Private _monitors As List(Of LiveScreenMonitor) = New List(Of LiveScreenMonitor)()
    Private _windows As List(Of LiveWindowChoice) = New List(Of LiveWindowChoice)()
    Private _windowsFilled As Boolean
    Private _cameras As List(Of LiveCameraDevice) = New List(Of LiveCameraDevice)()
    Private ReadOnly _modesByCamera As New Dictionary(Of Integer, List(Of LiveCameraMode))()

    Friend Sub New(Optional enumerateMonitors As Func(Of List(Of LiveScreenMonitor)) = Nothing,
                   Optional enumerateWindows As Func(Of List(Of LiveWindowChoice)) = Nothing,
                   Optional enumerateCameras As Func(Of List(Of LiveCameraDevice)) = Nothing,
                   Optional enumerateModes As Func(Of Integer, List(Of LiveCameraMode)) = Nothing)
        _enumerateMonitors = If(enumerateMonitors, AddressOf ScreenCaptureSource.EnumerateMonitors)
        _enumerateWindows = If(enumerateWindows, AddressOf DefaultEnumerateWindows)
        _enumerateCameras = If(enumerateCameras, AddressOf CameraCaptureSource.EnumerateCameras)
        _enumerateModes = If(enumerateModes, AddressOf CameraCaptureSource.EnumerateModes)
    End Sub

    ''' <summary>Raised at the end of each fill (on the fill's thread; 16-D2).</summary>
    Friend Event Filled As Action

    Private Shared Function DefaultEnumerateWindows() As List(Of LiveWindowChoice)
        Return LiveWindowCatalog.Pick(LiveWindowEnumerator.Enumerate(), Environment.ProcessId)
    End Function

    Friend Function Monitors() As IReadOnlyList(Of ChoiceRecord)
        Dim snap As List(Of LiveScreenMonitor)
        SyncLock _gate
            snap = New List(Of LiveScreenMonitor)(_monitors)
        End SyncLock
        Dim list As New List(Of ChoiceRecord)(snap.Count)
        For Each m As LiveScreenMonitor In snap
            Dim text As String = Localization.TF("Экран {0} - {1}x{2}", m.Index + 1, m.Width, m.Height)
            If m.IsPrimary Then text &= " " & Localization.T("(основной)")
            list.Add(New ChoiceRecord(m.Index.ToString(CultureInfo.InvariantCulture), text))
        Next
        Return list
    End Function

    Friend Function Windows(keepTitle As String, keepProcess As String) As IReadOnlyList(Of ChoiceRecord)
        Dim snap As List(Of LiveWindowChoice)
        SyncLock _gate
            snap = New List(Of LiveWindowChoice)(_windows)
        End SyncLock
        Dim list As New List(Of ChoiceRecord)(snap.Count + 1)
        list.Add(New ChoiceRecord("", Localization.T("Нет, весь экран")))
        ' LiveWindowCatalog.Find is kept on the read path so callers can confirm whether a stored identity survives.
        If Not String.IsNullOrEmpty(keepTitle) OrElse Not String.IsNullOrEmpty(keepProcess) Then
            Dim matched As LiveWindowChoice = LiveWindowCatalog.Find(snap, keepTitle, keepProcess)
            If matched Is Nothing Then
                ' Absent windows stay out of the list; the caller falls back to "" ("Нет, весь экран").
            End If
        End If
        ' The title alone is what a person knows a window by; the program name only separates two equal titles.
        For i As Integer = 0 To snap.Count - 1
            Dim title As String = snap(i).Title
            Dim duplicated As Boolean = snap.Where(Function(w) String.Equals(w.Title, title, StringComparison.Ordinal)).Skip(1).Any()
            list.Add(New ChoiceRecord(i.ToString(CultureInfo.InvariantCulture), If(duplicated, snap(i).Label, title)))
        Next
        Return list
    End Function

    Friend Function WindowAt(id As String) As LiveWindowChoice
        If String.IsNullOrEmpty(id) Then Return Nothing
        Dim idx As Integer
        If Not Integer.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, idx) Then Return Nothing
        SyncLock _gate
            If idx < 0 OrElse idx >= _windows.Count Then Return Nothing
            Return _windows(idx)
        End SyncLock
    End Function

    ''' <summary>True once <see cref="FillScreenAsync"/> (or <see cref="SeedForTest"/>) has populated the window list.</summary>
    Friend ReadOnly Property HasWindowsSnapshot As Boolean
        Get
            SyncLock _gate
                Return _windowsFilled
            End SyncLock
        End Get
    End Property

    ''' <summary>Returns the choice id matching the stored window identity (title exact, process case-insensitive),
    ''' or "" when no window is stored or the window is absent from the snapshot.</summary>
    Friend Function FindWindowId(title As String, processName As String) As String
        If String.IsNullOrEmpty(title) Then Return ""
        Dim snap As List(Of LiveWindowChoice)
        SyncLock _gate
            snap = New List(Of LiveWindowChoice)(_windows)
        End SyncLock
        Dim matched As LiveWindowChoice = LiveWindowCatalog.Find(snap, title, processName)
        If matched Is Nothing Then Return ""
        Dim idx As Integer = snap.IndexOf(matched)
        Return If(idx >= 0, idx.ToString(CultureInfo.InvariantCulture), "")
    End Function

    Friend Function Cameras() As IReadOnlyList(Of ChoiceRecord)
        Dim snap As List(Of LiveCameraDevice)
        SyncLock _gate
            snap = New List(Of LiveCameraDevice)(_cameras)
        End SyncLock
        Dim list As New List(Of ChoiceRecord)(snap.Count)
        For Each c As LiveCameraDevice In snap
            Dim label As String = If(String.IsNullOrWhiteSpace(c.Name),
                                     Localization.TF("Камера {0}", (c.Index + 1).ToString(CultureInfo.InvariantCulture)),
                                     c.Name)
            list.Add(New ChoiceRecord(c.Index.ToString(CultureInfo.InvariantCulture), label))
        Next
        Return list
    End Function

    Friend Function Modes(cameraIndex As Integer) As IReadOnlyList(Of ChoiceRecord)
        Dim snap As List(Of LiveCameraMode) = Nothing
        SyncLock _gate
            Dim found As List(Of LiveCameraMode) = Nothing
            If _modesByCamera.TryGetValue(cameraIndex, found) AndAlso found IsNot Nothing Then
                snap = New List(Of LiveCameraMode)(found)
            End If
        End SyncLock
        If snap Is Nothing OrElse snap.Count = 0 Then Return Array.Empty(Of ChoiceRecord)()
        Dim list As New List(Of ChoiceRecord)(snap.Count)
        For i As Integer = 0 To snap.Count - 1
            Dim m As LiveCameraMode = snap(i)
            Dim label As String = Localization.TF("{0}x{1}, {2} к/с", m.Width, m.Height, m.FramesPerSecond)
            list.Add(New ChoiceRecord(i.ToString(CultureInfo.InvariantCulture), label))
        Next
        Return list
    End Function

    Friend Function FillScreenAsync() As Task
        Return Task.Run(
            Sub()
                Dim monitors As List(Of LiveScreenMonitor) = If(_enumerateMonitors(), New List(Of LiveScreenMonitor)())
                Dim windows As List(Of LiveWindowChoice) = If(_enumerateWindows(), New List(Of LiveWindowChoice)())
                SyncLock _gate
                    _monitors = monitors
                    _windows = windows
                    _windowsFilled = True
                End SyncLock
                RaiseEvent Filled()
            End Sub)
    End Function

    Friend Function FillCamerasAsync() As Task
        Return Task.Run(
            Sub()
                Dim cameras As List(Of LiveCameraDevice) = If(_enumerateCameras(), New List(Of LiveCameraDevice)())
                SyncLock _gate
                    _cameras = cameras
                End SyncLock
                RaiseEvent Filled()
            End Sub)
    End Function

    Friend Function FillModesAsync(cameraIndex As Integer) As Task
        Return Task.Run(
            Sub()
                Dim modes As List(Of LiveCameraMode) = If(_enumerateModes(cameraIndex), New List(Of LiveCameraMode)())
                SyncLock _gate
                    _modesByCamera(cameraIndex) = modes
                End SyncLock
                RaiseEvent Filled()
            End Sub)
    End Function

    ''' <summary>Fixture and test seam: seeds cached lists without calling any enumerator.</summary>
    Friend Sub SeedForTest(Optional monitors As IEnumerable(Of LiveScreenMonitor) = Nothing,
                           Optional windows As IEnumerable(Of LiveWindowChoice) = Nothing,
                           Optional cameras As IEnumerable(Of LiveCameraDevice) = Nothing,
                           Optional cameraIndex As Integer = 0,
                           Optional modes As IEnumerable(Of LiveCameraMode) = Nothing)
        SyncLock _gate
            If monitors IsNot Nothing Then _monitors = New List(Of LiveScreenMonitor)(monitors)
            If windows IsNot Nothing Then
                _windows = New List(Of LiveWindowChoice)(windows)
                _windowsFilled = True
            End If
            If cameras IsNot Nothing Then _cameras = New List(Of LiveCameraDevice)(cameras)
            If modes IsNot Nothing Then _modesByCamera(cameraIndex) = New List(Of LiveCameraMode)(modes)
        End SyncLock
    End Sub

End Class
