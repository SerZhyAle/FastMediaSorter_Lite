Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Windows.Media
Imports Fms.UiKit.Host

Namespace Probe

    Friend NotInheritable Class ScenePalettes
        Friend Shared ReadOnly Property Names As IReadOnlyList(Of String) =
            Array.AsReadOnly({"light", "dark", "contrast"})

        Private Shared ReadOnly Palettes As New Dictionary(Of String, KitPalette)(StringComparer.Ordinal) From {
            {"light", CreatePalette(isDark:=False, isHighContrast:=False,
                {&HF0F0F0, &HFFFFFF, &HE3E3E3, &HCCE4F7, &HF0F0F0, &HE3E3E3, &HA0A0A0, &HA0A0A0,
                 &H000000, &H6D6D6D, &H6D6D6D, &H0078D7, &HFFFFFF, &H0066CC, &H0066CC, &H228B22, &HC75B00, &HB22222})},
            {"dark", CreatePalette(isDark:=True, isHighContrast:=False,
                {&H202020, &H2B2B2B, &H1A1A1A, &H264260, &H373737, &H444444, &H525252, &H555555,
                 &HF0F0F0, &HAAAAAA, &H8C8C8C, &H0067C0, &HFFFFFF, &H7DB9FA, &H6EAFEB, &H6CCB76, &HF0B252, &HFF8C82})},
            {"contrast", CreatePalette(isDark:=True, isHighContrast:=True,
                {&H000000, &H000000, &H000000, &H1AEBFF, &H000000, &H000000, &H000000, &HFFFFFF,
                 &HFFFFFF, &HFFFFFF, &H3FF23F, &H1AEBFF, &H000000, &HFFFF00, &HFFFFFF, &HFFFFFF, &HFFFFFF, &HFFFFFF})}
        }

        Private Sub New()
        End Sub

        Friend Shared Function [For](theme As String) As KitPalette
            Dim result As KitPalette = Nothing
            If theme Is Nothing OrElse Not Palettes.TryGetValue(theme, result) Then
                Throw New ArgumentException($"Unknown scene theme '{theme}'.", NameOf(theme))
            End If
            Return result
        End Function

        ' The fixed colours follow the base-role order of STYLE_FINAL section 6.
        Private Shared Function CreatePalette(isDark As Boolean, isHighContrast As Boolean, rgb As Integer()) As KitPalette
            Dim baseColors As New Dictionary(Of String, Color)(StringComparer.Ordinal)
            For index As Integer = 0 To KitPalette.BaseRoles.Count - 1
                Dim value = rgb(index)
                baseColors.Add(KitPalette.BaseRoles(index),
                               Color.FromRgb(CByte((value >> 16) And &HFF), CByte((value >> 8) And &HFF), CByte(value And &HFF)))
            Next
            Return New KitPalette(isDark, isHighContrast, baseColors)
        End Function
    End Class

End Namespace
