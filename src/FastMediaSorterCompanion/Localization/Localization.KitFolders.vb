Option Strict On
' Columns: Russian key, en, uk, de, it, es, fr, pt, ar, hi, bn, ur, zh.
Partial Public NotInheritable Class Localization
    Private Shared Sub AddKitFoldersStrings()
        ' Ticket FMSWIN-0400 (stage 11 of FMSWIN-0393): the words of the shared-folder list on the kit page -
        ' the access column, the state column and the scan sentence of the details pane (FolderText).
        Add("Получатель: запись", "Destination: writable", "Отримувач: запис", "Ziel: beschreibbar", "Destinazione: scrittura", "Destino: escritura", "Destination : écriture", "Destino: gravação", "وجهة: كتابة", "गंतव्य: लिखना", "গন্তব্য: লেখা", "منزل: لکھنا", "目标: 可写")
        Add("Подсказка: только чтение", "Hint: read-only", "Підказка: лише читання", "Hinweis: schreibgeschützt", "Suggerimento: sola lettura", "Indicación: solo lectura", "Indication : lecture seule", "Dica: somente leitura", "تلميح: للقراءة فقط", "संकेत: केवल पढ़ने के लिए", "ইঙ্গিত: শুধু পড়ার জন্য", "اشارہ: صرف پڑھنے کے لیے", "提示: 只读")
        Add("Нет доступа у службы", "The service has no access", "Служба не має доступу", "Der Dienst hat keinen Zugriff", "Il servizio non ha accesso", "El servicio no tiene acceso", "Le service n'a pas accès", "O serviço não tem acesso", "لا تملك الخدمة صلاحية الوصول", "सेवा के पास पहुँच नहीं है", "সার্ভিসের প্রবেশাধিকার নেই", "سروس کو رسائی حاصل نہیں", "服务无权访问")
        Add("Раздаётся", "Shared", "Роздається", "Freigegeben", "Condivisa", "Compartida", "Partagé", "Compartilhada", "مُشارَك", "साझा हो रहा है", "শেয়ার হচ্ছে", "شیئر ہو رہا ہے", "正在共享")
        Add("Отмечена, раздача выключена", "Ticked, sharing is off", "Позначена, роздачу вимкнено", "Markiert, Freigabe ist aus", "Selezionata, condivisione disattivata", "Marcada, el uso compartido está desactivado", "Cochée, le partage est désactivé", "Marcada, compartilhamento desligado", "محدَّد، والمشاركة متوقفة", "चुना गया, साझा करना बंद है", "চিহ্নিত, শেয়ার বন্ধ", "منتخب، شیئرنگ بند ہے", "已勾选，共享已关闭")
        Add("Не раздаётся", "Not shared", "Не роздається", "Nicht freigegeben", "Non condivisa", "No compartida", "Non partagé", "Não compartilhada", "غير مُشارَك", "साझा नहीं हो रहा", "শেয়ার হচ্ছে না", "شیئر نہیں ہو رہا", "未共享")
        Add("Подпапки: {0}. Подпапки как элементы: {1}. Скрытые файлы: {2}. Файлы: {3}.",
            "Subfolders: {0}. Subfolders as items: {1}. Hidden files: {2}. Files: {3}.",
            "Підпапки: {0}. Підпапки як елементи: {1}. Приховані файли: {2}. Файли: {3}.",
            "Unterordner: {0}. Unterordner als Elemente: {1}. Versteckte Dateien: {2}. Dateien: {3}.",
            "Sottocartelle: {0}. Sottocartelle come elementi: {1}. File nascosti: {2}. File: {3}.",
            "Subcarpetas: {0}. Subcarpetas como elementos: {1}. Archivos ocultos: {2}. Archivos: {3}.",
            "Sous-dossiers : {0}. Sous-dossiers comme éléments : {1}. Fichiers cachés : {2}. Fichiers : {3}.",
            "Subpastas: {0}. Subpastas como itens: {1}. Arquivos ocultos: {2}. Arquivos: {3}.",
            "المجلدات الفرعية: {0}. المجلدات الفرعية كعناصر: {1}. الملفات المخفية: {2}. الملفات: {3}.",
            "सबफ़ोल्डर: {0}. सबफ़ोल्डर आइटम के रूप में: {1}. छिपी फ़ाइलें: {2}. फ़ाइलें: {3}.",
            "সাবফোল্ডার: {0}. সাবফোল্ডার আইটেম হিসেবে: {1}. লুকানো ফাইল: {2}. ফাইল: {3}.",
            "ذیلی فولڈر: {0}. ذیلی فولڈر بطور آئٹم: {1}. چھپی فائلیں: {2}. فائلیں: {3}.",
            "子文件夹: {0}。子文件夹作为项目: {1}。隐藏文件: {2}。文件: {3}。")
        Add("любые (не только медиа)", "all files (not only media)", "будь-які (не лише медіа)", "alle Dateien (nicht nur Medien)", "tutti i file (non solo media)", "todos los archivos (no solo multimedia)", "tous les fichiers (pas seulement les médias)", "todos os arquivos (não só mídia)", "جميع الملفات (ليس الوسائط فقط)", "सभी फ़ाइलें (केवल मीडिया नहीं)", "সব ফাইল (শুধু মিডিয়া নয়)", "تمام فائلیں (صرف میڈیا نہیں)", "所有文件（不仅限媒体）")
        Add("выбранные типы", "selected types", "вибрані типи", "ausgewählte Typen", "tipi selezionati", "tipos seleccionados", "types sélectionnés", "tipos selecionados", "الأنواع المحددة", "चयनित प्रकार", "নির্বাচিত ধরন", "منتخب اقسام", "所选类型")
        Add("по типу ресурса", "by resource type", "за типом ресурсу", "nach Ressourcentyp", "in base al tipo di risorsa", "según el tipo de recurso", "selon le type de ressource", "conforme o tipo de recurso", "حسب نوع المورد", "संसाधन के प्रकार के अनुसार", "রিসোর্সের ধরন অনুযায়ী", "وسیلے کی قسم کے مطابق", "按资源类型")
        Add("только медиа", "media only", "лише медіа", "nur Medien", "solo media", "solo multimedia", "médias uniquement", "apenas mídia", "الوسائط فقط", "केवल मीडिया", "শুধু মিডিয়া", "صرف میڈیا", "仅媒体")
        ' The two values of the scan sentence, lower case inside it.
        Add("да", "yes", "так", "ja", "sì", "sí", "oui", "sim", "نعم", "हाँ", "হ্যাঁ", "ہاں", "是")
        Add("нет", "no", "ні", "nein", "no", "no", "non", "não", "لا", "नहीं", "না", "نہیں", "否")
        ' Part 11-E1: the phone-code intake sentences with the viewer's name as {0} (PhoneIntakeText; finding F-11 - the
        ' old keys spell the name; the old intake form and PhoneCodeHandOver keep them).
        Add("Передача в {0}..", "Handing over to {0}..", "Передача до {0}..", "Übergabe an {0}..", "Trasferimento a {0}..", "Entregando a {0}..", "Remise à {0}..", "Entregando ao {0}..", "جارٍ الإرسال إلى {0}..", "{0} को भेजा जा रहा है..", "{0}-এ পাঠানো হচ্ছে..", "{0} کو بھیجا جا رہا ہے..", "正在传递给 {0}..")
        Add("Код передан: подтвердите добавление в окне {0}.",
            "The code was handed over: confirm adding it in the {0} window.",
            "Код передано: підтвердьте додавання у вікні {0}.",
            "Der Code wurde übergeben: Bestätigen Sie das Hinzufügen im Fenster von {0}.",
            "Il codice è stato trasferito: confermare l'aggiunta nella finestra di {0}.",
            "El código se entregó: confirme la adición en la ventana de {0}.",
            "Le code a été transmis : confirmez l'ajout dans la fenêtre de {0}.",
            "O código foi entregue: confirme a adição na janela do {0}.",
            "تم إرسال الرمز: أكد الإضافة في نافذة {0}.",
            "कोड भेज दिया गया है: {0} विंडो में जोड़ने की पुष्टि करें।",
            "কোড পাঠানো হয়েছে: {0} উইন্ডোতে যোগ করার নিশ্চিত করুন।",
            "کوڈ بھیج دیا گیا ہے: {0} کی ونڈو میں اضافے کی تصدیق کریں۔",
            "代码已传递：请在 {0} 窗口中确认添加。")
        Add("{0} не найден на этом компьютере. Код помещён в буфер обмена - установите программу и вставьте код через «Импорт из буфера» в панели ресурсов.",
            "{0} was not found on this computer. The code is on the clipboard - install the program and paste the code through «Import from clipboard» in the resources panel.",
            "{0} не знайдено на цьому комп'ютері. Код поміщено в буфер обміну - встановіть програму та вставте код через «Імпорт з буфера» у панелі ресурсів.",
            "{0} wurde auf diesem Computer nicht gefunden. Der Code befindet sich in der Zwischenablage - installieren Sie das Programm und fügen Sie den Code über «Aus Zwischenablage importieren» im Ressourcen-Panel ein.",
            "{0} non è stato trovato su questo computer. Il codice è negli appunti: installare il programma e incollare il codice tramite «Importa dagli appunti» nel pannello delle risorse.",
            "No se encontró {0} en este ordenador. El código está en el portapapeles: instale el programa y pegue el código mediante «Importar del portapapeles» en el panel de recursos.",
            "{0} est introuvable sur cet ordinateur. Le code est dans le presse-papiers - installez le programme et collez le code via « Importer depuis le presse-papiers » dans le panneau des ressources.",
            "O {0} não foi encontrado neste computador. O código está na área de transferência - instale o programa e cole o código por «Importar da área de transferência» no painel de recursos.",
            "لم يتم العثور على {0} على هذا الكمبيوتر. الرمز في الحافظة - قم بتثبيت البرنامج والصق الرمز عبر «استيراد من الحافظة» في لوحة الموارد.",
            "इस कंप्यूटर पर {0} नहीं मिला। कोड क्लिपबोर्ड पर है - प्रोग्राम इंस्टॉल करें और संसाधन पैनल में «क्लिपबोर्ड से इंपोर्ट» से कोड पेस्ट करें।",
            "এই কম্পিউটারে {0} পাওয়া যায়নি। কোডটি ক্লিপবোর্ডে আছে - প্রোগ্রামটি ইনস্টল করুন এবং রিসোর্স প্যানেলে «ক্লিপবোর্ড থেকে ইমপোর্ট» দিয়ে কোডটি পেস্ট করুন।",
            "اس کمپیوٹر پر {0} نہیں ملا۔ کوڈ کلپ بورڈ پر ہے - پروگرام انسٹال کریں اور وسائل پینل میں «کلپ بورڈ سے امپورٹ» کے ذریعے کوڈ پیسٹ کریں۔",
            "此电脑上未找到 {0}。代码已放入剪贴板 - 请安装程序，并在资源面板中通过「从剪贴板导入」粘贴代码。")
        Add("Не удалось передать код: {0} старой версии или не ответил. Код помещён в буфер обмена - вставьте его через «Импорт из буфера» в панели ресурсов.",
            "The code could not be handed over: {0} is an older version or did not answer. The code is on the clipboard - paste it through «Import from clipboard» in the resources panel.",
            "Не вдалося передати код: {0} старої версії або не відповів. Код поміщено в буфер обміну - вставте його через «Імпорт з буфера» у панелі ресурсів.",
            "Der Code konnte nicht übergeben werden: {0} ist eine ältere Version oder hat nicht geantwortet. Der Code befindet sich in der Zwischenablage - fügen Sie ihn über «Aus Zwischenablage importieren» im Ressourcen-Panel ein.",
            "Impossibile trasferire il codice: {0} è una versione precedente o non ha risposto. Il codice è negli appunti: incollarlo tramite «Importa dagli appunti» nel pannello delle risorse.",
            "No se pudo entregar el código: {0} es una versión anterior o no respondió. El código está en el portapapeles: péguelo mediante «Importar del portapapeles» en el panel de recursos.",
            "Impossible de transmettre le code : {0} est une version ancienne ou n'a pas répondu. Le code est dans le presse-papiers - collez-le via « Importer depuis le presse-papiers » dans le panneau des ressources.",
            "Não foi possível entregar o código: o {0} é uma versão antiga ou não respondeu. O código está na área de transferência - cole-o por «Importar da área de transferência» no painel de recursos.",
            "تعذر إرسال الرمز: {0} إصدار قديم أو لم يجب. الرمز في الحافظة - الصقه عبر «استيراد من الحافظة» في لوحة الموارد.",
            "कोड भेजा नहीं जा सका: {0} पुराना संस्करण है या उसने उत्तर नहीं दिया। कोड क्लिपबोर्ड पर है - संसाधन पैनल में «क्लिपबोर्ड से इंपोर्ट» से उसे पेस्ट करें।",
            "কোডটি পাঠানো যায়নি: {0} পুরনো সংস্করণ বা সাড়া দেয়নি। কোডটি ক্লিপবোর্ডে আছে - রিসোর্স প্যানেলে «ক্লিপবোর্ড থেকে ইমপোর্ট» দিয়ে পেস্ট করুন।",
            "کوڈ بھیجا نہیں جا سکا: {0} پرانا ورژن ہے یا اس نے جواب نہیں دیا۔ کوڈ کلپ بورڈ پر ہے - وسائل پینل میں «کلپ بورڈ سے امپورٹ» کے ذریعے اسے پیسٹ کریں۔",
            "无法传递代码：{0} 版本较旧或未响应。代码已放入剪贴板 - 请在资源面板中通过「从剪贴板导入」粘贴。")
        Add("Файл создан более новой версией программы. Обновите {0}",
            "The file was made by a newer version of the program. Update {0}",
            "Файл створено новішою версією програми. Оновіть {0}",
            "Die Datei wurde von einer neueren Programmversion erstellt. Aktualisieren Sie {0}",
            "Il file è stato creato da una versione più recente del programma. Aggiornare {0}",
            "El archivo fue creado por una versión más reciente del programa. Actualice {0}",
            "Le fichier a été créé par une version plus récente du programme. Mettez {0} à jour",
            "O arquivo foi criado por uma versão mais recente do programa. Atualize o {0}",
            "تم إنشاء الملف بواسطة إصدار أحدث من البرنامج. حدِّث {0}",
            "फ़ाइल प्रोग्राम के नए संस्करण से बनी है। {0} अपडेट करें",
            "ফাইলটি প্রোগ্রামের নতুন সংস্করণ দিয়ে তৈরি। {0} আপডেট করুন",
            "فائل پروگرام کے نئے ورژن سے بنی ہے۔ {0} اپ ڈیٹ کریں",
            "该文件由更新版本的程序创建。请更新 {0}")
        ' Part 11-E1: the status of a code made without the password (PhoneCodeBuilder).
        Add("Пароль в код не включён. Скопируйте его кнопкой в группе «Доступ с телефона».",
            "The password is not included in the code. Copy it with the button in the «Phone access» group.",
            "Пароль не включено в код. Скопіюйте його кнопкою в групі «Доступ з телефона».",
            "Das Passwort ist nicht im Code enthalten. Kopieren Sie es mit der Schaltfläche in der Gruppe «Zugriff vom Telefon».",
            "La password non è inclusa nel codice. Copiarla con il pulsante nel gruppo «Accesso dal telefono».",
            "La contraseña no está incluida en el código. Cópiela con el botón del grupo «Acceso desde el teléfono».",
            "Le mot de passe n'est pas inclus dans le code. Copiez-le avec le bouton du groupe « Accès depuis le téléphone ».",
            "A senha não está incluída no código. Copie-a com o botão do grupo «Acesso pelo celular».",
            "كلمة المرور غير مضمّنة في الرمز. انسخها بالزر الموجود في مجموعة «الوصول من الهاتف».",
            "पासवर्ड कोड में शामिल नहीं है। इसे «फ़ोन से पहुँच» समूह के बटन से कॉपी करें।",
            "পাসওয়ার্ড কোডে অন্তর্ভুক্ত নয়। এটি «ফোন থেকে অ্যাক্সেস» গ্রুপের বোতাম দিয়ে কপি করুন।",
            "پاس ورڈ کوڈ میں شامل نہیں ہے۔ اسے «فون سے رسائی» گروپ کے بٹن سے کاپی کریں۔",
            "代码中不含密码。请使用「手机访问」组中的按钮复制密码。")

        ' Part 11-C: the gate content of the folders page and the server-enable job (FoldersGate).
        Add("Включить", "Turn on", "Увімкнути", "Einschalten", "Attiva", "Activar", "Activer", "Ativar",
            "تشغيل", "चालू करें", "চালু করুন", "آن کریں", "开启")
        Add("Включение общего доступа",
            "Turning on sharing",
            "Увімкнення спільного доступу",
            "Freigabe wird eingeschaltet",
            "Attivazione della condivisione",
            "Activación del uso compartido",
            "Activation du partage",
            "Ativação do compartilhamento",
            "تشغيل المشاركة",
            "साझाकरण चालू किया जा रहा है",
            "শেয়ার চালু করা হচ্ছে",
            "شیئرنگ آن ہو رہی ہے",
            "开启共享")
        Add("Что произойдёт",
            "What will happen",
            "Що відбудеться",
            "Was passiert",
            "Cosa succede",
            "Qué ocurrirá",
            "Ce qui va se passer",
            "O que vai acontecer",
            "ماذا سيحدث",
            "क्या होगा",
            "কী ঘটবে",
            "کیا ہوگا",
            "将发生什么")
        Add("Программа запустит небольшую фоновую службу и добавит для неё разрешение сетевого доступа Windows. Windows один раз спросит подтверждения администратора. Пока раздача включена, отмеченные папки доступны по сети для чтения, а папки с разрешённой записью - и для записи. Если не отмечено «Только локальная сеть», программа также автоматически открывает доступ из интернета и проверяет его через внешний сервис.",
            "The program starts a small background service and adds a Windows network-access permission for it. Windows asks for administrator confirmation once. While sharing is on, the ticked folders can be read over the network, and the ones opened for writing can be written too. Unless «LAN only» is ticked, the program also opens access from the internet automatically and checks reachability through an external service.",
            "Програма запустить невелику фонову службу й додасть для неї дозвіл мережевого доступу Windows. Windows один раз запитає підтвердження адміністратора. Поки роздача ввімкнена, позначені папки доступні мережею для читання, а папки з дозволеним записом - і для запису. Якщо не позначено «Лише локальна мережа», програма також автоматично відкриває доступ з інтернету й перевіряє його через зовнішній сервіс.",
            "Das Programm startet einen kleinen Hintergrunddienst und fügt dafür eine Windows-Netzwerkfreigabe hinzu. Windows fragt einmal nach der Bestätigung durch den Administrator. Solange die Freigabe läuft, sind die markierten Ordner im Netzwerk lesbar, und Ordner mit erlaubtem Schreibzugriff auch beschreibbar. Ist «Nur lokales Netzwerk» nicht markiert, öffnet das Programm außerdem automatisch den Zugriff aus dem Internet und prüft die Erreichbarkeit über einen externen Dienst.",
            "Il programma avvia un piccolo servizio in background e aggiunge per esso un'autorizzazione di accesso di rete di Windows. Windows chiede una volta la conferma dell'amministratore. Finché la condivisione è attiva, le cartelle selezionate sono leggibili in rete e quelle con scrittura consentita anche scrivibili. Se «Solo rete locale» non è selezionato, il programma apre automaticamente anche l'accesso da Internet e ne verifica la raggiungibilità tramite un servizio esterno.",
            "El programa inicia un pequeño servicio en segundo plano y añade para él un permiso de acceso de red de Windows. Windows pide una vez la confirmación de administrador. Mientras se comparte, las carpetas marcadas se pueden leer por la red y las que tienen la escritura permitida también se pueden escribir. Si «Solo red local» no está marcado, el programa también abre automáticamente el acceso desde internet y comprueba si es accesible mediante un servicio externo.",
            "Le programme démarre un petit service en arrière-plan et ajoute pour lui une autorisation d'accès réseau dans Windows. Windows demande une fois la confirmation de l'administrateur. Tant que le partage est actif, les dossiers cochés sont lisibles sur le réseau, et ceux ouverts en écriture sont aussi modifiables. Si «Réseau local uniquement» n'est pas coché, le programme ouvre aussi automatiquement l'accès depuis Internet et vérifie sa disponibilité via un service externe.",
            "O programa inicia um pequeno serviço em segundo plano e adiciona para ele uma permissão de acesso de rede do Windows. O Windows pede uma vez a confirmação de administrador. Enquanto o compartilhamento está ativo, as pastas marcadas podem ser lidas pela rede, e as com gravação permitida também podem ser gravadas. Se «Apenas rede local» não estiver marcado, o programa também abre automaticamente o acesso pela internet e verifica a disponibilidade por um serviço externo.",
            "سيشغّل البرنامج خدمة خلفية صغيرة ويضيف لها إذن وصول إلى الشبكة في Windows. سيطلب Windows تأكيد المسؤول مرة واحدة. ما دامت المشاركة قيد التشغيل، تكون المجلدات المحددة قابلة للقراءة عبر الشبكة، والمجلدات المسموح فيها بالكتابة قابلة للكتابة أيضًا. إذا لم يُحدَّد «الشبكة المحلية فقط»، يفتح البرنامج أيضًا الوصول من الإنترنت تلقائيًا ويتحقق من إمكانية الوصول عبر خدمة خارجية.",
            "प्रोग्राम एक छोटी पृष्ठभूमि सेवा शुरू करेगा और उसके लिए Windows नेटवर्क पहुँच की अनुमति जोड़ेगा। Windows एक बार व्यवस्थापक की पुष्टि माँगेगा। जब तक साझाकरण चालू है, चिह्नित फ़ोल्डर नेटवर्क पर पढ़े जा सकते हैं, और जिनमें लिखने की अनुमति है उनमें लिखा भी जा सकता है। यदि «केवल स्थानीय नेटवर्क» चिह्नित नहीं है, तो प्रोग्राम इंटरनेट से पहुँच भी अपने आप खोलता है और किसी बाहरी सेवा से उसकी उपलब्धता जाँचता है।",
            "প্রোগ্রামটি একটি ছোট পটভূমি পরিষেবা চালু করবে এবং সেটির জন্য Windows নেটওয়ার্ক অ্যাক্সেসের অনুমতি যোগ করবে। Windows একবার প্রশাসকের নিশ্চিতকরণ চাইবে। শেয়ার চালু থাকা অবস্থায় চিহ্নিত ফোল্ডারগুলি নেটওয়ার্কে পড়া যায়, আর যেগুলিতে লেখার অনুমতি আছে সেগুলিতে লেখাও যায়। «শুধু স্থানীয় নেটওয়ার্ক» চিহ্নিত না থাকলে প্রোগ্রাম ইন্টারনেট থেকে অ্যাক্সেসও স্বয়ংক্রিয়ভাবে খোলে এবং একটি বাহ্যিক পরিষেবা দিয়ে উপলব্ধতা যাচাই করে।",
            "پروگرام ایک چھوٹی پس منظر سروس شروع کرے گا اور اس کے لیے Windows نیٹ ورک رسائی کی اجازت شامل کرے گا۔ Windows ایک بار ایڈمنسٹریٹر کی تصدیق مانگے گا۔ جب تک شیئرنگ چل رہی ہے، نشان زد فولڈر نیٹ ورک پر پڑھے جا سکتے ہیں، اور جن میں لکھنے کی اجازت ہے ان میں لکھا بھی جا سکتا ہے۔ اگر «صرف مقامی نیٹ ورک» منتخب نہیں ہے تو پروگرام انٹرنیٹ سے رسائی بھی خودکار طور پر کھولتا ہے اور کسی بیرونی سروس کے ذریعے اس کی دستیابی جانچتا ہے۔",
            "程序将启动一个小型后台服务，并在 Windows 中为它添加一条网络访问许可。Windows 会请求一次管理员确认。共享开启期间，已勾选的文件夹可以通过网络读取，允许写入的文件夹也可以写入。如果未勾选「仅局域网」，程序还会自动开放来自互联网的访问，并通过外部服务检查是否可连通。")
        Add("Как это забрать",
            "How to take it back",
            "Як це забрати назад",
            "Wie man es zurücknimmt",
            "Come annullarlo",
            "Cómo retirarlo",
            "Comment revenir en arrière",
            "Como desfazer",
            "كيفية التراجع",
            "इसे वापस कैसे लें",
            "কীভাবে ফিরিয়ে নেবেন",
            "اسے واپس کیسے لیں",
            "如何收回")
        Add("Выключить функции сервера можно в любой момент: Настройки - «Сеть и Wi-Fi» - «Выключить функции сервера..». Список папок и пароль сохранятся.",
            "You can switch server features off at any time: Settings - «Network and Wi-Fi» - «Switch off server features..». The folder list and the password are kept.",
            "Вимкнути функції сервера можна будь-коли: Налаштування - «Мережа та Wi-Fi» - «Вимкнути функції сервера..». Список папок і пароль збережуться.",
            "Die Serverfunktionen lassen sich jederzeit ausschalten: Einstellungen - «Netzwerk und WLAN» - «Serverfunktionen ausschalten..». Ordnerliste und Kennwort bleiben erhalten.",
            "Puoi disattivare le funzioni server in qualsiasi momento: Impostazioni - «Rete e Wi-Fi» - «Disattiva le funzioni server..». L'elenco delle cartelle e la password restano.",
            "Puede desactivar las funciones de servidor en cualquier momento: Configuración - «Red y Wi-Fi» - «Desactivar las funciones de servidor..». La lista de carpetas y la contraseña se conservan.",
            "Vous pouvez désactiver les fonctions serveur à tout moment : Paramètres - «Réseau et Wi-Fi» - «Désactiver les fonctions serveur..». La liste des dossiers et le mot de passe sont conservés.",
            "É possível desligar as funções de servidor a qualquer momento: Configurações - «Rede e Wi-Fi» - «Desligar as funções de servidor..». A lista de pastas e a senha são mantidas.",
            "يمكنك إيقاف وظائف الخادم في أي وقت: الإعدادات - «الشبكة و Wi-Fi» - «إيقاف وظائف الخادم..». تبقى قائمة المجلدات وكلمة المرور.",
            "सर्वर सुविधाएँ कभी भी बंद की जा सकती हैं: सेटिंग्स - «नेटवर्क और Wi-Fi» - «सर्वर सुविधाएँ बंद करें..»। फ़ोल्डर सूची और पासवर्ड बने रहेंगे।",
            "সার্ভার বৈশিষ্ট্য যেকোনো সময় বন্ধ করা যায়: সেটিংস - «নেটওয়ার্ক ও Wi-Fi» - «সার্ভার বৈশিষ্ট্য বন্ধ করুন..»। ফোল্ডারের তালিকা ও পাসওয়ার্ড থেকে যাবে।",
            "سرور کی خصوصیات کسی بھی وقت بند کی جا سکتی ہیں: ترتیبات - «نیٹ ورک اور Wi-Fi» - «سرور کی خصوصیات بند کریں..»۔ فولڈرز کی فہرست اور پاس ورڈ برقرار رہیں گے۔",
            "可以随时关闭服务器功能：设置 - 「网络和 Wi-Fi」 - 「关闭服务器功能..」。文件夹列表和密码会保留。")

        ' ---- 11-D2: the page «Папки» ----
        Add("Папки", "Folders", "Папки", "Ordner", "Cartelle", "Carpetas", "Dossiers", "Pastas", "المجلدات", "फ़ोल्डर", "ফোল্ডার", "فولڈرز", "文件夹")
        Add("Папки этого ПК, которые телефон видит по сети. Отмеченная папка раздаётся; без отметки она остаётся в списке, но телефон её не видит.",
            "The folders of this PC that the phone sees over the network. A ticked folder is shared; without the tick it stays in the list, but the phone does not see it.",
            "Папки цього ПК, які телефон бачить мережею. Позначена папка роздається; без позначки вона лишається у списку, але телефон її не бачить.",
            "Die Ordner dieses PCs, die das Telefon im Netzwerk sieht. Ein angehakter Ordner ist freigegeben; ohne Haken bleibt er in der Liste, aber das Telefon sieht ihn nicht.",
            "Le cartelle di questo PC che il telefono vede in rete. Una cartella selezionata è condivisa; senza la spunta resta nell'elenco, ma il telefono non la vede.",
            "Las carpetas de este PC que el teléfono ve por la red. Una carpeta marcada se comparte; sin la marca sigue en la lista, pero el teléfono no la ve.",
            "Les dossiers de ce PC que le téléphone voit sur le réseau. Un dossier coché est partagé ; sans la coche il reste dans la liste, mais le téléphone ne le voit pas.",
            "As pastas deste PC que o celular vê pela rede. Uma pasta marcada é compartilhada; sem a marca ela continua na lista, mas o celular não a vê.",
            "مجلدات هذا الكمبيوتر التي يراها الهاتف عبر الشبكة. المجلد المحدد تتم مشاركته؛ وبدون التحديد يبقى في القائمة لكن الهاتف لا يراه.",
            "इस PC के वे फ़ोल्डर जिन्हें फ़ोन नेटवर्क पर देखता है। चिह्नित फ़ोल्डर साझा होता है; चिह्न के बिना वह सूची में रहता है, पर फ़ोन उसे नहीं देखता।",
            "এই PC-র যেসব ফোল্ডার ফোন নেটওয়ার্কে দেখে। টিক দেওয়া ফোল্ডার শেয়ার হয়; টিক ছাড়া সেটি তালিকায় থাকে, কিন্তু ফোন সেটি দেখে না।",
            "اس PC کے وہ فولڈرز جنہیں فون نیٹ ورک پر دیکھتا ہے۔ نشان زدہ فولڈر شیئر ہوتا ہے؛ نشان کے بغیر وہ فہرست میں رہتا ہے، لیکن فون اسے نہیں دیکھتا۔",
            "手机通过网络看到的本机文件夹。勾选的文件夹会被共享；取消勾选后它仍在列表中，但手机看不到它。")
        Add("папки", "folders", "папки", "Ordner", "cartelle", "carpetas", "dossiers", "pastas", "مجلدات", "फ़ोल्डर", "ফোল্ডার", "فولڈرز", "文件夹")
        Add("ресурсы", "resources", "ресурси", "Ressourcen", "risorse", "recursos", "ressources", "recursos", "موارد", "संसाधन", "রিসোর্স", "وسائل", "资源")
        Add("раздача", "sharing", "роздавання", "Freigabe", "condivisione", "uso compartido", "partage", "compartilhamento", "مشاركة", "साझाकरण", "শেয়ারিং", "اشتراک", "共享")
        Add("общий доступ", "shared access", "спільний доступ", "gemeinsamer Zugriff", "accesso condiviso", "acceso compartido", "accès partagé", "acesso compartilhado", "وصول مشترك", "साझा पहुँच", "শেয়ার করা অ্যাক্সেস", "مشترکہ رسائی", "共享访问")
        Add("пароль", "password", "пароль", "Kennwort", "password", "contraseña", "mot de passe", "senha", "كلمة المرور", "पासवर्ड", "পাসওয়ার্ড", "پاس ورڈ", "密码")
        Add("Папок для раздачи пока нет.", "There are no folders to share yet.", "Папок для роздавання ще немає.", "Noch keine Ordner zum Freigeben.",
            "Non ci sono ancora cartelle da condividere.", "Todavía no hay carpetas para compartir.", "Aucun dossier à partager pour le moment.",
            "Ainda não há pastas para compartilhar.", "لا توجد مجلدات للمشاركة بعد.", "अभी साझा करने के लिए कोई फ़ोल्डर नहीं है।",
            "শেয়ার করার মতো কোনো ফোল্ডার এখনও নেই।", "شیئر کرنے کے لیے ابھی کوئی فولڈر نہیں ہے۔", "还没有要共享的文件夹。")
        Add("Откройте папки этого ПК на телефоне - по Wi-Fi или через интернет. Добавьте папку, отметьте её галочкой и включите общий доступ.",
            "Open the folders of this PC on your phone - over Wi-Fi or the internet. Add a folder, tick it and switch sharing on.",
            "Відкрийте папки цього ПК на телефоні - через Wi-Fi або інтернет. Додайте папку, позначте її та ввімкніть спільний доступ.",
            "Öffnen Sie die Ordner dieses PCs auf dem Telefon - per WLAN oder über das Internet. Ordner hinzufügen, anhaken und die Freigabe einschalten.",
            "Apri le cartelle di questo PC sul telefono - via Wi-Fi o tramite Internet. Aggiungi una cartella, selezionala e attiva la condivisione.",
            "Abra las carpetas de este PC en el teléfono: por Wi-Fi o por internet. Añada una carpeta, márquela y active el uso compartido.",
            "Ouvrez les dossiers de ce PC sur votre téléphone - en Wi-Fi ou par internet. Ajoutez un dossier, cochez-le et activez le partage.",
            "Abra as pastas deste PC no celular - por Wi-Fi ou pela internet. Adicione uma pasta, marque-a e ative o compartilhamento.",
            "افتح مجلدات هذا الكمبيوتر على هاتفك - عبر Wi-Fi أو الإنترنت. أضف مجلدًا وحدده ثم شغّل المشاركة.",
            "इस PC के फ़ोल्डर अपने फ़ोन पर खोलें - Wi-Fi या इंटरनेट से। फ़ोल्डर जोड़ें, उसे चिह्नित करें और साझाकरण चालू करें।",
            "এই PC-র ফোল্ডারগুলি ফোনে খুলুন - Wi-Fi বা ইন্টারনেটের মাধ্যমে। একটি ফোল্ডার যোগ করুন, টিক দিন এবং শেয়ারিং চালু করুন।",
            "اس PC کے فولڈرز اپنے فون پر کھولیں - Wi-Fi یا انٹرنیٹ کے ذریعے۔ فولڈر شامل کریں، اس پر نشان لگائیں اور اشتراک آن کریں۔",
            "在手机上打开本机的文件夹 - 通过 Wi-Fi 或互联网。添加文件夹，勾选它，然后开启共享。")
        Add("Название на телефоне", "Name on the phone", "Назва на телефоні", "Name auf dem Telefon", "Nome sul telefono", "Nombre en el teléfono",
            "Nom sur le téléphone", "Nome no celular", "الاسم على الهاتف", "फ़ोन पर नाम", "ফোনে নাম", "فون پر نام", "手机上的名称")
        Add("Доступ", "Access", "Доступ", "Zugriff", "Accesso", "Acceso", "Accès", "Acesso", "الوصول", "पहुँच", "অ্যাক্সেস", "رسائی", "访问")
        Add("Редактировать..", "Edit..", "Редагувати..", "Bearbeiten..", "Modifica..", "Editar..", "Modifier..", "Editar..", "تحرير..", "संपादित करें..", "সম্পাদনা করুন..", "ترمیم کریں..", "编辑..")
        Add("Код с телефона..", "Code from the phone..", "Код з телефону..", "Code vom Telefon..", "Codice dal telefono..", "Código del teléfono..",
            "Code du téléphone..", "Código do celular..", "رمز من الهاتف..", "फ़ोन से कोड..", "ফোন থেকে কোড..", "فون سے کوڈ..", "来自手机的代码..")
        Add("Доступ извне..", "Access from outside..", "Доступ ззовні..", "Zugriff von außen..", "Accesso dall'esterno..", "Acceso desde fuera..",
            "Accès depuis l'extérieur..", "Acesso externo..", "الوصول من الخارج..", "बाहर से पहुँच..", "বাইরে থেকে অ্যাক্সেস..", "باہر سے رسائی..", "外部访问..")
        Add("Включает общий доступ к отмеченным папкам и выключает его. Телефоны подключаются, пока он включён. Чтобы включить, отметьте хотя бы одну папку в списке.",
            "Switches sharing for the ticked folders on and off. Phones connect while it is on. To switch it on, tick at least one folder in the list.",
            "Вмикає та вимикає спільний доступ до позначених папок. Телефони підключаються, доки він увімкнений. Щоб увімкнути, позначте принаймні одну папку в списку.",
            "Schaltet die Freigabe für die angehakten Ordner ein und aus. Telefone verbinden sich, solange sie läuft. Zum Einschalten mindestens einen Ordner in der Liste anhaken.",
            "Attiva e disattiva la condivisione per le cartelle selezionate. I telefoni si connettono finché è attiva. Per attivarla, seleziona almeno una cartella nell'elenco.",
            "Enciende y apaga el uso compartido de las carpetas marcadas. Los teléfonos se conectan mientras está encendido. Para encenderlo, marque al menos una carpeta de la lista.",
            "Active et désactive le partage des dossiers cochés. Les téléphones se connectent tant qu'il est actif. Pour l'activer, cochez au moins un dossier dans la liste.",
            "Liga e desliga o compartilhamento das pastas marcadas. Os celulares se conectam enquanto ele está ligado. Para ligar, marque ao menos uma pasta na lista.",
            "يشغّل المشاركة للمجلدات المحددة ويوقفها. تتصل الهواتف ما دامت قيد التشغيل. لتشغيلها حدد مجلدًا واحدًا على الأقل في القائمة.",
            "चिह्नित फ़ोल्डरों के लिए साझाकरण चालू और बंद करता है। जब तक यह चालू है, फ़ोन जुड़ते हैं। चालू करने के लिए सूची में कम से कम एक फ़ोल्डर चिह्नित करें।",
            "টিক দেওয়া ফোল্ডারের জন্য শেয়ারিং চালু ও বন্ধ করে। এটি চালু থাকাকালীন ফোন সংযোগ করে। চালু করতে তালিকায় অন্তত একটি ফোল্ডারে টিক দিন।",
            "نشان زدہ فولڈرز کے لیے اشتراک آن اور آف کرتا ہے۔ جب تک یہ آن ہے، فون جڑتے ہیں۔ آن کرنے کے لیے فہرست میں کم از کم ایک فولڈر پر نشان لگائیں۔",
            "为勾选的文件夹开启或关闭共享。开启时手机可以连接。要开启它，请在列表中至少勾选一个文件夹。")
        Add("Файлы в папке останутся на месте. Телефоны перестанут её видеть, а её настройки (PIN, фильтры, папка назначения) будут удалены.",
            "The files in the folder stay where they are. Phones will stop seeing it, and its settings (PIN, filters, destination folder) will be deleted.",
            "Файли в папці залишаться на місці. Телефони перестануть її бачити, а її налаштування (PIN, фільтри, папка призначення) буде видалено.",
            "Die Dateien im Ordner bleiben erhalten. Telefone sehen ihn dann nicht mehr, und seine Einstellungen (PIN, Filter, Zielordner) werden gelöscht.",
            "I file nella cartella restano al loro posto. I telefoni non la vedranno più e le sue impostazioni (PIN, filtri, cartella di destinazione) saranno eliminate.",
            "Los archivos de la carpeta se quedan donde están. Los teléfonos dejarán de verla y se eliminarán sus ajustes (PIN, filtros, carpeta de destino).",
            "Les fichiers du dossier restent en place. Les téléphones ne le verront plus et ses réglages (PIN, filtres, dossier de destination) seront supprimés.",
            "Os arquivos na pasta permanecem onde estão. Os celulares deixarão de vê-la e as configurações dela (PIN, filtros, pasta de destino) serão excluídas.",
            "ستبقى الملفات في المجلد كما هي. لن تراه الهواتف بعد الآن، وستُحذف إعداداته (PIN وعوامل التصفية ومجلد الوجهة).",
            "फ़ोल्डर की फ़ाइलें अपनी जगह पर रहेंगी। फ़ोन इसे देखना बंद कर देंगे और इसकी सेटिंग्स (PIN, फ़िल्टर, गंतव्य फ़ोल्डर) हटा दी जाएँगी।",
            "ফোল্ডারের ফাইলগুলি যেখানে আছে সেখানেই থাকবে। ফোনগুলি এটি আর দেখবে না এবং এর সেটিংস (PIN, ফিল্টার, গন্তব্য ফোল্ডার) মুছে যাবে।",
            "فولڈر کی فائلیں اپنی جگہ رہیں گی۔ فون اسے دیکھنا بند کر دیں گے اور اس کی ترتیبات (PIN، فلٹرز، منزل فولڈر) حذف کر دی جائیں گی۔",
            "文件夹中的文件会保留在原处。手机将看不到它，其设置（PIN、筛选条件、目标文件夹）也会被删除。")
        Add("Убрать папку из раздачи?", "Remove the folder from sharing?", "Прибрати папку з роздавання?", "Ordner aus der Freigabe entfernen?",
            "Rimuovere la cartella dalla condivisione?", "¿Quitar la carpeta del uso compartido?", "Retirer le dossier du partage ?",
            "Remover a pasta do compartilhamento?", "هل تريد إزالة المجلد من المشاركة؟", "फ़ोल्डर को साझाकरण से हटाएँ?",
            "শেয়ারিং থেকে ফোল্ডারটি সরাবেন?", "فولڈر کو اشتراک سے ہٹائیں؟", "要从共享中移除该文件夹吗？")
        Add("Убрать папку «{0}» из раздачи?", "Remove the folder «{0}» from sharing?", "Прибрати папку «{0}» з роздачі?",
            "Den Ordner «{0}» aus der Freigabe entfernen?", "Rimuovere la cartella «{0}» dalla condivisione?",
            "¿Quitar la carpeta «{0}» del uso compartido?", "Retirer le dossier «{0}» du partage ?",
            "Remover a pasta «{0}» do compartilhamento?", "إزالة المجلد «{0}» من المشاركة؟", "फ़ोल्डर «{0}» को साझा करने से हटाएँ?",
            "ফোল্ডার «{0}» শেয়ার থেকে সরাবেন?", "فولڈر «{0}» کو شیئرنگ سے ہٹائیں؟", "要将文件夹「{0}」从共享中移除吗？")
        Add("Остановить раздачу?", "Stop sharing?", "Зупинити роздавання?", "Freigabe beenden?", "Interrompere la condivisione?",
            "¿Detener el uso compartido?", "Arrêter le partage ?", "Parar o compartilhamento?", "هل تريد إيقاف المشاركة؟", "साझाकरण रोकें?",
            "শেয়ারিং বন্ধ করবেন?", "اشتراک روکیں؟", "要停止共享吗？")
        Add("Снять отметку", "Untick", "Зняти позначку", "Haken entfernen", "Deseleziona", "Quitar la marca", "Décocher", "Desmarcar",
            "إلغاء التحديد", "चिह्न हटाएँ", "টিক সরান", "نشان ہٹائیں", "取消勾选")

        ' ---- 11-D2: the details pane and the dialog `resource-params` ----
        Add("Папка на этом ПК", "Folder on this PC", "Папка на цьому ПК", "Ordner auf diesem PC", "Cartella su questo PC", "Carpeta en este PC",
            "Dossier sur ce PC", "Pasta neste PC", "المجلد على هذا الكمبيوتر", "इस PC पर फ़ोल्डर", "এই PC-র ফোল্ডার", "اس PC پر فولڈر", "本机上的文件夹")
        Add("Тип ресурса", "Resource type", "Тип ресурсу", "Ressourcentyp", "Tipo di risorsa", "Tipo de recurso", "Type de ressource",
            "Tipo de recurso", "نوع المورد", "संसाधन का प्रकार", "রিসোর্সের ধরন", "وسیلے کی قسم", "资源类型")
        Add("Сканирование", "Scanning", "Сканування", "Durchsuchen", "Scansione", "Exploración", "Analyse", "Varredura",
            "الفحص", "स्कैन", "স্ক্যান", "اسکین", "扫描")
        Add("не задан", "not set", "не задано", "nicht festgelegt", "non impostato", "no definido", "non défini", "não definido",
            "غير معيّن", "सेट नहीं", "সেট করা নেই", "مقرر نہیں", "未设置")
        Add("Слайд-шоу", "Slideshow", "Слайд-шоу", "Diashow", "Slideshow", "Pase de diapositivas", "Diaporama", "Apresentação", "عرض الشرائح", "स्लाइडशो", "স্লাইডশো", "سلائیڈ شو", "幻灯片")
        Add("Доступ службы", "Service access", "Доступ служби", "Dienstzugriff", "Accesso del servizio", "Acceso del servicio",
            "Accès du service", "Acesso do serviço", "وصول الخدمة", "सेवा की पहुँच", "পরিষেবার অ্যাক্সেস", "سروس کی رسائی", "服务访问权限")
        Add("Дать доступ службе..", "Grant the service access..", "Надати службі доступ..", "Dem Dienst Zugriff geben..", "Concedi l'accesso al servizio..",
            "Dar acceso al servicio..", "Donner l'accès au service..", "Conceder acesso ao serviço..", "منح الخدمة حق الوصول..",
            "सेवा को पहुँच दें..", "পরিষেবাকে অ্যাক্সেস দিন..", "سروس کو رسائی دیں..", "授予服务访问权限..")
        Add("Папка «{0}» добавлена.", "Folder «{0}» added.", "Папку «{0}» додано.", "Ordner «{0}» hinzugefügt.", "Cartella «{0}» aggiunta.",
            "Carpeta «{0}» añadida.", "Dossier «{0}» ajouté.", "Pasta «{0}» adicionada.", "تمت إضافة المجلد «{0}».",
            "फ़ोल्डर «{0}» जोड़ा गया।", "ফোল্ডার «{0}» যোগ করা হয়েছে।", "فولڈر «{0}» شامل ہو گیا۔", "已添加文件夹「{0}」。")
        Add("Папка недоступна службе", "The service cannot reach the folder", "Папка недоступна службі", "Der Dienst erreicht den Ordner nicht",
            "Il servizio non può accedere alla cartella", "El servicio no puede acceder a la carpeta", "Le service n'a pas accès au dossier",
            "O serviço não acessa a pasta", "المجلد غير متاح للخدمة", "सेवा इस फ़ोल्डर तक नहीं पहुँच सकती",
            "পরিষেবা ফোল্ডারটি অ্যাক্সেস করতে পারে না", "سروس فولڈر تک رسائی نہیں رکھتی", "服务无法访问该文件夹")
        Add("Добавить", "Add", "Додати", "Hinzufügen", "Aggiungi", "Añadir", "Ajouter", "Adicionar", "إضافة", "जोड़ें", "যোগ করুন", "شامل کریں", "添加")
        Add("Папка, которую увидит телефон.", "The folder the phone will see.", "Папка, яку побачить телефон.", "Der Ordner, den das Telefon sehen wird.",
            "La cartella che il telefono vedrà.", "La carpeta que verá el teléfono.", "Le dossier que le téléphone verra.",
            "A pasta que o celular verá.", "المجلد الذي سيراه الهاتف.", "वह फ़ोल्डर जिसे फ़ोन देखेगा।", "যে ফোল্ডারটি ফোন দেখবে।",
            "وہ فولڈر جسے فون دیکھے گا۔", "手机将看到的文件夹。")
        Add("Путь нельзя изменить: чтобы раздать другую папку, добавьте её и уберите эту.",
            "The path cannot be changed: to share another folder, add it and remove this one.",
            "Шлях змінити не можна: щоб роздати іншу папку, додайте її та приберіть цю.",
            "Der Pfad lässt sich nicht ändern: Um einen anderen Ordner freizugeben, fügen Sie ihn hinzu und entfernen diesen.",
            "Il percorso non si può cambiare: per condividere un'altra cartella, aggiungila e rimuovi questa.",
            "La ruta no se puede cambiar: para compartir otra carpeta, añádala y quite esta.",
            "Le chemin ne peut pas être modifié : pour partager un autre dossier, ajoutez-le et retirez celui-ci.",
            "O caminho não pode ser alterado: para compartilhar outra pasta, adicione-a e remova esta.",
            "لا يمكن تغيير المسار: لمشاركة مجلد آخر أضفه وأزل هذا المجلد.",
            "पथ बदला नहीं जा सकता: दूसरा फ़ोल्डर साझा करने के लिए उसे जोड़ें और इसे हटाएँ।",
            "পথ বদলানো যায় না: অন্য ফোল্ডার শেয়ার করতে সেটি যোগ করুন এবং এটি সরান।",
            "راستہ تبدیل نہیں ہو سکتا: دوسرا فولڈر شیئر کرنے کے لیے اسے شامل کریں اور اسے ہٹا دیں۔",
            "路径无法更改：要共享其他文件夹，请添加它并移除此文件夹。")
        Add("Заметка к ресурсу; уходит телефону в коде подключения и в файле .fmscfg.",
            "A note on the resource; it goes to the phone in the connection code and in the .fmscfg file.",
            "Нотатка до ресурсу; передається телефону в коді підключення та у файлі .fmscfg.",
            "Eine Notiz zur Ressource; sie geht mit dem Verbindungscode und der Datei .fmscfg an das Telefon.",
            "Una nota sulla risorsa; arriva al telefono nel codice di connessione e nel file .fmscfg.",
            "Una nota del recurso; llega al teléfono en el código de conexión y en el archivo .fmscfg.",
            "Une note sur la ressource ; elle est transmise au téléphone dans le code de connexion et dans le fichier .fmscfg.",
            "Uma nota do recurso; vai para o celular no código de conexão e no arquivo .fmscfg.",
            "ملاحظة على المورد؛ تصل إلى الهاتف ضمن رمز الاتصال وملف .fmscfg.",
            "संसाधन पर टिप्पणी; यह कनेक्शन कोड और .fmscfg फ़ाइल में फ़ोन तक जाती है।",
            "রিসোর্সের নোট; এটি সংযোগ কোড ও .fmscfg ফাইলে ফোনে যায়।",
            "وسیلے پر نوٹ؛ یہ کنکشن کوڈ اور .fmscfg فائل میں فون تک جاتا ہے۔",
            "资源备注；它会随连接代码和 .fmscfg 文件发送到手机。")
        Add("Вложенные папки показываются отдельными элементами списка.", "Nested folders are shown as separate list items.",
            "Вкладені папки показуються окремими елементами списку.", "Unterordner erscheinen als eigene Listeneinträge.",
            "Le sottocartelle compaiono come elementi separati dell'elenco.", "Las subcarpetas aparecen como elementos separados de la lista.",
            "Les sous-dossiers apparaissent comme des éléments distincts de la liste.", "As subpastas aparecem como itens separados da lista.",
            "تظهر المجلدات الفرعية كعناصر منفصلة في القائمة.", "भीतरी फ़ोल्डर सूची में अलग प्रविष्टियों के रूप में दिखते हैं।",
            "ভিতরের ফোল্ডারগুলি তালিকায় আলাদা আইটেম হিসেবে দেখা যায়।", "اندرونی فولڈرز فہرست میں الگ اندراجات کے طور پر دکھائے جاتے ہیں۔",
            "子文件夹作为单独的列表项显示。")
        Add("Что показывать", "What to show", "Що показувати", "Was angezeigt wird", "Cosa mostrare", "Qué mostrar", "Ce qu'il faut afficher",
            "O que mostrar", "ما الذي يُعرض", "क्या दिखाएँ", "কী দেখাবে", "کیا دکھایا جائے", "显示内容")
        Add("Телефон видит файлы и во вложенных папках.", "The phone sees the files in nested folders too.", "Телефон бачить файли й у вкладених папках.",
            "Das Telefon sieht auch die Dateien in Unterordnern.", "Il telefono vede anche i file nelle sottocartelle.",
            "El teléfono ve también los archivos de las subcarpetas.", "Le téléphone voit aussi les fichiers des sous-dossiers.",
            "O celular também vê os arquivos das subpastas.", "يرى الهاتف الملفات في المجلدات الفرعية أيضًا.",
            "फ़ोन भीतरी फ़ोल्डरों की फ़ाइलें भी देखता है।", "ফোন ভিতরের ফোল্ডারের ফাইলও দেখে।", "فون اندرونی فولڈرز کی فائلیں بھی دیکھتا ہے۔",
            "手机也能看到子文件夹中的文件。")
        Add("Файлы с атрибутом «скрытый» тоже видны телефону.", "Files with the «hidden» attribute are visible to the phone too.",
            "Файли з атрибутом «прихований» теж видно телефону.", "Auch Dateien mit dem Attribut «versteckt» sind für das Telefon sichtbar.",
            "Anche i file con l'attributo «nascosto» sono visibili al telefono.", "Los archivos con el atributo «oculto» también son visibles para el teléfono.",
            "Les fichiers ayant l'attribut «caché» sont eux aussi visibles par le téléphone.",
            "Os arquivos com o atributo «oculto» também ficam visíveis para o celular.", "الملفات ذات السمة «مخفي» تظهر للهاتف أيضًا.",
            "«छिपी» विशेषता वाली फ़ाइलें भी फ़ोन को दिखती हैं।", "«লুকানো» অ্যাট্রিবিউটের ফাইলও ফোনে দেখা যায়।",
            "«پوشیدہ» وصف والی فائلیں بھی فون کو نظر آتی ہیں۔", "带有「隐藏」属性的文件手机也能看到。")
        Add("Телефон видит любые файлы папки, а не только изображения, видео и другие медиа.",
            "The phone sees every file of the folder, not only images, video and other media.",
            "Телефон бачить будь-які файли папки, а не лише зображення, відео та інші медіа.",
            "Das Telefon sieht alle Dateien des Ordners, nicht nur Bilder, Videos und andere Medien.",
            "Il telefono vede tutti i file della cartella, non solo immagini, video e altri contenuti multimediali.",
            "El teléfono ve todos los archivos de la carpeta, no solo imágenes, vídeos y otros contenidos multimedia.",
            "Le téléphone voit tous les fichiers du dossier, pas seulement les images, les vidéos et les autres médias.",
            "O celular vê todos os arquivos da pasta, não só imagens, vídeos e outras mídias.",
            "يرى الهاتف كل ملفات المجلد، لا الصور والفيديو والوسائط الأخرى فقط.",
            "फ़ोन फ़ोल्डर की हर फ़ाइल देखता है, केवल चित्र, वीडियो और अन्य मीडिया ही नहीं।",
            "ফোন ফোল্ডারের সব ফাইল দেখে, শুধু ছবি, ভিডিও ও অন্যান্য মিডিয়া নয়।",
            "فون فولڈر کی ہر فائل دیکھتا ہے، صرف تصاویر، ویڈیو اور دیگر میڈیا نہیں۔",
            "手机能看到文件夹中的所有文件，而不仅是图片、视频和其他媒体。")
        Add("Слайд-шоу, секунд", "Slideshow, seconds", "Слайд-шоу, секунд", "Diashow, Sekunden", "Slideshow, secondi",
            "Pase de diapositivas, segundos", "Diaporama, secondes", "Apresentação, segundos", "عرض الشرائح، بالثواني",
            "स्लाइडशो, सेकंड", "স্লাইডশো, সেকেন্ড", "سلائیڈ شو، سیکنڈ", "幻灯片（秒）")
        Add("Как часто листать фото в слайд-шоу на телефоне.", "How often the slideshow on the phone moves to the next photo.",
            "Як часто гортати фото в слайд-шоу на телефоні.", "Wie oft die Diashow auf dem Telefon zum nächsten Foto wechselt.",
            "Ogni quanto lo slideshow sul telefono passa alla foto successiva.", "Cada cuánto pasa de foto el pase de diapositivas en el teléfono.",
            "À quelle fréquence le diaporama du téléphone passe à la photo suivante.", "De quanto em quanto tempo a apresentação no celular troca de foto.",
            "عدد مرات الانتقال بين الصور في عرض الشرائح على الهاتف.", "फ़ोन के स्लाइडशो में फ़ोटो कितनी देर में बदलें।",
            "ফোনের স্লাইডশোতে কত পরপর ছবি বদলাবে।", "فون کے سلائیڈ شو میں تصویر کتنی دیر بعد بدلے۔", "手机上幻灯片切换照片的间隔。")
        Add("с", "s", "с", "s", "s", "s", "s", "s", "ث", "से", "সে", "سیکنڈ", "秒")
        Add("Доступ телефона к папке", "Phone access to the folder", "Доступ телефону до папки", "Zugriff des Telefons auf den Ordner",
            "Accesso del telefono alla cartella", "Acceso del teléfono a la carpeta", "Accès du téléphone au dossier",
            "Acesso do celular à pasta", "وصول الهاتف إلى المجلد", "फ़ोल्डर तक फ़ोन की पहुँच", "ফোল্ডারে ফোনের অ্যাক্সেস",
            "فولڈر تک فون کی رسائی", "手机对文件夹的访问权限")
        Add("PIN для ресурса", "PIN for the resource", "PIN для ресурсу", "PIN für die Ressource", "PIN per la risorsa", "PIN del recurso",
            "PIN de la ressource", "PIN do recurso", "رمز PIN للمورد", "संसाधन का PIN", "রিসোর্সের PIN", "وسیلے کا PIN", "资源 PIN")
        Add("Если задан PIN, другие устройства попросят его перед открытием папки.",
            "If a PIN is set, other devices will ask for it before opening the folder.",
            "Якщо задано PIN, інші пристрої попросять його перед відкриттям папки.",
            "Wenn eine PIN festgelegt ist, fragen andere Geräte vor dem Öffnen des Ordners danach.",
            "Se è impostato un PIN, gli altri dispositivi lo chiederanno prima di aprire la cartella.",
            "Si se establece un PIN, los otros dispositivos lo pedirán antes de abrir la carpeta.",
            "Si un PIN est défini, les autres appareils le demanderont avant d'ouvrir le dossier.",
            "Se um PIN for definido, outros dispositivos o solicitarão antes de abrir a pasta.",
            "إذا تم تعيين PIN، فستطلبه الأجهزة الأخرى قبل فتح المجلد.",
            "अगर PIN सेट है, तो दूसरे डिवाइस फ़ोल्डर खोलने से पहले इसे माँगेंगे।",
            "PIN সেট করা থাকলে, অন্য ডিভাইসগুলো ফোল্ডার খোলার আগে এটি চাইবে।",
            "اگر PIN مقرر ہو تو دوسرے آلات فولڈر کھولنے سے پہلے اسے مانگیں گے۔",
            "如果设置了 PIN，其他设备会在打开文件夹前询问。")
        Add("Точный набор типов", "Exact set of types", "Точний набір типів", "Genaue Typauswahl", "Insieme esatto di tipi",
            "Conjunto exacto de tipos", "Sélection précise des types", "Conjunto exato de tipos", "مجموعة الأنواع بدقة",
            "प्रकारों का सटीक समूह", "ধরনের নির্দিষ্ট সেট", "اقسام کا درست مجموعہ", "精确的类型组合")
        Add("Укажите папку.", "Choose a folder.", "Укажіть папку.", "Geben Sie einen Ordner an.", "Indica una cartella.", "Indique una carpeta.",
            "Indiquez un dossier.", "Informe uma pasta.", "حدد مجلدًا.", "कोई फ़ोल्डर बताएँ।", "একটি ফোল্ডার দিন।", "ایک فولڈر بتائیں۔", "请指定文件夹。")
        Add("Не удалось сохранить ресурс.", "The resource could not be saved.", "Не вдалося зберегти ресурс.", "Die Ressource konnte nicht gespeichert werden.", "Impossibile salvare la risorsa.", "No se pudo guardar el recurso.", "Impossible d'enregistrer la ressource.", "Não foi possível salvar o recurso.", "تعذّر حفظ المورد.", "संसाधन सहेजा नहीं जा सका।", "রিসোর্স সংরক্ষণ করা যায়নি।", "وسیلہ محفوظ نہیں ہو سکا۔", "无法保存资源。")
        Add("Телефон может добавлять, переименовывать и удалять файлы.", "The phone can add, rename and delete files.",
            "Телефон може додавати, перейменовувати та видаляти файли.", "Das Telefon kann Dateien hinzufügen, umbenennen und löschen.",
            "Il telefono può aggiungere, rinominare ed eliminare file.", "El teléfono puede añadir, renombrar y eliminar archivos.",
            "Le téléphone peut ajouter, renommer et supprimer des fichiers.", "O celular pode adicionar, renomear e excluir arquivos.",
            "يمكن للهاتف إضافة الملفات وإعادة تسميتها وحذفها.", "फ़ोन फ़ाइलें जोड़, नाम बदल और हटा सकता है।",
            "ফোন ফাইল যোগ, নাম বদল ও মুছতে পারে।", "فون فائلیں شامل، ان کا نام تبدیل اور حذف کر سکتا ہے۔", "手机可以添加、重命名和删除文件。")
        Add("Только чтение - сервер запрещает изменения", "Read only - the server forbids changes", "Лише читання - сервер забороняє зміни",
            "Nur lesen - der Server verbietet Änderungen", "Sola lettura - il server vieta le modifiche", "Solo lectura: el servidor prohíbe los cambios",
            "Lecture seule - le serveur interdit les modifications", "Somente leitura - o servidor proíbe alterações",
            "للقراءة فقط - يمنع الخادم أي تغيير", "केवल पढ़ना - सर्वर बदलाव रोकता है", "শুধু পড়া - সার্ভার পরিবর্তন নিষেধ করে",
            "صرف پڑھنا - سرور تبدیلی سے روکتا ہے", "只读 - 服务器禁止更改")
        Add("Папка-получатель", "Destination folder", "Папка-отримувач", "Zielordner", "Cartella di destinazione", "Carpeta de destino",
            "Dossier de destination", "Pasta de destino", "مجلد الوجهة", "गंतव्य फ़ोल्डर", "গন্তব্য ফোল্ডার", "منزل فولڈر", "目标文件夹")
        Add("В неё можно копировать и переносить с телефона. Папка станет доступна на запись; ресурс попадёт в список получателей. Цвет метки выберет приложение.",
            "Files can be copied and moved into it from the phone. The folder becomes writable; the resource joins the list of destinations. The app picks the label colour.",
            "У неї можна копіювати та переносити з телефону. Папка стане доступною для запису; ресурс потрапить до списку отримувачів. Колір мітки вибере застосунок.",
            "Vom Telefon aus lässt sich hineinkopieren und hineinverschieben. Der Ordner wird beschreibbar; die Ressource kommt in die Liste der Ziele. Die Farbe der Markierung wählt die App.",
            "Dal telefono vi si può copiare e spostare. La cartella diventa scrivibile; la risorsa entra nell'elenco delle destinazioni. Il colore dell'etichetta lo sceglie l'app.",
            "Desde el teléfono se puede copiar y mover a ella. La carpeta admitirá escritura; el recurso entra en la lista de destinos. La aplicación elige el color de la etiqueta.",
            "On peut y copier et y déplacer des fichiers depuis le téléphone. Le dossier devient accessible en écriture ; la ressource rejoint la liste des destinations. L'application choisit la couleur du repère.",
            "É possível copiar e mover arquivos para ela pelo celular. A pasta passa a aceitar gravação; o recurso entra na lista de destinos. O aplicativo escolhe a cor da etiqueta.",
            "يمكن النسخ والنقل إليه من الهاتف. يصبح المجلد قابلًا للكتابة؛ وينضم المورد إلى قائمة الوجهات. يختار التطبيق لون العلامة.",
            "फ़ोन से इसमें कॉपी और स्थानांतरण किया जा सकता है। फ़ोल्डर लिखने योग्य हो जाएगा; संसाधन गंतव्यों की सूची में जुड़ेगा। लेबल का रंग ऐप चुनेगा।",
            "ফোন থেকে এতে কপি ও সরানো যায়। ফোল্ডারটি লেখার যোগ্য হবে; রিসোর্সটি গন্তব্য তালিকায় যাবে। লেবেলের রং অ্যাপ বেছে নেবে।",
            "فون سے اس میں کاپی اور منتقلی ہو سکتی ہے۔ فولڈر میں لکھا جا سکے گا؛ وسیلہ منزلوں کی فہرست میں شامل ہوگا۔ لیبل کا رنگ ایپ چنے گی۔",
            "可以从手机向其中复制和移动文件。该文件夹将可写入；资源会加入目标列表。标记颜色由应用选择。")
        Add("Раздача работает - папок: {0}", "Sharing is on - folders: {0}", "Роздавання працює - папок: {0}",
            "Freigabe läuft - Ordner: {0}", "Condivisione attiva - cartelle: {0}",
            "Uso compartido activo - carpetas: {0}", "Partage actif - dossiers : {0}",
            "Compartilhamento ativo - pastas: {0}", "المشاركة تعمل - المجلدات: {0}",
            "साझाकरण चालू है - फ़ोल्डर: {0}", "শেয়ারিং চালু আছে - ফোল্ডার: {0}",
            "اشتراک چل رہا ہے - فولڈرز: {0}", "共享正在运行 - 文件夹：{0}")

        ' Part 11-F2: the titles and the affirmative answers of the firewall repair question (FirewallRepair).
        Add("Восстановить службу раздачи?", "Repair the sharing service?", "Відновити службу роздачі?",
            "Freigabedienst reparieren?", "Ripristinare il servizio di condivisione?", "¿Reparar el servicio de uso compartido?",
            "Réparer le service de partage ?", "Reparar o serviço de compartilhamento?", "هل تريد إصلاح خدمة المشاركة؟",
            "साझाकरण सेवा ठीक करें?", "শেয়ারিং পরিষেবা মেরামত করবেন?", "شیئرنگ سروس کی مرمت کریں؟", "要修复共享服务吗？")
        Add("Открыть порт в брандмауэре?", "Open the port in the firewall?", "Відкрити порт у брандмауері?",
            "Port in der Firewall öffnen?", "Aprire la porta nel firewall?", "¿Abrir el puerto en el firewall?",
            "Ouvrir le port dans le pare-feu ?", "Abrir a porta no firewall?", "هل تريد فتح المنفذ في جدار الحماية؟",
            "फ़ायरवॉल में पोर्ट खोलें?", "ফায়ারওয়ালে পোর্ট খুলবেন?", "فائر وال میں پورٹ کھولیں؟", "要在防火墙中开放端口吗？")
        Add("Восстановить", "Repair", "Відновити", "Reparieren", "Ripristina", "Reparar", "Réparer", "Reparar",
            "إصلاح", "ठीक करें", "মেরামত করুন", "مرمت کریں", "修复")
        Add("Открыть порт", "Open the port", "Відкрити порт", "Port öffnen", "Apri la porta", "Abrir el puerto",
            "Ouvrir le port", "Abrir a porta", "فتح المنفذ", "पोर्ट खोलें", "পোর্ট খুলুন", "پورٹ کھولیں", "开放端口")
        ' FMSWIN-1594: portless firewall repair prompts when the worker is stopped or in personal relay mode.
        Add("Восстановить регистрацию службы раздачи и правила брандмауэра? Служба перезапустится, раздача прервётся на несколько секунд. Windows попросит подтверждения администратора.",
            "Repair the sharing service registration and firewall rules? The service restarts and sharing pauses for a few seconds. Windows asks for administrator confirmation.",
            "Відновити реєстрацію служби роздачі та правила брандмауера? Служба перезапуститься, роздача перерветься на кілька секунд. Windows попросить підтвердження адміністратора.",
            "Registrierung des Freigabedienstes und Firewall-Regeln reparieren? Der Dienst wird neu gestartet, die Freigabe pausiert kurz. Windows bittet um Administratorbestätigung.",
            "Ripristinare la registrazione del servizio di condivisione e le regole del firewall? Il servizio si riavvia e la condivisione si interrompe per alcuni secondi. Windows chiederà la conferma dell'amministratore.",
            "¿Reparar el registro del servicio de uso compartido y las reglas del firewall? El servicio se reinicia y el uso compartido se detiene unos segundos. Windows pedirá confirmación de administrador.",
            "Réparer l'enregistrement du service de partage et les règles du pare-feu ? Le service redémarre et le partage s'interrompt quelques secondes. Windows demandera la confirmation de l'administrateur.",
            "Reparar o registro do serviço de compartilhamento e as regras do firewall? O serviço é reiniciado e o compartilhamento pausa por alguns segundos. O Windows pedirá confirmação de administrador.",
            "هل تريد إصلاح تسجيل خدمة المشاركة وقواعد جدار الحماية؟ ستُعاد تشغيل الخدمة وتتوقف المشاركة لبضع ثوانٍ. سيطلب Windows تأكيد المسؤول.",
            "साझाकरण सेवा का पंजीकरण और फ़ायरवॉल नियम ठीक करें? सेवा फिर से शुरू होगी और साझाकरण कुछ सेकंड के लिए रुकेगा। Windows व्यवस्थापक की पुष्टि माँगेगा।",
            "শেয়ারিং পরিষেবার নিবন্ধন ও ফায়ারওয়াল নিয়ম মেরামত করবেন? পরিষেবাটি পুনরায় চালু হবে এবং শেয়ারিং কয়েক সেকেন্ডের জন্য থামবে। Windows প্রশাসকের নিশ্চিতকরণ চাইবে।",
            "شیئرنگ سروس کی رجسٹریشن اور فائر وال اصولوں کی مرمت کریں؟ سروس دوبارہ شروع ہوگی اور شیئرنگ چند سیکنڈ کے لیے رکے گی۔ Windows ایڈمنسٹریٹر کی تصدیق مانگے گا۔",
            "要修复共享服务注册和防火墙规则吗？服务将重启，共享会暂停几秒钟。Windows 会请求管理员确认。")
        Add("Убрать запрещающие правила и разрешить программе раздачи доступ в брандмауэре Windows? Windows попросит подтверждения администратора.",
            "Remove blocking rules and allow the sharing program in Windows Firewall? Windows asks for administrator confirmation.",
            "Прибрати заборонні правила й дозволити програмі роздачі доступ у брандмауері Windows? Windows попросить підтвердження адміністратора.",
            "Blockierungsregeln entfernen und dem Freigabeprogramm Zugriff in der Windows-Firewall erlauben? Windows bittet um Administratorbestätigung.",
            "Rimuovere le regole di blocco e consentire al programma di condivisione l'accesso in Windows Firewall? Windows chiederà la conferma dell'amministratore.",
            "¿Quitar las reglas de bloqueo y permitir el acceso del programa de uso compartido en el Firewall de Windows? Windows pedirá confirmación de administrador.",
            "Supprimer les règles de blocage et autoriser le programme de partage dans le pare-feu Windows ? Windows demandera la confirmation de l'administrateur.",
            "Remover as regras de bloqueio e permitir que o programa de compartilhamento acesse a rede no Firewall do Windows? O Windows pedirá confirmação de administrador.",
            "هل تريد إزالة قواعد الحظر والسماح لبرنامج المشاركة بالوصول في جدار حماية Windows؟ سيطلب Windows تأكيد المسؤول.",
            "अवरोध नियम हटाकर साझाकरण प्रोग्राम को Windows फ़ायरवॉल में अनुमति दें? Windows व्यवस्थापक की पुष्टि माँगेगा।",
            "ব্লক নিয়ম সরিয়ে শেয়ারিং প্রোগ্রামকে Windows ফায়ারওয়ালে অনুমতি দেবেন? Windows প্রশাসকের নিশ্চিতকরণ চাইবে।",
            "بلاک اصول ہٹا کر شیئرنگ پروگرام کو Windows فائر وال میں اجازت دیں؟ Windows ایڈمنسٹریٹر کی تصدیق مانگے گا۔",
            "要移除阻止规则并在 Windows 防火墙中允许共享程序吗？Windows 会请求管理员确认。")

        ' Part 11-F1: the rows of the page «Доступ из интернета» (InternetAccessModel, InternetProbe).
        Add("{0}, автоматически (UPnP)", "{0}, automatically (UPnP)", "{0}, автоматично (UPnP)", "{0}, automatisch (UPnP)",
            "{0}, automaticamente (UPnP)", "{0}, automáticamente (UPnP)", "{0}, automatiquement (UPnP)",
            "{0}, automaticamente (UPnP)", "{0}، تلقائيًا (UPnP)", "{0}, अपने-आप (UPnP)", "{0}, স্বয়ংক্রিয়ভাবে (UPnP)",
            "{0}، خودکار (UPnP)", "{0}，自动（UPnP）")
        Add("{0}, вручную на роутере", "{0}, manually on the router", "{0}, вручну на роутері", "{0}, manuell am Router",
            "{0}, manualmente sul router", "{0}, manualmente en el router", "{0}, manuellement sur le routeur",
            "{0}, manualmente no roteador", "{0}، يدويًا على الموجّه", "{0}, राउटर पर हाथ से", "{0}, রাউটারে হাতে",
            "{0}، روٹر پر دستی طور پر", "{0}，在路由器上手动设置")
        Add("Порт {0} открыт в брандмауэре Windows", "Port {0} is open in Windows Firewall",
            "Порт {0} відкрито в брандмауері Windows", "Port {0} ist in der Windows-Firewall offen",
            "La porta {0} è aperta in Windows Firewall", "El puerto {0} está abierto en el Firewall de Windows",
            "Le port {0} est ouvert dans le pare-feu Windows", "A porta {0} está aberta no Firewall do Windows",
            "المنفذ {0} مفتوح في جدار حماية Windows", "पोर्ट {0} Windows फ़ायरवॉल में खुला है",
            "পোর্ট {0} Windows ফায়ারওয়ালে খোলা আছে", "پورٹ {0} Windows فائر وال میں کھلا ہے", "端口 {0} 已在 Windows 防火墙中开放")
        Add("Брандмауэр Windows закрывает порт {0} - устройства в этой сети не подключатся напрямую.",
            "Windows Firewall blocks port {0} - devices on this network will not connect directly.",
            "Брандмауер Windows закриває порт {0} - пристрої в цій мережі не підключаться напряму.",
            "Die Windows-Firewall blockiert Port {0} - Geräte in diesem Netzwerk können sich nicht direkt verbinden.",
            "Windows Firewall blocca la porta {0}: i dispositivi in questa rete non possono collegarsi direttamente.",
            "El Firewall de Windows bloquea el puerto {0}: los dispositivos de esta red no se conectarán directamente.",
            "Le pare-feu Windows bloque le port {0} - les appareils de ce réseau ne pourront pas se connecter directement.",
            "O Firewall do Windows bloqueia a porta {0} - os dispositivos nesta rede não se conectarão diretamente.",
            "جدار حماية Windows يحظر المنفذ {0} - لن تتصل الأجهزة في هذه الشبكة مباشرة.",
            "Windows फ़ायरवॉल पोर्ट {0} को रोक रहा है - इस नेटवर्क के डिवाइस सीधे कनेक्ट नहीं हो पाएँगे।",
            "Windows ফায়ারওয়াল পোর্ট {0} আটকে রেখেছে - এই নেটওয়ার্কের ডিভাইসগুলি সরাসরি সংযুক্ত হতে পারবে না।",
            "Windows فائر وال پورٹ {0} کو روک رہا ہے - اس نیٹ ورک کے آلات براہِ راست منسلک نہیں ہو سکیں گے۔",
            "Windows 防火墙阻止了端口 {0} - 此网络中的设备无法直接连接。")
        Add("Брандмауэр Windows закрывает порт {0} - устройства в этой сети не подключатся напрямую; устройства учётной записи подключаются через сервер обмена.",
            "Windows Firewall blocks port {0} - devices on this network will not connect directly; your account's devices still connect through the exchange server.",
            "Брандмауер Windows закриває порт {0} - пристрої в цій мережі не підключаться напряму; пристрої облікового запису підключаються через сервер обміну.",
            "Die Windows-Firewall blockiert Port {0} - Geräte in diesem Netzwerk können sich nicht direkt verbinden; Geräte Ihres Kontos verbinden sich über den Austauschserver.",
            "Windows Firewall blocca la porta {0}: i dispositivi in questa rete non possono collegarsi direttamente; i dispositivi dell'account si collegano tramite il server di scambio.",
            "El Firewall de Windows bloquea el puerto {0}: los dispositivos de esta red no se conectarán directamente; los dispositivos de la cuenta se conectan mediante el servidor de intercambio.",
            "Le pare-feu Windows bloque le port {0} - les appareils de ce réseau ne peuvent pas se connecter directement ; les appareils du compte se connectent via le serveur d'échange.",
            "O Firewall do Windows bloqueia a porta {0} - os dispositivos nesta rede não se conectarão diretamente; os dispositivos da conta se conectam pelo servidor de troca.",
            "جدار حماية Windows يحظر المنفذ {0} - لن تتصل الأجهزة في هذه الشبكة مباشرة؛ أجهزة الحساب تتصل عبر خادم التبادل.",
            "Windows फ़ायरवॉल पोर्ट {0} को रोक रहा है - इस नेटवर्क के डिवाइस सीधे कनेक्ट नहीं हो पाएँगे; खाते के डिवाइस एक्सचेंज सर्वर से जुड़ते हैं।",
            "Windows ফায়ারওয়াল পোর্ট {0} আটকে রেখেছে - এই নেটওয়ার্কের ডিভাইসগুলি সরাসরি সংযুক্ত হতে পারবে না; অ্যাকাউন্টের ডিভাইসগুলি এক্সচেঞ্জ সার্ভারের মাধ্যমে সংযুক্ত হয়।",
            "Windows فائر وال پورٹ {0} کو روک رہا ہے - اس نیٹ ورک کے آلات براہِ راست منسلک نہیں ہو سکیں گے؛ اکاؤنٹ کے آلات ایکسچینج سرور کے ذریعے منسلک ہوتے ہیں۔",
            "Windows 防火墙阻止了端口 {0} - 此网络中的设备无法直接连接；账户中的设备仍可通过交换服务器连接。")
        Add("Проверить брандмауэр Windows не удалось - проверьте подключение с телефона.",
            "Windows Firewall could not be checked - test the connection from the phone.",
            "Перевірити брандмауер Windows не вдалося - перевірте підключення з телефону.",
            "Die Windows-Firewall konnte nicht geprüft werden - testen Sie die Verbindung vom Telefon aus.",
            "Non è stato possibile verificare Windows Firewall: prova la connessione dal telefono.",
            "No se pudo comprobar el Firewall de Windows: pruebe la conexión desde el teléfono.",
            "Impossible de vérifier le pare-feu Windows - testez la connexion depuis le téléphone.",
            "Não foi possível verificar o Firewall do Windows - teste a conexão pelo celular.",
            "تعذّر التحقق من جدار حماية Windows - اختبر الاتصال من الهاتف.",
            "Windows फ़ायरवॉल की जाँच नहीं हो सकी - फ़ोन से कनेक्शन जाँचें।",
            "Windows ফায়ারওয়াল যাচাই করা যায়নি - ফোন থেকে সংযোগ পরীক্ষা করুন।",
            "Windows فائر وال کی جانچ نہیں ہو سکی - فون سے کنکشن جانچیں۔",
            "无法检查 Windows 防火墙 - 请用手机测试连接。")
        Add("не проверялось", "not checked", "не перевірялося", "nicht geprüft", "non verificato", "sin comprobar",
            "non vérifié", "não verificado", "لم يتم التحقق", "जाँचा नहीं गया", "যাচাই করা হয়নি", "جانچ نہیں ہوئی", "未检查")
        Add("ещё не проверялось", "not checked yet", "ще не перевірялося", "noch nicht geprüft", "non ancora verificato",
            "aún sin comprobar", "pas encore vérifié", "ainda não verificado", "لم يتم التحقق بعد", "अभी तक जाँचा नहीं गया",
            "এখনও যাচাই করা হয়নি", "ابھی تک جانچ نہیں ہوئی", "尚未检查")
        Add("{0}, {1:t}", "{0}, {1:t}", "{0}, {1:t}", "{0}, {1:t}", "{0}, {1:t}", "{0}, {1:t}", "{0}, {1:t}", "{0}, {1:t}",
            "{0}، {1:t}", "{0}, {1:t}", "{0}, {1:t}", "{0}، {1:t}", "{0}，{1:t}")

        ' Part 11-F1: the sentences of the old window re-worded for the page, which has other controls (structure 7.4; the
        ' old keys stay for the old window).
        Add("Дальше: нажмите «Открыть порт..» в строке «Брандмауэр Windows» ниже - программа откроет порт в брандмауэре Windows (Windows попросит подтверждения).",
            "Next: press 'Open the port..' in the 'Windows Firewall' row below - the program opens the port in Windows Firewall (Windows asks for confirmation).",
            "Далі: натисніть «Відкрити порт..» у рядку «Брандмауер Windows» нижче - програма відкриє порт у брандмауері Windows (Windows попросить підтвердження).",
            "Weiter: unten in der Zeile «Windows-Firewall» auf «Port öffnen..» klicken - das Programm öffnet den Port in der Windows-Firewall (Windows fragt nach einer Bestätigung).",
            "Avanti: premi «Apri la porta..» nella riga «Windows Firewall» qui sotto: il programma apre la porta in Windows Firewall (Windows chiederà una conferma).",
            "Siguiente: pulse «Abrir el puerto..» en la fila «Firewall de Windows» de abajo; el programa abrirá el puerto en el Firewall de Windows (Windows pedirá confirmación).",
            "Ensuite : cliquez sur « Ouvrir le port.. » à la ligne « Pare-feu Windows » ci-dessous - le programme ouvre le port dans le pare-feu Windows (Windows demande une confirmation).",
            "Próximo passo: clique em «Abrir a porta..» na linha «Firewall do Windows» abaixo - o programa abre a porta no Firewall do Windows (o Windows pedirá confirmação).",
            "التالي: اضغط «فتح المنفذ..» في صف «جدار حماية Windows» بالأسفل - سيفتح البرنامج المنفذ في جدار حماية Windows (سيطلب Windows التأكيد).",
            "आगे: नीचे «Windows फ़ायरवॉल» पंक्ति में «पोर्ट खोलें..» दबाएँ - प्रोग्राम Windows फ़ायरवॉल में पोर्ट खोलेगा (Windows पुष्टि माँगेगा)।",
            "এরপর: নিচের «Windows ফায়ারওয়াল» সারিতে «পোর্ট খুলুন..» চাপুন - প্রোগ্রামটি Windows ফায়ারওয়ালে পোর্ট খুলবে (Windows নিশ্চিতকরণ চাইবে)।",
            "اگلا: نیچے «Windows فائر وال» قطار میں «پورٹ کھولیں..» دبائیں - پروگرام Windows فائر وال میں پورٹ کھول دے گا (Windows تصدیق مانگے گا)۔",
            "下一步：在下方「Windows 防火墙」一行点击「打开端口..」，程序将在 Windows 防火墙中打开该端口（Windows 会要求确认）。")
        Add("Дальше: создайте код подключения на странице «Подключение телефона» - телефон прочитает его и дома, и в дороге.",
            "Next: create a connection code on the 'Phone connection' page - the phone can use it at home and away.",
            "Далі: створіть код підключення на сторінці «Підключення телефону» - телефон прочитає його і вдома, і в дорозі.",
            "Weiter: Erstellen Sie auf der Seite «Telefonverbindung» einen Verbindungscode - das Telefon kann ihn zu Hause und unterwegs nutzen.",
            "Avanti: crea un codice di connessione nella pagina «Connessione del telefono»: il telefono lo usa a casa e fuori casa.",
            "Siguiente: cree un código de conexión en la página «Conexión del teléfono»; el teléfono puede usarlo en casa y fuera.",
            "Ensuite : créez un code de connexion à la page « Connexion du téléphone » - le téléphone peut l'utiliser à la maison comme à l'extérieur.",
            "Próximo passo: crie um código de conexão na página «Conexão do telefone» - o celular o usa em casa e fora.",
            "التالي: أنشئ رمز اتصال في صفحة «اتصال الهاتف» - يستطيع الهاتف استخدامه في المنزل وخارجه.",
            "आगे: «फ़ोन कनेक्शन» पृष्ठ पर कनेक्शन कोड बनाएँ - फ़ोन उसे घर पर और बाहर दोनों जगह उपयोग कर सकता है।",
            "এরপর: «ফোন সংযোগ» পৃষ্ঠায় একটি সংযোগ কোড তৈরি করুন - ফোন সেটি বাড়িতে ও বাইরে দুই জায়গাতেই ব্যবহার করতে পারবে।",
            "اگلا: «فون کنکشن» صفحے پر کنکشن کوڈ بنائیں - فون اسے گھر پر اور باہر دونوں جگہ استعمال کر سکتا ہے۔",
            "下一步：在「手机连接」页面生成连接码，手机在家中和外出时都能使用。")
        Add("Дальше: создайте код для домашней сети на странице «Подключение телефона». Настройка роутера здесь не поможет.",
            "Next: create a code for your home network on the 'Phone connection' page. Configuring the router will not help here.",
            "Далі: створіть код для домашньої мережі на сторінці «Підключення телефону». Налаштування роутера тут не допоможе.",
            "Weiter: Erstellen Sie auf der Seite «Telefonverbindung» einen Code für Ihr Heimnetz. Eine Router-Einrichtung hilft hier nicht.",
            "Avanti: crea un codice per la rete di casa nella pagina «Connessione del telefono». Configurare il router qui non serve.",
            "Siguiente: cree un código para su red doméstica en la página «Conexión del teléfono». Configurar el router no ayudará aquí.",
            "Ensuite : créez un code pour votre réseau domestique à la page « Connexion du téléphone ». Configurer le routeur n'y changera rien.",
            "Próximo passo: crie um código para a sua rede doméstica na página «Conexão do telefone». Configurar o roteador não ajuda aqui.",
            "التالي: أنشئ رمزًا لشبكتك المنزلية في صفحة «اتصال الهاتف». لن يفيد ضبط الموجّه هنا.",
            "आगे: «फ़ोन कनेक्शन» पृष्ठ पर घर के नेटवर्क के लिए कोड बनाएँ। राउटर सेट करने से यहाँ मदद नहीं मिलेगी।",
            "এরপর: «ফোন সংযোগ» পৃষ্ঠায় বাড়ির নেটওয়ার্কের জন্য একটি কোড তৈরি করুন। এখানে রাউটার কনফিগার করে লাভ হবে না।",
            "اگلا: «فون کنکشن» صفحے پر گھریلو نیٹ ورک کے لیے کوڈ بنائیں۔ یہاں روٹر سیٹ کرنے سے فائدہ نہیں ہوگا۔",
            "下一步：在「手机连接」页面生成用于家庭网络的连接码。此处配置路由器没有作用。")
        Add("Дальше - на выбор. Только дома: создайте код на странице «Подключение телефона» и покажите QR-код телефону. Из любой сети: нажмите «Проверить доступ снаружи» или проверьте с телефона по мобильной сети.",
            "Next, your choice. Home only: create a code on the 'Phone connection' page and show the QR code to the phone. From any network: press 'Test access from outside', or check from the phone on mobile data.",
            "Далі - на вибір. Лише вдома: створіть код на сторінці «Підключення телефону» й покажіть QR-код телефону. З будь-якої мережі: натисніть «Перевірити доступ ззовні» або перевірте з телефона через мобільну мережу.",
            "Weiter - Ihre Wahl. Nur zu Hause: auf der Seite «Telefonverbindung» einen Code erstellen und den QR-Code dem Telefon zeigen. Aus jedem Netz: auf «Zugriff von außen testen» klicken oder vom Telefon über Mobilfunk prüfen.",
            "Poi, a scelta. Solo a casa: crea un codice nella pagina «Connessione del telefono» e mostra il codice QR al telefono. Da qualsiasi rete: premi «Verifica l'accesso dall'esterno», oppure verifica dal telefono in rete mobile.",
            "Ahora, a su elección. Solo en casa: cree un código en la página «Conexión del teléfono» y muestre el código QR al teléfono. Desde cualquier red: pulse «Comprobar el acceso desde fuera» o compruébelo desde el teléfono con datos móviles.",
            "Ensuite, au choix. À la maison seulement : créez un code à la page « Connexion du téléphone » et montrez le code QR au téléphone. Depuis n'importe quel réseau : cliquez sur « Tester l'accès de l'extérieur », ou vérifiez depuis le téléphone en données mobiles.",
            "A seguir, você escolhe. Só em casa: crie um código na página «Conexão do telefone» e mostre o código QR ao celular. A partir de qualquer rede: clique em «Testar o acesso de fora» ou confirme no celular com dados móveis.",
            "التالي، والخيار لك. في المنزل فقط: أنشئ رمزًا في صفحة «اتصال الهاتف» وأظهر رمز QR للهاتف. من أي شبكة: اضغط «اختبار الوصول من الخارج» أو تحقّق من الهاتف عبر بيانات الجوال.",
            "आगे, आपकी पसंद। केवल घर पर: «फ़ोन कनेक्शन» पृष्ठ पर कोड बनाएँ और QR कोड फ़ोन को दिखाएँ। किसी भी नेटवर्क से: «बाहर से पहुँच जाँचें» दबाएँ, या मोबाइल डेटा पर फ़ोन से जाँचें।",
            "এরপর, আপনার পছন্দ। শুধু বাড়িতে: «ফোন সংযোগ» পৃষ্ঠায় একটি কোড তৈরি করুন এবং QR কোডটি ফোনকে দেখান। যেকোনো নেটওয়ার্ক থেকে: «বাইরে থেকে অ্যাক্সেস পরীক্ষা করুন» চাপুন, বা মোবাইল ডেটায় ফোন থেকে যাচাই করুন।",
            "اگلا، آپ کی مرضی۔ صرف گھر پر: «فون کنکشن» صفحے پر کوڈ بنائیں اور QR کوڈ فون کو دکھائیں۔ کسی بھی نیٹ ورک سے: «باہر سے رسائی جانچیں» دبائیں، یا موبائل ڈیٹا پر فون سے جانچیں۔",
            "下一步，任您选择。仅在家中使用：在「手机连接」页面生成连接码，把二维码给手机扫描。从任意网络使用：点击「从外部检查访问」，或用手机通过移动数据验证。")
        Add("Дальше - на выбор. Только дома: создайте код на странице «Подключение телефона» и покажите QR-код телефону, больше ничего не нужно. Из любой сети: следующий шаг - настроить роутер (группа «Настройка роутера» ниже).",
            "Next, your choice. Home only: create a code on the 'Phone connection' page and show the QR code to the phone - nothing else is needed. From any network: the next step is to set up the router (the 'Router setup' group below).",
            "Далі - на вибір. Лише вдома: створіть код на сторінці «Підключення телефону» й покажіть QR-код телефону, більше нічого не потрібно. З будь-якої мережі: наступний крок - налаштувати роутер (група «Налаштування роутера» нижче).",
            "Weiter - Ihre Wahl. Nur zu Hause: auf der Seite «Telefonverbindung» einen Code erstellen und den QR-Code dem Telefon zeigen, mehr ist nicht nötig. Aus jedem Netz: der nächste Schritt ist die Router-Einrichtung (Gruppe «Router einrichten» unten).",
            "Poi, a scelta. Solo a casa: crea un codice nella pagina «Connessione del telefono» e mostra il codice QR al telefono, non serve altro. Da qualsiasi rete: il passo successivo è configurare il router (gruppo «Configurazione del router» qui sotto).",
            "Ahora, a su elección. Solo en casa: cree un código en la página «Conexión del teléfono» y muestre el código QR al teléfono; no hace falta nada más. Desde cualquier red: el siguiente paso es configurar el router (grupo «Configuración del router» más abajo).",
            "Ensuite, au choix. À la maison seulement : créez un code à la page « Connexion du téléphone » et montrez le code QR au téléphone, rien d'autre n'est nécessaire. Depuis n'importe quel réseau : l'étape suivante est la configuration du routeur (groupe « Configuration du routeur » ci-dessous).",
            "A seguir, você escolhe. Só em casa: crie um código na página «Conexão do telefone» e mostre o código QR ao celular - nada mais é preciso. A partir de qualquer rede: o próximo passo é configurar o roteador (grupo «Configuração do roteador» abaixo).",
            "التالي، والخيار لك. في المنزل فقط: أنشئ رمزًا في صفحة «اتصال الهاتف» وأظهر رمز QR للهاتف، ولا يلزم شيء آخر. من أي شبكة: الخطوة التالية هي ضبط الموجّه (مجموعة «إعداد الموجّه» بالأسفل).",
            "आगे, आपकी पसंद। केवल घर पर: «फ़ोन कनेक्शन» पृष्ठ पर कोड बनाएँ और QR कोड फ़ोन को दिखाएँ - और कुछ नहीं चाहिए। किसी भी नेटवर्क से: अगला कदम है राउटर सेट करना (नीचे «राउटर सेटअप» समूह)।",
            "এরপর, আপনার পছন্দ। শুধু বাড়িতে: «ফোন সংযোগ» পৃষ্ঠায় একটি কোড তৈরি করুন এবং QR কোডটি ফোনকে দেখান - আর কিছুই লাগবে না। যেকোনো নেটওয়ার্ক থেকে: পরের ধাপ হলো রাউটার সেট করা (নিচের «রাউটার সেটআপ» গ্রুপ)।",
            "اگلا، آپ کی مرضی۔ صرف گھر پر: «فون کنکشن» صفحے پر کوڈ بنائیں اور QR کوڈ فون کو دکھائیں - اور کچھ درکار نہیں۔ کسی بھی نیٹ ورک سے: اگلا قدم روٹر سیٹ کرنا ہے (نیچے «روٹر کی ترتیب» گروپ)۔",
            "下一步，任您选择。仅在家中使用：在「手机连接」页面生成连接码，把二维码给手机扫描，无需其他设置。从任意网络使用：下一步是配置路由器（下方「路由器设置」分组）。")
        Add("Проверка идёт с этого же ПК, поэтому она не окончательная: многие роутеры не пускают запрос на свой внешний адрес изнутри домашней сети. Надёжный способ - открыть QR-код на телефоне, выключив на нём Wi-Fi и оставив мобильный интернет. Если и так подключиться не удаётся, настройте проброс порта - группа «Настройка роутера» ниже.",
            "The test runs from this same PC, so it is not conclusive: many routers refuse a request to their own external address from inside the home network. The reliable way is to open the QR code on the phone with its Wi-Fi off and mobile data on. If it still cannot connect, set up port forwarding - the 'Router setup' group below.",
            "Перевірка йде з цього ж ПК, тому вона не остаточна: багато роутерів не пускають запит на свою зовнішню адресу зсередини домашньої мережі. Надійний спосіб - відкрити QR-код на телефоні, вимкнувши на ньому Wi-Fi і залишивши мобільний інтернет. Якщо й так підключитися не вдається, налаштуйте проброс порту - група «Налаштування роутера» нижче.",
            "Der Test läuft von diesem PC aus und ist deshalb nicht endgültig: Viele Router lassen eine Anfrage an ihre eigene externe Adresse aus dem Heimnetz heraus nicht zu. Zuverlässig ist es, den QR-Code auf dem Telefon zu öffnen - dort WLAN aus, mobile Daten an. Klappt es auch dann nicht, richten Sie die Portweiterleitung ein - Gruppe «Router einrichten» unten.",
            "La verifica parte da questo stesso PC, quindi non è definitiva: molti router rifiutano dall'interno della rete di casa una richiesta al proprio indirizzo esterno. Il modo affidabile è aprire il codice QR sul telefono con il Wi-Fi spento e la rete mobile attiva. Se anche così non si collega, configura l'inoltro della porta - gruppo «Configurazione del router» qui sotto.",
            "La comprobación se hace desde este mismo PC, por lo que no es concluyente: muchos routers rechazan desde la red doméstica una petición a su propia dirección externa. Lo fiable es abrir el código QR en el teléfono con el Wi-Fi apagado y los datos móviles activos. Si aun así no conecta, configure la redirección de puerto - grupo «Configuración del router» más abajo.",
            "Le test part de ce même PC, il n'est donc pas concluant : beaucoup de routeurs refusent, depuis le réseau domestique, une requête vers leur propre adresse externe. La méthode fiable est d'ouvrir le code QR sur le téléphone, Wi-Fi coupé et données mobiles activées. Si la connexion échoue encore, configurez la redirection de port - groupe « Configuration du routeur » ci-dessous.",
            "O teste parte deste mesmo PC, por isso não é conclusivo: muitos roteadores recusam, a partir da rede doméstica, uma solicitação ao seu próprio endereço externo. A forma confiável é abrir o código QR no celular com o Wi-Fi desligado e os dados móveis ligados. Se mesmo assim não conectar, configure o encaminhamento de porta - grupo «Configuração do roteador» abaixo.",
            "يجري الاختبار من هذا الحاسوب نفسه، لذا فهو غير حاسم: كثير من الموجّهات ترفض من داخل الشبكة المنزلية أي طلب إلى عنوانها الخارجي. الطريقة الموثوقة هي فتح رمز QR على الهاتف مع إيقاف Wi-Fi وتشغيل بيانات الجوال. وإذا لم يتصل حتى حينها، فاضبط إعادة توجيه المنفذ - مجموعة «إعداد الموجّه» بالأسفل.",
            "जाँच इसी पीसी से चलती है, इसलिए यह अंतिम नहीं है: कई राउटर घरेलू नेटवर्क के भीतर से अपने ही बाहरी पते पर आया अनुरोध नहीं मानते। भरोसेमंद तरीका यह है कि फ़ोन पर Wi-Fi बंद करके और मोबाइल डेटा चालू रखकर QR कोड खोलें। तब भी न जुड़े, तो पोर्ट फ़ॉरवर्डिंग सेट करें - नीचे «राउटर सेटअप» समूह।",
            "পরীক্ষাটি এই পিসি থেকেই চলে, তাই এটি চূড়ান্ত নয়: অনেক রাউটার বাড়ির নেটওয়ার্কের ভেতর থেকে নিজের বাহ্যিক ঠিকানায় আসা অনুরোধ গ্রহণ করে না। নির্ভরযোগ্য উপায় হলো ফোনের Wi-Fi বন্ধ রেখে ও মোবাইল ডেটা চালু রেখে QR কোডটি খোলা। তাতেও সংযোগ না হলে পোর্ট ফরওয়ার্ডিং সেট করুন - নিচের «রাউটার সেটআপ» গ্রুপ।",
            "جانچ اسی پی سی سے چلتی ہے، اس لیے یہ حتمی نہیں: بہت سے روٹر گھریلو نیٹ ورک کے اندر سے اپنے ہی بیرونی پتے پر آنے والی درخواست قبول نہیں کرتے۔ قابلِ اعتماد طریقہ یہ ہے کہ فون پر Wi-Fi بند اور موبائل ڈیٹا آن کر کے QR کوڈ کھولیں۔ اگر پھر بھی رابطہ نہ ہو تو پورٹ فارورڈنگ ترتیب دیں - نیچے «روٹر کی ترتیب» گروپ۔",
            "该测试从本机发起，因此结论并不确定：许多路由器不允许家庭网络内部访问其自身的外部地址。可靠的做法是在手机上关闭 Wi-Fi、开启移动数据后再打开二维码。若仍无法连接，请设置端口转发 - 下方「路由器设置」分组。")
        Add("Внешний адрес уже добавлен в QR-код и файл .fmscfg. Чтобы он заработал, пробросьте порт на роутере:" & vbCrLf &
            "1. Откройте роутер: {0} (кнопка «Открыть настройки роутера»)." & vbCrLf &
            "2. Войдите (логин и пароль обычно на наклейке снизу роутера)." & vbCrLf &
            "3. Найдите раздел «Проброс портов» (Port Forwarding / Virtual Server)." & vbCrLf &
            "4. Добавьте правило: внешний порт {1} -> {2}:{3}, протокол TCP." & vbCrLf &
            "5. Сохраните правило - и заново отсканируйте QR-код (или сохраните .fmscfg) на телефоне.",
            "The external address is already in the QR code and .fmscfg file. To make it work, forward the port on your router:" & vbCrLf &
            "1. Open the router: {0} (the ""Open router settings"" button)." & vbCrLf &
            "2. Sign in (login and password are usually on a sticker under the router)." & vbCrLf &
            "3. Find the ""Port Forwarding"" section (Virtual Server / NAT)." & vbCrLf &
            "4. Add a rule: external port {1} -> {2}:{3}, protocol TCP." & vbCrLf &
            "5. Save the rule - then rescan the QR code (or save the .fmscfg) on the phone.",
            "Зовнішню адресу вже додано до QR-коду й файлу .fmscfg. Щоб вона запрацювала, пробросьте порт на роутері:" & vbCrLf &
            "1. Відкрийте роутер: {0} (кнопка «Відкрити налаштування роутера»)." & vbCrLf &
            "2. Увійдіть (логін і пароль зазвичай на наклейці знизу роутера)." & vbCrLf &
            "3. Знайдіть розділ «Проброс портів» (Port Forwarding / Virtual Server)." & vbCrLf &
            "4. Додайте правило: зовнішній порт {1} -> {2}:{3}, протокол TCP." & vbCrLf &
            "5. Збережіть правило - і знову відскануйте QR-код (або збережіть .fmscfg) на телефоні.",
            "Die externe Adresse steht bereits im QR-Code und in der .fmscfg-Datei. Damit sie funktioniert, leiten Sie den Port im Router weiter:" & vbCrLf &
            "1. Router öffnen: {0} (Schaltfläche «Router-Einstellungen öffnen»)." & vbCrLf &
            "2. Anmelden (Benutzername und Kennwort stehen meist auf einem Aufkleber an der Router-Unterseite)." & vbCrLf &
            "3. Den Bereich «Portweiterleitung» (Port Forwarding / Virtual Server) suchen." & vbCrLf &
            "4. Regel hinzufügen: externer Port {1} -> {2}:{3}, Protokoll TCP." & vbCrLf &
            "5. Regel speichern - und den QR-Code am Telefon erneut scannen (oder .fmscfg neu speichern).",
            "L'indirizzo esterno è già nel codice QR e nel file .fmscfg. Perché funzioni, inoltra la porta sul router:" & vbCrLf &
            "1. Apri il router: {0} (pulsante «Apri le impostazioni del router»)." & vbCrLf &
            "2. Accedi (nome utente e password di solito sono sull'etichetta sotto il router)." & vbCrLf &
            "3. Cerca la sezione «Port Forwarding» (Virtual Server / NAT)." & vbCrLf &
            "4. Aggiungi una regola: porta esterna {1} -> {2}:{3}, protocollo TCP." & vbCrLf &
            "5. Salva la regola, poi riscansiona il codice QR (o risalva il .fmscfg) sul telefono.",
            "La dirección externa ya está en el código QR y en el archivo .fmscfg. Para que funcione, redirige el puerto en el router:" & vbCrLf &
            "1. Abre el router: {0} (botón «Abrir la configuración del router»)." & vbCrLf &
            "2. Inicia sesión (el usuario y la contraseña suelen estar en una pegatina bajo el router)." & vbCrLf &
            "3. Busca la sección «Redirección de puertos» (Port Forwarding / Virtual Server)." & vbCrLf &
            "4. Añade una regla: puerto externo {1} -> {2}:{3}, protocolo TCP." & vbCrLf &
            "5. Guarda la regla y vuelve a escanear el código QR (o guarda el .fmscfg) en el teléfono.",
            "L'adresse externe est déjà dans le code QR et le fichier .fmscfg. Pour qu'elle fonctionne, redirigez le port sur votre routeur :" & vbCrLf &
            "1. Ouvrez le routeur : {0} (bouton « Ouvrir les réglages du routeur »)." & vbCrLf &
            "2. Connectez-vous (identifiant et mot de passe sont souvent sur une étiquette sous le routeur)." & vbCrLf &
            "3. Trouvez la section « Redirection de ports » (Port Forwarding / Virtual Server)." & vbCrLf &
            "4. Ajoutez une règle : port externe {1} -> {2}:{3}, protocole TCP." & vbCrLf &
            "5. Enregistrez la règle, puis rescannez le code QR (ou réenregistrez le .fmscfg) sur le téléphone.",
            "O endereço externo já está no código QR e no arquivo .fmscfg. Para funcionar, encaminhe a porta no roteador:" & vbCrLf &
            "1. Abra o roteador: {0} (botão «Abrir as configurações do roteador»)." & vbCrLf &
            "2. Faça login (usuário e senha geralmente estão em uma etiqueta embaixo do roteador)." & vbCrLf &
            "3. Procure a seção «Encaminhamento de portas» (Port Forwarding / Virtual Server)." & vbCrLf &
            "4. Adicione uma regra: porta externa {1} -> {2}:{3}, protocolo TCP." & vbCrLf &
            "5. Salve a regra e escaneie o código QR de novo (ou salve o .fmscfg) no celular.",
            "العنوان الخارجي موجود بالفعل في رمز QR وملف " & ChrW(&H200E) & ".fmscfg" & ChrW(&H200E) & ". ولكي يعمل، أعد توجيه المنفذ في الموجّه:" & vbCrLf &
            "1. افتح الموجّه: {0} (زر «فتح إعدادات الموجّه»)." & vbCrLf &
            "2. سجّل الدخول (اسم المستخدم وكلمة المرور عادةً على ملصق أسفل الموجّه)." & vbCrLf &
            "3. ابحث عن قسم «إعادة توجيه المنافذ» (Port Forwarding / Virtual Server)." & vbCrLf &
            "4. أضف قاعدة: المنفذ الخارجي {1} -> {2}:{3}، البروتوكول TCP." & vbCrLf &
            "5. احفظ القاعدة، ثم أعد مسح رمز QR (أو احفظ " & ChrW(&H200E) & ".fmscfg" & ChrW(&H200E) & ") على الهاتف.",
            "बाहरी पता पहले से ही QR कोड और .fmscfg फ़ाइल में है। इसे काम करने के लिए राउटर पर पोर्ट फ़ॉरवर्ड करें:" & vbCrLf &
            "1. राउटर खोलें: {0} («राउटर की सेटिंग खोलें» बटन)।" & vbCrLf &
            "2. साइन इन करें (उपयोगकर्ता नाम और पासवर्ड आमतौर पर राउटर के नीचे स्टिकर पर होते हैं)।" & vbCrLf &
            "3. «पोर्ट फ़ॉरवर्डिंग» अनुभाग खोजें (Port Forwarding / Virtual Server)।" & vbCrLf &
            "4. नियम जोड़ें: बाहरी पोर्ट {1} -> {2}:{3}, प्रोटोकॉल TCP।" & vbCrLf &
            "5. नियम सहेजें - फिर फ़ोन पर QR कोड दोबारा स्कैन करें (या .fmscfg फिर से सहेजें)।",
            "বাহ্যিক ঠিকানাটি ইতিমধ্যেই QR কোড ও .fmscfg ফাইলে আছে। এটি কাজ করাতে রাউটারে পোর্ট ফরওয়ার্ড করুন:" & vbCrLf &
            "1. রাউটার খুলুন: {0} («রাউটারের সেটিংস খুলুন» বোতাম)।" & vbCrLf &
            "2. সাইন ইন করুন (ব্যবহারকারীর নাম ও পাসওয়ার্ড সাধারণত রাউটারের নিচের স্টিকারে থাকে)।" & vbCrLf &
            "3. «পোর্ট ফরওয়ার্ডিং» বিভাগ খুঁজুন (Port Forwarding / Virtual Server)।" & vbCrLf &
            "4. একটি নিয়ম যোগ করুন: বাহ্যিক পোর্ট {1} -> {2}:{3}, প্রোটোকল TCP।" & vbCrLf &
            "5. নিয়মটি সংরক্ষণ করুন - তারপর ফোনে QR কোড আবার স্ক্যান করুন (বা .fmscfg আবার সংরক্ষণ করুন)।",
            "بیرونی پتہ پہلے ہی QR کوڈ اور " & ChrW(&H200E) & ".fmscfg" & ChrW(&H200E) & " فائل میں موجود ہے۔ اسے کام کرنے کے لیے روٹر پر پورٹ فارورڈ کریں:" & vbCrLf &
            "1. روٹر کھولیں: {0} («روٹر کی ترتیبات کھولیں» بٹن)۔" & vbCrLf &
            "2. سائن اِن کریں (صارف نام اور پاس ورڈ عام طور پر روٹر کے نیچے اسٹیکر پر ہوتے ہیں)۔" & vbCrLf &
            "3. «پورٹ فارورڈنگ» سیکشن تلاش کریں (Port Forwarding / Virtual Server)۔" & vbCrLf &
            "4. ایک قاعدہ شامل کریں: بیرونی پورٹ {1} -> {2}:{3}، پروٹوکول TCP۔" & vbCrLf &
            "5. قاعدہ محفوظ کریں - پھر فون پر QR کوڈ دوبارہ اسکین کریں (یا " & ChrW(&H200E) & ".fmscfg" & ChrW(&H200E) & " دوبارہ محفوظ کریں)۔",
            "外部地址已包含在二维码和 .fmscfg 文件中。要使其生效，请在路由器上转发端口：" & vbCrLf &
            "1. 打开路由器：{0}（「打开路由器设置」按钮）。" & vbCrLf &
            "2. 登录（用户名和密码通常在路由器底部的标签上）。" & vbCrLf &
            "3. 找到「端口转发」板块（Port Forwarding / Virtual Server）。" & vbCrLf &
            "4. 添加规则：外部端口 {1} -> {2}:{3}，协议 TCP。" & vbCrLf &
            "5. 保存规则 - 然后在手机上重新扫描二维码（或重新保存 .fmscfg）。")
        ' Part 11-G1: the words of the disks page - the head row, the autostart sentences of the details pane and
        ' the line handed to the overview page (DiskText). The counts follow a colon or stand alone, so no plural form.
        Add("Дисков в раздаче пока нет.", "No disks are shared yet.", "Дисків у роздачі поки немає.", "Noch keine Datenträger freigegeben.", "Non ci sono ancora dischi condivisi.", "Todavía no hay discos compartidos.", "Aucun disque n'est encore partagé.", "Ainda não há discos compartilhados.", "لا توجد أقراص مشاركة بعد.", "अभी कोई डिस्क साझा नहीं है।", "এখনও কোনো ডিস্ক শেয়ার করা হয়নি।", "ابھی کوئی ڈسک شیئر نہیں کی گئی۔", "尚无共享的磁盘。")
        Add("Дисков в раздаче: {0}, открытых нет.", "Shared disks: {0}, none open.", "Дисків у роздачі: {0}, відкритих немає.", "Freigegebene Datenträger: {0}, keiner geöffnet.", "Dischi condivisi: {0}, nessuno aperto.", "Discos compartidos: {0}, ninguno abierto.", "Disques partagés : {0}, aucun ouvert.", "Discos compartilhados: {0}, nenhum aberto.", "الأقراص المشاركة: {0}، ولا يوجد قرص مفتوح.", "साझा डिस्क: {0}, कोई खुली नहीं।", "শেয়ার করা ডিস্ক: {0}, কোনোটি খোলা নেই।", "شیئر کی گئی ڈسکیں: {0}، کوئی کھلی نہیں۔", "共享的磁盘：{0}，均未打开。")
        Add("Дисков в раздаче: {0}, открыто: {1}.", "Shared disks: {0}, open: {1}.", "Дисків у роздачі: {0}, відкрито: {1}.", "Freigegebene Datenträger: {0}, geöffnet: {1}.", "Dischi condivisi: {0}, aperti: {1}.", "Discos compartidos: {0}, abiertos: {1}.", "Disques partagés : {0}, ouverts : {1}.", "Discos compartilhados: {0}, abertos: {1}.", "الأقراص المشاركة: {0}، المفتوحة: {1}.", "साझा डिस्क: {0}, खुली: {1}।", "শেয়ার করা ডিস্ক: {0}, খোলা: {1}।", "شیئر کی گئی ڈسکیں: {0}، کھلی: {1}۔", "共享的磁盘：{0}，已打开：{1}。")
        Add("Не поддерживается этой версией сервера", "Not supported by this server version", "Не підтримується цією версією сервера", "Von dieser Serverversion nicht unterstützt", "Non supportato da questa versione del server", "No es compatible con esta versión del servidor", "Non pris en charge par cette version du serveur", "Sem suporte nesta versão do servidor", "غير مدعوم في إصدار الخادم هذا", "सर्वर का यह संस्करण इसका समर्थन नहीं करता", "সার্ভারের এই সংস্করণে সমর্থিত নয়", "سرور کا یہ ورژن اس کی سہولت نہیں دیتا", "此服务器版本不支持")
        Add("Да - диск открывается вместе с сервером", "Yes - the disk opens together with the server", "Так - диск відкривається разом із сервером", "Ja - der Datenträger wird zusammen mit dem Server geöffnet", "Sì - il disco si apre insieme al server", "Sí - el disco se abre junto con el servidor", "Oui - le disque s'ouvre avec le serveur", "Sim - o disco é aberto junto com o servidor", "نعم - يُفتح القرص مع الخادم", "हाँ - डिस्क सर्वर के साथ खुलती है", "হ্যাঁ - সার্ভারের সাথে ডিস্ক খোলে", "ہاں - ڈسک سرور کے ساتھ کھلتی ہے", "是 - 磁盘随服务器一起打开")
        Add("Диски FileDO: {0} в раздаче, открыто {1}", "FileDO disks: {0} shared, {1} open", "Диски FileDO: {0} у роздачі, відкрито {1}", "FileDO-Datenträger: {0} freigegeben, {1} geöffnet", "Dischi FileDO: {0} condivisi, aperti {1}", "Discos FileDO: {0} compartidos, abiertos {1}", "Disques FileDO : {0} partagés, ouverts {1}", "Discos FileDO: {0} compartilhados, abertos {1}", "أقراص FileDO: المشاركة {0}، المفتوحة {1}", "FileDO डिस्क: साझा {0}, खुली {1}", "FileDO ডিস্ক: শেয়ার করা {0}, খোলা {1}", "FileDO ڈسکیں: شیئر کی گئی {0}، کھلی {1}", "FileDO 磁盘：共享 {0}，已打开 {1}")

        ' ---- 11-D3: folder proposal dialog ----
        Add("Открыть папку на телефоне?", "Open the folder on the phone?", "Відкрити папку на телефоні?", "Ordner auf dem Telefon öffnen?",
            "Aprire la cartella sul telefono?", "¿Abrir la carpeta en el teléfono?", "Ouvrir le dossier sur le téléphone ?",
            "Abrir a pasta no celular?", "هل تريد فتح المجلد على الهاتف؟", "फ़ोल्डर फ़ोन पर खोलें?",
            "ফোনে ফোল্ডারটি খুলবেন?", "فون پر فولڈر کھولیں؟", "要在手机上打开该文件夹吗？")
        Add("Другая программа просит открыть папку на телефоне:",
            "Another program asks to open a folder on the phone:",
            "Інша програма просить відкрити папку на телефоні:",
            "Ein anderes Programm möchte einen Ordner auf dem Telefon öffnen:",
            "Un altro programma chiede di aprire una cartella sul telefono:",
            "Otro programa pide abrir una carpeta en el teléfono:",
            "Un autre programme demande d'ouvrir un dossier sur le téléphone :",
            "Outro programa pede para abrir uma pasta no celular:",
            "يطلب برنامج آخر فتح مجلد على الهاتف:",
            "एक अन्य प्रोग्राम फ़ोन पर फ़ोल्डर खोलने का अनुरोध कर रहा है:",
            "অন্য একটি প্রোগ্রাম ফোনে একটি ফোল্ডার খোলার অনুরোধ করছে:",
            "ایک دوسرا پروگرام فون پر فولڈر کھولنے کی درخواست کر رہا ہے:",
            "另一个程序请求在手机上打开文件夹：")
        Add("Вы собираетесь открыть эту папку для ваших телефонов:",
            "You are about to open this folder to your phones:",
            "Ви збираєтеся відкрити цю папку для ваших телефонів:",
            "Sie sind dabei, diesen Ordner für Ihre Telefone freizugeben:",
            "Stai per aprire questa cartella ai tuoi telefoni:",
            "Vas a abrir esta carpeta para tus teléfonos:",
            "Vous êtes sur le point d'ouvrir ce dossier pour vos téléphones :",
            "Você está prestes a abrir esta pasta para os seus celulares:",
            "أنت على وشك فتح هذا المجلد لهواتفك:",
            "आप यह फ़ोल्डर अपने फ़ोन के लिए खोलने जा रहे हैं:",
            "আপনি আপনার ফোনের জন্য এই ফোল্ডারটি খুলতে চলেছেন:",
            "آپ یہ فولڈر اپنے فونز کے لیے کھولنے جا رہے ہیں:",
            "你即将向你的手机开放此文件夹：")
        Add("Телефоны с доступом к этому компьютеру смогут просматривать её файлы. Открыть папку?",
            "Phones with access to this computer will be able to view its files. Open the folder?",
            "Телефони з доступом до цього комп'ютера зможуть переглядати її файли. Відкрити папку?",
            "Telefone mit Zugriff auf diesen Computer können ihre Dateien ansehen. Ordner öffnen?",
            "I telefoni con accesso a questo computer potranno vederne i file. Aprire la cartella?",
            "Los teléfonos con acceso a este equipo podrán ver sus archivos. ¿Abrir la carpeta?",
            "Les téléphones ayant accès à cet ordinateur pourront voir ses fichiers. Ouvrir le dossier ?",
            "Os celulares com acesso a este computador poderão ver os arquivos dela. Abrir a pasta?",
            "ستتمكن الهواتف التي لديها وصول إلى هذا الكمبيوتر من عرض ملفاته. هل تريد فتح المجلد؟",
            "इस कंप्यूटर तक पहुँच वाले फ़ोन इसकी फ़ाइलें देख सकेंगे। फ़ोल्डर खोलें?",
            "এই কম্পিউটারে অ্যাক্সেস থাকা ফোনগুলি এর ফাইল দেখতে পারবে। ফোল্ডার খুলবেন?",
            "اس کمپیوٹر تک رسائی رکھنے والے فون اس کی فائلیں دیکھ سکیں گے۔ فولڈر کھولیں؟",
            "可访问此电脑的手机将能查看其中的文件。要打开该文件夹吗？")

        ' ---- 11-E3: page «Подключение телефона» ----
        Add("Подключение телефона", "Phone connection", "Підключення телефону", "Telefonverbindung", "Connessione del telefono",
            "Conexión del teléfono", "Connexion du téléphone", "Conexão do celular", "اتصال الهاتف", "फ़ोन कनेक्शन",
            "ফোন সংযোগ", "فون کنکشن", "连接手机")
        Add("Всё, что нужно телефону, чтобы подключиться: адрес, логин, пароль, код и QR-код. Здесь же принимается код, показанный телефоном.",
            "Everything the phone needs to connect: address, login, password, connection code and QR code. A code shown by the phone is received here too.",
            "Усе, що потрібно телефону для підключення: адреса, логін, пароль, код і QR-код. Тут же приймається код, показаний телефоном.",
            "Alles, was das Telefon zum Verbinden braucht: Adresse, Benutzername, Kennwort, Verbindungscode und QR-Code. Hier wird auch ein vom Telefon gezeigter Code entgegengenommen.",
            "Tutto ciò che serve al telefono per connettersi: indirizzo, nome utente, password, codice e codice QR. Qui si riceve anche il codice mostrato dal telefono.",
            "Todo lo que necesita el teléfono para conectarse: dirección, usuario, contraseña, código y código QR. Aquí también se recibe el código mostrado por el teléfono.",
            "Tout ce dont le téléphone a besoin pour se connecter : adresse, identifiant, mot de passe, code et code QR. Le code affiché par le téléphone est aussi reçu ici.",
            "Tudo de que o celular precisa para se conectar: endereço, login, senha, código e código QR. O código mostrado pelo celular também é recebido aqui.",
            "كل ما يحتاجه الهاتف للاتصال: العنوان، واسم الدخول، وكلمة المرور، ورمز الاتصال ورمز QR. وهنا أيضًا يُستقبل الرمز المعروض على الهاتف.",
            "फ़ोन को जुड़ने के लिए जो कुछ चाहिए: पता, लॉगिन, पासवर्ड, कोड और QR कोड। फ़ोन पर दिखाया गया कोड भी यहीं लिया जाता है।",
            "ফোন সংযোগের জন্য যা দরকার: ঠিকানা, লগইন, পাসওয়ার্ড, কোড ও QR কোড। ফোনে দেখানো কোডও এখানেই নেওয়া হয়।",
            "فون کو جڑنے کے لیے جو کچھ درکار ہے: پتہ، لاگ اِن، پاس ورڈ، کوڈ اور QR کوڈ۔ فون پر دکھایا گیا کوڈ بھی یہیں لیا جاتا ہے۔",
            "手机连接所需的全部信息：地址、登录名、密码、连接码和二维码。这里也可以接收手机显示的连接码。")
        Add("телефон", "phone", "телефон", "Telefon", "telefono", "teléfono", "téléphone", "celular", "هاتف", "फ़ोन", "ফোন", "فون", "手机")
        Add("код", "code", "код", "Code", "codice", "código", "code", "código", "رمز", "कोड", "কোড", "کوڈ", "代码")
        Add("логин", "login", "логін", "Benutzername", "accesso", "usuario", "identifiant", "login", "اسم الدخول", "लॉगिन", "লগইন", "لاگ ان", "登录名")
        Add("адрес", "address", "адреса", "Adresse", "indirizzo", "dirección", "adresse", "endereço", "عنوان", "पता", "ঠিকানা", "پتہ", "地址")
        Add("камера", "camera", "камера", "Kamera", "fotocamera", "cámara", "caméra", "câmera", "كاميرا", "कैमरा", "ক্যামেরা", "کیمرہ", "摄像头")
        Add("автозапуск", "autostart", "автозапуск", "Autostart", "avvio automatico", "inicio automático", "démarrage automatique", "início automático", "بدء تلقائي", "ऑटोस्टार्ट", "অটোস্টার্ট", "آٹو اسٹارٹ", "自动启动")
        Add("Создать код подключения", "Create connection code", "Створити код підключення", "Verbindungscode erstellen",
            "Crea codice di connessione", "Crear código de conexión", "Créer un code de connexion", "Criar código de conexão",
            "إنشاء رمز اتصال", "कनेक्शन कोड बनाएँ", "সংযোগ কোড তৈরি করুন", "کنکشن کوڈ بنائیں", "生成连接码")
        Add("Через интернет", "Over the internet", "Через інтернет", "Über das Internet", "Via Internet", "Por internet",
            "Par internet", "Pela internet", "عبر الإنترنت", "इंटरनेट से", "ইন্টারনেটের মাধ্যমে", "انٹرنیٹ کے ذریعے", "通过互联网")
        Add("Адрес для телефона вне вашей сети Wi-Fi. Обычно для него нужен проброс порта на роутере: страница «Доступ из интернета».",
            "Address for the phone outside your Wi-Fi network. It usually needs port forwarding on the router: the «Internet access» page.",
            "Адреса для телефону поза вашою мережею Wi-Fi. Зазвичай для неї потрібен проброс порту на роутері: сторінка «Доступ з інтернету».",
            "Adresse für das Telefon außerhalb Ihres WLANs. Dafür ist meist eine Portweiterleitung am Router nötig: Seite «Internetzugang».",
            "Indirizzo per il telefono fuori dalla tua rete Wi-Fi. Di solito richiede l'inoltro della porta sul router: pagina «Accesso da Internet».",
            "Dirección para el teléfono fuera de su red Wi-Fi. Suele requerir redirección de puerto en el router: página «Acceso desde internet».",
            "Adresse pour le téléphone hors de votre réseau Wi-Fi. Elle nécessite en général une redirection de port sur le routeur : page « Accès depuis Internet ».",
            "Endereço para o celular fora da sua rede Wi-Fi. Em geral precisa de encaminhamento de porta no roteador: página «Acesso pela internet».",
            "عنوان للهاتف خارج شبكة Wi-Fi الخاصة بك. يحتاج عادةً إلى إعادة توجيه المنفذ على الموجّه: صفحة «الوصول من الإنترنت».",
            "आपके Wi-Fi नेटवर्क के बाहर फ़ोन का पता। इसके लिए आम तौर पर राउटर पर पोर्ट फ़ॉरवर्डिंग चाहिए: पृष्ठ «इंटरनेट से पहुँच»।",
            "আপনার Wi-Fi নেটওয়ার্কের বাইরে ফোনের ঠিকানা। এর জন্য সাধারণত রাউটারে পোর্ট ফরওয়ার্ডিং দরকার: «ইন্টারনেট থেকে অ্যাক্সেস» পৃষ্ঠা।",
            "آپ کے Wi-Fi نیٹ ورک سے باہر فون کا پتہ۔ اس کے لیے عموماً روٹر پر پورٹ فارورڈنگ درکار ہوتی ہے: صفحہ «انٹرنیٹ سے رسائی»۔",
            "手机在家庭 Wi-Fi 之外使用的地址。通常需要在路由器上设置端口转发：请参阅「互联网访问」页面。")
        Add("Дома (Wi-Fi)", "At home (Wi-Fi)", "Удома (Wi-Fi)", "Zu Hause (WLAN)", "A casa (Wi-Fi)", "En casa (Wi-Fi)",
            "À la maison (Wi-Fi)", "Em casa (Wi-Fi)", "في المنزل (Wi-Fi)", "घर पर (Wi-Fi)", "বাড়িতে (Wi-Fi)", "گھر پر (Wi-Fi)", "家中（Wi-Fi）")
        Add("Адрес для телефона в той же сети Wi-Fi. Работает без настройки роутера.",
            "Address for the phone on the same Wi-Fi network. Works without configuring the router.",
            "Адреса для телефону в тій самій мережі Wi-Fi. Працює без налаштування роутера.",
            "Adresse für das Telefon im selben WLAN. Funktioniert ohne Router-Einrichtung.",
            "Indirizzo per il telefono nella stessa rete Wi-Fi. Funziona senza configurare il router.",
            "Dirección para el teléfono en la misma red Wi-Fi. Funciona sin configurar el router.",
            "Adresse pour le téléphone sur le même réseau Wi-Fi. Fonctionne sans configurer le routeur.",
            "Endereço para o celular na mesma rede Wi-Fi. Funciona sem configurar o roteador.",
            "عنوان للهاتف على شبكة Wi-Fi نفسها. يعمل من دون إعداد الموجّه.",
            "उसी Wi-Fi नेटवर्क पर फ़ोन का पता। राउटर सेट किए बिना काम करता है।",
            "একই Wi-Fi নেটওয়ার্কে ফোনের ঠিকানা। রাউটার সেটআপ ছাড়াই কাজ করে।",
            "اسی Wi-Fi نیٹ ورک پر فون کا پتہ۔ روٹر ترتیب دیے بغیر کام کرتا ہے۔",
            "同一 Wi-Fi 网络下手机使用的地址。无需配置路由器即可使用。")
        Add("Работает там, где провайдер телефона поддерживает IPv6.",
            "Works where the phone's provider supports IPv6.",
            "Працює там, де провайдер телефону підтримує IPv6.",
            "Funktioniert dort, wo der Anbieter des Telefons IPv6 unterstützt.",
            "Funziona dove l'operatore del telefono supporta IPv6.",
            "Funciona donde el proveedor del teléfono admite IPv6.",
            "Fonctionne là où l'opérateur du téléphone prend en charge IPv6.",
            "Funciona onde a operadora do celular oferece suporte a IPv6.",
            "يعمل حيث يدعم مزوّد خدمة الهاتف IPv6.",
            "वहाँ काम करता है जहाँ फ़ोन का प्रदाता IPv6 का समर्थन करता है।",
            "যেখানে ফোনের প্রোভাইডার IPv6 সমর্থন করে সেখানে কাজ করে।",
            "وہاں کام کرتا ہے جہاں فون کا فراہم کنندہ IPv6 کی سہولت دیتا ہے۔",
            "在手机运营商支持 IPv6 的网络中可用。")
        Add("Ключ узла", "Host key", "Ключ вузла", "Hostschlüssel", "Chiave host", "Clave del equipo",
            "Clé de l'hôte", "Chave do host", "مفتاح المضيف", "होस्ट कुंजी", "হোস্ট কী", "ہوسٹ کلید", "主机密钥")
        Add("Отпечаток ключа этого ПК. Телефон запоминает его при первом подключении и предупредит, если он изменится.",
            "Fingerprint of this PC's key. The phone remembers it on first connection and warns if it changes.",
            "Відбиток ключа цього ПК. Телефон запам'ятовує його при першому підключенні й попередить, якщо він зміниться.",
            "Fingerabdruck des Schlüssels dieses PCs. Das Telefon merkt ihn sich beim ersten Verbinden und warnt bei einer Änderung.",
            "Impronta della chiave di questo PC. Il telefono la memorizza alla prima connessione e avvisa se cambia.",
            "Huella de la clave de este PC. El teléfono la recuerda en la primera conexión y avisará si cambia.",
            "Empreinte de la clé de ce PC. Le téléphone la mémorise à la première connexion et avertit si elle change.",
            "Impressão digital da chave deste PC. O celular a memoriza na primeira conexão e avisa se mudar.",
            "بصمة مفتاح هذا الكمبيوتر. يحفظها الهاتف عند أول اتصال وينبّهك إذا تغيّرت.",
            "इस PC की कुंजी का फ़िंगरप्रिंट। फ़ोन पहली बार जुड़ने पर इसे याद रखता है और बदलने पर चेतावनी देता है।",
            "এই PC-র কী-এর ফিঙ্গারপ্রিন্ট। প্রথম সংযোগে ফোন এটি মনে রাখে এবং বদলালে সতর্ক করে।",
            "اس PC کی کلید کا فنگر پرنٹ۔ فون پہلی بار جڑنے پر اسے یاد رکھتا ہے اور بدلنے پر خبردار کرتا ہے۔",
            "本机密钥的指纹。手机会在首次连接时记住它，并在变更时发出警告。")
        Add("Имя пользователя для подключения телефона.", "User name for the phone connection.", "Ім'я користувача для підключення телефону.",
            "Benutzername für die Telefonverbindung.", "Nome utente per la connessione del telefono.", "Nombre de usuario para conectar el teléfono.",
            "Nom d'utilisateur pour la connexion du téléphone.", "Nome de usuário para a conexão do celular.", "اسم المستخدم لاتصال الهاتف.",
            "फ़ोन कनेक्शन के लिए उपयोगकर्ता नाम।", "ফোন সংযোগের জন্য ব্যবহারকারীর নাম।", "فون کنکشن کے لیے صارف کا نام۔", "供手机连接的用户名。")
        Add("Пароль для подключения телефона. Он не показывается на экране; кнопка «Копировать» кладёт его в буфер обмена, откуда Windows его не сохраняет в историю.",
            "Password for the phone connection. It is not shown on screen; «Copy» places it on the clipboard without saving it to Windows clipboard history.",
            "Пароль для підключення телефону. Він не показується на екрані; кнопка «Копіювати» кладе його в буфер обміну без збереження в історію Windows.",
            "Kennwort für die Telefonverbindung. Es wird nicht auf dem Bildschirm angezeigt; «Kopieren» legt es in die Zwischenablage, ohne es im Windows-Verlauf zu speichern.",
            "Password per la connessione del telefono. Non viene mostrata sullo schermo; «Copia» la mette negli appunti senza salvarla nella cronologia di Windows.",
            "Contraseña para conectar el teléfono. No se muestra en pantalla; «Copiar» la pone en el portapapeles sin guardarla en el historial de Windows.",
            "Mot de passe pour la connexion du téléphone. Il n'est pas affiché à l'écran ; « Copier » le place dans le presse-papiers sans l'enregistrer dans l'historique Windows.",
            "Senha para a conexão do celular. Ela não aparece na tela; «Copiar» a coloca na área de transferência sem salvá-la no histórico do Windows.",
            "كلمة المرور لاتصال الهاتف. لا تُعرض على الشاشة؛ يضعها زر «نسخ» في الحافظة من دون حفظها في سجل Windows.",
            "फ़ोन कनेक्शन का पासवर्ड। यह स्क्रीन पर नहीं दिखता; «कॉपी करें» इसे क्लिपबोर्ड में रखता है जहाँ Windows इसे इतिहास में नहीं सहेजता।",
            "ফোন সংযোগের পাসওয়ার্ড। এটি পর্দায় দেখানো হয় না; «কপি করুন» এটি ক্লিপবোর্ডে রাখে এবং Windows ইতিহাসে সংরক্ষণ করে না।",
            "فون کنکشن کا پاس ورڈ۔ یہ اسکرین پر نہیں دکھایا جاتا؛ «کاپی کریں» اسے کلپ بورڈ میں رکھتا ہے اور Windows اسے تاریخ میں محفوظ نہیں کرتا۔",
            "供手机连接的密码。它不会显示在屏幕上；点击「复制」会将其放入剪贴板，且 Windows 不会将其保存到剪贴板历史记录。")
        Add("Код и QR для телефона", "Code and QR for the phone", "Код і QR для телефону", "Code und QR für das Telefon",
            "Codice e QR per il telefono", "Código y QR para el teléfono", "Code et QR pour le téléphone", "Código e QR para o celular",
            "الرمز ورمز QR للهاتف", "फ़ोन के लिए कोड और QR", "ফোনের জন্য কোড ও QR", "فون کے لیے کوڈ اور QR", "手机连接码与二维码")
        Add("Папки в коде", "Folders in the code", "Папки в коді", "Ordner im Code", "Cartelle nel codice", "Carpetas en el código",
            "Dossiers dans le code", "Pastas no código", "المجلدات في الرمز", "कोड में फ़ोल्डर", "কোডে থাকা ফোল্ডার", "کوڈ میں فولڈرز", "代码中的文件夹")
        Add("В код входят папки, отмеченные на странице «Папки». Параметры каждой папки (PIN, фильтры, запись) берутся из её настроек.",
            "The code includes the folders ticked on the «Folders» page. Each folder's options (PIN, filters, writing) come from its settings.",
            "До коду входять папки, позначені на сторінці «Папки». Параметри кожної папки (PIN, фільтри, запис) беруться з її налаштувань.",
            "Der Code enthält die auf der Seite «Ordner» angehakten Ordner. Die Optionen jedes Ordners (PIN, Filter, Schreiben) stammen aus seinen Einstellungen.",
            "Il codice include le cartelle selezionate nella pagina «Cartelle». I parametri di ogni cartella (PIN, filtri, scrittura) provengono dalle sue impostazioni.",
            "El código incluye las carpetas marcadas en la página «Carpetas». Los parámetros de cada carpeta (PIN, filtros, escritura) se toman de sus ajustes.",
            "Le code inclut les dossiers cochés sur la page « Dossiers ». Les paramètres de chaque dossier (PIN, filtres, écriture) proviennent de ses réglages.",
            "O código inclui as pastas marcadas na página «Pastas». Os parâmetros de cada pasta (PIN, filtros, gravação) vêm das configurações dela.",
            "يتضمن الرمز المجلدات المحددة في صفحة «المجلدات». وتُؤخذ إعدادات كل مجلد (PIN وعوامل التصفية والكتابة) من خياراته.",
            "कोड में «फ़ोल्डर» पृष्ठ पर चिह्नित फ़ोल्डर शामिल होते हैं। हर फ़ोल्डर की सेटिंग्स (PIN, फ़िल्टर, लेखन) उसके विकल्पों से ली जाती हैं।",
            "কোডে «ফোল্ডার» পৃষ্ঠায় টিক দেওয়া ফোল্ডারগুলি থাকে। প্রতিটি ফোল্ডারের সেটিংস (PIN, ফিল্টার, লেখা) তার নিজস্ব বিকল্প থেকে নেওয়া হয়।",
            "کوڈ میں «فولڈرز» صفحے پر نشان زدہ فولڈرز شامل ہوتے ہیں۔ ہر فولڈر کی ترتیبات (PIN، فلٹرز، لکھائی) اس کے اختیارات سے لی جاتی ہیں۔",
            "连接码包含在「文件夹」页面勾选的文件夹。每个文件夹的参数（PIN、筛选条件、写入权限）均取自其自身设置。")
        Add("Нет раздаваемых папок.", "No shared folders.", "Немає папок, що роздаються.", "Keine freigegebenen Ordner.",
            "Nessuna cartella condivisa.", "No hay carpetas compartidas.", "Aucun dossier partagé.", "Nenhuma pasta compartilhada.",
            "لا توجد مجلدات مشتركة.", "कोई साझा फ़ोल्डर नहीं है।", "কোনো শেয়ার করা ফোল্ডার নেই।", "کوئی شیئر کردہ فولڈر نہیں ہے۔", "没有正在共享的文件夹。")
        Add("Все раздаваемые папки: {0}.", "All shared folders: {0}.", "Усі папки в роздачі: {0}.", "Alle freigegebenen Ordner: {0}.",
            "Tutte le cartelle condivise: {0}.", "Todas las carpetas compartidas: {0}.", "Tous les dossiers partagés : {0}.",
            "Todas as pastas compartilhadas: {0}.", "جميع المجلدات المشتركة: {0}.", "सभी साझा फ़ोल्डर: {0}।",
            "সব শেয়ার করা ফোল্ডার: {0}।", "تمام شیئر کردہ فولڈرز: {0}۔", "所有正在共享的文件夹：{0}。")
        Add("Относится только к этому коду: телефон будет подключаться по локальной сети. Сам сервер это не выключает - доступ из интернета для всей раздачи закрывается отдельно: Настройки - «Сеть и Wi-Fi».",
            "Applies only to this code: the phone will connect over the local network. The server itself is not changed - internet access for the whole share is switched off separately: Settings - «Network and Wi-Fi».",
            "Стосується лише цього коду: телефон підключатиметься локальною мережею. Сам сервер це не вимикає - доступ з інтернету для всієї роздачі закривається окремо: Налаштування - «Мережа та Wi-Fi».",
            "Gilt nur für diesen Code: Das Telefon verbindet sich über das lokale Netzwerk. Der Server selbst bleibt unverändert - der Internetzugang für die gesamte Freigabe wird separat abgeschaltet: Einstellungen - «Netzwerk und WLAN».",
            "Vale solo per questo codice: il telefono si collegherà sulla rete locale. Il server non cambia: l'accesso da Internet per l'intera condivisione si chiude a parte in Impostazioni - «Rete e Wi-Fi».",
            "Solo se aplica a este código: el teléfono se conectará por la red local. No cambia el servidor: el acceso desde internet de todo el uso compartido se cierra aparte en Configuración - «Red y Wi-Fi».",
            "S'applique uniquement à ce code : le téléphone se connectera via le réseau local. Cela ne modifie pas le serveur ; l'accès Internet de tout le partage se coupe à part : Paramètres - « Réseau et Wi-Fi ».",
            "Vale apenas para este código: o celular vai se conectar pela rede local. Isso não desliga o servidor - o acesso pela internet de todo o compartilhamento é fechado à parte: Configurações - «Rede e Wi-Fi».",
            "ينطبق على هذا الرمز فقط: سيتصل الهاتف عبر الشبكة المحلية. ولا يوقف الخادم نفسه - يُغلق الوصول من الإنترنت للمشاركة كلها بشكل منفصل: الإعدادات - «الشبكة و Wi-Fi».",
            "केवल इस कोड पर लागू होता है: फ़ोन स्थानीय नेटवर्क से जुड़ेगा। इससे सर्वर बंद नहीं होता - पूरे साझाकरण के लिए इंटरनेट पहुँच अलग से बंद होती है: सेटिंग्स - «नेटवर्क और Wi-Fi»।",
            "শুধু এই কোডের জন্য প্রযোজ্য: ফোন স্থানীয় নেটওয়ার্ক দিয়ে সংযুক্ত হবে। এতে সার্ভার বন্ধ হয় না - পুরো শেয়ারিংয়ের ইন্টারনেট অ্যাক্সেস আলাদাভাবে বন্ধ করতে হয়: সেটিংস - «নেটওয়ার্ক ও Wi-Fi»।",
            "صرف اس کوڈ پر لاگو ہوتا ہے: فون مقامی نیٹ ورک سے جڑے گا۔ اس سے سرور بند نہیں ہوتا - پوری شیئرنگ کے لیے انٹرنیٹ رسائی الگ سے بند کی جاتی ہے: ترتیبات - «نیٹ ورک اور Wi-Fi»۔",
            "仅对此代码生效：手机将通过局域网连接。这不会关闭服务器本身 - 整个共享的互联网访问请在设置 - 「网络和 Wi-Fi」中单独关闭。")
        Add("Сервер ограничен локальной сетью: адрес из интернета в код не включается.",
            "The server is limited to the local network: the internet address is left out of the code.",
            "Сервер обмежено локальною мережею: адреса з інтернету в код не включається.",
            "Der Server ist auf das lokale Netzwerk beschränkt: Die Internetadresse wird nicht in den Code aufgenommen.",
            "Il server è limitato alla rete locale: l'indirizzo Internet non viene incluso nel codice.",
            "El servidor está limitado a la red local: la dirección de internet no se incluye en el código.",
            "Le serveur est limité au réseau local : l'adresse Internet n'est pas incluse dans le code.",
            "O servidor está limitado à rede local: o endereço de internet não entra no código.",
            "الخادم مقيّد بالشبكة المحلية: لا يُضمَّن عنوان الإنترنت في الرمز.",
            "सर्वर स्थानीय नेटवर्क तक सीमित है: इंटरनेट पता कोड में शामिल नहीं किया जाता।",
            "সার্ভার স্থানীয় নেটওয়ার্কে সীমাবদ্ধ: ইন্টারনেট ঠিকানা কোডে যোগ করা হয় না।",
            "سرور مقامی نیٹ ورک تک محدود ہے: انٹرنیٹ پتہ کوڈ میں شامل نہیں کیا جاتا۔",
            "服务器仅限局域网：代码中不包含互联网地址。")
        Add("QR-код", "QR code", "QR-код", "QR-Code", "Codice QR", "Código QR", "Code QR", "Código QR", "رمز QR", "QR कोड", "QR কোড", "QR کوڈ", "二维码")
        Add("Увеличить", "Enlarge", "Збільшити", "Vergrößern", "Ingrandisci", "Ampliar", "Agrandir", "Ampliar", "تكبير", "बड़ा करें", "বড় করুন", "بڑا کریں", "放大")
        Add("Файл с теми же данными, что в QR-коде. Откройте его в приложении для Android.",
            "A file with the same data as the QR code. Open it in the Android app.",
            "Файл із тими самими даними, що в QR-коді. Відкрийте його в застосунку для Android.",
            "Eine Datei mit denselben Daten wie im QR-Code. Öffnen Sie sie in der Android-App.",
            "Un file con gli stessi dati del codice QR. Aprilo nell'app per Android.",
            "Un archivo con los mismos datos que el código QR. Ábralo en la aplicación para Android.",
            "Un fichier contenant les mêmes données que le code QR. Ouvrez-le dans l'application Android.",
            "Um arquivo com os mesmos dados do código QR. Abra-o no aplicativo para Android.",
            "ملف يحمل البيانات نفسها الموجودة في رمز QR. افتحه في تطبيق Android.",
            "QR कोड जैसे ही डेटा वाली फ़ाइल। इसे Android ऐप में खोलें।",
            "QR কোডের মতোই ডেটা থাকা একটি ফাইল। এটি Android অ্যাপে খুলুন।",
            "QR کوڈ جیسا ہی ڈیٹا رکھنے والی فائل۔ اسے Android ایپ میں کھولیں۔",
            "包含与二维码相同数据的文件。请在 Android 应用中打开它。")
        Add("Откроет почтовую программу с файлом .fmscfg во вложении. Файл открывает доступ к папкам: не пересылайте его и удалите после импорта.",
            "Opens the mail client with the .fmscfg file attached. The file grants access to the folders: do not forward it and delete it after import.",
            "Відкриє поштову програму з файлом .fmscfg у вкладенні. Файл відкриває доступ до папок: не пересилайте його й видаліть після імпорту.",
            "Öffnet das E-Mail-Programm mit der Datei .fmscfg als Anhang. Die Datei gewährt Zugriff auf die Ordner: nicht weiterleiten und nach dem Import löschen.",
            "Apre il programma di posta con il file .fmscfg allegato. Il file dà accesso alle cartelle: non inoltrarlo ed eliminalo dopo l'importazione.",
            "Abre el cliente de correo con el archivo .fmscfg adjunto. El archivo da acceso a las carpetas: no lo reenvíe y bórrelo tras importarlo.",
            "Ouvre le client de messagerie avec le fichier .fmscfg en pièce jointe. Ce fichier ouvre l'accès aux dossiers : ne le transférez pas et supprimez-le après import.",
            "Abre o programa de e-mail com o arquivo .fmscfg em anexo. O arquivo abre acesso às pastas: não o encaminhe e exclua-o após importar.",
            "يفتح برنامج البريد مع إرفاق ملف .fmscfg. يمنح الملف الوصول إلى المجلدات: لا تعِد إرساله واحذفه بعد الاستيراد.",
            ".fmscfg फ़ाइल को संलग्न करके मेल प्रोग्राम खोलेगा। यह फ़ाइल फ़ोल्डरों तक पहुँच देती है: इसे आगे न भेजें और आयात के बाद हटा दें।",
            ".fmscfg ফাইল সংযুক্ত করে মেইল প্রোগ্রাম খুলবে। এই ফাইলটি ফোল্ডারগুলির অ্যাক্সেস দেয়: এটি ফরওয়ার্ড করবেন না এবং ইমপোর্টের পর মুছে ফেলুন।",
            ChrW(&H200E) & ".fmscfg فائل منسلک کر کے میل پروگرام کھولے گا۔ یہ فائل فولڈرز تک رسائی دیتی ہے: اسے آگے نہ بھیجیں اور امپورٹ کے بعد حذف کر دیں۔",
            "将打开邮件程序并附上 .fmscfg 文件。该文件包含文件夹访问权限：请勿转发，并在导入后删除。")
        Add("Код ещё не создан.", "No code has been created yet.", "Код ще не створено.", "Es wurde noch kein Code erstellt.",
            "Il codice non è ancora stato creato.", "Aún no se ha creado ningún código.", "Aucun code n'a encore été créé.",
            "Nenhum código foi criado ainda.", "لم يُنشأ رمز بعد.", "अभी तक कोई कोड नहीं बनाया गया है।",
            "এখনও কোনো কোড তৈরি করা হয়নি।", "ابھی تک کوئی کوڈ نہیں بنایا گیا۔", "尚未生成连接码。")
        Add("Код с телефона", "Code from the phone", "Код із телефону", "Code vom Telefon", "Codice dal telefono",
            "Código del teléfono", "Code du téléphone", "Código do celular", "رمز من الهاتف", "फ़ोन से कोड",
            "ফোন থেকে কোড", "فون سے کوڈ", "来自手机的代码")
        Add("Вставьте код, показанный телефоном. Код добавит папку телефона в список ресурсов {0} на этом компьютере.",
            "Paste the code shown by the phone. The code adds the phone's folder to the {0} resource list on this computer.",
            "Вставте код, показаний телефоном. Код додасть папку телефону до списку ресурсів {0} на цьому комп'ютері.",
            "Fügen Sie den vom Telefon gezeigten Code ein. Der Code fügt den Ordner des Telefons der Ressourcenliste von {0} auf diesem Computer hinzu.",
            "Incolla il codice mostrato dal telefono. Il codice aggiunge la cartella del telefono all'elenco risorse di {0} su questo computer.",
            "Pegue el código mostrado por el teléfono. El código añade la carpeta del teléfono a la lista de recursos de {0} en este equipo.",
            "Collez le code affiché par le téléphone. Le code ajoute le dossier du téléphone à la liste des ressources de {0} sur cet ordinateur.",
            "Cole o código mostrado pelo celular. O código adiciona a pasta do celular à lista de recursos do {0} neste computador.",
            "الصق الرمز المعروض على الهاتف. سيضيف الرمز مجلد الهاتف إلى قائمة موارد {0} على هذا الكمبيوتر.",
            "फ़ोन पर दिखाया गया कोड पेस्ट करें। यह कोड इस कंप्यूटर पर {0} की संसाधन सूची में फ़ोन का फ़ोल्डर जोड़ देगा।",
            "ফোনে দেখানো কোডটি পেস্ট করুন। কোডটি এই কম্পিউটারে {0}-এর রিসোর্স তালিকায় ফোনের ফোল্ডার যোগ করবে।",
            "فون پر دکھایا گیا کوڈ پیسٹ کریں۔ یہ کوڈ اس کمپیوٹر پر {0} کی وسائل کی فہرست میں فون کا فولڈر شامل کر دے گا۔",
            "粘贴手机显示的代码。该代码会将手机文件夹添加到本机 {0} 的资源列表中。")
        Add("Файл настроек или снимок экрана с QR-кодом телефона.",
            "Settings file or screenshot with the phone's QR code.",
            "Файл налаштувань або знімок екрана з QR-кодом телефону.",
            "Einstellungsdatei oder Bildschirmfoto mit dem QR-Code des Telefons.",
            "File di impostazioni o schermata con il codice QR del telefono.",
            "Archivo de configuración o captura de pantalla con el código QR del teléfono.",
            "Fichier de paramètres ou capture d'écran avec le code QR du téléphone.",
            "Arquivo de configurações ou captura de tela com o código QR do celular.",
            "ملف إعدادات أو لقطة شاشة تحتوي على رمز QR للهاتف.",
            "फ़ोन के QR कोड वाली सेटिंग्स फ़ाइल या स्क्रीनशॉट।",
            "ফোনের QR কোডসহ সেটিংস ফাইল বা স্ক্রিনশট।",
            "فون کے QR کوڈ والی ترتیبات کی فائل یا اسکرین شاٹ۔",
            "包含手机二维码的配置文件或屏幕截图。")
        Add("Берёт код или снимок QR-кода из буфера обмена.",
            "Reads a code or a QR-code screenshot from the clipboard.",
            "Бере код або знімок QR-коду з буфера обміну.",
            "Liest einen Code oder ein QR-Code-Bild aus der Zwischenablage.",
            "Prende un codice o una schermata con codice QR dagli appunti.",
            "Toma un código o una captura de código QR del portapapeles.",
            "Récupère un code ou une image de code QR depuis le presse-papiers.",
            "Pega um código ou uma captura de código QR da área de transferência.",
            "يأخذ رمزًا أو لقطة رمز QR من الحافظة.",
            "क्लिपबोर्ड से कोड या QR कोड की तस्वीर लेता है।",
            "ক্লিপবোর্ড থেকে কোড বা QR কোডের ছবি নেয়।",
            "کلپ بورڈ سے کوڈ یا QR کوڈ کی تصویر لیتا ہے۔",
            "从剪贴板读取连接码或二维码截图。")
        Add("Камера этого ПК считывает QR-код с экрана телефона.",
            "This PC's camera reads the QR code from the phone screen.",
            "Камера цього ПК зчитує QR-код з екрана телефону.",
            "Die Kamera dieses PCs liest den QR-Code vom Telefonbildschirm.",
            "La fotocamera di questo PC legge il codice QR dallo schermo del telefono.",
            "La cámara de este PC lee el código QR de la pantalla del teléfono.",
            "La caméra de ce PC lit le code QR sur l'écran du téléphone.",
            "A câmera deste PC lê o código QR da tela do celular.",
            "تقرأ كاميرا هذا الكمبيوتر رمز QR من شاشة الهاتف.",
            "इस PC का कैमरा फ़ोन की स्क्रीन से QR कोड पढ़ता है।",
            "এই PC-র ক্যামেরা ফোনের স্ক্রিন থেকে QR কোড পড়ে।",
            "اس PC کا کیمرہ فون کی اسکرین سے QR کوڈ پڑھتا ہے۔",
            "使用本机摄像头扫描手机屏幕上的二维码。")

        ' ---- 11-F3: page «Доступ из интернета» ----
        Add("Виден ли общий доступ снаружи вашей сети и что сделать, чтобы телефон подключался из любой сети.",
            "Whether sharing is reachable from outside your network and what to do so the phone connects from any network.",
            "Чи видно спільний доступ ззовні вашої мережі та що зробити, щоб телефон підключався з будь-якої мережі.",
            "Ob die Freigabe von außerhalb Ihres Netzes erreichbar ist und was zu tun ist, damit das Telefon aus jedem Netz verbindet.",
            "Se la condivisione è visibile dall'esterno della rete e cosa fare affinché il telefono si colleghi da qualsiasi rete.",
            "Si el uso compartido es visible desde fuera de su red y qué hacer para que el teléfono se conecte desde cualquier red.",
            "Indique si le partage est visible depuis l'extérieur de votre réseau et comment permettre au téléphone de se connecter depuis n'importe quel réseau.",
            "Se o compartilhamento está visível fora da sua rede e o que fazer para o celular conectar de qualquer rede.",
            "ما إذا كانت المشاركة مرئية من خارج شبكتك وما الذي ينبغي فعله ليتصل الهاتف من أي شبكة.",
            "क्या साझाकरण आपके नेटवर्क के बाहर से दिखाई देता है और किसी भी नेटवर्क से फ़ोन जोड़ने के लिए क्या करें।",
            "আপনার নেটওয়ার্কের বাইরে থেকে শেয়ার দেখা যায় কি না এবং যেকোনো নেটওয়ার্ক থেকে ফোন সংযোগ করতে কী করবেন।",
            "آیا شیئرنگ آپ کے نیٹ ورک سے باہر نظر آتی ہے اور کسی بھی نیٹ ورک سے فون جوڑنے کے لیے کیا کریں۔",
            "查看共享是否可从外部网络访问，以及如何让手机从任意网络进行连接。")
        Add("интернет", "internet", "інтернет", "Internet", "internet", "internet", "internet", "internet", "إنترنت", "इंटरनेट", "ইন্টারনেট", "انٹرنیٹ", "互联网")
        Add("роутер", "router", "роутер", "Router", "router", "router", "routeur", "roteador", "موجه", "राउटर", "রাউটার", "روٹر", "路由器")
        Add("проброс порта", "port forwarding", "проброс порту", "Portweiterleitung", "inoltro porta", "redirección de puerto",
            "redirection de port", "encaminhamento de porta", "إعادة توجيه المنفذ", "पोर्ट फ़ॉरवर्डिंग", "পোর্ট ফরওয়ার্ডিং", "پورٹ فارورڈنگ", "端口转发")
        Add("брандмауэр", "firewall", "брандмауер", "Firewall", "firewall", "firewall", "pare-feu", "firewall", "جدار الحماية", "फ़ायरवॉल", "ফায়ারওয়াল", "فائر وال", "防火墙")
        Add("проверка", "check", "перевірка", "Prüfung", "verifica", "comprobación", "vérification", "verificação", "تحقق", "जाँच", "যাচাই", "جانچ", "检查")
        Add("Проверить доступ снаружи", "Test access from outside", "Перевірити доступ ззовні", "Zugriff von außen testen",
            "Verifica accesso dall'esterno", "Comprobar acceso desde fuera", "Tester l'accès de l'extérieur", "Testar acesso de fora",
            "اختبار الوصول من الخارج", "बाहर से पहुँच जाँचें", "বাইরে থেকে অ্যাক্সেস পরীক্ষা করুন", "باہر سے رسائی جانچیں", "从外部测试访问")
        Add("Адрес из интернета", "Internet address", "Адреса з інтернету", "Internetadresse", "Indirizzo Internet",
            "Dirección de internet", "Adresse Internet", "Endereço pela internet", "عنوان الإنترنت", "इंटरनेट पता",
            "ইন্টারনেট ঠিকানা", "انٹرنیٹ پتہ", "互联网地址")
        Add("Этот адрес телефон использует вне вашей сети Wi-Fi. Он уже есть в QR-коде и файле .fmscfg.",
            "The phone uses this address outside your Wi-Fi network. It is already in the QR code and .fmscfg file.",
            "Цю адресу телефон використовує поза вашою мережею Wi-Fi. Вона вже є в QR-коді та файлі .fmscfg.",
            "Diese Adresse nutzt das Telefon außerhalb Ihres WLANs. Sie steht bereits im QR-Code und in der .fmscfg-Datei.",
            "Il telefono usa questo indirizzo fuori dalla tua rete Wi-Fi. È già nel codice QR e nel file .fmscfg.",
            "El teléfono usa esta dirección fuera de su red Wi-Fi. Ya está en el código QR y en el archivo .fmscfg.",
            "Le téléphone utilise cette adresse hors de votre réseau Wi-Fi. Elle figure déjà dans le code QR et le fichier .fmscfg.",
            "O celular usa este endereço fora da sua rede Wi-Fi. Ele já está no código QR e no arquivo .fmscfg.",
            "يستخدم الهاتف هذا العنوان خارج شبكة Wi-Fi الخاصة بك. وهو موجود بالفعل في رمز QR وملف .fmscfg.",
            "फ़ोन आपके Wi-Fi नेटवर्क के बाहर इस पते का उपयोग करता है। यह पहले से QR कोड और .fmscfg फ़ाइल में है।",
            "আপনার Wi-Fi নেটওয়ার্কের বাইরে ফোন এই ঠিকানা ব্যবহার করে। এটি ইতিমধ্যেই QR কোড ও .fmscfg ফাইলে আছে।",
            "فون آپ کے Wi-Fi نیٹ ورک سے باہر اس پتے کو استعمال کرتا ہے۔ یہ پہلے ہی QR کوڈ اور .fmscfg فائل میں موجود ہے۔",
            "手机在家庭 Wi-Fi 之外使用此地址。它已包含在二维码和 .fmscfg 文件中。")
        Add("Порт и способ проброса", "Port and forwarding method", "Порт і спосіб пробросу", "Port und Weiterleitung",
            "Porta e metodo di inoltro", "Puerto y método de redirección", "Port et méthode de redirection", "Porta e modo de encaminhamento",
            "المنفذ وطريقة التوجيه", "पोर्ट और फ़ॉरवर्डिंग तरीका", "পোর্ট ও ফরওয়ার্ডিং পদ্ধতি", "پورٹ اور فارورڈنگ طریقہ", "端口与转发方式")
        Add("Порт, который телефон использует снаружи. «Автоматически» значит, что роутер открыл его по запросу программы; точный результат подтверждает только проверка снаружи.",
            "The port the phone uses from outside. «Automatically» means the router opened it on the program's request; only an outside test confirms it really works.",
            "Порт, який телефон використовує ззовні. «Автоматично» означає, що роутер відкрив його за запитом програми; точний результат підтверджує лише перевірка ззовні.",
            "Der Port, den das Telefon von außen nutzt. «Automatisch» bedeutet, dass der Router ihn auf Anfrage geöffnet hat; sicher bestätigt dies nur ein Test von außen.",
            "La porta usata dal telefono dall'esterno. «Automaticamente» significa che il router l'ha aperta su richiesta del programma; solo una verifica dall'esterno lo conferma.",
            "El puerto que usa el teléfono desde fuera. «Automáticamente» indica que el router lo abrió a petición del programa; solo la prueba externa lo confirma.",
            "Le port utilisé par le téléphone depuis l'extérieur. « Automatiquement » signifie que le routeur l'a ouvert à la demande du programme ; seul un test externe le confirme.",
            "A porta que o celular usa de fora. «Automaticamente» indica que o roteador a abriu a pedido do programa; só o teste externo confirma o resultado.",
            "المنفذ الذي يستخدمه الهاتف من الخارج. «تلقائيًا» يعني أن الموجّه فتحه بطلب من البرنامج؛ ولا يؤكد النتيجة إلا الاختبار من الخارج.",
            "बाहर से फ़ोन द्वारा उपयोग किया जाने वाला पोर्ट। «अपने-आप» का अर्थ है कि राउटर ने प्रोग्राम के अनुरोध पर इसे खोला; पक्की पुष्टि केवल बाहरी जाँच से होती है।",
            "বাইরে থেকে ফোন যে পোর্ট ব্যবহার করে। «স্বয়ংক্রিয়ভাবে» মানে প্রোগ্রামের অনুরোধে রাউটার এটি খুলেছে; সঠিক ফল কেবল বাইরের পরীক্ষাতেই নিশ্চিত হয়।",
            "وہ پورٹ جو فون باہر سے استعمال کرتا ہے۔ «خودکار» کا مطلب ہے کہ روٹر نے پروگرام کی درخواست پر اسے کھولا؛ درست تصدیق صرف بیرونی جانچ سے ہوتی ہے۔",
            "手机从外部使用的端口。「自动」表示路由器按程序请求打开了它；只有外部测试才能确认实际可用。")
        Add("Правило брандмауэра для прямых подключений к серверу. Если порт закрыт, устройства в этой сети не подключатся напрямую; устройства учётной записи всё равно подключаются через сервер обмена.",
            "Firewall rule for direct connections to the server. If the port is closed, devices on this network will not connect directly; your account's devices still connect through the exchange server.",
            "Правило брандмауера для прямих підключень до сервера. Якщо порт закрито, пристрої в цій мережі не підключаться напряму; пристрої облікового запису все одно підключаються через сервер обміну.",
            "Firewall-Regel für direkte Verbindungen zum Server. Ist der Port geschlossen, können sich Geräte in diesem Netzwerk nicht direkt verbinden; Geräte Ihres Kontos verbinden sich weiterhin über den Austauschserver.",
            "Regola del firewall per le connessioni dirette al server. Se la porta è chiusa, i dispositivi in questa rete non possono collegarsi direttamente; i dispositivi dell'account si collegano comunque tramite il server di scambio.",
            "Regla del firewall para las conexiones directas al servidor. Si el puerto está cerrado, los dispositivos de esta red no se conectarán directamente; los dispositivos de la cuenta siguen conectándose mediante el servidor de intercambio.",
            "Règle de pare-feu pour les connexions directes au serveur. Si le port est fermé, les appareils de ce réseau ne peuvent pas se connecter directement ; les appareils du compte se connectent tout de même via le serveur d'échange.",
            "Regra do firewall para conexões diretas ao servidor. Se a porta estiver fechada, os dispositivos nesta rede não se conectarão diretamente; os dispositivos da conta ainda se conectam pelo servidor de troca.",
            "قاعدة جدار الحماية للاتصالات المباشرة بالخادم. إذا كان المنفذ مغلقًا، فلن تتصل الأجهزة في هذه الشبكة مباشرة؛ أجهزة الحساب تتصل مع ذلك عبر خادم التبادل.",
            "सर्वर से सीधे कनेक्शन के लिए फ़ायरवॉल नियम। यदि पोर्ट बंद है, तो इस नेटवर्क के डिवाइस सीधे कनेक्ट नहीं होंगे; खाते के डिवाइस फिर भी एक्सचेंज सर्वर से जुड़ते हैं।",
            "সার্ভারে সরাসরি সংযোগের জন্য ফায়ারওয়াল নিয়ম। পোর্ট বন্ধ থাকলে এই নেটওয়ার্কের ডিভাইসগুলি সরাসরি সংযুক্ত হবে না; অ্যাকাউন্টের ডিভাইসগুলি তবুও এক্সচেঞ্জ সার্ভারের মাধ্যমে সংযুক্ত হয়।",
            "سرور سے براہِ راست کنکشنز کے لیے فائر وال کا اصول۔ اگر پورٹ بند ہو تو اس نیٹ ورک کے آلات براہِ راست منسلک نہیں ہوں گے؛ اکاؤنٹ کے آلات پھر بھی ایکسچینج سرور کے ذریعے منسلک ہوتے ہیں۔",
            "用于直接连接到服务器的防火墙规则。如果端口被关闭，此网络中的设备将无法直接连接；账户中的设备仍可通过交换服务器连接。")
        Add("Последняя проверка", "Last test", "Остання перевірка", "Letzter Test", "Ultima verifica", "Última comprobación",
            "Dernier test", "Último teste", "آخر اختبار", "पिछली जाँच", "শেষ পরীক্ষা", "آخری جانچ", "上次测试")
        Add("Настройка роутера", "Router setup", "Налаштування роутера", "Router einrichten", "Configurazione del router",
            "Configuración del router", "Configuration du routeur", "Configuração do roteador", "إعداد الموجّه", "राउटर सेटअप",
            "রাউটার সেটআপ", "روٹر کی ترتیب", "路由器设置")
        Add("Роутер", "Router", "Роутер", "Router", "Router", "Router", "Routeur", "Roteador", "الموجّه", "राउटर", "রাউটার", "روٹر", "路由器")
        Add("Страница настроек вашего роутера. Там задаётся проброс порта.",
            "Your router's settings page. Port forwarding is configured there.",
            "Сторінка налаштувань вашого роутера. Там задається проброс порту.",
            "Die Einstellungsseite Ihres Routers. Dort wird die Portweiterleitung eingerichtet.",
            "La pagina delle impostazioni del router. Lì si configura l'inoltro della porta.",
            "Página de configuración de su router. Allí se configura la redirección de puerto.",
            "Page de réglages de votre routeur. C'est là que se configure la redirection de port.",
            "Página de configurações do seu roteador. É lá que o encaminhamento de porta é configurado.",
            "صفحة إعدادات الموجّه الخاص بك. هناك تُضبط إعادة توجيه المنفذ.",
            "आपके राउटर का सेटिंग्स पृष्ठ। पोर्ट फ़ॉरवर्डिंग वहीं सेट होती है।",
            "আপনার রাউটারের সেটিংস পৃষ্ঠা। সেখানেই পোর্ট ফরওয়ার্ডিং সেট করা হয়।",
            "آپ کے روٹر کا ترتیبات کا صفحہ۔ پورٹ فارورڈنگ وہیں ترتیب دی جاتی ہے۔",
            "路由器的设置页面。端口转发在此处配置。")
        Add("не определён", "not detected", "не визначено", "nicht erkannt", "non rilevato", "no detectado",
            "non détecté", "não detectado", "غير محدد", "पता नहीं चला", "শনাক্ত হয়নি", "شناخت نہیں ہوئی", "未检测到")
        Add("Открыть настройки роутера", "Open router settings", "Відкрити налаштування роутера", "Router-Einstellungen öffnen",
            "Apri impostazioni del router", "Abrir configuración del router", "Ouvrir les réglages du routeur", "Abrir configurações do roteador",
            "فتح إعدادات الموجّه", "राउटर सेटिंग्स खोलें", "রাউটার সেটিংস খুলুন", "روٹر ترتیبات کھولیں", "打开路由器设置")
        Add("Что сделать на роутере", "What to do on the router", "Що зробити на роутері", "Was am Router zu tun ist",
            "Cosa fare sul router", "Qué hacer en el router", "Que faire sur le routeur", "O que fazer no roteador",
            "ما يجب فعله في الموجّه", "राउटर पर क्या करें", "রাউটারে কী করবেন", "روٹر پر کیا کریں", "路由器操作步骤")
        Add("О безопасности", "About security", "Про безпеку", "Zur Sicherheit", "Informazioni sulla sicurezza",
            "Sobre seguridad", "À propos de la sécurité", "Sobre segurança", "حول الأمان", "सुरक्षा के बारे में",
            "নিরাপত্তা সম্পর্কে", "سلامتی کے بارے میں", "安全提示")
        Add("Подробная инструкция", "Detailed guide", "Докладна інструкція", "Ausführliche Anleitung", "Guida dettagliata",
            "Guía detallada", "Guide détaillé", "Guia detalhado", "دليل مفصل", "विस्तृत मार्गदर्शिका",
            "বিস্তারিত নির্দেশিকা", "تفصیلی رہنمائی", "详细指南")
        Add("Страница с вашими значениями и моделью роутера - откроется в браузере.",
            "A page with your values and router model - opens in the browser.",
            "Сторінка з вашими значеннями та моделлю роутера - відкриється в браузері.",
            "Eine Seite mit Ihren Werten und Ihrem Routermodell - öffnet sich im Browser.",
            "Una pagina con i tuoi valori e il modello del router: si apre nel browser.",
            "Una página con sus valores y modelo de router; se abre en el navegador.",
            "Une page avec vos valeurs et le modèle de votre routeur - s'ouvre dans le navigateur.",
            "Uma página com seus valores e modelo do roteador - abre no navegador.",
            "صفحة بقيمك وطراز الموجّه الخاص بك - تُفتح في المتصفح.",
            "आपके मानों और राउटर मॉडल वाला पृष्ठ - ब्राउज़र में खुलेगा।",
            "আপনার মান ও রাউটারের মডেলসহ একটি পৃষ্ঠা - ব্রাউজারে খুলবে।",
            "آپ کی قدروں اور روٹر ماڈل والا صفحہ - براؤزر میں کھلے گا۔",
            "包含您的参数和路由器型号的说明页面 - 将在浏览器中打开。")
        Add("Портал", "Portal", "Портал", "Portal", "Portale", "Portal", "Portail", "Portal", "البوابة", "पोर्टल", "পোর্টাল", "پورٹل", "门户")
        Add("Описание доступа из дома и из других сетей на сайте.",
            "Guide to access at home and from other networks on the website.",
            "Опис доступу з дому та з інших мереж на сайті.",
            "Beschreibung des Zugriffs zu Hause und aus anderen Netzen auf der Website.",
            "Descrizione dell'accesso da casa e da altre reti sul sito.",
            "Descripción del acceso desde casa y otras redes en el sitio web.",
            "Présentation de l'accès à la maison et depuis d'autres réseaux sur le site.",
            "Descrição do acesso em casa e de outras redes no site.",
            "وصف الوصول من المنزل ومن الشبكات الأخرى على الموقع.",
            "वेबसाइट पर घर और अन्य नेटवर्क से पहुँच का विवरण।",
            "ওয়েবসাইটে বাড়ি ও অন্যান্য নেটওয়ার্ক থেকে অ্যাক্সেসের বিবরণ।",
            "ویب سائٹ پر گھر اور دیگر نیٹ ورکس سے رسائی کی تفصیل۔",
            "网站上关于家庭网络和外部网络访问的说明。")
        Add("Открыть порт в брандмауэре", "Open port in the firewall", "Відкрити порт у брандмауері", "Port in der Firewall öffnen",
            "Apri porta nel firewall", "Abrir puerto en el firewall", "Ouvrir le port dans le pare-feu", "Abrir porta no firewall",
            "فتح المنفذ في جدار الحماية", "फ़ायरवॉल में पोर्ट खोलें", "ফায়ারওয়ালে পোর্ট খুলুন", "فائر وال میں پورٹ کھولیں", "在防火墙中开放端口")

        ' ---- 11-G3: page «Диски FileDO», D5 disk-options, D6 mounted-disk ----
        Add("Диски FileDO", "FileDO Disks", "Диски FileDO", "FileDO-Datenträger", "Dischi FileDO", "Discos FileDO",
            "Disques FileDO", "Discos FileDO", "أقراص FileDO", "FileDO डिस्क", "FileDO ডিস্ক", "FileDO ڈسکیں", "FileDO 磁盘")
        Add("Виртуальные диски FileDO (.fdd), которые телефон видит рядом с папками: подключить, открыть, закрыть, убрать, включить автозапуск.",
            "Virtual FileDO disks (.fdd) that the phone sees beside folders: attach, open, close, remove, enable autostart.",
            "Віртуальні диски FileDO (.fdd), які телефон бачить поруч із папками: підключити, відкрити, закрити, прибрати, увімкнути автозапуск.",
            "Virtuelle FileDO-Datenträger (.fdd), die das Telefon neben den Ordnern sieht: einbinden, öffnen, schließen, entfernen, Autostart einschalten.",
            "Dischi virtuali FileDO (.fdd) che il telefono vede accanto alle cartelle: collega, apri, chiudi, rimuovi, attiva avvio automatico.",
            "Discos virtuales FileDO (.fdd) que el teléfono ve junto a las carpetas: conectar, abrir, cerrar, quitar, activar inicio automático.",
            "Disques virtuels FileDO (.fdd) que le téléphone voit à côté des dossiers : connecter, ouvrir, fermer, retirer, activer le démarrage automatique.",
            "Discos virtuais FileDO (.fdd) que o celular vê ao lado das pastas: conectar, abrir, fechar, remover, ativar início automático.",
            "أقراص FileDO الافتراضية (.fdd) التي يراها الهاتف إلى جانب المجلدات: توصيل وفتح وإغلاق وإزالة وتشغيل تلقائي.",
            "वर्चुअल FileDO डिस्क (.fdd) जिन्हें फ़ोन फ़ोल्डरों के साथ देखता है: जोड़ें, खोलें, बंद करें, हटाएँ, ऑटोस्टार्ट चालू करें।",
            "ভার্চুয়াল FileDO ডিস্ক (.fdd) যা ফোন ফোল্ডারের পাশে দেখে: যুক্ত করুন, খুলুন, বন্ধ করুন, সরান, অটোস্টার্ট চালু করুন।",
            "ورچوئل FileDO ڈسکیں (.fdd) جنہیں فون فولڈرز کے ساتھ دیکھتا ہے: جوڑیں، کھولیں، بند کریں، ہٹائیں، آٹو اسٹارٹ آن کریں۔",
            "手机在文件夹旁看到的 FileDO 虚拟磁盘（.fdd）：连接、打开、关闭、移除及开启自动启动。")
        Add("диск", "disk", "диск", "Datenträger", "disco", "disco", "disque", "disco", "قرص", "डिस्क", "ডিস্ক", "ڈسک", "磁盘")
        Add("виртуальный диск", "virtual disk", "віртуальний диск", "virtueller Datenträger", "disco virtuale", "disco virtual",
            "disque virtuel", "disco virtual", "قرص افتراضي", "वर्चुअल डिस्क", "ভার্চুয়াল ডিস্ক", "ورچوئل ڈسک", "虚拟磁盘")
        Add("монтирование", "mounting", "монтування", "Einbinden", "montaggio", "montaje", "montage", "montagem",
            "توصيل", "माउंटिंग", "মাউন্টিং", "ماؤنٹنگ", "挂载")
        Add("буква диска", "drive letter", "літера диска", "Laufwerksbuchstabe", "lettera di unità", "letra de unidad",
            "lettre de lecteur", "letra da unidade", "حرف محرك الأقراص", "ड्राइव अक्षर", "ড্রাইভ অক্ষর", "ڈرائیو حرف", "盘符")
        Add("Подключите файл .fdd - телефон увидит его как отдельный ресурс рядом с папками.",
            "Attach a .fdd file - the phone will see it as a separate resource beside the folders.",
            "Підключіть файл .fdd - телефон побачить його як окремий ресурс поруч із папками.",
            "Binden Sie eine .fdd-Datei ein - das Telefon sieht sie als eigene Ressource neben den Ordnern.",
            "Collega un file .fdd: il telefono lo vedrà come risorsa separata accanto alle cartelle.",
            "Conecte un archivo .fdd: el teléfono lo verá como un recurso independiente junto a las carpetas.",
            "Connectez un fichier .fdd - le téléphone le verra comme une ressource distincte à côté des dossiers.",
            "Conecte um arquivo .fdd - o celular o verá como um recurso separado ao lado das pastas.",
            "قم بتوصيل ملف .fdd - سيراه الهاتف كمورد منفصل إلى جانب المجلدات.",
            "एक .fdd फ़ाइल जोड़ें - फ़ोन इसे फ़ोल्डरों के साथ अलग संसाधन के रूप में देखेगा।",
            "একটি .fdd ফাইল যুক্ত করুন - ফোন এটিকে ফোল্ডারের পাশে আলাদা রিসোর্স হিসেবে দেখবে।",
            "ایک .fdd فائل جوڑیں - فون اسے فولڈرز کے ساتھ الگ وسیلے کے طور پر دیکھے گا۔",
            "连接一个 .fdd 文件 - 手机会将其作为独立资源显示在文件夹旁边。")
        Add("Включить автозапуск..", "Enable autostart..", "Увімкнути автозапуск..", "Autostart einschalten..",
            "Attiva avvio automatico..", "Activar inicio automático..", "Activer le démarrage automatique..", "Ativar início automático..",
            "تشغيل البدء التلقائي..", "ऑटोस्टार्ट चालू करें..", "অটোস্টার্ট চালু করুন..", "آٹو اسٹارٹ آن کریں..", "启用自动启动..")
        Add("Отключить автозапуск", "Disable autostart", "Вимкнути автозапуск", "Autostart ausschalten",
            "Disattiva avvio automatico", "Desactivar inicio automático", "Désactiver le démarrage automatique", "Desativar início automático",
            "إيقاف البدء التلقائي", "ऑटोस्टार्ट बंद करें", "অটোস্টার্ট বন্ধ করুন", "آٹو اسٹارٹ بند کریں", "禁用自动启动")
        Add("Диски FileDO (.fdd) раздаются по SFTP рядом с папками. Телефон видит только открытый диск: у закрытого диска нет файлов.",
            "FileDO disks (.fdd) are shared over SFTP beside folders. The phone sees only an open disk: a closed disk has no files.",
            "Диски FileDO (.fdd) роздаються через SFTP поруч із папками. Телефон бачить лише відкритий диск: у закритого диска немає файлів.",
            "FileDO-Datenträger (.fdd) werden per SFTP neben Ordnern freigegeben. Das Telefon sieht nur einen geöffneten Datenträger: Ein geschlossener hat keine Dateien.",
            "I dischi FileDO (.fdd) sono condivisi via SFTP accanto alle cartelle. Il telefono vede solo un disco aperto: un disco chiuso non ha file.",
            "Los discos FileDO (.fdd) se comparten por SFTP junto a las carpetas. El teléfono solo ve un disco abierto: un disco cerrado no tiene archivos.",
            "Les disques FileDO (.fdd) sont partagés en SFTP à côté des dossiers. Le téléphone ne voit qu'un disque ouvert : un disque fermé n'a aucun fichier.",
            "Os discos FileDO (.fdd) são compartilhados por SFTP ao lado das pastas. O celular só vê um disco aberto: um disco fechado não tem arquivos.",
            "تُشارك أقراص FileDO (.fdd) عبر SFTP إلى جانب المجلدات. يرى الهاتف القرص المفتوح فقط: فالقرس المغلق بلا ملفات.",
            "FileDO डिस्क (.fdd) फ़ोल्डरों के साथ SFTP पर साझा होती हैं। फ़ोन केवल खुली डिस्क देखता है: बंद डिस्क में कोई फ़ाइल नहीं दिखती।",
            "FileDO ডিস্ক (.fdd) ফোল্ডারের পাশে SFTP-তে শেয়ার হয়। ফোন শুধু খোলা ডিস্ক দেখে: বন্ধ ডিস্কে কোনো ফাইল থাকে না।",
            "FileDO ڈسکیں (.fdd) فولڈرز کے ساتھ SFTP پر شیئر ہوتی ہیں۔ فون صرف کھلی ڈسک دیکھتا ہے: بند ڈسک میں کوئی فائل نہیں ہوتی۔",
            "FileDO 磁盘（.fdd）与文件夹一起通过 SFTP 共享。手机只能看到已打开的磁盘：已关闭的磁盘不显示任何文件。")
        Add("Как это работает", "How it works", "Як це працює", "So funktioniert es", "Come funziona", "Cómo funciona",
            "Comment cela fonctionne", "Como funciona", "كيف يعمل", "यह कैसे काम करता है", "এটি কীভাবে কাজ করে", "یہ کیسے کام کرتا ہے", "工作原理")
        Add("Менеджер дисков FileDO", "FileDO Disk Manager", "Менеджер дисків FileDO", "FileDO-Datenträgermanager",
            "Gestione dischi FileDO", "Administrador de discos FileDO", "Gestionnaire de disques FileDO", "Gerenciador de discos FileDO",
            "مدير أقراص FileDO", "FileDO डिस्क प्रबंधक", "FileDO ডিস্ক ম্যানেজার", "FileDO ڈسک منیجر", "FileDO 磁盘管理器")
        Add("Закрыть диск?", "Close the disk?", "Закрити диск?", "Datenträger schließen?", "Chiudere il disco?",
            "¿Cerrar el disco?", "Fermer le disque ?", "Fechar o disco?", "هل تريد إغلاق القرص؟", "डिस्क बंद करें?",
            "ডিস্ক বন্ধ করবেন?", "ڈسک بند کریں؟", "要关闭磁盘吗？")
        Add("Принудительно закрыть диск?", "Force-close the disk?", "Примусово закрити диск?", "Datenträger zwangsweise schließen?",
            "Forzare la chiusura del disco?", "¿Forzar el cierre del disco?", "Forcer la fermeture du disque ?", "Forçar o fechamento do disco?",
            "هل تريد إغلاق القرص قسرًا؟", "डिस्क को ज़बरदस्ती बंद करें?", "জোর করে ডিস্ক বন্ধ করবেন?", "ڈسک کو زبردستی بند کریں؟", "要强制关闭磁盘吗？")
        Add("Принудительно закрыть", "Force close", "Примусово закрити", "Zwangsweise schließen", "Forza chiusura",
            "Forzar cierre", "Forcer la fermeture", "Forçar fechamento", "إغلاق قسري", "ज़बरदस्ती बंद करें",
            "জোর করে বন্ধ করুন", "زبردستی بند کریں", "强制关闭")
        Add("Убрать диск из раздачи?", "Remove the disk from sharing?", "Прибрати диск із роздачі?", "Datenträger aus der Freigabe entfernen?",
            "Rimuovere il disco dalla condivisione?", "¿Quitar el disco del uso compartido?", "Retirer le disque du partage ?", "Remover o disco do compartilhamento?",
            "هل تريد إزالة القرص من المشاركة؟", "डिस्क को साझाकरण से हटाएँ?", "শেয়ারিং থেকে ডিস্ক সরাবেন?", "ڈسک کو شیئرنگ سے ہٹائیں؟", "要从共享中移除磁盘吗？")
        Add("Включить автозапуск диска?", "Enable disk autostart?", "Увімкнути автозапуск диска?", "Datenträger-Autostart einschalten?",
            "Attivare l'avvio automatico del disco?", "¿Activar el inicio automático del disco?", "Activer le démarrage automatique du disque ?", "Ativar o início automático do disco?",
            "هل تريد تشغيل البدء التلقائي للقرص؟", "डिस्क का ऑटोस्टार्ट चालू करें?", "ডিস্কের অটোস্টার্ট চালু করবেন?", "ڈسک کا آٹو اسٹارٹ آن کریں؟", "要启用磁盘自动启动吗？")
        Add("Отключить автозапуск диска?", "Disable disk autostart?", "Вимкнути автозапуск диска?", "Datenträger-Autostart ausschalten?",
            "Disattivare l'avvio automatico del disco?", "¿Desactivar el inicio automático del disco?", "Désactiver le démarrage automatique du disque ?", "Desativar o início automático do disco?",
            "هل تريد إيقاف البدء التلقائي للقرص؟", "डिस्क का ऑटोस्टार्ट बंद करें?", "ডিস্কের অটোস্টার্ট বন্ধ করবেন?", "ڈسک کا آٹو اسٹارٹ بند کریں؟", "要禁用磁盘自动启动吗？")
        Add("Отключить", "Disable", "Вимкнути", "Ausschalten", "Disattiva", "Desactivar", "Désactiver", "Desativar",
            "إيقاف", "बंद करें", "বন্ধ করুন", "بند کریں", "禁用")
        Add("Эта версия сервера не поддерживает автозапуск дисков.",
            "This server version does not support disk autostart.",
            "Ця версія сервера не підтримує автозапуск дисків.",
            "Diese Serverversion unterstützt keinen Datenträger-Autostart.",
            "Questa versione del server non supporta l'avvio automatico dei dischi.",
            "Esta versión del servidor no admite el inicio automático de discos.",
            "Cette version du serveur ne prend pas en charge le démarrage automatique des disques.",
            "Esta versão do servidor não suporta início automático de discos.",
            "إصدار الخادم هذا لا يدعم البدء التلقائي للأقراص.",
            "सर्वर का यह संस्करण डिस्क ऑटोस्टार्ट का समर्थन नहीं करता।",
            "সার্ভারের এই সংস্করণে ডিস্ক অটোস্টার্ট সমর্থিত নয়।",
            "سرور کا یہ ورژن ڈسک آٹو اسٹارٹ کی سہولت نہیں دیتا۔",
            "此服务器版本不支持磁盘自动启动。")
        Add("Автозапуск этого диска уже включён.",
            "Autostart for this disk is already enabled.",
            "Автозапуск цього диска вже ввімкнено.",
            "Der Autostart für diesen Datenträger ist bereits eingeschaltet.",
            "L'avvio automatico per questo disco è già attivo.",
            "El inicio automático de este disco ya está activado.",
            "Le démarrage automatique de ce disque est déjà activé.",
            "O início automático deste disco já está ativado.",
            "البدء التلقائي لهذا القرص مفعّل بالفعل.",
            "इस डिस्क का ऑटोस्टार्ट पहले से चालू है।",
            "এই ডিস্কের অটোস্টার্ট ইতিমধ্যেই চালু আছে।",
            "اس ڈسک کا آٹو اسٹارٹ پہلے ہی آن ہے۔",
            "此磁盘已启用自动启动。")
        Add("Автозапуск этого диска не включён.",
            "Autostart for this disk is not enabled.",
            "Автозапуск цього диска не ввімкнено.",
            "Der Autostart für diesen Datenträger ist nicht eingeschaltet.",
            "L'avvio automatico per questo disco non è attivo.",
            "El inicio automático de este disco no está activado.",
            "Le démarrage automatique de ce disque n'est pas activé.",
            "O início automático deste disco não está ativado.",
            "البدء التلقائي لهذا القرص غير مفعّل.",
            "इस डिस्क का ऑटोस्टार्ट चालू नहीं है।",
            "এই ডিস্কের অটোস্টার্ট চালু নয়।",
            "اس ڈسک کا آٹو اسٹارٹ آن نہیں ہے۔",
            "此磁盘未启用自动启动。")
        Add("Файл .fdd", ".fdd file", "Файл .fdd", ".fdd-Datei", "File .fdd", "Archivo .fdd", "Fichier .fdd", "Arquivo .fdd",
            "ملف .fdd", ".fdd फ़ाइल", ".fdd ফাইল", ChrW(&H200E) & ".fdd فائل", ".fdd 文件")
        Add("Смонтирован как", "Mounted as", "Змонтовано як", "Eingebunden als", "Montato come", "Montado como",
            "Monté en tant que", "Montado como", "مُوصَّل كـ", "माउंट किया गया", "মাউন্ট করা আছে", "ماؤنٹ کردہ", "挂载为")
        Add("Открытых файлов", "Open files", "Відкритих файлів", "Geöffnete Dateien", "File aperti", "Archivos abiertos",
            "Fichiers ouverts", "Arquivos abertos", "الملفات المفتوحة", "खुली फ़ाइलें", "খোলা ফাইল", "کھلی فائلیں", "打开的文件数")
        Add("Шифрование", "Encryption", "Шифрування", "Verschlüsselung", "Crittografia", "Cifrado", "Chiffrement", "Criptografia",
            "التشفير", "एन्क्रिप्शन", "এনক্রিপশন", "انکرپشن", "加密")
        Add("Сообщение диска", "Disk message", "Повідомлення диска", "Datenträgermeldung", "Messaggio del disco", "Mensaje del disco",
            "Message du disque", "Mensagem do disco", "رسالة القرص", "डिस्क संदेश", "ডিস্ক বার্তা", "ڈسک پیغام", "磁盘消息")
        Add("Диск открыт в FileDO", "Disk is open in FileDO", "Диск відкрито у FileDO", "Datenträger ist in FileDO geöffnet",
            "Il disco è aperto in FileDO", "El disco está abierto en FileDO", "Le disque est ouvert dans FileDO", "O disco está aberto no FileDO",
            "القرص مفتوح في FileDO", "डिस्क FileDO में खुली है", "ডিস্কটি FileDO-তে খোলা আছে", "ڈسک FileDO میں کھلی ہے", "磁盘已在 FileDO 中打开")
        Add("Сохраните изменения и закройте диск в FileDO - тогда его можно подключить здесь.",
            "Save your changes and close the disk in FileDO - then you can attach it here.",
            "Збережіть зміни й закрийте диск у FileDO - тоді його можна підключити тут.",
            "Speichern Sie Änderungen und schließen Sie den Datenträger in FileDO - dann lässt er sich hier einbinden.",
            "Salva le modifiche e chiudi il disco in FileDO: poi potrai collegarlo qui.",
            "Guarde los cambios y cierre el disco en FileDO; después podrá conectarlo aquí.",
            "Enregistrez vos modifications et fermez le disque dans FileDO - vous pourrez ensuite le connecter ici.",
            "Salve as alterações e feche o disco no FileDO - depois você poderá conectá-lo aqui.",
            "احفظ التغييرات وأغلق القرص في FileDO - عندها يمكنك توصيله هنا.",
            "बदलाव सहेजें और FileDO में डिस्क बंद करें - फिर आप इसे यहाँ जोड़ सकते हैं।",
            "পরিবর্তন সংরক্ষণ করে FileDO-তে ডিস্কটি বন্ধ করুন - তারপর এখানে যুক্ত করতে পারবেন।",
            "تبدیلیاں محفوظ کریں اور FileDO میں ڈسک بند کریں - پھر آپ اسے یہاں جوڑ سکتے ہیں۔",
            "请先在 FileDO 中保存更改并关闭磁盘，然后即可在此处连接。")
        Add("Открыть диск", "Open disk", "Відкрити диск", "Datenträger öffnen", "Apri disco", "Abrir disco",
            "Ouvrir le disque", "Abrir disco", "فتح القرص", "डिस्क खोलें", "ডিস্ক খুলুন", "ڈسک کھولیں", "打开磁盘")
        Add("Автозапуск диска", "Disk autostart", "Автозапуск диска", "Datenträger-Autostart", "Avvio automatico del disco",
            "Inicio automático del disco", "Démarrage automatique du disque", "Início automático do disco", "البدء التلقائي للقرص",
            "डिस्क ऑटोस्टार्ट", "ডিস্ক অটোস্টার্ট", "ڈسک آٹو اسٹارٹ", "磁盘自动启动")
        Add("Включить автозапуск", "Enable autostart", "Увімкнути автозапуск", "Autostart einschalten",
            "Attiva avvio automatico", "Activar inicio automático", "Activer le démarrage automatique", "Ativar início automático",
            "تشغيل البدء التلقائي", "ऑटोस्टार्ट चालू करें", "অটোস্টার্ট চালু করুন", "آٹو اسٹارٹ آن کریں", "启用自动启动")
        Add("Файл виртуального диска FileDO.", "FileDO virtual disk file.", "Файл віртуального диска FileDO.", "Datei des virtuellen FileDO-Datenträgers.",
            "File del disco virtuale FileDO.", "Archivo de disco virtual FileDO.", "Fichier de disque virtuel FileDO.", "Arquivo de disco virtual FileDO.",
            "ملف قرص FileDO الافتراضي.", "FileDO वर्चुअल डिस्क फ़ाइल।", "FileDO ভার্চুয়াল ডিস্ক ফাইল।", "FileDO ورچوئل ڈسک فائل۔", "FileDO 虚拟磁盘文件。")
        Add("Как диск называется в приложении на телефоне. Пусто = имя файла.",
            "How the disk is named in the phone app. Empty = file name.",
            "Як диск називається в застосунку на телефоні. Порожньо = ім'я файлу.",
            "Wie der Datenträger in der Telefon-App heißt. Leer = Dateiname.",
            "Come si chiama il disco nell'app del telefono. Vuoto = nome del file.",
            "Cómo se llama el disco en la aplicación del teléfono. Vacío = nombre del archivo.",
            "Nom du disque dans l'application du téléphone. Vide = nom du fichier.",
            "Como o disco aparece no aplicativo do celular. Vazio = nome do arquivo.",
            "كيف يظهر اسم القرص في تطبيق الهاتف. فارغ = اسم الملف.",
            "फ़ोन ऐप में डिस्क का नाम। खाली = फ़ाइल का नाम।",
            "ফোনের অ্যাপে ডিস্কের নাম। খালি = ফাইলের নাম।",
            "فون ایپ میں ڈسک کا نام۔ خالی = فائل کا نام۔",
            "磁盘在手机应用中的显示名称。留空 = 使用文件名。")
        Add("Телефон сможет только смотреть файлы диска, не менять их.",
            "The phone can only view files on the disk, not change them.",
            "Телефон зможе лише переглядати файли диска, без змін.",
            "Das Telefon kann die Dateien auf dem Datenträger nur ansehen, nicht ändern.",
            "Il telefono potrà solo vedere i file del disco, senza modificarli.",
            "El teléfono solo podrá ver los archivos del disco, sin cambiarlos.",
            "Le téléphone pourra uniquement consulter les fichiers du disque, sans les modifier.",
            "O celular poderá apenas ver os arquivos do disco, sem alterá-los.",
            "سيتمكن الهاتف من عرض ملفات القرص فقط من دون تعديلها.",
            "फ़ोन डिस्क की फ़ाइलें केवल देख सकेगा, बदल नहीं सकेगा।",
            "ফোন শুধু ডিস্কের ফাইল দেখতে পারবে, পরিবর্তন করতে পারবে না।",
            "فون صرف ڈسک کی فائلیں دیکھ سکے گا، تبدیل نہیں کر سکے گا۔",
            "手机只能查看磁盘上的文件，无法更改它们。")
        Add("Диск сразу откроется, и телефон увидит его файлы. Без этого диск попадёт в список закрытым.",
            "The disk opens at once and the phone sees its files. Without this, the disk is added closed.",
            "Диск одразу відкриється, і телефон побачить його файли. Без цього диск потрапить до списку закритим.",
            "Der Datenträger wird sofort geöffnet und das Telefon sieht seine Dateien. Sonst erscheint er geschlossen in der Liste.",
            "Il disco si apre subito e il telefono ne vede i file. Senza questa opzione il disco entra nell'elenco chiuso.",
            "El disco se abrirá de inmediato y el teléfono verá sus archivos. Sin esto, el disco aparecerá cerrado en la lista.",
            "Le disque s'ouvre aussitôt et le téléphone voit ses fichiers. Sinon, le disque est ajouté fermé à la liste.",
            "O disco abre na hora e o celular vê os arquivos dele. Sem isso, o disco entra na lista fechado.",
            "سيُفتح القرص فورًا ويرى الهاتف ملفاته. ومن دون ذلك يُضاف القرص مغلقًا في القائمة.",
            "डिस्क तुरंत खुल जाएगी और फ़ोन इसकी फ़ाइलें देख सकेगा। इसके बिना डिस्क बंद अवस्था में सूची में जुड़ेगी।",
            "ডিস্কটি সাথে সাথে খুলবে এবং ফোন এর ফাইল দেখবে। এটি ছাড়া ডিস্কটি বন্ধ অবস্থায় তালিকায় যোগ হবে।",
            "ڈسک فوراً کھل جائے گی اور فون اس کی فائلیں دیکھ سکے گا۔ اس کے بغیر ڈسک بند حالت میں فہرست میں شامل ہوگی۔",
            "磁盘会立即打开，手机随即可以看到其中的文件。不勾选时磁盘将以关闭状态加入列表。")
        Add("Нужен только для зашифрованного диска. Пароль не сохраняется; исключение - включённый автозапуск: тогда он хранится в защищённом хранилище Windows на этом ПК.",
            "Only needed for an encrypted disk. The password is not saved; exception - when autostart is enabled, it is stored in Windows protected storage on this PC.",
            "Потрібен лише для зашифрованого диска. Пароль не зберігається; виняток - увімкнений автозапуск: тоді він зберігається в захищеному сховищі Windows на цьому ПК.",
            "Nur für einen verschlüsselten Datenträger nötig. Das Kennwort wird nicht gespeichert; Ausnahme: bei eingeschaltetem Autostart liegt es im geschützten Windows-Speicher dieses PCs.",
            "Serve solo per un disco crittografato. La password non viene salvata; eccezione: con l'avvio automatico attivo viene salvata nell'archivio protetto di Windows su questo PC.",
            "Solo se necesita para un disco cifrado. La contraseña no se guarda; excepción: con el inicio automático activo se guarda en el almacén protegido de Windows de este PC.",
            "Nécessaire uniquement pour un disque chiffré. Le mot de passe n'est pas conservé ; exception : si le démarrage automatique est activé, il est stocké dans le coffre protégé Windows de ce PC.",
            "Necessário apenas para um disco criptografado. A senha não é salva; exceção: com o início automático ativado, ela fica no armazenamento protegido do Windows neste PC.",
            "مطلوب للقرص المشفّر فقط. لا تُحفظ كلمة المرور؛ والاستثناء هو تفعيل البدء التلقائي، فعندها تُحفظ في التخزين المحمي لنظام Windows على هذا الكمبيوتر.",
            "केवल एन्क्रिप्ट की गई डिस्क के लिए आवश्यक। पासवर्ड सहेजा नहीं जाता; अपवाद - ऑटोस्टार्ट चालू होने पर यह इस PC के Windows सुरक्षित संग्रहण में रखा जाता है।",
            "শুধু এনক্রিপ্ট করা ডিস্কের জন্য দরকার। পাসওয়ার্ড সংরক্ষণ করা হয় না; ব্যতিক্রম - অটোস্টার্ট চালু থাকলে এটি এই PC-র Windows সুরক্ষিত স্টোরেজে রাখা হয়।",
            "صرف انکرپٹڈ ڈسک کے لیے درکار ہے۔ پاس ورڈ محفوظ نہیں ہوتا؛ استثنا یہ ہے کہ آٹو اسٹارٹ آن ہونے پر یہ اس PC کے Windows محفوظ اسٹوریج میں رکھا جاتا ہے۔",
            "仅加密磁盘需要。密码不会被保存；例外情况是开启自动启动时，密码将保存在本机 Windows 受保护存储中。")
        Add("Буква нужна, чтобы открыть диск и в Проводнике этого ПК. Она действует только в текущем сеансе Windows.",
            "A drive letter lets you open the disk in Explorer on this PC too. It lasts only for the current Windows session.",
            "Літера потрібна, щоб відкривати диск і в Провіднику цього ПК. Вона діє лише в поточному сеансі Windows.",
            "Ein Buchstabe öffnet den Datenträger auch im Explorer dieses PCs. Er gilt nur in der aktuellen Windows-Sitzung.",
            "La lettera serve per aprire il disco anche in Esplora file su questo PC. Vale solo nella sessione corrente di Windows.",
            "La letra sirve para abrir el disco también en el Explorador de este PC. Solo dura la sesión actual de Windows.",
            "Une lettre permet d'ouvrir aussi le disque dans l'Explorateur de ce PC. Elle ne vaut que pour la session Windows en cours.",
            "A letra serve para abrir o disco também no Explorador deste PC. Ela vale apenas na sessão atual do Windows.",
            "يلزم حرف المحرك لفتح القرص أيضًا في مستكشف الملفات على هذا الكمبيوتر. ويسري في جلسة Windows الحالية فقط.",
            "इस PC के एक्सप्लोरर में भी डिस्क खोलने के लिए अक्षर चाहिए। यह केवल वर्तमान Windows सत्र में मान्य रहता है।",
            "এই PC-র এক্সপ্লোরারেও ডিস্ক খুলতে একটি অক্ষর দরকার। এটি শুধু বর্তমান Windows সেশনে কাজ করে।",
            "اس PC کے ایکسپلورر میں بھی ڈسک کھولنے کے لیے حرف درکار ہوتا ہے۔ یہ صرف موجودہ Windows سیشن میں کارآمد رہتا ہے۔",
            "分配盘符后也可在本机资源管理器中打开该磁盘。盘符仅在当前 Windows 会话中有效。")
        Add("Если диск открыт в FileDO", "If the disk is open in FileDO", "Якщо диск відкрито у FileDO", "Wenn der Datenträger in FileDO offen ist",
            "Se il disco è aperto in FileDO", "Si el disco está abierto en FileDO", "Si le disque est ouvert dans FileDO", "Se o disco estiver aberto no FileDO",
            "إذا كان القرص مفتوحًا في FileDO", "यदि डिस्क FileDO में खुली है", "ডিস্কটি FileDO-তে খোলা থাকলে", "اگر ڈسک FileDO میں کھلی ہو", "如果磁盘已在 FileDO 中打开")
        Add("Диск не открылся", "The disk did not open", "Диск не відкрився", "Datenträger konnte nicht geöffnet werden",
            "Il disco non si è aperto", "El disco no se abrió", "Le disque ne s'est pas ouvert", "O disco não abriu",
            "لم يُفتح القرص", "डिस्क नहीं खुली", "ডিস্ক খোলেনি", "ڈسک نہیں کھلی", "磁盘未打开")
        Add("Смонтированный диск", "Mounted disk", "Змонтований диск", "Eingebundener Datenträger", "Disco montato",
            "Disco montado", "Disque monté", "Disco montado", "قرص موصَّل", "माउंट की गई डिस्क", "মাউন্ট করা ডিস্ক", "ماؤنٹ شدہ ڈسک", "已挂载的磁盘")
        Add("Выберите диск, который уже смонтирован в Windows, например .fdd, открытый в FileDO. Его корень добавится в список папок.",
            "Choose a drive already mounted in Windows, for example a .fdd opened in FileDO. Its root will be added to the folder list.",
            "Виберіть диск, уже змонтований у Windows, наприклад .fdd, відкритий у FileDO. Його корінь додасться до списку папок.",
            "Wählen Sie ein bereits in Windows eingebundenes Laufwerk, z. B. eine in FileDO geöffnete .fdd-Datei. Sein Stammverzeichnis wird der Ordnerliste hinzugefügt.",
            "Scegli un'unità già montata in Windows, ad esempio un .fdd aperto in FileDO. La sua radice verrà aggiunta all'elenco delle cartelle.",
            "Elija una unidad ya montada en Windows, por ejemplo un .fdd abierto en FileDO. Su raíz se añadirá a la lista de carpetas.",
            "Choisissez un lecteur déjà monté dans Windows, par exemple un .fdd ouvert dans FileDO. Sa racine sera ajoutée à la liste des dossiers.",
            "Escolha uma unidade já montada no Windows, por exemplo um .fdd aberto no FileDO. A raiz dela será adicionada à lista de pastas.",
            "اختر محرك أقراص موصَّلًا بالفعل في Windows، مثل .fdd مفتوح في FileDO. سيُضاف جذره إلى قائمة المجلدات.",
            "Windows में पहले से माउंट की गई ड्राइव चुनें, जैसे FileDO में खुली .fdd। इसका रूट फ़ोल्डर सूची में जुड़ जाएगा।",
            "Windows-এ আগে থেকেই মাউন্ট করা একটি ড্রাইভ বেছে নিন, যেমন FileDO-তে খোলা .fdd। এর রুট ফোল্ডার তালিকায় যোগ হবে।",
            "Windows میں پہلے سے ماؤنٹ شدہ ڈرائیو منتخب کریں، مثلاً FileDO میں کھلی .fdd۔ اس کی روٹ فولڈرز کی فہرست میں شامل ہو جائے گی۔",
            "选择一个已在 Windows 中挂载的驱动器，例如已在 FileDO 中打开的 .fdd。其根目录将添加到文件夹列表中。")
        Add("Метка тома", "Volume label", "Мітка тому", "Volumebezeichnung", "Etichetta volume", "Etiqueta de volumen",
            "Nom de volume", "Rótulo do volume", "تسمية وحدة التخزين", "वॉल्यूम लेबल", "ভলিউম লেবেল", "والیوم لیبل", "卷标")
        Add("Нет готовых дисков.", "No ready drives.", "Немає готових дисків.", "Keine bereiten Laufwerke.",
            "Nessuna unità pronta.", "No hay unidades listas.", "Aucun lecteur prêt.", "Nenhuma unidade pronta.",
            "لا توجد محركات أقراص جاهزة.", "कोई तैयार ड्राइव नहीं है।", "কোনো প্রস্তুত ড্রাইভ নেই।", "کوئی تیار ڈرائیو نہیں ہے۔", "没有就绪的驱动器。")
        Add("Укажите файл .fdd.", "Choose a .fdd file.", "Укажіть файл .fdd.", "Geben Sie eine .fdd-Datei an.",
            "Indica un file .fdd.", "Indique un archivo .fdd.", "Indiquez un fichier .fdd.", "Informe um arquivo .fdd.",
            "حدد ملف .fdd.", "एक .fdd फ़ाइल बताएँ।", "একটি .fdd ফাইল দিন।", "ایک .fdd فائل بتائیں۔", "请指定 .fdd 文件。")

        ' ---- 11-H: access preflight D1 titles ----
        Add("Доступ службы к папкам", "Service access to folders", "Доступ служби до папок", "Dienstzugriff auf Ordner",
            "Accesso del servizio alle cartelle", "Acceso del servicio a las carpetas", "Accès du service aux dossiers",
            "Acesso do serviço às pastas", "وصول الخدمة إلى المجلدات", "फ़ोल्डरों तक सेवा की पहुँच", "ফোল্ডারে পরিষেবার অ্যাক্সেস",
            "فولڈرز تک سروس کی رسائی", "服务的文件夹访问权限")
        Add("Доступ службы к подпапкам", "Service access to subfolders", "Доступ служби до підпапок", "Dienstzugriff auf Unterordner",
            "Accesso del servizio alle sottocartelle", "Acceso del servicio a las subcarpetas", "Accès du service aux sous-dossiers",
            "Acesso do serviço às subpastas", "وصول الخدمة إلى المجلدات الفرعية", "उपफ़ोल्डरों तक सेवा की पहुँच", "সাবফোল্ডারে পরিষেবার অ্যাক্সেস",
            "ذیلی فولڈرز تک سروس کی رسائی", "服务的子文件夹访问权限")
        Add("Снять PIN", "Remove PIN", "Зняти PIN", "PIN entfernen", "Rimuovi PIN", "Quitar PIN",
            "Supprimer le PIN", "Remover PIN", "إزالة PIN", "PIN हटाएँ", "PIN সরান", "PIN ہٹائیں", "移除 PIN")

        ' ---- FMSWIN-1317: personal offered folders (P10a) ----
        Add("Эту папку нельзя открыть: она хранит ключи и настройки программы.",
            "This folder cannot be opened: it stores the program's keys and settings.",
            "Цю папку не можна відкрити: вона зберігає ключі й налаштування програми.",
            "Dieser Ordner kann nicht geöffnet werden: Er speichert Schlüssel und Einstellungen des Programms.",
            "Questa cartella non può essere aperta: contiene chiavi e impostazioni del programma.",
            "No se puede abrir esta carpeta: guarda las claves y los ajustes del programa.",
            "Ce dossier ne peut pas être ouvert : il stocke les clés et les paramètres du programme.",
            "Esta pasta não pode ser aberta: ela guarda as chaves e configurações do programa.",
            "لا يمكن فتح هذا المجلد: فهو يحفظ مفاتيح البرنامج وإعداداته.",
            "यह फ़ोल्डर खोला नहीं जा सकता: इसमें प्रोग्राम की कुंजियाँ और सेटिंग्स रखी हैं।",
            "এই ফোল্ডারটি খোলা যাবে না: এতে প্রোগ্রামের কী ও সেটিংস থাকে।",
            "یہ فولڈر کھولا نہیں جا سکتا: اس میں پروگرام کی کلیدیں اور ترتیبات محفوظ ہیں۔",
            "无法打开此文件夹：它保存着程序的密钥和设置。")
        Add("Не удалось прочитать путь. Выберите другую папку.",
            "Could not read this path. Choose another folder.",
            "Не вдалося прочитати шлях. Виберіть іншу папку.",
            "Der Pfad konnte nicht gelesen werden. Wählen Sie einen anderen Ordner.",
            "Impossibile leggere il percorso. Scegli un'altra cartella.",
            "No se pudo leer la ruta. Elija otra carpeta.",
            "Impossible de lire ce chemin. Choisissez un autre dossier.",
            "Não foi possível ler este caminho. Escolha outra pasta.",
            "تعذرت قراءة المسار. اختر مجلداً آخر.",
            "यह पथ पढ़ा नहीं जा सका। कोई दूसरा फ़ोल्डर चुनें।",
            "এই পথটি পড়া যায়নি। অন্য একটি ফোল্ডার বেছে নিন।",
            "یہ راستہ پڑھا نہیں جا سکا۔ کوئی دوسرا فولڈر منتخب کریں۔",
            "无法读取此路径。请选择其他文件夹。")
        Add("Все подключённые диски уже есть в списке.",
            "All connected drives are already in the list.",
            "Усі під'єднані диски вже є у списку.",
            "Alle verbundenen Laufwerke sind bereits in der Liste.",
            "Tutte le unità collegate sono già nell'elenco.",
            "Todas las unidades conectadas ya están en la lista.",
            "Tous les lecteurs connectés sont déjà dans la liste.",
            "Todas as unidades conectadas já estão na lista.",
            "جميع الأقراص المتصلة موجودة بالفعل في القائمة.",
            "सभी जुड़े हुए ड्राइव पहले से सूची में हैं।",
            "সব সংযুক্ত ড্রাইভ ইতিমধ্যেই তালিকায় আছে।",
            "تمام منسلک ڈرائیوز پہلے ہی فہرست میں موجود ہیں۔",
            "所有已连接的驱动器都已在列表中。")
        Add("Диск",
            "Drive",
            "Диск",
            "Laufwerk",
            "Unità",
            "Unidad",
            "Lecteur",
            "Unidade",
            "قرص",
            "ड्राइव",
            "ড্রাইভ",
            "ڈرائیو",
            "驱动器")
        Add("Новое имя",
            "New name",
            "Нова назва",
            "Neuer Name",
            "Nuovo nome",
            "Nombre nuevo",
            "Nouveau nom",
            "Novo nome",
            "اسم جديد",
            "नया नाम",
            "নতুন নাম",
            "نیا نام",
            "新名称")
        Add("Имя, которое увидят ваши связанные устройства. Пусто = имя папки или диска.",
            "The name your linked devices will see. Empty = folder or drive name.",
            "Назва, яку побачать ваші пов'язані пристрої. Порожньо = назва папки або диска.",
            "Der Name, den Ihre verknüpften Geräte sehen. Leer = Ordner- oder Laufwerksname.",
            "Il nome che vedranno i tuoi dispositivi collegati. Vuoto = nome della cartella o dell'unità.",
            "El nombre que verán tus dispositivos vinculados. Vacío = nombre de la carpeta o unidad.",
            "Le nom que verront vos appareils associés. Vide = nom du dossier ou du lecteur.",
            "O nome que seus dispositivos vinculados verão. Vazio = nome da pasta ou unidade.",
            "الاسم الذي ستراه أجهزتك المرتبطة. فارغ = اسم المجلد أو القرص.",
            "वह नाम जो आपके लिंक किए गए डिवाइस देखेंगे। खाली = फ़ोल्डर या ड्राइव का नाम।",
            "যে নামটি আপনার লিঙ্ক করা ডিভাইসগুলো দেখবে। খালি = ফোল্ডার বা ড্রাইভের নাম।",
            "وہ نام جو آپ کے منسلک آلات دیکھیں گے۔ خالی = فولڈر یا ڈرائیو کا نام۔",
            "已关联设备将看到的名称。留空 = 文件夹或驱动器名称。")
    End Sub
End Class
