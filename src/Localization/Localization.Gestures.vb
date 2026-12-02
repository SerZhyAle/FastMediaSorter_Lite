#If Not NETFRAMEWORK Then
Option Strict On

' <summary>
' Strings of the mouse gestures over the picture and the video (FMSWIN-0386): the direction names, the action
' catalog, the assignment window, the settings rows and the three status lines. Mainline only, like the gestures.
'
' Columns after the Russian key: en, uk, de, it, es, fr, pt, ar, hi, bn, ur, zh.
' Never put a smart double quote in a literal - VB reads U+201C/U+201D as string delimiters; use «..» and 「..」.
' </summary>
Partial Public NotInheritable Class Localization

    Private Shared Sub AddGestureStrings()

        ' --- direction names (the gesture's display name joins two of them with a hyphen) ---

        Add("Вверх",
            "Up", "Вгору", "Nach oben", "Su",
            "Arriba", "Haut", "Para cima", "لأعلى",
            "ऊपर", "উপরে", "اوپر", "向上")

        Add("Вниз",
            "Down", "Вниз", "Nach unten", "Giù",
            "Abajo", "Bas", "Para baixo", "لأسفل",
            "नीचे", "নিচে", "نیچے", "向下")

        Add("Влево",
            "Left", "Вліво", "Nach links", "Sinistra",
            "Izquierda", "Gauche", "Para a esquerda", "لليسار",
            "बाएं", "বামে", "بائیں", "向左")

        Add("Вправо",
            "Right", "Вправо", "Nach rechts", "Destra",
            "Derecha", "Droite", "Para a direita", "لليمين",
            "दाएं", "ডানে", "دائیں", "向右")

        ' --- the action catalog ---

        Add("Развернуть во весь экран / Оконный режим",
            "Full screen / Windowed mode", "На весь екран / Віконний режим", "Vollbild / Fenstermodus", "Schermo intero / Modalità finestra",
            "Pantalla completa / Modo ventana", "Plein écran / Mode fenêtré", "Tela cheia / Modo janela", "ملء الشاشة / وضع النافذة",
            "पूर्ण स्क्रीन / विंडो मोड", "পূর্ণ পর্দা / উইন্ডো মোড", "پوری اسکرین / ونڈو موڈ", "全屏 / 窗口模式")

        Add("Развернуть окно на рабочий стол",
            "Maximize the window", "Розгорнути вікно на робочий стіл", "Fenster maximieren", "Ingrandisci la finestra",
            "Maximizar la ventana", "Agrandir la fenêtre", "Maximizar a janela", "تكبير النافذة",
            "विंडो को अधिकतम करें", "উইন্ডো বড় করুন", "ونڈو کو بڑا کریں", "最大化窗口")

        Add("Масштаб: Вписать в экран",
            "Zoom: fit to screen", "Масштаб: вписати в екран", "Zoom: An Bildschirm anpassen", "Zoom: adatta allo schermo",
            "Zoom: ajustar a la pantalla", "Zoom : ajuster à l'écran", "Zoom: ajustar à tela", "التكبير: ملاءمة الشاشة",
            "ज़ूम: स्क्रीन में फ़िट करें", "জুম: স্ক্রিনে ফিট করুন", "زوم: اسکرین میں فٹ کریں", "缩放：适应屏幕")

        Add("Масштаб: 1:1 (Реальный размер)",
            "Zoom: 1:1 (actual size)", "Масштаб: 1:1 (реальний розмір)", "Zoom: 1:1 (Originalgröße)", "Zoom: 1:1 (dimensione reale)",
            "Zoom: 1:1 (tamaño real)", "Zoom : 1:1 (taille réelle)", "Zoom: 1:1 (tamanho real)", "التكبير: 1:1 (الحجم الفعلي)",
            "ज़ूम: 1:1 (वास्तविक आकार)", "জুম: 1:1 (প্রকৃত আকার)", "زوم: 1:1 (اصل سائز)", "缩放：1:1 (实际大小)")

        Add("Повернуть по часовой стрелке (90°)",
            "Rotate clockwise (90°)", "Повернути за годинниковою стрілкою (90°)", "Im Uhrzeigersinn drehen (90°)", "Ruota in senso orario (90°)",
            "Girar en sentido horario (90°)", "Pivoter dans le sens horaire (90°)", "Girar no sentido horário (90°)", "تدوير باتجاه عقارب الساعة (90°)",
            "घड़ी की दिशा में घुमाएं (90°)", "ঘড়ির কাঁটার দিকে ঘোরান (90°)", "گھڑی کی سمت میں گھمائیں (90°)", "顺时针旋转 (90°)")

        Add("Отразить по горизонтали",
            "Flip horizontally", "Віддзеркалити по горизонталі", "Horizontal spiegeln", "Rifletti orizzontalmente",
            "Voltear horizontalmente", "Retourner horizontalement", "Inverter horizontalmente", "قلب أفقي",
            "क्षैतिज रूप से पलटें", "অনুভূমিকভাবে উল্টান", "افقی طور پر پلٹیں", "水平翻转")

        Add("Запустить / остановить слайд-шоу",
            "Start / stop the slideshow", "Запустити / зупинити слайд-шоу", "Diashow starten / beenden", "Avvia / ferma la presentazione",
            "Iniciar / detener la presentación", "Démarrer / arrêter le diaporama", "Iniciar / parar a apresentação de slides", "بدء / إيقاف عرض الشرائح",
            "स्लाइड शो शुरू / बंद करें", "স্লাইড শো শুরু / বন্ধ করুন", "سلائیڈ شو شروع / بند کریں", "开始 / 停止幻灯片放映")

        Add("Первый файл в папке",
            "First file in the folder", "Перший файл у папці", "Erste Datei im Ordner", "Primo file nella cartella",
            "Primer archivo de la carpeta", "Premier fichier du dossier", "Primeiro arquivo da pasta", "أول ملف في المجلد",
            "फ़ोल्डर की पहली फ़ाइल", "ফোল্ডারের প্রথম ফাইল", "فولڈر کی پہلی فائل", "文件夹中的第一个文件")

        Add("Последний файл в папке",
            "Last file in the folder", "Останній файл у папці", "Letzte Datei im Ordner", "Ultimo file nella cartella",
            "Último archivo de la carpeta", "Dernier fichier du dossier", "Último arquivo da pasta", "آخر ملف في المجلد",
            "फ़ोल्डर की अंतिम फ़ाइल", "ফোল্ডারের শেষ ফাইল", "فولڈر کی آخری فائل", "文件夹中的最后一个文件")

        Add("Воспроизведение / Пауза",
            "Play / Pause", "Відтворення / Пауза", "Wiedergabe / Pause", "Riproduci / Pausa",
            "Reproducir / Pausa", "Lecture / Pause", "Reproduzir / Pausar", "تشغيل / إيقاف مؤقت",
            "चलाएं / रोकें", "চালান / বিরতি", "چلائیں / وقفہ", "播放 / 暂停")

        Add("Перемотка вперёд на 5 сек",
            "Seek forward 5 s", "Перемотати вперед на 5 с", "5 s vorspulen", "Avanti di 5 s",
            "Avanzar 5 s", "Avancer de 5 s", "Avançar 5 s", "تقديم 5 ثوانٍ",
            "5 सेकंड आगे बढ़ाएं", "5 সেকেন্ড এগিয়ে নিন", "5 سیکنڈ آگے بڑھائیں", "快进 5 秒")

        Add("Перемотка назад на 5 сек",
            "Seek back 5 s", "Перемотати назад на 5 с", "5 s zurückspulen", "Indietro di 5 s",
            "Retroceder 5 s", "Reculer de 5 s", "Voltar 5 s", "إرجاع 5 ثوانٍ",
            "5 सेकंड पीछे जाएं", "5 সেকেন্ড পিছনে যান", "5 سیکنڈ پیچھے جائیں", "快退 5 秒")

        Add("Перемотка вперёд на 30 сек",
            "Seek forward 30 s", "Перемотати вперед на 30 с", "30 s vorspulen", "Avanti di 30 s",
            "Avanzar 30 s", "Avancer de 30 s", "Avançar 30 s", "تقديم 30 ثانية",
            "30 सेकंड आगे बढ़ाएं", "30 সেকেন্ড এগিয়ে নিন", "30 سیکنڈ آگے بڑھائیں", "快进 30 秒")

        Add("Перемотка назад на 30 сек",
            "Seek back 30 s", "Перемотати назад на 30 с", "30 s zurückspulen", "Indietro di 30 s",
            "Retroceder 30 s", "Reculer de 30 s", "Voltar 30 s", "إرجاع 30 ثانية",
            "30 सेकंड पीछे जाएं", "30 সেকেন্ড পিছনে যান", "30 سیکنڈ پیچھے جائیں", "快退 30 秒")

        ' The Arabic and Urdu rows say "by 5%" instead of "+5%": a sign next to a number reads backwards in a right-to-left line.
        Add("Увеличить громкость (+5%)",
            "Volume up (+5%)", "Збільшити гучність (+5%)", "Lauter (+5%)", "Alza il volume (+5%)",
            "Subir el volumen (+5%)", "Augmenter le volume (+5%)", "Aumentar o volume (+5%)", "رفع مستوى الصوت بنسبة 5%",
            "आवाज़ बढ़ाएं (+5%)", "ভলিউম বাড়ান (+5%)", "آواز 5% بڑھائیں", "增大音量 (+5%)")

        Add("Уменьшить громкость (-5%)",
            "Volume down (-5%)", "Зменшити гучність (-5%)", "Leiser (-5%)", "Abbassa il volume (-5%)",
            "Bajar el volumen (-5%)", "Baisser le volume (-5%)", "Diminuir o volume (-5%)", "خفض مستوى الصوت بنسبة 5%",
            "आवाज़ घटाएं (-5%)", "ভলিউম কমান (-5%)", "آواز 5% کم کریں", "减小音量 (-5%)")

        Add("Отключить / включить звук",
            "Mute / unmute", "Вимкнути / увімкнути звук", "Stumm / Ton an", "Disattiva / attiva audio",
            "Silenciar / activar sonido", "Couper / rétablir le son", "Desativar / ativar o som", "كتم / تشغيل الصوت",
            "ध्वनि बंद / चालू करें", "শব্দ বন্ধ / চালু করুন", "آواز بند / چالو کریں", "静音 / 取消静音")

        Add("Отправить файл в корзину",
            "Move the file to the Recycle Bin", "Перемістити файл до кошика", "Datei in den Papierkorb verschieben", "Sposta il file nel cestino",
            "Mover el archivo a la papelera", "Mettre le fichier à la corbeille", "Mover o arquivo para a lixeira", "نقل الملف إلى سلة المحذوفات",
            "फ़ाइल को रीसायकल बिन में भेजें", "ফাইলটি রিসাইকেল বিনে পাঠান", "فائل کو ری سائیکل بن میں بھیجیں", "将文件移到回收站")

        Add("Показать папку в Проводнике",
            "Show the folder in File Explorer", "Показати папку у Провіднику", "Ordner im Datei-Explorer anzeigen", "Mostra la cartella in Esplora file",
            "Mostrar la carpeta en el Explorador de archivos", "Afficher le dossier dans l'Explorateur de fichiers", "Mostrar a pasta no Explorador de Arquivos", "إظهار المجلد في مستكشف الملفات",
            "फ़ोल्डर को फ़ाइल एक्सप्लोरर में दिखाएं", "ফোল্ডারটি ফাইল এক্সপ্লোরারে দেখান", "فولڈر کو فائل ایکسپلورر میں دکھائیں", "在文件资源管理器中显示文件夹")

        Add("Скопировать файл в буфер",
            "Copy the file to the clipboard", "Скопіювати файл у буфер обміну", "Datei in die Zwischenablage kopieren", "Copia il file negli appunti",
            "Copiar el archivo al portapapeles", "Copier le fichier dans le presse-papiers", "Copiar o arquivo para a área de transferência", "نسخ الملف إلى الحافظة",
            "फ़ाइल को क्लिपबोर्ड पर कॉपी करें", "ফাইলটি ক্লিপবোর্ডে কপি করুন", "فائل کو کلپ بورڈ پر کاپی کریں", "将文件复制到剪贴板")

        Add("Скопировать путь к файлу",
            "Copy the file path", "Скопіювати шлях до файлу", "Dateipfad kopieren", "Copia il percorso del file",
            "Copiar la ruta del archivo", "Copier le chemin du fichier", "Copiar o caminho do arquivo", "نسخ مسار الملف",
            "फ़ाइल का पथ कॉपी करें", "ফাইলের পাথ কপি করুন", "فائل کا راستہ کاپی کریں", "复制文件路径")

        Add("Свойства файла / EXIF",
            "File properties / EXIF", "Властивості файлу / EXIF", "Dateieigenschaften / EXIF", "Proprietà del file / EXIF",
            "Propiedades del archivo / EXIF", "Propriétés du fichier / EXIF", "Propriedades do arquivo / EXIF", "خصائص الملف / EXIF",
            "फ़ाइल गुण / EXIF", "ফাইলের বৈশিষ্ট্য / EXIF", "فائل کی خصوصیات / EXIF", "文件属性 / EXIF")

        Add("Распознать текст (OCR)",
            "Recognize text (OCR)", "Розпізнати текст (OCR)", "Text erkennen (OCR)", "Riconosci il testo (OCR)",
            "Reconocer texto (OCR)", "Reconnaître le texte (OCR)", "Reconhecer texto (OCR)", "التعرف على النص (OCR)",
            "टेक्स्ट पहचानें (OCR)", "টেক্সট শনাক্ত করুন (OCR)", "متن کی شناخت کریں (OCR)", "识别文字 (OCR)")

        Add("Сохранить видеокадр",
            "Save the video frame", "Зберегти кадр відео", "Videobild speichern", "Salva il fotogramma del video",
            "Guardar el fotograma del vídeo", "Enregistrer l'image de la vidéo", "Salvar o quadro do vídeo", "حفظ إطار الفيديو",
            "वीडियो फ़्रेम सहेजें", "ভিডিও ফ্রেম সংরক্ষণ করুন", "ویڈیو فریم محفوظ کریں", "保存视频帧")

        Add("Перезагрузить файл",
            "Reload the file", "Перезавантажити файл", "Datei neu laden", "Ricarica il file",
            "Recargar el archivo", "Recharger le fichier", "Recarregar o arquivo", "إعادة تحميل الملف",
            "फ़ाइल फिर से लोड करें", "ফাইলটি আবার লোড করুন", "فائل دوبارہ لوڈ کریں", "重新加载文件")

        ' --- the assignment window ---

        Add("Настройка жестов мыши",
            "Mouse gesture settings", "Налаштування жестів миші", "Mausgesten einstellen", "Impostazioni dei gesti del mouse",
            "Ajustes de los gestos del ratón", "Réglage des gestes de la souris", "Configurações dos gestos do mouse", "إعدادات إيماءات الماوس",
            "माउस जेस्चर सेटिंग", "মাউস জেসচার সেটিংস", "ماؤس اشاروں کی ترتیبات", "鼠标手势设置")

        Add("Жест",
            "Gesture", "Жест", "Geste", "Gesto",
            "Gesto", "Geste", "Gesto", "الإيماءة",
            "जेस्चर", "জেসচার", "اشارہ", "手势")

        Add("Назначенное действие",
            "Assigned action", "Призначена дія", "Zugewiesene Aktion", "Azione assegnata",
            "Acción asignada", "Action attribuée", "Ação atribuída", "الإجراء المعيّن",
            "असाइन की गई क्रिया", "নির্ধারিত কাজ", "تفویض کردہ عمل", "已分配的操作")

        Add("Действие для выбранного жеста:",
            "Action for the selected gesture:", "Дія для вибраного жесту:", "Aktion für die gewählte Geste:", "Azione per il gesto selezionato:",
            "Acción para el gesto seleccionado:", "Action pour le geste sélectionné :", "Ação para o gesto selecionado:", "الإجراء للإيماءة المحددة:",
            "चुने गए जेस्चर की क्रिया:", "নির্বাচিত জেসচারের কাজ:", "منتخب اشارے کا عمل:", "所选手势的操作：")

        Add("Назначить",
            "Assign", "Призначити", "Zuweisen", "Assegna",
            "Asignar", "Attribuer", "Atribuir", "تعيين",
            "असाइन करें", "নির্ধারণ করুন", "تفویض کریں", "分配")

        Add("По умолчанию",
            "Defaults", "За замовчуванням", "Standard", "Predefiniti",
            "Predeterminado", "Par défaut", "Padrão", "الافتراضي",
            "डिफ़ॉल्ट", "ডিফল্ট", "ڈیفالٹ", "默认")

        ' --- the settings rows (images page, group "Mouse gestures") ---

        Add("Жесты мыши",
            "Mouse gestures", "Жести миші", "Mausgesten", "Gesti del mouse",
            "Gestos del ratón", "Gestes de la souris", "Gestos do mouse", "إيماءات الماوس",
            "माउस जेस्चर", "মাউস জেসচার", "ماؤس اشارے", "鼠标手势")

        Add("Жесты мыши по полю медиа",
            "Mouse gestures over the media", "Жести миші над медіа", "Mausgesten über dem Medium", "Gesti del mouse sul contenuto",
            "Gestos del ratón sobre el contenido", "Gestes de la souris sur le média", "Gestos do mouse sobre a mídia", "إيماءات الماوس فوق الوسائط",
            "मीडिया पर माउस जेस्चर", "মিডিয়ার উপর মাউস জেসচার", "میڈیا پر ماؤس اشارے", "媒体区域上的鼠标手势")

        Add("Кнопка активации жестов",
            "Gesture button", "Кнопка активації жестів", "Maustaste für Gesten", "Pulsante dei gesti",
            "Botón de los gestos", "Bouton des gestes", "Botão dos gestos", "زر تفعيل الإيماءات",
            "जेस्चर सक्रिय करने का बटन", "জেসচার চালুর বোতাম", "اشاروں کو فعال کرنے کا بٹن", "手势触发按钮")

        Add("Чувствительность (порог хода, пикселей)",
            "Sensitivity (stroke threshold, pixels)", "Чутливість (поріг ходу, пікселів)", "Empfindlichkeit (Schwellenwert der Bewegung, Pixel)", "Sensibilità (soglia del movimento, pixel)",
            "Sensibilidad (umbral del trazo, píxeles)", "Sensibilité (seuil du tracé, pixels)", "Sensibilidade (limite do traço, pixels)", "الحساسية (حد الحركة بالبكسل)",
            "संवेदनशीलता (स्ट्रोक सीमा, पिक्सेल)", "সংবেদনশীলতা (স্ট্রোকের সীমা, পিক্সেল)", "حساسیت (حرکت کی حد، پکسل)", "灵敏度 (移动阈值，像素)")

        Add("Экранная подсказка жеста (HUD)",
            "On-screen gesture hint (HUD)", "Екранна підказка жесту (HUD)", "Bildschirmhinweis zur Geste (HUD)", "Suggerimento a schermo del gesto (HUD)",
            "Indicación en pantalla del gesto (HUD)", "Indication à l'écran du geste (HUD)", "Dica na tela do gesto (HUD)", "تلميح الإيماءة على الشاشة (HUD)",
            "जेस्चर का ऑन-स्क्रीन संकेत (HUD)", "জেসচারের অন-স্ক্রিন ইঙ্গিত (HUD)", "اشارے کی اسکرینی ہدایت (HUD)", "屏幕手势提示 (HUD)")

        Add("Шлейф движения курсора",
            "Cursor movement trail", "Слід руху курсора", "Spur der Mausbewegung", "Scia del movimento del cursore",
            "Estela del movimiento del cursor", "Traînée du déplacement du curseur", "Rastro do movimento do cursor", "أثر حركة المؤشر",
            "कर्सर की गति का निशान", "কার্সরের গতির চিহ্ন", "کرسر کی حرکت کا نشان", "光标移动轨迹")

        Add("Настроить действия жестов..",
            "Configure gesture actions..", "Налаштувати дії жестів..", "Gestenaktionen einrichten..", "Configura le azioni dei gesti..",
            "Configurar las acciones de los gestos..", "Configurer les actions des gestes..", "Configurar as ações dos gestos..", "ضبط إجراءات الإيماءات..",
            "जेस्चर की क्रियाएं कॉन्फ़िगर करें..", "জেসচারের কাজ কনফিগার করুন..", "اشاروں کے اعمال ترتیب دیں..", "配置手势操作..")

        Add("Настроить жесты..",
            "Configure gestures..", "Налаштувати жести..", "Gesten einrichten..", "Configura i gesti..",
            "Configurar los gestos..", "Configurer les gestes..", "Configurar os gestos..", "ضبط الإيماءات..",
            "जेस्चर कॉन्फ़िगर करें..", "জেসচার কনফিগার করুন..", "اشارے ترتیب دیں..", "配置手势..")

        Add("Включает распознавание жестов мыши поверх изображения или видео.",
            "Turns on recognition of mouse gestures over a picture or a video.",
            "Вмикає розпізнавання жестів миші над зображенням або відео.",
            "Schaltet die Erkennung von Mausgesten über Bild oder Video ein.",
            "Attiva il riconoscimento dei gesti del mouse sopra un'immagine o un video.",
            "Activa el reconocimiento de gestos del ratón sobre una imagen o un vídeo.",
            "Active la reconnaissance des gestes de la souris sur une image ou une vidéo.",
            "Ativa o reconhecimento de gestos do mouse sobre uma imagem ou um vídeo.",
            "يفعّل التعرف على إيماءات الماوس فوق الصورة أو الفيديو.",
            "चित्र या वीडियो पर माउस जेस्चर की पहचान चालू करता है।",
            "ছবি বা ভিডিওর উপর মাউস জেসচার শনাক্তকরণ চালু করে।",
            "تصویر یا ویڈیو پر ماؤس اشاروں کی شناخت کو چالو کرتا ہے۔",
            "在图片或视频上启用鼠标手势识别。")

        Add("Кнопка, при зажатии которой выполняется жест (рекомендуется ПКМ).",
            "The button you hold down while drawing a gesture (the right button is recommended).",
            "Кнопка, яку утримують, поки виконується жест (рекомендовано праву).",
            "Die Taste, die beim Zeichnen einer Geste gedrückt gehalten wird (empfohlen: die rechte).",
            "Il pulsante da tenere premuto mentre si traccia un gesto (consigliato quello destro).",
            "El botón que se mantiene pulsado mientras se hace un gesto (se recomienda el derecho).",
            "Le bouton maintenu enfoncé pendant le geste (le bouton droit est recommandé).",
            "O botão mantido pressionado enquanto o gesto é feito (recomendado o direito).",
            "الزر الذي يُضغط عليه أثناء رسم الإيماءة (يُنصح بالزر الأيمن).",
            "वह बटन जिसे जेस्चर बनाते समय दबाए रखा जाता है (दायां बटन अनुशंसित है)।",
            "জেসচার করার সময় যে বোতাম চেপে ধরে রাখতে হয় (ডান বোতাম সুপারিশ করা হয়)।",
            "وہ بٹن جسے اشارہ بناتے وقت دبائے رکھا جاتا ہے (دایاں بٹن تجویز کیا جاتا ہے)۔",
            "绘制手势时按住的按钮（建议使用右键）。")

        Add("Минимальное расстояние смещения курсора для распознавания шага.",
            "The least distance the pointer must move for a step of the gesture to be recognized.",
            "Мінімальна відстань зміщення курсора для розпізнавання кроку.",
            "Mindestabstand, um den die Maus bewegt werden muss, damit ein Schritt der Geste erkannt wird.",
            "La distanza minima di cui deve spostarsi il puntatore perché un passo del gesto venga riconosciuto.",
            "La distancia mínima que debe moverse el puntero para reconocer un paso del gesto.",
            "La distance minimale dont le pointeur doit bouger pour qu'une étape du geste soit reconnue.",
            "A distância mínima que o ponteiro deve percorrer para que um passo do gesto seja reconhecido.",
            "أقل مسافة يجب أن يتحركها المؤشر ليُتعرَّف على خطوة من الإيماءة.",
            "जेस्चर का एक चरण पहचाने जाने के लिए कर्सर को न्यूनतम कितनी दूरी तक हिलना होगा।",
            "জেসচারের একটি ধাপ শনাক্ত হতে কার্সরকে ন্যূনতম যতটা সরতে হবে।",
            "اشارے کا ایک مرحلہ پہچانے جانے کے لیے کرسر کو کم از کم جتنا ہلنا ہوگا۔",
            "指针至少移动多远，才会识别出手势的一步。")

        Add("Показывать карточку со стрелками и названием действия по центру экрана.",
            "Shows a card with the arrows and the name of the action in the middle of the screen.",
            "Показувати картку зі стрілками та назвою дії посередині екрана.",
            "Zeigt in der Bildschirmmitte eine Karte mit den Pfeilen und dem Namen der Aktion.",
            "Mostra al centro dello schermo una scheda con le frecce e il nome dell'azione.",
            "Muestra en el centro de la pantalla una tarjeta con las flechas y el nombre de la acción.",
            "Affiche au centre de l'écran une carte avec les flèches et le nom de l'action.",
            "Mostra no centro da tela um cartão com as setas e o nome da ação.",
            "يعرض في وسط الشاشة بطاقة فيها الأسهم واسم الإجراء.",
            "स्क्रीन के बीच में तीरों और क्रिया के नाम वाला कार्ड दिखाता है।",
            "পর্দার মাঝখানে তীর ও কাজের নাম সহ একটি কার্ড দেখায়।",
            "اسکرین کے وسط میں تیروں اور عمل کے نام والا کارڈ دکھاتا ہے۔",
            "在屏幕中央显示带有箭头和操作名称的卡片。")

        Add("Отображать траекторию движения при выполнении жеста.",
            "Draws the path of the pointer while a gesture is being made.",
            "Показувати траєкторію руху під час виконання жесту.",
            "Zeichnet den Weg des Mauszeigers, während eine Geste ausgeführt wird.",
            "Disegna il percorso del puntatore mentre si esegue un gesto.",
            "Dibuja el recorrido del puntero mientras se hace un gesto.",
            "Dessine le trajet du pointeur pendant l'exécution d'un geste.",
            "Desenha o trajeto do ponteiro enquanto o gesto é feito.",
            "يرسم مسار المؤشر أثناء تنفيذ الإيماءة.",
            "जेस्चर बनाते समय कर्सर का मार्ग दिखाता है।",
            "জেসচার করার সময় কার্সরের পথ আঁকে।",
            "اشارہ بناتے وقت کرسر کا راستہ دکھاتا ہے۔",
            "绘制手势时显示指针的移动轨迹。")

        Add("Переназначение действий для одношаговых и двухшаговых жестов из каталога.",
            "Reassign actions from the catalog to the one-step and two-step gestures.",
            "Перепризначення дій з каталогу для одно- та двокрокових жестів.",
            "Aktionen aus dem Katalog den ein- und zweistufigen Gesten neu zuweisen.",
            "Riassegna le azioni del catalogo ai gesti a uno e a due passi.",
            "Reasigna las acciones del catálogo a los gestos de uno y de dos pasos.",
            "Réattribue les actions du catalogue aux gestes à une et à deux étapes.",
            "Reatribui as ações do catálogo aos gestos de um e de dois passos.",
            "إعادة تعيين الإجراءات من الفهرس للإيماءات ذات الخطوة الواحدة والخطوتين.",
            "कैटलॉग की क्रियाओं को एक-चरण और दो-चरण वाले जेस्चर पर फिर से असाइन करें।",
            "ক্যাটালগের কাজগুলো এক-ধাপ ও দুই-ধাপের জেসচারে নতুন করে নির্ধারণ করুন।",
            "کیٹلاگ کے اعمال کو ایک مرحلے اور دو مرحلوں والے اشاروں پر نئے سرے سے تفویض کریں۔",
            "将目录中的操作重新分配给单步和两步手势。")

        Add("Правая кнопка мыши (ПКМ)",
            "Right mouse button", "Права кнопка миші", "Rechte Maustaste", "Pulsante destro del mouse",
            "Botón derecho del ratón", "Bouton droit de la souris", "Botão direito do mouse", "زر الماوس الأيمن",
            "माउस का दायां बटन", "মাউসের ডান বোতাম", "ماؤس کا دایاں بٹن", "鼠标右键")

        Add("Левая кнопка мыши (ЛКМ, без зума)",
            "Left mouse button (only when not zoomed in)", "Ліва кнопка миші (лише без збільшення)", "Linke Maustaste (nur ohne Zoom)", "Pulsante sinistro del mouse (solo senza zoom)",
            "Botón izquierdo del ratón (solo sin zoom)", "Bouton gauche de la souris (sans zoom uniquement)", "Botão esquerdo do mouse (somente sem zoom)", "زر الماوس الأيسر (بدون تكبير فقط)",
            "माउस का बायां बटन (केवल ज़ूम के बिना)", "মাউসের বাম বোতাম (শুধু জুম ছাড়া)", "ماؤس کا بایاں بٹن (صرف زوم کے بغیر)", "鼠标左键 (仅限未缩放时)")

        Add("Средняя кнопка (колесико)",
            "Middle button (wheel)", "Середня кнопка (коліщатко)", "Mittlere Taste (Mausrad)", "Pulsante centrale (rotellina)",
            "Botón central (rueda)", "Bouton du milieu (molette)", "Botão do meio (roda)", "الزر الأوسط (العجلة)",
            "बीच का बटन (व्हील)", "মাঝের বোতাম (হুইল)", "درمیانی بٹن (وہیل)", "中键 (滚轮)")

        ' --- status lines ---

        Add("Путь скопирован в буфер",
            "Path copied to the clipboard", "Шлях скопійовано в буфер обміну", "Pfad in die Zwischenablage kopiert", "Percorso copiato negli appunti",
            "Ruta copiada al portapapeles", "Chemin copié dans le presse-papiers", "Caminho copiado para a área de transferência", "تم نسخ المسار إلى الحافظة",
            "पथ क्लिपबोर्ड पर कॉपी हुआ", "পাথ ক্লিপবোর্ডে কপি হয়েছে", "راستہ کلپ بورڈ پر کاپی ہو گیا", "路径已复制到剪贴板")

        Add("Файл скопирован в буфер",
            "File copied to the clipboard", "Файл скопійовано в буфер обміну", "Datei in die Zwischenablage kopiert", "File copiato negli appunti",
            "Archivo copiado al portapapeles", "Fichier copié dans le presse-papiers", "Arquivo copiado para a área de transferência", "تم نسخ الملف إلى الحافظة",
            "फ़ाइल क्लिपबोर्ड पर कॉपी हुई", "ফাইল ক্লিপবোর্ডে কপি হয়েছে", "فائل کلپ بورڈ پر کاپی ہو گئی", "文件已复制到剪贴板")

        Add("Кадр сохранён: {0}",
            "Frame saved: {0}", "Кадр збережено: {0}", "Bild gespeichert: {0}", "Fotogramma salvato: {0}",
            "Fotograma guardado: {0}", "Image enregistrée : {0}", "Quadro salvo: {0}", "تم حفظ الإطار: {0}",
            "फ़्रेम सहेजा गया: {0}", "ফ্রেম সংরক্ষিত হয়েছে: {0}", "فریم محفوظ ہو گیا: {0}", "帧已保存：{0}")

        Add("Нужная папка недоступна. Кадр сохранён: {0}",
            "The intended folder is not available. Frame saved: {0}", "Потрібна папка недоступна. Кадр збережено: {0}", "Der vorgesehene Ordner ist nicht erreichbar. Bild gespeichert: {0}", "La cartella prevista non è disponibile. Fotogramma salvato: {0}",
            "La carpeta prevista no está disponible. Fotograma guardado: {0}", "Le dossier prévu est indisponible. Image enregistrée : {0}", "A pasta prevista não está disponível. Quadro salvo: {0}", "المجلد المطلوب غير متاح. تم حفظ الإطار: {0}",
            "तय फ़ोल्डर उपलब्ध नहीं है। फ़्रेम सहेजा गया: {0}", "নির্ধারিত ফোল্ডারটি পাওয়া যাচ্ছে না। ফ্রেম সংরক্ষিত হয়েছে: {0}", "مطلوبہ فولڈر دستیاب نہیں۔ فریم محفوظ ہو گیا: {0}", "目标文件夹不可用。帧已保存：{0}")

        Add("Не удалось сохранить кадр",
            "Could not save the frame", "Не вдалося зберегти кадр", "Das Bild konnte nicht gespeichert werden", "Impossibile salvare il fotogramma",
            "No se pudo guardar el fotograma", "Impossible d'enregistrer l'image", "Não foi possível salvar o quadro", "تعذر حفظ الإطار",
            "फ़्रेम सहेजा नहीं जा सका", "ফ্রেম সংরক্ষণ করা যায়নি", "فریم محفوظ نہیں ہو سکا", "无法保存帧")

        Add("Папка для сохранённых кадров",
            "Folder for saved frames", "Папка для збережених кадрів", "Ordner für gespeicherte Bilder", "Cartella dei fotogrammi salvati",
            "Carpeta de fotogramas guardados", "Dossier des images enregistrées", "Pasta dos quadros salvos", "مجلد الإطارات المحفوظة",
            "सहेजे गए फ़्रेम का फ़ोल्डर", "সংরক্ষিত ফ্রেমের ফোল্ডার", "محفوظ فریموں کا فولڈر", "保存帧的文件夹")

        Add("Кадр из видео сохраняется сюда: {0}",
            "A frame saved from a video goes here: {0}", "Кадр із відео зберігається сюди: {0}", "Ein aus einem Video gespeichertes Bild landet hier: {0}", "Un fotogramma salvato da un video finisce qui: {0}",
            "Un fotograma guardado de un vídeo va aquí: {0}", "Une image enregistrée depuis une vidéo va ici : {0}", "Um quadro salvo de um vídeo vai para: {0}", "يُحفظ الإطار المأخوذ من الفيديو هنا: {0}",
            "वीडियो से सहेजा गया फ़्रेम यहाँ जाता है: {0}", "ভিডিও থেকে সংরক্ষিত ফ্রেম এখানে থাকে: {0}", "ویڈیو سے محفوظ کیا گیا فریم یہاں جاتا ہے: {0}", "从视频保存的帧存放在此处：{0}")

        Add("Папка по умолчанию",
            "Default folder", "Типова папка", "Standardordner", "Cartella predefinita",
            "Carpeta predeterminada", "Dossier par défaut", "Pasta padrão", "المجلد الافتراضي",
            "डिफ़ॉल्ट फ़ोल्डर", "ডিফল্ট ফোল্ডার", "ڈیفالٹ فولڈر", "默认文件夹")

        ' --- N50-N54: page `gestures` and Q8 (FMSWIN-0476, 21-D2) --------------------------------------------------
        Add("Жесты мыши над изображением и видео: работают ли они, как рисуются и какое действие выполняет каждый.",
            "Mouse gestures over pictures and video: whether they work, how they are drawn and which action each one performs.",
            "Жести миші над зображенням і відео: чи працюють вони, як малюються і яку дію виконує кожен.",
            "Mausgesten über Bild und Video: ob sie aktiv sind, wie sie gezeichnet werden und welche Aktion jede ausführt.",
            "Gesti del mouse su immagini e video: se sono attivi, come vengono tracciati e quale azione esegue ciascuno.",
            "Gestos del ratón sobre imágenes y vídeo: si están activos, cómo se dibujan y qué acción realiza cada uno.",
            "Gestes de la souris sur les images et vidéos : s'ils sont actifs, comment ils sont tracés et quelle action chacun déclenche.",
            "Gestos do mouse sobre imagens e vídeo: se estão ativos, como são desenhados e qual ação cada um executa.",
            "إيماءات الماوس فوق الصور والفيديو: هل تعمل، وكيف تُرسم، وأي إجراء ينفذه كل منها.",
            "चित्र और वीडियो पर माउस जेस्चर: क्या वे काम करते हैं, कैसे बनते हैं और प्रत्येक कौन-सी क्रिया करता है।",
            "ছবি ও ভিডিওর উপর মাউস জেসচার: সেগুলো চালু আছে কিনা, কীভাবে আঁকা হয় এবং প্রতিটি কোন কাজ করে।",
            "تصویر اور ویڈیو پر ماؤس اشارے: آیا وہ فعال ہیں، کیسے بنائے جاتے ہیں اور ہر ایک کون سا عمل کرتا ہے۔",
            "图片和视频上的鼠标手势：是否启用、如何绘制以及每个手势执行的操作。")

        Add("Распознавание жестов",
            "Gesture recognition", "Розпізнавання жестів", "Gestenerkennung", "Riconoscimento dei gesti",
            "Reconocimiento de gestos", "Reconnaissance des gestes", "Reconhecimento de gestos", "التعرف على الإيماءات",
            "जेस्चर की पहचान", "জেসচার শনাক্তকরণ", "اشاروں کی شناخت", "手势识别")

        Add("Включите жесты мыши.",
            "Turn on mouse gestures.", "Увімкніть жести миші.", "Schalten Sie Mausgesten ein.", "Attiva i gesti del mouse.",
            "Active los gestos del ratón.", "Activez les gestes de la souris.", "Ative os gestos do mouse.", "فعّل إيماءات الماوس.",
            "माउस जेस्चर चालू करें।", "মাউস জেসচার চালু করুন।", "ماؤس اشارے آن کریں۔", "请开启鼠标手势。")

        Add("Действия жестов",
            "Gesture actions", "Дії жестів", "Gestenaktionen", "Azioni dei gesti",
            "Acciones de los gestos", "Actions des gestes", "Ações dos gestos", "إجراءات الإيماءات",
            "जेस्चर की क्रियाएँ", "জেসচারের কাজ", "اشاروں کے اعمال", "手势操作")

        Add("Вернуть действия всех жестов к значениям по умолчанию?",
            "Restore all gesture actions to their defaults?", "Повернути дії всіх жестів до значень за замовчуванням?", "Alle Gestenaktionen auf die Standardwerte zurücksetzen?", "Ripristinare le azioni di tutti i gesti ai valori predefiniti?",
            "¿Restaurar las acciones de todos los gestos a sus valores predeterminados?", "Rétablir les actions de tous les gestes par défaut ?", "Restaurar as ações de todos os gestos para o padrão?", "هل تريد استعادة إجراءات جميع الإيماءات إلى القيم الافتراضية؟",
            "क्या सभी जेस्चर की क्रियाओं को डिफ़ॉल्ट मानों पर वापस लाएँ?", "সব জেসচারের কাজ কি ডিফল্ট মানে ফিরিয়ে আনবেন?", "کیا تمام اشاروں کے اعمال پہلے سے طے شدہ پر بحال کریں؟", "将所有手势操作恢复为默认值？")

    End Sub

End Class
#End If
