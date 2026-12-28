#If Not NETFRAMEWORK Then
Option Strict On

' FMSWIN-0387 P1: the fixed words of the External control window, of the Settings group that enters it and of the confirmation on
' the target - WINDOW.md section 6 of the REMOTE-CONTROL contract. The Russian cell is the key; the English and Ukrainian cells are the
' catalog's exactly (a product that ships more languages translates the English and changes none of the three authored cells); the other
' ten columns are translated from the English. A catalog value `{time}`, `{deviceName}`, `{program}`, `{class name}` and `{n}` is `{0}` or
' `{1}` here (ExternalControlWords.TextF names which, in the order of the catalog's row).
'
' Words that already exist in the tables with the catalog's English and Ukrainian cells are used from there, not registered twice:
' "Принимать команды с моих других устройств", "Разрешить", "Безопасные команды", "Закрыть", "Отмена". A word whose cells differ from the
' catalog's ("Спрашивать каждый раз", "Разрешать всегда" - another Ukrainian wording) or that one program already holds under plain
' cells ("В сети", the Share Manager's remote administration cards) is registered in the context "ExternalControl" and read with
' TC("ExternalControl", ..), so no other feature's wording moves and no key is registered twice in the Share Manager.
' Since 0.11 (FMSWIN-0625) the same reuse reads `send` ("Отправить" - Send, Надіслати) and `transport-server` ("Сервер обмена" -
' Exchange server, Сервер обміну) from the rows the product already holds, and two more words live in the context block:
' `power-cancel` "Отменить" (the viewer's plain row of that key is Undo) and `power-title`, whose Russian and Ukrainian cells
' equal prompt-title's while its English cell is "{0} asks to {1}".
' The English and Ukrainian cells never use the typographic double quote; the apostrophe of the catalog is the plain one.
Partial Public NotInheritable Class Localization
    Private Shared Sub AddExternalControlStrings()
        Add("Внешнее управление", "External control", "Зовнішнє керування", "Externe Steuerung",
            "Controllo esterno", "Control externo", "Contrôle externe", "Controle externo",
            "التحكم الخارجي", "बाहरी नियंत्रण", "বাহ্যিক নিয়ন্ত্রণ", "بیرونی کنٹرول", "外部控制")
        Add("На этом устройстве", "On this device", "На цьому пристрої", "Auf diesem Gerät",
            "Su questo dispositivo", "En este dispositivo", "Sur cet appareil", "Neste dispositivo",
            "على هذا الجهاز", "इस डिवाइस पर", "এই ডিভাইসে", "اس آلے پر", "在此设备上")
        Add("Доверять этому серверу?", "Trust this server?", "Довіряти цьому серверу?", "Diesem Server vertrauen?",
            "Fidarsi di questo server?", "¿Confiar en este servidor?", "Faire confiance à ce serveur ?", "Confiar neste servidor?",
            "هل تثق بهذا الخادم؟", "इस सर्वर पर भरोसा करें?", "এই সার্ভারকে বিশ্বাস করবেন?", "کیا اس سرور پر بھروسا کریں؟", "信任此服务器？")
        Add("Код проверки сервера не совпал.", "The server verification code did not match.", "Код перевірки сервера не збігся.", "Der Server-Prüfcode stimmte nicht überein.",
            "Il codice di verifica del server non corrisponde.", "El código de verificación del servidor no coincidió.", "Le code de vérification du serveur ne correspond pas.", "O código de verificação do servidor não correspondeu.",
            "لم يتطابق رمز التحقق من الخادم.", "सर्वर सत्यापन कोड मेल नहीं खाया।", "সার্ভার যাচাই কোড মেলেনি।", "سرور کا تصدیقی کوڈ نہیں ملا۔", "服务器校验码不匹配。")
        Add("Выключено, пока вы не включите. Только устройства, которые вы разрешили, и только то, что вы разрешили.", "Off until you turn it on. Only the devices you allow, and only what you allow.", "Вимкнено, доки ви не ввімкнете. Лише пристрої, які ви дозволили, і лише те, що ви дозволили.", "Aus, bis Sie es einschalten. Nur die Geräte, die Sie erlauben, und nur das, was Sie erlauben.",
            "Disattivato finché non lo attivi. Solo i dispositivi che consenti e solo ciò che consenti.", "Desactivado hasta que lo actives. Solo los dispositivos que permitas y solo lo que permitas.", "Désactivé tant que vous ne l’activez pas. Seulement les appareils que vous autorisez, et seulement ce que vous autorisez.", "Desativado até você ativar. Somente os dispositivos que você permitir e somente o que você permitir.",
            "معطّل حتى تشغّله. فقط الأجهزة التي تسمح بها، وفقط ما تسمح به.", "जब तक आप चालू नहीं करते, यह बंद रहता है। केवल वही डिवाइस जिन्हें आप अनुमति देते हैं, और केवल वही जिसकी आप अनुमति देते हैं।", "আপনি চালু না করা পর্যন্ত বন্ধ থাকে। শুধু যে ডিভাইসগুলোকে আপনি অনুমতি দেন, এবং শুধু যা আপনি অনুমতি দেন।", "جب تک آپ فعال نہ کریں، یہ غیر فعال رہتا ہے۔ صرف وہ آلات جنہیں آپ اجازت دیں، اور صرف وہی جس کی آپ اجازت دیں۔", "在您开启之前保持关闭。仅限您允许的设备，且仅限您允许的内容。")
        Add("Открыть внешнее управление", "Open External control", "Відкрити зовнішнє керування", "Externe Steuerung öffnen",
            "Apri il controllo esterno", "Abrir el control externo", "Ouvrir le contrôle externe", "Abrir o controle externo",
            "فتح التحكم الخارجي", "बाहरी नियंत्रण खोलें", "বাহ্যিক নিয়ন্ত্রণ খুলুন", "بیرونی کنٹرول کھولیں", "打开外部控制")
        Add("Это устройство", "This device", "Цей пристрій", "Dieses Gerät",
            "Questo dispositivo", "Este dispositivo", "Cet appareil", "Este dispositivo",
            "هذا الجهاز", "यह डिवाइस", "এই ডিভাইস", "یہ آلہ", "此设备")
        Add("Выключено. Команды с других устройств не принимаются.", "Off. Commands from other devices are not accepted.", "Вимкнено. Команди з інших пристроїв не приймаються.", "Aus. Befehle von anderen Geräten werden nicht angenommen.",
            "Disattivato. I comandi da altri dispositivi non vengono accettati.", "Desactivado. No se aceptan comandos de otros dispositivos.", "Désactivé. Les commandes d’autres appareils ne sont pas acceptées.", "Desativado. Comandos de outros dispositivos não são aceitos.",
            "معطّل. لا تُقبل الأوامر من الأجهزة الأخرى.", "बंद। अन्य डिवाइसों से कमांड स्वीकार नहीं की जाती हैं।", "বন্ধ। অন্য ডিভাইস থেকে কমান্ড গ্রহণ করা হয় না।", "غیر فعال۔ دوسرے آلات سے کمانڈز قبول نہیں کی جاتیں۔", "已关闭。不接受来自其他设备的命令。")
        Add("Ни один подключённый сервер обмена не передаёт команды.", "No connected exchange server carries commands.", "Жоден під'єднаний сервер обміну не передає команди.", "Kein verbundener Austauschserver überträgt Befehle.",
            "Nessun server di scambio collegato trasporta comandi.", "Ningún servidor de intercambio conectado transporta comandos.", "Aucun serveur d’échange connecté ne transporte de commandes.", "Nenhum servidor de troca conectado transporta comandos.",
            "لا يوجد خادم تبادل متصل ينقل الأوامر.", "कोई भी जुड़ा हुआ एक्सचेंज सर्वर कमांड नहीं ले जाता।", "সংযুক্ত কোনো এক্সচেঞ্জ সার্ভার কমান্ড বহন করে না।", "کوئی جڑا ہوا ایکسچینج سرور کمانڈز نہیں پہنچاتا۔", "没有已连接的交换服务器传递命令。")
        Add("Не подключён ни сервер обмена, ни Google Drive для команд.",
            "No exchange server or Google Drive is connected for commands.",
            "Не під'єднано ні сервер обміну, ні Google Drive для команд.",
            "Weder ein Austauschserver noch Google Drive ist für Befehle verbunden.",
            "Nessun server di scambio o Google Drive è collegato per i comandi.",
            "No hay ningún servidor de intercambio ni Google Drive conectado para comandos.",
            "Aucun serveur d’échange ni Google Drive n’est connecté pour les commandes.",
            "Nenhum servidor de troca ou Google Drive está conectado para comandos.",
            "لا يوجد خادم تبادل أو Google Drive متصل للأوامر.",
            "कमांड के लिए न तो कोई एक्सचेंज सर्वर और न ही Google Drive जुड़ा है।",
            "কমান্ডের জন্য কোনো এক্সচেঞ্জ সার্ভার বা Google Drive সংযুক্ত নেই।",
            "کمانڈز کے لیے کوئی ایکسچینج سرور یا Google Drive منسلک نہیں ہے۔",
            "没有已连接的交换服务器或 Google Drive 用于命令。")
        Add("Открыть настройки обмена", "Open exchange settings", "Відкрити налаштування обміну", "Austauscheinstellungen öffnen",
            "Apri le impostazioni di scambio", "Abrir los ajustes de intercambio", "Ouvrir les paramètres d’échange", "Abrir as configurações de troca",
            "فتح إعدادات التبادل", "एक्सचेंज सेटिंग खोलें", "এক্সচেঞ্জ সেটিংস খুলুন", "ایکسچینج کی ترتیبات کھولیں", "打开交换设置")
        Add("Войдите в этот аккаунт ещё раз, чтобы принимать команды.", "Sign in to this account again to accept commands.", "Увійдіть у цей акаунт ще раз, щоб приймати команди.", "Melden Sie sich erneut bei diesem Konto an, um Befehle anzunehmen.",
            "Accedi di nuovo a questo account per accettare comandi.", "Inicia sesión de nuevo en esta cuenta para aceptar comandos.", "Reconnectez-vous à ce compte pour accepter des commandes.", "Entre novamente nesta conta para aceitar comandos.",
            "سجّل الدخول إلى هذا الحساب مرة أخرى لقبول الأوامر.", "कमांड स्वीकार करने के लिए इस खाते में फिर से साइन इन करें।", "কমান্ড গ্রহণ করতে এই অ্যাকাউন্টে আবার সাইন ইন করুন।", "کمانڈز قبول کرنے کے لیے اس اکاؤنٹ میں دوبارہ سائن اِن کریں۔", "请重新登录此账户以接受命令。")
        Add("Войти снова", "Sign in again", "Увійти знову", "Erneut anmelden",
            "Accedi di nuovo", "Iniciar sesión de nuevo", "Se reconnecter", "Entrar novamente",
            "تسجيل الدخول من جديد", "फिर से साइन इन करें", "আবার সাইন ইন করুন", "دوبارہ سائن اِن کریں", "重新登录")
        Add("Включено. Сервер обмена сейчас недоступен.", "On. The exchange server cannot be reached right now.", "Увімкнено. Сервер обміну зараз недоступний.", "Ein. Der Austauschserver ist gerade nicht erreichbar.",
            "Attivo. Il server di scambio al momento non è raggiungibile.", "Activado. El servidor de intercambio no está disponible ahora.", "Activé. Le serveur d’échange est injoignable pour le moment.", "Ativado. O servidor de troca não pode ser alcançado agora.",
            "مفعّل. تعذّر الوصول إلى خادم التبادل الآن.", "चालू। एक्सचेंज सर्वर अभी उपलब्ध नहीं है।", "চালু। এক্সচেঞ্জ সার্ভারে এখন পৌঁছানো যাচ্ছে না।", "فعال۔ ایکسچینج سرور تک ابھی رسائی نہیں ہو سکتی۔", "已开启。目前无法连接到交换服务器。")
        Add("Включено. Подключённый сервер обмена или Google Drive сейчас недоступны.",
            "On. No connected exchange server or Google Drive can be reached right now.",
            "Увімкнено. Під'єднаний сервер обміну або Google Drive зараз недоступні.",
            "Ein. Weder ein verbundener Austauschserver noch Google Drive ist gerade erreichbar.",
            "Attivo. Nessun server di scambio o Google Drive collegato è raggiungibile al momento.",
            "Activado. No se puede acceder ahora a ningún servidor de intercambio conectado ni a Google Drive.",
            "Activé. Aucun serveur d’échange connecté ni Google Drive n’est joignable pour le moment.",
            "Ativado. Não é possível alcançar nenhum servidor de troca conectado nem o Google Drive agora.",
            "مفعّل. يتعذّر الوصول إلى أي خادم تبادل متصل أو Google Drive الآن.",
            "चालू। अभी किसी भी जुड़े एक्सचेंज सर्वर या Google Drive तक पहुँचा नहीं जा सकता।",
            "চালু। সংযুক্ত কোনো এক্সচেঞ্জ সার্ভার বা Google Drive-এ এখন পৌঁছানো যাচ্ছে না।",
            "فعال۔ ابھی کسی بھی منسلک ایکسچینج سرور یا Google Drive تک رسائی نہیں ہو سکتی۔",
            "已开启。目前无法连接到任何已连接的交换服务器或 Google Drive。")
        Add("Включено. Разрешённые устройства могут отправлять команды.", "On. The devices you allow can send commands now.", "Увімкнено. Дозволені пристрої можуть надсилати команди.", "Ein. Die Geräte, die Sie erlauben, können jetzt Befehle senden.",
            "Attivo. I dispositivi che consenti possono ora inviare comandi.", "Activado. Los dispositivos que permitas ya pueden enviar comandos.", "Activé. Les appareils que vous autorisez peuvent maintenant envoyer des commandes.", "Ativado. Os dispositivos que você permitir já podem enviar comandos.",
            "مفعّل. يمكن للأجهزة التي تسمح بها إرسال الأوامر الآن.", "चालू। आपके अनुमति दिए गए डिवाइस अब कमांड भेज सकते हैं।", "চালু। আপনি যেসব ডিভাইসকে অনুমতি দিয়েছেন সেগুলো এখন কমান্ড পাঠাতে পারে।", "فعال۔ آپ کے اجازت یافتہ آلات اب کمانڈز بھیج سکتے ہیں۔", "已开启。您允许的设备现在可以发送命令。")
        Add("Ждёт вашего ответа", "Waiting for your answer", "Чекає на вашу відповідь", "Wartet auf Ihre Antwort",
            "In attesa della tua risposta", "Esperando tu respuesta", "En attente de votre réponse", "Aguardando sua resposta",
            "بانتظار ردّك", "आपके जवाब की प्रतीक्षा में", "আপনার উত্তরের অপেক্ষায়", "آپ کے جواب کا انتظار", "等待您的回应")
        Add("Кто может управлять этим устройством", "Who can control this device", "Хто може керувати цим пристроєм", "Wer dieses Gerät steuern darf",
            "Chi può controllare questo dispositivo", "Quién puede controlar este dispositivo", "Qui peut contrôler cet appareil", "Quem pode controlar este dispositivo",
            "من يمكنه التحكم في هذا الجهاز", "कौन इस डिवाइस को नियंत्रित कर सकता है", "কে এই ডিভাইস নিয়ন্ত্রণ করতে পারে", "کون اس آلے کو کنٹرول کر سکتا ہے", "谁可以控制此设备")
        Add("Включите приём команд, чтобы выбрать устройства.", "Turn on listening to choose devices.", "Увімкніть приймання команд, щоб вибрати пристрої.", "Schalten Sie den Empfang von Befehlen ein, um Geräte auszuwählen.",
            "Attiva la ricezione dei comandi per scegliere i dispositivi.", "Activa la recepción de comandos para elegir dispositivos.", "Activez la réception des commandes pour choisir des appareils.", "Ative o recebimento de comandos para escolher dispositivos.",
            "فعّل استقبال الأوامر لاختيار الأجهزة.", "डिवाइस चुनने के लिए कमांड स्वीकार करना चालू करें।", "ডিভাইস বেছে নিতে কমান্ড গ্রহণ চালু করুন।", "آلات منتخب کرنے کے لیے کمانڈز وصول کرنا فعال کریں۔", "开启接收命令后才能选择设备。")
        Add("Пока ни одно другое устройство вашего аккаунта не может отправлять команды. Войдите на нём в тот же аккаунт.", "No other device of your account can send commands yet. Sign in on it with the same account.", "Поки жоден інший пристрій вашого акаунта не може надсилати команди. Увійдіть на ньому в той самий акаунт.", "Noch kein anderes Gerät Ihres Kontos kann Befehle senden. Melden Sie sich dort mit demselben Konto an.",
            "Nessun altro dispositivo del tuo account può ancora inviare comandi. Accedi su di esso con lo stesso account.", "Todavía ningún otro dispositivo de tu cuenta puede enviar comandos. Inicia sesión en él con la misma cuenta.", "Aucun autre appareil de votre compte ne peut encore envoyer de commandes. Connectez-vous-y avec le même compte.", "Nenhum outro dispositivo da sua conta pode enviar comandos ainda. Entre nele com a mesma conta.",
            "لا يستطيع أي جهاز آخر في حسابك إرسال الأوامر بعد. سجّل الدخول عليه بالحساب نفسه.", "आपके खाते का कोई अन्य डिवाइस अभी कमांड नहीं भेज सकता। उस पर इसी खाते से साइन इन करें।", "আপনার অ্যাকাউন্টের অন্য কোনো ডিভাইস এখনও কমান্ড পাঠাতে পারে না। সেটিতে একই অ্যাকাউন্টে সাইন ইন করুন।", "آپ کے اکاؤنٹ کا کوئی دوسرا آلہ ابھی کمانڈز نہیں بھیج سکتا۔ اس پر اسی اکاؤنٹ سے سائن اِن کریں۔", "您账户中的其他设备目前都还无法发送命令。请在该设备上登录同一账户。")
        Add("Пока ни одно другое устройство не может отправлять команды. Войдите на нём в тот же аккаунт обмена или аккаунт Google.",
            "No other device can send commands yet. Sign in on it with the same exchange account or Google account.",
            "Поки жоден інший пристрій не може надсилати команди. Увійдіть на ньому в той самий акаунт обміну або акаунт Google.",
            "Noch kein anderes Gerät kann Befehle senden. Melden Sie sich dort mit demselben Austauschkonto oder Google-Konto an.",
            "Nessun altro dispositivo può ancora inviare comandi. Accedi su di esso con lo stesso account di scambio o account Google.",
            "Todavía ningún otro dispositivo puede enviar comandos. Inicia sesión en él con la misma cuenta de intercambio o cuenta de Google.",
            "Aucun autre appareil ne peut encore envoyer de commandes. Connectez-vous-y avec le même compte d’échange ou compte Google.",
            "Nenhum outro dispositivo pode enviar comandos ainda. Entre nele com a mesma conta de troca ou conta Google.",
            "لا يستطيع أي جهاز آخر إرسال الأوامر بعد. سجّل الدخول عليه بحساب التبادل نفسه أو بحساب Google.",
            "अभी कोई अन्य डिवाइस कमांड नहीं भेज सकता। उस पर उसी एक्सचेंज खाते या Google खाते से साइन इन करें।",
            "এখনও অন্য কোনো ডিভাইস কমান্ড পাঠাতে পারে না। সেটিতে একই এক্সচেঞ্জ অ্যাকাউন্ট বা Google অ্যাকাউন্টে সাইন ইন করুন।",
            "ابھی کوئی دوسرا آلہ کمانڈز نہیں بھیج سکتا۔ اس پر اسی ایکسچینج اکاؤنٹ یا Google اکاؤنٹ سے سائن اِن کریں۔",
            "还没有其他设备可以发送命令。请在该设备上登录同一交换账户或 Google 账户。")
        Add("Не в сети с {0}", "Offline since {0}", "Не в мережі з {0}", "Offline seit {0}",
            "Offline dal {0}", "Sin conexión desde {0}", "Hors ligne depuis {0}", "Offline desde {0}",
            "غير متصل منذ {0}", "{0} से ऑफ़लाइन", "{0} থেকে অফলাইন", "{0} سے آف لائن", "自 {0} 起离线")
        Add("Последний раз в сети: {0}", "Last seen {0}", "Востаннє в мережі: {0}", "Zuletzt gesehen: {0}",
            "Ultimo accesso: {0}", "Visto por última vez: {0}", "Vu pour la dernière fois : {0}", "Visto por último: {0}",
            "آخر ظهور: {0}", "आखिरी बार देखा गया: {0}", "সর্বশেষ দেখা গেছে: {0}", "آخری بار دیکھا گیا: {0}", "上次在线：{0}")
        Add("Разрешить это устройство", "Allow this device", "Дозволити цей пристрій", "Dieses Gerät erlauben",
            "Consenti questo dispositivo", "Permitir este dispositivo", "Autoriser cet appareil", "Permitir este dispositivo",
            "السماح بهذا الجهاز", "इस डिवाइस को अनुमति दें", "এই ডিভাইসকে অনুমতি দিন", "اس آلے کو اجازت دیں", "允许此设备")
        ' The 0.19 T3 command access table rows (FMSWIN-0775, WINDOW.md 0.19 section 6).
        ' `sum-none` ("нет доступа"), `col-command` ("Команда"), and `col-always` ("Всегда") live in the ExternalControl context block below.
        Add("Настроить для", "Set up for", "Налаштувати для", "Einrichten für",
            "Configura per", "Configurar para", "Configurer pour", "Configurar para",
            "إعداد لـ", "इसके लिए सेटअप", "এর জন্য সেটআপ", "اس کے لیے سیٹ اپ", "为其设置")
        Add("Все устройства ({0})", "All devices ({0})", "Усі пристрої ({0})", "Alle Geräte ({0})",
            "Tutti i dispositivi ({0})", "Todos los dispositivos ({0})", "Tous les appareils ({0})", "Todos os dispositivos ({0})",
            "جميع الأجهزة ({0})", "सभी डिवाइस ({0})", "সব ডিভাইস ({0})", "تمام آلات ({0})", "所有设备 ({0})")
        Add("Новые устройства (по умолчанию)", "New devices (default)", "Нові пристрої (типово)", "Neue Geräte (Standard)",
            "Nuovi dispositivi (predefinito)", "Nuevos dispositivos (predeterminado)", "Nouveaux appareils (par défaut)", "Novos dispositivos (padrão)",
            "الأجهزة الجديدة (افتراضي)", "नए डिवाइस (डिफ़ॉल्ट)", "নতুন ডিভাইস (ডিফল্ট)", "نئے آلات (طے شدہ)", "新设备（默认）")
        Add("только безопасные", "safe only", "лише безпечні", "nur sichere",
            "solo sicuri", "solo seguros", "sûres uniquement", "apenas seguros",
            "الآمنة فقط", "केवल सुरक्षित", "শুধু নিরাপদ", "صرف محفوظ", "仅限安全")
        Add("разрешено всё", "everything allowed", "дозволено все", "alles erlaubt",
            "tutto consentito", "todo permitido", "tout autorisé", "tudo permitido",
            "الكل مسموح", "सब कुछ अनुमत", "সব কিছু অনুমোদিত", "سب کچھ مجاز", "全部允许")
        Add("настроено вручную", "set by hand", "налаштовано вручну", "von Hand eingestellt",
            "impostato a mano", "configurado a mano", "réglé à la main", "definido manualmente",
            "مضبوط يدويًا", "मैन्युअल रूप से सेट", "হাতে সেট করা", "دستی طور پر سیٹ", "手动设置")
        Add("Нельзя", "Never", "Не можна", "Nie",
            "Mai", "Nunca", "Jamais", "Nunca",
            "أبدًا", "कभी नहीं", "কখনোই না", "کبھی نہیں", "从不")
        Add("Спросить", "Ask", "Спитати", "Fragen",
            "Chiedi", "Preguntar", "Demander", "Perguntar",
            "اسأل", "पूछें", "জিজ্ঞাসা করুন", "پوچھیں", "询问")
        Add("по-разному", "differs", "по-різному", "unterschiedlich",
            "diverso", "difiere", "diffère", "difere",
            "مختلف", "अलग-अलग", "ভিন্ন", "مختلف", "各不相同")
        Add("Видеть, что программа включена и что она умеет", "See that this program is on and what it can do", "Бачити, що програма ввімкнена і що вона вміє", "Sehen, dass dieses Programm läuft und was es kann",
            "Vedere che questo programma è attivo e cosa sa fare", "Ver que este programa está encendido y qué puede hacer", "Voir que ce programme est actif et ce qu’il sait faire", "Ver que este programa está ligado e o que ele pode fazer",
            "معرفة أن هذا البرنامج يعمل وما يمكنه فعله", "देखना कि यह प्रोग्राम चालू है और यह क्या कर सकता है", "এই প্রোগ্রামটি চালু আছে এবং এটি কী করতে পারে তা দেখা", "دیکھنا کہ یہ پروگرام آن ہے اور یہ کیا کر سکتا ہے", "查看此程序已开启及其可执行的操作")
        Add("Запретить всё", "Deny everything", "Заборонити все", "Alles verbieten",
            "Nega tutto", "Denegar todo", "Tout refuser", "Negar tudo",
            "رفض الكل", "सब कुछ अस्वीकार करें", "সব কিছু প্রত্যাখ্যান করুন", "سب کچھ مسترد کریں", "全部拒绝")
        Add("Только безопасные", "Safe only", "Лише безпечні", "Nur sichere",
            "Solo sicuri", "Solo seguros", "Sûres uniquement", "Apenas seguros",
            "الآمنة فقط", "केवल सुरक्षित", "শুধু নিরাপদ", "صرف محفوظ", "仅限安全")
        Add("Спрашивать обо всём", "Ask about everything", "Питати про все", "Bei allem fragen",
            "Chiedi per tutto", "Preguntar por todo", "Demander pour tout", "Perguntar sobre tudo",
            "اسأل عن كل شيء", "हर चीज़ के लिए पूछें", "সব কিছুর জন্য জিজ্ঞাসা করুন", "ہر چیز کے بارے میں پوچھیں", "全部询问")
        Add("Разрешить всё", "Allow everything", "Дозволити все", "Alles erlauben",
            "Consenti tutto", "Permitir todo", "Tout autoriser", "Permitir tudo",
            "السماح بالكل", "सब कुछ अनुमति दें", "সব কিছুর অনুমতি দিন", "سب کچھ کی اجازت دیں", "全部允许")
        Add("Так же для всех устройств", "Same for all devices", "Так само для всіх пристроїв", "Gleich für alle Geräte",
            "Uguale per tutti i dispositivi", "Igual para todos los dispositivos", "Identique pour tous les appareils", "Igual para todos os dispositivos",
            "نفس الشيء لجميع الأجهزة", "सभी डिवाइसों के लिए समान", "সব ডিভাইসের জন্য একই", "تمام آلات کے لیے یکساں", "所有设备均相同")
        Add("Разрешить всё всем устройствам", "Allow everything to all devices", "Дозволити все всім пристроям", "Allen Geräten alles erlauben",
            "Consenti tutto a tutti i dispositivi", "Permitir todo a todos los dispositivos", "Tout autoriser à tous les appareils", "Permitir tudo a todos os dispositivos",
            "السماح بكل شيء لجميع الأجهزة", "सभी डिवाइसों को सब कुछ अनुमति दें", "সব ডিভাইসকে সব কিছুর অনুমতি দিন", "تمام آلات کو سب کچھ کی اجازت دیں", "允许所有设备执行全部操作")
        Add("Изменено: {0}", "Changed: {0}", "Змінено: {0}", "Geändert: {0}",
            "Modificati: {0}", "Cambiados: {0}", "Modifiés : {0}", "Alterados: {0}",
            "تم التغيير: {0}", "बदला गया: {0}", "পরিবর্তিত: {0}", "تبدیل شدہ: {0}", "已更改：{0}")
        Add("Вернуть как было", "Put it back", "Повернути як було", "Zurücksetzen",
            "Ripristina", "Deshacer", "Rétablir", "Desfazer",
            "إرجاع كما كان", "वापस पहले जैसा करें", "আগের অবস্থায় ফেরান", "پہلے جیسا کریں", "恢复原样")
        Add("Команды, которые читают ваши данные", "Commands that read your data", "Команди, що читають ваші дані", "Befehle, die Ihre Daten lesen",
            "Comandi che leggono i tuoi dati", "Comandos que leen tus datos", "Commandes qui lisent vos données", "Comandos que leem seus dados",
            "أوامر تقرأ بياناتك", "कमांड जो आपका डेटा पढ़ते हैं", "যেসব কমান্ড আপনার ডেটা পড়ে", "وہ کمانڈز جو آپ کا ڈیٹا پڑھتی ہیں", "读取您数据的命令")
        Add("Команды, которые изменяют ваши данные", "Commands that change your data", "Команди, що змінюють ваші дані", "Befehle, die Ihre Daten ändern",
            "Comandi che modificano i tuoi dati", "Comandos que cambian tus datos", "Commandes qui modifient vos données", "Comandos que alteram seus dados",
            "أوامر تغيّر بياناتك", "कमांड जो आपका डेटा बदलते हैं", "যেসব কমান্ড আপনার ডেটা বদলায়", "وہ کمانڈز جو آپ کا ڈیٹا بدلتی ہیں", "更改您数据的命令")
        Add("Команды, которые отправляют ваши данные с этого устройства", "Commands that send your data off this device", "Команди, що надсилають ваші дані з цього пристрою", "Befehle, die Ihre Daten von diesem Gerät senden",
            "Comandi che inviano i tuoi dati fuori da questo dispositivo", "Comandos que envían tus datos fuera de este dispositivo", "Commandes qui envoient vos données hors de cet appareil", "Comandos que enviam seus dados para fora deste dispositivo",
            "أوامر ترسل بياناتك خارج هذا الجهاز", "कमांड जो आपका डेटा इस डिवाइस से बाहर भेजते हैं", "যেসব কমান্ড আপনার ডেটা এই ডিভাইসের বাইরে পাঠায়", "وہ کمانڈز جو آپ کا ڈیٹا اس آلے سے باہر بھیجتی ہیں", "将您的数据发送到此设备之外的命令")
        ' The 0.11 rows (FMSWIN-0625, WINDOW.md 0.11 section 6): the fifth class after leaves-machine, the transports of C1,
        ' the power countdown of rule 22 and the controller sections C1 to C3. `send`, `transport-server`, and `transport-via-gd`
        ' ("через GD", in Localization.DeviceVocabulary.vb) are read from the rows the product already holds; `power-cancel` and
        ' `power-title` live in the context block below.
        Add("Команды, которые управляют питанием и экраном этого устройства", "Commands that control this device's power and screen", "Команди, що керують живленням і екраном цього пристрою", "Befehle, die Energie und Bildschirm dieses Geräts steuern",
            "Comandi che controllano alimentazione e schermo di questo dispositivo", "Comandos que controlan la energía y la pantalla de este dispositivo", "Commandes qui contrôlent l’alimentation et l’écran de cet appareil", "Comandos que controlam a energia e a tela deste dispositivo",
            "أوامر تتحكم في طاقة هذا الجهاز وشاشته", "इस डिवाइस की पावर और स्क्रीन को नियंत्रित करने वाली कमांड", "এই ডিভাইসের পাওয়ার ও স্ক্রিন নিয়ন্ত্রণ করা কমান্ড", "اس آلے کی بجلی اور اسکرین کو کنٹرول کرنے والی کمانڈز", "控制此设备电源和屏幕的命令")
        Add("Команды, которые выполняют ваш текст терминала на этом устройстве", "Commands that run your terminal text on this device", "Команди, що виконують ваш текст терміналу на цьому пристрої", "Befehle, die Ihren Terminaltext auf diesem Gerät ausführen",
            "Comandi che eseguono il testo del tuo terminale su questo dispositivo", "Comandos que ejecutan el texto de tu terminal en este dispositivo", "Commandes qui exécutent le texte de votre terminal sur cet appareil", "Comandos que executam o texto do seu terminal neste dispositivo",
            "أوامر تنفّذ نص الطرفية الخاص بك على هذا الجهاز", "जो कमांड आपका टर्मिनल टेक्स्ट इस डिवाइस पर चलाती हैं", "যেসব কমান্ড আপনার টার্মিনাল টেক্সট এই ডিভাইসে চালায়", "وہ کمانڈز جو آپ کا ٹرمینل متن اس آلے پر چلاتی ہیں", "在此设备上运行您的终端文本的命令")
        ' "через GD" is registered in Localization.DeviceVocabulary.vb.
        ' The catalog's `no-access` has its own Russian cell; the English and Ukrainian cells equal the row "Доступ закрыт" of the retired
        ' per-device dialog (deleted with it), and its ten translations were carried over unchanged.
        Add("Нет доступа", "No access", "Немає доступу", "Kein Zugriff",
            "Nessun accesso", "Sin acceso", "Aucun accès", "Sem acesso",
            "لا وصول", "पहुँच नहीं", "কোনো অ্যাক্সেস নেই", "رسائی نہیں", "无权限")
        Add("Разрешать такие команды всегда?", "Always allow this kind?", "Дозволяти такі команди завжди?", "Diese Art immer erlauben?",
            "Consentire sempre questo tipo?", "¿Permitir siempre este tipo?", "Toujours autoriser ce type ?", "Sempre permitir este tipo?",
            "السماح دائمًا بهذا النوع؟", "इस तरह की कमांड हमेशा अनुमति दें?", "এই ধরনের কমান্ড সবসময় অনুমতি দেবেন?", "اس قسم کو ہمیشہ اجازت دیں؟", "始终允许这类命令？")
        Add("{0} будет выполнять такие команды на этом устройстве, не спрашивая вас.", "{0} will run commands of this kind on this device without asking you.", "{0} виконуватиме такі команди на цьому пристрої, не питаючи вас.", "{0} führt Befehle dieser Art auf diesem Gerät aus, ohne Sie zu fragen.",
            "{0} eseguirà comandi di questo tipo su questo dispositivo senza chiederti conferma.", "{0} ejecutará comandos de este tipo en este dispositivo sin preguntarte.", "{0} exécutera les commandes de ce type sur cet appareil sans vous demander.", "{0} executará comandos desse tipo neste dispositivo sem perguntar a você.",
            "سينفّذ {0} أوامر من هذا النوع على هذا الجهاز دون أن يسألك.", "{0} इस तरह की कमांड इस डिवाइस पर आपसे पूछे बिना चलाएगा।", "{0} আপনাকে জিজ্ঞাসা না করেই এই ডিভাইসে এই ধরনের কমান্ড চালাবে।", "{0} اس آلے پر اس قسم کی کمانڈز آپ سے پوچھے بغیر چلائے گا۔", "{0} 将在此设备上运行此类命令，而不会询问您。")
        Add("{0}: такие команды будут выполняться на этом устройстве без вопроса к вам: {1}.", "{0}: these commands will run on this device without asking you: {1}.", "{0}: такі команди виконуватимуться на цьому пристрої без запитання до вас: {1}.", "{0}: Diese Befehle werden auf diesem Gerät ausgeführt, ohne Sie zu fragen: {1}.",
            "{0}: questi comandi verranno eseguiti su questo dispositivo senza chiederti conferma: {1}.", "{0}: estos comandos se ejecutarán en este dispositivo sin preguntarte: {1}.", "{0} : ces commandes s’exécuteront sur cet appareil sans vous demander : {1}.", "{0}: estes comandos serão executados neste dispositivo sem perguntar a você: {1}.",
            "{0}: ستُنفَّذ هذه الأوامر على هذا الجهاز دون أن تسألك: {1}.", "{0}: ये कमांड आपसे पूछे बिना इस डिवाइस पर चलेंगे: {1}।", "{0}: এই কমান্ডগুলো আপনাকে জিজ্ঞাসা না করেই এই ডিভাইসে চলবে: {1}।", "{0}: یہ کمانڈز آپ سے پوچھے بغیر اس آلے پر چلیں گی: {1}۔", "{0}：这些命令将在不询问您的情况下在此设备上运行：{1}。")
        Add("Все устройства из списка и новые устройства этого аккаунта будут выполнять на этом устройстве без вопроса к вам: {0}.", "All listed devices and new devices joining this account will run these commands on this device without asking you: {0}.", "Усі пристрої зі списку та нові пристрої цього акаунта виконуватимуть на цьому пристрої без запитання до вас: {0}.", "Alle aufgeführten Geräte und neue Geräte dieses Kontos führen diese Befehle auf diesem Gerät aus, ohne Sie zu fragen: {0}.",
            "Tutti i dispositivi nell'elenco e i nuovi dispositivi aggiunti a questo account eseguiranno questi comandi su questo dispositivo senza chiederti conferma: {0}.", "Todos los dispositivos de la lista y los nuevos dispositivos que se unan a esta cuenta ejecutarán estos comandos en este dispositivo sin preguntarte: {0}.", "Tous les appareils répertoriés et les nouveaux appareils rejoignant ce compte exécuteront ces commandes sur cet appareil sans vous demander : {0}.", "Todos os dispositivos listados e os novos dispositivos que entrarem nesta conta executarão estes comandos neste dispositivo sem perguntar a você: {0}.",
            "ستنفّذ جميع الأجهزة المدرجة والأجهزة الجديدة المنضمة إلى هذا الحساب هذه الأوامر على هذا الجهاز دون أن تسألك: {0}.", "सूची में मौजूद सभी डिवाइस और इस खाते से जुड़ने वाले नए डिवाइस ये कमांड इस डिवाइस पर आपसे पूछे बिना चलाएंगे: {0}।", "তালিকাভুক্ত সব ডিভাইস এবং এই অ্যাকাউন্টে যুক্ত হওয়া নতুন ডিভাইসগুলো আপনাকে জিজ্ঞাসা না করেই এই ডিভাইসে এই কমান্ডগুলো চালাবে: {0}।", "فہرست میں موجود تمام آلات اور اس اکاؤنٹ میں شامل ہونے والے نئے آلات یہ کمانڈز اس آلے پر آپ سے پوچھے بغیر چلائیں گے: {0}۔", "列表中所有设备及加入此账户的新设备都将在此设备上运行这些命令，而不会询问您：{0}。")
        Add("Новое устройство {0} получило доступ по умолчанию: {1}.", "New device {0} received default access: {1}.", "Новий пристрій {0} отримав доступ за замовчуванням: {1}.", "Das neue Gerät {0} hat Standardzugriff erhalten: {1}.",
            "Il nuovo dispositivo {0} ha ricevuto l'accesso predefinito: {1}.", "El nuevo dispositivo {0} recibió acceso predeterminado: {1}.", "Le nouvel appareil {0} a reçu l'accès par défaut : {1}.", "O novo dispositivo {0} recebeu acesso padrão: {1}.",
            "حصل الجهاز الجديد {0} على الوصول الافتراضي: {1}.", "नए डिवाइस {0} को डिफ़ॉल्ट पहुँच प्राप्त हुई: {1}।", "নতুন ডিভাইস {0} ডিফল্ট অ্যাক্সেস পেয়েছে: {1}।", "نئے آلے {0} کو طے شدہ رسائی مل گئی: {1}۔", "新设备 {0} 已获得默认访问权限：{1}。")
        Add("Изменение не сохранено. Попробуйте ещё раз.", "This change was not saved. Try again.", "Зміну не збережено. Спробуйте ще раз.", "Diese Änderung wurde nicht gespeichert. Versuchen Sie es erneut.",
            "La modifica non è stata salvata. Riprova.", "No se guardó este cambio. Inténtalo de nuevo.", "Cette modification n’a pas été enregistrée. Réessayez.", "Esta alteração não foi salva. Tente novamente.",
            "لم يُحفظ هذا التغيير. حاول مرة أخرى.", "यह बदलाव सहेजा नहीं गया। फिर से कोशिश करें।", "এই পরিবর্তন সংরক্ষণ করা হয়নি। আবার চেষ্টা করুন।", "یہ تبدیلی محفوظ نہیں ہوئی۔ دوبارہ کوشش کریں۔", "此更改未保存。请重试。")
        Add("Команды, которые принимает эта программа", "Commands this program accepts", "Команди, які приймає ця програма", "Befehle, die dieses Programm annimmt",
            "Comandi che questo programma accetta", "Comandos que acepta este programa", "Commandes que ce programme accepte", "Comandos que este programa aceita",
            "الأوامر التي يقبلها هذا البرنامج", "वे कमांड जो यह प्रोग्राम स्वीकार करता है", "যে কমান্ডগুলো এই প্রোগ্রাম গ্রহণ করে", "وہ کمانڈز جو یہ پروگرام قبول کرتا ہے", "此程序接受的命令")
        Add("Каждый раз спрашивает на этом устройстве", "Asks on this device every time", "Щоразу питає на цьому пристрої", "Fragt jedes Mal auf diesem Gerät nach",
            "Chiede ogni volta su questo dispositivo", "Pregunta siempre en este dispositivo", "Demande à chaque fois sur cet appareil", "Pergunta sempre neste dispositivo",
            "يسأل في كل مرة على هذا الجهاز", "हर बार इसी डिवाइस पर पूछता है", "প্রতিবার এই ডিভাইসে জিজ্ঞাসা করে", "ہر بار اسی آلے پر پوچھتا ہے", "每次都在此设备上询问")
        Add("Последние запросы", "Recent requests", "Останні запити", "Letzte Anfragen",
            "Richieste recenti", "Solicitudes recientes", "Demandes récentes", "Solicitações recentes",
            "الطلبات الأخيرة", "हाल के अनुरोध", "সাম্প্রতিক অনুরোধ", "حالیہ درخواستیں", "最近的请求")
        Add("Запросов пока не было.", "No requests yet.", "Запитів поки не було.", "Bisher keine Anfragen.",
            "Ancora nessuna richiesta.", "Aún no hay solicitudes.", "Aucune demande pour le moment.", "Ainda não há solicitações.",
            "لا توجد طلبات حتى الآن.", "अभी तक कोई अनुरोध नहीं आया।", "এখনও কোনো অনুরোধ আসেনি।", "ابھی تک کوئی درخواست نہیں آئی۔", "暂无请求。")
        Add("Открыть весь журнал", "Open the full log", "Відкрити весь журнал", "Vollständiges Protokoll öffnen",
            "Apri il registro completo", "Abrir el registro completo", "Ouvrir le journal complet", "Abrir o registro completo",
            "فتح السجل الكامل", "पूरा लॉग खोलें", "সম্পূর্ণ লগ খুলুন", "مکمل لاگ کھولیں", "打开完整日志")
        Add("{0} просит {1}", "{0} asks {1}", "{0} просить {1}", "{0} fragt {1}",
            "{0} chiede a {1}", "{0} pide a {1}", "{0} demande à {1}", "{0} pede a {1}",
            "{0} يطلب من {1}", "{0} {1} से अनुरोध करता है", "{0} {1}-কে অনুরোধ করছে", "{0} {1} سے درخواست کرتا ہے", "{0} 请求 {1}")
        Add("Вид: {0}", "Kind: {0}", "Вид: {0}", "Art: {0}",
            "Tipo: {0}", "Tipo: {0}", "Type : {0}", "Tipo: {0}",
            "النوع: {0}", "प्रकार: {0}", "ধরন: {0}", "قسم: {0}", "类型：{0}")
        Add("Ответьте в течение {0} с. Без ответа команда не выполняется.", "Answer within {0} s. Without an answer the command is not run.", "Дайте відповідь протягом {0} с. Без відповіді команда не виконується.", "Antworten Sie innerhalb von {0} s. Ohne Antwort wird der Befehl nicht ausgeführt.",
            "Rispondi entro {0} s. Senza risposta il comando non viene eseguito.", "Responde en {0} s. Sin respuesta, el comando no se ejecuta.", "Répondez dans les {0} s. Sans réponse, la commande n’est pas exécutée.", "Responda em até {0} s. Sem resposta, o comando não é executado.",
            "أجب خلال {0} ث. وإن لم تجب فلن يُنفَّذ الأمر.", "{0} सेकंड के भीतर उत्तर दें। उत्तर न मिलने पर कमांड नहीं चलाई जाती।", "{0} সেকেন্ডের মধ্যে উত্তর দিন। উত্তর না দিলে কমান্ড চালানো হয় না।", "{0} سیکنڈ کے اندر جواب دیں۔ جواب نہ ملنے پر کمانڈ نہیں چلائی جاتی۔", "请在 {0} 秒内回复。未回复则不会运行该命令。")
        Add("Отклонить", "Decline", "Відхилити", "Ablehnen",
            "Rifiuta", "Rechazar", "Refuser", "Recusar",
            "رفض", "अस्वीकार करें", "প্রত্যাখ্যান করুন", "مسترد کریں", "拒绝")

        Add("Выполнится через {0} с. Отмените, чтобы остановить.", "Runs in {0} s. Cancel to stop it.", "Виконається через {0} с. Скасуйте, щоб зупинити.", "Wird in {0} s ausgeführt. Zum Stoppen abbrechen.",
            "Verrà eseguito tra {0} s. Annulla per fermarlo.", "Se ejecutará en {0} s. Cancela para detenerlo.", "S’exécutera dans {0} s. Annulez pour l’arrêter.", "Será executado em {0} s. Cancele para parar.",
            "سيُنفَّذ خلال {0} ث. ألغِ لإيقافه.", "{0} सेकंड में चलेगा। रोकने के लिए रद्द करें।", "{0} সেকেন্ডে চলবে। বন্ধ করতে বাতিল করুন।", "{0} سیکنڈ میں چلے گا۔ روکنے کے لیے منسوخ کریں۔", "将在 {0} 秒后运行。取消可停止。")
        Add("Устройства, которыми можно управлять", "Devices you can control", "Пристрої, якими можна керувати", "Geräte, die Sie steuern können",
            "Dispositivi che puoi controllare", "Dispositivos que puedes controlar", "Appareils que vous pouvez contrôler", "Dispositivos que você pode controlar",
            "الأجهزة التي يمكنك التحكم فيها", "डिवाइस जिन्हें आप नियंत्रित कर सकते हैं", "যেসব ডিভাইস আপনি নিয়ন্ত্রণ করতে পারেন", "وہ آلات جنہیں آپ کنٹرول کر سکتے ہیں", "您可以控制的设备")
        Add("Пока ни одно устройство вашего аккаунта не принимает команды. На том устройстве откройте внешнее управление и включите приём команд.", "No device of your account accepts commands yet. On that device open External control and turn on listening.", "Поки жоден пристрій вашого акаунта не приймає команди. На тому пристрої відкрийте зовнішнє керування й увімкніть приймання команд.", "Noch kein Gerät Ihres Kontos akzeptiert Befehle. Öffnen Sie auf dem Gerät die externe Steuerung und aktivieren Sie den Empfang.",
            "Nessun dispositivo del tuo account accetta ancora comandi. Apri il controllo esterno su quel dispositivo e attiva la ricezione.", "Todavía ningún dispositivo de tu cuenta acepta comandos. Abre el control externo en ese dispositivo y activa la recepción.", "Aucun appareil de votre compte n’accepte encore de commandes. Ouvrez le contrôle externe sur cet appareil et activez la réception.", "Nenhum dispositivo da sua conta aceita comandos ainda. Abra o controle externo nele e ative o recebimento.",
            "لا يقبل أي جهاز في حسابك الأوامر بعد. افتح التحكم الخارجي على ذلك الجهاز وفعّل استقبال الأوامر.", "आपके खाते का कोई डिवाइस अभी कमांड स्वीकार नहीं करता। उस डिवाइस पर बाहरी नियंत्रण खोलें और कमांड स्वीकार करना चालू करें।", "আপনার অ্যাকাউন্টের কোনো ডিভাইস এখনও কমান্ড গ্রহণ করে না। সেই ডিভাইসে বাহ্যিক নিয়ন্ত্রণ খুলুন এবং কমান্ড গ্রহণ চালু করুন।", "آپ کے اکاؤنٹ کا کوئی آلہ ابھی کمانڈز قبول نہیں کرتا۔ اس آلے پر بیرونی کنٹرول کھولیں اور کمانڈز وصول کرنا فعال کریں۔", "您的账户中还没有设备接受命令。请在该设备上打开外部控制并开启接收命令。")
        ' 0.27 rows (FMSWIN-1201, WINDOW.md 0.27 section 6): C1 with no exchange account in use.
        Add("Сначала войдите на сервер обмена: настройки, страница «Сервер обмена».", "Sign in to an exchange server first, on the Exchange server page of the settings.", "Спочатку увійдіть на сервер обміну: налаштування, сторінка «Сервер обміну».", "Melden Sie sich zuerst bei einem Austauschserver an, auf der Seite «Austauschserver» der Einstellungen.",
            "Prima accedi a un server di scambio, nella pagina «Server di scambio» delle impostazioni.", "Primero inicia sesión en un servidor de intercambio, en la página «Servidor de intercambio» de los ajustes.", "Connectez-vous d’abord à un serveur d’échange, sur la page «Serveur d’échange» des paramètres.", "Primeiro entre em um servidor de troca, na página «Servidor de troca» das configurações.",
            "سجّل الدخول أولاً إلى خادم تبادل، من صفحة «خادم التبادل» في الإعدادات.", "पहले किसी एक्सचेंज सर्वर में साइन इन करें, सेटिंग्स के «एक्सचेंज सर्वर» पेज पर।", "প্রথমে একটি এক্সচেঞ্জ সার্ভারে সাইন ইন করুন, সেটিংসের «এক্সচেঞ্জ সার্ভার» পৃষ্ঠায়।", "پہلے کسی ایکسچینج سرور میں سائن ان کریں، ترتیبات کے «ایکسچینج سرور» صفحے پر۔", "请先在设置的「交换服务器」页面登录交换服务器。")
        Add("Сначала войдите на сервер обмена или в Google Drive: настройки обмена.", "Sign in to an exchange server or Google Drive first, in the exchange settings.", "Спочатку увійдіть на сервер обміну або в Google Drive: налаштування обміну.", "Melden Sie sich zuerst bei einem Austauschserver oder bei Google Drive an, in den Austauscheinstellungen.",
            "Prima accedi a un server di scambio o a Google Drive, nelle impostazioni di scambio.", "Primero inicia sesión en un servidor de intercambio o en Google Drive, en los ajustes de intercambio.", "Connectez-vous d’abord à un serveur d’échange ou à Google Drive, dans les paramètres d’échange.", "Primeiro entre em um servidor de troca ou no Google Drive, nas configurações de troca.",
            "سجّل الدخول أولاً إلى خادم تبادل أو إلى Google Drive، من إعدادات التبادل.", "पहले किसी एक्सचेंज सर्वर या Google Drive में साइन इन करें, एक्सचेंज सेटिंग्स में।", "প্রথমে একটি এক্সচেঞ্জ সার্ভারে বা Google Drive-এ সাইন ইন করুন, এক্সচেঞ্জ সেটিংসে।", "پہلے کسی ایکسچینج سرور یا Google Drive میں سائن ان کریں، ایکسچینج کی ترتیبات میں۔", "请先在交换设置中登录交换服务器或 Google Drive。")
        Add("Команды","Commands", "Команди", "Befehle",
            "Comandi", "Comandos", "Commandes", "Comandos",
            "الأوامر", "कमांड", "কমান্ড", "کمانڈز", "命令")
        Add("Ждём ответа..", "Waiting for the answer..", "Чекаємо на відповідь..", "Warten auf die Antwort..",
            "In attesa della risposta..", "Esperando la respuesta..", "En attente de la réponse..", "Aguardando a resposta..",
            "بانتظار الردّ..", "उत्तर की प्रतीक्षा..", "উত্তরের অপেক্ষায়..", "جواب کا انتظار..", "等待回应..")
        Add("Ждём ответа через GD, до {0} мин..", "Waiting for the answer via GD, up to {0} min..", "Чекаємо на відповідь через GD, до {0} хв..", "Warten auf die Antwort über GD, bis zu {0} Min..",
            "In attesa della risposta via GD, fino a {0} min..", "Esperando la respuesta a través de GD, hasta {0} min..", "En attente de la réponse via GD, jusqu’à {0} min..", "Aguardando a resposta via GD, até {0} min..",
            "بانتظار الردّ عبر GD، حتى {0} د..", "GD के माध्यम से उत्तर की प्रतीक्षा, {0} मिनट तक..", "GD-এর মাধ্যমে উত্তরের অপেক্ষা, {0} মিনিট পর্যন্ত..", "GD کے ذریعے جواب کا انتظار، {0} منٹ تک..", "等待通过 GD 的回应，最长 {0} 分钟..")
        Add("Отправить эту команду?", "Send this command?", "Надіслати цю команду?", "Diesen Befehl senden?",
            "Inviare questo comando?", "¿Enviar este comando?", "Envoyer cette commande ?", "Enviar este comando?",
            "إرسال هذا الأمر؟", "यह कमांड भेजें?", "এই কমান্ড পাঠাবেন?", "یہ کمانڈ بھیجیں؟", "发送此命令？")
        ' 0.17 rows (FMSWIN-0759, WINDOW.md 0.17 section 6): controller-side confirmation title with deviceName,
        ' class lines without "this device", and the after-sign-in restart caution.
        Add("{0}: {1}?", "{0}: {1}?", "{0}: {1}?", "{0}: {1}?",
            "{0}: {1}?", "{0}: {1}?", "{0} : {1} ?", "{0}: {1}?",
            "{0}: {1}؟", "{0}: {1}?", "{0}: {1}?", "{0}: {1}؟", "{0}：{1}？")
        Add("Команды, которые отправляют ваши данные с устройства", "Commands that send your data off the device",
            "Команди, що надсилають ваші дані з пристрою", "Befehle, die Ihre Daten vom Gerät senden",
            "Comandi che inviano i tuoi dati fuori dal dispositivo", "Comandos que envían tus datos fuera del dispositivo",
            "Commandes qui envoient vos données hors de l’appareil", "Comandos que enviam seus dados para fora do dispositivo",
            "أوامر ترسل بياناتك خارج الجهاز", "कमांड जो आपका डेटा डिवाइस से बाहर भेजते हैं",
            "যেসব কমান্ড আপনার ডেটা ডিভাইসের বাইরে পাঠায়", "وہ کمانڈز جو آپ کا ڈیٹا آلے سے باہر بھیجتی ہیں", "将数据发送到设备之外的命令")
        Add("Команды, которые управляют питанием и экраном устройства", "Commands that control the device's power and screen",
            "Команди, що керують живленням і екраном пристрою", "Befehle, die Energie und Bildschirm des Geräts steuern",
            "Comandi che controllano alimentazione e schermo del dispositivo", "Comandos que controlan la energía y la pantalla del dispositivo",
            "Commandes qui contrôlent l’alimentation et l’écran de l’appareil", "Comandos que controlam a energia e a tela do dispositivo",
            "أوامر تتحكم في طاقة الجهاز وشاشته", "डिवाइस की पावर और स्क्रीन को नियंत्रित करने वाली कमांड",
            "ডিভাইসের পাওয়ার ও স্ক্রিন নিয়ন্ত্রণ করা কমান্ড", "آلے کی بجلی اور اسکرین کو کنٹرول کرنے والی کمانڈز", "控制设备电源和屏幕的命令")
        Add("Команды, которые выполняют ваш текст терминала на устройстве", "Commands that run your terminal text on the device",
            "Команди, що виконують ваш текст терміналу на пристрої", "Befehle, die Ihren Terminaltext auf dem Gerät ausführen",
            "Comandi che eseguono il testo del tuo terminale sul dispositivo", "Comandos que ejecutan el texto de tu terminal en el dispositivo",
            "Commandes qui exécutent le texte de votre terminal sur l’appareil", "Comandos que executam o texto do seu terminal no dispositivo",
            "أوامر تنفّذ نص الطرفية على الجهاز", "जो कमांड आपका टर्मिनल टेक्स्ट डिवाइस पर चलाती हैं",
            "যেসব কমান্ড আপনার টার্মিনাল টেক্সট ডিভাইসে চালায়", "وہ کمانڈز جو آپ کا ٹرمنل متن آلے پر چلاتی ہیں", "在设备上运行您的终端文本的命令")
        Add("После перезагрузки устройство будет недоступно, пока на нём кто-нибудь не войдёт в систему.",
            "After the restart it is out of reach until somebody signs in on it.",
            "Після перезавантаження пристрій буде недоступний, доки на ньому хтось не ввійде в систему.",
            "Nach dem Neustart ist es nicht erreichbar, bis sich jemand darauf anmeldet.",
            "Dopo il riavvio non sarà raggiungibile finché qualcuno non effettua l’accesso su di esso.",
            "Después del reinicio no estará disponible hasta que alguien inicie sesión en él.",
            "Après le redémarrage, il sera inaccessible jusqu’à ce que quelqu’un s’y connecte.",
            "Após a reinicialização ele ficará inacessível até que alguém entre nele.",
            "بعد إعادة التشغيل لن يكون متاحًا حتى يسجّل شخص الدخول عليه.",
            "रीस्टार्ट के बाद यह तब तक पहुँच से बाहर रहेगा जब तक कोई उस पर साइन इन न करे।",
            "রিস্টার্টের পর কেউ ডিভাইসটিতে সাইন ইন না করা পর্যন্ত এটি নাগালের বাইরে থাকবে।",
            "دوبارہ شروع ہونے کے بعد یہ اس وقت تک قابلِ رسائی نہیں ہو گا جب تک کوئی اس پر سائن اِن نہ کرے۔",
            "重启后该设备将无法访问，直到有人在上面登录。")
        ' Controller C2 answer lines for `device restart` `accepted` with `data.returns` (FMSWIN-0759).
        Add("Принято. Устройство вернётся в сеть само после перезагрузки.",
            "Accepted. The device will return by itself after the restart.",
            "Прийнято. Пристрій повернеться в мережу сам після перезавантаження.",
            "Angenommen. Das Gerät kehrt nach dem Neustart selbstständig zurück.",
            "Accettato. Il dispositivo tornerà online da solo dopo il riavvio.",
            "Aceptado. El dispositivo volverá por sí solo tras el reinicio.",
            "Accepté. L’appareil reviendra en ligne tout seul après le redémarrage.",
            "Aceito. O dispositivo voltará sozinho após a reinicialização.",
            "تم القبول. سيعود الجهاز تلقائيًا بعد إعادة التشغيل.",
            "स्वीकार किया गया। रीस्टार्ट के बाद डिवाइस अपने आप वापस आ जाएगा।",
            "গৃহীত হয়েছে। রিস্টার্টের পর ডিভাইসটি নিজে থেকেই ফিরে আসবে।",
            "قبول کیا گیا۔ دوبارہ شروع ہونے کے بعد آلہ خود بخود واپس آ جائے گا۔",
            "已接受。设备将在重启后自动重新上线。")
        Add("Принято. После перезагрузки устройство будет недоступно, пока на нём кто-нибудь не войдёт в систему.",
            "Accepted. After the restart the device is out of reach until somebody signs in on it.",
            "Прийнято. Після перезавантаження пристрій буде недоступний, доки на ньому хтось не ввійде в систему.",
            "Angenommen. Nach dem Neustart ist das Gerät nicht erreichbar, bis sich jemand darauf anmeldet.",
            "Accettato. Dopo il riavvio il dispositivo non sarà raggiungibile finché qualcuno non effettua l’accesso su di esso.",
            "Aceptado. Después del reinicio el dispositivo no estará disponible hasta que alguien inicie sesión en él.",
            "Accepté. Après le redémarrage, l’appareil sera inaccessible jusqu’à ce que quelqu’un s’y connecte.",
            "Aceito. Após a reinicialização o dispositivo ficará inacessível até que alguém entre nele.",
            "تم القبول. بعد إعادة التشغيل لن يكون الجهاز متاحًا حتى يسجّل شخص الدخول عليه.",
            "स्वीकार किया गया। रीस्टार्ट के बाद डिवाइस तब तक पहुँच से बाहर रहेगा जब तक कोई उस पर साइन इन न करे।",
            "গৃহীত হয়েছে। রিস্টার্টের পর কেউ ডিভাইসটিতে সাইন ইন না করা পর্যন্ত এটি নাগালের বাইরে থাকবে।",
            "قبول کیا گیا۔ دوبارہ شروع ہونے کے بعد آلہ اس وقت تک قابلِ رسائی نہیں ہو گا جب تک کوئی اس پر سائن اِن نہ کرے۔",
            "已接受。重启后设备将无法访问，直到有人在上面登录。")
        Add("Отправленные команды", "Sent commands", "Надіслані команди", "Gesendete Befehle",
            "Comandi inviati", "Comandos enviados", "Commandes envoyées", "Comandos enviados",
            "الأوامر المُرسلة", "भेजी गई कमांड", "পাঠানো কমান্ড", "بھیجی گئی کمانڈز", "已发送的命令")
        Add("Команды ещё не отправлялись.", "No commands sent yet.", "Команди ще не надсилалися.", "Es wurden noch keine Befehle gesendet.",
            "Nessun comando inviato ancora.", "Todavía no se han enviado comandos.", "Aucune commande envoyée pour le moment.", "Nenhum comando enviado ainda.",
            "لم تُرسل أي أوامر بعد.", "अभी तक कोई कमांड नहीं भेजी गई।", "এখনও কোনো কমান্ড পাঠানো হয়নি।", "ابھی تک کوئی کمانڈ نہیں بھیجی گئی۔", "尚未发送命令。")
        ' FMSWIN-0625 P6 (WINDOW.md C2): the product's own caption of the line a controller shows under a verb - the answer of the
        ' last ask, or the waiting line while it runs.
        Add("Ответ", "Answer", "Відповідь", "Antwort",
            "Risposta", "Respuesta", "Réponse", "Resposta",
            "الجواب", "उत्तर", "উত্তর", "جواب", "回答")
        ' The item GE refusal rows (FMSWIN-0625 P5, DEVICE-EXCHANGE 1.18 item GE via REMOTE-CONTROL 0.11 rule 13): what a controller
        ' shows instead of an answer - the three clear reasons of the server, the target's sealed not-permitted, declined and expired,
        ' and the controller's own timeout, each with its next step. The Russian, English and Ukrainian cells are the contract's
        ' verbatim; the other ten translate the English. A clear `not-permitted` (a guest account) is item CZ's guest row and is not
        ' here; a token of APP-COMMANDS rule 12 and a verb's own answer have no row yet (item GE) and stay with the generic refusal.
        Add("Другое устройство сейчас недоступно. Программу можно попросить, только пока она запущена и в сети.",
            "The other device is not available right now. A program can be asked only while it is running and online.",
            "Інший пристрій зараз недоступний. Програму можна попросити, лише поки вона запущена й у мережі.",
            "Das andere Gerät ist gerade nicht verfügbar. Ein Programm kann nur gebeten werden, solange es läuft und online ist.",
            "L’altro dispositivo non è disponibile in questo momento. Un programma può essere chiesto solo mentre è in esecuzione e online.",
            "El otro dispositivo no está disponible ahora mismo. A un programa solo se le puede pedir algo mientras está en ejecución y en línea.",
            "L’autre appareil n’est pas disponible pour le moment. On ne peut demander quelque chose à un programme que lorsqu’il est en cours d’exécution et en ligne.",
            "O outro dispositivo não está disponível agora. Um programa só pode ser solicitado enquanto estiver em execução e online.",
            "الجهاز الآخر غير متاح الآن. يمكن طلب أمر من البرنامج فقط أثناء تشغيله واتصاله بالإنترنت.",
            "दूसरा डिवाइस फ़िलहाल उपलब्ध नहीं है। प्रोग्राम से अनुरोध तभी किया जा सकता है, जब वह चल रहा हो और ऑनलाइन हो।",
            "অন্য ডিভাইসটি এখন উপলব্ধ নয়। প্রোগ্রাম চালু এবং অনলাইন থাকা অবস্থায় তবেই তাকে অনুরোধ করা যায়।",
            "دوسرا آلہ ابھی دستیاب نہیں۔ پروگرام سے صرف اُسی وقت درخواست کی جا سکتی ہے جب وہ چل رہا ہو اور آن لائن ہو۔",
            "另一台设备当前不可用。只有程序正在运行并联网时才能向它发送请求。")
        Add("Эта программа не принимает команды с других устройств.", "This program does not take commands from other devices.",
            "Ця програма не приймає команди з інших пристроїв.", "Dieses Programm nimmt keine Befehle von anderen Geräten an.",
            "Questo programma non accetta comandi da altri dispositivi.", "Este programa no acepta comandos de otros dispositivos.",
            "Ce programme n’accepte pas de commandes d’autres appareils.", "Este programa não aceita comandos de outros dispositivos.",
            "هذا البرنامج لا يقبل أوامر من الأجهزة الأخرى.", "यह प्रोग्राम अन्य डिवाइसों से कमांड स्वीकार नहीं करता।",
            "এই প্রোগ্রাম অন্য ডিভাইস থেকে কমান্ড গ্রহণ করে না।", "یہ پروگرام دوسرے آلات سے کمانڈز قبول نہیں کرتا۔", "此程序不接受来自其他设备的命令。")
        Add("Эта программа не принимает эту команду с этого устройства. Включите приём команд и разрешите это устройство в настройках той программы.",
            "This program does not accept this command from this device. Turn on listening and allow this device in that program's settings.",
            "Ця програма не приймає цю команду з цього пристрою. Увімкніть приймання команд і дозвольте цей пристрій у налаштуваннях тієї програми.",
            "Dieses Programm akzeptiert diesen Befehl von diesem Gerät nicht. Aktivieren Sie den Empfang von Befehlen und erlauben Sie dieses Gerät in den Einstellungen dieses Programms.",
            "Questo programma non accetta questo comando da questo dispositivo. Attiva la ricezione dei comandi e consenti questo dispositivo nelle impostazioni di quel programma.",
            "Este programa no acepta este comando de este dispositivo. Activa la recepción de comandos y permite este dispositivo en los ajustes de ese programa.",
            "Ce programme n’accepte pas cette commande de cet appareil. Activez la réception des commandes et autorisez cet appareil dans les paramètres de ce programme.",
            "Este programa não aceita este comando deste dispositivo. Ative o recebimento de comandos e permita este dispositivo nas configurações desse programa.",
            "هذا البرنامج لا يقبل هذا الأمر من هذا الجهاز. فعِّل استقبال الأوامر واسمح بهذا الجهاز في إعدادات ذلك البرنامج.",
            "यह प्रोग्राम इस डिवाइस से यह कमांड स्वीकार नहीं करता। उस प्रोग्राम की सेटिंग में कमांड स्वीकार करना चालू करें और इस डिवाइस को अनुमति दें।",
            "এই প্রোগ্রাম এই ডিভাইস থেকে এই কমান্ড গ্রহণ করে না। সেই প্রোগ্রামের সেটিংসে কমান্ড গ্রহণ চালু করে এই ডিভাইসকে অনুমতি দিন।",
            "یہ پروگرام اس آلے سے یہ کمانڈ قبول نہیں کرتا۔ اس پروگرام کی ترتیبات میں کمانڈز وصول کرنا فعال کریں اور اس آلے کو اجازت دیں۔",
            "此程序不接受来自此设备的这条命令。请在该程序的设置中开启接收命令并允许此设备。")
        Add("Другое устройство не приняло эту команду.", "The other device did not accept this command.",
            "Інший пристрій не прийняв цю команду.", "Das andere Gerät hat diesen Befehl nicht angenommen.",
            "L’altro dispositivo non ha accettato questo comando.", "El otro dispositivo no aceptó este comando.",
            "L’autre appareil n’a pas accepté cette commande.", "O outro dispositivo não aceitou este comando.",
            "لم يقبل الجهاز الآخر هذا الأمر.", "दूसरे डिवाइस ने यह कमांड स्वीकार नहीं की।",
            "অন্য ডিভাইস এই কমান্ড গ্রহণ করেনি।", "دوسرے آلے نے یہ کمانڈ قبول نہیں کی۔", "另一台设备未接受此命令。")
        Add("Команда пришла слишком поздно и не выполнена. Проверьте часы на обоих устройствах и отправьте её снова.",
            "The command arrived too late and was not run. Check the clock on both devices and send it again.",
            "Команда надійшла надто пізно й не виконана. Перевірте годинник на обох пристроях і надішліть її знову.",
            "Der Befehl kam zu spät an und wurde nicht ausgeführt. Prüfen Sie die Uhr auf beiden Geräten und senden Sie ihn erneut.",
            "Il comando è arrivato troppo tardi e non è stato eseguito. Controlla l’orologio su entrambi i dispositivi e invialo di nuovo.",
            "El comando llegó demasiado tarde y no se ejecutó. Comprueba el reloj en ambos dispositivos y envíalo de nuevo.",
            "La commande est arrivée trop tard et n’a pas été exécutée. Vérifiez l’heure sur les deux appareils et envoyez-la à nouveau.",
            "O comando chegou tarde demais e não foi executado. Verifique o relógio nos dois dispositivos e envie-o novamente.",
            "وصل الأمر متأخرًا جدًا ولم يُنفَّذ. تحقق من الساعة على الجهازين وأرسله مرة أخرى.",
            "कमांड बहुत देर से पहुँची और नहीं चलाई गई। दोनों डिवाइस पर घड़ी जाँचें और इसे फिर से भेजें।",
            "কমান্ডটি অনেক দেরিতে এসেছে এবং চালানো হয়নি। দুটি ডিভাইসেই ঘড়ি পরীক্ষা করে আবার পাঠান।",
            "کمانڈ بہت دیر سے پہنچی اور نہیں چلائی گئی۔ دونوں آلات پر گھڑی جانچیں اور اسے دوبارہ بھیجیں۔",
            "命令到达得太晚，未运行。请检查两台设备上的时钟，然后重新发送。")
        Add("Другое устройство не ответило вовремя. Если оно ждёт подтверждения, подтвердите на том устройстве.",
            "The other device did not answer in time. If it is waiting for a confirmation, confirm it on that device.",
            "Інший пристрій не відповів вчасно. Якщо він чекає підтвердження, підтвердіть на тому пристрої.",
            "Das andere Gerät hat nicht rechtzeitig geantwortet. Wenn es auf eine Bestätigung wartet, bestätigen Sie es auf dem Gerät.",
            "L’altro dispositivo non ha risposto in tempo. Se sta attendendo una conferma, conferma su quel dispositivo.",
            "El otro dispositivo no respondió a tiempo. Si está esperando una confirmación, confírmalo en ese dispositivo.",
            "L’autre appareil n’a pas répondu à temps. S’il attend une confirmation, confirmez-la sur cet appareil.",
            "O outro dispositivo não respondeu a tempo. Se ele estiver aguardando uma confirmação, confirme nesse dispositivo.",
            "لم يُجب الجهاز الآخر في الوقت المحدد. إذا كان ينتظر تأكيدًا، فأكِّد على ذلك الجهاز.",
            "दूसरे डिवाइस ने समय पर उत्तर नहीं दिया। अगर वह पुष्टि का इंतज़ार कर रहा है, तो उस डिवाइस पर पुष्टि करें।",
            "অন্য ডিভাইস সময়মতো উত্তর দেয়নি। যদি সে নিশ্চিতকরণের অপেক্ষায় থাকে, তবে সেই ডিভাইসে নিশ্চিত করুন।",
            "دوسرے آلے نے وقت پر جواب نہیں دیا۔ اگر وہ تصدیق کا انتظار کر رہا ہے تو اُس آلے پر تصدیق کریں۔",
            "另一台设备未及时回复。如果它正在等待确认，请在该设备上确认。")
        ' The words in the context "ExternalControl": the catalog's Ukrainian cell differs from the older plain row (ask, always), or the
        ' Share Manager already holds the same Russian key under plain cells (online).
        AddC("ExternalControl", "В сети", "Online", "У мережі", "Online",
             "Online", "En línea", "En ligne", "Online",
             "متصل", "ऑनलाइन", "অনলাইন", "آن لائن", "在线")
        AddC("ExternalControl", "Спрашивать каждый раз", "Ask each time", "Питати щоразу", "Jedes Mal fragen",
             "Chiedi ogni volta", "Preguntar siempre", "Demander à chaque fois", "Perguntar sempre",
             "السؤال في كل مرة", "हर बार पूछें", "প্রতিবার জিজ্ঞাসা করুন", "ہر بار پوچھیں", "每次询问")
        AddC("ExternalControl", "Разрешать всегда", "Always allow", "Дозволяти завжди", "Immer erlauben",
             "Consenti sempre", "Permitir siempre", "Toujours autoriser", "Permitir sempre",
             "السماح دائمًا", "हमेशा अनुमति दें", "সর্বদা অনুমতি দিন", "ہمیشہ اجازت دیں", "始终允许")

        ' The 0.11 context rows (FMSWIN-0625): `power-cancel` (the viewer's plain "Отменить" is Undo) and `power-title` (its Russian and
        ' Ukrainian cells equal prompt-title's plain row; only the English cell, "{0} asks to {1}", differs).
        AddC("ExternalControl", "Отменить", "Cancel", "Скасувати", "Abbrechen",
             "Annulla", "Cancelar", "Annuler", "Cancelar",
             "إلغاء", "रद्द करें", "বাতিল করুন", "منسوخ کریں", "取消")
        AddC("ExternalControl", "{0} просит {1}", "{0} asks to {1}", "{0} просить {1}", "{0} möchte {1}",
             "{0} chiede di {1}", "{0} pide {1}", "{0} demande de {1}", "{0} pede para {1}",
             "{0} يطلب {1}", "{0} {1} करने का अनुरोध करता है", "{0} {1} করতে বলছে", "{0} {1} کرنے کی درخواست کرتا ہے", "{0} 请求{1}")
        ' The 0.19 context rows (FMSWIN-0775): `sum-none`, `col-command`, `col-always` collide with existing plain keys.
        AddC("ExternalControl", "нет доступа", "no access", "немає доступу", "kein Zugriff",
             "nessun accesso", "sin acceso", "aucun accès", "sem acesso",
             "لا وصول", "पहुँच नहीं", "কোনো অ্যাক্সেস নেই", "رسائی نہیں", "无权限")
        AddC("ExternalControl", "Команда", "Command", "Команда", "Befehl",
             "Comando", "Comando", "Commande", "Comando",
             "الأمر", "कमांड", "কমান্ড", "کمانڈ", "命令")
        AddC("ExternalControl", "Всегда", "Always", "Завжди", "Immer",
             "Sempre", "Siempre", "Toujours", "Sempre",
             "دائمًا", "हमेशा", "সবসময়", "ہمیشہ", "始终")
        ' The outcome words of a log line (WINDOW.md section 6, "The outcome words"): lower case, the log's own tokens as their meaning.
        ' `timeout` is the controller's word (C3) and is read only through ExternalControlWords.OutcomeWord, never by a target.
        Add("выполнено", "done", "виконано", "erledigt",
            "eseguito", "hecho", "terminé", "concluído",
            "تم", "पूरा हुआ", "সম্পন্ন", "مکمل", "已完成")
        Add("принято", "accepted", "прийнято", "angenommen",
            "accettato", "aceptado", "accepté", "aceito",
            "تم القبول", "स्वीकार किया गया", "গৃহীত", "قبول کیا گیا", "已接受")
        Add("занято", "busy", "зайнято", "beschäftigt",
            "occupato", "ocupado", "occupé", "ocupado",
            "مشغول", "व्यस्त", "ব্যস্ত", "مصروف", "忙碌")
        Add("не удалось", "failed", "не вдалося", "fehlgeschlagen",
            "non riuscito", "falló", "échec", "falhou",
            "فشل", "विफल", "ব্যর্থ", "ناکام", "失败")
        Add("не разрешено", "not allowed", "не дозволено", "nicht erlaubt",
            "non consentito", "no permitido", "non autorisé", "não permitido",
            "غير مسموح", "अनुमति नहीं", "অনুমতি নেই", "اجازت نہیں", "不允许")
        Add("отклонено", "declined", "відхилено", "abgelehnt",
            "rifiutato", "rechazado", "refusé", "recusado",
            "مرفوض", "अस्वीकृत", "প্রত্যাখ্যাত", "مسترد کیا گیا", "已拒绝")
        Add("слишком поздно", "too late", "надто пізно", "zu spät",
            "troppo tardi", "demasiado tarde", "trop tard", "tarde demais",
            "متأخر جدًا", "बहुत देर हो चुकी", "অনেক দেরি হয়ে গেছে", "بہت دیر ہو گئی", "太迟了")
        Add("нет такой команды", "no such command", "немає такої команди", "kein solcher Befehl",
            "nessun comando di questo tipo", "no existe ese comando", "commande inconnue", "comando inexistente",
            "لا يوجد أمر كهذا", "ऐसी कोई कमांड नहीं", "এমন কোনো কমান্ড নেই", "ایسی کوئی کمانڈ نہیں", "没有这个命令")
        Add("неверные аргументы", "wrong arguments", "хибні аргументи", "falsche Argumente",
            "argomenti errati", "argumentos incorrectos", "arguments incorrects", "argumentos incorretos",
            "وسائط خاطئة", "गलत आर्ग्युमेंट", "ভুল আর্গুমেন্ট", "غلط آرگیومنٹس", "参数错误")
        Add("не удалось открыть", "could not be opened", "не вдалося відкрити", "konnte nicht geöffnet werden",
            "non è stato possibile aprirlo", "no se pudo abrir", "n’a pas pu être ouvert", "não foi possível abrir",
            "تعذّر فتحه", "खोला नहीं जा सका", "খোলা যায়নি", "کھولا نہیں جا سکا", "无法打开")
        ' The 0.11 outcome word (FMSWIN-0625, rule 22): the answer of a power action a person at the device stopped.
        Add("отменено на устройстве", "cancelled on the device", "скасовано на пристрої", "auf dem Gerät abgebrochen",
            "annullato sul dispositivo", "cancelado en el dispositivo", "annulé sur l’appareil", "cancelado no dispositivo",
            "أُلغي على الجهاز", "डिवाइस पर रद्द किया गया", "ডিভাইসে বাতিল করা হয়েছে", "آلے پر منسوخ کیا گیا", "已在设备上取消")
        ' The controller's own outcome word (FMSWIN-0625 P5, WINDOW.md section 6 "The outcome words"): `timeout` is C3 only - the
        ' wait budget of rule 13 (server) or rule 24 (Drive) passed with no answer; a target's log has no such line.
        Add("нет ответа вовремя", "no answer in time", "немає відповіді вчасно", "keine Antwort rechtzeitig",
            "nessuna risposta in tempo", "sin respuesta a tiempo", "pas de réponse à temps", "sem resposta a tempo",
            "لا جواب في الوقت", "समय पर उत्तर नहीं", "সময়মতো উত্তর নেই", "وقت پر جواب نہیں", "未及时回复")
        ' The 0.20 control panel rows (FMSWIN-0776, WINDOW.md 0.20 section 6 + REMOTE-CONTROL 0.20 rule 7):
        ' stored under context "ExternalControlPanel" so short words never collide across Viewer and Share Manager tables.
        ' 12 new UI keys (EN/RU/UK verbatim from WINDOW.md section 6).
        AddC("ExternalControlPanel", "Управлять другими", "Control others", "Керувати іншими", "Andere steuern",
             "Controlla altri", "Controlar otros", "Contrôler d'autres", "Controlar outros",
             "التحكم في الآخرين", "दूसरों को नियंत्रित करें", "অন্যদের নিয়ন্ত্রণ করুন", "دوسروں کو کنٹرول کریں", "控制其他设备")
        AddC("ExternalControlPanel", "Кто управляет этим", "Who controls this one", "Хто керує цим", "Wer dieses steuert",
             "Chi controlla questo", "Quién controla este", "Qui contrôle celui-ci", "Quem controla este",
             "من يتحكم في هذا", "इसे कौन नियंत्रित करता है", "এটি কে নিয়ন্ত্রণ করে", "اسے کون کنٹرول کرتا ہے", "谁控制此设备")
        AddC("ExternalControlPanel", "Звук", "Sound", "Звук", "Ton",
             "Audio", "Sonido", "Son", "Som",
             "الصوت", "ध्वनि", "শব্দ", "آواز", "声音")
        AddC("ExternalControlPanel", "Экран", "Screen", "Екран", "Bildschirm",
             "Schermo", "Pantalla", "Écran", "Tela",
             "الشاشة", "स्क्रीन", "স্ক্রিন", "اسکرین", "屏幕")
        AddC("ExternalControlPanel", "Питание", "Power", "Живлення", "Energie",
             "Alimentazione", "Energía", "Alimentation", "Energia",
             "الطاقة", "पावर", "পাওয়ার", "پاور", "电源")
        AddC("ExternalControlPanel", "Найти и сообщить", "Find and notify", "Знайти й сповістити", "Suchen und melden",
             "Trova e notifica", "Buscar y notificar", "Trouver et notifier", "Encontrar e notificar",
             "البحث والإشعار", "खोजें और सूचित करें", "খুঁজুন ও জানান", "تلاش کریں اور مطلع کریں", "查找并通知")
        AddC("ExternalControlPanel", "Трансляции", "Broadcasts", "Трансляції", "Übertragungen",
             "Trasmissioni", "Transmisiones", "Diffusions", "Transmissões",
             "البث", "प्रसारण", "সম্প্রচার", "نشریات", "广播")
        AddC("ExternalControlPanel", "Общие папки", "Shared folders", "Спільні теки", "Freigegebene Ordner",
             "Cartelle condivise", "Carpetas compartidas", "Dossiers partagés", "Pastas compartilhadas",
             "المجلدات المشتركة", "साझा फ़ोल्डर", "শেয়ার করা ফোল্ডার", "شیئر کردہ فولڈرز", "共享文件夹")
        AddC("ExternalControlPanel", "Расписание", "Schedule", "Розклад", "Zeitplan",
             "Pianificazione", "Programación", "Planification", "Agendamento",
             "الجدول", "अनुसूची", "সময়সূচি", "شیڈول", "计划")
        AddC("ExternalControlPanel", "Терминал", "Terminal", "Термінал", "Terminal",
             "Terminale", "Terminal", "Terminal", "Terminal",
             "الطرفية", "टर्मिनल", "টার্মিনাল", "ٹرمینل", "终端")
        AddC("ExternalControlPanel", "Ещё", "More", "Ще", "Mehr",
             "Altro", "Más", "Plus", "Mais",
             "المزيد", "अधिक", "আরও", "مزید", "更多")
        AddC("ExternalControlPanel", "Не разрешено на том устройстве: {0}", "Not allowed on that device: {0}", "Не дозволено на тому пристрої: {0}", "Auf diesem Gerät nicht erlaubt: {0}",
             "Non consentito su quel dispositivo: {0}", "No permitido en ese dispositivo: {0}", "Non autorisé sur cet appareil : {0}", "Não permitido nesse dispositivo: {0}",
             "غير مسموح على ذلك الجهاز: {0}", "उस डिवाइस पर अनुमति नहीं: {0}", "সেই ডিভাইসে অনুমোদিত নয়: {0}", "اُس آلے پر اجازت نہیں: {0}", "该设备上不允许：{0}")
        ' 28 standardized verb captions + media/volume/mute button captions (EN/RU/UK verbatim from WINDOW.md section 6).
        AddC("ExternalControlPanel", "Назад, Пауза, Дальше, Стоп", "Previous, Pause, Next, Stop", "Назад, Пауза, Далі, Стоп", "Zurück, Pause, Weiter, Stopp",
             "Precedente, Pausa, Successivo, Stop", "Anterior, Pausa, Siguiente, Detener", "Précédent, Pause, Suivant, Arrêter", "Anterior, Pausar, Próximo, Parar",
             "السابق، إيقاف مؤقت، التالي، إيقاف", "पिछला, रोकें, अगला, बंद करें", "পূর্ববর্তী, বিরতি, পরবর্তী, থামুন", "پچھلا، توقف، اگلا، روکیں", "上一项、暂停、下一项、停止")
        AddC("ExternalControlPanel", "Назад", "Previous", "Назад", "Zurück",
             "Precedente", "Anterior", "Précédent", "Anterior",
             "السابق", "पिछला", "পূর্ববর্তী", "پچھلا", "上一项")
        AddC("ExternalControlPanel", "Пауза", "Pause", "Пауза", "Pause",
             "Pausa", "Pausa", "Pause", "Pausar",
             "إيقاف مؤقت", "रोकें", "বিরতি", "توقف", "暂停")
        AddC("ExternalControlPanel", "Дальше", "Next", "Далі", "Weiter",
             "Successivo", "Siguiente", "Suivant", "Próximo",
             "التالي", "अगला", "পরবর্তী", "اگلا", "下一项")
        AddC("ExternalControlPanel", "Стоп", "Stop", "Стоп", "Stopp",
             "Stop", "Detener", "Arrêter", "Parar",
             "إيقاف", "बंद करें", "থামুন", "روکیں", "停止")
        AddC("ExternalControlPanel", "Громкость, Без звука", "Volume, Mute", "Гучність, Без звуку", "Lautstärke, Stumm",
             "Volume, Muto", "Volumen, Silenciar", "Volume, Muet", "Volume, Mudo",
             "الصوت، كتم الصوت", "आवाज़, म्यूट", "ভলিউম, মিউট", "آواز، خاموش", "音量、静音")
        AddC("ExternalControlPanel", "Громкость", "Volume", "Гучність", "Lautstärke",
             "Volume", "Volumen", "Volume", "Volume",
             "مستوى الصوت", "आवाज़", "ভলিউম", "آواز", "音量")
        AddC("ExternalControlPanel", "Без звука", "Mute", "Без звуку", "Stumm",
             "Muto", "Silenciar", "Muet", "Mudo",
             "كتم الصوت", "म्यूट", "মিউট", "خاموش", "静音")
        AddC("ExternalControlPanel", "Яркость", "Brightness", "Яскравість", "Helligkeit",
             "Luminosità", "Brillo", "Luminosité", "Brilho",
             "السطوع", "चमक", "উজ্জ্বলতা", "چمک", "亮度")
        AddC("ExternalControlPanel", "Выключить экран", "Turn the screen off", "Вимкнути екран", "Bildschirm ausschalten",
             "Spegni lo schermo", "Apagar la pantalla", "Éteindre l'écran", "Desligar a tela",
             "إطفاء الشاشة", "स्क्रीन बंद करें", "স্ক্রিন বন্ধ করুন", "اسکرین بند کریں", "关闭屏幕")
        AddC("ExternalControlPanel", "Не давать уснуть", "Keep awake", "Не давати заснути", "Wach halten",
             "Mantieni attivo", "Mantener activo", "Rester actif", "Manter ativo",
             "إبقاء الجهاز نشطًا", "जागृत रखें", "সজাগ রাখুন", "بیدار رکھیں", "保持唤醒")
        AddC("ExternalControlPanel", "Фонарик", "Flashlight", "Ліхтарик", "Taschenlampe",
             "Torcia", "Linterna", "Lampe torche", "Lanterna",
             "المصباح", "टॉर्च", "টর্চ", "ٹارچ", "手电筒")
        AddC("ExternalControlPanel", "Отменить", "Cancel it", "Скасувати", "Abbrechen",
             "Annulla", "Cancelar", "Annuler", "Cancelar",
             "إلغاء", "रद्द करें", "বাতিল করুন", "منسوخ کریں", "取消")
        AddC("ExternalControlPanel", "Заблокировать", "Lock", "Заблокувати", "Sperren",
             "Blocca", "Bloquear", "Verrouiller", "Bloquear",
             "قفل", "लॉक करें", "লক করুন", "لاک کریں", "锁定")
        AddC("ExternalControlPanel", "Сон", "Sleep", "Сон", "Energie sparen",
             "Sospensione", "Suspender", "Veille", "Suspender",
             "سكون", "स्लीप", "স্লিপ", "سلیپ", "睡眠")
        AddC("ExternalControlPanel", "Гибернация", "Hibernate", "Гібернація", "Ruhezustand",
             "Ibernazione", "Hibernar", "Veille prolongée", "Hibernar",
             "إسبات", "हाइबरनेट", "হাইবারনেট", "ہائبرنیٹ", "休眠")
        AddC("ExternalControlPanel", "Перезагрузить", "Restart", "Перезавантажити", "Neu starten",
             "Riavvia", "Reiniciar", "Redémarrer", "Reiniciar",
             "إعادة التشغيل", "रीस्टार्ट करें", "রিস্টার্ট করুন", "دوبارہ شروع کریں", "重启")
        AddC("ExternalControlPanel", "Выключить", "Shut down", "Вимкнути", "Herunterfahren",
             "Arresta il sistema", "Apagar", "Arrêter", "Desligar",
             "إيقاف التشغيل", "शट डाउन करें", "শাট ডাউন করুন", "بند کریں", "关机")
        AddC("ExternalControlPanel", "Подать звонок", "Ring", "Подзвонити", "Klingeln",
             "Fai squillare", "Hacer sonar", "Faire sonner", "Tocar",
             "رنين", "रिंग करें", "রিং করুন", "گھنٹی بجائیں", "响铃")
        AddC("ExternalControlPanel", "Показать сообщение", "Show a message", "Показати повідомлення", "Nachricht anzeigen",
             "Mostra un messaggio", "Mostrar un mensaje", "Afficher un message", "Mostrar uma mensagem",
             "إظهار رسالة", "संदेश दिखाएँ", "বার্তা দেখান", "پیغام دکھائیں", "显示消息")
        AddC("ExternalControlPanel", "Снимок экрана", "Screenshot", "Знімок екрана", "Bildschirmfoto",
             "Schermata", "Captura de pantalla", "Capture d'écran", "Captura de tela",
             "لقطة شاشة", "स्क्रीनशॉट", "স্ক্রিনশট", "اسکرین شاٹ", "屏幕截图")
        AddC("ExternalControlPanel", "Не беспокоить", "Do not disturb", "Не турбувати", "Nicht stören",
             "Non disturbare", "No molestar", "Ne pas déranger", "Não perturbe",
             "عدم الإزعاج", "परेशान न करें", "বিরক্ত করবেন না", "پریشان نہ کریں", "请勿打扰")
        AddC("ExternalControlPanel", "Показать окно", "Show the window", "Показати вікно", "Fenster anzeigen",
             "Mostra la finestra", "Mostrar la ventana", "Afficher la fenêtre", "Mostrar a janela",
             "إظهار النافذة", "विंडो दिखाएँ", "উইন্ডো দেখান", "ونڈو دکھائیں", "显示窗口")
        AddC("ExternalControlPanel", "Закрыть программу", "Close the program", "Закрити програму", "Programm schließen",
             "Chiudi il programma", "Cerrar el programa", "Fermer le programme", "Fechar o programa",
             "إغلاق البرنامج", "प्रोग्राम बंद करें", "প্রোগ্রাম বন্ধ করুন", "پروگرام بند کریں", "关闭程序")
        AddC("ExternalControlPanel", "Показать", "Show", "Показати", "Anzeigen",
             "Mostra", "Mostrar", "Afficher", "Mostrar",
             "عرض", "दिखाएँ", "দেখান", "دکھائیں", "显示")
        AddC("ExternalControlPanel", "Остановить", "Stop", "Зупинити", "Stoppen",
             "Ferma", "Detener", "Arrêter", "Parar",
             "إيقاف", "रोकें", "থামান", "روکیں", "停止")
        AddC("ExternalControlPanel", "Открыть доступ", "Share a folder", "Відкрити доступ", "Ordner freigeben",
             "Condividi una cartella", "Compartir una carpeta", "Partager un dossier", "Compartilhar uma pasta",
             "مشاركة مجلد", "फ़ोल्डर साझा करें", "ফোল্ডার শেয়ার করুন", "فولڈر شیئر کریں", "共享文件夹")
        AddC("ExternalControlPanel", "Закрыть доступ", "Stop sharing", "Закрити доступ", "Freigabe beenden",
             "Interrompi condivisione", "Dejar de compartir", "Arrêter le partage", "Parar de compartilhar",
             "إيقاف المشاركة", "साझा करना बंद करें", "শেয়ার করা বন্ধ করুন", "شیئرنگ بند کریں", "停止共享")
        AddC("ExternalControlPanel", "История", "History", "Історія", "Verlauf",
             "Cronologia", "Historial", "Historique", "Histórico",
             "السجل", "इतिहास", "ইতিহাস", "تاریخچہ", "历史记录")
        AddC("ExternalControlPanel", "Добавить", "Add", "Додати", "Hinzufügen",
             "Aggiungi", "Añadir", "Ajouter", "Adicionar",
             "إضافة", "जोड़ें", "যোগ করুন", "شامل کریں", "添加")
        AddC("ExternalControlPanel", "Запустить", "Run now", "Запустити", "Jetzt ausführen",
             "Esegui ora", "Ejecutar ahora", "Exécuter maintenant", "Executar agora",
             "تشغيل الآن", "अभी चलाएँ", "এখনই চালান", "ابھی چلائیں", "立即运行")
        AddC("ExternalControlPanel", "Удалить", "Remove", "Вилучити", "Entfernen",
             "Rimuovi", "Eliminar", "Supprimer", "Remover",
             "إزالة", "हटाएँ", "সরান", "ہٹائیں", "移除")
        AddC("ExternalControlPanel", "Подключённые источники", "Connected sources", "Під'єднані джерела", "Verbundene Quellen",
             "Origini connesse", "Orígenes conectados", "Sources connectées", "Fontes conectadas",
             "المصادر المتصلة", "जुड़े स्रोत", "সংযুক্ত উৎস", "منسلک ذرائع", "已连接的来源")
        AddC("ExternalControlPanel", "Выполнить команду", "Run a command", "Виконати команду", "Befehl ausführen",
             "Esegui un comando", "Ejecutar un comando", "Exécuter une commande", "Executar um comando",
             "تنفيذ أمر", "कमांड चलाएँ", "একটি কমান্ড চালান", "کمانڈ چلائیں", "运行命令")
        ' 8 standardized argument field names (EN/RU/UK verbatim from WINDOW.md section 6).
        AddC("ExternalControlPanel", "Заголовок", "Title", "Заголовок", "Titel",
             "Titolo", "Título", "Titre", "Título",
             "العنوان", "शीर्षक", "শিরোনাম", "عنوان", "标题")
        AddC("ExternalControlPanel", "Текст", "Text", "Текст", "Text",
             "Testo", "Texto", "Texte", "Texto",
             "النص", "टेक्स्ट", "টেক্সট", "متن", "文本")
        AddC("ExternalControlPanel", "Минут", "Minutes", "Хвилин", "Minuten",
             "Minuti", "Minutos", "Minutes", "Minutos",
             "دقائق", "मिनट", "মিনিট", "منٹ", "分钟")
        AddC("ExternalControlPanel", "Секунд", "Seconds", "Секунд", "Sekunden",
             "Secondi", "Segundos", "Secondes", "Segundos",
             "ثوانٍ", "सेकंड", "সেকেন্ড", "سیکنڈ", "秒")
        AddC("ExternalControlPanel", "Через, секунд", "In, seconds", "Через, секунд", "In, Sekunden",
             "Tra, secondi", "En, segundos", "Dans, secondes", "Em, segundos",
             "خلال، ثوانٍ", "इतने सेकंड में", "কত সেকেন্ডে", "کتنے سیکنڈ میں", "几秒后")
        AddC("ExternalControlPanel", "Папка на том устройстве", "Folder on that device", "Тека на тому пристрої", "Ordner auf diesem Gerät",
             "Cartella su quel dispositivo", "Carpeta en ese dispositivo", "Dossier sur cet appareil", "Pasta nesse dispositivo",
             "مجلد على ذلك الجهاز", "उस डिवाइस पर फ़ोल्डर", "সেই ডিভাইসে ফোল্ডার", "اُس آلے پر فولڈر", "该设备上的文件夹")
        AddC("ExternalControlPanel", "Для кого", "For whom", "Для кого", "Für wen",
             "Per chi", "Para quién", "Pour qui", "Para quem",
             "لمن", "किसके लिए", "কার জন্য", "کس کے لیے", "给谁")
        AddC("ExternalControlPanel", "Команда", "Command", "Команда", "Befehl",
             "Comando", "Comando", "Commande", "Comando",
             "الأمر", "कमांड", "কমান্ড", "کمانڈ", "命令")
        ' Non-standardized target remote.title captions (<= 40 chars, verb-first, no option names).
        AddC("ExternalControlPanel", "Показать список команд", "List commands", "Показати список команд", "Befehle auflisten",
             "Elenca comandi", "Listar comandos", "Lister les commandes", "Listar comandos",
             "عرض الأوامر", "कमांड सूची दिखाएँ", "কমান্ড তালিকা দেখান", "کمانڈز کی فہرست دکھائیں", "列出命令")
        AddC("ExternalControlPanel", "Показать версию", "Show version", "Показати версію", "Version anzeigen",
             "Mostra versione", "Mostrar versión", "Afficher la version", "Mostrar versão",
             "إظهار الإصدار", "संस्करण दिखाएँ", "সংস্করণ দেখান", "ورژن دکھائیں", "显示版本")
        AddC("ExternalControlPanel", "Проверить состояние", "Check status", "Перевірити стан", "Status prüfen",
             "Controlla stato", "Comprobar estado", "Vérifier l'état", "Verificar estado",
             "فحص الحالة", "स्थिति जाँचें", "অবস্থা পরীক্ষা করুন", "حالت چیک کریں", "检查状态")
        AddC("ExternalControlPanel", "Проверить состояние обмена", "Check exchange status", "Перевірити стан обміну", "Austauschstatus prüfen",
             "Controlla stato scambio", "Comprobar estado de intercambio", "Vérifier l'état d'échange", "Verificar estado da troca",
             "فحص حالة التبادل", "एक्सचेंज स्थिति जाँचें", "এক্সচেঞ্জ অবস্থা পরীক্ষা করুন", "ایکسچینج کی حالت چیک کریں", "检查交换状态")
        AddC("ExternalControlPanel", "Проверить состояние устройства", "Check device status", "Перевірити стан пристрою", "Gerätestatus prüfen",
             "Controlla stato dispositivo", "Comprobar estado del dispositivo", "Vérifier l'état de l'appareil", "Verificar estado do dispositivo",
             "فحص حالة الجهاز", "डिवाइस स्थिति जाँचें", "ডিভাইসের অবস্থা পরীক্ষা করুন", "آلے کی حالت چیک کریں", "检查设备状态")
        AddC("ExternalControlPanel", "Проверить громкость", "Check volume", "Перевірити гучність", "Lautstärke prüfen",
             "Controlla volume", "Comprobar volumen", "Vérifier le volume", "Verificar volume",
             "فحص مستوى الصوت", "आवाज़ जाँचें", "ভলিউম পরীক্ষা করুন", "آواز چیک کریں", "检查音量")
        AddC("ExternalControlPanel", "Открыть файл или папку", "Open a file or folder", "Відкрити файл або теку", "Datei oder Ordner öffnen",
             "Apri file o cartella", "Abrir archivo o carpeta", "Ouvrir un fichier ou dossier", "Abrir arquivo ou pasta",
             "فتح ملف أو مجلد", "फ़ाइल या फ़ोल्डर खोलें", "ফাইল বা ফোল্ডার খুলুন", "فائل یا فولڈر کھولیں", "打开文件或文件夹")
        AddC("ExternalControlPanel", "Показать текущий файл", "Show current file", "Показати поточний файл", "Aktuelle Datei zeigen",
             "Mostra file corrente", "Mostrar archivo actual", "Afficher le fichier actuel", "Mostrar arquivo atual",
             "عرض الملف الحالي", "वर्तमान फ़ाइल दिखाएँ", "বর্তমান ফাইল দেখান", "موجودہ فائل دکھائیں", "显示当前文件")
        AddC("ExternalControlPanel", "Показать следующий файл", "Show next file", "Показати наступний файл", "Nächste Datei zeigen",
             "Mostra file successivo", "Mostrar archivo siguiente", "Afficher le fichier suivant", "Mostrar próximo arquivo",
             "عرض الملف التالي", "अगली फ़ाइल दिखाएँ", "পরবর্তী ফাইল দেখান", "اگلی فائل دکھائیں", "显示下一个文件")
        AddC("ExternalControlPanel", "Показать предыдущий файл", "Show previous file", "Показати попередній файл", "Vorherige Datei zeigen",
             "Mostra file precedente", "Mostrar archivo anterior", "Afficher le fichier précédent", "Mostrar arquivo anterior",
             "عرض الملف السابق", "पिछली फ़ाइल दिखाएँ", "পূর্ববর্তী ফাইল দেখান", "پچھلی فائل دکھائیں", "显示上一个文件")
        AddC("ExternalControlPanel", "Показать первый файл", "Show first file", "Показати перший файл", "Erste Datei zeigen",
             "Mostra primo file", "Mostrar primer archivo", "Afficher le premier fichier", "Mostrar primeiro arquivo",
             "عرض الملف الأول", "पहली फ़ाइल दिखाएँ", "প্রথম ফাইল দেখান", "پہلی فائل دکھائیں", "显示第一个文件")
        AddC("ExternalControlPanel", "Показать последний файл", "Show last file", "Показати останній файл", "Letzte Datei zeigen",
             "Mostra ultimo file", "Mostrar último archivo", "Afficher le dernier fichier", "Mostrar último arquivo",
             "عرض الملف الأخير", "अंतिम फ़ाइल दिखाएँ", "শেষ ফাইল দেখান", "آخری فائل دکھائیں", "显示最后一个文件")
        AddC("ExternalControlPanel", "Перейти к файлу", "Go to file", "Перейти до файлу", "Zur Datei gehen",
             "Vai al file", "Ir al archivo", "Aller au fichier", "Ir para o arquivo",
             "الانتقال إلى ملف", "फ़ाइल पर जाएँ", "ফাইলে যান", "فائل پر جائیں", "转到文件")
        AddC("ExternalControlPanel", "Запустить слайд-шоу", "Start slideshow", "Запустити слайд-шоу", "Diashow starten",
             "Avvia presentazione", "Iniciar presentación", "Démarrer le diaporama", "Iniciar apresentação",
             "بدء عرض الشرائح", "स्लाइडशो शुरू करें", "স্লাইডশো শুরু করুন", "سلائیڈ شو شروع کریں", "开始幻灯片放映")
        AddC("ExternalControlPanel", "Остановить слайд-шоу", "Stop slideshow", "Зупинити слайд-шоу", "Diashow stoppen",
             "Ferma presentazione", "Detener presentación", "Arrêter le diaporama", "Parar apresentação",
             "إيقاف عرض الشرائح", "स्लाइडशो रोकें", "স্লাইডশো থামান", "سلائیڈ شو روکیں", "停止幻灯片放映")
        AddC("ExternalControlPanel", "Открыть трансляции", "Open broadcasts", "Відкрити трансляції", "Übertragungen öffnen",
             "Apri trasmissioni", "Abrir transmisiones", "Ouvrir les diffusions", "Abrir transmissões",
             "فتح البث", "प्रसारण खोलें", "সম্প্রচার খুলুন", "نشریات کھولیں", "打开广播")
        AddC("ExternalControlPanel", "Открыть расписание", "Open schedule", "Відкрити розклад", "Zeitplan öffnen",
             "Apri pianificazione", "Abrir programación", "Ouvrir la planification", "Abrir agendamento",
             "فتح الجدول", "अनुसूची खोलें", "সময়সূচি খুলুন", "شیڈول کھولیں", "打开计划")
        AddC("ExternalControlPanel", "Отправить файл", "Send a file", "Надіслати файл", "Datei senden",
             "Invia un file", "Enviar un archivo", "Envoyer un fichier", "Enviar um arquivo",
             "إرسال ملف", "फ़ाइल भेजें", "ফাইল পাঠান", "فائل بھیجیں", "发送文件")
        ' Non-standardized argument titles.
        AddC("ExternalControlPanel", "Файл", "File", "Файл", "Datei",
             "File", "Archivo", "Fichier", "Arquivo",
             "ملف", "फ़ाइल", "ফাইল", "فائل", "文件")
        AddC("ExternalControlPanel", "Файл или папка", "File or folder", "Файл або тека", "Datei oder Ordner",
             "File o cartella", "Archivo o carpeta", "Fichier ou dossier", "Arquivo ou pasta",
             "ملف أو مجلد", "फ़ाइल या फ़ोल्डर", "ফাইল বা ফোল্ডার", "فائل یا فولڈر", "文件或文件夹")
        AddC("ExternalControlPanel", "Элемент", "Item", "Елемент", "Element",
             "Elemento", "Elemento", "Élément", "Item",
             "عنصر", "आइटम", "আইটেম", "آئٹم", "项目")
        AddC("ExternalControlPanel", "Не возвращаться", "Do not go back", "Не повертатися", "Nicht zurückkehren",
             "Non tornare indietro", "No volver", "Ne pas revenir", "Não voltar",
             "عدم الرجوع", "वापस न जाएँ", "ফিরে যাবেন না", "واپس نہ جائیں", "不返回")
        AddC("ExternalControlPanel", "Номер файла", "File number", "Номер файлу", "Dateinummer",
             "Numero file", "Número de archivo", "Numéro du fichier", "Número do arquivo",
             "رقم الملف", "फ़ाइल संख्या", "ফাইল নম্বর", "فائل نمبر", "文件编号")
        AddC("ExternalControlPanel", "Случайно", "Random order", "Випадково", "Zufällige Reihenfolge",
             "Ordine casuale", "Orden aleatorio", "Ordre aléatoire", "Ordem aleatória",
             "ترتيب عشوائي", "यादृच्छिक क्रम", "এলোমেলো ক্রম", "بے ترتیب ترتیب", "随机顺序")
        AddC("ExternalControlPanel", "Интервал (мс)", "Interval (ms)", "Інтервал (мс)", "Intervall (ms)",
             "Intervallo (ms)", "Intervalo (ms)", "Intervalle (ms)", "Intervalo (ms)",
             "الفاصل (مللي ثانية)", "अंतराल (मि.से.)", "বিরতি (মি.সে.)", "وقفہ (ملی سیکنڈ)", "间隔（毫秒）")
        AddC("ExternalControlPanel", "Страница", "Page", "Сторінка", "Seite",
             "Pagina", "Página", "Page", "Página",
             "الصفحة", "पृष्ठ", "পৃষ্ঠা", "صفحہ", "页面")
        AddC("ExternalControlPanel", "Идентификатор", "Identifier", "Ідентифікатор", "Kennung",
             "Identificatore", "Identificador", "Identifiant", "Identificador",
             "المعرّف", "पहचानकर्ता", "পরিচয়কারী", "شناخت کنندہ", "标识符")
        AddC("ExternalControlPanel", "Действие", "Action", "Дія", "Aktion",
             "Azione", "Acción", "Action", "Ação",
             "الإجراء", "कार्रवाई", "কাজ", "عمل", "操作")
        AddC("ExternalControlPanel", "Источник", "Source", "Джерело", "Quelle",
             "Origine", "Origen", "Source", "Origem",
             "المصدر", "स्रोत", "উৎস", "ماخذ", "来源")
        AddC("ExternalControlPanel", "Назначение", "Destination", "Призначення", "Ziel",
             "Destinazione", "Destino", "Destination", "Destino",
             "الوجهة", "गंतव्य", "গন্তব্য", "منزل", "目标")
        AddC("ExternalControlPanel", "Каждый день в", "Daily at", "Щодня о", "Täglich um",
             "Ogni giorno alle", "Cada día a las", "Tous les jours à", "Todos os dias às",
             "يوميًا في", "रोज़ाना समय", "প্রতিদিন সময়", "روزانہ وقت", "每天时间")
        AddC("ExternalControlPanel", "Хранить копий", "Copies to keep", "Зберігати копій", "Kopien behalten",
             "Copie da conservare", "Copias a conservar", "Copies à garder", "Cópias a manter",
             "النسخ المحفوظة", "रखने योग्य प्रतियाँ", "রাখার কপি", "رکھنے کی نقول", "保留副本数")
        AddC("ExternalControlPanel", "Хранить дней", "Days to keep", "Зберігати днів", "Tage behalten",
             "Giorni da conservare", "Días a conservar", "Jours à garder", "Dias a manter",
             "أيام الحفظ", "रखने योग्य दिन", "রাখার দিন", "رکھنے کے دن", "保留天数")
        AddC("ExternalControlPanel", "Хранить ежемесячно", "Keep monthly", "Зберігати щомісяця", "Monatlich behalten",
             "Conserva mensili", "Conservar mensuales", "Garder mensuellement", "Manter mensais",
             "الحفظ الشهري", "मासिक रखें", "মাসিক রাখুন", "ماہانہ رکھیں", "保留每月")
        AddC("ExternalControlPanel", "Пропускать ссылки", "Skip links", "Пропускати посилання", "Links überspringen",
             "Salta collegamenti", "Omitir enlaces", "Ignorer les liens", "Ignorar links",
             "تخطي الروابط", "लिंक छोड़ें", "লিঙ্ক এড়িয়ে যান", "روابط نظرانداز کریں", "跳过链接")
        AddC("ExternalControlPanel", "Исключить папки", "Exclude folders", "Виключити папки", "Ordner ausschließen",
             "Escludi cartelle", "Excluir carpetas", "Exclure les dossiers", "Ignorar pastas",
             "استبعاد المجلدات", "फ़ोल्डर बाहर रखें", "ফোল্ডার বাদ দিন", "فولڈرز شامل نہ کریں", "排除文件夹")
        AddC("ExternalControlPanel", "Исключить файлы", "Exclude files", "Виключити файли", "Dateien ausschließen",
             "Escludi file", "Excluir archivos", "Exclure les fichiers", "Ignorar arquivos",
             "استبعاد الملفات", "फ़ाइलें बाहर रखें", "ফাইল বাদ দিন", "فائلیں شامل نہ کریں", "排除文件")
        AddC("ExternalControlPanel", "Название", "Name", "Назва", "Name",
             "Nome", "Nombre", "Nom", "Nome",
             "الاسم", "नाम", "নাম", "نام", "名称")
        AddC("ExternalControlPanel", "Все", "All", "Усі", "Alle",
             "Tutti", "Todos", "Tous", "Todos",
             "الكل", "सभी", "সব", "سب", "全部")
        AddC("ExternalControlPanel", "Ждать завершения", "Wait for result", "Чекати завершення", "Auf Ergebnis warten",
             "Attendi risultato", "Esperar resultado", "Attendre le résultat", "Aguardar resultado",
             "انتظار النتيجة", "परिणाम की प्रतीक्षा करें", "ফলাফলের অপেক্ষা করুন", "نتیجے کا انتظار کریں", "等待结果")
        AddC("ExternalControlPanel", "Операция", "Operation", "Операція", "Vorgang",
             "Operazione", "Operación", "Opération", "Operação",
             "العملية", "कार्रवाई", "অপারেশন", "آپریشن", "操作")
        AddC("ExternalControlPanel", "Последние", "Last entries", "Останні", "Letzte Einträge",
             "Ultime voci", "Últimas entradas", "Dernières entrées", "Últimas entradas",
             "الأخيرة", "अंतिम प्रविष्टियाँ", "সর্বশেষ এন্ট্রি", "آخری اندراجات", "最近条目")
        AddC("ExternalControlPanel", "Со звуком", "With sound", "Зі звуком", "Mit Ton",
             "Con suono", "Con sonido", "Avec son", "Com som",
             "مع صوت", "ध्वनि के साथ", "শব্দসহ", "آواز کے ساتھ", "带声音")
        AddC("ExternalControlPanel", "Включить", "Enabled", "Увімкнути", "Aktiviert",
             "Attivo", "Activado", "Activé", "Ativado",
             "مفعّل", "सक्षम", "সক্রিয়", "فعال", "启用")
        AddC("ExternalControlPanel", "Тайм-аут (с)", "Timeout (s)", "Тайм-аут (с)", "Zeitlimit (s)",
             "Timeout (s)", "Tiempo límite (s)", "Délai (s)", "Tempo limite (s)",
             "المهلة (ث)", "समय-सीमा (से.)", "সময়সীমা (সে.)", "مہلت (سیکنڈ)", "超时（秒）")
        AddC("ExternalControlPanel", "Уровень", "Level", "Рівень", "Pegel",
             "Livello", "Nivel", "Niveau", "Nível",
             "المستوى", "स्तर", "স্তর", "سطح", "级别")
        AddC("ExternalControlPanel", "Изменение", "Change by", "Зміна", "Ändern um",
             "Variazione", "Cambiar en", "Variation", "Alterar em",
             "التغيير بمقدار", "बदलाव", "পরিবর্তন", "تبدیلی", "更改量")
        AddC("ExternalControlPanel", "Поток", "Stream", "Потік", "Stream",
             "Flusso", "Flujo", "Flux", "Fluxo",
             "الدفق", "स्ट्रीम", "স্ট্রিম", "اسٹریم", "流")
        AddC("ExternalControlPanel", "Язык", "Language", "Мова", "Sprache",
             "Lingua", "Idioma", "Langue", "Idioma",
             "اللغة", "भाषा", "ভাষা", "زبان", "语言")
        ' C1 auto-state line and panel group helper captions.
        AddC("ExternalControlPanel", "Не разрешено на том устройстве", "Not allowed on that device", "Не дозволено на тому пристрої", "Auf diesem Gerät nicht erlaubt",
             "Non consentito su quel dispositivo", "No permitido en ese dispositivo", "Non autorisé sur cet appareil", "Não permitido nesse dispositivo",
             "غير مسموح على ذلك الجهاز", "उस डिवाइस पर अनुमति नहीं", "সেই ডিভাইসে অনুমোদিত নয়", "اُس آلے پر اجازت نہیں", "该设备上不允许")
        AddC("ExternalControlPanel", "Недоступные устройства", "Unavailable devices", "Недоступні пристрої", "Nicht verfügbare Geräte",
             "Dispositivi non disponibili", "Dispositivos no disponibles", "Appareils indisponibles", "Dispositivos indisponíveis",
             "أجهزة غير متاحة", "अनुपलब्ध डिवाइस", "অনুপলব্ধ ডিভাইস", "دستیاب نہ ہونے والے آلات", "不可用设备")
        AddC("ExternalControlPanel", "Готово", "Ready", "Готово", "Bereit",
             "Pronto", "Listo", "Prêt", "Pronto",
             "جاهز", "तैयार", "প্রস্তুত", "تیار", "就绪")
        AddC("ExternalControlPanel", "Заряд {0} %", "Battery {0}%", "Заряд {0}%", "Akku {0} %",
             "Batteria {0}%", "Batería {0} %", "Batterie {0} %", "Bateria {0}%",
             "البطارية {0}%", "बैटरी {0}%", "ব্যাটারি {0}%", "بیٹری {0}%", "电量 {0}%")
        AddC("ExternalControlPanel", "Заряжается", "Charging", "Заряджається", "Wird geladen",
             "In carica", "Cargando", "En charge", "Carregando",
             "قيد الشحن", "चार्ज हो रहा है", "চার্জ হচ্ছে", "چارج ہو رہا ہے", "正在充电")
        AddC("ExternalControlPanel", "Экран включён", "Screen on", "Екран увімкнено", "Bildschirm ein",
             "Schermo acceso", "Pantalla encendida", "Écran allumé", "Tela ligada",
             "الشاشة قيد التشغيل", "स्क्रीन चालू", "স্ক্রিন চালু", "اسکرین آن", "屏幕已开启")
        AddC("ExternalControlPanel", "Экран выключен", "Screen off", "Екран вимкнено", "Bildschirm aus",
             "Schermo spento", "Pantalla apagada", "Écran éteint", "Tela desligada",
             "الشاشة مطفأة", "स्क्रीन बंद", "স্ক্রিন বন্ধ", "اسکرین بند", "屏幕已关闭")
        AddC("ExternalControlPanel", "Заблокировано", "Locked", "Заблоковано", "Gesperrt",
             "Bloccato", "Bloqueado", "Verrouillé", "Bloqueado",
             "مقفول", "लॉक है", "লক করা", "لاک ہے", "已锁定")
        AddC("ExternalControlPanel", "Громкость {0} %", "Volume {0}%", "Гучність {0}%", "Lautstärke {0} %",
             "Volume {0}%", "Volumen {0} %", "Volume {0} %", "Volume {0}%",
             "الصوت {0}%", "आवाज़ {0}%", "ভলিউম {0}%", "آواز {0}%", "音量 {0}%")
        AddC("ExternalControlPanel", "Не спит", "Awake", "Не спить", "Wach",
             "Attivo", "Activo", "Actif", "Ativo",
             "نشط", "सक्रिय", "সক্রিয়", "بیدار", "保持唤醒")
        AddC("ExternalControlPanel", "Закрыть общие папки", "Close shared folders", "Закрити спільні теки", "Freigegebene Ordner schließen",
             "Chiudi cartelle condivise", "Cerrar carpetas compartidas", "Fermer les dossiers partagés", "Fechar pastas compartilhadas",
             "إغلاق المجلدات المشتركة", "साझा फ़ोल्डर बंद करें", "শেয়ার করা ফোল্ডার বন্ধ করুন", "مشترکہ فولڈرز بند کریں", "关闭共享文件夹")
        AddC("ExternalControlPanel", "подключено к {0}", "connected to {0}", "під'єднано до {0}", "verbunden mit {0}",
             "connesso a {0}", "conectado a {0}", "connecté à {0}", "conectado a {0}",
             "متصل بـ {0}", "{0} से जुड़ा है", "{0}-এর সাথে যুক্ত", "{0} سے منسلک", "已连接到 {0}")
        AddC("ExternalControlPanel", "{0} для часов", "{0} for Watch", "{0} для годинника", "{0} für Uhr",
             "{0} per orologio", "{0} para reloj", "{0} pour montre", "{0} para relógio",
             "{0} للساعة", "घड़ी के लिए {0}", "ঘড়ির জন্য {0}", "گھڑی کے لیے {0}", "{0} 手表版")
        ' FMSWIN-0909: `device ask` (REMOTE-CONTROL rule 30) - the Russian, English and Ukrainian cells are WINDOW.md section 6's
        AddC("ExternalControlPanel", "Задать вопрос", "Ask a question", "Поставити запитання", "Frage stellen",
             "Fai una domanda", "Hacer una pregunta", "Poser une question", "Fazer uma pergunta",
             "طرح سؤال", "सवाल पूछें", "প্রশ্ন করুন", "سوال پوچھیں", "提问")
        AddC("ExternalControlPanel", "Снять вопрос", "Withdraw question", "Зняти запитання", "Frage zurückziehen",
             "Ritira la domanda", "Retirar la pregunta", "Retirer la question", "Retirar a pergunta",
             "سحب السؤال", "सवाल वापस लें", "প্রশ্ন প্রত্যাহার করুন", "سوال واپس لیں", "撤回问题")
        AddC("ExternalControlPanel", "Вопрос", "Question", "Запитання", "Frage",
             "Domanda", "Pregunta", "Question", "Pergunta",
             "السؤال", "सवाल", "প্রশ্ন", "سوال", "问题")
        AddC("ExternalControlPanel", "Варианты ответа", "Answers", "Варіанти відповіді", "Antworten",
             "Risposte", "Respuestas", "Réponses", "Respostas",
             "الإجابات", "जवाब", "উত্তর", "جوابات", "回答选项")
        AddC("ExternalControlPanel", "Ждать, секунд", "Wait, seconds", "Чекати, секунд", "Warten, Sekunden",
             "Attesa, secondi", "Espera, segundos", "Attente, secondes", "Espera, segundos",
             "الانتظار، بالثواني", "प्रतीक्षा, सेकंड", "অপেক্ষা, সেকেন্ড", "انتظار، سیکنڈ", "等待秒数")
        AddC("ExternalControlPanel", "нет ответа", "no reply", "немає відповіді", "keine Antwort",
             "nessuna risposta", "sin respuesta", "pas de réponse", "sem resposta",
             "لا رد", "कोई जवाब नहीं", "কোনো উত্তর নেই", "کوئی جواب نہیں", "无人回答")
        AddC("ExternalControlPanel", "вопрос снят", "question withdrawn", "запитання знято", "Frage zurückgezogen",
             "domanda ritirata", "pregunta retirada", "question retirée", "pergunta retirada",
             "سُحب السؤال", "सवाल वापस ले लिया गया", "প্রশ্ন প্রত্যাহার করা হয়েছে", "سوال واپس لے لیا گیا", "问题已撤回")
        Add("Напишите вопрос (до {0} знаков) и от {1} до {2} разных ответов (до {3} знаков). Ждать можно от {4} до {5} секунд.",
            "Write a question (up to {0} characters) and {1} to {2} different answers (up to {3} characters). The wait can be {4} to {5} seconds.",
            "Напишіть запитання (до {0} знаків) і від {1} до {2} різних відповідей (до {3} знаків). Чекати можна від {4} до {5} секунд.",
            "Schreiben Sie eine Frage (bis {0} Zeichen) und {1} bis {2} verschiedene Antworten (bis {3} Zeichen). Die Wartezeit kann {4} bis {5} Sekunden betragen.",
            "Scrivi una domanda (fino a {0} caratteri) e da {1} a {2} risposte diverse (fino a {3} caratteri). L’attesa può andare da {4} a {5} secondi.",
            "Escribe una pregunta (hasta {0} caracteres) y de {1} a {2} respuestas distintas (hasta {3} caracteres). La espera puede ser de {4} a {5} segundos.",
            "Écrivez une question (jusqu’à {0} caractères) et de {1} à {2} réponses différentes (jusqu’à {3} caractères). L’attente peut aller de {4} à {5} secondes.",
            "Escreva uma pergunta (até {0} caracteres) e de {1} a {2} respostas diferentes (até {3} caracteres). A espera pode ser de {4} a {5} segundos.",
            "اكتب سؤالاً (حتى {0} حرفاً) ومن {1} إلى {2} إجابات مختلفة (حتى {3} حرفاً). يمكن أن تكون مدة الانتظار من {4} إلى {5} ثانية.",
            "एक सवाल लिखें (अधिकतम {0} अक्षर) और {1} से {2} अलग-अलग जवाब (अधिकतम {3} अक्षर)। प्रतीक्षा {4} से {5} सेकंड तक हो सकती है।",
            "একটি প্রশ্ন লিখুন (সর্বোচ্চ {0} অক্ষর) এবং {1} থেকে {2}টি আলাদা উত্তর (সর্বোচ্চ {3} অক্ষর)। অপেক্ষা {4} থেকে {5} সেকেন্ড হতে পারে।",
            "ایک سوال لکھیں (زیادہ سے زیادہ {0} حروف) اور {1} سے {2} مختلف جوابات (زیادہ سے زیادہ {3} حروف)۔ انتظار {4} سے {5} سیکنڈ تک ہو سکتا ہے۔",
            "请写一个问题（最多 {0} 个字符）和 {1} 到 {2} 个不同的回答（最多 {3} 个字符）。等待时间可为 {4} 到 {5} 秒。")
        ' WINDOW.md 0.29 / PERSONAL-ACCESS-WORDS.md (39 keys, 37 distinct rows; "Удалить" shared by 3 remove keys).
        AddC("ExternalControlPersonal", "Мои устройства", "My devices", "Мої пристрої", "Meine Geräte",
             "I miei dispositivi", "Mis dispositivos", "Mes appareils", "Meus dispositivos",
             "أجهزتي", "मेरे डिवाइस", "আমার ডিভাইসগুলো", "میرے آلات", "我的设备")
        AddC("ExternalControlPersonal", "Добавить устройство", "Add device", "Додати пристрій", "Gerät hinzufügen",
             "Aggiungi dispositivo", "Añadir dispositivo", "Ajouter un appareil", "Adicionar dispositivo",
             "إضافة جهاز", "डिवाइस जोड़ें", "ডিভাইস যোগ করুন", "آلہ شامل کریں", "添加设备")
        AddC("ExternalControlPersonal", "Открыть файлы", "Open files", "Відкрити файли", "Dateien öffnen",
             "Apri file", "Abrir archivos", "Ouvrir les fichiers", "Abrir arquivos",
             "فتح الملفات", "फ़ाइलें खोलें", "ফাইল খুলুন", "فائلیں کھولیں", "打开文件")
        AddC("ExternalControlPersonal", "Управлять", "Control", "Керувати", "Steuern",
             "Controlla", "Controlar", "Contrôler", "Controlar",
             "تحكم", "नियंत्रित करें", "নিয়ন্ত্রণ করুন", "کنٹرول کریں", "控制")
        AddC("ExternalControlPersonal", "Удалить", "Remove", "Вилучити", "Entfernen",
             "Rimuovi", "Quitar", "Retirer", "Remover",
             "إزالة", "हटाएं", "সরান", "ہٹائیں", "移除")
        AddC("ExternalControlPersonal", "Связанных устройств пока нет. Добавьте устройство, чтобы открывать его файлы и управлять им.", "No linked devices yet. Add a device to open its files and control it.", "Пов'язаних пристроїв поки немає. Додайте пристрій, щоб відкривати його файли й керувати ним.", "Noch keine verknüpften Geräte. Fügen Sie ein Gerät hinzu, um seine Dateien zu öffnen und es zu steuern.",
             "Nessun dispositivo collegato. Aggiungi un dispositivo per aprire i suoi file e controllarlo.", "Aún no hay dispositivos vinculados. Añade un dispositivo para abrir sus archivos y controlarlo.", "Aucun appareil associé pour le moment. Ajoutez un appareil pour ouvrir ses fichiers et le contrôler.", "Ainda não há dispositivos vinculados. Adicione um dispositivo para abrir os arquivos dele e controlá-lo.",
             "لا توجد أجهزة مرتبطة بعد. أضف جهازا لفتح ملفاته والتحكم فيه.", "अभी कोई लिंक किया गया डिवाइस नहीं है। किसी डिवाइस की फ़ाइलें खोलने और उसे नियंत्रित करने के लिए उसे जोड़ें।", "এখনও কোনো লিঙ্ক করা ডিভাইস নেই। ফাইল খুলতে এবং নিয়ন্ত্রণ করতে একটি ডিভাইস যোগ করুন।", "ابھی کوئی منسلک آلہ نہیں ہے۔ کسی آلے کی فائلیں کھولنے اور اسے کنٹرول کرنے کے لیے اسے شامل کریں۔", "还没有已关联的设备。添加设备即可打开其文件并控制它。")
        AddC("ExternalControlPersonal", "Сделать так, чтобы ваши устройства работали вместе без вопросов", "Make your devices work together without questions", "Зробити так, щоб ваші пристрої працювали разом без запитань", "Ihre Geräte ohne Nachfragen zusammenarbeiten lassen",
             "Fai lavorare insieme i tuoi dispositivi senza domande", "Haz que tus dispositivos trabajen juntos sin preguntas", "Faire fonctionner vos appareils ensemble sans questions", "Fazer seus dispositivos trabalharem juntos sem perguntas",
             "اجعل أجهزتك تعمل معا دون أسئلة", "अपने डिवाइस को बिना सवालों के एक साथ काम करने दें", "আপনার ডিভাইসগুলোকে কোনো প্রশ্ন ছাড়াই একসাথে কাজ করতে দিন", "اپنے آلات کو بغیر سوالات کے ایک ساتھ کام کرنے دیں", "让你的设备无需询问即可协同工作")
        AddC("ExternalControlPersonal", "Обновите программу на этом устройстве, чтобы связать его", "Update the program on this device to link it", "Оновіть програму на цьому пристрої, щоб пов'язати його", "Aktualisieren Sie das Programm auf diesem Gerät, um es zu verknüpfen",
             "Aggiorna il programma su questo dispositivo per collegarlo", "Actualiza el programa en este dispositivo para vincularlo", "Mettez à jour le programme sur cet appareil pour l'associer", "Atualize o programa neste dispositivo para vinculá-lo",
             "حدّث البرنامج على هذا الجهاز لربطه", "इसे लिंक करने के लिए इस डिवाइस पर प्रोग्राम अपडेट करें", "এটি লিঙ্ক করতে এই ডিভাইসে প্রোগ্রামটি আপডেট করুন", "اسے منسلک کرنے کے لیے اس آلے پر پروگرام اپ ڈیٹ کریں", "更新此设备上的程序以关联它")
        AddC("ExternalControlPersonal", "Серверу нужно обновление для личного режима. Программа продолжает работать как раньше.", "This server needs an update for personal mode. The program keeps working as before.", "Серверу потрібне оновлення для особистого режиму. Програма продовжує працювати як раніше.", "Dieser Server benötigt ein Update für den persönlichen Modus. Das Programm arbeitet wie bisher weiter.",
             "Questo server richiede un aggiornamento per la modalità personale. Il programma continua a funzionare come prima.", "Este servidor necesita una actualización para el modo personal. El programa sigue funcionando como antes.", "Ce serveur nécessite une mise à jour pour le mode personnel. Le programme continue de fonctionner comme avant.", "Este servidor precisa de uma atualização para o modo pessoal. O programa continua funcionando como antes.",
             "يحتاج هذا الخادم إلى تحديث للوضع الشخصي. يستمر البرنامج في العمل كما كان من قبل.", "व्यक्तिगत मोड के लिए इस सर्वर को अपडेट की आवश्यकता है। प्रोग्राम पहले की तरह काम करता रहता है।", "ব্যক্তিগত মোডের জন্য এই সার্ভারে একটি আপডেট প্রয়োজন। প্রোগ্রামটি আগের মতোই কাজ করতে থাকবে।", "ذاتی موڈ کے لیے اس سرور کو اپ ڈیٹ کی ضرورت ہے۔ پروگرام پہلے کی طرح کام کرتا رہے گا۔", "此服务器需要更新才能支持个人模式。程序仍像以前一样正常工作。")
        AddC("ExternalControlPersonal", "Последние запросы", "Recent requests", "Останні запити", "Letzte Anfragen",
             "Richieste recenti", "Solicitudes recientes", "Demandes récentes", "Solicitações recentes",
             "الطلبات الأخيرة", "हाल के अनुरोध", "সাম্প্রতিক অনুরোধ", "حالیہ درخواستیں", "最近的请求")
        AddC("ExternalControlPersonal", "Режим доступа", "Access mode", "Режим доступу", "Zugriffsmodus",
             "Modalità di accesso", "Modo de acceso", "Mode d'accès", "Modo de acesso",
             "وضع الوصول", "एक्सेस मोड", "অ্যাক্সেস মোড", "رسائی کا موڈ", "访问模式")
        AddC("ExternalControlPersonal", "Личный", "Personal", "Особистий", "Persönlich",
             "Personale", "Personal", "Personnel", "Pessoal",
             "شخصي", "व्यक्तिगत", "ব্যক্তিগত", "ذاتی", "个人")
        AddC("ExternalControlPersonal", "Строгий", "Strict", "Суворий", "Streng",
             "Rigoroso", "Estricto", "Strict", "Rigoroso",
             "صارم", "सख्त", "কঠোর", "سخت", "严格")
        AddC("ExternalControlPersonal", "В личном режиме связанные устройства открывают файлы и выполняют команды без вопросов. В строгом режиме каждое разрешение проверяется и запрашивается отдельно.", "Personal mode lets your linked devices open files and run commands without questions. Strict mode asks and checks each permission.", "В особистому режимі пов'язані пристрої відкривають файли й виконують команди без запитань. У суворому режимі кожен дозвіл перевіряється і запитується окремо.", "Im persönlichen Modus können Ihre verknüpften Geräte Dateien öffnen und Befehle ohne Nachfragen ausführen. Im strengen Modus wird jede Berechtigung einzeln abgefragt und geprüft.",
             "La modalità personale consente ai dispositivi collegati di aprire file ed eseguire comandi senza domande. La modalità rigorosa chiede e controlla ogni autorizzazione.", "El modo personal permite que tus dispositivos vinculados abran archivos y ejecuten comandos sin preguntas. El modo estricto pregunta y comprueba cada permiso.", "Le mode personnel permet à vos appareils associés d'ouvrir des fichiers et d'exécuter des commandes sans questions. Le mode strict demande et vérifie chaque autorisation.", "O modo pessoal permite que seus dispositivos vinculados abram arquivos e executem comandos sem perguntas. O modo rigoroso pergunta e verifica cada permissão.",
             "يتيح الوضع الشخصي لأجهزتك المرتبطة فتح الملفات وتنفيذ الأوامر دون أسئلة. أما الوضع الصارم فيسأل ويتحقق من كل إذن على حدة.", "व्यक्तिगत मोड आपके लिंक किए गए डिवाइस को बिना सवालों के फ़ाइलें खोलने और कमांड चलाने देता है। सख्त मोड हर अनुमति को अलग से पूछता और जांचता है।", "ব্যক্তিগত মোডে আপনার লিঙ্ক করা ডিভাইসগুলো কোনো প্রশ্ন ছাড়াই ফাইল খুলতে এবং কমান্ড চালাতে পারে। কঠোর মোডে প্রতিটি অনুমতি জিজ্ঞাসা করে যাচাই করা হয়।", "ذاتی موڈ آپ کے منسلک آلات کو بغیر سوالات کے فائلیں کھولنے اور کمانڈز چلانے دیتا ہے۔ سخت موڈ ہر اجازت پوچھتا اور چیک کرتا ہے۔", "个人模式允许已关联的设备无需询问即可打开文件和运行命令。严格模式会逐项询问并检查权限。")
        AddC("ExternalControlPersonal", "Связать устройство", "Link a device", "Пов'язати пристрій", "Gerät verknüpfen",
             "Collega un dispositivo", "Vincular un dispositivo", "Associer un appareil", "Vincular um dispositivo",
             "ربط جهاز", "डिवाइस लिंक करें", "একটি ডিভাইস লিঙ্ক করুন", "آلہ منسلک کریں", "关联设备")
        AddC("ExternalControlPersonal", "Ваши связанные устройства смогут открывать файлы на этом устройстве и управлять им.", "Your linked devices will be able to open the files on this one and control it.", "Ваші пов'язані пристрої зможуть відкривати файли на цьому пристрої та керувати ним.", "Ihre verknüpften Geräte können die Dateien auf diesem Gerät öffnen und es steuern.",
             "I tuoi dispositivi collegati potranno aprire i file su questo dispositivo e controllarlo.", "Tus dispositivos vinculados podrán abrir los archivos de este dispositivo y controlarlo.", "Vos appareils associés pourront ouvrir les fichiers de cet appareil et le contrôler.", "Seus dispositivos vinculados poderão abrir os arquivos deste dispositivo e controlá-lo.",
             "ستتمكن أجهزتك المرتبطة من فتح الملفات على هذا الجهاز والتحكم فيه.", "आपके लिंक किए गए डिवाइस इस डिवाइस पर फ़ाइलें खोल सकेंगे और इसे नियंत्रित कर सकेंगे।", "আপনার লিঙ্ক করা ডিভাইসগুলো এই ডিভাইসের ফাইল খুলতে এবং এটি নিয়ন্ত্রণ করতে পারবে।", "آپ کے منسلک آلات اس آلے پر فائلیں کھول سکیں گے اور اسے کنٹرول کر سکیں گے۔", "你的已关联设备将能够打开此设备上的文件并控制它。")
        AddC("ExternalControlPersonal", "Отсканируйте этот QR-код на новом устройстве.", "Scan this QR code on the new device.", "Відскануйте цей QR-код на новому пристрої.", "Scannen Sie diesen QR-Code auf dem neuen Gerät.",
             "Scansiona questo codice QR sul nuovo dispositivo.", "Escanea este código QR en el nuevo dispositivo.", "Scannez ce code QR sur le nouvel appareil.", "Escaneie este código QR no novo dispositivo.",
             "امسح رمز QR هذا على الجهاز الجديد.", "नए डिवाइस पर इस QR कोड को स्कैन करें।", "নতুন ডিভাইসে এই QR কোডটি স্ক্যান করুন।", "نئے آلے پر اس QR کوڈ کو اسکین کریں۔", "在新设备上扫描此二维码。")
        AddC("ExternalControlPersonal", "Сохранить файл связки", "Save link file", "Зберегти файл зв'язки", "Verknüpfungsdatei speichern",
             "Salva file di collegamento", "Guardar archivo de vínculo", "Enregistrer le fichier d'association", "Salvar arquivo de vínculo",
             "حفظ ملف الربط", "लिंक फ़ाइल सहेजें", "লিঙ্ক ফাইল সংরক্ষণ করুন", "لنک فائل محفوظ کریں", "保存关联文件")
        AddC("ExternalControlPersonal", "Открыть файл связки", "Open link file", "Відкрити файл зв'язки", "Verknüpfungsdatei öffnen",
             "Apri file di collegamento", "Abrir archivo de vínculo", "Ouvrir le fichier d'association", "Abrir arquivo de vínculo",
             "فتح ملف الربط", "लिंक फ़ाइल खोलें", "লিঙ্ক ফাইল খুলুন", "لنک فائل کھولیں", "打开关联文件")
        AddC("ExternalControlPersonal", "Добавить {0} в ваши устройства?", "Add {0} to your devices?", "Додати {0} до ваших пристроїв?", "{0} zu Ihren Geräten hinzufügen?",
             "Aggiungere {0} ai tuoi dispositivi?", "¿Añadir {0} a tus dispositivos?", "Ajouter {0} à vos appareils ?", "Adicionar {0} aos seus dispositivos?",
             "هل تريد إضافة {0} إلى أجهزتك؟", "क्या {0} को अपने डिवाइस में जोड़ें?", "আপনার ডিভাইসে {0} যোগ করবেন?", "کیا {0} کو اپنے آلات میں شامل کریں؟", "要将 {0} 添加到你的设备吗？")
        AddC("ExternalControlPersonal", "Проверьте, что на обоих устройствах один и тот же 6-значный код: {0}", "Check that both devices show the same 6-digit code: {0}", "Перевірте, що на обох пристроях однаковий 6-значний код: {0}", "Prüfen Sie, ob beide Geräte denselben 6-stelligen Code anzeigen: {0}",
             "Verifica che entrambi i dispositivi mostrino lo stesso codice a 6 cifre: {0}", "Comprueba que ambos dispositivos muestran el mismo código de 6 dígitos: {0}", "Vérifiez que les deux appareils affichent le même code à 6 chiffres : {0}", "Verifique se ambos os dispositivos mostram o mesmo código de 6 dígitos: {0}",
             "تحقق من أن كلا الجهازين يعرضان نفس الرمز المكون من 6 أرقام: {0}", "जांचें कि दोनों डिवाइस एक ही 6 अंकों का कोड दिखा रहे हैं: {0}", "উভয় ডিভাইসে একই 6 সংখ্যার কোড দেখাচ্ছে কি না তা যাচাই করুন: {0}", "تصدیق کریں کہ دونوں آلات پر ایک ہی 6 ہندسوں کا کوڈ دکھائی دے رہا ہے: {0}", "请确认两台设备显示相同的 6 位代码：{0}")
        AddC("ExternalControlPersonal", "Связать это устройство", "Link this device", "Пов'язати цей пристрій", "Dieses Gerät verknüpfen",
             "Collega questo dispositivo", "Vincular este dispositivo", "Associer cet appareil", "Vincular este dispositivo",
             "ربط هذا الجهاز", "इस डिवाइस को लिंक करें", "এই ডিভাইসটি লিঙ্ক করুন", "اس آلے کو منسلک کریں", "关联此设备")
        AddC("ExternalControlPersonal", "Устройство {0} добавлено в ваши устройства.", "{0} was added to your devices.", "Пристрій {0} додано до ваших пристроїв.", "{0} wurde zu Ihren Geräten hinzugefügt.",
             "{0} è stato aggiunto ai tuoi dispositivi.", "{0} se añadió a tus dispositivos.", "{0} a été ajouté à vos appareils.", "{0} foi adicionado aos seus dispositivos.",
             "تمت إضافة {0} إلى أجهزتك.", "{0} को आपके डिवाइस में जोड़ा गया।", "{0} আপনার ডিভাইসে যোগ করা হয়েছে।", "{0} کو آپ کے آلات میں شامل کر دیا گیا۔", "{0} 已添加到你的设备。")
        AddC("ExternalControlPersonal", "Добавлено в ваши устройства: {0}.", "Added to your devices: {0}.", "Додано до ваших пристроїв: {0}.", "Zu Ihren Geräten hinzugefügt: {0}.",
             "Aggiunti ai tuoi dispositivi: {0}.", "Añadidos a tus dispositivos: {0}.", "Ajoutés à vos appareils : {0}.", "Adicionados aos seus dispositivos: {0}.",
             "تمت إضافتهم إلى أجهزتك: {0}.", "आपके डिवाइस में जोड़े गए: {0}।", "আপনার ডিভাইসে যোগ করা হয়েছে: {0}।", "آپ کے آلات میں شامل کیے گئے: {0}۔", "已添加到你的设备：{0}。")
        AddC("ExternalControlPersonal", "Программа {0} на этом устройстве присоединилась к вашим устройствам.", "{0} on this device joined your devices.", "Програма {0} на цьому пристрої приєдналася до ваших пристроїв.", "{0} auf diesem Gerät ist Ihren Geräten beigetreten.",
             "{0} su questo dispositivo si è unito ai tuoi dispositivi.", "{0} en este dispositivo se unió a tus dispositivos.", "{0} sur cet appareil a rejoint vos appareils.", "{0} neste dispositivo entrou nos seus dispositivos.",
             "انضم {0} على هذا الجهاز إلى أجهزتك.", "इस डिवाइस पर {0} आपके डिवाइस में शामिल हो गया।", "এই ডিভাইসে {0} আপনার ডিভাইসগুলোতে যুক্ত হয়েছে।", "اس آلے پر {0} آپ کے آلات میں شامل ہو گیا۔", "此设备上的 {0} 已加入你的设备。")
        AddC("ExternalControlPersonal", "Отменить", "Undo", "Скасувати", "Rückgängig",
             "Annulla", "Deshacer", "Annuler", "Desfazer",
             "تراجع", "पूर्ववत करें", "পূর্বাবস্থায় ফেরান", "کالعدم کریں", "撤销")
        AddC("ExternalControlPersonal", "Что открыто моим устройствам", "What is open to my devices", "Що відкрито моїм пристроям", "Was für meine Geräte geöffnet ist",
             "Cosa è aperto ai miei dispositivi", "Qué está abierto a mis dispositivos", "Ce qui est ouvert à mes appareils", "O que está aberto para meus dispositivos",
             "ما هو متاح لأجهزتي", "मेरे डिवाइस के लिए क्या खुला है", "আমার ডিভাইসগুলোর জন্য কী খোলা আছে", "میرے آلات کے لیے کیا کھلا ہے", "对我的设备开放的内容")
        AddC("ExternalControlPersonal", "Открытые диски и папки", "Offered drives and folders", "Відкриті диски й теки", "Freigegebene Laufwerke und Ordner",
             "Unità e cartelle condivise", "Unidades y carpetas abiertas", "Lecteurs et dossiers ouverts", "Unidades e pastas abertas",
             "الأقراص والمجلدات المفتوحة", "खुले ड्राइव और फ़ोल्डर", "খোলা ড্রাইভ ও ফোল্ডার", "کھلے ڈرائیوز اور فولڈرز", "已开放的驱动器和文件夹")
        AddC("ExternalControlPersonal", "Добавить диск", "Add drive", "Додати диск", "Laufwerk hinzufügen",
             "Aggiungi unità", "Añadir unidad", "Ajouter un lecteur", "Adicionar unidade",
             "إضافة قرص", "ड्राइव जोड़ें", "ড্রাইভ যোগ করুন", "ڈرائیو شامل کریں", "添加驱动器")
        AddC("ExternalControlPersonal", "Добавить папку", "Add folder", "Додати теку", "Ordner hinzufügen",
             "Aggiungi cartella", "Añadir carpeta", "Ajouter un dossier", "Adicionar pasta",
             "إضافة مجلد", "फ़ोल्डर जोड़ें", "ফোল্ডার যোগ করুন", "فولڈر شامل کریں", "添加文件夹")
        AddC("ExternalControlPersonal", "Переименовать", "Rename", "Перейменувати", "Umbenennen",
             "Rinomina", "Renombrar", "Renommer", "Renomear",
             "إعادة تسمية", "नाम बदलें", "নাম পরিবর্তন করুন", "نام تبدیل کریں", "重命名")
        AddC("ExternalControlPersonal", "Только чтение", "Read only", "Лише читання", "Schreibgeschützt",
             "Solo lettura", "Solo lectura", "Lecture seule", "Somente leitura",
             "للقراءة فقط", "केवल पढ़ने के लिए", "শুধুমাত্র পঠনযোগ্য", "صرف پڑھنے کے لیے", "只读")
        AddC("ExternalControlPersonal", "Добавить все диски", "Add all drives", "Додати всі диски", "Alle Laufwerke hinzufügen",
             "Aggiungi tutte le unità", "Añadir todas las unidades", "Ajouter tous les lecteurs", "Adicionar todas as unidades",
             "إضافة جميع الأقراص", "सभी ड्राइव जोड़ें", "সব ড্রাইভ যোগ করুন", "تمام ڈرائیوز شامل کریں", "添加所有驱动器")
        AddC("ExternalControlPersonal", "Снова показывать все диски", "Show all drives again", "Знову показувати всі диски", "Alle Laufwerke wieder anzeigen",
             "Mostra di nuovo tutte le unità", "Volver a mostrar todas las unidades", "Afficher à nouveau tous les lecteurs", "Mostrar todas as unidades novamente",
             "إظهار جميع الأقراص مجددا", "सभी ड्राइव फिर से दिखाएं", "আবার সব ড্রাইভ দেখান", "تمام ڈرائیوز دوبارہ دکھائیں", "重新显示所有驱动器")
        AddC("ExternalControlPersonal", "Снова показывать все хранилища", "Show all storages again", "Знову показувати всі сховища", "Alle Speicher wieder anzeigen",
             "Mostra di nuovo tutte le memorie", "Volver a mostrar todos los almacenamientos", "Afficher à nouveau tous les stockages", "Mostrar todos os armazenamentos novamente",
             "إظهار جميع مساحات التخزين مجددا", "सभी स्टोरेज फिर से दिखाएं", "আবার সব স্টোরেজ দেখান", "تمام اسٹوریجز دوبارہ دکھائیں", "重新显示所有存储")
        AddC("ExternalControlPersonal", "Подключён новый диск: {0}. Добавить его?", "New drive connected: {0}. Add it?", "Під'єднано новий диск: {0}. Додати його?", "Neues Laufwerk verbunden: {0}. Hinzufügen?",
             "Nuova unità collegata: {0}. Aggiungerla?", "Nueva unidad conectada: {0}. ¿Añadirla?", "Nouveau lecteur connecté : {0}. L'ajouter ?", "Nova unidade conectada: {0}. Adicionar?",
             "تم توصيل قرص جديد: {0}. هل تريد إضافته؟", "नया ड्राइव जुड़ा: {0}। क्या इसे जोड़ें?", "নতুন ড্রাইভ সংযুক্ত হয়েছে: {0}। এটি যোগ করবেন?", "نئی ڈرائیو منسلک ہوئی: {0}۔ کیا اسے شامل کریں؟", "已连接新驱动器：{0}。要添加它吗？")
        AddC("ExternalControlPersonal", "Вашим связанным устройствам ничего не открыто.", "Nothing is open to your linked devices.", "Вашим пов'язаним пристроям нічого не відкрито.", "Für Ihre verknüpften Geräte ist nichts geöffnet.",
             "Nulla è aperto ai tuoi dispositivi collegati.", "No hay nada abierto a tus dispositivos vinculados.", "Rien n'est ouvert à vos appareils associés.", "Nada está aberto para seus dispositivos vinculados.",
             "لا يوجد شيء مفتوح لأجهزتك المرتبطة.", "आपके लिंक किए गए डिवाइस के लिए कुछ भी खुला नहीं है।", "আপনার লিঙ্ক করা ডিভাইসগুলোর জন্য কিছুই খোলা নেই।", "آپ کے منسلک آلات کے لیے کچھ بھی کھلا نہیں ہے۔", "没有对你的已关联设备开放任何内容。")

        ' FMSWIN-1321 / FMSWIN-1379: the elevation warning, said by both programs.
        Add("Программа работает с правами администратора, поэтому команды с другого устройства отклоняются (кроме списка команд, версии и управления устройством без терминала). Перезапустите её без этих прав. Если контроль учётных записей Windows (UAC) выключен, сначала включите его и перезагрузите компьютер.",
            "This program runs with administrator rights, so commands from another device are refused (except the command list, the version and device control without a terminal). Restart it without those rights. If Windows User Account Control (UAC) is off, turn it on and restart the computer first.",
            "Програма працює з правами адміністратора, тому команди з іншого пристрою відхиляються (крім списку команд, версії та керування пристроєм без термінала). Перезапустіть її без цих прав. Якщо контроль облікових записів Windows (UAC) вимкнено, спочатку увімкніть його та перезавантажте комп'ютер.",
            "Dieses Programm läuft mit Administratorrechten, deshalb werden Befehle von einem anderen Gerät abgelehnt (außer der Befehlsliste, der Version und der Gerätesteuerung ohne Terminal). Starten Sie es ohne diese Rechte neu. Ist die Windows-Benutzerkontensteuerung (UAC) ausgeschaltet, schalten Sie sie zuerst ein und starten Sie den Computer neu.",
            "Questo programma è in esecuzione con i diritti di amministratore, quindi i comandi da un altro dispositivo vengono rifiutati (tranne l'elenco dei comandi, la versione e il controllo del dispositivo senza terminale). Riavvialo senza questi diritti. Se il controllo dell'account utente di Windows (UAC) è disattivato, prima attivalo e riavvia il computer.",
            "Este programa se ejecuta con derechos de administrador, por lo que se rechazan los comandos de otro dispositivo (excepto la lista de comandos, la versión y el control del dispositivo sin terminal). Reinícielo sin esos derechos. Si el Control de cuentas de usuario de Windows (UAC) está desactivado, actívelo primero y reinicie el equipo.",
            "Ce programme s'exécute avec les droits d'administrateur, les commandes d'un autre appareil sont donc refusées (sauf la liste des commandes, la version et le contrôle de l'appareil sans terminal). Redémarrez-le sans ces droits. Si le contrôle de compte d'utilisateur Windows (UAC) est désactivé, activez-le d'abord et redémarrez l'ordinateur.",
            "Este programa está sendo executado com direitos de administrador, por isso os comandos de outro dispositivo são recusados (exceto a lista de comandos, a versão e o controle do dispositivo sem terminal). Reinicie-o sem esses direitos. Se o Controle de Conta de Usuário do Windows (UAC) estiver desativado, ative-o primeiro e reinicie o computador.",
            "يعمل هذا البرنامج بصلاحيات المسؤول، لذلك تُرفض الأوامر الواردة من جهاز آخر (باستثناء قائمة الأوامر والإصدار والتحكم في الجهاز بدون طرفية). أعد تشغيله بدون هذه الصلاحيات. إذا كان التحكم في حساب المستخدم في Windows (UAC) متوقفًا، فشغّله أولًا وأعد تشغيل الكمبيوتر.",
            "यह प्रोग्राम व्यवस्थापक अधिकारों के साथ चल रहा है, इसलिए दूसरे डिवाइस से आए कमांड अस्वीकार किए जाते हैं (कमांड सूची, संस्करण और टर्मिनल के बिना डिवाइस नियंत्रण को छोड़कर)। इसे इन अधिकारों के बिना फिर से शुरू करें। यदि Windows उपयोगकर्ता खाता नियंत्रण (UAC) बंद है, तो पहले उसे चालू करें और कंप्यूटर को फिर से शुरू करें।",
            "এই প্রোগ্রামটি অ্যাডমিনিস্ট্রেটর অধিকার নিয়ে চলছে, তাই অন্য ডিভাইস থেকে আসা কমান্ড প্রত্যাখ্যান করা হয় (কমান্ডের তালিকা, সংস্করণ এবং টার্মিনাল ছাড়া ডিভাইস নিয়ন্ত্রণ বাদে)। এই অধিকার ছাড়া এটি আবার চালু করুন। Windows ব্যবহারকারী অ্যাকাউন্ট নিয়ন্ত্রণ (UAC) বন্ধ থাকলে আগে সেটি চালু করে কম্পিউটার রিস্টার্ট করুন।",
            "یہ پروگرام منتظم کے اختیارات کے ساتھ چل رہا ہے، اس لیے دوسرے آلے سے آنے والی کمانڈز مسترد کر دی جاتی ہیں (کمانڈز کی فہرست، ورژن اور ٹرمینل کے بغیر آلے کے کنٹرول کے علاوہ)۔ اسے ان اختیارات کے بغیر دوبارہ شروع کریں۔ اگر Windows کا یوزر اکاؤنٹ کنٹرول (UAC) بند ہے تو پہلے اسے آن کریں اور کمپیوٹر کو دوبارہ شروع کریں۔",
            "本程序正以管理员权限运行，因此会拒绝来自其他设备的命令（命令列表、版本和无终端的设备控制除外）。请在不带这些权限的情况下重新启动程序。如果 Windows 用户帐户控制（UAC）已关闭，请先开启它并重启计算机。")
    End Sub
End Class
#End If
