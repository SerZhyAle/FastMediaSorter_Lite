Imports System.Windows.Controls

Namespace Controls
    ''' <summary>A raised bar with a hairline on the edge facing its content.</summary>
    Public NotInheritable Class KitBarSurface
        Inherits Border

        Public Sub New(hairlineAtTop As Boolean)
            SetResourceReference(BackgroundProperty, "Theme.SurfaceRaised")
            SetResourceReference(BorderBrushProperty, "Theme.Border")
            SetResourceReference(BorderThicknessProperty, If(hairlineAtTop, "Metric.BorderThickness.Top", "Metric.BorderThickness.Bottom"))
        End Sub
    End Class
End Namespace
