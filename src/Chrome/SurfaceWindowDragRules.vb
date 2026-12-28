#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Drawing

Friend Structure SurfaceWindowDragContext
    Public IsSizableBorder As Boolean
    Public IsNormalWindowState As Boolean
    Public IsFullScreen As Boolean
    Public GesturesEnabled As Boolean
    Public HasModifierKeys As Boolean
    Public MediaAtFit As Boolean
    Public PopupOpen As Boolean
    Public SurfaceOwnsLeftDrag As Boolean
    Public InResizeBand As Boolean
End Structure

Friend NotInheritable Class SurfaceWindowDragRules
    Private Sub New()
    End Sub

    Friend Shared Function CanDrag(ctx As SurfaceWindowDragContext) As Boolean
        Return ctx.IsSizableBorder AndAlso
               ctx.IsNormalWindowState AndAlso
               Not ctx.IsFullScreen AndAlso
               Not ctx.GesturesEnabled AndAlso
               Not ctx.HasModifierKeys AndAlso
               ctx.MediaAtFit AndAlso
               Not ctx.PopupOpen AndAlso
               Not ctx.SurfaceOwnsLeftDrag AndAlso
               Not ctx.InResizeBand
    End Function

    Friend Shared Function ShouldBeginDrag(origin As Point, current As Point, dragSize As Size) As Boolean
        Dim halfW As Integer = Math.Max(2, dragSize.Width \ 2)
        Dim halfH As Integer = Math.Max(2, dragSize.Height \ 2)
        Return Math.Abs(current.X - origin.X) > halfW OrElse Math.Abs(current.Y - origin.Y) > halfH
    End Function
End Class
#End If
