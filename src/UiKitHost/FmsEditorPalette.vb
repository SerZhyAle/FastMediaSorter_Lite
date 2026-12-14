#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Windows
Imports System.Windows.Media
Imports Sza.UiKit.Host

''' <summary>FastMediaSorter-specific editor surround and crop overlay colour roles, isolated on the host
''' side so Sza.UiKit's shared KitPalette stays neutral across portfolio consumers (FMSWIN-0715).</summary>
Friend NotInheritable Class FmsEditorPalette

    Private Sub New()
    End Sub

    Friend Shared Function Key(role As String) As String
        Return "Fms.Editor." & role
    End Function

    Friend Shared Sub Populate(palette As KitPalette, target As ResourceDictionary)
        If palette Is Nothing OrElse target Is Nothing Then Return
        If palette.IsHighContrast Then
            Dim surfaceWindow As Color = palette.ColorOf("SurfaceWindow")
            Dim border As Color = palette.ColorOf("Border")
            Dim textPrimary As Color = palette.ColorOf("TextPrimary")
            AddRole(target, "PhotoSurround", surfaceWindow)
            AddRole(target, "CropFrameInk", border)
            AddRole(target, "CropShade", surfaceWindow)
            AddRole(target, "CropOutlineLight", textPrimary)
            AddRole(target, "CropOutlineDark", surfaceWindow)
            Return
        End If

        AddRole(target, "PhotoSurround", Color.FromRgb(32, 32, 32))
        AddRole(target, "CropFrameInk", Color.FromRgb(90, 90, 90))
        AddRole(target, "CropShade", Color.FromArgb(120, 0, 0, 0))
        AddRole(target, "CropOutlineLight", Colors.White)
        AddRole(target, "CropOutlineDark", Colors.Black)
    End Sub

    Private Shared Sub AddRole(target As ResourceDictionary, role As String, color As Color)
        Dim brush As New SolidColorBrush(color)
        brush.Freeze()
        Dim k As String = Key(role)
        target(k) = brush
        target(k & ".Color") = color
    End Sub

End Class
#End If
