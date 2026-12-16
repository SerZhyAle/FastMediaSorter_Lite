Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

''' <summary>The start request of a live session (FMSWIN-0393 stage 16-A1a, M-3; FMSWIN-0882): the two audio sources are
''' AUDIO_ONLY, the video sources are VIDEO_AUDIO (microphone or system audio) or VIDEO_ONLY when no sound is selected.</summary>
Friend NotInheritable Class LiveStartRequestBuilder

    Private Sub New()
    End Sub

    Friend Shared Function Build(state As LiveSessionState) As LiveStartRequest
        Dim kind As LiveProducerSourceKind
        Dim audioKind As LiveProducerSourceKind = LiveProducerSourceKind.Microphone
        Dim mode As String
        Select Case state.Kind
            Case LiveSessionKind.Screen
                kind = LiveProducerSourceKind.Screen
                If state.ScreenAudio = LiveVideoAudioSource.None Then
                    mode = "VIDEO_ONLY"
                Else
                    mode = "VIDEO_AUDIO"
                    audioKind = ToProducerAudioKind(state.ScreenAudio)
                End If
            Case LiveSessionKind.Camera
                kind = LiveProducerSourceKind.Camera
                If state.CameraAudio = LiveVideoAudioSource.None Then
                    mode = "VIDEO_ONLY"
                Else
                    mode = "VIDEO_AUDIO"
                    audioKind = ToProducerAudioKind(state.CameraAudio)
                End If
            Case LiveSessionKind.SystemAudio
                kind = LiveProducerSourceKind.SystemAudio
                audioKind = LiveProducerSourceKind.SystemAudio
                mode = "AUDIO_ONLY"
            Case Else
                kind = LiveProducerSourceKind.Microphone
                audioKind = LiveProducerSourceKind.Microphone
                mode = "AUDIO_ONLY"
        End Select
        Return New LiveStartRequest With {
            .Kind = kind,
            .AudioKind = audioKind,
            .Mode = mode,
            .Title = If(state.Title, "").Trim(),
            .Password = If(state.LinkPassword, "").Trim()
        }
    End Function

    Private Shared Function ToProducerAudioKind(sound As LiveVideoAudioSource) As LiveProducerSourceKind
        If sound = LiveVideoAudioSource.SystemAudio Then Return LiveProducerSourceKind.SystemAudio
        Return LiveProducerSourceKind.Microphone
    End Function

End Class
