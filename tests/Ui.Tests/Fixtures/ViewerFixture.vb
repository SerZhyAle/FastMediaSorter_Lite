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
                    fx.SettingsHost.RecentFiles.Clear()
                    fx.SettingsHost.RecentFolders.Clear()
                    fx.SettingsHost.ShareInstalled = False
                    fx.SettingsHost.SharingInstalled = False
                    fx.SettingsHost.SchedulingInstalled = False
                    fx.SettingsHost.ExchangeServerInstalled = False
                    fx.SettingsHost.CustomResourceSource = New ResourceListSource(
                        readValue:=Function(k) String.Empty,
                        writeValue:=Sub(k, v) Return,
                        shareInstalledProbe:=Function() False)
                    fx.SettingsHost.CustomDevicesBackend = New FixtureDevicesBackend(empty:=True)
                    fx.SettingsHost.CustomExternalControlPorts = New ExternalControlPorts With {
                        .Switch = New ExchangeRegistryCommandSwitch(ExchangeCommandProgram.Viewer, New InMemoryExchangeSettingsPort("0")),
                        .Entries = Function() Array.Empty(Of ExternalControlEntry)(),
                        .Verbs = Function() Array.Empty(Of RemoteControlVerbInfo)(),
                        .ReadLog = Function(n) Array.Empty(Of String)(),
                        .Pending = New ExternalControlPendingList()}
                Case "failed"
                    fx.SettingsHost.ApplyResult = False
                    fx.SettingsHost.ReplaceResult = False
                    fx.SettingsHost.ResetPlacesResult = False
                    fx.SettingsHost.SecureWriteResult = False
                    fx.SettingsHost.LiveOpenWithWriteResult = False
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
            Dim ctx As ViewerPageContext = fx.Context()
            Dim fileHost As New FakeViewerFileHost(state)
            ctx.Files = fileHost
            ctx.Panel = New FilePanelController(ctx, isProbe:=True)
            Return ctx
        End Function

    End Class

End Namespace
