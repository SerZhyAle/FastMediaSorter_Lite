#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

' FMSWIN-0387 P1: the one place that turns a key of WINDOW.md section 6 into the program's words (Localization.ExternalControl.vb holds the
' table). The External control window, the Settings group that enters it and the consent prompt name a word by a key of
' ExternalControlKeys and ask this class for the text, so no surface spells a literal twice and a word changes in one place.
'
' A class with Shared members, not a Module: a Module's members are visible unqualified in the whole assembly, and "Text" and "Name"
' then hide System.Text and every local called "name" (ExternalControlKeys follows the same rule).
'
' Every call below is a literal Localization.T / TF / TC call: the call-site scan of LocalizationParityTests reads the literals, and a key
' that is not in a table is a test failure instead of Russian shown to every language. Words the product already had with the catalog's
' English and Ukrainian cells are read from the older rows; the three whose cells differ or collide (ask, always, online) are read in
' the context "ExternalControl" (see the header of the table file).
'
' Whole-file "#If Not NETFRAMEWORK": the feature is not in the x86 fallback, and no net48 project lists this file.

Public NotInheritable Class ExternalControlWords

    Private Sub New()
    End Sub

    ''' <summary>The context of the words whose plain row belongs to another feature (TC).</summary>
    Public Const Context As String = "ExternalControl"

    ''' <summary>The program's text of a key of WINDOW.md section 6. A key that carries a value returns its template (<c>{0}</c> and
    ''' <c>{1}</c>); <see cref="TextF"/> fills it. A key that is no word of a target returns the key itself, visible and never a crash.</summary>
    Public Shared Function Text(key As String) As String
        Select Case key
            Case ExternalControlKeys.Name : Return Localization.T("Внешнее управление")
            Case ExternalControlKeys.Switch : Return Localization.T("Принимать команды с моих других устройств")
            Case ExternalControlKeys.SwitchNote : Return Localization.T("Выключено, пока вы не включите. Только устройства, которые вы разрешили, и только то, что вы разрешили.")
            Case ExternalControlKeys.Open : Return Localization.T("Открыть внешнее управление")
            Case ExternalControlKeys.Close : Return Localization.T("Закрыть")
            Case ExternalControlKeys.T1 : Return Localization.T("Это устройство")
            Case ExternalControlKeys.StateOff : Return Localization.T("Выключено. Команды с других устройств не принимаются.")
            Case ExternalControlKeys.StateNoServer : Return Localization.T("Ни один подключённый сервер обмена не передаёт команды.")
            Case ExternalControlKeys.OpenExchange : Return Localization.T("Открыть настройки обмена")
            Case ExternalControlKeys.StateSignIn : Return Localization.T("Войдите в этот аккаунт ещё раз, чтобы принимать команды.")
            Case ExternalControlKeys.SignIn : Return Localization.T("Войти снова")
            Case ExternalControlKeys.StateOffline : Return Localization.T("Включено. Сервер обмена сейчас недоступен.")
            Case ExternalControlKeys.StateReady : Return Localization.T("Включено. Разрешённые устройства могут отправлять команды.")
            Case ExternalControlKeys.T2 : Return Localization.T("Ждёт вашего ответа")
            Case ExternalControlKeys.T3 : Return Localization.T("Кто может управлять этим устройством")
            Case ExternalControlKeys.T3Off : Return Localization.T("Включите приём команд, чтобы выбрать устройства.")
            Case ExternalControlKeys.T3Empty : Return Localization.T("Пока ни одно другое устройство вашего аккаунта не может отправлять команды. Войдите на нём в тот же аккаунт.")
            Case ExternalControlKeys.Online : Return Localization.TC("ExternalControl", "В сети")
            Case ExternalControlKeys.OfflineSince : Return Localization.T("Не в сети с {0}")
            Case ExternalControlKeys.AllowDevice : Return Localization.T("Разрешить это устройство")
            Case ExternalControlKeys.ClassSafe : Return Localization.T("Безопасные команды")
            Case ExternalControlKeys.ClassReadsUserData : Return Localization.T("Команды, которые читают ваши данные")
            Case ExternalControlKeys.ClassWritesUserData : Return Localization.T("Команды, которые изменяют ваши данные")
            Case ExternalControlKeys.ClassLeavesMachine : Return Localization.T("Команды, которые отправляют ваши данные с этого устройства")
            Case ExternalControlKeys.ClassDevicePower : Return Localization.T("Команды, которые управляют питанием и экраном этого устройства")
            Case ExternalControlKeys.ClassRunsCode : Return Localization.T("Команды, которые выполняют ваш текст терминала на этом устройстве")
            Case ExternalControlKeys.TransportServer : Return Localization.T("Сервер обмена")
            Case ExternalControlKeys.TransportViaGd : Return Localization.T("через GD")
            Case ExternalControlKeys.NoAccess : Return Localization.T("Нет доступа")
            Case ExternalControlKeys.Ask : Return Localization.TC("ExternalControl", "Спрашивать каждый раз")
            Case ExternalControlKeys.Always : Return Localization.TC("ExternalControl", "Разрешать всегда")
            Case ExternalControlKeys.AlwaysTitle : Return Localization.T("Разрешать такие команды всегда?")
            Case ExternalControlKeys.AlwaysBody : Return Localization.T("{0} будет выполнять такие команды на этом устройстве, не спрашивая вас.")
            Case ExternalControlKeys.Cancel : Return Localization.T("Отмена")
            Case ExternalControlKeys.SaveFailed : Return Localization.T("Изменение не сохранено. Попробуйте ещё раз.")
            Case ExternalControlKeys.T4 : Return Localization.T("Команды, которые принимает эта программа")
            Case ExternalControlKeys.AsksHere : Return Localization.T("Каждый раз спрашивает на этом устройстве")
            Case ExternalControlKeys.T5 : Return Localization.T("Последние запросы")
            Case ExternalControlKeys.T5Empty : Return Localization.T("Запросов пока не было.")
            Case ExternalControlKeys.OpenLog : Return Localization.T("Открыть весь журнал")
            Case ExternalControlKeys.PromptTitle : Return Localization.T("{0} просит {1}")
            Case ExternalControlKeys.PromptKind : Return Localization.T("Вид: {0}")
            Case ExternalControlKeys.PromptCountdown : Return Localization.T("Ответьте в течение {0} с. Без ответа команда не выполняется.")
            Case ExternalControlKeys.Allow : Return Localization.T("Разрешить")
            Case ExternalControlKeys.Decline : Return Localization.T("Отклонить")
            Case ExternalControlKeys.PowerTitle : Return Localization.TC(ExternalControlWords.Context, "{0} просит {1}")
            Case ExternalControlKeys.PowerCountdown : Return Localization.T("Выполнится через {0} с. Отмените, чтобы остановить.")
            Case ExternalControlKeys.PowerCancel : Return Localization.TC(ExternalControlWords.Context, "Отменить")
            Case ExternalControlKeys.C1 : Return Localization.T("Устройства, которыми можно управлять")
            Case ExternalControlKeys.C1Empty : Return Localization.T("Пока ни одно устройство вашего аккаунта не принимает команды. На том устройстве откройте внешнее управление и включите приём команд.")
            Case ExternalControlKeys.C2 : Return Localization.T("Команды")
            Case ExternalControlKeys.Send : Return Localization.T("Отправить")
            Case ExternalControlKeys.Waiting : Return Localization.T("Ждём ответа..")
            Case ExternalControlKeys.WaitingGd : Return Localization.T("Ждём ответа через GD, до {0} мин..")
            Case ExternalControlKeys.SendTitle : Return Localization.T("Отправить эту команду?")
            Case ExternalControlKeys.C3 : Return Localization.T("Отправленные команды")
            Case ExternalControlKeys.C3Empty : Return Localization.T("Команды ещё не отправлялись.")
            Case Else : Return If(key, String.Empty)
        End Select
    End Function

    ''' <summary>The keys whose text carries a value, with what each placeholder stands for in the order of the catalog's row:
    ''' <c>offline-since</c> {0} the time; <c>always-body</c> {0} the device name; <c>prompt-title</c> {0} the device name, {1} the program;
    ''' <c>prompt-kind</c> {0} the class name; <c>prompt-countdown</c> {0} the seconds; <c>power-title</c> {0} the device name, {1} the
    ''' action; <c>power-countdown</c> {0} the seconds; <c>waiting-gd</c> {0} the minutes.</summary>
    Public Shared Function TakesValues(key As String) As Boolean
        Select Case key
            Case ExternalControlKeys.OfflineSince, ExternalControlKeys.AlwaysBody, ExternalControlKeys.PromptTitle,
                 ExternalControlKeys.PromptKind, ExternalControlKeys.PromptCountdown,
                 ExternalControlKeys.PowerTitle, ExternalControlKeys.PowerCountdown, ExternalControlKeys.WaitingGd
                Return True
            Case Else
                Return False
        End Select
    End Function

    ''' <summary>The text of a key that carries a value, with the values filled (a value never joins a translated string by concatenation).
    ''' A key without a value returns its text unchanged.</summary>
    Public Shared Function TextF(key As String, ParamArray args As Object()) As String
        Select Case key
            Case ExternalControlKeys.OfflineSince : Return Localization.TF("Не в сети с {0}", args)
            Case ExternalControlKeys.AlwaysBody : Return Localization.TF("{0} будет выполнять такие команды на этом устройстве, не спрашивая вас.", args)
            Case ExternalControlKeys.PromptTitle : Return Localization.TF("{0} просит {1}", Arg(args, 0), Arg(args, 1))
            Case ExternalControlKeys.PromptKind : Return Localization.TF("Вид: {0}", args)
            Case ExternalControlKeys.PromptCountdown : Return Localization.TF("Ответьте в течение {0} с. Без ответа команда не выполняется.", args)
            Case ExternalControlKeys.PowerTitle
                ' The catalog's English cell ("{0} asks to {1}") differs from prompt-title's plain row, so the row lives in the
                ' context and formats through SafeFormat (TC has no format of its own).
                Return Localization.SafeFormat(Localization.TC(ExternalControlWords.Context, "{0} просит {1}"), args)
            Case ExternalControlKeys.PowerCountdown : Return Localization.TF("Выполнится через {0} с. Отмените, чтобы остановить.", args)
            Case ExternalControlKeys.WaitingGd : Return Localization.TF("Ждём ответа через GD, до {0} мин..", args)
            Case Else : Return Text(key)
        End Select
    End Function

    Private Shared Function Arg(args As Object(), index As Integer) As Object
        Return If(args IsNot Nothing AndAlso index >= 0 AndAlso index < args.Length, args(index), Nothing)
    End Function

    ''' <summary>The name of a risk class in the program's words (<c>class-*</c>).</summary>
    Public Shared Function ClassName(risk As RemoteControlRisk) As String
        Return Text(ExternalControlKeys.ClassKey(risk))
    End Function

    ''' <summary>The label of one choice of a class row (<c>no-access</c>, <c>ask</c>, <c>always</c>).</summary>
    Public Shared Function ChoiceText(choice As ExternalControlChoice) As String
        Return Text(ExternalControlKeys.ChoiceKey(choice))
    End Function

    ''' <summary>The word of an outcome token of <see cref="ExternalControlKeys.OutcomeTokens"/> (WINDOW.md section 6, "The outcome
    ''' words"), and of the controller's own <see cref="ExternalControlKeys.OutcomeTimeout"/> (C3 only). A token that is no outcome
    ''' word returns the token itself.</summary>
    Public Shared Function OutcomeWord(token As String) As String
        Select Case token
            Case ExternalControlKeys.OutcomeDone : Return Localization.T("выполнено")
            Case ExternalControlKeys.OutcomeAccepted : Return Localization.T("принято")
            Case ExternalControlKeys.OutcomeBusy : Return Localization.T("занято")
            Case ExternalControlKeys.OutcomeFailed : Return Localization.T("не удалось")
            Case ExternalControlKeys.OutcomeNotPermitted : Return Localization.T("не разрешено")
            Case ExternalControlKeys.OutcomeDeclined : Return Localization.T("отклонено")
            Case ExternalControlKeys.OutcomeExpired : Return Localization.T("слишком поздно")
            Case ExternalControlKeys.OutcomeUnknownVerb : Return Localization.T("нет такой команды")
            Case ExternalControlKeys.OutcomeBadArgument : Return Localization.T("неверные аргументы")
            Case ExternalControlKeys.OutcomeSealedFailed : Return Localization.T("не удалось открыть")
            Case ExternalControlKeys.OutcomePowerCancelled : Return Localization.T("отменено на устройстве")
            Case ExternalControlKeys.OutcomeTimeout
                ' FMSWIN-0625 P5: the controller's own word (C3 only, WINDOW.md section 6) - a target's log never carries it.
                Return Localization.T("нет ответа вовремя")
            Case Else : Return If(token, String.Empty)
        End Select
    End Function

    ''' <summary>FMSWIN-0625 (WINDOW.md C2, REMOTE-CONTROL 0.11 rule 13): what a controller shows instead of an answer it could
    ''' not read - the sentence of the answer's DEVICE-EXCHANGE 1.18 item GE row with its next step; a clear `not-permitted`
    ''' (a guest account) is item CZ's guest row. <see cref="RemoteControlRefusalRow.None"/> returns Nothing: the answer is a
    ''' token of APP-COMMANDS rule 12 or the verb's own (item GE's gap), shown with the word of its outcome. Never the answer's
    ''' `message`.</summary>
    Public Shared Function RefusalRowText(row As RemoteControlRefusalRow) As String
        Select Case row
            Case RemoteControlRefusalRow.Unavailable : Return Localization.T("Другое устройство сейчас недоступно. Программу можно попросить, только пока она запущена и в сети.")
            Case RemoteControlRefusalRow.Unsupported : Return Localization.T("Эта программа не принимает команды с других устройств.")
            Case RemoteControlRefusalRow.GuestNotPermitted : Return ConnectionDiagnosisLocalization.GetMessageText("not-permitted")
            Case RemoteControlRefusalRow.NotPermitted : Return Localization.T("Эта программа не принимает эту команду с этого устройства. Включите приём команд и разрешите это устройство в настройках той программы.")
            Case RemoteControlRefusalRow.Declined : Return Localization.T("Другое устройство не приняло эту команду.")
            Case RemoteControlRefusalRow.Expired : Return Localization.T("Команда пришла слишком поздно и не выполнена. Проверьте часы на обоих устройствах и отправьте её снова.")
            Case RemoteControlRefusalRow.Timeout : Return Localization.T("Другое устройство не ответило вовремя. Если оно ждёт подтверждения, подтвердите на том устройстве.")
            Case Else : Return Nothing
        End Select
    End Function

    ''' <summary>FMSWIN-0625 (WINDOW.md C2): the data of a done answer as the one line the window shows under the verb - every
    ''' member of the answer's data object as «key: value», joined with «; » (the product's own rendering of the state line of a
    ''' `device status` answer, section 8). Empty for no data; a text that is not one JSON object is shown as it came.</summary>
    Public Shared Function DataLine(dataJson As String) As String
        If String.IsNullOrWhiteSpace(dataJson) Then Return String.Empty
        Try
            Using doc As System.Text.Json.JsonDocument = System.Text.Json.JsonDocument.Parse(dataJson)
                If doc.RootElement.ValueKind <> System.Text.Json.JsonValueKind.Object Then Return dataJson.Trim()
                Dim parts As New List(Of String)()
                For Each member As System.Text.Json.JsonProperty In doc.RootElement.EnumerateObject()
                    Dim value As System.Text.Json.JsonElement = member.Value
                    Select Case value.ValueKind
                        Case System.Text.Json.JsonValueKind.String : parts.Add(member.Name & ": " & value.GetString())
                        Case System.Text.Json.JsonValueKind.True, System.Text.Json.JsonValueKind.False,
                             System.Text.Json.JsonValueKind.Number : parts.Add(member.Name & ": " & value.GetRawText())
                        Case Else : parts.Add(member.Name & ": " & value.GetRawText())
                    End Select
                Next
                Return String.Join("; ", parts)
            End Using
        Catch ex As System.Text.Json.JsonException
            Return dataJson.Trim()
        End Try
    End Function

    ''' <summary>The words a T5 line needs, bound to this program's words: the outcome words of this module and the time as the person
    ''' reads it; <paramref name="verbSummary"/> is the product's summary of a verb (RemoteConsentPrompt.VerbWords,
    ''' the same words the consent window shows).</summary>
    Public Shared Function LineWords(verbSummary As Func(Of String, String)) As ExternalControlLineWords
        Dim words As New ExternalControlLineWords()
        words.VerbSummary = verbSummary
        words.OutcomeWord = AddressOf OutcomeWord
        words.UnknownDevice = "?"
        Return words
    End Function

End Class
#End If
