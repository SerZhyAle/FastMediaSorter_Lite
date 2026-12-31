#If Not NETFRAMEWORK Then
Option Strict On

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Net
Imports System.Net.NetworkInformation
Imports System.Net.Sockets
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit

''' <summary>
''' Spec 232 and ticket 239 CR-9 / DEVICE-EXCHANGE 1.1 (items CW, CX, CY, CZ, DD, DR):
''' Tests for connection diagnosis engine, probes, 13-language parity,
''' first-failure stop, redacted support bundle strings, and outside visibility.
''' </summary>
<Collection("LocalizationState")>
Public Class ConnectionDiagnosisTests

    Private Shared ReadOnly Locales13 As String() = {
        "en", "ru", "uk", "de", "es", "fr", "it", "pt", "ar", "hi", "bn", "ur", "zh"
    }

    Private NotInheritable Class TestLanguageHost
        Inherits FmsWinExchangeHost

        Public Overrides ReadOnly Property UiLanguage As String
            Get
                Return Localization.CurrentCode
            End Get
        End Property
    End Class

    <Fact>
    Public Sub All15StepsHaveNonEmptyTextsInAll13Languages()
        Dim allSteps As ConnectionDiagnosisStep() = CType([Enum].GetValues(GetType(ConnectionDiagnosisStep)), ConnectionDiagnosisStep())
        Assert.Equal(15, allSteps.Length)

        For Each stepVal In allSteps
            Assert.False(String.IsNullOrWhiteSpace(stepVal.IdOf()))
            For Each localeCode In Locales13
                Dim text As String = ConnectionDiagnosisLocalization.GetStepText(stepVal, localeCode)
                Assert.False(String.IsNullOrWhiteSpace(text), $"Step {stepVal.IdOf()} missing text for locale {localeCode}")
            Next
        Next
    End Sub

    <Fact>
    Public Sub CanonicalStepTextsMatchContractTableCY()
        ' Verbatim checks for EN, RU, UK from DEVICE-EXCHANGE 1.1 item CY
        Dim pcAsleepEn = ConnectionDiagnosisLocalization.GetStepText(ConnectionDiagnosisStep.PcAsleep, "en")
        Assert.Equal("Switch on and wake the device that runs the server or the sharing service, and keep it from going to sleep.", pcAsleepEn)

        Dim pcAsleepRu = ConnectionDiagnosisLocalization.GetStepText(ConnectionDiagnosisStep.PcAsleep, "ru")
        Assert.Equal("Включите и разбудите устройство, на котором работает сервер или сервис шаринга, и не давайте ему засыпать.", pcAsleepRu)

        Dim pcAsleepUk = ConnectionDiagnosisLocalization.GetStepText(ConnectionDiagnosisStep.PcAsleep, "uk")
        Assert.Equal("Увімкніть і розбудіть пристрій, на якому працює сервер або сервіс шарингу, і не давайте йому засинати.", pcAsleepUk)

        Dim pubNetEn = ConnectionDiagnosisLocalization.GetStepText(ConnectionDiagnosisStep.WindowsPublicNetwork, "en")
        Assert.Equal("On the Windows computer, set this network to private: Windows keeps other devices out of a public network.", pubNetEn)

        Dim pubNetRu = ConnectionDiagnosisLocalization.GetStepText(ConnectionDiagnosisStep.WindowsPublicNetwork, "ru")
        Assert.Equal("На компьютере с Windows переключите эту сеть на «Частная»: из общедоступной сети Windows не пускает другие устройства.", pubNetRu)

        Dim pubNetUk = ConnectionDiagnosisLocalization.GetStepText(ConnectionDiagnosisStep.WindowsPublicNetwork, "uk")
        Assert.Equal("На комп'ютері з Windows перемкніть цю мережу на «Приватна»: до загальнодоступної мережі Windows не пускає інші пристрої.", pubNetUk)
    End Sub

    <Fact>
    Public Sub CanonicalMessageTextsMatchContractTableCZ()
        ' Verbatim checks for EN, RU, UK from DEVICE-EXCHANGE 1.1 item CZ
        Dim badCredsEn = ConnectionDiagnosisLocalization.GetMessageText("bad-credentials", "en")
        Assert.Equal("The login or the password is wrong.", badCredsEn)

        Dim badCredsRu = ConnectionDiagnosisLocalization.GetMessageText("bad-credentials", "ru")
        Assert.Equal("Логин или пароль неверны.", badCredsRu)

        Dim badCredsUk = ConnectionDiagnosisLocalization.GetMessageText("bad-credentials", "uk")
        Assert.Equal("Логін або пароль неправильні.", badCredsUk)

        Dim unreachEn = ConnectionDiagnosisLocalization.GetMessageText("unreachable-server", "en")
        Assert.Equal("Cannot reach the server.", unreachEn)

        Dim unreachRu = ConnectionDiagnosisLocalization.GetMessageText("unreachable-server", "ru")
        Assert.Equal("Не удаётся связаться с сервером.", unreachRu)

        Dim unreachUk = ConnectionDiagnosisLocalization.GetMessageText("unreachable-server", "uk")
        Assert.Equal("Не вдається зв'язатися із сервером.", unreachUk)
    End Sub

    ' --- ticket 239 CR-9: every row of items CZ, DD and DR and every step of item CY, verbatim, with its kind and step ---

    ''' <summary>Code, kind, step id ("-" = none), English, Russian, Ukrainian of each row of the message tables of DEVICE-EXCHANGE
    ''' items CZ, DD and DR, plus the canonical local row <c>format-unsupported</c> of the amendment of 2026-10-17 (DEVICE-EXCHANGE 1.3; LIVE-BROADCAST 1.1
    ''' names it). Typed from the catalog, not read from it at run time, so a changed word is a failing test.</summary>
    Private Shared ReadOnly MessageRows As String()() = {
        New String() {"bad-credentials", "wire", "credentials", "The login or the password is wrong.", "Логин или пароль неверны.", "Логін або пароль неправильні."},
        New String() {"bad-credentials-code", "wire", "credentials", "The login or the one-time code is wrong.", "Логин или одноразовый код неверны.", "Логін або одноразовий код неправильні."},
        New String() {"device-revoked", "wire", "device-removed", "This device was removed from the account.", "Это устройство удалено из аккаунта.", "Цей пристрій видалено з акаунта."},
        New String() {"signed-out", "wire", "credentials", "The password of this account was changed, so this device was signed out.", "Пароль этого аккаунта изменили, поэтому это устройство вышло из аккаунта.", "Пароль цього акаунта змінили, тому цей пристрій вийшов з акаунта."},
        New String() {"version-unsupported", "wire", "operator", "This program and the server speak different versions of the exchange.", "Эта программа и сервер работают по разным версиям обмена.", "Ця програма і сервер працюють за різними версіями обміну."},
        New String() {"tls-required", "wire", "operator", "The server accepts this only over a protected connection, and this one is not protected.", "Сервер принимает это только по защищённому соединению, а это соединение не защищено.", "Сервер приймає це лише через захищене з'єднання, а це з'єднання не захищене."},
        New String() {"id-collision", "wire", "-", "The server already knows another device under this device's number. Remove this server from the list and add it again.", "Сервер уже знает другое устройство под номером этого. Удалите этот сервер из списка и добавьте его снова.", "Сервер уже знає інший пристрій під таким самим номером. Видаліть цей сервер зі списку й додайте його знову."},
        New String() {"capacity", "wire", "operator", "The server cannot take this: it has reached a limit of its own, or the item is too big to be listed.", "Сервер не может это принять: он достиг своего предела или объект слишком большой, чтобы показать его в списке.", "Сервер не може це прийняти: він досяг свого ліміту або об'єкт завеликий, щоб показати його в списку."},
        New String() {"port-unavailable", "wire", "operator", "The server has no free port to open for this folder.", "У сервера нет свободного порта для этой папки.", "У сервера немає вільного порту для цієї папки."},
        New String() {"unavailable", "wire", "pc-asleep", "The device or the server is not available right now.", "Сейчас устройство или сервер недоступны.", "Зараз пристрій або сервер недоступні."},
        New String() {"rate-limited", "wire", "sign-in-rate", "Too many attempts in a row.", "Слишком много попыток подряд.", "Забагато спроб поспіль."},
        New String() {"protection-unsupported", "wire", "-", "This folder is locked with a PIN, and this program cannot ask for it. Open it in a program that can.", "Эта папка закрыта PIN-кодом, и эта программа не умеет его запрашивать. Откройте её в программе, которая умеет.", "Ця папка закрита PIN-кодом, і ця програма не вміє його запитувати. Відкрийте її в програмі, яка вміє."},
        New String() {"invitation-invalid", "wire", "invitation", "This invitation does not work.", "Это приглашение не подходит.", "Це запрошення не підходить."},
        New String() {"login-taken", "wire", "-", "This login is already taken. Choose another one.", "Этот логин уже занят. Выберите другой.", "Цей логін уже зайнятий. Виберіть інший."},
        New String() {"password-policy", "wire", "-", "The password is too simple. Use at least 10 characters, with capital and small Latin letters and digits.", "Пароль слишком простой. Нужно не меньше 10 знаков: заглавные и строчные латинские буквы и цифры.", "Пароль надто простий. Потрібно щонайменше 10 символів: великі й малі латинські літери та цифри."},
        New String() {"limit-reached", "wire", "operator", "A limit set on the server has been reached.", "На сервере достигнут установленный предел.", "На сервері досягнуто встановленого ліміту."},
        New String() {"limit-reached-clipboard", "wire", "-", "This server does not take a clipboard of this size, or has the clipboard turned off. Send something smaller, or ask whoever runs the server.", "Этот сервер не принимает буфер такого размера или отключил буфер. Отправьте что-нибудь поменьше или обратитесь к тому, кто управляет сервером.", "Цей сервер не приймає буфер такого розміру або вимкнув буфер. Надішліть щось менше або зверніться до того, хто керує сервером."},
        New String() {"not-permitted", "wire", "-", "A guest account cannot do this. If you need it, ask for an invitation of the kind ""own device or family"".", "Гостевой аккаунт не может это делать. Если это нужно, попросите приглашение «своё устройство или семья».", "Гостьовий акаунт не може цього робити. Якщо це потрібно, попросіть запрошення «свій пристрій або сім'я»."},
        New String() {"declined", "cast", "-", "The other device did not accept the cast.", "Другое устройство не приняло cast.", "Інший пристрій не прийняв cast."},
        New String() {"timeout", "cast", "-", "The other device did not answer in time.", "Другое устройство не ответило вовремя.", "Інший пристрій не відповів вчасно."},
        New String() {"unsupported", "cast", "-", "The other device cannot play this kind of broadcast.", "Другое устройство не умеет воспроизводить такую трансляцию.", "Інший пристрій не вміє відтворювати таку трансляцію."},
        New String() {"unreachable-server", "local", "pc-asleep", "Cannot reach the server.", "Не удаётся связаться с сервером.", "Не вдається зв'язатися із сервером."},
        New String() {"unreachable-device", "local", "pc-asleep", "Cannot reach the device.", "Не удаётся связаться с устройством.", "Не вдається зв'язатися з пристроєм."},
        New String() {"unanswered", "local", "operator", "The server did not answer.", "Сервер не ответил.", "Сервер не відповів."},
        New String() {"tls-failed", "local", "device-clock", "A protected connection could not be set up.", "Не удалось установить защищённое соединение.", "Не вдалося встановити захищене з'єднання."},
        New String() {"certificate-changed", "local", "certificate", "This server does not look like the one you connected to before.", "Этот сервер не похож на тот, к которому вы подключались раньше.", "Цей сервер не схожий на той, до якого ви підключалися раніше."},
        New String() {"certificate-not-named", "local", "invitation", "This is not the server the connection was made for.", "Это не тот сервер, для которого сделано это подключение.", "Це не той сервер, для якого створено це підключення."},
        New String() {"empty-credential", "local", "-", "Enter the login and the password first.", "Сначала введите логин и пароль.", "Спочатку введіть логін і пароль."},
        New String() {"server-offline", "state", "pc-asleep", "The server is offline. What you added stays in the list.", "Сервер не в сети. Всё, что вы добавили, остаётся в списке.", "Сервер не в мережі. Усе, що ви додали, залишається в списку."},
        New String() {"resource-locked", "state", "-", "This folder is locked with a PIN. Enter the PIN to open it.", "Папка закрыта PIN-кодом. Введите PIN-код, чтобы открыть её.", "Папка закрита PIN-кодом. Введіть PIN-код, щоб відкрити її."},
        New String() {"clipboard-empty", "result", "-", "There is nothing in the clipboard on the server.", "Буфер на сервере пуст.", "Буфер на сервері порожній."},
        New String() {"share-paused", "state", "-", "Android paused sharing on this phone. It will continue when the app is opened on the phone.", "Android приостановил раздачу на этом телефоне. Она продолжится, когда на телефоне откроют приложение.", "Android призупинив роздачу на цьому телефоні. Вона продовжиться, коли на телефоні відкриють застосунок."},
        New String() {"session-replaced", "state", "-", "This device is connected from another copy of the program. Close the other copy to restore the connection here.", "Это устройство подключено из другой копии программы. Закройте другую копию, чтобы восстановить связь здесь.", "Цей пристрій підключено з іншої копії програми. Закрийте іншу копію, щоб відновити зв'язок тут."},
        New String() {"e2e-missing", "state", "-", "This device cannot receive protected content yet, so nothing is sent to it through the server.", "Это устройство пока не умеет принимать защищённое содержимое, поэтому через сервер ему ничего не отправляется.", "Цей пристрій поки не вміє приймати захищений вміст, тому через сервер йому нічого не надсилається."},
        New String() {"no-other-device", "state", "-", "You have no other device in this account yet. Sign in to it on another device first.", "В этом аккаунте пока нет других ваших устройств. Сначала войдите в него на другом устройстве.", "У цьому акаунті ще немає інших ваших пристроїв. Спочатку увійдіть у нього на іншому пристрої."},
        New String() {"e2e-missing-peer", "state", "-", "The device that has this content cannot send it protected yet, so nothing from it comes through the server.", "Устройство, на котором это содержимое, пока не умеет передавать его защищённым, поэтому через сервер от него ничего не приходит.", "Пристрій, на якому цей вміст, поки не вміє передавати його захищеним, тому через сервер від нього нічого не надходить."},
        New String() {"key-changed", "state", "-", "The protection key of this device has changed, so nothing is sent to it. Remove the device from the account and add it again.", "Ключ защиты этого устройства изменился, поэтому ему ничего не отправляется. Удалите устройство из аккаунта и добавьте его снова.", "Ключ захисту цього пристрою змінився, тому йому нічого не надсилається. Видаліть пристрій з акаунта й додайте його знову."},
        New String() {"server-no-e2e", "state", "operator", "This server cannot carry protected content, so folders, broadcasts and the clipboard do not go through it.", "Этот сервер не умеет передавать защищённое содержимое, поэтому папки, трансляции и буфер через него не идут.", "Цей сервер не вміє передавати захищений вміст, тому папки, трансляції й буфер через нього не йдуть."},
        New String() {"sealed-failed", "local", "-", "This could not be opened on this device. Try again from the other device.", "Это не удалось открыть на этом устройстве. Повторите с другого устройства.", "Це не вдалося відкрити на цьому пристрої. Повторіть з іншого пристрою."},
        New String() {"format-unsupported", "local", "-", "This format is newer than this program supports. Nothing was imported. Use a compatible program.", "Этот формат новее, чем поддерживает программа. Ничего не импортировано. Используйте совместимую программу.", "Цей формат новіший, ніж підтримує програма. Нічого не імпортовано. Скористайтеся сумісною програмою."},
        New String() {"admin-disabled", "wire", "-", "Remote administration is turned off on this server. Turn it on in the server's settings, on the server machine.", "Удалённое администрирование на этом сервере выключено. Включите его в настройках сервера на самом компьютере сервера.", "Віддалене адміністрування на цьому сервері вимкнено. Увімкніть його в налаштуваннях сервера на самому комп'ютері сервера."},
        New String() {"not-found", "wire", "-", "No standard settings are saved on the server for this program yet. Save them first.", "На сервере пока не сохранены стандартные настройки для этой программы. Сначала сохраните их.", "На сервері ще не збережено стандартних налаштувань для цієї програми. Спочатку збережіть їх."},
        New String() {"invalid-payload", "wire", "-", "The server did not accept these settings: they are damaged or too large.", "Сервер не принял эти настройки: они повреждены или слишком велики.", "Сервер не прийняв ці налаштування: вони пошкоджені або завеликі."},
        New String() {"app-id-mismatch", "wire", "operator", "This server does not keep settings of this program for this account.", "Этот сервер не хранит настройки этой программы для этого аккаунта.", "Цей сервер не зберігає налаштування цієї програми для цього акаунта."},
        New String() {"version-incompatible", "wire", "operator", "The server does not support this version of the settings format.", "Сервер не поддерживает эту версию формата настроек.", "Сервер не підтримує цю версію формату налаштувань."},
        New String() {"settings-not-addressed", "local", "-", "This device was added after the settings standard was saved, so it cannot open it. Save the settings standard again from a device that already has those settings.", "Это устройство добавили после сохранения стандартных настроек, поэтому оно не может их открыть. Сохраните стандартные настройки заново с устройства, на котором они уже есть.", "Цей пристрій додали після збереження стандартних налаштувань, тому він не може їх відкрити. Збережіть стандартні налаштування знову з пристрою, на якому вони вже є."},
        New String() {"no-receiver-file", "file", "-", "The target device does not accept incoming files. Turn on receiving files on that device.", "Целевое устройство не принимает входящие файлы. Включите приём файлов на этом устройстве.", "Цільовий пристрій не приймає вхідні файли. Увімкніть приймання файлів на цьому пристрої."},
        New String() {"limit-reached-file", "file", "-", "The server cannot hold these files: they exceed its size limit or the transfer queue is full.", "Сервер не может принять эти файлы: превышен лимит размера или очередь передачи заполнена.", "Сервер не може прийняти ці файли: перевищено ліміт розміру або черга передавання заповнена."},
        New String() {"capacity-file", "file", "-", "The server is busy right now. Try sending the files again later.", "Сервер сейчас занят. Попробуйте отправить файлы позже.", "Сервер зараз зайнятий. Спробуйте надіслати файли пізніше."},
        New String() {"ended", "wire", "-", "The broadcast has ended.", "Трансляция закончилась.", "Трансляція закінчилася."},
        New String() {"refused", "wire", "operator", "The server refused this.", "Сервер отказал в этом.", "Сервер відмовив у цьому."}}

    <Fact>
    Public Sub EveryRowOfTheMessageTablesIsPinnedVerbatimWithItsKindAndStep()
        Assert.Equal(51, MessageRows.Length)
        Dim seen As New HashSet(Of String)()
        For Each row As String() In MessageRows
            Dim code As String = row(0)
            Assert.True(seen.Add(code), "twice in the pinned table: " & code)
            Dim message As ConnectionDiagnosisMessage = ConnectionDiagnosisMessages.OfCode(code)
            Assert.Equal(code, message.Code)
            Assert.Equal(row(1), message.Kind.ToString().ToLowerInvariant())
            Assert.Equal(row(2), If(message.StepValue.HasValue, message.StepValue.Value.IdOf(), "-"))
            Assert.Equal(row(3), ConnectionDiagnosisLocalization.GetMessageText(code, "en"))
            Assert.Equal(row(4), ConnectionDiagnosisLocalization.GetMessageText(code, "ru"))
            Assert.Equal(row(5), ConnectionDiagnosisLocalization.GetMessageText(code, "uk"))
        Next
    End Sub

    ''' <summary>Step id, applies, English, Russian, Ukrainian of the fifteen steps of item CY, in the order of the ladder.</summary>
    Private Shared ReadOnly StepRows As String()() = {
        New String() {"pc-asleep", "any", "Switch on and wake the device that runs the server or the sharing service, and keep it from going to sleep.", "Включите и разбудите устройство, на котором работает сервер или сервис шаринга, и не давайте ему засыпать.", "Увімкніть і розбудіть пристрій, на якому працює сервер або сервіс шарингу, і не давайте йому засинати."},
        New String() {"address-lan", "network", "Check the address, and make sure both devices are on the same Wi-Fi or home network.", "Проверьте адрес и убедитесь, что оба устройства в одной сети Wi-Fi или в одной домашней сети.", "Перевірте адресу й переконайтеся, що обидва пристрої в одній мережі Wi-Fi або в одній домашній мережі."},
        New String() {"guest-network", "network", "Join the main Wi-Fi network, not the router's guest network: in a guest network devices often cannot see each other.", "Подключитесь к основной сети Wi-Fi, а не к гостевой сети роутера: в гостевой сети устройства часто не видят друг друга.", "Підключіться до основної мережі Wi-Fi, а не до гостьової мережі роутера: у гостьовій мережі пристрої часто не бачать одне одного."},
        New String() {"vpn", "any", "Turn the VPN off on this device for a moment and try again.", "Ненадолго выключите VPN на этом устройстве и попробуйте ещё раз.", "На хвилину вимкніть VPN на цьому пристрої й спробуйте ще раз."},
        New String() {"windows-public-network", "network", "On the Windows computer, set this network to private: Windows keeps other devices out of a public network.", "На компьютере с Windows переключите эту сеть на «Частная»: из общедоступной сети Windows не пускает другие устройства.", "На комп'ютері з Windows перемкніть цю мережу на «Приватна»: до загальнодоступної мережі Windows не пускає інші пристрої."},
        New String() {"ip-family", "any", "Try another network, for example mobile data: this network may not support the kind of network address the server uses.", "Попробуйте другую сеть, например мобильный интернет: возможно, эта сеть не поддерживает тот вид сетевого адреса, который использует сервер.", "Спробуйте іншу мережу, наприклад мобільний інтернет: можливо, ця мережа не підтримує той вид мережевої адреси, який використовує сервер."},
        New String() {"server-internet", "internet", "From another network, for example mobile data, check that the server answers from the internet.", "Из другой сети, например через мобильный интернет, проверьте, отвечает ли сервер из интернета.", "З іншої мережі, наприклад через мобільний інтернет, перевірте, чи відповідає сервер з інтернету."},
        New String() {"port-forward", "internet", "In the router's settings, forward the server's port to the computer that runs it.", "В настройках роутера пробросьте порт сервера на компьютер, на котором он работает.", "У налаштуваннях роутера пробросіть порт сервера на комп'ютер, на якому він працює."},
        New String() {"device-clock", "any", "Set the right date and time on this device, or turn on automatic time, and try again.", "Установите на этом устройстве правильные дату и время или включите автоматическую настройку времени и попробуйте ещё раз.", "Встановіть на цьому пристрої правильні дату й час або ввімкніть автоматичне налаштування часу й спробуйте ще раз."},
        New String() {"certificate", "any", "If you did not expect this, do not go on: ask whoever runs the server. If the server was reinstalled, confirm its new fingerprint.", "Если вы этого не ждали, не продолжайте: спросите того, кто управляет сервером. Если сервер переустановили, подтвердите его новый отпечаток.", "Якщо ви цього не чекали, не продовжуйте: запитайте того, хто керує сервером. Якщо сервер перевстановили, підтвердьте його новий відбиток."},
        New String() {"credentials", "any", "Check the login and type the password again. If you used a one-time code, ask for a new one.", "Проверьте логин и введите пароль ещё раз. Если вы вводили одноразовый код, попросите новый.", "Перевірте логін і введіть пароль ще раз. Якщо ви вводили одноразовий код, попросіть новий."},
        New String() {"sign-in-rate", "any", "Wait a few seconds and try again: the server takes about one attempt per second.", "Подождите несколько секунд и попробуйте снова: сервер принимает не больше одной попытки в секунду.", "Зачекайте кілька секунд і спробуйте знову: сервер приймає не більше однієї спроби на секунду."},
        New String() {"invitation", "any", "Check the invitation or ask for a new one: this one may be wrong, already used or withdrawn.", "Проверьте приглашение или попросите новое: это может быть неверным, уже использованным или отозванным.", "Перевірте запрошення або попросіть нове: це може бути неправильним, уже використаним або відкликаним."},
        New String() {"device-removed", "any", "Sign in to the account again to add this device back.", "Войдите в аккаунт заново, чтобы снова добавить это устройство.", "Увійдіть в акаунт знову, щоб додати цей пристрій назад."},
        New String() {"operator", "any", "Ask whoever runs the server: this can be fixed only on the server's side.", "Обратитесь к тому, кто управляет сервером: исправить это можно только на стороне сервера.", "Зверніться до того, хто керує сервером: виправити це можна лише на боці сервера."}}

    <Fact>
    Public Sub EveryStepOfTheLadderIsPinnedVerbatimInItsOrderWithWhereItApplies()
        Dim allSteps As ConnectionDiagnosisStep() = CType([Enum].GetValues(GetType(ConnectionDiagnosisStep)), ConnectionDiagnosisStep())
        Assert.Equal(15, StepRows.Length)
        Assert.Equal(StepRows.Length, allSteps.Length)
        For i As Integer = 0 To StepRows.Length - 1
            Dim row As String() = StepRows(i)
            Dim stepValue As ConnectionDiagnosisStep = allSteps.OrderBy(Function(s) CInt(s)).ElementAt(i)
            Assert.Equal(row(0), stepValue.IdOf())
            Assert.Equal(row(1), stepValue.AppliesOf().ToString().ToLowerInvariant())
            Assert.Equal(row(2), ConnectionDiagnosisLocalization.GetStepText(stepValue, "en"))
            Assert.Equal(row(3), ConnectionDiagnosisLocalization.GetStepText(stepValue, "ru"))
            Assert.Equal(row(4), ConnectionDiagnosisLocalization.GetStepText(stepValue, "uk"))
        Next
    End Sub

    <Fact>
    Public Sub MessageCodesResolveToNonEmptyTextsInAll13Languages()
        Dim codes As String() = {
            "bad-credentials", "bad-credentials-code", "device-revoked", "signed-out", "version-unsupported",
            "tls-required", "id-collision", "capacity", "port-unavailable", "unavailable", "rate-limited",
            "protection-unsupported", "invitation-invalid", "login-taken", "password-policy", "limit-reached",
            "limit-reached-clipboard", "not-permitted", "declined", "timeout", "unsupported",
            "unreachable-server", "unreachable-device", "unanswered", "tls-failed", "certificate-changed", "certificate-not-named",
            "empty-credential", "server-offline", "resource-locked", "clipboard-empty",
            "share-paused", "session-replaced", "e2e-missing", "no-other-device", "e2e-missing-peer", "key-changed", "server-no-e2e", "sealed-failed", "format-unsupported", "settings-not-addressed", "admin-disabled", "ended", "refused"
        }

        For Each code In codes
            Dim resolvedMsg = ConnectionDiagnosisMessages.OfCode(code)
            Assert.NotNull(resolvedMsg)
            Assert.Equal(code, resolvedMsg.Code)

            For Each localeCode In Locales13
                Dim text As String = ConnectionDiagnosisLocalization.GetMessageText(code, localeCode)
                Assert.False(String.IsNullOrWhiteSpace(text), $"Message {code} missing text for locale {localeCode}")
            Next
        Next
    End Sub

    ''' <summary>DEVICE-EXCHANGE item DD: the row has no step, "the text says what will" help, so no language loses its second sentence.</summary>
    <Fact>
    Public Sub SharePausedKeepsBothSentencesInEveryLanguage()
        For Each code As String In Localization.Codes.Concat(Locales13).Distinct()
            Dim text As String = ConnectionDiagnosisLocalization.GetMessageText("share-paused", code)
            Dim ends As Integer = text.Count(Function(c) c = "."c OrElse c = ChrW(&H3002) OrElse c = ChrW(&H964) OrElse c = ChrW(&H6D4))
            Assert.True(ends = 2, "share-paused in " & code & " has " & ends & " sentence ends")
        Next
    End Sub

    ''' <summary>DEVICE-EXCHANGE 1.12 item FB: `e2e-missing-peer` is a local state row (not a wire reason) with the catalog's English,
    ''' Russian and Ukrainian words; each of the other table languages and ar, hi, bn, ur has a sentence of its own, none a copy of the
    ''' English one nor of the `e2e-missing` row of its own language (that row blames this device, this one the other), and no sentence
    ''' carries a placeholder, an ellipsis or a smart double quote. `OfCode` finds it and the wire reason table does not.</summary>
    <Fact>
    Public Sub E2eMissingPeerHasItsOwnSentenceInEveryInterfaceLanguageAndIsNotAWireReason()
        Dim english As String = ConnectionDiagnosisLocalization.GetMessageText("e2e-missing-peer", "en")
        Assert.Equal("The device that has this content cannot send it protected yet, so nothing from it comes through the server.", english)
        For Each code As String In Localization.Codes.Concat(Locales13).Distinct()
            Dim text As String = ConnectionDiagnosisLocalization.GetMessageText("e2e-missing-peer", code)
            Assert.False(String.IsNullOrWhiteSpace(text), "e2e-missing-peer missing for " & code)
            Assert.NotEqual("e2e-missing-peer", text)
            Assert.NotEqual(ConnectionDiagnosisLocalization.GetMessageText("e2e-missing", code), text)
            If code <> "en" Then Assert.NotEqual(english, text)
            Assert.DoesNotContain("{0}", text)
            Assert.DoesNotContain(ChrW(&H201C).ToString(), text)
            Assert.DoesNotContain(ChrW(&H201D).ToString(), text)
            Assert.DoesNotContain("...", text)
        Next
        Assert.Equal(ConnectionDiagnosisKind.State, ConnectionDiagnosisMessages.E2eMissingPeer.Kind)
        Assert.False(ConnectionDiagnosisMessages.E2eMissingPeer.StepValue.HasValue)
        Assert.False(ConnectionDiagnosisMessages.E2eMissingPeer.IsWalked)
        Assert.Same(ConnectionDiagnosisMessages.E2eMissingPeer, ConnectionDiagnosisMessages.OfCode("e2e-missing-peer"))
        ' a local state, not a wire reason (7.10 does not change): a server that sent this word would get the generic refusal
        Assert.Same(ConnectionDiagnosisMessages.Refused, ConnectionDiagnosisMessages.OfWire("e2e-missing-peer"))
        ' the row asks for no update (items DP and CK)
        Assert.DoesNotContain("update", english, StringComparison.OrdinalIgnoreCase)
    End Sub

    ''' <summary>DEVICE-EXCHANGE 1.28 section 52 item HB: `settings-not-addressed` is a local row (not a wire reason) with
    ''' exact EN/RU/UK text from the contract and distinct translations in every shipped UI language.</summary>
    <Fact>
    Public Sub SettingsNotAddressedHasItsOwnSentenceInEveryInterfaceLanguageAndIsNotAWireReason()
        Dim english As String = ConnectionDiagnosisLocalization.GetMessageText("settings-not-addressed", "en")
        Assert.Equal("This device was added after the settings standard was saved, so it cannot open it. Save the settings standard again from a device that already has those settings.", english)
        For Each code As String In Localization.Codes.Concat(Locales13).Distinct()
            Dim text As String = ConnectionDiagnosisLocalization.GetMessageText("settings-not-addressed", code)
            Assert.False(String.IsNullOrWhiteSpace(text), "settings-not-addressed missing for " & code)
            Assert.NotEqual("settings-not-addressed", text)
            If code <> "en" Then Assert.NotEqual(english, text)
            Assert.DoesNotContain("{0}", text)
            Assert.DoesNotContain(ChrW(&H201C).ToString(), text)
            Assert.DoesNotContain(ChrW(&H201D).ToString(), text)
            Assert.DoesNotContain("...", text)
        Next
        Assert.Equal(ConnectionDiagnosisKind.Local, ConnectionDiagnosisMessages.SettingsNotAddressed.Kind)
        Assert.False(ConnectionDiagnosisMessages.SettingsNotAddressed.StepValue.HasValue)
        Assert.False(ConnectionDiagnosisMessages.SettingsNotAddressed.IsWalked)
        Assert.Same(ConnectionDiagnosisMessages.SettingsNotAddressed, ConnectionDiagnosisMessages.OfCode("settings-not-addressed"))
        Assert.Same(ConnectionDiagnosisMessages.Refused, ConnectionDiagnosisMessages.OfWire("settings-not-addressed"))
    End Sub

    ''' <summary>DEVICE-EXCHANGE 1.41 section 65 item IL (FMSWIN-0981): `session-replaced` is a canonical Kind: state row
    ''' (not a wire refusal reason) with verbatim EN/RU/UK text, distinct translations across all 13 shipped UI languages,
    ''' no update prompt (item CK), and no smart quotes or placeholders.</summary>
    <Fact>
    Public Sub SessionReplacedHasItsOwnSentenceInEveryInterfaceLanguageAndIsNotAWireReason()
        Dim english As String = ConnectionDiagnosisLocalization.GetMessageText("session-replaced", "en")
        Assert.Equal("This device is connected from another copy of the program. Close the other copy to restore the connection here.", english)
        For Each code As String In Localization.Codes.Concat(Locales13).Distinct()
            Dim text As String = ConnectionDiagnosisLocalization.GetMessageText("session-replaced", code)
            Assert.False(String.IsNullOrWhiteSpace(text), "session-replaced missing for " & code)
            Assert.NotEqual("session-replaced", text)
            If code <> "en" Then Assert.NotEqual(english, text)
            Assert.DoesNotContain("{0}", text)
            Assert.DoesNotContain(ChrW(&H201C).ToString(), text)
            Assert.DoesNotContain(ChrW(&H201D).ToString(), text)
            Assert.DoesNotContain("...", text)
        Next
        Assert.Equal(ConnectionDiagnosisKind.State, ConnectionDiagnosisMessages.SessionReplaced.Kind)
        Assert.False(ConnectionDiagnosisMessages.SessionReplaced.StepValue.HasValue)
        Assert.False(ConnectionDiagnosisMessages.SessionReplaced.IsWalked)
        Assert.Same(ConnectionDiagnosisMessages.SessionReplaced, ConnectionDiagnosisMessages.OfCode("session-replaced"))
        Assert.Same(ConnectionDiagnosisMessages.Refused, ConnectionDiagnosisMessages.OfWire("session-replaced"))
        Assert.DoesNotContain("update", english, StringComparison.OrdinalIgnoreCase)
    End Sub

    ''' <summary>DEVICE-EXCHANGE 1.3 amendment of 2026-10-17 (named by LIVE-BROADCAST 1.1): the one `format-unsupported` sentence, in the
    ''' language the program shows. English, Russian and Ukrainian are the catalog's words (pinned above); every other table language and
    ''' the four interface languages the table does not carry (ar, hi, bn, ur) have a sentence of their own, none a copy of the English one,
    ''' and none asks for an update.</summary>
    <Fact>
    Public Sub FormatUnsupportedReadsInEveryInterfaceLanguageAndTheTableLanguagesWithoutAnUpdateDemand()
        Dim english As String = ConnectionDiagnosisLocalization.GetMessageText("format-unsupported", "en")
        Assert.Equal("This format is newer than this program supports. Nothing was imported. Use a compatible program.", english)
        Dim saved As String = Localization.CurrentCode
        Dim savedHost As IExchangeHost = ExchangeHost.Current
        Try
            ExchangeHost.Current = New TestLanguageHost()
            For Each code As String In Localization.Codes
                Localization.CurrentCode = code
                Dim text As String = ConnectionDiagnosisLocalization.FormatUnsupportedText()
                Assert.Equal(ConnectionDiagnosisLocalization.GetMessageText("format-unsupported", code), text)
                Assert.False(String.IsNullOrWhiteSpace(text), "format-unsupported missing for interface language " & code)
                Assert.NotEqual("format-unsupported", text)
                If code <> "en" Then Assert.NotEqual(english, text)
            Next
        Finally
            ExchangeHost.Current = savedHost
            Localization.CurrentCode = saved
        End Try
        For Each code As String In Locales13
            Dim text As String = ConnectionDiagnosisLocalization.GetMessageText("format-unsupported", code)
            If code <> "en" Then Assert.NotEqual(english, text)
            ' three sentences, no placeholder, no ellipsis, no smart double quote (house text style)
            Assert.DoesNotContain("{0}", text)
            Assert.DoesNotContain(ChrW(&H201C).ToString(), text)
            Assert.DoesNotContain(ChrW(&H201D).ToString(), text)
            Assert.DoesNotContain("...", text)
        Next
        ' the wire reason `version-unsupported` keeps its own row and asks for no update either
        Assert.NotEqual(english, ConnectionDiagnosisLocalization.GetMessageText("version-unsupported", "en"))
        Assert.Equal(ConnectionDiagnosisKind.Local, ConnectionDiagnosisMessages.FormatUnsupported.Kind)
        Assert.False(ConnectionDiagnosisMessages.FormatUnsupported.StepValue.HasValue)
        Assert.Same(ConnectionDiagnosisMessages.FormatUnsupported, ConnectionDiagnosisMessages.OfCode("format-unsupported"))
        ' the four interface languages the table used to lack now carry their own rows, not English
        Assert.NotEqual(ConnectionDiagnosisLocalization.GetMessageText("bad-credentials", "en"), ConnectionDiagnosisLocalization.GetMessageText("bad-credentials", "ar"))
        Assert.NotEqual(ConnectionDiagnosisLocalization.GetStepText(ConnectionDiagnosisStep.PcAsleep, "en"), ConnectionDiagnosisLocalization.GetStepText(ConnectionDiagnosisStep.PcAsleep, "hi"))
        ' a code the program does not ship still reads English
        Assert.Equal(ConnectionDiagnosisLocalization.GetMessageText("bad-credentials", "en"), ConnectionDiagnosisLocalization.GetMessageText("bad-credentials", "xx"))
    End Sub

    ''' <summary>L0278 T-1 (G-3, dated exception E-278-2): the wire reason <c>admin-disabled</c> has its own row (kind wire, step none) in
    ''' every column of the table - the thirteen CZ languages and ar, hi, bn, ur - none a copy of the English sentence, no placeholder,
    ''' no ellipsis and no smart double quote (house text style).</summary>
    <Fact>
    Public Sub AdminDisabledIsItsOwnWireRowAndReadsInEveryColumn()
        Dim english As String = ConnectionDiagnosisLocalization.GetMessageText("admin-disabled", "en")
        Assert.Equal("Remote administration is turned off on this server. Turn it on in the server's settings, on the server machine.", english)
        Assert.Same(ConnectionDiagnosisMessages.AdminDisabled, ConnectionDiagnosisMessages.OfCode("admin-disabled"))
        Assert.Same(ConnectionDiagnosisMessages.AdminDisabled, ConnectionDiagnosisMessages.OfWire(ExchangeRefusals.WireName(ExchangeRefusal.AdminDisabled)))
        Assert.Equal(ConnectionDiagnosisKind.Wire, ConnectionDiagnosisMessages.AdminDisabled.Kind)
        Assert.False(ConnectionDiagnosisMessages.AdminDisabled.StepValue.HasValue)
        Dim columns As String() = {"en", "ru", "uk", "de", "es", "fr", "it", "ja", "ko", "pl", "pt", "tr", "zh", "ar", "hi", "bn", "ur"}
        For Each code As String In columns
            Dim text As String = ConnectionDiagnosisLocalization.GetMessageText("admin-disabled", code)
            Assert.False(String.IsNullOrWhiteSpace(text), "admin-disabled missing for " & code)
            If code <> "en" Then Assert.NotEqual(english, text)
            Assert.DoesNotContain("{0}", text)
            Assert.DoesNotContain(ChrW(&H201C).ToString(), text)
            Assert.DoesNotContain(ChrW(&H201D).ToString(), text)
            Assert.DoesNotContain("...", text)
        Next
    End Sub

    <Fact>
    Public Sub CurrentLocaleFollowsTheProgramLanguageNotTheWindowsCulture()
        Dim savedCode As String = Localization.CurrentCode
        Dim savedCulture As CultureInfo = CultureInfo.CurrentUICulture
        Dim savedHost As IExchangeHost = ExchangeHost.Current
        Try
            CultureInfo.CurrentUICulture = New CultureInfo("ru-RU")
            ExchangeHost.Current = New TestLanguageHost()
            Localization.CurrentCode = "de"
            Assert.Equal("de", ConnectionDiagnosisLocalization.CurrentLocale())
            Localization.CurrentCode = "ar"
            Assert.Equal("ar", ConnectionDiagnosisLocalization.CurrentLocale())
            Assert.Equal(ConnectionDiagnosisLocalization.GetStepText(ConnectionDiagnosisStep.PcAsleep, "ar"), ConnectionDiagnosisLocalization.GetStepText(ConnectionDiagnosisStep.PcAsleep))
        Finally
            ExchangeHost.Current = savedHost
            Localization.CurrentCode = savedCode
            CultureInfo.CurrentUICulture = savedCulture
        End Try
    End Sub

    <Fact>
    Public Sub WindowsSettingsUriMappedCorrectly()
        Assert.Equal("ms-settings:network-status", ConnectionDiagnosisStep.WindowsPublicNetwork.WindowsSettingsUriOf())
        Assert.Equal("ms-settings:dateandtime", ConnectionDiagnosisStep.DeviceClock.WindowsSettingsUriOf())
        Assert.Null(ConnectionDiagnosisStep.PcAsleep.WindowsSettingsUriOf())
        Assert.Null(ConnectionDiagnosisStep.Operator.WindowsSettingsUriOf())
    End Sub

    <Fact>
    Public Sub RouteClassificationCategorizesRfc1918AndLanAsNetwork()
        Assert.Equal(ConnectionDiagnosisApplies.Network, ConnectionDiagnosisEngine.RouteOf("192.168.1.5"))
        Assert.Equal(ConnectionDiagnosisApplies.Network, ConnectionDiagnosisEngine.RouteOf("10.0.0.1"))
        Assert.Equal(ConnectionDiagnosisApplies.Network, ConnectionDiagnosisEngine.RouteOf("172.16.0.10"))
        Assert.Equal(ConnectionDiagnosisApplies.Network, ConnectionDiagnosisEngine.RouteOf("myhost.local"))
        Assert.Equal(ConnectionDiagnosisApplies.Network, ConnectionDiagnosisEngine.RouteOf("phone.lan"))
        Assert.Equal(ConnectionDiagnosisApplies.Network, ConnectionDiagnosisEngine.RouteOf("home.home"))
        Assert.Equal(ConnectionDiagnosisApplies.Network, ConnectionDiagnosisEngine.RouteOf("::1"))
        Assert.Equal(ConnectionDiagnosisApplies.Network, ConnectionDiagnosisEngine.RouteOf("fe80::1"))

        Assert.Equal(ConnectionDiagnosisApplies.Internet, ConnectionDiagnosisEngine.RouteOf("8.8.8.8"))
        Assert.Equal(ConnectionDiagnosisApplies.Internet, ConnectionDiagnosisEngine.RouteOf("example.com"))
        Assert.Equal(ConnectionDiagnosisApplies.Internet, ConnectionDiagnosisEngine.RouteOf("share.mydomain.org"))
    End Sub

    <Fact>
    Public Sub EndedRowMatchesContractDY()
        Dim msg As ConnectionDiagnosisMessage = ConnectionDiagnosisMessages.OfCode("ended")
        Assert.Same(ConnectionDiagnosisMessages.Ended, msg)
        Assert.Same(ConnectionDiagnosisMessages.Ended, ConnectionDiagnosisMessages.OfWire("ended"))
        Assert.Equal("ended", msg.Code)
        Assert.Equal(ConnectionDiagnosisKind.Wire, msg.Kind)
        Assert.False(msg.StepValue.HasValue)
        Assert.False(msg.IsWalked)

        Dim columns As String() = {"en", "ru", "uk", "de", "es", "fr", "it", "ja", "ko", "pl", "pt", "tr", "zh", "ar", "hi", "bn", "ur"}
        Dim english As String = ConnectionDiagnosisLocalization.GetMessageText("ended", "en")
        Assert.Equal("The broadcast has ended.", english)
        For Each code As String In columns
            Dim text As String = ConnectionDiagnosisLocalization.GetMessageText("ended", code)
            Assert.False(String.IsNullOrWhiteSpace(text), "ended missing for " & code)
            Assert.NotEqual("ended", text)
            If code <> "en" Then Assert.NotEqual(english, text)
            Assert.DoesNotContain("{0}", text)
            Assert.DoesNotContain(ChrW(&H201C).ToString(), text)
            Assert.DoesNotContain(ChrW(&H201D).ToString(), text)
            Assert.DoesNotContain("...", text)
        Next
    End Sub

    <Fact>
    Public Sub RouteOfAndFamilyOfHandleTrailingDotAndIpv4MappedIpv6()
        Assert.Equal(ConnectionDiagnosisApplies.Network, ConnectionDiagnosisEngine.RouteOf("studio."))
        Assert.Equal(ConnectionDiagnosisApplies.Network, ConnectionDiagnosisEngine.RouteOf("nas.local."))
        Assert.Equal(ConnectionDiagnosisApplies.Network, ConnectionDiagnosisEngine.RouteOf("192.168.1.1."))
        Assert.Equal(ConnectionDiagnosisApplies.Network, ConnectionDiagnosisEngine.RouteOf("::ffff:192.168.1.5"))
        Assert.Equal(ConnectionDiagnosisApplies.Network, ConnectionDiagnosisEngine.RouteOf("[::ffff:192.168.1.5]."))
        Assert.Equal(ConnectionDiagnosisApplies.Network, ConnectionDiagnosisEngine.RouteOf("::ffff:127.0.0.1"))
        Assert.Equal(ConnectionDiagnosisApplies.Internet, ConnectionDiagnosisEngine.RouteOf("::ffff:8.8.8.8"))

        Assert.Equal(Of AddressFamily?)(AddressFamily.InterNetwork, ConnectionDiagnosisEngine.FamilyOf("192.168.1.1."))
        Assert.Equal(Of AddressFamily?)(AddressFamily.InterNetworkV6, ConnectionDiagnosisEngine.FamilyOf("[::1]."))
        Assert.Null(ConnectionDiagnosisEngine.FamilyOf("studio."))
    End Sub

    <Fact>
    Public Sub ApplicableStepsRespectsIncludeInvitationStep()
        Dim withInvite As List(Of ConnectionDiagnosisStep) = ConnectionDiagnosisEngine.ApplicableSteps(
            ConnectionDiagnosisMessages.UnreachableServer, ConnectionDiagnosisTarget.Server, ConnectionDiagnosisApplies.Network)
        Assert.Contains(ConnectionDiagnosisStep.Invitation, withInvite)

        Dim withoutInvite As List(Of ConnectionDiagnosisStep) = ConnectionDiagnosisEngine.ApplicableSteps(
            ConnectionDiagnosisMessages.UnreachableServer, ConnectionDiagnosisTarget.Server, ConnectionDiagnosisApplies.Network, includeInvitationStep:=False)
        Assert.DoesNotContain(ConnectionDiagnosisStep.Invitation, withoutInvite)
        Assert.Equal(withInvite.Count - 1, withoutInvite.Count)
    End Sub

    <Fact>
    Public Async Function DiagnoseAsyncSkipsProbeOnNonWalkedWireRefusals() As Task
        Dim probes As New MockProbeProvider(New Dictionary(Of ConnectionDiagnosisStep, ProbeOutcome) From {
            {ConnectionDiagnosisStep.Credentials, ProbeOutcome.CouldNotCheck},
            {ConnectionDiagnosisStep.Operator, ProbeOutcome.Passed}
        })
        Dim engine As New ConnectionDiagnosisEngine(probes)

        Dim signedOut As ConnectionDiagnosisResult = Await engine.DiagnoseAsync(
            New ConnectionDiagnosisContext("192.168.1.50", 443, ConnectionDiagnosisTarget.Server, ConnectionDiagnosisMessages.SignedOut),
            CancellationToken.None)
        Assert.Empty(probes.ExecutedSteps)
        Assert.Equal(ConnectionDiagnosisStep.Credentials, signedOut.FirstFailedStep)
        Assert.Equal("msg=signed-out;target=server;route=network;fail=credentials;walk=credentials:failed", signedOut.ToRedactedDiagnosticString())

        Dim refused As ConnectionDiagnosisResult = Await engine.DiagnoseAsync(
            New ConnectionDiagnosisContext("192.168.1.50", 443, ConnectionDiagnosisTarget.Server, ConnectionDiagnosisMessages.Refused),
            CancellationToken.None)
        Assert.Empty(probes.ExecutedSteps)
        Assert.Equal(ConnectionDiagnosisStep.Operator, refused.FirstFailedStep)
        Assert.Equal("msg=refused;target=server;route=network;fail=operator;walk=operator:failed", refused.ToRedactedDiagnosticString())

        Dim ended As ConnectionDiagnosisResult = Await engine.DiagnoseAsync(
            New ConnectionDiagnosisContext("192.168.1.50", 443, ConnectionDiagnosisTarget.Server, ConnectionDiagnosisMessages.Ended),
            CancellationToken.None)
        Assert.Empty(probes.ExecutedSteps)
        Assert.Null(ended.FirstFailedStep)
        Assert.Equal("msg=ended;target=server;route=network;fail=none;walk=", ended.ToRedactedDiagnosticString())
    End Function

    <Fact>
    Public Async Function DefaultProbesCertificateCredentialsVpnLocalAddressAndSubnet() As Task
        Dim provider As New DefaultConnectionDiagnosisProbeProvider()

        Dim certCtx As New ConnectionDiagnosisContext("192.168.1.50", 443, ConnectionDiagnosisTarget.Server, ConnectionDiagnosisMessages.CertificateChanged) With {
            .PlatformValid = Nothing
        }
        Assert.Equal(ProbeOutcome.CouldNotCheck, Await provider.ProbeAsync(ConnectionDiagnosisStep.Certificate, certCtx, CancellationToken.None))
        certCtx.PlatformValid = False
        Assert.Equal(ProbeOutcome.Failed, Await provider.ProbeAsync(ConnectionDiagnosisStep.Certificate, certCtx, CancellationToken.None))
        certCtx.PlatformValid = True
        Assert.Equal(ProbeOutcome.Passed, Await provider.ProbeAsync(ConnectionDiagnosisStep.Certificate, certCtx, CancellationToken.None))

        Dim signedOutCtx As New ConnectionDiagnosisContext("192.168.1.50", 443, ConnectionDiagnosisTarget.Server, ConnectionDiagnosisMessages.SignedOut)
        Assert.Equal(ProbeOutcome.Failed, Await provider.ProbeAsync(ConnectionDiagnosisStep.Credentials, signedOutCtx, CancellationToken.None))

        Assert.False(DefaultConnectionDiagnosisProbeProvider.IsVpnAdapter(NetworkInterfaceType.Tunnel, "Teredo Tunneling Pseudo-Interface", "Teredo Tunneling Pseudo-Interface"))
        Assert.False(DefaultConnectionDiagnosisProbeProvider.IsVpnAdapter(NetworkInterfaceType.Tunnel, "isatap.{1234}", "Microsoft ISATAP Adapter"))
        Assert.False(DefaultConnectionDiagnosisProbeProvider.IsVpnAdapter(NetworkInterfaceType.Tunnel, "6to4", "Microsoft 6to4 Adapter"))
        Assert.False(DefaultConnectionDiagnosisProbeProvider.IsVpnAdapter(NetworkInterfaceType.Ethernet, "Ethernet", "Realtek PCIe GbE Family Controller"))
        Assert.False(DefaultConnectionDiagnosisProbeProvider.IsVpnAdapter(NetworkInterfaceType.Unknown, "My Tunnel", "Generic Tunneling Interface"))
        Assert.True(DefaultConnectionDiagnosisProbeProvider.IsVpnAdapter(NetworkInterfaceType.Ppp, "Corp", "WAN Miniport (IKEv2)"))
        Assert.True(DefaultConnectionDiagnosisProbeProvider.IsVpnAdapter(NetworkInterfaceType.Unknown, "WireGuard", "WireGuard Tunnel"))
        Assert.True(DefaultConnectionDiagnosisProbeProvider.IsVpnAdapter(NetworkInterfaceType.Unknown, "Tailscale", "Tailscale Tunnel"))
        Assert.True(DefaultConnectionDiagnosisProbeProvider.IsVpnAdapter(NetworkInterfaceType.Unknown, "tun0", "Userspace Interface"))
        Assert.True(DefaultConnectionDiagnosisProbeProvider.IsVpnAdapter(NetworkInterfaceType.Unknown, "utun2", "Tunnel"))
        Assert.True(DefaultConnectionDiagnosisProbeProvider.IsVpnAdapter(NetworkInterfaceType.Ethernet, "OpenVPN", "TAP-Windows Adapter V9"))

        Assert.False(DefaultConnectionDiagnosisProbeProvider.IsUsableLocalAddress(IPAddress.Parse("127.0.0.1")))
        Assert.False(DefaultConnectionDiagnosisProbeProvider.IsUsableLocalAddress(IPAddress.Parse("::1")))
        Assert.False(DefaultConnectionDiagnosisProbeProvider.IsUsableLocalAddress(IPAddress.Parse("0.0.0.0")))
        Assert.False(DefaultConnectionDiagnosisProbeProvider.IsUsableLocalAddress(IPAddress.Parse("::")))
        Assert.False(DefaultConnectionDiagnosisProbeProvider.IsUsableLocalAddress(IPAddress.Parse("169.254.12.34")))
        Assert.False(DefaultConnectionDiagnosisProbeProvider.IsUsableLocalAddress(IPAddress.Parse("fe80::1")))
        Assert.True(DefaultConnectionDiagnosisProbeProvider.IsUsableLocalAddress(IPAddress.Parse("192.168.1.25")))
        Assert.True(DefaultConnectionDiagnosisProbeProvider.IsUsableLocalAddress(IPAddress.Parse("2001:db8::1")))

        Dim locals As New List(Of Tuple(Of IPAddress, IPAddress)) From {
            Tuple.Create(IPAddress.Parse("192.168.1.25"), IPAddress.Parse("255.255.255.0"))
        }
        Assert.Equal(Of Boolean?)(True, DefaultConnectionDiagnosisProbeProvider.IsOnAnyLocalIpv4Subnet(IPAddress.Parse("192.168.1.50"), locals))
        Assert.Equal(Of Boolean?)(True, DefaultConnectionDiagnosisProbeProvider.IsOnAnyLocalIpv4Subnet(IPAddress.Parse("::ffff:192.168.1.50"), locals))
        Assert.Equal(Of Boolean?)(False, DefaultConnectionDiagnosisProbeProvider.IsOnAnyLocalIpv4Subnet(IPAddress.Parse("192.168.2.50"), locals))
        Assert.Null(DefaultConnectionDiagnosisProbeProvider.IsOnAnyLocalIpv4Subnet(IPAddress.Parse("8.8.8.8"), locals))
        Assert.Null(DefaultConnectionDiagnosisProbeProvider.IsOnAnyLocalIpv4Subnet(IPAddress.Parse("192.168.2.50"), New List(Of Tuple(Of IPAddress, IPAddress))()))
    End Function

    Private Class MockProbeProvider
        Implements IConnectionDiagnosisProbeProvider

        Public ReadOnly Outcomes As New Dictionary(Of ConnectionDiagnosisStep, ProbeOutcome)
        Public ReadOnly ExecutedSteps As New List(Of ConnectionDiagnosisStep)

        Public Sub New(configuredOutcomes As Dictionary(Of ConnectionDiagnosisStep, ProbeOutcome))
            If configuredOutcomes IsNot Nothing Then
                For Each kvp In configuredOutcomes
                    Outcomes(kvp.Key) = kvp.Value
                Next
            End If
        End Sub

        Public Function ProbeAsync(stepVal As ConnectionDiagnosisStep, context As ConnectionDiagnosisContext, ct As CancellationToken) As Task(Of ProbeOutcome) Implements IConnectionDiagnosisProbeProvider.ProbeAsync
            ExecutedSteps.Add(stepVal)
            Dim outcome As ProbeOutcome = ProbeOutcome.Passed
            If Outcomes.TryGetValue(stepVal, outcome) Then
                Return Task.FromResult(outcome)
            End If
            Return Task.FromResult(ProbeOutcome.Passed)
        End Function
    End Class

    <Fact>
    Public Async Function LadderStopsAtFirstFailedStep() As Task
        Dim mockOutcomes As New Dictionary(Of ConnectionDiagnosisStep, ProbeOutcome) From {
            {ConnectionDiagnosisStep.PcAsleep, ProbeOutcome.Passed},
            {ConnectionDiagnosisStep.AddressLan, ProbeOutcome.Passed},
            {ConnectionDiagnosisStep.GuestNetwork, ProbeOutcome.Passed},
            {ConnectionDiagnosisStep.Vpn, ProbeOutcome.Failed},
            {ConnectionDiagnosisStep.WindowsPublicNetwork, ProbeOutcome.Passed}
        }
        Dim mockProbes As New MockProbeProvider(mockOutcomes)
        Dim engine As New ConnectionDiagnosisEngine(mockProbes)

        Dim ctx As New ConnectionDiagnosisContext("192.168.1.50", 22, ConnectionDiagnosisTarget.Server, ConnectionDiagnosisMessages.UnreachableServer)
        Dim result As ConnectionDiagnosisResult = Await engine.DiagnoseAsync(ctx, CancellationToken.None)

        Assert.Equal(ConnectionDiagnosisStep.Vpn, result.FirstFailedStep)
        Assert.Equal(4, mockProbes.ExecutedSteps.Count)
        Assert.Contains(ConnectionDiagnosisStep.Vpn, mockProbes.ExecutedSteps)
        Assert.DoesNotContain(ConnectionDiagnosisStep.WindowsPublicNetwork, mockProbes.ExecutedSteps)
        Assert.Equal(New ConnectionDiagnosisStep() {
            ConnectionDiagnosisStep.PcAsleep,
            ConnectionDiagnosisStep.AddressLan,
            ConnectionDiagnosisStep.GuestNetwork,
            ConnectionDiagnosisStep.Vpn
        }, result.WalkedSteps.ToArray())
        Assert.Equal(New ConnectionDiagnosisStep() {ConnectionDiagnosisStep.Vpn}, result.RelevantSteps().ToArray())
    End Function

    <Fact>
    Public Async Function LadderContinuesWhenProbeReturnsCouldNotCheck() As Task
        Dim mockOutcomes As New Dictionary(Of ConnectionDiagnosisStep, ProbeOutcome) From {
            {ConnectionDiagnosisStep.PcAsleep, ProbeOutcome.CouldNotCheck},
            {ConnectionDiagnosisStep.AddressLan, ProbeOutcome.Passed},
            {ConnectionDiagnosisStep.GuestNetwork, ProbeOutcome.CouldNotCheck},
            {ConnectionDiagnosisStep.Vpn, ProbeOutcome.Passed},
            {ConnectionDiagnosisStep.WindowsPublicNetwork, ProbeOutcome.Failed}
        }
        Dim mockProbes As New MockProbeProvider(mockOutcomes)
        Dim engine As New ConnectionDiagnosisEngine(mockProbes)

        Dim ctx As New ConnectionDiagnosisContext("192.168.1.50", 22, ConnectionDiagnosisTarget.Server, ConnectionDiagnosisMessages.UnreachableServer)
        Dim result As ConnectionDiagnosisResult = Await engine.DiagnoseAsync(ctx, CancellationToken.None)

        Assert.Equal(ConnectionDiagnosisStep.WindowsPublicNetwork, result.FirstFailedStep)
        Assert.Equal(5, mockProbes.ExecutedSteps.Count)
        Assert.Equal(ProbeOutcome.CouldNotCheck, result.StepOutcomes(ConnectionDiagnosisStep.PcAsleep))
        Assert.Equal(ProbeOutcome.CouldNotCheck, result.StepOutcomes(ConnectionDiagnosisStep.GuestNetwork))
        Assert.Equal(ProbeOutcome.Failed, result.StepOutcomes(ConnectionDiagnosisStep.WindowsPublicNetwork))
        Assert.Equal(5, result.WalkedSteps.Count)
        Assert.Equal(ConnectionDiagnosisStep.WindowsPublicNetwork, result.WalkedSteps.Last())
        Assert.Equal(New ConnectionDiagnosisStep() {ConnectionDiagnosisStep.WindowsPublicNetwork}, result.RelevantSteps().ToArray())
    End Function

    <Fact>
    Public Async Function ReachabilityInconclusiveTrimsWalkedStepsAndNeverMarksPassedStepFailed() As Task
        Dim mockOutcomes As New Dictionary(Of ConnectionDiagnosisStep, ProbeOutcome) From {
            {ConnectionDiagnosisStep.PcAsleep, ProbeOutcome.Passed},
            {ConnectionDiagnosisStep.AddressLan, ProbeOutcome.Passed},
            {ConnectionDiagnosisStep.GuestNetwork, ProbeOutcome.CouldNotCheck},
            {ConnectionDiagnosisStep.Vpn, ProbeOutcome.Passed},
            {ConnectionDiagnosisStep.WindowsPublicNetwork, ProbeOutcome.Passed},
            {ConnectionDiagnosisStep.IpFamily, ProbeOutcome.Passed},
            {ConnectionDiagnosisStep.DeviceClock, ProbeOutcome.Passed},
            {ConnectionDiagnosisStep.Certificate, ProbeOutcome.Passed},
            {ConnectionDiagnosisStep.Credentials, ProbeOutcome.CouldNotCheck},
            {ConnectionDiagnosisStep.SignInRate, ProbeOutcome.CouldNotCheck},
            {ConnectionDiagnosisStep.Invitation, ProbeOutcome.CouldNotCheck},
            {ConnectionDiagnosisStep.DeviceRemoved, ProbeOutcome.CouldNotCheck},
            {ConnectionDiagnosisStep.Operator, ProbeOutcome.CouldNotCheck}
        }
        Dim mockProbes As New MockProbeProvider(mockOutcomes)
        Dim engine As New ConnectionDiagnosisEngine(mockProbes)

        Dim secretHost As String = "192.168.1.188"
        Dim ctx As New ConnectionDiagnosisContext(secretHost, 2222, ConnectionDiagnosisTarget.Server, ConnectionDiagnosisMessages.UnreachableServer)
        Dim result As ConnectionDiagnosisResult = Await engine.DiagnoseAsync(ctx, CancellationToken.None)

        Assert.Equal(13, mockProbes.ExecutedSteps.Count)
        Assert.Null(result.FirstFailedStep)
        Assert.Null(result.ConfirmedFailedStep())
        Assert.Equal(New ConnectionDiagnosisStep() {
            ConnectionDiagnosisStep.PcAsleep,
            ConnectionDiagnosisStep.AddressLan,
            ConnectionDiagnosisStep.GuestNetwork
        }, result.WalkedSteps.ToArray())
        Assert.Equal(New ConnectionDiagnosisStep() {ConnectionDiagnosisStep.GuestNetwork}, result.RelevantSteps().ToArray())
        Assert.DoesNotContain(ConnectionDiagnosisStep.Credentials, result.WalkedSteps)
        Assert.DoesNotContain(ConnectionDiagnosisStep.SignInRate, result.WalkedSteps)
        Assert.DoesNotContain(ConnectionDiagnosisStep.Invitation, result.WalkedSteps)
        Assert.DoesNotContain(ConnectionDiagnosisStep.DeviceRemoved, result.WalkedSteps)
        Assert.DoesNotContain(ConnectionDiagnosisStep.DeviceClock, result.WalkedSteps)
        Assert.DoesNotContain(ConnectionDiagnosisStep.Operator, result.WalkedSteps)

        Dim diagnosticText As String = result.ToRedactedDiagnosticString()
        Assert.Equal("msg=unreachable-server;target=server;route=network;fail=none;walk=pc-asleep:passed,address-lan:passed,guest-network:couldnotcheck", diagnosticText)
        Assert.DoesNotContain("fail=pc-asleep", diagnosticText)
        Assert.DoesNotContain(secretHost, diagnosticText)
        Assert.DoesNotContain("2222", diagnosticText)
    End Function

    <Fact>
    Public Async Function ReachabilityAllPassedEmitsFailNoneAndNoAdviceWall() As Task
        Dim mockProbes As New MockProbeProvider(New Dictionary(Of ConnectionDiagnosisStep, ProbeOutcome)())
        Dim engine As New ConnectionDiagnosisEngine(mockProbes)

        Dim ctx As New ConnectionDiagnosisContext("192.168.1.50", 22, ConnectionDiagnosisTarget.Server, ConnectionDiagnosisMessages.UnreachableServer)
        Dim result As ConnectionDiagnosisResult = Await engine.DiagnoseAsync(ctx, CancellationToken.None)

        Assert.Null(result.FirstFailedStep)
        Assert.Null(result.ConfirmedFailedStep())
        Assert.Empty(result.RelevantSteps())
        Dim diagnosticText As String = result.ToRedactedDiagnosticString()
        Assert.Contains(";fail=none;walk=pc-asleep:passed", diagnosticText)
        Assert.DoesNotContain("fail=pc-asleep", diagnosticText)
    End Function

    <Fact>
    Public Async Function InternetReachabilityInconclusiveStopsAtPortForwardWithoutAccountSteps() As Task
        Dim mockOutcomes As New Dictionary(Of ConnectionDiagnosisStep, ProbeOutcome) From {
            {ConnectionDiagnosisStep.PcAsleep, ProbeOutcome.Passed},
            {ConnectionDiagnosisStep.Vpn, ProbeOutcome.Passed},
            {ConnectionDiagnosisStep.IpFamily, ProbeOutcome.Passed},
            {ConnectionDiagnosisStep.ServerInternet, ProbeOutcome.Passed},
            {ConnectionDiagnosisStep.PortForward, ProbeOutcome.CouldNotCheck},
            {ConnectionDiagnosisStep.DeviceClock, ProbeOutcome.Passed},
            {ConnectionDiagnosisStep.Certificate, ProbeOutcome.Passed},
            {ConnectionDiagnosisStep.Credentials, ProbeOutcome.CouldNotCheck},
            {ConnectionDiagnosisStep.SignInRate, ProbeOutcome.CouldNotCheck},
            {ConnectionDiagnosisStep.Invitation, ProbeOutcome.CouldNotCheck},
            {ConnectionDiagnosisStep.DeviceRemoved, ProbeOutcome.CouldNotCheck},
            {ConnectionDiagnosisStep.Operator, ProbeOutcome.CouldNotCheck}
        }
        Dim mockProbes As New MockProbeProvider(mockOutcomes)
        Dim engine As New ConnectionDiagnosisEngine(mockProbes)

        Dim secretHost As String = "203.0.113.10"
        Dim ctx As New ConnectionDiagnosisContext(secretHost, 8443, ConnectionDiagnosisTarget.Server, ConnectionDiagnosisMessages.UnreachableServer)
        Dim result As ConnectionDiagnosisResult = Await engine.DiagnoseAsync(ctx, CancellationToken.None)

        Assert.Null(result.FirstFailedStep)
        Assert.Equal(New ConnectionDiagnosisStep() {
            ConnectionDiagnosisStep.PcAsleep,
            ConnectionDiagnosisStep.Vpn,
            ConnectionDiagnosisStep.IpFamily,
            ConnectionDiagnosisStep.ServerInternet,
            ConnectionDiagnosisStep.PortForward
        }, result.WalkedSteps.ToArray())
        Assert.Equal(New ConnectionDiagnosisStep() {ConnectionDiagnosisStep.PortForward}, result.RelevantSteps().ToArray())
        Dim diagnosticText As String = result.ToRedactedDiagnosticString()
        Assert.Equal("msg=unreachable-server;target=server;route=internet;fail=none;walk=pc-asleep:passed,vpn:passed,ip-family:passed,server-internet:passed,port-forward:couldnotcheck", diagnosticText)
        Assert.DoesNotContain(secretHost, diagnosticText)
        Assert.DoesNotContain("8443", diagnosticText)
    End Function

    <Fact>
    Public Async Function NonWalkedMessageReflectsActualProbeOutcomeWithoutContradiction() As Task
        Dim certProbes As New MockProbeProvider(New Dictionary(Of ConnectionDiagnosisStep, ProbeOutcome) From {
            {ConnectionDiagnosisStep.Certificate, ProbeOutcome.Passed}
        })
        Dim certResult As ConnectionDiagnosisResult = Await New ConnectionDiagnosisEngine(certProbes).DiagnoseAsync(
            New ConnectionDiagnosisContext("192.168.1.50", 443, ConnectionDiagnosisTarget.Server, ConnectionDiagnosisMessages.CertificateChanged),
            CancellationToken.None)
        Assert.Null(certResult.FirstFailedStep)
        Assert.Equal("msg=certificate-changed;target=server;route=network;fail=none;walk=certificate:passed", certResult.ToRedactedDiagnosticString())
        Assert.Equal(New ConnectionDiagnosisStep() {ConnectionDiagnosisStep.Certificate}, certResult.RelevantSteps().ToArray())

        Dim authProbes As New MockProbeProvider(New Dictionary(Of ConnectionDiagnosisStep, ProbeOutcome) From {
            {ConnectionDiagnosisStep.Credentials, ProbeOutcome.Failed}
        })
        Dim authResult As ConnectionDiagnosisResult = Await New ConnectionDiagnosisEngine(authProbes).DiagnoseAsync(
            New ConnectionDiagnosisContext("192.168.1.50", 443, ConnectionDiagnosisTarget.Server, ConnectionDiagnosisMessages.BadCredentials),
            CancellationToken.None)
        Assert.Equal(ConnectionDiagnosisStep.Credentials, authResult.FirstFailedStep)
        Assert.Equal("msg=bad-credentials;target=server;route=network;fail=credentials;walk=credentials:failed", authResult.ToRedactedDiagnosticString())
        Assert.Equal(New ConnectionDiagnosisStep() {ConnectionDiagnosisStep.Credentials}, authResult.RelevantSteps().ToArray())
    End Function

    <Fact>
    Public Sub ContradictoryManualFirstFailedStepIsSuppressedAndPassedSettingsSkipped()
        Dim result As New ConnectionDiagnosisResult(ConnectionDiagnosisMessages.UnreachableServer,
                                                    ConnectionDiagnosisTarget.Server,
                                                    ConnectionDiagnosisApplies.Network)
        result.WalkedSteps.Add(ConnectionDiagnosisStep.PcAsleep)
        result.WalkedSteps.Add(ConnectionDiagnosisStep.WindowsPublicNetwork)
        result.WalkedSteps.Add(ConnectionDiagnosisStep.DeviceClock)
        result.StepOutcomes(ConnectionDiagnosisStep.PcAsleep) = ProbeOutcome.Passed
        result.StepOutcomes(ConnectionDiagnosisStep.WindowsPublicNetwork) = ProbeOutcome.Passed
        result.StepOutcomes(ConnectionDiagnosisStep.DeviceClock) = ProbeOutcome.CouldNotCheck
        result.FirstFailedStep = ConnectionDiagnosisStep.PcAsleep

        Assert.Null(result.ConfirmedFailedStep())
        Assert.Equal("msg=unreachable-server;target=server;route=network;fail=none;walk=pc-asleep:passed,windows-public-network:passed,device-clock:couldnotcheck", result.ToRedactedDiagnosticString())
        Assert.Equal(New ConnectionDiagnosisStep() {ConnectionDiagnosisStep.DeviceClock}, result.RelevantSteps().ToArray())
        Assert.Equal(Of ConnectionDiagnosisStep?)(ConnectionDiagnosisStep.DeviceClock, ConnectionDiagnosisActions.SettingsStep(result))
    End Sub

    <Fact>
    Public Async Function RedactedDiagnosticStringContainsNoSensitiveData() As Task
        Dim mockOutcomes As New Dictionary(Of ConnectionDiagnosisStep, ProbeOutcome) From {
            {ConnectionDiagnosisStep.PcAsleep, ProbeOutcome.Passed},
            {ConnectionDiagnosisStep.AddressLan, ProbeOutcome.Failed}
        }
        Dim mockProbes As New MockProbeProvider(mockOutcomes)
        Dim engine As New ConnectionDiagnosisEngine(mockProbes)

        Dim secretHost As String = "192.168.1.188"
        Dim ctx As New ConnectionDiagnosisContext(secretHost, 8080, ConnectionDiagnosisTarget.Server, ConnectionDiagnosisMessages.UnreachableServer)
        Dim result As ConnectionDiagnosisResult = Await engine.DiagnoseAsync(ctx, CancellationToken.None)

        Dim diagnosticText As String = result.ToRedactedDiagnosticString()

        Assert.DoesNotContain(secretHost, diagnosticText)
        Assert.DoesNotContain("8080", diagnosticText)
        Assert.Equal("msg=unreachable-server;target=server;route=network;fail=address-lan;walk=pc-asleep:passed,address-lan:failed", diagnosticText)

        Dim report As String = LogPackage.BuildReport(Function() New List(Of KeyValuePair(Of String, Object))(), Path.GetTempPath(), Array.Empty(Of String)(), "none")
        Assert.Contains("[connection diagnosis]", report)
        Assert.Contains("walk=pc-asleep:passed,address-lan:failed", report)
        Assert.DoesNotContain(secretHost, report)
    End Function

    Private Class MockOutsideProbe
        Implements IOutsideVisibilityProbe

        Public CallCount As Integer = 0
        Public DesiredVerdict As OutsideVisibilityVerdict

        Public Sub New(verdict As OutsideVisibilityVerdict)
            DesiredVerdict = verdict
        End Sub

        Public Function CheckVisibilityAsync(host As String, port As Integer, ct As CancellationToken) As Task(Of OutsideVisibilityVerdict) Implements IOutsideVisibilityProbe.CheckVisibilityAsync
            CallCount += 1
            Return Task.FromResult(DesiredVerdict)
        End Function
    End Class

    <Fact>
    Public Async Function OutsideVisibilityCheckerCallsServiceOnlyOnRequest() As Task
        Dim probeReachable As New MockOutsideProbe(OutsideVisibilityVerdict.Reachable)
        Dim checker As New OutsideVisibilityChecker(probeReachable)

        Assert.Equal(0, probeReachable.CallCount)

        Dim res = Await checker.CheckAsync("203.0.113.10", 443, CancellationToken.None)
        Assert.Equal(1, probeReachable.CallCount)
        Assert.Equal(OutsideVisibilityVerdict.Reachable, res.Verdict)

        Dim probeNotReachable As New MockOutsideProbe(OutsideVisibilityVerdict.NotReachable)
        Dim checkerNotReachable As New OutsideVisibilityChecker(probeNotReachable)
        Dim res2 = Await checkerNotReachable.CheckAsync("example.com:8443", CancellationToken.None)
        Assert.Equal(1, probeNotReachable.CallCount)
        Assert.Equal(OutsideVisibilityVerdict.NotReachable, res2.Verdict)

        ' Invalid inputs should return CouldNotCheck without calling probe
        Dim probeNeverCalled As New MockOutsideProbe(OutsideVisibilityVerdict.Reachable)
        Dim checkerInvalid As New OutsideVisibilityChecker(probeNeverCalled)
        Dim resInvalid = Await checkerInvalid.CheckAsync("", 0, CancellationToken.None)
        Assert.Equal(0, probeNeverCalled.CallCount)
        Assert.Equal(OutsideVisibilityVerdict.CouldNotCheck, resInvalid.Verdict)
    End Function

End Class
#End If
