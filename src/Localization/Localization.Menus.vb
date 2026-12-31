Option Strict On

' <summary>
' Context menus on the media surfaces, the toolbar overflow ("»") menu and the short
' status-bar hints.
'
' These were missed by the first migration pass: each file kept ONE
' "Dim rus As Boolean = Is_Russian_Language" that covered a whole Select Case, so the
' legacy-reads budget looked healthy while dozens of strings never reached the layer at
' all. LocalizationCoverageTests now counts strings, not reads.
'
' Columns after the Russian key: en, uk, de, it, es, fr, pt, ar, hi, bn, ur, zh.
' </summary>
Partial Public NotInheritable Class Localization

    Private Shared Sub AddMenuStrings()

#If Not NETFRAMEWORK Then
        Add("Сохранить точку сортировки",
            "Save sorting checkpoint", "Зберегти точку сортування", "Sortierpunkt speichern",
            "Salva punto di ordinamento", "Guardar punto de clasificación", "Enregistrer le point de tri",
            "Salvar ponto de triagem", "حفظ نقطة الفرز", "छँटाई बिंदु सहेजें",
            "বাছাইয়ের বিন্দু সংরক্ষণ করুন", "چھانٹی کا مقام محفوظ کریں", "保存整理进度")
        Add("Точки сортировки",
            "Sorting checkpoints", "Точки сортування", "Sortierpunkte",
            "Punti di ordinamento", "Puntos de clasificación", "Points de tri",
            "Pontos de triagem", "نقاط الفرز", "छँटाई बिंदु",
            "বাছাইয়ের বিন্দু", "چھانٹی کے مقامات", "整理进度")
        Add("Не удалось изменить точки сортировки",
            "Could not update sorting checkpoints", "Не вдалося змінити точки сортування", "Sortierpunkte konnten nicht geändert werden",
            "Impossibile aggiornare i punti di ordinamento", "No se pudieron actualizar los puntos de clasificación", "Impossible de modifier les points de tri",
            "Não foi possível atualizar os pontos de triagem", "تعذر تحديث نقاط الفرز", "छँटाई बिंदु अपडेट नहीं हो सके",
            "বাছাইয়ের বিন্দু আপডেট করা যায়নি", "چھانٹی کے مقامات تبدیل نہیں ہو سکے", "无法更新整理进度")
        Add("Точка сортировки заменена: {0} / {1}",
            "Sorting checkpoint replaced: {0} / {1}", "Точку сортування замінено: {0} / {1}", "Sortierpunkt ersetzt: {0} / {1}",
            "Punto di ordinamento sostituito: {0} / {1}", "Punto de clasificación reemplazado: {0} / {1}", "Point de tri remplacé : {0} / {1}",
            "Ponto de triagem substituído: {0} / {1}", "تم استبدال نقطة الفرز: {0} / {1}", "छँटाई बिंदु बदला गया: {0} / {1}",
            "বাছাইয়ের বিন্দু বদলানো হয়েছে: {0} / {1}", "چھانٹی کا مقام بدل دیا گیا: {0} / {1}", "已替换整理进度：{0} / {1}")
        Add("Точка сортировки сохранена: {0} / {1}",
            "Sorting checkpoint saved: {0} / {1}", "Точку сортування збережено: {0} / {1}", "Sortierpunkt gespeichert: {0} / {1}",
            "Punto di ordinamento salvato: {0} / {1}", "Punto de clasificación guardado: {0} / {1}", "Point de tri enregistré : {0} / {1}",
            "Ponto de triagem salvo: {0} / {1}", "تم حفظ نقطة الفرز: {0} / {1}", "छँटाई बिंदु सहेजा गया: {0} / {1}",
            "বাছাইয়ের বিন্দু সংরক্ষণ করা হয়েছে: {0} / {1}", "چھانٹی کا مقام محفوظ ہو گیا: {0} / {1}", "已保存整理进度：{0} / {1}")
        Add("Откройте медиафайл и сохраните первую точку сортировки.",
            "Open a media file and choose Save sorting checkpoint to mark your place.", "Відкрийте медіафайл і збережіть першу точку сортування.", "Öffnen Sie eine Mediendatei und speichern Sie den ersten Sortierpunkt.",
            "Apri un file multimediale e salva il primo punto di ordinamento.", "Abre un archivo multimedia y guarda el primer punto de clasificación.", "Ouvrez un fichier multimédia et enregistrez le premier point de tri.",
            "Abra um arquivo de mídia e salve o primeiro ponto de triagem.", "افتح ملف وسائط واحفظ نقطة الفرز الأولى.", "मीडिया फ़ाइल खोलें और पहला छँटाई बिंदु सहेजें।",
            "একটি মিডিয়া ফাইল খুলে প্রথম বাছাইয়ের বিন্দু সংরক্ষণ করুন।", "میڈیا فائل کھولیں اور چھانٹی کا پہلا مقام محفوظ کریں۔", "打开媒体文件并保存第一条整理进度。")
        Add("Очистить точки сортировки",
            "Clear sorting checkpoints", "Очистити точки сортування", "Sortierpunkte leeren",
            "Cancella punti di ordinamento", "Borrar puntos de clasificación", "Effacer les points de tri",
            "Limpar pontos de triagem", "مسح نقاط الفرز", "छँटाई बिंदु साफ़ करें",
            "বাছাইয়ের বিন্দু মুছুন", "چھانٹی کے مقامات صاف کریں", "清空整理进度")
        Add("Удалить все точки сортировки?",
            "Remove all sorting checkpoints?", "Видалити всі точки сортування?", "Alle Sortierpunkte löschen?",
            "Rimuovere tutti i punti di ordinamento?", "¿Eliminar todos los puntos de clasificación?", "Supprimer tous les points de tri ?",
            "Remover todos os pontos de triagem?", "هل تريد إزالة جميع نقاط الفرز؟", "सभी छँटाई बिंदु हटाएँ?",
            "বাছাইয়ের সব বিন্দু মুছবেন?", "چھانٹی کے تمام مقامات حذف کریں؟", "删除所有整理进度？")
        Add("Открыть папку с первого файла",
            "Open folder at first file", "Відкрити папку з першого файлу", "Ordner bei erster Datei öffnen",
            "Apri la cartella dal primo file", "Abrir la carpeta en el primer archivo", "Ouvrir le dossier au premier fichier",
            "Abrir a pasta no primeiro arquivo", "فتح المجلد عند أول ملف", "फ़ोल्डर की पहली फ़ाइल खोलें",
            "ফোল্ডারের প্রথম ফাইল খুলুন", "فولڈر کی پہلی فائل کھولیں", "打开文件夹中的第一个文件")
#End If

        ' --- image context menu ----------------------------------------------------

        Add("Повернуть по часовой (R)",
            "Rotate clockwise (R)", "Повернути за годинниковою (R)", "Im Uhrzeigersinn drehen (R)",
            "Ruota in senso orario (R)", "Girar a la derecha (R)", "Pivoter dans le sens horaire (R)",
            "Rodar para a direita (R)", "تدوير باتجاه عقارب الساعة (R)",
            "दक्षिणावर्त घुमाएँ (R)", "ঘড়ির কাঁটার দিকে ঘোরান (R)", "گھڑی وار گھمائیں (R)", "顺时针旋转 (R)")

        Add("Повернуть против часовой (Shift+R)",
            "Rotate counter-clockwise (Shift+R)", "Повернути проти годинникової (Shift+R)",
            "Gegen den Uhrzeigersinn drehen (Shift+R)", "Ruota in senso antiorario (Shift+R)",
            "Girar a la izquierda (Shift+R)", "Pivoter dans le sens antihoraire (Shift+R)",
            "Rodar para a esquerda (Shift+R)", "تدوير عكس عقارب الساعة (Shift+R)",
            "वामावर्त घुमाएँ (Shift+R)", "ঘড়ির কাঁটার বিপরীতে ঘোরান (Shift+R)",
            "گھڑی کے مخالف گھمائیں (Shift+R)", "逆时针旋转 (Shift+R)")

        Add("Вписать в окно (серый /)",
            "Fit to window (grey /)", "Вписати у вікно (сірий /)", "In Fenster einpassen (graues /)",
            "Adatta alla finestra (/ grigio)", "Ajustar a la ventana (/ gris)",
            "Ajuster à la fenêtre (/ gris)", "Ajustar à janela (/ cinzento)",
            "ملاءمة النافذة (‎/‎ الرمادية)", "विंडो में फ़िट करें (धूसर /)",
            "উইন্ডোতে ফিট করুন (ধূসর /)", "ونڈو میں فٹ کریں (سرمئی /)", "适应窗口（灰色 /）")

        Add("Реальный размер, 100 % (серый *)",
            "Actual size, 100 % (grey *)", "Реальний розмір, 100 % (сірий *)",
            "Originalgröße, 100 % (graues *)", "Dimensioni reali, 100 % (* grigio)",
            "Tamaño real, 100 % (* gris)", "Taille réelle, 100 % (* gris)",
            "Tamanho real, 100 % (* cinzento)", "الحجم الفعلي، 100 % (‎*‎ الرمادية)",
            "वास्तविक आकार, 100 % (धूसर *)", "প্রকৃত আকার, ১০০ % (ধূসর *)",
            "اصل سائز، 100 % (سرمئی *)", "实际大小，100 %（灰色 *）")

        Add("Перевести текст на картинке (T)",
            "Translate text on the picture (T)", "Перекласти текст на зображенні (T)",
            "Text im Bild übersetzen (T)", "Traduci il testo nell'immagine (T)",
            "Traducir el texto de la imagen (T)", "Traduire le texte de l'image (T)",
            "Traduzir o texto da imagem (T)", "ترجمة النص في الصورة (T)",
            "चित्र पर लिखा पाठ अनुवाद करें (T)", "ছবির লেখা অনুবাদ করুন (T)",
            "تصویر پر موجود متن کا ترجمہ کریں (T)", "翻译图片上的文字 (T)")

        Add("Переводить автоматически (Shift+T)",
            "Translate automatically (Shift+T)", "Перекладати автоматично (Shift+T)",
            "Automatisch übersetzen (Shift+T)", "Traduci automaticamente (Shift+T)",
            "Traducir automáticamente (Shift+T)", "Traduire automatiquement (Shift+T)",
            "Traduzir automaticamente (Shift+T)", "الترجمة تلقائيًا (Shift+T)",
            "स्वतः अनुवाद करें (Shift+T)", "স্বয়ংক্রিয়ভাবে অনুবাদ করুন (Shift+T)",
            "خودکار ترجمہ کریں (Shift+T)", "自动翻译 (Shift+T)")

        Add("Копировать путь к файлу",
            "Copy the file path", "Копіювати шлях до файлу", "Dateipfad kopieren",
            "Copia il percorso del file", "Copiar la ruta del archivo",
            "Copier le chemin du fichier", "Copiar o caminho do arquivo",
            "نسخ مسار الملف", "फ़ाइल पथ कॉपी करें", "ফাইলের পথ কপি করুন",
            "فائل کا راستہ کاپی کریں", "复制文件路径")

        ' --- media context menu ----------------------------------------------------

        Add("Копировать в",
            "Copy to", "Копіювати до", "Kopieren nach", "Copia in", "Copiar en", "Copier vers",
            "Copiar para", "نسخ إلى", "यहाँ कॉपी करें", "এখানে কপি করুন", "یہاں کاپی کریں", "复制到")

        Add("Переместить в",
            "Move to", "Перемістити до", "Verschieben nach", "Sposta in", "Mover a", "Déplacer vers",
            "Mover para", "نقل إلى", "यहाँ ले जाएँ", "এখানে সরান", "یہاں منتقل کریں", "移动到")

        ' --- recipients overlay: the row moves, the narrow zone beside it copies ----

        ' A button caption in a column a few dozen pixels wide - one short noun, never a
        ' sentence. The full action and folder are in the tooltip below.
        Add("копия",
            "copy", "копія", "Kopie", "copia", "copia", "copie",
            "cópia", "نسخة", "कॉपी", "কপি", "نقل", "复制")

        Add("Переместить в: {0}",
            "Move to: {0}", "Перемістити до: {0}", "Verschieben nach: {0}", "Sposta in: {0}",
            "Mover a: {0}", "Déplacer vers : {0}", "Mover para: {0}", "نقل إلى: {0}",
            "यहाँ ले जाएँ: {0}", "এখানে সরান: {0}", "یہاں منتقل کریں: {0}", "移动到：{0}")

        Add("Скопировать в: {0}",
            "Copy to: {0}", "Скопіювати до: {0}", "Kopieren nach: {0}", "Copia in: {0}",
            "Copiar a: {0}", "Copier vers : {0}", "Copiar para: {0}", "نسخ إلى: {0}",
            "यहाँ कॉपी करें: {0}", "এখানে কপি করুন: {0}", "یہاں نقل کریں: {0}", "复制到：{0}")

        Add("Переименовать.. (F6)",
            "Rename.. (F6)", "Перейменувати.. (F6)", "Umbenennen.. (F6)", "Rinomina.. (F6)",
            "Renombrar.. (F6)", "Renommer.. (F6)", "Mudar o nome.. (F6)",
            "إعادة التسمية.. (F6)", "नाम बदलें.. (F6)", "নাম পরিবর্তন.. (F6)",
            "نام تبدیل کریں.. (F6)", "重命名.. (F6)")

        Add("Удалить (Del)",
            "Delete (Del)", "Видалити (Del)", "Löschen (Entf)", "Elimina (Canc)", "Eliminar (Supr)",
            "Supprimer (Suppr)", "Excluir (Del)", "حذف (Del)", "हटाएँ (Del)", "মুছুন (Del)",
            "حذف کریں (Del)", "删除 (Del)")

        Add("Во весь экран (F7)",
            "Full screen (F7)", "Повний екран (F7)", "Vollbild (F7)", "Schermo intero (F7)",
            "Pantalla completa (F7)", "Plein écran (F7)", "Tela cheia (F7)",
            "ملء الشاشة (F7)", "पूर्ण स्क्रीन (F7)", "পূর্ণ স্ক্রিন (F7)", "پوری اسکرین (F7)", "全屏 (F7)")

        Add("Выйти из полноэкранного режима",
            "Exit full screen", "Вийти з повноекранного режиму", "Vollbild verlassen",
            "Esci da schermo intero", "Salir de pantalla completa", "Quitter le plein écran",
            "Sair da tela cheia", "الخروج من ملء الشاشة", "पूर्ण स्क्रीन से बाहर निकलें",
            "পূর্ণ স্ক্রিন থেকে বের হন", "پوری اسکرین سے باہر نکلیں", "退出全屏")

        Add("Во весь экран без панелей (F11)",
            "Full screen, no panels (F11)", "Повний екран без панелей (F11)",
            "Vollbild ohne Leisten (F11)", "Schermo intero senza barre (F11)",
            "Pantalla completa sin barras (F11)", "Plein écran sans barres (F11)",
            "Tela cheia sem barras (F11)", "ملء الشاشة بدون أشرطة (F11)",
            "बिना पट्टियों के पूर्ण स्क्रीन (F11)", "প্যানেল ছাড়া পূর্ণ স্ক্রিন (F11)",
            "پٹیوں کے بغیر پوری اسکرین (F11)", "全屏，无面板 (F11)")

        Add("Следующий файл (Space)",
            "Next file (Space)", "Наступний файл (Space)", "Nächste Datei (Leertaste)",
            "File successivo (Spazio)", "Archivo siguiente (Espacio)", "Fichier suivant (Espace)",
            "Arquivo seguinte (Espaço)", "الملف التالي (Space)", "अगली फ़ाइल (Space)",
            "পরবর্তী ফাইল (Space)", "اگلی فائل (Space)", "下一个文件（空格）")

        Add("Предыдущий файл (B)",
            "Previous file (B)", "Попередній файл (B)", "Vorherige Datei (B)",
            "File precedente (B)", "Archivo anterior (B)", "Fichier précédent (B)",
            "Arquivo anterior (B)", "الملف السابق (B)", "पिछली फ़ाइल (B)",
            "পূর্ববর্তী ফাইল (B)", "پچھلی فائل (B)", "上一个文件 (B)")

        ' --- video context menu ----------------------------------------------------

        Add("Пауза",
            "Pause", "Пауза", "Pause", "Pausa", "Pausa", "Pause", "Pausa",
            "إيقاف مؤقت", "रोकें", "বিরতি", "وقفہ", "暂停")

        ' The plain key is the answer of a confirmation («Continue?»: the export, the slow transfer, the running
        ' document job). The video menu's Pause / Resume is the other sense and has its own context.
        Add("Продолжить",
            "Continue", "Продовжити", "Fortfahren", "Continua", "Continuar", "Continuer",
            "Continuar", "متابعة", "जारी रखें", "চালিয়ে যান", "جاری رکھیں", "继续")

        AddC("video", "Продолжить",
            "Resume", "Продовжити", "Fortsetzen", "Riprendi", "Reanudar", "Reprendre",
            "Retomar", "متابعة", "जारी रखें", "চালিয়ে যান", "جاری رکھیں", "继续")

        Add("Без звука",
            "Mute", "Без звуку", "Stumm", "Muto", "Silenciar", "Muet", "Sem som",
            "كتم الصوت", "मौन", "নিঃশব্দ", "خاموش", "静音")

        Add("Режим воспроизведения",
            "Playback mode", "Режим відтворення", "Wiedergabemodus", "Modalità di riproduzione",
            "Modo de reproducción", "Mode de lecture", "Modo de reprodução",
            "وضع التشغيل", "प्लेबैक मोड", "প্লেব্যাক মোড", "پلے بیک موڈ", "播放模式")

        Add("Открыть во внешнем плеере",
            "Open in the default player", "Відкрити у зовнішньому плеєрі",
            "Im Standard-Player öffnen", "Apri nel lettore predefinito",
            "Abrir en el reproductor predeterminado", "Ouvrir dans le lecteur par défaut",
            "Abrir no reprodutor padrão", "فتح في المشغّل الافتراضي",
            "डिफ़ॉल्ट प्लेयर में खोलें", "ডিফল্ট প্লেয়ারে খুলুন",
            "ڈیفالٹ پلیئر میں کھولیں", "在默认播放器中打开")

        Add("Открыть URL..",
            "Open URL..", "Відкрити URL..", "URL öffnen..", "Apri URL..", "Abrir URL..",
            "Ouvrir une URL..", "Abrir URL..", "فتح رابط..", "URL खोलें..",
            "URL খুলুন..", "URL کھولیں..", "打开 URL..")

        ' --- toolbar overflow ("»") -------------------------------------------------

        Add("Выбрать файл..",
            "Choose file..", "Вибрати файл..", "Datei wählen..", "Scegli file..",
            "Elegir archivo..", "Choisir un fichier..", "Escolher arquivo..",
            "اختيار ملف..", "फ़ाइल चुनें..", "ফাইল বাছুন..", "فائل منتخب کریں..", "选择文件..")

        Add("Выбрать папку..",
            "Select folder..", "Вибрати папку..", "Ordner wählen..", "Scegli cartella..",
            "Elegir carpeta..", "Choisir un dossier..", "Escolher pasta..",
            "اختيار مجلد..", "फ़ोल्डर चुनें..", "ফোল্ডার বাছুন..", "فولڈر منتخب کریں..", "选择文件夹..")

        Add("Обновить папку",
            "Reload folder", "Оновити папку", "Ordner neu laden", "Ricarica la cartella",
            "Recargar la carpeta", "Recharger le dossier", "Recarregar a pasta",
            "إعادة تحميل المجلد", "फ़ोल्डर फिर से लोड करें", "ফোল্ডার পুনরায় লোড করুন",
            "فولڈر دوبارہ لوڈ کریں", "重新载入文件夹")

        Add("Полный экран",
            "Fullscreen", "Повний екран", "Vollbild", "Schermo intero", "Pantalla completa",
            "Plein écran", "Tela cheia", "ملء الشاشة", "पूर्ण स्क्रीन", "পূর্ণ স্ক্রিন",
            "پوری اسکرین", "全屏")

        ' Was the bilingual "Язык / Language" while there were exactly two languages.
        ' With thirteen a bilingual label helps nobody - and the button beside it already
        ' shows the current code, so the word alone is enough. Same key as the Share
        ' Manager's tray entry, deliberately.
        Add("Язык интерфейса",
            "Interface language", "Мова інтерфейсу", "Sprache der Oberfläche",
            "Lingua dell'interfaccia", "Idioma de la interfaz", "Langue de l'interface",
            "Idioma da interface", "لغة الواجهة", "इंटरफ़ेस की भाषा",
            "ইন্টারফেসের ভাষা", "انٹرفیس کی زبان", "界面语言")

        Add("Недавние файлы",
            "Recent files", "Нещодавні файли", "Zuletzt verwendete Dateien", "File recenti",
            "Archivos recientes", "Fichiers récents", "Arquivos recentes",
            "الملفات الأخيرة", "हाल की फ़ाइलें", "সাম্প্রতিক ফাইল", "حالیہ فائلیں", "最近的文件")

        Add("Предыдущий файл",
            "Previous file", "Попередній файл", "Vorherige Datei", "File precedente",
            "Archivo anterior", "Fichier précédent", "Arquivo anterior",
            "الملف السابق", "पिछली फ़ाइल", "পূর্ববর্তী ফাইল", "پچھلی فائل", "上一个文件")

        Add("Следующий файл",
            "Next file", "Наступний файл", "Nächste Datei", "File successivo",
            "Archivo siguiente", "Fichier suivant", "Arquivo seguinte",
            "الملف التالي", "अगली फ़ाइल", "পরবর্তী ফাইল", "اگلی فائل", "下一个文件")

        Add("Случайный файл",
            "Random file", "Випадковий файл", "Zufällige Datei", "File casuale",
            "Archivo aleatorio", "Fichier aléatoire", "Arquivo aleatório",
            "ملف عشوائي", "यादृच्छिक फ़ाइल", "এলোমেলো ফাইল", "بے ترتیب فائل", "随机文件")

        Add("Случайное слайд-шоу",
            "Random slideshow", "Випадкове слайд-шоу", "Zufällige Diaschau",
            "Slideshow casuale", "Pase de diapositivas aleatorio", "Diaporama aléatoire",
            "Apresentação aleatória", "عرض شرائح عشوائي", "यादृच्छिक स्लाइडशो",
            "এলোমেলো স্লাইডশো", "بے ترتیب سلائیڈ شو", "随机幻灯片")

        Add("Слайд-шоу",
            "Slideshow", "Слайд-шоу", "Diashow", "Slideshow", "Pase de diapositivas",
            "Diaporama", "Apresentação", "عرض الشرائح", "स्लाइडशो", "স্লাইডশো",
            "سلائیڈ شو", "幻灯片")

        Add("Настройки..",
            "Settings..", "Налаштування..", "Einstellungen..", "Impostazioni..", "Ajustes..",
            "Paramètres..", "Configurações..", "الإعدادات..", "सेटिंग्स..", "সেটিংস..",
            "ترتیبات..", "设置..")

        Add("Переименовать",
            "Rename", "Перейменувати", "Umbenennen", "Rinomina", "Renombrar", "Renommer",
            "Mudar o nome", "إعادة التسمية", "नाम बदलें", "নাম পরিবর্তন", "نام تبدیل کریں", "重命名")

        Add("Удалить",
            "Delete", "Видалити", "Löschen", "Elimina", "Eliminar", "Supprimer", "Excluir",
            "حذف", "हटाएँ", "মুছুন", "حذف کریں", "删除")

        Add("Перевод в браузере",
            "Translate in browser", "Переклад у браузері", "Im Browser übersetzen",
            "Traduci nel browser", "Traducir en el navegador", "Traduire dans le navigateur",
            "Traduzir no navegador", "الترجمة في المتصفح", "ब्राउज़र में अनुवाद",
            "ব্রাউজারে অনুবাদ", "براؤزر میں ترجمہ", "在浏览器中翻译")

        ' --- status-bar hints -------------------------------------------------------
        ' The jump helpers used to take the Russian and English text side by side; they
        ' now take one key each.

        Add("+10 файлов",
            "+10 files", "+10 файлів", "+10 Dateien", "+10 file", "+10 archivos",
            "+10 fichiers", "+10 arquivos", "+10 ملفات", "+10 फ़ाइलें", "+১০ ফাইল",
            "+10 فائلیں", "+10 个文件")

        Add("-10 файлов",
            "-10 files", "-10 файлів", "-10 Dateien", "-10 file", "-10 archivos",
            "-10 fichiers", "-10 arquivos", "-10 ملفات", "-10 फ़ाइलें", "-১০ ফাইল",
            "-10 فائلیں", "-10 个文件")

        Add("+100 файлов",
            "+100 files", "+100 файлів", "+100 Dateien", "+100 file", "+100 archivos",
            "+100 fichiers", "+100 arquivos", "+100 ملف", "+100 फ़ाइलें", "+১০০ ফাইল",
            "+100 فائلیں", "+100 个文件")

        Add("-100 файлов",
            "-100 files", "-100 файлів", "-100 Dateien", "-100 file", "-100 archivos",
            "-100 fichiers", "-100 arquivos", "-100 ملف", "-100 फ़ाइलें", "-১০০ ফাইল",
            "-100 فائلیں", "-100 个文件")

        Add("+1000 файлов",
            "+1000 files", "+1000 файлів", "+1000 Dateien", "+1000 file", "+1000 archivos",
            "+1000 fichiers", "+1000 arquivos", "+1000 ملف", "+1000 फ़ाइलें", "+১০০০ ফাইল",
            "+1000 فائلیں", "+1000 个文件")

        Add("-1000 файлов",
            "-1000 files", "-1000 файлів", "-1000 Dateien", "-1000 file", "-1000 archivos",
            "-1000 fichiers", "-1000 arquivos", "-1000 ملف", "-1000 फ़ाइलें", "-১০০০ ফাইল",
            "-1000 فائلیں", "-1000 个文件")

        Add("первый файл",
            "first file", "перший файл", "erste Datei", "primo file", "primer archivo",
            "premier fichier", "primeiro arquivo", "الملف الأول", "पहली फ़ाइल",
            "প্রথম ফাইল", "پہلی فائل", "第一个文件")

        Add("последний файл",
            "last file", "останній файл", "letzte Datei", "ultimo file", "último archivo",
            "dernier fichier", "último arquivo", "الملف الأخير", "अंतिम फ़ाइल",
            "শেষ ফাইল", "آخری فائل", "最后一个文件")

        Add("Авто-перевод включён",
            "Auto-translate on", "Автопереклад увімкнено", "Auto-Übersetzung ein",
            "Traduzione automatica attiva", "Traducción automática activada",
            "Traduction automatique activée", "Tradução automática ligada",
            "الترجمة التلقائية مفعّلة", "स्वतः अनुवाद चालू", "স্বয়ংক্রিয় অনুবাদ চালু",
            "خودکار ترجمہ آن", "自动翻译已开启")

        Add("Авто-перевод выключен",
            "Auto-translate off", "Автопереклад вимкнено", "Auto-Übersetzung aus",
            "Traduzione automatica disattivata", "Traducción automática desactivada",
            "Traduction automatique désactivée", "Tradução automática desligada",
            "الترجمة التلقائية متوقفة", "स्वतः अनुवाद बंद", "স্বয়ংক্রিয় অনুবাদ বন্ধ",
            "خودکار ترجمہ بند", "自动翻译已关闭")

        Add("Наложение показано",
            "Overlay shown", "Накладення показано", "Überlagerung eingeblendet",
            "Sovrapposizione mostrata", "Superposición mostrada", "Superposition affichée",
            "Sobreposição mostrada", "تم عرض التراكب", "ओवरले दिखाया गया",
            "ওভারলে দেখানো হয়েছে", "اوورلے دکھایا گیا", "已显示叠加层")

        Add("Наложение скрыто",
            "Overlay hidden", "Накладення приховано", "Überlagerung ausgeblendet",
            "Sovrapposizione nascosta", "Superposición oculta", "Superposition masquée",
            "Sobreposição oculta", "تم إخفاء التراكب", "ओवरले छिपाया गया",
            "ওভারলে লুকানো হয়েছে", "اوورلے چھپایا گیا", "已隐藏叠加层")

        ' --- confirmations that carry a value ---------------------------------------

        Add("Вы уверены, что хотите безвозвратно удалить файл '{0}'? Обратно его уже не уговорить.",
            "Are you sure you want to permanently delete the file '{0}'? There's no talking it back afterwards.",
            "Ви впевнені, що хочете безповоротно видалити файл '{0}'? Назад його вже не вмовити.",
            "Möchten Sie die Datei '{0}' wirklich unwiderruflich löschen? Zurückreden lässt sie sich danach nicht mehr.",
            "Vuoi davvero eliminare definitivamente il file '{0}'? Dopo non lo convinci a tornare.",
            "¿Seguro que quieres borrar definitivamente el archivo '{0}'? Después no hay forma de convencerlo de volver.",
            "Voulez-vous vraiment supprimer définitivement le fichier '{0}' ? Impossible de le faire revenir ensuite.",
            "Tem certeza de que quer excluir definitivamente o arquivo '{0}'? Depois não há como convencê-lo a voltar.",
            "هل تريد بالتأكيد حذف الملف '{0}' نهائيًا؟ لن يعود بعد ذلك مهما أقنعته.",
            "क्या आप वाकई फ़ाइल '{0}' को स्थायी रूप से हटाना चाहते हैं? इसके बाद उसे मनाकर वापस नहीं लाया जा सकता।",
            "আপনি কি নিশ্চিতভাবে '{0}' ফাইলটি স্থায়ীভাবে মুছতে চান? এরপর তাকে আর ফেরানো যাবে না।",
            "کیا آپ واقعی فائل '{0}' کو مستقل طور پر حذف کرنا چاہتے ہیں؟ اس کے بعد اسے واپس نہیں لایا جا سکتا۔",
            "确定要永久删除文件「{0}」吗？之后再怎么劝也回不来了。")

        Add("Вы уверены, что хотите безвозвратно удалить {0} файл(ов)?",
            "Are you sure you want to permanently delete {0} file(s)?",
            "Ви впевнені, що хочете безповоротно видалити {0} файл(ів)?",
            "Möchten Sie {0} Datei(en) wirklich unwiderruflich löschen?",
            "Vuoi davvero eliminare definitivamente {0} file?",
            "¿Seguro que quieres borrar definitivamente {0} archivo(s)?",
            "Voulez-vous vraiment supprimer définitivement {0} fichier(s) ?",
            "Tem certeza de que quer excluir definitivamente {0} arquivo(s)?",
            "هل تريد بالتأكيد حذف {0} ملف نهائيًا؟",
            "क्या आप वाकई {0} फ़ाइल(ें) स्थायी रूप से हटाना चाहते हैं?",
            "আপনি কি নিশ্চিতভাবে {0}টি ফাইল স্থায়ীভাবে মুছতে চান?",
            "کیا آپ واقعی {0} فائل(یں) مستقل طور پر حذف کرنا چاہتے ہیں؟",
            "确定要永久删除 {0} 个文件吗？")

        ' The Recycle Bin question, in the three shapes of R-1 §3.7: to the bin, permanent
        ' because the user said so, and permanent because the target has no bin. The last
        ' one is five separate sentences on purpose - "permanently" without a reason is not
        ' an acceptable message when the reason is the difference between the user's own
        ' gesture and a property of their share (invariant 3).
        Add("Удалить файл '{0}' в Корзину?",
            "Move the file '{0}' to the Recycle Bin?",
            "Перемістити файл '{0}' до Кошика?",
            "Die Datei '{0}' in den Papierkorb verschieben?",
            "Spostare il file '{0}' nel Cestino?",
            "¿Mover el archivo '{0}' a la Papelera?",
            "Déplacer le fichier '{0}' vers la Corbeille ?",
            "Mover o arquivo '{0}' para a Lixeira?",
            "نقل الملف '{0}' إلى سلة المحذوفات؟",
            "फ़ाइल '{0}' को रीसायकल बिन में भेजें?",
            "'{0}' ফাইলটি রিসাইকেল বিনে পাঠাবেন?",
            "فائل '{0}' کو ری سائیکل بن میں بھیجیں؟",
            "将文件「{0}」移到回收站吗？")

        Add("Удалить файл '{0}' безвозвратно, минуя Корзину?",
            "Delete the file '{0}' permanently, past the Recycle Bin?",
            "Видалити файл '{0}' безповоротно, оминаючи Кошик?",
            "Die Datei '{0}' endgültig löschen, am Papierkorb vorbei?",
            "Eliminare definitivamente il file '{0}', senza passare dal Cestino?",
            "¿Borrar definitivamente el archivo '{0}', sin pasar por la Papelera?",
            "Supprimer définitivement le fichier '{0}', sans passer par la Corbeille ?",
            "Excluir definitivamente o arquivo '{0}', sem passar pela Lixeira?",
            "حذف الملف '{0}' نهائيًا دون المرور بسلة المحذوفات؟",
            "फ़ाइल '{0}' को रीसायकल बिन में भेजे बिना स्थायी रूप से हटाएँ?",
            "'{0}' ফাইলটি রিসাইকেল বিন এড়িয়ে স্থায়ীভাবে মুছবেন?",
            "فائل '{0}' کو ری سائیکل بن کے بغیر مستقل طور پر حذف کریں؟",
            "不经回收站，永久删除文件「{0}」吗？")

        Add("Файл '{0}' будет удалён безвозвратно: на сетевом диске Корзины нет.",
            "The file '{0}' will be deleted permanently: a network drive has no Recycle Bin.",
            "Файл '{0}' буде видалено безповоротно: на мережевому диску Кошика немає.",
            "Die Datei '{0}' wird endgültig gelöscht: auf einem Netzlaufwerk gibt es keinen Papierkorb.",
            "Il file '{0}' sarà eliminato definitivamente: su un'unità di rete non esiste il Cestino.",
            "El archivo '{0}' se borrará definitivamente: una unidad de red no tiene Papelera.",
            "Le fichier '{0}' sera supprimé définitivement : un lecteur réseau n'a pas de Corbeille.",
            "O arquivo '{0}' será excluído definitivamente: uma unidade de rede não tem Lixeira.",
            "سيُحذف الملف '{0}' نهائيًا: لا توجد سلة محذوفات على محرك الشبكة.",
            "फ़ाइल '{0}' स्थायी रूप से हट जाएगी: नेटवर्क ड्राइव पर रीसायकल बिन नहीं होता।",
            "'{0}' ফাইলটি স্থায়ীভাবে মুছে যাবে: নেটওয়ার্ক ড্রাইভে রিসাইকেল বিন নেই।",
            "فائل '{0}' مستقل طور پر حذف ہو جائے گی: نیٹ ورک ڈرائیو پر ری سائیکل بن نہیں ہوتا۔",
            "文件「{0}」将被永久删除：网络驱动器没有回收站。")

        Add("Файл '{0}' будет удалён безвозвратно: на съёмном носителе Корзины нет.",
            "The file '{0}' will be deleted permanently: removable media have no Recycle Bin.",
            "Файл '{0}' буде видалено безповоротно: на знімному носії Кошика немає.",
            "Die Datei '{0}' wird endgültig gelöscht: auf einem Wechseldatenträger gibt es keinen Papierkorb.",
            "Il file '{0}' sarà eliminato definitivamente: su un supporto rimovibile non esiste il Cestino.",
            "El archivo '{0}' se borrará definitivamente: un medio extraíble no tiene Papelera.",
            "Le fichier '{0}' sera supprimé définitivement : un support amovible n'a pas de Corbeille.",
            "O arquivo '{0}' será excluído definitivamente: mídias removíveis não têm Lixeira.",
            "سيُحذف الملف '{0}' نهائيًا: لا توجد سلة محذوفات على وسائط قابلة للإزالة.",
            "फ़ाइल '{0}' स्थायी रूप से हट जाएगी: हटाने योग्य मीडिया पर रीसायकल बिन नहीं होता।",
            "'{0}' ফাইলটি স্থায়ীভাবে মুছে যাবে: অপসারণযোগ্য মিডিয়ায় রিসাইকেল বিন নেই।",
            "فائل '{0}' مستقل طور پر حذف ہو جائے گی: ہٹائے جانے والے میڈیا پر ری سائیکل بن نہیں ہوتا۔",
            "文件「{0}」将被永久删除：可移动介质没有回收站。")

        Add("Файл '{0}' будет удалён безвозвратно: Корзина отключена для этого диска.",
            "The file '{0}' will be deleted permanently: the Recycle Bin is switched off for this drive.",
            "Файл '{0}' буде видалено безповоротно: Кошик вимкнено для цього диска.",
            "Die Datei '{0}' wird endgültig gelöscht: der Papierkorb ist für dieses Laufwerk deaktiviert.",
            "Il file '{0}' sarà eliminato definitivamente: il Cestino è disattivato per questa unità.",
            "El archivo '{0}' se borrará definitivamente: la Papelera está desactivada para esta unidad.",
            "Le fichier '{0}' sera supprimé définitivement : la Corbeille est désactivée pour ce lecteur.",
            "O arquivo '{0}' será excluído definitivamente: a Lixeira está desativada para esta unidade.",
            "سيُحذف الملف '{0}' نهائيًا: سلة المحذوفات معطّلة لهذا القرص.",
            "फ़ाइल '{0}' स्थायी रूप से हट जाएगी: इस ड्राइव के लिए रीसायकल बिन बंद है।",
            "'{0}' ফাইলটি স্থায়ীভাবে মুছে যাবে: এই ড্রাইভের জন্য রিসাইকেল বিন বন্ধ।",
            "فائل '{0}' مستقل طور پر حذف ہو جائے گی: اس ڈرائیو کے لیے ری سائیکل بن بند ہے۔",
            "文件「{0}」将被永久删除：此驱动器的回收站已关闭。")

        Add("Файл '{0}' будет удалён безвозвратно: он больше, чем вмещает Корзина.",
            "The file '{0}' will be deleted permanently: it is larger than the Recycle Bin holds.",
            "Файл '{0}' буде видалено безповоротно: він більший, ніж вміщує Кошик.",
            "Die Datei '{0}' wird endgültig gelöscht: sie ist größer, als der Papierkorb fasst.",
            "Il file '{0}' sarà eliminato definitivamente: è più grande della capacità del Cestino.",
            "El archivo '{0}' se borrará definitivamente: es mayor de lo que cabe en la Papelera.",
            "Le fichier '{0}' sera supprimé définitivement : il dépasse la capacité de la Corbeille.",
            "O arquivo '{0}' será excluído definitivamente: é maior do que a Lixeira comporta.",
            "سيُحذف الملف '{0}' نهائيًا: حجمه أكبر مما تتسع له سلة المحذوفات.",
            "फ़ाइल '{0}' स्थायी रूप से हट जाएगी: यह रीसायकल बिन की क्षमता से बड़ी है।",
            "'{0}' ফাইলটি স্থায়ীভাবে মুছে যাবে: এটি রিসাইকেল বিনের ধারণক্ষমতার চেয়ে বড়।",
            "فائل '{0}' مستقل طور پر حذف ہو جائے گی: یہ ری سائیکل بن کی گنجائش سے بڑی ہے۔",
            "文件「{0}」将被永久删除：它超过了回收站的容量。")

        Add("Файл '{0}' будет удалён безвозвратно: это расположение не поддерживает Корзину.",
            "The file '{0}' will be deleted permanently: this location does not support the Recycle Bin.",
            "Файл '{0}' буде видалено безповоротно: це розташування не підтримує Кошик.",
            "Die Datei '{0}' wird endgültig gelöscht: dieser Speicherort unterstützt keinen Papierkorb.",
            "Il file '{0}' sarà eliminato definitivamente: questa posizione non supporta il Cestino.",
            "El archivo '{0}' se borrará definitivamente: esta ubicación no admite la Papelera.",
            "Le fichier '{0}' sera supprimé définitivement : cet emplacement ne prend pas en charge la Corbeille.",
            "O arquivo '{0}' será excluído definitivamente: este local não oferece suporte à Lixeira.",
            "سيُحذف الملف '{0}' نهائيًا: هذا الموقع لا يدعم سلة المحذوفات.",
            "फ़ाइल '{0}' स्थायी रूप से हट जाएगी: यह स्थान रीसायकल बिन का समर्थन नहीं करता।",
            "'{0}' ফাইলটি স্থায়ীভাবে মুছে যাবে: এই অবস্থান রিসাইকেল বিন সমর্থন করে না।",
            "فائل '{0}' مستقل طور پر حذف ہو جائے گی: یہ مقام ری سائیکل بن کی حمایت نہیں کرتا۔",
            "文件「{0}」将被永久删除：此位置不支持回收站。")

        ' The same three shapes for the F3 panel's selection. The environmental reasons
        ' collapse into one sentence here: a list of five reasons under one Yes/No is
        ' noise, and the panel already deletes everything it was given in one go.
        Add("Удалить {0} файл(ов) в Корзину?",
            "Move {0} file(s) to the Recycle Bin?",
            "Перемістити {0} файл(ів) до Кошика?",
            "{0} Datei(en) in den Papierkorb verschieben?",
            "Spostare {0} file nel Cestino?",
            "¿Mover {0} archivo(s) a la Papelera?",
            "Déplacer {0} fichier(s) vers la Corbeille ?",
            "Mover {0} arquivo(s) para a Lixeira?",
            "نقل {0} ملف إلى سلة المحذوفات؟",
            "{0} फ़ाइल(ें) रीसायकल बिन में भेजें?",
            "{0}টি ফাইল রিসাইকেল বিনে পাঠাবেন?",
            "{0} فائل(یں) ری سائیکل بن میں بھیجیں؟",
            "将 {0} 个文件移到回收站吗？")

        Add("Удалить {0} файл(ов) безвозвратно, минуя Корзину?",
            "Delete {0} file(s) permanently, past the Recycle Bin?",
            "Видалити {0} файл(ів) безповоротно, оминаючи Кошик?",
            "{0} Datei(en) endgültig löschen, am Papierkorb vorbei?",
            "Eliminare definitivamente {0} file, senza passare dal Cestino?",
            "¿Borrar definitivamente {0} archivo(s), sin pasar por la Papelera?",
            "Supprimer définitivement {0} fichier(s), sans passer par la Corbeille ?",
            "Excluir definitivamente {0} arquivo(s), sem passar pela Lixeira?",
            "حذف {0} ملف نهائيًا دون المرور بسلة المحذوفات؟",
            "{0} फ़ाइल(ें) रीसायकल बिन में भेजे बिना स्थायी रूप से हटाएँ?",
            "{0}টি ফাইল রিসাইকেল বিন এড়িয়ে স্থায়ীভাবে মুছবেন?",
            "{0} فائل(یں) ری سائیکل بن کے بغیر مستقل طور پر حذف کریں؟",
            "不经回收站，永久删除 {0} 个文件吗？")

        Add("{0} файл(ов) будет удалено безвозвратно: Корзина здесь недоступна.",
            "{0} file(s) will be deleted permanently: there is no Recycle Bin here.",
            "{0} файл(ів) буде видалено безповоротно: Кошик тут недоступний.",
            "{0} Datei(en) werden endgültig gelöscht: hier gibt es keinen Papierkorb.",
            "{0} file saranno eliminati definitivamente: qui non c'è il Cestino.",
            "{0} archivo(s) se borrarán definitivamente: aquí no hay Papelera.",
            "{0} fichier(s) seront supprimés définitivement : il n'y a pas de Corbeille ici.",
            "{0} arquivo(s) serão excluídos definitivamente: aqui não há Lixeira.",
            "سيُحذف {0} ملف نهائيًا: لا توجد سلة محذوفات هنا.",
            "{0} फ़ाइल(ें) स्थायी रूप से हट जाएँगी: यहाँ रीसायकल बिन नहीं है।",
            "{0}টি ফাইল স্থায়ীভাবে মুছে যাবে: এখানে রিসাইকেল বিন নেই।",
            "{0} فائل(یں) مستقل طور پر حذف ہو جائیں گی: یہاں ری سائیکل بن نہیں ہے۔",
            "{0} 个文件将被永久删除：这里没有回收站。")

        Add("Вы уверены, что хотите {0} {1} файл(ов) в '{2}'?",
            "Are you sure you want to {0} {1} file(s) to '{2}'?",
            "Ви впевнені, що хочете {0} {1} файл(ів) до '{2}'?",
            "Möchten Sie wirklich {1} Datei(en) nach '{2}' {0}?",
            "Vuoi davvero {0} {1} file in '{2}'?",
            "¿Seguro que quieres {0} {1} archivo(s) en '{2}'?",
            "Voulez-vous vraiment {0} {1} fichier(s) vers '{2}' ?",
            "Tem certeza de que quer {0} {1} arquivo(s) para '{2}'?",
            "هل تريد بالتأكيد {0} {1} ملف إلى '{2}'؟",
            "क्या आप वाकई {1} फ़ाइल(ें) '{2}' में {0} चाहते हैं?",
            "আপনি কি নিশ্চিতভাবে {1}টি ফাইল '{2}'-এ {0} চান?",
            "کیا آپ واقعی {1} فائل(یں) '{2}' میں {0} چاہتے ہیں؟",
            "确定要将 {1} 个文件{0}到「{2}」吗？")

        Add("Не удалось обработать {0}: {1}",
            "Failed to process {0}: {1}", "Не вдалося обробити {0}: {1}",
            "{0} konnte nicht verarbeitet werden: {1}", "Impossibile elaborare {0}: {1}",
            "No se pudo procesar {0}: {1}", "Impossible de traiter {0} : {1}",
            "Não foi possível processar {0}: {1}", "تعذّرت معالجة {0}: {1}",
            "{0} संसाधित नहीं हो सका: {1}", "{0} প্রক্রিয়া করা যায়নি: {1}",
            "{0} پر عمل نہ ہو سکا: {1}", "无法处理 {0}：{1}")

        Add("{0} из {1} файлов обработано.",
            "{0} of {1} files processed.", "{0} з {1} файлів оброблено.",
            "{0} von {1} Dateien verarbeitet.", "{0} di {1} file elaborati.",
            "{0} de {1} archivos procesados.", "{0} fichier(s) sur {1} traités.",
            "{0} de {1} arquivos processados.", "تمت معالجة {0} من {1} ملفًا.",
            "{1} में से {0} फ़ाइलें संसाधित हुईं।", "{1}টির মধ্যে {0}টি ফাইল প্রক্রিয়া হয়েছে।",
            "{1} میں سے {0} فائلیں پروسیس ہوئیں۔", "已处理 {1} 个文件中的 {0} 个。")

        Add("Сначала укажите каталог с медиафайлами.. Программа хороша, но не телепат.",
            "First point me at a folder with media files.. Great app, but not a mind reader.",
            "Спершу вкажіть каталог з медіафайлами.. Програма гарна, але не телепат.",
            "Zeigen Sie mir zuerst einen Ordner mit Mediendateien.. Gutes Programm, aber kein Gedankenleser.",
            "Prima indica una cartella con file multimediali.. Ottimo programma, ma non legge nel pensiero.",
            "Primero indícame una carpeta con archivos multimedia.. Buena aplicación, pero no adivina el pensamiento.",
            "Indiquez d'abord un dossier contenant des médias.. Excellente application, mais pas télépathe.",
            "Indique primeiro uma pasta com arquivos de mídia.. Ótimo aplicativo, mas não lê pensamentos.",
            "أشِر أولاً إلى مجلد يحتوي على ملفات وسائط.. البرنامج جيد، لكنه لا يقرأ الأفكار.",
            "पहले मीडिया फ़ाइलों वाला फ़ोल्डर बताइए.. कार्यक्रम अच्छा है, पर मन नहीं पढ़ सकता।",
            "প্রথমে মিডিয়া ফাইল আছে এমন একটি ফোল্ডার দেখান.. প্রোগ্রামটি ভালো, তবে মন পড়তে পারে না।",
            "پہلے میڈیا فائلوں والا فولڈر بتائیں.. پروگرام اچھا ہے، مگر ذہن نہیں پڑھ سکتا۔",
            "请先指定一个含有媒体文件的文件夹.. 程序很好，但不会读心。")

        Add("Медиа- и файловый менеджер: просмотр и сортировка фото и видео одной клавишей, работа с файлами в папках, на серверах и устройствах." & vbCrLf & "Версия {0}",
            "A media and file manager: view and sort photos and videos with one key, manage files in folders, on servers and on devices." & vbCrLf & "Version {0}",
            "Медіа- та файловий менеджер: перегляд і сортування фото та відео однією клавішею, робота з файлами в папках, на серверах і пристроях." & vbCrLf & "Версія {0}",
            "Medien- und Dateimanager: Fotos und Videos mit einer Taste ansehen und sortieren, Dateien in Ordnern, auf Servern und auf Geräten verwalten." & vbCrLf & "Version {0}",
            "Gestore di media e file: visualizza e ordina foto e video con un tasto, gestisci i file in cartelle, su server e su dispositivi." & vbCrLf & "Versione {0}",
            "Gestor de medios y archivos: ve y ordena fotos y vídeos con una tecla, gestiona archivos en carpetas, en servidores y en dispositivos." & vbCrLf & "Versión {0}",
            "Gestionnaire de médias et fichiers : affichez et triez photos et vidéos d'une touche, gérez les fichiers dans des dossiers, sur des serveurs et sur des appareils." & vbCrLf & "Version {0}",
            "Gerenciador de mídia e arquivos: veja e organize fotos e vídeos com uma tecla, gerencie arquivos em pastas, em servidores e em dispositivos." & vbCrLf & "Versão {0}",
            "مدير وسائط وملفات: اعرض الصور والفيديو ورتّبها بمفتاح واحد، وأدِر الملفات في المجلدات وعلى الخوادم والأجهزة." & vbCrLf & "الإصدار {0}",
            "मीडिया और फ़ाइल मैनेजर: एक कुंजी से फ़ोटो और वीडियो देखें और छाँटें, फ़ोल्डरों, सर्वरों और उपकरणों पर फ़ाइलें प्रबंधित करें।" & vbCrLf & "संस्करण {0}",
            "মিডিয়া ও ফাইল ম্যানেজার: এক কী-তে ছবি ও ভিডিও দেখুন ও সাজান, ফোল্ডার, সার্ভার ও ডিভাইসে ফাইল পরিচালনা করুন।" & vbCrLf & "সংস্করণ {0}",
            "میڈیا اور فائل مینیجر: ایک کلید سے تصاویر اور ویڈیو دیکھیں اور ترتیب دیں، فولڈرز، سرورز اور آلات پر فائلیں منظم کریں۔" & vbCrLf & "ورژن {0}",
            "媒体与文件管理器：一键查看并整理照片和视频，管理文件夹、服务器和设备上的文件。" & vbCrLf & "版本 {0}")

        ' --- optional runtimes downloaded on demand ---------------------------------

        Add("OCR не установлен",
            "OCR not installed", "OCR не встановлено", "OCR nicht installiert", "OCR non installato",
            "OCR no instalado", "OCR non installé", "OCR não instalado",
            "لم يُثبَّت OCR", "OCR स्थापित नहीं है", "OCR ইনস্টল করা নেই", "OCR انسٹال نہیں", "未安装 OCR")

        Add("VLC не установлен, открываю внешний плеер",
            "VLC not installed, opening external player", "VLC не встановлено, відкриваю зовнішній плеєр",
            "VLC nicht installiert, externer Player wird geöffnet",
            "VLC non installato, apro il lettore esterno",
            "VLC no instalado, abriendo el reproductor externo",
            "VLC non installé, ouverture du lecteur externe",
            "VLC não instalado, a abrir o leitor externo",
            "لم يُثبَّت VLC، سيتم فتح مشغّل خارجي",
            "VLC स्थापित नहीं है, बाहरी प्लेयर खोला जा रहा है",
            "VLC ইনস্টল করা নেই, বাহ্যিক প্লেয়ার খোলা হচ্ছে",
            "VLC انسٹال نہیں، بیرونی پلیئر کھولا جا رہا ہے", "未安装 VLC，正在打开外部播放器")

        Add("OCR-движок ещё не установлен. Скачать и установить его сейчас?",
            "The OCR runtime is not installed yet. Download and install it now?",
            "Рушій OCR ще не встановлено. Завантажити й встановити його зараз?",
            "Die OCR-Laufzeit ist noch nicht installiert. Jetzt herunterladen und installieren?",
            "Il runtime OCR non è ancora installato. Scaricarlo e installarlo ora?",
            "El motor de OCR aún no está instalado. ¿Descargarlo e instalarlo ahora?",
            "Le moteur OCR n'est pas encore installé. Le télécharger et l'installer maintenant ?",
            "O mecanismo de OCR ainda não está instalado. Baixar e instalar agora?",
            "لم يُثبَّت محرك OCR بعد. هل تريد تنزيله وتثبيته الآن؟",
            "OCR इंजन अभी स्थापित नहीं है। इसे अभी डाउनलोड करके स्थापित करें?",
            "OCR ইঞ্জিন এখনও ইনস্টল করা হয়নি। এখনই ডাউনলোড করে ইনস্টল করবেন?",
            "OCR انجن ابھی انسٹال نہیں۔ کیا اسے ابھی ڈاؤن لوڈ کر کے انسٹال کریں؟",
            "尚未安装 OCR 引擎。现在下载并安装吗？")

        Add("Поддержка VLC ещё не установлена. Скачать и установить её сейчас?",
            "VLC support is not installed yet. Download and install it now?",
            "Підтримку VLC ще не встановлено. Завантажити й встановити її зараз?",
            "Die VLC-Unterstützung ist noch nicht installiert. Jetzt herunterladen und installieren?",
            "Il supporto VLC non è ancora installato. Scaricarlo e installarlo ora?",
            "La compatibilidad con VLC aún no está instalada. ¿Descargarla e instalarla ahora?",
            "La prise en charge de VLC n'est pas encore installée. La télécharger et l'installer maintenant ?",
            "O suporte a VLC ainda não está instalado. Baixar e instalar agora?",
            "لم يُثبَّت دعم VLC بعد. هل تريد تنزيله وتثبيته الآن؟",
            "VLC समर्थन अभी स्थापित नहीं है। इसे अभी डाउनलोड करके स्थापित करें?",
            "VLC সমর্থন এখনও ইনস্টল করা হয়নি। এখনই ডাউনলোড করে ইনস্টল করবেন?",
            "VLC سپورٹ ابھی انسٹال نہیں۔ کیا اسے ابھی ڈاؤن لوڈ کر کے انسٹال کریں؟",
            "尚未安装 VLC 支持。现在下载并安装吗？")

        ' Named and handed over, never run (ticket 037 Ф-3.3): {0} is OCR or VLC, {1} the
        ' runtime's bitness (x64/x86), which must match the viewer process, not Windows.
        Add("Для {0} нужен Microsoft Visual C++ Redistributable ({1}), а на этом компьютере его нет. Это установщик Microsoft, и права администратора он запрашивает сам, поэтому программа его не запускает. Скачать его с сайта Microsoft в браузере? Запустите скачанный файл, затем повторите попытку.",
            "{0} needs the Microsoft Visual C++ Redistributable ({1}), and this computer does not have it. It is Microsoft's installer and asks for administrator rights itself, so this program does not run it. Download it from Microsoft in your browser? Run the downloaded file, then try again.",
            "Для {0} потрібен Microsoft Visual C++ Redistributable ({1}), а на цьому комп'ютері його немає. Це інсталятор Microsoft, і права адміністратора він запитує сам, тому програма його не запускає. Завантажити його із сайту Microsoft у браузері? Запустіть завантажений файл, потім спробуйте ще раз.",
            "{0} benötigt das Microsoft Visual C++ Redistributable ({1}), und auf diesem Computer fehlt es. Es ist ein Installer von Microsoft und fragt selbst nach Administratorrechten, deshalb startet dieses Programm ihn nicht. Jetzt im Browser von Microsoft herunterladen? Führen Sie die heruntergeladene Datei aus und versuchen Sie es dann erneut.",
            "{0} richiede il Microsoft Visual C++ Redistributable ({1}), che su questo computer manca. È un programma di installazione di Microsoft e chiede da sé i diritti di amministratore, quindi questo programma non lo avvia. Scaricarlo dal sito di Microsoft nel browser? Eseguite il file scaricato, poi riprovate.",
            "{0} necesita el Microsoft Visual C++ Redistributable ({1}), y este equipo no lo tiene. Es un instalador de Microsoft que pide por sí mismo permisos de administrador, así que este programa no lo ejecuta. ¿Descargarlo desde el sitio de Microsoft en el navegador? Ejecuta el archivo descargado y vuelve a intentarlo.",
            "{0} nécessite le Microsoft Visual C++ Redistributable ({1}), absent de cet ordinateur. C'est un programme d'installation de Microsoft qui demande lui-même les droits administrateur, ce programme ne le lance donc pas. Le télécharger depuis le site de Microsoft dans le navigateur ? Lancez le fichier téléchargé, puis réessayez.",
            "{0} requer o Microsoft Visual C++ Redistributable ({1}), que não está instalado neste computador. É um instalador da Microsoft que pede os direitos de administrador por conta própria, por isso este programa não o executa. Baixá-lo do site da Microsoft no navegador? Execute o arquivo baixado e tente novamente.",
            "يحتاج {0} إلى Microsoft Visual C++ Redistributable ({1})، وهو غير موجود على هذا الكمبيوتر. إنه مثبّت من Microsoft يطلب صلاحيات المسؤول بنفسه، لذلك لا يشغّله هذا البرنامج. هل تريد تنزيله من موقع Microsoft في المتصفح؟ شغّل الملف الذي نزّلته ثم حاول مرة أخرى.",
            "{0} के लिए Microsoft Visual C++ Redistributable ({1}) चाहिए, और यह इस कंप्यूटर पर नहीं है। यह Microsoft का इंस्टॉलर है और प्रशासक अधिकार ख़ुद माँगता है, इसलिए यह प्रोग्राम उसे नहीं चलाता। क्या इसे ब्राउज़र में Microsoft की साइट से डाउनलोड करें? डाउनलोड की गई फ़ाइल चलाएँ, फिर दोबारा कोशिश करें।",
            "{0}-এর জন্য Microsoft Visual C++ Redistributable ({1}) প্রয়োজন, আর এই কম্পিউটারে তা নেই। এটি Microsoft-এর ইনস্টলার এবং প্রশাসক অধিকার নিজেই চায়, তাই এই প্রোগ্রাম এটি চালায় না। ব্রাউজারে Microsoft-এর সাইট থেকে এটি ডাউনলোড করবেন? ডাউনলোড করা ফাইলটি চালান, তারপর আবার চেষ্টা করুন।",
            "{0} کے لیے Microsoft Visual C++ Redistributable ({1}) درکار ہے، اور یہ اس کمپیوٹر پر نہیں ہے۔ یہ Microsoft کا انسٹالر ہے جو ایڈمنسٹریٹر حقوق خود مانگتا ہے، اس لیے یہ پروگرام اسے نہیں چلاتا۔ کیا اسے براؤزر میں Microsoft کی سائٹ سے ڈاؤن لوڈ کریں؟ ڈاؤن لوڈ کی گئی فائل چلائیں، پھر دوبارہ کوشش کریں۔",
            "{0} 需要 Microsoft Visual C++ Redistributable（{1}），而这台电脑上没有。它是 Microsoft 的安装程序，会自己请求管理员权限，所以本程序不运行它。要在浏览器中从 Microsoft 网站下载吗？运行下载的文件后再试一次。")

        Add("Не удалось подготовить {0}.",
            "Could not prepare {0}.", "Не вдалося підготувати {0}.", "{0} konnte nicht vorbereitet werden.",
            "Impossibile preparare {0}.", "No se pudo preparar {0}.", "Impossible de préparer {0}.",
            "Não foi possível preparar {0}.", "تعذّر تجهيز {0}.", "{0} तैयार नहीं किया जा सका।",
            "{0} প্রস্তুত করা যায়নি।", "{0} تیار نہ کیا جا سکا۔", "无法准备 {0}。")

        ' Result of "register as the default viewer/player". {0} count, {1} the list.
        Add("Успешно зарегистрировано {0} форматов:" & vbCrLf & "{1}" & vbCrLf & vbCrLf & "Изменения применены для текущего пользователя.",
            "{0} formats registered:" & vbCrLf & "{1}" & vbCrLf & vbCrLf & "Changes applied for the current user.",
            "Успішно зареєстровано {0} форматів:" & vbCrLf & "{1}" & vbCrLf & vbCrLf & "Зміни застосовано для поточного користувача.",
            "{0} Formate registriert:" & vbCrLf & "{1}" & vbCrLf & vbCrLf & "Die Änderungen gelten für den aktuellen Benutzer.",
            "{0} formati registrati:" & vbCrLf & "{1}" & vbCrLf & vbCrLf & "Le modifiche valgono per l'utente corrente.",
            "{0} formatos registrados:" & vbCrLf & "{1}" & vbCrLf & vbCrLf & "Los cambios se aplican al usuario actual.",
            "{0} formats enregistrés :" & vbCrLf & "{1}" & vbCrLf & vbCrLf & "Les modifications s'appliquent à l'utilisateur actuel.",
            "{0} formatos registrados:" & vbCrLf & "{1}" & vbCrLf & vbCrLf & "As alterações se aplicam ao usuário atual.",
            "تم تسجيل {0} صيغة:" & vbCrLf & "{1}" & vbCrLf & vbCrLf & "طُبِّقت التغييرات على المستخدم الحالي.",
            "{0} प्रारूप पंजीकृत:" & vbCrLf & "{1}" & vbCrLf & vbCrLf & "परिवर्तन वर्तमान उपयोगकर्ता पर लागू हैं।",
            "{0}টি ফরম্যাট নিবন্ধিত:" & vbCrLf & "{1}" & vbCrLf & vbCrLf & "পরিবর্তনগুলি বর্তমান ব্যবহারকারীর জন্য প্রযোজ্য।",
            "{0} فارمیٹس رجسٹر ہو گئے:" & vbCrLf & "{1}" & vbCrLf & vbCrLf & "تبدیلیاں موجودہ صارف پر لاگو ہیں۔",
            "已注册 {0} 种格式：" & vbCrLf & "{1}" & vbCrLf & vbCrLf & "更改已应用于当前用户。")

        ' --- ticket 125: painted menus, panels and their accessible words ----------------

        ' The words of a screen reader for what pressing an item does (the default action).
        Add("Переключить",
            "Toggle", "Перемкнути", "Umschalten", "Attiva/disattiva", "Alternar", "Basculer",
            "Alternar", "تبديل", "टॉगल करें", "টগল করুন", "ٹوگل کریں", "切换")
        Add("Нажать",
            "Press", "Натиснути", "Drücken", "Premi", "Pulsar", "Appuyer",
            "Pressionar", "اضغط", "दबाएँ", "চাপুন", "دبائیں", "按下")

        ' The sort button: the order in words, an arrow after it says the direction (125 UX-304).
        Add("Дата",
            "Date", "Дата", "Datum", "Data", "Fecha", "Date",
            "Data", "التاريخ", "दिनांक", "তারিখ", "تاریخ", "日期")
        Add("Случайно",
            "Random", "Випадково", "Zufällig", "Casuale", "Aleatorio", "Aléatoire",
            "Aleatório", "عشوائي", "यादृच्छिक", "এলোমেলো", "بے ترتیب", "随机")
        Add("Имя по числам",
            "Name (numeric)", "Ім'я за числами", "Name (numerisch)", "Nome (numerico)", "Nombre (numérico)", "Nom (numérique)",
            "Nome (numérico)", "الاسم (رقمي)", "नाम (संख्यात्मक)", "নাম (সংখ্যাগত)", "نام (عددی)", "名称（按数字）")

        ' Rows of the shared "File" block of both media menus (125 UX-324, UX-330).
        Add("Нечего отменять",
            "Nothing to undo", "Нічого скасовувати", "Nichts rückgängig zu machen", "Niente da annullare", "Nada que deshacer", "Rien à annuler",
            "Nada para desfazer", "لا شيء للتراجع عنه", "पूर्ववत करने के लिए कुछ नहीं", "পূর্বাবস্থায় ফেরানোর কিছু নেই", "واپس کرنے کے لیے کچھ نہیں", "没有可撤销的操作")
        Add("Показать в проводнике",
            "Show in Explorer", "Показати в Провіднику", "Im Explorer anzeigen", "Mostra in Esplora risorse", "Mostrar en el Explorador", "Afficher dans l'Explorateur",
            "Mostrar no Explorador", "إظهار في مستكشف الملفات", "एक्सप्लोरर में दिखाएँ", "এক্সপ্লোরারে দেখান", "ایکسپلورر میں دکھائیں", "在资源管理器中显示")
        Add("Недоступно для аудио и прямых трансляций",
            "Not available for audio and live streams", "Недоступно для аудіо та прямих трансляцій", "Für Audio und Livestreams nicht verfügbar",
            "Non disponibile per audio e dirette", "No disponible para audio ni emisiones en directo", "Indisponible pour l'audio et les diffusions en direct",
            "Indisponível para áudio e transmissões em direto", "غير متاح للصوت والبث المباشر", "ऑडियो और लाइव स्ट्रीम के लिए उपलब्ध नहीं",
            "অডিও এবং লাইভ স্ট্রিমের জন্য উপলব্ধ নয়", "آڈیو اور لائیو سٹریمز کے لیے دستیاب نہیں", "不适用于音频和直播流")

        ' The animation-to-video action: named by the catalog's canonical name of action.convert-to-video
        ' (ICON-SET rule 3, specification 183): «Преобразовать в видео» / "Convert to video" /
        ' «Перетворити на відео». English and Ukrainian are the record's own words; the other ten are this
        ' product's, until a proposal names them (rule 3, languages beyond the three authored ones). The
        ' tooltip says what it converts and that the original goes away (125 UX-312); the row and the
        ' button look destructive. The same wording is the button's caption, accessible name and overflow line.
        Add("Преобразовать в видео",
            "Convert to video", "Перетворити на відео", "In Video umwandeln", "Converti in video", "Convertir a vídeo", "Convertir en vidéo",
            "Converter em vídeo", "تحويل إلى فيديو", "वीडियो में बदलें", "ভিডিওতে রূপান্তর করুন", "ویڈیو میں تبدیل کریں", "转换为视频")
        Add("Преобразовать в видео..",
            "Convert to video..", "Перетворити на відео..", "In Video umwandeln..", "Converti in video..", "Convertir a vídeo..", "Convertir en vidéo..",
            "Converter em vídeo..", "تحويل إلى فيديو..", "वीडियो में बदलें..", "ভিডিওতে রূপান্তর করুন..", "ویڈیو میں تبدیل کریں..", "转换为视频..")

        ' The folder box's tooltip: what its right button opens (125 UX-306).
        Add("Правая кнопка - меню: папка, файл, архив, ресурсы, раздача",
            "Right button - menu: folder, file, archive, resources, sharing", "Права кнопка - меню: папка, файл, архів, ресурси, роздача",
            "Rechte Taste - Menü: Ordner, Datei, Archiv, Ressourcen, Freigabe", "Tasto destro - menu: cartella, file, archivio, risorse, condivisione",
            "Botón derecho - menú: carpeta, archivo, archivo comprimido, recursos, compartir", "Clic droit - menu : dossier, fichier, archive, ressources, partage",
            "Botão direito - menu: pasta, arquivo, arquivo compactado, recursos, compartilhamento", "الزر الأيمن - قائمة: المجلد، الملف، الأرشيف، الموارد، المشاركة",
            "दायाँ बटन - मेनू: फ़ोल्डर, फ़ाइल, संग्रह, संसाधन, साझाकरण", "ডান বোতাম - মেনু: ফোল্ডার, ফাইল, আর্কাইভ, রিসোর্স, শেয়ারিং",
            "دایاں بٹن - مینو: فولڈر، فائل، آرکائیو، وسائل، شیئرنگ", "右键 - 菜单：文件夹、文件、压缩包、资源、共享")

        ' The panels' windows, for assistive technology (125 UX-313g).
        Add("Панель инструментов, строка 1",
            "Toolbar, row 1", "Панель інструментів, рядок 1", "Symbolleiste, Zeile 1", "Barra degli strumenti, riga 1", "Barra de herramientas, fila 1", "Barre d'outils, ligne 1",
            "Barra de ferramentas, linha 1", "شريط الأدوات، الصف 1", "टूलबार, पंक्ति 1", "টুলবার, সারি ১", "ٹول بار، قطار 1", "工具栏，第 1 行")
        Add("Панель инструментов, строка 2",
            "Toolbar, row 2", "Панель інструментів, рядок 2", "Symbolleiste, Zeile 2", "Barra degli strumenti, riga 2", "Barra de herramientas, fila 2", "Barre d'outils, ligne 2",
            "Barra de ferramentas, linha 2", "شريط الأدوات، الصف 2", "टूलबार, पंक्ति 2", "টুলবার, সারি ২", "ٹول بار، قطار 2", "工具栏，第 2 行")
        Add("Строка состояния",
            "Status bar", "Рядок стану", "Statusleiste", "Barra di stato", "Barra de estado", "Barre d'état",
            "Barra de status", "شريط الحالة", "स्थिति पट्टी", "স্ট্যাটাস বার", "اسٹیٹس بار", "状态栏")

        ' The panel size that makes every target 44 px (125 Q125-4): for a touch screen or a pen.
        Add("Крупные цели (касание)",
            "Large targets (touch)", "Великі цілі (дотик)", "Große Ziele (Touch)", "Bersagli grandi (tocco)", "Objetivos grandes (táctil)", "Grandes cibles (tactile)",
            "Alvos grandes (toque)", "أهداف كبيرة (لمس)", "बड़े लक्ष्य (स्पर्श)", "বড় লক্ষ্য (স্পর্শ)", "بڑے ہدف (ٹچ)", "大触控目标（触摸）")
        ' The delete row's tooltip: what the plain key does and what the permanent one does (125 UX-330).
        Add("В Корзину. {0} - безвозвратно, минуя Корзину",
            "To the Recycle Bin. {0} - permanently, bypassing the Recycle Bin", "У Кошик. {0} - назавжди, повз Кошик",
            "In den Papierkorb. {0} - endgültig, am Papierkorb vorbei", "Nel Cestino. {0} - definitivamente, senza passare dal Cestino",
            "A la Papelera. {0} - de forma permanente, sin pasar por la Papelera", "Vers la Corbeille. {0} - définitivement, sans passer par la Corbeille",
            "Para a Lixeira. {0} - permanentemente, sem passar pela Lixeira", "إلى سلة المحذوفات. {0} - نهائيًا دون المرور بسلة المحذوفات",
            "रीसायकल बिन में। {0} - स्थायी रूप से, रीसायकल बिन को छोड़कर", "রিসাইকেল বিনে। {0} - স্থায়ীভাবে, রিসাইকেল বিন এড়িয়ে",
            "ری سائیکل بن میں۔ {0} - مستقل طور پر، ری سائیکل بن کو چھوڑ کر", "移入回收站。{0} - 永久删除，绕过回收站")

    End Sub

End Class
