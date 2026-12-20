Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Dialog scenes for stages 16-B, 16-C, 16-D1 and 16-D2 (FMSWIN-0393, spec 16-sm-broadcasts).
''' Every scene runs over fixture data without contacting any worker, device or server.</summary>
Friend NotInheritable Class BroadcastDialogScenes

    Private Const SampleFilePath As String = "D:\Media\Concert.mp4"
    Private Const SampleFolderPath As String = "D:\Media\Podcasts"
    Private Const SampleBroadcastLink As String = "SPCH1:sample-not-a-working-broadcast-link"
    Private Const SampleLiveBarcode As String = "fmsbcast:fixture"

    Private Sub New()
    End Sub

    Friend Shared Function All(ctx As ManagerPageContext) As DialogScene()
        Return New DialogScene() {
            New DialogScene("bc_revoke_confirm", "share-main",
                            Function(state) BroadcastsPage.RevokeQuestion("Podcasts")) With {
                .States = New String() {"default"}},
            New DialogScene("bc_pick_file", "share-main",
                            Function(state) BroadcastsPage.PickFileDialog()) With {
                .States = New String() {"default"}},
            New DialogScene("bc_pick_folder", "share-main",
                            Function(state) BroadcastsPage.PickFolderDialog()) With {
                .States = New String() {"default"}},
            New DialogScene("bc_pick_save", "share-main",
                            Function(state) BroadcastsPage.SaveSpresPicker("Podcasts.spres")) With {
                .States = New String() {"default"}},
            New DialogScene("bc_qr", "share-main",
                            Function(state) BroadcastsPage.QrDialog("Podcasts", SampleBroadcastLink, QrPng.Render(SampleBroadcastLink))) With {
                .States = New String() {"default"}},
            New DialogScene("broadcast_create", "share-main",
                            Function(state) CreateDialogScene(ctx, state)) With {
                .States = New String() {"file", "folder", "external", "refused"}},
            New DialogScene("live_relay_consent", "share-main",
                            Function(state) LivePage.RelayQuestion()) With {
                .States = New String() {"default"}},
            New DialogScene("live_missing_runtime", "share-main",
                            Function(state) LivePage.MissingRuntimeQuestion()) With {
                .States = New String() {"default"}},
            New DialogScene("live_qr", "share-main",
                            Function(state) LivePageSource.QrDialog(
                                Function() SampleLiveBarcode,
                                Function() QrPng.Render(SampleLiveBarcode))) With {
                .States = New String() {"default"}},
            New DialogScene("live_pick_save", "share-main",
                            Function(state) LivePageSource.SaveFilePicker("broadcast-1.fmsbcast")) With {
                .States = New String() {"default"}},
            New DialogScene("live_cast_broadcast_pick", "share-main",
                            Function(state) LivePageSource.BroadcastPicker(SampleCastBroadcasts())) With {
                .States = New String() {"default"}},
            New DialogScene("live_cast_pick", "share-main",
                            Function(state) LivePageSource.CastPicker(SampleCastCandidates())) With {
                .States = New String() {"default"}}}
    End Function

    Private Shared Function CreateDialogScene(ctx As ManagerPageContext, state As String) As DialogSpec
        Dim s As String = If(state, "file").ToLowerInvariant()
        Dim isFolder As Boolean = String.Equals(s, "folder", StringComparison.Ordinal)
        Dim path As String = If(isFolder, SampleFolderPath, SampleFilePath)
        Dim lanOnly As Boolean = Not String.Equals(s, "external", StringComparison.Ordinal)
        Dim sceneCtx As ManagerPageContext = If(ctx, New ManagerPageContext With {.IsFixture = True})
        If String.Equals(s, "refused", StringComparison.Ordinal) Then
            Dim refusedCtx As New ManagerPageContext With {
                .IsFixture = True,
                .BroadcastLanOnlyDefault = Function() True,
                .BroadcastCreateRunAsync = Function(req, st, ct)
                                               Return Task.FromResult(New BroadcastCreateOutcome With {
                                                   .Ok = False,
                                                   .Refusal = BroadcastMessages.Text(BroadcastNoticeReason.GatewayRefused, "port 8090 unavailable")
                                               })
                                           End Function
            }
            Return BroadcastCreateDialog.Create(refusedCtx, path, Sub(b)
                                                                  End Sub, isFolderOverride:=isFolder, lanOnlyOverride:=True)
        End If
        Return BroadcastCreateDialog.Create(sceneCtx, path, Sub(b)
                                                            End Sub, isFolderOverride:=isFolder, lanOnlyOverride:=lanOnly)
    End Function

    Private Shared Function SampleCastBroadcasts() As LiveCastTarget()
        Return New LiveCastTarget() {
            New LiveCastTarget With {
                .BroadcastId = "bc-mark-stream",
                .DeviceId = "dev-mark",
                .DeviceName = "MARK",
                .Title = "Camera stream",
                .Mode = "VIDEO_AUDIO"},
            New LiveCastTarget With {
                .BroadcastId = "bc-phone-audio",
                .DeviceId = "dev-phone",
                .DeviceName = "Pixel 8",
                .Title = "Kitchen",
                .Mode = "AUDIO_ONLY"}}
    End Function

    Private Shared Function SampleCastCandidates() As ExchangeDeviceRecord()
        Return New ExchangeDeviceRecord() {
            New ExchangeDeviceRecord("{}", "dev-living-room", "Living room TV", "fms", "26.11", "android",
                                     New String() {"viewer"}, "online", "2026-11-25T14:00:00Z"),
            New ExchangeDeviceRecord("{}", "dev-phone", "Pixel 8", "fms", "26.11", "android",
                                     New String() {"viewer"}, "online", "2026-11-25T14:00:00Z")}
    End Function

End Class
