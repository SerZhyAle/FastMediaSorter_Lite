Option Strict On

Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>FMSWIN-0393 stage 16-A1a: every sentence of the live flow comes from LiveStartRefusals, and the start request is built
''' from the session record by LiveStartRequestBuilder.</summary>
<Collection(UiLanguageCollection.Name)>
Public Class LiveStartRefusalsTests

    Private Shared Function S(refusal As LiveStartRefusal, Optional seam As String = "", Optional isVideo As Boolean = False,
                              Optional lanOn As Boolean = True) As String
        Return LiveStartRefusals.Sentence(LiveStartResult.Failed(refusal, seam), 8090, isVideo, lanOn)
    End Function

    <Fact>
    Public Sub Each_start_refusal_has_its_sentence()
        Assert.Equal(Localization.T("Эта функция выключена."), S(LiveStartRefusal.GateShut))
        Assert.Equal(Localization.T("Другая трансляция уже идёт."), S(LiveStartRefusal.AlreadyRunning))
        Assert.Equal(Localization.T("В локальной сети нет доступного адреса. Трансляция не начата."), S(LiveStartRefusal.NoLanAddress))
        Assert.Equal(Localization.T("Сетевой канал занят другой программой. Трансляция не начата."), S(LiveStartRefusal.PortTaken))
        Assert.Equal(Localization.T("Для трансляции нужна ещё одна часть программы. Нажмите «Начать трансляцию», чтобы скачать её."), S(LiveStartRefusal.EncoderUnavailable))
        Assert.DoesNotContain("FFmpeg", S(LiveStartRefusal.EncoderUnavailable), StringComparison.OrdinalIgnoreCase)
        Assert.DoesNotContain("encoder", S(LiveStartRefusal.EncoderUnavailable), StringComparison.OrdinalIgnoreCase)
        Assert.Equal(Localization.T("Windows не дала доступ к устройству."), S(LiveStartRefusal.SourceUnavailable))
        Assert.Equal(Localization.T("Выбранное окно не найдено или свёрнуто: откройте его и выберите заново."),
                     S(LiveStartRefusal.SourceUnavailable, LiveWindowCatalog.ReasonUnavailable))
        Assert.Equal(Localization.T("Введите пароль от 1 до 64 символов без управляющих знаков или выберите «Без пароля»."),
                     S(LiveStartRefusal.InvalidLinkPassword))
        Assert.Equal(Localization.T("Трансляция не начата."), S(LiveStartRefusal.None))
        Assert.Equal(Localization.T("Трансляция не начата."), LiveStartRefusals.Sentence(Nothing, 0, False, True))
    End Sub

    <Fact>
    Public Sub Video_without_lan_viewers_names_the_switch()
        Assert.Equal(Localization.T("Для видео нужна отметка «Разрешить зрителям в моей сети» или подключение к серверу обмена. Трансляция не начата."),
                     S(LiveStartRefusal.NoLanAddress, isVideo:=True, lanOn:=False))
        Assert.Equal(Localization.T("В локальной сети нет доступного адреса. Трансляция не начата."),
                     S(LiveStartRefusal.NoLanAddress, isVideo:=True, lanOn:=True))
    End Sub

    <Fact>
    Public Sub Exchange_note_ignores_another_broadcast()
        Assert.Equal("", LiveStartRefusals.ExchangeNote("b1", ExchangeRefusal.Capacity, "b2", True))
        Assert.Equal("", LiveStartRefusals.ExchangeNote("b1", ExchangeRefusal.Capacity, "", True))
        Assert.Equal(LiveStartRefusals.StartRefusalLine(ExchangeRefusal.Capacity, True),
                     LiveStartRefusals.ExchangeNote("b1", ExchangeRefusal.Capacity, "b1", True))
    End Sub

    <Fact>
    Public Sub Hand_off_refusal_for_empty_and_filled_state()
        Assert.NotEqual("", LiveStartRefusals.HandOffRefusal(New LiveProducerState()))
        Assert.Equal("", LiveStartRefusals.HandOffRefusal(New LiveProducerState With {.DescriptorJson = "{}", .BarcodeText = "FMSBCAST1:AAAA"}))
    End Sub

    <Fact>
    Public Sub Source_ended_sentence_names_the_cause()
        Assert.Equal(Localization.T("Сеть стала недоступна. Трансляция остановлена."),
                     LiveStartRefusals.SourceEndedSentence("network-unavailable", LiveSessionKind.Screen, True))
        Assert.Equal(Localization.T("Окно закрыто. Трансляция остановлена."),
                     LiveStartRefusals.SourceEndedSentence("source-ended", LiveSessionKind.Screen, True))
        Assert.Equal(Localization.T("Источник изображения пропал. Трансляция остановлена."),
                     LiveStartRefusals.SourceEndedSentence("source-ended", LiveSessionKind.Camera, False))
        ' FMSWIN-0828: the encoder that dies mid-broadcast has its own sentence for every kind -
        ' an audio broadcast must not get the picture-source words.
        Assert.Equal(Localization.T("Кодировщик прервал работу. Трансляция остановлена."),
                     LiveStartRefusals.SourceEndedSentence("encoder-ended", LiveSessionKind.Microphone, False))
        Assert.Equal(Localization.T("Кодировщик прервал работу. Трансляция остановлена."),
                     LiveStartRefusals.SourceEndedSentence("encoder-ended", LiveSessionKind.SystemAudio, False))
        Assert.Equal(Localization.T("Кодировщик прервал работу. Трансляция остановлена."),
                     LiveStartRefusals.SourceEndedSentence("encoder-ended", LiveSessionKind.Screen, True))
    End Sub

    <Theory>
    <InlineData("Microphone", "None", "Microphone", "AUDIO_ONLY", "Microphone")>
    <InlineData("SystemAudio", "None", "SystemAudio", "AUDIO_ONLY", "SystemAudio")>
    <InlineData("Screen", "SystemAudio", "Screen", "VIDEO_AUDIO", "SystemAudio")>
    <InlineData("Screen", "Microphone", "Screen", "VIDEO_AUDIO", "Microphone")>
    <InlineData("Screen", "None", "Screen", "VIDEO_ONLY", "Microphone")>
    <InlineData("Camera", "Microphone", "Camera", "VIDEO_AUDIO", "Microphone")>
    <InlineData("Camera", "SystemAudio", "Camera", "VIDEO_AUDIO", "SystemAudio")>
    <InlineData("Camera", "None", "Camera", "VIDEO_ONLY", "Microphone")>
    Public Sub Request_follows_the_source(kind As String, videoAudio As String, expectedKind As String, expectedMode As String, expectedAudioKind As String)
        Dim state As LiveSessionState = LiveSessionState.ForTest()
        state.Kind = CType([Enum].Parse(GetType(LiveSessionKind), kind), LiveSessionKind)
        If state.Kind = LiveSessionKind.Screen OrElse state.Kind = LiveSessionKind.Camera Then
            state.VideoAudio = CType([Enum].Parse(GetType(LiveVideoAudioSource), videoAudio), LiveVideoAudioSource)
        End If
        state.Title = "  Show  "
        state.LinkPassword = " pw "
        Dim request As LiveStartRequest = LiveStartRequestBuilder.Build(state)
        Assert.Equal(expectedKind, request.Kind.ToString())
        Assert.Equal(expectedMode, request.Mode)
        Assert.Equal(expectedAudioKind, request.AudioKind.ToString())
        Assert.Equal("Show", request.Title)
        Assert.Equal("pw", request.Password)
        Assert.DoesNotContain("pw", state.ToString())
    End Sub

    ''' <summary>LIVE-BROADCAST items R and Z.1: the form starts generated, and "none" is a choice of its own.</summary>
    <Fact>
    Public Sub The_link_password_starts_generated_and_none_is_an_explicit_choice()
        Dim state As LiveSessionState = LiveSessionState.ForTest()
        Assert.False(state.NoPassword)
        Assert.Equal(8, state.LinkPassword.Length)
        Assert.Equal(state.LinkPassword, LiveStartRequestBuilder.Build(state).Password)
        Assert.NotEqual(state.LinkPassword, LiveSessionState.ForTest().LinkPassword)

        state.NoPassword = True
        Assert.Equal("", LiveStartRequestBuilder.Build(state).Password)
        state.NoPassword = False
        Assert.Equal(state.LinkPassword, LiveStartRequestBuilder.Build(state).Password)
    End Sub

End Class
