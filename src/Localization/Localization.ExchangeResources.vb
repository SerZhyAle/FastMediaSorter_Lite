#If Not NETFRAMEWORK Then
Option Strict On

' <summary>
' Strings of the "My devices" view in Resources and the exchange tunnel of the viewer (ticket 171: attaching resources of
' the user's other devices, the outsider link, the exchange server's certificate).
'
' The Share Manager's name is a product-like token: it stays Latin and is not translated.
' House style: ".." for an ellipsis, a plain hyphen, ё in Russian.
'
' Columns after the Russian key: en, uk, de, it, es, fr, pt, ar, hi, bn, ur, zh.
' Никогда не ставьте «умные» кавычки в литерал - VB считает U+201C/U+201D разделителями
' строки; используются «…» и 「…」.
' </summary>
Partial Public NotInheritable Class Localization
    Private Shared Sub AddExchangeResourceStrings()
        ' the description of a folder opened by "Open files" (FMSWIN-1453)
        Add("Компьютер: {0}", "Computer: {0}", "Комп'ютер: {0}", "Computer: {0}", "Computer: {0}", "Equipo: {0}",
            "Ordinateur : {0}", "Computador: {0}", "الكمبيوتر: {0}", "कंप्यूटर: {0}", "কম্পিউটার: {0}", "کمپیوٹر: {0}", "计算机：{0}")
        Add("Щёлкните здесь или нажмите пробел, чтобы показать первый файл",
            "Click here or press Space to show the first file",
            "Клацніть тут або натисніть пробіл, щоб показати перший файл",
            "Klicken Sie hier oder drücken Sie die Leertaste, um die erste Datei anzuzeigen",
            "Fai clic qui o premi Spazio per mostrare il primo file",
            "Haz clic aquí o pulsa Espacio para mostrar el primer archivo",
            "Cliquez ici ou appuyez sur Espace pour afficher le premier fichier",
            "Clique aqui ou pressione Espaço para mostrar o primeiro arquivo",
            "انقر هنا أو اضغط على مفتاح المسافة لعرض الملف الأول",
            "पहली फ़ाइल दिखाने के लिए यहाँ क्लिक करें या स्पेस दबाएँ",
            "প্রথম ফাইলটি দেখাতে এখানে ক্লিক করুন বা স্পেস চাপুন",
            "پہلی فائل دکھانے کے لیے یہاں کلک کریں یا اسپیس دبائیں",
            "单击此处或按空格键显示第一个文件")
        Add("Чтобы подключить папки с PIN, войдите в учётную запись сервера обмена ещё раз.",
            "To connect folders protected by PIN, sign in to the exchange server account again.",
            "Щоб підключити папки з PIN, увійдіть в обліковий запис сервера обміну ще раз.",
            "Melden Sie sich erneut beim Konto des Austauschservers an, um PIN-geschützte Ordner zu verbinden.",
            "Per collegare cartelle protette da PIN, accedi di nuovo all'account del server di scambio.",
            "Para conectar carpetas protegidas por PIN, vuelve a iniciar sesión en la cuenta del servidor de intercambio.",
            "Pour connecter des dossiers protégés par PIN, reconnectez-vous au compte du serveur d'échange.",
            "Para conectar pastas protegidas por PIN, entre novamente na conta do servidor de troca.",
            "لربط المجلدات المحمية برمز PIN، سجّل الدخول إلى حساب خادم التبادل مرة أخرى.",
            "PIN से सुरक्षित फ़ोल्डर जोड़ने के लिए एक्सचेंज सर्वर खाते में फिर से साइन इन करें।",
            "PIN দ্বারা সুরক্ষিত ফোল্ডার সংযুক্ত করতে এক্সচেঞ্জ সার্ভার অ্যাকাউন্টে আবার সাইন ইন করুন।",
            "PIN سے محفوظ فولڈرز کو جوڑنے کے لیے ایکسچینج سرور اکاؤنٹ میں دوبارہ سائن اِن کریں۔",
            "要连接受 PIN 保护的文件夹，请重新登录交换服务器账户。")
        Add("Share Manager не запущен, поэтому папки ваших устройств не видны.", "Share Manager is not running, so the folders of your devices cannot be shown.", "Share Manager не запущено, тому папки ваших пристроїв не видно.", "Share Manager läuft nicht, daher werden die Ordner Ihrer Geräte nicht angezeigt.", "Share Manager non è in esecuzione, quindi le cartelle dei tuoi dispositivi non sono visibili.", "Share Manager no está en ejecución, por lo que no se ven las carpetas de tus dispositivos.", "Share Manager n'est pas lancé, les dossiers de vos appareils ne sont donc pas visibles.", "O Share Manager não está em execução, por isso as pastas dos seus dispositivos não estão visíveis.", "Share Manager غير قيد التشغيل، لذلك لا تظهر مجلدات أجهزتك.", "Share Manager चालू नहीं है, इसलिए आपके डिवाइस के फ़ोल्डर दिखाई नहीं दे रहे।", "Share Manager চালু নেই, তাই আপনার ডিভাইসের ফোল্ডারগুলো দেখা যাচ্ছে না।", "Share Manager چل نہیں رہا، اس لیے آپ کے آلات کے فولڈرز نظر نہیں آ رہے۔", "Share Manager 未运行，因此看不到您设备上的文件夹。")
        Add("Запустить Share Manager", "Start Share Manager", "Запустити Share Manager", "Share Manager starten", "Avvia Share Manager", "Iniciar Share Manager", "Lancer Share Manager", "Iniciar o Share Manager", "تشغيل Share Manager", "Share Manager शुरू करें", "Share Manager চালু করুন", "Share Manager شروع کریں", "启动 Share Manager")
        Add("Запускаю Share Manager..", "Starting Share Manager..", "Запускаю Share Manager..", "Share Manager wird gestartet..", "Avvio di Share Manager..", "Iniciando Share Manager..", "Lancement de Share Manager..", "Iniciando o Share Manager..", "جارٍ تشغيل Share Manager..", "Share Manager शुरू हो रहा है..", "Share Manager চালু হচ্ছে..", "Share Manager شروع ہو رہا ہے..", "正在启动 Share Manager..")
        Add("Не удалось запустить Share Manager.", "Share Manager could not be started.", "Не вдалося запустити Share Manager.", "Share Manager konnte nicht gestartet werden.", "Impossibile avviare Share Manager.", "No se pudo iniciar Share Manager.", "Impossible de lancer Share Manager.", "Não foi possível iniciar o Share Manager.", "تعذّر تشغيل Share Manager.", "Share Manager शुरू नहीं हो सका।", "Share Manager চালু করা যায়নি।", "Share Manager شروع نہیں ہو سکا۔", "无法启动 Share Manager。")
        Add("Войдите в учётную запись обмена в Share Manager - и здесь появятся папки ваших устройств.", "Sign in to your exchange account in Share Manager and the folders of your devices will appear here.", "Увійдіть в обліковий запис обміну в Share Manager - і тут з'являться папки ваших пристроїв.", "Melden Sie sich in Share Manager bei Ihrem Austauschkonto an - dann erscheinen hier die Ordner Ihrer Geräte.", "Accedi al tuo account di scambio in Share Manager e qui compariranno le cartelle dei tuoi dispositivi.", "Inicia sesión en tu cuenta de intercambio en Share Manager y aquí aparecerán las carpetas de tus dispositivos.", "Connectez-vous à votre compte d'échange dans Share Manager et les dossiers de vos appareils apparaîtront ici.", "Entre na sua conta de troca no Share Manager e as pastas dos seus dispositivos aparecerão aqui.", "سجّل الدخول إلى حساب التبادل في Share Manager وستظهر هنا مجلدات أجهزتك.", "Share Manager में अपने एक्सचेंज खाते में साइन इन करें - और यहाँ आपके डिवाइस के फ़ोल्डर दिखाई देंगे।", "Share Manager-এ আপনার এক্সচেঞ্জ অ্যাকাউন্টে সাইন ইন করুন - এখানে আপনার ডিভাইসের ফোল্ডার দেখা যাবে।", "Share Manager میں اپنے ایکسچینج اکاؤنٹ میں سائن اِن کریں - یہاں آپ کے آلات کے فولڈرز نظر آئیں گے۔", "请在 Share Manager 中登录您的交换账户，这里就会显示您设备上的文件夹。")
        Add("Нет связи с сервером обмена. Список появится, когда связь восстановится.", "Not connected to the exchange server. The list will appear when the connection is back.", "Немає зв'язку із сервером обміну. Список з'явиться, коли зв'язок відновиться.", "Keine Verbindung zum Austauschserver. Die Liste erscheint, sobald die Verbindung wiederhergestellt ist.", "Nessuna connessione al server di scambio. L'elenco apparirà quando la connessione sarà ripristinata.", "Sin conexión con el servidor de intercambio. La lista aparecerá cuando se restablezca la conexión.", "Pas de connexion au serveur d'échange. La liste apparaîtra dès que la connexion sera rétablie.", "Sem conexão com o servidor de troca. A lista aparecerá quando a conexão for restabelecida.", "لا يوجد اتصال بخادم التبادل. ستظهر القائمة عند عودة الاتصال.", "एक्सचेंज सर्वर से कनेक्शन नहीं है। कनेक्शन बहाल होने पर सूची दिखाई देगी।", "এক্সচেঞ্জ সার্ভারের সাথে সংযোগ নেই। সংযোগ ফিরে এলে তালিকা দেখা যাবে।", "ایکسچینج سرور سے رابطہ نہیں ہے۔ رابطہ بحال ہونے پر فہرست نظر آئے گی۔", "与交换服务器没有连接。连接恢复后将显示列表。")
        Add("У других ваших устройств пока нет опубликованных папок. Включите публикацию в Share Manager на другом компьютере или на телефоне.", "Your other devices have no published folders yet. Turn on publishing in Share Manager on another computer or on a phone.", "У ваших інших пристроїв поки немає опублікованих папок. Увімкніть публікацію в Share Manager на іншому комп'ютері або на телефоні.", "Ihre anderen Geräte haben noch keine veröffentlichten Ordner. Aktivieren Sie die Veröffentlichung in Share Manager auf einem anderen Computer oder auf einem Telefon.", "Gli altri tuoi dispositivi non hanno ancora cartelle pubblicate. Attiva la pubblicazione in Share Manager su un altro computer o su un telefono.", "Tus otros dispositivos aún no tienen carpetas publicadas. Activa la publicación en Share Manager en otro ordenador o en un teléfono.", "Vos autres appareils n'ont pas encore de dossiers publiés. Activez la publication dans Share Manager sur un autre ordinateur ou sur un téléphone.", "Seus outros dispositivos ainda não têm pastas publicadas. Ative a publicação no Share Manager em outro computador ou em um celular.", "ليست لدى أجهزتك الأخرى مجلدات منشورة بعد. فعّل النشر في Share Manager على كمبيوتر آخر أو على هاتف.", "आपके दूसरे डिवाइस पर अभी कोई प्रकाशित फ़ोल्डर नहीं है। किसी दूसरे कंप्यूटर या फ़ोन पर Share Manager में प्रकाशन चालू करें।", "আপনার অন্য ডিভাইসগুলোতে এখনও কোনো প্রকাশিত ফোল্ডার নেই। অন্য কম্পিউটারে বা ফোনে Share Manager-এ প্রকাশ চালু করুন।", "آپ کے دوسرے آلات پر ابھی کوئی شائع شدہ فولڈر نہیں ہے۔ کسی دوسرے کمپیوٹر یا فون پر Share Manager میں اشاعت آن کریں۔", "您的其他设备上还没有已发布的文件夹。请在另一台电脑或手机上的 Share Manager 中开启发布。")
        Add("нет опубликованных папок", "no published folders", "немає опублікованих папок", "keine veröffentlichten Ordner", "nessuna cartella pubblicata", "no hay carpetas publicadas", "aucun dossier publié", "nenhuma pasta publicada", "لا توجد مجلدات منشورة", "कोई प्रकाशित फ़ोल्डर नहीं", "কোনো প্রকাশিত ফোল্ডার নেই", "کوئی شائع شدہ فولڈر نہیں", "没有已发布的文件夹")
        Add("недоступно: устройство не в сети", "unavailable: the device is offline", "недоступно: пристрій не в мережі", "nicht verfügbar: Gerät ist offline", "non disponibile: il dispositivo è offline", "no disponible: el dispositivo está sin conexión", "indisponible : l'appareil est hors ligne", "indisponível: o dispositivo está offline", "غير متاح: الجهاز غير متصل", "उपलब्ध नहीं: डिवाइस ऑफ़लाइन है", "পাওয়া যাচ্ছে না: ডিভাইস অফলাইন", "دستیاب نہیں: آلہ آف لائن ہے", "不可用：设备离线")
        Add("больше не опубликовано", "no longer published", "більше не опубліковано", "nicht mehr veröffentlicht", "non più pubblicata", "ya no está publicada", "n'est plus publié", "não está mais publicada", "لم تعد منشورة", "अब प्रकाशित नहीं है", "আর প্রকাশিত নেই", "اب شائع نہیں ہے", "不再发布")
        Add("не в сети, подключить сейчас нельзя", "offline, cannot be attached now", "не в мережі, підключити зараз не можна", "offline, kann jetzt nicht verbunden werden", "offline, non è possibile collegare ora", "sin conexión, no se puede conectar ahora", "hors ligne, impossible de connecter maintenant", "offline, não é possível conectar agora", "غير متصل، لا يمكن الربط الآن", "ऑफ़लाइन, अभी जोड़ा नहीं जा सकता", "অফলাইন, এখন সংযুক্ত করা যাবে না", "آف لائن، ابھی منسلک نہیں کیا جا سکتا", "离线，暂时无法连接")
        Add("не поддерживается этой версией", "not supported by this version", "не підтримується цією версією", "wird von dieser Version nicht unterstützt", "non supportata da questa versione", "no es compatible con esta versión", "non pris en charge par cette version", "não suportada por esta versão", "غير مدعوم في هذا الإصدار", "इस संस्करण में समर्थित नहीं", "এই সংস্করণে সমর্থিত নয়", "اس ورژن میں معاونت یافتہ نہیں", "此版本不支持")
        Add("в сети", "online", "у мережі", "online", "online", "en línea", "en ligne", "online", "متصل", "ऑनलाइन", "অনলাইন", "آن لائن", "在线")
        Add("не в сети", "offline", "не в мережі", "offline", "offline", "sin conexión", "hors ligne", "offline", "غير متصل", "ऑफ़लाइन", "অফলাইন", "آف لائن", "离线")
        Add("доступ обновлён", "access updated", "доступ оновлено", "Zugriff aktualisiert", "accesso aggiornato", "acceso actualizado", "accès mis à jour", "acesso atualizado", "تم تحديث الوصول", "एक्सेस अपडेट हो गया", "অ্যাক্সেস আপডেট হয়েছে", "رسائی اپ ڈیٹ ہو گئی", "访问权限已更新")
        Add("Папка «{0}» добавлена в ресурсы.", "The folder «{0}» was added to your resources.", "Папку «{0}» додано до ресурсів.", "Der Ordner «{0}» wurde zu den Ressourcen hinzugefügt.", "La cartella «{0}» è stata aggiunta alle risorse.", "La carpeta «{0}» se añadió a los recursos.", "Le dossier «{0}» a été ajouté aux ressources.", "A pasta «{0}» foi adicionada aos recursos.", "تمت إضافة المجلد «{0}» إلى الموارد.", "फ़ोल्डर «{0}» संसाधनों में जोड़ दिया गया।", "«{0}» ফোল্ডারটি রিসোর্সে যোগ করা হয়েছে।", "فولڈر «{0}» وسائل میں شامل کر دیا گیا۔", "文件夹「{0}」已添加到资源中。")
        Add("Эта папка уже подключена.", "This folder is already attached.", "Цю папку вже підключено.", "Dieser Ordner ist bereits verbunden.", "Questa cartella è già collegata.", "Esta carpeta ya está conectada.", "Ce dossier est déjà connecté.", "Esta pasta já está conectada.", "هذا المجلد مرتبط بالفعل.", "यह फ़ोल्डर पहले से जुड़ा है।", "এই ফোল্ডারটি ইতিমধ্যে সংযুক্ত আছে।", "یہ فولڈر پہلے ہی منسلک ہے۔", "此文件夹已连接。")
        Add("Устройство не в сети: подключить папку сейчас нельзя.", "The device is offline: the folder cannot be attached now.", "Пристрій не в мережі: підключити папку зараз не можна.", "Das Gerät ist offline: Der Ordner kann jetzt nicht verbunden werden.", "Il dispositivo è offline: ora non è possibile collegare la cartella.", "El dispositivo está sin conexión: no se puede conectar la carpeta ahora.", "L'appareil est hors ligne : impossible de connecter le dossier maintenant.", "O dispositivo está offline: não é possível conectar a pasta agora.", "الجهاز غير متصل: لا يمكن ربط المجلد الآن.", "डिवाइस ऑफ़लाइन है: फ़ोल्डर अभी जोड़ा नहीं जा सकता।", "ডিভাইস অফলাইন: এখন ফোল্ডারটি সংযুক্ত করা যাবে না।", "آلہ آف لائن ہے: فولڈر ابھی منسلک نہیں کیا جا سکتا۔", "设备离线：暂时无法连接该文件夹。")
        Add("Эту папку нельзя открыть в этой программе.", "This program cannot open this folder.", "Цю папку не можна відкрити в цій програмі.", "Dieser Ordner kann in diesem Programm nicht geöffnet werden.", "Questa cartella non può essere aperta in questo programma.", "Esta carpeta no se puede abrir en este programa.", "Ce dossier ne peut pas être ouvert dans ce programme.", "Esta pasta não pode ser aberta neste programa.", "لا يمكن فتح هذا المجلد في هذا البرنامج.", "यह फ़ोल्डर इस प्रोग्राम में नहीं खोला जा सकता।", "এই ফোল্ডারটি এই প্রোগ্রামে খোলা যায় না।", "یہ فولڈر اس پروگرام میں نہیں کھولا جا سکتا۔", "此程序无法打开该文件夹。")
        Add("Share Manager не ответил.", "Share Manager did not answer.", "Share Manager не відповів.", "Share Manager hat nicht geantwortet.", "Share Manager non ha risposto.", "Share Manager no respondió.", "Share Manager n'a pas répondu.", "O Share Manager não respondeu.", "لم يستجب Share Manager.", "Share Manager ने उत्तर नहीं दिया।", "Share Manager সাড়া দেয়নি।", "Share Manager نے جواب نہیں دیا۔", "Share Manager 没有响应。")
        Add("Не удалось сохранить ресурс.", "The resource could not be saved.", "Не вдалося зберегти ресурс.", "Die Ressource konnte nicht gespeichert werden.", "Impossibile salvare la risorsa.", "No se pudo guardar el recurso.", "Impossible d'enregistrer la ressource.", "Não foi possível salvar o recurso.", "تعذّر حفظ المورد.", "संसाधन सहेजा नहीं जा सका।", "রিসোর্স সংরক্ষণ করা যায়নি।", "وسیلہ محفوظ نہیں ہو سکا۔", "无法保存资源。")
        Add("Моё устройство: {0}", "My device: {0}", "Мій пристрій: {0}", "Mein Gerät: {0}", "Il mio dispositivo: {0}", "Mi dispositivo: {0}", "Mon appareil : {0}", "O meu dispositivo: {0}", "جهازي: {0}", "मेरा डिवाइस: {0}", "আমার ডিভাইস: {0}", "میرا آلہ: {0}", "我的设备：{0}")
        Add("Ссылка через сервер обмена", "Link through the exchange server", "Посилання через сервер обміну", "Link über den Austauschserver", "Link tramite il server di scambio", "Enlace a través del servidor de intercambio", "Lien via le serveur d'échange", "Link através do servidor de troca", "رابط عبر خادم التبادل", "एक्सचेंज सर्वर के माध्यम से लिंक", "এক্সচেঞ্জ সার্ভারের মাধ্যমে লিংক", "ایکسچینج سرور کے ذریعے لنک", "通过交换服务器的链接")
        Add("«{0}»: адрес, ключ или пароль этого ресурса обновило его устройство.", "«{0}»: the address, key or password of this resource was updated by its device.", "«{0}»: адресу, ключ або пароль цього ресурсу оновив його пристрій.", "«{0}»: Adresse, Schlüssel oder Passwort dieser Ressource wurden von ihrem Gerät aktualisiert.", "«{0}»: l'indirizzo, la chiave o la password di questa risorsa sono stati aggiornati dal suo dispositivo.", "«{0}»: la dirección, la clave o la contraseña de este recurso fueron actualizadas por su dispositivo.", "«{0}» : l'adresse, la clé ou le mot de passe de cette ressource ont été mis à jour par son appareil.", "«{0}»: o endereço, a chave ou a senha deste recurso foram atualizados pelo seu dispositivo.", "«{0}»: حدّث جهازه عنوان هذا المورد أو مفتاحه أو كلمة مروره.", "«{0}»: इस संसाधन का पता, कुंजी या पासवर्ड उसके डिवाइस ने अपडेट किया है।", "«{0}»: এই রিসোর্সের ঠিকানা, কী বা পাসওয়ার্ড তার ডিভাইস আপডেট করেছে।", "«{0}»: اس وسیلے کا پتہ، کلید یا پاس ورڈ اس کے آلے نے اپ ڈیٹ کیا ہے۔", "「{0}」：此资源的地址、密钥或密码已由其设备更新。")
        Add("Если адреса недоступны, ресурс откроется через сервер обмена {0}. Ключ сервера проверяется и там.", "If the addresses cannot be reached, the resource opens through the exchange server {0}. The server's key is checked there too.", "Якщо адреси недоступні, ресурс відкриється через сервер обміну {0}. Ключ сервера перевіряється і там.", "Sind die Adressen nicht erreichbar, wird die Ressource über den Austauschserver {0} geöffnet. Auch dort wird der Schlüssel des Servers geprüft.", "Se gli indirizzi non sono raggiungibili, la risorsa si apre tramite il server di scambio {0}. Anche lì la chiave del server viene verificata.", "Si no se puede acceder a las direcciones, el recurso se abrirá a través del servidor de intercambio {0}. La clave del servidor también se verifica allí.", "Si les adresses sont inaccessibles, la ressource s'ouvrira via le serveur d'échange {0}. La clé du serveur y est également vérifiée.", "Se os endereços não estiverem acessíveis, o recurso abre através do servidor de troca {0}. A chave do servidor também é verificada aí.", "إذا تعذّر الوصول إلى العناوين، فسيُفتح المورد عبر خادم التبادل {0}. ويُتحقق من مفتاح الخادم هناك أيضًا.", "यदि पतों तक पहुँचा नहीं जा सकता, तो संसाधन एक्सचेंज सर्वर {0} के माध्यम से खुलेगा। सर्वर की कुंजी की जाँच वहाँ भी होती है।", "ঠিকানাগুলোতে পৌঁছানো না গেলে রিসোর্সটি এক্সচেঞ্জ সার্ভার {0}-এর মাধ্যমে খুলবে। সেখানেও সার্ভারের কী যাচাই করা হয়।", "اگر پتوں تک رسائی نہ ہو سکے تو وسیلہ ایکسچینج سرور {0} کے ذریعے کھلے گا۔ وہاں بھی سرور کی کلید کی جانچ کی جاتی ہے۔", "如果无法访问这些地址，资源将通过交换服务器 {0} 打开。服务器密钥在那里同样会被验证。")
        Add("Программа ещё не знает сервер обмена {0}. Продолжайте, только если доверяете человеку, который прислал ссылку. Доверять этому серверу и запомнить его для этой ссылки?", "This program does not know the exchange server {0} yet. Continue only if you trust the person who sent you the link. Trust this server and remember it for this link?", "Програма ще не знає сервер обміну {0}. Продовжуйте, лише якщо довіряєте людині, яка надіслала посилання. Довіряти цьому серверу й запам'ятати його для цього посилання?", "Dieses Programm kennt den Austauschserver {0} noch nicht. Fahren Sie nur fort, wenn Sie der Person vertrauen, die Ihnen den Link geschickt hat. Diesem Server vertrauen und ihn für diesen Link merken?", "Questo programma non conosce ancora il server di scambio {0}. Continua solo se ti fidi della persona che ti ha inviato il link. Fidarsi di questo server e ricordarlo per questo link?", "Este programa aún no conoce el servidor de intercambio {0}. Continúa solo si confías en la persona que te envió el enlace. ¿Confiar en este servidor y recordarlo para este enlace?", "Ce programme ne connaît pas encore le serveur d'échange {0}. Continuez seulement si vous faites confiance à la personne qui vous a envoyé le lien. Faire confiance à ce serveur et le mémoriser pour ce lien ?", "Este programa ainda não conhece o servidor de troca {0}. Continue apenas se confiar na pessoa que enviou o link para você. Confiar neste servidor e memorizá-lo para este link?", "لا يعرف هذا البرنامج خادم التبادل {0} بعد. تابع فقط إذا كنت تثق بالشخص الذي أرسل إليك الرابط. هل تثق بهذا الخادم وتتذكره لهذا الرابط؟", "यह प्रोग्राम अभी एक्सचेंज सर्वर {0} को नहीं जानता। तभी आगे बढ़ें जब आपको लिंक भेजने वाले व्यक्ति पर भरोसा हो। इस सर्वर पर भरोसा करें और इस लिंक के लिए इसे याद रखें?", "এই প্রোগ্রামটি এখনও এক্সচেঞ্জ সার্ভার {0}-কে চেনে না। যিনি লিংক পাঠিয়েছেন তাঁকে বিশ্বাস করলে তবেই এগিয়ে যান। এই সার্ভারকে বিশ্বাস করে এই লিংকের জন্য মনে রাখবেন?", "یہ پروگرام ابھی ایکسچینج سرور {0} کو نہیں جانتا۔ صرف تب آگے بڑھیں جب آپ لنک بھیجنے والے شخص پر بھروسا کرتے ہوں۔ کیا اس سرور پر بھروسا کر کے اسے اس لنک کے لیے یاد رکھیں؟", "程序还不认识交换服务器 {0}。仅在您信任发送链接的人时继续。是否信任此服务器并为此链接记住它？")
        Add("Новый сервер обмена", "New exchange server", "Новий сервер обміну", "Neuer Austauschserver", "Nuovo server di scambio", "Nuevo servidor de intercambio", "Nouveau serveur d'échange", "Novo servidor de troca", "خادم تبادل جديد", "नया एक्सचेंज सर्वर", "নতুন এক্সচেঞ্জ সার্ভার", "نیا ایکسچینج سرور", "新的交换服务器")
        ' a folder reached through Google Drive (ticket 269 P3.3): "через GD" in the words of the vocabulary table (DEVICE-EXCHANGE item CL)
        Add("Ожидание «{0}» через GD - последняя запись устройства: {1}", "Waiting for «{0}» via GD - the device last wrote: {1}", "Очікування «{0}» через GD - останній запис пристрою: {1}", "Warten auf «{0}» über GD - letzter Eintrag des Geräts: {1}", "In attesa di «{0}» tramite GD - ultima scrittura del dispositivo: {1}", "Esperando a «{0}» a través de GD - última escritura del dispositivo: {1}", "En attente de «{0}» via GD - dernière écriture de l'appareil : {1}", "Aguardando «{0}» pelo GD - última gravação do dispositivo: {1}", "في انتظار «{0}» عبر GD - آخر كتابة من الجهاز: {1}", "GD के माध्यम से «{0}» की प्रतीक्षा - डिवाइस का अंतिम रिकॉर्ड: {1}", "GD-এর মাধ্যমে «{0}»-এর জন্য অপেক্ষা - ডিভাইসের শেষ রেকর্ড: {1}", "GD کے ذریعے «{0}» کا انتظار - آلے کا آخری ریکارڈ: {1}", "正在通过 GD 等待「{0}」- 设备最后写入时间：{1}")
        Add("Ожидание «{0}» через GD..", "Waiting for «{0}» via GD..", "Очікування «{0}» через GD..", "Warten auf «{0}» über GD..", "In attesa di «{0}» tramite GD..", "Esperando a «{0}» a través de GD..", "En attente de «{0}» via GD..", "Aguardando «{0}» pelo GD..", "في انتظار «{0}» عبر GD..", "GD के माध्यम से «{0}» की प्रतीक्षा..", "GD-এর মাধ্যমে «{0}»-এর জন্য অপেক্ষা..", "GD کے ذریعے «{0}» کا انتظار..", "正在通过 GD 等待「{0}」..")
        Add("Папка «{0}» открыта через GD: ответы приходят с задержкой до двух минут.", "Folder «{0}» is open via GD: answers arrive with a delay of up to two minutes.", "Папку «{0}» відкрито через GD: відповіді надходять із затримкою до двох хвилин.", "Ordner «{0}» ist über GD geöffnet: Antworten kommen mit bis zu zwei Minuten Verzögerung.", "La cartella «{0}» è aperta tramite GD: le risposte arrivano con un ritardo fino a due minuti.", "La carpeta «{0}» está abierta a través de GD: las respuestas llegan con hasta dos minutos de retraso.", "Le dossier «{0}» est ouvert via GD : les réponses arrivent avec un délai pouvant atteindre deux minutes.", "A pasta «{0}» está aberta pelo GD: as respostas chegam com até dois minutos de atraso.", "المجلد «{0}» مفتوح عبر GD: تصل الردود بتأخير يصل إلى دقيقتين.", "फ़ोल्डर «{0}» GD के माध्यम से खुला है: उत्तर दो मिनट तक की देरी से आते हैं।", "ফোল্ডার «{0}» GD-এর মাধ্যমে খোলা হয়েছে: উত্তর আসতে দুই মিনিট পর্যন্ত দেরি হয়।", "فولڈر «{0}» GD کے ذریعے کھلا ہے: جوابات دو منٹ تک کی تاخیر سے آتے ہیں۔", "文件夹「{0}」已通过 GD 打开：回复最多延迟两分钟。")
        Add("Устройство не ответило через GD.", "The device did not answer via GD.", "Пристрій не відповів через GD.", "Das Gerät hat über GD nicht geantwortet.", "Il dispositivo non ha risposto tramite GD.", "El dispositivo no respondió a través de GD.", "L'appareil n'a pas répondu via GD.", "O dispositivo não respondeu pelo GD.", "لم يستجب الجهاز عبر GD.", "डिवाइस ने GD के माध्यम से उत्तर नहीं दिया।", "ডিভাইসটি GD-এর মাধ্যমে উত্তর দেয়নি।", "آلے نے GD کے ذریعے جواب نہیں دیا۔", "设备没有通过 GD 回复。")
        Add("Этот файл или папка сейчас недоступны на устройстве (ответ через GD).", "This file or folder is not available on the device now (answer via GD).", "Цей файл або папка зараз недоступні на пристрої (відповідь через GD).", "Diese Datei oder dieser Ordner ist auf dem Gerät derzeit nicht verfügbar (Antwort über GD).", "Questo file o cartella non è al momento disponibile sul dispositivo (risposta tramite GD).", "Este archivo o carpeta no está disponible ahora en el dispositivo (respuesta a través de GD).", "Ce fichier ou dossier n'est pas disponible sur l'appareil pour le moment (réponse via GD).", "Este arquivo ou pasta não está disponível no dispositivo agora (resposta pelo GD).", "هذا الملف أو المجلد غير متاح على الجهاز الآن (الرد عبر GD).", "यह फ़ाइल या फ़ोल्डर अभी डिवाइस पर उपलब्ध नहीं है (उत्तर GD के माध्यम से)।", "এই ফাইল বা ফোল্ডারটি এখন ডিভাইসে উপলব্ধ নয় (উত্তর GD-এর মাধ্যমে)।", "یہ فائل یا فولڈر اس وقت آلے پر دستیاب نہیں ہے (جواب GD کے ذریعے)۔", "此文件或文件夹目前在设备上不可用（通过 GD 回复）。")
        Add("Устройство отказало: этот путь вне опубликованной папки (ответ через GD).", "The device refused: this path is outside the published folder (answer via GD).", "Пристрій відмовив: цей шлях поза опублікованою папкою (відповідь через GD).", "Das Gerät hat abgelehnt: Dieser Pfad liegt außerhalb des veröffentlichten Ordners (Antwort über GD).", "Il dispositivo ha rifiutato: questo percorso è fuori dalla cartella pubblicata (risposta tramite GD).", "El dispositivo se negó: esta ruta está fuera de la carpeta publicada (respuesta a través de GD).", "L'appareil a refusé : ce chemin est en dehors du dossier publié (réponse via GD).", "O dispositivo recusou: este caminho está fora da pasta publicada (resposta pelo GD).", "رفض الجهاز: هذا المسار خارج المجلد المنشور (الرد عبر GD).", "डिवाइस ने मना कर दिया: यह पथ प्रकाशित फ़ोल्डर के बाहर है (उत्तर GD के माध्यम से)।", "ডিভাইসটি প্রত্যাখ্যান করেছে: এই পাথ প্রকাশিত ফোল্ডারের বাইরে (উত্তর GD-এর মাধ্যমে)।", "آلے نے انکار کر دیا: یہ راستہ شائع شدہ فولڈر سے باہر ہے (جواب GD کے ذریعے)۔", "设备已拒绝：此路径位于已发布文件夹之外（通过 GD 回复）。")
        Add("Папка защищена PIN-кодом, через GD она не открывается.", "The folder is protected by a PIN and does not open via GD.", "Папку захищено PIN-кодом, через GD вона не відкривається.", "Der Ordner ist durch eine PIN geschützt und lässt sich über GD nicht öffnen.", "La cartella è protetta da PIN e non si apre tramite GD.", "La carpeta está protegida con PIN y no se abre a través de GD.", "Le dossier est protégé par un code PIN et ne s'ouvre pas via GD.", "A pasta é protegida por PIN e não abre pelo GD.", "المجلد محمي برمز PIN ولا يُفتح عبر GD.", "फ़ोल्डर PIN से सुरक्षित है और GD के माध्यम से नहीं खुलता।", "ফোল্ডারটি PIN দিয়ে সুরক্ষিত, GD-এর মাধ্যমে এটি খোলে না।", "فولڈر PIN سے محفوظ ہے اور GD کے ذریعے نہیں کھلتا۔", "此文件夹受 PIN 保护，无法通过 GD 打开。")
        Add("Файл или список слишком велик для передачи через GD.", "The file or list is too large to transfer via GD.", "Файл або список завеликий для передавання через GD.", "Die Datei oder Liste ist zu groß für die Übertragung über GD.", "Il file o l'elenco è troppo grande per il trasferimento tramite GD.", "El archivo o la lista es demasiado grande para transferirlo a través de GD.", "Le fichier ou la liste est trop volumineux pour être transféré via GD.", "O arquivo ou a lista é grande demais para transferir pelo GD.", "الملف أو القائمة أكبر من أن يُنقل عبر GD.", "फ़ाइल या सूची GD के माध्यम से स्थानांतरण के लिए बहुत बड़ी है।", "ফাইল বা তালিকাটি GD-এর মাধ্যমে স্থানান্তরের জন্য খুব বড়।", "فائل یا فہرست GD کے ذریعے منتقلی کے لیے بہت بڑی ہے۔", "文件或列表过大，无法通过 GD 传输。")
        Add("На Google Drive закончилось место, запрос через GD не отправлен.", "Google Drive is out of space, the request via GD was not sent.", "На Google Drive закінчилося місце, запит через GD не надіслано.", "Auf Google Drive ist kein Speicherplatz mehr frei, die Anfrage über GD wurde nicht gesendet.", "Lo spazio su Google Drive è esaurito, la richiesta tramite GD non è stata inviata.", "No queda espacio en Google Drive, la solicitud a través de GD no se envió.", "Google Drive n'a plus d'espace libre, la demande via GD n'a pas été envoyée.", "O Google Drive está sem espaço, a solicitação pelo GD não foi enviada.", "نفدت المساحة على Google Drive، ولم يُرسل الطلب عبر GD.", "Google Drive पर जगह समाप्त हो गई है, GD के माध्यम से अनुरोध नहीं भेजा गया।", "Google Drive-এ জায়গা শেষ হয়ে গেছে, GD-এর মাধ্যমে অনুরোধ পাঠানো হয়নি।", "Google Drive پر جگہ ختم ہو گئی ہے، GD کے ذریعے درخواست نہیں بھیجی گئی۔", "Google Drive 空间已满，未通过 GD 发送请求。")
        Add("Нет связи с Google Drive: войдите в Share Manager или проверьте сеть.", "No connection to Google Drive: sign in to Share Manager or check the network.", "Немає зв'язку з Google Drive: увійдіть у Share Manager або перевірте мережу.", "Keine Verbindung zu Google Drive: Melden Sie sich im Share Manager an oder prüfen Sie das Netzwerk.", "Nessuna connessione a Google Drive: accedi in Share Manager o controlla la rete.", "Sin conexión con Google Drive: inicia sesión en Share Manager o comprueba la red.", "Pas de connexion à Google Drive : connectez-vous dans Share Manager ou vérifiez le réseau.", "Sem conexão com o Google Drive: entre no Share Manager ou verifique a rede.", "لا يوجد اتصال بـ Google Drive: سجّل الدخول في Share Manager أو تحقق من الشبكة.", "Google Drive से कनेक्शन नहीं है: Share Manager में साइन इन करें या नेटवर्क जाँचें।", "Google Drive-এর সাথে সংযোগ নেই: Share Manager-এ সাইন ইন করুন বা নেটওয়ার্ক পরীক্ষা করুন।", "Google Drive سے رابطہ نہیں ہے: Share Manager میں سائن ان کریں یا نیٹ ورک چیک کریں۔", "无法连接 Google Drive：请在 Share Manager 中登录或检查网络。")
        Add("Другое устройство не публикует эту папку через GD.", "The other device does not publish this folder via GD.", "Інший пристрій не публікує цю папку через GD.", "Das andere Gerät veröffentlicht diesen Ordner nicht über GD.", "L'altro dispositivo non pubblica questa cartella tramite GD.", "El otro dispositivo no publica esta carpeta a través de GD.", "L'autre appareil ne publie pas ce dossier via GD.", "O outro dispositivo não publica esta pasta pelo GD.", "الجهاز الآخر لا ينشر هذا المجلد عبر GD.", "दूसरा डिवाइस इस फ़ोल्डर को GD के माध्यम से प्रकाशित नहीं करता।", "অন্য ডিভাইসটি এই ফোল্ডারটি GD-এর মাধ্যমে প্রকাশ করে না।", "دوسرا آلہ یہ فولڈر GD کے ذریعے شائع نہیں کرتا۔", "另一台设备未通过 GD 发布此文件夹。")
        Add("Ответ через GD пришёл повреждённым.", "The answer via GD arrived damaged.", "Відповідь через GD надійшла пошкодженою.", "Die Antwort über GD kam beschädigt an.", "La risposta tramite GD è arrivata danneggiata.", "La respuesta a través de GD llegó dañada.", "La réponse via GD est arrivée endommagée.", "A resposta pelo GD chegou danificada.", "وصل الرد عبر GD تالفًا.", "GD के माध्यम से आया उत्तर क्षतिग्रस्त था।", "GD-এর মাধ্যমে আসা উত্তরটি ক্ষতিগ্রস্ত ছিল।", "GD کے ذریعے آیا جواب خراب تھا۔", "通过 GD 收到的回复已损坏。")
        Add("Слишком много запросов через GD, повторите чуть позже.", "Too many requests via GD, try again a little later.", "Забагато запитів через GD, повторіть трохи пізніше.", "Zu viele Anfragen über GD, versuchen Sie es etwas später noch einmal.", "Troppe richieste tramite GD, riprova tra poco.", "Demasiadas solicitudes a través de GD, inténtalo de nuevo un poco más tarde.", "Trop de demandes via GD, réessayez un peu plus tard.", "Muitas solicitações pelo GD, tente novamente um pouco mais tarde.", "طلبات كثيرة جدًا عبر GD، أعد المحاولة بعد قليل.", "GD के माध्यम से बहुत अधिक अनुरोध हैं, थोड़ी देर बाद फिर प्रयास करें।", "GD-এর মাধ্যমে খুব বেশি অনুরোধ, একটু পরে আবার চেষ্টা করুন।", "GD کے ذریعے بہت زیادہ درخواستیں ہیں، تھوڑی دیر بعد دوبارہ کوشش کریں۔", "通过 GD 的请求过多，请稍后重试。")
        Add("Устройство ответило через GD.", "The device answered via GD.", "Пристрій відповів через GD.", "Das Gerät hat über GD geantwortet.", "Il dispositivo ha risposto tramite GD.", "El dispositivo respondió a través de GD.", "L'appareil a répondu via GD.", "O dispositivo respondeu pelo GD.", "استجاب الجهاز عبر GD.", "डिवाइस ने GD के माध्यम से उत्तर दिया।", "ডিভাইসটি GD-এর মাধ্যমে উত্তর দিয়েছে।", "آلے نے GD کے ذریعے جواب دیا۔", "设备已通过 GD 回复。")
        Add("заблокировано: PIN-код через GD не передаётся", "locked: a PIN does not travel via GD", "заблоковано: PIN-код через GD не передається", "gesperrt: Eine PIN wird nicht über GD übertragen", "bloccata: il PIN non viene trasmesso tramite GD", "bloqueada: el PIN no se transmite a través de GD", "verrouillé : le code PIN ne passe pas via GD", "bloqueada: o PIN não é transmitido pelo GD", "مقفل: لا يُنقل رمز PIN عبر GD", "लॉक है: PIN GD के माध्यम से नहीं भेजा जाता", "লক করা: PIN GD-এর মাধ্যমে পাঠানো হয় না", "مقفل: PIN GD کے ذریعے نہیں بھیجا جاتا", "已锁定：PIN 不通过 GD 传递")
        Add("Папку, подключённую через GD, нельзя изменить - только удалить.", "A folder attached via GD cannot be changed - only removed.", "Папку, підключену через GD, не можна змінити - лише видалити.", "Ein über GD verbundener Ordner lässt sich nicht ändern - nur entfernen.", "Una cartella collegata tramite GD non può essere modificata - solo rimossa.", "Una carpeta conectada a través de GD no se puede cambiar - solo eliminar.", "Un dossier connecté via GD ne peut pas être modifié - seulement supprimé.", "Uma pasta conectada pelo GD não pode ser alterada - apenas removida.", "لا يمكن تغيير مجلد مرتبط عبر GD - يمكن حذفه فقط.", "GD के माध्यम से जुड़े फ़ोल्डर को बदला नहीं जा सकता - केवल हटाया जा सकता है।", "GD-এর মাধ্যমে সংযুক্ত ফোল্ডার পরিবর্তন করা যায় না - শুধু সরানো যায়।", "GD کے ذریعے منسلک فولڈر کو تبدیل نہیں کیا جا سکتا - صرف ہٹایا جا سکتا ہے۔", "通过 GD 连接的文件夹无法更改 - 只能删除。")
        Add("Папку, подключённую через GD, нельзя экспортировать: у неё нет адреса.", "A folder attached via GD cannot be exported: it has no address.", "Папку, підключену через GD, не можна експортувати: вона не має адреси.", "Ein über GD verbundener Ordner lässt sich nicht exportieren: Er hat keine Adresse.", "Una cartella collegata tramite GD non può essere esportata: non ha un indirizzo.", "Una carpeta conectada a través de GD no se puede exportar: no tiene dirección.", "Un dossier connecté via GD ne peut pas être exporté : il n'a pas d'adresse.", "Uma pasta conectada pelo GD não pode ser exportada: ela não tem endereço.", "لا يمكن تصدير مجلد مرتبط عبر GD: ليس له عنوان.", "GD के माध्यम से जुड़े फ़ोल्डर को निर्यात नहीं किया जा सकता: उसका कोई पता नहीं है।", "GD-এর মাধ্যমে সংযুক্ত ফোল্ডার রপ্তানি করা যায় না: এর কোনো ঠিকানা নেই।", "GD کے ذریعے منسلک فولڈر برآمد نہیں کیا جا سکتا: اس کا کوئی پتہ نہیں ہے۔", "通过 GD 连接的文件夹无法导出：它没有地址。")
        Add("Сервер обмена изменился - подключение отменено. Попросите новую ссылку или проверьте настройки сервера.", "The exchange server changed - the connection was cancelled. Ask for a new link or check the server settings.", "Сервер обміну змінився - підключення скасовано. Попросіть нове посилання або перевірте налаштування сервера.", "Der Austauschserver hat sich geändert - die Verbindung wurde abgebrochen. Bitten Sie um einen neuen Link oder prüfen Sie die Servereinstellungen.", "Il server di scambio è cambiato - la connessione è stata annullata. Chiedi un nuovo link o controlla le impostazioni del server.", "El servidor de intercambio cambió - se canceló la conexión. Pide un nuevo enlace o revisa los ajustes del servidor.", "Le serveur d'échange a changé - la connexion a été annulée. Demandez un nouveau lien ou vérifiez les paramètres du serveur.", "O servidor de troca mudou - a conexão foi cancelada. Peça um novo link ou verifique as configurações do servidor.", "تغيّر خادم التبادل - أُلغي الاتصال. اطلب رابطًا جديدًا أو تحقق من إعدادات الخادم.", "एक्सचेंज सर्वर बदल गया - कनेक्शन रद्द कर दिया गया। नया लिंक माँगें या सर्वर की सेटिंग जाँचें।", "এক্সচেঞ্জ সার্ভার বদলে গেছে - সংযোগ বাতিল করা হয়েছে। নতুন লিংক চান বা সার্ভারের সেটিংস পরীক্ষা করুন।", "ایکسچینج سرور بدل گیا - کنکشن منسوخ کر دیا گیا۔ نیا لنک مانگیں یا سرور کی ترتیبات چیک کریں۔", "交换服务器已变更 - 连接已取消。请索取新链接或检查服务器设置。")
        ' viewer remote folder surface with clickable subfolders, Up, and bounded include-subfolders (FMSWIN-1503)
        Add("Подпапок: {0}",
            "Subfolders: {0}",
            "Підпапок: {0}",
            "Unterordner: {0}",
            "Sottocartelle: {0}",
            "Subcarpetas: {0}",
            "Sous-dossiers : {0}",
            "Subpastas: {0}",
            "المجلدات الفرعية: {0}",
            "सबफ़ोल्डर: {0}",
            "সাবফোল্ডার: {0}",
            "ذیلی فولڈرز: {0}",
            "子文件夹：{0}")
        Add("В этой папке нет файлов, но есть подпапки: {0}. Выберите папку ниже.",
            "There are no files in this folder, but there are subfolders: {0}. Choose a folder below.",
            "У цій папці немає файлів, але є підпапки: {0}. Виберіть папку нижче.",
            "Dieser Ordner enthält keine Dateien, aber Unterordner: {0}. Wählen Sie unten einen Ordner.",
            "Questa cartella non contiene file, ma ha sottocartelle: {0}. Scegli una cartella qui sotto.",
            "Esta carpeta no tiene archivos, pero contiene subcarpetas: {0}. Elige una carpeta abajo.",
            "Ce dossier ne contient aucun fichier, mais il contient des sous-dossiers : {0}. Choisissez un dossier ci-dessous.",
            "Esta pasta não tem arquivos, mas tem subpastas: {0}. Escolha uma pasta abaixo.",
            "لا توجد ملفات في هذا المجلد، لكن توجد مجلدات فرعية: {0}. اختر مجلدًا أدناه.",
            "इस फ़ोल्डर में कोई फ़ाइल नहीं है, लेकिन सबफ़ोल्डर हैं: {0}। नीचे एक फ़ोल्डर चुनें।",
            "এই ফোল্ডারে কোনো ফাইল নেই, তবে সাবফোল্ডার রয়েছে: {0}। নিচে একটি ফোল্ডার বেছে নিন।",
            "اس فولڈر میں کوئی فائل نہیں ہے، لیکن ذیلی فولڈرز موجود ہیں: {0}۔ نیچے سے ایک فولڈر منتخب کریں۔",
            "此文件夹中没有文件，但有 {0} 个子文件夹。请在下方选择一个文件夹。")
        Add("В этой папке нет файлов, но есть подпапки: {0}. Выберите папку выше.",
            "There are no files in this folder, but there are subfolders: {0}. Choose a folder above.",
            "У цій папці немає файлів, але є підпапки: {0}. Виберіть папку вище.",
            "Dieser Ordner enthält keine Dateien, aber Unterordner: {0}. Wählen Sie oben einen Ordner.",
            "Questa cartella non contiene file, ma contiene sottocartelle: {0}. Scegli una cartella sopra.",
            "Esta carpeta no tiene archivos, pero tiene subcarpetas: {0}. Elige una carpeta arriba.",
            "Ce dossier ne contient aucun fichier, mais contient des sous-dossiers : {0}. Choisissez un dossier ci-dessus.",
            "Esta pasta não tem arquivos, mas tem subpastas: {0}. Escolha uma pasta acima.",
            "لا توجد ملفات في هذا المجلد، لكن توجد مجلدات فرعية: {0}. اختر مجلدًا أعلاه.",
            "इस फ़ोल्डर में कोई फ़ाइल नहीं है, लेकिन सबफ़ोल्डर हैं: {0}। ऊपर कोई फ़ोल्डर चुनें।",
            "এই ফোল্ডারে কোনো ফাইল নেই, তবে সাবফোল্ডার আছে: {0}। উপরের তালিকা থেকে একটি ফোল্ডার বেছে নিন।",
            "اس فولڈر میں کوئی فائل نہیں ہے، لیکن ذیلی فولڈرز ہیں: {0}۔ اوپر سے کوئی فولڈر منتخب کریں۔",
            "此文件夹中没有文件，但有子文件夹：{0}。请从上方选择一个文件夹。")
        Add("В папке и проверенных подпапках нет файлов для показа. Выберите подпапку ниже ({0}).",
            "No files to show in this folder or the checked subfolders. Choose a subfolder below ({0}).",
            "У папці та перевірених підпапках немає файлів для показу. Виберіть підпапку нижче ({0}).",
            "In diesem Ordner und den geprüften Unterordnern gibt es keine anzuzeigenden Dateien. Wählen Sie unten einen Unterordner ({0}).",
            "Nessun file da mostrare in questa cartella o nelle sottocartelle controllate. Scegli una sottocartella qui sotto ({0}).",
            "No hay archivos para mostrar en esta carpeta ni en las subcarpetas revisadas. Elige una subcarpeta abajo ({0}).",
            "Aucun fichier à afficher dans ce dossier ni dans les sous-dossiers vérifiés. Choisissez un sous-dossier ci-dessous ({0}).",
            "Nenhum arquivo para mostrar nesta pasta ou nas subpastas verificadas. Escolha uma subpasta abaixo ({0}).",
            "لا توجد ملفات للعرض في هذا المجلد أو المجلدات الفرعية التي تم فحصها. اختر مجلدًا فرعيًا أدناه ({0}).",
            "इस फ़ोल्डर या जाँचे गए सबफ़ोल्डर में दिखाने के लिए कोई फ़ाइल नहीं है। नीचे एक सबफ़ोल्डर चुनें ({0})।",
            "এই ফোল্ডার বা পরীক্ষা করা সাবফোল্ডারগুলোতে দেখানোর মতো কোনো ফাইল নেই। নিচে একটি সাবফোল্ডার বেছে নিন ({0})।",
            "اس فولڈر یا چیک کیے گئے ذیلی فولڈرز میں دکھانے کے لیے کوئی فائل نہیں ہے۔ نیچے سے ایک ذیلی فولڈر منتخب کریں ({0})۔",
            "此文件夹及已检查的子文件夹中没有可显示的文件。请在下方选择一个子文件夹（{0}）。")
        Add("Подпапок: {0}. Выберите папку ниже, чтобы открыть её.",
            "Subfolders: {0}. Choose a folder below to open it.",
            "Підпапок: {0}. Виберіть папку нижче, щоб відкрити її.",
            "Unterordner: {0}. Wählen Sie unten einen Ordner, um ihn zu öffnen.",
            "Sottocartelle: {0}. Scegli una cartella qui sotto per aprirla.",
            "Subcarpetas: {0}. Elige una carpeta abajo para abrirla.",
            "Sous-dossiers : {0}. Choisissez un dossier ci-dessous pour l'ouvrir.",
            "Subpastas: {0}. Escolha uma pasta abaixo para abri-la.",
            "المجلدات الفرعية: {0}. اختر مجلدًا أدناه لفتحه.",
            "सबफ़ोल्डर: {0}। इसे खोलने के लिए नीचे एक फ़ोल्डर चुनें।",
            "সাবফোল্ডার: {0}। এটি খুলতে নিচে একটি ফোল্ডার বেছে নিন।",
            "ذیلی فولڈرز: {0}۔ اسے کھولنے کے لیے نیچے ایک فولڈر منتخب کریں۔",
            "子文件夹：{0}。请在下方选择一个文件夹以打开。")
        Add("Показать файлы из подпапок",
            "Show files from subfolders",
            "Показати файли з підпапок",
            "Dateien aus Unterordnern anzeigen",
            "Mostra file dalle sottocartelle",
            "Mostrar archivos de subcarpetas",
            "Afficher les fichiers des sous-dossiers",
            "Mostrar arquivos de subpastas",
            "إظهار الملفات من المجلدات الفرعية",
            "सबफ़ोल्डर की फ़ाइलें दिखाएँ",
            "সাবফোল্ডারের ফাইল দেখান",
            "ذیلی فولڈرز کی فائلیں دکھائیں",
            "显示子文件夹中的文件")
        Add("Только эта папка",
            "This folder only",
            "Лише ця папка",
            "Nur dieser Ordner",
            "Solo questa cartella",
            "Solo esta carpeta",
            "Ce dossier uniquement",
            "Somente esta pasta",
            "هذا المجلد فقط",
            "केवल यह फ़ोल्डर",
            "শুধু এই ফোল্ডার",
            "صرف یہ فولڈر",
            "仅此文件夹")
        Add("Показаны файлы из подпапок с ограничением ({0}). Откройте нужную подпапку для полного списка",
            "Showing files from subfolders with a limit ({0}). Open a specific subfolder for the full list",
            "Показано файли з підпапок з обмеженням ({0}). Відкрийте потрібну підпапку для повного списку",
            "Dateien aus Unterordnern werden mit Limit angezeigt ({0}). Öffnen Sie einen bestimmten Unterordner für die vollständige Liste",
            "Mostrati i file dalle sottocartelle con un limite ({0}). Apri una sottocartella specifica per l'elenco completo",
            "Mostrando archivos de subcarpetas con límite ({0}). Abre una subcarpeta concreta para ver la lista completa",
            "Fichiers des sous-dossiers affichés avec une limite ({0}). Ouvrez un sous-dossier précis pour la liste complète",
            "Mostrando arquivos de subpastas com limite ({0}). Abra uma subpasta específica para ver a lista completa",
            "تظهر الملفات من المجلدات الفرعية بحد أقصى ({0}). افتح مجلدًا فرعيًا محددًا لعرض القائمة الكاملة",
            "सबफ़ोल्डर की फ़ाइलें सीमा के साथ दिखाई जा रही हैं ({0})। पूरी सूची के लिए कोई विशिष्ट सबफ़ोल्डर खोलें",
            "সাবফোল্ডারের ফাইল সীমার মধ্যে দেখানো হচ্ছে ({0})। সম্পূর্ণ তালিকার জন্য নির্দিষ্ট সাবফোল্ডার খুলুন",
            "ذیلی فولڈرز کی فائلیں حد کے ساتھ دکھائی جا رہی ہیں ({0})۔ مکمل فہرست کے لیے کوئی مخصوص ذیلی فولڈر کھولیں",
            "已按上限显示子文件夹中的文件（{0}）。请打开指定子文件夹以查看完整列表")
        Add("Открытие папки «{0}»..",
            "Opening folder «{0}»..",
            "Відкриття папки «{0}»..",
            "Ordner «{0}» wird geöffnet..",
            "Apertura della cartella «{0}»..",
            "Abriendo carpeta «{0}»..",
            "Ouverture du dossier «{0}»..",
            "Abrindo a pasta «{0}»..",
            "جارٍ فتح المجلد «{0}»..",
            "फ़ोल्डर «{0}» खुल रहा है..",
            "ফোল্ডার «{0}» খোলা হচ্ছে..",
            "فولڈر «{0}» کھولا جا رہا ہے..",
            "正在打开文件夹「{0}」..")
        ' remote peer folder browser dialog (FMSWIN-1502)
        Add("Путь", "Path", "Шлях", "Pfad", "Percorso", "Ruta", "Chemin", "Caminho",
            "المسار", "पथ", "পাথ", "راستہ", "路径")
        Add("Войти", "Enter", "Увійти", "Hineingehen", "Entra", "Entrar", "Entrer", "Entrar",
            "دخول", "अंदर जाएँ", "ভেতরে যান", "اندر جائیں", "进入")
        Add("Примечание", "Notes", "Примітка", "Hinweis", "Nota", "Nota", "Remarque", "Observação",
            "ملاحظة", "नोट", "মন্তব্য", "نوٹ", "说明")
        Add("Вы уже в списке общих папок.",
            "You are already at the shared folders list.",
            "Ви вже у списку спільних папок.",
            "Sie befinden sich bereits in der Liste der freigegebenen Ordner.",
            "Sei già nell'elenco delle cartelle condivise.",
            "Ya estás en la lista de carpetas compartidas.",
            "Vous êtes déjà dans la liste des dossiers partagés.",
            "Você já está na lista de pastas compartilhadas.",
            "أنت بالفعل في قائمة المجلدات المشتركة.",
            "आप पहले से ही साझा फ़ोल्डरों की सूची में हैं।",
            "আপনি ইতিমধ্যেই শেয়ার করা ফোল্ডারের তালিকায় আছেন।",
            "آپ پہلے ہی شیئر کیے گئے فولڈرز کی فہرست میں ہیں۔",
            "您已位于共享文件夹列表中。")
        Add("Выберите папку в списке.",
            "Select a folder in the list.",
            "Виберіть папку у списку.",
            "Wählen Sie einen Ordner in der Liste.",
            "Seleziona una cartella nell'elenco.",
            "Selecciona una carpeta de la lista.",
            "Sélectionnez un dossier dans la liste.",
            "Selecione uma pasta na lista.",
            "اختر مجلدًا من القائمة.",
            "सूची में एक फ़ोल्डर चुनें।",
            "তালিকা থেকে একটি ফোল্ডার নির্বাচন করুন।",
            "فہرست میں سے ایک فولڈر منتخب کریں۔",
            "请在列表中选择一个文件夹。")
        Add("Дважды щёлкните папку, чтобы увидеть подпапки, или нажмите «Открыть».",
            "Double-click a folder to browse subfolders, or press «Open».",
            "Двічі клацніть папку, щоб побачити підпапки, або натисніть «Відкрити».",
            "Doppelklicken Sie auf einen Ordner für Unterordner oder drücken Sie «Öffnen».",
            "Fai doppio clic su una cartella per vedere le sottocartelle oppure premi «Apri».",
            "Haz doble clic en una carpeta para ver las subcarpetas o pulsa «Abrir».",
            "Double-cliquez sur un dossier pour parcourir les sous-dossiers ou appuyez sur «Ouvrir».",
            "Clique duas vezes em uma pasta para ver as subpastas ou pressione «Abrir».",
            "انقر مرتين على مجلد لتصفّح المجلدات الفرعية أو اضغط على «فتح».",
            "सबफ़ोल्डर देखने के लिए किसी फ़ोल्डर पर डबल-क्लिक करें या «खोलें» दबाएँ।",
            "সাবফোল্ডার দেখতে কোনো ফোল্ডারে ডাবল-ক্লিক করুন অথবা «খুলুন» চাপুন।",
            "ذیلی فولڈرز دیکھنے کے لیے کسی فولڈر پر ڈبل کلک کریں یا «کھولیں» دبائیں۔",
            "双击文件夹可浏览子文件夹，或单击「打开」。")
        Add("В этой папке нет файлов и подпапок.",
            "There are no files or subfolders in this folder.",
            "У цій папці немає файлів і підпапок.",
            "Dieser Ordner enthält keine Dateien und keine Unterordner.",
            "Questa cartella non contiene file né sottocartelle.",
            "No hay archivos ni subcarpetas en esta carpeta.",
            "Ce dossier ne contient ni fichiers ni sous-dossiers.",
            "Não há arquivos nem subpastas nesta pasta.",
            "لا توجد ملفات أو مجلدات فرعية في هذا المجلد.",
            "इस फ़ोल्डर में कोई फ़ाइल या सबफ़ोल्डर नहीं है।",
            "এই ফোল্ডারে কোনো ফাইল বা সাবফোল্ডার নেই।",
            "اس فولڈر میں کوئی فائل یا ذیلی فولڈر نہیں ہے۔",
            "此文件夹中没有文件或子文件夹。")
        Add("Файлов: {0}, подпапок: {1}. Нажмите «Открыть», чтобы открыть эту папку.",
            "Files: {0}, subfolders: {1}. Press «Open» to open this folder.",
            "Файлів: {0}, підпапок: {1}. Натисніть «Відкрити», щоб відкрити цю папку.",
            "Dateien: {0}, Unterordner: {1}. Drücken Sie «Öffnen», um diesen Ordner zu öffnen.",
            "File: {0}, sottocartelle: {1}. Premi «Apri» per aprire questa cartella.",
            "Archivos: {0}, subcarpetas: {1}. Pulsa «Abrir» para abrir esta carpeta.",
            "Fichiers : {0}, sous-dossiers : {1}. Appuyez sur «Ouvrir» pour ouvrir ce dossier.",
            "Arquivos: {0}, subpastas: {1}. Pressione «Abrir» para abrir esta pasta.",
            "الملفات: {0}، المجلدات الفرعية: {1}. اضغط على «فتح» لفتح هذا المجلد.",
            "फ़ाइलें: {0}, सबफ़ोल्डर: {1}। इस फ़ोल्डर को खोलने के लिए «खोलें» दबाएँ।",
            "ফাইল: {0}, সাবফোল্ডার: {1}। এই ফোল্ডারটি খুলতে «খুলুন» চাপুন।",
            "فائلیں: {0}، ذیلی فولڈرز: {1}۔ اس فولڈر کو کھولنے کے لیے «کھولیں» دبائیں۔",
            "文件：{0}，子文件夹：{1}。单击「打开」打开此文件夹。")
        Add("Файлов: {0}. Нажмите «Открыть», чтобы открыть эту папку.",
            "Files: {0}. Press «Open» to open this folder.",
            "Файлів: {0}. Натисніть «Відкрити», щоб відкрити цю папку.",
            "Dateien: {0}. Drücken Sie «Öffnen», um diesen Ordner zu öffnen.",
            "File: {0}. Premi «Apri» per aprire questa cartella.",
            "Archivos: {0}. Pulsa «Abrir» para abrir esta carpeta.",
            "Fichiers : {0}. Appuyez sur «Ouvrir» pour ouvrir ce dossier.",
            "Arquivos: {0}. Pressione «Abrir» para abrir esta pasta.",
            "الملفات: {0}. اضغط على «فتح» لفتح هذا المجلد.",
            "फ़ाइलें: {0}। इस फ़ोल्डर को खोलने के लिए «खोलें» दबाएँ।",
            "ফাইল: {0}। এই ফোল্ডারটি খুলতে «খুলুন» চাপুন।",
            "فائلیں: {0}۔ اس فولڈر کو کھولنے کے لیے «کھولیں» دبائیں۔",
            "文件：{0}。单击「打开」打开此文件夹。")
        Add("Файлов: {0}. Подпапок нет - нажмите «Открыть», чтобы просмотреть файлы.",
            "Files: {0}. No subfolders - press «Open» to view the files.",
            "Файлів: {0}. Підпапок немає - натисніть «Відкрити», щоб переглянути файли.",
            "Dateien: {0}. Keine Unterordner - drücken Sie «Öffnen», um die Dateien anzusehen.",
            "File: {0}. Nessuna sottocartella - premi «Apri» per vedere i file.",
            "Archivos: {0}. No hay subcarpetas - pulsa «Abrir» para ver los archivos.",
            "Fichiers : {0}. Aucun sous-dossier - appuyez sur «Ouvrir» pour voir les fichiers.",
            "Arquivos: {0}. Sem subpastas - pressione «Abrir» para ver os arquivos.",
            "الملفات: {0}. لا توجد مجلدات فرعية - اضغط على «فتح» لعرض الملفات.",
            "फ़ाइलें: {0}। कोई सबफ़ोल्डर नहीं - फ़ाइलें देखने के लिए «खोलें» दबाएँ।",
            "ফাইল: {0}। কোনো সাবফোল্ডার নেই - ফাইলগুলো দেখতে «খুলুন» চাপুন।",
            "فائلیں: {0}۔ کوئی ذیلی فولڈر نہیں - فائلیں دیکھنے کے لیے «کھولیں» دبائیں۔",
            "文件：{0}。没有子文件夹 - 单击「打开」查看文件。")
        Add("Нет доступа к папке «{0}»: {1}",
            "Cannot access folder «{0}»: {1}",
            "Немає доступу до папки «{0}»: {1}",
            "Kein Zugriff auf Ordner «{0}»: {1}",
            "Impossibile accedere alla cartella «{0}»: {1}",
            "No se puede acceder a la carpeta «{0}»: {1}",
            "Impossible d'accéder au dossier «{0}» : {1}",
            "Não é possível acessar a pasta «{0}»: {1}",
            "تعذّر الوصول إلى المجلد «{0}»: {1}",
            "फ़ोल्डर «{0}» तक पहुँच नहीं मिली: {1}",
            "«{0}» ফোল্ডারে অ্যাক্সেস করা যায়নি: {1}",
            "فولڈر «{0}» تک رسائی نہیں ملی: {1}",
            "无法访问文件夹「{0}」：{1}")
        Add("Не удалось открыть папку «{0}»: нет доступа.",
            "Could not open folder «{0}»: access denied.",
            "Не вдалося відкрити папку «{0}»: немає доступу.",
            "Ordner «{0}» konnte nicht geöffnet werden: Zugriff verweigert.",
            "Impossibile aprire la cartella «{0}»: accesso negato.",
            "No se pudo abrir la carpeta «{0}»: acceso denegado.",
            "Impossible d'ouvrir le dossier «{0}» : accès refusé.",
            "Não foi possível abrir a pasta «{0}»: acesso negado.",
            "تعذّر فتح المجلد «{0}»: تم رفض الوصول.",
            "फ़ोल्डर «{0}» नहीं खुल सका: पहुँच अस्वीकृत।",
            "«{0}» ফোল্ডার খোলা যায়নি: অ্যাক্সেস প্রত্যাখ্যান করা হয়েছে।",
            "فولڈر «{0}» نہیں کھل سکا: رسائی مسترد کر دی گئی۔",
            "无法打开文件夹「{0}」：拒绝访问。")
        Add("Папка «{0}» не найдена.",
            "Folder «{0}» was not found.",
            "Папку «{0}» не знайдено.",
            "Ordner «{0}» wurde nicht gefunden.",
            "Cartella «{0}» non trovata.",
            "No se encontró la carpeta «{0}».",
            "Le dossier «{0}» est introuvable.",
            "A pasta «{0}» não foi encontrada.",
            "لم يُعثر على المجلد «{0}».",
            "फ़ोल्डर «{0}» नहीं मिला।",
            "«{0}» ফোল্ডারটি পাওয়া যায়নি।",
            "فولڈر «{0}» نہیں ملا۔",
            "未找到文件夹「{0}」。")
        Add("Элемент «{0}» не является папкой.",
            "Item «{0}» is not a folder.",
            "Елемент «{0}» не є папкою.",
            "Element «{0}» ist kein Ordner.",
            "L'elemento «{0}» non è una cartella.",
            "El elemento «{0}» no es una carpeta.",
            "L'élément «{0}» n'est pas un dossier.",
            "O item «{0}» não é uma pasta.",
            "العنصر «{0}» ليس مجلدًا.",
            "आइटम «{0}» फ़ोल्डर नहीं है।",
            "«{0}» আইটেমটি কোনো ফোল্ডার নয়।",
            "آئٹم «{0}» فولڈر نہیں ہے۔",
            "项目「{0}」不是文件夹。")
        Add("Включать подпапки",
            "Include subfolders",
            "Включати підпапки",
            "Unterordner einbeziehen",
            "Includi sottocartelle",
            "Incluir subcarpetas",
            "Inclure les sous-dossiers",
            "Incluir subpastas",
            "تضمين المجلدات الفرعية",
            "सबफ़ोल्डर शामिल करें",
            "সাবফোল্ডার অন্তর্ভুক্ত করুন",
            "ذیلی فولڈرز شامل کریں",
            "包括子文件夹")
        Add("До {0} уровней и не более {1} файлов, чтобы не сканировать весь диск целиком.",
            "Up to {0} levels and at most {1} files, to avoid scanning the whole drive.",
            "До {0} рівнів і не більше {1} файлів, щоб не сканувати весь диск цілком.",
            "Bis zu {0} Ebenen und höchstens {1} Dateien, um nicht das ganze Laufwerk zu durchsuchen.",
            "Fino a {0} livelli e al massimo {1} file, per non scansionare l'intera unità.",
            "Hasta {0} niveles y como máximo {1} archivos, para no escanear toda la unidad.",
            "Jusqu'à {0} niveaux et au plus {1} fichiers, afin de ne pas analyser tout le disque.",
            "Até {0} níveis e no máximo {1} arquivos, para não verificar a unidade inteira.",
            "حتى {0} مستويات وبحد أقصى {1} ملفًا، لتجنّب فحص القرص بالكامل.",
            "अधिकतम {0} स्तर और {1} फ़ाइलें, ताकि पूरा ड्राइव स्कैन न हो।",
            "সর্বোচ্চ {0} স্তর এবং {1}টি ফাইল, যাতে পুরো ড্রাইভ স্ক্যান না হয়।",
            "زیادہ سے زیادہ {0} سطحیں اور {1} فائلیں، تاکہ پورا ڈرائیو اسکین نہ ہو۔",
            "最多 {0} 层且不超过 {1} 个文件，以避免扫描整个驱动器。")
        Add("{0} - защищено PIN-кодом",
            "{0} - protected by PIN",
            "{0} - захищено PIN-кодом",
            "{0} - PIN-geschützt",
            "{0} - protetto da PIN",
            "{0} - protegido por PIN",
            "{0} - protégé par code PIN",
            "{0} - protegido por PIN",
            "{0} - محمي برمز PIN",
            "{0} - PIN से सुरक्षित",
            "{0} - PIN দ্বারা সুরক্ষিত",
            "{0} - PIN سے محفوظ",
            "{0} - 受 PIN 保护")
        ' remote folder loading sign and skipped file count parity (FMSWIN-1537)
        Add("Читаю папку на {0}..",
            "Reading the folder on {0}..",
            "Читаю папку на {0}..",
            "Ordner auf {0} wird gelesen..",
            "Lettura della cartella su {0}..",
            "Leyendo la carpeta en {0}..",
            "Lecture du dossier sur {0}..",
            "Lendo a pasta em {0}..",
            "جارٍ قراءة المجلد على {0}..",
            "{0} पर फ़ोल्डर पढ़ा जा रहा है..",
            "{0}-এ ফোল্ডার পড়া হচ্ছে..",
            "{0} پر فولڈر پڑھا جا رہا ہے..",
            "正在读取 {0} 上的文件夹..")
        Add("Читаю папку..",
            "Reading the folder..",
            "Читаю папку..",
            "Ordner wird gelesen..",
            "Lettura della cartella..",
            "Leyendo la carpeta..",
            "Lecture du dossier..",
            "Lendo a pasta..",
            "جارٍ قراءة المجلد..",
            "फ़ोल्डर पढ़ा जा रहा है..",
            "ফোল্ডার পড়া হচ্ছে..",
            "فولڈر پڑھا جا رہا ہے..",
            "正在读取文件夹..")
        Add("Файлов неизвестного типа: {0}",
            "Files of an unknown type: {0}",
            "Файлів невідомого типу: {0}",
            "Dateien unbekannten Typs: {0}",
            "File di tipo sconosciuto: {0}",
            "Archivos de tipo desconocido: {0}",
            "Fichiers de type inconnu : {0}",
            "Arquivos de tipo desconhecido: {0}",
            "ملفات من نوع غير معروف: {0}",
            "अज्ञात प्रकार की फ़ाइलें: {0}",
            "অজানা ধরনের ফাইল: {0}",
            "نامعلوم قسم کی فائلیں: {0}",
            "未知类型的文件：{0}")
        Add("Скрыто настройками документов: {0}",
            "Hidden by document settings: {0}",
            "Приховано налаштуваннями документів: {0}",
            "Durch Dokumenteinstellungen ausgeblendet: {0}",
            "Nascosti dalle impostazioni documenti: {0}",
            "Ocultos por la configuración de documentos: {0}",
            "Masqués par les paramètres de documents : {0}",
            "Ocultos pelas configurações de documentos: {0}",
            "مخفية بإعدادات المستندات: {0}",
            "दस्तावेज़ सेटिंग्स द्वारा छिपाई गई फ़ाइलें: {0}",
            "ডকুমেন্ট সেটিংস দ্বারা লুকানো ফাইল: {0}",
            "دستاویز کی ترتیبات سے چھپائی گئی فائلیں: {0}",
            "按文档设置隐藏的文件：{0}")
    End Sub
End Class
#End If
