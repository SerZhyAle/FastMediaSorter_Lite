#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Strict On

Imports System.Collections.Generic

''' <summary>
''' Spec 232 / DEVICE-EXCHANGE 1.1 section 9 items CY, CZ, DD, DR:
''' Localization table for all 15 check steps and all message rows in 13 languages.
''' Languages: the 13 shipped UI languages (Localization.Codes: en, ru, uk, de, es, fr, it, pt, ar, hi, bn, ur, zh)
''' plus ja, ko, pl, tr, which no build offers as a UI language.
''' </summary>
Public Module ConnectionDiagnosisLocalization

    Private ReadOnly SupportedLocales As String() = {
        "en", "ru", "uk", "de", "es", "fr", "it", "ja", "ko", "pl", "pt", "tr", "zh"
    }

    Private ReadOnly StepTexts As New Dictionary(Of String, Dictionary(Of ConnectionDiagnosisStep, String))(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly MessageTexts As New Dictionary(Of String, Dictionary(Of String, String))(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly UiTexts As New Dictionary(Of String, Dictionary(Of String, String))(StringComparer.OrdinalIgnoreCase)

    Sub New()
        InitializeEnglish()
        InitializeRussian()
        InitializeUkrainian()
        InitializeGerman()
        InitializeSpanish()
        InitializeFrench()
        InitializeItalian()
        InitializeJapanese()
        InitializeKorean()
        InitializePolish()
        InitializePortuguese()
        InitializeTurkish()
        InitializeChinese()
        InitializeArabic()
        InitializeHindi()
        InitializeBengali()
        InitializeUrdu()
    End Sub

    ' The language the user picked in the program (ExchangeHost.Current.UiLanguage), never the Windows culture:
    ' the Share Manager and the viewer are one program family and both answer in the same language.
    Public Function CurrentLocale() As String
        Dim name As String = If(ExchangeHost.Current.UiLanguage, String.Empty).ToLowerInvariant()
        If StepTexts.ContainsKey(name) Then Return name
        Return "en"
    End Function

    Public Function GetStepText(stepVal As ConnectionDiagnosisStep, Optional locale As String = "") As String
        Dim loc As String = NormalizeLocale(locale)
        Dim dict As Dictionary(Of ConnectionDiagnosisStep, String) = Nothing
        If StepTexts.TryGetValue(loc, dict) AndAlso dict.ContainsKey(stepVal) Then
            Return dict(stepVal)
        End If
        If StepTexts.TryGetValue("en", dict) AndAlso dict.ContainsKey(stepVal) Then
            Return dict(stepVal)
        End If
        Return String.Empty
    End Function

    Public Function GetMessageText(code As String, Optional locale As String = "") As String
        If String.IsNullOrWhiteSpace(code) Then Return String.Empty
        Dim loc As String = NormalizeLocale(locale)
        Dim key As String = code.Trim().ToLowerInvariant()
        Dim dict As Dictionary(Of String, String) = Nothing
        If MessageTexts.TryGetValue(loc, dict) AndAlso dict.ContainsKey(key) Then
            Return dict(key)
        End If
        If MessageTexts.TryGetValue("en", dict) AndAlso dict.ContainsKey(key) Then
            Return dict(key)
        End If
        Return code
    End Function

    Public Function GetUiText(uiKey As String, Optional locale As String = "") As String
        If String.IsNullOrWhiteSpace(uiKey) Then Return String.Empty
        Dim loc As String = NormalizeLocale(locale)
        Dim key As String = uiKey.Trim().ToLowerInvariant()
        Dim dict As Dictionary(Of String, String) = Nothing
        If UiTexts.TryGetValue(loc, dict) AndAlso dict.ContainsKey(key) Then
            Return dict(key)
        End If
        If UiTexts.TryGetValue("en", dict) AndAlso dict.ContainsKey(key) Then
            Return dict(key)
        End If
        Return uiKey
    End Function

    Public Function DoorButtonText(Optional locale As String = "") As String
        Return GetUiText("door_button", locale)
    End Function

    Private Function NormalizeLocale(locale As String) As String
        If String.IsNullOrWhiteSpace(locale) Then Return CurrentLocale()
        Dim clean As String = locale.Trim().ToLowerInvariant()
        If clean = "ua" Then clean = "uk"
        If StepTexts.ContainsKey(clean) OrElse MessageTexts.ContainsKey(clean) Then Return clean
        Return "en"
    End Function

    ''' <summary>The refusal of a format newer than this program reads (DEVICE-EXCHANGE 1.3 amendment of 2026-10-17, code
    ''' `format-unsupported`: connection string, .fmsexch file, LIVE-BROADCAST descriptor), in the language the program shows.
    ''' The one place the viewer and the Share Manager take this sentence from.</summary>
    Public Function FormatUnsupportedText() As String
        Return GetMessageText("format-unsupported", ExchangeHost.Current.UiLanguage)
    End Function

    ' --- 1. ENGLISH (Canon item CY & CZ) ---
    Private Sub InitializeEnglish()
        Dim steps As New Dictionary(Of ConnectionDiagnosisStep, String) From {
            {ConnectionDiagnosisStep.PcAsleep, "Switch on and wake the device that runs the server or the sharing service, and keep it from going to sleep."},
            {ConnectionDiagnosisStep.AddressLan, "Check the address, and make sure both devices are on the same Wi-Fi or home network."},
            {ConnectionDiagnosisStep.GuestNetwork, "Join the main Wi-Fi network, not the router's guest network: in a guest network devices often cannot see each other."},
            {ConnectionDiagnosisStep.Vpn, "Turn the VPN off on this device for a moment and try again."},
            {ConnectionDiagnosisStep.WindowsPublicNetwork, "On the Windows computer, set this network to private: Windows keeps other devices out of a public network."},
            {ConnectionDiagnosisStep.IpFamily, "Try another network, for example mobile data: this network may not support the kind of network address the server uses."},
            {ConnectionDiagnosisStep.ServerInternet, "From another network, for example mobile data, check that the server answers from the internet."},
            {ConnectionDiagnosisStep.PortForward, "In the router's settings, forward the server's port to the computer that runs it."},
            {ConnectionDiagnosisStep.DeviceClock, "Set the right date and time on this device, or turn on automatic time, and try again."},
            {ConnectionDiagnosisStep.Certificate, "If you did not expect this, do not go on: ask whoever runs the server. If the server was reinstalled, confirm its new fingerprint."},
            {ConnectionDiagnosisStep.Credentials, "Check the login and type the password again. If you used a one-time code, ask for a new one."},
            {ConnectionDiagnosisStep.SignInRate, "Wait a few seconds and try again: the server takes about one attempt per second."},
            {ConnectionDiagnosisStep.Invitation, "Check the invitation or ask for a new one: this one may be wrong, already used or withdrawn."},
            {ConnectionDiagnosisStep.DeviceRemoved, "Sign in to the account again to add this device back."},
            {ConnectionDiagnosisStep.Operator, "Ask whoever runs the server: this can be fixed only on the server's side."}
        }
        StepTexts("en") = steps

        Dim msgs As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"bad-credentials", "The login or the password is wrong."},
            {"bad-credentials-code", "The login or the one-time code is wrong."},
            {"device-revoked", "This device was removed from the account."},
            {"signed-out", "The password of this account was changed, so this device was signed out."},
            {"version-unsupported", "This program and the server speak different versions of the exchange."},
            {"tls-required", "The server accepts this only over a protected connection, and this one is not protected."},
            {"id-collision", "The server already knows another device under this device's number. Remove this server from the list and add it again."},
            {"capacity", "The server cannot take this: it has reached a limit of its own, or the item is too big to be listed."},
            {"port-unavailable", "The server has no free port to open for this folder."},
            {"unavailable", "The device or the server is not available right now."},
            {"rate-limited", "Too many attempts in a row."},
            {"protection-unsupported", "This folder is locked with a PIN, and this program cannot ask for it. Open it in a program that can."},
            {"invitation-invalid", "This invitation does not work."},
            {"login-taken", "This login is already taken. Choose another one."},
            {"password-policy", "The password is too simple. Use at least 10 characters, with capital and small Latin letters and digits."},
            {"limit-reached", "A limit set on the server has been reached."},
            {"limit-reached-clipboard", "This server does not take a clipboard of this size, or has the clipboard turned off. Send something smaller, or ask whoever runs the server."},
            {"no-receiver-file", "The target device does not accept incoming files. Turn on receiving files on that device."},
            {"limit-reached-file", "The server cannot hold these files: they exceed its size limit or the transfer queue is full."},
            {"capacity-file", "The server is busy right now. Try sending the files again later."},
            {"not-permitted", "A guest account cannot do this. If you need it, ask for an invitation of the kind ""own device or family""."},
            {"declined", "The other device did not accept the cast."},
            {"timeout", "The other device did not answer in time."},
            {"unsupported", "The other device cannot play this kind of broadcast."},
            {"unreachable-server", "Cannot reach the server."},
            {"unreachable-device", "Cannot reach the device."},
            {"unanswered", "The server did not answer."},
            {"tls-failed", "A protected connection could not be set up."},
            {"certificate-changed", "This server does not look like the one you connected to before."},
            {"certificate-not-named", "This is not the server the connection was made for."},
            {"empty-credential", "Enter the login and the password first."},
            {"server-offline", "The server is offline. What you added stays in the list."},
            {"resource-locked", "This folder is locked with a PIN. Enter the PIN to open it."},
            {"clipboard-empty", "There is nothing in the clipboard on the server."},
            {"share-paused", "Android paused sharing on this phone. It will continue when the app is opened on the phone."},
            {"session-replaced", "This device is connected from another copy of the program. Close the other copy to restore the connection here."},
            {"e2e-missing", "This device cannot receive protected content yet, so nothing is sent to it through the server."},
            {"no-other-device", "You have no other device in this account yet. Sign in to it on another device first."},
            {"e2e-missing-peer", "The device that has this content cannot send it protected yet, so nothing from it comes through the server."},
            {"key-changed", "The protection key of this device has changed, so nothing is sent to it. Remove the device from the account and add it again."},
            {"server-no-e2e", "This server cannot carry protected content, so folders, broadcasts and the clipboard do not go through it."},
            {"sealed-failed", "This could not be opened on this device. Try again from the other device."},
            {"format-unsupported", "This format is newer than this program supports. Nothing was imported. Use a compatible program."},
            {"admin-disabled", "Remote administration is turned off on this server. Turn it on in the server's settings, on the server machine."},  ' contract-exception E-278-2 (L0278): native wording, held until the proposal is decided (ask 2); the 16 other columns translate this sentence
            {"not-found", "No standard settings are saved on the server for this program yet. Save them first."},
            {"invalid-payload", "The server did not accept these settings: they are damaged or too large."},
            {"app-id-mismatch", "This server does not keep settings of this program for this account."},
            {"version-incompatible", "The server does not support this version of the settings format."},
            {"settings-not-addressed", "This device was added after the settings standard was saved, so it cannot open it. Save the settings standard again from a device that already has those settings."},
            {"ended", "The broadcast has ended."},
            {"refused", "The server refused this."}
        }
        MessageTexts("en") = msgs

        Dim ui As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"door_button", "Why doesn't it connect?.."},
            {"dialog_title", "Connection Diagnosis"},
            {"what_happened", "What happened:"},
            {"what_to_try", "What to try:"},
            {"btn_next_step", "Next step"},
            {"btn_details", "Details"},
            {"btn_copy", "Copy"},
            {"btn_close", "Close"},
            {"btn_open_settings", "Open Windows Settings"},
            {"check_visibility", "Is my server visible from outside"},
            {"checking", "Checking.."},
            {"reachable", "Reachable from the internet."},
            {"not_reachable", "Outside devices cannot reach this PC yet."},
            {"could_not_check", "Could not check reachability right now."},
            {"likely_causes", "Check that you entered your outside address (not the home-only one), allow this PC in your home router settings (pick another number if another PC at home already uses this one), or ask your internet provider if outside connections are blocked."},
            {"codes_copied", "Diagnosis codes copied to clipboard."},
            {"diagnosis_running", "Checking the connection.."},
            {"diagnosis_codes", "Codes"},
            {"diagnosis_no_settings_page", "This step has no Windows settings page."}
        }
        UiTexts("en") = ui
    End Sub

    ' --- 2. RUSSIAN (Canon item CY & CZ) ---
    Private Sub InitializeRussian()
        Dim steps As New Dictionary(Of ConnectionDiagnosisStep, String) From {
            {ConnectionDiagnosisStep.PcAsleep, "Включите и разбудите устройство, на котором работает сервер или сервис шаринга, и не давайте ему засыпать."},
            {ConnectionDiagnosisStep.AddressLan, "Проверьте адрес и убедитесь, что оба устройства в одной сети Wi-Fi или в одной домашней сети."},
            {ConnectionDiagnosisStep.GuestNetwork, "Подключитесь к основной сети Wi-Fi, а не к гостевой сети роутера: в гостевой сети устройства часто не видят друг друга."},
            {ConnectionDiagnosisStep.Vpn, "Ненадолго выключите VPN на этом устройстве и попробуйте ещё раз."},
            {ConnectionDiagnosisStep.WindowsPublicNetwork, "На компьютере с Windows переключите эту сеть на «Частная»: из общедоступной сети Windows не пускает другие устройства."},
            {ConnectionDiagnosisStep.IpFamily, "Попробуйте другую сеть, например мобильный интернет: возможно, эта сеть не поддерживает тот вид сетевого адреса, который использует сервер."},
            {ConnectionDiagnosisStep.ServerInternet, "Из другой сети, например через мобильный интернет, проверьте, отвечает ли сервер из интернета."},
            {ConnectionDiagnosisStep.PortForward, "В настройках роутера пробросьте порт сервера на компьютер, на котором он работает."},
            {ConnectionDiagnosisStep.DeviceClock, "Установите на этом устройстве правильные дату и время или включите автоматическую настройку времени и попробуйте ещё раз."},
            {ConnectionDiagnosisStep.Certificate, "Если вы этого не ждали, не продолжайте: спросите того, кто управляет сервером. Если сервер переустановили, подтвердите его новый отпечаток."},
            {ConnectionDiagnosisStep.Credentials, "Проверьте логин и введите пароль ещё раз. Если вы вводили одноразовый код, попросите новый."},
            {ConnectionDiagnosisStep.SignInRate, "Подождите несколько секунд и попробуйте снова: сервер принимает не больше одной попытки в секунду."},
            {ConnectionDiagnosisStep.Invitation, "Проверьте приглашение или попросите новое: это может быть неверным, уже использованным или отозванным."},
            {ConnectionDiagnosisStep.DeviceRemoved, "Войдите в аккаунт заново, чтобы снова добавить это устройство."},
            {ConnectionDiagnosisStep.Operator, "Обратитесь к тому, кто управляет сервером: исправить это можно только на стороне сервера."}
        }
        StepTexts("ru") = steps

        Dim msgs As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"bad-credentials", "Логин или пароль неверны."},
            {"bad-credentials-code", "Логин или одноразовый код неверны."},
            {"device-revoked", "Это устройство удалено из аккаунта."},
            {"signed-out", "Пароль этого аккаунта изменили, поэтому это устройство вышло из аккаунта."},
            {"version-unsupported", "Эта программа и сервер работают по разным версиям обмена."},
            {"tls-required", "Сервер принимает это только по защищённому соединению, а это соединение не защищено."},
            {"id-collision", "Сервер уже знает другое устройство под номером этого. Удалите этот сервер из списка и добавьте его снова."},
            {"capacity", "Сервер не может это принять: он достиг своего предела или объект слишком большой, чтобы показать его в списке."},
            {"port-unavailable", "У сервера нет свободного порта для этой папки."},
            {"unavailable", "Сейчас устройство или сервер недоступны."},
            {"rate-limited", "Слишком много попыток подряд."},
            {"protection-unsupported", "Эта папка закрыта PIN-кодом, и эта программа не умеет его запрашивать. Откройте её в программе, которая умеет."},
            {"invitation-invalid", "Это приглашение не подходит."},
            {"login-taken", "Этот логин уже занят. Выберите другой."},
            {"password-policy", "Пароль слишком простой. Нужно не меньше 10 знаков: заглавные и строчные латинские буквы и цифры."},
            {"limit-reached", "На сервере достигнут установленный предел."},
            {"limit-reached-clipboard", "Этот сервер не принимает буфер такого размера или отключил буфер. Отправьте что-нибудь поменьше или обратитесь к тому, кто управляет сервером."},
            {"no-receiver-file", "Целевое устройство не принимает входящие файлы. Включите приём файлов на этом устройстве."},
            {"limit-reached-file", "Сервер не может принять эти файлы: превышен лимит размера или очередь передачи заполнена."},
            {"capacity-file", "Сервер сейчас занят. Попробуйте отправить файлы позже."},
            {"not-permitted", "Гостевой аккаунт не может это делать. Если это нужно, попросите приглашение «своё устройство или семья»."},
            {"declined", "Другое устройство не приняло cast."},
            {"timeout", "Другое устройство не ответило вовремя."},
            {"unsupported", "Другое устройство не умеет воспроизводить такую трансляцию."},
            {"unreachable-server", "Не удаётся связаться с сервером."},
            {"unreachable-device", "Не удаётся связаться с устройством."},
            {"unanswered", "Сервер не ответил."},
            {"tls-failed", "Не удалось установить защищённое соединение."},
            {"certificate-changed", "Этот сервер не похож на тот, к которому вы подключались раньше."},
            {"certificate-not-named", "Это не тот сервер, для которого сделано это подключение."},
            {"empty-credential", "Сначала введите логин и пароль."},
            {"server-offline", "Сервер не в сети. Всё, что вы добавили, остаётся в списке."},
            {"resource-locked", "Папка закрыта PIN-кодом. Введите PIN-код, чтобы открыть её."},
            {"clipboard-empty", "Буфер на сервере пуст."},
            {"share-paused", "Android приостановил раздачу на этом телефоне. Она продолжится, когда на телефоне откроют приложение."},
            {"session-replaced", "Это устройство подключено из другой копии программы. Закройте другую копию, чтобы восстановить связь здесь."},
            {"e2e-missing", "Это устройство пока не умеет принимать защищённое содержимое, поэтому через сервер ему ничего не отправляется."},
            {"no-other-device", "В этом аккаунте пока нет других ваших устройств. Сначала войдите в него на другом устройстве."},
            {"e2e-missing-peer", "Устройство, на котором это содержимое, пока не умеет передавать его защищённым, поэтому через сервер от него ничего не приходит."},
            {"key-changed", "Ключ защиты этого устройства изменился, поэтому ему ничего не отправляется. Удалите устройство из аккаунта и добавьте его снова."},
            {"server-no-e2e", "Этот сервер не умеет передавать защищённое содержимое, поэтому папки, трансляции и буфер через него не идут."},
            {"sealed-failed", "Это не удалось открыть на этом устройстве. Повторите с другого устройства."},
            {"format-unsupported", "Этот формат новее, чем поддерживает программа. Ничего не импортировано. Используйте совместимую программу."},
            {"admin-disabled", "Удалённое администрирование на этом сервере выключено. Включите его в настройках сервера на самом компьютере сервера."},
            {"not-found", "На сервере пока не сохранены стандартные настройки для этой программы. Сначала сохраните их."},
            {"invalid-payload", "Сервер не принял эти настройки: они повреждены или слишком велики."},
            {"app-id-mismatch", "Этот сервер не хранит настройки этой программы для этого аккаунта."},
            {"version-incompatible", "Сервер не поддерживает эту версию формата настроек."},
            {"settings-not-addressed", "Это устройство добавили после сохранения стандартных настроек, поэтому оно не может их открыть. Сохраните стандартные настройки заново с устройства, на котором они уже есть."},
            {"ended", "Трансляция закончилась."},
            {"refused", "Сервер отказал в этом."}
        }
        MessageTexts("ru") = msgs

        Dim ui As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"door_button", "Почему не подключается?.."},
            {"dialog_title", "Диагностика подключения"},
            {"what_happened", "Что произошло:"},
            {"what_to_try", "Что попробовать:"},
            {"btn_next_step", "Следующий шаг"},
            {"btn_details", "Подробности"},
            {"btn_copy", "Копировать"},
            {"btn_close", "Закрыть"},
            {"btn_open_settings", "Открыть настройки Windows"},
            {"check_visibility", "Виден ли мой сервер снаружи"},
            {"checking", "Проверка.."},
            {"reachable", "Сервер доступен из интернета."},
            {"not_reachable", "Устройства вне дома пока не могут достучаться до этого ПК."},
            {"could_not_check", "Не удалось проверить доступность сейчас."},
            {"likely_causes", "Проверьте, что указан внешний адрес (не только домашний), откройте доступ к этому ПК в настройках домашнего роутера (выберите другой номер, если этот уже занят другим компьютером дома) или уточните у провайдера, не закрыты ли входящие подключения."},
            {"codes_copied", "Коды диагностики скопированы в буфер обмена."},
            {"diagnosis_running", "Проверяю подключение.."},
            {"diagnosis_codes", "Коды"},
            {"diagnosis_no_settings_page", "Для этого шага нет страницы настроек Windows."}
        }
        UiTexts("ru") = ui
    End Sub

    ' --- 3. UKRAINIAN (Canon item CY & CZ) ---
    Private Sub InitializeUkrainian()
        Dim steps As New Dictionary(Of ConnectionDiagnosisStep, String) From {
            {ConnectionDiagnosisStep.PcAsleep, "Увімкніть і розбудіть пристрій, на якому працює сервер або сервіс шарингу, і не давайте йому засинати."},
            {ConnectionDiagnosisStep.AddressLan, "Перевірте адресу й переконайтеся, що обидва пристрої в одній мережі Wi-Fi або в одній домашній мережі."},
            {ConnectionDiagnosisStep.GuestNetwork, "Підключіться до основної мережі Wi-Fi, а не до гостьової мережі роутера: у гостьовій мережі пристрої часто не бачать одне одного."},
            {ConnectionDiagnosisStep.Vpn, "На хвилину вимкніть VPN на цьому пристрої й спробуйте ще раз."},
            {ConnectionDiagnosisStep.WindowsPublicNetwork, "На комп'ютері з Windows перемкніть цю мережу на «Приватна»: до загальнодоступної мережі Windows не пускає інші пристрої."},
            {ConnectionDiagnosisStep.IpFamily, "Спробуйте іншу мережу, наприклад мобільний інтернет: можливо, ця мережа не підтримує той вид мережевої адреси, який використовує сервер."},
            {ConnectionDiagnosisStep.ServerInternet, "З іншої мережі, наприклад через мобільний інтернет, перевірте, чи відповідає сервер з інтернету."},
            {ConnectionDiagnosisStep.PortForward, "У налаштуваннях роутера пробросіть порт сервера на комп'ютер, на якому він працює."},
            {ConnectionDiagnosisStep.DeviceClock, "Встановіть на цьому пристрої правильні дату й час або ввімкніть автоматичне налаштування часу й спробуйте ще раз."},
            {ConnectionDiagnosisStep.Certificate, "Якщо ви цього не чекали, не продовжуйте: запитайте того, хто керує сервером. Якщо сервер перевстановили, підтвердьте його новий відбиток."},
            {ConnectionDiagnosisStep.Credentials, "Перевірте логін і введіть пароль ще раз. Якщо ви вводили одноразовий код, попросіть новий."},
            {ConnectionDiagnosisStep.SignInRate, "Зачекайте кілька секунд і спробуйте знову: сервер приймає не більше однієї спроби на секунду."},
            {ConnectionDiagnosisStep.Invitation, "Перевірте запрошення або попросіть нове: це може бути неправильним, уже використаним або відкликаним."},
            {ConnectionDiagnosisStep.DeviceRemoved, "Увійдіть в акаунт знову, щоб додати цей пристрій назад."},
            {ConnectionDiagnosisStep.Operator, "Зверніться до того, хто керує сервером: виправити це можна лише на боці сервера."}
        }
        StepTexts("uk") = steps

        Dim msgs As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"bad-credentials", "Логін або пароль неправильні."},
            {"bad-credentials-code", "Логін або одноразовий код неправильні."},
            {"device-revoked", "Цей пристрій видалено з акаунта."},
            {"signed-out", "Пароль цього акаунта змінили, тому цей пристрій вийшов з акаунта."},
            {"version-unsupported", "Ця програма і сервер працюють за різними версіями обміну."},
            {"tls-required", "Сервер приймає це лише через захищене з'єднання, а це з'єднання не захищене."},
            {"id-collision", "Сервер уже знає інший пристрій під таким самим номером. Видаліть цей сервер зі списку й додайте його знову."},
            {"capacity", "Сервер не може це прийняти: він досяг свого ліміту або об'єкт завеликий, щоб показати його в списку."},
            {"port-unavailable", "У сервера немає вільного порту для цієї папки."},
            {"unavailable", "Зараз пристрій або сервер недоступні."},
            {"rate-limited", "Забагато спроб поспіль."},
            {"protection-unsupported", "Ця папка закрита PIN-кодом, і ця програма не вміє його запитувати. Відкрийте її в програмі, яка вміє."},
            {"invitation-invalid", "Це запрошення не підходить."},
            {"login-taken", "Цей логін уже зайнятий. Виберіть інший."},
            {"password-policy", "Пароль надто простий. Потрібно щонайменше 10 символів: великі й малі латинські літери та цифри."},
            {"limit-reached", "На сервері досягнуто встановленого ліміту."},
            {"limit-reached-clipboard", "Цей сервер не приймає буфер такого розміру або вимкнув буфер. Надішліть щось менше або зверніться до того, хто керує сервером."},
            {"no-receiver-file", "Цільовий пристрій не приймає вхідні файли. Увімкніть приймання файлів на цьому пристрої."},
            {"limit-reached-file", "Сервер не може прийняти ці файли: перевищено ліміт розміру або черга передавання заповнена."},
            {"capacity-file", "Сервер зараз зайнятий. Спробуйте надіслати файли пізніше."},
            {"not-permitted", "Гостьовий акаунт не може цього робити. Якщо це потрібно, попросіть запрошення «свій пристрій або сім'я»."},
            {"declined", "Інший пристрій не прийняв cast."},
            {"timeout", "Інший пристрій не відповів вчасно."},
            {"unsupported", "Інший пристрій не вміє відтворювати таку трансляцію."},
            {"unreachable-server", "Не вдається зв'язатися із сервером."},
            {"unreachable-device", "Не вдається зв'язатися з пристроєм."},
            {"unanswered", "Сервер не відповів."},
            {"tls-failed", "Не вдалося встановити захищене з'єднання."},
            {"certificate-changed", "Цей сервер не схожий на той, до якого ви підключалися раніше."},
            {"certificate-not-named", "Це не той сервер, для якого створено це підключення."},
            {"empty-credential", "Спочатку введіть логін і пароль."},
            {"server-offline", "Сервер не в мережі. Усе, що ви додали, залишається в списку."},
            {"resource-locked", "Папка закрита PIN-кодом. Введіть PIN-код, щоб відкрити її."},
            {"clipboard-empty", "Буфер на сервері порожній."},
            {"share-paused", "Android призупинив роздачу на цьому телефоні. Вона продовжиться, коли на телефоні відкриють застосунок."},
            {"session-replaced", "Цей пристрій підключено з іншої копії програми. Закрийте іншу копію, щоб відновити зв'язок тут."},
            {"e2e-missing", "Цей пристрій поки не вміє приймати захищений вміст, тому через сервер йому нічого не надсилається."},
            {"no-other-device", "У цьому акаунті ще немає інших ваших пристроїв. Спочатку увійдіть у нього на іншому пристрої."},
            {"e2e-missing-peer", "Пристрій, на якому цей вміст, поки не вміє передавати його захищеним, тому через сервер від нього нічого не надходить."},
            {"key-changed", "Ключ захисту цього пристрою змінився, тому йому нічого не надсилається. Видаліть пристрій з акаунта й додайте його знову."},
            {"server-no-e2e", "Цей сервер не вміє передавати захищений вміст, тому папки, трансляції й буфер через нього не йдуть."},
            {"sealed-failed", "Це не вдалося відкрити на цьому пристрої. Повторіть з іншого пристрою."},
            {"format-unsupported", "Цей формат новіший, ніж підтримує програма. Нічого не імпортовано. Скористайтеся сумісною програмою."},
            {"admin-disabled", "Віддалене адміністрування на цьому сервері вимкнено. Увімкніть його в налаштуваннях сервера на самому комп'ютері сервера."},
            {"not-found", "На сервері ще не збережено стандартних налаштувань для цієї програми. Спочатку збережіть їх."},
            {"invalid-payload", "Сервер не прийняв ці налаштування: вони пошкоджені або завеликі."},
            {"app-id-mismatch", "Цей сервер не зберігає налаштування цієї програми для цього акаунта."},
            {"version-incompatible", "Сервер не підтримує цю версію формату налаштувань."},
            {"settings-not-addressed", "Цей пристрій додали після збереження стандартних налаштувань, тому він не може їх відкрити. Збережіть стандартні налаштування знову з пристрою, на якому вони вже є."},
            {"ended", "Трансляція закінчилася."},
            {"refused", "Сервер відмовив у цьому."}
        }
        MessageTexts("uk") = msgs

        Dim ui As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"door_button", "Чому не підключається?.."},
            {"dialog_title", "Діагностика підключення"},
            {"what_happened", "Що сталося:"},
            {"what_to_try", "Що спробувати:"},
            {"btn_next_step", "Наступний крок"},
            {"btn_details", "Подробиці"},
            {"btn_copy", "Копіювати"},
            {"btn_close", "Закрити"},
            {"btn_open_settings", "Відкрити налаштування Windows"},
            {"check_visibility", "Чи видно мій сервер ззовні"},
            {"checking", "Перевірка.."},
            {"reachable", "Сервер доступний з інтернету."},
            {"not_reachable", "Пристрої поза домом поки не можуть достукатися до цього ПК."},
            {"could_not_check", "Не вдалося перевірити доступність зараз."},
            {"likely_causes", "Перевірте, що вказано зовнішню адресу (не лише домашню), відкрийте доступ до цього ПК у налаштуваннях домашнього роутера (виберіть інший номер, якщо цей уже зайнятий іншим комп'ютером удома) або уточніть у провайдера, чи не закриті вхідні підключення."},
            {"codes_copied", "Коди діагностики скопійовано в буфер обміну."},
            {"diagnosis_running", "Перевіряю підключення.."},
            {"diagnosis_codes", "Коди"},
            {"diagnosis_no_settings_page", "Для цього кроку немає сторінки налаштувань Windows."}
        }
        UiTexts("uk") = ui
    End Sub

    ' Helper to populate translated locales with localized step and message dictionaries
    Private Sub AddLocale(loc As String, steps As Dictionary(Of ConnectionDiagnosisStep, String), msgs As Dictionary(Of String, String), ui As Dictionary(Of String, String))
        StepTexts(loc) = steps
        MessageTexts(loc) = msgs
        UiTexts(loc) = ui
    End Sub

    ' --- 4. GERMAN ---
    Private Sub InitializeGerman()
        Dim steps As New Dictionary(Of ConnectionDiagnosisStep, String) From {
            {ConnectionDiagnosisStep.PcAsleep, "Schalten Sie das Gerät ein und wecken Sie es auf, auf dem der Server läuft."},
            {ConnectionDiagnosisStep.AddressLan, "Prüfen Sie die Adresse und stellen Sie sicher, dass beide Geräte im selben WLAN oder Heimnetzwerk sind."},
            {ConnectionDiagnosisStep.GuestNetwork, "Verbinden Sie sich mit dem Haupt-WLAN, nicht mit dem Gastnetzwerk des Routers."},
            {ConnectionDiagnosisStep.Vpn, "Deaktivieren Sie das VPN auf diesem Gerät kurz und versuchen Sie es erneut."},
            {ConnectionDiagnosisStep.WindowsPublicNetwork, "Stellen Sie dieses Netzwerk auf dem Windows-Computer auf privat um."},
            {ConnectionDiagnosisStep.IpFamily, "Versuchen Sie es mit einem anderen Netz, zum Beispiel über mobile Daten. Dieses Netz unterstützt möglicherweise die Art der Netzwerkadresse des Servers nicht."},
            {ConnectionDiagnosisStep.ServerInternet, "Prüfen Sie aus einem anderen Netzwerk, ob der Server aus dem Internet erreichbar ist."},
            {ConnectionDiagnosisStep.PortForward, "Leiten Sie im Router den Port des Servers an diesen Computer weiter."},
            {ConnectionDiagnosisStep.DeviceClock, "Stellen Sie Datum und Uhrzeit auf diesem Gerät richtig ein."},
            {ConnectionDiagnosisStep.Certificate, "Bestätigen Sie den neuen Fingerabdruck des Servers oder fragen Sie den Administrator."},
            {ConnectionDiagnosisStep.Credentials, "Prüfen Sie Login und Passwort und versuchen Sie es erneut."},
            {ConnectionDiagnosisStep.SignInRate, "Warten Sie einige Sekunden: Der Server begrenzt die Anmeldeversuche."},
            {ConnectionDiagnosisStep.Invitation, "Prüfen Sie die Einladung oder fordern Sie eine neue an: diese könnte falsch, bereits verwendet oder zurückgezogen sein."},
            {ConnectionDiagnosisStep.DeviceRemoved, "Melden Sie sich erneut beim Konto an, um dieses Gerät hinzuzufügen."},
            {ConnectionDiagnosisStep.Operator, "Wenden Sie sich an den Server-Administrator."}
        }
        Dim msgs As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"bad-credentials", "Der Benutzername oder das Passwort ist falsch."},
            {"bad-credentials-code", "Der Benutzername oder der Einmalcode ist falsch."},
            {"device-revoked", "Dieses Gerät wurde aus dem Konto entfernt."},
            {"signed-out", "Das Passwort wurde geändert, dieses Gerät wurde abgemeldet."},
            {"version-unsupported", "Programm und Server verwenden unterschiedliche Austauschversionen."},
            {"tls-required", "Der Server akzeptiert dies nur über eine geschützte Verbindung."},
            {"id-collision", "Der Server kennt bereits ein anderes Gerät mit dieser Nummer."},
            {"capacity", "Der Server hat sein Limit erreicht."},
            {"port-unavailable", "Der Server hat keinen freien Port für diesen Ordner."},
            {"unavailable", "Das Gerät oder der Server ist derzeit nicht verfügbar."},
            {"rate-limited", "Zu viele Versuche hintereinander."},
            {"protection-unsupported", "Dieser Ordner ist mit einer PIN geschützt."},
            {"invitation-invalid", "Diese Einladung ist ungültig."},
            {"login-taken", "Dieser Benutzername ist bereits vergeben."},
            {"password-policy", "Das Passwort ist zu einfach."},
            {"limit-reached", "Ein Limit auf dem Server wurde erreicht."},
            {"limit-reached-clipboard", "Dieser Server nimmt keine Zwischenablage dieser Größe an."},
            {"no-receiver-file", "Das Zielgerät akzeptiert keine eingehenden Dateien. Aktivieren Sie den Dateiempfang auf diesem Gerät."},
            {"limit-reached-file", "Der Server kann diese Dateien nicht speichern: Sie überschreiten das Größenlimit oder die Übertragungswarteschlange ist voll."},
            {"capacity-file", "Der Server ist gerade ausgelastet. Versuchen Sie später erneut, die Dateien zu senden."},
            {"not-permitted", "Ein Gastkonto kann dies nicht tun."},
            {"declined", "Das andere Gerät hat den Cast abgelehnt."},
            {"timeout", "Das andere Gerät hat nicht rechtzeitig geantwortet."},
            {"unsupported", "Das andere Gerät kann diese Übertragung nicht abspielen."},
            {"unreachable-server", "Der Server kann nicht erreicht werden."},
            {"unreachable-device", "Das Gerät kann nicht erreicht werden."},
            {"unanswered", "Der Server hat nicht geantwortet."},
            {"tls-failed", "Eine geschützte Verbindung konnte nicht aufgebaut werden."},
            {"certificate-changed", "Dieser Server entspricht nicht dem zuvor verbundenen."},
            {"certificate-not-named", "Dies ist nicht der Server, für den diese Verbindung erstellt wurde."},
            {"empty-credential", "Geben Sie zuerst Benutzername und Passwort ein."},
            {"server-offline", "Der Server ist offline."},
            {"resource-locked", "Dieser Ordner ist mit einer PIN gesperrt."},
            {"clipboard-empty", "Die Zwischenablage auf dem Server ist leer."},
            {"share-paused", "Android hat die Freigabe auf diesem Telefon pausiert. Sie wird fortgesetzt, wenn die App auf dem Telefon geöffnet wird."},
            {"session-replaced", "Dieses Gerät ist über eine andere Kopie des Programms verbunden. Schließen Sie die andere Kopie, um die Verbindung hier wiederherzustellen."},
            {"e2e-missing", "Dieses Gerät kann noch keine geschützten Inhalte empfangen."},
            {"no-other-device", "In diesem Konto gibt es noch kein anderes Gerät von Ihnen. Melden Sie sich zuerst auf einem anderen Gerät an."},
            {"e2e-missing-peer", "Das Gerät mit diesem Inhalt kann ihn noch nicht geschützt senden."},
            {"key-changed", "Der Sicherheitsschlüssel dieses Geräts hat sich geändert."},
            {"server-no-e2e", "Dieser Server unterstützt keine geschützten Inhalte."},
            {"sealed-failed", "Konnte auf diesem Gerät nicht geöffnet werden."},
            {"format-unsupported", "Dieses Format ist neuer, als dieses Programm unterstützt. Es wurde nichts importiert. Verwenden Sie ein kompatibles Programm."},
            {"admin-disabled", "Die Fernverwaltung ist auf diesem Server ausgeschaltet. Schalten Sie sie in den Einstellungen des Servers ein, direkt am Server-Rechner."},
            {"not-found", "Auf dem Server sind noch keine Standardeinstellungen für dieses Programm gespeichert. Speichern Sie sie zuerst."},
            {"invalid-payload", "Der Server hat diese Einstellungen nicht angenommen: Sie sind beschädigt oder zu groß."},
            {"app-id-mismatch", "Dieser Server speichert keine Einstellungen dieses Programms für dieses Konto."},
            {"version-incompatible", "Der Server unterstützt diese Version des Einstellungsformats nicht."},
            {"settings-not-addressed", "Dieses Gerät wurde nach dem Speichern der Standardeinstellungen hinzugefügt und kann sie nicht öffnen. Speichern Sie die Standardeinstellungen erneut von einem Gerät, auf dem sie bereits vorhanden sind."},
            {"ended", "Die Übertragung wurde beendet."},
            {"refused", "Der Server hat dies abgelehnt."}
        }
        Dim ui As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"door_button", "Warum verbindet es nicht?.."},
            {"dialog_title", "Verbindungsdiagnose"},
            {"what_happened", "Was passiert ist:"},
            {"what_to_try", "Was Sie versuchen können:"},
            {"btn_next_step", "Nächster Schritt"},
            {"btn_details", "Details"},
            {"btn_copy", "Kopieren"},
            {"btn_close", "Schließen"},
            {"btn_open_settings", "Windows-Einstellungen öffnen"},
            {"check_visibility", "Ist mein Server von außen sichtbar"},
            {"checking", "Prüfung.."},
            {"reachable", "Aus dem Internet erreichbar."},
            {"not_reachable", "Geräte außerhalb Ihres Zuhauses können diesen PC noch nicht erreichen."},
            {"could_not_check", "Erreichbarkeit konnte nicht geprüft werden."},
            {"likely_causes", "Prüfen Sie, ob Ihre Außenadresse eingetragen ist (nicht nur die Heimadresse), erlauben Sie diesen PC in Ihrem Heimrouter (wählen Sie eine andere Nummer, wenn ein anderer PC zu Hause diese bereits nutzt), oder fragen Sie Ihren Internetanbieter, ob Verbindungen von außen blockiert sind."},
            {"codes_copied", "Diagnosecodes in die Zwischenablage kopiert."},
            {"diagnosis_running", "Verbindung wird geprüft.."},
            {"diagnosis_codes", "Codes"},
            {"diagnosis_no_settings_page", "Für diesen Schritt gibt es keine Windows-Einstellungsseite."}
        }
        AddLocale("de", steps, msgs, ui)
    End Sub

    ' --- 5. SPANISH ---
    Private Sub InitializeSpanish()
        Dim steps As New Dictionary(Of ConnectionDiagnosisStep, String) From {
            {ConnectionDiagnosisStep.PcAsleep, "Encienda y active el dispositivo que ejecuta el servidor para evitar que se suspenda."},
            {ConnectionDiagnosisStep.AddressLan, "Verifique la dirección y asegúrese de que ambos dispositivos estén en la misma red Wi-Fi o local."},
            {ConnectionDiagnosisStep.GuestNetwork, "Conéctese a la red Wi-Fi principal, no a la red de invitados del router."},
            {ConnectionDiagnosisStep.Vpn, "Desactive la VPN en este dispositivo momentáneamente y vuelva a intentarlo."},
            {ConnectionDiagnosisStep.WindowsPublicNetwork, "En la computadora con Windows, configure esta red como privada."},
            {ConnectionDiagnosisStep.IpFamily, "Pruebe otra red, por ejemplo, los datos móviles. Es posible que esta red no admita el tipo de dirección de red que usa el servidor."},
            {ConnectionDiagnosisStep.ServerInternet, "Desde otra red, compruebe si el servidor responde desde Internet."},
            {ConnectionDiagnosisStep.PortForward, "En la configuración del router, redirija el puerto del servidor a esta computadora."},
            {ConnectionDiagnosisStep.DeviceClock, "Configure la fecha y hora correctas en este dispositivo."},
            {ConnectionDiagnosisStep.Certificate, "Confirme la nueva huella digital del servidor o consulte al administrador."},
            {ConnectionDiagnosisStep.Credentials, "Compruebe el usuario y escriba la contraseña nuevamente."},
            {ConnectionDiagnosisStep.SignInRate, "Espere unos segundos e intente de nuevo: el servidor limita los intentos."},
            {ConnectionDiagnosisStep.Invitation, "Verifique la invitación o solicite una nueva: puede ser incorrecta, haber sido usada o haber sido retirada."},
            {ConnectionDiagnosisStep.DeviceRemoved, "Inicie sesión nuevamente para volver a agregar este dispositivo."},
            {ConnectionDiagnosisStep.Operator, "Consulte con el administrador del servidor."}
        }
        Dim msgs As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"bad-credentials", "El usuario o la contraseña son incorrectos."},
            {"bad-credentials-code", "El usuario o el código de un solo uso son incorrectos."},
            {"device-revoked", "Este dispositivo fue eliminado de la cuenta."},
            {"signed-out", "Se cambió la contraseña de la cuenta y este dispositivo se desconectó."},
            {"version-unsupported", "El programa y el servidor usan versiones de intercambio distintas."},
            {"tls-required", "El servidor solo acepta esto mediante una conexión protegida."},
            {"id-collision", "El servidor ya reconoce otro dispositivo con este identificador."},
            {"capacity", "El servidor ha alcanzado su límite de capacidad."},
            {"port-unavailable", "El servidor no tiene puertos libres para esta carpeta."},
            {"unavailable", "El dispositivo o el servidor no están disponibles ahora."},
            {"rate-limited", "Demasiados intentos seguidos."},
            {"protection-unsupported", "Esta carpeta está bloqueada con un PIN."},
            {"invitation-invalid", "Esta invitación no es válida."},
            {"login-taken", "Este nombre de usuario ya está ocupado."},
            {"password-policy", "La contraseña es demasiado sencilla."},
            {"limit-reached", "Se ha alcanzado un límite en el servidor."},
            {"limit-reached-clipboard", "El servidor no admite un portapapeles de este tamaño."},
            {"no-receiver-file", "El dispositivo de destino no acepta archivos entrantes. Active la recepción de archivos en ese dispositivo."},
            {"limit-reached-file", "El servidor no puede guardar estos archivos: superan su límite de tamaño o la cola de transferencia está llena."},
            {"capacity-file", "El servidor está ocupado ahora mismo. Intente enviar los archivos más tarde."},
            {"not-permitted", "Una cuenta de invitado no puede hacer esto."},
            {"declined", "El otro dispositivo no aceptó la transmisión."},
            {"timeout", "El otro dispositivo no respondió a tiempo."},
            {"unsupported", "El otro dispositivo no admite este tipo de transmisión."},
            {"unreachable-server", "No se puede establecer conexión con el servidor."},
            {"unreachable-device", "No se puede establecer conexión con el dispositivo."},
            {"unanswered", "El servidor no respondió."},
            {"tls-failed", "No se pudo establecer una conexión protegida."},
            {"certificate-changed", "Este servidor no coincide con el conectado anteriormente."},
            {"certificate-not-named", "Este no es el servidor para el que se creó esta conexión."},
            {"empty-credential", "Introduzca primero el usuario y la contraseña."},
            {"server-offline", "El servidor está desconectado."},
            {"resource-locked", "Esta carpeta está bloqueada con PIN."},
            {"clipboard-empty", "El portapapeles en el servidor está vacío."},
            {"share-paused", "Android pausó el uso compartido en este teléfono. Continuará cuando se abra la aplicación en el teléfono."},
            {"session-replaced", "Este dispositivo está conectado desde otra copia del programa. Cierra la otra copia para restaurar la conexión aquí."},
            {"e2e-missing", "Este dispositivo aún no puede recibir contenido protegido."},
            {"no-other-device", "Aún no tienes otro dispositivo en esta cuenta. Inicia sesión primero en otro dispositivo."},
            {"e2e-missing-peer", "El dispositivo que tiene este contenido aún no puede enviarlo protegido."},
            {"key-changed", "La clave de protección de este dispositivo ha cambiado."},
            {"server-no-e2e", "Este servidor no puede transmitir contenido protegido."},
            {"sealed-failed", "No se pudo abrir en este dispositivo."},
            {"format-unsupported", "Este formato es más reciente de lo que admite este programa. No se importó nada. Usa un programa compatible."},
            {"admin-disabled", "La administración remota está desactivada en este servidor. Actívala en los ajustes del servidor, en el propio equipo del servidor."},
            {"not-found", "Todavía no hay ajustes estándar guardados en el servidor para este programa. Guárdalos primero."},
            {"invalid-payload", "El servidor no aceptó estos ajustes: están dañados o son demasiado grandes."},
            {"app-id-mismatch", "Este servidor no guarda ajustes de este programa para esta cuenta."},
            {"version-incompatible", "El servidor no admite esta versión del formato de ajustes."},
            {"settings-not-addressed", "Este dispositivo se añadió después de guardar los ajustes estándar, por lo que no puede abrirlos. Vuelve a guardar los ajustes estándar desde un dispositivo que ya los tenga."},
            {"ended", "La emisión ha terminado."},
            {"refused", "El servidor rechazó esta solicitud."}
        }
        Dim ui As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"door_button", "¿Por qué no conecta?.."},
            {"dialog_title", "Diagnóstico de conexión"},
            {"what_happened", "Qué ocurrió:"},
            {"what_to_try", "Qué intentar:"},
            {"btn_next_step", "Siguiente paso"},
            {"btn_details", "Detalles"},
            {"btn_copy", "Copiar"},
            {"btn_close", "Cerrar"},
            {"btn_open_settings", "Abrir configuración de Windows"},
            {"check_visibility", "¿Es visible mi servidor desde el exterior?"},
            {"checking", "Comprobando.."},
            {"reachable", "Accesible desde Internet."},
            {"not_reachable", "Los dispositivos fuera de casa todavía no pueden llegar a este PC."},
            {"could_not_check", "No se pudo comprobar la visibilidad en este momento."},
            {"likely_causes", "Comprueba que hayas escrito tu dirección externa (no solo la de casa), permite este PC en los ajustes de tu router doméstico (elige otro número si otro PC de casa ya usa este) o pregunta a tu proveedor de internet si bloquea las conexiones entrantes."},
            {"codes_copied", "Códigos de diagnóstico copiados al portapapeles."},
            {"diagnosis_running", "Comprobando la conexión.."},
            {"diagnosis_codes", "Códigos"},
            {"diagnosis_no_settings_page", "Este paso no tiene página de configuración de Windows."}
        }
        AddLocale("es", steps, msgs, ui)
    End Sub

    ' --- 6. FRENCH ---
    Private Sub InitializeFrench()
        Dim steps As New Dictionary(Of ConnectionDiagnosisStep, String) From {
            {ConnectionDiagnosisStep.PcAsleep, "Allumez et réveillez l'appareil exécutant le serveur pour éviter sa mise en veille."},
            {ConnectionDiagnosisStep.AddressLan, "Vérifiez l'adresse et assurez-vous que les deux appareils sont sur le même réseau Wi-Fi."},
            {ConnectionDiagnosisStep.GuestNetwork, "Rejoignez le réseau Wi-Fi principal, pas le réseau invité du routeur."},
            {ConnectionDiagnosisStep.Vpn, "Désactivez temporairement le VPN sur cet appareil et réessayez."},
            {ConnectionDiagnosisStep.WindowsPublicNetwork, "Sur l'ordinateur Windows, configurez ce réseau comme privé."},
            {ConnectionDiagnosisStep.IpFamily, "Essayez un autre réseau, par exemple les données mobiles. Ce réseau ne prend peut-être pas en charge le type d’adresse réseau utilisé par le serveur."},
            {ConnectionDiagnosisStep.ServerInternet, "Depuis un autre réseau, vérifiez si le serveur répond depuis Internet."},
            {ConnectionDiagnosisStep.PortForward, "Dans les réglages du routeur, redirigez le port du serveur vers cet ordinateur."},
            {ConnectionDiagnosisStep.DeviceClock, "Réglez la date et l'heure correctes sur cet appareil."},
            {ConnectionDiagnosisStep.Certificate, "Confirmez la nouvelle empreinte du serveur ou contactez l'administrateur."},
            {ConnectionDiagnosisStep.Credentials, "Vérifiez l'identifiant et retapez le mot de passe."},
            {ConnectionDiagnosisStep.SignInRate, "Attendez quelques secondes : le serveur limite la cadence de connexion."},
            {ConnectionDiagnosisStep.Invitation, "Vérifiez l'invitation ou demandez-en une nouvelle : celle-ci est peut-être incorrecte, déjà utilisée ou retirée."},
            {ConnectionDiagnosisStep.DeviceRemoved, "Reconnectez-vous au compte pour réajouter cet appareil."},
            {ConnectionDiagnosisStep.Operator, "Contactez l'administrateur du serveur."}
        }
        Dim msgs As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"bad-credentials", "L'identifiant ou le mot de passe est incorrect."},
            {"bad-credentials-code", "L'identifiant ou le code à usage unique est incorrect."},
            {"device-revoked", "Cet appareil a été retiré du compte."},
            {"signed-out", "Le mot de passe a été modifié, cet appareil a été déconnecté."},
            {"version-unsupported", "L'application et le serveur utilisent des versions d'échange différentes."},
            {"tls-required", "Le serveur n'accepte cela que sur une connexion sécurisée."},
            {"id-collision", "Le serveur connaît déjà un autre appareil avec ce numéro."},
            {"capacity", "Le serveur a atteint sa limite de capacité."},
            {"port-unavailable", "Le serveur n'a aucun port libre pour ce dossier."},
            {"unavailable", "L'appareil ou le serveur n'est pas disponible pour le moment."},
            {"rate-limited", "Trop de tentatives consécutives."},
            {"protection-unsupported", "Ce dossier est verrouillé par un code PIN."},
            {"invitation-invalid", "Cette invitation n'est pas valide."},
            {"login-taken", "Cet identifiant est déjà utilisé."},
            {"password-policy", "Le mot de passe est trop simple."},
            {"limit-reached", "Une limite sur le serveur a été atteinte."},
            {"limit-reached-clipboard", "Ce serveur n'accepte pas un presse-papiers de cette taille."},
            {"no-receiver-file", "L'appareil cible n'accepte pas les fichiers entrants. Activez la réception de fichiers sur cet appareil."},
            {"limit-reached-file", "Le serveur ne peut pas conserver ces fichiers : ils dépassent sa limite de taille ou la file de transfert est pleine."},
            {"capacity-file", "Le serveur est occupé pour le moment. Réessayez d'envoyer les fichiers plus tard."},
            {"not-permitted", "Un compte invité ne peut pas effectuer cette action."},
            {"declined", "L'autre appareil a refusé la diffusion."},
            {"timeout", "L'autre appareil n'a pas répondu à temps."},
            {"unsupported", "L'autre appareil ne prend pas en charge cette diffusion."},
            {"unreachable-server", "Impossible de joindre le serveur."},
            {"unreachable-device", "Impossible de joindre l'appareil."},
            {"unanswered", "Le serveur n'a pas répondu."},
            {"tls-failed", "Impossible d'établir une connexion sécurisée."},
            {"certificate-changed", "Ce serveur ne correspond pas à celui précédemment connecté."},
            {"certificate-not-named", "Ce n'est pas le serveur pour lequel cette connexion a été créée."},
            {"empty-credential", "Saisissez d'abord l'identifiant et le mot de passe."},
            {"server-offline", "Le serveur est hors ligne."},
            {"resource-locked", "Ce dossier est verrouillé par un code PIN."},
            {"clipboard-empty", "Le presse-papiers sur le serveur est vide."},
            {"share-paused", "Android a mis en pause le partage sur ce téléphone. Il reprendra à l'ouverture de l'application sur le téléphone."},
            {"session-replaced", "Cet appareil est connecté depuis une autre copie du programme. Fermez l'autre copie pour rétablir la connexion ici."},
            {"e2e-missing", "Cet appareil ne peut pas encore recevoir de contenu protégé."},
            {"no-other-device", "Vous n'avez pas encore d'autre appareil sur ce compte. Connectez-vous d'abord sur un autre appareil."},
            {"e2e-missing-peer", "L'appareil qui détient ce contenu ne peut pas encore l'envoyer protégé."},
            {"key-changed", "La clé de protection de cet appareil a changé."},
            {"server-no-e2e", "Ce serveur ne prend pas en charge le contenu protégé."},
            {"sealed-failed", "Impossible d'ouvrir sur cet appareil."},
            {"format-unsupported", "Ce format est plus récent que ce que ce programme prend en charge. Rien n'a été importé. Utilisez un programme compatible."},
            {"admin-disabled", "L'administration à distance est désactivée sur ce serveur. Activez-la dans les paramètres du serveur, sur l'ordinateur du serveur lui-même."},
            {"not-found", "Aucun paramètre standard n'est encore enregistré sur le serveur pour ce programme. Enregistrez-les d'abord."},
            {"invalid-payload", "Le serveur n'a pas accepté ces paramètres : ils sont endommagés ou trop volumineux."},
            {"app-id-mismatch", "Ce serveur ne conserve pas les paramètres de ce programme pour ce compte."},
            {"version-incompatible", "Le serveur ne prend pas en charge cette version du format des paramètres."},
            {"settings-not-addressed", "Cet appareil a été ajouté après l'enregistrement des paramètres standard, il ne peut donc pas les ouvrir. Enregistrez de nouveau les paramètres standard depuis un appareil qui les possède déjà."},
            {"ended", "La diffusion est terminée."},
            {"refused", "Le serveur a refusé cette requête."}
        }
        Dim ui As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"door_button", "Pourquoi la connexion échoue-t-elle ?.."},
            {"dialog_title", "Diagnostic de connexion"},
            {"what_happened", "Que s'est-il passé :"},
            {"what_to_try", "Que tenter :"},
            {"btn_next_step", "Étape suivante"},
            {"btn_details", "Détails"},
            {"btn_copy", "Copier"},
            {"btn_close", "Fermer"},
            {"btn_open_settings", "Ouvrir les paramètres Windows"},
            {"check_visibility", "Mon serveur est-il visible depuis l'extérieur ?"},
            {"checking", "Vérification.."},
            {"reachable", "Accessible depuis Internet."},
            {"not_reachable", "Les appareils hors de chez vous ne peuvent pas encore joindre ce PC."},
            {"could_not_check", "Impossible de vérifier la visibilité actuellement."},
            {"likely_causes", "Vérifiez que vous avez saisi votre adresse externe (pas seulement l'adresse locale), autorisez ce PC dans les réglages de votre routeur (choisissez un autre numéro si un autre PC de la maison utilise déjà celui-ci), ou demandez à votre fournisseur d'accès si les connexions entrantes sont bloquées."},
            {"codes_copied", "Codes de diagnostic copiés dans le presse-papiers."},
            {"diagnosis_running", "Vérification de la connexion.."},
            {"diagnosis_codes", "Codes"},
            {"diagnosis_no_settings_page", "Cette étape n'a pas de page de paramètres Windows."}
        }
        AddLocale("fr", steps, msgs, ui)
    End Sub

    ' --- 7. ITALIAN ---
    Private Sub InitializeItalian()
        Dim steps As New Dictionary(Of ConnectionDiagnosisStep, String) From {
            {ConnectionDiagnosisStep.PcAsleep, "Accendi e risveglia il dispositivo con il server ed evita che entri in sospensione."},
            {ConnectionDiagnosisStep.AddressLan, "Controlla l'indirizzo e assicurati che entrambi i dispositivi siano sulla stessa rete Wi-Fi."},
            {ConnectionDiagnosisStep.GuestNetwork, "Collegati alla rete Wi-Fi principale, non alla rete ospiti del router."},
            {ConnectionDiagnosisStep.Vpn, "Disattiva temporaneamente la VPN su questo dispositivo e riprova."},
            {ConnectionDiagnosisStep.WindowsPublicNetwork, "Sul computer Windows imposta questa rete come privata."},
            {ConnectionDiagnosisStep.IpFamily, "Prova un’altra rete, ad esempio la rete dati mobile. Questa rete potrebbe non supportare il tipo di indirizzo di rete usato dal server."},
            {ConnectionDiagnosisStep.ServerInternet, "Da un'altra rete verifica se il server risponde da Internet."},
            {ConnectionDiagnosisStep.PortForward, "Nelle impostazioni del router inoltra la porta del server a questo computer."},
            {ConnectionDiagnosisStep.DeviceClock, "Imposta data e ora corrette su questo dispositivo."},
            {ConnectionDiagnosisStep.Certificate, "Conferma la nuova impronta del server o chiedi all'amministratore."},
            {ConnectionDiagnosisStep.Credentials, "Verifica nome utente e password e riprova."},
            {ConnectionDiagnosisStep.SignInRate, "Attendi qualche secondo: il server limita i tentativi di accesso."},
            {ConnectionDiagnosisStep.Invitation, "Verifica l'invito o richiedine uno nuovo: potrebbe essere errato, già usato o ritirato."},
            {ConnectionDiagnosisStep.DeviceRemoved, "Accedi di nuovo all'account per aggiungere questo dispositivo."},
            {ConnectionDiagnosisStep.Operator, "Rivolgiti all'amministratore del server."}
        }
        Dim msgs As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"bad-credentials", "Nome utente o password non corretti."},
            {"bad-credentials-code", "Nome utente o codice monouso non corretti."},
            {"device-revoked", "Questo dispositivo è stato rimosso dall'account."},
            {"signed-out", "La password è stata modificata, il dispositivo è stato disconnesso."},
            {"version-unsupported", "Applicazione e server usano versioni di scambio diverse."},
            {"tls-required", "Il server accetta solo connessioni protette."},
            {"id-collision", "Il server riconosce già un altro dispositivo con questo identificativo."},
            {"capacity", "Il server ha raggiunto il limite di capacità."},
            {"port-unavailable", "Il server non ha porte libere per questa cartella."},
            {"unavailable", "Dispositivo o server al momento non disponibili."},
            {"rate-limited", "Troppi tentativi consecutivi."},
            {"protection-unsupported", "Questa cartella è protetta da un PIN."},
            {"invitation-invalid", "Questo invito non è valido."},
            {"login-taken", "Nome utente già occupato."},
            {"password-policy", "La password è troppo semplice."},
            {"limit-reached", "È stato raggiunto un limite sul server."},
            {"limit-reached-clipboard", "Il server non supporta appunti di queste dimensioni."},
            {"no-receiver-file", "Il dispositivo di destinazione non accetta file in arrivo. Attiva la ricezione file su quel dispositivo."},
            {"limit-reached-file", "Il server non può conservare questi file: superano il limite di dimensione o la coda di trasferimento è piena."},
            {"capacity-file", "Il server è occupato in questo momento. Riprova a inviare i file più tardi."},
            {"not-permitted", "Un account ospite non può eseguire questa operazione."},
            {"declined", "L'altro dispositivo ha rifiutato la trasmissione."},
            {"timeout", "L'altro dispositivo non ha risposto in tempo."},
            {"unsupported", "L'altro dispositivo non supporta questo tipo di trasmissione."},
            {"unreachable-server", "Impossibile raggiungere il server."},
            {"unreachable-device", "Impossibile raggiungere il dispositivo."},
            {"unanswered", "Il server non ha risposto."},
            {"tls-failed", "Impossibile stabilire una connessione protetta."},
            {"certificate-changed", "Questo server non corrisponde a quello a cui ti eri connesso prima."},
            {"certificate-not-named", "Questo non è il server per cui è stata creata questa connessione."},
            {"empty-credential", "Inserisci prima nome utente e password."},
            {"server-offline", "Il server è offline."},
            {"resource-locked", "Questa cartella è bloccata con PIN."},
            {"clipboard-empty", "Gli appunti sul server sono vuoti."},
            {"share-paused", "Android ha sospeso la condivisione su questo telefono. Riprenderà quando l'app verrà aperta sul telefono."},
            {"session-replaced", "Questo dispositivo è connesso da un'altra copia del programma. Chiudi l'altra copia per ripristinare la connessione qui."},
            {"e2e-missing", "Questo dispositivo non può ancora ricevere contenuti protetti."},
            {"no-other-device", "Non hai ancora nessun altro dispositivo in questo account. Accedi prima su un altro dispositivo."},
            {"e2e-missing-peer", "Il dispositivo che ha questo contenuto non può ancora inviarlo protetto."},
            {"key-changed", "La chiave di protezione di questo dispositivo è cambiata."},
            {"server-no-e2e", "Questo server non supporta contenuti protetti."},
            {"sealed-failed", "Impossibile aprire su questo dispositivo."},
            {"format-unsupported", "Questo formato è più recente di quello supportato da questo programma. Non è stato importato nulla. Usa un programma compatibile."},
            {"admin-disabled", "L'amministrazione remota è disattivata su questo server. Attivala nelle impostazioni del server, sul computer del server stesso."},
            {"not-found", "Sul server non sono ancora salvate impostazioni standard per questo programma. Salvale prima."},
            {"invalid-payload", "Il server non ha accettato queste impostazioni: sono danneggiate o troppo grandi."},
            {"app-id-mismatch", "Questo server non conserva le impostazioni di questo programma per questo account."},
            {"version-incompatible", "Il server non supporta questa versione del formato delle impostazioni."},
            {"settings-not-addressed", "Questo dispositivo è stato aggiunto dopo il salvataggio delle impostazioni standard, quindi non può aprirle. Salva di nuovo le impostazioni standard da un dispositivo che le ha già."},
            {"ended", "La trasmissione è terminata."},
            {"refused", "Il server ha rifiutato la richiesta."}
        }
        Dim ui As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"door_button", "Perché non si connette?.."},
            {"dialog_title", "Diagnosi di connessione"},
            {"what_happened", "Cosa è successo:"},
            {"what_to_try", "Cosa provare:"},
            {"btn_next_step", "Passaggio successivo"},
            {"btn_details", "Dettagli"},
            {"btn_copy", "Copia"},
            {"btn_close", "Chiudi"},
            {"btn_open_settings", "Apri impostazioni di Windows"},
            {"check_visibility", "Il mio server è visibile dall'esterno?"},
            {"checking", "Controllo in corso.."},
            {"reachable", "Raggiungibile da Internet."},
            {"not_reachable", "I dispositivi fuori casa non riescono ancora a raggiungere questo PC."},
            {"could_not_check", "Impossibile verificare la visibilità ora."},
            {"likely_causes", "Controlla di aver inserito l'indirizzo esterno (non solo quello di casa), consenti questo PC nelle impostazioni del router domestico (scegli un altro numero se un altro PC in casa usa già questo) oppure chiedi al tuo gestore internet se le connessioni in entrata sono bloccate."},
            {"codes_copied", "Codici di diagnosi copiati negli appunti."},
            {"diagnosis_running", "Verifica della connessione.."},
            {"diagnosis_codes", "Codici"},
            {"diagnosis_no_settings_page", "Questo passaggio non ha una pagina delle impostazioni di Windows."}
        }
        AddLocale("it", steps, msgs, ui)
    End Sub

    ' --- 8. JAPANESE ---
    Private Sub InitializeJapanese()
        Dim steps As New Dictionary(Of ConnectionDiagnosisStep, String) From {
            {ConnectionDiagnosisStep.PcAsleep, "サーバーが稼働している機器の電源を入れ、スリープしないように設定してください。"},
            {ConnectionDiagnosisStep.AddressLan, "アドレスを確認し、両方の機器が同一のWi-Fiまたはホームネットワークにあることを確認してください。"},
            {ConnectionDiagnosisStep.GuestNetwork, "ルーターのゲストネットワークではなく、メインのWi-Fiネットワークに接続してください。"},
            {ConnectionDiagnosisStep.Vpn, "この機器のVPNを一時的にオフにして再試行してください。"},
            {ConnectionDiagnosisStep.WindowsPublicNetwork, "Windows PCでこのネットワークをプライベートネットワークに設定してください。"},
            {ConnectionDiagnosisStep.IpFamily, "モバイルデータ通信など、別のネットワークをお試しください。このネットワークは、サーバーが使うネットワークアドレスの種類に対応していない可能性があります。"},
            {ConnectionDiagnosisStep.ServerInternet, "モバイルデータなどの別ネットワークから、サーバーが応答するか確認してください。"},
            {ConnectionDiagnosisStep.PortForward, "ルーターの設定でサーバーのポートをこのPCに転送してください。"},
            {ConnectionDiagnosisStep.DeviceClock, "この機器の日時を正しく設定するか、自動設定を有効にしてください。"},
            {ConnectionDiagnosisStep.Certificate, "新しい証明書の指紋を確認するか、サーバー管理者に問い合わせてください。"},
            {ConnectionDiagnosisStep.Credentials, "ログイン名とパスワードを確認して再入力してください。"},
            {ConnectionDiagnosisStep.SignInRate, "数秒待ってから再試行してください（アクセス頻度制限）。"},
            {ConnectionDiagnosisStep.Invitation, "招待を確認するか、新しい招待を要求してください。誤りがあるか、すでに使用済みまたは取り消されている可能性があります。"},
            {ConnectionDiagnosisStep.DeviceRemoved, "アカウントに再度サインインして、この機器を再登録してください。"},
            {ConnectionDiagnosisStep.Operator, "サーバー管理者に問い合わせてください。"}
        }
        Dim msgs As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"bad-credentials", "ログイン名またはパスワードが正しくありません。"},
            {"bad-credentials-code", "ログイン名またはワンタイムコードが正しくありません。"},
            {"device-revoked", "この機器はアカウントから削除されました。"},
            {"signed-out", "パスワードが変更されたため、サインアウトされました。"},
            {"version-unsupported", "アプリとサーバーで交換バージョンの不一致があります。"},
            {"tls-required", "サーバーは保護された接続のみを受け入れます。"},
            {"id-collision", "サーバー上に同じ番号の別機器がすでに存在します。"},
            {"capacity", "サーバーの制限に達しました。"},
            {"port-unavailable", "このフォルダーに使用できる空きポートがありません。"},
            {"unavailable", "機器またはサーバーが現在利用できません。"},
            {"rate-limited", "短時間の試行回数が多すぎます。"},
            {"protection-unsupported", "このフォルダーはPINでロックされています。"},
            {"invitation-invalid", "この招待は無効です。"},
            {"login-taken", "このログイン名は既に使用されています。"},
            {"password-policy", "パスワードが簡単すぎます。"},
            {"limit-reached", "サーバーの設定上限に達しました。"},
            {"limit-reached-clipboard", "このサーバーはこのサイズのクリップボードを受け入れません。"},
            {"no-receiver-file", "対象デバイスが受信ファイルを受け付けていません。そのデバイスでファイル受信を有効にしてください。"},
            {"limit-reached-file", "サーバーはこれらのファイルを保持できません。サイズ上限を超えているか、転送キューがいっぱいです。"},
            {"capacity-file", "サーバーは現在混み合っています。しばらくしてから再送信してください。"},
            {"not-permitted", "ゲストアカウントではこの操作を実行できません。"},
            {"declined", "相手の機器がキャストを拒否しました。"},
            {"timeout", "相手の機器から時間内に応答がありませんでした。"},
            {"unsupported", "相手の機器はこの配信の再生に対応していません。"},
            {"unreachable-server", "サーバーに接続できません。"},
            {"unreachable-device", "機器に接続できません。"},
            {"unanswered", "サーバーから応答がありませんでした。"},
            {"tls-failed", "保護された接続を確立できませんでした。"},
            {"certificate-changed", "このサーバーは以前接続したものと一致しません。"},
            {"certificate-not-named", "これは、この接続が作成された対象のサーバーではありません。"},
            {"empty-credential", "まずログイン名とパスワードを入力してください。"},
            {"server-offline", "サーバーはオフラインです。"},
            {"resource-locked", "フォルダーはPINでロックされています。"},
            {"clipboard-empty", "サーバー上のクリップボードは空です。"},
            {"share-paused", "Androidがこのスマートフォンでの共有を一時停止しました。スマートフォンでアプリを開くと再開します。"},
            {"session-replaced", "このデバイスはプログラムの別のコピーから接続されています。ここで接続を回復するには、もう一方のコピーを閉じてください。"},
            {"e2e-missing", "この機器は保護されたコンテンツを受信できません。"},
            {"no-other-device", "このアカウントにはまだ他のデバイスがありません。先に別のデバイスでサインインしてください。"},
            {"e2e-missing-peer", "このコンテンツを持つ機器は、まだ保護した状態で送信できません。"},
            {"key-changed", "この機器の保護キーが変更されました。"},
            {"server-no-e2e", "このサーバーは保護されたコンテンツを送信できません。"},
            {"sealed-failed", "この機器では開けませんでした。"},
            {"format-unsupported", "この形式は、このプログラムが対応しているものより新しい形式です。何もインポートされませんでした。互換性のあるプログラムを使用してください。"},
            {"admin-disabled", "このサーバーではリモート管理がオフになっています。サーバーのコンピューター上で、サーバーの設定からオンにしてください。"},
            {"not-found", "このプログラムの標準設定はまだサーバーに保存されていません。先に保存してください。"},
            {"invalid-payload", "サーバーはこの設定を受け付けませんでした。設定が壊れているか、大きすぎます。"},
            {"app-id-mismatch", "このサーバーは、このアカウントのこのプログラムの設定を保存しません。"},
            {"version-incompatible", "サーバーはこのバージョンの設定形式に対応していません。"},
            {"settings-not-addressed", "このデバイスは標準設定の保存後に追加されたため、開くことができません。その設定をすでに持つデバイスから標準設定をもう一度保存してください。"},
            {"ended", "配信は終了しました。"},
            {"refused", "サーバーが接続を拒否しました。"}
        }
        Dim ui As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"door_button", "接続できない原因を調べる.."},
            {"dialog_title", "接続診断"},
            {"what_happened", "発生した現象:"},
            {"what_to_try", "対処方法:"},
            {"btn_next_step", "次のステップ"},
            {"btn_details", "詳細"},
            {"btn_copy", "コピー"},
            {"btn_close", "閉じる"},
            {"btn_open_settings", "Windowsの設定を開く"},
            {"check_visibility", "外部からサーバーが見えるか確認"},
            {"checking", "確認中..."},
            {"reachable", "インターネットから接続可能です。"},
            {"not_reachable", "家の外にあるデバイスからはまだこの PC に届きません。"},
            {"could_not_check", "現在外部からの接続確認ができません。"},
            {"likely_causes", "自宅内専用ではなく外部アドレスが入力されているか確認し、家庭用ルーターでこの PC への接続を許可するか（家の別の PC が同じ番号を使っている場合は別の番号を選んでください）、外部からの接続が制限されていないかインターネット事業者に確認してください。"},
            {"codes_copied", "診断コードをクリップボードにコピーしました。"},
            {"diagnosis_running", "接続を確認しています.."},
            {"diagnosis_codes", "コード"},
            {"diagnosis_no_settings_page", "この手順に対応する Windows 設定ページはありません。"}
        }
        AddLocale("ja", steps, msgs, ui)
    End Sub

    ' --- 9. KOREAN ---
    Private Sub InitializeKorean()
        Dim steps As New Dictionary(Of ConnectionDiagnosisStep, String) From {
            {ConnectionDiagnosisStep.PcAsleep, "서버가 실행 중인 기기를 켜고 절전 모드로 들어가지 않도록 설정하세요."},
            {ConnectionDiagnosisStep.AddressLan, "주소를 확인하고 두 기기가 동일한 Wi-Fi 또는 홈 네트워크에 있는지 확인하세요."},
            {ConnectionDiagnosisStep.GuestNetwork, "공유기의 게스트 네트워크 대신 기본 Wi-Fi 네트워크에 연결하세요."},
            {ConnectionDiagnosisStep.Vpn, "이 기기의 VPN을 잠시 끄고 다시 시도하세요."},
            {ConnectionDiagnosisStep.WindowsPublicNetwork, "Windows 컴퓨터에서 이 네트워크를 개인 네트워크로 설정하세요."},
            {ConnectionDiagnosisStep.IpFamily, "모바일 데이터 등 다른 네트워크를 사용해 보세요. 현재 네트워크에서 서버가 사용하는 네트워크 주소 유형을 지원하지 않을 수 있습니다."},
            {ConnectionDiagnosisStep.ServerInternet, "모바일 데이터 등 다른 네트워크에서 서버가 인터넷으로 응답하는지 확인하세요."},
            {ConnectionDiagnosisStep.PortForward, "공유기 설정에서 서버 포트를 이 컴퓨터로 포트포워딩하세요."},
            {ConnectionDiagnosisStep.DeviceClock, "이 기기의 날짜와 시간을 올바르게 설정하거나 자동 시간 설정을 켜세요."},
            {ConnectionDiagnosisStep.Certificate, "새 서버 인증서 지문을 확인하거나 서버 관리자에게 문의하세요."},
            {ConnectionDiagnosisStep.Credentials, "아이디와 비밀번호를 확인하고 다시 입력하세요."},
            {ConnectionDiagnosisStep.SignInRate, "몇 초 기다린 후 다시 시도하세요(시도 횟수 제한)."},
            {ConnectionDiagnosisStep.Invitation, "초대를 확인하거나 새 초대를 요청하세요. 이 초대는 잘못되었거나 이미 사용되었거나 철회되었을 수 있습니다."},
            {ConnectionDiagnosisStep.DeviceRemoved, "계정에 다시 로그인하여 이 기기를 다시 추가하세요."},
            {ConnectionDiagnosisStep.Operator, "서버 관리자에게 문의하세요."}
        }
        Dim msgs As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"bad-credentials", "아이디 또는 비밀번호가 잘못되었습니다."},
            {"bad-credentials-code", "아이디 또는 일회용 코드가 잘못되었습니다."},
            {"device-revoked", "이 기기는 계정에서 삭제되었습니다."},
            {"signed-out", "비밀번호가 변경되어 로그아웃되었습니다."},
            {"version-unsupported", "프로그램과 서버의 교환 프로토콜 버전이 다릅니다."},
            {"tls-required", "서버는 보안 연결만 허용합니다."},
            {"id-collision", "서버에 이미 동일한 번호의 기기가 등록되어 있습니다."},
            {"capacity", "서버 용량 한도에 도달했습니다."},
            {"port-unavailable", "이 폴더에 사용할 수 있는 포트가 서버에 없습니다."},
            {"unavailable", "기기 또는 서버를 현재 사용할 수 없습니다."},
            {"rate-limited", "시도 횟수가 너무 많습니다."},
            {"protection-unsupported", "이 폴더는 PIN으로 잠겨 있습니다."},
            {"invitation-invalid", "이 초대는 유효하지 않습니다."},
            {"login-taken", "이미 사용 중인 아이디입니다."},
            {"password-policy", "비밀번호가 너무 단순합니다."},
            {"limit-reached", "서버 제한 한도에 도달했습니다."},
            {"limit-reached-clipboard", "이 서버는 이 크기의 클립보드를 허용하지 않습니다."},
            {"no-receiver-file", "대상 기기가 수신 파일을 허용하지 않습니다. 해당 기기에서 파일 수신을 켜세요."},
            {"limit-reached-file", "서버가 이 파일들을 보관할 수 없습니다. 크기 제한을 초과했거나 전송 대기열이 가득 찼습니다."},
            {"capacity-file", "서버가 지금 바쁩니다. 나중에 파일을 다시 보내 보세요."},
            {"not-permitted", "게스트 계정에서는 이 작업을 수행할 수 없습니다."},
            {"declined", "상대 기기가 전송(cast)을 수락하지 않았습니다."},
            {"timeout", "상대 기기가 제시간에 응답하지 않았습니다."},
            {"unsupported", "상대 기기에서 이 방송 재생을 지원하지 않습니다."},
            {"unreachable-server", "서버에 연결할 수 없습니다."},
            {"unreachable-device", "기기에 연결할 수 없습니다."},
            {"unanswered", "서버가 응답하지 않았습니다."},
            {"tls-failed", "보안 연결을 설정할 수 없습니다."},
            {"certificate-changed", "이전에 연결했던 서버와 일치하지 않습니다."},
            {"certificate-not-named", "이 연결이 만들어진 대상 서버가 아닙니다."},
            {"empty-credential", "먼저 아이디와 비밀번호를 입력하세요."},
            {"server-offline", "서버가 오프라인 상태입니다."},
            {"resource-locked", "폴더가 PIN으로 잠겨 있습니다."},
            {"clipboard-empty", "서버 클립보드가 비어 있습니다."},
            {"share-paused", "Android에서 이 휴대폰의 공유를 일시 중지했습니다. 휴대폰에서 앱을 열면 계속됩니다."},
            {"session-replaced", "이 기기는 프로그램의 다른 복사본에서 연결되어 있습니다. 여기서 연결을 복원하려면 다른 복사본을 닫으세요."},
            {"e2e-missing", "이 기기는 아직 보호된 콘텐츠를 수신할 수 없습니다."},
            {"no-other-device", "이 계정에 아직 다른 기기가 없습니다. 먼저 다른 기기에서 로그인하세요."},
            {"e2e-missing-peer", "이 콘텐츠를 가진 기기는 아직 보호된 상태로 보낼 수 없습니다."},
            {"key-changed", "이 기기의 보안 키가 변경되었습니다."},
            {"server-no-e2e", "이 서버는 보호된 콘텐츠를 전달할 수 없습니다."},
            {"sealed-failed", "이 기기에서 열 수 없습니다."},
            {"format-unsupported", "이 형식은 이 프로그램이 지원하는 것보다 새로운 형식입니다. 아무것도 가져오지 않았습니다. 호환되는 프로그램을 사용하세요."},
            {"admin-disabled", "이 서버에서는 원격 관리가 꺼져 있습니다. 서버 컴퓨터에서 서버 설정을 열어 켜세요."},
            {"not-found", "이 프로그램의 표준 설정이 아직 서버에 저장되지 않았습니다. 먼저 저장하세요."},
            {"invalid-payload", "서버가 이 설정을 받지 않았습니다. 설정이 손상되었거나 너무 큽니다."},
            {"app-id-mismatch", "이 서버는 이 계정의 이 프로그램 설정을 보관하지 않습니다."},
            {"version-incompatible", "서버가 이 버전의 설정 형식을 지원하지 않습니다."},
            {"settings-not-addressed", "이 기기는 표준 설정이 저장된 후에 추가되어 열 수 없습니다. 해당 설정이 이미 있는 기기에서 표준 설정을 다시 저장하세요."},
            {"ended", "방송이 종료되었습니다."},
            {"refused", "서버가 요청을 거부했습니다."}
        }
        Dim ui As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"door_button", "연결되지 않는 이유 확인.."},
            {"dialog_title", "연결 진단"},
            {"what_happened", "발생한 문제:"},
            {"what_to_try", "권장 해결 방법:"},
            {"btn_next_step", "다음 단계"},
            {"btn_details", "자세히"},
            {"btn_copy", "복사"},
            {"btn_close", "닫기"},
            {"btn_open_settings", "Windows 설정 열기"},
            {"check_visibility", "내 서버 외부 연결 가능 여부 확인"},
            {"checking", "확인 중..."},
            {"reachable", "인터넷에서 접근 가능합니다."},
            {"not_reachable", "집 밖의 기기에서는 아직 이 PC에 닿을 수 없습니다."},
            {"could_not_check", "현재 외부 접근성을 확인할 수 없습니다."},
            {"likely_causes", "집 안 전용 주소가 아닌 외부 주소를 입력했는지 확인하고, 가정용 공유기 설정에서 이 PC로의 연결을 허용하거나(집의 다른 PC가 이미 이 번호를 쓰고 있다면 다른 번호를 선택하세요), 외부 연결이 막혀 있는지 인터넷 제공업체에 문의하세요."},
            {"codes_copied", "진단 코드가 클립보드에 복사되었습니다."},
            {"diagnosis_running", "연결을 확인하는 중.."},
            {"diagnosis_codes", "코드"},
            {"diagnosis_no_settings_page", "이 단계에는 Windows 설정 페이지가 없습니다."}
        }
        AddLocale("ko", steps, msgs, ui)
    End Sub

    ' --- 10. POLISH ---
    Private Sub InitializePolish()
        Dim steps As New Dictionary(Of ConnectionDiagnosisStep, String) From {
            {ConnectionDiagnosisStep.PcAsleep, "Włącz i wybudź urządzenie z serwerem, aby nie przechodziło w stan uśpienia."},
            {ConnectionDiagnosisStep.AddressLan, "Sprawdź adres i upewnij się, że oba urządzenia są w tej samej sieci Wi-Fi."},
            {ConnectionDiagnosisStep.GuestNetwork, "Połącz się z główną siecią Wi-Fi, a nie z siecią gościnną routera."},
            {ConnectionDiagnosisStep.Vpn, "Wyłącz na chwilę VPN na tym urządzeniu i spróbuj ponownie."},
            {ConnectionDiagnosisStep.WindowsPublicNetwork, "Na komputerze z systemem Windows zmień typ sieci na prywatną."},
            {ConnectionDiagnosisStep.IpFamily, "Wypróbuj inną sieć, na przykład internet mobilny. Ta sieć może nie obsługiwać rodzaju adresu sieciowego używanego przez serwer."},
            {ConnectionDiagnosisStep.ServerInternet, "Z innej sieci sprawdź, czy serwer odpowiada z Internetu."},
            {ConnectionDiagnosisStep.PortForward, "W ustawieniach routera przekieruj port serwera na ten komputer."},
            {ConnectionDiagnosisStep.DeviceClock, "Ustaw prawidłową datę i godzinę na tym urządzeniu."},
            {ConnectionDiagnosisStep.Certificate, "Potwierdź nowy odcisk palca serwera lub skontaktuj się z administratorem."},
            {ConnectionDiagnosisStep.Credentials, "Sprawdź login i hasło, a następnie spróbuj ponownie."},
            {ConnectionDiagnosisStep.SignInRate, "Odczekaj kilka sekund i spróbuj ponownie (limit zapytań)."},
            {ConnectionDiagnosisStep.Invitation, "Sprawdź zaproszenie lub poproś o nowe: to może być nieprawidłowe, już użyte lub wycofane."},
            {ConnectionDiagnosisStep.DeviceRemoved, "Zaloguj się ponownie do konta, aby dodać to urządzenie."},
            {ConnectionDiagnosisStep.Operator, "Skontaktuj się z administratorem serwera."}
        }
        Dim msgs As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"bad-credentials", "Nieprawidłowy login lub hasło."},
            {"bad-credentials-code", "Nieprawidłowy login lub kod jednorazowy."},
            {"device-revoked", "To urządzenie zostało usunięte z konta."},
            {"signed-out", "Hasło zostało zmienione, urządzenie zostało wylogowane."},
            {"version-unsupported", "Program i serwer używają różnych wersji wymiany."},
            {"tls-required", "Serwer wymaga połączenia szyfrowanego."},
            {"id-collision", "Serwer rozpoznaje już inne urządzenie o tym numerze."},
            {"capacity", "Osiągnięto limit pojemności serwera."},
            {"port-unavailable", "Serwer nie ma wolnego portu dla tego folderu."},
            {"unavailable", "Urządzenie lub serwer jest obecnie niedostępny."},
            {"rate-limited", "Zbyt wiele prób z rzędu."},
            {"protection-unsupported", "Ten folder jest zablokowany kodem PIN."},
            {"invitation-invalid", "To zaproszenie jest nieprawidłowe."},
            {"login-taken", "Ten login jest już zajęty."},
            {"password-policy", "Hasło jest zbyt proste."},
            {"limit-reached", "Osiągnięto limit na serwerze."},
            {"limit-reached-clipboard", "Serwer nie akceptuje schowka o tym rozmiarze."},
            {"no-receiver-file", "Urządzenie docelowe nie przyjmuje przychodzących plików. Włącz odbieranie plików na tym urządzeniu."},
            {"limit-reached-file", "Serwer nie może przechować tych plików: przekraczają limit rozmiaru lub kolejka transferu jest pełna."},
            {"capacity-file", "Serwer jest teraz zajęty. Spróbuj wysłać pliki później."},
            {"not-permitted", "Konto gościa nie ma uprawnień do tej operacji."},
            {"declined", "Drugie urządzenie odrzuciło transmisję."},
            {"timeout", "Drugie urządzenie nie odpowiedziało na czas."},
            {"unsupported", "Drugie urządzenie nie obsługuje tego typu transmisji."},
            {"unreachable-server", "Nie można nawiązać połączenia z serwerem."},
            {"unreachable-device", "Nie można nawiązać połączenia z urządzeniem."},
            {"unanswered", "Serwer nie odpowiedział."},
            {"tls-failed", "Nie udało się nawiązać bezpiecznego połączenia."},
            {"certificate-changed", "Ten serwer różni się od połączonego wcześniej."},
            {"certificate-not-named", "To nie jest serwer, dla którego utworzono to połączenie."},
            {"empty-credential", "Najpierw wprowadź login i hasło."},
            {"server-offline", "Serwer jest offline."},
            {"resource-locked", "Folder jest zablokowany kodem PIN."},
            {"clipboard-empty", "Schowek na serwerze jest pusty."},
            {"share-paused", "System Android wstrzymał udostępnianie na tym telefonie. Zostanie wznowione po otwarciu aplikacji na telefonie."},
            {"session-replaced", "To urządzenie jest połączone z innej kopii programu. Zamknij drugą kopię, aby przywrócić połączenie tutaj."},
            {"e2e-missing", "To urządzenie nie obsługuje jeszcze chronionej zawartości."},
            {"no-other-device", "Nie masz jeszcze innego urządzenia na tym koncie. Najpierw zaloguj się na innym urządzeniu."},
            {"e2e-missing-peer", "Urządzenie z tą zawartością nie potrafi jeszcze wysyłać jej w formie chronionej."},
            {"key-changed", "Klucz zabezpieczeń tego urządzenia uległ zmianie."},
            {"server-no-e2e", "Ten serwer nie obsługuje chronionej zawartości."},
            {"sealed-failed", "Nie udało się otworzyć na tym urządzeniu."},
            {"format-unsupported", "Ten format jest nowszy, niż obsługuje ten program. Nic nie zaimportowano. Użyj zgodnego programu."},
            {"admin-disabled", "Zdalne administrowanie jest na tym serwerze wyłączone. Włącz je w ustawieniach serwera, na samym komputerze serwera."},
            {"not-found", "Na serwerze nie zapisano jeszcze ustawień standardowych tego programu. Najpierw je zapisz."},
            {"invalid-payload", "Serwer nie przyjął tych ustawień: są uszkodzone lub zbyt duże."},
            {"app-id-mismatch", "Ten serwer nie przechowuje ustawień tego programu dla tego konta."},
            {"version-incompatible", "Serwer nie obsługuje tej wersji formatu ustawień."},
            {"settings-not-addressed", "To urządzenie zostało dodane po zapisaniu ustawień standardowych, więc nie może ich otworzyć. Zapisz ustawienia standardowe ponownie z urządzenia, które już je ma."},
            {"ended", "Transmisja zakończyła się."},
            {"refused", "Serwer odrzucił żądanie."}
        }
        Dim ui As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"door_button", "Dlaczego się nie łączy?.."},
            {"dialog_title", "Diagnostyka połączenia"},
            {"what_happened", "Co się stało:"},
            {"what_to_try", "Co zrobić:"},
            {"btn_next_step", "Następny krok"},
            {"btn_details", "Szczegóły"},
            {"btn_copy", "Kopiuj"},
            {"btn_close", "Zamknij"},
            {"btn_open_settings", "Otwórz ustawienia systemu Windows"},
            {"check_visibility", "Czy mój serwer jest widoczny z zewnątrz"},
            {"checking", "Sprawdzanie..."},
            {"reachable", "Dostępny z Internetu."},
            {"not_reachable", "Urządzenia spoza domu nie mogą jeszcze dotrzeć do tego komputera."},
            {"could_not_check", "Nie można teraz sprawdzić dostępności."},
            {"likely_causes", "Sprawdź, czy wpisano adres zewnętrzny (nie tylko domowy), zezwól na dostęp do tego komputera w ustawieniach domowego routera (wybierz inny numer, jeśli inny komputer w domu już używa tego) lub zapytaj dostawcę internetu, czy połączenia przychodzące nie są blokowane."},
            {"codes_copied", "Kody diagnostyczne skopiowano do schowka."},
            {"diagnosis_running", "Sprawdzanie połączenia.."},
            {"diagnosis_codes", "Kody"},
            {"diagnosis_no_settings_page", "Ten krok nie ma strony ustawień systemu Windows."}
        }
        AddLocale("pl", steps, msgs, ui)
    End Sub

    ' --- 11. PORTUGUESE ---
    Private Sub InitializePortuguese()
        Dim steps As New Dictionary(Of ConnectionDiagnosisStep, String) From {
            {ConnectionDiagnosisStep.PcAsleep, "Ligue e ative o dispositivo que executa o servidor para evitar que ele suspenda."},
            {ConnectionDiagnosisStep.AddressLan, "Verifique o endereço e certifique-se de que ambos os dispositivos estejam na mesma rede Wi-Fi."},
            {ConnectionDiagnosisStep.GuestNetwork, "Conecte-se à rede Wi-Fi principal, não à rede de convidados do roteador."},
            {ConnectionDiagnosisStep.Vpn, "Desative a VPN neste dispositivo por um momento e tente novamente."},
            {ConnectionDiagnosisStep.WindowsPublicNetwork, "No computador Windows, altere esta rede para privada."},
            {ConnectionDiagnosisStep.IpFamily, "Tente outra rede, por exemplo, os dados móveis. Esta rede talvez não aceite o tipo de endereço de rede que o servidor usa."},
            {ConnectionDiagnosisStep.ServerInternet, "A partir de outra rede, verifique se o servidor responde pela Internet."},
            {ConnectionDiagnosisStep.PortForward, "Nas configurações do roteador, encaminhe a porta do servidor para este computador."},
            {ConnectionDiagnosisStep.DeviceClock, "Defina a data e a hora corretas neste dispositivo."},
            {ConnectionDiagnosisStep.Certificate, "Confirme a nova impressão digital do servidor ou consulte o administrador."},
            {ConnectionDiagnosisStep.Credentials, "Verifique o usuário e digite a senha novamente."},
            {ConnectionDiagnosisStep.SignInRate, "Aguarde alguns segundos e tente novamente (limite de tentativas)."},
            {ConnectionDiagnosisStep.Invitation, "Verifique o convite ou solicite um novo: este pode estar incorreto, já usado ou revogado."},
            {ConnectionDiagnosisStep.DeviceRemoved, "Entre na conta novamente para adicionar este dispositivo de volta."},
            {ConnectionDiagnosisStep.Operator, "Consulte o administrador do servidor."}
        }
        Dim msgs As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"bad-credentials", "Usuário ou senha incorretos."},
            {"bad-credentials-code", "Usuário ou código de uso único incorretos."},
            {"device-revoked", "Este dispositivo foi removido da conta."},
            {"signed-out", "A senha foi alterada e este dispositivo foi desconectado."},
            {"version-unsupported", "O aplicativo e o servidor usam versões de troca diferentes."},
            {"tls-required", "O servidor aceita apenas conexões protegidas."},
            {"id-collision", "O servidor já conhece outro dispositivo com esse identificador."},
            {"capacity", "O servidor atingiu o limite de capacidade."},
            {"port-unavailable", "O servidor não tem portas livres para esta pasta."},
            {"unavailable", "Dispositivo ou servidor indisponível no momento."},
            {"rate-limited", "Muitas tentativas consecutivas."},
            {"protection-unsupported", "Esta pasta está protegida por PIN."},
            {"invitation-invalid", "Este convite é inválido."},
            {"login-taken", "Este nome de usuário já está em uso."},
            {"password-policy", "A senha é muito simples."},
            {"limit-reached", "Um limite no servidor foi atingido."},
            {"limit-reached-clipboard", "O servidor não aceita uma área de transferência deste tamanho."},
            {"no-receiver-file", "O dispositivo de destino não aceita arquivos recebidos. Ative o recebimento de arquivos nesse dispositivo."},
            {"limit-reached-file", "O servidor não pode guardar esses arquivos: eles excedem o limite de tamanho ou a fila de transferência está cheia."},
            {"capacity-file", "O servidor está ocupado no momento. Tente enviar os arquivos novamente mais tarde."},
            {"not-permitted", "Uma conta de convidado não pode fazer isso."},
            {"declined", "O outro dispositivo recusou a transmissão."},
            {"timeout", "O outro dispositivo não respondeu a tempo."},
            {"unsupported", "O outro dispositivo não suporta esta transmissão."},
            {"unreachable-server", "Não foi possível conectar ao servidor."},
            {"unreachable-device", "Não foi possível conectar ao dispositivo."},
            {"unanswered", "O servidor não respondeu."},
            {"tls-failed", "Não foi possível estabelecer uma conexão protegida."},
            {"certificate-changed", "Este servidor não coincide com o conectado anteriormente."},
            {"certificate-not-named", "Este não é o servidor para o qual esta conexão foi feita."},
            {"empty-credential", "Digite primeiro o usuário e a senha."},
            {"server-offline", "O servidor está offline."},
            {"resource-locked", "A pasta está bloqueada por PIN."},
            {"clipboard-empty", "A área de transferência no servidor está vazia."},
            {"share-paused", "O Android pausou o compartilhamento neste telefone. Ele continuará quando o aplicativo for aberto no telefone."},
            {"session-replaced", "Este dispositivo está conectado a partir de outra cópia do programa. Feche a outra cópia para restaurar a conexão aqui."},
            {"e2e-missing", "Este dispositivo ainda não pode receber conteúdo protegido."},
            {"no-other-device", "Você ainda não tem outro dispositivo nesta conta. Entre nele em outro dispositivo primeiro."},
            {"e2e-missing-peer", "O dispositivo que tem este conteúdo ainda não pode enviá-lo protegido."},
            {"key-changed", "A chave de segurança deste dispositivo mudou."},
            {"server-no-e2e", "Este servidor não suporta conteúdo protegido."},
            {"sealed-failed", "Não foi possível abrir neste dispositivo."},
            {"format-unsupported", "Este formato é mais recente do que este programa suporta. Nada foi importado. Use um programa compatível."},
            {"admin-disabled", "A administração remota está desativada neste servidor. Ative-a nas configurações do servidor, no próprio computador do servidor."},
            {"not-found", "Ainda não há configurações padrão salvas no servidor para este programa. Salve-as primeiro."},
            {"invalid-payload", "O servidor não aceitou estas configurações: elas estão danificadas ou são grandes demais."},
            {"app-id-mismatch", "Este servidor não guarda configurações deste programa para esta conta."},
            {"version-incompatible", "O servidor não oferece suporte a esta versão do formato de configurações."},
            {"settings-not-addressed", "Este dispositivo foi adicionado depois que as configurações padrão foram salvas, por isso não pode abri-las. Salve as configurações padrão novamente a partir de um dispositivo que já tenha essas configurações."},
            {"ended", "A transmissão terminou."},
            {"refused", "O servidor recusou a solicitação."}
        }
        Dim ui As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"door_button", "Por que não conecta?.."},
            {"dialog_title", "Diagnóstico de conexão"},
            {"what_happened", "O que aconteceu:"},
            {"what_to_try", "O que tentar:"},
            {"btn_next_step", "Próximo passo"},
            {"btn_details", "Detalhes"},
            {"btn_copy", "Copiar"},
            {"btn_close", "Fechar"},
            {"btn_open_settings", "Abrir configurações do Windows"},
            {"check_visibility", "Meu servidor é visível externamente?"},
            {"checking", "Verificando.."},
            {"reachable", "Acessível pela Internet."},
            {"not_reachable", "Os dispositivos fora de casa ainda não conseguem alcançar este PC."},
            {"could_not_check", "Não foi possível verificar a visibilidade agora."},
            {"likely_causes", "Verifique se você informou o endereço externo (não apenas o de casa), libere este PC nas configurações do seu roteador doméstico (escolha outro número se outro PC em casa já usa este) ou pergunte ao seu provedor de internet se conexões de fora estão bloqueadas."},
            {"codes_copied", "Códigos de diagnóstico copiados para a área de transferência."},
            {"diagnosis_running", "Verificando a conexão.."},
            {"diagnosis_codes", "Códigos"},
            {"diagnosis_no_settings_page", "Esta etapa não tem uma página de configurações do Windows."}
        }
        AddLocale("pt", steps, msgs, ui)
    End Sub

    ' --- 12. TURKISH ---
    Private Sub InitializeTurkish()
        Dim steps As New Dictionary(Of ConnectionDiagnosisStep, String) From {
            {ConnectionDiagnosisStep.PcAsleep, "Sunucuyu çalıştıran cihazı açın ve uyku moduna geçmesini engelleyin."},
            {ConnectionDiagnosisStep.AddressLan, "Adresi kontrol edin ve her iki cihazın da aynı Wi-Fi ağında olduğundan emin olun."},
            {ConnectionDiagnosisStep.GuestNetwork, "Yönlendiricinin misafir ağı yerine ana Wi-Fi ağına bağlanın."},
            {ConnectionDiagnosisStep.Vpn, "Bu cihazdaki VPN'i geçici olarak kapatıp tekrar deneyin."},
            {ConnectionDiagnosisStep.WindowsPublicNetwork, "Windows bilgisayarda bu ağı özel ağ olarak ayarlayın."},
            {ConnectionDiagnosisStep.IpFamily, "Mobil veri gibi başka bir ağ deneyin. Bu ağ, sunucunun kullandığı ağ adresi türünü desteklemiyor olabilir."},
            {ConnectionDiagnosisStep.ServerInternet, "Farklı bir ağdan sunucunun İnternet üzerinden yanıt verip vermediğini kontrol edin."},
            {ConnectionDiagnosisStep.PortForward, "Yönlendirici ayarlarında sunucu bağlantı noktasını bu bilgisayara yönlendirin."},
            {ConnectionDiagnosisStep.DeviceClock, "Bu cihazda tarih ve saati doğru ayarlayın."},
            {ConnectionDiagnosisStep.Certificate, "Sunucunun yeni parmak izini onaylayın veya yöneticiye danışın."},
            {ConnectionDiagnosisStep.Credentials, "Kullanıcı adını ve parolayı kontrol edip tekrar girin."},
            {ConnectionDiagnosisStep.SignInRate, "Birkaç saniye bekleyip tekrar deneyin (istek sıklığı sınırı)."},
            {ConnectionDiagnosisStep.Invitation, "Daveti kontrol edin veya yeni bir davet isteyin: bu davet yanlış, zaten kullanılmış veya geri çekilmiş olabilir."},
            {ConnectionDiagnosisStep.DeviceRemoved, "Bu cihazı tekrar eklemek için hesaba yeniden giriş yapın."},
            {ConnectionDiagnosisStep.Operator, "Sunucu yöneticisine başvurun."}
        }
        Dim msgs As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"bad-credentials", "Kullanıcı adı veya parola hatalı."},
            {"bad-credentials-code", "Kullanıcı adı veya tek kullanımlık kod hatalı."},
            {"device-revoked", "Bu cihaz hesaptan kaldırıldı."},
            {"signed-out", "Parola değiştirildi, bu cihazın oturumu kapatıldı."},
            {"version-unsupported", "Uygulama ve sunucu farklı değişim sürümleri kullanıyor."},
            {"tls-required", "Sunucu bunu yalnızca korumalı bağlantı üzerinden kabul eder."},
            {"id-collision", "Sunucu bu numaraya sahip başka bir cihazı zaten tanıyor."},
            {"capacity", "Sunucu kapasite sınırına ulaştı."},
            {"port-unavailable", "Sunucuda bu klasör için boş bağlantı noktası yok."},
            {"unavailable", "Cihaz veya sunucu şu anda kullanılamıyor."},
            {"rate-limited", "Üst üste çok fazla deneme yapıldı."},
            {"protection-unsupported", "Bu klasör PIN ile kilitlenmiştir."},
            {"invitation-invalid", "Bu davet geçerli değil."},
            {"login-taken", "Bu kullanıcı adı zaten alınmış."},
            {"password-policy", "Parola çok basit."},
            {"limit-reached", "Sunucuda belirlenen sınıra ulaşıldı."},
            {"limit-reached-clipboard", "Sunucu bu boyutta bir panoyu kabul etmiyor."},
            {"no-receiver-file", "Hedef cihaz gelen dosyaları kabul etmiyor. Bu cihazda dosya almayı açın."},
            {"limit-reached-file", "Sunucu bu dosyaları tutamıyor: boyut sınırını aşıyorlar veya aktarım kuyruğu dolu."},
            {"capacity-file", "Sunucu şu anda meşgul. Dosyaları daha sonra tekrar göndermeyi deneyin."},
            {"not-permitted", "Misafir hesabı bu işlemi yapamaz."},
            {"declined", "Diğer cihaz yayını kabul etmedi."},
            {"timeout", "Diğer cihaz zamanında yanıt vermedi."},
            {"unsupported", "Diğer cihaz bu yayın türünü oynatamıyor."},
            {"unreachable-server", "Sunucuya ulaşılamıyor."},
            {"unreachable-device", "Cihaza ulaşılamıyor."},
            {"unanswered", "Sunucu yanıt vermedi."},
            {"tls-failed", "Korumalı bağlantı kurulamadı."},
            {"certificate-changed", "Bu sunucu daha önce bağlandığınız sunucuyla eşleşmiyor."},
            {"certificate-not-named", "Bu, bu bağlantının oluşturulduğu sunucu değil."},
            {"empty-credential", "Önce kullanıcı adını ve parolayı girin."},
            {"server-offline", "Sunucu çevrimdışı."},
            {"resource-locked", "Klasör PIN ile kilitlenmiştir."},
            {"clipboard-empty", "Sunucudaki pano boş."},
            {"share-paused", "Android bu telefonda paylaşımı duraklattı. Uygulama telefonda açıldığında devam edecek."},
            {"session-replaced", "Bu cihaz programın başka bir kopyasından bağlı. Bağlantıyı burada geri yüklemek için diğer kopyayı kapatın."},
            {"e2e-missing", "Bu cihaz henüz korumalı içerik alamıyor."},
            {"no-other-device", "Bu hesapta henüz başka bir cihazınız yok. Önce başka bir cihazda oturum açın."},
            {"e2e-missing-peer", "Bu içeriğe sahip cihaz, onu henüz korumalı olarak gönderemiyor."},
            {"key-changed", "Bu cihazın koruma anahtarı değişti."},
            {"server-no-e2e", "Bu sunucu korumalı içerik aktaramıyor."},
            {"sealed-failed", "Bu cihazda açılamadı."},
            {"format-unsupported", "Bu biçim, bu programın desteklediğinden daha yeni. Hiçbir şey içe aktarılmadı. Uyumlu bir program kullanın."},
            {"admin-disabled", "Bu sunucuda uzaktan yönetim kapalı. Sunucunun ayarlarından, sunucu bilgisayarın başında açın."},
            {"not-found", "Sunucuda bu program için henüz standart ayar kaydedilmedi. Önce kaydedin."},
            {"invalid-payload", "Sunucu bu ayarları kabul etmedi: ayarlar bozuk ya da çok büyük."},
            {"app-id-mismatch", "Bu sunucu, bu hesap için bu programın ayarlarını tutmuyor."},
            {"version-incompatible", "Sunucu, ayar biçiminin bu sürümünü desteklemiyor."},
            {"settings-not-addressed", "Bu cihaz, standart ayarlar kaydedildikten sonra eklendiği için bunları açamıyor. Standart ayarları bu ayarlara zaten sahip olan bir cihazdan yeniden kaydedin."},
            {"ended", "Yayın sona erdi."},
            {"refused", "Sunucu isteği reddetti."}
        }
        Dim ui As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"door_button", "Neden bağlanmıyor?.."},
            {"dialog_title", "Bağlantı Tanısı"},
            {"what_happened", "Ne oldu:"},
            {"what_to_try", "Ne denenmeli:"},
            {"btn_next_step", "Sonraki adım"},
            {"btn_details", "Ayrıntılar"},
            {"btn_copy", "Kopyala"},
            {"btn_close", "Kapat"},
            {"btn_open_settings", "Windows Ayarlarını Aç"},
            {"check_visibility", "Sunucum dışarıdan görünüyor mu?"},
            {"checking", "Kontrol ediliyor..."},
            {"reachable", "İnternet üzerinden erişilebilir."},
            {"not_reachable", "Ev dışındaki cihazlar henüz bu bilgisayara ulaşamıyor."},
            {"could_not_check", "Erişilebilirlik şu anda kontrol edilemedi."},
            {"likely_causes", "Yalnızca ev adresini değil dış adresinizi yazdığınızdan emin olun, ev yönlendiricisi ayarlarında bu bilgisayara izin verin (evdeki başka bir bilgisayar bu numarayı zaten kullanıyorsa başka bir numara seçin) veya dış bağlantıların engellenip engellenmediğini internet sağlayıcınıza sorun."},
            {"codes_copied", "Tanı kodları panoya kopyalandı."},
            {"diagnosis_running", "Bağlantı denetleniyor.."},
            {"diagnosis_codes", "Kodlar"},
            {"diagnosis_no_settings_page", "Bu adım için bir Windows ayarları sayfası yok."}
        }
        AddLocale("tr", steps, msgs, ui)
    End Sub

    ' --- 13. CHINESE ---
    Private Sub InitializeChinese()
        Dim steps As New Dictionary(Of ConnectionDiagnosisStep, String) From {
            {ConnectionDiagnosisStep.PcAsleep, "打开并唤醒运行服务器的设备，并防止其进入睡眠状态。"},
            {ConnectionDiagnosisStep.AddressLan, "检查地址，并确保两台设备在同一个 Wi-Fi 或家庭网络中。"},
            {ConnectionDiagnosisStep.GuestNetwork, "连接到主 Wi-Fi 网络，而非路由器的访客网络。"},
            {ConnectionDiagnosisStep.Vpn, "在此设备上暂时关闭 VPN，然后重试。"},
            {ConnectionDiagnosisStep.WindowsPublicNetwork, "在 Windows 电脑上将此网络设置为专用网络。"},
            {ConnectionDiagnosisStep.IpFamily, "请尝试其他网络，例如移动数据网络。当前网络可能不支持服务器使用的网络地址类型。"},
            {ConnectionDiagnosisStep.ServerInternet, "从其他网络（如移动数据）检查服务器是否能从互联网响应。"},
            {ConnectionDiagnosisStep.PortForward, "在路由器设置中将服务器端口转发到此电脑。"},
            {ConnectionDiagnosisStep.DeviceClock, "在此设备上设置正确的日期和时间。"},
            {ConnectionDiagnosisStep.Certificate, "确认新的服务器指纹或咨询服务器管理员。"},
            {ConnectionDiagnosisStep.Credentials, "检查登录名并重新输入密码。"},
            {ConnectionDiagnosisStep.SignInRate, "等待几秒钟后重试（请求频率限制）。"},
            {ConnectionDiagnosisStep.Invitation, "检查邀请或请求新邀请：此邀请可能有误、已使用或已被撤回。"},
            {ConnectionDiagnosisStep.DeviceRemoved, "重新登录账户以将此设备添加回来。"},
            {ConnectionDiagnosisStep.Operator, "请联系服务器管理员。"}
        }
        Dim msgs As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"bad-credentials", "登录名或密码错误。"},
            {"bad-credentials-code", "登录名或一次性代码错误。"},
            {"device-revoked", "此设备已从账户中移除。"},
            {"signed-out", "密码已更改，此设备已退出登录。"},
            {"version-unsupported", "此程序与服务器使用的交换版本不同。"},
            {"tls-required", "服务器仅通过受保护的连接接受此操作。"},
            {"id-collision", "服务器已知存在相同编号的另一台设备。"},
            {"capacity", "服务器已达到容量限制。"},
            {"port-unavailable", "服务器没有可用于此文件夹的空闲端口。"},
            {"unavailable", "设备或服务器目前不可用。"},
            {"rate-limited", "连续尝试次数过多。"},
            {"protection-unsupported", "此文件夹已通过 PIN 锁定。"},
            {"invitation-invalid", "此邀请无效。"},
            {"login-taken", "此登录名已被使用。"},
            {"password-policy", "密码过于简单。"},
            {"limit-reached", "已达到服务器上的限制。"},
            {"limit-reached-clipboard", "此服务器不接受此大小的剪贴板。"},
            {"no-receiver-file", "目标设备不接收传入文件。请在该设备上开启接收文件。"},
            {"limit-reached-file", "服务器无法保存这些文件：它们超出了大小限制或传输队列已满。"},
            {"capacity-file", "服务器当前正忙。请稍后再试发送文件。"},
            {"not-permitted", "访客账户无法执行此操作。"},
            {"declined", "另一台设备拒绝了投屏。"},
            {"timeout", "另一台设备未及时响应。"},
            {"unsupported", "另一台设备不支持播放此类型的广播。"},
            {"unreachable-server", "无法连接到服务器。"},
            {"unreachable-device", "无法连接到设备。"},
            {"unanswered", "服务器未响应。"},
            {"tls-failed", "无法建立受保护的连接。"},
            {"certificate-changed", "此服务器与之前连接的服务器不一致。"},
            {"certificate-not-named", "这不是创建此连接所针对的服务器。"},
            {"empty-credential", "请先输入登录名和密码。"},
            {"server-offline", "服务器处于离线状态。"},
            {"resource-locked", "此文件夹已锁定。"},
            {"clipboard-empty", "服务器上的剪贴板为空。"},
            {"share-paused", "Android 已在此手机上暂停共享。在手机上打开应用后将继续。"},
            {"session-replaced", "此设备已通过程序的另一个副本连接。请关闭另一个副本以在此处恢复连接。"},
            {"e2e-missing", "此设备尚无法接收受保护内容。"},
            {"no-other-device", "此账户中还没有您的其他设备。请先在另一台设备上登录。"},
            {"e2e-missing-peer", "拥有此内容的设备尚无法以受保护方式发送。"},
            {"key-changed", "此设备的保护密钥已更改。"},
            {"server-no-e2e", "此服务器无法传输受保护内容。"},
            {"sealed-failed", "无法在此设备上打开。"},
            {"format-unsupported", "此格式比本程序支持的格式更新。未导入任何内容。请使用兼容的程序。"},
            {"admin-disabled", "此服务器已关闭远程管理。请在服务器本机上，通过服务器的设置将其开启。"},
            {"not-found", "服务器上还没有保存此程序的标准设置。请先保存。"},
            {"invalid-payload", "服务器未接受这些设置：设置已损坏或过大。"},
            {"app-id-mismatch", "此服务器不为此账户保存此程序的设置。"},
            {"version-incompatible", "服务器不支持此版本的设置格式。"},
            {"settings-not-addressed", "此设备是在保存标准设置之后添加的，因此无法打开它。请从已有这些设置的设备重新保存标准设置。"},
            {"ended", "广播已结束。"},
            {"refused", "服务器拒绝了此请求。"}
        }
        Dim ui As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"door_button", "为什么连不上？.."},
            {"dialog_title", "连接诊断"},
            {"what_happened", "发生了什么："},
            {"what_to_try", "建议尝试："},
            {"btn_next_step", "下一步"},
            {"btn_details", "详细信息"},
            {"btn_copy", "复制"},
            {"btn_close", "关闭"},
            {"btn_open_settings", "打开 Windows 设置"},
            {"check_visibility", "我的服务器是否可从外部访问"},
            {"checking", "正在检查.."},
            {"reachable", "可以从互联网访问。"},
            {"not_reachable", "家外的设备暂时还无法连接到此电脑。"},
            {"could_not_check", "当前无法检查可访问性。"},
            {"likely_causes", "请确认填入的是外部地址（而非仅限家内的地址），在家用路由器设置中允许外部访问此电脑（如果家中另一台电脑已占用此编号，请改选其他编号），或向网络运营商确认是否拦截了外部连接。"},
            {"codes_copied", "诊断代码已复制到剪贴板。"},
            {"diagnosis_running", "正在检查连接.."},
            {"diagnosis_codes", "代码"},
            {"diagnosis_no_settings_page", "此步骤没有对应的 Windows 设置页面。"}
        }
        AddLocale("zh", steps, msgs, ui)
    End Sub

    ' --- 14. the four interface languages of the programs that the table does not carry (ar, hi, bn, ur) ---
    ' Only the row `format-unsupported` is translated for them; every other row and every step reads as English there, as before
    ' (NormalizeLocale accepts the code, GetStepText and GetUiText fall back to English).
    ' --- 14. ARABIC (interface language, RTL) ---
    Private Sub InitializeArabic()
        Dim steps As New Dictionary(Of ConnectionDiagnosisStep, String) From {
            {ConnectionDiagnosisStep.PcAsleep, "شغّل الجهاز الذي يعمل عليه الخادم أو خدمة المشاركة، وأيقظه، وامنعه من الدخول في وضع السكون."},
            {ConnectionDiagnosisStep.AddressLan, "تحقّق من العنوان، وتأكد من أن الجهازين على شبكة Wi-Fi أو شبكة منزلية واحدة."},
            {ConnectionDiagnosisStep.GuestNetwork, "اتصل بشبكة Wi-Fi الرئيسية، لا بشبكة الضيوف في الموجّه: فغالبًا لا ترى الأجهزة بعضها في شبكة الضيوف."},
            {ConnectionDiagnosisStep.Vpn, "أوقف تشغيل VPN على هذا الجهاز لحظة، ثم حاول مرة أخرى."},
            {ConnectionDiagnosisStep.WindowsPublicNetwork, "على جهاز Windows، اجعل هذه الشبكة خاصة: فـ Windows يمنع الأجهزة الأخرى من الوصول في الشبكات العامة."},
            {ConnectionDiagnosisStep.IpFamily, "جرّب شبكة أخرى، مثل بيانات الهاتف المحمول. قد لا تدعم هذه الشبكة نوع عنوان الشبكة الذي يستخدمه الخادم."},
            {ConnectionDiagnosisStep.ServerInternet, "من شبكة أخرى، مثل بيانات الهاتف المحمول، تحقّق من أن الخادم يستجيب عبر الإنترنت."},
            {ConnectionDiagnosisStep.PortForward, "في إعدادات الموجّه، وجّه منفذ الخادم إلى الكمبيوتر الذي يشغّله."},
            {ConnectionDiagnosisStep.DeviceClock, "اضبط التاريخ والوقت الصحيحين على هذا الجهاز، أو فعّل التوقيت التلقائي، ثم حاول مرة أخرى."},
            {ConnectionDiagnosisStep.Certificate, "إن لم تكن تتوقع هذا، فلا تكمل: اسأل من يدير الخادم. وإن أُعيد تثبيت الخادم، فتأكد من بصمته الجديدة."},
            {ConnectionDiagnosisStep.Credentials, "تحقّق من اسم الدخول، وأعد كتابة كلمة المرور. وإن استخدمت رمزًا لمرة واحدة، فاطلب رمزًا جديدًا."},
            {ConnectionDiagnosisStep.SignInRate, "انتظر بضع ثوانٍ وحاول مرة أخرى: يقبل الخادم محاولة واحدة تقريبًا في كل ثانية."},
            {ConnectionDiagnosisStep.Invitation, "تحقّق من الدعوة أو اطلب دعوة جديدة: قد تكون هذه الدعوة خاطئة أو مستخدمة بالفعل أو مسحوبة."},
            {ConnectionDiagnosisStep.DeviceRemoved, "سجّل الدخول إلى الحساب مرة أخرى لإعادة إضافة هذا الجهاز."},
            {ConnectionDiagnosisStep.Operator, "اسأل من يدير الخادم: لا يمكن إصلاح هذا إلا من جهة الخادم."}
        }
        Dim msgs As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"bad-credentials", "اسم الدخول أو كلمة المرور غير صحيح."},
            {"bad-credentials-code", "اسم الدخول أو الرمز لمرة واحدة غير صحيح."},
            {"device-revoked", "أُزيل هذا الجهاز من الحساب."},
            {"signed-out", "تم تغيير كلمة مرور هذا الحساب، لذلك خرج هذا الجهاز من الجلسة."},
            {"version-unsupported", "هذا البرنامج والخادم يستخدمان إصدارين مختلفين من التبادل."},
            {"tls-required", "لا يقبل الخادم هذا إلا عبر اتصال محمي، وهذا الاتصال غير محمي."},
            {"id-collision", "يعرف الخادم جهازًا آخر بهذا الرقم بالفعل. أزل هذا الخادم من القائمة ثم أضفه مرة أخرى."},
            {"capacity", "لا يستطيع الخادم استيعاب هذا: فقد بلغ حدًا خاصًا به، أو أن العنصر كبير جدًا لإدراجه."},
            {"port-unavailable", "ليس لدى الخادم منفذ حر يفتحه لهذا المجلد."},
            {"unavailable", "الجهاز أو الخادم غير متاح الآن."},
            {"rate-limited", "عدد كبير جدًا من المحاولات المتتالية."},
            {"protection-unsupported", "هذا المجلد مقفل برمز PIN، ولا يستطيع هذا البرنامج طلبه. افتحه في برنامج يستطيع ذلك."},
            {"invitation-invalid", "هذه الدعوة لا تعمل."},
            {"login-taken", "اسم الدخول هذا مستخدم بالفعل. اختر اسمًا آخر."},
            {"password-policy", "كلمة المرور بسيطة جدًا. استخدم 10 أحرف على الأقل، مع أحرف لاتينية كبيرة وصغيرة وأرقام."},
            {"limit-reached", "تم بلوغ حد محدد على الخادم."},
            {"limit-reached-clipboard", "لا يقبل هذا الخادم حافظة بهذا الحجم، أو أن الحافظة معطلة فيه. أرسل شيئًا أصغر، أو اسأل من يدير الخادم."},
            {"no-receiver-file", "الجهاز الهدف لا يقبل الملفات الواردة. فعّل استقبال الملفات على ذلك الجهاز."},
            {"limit-reached-file", "لا يستطيع الخادم الاحتفاظ بهذه الملفات: فهي تتجاوز حد الحجم أو أن قائمة الانتظار ممتلئة."},
            {"capacity-file", "الخادم مشغول الآن. حاول إرسال الملفات لاحقًا."},
            {"not-permitted", "لا يستطيع حساب الضيف القيام بهذا. إن احتجت إليه، فاطلب دعوة من نوع «جهاز خاص أو عائلة»."},
            {"declined", "لم يقبل الجهاز الآخر البث."},
            {"timeout", "لم يرد الجهاز الآخر في الوقت المحدد."},
            {"unsupported", "لا يستطيع الجهاز الآخر تشغيل هذا النوع من البث."},
            {"unreachable-server", "تعذر الوصول إلى الخادم."},
            {"unreachable-device", "تعذر الوصول إلى الجهاز."},
            {"unanswered", "لم يرد الخادم."},
            {"tls-failed", "تعذر إنشاء اتصال محمي."},
            {"certificate-changed", "لا يبدو هذا الخادم مطابقًا للخادم الذي اتصلت به من قبل."},
            {"certificate-not-named", "هذا ليس الخادم الذي أُنشئ له هذا الاتصال."},
            {"empty-credential", "أدخل اسم الدخول وكلمة المرور أولًا."},
            {"server-offline", "الخادم غير متصل. ما أضفته يبقى في القائمة."},
            {"resource-locked", "هذا المجلد مقفل برمز PIN. أدخل الرمز لفتحه."},
            {"clipboard-empty", "الحافظة فارغة على الخادم."},
            {"share-paused", "أوقف Android المشاركة على هذا الهاتف. ستستأنف عند فتح التطبيق على الهاتف."},
            {"session-replaced", "هذا الجهاز متصل من نسخة أخرى من البرنامج. أغلق النسخة الأخرى لاستعادة الاتصال هنا."},
            {"e2e-missing", "لا يستطيع هذا الجهاز تلقي محتوى محمي بعد، لذلك لا يُرسل إليه شيء عبر الخادم."},
            {"no-other-device", "ليس لديك أي جهاز آخر في هذا الحساب بعد. سجّل الدخول إليه على جهاز آخر أولًا."},
            {"e2e-missing-peer", "الجهاز الذي يملك هذا المحتوى لا يستطيع إرساله محميًا بعد، لذلك لا يصل منه شيء عبر الخادم."},
            {"key-changed", "تغيّر مفتاح حماية هذا الجهاز، لذلك لا يُرسل إليه شيء. أزل الجهاز من الحساب ثم أضفه مرة أخرى."},
            {"server-no-e2e", "لا يستطيع هذا الخادم نقل المحتوى المحمي، لذلك لا تمر المجلدات والبثوث والحافظة عبره."},
            {"sealed-failed", "تعذر فتح هذا على هذا الجهاز. حاول مرة أخرى من الجهاز الآخر."},
            {"format-unsupported", "هذا التنسيق أحدث مما يدعمه هذا البرنامج. لم يتم استيراد أي شيء. استخدم برنامجًا متوافقًا."},
            {"admin-disabled", "الإدارة عن بُعد متوقفة على هذا الخادم. شغّلها من إعدادات الخادم، على جهاز الخادم نفسه."},
            {"not-found", "لم تُحفظ بعد إعدادات قياسية لهذا البرنامج على الخادم. احفظها أولًا."},
            {"invalid-payload", "لم يقبل الخادم هذه الإعدادات: إنها تالفة أو كبيرة جدًا."},
            {"app-id-mismatch", "لا يحتفظ هذا الخادم بإعدادات هذا البرنامج لهذا الحساب."},
            {"version-incompatible", "لا يدعم الخادم هذا الإصدار من تنسيق الإعدادات."},
            {"settings-not-addressed", "أُضيف هذا الجهاز بعد حفظ الإعدادات القياسية، لذلك لا يمكنه فتحها. احفظ الإعدادات القياسية مرة أخرى من جهاز يمتلك تلك الإعدادات بالفعل."},
            {"ended", "انتهى البث."},
            {"refused", "رفض الخادم هذا."}
        }
        Dim ui As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"door_button", "لماذا لا يتصل؟.."},
            {"dialog_title", "تشخيص الاتصال"},
            {"what_happened", "ما الذي حدث:"},
            {"what_to_try", "ما الذي يجب تجربته:"},
            {"btn_next_step", "الخطوة التالية"},
            {"btn_details", "التفاصيل"},
            {"btn_copy", "نسخ"},
            {"btn_close", "إغلاق"},
            {"btn_open_settings", "فتح إعدادات Windows"},
            {"check_visibility", "هل خادمي مرئي من الخارج؟"},
            {"checking", "جارٍ التحقق.."},
            {"reachable", "يمكن الوصول إليه من الإنترنت."},
            {"not_reachable", "لا تستطيع الأجهزة خارج المنزل الوصول إلى هذا الكمبيوتر بعد."},
            {"could_not_check", "تعذر التحقق من إمكانية الوصول الآن."},
            {"likely_causes", "تأكد من إدخال العنوان الخارجي (وليس العنوان المنزلي فقط)، واسمح بالوصول إلى هذا الكمبيوتر في إعدادات الموجّه المنزلي (اختر رقمًا آخر إذا كان كمبيوتر آخر في المنزل يستخدم هذا الرقم بالفعل)، أو اسأل مزوّد الإنترنت عمّا إذا كانت الاتصالات الواردة محجوبة."},
            {"codes_copied", "تم نسخ رموز التشخيص إلى الحافظة."},
            {"diagnosis_running", "جاري التحقق من الاتصال.."},
            {"diagnosis_codes", "الرموز"},
            {"diagnosis_no_settings_page", "لا توجد صفحة إعدادات Windows لهذه الخطوة."}
        }
        AddLocale("ar", steps, msgs, ui)
    End Sub

    ' --- 15. HINDI ---
    Private Sub InitializeHindi()
        Dim steps As New Dictionary(Of ConnectionDiagnosisStep, String) From {
            {ConnectionDiagnosisStep.PcAsleep, "जिस डिवाइस पर सर्वर या शेयरिंग सेवा चल रही है उसे चालू और जागृत रखें, और उसे स्लीप मोड में जाने से रोकें।"},
            {ConnectionDiagnosisStep.AddressLan, "पता जाँचें, और सुनिश्चित करें कि दोनों डिवाइस एक ही Wi-Fi या होम नेटवर्क पर हैं।"},
            {ConnectionDiagnosisStep.GuestNetwork, "राउटर के गेस्ट नेटवर्क की बजाय मुख्य Wi-Fi नेटवर्क से जुड़ें: गेस्ट नेटवर्क में डिवाइस अक्सर एक-दूसरे को नहीं देख पाते।"},
            {ConnectionDiagnosisStep.Vpn, "इस डिवाइस पर VPN को कुछ देर के लिए बंद करें और फिर से कोशिश करें।"},
            {ConnectionDiagnosisStep.WindowsPublicNetwork, "Windows कंप्यूटर पर इस नेटवर्क को निजी (private) सेट करें: सार्वजनिक नेटवर्क पर Windows दूसरे डिवाइसों को दूर रखता है।"},
            {ConnectionDiagnosisStep.IpFamily, "कोई दूसरा नेटवर्क आज़माएँ, जैसे मोबाइल डेटा। हो सकता है कि यह नेटवर्क उस तरह के नेटवर्क पते का समर्थन न करता हो जिसका इस्तेमाल सर्वर करता है।"},
            {ConnectionDiagnosisStep.ServerInternet, "किसी दूसरे नेटवर्क, जैसे मोबाइल डेटा, से जाँचें कि सर्वर इंटरनेट पर जवाब दे रहा है या नहीं।"},
            {ConnectionDiagnosisStep.PortForward, "राउटर की सेटिंग्स में सर्वर का पोर्ट उस कंप्यूटर पर फ़ॉरवर्ड करें जिस पर वह चलता है।"},
            {ConnectionDiagnosisStep.DeviceClock, "इस डिवाइस पर सही तारीख और समय सेट करें, या स्वचालित समय चालू करें, और फिर से कोशिश करें।"},
            {ConnectionDiagnosisStep.Certificate, "अगर आपने यह उम्मीद नहीं की थी, तो आगे न बढ़ें: सर्वर चलाने वाले व्यक्ति से पूछें। अगर सर्वर दोबारा इंस्टॉल हुआ है, तो उसका नया फ़िंगरप्रिंट पक्का करें।"},
            {ConnectionDiagnosisStep.Credentials, "लॉगिन जाँचें और पासवर्ड फिर से लिखें। अगर आपने एक-बार का कोड इस्तेमाल किया था, तो नया कोड माँगें।"},
            {ConnectionDiagnosisStep.SignInRate, "कुछ सेकंड रुककर फिर कोशिश करें: सर्वर लगभग हर सेकंड में एक प्रयास स्वीकार करता है।"},
            {ConnectionDiagnosisStep.Invitation, "आमंत्रण जाँचें या नया आमंत्रण माँगें: यह गलत, पहले ही इस्तेमाल हो चुका या वापस लिया गया हो सकता है।"},
            {ConnectionDiagnosisStep.DeviceRemoved, "इस डिवाइस को फिर से जोड़ने के लिए खाते में दोबारा साइन इन करें।"},
            {ConnectionDiagnosisStep.Operator, "सर्वर चलाने वाले व्यक्ति से पूछें: इसे केवल सर्वर की ओर से ठीक किया जा सकता है।"}
        }
        Dim msgs As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"bad-credentials", "लॉगिन या पासवर्ड गलत है।"},
            {"bad-credentials-code", "लॉगिन या एक-बार का कोड गलत है।"},
            {"device-revoked", "यह डिवाइस खाते से हटा दिया गया है।"},
            {"signed-out", "इस खाते का पासवर्ड बदला गया था, इसलिए इस डिवाइस को साइन आउट कर दिया गया।"},
            {"version-unsupported", "यह प्रोग्राम और सर्वर एक्सचेंज के अलग-अलग संस्करण इस्तेमाल करते हैं।"},
            {"tls-required", "सर्वर यह केवल सुरक्षित कनेक्शन पर स्वीकार करता है, और यह कनेक्शन सुरक्षित नहीं है।"},
            {"id-collision", "सर्वर पहले से इस डिवाइस के नंबर के तहत एक और डिवाइस जानता है। इस सर्वर को सूची से हटाकर फिर से जोड़ें।"},
            {"capacity", "सर्वर यह स्वीकार नहीं कर सकता: वह अपनी किसी सीमा तक पहुँच चुका है, या यह आइटम सूची में डालने के लिए बहुत बड़ा है।"},
            {"port-unavailable", "इस फ़ोल्डर के लिए सर्वर के पास कोई खाली पोर्ट नहीं है।"},
            {"unavailable", "डिवाइस या सर्वर अभी उपलब्ध नहीं है।"},
            {"rate-limited", "लगातार बहुत ज़्यादा प्रयास हुए।"},
            {"protection-unsupported", "यह फ़ोल्डर PIN से लॉक है, और यह प्रोग्राम उसे नहीं माँग सकता। उसे ऐसे प्रोग्राम में खोलें जो माँग सके।"},
            {"invitation-invalid", "यह आमंत्रण काम नहीं करता।"},
            {"login-taken", "यह लॉगिन पहले से लिया जा चुका है। कोई और चुनें।"},
            {"password-policy", "पासवर्ड बहुत आसान है। कम से कम 10 अक्षर लें, जिनमें बड़े और छोटे लैटिन अक्षर और अंक हों।"},
            {"limit-reached", "सर्वर पर तय की गई एक सीमा पहुँच गई है।"},
            {"limit-reached-clipboard", "यह सर्वर इस आकार का क्लिपबोर्ड स्वीकार नहीं करता, या उसका क्लिपबोर्ड बंद है। कुछ छोटा भेजें, या सर्वर चलाने वाले व्यक्ति से पूछें।"},
            {"no-receiver-file", "लक्ष्य डिवाइस आने वाली फ़ाइलें स्वीकार नहीं करता। उस डिवाइस पर फ़ाइल प्राप्त करना चालू करें।"},
            {"limit-reached-file", "सर्वर ये फ़ाइलें नहीं रख सकता: वे आकार सीमा से अधिक हैं या ट्रांसफ़र कतार भरी हुई है।"},
            {"capacity-file", "सर्वर अभी व्यस्त है। बाद में फ़ाइलें फिर से भेजने का प्रयास करें।"},
            {"not-permitted", "गेस्ट खाता यह नहीं कर सकता। अगर आपको इसकी ज़रूरत है, तो «अपना डिवाइस या परिवार» प्रकार का आमंत्रण माँगें।"},
            {"declined", "दूसरे डिवाइस ने प्रसारण स्वीकार नहीं किया।"},
            {"timeout", "दूसरे डिवाइस ने समय पर जवाब नहीं दिया।"},
            {"unsupported", "दूसरा डिवाइस इस प्रकार का प्रसारण नहीं चला सकता।"},
            {"unreachable-server", "सर्वर तक पहुँच नहीं हो पा रही।"},
            {"unreachable-device", "डिवाइस तक पहुँच नहीं हो पा रही।"},
            {"unanswered", "सर्वर ने जवाब नहीं दिया।"},
            {"tls-failed", "सुरक्षित कनेक्शन स्थापित नहीं हो सका।"},
            {"certificate-changed", "यह सर्वर वैसा नहीं लगता जिससे आप पहले जुड़े थे।"},
            {"certificate-not-named", "यह वह सर्वर नहीं है जिसके लिए यह कनेक्शन बनाया गया था।"},
            {"empty-credential", "पहले लॉगिन और पासवर्ड दर्ज करें।"},
            {"server-offline", "सर्वर ऑफ़लाइन है। जो आपने जोड़ा है वह सूची में बना रहेगा।"},
            {"resource-locked", "यह फ़ोल्डर PIN से लॉक है। खोलने के लिए PIN दर्ज करें।"},
            {"clipboard-empty", "सर्वर पर क्लिपबोर्ड में कुछ नहीं है।"},
            {"share-paused", "Android ने इस फ़ोन पर शेयरिंग रोक दी है। फ़ोन पर ऐप खुलने पर यह फिर शुरू होगी।"},
            {"session-replaced", "यह डिवाइस प्रोग्राम की किसी दूसरी कॉपी से जुड़ा हुआ है। यहाँ कनेक्शन बहाल करने के लिए दूसरी कॉपी बंद करें।"},
            {"e2e-missing", "यह डिवाइस अभी सुरक्षित सामग्री प्राप्त नहीं कर सकता, इसलिए सर्वर के ज़रिए इसे कुछ नहीं भेजा जाता।"},
            {"no-other-device", "इस खाते में अभी आपका कोई और डिवाइस नहीं है। पहले किसी दूसरे डिवाइस पर इसमें साइन इन करें।"},
            {"e2e-missing-peer", "जिस डिवाइस पर यह सामग्री है, वह इसे अभी सुरक्षित रूप से नहीं भेज सकता, इसलिए सर्वर के ज़रिए उससे कुछ नहीं आता।"},
            {"key-changed", "इस डिवाइस की सुरक्षा कुंजी बदल गई है, इसलिए इसे कुछ नहीं भेजा जा रहा। खाते से डिवाइस हटाकर उसे फिर से जोड़ें।"},
            {"server-no-e2e", "यह सर्वर सुरक्षित सामग्री नहीं ले जा सकता, इसलिए फ़ोल्डर, प्रसारण और क्लिपबोर्ड उसके ज़रिए नहीं जाते।"},
            {"sealed-failed", "यह इस डिवाइस पर नहीं खुल सका। दूसरे डिवाइस से फिर कोशिश करें।"},
            {"format-unsupported", "यह फ़ॉर्मैट इस प्रोग्राम के समर्थन से नया है। कुछ भी आयात नहीं किया गया। संगत प्रोग्राम का उपयोग करें।"},
            {"admin-disabled", "इस सर्वर पर रिमोट एडमिनिस्ट्रेशन बंद है। इसे सर्वर की सेटिंग्स में, सर्वर वाले कंप्यूटर पर ही चालू करें।"},
            {"not-found", "इस प्रोग्राम की मानक सेटिंग्स अभी सर्वर पर सहेजी नहीं गई हैं। पहले उन्हें सहेजें।"},
            {"invalid-payload", "सर्वर ने ये सेटिंग्स स्वीकार नहीं कीं: वे खराब हैं या बहुत बड़ी हैं।"},
            {"app-id-mismatch", "यह सर्वर इस खाते के लिए इस प्रोग्राम की सेटिंग्स नहीं रखता।"},
            {"version-incompatible", "सर्वर सेटिंग्स फ़ॉर्मैट के इस संस्करण का समर्थन नहीं करता।"},
            {"settings-not-addressed", "यह डिवाइस मानक सेटिंग्स सहेजे जाने के बाद जोड़ा गया था, इसलिए वह उन्हें खोल नहीं सकता। जिस डिवाइस में वे सेटिंग्स पहले से हैं, वहाँ से मानक सेटिंग्स फिर से सहेजें।"},
            {"ended", "प्रसारण समाप्त हो गया है।"},
            {"refused", "सर्वर ने इसे अस्वीकार किया।"}
        }
        Dim ui As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"door_button", "कनेक्ट क्यों नहीं हो रहा?.."},
            {"dialog_title", "कनेक्शन निदान"},
            {"what_happened", "क्या हुआ:"},
            {"what_to_try", "क्या आज़माएँ:"},
            {"btn_next_step", "अगला चरण"},
            {"btn_details", "विवरण"},
            {"btn_copy", "कॉपी करें"},
            {"btn_close", "बंद करें"},
            {"btn_open_settings", "Windows सेटिंग्स खोलें"},
            {"check_visibility", "क्या मेरा सर्वर बाहर से दिखता है?"},
            {"checking", "जाँच हो रही है.."},
            {"reachable", "इंटरनेट से पहुँच योग्य।"},
            {"not_reachable", "घर से बाहर के उपकरण अभी इस पीसी तक नहीं पहुँच पा रहे हैं।"},
            {"could_not_check", "अभी पहुँच की जाँच नहीं हो सकी।"},
            {"likely_causes", "जाँचें कि आपने बाहरी पता दर्ज किया है (केवल घरेलू पता नहीं), घर के राउटर की सेटिंग में इस पीसी को अनुमति दें (यदि घर का कोई दूसरा पीसी इस संख्या का उपयोग पहले से कर रहा है तो दूसरी संख्या चुनें), या अपने इंटरनेट प्रदाता से पूछें कि क्या बाहर से आने वाले कनेक्शन बंद हैं।"},
            {"codes_copied", "निदान कोड क्लिपबोर्ड पर कॉपी हो गए।"},
            {"diagnosis_running", "कनेक्शन जाँचा जा रहा है.."},
            {"diagnosis_codes", "कोड"},
            {"diagnosis_no_settings_page", "इस चरण के लिए कोई Windows सेटिंग पृष्ठ नहीं है।"}
        }
        AddLocale("hi", steps, msgs, ui)
    End Sub

    ' --- 16. BENGALI ---
    Private Sub InitializeBengali()
        Dim steps As New Dictionary(Of ConnectionDiagnosisStep, String) From {
            {ConnectionDiagnosisStep.PcAsleep, "যে ডিভাইসে সার্ভার বা শেয়ারিং সেবা চলছে সেটি চালু ও জাগিয়ে রাখুন, এবং যাতে ঘুমে না যায় তা দেখুন।"},
            {ConnectionDiagnosisStep.AddressLan, "ঠিকানা পরীক্ষা করুন, এবং নিশ্চিত করুন যে দুটি ডিভাইসই একই Wi-Fi বা হোম নেটওয়ার্কে আছে।"},
            {ConnectionDiagnosisStep.GuestNetwork, "রাউটারের গেস্ট নেটওয়ার্কের বদলে মূল Wi-Fi নেটওয়ার্কে যুক্ত হন: গেস্ট নেটওয়ার্কে ডিভাইসগুলো প্রায়ই একে অপরকে দেখতে পায় না।"},
            {ConnectionDiagnosisStep.Vpn, "এই ডিভাইসে কিছুক্ষণের জন্য VPN বন্ধ করে আবার চেষ্টা করুন।"},
            {ConnectionDiagnosisStep.WindowsPublicNetwork, "Windows কম্পিউটারে এই নেটওয়ার্ক ব্যক্তিগত (private) সেট করুন: পাবলিক নেটওয়ার্কে Windows অন্য ডিভাইসগুলোকে দূরে রাখে।"},
            {ConnectionDiagnosisStep.IpFamily, "অন্য কোনো নেটওয়ার্ক ব্যবহার করে দেখুন, যেমন মোবাইল ডেটা। সার্ভার যে ধরনের নেটওয়ার্ক ঠিকানা ব্যবহার করে, এই নেটওয়ার্ক হয়তো তা সমর্থন করে না।"},
            {ConnectionDiagnosisStep.ServerInternet, "অন্য নেটওয়ার্ক থেকে, যেমন মোবাইল ডেটায়, পরীক্ষা করুন সার্ভার ইন্টারনেট থেকে সাড়া দিচ্ছে কি না।"},
            {ConnectionDiagnosisStep.PortForward, "রাউটারের সেটিংসে সার্ভারের পোর্ট যে কম্পিউটারে সার্ভার চলছে সেখানে ফরওয়ার্ড করুন।"},
            {ConnectionDiagnosisStep.DeviceClock, "এই ডিভাইসে সঠিক তারিখ ও সময় সেট করুন, বা স্বয়ংক্রিয় সময় চালু করুন, তারপর আবার চেষ্টা করুন।"},
            {ConnectionDiagnosisStep.Certificate, "এটি আশা না করে থাকলে এগোবেন না: যিনি সার্ভার চালান তাঁকে জিজ্ঞাসা করুন। সার্ভার নতুন করে ইনস্টল হলে তার নতুন ফিঙ্গারপ্রিন্ট নিশ্চিত করুন।"},
            {ConnectionDiagnosisStep.Credentials, "লগইন যাচাই করুন এবং পাসওয়ার্ড আবার লিখুন। একবারের কোড ব্যবহার করে থাকলে নতুন কোড চান।"},
            {ConnectionDiagnosisStep.SignInRate, "কয়েক সেকেন্ড অপেক্ষা করে আবার চেষ্টা করুন: সার্ভার প্রায় প্রতি সেকেন্ডে একটি চেষ্টা নেয়।"},
            {ConnectionDiagnosisStep.Invitation, "আমন্ত্রণ যাচাই করুন বা নতুন আমন্ত্রণ চান: এটি ভুল, ইতিমধ্যেই ব্যবহৃত বা প্রত্যাহার করা হয়ে থাকতে পারে।"},
            {ConnectionDiagnosisStep.DeviceRemoved, "এই ডিভাইস আবার যোগ করতে অ্যাকাউন্টে আবার সাইন ইন করুন।"},
            {ConnectionDiagnosisStep.Operator, "সার্ভার চালান এমন কাউকে জিজ্ঞাসা করুন: এটি শুধু সার্ভারের দিক থেকেই ঠিক করা সম্ভব।"}
        }
        Dim msgs As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"bad-credentials", "লগইন বা পাসওয়ার্ড ভুল।"},
            {"bad-credentials-code", "লগইন বা একবারের কোড ভুল।"},
            {"device-revoked", "এই ডিভাইস অ্যাকাউন্ট থেকে সরানো হয়েছে।"},
            {"signed-out", "এই অ্যাকাউন্টের পাসওয়ার্ড বদলানো হয়েছে, তাই এই ডিভাইস থেকে সাইন আউট করা হয়েছে।"},
            {"version-unsupported", "এই প্রোগ্রাম ও সার্ভার আলাদা আলাদা বিনিময় সংস্করণ ব্যবহার করছে।"},
            {"tls-required", "সার্ভার এটি শুধু সুরক্ষিত সংযোগের মাধ্যমে গ্রহণ করে, আর এই সংযোগ সুরক্ষিত নয়।"},
            {"id-collision", "সার্ভার ইতিমধ্যে এই ডিভাইসের নম্বরে অন্য একটি ডিভাইস চেনে। এই সার্ভারটি তালিকা থেকে সরিয়ে আবার যোগ করুন।"},
            {"capacity", "সার্ভার এটি নিতে পারছে না: এটি নিজের কোনো সীমায় পৌঁছেছে, অথবা আইটেমটি তালিকাভুক্ত করার জন্য খুব বড়।"},
            {"port-unavailable", "এই ফোল্ডারের জন্য সার্ভারে খোলার মতো কোনো খালি পোর্ট নেই।"},
            {"unavailable", "ডিভাইস বা সার্ভার এখন পাওয়া যাচ্ছে না।"},
            {"rate-limited", "পরপর অনেক বেশি চেষ্টা হয়েছে।"},
            {"protection-unsupported", "এই ফোল্ডার PIN দিয়ে লক করা, আর এই প্রোগ্রাম সেটি চাইতে পারে না। যে প্রোগ্রাম চাইতে পারে সেখানে খুলুন।"},
            {"invitation-invalid", "এই আমন্ত্রণ কাজ করছে না।"},
            {"login-taken", "এই লগইন ইতিমধ্যে নেওয়া হয়েছে। অন্যটি বেছে নিন।"},
            {"password-policy", "পাসওয়ার্ড খুব সহজ। অন্তত 10টি অক্ষর নিন, যাতে বড় ও ছোট ল্যাটিন অক্ষর এবং সংখ্যা থাকে।"},
            {"limit-reached", "সার্ভারে নির্ধারিত একটি সীমা পৌঁছে গেছে।"},
            {"limit-reached-clipboard", "এই সার্ভার এই আকারের ক্লিপবোর্ড নেয় না, বা সেখানে ক্লিপবোর্ড বন্ধ। ছোট কিছু পাঠান, বা সার্ভার চালান এমন কাউকে জিজ্ঞাসা করুন।"},
            {"no-receiver-file", "লক্ষ্য ডিভাইসটি আগত ফাইল গ্রহণ করে না। ওই ডিভাইসে ফাইল গ্রহণ চালু করুন।"},
            {"limit-reached-file", "সার্ভার এই ফাইলগুলো রাখতে পারছে না: এগুলো আকারের সীমা ছাড়িয়েছে বা ট্রান্সফার সারি পূর্ণ।"},
            {"capacity-file", "সার্ভার এখন ব্যস্ত। পরে আবার ফাইল পাঠানোর চেষ্টা করুন।"},
            {"not-permitted", "গেস্ট অ্যাকাউন্ট এটি করতে পারে না। দরকার হলে «নিজের ডিভাইস বা পরিবার» ধরনের আমন্ত্রণ চান।"},
            {"declined", "অন্য ডিভাইস সম্প্রচার গ্রহণ করেনি।"},
            {"timeout", "অন্য ডিভাইস সময়মতো সাড়া দেয়নি।"},
            {"unsupported", "অন্য ডিভাইস এই ধরনের সম্প্রচার চালাতে পারে না।"},
            {"unreachable-server", "সার্ভারে পৌঁছানো যাচ্ছে না।"},
            {"unreachable-device", "ডিভাইসে পৌঁছানো যাচ্ছে না।"},
            {"unanswered", "সার্ভার সাড়া দেয়নি।"},
            {"tls-failed", "সুরক্ষিত সংযোগ স্থাপন করা যায়নি।"},
            {"certificate-changed", "এই সার্ভারটি আগে যার সঙ্গে সংযুক্ত হয়েছিলেন তার মতো মনে হচ্ছে না।"},
            {"certificate-not-named", "এই সংযোগটি যে সার্ভারের জন্য তৈরি করা হয়েছিল এটি সেই সার্ভার নয়।"},
            {"empty-credential", "আগে লগইন ও পাসওয়ার্ড লিখুন।"},
            {"server-offline", "সার্ভার অফলাইন। আপনি যা যোগ করেছেন তা তালিকায় থেকে যাবে।"},
            {"resource-locked", "এই ফোল্ডার PIN দিয়ে লক করা। খুলতে PIN লিখুন।"},
            {"clipboard-empty", "সার্ভারে ক্লিপবোর্ডে কিছু নেই।"},
            {"share-paused", "Android এই ফোনে শেয়ারিং থামিয়ে দিয়েছে। ফোনে অ্যাপ খুললে আবার চালু হবে।"},
            {"session-replaced", "এই ডিভাইসটি প্রোগ্রামের আরেকটি কপি থেকে সংযুক্ত আছে। এখানে সংযোগ পুনরুদ্ধার করতে অন্য কপিটি বন্ধ করুন।"},
            {"e2e-missing", "এই ডিভাইস এখনও সুরক্ষিত বিষয়বস্তু নিতে পারে না, তাই সার্ভারের মাধ্যমে এতে কিছু পাঠানো হয় না।"},
            {"no-other-device", "এই অ্যাকাউন্টে এখনও আপনার অন্য কোনো ডিভাইস নেই। আগে অন্য কোনো ডিভাইসে এটিতে সাইন ইন করুন।"},
            {"e2e-missing-peer", "যে ডিভাইসে এই বিষয়বস্তু আছে, সেটি এখনও তা সুরক্ষিতভাবে পাঠাতে পারে না, তাই সার্ভারের মাধ্যমে তার থেকে কিছু আসে না।"},
            {"key-changed", "এই ডিভাইসের সুরক্ষা কী বদলে গেছে, তাই এতে কিছু পাঠানো হচ্ছে না। অ্যাকাউন্ট থেকে ডিভাইসটি সরিয়ে আবার যোগ করুন।"},
            {"server-no-e2e", "এই সার্ভার সুরক্ষিত বিষয়বস্তু বহন করতে পারে না, তাই ফোল্ডার, সম্প্রচার ও ক্লিপবোর্ড এর মধ্য দিয়ে যায় না।"},
            {"sealed-failed", "এই ডিভাইসে এটি খোলা যায়নি। অন্য ডিভাইস থেকে আবার চেষ্টা করুন।"},
            {"format-unsupported", "এই ফরম্যাটটি এই প্রোগ্রামের সমর্থনের চেয়ে নতুন। কিছুই ইমপোর্ট করা হয়নি। একটি সামঞ্জস্যপূর্ণ প্রোগ্রাম ব্যবহার করুন।"},
            {"admin-disabled", "এই সার্ভারে রিমোট অ্যাডমিনিস্ট্রেশন বন্ধ আছে। সার্ভারের সেটিংসে, সার্ভার কম্পিউটারেই এটি চালু করুন।"},
            {"not-found", "এই প্রোগ্রামের স্ট্যান্ডার্ড সেটিংস এখনও সার্ভারে সংরক্ষণ করা হয়নি। আগে সেগুলি সংরক্ষণ করুন।"},
            {"invalid-payload", "সার্ভার এই সেটিংস গ্রহণ করেনি: সেগুলি ক্ষতিগ্রস্ত বা খুব বড়।"},
            {"app-id-mismatch", "এই সার্ভার এই অ্যাকাউন্টের জন্য এই প্রোগ্রামের সেটিংস রাখে না।"},
            {"version-incompatible", "সার্ভার সেটিংস ফরম্যাটের এই সংস্করণ সমর্থন করে না।"},
            {"settings-not-addressed", "স্ট্যান্ডার্ড সেটিংস সংরক্ষণ করার পরে এই ডিভাইসটি যোগ করা হয়েছে, তাই এটি তা খুলতে পারবে না। যে ডিভাইসে সেই সেটিংস আগে থেকেই আছে, সেখান থেকে স্ট্যান্ডার্ড সেটিংস আবার সংরক্ষণ করুন।"},
            {"ended", "সম্প্রচার শেষ হয়েছে।"},
            {"refused", "সার্ভার এটি প্রত্যাখ্যান করেছে।"}
        }
        Dim ui As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"door_button", "কেন সংযোগ হচ্ছে না?.."},
            {"dialog_title", "সংযোগ নির্ণয়"},
            {"what_happened", "কী ঘটেছে:"},
            {"what_to_try", "কী চেষ্টা করবেন:"},
            {"btn_next_step", "পরবর্তী ধাপ"},
            {"btn_details", "বিস্তারিত"},
            {"btn_copy", "কপি করুন"},
            {"btn_close", "বন্ধ করুন"},
            {"btn_open_settings", "Windows সেটিংস খুলুন"},
            {"check_visibility", "আমার সার্ভার কি বাইরে থেকে দেখা যায়?"},
            {"checking", "যাচাই করা হচ্ছে.."},
            {"reachable", "ইন্টারনেট থেকে পৌঁছানো যায়।"},
            {"not_reachable", "বাড়ির বাইরের ডিভাইসগুলো এখনো এই পিসিতে পৌঁছাতে পারছে না।"},
            {"could_not_check", "এখন পৌঁছানোর যোগ্যতা যাচাই করা যায়নি।"},
            {"likely_causes", "নিশ্চিত করুন যে আপনি বাইরের ঠিকানা দিয়েছেন (শুধু বাড়ির ঠিকানা নয়), বাড়ির রাউটারের সেটিংসে এই পিসিকে অনুমতি দিন (বাড়ির অন্য কোনো পিসি ইতিমধ্যেই এই নম্বরটি ব্যবহার করলে অন্য একটি নম্বর বেছে নিন), অথবা বাইরের সংযোগ বন্ধ করা আছে কিনা তা আপনার ইন্টারনেট প্রদানকারীর কাছে জেনে নিন।"},
            {"codes_copied", "নির্ণয় কোড ক্লিপবোর্ডে কপি হয়েছে।"},
            {"diagnosis_running", "সংযোগ পরীক্ষা করা হচ্ছে.."},
            {"diagnosis_codes", "কোড"},
            {"diagnosis_no_settings_page", "এই ধাপের জন্য কোনো Windows সেটিংস পাতা নেই।"}
        }
        AddLocale("bn", steps, msgs, ui)
    End Sub

    ' --- 17. URDU (interface language, RTL) ---
    Private Sub InitializeUrdu()
        Dim steps As New Dictionary(Of ConnectionDiagnosisStep, String) From {
            {ConnectionDiagnosisStep.PcAsleep, "جس ڈیوائس پر سرور یا شیئرنگ سروس چل رہی ہے اسے آن اور بیدار رکھیں، اور اسے سلیپ میں جانے سے روکیں۔"},
            {ConnectionDiagnosisStep.AddressLan, "پتا چیک کریں، اور یقینی بنائیں کہ دونوں ڈیوائسز ایک ہی Wi-Fi یا ہوم نیٹ ورک پر ہیں۔"},
            {ConnectionDiagnosisStep.GuestNetwork, "راؤٹر کے گیسٹ نیٹ ورک کی بجائے مرکزی Wi-Fi نیٹ ورک سے جڑیں: گیسٹ نیٹ ورک میں ڈیوائسز اکثر ایک دوسرے کو نہیں دیکھ پاتیں۔"},
            {ConnectionDiagnosisStep.Vpn, "اس ڈیوائس پر VPN کچھ دیر کے لیے بند کریں اور دوبارہ کوشش کریں۔"},
            {ConnectionDiagnosisStep.WindowsPublicNetwork, "ونڈوز کمپیوٹر پر اس نیٹ ورک کو نجی (private) سیٹ کریں: عوامی نیٹ ورک پر ونڈوز دوسری ڈیوائسز کو دور رکھتا ہے۔"},
            {ConnectionDiagnosisStep.IpFamily, "کوئی اور نیٹ ورک آزمائیں، جیسے موبائل ڈیٹا۔ ممکن ہے یہ نیٹ ورک اس قسم کے نیٹ ورک پتے کو قبول نہ کرتا ہو جو سرور استعمال کرتا ہے۔"},
            {ConnectionDiagnosisStep.ServerInternet, "کسی دوسرے نیٹ ورک، جیسے موبائل ڈیٹا، سے چیک کریں کہ سرور انٹرنیٹ پر جواب دے رہا ہے یا نہیں۔"},
            {ConnectionDiagnosisStep.PortForward, "راؤٹر کی ترتیبات میں سرور کا پورٹ اس کمپیوٹر کی طرف فارورڈ کریں جس پر وہ چل رہا ہے۔"},
            {ConnectionDiagnosisStep.DeviceClock, "اس ڈیوائس پر درست تاریخ اور وقت سیٹ کریں، یا خودکار وقت آن کریں، اور پھر دوبارہ کوشش کریں۔"},
            {ConnectionDiagnosisStep.Certificate, "اگر آپ نے یہ توقع نہیں کی تھی تو آگے نہ بڑھیں: سرور چلانے والے سے پوچھیں۔ اگر سرور دوبارہ انسٹال ہوا ہے تو اس کا نیا فنگر پرنٹ تصدیق کریں۔"},
            {ConnectionDiagnosisStep.Credentials, "لاگ اِن چیک کریں اور پاس ورڈ دوبارہ لکھیں۔ اگر آپ نے یک بار استعمال ہونے والا کوڈ استعمال کیا تھا تو نیا کوڈ مانگیں۔"},
            {ConnectionDiagnosisStep.SignInRate, "چند سیکنڈ رک کر دوبارہ کوشش کریں: سرور تقریباً ہر سیکنڈ میں ایک کوشش قبول کرتا ہے۔"},
            {ConnectionDiagnosisStep.Invitation, "دعوت نامہ چیک کریں یا نیا مانگیں: یہ غلط، پہلے سے استعمال شدہ یا واپس لیا گیا ہو سکتا ہے۔"},
            {ConnectionDiagnosisStep.DeviceRemoved, "یہ ڈیوائس دوبارہ شامل کرنے کے لیے اکاؤنٹ میں دوبارہ سائن اِن کریں۔"},
            {ConnectionDiagnosisStep.Operator, "سرور چلانے والے سے پوچھیں: یہ صرف سرور کی طرف سے ٹھیک ہو سکتا ہے۔"}
        }
        Dim msgs As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"bad-credentials", "لاگ اِن یا پاس ورڈ غلط ہے۔"},
            {"bad-credentials-code", "لاگ اِن یا یک بار کا کوڈ غلط ہے۔"},
            {"device-revoked", "یہ ڈیوائس اکاؤنٹ سے ہٹا دی گئی ہے۔"},
            {"signed-out", "اس اکاؤنٹ کا پاس ورڈ تبدیل ہو گیا تھا، اس لیے اس ڈیوائس کو سائن آؤٹ کر دیا گیا۔"},
            {"version-unsupported", "یہ پروگرام اور سرور مختلف ایکسچینج ورژن استعمال کر رہے ہیں۔"},
            {"tls-required", "سرور یہ صرف محفوظ کنکشن پر قبول کرتا ہے، اور یہ کنکشن محفوظ نہیں ہے۔"},
            {"id-collision", "سرور اس ڈیوائس کے نمبر کے تحت پہلے ہی ایک اور ڈیوائس جانتا ہے۔ اس سرور کو فہرست سے ہٹا کر دوبارہ شامل کریں۔"},
            {"capacity", "سرور یہ قبول نہیں کر سکتا: وہ اپنی کسی حد تک پہنچ چکا ہے، یا یہ آئٹم فہرست میں شامل کرنے کے لیے بہت بڑا ہے۔"},
            {"port-unavailable", "سرور کے پاس اس فولڈر کے لیے کوئی خالی پورٹ نہیں ہے۔"},
            {"unavailable", "ڈیوائس یا سرور اس وقت دستیاب نہیں ہے۔"},
            {"rate-limited", "لگاتار بہت زیادہ کوششیں ہوئیں۔"},
            {"protection-unsupported", "یہ فولڈر PIN سے لاک ہے، اور یہ پروگرام اسے طلب نہیں کر سکتا۔ اسے ایسے پروگرام میں کھولیں جو طلب کر سکے۔"},
            {"invitation-invalid", "یہ دعوت نامہ کام نہیں کرتا۔"},
            {"login-taken", "یہ لاگ اِن پہلے ہی لیا جا چکا ہے۔ کوئی اور چنیں۔"},
            {"password-policy", "پاس ورڈ بہت سادہ ہے۔ کم از کم 10 حروف استعمال کریں، جن میں بڑے اور چھوٹے لاطینی حروف اور ہندسے ہوں۔"},
            {"limit-reached", "سرور پر مقرر کردہ ایک حد پہنچ گئی ہے۔"},
            {"limit-reached-clipboard", "یہ سرور اس سائز کا کلپ بورڈ قبول نہیں کرتا، یا اس کا کلپ بورڈ بند ہے۔ کوئی چھوٹی چیز بھیجیں، یا سرور چلانے والے سے پوچھیں۔"},
            {"no-receiver-file", "ہدف والا آلہ آنے والی فائلیں قبول نہیں کرتا۔ اس آلے پر فائلیں وصول کرنا آن کریں۔"},
            {"limit-reached-file", "سرور یہ فائلیں نہیں رکھ سکتا: یہ سائز کی حد سے زیادہ ہیں یا منتقلی کی قطار بھری ہوئی ہے۔"},
            {"capacity-file", "سرور ابھی مصروف ہے۔ فائلیں بعد میں دوبارہ بھیجنے کی کوشش کریں۔"},
            {"not-permitted", "گیسٹ اکاؤنٹ یہ نہیں کر سکتا۔ اگر آپ کو اس کی ضرورت ہے تو «اپنی ڈیوائس یا خاندان» قسم کا دعوت نامہ مانگیں۔"},
            {"declined", "دوسری ڈیوائس نے نشریات قبول نہیں کیں۔"},
            {"timeout", "دوسری ڈیوائس نے وقت پر جواب نہیں دیا۔"},
            {"unsupported", "دوسری ڈیوائس اس قسم کی نشریات نہیں چلا سکتی۔"},
            {"unreachable-server", "سرور تک رسائی نہیں ہو سکی۔"},
            {"unreachable-device", "ڈیوائس تک رسائی نہیں ہو سکی۔"},
            {"unanswered", "سرور نے جواب نہیں دیا۔"},
            {"tls-failed", "محفوظ کنکشن قائم نہیں ہو سکا۔"},
            {"certificate-changed", "یہ سرور اس سرور جیسا نہیں لگتا جس سے آپ پہلے جڑے تھے۔"},
            {"certificate-not-named", "یہ وہ سرور نہیں ہے جس کے لیے یہ کنکشن بنایا گیا تھا۔"},
            {"empty-credential", "پہلے لاگ اِن اور پاس ورڈ درج کریں۔"},
            {"server-offline", "سرور آف لائن ہے۔ جو آپ نے شامل کیا ہے وہ فہرست میں رہے گا۔"},
            {"resource-locked", "یہ فولڈر PIN سے لاک ہے۔ کھولنے کے لیے PIN درج کریں۔"},
            {"clipboard-empty", "سرور پر کلپ بورڈ میں کچھ نہیں ہے۔"},
            {"share-paused", "Android نے اس فون پر شیئرنگ روک دی ہے۔ فون پر ایپ کھلنے پر یہ دوبارہ شروع ہو جائے گی۔"},
            {"session-replaced", "یہ آلہ پروگرام کی کسی دوسری کاپی سے جڑا ہوا ہے۔ یہاں کنکشن بحال کرنے کے لیے دوسری کاپی بند کریں۔"},
            {"e2e-missing", "یہ ڈیوائس ابھی محفوظ مواد وصول نہیں کر سکتی، اس لیے سرور کے ذریعے اسے کچھ نہیں بھیجا جاتا۔"},
            {"no-other-device", "اس اکاؤنٹ میں ابھی آپ کی کوئی دوسری ڈیوائس نہیں ہے۔ پہلے کسی دوسری ڈیوائس پر اس میں سائن ان کریں۔"},
            {"e2e-missing-peer", "جس ڈیوائس پر یہ مواد ہے وہ اسے ابھی محفوظ طریقے سے نہیں بھیج سکتی، اس لیے سرور کے ذریعے اس سے کچھ نہیں آتا۔"},
            {"key-changed", "اس ڈیوائس کی حفاظتی کلید بدل گئی ہے، اس لیے اسے کچھ نہیں بھیجا جا رہا۔ اکاؤنٹ سے ڈیوائس ہٹا کر دوبارہ شامل کریں۔"},
            {"server-no-e2e", "یہ سرور محفوظ مواد نہیں لے جا سکتا، اس لیے فولڈرز، نشریات اور کلپ بورڈ اس کے ذریعے نہیں جاتے۔"},
            {"sealed-failed", "یہ اس ڈیوائس پر نہیں کھل سکا۔ دوسری ڈیوائس سے دوبارہ کوشش کریں۔"},
            {"format-unsupported", "یہ فارمیٹ اس پروگرام کی معاونت سے نیا ہے۔ کچھ بھی درآمد نہیں کیا گیا۔ ہم آہنگ پروگرام استعمال کریں۔"},
            {"admin-disabled", "اس سرور پر ریموٹ ایڈمنسٹریشن بند ہے۔ اسے سرور کی سیٹنگز میں، خود سرور والے کمپیوٹر پر آن کریں۔"},
            {"not-found", "اس پروگرام کی معیاری سیٹنگز ابھی سرور پر محفوظ نہیں کی گئیں۔ پہلے انہیں محفوظ کریں۔"},
            {"invalid-payload", "سرور نے یہ سیٹنگز قبول نہیں کیں: یہ خراب ہیں یا بہت بڑی ہیں۔"},
            {"app-id-mismatch", "یہ سرور اس اکاؤنٹ کے لیے اس پروگرام کی سیٹنگز نہیں رکھتا۔"},
            {"version-incompatible", "سرور سیٹنگز فارمیٹ کے اس ورژن کو سپورٹ نہیں کرتا۔"},
            {"settings-not-addressed", "یہ ڈیوائس معیاری سیٹنگز محفوظ ہونے کے بعد شامل کی گئی تھی، اس لیے یہ انہیں کھول نہیں سکتی۔ کسی ایسے ڈیوائس سے معیاری سیٹنگز دوبارہ محفوظ کریں جس پر وہ سیٹنگز پہلے سے موجود ہیں۔"},
            {"ended", "نشریات ختم ہو گئی ہیں۔"},
            {"refused", "سرور نے اسے مسترد کر دیا۔"}
        }
        Dim ui As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"door_button", "کنیکٹ کیوں نہیں ہو رہا؟.."},
            {"dialog_title", "کنکشن تشخیص"},
            {"what_happened", "کیا ہوا:"},
            {"what_to_try", "کیا آزمائیں:"},
            {"btn_next_step", "اگلا قدم"},
            {"btn_details", "تفصیلات"},
            {"btn_copy", "کاپی کریں"},
            {"btn_close", "بند کریں"},
            {"btn_open_settings", "Windows ترتیبات کھولیں"},
            {"check_visibility", "کیا میرا سرور باہر سے نظر آتا ہے؟"},
            {"checking", "چیک ہو رہا ہے.."},
            {"reachable", "انٹرنیٹ سے قابلِ رسائی۔"},
            {"not_reachable", "گھر سے باہر کے آلات ابھی اس پی سی تک نہیں پہنچ پا رہے۔"},
            {"could_not_check", "ابھی رسائی چیک نہیں ہو سکی۔"},
            {"likely_causes", "یقینی بنائیں کہ آپ نے بیرونی پتہ درج کیا ہے (صرف گھریلو پتہ نہیں)، گھر کے راؤٹر کی ترتیبات میں اس پی سی کو اجازت دیں (اگر گھر کا کوئی دوسرا پی سی پہلے ہی یہ نمبر استعمال کر رہا ہے تو کوئی اور نمبر منتخب کریں)، یا اپنے انٹرنیٹ فراہم کنندہ سے پوچھیں کہ آیا باہر سے آنے والے کنکشن بند ہیں۔"},
            {"codes_copied", "تشخیصی کوڈ کلپ بورڈ پر کاپی ہو گئے۔"},
            {"diagnosis_running", "کنکشن جانچا جا رہا ہے.."},
            {"diagnosis_codes", "کوڈز"},
            {"diagnosis_no_settings_page", "اس مرحلے کے لیے کوئی Windows سیٹنگز صفحہ نہیں ہے۔"}
        }
        AddLocale("ur", steps, msgs, ui)
    End Sub

End Module
#End If
