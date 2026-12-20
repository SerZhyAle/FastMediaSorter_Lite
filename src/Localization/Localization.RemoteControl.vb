#If Not NETFRAMEWORK Then
Option Strict On

Partial Public NotInheritable Class Localization
    Private Shared Sub AddRemoteControlStrings()
        Add("Принимать команды с моих других устройств", "Listen to commands from my other devices", "Приймати команди з моїх інших пристроїв", "Befehle von meinen anderen Geräten empfangen",
            "Ricevi comandi dagli altri miei dispositivi", "Recibir comandos de mis otros dispositivos", "Recevoir les commandes de mes autres appareils", "Receber comandos dos meus outros dispositivos",
            "استقبال الأوامر من أجهزتي الأخرى", "मेरे अन्य डिवाइसों से कमांड स्वीकार करें", "আমার অন্য ডিভাইস থেকে কমান্ড গ্রহণ করুন", "میرے دوسرے آلات سے کمانڈز وصول کریں", "接收来自我其他设备的命令")
        Add("Спрашивать каждый раз", "Ask each time", "Запитувати щоразу", "Jedes Mal fragen",
            "Chiedi ogni volta", "Preguntar siempre", "Demander à chaque fois", "Perguntar sempre",
            "السؤال في كل مرة", "हर बार पूछें", "প্রতিবার জিজ্ঞাসা করুন", "ہر بار پوچھیں", "每次询问")
        Add("Разрешать всегда", "Always allow", "Завжди дозволяти", "Immer erlauben",
            "Consenti sempre", "Permitir siempre", "Toujours autoriser", "Permitir sempre",
            "السماح دائمًا", "हमेशा अनुमति दें", "সর্বদা অনুমতি দিন", "ہمیشہ اجازت دیں", "始终允许")
        Add("Разрешить", "Allow", "Дозволити", "Erlauben",
            "Consenti", "Permitir", "Autoriser", "Permitir",
            "سماح", "अनुमति दें", "অনুমতি দিন", "اجازت دیں", "允许")
        Add("неизвестное устройство", "unknown device", "невідомий пристрій", "unbekanntes Gerät",
            "dispositivo sconosciuto", "dispositivo desconocido", "appareil inconnu", "dispositivo desconhecido",
            "جهاز غير معروف", "अज्ञात डिवाइस", "অজানা ডিভাইস", "نامعلوم آلہ", "未知设备")
        Add("список команд", "list commands", "список команд", "Befehle auflisten",
            "elencare i comandi", "mostrar los comandos", "lister les commandes", "listar comandos",
            "عرض قائمة الأوامر", "कमांड की सूची दिखाएँ", "কমান্ডের তালিকা দেখান", "کمانڈز کی فہرست دکھائیں", "列出命令")
        Add("версия программы", "show the app version", "версія програми", "Programmversion anzeigen",
            "mostrare la versione dell’app", "mostrar la versión de la aplicación", "afficher la version de l’application", "mostrar a versão do aplicativo",
            "عرض إصدار التطبيق", "ऐप का संस्करण दिखाएँ", "অ্যাপের সংস্করণ দেখান", "ایپ کا ورژن دکھائیں", "显示应用版本")
        Add("состояние программы", "show the app status", "стан програми", "Programmstatus anzeigen",
            "mostrare lo stato dell’app", "mostrar el estado de la aplicación", "afficher l’état de l’application", "mostrar o status do aplicativo",
            "عرض حالة التطبيق", "ऐप की स्थिति दिखाएँ", "অ্যাপের অবস্থা দেখান", "ایپ کی حالت دکھائیں", "显示应用状态")
        Add("показать окно", "show the window", "показати вікно", "Fenster anzeigen",
            "mostrare la finestra", "mostrar la ventana", "afficher la fenêtre", "mostrar a janela",
            "عرض النافذة", "विंडो दिखाएँ", "উইন্ডো দেখান", "ونڈو دکھائیں", "显示窗口")
        Add("закрыть программу", "close the app", "закрити програму", "Programm schließen",
            "chiudere l’app", "cerrar la aplicación", "fermer l’application", "fechar o aplicativo",
            "إغلاق التطبيق", "ऐप बंद करें", "অ্যাপ বন্ধ করুন", "ایپ بند کریں", "关闭应用")
        Add("открыть окно трансляций", "open the broadcast window", "відкрити вікно трансляцій", "Übertragungsfenster öffnen",
            "aprire la finestra delle trasmissioni", "abrir la ventana de emisiones", "ouvrir la fenêtre de diffusion", "abrir a janela de transmissões",
            "فتح نافذة البث", "प्रसारण विंडो खोलें", "সম্প্রচারের উইন্ডো খুলুন", "نشریات کی ونڈو کھولیں", "打开广播窗口")
        Add("открыть окно расписания", "open the schedule window", "відкрити вікно розкладу", "Zeitplanfenster öffnen",
            "aprire la finestra della pianificazione", "abrir la ventana de programación", "ouvrir la fenêtre de planification", "abrir a janela de agendamento",
            "فتح نافذة الجدول", "शेड्यूल विंडो खोलें", "সময়সূচী উইন্ডো খুলুন", "شیڈول ونڈو کھولیں", "打开计划窗口")
        ' FMSWIN-0747: the person's own list of commands names a setup verb typed on this computer.
        Add("настройка: команды от других программ",
            "setting: commands from other programs",
            "налаштування: команди від інших програм",
            "Einstellung: Befehle von anderen Programmen",
            "impostazione: comandi da altri programmi",
            "ajuste: comandos de otros programas",
            "réglage : commandes d'autres programmes",
            "configuração: comandos de outros programas",
            "إعداد: أوامر من البرامج الأخرى",
            "सेटिंग: अन्य प्रोग्रामों से कमांड",
            "সেটিং: অন্য প্রোগ্রাম থেকে কমান্ড",
            "ترتیب: دوسرے پروگراموں سے کمانڈز",
            "设置：来自其他程序的命令")
        Add("настройка: команды с других устройств",
            "setting: commands from other devices",
            "налаштування: команди з інших пристроїв",
            "Einstellung: Befehle von anderen Geräten",
            "impostazione: comandi da altri dispositivi",
            "ajuste: comandos de otros dispositivos",
            "réglage : commandes d'autres appareils",
            "configuração: comandos de outros dispositivos",
            "إعداد: أوامر من الأجهزة الأخرى",
            "सेटिंग: अन्य डिवाइसों से कमांड",
            "সেটিং: অন্য ডিভাইস থেকে কমান্ড",
            "ترتیب: دوسرے آلات سے کمانڈز",
            "设置：来自其他设备的命令")
        Add("разрешение для устройства",
            "permission for a device",
            "дозвіл для пристрою",
            "Berechtigung für ein Gerät",
            "autorizzazione per un dispositivo",
            "permiso para un dispositivo",
            "autorisation pour un appareil",
            "permissão para um dispositivo",
            "إذن لجهاز",
            "डिवाइस के लिए अनुमति",
            "ডিভাইসের জন্য অনুমতি",
            "آلے کے لیے اجازت",
            "设备权限")
        Add("отзыв разрешений устройства",
            "a device's permissions taken back",
            "відкликання дозволів пристрою",
            "Berechtigungen eines Geräts widerrufen",
            "revoca delle autorizzazioni di un dispositivo",
            "revocación de los permisos de un dispositivo",
            "révocation des autorisations d'un appareil",
            "revogação das permissões de um dispositivo",
            "إلغاء أذونات جهاز",
            "डिवाइस की अनुमतियाँ वापस लेना",
            "ডিভাইসের অনুমতি প্রত্যাহার",
            "آلے کی اجازتیں واپس لینا",
            "撤销设备权限")
        ' FMSWIN-0754: local setup verb for receiving tickets from the phone.
        Add("настройка: приём тикетов с телефона",
            "setting: receive tickets from phone",
            "налаштування: приймання тікетів із телефона",
            "Einstellung: Tickets vom Telefon empfangen",
            "impostazione: ricezione ticket dal telefono",
            "ajuste: recibir tickets del teléfono",
            "réglage : réception des tickets du téléphone",
            "configuração: receber tickets do telefone",
            "إعداد: استلام التذاكر من الهاتف",
            "सेटिंग: फ़ोन से टिकट प्राप्त करना",
            "সেটিং: ফোন থেকে টিকিট গ্রহণ",
            "ترتیب: فون سے ٹکٹ وصول کرنا",
            "设置：接收手机工单")
        Add("проверка разрешения на чтение", "check reading permission", "перевірка дозволу на читання", "Leseberechtigung prüfen",
            "controllare il permesso di lettura", "comprobar el permiso de lectura", "vérifier l’autorisation de lecture", "verificar a permissão de leitura",
            "التحقق من إذن القراءة", "पढ़ने की अनुमति जाँचें", "পড়ার অনুমতি যাচাই করুন", "پڑھنے کی اجازت چیک کریں", "检查读取权限")
        Add("проверка подтверждения", "check confirmation", "перевірка підтвердження", "Bestätigung prüfen",
            "verificare la conferma", "comprobar la confirmación", "vérifier la confirmation", "verificar a confirmação",
            "التحقق من التأكيد", "पुष्टि की जाँच करें", "নিশ্চিতকরণ যাচাই করুন", "تصدیق چیک کریں", "检查确认")
        Add("Безопасные команды", "Safe commands", "Безпечні команди", "Sichere Befehle",
            "Comandi sicuri", "Comandos seguros", "Commandes sûres", "Comandos seguros",
            "أوامر آمنة", "सुरक्षित कमांड", "নিরাপদ কমান্ড", "محفوظ کمانڈز", "安全命令")
        Add("Другие ваши устройства",
            "Your other devices",
            "Інші ваші пристрої",
            "Ihre anderen Geräte",
            "I tuoi altri dispositivi",
            "Tus otros dispositivos",
            "Vos autres appareils",
            "Seus outros dispositivos",
            "أجهزتك الأخرى",
            "आपके अन्य डिवाइस",
            "আপনার অন্যান্য ডিভাইস",
            "آپ کے دیگر آلات",
            "您的其他设备")
        Add("Разрешить другим вашим устройствам в этой учётной записи присматривать за этим? Они смогут видеть его состояние и делать простые вещи, например ставить музыку на паузу. Для всего большего программа сначала спросит вас.",
            "Allow your other devices on this account to look after this one? They can see its status and do simple things like pausing music. Anything bigger asks you first.",
            "Дозволити іншим вашим пристроям у цьому обліковому записі наглядати за цим? Вони зможуть бачити його стан і робити прості речі, наприклад ставити музику на паузу. Для всього більшого програма спершу запитає вас.",
            "Dürfen Ihre anderen Geräte in diesem Konto nach diesem Gerät sehen? Sie können seinen Status sehen und einfache Dinge tun, etwa Musik pausieren. Bei allem Weiteren fragt das Programm zuerst nach.",
            "Vuoi consentire agli altri tuoi dispositivi in questo account di badare a questo? Potranno vederne lo stato e fare cose semplici, come mettere in pausa la musica. Per qualsiasi altra cosa il programma ti chiederà prima.",
            "¿Permitir que tus otros dispositivos en esta cuenta cuiden de este? Podrán ver su estado y hacer cosas sencillas, como pausar la música. Para cualquier cosa mayor, el programa te preguntará primero.",
            "Autoriser vos autres appareils sur ce compte à veiller sur celui-ci ? Ils pourront voir son état et faire des choses simples, comme mettre la musique en pause. Pour tout le reste, le programme vous demandera d'abord.",
            "Permitir que seus outros dispositivos nesta conta cuidem deste? Eles poderão ver o status e fazer coisas simples, como pausar a música. Para qualquer coisa maior, o programa perguntará antes.",
            "هل تسمح لأجهزتك الأخرى في هذا الحساب بمتابعة هذا الجهاز؟ يمكنها رؤية حالته والقيام بأمور بسيطة مثل إيقاف الموسيقى مؤقتًا. أما أي شيء أكبر فسيتم سؤالك بشأنه أولاً.",
            "क्या आप इस खाते पर अपने अन्य डिवाइसों को इस डिवाइस की देखरेख करने की अनुमति देंगे? वे इसकी स्थिति देख सकेंगे और संगीत रोकने जैसे सरल काम कर सकेंगे। इससे बड़े किसी भी काम के लिए प्रोग्राम पहले आपसे पूछेगा।",
            "এই অ্যাকাউন্টের আপনার অন্য ডিভাইসগুলোকে এই ডিভাইসটি দেখাশোনা করার অনুমতি দেবেন? তারা এর অবস্থা দেখতে পারবে এবং গান থামানোর মতো সাধারণ কাজ করতে পারবে। বড় যেকোনো কিছুর জন্য প্রোগ্রাম আগে আপনাকে জিজ্ঞাসা করবে।",
            "کیا آپ اس اکاؤنٹ پر اپنے دوسرے آلات کو اس آلے کی دیکھ بھال کی اجازت دیں گے؟ وہ اس کی حالت دیکھ سکیں گے اور موسیقی روکنے جیسے سادہ کام کر سکیں گے۔ اس سے بڑے کسی بھی کام کے لیے پروگرام پہلے آپ سے پوچھے گا۔",
            "是否允许您此账户中的其他设备照看这台设备？它们可以查看其状态并执行简单操作，例如暂停音乐。凡涉及更进一步的操作，程序都会先征询您的同意。")
        Add("К вашей учётной записи подключилось новое устройство: {0}. Разрешить ему тоже присматривать за этим?",
            "A new device joined your account: {0}. Let it look after this one too?",
            "До вашого облікового запису підключився новий пристрій: {0}. Дозволити йому теж наглядати за цим?",
            "Ein neues Gerät ist Ihrem Konto beigetreten: {0}. Darf es auch nach diesem Gerät sehen?",
            "Un nuovo dispositivo si è unito al tuo account: {0}. Vuoi che badi anche a questo?",
            "Un nuevo dispositivo se unió a tu cuenta: {0}. ¿Dejarle cuidar de este también?",
            "Un nouvel appareil a rejoint votre compte : {0}. Le laisser veiller sur celui-ci aussi ?",
            "Um novo dispositivo entrou na sua conta: {0}. Deixar que ele cuide deste também?",
            "انضم جهاز جديد إلى حسابك: {0}. هل تسمح له بمتابعة هذا الجهاز أيضًا؟",
            "आपके खाते से एक नया डिवाइस जुड़ा है: {0}। क्या इसे भी इस डिवाइस की देखरेख करने दें?",
            "আপনার অ্যাকাউন্টে একটি নতুন ডিভাইস যুক্ত হয়েছে: {0}। এটিকেও কি এই ডিভাইসটি দেখাশোনা করতে দেবেন?",
            "آپ کے اکاؤنٹ میں ایک نیا آلہ شامل ہوا ہے: {0}۔ کیا اسے بھی اس آلے کی دیکھ بھال کرنے دیں؟",
            "有新设备加入了您的账户：{0}。是否也允许它照看这台设备？")
        Add("открыть папку или файл", "open a folder or file", "відкрити теку або файл", "Ordner oder Datei öffnen",
            "aprire una cartella o un file", "abrir una carpeta o archivo", "ouvrir un dossier ou un fichier", "abrir uma pasta ou arquivo",
            "فتح مجلد أو ملف", "फ़ोल्डर या फ़ाइल खोलें", "ফোল্ডার বা ফাইল খুলুন", "فولڈر یا فائل کھولیں", "打开文件夹或文件")
        Add("показать текущий файл", "current file", "показати поточний файл", "aktuelle Datei anzeigen",
            "mostrare il file corrente", "mostrar el archivo actual", "afficher le fichier actuel", "mostrar arquivo atual",
            "إظهار الملف الحالي", "मौजूदा फ़ाइल दिखाएँ", "বর্তমান ফাইল দেখান", "موجودہ فائل دکھائیں", "显示当前文件")
        Add("перейти к следующему файлу", "next file", "перейти до наступного файлу", "zur nächsten Datei",
            "vai al file successivo", "ir al archivo siguiente", "aller au fichier suivant", "ir para o próximo arquivo",
            "الانتقال إلى الملف التالي", "अगली फ़ाइल पर जाएँ", "পরবর্তী ফাইলে যান", "اگلی فائل پر جائیں", "转到下一个文件")
        Add("перейти к предыдущему файлу", "previous file", "перейти до попереднього файлу", "zur vorherigen Datei",
            "vai al file precedente", "ir al archivo anterior", "aller au fichier précédent", "ir para o arquivo anterior",
            "الانتقال إلى الملف السابق", "पिछली फ़ाइल पर जाएँ", "পূর্ববর্তী ফাইলে যান", "پچھلی فائل پر جائیں", "转到上一个文件")
        Add("перейти к первому файлу", "first file", "перейти до першого файлу", "zur ersten Datei",
            "vai al primo file", "ir al primer archivo", "aller au premier fichier", "ir para o primeiro arquivo",
            "الانتقال إلى الملف الأول", "पहली फ़ाइल पर जाएँ", "প্রথম ফাইলে যান", "پہلی فائل پر جائیں", "转到第一个文件")
        Add("перейти к последнему файлу", "last file", "перейти до останнього файлу", "zur letzten Datei",
            "vai all'ultimo file", "ir al último archivo", "aller au dernier fichier", "ir para o último arquivo",
            "الانتقال إلى الملف الأخير", "आखिरी फ़ाइल पर जाएँ", "শেষ ফাইলে যান", "آخری فائل پر جائیں", "转到最后一个文件")
        Add("перейти к нужному файлу", "go to file", "перейти до файлу", "zur Datei gehen",
            "vai al file", "ir al archivo", "aller au fichier", "ir para arquivo",
            "الانتقال إلى ملف", "फ़ाइल पर जाएँ", "ফাইলে যান", "فائل پر جائیں", "转到文件")
        Add("начать слайд-шоу", "start slideshow", "почати слайд-шоу", "Diashow starten",
            "avviare presentazione", "iniciar presentación", "démarrer le diaporama", "iniciar apresentação",
            "بدء عرض الشرائح", "स्लाइडशो शुरू करें", "স্লাইডশো শুরু করুন", "سلائیڈ شو شروع کریں", "开始幻灯片放映")
        Add("остановить слайд-шоу", "stop slideshow", "зупинити слайд-шоу", "Diashow anhalten",
            "fermare presentazione", "detener presentación", "arrêter le diaporama", "parar apresentação",
            "إيقاف عرض الشرائح", "स्लाइडशो रोकें", "স্লাইডশো থামান", "سلائیڈ شو روکیں", "停止幻灯片放映")
        Add("состояние обмена", "check exchange status", "стан обміну", "Austauschstatus",
            "stato dello scambio", "estado del intercambio", "état de l'échange", "estado da troca",
            "حالة التبادل", "एक्सचेंज स्थिति", "এক্সচেঞ্জ অবস্থা", "ایکسچینج کی حالت", "交换状态")
        Add("список ресурсов", "list resources", "список ресурсів", "Ressourcenliste",
            "elenco risorse", "lista de recursos", "liste des ressources", "lista de recursos",
            "قائمة الموارد", "संसाधन सूची", "রিসোর্স তালিকা", "وسائل کی فہرست", "资源列表")
        Add("список общих папок", "list shared folders", "список спільних тек", "freigegebene Ordner auflisten",
            "elencare cartelle condivise", "listar carpetas compartidas", "lister les dossiers partagés", "listar pastas compartilhadas",
            "قائمة المجلدات المشتركة", "साझा फ़ोल्डरों की सूची", "শেয়ার করা ফোল্ডারের তালিকা", "مشترکہ فولڈرز کی فہرست", "列出共享文件夹")
        Add("открыть общую папку", "share a folder", "відкрити спільну теку", "Ordner freigeben",
            "condividere una cartella", "compartir una carpeta", "partager un dossier", "compartilhar uma pasta",
            "مشاركة مجلد", "फ़ोल्डर साझा करें", "ফোল্ডার শেয়ার করুন", "فولڈر شیئر کریں", "共享文件夹")
        Add("Доступ: устройства смогут изменять файлы.",
            "Access: devices will be able to modify files.",
            "Доступ: пристрої зможуть змінювати файли.",
            "Zugriff: Geräte können Dateien ändern.",
            "Accesso: i dispositivi potranno modificare i file.",
            "Acceso: los dispositivos podrán modificar archivos.",
            "Accès : les appareils pourront modifier des fichiers.",
            "Acesso: os dispositivos poderão alterar arquivos.",
            "الوصول: ستتمكن الأجهزة من تعديل الملفات.",
            "पहुँच: डिवाइस फ़ाइलों में बदलाव कर सकेंगे।",
            "অ্যাক্সেস: ডিভাইসগুলো ফাইল পরিবর্তন করতে পারবে।",
            "رسائی: آلات فائلوں میں تبدیلی کر سکیں گے۔",
            "访问权限：设备将能够修改文件。")
        Add("Доступ: только просмотр, без изменения файлов.",
            "Access: view only, without modifying files.",
            "Доступ: лише перегляд, без зміни файлів.",
            "Zugriff: nur Anzeige, ohne Dateien zu ändern.",
            "Accesso: solo visualizzazione, senza modificare i file.",
            "Acceso: solo vista, sin modificar archivos.",
            "Accès : lecture seule, sans modifier les fichiers.",
            "Acesso: somente leitura, sem alterar arquivos.",
            "الوصول: عرض فقط، دون تعديل الملفات.",
            "पहुँच: केवल देखना, फ़ाइलों में बिना बदलाव किए।",
            "অ্যাক্সেস: শুধু দেখা, ফাইল পরিবর্তন ছাড়া।",
            "رسائی: صرف دیکھنے کے لیے، فائلوں میں تبدیلی کے بغیر۔",
            "访问权限：仅查看，不可修改文件。")
        Add("Публикация в учётной записи обмена выключена - без неё телефон не увидит папку. Разрешение откроет и опубликует только эту папку, остальные папки останутся скрыты.",
            "Publishing to your exchange account is off - without it, the phone will not see the folder. Allowing will share and publish only this folder; other folders will stay hidden.",
            "Публікацію в обліковому записі обміну вимкнено - без неї телефон не побачить теку. Дозвіл відкриє й опублікує лише цю теку, інші теки залишаться прихованими.",
            "Die Veröffentlichung im Austauschkonto ist aus - ohne sie sieht das Telefon den Ordner nicht. Das Erlauben gibt nur diesen Ordner frei und veröffentlicht ihn; andere Ordner bleiben verborgen.",
            "La pubblicazione nell'account di scambio è disattivata - senza di essa il telefono non vedrà la cartella. Consentendo condividerai e pubblicherai solo questa cartella; le altre resteranno nascoste.",
            "La publicación en tu cuenta de intercambio está desactivada - sin ella el teléfono no verá la carpeta. Permitir compartirá y publicará solo esta carpeta; las demás seguirán ocultas.",
            "La publication sur votre compte d'échange est désactivée - sans elle le téléphone ne verra pas le dossier. Autoriser partagera et publiera uniquement ce dossier ; les autres resteront cachés.",
            "A publicação na sua conta de troca está desativada - sem ela o telefone não verá a pasta. Permitir compartilhará e publicará apenas esta pasta; as outras permanecerão ocultas.",
            "النشر في حساب التبادل متوقف - بدونه لن يرى الهاتف المجلد. السماح سيشارك هذا المجلد وينشره فقط؛ وستبقى المجلدات الأخرى مخفية.",
            "आपके एक्सचेंज खाते में प्रकाशन बंद है - इसके बिना फ़ोन को फ़ोल्डर नहीं दिखेगा। अनुमति देने से केवल यही फ़ोल्डर साझा और प्रकाशित होगा; अन्य फ़ोल्डर छिपे रहेंगे।",
            "আপনার এক্সচেঞ্জ অ্যাকাউন্টে প্রকাশনা বন্ধ রয়েছে - এটি ছাড়া ফোন ফোল্ডারটি দেখতে পাবে না। অনুমতি দিলে শুধু এই ফোল্ডারটি শেয়ার ও প্রকাশিত হবে; অন্য ফোল্ডারগুলো লুকানো থাকবে।",
            "آپ کے ایکسچینج اکاؤنٹ میں اشاعت بند ہے - اس کے بغیر فون کو فولڈر نظر نہیں آئے گا۔ اجازت دینے سے صرف یہی فولڈر شیئر اور شائع ہوگا؛ باقی فولڈرز پوشیدہ رہیں گے۔",
            "交换账户发布已关闭 - 不开启时手机将看不到此文件夹。允许后仅共享并发布此文件夹，其余文件夹仍保持隐藏。")
        Add("Разрешить и опубликовать",
            "Allow and publish",
            "Дозволити й опублікувати",
            "Erlauben und veröffentlichen",
            "Consenti e pubblica",
            "Permitir y publicar",
            "Autoriser et publier",
            "Permitir e publicar",
            "السماح والنشر",
            "अनुमति दें और प्रकाशित करें",
            "অনুমতি দিন ও প্রকাশ করুন",
            "اجازت دیں اور شائع کریں",
            "允许并发布")
        Add("Папка будет опубликована в вашей учётной записи обмена.",
            "The folder will be published to your exchange account.",
            "Теку буде опубліковано у вашому обліковому записі обміну.",
            "Der Ordner wird in Ihrem Austauschkonto veröffentlicht.",
            "La cartella verrà pubblicata nel tuo account di scambio.",
            "La carpeta se publicará en tu cuenta de intercambio.",
            "Le dossier sera publié sur votre compte d'échange.",
            "A pasta será publicada na sua conta de troca.",
            "سيتم نشر المجلد في حساب التبادل الخاص بك.",
            "फ़ोल्डर आपके एक्सचेंज खाते में प्रकाशित किया जाएगा।",
            "ফোল্ডারটি আপনার এক্সচেঞ্জ অ্যাকাউন্টে প্রকাশিত হবে।",
            "فولڈر آپ کے ایکسچینج اکاؤنٹ میں شائع کیا جائے گا۔",
            "此文件夹将发布到您的交换账户。")
        Add("Учётная запись обмена не настроена - папка будет открыта только в локальной сети.",
            "No exchange account is configured - the folder will be shared on the local network only.",
            "Обліковий запис обміну не налаштовано - теку буде відкрито лише в локальній мережі.",
            "Kein Austauschkonto eingerichtet - der Ordner wird nur im lokalen Netzwerk freigegeben.",
            "Nessun account di scambio configurato - la cartella verrà condivisa solo nella rete locale.",
            "No hay ninguna cuenta de intercambio configurada - la carpeta se compartirá solo en la red local.",
            "Aucun compte d'échange n'est configuré - le dossier sera partagé uniquement sur le réseau local.",
            "Nenhuma conta de troca está configurada - a pasta será compartilhada apenas na rede local.",
            "لا يوجد حساب تبادل مهيأ - ستتم مشاركة المجلد على الشبكة المحلية فقط.",
            "कोई एक्सचेंज खाता कॉन्फ़िगर नहीं है - फ़ोल्डर केवल स्थानीय नेटवर्क पर साझा किया जाएगा।",
            "কোনো এক্সচেঞ্জ অ্যাকাউন্ট কনফিগার করা নেই - ফোল্ডারটি কেবল স্থানীয় নেটওয়ার্কে শেয়ার করা হবে।",
            "کوئی ایکسچینج اکاؤنٹ سیٹ نہیں ہے - فولڈر صرف مقامی نیٹ ورک پر شیئر کیا جائے گا۔",
            "未配置交换账户 - 此文件夹将仅在本地网络中共享。")
        Add("убрать общую папку", "stop sharing a folder", "прибрати спільну теку", "Ordnerfreigabe beenden",
            "rimuovere condivisione cartella", "dejar de compartir carpeta", "arrêter le partage d'un dossier", "parar compartilhamento de pasta",
            "إيقاف مشاركة مجلد", "फ़ोल्डर साझा करना बंद करें", "ফোল্ডার শেয়ার করা বন্ধ করুন", "فولڈر شیئرنگ بند کریں", "停止共享文件夹")
        Add("список трансляций", "list broadcasts", "список трансляцій", "Übertragungen auflisten",
            "elencare trasmissioni", "listar retransmisiones", "lister les diffusions", "listar transmissões",
            "قائمة البثوث", "प्रसारणों की सूची", "সম্প্রচারের তালিকা", "نشریات کی فہرست", "列出广播")
        Add("остановить активную трансляцию", "stop an active broadcast", "зупинити активну трансляцію", "aktive Übertragung anhalten",
            "fermare la trasmissione attiva", "detener la retransmisión activa", "arrêter la diffusion active", "parar transmissão ativa",
            "إيقاف البث النشط", "सक्रिय प्रसारण रोकें", "সক্রিয় সম্প্রচার থামান", "فعال نشریات روکیں", "停止活动广播")
        Add("список задач расписания", "list scheduled tasks", "список завдань розкладу", "geplante Aufgaben auflisten",
            "elencare attività pianificate", "listar tareas programadas", "lister les tâches planifiées", "listar tarefas agendadas",
            "قائمة المهام المجدولة", "शेड्यूल किए गए कार्यों की सूची", "নির্ধারিত কাজের তালিকা", "شیڈول کاموں کی فہرست", "列出计划任务")
        Add("журнал расписания", "scheduled task history", "журнал розкладу", "Verlauf geplanter Aufgaben",
            "cronologia attività pianificate", "historial de tareas programadas", "journal des tâches planifiées", "histórico de tarefas agendadas",
            "سجل المهام المجدولة", "शेड्यूल कार्य इतिहास", "নির্ধারিত কাজের ইতিহাস", "شیڈول کاموں کی تاریخ", "计划任务历史")
        Add("отправить файл с этого компьютера на другое устройство", "send a file from this computer to another device", "надіслати файл із цього комп'ютера на інший пристрій", "eine Datei von diesem Computer an ein anderes Gerät senden",
            "inviare un file da questo computer a un altro dispositivo", "enviar un archivo de este equipo a otro dispositivo", "envoyer un fichier de cet ordinateur vers un autre appareil", "enviar um arquivo deste computador para outro dispositivo",
            "إرسال ملف من هذا الكمبيوتر إلى جهاز آخر", "इस कंप्यूटर से किसी दूसरे डिवाइस पर फ़ाइल भेजें", "এই কম্পিউটার থেকে অন্য ডিভাইসে ফাইল পাঠান", "اس کمپیوٹر سے دوسرے آلے پر فائل بھیجیں", "将此电脑上的文件发送到另一台设备")
        Add("запустить задачу расписания", "run scheduled task","запустити завдання розкладу", "geplante Aufgabe starten",
            "avviare attività pianificata", "ejecutar tarea programada", "lancer une tâche planifiée", "executar tarefa agendada",
            "تشغيل مهمة مجدولة", "शेड्यूल कार्य चलाएँ", "নির্ধারিত কাজ চালান", "شیڈول کام چلائیں", "运行计划任务")
        Add("добавить задачу расписания", "add scheduled task", "додати завдання розкладу", "geplante Aufgabe hinzufügen",
            "aggiungere attività pianificata", "añadir tarea programada", "ajouter une tâche planifiée", "adicionar tarefa agendada",
            "إضافة مهمة مجدولة", "शेड्यूल कार्य जोड़ें", "নির্ধারিত কাজ যোগ করুন", "شیڈول کام شامل کریں", "添加计划任务")
        Add("удалить задачу расписания", "remove scheduled task", "видалити завдання розкладу", "geplante Aufgabe entfernen",
            "rimuovere attività pianificata", "eliminar tarea programada", "supprimer une tâche planifiée", "remover tarefa agendada",
            "إزالة مهمة مجدولة", "शेड्यूल कार्य हटाएँ", "নির্ধারিত কাজ সরান", "شیڈول کام ہٹائیں", "移除计划任务")
    End Sub
End Class
#End If
