Option Strict On
' Columns: Russian key, en, uk, de, it, es, fr, pt, ar, hi, bn, ur, zh.
' Ticket FMSWIN-0376: the overview view of the Share Manager's main window - the background line, the component
' headings, one card per part (title, state line, buttons) and the warning lines with their one action.
Partial Public NotInheritable Class Localization
    Private Shared Sub AddOverviewStrings()
        ' --- the window's two views ---
        Add("Обзор",
            "Overview", "Огляд", "Übersicht", "Panoramica",
            "Resumen", "Vue d'ensemble", "Visão geral", "نظرة عامة",
            "अवलोकन", "সংক্ষিপ্ত বিবরণ", "جائزہ", "概览")
        Add("← Обзор",
            "← Overview", "← Огляд", "← Übersicht", "← Panoramica",
            "← Resumen", "← Vue d'ensemble", "← Visão geral", "→ نظرة عامة",
            "← अवलोकन", "← সংক্ষিপ্ত বিবরণ", "→ جائزہ", "← 概览")
        Add("Общий доступ к папкам",
            "Folder sharing", "Спільний доступ до папок", "Ordnerfreigabe", "Condivisione delle cartelle",
            "Uso compartido de carpetas", "Partage de dossiers", "Compartilhamento de pastas", "مشاركة المجلدات",
            "फ़ोल्डर साझाकरण", "ফোল্ডার শেয়ারিং", "فولڈر شیئرنگ", "文件夹共享")

        ' --- the background line ---
        Add("Работает в фоне: менеджер в трее",
            "Runs in the background: the manager in the tray", "Працює у фоні: менеджер у треї", "Läuft im Hintergrund: der Manager im Infobereich", "In esecuzione in background: il gestore nell'area di notifica",
            "Se ejecuta en segundo plano: el administrador en la bandeja", "Fonctionne en arrière-plan : le gestionnaire dans la zone de notification", "Executa em segundo plano: o gerenciador na bandeja", "يعمل في الخلفية: المدير في علبة النظام",
            "पृष्ठभूमि में चलता है: ट्रे में प्रबंधक", "পটভূমিতে চলে: ট্রেতে ম্যানেজার", "پس منظر میں چلتا ہے: ٹرے میں مینیجر", "在后台运行：托盘中的管理器")
        Add("Работает в фоне: служба Windows и менеджер в трее",
            "Runs in the background: the Windows service and the manager in the tray", "Працює у фоні: служба Windows і менеджер у треї", "Läuft im Hintergrund: der Windows-Dienst und der Manager im Infobereich", "In esecuzione in background: il servizio di Windows e il gestore nell'area di notifica",
            "Se ejecuta en segundo plano: el servicio de Windows y el administrador en la bandeja", "Fonctionne en arrière-plan : le service Windows et le gestionnaire dans la zone de notification", "Executa em segundo plano: o serviço do Windows e o gerenciador na bandeja", "يعمل في الخلفية: خدمة Windows والمدير في علبة النظام",
            "पृष्ठभूमि में चलता है: Windows सेवा और ट्रे में प्रबंधक", "পটভূমিতে চলে: Windows সার্ভিস ও ট্রেতে ম্যানেজার", "پس منظر میں چلتا ہے: Windows سروس اور ٹرے میں مینیجر", "在后台运行：Windows 服务和托盘中的管理器")
        Add("запуск при входе: вкл.",
            "start at sign-in: on", "запуск під час входу: увімк.", "Start bei Anmeldung: ein", "avvio all'accesso: attivo",
            "inicio al iniciar sesión: activado", "démarrage à l'ouverture de session : activé", "iniciar ao entrar: ligado", "التشغيل عند تسجيل الدخول: مفعّل",
            "साइन-इन पर शुरू: चालू", "সাইন-ইনে চালু: চালু", "سائن ان پر شروع: آن", "登录时启动：开")
        Add("запуск при входе: выкл.",
            "start at sign-in: off", "запуск під час входу: вимк.", "Start bei Anmeldung: aus", "avvio all'accesso: disattivato",
            "inicio al iniciar sesión: desactivado", "démarrage à l'ouverture de session : désactivé", "iniciar ao entrar: desligado", "التشغيل عند تسجيل الدخول: معطّل",
            "साइन-इन पर शुरू: बंद", "সাইন-ইনে চালু: বন্ধ", "سائن ان پر شروع: آف", "登录时启动：关")
        Add("Закрытие окон ничего не останавливает: общий доступ и трансляции работают в фоне, пока работает менеджер в трее или служба Windows. Операции по расписанию выполняются только пока запущен менеджер.",
            "Closing windows stops nothing: sharing and broadcasts run in the background while the manager in the tray or the Windows service runs. Scheduled operations run only while the manager is running.",
            "Закриття вікон нічого не зупиняє: спільний доступ і трансляції працюють у фоні, поки працює менеджер у треї або служба Windows. Операції за розкладом виконуються лише поки запущено менеджер.",
            "Das Schließen von Fenstern stoppt nichts: Freigabe und Übertragungen laufen im Hintergrund, solange der Manager im Infobereich oder der Windows-Dienst läuft. Geplante Vorgänge laufen nur, solange der Manager läuft.",
            "Chiudere le finestre non ferma nulla: la condivisione e le trasmissioni continuano in background finché è in esecuzione il gestore nell'area di notifica o il servizio di Windows. Le operazioni pianificate vengono eseguite solo mentre il gestore è in esecuzione.",
            "Cerrar ventanas no detiene nada: el uso compartido y las transmisiones siguen en segundo plano mientras funcione el administrador en la bandeja o el servicio de Windows. Las operaciones programadas se ejecutan solo mientras el administrador está en marcha.",
            "Fermer les fenêtres n'arrête rien : le partage et les diffusions continuent en arrière-plan tant que le gestionnaire de la zone de notification ou le service Windows fonctionne. Les opérations planifiées ne s'exécutent que pendant que le gestionnaire est lancé.",
            "Fechar janelas não interrompe nada: o compartilhamento e as transmissões continuam em segundo plano enquanto o gerenciador na bandeja ou o serviço do Windows estiver em execução. As operações agendadas são executadas apenas enquanto o gerenciador estiver aberto.",
            "إغلاق النوافذ لا يوقف شيئًا: تستمر المشاركة والبث في الخلفية ما دام المدير في علبة النظام أو خدمة Windows يعمل. لا تُنفَّذ العمليات المجدولة إلا أثناء تشغيل المدير.",
            "विंडो बंद करने से कुछ नहीं रुकता: जब तक ट्रे में प्रबंधक या Windows सेवा चल रही है, साझाकरण और प्रसारण पृष्ठभूमि में चलते रहते हैं। निर्धारित ऑपरेशन केवल तभी चलते हैं जब प्रबंधक चल रहा हो।",
            "উইন্ডো বন্ধ করলে কিছুই থামে না: ট্রেতে ম্যানেজার বা Windows সার্ভিস চলা পর্যন্ত শেয়ারিং ও সম্প্রচার পটভূমিতে চলতে থাকে। নির্ধারিত অপারেশন কেবল ম্যানেজার চালু থাকলেই চলে।",
            "ونڈوز بند کرنے سے کچھ نہیں رکتا: جب تک ٹرے میں مینیجر یا Windows سروس چل رہی ہے، شیئرنگ اور نشریات پس منظر میں چلتی رہتی ہیں۔ شیڈول شدہ آپریشن صرف اسی وقت چلتے ہیں جب مینیجر چل رہا ہو۔",
            "关闭窗口不会停止任何内容：只要托盘中的管理器或 Windows 服务在运行，共享和广播就会在后台继续。计划操作仅在管理器运行时执行。")

        ' --- the component headings ---
        Add("Общий доступ",
            "Sharing", "Спільний доступ", "Freigabe", "Condivisione",
            "Uso compartido", "Partage", "Compartilhamento", "المشاركة",
            "साझाकरण", "শেয়ারিং", "شیئرنگ", "共享")
        Add("Сервер обмена на этом ПК",
            "Exchange server on this PC", "Сервер обміну на цьому ПК", "Austauschserver auf diesem PC", "Server di scambio su questo PC",
            "Servidor de intercambio en este PC", "Serveur d'échange sur ce PC", "Servidor de troca neste PC", "خادم التبادل على هذا الكمبيوتر",
            "इस PC पर एक्सचेंज सर्वर", "এই পিসিতে এক্সচেঞ্জ সার্ভার", "اس PC پر ایکسچینج سرور", "此电脑上的交换服务器")

        ' --- SFTP folders card ---
        Add("Папки для телефона",
            "Folders for the phone", "Папки для телефону", "Ordner für das Telefon", "Cartelle per il telefono",
            "Carpetas para el teléfono", "Dossiers pour le téléphone", "Pastas para o celular", "مجلدات للهاتف",
            "फ़ोन के लिए फ़ोल्डर", "ফোনের জন্য ফোল্ডার", "فون کے لیے فولڈرز", "供手机使用的文件夹")
        Add("Папки для телефона (SFTP)",
            "Folders for the phone (SFTP)", "Папки для телефону (SFTP)", "Ordner für das Telefon (SFTP)", "Cartelle per il telefono (SFTP)",
            "Carpetas para el teléfono (SFTP)", "Dossiers pour le téléphone (SFTP)", "Pastas para o celular (SFTP)", "مجلدات للهاتف (SFTP)",
            "फ़ोन के लिए फ़ोल्डर (SFTP)", "ফোনের জন্য ফোল্ডার (SFTP)", "فون کے لیے فولڈرز (SFTP)", "供手机使用的文件夹 (SFTP)")
        Add("выключено",
            "off", "вимкнено", "aus", "disattivato",
            "desactivado", "désactivé", "desligado", "معطّل",
            "बंद", "বন্ধ", "بند", "已关闭")
        Add("Включить..",
            "Turn on..", "Увімкнути..", "Einschalten..", "Attiva..",
            "Activar..", "Activer..", "Ativar..", "تشغيل..",
            "चालू करें..", "চালু করুন..", "آن کریں..", "开启..")
        Add("работает · папок: {0} · порт {1}",
            "running · folders: {0} · port {1}", "працює · папок: {0} · порт {1}", "läuft · Ordner: {0} · Port {1}", "in esecuzione · cartelle: {0} · porta {1}",
            "en funcionamiento · carpetas: {0} · puerto {1}", "en marche · dossiers : {0} · port {1}", "em execução · pastas: {0} · porta {1}", "يعمل · المجلدات: {0} · المنفذ {1}",
            "चल रहा है · फ़ोल्डर: {0} · पोर्ट {1}", "চলছে · ফোল্ডার: {0} · পোর্ট {1}", "چل رہا ہے · فولڈرز: {0} · پورٹ {1}", "运行中 · 文件夹：{0} · 端口 {1}")
        Add("Папки..",
            "Folders..", "Папки..", "Ordner..", "Cartelle..",
            "Carpetas..", "Dossiers..", "Pastas..", "المجلدات..",
            "फ़ोल्डर..", "ফোল্ডার..", "فولڈرز..", "文件夹..")
        Add("остановлено · порт {0}",
            "stopped · port {0}", "зупинено · порт {0}", "angehalten · Port {0}", "fermato · porta {0}",
            "detenido · puerto {0}", "arrêté · port {0}", "parado · porta {0}", "متوقف · المنفذ {0}",
            "रुका हुआ · पोर्ट {0}", "থামানো · পোর্ট {0}", "رکا ہوا · پورٹ {0}", "已停止 · 端口 {0}")
        Add("остановлено",
            "stopped", "зупинено", "angehalten", "fermato",
            "detenido", "arrêté", "parado", "متوقف",
            "रुका हुआ", "থামানো", "رکا ہوا", "已停止")
        Add("не запущено",
            "not started", "не запущено", "nicht gestartet", "non avviato",
            "no iniciado", "non démarré", "não iniciado", "لم يبدأ",
            "शुरू नहीं हुआ", "চালু হয়নি", "شروع نہیں ہوا", "未启动")
        Add("Настройки сети..",
            "Network settings..", "Налаштування мережі..", "Netzwerkeinstellungen..", "Impostazioni di rete..",
            "Configuración de red..", "Paramètres réseau..", "Configurações de rede..", "إعدادات الشبكة..",
            "नेटवर्क सेटिंग्स..", "নেটওয়ার্ক সেটিংস..", "نیٹ ورک کی ترتیبات..", "网络设置..")
        Add("Открыть порт..",
            "Open the port..", "Відкрити порт..", "Port öffnen..", "Apri la porta..",
            "Abrir el puerto..", "Ouvrir le port..", "Abrir a porta..", "فتح المنفذ..",
            "पोर्ट खोलें..", "পোর্ট খুলুন..", "پورٹ کھولیں..", "打开端口..")

        ' --- exchange account card ---
        Add("не настроена",
            "not set up", "не налаштовано", "nicht eingerichtet", "non configurato",
            "no configurada", "non configuré", "não configurada", "غير مُعَدّ",
            "सेट नहीं है", "সেট করা হয়নি", "سیٹ نہیں ہے", "未设置")
        Add("подключено",
            "connected", "підключено", "verbunden", "connesso",
            "conectado", "connecté", "conectado", "متصل",
            "कनेक्ट है", "সংযুক্ত", "منسلک", "已连接")
        Add("подключение..",
            "connecting..", "підключення..", "Verbindung wird hergestellt..", "connessione in corso..",
            "conectando..", "connexion..", "conectando..", "جارٍ الاتصال..",
            "कनेक्ट हो रहा है..", "সংযোগ হচ্ছে..", "منسلک ہو رہا ہے..", "正在连接..")
        Add("нужно войти снова",
            "sign in again", "потрібно увійти знову", "erneut anmelden", "accedi di nuovo",
            "vuelva a iniciar sesión", "reconnectez-vous", "entre novamente", "سجّل الدخول مرة أخرى",
            "फिर से साइन इन करें", "আবার সাইন ইন করুন", "دوبارہ سائن ان کریں", "请重新登录")
        Add("сертификат сервера изменился",
            "the server certificate changed", "сертифікат сервера змінився", "das Serverzertifikat hat sich geändert", "il certificato del server è cambiato",
            "el certificado del servidor cambió", "le certificat du serveur a changé", "o certificado do servidor mudou", "تغيّرت شهادة الخادم",
            "सर्वर प्रमाणपत्र बदल गया", "সার্ভারের সার্টিফিকেট বদলে গেছে", "سرور کا سرٹیفکیٹ بدل گیا", "服务器证书已更改")
        Add("нужна новая версия программы",
            "a newer version of the program is needed", "потрібна новіша версія програми", "eine neuere Programmversion ist nötig", "serve una versione più recente del programma",
            "se necesita una versión más reciente del programa", "une version plus récente du programme est nécessaire", "é necessária uma versão mais recente do programa", "يلزم إصدار أحدث من البرنامج",
            "प्रोग्राम का नया संस्करण चाहिए", "প্রোগ্রামের নতুন সংস্করণ দরকার", "پروگرام کا نیا ورژن درکار ہے", "需要更新版本的程序")
        Add("ошибка подключения",
            "connection error", "помилка підключення", "Verbindungsfehler", "errore di connessione",
            "error de conexión", "erreur de connexion", "erro de conexão", "خطأ في الاتصال",
            "कनेक्शन त्रुटि", "সংযোগে ত্রুটি", "کنکشن کی خرابی", "连接错误")
        Add("не подключено",
            "not connected", "не підключено", "nicht verbunden", "non connesso",
            "no conectado", "non connecté", "não conectado", "غير متصل",
            "कनेक्ट नहीं है", "সংযুক্ত নয়", "منسلک نہیں", "未连接")
        Add("Учётная запись..",
            "Account..", "Обліковий запис..", "Konto..", "Account..",
            "Cuenta..", "Compte..", "Conta..", "الحساب..",
            "खाता..", "অ্যাকাউন্ট..", "اکاؤنٹ..", "账户..")

        ' --- live broadcast and StreamsPlayer broadcasts cards ---
        Add("идёт - {0}",
            "on air - {0}", "триває - {0}", "läuft - {0}", "in onda - {0}",
            "en emisión - {0}", "en direct - {0}", "no ar - {0}", "على الهواء - {0}",
            "प्रसारण जारी - {0}", "সম্প্রচার চলছে - {0}", "نشر جاری - {0}", "直播中 - {0}")
        Add("не идёт",
            "not on air", "не триває", "keine Übertragung", "non in onda",
            "sin emisión", "pas de diffusion", "fora do ar", "لا يوجد بث",
            "प्रसारण नहीं", "সম্প্রচার নেই", "نشر نہیں ہو رہا", "未在直播")
        Add("доступны",
            "available", "доступні", "verfügbar", "disponibili",
            "disponibles", "disponibles", "disponíveis", "متاحة",
            "उपलब्ध", "উপলব্ধ", "دستیاب", "可用")
        Add("доступны, пока работает общий доступ",
            "available while sharing runs", "доступні, поки працює спільний доступ", "verfügbar, solange die Freigabe läuft", "disponibili mentre la condivisione è attiva",
            "disponibles mientras el uso compartido funcione", "disponibles tant que le partage fonctionne", "disponíveis enquanto o compartilhamento estiver ativo", "متاحة ما دامت المشاركة تعمل",
            "साझाकरण चलने तक उपलब्ध", "শেয়ারিং চলা পর্যন্ত উপলব্ধ", "شیئرنگ چلنے تک دستیاب", "共享运行时可用")

        ' --- scheduled operations card ---
        Add("операций нет",
            "no operations", "операцій немає", "keine Vorgänge", "nessuna operazione",
            "no hay operaciones", "aucune opération", "nenhuma operação", "لا توجد عمليات",
            "कोई ऑपरेशन नहीं", "কোনো অপারেশন নেই", "کوئی آپریشن نہیں", "没有操作")
        Add("операций: {0} · расписание приостановлено",
            "operations: {0} · schedule paused", "операцій: {0} · розклад призупинено", "Vorgänge: {0} · Zeitplan pausiert", "operazioni: {0} · pianificazione sospesa",
            "operaciones: {0} · programación en pausa", "opérations : {0} · planification suspendue", "operações: {0} · agenda pausada", "العمليات: {0} · الجدولة متوقفة مؤقتًا",
            "ऑपरेशन: {0} · शेड्यूल रोका गया", "অপারেশন: {0} · সময়সূচি বিরতিতে", "آپریشنز: {0} · شیڈول موقوف", "操作：{0} · 计划已暂停")
        Add("операций: {0} · следующая: {1}",
            "operations: {0} · next: {1}", "операцій: {0} · наступна: {1}", "Vorgänge: {0} · nächster: {1}", "operazioni: {0} · prossima: {1}",
            "operaciones: {0} · próxima: {1}", "opérations : {0} · prochaine : {1}", "operações: {0} · próxima: {1}", "العمليات: {0} · التالية: {1}",
            "ऑपरेशन: {0} · अगला: {1}", "অপারেশন: {0} · পরবর্তী: {1}", "آپریشنز: {0} · اگلا: {1}", "操作：{0} · 下一次：{1}")
        Add("операций: {0} · ни одна не включена",
            "operations: {0} · none is switched on", "операцій: {0} · жодна не ввімкнена", "Vorgänge: {0} · keiner ist eingeschaltet", "operazioni: {0} · nessuna è attiva",
            "operaciones: {0} · ninguna está activada", "opérations : {0} · aucune n'est activée", "operações: {0} · nenhuma está ativada", "العمليات: {0} · لا توجد عملية مفعّلة",
            "ऑपरेशन: {0} · कोई चालू नहीं", "অপারেশন: {0} · কোনোটি চালু নেই", "آپریشنز: {0} · کوئی آن نہیں", "操作：{0} · 均未开启")
        Add("Возобновить",
            "Resume", "Відновити", "Fortsetzen", "Riprendi",
            "Reanudar", "Reprendre", "Retomar", "استئناف",
            "फिर से शुरू करें", "আবার চালু করুন", "دوبارہ شروع کریں", "恢复")
        Add("Операции выполняются, только пока менеджер запущен. Запуск при входе в Windows выключен.",
            "Operations run only while the manager is running. Start at Windows sign-in is off.",
            "Операції виконуються, лише поки менеджер запущено. Запуск під час входу в Windows вимкнено.",
            "Vorgänge laufen nur, solange der Manager läuft. Der Start bei der Windows-Anmeldung ist aus.",
            "Le operazioni vengono eseguite solo mentre il gestore è in esecuzione. L'avvio all'accesso a Windows è disattivato.",
            "Las operaciones se ejecutan solo mientras el administrador está en marcha. El inicio al iniciar sesión en Windows está desactivado.",
            "Les opérations ne s'exécutent que pendant que le gestionnaire est lancé. Le démarrage à l'ouverture de session Windows est désactivé.",
            "As operações são executadas apenas enquanto o gerenciador estiver aberto. Iniciar ao entrar no Windows está desligado.",
            "لا تُنفَّذ العمليات إلا أثناء تشغيل المدير. التشغيل عند تسجيل الدخول إلى Windows معطّل.",
            "ऑपरेशन केवल तभी चलते हैं जब प्रबंधक चल रहा हो। Windows साइन-इन पर शुरू होना बंद है।",
            "অপারেশন কেবল ম্যানেজার চালু থাকলেই চলে। Windows সাইন-ইনে চালু হওয়া বন্ধ আছে।",
            "آپریشن صرف اسی وقت چلتے ہیں جب مینیجر چل رہا ہو۔ Windows سائن ان پر شروع ہونا بند ہے۔",
            "操作仅在管理器运行时执行。登录 Windows 时启动已关闭。")
        Add("Включить запуск при входе",
            "Turn on start at sign-in", "Увімкнути запуск під час входу", "Start bei Anmeldung einschalten", "Attiva l'avvio all'accesso",
            "Activar el inicio al iniciar sesión", "Activer le démarrage à l'ouverture de session", "Ativar iniciar ao entrar", "تفعيل التشغيل عند تسجيل الدخول",
            "साइन-इन पर शुरू करना चालू करें", "সাইন-ইনে চালু হওয়া চালু করুন", "سائن ان پر شروع ہونا آن کریں", "开启登录时启动")
        Add("«{0}»: последний запуск не выполнен - {1}.",
            "«{0}»: the last run did not complete - {1}.", "«{0}»: останній запуск не виконано - {1}.", "«{0}»: Die letzte Ausführung wurde nicht abgeschlossen - {1}.", "«{0}»: l'ultima esecuzione non è stata completata - {1}.",
            "«{0}»: la última ejecución no se completó - {1}.", "« {0} » : la dernière exécution n'a pas abouti - {1}.", "«{0}»: a última execução não foi concluída - {1}.", "«{0}»: لم يكتمل آخر تشغيل - {1}.",
            "«{0}»: पिछला रन पूरा नहीं हुआ - {1}।", "«{0}»: শেষ রান সম্পূর্ণ হয়নি - {1}।", "«{0}»: پچھلا رن مکمل نہیں ہوا - {1}۔", "「{0}」：上次运行未完成 - {1}。")
        Add("«{0}»: последний запуск не выполнен.",
            "«{0}»: the last run did not complete.", "«{0}»: останній запуск не виконано.", "«{0}»: Die letzte Ausführung wurde nicht abgeschlossen.", "«{0}»: l'ultima esecuzione non è stata completata.",
            "«{0}»: la última ejecución no se completó.", "« {0} » : la dernière exécution n'a pas abouti.", "«{0}»: a última execução não foi concluída.", "«{0}»: لم يكتمل آخر تشغيل.",
            "«{0}»: पिछला रन पूरा नहीं हुआ।", "«{0}»: শেষ রান সম্পূর্ণ হয়নি।", "«{0}»: پچھلا رن مکمل نہیں ہوا۔", "「{0}」：上次运行未完成。")

        ' --- local exchange server card ---
        Add("работает",
            "running", "працює", "läuft", "in esecuzione",
            "en funcionamiento", "en marche", "em execução", "يعمل",
            "चल रहा है", "চলছে", "چل رہا ہے", "运行中")
        Add("работает как служба",
            "running as a service", "працює як служба", "läuft als Dienst", "in esecuzione come servizio",
            "en funcionamiento como servicio", "en marche comme service", "em execução como serviço", "يعمل كخدمة",
            "सेवा के रूप में चल रहा है", "সার্ভিস হিসেবে চলছে", "سروس کے طور پر چل رہا ہے", "作为服务运行中")
        Add("остановлен",
            "stopped", "зупинений", "angehalten", "arrestato",
            "parado", "arrêté", "interrompido", "موقوف",
            "बंद है", "বন্ধ আছে", "بند ہے", "已停止运行")
        Add("служба остановлена",
            "the service is stopped", "службу зупинено", "der Dienst ist angehalten", "il servizio è fermo",
            "el servicio está detenido", "le service est arrêté", "o serviço está parado", "الخدمة متوقفة",
            "सेवा रुकी हुई है", "সার্ভিস বন্ধ আছে", "سروس رکی ہوئی ہے", "服务已停止")
        Add("Настройки сервера..",
            "Server settings..", "Налаштування сервера..", "Servereinstellungen..", "Impostazioni del server..",
            "Configuración del servidor..", "Paramètres du serveur..", "Configurações do servidor..", "إعدادات الخادم..",
            "सर्वर सेटिंग्स..", "সার্ভার সেটিংস..", "سرور کی ترتیبات..", "服务器设置..")
        Add("состояние не прочитано",
            "state not read", "стан не прочитано", "Zustand nicht gelesen", "stato non letto",
            "estado no leído", "état non lu", "estado não lido", "لم تُقرأ الحالة",
            "स्थिति पढ़ी नहीं गई", "অবস্থা পড়া হয়নি", "حالت نہیں پڑھی گئی", "未读取状态")
    End Sub
End Class
