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
        Add("Пока ни одно устройство вашего аккаунта не принимает команды. На том устройстве откройте внешнее управление и включите приём команд.", "No device of your account accepts commands yet. On that device open External control and turn on listening.", "Поки жоден пристрій вашого акаунту не приймає команди. На тому пристрої відкрийте зовнішнє керування й увімкніть приймання команд.", "Noch kein Gerät Ihres Kontos akzeptiert Befehle. Öffnen Sie auf dem Gerät die externe Steuerung und aktivieren Sie den Empfang.",
            "Nessun dispositivo del tuo account accetta ancora comandi. Apri il controllo esterno su quel dispositivo e attiva la ricezione.", "Todavía ningún dispositivo de tu cuenta acepta comandos. Abre el control externo en ese dispositivo y activa la recepción.", "Aucun appareil de votre compte n’accepte encore de commandes. Ouvrez le contrôle externe sur cet appareil et activez la réception.", "Nenhum dispositivo da sua conta aceita comandos ainda. Abra o controle externo nele e ative o recebimento.",
            "لا يقبل أي جهاز في حسابك الأوامر بعد. افتح التحكم الخارجي على ذلك الجهاز وفعّل استقبال الأوامر.", "आपके खाते का कोई डिवाइस अभी कमांड स्वीकार नहीं करता। उस डिवाइस पर बाहरी नियंत्रण खोलें और कमांड स्वीकार करना चालू करें।", "আপনার অ্যাকাউন্টের কোনো ডিভাইস এখনও কমান্ড গ্রহণ করে না। সেই ডিভাইসে বাহ্যিক নিয়ন্ত্রণ খুলুন এবং কমান্ড গ্রহণ চালু করুন।", "آپ کے اکاؤنٹ کا کوئی آلہ ابھی کمانڈز قبول نہیں کرتا۔ اس آلے پر بیرونی کنٹرول کھولیں اور کمانڈز وصول کرنا فعال کریں۔", "您的账户中还没有设备接受命令。请在该设备上打开外部控制并开启接收命令。")
        Add("Команды", "Commands", "Команди", "Befehle",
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
    End Sub
End Class
#End If
