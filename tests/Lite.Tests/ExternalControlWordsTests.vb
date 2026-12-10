#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
Imports System.Text.RegularExpressions
Imports Xunit

''' <summary>
''' FMSWIN-0387 P1: the fixed words of the External control window, held against the catalog.
'''
''' The table below is transcribed ONCE from WINDOWS section 6 of the REMOTE-CONTROL contract (WINDOW.md 0.11, "The words", and its
''' "outcome words" table) - key, English, Russian, Ukrainian, exactly as authored, in the catalog's order (the 0.11 rows of
''' FMSWIN-0625 and the 0.12 `class-runs-code` row of FMSWIN-0630 included). The catalog writes a value
''' as <c>{time}</c>, <c>{deviceName}</c>, <c>{program}</c>, <c>{class name}</c> or <c>{n}</c>; here each is the TF placeholder of the
''' program's table, in the order of the catalog's row: offline-since {0}=time; always-body {0}=deviceName; prompt-title {0}=deviceName,
''' {1}=program; prompt-kind {0}=class name; prompt-countdown {0}=n. Nothing else differs from the catalog.
'''
''' What is held: the three authored languages read back cell for cell through <see cref="ExternalControlWords"/> (so a rewording of a
''' table row, or a key bound to the wrong row, fails here), every one of the 13 languages has a non-empty cell with no Cyrillic outside
''' ru and uk, a word with a value formats with every value present, and the key lists of <see cref="ExternalControlKeys"/> are the
''' catalog's lists. The language is process-wide state, so the class is in the LocalizationState collection and puts it back.
''' </summary>
<Collection("LocalizationState")>
Public Class ExternalControlWordsTests

    ''' <summary>key, English, Russian, Ukrainian - the catalog's cells.</summary>
    Private Shared Function Cells(key As String, en As String, ru As String, uk As String) As String()
        Return New String() {key, en, ru, uk}
    End Function

    Private Shared ReadOnly Words As IReadOnlyList(Of String()) = New List(Of String())({
        Cells("name", "External control", "Внешнее управление", "Зовнішнє керування"),
        Cells("switch", "Listen to commands from my other devices", "Принимать команды с моих других устройств", "Приймати команди з моїх інших пристроїв"),
        Cells("switch-note", "Off until you turn it on. Only the devices you allow, and only what you allow.", "Выключено, пока вы не включите. Только устройства, которые вы разрешили, и только то, что вы разрешили.", "Вимкнено, доки ви не ввімкнете. Лише пристрої, які ви дозволили, і лише те, що ви дозволили."),
        Cells("open", "Open External control", "Открыть внешнее управление", "Відкрити зовнішнє керування"),
        Cells("close", "Close", "Закрыть", "Закрити"),
        Cells("t1", "This device", "Это устройство", "Цей пристрій"),
        Cells("state-off", "Off. Commands from other devices are not accepted.", "Выключено. Команды с других устройств не принимаются.", "Вимкнено. Команди з інших пристроїв не приймаються."),
        Cells("state-no-server", "No connected exchange server carries commands.", "Ни один подключённый сервер обмена не передаёт команды.", "Жоден під'єднаний сервер обміну не передає команди."),
        Cells("open-exchange", "Open exchange settings", "Открыть настройки обмена", "Відкрити налаштування обміну"),
        Cells("state-sign-in", "Sign in to this account again to accept commands.", "Войдите в этот аккаунт ещё раз, чтобы принимать команды.", "Увійдіть у цей акаунт ще раз, щоб приймати команди."),
        Cells("sign-in", "Sign in again", "Войти снова", "Увійти знову"),
        Cells("state-offline", "On. The exchange server cannot be reached right now.", "Включено. Сервер обмена сейчас недоступен.", "Увімкнено. Сервер обміну зараз недоступний."),
        Cells("state-ready", "On. The devices you allow can send commands now.", "Включено. Разрешённые устройства могут отправлять команды.", "Увімкнено. Дозволені пристрої можуть надсилати команди."),
        Cells("t2", "Waiting for your answer", "Ждёт вашего ответа", "Чекає на вашу відповідь"),
        Cells("t3", "Who can control this device", "Кто может управлять этим устройством", "Хто може керувати цим пристроєм"),
        Cells("t3-off", "Turn on listening to choose devices.", "Включите приём команд, чтобы выбрать устройства.", "Увімкніть приймання команд, щоб вибрати пристрої."),
        Cells("t3-empty", "No other device of your account can send commands yet. Sign in on it with the same account.", "Пока ни одно другое устройство вашего аккаунта не может отправлять команды. Войдите на нём в тот же аккаунт.", "Поки жоден інший пристрій вашого акаунта не може надсилати команди. Увійдіть на ньому в той самий акаунт."),
        Cells("online", "Online", "В сети", "У мережі"),
        Cells("offline-since", "Offline since {0}", "Не в сети с {0}", "Не в мережі з {0}"),
        Cells("allow-device", "Allow this device", "Разрешить это устройство", "Дозволити цей пристрій"),
        Cells("class-safe", "Safe commands", "Безопасные команды", "Безпечні команди"),
        Cells("class-reads-user-data", "Commands that read your data", "Команды, которые читают ваши данные", "Команди, що читають ваші дані"),
        Cells("class-writes-user-data", "Commands that change your data", "Команды, которые изменяют ваши данные", "Команди, що змінюють ваші дані"),
        Cells("class-leaves-machine", "Commands that send your data off this device", "Команды, которые отправляют ваши данные с этого устройства", "Команди, що надсилають ваші дані з цього пристрою"),
        Cells("class-device-power", "Commands that control this device's power and screen", "Команды, которые управляют питанием и экраном этого устройства", "Команди, що керують живленням і екраном цього пристрою"),
        Cells("class-runs-code", "Commands that run your terminal text on this device", "Команды, которые выполняют ваш текст терминала на этом устройстве", "Команди, що виконують ваш текст терміналу на цьому пристрої"),
        Cells("transport-server", "Exchange server", "Сервер обмена", "Сервер обміну"),
        Cells("transport-via-gd", "via GD", "через GD", "через GD"),
        Cells("no-access", "No access", "Нет доступа", "Немає доступу"),
        Cells("ask", "Ask each time", "Спрашивать каждый раз", "Питати щоразу"),
        Cells("always", "Always allow", "Разрешать всегда", "Дозволяти завжди"),
        Cells("always-title", "Always allow this kind?", "Разрешать такие команды всегда?", "Дозволяти такі команди завжди?"),
        Cells("always-body", "{0} will run commands of this kind on this device without asking you.", "{0} будет выполнять такие команды на этом устройстве, не спрашивая вас.", "{0} виконуватиме такі команди на цьому пристрої, не питаючи вас."),
        Cells("cancel", "Cancel", "Отмена", "Скасувати"),
        Cells("save-failed", "This change was not saved. Try again.", "Изменение не сохранено. Попробуйте ещё раз.", "Зміну не збережено. Спробуйте ще раз."),
        Cells("t4", "Commands this program accepts", "Команды, которые принимает эта программа", "Команди, які приймає ця програма"),
        Cells("asks-here", "Asks on this device every time", "Каждый раз спрашивает на этом устройстве", "Щоразу питає на цьому пристрої"),
        Cells("t5", "Recent requests", "Последние запросы", "Останні запити"),
        Cells("t5-empty", "No requests yet.", "Запросов пока не было.", "Запитів поки не було."),
        Cells("open-log", "Open the full log", "Открыть весь журнал", "Відкрити весь журнал"),
        Cells("prompt-title", "{0} asks {1}", "{0} просит {1}", "{0} просить {1}"),
        Cells("prompt-kind", "Kind: {0}", "Вид: {0}", "Вид: {0}"),
        Cells("prompt-countdown", "Answer within {0} s. Without an answer the command is not run.", "Ответьте в течение {0} с. Без ответа команда не выполняется.", "Дайте відповідь протягом {0} с. Без відповіді команда не виконується."),
        Cells("allow", "Allow", "Разрешить", "Дозволити"),
        Cells("decline", "Decline", "Отклонить", "Відхилити"),
        Cells("power-title", "{0} asks to {1}", "{0} просит {1}", "{0} просить {1}"),
        Cells("power-countdown", "Runs in {0} s. Cancel to stop it.", "Выполнится через {0} с. Отмените, чтобы остановить.", "Виконається через {0} с. Скасуйте, щоб зупинити."),
        Cells("power-cancel", "Cancel", "Отменить", "Скасувати"),
        Cells("c1", "Devices you can control", "Устройства, которыми можно управлять", "Пристрої, якими можна керувати"),
        Cells("c1-empty", "No device of your account accepts commands yet. On that device open External control and turn on listening.", "Пока ни одно устройство вашего аккаунта не принимает команды. На том устройстве откройте внешнее управление и включите приём команд.", "Поки жоден пристрій вашого акаунту не приймає команди. На тому пристрої відкрийте зовнішнє керування й увімкніть приймання команд."),
        Cells("c2", "Commands", "Команды", "Команди"),
        Cells("send", "Send", "Отправить", "Надіслати"),
        Cells("waiting", "Waiting for the answer..", "Ждём ответа..", "Чекаємо на відповідь.."),
        Cells("waiting-gd", "Waiting for the answer via GD, up to {0} min..", "Ждём ответа через GD, до {0} мин..", "Чекаємо на відповідь через GD, до {0} хв.."),
        Cells("send-title", "Send this command?", "Отправить эту команду?", "Надіслати цю команду?"),
        Cells("c3", "Sent commands", "Отправленные команды", "Надіслані команди"),
        Cells("c3-empty", "No commands sent yet.", "Команды ещё не отправлялись.", "Команди ще не надсилалися.")}).AsReadOnly()

    ''' <summary>The outcome words: token, English, Russian, Ukrainian. <c>timeout</c> is the controller's (C3) and is not a target word.</summary>
    Private Shared ReadOnly Outcomes As IReadOnlyList(Of String()) = New List(Of String())({
        Cells("done", "done", "выполнено", "виконано"),
        Cells("accepted", "accepted", "принято", "прийнято"),
        Cells("busy", "busy", "занято", "зайнято"),
        Cells("failed", "failed", "не удалось", "не вдалося"),
        Cells("not-permitted", "not allowed", "не разрешено", "не дозволено"),
        Cells("declined", "declined", "отклонено", "відхилено"),
        Cells("expired", "too late", "слишком поздно", "надто пізно"),
        Cells("unknown-verb", "no such command", "нет такой команды", "немає такої команди"),
        Cells("bad-argument", "wrong arguments", "неверные аргументы", "хибні аргументи"),
        Cells("sealed-failed", "could not be opened", "не удалось открыть", "не вдалося відкрити"),
        Cells("power-cancelled", "cancelled on the device", "отменено на устройстве", "скасовано на пристрої")}).AsReadOnly()

    ''' <summary>The keys that carry a value, and the arguments a fact gives them (one per placeholder of the row).</summary>
    Private Shared ReadOnly WithValues As IReadOnlyDictionary(Of String, Object()) = New Dictionary(Of String, Object())(StringComparer.Ordinal) From {
        {"offline-since", New Object() {"VAL-A"}},
        {"always-body", New Object() {"VAL-A"}},
        {"prompt-title", New Object() {"VAL-A", "VAL-B"}},
        {"prompt-kind", New Object() {"VAL-A"}},
        {"prompt-countdown", New Object() {"VAL-A"}},
        {"power-title", New Object() {"VAL-A", "VAL-B"}},
        {"power-countdown", New Object() {"VAL-A"}},
        {"waiting-gd", New Object() {"VAL-A"}}}

    Private Shared ReadOnly Cyrillic As New Regex("[Ѐ-ӿ]")

    ' index of the authored language in a row of the tables above
    Private Const EnglishColumn As Integer = 1
    Private Const RussianColumn As Integer = 2
    Private Const UkrainianColumn As Integer = 3

    Private Shared Function Cell(row As String(), code As String) As String
        Select Case code
            Case "en" : Return row(EnglishColumn)
            Case "ru" : Return row(RussianColumn)
            Case Else : Return row(UkrainianColumn)
        End Select
    End Function

    ''' <summary>Runs <paramref name="body"/> with the language set to each code, and puts the language back.</summary>
    Private Shared Sub InEachLanguage(codes As IEnumerable(Of String), body As Action(Of String))
        Dim saved As String = Localization.CurrentCode
        Try
            For Each code As String In codes
                Localization.CurrentCode = code
                body.Invoke(code)
            Next
        Finally
            Localization.CurrentCode = saved
        End Try
    End Sub

    <Fact>
    Public Sub TheKeyLists_AreTheCatalogLists_InTheCatalogOrder()
        Assert.Equal(Words.Select(Function(r) r(0)).ToArray(), ExternalControlKeys.TargetKeys.ToArray())
        Assert.Equal(Outcomes.Select(Function(r) r(0)).ToArray(), ExternalControlKeys.OutcomeTokens.ToArray())
        Assert.Equal(57, ExternalControlKeys.TargetKeys.Count)
        Assert.DoesNotContain("timeout", ExternalControlKeys.OutcomeTokens)
        Assert.Equal(ExternalControlKeys.TargetKeys.Count, ExternalControlKeys.TargetKeys.Distinct(StringComparer.Ordinal).Count())
    End Sub

    <Theory>
    <InlineData("ru")>
    <InlineData("en")>
    <InlineData("uk")>
    Public Sub EveryWord_InTheThreeAuthoredLanguages_IsTheCatalogCell(code As String)
        Dim mismatches As New List(Of String)()
        InEachLanguage({code}, Sub(c)
                                   For Each row As String() In Words
                                       Dim actual As String = ExternalControlWords.Text(row(0))
                                       If Not String.Equals(actual, Cell(row, c), StringComparison.Ordinal) Then
                                           mismatches.Add(c & " " & row(0) & ": [" & actual & "] instead of [" & Cell(row, c) & "]")
                                       End If
                                   Next
                               End Sub)
        Assert.True(mismatches.Count = 0, String.Join(vbLf, mismatches))
    End Sub

    ''' <summary>FMSWIN-0625 P5: the controller's own outcome word (WINDOW.md section 6, "The outcome words"): `timeout` is C3 only -
    ''' the wait budget of REMOTE-CONTROL rules 13/24 passed with no answer. A target's log never carries it, so it is not in
    ''' <see cref="ExternalControlKeys.OutcomeTokens"/>; the word itself is the catalog's cell in the three authored languages.</summary>
    <Theory>
    <InlineData("ru", "нет ответа вовремя")>
    <InlineData("en", "no answer in time")>
    <InlineData("uk", "немає відповіді вчасно")>
    Public Sub TheControllersOwnOutcomeWord_IsTheCatalogCell(code As String, expected As String)
        Dim actual As String = ""
        InEachLanguage({code}, Sub(c) actual = ExternalControlWords.OutcomeWord(ExternalControlKeys.OutcomeTimeout))
        Assert.Equal(expected, actual)
    End Sub

    <Theory>
    <InlineData("ru")>
    <InlineData("en")>
    <InlineData("uk")>
    Public Sub EveryOutcomeWord_InTheThreeAuthoredLanguages_IsTheCatalogCell(code As String)
        Dim mismatches As New List(Of String)()
        InEachLanguage({code}, Sub(c)
                                   For Each row As String() In Outcomes
                                       Dim actual As String = ExternalControlWords.OutcomeWord(row(0))
                                       If Not String.Equals(actual, Cell(row, c), StringComparison.Ordinal) Then
                                           mismatches.Add(c & " " & row(0) & ": [" & actual & "] instead of [" & Cell(row, c) & "]")
                                       End If
                                   Next
                               End Sub)
        Assert.True(mismatches.Count = 0, String.Join(vbLf, mismatches))
    End Sub

    <Fact>
    Public Sub EveryWord_InEveryLanguage_IsFilledAndLeaksNoCyrillicOutsideRussianAndUkrainian()
        Dim faults As New List(Of String)()
        InEachLanguage(Localization.Codes, Sub(code)
                                               Dim cyrillicAllowed As Boolean = code = "ru" OrElse code = "uk"
                                               For Each key As String In ExternalControlKeys.TargetKeys
                                                   Check(faults, code, key, ExternalControlWords.Text(key), cyrillicAllowed)
                                               Next
                                               For Each token As String In ExternalControlKeys.OutcomeTokens
                                                   Check(faults, code, "outcome " & token, ExternalControlWords.OutcomeWord(token), cyrillicAllowed)
                                               Next
                                           End Sub)
        Assert.True(faults.Count = 0, String.Join(vbLf, faults))
    End Sub

    Private Shared Sub Check(faults As List(Of String), code As String, label As String, text As String, cyrillicAllowed As Boolean)
        If String.IsNullOrWhiteSpace(text) Then
            faults.Add(code & " " & label & ": empty")
        ElseIf Not cyrillicAllowed AndAlso Cyrillic.IsMatch(text) Then
            faults.Add(code & " " & label & ": Cyrillic in a non-Cyrillic language [" & text & "]")
        End If
    End Sub

    <Fact>
    Public Sub EveryLanguage_ExceptRussianAndEnglish_TranslatesTheWords_NoCellStaysTheRussianKey()
        Dim same As New List(Of String)()
        InEachLanguage(Localization.Codes.Where(Function(c) c <> "ru" AndAlso c <> "en"), Sub(code)
                                                                                                For Each row As String() In Words
                                                                                                    If String.Equals(ExternalControlWords.Text(row(0)), row(RussianColumn), StringComparison.Ordinal) AndAlso Not (code = "uk" AndAlso String.Equals(row(UkrainianColumn), row(RussianColumn), StringComparison.Ordinal)) Then same.Add(code & " " & row(0)) ' the catalog's own Ukrainian cell may be the Russian word (prompt-kind: "Вид: {0}")
                                                                                                Next
                                                                                            End Sub)
        Assert.True(same.Count = 0, "A cell shows the Russian key (unregistered row): " & String.Join(", ", same))
    End Sub

    <Fact>
    Public Sub TheFiveWordsWithAValue_FormatWithEveryValuePresent_InEveryLanguage()
        Dim faults As New List(Of String)()
        InEachLanguage(Localization.Codes, Sub(code)
                                               For Each pair As KeyValuePair(Of String, Object()) In WithValues
                                                   Dim text As String = ExternalControlWords.TextF(pair.Key, pair.Value)
                                                   If text.Contains("{") OrElse text.Contains("}") Then faults.Add(code & " " & pair.Key & ": a placeholder is left [" & text & "]")
                                                   For Each value As Object In pair.Value
                                                       If Not text.Contains(CStr(value)) Then faults.Add(code & " " & pair.Key & ": value " & CStr(value) & " is missing [" & text & "]")
                                                   Next
                                               Next
                                           End Sub)
        Assert.True(faults.Count = 0, String.Join(vbLf, faults))
    End Sub

    <Fact>
    Public Sub TakesValues_IsTrueForTheWordsWithAValueAndFalseForEveryOtherKey()
        For Each key As String In ExternalControlKeys.TargetKeys
            Assert.Equal(WithValues.ContainsKey(key), ExternalControlWords.TakesValues(key))
        Next
        Assert.False(ExternalControlWords.TakesValues("no-such-key"))
        ' a word with no value is returned as it is by TextF
        InEachLanguage({"en"}, Sub(code) Assert.Equal("Safe commands", ExternalControlWords.TextF("class-safe", "ignored")))
    End Sub

    <Fact>
    Public Sub ThePlaceholderRows_KeepTheCatalogOrderOfTheirValues_InEnglish()
        InEachLanguage({"en"}, Sub(code)
                                   Assert.Equal("Offline since 10:15", ExternalControlWords.TextF("offline-since", "10:15"))
                                   Assert.Equal("Phone will run commands of this kind on this device without asking you.", ExternalControlWords.TextF("always-body", "Phone"))
                                   Assert.Equal("Phone asks Fast Media Sorter", ExternalControlWords.TextF("prompt-title", "Phone", "Fast Media Sorter"))
                                   Assert.Equal("Kind: Safe commands", ExternalControlWords.TextF("prompt-kind", "Safe commands"))
                                   Assert.Equal("Answer within 60 s. Without an answer the command is not run.", ExternalControlWords.TextF("prompt-countdown", 60))
                                   Assert.Equal("Phone asks to shut down", ExternalControlWords.TextF("power-title", "Phone", "shut down"))
                                   Assert.Equal("Runs in 15 s. Cancel to stop it.", ExternalControlWords.TextF("power-countdown", 15))
                                   Assert.Equal("Waiting for the answer via GD, up to 15 min..", ExternalControlWords.TextF("waiting-gd", 15))
                               End Sub)
    End Sub

    <Fact>
    Public Sub ClassNamesAndChoiceLabels_AreTheWordsOfTheirKeys()
        InEachLanguage({"en"}, Sub(code)
                                   Assert.Equal("Safe commands", ExternalControlWords.ClassName(RemoteControlRisk.Safe))
                                   Assert.Equal("Commands that read your data", ExternalControlWords.ClassName(RemoteControlRisk.ReadsUserData))
                                   Assert.Equal("Commands that change your data", ExternalControlWords.ClassName(RemoteControlRisk.WritesUserData))
                                   Assert.Equal("Commands that send your data off this device", ExternalControlWords.ClassName(RemoteControlRisk.LeavesMachine))
                                   Assert.Equal("Commands that control this device's power and screen", ExternalControlWords.ClassName(RemoteControlRisk.DevicePower))
                                   Assert.Equal("Commands that run your terminal text on this device", ExternalControlWords.ClassName(RemoteControlRisk.RunsCode))
                                   Assert.Equal("No access", ExternalControlWords.ChoiceText(ExternalControlChoice.NoAccess))
                                   Assert.Equal("Ask each time", ExternalControlWords.ChoiceText(ExternalControlChoice.Ask))
                                   Assert.Equal("Always allow", ExternalControlWords.ChoiceText(ExternalControlChoice.Always))
                               End Sub)
    End Sub

    <Fact>
    Public Sub AKeyThatIsNoWord_ReturnsItself_AndNeverThrows()
        Assert.Equal("no-such-key", ExternalControlWords.Text("no-such-key"))
        Assert.Equal(String.Empty, ExternalControlWords.Text(Nothing))
        Assert.Equal("no-such-token", ExternalControlWords.OutcomeWord("no-such-token"))
        Assert.Equal(String.Empty, ExternalControlWords.OutcomeWord(Nothing))
    End Sub

    <Fact>
    Public Sub TheLineWords_AreBoundToTheOutcomeWordsOfThisModule()
        InEachLanguage({"en"}, Sub(code)
                                   Dim lineWords As ExternalControlLineWords = ExternalControlWords.LineWords(Function(verb) verb.ToUpperInvariant())
                                   Assert.Equal("done", lineWords.OutcomeWord.Invoke("done"))
                                   Assert.Equal("could not be opened", lineWords.OutcomeWord.Invoke("sealed-failed"))
                                   Assert.Equal("GO", lineWords.VerbSummary.Invoke("go"))
                                   Assert.Equal("?", lineWords.UnknownDevice)
                               End Sub)
    End Sub

    <Fact>
    Public Sub TheKeyHelpers_NameTheKeyOfEachRiskChoiceStateAndAction()
        Assert.Equal("class-safe", ExternalControlKeys.ClassKey(RemoteControlRisk.Safe))
        Assert.Equal("class-reads-user-data", ExternalControlKeys.ClassKey(RemoteControlRisk.ReadsUserData))
        Assert.Equal("class-writes-user-data", ExternalControlKeys.ClassKey(RemoteControlRisk.WritesUserData))
        Assert.Equal("class-leaves-machine", ExternalControlKeys.ClassKey(RemoteControlRisk.LeavesMachine))
        Assert.Equal("class-runs-code", ExternalControlKeys.ClassKey(RemoteControlRisk.RunsCode))
        Assert.Equal("no-access", ExternalControlKeys.ChoiceKey(ExternalControlChoice.NoAccess))
        Assert.Equal("ask", ExternalControlKeys.ChoiceKey(ExternalControlChoice.Ask))
        Assert.Equal("always", ExternalControlKeys.ChoiceKey(ExternalControlChoice.Always))
        Assert.Equal("state-off", ExternalControlKeys.StateKey(ExternalControlState.Off))
        Assert.Equal("state-no-server", ExternalControlKeys.StateKey(ExternalControlState.NoServer))
        Assert.Equal("state-sign-in", ExternalControlKeys.StateKey(ExternalControlState.SignIn))
        Assert.Equal("state-offline", ExternalControlKeys.StateKey(ExternalControlState.Offline))
        Assert.Equal("state-ready", ExternalControlKeys.StateKey(ExternalControlState.Ready))
        Assert.Null(ExternalControlKeys.ActionKey(ExternalControlActionKind.None))
        Assert.Equal("open-exchange", ExternalControlKeys.ActionKey(ExternalControlActionKind.OpenExchange))
        Assert.Equal("sign-in", ExternalControlKeys.ActionKey(ExternalControlActionKind.SignIn))
        ' every key a helper names is a target key
        For Each risk As RemoteControlRisk In RemoteControlRisks.All
            Assert.Contains(ExternalControlKeys.ClassKey(risk), ExternalControlKeys.TargetKeys)
        Next
    End Sub

End Class
#End If
