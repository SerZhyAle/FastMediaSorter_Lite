Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

''' <summary>Every sentence of the live broadcast flow in one pure class (FMSWIN-0393 stage 16-A1a, structure/sm-broadcasts.md
''' 7.2-7.6). No UI type: the kit page, the tray, the exit question and the old window read the same words.</summary>
Friend NotInheritable Class LiveStartRefusals

    Private Sub New()
    End Sub

    ''' <summary>The sentence of a refused start (7.2). isVideo and lanViewersOn tell apart the two causes the controller
    ''' reports as NoLanAddress.</summary>
    Friend Shared Function Sentence(result As LiveStartResult, port As Integer, isVideo As Boolean, lanViewersOn As Boolean) As String
        If result Is Nothing Then Return Localization.T("Трансляция не начата.")
        If result.Refusal = LiveStartRefusal.SourceUnavailable AndAlso
           String.Equals(result.SeamReason, LiveWindowCatalog.ReasonUnavailable, StringComparison.Ordinal) Then
            Return Localization.T("Выбранное окно не найдено или свёрнуто: откройте его и выберите заново.")
        End If
        Select Case result.Refusal
            Case LiveStartRefusal.GateShut
                Return Localization.T("Эта функция выключена.")
            Case LiveStartRefusal.AlreadyRunning
                Return Localization.T("Другая трансляция уже идёт.")
            Case LiveStartRefusal.NoLanAddress
                If isVideo AndAlso Not lanViewersOn Then
                    Return Localization.T("Для видео нужна отметка «Разрешить зрителям в моей сети» или подключение к серверу обмена. Трансляция не начата.")
                End If
                Return Localization.T("В локальной сети нет доступного адреса. Трансляция не начата.")
            Case LiveStartRefusal.PortTaken
                Return Localization.T("Сетевой канал занят другой программой. Трансляция не начата.")
            Case LiveStartRefusal.EncoderUnavailable
                Return Localization.T("Для трансляции нужна ещё одна часть программы. Нажмите «Начать трансляцию», чтобы скачать её.")
            Case LiveStartRefusal.SourceUnavailable
                Return Localization.T("Windows не дала доступ к устройству.")
            Case LiveStartRefusal.InvalidLinkPassword
                Return Localization.T("Введите пароль от 1 до 64 символов без управляющих знаков или выберите «Без пароля».")
            Case Else
                Return Localization.T("Трансляция не начата.")
        End Select
    End Function

    ''' <summary>7.3: the exchange server did not list a running broadcast. The second sentence is said only when a LAN endpoint
    ''' is really on air.</summary>
    Friend Shared Function StartRefusalLine(refusal As ExchangeRefusal, lanEndpointOn As Boolean) As String
        Dim why As String = StartRefusalReason(refusal)
        If lanEndpointOn Then
            Return Localization.TF("Сервер обмена не внёс эту трансляцию в список ({0}). Она по-прежнему доступна в вашей сети.", why)
        End If
        Return Localization.TF("Сервер обмена не внёс эту трансляцию в список ({0}).", why)
    End Function

    ''' <summary>The reason in words; the raw reason code is never shown.</summary>
    Friend Shared Function StartRefusalReason(refusal As ExchangeRefusal) As String
        Select Case refusal
            Case ExchangeRefusal.Capacity : Return Localization.T("достигнут предел сервера")
            Case ExchangeRefusal.NotPermitted : Return Localization.T("эта учётная запись не может вести трансляции")
            Case ExchangeRefusal.RateLimited : Return Localization.T("слишком много запросов подряд, повторите позже")
            Case Else : Return Localization.T("сервер отклонил запрос")
        End Select
    End Function

    ''' <summary>The note for the on-air id only; "" for an event about another broadcast or with nothing on air.</summary>
    Friend Shared Function ExchangeNote(broadcastId As String, refusal As ExchangeRefusal, onAirId As String, lanEndpointOn As Boolean) As String
        If String.IsNullOrEmpty(onAirId) OrElse Not String.Equals(broadcastId, onAirId, StringComparison.Ordinal) Then Return ""
        Return StartRefusalLine(refusal, lanEndpointOn)
    End Function

    ''' <summary>7.4: "" when the state carries a hand-out, else the reason the hand-out commands are disabled.</summary>
    Friend Shared Function HandOffRefusal(state As LiveProducerState) As String
        If state IsNot Nothing AndAlso Not String.IsNullOrEmpty(state.DescriptorJson) AndAlso Not String.IsNullOrEmpty(state.BarcodeText) Then Return ""
        Return Localization.T("Без пароля эту трансляцию нельзя передать за пределы вашей сети. Остановите её, задайте пароль и начните снова.")
    End Function

    ''' <summary>2.6.5 / 7.6: the cause of an end the person did not ask for.</summary>
    Friend Shared Function SourceEndedSentence(reason As String, kind As LiveSessionKind, wasWindow As Boolean) As String
        If String.Equals(reason, "network-unavailable", StringComparison.Ordinal) Then
            Return Localization.T("Сеть стала недоступна. Трансляция остановлена.")
        End If
        ' FMSWIN-0828: the encoder died mid-broadcast - the page must not keep saying on air for any
        ' kind of source (an audio broadcast would otherwise get the "picture source" words).
        If String.Equals(reason, "encoder-ended", StringComparison.Ordinal) Then
            Return Localization.T("Кодировщик прервал работу. Трансляция остановлена.")
        End If
        If kind = LiveSessionKind.Screen AndAlso wasWindow Then Return Localization.T("Окно закрыто. Трансляция остановлена.")
        Return Localization.T("Источник изображения пропал. Трансляция остановлена.")
    End Function

End Class
