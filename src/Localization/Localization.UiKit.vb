#If Not NETFRAMEWORK Then
Option Strict On

Partial Public NotInheritable Class Localization

    Private Shared Sub AddUiKitStrings()
        Add("Введите PIN-код",
            "Enter the PIN", "Введіть PIN-код", "Geben Sie die PIN ein",
            "Inserisci il PIN", "Introduce el PIN", "Saisissez le code PIN",
            "Digite o PIN", "أدخل رمز PIN", "पिन डालें",
            "পিন লিখুন", "پن درج کریں", "请输入 PIN")
        Add("Фильтр",
            "Filter", "Фільтр", "Filter",
            "Filtro", "Filtro", "Filtre",
            "Filtro", "تصفية", "फ़िल्टर",
            "ফিল্টার", "فلٹر", "筛选")
        Add("Выбрано {0} из {1}",
            "Selected {0} of {1}", "Вибрано {0} з {1}", "{0} von {1} ausgewählt",
            "{0} di {1} selezionati", "{0} de {1} seleccionados", "{0} sélectionnés sur {1}",
            "{0} de {1} selecionados", "تم اختيار {0} من {1}", "{1} में से {0} चुने गए",
            "{1}টির মধ্যে {0}টি নির্বাচিত", "{1} میں سے {0} منتخب", "已选 {0} 项，共 {1} 项")
        Add("Выбрано элементов: {0}",
            "Items selected: {0}", "Вибрано елементів: {0}", "Ausgewählte Elemente: {0}",
            "Elementi selezionati: {0}", "Elementos seleccionados: {0}", "Éléments sélectionnés : {0}",
            "Itens selecionados: {0}", "العناصر المحددة: {0}", "चुने गए आइटम: {0}",
            "নির্বাচিত আইটেম: {0}", "منتخب آئٹمز: {0}", "已选项目：{0}")
        Add("Не удалось загрузить список.",
            "The list could not be loaded.", "Не вдалося завантажити список.", "Die Liste konnte nicht geladen werden.",
            "Impossibile caricare l'elenco.", "No se pudo cargar la lista.", "Impossible de charger la liste.",
            "Não foi possível carregar a lista.", "تعذر تحميل القائمة.", "सूची लोड नहीं हो सकी।",
            "তালিকাটি লোড করা যায়নি।", "فہرست لوڈ نہیں ہو سکی۔", "无法加载列表。")
        Add("Сведения",
            "Details", "Відомості", "Details",
            "Dettagli", "Detalles", "Détails",
            "Detalhes", "التفاصيل", "विवरण",
            "বিবরণ", "تفصیلات", "详细信息")
        Add("Таблица",
            "Table", "Таблиця", "Tabelle",
            "Tabella", "Tabla", "Tableau",
            "Tabela", "جدول", "तालिका",
            "সারণি", "جدول", "表格")
        Add("Плитка",
            "Tiles", "Плитки", "Kacheln",
            "Riquadri", "Mosaicos", "Mosaïques",
            "Blocos", "تجانبات", "टाइलें",
            "টাইল", "ٹائلیں", "平铺")
        Add("Повторите ввод",
            "Type it again", "Введіть ще раз", "Erneut eingeben",
            "Digita di nuovo", "Escríbelo de nuevo", "Saisissez à nouveau",
            "Digite novamente", "أعد الإدخال", "फिर से दर्ज करें",
            "আবার লিখুন", "دوبارہ درج کریں", "请再次输入")
        Add("Значения не совпадают.",
            "The two entries do not match.", "Значення не збігаються.", "Die beiden Eingaben stimmen nicht überein.",
            "I due valori non coincidono.", "Los dos valores no coinciden.", "Les deux saisies ne correspondent pas.",
            "Os dois valores não coincidem.", "القيمتان غير متطابقتين.", "दोनों प्रविष्टियाँ मेल नहीं खातीं।",
            "দুটি মান মেলেনি।", "دونوں اندراجات آپس میں نہیں ملتے۔", "两次输入不一致。")
        Add("Минимальная длина: {0}.",
            "Minimum length: {0}.", "Мінімальна довжина: {0}.", "Mindestlänge: {0}.",
            "Lunghezza minima: {0}.", "Longitud mínima: {0}.", "Longueur minimale : {0}.",
            "Comprimento mínimo: {0}.", "الحد الأدنى للطول: {0}.", "न्यूनतम लंबाई: {0}।",
            "সর্বনিম্ন দৈর্ঘ্য: {0}।", "کم از کم لمبائی: {0}۔", "最短长度：{0}。")
        Add("Действует ещё {0}",
            "Valid for another {0}", "Дійсне ще {0}", "Noch {0} gültig",
            "Valido per altri {0}", "Válido durante {0} más", "Valide encore {0}",
            "Válido por mais {0}", "صالح لمدة {0} إضافية", "अगले {0} तक मान्य",
            "আরও {0} পর্যন্ত বৈধ", "مزید {0} کے لیے مؤثر", "剩余有效时间：{0}")
        Add("Скопировано",
            "Copied", "Скопійовано", "Kopiert",
            "Copiato", "Copiado", "Copié",
            "Copiado", "تم النسخ", "कॉपी किया गया",
            "কপি করা হয়েছে", "کاپی ہو گیا", "已复制")
        Add("Загрузка..",
            "Loading..", "Завантаження..", "Wird geladen..",
            "Caricamento..", "Cargando..", "Chargement..",
            "Carregando..", "جارٍ التحميل..", "लोड हो रहा है..",
            "লোড হচ্ছে..", "لوڈ ہو رہا ہے..", "正在加载..")
        Add("Применить",
            "Apply", "Застосувати", "Übernehmen",
            "Applica", "Aplicar", "Appliquer",
            "Aplicar", "تطبيق", "लागू करें",
            "প্রয়োগ করুন", "لاگو کریں", "应用")
        Add("Повторить",
            "Retry", "Повторити", "Wiederholen",
            "Riprova", "Reintentar", "Réessayer",
            "Tentar novamente", "إعادة المحاولة", "पुनः प्रयास करें",
            "পুনরায় চেষ্টা করুন", "دوبارہ کوشش کریں", "重试")
        Add("Столбцы..",
            "Columns..", "Стовпці..", "Spalten..",
            "Colonne..", "Columnas..", "Colonnes..",
            "Colunas..", "الأعمدة..", "स्तंभ..",
            "কলাম..", "کالم..", "列..")
        Add("Ничего не найдено",
            "Nothing found", "Нічого не знайдено", "Nichts gefunden",
            "Nessun risultato", "No se encontró nada", "Aucun résultat",
            "Nada encontrado", "لم يتم العثور على شيء", "कुछ नहीं मिला",
            "কিছু পাওয়া যায়নি", "کچھ نہیں ملا", "未找到任何内容")
        Add("открывает окно",
            "opens a window", "відкриває вікно", "öffnet ein Fenster",
            "apre una finestra", "abre una ventana", "ouvre une fenêtre",
            "abre uma janela", "يفتح نافذة", "एक विंडो खोलता है",
            "একটি উইন্ডো খোলে", "ایک ونڈو کھولتا ہے", "打开一个窗口")
        Add("Не применено",
            "Not applied", "Не застосовано", "Nicht übernommen",
            "Non applicato", "Sin aplicar", "Non appliqué",
            "Não aplicado", "غير مطبّق", "लागू नहीं किया गया",
            "প্রয়োগ করা হয়নি", "لاگو نہیں کیا گیا", "尚未应用")
        Add("Не удалось выполнить действие.",
            "Could not complete the action.", "Не вдалося виконати дію.", "Die Aktion konnte nicht ausgeführt werden.",
            "Impossibile completare l'azione.", "No se pudo completar la acción.", "Impossible d'exécuter l'action.",
            "Não foi possível concluir a ação.", "تعذّر إكمال الإجراء.", "कार्रवाई पूरी नहीं हो सकी।",
            "কাজটি সম্পন্ন করা যায়নি।", "کارروائی مکمل نہیں ہو سکی۔", "无法完成该操作。")
        Add("Справка по странице (F1)",
            "Help for this page (F1)", "Довідка для сторінки (F1)", "Hilfe zu dieser Seite (F1)",
            "Guida per questa pagina (F1)", "Ayuda de esta página (F1)", "Aide sur cette page (F1)",
            "Ajuda desta página (F1)", "تعليمات هذه الصفحة (F1)", "इस पृष्ठ की सहायता (F1)",
            "এই পৃষ্ঠার সহায়তা (F1)", "اس صفحے کی مدد (F1)", "此页面的帮助 (F1)")
        Add("Поиск (Ctrl+F)",
            "Search (Ctrl+F)", "Пошук (Ctrl+F)", "Suchen (Ctrl+F)",
            "Cerca (Ctrl+F)", "Buscar (Ctrl+F)", "Rechercher (Ctrl+F)",
            "Pesquisar (Ctrl+F)", "بحث (Ctrl+F)", "खोजें (Ctrl+F)",
            "অনুসন্ধান (Ctrl+F)", "تلاش (Ctrl+F)", "搜索 (Ctrl+F)")
        Add("Очистить поиск",
            "Clear search", "Очистити пошук", "Suche löschen",
            "Cancella ricerca", "Borrar búsqueda", "Effacer la recherche",
            "Limpar pesquisa", "مسح البحث", "खोज साफ़ करें",
            "অনুসন্ধান মুছুন", "تلاش صاف کریں", "清除搜索")
        Add("Открывает окно «{0}»",
            "Opens the «{0}» window", "Відкриває вікно «{0}»", "Öffnet das Fenster «{0}»",
            "Apre la finestra «{0}»", "Abre la ventana «{0}»", "Ouvre la fenêtre «{0}»",
            "Abre a janela «{0}»", "يفتح النافذة «{0}»", "विंडो «{0}» खोलता है",
            "«{0}» উইন্ডো খোলে", "ونڈو «{0}» کھولتا ہے", "打开窗口「{0}」")
        Add("Разделы",
            "Sections", "Розділи", "Bereiche",
            "Sezioni", "Secciones", "Sections",
            "Seções", "الأقسام", "अनुभाग",
            "বিভাগ", "حصے", "分区")
        Add("Ширина списка разделов",
            "Width of the section list", "Ширина списку розділів", "Breite der Abschnittsliste",
            "Larghezza dell'elenco delle sezioni", "Ancho de la lista de secciones", "Largeur de la liste des sections",
            "Largura da lista de seções", "عرض قائمة الأقسام", "अनुभाग सूची की चौड़ाई",
            "বিভাগ তালিকার প্রস্থ", "حصوں کی فہرست کی چوڑائی", "分区列表宽度")
        ' Slice 03-P row strings (8 new rows; 4 others reuse existing viewer rows).
        Add("необязательно",
            "optional", "необов'язково", "optional",
            "facoltativo", "opcional", "facultatif",
            "opcional", "اختياري", "वैकल्पिक",
            "ঐচ্ছিক", "اختیاری", "可选")
        Add("Нажмите сочетание клавиш..",
            "Press a key combination..", "Натисніть сполучення клавіш..", "Tastenkombination drücken..",
            "Premi una combinazione di tasti..", "Pulse una combinación de teclas..", "Appuyez sur une combinaison de touches..",
            "Pressione uma combinação de teclas..", "اضغط على مجموعة مفاتيح..", "कुंजी संयोजन दबाएँ..",
            "কী সমন্বয় চাপুন..", "کلیدوں کا مجموعہ دبائیں..", "请按下组合键..")
        Add("задан",
            "set", "задано", "gesetzt",
            "impostato", "definido", "défini",
            "definido", "معيَّن", "सेट है",
            "সেট করা আছে", "مقرر ہے", "已设置")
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
        Add("Значение не распознано",
            "Value not recognized", "Значення не розпізнано", "Wert nicht erkannt",
            "Valore non riconosciuto", "Valor no reconocido", "Valeur non reconnue",
            "Valor não reconhecido", "القيمة غير معروفة", "मान पहचाना नहीं गया",
            "মান শনাক্ত করা যায়নি", "قدر پہچانی نہیں گئی", "无法识别该值")
        Add("Отменить изменения",
            "Discard changes", "Скасувати зміни", "Änderungen verwerfen",
            "Annulla modifiche", "Descartar cambios", "Annuler les modifications",
            "Descartar alterações", "تجاهل التغييرات", "परिवर्तन रद्द करें",
            "পরিবর্তন বাতিল করুন", "تبدیلیاں منسوخ کریں", "放弃更改")
        Add("Ограничено",
            "Restricted", "Обмежено", "Eingeschränkt",
            "Limitato", "Restringido", "Restreint",
            "Restrito", "مقيَّد", "प्रतिबंधित",
            "সীমাবদ্ধ", "محدود", "受限")
        ' FMSWIN-0478 (spec 22 viewer questions and password dialogs).
        Add("Отправка журналов",
            "Sending the logs", "Надсилання журналів", "Protokolle senden",
            "Invio dei registri", "Envío de registros", "Envoi des journaux",
            "Envio de registros", "إرسال السجلات", "लॉग भेजना",
            "লগ পাঠানো", "لاگز بھیجنا", "发送日志")
        Add("Открыть ссылку во внешней программе?",
            "Open the link in an external program?", "Відкрити посилання у зовнішній програмі?", "Den Link in einem externen Programm öffnen?",
            "Aprire il collegamento in un programma esterno?", "¿Abrir el enlace en un programa externo?", "Ouvrir le lien dans un programme externe ?",
            "Abrir o link em um programa externo?", "هل تريد فتح الرابط في برنامج خارجي؟", "क्या लिंक को बाहरी प्रोग्राम में खोलें?",
            "লিঙ্কটি কি বাহ্যিক প্রোগ্রামে খুলবেন?", "کیا لنک کو بیرونی پروگرام میں کھولیں؟", "在外部程序中打开此链接？")
        Add("Открыть страницу",
            "Open the page", "Відкрити сторінку", "Seite öffnen",
            "Apri la pagina", "Abrir la página", "Ouvrir la page",
            "Abrir a página", "فتح الصفحة", "पृष्ठ खोलें",
            "পৃষ্ঠা খুলুন", "صفحہ کھولیں", "打开页面")
        Add("Установить бесплатный перевод изображения в браузере (doc-html-translate)?",
            "Install free in-browser image translation (doc-html-translate)?", "Встановити безкоштовний переклад зображення у браузері (doc-html-translate)?", "Kostenlose Bildübersetzung im Browser installieren (doc-html-translate)?",
            "Installare la traduzione gratuita delle immagini nel browser (doc-html-translate)?", "¿Instalar la traducción gratuita de imágenes en el navegador (doc-html-translate)?", "Installer la traduction gratuite d'images dans le navigateur (doc-html-translate) ?",
            "Instalar a tradução gratuita de imagens no navegador (doc-html-translate)?", "هل تريد تثبيت ترجمة الصور المجانية في المتصفح (doc-html-translate)؟", "क्या ब्राउज़र में निःशुल्क छवि अनुवाद (doc-html-translate) इंस्टॉल करें?",
            "ব্রাউজারে বিনামূল্যে ছবি অনুবাদ (doc-html-translate) ইনস্টল করবেন?", "کیا براؤزر میں مفت تصویری ترجمہ (doc-html-translate) انسٹال کریں؟", "安装免费的浏览器内图像翻译（doc-html-translate）？")
        Add("Установить через winget.",
            "Install via winget.", "Встановити через winget.", "Über winget installieren.",
            "Installa tramite winget.", "Instalar mediante winget.", "Installer via winget.",
            "Instalar via winget.", "التثبيت عبر winget.", "winget के माध्यम से इंस्टॉल करें।",
            "winget-এর মাধ্যমে ইনস্টল করুন।", "winget کے ذریعے انسٹال کریں۔", "通过 winget 安装。")
        Add("Открыть страницу в магазине приложений.",
            "Open the page in the app store.", "Відкрити сторінку в магазині застосунків.", "Die Seite im App Store öffnen.",
            "Apri la pagina nello store delle app.", "Abrir la página en la tienda de aplicaciones.", "Ouvrir la page dans le magasin d'applications.",
            "Abrir a página na loja de aplicativos.", "فتح الصفحة في متجر التطبيقات.", "ऐप स्टोर में पृष्ठ खोलें।",
            "অ্যাপ স্টোরে পৃষ্ঠাটি খুলুন।", "ایپ اسٹور میں صفحہ کھولیں۔", "在应用商店中打开页面。")
        Add("Страница загрузит картинки, стили и шрифты с этих адресов:",
            "The page will load images, styles, and fonts from these addresses:", "Сторінка завантажить зображення, стилі та шрифти з цих адрес:", "Die Seite lädt Bilder, Stile und Schriftarten von diesen Adressen:",
            "La pagina caricherà immagini, stili e caratteri da questi indirizzi:", "La página cargará imágenes, estilos y fuentes desde estas direcciones:", "La page chargera des images, des styles et des polices depuis ces adresses :",
            "A página carregará imagens, estilos e fontes destes endereços:", "ستقوم الصفحة بتحميل الصور والأنماط والخطوط من هذه العناوين:", "पृष्ठ इन पतों से छवियाँ, शैलियाँ और फ़ॉन्ट लोड करेगा:",
            "পৃষ্ঠাটি এই ঠিকানাগুলি থেকে ছবি, শৈলী এবং ফন্ট লোড করবে:", "صفحہ ان پتوں سے تصاویر، طرز اور فونٹس لوڈ کرے گا:", "页面将从以下地址加载图片、样式和字体：")
        Add("Эти серверы увидят адреса ресурсов и ваш IP-адрес. Скрипты по-прежнему не выполняются. Разрешение действует до закрытия страницы.",
            "These servers will see the resource addresses and your IP address. Scripts still do not run. Permission lasts until the page is closed.", "Ці сервери побачать адреси ресурсів і вашу IP-адресу. Скрипти й надалі не виконуються. Дозвіл діє до закриття сторінки.", "Diese Server sehen die Ressourcenadressen und Ihre IP-Adresse. Skripte werden weiterhin nicht ausgeführt. Die Erlaubnis gilt bis zum Schließen der Seite.",
            "Questi server vedranno gli indirizzi delle risorse e il tuo indirizzo IP. Gli script continuano a non essere eseguiti. L'autorizzazione dura fino alla chiusura della pagina.", "Estos servidores verán las direcciones de los recursos y su dirección IP. Los scripts siguen sin ejecutarse. El permiso dura hasta que se cierre la página.", "Ces serveurs verront les adresses des ressources et votre adresse IP. Les scripts ne s'exécutent toujours pas. L'autorisation reste valable jusqu'à la fermeture de la page.",
            "Estes servidores verão os endereços dos recursos e o seu endereço IP. Os scripts continuam sem ser executados. A permissão vale até fechar a página.", "ستطلع هذه الخوادم على عناوين الموارد وعنوان IP الخاص بك. لا تزال البرامج النصية لا تعمل. يستمر الإذن حتى إغلاق الصفحة.", "ये सर्वर संसाधन पते और आपका IP पता देख पाएंगे। स्क्रिप्ट अभी भी नहीं चलती हैं। अनुमति पृष्ठ बंद होने तक रहती है।",
            "এই সার্ভারগুলি রিসোর্সের ঠিকানা এবং আপনার IP ঠিকানা দেখতে পাবে। স্ক্রিপ্ট এখনও চলে না। পৃষ্ঠা বন্ধ না হওয়া পর্যন্ত অনুমতি কার্যকর থাকবে।", "یہ سرورز وسائل کے پتے اور آپ کا IP پتہ دیکھ سکیں گے۔ اسکرپٹس اب بھی نہیں چلتے۔ اجازت صفحہ بند ہونے تک برقرار رہتی ہے۔", "这些服务器将看到资源地址和您的 IP 地址。脚本仍不会运行。权限在关闭页面前有效。")
        Add("Успешно зарегистрировано {0} форматов:",
            "Successfully registered {0} formats:", "Успішно зареєстровано {0} форматів:", "{0} Formate erfolgreich registriert:",
            "{0} formati registrati correttamente:", "Se registraron correctamente {0} formatos:", "{0} formats enregistrés avec succès :",
            "{0} formatos registrados com sucesso:", "تم تسجيل {0} تنسيقات بنجاح:", "{0} प्रारूप सफलतापूर्वक पंजीकृत किए गए:",
            "{0}টি ফর্ম্যাট সফলভাবে নিবন্ধিত হয়েছে:", "{0} فارمیٹس کامیابی سے رجسٹر ہو گئے:", "已成功注册 {0} 种格式：")
        Add("Изменения применены для текущего пользователя.",
            "Changes have been applied for the current user.", "Зміни застосовано для поточного користувача.", "Änderungen wurden für den aktuellen Benutzer übernommen.",
            "Le modifiche sono state applicate per l'utente corrente.", "Los cambios se han aplicado para el usuario actual.", "Les modifications ont été appliquées pour l'utilisateur actuel.",
            "As alterações foram aplicadas para o usuário atual.", "تم تطبيق التغييرات للمستخدم الحالي.", "वर्तमान उपयोगकर्ता के लिए परिवर्तन लागू कर दिए गए हैं।",
            "বর্তমান ব্যবহারকারীর জন্য পরিবর্তনগুলি প্রয়োগ করা হয়েছে।", "موجودہ صارف کے لیے تبدیلیاں لاگو کر دی گئی ہیں۔", "更改已应用于当前用户。")
        Add("Скачать",
            "Download", "Завантажити", "Herunterladen",
            "Scarica", "Descargar", "Télécharger",
            "Baixar", "تنزيل", "डाउनलोड करें",
            "ডাউনলোড করুন", "ڈاؤن لوڈ کریں", "下载")
        Add("Открыть папку",
            "Open the folder", "Відкрити папку", "Ordner öffnen",
            "Apri la cartella", "Abrir la carpeta", "Ouvrir le dossier",
            "Abrir a pasta", "فتح المجلد", "फ़ोल्डर खोलें",
            "ফোল্ডার খুলুন", "فولڈر کھولیں", "打开文件夹")
        Add("Открыть страницу загрузки",
            "Open the download page", "Відкрити сторінку завантаження", "Download-Seite öffnen",
            "Apri la pagina di download", "Abrir la página de descarga", "Ouvrir la page de téléchargement",
            "Abrir a página de download", "فتح صفحة التنزيل", "डाउनलोड पृष्ठ खोलें",
            "ডাউনলোড পৃষ্ঠা খুলুন", "ڈاؤن لوڈ صفحہ کھولیں", "打开下载页面")
        Add("Компонент общего доступа не установлен ({0}).",
            "The sharing component is not installed ({0}).", "Компонент спільного доступу не встановлено ({0}).", "Die Freigabekomponente ist nicht installiert ({0}).",
            "Il componente di condivisione non è installato ({0}).", "El componente para compartir no está instalado ({0}).", "Le composant de partage n'est pas installé ({0}).",
            "O componente de compartilhamento não está instalado ({0}).", "مكوّن المشاركة غير مثبّت ({0}).", "साझाकरण घटक इंस्टॉल नहीं है ({0})।",
            "শেয়ারিং উপাদানটি ইনস্টল করা নেই ({0})।", "شیئرنگ جزو انسٹال نہیں ہے ({0})۔", "未安装共享组件（{0}）。")
        Add("Он входит в полный установщик: запустите его поверх текущей версии - настройки сохранятся.",
            "It is included in the full installer: run it over the current version - your settings will be kept.", "Він входить до повного встановлювача: запустіть його поверх поточної версії - налаштування збережуться.", "Sie ist im vollständigen Installationsprogramm enthalten: Führen Sie es über der aktuellen Version aus - Ihre Einstellungen bleiben erhalten.",
            "È incluso nel programma di installazione completo: eseguilo sopra la versione corrente - le impostazioni verranno mantenute.", "Se incluye en el instalador completo: ejecútelo sobre la versión actual - se conservarán los ajustes.", "Il est inclus dans l'installateur complet : lancez-le par-dessus la version actuelle - vos paramètres seront conservés.",
            "Ele está incluído no instalador completo: execute-o sobre a versão atual - suas configurações serão mantidas.", "وهو مضمّن في المثبّت الكامل: شغّله فوق الإصدار الحالي - ستُحفظ إعداداتك.", "यह पूर्ण इंस्टॉलर में शामिल है: इसे वर्तमान संस्करण के ऊपर चलाएँ - आपकी सेटिंग्स सुरक्षित रहेंगी।",
            "এটি সম্পূর্ণ ইনস্টলারে অন্তর্ভুক্ত রয়েছে: বর্তমান সংস্করণের উপরে এটি চালান - আপনার সেটিংস সংরক্ষিত থাকবে।", "یہ مکمل انسٹالر میں شامل ہے: اسے موجودہ ورژن کے اوپر چلائیں - آپ کی ترتیبات محفوظ رہیں گی۔", "它包含在完整安装程序中：直接在当前版本上运行即可，您的设置将会保留。")
        Add("Доверять",
            "Trust", "Довіряти", "Vertrauen",
            "Considera attendibile", "Confiar", "Faire confiance",
            "Confiar", "الوثوق", "भरोसा करें",
            "বিশ্বাস করুন", "اعتماد کریں", "信任")
        Add("Этот сервер программе ещё незнаком: {0}. Сверьте отпечаток его ключа с тем, который вам дал владелец сервера (в Share Manager он показан рядом с адресом). Доверять этому серверу и запомнить его ключ?",
            "This server is not yet known to the program: {0}. Compare its key fingerprint with the one given to you by the server owner (in Share Manager it is shown next to the address). Trust this server and remember its key?", "Цей сервер ще незнайомий програмі: {0}. Звірте відбиток його ключа з тим, який вам надав власник сервера (у Share Manager його показано поруч з адресою). Довіряти цьому серверу та запам'ятати його ключ?", "Dieser Server ist dem Programm noch nicht bekannt: {0}. Vergleichen Sie den Fingerabdruck seines Schlüssels mit dem vom Serverbesitzer erhaltenen (im Share Manager wird er neben der Adresse angezeigt). Diesem Server vertrauen und seinen Schlüssel merken?",
            "Questo server non è ancora noto al programma: {0}. Confronta l'impronta della sua chiave con quella fornita dal proprietario del server (in Share Manager è mostrata accanto all'indirizzo). Fidarsi di questo server e memorizzare la sua chiave?", "Este servidor aún no es conocido por el programa: {0}. Compare la huella de su clave con la que le proporcionó el propietario del servidor (en Share Manager se muestra junto a la dirección). ¿Confiar en este servidor y recordar su clave?", "Ce serveur est encore inconnu du programme : {0}. Comparez l'empreinte de sa clé avec celle fournie par le propriétaire du serveur (dans Share Manager, elle apparaît à côté de l'adresse). Faire confiance à ce serveur et mémoriser sa clé ?",
            "Este servidor ainda não é conhecido pelo programa: {0}. Compare a impressão digital da chave com a fornecida pelo proprietário do servidor (no Share Manager ela aparece ao lado do endereço). Confiar neste servidor e lembrar sua chave?", "هذا الخادم غير معروف للبرنامج بعد: {0}. قارن بصمة مفتاحه بالبصمة التي أعطاك إياها مالك الخادم (في Share Manager تظهر بجانب العنوان). هل تثق بهذا الخادم وتحفظ مفتاحه؟", "यह सर्वर अभी प्रोग्राम के लिए अनजान है: {0}। इसकी कुंजी के फ़िंगरप्रिंट की तुलना सर्वर मालिक द्वारा दिए गए फ़िंगरप्रिंट से करें (Share Manager में यह पते के बगल में दिखता है)। क्या इस सर्वर पर भरोसा करें और इसकी कुंजी याद रखें?",
            "এই সার্ভারটি প্রোগ্রামের কাছে এখনও অজানা: {0}। সার্ভারের মালিক আপনাকে যে ফিংগারপ্রিন্ট দিয়েছেন তার সাথে এর কী ফিংগারপ্রিন্ট মিলিয়ে নিন (Share Manager-এ এটি ঠিকানার পাশে দেখানো হয়)। এই সার্ভারকে বিশ্বাস করবেন এবং এর কী মনে রাখবেন?", "یہ سرور ابھی پروگرام کے لیے نامعلوم ہے: {0}۔ اس کی کلید کے فنگر پرنٹ کا موازنہ سرور کے مالک کے دیے ہوئے فنگر پرنٹ سے کریں (Share Manager میں یہ پتے کے ساتھ دکھایا جاتا ہے)۔ کیا اس سرور پر اعتماد کریں اور اس کی کلید یاد رکھیں؟", "程序尚不认识此服务器：{0}。请将其密钥指纹与服务器所有者提供给您的指纹进行核对（在 Share Manager 中显示在地址旁边）。信任此服务器并记住其密钥？")
        Add("Отпечаток ключа: {0}",
            "Key fingerprint: {0}", "Відбиток ключа: {0}", "Schlüsselfingerabdruck: {0}",
            "Impronta della chiave: {0}", "Huella de la clave: {0}", "Empreinte de la clé : {0}",
            "Impressão digital da chave: {0}", "بصمة المفتاح: {0}", "कुंजी फ़िंगरप्रिंट: {0}",
            "কী ফিংগারপ্রিন্ট: {0}", "کلید کا فنگر پرنٹ: {0}", "密钥指纹：{0}")
        Add("Установка компонента Windows",
            "Installing a Windows component", "Встановлення компонента Windows", "Windows-Komponente installieren",
            "Installazione componente di Windows", "Instalación de un componente de Windows", "Installation d'un composant Windows",
            "Instalação de componente do Windows", "تثبيت مكوّن Windows", "Windows घटक इंस्टॉल करना",
            "Windows উপাদান ইনস্টল করা", "Windows جزو انسٹال کرنا", "安装 Windows 组件")
        Add("Открыть всё равно",
            "Open anyway", "Відкрити все одно", "Trotzdem öffnen",
            "Apri comunque", "Abrir de todos modos", "Ouvrir quand même",
            "Abrir mesmo assim", "فتح على أي حال", "फिर भी खोलें",
            "তবুও খুলুন", "بہر حال کھولیں", "仍然打开")
        Add("PIN-код",
            "PIN", "PIN-код", "PIN",
            "PIN", "PIN", "Code PIN",
            "PIN", "رمز PIN", "पिन",
            "পিন", "پن", "PIN")
        ' --- FMSWIN-0484 (23-M): file panel dialogs ---
        Add("Переместить сюда",
            "Move here", "Перемістити сюди", "Hierher verschieben",
            "Sposta qui", "Mover aquí", "Déplacer ici",
            "Mover para cá", "نقل إلى هنا", "यहाँ ले जाएँ",
            "এখানে সরান", "یہاں منتقل کریں", "移动到此处")
        Add("Копировать сюда",
            "Copy here", "Копіювати сюди", "Hierher kopieren",
            "Copia qui", "Copiar aquí", "Copier ici",
            "Copiar para cá", "نسخ إلى هنا", "यहाँ कॉपी करें",
            "এখানে অনুলিপি করুন", "یہاں کاپی کریں", "复制到此处")
        Add("Создать",
            "Create", "Створити", "Erstellen",
            "Crea", "Crear", "Créer",
            "Criar", "إنشاء", "बनाएँ",
            "তৈরি করুন", "بنائیں", "创建")
        Add("Оригиналы удаляются только после того, как архив записан и прочитан обратно; по одному, не рекурсивно",
            "Originals are deleted only after the archive has been written and read back; one at a time, not recursively",
            "Оригінали видаляються лише після того, як архів записано й прочитано назад; по одному, не рекурсивно",
            "Originale werden erst gelöscht, nachdem das Archiv geschrieben und zurückgelesen wurde; einzeln, nicht rekursiv",
            "Gli originali vengono eliminati solo dopo che l'archivio è stato scritto e riletto; uno alla volta, non in modo ricorsivo",
            "Los originales se eliminan solo después de escribir el archivo comprimido y volver a leerlo; uno por uno, sin recursividad",
            "Les originaux ne sont supprimés qu'après écriture et relecture de l'archive ; un par un, sans récursivité",
            "Os originais só são excluídos depois que o arquivo compactado é gravado e lido de volta; um por vez, sem recursão",
            "لا تُحذف الملفات الأصلية إلا بعد كتابة الأرشيف وقراءته من جديد؛ ملفاً ملفاً، دون تكرار على المجلدات",
            "मूल फ़ाइलें तभी हटाई जाती हैं जब संग्रह लिखकर दोबारा पढ़ लिया गया हो; एक-एक करके, पुनरावर्ती रूप से नहीं",
            "আর্কাইভ লেখা ও আবার পড়ে যাচাই করার পরেই মূল ফাইল মোছা হয়; একটি করে, পুনরাবৃত্তভাবে নয়",
            "اصل فائلیں صرف تب حذف ہوتی ہیں جب آرکائیو لکھ کر دوبارہ پڑھ لیا جائے؛ ایک ایک کر کے، بازگشتی طور پر نہیں",
            "只有在压缩包写入并读回验证后才删除原文件；逐个删除，不递归")
        Add("Сюда записать нельзя: выберите другую папку",
            "Cannot write here: choose another folder", "Сюди записати не можна: виберіть іншу папку",
            "Hier kann nicht geschrieben werden: wählen Sie einen anderen Ordner",
            "Qui non è possibile scrivere: scegli un'altra cartella", "Aquí no se puede escribir: elija otra carpeta",
            "Impossible d'écrire ici : choisissez un autre dossier", "Não é possível gravar aqui: escolha outra pasta",
            "لا يمكن الكتابة هنا: اختر مجلداً آخر", "यहाँ लिखा नहीं जा सकता: कोई दूसरा फ़ोल्डर चुनें",
            "এখানে লেখা যাবে না: অন্য ফোল্ডার বেছে নিন", "یہاں لکھا نہیں جا سکتا: کوئی دوسرا فولڈر منتخب کریں", "无法写入此处：请选择其他文件夹")
        Add("Эта трансляция защищена паролем.",
            "This broadcast is protected by a password.", "Ця трансляція захищена паролем.", "Diese Übertragung ist durch ein Passwort geschützt.",
            "Questa trasmissione è protetta da password.", "Esta transmisión está protegida con contraseña.", "Cette diffusion est protégée par un mot de passe.",
            "Esta transmissão é protegida por senha.", "هذا البث محمي بكلمة مرور.", "यह प्रसारण पासवर्ड से सुरक्षित है।",
            "এই সম্প্রচারটি পাসওয়ার্ড দ্বারা সুরক্ষিত।", "یہ نشریات پاس ورڈ سے محفوظ ہے۔", "此广播受密码保护。")
        ' --- FMSWIN-0479 (22-G): Exchange account dialogs ---
        Add("Сервер",
            "Server", "Сервер", "Server",
            "Server", "Servidor", "Serveur",
            "Servidor", "الخادم", "सर्वर",
            "সার্ভার", "سرور", "服务器")
        Add("Учётная запись",
            "Account", "Обліковий запис", "Konto",
            "Account", "Cuenta", "Compte",
            "Conta", "الحساب", "खाता",
            "অ্যাকাউন্ট", "اکاؤنٹ", "账户")
        Add("Что включить",
            "What to include", "Що включити", "Was einbeziehen",
            "Che cosa includere", "Qué incluir", "Ce qu'il faut inclure",
            "O que incluir", "ما الذي يجب تضمينه", "क्या शामिल करें",
            "কী অন্তর্ভুক্ত করবেন", "کیا شامل کریں", "包含哪些内容")
        ' --- Stage 22-E, 22-H1, 22-H2: Report, live-open and doc-convert dialogs ---
        Add("В отчёте нет файлов.",
            "The report has no files.", "У звіті немає файлів.", "Der Bericht enthält keine Dateien.",
            "Il rapporto non contiene file.", "El informe no contiene archivos.", "Le rapport ne contient aucun fichier.",
            "O relatório não tem arquivos.", "لا يحتوي التقرير على ملفات.", "रिपोर्ट में कोई फ़ाइल नहीं है।",
            "প্রতিবেদনে কোনো ফাইল নেই।", "رپورٹ میں کوئی فائل نہیں ہے۔", "报告中没有文件。")
        Add("Недавних трансляций нет.",
            "No recent broadcasts.", "Нещодавніх трансляцій немає.", "Keine kürzlichen Übertragungen.",
            "Nessuna trasmissione recente.", "No hay transmisiones recientes.", "Aucune diffusion récente.",
            "Nenhuma transmissão recente.", "لا توجد عمليات بث حديثة.", "कोई हालिया प्रसारण नहीं है।",
            "কোনো সাম্প্রতিক সম্প্রচার নেই।", "کوئی حالیہ نشریات نہیں ہیں۔", "没有最近的广播。")
        Add("Выполнить",
            "Run", "Виконати", "Ausführen",
            "Esegui", "Ejecutar", "Exécuter",
            "Executar", "تشغيل", "चलाएँ",
            "চালান", "چلائیں", "运行")
        ' --- Stage 23-H, 23-I: File panel (one pane and places tree) ---
        Add("Список просмотра и файловый менеджер: места слева, файлы справа, получатели внизу",
            "Viewing list and file manager: places on the left, files on the right, recipients below",
            "Список перегляду і файловий менеджер: місця ліворуч, файли праворуч, отримувачі знизу",
            "Ansichtsliste und Dateimanager: Orte links, Dateien rechts, Empfänger unten",
            "Elenco di visualizzazione e gestore file: posizioni a sinistra, file a destra, destinatari in basso",
            "Lista de visualización y gestor de archivos: lugares a la izquierda, archivos a la derecha, destinatarios abajo",
            "Liste de visualisation et gestionnaire de fichiers : emplacements à gauche, fichiers à droite, destinataires en bas",
            "Lista de visualização e gerenciador de arquivos: locais à esquerda, arquivos à direita, destinatários abaixo",
            "قائمة العرض ومدير الملفات: الأماكن على اليسار، والملفات على اليمين، والمستلمون في الأسفل",
            "दृश्य सूची और फ़ाइल प्रबंधक: बाईं ओर स्थान, दाईं ओर फ़ाइलें, नीचे प्राप्तकर्ता",
            "দর্শনের তালিকা ও ফাইল ম্যানেজার: বামে স্থান, ডানে ফাইল, নিচে প্রাপক",
            "مشاہدہ فہرست اور فائل مینیجر: بائیں جانب مقامات، دائیں جانب فائلیں، نیچے وصول کنندگان",
            "查看列表与文件管理器：左侧为位置，右侧为文件，下方为目标文件夹")
        Add("Доступно в местах, а не в списке просмотра",
            "Available in places, not in the viewing list",
            "Доступно в місцях, а не у списку перегляду",
            "In Orten verfügbar, nicht in der Ansichtsliste",
            "Disponibile nelle posizioni, non nell'elenco di visualizzazione",
            "Disponible en lugares, no en la lista de visualización",
            "Disponible dans les emplacements, pas dans la liste de visualisation",
            "Disponível nos locais, não na lista de visualização",
            "متاح في الأماكن وليس في قائمة العرض",
            "स्थानों में उपलब्ध है, दृश्य सूची में नहीं",
            "স্থানগুলোতে উপলব্ধ, দর্শনের তালিকায় নয়",
            "مقامات میں دستیاب ہے، مشاہدہ فہرست میں نہیں",
            "仅在位置中可用，不适用于查看列表")
        Add("Список просмотра",
            "Viewing list", "Список перегляду", "Ansichtsliste",
            "Elenco di visualizzazione", "Lista de visualización", "Liste de visualisation",
            "Lista de visualização", "قائمة العرض", "दृश्य सूची",
            "দর্শনের তালিকা", "مشاہدہ فہرست", "查看列表")
        Add("Этот компьютер",
            "This computer", "Цей комп'ютер", "Dieser Computer",
            "Questo computer", "Este equipo", "Cet ordinateur",
            "Este computador", "هذا الكمبيوتر", "यह कंप्यूटर",
            "এই কম্পিউটার", "یہ کمپیوٹر", "此电脑")
        Add("Устройства обновляются..",
            "Updating devices..", "Пристрої оновлюються..", "Geräte werden aktualisiert..",
            "Aggiornamento dei dispositivi..", "Actualizando dispositivos..", "Mise à jour des appareils..",
            "Atualizando dispositivos..", "جارٍ تحديث الأجهزة..", "डिवाइस अपडेट हो रहे हैं..",
            "ডিভাইস আপডেট হচ্ছে..", "ڈیوائسز اپ ڈیٹ ہو رہی ہیں..", "正在更新设备..")
        Add("Список просмотра пуст",
            "The viewing list is empty", "Список перегляду порожній", "Die Ansichtsliste ist leer",
            "L'elenco di visualizzazione è vuoto", "La lista de visualización está vacía", "La liste de visualisation est vide",
            "A lista de visualização está vazia", "قائمة العرض فارغة", "दृश्य सूची खाली है",
            "দর্শনের তালিকা খালি", "مشاہدہ فہرست خالی ہے", "查看列表为空")
        Add("Вырезать",
            "Cut", "Вирізати", "Ausschneiden",
            "Taglia", "Cortar", "Couper",
            "Recortar", "قص", "काटें",
            "কাটুন", "کاٹیں", "剪切")
        Add("Порядок просмотра",
            "Viewing order", "Порядок перегляду", "Anzeigereihenfolge",
            "Ordine di visualizzazione", "Orden de visualización", "Ordre de visualisation",
            "Ordem de visualização", "ترتيب العرض", "देखने का क्रम",
            "দেখার ক্রম", "دیکھنے کی ترتیب", "查看顺序")
        Add("Буфер пуст",
            "The clipboard is empty", "Буфер порожній", "Die Zwischenablage ist leer",
            "Gli appunti sono vuoti", "El portapapeles está vacío", "Le presse-papiers est vide",
            "A área de transferência está vazia", "الحافظة فارغة", "क्लिपबोर्ड खाली है",
            "ক্লিপবোর্ড খালি", "کلپ بورڈ خالی ہے", "剪贴板为空")
        Add("Недоступно в этом окне",
            "Not available in this window", "Недоступно в цьому вікні", "In diesem Fenster nicht verfügbar",
            "Non disponibile in questa finestra", "No disponible en esta ventana", "Non disponible dans cette fenêtre",
            "Não disponível nesta janela", "غير متاح في هذه النافذة", "इस विंडो में उपलब्ध नहीं",
            "এই উইন্ডোতে উপলভ্য নয়", "اس ونڈو میں دستیاب نہیں", "在此窗口中不可用")
        Add("В другую панель",
            "To the other pane", "В іншу панель", "In den anderen Bereich",
            "Nell'altro riquadro", "Al otro panel", "Vers l'autre volet",
            "Para o outro painel", "إلى اللوحة الأخرى", "दूसरे पैनल में",
            "অন্য প্যানেলে", "دوسرے پینل میں", "到另一窗格")
        Add("Две панели",
            "Two panes", "Дві панелі", "Zwei Bereiche",
            "Due riquadri", "Dos paneles", "Deux volets",
            "Dois painéis", "لوحتان", "दो पैनल",
            "দুটি প্যানেল", "دو پینل", "双窗格")
        Add("Сменить вид",
            "Change the view", "Змінити вигляд", "Ansicht wechseln",
            "Cambia visualizzazione", "Cambiar la vista", "Changer l'affichage",
            "Mudar a exibição", "تغيير العرض", "दृश्य बदलें",
            "ভিউ বদলান", "منظر بدلیں", "切换视图")
        Add("Переключить вид (Ctrl+L)",
            "Switch the view (Ctrl+L)", "Перемкнути вигляд (Ctrl+L)", "Ansicht umschalten (Ctrl+L)",
            "Cambia visualizzazione (Ctrl+L)", "Alternar la vista (Ctrl+L)", "Basculer l'affichage (Ctrl+L)",
            "Alternar a exibição (Ctrl+L)", "تبديل العرض (Ctrl+L)", "दृश्य टॉगल करें (Ctrl+L)",
            "ভিউ টগল করুন (Ctrl+L)", "منظر تبدیل کریں (Ctrl+L)", "切换视图 (Ctrl+L)")
        Add("Дерево мест",
            "Tree of places", "Дерево місць", "Orte-Baum",
            "Albero dei percorsi", "Árbol de lugares", "Arborescence des emplacements",
            "Árvore de locais", "شجرة الأماكن", "स्थानों का ट्री",
            "অবস্থানের ট্রি", "مقامات کا درخت", "位置树")
        Add("Список мест слева; без него переходить можно через строку пути и Alt+Up",
            "The list of places on the left; without it you can move with the path bar and Alt+Up",
            "Список місць ліворуч; без нього можна переходити через рядок шляху та Alt+Up",
            "Die Liste der Orte links; ohne sie wechseln Sie über die Pfadleiste und Alt+Up",
            "L'elenco dei percorsi a sinistra; senza di esso ci si sposta con la barra del percorso e Alt+Up",
            "La lista de lugares a la izquierda; sin ella puede moverse con la barra de ruta y Alt+Up",
            "La liste des emplacements à gauche ; sans elle, déplacez-vous avec la barre de chemin et Alt+Up",
            "A lista de locais à esquerda; sem ela, navegue pela barra de caminho e com Alt+Up",
            "قائمة الأماكن على الجانب؛ من دونها يمكن التنقل عبر شريط المسار وAlt+Up",
            "बाईं ओर स्थानों की सूची; इसके बिना पथ पट्टी और Alt+Up से आ-जा सकते हैं",
            "বাঁ দিকে অবস্থানের তালিকা; এটি ছাড়া পাথ বার ও Alt+Up দিয়ে যাওয়া যায়",
            "مقامات کی فہرست ایک طرف؛ اس کے بغیر راستے کی پٹی اور Alt+Up سے منتقل ہو سکتے ہیں",
            "左侧的位置列表；不显示时可用路径栏和 Alt+Up 切换位置")
        Add("Содержимое",
            "Content", "Вміст", "Inhalt",
            "Contenuto", "Contenido", "Contenu",
            "Conteúdo", "المحتوى", "सामग्री",
            "বিষয়বস্তু", "مواد", "内容")
        Add("Как показывать файлы в этой панели",
            "How to show the files in this pane", "Як показувати файли в цій панелі", "Wie die Dateien in diesem Bereich angezeigt werden",
            "Come mostrare i file in questo riquadro", "Cómo mostrar los archivos en este panel", "Comment afficher les fichiers dans ce volet",
            "Como mostrar os arquivos neste painel", "طريقة عرض الملفات في هذه اللوحة", "इस पैनल में फ़ाइलें कैसे दिखाएँ",
            "এই প্যানেলে ফাইল কীভাবে দেখানো হবে", "اس پینل میں فائلیں کیسے دکھائی جائیں", "此窗格中文件的显示方式")
        Add("Вторая панель для копирования и переноса между местами",
            "A second pane to copy and move between places", "Друга панель для копіювання та перенесення між місцями",
            "Ein zweiter Bereich zum Kopieren und Verschieben zwischen Orten",
            "Un secondo riquadro per copiare e spostare tra percorsi", "Un segundo panel para copiar y mover entre lugares",
            "Un second volet pour copier et déplacer entre emplacements", "Um segundo painel para copiar e mover entre locais",
            "لوحة ثانية للنسخ والنقل بين الأماكن", "स्थानों के बीच कॉपी और स्थानांतरण के लिए दूसरा पैनल",
            "অবস্থানগুলোর মধ্যে কপি ও সরানোর জন্য দ্বিতীয় প্যানেল", "مقامات کے درمیان کاپی اور منتقلی کے لیے دوسرا پینل",
            "用于在位置之间复制和移动的第二个窗格")
        Add("Какие столбцы показывать",
            "Which columns to show", "Які стовпці показувати", "Welche Spalten angezeigt werden",
            "Quali colonne mostrare", "Qué columnas mostrar", "Quelles colonnes afficher",
            "Quais colunas mostrar", "الأعمدة المعروضة", "कौन से स्तंभ दिखाएँ",
            "কোন কলাম দেখানো হবে", "کون سے کالم دکھائے جائیں", "要显示的列")
        Add("Этот столбец показывается всегда",
            "This column is always shown", "Цей стовпець показується завжди", "Diese Spalte wird immer angezeigt",
            "Questa colonna è sempre visibile", "Esta columna se muestra siempre", "Cette colonne est toujours affichée",
            "Esta coluna é sempre mostrada", "يظهر هذا العمود دائمًا", "यह स्तंभ हमेशा दिखता है",
            "এই কলামটি সবসময় দেখা যায়", "یہ کالم ہمیشہ دکھایا جاتا ہے", "此列始终显示")
        Add("Порядок файлов как в главном окне",
            "Files in the order of the main window", "Порядок файлів як у головному вікні", "Reihenfolge der Dateien wie im Hauptfenster",
            "File nell'ordine della finestra principale", "Archivos en el orden de la ventana principal",
            "Fichiers dans l'ordre de la fenêtre principale", "Arquivos na ordem da janela principal",
            "ترتيب الملفات كما في النافذة الرئيسية", "मुख्य विंडो जैसा फ़ाइलों का क्रम",
            "প্রধান উইন্ডোর মতো ফাইলের ক্রম", "فائلوں کی ترتیب مرکزی ونڈو جیسی", "文件顺序与主窗口一致")
        Add("Скрытые и системные файлы в списке",
            "Hidden and system files in the list", "Приховані та системні файли в списку", "Versteckte Dateien und Systemdateien in der Liste",
            "File nascosti e di sistema nell'elenco", "Archivos ocultos y del sistema en la lista",
            "Fichiers cachés et système dans la liste", "Arquivos ocultos e do sistema na lista",
            "الملفات المخفية وملفات النظام في القائمة", "सूची में छिपी और सिस्टम फ़ाइलें",
            "তালিকায় লুকানো ও সিস্টেম ফাইল", "فہرست میں پوشیدہ اور سسٹم فائلیں", "列表中的隐藏文件和系统文件")
        Add("Какие файлы показывать в списке",
            "Which files to show in the list", "Які файли показувати в списку", "Welche Dateien in der Liste angezeigt werden",
            "Quali file mostrare nell'elenco", "Qué archivos mostrar en la lista", "Quels fichiers afficher dans la liste",
            "Quais arquivos mostrar na lista", "الملفات المعروضة في القائمة", "सूची में कौन सी फ़ाइलें दिखाएँ",
            "তালিকায় কোন ফাইল দেখানো হবে", "فہرست میں کون سی فائلیں دکھائی جائیں", "列表中要显示的文件")
        Add("Открыть во второй панели",
            "Open in the second pane", "Відкрити в другій панелі", "Im zweiten Bereich öffnen",
            "Apri nel secondo riquadro", "Abrir en el segundo panel", "Ouvrir dans le second volet",
            "Abrir no segundo painel", "فتح في اللوحة الثانية", "दूसरे पैनल में खोलें",
            "দ্বিতীয় প্যানেলে খুলুন", "دوسرے پینل میں کھولیں", "在第二个窗格中打开")
        Add("Включите две панели",
            "Turn on two panes", "Увімкніть дві панелі", "Schalten Sie zwei Bereiche ein",
            "Attiva i due riquadri", "Active los dos paneles", "Activez les deux volets",
            "Ative os dois painéis", "شغّل اللوحتين", "दो पैनल चालू करें",
            "দুটি প্যানেল চালু করুন", "دو پینل آن کریں", "请开启双窗格")
        Add("Перетащите объекты из одной папки",
            "Drag items from one folder", "Перетягуйте об'єкти з однієї папки", "Ziehen Sie Elemente aus einem Ordner",
            "Trascina elementi da una sola cartella", "Arrastre elementos de una sola carpeta", "Faites glisser des éléments d'un seul dossier",
            "Arraste itens de uma única pasta", "اسحب العناصر من مجلد واحد", "एक ही फ़ोल्डर से आइटम खींचें",
            "একটিমাত্র ফোল্ডার থেকে আইটেম টানুন", "ایک ہی فولڈر سے آئٹمز گھسیٹیں", "请从同一个文件夹拖动项目")
        Add("Фильтр по имени",
            "Filter by name", "Фільтр за іменем", "Nach Namen filtern",
            "Filtra per nome", "Filtrar por nombre", "Filtrer par nom",
            "Filtrar por nome", "تصفية حسب الاسم", "नाम से फ़िल्टर करें",
            "নাম দিয়ে ফিল্টার করুন", "نام سے فلٹر کریں", "按名称筛选")
        Add("Фильтр: {0}",
            "Filter: {0}", "Фільтр: {0}", "Filter: {0}",
            "Filtro: {0}", "Filtro: {0}", "Filtre : {0}",
            "Filtro: {0}", "التصفية: {0}", "फ़िल्टर: {0}",
            "ফিল্টার: {0}", "فلٹر: {0}", "筛选：{0}")
        ' The recipient legend and the status line of the window «files» (slice 23-L).
        Add("свободно {0}",
            "{0} free", "вільно {0}", "{0} frei",
            "{0} liberi", "{0} libres", "{0} libres",
            "{0} livres", "المساحة الحرة: {0}", "{0} खाली",
            "{0} খালি", "{0} خالی", "可用 {0}")
        Add("Получатели задаются в настройках",
            "Recipients are set in Settings", "Отримувачі задаються в налаштуваннях", "Empfänger werden in den Einstellungen festgelegt",
            "I destinatari si impostano nelle Impostazioni", "Los destinatarios se definen en Configuración", "Les destinataires se définissent dans les paramètres",
            "Os destinatários são definidos nas Configurações", "تُحدَّد المجلدات المستلمة في الإعدادات", "प्राप्तकर्ता सेटिंग्स में तय किए जाते हैं",
            "প্রাপক সেটিংসে নির্ধারণ করা হয়", "وصول کنندگان ترتیبات میں مقرر کیے جاتے ہیں", "接收文件夹在设置中指定")
        Add("Изменить получателей..",
            "Edit recipients..", "Змінити отримувачів..", "Empfänger bearbeiten..",
            "Modifica destinatari..", "Editar destinatarios..", "Modifier les destinataires..",
            "Editar destinatários..", "تعديل المجلدات المستلمة..", "प्राप्तकर्ता बदलें..",
            "প্রাপক পরিবর্তন করুন..", "وصول کنندگان میں ترمیم..", "编辑接收文件夹..")
        Add("Нет файлов по фильтру",
            "No files match the filter", "Немає файлів за фільтром", "Keine Dateien passen zum Filter",
            "Nessun file corrisponde al filtro", "Ningún archivo coincide con el filtro", "Aucun fichier ne correspond au filtre",
            "Nenhum arquivo corresponde ao filtro", "لا توجد ملفات تطابق التصفية", "फ़िल्टर से कोई फ़ाइल मेल नहीं खाती",
            "ফিল্টারের সাথে কোনো ফাইল মেলে না", "فلٹر سے کوئی فائل مماثل نہیں", "没有符合筛选条件的文件")
        Add("Сбросить фильтр",
            "Clear filter", "Скинути фільтр", "Filter zurücksetzen",
            "Cancella filtro", "Borrar filtro", "Effacer le filtre",
            "Limpar filtro", "مسح التصفية", "फ़िल्टर हटाएँ",
            "ফিল্টার মুছুন", "فلٹر صاف کریں", "清除筛选")
        Add("Выберите один объект",
            "Select one item", "Виберіть один об'єкт", "Wählen Sie ein Element aus",
            "Seleziona un solo elemento", "Seleccione un solo elemento", "Sélectionnez un seul élément",
            "Selecione um único item", "حدد عنصرًا واحدًا", "एक आइटम चुनें",
            "একটি আইটেম নির্বাচন করুন", "ایک آئٹم منتخب کریں", "请选择一个项目")
        Add("Миниатюры",
            "Thumbnails", "Мініатюри", "Miniaturansichten",
            "Miniature", "Miniaturas", "Miniatures",
            "Miniaturas", "الصور المصغرة", "थंबनेल",
            "থাম্বনেইল", "تھمب نیلز", "缩略图")
        ' FMSWIN-1093: local drive cues in the Files window Places tree.
        Add("{0} CD/DVD (пусто)",
            "{0} CD/DVD (empty)", "{0} CD/DVD (порожньо)", "{0} CD/DVD (leer)",
            "{0} CD/DVD (vuoto)", "{0} CD/DVD (vacío)", "{0} CD/DVD (vide)",
            "{0} CD/DVD (vazio)", "{0} CD/DVD (فارغ)", "{0} CD/DVD (खाली)",
            "{0} CD/DVD (খালি)", "{0} CD/DVD (خالی)", "{0} CD/DVD（空）")
        Add("{0} (пусто)",
            "{0} (empty)", "{0} (порожньо)", "{0} (leer)",
            "{0} (vuoto)", "{0} (vacío)", "{0} (vide)",
            "{0} (vazio)", "{0} (فارغ)", "{0} (खाली)",
            "{0} (খালি)", "{0} (خالی)", "{0}（空）")
        Add("{0} (съёмный)",
            "{0} (removable)", "{0} (знімний)", "{0} (Wechseldatenträger)",
            "{0} (rimovibile)", "{0} (extraíble)", "{0} (amovible)",
            "{0} (removível)", "{0} (قابل للإزالة)", "{0} (हटाने योग्य)",
            "{0} (অপসারণযোগ্য)", "{0} (قابلِ اخراج)", "{0}（可移动）")
        Add("{0} (не готов)",
            "{0} (not ready)", "{0} (не готовий)", "{0} (nicht bereit)",
            "{0} (non pronto)", "{0} (no listo)", "{0} (non prêt)",
            "{0} (não pronto)", "{0} (غير جاهز)", "{0} (तैयार नहीं)",
            "{0} (প্রস্তুত নয়)", "{0} (تیار نہیں)", "{0}（未就绪）")
        ' FMSWIN-1095: period-free subtitle for view.thumb_size (Settings keeps its punctuated copy).
        Add("Размер карточек в панели предварительного просмотра",
            "Size of cards in the preview panel", "Розмір карток у панелі попереднього перегляду",
            "Größe der Karten in der Vorschauleiste", "Dimensione delle schede nel pannello di anteprima",
            "Tamaño de las tarjetas en el panel de vista previa", "Taille des vignettes dans le panneau d'aperçu",
            "Tamanho dos cartões no painel de visualização", "حجم البطاقات في لوحة المعاينة",
            "पूर्वावलोकन पैनल में कार्डों का आकार", "প্রিভিউ প্যানেলে কার্ডের আকার",
            "پیش نظارہ پینل میں کارڈز کا سائز", "预览面板中卡片的大小")
    End Sub

End Class
#End If
