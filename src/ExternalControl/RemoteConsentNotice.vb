#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>D9 remote-consent notice (22-K, structure/v-dialogs.md 9.1), shared by the viewer and the Share Manager.
''' Non-activating, decline-safe (no self-timeout: the command host cancels the request and RemoteConsentPrompt
''' disposes the notice). Words come exclusively from ExternalControlWords.</summary>
Friend NotInheritable Class RemoteConsentNotice

    Private Sub New()
    End Sub

    Friend Shared Function Notice(words As ExternalControlPendingRequest, startedAt As Long, totalSeconds As Integer,
                                  answer As Action(Of Boolean)) As NoticeSpec
        If words Is Nothing Then Throw New ArgumentNullException(NameOf(words))
        If answer Is Nothing Then Throw New ArgumentNullException(NameOf(answer))
        Dim total As Integer = Math.Max(1, totalSeconds)
        Dim answered As Integer = 0
        Dim once As Func(Of Boolean, Task) =
            Function(allowed As Boolean) As Task
                If Interlocked.Exchange(answered, 1) = 0 Then answer(allowed)
                Return Task.CompletedTask
            End Function
        Dim text As Func(Of String) =
            Function()
                Dim elapsedMs As Long = Environment.TickCount64 - startedAt
                Dim left As Integer = CInt(Math.Ceiling((total * 1000.0 - elapsedMs) / 1000.0))
                left = Math.Max(0, Math.Min(total, left))
                Return String.Join(Environment.NewLine,
                                   New String() {words.Title, words.Detail, words.Kind,
                                                 ExternalControlWords.TextF(ExternalControlKeys.PromptCountdown, left)}.
                                   Where(Function(line) Not String.IsNullOrEmpty(line)))
            End Function
        Return New NoticeSpec("remote-consent", NoticeKind.Consent, text) With {
            .Tone = Tone.Warning,
            .Glyph = "status.locked",
            .Timeout = TimeSpan.Zero,
            .Commands = {
                New KitCommand("allow", If(String.IsNullOrEmpty(words.AllowLabel), ExternalControlWords.Text(ExternalControlKeys.Allow), words.AllowLabel),
                               Function(context) once(True)) With {.Glyph = "action.confirm"},
                New KitCommand("decline", ExternalControlWords.Text(ExternalControlKeys.Decline),
                               Function(context) once(False)) With {.Glyph = "action.cancel"}}}
    End Function

End Class
#End If
