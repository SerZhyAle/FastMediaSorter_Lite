Option Strict On
' Columns: Russian key, en, uk, de, it, es, fr, pt, ar, hi, bn, ur, zh.
' Ticket FMSWIN-0379 P1: the task list and the "is everything working" checks of the Share Manager
' (Core/DiagnosticsModel.vb) - verdict words, task captions, check titles and the reasons in words.
' Keys that already exist (action captions, "Учётная запись обмена не настроена.", the FileDO and
' last-run sentences of the scheduled operations) are reused by the model, not added again.
Partial Public NotInheritable Class Localization
    Private Shared Sub AddDiagnosticsStrings()
        ' --- the three verdicts ---
        Add("Работает",
            "Works", "Працює", "Funktioniert", "Funziona",
            "Funciona", "Fonctionne", "Funciona", "يعمل",
            "काम कर रहा है", "কাজ করছে", "کام کر رہا ہے", "正常")
        Add("Не работает",
            "Does not work", "Не працює", "Funktioniert nicht", "Non funziona",
            "No funciona", "Ne fonctionne pas", "Não funciona", "لا يعمل",
            "काम नहीं कर रहा", "কাজ করছে না", "کام نہیں کر رہا", "异常")
        Add("Не удалось проверить",
            "Could not check", "Не вдалося перевірити", "Nicht prüfbar", "Impossibile verificare",
            "No se pudo comprobar", "Vérification impossible", "Não foi possível verificar", "تعذّر الفحص",
            "जाँच नहीं हो सकी", "যাচাই করা যায়নি", "جانچ نہیں ہو سکی", "无法检查")
        Add("Работа в фоне",
            "Background operation", "Робота у фоні", "Betrieb im Hintergrund", "Esecuzione in background",
            "Funcionamiento en segundo plano", "Fonctionnement en arrière-plan", "Funcionamento em segundo plano", "العمل في الخلفية",
            "पृष्ठभूमि में संचालन", "পটভূমিতে কাজ", "پس منظر میں کام", "后台运行")

        ' --- the task list ---
        Add("Открыть папку на телефоне",
            "Open a folder on the phone", "Відкрити папку на телефоні", "Ordner auf dem Telefon öffnen", "Apri una cartella sul telefono",
            "Abrir una carpeta en el teléfono", "Ouvrir un dossier sur le téléphone", "Abrir uma pasta no celular", "فتح مجلد على الهاتف",
            "फ़ोन पर फ़ोल्डर खोलें", "ফোনে একটি ফোল্ডার খুলুন", "فون پر فولڈر کھولیں", "在手机上打开文件夹")
        Add("Регулярно копировать, переносить или архивировать папку",
            "Copy, move or archive a folder on a schedule", "Регулярно копіювати, переносити або архівувати папку", "Einen Ordner regelmäßig kopieren, verschieben oder archivieren", "Copia, sposta o archivia una cartella regolarmente",
            "Copiar, mover o archivar una carpeta con regularidad", "Copier, déplacer ou archiver un dossier régulièrement", "Copiar, mover ou arquivar uma pasta regularmente", "نسخ مجلد أو نقله أو أرشفته بانتظام",
            "किसी फ़ोल्डर को नियमित रूप से कॉपी, स्थानांतरित या संग्रहित करें", "নিয়মিত একটি ফোল্ডার কপি, সরানো বা আর্কাইভ করুন", "فولڈر کو باقاعدگی سے کاپی، منتقل یا آرکائیو کریں", "定期复制、移动或归档文件夹")
        Add("Подключить этот ПК к серверу обмена",
            "Connect this PC to an exchange server", "Підключити цей ПК до сервера обміну", "Diesen PC mit einem Austauschserver verbinden", "Collega questo PC a un server di scambio",
            "Conectar este PC a un servidor de intercambio", "Connecter ce PC à un serveur d'échange", "Conectar este PC a um servidor de troca", "ربط هذا الكمبيوتر بخادم تبادل",
            "इस PC को एक्सचेंज सर्वर से कनेक्ट करें", "এই পিসিকে এক্সচেঞ্জ সার্ভারের সাথে সংযুক্ত করুন", "اس PC کو ایکسچینج سرور سے جوڑیں", "将此电脑连接到交换服务器")
        Add("Настроить свой сервер обмена",
            "Set up your own exchange server", "Налаштувати власний сервер обміну", "Einen eigenen Austauschserver einrichten", "Configura un tuo server di scambio",
            "Configurar un servidor de intercambio propio", "Configurer son propre serveur d'échange", "Configurar o seu próprio servidor de troca", "إعداد خادم تبادل خاص بك",
            "अपना एक्सचेंज सर्वर सेट करें", "নিজের এক্সচেঞ্জ সার্ভার সেট আপ করুন", "اپنا ایکسچینج سرور سیٹ اپ کریں", "设置自己的交换服务器")
        Add("Транслировать экран или звук",
            "Broadcast the screen or sound", "Транслювати екран або звук", "Bildschirm oder Ton übertragen", "Trasmetti lo schermo o l'audio",
            "Transmitir la pantalla o el sonido", "Diffuser l'écran ou le son", "Transmitir a tela ou o som", "بث الشاشة أو الصوت",
            "स्क्रीन या ध्वनि प्रसारित करें", "স্ক্রিন বা শব্দ সম্প্রচার করুন", "اسکرین یا آواز نشر کریں", "广播屏幕或声音")
        Add("Пройти первоначальную настройку заново",
            "Run the first-time setup again", "Пройти початкове налаштування знову", "Die Ersteinrichtung erneut durchlaufen", "Ripeti la configurazione iniziale",
            "Repetir la configuración inicial", "Refaire la configuration initiale", "Refazer a configuração inicial", "إعادة الإعداد الأولي",
            "प्रारंभिक सेटअप फिर से करें", "প্রাথমিক সেটআপ আবার করুন", "ابتدائی سیٹ اپ دوبارہ کریں", "重新进行初始设置")
        Add("С телефона не подключается",
            "The phone cannot connect", "З телефона не підключається", "Das Telefon kann keine Verbindung herstellen", "Il telefono non riesce a connettersi",
            "El teléfono no se conecta", "Le téléphone ne se connecte pas", "O celular não conecta", "الهاتف لا يتصل",
            "फ़ोन से कनेक्ट नहीं हो रहा", "ফোন থেকে সংযোগ হচ্ছে না", "فون سے کنکشن نہیں بن رہا", "手机连接不上")

        ' --- the own-button connect-back check ---
        Add("Доступ к серверу из интернета",
            "Server access from the internet", "Доступ до сервера з інтернету", "Zugriff auf den Server aus dem Internet", "Accesso al server da Internet",
            "Acceso al servidor desde internet", "Accès au serveur depuis Internet", "Acesso ao servidor pela internet", "الوصول إلى الخادم من الإنترنت",
            "इंटरनेट से सर्वर तक पहुँच", "ইন্টারনেট থেকে সার্ভারে অ্যাক্সেস", "انٹرنیٹ سے سرور تک رسائی", "从互联网访问服务器")
        Add("Сервер виден из интернета.",
            "The server is visible from the internet.", "Сервер видно з інтернету.", "Der Server ist aus dem Internet erreichbar.", "Il server è raggiungibile da Internet.",
            "El servidor es visible desde internet.", "Le serveur est visible depuis Internet.", "O servidor está visível pela internet.", "الخادم مرئي من الإنترنت.",
            "सर्वर इंटरनेट से दिखाई देता है।", "সার্ভার ইন্টারনেট থেকে দেখা যাচ্ছে।", "سرور انٹرنیٹ سے نظر آتا ہے۔", "服务器可从互联网访问。")
        Add("Из интернета сервер не виден: проверьте проброс порта на роутере.",
            "The server is not visible from the internet: check the port forwarding on the router.", "З інтернету сервер не видно: перевірте проброс порту на роутері.", "Der Server ist aus dem Internet nicht erreichbar: Prüfen Sie die Portweiterleitung im Router.", "Il server non è raggiungibile da Internet: controlla l'inoltro della porta sul router.",
            "El servidor no es visible desde internet: revisa la redirección de puertos del router.", "Le serveur n'est pas visible depuis Internet : vérifiez la redirection de port du routeur.", "O servidor não está visível pela internet: verifique o encaminhamento de portas no roteador.", "الخادم غير مرئي من الإنترنت: تحقق من إعادة توجيه المنفذ في الراوتر.",
            "सर्वर इंटरनेट से दिखाई नहीं देता: राउटर पर पोर्ट फ़ॉरवर्डिंग जाँचें।", "সার্ভার ইন্টারনেট থেকে দেখা যাচ্ছে না: রাউটারে পোর্ট ফরওয়ার্ডিং পরীক্ষা করুন।", "سرور انٹرنیٹ سے نظر نہیں آتا: راؤٹر پر پورٹ فارورڈنگ چیک کریں۔", "服务器无法从互联网访问：请检查路由器上的端口转发。")
        Add("Не удалось проверить доступ из интернета.",
            "Could not check access from the internet.", "Не вдалося перевірити доступ з інтернету.", "Der Zugriff aus dem Internet konnte nicht geprüft werden.", "Impossibile verificare l'accesso da Internet.",
            "No se pudo comprobar el acceso desde internet.", "Impossible de vérifier l'accès depuis Internet.", "Não foi possível verificar o acesso pela internet.", "تعذّر فحص الوصول من الإنترنت.",
            "इंटरनेट से पहुँच की जाँच नहीं हो सकी।", "ইন্টারনেট থেকে অ্যাক্সেস যাচাই করা যায়নি।", "انٹرنیٹ سے رسائی کی جانچ نہیں ہو سکی۔", "无法检查从互联网的访问。")

        ' --- background: start at sign-in ---
        Add("Запуск менеджера при входе в Windows",
            "Manager starts at Windows sign-in", "Запуск менеджера під час входу в Windows", "Manager startet bei der Windows-Anmeldung", "Il gestore si avvia all'accesso a Windows",
            "El administrador se inicia al iniciar sesión en Windows", "Le gestionnaire démarre à l'ouverture de session Windows", "O gerenciador inicia ao entrar no Windows", "تشغيل المدير عند تسجيل الدخول إلى Windows",
            "Windows साइन-इन पर प्रबंधक का शुरू होना", "Windows সাইন-ইনে ম্যানেজার চালু হওয়া", "Windows سائن ان پر مینیجر کا شروع ہونا", "登录 Windows 时启动管理器")
        Add("Не удалось прочитать, включён ли запуск при входе.",
            "Could not read whether start at sign-in is on.", "Не вдалося прочитати, чи ввімкнено запуск під час входу.", "Es konnte nicht gelesen werden, ob der Start bei der Anmeldung eingeschaltet ist.", "Impossibile leggere se l'avvio all'accesso è attivo.",
            "No se pudo leer si el inicio al iniciar sesión está activado.", "Impossible de lire si le démarrage à l'ouverture de session est activé.", "Não foi possível ler se iniciar ao entrar está ativado.", "تعذّرت قراءة ما إذا كان التشغيل عند تسجيل الدخول مفعّلًا.",
            "यह पढ़ा नहीं जा सका कि साइन-इन पर शुरू होना चालू है या नहीं।", "সাইন-ইনে চালু হওয়া চালু আছে কি না তা পড়া যায়নি।", "یہ پڑھا نہیں جا سکا کہ سائن ان پر شروع ہونا آن ہے یا نہیں۔", "无法读取是否已开启登录时启动。")
        Add("Менеджер запускается при входе в Windows.",
            "The manager starts when you sign in to Windows.", "Менеджер запускається під час входу в Windows.", "Der Manager startet bei der Windows-Anmeldung.", "Il gestore si avvia quando accedi a Windows.",
            "El administrador se inicia al iniciar sesión en Windows.", "Le gestionnaire démarre à l'ouverture de session Windows.", "O gerenciador inicia quando você entra no Windows.", "يبدأ المدير عند تسجيل الدخول إلى Windows.",
            "Windows में साइन इन करने पर प्रबंधक शुरू होता है।", "Windows-এ সাইন ইন করলে ম্যানেজার চালু হয়।", "Windows میں سائن ان کرنے پر مینیجر شروع ہوتا ہے۔", "登录 Windows 时管理器会启动。")
        Add("Не удалось прочитать список операций по расписанию, поэтому неизвестно, нужен ли запуск при входе.",
            "Could not read the list of scheduled operations, so it is unknown whether start at sign-in is needed.",
            "Не вдалося прочитати список операцій за розкладом, тому невідомо, чи потрібен запуск під час входу.",
            "Die Liste der geplanten Vorgänge konnte nicht gelesen werden, daher ist unbekannt, ob der Start bei der Anmeldung nötig ist.",
            "Impossibile leggere l'elenco delle operazioni pianificate, quindi non si sa se serva l'avvio all'accesso.",
            "No se pudo leer la lista de operaciones programadas, así que se desconoce si hace falta el inicio al iniciar sesión.",
            "Impossible de lire la liste des opérations planifiées : on ignore si le démarrage à l'ouverture de session est nécessaire.",
            "Não foi possível ler a lista de operações agendadas, então não se sabe se iniciar ao entrar é necessário.",
            "تعذّرت قراءة قائمة العمليات المجدولة، لذا لا يُعرف هل التشغيل عند تسجيل الدخول لازم.",
            "निर्धारित ऑपरेशनों की सूची पढ़ी नहीं जा सकी, इसलिए पता नहीं कि साइन-इन पर शुरू होना ज़रूरी है या नहीं।",
            "নির্ধারিত অপারেশনের তালিকা পড়া যায়নি, তাই সাইন-ইনে চালু হওয়া দরকার কি না জানা নেই।",
            "شیڈول شدہ آپریشنز کی فہرست پڑھی نہیں جا سکی، اس لیے معلوم نہیں کہ سائن ان پر شروع ہونا ضروری ہے یا نہیں۔",
            "无法读取计划操作列表，因此不清楚是否需要登录时启动。")
        Add("Запуск при входе выключен, а операций по расписанию: {0}. Они выполняются, только пока менеджер запущен.",
            "Start at sign-in is off, and there are {0} scheduled operations. They run only while the manager is running.",
            "Запуск під час входу вимкнено, а операцій за розкладом: {0}. Вони виконуються, лише поки менеджер запущено.",
            "Der Start bei der Anmeldung ist aus, es gibt aber {0} geplante Vorgänge. Sie laufen nur, solange der Manager läuft.",
            "L'avvio all'accesso è disattivato, ma ci sono {0} operazioni pianificate. Vengono eseguite solo mentre il gestore è in esecuzione.",
            "El inicio al iniciar sesión está desactivado y hay {0} operaciones programadas. Se ejecutan solo mientras el administrador está en marcha.",
            "Le démarrage à l'ouverture de session est désactivé alors qu'il y a {0} opérations planifiées. Elles ne s'exécutent que pendant que le gestionnaire est lancé.",
            "Iniciar ao entrar está desligado, mas há {0} operações agendadas. Elas são executadas apenas enquanto o gerenciador estiver aberto.",
            "التشغيل عند تسجيل الدخول معطّل، بينما عدد العمليات المجدولة: {0}. لا تُنفَّذ إلا أثناء تشغيل المدير.",
            "साइन-इन पर शुरू होना बंद है, जबकि निर्धारित ऑपरेशन {0} हैं। वे केवल तभी चलते हैं जब प्रबंधक चल रहा हो।",
            "সাইন-ইনে চালু হওয়া বন্ধ, অথচ নির্ধারিত অপারেশন আছে {0}টি। সেগুলো কেবল ম্যানেজার চালু থাকলেই চলে।",
            "سائن ان پر شروع ہونا بند ہے، جبکہ شیڈول شدہ آپریشنز {0} ہیں۔ یہ صرف اسی وقت چلتے ہیں جب مینیجر چل رہا ہو۔",
            "登录时启动已关闭，而计划操作有 {0} 个。它们仅在管理器运行时执行。")
        Add("Запуск при входе выключен. Операций по расписанию, которым он нужен, нет.",
            "Start at sign-in is off. No scheduled operations need it.", "Запуск під час входу вимкнено. Операцій за розкладом, яким він потрібен, немає.", "Der Start bei der Anmeldung ist aus. Kein geplanter Vorgang braucht ihn.", "L'avvio all'accesso è disattivato. Nessuna operazione pianificata ne ha bisogno.",
            "El inicio al iniciar sesión está desactivado. Ninguna operación programada lo necesita.", "Le démarrage à l'ouverture de session est désactivé. Aucune opération planifiée n'en a besoin.", "Iniciar ao entrar está desligado. Nenhuma operação agendada precisa dele.", "التشغيل عند تسجيل الدخول معطّل. لا توجد عمليات مجدولة تحتاج إليه.",
            "साइन-इन पर शुरू होना बंद है। किसी निर्धारित ऑपरेशन को इसकी ज़रूरत नहीं है।", "সাইন-ইনে চালু হওয়া বন্ধ। কোনো নির্ধারিত অপারেশনের এটি দরকার নেই।", "سائن ان پر شروع ہونا بند ہے۔ کسی شیڈول شدہ آپریشن کو اس کی ضرورت نہیں۔", "登录时启动已关闭。没有计划操作需要它。")

        ' --- folders for the phone: server features, the sharing service ---
        Add("Функции сервера общего доступа",
            "Sharing server features", "Функції сервера спільного доступу", "Serverfunktionen der Freigabe", "Funzioni server della condivisione",
            "Funciones de servidor del uso compartido", "Fonctions serveur du partage", "Funções de servidor do compartilhamento", "وظائف خادم المشاركة",
            "साझाकरण की सर्वर सुविधाएँ", "শেয়ারিংয়ের সার্ভার বৈশিষ্ট্য", "شیئرنگ کی سرور خصوصیات", "共享服务器功能")
        Add("Служба общего доступа",
            "Sharing service", "Служба спільного доступу", "Freigabedienst", "Servizio di condivisione",
            "Servicio de uso compartido", "Service de partage", "Serviço de compartilhamento", "خدمة المشاركة",
            "साझाकरण सेवा", "শেয়ারিং পরিষেবা", "شیئرنگ سروس", "共享服务")
        Add("Сервер на своём порту",
            "Server on its port", "Сервер на своєму порту", "Server an seinem Port", "Server sulla sua porta",
            "Servidor en su puerto", "Serveur sur son port", "Servidor na sua porta", "الخادم على منفذه",
            "सर्वर अपने पोर्ट पर", "সার্ভার তার পোর্টে", "سرور اپنے پورٹ پر", "服务器在其端口上")
        Add("Брандмауэр Windows",
            "Windows Firewall", "Брандмауер Windows", "Windows-Firewall", "Windows Firewall",
            "Firewall de Windows", "Pare-feu Windows", "Firewall do Windows", "جدار حماية Windows",
            "Windows फ़ायरवॉल", "Windows ফায়ারওয়াল", "Windows فائر وال", "Windows 防火墙")
        Add("Функции сервера выключены: пока их не включить, папки не раздаются.",
            "Server features are off: no folders are shared until they are turned on.", "Функції сервера вимкнено: поки їх не ввімкнути, папки не роздаються.", "Die Serverfunktionen sind aus: Ordner werden erst freigegeben, wenn sie eingeschaltet sind.", "Le funzioni server sono disattivate: nessuna cartella viene condivisa finché non le attivi.",
            "Las funciones de servidor están desactivadas: no se comparte ninguna carpeta hasta activarlas.", "Les fonctions serveur sont désactivées : aucun dossier n'est partagé tant qu'elles ne sont pas activées.", "As funções de servidor estão desligadas: nenhuma pasta é compartilhada até ativá-las.", "وظائف الخادم معطّلة: لا تتم مشاركة أي مجلد إلى أن تُفعَّل.",
            "सर्वर सुविधाएँ बंद हैं: इन्हें चालू किए बिना कोई फ़ोल्डर साझा नहीं होता।", "সার্ভার বৈশিষ্ট্য বন্ধ: এগুলো চালু না করা পর্যন্ত কোনো ফোল্ডার শেয়ার হয় না।", "سرور خصوصیات بند ہیں: انہیں آن کیے بغیر کوئی فولڈر شیئر نہیں ہوتا۔", "服务器功能已关闭：开启之前不会共享任何文件夹。")
        Add("Сначала нужно включить функции сервера.",
            "Server features need to be turned on first.", "Спочатку потрібно ввімкнути функції сервера.", "Zuerst müssen die Serverfunktionen eingeschaltet werden.", "Prima devi attivare le funzioni server.",
            "Primero hay que activar las funciones de servidor.", "Il faut d'abord activer les fonctions serveur.", "Primeiro é preciso ativar as funções de servidor.", "يجب أولًا تفعيل وظائف الخادم.",
            "पहले सर्वर सुविधाएँ चालू करनी होंगी।", "প্রথমে সার্ভার বৈশিষ্ট্য চালু করতে হবে।", "پہلے سرور خصوصیات آن کرنا ہوں گی۔", "需要先开启服务器功能。")
        Add("Функции сервера включены.",
            "Server features are on.", "Функції сервера ввімкнено.", "Die Serverfunktionen sind eingeschaltet.", "Le funzioni server sono attive.",
            "Las funciones de servidor están activadas.", "Les fonctions serveur sont activées.", "As funções de servidor estão ativadas.", "وظائف الخادم مفعّلة.",
            "सर्वर सुविधाएँ चालू हैं।", "সার্ভার বৈশিষ্ট্য চালু আছে।", "سرور خصوصیات آن ہیں۔", "服务器功能已开启。")
        Add("Служба общего доступа не найдена среди файлов программы. Переустановите программу, чтобы вернуть её.",
            "The sharing service is missing from the program files. Reinstall the program to get it back.",
            "Службу спільного доступу не знайдено серед файлів програми. Перевстановіть програму, щоб повернути її.",
            "Der Freigabedienst fehlt in den Programmdateien. Installieren Sie das Programm neu, um ihn wiederherzustellen.",
            "Il servizio di condivisione non è tra i file del programma. Reinstalla il programma per ripristinarlo.",
            "El servicio de uso compartido no está entre los archivos del programa. Reinstala el programa para recuperarlo.",
            "Le service de partage est absent des fichiers du programme. Réinstallez le programme pour le retrouver.",
            "O serviço de compartilhamento não está entre os arquivos do programa. Reinstale o programa para recuperá-lo.",
            "خدمة المشاركة غير موجودة بين ملفات البرنامج. أعد تثبيت البرنامج لاستعادتها.",
            "साझाकरण सेवा प्रोग्राम की फ़ाइलों में नहीं मिली। उसे वापस पाने के लिए प्रोग्राम दोबारा इंस्टॉल करें।",
            "শেয়ারিং পরিষেবা প্রোগ্রামের ফাইলের মধ্যে পাওয়া যায়নি। এটি ফিরে পেতে প্রোগ্রামটি আবার ইনস্টল করুন।",
            "شیئرنگ سروس پروگرام کی فائلوں میں نہیں ملی۔ اسے واپس پانے کے لیے پروگرام دوبارہ انسٹال کریں۔",
            "程序文件中没有共享服务。请重新安装程序以恢复它。")
        Add("Служба общего доступа не подошла: её версия не совпадает с программой или канал управления занят.",
            "The sharing service does not fit: its version does not match the program, or the control channel is busy.",
            "Служба спільного доступу не підійшла: її версія не збігається з програмою або канал керування зайнятий.",
            "Der Freigabedienst passt nicht: Seine Version stimmt nicht mit dem Programm überein, oder der Steuerkanal ist belegt.",
            "Il servizio di condivisione non è adatto: la sua versione non corrisponde al programma, oppure il canale di controllo è occupato.",
            "El servicio de uso compartido no encaja: su versión no coincide con la del programa o el canal de control está ocupado.",
            "Le service de partage ne convient pas : sa version ne correspond pas au programme, ou le canal de contrôle est occupé.",
            "O serviço de compartilhamento não é compatível: a versão dele não corresponde à do programa, ou o canal de controle está ocupado.",
            "خدمة المشاركة غير مناسبة: إصدارها لا يطابق البرنامج، أو أن قناة التحكم مشغولة.",
            "साझाकरण सेवा उपयुक्त नहीं है: उसका संस्करण प्रोग्राम से मेल नहीं खाता, या नियंत्रण चैनल व्यस्त है।",
            "শেয়ারিং পরিষেবা উপযুক্ত নয়: এর সংস্করণ প্রোগ্রামের সাথে মেলে না, অথবা নিয়ন্ত্রণ চ্যানেল ব্যস্ত।",
            "شیئرنگ سروس موزوں نہیں: اس کا ورژن پروگرام سے نہیں ملتا، یا کنٹرول چینل مصروف ہے۔",
            "共享服务不合适：其版本与程序不一致，或控制通道被占用。")
        Add("Служба общего доступа на месте, отвечает и подходит по версии.",
            "The sharing service is present, answers and has a matching version.", "Служба спільного доступу на місці, відповідає і підходить за версією.", "Der Freigabedienst ist vorhanden, antwortet und hat die passende Version.", "Il servizio di condivisione è presente, risponde e ha la versione giusta.",
            "El servicio de uso compartido está presente, responde y tiene la versión adecuada.", "Le service de partage est présent, répond et a la bonne version.", "O serviço de compartilhamento está presente, responde e tem a versão certa.", "خدمة المشاركة موجودة وتستجيب وإصدارها مناسب.",
            "साझाकरण सेवा मौजूद है, उत्तर देती है और उसका संस्करण सही है।", "শেয়ারিং পরিষেবা আছে, সাড়া দিচ্ছে এবং এর সংস্করণ ঠিক আছে।", "شیئرنگ سروس موجود ہے، جواب دیتی ہے اور اس کا ورژن درست ہے۔", "共享服务存在、有响应且版本匹配。")
        Add("Служба общего доступа на месте, но не отвечает, поэтому её версия не проверена.",
            "The sharing service is present but not answering, so its version was not checked.",
            "Служба спільного доступу на місці, але не відповідає, тому її версію не перевірено.",
            "Der Freigabedienst ist vorhanden, antwortet aber nicht, daher wurde seine Version nicht geprüft.",
            "Il servizio di condivisione è presente ma non risponde, quindi la sua versione non è stata verificata.",
            "El servicio de uso compartido está presente pero no responde, así que no se comprobó su versión.",
            "Le service de partage est présent mais ne répond pas : sa version n'a pas été vérifiée.",
            "O serviço de compartilhamento está presente, mas não responde, então a versão dele não foi verificada.",
            "خدمة المشاركة موجودة لكنها لا تستجيب، لذا لم يُفحص إصدارها.",
            "साझाकरण सेवा मौजूद है, पर उत्तर नहीं दे रही, इसलिए उसके संस्करण की जाँच नहीं हुई।",
            "শেয়ারিং পরিষেবা আছে, কিন্তু সাড়া দিচ্ছে না, তাই এর সংস্করণ যাচাই করা হয়নি।",
            "شیئرنگ سروس موجود ہے مگر جواب نہیں دے رہی، اس لیے اس کا ورژن نہیں جانچا گیا۔",
            "共享服务存在但没有响应，因此未检查其版本。")
        Add("Сначала нужна исправная служба общего доступа.",
            "A working sharing service is needed first.", "Спочатку потрібна справна служба спільного доступу.", "Zuerst wird ein funktionierender Freigabedienst benötigt.", "Prima serve un servizio di condivisione funzionante.",
            "Primero hace falta un servicio de uso compartido que funcione.", "Il faut d'abord un service de partage en état de marche.", "Primeiro é preciso um serviço de compartilhamento funcionando.", "يلزم أولًا وجود خدمة مشاركة سليمة.",
            "पहले एक ठीक काम करने वाली साझाकरण सेवा चाहिए।", "প্রথমে একটি সচল শেয়ারিং পরিষেবা দরকার।", "پہلے ایک درست کام کرنے والی شیئرنگ سروس درکار ہے۔", "需要先有一个正常的共享服务。")
        Add("Служба общего доступа не ответила, поэтому состояние сервера неизвестно.",
            "The sharing service did not answer, so the state of the server is unknown.", "Служба спільного доступу не відповіла, тому стан сервера невідомий.", "Der Freigabedienst hat nicht geantwortet, daher ist der Zustand des Servers unbekannt.", "Il servizio di condivisione non ha risposto, quindi lo stato del server è sconosciuto.",
            "El servicio de uso compartido no respondió, así que se desconoce el estado del servidor.", "Le service de partage n'a pas répondu : l'état du serveur est inconnu.", "O serviço de compartilhamento não respondeu, então o estado do servidor é desconhecido.", "لم تستجب خدمة المشاركة، لذا حالة الخادم غير معروفة.",
            "साझाकरण सेवा ने उत्तर नहीं दिया, इसलिए सर्वर की स्थिति अज्ञात है।", "শেয়ারিং পরিষেবা সাড়া দেয়নি, তাই সার্ভারের অবস্থা অজানা।", "شیئرنگ سروس نے جواب نہیں دیا، اس لیے سرور کی حالت نامعلوم ہے۔", "共享服务没有响应，因此服务器状态未知。")
        Add("Сервер не удалось запустить на выбранном порту.",
            "The server could not be started on the chosen port.", "Сервер не вдалося запустити на вибраному порту.", "Der Server konnte am gewählten Port nicht gestartet werden.", "Non è stato possibile avviare il server sulla porta scelta.",
            "No se pudo iniciar el servidor en el puerto elegido.", "Le serveur n'a pas pu démarrer sur le port choisi.", "Não foi possível iniciar o servidor na porta escolhida.", "تعذّر تشغيل الخادم على المنفذ المختار.",
            "सर्वर चुने गए पोर्ट पर शुरू नहीं हो सका।", "নির্বাচিত পোর্টে সার্ভার চালু করা যায়নি।", "سرور منتخب پورٹ پر شروع نہیں ہو سکا۔", "无法在所选端口上启动服务器。")
        Add("Сервер принимает подключения на порту {0}.",
            "The server accepts connections on port {0}.", "Сервер приймає підключення на порту {0}.", "Der Server nimmt Verbindungen an Port {0} an.", "Il server accetta connessioni sulla porta {0}.",
            "El servidor acepta conexiones en el puerto {0}.", "Le serveur accepte les connexions sur le port {0}.", "O servidor aceita conexões na porta {0}.", "يقبل الخادم الاتصالات على المنفذ {0}.",
            "सर्वर पोर्ट {0} पर कनेक्शन स्वीकार करता है।", "সার্ভার পোর্ট {0}-এ সংযোগ গ্রহণ করছে।", "سرور پورٹ {0} پر کنکشن قبول کرتا ہے۔", "服务器在端口 {0} 上接受连接。")
        Add("Сервер принимает подключения.",
            "The server accepts connections.", "Сервер приймає підключення.", "Der Server nimmt Verbindungen an.", "Il server accetta connessioni.",
            "El servidor acepta conexiones.", "Le serveur accepte les connexions.", "O servidor aceita conexões.", "يقبل الخادم الاتصالات.",
            "सर्वर कनेक्शन स्वीकार करता है।", "সার্ভার সংযোগ গ্রহণ করছে।", "سرور کنکشن قبول کرتا ہے۔", "服务器正在接受连接。")
        Add("Сервер остановлен (порт {0}): телефон не сможет подключиться.",
            "The server is stopped (port {0}): the phone cannot connect.", "Сервер зупинено (порт {0}): телефон не зможе підключитися.", "Der Server ist angehalten (Port {0}): Das Telefon kann keine Verbindung herstellen.", "Il server è fermo (porta {0}): il telefono non riesce a connettersi.",
            "El servidor está detenido (puerto {0}): el teléfono no podrá conectarse.", "Le serveur est arrêté (port {0}) : le téléphone ne pourra pas se connecter.", "O servidor está parado (porta {0}): o celular não consegue conectar.", "الخادم متوقف (المنفذ {0}): لن يتمكن الهاتف من الاتصال.",
            "सर्वर रुका है (पोर्ट {0}): फ़ोन कनेक्ट नहीं कर पाएगा।", "সার্ভার বন্ধ (পোর্ট {0}): ফোন সংযুক্ত হতে পারবে না।", "سرور رکا ہوا ہے (پورٹ {0}): فون منسلک نہیں ہو سکے گا۔", "服务器已停止（端口 {0}）：手机无法连接。")
        Add("Сервер остановлен: телефон не сможет подключиться.",
            "The server is stopped: the phone cannot connect.", "Сервер зупинено: телефон не зможе підключитися.", "Der Server ist angehalten: Das Telefon kann keine Verbindung herstellen.", "Il server è fermo: il telefono non riesce a connettersi.",
            "El servidor está detenido: el teléfono no podrá conectarse.", "Le serveur est arrêté : le téléphone ne pourra pas se connecter.", "O servidor está parado: o celular não consegue conectar.", "الخادم متوقف: لن يتمكن الهاتف من الاتصال.",
            "सर्वर रुका है: फ़ोन कनेक्ट नहीं कर पाएगा।", "সার্ভার বন্ধ: ফোন সংযুক্ত হতে পারবে না।", "سرور رکا ہوا ہے: فون منسلک نہیں ہو سکے گا۔", "服务器已停止：手机无法连接。")
        Add("Не нужен: устройства подключаются через сервер обмена.",
            "Not needed: devices connect through the exchange server.", "Не потрібен: пристрої підключаються через сервер обміну.", "Nicht erforderlich: Geräte verbinden sich über den Austauschserver.", "Non necessario: i dispositivi si connettono tramite il server di scambio.",
            "No necesario: los dispositivos se conectan a través del servidor de intercambio.", "Inutile : les appareils se connectent via le serveur d'échange.", "Não necessário: os dispositivos se conectam pelo servidor de troca.", "غير مطلوب: تتصل الأجهزة عبر خادم التبادل.",
            "आवश्यक नहीं: डिवाइस एक्सचेंज सर्वर से जुड़ते हैं।", "প্রয়োজন নেই: ডিভাইসগুলি এক্সচেঞ্জ সার্ভারের মাধ্যমে সংযুক্ত হয়।", "ضروری نہیں: آلات ایکسچینج سرور کے ذریعے منسلک ہوتے ہیں۔", "不需要：设备通过交换服务器连接。")
        Add("Брандмауэр проверяется, только пока сервер работает.",
            "The firewall is checked only while the server is running.", "Брандмауер перевіряється, лише поки сервер працює.", "Die Firewall wird nur geprüft, solange der Server läuft.", "Il firewall viene verificato solo mentre il server è in esecuzione.",
            "El firewall se comprueba solo mientras el servidor funciona.", "Le pare-feu n'est vérifié que pendant que le serveur fonctionne.", "O firewall só é verificado enquanto o servidor está em execução.", "يُفحص جدار الحماية فقط أثناء تشغيل الخادم.",
            "फ़ायरवॉल की जाँच केवल तभी होती है जब सर्वर चल रहा हो।", "ফায়ারওয়াল কেবল সার্ভার চালু থাকলেই যাচাই করা হয়।", "فائر وال کی جانچ صرف اسی وقت ہوتی ہے جب سرور چل رہا ہو۔", "仅在服务器运行时才检查防火墙。")
        Add("Брандмауэр пропускает подключения к серверу.",
            "The firewall lets connections to the server through.", "Брандмауер пропускає підключення до сервера.", "Die Firewall lässt Verbindungen zum Server durch.", "Il firewall lascia passare le connessioni al server.",
            "El firewall deja pasar las conexiones al servidor.", "Le pare-feu laisse passer les connexions vers le serveur.", "O firewall deixa passar as conexões com o servidor.", "يسمح جدار الحماية بالاتصالات بالخادم.",
            "फ़ायरवॉल सर्वर के कनेक्शन को आने देता है।", "ফায়ারওয়াল সার্ভারের সংযোগ আসতে দিচ্ছে।", "فائر وال سرور کے کنکشن آنے دیتا ہے۔", "防火墙允许连接到服务器。")
        Add("Брандмауэр закрывает порт: устройства в этой сети не подключатся напрямую.",
            "The firewall blocks the port: devices on this network will not connect directly.", "Брандмауер закриває порт: пристрої в цій мережі не підключаться напряму.", "Die Firewall blockiert den Port: Geräte in diesem Netzwerk können sich nicht direkt verbinden.", "Il firewall blocca la porta: i dispositivi in questa rete non si collegheranno direttamente.",
            "El firewall bloquea el puerto: los dispositivos de esta red no se conectarán directamente.", "Le pare-feu bloque le port : les appareils de ce réseau ne se connecteront pas directement.", "O firewall bloqueia a porta: os dispositivos nesta rede não se conectarão diretamente.", "يحظر جدار الحماية المنفذ: لن تتصل الأجهزة في هذه الشبكة مباشرة.",
            "फ़ायरवॉल पोर्ट को रोक रहा है: इस नेटवर्क के डिवाइस सीधे कनेक्ट नहीं होंगे।", "ফায়ারওয়াল পোর্ট আটকে দিচ্ছে: এই নেটওয়ার্কের ডিভাইসগুলি সরাসরি সংযুক্ত হবে না।", "فائر وال پورٹ کو روک رہا ہے: اس نیٹ ورک کے آلات براہِ راست منسلک نہیں ہوں گے۔", "防火墙阻止了端口：此网络中的设备无法直接连接。")
        Add("Брандмауэр закрывает порт: устройства в этой сети не подключатся напрямую; устройства учётной записи подключаются через сервер обмена.",
            "The firewall blocks the port: devices on this network will not connect directly; your account's devices still connect through the exchange server.", "Брандмауер закриває порт: пристрої в цій мережі не підключаться напряму; пристрої облікового запису підключаються через сервер обміну.", "Die Firewall blockiert den Port: Geräte in diesem Netzwerk können sich nicht direkt verbinden; Geräte Ihres Kontos verbinden sich über den Austauschserver.", "Il firewall blocca la porta: i dispositivi in questa rete non si collegheranno direttamente; i dispositivi dell'account si collegano tramite il server di scambio.",
            "El firewall bloquea el puerto: los dispositivos de esta red no se conectarán directamente; los dispositivos de la cuenta se conectan mediante el servidor de intercambio.", "Le pare-feu bloque le port : les appareils de ce réseau ne se connecteront pas directement ; les appareils du compte se connectent via le serveur d'échange.", "O firewall bloqueia a porta: os dispositivos nesta rede não se conectarão diretamente; os dispositivos da conta se conectam pelo servidor de troca.", "يحظر جدار الحماية المنفذ: لن تتصل الأجهزة في هذه الشبكة مباشرة؛ أجهزة الحساب تتصل عبر خادم التبادل.",
            "फ़ायरवॉल पोर्ट को रोक रहा है: इस नेटवर्क के डिवाइस सीधे कनेक्ट नहीं होंगे; खाते के डिवाइस एक्सचेंज सर्वर से जुड़ते हैं।", "ফায়ারওয়াল পোর্ট আটকে দিচ্ছে: এই নেটওয়ার্কের ডিভাইসগুলি সরাসরি সংযুক্ত হবে না; অ্যাকাউন্টের ডিভাইসগুলি এক্সচেঞ্জ সার্ভারের মাধ্যমে সংযুক্ত হয়।", "فائر وال پورٹ کو روک رہا ہے: اس نیٹ ورک کے آلات براہِ راست منسلک نہیں ہوں گے؛ اکاؤنٹ کے آلات ایکسچینج سرور کے ذریعے منسلک ہوتے ہیں۔", "防火墙阻止了端口：此网络中的设备无法直接连接；账户中的设备仍可通过交换服务器连接。")
        ' FMSWIN-1594: explicit blocking rule left by pressing Cancel on the Windows Firewall prompt.
        Add("В брандмауэре Windows есть запрещающее правило для службы общего доступа: устройства в этой сети не подключатся напрямую.",
            "Windows Firewall has a blocking rule for the sharing service: devices on this network will not connect directly.",
            "У брандмауері Windows є заборонне правило для служби спільного доступу: пристрої в цій мережі не підключаться напряму.",
            "In der Windows-Firewall gibt es eine Blockierungsregel für den Freigabedienst: Geräte in diesem Netzwerk können sich nicht direkt verbinden.",
            "Windows Firewall ha una regola di blocco per il servizio di condivisione: i dispositivi in questa rete non si collegheranno direttamente.",
            "El Firewall de Windows tiene una regla de bloqueo para el servicio de uso compartido: los dispositivos de esta red no se conectarán directamente.",
            "Le pare-feu Windows contient une règle de blocage pour le service de partage : les appareils de ce réseau ne se connecteront pas directement.",
            "O Firewall do Windows tem uma regra de bloqueio para o serviço de compartilhamento: os dispositivos nesta rede não se conectarão diretamente.",
            "يحتوي جدار حماية Windows على قاعدة حظر لخدمة المشاركة: لن تتصل الأجهزة في هذه الشبكة مباشرة.",
            "Windows फ़ायरवॉल में साझाकरण सेवा के लिए एक अवरोध नियम है: इस नेटवर्क के डिवाइस सीधे कनेक्ट नहीं होंगे।",
            "Windows ফায়ারওয়ালে শেয়ারিং পরিষেবার জন্য একটি ব্লক নিয়ম রয়েছে: এই নেটওয়ার্কের ডিভাইসগুলি সরাসরি সংযুক্ত হবে না।",
            "Windows فائر وال میں شیئرنگ سروس کے لیے بلاک کرنے والا اصول موجود ہے: اس نیٹ ورک کے آلات براہِ راست منسلک نہیں ہوں گے۔",
            "Windows 防火墙中存在阻止共享服务的规则：此网络中的设备无法直接连接。")
        Add("В брандмауэре Windows есть запрещающее правило для службы общего доступа: устройства в этой сети не подключатся напрямую; устройства учётной записи подключаются через сервер обмена.",
            "Windows Firewall has a blocking rule for the sharing service: devices on this network will not connect directly; your account's devices still connect through the exchange server.",
            "У брандмауері Windows є заборонне правило для служби спільного доступу: пристрої в цій мережі не підключаться напряму; пристрої облікового запису підключаються через сервер обміну.",
            "In der Windows-Firewall gibt es eine Blockierungsregel für den Freigabedienst: Geräte in diesem Netzwerk können sich nicht direkt verbinden; Geräte Ihres Kontos verbinden sich über den Austauschserver.",
            "Windows Firewall ha una regola di blocco per il servizio di condivisione: i dispositivi in questa rete non si collegheranno direttamente; i dispositivi dell'account si collegano tramite il server di scambio.",
            "El Firewall de Windows tiene una regla de bloqueo para el servicio de uso compartido: los dispositivos de esta red no se conectarán directamente; los dispositivos de la cuenta se conectan mediante el servidor de intercambio.",
            "Le pare-feu Windows contient une règle de blocage pour le service de partage : les appareils de ce réseau ne se connecteront pas directement ; les appareils du compte se connectent via le serveur d'échange.",
            "O Firewall do Windows tem uma regra de bloqueio para o serviço de compartilhamento: os dispositivos nesta rede não se conectarão diretamente; os dispositivos da conta se conectam pelo servidor de troca.",
            "يحتوي جدار حماية Windows على قاعدة حظر لخدمة المشاركة: لن تتصل الأجهزة في هذه الشبكة مباشرة؛ أجهزة الحساب تتصل عبر خادم التبادل.",
            "Windows फ़ायरवॉल में साझाकरण सेवा के लिए एक अवरोध नियम है: इस नेटवर्क के डिवाइस सीधे कनेक्ट नहीं होंगे; खाते के डिवाइस एक्सचेंज सर्वर से जुड़ते हैं।",
            "Windows ফায়ারওয়ালে শেয়ারিং পরিষেবার জন্য একটি ব্লক নিয়ম রয়েছে: এই নেটওয়ার্কের ডিভাইসগুলি সরাসরি সংযুক্ত হবে না; অ্যাকাউন্টের ডিভাইসগুলি এক্সচেঞ্জ সার্ভারের মাধ্যমে সংযুক্ত হয়।",
            "Windows فائر وال میں شیئرنگ سروس کے لیے بلاک کرنے والا اصول موجود ہے: اس نیٹ ورک کے آلات براہِ راست منسلک نہیں ہوں گے؛ اکاؤنٹ کے آلات ایکسچینج سرور کے ذریعے منسلک ہوتے ہیں۔",
            "Windows 防火墙中存在阻止共享服务的规则：此网络中的设备无法直接连接；账户中的设备仍可通过交换服务器连接。")
        Add("Не удалось определить, пропускает ли брандмауэр подключения к серверу.",
            "Could not determine whether the firewall lets connections to the server through.", "Не вдалося визначити, чи пропускає брандмауер підключення до сервера.", "Es konnte nicht ermittelt werden, ob die Firewall Verbindungen zum Server durchlässt.", "Impossibile stabilire se il firewall lascia passare le connessioni al server.",
            "No se pudo determinar si el firewall deja pasar las conexiones al servidor.", "Impossible de déterminer si le pare-feu laisse passer les connexions vers le serveur.", "Não foi possível determinar se o firewall deixa passar as conexões com o servidor.", "تعذّر تحديد ما إذا كان جدار الحماية يسمح بالاتصالات بالخادم.",
            "यह तय नहीं हो सका कि फ़ायरवॉल सर्वर के कनेक्शन को आने देता है या नहीं।", "ফায়ারওয়াল সার্ভারের সংযোগ আসতে দিচ্ছে কি না তা নির্ধারণ করা যায়নি।", "یہ طے نہیں ہو سکا کہ فائر وال سرور کے کنکشن آنے دیتا ہے یا نہیں۔", "无法确定防火墙是否允许连接到服务器。")

        ' --- scheduled operations ---
        Add("Расписание операций",
            "Operation schedule", "Розклад операцій", "Zeitplan der Vorgänge", "Pianificazione delle operazioni",
            "Programación de operaciones", "Planification des opérations", "Agendamento de operações", "جدولة العمليات",
            "ऑपरेशनों का शेड्यूल", "অপারেশনের সময়সূচি", "آپریشنز کا شیڈول", "操作计划")
        Add("Последний запуск операций по расписанию",
            "Last run of scheduled operations", "Останній запуск операцій за розкладом", "Letzte Ausführung der geplanten Vorgänge", "Ultima esecuzione delle operazioni pianificate",
            "Última ejecución de las operaciones programadas", "Dernière exécution des opérations planifiées", "Última execução das operações agendadas", "آخر تشغيل للعمليات المجدولة",
            "निर्धारित ऑपरेशनों का पिछला रन", "নির্ধারিত অপারেশনের শেষ রান", "شیڈول شدہ آپریشنز کا پچھلا رن", "计划操作的上次运行")
        Add("Не удалось прочитать, приостановлено ли расписание.",
            "Could not read whether the schedule is paused.", "Не вдалося прочитати, чи призупинено розклад.", "Es konnte nicht gelesen werden, ob der Zeitplan pausiert ist.", "Impossibile leggere se la pianificazione è sospesa.",
            "No se pudo leer si la programación está en pausa.", "Impossible de lire si la planification est suspendue.", "Não foi possível ler se o agendamento está pausado.", "تعذّرت قراءة ما إذا كانت الجدولة متوقفة مؤقتًا.",
            "यह पढ़ा नहीं जा सका कि शेड्यूल रोका गया है या नहीं।", "সময়সূচি বিরতিতে আছে কি না তা পড়া যায়নি।", "یہ پڑھا نہیں جا سکا کہ شیڈول موقوف ہے یا نہیں۔", "无法读取计划是否已暂停。")
        Add("Расписание приостановлено: операции не запускаются, пока его не возобновят.",
            "The schedule is paused: operations do not start until it is resumed.", "Розклад призупинено: операції не запускаються, поки його не відновлять.", "Der Zeitplan ist pausiert: Vorgänge starten erst, wenn er fortgesetzt wird.", "La pianificazione è sospesa: le operazioni non partono finché non viene ripresa.",
            "La programación está en pausa: las operaciones no se inician hasta reanudarla.", "La planification est suspendue : les opérations ne démarrent pas tant qu'elle n'est pas reprise.", "O agendamento está pausado: as operações não começam até ele ser retomado.", "الجدولة متوقفة مؤقتًا: لا تبدأ العمليات إلى أن تُستأنف.",
            "शेड्यूल रोका गया है: उसे फिर से शुरू करने तक ऑपरेशन शुरू नहीं होते।", "সময়সূচি বিরতিতে আছে: আবার চালু না করা পর্যন্ত অপারেশন শুরু হয় না।", "شیڈول موقوف ہے: اسے دوبارہ شروع کرنے تک آپریشن شروع نہیں ہوتے۔", "计划已暂停：恢复之前操作不会启动。")
        Add("Расписание не приостановлено.",
            "The schedule is not paused.", "Розклад не призупинено.", "Der Zeitplan ist nicht pausiert.", "La pianificazione non è sospesa.",
            "La programación no está en pausa.", "La planification n'est pas suspendue.", "O agendamento não está pausado.", "الجدولة غير متوقفة مؤقتًا.",
            "शेड्यूल रोका नहीं गया है।", "সময়সূচি বিরতিতে নেই।", "شیڈول موقوف نہیں ہے۔", "计划未暂停。")
        Add("Не удалось прочитать список операций по расписанию.",
            "Could not read the list of scheduled operations.", "Не вдалося прочитати список операцій за розкладом.", "Die Liste der geplanten Vorgänge konnte nicht gelesen werden.", "Impossibile leggere l'elenco delle operazioni pianificate.",
            "No se pudo leer la lista de operaciones programadas.", "Impossible de lire la liste des opérations planifiées.", "Não foi possível ler a lista de operações agendadas.", "تعذّرت قراءة قائمة العمليات المجدولة.",
            "निर्धारित ऑपरेशनों की सूची पढ़ी नहीं जा सकी।", "নির্ধারিত অপারেশনের তালিকা পড়া যায়নি।", "شیڈول شدہ آپریشنز کی فہرست پڑھی نہیں جا سکی۔", "无法读取计划操作列表。")
        Add("Операция {0}: последний запуск",
            "Operation {0}: last run", "Операція {0}: останній запуск", "Vorgang {0}: letzte Ausführung", "Operazione {0}: ultima esecuzione",
            "Operación {0}: última ejecución", "Opération {0} : dernière exécution", "Operação {0}: última execução", "العملية {0}: آخر تشغيل",
            "ऑपरेशन {0}: पिछला रन", "অপারেশন {0}: শেষ রান", "آپریشن {0}: پچھلا رن", "操作 {0}：上次运行")
        Add("«{0}»: последний запуск",
            "«{0}»: last run", "«{0}»: останній запуск", "«{0}»: letzte Ausführung", "«{0}»: ultima esecuzione",
            "«{0}»: última ejecución", "« {0} » : dernière exécution", "«{0}»: última execução", "«{0}»: آخر تشغيل",
            "«{0}»: पिछला रन", "«{0}»: শেষ রান", "«{0}»: پچھلا رن", "「{0}」：上次运行")
        Add("Операций: {0}. В последнем запуске сбоев нет.",
            "Operations: {0}. No failures in the last run.", "Операцій: {0}. В останньому запуску збоїв немає.", "Vorgänge: {0}. Keine Fehler bei der letzten Ausführung.", "Operazioni: {0}. Nessun errore nell'ultima esecuzione.",
            "Operaciones: {0}. Sin fallos en la última ejecución.", "Opérations : {0}. Aucun échec lors de la dernière exécution.", "Operações: {0}. Nenhuma falha na última execução.", "العمليات: {0}. لا توجد إخفاقات في آخر تشغيل.",
            "ऑपरेशन: {0}। पिछले रन में कोई विफलता नहीं।", "অপারেশন: {0}। শেষ রানে কোনো ব্যর্থতা নেই।", "آپریشنز: {0}۔ پچھلے رن میں کوئی ناکامی نہیں۔", "操作：{0}。上次运行没有失败。")
        Add("Остальных операций: {0}. В последнем запуске сбоев нет.",
            "Other operations: {0}. No failures in the last run.", "Решта операцій: {0}. В останньому запуску збоїв немає.", "Übrige Vorgänge: {0}. Keine Fehler bei der letzten Ausführung.", "Altre operazioni: {0}. Nessun errore nell'ultima esecuzione.",
            "Otras operaciones: {0}. Sin fallos en la última ejecución.", "Autres opérations : {0}. Aucun échec lors de la dernière exécution.", "Outras operações: {0}. Nenhuma falha na última execução.", "العمليات الأخرى: {0}. لا توجد إخفاقات في آخر تشغيل.",
            "बाकी ऑपरेशन: {0}। पिछले रन में कोई विफलता नहीं।", "বাকি অপারেশন: {0}। শেষ রানে কোনো ব্যর্থতা নেই।", "باقی آپریشنز: {0}۔ پچھلے رن میں کوئی ناکامی نہیں۔", "其余操作：{0}。上次运行没有失败。")
        Add("FileDO для заполнения места и резервных копий",
            "FileDO for filling free space and backups", "FileDO для заповнення місця та резервних копій", "FileDO für das Füllen von Speicherplatz und Sicherungen", "FileDO per riempire lo spazio libero e per i backup",
            "FileDO para llenar espacio libre y copias de seguridad", "FileDO pour remplir l'espace libre et les sauvegardes", "FileDO para preencher espaço livre e fazer backups", "FileDO لملء المساحة الفارغة والنسخ الاحتياطية",
            "खाली जगह भरने और बैकअप के लिए FileDO", "খালি জায়গা ভরাট ও ব্যাকআপের জন্য FileDO", "خالی جگہ بھرنے اور بیک اپ کے لیے FileDO", "用于填充可用空间和备份的 FileDO")
        Add("Не удалось проверить, установлен ли FileDO.",
            "Could not check whether FileDO is installed.", "Не вдалося перевірити, чи встановлено FileDO.", "Es konnte nicht geprüft werden, ob FileDO installiert ist.", "Impossibile verificare se FileDO è installato.",
            "No se pudo comprobar si FileDO está instalado.", "Impossible de vérifier si FileDO est installé.", "Não foi possível verificar se o FileDO está instalado.", "تعذّر فحص ما إذا كان FileDO مثبّتًا.",
            "यह जाँचा नहीं जा सका कि FileDO इंस्टॉल है या नहीं।", "FileDO ইনস্টল করা আছে কি না তা যাচাই করা যায়নি।", "یہ جانچا نہیں جا سکا کہ FileDO انسٹال ہے یا نہیں۔", "无法检查是否已安装 FileDO。")
        Add("FileDO найден: заполнение свободного места и резервные копии могут работать.",
            "FileDO is found: filling free space and backups can run.", "FileDO знайдено: заповнення вільного місця та резервні копії можуть працювати.", "FileDO ist vorhanden: Füllen von freiem Speicherplatz und Sicherungen können laufen.", "FileDO è presente: il riempimento dello spazio libero e i backup possono funzionare.",
            "FileDO está presente: el llenado de espacio libre y las copias de seguridad pueden funcionar.", "FileDO est présent : le remplissage de l'espace libre et les sauvegardes peuvent fonctionner.", "O FileDO foi encontrado: o preenchimento de espaço livre e os backups podem funcionar.", "تم العثور على FileDO: يمكن لملء المساحة الفارغة والنسخ الاحتياطية أن تعمل.",
            "FileDO मिल गया: खाली जगह भरना और बैकअप चल सकते हैं।", "FileDO পাওয়া গেছে: খালি জায়গা ভরাট ও ব্যাকআপ চলতে পারবে।", "FileDO مل گیا: خالی جگہ بھرنا اور بیک اپ چل سکتے ہیں۔", "已找到 FileDO：填充可用空间和备份可以运行。")

        ' --- exchange account ---
        Add("Вход в учётную запись и ответ сервера обмена",
            "Sign-in and the exchange server's answer", "Вхід в обліковий запис і відповідь сервера обміну", "Anmeldung am Konto und Antwort des Austauschservers", "Accesso all'account e risposta del server di scambio",
            "Inicio de sesión en la cuenta y respuesta del servidor de intercambio", "Connexion au compte et réponse du serveur d'échange", "Entrada na conta e resposta do servidor de troca", "تسجيل الدخول إلى الحساب واستجابة خادم التبادل",
            "खाते में साइन-इन और एक्सचेंज सर्वर का उत्तर", "অ্যাকাউন্টে সাইন-ইন এবং এক্সচেঞ্জ সার্ভারের সাড়া", "اکاؤنٹ میں سائن ان اور ایکسچینج سرور کا جواب", "账户登录与交换服务器的响应")
        Add("Не удалось прочитать состояние учётной записи обмена.",
            "Could not read the state of the exchange account.", "Не вдалося прочитати стан облікового запису обміну.", "Der Zustand des Austauschkontos konnte nicht gelesen werden.", "Impossibile leggere lo stato dell'account di scambio.",
            "No se pudo leer el estado de la cuenta de intercambio.", "Impossible de lire l'état du compte d'échange.", "Não foi possível ler o estado da conta de troca.", "تعذّرت قراءة حالة حساب التبادل.",
            "एक्सचेंज खाते की स्थिति पढ़ी नहीं जा सकी।", "এক্সচেঞ্জ অ্যাকাউন্টের অবস্থা পড়া যায়নি।", "ایکسچینج اکاؤنٹ کی حالت پڑھی نہیں جا سکی۔", "无法读取交换账户的状态。")
        Add("Вход выполнен, сервер обмена отвечает.",
            "Signed in, the exchange server answers.", "Вхід виконано, сервер обміну відповідає.", "Angemeldet, der Austauschserver antwortet.", "Accesso eseguito, il server di scambio risponde.",
            "Sesión iniciada, el servidor de intercambio responde.", "Connecté, le serveur d'échange répond.", "Conta conectada, o servidor de troca responde.", "تم تسجيل الدخول وخادم التبادل يستجيب.",
            "साइन-इन हो गया है, एक्सचेंज सर्वर उत्तर दे रहा है।", "সাইন-ইন হয়েছে, এক্সচেঞ্জ সার্ভার সাড়া দিচ্ছে।", "سائن ان ہو گیا ہے، ایکسچینج سرور جواب دے رہا ہے۔", "已登录，交换服务器有响应。")
        Add("Нужно войти в учётную запись обмена заново.",
            "You need to sign in to the exchange account again.", "Потрібно знову увійти в обліковий запис обміну.", "Sie müssen sich erneut am Austauschkonto anmelden.", "Devi accedere di nuovo all'account di scambio.",
            "Debes volver a iniciar sesión en la cuenta de intercambio.", "Vous devez vous reconnecter au compte d'échange.", "É preciso entrar novamente na conta de troca.", "يجب تسجيل الدخول إلى حساب التبادل مرة أخرى.",
            "एक्सचेंज खाते में फिर से साइन इन करना होगा।", "এক্সচেঞ্জ অ্যাকাউন্টে আবার সাইন ইন করতে হবে।", "ایکسچینج اکاؤنٹ میں دوبارہ سائن ان کرنا ہوگا۔", "需要重新登录交换账户。")
        Add("Сертификат сервера обмена изменился: подключение остановлено.",
            "The exchange server's certificate changed: the connection is stopped.", "Сертифікат сервера обміну змінився: підключення зупинено.", "Das Zertifikat des Austauschservers hat sich geändert: Die Verbindung wurde angehalten.", "Il certificato del server di scambio è cambiato: la connessione è stata interrotta.",
            "El certificado del servidor de intercambio cambió: la conexión se detuvo.", "Le certificat du serveur d'échange a changé : la connexion est arrêtée.", "O certificado do servidor de troca mudou: a conexão foi interrompida.", "تغيّرت شهادة خادم التبادل: تم إيقاف الاتصال.",
            "एक्सचेंज सर्वर का प्रमाणपत्र बदल गया: कनेक्शन रोक दिया गया है।", "এক্সচেঞ্জ সার্ভারের সার্টিফিকেট বদলে গেছে: সংযোগ থামানো হয়েছে।", "ایکسچینج سرور کا سرٹیفکیٹ بدل گیا: کنکشن روک دیا گیا ہے۔", "交换服务器的证书已更改：连接已停止。")
        Add("Версии программы и сервера обмена не совпадают: нужна новая версия программы.",
            "The program and the exchange server have different versions: a newer version of the program is needed.",
            "Версії програми та сервера обміну не збігаються: потрібна новіша версія програми.",
            "Die Versionen von Programm und Austauschserver passen nicht zusammen: Eine neuere Programmversion ist nötig.",
            "Le versioni del programma e del server di scambio non coincidono: serve una versione più recente del programma.",
            "Las versiones del programa y del servidor de intercambio no coinciden: se necesita una versión más reciente del programa.",
            "Les versions du programme et du serveur d'échange ne correspondent pas : une version plus récente du programme est nécessaire.",
            "As versões do programa e do servidor de troca não coincidem: é necessária uma versão mais recente do programa.",
            "إصدارا البرنامج وخادم التبادل غير متطابقين: يلزم إصدار أحدث من البرنامج.",
            "प्रोग्राम और एक्सचेंज सर्वर के संस्करण मेल नहीं खाते: प्रोग्राम का नया संस्करण चाहिए।",
            "প্রোগ্রাম ও এক্সচেঞ্জ সার্ভারের সংস্করণ মেলে না: প্রোগ্রামের নতুন সংস্করণ দরকার।",
            "پروگرام اور ایکسچینج سرور کے ورژن نہیں ملتے: پروگرام کا نیا ورژن درکار ہے۔",
            "程序与交换服务器的版本不一致：需要更新版本的程序。")
        Add("Подключение к серверу обмена остановлено из-за ошибки.",
            "The connection to the exchange server was stopped because of an error.", "Підключення до сервера обміну зупинено через помилку.", "Die Verbindung zum Austauschserver wurde wegen eines Fehlers angehalten.", "La connessione al server di scambio è stata interrotta a causa di un errore.",
            "La conexión con el servidor de intercambio se detuvo por un error.", "La connexion au serveur d'échange a été arrêtée à cause d'une erreur.", "A conexão com o servidor de troca foi interrompida por causa de um erro.", "تم إيقاف الاتصال بخادم التبادل بسبب خطأ.",
            "त्रुटि के कारण एक्सचेंज सर्वर से कनेक्शन रोक दिया गया।", "ত্রুটির কারণে এক্সচেঞ্জ সার্ভারের সাথে সংযোগ থামানো হয়েছে।", "خرابی کی وجہ سے ایکسچینج سرور سے کنکشن روک دیا گیا۔", "由于出错，与交换服务器的连接已停止。")
        Add("Подключение к серверу обмена ещё идёт, ответа пока нет.",
            "The connection to the exchange server is still being made, no answer yet.", "Підключення до сервера обміну ще триває, відповіді поки немає.", "Die Verbindung zum Austauschserver wird noch aufgebaut, es gibt noch keine Antwort.", "La connessione al server di scambio è ancora in corso, nessuna risposta per ora.",
            "La conexión con el servidor de intercambio aún está en curso, todavía no hay respuesta.", "La connexion au serveur d'échange est encore en cours, pas encore de réponse.", "A conexão com o servidor de troca ainda está em andamento, sem resposta por enquanto.", "الاتصال بخادم التبادل لا يزال جاريًا ولا توجد استجابة بعد.",
            "एक्सचेंज सर्वर से कनेक्शन अभी बन रहा है, अभी उत्तर नहीं आया।", "এক্সচেঞ্জ সার্ভারের সাথে সংযোগ এখনও হচ্ছে, এখনও সাড়া আসেনি।", "ایکسچینج سرور سے کنکشن ابھی بن رہا ہے، ابھی جواب نہیں آیا۔", "与交换服务器的连接仍在进行，暂无响应。")
        Add("Подключение к серверу обмена остановлено.",
            "The connection to the exchange server is stopped.", "Підключення до сервера обміну зупинено.", "Die Verbindung zum Austauschserver ist angehalten.", "La connessione al server di scambio è interrotta.",
            "La conexión con el servidor de intercambio está detenida.", "La connexion au serveur d'échange est arrêtée.", "A conexão com o servidor de troca está interrompida.", "الاتصال بخادم التبادل متوقف.",
            "एक्सचेंज सर्वर से कनेक्शन रुका हुआ है।", "এক্সচেঞ্জ সার্ভারের সাথে সংযোগ থামানো আছে।", "ایکسچینج سرور سے کنکشن رکا ہوا ہے۔", "与交换服务器的连接已停止。")

        ' --- local exchange server ---
        Add("Процесс или служба сервера обмена",
            "Exchange server process or service", "Процес або служба сервера обміну", "Prozess oder Dienst des Austauschservers", "Processo o servizio del server di scambio",
            "Proceso o servicio del servidor de intercambio", "Processus ou service du serveur d'échange", "Processo ou serviço do servidor de troca", "عملية خادم التبادل أو خدمته",
            "एक्सचेंज सर्वर की प्रक्रिया या सेवा", "এক্সচেঞ্জ সার্ভারের প্রসেস বা পরিষেবা", "ایکسچینج سرور کا پروسیس یا سروس", "交换服务器的进程或服务")
        Add("Сервер обмена работает как служба.",
            "The exchange server runs as a service.", "Сервер обміну працює як служба.", "Der Austauschserver läuft als Dienst.", "Il server di scambio è in esecuzione come servizio.",
            "El servidor de intercambio funciona como servicio.", "Le serveur d'échange fonctionne comme service.", "O servidor de troca funciona como serviço.", "يعمل خادم التبادل كخدمة.",
            "एक्सचेंज सर्वर सेवा के रूप में चल रहा है।", "এক্সচেঞ্জ সার্ভার পরিষেবা হিসেবে চলছে।", "ایکسچینج سرور سروس کے طور پر چل رہا ہے۔", "交换服务器作为服务运行。")
        Add("Служба сервера обмена запускается.",
            "The exchange server service is starting.", "Служба сервера обміну запускається.", "Der Dienst des Austauschservers wird gestartet.", "Il servizio del server di scambio si sta avviando.",
            "El servicio del servidor de intercambio se está iniciando.", "Le service du serveur d'échange démarre.", "O serviço do servidor de troca está iniciando.", "تجري عملية بدء خدمة خادم التبادل.",
            "एक्सचेंज सर्वर सेवा शुरू हो रही है।", "এক্সচেঞ্জ সার্ভার পরিষেবা চালু হচ্ছে।", "ایکسچینج سرور سروس شروع ہو رہی ہے۔", "交换服务器服务正在启动。")
        Add("На сервере обмена ещё нет учётной записи, запускать нечего.",
            "The exchange server has no account yet, so there is nothing to run.", "На сервері обміну ще немає облікового запису, тож запускати нічого.", "Der Austauschserver hat noch kein Konto, daher gibt es nichts zu starten.", "Il server di scambio non ha ancora un account, quindi non c'è nulla da avviare.",
            "El servidor de intercambio aún no tiene ninguna cuenta, así que no hay nada que iniciar.", "Le serveur d'échange n'a pas encore de compte : il n'y a rien à lancer.", "O servidor de troca ainda não tem nenhuma conta, então não há nada para iniciar.", "ليس لخادم التبادل حساب بعد، لذا لا يوجد ما يمكن تشغيله.",
            "एक्सचेंज सर्वर में अभी कोई खाता नहीं है, इसलिए चलाने के लिए कुछ नहीं है।", "এক্সচেঞ্জ সার্ভারে এখনও কোনো অ্যাকাউন্ট নেই, তাই চালানোর কিছু নেই।", "ایکسچینج سرور میں ابھی کوئی اکاؤنٹ نہیں ہے، اس لیے چلانے کو کچھ نہیں۔", "交换服务器还没有账户，因此没有可运行的内容。")
        Add("Служба сервера обмена останавливается.",
            "The exchange server service is stopping.", "Служба сервера обміну зупиняється.", "Der Dienst des Austauschservers wird angehalten.", "Il servizio del server di scambio si sta arrestando.",
            "El servicio del servidor de intercambio se está deteniendo.", "Le service du serveur d'échange s'arrête.", "O serviço do servidor de troca está parando.", "تجري عملية إيقاف خدمة خادم التبادل.",
            "एक्सचेंज सर्वर सेवा बंद हो रही है।", "এক্সচেঞ্জ সার্ভার পরিষেবা বন্ধ হচ্ছে।", "ایکسچینج سرور سروس بند ہو رہی ہے۔", "交换服务器服务正在停止。")
        Add("Не удалось прочитать состояние сервера обмена.",
            "Could not read the state of the exchange server.", "Не вдалося прочитати стан сервера обміну.", "Der Zustand des Austauschservers konnte nicht gelesen werden.", "Impossibile leggere lo stato del server di scambio.",
            "No se pudo leer el estado del servidor de intercambio.", "Impossible de lire l'état du serveur d'échange.", "Não foi possível ler o estado do servidor de troca.", "تعذّرت قراءة حالة خادم التبادل.",
            "एक्सचेंज सर्वर की स्थिति पढ़ी नहीं जा सकी।", "এক্সচেঞ্জ সার্ভারের অবস্থা পড়া যায়নি।", "ایکسچینج سرور کی حالت پڑھی نہیں جا سکی۔", "无法读取交换服务器的状态。")
    End Sub
End Class
