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

    ''' <summary>The context of WINDOW.md 0.20 panel captions, field names, and target command titles (prevents key collisions across both programs).</summary>
    Public Const PanelContext As String = "ExternalControlPanel"

    ''' <summary>The context of WINDOW.md 0.29 / PERSONAL-ACCESS-WORDS.md personal access mode words (shared across Viewer and Companion).</summary>
    Public Const PersonalContext As String = "ExternalControlPersonal"

    ''' <summary>FMSWIN-1321, FMSWIN-1379: a program that runs with administrator rights saves a grant and still refuses every
    ''' host verb and <c>device exec</c> from another device (REMOTE-CONTROL rule 27). The <c>setup</c> answers and the External
    ''' control windows of both programs say it in these words.</summary>
    Public Shared Function ElevationWarning() As String
        Return Localization.T("Программа работает с правами администратора, поэтому команды с другого устройства отклоняются (кроме списка команд, версии и управления устройством без терминала). Перезапустите её без этих прав. Если контроль учётных записей Windows (UAC) выключен, сначала включите его и перезагрузите компьютер.")
    End Function

    ''' <summary>FMSWIN-1596: capitalized offline label matching <see cref="ExternalControlKeys.Online"/>.</summary>
    Public Shared Function OfflineText() As String
        Return Localization.TC(Context, "Не в сети")
    End Function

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
            Case ExternalControlKeys.StateNoChannel : Return Localization.T("Не подключён ни сервер обмена, ни Google Drive для команд.")
            Case ExternalControlKeys.OpenExchange : Return Localization.T("Открыть настройки обмена")
            Case ExternalControlKeys.StateSignIn : Return Localization.T("Войдите в этот аккаунт ещё раз, чтобы принимать команды.")
            Case ExternalControlKeys.SignIn : Return Localization.T("Войти снова")
            Case ExternalControlKeys.StateOffline : Return Localization.T("Включено. Сервер обмена сейчас недоступен.")
            Case ExternalControlKeys.StateOfflineChannel : Return Localization.T("Включено. Подключённый сервер обмена или Google Drive сейчас недоступны.")
            Case ExternalControlKeys.StateReady : Return Localization.T("Включено. Разрешённые устройства могут отправлять команды.")
            Case ExternalControlKeys.T2 : Return Localization.T("Ждёт вашего ответа")
            Case ExternalControlKeys.T3 : Return Localization.T("Кто может управлять этим устройством")
            Case ExternalControlKeys.T3Off : Return Localization.T("Включите приём команд, чтобы выбрать устройства.")
            Case ExternalControlKeys.T3Empty : Return Localization.T("Пока ни одно другое устройство вашего аккаунта не может отправлять команды. Войдите на нём в тот же аккаунт.")
            Case ExternalControlKeys.T3EmptyChannel : Return Localization.T("Пока ни одно другое устройство не может отправлять команды. Войдите на нём в тот же аккаунт обмена или аккаунт Google.")
            Case ExternalControlKeys.Online : Return Localization.TC("ExternalControl", "В сети")
            Case ExternalControlKeys.OfflineSince : Return Localization.T("Не в сети с {0}")
            Case ExternalControlKeys.LastSeen : Return Localization.T("Последний раз в сети: {0}")
            Case ExternalControlKeys.AllowDevice : Return Localization.T("Разрешить это устройство")
            Case ExternalControlKeys.T3For : Return Localization.T("Настроить для")
            Case ExternalControlKeys.AllDevices : Return Localization.T("Все устройства ({0})")
            Case ExternalControlKeys.NewDevices : Return Localization.T("Новые устройства (по умолчанию)")
            Case ExternalControlKeys.SumNone : Return Localization.TC(ExternalControlWords.Context, "нет доступа")
            Case ExternalControlKeys.SumSafe : Return Localization.T("только безопасные")
            Case ExternalControlKeys.SumAll : Return Localization.T("разрешено всё")
            Case ExternalControlKeys.SumCustom : Return Localization.T("настроено вручную")
            Case ExternalControlKeys.ColCommand : Return Localization.TC(ExternalControlWords.Context, "Команда")
            Case ExternalControlKeys.ColNone : Return Localization.T("Нельзя")
            Case ExternalControlKeys.ColAsk : Return Localization.T("Спросить")
            Case ExternalControlKeys.ColAlways : Return Localization.TC(ExternalControlWords.Context, "Всегда")
            Case ExternalControlKeys.Mixed : Return Localization.T("по-разному")
            Case ExternalControlKeys.RowBasics : Return Localization.T("Видеть, что программа включена и что она умеет")
            Case ExternalControlKeys.BulkNone : Return Localization.T("Запретить всё")
            Case ExternalControlKeys.BulkSafe : Return Localization.T("Только безопасные")
            Case ExternalControlKeys.BulkAsk : Return Localization.T("Спрашивать обо всём")
            Case ExternalControlKeys.BulkAlways : Return Localization.T("Разрешить всё")
            Case ExternalControlKeys.BulkCopy : Return Localization.T("Так же для всех устройств")
            Case ExternalControlKeys.BulkAllToAll : Return Localization.T("Разрешить всё всем устройствам")
            Case ExternalControlKeys.BulkDone : Return Localization.T("Изменено: {0}")
            Case ExternalControlKeys.Undo : Return Localization.T("Вернуть как было")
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
            Case ExternalControlKeys.BulkAlwaysBody : Return Localization.T("{0}: такие команды будут выполняться на этом устройстве без вопроса к вам: {1}.")
            Case ExternalControlKeys.BulkAllToAllBody : Return Localization.T("Все устройства из списка и новые устройства этого аккаунта будут выполнять на этом устройстве без вопроса к вам: {0}.")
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
            Case ExternalControlKeys.C1NoAccount : Return Localization.T("Сначала войдите на сервер обмена: настройки, страница «Сервер обмена».")
            Case ExternalControlKeys.C1NoAccountChannel : Return Localization.T("Сначала войдите на сервер обмена или в Google Drive: настройки обмена.")
            Case ExternalControlKeys.C2 : Return Localization.T("Команды")
            Case ExternalControlKeys.Send : Return Localization.T("Отправить")
            Case ExternalControlKeys.Waiting : Return Localization.T("Ждём ответа..")
            Case ExternalControlKeys.WaitingGd : Return Localization.T("Ждём ответа через GD, до {0} мин..")
            Case ExternalControlKeys.SendTitle : Return Localization.T("Отправить эту команду?")
            Case ExternalControlKeys.SendTitleNamed : Return Localization.T("{0}: {1}?")
            Case ExternalControlKeys.SendClassLeavesMachine : Return Localization.T("Команды, которые отправляют ваши данные с устройства")
            Case ExternalControlKeys.SendClassDevicePower : Return Localization.T("Команды, которые управляют питанием и экраном устройства")
            Case ExternalControlKeys.SendClassRunsCode : Return Localization.T("Команды, которые выполняют ваш текст терминала на устройстве")
            Case ExternalControlKeys.SendRestartAfterSignIn : Return Localization.T("После перезагрузки устройство будет недоступно, пока на нём кто-нибудь не войдёт в систему.")
            Case ExternalControlKeys.C3 : Return Localization.T("Отправленные команды")
            Case ExternalControlKeys.C3Empty : Return Localization.T("Команды ещё не отправлялись.")
            Case ExternalControlKeys.ViewControl : Return Localization.TC(PanelContext, "Управлять другими")
            Case ExternalControlKeys.ViewThis : Return Localization.TC(PanelContext, "Кто управляет этим")
            Case ExternalControlKeys.GSound : Return Localization.TC(PanelContext, "Звук")
            Case ExternalControlKeys.GScreen : Return Localization.TC(PanelContext, "Экран")
            Case ExternalControlKeys.GPower : Return Localization.TC(PanelContext, "Питание")
            Case ExternalControlKeys.GFind : Return Localization.TC(PanelContext, "Найти и сообщить")
            Case ExternalControlKeys.GBroadcasts : Return Localization.TC(PanelContext, "Трансляции")
            Case ExternalControlKeys.GShares : Return Localization.TC(PanelContext, "Общие папки")
            Case ExternalControlKeys.GSchedule : Return Localization.TC(PanelContext, "Расписание")
            Case ExternalControlKeys.GTerminal : Return Localization.TC(PanelContext, "Терминал")
            Case ExternalControlKeys.More : Return Localization.TC(PanelContext, "Ещё")
            Case ExternalControlKeys.NotAllowedThere : Return Localization.TC(PanelContext, "Не разрешено на том устройстве: {0}")
            Case ExternalControlKeys.ConnectedTo : Return Localization.TC(PanelContext, "подключено к {0}")
            Case ExternalControlKeys.MyDevices : Return Localization.TC(PersonalContext, "Мои устройства")
            Case ExternalControlKeys.MyDevicesAdd : Return Localization.TC(PersonalContext, "Добавить устройство")
            Case ExternalControlKeys.MyDevicesOpenFiles : Return Localization.TC(PersonalContext, "Открыть файлы")
            Case ExternalControlKeys.MyDevicesControl : Return Localization.TC(PersonalContext, "Управлять")
            Case ExternalControlKeys.MyDevicesRemove : Return Localization.TC(PersonalContext, "Удалить")
            Case ExternalControlKeys.MyDevicesEmpty : Return Localization.TC(PersonalContext, "Связанных устройств пока нет. Добавьте устройство, чтобы открывать его файлы и управлять им.")
            Case ExternalControlKeys.MyDevicesUpgradeOffer : Return Localization.TC(PersonalContext, "Сделать так, чтобы ваши устройства работали вместе без вопросов")
            Case ExternalControlKeys.MyDevicesUpdateDevice : Return Localization.TC(PersonalContext, "Обновите программу на этом устройстве, чтобы связать его")
            Case ExternalControlKeys.MyDevicesServerUpdate : Return Localization.TC(PersonalContext, "Серверу нужно обновление для личного режима. Программа продолжает работать как раньше.")
            Case ExternalControlKeys.MyDevicesLog : Return Localization.TC(PersonalContext, "Последние запросы")
            Case ExternalControlKeys.MyDevicesUnlinked : Return Localization.TC(PersonalContext, "Не связаны")
            Case ExternalControlKeys.MyDevicesRelinkNote : Return Localization.TC(PersonalContext, "Это устройство выпало из списка ваших связанных устройств и больше не может их открывать. Свяжите его снова.")
            Case ExternalControlKeys.MyDevicesRelink : Return Localization.TC(PersonalContext, "Связать снова")
            Case ExternalControlKeys.MyDevicesAccountMismatchNote : Return Localization.TC(PersonalContext, "Менеджер общего доступа на этом компьютере использует другую учётную запись, поэтому ваши другие устройства не смогут открыть здесь файлы.")
            Case ExternalControlKeys.MyDevicesUseHereToo : Return Localization.TC(PersonalContext, "Использовать мои устройства и здесь")
            Case ExternalControlKeys.MyDevicesRemoveTitle : Return Localization.TC(PersonalContext, "Удалить {0} из ваших устройств?")
            Case ExternalControlKeys.MyDevicesRemoveBody : Return Localization.TC(PersonalContext, "Оно больше не сможет открывать ваши файлы. Чтобы вернуть его, нужно будет связать его снова.")
            Case ExternalControlKeys.MyDevicesRemovedDone : Return Localization.TC(PersonalContext, "Устройство {0} удалено из ваших устройств.")
            Case ExternalControlKeys.MyDevicesDuplicates : Return Localization.TC(PersonalContext, "Повторяющиеся старые записи")
            Case ExternalControlKeys.MyDevicesCleanOld : Return Localization.TC(PersonalContext, "Очистить старые записи")
            Case ExternalControlKeys.MyDevicesCleanOldTitle : Return Localization.TC(PersonalContext, "Удалить старые записи ({0})?")
            Case ExternalControlKeys.MyDevicesCleanOldBody : Return Localization.TC(PersonalContext, "Эти записи давно не выходили в сеть и не связаны с вашими устройствами. Они будут удалены из учётной записи.")
            Case ExternalControlKeys.MyDevicesCleanOldDone : Return Localization.TC(PersonalContext, "Удалено старых записей: {0}.")
            Case ExternalControlKeys.AccessMode : Return Localization.TC(PersonalContext, "Режим доступа")
            Case ExternalControlKeys.AccessModePersonal : Return Localization.TC(PersonalContext, "Личный")
            Case ExternalControlKeys.AccessModeStrict : Return Localization.TC(PersonalContext, "Строгий")
            Case ExternalControlKeys.AccessModeNote : Return Localization.TC(PersonalContext, "В личном режиме связанные устройства открывают файлы и выполняют команды без вопросов. В строгом режиме каждое разрешение проверяется и запрашивается отдельно.")
            Case ExternalControlKeys.LinkScreen : Return Localization.TC(PersonalContext, "Связать устройство")
            Case ExternalControlKeys.LinkAddMine : Return Localization.TC(PersonalContext, "Это устройство уже моё: добавить другое")
            Case ExternalControlKeys.LinkJoinMine : Return Localization.TC(PersonalContext, "Присоединить это устройство к моим")
            Case ExternalControlKeys.LinkStepAddOpen : Return Localization.TC(PersonalContext, "На другом устройстве откройте «Мои устройства», нажмите «Добавить устройство» и выберите присоединение.")
            Case ExternalControlKeys.LinkStepAddQr : Return Localization.TC(PersonalContext, "На другом устройстве отсканируйте код, показанный здесь.")
            Case ExternalControlKeys.LinkStepAddFile : Return Localization.TC(PersonalContext, "Сохраните файл связки и откройте его на другом устройстве.")
            Case ExternalControlKeys.LinkStepJoinOpen : Return Localization.TC(PersonalContext, "На уже связанном устройстве откройте «Мои устройства» и нажмите «Добавить устройство» - сразу откроется QR-код и кнопка сохранения файла связки.")
            Case ExternalControlKeys.LinkStepJoinQr : Return Localization.TC(PersonalContext, "Этим устройством отсканируйте код, показанный на другом.")
            Case ExternalControlKeys.LinkStepJoinFile : Return Localization.TC(PersonalContext, "Здесь откройте файл связки, сохранённый на другом устройстве.")
            Case ExternalControlKeys.LinkStepNext : Return Localization.TC(PersonalContext, "Далее")
            Case ExternalControlKeys.LinkStepBack : Return Localization.TC(PersonalContext, "Назад")
            Case ExternalControlKeys.LinkQrShow : Return Localization.TC(PersonalContext, "Показать QR-код")
            Case ExternalControlKeys.LinkQrScan : Return Localization.TC(PersonalContext, "Сканировать QR-код")
            Case ExternalControlKeys.LinkCodeField : Return Localization.TC(PersonalContext, "Код или файл связки")
            Case ExternalControlKeys.LinkWayFirst : Return Localization.T("Либо так. {0}")
            Case ExternalControlKeys.LinkWaySecond : Return Localization.T("Или так. {0}")
            Case ExternalControlKeys.LinkFileCarry : Return Localization.T("Перенесите файл на другое устройство флешкой, через мессенджер или почтой. На компьютере откройте его там двойным щелчком.")
            Case ExternalControlKeys.LinkDone : Return Localization.T("Готово: устройство добавлено")
            Case ExternalControlKeys.LinkDoneName : Return Localization.T("Этот компьютер теперь среди ваших устройств. Его имя: {0}")
            Case ExternalControlKeys.LinkDoneOthers : Return Localization.T("Ваши другие устройства")
            Case ExternalControlKeys.LinkOptInNote : Return Localization.TC(PersonalContext, "Ваши связанные устройства смогут открывать файлы на этом устройстве и управлять им.")
            Case ExternalControlKeys.LinkQr : Return Localization.TC(PersonalContext, "Отсканируйте этот QR-код на новом устройстве.")
            Case ExternalControlKeys.LinkFileSave : Return Localization.TC(PersonalContext, "Сохранить файл связки")
            Case ExternalControlKeys.LinkFileOpen : Return Localization.TC(PersonalContext, "Открыть файл связки")
            Case ExternalControlKeys.LinkSasPrompt : Return Localization.TC(PersonalContext, "Добавить {0} в ваши устройства?")
            Case ExternalControlKeys.LinkSasCode : Return Localization.TC(PersonalContext, "Проверьте, что на обоих устройствах один и тот же 6-значный код: {0}")
            Case ExternalControlKeys.LinkConfirm : Return Localization.TC(PersonalContext, "Связать это устройство")
            Case ExternalControlKeys.NoticeDeviceAdded : Return Localization.TC(PersonalContext, "Устройство {0} добавлено в ваши устройства.")
            Case ExternalControlKeys.NoticeDevicesAdded : Return Localization.TC(PersonalContext, "Добавлено в ваши устройства: {0}.")
            Case ExternalControlKeys.NoticeDeviceAddedRemove : Return Localization.TC(PersonalContext, "Удалить")
            Case ExternalControlKeys.NoticeDevicesAddedShow : Return Localization.TC(PersonalContext, "Показать")
            Case ExternalControlKeys.NoticeSamePcJoined : Return Localization.TC(PersonalContext, "Программа {0} на этом устройстве присоединилась к вашим устройствам.")
            Case ExternalControlKeys.NoticeSamePcUndo : Return Localization.TC(PersonalContext, "Отменить")
            Case ExternalControlKeys.OfferedScreen : Return Localization.TC(PersonalContext, "Что открыто моим устройствам")
            Case ExternalControlKeys.OfferedList : Return Localization.TC(PersonalContext, "Открытые диски и папки")
            Case ExternalControlKeys.OfferedAddDrive : Return Localization.TC(PersonalContext, "Добавить диск")
            Case ExternalControlKeys.OfferedAddFolder : Return Localization.TC(PersonalContext, "Добавить папку")
            Case ExternalControlKeys.OfferedRename : Return Localization.TC(PersonalContext, "Переименовать")
            Case ExternalControlKeys.OfferedReadOnly : Return Localization.TC(PersonalContext, "Только чтение")
            Case ExternalControlKeys.OfferedRemove : Return Localization.TC(PersonalContext, "Удалить")
            Case ExternalControlKeys.OfferedAddAllDrives : Return Localization.TC(PersonalContext, "Добавить все диски")
            Case ExternalControlKeys.OfferedShowAllDrives : Return Localization.TC(PersonalContext, "Снова показывать все диски")
            Case ExternalControlKeys.OfferedShowAllStorages : Return Localization.TC(PersonalContext, "Снова показывать все хранилища")
            Case ExternalControlKeys.OfferedNewDriveOffer : Return Localization.TC(PersonalContext, "Подключён новый диск: {0}. Добавить его?")
            Case ExternalControlKeys.OfferedCloudMark : Return Localization.TC(PersonalContext, "Облачный диск")
            Case ExternalControlKeys.OfferedCloudNote : Return Localization.TC(PersonalContext, "Это облачный диск. Другие ваши устройства откроют его только после вашего разрешения.")
            Case ExternalControlKeys.OfferedCloudAllow : Return Localization.TC(PersonalContext, "Открыть моим устройствам")
            Case ExternalControlKeys.OfferedEmpty : Return Localization.TC(PersonalContext, "Вашим связанным устройствам ничего не открыто.")
            Case Else : Return If(key, String.Empty)
        End Select
    End Function

    ''' <summary>The keys whose text carries a value, with what each placeholder stands for in the order of the catalog's row:
    ''' <c>offline-since</c> {0} the time; <c>always-body</c> {0} the device name; <c>prompt-title</c> {0} the device name, {1} the program;
    ''' <c>prompt-kind</c> {0} the class name; <c>prompt-countdown</c> {0} the seconds; <c>power-title</c> {0} the device name, {1} the
    ''' action; <c>power-countdown</c> {0} the seconds; <c>waiting-gd</c> {0} the minutes; <c>link-way-first</c> and <c>link-way-second</c> {0}
    ''' the sentence of the step; <c>link-done-name</c> {0} the device name.</summary>
    Public Shared Function TakesValues(key As String) As Boolean
        Select Case key
            Case ExternalControlKeys.OfflineSince, ExternalControlKeys.LastSeen, ExternalControlKeys.AllDevices, ExternalControlKeys.BulkDone,
                 ExternalControlKeys.AlwaysBody, ExternalControlKeys.BulkAlwaysBody, ExternalControlKeys.BulkAllToAllBody, ExternalControlKeys.PromptTitle,
                 ExternalControlKeys.PromptKind, ExternalControlKeys.PromptCountdown,
                 ExternalControlKeys.PowerTitle, ExternalControlKeys.PowerCountdown, ExternalControlKeys.WaitingGd,
                 ExternalControlKeys.SendTitleNamed, ExternalControlKeys.NotAllowedThere, ExternalControlKeys.ConnectedTo,
                 ExternalControlKeys.LinkSasPrompt, ExternalControlKeys.LinkSasCode,
                 ExternalControlKeys.LinkWayFirst, ExternalControlKeys.LinkWaySecond, ExternalControlKeys.LinkDoneName,
                 ExternalControlKeys.NoticeDeviceAdded, ExternalControlKeys.NoticeDevicesAdded,
                 ExternalControlKeys.NoticeSamePcJoined, ExternalControlKeys.OfferedNewDriveOffer,
                 ExternalControlKeys.MyDevicesRemoveTitle, ExternalControlKeys.MyDevicesRemovedDone,
                 ExternalControlKeys.MyDevicesCleanOldTitle, ExternalControlKeys.MyDevicesCleanOldDone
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
            Case ExternalControlKeys.LastSeen : Return Localization.TF("Последний раз в сети: {0}", args)
            Case ExternalControlKeys.AllDevices : Return Localization.TF("Все устройства ({0})", args)
            Case ExternalControlKeys.BulkDone : Return Localization.TF("Изменено: {0}", args)
            Case ExternalControlKeys.AlwaysBody : Return Localization.TF("{0} будет выполнять такие команды на этом устройстве, не спрашивая вас.", args)
            Case ExternalControlKeys.BulkAlwaysBody : Return Localization.TF("{0}: такие команды будут выполняться на этом устройстве без вопроса к вам: {1}.", Arg(args, 0), Arg(args, 1))
            Case ExternalControlKeys.BulkAllToAllBody : Return Localization.TF("Все устройства из списка и новые устройства этого аккаунта будут выполнять на этом устройстве без вопроса к вам: {0}.", Arg(args, 0))
            Case ExternalControlKeys.PromptTitle : Return Localization.TF("{0} просит {1}", Arg(args, 0), Arg(args, 1))
            Case ExternalControlKeys.PromptKind : Return Localization.TF("Вид: {0}", args)
            Case ExternalControlKeys.PromptCountdown : Return Localization.TF("Ответьте в течение {0} с. Без ответа команда не выполняется.", args)
            Case ExternalControlKeys.PowerTitle
                ' The catalog's English cell ("{0} asks to {1}") differs from prompt-title's plain row, so the row lives in the
                ' context and formats through SafeFormat (TC has no format of its own).
                Return Localization.SafeFormat(Localization.TC(ExternalControlWords.Context, "{0} просит {1}"), args)
            Case ExternalControlKeys.PowerCountdown : Return Localization.TF("Выполнится через {0} с. Отмените, чтобы остановить.", args)
            Case ExternalControlKeys.WaitingGd : Return Localization.TF("Ждём ответа через GD, до {0} мин..", args)
            Case ExternalControlKeys.SendTitleNamed : Return Localization.TF("{0}: {1}?", Arg(args, 0), Arg(args, 1))
            Case ExternalControlKeys.NotAllowedThere : Return Localization.SafeFormat(Localization.TC(PanelContext, "Не разрешено на том устройстве: {0}"), args)
            Case ExternalControlKeys.ConnectedTo : Return Localization.SafeFormat(Localization.TC(PanelContext, "подключено к {0}"), args)
            Case ExternalControlKeys.LinkSasPrompt : Return Localization.SafeFormat(Localization.TC(PersonalContext, "Добавить {0} в ваши устройства?"), args)
            Case ExternalControlKeys.LinkSasCode : Return Localization.SafeFormat(Localization.TC(PersonalContext, "Проверьте, что на обоих устройствах один и тот же 6-значный код: {0}"), args)
            Case ExternalControlKeys.LinkWayFirst : Return Localization.TF("Либо так. {0}", args)
            Case ExternalControlKeys.LinkWaySecond : Return Localization.TF("Или так. {0}", args)
            Case ExternalControlKeys.LinkDoneName : Return Localization.TF("Этот компьютер теперь среди ваших устройств. Его имя: {0}", args)
            Case ExternalControlKeys.NoticeDeviceAdded : Return Localization.SafeFormat(Localization.TC(PersonalContext, "Устройство {0} добавлено в ваши устройства."), args)
            Case ExternalControlKeys.NoticeDevicesAdded : Return Localization.SafeFormat(Localization.TC(PersonalContext, "Добавлено в ваши устройства: {0}."), args)
            Case ExternalControlKeys.NoticeSamePcJoined : Return Localization.SafeFormat(Localization.TC(PersonalContext, "Программа {0} на этом устройстве присоединилась к вашим устройствам."), args)
            Case ExternalControlKeys.OfferedNewDriveOffer : Return Localization.SafeFormat(Localization.TC(PersonalContext, "Подключён новый диск: {0}. Добавить его?"), args)
            Case ExternalControlKeys.MyDevicesRemoveTitle : Return Localization.SafeFormat(Localization.TC(PersonalContext, "Удалить {0} из ваших устройств?"), args)
            Case ExternalControlKeys.MyDevicesRemovedDone : Return Localization.SafeFormat(Localization.TC(PersonalContext, "Устройство {0} удалено из ваших устройств."), args)
            Case ExternalControlKeys.MyDevicesCleanOldTitle : Return Localization.SafeFormat(Localization.TC(PersonalContext, "Удалить старые записи ({0})?"), args)
            Case ExternalControlKeys.MyDevicesCleanOldDone : Return Localization.SafeFormat(Localization.TC(PersonalContext, "Удалено старых записей: {0}."), args)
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

    ''' <summary>Display word for a target access mode (Personal / Strict; never "paranoid").</summary>
    Public Shared Function AccessModeLabel(mode As RemoteControlAccessMode) As String
        Return Text(ExternalControlKeys.AccessModeKey(mode))
    End Function

    ''' <summary>Controller-side risk class wording without "this device" (WINDOW.md 0.17 section 4 C2).</summary>
    Public Shared Function SendClassName(risk As RemoteControlRisk) As String
        Return Text(ExternalControlKeys.SendClassKey(risk))
    End Function

    ''' <summary>Extracts the known <c>returns</c> token (<c>by-itself</c> or <c>after-sign-in</c>) from a remote answer's
    ''' JSON <c>data</c> object, or empty when absent or unrecognized.</summary>
    Public Shared Function RestartReturnToken(dataJson As String) As String
        If String.IsNullOrWhiteSpace(dataJson) Then Return String.Empty
        Try
            Using doc As System.Text.Json.JsonDocument = System.Text.Json.JsonDocument.Parse(dataJson)
                If doc.RootElement.ValueKind <> System.Text.Json.JsonValueKind.Object Then Return String.Empty
                Dim returnsElement As System.Text.Json.JsonElement = Nothing
                If doc.RootElement.TryGetProperty("returns", returnsElement) AndAlso
                   returnsElement.ValueKind = System.Text.Json.JsonValueKind.String Then
                    Dim token As String = returnsElement.GetString()
                    If String.Equals(token, "by-itself", StringComparison.Ordinal) OrElse
                       String.Equals(token, "after-sign-in", StringComparison.Ordinal) Then
                        Return token
                    End If
                End If
            End Using
        Catch ex As System.Text.Json.JsonException
        End Try
        Return String.Empty
    End Function

    ''' <summary>Localized C2 answer line for an accepted <c>device restart</c> carrying <c>data.returns</c>; Nothing otherwise.</summary>
    Public Shared Function AcceptedRestartText(returnsToken As String) As String
        If String.Equals(returnsToken, "by-itself", StringComparison.Ordinal) Then
            Return Localization.T("Принято. Устройство вернётся в сеть само после перезагрузки.")
        End If
        If String.Equals(returnsToken, "after-sign-in", StringComparison.Ordinal) Then
            Return Localization.T("Принято. После перезагрузки устройство будет недоступно, пока на нём кто-нибудь не войдёт в систему.")
        End If
        Return Nothing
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
            Case ExternalControlKeys.OutcomeNoReply : Return Localization.TC(PanelContext, "нет ответа")
            Case ExternalControlKeys.OutcomeAskWithdrawn : Return Localization.TC(PanelContext, "вопрос снят")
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

    ''' <summary>WINDOW.md 0.20 section 6 standardized C2 verb caption in the active UI language, or Nothing for non-standardized verbs.</summary>
    Public Shared Function StandardVerbCaption(verbName As String) As String
        Select Case verbName
            Case "device media-control" : Return Localization.TC(PanelContext, "Назад, Пауза, Дальше, Стоп")
            Case "device volume-set" : Return Localization.TC(PanelContext, "Громкость, Без звука")
            Case "device brightness-set" : Return Localization.TC(PanelContext, "Яркость")
            Case "device screen-off" : Return Localization.TC(PanelContext, "Выключить экран")
            Case "device keep-awake" : Return Localization.TC(PanelContext, "Не давать уснуть")
            Case "device flashlight" : Return Localization.TC(PanelContext, "Фонарик")
            Case "device power-cancel" : Return Localization.TC(PanelContext, "Отменить")
            Case "device lock" : Return Localization.TC(PanelContext, "Заблокировать")
            Case "device sleep" : Return Localization.TC(PanelContext, "Сон")
            Case "device hibernate" : Return Localization.TC(PanelContext, "Гибернация")
            Case "device restart" : Return Localization.TC(PanelContext, "Перезагрузить")
            Case "device shutdown" : Return Localization.TC(PanelContext, "Выключить")
            Case "device ring" : Return Localization.TC(PanelContext, "Подать звонок")
            Case "device notify" : Return Localization.TC(PanelContext, "Показать сообщение")
            Case "device screenshot" : Return Localization.TC(PanelContext, "Снимок экрана")
            Case "device dnd-set" : Return Localization.TC(PanelContext, "Не беспокоить")
            Case "device ask" : Return Localization.TC(PanelContext, "Задать вопрос")
            Case "device ask-cancel" : Return Localization.TC(PanelContext, "Снять вопрос")
            Case "show" : Return Localization.TC(PanelContext, "Показать окно")
            Case "quit" : Return Localization.TC(PanelContext, "Закрыть программу")
            Case "broadcast list", "share list", "schedule list" : Return Localization.TC(PanelContext, "Показать")
            Case "broadcast stop" : Return Localization.TC(PanelContext, "Остановить")
            Case "share add" : Return Localization.TC(PanelContext, "Открыть доступ")
            Case "share remove" : Return Localization.TC(PanelContext, "Закрыть доступ")
            Case "schedule history" : Return Localization.TC(PanelContext, "История")
            Case "schedule add" : Return Localization.TC(PanelContext, "Добавить")
            Case "schedule run" : Return Localization.TC(PanelContext, "Запустить")
            Case "schedule remove" : Return Localization.TC(PanelContext, "Удалить")
            Case "resource list" : Return Localization.TC(PanelContext, "Подключённые источники")
            Case "device exec" : Return Localization.TC(PanelContext, "Выполнить команду")
            Case Else : Return Nothing
        End Select
    End Function

    ''' <summary>Standardized single-button captions for <c>device media-control</c> in C2.</summary>
    Public Shared Function MediaActionCaption(action As String) As String
        Select Case action
            Case "previous" : Return Localization.TC(PanelContext, "Назад")
            Case "play-pause" : Return Localization.TC(PanelContext, "Пауза")
            Case "next" : Return Localization.TC(PanelContext, "Дальше")
            Case "stop" : Return Localization.TC(PanelContext, "Стоп")
            Case Else : Return If(action, String.Empty)
        End Select
    End Function

    ''' <summary>Standardized Volume slider caption for <c>device volume-set</c>.</summary>
    Public Shared Function VolumeCaption() As String
        Return Localization.TC(PanelContext, "Громкость")
    End Function

    ''' <summary>Standardized Mute button caption for <c>device volume-set</c>.</summary>
    Public Shared Function MuteCaption() As String
        Return Localization.TC(PanelContext, "Без звука")
    End Function

    ''' <summary>WINDOW.md 0.20 section 6 standardized argument field caption, or Nothing for non-standardized fields.</summary>
    Public Shared Function StandardFieldCaption(argName As String) As String
        Select Case argName
            Case "title" : Return Localization.TC(PanelContext, "Заголовок")
            Case "text" : Return Localization.TC(PanelContext, "Текст")
            Case "minutes" : Return Localization.TC(PanelContext, "Минут")
            Case "seconds" : Return Localization.TC(PanelContext, "Секунд")
            Case "delay-seconds" : Return Localization.TC(PanelContext, "Через, секунд")
            Case "folder" : Return Localization.TC(PanelContext, "Папка на том устройстве")
            Case "for" : Return Localization.TC(PanelContext, "Для кого")
            Case "command" : Return Localization.TC(PanelContext, "Команда")
            Case "question" : Return Localization.TC(PanelContext, "Вопрос")
            Case "options" : Return Localization.TC(PanelContext, "Варианты ответа")
            Case "timeout-seconds" : Return Localization.TC(PanelContext, "Ждать, секунд")
            Case Else : Return Nothing
        End Select
    End Function

    ''' <summary>REMOTE-CONTROL 0.20 rule 7: target-side <c>remote.title</c> (at most 40 characters, verb-first, no option names)
    ''' in the requested language for <c>commands [--lang &lt;tag&gt;]</c>.</summary>
    Public Shared Function TargetVerbTitle(verbName As String, langTag As String) As String
        Dim ru As String
        Select Case verbName
            Case "commands" : ru = "Показать список команд"
            Case "version" : ru = "Показать версию"
            Case "status" : ru = "Проверить состояние"
            Case "exchange status" : ru = "Проверить состояние обмена"
            Case "device status" : ru = "Проверить состояние устройства"
            Case "device volume-get" : ru = "Проверить громкость"
            Case "open" : ru = "Открыть файл или папку"
            Case "file current" : ru = "Показать текущий файл"
            Case "file next" : ru = "Показать следующий файл"
            Case "file previous" : ru = "Показать предыдущий файл"
            Case "file first" : ru = "Показать первый файл"
            Case "file last" : ru = "Показать последний файл"
            Case "file goto" : ru = "Перейти к файлу"
            Case "slideshow start" : ru = "Запустить слайд-шоу"
            Case "slideshow stop" : ru = "Остановить слайд-шоу"
            Case "broadcast open" : ru = "Открыть трансляции"
            Case "schedule open" : ru = "Открыть расписание"
            Case "show" : ru = "Показать окно"
            Case "quit" : ru = "Закрыть программу"
            Case "resource list" : ru = "Подключённые источники"
            Case "share list", "broadcast list", "schedule list" : ru = "Показать"
            Case "share add" : ru = "Открыть доступ"
            Case "share remove" : ru = "Закрыть доступ"
            Case "broadcast stop" : ru = "Остановить"
            Case "schedule history" : ru = "История"
            Case "schedule add" : ru = "Добавить"
            Case "schedule run" : ru = "Запустить"
            Case "schedule remove" : ru = "Удалить"
            Case "device volume-set" : ru = "Громкость, Без звука"
            Case "device media-control" : ru = "Назад, Пауза, Дальше, Стоп"
            Case "device lock" : ru = "Заблокировать"
            Case "device screen-off" : ru = "Выключить экран"
            Case "device keep-awake" : ru = "Не давать уснуть"
            Case "device brightness-set" : ru = "Яркость"
            Case "device notify" : ru = "Показать сообщение"
            Case "device ring" : ru = "Подать звонок"
            Case "device screenshot" : ru = "Снимок экрана"
            Case "device sleep" : ru = "Сон"
            Case "device hibernate" : ru = "Гибернация"
            Case "device power-cancel" : ru = "Отменить"
            Case "device restart" : ru = "Перезагрузить"
            Case "device shutdown" : ru = "Выключить"
            Case "device exec" : ru = "Выполнить команду"
            Case "file send" : ru = "Отправить файл"
            Case "share peer-copy-start" : ru = "Копировать между устройствами"
            Case "share peer-copy-status" : ru = "Проверить копирование"
            Case "share peer-copy-cancel" : ru = "Отменить копирование"
            Case Else : Return Nothing
        End Select
        Return Localization.TCFor(langTag, PanelContext, ru)
    End Function

    ''' <summary>REMOTE-CONTROL 0.20 rule 7: localized argument <c>title</c> (plain words, never <c>--name</c>) for <c>commands [--lang &lt;tag&gt;]</c>.</summary>
    Public Shared Function TargetArgTitle(verbName As String, argName As String, langTag As String) As String
        Dim ru As String
        Select Case argName
            Case "title" : ru = "Заголовок"
            Case "text" : ru = "Текст"
            Case "minutes" : ru = "Минут"
            Case "seconds" : ru = "Секунд"
            Case "delay-seconds" : ru = "Через, секунд"
            Case "folder" : ru = "Папка на том устройстве"
            Case "for" : ru = "Для кого"
            Case "device" : ru = "Для кого"
            Case "file" : ru = "Файл"
            Case "command" : ru = "Команда"
            Case "target"
                ru = If(String.Equals(verbName, "open", StringComparison.Ordinal), "Файл или папка", "Элемент")
            Case "no-back" : ru = "Не возвращаться"
            Case "number" : ru = "Номер файла"
            Case "random" : ru = "Случайно"
            Case "interval-ms" : ru = "Интервал (мс)"
            Case "page" : ru = "Страница"
            Case "id" : ru = "Идентификатор"
            Case "action" : ru = "Действие"
            Case "source" : ru = "Источник"
            Case "destination" : ru = "Назначение"
            Case "daily" : ru = "Каждый день в"
            Case "keep" : ru = "Хранить копий"
            Case "keep-days" : ru = "Хранить дней"
            Case "keep-monthly" : ru = "Хранить ежемесячно"
            Case "skip-links" : ru = "Пропускать ссылки"
            Case "exclude-dir" : ru = "Исключить папки"
            Case "exclude-file" : ru = "Исключить файлы"
            Case "name" : ru = "Название"
            Case "all" : ru = "Все"
            Case "wait" : ru = "Ждать завершения"
            Case "operation" : ru = "Операция"
            Case "last" : ru = "Последние"
            Case "sound" : ru = "Со звуком"
            Case "stop" : ru = "Остановить"
            Case "enabled" : ru = "Включить"
            Case "timeout" : ru = "Тайм-аут (с)"
            Case "level" : ru = "Уровень"
            Case "delta" : ru = "Изменение"
            Case "mute" : ru = "Без звука"
            Case "stream" : ru = "Поток"
            Case "lang" : ru = "Язык"
            Case "stop-sharing" : ru = "Закрыть общие папки"
            Case "job-id" : ru = "Идентификатор задачи"
            Case "direction" : ru = "Направление"
            Case "src-resource" : ru = "Исходная папка"
            Case "src-path" : ru = "Путь в источнике"
            Case "dst-resource" : ru = "Целевая папка"
            Case "dst-path" : ru = "Путь в назначении"
            Case "items" : ru = "Файлы и папки"
            Case "collision" : ru = "При совпадении"
            Case "connect-timeout-seconds" : ru = "Тайм-аут подключения (с)"
            Case "item-offset" : ru = "Смещение элементов"
            Case "item-limit" : ru = "Лимит элементов"
            Case "failure-offset" : ru = "Смещение ошибок"
            Case "failure-limit" : ru = "Лимит ошибок"
            Case Else : Return Nothing
        End Select
        Return Localization.TCFor(langTag, PanelContext, ru)
    End Function

    ''' <summary>Heading for the closed <c>not-allowed-there</c> group in C2.</summary>
    Public Shared Function NotAllowedGroupTitle() As String
        Return Localization.TC(PanelContext, "Не разрешено на том устройстве")
    End Function

    ''' <summary>Heading for unreachable C1 devices below the picker.</summary>
    Public Shared Function UnavailableDevicesCaption() As String
        Return Localization.TC(PanelContext, "Недоступные устройства")
    End Function

    ''' <summary>Formats a concise localized C1 auto-filled state line from <c>status</c>, <c>exchange status</c>, and <c>device status</c> JSON answers.</summary>
    Public Shared Function FormatAutoStateLine(statusReady As Boolean?, exchangeServerHost As String,
                                               batteryPercent As Integer?, charging As Boolean?,
                                               screenOn As Boolean?, locked As Boolean?,
                                               volumePercent As Integer?, muted As Boolean?,
                                               keepAwake As Boolean?) As String
        Dim parts As New System.Collections.Generic.List(Of String)()
        If statusReady.HasValue Then
            parts.Add(If(statusReady.Value, Localization.TC(PanelContext, "Готово"), OutcomeWord(ExternalControlKeys.OutcomeBusy)))
        End If
        If Not String.IsNullOrWhiteSpace(exchangeServerHost) Then
            Dim connectedText As String = TextF(ExternalControlKeys.ConnectedTo, Localization.LtrValue(exchangeServerHost.Trim()))
            If parts.Count = 0 AndAlso connectedText.Length > 0 Then
                connectedText = Char.ToUpper(connectedText(0), System.Globalization.CultureInfo.CurrentCulture) & connectedText.Substring(1)
            End If
            parts.Add(connectedText)
        End If
        If batteryPercent.HasValue AndAlso batteryPercent.Value >= 0 Then
            parts.Add(Localization.SafeFormat(Localization.TC(PanelContext, "Заряд {0} %"), New Object() {batteryPercent.Value}))
        End If
        If charging.HasValue AndAlso charging.Value Then
            parts.Add(Localization.TC(PanelContext, "Заряжается"))
        End If
        If screenOn.HasValue Then
            parts.Add(If(screenOn.Value, Localization.TC(PanelContext, "Экран включён"), Localization.TC(PanelContext, "Экран выключен")))
        End If
        If locked.HasValue AndAlso locked.Value Then
            parts.Add(Localization.TC(PanelContext, "Заблокировано"))
        End If
        If muted.HasValue AndAlso muted.Value Then
            parts.Add(MuteCaption())
        ElseIf volumePercent.HasValue AndAlso volumePercent.Value >= 0 Then
            parts.Add(Localization.SafeFormat(Localization.TC(PanelContext, "Громкость {0} %"), New Object() {volumePercent.Value}))
        End If
        If keepAwake.HasValue AndAlso keepAwake.Value Then
            parts.Add(Localization.TC(PanelContext, "Не спит"))
        End If
        Return String.Join(", ", parts)
    End Function

    ''' <summary>Local notice text when a newly joining device inherits the <c>new-devices</c> default template.</summary>
    Public Shared Function InheritedNoticeText(deviceName As String, summary As ExternalControlDeviceSummary) As String
        Dim shownName As String = If(String.IsNullOrWhiteSpace(deviceName), "?", deviceName.Trim())
        Return Localization.TF("Новое устройство {0} получило доступ по умолчанию: {1}.", shownName, Text(ExternalControlAccessModel.SummaryKey(summary)))
    End Function

    ''' <summary>Maps a DEVICE-EXCHANGE section 6.1 wire <c>product</c> slug (<c>fms-android</c>, <c>fms-windows</c>, etc.)
    ''' to its human-readable program display name (DEVICE-EXCHANGE item CX, SITE-FAMILY-MAP section 2).
    ''' Unknown non-empty values are returned trimmed verbatim per DEVICE-EXCHANGE section 6.1.</summary>
    Public Shared Function ProgramDisplayName(product As String) As String
        If String.IsNullOrWhiteSpace(product) Then Return String.Empty
        Dim trimmed As String = product.Trim()
        Select Case trimmed.ToLowerInvariant()
            Case "fms-android" : Return "Fast Media Sorter & Organizer for Android"
            Case "fms-wear" : Return Localization.SafeFormat(Localization.TC(PanelContext, "{0} для часов"), New Object() {"Fast Media Sorter & Organizer"})
            Case "fms-windows" : Return ProductNames.Full
            Case "fms-web" : Return "FastMediaSorter for Web"
            Case "streamsplayer-android" : Return "StreamsPlayer for Android"
            Case "streamsplayer-wear" : Return Localization.SafeFormat(Localization.TC(PanelContext, "{0} для часов"), New Object() {"StreamsPlayer"})
            Case "streamsplayer-windows" : Return "StreamsPlayer for Windows"
            Case "cyrflip-windows" : Return "CyrFlip for Windows"
            Case "filedo-windows" : Return "FileDO Commander"
            Case Else : Return trimmed
        End Select
    End Function

    ''' <summary>FMSWIN-1493: true for Windows product slugs (<c>fms-windows</c> or <c>*-windows</c>).</summary>
    Public Shared Function IsWindowsProduct(product As String) As Boolean
        If String.IsNullOrWhiteSpace(product) Then Return False
        Dim trimmed As String = product.Trim()
        Return String.Equals(trimmed, ExchangeWire.ProductWindows, StringComparison.OrdinalIgnoreCase) OrElse
               trimmed.EndsWith("-windows", StringComparison.OrdinalIgnoreCase)
    End Function

    Private Shared Function CountForm(count As Integer) As Integer
        Dim absCount As Integer = Math.Abs(count)
        Dim code As String = Localization.CurrentCode
        If String.Equals(code, "ru", StringComparison.Ordinal) OrElse String.Equals(code, "uk", StringComparison.Ordinal) Then
            Dim mod10 As Integer = absCount Mod 10
            Dim mod100 As Integer = absCount Mod 100
            If mod10 = 1 AndAlso mod100 <> 11 Then Return 1
            If mod10 >= 2 AndAlso mod10 <= 4 AndAlso (mod100 < 12 OrElse mod100 > 14) Then Return 2
            Return 3
        End If
        Return If(absCount = 1, 1, 3)
    End Function

    ''' <summary>FMSWIN-1493: one-time notice offering to open all ready drives beside pre-link folders.</summary>
    Public Shared Function PreLinkDrivesOfferPrompt(folderCount As Integer) As String
        Select Case CountForm(folderCount)
            Case 1 : Return Localization.TF("Ваши устройства видят {0} папку этого компьютера. Открыть также все диски?", folderCount)
            Case 2 : Return Localization.TF("Ваши устройства видят {0} папки этого компьютера. Открыть также все диски?", folderCount)
            Case Else : Return Localization.TF("Ваши устройства видят {0} папок этого компьютера. Открыть также все диски?", folderCount)
        End Select
    End Function

    ''' <summary>FMSWIN-1493: primary action caption of the one-time pre-link drives offer.</summary>
    Public Shared Function PreLinkDrivesOfferOpenButton() As String
        Return Localization.T("Открыть все диски")
    End Function

    ''' <summary>FMSWIN-1493: secondary action caption of the one-time pre-link drives offer.</summary>
    Public Shared Function PreLinkDrivesOfferKeepButton() As String
        Return Localization.T("Оставить как есть")
    End Function

    ''' <summary>FMSWIN-1493: remote row hint for a Windows computer sharing only folders with no open drives.</summary>
    Public Shared Function FoldersDrivesNotOpenText(folderCount As Integer) As String
        Select Case CountForm(folderCount)
            Case 1 : Return Localization.TF("{0} папка, диски не открыты", folderCount)
            Case 2 : Return Localization.TF("{0} папки, диски не открыты", folderCount)
            Case Else : Return Localization.TF("{0} папок, диски не открыты", folderCount)
        End Select
    End Function

    ''' <summary>FMSWIN-1493: joins presence text with the folders-only hint when <paramref name="foldersOnlyCount"/> is positive.</summary>
    Public Shared Function PresenceWithFoldersHint(presenceText As String, foldersOnlyCount As Integer) As String
        Dim baseText As String = If(presenceText, String.Empty)
        If foldersOnlyCount <= 0 Then Return baseText
        Dim hint As String = FoldersDrivesNotOpenText(foldersOnlyCount)
        Return If(String.IsNullOrWhiteSpace(baseText), hint, baseText & " · " & hint)
    End Function

    ''' <summary>FMSWIN-1536: presence line for an offline trusted circle member that has not yet adopted the rotated secret.</summary>
    Public Shared Function PendingSecretUpdateOfflineText() As String
        Return Localization.T("Не в сети, обновится при включении")
    End Function

    ''' <summary>FMSWIN-1540: localized drive count for a computer row in "My devices" and Overview.</summary>
    Public Shared Function DrivesCountText(driveCount As Integer) As String
        Select Case CountForm(driveCount)
            Case 1 : Return Localization.SafeFormat(Localization.TC(PersonalContext, "{0} диск"), New Object() {driveCount})
            Case 2 : Return Localization.SafeFormat(Localization.TC(PersonalContext, "{0} диска"), New Object() {driveCount})
            Case Else : Return Localization.SafeFormat(Localization.TC(PersonalContext, "{0} дисков"), New Object() {driveCount})
        End Select
    End Function

    ''' <summary>FMSWIN-1540: localized folder count for a computer row when no whole drives are open.</summary>
    Public Shared Function FoldersCountText(folderCount As Integer) As String
        Select Case CountForm(folderCount)
            Case 1 : Return Localization.SafeFormat(Localization.TC(PersonalContext, "{0} папка"), New Object() {folderCount})
            Case 2 : Return Localization.SafeFormat(Localization.TC(PersonalContext, "{0} папки"), New Object() {folderCount})
            Case Else : Return Localization.SafeFormat(Localization.TC(PersonalContext, "{0} папок"), New Object() {folderCount})
        End Select
    End Function

    ''' <summary>FMSWIN-1540: short hint for a device (such as a phone) that offers no open files.</summary>
    Public Shared Function NoOpenFilesText() As String
        Return Localization.TC(PersonalContext, "файлы не открыты")
    End Function

    ''' <summary>FMSWIN-1540: builds one computer's presence + storage summary line for Overview, Viewer My devices, and Link Done.</summary>
    Public Shared Function ComputerSummaryText(presenceText As String,
                                               offersStorage As Boolean,
                                               offeredDriveCount As Integer,
                                               offeredFolderCount As Integer,
                                               foldersOnlyCount As Integer,
                                               Optional isPendingOffline As Boolean = False) As String
        Dim baseText As String = If(presenceText, String.Empty)
        If isPendingOffline Then Return baseText
        Dim detail As String = String.Empty
        If offeredDriveCount > 0 Then
            detail = DrivesCountText(offeredDriveCount)
        ElseIf foldersOnlyCount > 0 Then
            detail = FoldersDrivesNotOpenText(foldersOnlyCount)
        ElseIf offeredFolderCount > 0 Then
            detail = FoldersCountText(offeredFolderCount)
        ElseIf Not offersStorage Then
            detail = NoOpenFilesText()
        End If
        If detail.Length = 0 Then Return baseText
        Return If(String.IsNullOrWhiteSpace(baseText), detail, baseText & " · " & detail)
    End Function

    ''' <summary>FMSWIN-1540: "Sign out on this device" command caption shared by viewer and Share Manager.</summary>
    Public Shared Function SignOutOnThisDeviceText() As String
        Return Localization.TC(PersonalContext, "Выйти на этом устройстве")
    End Function

    ''' <summary>FMSWIN-1540: prompt title/question for signing out of "My devices" on this PC.</summary>
    Public Shared Function SignOutThisDevicePrompt() As String
        Return Localization.TC(PersonalContext, "Выйти из ваших устройств на этом компьютере?")
    End Function

    ''' <summary>FMSWIN-1540: detail text when only this program is signed in on this PC.</summary>
    Public Shared Function SignOutThisOnlyDetail() As String
        Return Localization.TC(PersonalContext, "Сохранённый вход на этом компьютере будет удалён. Чтобы снова открывать файлы других устройств, нужно будет связать его заново.")
    End Function

    ''' <summary>FMSWIN-1540: detail text when other programs on this PC are also signed in.</summary>
    Public Shared Function SignOutAllProgramsDetail() As String
        Return Localization.TC(PersonalContext, "На этом компьютере к учётной записи подключены и другие программы. Можно выйти только здесь или сразу во всех программах этого компьютера.")
    End Function

    ''' <summary>FMSWIN-1540: answer button caption for signing out only in the current program.</summary>
    Public Shared Function SignOutThisOnlyButton() As String
        Return Localization.TC(PersonalContext, "Только в этой программе")
    End Function

    ''' <summary>FMSWIN-1540: answer button caption for signing out in all programs of this PC.</summary>
    Public Shared Function SignOutAllProgramsButton() As String
        Return Localization.TC(PersonalContext, "Во всех программах этого ПК")
    End Function

    ''' <summary>FMSWIN-1540: quiet confirmation notice after signing out on this device.</summary>
    Public Shared Function SignedOutThisDeviceNotice(allPrograms As Boolean) As String
        If allPrograms Then
            Return Localization.TC(PersonalContext, "Вы вышли из ваших устройств во всех программах этого компьютера.")
        End If
        Return Localization.TC(PersonalContext, "Вы вышли из ваших устройств на этом компьютере.")
    End Function

    ''' <summary>FMSWIN-1540: warning banner shown in the viewer when Share Manager on the same PC signed out.</summary>
    Public Shared Function ShareManagerSignedOutBannerText() As String
        Return Localization.TC(PersonalContext, "Менеджер общего доступа на этом компьютере вышел из учётной записи, а просмотрщик всё ещё связан.")
    End Function

End Class
#End If
