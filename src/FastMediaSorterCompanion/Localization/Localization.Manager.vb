Option Strict On

' <summary>
' The Share Manager main window: header, server grid, options, usage counters,
' the shared-folders list and every status line it shows.
' Columns after the Russian key: en, uk, de, it, es, fr, pt, ar, hi, bn, ur, zh.
' </summary>
Partial Public NotInheritable Class Localization

    Private Shared Sub AddManagerStrings()

        ' The grip under the folder list: tooltip and accessible name (the Settings "Resources" table carries the same sentence).
        Add("Потяните, чтобы изменить высоту таблицы. Двойной щелчок - автоматическая высота.",
            "Drag to change the table height. Double-click for automatic height.",
            "Потягніть, щоб змінити висоту таблиці. Подвійне клацання - автоматична висота.",
            "Ziehen, um die Höhe der Tabelle zu ändern. Doppelklick - automatische Höhe.",
            "Trascina per cambiare l'altezza della tabella. Doppio clic - altezza automatica.",
            "Arrastra para cambiar la altura de la tabla. Doble clic: altura automática.",
            "Faites glisser pour changer la hauteur du tableau. Double-clic : hauteur automatique.",
            "Arraste para alterar a altura da tabela. Clique duas vezes para a altura automática.",
            "اسحب لتغيير ارتفاع الجدول. انقر مرتين للارتفاع التلقائي.",
            "तालिका की ऊँचाई बदलने के लिए खींचें। स्वचालित ऊँचाई के लिए डबल-क्लिक करें।",
            "টেবিলের উচ্চতা বদলাতে টেনে আনুন। স্বয়ংক্রিয় উচ্চতার জন্য ডাবল-ক্লিক করুন।",
            "جدول کی اونچائی بدلنے کے لیے کھینچیں۔ خودکار اونچائی کے لیے ڈبل کلک کریں۔",
            "拖动以更改表格高度。双击恢复自动高度。")

        ' WINDOWS-UI section 2: short purpose descriptions for the settings pages.
        Add("Запуск менеджера, тема и язык интерфейса.",
            "Manager startup, theme and interface language.",
            "Запуск менеджера, тема й мова інтерфейсу.",
            "Managerstart, Design und Sprache.",
            "Avvio del gestore, tema e lingua.",
            "Inicio del gestor, tema e idioma.",
            "Démarrage du gestionnaire, thème et langue.",
            "Inicialização do gerenciador, tema e idioma.",
            "بدء تشغيل المدير والمظهر ولغة الواجهة.",
            "मैनेजर का स्टार्टअप, थीम और इंटरफ़ेस भाषा।",
            "ম্যানেজার চালু করা, থিম ও ইন্টারফেসের ভাষা।",
            "مینیجر کا آغاز، تھیم اور انٹرفیس کی زبان۔",
            "管理器启动、主题和界面语言。")
        Add("Подключения и доступ к общим папкам.",
            "Connections and access to shared folders.",
            "Підключення й доступ до спільних папок.",
            "Verbindungen und Zugriff auf freigegebene Ordner.",
            "Connessioni e accesso alle cartelle condivise.",
            "Conexiones y acceso a carpetas compartidas.",
            "Connexions et accès aux dossiers partagés.",
            "Conexões e acesso às pastas compartilhadas.",
            "الاتصالات والوصول إلى المجلدات المشتركة.",
            "कनेक्शन और साझा फ़ोल्डर तक पहुँच।",
            "সংযোগ ও শেয়ার করা ফোল্ডারে প্রবেশাধিকার।",
            "کنکشن اور مشترکہ فولڈرز تک رسائی۔",
            "连接和共享文件夹访问。")
        Add("Режим работы и служба общего доступа.",
            "Hosting mode and sharing service.",
            "Режим роботи й служба спільного доступу.",
            "Betriebsmodus und Freigabedienst.",
            "Modalità di hosting e servizio di condivisione.",
            "Modo de alojamiento y servicio para compartir.",
            "Mode d’hébergement et service de partage.",
            "Modo de hospedagem e serviço de compartilhamento.",
            "وضع الاستضافة وخدمة المشاركة.",
            "होस्टिंग मोड और शेयरिंग सेवा।",
            "হোস্টিং মোড ও শেয়ারিং পরিষেবা।",
            "ہوسٹنگ موڈ اور شیئرنگ سروس۔",
            "托管模式和共享服务。")
        Add("Сервер обмена, порты и учётные записи.",
            "Exchange server, ports and accounts.",
            "Сервер обміну, порти й облікові записи.",
            "Austauschserver, Ports und Konten.",
            "Server di scambio, porte e account.",
            "Servidor de intercambio, puertos y cuentas.",
            "Serveur d’échange, ports et comptes.",
            "Servidor de troca, portas e contas.",
            "خادم التبادل والمنافذ والحسابات.",
            "एक्सचेंज सर्वर, पोर्ट और खाते।",
            "এক্সচেঞ্জ সার্ভার, পোর্ট ও অ্যাকাউন্ট।",
            "ایکسچینج سرور، پورٹس اور اکاؤنٹس۔",
            "交换服务器、端口和账户。")
        Add("Подключение этого ПК к серверу обмена.",
            "Connect this PC to an exchange server.",
            "Підключення цього ПК до сервера обміну.",
            "Diesen PC mit einem Austauschserver verbinden.",
            "Collega questo PC a un server di scambio.",
            "Conecta este PC a un servidor de intercambio.",
            "Connectez ce PC à un serveur d’échange.",
            "Conecte este PC a um servidor de troca.",
            "توصيل هذا الحاسوب بخادم تبادل.",
            "इस पीसी को एक्सचेंज सर्वर से जोड़ें।",
            "এই পিসিকে এক্সচেঞ্জ সার্ভারে সংযুক্ত করুন।",
            "اس پی سی کو ایکسچینج سرور سے منسلک کریں۔",
            "将此电脑连接到交换服务器。")
        Add("Документация и настройка роутера.",
            "Documentation and router setup.",
            "Документація й налаштування роутера.",
            "Dokumentation und Routereinrichtung.",
            "Documentazione e configurazione del router.",
            "Documentación y configuración del router.",
            "Documentation et configuration du routeur.",
            "Documentação e configuração do roteador.",
            "الوثائق وإعداد الموجّه.",
            "दस्तावेज़ और राउटर सेटअप।",
            "নথি ও রাউটার সেটআপ।",
            "دستاویزات اور راؤٹر کی ترتیب۔",
            "文档和路由器设置。")

        ' --- header ---------------------------------------------------------------

        Add("Откройте папки этого ПК на телефоне - по Wi-Fi или через интернет.",
            "Open this PC's folders on your phone - over Wi-Fi or the internet.",
            "Відкрийте папки цього ПК на телефоні - по Wi-Fi або через інтернет.",
            "Öffnen Sie die Ordner dieses PCs auf Ihrem Telefon - über WLAN oder das Internet.",
            "Apri le cartelle di questo PC sul telefono, via Wi-Fi o internet.",
            "Abre las carpetas de este PC en tu teléfono, por Wi-Fi o por internet.",
            "Ouvrez les dossiers de ce PC sur votre téléphone - en Wi-Fi ou via internet.",
            "Abra as pastas deste PC no celular - por Wi-Fi ou pela internet.",
            "افتح مجلدات هذا الحاسوب على هاتفك - عبر Wi-Fi أو الإنترنت.",
            "इस पीसी के फ़ोल्डर अपने फ़ोन पर खोलें - Wi-Fi या इंटरनेट के ज़रिए।",
            "এই পিসির ফোল্ডারগুলি আপনার ফোনে খুলুন - Wi-Fi বা ইন্টারনেটের মাধ্যমে।",
            "اس پی سی کے فولڈرز اپنے فون پر کھولیں - Wi-Fi یا انٹرنیٹ کے ذریعے۔",
            "在手机上打开这台电脑的文件夹 - 通过 Wi-Fi 或互联网。")

        Add("Поделиться",
            "Share", "Поділитися", "Teilen", "Condividi", "Compartir", "Partager", "Compartilhar",
            "مشاركة", "साझा करें", "শেয়ার করুন", "شیئر کریں", "共享")

        ' The Android product's name is not settled (ticket 111 Q-4): user text says "the Android app".
        Add("Приложение для Android",
            "Android app", "Застосунок для Android",
            "Android-App", "App per Android",
            "Aplicación para Android", "Application Android",
            "Aplicativo para Android", "تطبيق Android",
            "Android ऐप", "Android অ্যাপ",
            "Android ایپ", "Android 应用")

        Add("Как публиковать папки (сайт)",
            "How to publish folders (website)", "Як публікувати папки (сайт)",
            "Ordner freigeben - Anleitung (Website)", "Come pubblicare le cartelle (sito)",
            "Cómo publicar carpetas (sitio web)", "Comment publier des dossiers (site web)",
            "Como publicar pastas (site)", "كيفية نشر المجلدات (الموقع)",
            "फ़ोल्डर कैसे प्रकाशित करें (वेबसाइट)", "কীভাবে ফোল্ডার প্রকাশ করবেন (ওয়েবসাইট)",
            "فولڈرز کیسے شائع کریں (ویب سائٹ)", "如何发布文件夹（网站）")

        ' Links to the media exchange portal (the shared section of the product family, on the Android
        ' app's site): one for the start page, one for each place that has a page of its own.
        Add("Портал обмена медиа",
            "Media exchange portal", "Портал обміну медіа",
            "Portal für Medienaustausch", "Portale per lo scambio di media",
            "Portal de intercambio de medios", "Portail d'échange de médias",
            "Portal de troca de mídia", "بوابة تبادل الوسائط",
            "मीडिया आदान-प्रदान पोर्टल", "মিডিয়া বিনিময় পোর্টাল",
            "میڈیا تبادلہ پورٹل", "媒体交换门户")
        Add("Доступ из дома и из других сетей (портал)",
            "Access from home and other networks (portal)", "Доступ з дому та з інших мереж (портал)",
            "Zugriff von zu Hause und aus anderen Netzen (Portal)", "Accesso da casa e da altre reti (portale)",
            "Acceso desde casa y desde otras redes (portal)", "Accès depuis la maison et depuis d'autres réseaux (portail)",
            "Acesso de casa e de outras redes (portal)", "الوصول من المنزل ومن شبكات أخرى (البوابة)",
            "घर से और अन्य नेटवर्क से पहुँच (पोर्टल)", "বাড়ি ও অন্য নেটওয়ার্ক থেকে অ্যাক্সেস (পোর্টাল)",
            "گھر اور دوسرے نیٹ ورکس سے رسائی (پورٹل)", "从家中和其他网络访问（门户）")
        Add("ПК как постоянный сервер (портал)",
            "A PC as an always-on server (portal)", "ПК як постійний сервер (портал)",
            "PC als ständig laufender Server (Portal)", "Il PC come server sempre attivo (portale)",
            "El PC como servidor siempre activo (portal)", "Le PC comme serveur toujours actif (portail)",
            "O PC como servidor sempre ligado (portal)", "الحاسوب كخادم دائم التشغيل (البوابة)",
            "पीसी हमेशा चालू सर्वर के रूप में (पोर्टल)", "পিসি সর্বদা চালু সার্ভার হিসেবে (পোর্টাল)",
            "پی سی بطور ہمیشہ چلنے والا سرور (پورٹل)", "电脑作为常开服务器（门户）")
        Add("Как устроен сервер обмена (портал)",
            "How the exchange server works (portal)", "Як влаштований сервер обміну (портал)",
            "So funktioniert der Austauschserver (Portal)", "Come funziona il server di scambio (portale)",
            "Cómo funciona el servidor de intercambio (portal)", "Comment fonctionne le serveur d'échange (portail)",
            "Como funciona o servidor de troca (portal)", "كيف يعمل خادم التبادل (البوابة)",
            "आदान-प्रदान सर्वर कैसे काम करता है (पोर्टल)", "বিনিময় সার্ভার কীভাবে কাজ করে (পোর্টাল)",
            "تبادلہ سرور کیسے کام کرتا ہے (پورٹل)", "交换服务器的工作方式（门户）")
        Add("Как удалить учётную запись (портал)",
            "How to delete an account (portal)", "Як видалити обліковий запис (портал)",
            "Konto löschen (Portal)", "Come eliminare un account (portale)",
            "Cómo eliminar una cuenta (portal)", "Comment supprimer un compte (portail)",
            "Como excluir uma conta (portal)", "كيفية حذف الحساب (البوابة)",
            "खाता कैसे हटाएँ (पोर्टल)", "কীভাবে অ্যাকাউন্ট মুছবেন (পোর্টাল)",
            "اکاؤنٹ کیسے حذف کریں (پورٹل)", "如何删除账户（门户）")

        Add("Живая трансляция (портал)",
            "Live broadcast (portal)", "Жива трансляція (портал)",
            "Live-Übertragung (Portal)", "Trasmissione dal vivo (portale)",
            "Transmisión en vivo (portal)", "Diffusion en direct (portail)",
            "Transmissão ao vivo (portal)", "بث مباشر (البوابة)",
            "लाइव प्रसारण (पोर्टल)", "লাইভ সম্প্রচার (পোর্টাল)",
            "لائیو نشریات (پورٹل)", "实时广播（门户）")
        Add("Облачные хранилища (портал)",
            "Cloud storage (portal)", "Хмарні сховища (портал)",
            "Cloud-Speicher (Portal)", "Archiviazione cloud (portale)",
            "Almacenamiento en la nube (portal)", "Stockage cloud (portail)",
            "Armazenamento em nuvem (portal)", "التخزين السحابي (البوابة)",
            "क्लाउड स्टोरेज (पोर्टल)", "ক্লাউড স্টোরেজ (পোর্টাল)",
            "کلاؤڈ اسٹوریج (پورٹل)", "云存储（门户）")
        Add("Редакции продукта (портал)",
            "Product editions (portal)", "Редакції продукту (портал)",
            "Produkteditionen (Portal)", "Edizioni del prodotto (portale)",
            "Ediciones del producto (portal)", "Éditions du produit (portail)",
            "Edições do produto (portal)", "إصدارات المنتج (البوابة)",
            "उत्पाद संस्करण (पोर्टल)", "পণ্য সংস্করণ (পোর্টাল)",
            "پروڈکٹ کے ایڈیشن (پورٹل)", "产品版本（门户）")

        Add("Инструкция для моей модели роутера",
            "Guide for my router model", "Інструкція для моєї моделі роутера",
            "Anleitung für mein Routermodell", "Guida per il mio modello di router",
            "Guía para mi modelo de router", "Guide pour mon modèle de routeur",
            "Guia para o meu modelo de roteador", "دليل لطراز الموجّه لديّ",
            "मेरे राउटर मॉडल के लिए मार्गदर्शिका", "আমার রাউটার মডেলের নির্দেশিকা",
            "میرے روٹر ماڈل کے لیے رہنما", "适用于我的路由器型号的指南")

        ' --- the server grid ------------------------------------------------------

        Add("Доступ с Android",
            "Android access", "Доступ з Android", "Android-Zugriff", "Accesso da Android",
            "Acceso desde Android", "Accès depuis Android", "Acesso a partir do Android",
            "الوصول من Android", "Android से पहुँच", "Android থেকে অ্যাক্সেস",
            "Android سے رسائی", "Android 访问")

        Add("Через интернет:",
            "Via internet:", "Через інтернет:", "Über das Internet:", "Via internet:",
            "Por internet:", "Via internet :", "Pela internet:",
            "عبر الإنترنت:", "इंटरनेट के ज़रिए:", "ইন্টারনেটের মাধ্যমে:", "انٹرنیٹ کے ذریعے:", "通过互联网：")

        Add("Дома (Wi-Fi):",
            "Home (Wi-Fi):", "Удома (Wi-Fi):", "Zu Hause (WLAN):", "A casa (Wi-Fi):",
            "En casa (Wi-Fi):", "À la maison (Wi-Fi) :", "Em casa (Wi-Fi):",
            "في المنزل (Wi-Fi):", "घर पर (Wi-Fi):", "বাড়িতে (Wi-Fi):", "گھر پر (Wi-Fi):", "在家（Wi-Fi）：")

        Add("IPv6:",
            "IPv6:", "IPv6:", "IPv6:", "IPv6:", "IPv6:", "IPv6 :", "IPv6:",
            "IPv6:", "IPv6:", "IPv6:", "IPv6:", "IPv6：")

        Add("Ключ узла:",
            "Host key:", "Ключ вузла:", "Hostschlüssel:", "Chiave host:", "Clave del host:",
            "Clé de l'hôte :", "Chave do host:", "مفتاح المضيف:", "होस्ट कुंजी:",
            "হোস্ট কী:", "ہوسٹ کی:", "主机密钥：")

        Add("Логин:",
            "Login:", "Логін:", "Benutzername:", "Utente:", "Usuario:", "Identifiant :",
            "Usuário:", "اسم المستخدم:", "लॉगिन:", "লগইন:", "لاگ اِن:", "用户名：")

        Add("Пароль:",
            "Password:", "Пароль:", "Kennwort:", "Password:", "Contraseña:", "Mot de passe :",
            "Senha:", "كلمة المرور:", "पासवर्ड:", "পাসওয়ার্ড:", "پاس ورڈ:", "密码：")

        Add("Проверить доступ из интернета",
            "Test internet access", "Перевірити доступ з інтернету", "Internetzugriff testen",
            "Verifica l'accesso da internet", "Comprobar el acceso desde internet",
            "Tester l'accès depuis internet", "Testar o acesso pela internet",
            "اختبار الوصول من الإنترنت", "इंटरनेट पहुँच जाँचें", "ইন্টারনেট অ্যাক্সেস পরীক্ষা করুন",
            "انٹرنیٹ رسائی جانچیں", "测试互联网访问")

        Add("Как настроить доступ через интернет",
            "How to set up internet access", "Як налаштувати доступ через інтернет",
            "Internetzugriff einrichten", "Come configurare l'accesso da internet",
            "Cómo configurar el acceso desde internet", "Comment configurer l'accès internet",
            "Como configurar o acesso pela internet", "كيفية إعداد الوصول من الإنترنت",
            "इंटरनेट पहुँच कैसे सेट करें", "কীভাবে ইন্টারনেট অ্যাক্সেস সেট করবেন",
            "انٹرنیٹ رسائی کیسے ترتیب دیں", "如何设置互联网访问")

        ' --- controls -------------------------------------------------------------

        Add("Начать раздачу",
            "Start sharing", "Почати роздачу", "Freigabe starten", "Avvia la condivisione",
            "Iniciar el uso compartido", "Démarrer le partage", "Iniciar o compartilhamento",
            "بدء المشاركة", "साझाकरण शुरू करें", "শেয়ারিং শুরু করুন", "شیئرنگ شروع کریں", "开始共享")

        Add("Остановить раздачу",
            "Stop sharing", "Зупинити роздачу", "Freigabe stoppen", "Ferma la condivisione",
            "Detener el uso compartido", "Arrêter le partage", "Parar o compartilhamento",
            "إيقاف المشاركة", "साझाकरण रोकें", "শেয়ারিং বন্ধ করুন", "شیئرنگ روکیں", "停止共享")

        Add("Запускать при входе в Windows",
            "Start at Windows logon", "Запускати при вході в Windows",
            "Beim Windows-Anmelden starten", "Avvia all'accesso a Windows",
            "Iniciar al iniciar sesión en Windows", "Démarrer à l'ouverture de session Windows",
            "Iniciar ao entrar no Windows", "التشغيل عند تسجيل الدخول إلى Windows",
            "Windows लॉगऑन पर शुरू करें", "Windows লগঅনে চালু করুন",
            "Windows لاگ اِن پر شروع کریں", "Windows 登录时启动")

        Add("Открывать окно менеджера при запуске",
            "Open the manager window at startup", "Відкривати вікно менеджера під час запуску",
            "Managerfenster beim Start öffnen", "Apri la finestra del gestore all'avvio",
            "Abrir la ventana del gestor al iniciar", "Ouvrir la fenêtre du gestionnaire au démarrage",
            "Abrir a janela do gerenciador na inicialização", "فتح نافذة المدير عند بدء التشغيل",
            "स्टार्टअप पर प्रबंधक विंडो खोलें", "চালুর সময় ম্যানেজার উইন্ডো খুলুন",
            "اسٹارٹ اپ پر مینیجر ونڈو کھولیں", "启动时打开管理器窗口")

        Add("Запуск вручную всегда открывает окно. Без галочки запуск от другой программы оставляет только значок рядом с часами - окно открывается двойным щелчком по нему. С галочкой окно открывается сразу.",
            "Starting the program manually always opens the window. With this off, starting from another program leaves only the tray icon - double-click it to open the window. With it on, the window opens right away.",
            "Запуск вручну завжди відкриває вікно. Без галочки запуск від іншої програми залишає лише значок біля годинника - вікно відкривається подвійним клацанням по ньому. З галочкою вікно відкривається одразу.",
            "Ein manueller Start öffnet das Fenster immer. Ohne Häkchen hinterlässt der Start durch ein anderes Programm nur das Symbol im Infobereich - ein Doppelklick öffnet das Fenster. Mit Häkchen öffnet sich das Fenster sofort.",
            "L'avvio manuale apre sempre la finestra. Se disattivato, l'avvio da un altro programma lascia solo l'icona nell'area di notifica: doppio clic per aprire la finestra. Se attivo, la finestra si apre subito.",
            "El inicio manual siempre abre la ventana. Si está desactivado, el inicio desde otro programa deja solo el icono de la bandeja: haz doble clic para abrir la ventana. Si está activado, la ventana se abre de inmediato.",
            "Un démarrage manuel ouvre toujours la fenêtre. Sans cette case, le démarrage depuis un autre programme ne laisse que l'icône dans la zone de notification - double-cliquez pour ouvrir la fenêtre. Avec la case, la fenêtre s'ouvre aussitôt.",
            "Abrir manualmente sempre mostra a janela. Sem esta opção, a inicialização por outro programa deixa apenas o ícone na área de notificação - dê um clique duplo nele para abrir a janela. Com ela, a janela abre imediatamente.",
            "التشغيل اليدوي يفتح النافذة دائمًا. بدون هذا الخيار، يترك التشغيل من برنامج آخر أيقونة شريط المهام فقط - انقر عليها نقرًا مزدوجًا لفتح النافذة. ومع تفعيله تُفتح النافذة فورًا.",
            "मैन्युअल रूप से शुरू करने पर विंडो हमेशा खुलती है। यह बंद होने पर किसी अन्य प्रोग्राम से शुरू करने पर केवल ट्रे आइकन दिखता है - विंडो खोलने के लिए उस पर डबल-क्लिक करें। चालू होने पर विंडो तुरंत खुल जाती है।",
            "ম্যানুয়ালি চালু করলে উইন্ডো সবসময় খোলে। এটি বন্ধ থাকলে অন্য কোনো প্রোগ্রাম থেকে চালু করলে কেবল ট্রে আইকন দেখা যায় - উইন্ডো খুলতে সেটিতে ডাবল-ক্লিক করুন। চালু থাকলে উইন্ডো সঙ্গে সঙ্গে খোলে।",
            "دستی طور پر شروع کرنے پر ونڈو ہمیشہ کھلتی ہے۔ یہ بند ہو تو کسی دوسرے پروگرام سے شروع کرنے پر صرف ٹرے آئیکن نظر آتا ہے - ونڈو کھولنے کے لیے اس پر ڈبل کلک کریں۔ آن ہونے پر ونڈو فوراً کھل جاتی ہے۔",
            "手动启动时始终会打开窗口。关闭时，由其他程序启动只会留下托盘图标 - 双击即可打开窗口。开启后窗口会立即打开。")

        Add("Макс. одновременных подключений:",
            "Max simultaneous connections:", "Макс. одночасних з'єднань:",
            "Max. gleichzeitige Verbindungen:", "Connessioni simultanee max:",
            "Máx. de conexiones simultáneas:", "Connexions simultanées max :",
            "Máx. de conexões simultâneas:", "الحد الأقصى للاتصالات المتزامنة:",
            "अधिकतम एक साथ कनेक्शन:", "সর্বাধিক একযোগে সংযোগ:",
            "زیادہ سے زیادہ بیک وقت کنکشنز:", "最大并发连接数：")

        Add("Сколько устройств могут быть подключены одновременно. По умолчанию 10; можно от 1 до 99999. Значение меньше 2 может кратко отклонять переподключение телефона.",
            "How many devices may be connected at once. Default 10; anything from 1 to 99999. Below 2 can briefly refuse a phone's reconnect.",
            "Скільки пристроїв можуть бути підключені одночасно. За замовчуванням 10; можна від 1 до 99999. Значення менше 2 може ненадовго відхиляти перепідключення телефона.",
            "Wie viele Geräte gleichzeitig verbunden sein dürfen. Standard 10; erlaubt sind 1 bis 99999. Unter 2 kann ein erneutes Verbinden des Telefons kurz abgewiesen werden.",
            "Quanti dispositivi possono essere connessi contemporaneamente. Predefinito 10; da 1 a 99999. Sotto 2 la riconnessione del telefono può essere brevemente rifiutata.",
            "Cuántos dispositivos pueden estar conectados a la vez. Por defecto 10; de 1 a 99999. Por debajo de 2 puede rechazar brevemente la reconexión del teléfono.",
            "Combien d'appareils peuvent être connectés en même temps. Par défaut 10 ; de 1 à 99999. En dessous de 2, la reconnexion du téléphone peut être brièvement refusée.",
            "Quantos dispositivos podem estar conectados ao mesmo tempo. Padrão: 10; de 1 a 99999. Abaixo de 2, a reconexão do celular pode ser recusada por breves instantes.",
            "عدد الأجهزة التي يمكن أن تتصل في الوقت نفسه. القيمة الافتراضية 10؛ ويسمح بالقيم من 1 إلى 99999. وأقل من 2 قد يرفض إعادة اتصال الهاتف لفترة قصيرة.",
            "एक साथ कितने उपकरण जुड़े रह सकते हैं। डिफ़ॉल्ट 10; 1 से 99999 तक। 2 से कम होने पर फ़ोन का पुनः कनेक्शन थोड़ी देर के लिए अस्वीकृत हो सकता है।",
            "একসাথে কতগুলি ডিভাইস সংযুক্ত থাকতে পারে। ডিফল্ট ১০; ১ থেকে ৯৯৯৯৯ পর্যন্ত। ২-এর কম হলে ফোনের পুনঃসংযোগ কিছুক্ষণের জন্য প্রত্যাখ্যাত হতে পারে।",
            "بیک وقت کتنے آلات جڑے رہ سکتے ہیں۔ پہلے سے طے شدہ 10؛ 1 سے 99999 تک۔ 2 سے کم پر فون کا دوبارہ کنکشن مختصر وقت کے لیے مسترد ہو سکتا ہے۔",
            "可同时连接的设备数量。默认 10；可设 1 至 99999。小于 2 时，手机重新连接可能被短暂拒绝。")

        Add("Подобрать свободный",
            "Find a free one", "Підібрати вільний", "Freien suchen", "Trova una libera",
            "Buscar uno libre", "En trouver un libre", "Encontrar uma livre",
            "اختيار منفذ متاح", "कोई खाली चुनें", "একটি খালি খুঁজুন",
            "کوئی خالی تلاش کریں", "查找空闲端口")

        ' --- usage counters -------------------------------------------------------

        Add("Статистика раздачи",
            "Usage", "Статистика роздачі", "Nutzung", "Utilizzo", "Uso", "Utilisation",
            "Uso", "الاستخدام", "उपयोग", "ব্যবহার", "استعمال", "使用统计")

        Add("Последнее подключение:",
            "Last connection:", "Останнє підключення:", "Letzte Verbindung:", "Ultima connessione:",
            "Última conexión:", "Dernière connexion :", "Última conexão:",
            "آخر اتصال:", "अंतिम कनेक्शन:", "সর্বশেষ সংযোগ:", "آخری کنکشن:", "最近连接：")

        Add("Подключений:",
            "Connections:", "З'єднань:", "Verbindungen:", "Connessioni:", "Conexiones:",
            "Connexions :", "Conexões:", "الاتصالات:", "कनेक्शन:", "সংযোগ:", "کنکشنز:", "连接数：")

        Add("Файлов отдано:",
            "Files served:", "Файлів віддано:", "Ausgelieferte Dateien:", "File serviti:",
            "Archivos servidos:", "Fichiers servis :", "Arquivos servidos:",
            "الملفات المُقدَّمة:", "भेजी गई फ़ाइलें:", "প্রদত্ত ফাইল:", "بھیجی گئی فائلیں:", "已提供文件数：")

        Add("Считается каждый сеанс связи. Один телефон может подключаться несколько раз (проверка доступа, просмотр файла, переподключение).",
            "Counts each connection session. One phone can connect several times (reachability check, opening a file, reconnects).",
            "Рахується кожен сеанс зв'язку. Один телефон може підключатися кілька разів (перевірка доступу, перегляд файлу, перепідключення).",
            "Gezählt wird jede Verbindungssitzung. Ein Telefon kann sich mehrfach verbinden (Erreichbarkeitsprüfung, Datei öffnen, erneutes Verbinden).",
            "Viene contata ogni sessione di connessione. Un solo telefono può connettersi più volte (verifica di raggiungibilità, apertura di un file, riconnessioni).",
            "Se cuenta cada sesión de conexión. Un mismo teléfono puede conectarse varias veces (comprobación de acceso, abrir un archivo, reconexiones).",
            "Chaque session de connexion est comptée. Un même téléphone peut se connecter plusieurs fois (test d'accessibilité, ouverture d'un fichier, reconnexions).",
            "Cada sessão de conexão é contada. Um mesmo celular pode se conectar várias vezes (verificação de acesso, abertura de um arquivo, reconexões).",
            "تُحتسب كل جلسة اتصال. وقد يتصل هاتف واحد عدة مرات (فحص إمكانية الوصول، فتح ملف، إعادة الاتصال).",
            "हर कनेक्शन सत्र गिना जाता है। एक ही फ़ोन कई बार जुड़ सकता है (पहुँच जाँच, फ़ाइल खोलना, पुनः कनेक्शन)।",
            "প্রতিটি সংযোগ সেশন গণনা করা হয়। একই ফোন একাধিকবার সংযুক্ত হতে পারে (অ্যাক্সেস যাচাই, ফাইল খোলা, পুনঃসংযোগ)।",
            "ہر کنکشن سیشن شمار ہوتا ہے۔ ایک ہی فون کئی بار جڑ سکتا ہے (رسائی جانچ، فائل کھولنا، دوبارہ کنکشن)۔",
            "统计每一次连接会话。同一部手机可能连接多次（可达性检测、打开文件、重新连接）。")

        Add("ещё не было",
            "never", "ще не було", "noch nie", "mai", "nunca", "jamais", "nunca",
            "لم يحدث بعد", "अभी तक नहीं", "এখনও হয়নি", "ابھی تک نہیں", "尚未发生")

        Add("всего {0} (с запуска {1})",
            "{0} total ({1} since start)", "усього {0} (з запуску {1})",
            "insgesamt {0} ({1} seit dem Start)", "{0} in totale ({1} dall'avvio)",
            "{0} en total ({1} desde el inicio)", "{0} au total ({1} depuis le démarrage)",
            "{0} no total ({1} desde o início)", "الإجمالي {0} ({1} منذ البدء)",
            "कुल {0} (शुरू से {1})", "মোট {0} (শুরু থেকে {1})",
            "کل {0} (آغاز سے {1})", "共 {0}（启动以来 {1}）")

        ' --- shared folders -------------------------------------------------------

        Add("Общие папки",
            "Shared folders", "Спільні папки", "Freigegebene Ordner", "Cartelle condivise",
            "Carpetas compartidas", "Dossiers partagés", "Pastas compartilhadas",
            "المجلدات المشتركة", "साझा फ़ोल्डर", "শেয়ার করা ফোল্ডার", "مشترکہ فولڈرز", "共享文件夹")

        Add("Добавить папку..",
            "Add folder..", "Додати папку..", "Ordner hinzufügen..", "Aggiungi cartella..",
            "Añadir carpeta..", "Ajouter un dossier..", "Adicionar pasta..",
            "إضافة مجلد..", "फ़ोल्डर जोड़ें..", "ফোল্ডার যোগ করুন..", "فولڈر شامل کریں..", "添加文件夹..")

        Add("+ Текущая",
            "+ Current", "+ Поточна", "+ Aktueller", "+ Corrente", "+ Actual", "+ Actuel",
            "+ Atual", "+ الحالي", "+ वर्तमान", "+ বর্তমান", "+ موجودہ", "+ 当前")

        Add("+ Текущая: {0}",
            "+ Current: {0}", "+ Поточна: {0}", "+ Aktueller: {0}", "+ Corrente: {0}", "+ Actual: {0}", "+ Actuel : {0}",
            "+ Atual: {0}", "+ الحالي: {0}", "+ वर्तमान: {0}", "+ বর্তমান: {0}", "+ موجودہ: {0}", "+ 当前：{0}")

        Add("Убрать",
            "Remove", "Прибрати", "Entfernen", "Rimuovi", "Quitar", "Retirer", "Remover",
            "إزالة", "हटाएँ", "সরান", "ہٹائیں", "移除")

        Add("Редактировать",
            "Edit", "Редагувати", "Bearbeiten", "Modifica", "Editar", "Modifier",
            "Editar", "تعديل", "संपादित करें", "সম্পাদনা", "ترمیم", "编辑")


        Add("Тип",
            "Type", "Тип", "Typ", "Tipo", "Tipo", "Type", "Tipo",
            "النوع", "प्रकार", "ধরন", "قسم", "类型")

        Add("Папка",
            "Folder", "Папка", "Ordner", "Cartella", "Carpeta", "Dossier", "Pasta",
            "المجلد", "फ़ोल्डर", "ফোল্ডার", "فولڈر", "文件夹")

        Add("Выберите папку, которую хотите открыть на телефоне",
            "Choose the folder to open on the phone", "Виберіть папку, яку хочете відкрити на телефоні",
            "Wählen Sie den Ordner, der auf dem Telefon geöffnet werden soll",
            "Scegli la cartella da aprire sul telefono", "Elige la carpeta que quieres abrir en el teléfono",
            "Choisissez le dossier à ouvrir sur le téléphone", "Escolha a pasta a abrir no celular",
            "اختر المجلد الذي تريد فتحه على الهاتف", "वह फ़ोल्डर चुनें जिसे फ़ोन पर खोलना है",
            "ফোনে যে ফোল্ডারটি খুলতে চান তা বেছে নিন", "وہ فولڈر منتخب کریں جسے فون پر کھولنا ہے",
            "选择要在手机上打开的文件夹")

        Add("Эта папка уже в списке.",
            "That folder is already in the list.", "Ця папка вже в списку.",
            "Dieser Ordner steht bereits in der Liste.", "Quella cartella è già nell'elenco.",
            "Esa carpeta ya está en la lista.", "Ce dossier est déjà dans la liste.",
            "Essa pasta já está na lista.", "هذا المجلد موجود بالفعل في القائمة.",
            "यह फ़ोल्डर पहले से सूची में है।", "এই ফোল্ডারটি ইতিমধ্যেই তালিকায় আছে।",
            "یہ فولڈر پہلے ہی فہرست میں ہے۔", "该文件夹已在列表中。")

        ' --- server-features gate -------------------------------------------------

        Add("Функции сервера выключены",
            "Server features are off", "Функції сервера вимкнено", "Serverfunktionen sind aus",
            "Le funzioni server sono disattivate", "Las funciones de servidor están desactivadas",
            "Les fonctions serveur sont désactivées", "As funções de servidor estão desativadas",
            "وظائف الخادم متوقفة", "सर्वर सुविधाएँ बंद हैं", "সার্ভার বৈশিষ্ট্য বন্ধ",
            "سرور خصوصیات بند ہیں", "服务器功能已关闭")

        Add("Общий доступ к папкам запускает небольшую локальную службу и требует одного разрешения сетевого доступа Windows (один раз, с правами администратора). Пока это не включено, программа ничего не раздаёт.",
            "Folder sharing runs a small local service and needs one Windows network-access permission (once, as administrator). Until enabled, nothing is shared.",
            "Спільний доступ до папок запускає невелику локальну службу і потребує одного дозволу мережевого доступу Windows (один раз, з правами адміністратора). Поки це не ввімкнено, програма нічого не роздає.",
            "Die Ordnerfreigabe startet einen kleinen lokalen Dienst und benötigt eine Windows-Netzwerkfreigabe (einmalig, als Administrator). Bis zur Aktivierung wird nichts freigegeben.",
            "La condivisione delle cartelle avvia un piccolo servizio locale e richiede un'autorizzazione di accesso di rete di Windows (una volta, come amministratore). Finché non è attiva, non viene condiviso nulla.",
            "El uso compartido de carpetas inicia un pequeño servicio local y necesita un permiso de acceso de red de Windows (una vez, como administrador). Hasta activarlo, no se comparte nada.",
            "Le partage de dossiers lance un petit service local et nécessite une autorisation d'accès réseau dans Windows (une seule fois, en tant qu'administrateur). Tant qu'il n'est pas activé, rien n'est partagé.",
            "O compartilhamento de pastas inicia um pequeno serviço local e precisa de uma permissão de acesso de rede do Windows (uma vez, como administrador). Até ser ativado, nada é compartilhado.",
            "تشغّل مشاركة المجلدات خدمة محلية صغيرة وتحتاج إلى إذن وصول واحد إلى الشبكة في Windows (مرة واحدة، بصلاحيات المسؤول). وإلى أن تُفعَّل، لا تتم مشاركة أي شيء.",
            "फ़ोल्डर साझाकरण एक छोटी स्थानीय सेवा चलाता है और Windows नेटवर्क पहुँच की एक अनुमति माँगता है (एक बार, व्यवस्थापक के रूप में)। सक्षम होने तक कुछ भी साझा नहीं होता।",
            "ফোল্ডার শেয়ারিং একটি ছোট স্থানীয় পরিষেবা চালায় এবং Windows নেটওয়ার্ক অ্যাক্সেসের একটি অনুমতি প্রয়োজন (একবার, প্রশাসক হিসেবে)। চালু না হওয়া পর্যন্ত কিছুই শেয়ার হয় না।",
            "فولڈر شیئرنگ ایک چھوٹی مقامی سروس چلاتی ہے اور Windows نیٹ ورک رسائی کی ایک اجازت مانگتی ہے (ایک بار، ایڈمنسٹریٹر کے طور پر)۔ فعال ہونے تک کچھ بھی شیئر نہیں ہوتا۔",
            "文件夹共享会运行一个小型本地服务，并需要一条 Windows 网络访问许可（仅一次，需管理员权限）。未启用前不会共享任何内容。")

        Add("Включить функции сервера..",
            "Enable server features..", "Увімкнути функції сервера..", "Serverfunktionen aktivieren..",
            "Attiva le funzioni server..", "Activar las funciones de servidor..",
            "Activer les fonctions serveur..", "Ativar as funções de servidor..",
            "تفعيل وظائف الخادم..", "सर्वर सुविधाएँ सक्षम करें..", "সার্ভার বৈশিষ্ট্য চালু করুন..",
            "سرور خصوصیات فعال کریں..", "启用服务器功能..")

        ' --- status lines ---------------------------------------------------------

        Add("Копировать в буфер",
            "Copy to clipboard", "Копіювати в буфер", "In die Zwischenablage kopieren",
            "Copia negli appunti", "Copiar al portapapeles", "Copier dans le presse-papiers",
            "Copiar para a área de transferência", "نسخ إلى الحافظة",
            "क्लिपबोर्ड पर कॉपी करें", "ক্লিপবোর্ডে কপি করুন", "کلپ بورڈ پر کاپی کریں", "复制到剪贴板")

        Add("Скопировано в буфер.",
            "Copied to clipboard.", "Скопійовано в буфер.", "In die Zwischenablage kopiert.",
            "Copiato negli appunti.", "Copiado al portapapeles.", "Copié dans le presse-papiers.",
            "Copiado para a área de transferência.", "تم النسخ إلى الحافظة.",
            "क्लिपबोर्ड पर कॉपी हो गया।", "ক্লিপবোর্ডে কপি হয়েছে।", "کلپ بورڈ پر کاپی ہو گیا۔", "已复制到剪贴板。")

        Add("определяется..",
            "detecting..", "визначається..", "wird ermittelt..", "rilevamento..",
            "detectando..", "détection..", "detectando..",
            "جارٍ التحديد..", "पहचाना जा रहा है..", "শনাক্ত করা হচ্ছে..", "معلوم کیا جا رہا ہے..", "检测中..")

        Add("за CGNAT (недоступно)",
            "behind CGNAT (unreachable)", "за CGNAT (недоступно)", "hinter CGNAT (nicht erreichbar)",
            "dietro CGNAT (non raggiungibile)", "detrás de CGNAT (inaccesible)",
            "derrière un CGNAT (injoignable)", "atrás de CGNAT (inalcançável)",
            "خلف CGNAT (غير متاح)", "CGNAT के पीछे (पहुँच नहीं)", "CGNAT-এর পিছনে (পৌঁছানো যায় না)",
            "CGNAT کے پیچھے (ناقابلِ رسائی)", "位于 CGNAT 之后（不可达）")

        Add("адрес неизвестен",
            "address unknown", "адреса невідома", "Adresse unbekannt", "indirizzo sconosciuto",
            "dirección desconocida", "adresse inconnue", "endereço desconhecido",
            "العنوان غير معروف", "पता अज्ञात", "ঠিকানা অজানা", "پتہ نامعلوم", "地址未知")

        Add("Компонент общего доступа не найден - переустановите приложение.",
            "The sharing component is missing - reinstall the app.",
            "Компонент спільного доступу не знайдено - перевстановіть застосунок.",
            "Die Freigabekomponente fehlt - installieren Sie die Anwendung neu.",
            "Il componente di condivisione manca: reinstalla l'applicazione.",
            "Falta el componente de uso compartido: reinstala la aplicación.",
            "Le composant de partage est absent - réinstallez l'application.",
            "O componente de compartilhamento está ausente - reinstale o aplicativo.",
            "مكوّن المشاركة مفقود - أعد تثبيت التطبيق.",
            "साझाकरण घटक अनुपस्थित है - एप्लिकेशन दोबारा स्थापित करें।",
            "শেয়ারিং উপাদানটি অনুপস্থিত - অ্যাপ্লিকেশনটি পুনরায় ইনস্টল করুন।",
            "شیئرنگ جزو غائب ہے - ایپلیکیشن دوبارہ انسٹال کریں۔",
            "缺少共享组件 - 请重新安装应用。")

        Add("Запуск компаньона..",
            "Starting companion..", "Запуск компаньйона..", "Companion wird gestartet..",
            "Avvio del componente companion..", "Iniciando el componente complementario..",
            "Démarrage du composant compagnon..", "Iniciando o componente companion..",
            "جارٍ تشغيل المكوّن المرافق..", "साथी घटक शुरू हो रहा है..",
            "সহযোগী উপাদান চালু হচ্ছে..", "معاون جزو شروع ہو رہا ہے..", "正在启动配套组件..")

        Add("Не удалось связаться с компаньоном.",
            "Could not reach the companion worker.", "Не вдалося зв'язатися з компаньйоном.",
            "Der Companion-Dienst war nicht erreichbar.", "Impossibile contattare il processo companion.",
            "No se pudo contactar con el proceso complementario.",
            "Impossible de joindre le processus compagnon.", "Não foi possível contatar o processo companion.",
            "تعذّر الوصول إلى العملية المرافقة.", "साथी प्रक्रिया से संपर्क नहीं हो सका।",
            "সহযোগী প্রক্রিয়ার সাথে যোগাযোগ করা যায়নি।", "معاون عمل سے رابطہ نہ ہو سکا۔",
            "无法与配套进程通信。")


        Add("Роутер: не определён",
            "Router: unknown", "Роутер: не визначено", "Router: unbekannt", "Router: sconosciuto",
            "Router: desconocido", "Routeur : inconnu", "Roteador: desconhecido",
            "الموجّه: غير معروف", "राउटर: अज्ञात", "রাউটার: অজানা", "روٹر: نامعلوم", "路由器：未知")

        Add("Не удалось определить адрес роутера.",
            "Could not determine the router address.", "Не вдалося визначити адресу роутера.",
            "Die Router-Adresse konnte nicht ermittelt werden.",
            "Impossibile determinare l'indirizzo del router.",
            "No se pudo determinar la dirección del router.",
            "Impossible de déterminer l'adresse du routeur.",
            "Não foi possível determinar o endereço do roteador.",
            "تعذّر تحديد عنوان الموجّه.", "राउटर का पता निर्धारित नहीं हो सका।",
            "রাউটারের ঠিকানা নির্ধারণ করা যায়নি।", "روٹر کا پتہ معلوم نہ ہو سکا۔", "无法确定路由器地址。")

        Add("Модель не определена - открыт общий поиск.",
            "Model unknown - opened a general search.", "Модель не визначено - відкрито загальний пошук.",
            "Modell unbekannt - eine allgemeine Suche wurde geöffnet.",
            "Modello sconosciuto: aperta una ricerca generica.",
            "Modelo desconocido: se abrió una búsqueda general.",
            "Modèle inconnu - une recherche générale a été ouverte.",
            "Modelo desconhecido - foi aberta uma pesquisa geral.",
            "الطراز غير معروف - تم فتح بحث عام.", "मॉडल अज्ञात - सामान्य खोज खोली गई।",
            "মডেল অজানা - সাধারণ অনুসন্ধান খোলা হয়েছে।", "ماڈل نامعلوم - عام تلاش کھولی گئی۔",
            "型号未知 - 已打开通用搜索。")

        Add("Адрес из интернета ещё не определён.",
            "No internet address yet.", "Адресу з інтернету ще не визначено.",
            "Noch keine Internetadresse.", "Nessun indirizzo internet ancora.",
            "Aún no hay dirección de internet.", "Pas encore d'adresse internet.",
            "Ainda sem endereço de internet.", "لا يوجد عنوان إنترنت بعد.",
            "अभी कोई इंटरनेट पता नहीं।", "এখনও কোনো ইন্টারনেট ঠিকানা নেই।",
            "ابھی کوئی انٹرنیٹ پتہ نہیں۔", "尚无互联网地址。")

        Add("Сервер ответил по внешнему адресу {0} - но проверка не покидала вашу сеть.",
            "The server answered on the external address {0} - but the check never left your network.",
            "Сервер відповів на зовнішній адресі {0} - але перевірка не покидала вашу мережу.",
            "Der Server hat unter der externen Adresse {0} geantwortet - die Prüfung hat Ihr Netzwerk aber nie verlassen.",
            "Il server ha risposto all'indirizzo esterno {0}, ma la verifica non ha lasciato la tua rete.",
            "El servidor respondió en la dirección externa {0}, pero la comprobación no salió de tu red.",
            "Le serveur a répondu à l'adresse externe {0} - mais la vérification n'a jamais quitté votre réseau.",
            "O servidor respondeu no endereço externo {0} - mas a verificação nunca saiu da sua rede.",
            "استجاب الخادم على العنوان الخارجي {0} - لكن الفحص لم يغادر شبكتك.",
            "सर्वर ने बाहरी पते {0} पर उत्तर दिया - पर यह जाँच आपके नेटवर्क से बाहर गई ही नहीं।",
            "সার্ভার বাহ্যিক ঠিকানা {0}-এ সাড়া দিয়েছে - তবে পরীক্ষাটি আপনার নেটওয়ার্কের বাইরে যায়নি।",
            "سرور نے بیرونی پتے {0} پر جواب دیا - مگر یہ جانچ آپ کے نیٹ ورک سے باہر گئی ہی نہیں۔",
            "服务器在外部地址 {0} 上作出了响应 - 但这次检查从未离开您的网络。")

        Add("С этого ПК не отвечает. Роутер может не пускать на свой адрес изнутри - проверьте с телефона по мобильной сети.",
            "No answer from this PC. Your router may block its own address from inside - test from the phone on mobile data.",
            "З цього ПК не відповідає. Роутер може не пускати на свою адресу зсередини - перевірте з телефона через мобільну мережу.",
            "Von diesem PC keine Antwort. Ihr Router lässt seine eigene Adresse von innen möglicherweise nicht zu - testen Sie es vom Telefon über Mobilfunk.",
            "Nessuna risposta da questo PC. Il router potrebbe bloccare il proprio indirizzo dall'interno: prova dal telefono in rete mobile.",
            "Sin respuesta desde este PC. El router puede bloquear su propia dirección desde dentro: prueba desde el teléfono con datos móviles.",
            "Aucune réponse depuis ce PC. Votre routeur peut bloquer sa propre adresse depuis l'intérieur - testez depuis le téléphone en données mobiles.",
            "Sem resposta a partir deste PC. O roteador pode bloquear o próprio endereço a partir de dentro - teste com o celular em dados móveis.",
            "لا استجابة من هذا الحاسوب. قد يمنع الموجّه عنوانه الخاص من الداخل - اختبر من الهاتف عبر بيانات الجوال.",
            "इस पीसी से कोई उत्तर नहीं। राउटर भीतर से अपने ही पते को रोक सकता है - मोबाइल डेटा पर फ़ोन से जाँचें।",
            "এই পিসি থেকে কোনো সাড়া নেই। রাউটার ভেতর থেকে নিজের ঠিকানা আটকে দিতে পারে - মোবাইল ডেটায় ফোন থেকে পরীক্ষা করুন।",
            "اس پی سی سے کوئی جواب نہیں۔ روٹر اندر سے اپنے ہی پتے کو روک سکتا ہے - موبائل ڈیٹا پر فون سے جانچیں۔",
            "本机无响应。路由器可能拒绝从内部访问其地址 - 请用手机通过移动数据测试。")

        ' --- internet-access test dialog (Share_Access_Test_Form) -----------------
        ' The verdict lines above are the dialog's headline; these carry the title, the
        ' address under test and the reasoning that never fit into a status line.

        Add("Проверка доступа из интернета",
            "Internet access test", "Перевірка доступу з інтернету", "Test des Internetzugriffs",
            "Verifica dell'accesso da internet", "Comprobación del acceso desde internet",
            "Test de l'accès depuis internet", "Teste do acesso pela internet",
            "اختبار الوصول من الإنترنت", "इंटरनेट पहुँच की जाँच", "ইন্টারনেট অ্যাক্সেস পরীক্ষা",
            "انٹرنیٹ رسائی کی جانچ", "互联网访问测试")

        Add("Проверяемый адрес: {0}",
            "Address tested: {0}", "Адреса, що перевіряється: {0}", "Geprüfte Adresse: {0}",
            "Indirizzo verificato: {0}", "Dirección comprobada: {0}", "Adresse testée : {0}",
            "Endereço testado: {0}", "العنوان المُختبَر: {0}", "जाँचा गया पता: {0}",
            "পরীক্ষিত ঠিকানা: {0}", "جانچا گیا پتہ: {0}", "测试的地址：{0}")

        Add("Запрос ушёл с этого ПК на внешний адрес роутера и вернулся внутрь - так проверяется правило проброса, но не то, пускает ли провайдер входящие подключения снаружи. Окончательно подтвердит только телефон: выключите на нём Wi-Fi, оставьте мобильный интернет и откройте QR-код.",
            "The request left this PC for the router's external address and came straight back inside - that tests the forwarding rule, not whether your provider lets inbound connections in from outside. Only the phone can settle it: turn its Wi-Fi off, leave mobile data on and open the QR code.",
            "Запит пішов з цього ПК на зовнішню адресу роутера і повернувся всередину - так перевіряється правило пробросу, але не те, чи пускає провайдер вхідні підключення ззовні. Остаточно підтвердить лише телефон: вимкніть на ньому Wi-Fi, залиште мобільний інтернет і відкрийте QR-код.",
            "Die Anfrage ging von diesem PC an die externe Adresse des Routers und kam direkt wieder herein - das prüft die Weiterleitungsregel, nicht ob Ihr Anbieter eingehende Verbindungen von außen zulässt. Endgültig klärt das nur das Telefon: WLAN dort ausschalten, mobile Daten anlassen und den QR-Code öffnen.",
            "La richiesta è partita da questo PC verso l'indirizzo esterno del router ed è rientrata subito: così si verifica la regola di inoltro, non se il provider accetta connessioni in ingresso dall'esterno. Solo il telefono può dirlo con certezza: spegni il Wi-Fi, lascia i dati mobili e apri il codice QR.",
            "La petición salió de este PC hacia la dirección externa del router y volvió adentro: eso comprueba la regla de reenvío, no si tu proveedor permite conexiones entrantes desde fuera. Solo el teléfono lo confirma: apaga su Wi-Fi, deja los datos móviles y abre el código QR.",
            "La requête est partie de ce PC vers l'adresse externe du routeur et est revenue à l'intérieur - cela teste la règle de redirection, pas le fait que votre fournisseur laisse entrer les connexions depuis l'extérieur. Seul le téléphone peut trancher : coupez son Wi-Fi, laissez les données mobiles et ouvrez le code QR.",
            "A solicitação saiu deste PC para o endereço externo do roteador e voltou logo para dentro - isso testa a regra de encaminhamento, não se o seu provedor permite a entrada de conexões vindas de fora. Só o celular confirma: desligue o Wi-Fi, deixe os dados móveis ligados e abra o código QR.",
            "خرج الطلب من هذا الحاسوب إلى العنوان الخارجي للموجّه وعاد إلى الداخل مباشرة - وهذا يختبر قاعدة التوجيه، لا ما إذا كان المزوّد يسمح بالاتصالات الواردة من الخارج. الهاتف وحده يحسم الأمر: أوقف Wi-Fi عليه، وأبقِ بيانات الجوال، وافتح رمز QR.",
            "अनुरोध इस पीसी से राउटर के बाहरी पते पर गया और सीधे भीतर लौट आया - इससे फ़ॉरवर्डिंग नियम की जाँच होती है, यह नहीं कि आपका प्रदाता बाहर से आने वाले कनेक्शन भीतर आने देता है या नहीं। निर्णय केवल फ़ोन कर सकता है: उसका Wi-Fi बंद करें, मोबाइल डेटा चालू रखें और QR कोड खोलें।",
            "অনুরোধটি এই পিসি থেকে রাউটারের বাহ্যিক ঠিকানায় গিয়ে সরাসরি ভেতরে ফিরে এসেছে - এতে ফরওয়ার্ডিং নিয়ম যাচাই হয়, আপনার প্রোভাইডার বাইরে থেকে আসা সংযোগ ঢুকতে দেয় কি না তা নয়। কেবল ফোনই এটি নিশ্চিত করতে পারে: তার Wi-Fi বন্ধ করুন, মোবাইল ডেটা চালু রাখুন এবং QR কোড খুলুন।",
            "درخواست اس پی سی سے روٹر کے بیرونی پتے پر گئی اور سیدھی اندر واپس آ گئی - اس سے فارورڈنگ اصول جانچا جاتا ہے، یہ نہیں کہ آپ کا فراہم کنندہ باہر سے آنے والے کنکشنز کو اندر آنے دیتا ہے یا نہیں۔ فیصلہ صرف فون کر سکتا ہے: اس کا Wi-Fi بند کریں، موبائل ڈیٹا چالو رکھیں اور QR کوڈ کھولیں۔",
            "请求从这台电脑发往路由器的外部地址后又直接绕回内部 - 这检验的是转发规则，而不是运营商是否允许来自外部的入站连接。只有手机能给出结论：关掉它的 Wi-Fi，保留移动数据，然后打开二维码。")

        Add("Порт снаружи открыт, но ответила не наша программа. Обычно так бывает, когда правило проброса на роутере ведёт на другое устройство или этот порт занят другой службой. Проверьте правило: внешний порт должен вести на этот ПК и на порт раздачи.",
            "The port is open from outside, but the reply did not come from our program. Usually the forwarding rule on the router points at another device, or another service holds that port. Check the rule: the external port must lead to this PC and to the share port.",
            "Порт ззовні відкритий, але відповіла не наша програма. Зазвичай так буває, коли правило пробросу на роутері веде на інший пристрій або цей порт зайнятий іншою службою. Перевірте правило: зовнішній порт має вести на цей ПК і на порт роздачі.",
            "Der Port ist von außen offen, aber die Antwort kam nicht von unserem Programm. Meist zeigt die Weiterleitungsregel im Router auf ein anderes Gerät, oder ein anderer Dienst belegt diesen Port. Prüfen Sie die Regel: Der externe Port muss auf diesen PC und auf den Freigabeport führen.",
            "La porta è aperta dall'esterno, ma non ha risposto il nostro programma. Di solito la regola di inoltro sul router punta a un altro dispositivo, oppure un altro servizio occupa quella porta. Controlla la regola: la porta esterna deve portare a questo PC e alla porta della condivisione.",
            "El puerto está abierto desde fuera, pero quien respondió no es nuestro programa. Normalmente la regla de redirección del router apunta a otro dispositivo, o ese puerto lo ocupa otro servicio. Revisa la regla: el puerto externo debe llevar a este PC y al puerto del uso compartido.",
            "Le port est ouvert depuis l'extérieur, mais ce n'est pas notre programme qui a répondu. En général, la règle de redirection du routeur pointe vers un autre appareil, ou un autre service occupe ce port. Vérifiez la règle : le port externe doit mener à ce PC et au port du partage.",
            "A porta está aberta de fora, mas quem respondeu não foi o nosso programa. Normalmente a regra de encaminhamento no roteador aponta para outro dispositivo, ou outro serviço ocupa essa porta. Verifique a regra: a porta externa deve levar a este PC e à porta do compartilhamento.",
            "المنفذ مفتوح من الخارج، لكن الذي استجاب ليس برنامجنا. غالبًا ما تشير قاعدة إعادة التوجيه في الموجّه إلى جهاز آخر، أو تشغل خدمة أخرى هذا المنفذ. تحقّق من القاعدة: يجب أن يقود المنفذ الخارجي إلى هذا الحاسوب وإلى منفذ المشاركة.",
            "पोर्ट बाहर से खुला है, पर उत्तर हमारे कार्यक्रम ने नहीं दिया। आमतौर पर राउटर का फ़ॉरवर्डिंग नियम किसी दूसरे उपकरण की ओर जाता है, या उस पोर्ट पर कोई दूसरी सेवा चल रही है। नियम जाँचें: बाहरी पोर्ट इसी पीसी और साझाकरण के पोर्ट तक जाना चाहिए।",
            "পোর্টটি বাইরে থেকে খোলা, কিন্তু সাড়া দিয়েছে আমাদের প্রোগ্রাম নয়। সাধারণত রাউটারের ফরওয়ার্ডিং নিয়ম অন্য ডিভাইসের দিকে যায়, অথবা ওই পোর্টে অন্য কোনো পরিষেবা চলছে। নিয়মটি যাচাই করুন: বাহ্যিক পোর্টটি এই পিসি ও শেয়ারিং পোর্টে যাওয়া উচিত।",
            "پورٹ باہر سے کھلا ہے، مگر جواب ہمارے پروگرام نے نہیں دیا۔ عام طور پر روٹر کا فارورڈنگ اصول کسی دوسرے آلے کی طرف جاتا ہے، یا اس پورٹ پر کوئی اور سروس چل رہی ہے۔ اصول جانچیں: بیرونی پورٹ اسی پی سی اور شیئرنگ پورٹ تک جانا چاہیے۔",
            "端口从外部是开放的，但应答的并不是本程序。通常是路由器的转发规则指向了其他设备，或该端口被别的服务占用。请检查规则：外部端口应指向本机以及共享所用的端口。")

        Add("Проверка идёт с этого же ПК, поэтому она не окончательная: многие роутеры не пускают запрос на свой внешний адрес изнутри домашней сети. Надёжный способ - открыть QR-код на телефоне, выключив на нём Wi-Fi и оставив мобильный интернет. Если и так подключиться не удаётся, настройте проброс порта - кнопка «Как настроить доступ через интернет».",
            "The test runs from this same PC, so it is not conclusive: many routers refuse a request to their own external address from inside the home network. The reliable way is to open the QR code on the phone with its Wi-Fi off and mobile data on. If it still cannot connect, set up port forwarding - the 'How to set up internet access' button.",
            "Перевірка йде з цього ж ПК, тому вона не остаточна: багато роутерів не пускають запит на свою зовнішню адресу зсередини домашньої мережі. Надійний спосіб - відкрити QR-код на телефоні, вимкнувши на ньому Wi-Fi і залишивши мобільний інтернет. Якщо й так підключитися не вдається, налаштуйте проброс порту - кнопка «Як налаштувати доступ через інтернет».",
            "Der Test läuft von diesem PC aus und ist deshalb nicht endgültig: Viele Router lassen eine Anfrage an ihre eigene externe Adresse aus dem Heimnetz heraus nicht zu. Zuverlässig ist es, den QR-Code auf dem Telefon zu öffnen - dort WLAN aus, mobile Daten an. Klappt es auch dann nicht, richten Sie die Portweiterleitung ein - Schaltfläche «Internetzugriff einrichten».",
            "La verifica parte da questo stesso PC, quindi non è definitiva: molti router rifiutano dall'interno della rete di casa una richiesta al proprio indirizzo esterno. Il modo affidabile è aprire il codice QR sul telefono con il Wi-Fi spento e la rete mobile attiva. Se anche così non si collega, configura l'inoltro della porta - pulsante «Come configurare l'accesso da internet».",
            "La comprobación se hace desde este mismo PC, por lo que no es concluyente: muchos routers rechazan desde la red doméstica una petición a su propia dirección externa. Lo fiable es abrir el código QR en el teléfono con el Wi-Fi apagado y los datos móviles activos. Si aun así no conecta, configura la redirección de puerto - botón «Cómo configurar el acceso desde internet».",
            "Le test part de ce même PC, il n'est donc pas concluant : beaucoup de routeurs refusent, depuis le réseau domestique, une requête vers leur propre adresse externe. La méthode fiable est d'ouvrir le code QR sur le téléphone, Wi-Fi coupé et données mobiles activées. Si la connexion échoue encore, configurez la redirection de port - bouton « Comment configurer l'accès internet ».",
            "O teste parte deste mesmo PC, por isso não é conclusivo: muitos roteadores recusam, a partir da rede doméstica, uma solicitação ao seu próprio endereço externo. A forma confiável é abrir o código QR no celular com o Wi-Fi desligado e os dados móveis ligados. Se mesmo assim não conectar, configure o encaminhamento de porta - botão «Como configurar o acesso pela internet».",
            "يجري الاختبار من هذا الحاسوب نفسه، لذا فهو غير حاسم: كثير من الموجّهات ترفض من داخل الشبكة المنزلية أي طلب إلى عنوانها الخارجي. الطريقة الموثوقة هي فتح رمز QR على الهاتف مع إيقاف Wi-Fi وتشغيل بيانات الجوال. وإذا لم يتصل حتى حينها، فاضبط إعادة توجيه المنفذ - زر «كيفية إعداد الوصول من الإنترنت».",
            "जाँच इसी पीसी से चलती है, इसलिए यह अंतिम नहीं है: कई राउटर घरेलू नेटवर्क के भीतर से अपने ही बाहरी पते पर आया अनुरोध नहीं मानते। भरोसेमंद तरीका यह है कि फ़ोन पर Wi-Fi बंद करके और मोबाइल डेटा चालू रखकर QR कोड खोलें। तब भी न जुड़े, तो पोर्ट फ़ॉरवर्डिंग सेट करें - बटन «इंटरनेट पहुँच कैसे सेट करें»।",
            "পরীক্ষাটি এই পিসি থেকেই চলে, তাই এটি চূড়ান্ত নয়: অনেক রাউটার বাড়ির নেটওয়ার্কের ভেতর থেকে নিজের বাহ্যিক ঠিকানায় আসা অনুরোধ গ্রহণ করে না। নির্ভরযোগ্য উপায় হলো ফোনের Wi-Fi বন্ধ রেখে ও মোবাইল ডেটা চালু রেখে QR কোডটি খোলা। তাতেও সংযোগ না হলে পোর্ট ফরওয়ার্ডিং সেট করুন - «কীভাবে ইন্টারনেট অ্যাক্সেস সেট করবেন» বোতাম।",
            "جانچ اسی پی سی سے چلتی ہے، اس لیے یہ حتمی نہیں: بہت سے روٹر گھریلو نیٹ ورک کے اندر سے اپنے ہی بیرونی پتے پر آنے والی درخواست قبول نہیں کرتے۔ قابلِ اعتماد طریقہ یہ ہے کہ فون پر Wi-Fi بند اور موبائل ڈیٹا آن کر کے QR کوڈ کھولیں۔ اگر پھر بھی رابطہ نہ ہو تو پورٹ فارورڈنگ ترتیب دیں - «انٹرنیٹ رسائی کیسے ترتیب دیں» بٹن۔",
            "该测试从本机发起，因此结论并不确定：许多路由器不允许家庭网络内部访问其自身的外部地址。可靠的做法是在手机上关闭 Wi-Fi、开启移动数据后再打开二维码。若仍无法连接，请设置端口转发 - 「如何设置互联网访问」按钮。")

        ' --- share lifecycle ------------------------------------------------------

        Add("Обновляю список папок..",
            "Updating the folder list..", "Оновлюю список папок..", "Ordnerliste wird aktualisiert..",
            "Aggiornamento dell'elenco cartelle..", "Actualizando la lista de carpetas..",
            "Mise à jour de la liste des dossiers..", "Atualizando a lista de pastas..",
            "جارٍ تحديث قائمة المجلدات..", "फ़ोल्डर सूची अपडेट हो रही है..",
            "ফোল্ডার তালিকা হালনাগাদ হচ্ছে..", "فولڈر فہرست اپ ڈیٹ ہو رہی ہے..", "正在更新文件夹列表..")

        Add("Минутку..",
            "One moment..", "Хвилинку..", "Einen Moment..", "Un attimo..", "Un momento..",
            "Un instant..", "Um momento..", "لحظة من فضلك..", "एक क्षण..",
            "এক মুহূর্ত..", "ایک لمحہ..", "请稍候..")

        Add("Останавливаю раздачу..",
            "Stopping sharing..", "Зупиняю роздачу..", "Freigabe wird gestoppt..",
            "Arresto della condivisione..", "Deteniendo el uso compartido..",
            "Arrêt du partage..", "Parando o compartilhamento..",
            "جارٍ إيقاف المشاركة..", "साझाकरण रोका जा रहा है..",
            "শেয়ারিং বন্ধ করা হচ্ছে..", "شیئرنگ روکی جا رہی ہے..", "正在停止共享..")

        Add("Раздача остановлена.",
            "Sharing stopped.", "Роздачу зупинено.", "Freigabe gestoppt.", "Condivisione arrestata.",
            "Uso compartido detenido.", "Partage arrêté.", "Compartilhamento parado.",
            "تم إيقاف المشاركة.", "साझाकरण रुक गया।", "শেয়ারিং বন্ধ হয়েছে।", "شیئرنگ رک گئی۔", "共享已停止。")

        Add("Сначала добавьте папку и отметьте её галочкой.",
            "Add a folder and tick it first.", "Спершу додайте папку й позначте її галочкою.",
            "Fügen Sie zuerst einen Ordner hinzu und setzen Sie das Häkchen.",
            "Aggiungi prima una cartella e spuntala.", "Primero añade una carpeta y márcala.",
            "Ajoutez d'abord un dossier et cochez-le.", "Primeiro adicione uma pasta e marque-a.",
            "أضف مجلدًا أولاً وحدّده بعلامة.", "पहले एक फ़ोल्डर जोड़ें और उस पर निशान लगाएँ।",
            "প্রথমে একটি ফোল্ডার যোগ করে তাতে টিক দিন।", "پہلے ایک فولڈر شامل کریں اور اس پر نشان لگائیں۔",
            "请先添加文件夹并勾选它。")

        Add("Включаю раздачу..",
            "Starting sharing..", "Вмикаю роздачу..", "Freigabe wird gestartet..",
            "Avvio della condivisione..", "Iniciando el uso compartido..",
            "Démarrage du partage..", "Iniciando o compartilhamento..",
            "جارٍ بدء المشاركة..", "साझाकरण शुरू हो रहा है..",
            "শেয়ারিং শুরু হচ্ছে..", "شیئرنگ شروع ہو رہی ہے..", "正在开始共享..")

        Add("Раздача запущена.",
            "Sharing started.", "Роздачу запущено.", "Freigabe gestartet.", "Condivisione avviata.",
            "Uso compartido iniciado.", "Partage démarré.", "Compartilhamento iniciado.",
            "بدأت المشاركة.", "साझाकरण शुरू हो गया।", "শেয়ারিং শুরু হয়েছে।", "شیئرنگ شروع ہو گئی۔", "共享已开始。")

        Add("Запущено, адрес не подтверждён - проверьте брандмауэр/сеть.",
            "Started, address unconfirmed - check firewall/network.",
            "Запущено, адресу не підтверджено - перевірте брандмауер/мережу.",
            "Gestartet, Adresse unbestätigt - prüfen Sie Firewall/Netzwerk.",
            "Avviata, indirizzo non confermato: controlla firewall/rete.",
            "Iniciado, dirección sin confirmar: revisa el cortafuegos o la red.",
            "Démarré, adresse non confirmée - vérifiez le pare-feu/le réseau.",
            "Iniciado, endereço não confirmado - verifique o firewall/rede.",
            "بدأت، والعنوان غير مؤكَّد - تحقّق من جدار الحماية/الشبكة.",
            "शुरू हुआ, पता अपुष्ट - फ़ायरवॉल/नेटवर्क जाँचें।",
            "শুরু হয়েছে, ঠিকানা অনিশ্চিত - ফায়ারওয়াল/নেটওয়ার্ক যাচাই করুন।",
            "شروع ہو گئی، پتہ غیر مصدقہ - فائر وال/نیٹ ورک جانچیں۔",
            "已启动，地址未确认 - 请检查防火墙/网络。")

        Add("Раздача с этого ПК работает",
            "Sharing from this PC is on", "Роздача з цього ПК працює",
            "Die Freigabe von diesem PC läuft", "La condivisione da questo PC è attiva",
            "El uso compartido desde este PC está activo", "Le partage depuis ce PC est actif",
            "O compartilhamento a partir deste PC está ativo", "المشاركة من هذا الحاسوب مفعّلة",
            "इस पीसी से साझाकरण चालू है", "এই পিসি থেকে শেয়ারিং চালু আছে",
            "اس پی سی سے شیئرنگ آن ہے", "本机共享已开启")

        Add("Раздача выключена",
            "Sharing is off", "Роздачу вимкнено", "Die Freigabe ist aus",
            "La condivisione è disattivata", "El uso compartido está desactivado",
            "Le partage est désactivé", "O compartilhamento está desativado",
            "المشاركة متوقفة", "साझाकरण बंद है", "শেয়ারিং বন্ধ", "شیئرنگ بند ہے", "共享已关闭")

        ' --- iconography: names of the state glyph and the section chevrons (spec 027) ---
        Add("Требует внимания",
            "Needs attention", "Потребує уваги", "Erfordert Aufmerksamkeit",
            "Richiede attenzione", "Requiere atención", "Nécessite votre attention",
            "Requer atenção", "يتطلب الانتباه", "ध्यान देने की ज़रूरत है", "মনোযোগ প্রয়োজন",
            "توجہ درکار ہے", "需要注意")
        Add("Развернуть",
            "Expand", "Розгорнути", "Aufklappen", "Espandi", "Expandir", "Développer",
            "Expandir", "توسيع", "विस्तृत करें", "প্রসারিত করুন", "پھیلائیں", "展开")
        Add("Свернуть",
            "Collapse", "Згорнути", "Zuklappen", "Comprimi", "Contraer", "Réduire",
            "Recolher", "طي", "संक्षिप्त करें", "সংকুচিত করুন", "سمیٹیں", "折叠")
        ' The header tools of the main window (WINDOWS-UI section 2 item 3): both act on its groups.
        Add("Развернуть все",
            "Expand all", "Розгорнути всі", "Alle aufklappen", "Espandi tutto", "Expandir todo",
            "Tout développer", "Expandir tudo", "توسيع الكل", "सभी खोलें", "সব খুলুন",
            "سب کھولیں", "全部展开")
        Add("Свернуть все",
            "Collapse all", "Згорнути всі", "Alle zuklappen", "Comprimi tutto", "Contraer todo",
            "Tout réduire", "Recolher tudo", "طي الكل", "सभी समेटें", "সব গুটিয়ে নিন",
            "سب سمیٹیں", "全部折叠")

        Add("Сначала запустите сервер.",
            "Start the server first.", "Спершу запустіть сервер.", "Starten Sie zuerst den Server.",
            "Avvia prima il server.", "Inicia primero el servidor.", "Démarrez d'abord le serveur.",
            "Inicie primeiro o servidor.", "شغّل الخادم أولاً.", "पहले सर्वर शुरू करें।",
            "প্রথমে সার্ভার চালু করুন।", "پہلے سرور شروع کریں۔", "请先启动服务器。")

        ' {0} = ProductNames.CompactForLabel (the hint is a Label, mnemonics on).
        Add("{0} не найден рядом.",
            "{0} not found alongside.", "{0} не знайдено поряд.",
            "{0} wurde nicht daneben gefunden.", "{0} non è stato trovato accanto.",
            "No se encontró {0} al lado.", "{0} est introuvable à côté.",
            "{0} não foi encontrado ao lado.", "لم يُعثر على {0} بجواره.",
            "{0} पास नहीं मिला।", "পাশে {0} পাওয়া যায়নি।",
            "{0} ساتھ نہیں ملا۔", "未在旁边找到 {0}。")

        ' --- resource types (also used by the wizard and the per-folder dialog) ----

        Add("Аудиотека",
            "Audio library", "Аудіотека", "Audiothek", "Libreria audio", "Biblioteca de audio",
            "Bibliothèque audio", "Audioteca", "مكتبة صوتية", "ऑडियो लाइब्रेरी",
            "অডিও লাইব্রেরি", "آڈیو لائبریری", "音频库")

        Add("Видеотека",
            "Video library", "Відеотека", "Videothek", "Videoteca", "Videoteca",
            "Vidéothèque", "Videoteca", "مكتبة فيديو", "वीडियो लाइब्रेरी",
            "ভিডিও লাইব্রেরি", "ویڈیو لائبریری", "视频库")

        Add("Фотохранилище",
            "Photo storage", "Фотосховище", "Fotospeicher", "Archivio foto", "Almacén de fotos",
            "Stockage photo", "Fototeca", "مخزن الصور", "फ़ोटो संग्रह",
            "ফটো সংগ্রহ", "تصاویر کا ذخیرہ", "照片存储")

        ' --- the compact window: section headers, header strip, settings ----------
        ' SPECIFICATION_SHARE_MANAGER_COMPACT_WINDOW.md §5. The three section titles are
        ' short ON PURPOSE - they are measured at the minimum window width in all thirteen
        ' languages (§7.8) and, unlike the summaries beside them, must never ellipsize.

        Add("Общие ресурсы",
            "Shared resources", "Загальні ресурси", "Freigegebene Ressourcen", "Risorse condivise",
            "Recursos compartidos", "Ressources partagées", "Recursos compartilhados",
            "الموارد المشتركة", "साझा संसाधन", "শেয়ার করা রিসোর্স", "شیئرڈ وسائل", "共享资源")

        Add("Доступ с телефона",
            "Phone access", "Доступ з телефона", "Zugriff vom Telefon", "Accesso dal telefono",
            "Acceso desde el teléfono", "Accès depuis le téléphone", "Acesso pelo celular",
            "الوصول من الهاتف", "फ़ोन से पहुँच", "ফোন থেকে অ্যাক্সেস", "فون سے رسائی", "手机访问")

        Add("Доступ из интернета",
            "Internet access", "Доступ з інтернету", "Internetzugriff", "Accesso da internet",
            "Acceso desde internet", "Accès depuis internet", "Acesso pela internet",
            "الوصول عبر الإنترنت", "इंटरनेट से पहुँच", "ইন্টারনেট থেকে অ্যাক্সেস",
            "انٹرنیٹ سے رسائی", "互联网访问")

        Add("Статистика",
            "Statistics", "Статистика", "Statistik", "Statistiche", "Estadísticas",
            "Statistiques", "Estatísticas", "الإحصائيات", "आँकड़े", "পরিসংখ্যান",
            "اعداد و شمار", "统计")

        Add("Раздача работает - {0}, порт {1}",
            "Sharing is on - {0}, port {1}", "Роздача працює - {0}, порт {1}",
            "Freigabe aktiv - {0}, Port {1}", "Condivisione attiva - {0}, porta {1}",
            "Compartición activa - {0}, puerto {1}", "Partage actif - {0}, port {1}",
            "Compartilhamento ativo - {0}, porta {1}", "المشاركة تعمل - {0}، المنفذ {1}",
            "साझाकरण चालू है - {0}, पोर्ट {1}", "শেয়ারিং চালু - {0}, পোর্ট {1}",
            "شیئرنگ چالو ہے - {0}، پورٹ {1}", "共享已开启 - {0}，端口 {1}")

        ' Three plural forms because the Russian source needs three; a language whose rule
        ' is simpler maps two of them onto the same wording, which costs nothing.
        Add("{0} папка",
            "{0} folder", "{0} папка", "{0} Ordner", "{0} cartella", "{0} carpeta",
            "{0} dossier", "{0} pasta", "{0} مجلد", "{0} फ़ोल्डर", "{0} ফোল্ডার",
            "{0} فولڈر", "{0} 个文件夹")

        Add("{0} папки",
            "{0} folders", "{0} папки", "{0} Ordner", "{0} cartelle", "{0} carpetas",
            "{0} dossiers", "{0} pastas", "{0} مجلدات", "{0} फ़ोल्डर", "{0} ফোল্ডার",
            "{0} فولڈرز", "{0} 个文件夹")

        Add("{0} папок",
            "{0} folders", "{0} папок", "{0} Ordner", "{0} cartelle", "{0} carpetas",
            "{0} dossiers", "{0} pastas", "{0} مجلدات", "{0} फ़ोल्डर", "{0} ফোল্ডার",
            "{0} فولڈرز", "{0} 个文件夹")

        Add("{0} подключений, {1} файлов",
            "{0} connections, {1} files", "{0} підключень, {1} файлів",
            "{0} Verbindungen, {1} Dateien", "{0} connessioni, {1} file",
            "{0} conexiones, {1} archivos", "{0} connexions, {1} fichiers",
            "{0} conexões, {1} arquivos", "{0} اتصالات، {1} ملفات",
            "{0} कनेक्शन, {1} फ़ाइलें", "{0} সংযোগ, {1} ফাইল",
            "{0} کنکشنز، {1} فائلیں", "{0} 次连接，{1} 个文件")

        Add("Подробнее..",
            "Details..", "Докладніше..", "Details..", "Dettagli..", "Detalles..",
            "Détails..", "Detalhes..", "التفاصيل..", "विवरण..", "বিস্তারিত..",
            "تفصیلات..", "详情..")

        Add("Справка",
            "Help", "Довідка", "Hilfe", "Aiuto", "Ayuda", "Aide", "Ajuda",
            "مساعدة", "सहायता", "সহায়তা", "مدد", "帮助")

        Add("Открыть руководство на сайте",
            "Open the online task guide", "Відкрити посібник на сайті", "Online-Anleitung öffnen",
            "Apri la guida online", "Abrir la guía en línea", "Ouvrir le guide en ligne", "Abrir o guia on-line",
            "فتح الدليل على الموقع", "ऑनलाइन मार्गदर्शिका खोलें", "অনলাইন নির্দেশিকা খুলুন",
            "آن لائن رہنما کھولیں", "打开在线操作指南")

        Add("Справка ▾",
            "Help ▾", "Довідка ▾", "Hilfe ▾", "Aiuto ▾", "Ayuda ▾", "Aide ▾", "Ajuda ▾",
            "مساعدة ▾", "सहायता ▾", "সহায়তা ▾", "مدد ▾", "帮助 ▾")

        Add("Показать пароль",
            "Show password", "Показати пароль", "Passwort anzeigen", "Mostra la password",
            "Mostrar la contraseña", "Afficher le mot de passe", "Mostrar a senha",
            "إظهار كلمة المرور", "पासवर्ड दिखाएँ", "পাসওয়ার্ড দেখান",
            "پاس ورڈ دکھائیں", "显示密码")

        Add("Скрыть пароль",
            "Hide password", "Сховати пароль", "Passwort verbergen", "Nascondi la password",
            "Ocultar la contraseña", "Masquer le mot de passe", "Ocultar a senha",
            "إخفاء كلمة المرور", "पासवर्ड छिपाएँ", "পাসওয়ার্ড লুকান",
            "پاس ورڈ چھپائیں", "隐藏密码")

        Add("Настройки",
            "Settings", "Налаштування", "Einstellungen", "Impostazioni", "Configuración",
            "Paramètres", "Configurações", "الإعدادات", "सेटिंग्स", "সেটিংস", "ترتیبات", "设置")

        Add("Настройки менеджера..",
            "Manager settings..", "Налаштування менеджера..", "Manager-Einstellungen..",
            "Impostazioni del gestore..", "Ajustes del gestor..",
            "Paramètres du gestionnaire..", "Configurações do gerenciador..", "إعدادات المدير..",
            "मैनेजर सेटिंग्स..", "ম্যানেজার সেটিংস..", "مینیجر کی ترتیبات..", "管理器设置..")

        Add("Настройки менеджера",
            "Manager settings", "Налаштування менеджера", "Manager-Einstellungen",
            "Impostazioni del gestore", "Ajustes del gestor", "Paramètres du gestionnaire",
            "Configurações do gerenciador", "إعدادات المدير", "मैनेजर सेटिंग्स",
            "ম্যানেজার সেটিংস", "مینیجر کی ترتیبات", "管理器设置")

        Add("Сеть",
            "Network", "Мережа", "Netzwerk", "Rete", "Red", "Réseau", "Rede",
            "الشبكة", "नेटवर्क", "নেটওয়ার্ক", "نیٹ ورک", "网络")

        Add("Хостинг",
            "Hosting", "Хостинг", "Hosting", "Hosting", "Alojamiento", "Hébergement",
            "Hospedagem", "الاستضافة", "होस्टिंग", "হোস্টিং", "ہوسٹنگ", "托管")

        ' The settings groups' folded summaries - the answer without unfolding anything.
        Add("Автозапуск включён",
            "Autostart on", "Автозапуск увімкнено", "Autostart ein", "Avvio automatico attivo",
            "Inicio automático activado", "Démarrage automatique activé", "Inicialização automática ativada",
            "التشغيل التلقائي مفعّل", "ऑटोस्टार्ट चालू", "অটোস্টার্ট চালু",
            "آٹو اسٹارٹ آن", "自动启动：开")

        Add("Автозапуск выключен",
            "Autostart off", "Автозапуск вимкнено", "Autostart aus", "Avvio automatico disattivo",
            "Inicio automático desactivado", "Démarrage automatique désactivé", "Inicialização automática desativada",
            "التشغيل التلقائي معطّل", "ऑटोस्टार्ट बंद", "অটোস্টার্ট বন্ধ",
            "آٹو اسٹارٹ آف", "自动启动：关")

        Add("Автозапуск отключён в Windows",
            "Autostart blocked by Windows", "Автозапуск заблоковано Windows",
            "Autostart von Windows blockiert", "Avvio automatico bloccato da Windows",
            "Inicio automático bloqueado por Windows", "Démarrage automatique bloqué par Windows",
            "Inicialização automática bloqueada pelo Windows", "التشغيل التلقائي محجوب بواسطة Windows",
            "ऑटोस्टार्ट Windows द्वारा अवरुद्ध", "অটোস্টার্ট Windows দ্বারা অবরুদ্ধ",
            "آٹو اسٹارٹ Windows نے روک دیا", "自动启动被 Windows 阻止")

        Add("Этот пункт автозагрузки отключён в Windows (Диспетчер задач - Автозагрузка приложений), поэтому значок не появляется при входе. Поставьте галочку заново, чтобы включить его.",
            "Windows has switched this startup entry off (Task Manager - Startup apps), so the icon does not appear at logon. Tick the box again to switch it back on.",
            "Windows вимкнув цей пункт автозавантаження (Диспетчер завдань - Автозавантаження застосунків), тому значок не з'являється під час входу. Поставте галочку знову, щоб увімкнути його.",
            "Windows hat diesen Autostart-Eintrag abgeschaltet (Task-Manager - Autostart von Apps), daher erscheint das Symbol bei der Anmeldung nicht. Setzen Sie das Häkchen erneut, um ihn wieder einzuschalten.",
            "Windows ha disattivato questa voce di avvio automatico (Gestione attività - App di avvio), quindi l'icona non compare all'accesso. Rimetti il segno di spunta per riattivarla.",
            "Windows ha desactivado esta entrada de inicio (Administrador de tareas - Aplicaciones de inicio), por lo que el icono no aparece al iniciar sesión. Vuelve a marcar la casilla para activarla.",
            "Windows a désactivé cette entrée de démarrage (Gestionnaire des tâches - Applications de démarrage), l'icône n'apparaît donc pas à l'ouverture de session. Cochez à nouveau la case pour la réactiver.",
            "O Windows desativou esta entrada de inicialização (Gerenciador de Tarefas - Aplicativos de inicialização), por isso o ícone não aparece ao entrar no Windows. Marque a caixa novamente para reativá-la.",
            "أوقف Windows عنصر بدء التشغيل هذا (إدارة المهام - تطبيقات بدء التشغيل)، لذلك لا تظهر الأيقونة عند تسجيل الدخول. حدّد المربع مرة أخرى لإعادة تشغيله.",
            "Windows ने इस स्टार्टअप प्रविष्टि को बंद कर दिया है (टास्क मैनेजर - स्टार्टअप ऐप्स), इसलिए लॉगऑन पर आइकन दिखाई नहीं देता। इसे फिर चालू करने के लिए बॉक्स पर दोबारा टिक करें।",
            "Windows এই স্টার্টআপ এন্ট্রিটি বন্ধ করে দিয়েছে (টাস্ক ম্যানেজার - স্টার্টআপ অ্যাপস), তাই লগঅনে আইকনটি দেখা যায় না। এটি আবার চালু করতে বক্সে পুনরায় টিক দিন।",
            "Windows نے یہ اسٹارٹ اپ اندراج بند کر دیا ہے (ٹاسک مینیجر - اسٹارٹ اپ ایپس)، اس لیے لاگ اِن پر آئیکن نہیں آتا۔ اسے دوبارہ چالو کرنے کے لیے خانے پر دوبارہ نشان لگائیں۔",
            "Windows 已关闭该启动项（任务管理器 - 启动应用），因此登录时不会出现图标。重新勾选即可再次开启。")

        ' A Run value whose exe file is gone (ticket 054 H-16): the checkbox reads "on"
        ' because the entry exists, and nothing will ever start. The fix is the tick.
        Add("Автозапуск указывает на удалённый файл - значок не появится при входе. Поставьте галочку заново, чтобы вернуть его.",
            "Autostart points at a file that no longer exists - the icon will not appear at logon. Tick the box again to restore it.",
            "Автозавантаження вказує на видалений файл - значок не з'явиться під час входу. Поставте галочку знову, щоб повернути його.",
            "Der Autostart zeigt auf eine Datei, die es nicht mehr gibt - das Symbol erscheint also nicht bei der Anmeldung. Setzen Sie das Häkchen erneut, um ihn wiederherzustellen.",
            "L'avvio automatico punta a un file che non esiste più - l'icona non comparirà all'accesso. Rimetti il segno di spunta per ripristinarlo.",
            "El inicio automático apunta a un archivo que ya no existe: el icono no aparecerá al iniciar sesión. Vuelve a marcar la casilla para restaurarlo.",
            "Le démarrage automatique pointe vers un fichier qui n'existe plus - l'icône n'apparaîtra pas à l'ouverture de session. Cochez à nouveau la case pour le rétablir.",
            "A inicialização automática aponta para um arquivo que não existe mais - o ícone não aparecerá ao entrar no Windows. Marque a caixa novamente para restaurá-la.",
            "يشير بدء التشغيل التلقائي إلى ملف لم يعد موجودًا - لن تظهر الأيقونة عند تسجيل الدخول. حدّد المربع مرة أخرى لاستعادته.",
            "ऑटोस्टार्ट उस फ़ाइल की ओर इशारा करता है जो अब मौजूद नहीं है - लॉगऑन पर आइकन नहीं दिखेगा। इसे वापस लाने के लिए बॉक्स पर दोबारा टिक करें।",
            "অটোস্টার্ট এমন একটি ফাইলের দিকে নির্দেশ করে যা আর নেই - লগঅনে আইকনটি দেখা যাবে না। এটি ফিরিয়ে আনতে বক্সে পুনরায় টিক দিন।",
            "آٹو اسٹارٹ ایسی فائل کی طرف اشارہ کرتا ہے جو اب موجود نہیں - لاگ اِن پر آئیکن نظر نہیں آئے گی۔ اسے بحال کرنے کے لیے خانے پر دوبارہ نشان لگائیں۔",
            "自动启动指向一个已不存在的文件 - 登录时不会出现图标。重新勾选即可恢复。")

        ' The server-wide LAN-only switch and its wording (ticket 054 H-06) - this is the
        ' switch the server-features consent text names by these words.
        Add("Только локальная сеть (без доступа из интернета)",
            "Local network only (no internet access)", "Тільки локальна мережа (без доступу з інтернету)",
            "Nur lokales Netzwerk (kein Internetzugriff)", "Solo rete locale (senza accesso da Internet)",
            "Solo red local (sin acceso desde Internet)", "Réseau local uniquement (sans accès Internet)",
            "Só rede local (sem acesso à Internet)", "الشبكة المحلية فقط (بدون وصول من الإنترنت)",
            "केवल स्थानीय नेटवर्क (इंटरनेट से पहुँच नहीं)", "শুধু স্থানীয় নেটওয়ার্ক (ইন্টারনেট থেকে অ্যাক্সেস নেই)",
            "صرف مقامی نیٹ ورک (انٹرنیٹ سے رسائی نہیں)", "仅限本地网络（无互联网访问）")

        Add("Относится ко всей раздаче, а не к одному коду: пока включено, программа не просит роутер открыть порт (UPnP/NAT-PMP) и не даёт адрес из интернета. Адрес из интернета, уже вписанный в выданные коды, перестаёт работать; по локальной сети всё работает как раньше.",
            "Applies to the whole share, not to one code: while it is on, the program does not ask the router to open the port (UPnP/NAT-PMP) and offers no internet address. An internet address already embedded in handed-out codes stops working; over the local network everything works as before.",
            "Стосується всієї роздачі, а не одного коду: поки ввімкнено, програма не просить роутер відкрити порт (UPnP/NAT-PMP) і не дає адреси з інтернету. Адреса з інтернету, вже вписана у видані коди, перестає працювати; локальною мережею все працює як раніше.",
            "Gilt für die gesamte Freigabe, nicht für einen Code: Solange es an ist, bittet das Programm den Router nicht, den Port zu öffnen (UPnP/NAT-PMP), und gibt keine Internetadresse aus. Eine bereits in verteilten Codes enthaltene Internetadresse funktioniert dann nicht mehr; im lokalen Netzwerk funktioniert alles wie zuvor.",
            "Si applica all'intera condivisione, non a un solo codice: finché è attivo, il programma non chiede al router di aprire la porta (UPnP/NAT-PMP) e non offre indirizzi Internet. Un indirizzo Internet già incluso nei codici consegnati smette di funzionare; sulla rete locale tutto funziona come prima.",
            "Se aplica a todo el uso compartido, no a un solo código: mientras esté activado, el programa no pide al router que abra el puerto (UPnP/NAT-PMP) ni ofrece dirección de internet. Una dirección de internet ya incluida en los códigos entregados deja de funcionar; en la red local todo sigue funcionando como antes.",
            "Concerne le partage entier, pas un seul code : tant qu'il est activé, le programme ne demande pas au routeur d'ouvrir le port (UPnP/NAT-PMP) et ne propose aucune adresse Internet. Une adresse Internet déjà inscrite dans les codes remis cesse de fonctionner ; sur le réseau local, tout fonctionne comme avant.",
            "Vale para todo o compartilhamento, não para um único código: enquanto estiver ativado, o programa não pede ao roteador para abrir a porta (UPnP/NAT-PMP) e não fornece endereço de Internet. Um endereço de Internet já incluído nos códigos entregues deixa de funcionar; na rede local tudo funciona como antes.",
            "ينطبق على المشاركة بالكامل لا على رمز واحد: أثناء تشغيله، لا يطلب البرنامج من الموجّه فتح المنفذ (UPnP/NAT-PMP) ولا يقدّم عنوان إنترنت. عنوان الإنترنت المضمّن بالفعل في الرموز المُسلَّمة يتوقف عن العمل؛ على الشبكة المحلية يعمل كل شيء كما كان.",
            "पूरी साझा करने की सेटिंग पर लागू होता है, किसी एक कोड पर नहीं: जब तक यह चालू है, प्रोग्राम राउटर से पोर्ट खोलने (UPnP/NAT-PMP) की अनुरोध नहीं करता और कोई इंटरनेट पता नहीं देता। बाँटे गए कोड में पहले से शामिल इंटरनेट पता काम करना बंद कर देता है; स्थानीय नेटवर्क पर सब पहले जैसा काम करता है।",
            "পুরো শেয়ারে প্রযোজ্য, একটি কোডে নয়: চালু থাকা অবস্থায় প্রোগ্রাম রাউটারকে পোর্ট খুলতে (UPnP/NAT-PMP) বলে না এবং ইন্টারনেট ঠিকানা দেয় না। আগে থেকেই বিতরণ করা কোডে যাওয়া ইন্টারনেট ঠিকানা কাজ করা বন্ধ করে দেয়; স্থানীয় নেটওয়ার্কে সব আগের মতোই কাজ করে।",
            "پوری شیئرنگ پر لاگو ہوتا ہے، کسی ایک کوڈ پر نہیں: جب تک یہ آن ہے، پروگرام روٹر سے پورٹ کھولنے (UPnP/NAT-PMP) کی درخواست نہیں کرتا اور انٹرنیٹ ایڈریس نہیں دیتا۔ پہلے سے بانٹے کوڈز میں شامل انٹرنیٹ ایڈریس کام کرنا بند کر دیتا ہے؛ مقامی نیٹ ورک پر سب پہلے جیسا کام کرتا ہے۔",
            "作用于整个共享而非单个代码：开启期间，程序不会请求路由器打开端口（UPnP/NAT-PMP），也不提供互联网地址。已写入发放代码中的互联网地址将失效；本地网络上一切照旧。")

        Add("Включить режим «только локальная сеть»?" & vbCrLf & vbCrLf &
            "Программа перестанет просить роутер открыть порт (UPnP/NAT-PMP) и не будет выдавать адрес из интернета. Адрес из интернета в уже выданных кодах перестанет работать; по локальной сети всё продолжит работать. Работающая раздача перезапустится.",
            "Switch on ""local network only""?" & vbCrLf & vbCrLf &
            "The program will stop asking the router to open the port (UPnP/NAT-PMP) and will offer no internet address. Internet addresses already embedded in handed-out codes will stop working; over the local network everything keeps working. A running share restarts.",
            "Увімкнути режим «лише локальна мережа»?" & vbCrLf & vbCrLf &
            "Програма перестане просити роутер відкрити порт (UPnP/NAT-PMP) і не видаватиме адреси з інтернету. Адреса з інтернету у вже виданих кодах перестане працювати; локальною мережею все продовжить працювати. Працююча роздача перезапуститься.",
            """Nur lokales Netzwerk"" einschalten?" & vbCrLf & vbCrLf &
            "Das Programm bittet den Router nicht mehr, den Port zu öffnen (UPnP/NAT-PMP), und gibt keine Internetadresse mehr aus. Bereits in verteilten Codes enthaltene Internetadressen funktionieren dann nicht mehr; im lokalen Netzwerk läuft alles weiter. Eine laufende Freigabe startet neu.",
            "Attivare la modalità ""solo rete locale""?" & vbCrLf & vbCrLf &
            "Il programma smetterà di chiedere al router di aprire la porta (UPnP/NAT-PMP) e non fornirà più indirizzi Internet. Gli indirizzi Internet già inclusi nei codici consegnati smetteranno di funzionare; sulla rete locale tutto continua a funzionare. Una condivisione attiva verrà riavviata.",
            "¿Activar el modo ""solo red local""?" & vbCrLf & vbCrLf &
            "El programa dejará de pedir al router que abra el puerto (UPnP/NAT-PMP) y no entregará direcciones de internet. Las direcciones de internet ya incluidas en los códigos entregados dejarán de funcionar; en la red local todo seguirá funcionando. Un uso compartido activo se reiniciará.",
            "Activer le mode « réseau local uniquement » ?" & vbCrLf & vbCrLf &
            "Le programme cessera de demander au routeur d'ouvrir le port (UPnP/NAT-PMP) et ne fournira plus d'adresse Internet. Les adresses Internet déjà inscrites dans les codes remis cesseront de fonctionner ; sur le réseau local, tout continue de fonctionner. Un partage en cours redémarre.",
            "Ativar o modo ""só rede local""?" & vbCrLf & vbCrLf &
            "O programa deixará de pedir ao roteador para abrir a porta (UPnP/NAT-PMP) e não fornecerá endereços de Internet. Os endereços de Internet já incluídos nos códigos entregues deixarão de funcionar; na rede local tudo continua funcionando. Um compartilhamento em execução será reiniciado.",
            "تشغيل وضع ""الشبكة المحلية فقط""؟" & vbCrLf & vbCrLf &
            "سيتوقف البرنامج عن طلب فتح المنفذ من الموجّه (UPnP/NAT-PMP) ولن يقدّم أي عنوان إنترنت. عناوين الإنترنت المضمّنة بالفعل في الرموز المُسلَّمة ستتوقف عن العمل؛ على الشبكة المحلية يستمر كل شيء بالعمل. تُعاد تشغيل المشاركة النشطة.",
            """केवल स्थानीय नेटवर्क"" मोड चालू करें?" & vbCrLf & vbCrLf &
            "प्रोग्राम राउटर से पोर्ट खोलने (UPnP/NAT-PMP) की अनुरोध करना बंद कर देगा और इंटरनेट पता नहीं देगा। बाँटे गए कोड में पहले से शामिल इंटरनेट पता काम करना बंद कर देगा; स्थानीय नेटवर्क पर सब चलता रहेगा। चालू साझा करना पुनः आरंभ होगा।",
            """শুধু স্থানীয় নেটওয়ার্ক"" মোড চালু করবেন?" & vbCrLf & vbCrLf &
            "প্রোগ্রামটি রাউটারকে পোর্ট খুলতে (UPnP/NAT-PMP) বলা বন্ধ করবে এবং ইন্টারনেট ঠিকানা দেবে না। আগে বিতরণ করা কোডে থাকা ইন্টারনেট ঠিকানা কাজ করা বন্ধ করবে; স্থানীয় নেটওয়ার্কে সব চলতে থাকবে। চালু শেয়ার পুনরায় চালু হবে।",
            """صرف مقامی نیٹ ورک"" موڈ آن کریں؟" & vbCrLf & vbCrLf &
            "پروگرام روٹر سے پورٹ کھولنے (UPnP/NAT-PMP) کی درخواست کرنا بند کر دے گا اور انٹرنیٹ ایڈریس نہیں دے گا۔ پہلے بانٹے کوڈز میں شامل انٹرنیٹ ایڈریس کام کرنا بند کر دے گا؛ مقامی نیٹ ورک پر سب چلتا رہے گا۔ چالو شیئرنگ دوبارہ شروع ہوگی۔",
            "开启仅限本地网络模式？" & vbCrLf & vbCrLf &
            "程序将不再请求路由器打开端口（UPnP/NAT-PMP），也不再提供互联网地址。已写入发放代码中的互联网地址将失效；本地网络上一切继续正常。正在运行的共享将重启。")

        Add("до {0} подключений, порт {1}",
            "up to {0} connections, port {1}", "до {0} підключень, порт {1}",
            "bis zu {0} Verbindungen, Port {1}", "fino a {0} connessioni, porta {1}",
            "hasta {0} conexiones, puerto {1}", "jusqu'à {0} connexions, port {1}",
            "até {0} conexões, porta {1}", "حتى {0} اتصالات، المنفذ {1}",
            "अधिकतम {0} कनेक्शन, पोर्ट {1}", "সর্বোচ্চ {0} সংযোগ, পোর্ট {1}",
            "زیادہ سے زیادہ {0} کنکشنز، پورٹ {1}", "最多 {0} 个连接，端口 {1}")

        Add("до {0} подключений",
            "up to {0} connections", "до {0} підключень", "bis zu {0} Verbindungen",
            "fino a {0} connessioni", "hasta {0} conexiones", "jusqu'à {0} connexions",
            "até {0} conexões", "حتى {0} اتصالات", "अधिकतम {0} कनेक्शन",
            "সর্বোচ্চ {0} সংযোগ", "زیادہ سے زیادہ {0} کنکشنز", "最多 {0} 个连接")

        ' --- the sharing port's self-check (ticket FMSWIN-0372) ---------------------------

        Add("Брандмауэр Windows закрывает порт {0} - устройства в этой сети не подключатся напрямую. Нажмите здесь, чтобы открыть порт.",
            "Windows Firewall blocks port {0} - devices on this network will not connect directly. Click here to open the port.",
            "Брандмауер Windows закриває порт {0} - пристрої в цій мережі не під'єднаються напряму. Натисніть тут, щоб відкрити порт.",
            "Die Windows-Firewall blockiert Port {0} - Geräte in diesem Netzwerk können sich nicht direkt verbinden. Klicken Sie hier, um den Port zu öffnen.",
            "Windows Firewall blocca la porta {0}: i dispositivi in questa rete non possono collegarsi direttamente. Fai clic qui per aprire la porta.",
            "El Firewall de Windows bloquea el puerto {0}: los dispositivos de esta red no se conectarán directamente. Haga clic aquí para abrir el puerto.",
            "Le pare-feu Windows bloque le port {0} - les appareils de ce réseau ne pourront pas se connecter directement. Cliquez ici pour ouvrir le port.",
            "O Firewall do Windows bloqueia a porta {0} - os dispositivos nesta rede não se conectarão diretamente. Clique aqui para abrir a porta.",
            "جدار حماية Windows يحظر المنفذ {0} - لن تتصل الأجهزة في هذه الشبكة مباشرة. انقر هنا لفتح المنفذ.",
            "Windows फ़ायरवॉल पोर्ट {0} को रोक रहा है - इस नेटवर्क के डिवाइस सीधे कनेक्ट नहीं हो पाएँगे। पोर्ट खोलने के लिए यहाँ क्लिक करें।",
            "Windows ফায়ারওয়াল পোর্ট {0} আটকে রেখেছে - এই নেটওয়ার্কের ডিভাইসগুলি সরাসরি সংযুক্ত হতে পারবে না। পোর্ট খুলতে এখানে ক্লিক করুন।",
            "Windows فائر وال پورٹ {0} کو روک رہا ہے - اس نیٹ ورک کے آلات براہِ راست منسلک نہیں ہو سکیں گے۔ پورٹ کھولنے کے لیے یہاں کلک کریں۔",
            "Windows 防火墙阻止了端口 {0}，此网络中的设备将无法直接连接。单击此处打开该端口。")

        Add("Брандмауэр Windows закрывает порт {0} - устройства в этой сети не подключатся напрямую; устройства учётной записи подключаются через сервер обмена. Нажмите здесь, чтобы открыть порт.",
            "Windows Firewall blocks port {0} - devices on this network will not connect directly; your account's devices still connect through the exchange server. Click here to open the port.",
            "Брандмауер Windows закриває порт {0} - пристрої в цій мережі не під'єднаються напряму; пристрої облікового запису підключаються через сервер обміну. Натисніть тут, щоб відкрити порт.",
            "Die Windows-Firewall blockiert Port {0} - Geräte in diesem Netzwerk können sich nicht direkt verbinden; Geräte Ihres Kontos verbinden sich über den Austauschserver. Klicken Sie hier, um den Port zu öffnen.",
            "Windows Firewall blocca la porta {0}: i dispositivi in questa rete non possono collegarsi direttamente; i dispositivi dell'account si collegano tramite il server di scambio. Fai clic qui per aprire la porta.",
            "El Firewall de Windows bloquea el puerto {0}: los dispositivos de esta red no se conectarán directamente; los dispositivos de la cuenta se conectan mediante el servidor de intercambio. Haga clic aquí para abrir el puerto.",
            "Le pare-feu Windows bloque le port {0} - les appareils de ce réseau ne peuvent pas se connecter directement ; les appareils du compte se connectent via le serveur d'échange. Cliquez ici pour ouvrir le port.",
            "O Firewall do Windows bloqueia a porta {0} - os dispositivos nesta rede não se conectarão diretamente; os dispositivos da conta se conectam pelo servidor de troca. Clique aqui para abrir a porta.",
            "جدار حماية Windows يحظر المنفذ {0} - لن تتصل الأجهزة في هذه الشبكة مباشرة؛ أجهزة الحساب تتصل عبر خادم التبادل. انقر هنا لفتح المنفذ.",
            "Windows फ़ायरवॉल पोर्ट {0} को रोक रहा है - इस नेटवर्क के डिवाइस सीधे कनेक्ट नहीं हो पाएँगे; खाते के डिवाइस एक्सचेंज सर्वर से जुड़ते हैं। पोर्ट खोलने के लिए यहाँ क्लिक करें।",
            "Windows ফায়ারওয়াল পোর্ট {0} আটকে রেখেছে - এই নেটওয়ার্কের ডিভাইসগুলি সরাসরি সংযুক্ত হতে পারবে না; অ্যাকাউন্টের ডিভাইসগুলি এক্সচেঞ্জ সার্ভারের মাধ্যমে সংযুক্ত হয়। পোর্ট খুলতে এখানে ক্লিক করুন।",
            "Windows فائر وال پورٹ {0} کو روک رہا ہے - اس نیٹ ورک کے آلات براہِ راست منسلک نہیں ہو سکیں گے؛ اکاؤنٹ کے آلات ایکسچینج سرور کے ذریعے منسلک ہوتے ہیں۔ پورٹ کھولنے کے لیے یہاں کلک کریں۔",
            "Windows 防火墙阻止了端口 {0}，此网络中的设备无法直接连接；账户中的设备仍可通过交换服务器连接。单击此处打开该端口。")

        Add("Раздача запущена на порту {0}, но проверить брандмауэр Windows не удалось - проверьте подключение с телефона.",
            "Sharing runs on port {0}, but Windows Firewall could not be checked - test the connection from a phone.",
            "Роздача працює на порту {0}, але перевірити брандмауер Windows не вдалося - перевірте підключення з телефона.",
            "Die Freigabe läuft auf Port {0}, aber die Windows-Firewall konnte nicht geprüft werden - testen Sie die Verbindung vom Telefon aus.",
            "La condivisione è attiva sulla porta {0}, ma non è stato possibile controllare Windows Firewall: prova la connessione da un telefono.",
            "El uso compartido funciona en el puerto {0}, pero no se pudo comprobar el Firewall de Windows: pruebe la conexión desde un teléfono.",
            "Le partage fonctionne sur le port {0}, mais le pare-feu Windows n'a pas pu être vérifié - testez la connexion depuis un téléphone.",
            "O compartilhamento está ativo na porta {0}, mas não foi possível verificar o Firewall do Windows - teste a conexão pelo celular.",
            "المشاركة تعمل على المنفذ {0}، لكن تعذّر فحص جدار حماية Windows - اختبر الاتصال من هاتف.",
            "साझाकरण पोर्ट {0} पर चल रहा है, लेकिन Windows फ़ायरवॉल की जाँच नहीं हो सकी - फ़ोन से कनेक्शन आज़माएँ।",
            "শেয়ারিং পোর্ট {0}-এ চলছে, কিন্তু Windows ফায়ারওয়াল পরীক্ষা করা যায়নি - ফোন থেকে সংযোগ পরীক্ষা করুন।",
            "شیئرنگ پورٹ {0} پر چل رہی ہے، لیکن Windows فائر وال کی جانچ نہیں ہو سکی - فون سے کنکشن آزمائیں۔",
            "共享正在端口 {0} 上运行，但无法检查 Windows 防火墙，请用手机测试连接。")

        Add("Раздача запущена, но порт {0} не принимает подключения на этом ПК.",
            "Sharing is started, but port {0} does not accept connections on this PC.",
            "Роздачу запущено, але порт {0} не приймає підключення на цьому ПК.",
            "Die Freigabe ist gestartet, aber Port {0} nimmt auf diesem PC keine Verbindungen an.",
            "La condivisione è avviata, ma la porta {0} non accetta connessioni su questo PC.",
            "El uso compartido está iniciado, pero el puerto {0} no acepta conexiones en este PC.",
            "Le partage est démarré, mais le port {0} n'accepte pas de connexions sur ce PC.",
            "O compartilhamento foi iniciado, mas a porta {0} não aceita conexões neste PC.",
            "المشاركة قيد التشغيل، لكن المنفذ {0} لا يقبل الاتصالات على هذا الكمبيوتر.",
            "साझाकरण शुरू है, लेकिन पोर्ट {0} इस PC पर कनेक्शन स्वीकार नहीं करता।",
            "শেয়ারিং চালু আছে, কিন্তু পোর্ট {0} এই PC-তে সংযোগ গ্রহণ করছে না।",
            "شیئرنگ شروع ہے، لیکن پورٹ {0} اس PC پر کنکشن قبول نہیں کرتا۔",
            "共享已启动，但端口 {0} 在此电脑上不接受连接。")

        Add("Прямое подключение по Wi-Fi и через интернет не работает: брандмауэр Windows на этом ПК закрывает порт {0}.",
            "Direct connection over Wi-Fi and the internet does not work: Windows Firewall on this PC blocks port {0}.",
            "Пряме підключення через Wi-Fi та інтернет не працює: брандмауер Windows на цьому ПК закриває порт {0}.",
            "Direkte Verbindungen über WLAN und Internet funktionieren nicht: Die Windows-Firewall auf diesem PC blockiert Port {0}.",
            "La connessione diretta tramite Wi-Fi e Internet non funziona: Windows Firewall su questo PC blocca la porta {0}.",
            "La conexión directa por Wi-Fi e Internet no funciona: el Firewall de Windows de este PC bloquea el puerto {0}.",
            "La connexion directe en Wi-Fi et par Internet ne fonctionne pas : le pare-feu Windows de ce PC bloque le port {0}.",
            "A conexão direta por Wi-Fi e pela internet não funciona: o Firewall do Windows deste PC bloqueia a porta {0}.",
            "الاتصال المباشر عبر شبكة Wi-Fi والإنترنت لا يعمل: جدار حماية Windows على هذا الكمبيوتر يحظر المنفذ {0}.",
            "Wi-Fi और इंटरनेट से सीधा कनेक्शन काम नहीं करता: इस PC का Windows फ़ायरवॉल पोर्ट {0} को रोक रहा है।",
            "Wi-Fi এবং ইন্টারনেটের মাধ্যমে সরাসরি সংযোগ কাজ করছে না: এই PC-র Windows ফায়ারওয়াল পোর্ট {0} আটকে রেখেছে।",
            "Wi-Fi اور انٹرنیٹ پر براہِ راست کنکشن کام نہیں کرتا: اس PC کا Windows فائر وال پورٹ {0} کو روک رہا ہے۔",
            "通过 Wi-Fi 和互联网的直接连接不可用：此电脑的 Windows 防火墙阻止了端口 {0}。")

        Add("Прямое подключение по Wi-Fi и через интернет не работает: брандмауэр Windows на этом ПК закрывает порт {0}; устройства учётной записи подключаются через сервер обмена.",
            "Direct connection over Wi-Fi and the internet does not work: Windows Firewall on this PC blocks port {0}; your account's devices still connect through the exchange server.",
            "Пряме підключення через Wi-Fi та інтернет не працює: брандмауер Windows на цьому ПК закриває порт {0}; пристрої облікового запису підключаються через сервер обміну.",
            "Direkte Verbindungen über WLAN und Internet funktionieren nicht: Die Windows-Firewall auf diesem PC blockiert Port {0}; Geräte Ihres Kontos verbinden sich über den Austauschserver.",
            "La connessione diretta tramite Wi-Fi e Internet non funziona: Windows Firewall su questo PC blocca la porta {0}; i dispositivi dell'account si collegano tramite il server di scambio.",
            "La conexión directa por Wi-Fi e Internet no funciona: el Firewall de Windows de este PC bloquea el puerto {0}; los dispositivos de la cuenta se conectan mediante el servidor de intercambio.",
            "La connexion directe en Wi-Fi et par Internet ne fonctionne pas : le pare-feu Windows de ce PC bloque le port {0} ; les appareils du compte se connectent via le serveur d'échange.",
            "A conexão direta por Wi-Fi e pela internet não funciona: o Firewall do Windows deste PC bloqueia a porta {0}; os dispositivos da conta se conectam pelo servidor de troca.",
            "الاتصال المباشر عبر شبكة Wi-Fi والإنترنت لا يعمل: جدار حماية Windows على هذا الكمبيوتر يحظر المنفذ {0}؛ أجهزة الحساب تتصل عبر خادم التبادل.",
            "Wi-Fi और इंटरनेट से सीधा कनेक्शन काम नहीं करता: इस PC का Windows फ़ायरवॉल पोर्ट {0} को रोक रहा है; खाते के डिवाइस एक्सचेंज सर्वर से जुड़ते हैं।",
            "Wi-Fi এবং ইন্টারনেটের মাধ্যমে সরাসরি সংযোগ কাজ করছে না: এই PC-র Windows ফায়ারওয়াল পোর্ট {0} আটকে রেখেছে; অ্যাকাউন্টের ডিভাইসগুলি এক্সচেঞ্জ সার্ভারের মাধ্যমে সংযুক্ত হয়।",
            "Wi-Fi اور انٹرنیٹ پر براہِ راست کنکشن کام نہیں کرتا: اس PC کا Windows فائر وال پورٹ {0} کو روک رہا ہے؛ اکاؤنٹ کے آلات ایکسچینج سرور کے ذریعے منسلک ہوتے ہیں۔",
            "通过 Wi-Fi 和互联网的直接连接不可用：此电脑的 Windows 防火墙阻止了端口 {0}；账户中的设备仍可通过交换服务器连接。")

        Add("Дальше: нажмите на красную строку состояния вверху - программа откроет порт в брандмауэре Windows (Windows попросит подтверждения).",
            "Next: click the red status line at the top - the program opens the port in Windows Firewall (Windows asks for confirmation).",
            "Далі: натисніть на червоний рядок стану вгорі - програма відкриє порт у брандмауері Windows (Windows попросить підтвердження).",
            "Weiter: Klicken Sie oben auf die rote Statuszeile - das Programm öffnet den Port in der Windows-Firewall (Windows fragt nach einer Bestätigung).",
            "Avanti: fai clic sulla riga di stato rossa in alto: il programma apre la porta in Windows Firewall (Windows chiederà una conferma).",
            "Siguiente: haga clic en la línea de estado roja de arriba; el programa abrirá el puerto en el Firewall de Windows (Windows pedirá confirmación).",
            "Ensuite : cliquez sur la ligne d'état rouge en haut - le programme ouvre le port dans le pare-feu Windows (Windows demande une confirmation).",
            "Próximo passo: clique na linha de status vermelha no topo - o programa abre a porta no Firewall do Windows (o Windows pedirá confirmação).",
            "التالي: انقر على سطر الحالة الأحمر في الأعلى - سيفتح البرنامج المنفذ في جدار حماية Windows (سيطلب Windows التأكيد).",
            "आगे: ऊपर लाल स्थिति पंक्ति पर क्लिक करें - प्रोग्राम Windows फ़ायरवॉल में पोर्ट खोलेगा (Windows पुष्टि माँगेगा)।",
            "এরপর: উপরের লাল অবস্থা লাইনে ক্লিক করুন - প্রোগ্রামটি Windows ফায়ারওয়ালে পোর্ট খুলবে (Windows নিশ্চিতকরণ চাইবে)।",
            "اگلا قدم: اوپر سرخ حالت والی لائن پر کلک کریں - پروگرام Windows فائر وال میں پورٹ کھول دے گا (Windows تصدیق مانگے گا)۔",
            "下一步：单击顶部的红色状态行，程序将在 Windows 防火墙中打开该端口（Windows 会要求确认）。")

        Add("Сейчас не подключиться: брандмауэр Windows на ПК закрывает порт {0}. На ПК нажмите на строку состояния в окне раздачи, чтобы открыть порт.",
            "Cannot connect right now: Windows Firewall on the PC blocks port {0}. On the PC, click the status line in the sharing window to open the port.",
            "Зараз не під'єднатися: брандмауер Windows на ПК закриває порт {0}. На ПК натисніть на рядок стану у вікні роздачі, щоб відкрити порт.",
            "Derzeit keine Verbindung möglich: Die Windows-Firewall auf dem PC blockiert Port {0}. Klicken Sie am PC im Freigabefenster auf die Statuszeile, um den Port zu öffnen.",
            "Al momento non è possibile connettersi: Windows Firewall sul PC blocca la porta {0}. Sul PC, fai clic sulla riga di stato nella finestra di condivisione per aprire la porta.",
            "Ahora no es posible conectarse: el Firewall de Windows del PC bloquea el puerto {0}. En el PC, haga clic en la línea de estado de la ventana de uso compartido para abrir el puerto.",
            "Connexion impossible pour l'instant : le pare-feu Windows du PC bloque le port {0}. Sur le PC, cliquez sur la ligne d'état dans la fenêtre de partage pour ouvrir le port.",
            "Não é possível conectar agora: o Firewall do Windows do PC bloqueia a porta {0}. No PC, clique na linha de status da janela de compartilhamento para abrir a porta.",
            "لا يمكن الاتصال الآن: جدار حماية Windows على الكمبيوتر يحظر المنفذ {0}. على الكمبيوتر، انقر على سطر الحالة في نافذة المشاركة لفتح المنفذ.",
            "अभी कनेक्ट नहीं हो सकता: PC का Windows फ़ायरवॉल पोर्ट {0} को रोक रहा है। पोर्ट खोलने के लिए PC पर साझाकरण विंडो की स्थिति पंक्ति पर क्लिक करें।",
            "এখন সংযোগ করা যাবে না: PC-র Windows ফায়ারওয়াল পোর্ট {0} আটকে রেখেছে। পোর্ট খুলতে PC-তে শেয়ারিং উইন্ডোর অবস্থা লাইনে ক্লিক করুন।",
            "ابھی منسلک نہیں ہو سکتے: PC کا Windows فائر وال پورٹ {0} کو روک رہا ہے۔ پورٹ کھولنے کے لیے PC پر شیئرنگ ونڈو کی حالت والی لائن پر کلک کریں۔",
            "目前无法连接：电脑上的 Windows 防火墙阻止了端口 {0}。请在电脑的共享窗口中单击状态行以打开该端口。")

        Add("Восстановить регистрацию службы раздачи и правило брандмауэра для порта {0}? Служба перезапустится, раздача прервётся на несколько секунд. Windows попросит подтверждения администратора.",
            "Repair the sharing service registration and the firewall rule for port {0}? The service restarts and sharing pauses for a few seconds. Windows asks for administrator confirmation.",
            "Відновити реєстрацію служби роздачі та правило брандмауера для порту {0}? Служба перезапуститься, роздача перерветься на кілька секунд. Windows попросить підтвердження адміністратора.",
            "Registrierung des Freigabedienstes und Firewall-Regel für Port {0} reparieren? Der Dienst startet neu, die Freigabe ist einige Sekunden unterbrochen. Windows fragt nach einer Administratorbestätigung.",
            "Ripristinare la registrazione del servizio di condivisione e la regola del firewall per la porta {0}? Il servizio si riavvia e la condivisione si interrompe per alcuni secondi. Windows chiederà la conferma dell'amministratore.",
            "¿Reparar el registro del servicio de uso compartido y la regla del firewall para el puerto {0}? El servicio se reiniciará y el uso compartido se interrumpirá unos segundos. Windows pedirá confirmación de administrador.",
            "Réparer l'inscription du service de partage et la règle de pare-feu pour le port {0} ? Le service redémarre et le partage s'interrompt quelques secondes. Windows demande une confirmation d'administrateur.",
            "Reparar o registro do serviço de compartilhamento e a regra do firewall para a porta {0}? O serviço será reiniciado e o compartilhamento ficará parado por alguns segundos. O Windows pedirá confirmação de administrador.",
            "هل تريد إصلاح تسجيل خدمة المشاركة وقاعدة جدار الحماية للمنفذ {0}؟ ستُعاد تشغيل الخدمة وتتوقف المشاركة لبضع ثوانٍ. سيطلب Windows تأكيد المسؤول.",
            "साझाकरण सेवा का पंजीकरण और पोर्ट {0} का फ़ायरवॉल नियम ठीक करें? सेवा फिर से शुरू होगी और साझाकरण कुछ सेकंड रुकेगा। Windows व्यवस्थापक की पुष्टि माँगेगा।",
            "শেয়ারিং সার্ভিসের নিবন্ধন এবং পোর্ট {0}-এর ফায়ারওয়াল নিয়ম মেরামত করবেন? সার্ভিসটি পুনরায় চালু হবে এবং শেয়ারিং কয়েক সেকেন্ড বন্ধ থাকবে। Windows প্রশাসকের নিশ্চিতকরণ চাইবে।",
            "شیئرنگ سروس کی رجسٹریشن اور پورٹ {0} کا فائر وال اصول ٹھیک کریں؟ سروس دوبارہ شروع ہوگی اور شیئرنگ چند سیکنڈ کے لیے رکے گی۔ Windows منتظم کی تصدیق مانگے گا۔",
            "要修复共享服务的注册以及端口 {0} 的防火墙规则吗？服务将重新启动，共享会中断几秒钟。Windows 会要求管理员确认。")

        Add("Открыть порт {0} в брандмауэре Windows для программы раздачи? Windows попросит подтверждения администратора.",
            "Open port {0} in Windows Firewall for the sharing program? Windows asks for administrator confirmation.",
            "Відкрити порт {0} у брандмауері Windows для програми роздачі? Windows попросить підтвердження адміністратора.",
            "Port {0} in der Windows-Firewall für das Freigabeprogramm öffnen? Windows fragt nach einer Administratorbestätigung.",
            "Aprire la porta {0} in Windows Firewall per il programma di condivisione? Windows chiederà la conferma dell'amministratore.",
            "¿Abrir el puerto {0} en el Firewall de Windows para el programa de uso compartido? Windows pedirá confirmación de administrador.",
            "Ouvrir le port {0} dans le pare-feu Windows pour le programme de partage ? Windows demande une confirmation d'administrateur.",
            "Abrir a porta {0} no Firewall do Windows para o programa de compartilhamento? O Windows pedirá confirmação de administrador.",
            "هل تريد فتح المنفذ {0} في جدار حماية Windows لبرنامج المشاركة؟ سيطلب Windows تأكيد المسؤول.",
            "साझाकरण प्रोग्राम के लिए Windows फ़ायरवॉल में पोर्ट {0} खोलें? Windows व्यवस्थापक की पुष्टि माँगेगा।",
            "শেয়ারিং প্রোগ্রামের জন্য Windows ফায়ারওয়ালে পোর্ট {0} খুলবেন? Windows প্রশাসকের নিশ্চিতকরণ চাইবে।",
            "شیئرنگ پروگرام کے لیے Windows فائر وال میں پورٹ {0} کھولیں؟ Windows منتظم کی تصدیق مانگے گا۔",
            "要在 Windows 防火墙中为共享程序打开端口 {0} 吗？Windows 会要求管理员确认。")

        Add("Не удалось открыть порт в брандмауэре Windows.",
            "Could not open the port in Windows Firewall.",
            "Не вдалося відкрити порт у брандмауері Windows.",
            "Der Port konnte in der Windows-Firewall nicht geöffnet werden.",
            "Impossibile aprire la porta in Windows Firewall.",
            "No se pudo abrir el puerto en el Firewall de Windows.",
            "Impossible d'ouvrir le port dans le pare-feu Windows.",
            "Não foi possível abrir a porta no Firewall do Windows.",
            "تعذّر فتح المنفذ في جدار حماية Windows.",
            "Windows फ़ायरवॉल में पोर्ट नहीं खोला जा सका।",
            "Windows ফায়ারওয়ালে পোর্ট খোলা যায়নি।",
            "Windows فائر وال میں پورٹ نہیں کھولا جا سکا۔",
            "无法在 Windows 防火墙中打开该端口。")

        ' FMSWIN-0950: SCHEDULED-OPERATIONS rule 1, the refusal of a packaged copy.
        Add("Копия из Store не может хранить список операций внутри AppData. Укажите другую папку.",
            "The Store copy cannot keep the operation list inside AppData. Choose another folder.",
            "Копія зі Store не може зберігати список операцій усередині AppData. Вкажіть іншу папку.",
            "Die Store-Version kann die Aufgabenliste nicht innerhalb von AppData speichern. Wählen Sie einen anderen Ordner.",
            "La copia dello Store non può conservare l'elenco delle operazioni in AppData. Scegliere un'altra cartella.",
            "La copia de la Store no puede guardar la lista de operaciones dentro de AppData. Elija otra carpeta.",
            "La copie du Store ne peut pas conserver la liste des opérations dans AppData. Choisissez un autre dossier.",
            "A cópia da Store não pode manter a lista de operações dentro de AppData. Escolha outra pasta.",
            "لا يمكن لنسخة Store حفظ قائمة العمليات داخل AppData. اختر مجلدًا آخر.",
            "Store वाली कॉपी कार्रवाइयों की सूची AppData के अंदर नहीं रख सकती। कोई दूसरा फ़ोल्डर चुनें।",
            "Store থেকে পাওয়া কপি AppData-র ভেতরে অপারেশনের তালিকা রাখতে পারে না। অন্য একটি ফোল্ডার বেছে নিন।",
            "Store والی کاپی کارروائیوں کی فہرست AppData کے اندر نہیں رکھ سکتی۔ کوئی دوسرا فولڈر منتخب کریں۔",
            "Store 版本无法在 AppData 内保存操作列表。请选择其他文件夹。")

    End Sub

End Class
