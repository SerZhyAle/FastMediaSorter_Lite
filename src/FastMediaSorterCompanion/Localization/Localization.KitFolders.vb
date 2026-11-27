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
        Add("Подпапки: {0}. Подпапки как элементы: {1}. Скрытые файлы: {2}. Все файлы: {3}.",
            "Subfolders: {0}. Subfolders as items: {1}. Hidden files: {2}. All files: {3}.",
            "Підпапки: {0}. Підпапки як елементи: {1}. Приховані файли: {2}. Усі файли: {3}.",
            "Unterordner: {0}. Unterordner als Elemente: {1}. Versteckte Dateien: {2}. Alle Dateien: {3}.",
            "Sottocartelle: {0}. Sottocartelle come elementi: {1}. File nascosti: {2}. Tutti i file: {3}.",
            "Subcarpetas: {0}. Subcarpetas como elementos: {1}. Archivos ocultos: {2}. Todos los archivos: {3}.",
            "Sous-dossiers : {0}. Sous-dossiers comme éléments : {1}. Fichiers cachés : {2}. Tous les fichiers : {3}.",
            "Subpastas: {0}. Subpastas como itens: {1}. Arquivos ocultos: {2}. Todos os arquivos: {3}.",
            "المجلدات الفرعية: {0}. المجلدات الفرعية كعناصر: {1}. الملفات المخفية: {2}. جميع الملفات: {3}.",
            "सबफ़ोल्डर: {0}. सबफ़ोल्डर आइटम के रूप में: {1}. छिपी फ़ाइलें: {2}. सभी फ़ाइलें: {3}.",
            "সাবফোল্ডার: {0}. সাবফোল্ডার আইটেম হিসেবে: {1}. লুকানো ফাইল: {2}. সব ফাইল: {3}.",
            "ذیلی فولڈر: {0}. ذیلی فولڈر بطور آئٹم: {1}. چھپی فائلیں: {2}. تمام فائلیں: {3}.",
            "子文件夹: {0}。子文件夹作为项目: {1}。隐藏文件: {2}。所有文件: {3}。")
        ' The two values of the scan sentence, lower case inside it.
        Add("да", "yes", "так", "ja", "sì", "sí", "oui", "sim", "نعم", "हाँ", "হ্যাঁ", "ہاں", "是")
        Add("нет", "no", "ні", "nein", "no", "no", "non", "não", "لا", "नहीं", "না", "نہیں", "否")
        ' Part 11-E1: the phone-code intake sentences with the viewer's name as {0} (PhoneIntakeText; finding F-11 - the
        ' old keys spell the name; they stay for the old intake form until part 11-E2).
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
    End Sub
End Class
