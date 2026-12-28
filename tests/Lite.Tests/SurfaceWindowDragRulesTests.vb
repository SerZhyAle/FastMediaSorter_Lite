#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Drawing
Imports System.IO
Imports Xunit

Public Class SurfaceWindowDragRulesTests

    Private Shared Function Source(name As String) As String
        Dim root As New DirectoryInfo(AppContext.BaseDirectory)
        While root IsNot Nothing AndAlso Not File.Exists(Path.Combine(root.FullName, "src", "Main_Form.vb"))
            root = root.Parent
        End While
        Assert.NotNull(root)
        Dim fullPath As String = Path.Combine(root.FullName, "src", name)
        Assert.True(File.Exists(fullPath), "missing source: " & name)
        Return File.ReadAllText(fullPath).Replace(vbCrLf, vbLf).Replace(vbLf, vbCrLf)
    End Function

    Private Shared Function ValidContext() As SurfaceWindowDragContext
        Return New SurfaceWindowDragContext With {
            .IsSizableBorder = True,
            .IsNormalWindowState = True,
            .IsFullScreen = False,
            .GesturesEnabled = False,
            .HasModifierKeys = False,
            .MediaAtFit = True,
            .PopupOpen = False,
            .SurfaceOwnsLeftDrag = False,
            .InResizeBand = False
        }
    End Function

    <Fact>
    Public Sub CanDrag_returns_true_when_all_conditions_hold()
        Assert.True(SurfaceWindowDragRules.CanDrag(ValidContext()))
    End Sub

    <Fact>
    Public Sub CanDrag_returns_false_when_gestures_enabled()
        Dim ctx As SurfaceWindowDragContext = ValidContext()
        ctx.GesturesEnabled = True
        Assert.False(SurfaceWindowDragRules.CanDrag(ctx))
    End Sub

    <Fact>
    Public Sub CanDrag_returns_false_when_not_normal_window_state()
        Dim ctx As SurfaceWindowDragContext = ValidContext()
        ctx.IsNormalWindowState = False
        Assert.False(SurfaceWindowDragRules.CanDrag(ctx))
    End Sub

    <Fact>
    Public Sub CanDrag_returns_false_when_fullscreen()
        Dim ctx As SurfaceWindowDragContext = ValidContext()
        ctx.IsFullScreen = True
        Assert.False(SurfaceWindowDragRules.CanDrag(ctx))
    End Sub

    <Fact>
    Public Sub CanDrag_returns_false_when_not_sizable_border()
        Dim ctx As SurfaceWindowDragContext = ValidContext()
        ctx.IsSizableBorder = False
        Assert.False(SurfaceWindowDragRules.CanDrag(ctx))
    End Sub

    <Fact>
    Public Sub CanDrag_returns_false_when_modifier_keys_held()
        Dim ctx As SurfaceWindowDragContext = ValidContext()
        ctx.HasModifierKeys = True
        Assert.False(SurfaceWindowDragRules.CanDrag(ctx))
    End Sub

    <Fact>
    Public Sub CanDrag_returns_false_when_media_not_at_fit()
        Dim ctx As SurfaceWindowDragContext = ValidContext()
        ctx.MediaAtFit = False
        Assert.False(SurfaceWindowDragRules.CanDrag(ctx))
    End Sub

    <Fact>
    Public Sub CanDrag_returns_false_when_popup_open()
        Dim ctx As SurfaceWindowDragContext = ValidContext()
        ctx.PopupOpen = True
        Assert.False(SurfaceWindowDragRules.CanDrag(ctx))
    End Sub

    <Fact>
    Public Sub CanDrag_returns_false_when_surface_owns_left_drag()
        Dim ctx As SurfaceWindowDragContext = ValidContext()
        ctx.SurfaceOwnsLeftDrag = True
        Assert.False(SurfaceWindowDragRules.CanDrag(ctx))
    End Sub

    <Fact>
    Public Sub CanDrag_returns_false_when_in_resize_band()
        Dim ctx As SurfaceWindowDragContext = ValidContext()
        ctx.InResizeBand = True
        Assert.False(SurfaceWindowDragRules.CanDrag(ctx))
    End Sub

    <Fact>
    Public Sub ShouldBeginDrag_returns_false_within_half_drag_size()
        Assert.False(SurfaceWindowDragRules.ShouldBeginDrag(New Point(100, 100), New Point(102, 102), New Size(4, 4)))
    End Sub

    <Fact>
    Public Sub ShouldBeginDrag_returns_true_when_x_exceeds_half_drag_size()
        Assert.True(SurfaceWindowDragRules.ShouldBeginDrag(New Point(100, 100), New Point(103, 100), New Size(4, 4)))
        Assert.True(SurfaceWindowDragRules.ShouldBeginDrag(New Point(100, 100), New Point(97, 100), New Size(4, 4)))
    End Sub

    <Fact>
    Public Sub ShouldBeginDrag_returns_true_when_y_exceeds_half_drag_size()
        Assert.True(SurfaceWindowDragRules.ShouldBeginDrag(New Point(100, 100), New Point(100, 103), New Size(4, 4)))
        Assert.True(SurfaceWindowDragRules.ShouldBeginDrag(New Point(100, 100), New Point(100, 97), New Size(4, 4)))
    End Sub

    <Fact>
    Public Sub ShouldBeginDrag_handles_negative_multimonitor_coordinates()
        Assert.True(SurfaceWindowDragRules.ShouldBeginDrag(New Point(-500, -300), New Point(-503, -300), New Size(4, 4)))
        Assert.False(SurfaceWindowDragRules.ShouldBeginDrag(New Point(-500, -300), New Point(-502, -300), New Size(4, 4)))
    End Sub

    <Fact>
    Public Sub ShouldBeginDrag_enforces_minimum_two_pixel_half_threshold()
        Assert.False(SurfaceWindowDragRules.ShouldBeginDrag(New Point(10, 10), New Point(12, 12), Size.Empty))
        Assert.True(SurfaceWindowDragRules.ShouldBeginDrag(New Point(10, 10), New Point(13, 10), Size.Empty))
    End Sub

    <Fact>
    Public Sub WindowBorder_wires_surface_drag_lifecycle_and_cancels_pending_clicks()
        Dim border As String = Source("Main_Form.WindowBorder.vb")
        Assert.Contains("ChromeSurfaceDragNotePress", border)
        Assert.Contains("ChromeSurfaceDragTryBegin", border)
        Assert.Contains("ChromeSurfaceDragDisarm", border)
        Assert.Contains("SurfaceWindowDragRules.CanDrag", border)
        Assert.Contains("SurfaceWindowDragRules.ShouldBeginDrag", border)
        Assert.Contains("ChromeBeginWindowDrag", border)
        Assert.Contains("pending_Single_Click_Timer.Stop()", border)
        Assert.Contains("video_Click_Next_Timer.Stop()", border)
    End Sub

    <Fact>
    Public Sub MainForm_and_input_handlers_guard_surface_drag_clicks()
        Dim main As String = Source("Main_Form.vb")
        Assert.Contains("IsSurfaceWindowDragArmed()", main)
        Assert.Contains("ConsumeSurfaceWindowDragClick()", main)

        Dim mouse As String = Source("Main_Form.MouseInput.vb")
        Assert.Contains("ChromeSurfaceDragDisarm()", mouse)

        Dim video As String = Source("Main_Form.VideoPlayer.vb")
        Assert.Contains("ConsumeSurfaceWindowDragClick()", video)
    End Sub

End Class
#End If
