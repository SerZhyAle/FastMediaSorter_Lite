#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Globalization

' Ticket 187 T-4: the words of the viewer's own exchange entries - the "Add from an exchange server.." dialog, the per-entry groups of the
' directory view, signing out. One sentence per state and per refusal. The product name appears only where it is the NAME of another program
' (Share Manager), a proper name that is not translated. A server, a login and a fingerprint are shown to the person who typed them and are
' never written to a log. House style: ".." for an ellipsis, a plain hyphen, ё in Russian. The tables: Localization.ExchangeEntries.vb.

Friend NotInheritable Class ExchangeEntryText
    Private Sub New()
    End Sub

    Friend Shared Function FlowFailure(result As ExchangeConnectResult, register As Boolean, Optional oneTimeCode As Boolean = False) As String
        Select Case result.Kind
            Case ExchangeConnectResultKind.InputRefused
                Return InputRefusal(result.Input.Reason, result.Input.Looks)
            Case ExchangeConnectResultKind.TrustDeclined
                Return EnrollFailure(ExchangeConsumerEnrollOutcome.Untrusted, ExchangeRefusal.Unknown)
            Case ExchangeConnectResultKind.Added, ExchangeConnectResultKind.PinMismatch, ExchangeConnectResultKind.Cancelled
                Return ""
            Case Else
                Return If(register, RegisterFailure(result.Enroll, result.Refusal), EnrollFailure(result.Enroll, result.Refusal, oneTimeCode))
        End Select
    End Function

    ' ---- the button and the dialog ---------------------------------------------------------------------------

    Friend Shared Function AddButton() As String
        Return Localization.T("Добавить с сервера обмена..")
    End Function

    Friend Shared Function ConnectTitle() As String
        Return Localization.T("Добавить с сервера обмена")
    End Function

    Friend Shared Function ConnectIntro() As String
        Return Localization.T("Вставьте строку подключения от владельца сервера или введите адрес сервера. Затем укажите логин и пароль учётной записи: в списке появятся все её папки - на других компьютерах и на этом.")
    End Function

    Friend Shared Function InputLabel() As String
        Return Localization.T("Строка подключения или адрес сервера")
    End Function

    Friend Shared Function PasteButton() As String
        Return Localization.T("Вставить")
    End Function

    Friend Shared Function OpenFileButton() As String
        Return Localization.T("Открыть файл..")
    End Function

    Friend Shared Function OpenFileFilter() As String
        Return Localization.T("Строка подключения (*.fmsexch)|*.fmsexch|Все файлы (*.*)|*.*")
    End Function

    ''' <summary>Rule 13 of the grammar proposal: the destination of the password, shown before the password field takes focus.</summary>
    Friend Shared Function Destination(hostPort As String) As String
        Return Localization.TF("Пароль будет отправлен на: {0}", hostPort)
    End Function

    ''' <summary>The `n` of the string: a hint written by whoever made it, never the title of the window and never in place of the address.</summary>
    Friend Shared Function ServerLabel(name As String) As String
        Return Localization.TF("Название в строке (не проверено): {0}", name)
    End Function

    Friend Shared Function LoginLabel() As String
        Return Localization.T("Логин")
    End Function

    Friend Shared Function PasswordLabel() As String
        Return Localization.T("Пароль")
    End Function

    Friend Shared Function ConnectButton() As String
        Return Localization.T("Подключиться")
    End Function

    ' ---- registration with an invitation (226 rule 1) -----------------------------------------------------------

    Friend Shared Function RegisterIntro() As String
        Return Localization.T("Строка - приглашение: в ней уже назван сервер. Придумайте логин и пароль учётной записи - программа создаст её на сервере и запомнит вход на этом компьютере.")
    End Function

    Friend Shared Function RegisterWithWordIntro() As String
        Return Localization.T("Введите слово-приглашение, которое вам дали, и придумайте логин и пароль - программа создаст учётную запись и запомнит вход на этом компьютере.")
    End Function

    Friend Shared Function UseInvitationWordLabel() As String
        Return Localization.T("Мне дали слово-приглашение")
    End Function

    Friend Shared Function InvitationWordLabel() As String
        Return Localization.T("Слово-приглашение")
    End Function

    Friend Shared Function InvitationWordNote() As String
        Return Localization.T("Введите слово-приглашение, которое вам дали. Оно не показывается на экране и нигде не сохраняется.")
    End Function

    Friend Shared Function InvitationWordNeeded() As String
        Return Localization.T("Введите слово-приглашение.")
    End Function

    Friend Shared Function RegisterButton() As String
        Return Localization.T("Создать учётную запись")
    End Function

    ''' <summary>The new password is typed twice; the label of the second field.</summary>
    Friend Shared Function PasswordTwiceLabel() As String
        Return Localization.T("Пароль ещё раз")
    End Function

    ''' <summary>The words of one row of the common message table (item CZ) in the current language, as the table has them (item DA).
    ''' A code the table does not know reads as its generic refusal.</summary>
    Friend Shared Function TableText(message As ConnectionDiagnosisMessage) As String
        Return ExchangeResourceText.SealedText(message)
    End Function

    ''' <summary>The server's password policy in words, shown before the first refusal.</summary>
    Friend Shared Function PasswordPolicyNote() As String
        Return Localization.T("Пароль: не короче 10 символов, с заглавной латинской буквой, со строчной латинской буквой и с цифрой.")
    End Function

    ''' <summary>The policy's own sentence of a password that does not pass (verdict 0-3 of ExchangePasswordVerdict).</summary>
    Friend Shared Function PasswordPolicyFailure(verdict As Integer) As String
        Select Case verdict
            Case 0 : Return Localization.T("Пароль короче 10 символов.")
            Case 1 : Return Localization.T("В пароле нет заглавной латинской буквы.")
            Case 2 : Return Localization.T("В пароле нет строчной латинской буквы.")
            Case Else : Return Localization.T("В пароле нет цифры.")
        End Select
    End Function

    Friend Shared Function PasswordsDiffer() As String
        Return Localization.T("Пароли в двух полях не совпали.")
    End Function

    ''' <summary>The refusals of a registration, one sentence each - a used code and a wrong code say the same (224 rule 6).</summary>
    Friend Shared Function RegisterFailure(outcome As ExchangeConsumerEnrollOutcome, refusal As ExchangeRefusal) As String
        Select Case outcome
            Case ExchangeConsumerEnrollOutcome.BadInput
                Return Localization.T("Укажите логин и пароль.")
            Case ExchangeConsumerEnrollOutcome.Refused
                ' each refusal in the words of its own row of the common message table (items CZ, DA: `invitation-invalid`, `login-taken`,
                ' `password-policy`, `version-unsupported` ..). `bad-credentials` is what a server older than the amendments of item AQ
                ' answered to every registration refusal: it keeps the one sentence that covers its three causes.
                If refusal = ExchangeRefusal.BadCredentials Then Return Localization.T("Приглашение не подошло, уже использовано, или такой логин уже занят.")
                Return TableText(ConnectionDiagnosisMessages.OfWire(ExchangeRefusals.WireName(refusal)))
            Case Else
                Return EnrollFailure(outcome, refusal)
        End Select
    End Function

    Friend Shared Function Connecting() As String
        Return Localization.T("Подключаюсь..")
    End Function

    Friend Shared Function Added(name As String) As String
        Return Localization.TF("Сервер «{0}» добавлен. Отметьте папки, которые нужны в списке ресурсов.", name)
    End Function

    ' ---- what a refused input is not --------------------------------------------------------------------------

    Friend Shared Function InputRefusal(reason As String, looks As String) As String
        Select Case reason
            Case ExchangeConnectionStringReason.NewerMajor
                ' DEVICE-EXCHANGE 1.3 (amendment 2026-10-17): the canonical local row `format-unsupported`, no "update" demand
                Return ConnectionDiagnosisLocalization.FormatUnsupportedText()
            Case ExchangeConnectionStringReason.NotAString
                If looks = ExchangeConnectionStringReason.LooksShareCode Then
                    Return Localization.T("Это код общей папки, а не строка подключения к серверу обмена. Код добавляют кнопкой «Добавить..» в ресурсах.")
                End If
                If looks = ExchangeConnectionStringReason.LooksUrl Then
                    Return Localization.T("Это веб-адрес, а не строка подключения. Строка подключения начинается с FMSEXCH1:")
                End If
                Return Localization.T("Это не строка подключения к серверу обмена и не адрес сервера.")
            Case ExchangeConnectionStringReason.BadX
                Return Localization.T("В строке неверный адрес сервера.")
            Case ExchangeConnectionStringReason.BadFingerprint
                Return Localization.T("В строке повреждён проверочный код сервера. Попросите прислать строку ещё раз.")
            Case ExchangeConnectionStringReason.FileTooLong, ExchangeConnectionStringReason.FileLines
                Return Localization.T("Файл не похож на строку подключения: в нём должна быть одна короткая строка.")
            Case Else
                Return Localization.T("Строка повреждена или скопирована не целиком. Скопируйте её ещё раз.")
        End Select
    End Function

    ' ---- the trust rule --------------------------------------------------------------------------------------

    ''' <summary>A leaf that is not the one the string pinned: plain sentence in front; both verification codes go behind Details in the dialog.</summary>
    Friend Shared Function PinMismatch(hostPort As String, expected As String, seen As String, Optional isNotNamed As Boolean = False) As String
        Return TableText(If(isNotNamed, ConnectionDiagnosisMessages.CertificateNotNamed, ConnectionDiagnosisMessages.CertificateChanged))
    End Function

    ''' <summary>A leaf the platform does not accept and no string pinned: plain sentence in front; verification code goes behind Details in the dialog.</summary>
    Friend Shared Function TrustQuestion(hostPort As String, fingerprint As String) As String
        Return Localization.TF("Программа ещё не знает сервер обмена {0}. Продолжайте, только если доверяете ему. Доверять этому серверу и запомнить его?",
                               hostPort)
    End Function

    Friend Shared Function VerificationCodeLabel() As String
        Return Localization.T("Код проверки сервера")
    End Function

    Friend Shared Function ExpectedCodeLabel() As String
        Return Localization.T("Ожидался код проверки")
    End Function

    Friend Shared Function ReceivedCodeLabel() As String
        Return Localization.T("Получен код проверки")
    End Function

    Friend Shared Function TrustTitle() As String
        Return Localization.T("Новый сервер обмена")
    End Function

    ' ---- the answer of the server ----------------------------------------------------------------------------

    Friend Shared Function EnrollFailure(outcome As ExchangeConsumerEnrollOutcome, refusal As ExchangeRefusal, Optional oneTimeCode As Boolean = False) As String
        Select Case outcome
            Case ExchangeConsumerEnrollOutcome.BadInput
                Return Localization.T("Укажите адрес сервера, логин и пароль.")
            Case ExchangeConsumerEnrollOutcome.Untrusted
                Return Localization.T("Сервер не подтверждён, поэтому ничего не отправлено. Подтвердите сервер и повторите вход.")
            Case ExchangeConsumerEnrollOutcome.Refused
                ' each refusal in the words of its own row of the common message table (items CZ, DA: never reworded), as the
                ' Share Manager's EnrollRow does; an unknown reason is the generic refusal row
                Return TableText(ConnectionDiagnosisMessages.OfWire(ExchangeRefusals.WireName(refusal), oneTimeCode))
            Case ExchangeConsumerEnrollOutcome.TlsFailed
                Return Localization.T("По этому адресу нет сервера обмена, или он не использует защищённое соединение.")
            Case ExchangeConsumerEnrollOutcome.Network
                Return Localization.T("Сервер не отвечает. Проверьте адрес и сеть.")
            Case ExchangeConsumerEnrollOutcome.TimedOut
                Return Localization.T("Сервер не ответил вовремя.")
            Case ExchangeConsumerEnrollOutcome.Unanswered
                Return TableText(ConnectionDiagnosisMessages.Unanswered)
            Case ExchangeConsumerEnrollOutcome.StoreFailed
                Return Localization.T("Вход выполнен, но ключ входа не удалось сохранить на этом компьютере. Повторите попытку.")
            Case ExchangeConsumerEnrollOutcome.TooMany
                Return Localization.TF("Серверов уже {0}: удалите ненужные и повторите.", ExchangeEntryStore.MaxEntries)
            Case Else
                Return Localization.T("Сервер ответил непонятно. Повторите попытку позже.")
        End Select
    End Function

    ' ---- the directory view, one group per entry -------------------------------------------------------------

    Friend Shared Function NoServerYet() As String
        Return Localization.T("Сервер обмена ещё не добавлен. Нажмите «Добавить с сервера обмена..»: адрес, логин и пароль - и здесь появятся все папки вашей учётной записи.")
    End Function

    Friend Shared Function EntryHeader(displayName As String, login As String, state As String) As String
        Return Localization.TF("{0} ({1}) - {2}", displayName, login, state)
    End Function

    Friend Shared Function StateText(state As ExchangeAgentState, Optional lastReason As String = "") As String
        Select Case state
            Case ExchangeAgentState.Online : Return Localization.T("на связи")
            Case ExchangeAgentState.Reconnecting
                If String.Equals(lastReason, ConnectionDiagnosisMessages.SessionReplaced.Code, StringComparison.Ordinal) Then
                    Return TableText(ConnectionDiagnosisMessages.SessionReplaced)
                End If
                Return Localization.T("соединяюсь..")
            Case ExchangeAgentState.Connecting : Return Localization.T("соединяюсь..")
            Case ExchangeAgentState.SignInAgain : Return Localization.T("нужно войти заново")
            Case ExchangeAgentState.PinMismatch : Return Localization.T("сервер изменился, нужно подтвердить")
            Case ExchangeAgentState.UpdateNeeded : Return TableText(ConnectionDiagnosisMessages.VersionUnsupported)   ' item CZ: different versions, no "update" demand
            Case Else : Return Localization.T("нет связи")
        End Select
    End Function

    Friend Shared Function SignOutButton() As String
        Return Localization.T("Выйти из этого сервера")
    End Function

    Friend Shared Function SignInAgainButton() As String
        Return Localization.T("Войти заново..")
    End Function

    Friend Shared Function AttachAllButton() As String
        Return Localization.T("Подключить всё, что в списке")
    End Function

    Friend Shared Function AutoAttachCheckbox() As String
        Return Localization.T("Подключать новые папки этой учётной записи сами")
    End Function

    Friend Shared Function AutoAttachNote() As String
        Return Localization.T("Выключено: новая папка появляется в списке с пустой отметкой, и вы решаете сами. Включено: каждая новая папка этой учётной записи попадает в ресурсы без вопроса.")
    End Function

    Friend Shared Function SignOutQuestion(displayName As String, login As String) As String
        Return Localization.TF("Выйти из сервера обмена «{0}» ({1})?{2}{2}Подключённые ресурсы останутся в списке, но не откроются, пока вы не войдёте снова. Сохранённый вход на этом компьютере будет удалён.",
                               displayName, login, vbLf)
    End Function

    Friend Shared Function SignedOut(displayName As String) As String
        Return Localization.TF("Вы вышли из сервера «{0}». Подключённые ресурсы остались в списке.", displayName)
    End Function

    Friend Shared Function AttachedCount(count As Integer) As String
        Return Localization.TF("Подключено папок: {0}.", count)
    End Function

    ''' <summary>The one line "attach everything listed" ends with: the number when something was attached, otherwise why there was nothing
    ''' to do. With skipped folders it is the head of a report that names each of them.</summary>
    Friend Shared Function AttachAllLine(result As ExchangeAttachAllResult) As String
        If Not result.ListKnown Then Return Localization.T("Список папок ещё не получен. Подождите немного и нажмите ещё раз.")
        If result.Skipped.Count > 0 Then
            If result.Attached = 0 Then Return Localization.T("Ничего нового не подключено. Ниже - папки и причины.")
            Return Localization.TF("Подключено папок: {0}. Не подключено: {1}. Ниже - почему.", result.Attached, result.Skipped.Count)
        End If
        If result.Attached > 0 Then Return AttachedCount(result.Attached)
        If result.AlreadyAttached > 0 Then Return Localization.T("Все папки из списка уже подключены.")
        Return Localization.T("В списке пока нет папок других устройств.")
    End Function

    ''' <summary>The state text of an attached resource whose entry is gone or has no token (the registry keeps it).</summary>
    Friend Shared Function ResourceNeedsSignIn() As String
        Return Localization.T("нужно войти заново")
    End Function

    ' ---- a welcome that names another address (the entries proposal's ask 2) ----------------------------------

    ''' <summary>The address the server announced, shown under the entry's own header: the user decides, nothing switches silently.</summary>
    Friend Shared Function AnnouncedAddress(address As String) As String
        Return Localization.TF("Сервер сообщил новый адрес: {0}", address)
    End Function

    Friend Shared Function UpdateAddressButton() As String
        Return Localization.T("Обновить адрес")
    End Function

    ''' <summary>The edit keeps the device, the sign-in key, the remembered certificate and every attached folder.</summary>
    Friend Shared Function UpdateAddressQuestion(oldAddress As String, newAddress As String) As String
        Return Localization.TF("Сервер обмена сменил адрес.{0}Был: {1}{0}Стал: {2}{0}{0}Обновить адрес записи? Устройство, сохранённый вход и подключённые папки сохраняются.",
                               vbLf, oldAddress, newAddress)
    End Function

    Friend Shared Function AddressUpdated(displayName As String) As String
        Return Localization.TF("Адрес сервера «{0}» обновлён.", displayName)
    End Function

    ''' <summary>The edit would make a twin of another entry: refused, nothing changed.</summary>
    Friend Shared Function AddressAlreadyAdded() As String
        Return Localization.T("Этот адрес с этим логином уже добавлен как другой сервер в списке.")
    End Function

    ' ---- handing a server on from an entry (ask 7) ------------------------------------------------------------

    Friend Shared Function HandOnButton() As String
        Return Localization.T("Скопировать строку подключения")
    End Function

    Friend Shared Function HandOnCopied() As String
        Return Localization.T("Строка подключения скопирована. Передайте её тому, кто должен добавить этот сервер.")
    End Function

    ''' <summary>No announced address means nothing to hand on - the entry's own address is never a guess (ask 7).</summary>
    Friend Shared Function HandOnNoEndpoint() As String
        Return Localization.T("Строка недоступна: сервер не сообщил адрес для клиентов.")
    End Function

    Friend Shared Function HandOnCopyFailed() As String
        Return Localization.T("Не удалось скопировать строку в буфер обмена.")
    End Function

    ' ---- changing the account's password (226 rule 4) ----------------------------------------------------------

    Friend Shared Function ChangePasswordButton() As String
        Return Localization.T("Сменить пароль..")
    End Function

    Friend Shared Function ChangePasswordTitle(accountName As String) As String
        Return Localization.TF("Смена пароля: {0}", accountName)
    End Function

    Friend Shared Function ChangePasswordOldLabel() As String
        Return Localization.T("Старый пароль")
    End Function

    Friend Shared Function ChangePasswordNewLabel() As String
        Return Localization.T("Новый пароль")
    End Function

    Friend Shared Function ChangePasswordRepeatLabel() As String
        Return Localization.T("Новый пароль ещё раз")
    End Function

    Friend Shared Function ChangePasswordNeedOld() As String
        Return Localization.T("Укажите старый пароль.")
    End Function

    ''' <summary>The success sentence: this device keeps working, the account's OTHER devices must sign in again.</summary>
    Friend Shared Function PasswordChanged() As String
        Return Localization.T("Пароль сменён. Этот компьютер продолжает работать, а другие устройства учётной записи должны войти заново.")
    End Function

    ''' <summary>The refusals of a password change, one sentence each.</summary>
    Friend Shared Function ChangePasswordFailure(refusal As ExchangeRefusal) As String
        Select Case refusal
            Case ExchangeRefusal.BadCredentials : Return Localization.T("Старый пароль не подошёл.")
            Case ExchangeRefusal.RateLimited : Return Localization.T("Слишком много попыток. Подождите минуту и повторите.")
            Case Else : Return Localization.T("Сервер отказал в смене пароля.")
        End Select
    End Function

    Friend Shared Function ChangePasswordNoStream() As String
        Return Localization.T("Нет связи с сервером. Подключитесь и повторите.")
    End Function

    ' ---- saved settings for other devices (ticket L0296, FMSWIN-0810, DEVICE-EXCHANGE 1.12 items EN-ER) --------

    Friend Shared Function SaveStandardButton() As String
        Return Localization.T("Сохранить настройки для моих других устройств..")
    End Function

    Friend Shared Function ReadStandardButton() As String
        Return Localization.T("Прочитать настройки для моих других устройств..")
    End Function

    Friend Shared Function SaveStandardTitle(server As String) As String
        Return Localization.TF("Сохранить настройки для моих других устройств на «{0}»", server)
    End Function

    Friend Shared Function ReadStandardTitle(server As String) As String
        Return Localization.TF("Прочитать настройки для моих других устройств с «{0}»", server)
    End Function

    Friend Shared Function SaveStandardExplanation() As String
        Return Localization.T("Отмеченные группы сохраняются на сервере как настройки для моих других устройств и целиком заменяют прежние. Язык интерфейса, цветовая тема, пути, пароли, ключи и размеры окон остаются только на этом компьютере.")
    End Function

    Friend Shared Function ReadStandardExplanation() As String
        Return Localization.T("Значения отмеченных групп из настроек для моих других устройств заменят настройки на этом компьютере. Язык интерфейса, цветовая тема, пути, пароли, ключи и размеры окон не меняются. Дальнейшие изменения здесь остаются местными, пока вы снова не прочитаете эти настройки.")
    End Function

    Friend Shared Function OperatorCanReadNote() As String
        Return Localization.T("Оператор сервера может прочитать сохранённые настройки.")
    End Function

    ''' <summary>DEVICE-EXCHANGE 1.28 section 52 item HB: verbatim honest disclosure for `formatVersion` 2 sealed settings standards.</summary>
    Friend Shared Function SealedStandardNote() As String
        Return Localization.T("Стандартные настройки шифруются на вашем устройстве для других ваших устройств с этой программой. Тот, кто управляет сервером обмена, видит только время сохранения и размер, но не сами настройки.")
    End Function

    Friend Shared Function SaveStandardConfirm() As String
        Return Localization.T("Сохранить настройки")
    End Function

    Friend Shared Function ReadStandardConfirm() As String
        Return Localization.T("Прочитать настройки")
    End Function

    Friend Shared Function NoGroupChosen() As String
        Return Localization.T("Отметьте хотя бы одну группу.")
    End Function

    ''' <summary>The person-facing name of a group id of <see cref="ExchangeSettingsStandard.Groups"/>.</summary>
    Friend Shared Function GroupTitle(groupId As String) As String
        Select Case groupId
            Case ExchangeSettingsStandard.GroupGeneral : Return Localization.T("Общие")
            Case ExchangeSettingsStandard.GroupAppearance : Return Localization.T("Внешний вид")
            Case ExchangeSettingsStandard.GroupPlayback : Return Localization.T("Воспроизведение")
            Case ExchangeSettingsStandard.GroupShortcuts : Return Localization.T("Сочетания клавиш")
            Case Else : Return groupId
        End Select
    End Function

    ''' <summary>Formats a wire ISO-8601 UTC timestamp into local time using the person's culture format (no raw Z time).</summary>
    Friend Shared Function FormatLocalTimestamp(updatedAt As String,
                                                Optional culture As CultureInfo = Nothing,
                                                Optional timeZone As TimeZoneInfo = Nothing) As String
        If String.IsNullOrWhiteSpace(updatedAt) Then Return String.Empty
        Dim trimmed As String = updatedAt.Trim()
        Dim parsed As DateTimeOffset
        If DateTimeOffset.TryParse(trimmed, CultureInfo.InvariantCulture,
                                   DateTimeStyles.AssumeUniversal Or DateTimeStyles.AdjustToUniversal, parsed) Then
            Dim tz As TimeZoneInfo = If(timeZone, TimeZoneInfo.Local)
            Dim localTime As DateTimeOffset = TimeZoneInfo.ConvertTime(parsed, tz)
            Dim fmtCulture As CultureInfo = If(culture, CultureInfo.CurrentCulture)
            Return localTime.ToString("g", fmtCulture)
        End If
        Return trimmed
    End Function

    Friend Shared Function StandardSaved(version As Long, updatedAt As String,
                                         Optional culture As CultureInfo = Nothing,
                                         Optional timeZone As TimeZoneInfo = Nothing) As String
        Return Localization.TF("Настройки для моих других устройств сохранены (версия {0}, {1}).",
                               version, FormatLocalTimestamp(updatedAt, culture, timeZone))
    End Function

    Friend Shared Function StandardRead(updatedAt As String, count As Integer,
                                        Optional culture As CultureInfo = Nothing,
                                        Optional timeZone As TimeZoneInfo = Nothing) As String
        Return Localization.TF("Настройки для моих других устройств от {0} прочитаны: применено значений - {1}.",
                               FormatLocalTimestamp(updatedAt, culture, timeZone), count)
    End Function

    Friend Shared Function StandardReadNotStored() As String
        Return Localization.T("Настройки для моих других устройств применены, но записать их на этом компьютере не удалось. Запись будет повторена.")
    End Function

    Friend Shared Function SaveStandardNoAnswer() As String
        Return Localization.T("Сервер не ответил. Неизвестно, сохранились ли настройки для моих других устройств; повторное сохранение безопасно.")
    End Function

    Friend Shared Function ReadStandardNoAnswer() As String
        Return Localization.T("Сервер не ответил. Настройки на этом компьютере не изменились.")
    End Function

    Friend Shared Function StandardNotOffered() As String
        Return Localization.T("Этот сервер не хранит настройки для моих других устройств.")
    End Function

    Friend Shared Function StandardProtocol() As String
        Return Localization.T("Ответ сервера не удалось понять. Ничего не изменилось.")
    End Function

    Friend Shared Function StandardDamaged() As String
        Return Localization.T("Настройки для моих других устройств на сервере повреждены. Настройки на этом компьютере не изменились.")
    End Function

    ''' <summary>A refusal of a settings request, in the words of its item EP row (one table for every exchange client).</summary>
    Friend Shared Function StandardRefusal(refusal As ExchangeRefusal) As String
        Dim message As ConnectionDiagnosisMessage = ConnectionDiagnosisMessages.OfWire(ExchangeRefusals.WireName(refusal))
        Return ConnectionDiagnosisLocalization.GetMessageText(message.Code, Localization.CurrentCode)
    End Function

End Class
#End If
