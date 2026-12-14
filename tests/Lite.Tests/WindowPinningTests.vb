Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Drawing
Imports System.Runtime.ExceptionServices
Imports System.Runtime.InteropServices
Imports System.Threading
Imports System.Windows.Forms
Imports Xunit

' The production pinning partial needs only a form and the preference checkbox.
Partial Public Class Main_Form
    Inherits Form

    Friend ReadOnly chkbox_Top_Most As New CheckBox()

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then chkbox_Top_Most.Dispose()
        MyBase.Dispose(disposing)
    End Sub
End Class

Public Class WindowPinningTests
    <DllImport("user32.dll")>
    Private Shared Function GetWindowLong(hwnd As IntPtr, index As Integer) As Integer
    End Function

    <DllImport("user32.dll")>
    Private Shared Function GetActiveWindow() As IntPtr
    End Function

    <DllImport("user32.dll")>
    Private Shared Function SetActiveWindow(hwnd As IntPtr) As IntPtr
    End Function

    Private NotInheritable Class NonActivatingTestForm
        Inherits Form

        Private Const WsExNoActivate As Integer = &H8000000
        Private Const WsExToolWindow As Integer = &H80
        Private Const WmActivate As Integer = &H6

        <System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
        Public Property ActivateCount As Integer

        Public Sub New()
            FormBorderStyle = FormBorderStyle.None
            StartPosition = FormStartPosition.Manual
            ShowInTaskbar = False
        End Sub

        Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
            Get
                Return True
            End Get
        End Property

        Protected Overrides ReadOnly Property CreateParams As CreateParams
            Get
                Dim parameters As CreateParams = MyBase.CreateParams
                parameters.ExStyle = parameters.ExStyle Or WsExToolWindow Or WsExNoActivate
                Return parameters
            End Get
        End Property

        Protected Overrides Sub WndProc(ByRef m As Message)
            If m.Msg = WmActivate AndAlso m.WParam <> IntPtr.Zero Then
                ActivateCount += 1
            End If
            MyBase.WndProc(m)
        End Sub
    End Class

    Private Shared Function NativeTopMost(window As Form) As Boolean
        Return (GetWindowLong(window.Handle, -20) And &H8) <> 0
    End Function

    Private Shared Sub OnStaThread(test As Action)
        Dim failure As Exception = Nothing
        Dim thread As New Thread(
            Sub()
                Try
                    test()
                Catch ex As Exception
                    failure = ex
                End Try
            End Sub)
        thread.SetApartmentState(ApartmentState.STA)
        thread.IsBackground = True
        thread.Start()
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "Window pinning test did not finish.")
        If failure IsNot Nothing Then ExceptionDispatchInfo.Capture(failure).Throw()
    End Sub

    Private Shared Sub ShowOffscreen(window As Form)
        window.ShowInTaskbar = False
        window.StartPosition = FormStartPosition.Manual
        window.Location = New Point(-32000, -32000)
        window.Show()
    End Sub

    <Fact>
    Public Sub Reopening_settings_repairs_a_band_changed_by_an_owned_sibling()
        OnStaThread(
            Sub()
                Using viewer As New Main_Form(), settings As New Form(), sibling As New Form()
                    viewer.TopMost = True
                    Dim viewerHandle As IntPtr = viewer.Handle
                    settings.Owner = viewer
                    viewer.PinToViewerBand(settings)
                    Dim settingsHandle As IntPtr = settings.Handle
                    sibling.Owner = viewer
                    sibling.TopMost = True
                    Dim siblingHandle As IntPtr = sibling.Handle
                    Assert.True(NativeTopMost(settings))

                    ' Windows demotes the owner and its owned windows together;
                    ' WinForms retains the viewer/settings TopMost property values.
                    sibling.TopMost = False
                    Assert.True(viewer.TopMost)
                    Assert.True(settings.TopMost)
                    Assert.False(NativeTopMost(settings))

                    viewer.PinToViewerBand(settings)
                    Assert.True(NativeTopMost(settings))
                End Using
            End Sub)
    End Sub

    <Fact>
    Public Sub Settings_follow_pin_toggle_and_temporary_suspension()
        OnStaThread(
            Sub()
                Using viewer As New Main_Form(), settings As New Form()
                    ' Show the viewer offscreen: on Windows, an unshown owner window that is the first
                    ' top-level HWND in a fresh process can leave WS_EX_TOPMOST unset when promoted.
                    ShowOffscreen(viewer)
                    settings.Owner = viewer
                    Dim settingsHandle As IntPtr = settings.Handle
                    viewer.chkbox_Top_Most.Checked = True
                    viewer.TopMost = True
                    viewer.PinToViewerBand(settings)
                    Assert.True(NativeTopMost(settings))

                    Dim wasPinned As Boolean = viewer.SuspendAlwaysOnTop()
                    viewer.PinToViewerBand(settings)
                    Assert.True(wasPinned)
                    Assert.False(NativeTopMost(settings))

                    viewer.ResumeAlwaysOnTop(wasPinned)
                    viewer.PinToViewerBand(settings)
                    Assert.True(NativeTopMost(settings))

                    viewer.chkbox_Top_Most.Checked = False
                    viewer.TopMost = False
                    viewer.PinToViewerBand(settings)
                    Assert.False(NativeTopMost(settings))
                End Using
            End Sub)
    End Sub

    <Fact>
    Public Sub An_open_settings_window_holds_the_viewer_out_of_the_pinned_band()
        OnStaThread(
            Sub()
                Using viewer As New Main_Form(), settings As New Form()
                    ' Show the viewer offscreen: on Windows, an unshown owner window that is the first
                    ' top-level HWND in a fresh process can leave WS_EX_TOPMOST unset when promoted.
                    ShowOffscreen(viewer)
                    settings.Owner = viewer
                    Dim settingsHandle As IntPtr = settings.Handle
                    viewer.chkbox_Top_Most.Checked = True
                    viewer.ApplyAlwaysOnTop()
                    viewer.PinToViewerBand(settings)
                    Assert.True(NativeTopMost(viewer))

                    viewer.HoldAlwaysOnTop()
                    viewer.HoldAlwaysOnTop()
                    viewer.PinToViewerBand(settings)
                    Assert.False(NativeTopMost(viewer))
                    Assert.False(NativeTopMost(settings))

                    ' Neither the checkbox nor a suspension ending under the hold pins the viewer.
                    viewer.chkbox_Top_Most.Checked = False
                    viewer.ApplyAlwaysOnTop()
                    viewer.chkbox_Top_Most.Checked = True
                    viewer.ApplyAlwaysOnTop()
                    viewer.ResumeAlwaysOnTop(True)
                    Assert.False(NativeTopMost(viewer))

                    viewer.ReleaseAlwaysOnTop()
                    Assert.True(NativeTopMost(viewer))
                End Using
            End Sub)
    End Sub

    <Fact>
    Public Sub Releasing_the_hold_follows_the_checkbox_as_it_is_then()
        OnStaThread(
            Sub()
                Using viewer As New Main_Form()
                    ShowOffscreen(viewer)
                    viewer.chkbox_Top_Most.Checked = True
                    viewer.ApplyAlwaysOnTop()
                    viewer.HoldAlwaysOnTop()
                    viewer.chkbox_Top_Most.Checked = False
                    viewer.ReleaseAlwaysOnTop()
                    Assert.False(NativeTopMost(viewer))

                    ' Switched on while held: it takes effect at the release.
                    viewer.HoldAlwaysOnTop()
                    viewer.chkbox_Top_Most.Checked = True
                    viewer.ReleaseAlwaysOnTop()
                    Assert.True(NativeTopMost(viewer))
                End Using
            End Sub)
    End Sub

    <Fact>
    Public Sub Pinning_a_non_activating_panel_does_not_steal_activation_from_settings()
        OnStaThread(
            Sub()
                Using viewer As New Main_Form(), settings As New Form(), panel As New NonActivatingTestForm()
                    viewer.Show()
                    settings.Owner = viewer
                    settings.Show()
                    panel.Owner = viewer
                    panel.Visible = True
                    panel.Visible = False

                    viewer.TopMost = False
                    SetActiveWindow(settings.Handle)
                    Application.DoEvents()
                    Assert.Equal(settings.Handle, GetActiveWindow())
                    panel.ActivateCount = 0
                    viewer.PinToViewerBand(panel)
                    Assert.Equal(settings.Handle, GetActiveWindow())
                    Assert.Equal(0, panel.ActivateCount)
                    Assert.False(NativeTopMost(panel))

                    viewer.TopMost = True
                    SetActiveWindow(settings.Handle)
                    Application.DoEvents()
                    Assert.Equal(settings.Handle, GetActiveWindow())
                    panel.ActivateCount = 0
                    viewer.PinToViewerBand(panel)
                    Assert.Equal(settings.Handle, GetActiveWindow())
                    Assert.Equal(0, panel.ActivateCount)
                    Assert.True(NativeTopMost(panel))

                    viewer.TopMost = False
                    SetActiveWindow(settings.Handle)
                    Application.DoEvents()
                    Assert.Equal(settings.Handle, GetActiveWindow())
                    panel.ActivateCount = 0
                    viewer.PinToViewerBand(panel)
                    Assert.Equal(settings.Handle, GetActiveWindow())
                    Assert.Equal(0, panel.ActivateCount)
                    Assert.False(NativeTopMost(panel))
                End Using
            End Sub)
    End Sub
End Class
