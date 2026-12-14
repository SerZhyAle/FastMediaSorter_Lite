Option Strict On

''' <summary>
''' Shared RU/EN copy for the internet-access half of the Share feature, used by
''' both the Settings Share tab and the quick-share wizard. House prose style:
''' plain hyphen (never em-dash), the letter "ё" where correct, ".." not "...".
''' </summary>
Public Module ShareText

    ''' <summary>Warning shown when the user opts into internet access - one SFTP
    ''' server, one credential, all folders exposed the moment a port is open.</summary>
    Public Function SecurityText() As String
        Return Localization.T("Внимание: вы открываете SFTP-сервер в интернет. Доступ ко всем общим папкам получит любой, кто узнает адрес, логин и пароль. Не публикуйте QR-код и файл .fmscfg. Выключайте доступ, когда закончили.")
    End Function

    ''' <summary>Default hint under the primary QR when it is LAN-only (either the
    ''' user ticked "LAN only" or no usable internet path exists). Carries the
    ''' bearer-token caution (decision A, 2026-07-15): the QR/file IS the key, so a
    ''' light "don't show it to others" rides even on the reassuring LAN copy.</summary>
    Public Function LanHintText() As String
        Return Localization.T("Работает на телефоне в той же сети Wi-Fi. Ничего настраивать не нужно. Любой, у кого есть этот код или файл, получит доступ к папкам - не показывайте его посторонним.")
    End Function

    ''' <summary>Factual note (decision F, 2026-07-15): while a share runs, other
    ''' devices on the CURRENT network - including a public Wi-Fi - can reach this PC
    ''' on the share port, protected by the password. Deliberately calm, not a scare:
    ''' same-network access (home, office Wi-Fi) is an intended capability. Surfaced
    ''' near the share toggle and mirrored in the docs.</summary>
    Public Function NetworkReachNote() As String
        Return Localization.T("Пока раздача включена, устройства в вашей текущей сети (в том числе в публичном Wi-Fi) могут подключиться к этому ПК по паролю. Выключайте раздачу, когда она не нужна.")
    End Function

    ''' <summary>Hint under the primary QR when it carries BOTH addresses
    ''' (LAN + internet) - the S1006 default. The phone picks whichever is
    ''' reachable, so one scan works home and away; brief security nudge +
    ''' pointer to the internet-setup tab.</summary>
    Public Function CombinedHintText() As String
        Return Localization.T("Один код на дом и на улицу - телефон сам выберет доступный адрес. В коде есть и интернет-адрес: не публикуйте его, выключайте доступ, когда закончили. Настройка и проверка - на вкладке «Доступ из интернета».")
    End Function

    ''' <summary>Label of the §6 "exclude password" export safeguard.</summary>
    Public Function NoPasswordText() As String
        Return Localization.T("Не включать пароль в файл/QR")
    End Function

    ''' <summary>Hint shown while the password is excluded: the recipient will have
    ''' to type it, so the sender needs to see and pass it on out-of-band.</summary>
    Public Function NoPasswordHint(password As String) As String
        Dim pw As String = If(String.IsNullOrEmpty(password), "-", password)
        Return Localization.TF("Пароль не попадёт в файл/QR. Сообщите его получателю отдельно: {0}", pw)
    End Function

    ''' <summary>Contract §7: the config no longer fits a QR code (too many
    ''' per-folder settings) - never truncate, point the user at the file.</summary>
    Public Function QrOverflowText() As String
        Return Localization.T("Слишком много настроек для QR-кода - сохраните файл .fmscfg и отправьте его на телефон.")
    End Function

    ''' <summary>Shown on the Internet tab/wizard when a portforward path was found
    ''' but this PC's own LAN address could not be - the QR still works, just not
    ''' the fast local hop, and detection only re-runs on a fresh start/stop.</summary>
    Public Function LanUnknownText() As String
        Return Localization.T("Не удалось определить адрес этого ПК в локальной сети (проверьте, не включён ли VPN). Если телефон рядом, в той же сети, остановите и снова начните общий доступ, чтобы попробовать ещё раз - сейчас в QR-коде есть только адрес из интернета.")
    End Function

    ''' <summary>Shown instead of the plain UPnP-success text when the worker
    ''' could not independently cross-check that the connection is not behind a
    ''' hidden ISP-side NAT (the IP-echo query failed) - stronger than the
    ''' always-shown UPnP caveat, since here we genuinely do not know either way.</summary>
    Public Function ExternalUnverifiedText() As String
        Return Localization.T("Порт открыт автоматически (UPnP), но проверить, что провайдер не использует скрытый NAT, не удалось (не ответил внешний сервис проверки IP). Адрес может не работать извне - обязательно проверьте с телефона по мобильной сети.")
    End Function

    ''' <summary>Honest CGNAT explanation - forwarding cannot help.</summary>
    Public Function CgnatText() As String
        Return Localization.T("Ваш провайдер использует CGNAT (общий внешний адрес). Проброс портов не поможет - извне к этому ПК подключиться нельзя. По локальной сети всё работает как обычно.")
    End Function

    ''' <summary>Short (&lt;=~200 char) reachability line shown in the Share Manager and, through
    ''' <see cref="AccessNoteForExport"/>, embedded in the .fmscfg as the optional "accessNote"
    ''' the phone shows (Android S1014) when no access path connects. Describes the current
    ''' state and the concrete next step, worst-actionable-case first: dead forward
    ''' -&gt; CGNAT -&gt; IPv6-only -&gt; unconfirmed forward -&gt; confirmed -&gt; LAN-only.
    ''' Written in the PC UI language (the sharer's audience; FMSCFG 2.3 amendment A). "" when
    ''' nothing to say (no address at all). <paramref name="includeExternal"/> off = the
    ''' LAN-only export: the note must describe ONLY the LAN path, never the
    ''' internet reachability the config deliberately left out.</summary>
    Public Function AccessNote(reach As WorkerReachability, port As Integer,
                               Optional includeExternal As Boolean = True) As String
        Return AccessNoteCore(reach, port, includeExternal, english:=False)
    End Function

    ''' <summary>The separator between the note in the exporter's own language and its English
    ''' duplicate: one line feed. FMSCFG 2.3 amendment B leaves the separator to the exporter and
    ''' says an importer parses nothing out of the note, so the choice is ours; a line break keeps
    ''' each language on a line of its own, which also keeps a right-to-left note from reordering
    ''' around a neutral character that a " / " or " | " would put between two directions.</summary>
    Public Const AccessNoteLanguageSeparator As String = vbLf

    ''' <summary>
    ''' The <c>accessNote</c> as it goes into the .fmscfg (FMSCFG 2.3): the note in the PC's own UI
    ''' language, and - when that language is not English - the same note in English after it
    ''' (amendment B, a SHOULD), so a phone whose user cannot read the PC's language still reads the
    ''' state and the next step. English itself is written once, so the two canonical vectors the
    ''' producer is pinned against stay byte-identical. "" when there is nothing to say.
    ''' </summary>
    Public Function AccessNoteForExport(reach As WorkerReachability, port As Integer,
                                        Optional includeExternal As Boolean = True,
                                        Optional portVerdict As PortVerdict = PortVerdict.NotChecked) As String
        Dim own As String = AccessNoteCore(reach, port, includeExternal, english:=False, portVerdict:=portVerdict)
        If own.Length = 0 OrElse String.Equals(Localization.CurrentCode, "en", StringComparison.OrdinalIgnoreCase) Then Return own
        Dim en As String = AccessNoteCore(reach, port, includeExternal, english:=True, portVerdict:=portVerdict)
        ' A key the table has no English for would repeat the Russian source - never a "duplicate".
        If en.Length = 0 OrElse String.Equals(en, own, StringComparison.Ordinal) Then Return own
        Return own & AccessNoteLanguageSeparator & en
    End Function

    ''' <summary>The one ladder behind both: the same branches, in the UI language or in English.</summary>
    Private Function AccessNoteCore(reach As WorkerReachability, port As Integer,
                                    includeExternal As Boolean, english As Boolean,
                                    Optional portVerdict As PortVerdict = PortVerdict.NotChecked) As String
        If reach Is Nothing Then Return ""
        ' The PC's own firewall drops the port (ticket FMSWIN-0372): no path in the code works,
        ' whatever the router or an earlier external test said, so no rung below may be claimed.
        ' Without a check result the ladder is unchanged (the canonical vectors stay byte-identical).
        If portVerdict = PortVerdict.Blocked Then
            Return SayF(english, "Сейчас не подключиться: брандмауэр Windows на ПК закрывает порт {0}. На ПК нажмите на строку состояния в окне раздачи, чтобы открыть порт.", port)
        End If
        Dim lan As String = If(reach.LanAddress, "")
        Dim ext As String = If(reach.ExternalHost, "")
        Dim ipv6 As String = If(reach.Ipv6Address, "")
        If Not includeExternal Then
            ' LAN-only export: no internet/IPv6 address was embedded, so describe
            ' only the local path (never claim internet reachability the config omits).
            If lan.Length > 0 Then
                Return Say(english, "Работает в той же сети Wi-Fi (интернет-адрес намеренно не включён).")
            End If
            Return ""
        End If
        If reach.ExternalPortChecked AndAlso reach.ExternalPortOpen Then
            Return Say(english, "Работает по Wi-Fi и из интернета - проброшенный порт ответил на внешнюю проверку.")
        ElseIf reach.ExternalPortChecked AndAlso Not reach.ExternalPortOpen Then
            Return SayF(english, "Работает только в той же сети Wi-Fi. Интернет-порт {0} не ответил на внешнюю проверку - проверьте проброс порта на роутере или включите UPnP.", port)
        ElseIf reach.IsCgnat Then
            Return Say(english, "Работает только в той же сети Wi-Fi. Провайдер использует CGNAT - проброс порта не сработает; используйте адрес IPv6 (если показан) или VPN.")
        ElseIf ipv6.Length > 0 AndAlso ext.Length = 0 Then
            Return Say(english, "Работает по Wi-Fi и по IPv6 из сетей, где он поддерживается. Обычный проброс порта на этом подключении недоступен.")
        ElseIf ext.Length > 0 AndAlso reach.ExternalPort > 0 Then
            Return Say(english, "Работает по Wi-Fi и, если проброс/UPnP держится, из интернета - проверьте с телефона по мобильной сети.")
        ElseIf lan.Length > 0 Then
            Return SayF(english, "Работает в той же сети Wi-Fi. Для доступа из других сетей пробросьте TCP-порт {0} на {1} в роутере или включите UPnP.", port, lan)
        End If
        Return ""
    End Function

    ''' <summary>A registered string in the UI language, or - for the export's English duplicate -
    ''' in English, taken from the same table without touching the process-wide language.</summary>
    Private Function Say(english As Boolean, ru As String) As String
        Return If(english, EnglishOf(ru), Localization.T(ru))
    End Function

    Private Function SayF(english As Boolean, ru As String, ParamArray args As Object()) As String
        If Not english Then Return Localization.TF(ru, args)
        Return Localization.SafeFormat(EnglishOf(ru), args)
    End Function

    ''' <summary>Russian source string -> its English translation, built once from the registered
    ''' table. The language is NOT switched to read it: <c>Localization.CurrentCode</c> is process-wide
    ''' and a UI thread paints with it while an export is built, so flipping it - even briefly -
    ''' would put English captions on a window that did not ask for them. Column 0 of a table row is
    ''' English (the Russian key is the source, not a column).</summary>
    Private ReadOnly EnglishIndex As New Lazy(Of Dictionary(Of String, String))(
        Function()
            Dim index As New Dictionary(Of String, String)(StringComparer.Ordinal)
            For Each pair As KeyValuePair(Of String, String()) In Localization.All
                If pair.Value IsNot Nothing AndAlso pair.Value.Length > 0 AndAlso Not String.IsNullOrEmpty(pair.Value(0)) Then
                    index(pair.Key) = pair.Value(0)
                End If
            Next
            Return index
        End Function)

    Private Function EnglishOf(ru As String) As String
        Dim en As String = Nothing
        If EnglishIndex.Value.TryGetValue(ru, en) Then Return en
        Return ru
    End Function

    ''' <summary>Plain answer to "what actually works right now?", shown under the address
    ''' grid in the Share Manager. The grid alone is ambiguous: a running share prints a LAN
    ''' address and an internet address one under the other, which reads as "both work",
    ''' while the internet half normally still needs a port forward on the router. Ordered
    ''' worst-actionable-case first, the same ladder <see cref="AccessNote"/> walks - but
    ''' phrased for the sharer sitting at the PC, not for the phone.
    ''' <paramref name="port"/> is the port the outside world would use (the mapped external
    ''' port when there is one, else the listen port). "" when there is nothing to say yet.</summary>
    Public Function AccessStateLine(reach As WorkerReachability, port As Integer,
                                    Optional portVerdict As PortVerdict = PortVerdict.NotChecked,
                                    Optional listenPort As Integer = 0,
                                    Optional viaExchange As Boolean = False) As String
        If reach Is Nothing Then Return Localization.T("Проверяем, что доступно с телефона..")
        ' Ticket FMSWIN-0372: the PC's own firewall outranks every network fact below.
        If portVerdict = PortVerdict.Blocked Then
            Dim blockedPort As Integer = If(listenPort > 0, listenPort, port)
            If viaExchange Then
                Return Localization.TF("Прямое подключение по Wi-Fi и через интернет не работает: брандмауэр Windows на этом ПК закрывает порт {0}; устройства учётной записи подключаются через сервер обмена.",
                                       blockedPort)
            End If
            Return Localization.TF("Прямое подключение по Wi-Fi и через интернет не работает: брандмауэр Windows на этом ПК закрывает порт {0}.",
                                   blockedPort)
        End If
        Dim lan As String = If(reach.LanAddress, "")
        Dim ext As String = If(reach.ExternalHost, "")
        Dim ipv6 As String = If(reach.Ipv6Address, "")
        If reach.IsCgnat Then
            Return Localization.T("Сейчас работает только в вашей сети Wi-Fi. Провайдер использует CGNAT - доступ через интернет невозможен.")
        ElseIf reach.ExternalPortChecked AndAlso reach.ExternalPortOpen Then
            Return Localization.T("Работает и в вашей сети Wi-Fi, и через интернет - внешний порт ответил на проверку снаружи.")
        ElseIf reach.ExternalPortChecked AndAlso Not String.IsNullOrEmpty(reach.PortMapMethod) Then
            ' A mapping demonstrably exists (UPnP/NAT-PMP reported one) and the outside
            ' still cannot get in, so "there is no forward on the router" would be a wrong
            ' guess about the one thing we can actually see. What is left upstream: the
            ' provider filtering inbound connections, or the check itself being refused.
            Return Localization.TF("Сейчас работает только в вашей сети Wi-Fi. Порт {0} открыт на роутере автоматически (UPnP), но снаружи не отвечает - похоже, входящие подключения закрывает провайдер.", port)
        ElseIf reach.ExternalPortChecked Then
            Return Localization.TF("Сейчас работает только в вашей сети Wi-Fi. Порт {0} снаружи не отвечает - похоже, на роутере нет проброса.", port)
        ElseIf ext.Length > 0 AndAlso Not String.IsNullOrEmpty(reach.PortMapMethod) Then
            ' UPnP/NAT-PMP already mapped it, so "go configure the router" would be wrong
            ' advice - what is missing here is only the confirmation from outside.
            Return Localization.T("Сейчас надёжно работает только в вашей сети Wi-Fi. Порт открыт автоматически (UPnP), но снаружи это ещё не проверено.")
        ElseIf ext.Length > 0 Then
            Return Localization.T("Сейчас надёжно работает только в вашей сети Wi-Fi. Адрес из интернета известен, но снаружи ещё не проверен - обычно для него нужен проброс порта на роутере.")
        ElseIf ipv6.Length > 0 Then
            Return Localization.T("Работает в вашей сети Wi-Fi и по IPv6 - там, где провайдер телефона его поддерживает.")
        ElseIf lan.Length > 0 Then
            Return Localization.T("Работает только в вашей сети Wi-Fi. Адрес из интернета не определён.")
        End If
        Return ""
    End Function

    ''' <summary>The concrete next step under <see cref="AccessStateLine"/>. The two goals a
    ''' user can have at this point lead to two different controls, and the window shows both
    ''' at once - so name each with the goal it serves instead of leaving the choice implicit.
    ''' "" while reachability is still being determined: there is no honest advice yet.</summary>
    Public Function AccessNextStepLine(reach As WorkerReachability,
                                       Optional portVerdict As PortVerdict = PortVerdict.NotChecked) As String
        Select Case NextStepOf(reach, portVerdict)
            Case NextStep.OpenFirewall
                Return Localization.T("Дальше: нажмите на красную строку состояния вверху - программа откроет порт в брандмауэре Windows (Windows попросит подтверждения).")
            Case NextStep.ShareAnywhere
                Return Localization.T("Дальше: нажмите «Поделиться» вверху - получите QR-код, который телефон прочитает и дома, и в дороге.")
            Case NextStep.ShareAtHome
                Return Localization.T("Дальше: нажмите «Поделиться» вверху - получите QR-код для домашней сети. Настройка роутера здесь не поможет.")
            Case NextStep.TestOutside
                Return Localization.T("Дальше - на выбор. Только дома: нажмите «Поделиться» вверху и покажите QR-код телефону. Из любой сети: нажмите «Проверить доступ из интернета» или проверьте с телефона по мобильной сети.")
            Case NextStep.SetUpRouter
                Return Localization.T("Дальше - на выбор. Только дома: нажмите «Поделиться» вверху и покажите QR-код телефону, больше ничего не нужно. Из любой сети: следующий шаг - настроить роутер (кнопки ниже).")
            Case Else
                Return ""
        End Select
    End Function

    ''' <summary><see cref="AccessNextStepLine"/> as the page <c>internet</c> says it (ticket FMSWIN-0400, part 11-F1): the
    ''' same ladder, naming the page's rows, commands and groups instead of the old window's controls.</summary>
    Public Function AccessPageNextStepLine(reach As WorkerReachability,
                                           Optional portVerdict As PortVerdict = PortVerdict.NotChecked) As String
        Select Case NextStepOf(reach, portVerdict)
            Case NextStep.OpenFirewall
                Return Localization.T("Дальше: нажмите «Открыть порт..» в строке «Брандмауэр Windows» ниже - программа откроет порт в брандмауэре Windows (Windows попросит подтверждения).")
            Case NextStep.ShareAnywhere
                Return Localization.T("Дальше: создайте код подключения на странице «Подключение телефона» - телефон прочитает его и дома, и в дороге.")
            Case NextStep.ShareAtHome
                Return Localization.T("Дальше: создайте код для домашней сети на странице «Подключение телефона». Настройка роутера здесь не поможет.")
            Case NextStep.TestOutside
                Return Localization.T("Дальше - на выбор. Только дома: создайте код на странице «Подключение телефона» и покажите QR-код телефону. Из любой сети: нажмите «Проверить доступ снаружи» или проверьте с телефона по мобильной сети.")
            Case NextStep.SetUpRouter
                Return Localization.T("Дальше - на выбор. Только дома: создайте код на странице «Подключение телефона» и покажите QR-код телефону, больше ничего не нужно. Из любой сети: следующий шаг - настроить роутер (группа «Настройка роутера» ниже).")
            Case Else
                Return ""
        End Select
    End Function

    Private Enum NextStep
        None
        OpenFirewall
        ShareAnywhere
        ShareAtHome
        TestOutside
        SetUpRouter
    End Enum

    Private Function NextStepOf(reach As WorkerReachability, portVerdict As PortVerdict) As NextStep
        If reach Is Nothing Then Return NextStep.None
        If portVerdict = PortVerdict.Blocked Then Return NextStep.OpenFirewall
        If reach.ExternalPortChecked AndAlso reach.ExternalPortOpen Then Return NextStep.ShareAnywhere
        If reach.IsCgnat Then Return NextStep.ShareAtHome
        If Not reach.ExternalPortChecked AndAlso Not String.IsNullOrEmpty(reach.ExternalHost) AndAlso
           Not String.IsNullOrEmpty(reach.PortMapMethod) Then
            Return NextStep.TestOutside
        End If
        Return NextStep.SetUpRouter
    End Function

    ' --- internet-access test (the "Проверить доступ из интернета" button) ------

    ''' <summary>Title of the modal that reports the internet-access test. The test used
    ''' to answer into the window's bottom status strip - the far corner from the button
    ''' that starts it, so the answer read as unrelated to the click. It is a
    ''' user-initiated one-shot check, so it answers where the user is looking: in a
    ''' dialog, verdict first, with the reasoning under it.</summary>
    Public Function AccessTestTitle() As String
        Return Localization.T("Проверка доступа из интернета")
    End Function

    ''' <summary>The address being probed, spelled out in the dialog - the verdict lines
    ''' below stay readable without repeating "host:port" in every branch.</summary>
    Public Function AccessTestTargetLine(endpoint As String) As String
        Return Localization.TF("Проверяемый адрес: {0}", endpoint)
    End Function

    ''' <summary>Progress line while the probe runs.</summary>
    Public Function AccessTestRunningLine(endpoint As String) As String
        Return Localization.TF("Проверка {0} ..", endpoint)
    End Function

    ''' <summary>One-line verdict. Also the line the main window keeps in its status
    ''' strip after the dialog closes, so the two never word the same result
    ''' differently.</summary>
    Public Function AccessTestResultLine(res As SftpProbe.ProbeResult, endpoint As String) As String
        Select Case res
            Case SftpProbe.ProbeResult.SshOk
                ' NOT "internet access works". The probe leaves from this PC and comes back
                ' through the router's own WAN address, so it never reaches the internet:
                ' it proves the forwarding rule points here, and says nothing about whether
                ' the provider lets an inbound connection through. Claiming otherwise put a
                ' green "works" next to the worker's honest "the outside got no answer".
                Return Localization.TF("Сервер ответил по внешнему адресу {0} - но проверка не покидала вашу сеть.", endpoint)
            Case SftpProbe.ProbeResult.PortOpen
                Return Localization.TF("Порт открыт, но SFTP не ответил: {0}", endpoint)
            Case SftpProbe.ProbeResult.ClosedBeforeBanner
                ' SHARE-SESSION 1.3 (iii): hung up before any banner - undetermined, never "not SFTP". The sentence is the viewer's own.
                Return Localization.T("Сервер закрыл соединение, не успев ответить. Возможно, достигнут предел подключений; повторите через минуту.")
            Case SftpProbe.ProbeResult.Timeout, SftpProbe.ProbeResult.Refused
                Return Localization.T("С этого ПК не отвечает. Роутер может не пускать на свой адрес изнутри - проверьте с телефона по мобильной сети.")
            Case Else
                Return Localization.T("Адрес некорректен.")
        End Select
    End Function

    ''' <summary>What the verdict means and what to do about it - the part that did not
    ''' fit a status line. The negative case gets the longest text on purpose: it is the
    ''' only outcome that is NOT conclusive (the probe leaves from the same PC, so a
    ''' router without NAT loopback refuses its own external address even when the
    ''' forward is correct), and the honest next step is a phone on mobile data.</summary>
    Public Function AccessTestDetail(res As SftpProbe.ProbeResult) As String
        Select Case res
            Case SftpProbe.ProbeResult.SshOk
                Return Localization.T("Запрос ушёл с этого ПК на внешний адрес роутера и вернулся внутрь - так проверяется правило проброса, но не то, пускает ли провайдер входящие подключения снаружи. Окончательно подтвердит только телефон: выключите на нём Wi-Fi, оставьте мобильный интернет и откройте QR-код.")
            Case SftpProbe.ProbeResult.PortOpen
                Return Localization.T("Порт снаружи открыт, но ответила не наша программа. Обычно так бывает, когда правило проброса на роутере ведёт на другое устройство или этот порт занят другой службой. Проверьте правило: внешний порт должен вести на этот ПК и на порт раздачи.")
            Case SftpProbe.ProbeResult.ClosedBeforeBanner
                Return ""   ' the headline already says all there is to say: nothing is known about the peer
            Case SftpProbe.ProbeResult.Timeout, SftpProbe.ProbeResult.Refused
                Return Localization.T("Проверка идёт с этого же ПК, поэтому она не окончательная: многие роутеры не пускают запрос на свой внешний адрес изнутри домашней сети. Надёжный способ - открыть QR-код на телефоне, выключив на нём Wi-Fi и оставив мобильный интернет. Если и так подключиться не удаётся, настройте проброс порта - кнопка «Как настроить доступ через интернет».")
            Case Else
                Return Localization.T("Адрес из интернета ещё не определён.")
        End Select
    End Function

    ''' <summary><see cref="AccessTestDetail"/> as the page <c>internet</c> says it: the inconclusive negative ends by naming
    ''' the router group instead of the old window's button.</summary>
    Public Function AccessPageTestDetail(res As SftpProbe.ProbeResult) As String
        Select Case res
            Case SftpProbe.ProbeResult.Timeout, SftpProbe.ProbeResult.Refused
                Return Localization.T("Проверка идёт с этого же ПК, поэтому она не окончательная: многие роутеры не пускают запрос на свой внешний адрес изнутри домашней сети. Надёжный способ - открыть QR-код на телефоне, выключив на нём Wi-Fi и оставив мобильный интернет. Если и так подключиться не удаётся, настройте проброс порта - группа «Настройка роутера» ниже.")
            Case Else
                Return AccessTestDetail(res)
        End Select
    End Function

    ' --- opt-in server-features enablement (SPECIFICATION_SHARE_SERVER_OPTIN_INSTALL) ---

    ''' <summary>Heading of the enable-sharing dialog / Settings-tab panel.</summary>
    Public Function ServerEnableTitle() As String
        Return Localization.T("Включить общий доступ к папкам")
    End Function

    ''' <summary>What/why body shown before the one UAC prompt. States the network
    ''' exposure honestly and that it needs administrator rights once.
    '''
    ''' Names EVERYTHING the switch enables (APP-BEHAVIOUR rule 4, ticket 028 Ф-6): the
    ''' earlier text said nothing about the router port mapping and the public-address
    ''' check that run once sharing starts, and it promised "for reading" while a newly
    ''' added folder is shared writable by default. It also says how to take it back.</summary>
    Public Function ServerEnableBody() As String
        Return Localization.T("Чтобы делиться папками с телефоном Android, нужна небольшая фоновая служба и разрешение сетевого доступа Windows - для этого один раз понадобятся права администратора. Пока раздача включена, выбранные вами папки доступны по сети для чтения, а папки с разрешённой записью - и для записи. Если не отмечено «Только локальная сеть», программа также автоматически открывает доступ из интернета и проверяет его через внешний сервис. Всё это можно выключить в любой момент: Настройки менеджера - Сеть - «Выключить функции сервера..». Продолжить?")
    End Function

    ''' <summary>The link under every in-app elevation (ticket 037 Ф-4, INSTALL-TRUST rule 7):
    ''' the dialog that raises a UAC prompt is a first-run surface, so it points at the page
    ''' that itemizes every elevation and its undo.</summary>
    Public Function TrustLinkText() As String
        Return Localization.T("Зачем нужны права администратора и как их забрать обратно")
    End Function

    ''' <summary>That page in the language the Share Manager is speaking.</summary>
    Public Function TrustPageUrl() As String
        Return SitePages.TrustPageUrl(Localization.CurrentCode)
    End Function

    ''' <summary>The withdrawal of that consent (ticket 028 Ф-6): what it stops and what it removes.</summary>
    Public Function ServerDisableQuestion() As String
        Return Localization.T("Выключить функции сервера? Раздача остановится, подключённые телефоны будут отключены, а разрешение сетевого доступа Windows будет удалено - для этого понадобятся права администратора. Список папок и пароль сохранятся; включить всё снова можно в любой момент.")
    End Function

    ''' <summary>Shorter intro for the Settings tab's enablement panel (the primary,
    ''' always-discoverable opt-in home).</summary>
    Public Function ServerEnablePanelIntro() As String
        Return Localization.T("Общий доступ к папкам для телефона Android не включён. Он добавляет небольшой фоновый SFTP-сервер и одно разрешение в брандмауэре Windows (нужны права администратора один раз).")
    End Function

    ''' <summary>The primary action button label (both dialog and panel).</summary>
    Public Function ServerEnableButton() As String
        Return Localization.T("Установить функции сервера..")
    End Function

    Public Function ServerEnableCancel() As String
        Return Localization.T("Отмена")
    End Function

    Public Function ServerEnableWorking() As String
        Return Localization.T("Настройка.. подтвердите запрос прав администратора.")
    End Function

    Public Function ServerEnableSuccess() As String
        Return Localization.T("Готово. Общий доступ включён.")
    End Function

    Public Function ServerEnableDeclined() As String
        Return Localization.T("Общий доступ не включён - не получены права администратора.")
    End Function

    Public Function ServerEnableFailed() As String
        Return Localization.T("Не удалось настроить сетевой доступ Windows. Попробуйте ещё раз; если не выйдет - отправьте журнал автору: Настройки менеджера - Справка - «Экспорт журналов для анализа».")
    End Function

    ''' <summary>Worker payload missing - nothing to enable (a fresh clone / a build
    ''' without the sidecar). Reinstall to get the Share feature.</summary>
    Public Function ServerEnableUnavailable() As String
        Return Localization.T("Компонент сервера не найден рядом с программой - переустановите приложение, чтобы включить общий доступ.")
    End Function

    ''' <summary>Tooltip / hint on the still-visible Share button while the feature
    ''' is disabled (clicking it opens the enable dialog rather than the wizard).</summary>
    Public Function ServerDisabledButtonHint() As String
        Return Localization.T("Общий доступ к папкам для телефона Android. Нажмите, чтобы включить (нужны права администратора один раз).")
    End Function

    ''' <summary>Step-by-step router port-forward instructions with the concrete
    ''' values filled in. The external address is already embedded in the QR /
    ''' .fmscfg (ShareConfigBuilder), so the closing line just tells the user to
    ''' rescan/re-save after the forward takes effect.</summary>
    Public Function PortForwardText(router As String, extPort As Integer, lanIp As String, port As Integer) As String
        Return Localization.TF(
            "Внешний адрес уже добавлен в QR-код и файл .fmscfg. Чтобы он заработал, пробросьте порт на роутере:" & vbCrLf &
            "1. Откройте роутер: {0} (кнопка «Открыть роутер»)." & vbCrLf &
            "2. Войдите (логин и пароль обычно на наклейке снизу роутера)." & vbCrLf &
            "3. Найдите раздел «Проброс портов» (Port Forwarding / Virtual Server)." & vbCrLf &
            "4. Добавьте правило: внешний порт {1} -> {2}:{3}, протокол TCP." & vbCrLf &
            "5. Сохраните правило - и заново отсканируйте QR-код (или сохраните .fmscfg) на телефоне.",
            router, extPort, lanIp, port)
    End Function

    ''' <summary><see cref="PortForwardText"/> as the page <c>internet</c> says it: step 1 names the page's own button.</summary>
    Public Function PagePortForwardText(router As String, extPort As Integer, lanIp As String, port As Integer) As String
        Return Localization.TF(
            "Внешний адрес уже добавлен в QR-код и файл .fmscfg. Чтобы он заработал, пробросьте порт на роутере:" & vbCrLf &
            "1. Откройте роутер: {0} (кнопка «Открыть настройки роутера»)." & vbCrLf &
            "2. Войдите (логин и пароль обычно на наклейке снизу роутера)." & vbCrLf &
            "3. Найдите раздел «Проброс портов» (Port Forwarding / Virtual Server)." & vbCrLf &
            "4. Добавьте правило: внешний порт {1} -> {2}:{3}, протокол TCP." & vbCrLf &
            "5. Сохраните правило - и заново отсканируйте QR-код (или сохраните .fmscfg) на телефоне.",
            router, extPort, lanIp, port)
    End Function

    ' --- the listen port (015_SPECIFICATION_SHARE_MANUAL_PORT.md §5) -------------

    ''' <summary>What the number under the field is for - it is the same one the router rule
    ''' and every QR carry - plus the one piece of advice worth giving about choosing it.</summary>
    Public Function PortHint() As String
        Return Localization.T("Этот же номер вы прописываете в правиле проброса на роутере, и он записан в выданных QR-кодах. Программа его не меняет - поменяете вы, поменяйте и в роутере. Лучше держать число меньше 49152: выше начинается диапазон, из которого Windows раздаёт порты исходящим соединениям, и его может занять любая программа.")
    End Function

    ''' <summary>The port could not be bound, so nothing is being served - stated plainly,
    ''' with the way out. Silence here would defeat the whole point: the alternative
    ''' (serving on some other number) looks like success and is not.</summary>
    Public Function PortBusyText(port As Integer) As String
        Return Localization.TF("Порт {0} занят другой программой - общий доступ не запущен. Освободите порт или выберите другой номер (кнопка «Подобрать свободный» рядом с полем) - и поменяйте его в правиле на роутере.", port)
    End Function

    ''' <summary>Shown only when the bind failed with nothing visibly listening on the
    ''' port - the famously confusing case where Hyper-V, WSL2 or Docker Desktop reserved a
    ''' whole block at boot and netstat shows it free.</summary>
    Public Function PortExcludedRangeHint() As String
        Return Localization.T("Порт не удаётся занять, хотя его никто не слушает. Возможно, он попал в диапазон, зарезервированный Hyper-V, WSL или Docker. Проверьте командой: netsh int ipv4 show excludedportrange tcp")
    End Function

    ''' <summary>We asked for one port and the server runs on another - which only happens
    ''' when the installed worker predates the setting and silently dropped the field.</summary>
    Public Function PortMismatchText(want As Integer, got As Integer) As String
        Return Localization.TF("Сервер работает на порту {0}, а не на выбранном {1}. Обновите приложение - установленный рабочий модуль ещё не умеет выбирать порт.", got, want)
    End Function

    ''' <summary>A port change invalidates everything already exported - said once, where
    ''' the change is made.</summary>
    Public Function PortReexportHint() As String
        Return Localization.T("Порт изменился - выданные раньше QR-коды и файлы настроек больше не подходят. Создайте их заново.")
    End Function

    ''' <summary>The port self-check said Blocked (ticket FMSWIN-0372); the line is clickable and runs the repair.</summary>
    Public Function PortBlockedLine(port As Integer, Optional viaExchange As Boolean = False) As String
        If viaExchange Then
            Return Localization.TF("Брандмауэр Windows закрывает порт {0} - устройства в этой сети не подключатся напрямую; устройства учётной записи подключаются через сервер обмена. Нажмите здесь, чтобы открыть порт.", port)
        End If
        Return Localization.TF("Брандмауэр Windows закрывает порт {0} - устройства в этой сети не подключатся напрямую. Нажмите здесь, чтобы открыть порт.", port)
    End Function

    ''' <summary>The blocked-port status line without the click-to-open hint (Internet access page).</summary>
    Public Function FirewallBlockedLine(port As Integer, Optional viaExchange As Boolean = False) As String
        If viaExchange Then
            Return Localization.TF("Брандмауэр Windows закрывает порт {0} - устройства в этой сети не подключатся напрямую; устройства учётной записи подключаются через сервер обмена.", port)
        End If
        Return Localization.TF("Брандмауэр Windows закрывает порт {0} - устройства в этой сети не подключатся напрямую.", port)
    End Function

    ''' <summary>The firewall policy could not be read: reachability is not proven either way.</summary>
    Public Function PortUnverifiedLine(port As Integer) As String
        Return Localization.TF("Раздача запущена на порту {0}, но проверить брандмауэр Windows не удалось - проверьте подключение с телефона.", port)
    End Function

    ''' <summary>Nothing on this PC accepts a connection on the port.</summary>
    Public Function PortNotAcceptingLine(port As Integer) As String
        Return Localization.TF("Раздача запущена, но порт {0} не принимает подключения на этом ПК.", port)
    End Function

End Module
