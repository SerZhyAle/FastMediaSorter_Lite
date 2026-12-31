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
        Cells("state-no-channel", "No exchange server or Google Drive is connected for commands.", "Не подключён ни сервер обмена, ни Google Drive для команд.", "Не під'єднано ні сервер обміну, ні Google Drive для команд."),
        Cells("open-exchange", "Open exchange settings", "Открыть настройки обмена", "Відкрити налаштування обміну"),
        Cells("state-sign-in", "Sign in to this account again to accept commands.", "Войдите в этот аккаунт ещё раз, чтобы принимать команды.", "Увійдіть у цей акаунт ще раз, щоб приймати команди."),
        Cells("sign-in", "Sign in again", "Войти снова", "Увійти знову"),
        Cells("state-offline", "On. The exchange server cannot be reached right now.", "Включено. Сервер обмена сейчас недоступен.", "Увімкнено. Сервер обміну зараз недоступний."),
        Cells("state-offline-channel", "On. No connected exchange server or Google Drive can be reached right now.", "Включено. Подключённый сервер обмена или Google Drive сейчас недоступны.", "Увімкнено. Під'єднаний сервер обміну або Google Drive зараз недоступні."),
        Cells("state-ready", "On. The devices you allow can send commands now.", "Включено. Разрешённые устройства могут отправлять команды.", "Увімкнено. Дозволені пристрої можуть надсилати команди."),
        Cells("t2", "Waiting for your answer", "Ждёт вашего ответа", "Чекає на вашу відповідь"),
        Cells("t3", "Who can control this device", "Кто может управлять этим устройством", "Хто може керувати цим пристроєм"),
        Cells("t3-off", "Turn on listening to choose devices.", "Включите приём команд, чтобы выбрать устройства.", "Увімкніть приймання команд, щоб вибрати пристрої."),
        Cells("t3-empty", "No other device of your account can send commands yet. Sign in on it with the same account.", "Пока ни одно другое устройство вашего аккаунта не может отправлять команды. Войдите на нём в тот же аккаунт.", "Поки жоден інший пристрій вашого акаунта не може надсилати команди. Увійдіть на ньому в той самий акаунт."),
        Cells("t3-empty-channel", "No other device can send commands yet. Sign in on it with the same exchange account or Google account.", "Пока ни одно другое устройство не может отправлять команды. Войдите на нём в тот же аккаунт обмена или аккаунт Google.", "Поки жоден інший пристрій не може надсилати команди. Увійдіть на ньому в той самий акаунт обміну або акаунт Google."),
        Cells("online", "Online", "В сети", "У мережі"),
        Cells("offline-since", "Offline since {0}", "Не в сети с {0}", "Не в мережі з {0}"),
        Cells("last-seen", "Last seen {0}", "Последний раз в сети: {0}", "Востаннє в мережі: {0}"),
        Cells("allow-device", "Allow this device", "Разрешить это устройство", "Дозволити цей пристрій"),
        Cells("t3-for", "Set up for", "Настроить для", "Налаштувати для"),
        Cells("all-devices", "All devices ({0})", "Все устройства ({0})", "Усі пристрої ({0})"),
        Cells("new-devices", "New devices (default)", "Новые устройства (по умолчанию)", "Нові пристрої (типово)"),
        Cells("sum-none", "no access", "нет доступа", "немає доступу"),
        Cells("sum-safe", "safe only", "только безопасные", "лише безпечні"),
        Cells("sum-all", "everything allowed", "разрешено всё", "дозволено все"),
        Cells("sum-custom", "set by hand", "настроено вручную", "налаштовано вручну"),
        Cells("col-command", "Command", "Команда", "Команда"),
        Cells("col-none", "Never", "Нельзя", "Не можна"),
        Cells("col-ask", "Ask", "Спросить", "Спитати"),
        Cells("col-always", "Always", "Всегда", "Завжди"),
        Cells("mixed", "differs", "по-разному", "по-різному"),
        Cells("row-basics", "See that this program is on and what it can do", "Видеть, что программа включена и что она умеет", "Бачити, що програма ввімкнена і що вона вміє"),
        Cells("bulk-none", "Deny everything", "Запретить всё", "Заборонити все"),
        Cells("bulk-safe", "Safe only", "Только безопасные", "Лише безпечні"),
        Cells("bulk-ask", "Ask about everything", "Спрашивать обо всём", "Питати про все"),
        Cells("bulk-always", "Allow everything", "Разрешить всё", "Дозволити все"),
        Cells("bulk-copy", "Same for all devices", "Так же для всех устройств", "Так само для всіх пристроїв"),
        Cells("bulk-all-to-all", "Allow everything to all devices", "Разрешить всё всем устройствам", "Дозволити все всім пристроям"),
        Cells("bulk-done", "Changed: {0}", "Изменено: {0}", "Змінено: {0}"),
        Cells("undo", "Put it back", "Вернуть как было", "Повернути як було"),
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
        Cells("bulk-always-body", "{0}: these commands will run on this device without asking you: {1}.", "{0}: такие команды будут выполняться на этом устройстве без вопроса к вам: {1}.", "{0}: такі команди виконуватимуться на цьому пристрої без запитання до вас: {1}."),
        Cells("bulk-all-to-all-body", "All listed devices and new devices joining this account will run these commands on this device without asking you: {0}.", "Все устройства из списка и новые устройства этого аккаунта будут выполнять на этом устройстве без вопроса к вам: {0}.", "Усі пристрої зі списку та нові пристрої цього акаунта виконуватимуть на цьому пристрої без запитання до вас: {0}."),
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
        Cells("c1-empty", "No device of your account accepts commands yet. On that device open External control and turn on listening.", "Пока ни одно устройство вашего аккаунта не принимает команды. На том устройстве откройте внешнее управление и включите приём команд.", "Поки жоден пристрій вашого акаунта не приймає команди. На тому пристрої відкрийте зовнішнє керування й увімкніть приймання команд."),
        Cells("c1-no-account", "Sign in to an exchange server first, on the Exchange server page of the settings.", "Сначала войдите на сервер обмена: настройки, страница «Сервер обмена».", "Спочатку увійдіть на сервер обміну: налаштування, сторінка «Сервер обміну»."),
        Cells("c1-no-account-channel", "Sign in to an exchange server or Google Drive first, in the exchange settings.", "Сначала войдите на сервер обмена или в Google Drive: настройки обмена.", "Спочатку увійдіть на сервер обміну або в Google Drive: налаштування обміну."),
        Cells("c2","Commands", "Команды", "Команди"),
        Cells("send", "Send", "Отправить", "Надіслати"),
        Cells("waiting", "Waiting for the answer..", "Ждём ответа..", "Чекаємо на відповідь.."),
        Cells("waiting-gd", "Waiting for the answer via GD, up to {0} min..", "Ждём ответа через GD, до {0} мин..", "Чекаємо на відповідь через GD, до {0} хв.."),
        Cells("send-title", "Send this command?", "Отправить эту команду?", "Надіслати цю команду?"),
        Cells("send-title-named", "{0}: {1}?", "{0}: {1}?", "{0}: {1}?"),
        Cells("send-class-leaves-machine", "Commands that send your data off the device", "Команды, которые отправляют ваши данные с устройства", "Команди, що надсилають ваші дані з пристрою"),
        Cells("send-class-device-power", "Commands that control the device's power and screen", "Команды, которые управляют питанием и экраном устройства", "Команди, що керують живленням і екраном пристрою"),
        Cells("send-class-runs-code", "Commands that run your terminal text on the device", "Команды, которые выполняют ваш текст терминала на устройстве", "Команди, що виконують ваш текст терміналу на пристрої"),
        Cells("send-restart-after-sign-in", "After the restart it is out of reach until somebody signs in on it.", "После перезагрузки устройство будет недоступно, пока на нём кто-нибудь не войдёт в систему.", "Після перезавантаження пристрій буде недоступний, доки на ньому хтось не ввійде в систему."),
        Cells("c3", "Sent commands", "Отправленные команды", "Надіслані команди"),
        Cells("c3-empty", "No commands sent yet.", "Команды ещё не отправлялись.", "Команди ще не надсилалися."),
        Cells("view-control", "Control others", "Управлять другими", "Керувати іншими"),
        Cells("view-this", "Who controls this one", "Кто управляет этим", "Хто керує цим"),
        Cells("g-sound", "Sound", "Звук", "Звук"),
        Cells("g-screen", "Screen", "Экран", "Екран"),
        Cells("g-power", "Power", "Питание", "Живлення"),
        Cells("g-find", "Find and notify", "Найти и сообщить", "Знайти й сповістити"),
        Cells("g-broadcasts", "Broadcasts", "Трансляции", "Трансляції"),
        Cells("g-shares", "Shared folders", "Общие папки", "Спільні папки"),
        Cells("g-schedule", "Schedule", "Расписание", "Розклад"),
        Cells("g-terminal", "Terminal", "Терминал", "Термінал"),
        Cells("more", "More", "Ещё", "Ще"),
        Cells("not-allowed-there", "Not allowed on that device: {0}", "Не разрешено на том устройстве: {0}", "Не дозволено на тому пристрої: {0}"),
        Cells("connected-to", "connected to {0}", "подключено к {0}", "під'єднано до {0}"),
        Cells("my-devices", "My devices", "Мои устройства", "Мої пристрої"),
        Cells("my-devices-add", "Add device", "Добавить устройство", "Додати пристрій"),
        Cells("my-devices-open-files", "Open files", "Открыть файлы", "Відкрити файли"),
        Cells("my-devices-control", "Control", "Управлять", "Керувати"),
        Cells("my-devices-remove", "Remove", "Удалить", "Вилучити"),
        Cells("my-devices-empty", "No linked devices yet. Add a device to open its files and control it.", "Связанных устройств пока нет. Добавьте устройство, чтобы открывать его файлы и управлять им.", "Пов'язаних пристроїв поки немає. Додайте пристрій, щоб відкривати його файли й керувати ним."),
        Cells("my-devices-upgrade-offer", "Make your devices work together without questions", "Сделать так, чтобы ваши устройства работали вместе без вопросов", "Зробити так, щоб ваші пристрої працювали разом без запитань"),
        Cells("my-devices-update-device", "Update the program on this device to link it", "Обновите программу на этом устройстве, чтобы связать его", "Оновіть програму на цьому пристрої, щоб пов'язати його"),
        Cells("my-devices-server-update", "This server needs an update for personal mode. The program keeps working as before.", "Серверу нужно обновление для личного режима. Программа продолжает работать как раньше.", "Серверу потрібне оновлення для особистого режиму. Програма продовжує працювати як раніше."),
        Cells("my-devices-log", "Recent requests", "Последние запросы", "Останні запити"),
        Cells("my-devices-unlinked", "Not linked", "Не связаны", "Не пов'язані"),
        Cells("access-mode", "Access mode", "Режим доступа", "Режим доступу"),
        Cells("access-mode.personal", "Personal", "Личный", "Особистий"),
        Cells("access-mode.strict", "Strict", "Строгий", "Суворий"),
        Cells("access-mode-note", "Personal mode lets your linked devices open files and run commands without questions. Strict mode asks and checks each permission.", "В личном режиме связанные устройства открывают файлы и выполняют команды без вопросов. В строгом режиме каждое разрешение проверяется и запрашивается отдельно.", "В особистому режимі пов'язані пристрої відкривають файли й виконують команди без запитань. У суворому режимі кожен дозвіл перевіряється і запитується окремо."),
        Cells("link-screen", "Link a device", "Связать устройство", "Пов'язати пристрій"),
        Cells("link-opt-in-note", "Your linked devices will be able to open the files on this one and control it.", "Ваши связанные устройства смогут открывать файлы на этом устройстве и управлять им.", "Ваші пов'язані пристрої зможуть відкривати файли на цьому пристрої та керувати ним."),
        Cells("link-qr", "Scan this QR code on the new device.", "Отсканируйте этот QR-код на новом устройстве.", "Відскануйте цей QR-код на новому пристрої."),
        Cells("link-file-save", "Save link file", "Сохранить файл связки", "Зберегти файл зв'язки"),
        Cells("link-file-open", "Open link file", "Открыть файл связки", "Відкрити файл зв'язки"),
        Cells("link-sas-prompt", "Add {0} to your devices?", "Добавить {0} в ваши устройства?", "Додати {0} до ваших пристроїв?"),
        Cells("link-sas-code", "Check that both devices show the same 6-digit code: {0}", "Проверьте, что на обоих устройствах один и тот же 6-значный код: {0}", "Перевірте, що на обох пристроях однаковий 6-значний код: {0}"),
        Cells("link-confirm", "Link this device", "Связать это устройство", "Пов'язати цей пристрій"),
        Cells("link-add-mine", "This device is already mine: add another", "Это устройство уже моё: добавить другое", "Цей пристрій уже мій: додати інший"),
        Cells("link-join-mine", "Join this device to my devices", "Присоединить это устройство к моим", "Приєднати цей пристрій до моїх"),
        Cells("link-step-add-open", "On the other device, open My devices, press Add device and choose to join.", "На другом устройстве откройте «Мои устройства», нажмите «Добавить устройство» и выберите присоединение.", "На іншому пристрої відкрийте «Мої пристрої», натисніть «Додати пристрій» і виберіть приєднання."),
        Cells("link-step-add-qr", "On the other device, scan the code shown here.", "На другом устройстве отсканируйте код, показанный здесь.", "На іншому пристрої відскануйте код, показаний тут."),
        Cells("link-step-add-file", "Save the link file and open it on the other device.", "Сохраните файл связки и откройте его на другом устройстве.", "Збережіть файл зв'язки та відкрийте його на іншому пристрої."),
        Cells("link-step-join-open", "On a device that is already linked, open My devices and press Add device - it shows the QR code and the button to save a link file right away.", "На уже связанном устройстве откройте «Мои устройства» и нажмите «Добавить устройство» - сразу откроется QR-код и кнопка сохранения файла связки.", "На вже пов'язаному пристрої відкрийте «Мої пристрої» та натисніть «Додати пристрій» - одразу відкриється QR-код і кнопка збереження файлу зв'язки."),
        Cells("link-step-join-qr", "With this device, scan the code shown on the other one.", "Этим устройством отсканируйте код, показанный на другом.", "Цим пристроєм відскануйте код, показаний на іншому."),
        Cells("link-step-join-file", "Here, open the link file saved on the other device.", "Здесь откройте файл связки, сохранённый на другом устройстве.", "Тут відкрийте файл зв'язки, збережений на іншому пристрої."),
        Cells("link-step-next", "Next", "Далее", "Далі"),
        Cells("link-step-back", "Back", "Назад", "Назад"),
        Cells("link-qr-show", "Show QR code", "Показать QR-код", "Показати QR-код"),
        Cells("link-qr-scan", "Scan QR code", "Сканировать QR-код", "Сканувати QR-код"),
        Cells("link-code-field", "Link code or file", "Код или файл связки", "Код або файл зв'язки"),
        Cells("link-way-first", "Either this way. {0}", "Либо так. {0}", "Або так. {0}"),
        Cells("link-way-second", "Or this way. {0}", "Или так. {0}", "Чи так. {0}"),
        Cells("link-file-carry", "Take the file to the other device on a USB stick, through a messenger or by mail. On a computer, double-click it there.", "Перенесите файл на другое устройство флешкой, через мессенджер или почтой. На компьютере откройте его там двойным щелчком.", "Перенесіть файл на інший пристрій флешкою, через месенджер або поштою. На комп'ютері відкрийте його там подвійним клацанням."),
        Cells("link-done", "Done: the device is added", "Готово: устройство добавлено", "Готово: пристрій додано"),
        Cells("link-done-name", "This computer is now one of your devices. Its name: {0}", "Этот компьютер теперь среди ваших устройств. Его имя: {0}", "Цей комп'ютер тепер серед ваших пристроїв. Його ім'я: {0}"),
        Cells("link-done-others", "Your other devices", "Ваши другие устройства", "Ваші інші пристрої"),
        Cells("notice-device-added", "{0} was added to your devices.", "Устройство {0} добавлено в ваши устройства.", "Пристрій {0} додано до ваших пристроїв."),
        Cells("notice-devices-added", "Added to your devices: {0}.", "Добавлено в ваши устройства: {0}.", "Додано до ваших пристроїв: {0}."),
        Cells("notice-device-added-remove", "Remove", "Удалить", "Вилучити"),
        Cells("notice-devices-added-show", "Show", "Показать", "Показати"),
        Cells("notice-same-pc-joined", "{0} on this device joined your devices.", "Программа {0} на этом устройстве присоединилась к вашим устройствам.", "Програма {0} на цьому пристрої приєдналася до ваших пристроїв."),
        Cells("notice-same-pc-undo", "Undo", "Отменить", "Скасувати"),
        Cells("offered-screen", "What is open to my devices", "Что открыто моим устройствам", "Що відкрито моїм пристроям"),
        Cells("offered-list", "Offered drives and folders", "Открытые диски и папки", "Відкриті диски й папки"),
        Cells("offered-add-drive", "Add drive", "Добавить диск", "Додати диск"),
        Cells("offered-add-folder", "Add folder", "Добавить папку", "Додати папку"),
        Cells("offered-rename", "Rename", "Переименовать", "Перейменувати"),
        Cells("offered-read-only", "Read only", "Только чтение", "Лише читання"),
        Cells("offered-remove", "Remove", "Удалить", "Вилучити"),
        Cells("offered-add-all-drives", "Add all drives", "Добавить все диски", "Додати всі диски"),
        Cells("offered-show-all-drives", "Show all drives again", "Снова показывать все диски", "Знову показувати всі диски"),
        Cells("offered-show-all-storages", "Show all storages again", "Снова показывать все хранилища", "Знову показувати всі сховища"),
        Cells("offered-new-drive-offer", "New drive connected: {0}. Add it?", "Подключён новый диск: {0}. Добавить его?", "Під'єднано новий диск: {0}. Додати його?"),
        Cells("offered-empty", "Nothing is open to your linked devices.", "Вашим связанным устройствам ничего не открыто.", "Вашим пов'язаним пристроям нічого не відкрито."),
        Cells("offered-cloud-mark", "Cloud drive", "Облачный диск", "Хмарний диск"),
        Cells("offered-cloud-note", "This is a cloud drive. Your other devices can open it only after you allow it.", "Это облачный диск. Другие ваши устройства откроют его только после вашего разрешения.", "Це хмарний диск. Інші ваші пристрої відкриють його лише після вашого дозволу."),
        Cells("offered-cloud-allow", "Open to my devices", "Открыть моим устройствам", "Відкрити моїм пристроям"),
        Cells("my-devices-relink-note", "This device fell out of your linked devices and can no longer open them. Link it again.", "Это устройство выпало из списка ваших связанных устройств и больше не может их открывать. Свяжите его снова.", "Цей пристрій випав зі списку ваших пов'язаних пристроїв і більше не може їх відкривати. Пов'яжіть його знову."),
        Cells("my-devices-relink", "Link again", "Связать снова", "Пов'язати знову"),
        Cells("my-devices-remove-title", "Remove {0} from your devices?", "Удалить {0} из ваших устройств?", "Вилучити {0} із ваших пристроїв?"),
        Cells("my-devices-remove-body", "It will no longer open your files. To bring it back you will have to link it again.", "Оно больше не сможет открывать ваши файлы. Чтобы вернуть его, нужно будет связать его снова.", "Він більше не зможе відкривати ваші файли. Щоб повернути його, потрібно буде пов'язати його знову."),
        Cells("my-devices-removed-done", "{0} was removed from your devices.", "Устройство {0} удалено из ваших устройств.", "Пристрій {0} вилучено з ваших пристроїв."),
        Cells("my-devices-account-mismatch-note", "Share Manager on this computer uses another account, so your other devices cannot open files here", "Менеджер общего доступа на этом компьютере использует другую учётную запись, поэтому ваши другие устройства не смогут открыть здесь файлы.", "Менеджер спільного доступу на цьому комп'ютері використовує інший обліковий запис, тому ваші інші пристрої не зможуть відкрити тут файли."),
        Cells("my-devices-use-here-too", "Use my devices here too", "Использовать мои устройства и здесь", "Використовувати мої пристрої й тут"),
        Cells("my-devices-duplicates", "Earlier duplicate records", "Повторяющиеся старые записи", "Повторювані старі записи"),
        Cells("my-devices-clean-old", "Clean up old records", "Очистить старые записи", "Очистити старі записи"),
        Cells("my-devices-clean-old-title", "Remove {0} old records?", "Удалить старые записи ({0})?", "Вилучити старі записи ({0})?"),
        Cells("my-devices-clean-old-body", "These records have been offline for a long time and are not linked to your devices. They will be removed from the account.", "Эти записи давно не выходили в сеть и не связаны с вашими устройствами. Они будут удалены из учётной записи.", "Ці записи давно не виходили в мережу й не пов'язані з вашими пристроями. Їх буде вилучено з облікового запису."),
        Cells("my-devices-clean-old-done", "Removed old records: {0}.", "Удалено старых записей: {0}.", "Вилучено старих записів: {0}.")}).AsReadOnly()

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
        {"last-seen", New Object() {"VAL-A"}},
        {"all-devices", New Object() {3}},
        {"bulk-done", New Object() {4}},
        {"always-body", New Object() {"VAL-A"}},
        {"bulk-always-body", New Object() {"VAL-A", "VAL-B"}},
        {"bulk-all-to-all-body", New Object() {"VAL-A"}},
        {"prompt-title", New Object() {"VAL-A", "VAL-B"}},
        {"prompt-kind", New Object() {"VAL-A"}},
        {"prompt-countdown", New Object() {"VAL-A"}},
        {"power-title", New Object() {"VAL-A", "VAL-B"}},
        {"power-countdown", New Object() {"VAL-A"}},
        {"waiting-gd", New Object() {"VAL-A"}},
        {"send-title-named", New Object() {"VAL-A", "VAL-B"}},
        {"not-allowed-there", New Object() {2}},
        {"connected-to", New Object() {"exchange.example.net"}},
        {"link-sas-prompt", New Object() {"Laptop"}},
        {"link-sas-code", New Object() {"123 456"}},
        {"link-way-first", New Object() {"VAL-A"}},
        {"link-way-second", New Object() {"VAL-A"}},
        {"link-done-name", New Object() {"STAGING"}},
        {"notice-device-added", New Object() {"Laptop"}},
        {"notice-devices-added", New Object() {3}},
        {"notice-same-pc-joined", New Object() {"FMS Viewer"}},
        {"my-devices-remove-title", New Object() {"STAGING (FMS Viewer)"}},
        {"my-devices-removed-done", New Object() {"STAGING (FMS Viewer)"}},
        {"my-devices-clean-old-title", New Object() {3}},
        {"my-devices-clean-old-done", New Object() {3}},
        {"offered-new-drive-offer", New Object() {"E:"}}}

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
        Assert.Equal(179, ExternalControlKeys.TargetKeys.Count)
        Assert.Equal(75, ExternalControlKeys.PersonalAccessKeys.Count)
        Assert.DoesNotContain("timeout", ExternalControlKeys.OutcomeTokens)
        Assert.Equal(ExternalControlKeys.TargetKeys.Count, ExternalControlKeys.TargetKeys.Distinct(StringComparer.Ordinal).Count())
    End Sub

    <Fact>
    Public Sub TheNoAccountKeyAndTheWindow027ElementIds_AreTheCatalogOnes()
        Assert.Equal("c1-no-account", ExternalControlKeys.C1NoAccountKey(False))
        Assert.Equal("c1-no-account-channel", ExternalControlKeys.C1NoAccountKey(True))
        Assert.Equal("view-state", ExternalControlElementIds.ViewState)
        Assert.Equal("c1-open-exchange", ExternalControlElementIds.C1OpenExchange)
        Assert.Equal({"accepted-class.safe", "accepted-class.reads-user-data", "accepted-class.writes-user-data",
                      "accepted-class.leaves-machine", "accepted-class.device-power", "accepted-class.runs-code"},
                     RemoteControlRisks.All.Select(Function(r) ExternalControlElementIds.AcceptedClass(r)).ToArray())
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
                                                                                                    If Not Cyrillic.IsMatch(row(RussianColumn)) Then Continue For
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
                                   Assert.Equal("Last seen 10:15", ExternalControlWords.TextF("last-seen", "10:15"))
                                   Assert.Equal("All devices (3)", ExternalControlWords.TextF("all-devices", 3))
                                   Assert.Equal("Changed: 4", ExternalControlWords.TextF("bulk-done", 4))
                                   Assert.Equal("Phone will run commands of this kind on this device without asking you.", ExternalControlWords.TextF("always-body", "Phone"))
                                   Assert.Equal("Phone: these commands will run on this device without asking you: Safe commands.", ExternalControlWords.TextF("bulk-always-body", "Phone", "Safe commands"))
                                   Assert.Equal("All listed devices and new devices joining this account will run these commands on this device without asking you: Safe commands.", ExternalControlWords.TextF("bulk-all-to-all-body", "Safe commands"))
                                   Assert.Equal("Phone asks Fast Media Sorter", ExternalControlWords.TextF("prompt-title", "Phone", "Fast Media Sorter"))
                                   Assert.Equal("Kind: Safe commands", ExternalControlWords.TextF("prompt-kind", "Safe commands"))
                                   Assert.Equal("Answer within 60 s. Without an answer the command is not run.", ExternalControlWords.TextF("prompt-countdown", 60))
                                   Assert.Equal("Phone asks to shut down", ExternalControlWords.TextF("power-title", "Phone", "shut down"))
                                   Assert.Equal("Runs in 15 s. Cancel to stop it.", ExternalControlWords.TextF("power-countdown", 15))
                                   Assert.Equal("Waiting for the answer via GD, up to 15 min..", ExternalControlWords.TextF("waiting-gd", 15))
                                   Assert.Equal("Restart: Home PC?", ExternalControlWords.TextF("send-title-named", "Restart", "Home PC"))
                                   Assert.Equal("Either this way. Scan the code.", ExternalControlWords.TextF("link-way-first", "Scan the code."))
                                   Assert.Equal("Or this way. Open the file.", ExternalControlWords.TextF("link-way-second", "Open the file."))
                                   Assert.Equal("This computer is now one of your devices. Its name: Home PC", ExternalControlWords.TextF("link-done-name", "Home PC"))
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
        Assert.Equal("class-writes-user-data", ExternalControlKeys.SendClassKey(RemoteControlRisk.WritesUserData))
        Assert.Equal("send-class-leaves-machine", ExternalControlKeys.SendClassKey(RemoteControlRisk.LeavesMachine))
        Assert.Equal("send-class-device-power", ExternalControlKeys.SendClassKey(RemoteControlRisk.DevicePower))
        Assert.Equal("send-class-runs-code", ExternalControlKeys.SendClassKey(RemoteControlRisk.RunsCode))
        InEachLanguage({"en"}, Sub(code)
                                   Assert.Equal("Commands that send your data off the device", ExternalControlWords.SendClassName(RemoteControlRisk.LeavesMachine))
                                   Assert.Equal("Commands that control the device's power and screen", ExternalControlWords.SendClassName(RemoteControlRisk.DevicePower))
                                   Assert.Equal("Commands that run your terminal text on the device", ExternalControlWords.SendClassName(RemoteControlRisk.RunsCode))
                               End Sub)
        Assert.Equal("no-access", ExternalControlKeys.ChoiceKey(ExternalControlChoice.NoAccess))
        Assert.Equal("ask", ExternalControlKeys.ChoiceKey(ExternalControlChoice.Ask))
        Assert.Equal("always", ExternalControlKeys.ChoiceKey(ExternalControlChoice.Always))
        Assert.Equal("state-off", ExternalControlKeys.StateKey(ExternalControlState.Off))
        Assert.Equal("state-no-server", ExternalControlKeys.StateKey(ExternalControlState.NoServer))
        Assert.Equal("state-no-channel", ExternalControlKeys.StateKey(ExternalControlState.NoServer, True))
        Assert.Equal("state-sign-in", ExternalControlKeys.StateKey(ExternalControlState.SignIn))
        Assert.Equal("state-offline", ExternalControlKeys.StateKey(ExternalControlState.Offline))
        Assert.Equal("state-offline-channel", ExternalControlKeys.StateKey(ExternalControlState.Offline, True))
        Assert.Equal("state-ready", ExternalControlKeys.StateKey(ExternalControlState.Ready))
        Assert.Equal("t3-empty", ExternalControlKeys.T3EmptyKey(False))
        Assert.Equal("t3-empty-channel", ExternalControlKeys.T3EmptyKey(True))
        Assert.Null(ExternalControlKeys.ActionKey(ExternalControlActionKind.None))
        Assert.Equal("open-exchange", ExternalControlKeys.ActionKey(ExternalControlActionKind.OpenExchange))
        Assert.Equal("sign-in", ExternalControlKeys.ActionKey(ExternalControlActionKind.SignIn))
        ' every key a helper names is a target key
        For Each risk As RemoteControlRisk In RemoteControlRisks.All
            Assert.Contains(ExternalControlKeys.ClassKey(risk), ExternalControlKeys.TargetKeys)
        Next
    End Sub

    <Fact>
    Public Sub StandardizedVerbsAndFieldNames_MatchWindow020VerbatimAndTranslateAcrossAll13Languages()
        Dim expectedVerbs As New List(Of String()) From {
            Cells("device volume-set", "Volume, Mute", "Громкость, Без звука", "Гучність, Без звуку"),
            Cells("device media-control", "Previous, Pause, Next, Stop", "Назад, Пауза, Дальше, Стоп", "Назад, Пауза, Далі, Стоп"),
            Cells("device brightness-set", "Brightness", "Яркость", "Яскравість"),
            Cells("device screen-off", "Turn the screen off", "Выключить экран", "Вимкнути екран"),
            Cells("device keep-awake", "Keep awake", "Не давать уснуть", "Не давати заснути"),
            Cells("device flashlight", "Flashlight", "Фонарик", "Ліхтарик"),
            Cells("device power-cancel", "Cancel it", "Отменить", "Скасувати"),
            Cells("device lock", "Lock", "Заблокировать", "Заблокувати"),
            Cells("device sleep", "Sleep", "Сон", "Сон"),
            Cells("device hibernate", "Hibernate", "Гибернация", "Гібернація"),
            Cells("device restart", "Restart", "Перезагрузить", "Перезавантажити"),
            Cells("device shutdown", "Shut down", "Выключить", "Вимкнути"),
            Cells("device ring", "Ring", "Подать звонок", "Подзвонити"),
            Cells("device notify", "Show a message", "Показать сообщение", "Показати повідомлення"),
            Cells("device screenshot", "Screenshot", "Снимок экрана", "Знімок екрана"),
            Cells("device dnd-set", "Do not disturb", "Не беспокоить", "Не турбувати"),
            Cells("show", "Show the window", "Показать окно", "Показати вікно"),
            Cells("quit", "Close the program", "Закрыть программу", "Закрити програму"),
            Cells("broadcast list", "Show", "Показать", "Показати"),
            Cells("broadcast stop", "Stop", "Остановить", "Зупинити"),
            Cells("share list", "Show", "Показать", "Показати"),
            Cells("share add", "Share a folder", "Открыть доступ", "Відкрити доступ"),
            Cells("share remove", "Stop sharing", "Закрыть доступ", "Закрити доступ"),
            Cells("schedule list", "Show", "Показать", "Показати"),
            Cells("schedule history", "History", "История", "Історія"),
            Cells("schedule add", "Add", "Добавить", "Додати"),
            Cells("schedule run", "Run now", "Запустить", "Запустити"),
            Cells("schedule remove", "Remove", "Удалить", "Вилучити"),
            Cells("resource list", "Connected sources", "Подключённые источники", "Під'єднані джерела"),
            Cells("device exec", "Run a command", "Выполнить команду", "Виконати команду")
        }
        Dim expectedFields As New List(Of String()) From {
            Cells("title", "Title", "Заголовок", "Заголовок"),
            Cells("text", "Text", "Текст", "Текст"),
            Cells("minutes", "Minutes", "Минут", "Хвилин"),
            Cells("seconds", "Seconds", "Секунд", "Секунд"),
            Cells("delay-seconds", "In, seconds", "Через, секунд", "Через, секунд"),
            Cells("folder", "Folder on that device", "Папка на том устройстве", "Папка на тому пристрої"),
            Cells("for", "For whom", "Для кого", "Для кого"),
            Cells("command", "Command", "Команда", "Команда")
        }
        InEachLanguage({"en", "ru", "uk"}, Sub(code)
                                             For Each row As String() In expectedVerbs
                                                 Assert.Equal(Cell(row, code), ExternalControlWords.StandardVerbCaption(row(0)))
                                             Next
                                             For Each row As String() In expectedFields
                                                 Assert.Equal(Cell(row, code), ExternalControlWords.StandardFieldCaption(row(0)))
                                             Next
                                             If code = "en" Then
                                                 Assert.Equal("Volume", ExternalControlWords.VolumeCaption())
                                                 Assert.Equal("Mute", ExternalControlWords.MuteCaption())
                                             ElseIf code = "ru" Then
                                                 Assert.Equal("Громкость", ExternalControlWords.VolumeCaption())
                                                 Assert.Equal("Без звука", ExternalControlWords.MuteCaption())
                                             ElseIf code = "uk" Then
                                                 Assert.Equal("Гучність", ExternalControlWords.VolumeCaption())
                                                 Assert.Equal("Без звуку", ExternalControlWords.MuteCaption())
                                             End If
                                         End Sub)
        InEachLanguage(Localization.Codes, Sub(code)
                                               Dim cyrillicAllowed As Boolean = code = "ru" OrElse code = "uk"
                                               For Each row As String() In expectedVerbs
                                                   Dim v As String = ExternalControlWords.StandardVerbCaption(row(0))
                                                   Assert.False(String.IsNullOrWhiteSpace(v))
                                                   If Not cyrillicAllowed Then Assert.DoesNotMatch(Cyrillic, v)
                                               Next
                                               For Each row As String() In expectedFields
                                                   Dim f As String = ExternalControlWords.StandardFieldCaption(row(0))
                                                   Assert.False(String.IsNullOrWhiteSpace(f))
                                                   If Not cyrillicAllowed Then Assert.DoesNotMatch(Cyrillic, f)
                                               Next
                                               Assert.False(String.IsNullOrWhiteSpace(ExternalControlWords.TargetVerbTitle("status", "xx")))
                                           End Sub)
    End Sub

    <Fact>
    Public Sub ElementIds_follow_WINDOW_021_section_3_conventions()
        Assert.Equal("device-volume-set", ExternalControlElementIds.VerbSlug("device volume-set"))
        Assert.Equal("share-list", ExternalControlElementIds.VerbSlug("share list"))
        Assert.Equal("device.1", ExternalControlElementIds.Device(1))
        Assert.Equal("row.device-volume-set", ExternalControlElementIds.Row("device volume-set"))
        Assert.Equal("row.row-basics", ExternalControlElementIds.Row("row-basics"))
        Assert.Equal("cell.device-volume-set.ask", ExternalControlElementIds.Cell("device volume-set", "ask"))
        Assert.Equal("cell.class-safe.always", ExternalControlElementIds.ClassCell("class-safe", "always"))
        Assert.Equal("do.device-volume-set", ExternalControlElementIds.DoCommand("device volume-set"))
        Assert.Equal("do.device-media-control.pause", ExternalControlElementIds.DoCommandValue("device media-control", "pause"))
        Assert.Equal("do.broadcast-stop.2", ExternalControlElementIds.DoCommandRow("broadcast stop", 2))
        Assert.Equal("arg.device-message.text", ExternalControlElementIds.Arg("device message", "text"))
        Assert.Equal("answer.device-screenshot", ExternalControlElementIds.Answer("device screenshot"))
    End Sub

    <Fact>
    Public Sub FormatAutoStateLine_shows_connected_to_host_or_omits_when_empty()
        InEachLanguage({"en", "ru", "uk"}, Sub(code)
                                             Dim withReady As String = ExternalControlWords.FormatAutoStateLine(True, "exchange.example.net", Nothing, Nothing, Nothing, Nothing, Nothing, Nothing, Nothing)
                                             Dim onlyServer As String = ExternalControlWords.FormatAutoStateLine(Nothing, "192.168.1.50", Nothing, Nothing, Nothing, Nothing, Nothing, Nothing, Nothing)
                                             Dim noServer As String = ExternalControlWords.FormatAutoStateLine(True, "", Nothing, Nothing, Nothing, Nothing, Nothing, Nothing, Nothing)
                                             If code = "en" Then
                                                 Assert.Equal("Ready, connected to exchange.example.net", withReady)
                                                 Assert.Equal("Connected to 192.168.1.50", onlyServer)
                                                 Assert.Equal("Ready", noServer)
                                             ElseIf code = "ru" Then
                                                 Assert.Equal("Готово, подключено к exchange.example.net", withReady)
                                                 Assert.Equal("Подключено к 192.168.1.50", onlyServer)
                                                 Assert.Equal("Готово", noServer)
                                             ElseIf code = "uk" Then
                                                 Assert.Equal("Готово, під'єднано до exchange.example.net", withReady)
                                                 Assert.Equal("Під'єднано до 192.168.1.50", onlyServer)
                                                 Assert.Equal("Готово", noServer)
                                             End If
                                         End Sub)
    End Sub

    <Fact>
    Public Sub ProgramDisplayName_maps_known_slugs_localizes_watch_variants_and_keeps_unknown_values()
        InEachLanguage({"en", "ru", "uk"}, Sub(code)
                                             Assert.Equal("Fast Media Sorter & Organizer for Android", ExternalControlWords.ProgramDisplayName("fms-android"))
                                             Assert.Equal(ProductNames.Full, ExternalControlWords.ProgramDisplayName("fms-windows"))
                                             Assert.Equal("FastMediaSorter for Web", ExternalControlWords.ProgramDisplayName("fms-web"))
                                             Assert.Equal("StreamsPlayer for Android", ExternalControlWords.ProgramDisplayName("streamsplayer-android"))
                                             Assert.Equal("StreamsPlayer for Windows", ExternalControlWords.ProgramDisplayName("streamsplayer-windows"))
                                             Assert.Equal("CyrFlip for Windows", ExternalControlWords.ProgramDisplayName("cyrflip-windows"))
                                             Assert.Equal("FileDO Commander", ExternalControlWords.ProgramDisplayName("filedo-windows"))
                                             Assert.Equal("Fast Media Sorter & Organizer for Android", ExternalControlWords.ProgramDisplayName("  FMS-ANDROID  "))
                                             Assert.Equal(String.Empty, ExternalControlWords.ProgramDisplayName(Nothing))
                                             Assert.Equal(String.Empty, ExternalControlWords.ProgramDisplayName("   "))
                                             Assert.Equal("CustomApp", ExternalControlWords.ProgramDisplayName("  CustomApp  "))
                                             If code = "en" Then
                                                 Assert.Equal("Fast Media Sorter & Organizer for Watch", ExternalControlWords.ProgramDisplayName("fms-wear"))
                                                 Assert.Equal("StreamsPlayer for Watch", ExternalControlWords.ProgramDisplayName("streamsplayer-wear"))
                                             ElseIf code = "ru" Then
                                                 Assert.Equal("Fast Media Sorter & Organizer для часов", ExternalControlWords.ProgramDisplayName("fms-wear"))
                                                 Assert.Equal("StreamsPlayer для часов", ExternalControlWords.ProgramDisplayName("streamsplayer-wear"))
                                             ElseIf code = "uk" Then
                                                 Assert.Equal("Fast Media Sorter & Organizer для годинника", ExternalControlWords.ProgramDisplayName("fms-wear"))
                                                 Assert.Equal("StreamsPlayer для годинника", ExternalControlWords.ProgramDisplayName("streamsplayer-wear"))
                                             End If
                                         End Sub)
        InEachLanguage(Localization.Codes, Sub(code)
                                               Dim cyrillicAllowed As Boolean = (code = "ru" OrElse code = "uk")
                                               Dim fmsWear As String = ExternalControlWords.ProgramDisplayName("fms-wear")
                                               Dim spWear As String = ExternalControlWords.ProgramDisplayName("streamsplayer-wear")
                                               Assert.Contains("Fast Media Sorter & Organizer", fmsWear)
                                               Assert.Contains("StreamsPlayer", spWear)
                                               Assert.DoesNotContain("{0}", fmsWear)
                                               Assert.DoesNotContain("{0}", spWear)
                                               If Not cyrillicAllowed Then
                                                   Assert.DoesNotMatch(Cyrillic, fmsWear)
                                                   Assert.DoesNotMatch(Cyrillic, spWear)
                                               End If
                                           End Sub)
    End Sub

    <Fact>
    Public Sub PersonalAccessMode_WordsElementIdsHouseStyle_AndVisibilityHelpers()
        Assert.Equal("my-devices", ExternalControlElementIds.MyDevices)
        Assert.Equal("my-devices-add", ExternalControlElementIds.MyDevicesAdd)
        Assert.Equal("my-devices-empty", ExternalControlElementIds.MyDevicesEmpty)
        Assert.Equal("my-devices-upgrade-offer", ExternalControlElementIds.MyDevicesUpgradeOffer)
        Assert.Equal("my-devices-update-device", ExternalControlElementIds.MyDevicesUpdateDevice)
        Assert.Equal("my-devices-server-update", ExternalControlElementIds.MyDevicesServerUpdate)
        Assert.Equal("my-devices-log", ExternalControlElementIds.MyDevicesLog)
        Assert.Equal("my-devices-unlinked", ExternalControlElementIds.MyDevicesUnlinked)
        Assert.Equal("my-devices-group.1", ExternalControlElementIds.MyDevicesComputer(1))
        Assert.Equal("my-device.1", ExternalControlElementIds.MyDevice(1))
        Assert.Equal("my-device.1.open-files", ExternalControlElementIds.MyDeviceOpenFiles(1))
        Assert.Equal("my-device.1.control", ExternalControlElementIds.MyDeviceControl(1))
        Assert.Equal("my-device.1.remove", ExternalControlElementIds.MyDeviceRemove(1))
        Assert.Equal("access-mode", ExternalControlElementIds.AccessMode)
        Assert.Equal("access-mode.personal", ExternalControlElementIds.AccessModePersonal)
        Assert.Equal("access-mode.strict", ExternalControlElementIds.AccessModeStrict)
        Assert.Equal("access-mode-note", ExternalControlElementIds.AccessModeNote)
        Assert.Equal("link-screen", ExternalControlElementIds.LinkScreen)
        Assert.Equal("link-add-mine", ExternalControlElementIds.LinkAddMine)
        Assert.Equal("link-join-mine", ExternalControlElementIds.LinkJoinMine)
        Assert.Equal("link-step-add-open", ExternalControlElementIds.LinkStepAddOpen)
        Assert.Equal("link-step-add-qr", ExternalControlElementIds.LinkStepAddQr)
        Assert.Equal("link-step-add-file", ExternalControlElementIds.LinkStepAddFile)
        Assert.Equal("link-step-join-open", ExternalControlElementIds.LinkStepJoinOpen)
        Assert.Equal("link-step-join-qr", ExternalControlElementIds.LinkStepJoinQr)
        Assert.Equal("link-step-join-file", ExternalControlElementIds.LinkStepJoinFile)
        Assert.Equal("link-step-next", ExternalControlElementIds.LinkStepNext)
        Assert.Equal("link-step-back", ExternalControlElementIds.LinkStepBack)
        Assert.Equal("link-qr-show", ExternalControlElementIds.LinkQrShow)
        Assert.Equal("link-qr-scan", ExternalControlElementIds.LinkQrScan)
        Assert.Equal("link-code-field", ExternalControlElementIds.LinkCodeField)
        Assert.Equal("link-opt-in-note", ExternalControlElementIds.LinkOptInNote)
        Assert.Equal("link-qr", ExternalControlElementIds.LinkQr)
        Assert.Equal("link-file-save", ExternalControlElementIds.LinkFileSave)
        Assert.Equal("link-file-open", ExternalControlElementIds.LinkFileOpen)
        Assert.Equal("link-sas-prompt", ExternalControlElementIds.LinkSasPrompt)
        Assert.Equal("link-sas-code", ExternalControlElementIds.LinkSasCode)
        Assert.Equal("link-confirm", ExternalControlElementIds.LinkConfirm)
        Assert.Equal("notice-device-added", ExternalControlElementIds.NoticeDeviceAdded)
        Assert.Equal("notice-devices-added", ExternalControlElementIds.NoticeDevicesAdded)
        Assert.Equal("notice-device-added-remove", ExternalControlElementIds.NoticeDeviceAddedRemove)
        Assert.Equal("notice-devices-added-show", ExternalControlElementIds.NoticeDevicesAddedShow)
        Assert.Equal("notice-same-pc-joined", ExternalControlElementIds.NoticeSamePcJoined)
        Assert.Equal("notice-same-pc-undo", ExternalControlElementIds.NoticeSamePcUndo)
        Assert.Equal("offered-screen", ExternalControlElementIds.OfferedScreen)
        Assert.Equal("offered-list", ExternalControlElementIds.OfferedList)
        Assert.Equal("offered-entry.2", ExternalControlElementIds.OfferedEntry(2))
        Assert.Equal("offered-entry.2.read-only", ExternalControlElementIds.OfferedEntryReadOnly(2))
        Assert.Equal("offered-entry.2.rename", ExternalControlElementIds.OfferedEntryRename(2))
        Assert.Equal("offered-entry.2.remove", ExternalControlElementIds.OfferedEntryRemove(2))
        Assert.Equal("offered-add-drive", ExternalControlElementIds.OfferedAddDrive)
        Assert.Equal("offered-add-folder", ExternalControlElementIds.OfferedAddFolder)
        Assert.Equal("offered-add-all-drives", ExternalControlElementIds.OfferedAddAllDrives)
        Assert.Equal("offered-show-all-drives", ExternalControlElementIds.OfferedShowAllDrives)
        Assert.Equal("offered-show-all-storages", ExternalControlElementIds.OfferedShowAllStorages)
        Assert.Equal("offered-new-drive-offer", ExternalControlElementIds.OfferedNewDriveOffer)
        Assert.Equal("offered-empty", ExternalControlElementIds.OfferedEmpty)
        Assert.Equal("offered-entry.2.cloud", ExternalControlElementIds.OfferedEntryCloud(2))
        Assert.Equal("offered-entry.2.cloud-note", ExternalControlElementIds.OfferedEntryCloudNote(2))
        Assert.Equal("offered-entry.2.cloud-allow", ExternalControlElementIds.OfferedEntryCloudAllow(2))
        Assert.Equal("my-devices-relink-note", ExternalControlElementIds.MyDevicesRelinkNote)
        Assert.Equal("my-devices-relink", ExternalControlElementIds.MyDevicesRelink)
        Assert.Equal("my-devices-remove-title", ExternalControlElementIds.MyDevicesRemoveTitle)
        Assert.Equal("my-devices-remove-body", ExternalControlElementIds.MyDevicesRemoveBody)
        Assert.Equal("my-devices-removed-done", ExternalControlElementIds.MyDevicesRemovedDone)
        Assert.Equal("my-devices-account-mismatch-note", ExternalControlKeys.MyDevicesAccountMismatchNote)
        Assert.Equal("my-devices-use-here-too", ExternalControlKeys.MyDevicesUseHereToo)
        Assert.Equal("my-devices-account-mismatch-note", ExternalControlElementIds.MyDevicesAccountMismatchNote)
        Assert.Equal("my-devices-use-here-too", ExternalControlElementIds.MyDevicesUseHereToo)
        Assert.Equal("my-devices-duplicates", ExternalControlElementIds.MyDevicesDuplicates)
        Assert.Equal("my-devices-clean-old", ExternalControlElementIds.MyDevicesCleanOld)
        Assert.Equal("my-devices-clean-old-title", ExternalControlElementIds.MyDevicesCleanOldTitle)
        Assert.Equal("my-devices-clean-old-body", ExternalControlElementIds.MyDevicesCleanOldBody)
        Assert.Equal("my-devices-clean-old-done", ExternalControlElementIds.MyDevicesCleanOldDone)
        InEachLanguage({"en"}, Sub(code)
                                   Assert.Equal("Share Manager on this computer uses another account, so your other devices cannot open files here", ExternalControlWords.Text(ExternalControlKeys.MyDevicesAccountMismatchNote))
                                   Assert.Equal("Use my devices here too", ExternalControlWords.Text(ExternalControlKeys.MyDevicesUseHereToo))
                               End Sub)
        InEachLanguage({"ru"}, Sub(code)
                                   Assert.Equal("Менеджер общего доступа на этом компьютере использует другую учётную запись, поэтому ваши другие устройства не смогут открыть здесь файлы.", ExternalControlWords.Text(ExternalControlKeys.MyDevicesAccountMismatchNote))
                                   Assert.Equal("Использовать мои устройства и здесь", ExternalControlWords.Text(ExternalControlKeys.MyDevicesUseHereToo))
                               End Sub)

        InEachLanguage(Localization.Codes, Sub(code)
                                               For Each key As String In ExternalControlKeys.PersonalAccessKeys
                                                   Dim text As String = ExternalControlWords.Text(key)
                                                   Assert.DoesNotContain("...", text)
                                                   Assert.DoesNotContain("paranoid", text, StringComparison.OrdinalIgnoreCase)
                                                   Assert.DoesNotContain(ChrW(&H2014).ToString(), text)
                                                   Assert.DoesNotContain(ChrW(&H2013).ToString(), text)
                                               Next
                                           End Sub)

        Assert.False(ExternalControlModel.ShowsStrictGrantTable(RemoteControlAccessMode.Personal))
        Assert.True(ExternalControlModel.ShowsStrictGrantTable(RemoteControlAccessMode.Strict))
        Assert.False(ExternalControlModel.ShowsTargetConsentSection(RemoteControlAccessMode.Personal))
        Assert.True(ExternalControlModel.ShowsRecentRequestsLog(RemoteControlAccessMode.Personal))
        Assert.True(ExternalControlModel.ShowsUpgradeOffer(RemoteControlAccessMode.Strict, hasActiveCircle:=False))
        Assert.False(ExternalControlModel.ShowsUpgradeOffer(RemoteControlAccessMode.Personal, hasActiveCircle:=True))
        Assert.True(ExternalControlModel.EffectiveListening(False, RemoteControlAccessMode.Personal, hasActiveCircle:=True))
        Assert.False(ExternalControlModel.EffectiveListening(False, RemoteControlAccessMode.Personal, hasActiveCircle:=False))
    End Sub

    <Fact>
    Public Sub PendingSecretUpdateOfflineText_is_localized_across_all_13_languages()
        InEachLanguage({"en"}, Sub(code)
                                   Assert.Equal("Offline, will update when it is on", ExternalControlWords.PendingSecretUpdateOfflineText())
                               End Sub)
        InEachLanguage({"ru"}, Sub(code)
                                   Assert.Equal("Не в сети, обновится при включении", ExternalControlWords.PendingSecretUpdateOfflineText())
                               End Sub)
        InEachLanguage({"uk"}, Sub(code)
                                   Assert.Equal("Не в мережі, оновиться після ввімкнення", ExternalControlWords.PendingSecretUpdateOfflineText())
                               End Sub)
        InEachLanguage(Localization.Codes, Sub(code)
                                               Dim text As String = ExternalControlWords.PendingSecretUpdateOfflineText()
                                               Assert.False(String.IsNullOrWhiteSpace(text))
                                               Assert.DoesNotContain("...", text)
                                               Assert.DoesNotContain(ChrW(&H2014).ToString(), text)
                                               Assert.DoesNotContain(ChrW(&H2013).ToString(), text)
                                               If code <> "ru" AndAlso code <> "uk" Then
                                                   Assert.DoesNotMatch(Cyrillic, text)
                                               End If
                                           End Sub)
    End Sub

End Class
#End If
