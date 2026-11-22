#If Not NETFRAMEWORK Then
Option Strict On

Partial Public NotInheritable Class Localization
    Private Shared Sub AddRemoteControlStrings()
        Add("Команды с других устройств", "Commands from my other devices", "Команди з інших пристроїв", "Befehle von meinen anderen Geräten",
            "Comandi dagli altri miei dispositivi", "Comandos de mis otros dispositivos", "Commandes de mes autres appareils", "Comandos dos meus outros dispositivos",
            "أوامر من أجهزتي الأخرى", "मेरे अन्य डिवाइसों से कमांड", "আমার অন্য ডিভাইস থেকে কমান্ড", "میرے دوسرے آلات سے کمانڈز", "来自我其他设备的命令")
        Add("Принимать команды с моих других устройств", "Listen to commands from my other devices", "Приймати команди з моїх інших пристроїв", "Befehle von meinen anderen Geräten empfangen",
            "Ricevi comandi dagli altri miei dispositivi", "Recibir comandos de mis otros dispositivos", "Recevoir les commandes de mes autres appareils", "Receber comandos dos meus outros dispositivos",
            "استقبال الأوامر من أجهزتي الأخرى", "मेरे अन्य डिवाइसों से कमांड स्वीकार करें", "আমার অন্য ডিভাইস থেকে কমান্ড গ্রহণ করুন", "میرے دوسرے آلات سے کمانڈز وصول کریں", "接收来自我其他设备的命令")
        Add("Устройство для управления", "Controlling device", "Пристрій для керування", "Steuerndes Gerät",
            "Dispositivo di controllo", "Dispositivo de control", "Appareil de commande", "Dispositivo de controle",
            "جهاز التحكم", "नियंत्रक डिवाइस", "নিয়ন্ত্রণকারী ডিভাইস", "کنٹرول کرنے والا آلہ", "控制设备")
        Add("Разрешить управление с этого устройства", "Allow control from this device", "Дозволити керування з цього пристрою", "Steuerung von diesem Gerät erlauben",
            "Consenti il controllo da questo dispositivo", "Permitir el control desde este dispositivo", "Autoriser le contrôle depuis cet appareil", "Permitir controle a partir deste dispositivo",
            "السماح بالتحكم من هذا الجهاز", "इस डिवाइस से नियंत्रण की अनुमति दें", "এই ডিভাইস থেকে নিয়ন্ত্রণের অনুমতি দিন", "اس آلے سے کنٹرول کی اجازت دیں", "允许此设备控制")
        Add("Доступ закрыт", "No access", "Немає доступу", "Kein Zugriff",
            "Nessun accesso", "Sin acceso", "Aucun accès", "Sem acesso",
            "لا وصول", "पहुँच नहीं", "কোনো অ্যাক্সেস নেই", "رسائی نہیں", "无权限")
        Add("Спрашивать каждый раз", "Ask each time", "Запитувати щоразу", "Jedes Mal fragen",
            "Chiedi ogni volta", "Preguntar siempre", "Demander à chaque fois", "Perguntar sempre",
            "السؤال في كل مرة", "हर बार पूछें", "প্রতিবার জিজ্ঞাসা করুন", "ہر بار پوچھیں", "每次询问")
        Add("Разрешать всегда", "Always allow", "Завжди дозволяти", "Immer erlauben",
            "Consenti sempre", "Permitir siempre", "Toujours autoriser", "Permitir sempre",
            "السماح دائمًا", "हमेशा अनुमति दें", "সর্বদা অনুমতি দিন", "ہمیشہ اجازت دیں", "始终允许")
        Add("Последние команды", "Recent commands", "Останні команди", "Letzte Befehle",
            "Comandi recenti", "Comandos recientes", "Commandes récentes", "Comandos recentes",
            "الأوامر الأخيرة", "हाल की कमांड", "সাম্প্রতিক কমান্ড", "حالیہ کمانڈز", "最近的命令")
        Add("Команд пока нет.", "No commands yet.", "Команд ще немає.", "Bisher keine Befehle.",
            "Ancora nessun comando.", "Aún no hay comandos.", "Aucune commande pour le moment.", "Ainda não há comandos.",
            "لا توجد أوامر حتى الآن.", "अभी कोई कमांड नहीं है।", "এখনও কোনো কমান্ড নেই।", "ابھی کوئی کمانڈ نہیں ہے۔", "暂无命令。")
        Add("Войдите в один аккаунт обмена на обоих устройствах.", "Sign in to the same exchange account on both devices.", "Увійдіть в один обліковий запис обміну на обох пристроях.", "Melden Sie sich auf beiden Geräten beim selben Austauschkonto an.",
            "Accedi allo stesso account di scambio su entrambi i dispositivi.", "Inicia sesión en la misma cuenta de intercambio en ambos dispositivos.", "Connectez-vous au même compte d’échange sur les deux appareils.", "Entre na mesma conta de troca nos dois dispositivos.",
            "سجّل الدخول إلى حساب التبادل نفسه على الجهازين.", "दोनों डिवाइसों पर एक ही एक्सचेंज खाते में साइन इन करें।", "দুটি ডিভাইসেই একই এক্সচেঞ্জ অ্যাকাউন্টে সাইন ইন করুন।", "دونوں آلات پر اسی ایکسچینج اکاؤنٹ میں سائن ان کریں۔", "在两台设备上登录同一个交换账户。")
        Add("Не удалось сохранить изменения. Обновите список и попробуйте ещё раз.", "Changes could not be saved. Refresh the list and try again.", "Не вдалося зберегти зміни. Оновіть список і спробуйте ще раз.", "Die Änderungen konnten nicht gespeichert werden. Aktualisieren Sie die Liste und versuchen Sie es erneut.",
            "Impossibile salvare le modifiche. Aggiorna l’elenco e riprova.", "No se pudieron guardar los cambios. Actualiza la lista e inténtalo de nuevo.", "Enregistrement impossible. Actualisez la liste et réessayez.", "Não foi possível salvar as alterações. Atualize a lista e tente de novo.",
            "تعذّر حفظ التغييرات. حدّث القائمة وحاول مجددًا.", "बदलाव सहेजे नहीं जा सके। सूची रीफ़्रेश करके फिर कोशिश करें।", "পরিবর্তন সংরক্ষণ করা যায়নি। তালিকা রিফ্রেশ করে আবার চেষ্টা করুন।", "تبدیلیاں محفوظ نہیں ہو سکیں۔ فہرست تازہ کر کے دوبارہ کوشش کریں۔", "无法保存更改。刷新列表后重试。")
        Add("Не удалось открыть настройки. Обновите список и попробуйте ещё раз.", "Settings could not be opened. Refresh the list and try again.", "Не вдалося відкрити налаштування. Оновіть список і спробуйте ще раз.", "Die Einstellungen konnten nicht geöffnet werden. Aktualisieren Sie die Liste und versuchen Sie es erneut.",
            "Impossibile aprire le impostazioni. Aggiorna l’elenco e riprova.", "No se pudieron abrir los ajustes. Actualiza la lista e inténtalo de nuevo.", "Impossible d’ouvrir les paramètres. Actualisez la liste et réessayez.", "Não foi possível abrir as configurações. Atualize a lista e tente de novo.",
            "تعذّر فتح الإعدادات. حدّث القائمة وحاول مجددًا.", "सेटिंग नहीं खोली जा सकी। सूची रीफ़्रेश करके फिर कोशिश करें।", "সেটিংস খোলা যায়নি। তালিকা রিফ্রেশ করে আবার চেষ্টা করুন।", "ترتیبات نہیں کھل سکیں۔ فہرست تازہ کر کے دوبارہ کوشش کریں۔", "无法打开设置。刷新列表后重试。")
        Add("Разрешить", "Allow", "Дозволити", "Erlauben",
            "Consenti", "Permitir", "Autoriser", "Permitir",
            "سماح", "अनुमति दें", "অনুমতি দিন", "اجازت دیں", "允许")
        Add("неизвестное устройство", "unknown device", "невідомий пристрій", "unbekanntes Gerät",
            "dispositivo sconosciuto", "dispositivo desconocido", "appareil inconnu", "dispositivo desconhecido",
            "جهاز غير معروف", "अज्ञात डिवाइस", "অজানা ডিভাইস", "نامعلوم آلہ", "未知设备")
        Add("Устройство «{0}» просит выполнить на этом компьютере команду «{1}».", "Device «{0}» asks to run «{1}» on this computer.", "Пристрій «{0}» просить виконати на цьому комп’ютері команду «{1}».", "Das Gerät «{0}« möchte auf diesem Computer «{1}« ausführen.",
            "Il dispositivo «{0}» chiede di eseguire «{1}» su questo computer.", "El dispositivo «{0}» solicita ejecutar «{1}» en este equipo.", "L’appareil « {0} » demande d’exécuter « {1} » sur cet ordinateur.", "O dispositivo «{0}» pede para executar «{1}» neste computador.",
            "يطلب الجهاز «{0}» تنفيذ الأمر «{1}» على هذا الكمبيوتر.", "डिवाइस «{0}» इस कंप्यूटर पर «{1}» चलाने का अनुरोध करता है।", "ডিভাইস «{0}» এই কম্পিউটারে «{1}» চালানোর অনুরোধ করছে।", "آلہ »{0}« اس کمپیوٹر پر »{1}« چلانے کی درخواست کرتا ہے۔", "设备«{0}»请求在此电脑上运行«{1}»。")
        Add("Параметры команды", "Command arguments", "Параметри команди", "Befehlsargumente",
            "Argomenti del comando", "Argumentos del comando", "Arguments de la commande", "Argumentos do comando",
            "وسائط الأمر", "कमांड के आर्ग्युमेंट", "কমান্ডের আর্গুমেন্ট", "کمانڈ کے آرگیومنٹس", "命令参数")
        Add("Действие команды ({0}).", "Command category ({0}).", "Дія команди ({0}).", "Befehlskategorie ({0}).",
            "Categoria del comando ({0}).", "Tipo de comando ({0}).", "Catégorie de commande ({0}).", "Categoria do comando ({0}).",
            "فئة الأمر ({0}).", "कमांड की श्रेणी ({0})।", "কমান্ডের ধরন ({0})।", "کمانڈ کی قسم ({0})۔", "命令类别（{0}）。")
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
        Add("проверка разрешения на чтение", "check reading permission", "перевірка дозволу на читання", "Leseberechtigung prüfen",
            "controllare il permesso di lettura", "comprobar el permiso de lectura", "vérifier l’autorisation de lecture", "verificar a permissão de leitura",
            "التحقق من إذن القراءة", "पढ़ने की अनुमति जाँचें", "পড়ার অনুমতি যাচাই করুন", "پڑھنے کی اجازت چیک کریں", "检查读取权限")
        Add("проверка подтверждения", "check confirmation", "перевірка підтвердження", "Bestätigung prüfen",
            "verificare la conferma", "comprobar la confirmación", "vérifier la confirmation", "verificar a confirmação",
            "التحقق من التأكيد", "पुष्टि की जाँच करें", "নিশ্চিতকরণ যাচাই করুন", "تصدیق چیک کریں", "检查确认")
        Add("Безопасные команды", "Safe commands", "Безпечні команди", "Sichere Befehle",
            "Comandi sicuri", "Comandos seguros", "Commandes sûres", "Comandos seguros",
            "أوامر آمنة", "सुरक्षित कमांड", "নিরাপদ কমান্ড", "محفوظ کمانڈز", "安全命令")
        Add("читает ваши данные", "Reads your data", "читає ваші дані", "Liest Ihre Daten",
            "Legge i tuoi dati", "Lee tus datos", "Lit vos données", "Lê seus dados",
            "يقرأ بياناتك", "आपका डेटा पढ़ता है", "আপনার ডেটা পড়ে", "آپ کا ڈیٹا پڑھتا ہے", "读取您的数据")
        Add("изменяет ваши данные", "Changes your data", "змінює ваші дані", "Ändert Ihre Daten",
            "Modifica i tuoi dati", "Cambia tus datos", "Modifie vos données", "Altera seus dados",
            "يغيّر بياناتك", "आपका डेटा बदलता है", "আপনার ডেটা বদলায়", "آپ کا ڈیٹا بدلتا ہے", "修改您的数据")
        Add("передаёт данные с компьютера", "Sends data off this computer", "передає дані з комп’ютера", "Sendet Daten von diesem Computer",
            "Invia dati fuori da questo computer", "Envía datos fuera de este equipo", "Envoie des données hors de cet ordinateur", "Envia dados para fora deste computador",
            "يرسل البيانات من هذا الكمبيوتر", "इस कंप्यूटर से डेटा बाहर भेजता है", "এই কম্পিউটার থেকে ডেটা বাইরে পাঠায়", "اس کمپیوٹر سے ڈیٹا باہر بھیجتا ہے", "将数据发送到此电脑之外")
    End Sub
End Class
#End If
