Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports Sza.UiKit.Host

Namespace Probe

    ''' <summary>The probe's theme access - a thin delegate over Theme.KitThemes, the single source
    ''' of the three accepted theme palettes (FMSWIN-0576 moved the values there so consumers of
    ''' the packed kit read the same values the probe renders).</summary>
    Friend NotInheritable Class ScenePalettes

        Friend Shared ReadOnly Property Names As IReadOnlyList(Of String)
            Get
                Return Global.Sza.UiKit.Theme.KitThemes.Names
            End Get
        End Property

        Private Sub New()
        End Sub

        Friend Shared Function [For](theme As String) As KitPalette
            Return Global.Sza.UiKit.Theme.KitThemes.For(theme)
        End Function
    End Class

End Namespace
