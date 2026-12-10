Option Strict On

' <summary>
' Strings of the OCR / translation tab: Ollama install and start, model pulling,
' language-pack download. See Localization.vb for the key convention.
' </summary>
Partial Public NotInheritable Class Localization

    Private Shared Sub AddOcrStrings()

        Add("Ollama не установлен - нажмите «Установить Ollama».",
            "Ollama not installed - press Install Ollama.", "Ollama не встановлено - натисніть «Встановити Ollama».",
            "Ollama ist nicht installiert - klicken Sie auf ""Ollama installieren"".",
            "Ollama non è installato - premi Installa Ollama.",
            "Ollama no está instalado: pulse Instalar Ollama.",
            "Ollama n'est pas installé - cliquez sur Installer Ollama.",
            "Ollama não está instalado - clique em Instalar Ollama.",
            "‏Ollama غير مثبت - اضغط ""تثبيت Ollama"".", "Ollama इंस्टॉल नहीं है - ""Ollama इंस्टॉल करें"" दबाएँ।",
            "Ollama ইনস্টল করা নেই - ""Ollama ইনস্টল করুন"" চাপুন।",
            "‏Ollama انسٹال نہیں ہے - ""Ollama انسٹال کریں"" دبائیں۔", "未安装 Ollama - 请点击""安装 Ollama""。")
        Add("Ollama не запущен - нажмите «Запустить Ollama».",
            "Ollama not running - press Start Ollama.", "Ollama не запущено - натисніть «Запустити Ollama».",
            "Ollama läuft nicht - klicken Sie auf ""Ollama starten"".",
            "Ollama non è in esecuzione - premi Avvia Ollama.",
            "Ollama no se está ejecutando: pulse Iniciar Ollama.",
            "Ollama n'est pas lancé - cliquez sur Démarrer Ollama.",
            "Ollama não está em execução - clique em Iniciar Ollama.",
            "‏Ollama لا يعمل - اضغط ""تشغيل Ollama"".", "Ollama चल नहीं रहा - ""Ollama शुरू करें"" दबाएँ।",
            "Ollama চলছে না - ""Ollama চালু করুন"" চাপুন।",
            "‏Ollama نہیں چل رہا - ""Ollama شروع کریں"" دبائیں۔", "Ollama 未运行 - 请点击""启动 Ollama""。")
        Add("Ollama уже установлен. Нажмите «Запустить Ollama».",
            "Ollama is already installed. Press Start Ollama.",
            "Ollama вже встановлено. Натисніть «Запустити Ollama».",
            "Ollama ist bereits installiert. Klicken Sie auf ""Ollama starten"".",
            "Ollama è già installato. Premi Avvia Ollama.",
            "Ollama ya está instalado. Pulse Iniciar Ollama.",
            "Ollama est déjà installé. Cliquez sur Démarrer Ollama.",
            "Ollama já está instalado. Clique em Iniciar Ollama.",
            "‏Ollama مثبت بالفعل. اضغط ""تشغيل Ollama"".", "Ollama पहले से इंस्टॉल है। ""Ollama शुरू करें"" दबाएँ।",
            "Ollama আগে থেকেই ইনস্টল করা। ""Ollama চালু করুন"" চাপুন।",
            "‏Ollama پہلے سے انسٹال ہے۔ ""Ollama شروع کریں"" دبائیں۔", "Ollama 已安装。请点击""启动 Ollama""。")
        Add("Скачать и установить Ollama? Это несколько сотен МБ, загрузка может занять время.",
            "Download and install Ollama? This is several hundred MB and may take a while.",
            "Завантажити й встановити Ollama? Це кілька сотень МБ, завантаження може зайняти час.",
            "Ollama herunterladen und installieren? Das sind mehrere hundert MB und kann dauern.",
            "Scaricare e installare Ollama? Sono diverse centinaia di MB e può richiedere tempo.",
            "¿Descargar e instalar Ollama? Son varios cientos de MB y puede tardar.",
            "Télécharger et installer Ollama ? Plusieurs centaines de Mo, cela peut prendre du temps.",
            "Baixar e instalar o Ollama? São várias centenas de MB e pode demorar.",
            "هل تريد تنزيل Ollama وتثبيته؟ الحجم عدة مئات من الميغابايت وقد يستغرق وقتًا.",
            "Ollama डाउनलोड कर इंस्टॉल करें? यह कई सौ MB है और समय ले सकता है।",
            "Ollama ডাউনলোড করে ইনস্টল করবেন? এটি কয়েকশো MB, সময় লাগতে পারে।",
            "‏Ollama ڈاؤن لوڈ کر کے انسٹال کریں؟ یہ کئی سو MB ہے اور وقت لے سکتا ہے۔",
            "下载并安装 Ollama？体积为数百 MB，可能需要一些时间。")
        Add("Скачивание Ollama..", "Downloading Ollama..", "Завантаження Ollama..",
            "Ollama wird heruntergeladen..", "Download di Ollama..", "Descargando Ollama..",
            "Téléchargement d'Ollama..", "Baixando o Ollama..", "جارٍ تنزيل Ollama..",
            "Ollama डाउनलोड हो रहा है..", "Ollama ডাউনলোড হচ্ছে..", "Ollama ڈاؤن لوڈ ہو رہا ہے..",
            "正在下载 Ollama..")
        Add("Скачивание Ollama: ", "Downloading Ollama: ", "Завантаження Ollama: ",
            "Ollama wird heruntergeladen: ", "Download di Ollama: ", "Descargando Ollama: ",
            "Téléchargement d'Ollama : ", "Baixando o Ollama: ", "جارٍ تنزيل Ollama: ",
            "Ollama डाउनलोड हो रहा है: ", "Ollama ডাউনলোড হচ্ছে: ", "Ollama ڈاؤن لوڈ ہو رہا ہے: ",
            "正在下载 Ollama：")
        Add("Запуск установщика Ollama..", "Launching Ollama installer..", "Запуск інсталятора Ollama..",
            "Ollama-Installationsprogramm wird gestartet..", "Avvio dell'installer di Ollama..",
            "Iniciando el instalador de Ollama..", "Lancement de l'installateur Ollama..",
            "Iniciando o instalador do Ollama..", "تشغيل مثبّت Ollama..",
            "Ollama इंस्टॉलर शुरू हो रहा है..", "Ollama ইনস্টলার চালু হচ্ছে..",
            "Ollama انسٹالر شروع ہو رہا ہے..", "正在启动 Ollama 安装程序..")
        Add("Не удалось запустить установщик Ollama - открываю сайт Ollama..",
            "Could not start the Ollama installer - opening the Ollama website..",
            "Не вдалося запустити інсталятор Ollama - відкриваю сайт Ollama..",
            "Das Ollama-Installationsprogramm konnte nicht gestartet werden - die Ollama-Website wird geöffnet..",
            "Impossibile avviare l'installer di Ollama - apro il sito di Ollama..",
            "No se pudo iniciar el instalador de Ollama: abriendo el sitio de Ollama..",
            "Impossible de lancer l'installateur Ollama - ouverture du site d'Ollama..",
            "Não foi possível iniciar o instalador do Ollama - abrindo o site do Ollama..",
            "تعذّر تشغيل مثبّت Ollama - جارٍ فتح موقع Ollama..",
            "Ollama इंस्टॉलर शुरू नहीं हो सका - Ollama की वेबसाइट खोली जा रही है..",
            "Ollama ইনস্টলার চালু করা যায়নি - Ollama-এর ওয়েবসাইট খোলা হচ্ছে..",
            "Ollama انسٹالر شروع نہیں ہو سکا - Ollama کی ویب سائٹ کھولی جا رہی ہے..",
            "无法启动 Ollama 安装程序 - 正在打开 Ollama 网站..")
        Add("Ollama требует 64-разрядную Windows 10 или новее - на этом компьютере его не установить.",
            "Ollama needs 64-bit Windows 10 or newer - it cannot be installed on this computer.",
            "Ollama потребує 64-розрядну Windows 10 або новішу - на цьому комп'ютері його не встановити.",
            "Ollama benötigt 64-Bit-Windows 10 oder neuer - auf diesem Computer lässt es sich nicht installieren.",
            "Ollama richiede Windows 10 a 64 bit o successivo - su questo computer non può essere installato.",
            "Ollama requiere Windows 10 de 64 bits o posterior: no se puede instalar en este equipo.",
            "Ollama nécessite Windows 10 64 bits ou plus récent - impossible de l'installer sur cet ordinateur.",
            "O Ollama requer o Windows 10 de 64 bits ou posterior - não pode ser instalado neste computador.",
            "يتطلب Ollama نظام Windows 10 بإصدار 64 بت أو أحدث - لا يمكن تثبيته على هذا الكمبيوتر.",
            "Ollama को 64-बिट Windows 10 या नया चाहिए - इस कंप्यूटर पर इसे इंस्टॉल नहीं किया जा सकता।",
            "Ollama-এর জন্য ৬৪-বিট Windows 10 বা নতুন প্রয়োজন - এই কম্পিউটারে এটি ইনস্টল করা যাবে না।",
            "Ollama کو 64-بٹ Windows 10 یا نیا چاہیے - اس کمپیوٹر پر اسے انسٹال نہیں کیا جا سکتا۔",
            "Ollama 需要 64 位 Windows 10 或更高版本 - 无法安装在这台电脑上。")
        Add("Не удалось скачать. Открываю сайт Ollama..",
            "Download failed. Opening Ollama website..", "Не вдалося завантажити. Відкриваю сайт Ollama..",
            "Download fehlgeschlagen. Die Ollama-Website wird geöffnet..",
            "Download non riuscito. Apertura del sito di Ollama..",
            "Error en la descarga. Abriendo el sitio de Ollama..",
            "Échec du téléchargement. Ouverture du site Ollama..",
            "Falha no download. Abrindo o site do Ollama..", "فشل التنزيل. جارٍ فتح موقع Ollama..",
            "डाउनलोड विफल। Ollama की वेबसाइट खोली जा रही है..",
            "ডাউনলোড ব্যর্থ। Ollama-এর সাইট খোলা হচ্ছে..",
            "ڈاؤن لوڈ ناکام۔ Ollama کی ویب سائٹ کھولی جا رہی ہے..", "下载失败。正在打开 Ollama 网站..")
        Add("Запуск Ollama..", "Starting Ollama..", "Запуск Ollama..", "Ollama wird gestartet..",
            "Avvio di Ollama..", "Iniciando Ollama..", "Démarrage d'Ollama..", "Iniciando o Ollama..",
            "جارٍ تشغيل Ollama..", "Ollama शुरू हो रहा है..", "Ollama চালু হচ্ছে..",
            "Ollama شروع ہو رہا ہے..", "正在启动 Ollama..")
        Add("Ollama запущен.", "Ollama is running.", "Ollama запущено.", "Ollama läuft.",
            "Ollama è in esecuzione.", "Ollama está en ejecución.", "Ollama est en cours d'exécution.",
            "O Ollama está em execução.", "‏Ollama يعمل.", "Ollama चल रहा है।", "Ollama চলছে।",
            "‏Ollama چل رہا ہے۔", "Ollama 正在运行。")
        Add("Не удалось запустить Ollama.", "Could not start Ollama.", "Не вдалося запустити Ollama.",
            "Ollama konnte nicht gestartet werden.", "Impossibile avviare Ollama.",
            "No se pudo iniciar Ollama.", "Impossible de démarrer Ollama.",
            "Não foi possível iniciar o Ollama.", "تعذّر تشغيل Ollama.", "Ollama शुरू नहीं हो सका।",
            "Ollama চালু করা যায়নি।", "Ollama شروع نہ ہو سکا۔", "无法启动 Ollama。")
        Add("Укажите имя модели (например, llama3.2)",
            "Enter a model name (e.g. llama3.2)", "Вкажіть ім'я моделі (наприклад, llama3.2)",
            "Modellnamen eingeben (z. B. llama3.2)", "Inserisci il nome del modello (es. llama3.2)",
            "Introduzca el nombre del modelo (p. ej. llama3.2)",
            "Saisissez un nom de modèle (par ex. llama3.2)", "Digite o nome do modelo (ex.: llama3.2)",
            "أدخل اسم النموذج (مثل llama3.2)", "मॉडल का नाम दर्ज करें (जैसे llama3.2)",
            "মডেলের নাম লিখুন (যেমন llama3.2)", "ماڈل کا نام درج کریں (مثلاً llama3.2)",
            "输入模型名称（例如 llama3.2）")
        AddC("ollama", "Загрузка: ", "Pulling: ", "Завантаження: ", "Wird geholt: ", "Download: ",
            "Descargando: ", "Récupération : ", "Baixando: ", "جارٍ الجلب: ", "खींचा जा रहा है: ",
            "টানা হচ্ছে: ", "کھینچا جا رہا ہے: ", "正在拉取：")
        Add("Модель установлена: ", "Model installed: ", "Модель встановлено: ", "Modell installiert: ",
            "Modello installato: ", "Modelo instalado: ", "Modèle installé : ", "Modelo instalado: ",
            "تم تثبيت النموذج: ", "मॉडल इंस्टॉल हुआ: ", "মডেল ইনস্টল হয়েছে: ", "ماڈل انسٹال ہوا: ",
            "模型已安装：")
        Add("Не удалось загрузить модель (Ollama запущен?)",
            "Pull failed (is Ollama running?)", "Не вдалося завантажити модель (Ollama запущено?)",
            "Abruf fehlgeschlagen (läuft Ollama?)", "Download non riuscito (Ollama è in esecuzione?)",
            "Fallo al descargar (¿Ollama está en ejecución?)",
            "Échec de la récupération (Ollama est-il lancé ?)", "Falha ao baixar (o Ollama está em execução?)",
            "فشل الجلب (هل Ollama يعمل؟)", "खींचना विफल (क्या Ollama चल रहा है?)",
            "টানা ব্যর্থ (Ollama কি চলছে?)", "کھینچنا ناکام (کیا Ollama چل رہا ہے؟)",
            "拉取失败（Ollama 在运行吗？）")
        Add("OCR-движок не установлен.", "OCR runtime is not installed.", "OCR-рушій не встановлено.",
            "Die OCR-Laufzeit ist nicht installiert.", "Il motore OCR non è installato.",
            "El motor de OCR no está instalado.", "Le moteur OCR n'est pas installé.",
            "O mecanismo de OCR não está instalado.", "محرك OCR غير مثبت.",
            "OCR इंजन इंस्टॉल नहीं है।", "OCR ইঞ্জিন ইনস্টল করা নেই।", "OCR انجن انسٹال نہیں ہے۔",
            "未安装 OCR 引擎。")
        Add("Скачивание языкового пакета: ", "Downloading language pack: ", "Завантаження мовного пакета: ",
            "Sprachpaket wird heruntergeladen: ", "Download del pacchetto lingua: ",
            "Descargando el paquete de idioma: ", "Téléchargement du pack de langue : ",
            "Baixando o pacote de idioma: ", "جارٍ تنزيل حزمة اللغة: ", "भाषा पैक डाउनलोड हो रहा है: ",
            "ভাষা প্যাক ডাউনলোড হচ্ছে: ", "زبان پیک ڈاؤن لوڈ ہو رہا ہے: ", "正在下载语言包：")
        Add("Готово: пакет ", "Ready: pack ", "Готово: пакет ", "Fertig: Paket ", "Pronto: pacchetto ",
            "Listo: paquete ", "Prêt : pack ", "Pronto: pacote ", "جاهز: الحزمة ", "तैयार: पैक ",
            "প্রস্তুত: প্যাক ", "تیار: پیک ", "完成：语言包 ")
        Add("Не удалось скачать (нет сети?)", "Download failed (no network?)",
            "Не вдалося завантажити (немає мережі?)", "Download fehlgeschlagen (kein Netzwerk?)",
            "Download non riuscito (rete assente?)", "Error en la descarga (¿sin red?)",
            "Échec du téléchargement (pas de réseau ?)", "Falha no download (sem rede?)",
            "فشل التنزيل (لا يوجد اتصال؟)", "डाउनलोड विफल (नेटवर्क नहीं?)",
            "ডাউনলোড ব্যর্থ (নেটওয়ার্ক নেই?)", "ڈاؤن لوڈ ناکام (نیٹ ورک نہیں؟)", "下载失败（没有网络？）")

        ' --- FMSWIN-0629 (OCR-OVERLAY 1.5 A.7): the five-state failure taxonomy of a pack
        ' download - OcrPackDownload.FailureText. Each names the language and its action.

        Add("Не удалось скачать языковой пакет OCR ({0}) - источник недоступен. Проверьте подключение к сети.",
            "Could not download the OCR language pack ({0}) - the source is unreachable. Check the network connection.",
            "Не вдалося завантажити мовний пакет OCR ({0}) - джерело недоступне. Перевірте підключення до мережі.",
            "Das OCR-Sprachpaket ({0}) konnte nicht heruntergeladen werden - die Quelle ist nicht erreichbar. Prüfen Sie die Netzwerkverbindung.",
            "Impossibile scaricare il pacchetto lingua OCR ({0}) - l'origine non è raggiungibile. Controllare la connessione di rete.",
            "No se pudo descargar el paquete de idioma OCR ({0}): el origen no está disponible. Compruebe la conexión de red.",
            "Impossible de télécharger le pack de langue OCR ({0}) - la source est injoignable. Vérifiez la connexion réseau.",
            "Não foi possível baixar o pacote de idioma OCR ({0}) - a origem está inacessível. Verifique a conexão de rede.",
            "تعذّر تنزيل حزمة لغة OCR ({0}) - المصدر غير متاح. تحقق من اتصال الشبكة.",
            "OCR भाषा पैक ({0}) डाउनलोड नहीं हो सका - स्रोत अनुपलब्ध है। नेटवर्क कनेक्शन जाँचें।",
            "OCR ভাষা প্যাক ({0}) ডাউনলোড করা যায়নি - উৎস পাওয়া যাচ্ছে না। নেটওয়ার্ক সংযোগ পরীক্ষা করুন।",
            "OCR کی زبان پیک ({0}) ڈاؤن لوڈ نہیں ہو سکا - ذریعہ دستیاب نہیں۔ نیٹ ورک کنکشن چیک کریں۔",
            "无法下载 OCR 语言包（{0}）- 源无法访问。请检查网络连接。")
        Add("Скачивание языкового пакета OCR ({0}) отменено.",
            "The download of the OCR language pack ({0}) was cancelled.",
            "Завантаження мовного пакета OCR ({0}) скасовано.",
            "Der Download des OCR-Sprachpakets ({0}) wurde abgebrochen.",
            "Il download del pacchetto lingua OCR ({0}) è stato annullato.",
            "La descarga del paquete de idioma OCR ({0}) se canceló.",
            "Le téléchargement du pack de langue OCR ({0}) a été annulé.",
            "O download do pacote de idioma OCR ({0}) foi cancelado.",
            "أُلغي تنزيل حزمة لغة OCR ({0}).",
            "OCR भाषा पैक ({0}) का डाउनलोड रद्द कर दिया गया।",
            "OCR ভাষা প্যাক ({0}) এর ডাউনলোড বাতিল করা হয়েছে।",
            "OCR کی زبان پیک ({0}) کا ڈاؤن لوڈ منقطع کر دیا گیا۔",
            "OCR 语言包（{0}）的下载已取消。")
        Add("Языковой пакет OCR ({0}) повреждён: контрольная сумма не совпала. Частичный файл удалён - попробуйте ещё раз.",
            "The OCR language pack ({0}) is corrupt: the checksum did not match. The partial file was deleted - try again.",
            "Мовний пакет OCR ({0}) пошкоджено: контрольна сума не збіглася. Частковий файл видалено - спробуйте ще раз.",
            "Das OCR-Sprachpaket ({0}) ist beschädigt: die Prüfsumme stimmt nicht überein. Die unvollständige Datei wurde gelöscht - versuchen Sie es erneut.",
            "Il pacchetto lingua OCR ({0}) è danneggiato: il controllo di integrità non corrisponde. Il file parziale è stato eliminato - riprovare.",
            "El paquete de idioma OCR ({0}) está dañado: la suma de comprobación no coincide. El archivo parcial se eliminó - inténtelo de nuevo.",
            "Le pack de langue OCR ({0}) est corrompu : la somme de contrôle ne correspond pas. Le fichier partiel a été supprimé - réessayez.",
            "O pacote de idioma OCR ({0}) está corrompido: a soma de verificação não confere. O arquivo parcial foi excluído - tente novamente.",
            "حزمة لغة OCR ({0}) تالفة: قيمة التحقق غير مطابقة. حُذف الملف الجزئي - حاول مرة أخرى.",
            "OCR भाषा पैक ({0}) दूषित है: चेकसम मेल नहीं खाया। आंशिक फ़ाइल हटा दी गई - फिर से प्रयास करें।",
            "OCR ভাষা প্যাক ({0}) নষ্ট: চেকসাম মেলেনি। আংশিক ফাইলটি মুছে দেওয়া হয়েছে - আবার চেষ্টা করুন।",
            "OCR کی زبان پیک ({0}) خراب ہے: چیک سم مماثل نہیں۔ جزوی فائل حذف کر دی گئی - دوبارہ کوشش کریں۔",
            "OCR 语言包（{0}）已损坏：校验和不匹配。部分文件已删除 - 请重试。")
        Add("Языковой пакет OCR ({0}) несовместим с движком распознавания и не установлен.",
            "The OCR language pack ({0}) is not compatible with the recognition engine and was not installed.",
            "Мовний пакет OCR ({0}) несумісний із рушієм розпізнавання та не встановлено.",
            "Das OCR-Sprachpaket ({0}) ist mit der Erkennungs-Engine nicht kompatibel und wurde nicht installiert.",
            "Il pacchetto lingua OCR ({0}) non è compatibile con il motore di riconoscimento e non è stato installato.",
            "El paquete de idioma OCR ({0}) no es compatible con el motor de reconocimiento y no se instaló.",
            "Le pack de langue OCR ({0}) n'est pas compatible avec le moteur de reconnaissance et n'a pas été installé.",
            "O pacote de idioma OCR ({0}) não é compatível com o mecanismo de reconhecimento e não foi instalado.",
            "حزمة لغة OCR ({0}) غير متوافقة مع محرك التعرف ولم تُثبَّت.",
            "OCR भाषा पैक ({0}) पहचान इंजन के साथ संगत नहीं है और इंस्टॉल नहीं हुआ।",
            "OCR ভাষা প্যাক ({0}) সনাক্তকরণ ইঞ্জিনের সাথে সামঞ্জস্যপূর্ণ নয় এবং ইনস্টল করা হয়নি।",
            "OCR کی زبان پیک ({0}) شناخت انجن کے ساتھ مطابق نہیں اور انسٹال نہیں ہوئی۔",
            "OCR 语言包（{0}）与识别引擎不兼容，未安装。")
        Add("Не удалось записать языковой пакет OCR ({0}): нет доступа к папке данных.",
            "Could not write the OCR language pack ({0}): no access to the data folder.",
            "Не вдалося записати мовний пакет OCR ({0}): немає доступу до папки даних.",
            "Das OCR-Sprachpaket ({0}) konnte nicht geschrieben werden: kein Zugriff auf den Datenordner.",
            "Impossibile scrivere il pacchetto lingua OCR ({0}): nessun accesso alla cartella dei dati.",
            "No se pudo escribir el paquete de idioma OCR ({0}): sin acceso a la carpeta de datos.",
            "Impossible d'écrire le pack de langue OCR ({0}) : aucun accès au dossier de données.",
            "Não foi possível gravar o pacote de idioma OCR ({0}): sem acesso à pasta de dados.",
            "تعذّرت كتابة حزمة لغة OCR ({0}): لا يمكن الوصول إلى مجلد البيانات.",
            "OCR भाषा पैक ({0}) लिखा नहीं जा सका: डेटा फ़ोल्डर तक पहुँच नहीं है।",
            "OCR ভাষা প্যাক ({0}) লেখা যায়নি: ডেটা ফোল্ডারে অ্যাক্সেস নেই।",
            "OCR کی زبان پیک ({0}) لکھی نہیں جا سکی: ڈیٹا فولڈر تک رسائی نہیں۔",
            "无法写入 OCR 语言包（{0}）：没有数据文件夹的访问权限。")

        ' --- FMSWIN-0629 (OCR-OVERLAY 1.5 A.3): the per-language size item of the question
        ' and the settings row (OcrPackDownload.MissingSizeList) - one fragment per language.

        Add("{0} - {1} МБ",
            "{0} - {1} MB", "{0} - {1} МБ", "{0} - {1} MB", "{0} - {1} MB", "{0} - {1} MB",
            "{0} - {1} Mo", "{0} - {1} MB", "{0} - {1} ميغابايت", "{0} - {1} MB", "{0} - {1} MB",
            "{0} - {1} MB", "{0} - {1} MB")

        ' The size cell of the removal list's size column (OcrPage `ocr_packs`) uses "{0} МБ",
        ' registered in Localization.SettingsExpansion.vb.

        ' --- FMSWIN-0629 (OCR-OVERLAY 1.5 A.1): the per-pack removal list of the modern
        ' settings OCR page (OcrPage) and its removal verdicts.

        Add("Установленные пакеты распознавания",
            "Installed recognition packs", "Встановлені пакети розпізнавання", "Installierte Erkennungspakete",
            "Pacchetti di riconoscimento installati", "Paquetes de reconocimiento instalados",
            "Packs de reconnaissance installés", "Pacotes de reconhecimento instalados",
            "حزم التعرف المثبتة", "इंस्टॉल किए गए पहचान पैक", "ইনস্টল করা সনাক্তকরণ প্যাক",
            "انسٹال شدہ شناخت پیک", "已安装的识别包")
        Add("Качество",
            "Quality", "Якість", "Qualität", "Qualità", "Calidad", "Qualité", "Qualidade",
            "الجودة", "गुणवत्ता", "গুণমান", "کوالٹی", "质量")
        Add("Пакет {0} удалён.",
            "The pack {0} was removed.", "Пакет {0} видалено.", "Das Paket {0} wurde entfernt.",
            "Il pacchetto {0} è stato rimosso.", "El paquete {0} se eliminó.", "Le pack {0} a été supprimé.",
            "O pacote {0} foi removido.", "أُزيلت الحزمة {0}.", "पैक {0} हटा दिया गया।",
            "প্যাক {0} মুছে দেওয়া হয়েছে।", "پیک {0} ہٹا دیا گیا۔", "语言包 {0} 已移除。")
        Add("Идёт распознавание - пакет не удалён. Повторите после завершения.",
            "A recognition run is in progress - the pack was not removed. Try again after it finishes.",
            "Триває розпізнавання - пакет не видалено. Повторіть після завершення.",
            "Eine Erkennung läuft - das Paket wurde nicht entfernt. Versuchen Sie es nach dem Abschluss erneut.",
            "Un riconoscimento è in corso - il pacchetto non è stato rimosso. Riprovare al termine.",
            "Hay un reconocimiento en curso: el paquete no se eliminó. Inténtelo de nuevo al terminar.",
            "Une reconnaissance est en cours - le pack n'a pas été supprimé. Réessayez après la fin.",
            "Há um reconhecimento em andamento - o pacote não foi removido. Tente novamente após o término.",
            "يجري التعرف الآن - لم تُزَل الحزمة. حاول مجددًا بعد انتهائه.",
            "पहचान चल रही है - पैक नहीं हटाया गया। समाप्त होने पर फिर कोशिश करें।",
            "সনাক্তকরণ চলছে - প্যাকটি মোছা হয়নি। শেষ হওয়ার পর আবার চেষ্টা করুন।",
            "شناخت جاری ہے - پیک ہٹایا نہیں گیا۔ مکمل ہونے کے بعد دوبارہ کوشش کریں۔",
            "识别正在进行 - 语言包未移除。请稍后再试。")
        Add("Не удалось удалить пакет {0}.",
            "Could not remove the pack {0}.", "Не вдалося видалити пакет {0}.",
            "Das Paket {0} konnte nicht entfernt werden.", "Impossibile rimuovere il pacchetto {0}.",
            "No se pudo eliminar el paquete {0}.", "Impossible de supprimer le pack {0}.",
            "Não foi possível remover o pacote {0}.", "تعذّر إزالة الحزمة {0}.",
            "पैक {0} नहीं हटाया जा सका।", "প্যাক {0} মোছা যায়নি।", "پیک {0} ہٹایا نہیں جا سکا۔",
            "无法移除语言包 {0}。")
        Add("Установленных пакетов распознавания нет.",
            "No recognition packs are installed.", "Встановлених пакетів розпізнавання немає.",
            "Es sind keine Erkennungspakete installiert.", "Nessun pacchetto di riconoscimento installato.",
            "No hay paquetes de reconocimiento instalados.", "Aucun pack de reconnaissance n'est installé.",
            "Nenhum pacote de reconhecimento está instalado.", "لا توجد حزم تعرف مثبتة.",
            "कोई पहचान पैक इंस्टॉल नहीं है।", "কোনো সনাক্তকরণ প্যাক ইনস্টল করা নেই।",
            "کوئی شناخت پیک انسٹال نہیں ہے۔", "没有已安装的识别包。")
        Add("Удалить пакет распознавания {0}?",
            "Remove the recognition pack {0}?", "Видалити пакет розпізнавання {0}?",
            "Das Erkennungspaket {0} entfernen?", "Rimuovere il pacchetto di riconoscimento {0}?",
            "¿Eliminar el paquete de reconocimiento {0}?", "Supprimer le pack de reconnaissance {0} ?",
            "Remover o pacote de reconhecimento {0}?", "هل تريد إزالة حزمة التعرف {0}؟",
            "पहचान पैक {0} हटाएँ?", "সনাক্তকরণ প্যাক {0} মুছবেন?", "شناخت پیک {0} ہٹائیں؟",
            "移除识别包 {0}？")
    End Sub

End Class
