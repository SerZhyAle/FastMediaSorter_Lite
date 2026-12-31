#If Not NETFRAMEWORK Then
Option Strict On

' <summary>
' Strings of the kit Settings window (FMSWIN-0393 spec 20): the tree headings, the page purposes and the group
' captions. Mainline only, like the kit window. 20-B1 writes N1-N5 (the five tree headings); each later slice
' appends its own N ids to AddSettingsKitStrings.
'
' Columns after the Russian key: en, uk, de, it, es, fr, pt (pt-BR), ar, hi, bn, ur, zh. The translations are
' proposals (R20-6); their native review is an item of the release list.
' Never put a smart double quote in a literal - VB reads U+201C/U+201D as string delimiters; use «..» and 「..」.
' </summary>
Partial Public NotInheritable Class Localization

    Private Shared Sub AddSettingsKitStrings()

        ' --- N1-N5 + sec-documents: the tree headings of the window `settings` ---------------------------------
        ' «Просмотр» is in Localization.SettingsChrome.vb; «Документы» is in Localization.SortableContent.vb;
        ' «Программа» uses context "settings.nav" to stay distinct from EXIF "Программа" (Software) in Localization.FileDetails.vb.
        Add("Файлы и папки", "Files and folders", "Файли та папки", "Dateien und Ordner", "File e cartelle", "Archivos y carpetas", "Fichiers et dossiers", "Arquivos e pastas", "الملفات والمجلدات", "फ़ाइलें और फ़ोल्डर", "ফাইল ও ফোল্ডার", "فائلیں اور فولڈر", "文件和文件夹")
        Add("Сеть и устройства", "Network and devices", "Мережа та пристрої", "Netzwerk und Geräte", "Rete e dispositivi", "Red y dispositivos", "Réseau et appareils", "Rede e dispositivos", "الشبكة والأجهزة", "नेटवर्क और डिवाइस", "নেটওয়ার্ক ও ডিভাইস", "نیٹ ورک اور آلات", "网络和设备")
        Add("Текст на изображениях", "Text in images", "Текст на зображеннях", "Text in Bildern", "Testo nelle immagini", "Texto en imágenes", "Texte dans les images", "Texto em imagens", "النص في الصور", "छवियों में पाठ", "ছবিতে লেখা", "تصاویر میں متن", "图像中的文字")
        AddC("settings.nav", "Программа", "Program", "Програма", "Programm", "Programma", "Programa", "Programme", "Programa", "البرنامج", "प्रोग्राम", "প্রোগ্রাম", "پروگرام", "程序")

        ' --- N6-N11: page `general` (N8 is the existing key «Плавающие панели», Localization.Chrome.vb) ----------
        Add("Язык, оформление, запуск программы и перенос настроек целиком.", "Language, appearance, program start-up and moving all settings at once.", "Мова, оформлення, запуск програми й перенесення налаштувань цілком.", "Sprache, Darstellung, Programmstart und Übertragen aller Einstellungen.", "Lingua, aspetto, avvio del programma e trasferimento di tutte le impostazioni.", "Idioma, apariencia, inicio del programa y traslado de toda la configuración.", "Langue, apparence, démarrage du programme et transfert de tous les paramètres.", "Idioma, aparência, inicialização do programa e transferência de todas as configurações.", "اللغة والمظهر وبدء تشغيل البرنامج ونقل الإعدادات كلها.", "भाषा, रूप, प्रोग्राम की शुरुआत और सभी सेटिंग्स का एक साथ स्थानांतरण।", "ভাষা, চেহারা, প্রোগ্রাম চালু হওয়া এবং সব সেটিংস একসাথে স্থানান্তর।", "زبان، ظاہری شکل، پروگرام کا آغاز اور تمام ترتیبات کی ایک ساتھ منتقلی۔", "语言、外观、程序启动以及整体迁移设置。")
        Add("Язык и оформление", "Language and appearance", "Мова та оформлення", "Sprache und Darstellung", "Lingua e aspetto", "Idioma y apariencia", "Langue et apparence", "Idioma e aparência", "اللغة والمظهر", "भाषा और रूप", "ভাষা ও চেহারা", "زبان اور ظاہری شکل", "语言和外观")
        Add("Радиус скругления углов плавающих панелей в пикселях. 0 - прямые углы.", "Corner radius of the floating panels in pixels. 0 - square corners.", "Радіус заокруглення кутів плаваючих панелей у пікселях. 0 - прямі кути.", "Eckenradius der schwebenden Leisten in Pixeln. 0 - eckige Ecken.", "Raggio di arrotondamento degli angoli dei pannelli mobili in pixel. 0 - angoli retti.", "Radio de redondeo de las esquinas de los paneles flotantes en píxeles. 0 - esquinas rectas.", "Rayon d'arrondi des coins des panneaux flottants en pixels. 0 - coins droits.", "Raio de arredondamento dos cantos dos painéis flutuantes em pixels. 0 - cantos retos.", "نصف قطر تدوير زوايا اللوحات العائمة بالبكسل. 0 - زوايا قائمة.", "तैरते पैनलों के कोनों की गोलाई की त्रिज्या पिक्सेल में। 0 - सीधे कोने।", "ভাসমান প্যানেলের কোণের গোলাকার ব্যাসার্ধ পিক্সেলে। 0 - সোজা কোণ।", "تیرتے پینلوں کے کونوں کی گولائی کا رداس پکسلز میں۔ 0 - سیدھے کونے۔", "浮动面板圆角半径（像素）。0 - 直角。")
        Add("Перенос и сброс настроек", "Transfer and reset of settings", "Перенесення та скидання налаштувань", "Übertragen und Zurücksetzen der Einstellungen", "Trasferimento e ripristino delle impostazioni", "Traslado y restablecimiento de la configuración", "Transfert et réinitialisation des paramètres", "Transferência e redefinição das configurações", "نقل الإعدادات وإعادة تعيينها", "सेटिंग्स का स्थानांतरण और रीसेट", "সেটিংস স্থানান্তর ও রিসেট", "ترتیبات کی منتقلی اور ری سیٹ", "设置的迁移与重置")
        Add("Экспорт, импорт, возврат к умолчаниям", "Export, import, back to defaults", "Експорт, імпорт, повернення до типових", "Export, Import, Standardwerte", "Esportazione, importazione, ritorno ai valori predefiniti", "Exportar, importar, volver a los valores predeterminados", "Export, import, retour aux valeurs par défaut", "Exportar, importar, voltar ao padrão", "تصدير، استيراد، العودة إلى الإعدادات الافتراضية", "निर्यात, आयात, डिफ़ॉल्ट पर वापसी", "রপ্তানি, আমদানি, ডিফল্টে ফেরা", "برآمد، درآمد، پہلے سے طے شدہ پر واپسی", "导出、导入、恢复默认值")

        ' --- N22-N31: page `images` (N29 is one key for the three halo speeds, with the unit ms as a Latin abbreviation) ---
        Add("Как показывается изображение, что рисуется вокруг него и как идёт слайд-шоу.", "How the image is shown, what is drawn around it and how the slideshow runs.", "Як показується зображення, що малюється навколо нього і як іде слайд-шоу.", "Wie das Bild angezeigt wird, was um es herum gezeichnet wird und wie die Diashow abläuft.", "Come viene mostrata l'immagine, che cosa viene disegnato intorno e come procede la presentazione.", "Cómo se muestra la imagen, qué se dibuja a su alrededor y cómo funciona el pase de diapositivas.", "Comment l'image est affichée, ce qui est dessiné autour et comment se déroule le diaporama.", "Como a imagem é exibida, o que é desenhado ao redor dela e como a apresentação funciona.", "كيفية عرض الصورة وما يُرسم حولها وكيف يعمل عرض الشرائح.", "छवि कैसे दिखाई जाती है, उसके चारों ओर क्या बनाया जाता है और स्लाइडशो कैसे चलता है।", "ছবি কীভাবে দেখানো হয়, তার চারপাশে কী আঁকা হয় এবং স্লাইডশো কীভাবে চলে।", "تصویر کیسے دکھائی جاتی ہے، اس کے گرد کیا بنایا جاتا ہے اور سلائیڈ شو کیسے چلتا ہے۔", "图像如何显示、周围绘制什么以及幻灯片如何播放。")
        Add("Показ", "Display", "Показ", "Anzeige", "Visualizzazione", "Visualización", "Affichage", "Exibição", "العرض", "प्रदर्शन", "প্রদর্শন", "نمائش", "显示")
        Add("Сведения о файле", "File information", "Відомості про файл", "Dateiinformationen", "Informazioni sul file", "Información del archivo", "Informations sur le fichier", "Informações do arquivo", "معلومات الملف", "फ़ाइल की जानकारी", "ফাইলের তথ্য", "فائل کی معلومات", "文件信息")
        Add("Имя и позиция файла могут рисоваться поверх изображения; размеры, размер и дата добавляются в информационную строку с именем файла.", "The file name and position can be drawn over the image; dimensions, size and date are added to the information line with the file name.", "Ім'я та позиція файлу можуть малюватися поверх зображення; розміри, розмір і дата додаються до інформаційного рядка з іменем файлу.", "Dateiname und Position können über dem Bild gezeichnet werden; Abmessungen, Größe und Datum werden der Infozeile mit dem Dateinamen hinzugefügt.", "Il nome e la posizione del file possono essere disegnati sopra l'immagine; dimensioni, peso e data vengono aggiunti alla riga informativa con il nome del file.", "El nombre y la posición del archivo pueden dibujarse sobre la imagen; las dimensiones, el tamaño y la fecha se añaden a la línea de información con el nombre del archivo.", "Le nom et la position du fichier peuvent être dessinés sur l'image ; les dimensions, la taille et la date sont ajoutées à la ligne d'information avec le nom du fichier.", "O nome e a posição do arquivo podem ser desenhados sobre a imagem; dimensões, tamanho e data são adicionados à linha de informações com o nome do arquivo.", "يمكن رسم اسم الملف وموضعه فوق الصورة؛ وتُضاف الأبعاد والحجم والتاريخ إلى سطر المعلومات الذي يحمل اسم الملف.", "फ़ाइल का नाम और स्थिति छवि के ऊपर बनाई जा सकती है; आयाम, आकार और तिथि फ़ाइल नाम वाली जानकारी पंक्ति में जोड़े जाते हैं।", "ফাইলের নাম ও অবস্থান ছবির উপরে আঁকা যায়; মাপ, আকার ও তারিখ ফাইলের নামসহ তথ্যের সারিতে যোগ হয়।", "فائل کا نام اور مقام تصویر کے اوپر بنایا جا سکتا ہے؛ پیمائش، سائز اور تاریخ فائل کے نام والی معلوماتی سطر میں شامل ہوتی ہیں۔", "文件名和位置可绘制在图像上方；尺寸、大小和日期会添加到带文件名的信息行中。")
        Add("Сначала включите перспективный фон.", "Turn on the perspective background first.", "Спочатку увімкніть перспективний фон.", "Schalten Sie zuerst den perspektivischen Hintergrund ein.", "Attiva prima lo sfondo prospettico.", "Active primero el fondo en perspectiva.", "Activez d'abord le fond en perspective.", "Ative primeiro o fundo em perspectiva.", "فعّل الخلفية المنظورية أولاً.", "पहले परिप्रेक्ष्य पृष्ठभूमि चालू करें।", "আগে পরিপ্রেক্ষিত পটভূমি চালু করুন।", "پہلے تناظری پس منظر آن کریں۔", "请先开启透视背景。")
        Add("Сначала включите динамический ореол.", "Turn on the dynamic halo first.", "Спочатку увімкніть динамічний ореол.", "Schalten Sie zuerst den dynamischen Halo ein.", "Attiva prima l'alone dinamico.", "Active primero el halo dinámico.", "Activez d'abord le halo dynamique.", "Ative primeiro o halo dinâmico.", "فعّل الهالة الديناميكية أولاً.", "पहले गतिशील आभा चालू करें।", "আগে গতিশীল আভা চালু করুন।", "پہلے متحرک ہالہ آن کریں۔", "请先开启动态光晕。")
        Add("Сначала включите анимацию ореола.", "Turn on the halo animation first.", "Спочатку увімкніть анімацію ореолу.", "Schalten Sie zuerst die Halo-Animation ein.", "Attiva prima l'animazione dell'alone.", "Active primero la animación del halo.", "Activez d'abord l'animation du halo.", "Ative primeiro a animação do halo.", "فعّل حركة الهالة أولاً.", "पहले आभा एनिमेशन चालू करें।", "আগে আভার অ্যানিমেশন চালু করুন।", "پہلے ہالے کی حرکت آن کریں۔", "请先开启光晕动画。")
        Add("Медленная: 350 ms; Средняя: 175 ms; Быстрая: 88 ms.", "Slow: 350 ms; Medium: 175 ms; Fast: 88 ms.", "Повільна: 350 ms; Середня: 175 ms; Швидка: 88 ms.", "Langsam: 350 ms; Mittel: 175 ms; Schnell: 88 ms.", "Lenta: 350 ms; Media: 175 ms; Veloce: 88 ms.", "Lenta: 350 ms; Media: 175 ms; Rápida: 88 ms.", "Lente : 350 ms ; Moyenne : 175 ms ; Rapide : 88 ms.", "Lenta: 350 ms; Média: 175 ms; Rápida: 88 ms.", "بطيئة: 350 ms؛ متوسطة: 175 ms؛ سريعة: 88 ms.", "धीमी: 350 ms; मध्यम: 175 ms; तेज़: 88 ms।", "ধীর: 350 ms; মাঝারি: 175 ms; দ্রুত: 88 ms।", "سست: 350 ms؛ درمیانی: 175 ms؛ تیز: 88 ms۔", "慢：350 ms；中：175 ms；快：88 ms。")
        Add("Интервал слайд-шоу", "Slideshow interval", "Інтервал слайд-шоу", "Diashow-Intervall", "Intervallo della presentazione", "Intervalo del pase de diapositivas", "Intervalle du diaporama", "Intervalo da apresentação", "فاصل عرض الشرائح", "स्लाइडशो अंतराल", "স্লাইডশোর বিরতি", "سلائیڈ شو کا وقفہ", "幻灯片间隔")
        Add("Файлы идут по порядку папки или в случайном порядке без повторов до конца цикла.", "Files go in folder order or in random order with no repeats until the cycle ends.", "Файли йдуть за порядком папки або у випадковому порядку без повторів до кінця циклу.", "Die Dateien laufen in Ordnerreihenfolge oder in zufälliger Reihenfolge ohne Wiederholung bis zum Ende des Durchgangs.", "I file scorrono nell'ordine della cartella o in ordine casuale senza ripetizioni fino alla fine del ciclo.", "Los archivos van en el orden de la carpeta o en orden aleatorio sin repeticiones hasta el final del ciclo.", "Les fichiers défilent dans l'ordre du dossier ou dans un ordre aléatoire sans répétition jusqu'à la fin du cycle.", "Os arquivos seguem a ordem da pasta ou uma ordem aleatória sem repetições até o fim do ciclo.", "تُعرض الملفات بترتيب المجلد أو بترتيب عشوائي دون تكرار حتى نهاية الدورة.", "फ़ाइलें फ़ोल्डर के क्रम में या बिना दोहराव के यादृच्छिक क्रम में चक्र के अंत तक चलती हैं।", "ফাইলগুলো ফোল্ডারের ক্রমে বা চক্র শেষ না হওয়া পর্যন্ত পুনরাবৃত্তি ছাড়া এলোমেলো ক্রমে চলে।", "فائلیں فولڈر کی ترتیب میں یا چکر کے اختتام تک بغیر تکرار کے بے ترتیب ترتیب میں چلتی ہیں۔", "文件按文件夹顺序播放，或随机播放且在一轮结束前不重复。")

        ' --- N32-N42: pages `video` and `audio` (N33 «Воспроизведение» is an existing key) ----------------------
        Add("Как запускается и заканчивается видео, какие дорожки выбираются и чем его можно перематывать.", "How a video starts and ends, which tracks are chosen and how it can be wound.", "Як запускається й закінчується відео, які доріжки вибираються і чим його можна перемотувати.", "Wie ein Video startet und endet, welche Spuren gewählt werden und wie es gespult werden kann.", "Come si avvia e termina un video, quali tracce vengono scelte e come lo si può far scorrere.", "Cómo empieza y termina un vídeo, qué pistas se eligen y cómo se puede avanzar o retroceder.", "Comment une vidéo démarre et se termine, quelles pistes sont choisies et comment la faire défiler.", "Como um vídeo começa e termina, quais faixas são escolhidas e como avançá-lo ou retrocedê-lo.", "كيف يبدأ الفيديو وينتهي، وأي المسارات تُختار، وكيف يمكن تقديمه وإرجاعه.", "वीडियो कैसे शुरू और समाप्त होता है, कौन-से ट्रैक चुने जाते हैं और उसे कैसे आगे-पीछे किया जा सकता है।", "ভিডিও কীভাবে শুরু ও শেষ হয়, কোন ট্র্যাক বেছে নেওয়া হয় এবং কীভাবে তা সামনে-পেছনে নেওয়া যায়।", "ویڈیو کیسے شروع اور ختم ہوتی ہے، کون سے ٹریک چنے جاتے ہیں اور اسے کیسے آگے پیچھے کیا جا سکتا ہے۔", "视频如何开始和结束、选择哪些轨道以及如何快进快退。")
        Add("Скрывать указатель мыши через", "Hide the mouse pointer after", "Приховувати вказівник миші через", "Mauszeiger ausblenden nach", "Nascondi il puntatore del mouse dopo", "Ocultar el puntero del ratón tras", "Masquer le pointeur de la souris après", "Ocultar o ponteiro do mouse após", "إخفاء مؤشر الفأرة بعد", "इतने समय बाद माउस पॉइंटर छिपाएँ", "এত সময় পরে মাউস পয়েন্টার লুকান", "اتنی دیر بعد ماؤس پوائنٹر چھپائیں", "鼠标指针隐藏延迟")
        Add("Задержка скрытия панели управления видео", "Delay before the video controls hide", "Затримка приховування панелі керування відео", "Verzögerung bis zum Ausblenden der Videosteuerung", "Ritardo prima che i controlli video si nascondano", "Retraso antes de ocultar los controles de vídeo", "Délai avant le masquage des commandes vidéo", "Atraso antes de ocultar os controles de vídeo", "مهلة قبل إخفاء عناصر التحكم في الفيديو", "वीडियो नियंत्रण छिपने से पहले की देरी", "ভিডিও নিয়ন্ত্রণ লুকানোর আগের বিলম্ব", "ویڈیو کنٹرول چھپنے سے پہلے کی تاخیر", "视频控制栏隐藏前的延迟")
        Add("Короткий шаг перемотки", "Short seek step", "Короткий крок перемотування", "Kurzer Spulschritt", "Passo di avanzamento breve", "Paso de avance corto", "Pas de déplacement court", "Passo de avanço curto", "خطوة تقديم قصيرة", "छोटा सीक चरण", "ছোট সিক ধাপ", "مختصر سیک قدم", "短跳转步长")
        Add("Средний шаг перемотки", "Medium seek step", "Середній крок перемотування", "Mittlerer Spulschritt", "Passo di avanzamento medio", "Paso de avance medio", "Pas de déplacement moyen", "Passo de avanço médio", "خطوة تقديم متوسطة", "मध्यम सीक चरण", "মাঝারি সিক ধাপ", "درمیانہ سیک قدم", "中跳转步长")
        Add("Длинный шаг перемотки", "Long seek step", "Довгий крок перемотування", "Langer Spulschritt", "Passo di avanzamento lungo", "Paso de avance largo", "Pas de déplacement long", "Passo de avanço longo", "خطوة تقديم طويلة", "लंबा सीक चरण", "লম্বা সিক ধাপ", "طویل سیک قدم", "长跳转步长")
        Add("Переход между звуковыми файлами, громкость по умолчанию, панель плеера и таймер сна.", "Moving between sound files, the default volume, the player panel and the sleep timer.", "Перехід між звуковими файлами, гучність за замовчуванням, панель програвача й таймер сну.", "Wechsel zwischen Audiodateien, Standardlautstärke, Player-Leiste und Schlaftimer.", "Passaggio tra i file audio, volume predefinito, pannello del lettore e timer di spegnimento.", "Paso entre archivos de sonido, volumen predeterminado, panel del reproductor y temporizador de apagado.", "Passage entre les fichiers audio, volume par défaut, panneau du lecteur et minuterie de veille.", "Passagem entre arquivos de som, volume padrão, painel do player e temporizador de desligamento.", "التنقل بين الملفات الصوتية، ومستوى الصوت الافتراضي، ولوحة المشغل، ومؤقت النوم.", "ध्वनि फ़ाइलों के बीच जाना, डिफ़ॉल्ट वॉल्यूम, प्लेयर पैनल और स्लीप टाइमर।", "শব্দ ফাইলের মধ্যে যাওয়া, ডিফল্ট ভলিউম, প্লেয়ার প্যানেল ও স্লিপ টাইমার।", "آواز کی فائلوں کے درمیان جانا، پہلے سے طے شدہ آواز، پلیئر پینل اور سلیپ ٹائمر۔", "在声音文件间切换、默认音量、播放器面板和睡眠定时器。")
        Add("Громкость по умолчанию", "Default volume", "Гучність за замовчуванням", "Standardlautstärke", "Volume predefinito", "Volumen predeterminado", "Volume par défaut", "Volume padrão", "مستوى الصوت الافتراضي", "डिफ़ॉल्ट वॉल्यूम", "ডিফল্ট ভলিউম", "پہلے سے طے شدہ آواز", "默认音量")
        Add("Общий звук: аудио и видео. Начальная громкость воспроизведения, от 0 до 100 %.", "Common sound: audio and video. Starting playback volume, from 0 to 100 %.", "Спільний звук: аудіо й відео. Початкова гучність відтворення, від 0 до 100 %.", "Gemeinsamer Ton: Audio und Video. Anfangslautstärke der Wiedergabe, von 0 bis 100 %.", "Audio comune: audio e video. Volume iniziale di riproduzione, da 0 a 100 %.", "Sonido común: audio y vídeo. Volumen inicial de reproducción, de 0 a 100 %.", "Son commun : audio et vidéo. Volume de lecture au démarrage, de 0 à 100 %.", "Som comum: áudio e vídeo. Volume inicial de reprodução, de 0 a 100 %.", "صوت مشترك: الصوت والفيديو. مستوى صوت التشغيل الأولي، من 0 إلى 100 %.", "साझा ध्वनि: ऑडियो और वीडियो। प्लेबैक की आरंभिक वॉल्यूम, 0 से 100 % तक।", "সাধারণ শব্দ: অডিও ও ভিডিও। প্লেব্যাকের শুরুর ভলিউম, 0 থেকে 100 %।", "مشترکہ آواز: آڈیو اور ویڈیو۔ پلے بیک کی ابتدائی آواز، 0 سے 100 % تک۔", "共用声音：音频和视频。播放起始音量，0 至 100 %。")
        Add("Таймер сна", "Sleep timer", "Таймер сну", "Schlaftimer", "Timer di spegnimento", "Temporizador de apagado", "Minuterie de veille", "Temporizador de desligamento", "مؤقت النوم", "स्लीप टाइमर", "স্লিপ টাইমার", "سلیپ ٹائمر", "睡眠定时器")

        ' --- N43-N50: pages `files` and `file-manager` -------------------------------------------------------------
        Add("Что происходит при копировании, перемещении и удалении файла и как читаются архивы и защищённые файлы.", "What happens when a file is copied, moved or deleted, and how archives and protected files are read.", "Що відбувається під час копіювання, переміщення й видалення файлу і як читаються архіви та захищені файли.", "Was beim Kopieren, Verschieben und Löschen einer Datei geschieht und wie Archive und geschützte Dateien gelesen werden.", "Che cosa succede quando un file viene copiato, spostato o eliminato e come vengono letti archivi e file protetti.", "Qué ocurre al copiar, mover o eliminar un archivo y cómo se leen los archivos comprimidos y los archivos protegidos.", "Ce qui se passe lorsqu'un fichier est copié, déplacé ou supprimé, et comment les archives et les fichiers protégés sont lus.", "O que acontece quando um arquivo é copiado, movido ou excluído e como arquivos compactados e arquivos protegidos são lidos.", "ما يحدث عند نسخ ملف أو نقله أو حذفه، وكيف تُقرأ الأرشيفات والملفات المحمية.", "फ़ाइल को कॉपी करने, ले जाने या हटाने पर क्या होता है और संग्रह तथा सुरक्षित फ़ाइलें कैसे पढ़ी जाती हैं।", "ফাইল কপি, সরানো বা মুছে ফেলার সময় কী ঘটে এবং আর্কাইভ ও সুরক্ষিত ফাইল কীভাবে পড়া হয়।", "فائل کو کاپی کرنے، منتقل کرنے یا حذف کرنے پر کیا ہوتا ہے اور آرکائیو اور محفوظ فائلیں کیسے پڑھی جاتی ہیں۔", "复制、移动或删除文件时会发生什么，以及如何读取压缩包和受保护的文件。")
        Add("Копирование и перемещение", "Copy and move", "Копіювання та переміщення", "Kopieren und Verschieben", "Copia e spostamento", "Copiar y mover", "Copie et déplacement", "Copiar e mover", "النسخ والنقل", "कॉपी करना और ले जाना", "কপি ও সরানো", "کاپی اور منتقلی", "复制和移动")
        Add("Удаление и подтверждения", "Deletion and confirmations", "Видалення та підтвердження", "Löschen und Bestätigungen", "Eliminazione e conferme", "Eliminación y confirmaciones", "Suppression et confirmations", "Exclusão e confirmações", "الحذف والتأكيدات", "हटाना और पुष्टियाँ", "মুছে ফেলা ও নিশ্চিতকরণ", "حذف اور تصدیقات", "删除和确认")
        Add("Архивы и защищённые файлы", "Archives and protected files", "Архіви та захищені файли", "Archive und geschützte Dateien", "Archivi e file protetti", "Archivos comprimidos y archivos protegidos", "Archives et fichiers protégés", "Arquivos compactados e arquivos protegidos", "الأرشيفات والملفات المحمية", "संग्रह और सुरक्षित फ़ाइलें", "আর্কাইভ ও সুরক্ষিত ফাইল", "آرکائیو اور محفوظ فائلیں", "压缩包和受保护的文件")
        Add("Лимит одной записи архива", "Limit of one archive entry", "Ліміт одного запису архіву", "Grenze für einen Archiveintrag", "Limite di una voce dell'archivio", "Límite de una entrada del archivo comprimido", "Limite d'une entrée d'archive", "Limite de uma entrada do arquivo compactado", "حد إدخال واحد في الأرشيف", "संग्रह की एक प्रविष्टि की सीमा", "আর্কাইভের একটি এন্ট্রির সীমা", "آرکائیو کے ایک اندراج کی حد", "单个压缩包条目上限")
        Add("Помнить пароль", "Remember the password", "Пам'ятати пароль", "Passwort merken", "Ricorda la password", "Recordar la contraseña", "Mémoriser le mot de passe", "Lembrar a senha", "تذكّر كلمة المرور", "पासवर्ड याद रखें", "পাসওয়ার্ড মনে রাখুন", "پاس ورڈ یاد رکھیں", "记住密码")
        Add("Как выглядит файловый менеджер панели, какие файлы он показывает и какие места есть в его списке.", "How the panel's file manager looks, which files it shows and which places its list has.", "Який вигляд має файловий менеджер панелі, які файли він показує і які місця є в його списку.", "Wie der Dateimanager der Leiste aussieht, welche Dateien er zeigt und welche Orte seine Liste enthält.", "Come appare il gestore file del pannello, quali file mostra e quali posizioni ha il suo elenco.", "Cómo se ve el administrador de archivos del panel, qué archivos muestra y qué ubicaciones tiene su lista.", "L'apparence du gestionnaire de fichiers du panneau, les fichiers qu'il affiche et les emplacements de sa liste.", "Como o gerenciador de arquivos do painel aparece, quais arquivos ele mostra e quais locais estão em sua lista.", "كيف يبدو مدير الملفات في اللوحة، وأي الملفات يعرضها، وأي المواقع في قائمته.", "पैनल का फ़ाइल प्रबंधक कैसा दिखता है, कौन-सी फ़ाइलें दिखाता है और उसकी सूची में कौन-से स्थान हैं।", "প্যানেলের ফাইল ম্যানেজার দেখতে কেমন, কোন ফাইল দেখায় এবং তার তালিকায় কোন কোন স্থান আছে।", "پینل کا فائل منیجر کیسا دکھتا ہے، کون سی فائلیں دکھاتا ہے اور اس کی فہرست میں کون سے مقامات ہیں۔", "面板的文件管理器的外观、显示哪些文件以及其列表中有哪些位置。")
        Add("Вид и содержимое", "View and content", "Вигляд і вміст", "Ansicht und Inhalt", "Vista e contenuto", "Vista y contenido", "Affichage et contenu", "Exibição e conteúdo", "العرض والمحتوى", "दृश्य और सामग्री", "দৃশ্য ও বিষয়বস্তু", "منظر اور مواد", "视图和内容")

        ' --- N75-N79: pages `ocr` and `translation` (N76 «Не установлено: пакет {0}» is already in Localization.AppUx.vb) -------
        Add("Распознавание текста на изображениях: язык, качество и языковые данные.", "Recognising text in images: language, quality and language data.", "Розпізнавання тексту на зображеннях: мова, якість і мовні дані.", "Texterkennung in Bildern: Sprache, Qualität und Sprachdaten.", "Riconoscimento del testo nelle immagini: lingua, qualità e dati linguistici.", "Reconocimiento de texto en imágenes: idioma, calidad y datos de idioma.", "Reconnaissance de texte dans les images : langue, qualité et données linguistiques.", "Reconhecimento de texto em imagens: idioma, qualidade e dados de idioma.", "التعرف على النص في الصور: اللغة والجودة وبيانات اللغة.", "छवियों में पाठ की पहचान: भाषा, गुणवत्ता और भाषा डेटा।", "ছবিতে লেখা শনাক্তকরণ: ভাষা, মান ও ভাষার ডেটা।", "تصاویر میں متن کی شناخت: زبان، معیار اور زبان کا ڈیٹا۔", "识别图像中的文字：语言、质量和语言数据。")
        Add("Чем и на какой язык переводить распознанный текст и как показывать перевод поверх изображения.", "What translates the recognised text, into which language, and how the translation is shown over the image.", "Чим і якою мовою перекладати розпізнаний текст і як показувати переклад поверх зображення.", "Womit und in welche Sprache der erkannte Text übersetzt wird und wie die Übersetzung über dem Bild angezeigt wird.", "Con che cosa e in quale lingua tradurre il testo riconosciuto e come mostrare la traduzione sopra l'immagine.", "Con qué y a qué idioma se traduce el texto reconocido y cómo se muestra la traducción sobre la imagen.", "Avec quoi et dans quelle langue traduire le texte reconnu, et comment afficher la traduction sur l'image.", "Com o que e para qual idioma traduzir o texto reconhecido e como exibir a tradução sobre a imagem.", "ما الذي يترجم النص المُتعرَّف عليه وإلى أي لغة، وكيف تظهر الترجمة فوق الصورة.", "पहचाने गए पाठ का अनुवाद किससे और किस भाषा में हो, और अनुवाद छवि के ऊपर कैसे दिखे।", "শনাক্ত করা লেখা কী দিয়ে ও কোন ভাষায় অনুবাদ হবে এবং অনুবাদ ছবির উপরে কীভাবে দেখানো হবে।", "شناخت شدہ متن کا ترجمہ کس سے اور کس زبان میں ہو، اور ترجمہ تصویر کے اوپر کیسے دکھایا جائے۔", "用什么、翻译成哪种语言来翻译识别出的文字，以及译文如何显示在图像上方。")
        Add("Язык и панель перевода", "Language and translation panel", "Мова та панель перекладу", "Sprache und Übersetzungsleiste", "Lingua e pannello di traduzione", "Idioma y panel de traducción", "Langue et panneau de traduction", "Idioma e painel de tradução", "اللغة ولوحة الترجمة", "भाषा और अनुवाद पैनल", "ভাষা ও অনুবাদ প্যানেল", "زبان اور ترجمے کا پینل", "语言和翻译面板")
        Add("Переводчик", "Translator", "Перекладач", "Übersetzer", "Traduttore", "Traductor", "Traducteur", "Tradutor", "المترجم", "अनुवादक", "অনুবাদক", "مترجم", "翻译器")

        ' --- N80-N94: pages `storage` and `about` (N89 «Название» is already in Localization.Resources.vb) --------------
        Add("Кэши программы: сколько места они могут занять, сколько занимают сейчас и как их очистить.", "Program caches: how much space they may take, how much they take now and how to clear them.", "Кеші програми: скільки місця вони можуть займати, скільки займають зараз і як їх очистити.", "Programmcaches: wie viel Platz sie belegen dürfen, wie viel sie jetzt belegen und wie man sie leert.", "Cache del programma: quanto spazio possono occupare, quanto ne occupano ora e come svuotarle.", "Cachés del programa: cuánto espacio pueden ocupar, cuánto ocupan ahora y cómo vaciarlas.", "Caches du programme : l'espace qu'ils peuvent occuper, celui qu'ils occupent maintenant et comment les vider.", "Caches do programa: quanto espaço podem ocupar, quanto ocupam agora e como limpá-los.", "ذاكرات التخزين المؤقت للبرنامج: كم من المساحة يمكن أن تشغل، وكم تشغل الآن، وكيف تُفرَّغ.", "प्रोग्राम के कैश: वे कितनी जगह ले सकते हैं, अभी कितनी ले रहे हैं और उन्हें कैसे साफ़ करें।", "প্রোগ্রামের ক্যাশ: সেগুলি কতটা জায়গা নিতে পারে, এখন কতটা নিচ্ছে এবং কীভাবে পরিষ্কার করবেন।", "پروگرام کے کیش: یہ کتنی جگہ لے سکتے ہیں، ابھی کتنی لے رہے ہیں اور انہیں کیسے صاف کریں۔", "程序缓存：可以占用多少空间、当前占用多少以及如何清除。")
        Add("Кэш декодирования", "Decoding cache", "Кеш декодування", "Dekodierungscache", "Cache di decodifica", "Caché de decodificación", "Cache de décodage", "Cache de decodificação", "ذاكرة فك الترميز المؤقتة", "डिकोडिंग कैश", "ডিকোডিং ক্যাশ", "ڈی کوڈنگ کیش", "解码缓存")
        Add("Кэш миниатюр панели", "Panel thumbnail cache", "Кеш мініатюр панелі", "Miniaturcache der Leiste", "Cache delle miniature del pannello", "Caché de miniaturas del panel", "Cache des vignettes du panneau", "Cache de miniaturas do painel", "ذاكرة الصور المصغرة للوحة", "पैनल थंबनेल कैश", "প্যানেলের থাম্বনেইল ক্যাশ", "پینل تھمب نیل کیش", "面板缩略图缓存")
        Add("Лимит кэша архивов", "Archive cache limit", "Ліміт кешу архівів", "Grenze des Archivcaches", "Limite della cache degli archivi", "Límite de la caché de archivos comprimidos", "Limite du cache des archives", "Limite do cache de arquivos compactados", "حد ذاكرة الأرشيفات المؤقتة", "संग्रह कैश की सीमा", "আর্কাইভ ক্যাশের সীমা", "آرکائیو کیش کی حد", "压缩包缓存上限")
        Add("Кэш сетевых ресурсов", "Network resource cache", "Кеш мережевих ресурсів", "Cache der Netzwerkressourcen", "Cache delle risorse di rete", "Caché de recursos de red", "Cache des ressources réseau", "Cache de recursos de rede", "ذاكرة موارد الشبكة المؤقتة", "नेटवर्क संसाधन कैश", "নেটওয়ার্ক রিসোর্স ক্যাশ", "نیٹ ورک وسائل کیش", "网络资源缓存")
        Add("Максимальный размер OCR-кэша", "Maximum size of the OCR cache", "Максимальний розмір OCR-кешу", "Maximale Größe des OCR-Caches", "Dimensione massima della cache OCR", "Tamaño máximo de la caché de OCR", "Taille maximale du cache OCR", "Tamanho máximo do cache de OCR", "الحد الأقصى لحجم ذاكرة OCR المؤقتة", "OCR कैश का अधिकतम आकार", "OCR ক্যাশের সর্বোচ্চ আকার", "OCR کیش کا زیادہ سے زیادہ سائز", "OCR 缓存的最大大小")
        Add("Очистить: {0} МБ", "Clear: {0} MB", "Очистити: {0} МБ", "Leeren: {0} MB", "Svuota: {0} MB", "Vaciar: {0} MB", "Vider : {0} Mo", "Limpar: {0} MB", "مسح: {0} ميغابايت", "साफ़ करें: {0} MB", "পরিষ্কার করুন: {0} MB", "صاف کریں: {0} MB", "清除：{0} MB")
        Add("Версия программы, поддержка, ссылки на сайты и связанные проекты.", "Program version, support, links to the sites and related projects.", "Версія програми, підтримка, посилання на сайти й пов'язані проєкти.", "Programmversion, Support, Links zu den Websites und verwandte Projekte.", "Versione del programma, supporto, collegamenti ai siti e progetti correlati.", "Versión del programa, soporte, enlaces a los sitios y proyectos relacionados.", "Version du programme, assistance, liens vers les sites et projets associés.", "Versão do programa, suporte, links para os sites e projetos relacionados.", "إصدار البرنامج، والدعم، وروابط المواقع، والمشاريع ذات الصلة.", "प्रोग्राम का संस्करण, सहायता, साइटों के लिंक और संबंधित परियोजनाएँ।", "প্রোগ্রামের সংস্করণ, সহায়তা, সাইটের লিংক ও সম্পর্কিত প্রকল্প।", "پروگرام کا ورژن، معاونت، سائٹس کے لنکس اور متعلقہ منصوبے۔", "程序版本、支持、网站链接和相关项目。")
        Add("Папка временных файлов", "Temporary files folder", "Папка тимчасових файлів", "Ordner für temporäre Dateien", "Cartella dei file temporanei", "Carpeta de archivos temporales", "Dossier des fichiers temporaires", "Pasta de arquivos temporários", "مجلد الملفات المؤقتة", "अस्थायी फ़ाइलों का फ़ोल्डर", "অস্থায়ী ফাইলের ফোল্ডার", "عارضی فائلوں کا فولڈر", "临时文件文件夹")
        Add("Здесь программы хранят временные файлы; папку можно разместить на быстром диске. Пустое поле - системная папка TEMP Windows. Изменение действует после перезапуска программ.", "The programs keep their temporary files here; the folder can be on a fast disk. Empty means the Windows TEMP folder. A change takes effect after the programs restart.", "Тут програми зберігають тимчасові файли; папку можна розмістити на швидкому диску. Порожнє поле - системна папка TEMP Windows. Зміна діє після перезапуску програм.", "Hier legen die Programme temporäre Dateien ab; der Ordner kann auf einem schnellen Laufwerk liegen. Leer bedeutet der TEMP-Ordner von Windows. Eine Änderung gilt nach dem Neustart der Programme.", "Qui i programmi conservano i file temporanei; la cartella può stare su un disco veloce. Vuoto indica la cartella TEMP di Windows. La modifica ha effetto dopo il riavvio dei programmi.", "Aquí los programas guardan los archivos temporales; la carpeta puede estar en un disco rápido. Vacío significa la carpeta TEMP de Windows. El cambio se aplica al reiniciar los programas.", "Les programmes y conservent leurs fichiers temporaires ; le dossier peut se trouver sur un disque rapide. Vide signifie le dossier TEMP de Windows. La modification prend effet après le redémarrage des programmes.", "Aqui os programas guardam os arquivos temporários; a pasta pode ficar em um disco rápido. Vazio significa a pasta TEMP do Windows. A alteração vale depois de reiniciar os programas.", "هنا تحفظ البرامج ملفاتها المؤقتة، ويمكن وضع المجلد على قرص سريع. الحقل الفارغ يعني مجلد TEMP في Windows. يسري التغيير بعد إعادة تشغيل البرامج.", "प्रोग्राम अपनी अस्थायी फ़ाइलें यहाँ रखते हैं; यह फ़ोल्डर किसी तेज़ डिस्क पर हो सकता है। खाली होने पर Windows का TEMP फ़ोल्डर इस्तेमाल होता है। बदलाव प्रोग्राम दोबारा शुरू करने पर लागू होता है।", "প্রোগ্রামগুলি তাদের অস্থায়ী ফাইল এখানে রাখে; ফোল্ডারটি দ্রুত ডিস্কে রাখা যায়। খালি থাকলে Windows-এর TEMP ফোল্ডার ব্যবহৃত হয়। পরিবর্তন প্রোগ্রাম আবার চালু করার পর কার্যকর হয়।", "پروگرام اپنی عارضی فائلیں یہاں رکھتے ہیں؛ فولڈر کسی تیز ڈسک پر رکھا جا سکتا ہے۔ خالی ہونے پر Windows کا TEMP فولڈر استعمال ہوتا ہے۔ تبدیلی پروگرام دوبارہ شروع کرنے کے بعد لاگو ہوتی ہے۔", "程序在此保存临时文件；该文件夹可以放在高速磁盘上。留空表示使用 Windows 的 TEMP 文件夹。更改在程序重新启动后生效。")
        Add("Нужен полный путь к папке на диске с буквой, например D:\Temp. Сетевые пути не подходят.", "A full path to a folder on a lettered drive is needed, for example D:\Temp. Network paths are not accepted.", "Потрібен повний шлях до папки на диску з літерою, наприклад D:\Temp. Мережеві шляхи не підходять.", "Erforderlich ist ein vollständiger Pfad zu einem Ordner auf einem Laufwerk mit Buchstaben, zum Beispiel D:\Temp. Netzwerkpfade werden nicht akzeptiert.", "Serve il percorso completo di una cartella su un'unità con lettera, ad esempio D:\Temp. I percorsi di rete non sono accettati.", "Se necesita la ruta completa de una carpeta en una unidad con letra, por ejemplo D:\Temp. No se admiten rutas de red.", "Il faut le chemin complet d'un dossier sur un lecteur avec une lettre, par exemple D:\Temp. Les chemins réseau ne sont pas acceptés.", "É necessário o caminho completo de uma pasta em uma unidade com letra, por exemplo D:\Temp. Caminhos de rede não são aceitos.", "يلزم مسار كامل لمجلد على محرك أقراص له حرف، مثل D:\Temp. مسارات الشبكة غير مقبولة.", "अक्षर वाली ड्राइव पर किसी फ़ोल्डर का पूरा पथ चाहिए, जैसे D:\Temp। नेटवर्क पथ स्वीकार नहीं होते।", "অক্ষরযুক্ত ড্রাইভে থাকা কোনো ফোল্ডারের পূর্ণ পথ দরকার, যেমন D:\Temp। নেটওয়ার্ক পথ গ্রহণ করা হয় না।", "حرف والی ڈرائیو پر کسی فولڈر کا مکمل راستہ درکار ہے، مثلاً D:\Temp۔ نیٹ ورک کے راستے قبول نہیں کیے جاتے۔", "需要带盘符驱动器上某个文件夹的完整路径，例如 D:\Temp。不接受网络路径。")
        Add("Версия и обновления", "Version and updates","Версія та оновлення", "Version und Updates", "Versione e aggiornamenti", "Versión y actualizaciones", "Version et mises à jour", "Versão e atualizações", "الإصدار والتحديثات", "संस्करण और अपडेट", "সংস্করণ ও আপডেট", "ورژن اور اپ ڈیٹس", "版本和更新")
        Add("Описание", "Description", "Опис", "Beschreibung", "Descrizione", "Descripción", "Description", "Descrição", "الوصف", "विवरण", "বিবরণ", "تفصیل", "说明")
        Add("Версия", "Version", "Версія", "Version", "Versione", "Versión", "Version", "Versão", "الإصدار", "संस्करण", "সংস্করণ", "ورژن", "版本")
        Add("Медиа- и файловый менеджер: просмотр и сортировка фото и видео одной клавишей, работа с файлами в папках, на серверах и устройствах.", "A media and file manager: view and sort photos and videos with one key, manage files in folders, on servers and on devices.", "Медіа- та файловий менеджер: перегляд і сортування фото та відео однією клавішею, робота з файлами в папках, на серверах і пристроях.", "Medien- und Dateimanager: Fotos und Videos mit einer Taste ansehen und sortieren, Dateien in Ordnern, auf Servern und auf Geräten verwalten.", "Gestore di media e file: visualizza e ordina foto e video con un tasto, gestisci i file in cartelle, su server e su dispositivi.", "Gestor de medios y archivos: ve y ordena fotos y vídeos con una tecla, gestiona archivos en carpetas, en servidores y en dispositivos.", "Gestionnaire de médias et fichiers : affichez et triez photos et vidéos d'une touche, gérez les fichiers dans des dossiers, sur des serveurs et sur des appareils.", "Gerenciador de mídia e arquivos: veja e organize fotos e vídeos com uma tecla, gerencie arquivos em pastas, em servidores e em dispositivos.", "مدير وسائط وملفات: اعرض الصور والفيديو ورتّبها بمفتاح واحد، وأدِر الملفات في المجلدات وعلى الخوادم والأجهزة.", "मीडिया और फ़ाइल मैनेजर: एक कुंजी से फ़ोटो और वीडियो देखें और छाँटें, फ़ोल्डरों, सर्वरों और उपकरणों पर फ़ाइलें प्रबंधित करें।", "মিডিয়া ও ফাইল ম্যানেজার: এক কী-তে ছবি ও ভিডিও দেখুন ও সাজান, ফোল্ডার, সার্ভার ও ডিভাইসে ফাইল পরিচালনা করুন।", "میڈیا اور فائل مینیجر: ایک کلید سے تصاویر اور ویڈیو دیکھیں اور ترتیب دیں، فولڈرز، سرورز اور آلات پر فائلیں منظم کریں۔", "媒体与文件管理器：一键查看并整理照片和视频，管理文件夹、服务器和设备上的文件。")
        Add("Поддержка", "Support", "Підтримка", "Support", "Supporto", "Soporte", "Assistance", "Suporte", "الدعم", "सहायता", "সহায়তা", "معاونت", "支持")
        Add("Лицензии и сайты", "Licences and sites", "Ліцензії та сайти", "Lizenzen und Websites", "Licenze e siti", "Licencias y sitios", "Licences et sites", "Licenças e sites", "التراخيص والمواقع", "लाइसेंस और साइटें", "লাইসেন্স ও সাইট", "لائسنس اور سائٹس", "许可证和网站")

        ' --- N12-N21: page `recipients` (FMSWIN-0476, 20-C2) --------------------------------------------------------
        Add("Папки, куда уходит файл по клавишам 0-9 и Delete (Shift + цифра верхнего ряда копирует вместо переноса, оригинал остаётся на месте), и таблица этих папок поверх изображения.",
            "Folders a file goes to with keys 0-9 and Delete (Shift + a top-row digit copies instead of moving, keeping the original in place), and the table of these folders over the image.",
            "Папки, куди переходить файл за клавішами 0-9 і Delete (Shift + цифра верхнього ряду копіює замість перенесення, оригінал лишається на місці), та таблиця цих папок поверх зображення.",
            "Ordner, in die eine Datei mit den Tasten 0-9 und Entf gelangt (Shift + Ziffer aus der oberen Reihe kopiert statt zu verschieben, das Original bleibt erhalten), sowie die Tabelle dieser Ordner über dem Bild.",
            "Cartelle in cui va un file con i tasti 0-9 e Canc (Shift + cifra della riga superiore copia invece di spostare, lasciando l'originale), e la tabella di queste cartelle sopra l'immagine.",
            "Carpetas a las que va un archivo con las teclas 0-9 y Supr (Shift + número de la fila superior copia en lugar de mover, conservando el original), y la tabla de estas carpetas sobre la imagen.",
            "Dossiers où un fichier est envoyé avec les touches 0-9 et Suppr (Maj + chiffre de la rangée supérieure copie au lieu de déplacer, en gardant l'original), et le tableau de ces dossiers au-dessus de l'image.",
            "Pastas para onde um arquivo vai com as teclas 0-9 e Delete (Shift + dígito da linha superior copia em vez de mover, mantendo o original), e a tabela dessas pastas sobre a imagem.",
            "المجلدات التي ينتقل إليها الملف بالمفاتيح 0-9 و Delete (Shift مع رقم من الصف العلوي ينسخ بدلاً من النقل مع بقاء الأصل)، وجدول هذه المجلدات فوق الصورة.",
            "वे फ़ोल्डर जिनमें 0-9 और Delete कुंजियों से फ़ाइल जाती है (ऊपरी पंक्ति के अंक के साथ Shift ले जाने के बजाय कॉपी करता है, मूल फ़ाइल वहीं रहती है), और छवि के ऊपर इन फ़ोल्डरों की तालिका।",
            "0-9 এবং Delete কী দিয়ে ফাইল যে ফোল্ডারগুলোতে যায় (ওপরের সারির সংখ্যার সঙ্গে Shift চাপলে সরানোর বদলে কপি হয়, মূল ফাইল সেখানেই থাকে), এবং ছবির উপরে সেই ফোল্ডারগুলোর তালিকা।",
            "وہ فولڈرز جہاں 0-9 اور Delete کلیدوں سے فائل جاتی ہے (اوپر کی قطار کے ہندسے کے ساتھ Shift منتقل کرنے کے بجائے کاپی کرتا ہے، اصل فائل وہیں رہتی ہے)، اور تصویر کے اوپر ان فولڈرز کی جدول۔",
            "按 0-9 和 Delete 键时文件移入的文件夹（Shift + 上排数字键会改为复制而非移动，原文件保留），以及显示在图像上方的文件夹表。")
        Add("Папки получателей",
            "Destination folders", "Папки отримувачів", "Zielordner", "Cartelle di destinazione",
            "Carpetas de destino", "Dossiers de destination", "Pastas de destino", "مجلدات الوجهة",
            "गंतव्य फ़ोल्डर", "গন্তব্য ফোল্ডার", "منزل کے فولڈرز", "目标文件夹")
        Add("Задано папок: {0} из 10",
            "Folders set: {0} of 10", "Задано папок: {0} із 10", "Festgelegte Ordner: {0} von 10", "Cartelle impostate: {0} su 10",
            "Carpetas definidas: {0} de 10", "Dossiers définis : {0} sur 10", "Pastas definidas: {0} de 10", "المجلدات المحددة: {0} من 10",
            "सेट किए गए फ़ोल्डर: 10 में से {0}", "নির্ধারিত ফোল্ডার: 10টির মধ্যে {0}", "مقررہ فولڈرز: 10 میں سے {0}", "已设置文件夹：{0} / 10")
        Add("Клавиша",
            "Key", "Клавіша", "Taste", "Tasto",
            "Tecla", "Touche", "Tecla", "المفتاح",
            "कुंजी", "কী", "کلید", "按键")
        Add("Каталог-получатель",
            "Destination folder", "Папка-отримувач", "Zielordner", "Cartella di destinazione",
            "Carpeta de destino", "Dossier de destination", "Pasta de destino", "مجلد الوجهة",
            "गंतव्य फ़ोल्डर", "গন্তব্য ফোল্ডার", "منزل فولڈر", "目标文件夹")
        Add("F2 - ввести путь вручную, кнопка «Папка на этом компьютере..» - выбрать папку.",
            "Press F2 to type a path, or use «Folder on this computer..» to pick one.",
            "F2 - ввести шлях вручну, кнопка «Папка на цьому комп'ютері..» - вибрати папку.",
            "F2 gibt den Pfad ein, «Ordner auf diesem Computer..» wählt ihn aus.",
            "F2 per scrivere il percorso, «Cartella su questo computer..» per sceglierla.",
            "F2 para escribir la ruta o «Carpeta en este equipo..» para elegirla.",
            "F2 pour saisir un chemin, «Dossier sur cet ordinateur..» pour en choisir un.",
            "F2 para digitar o caminho ou «Pasta neste computador..» para escolher uma.",
            "اضغط F2 لكتابة المسار يدوياً أو «مجلد على هذا الكمبيوتر..» لاختيار مجلد.",
            "पथ लिखने के लिए F2 दबाएँ या «इस कंप्यूटर पर फ़ोल्डर..» चुनें।",
            "পাথ লিখতে F2 চাপুন বা «এই কম্পিউটারের ফোল্ডার..» বেছে নিন।",
            "راستہ لکھنے کے لیے F2 دبائیں یا «اس کمپیوٹر پر فولڈر..» منتخب کریں۔",
            "按 F2 手动输入路径，或点击「此电脑上的文件夹..」选择文件夹。")
        Add("Для удаления файла папка не нужна.",
            "Deleting a file needs no folder.", "Для видалення файлу папка не потрібна.", "Zum Löschen einer Datei wird kein Ordner benötigt.", "Per eliminare un file non serve una cartella.",
            "Para eliminar un archivo no se necesita una carpeta.", "La suppression d'un fichier ne nécessite aucun dossier.", "Excluir um arquivo não precisa de pasta.", "حذف الملف لا يحتاج إلى مجلد.",
            "फ़ाइल हटाने के लिए किसी फ़ोल्डर की आवश्यकता नहीं है।", "ফাইল মুছে ফেলার জন্য কোনো ফোল্ডারের প্রয়োজন নেই।", "فائل حذف کرنے کے لیے کسی فولڈر کی ضرورت نہیں ہے۔", "删除文件不需要文件夹。")
        Add("Ресурсов нет: добавьте их на странице «Ресурсы».",
            "No resources: add them on the «Resources» page.", "Ресурсів немає: додайте їх на сторінці «Ресурси».", "Keine Ressourcen: Fügen Sie sie auf der Seite «Ressourcen» hinzu.", "Nessuna risorsa: aggiungile nella pagina «Risorse».",
            "No hay recursos: agréguelos en la página «Recursos».", "Aucune ressource : ajoutez-en sur la page «Ressources».", "Nenhum recurso: adicione-os na página «Recursos».", "لا توجد موارد: أضفها في صفحة «الموارد».",
            "कोई संसाधन नहीं है: उन्हें «संसाधन» पृष्ठ पर जोड़ें।", "কোনো রিসোর্স নেই: «রিসোর্স» পাতায় সেগুলো যোগ করুন।", "کوئی وسائل نہیں ہیں: انہیں «وسائل» صفحے پر شامل کریں۔", "没有资源：请在「资源」页面添加。")
        Add("Показывать поверх изображения",
            "Show over the image", "Показувати поверх зображення", "Über dem Bild anzeigen", "Mostra sopra l'immagine",
            "Mostrar sobre la imagen", "Afficher au-dessus de l'image", "Mostrar sobre a imagem", "إظهار فوق الصورة",
            "छवि के ऊपर दिखाएँ", "ছবির উপরে দেখান", "تصویر کے اوپر دکھائیں", "在图像上方显示")
        Add("Сначала включите показ таблицы поверх изображения.",
            "First turn on the table over the image.", "Спочатку увімкніть показ таблиці поверх зображення.", "Schalten Sie zuerst die Tabelle über dem Bild ein.", "Attiva prima la tabella sopra l'immagine.",
            "Active primero la tabla sobre la imagen.", "Activez d'abord le tableau au-dessus de l'image.", "Ative primeiro a tabela sobre a imagem.", "فعّل عرض الجدول فوق الصورة أولاً.",
            "पहले छवि के ऊपर तालिका दिखाना चालू करें।", "আগে ছবির উপরে তালিকা দেখানো চালু করুন।", "پہلے تصویر کے اوپر جدول دکھانا آن کریں۔", "请先开启在图像上方显示表格。")
        Add("Непрозрачность фона таблицы в процентах: чем меньше, тем прозрачнее.",
            "Background opacity of the table in percent: the lower, the more transparent.", "Непрозорість фону таблиці у відсотках: що менше, то прозоріше.", "Deckkraft des Tabellenhintergrunds in Prozent: je kleiner, desto transparenter.", "Opacità dello sfondo della tabella in percentuale: più è bassa, più è trasparente.",
            "Opacidad del fondo de la tabla en porcentaje: cuanto menor, más transparente.", "Opacité de l'arrière-plan du tableau en pourcentage : plus elle est faible, plus c'est transparent.", "Opacidade do fundo da tabela em porcentagem: quanto menor, mais transparente.", "عتامة خلفية الجدول بالنسبة المئوية: كلما قلّت زادت الشفافية.",
            "तालिका की पृष्ठभूमि की अपारदर्शिता प्रतिशत में: जितनी कम, उतनी अधिक पारदर्शी।", "তালিকার পটভূমির অস্বচ্ছতা শতাংশে: যত কম, তত বেশি স্বচ্ছ।", "جدول کے پس منظر کی غیر شفافیت فیصد میں: جتنی کم، اتنی زیادہ شفاف۔", "表格背景不透明度（百分比）：数值越小越透明。")

        ' --- video_frames_folder description (FMSWIN-0476) ---------------------------------------------------------
        Add("Папка, куда сохраняются кадры из видео. Кнопка «Папка по умолчанию» возвращает стандартный путь.",
            "Folder where saved video frames go. «Default folder» restores the standard location.",
            "Папка, куди зберігаються кадри з відео. Кнопка «Типова папка» повертає стандартний шлях.",
            "Ordner für gespeicherte Videobilder. «Standardordner» stellt den vorgegebenen Pfad wieder her.",
            "Cartella in cui vengono salvati i fotogrammi video. «Cartella predefinita» ripristina il percorso predefinito.",
            "Carpeta donde se guardan los fotogramas de vídeo. «Carpeta predeterminada» restaura la ubicación estándar.",
            "Dossier où sont enregistrées les images de vidéo. «Dossier par défaut» rétablit l'emplacement standard.",
            "Pasta onde os quadros de vídeo são salvos. «Pasta padrão» restaura o local padrão.",
            "المجلد الذي تُحفظ فيه إطارات الفيديو. يعيد زر «المجلد الافتراضي» المسار القياسي.",
            "वह फ़ोल्डर जहाँ वीडियो से सहेजे गए फ़्रेम जाते हैं। «डिफ़ॉल्ट फ़ोल्डर» मानक पथ वापस लाता है।",
            "ভিডিও থেকে সংরক্ষিত ফ্রেম যে ফোল্ডারে যায়। «ডিফল্ট ফোল্ডার» সাধারণ পথ ফিরিয়ে আনে।",
            "وہ فولڈر جہاں ویڈیو کے محفوظ فریم جاتے ہیں۔ «ڈیفالٹ فولڈر» معیاری راستہ بحال کرتا ہے۔",
            "保存视频帧的文件夹。「默认文件夹」可恢复标准路径。")

        ' --- N51-N63: page `devices` (FMSWIN-0479, 20-E1) ----------------------------------------------------------
        Add("Учётные записи сервера обмена на этом компьютере и папки ваших устройств, которые можно подключить как ресурсы.",
            "Exchange server accounts on this computer and the folders of your devices that can be attached as resources.",
            "Облікові записи сервера обміну на цьому комп'ютері та папки ваших пристроїв, які можна підключити як ресурси.",
            "Exchange-Server-Konten auf diesem Computer und die Ordner Ihrer Geräte, die sich als Ressourcen einbinden lassen.",
            "Account del server di scambio su questo computer e cartelle dei tuoi dispositivi che possono essere collegate come risorse.",
            "Cuentas del servidor de intercambio en este equipo y carpetas de sus dispositivos que pueden conectarse como recursos.",
            "Comptes du serveur d'échange sur cet ordinateur et dossiers de vos appareils pouvant être attachés comme ressources.",
            "Contas do servidor de troca neste computador e as pastas dos seus dispositivos que podem ser conectadas como recursos.",
            "حسابات خادم التبادل على هذا الكمبيوتر ومجلدات أجهزتك التي يمكن ربطها كموارد.",
            "इस कंप्यूटर पर एक्सचेंज सर्वर खाते और आपके डिवाइसों के फ़ोल्डर जिन्हें संसाधन के रूप में जोड़ा जा सकता है।",
            "এই কম্পিউটারে এক্সচেঞ্জ সার্ভার অ্যাকাউন্ট এবং আপনার ডিভাইসের ফোল্ডারগুলো যা রিসোর্স হিসেবে যুক্ত করা যায়।",
            "اس کمپیوٹر پر ایکسچینج سرور اکاؤنٹس اور آپ کے آلات کے فولڈر جنہیں وسائل کے طور پر منسلک کیا جا سکتا ہے۔",
            "此计算机上的交换服务器账户以及可作为资源挂载的设备文件夹。")
        Add("Подключена",
            "Attached", "Підключена", "Verbunden", "Collegata",
            "Conectada", "Attaché", "Conectada", "مرتبط",
            "जुड़ा हुआ", "সংযুক্ত", "منسلک", "已挂载")
        Add("Устройство",
            "Device", "Пристрій", "Gerät", "Dispositivo",
            "Dispositivo", "Appareil", "Dispositivo", "الجهاز",
            "डिवाइस", "ডিভাইস", "آلہ", "设备")
        Add("Выберите учётную запись в списке",
            "Select an account in the list", "Виберіть обліковий запис у списку",
            "Wählen Sie ein Konto in der Liste aus", "Seleziona un account nell'elenco",
            "Seleccione una cuenta en la lista", "Sélectionnez un compte dans la liste", "Selecione uma conta na lista",
            "اختر حساباً من القائمة",
            "सूची में कोई खाता चुनें", "তালিকা থেকে একটি অ্যাকাউন্ট নির্বাচন করুন", "فہرست سے ایک اکاؤنٹ منتخب کریں",
            "请在列表中选择一个账户")
        Add("Логин",
            "Login", "Логін", "Login", "Login",
            "Usuario", "Identifiant", "Usuário", "اسم الدخول",
            "लॉगिन", "লগইন", "لاگ ان", "登录名")
        Add("Связь",
            "Connection", "Зв'язок", "Verbindung", "Connessione",
            "Conexión", "Connexion", "Conexão", "الاتصال",
            "कनेक्शन", "সংযোগ", "کنکشن", "连接")
        Add("включено",
            "on", "увімкнено", "ein", "attivo",
            "activado", "activé", "ativado", "مفعّل",
            "चालू", "চালু", "چالو", "已开启")
        Add("выключено",
            "off", "вимкнено", "aus", "disattivo",
            "desactivado", "désactivé", "desativado", "متوقف",
            "बंद", "বন্ধ", "بند", "已关闭")
        Add("Включить",
            "Turn on", "Увімкнути", "Einschalten", "Attiva",
            "Activar", "Activer", "Ativar", "تشغيل",
            "चालू करें", "চালু করুন", "آن کریں", "开启")
        Add("Выключить",
            "Turn off", "Вимкнути", "Ausschalten", "Disattiva",
            "Desactivar", "Désactiver", "Desativar", "إيقاف",
            "बंद करें", "বন্ধ করুন", "آف کریں", "关闭")
        Add("Сервер обмена ещё не добавлен.",
            "No exchange server has been added.", "Сервер обміну ще не додано.",
            "Es wurde noch kein Exchange-Server hinzugefügt.", "Non è stato ancora aggiunto alcun server di scambio.",
            "Aún no se ha añadido ningún servidor de intercambio.", "Aucun serveur d'échange n'a encore été ajouté.", "Nenhum servidor de troca foi adicionado ainda.",
            "لم يُضَف أي خادم تبادل بعد.",
            "अभी तक कोई एक्सचेंज सर्वर नहीं जोड़ा गया है।", "এখনও কোনো এক্সচেঞ্জ সার্ভার যোগ করা হয়নি।", "ابھی تک کوئی ایکسچینج سرور شامل نہیں کیا گیا۔",
            "尚未添加交换服务器。")
        Add("Укажите адрес, логин и пароль - и здесь появятся все папки вашей учётной записи.",
            "Enter the address, login and password, and all folders of your account appear here.", "Укажіть адресу, логін і пароль - і тут з'являться всі папки вашого облікового запису.",
            "Geben Sie Adresse, Login und Kennwort an - dann erscheinen hier alle Ordner Ihres Kontos.", "Inserisci indirizzo, login e password e qui appariranno tutte le cartelle del tuo account.",
            "Indique la dirección, el usuario y la contraseña, y aquí aparecerán todas las carpetas de su cuenta.", "Indiquez l'adresse, l'identifiant et le mot de passe, et tous les dossiers de votre compte apparaîtront ici.", "Informe o endereço, usuário e senha e todas as pastas da sua conta aparecerão aqui.",
            "أدخل العنوان واسم الدخول وكلمة المرور لتظهر هنا جميع مجلدات حسابك.",
            "पता, लॉगिन और पासवर्ड दर्ज करें और आपके खाते के सभी फ़ोल्डर यहाँ दिखाई देंगे।", "ঠিকানা, লগইন ও পাসওয়ার্ড লিখুন, তাহলে আপনার অ্যাকাউন্টের সব ফোল্ডার এখানে দেখা যাবে।", "پتہ، لاگ ان اور پاس ورڈ درج کریں، اور آپ کے اکاؤنٹ کے تمام فولڈر یہاں ظاہر ہو جائیں گے۔",
            "输入地址、登录名和密码后，您账户中的所有文件夹都会显示在这里。")

        ' --- N64-N74: page `external-control` (FMSWIN-0479, 20-E2) -------------------------------------------------
        Add("Ваши другие устройства присылают этой программе команды; выполняется только то, что вы разрешили.",
            "Your other devices send commands to this program; only what you have allowed is carried out.",
            "Ваші інші пристрої надсилають цій програмі команди; виконується лише те, що ви дозволили.",
            "Ihre anderen Geräte senden Befehle an dieses Programm; ausgeführt wird nur, was Sie erlaubt haben.",
            "I tuoi altri dispositivi inviano comandi a questo programma; viene eseguito solo ciò che hai consentito.",
            "Sus otros dispositivos envían órdenes a este programa; solo se ejecuta lo que usted haya permitido.",
            "Vos autres appareils envoient des commandes à ce programme ; seul ce que vous avez autorisé est exécuté.",
            "Seus outros dispositivos enviam comandos para este programa; somente o que você permitiu é executado.",
            "ترسل أجهزتك الأخرى أوامر إلى هذا البرنامج؛ ولا يُنفّذ إلا ما سمحت به.",
            "आपके अन्य डिवाइस इस प्रोग्राम को आदेश भेजते हैं; केवल वही किया जाता है जिसकी आपने अनुमति दी है।",
            "আপনার অন্য ডিভাইসগুলো এই প্রোগ্রামে কমান্ড পাঠায়; শুধু আপনি যা অনুমতি দিয়েছেন তা-ই চলে।",
            "آپ کے دوسرے آلات اس پروگرام کو احکام بھیجتے ہیں؛ صرف وہی عمل میں آتا ہے جس کی آپ نے اجازت دی ہے۔",
            "您的其他设备可向此程序发送命令；仅执行您允许的操作。")
        Add("Устройства",
            "Devices", "Пристрої", "Geräte", "Dispositivi",
            "Dispositivos", "Appareils", "Dispositivos", "الأجهزة",
            "डिवाइस", "ডিভাইস", "آلات", "设备")
        Add("Разрешено устройств: {0}",
            "Devices allowed: {0}", "Дозволено пристроїв: {0}", "Erlaubte Geräte: {0}", "Dispositivi consentiti: {0}",
            "Dispositivos permitidos: {0}", "Appareils autorisés : {0}", "Dispositivos permitidos: {0}", "الأجهزة المسموح بها: {0}",
            "अनुमत डिवाइस: {0}", "অনুমোদিত ডিভাইস: {0}", "اجازت یافتہ آلات: {0}", "允许的设备：{0}")
        Add("Ни одно устройство не разрешено.",
            "No device is allowed.", "Жодному пристрою не дозволено.",
            "Kein Gerät ist erlaubt.", "Nessun dispositivo è consentito.",
            "Ningún dispositivo está permitido.", "Aucun appareil n'est autorisé.", "Nenhum dispositivo está permitido.",
            "لا يوجد أي جهاز مسموح به.",
            "किसी भी डिवाइस को अनुमति नहीं है।", "কোনো ডিভাইসের অনুমতি নেই।", "کسی بھی آلے کو اجازت نہیں ہے۔",
            "尚未允许任何设备。")
        Add("Отметьте устройства своей учётной записи, которым можно присылать команды, и выберите, что именно им можно.",
            "Tick the devices of your account that may send commands, and choose what exactly they may do.",
            "Позначте пристрої свого облікового запису, яким можна надсилати команди, і виберіть, що саме їм дозволено.",
            "Markieren Sie die Geräte Ihres Kontos, die Befehle senden dürfen, und wählen Sie, was sie genau dürfen.",
            "Seleziona i dispositivi del tuo account che possono inviare comandi e scegli che cosa possono fare.",
            "Marque los dispositivos de su cuenta que pueden enviar órdenes y elija qué pueden hacer exactamente.",
            "Cochez les appareils de votre compte autorisés à envoyer des commandes et choisissez ce qu'ils peuvent faire.",
            "Marque os dispositivos da sua conta que podem enviar comandos e escolha exatamente o que podem fazer.",
            "حدّد أجهزة حسابك المسموح لها بإرسال الأوامر واختر ما يُسمح لها بفعله تحديداً.",
            "अपने खाते के उन डिवाइसों को चुनें जो आदेश भेज सकते हैं, और तय करें कि वे क्या कर सकते हैं।",
            "আপনার অ্যাকাউন্টের যে ডিভাইসগুলো কমান্ড পাঠাতে পারবে সেগুলো চিহ্নিত করুন এবং তাদের কী অনুমতি থাকবে তা বেছে নিন।",
            "اپنے اکاؤنٹ کے ان آلات کو نشان زد کریں جو احکام بھیج سکتے ہیں، اور طے کریں کہ انہیں کس چیز کی اجازت ہے۔",
            "勾选您账户中允许发送命令的设备，并选择它们具体可以执行的操作。")
        ' FMSWIN-0625 P6 (WINDOW.md C2/C3): the sentences of the dual-role page's controller half and of the full-log dialog it
        ' opens - the same authored cells the Share Manager's table holds (Localization.KitAccount.vb there; this table is the
        ' viewer's own, so the key is registered once per program).
        Add("Что просили другие устройства и что программа ответила. Здесь последние записи; журнал целиком открывается кнопкой ниже.",
            "What other devices asked for and what the program answered. Recent entries are shown here; open the full log with the button below.",
            "Що просили інші пристрої й що програма відповіла. Тут останні записи; повний журнал відкривається кнопкою нижче.",
            "Was andere Geräte angefordert haben und wie das Programm geantwortet hat. Hier stehen die letzten Einträge; das vollständige Protokoll öffnet die Schaltfläche unten.",
            "Che cosa hanno chiesto gli altri dispositivi e che cosa ha risposto il programma. Qui ci sono le voci recenti; il registro completo si apre con il pulsante sotto.",
            "Qué pidieron otros dispositivos y qué respondió el programa. Aquí aparecen las últimas entradas; el registro completo se abre con el botón de abajo.",
            "Ce que les autres appareils ont demandé et ce que le programme a répondu. Voici les dernières entrées ; le journal complet s'ouvre avec le bouton ci-dessous.",
            "O que outros dispositivos pediram e o que o programa respondeu. Aqui aparecem os registros recentes; o histórico completo abre no botão abaixo.",
            "ما طلبته الأجهزة الأخرى وما أجاب به البرنامج. تظهر هنا أحدث السجلات؛ ويُفتح السجل الكامل بالزر أدناه.",
            "दूसरे डिवाइसों ने क्या माँगा और प्रोग्राम ने क्या जवाब दिया। यहाँ हाल की प्रविष्टियाँ हैं; पूरा लॉग नीचे के बटन से खुलता है।",
            "অন্য ডিভাইস কী অনুরোধ করেছে এবং প্রোগ্রাম কী উত্তর দিয়েছে। এখানে সাম্প্রতিক এন্ট্রি রয়েছে; সম্পূর্ণ লগ নিচের বোতামে খুলবে।",
            "دوسرے آلات نے کیا مانگا اور پروگرام نے کیا جواب دیا۔ یہاں حالیہ اندراجات ہیں؛ پورا لاگ نیچے کے بٹن سے کھلتا ہے۔",
            "其他设备发出的请求及本程序的回复。此处显示最近记录；完整日志可通过下方按钮打开。")
        Add("Каждый запрос от другого устройства и то, чем он закончился. Новые сверху.",
            "Every request from another device and how it ended. Newest first.",
            "Кожен запит від іншого пристрою й те, чим він закінчився. Нові зверху.",
            "Jede Anfrage eines anderen Geräts und ihr Ergebnis. Neueste zuerst.",
            "Ogni richiesta di un altro dispositivo e come si è conclusa. Le più recenti in alto.",
            "Cada solicitud de otro dispositivo y cómo terminó. Las más recientes arriba.",
            "Chaque demande d'un autre appareil et son issue. Les plus récentes en haut.",
            "Cada solicitação de outro dispositivo e como terminou. Mais recentes primeiro.",
            "كل طلب من جهاز آخر ونتيجته. الأحدث أولاً.",
            "दूसरे डिवाइस का हर अनुरोध और उसका परिणाम। सबसे नए ऊपर।",
            "অন্য ডিভাইসের প্রতিটি অনুরোধ এবং তার ফলাফল। নতুনগুলো উপরে।",
            "دوسرے آلے کی ہر درخواست اور اس کا نتیجہ۔ نئے اوپر۔",
            "来自其他设备的每条请求及其结果。最新在前。")
        Add("Запрос",
            "Request", "Запит", "Anfrage", "Richiesta",
            "Solicitud", "Demande", "Solicitação", "طلب",
            "अनुरोध", "অনুরোধ", "درخواست", "请求")
        Add("Результат",
            "Result", "Результат", "Ergebnis", "Risultato",
            "Resultado", "Résultat", "Resultado", "النتيجة",
            "परिणाम", "ফলাফল", "نتیجہ", "结果")
        Add("Не удалось прочитать журнал.",
            "The log could not be read.", "Не вдалося прочитати журнал.",
            "Das Protokoll konnte nicht gelesen werden.", "Impossibile leggere il registro.",
            "No se pudo leer el registro.", "Impossible de lire le journal.", "Não foi possível ler o histórico.",
            "تعذّرت قراءة السجل.",
            "लॉग पढ़ा नहीं जा सका।", "লগ পড়া যায়নি।", "لاگ پڑھا نہیں جا سکا۔",
            "无法读取日志。")
        Add("Ответить",
            "Answer", "Відповісти", "Antworten", "Rispondi",
            "Responder", "Répondre", "Responder", "الرد",
            "उत्तर दें", "উত্তর দিন", "جواب دیں", "回复")

        ' --- storage: thumb_cache_limit distinct description (M11) ---
        Add("Ускоряет повторное открытие панели F3; значение 0 отключает кэш миниатюр.",
            "Speeds up reopening the F3 panel; 0 turns the thumbnail cache off.",
            "Прискорює повторне відкриття панелі F3; значення 0 вимикає кеш мініатюр.",
            "Beschleunigt das erneute Öffnen der F3-Leiste; 0 schaltet den Miniaturen-Cache aus.",
            "Velocizza la riapertura del pannello F3; 0 disattiva la cache delle miniature.",
            "Acelera la reapertura del panel F3; 0 desactiva la caché de miniaturas.",
            "Accélère la réouverture du panneau F3 ; 0 désactive le cache des miniatures.",
            "Acelera a reabertura do painel F3; 0 desativa o cache de miniaturas.",
            "يسرّع إعادة فتح لوحة F3؛ القيمة 0 تعطّل ذاكرة التخزين المؤقت للصور المصغرة.",
            "F3 पैनल को दोबारा खोलना तेज़ करता है; 0 थंबनेल कैश बंद कर देता है।",
            "F3 প্যানেল আবার খোলা দ্রুত করে; 0 দিলে থাম্বনেইল ক্যাশ বন্ধ হয়।",
            "F3 پینل کو دوبارہ کھولنا تیز کرتا ہے؛ 0 تھمب نیل کیش بند کر دیتا ہے۔",
            "加快重新打开 F3 面板的速度；设为 0 将关闭缩略图缓存。")

        ' --- companion-programs page and Media Exchange Server wake launcher (FMSWIN-0521) ---
        Add("Сопутствующие программы",
            "Companion programs", "Супутні програми",
            "Begleitprogramme", "Programmi correlati", "Programas complementarios", "Programmes associés",
            "Programas complementares", "البرامج المرافقة", "सहायक प्रोग्राम", "সহযোগী প্রোগ্রাম", "معاون پروگرام", "配套程序")
        Add("Дополнительные компоненты для этого компьютера и другие программы семейства SZA.",
            "Optional components for this PC and other programs of the SZA family.",
            "Додаткові компоненти для цього комп'ютера та інші програми родини SZA.",
            "Optionale Komponenten für diesen PC und weitere Programme der SZA-Familie.",
            "Componenti facoltativi per questo PC e altri programmi della famiglia SZA.",
            "Componentes opcionales para este PC y otros programas de la familia SZA.",
            "Composants optionnels pour ce PC et autres programmes de la famille SZA.",
            "Componentes opcionais para este PC e outros programas da família SZA.",
            "مكوّنات إضافية لهذا الكمبيوتر وبرامج أخرى من عائلة SZA.",
            "इस पीसी के लिए वैकल्पिक घटक और SZA परिवार के अन्य प्रोग्राम।",
            "এই পিসির জন্য ঐচ্ছিক উপাদান এবং SZA পরিবারের অন্যান্য প্রোগ্রাম।",
            "اس پی سی کے لیے اختیاری اجزاء اور SZA خاندان کے دیگر پروگرام۔",
            "此电脑的可选组件以及 SZA 系列的其他程序。")
        Add("Компоненты на этом компьютере",
            "Components on this PC", "Компоненти на цьому комп'ютері",
            "Komponenten auf diesem PC", "Componenti su questo PC", "Componentes en este PC", "Composants sur ce PC",
            "Componentes neste PC", "المكوّنات على هذا الكمبيوتر", "इस पीसी पर घटक", "এই পিসির উপাদান", "اس پی سی پر اجزاء", "此电脑上的组件")
        Add("Открывает папки этого компьютера для телефона по QR-коду, подключает ПК к учётной записи обмена и ведёт живые трансляции.",
            "Opens folders on this PC for your phone with QR pairing, connects this PC to an exchange account and runs live broadcasts.",
            "Відкриває папки цього комп'ютера для телефону за QR-кодом, підключає ПК до облікового запису обміну та веде живі трансляції.",
            "Gibt Ordner dieses PCs mit QR-Kopplung für Ihr Telefon frei, verbindet diesen PC mit einem Austauschkonto und startet Live-Übertragungen.",
            "Apre le cartelle di questo PC al telefono con abbinamento QR, collega il PC a un account di scambio e trasmette in diretta.",
            "Abre carpetas de este PC para el teléfono con emparejamiento QR, conecta este PC a una cuenta de intercambio y emite en directo.",
            "Ouvre les dossiers de ce PC pour votre téléphone avec appairage QR, connecte ce PC à un compte d'échange et diffuse en direct.",
            "Abre pastas deste PC para o celular com pareamento QR, conecta este PC a uma conta de troca e faz transmissões ao vivo.",
            "يفتح مجلدات هذا الكمبيوتر للهاتف مع الاقتران برمز QR، ويربط هذا الكمبيوتر بحساب التبادل ويشغّل البث المباشر.",
            "QR पेयरिंग के साथ फ़ोन के लिए इस पीसी के फ़ोल्डर खोलता है, इस पीसी को एक्सचेंज खाते से जोड़ता है और लाइव प्रसारण चलाता है।",
            "QR পেয়ারিংসহ ফোনের জন্য এই পিসির ফোল্ডার খোলে, এই পিসিকে এক্সচেঞ্জ অ্যাকাউন্টে যুক্ত করে এবং লাইভ সম্প্রচার চালায়।",
            "QR جوڑے کے ساتھ فون کے لیے اس پی سی کے فولڈر کھولتا ہے، اس پی سی کو ایکسچینج اکاؤنٹ سے جوڑتا ہے اور لائیو نشریات چلاتا ہے۔",
            "通过二维码配对向手机开放此电脑文件夹，将此电脑连接到交换账户并运行实时广播。")
        Add("Копирование, перемещение, удаление, архивирование и резервное копирование по расписанию с предпросмотром и журналом; работает в текущей сессии Windows вместе с Share Manager.",
            "Copy, move, delete, archive and back up files on a timetable with preview and journal; runs in your signed-in Windows session alongside Share Manager.",
            "Копіювання, переміщення, видалення, архівування та резервне копіювання за розкладом з попереднім переглядом і журналом; працює в поточній сесії Windows разом із Share Manager.",
            "Kopieren, Verschieben, Löschen, Archivieren und Sichern nach Zeitplan mit Vorschau und Protokoll; läuft in Ihrer angemeldeten Windows-Sitzung mit dem Share Manager.",
            "Copia, spostamento, eliminazione, archiviazione e backup pianificati con anteprima e registro; funziona nella sessione Windows attiva insieme a Share Manager.",
            "Copia, movimiento, eliminación, archivado y copia de seguridad programados con vista previa y registro; funciona en la sesión de Windows iniciada junto con Share Manager.",
            "Copie, déplacement, suppression, archivage et sauvegarde planifiés avec aperçu et journal ; fonctionne dans votre session Windows ouverte avec Share Manager.",
            "Cópia, movimentação, exclusão, arquivamento e backup agendados com visualização prévia e histórico; funciona na sessão ativa do Windows com o Share Manager.",
            "نسخ الملفات ونقلها وحذفها وأرشفتها ونسخها احتياطياً وفق جدول زمني مع معاينة وسجل؛ يعمل في جلسة Windows المسجّلة مع Share Manager.",
            "पूर्वावलोकन और जर्नल के साथ समय-सारणी पर कॉपी, मूव, डिलीट, संग्रह और बैकअप चलाता है; Share Manager के साथ आपके साइन-इन Windows सत्र में चलता है।",
            "প্রাকদর্শন ও জার্নালসহ সময়সূচি অনুযায়ী কপি, সরানো, মুছে ফেলা, আর্কাইভ ও ব্যাকআপ চালায়; Share Manager-এর সাথে আপনার সাইন-ইন করা Windows সেশনে চলে।",
            "پیش نظارہ اور جرنل کے ساتھ شیڈول پر کاپی، منتقلی، حذف، آرکائیو اور بیک اپ چلاتا ہے؛ Share Manager کے ساتھ آپ کے سائن ان Windows سیشن میں چلتا ہے۔",
            "按时间表复制、移动、删除、归档和备份文件，附带预览和日志；与 Share Manager 一起在当前登录的 Windows 会话中运行。")
        Add("Открыть расписание",
            "Open schedule", "Відкрити розклад",
            "Zeitplan öffnen", "Apri pianificazione", "Abrir programación", "Ouvrir le planificateur",
            "Abrir agendamento", "فتح الجدولة", "शेड्यूल खोलें", "সময়সূচি খুলুন", "شیڈول کھولیں", "打开计划")
        Add("Отдельный сервер, который вы запускаете сами: устройства вашей учётной записи находят друг друга через него, когда прямое подключение недоступно.",
            "A standalone server you run yourself: your account's devices reach each other through it when direct connection is unavailable.",
            "Окремий сервер, який ви запускаєте самі: пристрої вашого облікового запису знаходять одне одного через нього, коли пряме з'єднання недоступне.",
            "Ein eigenständiger Server, den Sie selbst betreiben: die Geräte Ihres Kontos erreichen einander darüber, wenn keine direkte Verbindung möglich ist.",
            "Un server autonomo avviato da te: i dispositivi del tuo account si raggiungono attraverso di esso quando la connessione diretta non è disponibile.",
            "Un servidor independiente que ejecuta usted mismo: los dispositivos de su cuenta se comunican a través de él cuando no hay conexión directa.",
            "Un serveur autonome que vous exécutez vous-même : les appareils de votre compte se joignent via lui lorsqu'une connexion directe est impossible.",
            "Um servidor independente que você mesmo executa: os dispositivos da sua conta se conectam por ele quando a conexão direta não está disponível.",
            "خادم مستقل تشغّله بنفسك: تتواصل أجهزة حسابك عبره عندما لا يتوفر اتصال مباشر.",
            "एक अलग सर्वर जिसे आप स्वयं चलाते हैं: सीधा कनेक्शन उपलब्ध न होने पर आपके खाते के डिवाइस इसके माध्यम से एक-दूसरे तक पहुँचते हैं।",
            "একটি আলাদা সার্ভার যা আপনি নিজে চালান: সরাসরি সংযোগ না থাকলে আপনার অ্যাকাউন্টের ডিভাইসগুলো এর মাধ্যমে একে অপরের সাথে যুক্ত হয়।",
            "ایک علیحدہ سرور جو آپ خود چلاتے ہیں: براہ راست کنکشن دستیاب نہ ہونے پر آپ کے اکاؤنٹ کے آلات اس کے ذریعے ایک دوسرے تک پہنچتے ہیں۔",
            "您自行运行的独立服务器：当无法直连时，您账户下的设备通过它彼此通信。")
        Add("Открыть сервер обмена",
            "Open exchange server", "Відкрити сервер обміну",
            "Austauschserver öffnen", "Apri server di scambio", "Abrir servidor de intercambio", "Ouvrir le serveur d'échange",
            "Abrir servidor de troca", "فتح خادم التبادل", "एक्सचेंज सर्वर खोलें", "এক্সচেঞ্জ সার্ভার খুলুন", "ایکسچینج سرور کھولیں", "打开交换服务器")
        Add("Другие программы семейства SZA",
            "Other SZA family programs", "Інші програми родини SZA",
            "Weitere Programme der SZA-Familie", "Altri programmi della famiglia SZA", "Otros programas de la familia SZA", "Autres programmes de la famille SZA",
            "Outros programas da família SZA", "برامج أخرى من عائلة SZA", "SZA परिवार के अन्य प्रोग्राम", "SZA পরিবারের অন্যান্য প্রোগ্রাম", "SZA خاندان کے دیگر پروگرام", "SZA 系列的其他程序")
        Add("Программы для других платформ и дополнительные утилиты для Windows. Ссылки открываются в браузере только по щелчку.",
            "Programs for other platforms and additional Windows utilities. Links open in your browser only when clicked.",
            "Програми для інших платформ і додаткові утиліти для Windows. Посилання відкриваються в браузері лише після натискання.",
            "Programme für andere Plattformen und zusätzliche Windows-Werkzeuge. Links werden nur beim Klicken im Browser geöffnet.",
            "Programmi per altre piattaforme e utilità aggiuntive per Windows. I collegamenti si aprono nel browser solo al clic.",
            "Programas para otras plataformas y utilidades adicionales para Windows. Los enlaces se abren en el navegador solo al hacer clic.",
            "Programmes pour d'autres plateformes et utilitaires supplémentaires pour Windows. Les liens s'ouvrent dans le navigateur uniquement au clic.",
            "Programas para outras plataformas e utilitários adicionais para Windows. Os links abrem no navegador apenas ao clicar.",
            "برامج لمنصات أخرى وأدوات مساعدة إضافية لنظام Windows. تُفتح الروابط في المتصفح عند النقر فقط.",
            "अन्य प्लेटफ़ॉर्म के लिए प्रोग्राम और Windows के अतिरिक्त टूल। लिंक केवल क्लिक करने पर ही ब्राउज़र में खुलते हैं।",
            "অন্যান্য প্ল্যাটফর্মের প্রোগ্রাম এবং Windows-এর অতিরিক্ত ইউটিলিটি। লিংক কেবল ক্লিক করলেই ব্রাউজারে খোলে।",
            "دیگر پلیٹ فارمز کے لیے پروگرام اور Windows کے اضافی ٹولز۔ لنکس صرف کلک کرنے پر ہی براؤزر میں کھلتے ہیں۔",
            "适用于其他平台的程序和附加 Windows 工具。仅在点击时才在浏览器中打开链接。")
        Add("Мобильный медиа- и файловый менеджер фото, видео и документов для Android и Wear OS с поддержкой сетевых папок и обмена между устройствами.",
            "Mobile media and file manager for photos, videos and documents for Android and Wear OS with network folders and device exchange.",
            "Мобільний медіа- та файловий менеджер фото, відео та документів для Android і Wear OS із підтримкою мережевих папок та обміну між пристроями.",
            "Mobiler Betrachter und Sortierer für Fotos, Videos und Dokumente unter Android und Wear OS mit Netzwerkordnern und Geräteaustausch.",
            "Visualizzatore e ordinatore mobile di foto, video e documenti per Android e Wear OS con cartelle di rete e scambio tra dispositivi.",
            "Visor y organizador móvil de fotos, vídeos y documentos para Android y Wear OS con carpetas de red e intercambio entre dispositivos.",
            "Visionneuse et trieuse mobile de photos, vidéos et documents pour Android et Wear OS avec dossiers réseau et échange entre appareils.",
            "Visualizador e organizador móvel de fotos, vídeos e documentos para Android e Wear OS com pastas de rede e troca entre dispositivos.",
            "عارض ومرتّب محمول للصور ومقاطع الفيديو والمستندات لنظامي Android وWear OS مع دعم مجلدات الشبكة وتبادل الأجهزة.",
            "नेटवर्क फ़ोल्डर और डिवाइस एक्सचेंज के साथ Android और Wear OS के लिए फ़ोटो, वीडियो और दस्तावेज़ों का मोबाइल व्यूअर और सॉर्टर।",
            "নেটওয়ার্ক ফোল্ডার ও ডিভাইস এক্সচেঞ্জসহ Android এবং Wear OS-এর জন্য ছবি, ভিডিও ও নথির মোবাইল ভিউয়ার ও সর্টার।",
            "نیٹ ورک فولڈرز اور ڈیوائس ایکسچینج کے ساتھ Android اور Wear OS کے لیے تصاویر، ویڈیوز اور دستاویزات کا موبائل ویوئر اور سورٹر۔",
            "适用于 Android 和 Wear OS 的移动照片、视频和文档查看与整理器，支持网络文件夹和设备交换。")
        Add("Браузерная версия для просмотра и сортировки медиафайлов на системах, где нет нативного приложения.",
            "Browser version for viewing and sorting media files on systems where no native app is available.",
            "Браузерна версія для перегляду й сортування медіафайлів на системах, де немає нативного застосунку.",
            "Browserversion zum Ansehen und Sortieren von Mediendateien auf Systemen ohne native Anwendung.",
            "Versione per browser per visualizzare e ordinare file multimediali su sistemi senza applicazione nativa.",
            "Versión para navegador para ver y ordenar archivos multimedia en sistemas sin aplicación nativa.",
            "Version navigateur pour afficher et trier des fichiers multimédias sur les systèmes sans application native.",
            "Versão para navegador para visualizar e organizar arquivos de mídia em sistemas sem aplicativo nativo.",
            "إصدار للمتصفح لعرض ملفات الوسائط وفرزها على الأنظمة التي لا يتوفر لها تطبيق أصلي.",
            "उन सिस्टम पर मीडिया फ़ाइलें देखने और क्रमबद्ध करने के लिए ब्राउज़र संस्करण जहाँ नेटिव ऐप उपलब्ध नहीं है।",
            "যেসব সিস্টেমে নেটিভ অ্যাপ নেই, সেখানে মিডিয়া ফাইল দেখা ও সাজানোর জন্য ব্রাউজার সংস্করণ।",
            "ان سسٹمز پر میڈیا فائلیں دیکھنے اور ترتیب دینے کے لیے براؤزر ورژن جہاں مقامی ایپ دستیاب نہیں ہے۔",
            "浏览器版本，用于在没有原生应用的系统上查看和整理媒体文件。")
        Add("Автоматическое исправление раскладки клавиатуры и быстрая перекодировка набранного текста на Windows.",
            "Automatic keyboard layout correction and quick text conversion on Windows.",
            "Автоматичне виправлення розкладки клавіатури та швидке перекодування набраного тексту на Windows.",
            "Automatische Korrektur des Tastaturlayouts und schnelle Textumwandlung unter Windows.",
            "Correzione automatica del layout di tastiera e conversione rapida del testo su Windows.",
            "Corrección automática de la distribución del teclado y conversión rápida de texto en Windows.",
            "Correction automatique de la disposition du clavier et conversion rapide de texte sous Windows.",
            "Correção automática do layout do teclado e conversão rápida de texto no Windows.",
            "تصحيح تلقائي لتخطيط لوحة المفاتيح وتحويل سريع للنص المكتوب على Windows.",
            "Windows पर स्वचालित कीबोर्ड लेआउट सुधार और त्वरित पाठ रूपांतरण।",
            "Windows-এ স্বয়ংক্রিয় কিবোর্ড লেআউট সংশোধন এবং দ্রুত লেখা রূপান্তর।",
            "Windows پر خودکار کی بورڈ لے آؤٹ درستگی اور فوری متن تبدیلی۔",
            "Windows 上的自动键盘布局纠正与快速文本转换工具。")
        Add("Преобразование EPUB, PDF и других документов в локальный HTML с оглавлением, переводом в браузере и OCR-слоем для сканов.",
            "Converts EPUB, PDF and other documents into local HTML with table of contents, browser translation and an OCR layer for scans.",
            "Перетворення EPUB, PDF та інших документів у локальний HTML зі змістом, перекладом у браузері та OCR-шаром для сканів.",
            "Wandelt EPUB, PDF und andere Dokumente in lokales HTML mit Inhaltsverzeichnis, Browser-Übersetzung und OCR-Schicht für Scans um.",
            "Converte EPUB, PDF e altri documenti in HTML locale con indice, traduzione nel browser e livello OCR per le scansioni.",
            "Convierte EPUB, PDF y otros documentos en HTML local con índice, traducción en el navegador y capa OCR para escaneos.",
            "Convertit EPUB, PDF et autres documents en HTML local avec table des matières, traduction dans le navigateur et couche OCR pour les scans.",
            "Converte EPUB, PDF e outros documentos em HTML local com sumário, tradução no navegador e camada OCR para digitalizações.",
            "تحويل ملفات EPUB وPDF والمستندات الأخرى إلى HTML محلي مع فهرس وترجمة في المتصفح وطبقة OCR للمسوحات الضوئية.",
            "EPUB, PDF और अन्य दस्तावेज़ों को विषय-सूची, ब्राउज़र अनुवाद और स्कैन के लिए OCR परत के साथ स्थानीय HTML में बदलता है।",
            "EPUB, PDF ও অন্যান্য নথিকে সূচিপত্র, ব্রাউজার অনুবাদ এবং স্ক্যানের জন্য OCR স্তরসহ স্থানীয় HTML-এ রূপান্তর করে।",
            "EPUB، PDF اور دیگر دستاویزات کو فہرست، براؤزر ترجمے اور اسکینز کے لیے OCR تہہ کے ساتھ مقامی HTML میں تبدیل کرتا ہے۔",
            "将 EPUB、PDF 等文档转换为带目录、浏览器翻译和扫描件 OCR 图层的本地 HTML。")
        Add("Проверка накопителей на реальный объём и скорость, поиск дубликатов, резервное копирование папок и зашифрованные виртуальные диски .fdd.",
            "Storage capacity and speed verification, duplicate search, folder backup and encrypted .fdd virtual disks.",
            "Перевірка накопичувачів на реальний обсяг і швидкість, пошук дублікатів, резервне копіювання папок і зашифровані віртуальні диски .fdd.",
            "Prüfung von Datenträgern auf echte Kapazität und Geschwindigkeit, Duplikatsuche, Ordnersicherung und verschlüsselte virtuelle .fdd-Datenträger.",
            "Verifica della capacità reale e della velocità delle unità, ricerca duplicati, backup di cartelle e dischi virtuali cifrati .fdd.",
            "Verificación de capacidad real y velocidad de unidades, búsqueda de duplicados, copia de seguridad de carpetas y discos virtuales cifrados .fdd.",
            "Vérification de la capacité réelle et de la vitesse des supports, recherche de doublons, sauvegarde de dossiers et disques virtuels chiffrés .fdd.",
            "Verificação de capacidade real e velocidade de unidades, busca de duplicados, backup de pastas e discos virtuais criptografados .fdd.",
            "فحص سعة وحدات التخزين وسرعتها الحقيقية، والبحث عن التكرارات، والنسخ الاحتياطي للمجلدات، والأقراص الافتراضية المشفّرة بامتداد fdd.",
            "स्टोरेज की वास्तविक क्षमता और गति की जाँच, डुप्लिकेट खोज, फ़ोल्डर बैकअप और एन्क्रिप्टेड .fdd वर्चुअल डिस्क।",
            "স্টোরেজের প্রকৃত ধারণক্ষমতা ও গতি যাচাই, ডুপ্লিকেট অনুসন্ধান, ফোল্ডার ব্যাকআপ এবং এনক্রিপ্টেড .fdd ভার্চুয়াল ডিস্ক।",
            "اسٹوریج کی اصل گنجائش اور رفتار کی جانچ، ڈپلیکیٹ تلاش، فولڈر بیک اپ اور انکرپٹڈ .fdd ورچوئل ڈسکیں۔",
            "存储设备真实容量与速度检测、重复文件查找、文件夹备份以及加密 .fdd 虚拟磁盘。")
        Add("{0} не установлен на этом компьютере.",
            "{0} is not installed on this PC.", "{0} не встановлено на цьому комп'ютері.",
            "{0} ist auf diesem PC nicht installiert.", "{0} non è installato su questo PC.",
            "{0} no está instalado en este PC.", "{0} n'est pas installé sur ce PC.",
            "{0} não está instalado neste PC.", "{0} غير مثبّت على هذا الكمبيوتر.",
            "इस पीसी पर {0} इंस्टॉल नहीं है।", "এই পিসিতে {0} ইনস্টল করা নেই।",
            "اس پی سی پر {0} انسٹال نہیں ہے۔", "此电脑上未安装 {0}。")
        Add("Share Manager старой версии не умеет открывать окно {0} отсюда. Обновите его.",
            "An older Share Manager cannot open the {0} window from here. Update it.",
            "Share Manager старої версії не вміє відкривати вікно {0} звідси. Оновіть його.",
            "Ein älterer Share Manager kann das Fenster «{0}» von hier aus nicht öffnen. Aktualisieren Sie ihn.",
            "Una versione precedente di Share Manager non può aprire la finestra {0} da qui. Aggiornala.",
            "Una versión anterior de Share Manager no puede abrir la ventana de {0} desde aquí. Actualícela.",
            "Une version plus ancienne de Share Manager ne peut pas ouvrir la fenêtre {0} d'ici. Mettez-la à jour.",
            "Uma versão antiga do Share Manager não consegue abrir a janela de {0} por aqui. Atualize-o.",
            "لا يستطيع إصدار قديم من Share Manager فتح نافذة {0} من هنا. يرجى تحديثه.",
            "Share Manager का पुराना संस्करण यहाँ से {0} विंडो नहीं खोल सकता। कृपया इसे अपडेट करें।",
            "Share Manager-এর পুরনো সংস্করণ এখান থেকে {0} উইন্ডো খুলতে পারে না। এটি আপডেট করুন।",
            "Share Manager کا پرانا ورژن یہاں سے {0} ونڈو نہیں کھول سکتا۔ اسے اپ ڈیٹ کریں۔",
            "旧版 Share Manager 无法从此处打开 {0} 窗口，请更新它。")

        Add("Фоновая подгрузка",
            "Background preload",
            "Фонове підвантаження",
            "Hintergrund-Vorabladen",
            "Precaricamento in background",
            "Precarga en segundo plano",
            "Préchargement en arrière-plan",
            "Pré-carregamento em segundo plano",
            "التحميل المسبق في الخلفية",
            "पृष्ठभूमि पूर्व-लोडिंग",
            "ব্যাকগ্রাউন্ড প্রিলোড",
            "بیک گراؤنڈ پری لوڈنگ",
            "后台预加载")
        Add("После показа текущего файла программа на фоне читает папку и заранее подгружает в память ближайшие файлы вперёд и назад.",
            "After showing the current file, reads the folder in the background and preloads neighboring files ahead and behind into memory.",
            "Після показу поточного файлу програма у фоні читає папку й заздалегідь підвантажує в пам'ять найближчі файли вперед і назад.",
            "Liest nach dem Anzeigen der aktuellen Datei den Ordner im Hintergrund ein und lädt benachbarte Dateien vor und zurück in den Speicher.",
            "Dopo aver mostrato il file corrente, legge la cartella in background e precarica in memoria i file vicini avanti e indietro.",
            "Después de mostrar el archivo actual, lee la carpeta en segundo plano y precarga en memoria los archivos cercanos hacia adelante y hacia atrás.",
            "Après l'affichage du fichier actuel, lit le dossier en arrière-plan et précharge en mémoire les fichiers voisins avant et après.",
            "Após exibir o arquivo atual, lê a pasta em segundo plano e pré-carrega na memória os arquivos vizinhos para frente e para trás.",
            "بعد عرض الملف الحالي، يقرأ المجلد في الخلفية ويحمّل مسبقاً في الذاكرة الملفات المجاورة للأمام وللخلف.",
            "वर्तमान फ़ाइल दिखाने के बाद, पृष्ठभूमि में फ़ोल्डर पढ़ता है और आगे तथा पीछे की निकटतम फ़ाइलों को मेमोरी में पहले से लोड करता है।",
            "বর্তমান ফাইল দেখানোর পর ব্যাকগ্রাউন্ডে ফোল্ডার পড়ে এবং সামনে ও পিছনের কাছাকাছি ফাইলগুলো আগে থেকেই মেমোরিতে লোড করে।",
            "موجودہ فائل دکھانے کے بعد پس منظر میں فولڈر پڑھتا ہے اور آگے اور پیچھے کی قریبی فائلیں میموری میں پہلے سے لوڈ کرتا ہے۔",
            "在显示当前文件后，在后台读取文件夹并将前后相邻文件预加载到内存中。")
        Add("Размер буфера",
            "Buffer size",
            "Розмір буфера",
            "Puffergröße",
            "Dimensione del buffer",
            "Tamaño del búfer",
            "Taille du tampon",
            "Tamanho do buffer",
            "حجم المخزن المؤقت",
            "बफ़र आकार",
            "বাফার আকার",
            "بفر کا سائز",
            "缓冲区大小")
        Add("Сколько соседних файлов вперёд и назад держать в памяти на фоне. Общий расход памяти ограничен автоматически.",
            "How many neighboring files ahead and behind to keep preloaded in memory. Total memory usage is capped automatically.",
            "Скільки сусідніх файлів уперед і назад тримати в пам'яті у фоні. Загальне споживання пам'яті обмежується автоматично.",
            "Wie viele benachbarte Dateien vor und zurück im Speicher vorgehalten werden. Der Gesamtspeicherverbrauch wird automatisch begrenzt.",
            "Quanti file vicini avanti e indietro mantenere precaricati in memoria. L'uso totale della memoria è limitato automaticamente.",
            "Cuántos archivos cercanos hacia adelante y hacia atrás mantener precargados en memoria. El uso total de memoria se limita automáticamente.",
            "Combien de fichiers voisins avant et après conserver préchargés en mémoire. L'utilisation totale de la mémoire est limitée automatiquement.",
            "Quantos arquivos vizinhos para frente e para trás manter pré-carregados na memória. O uso total de memória é limitado automaticamente.",
            "كم عدد الملفات المجاورة للأمام وللخلف التي يتم الاحتفاظ بها محمّلة مسبقاً في الذاكرة. يتم تقييد إجمالي استخدام الذاكرة تلقائياً.",
            "आगे और पीछे कितनी निकटतम फ़ाइलों को मेमोरी में पहले से लोड रखना है। कुल मेमोरी उपयोग स्वचालित रूप से सीमित रहता है।",
            "সামনে ও পিছনে কতটি কাছাকাছি ফাইল মেমোরিতে প্রিলোড করে রাখা হবে। মোট মেমোরি ব্যবহার স্বয়ংক্রিয়ভাবে সীমিত থাকে।",
            "آگے اور پیچھے کتنی قریبی فائلوں کو میموری میں پہلے سے لوڈ رکھنا ہے۔ کل میموری کا استعمال خودکار طور پر محدود رہتا ہے۔",
            "在内存中预加载保留前后多少个相邻文件。总内存占用会自动限制。")
        Add("Сначала включите фоновую подгрузку.",
            "Enable background preload first.",
            "Спочатку увімкніть фонове підвантаження.",
            "Aktivieren Sie zuerst das Hintergrund-Vorabladen.",
            "Attiva prima il precaricamento in background.",
            "Active primero la precarga en segundo plano.",
            "Activez d'abord le préchargement en arrière-plan.",
            "Ative primeiro o pré-carregamento em segundo plano.",
            "فعّل التحميل المسبق في الخلفية أولاً.",
            "पहले पृष्ठभूमि पूर्व-लोडिंग सक्षम करें।",
            "প্রথমে ব্যাকগ্রাউন্ড প্রিলোড চালু করুন।",
            "پہلے بیک گراؤنڈ پری لوڈنگ فعال کریں۔",
            "请先启用后台预加载。")

        ' --- FMSWIN-1178: Windows Defender exclusion action on About -> Support -----------------------------------
        Add("Исключения Защитника Windows",
            "Windows Defender exclusions",
            "Винятки Захисника Windows",
            "Windows-Defender-Ausschlüsse",
            "Esclusioni di Windows Defender",
            "Exclusiones de Windows Defender",
            "Exclusions de Windows Defender",
            "Exclusões do Windows Defender",
            "استثناءات Windows Defender",
            "Windows Defender अपवाद",
            "Windows Defender ব্যতিক্রম",
            "Windows Defender استثناءات",
            "Windows Defender 排除项")
        Add("Добавить в исключения",
            "Add to exclusions",
            "Додати до винятків",
            "Zu Ausschlüssen hinzufügen",
            "Aggiungi alle esclusioni",
            "Añadir a exclusiones",
            "Ajouter aux exclusions",
            "Adicionar às exclusões",
            "إضافة إلى الاستثناءات",
            "अपवादों में जोड़ें",
            "ব্যতিক্রমে যোগ করুন",
            "استثناءات میں شامل کریں",
            "添加到排除项")
        Add("Запрос прав администратора отменён.",
            "Administrator approval was cancelled.",
            "Запит прав адміністратора скасовано.",
            "Die Administratorbestätigung wurde abgebrochen.",
            "La richiesta di diritti di amministratore è stata annullata.",
            "Se canceló la solicitud de permisos de administrador.",
            "La demande de droits d'administrateur a été annulée.",
            "A solicitação de permissões de administrador foi cancelada.",
            "تم إلغاء طلب صلاحيات المسؤول.",
            "व्यवस्थापक अनुमति का अनुरोध रद्द कर दिया गया।",
            "প্রশাসকের অনুমতির অনুরোধ বাতিল করা হয়েছে।",
            "منتظم کی اجازت کی درخواست منسوخ کر دی گئی۔",
            "已取消管理员权限请求。")
        Add("Не удалось найти Windows PowerShell для настройки исключений Защитника Windows.",
            "Could not find Windows PowerShell to configure Windows Defender exclusions.",
            "Не вдалося знайти Windows PowerShell для налаштування винятків Захисника Windows.",
            "Windows PowerShell zum Einrichten der Windows-Defender-Ausschlüsse wurde nicht gefunden.",
            "Impossibile trovare Windows PowerShell per configurare le esclusioni di Windows Defender.",
            "No se encontró Windows PowerShell para configurar las exclusiones de Windows Defender.",
            "Impossible de trouver Windows PowerShell pour configurer les exclusions de Windows Defender.",
            "Não foi possível encontrar o Windows PowerShell para configurar as exclusões do Windows Defender.",
            "تعذّر العثور على Windows PowerShell لإعداد استثناءات Windows Defender.",
            "Windows Defender अपवाद सेट करने के लिए Windows PowerShell नहीं मिला।",
            "Windows Defender ব্যতিক্রম কনফিগার করার জন্য Windows PowerShell পাওয়া যায়নি।",
            "Windows Defender استثناءات ترتیب دینے کے لیے Windows PowerShell نہیں ملا۔",
            "找不到用于配置 Windows Defender 排除项的 Windows PowerShell。")

        ' --- FMSWIN-1475: add and remove through the antivirus engine ---------------------------------------------
        Add("Убрать из исключений",
            "Remove from exclusions",
            "Прибрати з винятків",
            "Aus Ausschlüssen entfernen",
            "Rimuovi dalle esclusioni",
            "Quitar de exclusiones",
            "Retirer des exclusions",
            "Remover das exclusões",
            "إزالة من الاستثناءات",
            "अपवादों से हटाएँ",
            "ব্যতিক্রম থেকে সরান",
            "استثناءات سے ہٹائیں",
            "从排除项中移除")
        Add("Добавляет файлы программы в исключения Защитника Windows по путям и процессам или убирает их оттуда. Папка целиком добавляется, только если изменять её могут одни администраторы. Потребуются права администратора.",
            "Adds the program files to Windows Defender exclusions as paths and processes, or removes them. The whole folder is added only when nobody but administrators can change it. Administrator rights are required.",
            "Додає файли програми до винятків Захисника Windows за шляхами й процесами або прибирає їх звідти. Папка додається повністю, лише якщо змінювати її можуть тільки адміністратори. Потрібні права адміністратора.",
            "Fügt die Programmdateien als Pfade und Prozesse zu den Windows-Defender-Ausschlüssen hinzu oder entfernt sie. Der ganze Ordner wird nur hinzugefügt, wenn ausschließlich Administratoren ihn ändern können. Administratorrechte sind erforderlich.",
            "Aggiunge i file del programma alle esclusioni di Windows Defender come percorsi e processi, oppure li rimuove. L'intera cartella viene aggiunta solo se possono modificarla unicamente gli amministratori. Sono richiesti i diritti di amministratore.",
            "Añade los archivos del programa a las exclusiones de Windows Defender como rutas y procesos, o los quita. La carpeta completa solo se añade si únicamente los administradores pueden modificarla. Se requieren permisos de administrador.",
            "Ajoute les fichiers du programme aux exclusions de Windows Defender en tant que chemins et processus, ou les retire. Le dossier entier n'est ajouté que si seuls les administrateurs peuvent le modifier. Des droits d'administrateur sont requis.",
            "Adiciona os arquivos do programa às exclusões do Windows Defender como caminhos e processos, ou os remove. A pasta inteira só é adicionada quando apenas administradores podem alterá-la. São necessárias permissões de administrador.",
            "يضيف ملفات البرنامج إلى استثناءات Windows Defender كمسارات وعمليات، أو يزيلها. يُضاف المجلد كاملاً فقط إذا كان المسؤولون وحدهم يستطيعون تغييره. يلزم الحصول على صلاحيات المسؤول.",
            "प्रोग्राम की फ़ाइलों को पथ और प्रक्रिया के रूप में Windows Defender अपवादों में जोड़ता है या हटाता है। पूरा फ़ोल्डर तभी जोड़ा जाता है जब उसे केवल व्यवस्थापक बदल सकते हों। व्यवस्थापक अधिकार आवश्यक हैं।",
            "প্রোগ্রামের ফাইলগুলো পাথ ও প্রসেস হিসেবে Windows Defender ব্যতিক্রমে যোগ করে বা সরায়। পুরো ফোল্ডার কেবল তখনই যোগ হয় যখন শুধু প্রশাসকই তা পরিবর্তন করতে পারেন। প্রশাসকের অনুমতি প্রয়োজন।",
            "پروگرام کی فائلوں کو پاتھ اور پروسیس کے طور پر Windows Defender استثناءات میں شامل کرتا ہے یا ہٹاتا ہے۔ پورا فولڈر صرف تب شامل ہوتا ہے جب اسے صرف منتظم تبدیل کر سکتے ہوں۔ منتظم کے حقوق درکار ہیں۔",
            "将程序文件作为路径和进程添加到 Windows Defender 排除项，或将其移除。仅当只有管理员能修改该文件夹时，才会添加整个文件夹。需要管理员权限。")
        Add("Добавить программу в исключения Защитника Windows? Потребуются права администратора. Пути: {0} Процессы: {1}",
            "Add the program to Windows Defender exclusions? Administrator rights are required. Paths: {0} Processes: {1}",
            "Додати програму до винятків Захисника Windows? Потрібні права адміністратора. Шляхи: {0} Процеси: {1}",
            "Das Programm zu den Windows-Defender-Ausschlüssen hinzufügen? Administratorrechte sind erforderlich. Pfade: {0} Prozesse: {1}",
            "Aggiungere il programma alle esclusioni di Windows Defender? Sono richiesti i diritti di amministratore. Percorsi: {0} Processi: {1}",
            "¿Añadir el programa a las exclusiones de Windows Defender? Se requieren permisos de administrador. Rutas: {0} Procesos: {1}",
            "Ajouter le programme aux exclusions de Windows Defender ? Des droits d'administrateur sont requis. Chemins : {0} Processus : {1}",
            "Adicionar o programa às exclusões do Windows Defender? São necessárias permissões de administrador. Caminhos: {0} Processos: {1}",
            "هل تريد إضافة البرنامج إلى استثناءات Windows Defender؟ يلزم الحصول على صلاحيات المسؤول. المسارات: {0} العمليات: {1}",
            "क्या प्रोग्राम को Windows Defender अपवादों में जोड़ें? व्यवस्थापक अधिकार आवश्यक हैं। पथ: {0} प्रक्रियाएँ: {1}",
            "প্রোগ্রামটি কি Windows Defender ব্যতিক্রমে যোগ করবেন? প্রশাসকের অনুমতি প্রয়োজন। পাথ: {0} প্রসেস: {1}",
            "کیا پروگرام کو Windows Defender استثناءات میں شامل کریں؟ منتظم کے حقوق درکار ہیں۔ پاتھ: {0} پروسیس: {1}",
            "要将程序添加到 Windows Defender 排除项吗？需要管理员权限。路径：{0} 进程：{1}")
        Add("Убрать программу из исключений Защитника Windows? Потребуются права администратора. Пути: {0} Процессы: {1}",
            "Remove the program from Windows Defender exclusions? Administrator rights are required. Paths: {0} Processes: {1}",
            "Прибрати програму з винятків Захисника Windows? Потрібні права адміністратора. Шляхи: {0} Процеси: {1}",
            "Das Programm aus den Windows-Defender-Ausschlüssen entfernen? Administratorrechte sind erforderlich. Pfade: {0} Prozesse: {1}",
            "Rimuovere il programma dalle esclusioni di Windows Defender? Sono richiesti i diritti di amministratore. Percorsi: {0} Processi: {1}",
            "¿Quitar el programa de las exclusiones de Windows Defender? Se requieren permisos de administrador. Rutas: {0} Procesos: {1}",
            "Retirer le programme des exclusions de Windows Defender ? Des droits d'administrateur sont requis. Chemins : {0} Processus : {1}",
            "Remover o programa das exclusões do Windows Defender? São necessárias permissões de administrador. Caminhos: {0} Processos: {1}",
            "هل تريد إزالة البرنامج من استثناءات Windows Defender؟ يلزم الحصول على صلاحيات المسؤول. المسارات: {0} العمليات: {1}",
            "क्या प्रोग्राम को Windows Defender अपवादों से हटाएँ? व्यवस्थापक अधिकार आवश्यक हैं। पथ: {0} प्रक्रियाएँ: {1}",
            "প্রোগ্রামটি কি Windows Defender ব্যতিক্রম থেকে সরাবেন? প্রশাসকের অনুমতি প্রয়োজন। পাথ: {0} প্রসেস: {1}",
            "کیا پروگرام کو Windows Defender استثناءات سے ہٹائیں؟ منتظم کے حقوق درکار ہیں۔ پاتھ: {0} پروسیس: {1}",
            "要将程序从 Windows Defender 排除项中移除吗？需要管理员权限。路径：{0} 进程：{1}")
        Add("Не удалось найти файлы программы для исключений Защитника Windows.",
            "Could not find the program files for Windows Defender exclusions.",
            "Не вдалося знайти файли програми для винятків Захисника Windows.",
            "Die Programmdateien für die Windows-Defender-Ausschlüsse wurden nicht gefunden.",
            "Impossibile trovare i file del programma per le esclusioni di Windows Defender.",
            "No se encontraron los archivos del programa para las exclusiones de Windows Defender.",
            "Impossible de trouver les fichiers du programme pour les exclusions de Windows Defender.",
            "Não foi possível encontrar os arquivos do programa para as exclusões do Windows Defender.",
            "تعذّر العثور على ملفات البرنامج لاستثناءات Windows Defender.",
            "Windows Defender अपवादों के लिए प्रोग्राम की फ़ाइलें नहीं मिलीं।",
            "Windows Defender ব্যতিক্রমের জন্য প্রোগ্রামের ফাইল পাওয়া যায়নি।",
            "Windows Defender استثناءات کے لیے پروگرام کی فائلیں نہیں ملیں۔",
            "找不到用于 Windows Defender 排除项的程序文件。")
        Add("Не удалось изменить исключения Защитника Windows. Возможно, Защитник отключён или управляется политикой системы.",
            "Could not change Windows Defender exclusions. Defender may be disabled or managed by system policy.",
            "Не вдалося змінити винятки Захисника Windows. Можливо, Захисник вимкнений або керується політикою системи.",
            "Die Windows-Defender-Ausschlüsse konnten nicht geändert werden. Defender ist möglicherweise deaktiviert oder wird per Systemrichtlinie verwaltet.",
            "Impossibile modificare le esclusioni di Windows Defender. Defender potrebbe essere disattivato o gestito dai criteri di sistema.",
            "No se pudieron cambiar las exclusiones de Windows Defender. Es posible que Defender esté desactivado o gestionado por la directiva del sistema.",
            "Impossible de modifier les exclusions de Windows Defender. Defender est peut-être désactivé ou géré par la stratégie système.",
            "Não foi possível alterar as exclusões do Windows Defender. O Defender pode estar desativado ou gerenciado pela política do sistema.",
            "تعذّر تغيير استثناءات Windows Defender. قد يكون Defender معطّلاً أو مداراً بواسطة سياسة النظام.",
            "Windows Defender अपवाद बदले नहीं जा सके। हो सकता है कि Defender बंद हो या सिस्टम नीति द्वारा प्रबंधित हो।",
            "Windows Defender ব্যতিক্রম পরিবর্তন করা যায়নি। Defender বন্ধ থাকতে পারে বা সিস্টেম নীতি দ্বারা পরিচালিত হতে পারে।",
            "Windows Defender استثناءات تبدیل نہیں کی جا سکیں۔ ممکن ہے Defender غیر فعال ہو یا سسٹم پالیسی کے تحت ہو۔",
            "无法更改 Windows Defender 排除项。Defender 可能已禁用或由系统策略管理。")

    End Sub

End Class
#End If
