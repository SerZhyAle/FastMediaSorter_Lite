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
        Add("проверка разрешения на чтение", "check reading permission", "перевірка дозволу на читання", "Leseberechtigung prüfen",
            "controllare il permesso di lettura", "comprobar el permiso de lectura", "vérifier l’autorisation de lecture", "verificar a permissão de leitura",
            "التحقق من إذن القراءة", "पढ़ने की अनुमति जाँचें", "পড়ার অনুমতি যাচাই করুন", "پڑھنے کی اجازت چیک کریں", "检查读取权限")
        Add("проверка подтверждения", "check confirmation", "перевірка підтвердження", "Bestätigung prüfen",
            "verificare la conferma", "comprobar la confirmación", "vérifier la confirmation", "verificar a confirmação",
            "التحقق من التأكيد", "पुष्टि की जाँच करें", "নিশ্চিতকরণ যাচাই করুন", "تصدیق چیک کریں", "检查确认")
        Add("Безопасные команды", "Safe commands", "Безпечні команди", "Sichere Befehle",
            "Comandi sicuri", "Comandos seguros", "Commandes sûres", "Comandos seguros",
            "أوامر آمنة", "सुरक्षित कमांड", "নিরাপদ কমান্ড", "محفوظ کمانڈز", "安全命令")
    End Sub
End Class
#End If
