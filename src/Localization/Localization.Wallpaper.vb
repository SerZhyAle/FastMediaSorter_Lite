#If Not NETFRAMEWORK Then
Option Strict On

' Windows animated desktop wallpaper host, tray menu, and settings dialog strings (FMSWIN-1086).
' Columns after Russian key: en, uk, de, it, es, fr, pt (pt-BR), ar, hi, bn, ur, zh.
Partial Public NotInheritable Class Localization

    Private Shared Sub AddWallpaperStrings()
        Add("Анимированные обои",
            "Animated wallpaper", "Анімовані шпалери", "Animiertes Hintergrundbild", "Sfondo animato",
            "Fondo animado", "Fond d'écran animé", "Papel de parede animado", "خلفية متحركة",
            "एनिमेटेड वॉलपेपर", "অ্যানিমেটেড ওয়ালপেপার", "اینیمیٹڈ وال پیپر", "动态壁纸")

        Add("Настройки обоев..",
            "Wallpaper settings..", "Налаштування шпалер..", "Hintergrundbild-Einstellungen..", "Impostazioni sfondo..",
            "Configuración del fondo..", "Paramètres du fond d'écran..", "Configurações do papel de parede..", "إعدادات الخلفية..",
            "वॉलपेपर सेटिंग्स..", "ওয়ালপেপার সেটিংস..", "وال پیپر کی ترتیبات..", "壁纸设置..")

        Add("Остановить и отключить",
            "Stop and disable", "Зупинити й вимкнути", "Stoppen und deaktivieren", "Ferma e disattiva",
            "Detener y desactivar", "Arrêter et désactiver", "Parar e desativar", "إيقاف وتعطيل",
            "रोकें और बंद करें", "বন্ধ ও নিষ্ক্রিয় করুন", "روکیں اور غیر فعال کریں", "停止并禁用")

        Add("Палитра",
            "Palette", "Палітра", "Palette", "Tavolozza",
            "Paleta", "Palette", "Paleta", "لوحة الألوان",
            "रंग पट्टी", "প্যালেট", "رنگ پیلیٹ", "配色方案")

        Add("Динамическая",
            "Dynamic", "Динамічна", "Dynamisch", "Dinamica",
            "Dinámica", "Dynamique", "Dinâmica", "ديناميكية",
            "डायनामिक", "ডায়নামিক", "ڈائنامک", "动态")

        Add("Зелёная",
            "Green", "Зелена", "Grün", "Verde",
            "Verde", "Vert", "Verde", "أخضر",
            "हरा", "সবুজ", "سبز", "绿色")

        Add("Розовая",
            "Pink", "Рожева", "Rosa", "Rosa",
            "Rosa", "Rose", "Rosa", "وردي",
            "गुलाबी", "গোলাপি", "گلابی", "粉色")

        Add("Синяя",
            "Blue", "Синя", "Blau", "Blu",
            "Azul", "Bleu", "Azul", "أزرق",
            "नीला", "নীল", "نیلا", "蓝色")

        Add("Интенсивность",
            "Intensity", "Інтенсивність", "Intensität", "Intensità",
            "Intensidad", "Intensité", "Intensidade", "الشدة",
            "तीव्रता", "তীব্রতা", "شدت", "强度")

        Add("Скорость",
            "Speed", "Швидкість", "Geschwindigkeit", "Velocità",
            "Velocidad", "Vitesse", "Velocidade", "السرعة",
            "गति", "গতি", "رفتار", "速度")

        Add("Плотность",
            "Density", "Щільність", "Dichte", "Densità",
            "Densidad", "Densité", "Densidade", "الكثافة",
            "घनत्व", "ঘনত্ব", "کثافت", "密度")

        Add("Профиль",
            "Profile", "Профіль", "Profil", "Profilo",
            "Perfil", "Profil", "Perfil", "الملف الشخصي",
            "प्रोफ़ाइल", "প্রোফাইল", "پروفائل", "配置文件")

        Add("Полный",
            "Full", "Повний", "Voll", "Completo",
            "Completo", "Complet", "Completo", "كامل",
            "पूर्ण", "পূর্ণ", "مکمل", "完整")

        Add("Облегчённый",
            "Reduced", "Полегшений", "Reduziert", "Ridotto",
            "Reducido", "Réduit", "Reduzido", "مخفض",
            "कम किया हुआ", "সংক্ষিপ্ত", "کم کیا گیا", "精简")

        Add("Запускать вместе с Windows",
            "Start with Windows", "Запускати разом із Windows", "Mit Windows starten", "Avvia con Windows",
            "Iniciar con Windows", "Démarrer avec Windows", "Iniciar com o Windows", "البدء مع Windows",
            "Windows के साथ शुरू करें", "Windows-এর সাথে শুরু করুন", "Windows کے ساتھ شروع کریں", "随 Windows 启动")

        ' About page animated wallpaper action row (FMSWIN-1087).
        Add("Анимированный фон рабочего стола Windows в стиле программы. Открывает установку или настройки обоев; можно отключить в любой момент.",
            "Animated Windows desktop background in the app style. Opens wallpaper installation or settings; you can turn it off at any time.",
            "Анімований фон робочого столу Windows у стилі програми. Відкриває встановлення або налаштування шпалер; можна вимкнути будь-коли.",
            "Animierter Windows-Desktophintergrund im Stil der App. Öffnet Installation oder Einstellungen; jederzeit abschaltbar.",
            "Sfondo animato del desktop di Windows nello stile dell'app. Apre installazione o impostazioni dello sfondo; disattivabile in qualsiasi momento.",
            "Fondo animado del escritorio de Windows con el estilo de la app. Abre la instalación o configuración; puedes desactivarlo en cualquier momento.",
            "Arrière-plan animé du bureau Windows dans le style de l'application. Ouvre l'installation ou les paramètres du fond d'écran; désactivable à tout moment.",
            "Plano de fundo animado da área de trabalho do Windows no estilo do app. Abre a instalação ou as configurações do papel de parede; pode ser desativado a qualquer momento.",
            "خلفية متحركة لسطح مكتب Windows بأسلوب التطبيق. تفتح تثبيت الخلفية أو إعداداتها ويمكن إيقافها في أي وقت.",
            "ऐप की शैली में एनिमेटेड Windows डेस्कटॉप पृष्ठभूमि। वॉलपेपर इंस्टॉलेशन या सेटिंग्स खोलता है; कभी भी बंद किया जा सकता है।",
            "অ্যাপের শৈলীতে অ্যানিমেটেড Windows ডেস্কটপ পটভূমি। ওয়ালপেপার ইনস্টলেশন বা সেটিংস খোলে; যেকোনো সময় বন্ধ করা যায়।",
            "ایپ کے انداز میں اینیمیٹڈ Windows ڈیسک ٹاپ پس منظر۔ وال پیپر انسٹالیشن یا ترتیبات کھولتا ہے اور کسی بھی وقت بند کیا جا سکتا ہے۔",
            "应用风格的 Windows 桌面动态背景。点击可安装或打开壁纸设置，随时可以关闭。")

        Add("Установить / настроить",
            "Install / configure", "Встановити / налаштувати", "Installieren / einrichten", "Installa / configura",
            "Instalar / configurar", "Installer / configurer", "Instalar / configurar", "تثبيت / إعداد",
            "इंस्टॉल / सेट करें", "ইনস্টল / সেট করুন", "انسٹال / ترتیب دیں", "安装 / 设置")

        Add("Открыты настройки анимированных обоев.",
            "Animated wallpaper settings opened.",
            "Відкрито налаштування анімованих шпалер.",
            "Einstellungen für animierte Hintergrundbilder geöffnet.",
            "Impostazioni dello sfondo animato aperte.",
            "Se abrió la configuración del fondo animado.",
            "Paramètres du fond d'écran animé ouverts.",
            "Configurações do papel de parede animado abertas.",
            "تم فتح إعدادات الخلفية المتحركة.",
            "एनिमेटेड वॉलपेपर सेटिंग्स खुल गईं।",
            "অ্যানিমেটেড ওয়ালপেপার সেটিংস খোলা হয়েছে।",
            "اینیمیٹڈ وال پیپر کی ترتیبات کھل گئیں۔",
            "已打开动态壁纸设置。")

        Add("Запущена установка анимированных обоев.",
            "Animated wallpaper installation started.",
            "Запущено встановлення анімованих шпалер.",
            "Installation der animierten Hintergrundbilder gestartet.",
            "Installazione dello sfondo animato avviata.",
            "Se inició la instalación del fondo animado.",
            "Installation du fond d'écran animé lancée.",
            "Instalação do papel de parede animado iniciada.",
            "بدأ تثبيت الخلفية المتحركة.",
            "एनिमेटेड वॉलपेपर इंस्टॉलेशन शुरू हो गया।",
            "অ্যানিমেটেড ওয়ালপেপার ইনস্টলেশন শুরু হয়েছে।",
            "اینیمیٹڈ وال پیپر انسٹالیشن شروع ہو گئی۔",
            "已启动动态壁纸安装。")

        Add("Не удалось запустить управление анимированными обоями.",
            "Could not start animated wallpaper controls.",
            "Не вдалося запустити керування анімованими шпалерами.",
            "Steuerung für animierte Hintergrundbilder konnte nicht gestartet werden.",
            "Impossibile avviare i controlli dello sfondo animato.",
            "No se pudo iniciar el control del fondo animado.",
            "Impossible de démarrer la gestion du fond d'écran animé.",
            "Não foi possível iniciar o controle do papel de parede animado.",
            "تعذر تشغيل إدارة الخلفية المتحركة.",
            "एनिमेटेड वॉलपेपर नियंत्रण शुरू नहीं हो सका।",
            "অ্যানিমেটেড ওয়ালপেপার নিয়ন্ত্রণ চালু করা যায়নি।",
            "اینیمیٹڈ وال پیپر کنٹرول شروع نہیں ہو سکا۔",
            "无法启动动态壁纸管理。")

        Add("Не удалось запустить управление анимированными обоями: {0}",
            "Could not start animated wallpaper controls: {0}",
            "Не вдалося запустити керування анімованими шпалерами: {0}",
            "Steuerung für animierte Hintergrundbilder konnte nicht gestartet werden: {0}",
            "Impossibile avviare i controlli dello sfondo animato: {0}",
            "No se pudo iniciar el control del fondo animado: {0}",
            "Impossible de démarrer la gestion du fond d'écran animé: {0}",
            "Não foi possível iniciar o controle do papel de parede animado: {0}",
            "تعذر تشغيل إدارة الخلفية المتحركة: {0}",
            "एनिमेटेड वॉलपेपर नियंत्रण शुरू नहीं हो सका: {0}",
            "অ্যানিমেটেড ওয়ালপেপার নিয়ন্ত্রণ চালু করা যায়নি: {0}",
            "اینیمیٹڈ وال پیپر کنٹرول شروع نہیں ہو سکا: {0}",
            "无法启动动态壁纸管理: {0}")
    End Sub

End Class
#End If
