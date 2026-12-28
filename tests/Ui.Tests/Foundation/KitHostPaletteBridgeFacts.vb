Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Windows.Media
Imports Sza.UiKit.Host
Imports Sza.UiKit.Theme
Imports fmsl
Imports Xunit

Namespace Foundation

    ''' <summary>
    ''' FMSWIN-1414: the live KitHost palette routes through KitPaletteBridge while staying identical,
    ''' role by role, to the hand-rolled construction it replaces (live SystemColors light column with
    ''' the kit's selected surface, the dark charcoal column, the contrast mapping of APP-STYLE 0.13),
    ''' and the FMS editor surround still rides the host-as-bridge path into ThemeResources.
    ''' </summary>
    <Trait("Kind", "UiKit")>
    <Collection("UiSerial")>
    Public NotInheritable Class KitHostPaletteBridgeFacts

        <Fact>
        Public Sub KitHost_palette_matches_the_live_ThemePalette_construction()
            Sta.Run(
                Sub()
                    Dim host As New ScratchKitHost()
                    Dim actual As KitPalette = host.Palette()
                    Dim expected As KitPalette = HandRolledPalette()

                    Assert.Equal(expected.IsHighContrast, actual.IsHighContrast)
                    For Each role As String In KitPalette.BaseRoles.Concat(KitPalette.DerivedRoles)
                        Assert.True(actual.ColorOf(role) = expected.ColorOf(role),
                                    "Role " & role & " differs from the hand-rolled construction")
                    Next
                End Sub)
        End Sub

        <Fact>
        Public Sub KitHost_bridge_keeps_the_FmsEditor_surround_and_no_host_key_aliases()
            Sta.Run(
                Sub()
                    Dim host As New ScratchKitHost()
                    Dim palette As KitPalette = host.Palette()

                    Assert.Null(host.PaletteKeyMap())

                    Dim dict As System.Windows.ResourceDictionary = ThemeResources.Build(palette, host)
                    For Each role As String In {"PhotoSurround", "CropFrameInk", "CropShade", "CropOutlineLight", "CropOutlineDark"}
                        Assert.True(dict.Contains(FmsEditorPalette.Key(role)), "Missing Fms.Editor." & role)
                    Next
                    Assert.Equal(Color.FromRgb(32, 32, 32),
                                 CType(dict(FmsEditorPalette.Key("PhotoSurround") & ".Color"), Color))
                End Sub)
        End Sub

        ''' <summary>The pre-FMSWIN-1414 hand-rolled construction, kept verbatim as the parity oracle:
        ''' the WinForms table read live, the contrast state mapping, and the light selected surface.</summary>
        Private Shared Function HandRolledPalette() As KitPalette
            Dim src As ThemePalette = ThemeService.Palette
            Dim hc As Boolean = System.Windows.Forms.SystemInformation.HighContrast
            Dim base As New Dictionary(Of String, Color)(18, StringComparer.Ordinal)

            For Each roleObj As Object In [Enum].GetValues(GetType(ThemeRole))
                Dim role As ThemeRole = DirectCast(roleObj, ThemeRole)
                If role = ThemeRole.None Then Continue For
                Dim c As System.Drawing.Color = src.ColorOf(role)
                base(role.ToString()) = Color.FromArgb(c.A, c.R, c.G, c.B)
            Next

            If hc Then
                Return New KitPalette(src.IsDark, hc, KitPalette.HighContrastBase(base))
            End If
            If Not src.IsDark Then
                base("SurfaceSelected") = KitPalette.LightSelectedSurface
            End If
            Return New KitPalette(src.IsDark, hc, base)
        End Function

        ''' <summary>The application host over in-memory storage, as the file-panel facts drive it.</summary>
        Private NotInheritable Class ScratchKitHost
            Inherits KitHost

            Public Overrides ReadOnly Property Profile As KitProfile
                Get
                    Return KitProfile.Compact
                End Get
            End Property

            Public Overrides ReadOnly Property Parts As IInstalledParts
                Get
                    Return Nothing
                End Get
            End Property

            Public Overrides Function OpenAsset(logicalName As String) As Stream
                Return Nothing
            End Function

            Public Overrides Sub PrepareDialog(dialogHwnd As IntPtr, ownerHwnd As IntPtr)
            End Sub

            Protected Overrides Function InterfaceFactor() As Double
                Return 1.0
            End Function

            Protected Overrides Function ReadStoredText(name As String) As String
                Return Nothing
            End Function

            Protected Overrides Sub WriteStoredText(name As String, value As String)
            End Sub

        End Class

    End Class

End Namespace
