Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

''' <summary>The start request of a live session (FMSWIN-0393 stage 16-A1a, M-3): the two audio sources are AUDIO_ONLY, the video
''' sources are VIDEO_AUDIO (their sound is the microphone) or VIDEO_ONLY behind the no-sound tick.</summary>
Friend NotInheritable Class LiveStartRequestBuilder

    Private Sub New()
    End Sub

    Friend Shared Function Build(state As LiveSessionState) As LiveStartRequest
        Dim kind As LiveProducerSourceKind
        Dim mode As String
        Select Case state.Kind
            Case LiveSessionKind.Screen
                kind = LiveProducerSourceKind.Screen
                mode = If(state.NoSound, "VIDEO_ONLY", "VIDEO_AUDIO")
            Case LiveSessionKind.Camera
                kind = LiveProducerSourceKind.Camera
                mode = If(state.NoSound, "VIDEO_ONLY", "VIDEO_AUDIO")
            Case LiveSessionKind.SystemAudio
                kind = LiveProducerSourceKind.SystemAudio
                mode = "AUDIO_ONLY"
            Case Else
                kind = LiveProducerSourceKind.Microphone
                mode = "AUDIO_ONLY"
        End Select
        Return New LiveStartRequest With {
            .Kind = kind,
            .Mode = mode,
            .Title = If(state.Title, "").Trim(),
            .Password = If(state.LinkPassword, "").Trim()
        }
    End Function

End Class
