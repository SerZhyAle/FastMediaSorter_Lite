Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports fmsl

Namespace Fixtures

    Partial Friend NotInheritable Class ViewerFixture

        Private Shared ReadOnly StateList As String() = {"default", "empty", "failed", "off"}

        Friend Shared ReadOnly Property States As IReadOnlyList(Of String)
            Get
                Return StateList
            End Get
        End Property

        Friend Shared Function Context(state As String) As ViewerPageContext
            Dim fx As New ViewerFixture()
            Select Case If(state, "default").ToLowerInvariant()
                Case "default"
                    fx.SettingsHost.MissingPacks.Clear()
                Case "empty"
                    fx.SettingsHost.MissingPacks.Clear()
                    fx.SettingsHost.InfoFlags("show_picture_size") = False
                    fx.SettingsHost.InfoFlags("show_file_size") = False
                    fx.SettingsHost.InfoFlags("show_file_date") = False
                Case "failed"
                    fx.SettingsHost.ApplyResult = False
                    fx.SettingsHost.ReplaceResult = False
                    fx.SettingsHost.ResetPlacesResult = False
                    fx.SettingsHost.SecureWriteResult = False
                    fx.SettingsHost.DownloadPackResult = False
                    fx.SettingsHost.MissingPacks.Add("eng")
                Case "off"
                    fx.SettingsHost.MissingPacks.Add("eng")
                    fx.SettingsHost.MissingPacks.Add("rus")
                    fx.SettingsHost.OcrSettings.Enabled = False
                    fx.SettingsHost.OcrSettings.OverlayVisible = False
                Case Else
                    Throw New ArgumentException("Unknown viewer fixture state: " & state, NameOf(state))
            End Select
            Return fx.Context()
        End Function

    End Class

End Namespace
