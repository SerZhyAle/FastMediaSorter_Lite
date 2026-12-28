Option Strict On
' Columns: Russian key, en, uk, de, it, es, fr, pt, ar, hi, bn, ur, zh.
' FMSWIN-0942: the rows the scheduled engine calls that used to live in other Share Manager tables (overview,
' file transfer, kit shell). They moved here, not copied: the Share Manager imports every row of this table, so
' its own windows read the same keys and the count of its keys did not change.
Partial Friend NotInheritable Class ScheduledKitStrings
    Private Shared Sub AddEngineSharedStrings()
        Add("не запущено",
            "not started", "не запущено", "nicht gestartet", "non avviato",
            "no iniciado", "non démarré", "não iniciado", "لم يبدأ",
            "शुरू नहीं हुआ", "চালু হয়নি", "شروع نہیں ہوا", "未启动")
        Add("выключено",
            "off", "вимкнено", "aus", "disattivato",
            "desactivado", "désactivé", "desligado", "معطّل",
            "बंद", "বন্ধ", "بند", "已关闭")
        Add("Поток управления с сервером не подключён.",
            "The control stream to the exchange server is not connected.", "Потік керування із сервером обміну не підключено.",
            "Der Steuerungsstream zum Austauschserver ist nicht verbunden.", "Il flusso di controllo con il server di scambio non è connesso.",
            "El flujo de control con el servidor de intercambio no está conectado.", "Le flux de contrôle vers le serveur d'échange n'est pas connecté.",
            "O fluxo de controle com o servidor de troca não está conectado.", "تيار التحكم مع خادم التبادل غير متصل.",
            "एक्सचेंज सर्वर से नियंत्रण स्ट्रीम कनेक्ट नहीं है।", "এক্সচেঞ্জ সার্ভারের কন্ট্রোল স্ট্রিম সংযুক্ত নয়।",
            "ایکسچینج سرور کے ساتھ کنٹرول اسٹریم منسلک نہیں ہے۔", "尚未连接到交换服务器控制流。")
        Add("Отсутствует собственный ключ шифрования этого устройства.",
            "This device is missing its own sealing key.", "У цього пристрою відсутній власний ключ шифрування.",
            "Diesem Gerät fehlt der eigene Verschlüsselungsschlüssel.", "A questo dispositivo manca la propria chiave di crittografia.",
            "A este dispositivo le falta su propia clave de cifrado.", "Cet appareil ne dispose pas de sa propre clé de chiffrement.",
            "Este dispositivo não possui sua própria chave de criptografia.", "هذا الجهاز يفتقد مفتاح التشفير الخاص به.",
            "इस डिवाइस की अपनी एन्क्रिप्शन कुंजी उपलब्ध नहीं है।", "এই ডিভাইসটির নিজস্ব এনক্রিপশন কী অনুপস্থিত।",
            "اس آلے کی اپنی خفیہ کاری کلید غائب ہے۔", "此设备缺少自己的加密密钥。")
        Add("Расписание возобновлено.",
            "The schedule is resumed.", "Розклад відновлено.", "Der Zeitplan läuft wieder.",
            "La pianificazione è ripresa.", "La programación se ha reanudado.", "La planification a repris.",
            "O agendamento foi retomado.", "تم استئناف الجدول الزمني.",
            "शेड्यूल फिर से शुरू हो गया है।", "সময়সূচি আবার চালু হয়েছে।", "شیڈول دوبارہ شروع ہو گیا ہے۔", "计划已恢复。")
        Add("{0}: {1}",
            "{0}: {1}", "{0}: {1}", "{0}: {1}", "{0}: {1}",
            "{0}: {1}", "{0}: {1}", "{0}: {1}", "{0}: {1}",
            "{0}: {1}", "{0}: {1}", "{0}: {1}", "{0}: {1}")
        Add("Файлы",
            "Files", "Файли", "Dateien", "File",
            "Archivos", "Fichiers", "Arquivos", "ملفات",
            "फ़ाइलें", "ফাইল", "فائلیں", "文件")
        Add("Длительность",
            "Duration", "Тривалість", "Dauer", "Durata",
            "Duración", "Durée", "Duração", "المدة",
            "अवधि", "সময়কাল", "دورانیہ", "时长")
        Add("Запуск",
            "Trigger", "Запуск", "Auslöser", "Attivazione",
            "Activación", "Déclencheur", "Gatilho", "سبب التشغيل",
            "ट्रिगर", "ট্রিগার", "ٹریگر", "触发方式")
        Add("Открыть в Проводнике",
            "Open in Explorer", "Відкрити в Провіднику", "Im Explorer öffnen",
            "Apri in Esplora file", "Abrir en el Explorador", "Ouvrir dans l'Explorateur",
            "Abrir no Explorador", "فتح في المستكشف", "एक्सप्लोरर में खोलें",
            "এক্সপ্লোরারে খুলুন", "ایکسپلورر میں کھولیں", "在资源管理器中打开")
        Add("Путь не найден",
            "Path not found", "Шлях не знайдено", "Pfad nicht gefunden",
            "Percorso non trovato", "Ruta no encontrada", "Chemin introuvable",
            "Caminho não encontrado", "المسار غير موجود", "पथ नहीं मिला",
            "পথ পাওয়া যায়নি", "راستہ نہیں ملا", "未找到路径")
        Add("Диск",
            "Drive", "Диск", "Laufwerk", "Unità",
            "Unidad", "Lecteur", "Unidade", "محرك الأقراص",
            "ड्राइव", "ড্রাইভ", "ڈرائیو", "驱动器")
        Add("Пароль",
            "Password", "Пароль", "Passwort", "Password",
            "Contraseña", "Mot de passe", "Senha", "كلمة المرور",
            "पासवर्ड", "পাসওয়ার্ড", "پاس ورڈ", "密码")
        Add("Все файлы",
            "All files", "Усі файли", "Alle Dateien", "Tutti i file",
            "Todos los archivos", "Tous les fichiers", "Todos os arquivos", "كل الملفات",
            "सभी फ़ाइलें", "সব ফাইল", "تمام فائلیں", "所有文件")
        Add("Изображения",
            "Images", "Зображення", "Bilder", "Immagini",
            "Imágenes", "Images", "Imagens", "الصور",
            "छवियाँ", "ছবি", "تصاویر", "图片")
        Add("Видео",
            "Video", "Відео", "Video", "Video",
            "Vídeo", "Vidéo", "Vídeo", "فيديو",
            "वीडियो", "ভিডিও", "ویڈیو", "视频")
        Add("Аудио",
            "Audio", "Аудіо", "Audio", "Audio",
            "Audio", "Audio", "Áudio", "صوت",
            "ऑडियो", "অডিও", "آڈیو", "音频")
        Add("Документы",
            "Documents", "Документи", "Dokumente", "Documenti",
            "Documentos", "Documents", "Documentos", "المستندات",
            "दस्तावेज़", "নথি", "دستاویزات", "文档")
        Add("Обзор..",
            "Browse..", "Огляд..", "Durchsuchen..",
            "Sfoglia..", "Examinar..", "Parcourir..",
            "Procurar..", "استعراض..", "ब्राउज़ करें..",
            "ব্রাউজ করুন..", "براؤز کریں..", "浏览..")
        Add("Устройство",
            "Device", "Пристрій", "Gerät", "Dispositivo",
            "Dispositivo", "Appareil", "Dispositivo", "الجهاز",
            "डिवाइस", "ডিভাইস", "آلہ", "设备")
        Add("Открыть",
            "Open", "Відкрити", "Öffnen", "Apri",
            "Abrir", "Ouvrir", "Abrir", "فتح",
            "खोलें", "খুলুন", "کھولیں", "打开")
        Add("Создать операцию..",
            "Create an operation..", "Створити операцію..", "Operation erstellen..", "Crea un'operazione..",
            "Crear una operación..", "Créer une opération..", "Criar uma operação..", "إنشاء عملية..",
            "ऑपरेशन बनाएँ..", "অপারেশন তৈরি করুন..", "آپریشن بنائیں..", "创建操作..")
        Add("Закрыть",
            "Close", "Закрити", "Schließen", "Chiudi",
            "Cerrar", "Fermer", "Fechar", "إغلاق",
            "बंद करें", "বন্ধ করুন", "بند کریں", "关闭")
        Add("Только чтение",
            "Read-only", "Лише читання", "Schreibgeschützt", "Sola lettura",
            "Solo lectura", "Lecture seule", "Somente leitura", "للقراءة فقط",
            "केवल पढ़ने योग्य", "শুধু পঠনযোগ্য", "صرف پڑھنے کے لیے", "只读")
        Add("Включено",
            "On", "Увімкнено", "Ein", "Attivo",
            "Activado", "Activé", "Ativado", "مفعَّل",
            "चालू", "চালু", "چالو", "已开启")
        Add("Подробности",
            "Details", "Подробиці", "Details", "Dettagli",
            "Detalles", "Détails", "Detalhes", "التفاصيل",
            "विवरण", "বিস্তারিত", "تفصیلات", "详情")
    End Sub
End Class
