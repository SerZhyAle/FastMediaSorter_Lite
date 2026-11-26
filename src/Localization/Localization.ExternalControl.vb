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
' The English and Ukrainian cells never use the typographic double quote; the apostrophe of the catalog is the plain one.
Partial Public NotInheritable Class Localization
    Private Shared Sub AddExternalControlStrings()
        Add("Внешнее управление", "External control", "Зовнішнє керування", "Externe Steuerung",
            "Controllo esterno", "Control externo", "Contrôle externe", "Controle externo",
            "التحكم الخارجي", "बाहरी नियंत्रण", "বাহ্যিক নিয়ন্ত্রণ", "بیرونی کنٹرول", "外部控制")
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
        Add("Не в сети с {0}", "Offline since {0}", "Не в мережі з {0}", "Offline seit {0}",
            "Offline dal {0}", "Sin conexión desde {0}", "Hors ligne depuis {0}", "Offline desde {0}",
            "غير متصل منذ {0}", "{0} से ऑफ़लाइन", "{0} থেকে অফলাইন", "{0} سے آف لائن", "自 {0} 起离线")
        Add("Разрешить это устройство", "Allow this device", "Дозволити цей пристрій", "Dieses Gerät erlauben",
            "Consenti questo dispositivo", "Permitir este dispositivo", "Autoriser cet appareil", "Permitir este dispositivo",
            "السماح بهذا الجهاز", "इस डिवाइस को अनुमति दें", "এই ডিভাইসকে অনুমতি দিন", "اس آلے کو اجازت دیں", "允许此设备")
        Add("Команды, которые читают ваши данные", "Commands that read your data", "Команди, що читають ваші дані", "Befehle, die Ihre Daten lesen",
            "Comandi che leggono i tuoi dati", "Comandos que leen tus datos", "Commandes qui lisent vos données", "Comandos que leem seus dados",
            "أوامر تقرأ بياناتك", "कमांड जो आपका डेटा पढ़ते हैं", "যেসব কমান্ড আপনার ডেটা পড়ে", "وہ کمانڈز جو آپ کا ڈیٹا پڑھتی ہیں", "读取您数据的命令")
        Add("Команды, которые изменяют ваши данные", "Commands that change your data", "Команди, що змінюють ваші дані", "Befehle, die Ihre Daten ändern",
            "Comandi che modificano i tuoi dati", "Comandos que cambian tus datos", "Commandes qui modifient vos données", "Comandos que alteram seus dados",
            "أوامر تغيّر بياناتك", "कमांड जो आपका डेटा बदलते हैं", "যেসব কমান্ড আপনার ডেটা বদলায়", "وہ کمانڈز جو آپ کا ڈیٹا بدلتی ہیں", "更改您数据的命令")
        Add("Команды, которые отправляют ваши данные с этого устройства", "Commands that send your data off this device", "Команди, що надсилають ваші дані з цього пристрою", "Befehle, die Ihre Daten von diesem Gerät senden",
            "Comandi che inviano i tuoi dati fuori da questo dispositivo", "Comandos que envían tus datos fuera de este dispositivo", "Commandes qui envoient vos données hors de cet appareil", "Comandos que enviam seus dados para fora deste dispositivo",
            "أوامر ترسل بياناتك خارج هذا الجهاز", "कमांड जो आपका डेटा इस डिवाइस से बाहर भेजते हैं", "যেসব কমান্ড আপনার ডেটা এই ডিভাইসের বাইরে পাঠায়", "وہ کمانڈز جو آپ کا ڈیٹا اس آلے سے باہر بھیجتی ہیں", "将您的数据发送到此设备之外的命令")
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

        ' The outcome words of a log line (WINDOW.md section 6, "The outcome words"): lower case, the log's own tokens as their meaning.
        ' `timeout` is the controller's word (C3) and is not here.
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
    End Sub
End Class
#End If
