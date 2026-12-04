Option Strict On

Imports System.Threading.Tasks
Imports Sza.UiKit.Model

Friend NotInheritable Class NoticeFixtures
    Private Sub New()
    End Sub

    Friend Shared Stopped As Boolean

    ''' <summary>The stop command is ONE object: the live broadcast page puts the same object in its bar.</summary>
    Friend Shared ReadOnly StopCommand As New KitCommand(
        "live-stop", "Остановить",
        Function(context)
            Stopped = True
            Return Task.CompletedTask
        End Function) With {.Rank = CommandRank.Destructive, .Glyph = "media.stop"}

    Friend Shared Function OnAir(started As DateTime) As NoticeSpec
        Return New NoticeSpec("live-on-air", NoticeKind.Chip,
                              Function() "В эфире  " & (DateTime.Now - started).ToString("h\:mm\:ss")) With {
            .Tone = Tone.Danger,
            .Glyph = "feature.live-broadcast",
            .Commands = {StopCommand},
            .PlacementKey = "LiveOnAirChip"}
    End Function

    Friend Shared Function Saved() As NoticeSpec
        Return New NoticeSpec("fixture-toast", NoticeKind.Toast, Function() "Настройки сохранены") With {
            .Tone = Tone.Ok, .Timeout = TimeSpan.FromSeconds(4)}
    End Function

    Friend Shared ReadOnly AllowCommand As New KitCommand(
        "consent-allow", "Разрешить", Function(context) Task.CompletedTask)
    Friend Shared ReadOnly DenyCommand As New KitCommand(
        "consent-deny", "Отклонить", Function(context) Task.CompletedTask)

    Friend Shared Function Consent() As NoticeSpec
        Return New NoticeSpec("fixture-consent", NoticeKind.Consent,
                              Function() "Телефон запрашивает управление просмотром") With {
            .Tone = Tone.Warning,
            .Commands = {AllowCommand, DenyCommand}}
    End Function
End Class
