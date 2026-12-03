Option Strict On

' <summary>
' Strings introduced by SPECIFICATION_SETTINGS_EXPANSION - the interface scale (§4.1),
' the file-type and shortcut dialogs (§3.4, §3.5), the history window (§7.2), the OCR
' cache row (§7.3) and the replace-or-merge import (§7.4).
'
' The forty-odd shortcut ACTIONS live here too. Ten of them - the recipient slots - are
' one placeholder string rather than ten entries, which is the same reason
' OcrLanguageCatalog shows endonyms: naming the same thing thirteen times over is work
' that buys nothing.
'
' Columns after the Russian key: en, uk, de, it, es, fr, pt, ar, hi, bn, ur, zh.
' Никогда не ставьте «умные» кавычки в литерал - VB считает U+201C/U+201D разделителями
' строки (see the localization rules in CLAUDE.md); используются «…» и 「…」.
' </summary>
Partial Public NotInheritable Class Localization

    Private Shared Sub AddSettingsExpansionStrings()

        ' --- interface scale (§4.1) -----------------------------------------------

        Add("Масштаб интерфейса",
            "Interface scale", "Масштаб інтерфейсу", "Oberflächenskalierung", "Scala dell'interfaccia",
            "Escala de la interfaz", "Échelle de l'interface", "Escala da interface",
            "مقياس الواجهة", "इंटरफ़ेस स्केल", "ইন্টারফেস স্কেল", "انٹرفیس اسکیل", "界面缩放")

        Add("Размер шрифта и элементов окна настроек. Применяется после его перезапуска.",
            "Font and control size of the settings window. Applied after it is reopened.",
            "Розмір шрифту та елементів вікна налаштувань. Застосовується після його перезапуску.",
            "Schrift- und Elementgröße des Einstellungsfensters. Wirksam nach dem Neuöffnen.",
            "Dimensione di testo ed elementi della finestra impostazioni. Attiva dopo la riapertura.",
            "Tamaño de texto y controles de la ventana de ajustes. Se aplica al reabrirla.",
            "Taille du texte et des éléments de la fenêtre des réglages. Appliquée après réouverture.",
            "Tamanho do texto e dos elementos da janela de configurações. Aplicado ao reabri-la.",
            "حجم الخط وعناصر نافذة الإعدادات. يُطبَّق بعد إعادة فتحها.",
            "सेटिंग्स विंडो के फ़ॉन्ट और नियंत्रणों का आकार। दोबारा खोलने पर लागू होता है।",
            "সেটিংস উইন্ডোর ফন্ট ও উপাদানের আকার। পুনরায় খুললে প্রযোজ্য।",
            "ترتیبات ونڈو کے فونٹ اور عناصر کا سائز۔ دوبارہ کھولنے پر لاگو ہوتا ہے۔",
            "设置窗口的字体与控件大小。重新打开后生效。")

        Add("Системный",
            "System", "Системний", "System", "Di sistema", "Del sistema", "Système", "Do sistema",
            "النظام", "सिस्टम", "সিস্টেম", "سسٹم", "系统")

        Add("Новый масштаб применится после перезапуска окна настроек. Перезапустить сейчас?",
            "The new scale applies once the settings window is reopened. Reopen it now?",
            "Новий масштаб застосується після перезапуску вікна налаштувань. Перезапустити зараз?",
            "Die neue Skalierung wirkt nach dem Neuöffnen des Einstellungsfensters. Jetzt neu öffnen?",
            "La nuova scala si applica dopo la riapertura della finestra impostazioni. Riaprirla ora?",
            "La nueva escala se aplica al reabrir la ventana de ajustes. ¿Reabrirla ahora?",
            "La nouvelle échelle s'applique après réouverture de la fenêtre des réglages. La rouvrir maintenant ?",
            "A nova escala é aplicada ao reabrir a janela de configurações. Reabrir agora?",
            "يُطبَّق المقياس الجديد بعد إعادة فتح نافذة الإعدادات. إعادة فتحها الآن؟",
            "नया स्केल सेटिंग्स विंडो दोबारा खोलने पर लागू होगा। अभी दोबारा खोलें?",
            "নতুন স্কেল সেটিংস উইন্ডো পুনরায় খুললে কার্যকর হবে। এখনই খুলবেন?",
            "نیا اسکیل ترتیبات ونڈو دوبارہ کھولنے پر لاگو ہوگا۔ ابھی دوبارہ کھولیں؟",
            "新的缩放会在重新打开设置窗口后生效。现在重新打开吗？")

        ' --- shared small captions --------------------------------------------------

        Add("ОК", "OK", "OK", "OK", "OK", "Aceptar", "OK", "OK",
            "موافق", "ठीक है", "ঠিক আছে", "ٹھیک ہے", "确定")

        Add("Настроить..",
            "Configure..", "Налаштувати..", "Einrichten..", "Configura..", "Configurar..",
            "Configurer..", "Configurar..", "إعداد..", "कॉन्फ़िगर करें..", "কনফিগার করুন..",
            "ترتیب دیں..", "配置..")

        Add("Очистить", "Clear", "Очистити", "Leeren", "Svuota", "Vaciar", "Vider", "Limpar",
            "مسح", "साफ़ करें", "পরিষ্কার করুন", "صاف کریں", "清空")

        Add("Сбросить", "Reset", "Скинути", "Zurücksetzen", "Reimposta", "Restablecer",
            "Réinitialiser", "Redefinir", "إعادة تعيين", "रीसेट करें", "রিসেট করুন",
            "ری سیٹ کریں", "重置")

        Add("Сбросить всё",
            "Reset all", "Скинути все", "Alles zurücksetzen", "Reimposta tutto", "Restablecer todo",
            "Tout réinitialiser", "Redefinir tudo", "إعادة تعيين الكل", "सब कुछ रीसेट करें",
            "সব রিসেট করুন", "سب ری سیٹ کریں", "全部重置")

        ' --- file types (§3.4) ------------------------------------------------------

        Add("Изображения",
            "Images", "Зображення", "Bilder", "Immagini", "Imágenes", "Images", "Imagens",
            "الصور", "छवियाँ", "ছবি", "تصاویر", "图片")

        Add("Аудио", "Audio", "Аудіо", "Audio", "Audio", "Audio", "Audio", "Áudio",
            "الصوت", "ऑडियो", "অডিও", "آڈیو", "音频")

        Add("Другие поддерживаемые",
            "Other supported", "Інші підтримувані", "Weitere unterstützte", "Altri supportati",
            "Otros compatibles", "Autres pris en charge", "Outros suportados",
            "أنواع مدعومة أخرى", "अन्य समर्थित", "অন্যান্য সমর্থিত", "دیگر معاون", "其他受支持格式")

        Add("Выберите группы и отдельные форматы. Если отмечено всё - показываются все поддерживаемые.",
            "Pick groups or single formats. With everything ticked, all supported formats are shown.",
            "Виберіть групи й окремі формати. Якщо позначено все - показуються всі підтримувані.",
            "Wählen Sie Gruppen oder einzelne Formate. Ist alles markiert, werden alle unterstützten gezeigt.",
            "Scegli gruppi o singoli formati. Se è tutto selezionato, vengono mostrati tutti quelli supportati.",
            "Elija grupos o formatos sueltos. Con todo marcado se muestran todos los compatibles.",
            "Choisissez des groupes ou des formats isolés. Tout coché, tous les formats pris en charge sont affichés.",
            "Escolha grupos ou formatos avulsos. Com tudo marcado, todos os suportados são exibidos.",
            "اختر مجموعات أو صيغًا مفردة. عند تحديد الكل تُعرض جميع الصيغ المدعومة.",
            "समूह या अलग-अलग प्रारूप चुनें। सब चुने होने पर सभी समर्थित प्रारूप दिखते हैं।",
            "গ্রুপ বা আলাদা ফরম্যাট বেছে নিন। সব চিহ্নিত থাকলে সব সমর্থিত ফরম্যাট দেখানো হয়।",
            "گروپ یا انفرادی فارمیٹ منتخب کریں۔ سب منتخب ہونے پر تمام معاون فارمیٹ دکھائے جاتے ہیں۔",
            "选择分组或单个格式。全部勾选时显示所有受支持的格式。")

        ' --- shortcuts dialog (§3.5) ------------------------------------------------

        Add("Сочетания клавиш",
            "Keyboard shortcuts", "Сполучення клавіш", "Tastenkombinationen", "Scorciatoie da tastiera",
            "Atajos de teclado", "Raccourcis clavier", "Atalhos de teclado",
            "اختصارات لوحة المفاتيح", "कीबोर्ड शॉर्टकट", "কীবোর্ড শর্টকাট", "کی بورڈ شارٹ کٹس", "键盘快捷键")

        Add("Переназначьте клавиши действий. Системные сочетания, F11 и Esc остаются за программой.",
            "Rebind the action keys. System combinations, F11 and Esc stay with the program.",
            "Перепризначте клавіші дій. Системні сполучення, F11 та Esc лишаються за програмою.",
            "Belegen Sie die Aktionstasten neu. Systemkombinationen, F11 und Esc bleiben beim Programm.",
            "Riassegna i tasti delle azioni. Le combinazioni di sistema, F11 ed Esc restano al programma.",
            "Reasigne las teclas de acción. Las combinaciones del sistema, F11 y Esc siguen siendo del programa.",
            "Réattribuez les touches d'action. Les combinaisons système, F11 et Échap restent au programme.",
            "Reatribua as teclas de ação. As combinações do sistema, F11 e Esc continuam com o programa.",
            "أعد تعيين مفاتيح الإجراءات. تبقى اختصارات النظام وF11 وEsc للبرنامج.",
            "क्रियाओं की कुंजियाँ बदलें। सिस्टम संयोजन, F11 और Esc प्रोग्राम के पास रहते हैं।",
            "ক্রিয়ার কী পুনরায় নির্ধারণ করুন। সিস্টেম কম্বিনেশন, F11 ও Esc প্রোগ্রামের কাছেই থাকে।",
            "ایکشن کیز دوبارہ تفویض کریں۔ سسٹم امتزاج، F11 اور Esc پروگرام کے پاس رہتے ہیں۔",
            "重新指定操作按键。系统组合键、F11 和 Esc 仍归程序所有。")

        Add("Действие", "Action", "Дія", "Aktion", "Azione", "Acción", "Action", "Ação",
            "الإجراء", "क्रिया", "ক্রিয়া", "عمل", "操作")

        Add("Сочетание",
            "Shortcut", "Сполучення", "Kombination", "Combinazione", "Combinación", "Combinaison",
            "Combinação", "الاختصار", "शॉर्टकट", "শর্টকাট", "شارٹ کٹ", "快捷键")

        Add("Не назначено",
            "Not assigned", "Не призначено", "Nicht zugewiesen", "Non assegnata", "Sin asignar",
            "Non attribué", "Não atribuído", "غير معيَّن", "निर्दिष्ट नहीं", "নির্ধারিত নয়",
            "تفویض نہیں", "未指定")

        Add("Снять сочетание",
            "Remove the shortcut", "Зняти сполучення", "Kombination entfernen", "Rimuovi la combinazione",
            "Quitar la combinación", "Supprimer la combinaison", "Remover a combinação",
            "إزالة الاختصار", "शॉर्टकट हटाएँ", "শর্টকাট সরান", "شارٹ کٹ ہٹائیں", "移除快捷键")

        Add("Выберите действие, поставьте курсор в поле и нажмите сочетание. Esc отменяет запись.",
            "Pick an action, put the cursor in the field and press the combination. Esc cancels the capture.",
            "Виберіть дію, поставте курсор у поле й натисніть сполучення. Esc скасовує запис.",
            "Wählen Sie eine Aktion, klicken Sie ins Feld und drücken Sie die Kombination. Esc bricht ab.",
            "Scegli un'azione, porta il cursore nel campo e premi la combinazione. Esc annulla la registrazione.",
            "Elija una acción, ponga el cursor en el campo y pulse la combinación. Esc cancela la captura.",
            "Choisissez une action, placez le curseur dans le champ et appuyez sur la combinaison. Échap annule.",
            "Escolha uma ação, ponha o cursor no campo e pressione a combinação. Esc cancela a captura.",
            "اختر إجراءً، ضع المؤشر في الحقل واضغط الاختصار. يُلغي Esc التسجيل.",
            "कोई क्रिया चुनें, कर्सर फ़ील्ड में रखें और संयोजन दबाएँ। Esc रिकॉर्डिंग रद्द करता है।",
            "একটি ক্রিয়া বাছুন, কার্সার ফিল্ডে রাখুন এবং কম্বিনেশন চাপুন। Esc রেকর্ড বাতিল করে।",
            "کوئی عمل منتخب کریں، کرسر فیلڈ میں رکھیں اور امتزاج دبائیں۔ Esc ریکارڈنگ منسوخ کرتا ہے۔",
            "选择一个操作，把光标放进输入框并按下组合键。Esc 取消录制。")

        Add("Это сочетание зарезервировано системой или программой и не может быть назначено.",
            "This combination is reserved by the system or the program and cannot be assigned.",
            "Це сполучення зарезервоване системою або програмою і не може бути призначене.",
            "Diese Kombination ist vom System oder vom Programm belegt und kann nicht zugewiesen werden.",
            "Questa combinazione è riservata dal sistema o dal programma e non può essere assegnata.",
            "Esta combinación está reservada por el sistema o el programa y no puede asignarse.",
            "Cette combinaison est réservée par le système ou le programme et ne peut pas être attribuée.",
            "Esta combinação é reservada pelo sistema ou pelo programa e não pode ser atribuída.",
            "هذا الاختصار محجوز للنظام أو للبرنامج ولا يمكن تعيينه.",
            "यह संयोजन सिस्टम या प्रोग्राम द्वारा आरक्षित है और निर्दिष्ट नहीं किया जा सकता।",
            "এই কম্বিনেশনটি সিস্টেম বা প্রোগ্রামের জন্য সংরক্ষিত, নির্ধারণ করা যাবে না।",
            "یہ امتزاج سسٹم یا پروگرام کے لیے مخصوص ہے اور تفویض نہیں کیا جا سکتا۔",
            "该组合键由系统或程序保留，无法指定。")

        Add("Эту клавишу нельзя назначить: у неё нет стандартного имени, которое понимают другие программы.",
            "This key cannot be assigned: it has no standard name that other programs understand.",
            "Цю клавішу не можна призначити: вона не має стандартної назви, яку розуміють інші програми.",
            "Diese Taste kann nicht zugewiesen werden: Sie hat keinen Standardnamen, den andere Programme verstehen.",
            "Questo tasto non può essere assegnato: non ha un nome standard comprensibile ad altri programmi.",
            "Esta tecla no puede asignarse: no tiene un nombre estándar que otros programas entiendan.",
            "Cette touche ne peut pas être attribuée : elle n'a pas de nom standard que les autres programmes comprennent.",
            "Esta tecla não pode ser atribuída: ela não tem um nome padrão que outros programas entendam.",
            "لا يمكن تعيين هذا المفتاح: ليس له اسم قياسي تفهمه البرامج الأخرى.",
            "यह कुंजी निर्दिष्ट नहीं की जा सकती: इसका कोई मानक नाम नहीं है जिसे अन्य प्रोग्राम समझ सकें।",
            "এই কী নির্ধারণ করা যাবে না: এর কোনো আদর্শ নাম নেই যা অন্য প্রোগ্রাম বুঝতে পারে।",
            "اس کلید کو تفویض نہیں کیا جا سکتا: اس کا کوئی معیاری نام نہیں جسے دوسرے پروگرام سمجھ سکیں۔",
            "无法指定此按键：它没有其他程序能识别的标准名称。")

        Add("Сочетание {0} уже назначено действию «{1}».",
            "The combination {0} already belongs to «{1}».",
            "Сполучення {0} вже призначене дії «{1}».",
            "Die Kombination {0} gehört bereits zu «{1}».",
            "La combinazione {0} appartiene già a «{1}».",
            "La combinación {0} ya pertenece a «{1}».",
            "La combinaison {0} appartient déjà à «{1}».",
            "A combinação {0} já pertence a «{1}».",
            "الاختصار {0} معيَّن بالفعل للإجراء «{1}».",
            "संयोजन {0} पहले से «{1}» को दिया गया है।",
            "কম্বিনেশন {0} ইতিমধ্যে «{1}»-এর জন্য নির্ধারিত।",
            "امتزاج {0} پہلے ہی «{1}» کو دیا گیا ہے۔",
            "组合键 {0} 已属于「{1}」。")

        Add("Да - обменять сочетания, Нет - снять сочетание у этого действия.",
            "Yes - swap the combinations, No - leave that action without one.",
            "Так - обміняти сполучення, Ні - зняти сполучення в тієї дії.",
            "Ja - Kombinationen tauschen, Nein - jener Aktion die Kombination nehmen.",
            "Sì - scambia le combinazioni, No - lascia quell'azione senza.",
            "Sí - intercambiar las combinaciones, No - dejar esa acción sin ninguna.",
            "Oui - échanger les combinaisons, Non - laisser cette action sans combinaison.",
            "Sim - trocar as combinações, Não - deixar aquela ação sem nenhuma.",
            "نعم - تبادل الاختصارين، لا - ترك ذلك الإجراء بلا اختصار.",
            "हाँ - संयोजन आपस में बदलें, नहीं - उस क्रिया को बिना संयोजन छोड़ें।",
            "হ্যাঁ - কম্বিনেশন বিনিময় করুন, না - ওই ক্রিয়াকে কম্বিনেশন ছাড়াই রাখুন।",
            "ہاں - امتزاج تبدیل کریں، نہیں - اُس عمل کو بغیر امتزاج چھوڑ دیں۔",
            "是 - 交换组合键，否 - 让该操作没有组合键。")

        Add("Вернуть все сочетания к значениям по умолчанию?",
            "Reset every shortcut to its default?",
            "Повернути всі сполучення до типових значень?",
            "Alle Tastenkombinationen auf die Standardwerte zurücksetzen?",
            "Reimpostare tutte le combinazioni ai valori predefiniti?",
            "¿Restablecer todas las combinaciones a sus valores predeterminados?",
            "Réinitialiser toutes les combinaisons à leurs valeurs par défaut ?",
            "Redefinir todas as combinações para os valores padrão?",
            "إعادة كل الاختصارات إلى قيمها الافتراضية؟",
            "क्या सभी शॉर्टकट डिफ़ॉल्ट पर लौटा दें?",
            "সব শর্টকাট ডিফল্টে ফিরিয়ে আনবেন?",
            "کیا تمام شارٹ کٹس کو ڈیفالٹ پر واپس لائیں؟",
            "将所有快捷键恢复为默认值？")

        Add("Переместить в папку {0}",
            "Move to folder {0}", "Перемістити до теки {0}", "In Ordner {0} verschieben",
            "Sposta nella cartella {0}", "Mover a la carpeta {0}", "Déplacer vers le dossier {0}",
            "Mover para a pasta {0}", "النقل إلى المجلد {0}", "फ़ोल्डर {0} में ले जाएँ",
            "ফোল্ডার {0}-এ সরান", "فولڈر {0} میں منتقل کریں", "移动到文件夹 {0}")

        ' --- shortcut actions (§3.5) ------------------------------------------------

        Add("Первый файл",
            "First file", "Перший файл", "Erste Datei", "Primo file", "Primer archivo",
            "Premier fichier", "Primeiro arquivo", "الملف الأول", "पहली फ़ाइल", "প্রথম ফাইল",
            "پہلی فائل", "第一个文件")

        Add("Назад на 10 файлов",
            "Back 10 files", "Назад на 10 файлів", "10 Dateien zurück", "Indietro di 10 file",
            "Retroceder 10 archivos", "Reculer de 10 fichiers", "Voltar 10 arquivos",
            "الرجوع 10 ملفات", "10 फ़ाइल पीछे", "১০ ফাইল পিছনে", "10 فائلیں پیچھے", "后退 10 个文件")

        Add("Вперёд на 10 файлов",
            "Forward 10 files", "Уперед на 10 файлів", "10 Dateien vorwärts", "Avanti di 10 file",
            "Avanzar 10 archivos", "Avancer de 10 fichiers", "Avançar 10 arquivos",
            "التقدم 10 ملفات", "10 फ़ाइल आगे", "১০ ফাইল সামনে", "10 فائلیں آگے", "前进 10 个文件")

        Add("Назад на 100 файлов",
            "Back 100 files", "Назад на 100 файлів", "100 Dateien zurück", "Indietro di 100 file",
            "Retroceder 100 archivos", "Reculer de 100 fichiers", "Voltar 100 arquivos",
            "الرجوع 100 ملف", "100 फ़ाइल पीछे", "১০০ ফাইল পিছনে", "100 فائلیں پیچھے", "后退 100 个文件")

        Add("Вперёд на 100 файлов",
            "Forward 100 files", "Уперед на 100 файлів", "100 Dateien vorwärts", "Avanti di 100 file",
            "Avanzar 100 archivos", "Avancer de 100 fichiers", "Avançar 100 arquivos",
            "التقدم 100 ملف", "100 फ़ाइल आगे", "১০০ ফাইল সামনে", "100 فائلیں آگے", "前进 100 个文件")

        Add("Выбрать файл",
            "Choose a file", "Вибрати файл", "Datei wählen", "Scegli un file", "Elegir archivo",
            "Choisir un fichier", "Escolher arquivo", "اختيار ملف", "फ़ाइल चुनें", "ফাইল বাছুন",
            "فائل منتخب کریں", "选择文件")

        Add("Перейти к номеру файла",
            "Go to a file number", "Перейти до номера файлу", "Zu einer Dateinummer springen",
            "Vai al numero di file", "Ir al número de archivo", "Aller au numéro de fichier",
            "Ir para o número do arquivo", "الانتقال إلى رقم ملف", "फ़ाइल संख्या पर जाएँ",
            "ফাইল নম্বরে যান", "فائل نمبر پر جائیں", "跳转到文件编号")

        Add("Переименовать файл",
            "Rename the file", "Перейменувати файл", "Datei umbenennen", "Rinomina il file",
            "Renombrar el archivo", "Renommer le fichier", "Renomear o arquivo",
            "إعادة تسمية الملف", "फ़ाइल का नाम बदलें", "ফাইলের নাম বদলান", "فائل کا نام بدلیں", "重命名文件")

        Add("Удалить файл",
            "Delete the file", "Видалити файл", "Datei löschen", "Elimina il file",
            "Eliminar el archivo", "Supprimer le fichier", "Excluir o arquivo",
            "حذف الملف", "फ़ाइल हटाएँ", "ফাইল মুছুন", "فائل حذف کریں", "删除文件")

        Add("Удалить безвозвратно",
            "Delete permanently", "Видалити безповоротно", "Endgültig löschen", "Elimina definitivamente",
            "Eliminar definitivamente", "Supprimer définitivement", "Excluir definitivamente",
            "حذف نهائي", "स्थायी रूप से हटाएँ", "স্থায়ীভাবে মুছুন", "مستقل طور پر حذف کریں", "永久删除")

        Add("Отменить действие",
            "Undo", "Скасувати дію", "Rückgängig", "Annulla", "Deshacer", "Annuler", "Desfazer",
            "تراجع", "पूर्ववत करें", "পূর্বাবস্থায় ফিরুন", "واپس لیں", "撤销")

        Add("Повернуть по часовой стрелке",
            "Rotate clockwise", "Повернути за годинниковою стрілкою", "Im Uhrzeigersinn drehen",
            "Ruota in senso orario", "Girar en sentido horario", "Pivoter dans le sens horaire",
            "Girar no sentido horário", "التدوير باتجاه عقارب الساعة", "दक्षिणावर्त घुमाएँ",
            "ঘড়ির কাঁটার দিকে ঘোরান", "گھڑی کی سمت گھمائیں", "顺时针旋转")

        Add("Повернуть против часовой стрелки",
            "Rotate counter-clockwise", "Повернути проти годинникової стрілки", "Gegen den Uhrzeigersinn drehen",
            "Ruota in senso antiorario", "Girar en sentido antihorario", "Pivoter dans le sens antihoraire",
            "Girar no sentido anti-horário", "التدوير عكس عقارب الساعة", "वामावर्त घुमाएँ",
            "ঘড়ির কাঁটার উল্টো দিকে ঘোরান", "گھڑی کی مخالف سمت گھمائیں", "逆时针旋转")

        Add("Распознать и перевести",
            "Recognize and translate", "Розпізнати й перекласти", "Erkennen und übersetzen",
            "Riconosci e traduci", "Reconocer y traducir", "Reconnaître et traduire",
            "Reconhecer e traduzir", "التعرّف والترجمة", "पहचानें और अनुवाद करें",
            "শনাক্ত করে অনুবাদ করুন", "پہچانیں اور ترجمہ کریں", "识别并翻译")

        Add("Автоматическое распознавание",
            "Automatic recognition", "Автоматичне розпізнавання", "Automatische Erkennung",
            "Riconoscimento automatico", "Reconocimiento automático", "Reconnaissance automatique",
            "Reconhecimento automático", "التعرّف التلقائي", "स्वचालित पहचान",
            "স্বয়ংক্রিয় শনাক্তকরণ", "خودکار شناخت", "自动识别")

        Add("Полноэкранный режим",
            "Full screen", "Повноекранний режим", "Vollbildmodus", "Schermo intero",
            "Pantalla completa", "Plein écran", "Tela cheia", "وضع ملء الشاشة",
            "पूर्ण स्क्रीन", "পূর্ণ পর্দা", "فل اسکرین", "全屏模式")

        Add("Справка", "Help", "Довідка", "Hilfe", "Aiuto", "Ayuda", "Aide", "Ajuda",
            "مساعدة", "सहायता", "সহায়তা", "مدد", "帮助")

        Add("Открыть руководство на сайте",
            "Open the online task guide", "Відкрити посібник на сайті", "Online-Anleitung öffnen",
            "Apri la guida online", "Abrir la guía en línea", "Ouvrir le guide en ligne", "Abrir o guia on-line",
            "فتح الدليل على الموقع", "ऑनलाइन मार्गदर्शिका खोलें", "অনলাইন নির্দেশিকা খুলুন",
            "آن لائن رہنما کھولیں", "打开在线操作指南")

        Add("Панель изображений",
            "Image panel", "Панель зображень", "Bildleiste", "Pannello immagini",
            "Panel de imágenes", "Panneau d'images", "Painel de imagens",
            "لوحة الصور", "छवि पैनल", "ছবি প্যানেল", "تصویری پینل", "图片面板")

        ' L0297: the assignable command into scheduled file operations (no factory key).
        Add("Операции по расписанию",
            "Scheduled operations", "Операції за розкладом", "Geplante Vorgänge", "Operazioni pianificate",
            "Operaciones programadas", "Opérations planifiées", "Operações agendadas", "العمليات المجدولة",
            "शेड्यूल किए गए ऑपरेशन", "নির্ধারিত অপারেশন", "شیڈولڈ آپریشنز", "计划操作")

        Add("Увеличить масштаб",
            "Zoom in", "Збільшити масштаб", "Vergrößern", "Ingrandisci", "Acercar", "Zoom avant",
            "Ampliar", "تكبير", "ज़ूम इन", "জুম ইন", "زوم اِن", "放大")

        Add("Уменьшить масштаб",
            "Zoom out", "Зменшити масштаб", "Verkleinern", "Riduci", "Alejar", "Zoom arrière",
            "Reduzir", "تصغير", "ज़ूम आउट", "জুম আউট", "زوم آؤٹ", "缩小")

        Add("Вписать в окно",
            "Fit to the window", "Вписати у вікно", "An das Fenster anpassen", "Adatta alla finestra",
            "Ajustar a la ventana", "Ajuster à la fenêtre", "Ajustar à janela",
            "الملاءمة مع النافذة", "विंडो में फ़िट करें", "উইন্ডোতে ফিট করুন",
            "ونڈو میں فٹ کریں", "适应窗口")

        Add("Реальный размер",
            "Actual size", "Реальний розмір", "Originalgröße", "Dimensione reale", "Tamaño real",
            "Taille réelle", "Tamanho real", "الحجم الحقيقي", "वास्तविक आकार", "প্রকৃত আকার",
            "اصل سائز", "实际大小")

        ' --- history (§7.2) ---------------------------------------------------------

        Add("Недавние файлы и папки",
            "Recent files and folders", "Нещодавні файли та теки", "Zuletzt verwendete Dateien und Ordner",
            "File e cartelle recenti", "Archivos y carpetas recientes", "Fichiers et dossiers récents",
            "Arquivos e pastas recentes", "الملفات والمجلدات الأخيرة",
            "हाल की फ़ाइलें और फ़ोल्डर", "সাম্প্রতিক ফাইল ও ফোল্ডার",
            "حالیہ فائلیں اور فولڈرز", "最近的文件和文件夹")

        Add("Открыть историю",
            "Open the history", "Відкрити історію", "Verlauf öffnen", "Apri la cronologia",
            "Abrir el historial", "Ouvrir l'historique", "Abrir o histórico",
            "فتح السجل", "इतिहास खोलें", "ইতিহাস খুলুন", "تاریخچہ کھولیں", "打开历史记录")

        Add("Открыть запись, удалить одну или очистить историю целиком.",
            "Open an entry, remove one, or clear the whole history.",
            "Відкрити запис, видалити один або очистити історію повністю.",
            "Einen Eintrag öffnen, einen entfernen oder den ganzen Verlauf leeren.",
            "Apri una voce, rimuovine una o svuota tutta la cronologia.",
            "Abrir una entrada, quitar una o vaciar todo el historial.",
            "Ouvrir une entrée, en supprimer une ou vider tout l'historique.",
            "Abrir uma entrada, remover uma ou limpar todo o histórico.",
            "افتح عنصرًا أو احذف واحدًا أو امسح السجل بالكامل.",
            "कोई प्रविष्टि खोलें, एक हटाएँ या पूरा इतिहास साफ़ करें।",
            "একটি এন্ট্রি খুলুন, একটি সরান বা পুরো ইতিহাস মুছুন।",
            "کوئی اندراج کھولیں، ایک ہٹائیں یا پورا تاریخچہ صاف کریں۔",
            "打开一条记录、删除一条，或清空整个历史。")

        Add("Папки", "Folders", "Теки", "Ordner", "Cartelle", "Carpetas", "Dossiers", "Pastas",
            "المجلدات", "फ़ोल्डर", "ফোল্ডার", "فولڈرز", "文件夹")

        Add("Очистить весь список?",
            "Clear the whole list?", "Очистити весь список?", "Die ganze Liste leeren?",
            "Svuotare l'intero elenco?", "¿Vaciar toda la lista?", "Vider toute la liste ?",
            "Limpar a lista inteira?", "مسح القائمة بالكامل؟", "क्या पूरी सूची साफ़ करें?",
            "পুরো তালিকা মুছবেন?", "کیا پوری فہرست صاف کریں؟", "清空整个列表？")

        ' --- OCR cache (§7.3) -------------------------------------------------------

        Add("Занято на диске",
            "Used on disk", "Зайнято на диску", "Belegt auf der Festplatte", "Spazio su disco usato",
            "Ocupado en disco", "Occupé sur le disque", "Ocupado no disco",
            "المستخدَم على القرص", "डिस्क पर उपयोग", "ডিস্কে ব্যবহৃত", "ڈسک پر استعمال", "占用磁盘")

        Add("Сколько места занимают сохранённые результаты распознавания и перевода. Очистка не меняет настройки OCR и не удаляет языковые данные - текст распознаётся заново.",
            "How much room the stored recognition and translation results take. Clearing changes no OCR setting and removes no language data - the text is recognized again.",
            "Скільки місця займають збережені результати розпізнавання й перекладу. Очищення не змінює налаштування OCR і не видаляє мовні дані - текст розпізнається знову.",
            "Wie viel Raum die gespeicherten Erkennungs- und Übersetzungsergebnisse belegen. Leeren ändert keine OCR-Einstellung und löscht keine Sprachdaten - der Text wird neu erkannt.",
            "Quanto spazio occupano i risultati salvati di riconoscimento e traduzione. Svuotare non cambia le impostazioni OCR e non rimuove i dati linguistici - il testo viene riconosciuto di nuovo.",
            "Cuánto espacio ocupan los resultados guardados de reconocimiento y traducción. Vaciar no cambia los ajustes de OCR ni elimina los datos de idioma - el texto se vuelve a reconocer.",
            "Place occupée par les résultats enregistrés de reconnaissance et de traduction. Vider ne modifie aucun réglage OCR et ne supprime pas les données de langue - le texte est reconnu à nouveau.",
            "Quanto espaço ocupam os resultados salvos de reconhecimento e tradução. Limpar não altera as configurações de OCR nem remove os dados de idioma - o texto é reconhecido de novo.",
            "كم يشغل من المكان نتائج التعرّف والترجمة المحفوظة. المسح لا يغيّر إعدادات OCR ولا يحذف البيانات اللغوية - يُتعرّف على النص من جديد.",
            "सहेजे गए पहचान और अनुवाद परिणाम कितनी जगह लेते हैं। साफ़ करने से OCR सेटिंग्स नहीं बदलतीं और भाषा डेटा नहीं हटता - पाठ फिर से पहचाना जाता है।",
            "সংরক্ষিত শনাক্তকরণ ও অনুবাদ ফলাফল কত জায়গা নেয়। পরিষ্কার করলে OCR সেটিংস বদলায় না এবং ভাষার ডেটা মুছে যায় না - লেখা আবার শনাক্ত হয়।",
            "محفوظ شناخت اور ترجمہ نتائج کتنی جگہ لیتے ہیں۔ صاف کرنے سے OCR ترتیبات نہیں بدلتیں اور زبان کا ڈیٹا نہیں مٹتا - متن دوبارہ شناخت ہوتا ہے۔",
            "保存的识别和翻译结果占用多少空间。清空不会更改 OCR 设置，也不会删除语言数据 - 文本会重新识别。")

        Add("Очистить кэш",
            "Clear the cache", "Очистити кеш", "Cache leeren", "Svuota la cache", "Vaciar la caché",
            "Vider le cache", "Limpar a cache", "مسح الذاكرة المؤقتة", "कैश साफ़ करें",
            "ক্যাশ পরিষ্কার করুন", "کیش صاف کریں", "清除缓存")

        ' APP-SETTINGS section 9 (specification 183): a cache measured at 0 bytes has nothing to clear, so the
        ' button says so instead of asking a question whose answer changes nothing.
        Add("Очищать нечего: кэш пуст.",
            "Nothing to clear: the cache is empty.", "Нічого очищати: кеш порожній.", "Nichts zu leeren: Der Cache ist leer.",
            "Niente da svuotare: la cache è vuota.", "Nada que vaciar: la caché está vacía.", "Rien à vider : le cache est vide.",
            "Nada a limpar: o cache está vazio.", "لا شيء لمسحه: الذاكرة المؤقتة فارغة.", "साफ़ करने के लिए कुछ नहीं: कैश खाली है।",
            "পরিষ্কার করার কিছু নেই: ক্যাশ খালি।", "صاف کرنے کے لیے کچھ نہیں: کیش خالی ہے۔", "无需清除：缓存为空。")

        Add("Удалить сохранённые результаты распознавания? Настройки OCR не изменятся.",
            "Delete the stored recognition results? The OCR settings stay as they are.",
            "Видалити збережені результати розпізнавання? Налаштування OCR не зміняться.",
            "Die gespeicherten Erkennungsergebnisse löschen? Die OCR-Einstellungen bleiben unverändert.",
            "Eliminare i risultati di riconoscimento salvati? Le impostazioni OCR non cambiano.",
            "¿Eliminar los resultados de reconocimiento guardados? Los ajustes de OCR no cambian.",
            "Supprimer les résultats de reconnaissance enregistrés ? Les réglages OCR restent inchangés.",
            "Excluir os resultados de reconhecimento salvos? As configurações de OCR não mudam.",
            "حذف نتائج التعرّف المحفوظة؟ لن تتغيّر إعدادات OCR.",
            "क्या सहेजे गए पहचान परिणाम हटाएँ? OCR सेटिंग्स नहीं बदलेंगी।",
            "সংরক্ষিত শনাক্তকরণ ফলাফল মুছবেন? OCR সেটিংস বদলাবে না।",
            "کیا محفوظ شناخت نتائج حذف کریں؟ OCR ترتیبات نہیں بدلیں گی۔",
            "删除已保存的识别结果吗？OCR 设置不会改变。")

        Add("{0} МБ", "{0} MB", "{0} МБ", "{0} MB", "{0} MB", "{0} MB", "{0} Mo", "{0} MB",
            "{0} م.ب", "{0} एमबी", "{0} এমবি", "{0} ایم بی", "{0} MB")

        ' --- Storage page cache rows (130 §3.3) -------------------------------------

        Add("Обновить",
            "Refresh", "Оновити", "Aktualisieren", "Aggiorna", "Actualizar",
            "Actualiser", "Atualizar", "تحديث", "रिफ्रेश", "রিফ্রেশ", "ریفریش", "刷新")

        Add("Неизвестно",
            "Unknown", "Невідомо", "Unbekannt", "Sconosciuto", "Desconocido",
            "Inconnu", "Desconhecido", "غير معروف", "अज्ञात", "অজানা", "نامعلوم", "未知")

        Add("Не удалось измерить: {0}. Кнопка «Обновить» повторит попытку.",
            "Could not measure: {0}. The Refresh button will try again.",
            "Не вдалося виміряти: {0}. Кнопка «Оновити» повторить спробу.",
            "Messen nicht möglich: {0}. Die Schaltfläche »Aktualisieren« versucht es erneut.",
            "Impossibile misurare: {0}. Il pulsante Aggiorna riproverà.",
            "No se pudo medir: {0}. El botón Actualizar lo reintentará.",
            "Impossible de mesurer : {0}. Le bouton Actualiser réessaiera.",
            "Não foi possível medir: {0}. O botão Atualizar tentará de novo.",
            "تعذّر القياس: {0}. زر «تحديث» سيحاول مجددًا.",
            "मापन नहीं हो सका: {0}. रिफ्रेश बटन फिर कोशिश करेगा।",
            "মাপা যায়নি: {0}. রিফ্রেশ বোতাম আবার চেষ্টা করবে।",
            "ماپنا ممکن نہیں: {0}. ریفریش بٹن دوبارہ کوشش کرے گا۔",
            "无法测量：{0}。「刷新」按钮会重试。")

        ' 219 §5: the reset row's two answers - the act, and the honest no-op at the anchor.
        Add("Позиция панели получателей сброшена.", "The destination panel position has been reset.", "Позицію панелі отримувачів скинуто.", "Die Position der Zieltabelle wurde zurückgesetzt.", "La posizione della tabella delle destinazioni è stata ripristinata.", "La posición del panel de destinos se ha restablecido.", "La position du panneau des destinations a été réinitialisée.", "A posição do painel de destinos foi redefinida.", "تمت إعادة ضبط موضع لوحة الوجهات.", "गंतव्य पैनल की स्थिति रीसेट कर दी गई है।", "গন্তব্য প্যানেলের অবস্থান রিসেট করা হয়েছে।", "منزل پینل کی پوزیشن ری سیٹ کر دی گئی ہے۔", "目标面板位置已重置。")
        Add("Панель получателей уже у своего угла.", "The destination panel is already at its corner.", "Панель отримувачів уже у своєму куті.", "Die Zieltabelle ist bereits in ihrer Ecke.", "La tabella delle destinazioni è già nel suo angolo.", "El panel de destinos ya está en su esquina.", "Le panneau des destinations est déjà dans son coin.", "O painel de destinos já está no seu canto.", "لوحة الوجهات بالفعل في زاويتها.", "गंतव्य पैनल पहले से ही अपने कोने पर है।", "গন্তব্য প্যানেল আগেই তার কোণে আছে।", "منزل پینل پہلے ہی اپنے کونے پر ہے۔", "目标面板已在其角落。")
        Add("Кэш декодирования очищен.",
            "Decode cache cleared.", "Кеш декодування очищено.", "Dekodierer-Cache geleert.",
            "Cache di decodifica svuotata.", "Caché de decodificado vaciada.", "Cache de décodage vidé.",
            "Cache de decodificação limpo.", "تم مسح ذاكرة فك الترميز.", "डिकोड कैश साफ़ हो गया।",
            "ডিকোড ক্যাশ পরিষ্কার হয়েছে।", "ڈی کوڈ کیش صاف ہو گیا۔", "解码缓存已清空。")

        Add("Кэш миниатюр очищен.",
            "Thumbnail cache cleared.", "Кеш мініатюр очищено.", "Vorschaubild-Cache geleert.",
            "Cache delle miniature svuotata.", "Caché de miniaturas vaciada.", "Cache des miniatures vidé.",
            "Cache de miniaturas limpo.", "تم مسح ذاكرة الصور المصغرة.", "थंबनेल कैश साफ़ हो गया।",
            "থাম্বনেইল ক্যাশ পরিষ্কার হয়েছে।", "تھمب نیل کیش صاف ہو گیا۔", "缩略图缓存已清空。")

        Add("Сохранённые результаты распознавания удалены.",
            "Stored recognition results deleted.", "Збережені результати розпізнавання видалено.",
            "Gespeicherte Erkennungsergebnisse gelöscht.", "Risultati di riconoscimento salvati eliminati.",
            "Resultados de reconocimiento guardados eliminados.", "Résultats de reconnaissance enregistrés supprimés.",
            "Resultados de reconhecimento salvos excluídos.", "تم حذف نتائج التعرّف المحفوظة.",
            "सहेजे गए पहचान परिणाम हटा दिए गए।", "সংরক্ষিত শনাক্তকরণ ফলাফল মুছে ফেলা হয়েছে।",
            "محفوظ شناخت نتائج حذف ہو گئے۔", "已删除保存的识别结果。")

        Add("Сколько места занимают временные копии записей открытых архивов. Очистка убирает только оставшиеся копии - открытый архив продолжит работать.",
            "How much room the temporary copies of opened archive entries take. Clearing removes only the copies left behind - an open archive keeps working.",
            "Скільки місця займають тимчасові копії записів відкритих архівів. Очищення прибирає лише копії, що залишилися - відкритий архів продовжить працювати.",
            "Wie viel Raum die temporären Kopien geöffneter Archiveinträge belegen. Leeren entfernt nur zurückgebliebene Kopien - ein geöffnetes Archiv arbeitet weiter.",
            "Quanto spazio occupano le copie temporanee delle voci degli archivi aperti. Svuotare rimuove solo le copie rimaste - un archivio aperto continua a funzionare.",
            "Cuánto espacio ocupan las copias temporales de las entradas de archivos abiertos. Vaciar elimina solo las copias que quedaron - un archivo abierto sigue funcionando.",
            "Place occupée par les copies temporaires des entrées des archives ouvertes. Vider ne supprime que les copies restées - une archive ouverte continue de fonctionner.",
            "Quanto espaço ocupam as cópias temporárias das entradas de arquivos abertos. Limpar remove apenas as cópias que ficaram - um arquivo aberto continua funcionando.",
            "كم تشغل من المكان النسخ المؤقتة لإدخالات الأرشيف المفتوح. المسح يزيل النسخ المتبقية فقط - الأرشيف المفتوح يواصل العمل.",
            "खुले संग्रह प्रविष्टियों की अस्थायी प्रतियाँ कितनी जगह लेती हैं। साफ़ करने से केवल बची प्रतियाँ हटती हैं - खुला संग्रह काम करता रहता है।",
            "খোলা আর্কাইভ এন্ট্রির অস্থায়ী কপি কত জায়গা নেয়। পরিষ্কার করলে শুধু বাকি থাকা কপিগুলো মুছে যায় - খোলা আর্কাইভ কাজ চালিয়ে যায়।",
            "کھلے آرکائو انٹریوں کی عارضی کاپیاں کتنی جگہ لیتی ہیں۔ صاف کرنے سے صرف بچی کاپیاں ہٹتی ہیں - کھلا آرکائو کام کرتا رہتا ہے۔",
            "打开的归档条目的临时副本占用多少空间。清空只清除遗留的副本 - 打开的归档继续正常工作。")

        Add("Удалить временные копии записей архивов? Открытые архивы продолжат работать.",
            "Delete the temporary copies of archive entries? Open archives keep working.",
            "Видалити тимчасові копії записів архівів? Відкриті архіви продовжать працювати.",
            "Temporäre Kopien von Archiveinträgen löschen? Geöffnete Archive arbeiten weiter.",
            "Eliminare le copie temporanee delle voci degli archivi? Gli archivi aperti continuano a funzionare.",
            "¿Eliminar las copias temporales de las entradas de los archivos? Los archivos abiertos siguen funcionando.",
            "Supprimer les copies temporaires des entrées d'archives ? Les archives ouvertes continuent de fonctionner.",
            "Excluir as cópias temporárias das entradas dos arquivos? Arquivos abertos continuam funcionando.",
            "حذف النسخ المؤقتة لإدخالات الأرشيف؟ الأرشيف المفتوح يواصل العمل.",
            "संग्रह प्रविष्टियों की अस्थायी प्रतियाँ हटाएँ? खुले संग्रह काम करते रहेंगे।",
            "আর্কাইভ এন্ট্রির অস্থায়ী কপি মুছবেন? খোলা আর্কাইভ কাজ চালিয়ে যাবে।",
            "آرکائو انٹریوں کی عارضی کاپیاں حذف کریں؟ کھلے آرکائو کام کرتے رہیں گے۔",
            "删除归档条目的临时副本吗？打开的归档继续正常工作。")

        Add("Временные копии архивов удалены.",
            "Temporary archive copies deleted.", "Тимчасові копії архівів видалено.",
            "Temporäre Archivkopien gelöscht.", "Copie temporanee degli archivi eliminate.",
            "Copias temporales de archivos eliminadas.", "Copies temporaires des archives supprimées.",
            "Cópias temporárias de arquivos excluídas.", "تم حذف النسخ المؤقتة للأرشيف.",
            "संग्रह की अस्थायी प्रतियाँ हटा दी गईं।", "আর্কাইভের অস্থায়ী কপি মুছে ফেলা হয়েছে।",
            "آرکائو کی عارضی کاپیاں حذف ہو گئیں۔", "归档临时副本已删除。")

        Add("Удалено: {0}. Активных сеансов оставлено: {1}.",
            "Deleted: {0}. Active sessions kept: {1}.",
            "Видалено: {0}. Активних сеансів залишено: {1}.",
            "Gelöscht: {0}. Aktive Sitzungen behalten: {1}.",
            "Eliminati: {0}. Sessioni attive mantenute: {1}.",
            "Eliminados: {0}. Sesiones activas conservadas: {1}.",
            "Supprimés : {0}. Sessions actives conservées : {1}.",
            "Excluídos: {0}. Sessões ativas mantidas: {1}.",
            "تم حذف: {0}. الجلسات النشطة المحتفظ بها: {1}.",
            "हटाए गए: {0}. सक्रिय सत्र रखे गए: {1}।",
            "মুছে ফেলা হয়েছে: {0}। সক্রিয় সেশন রাখা হয়েছে: {1}।",
            "حذف شدہ: {0}۔ فعال سیشن برقرار رکھے گئے: {1}۔",
            "已删除：{0}。保留的活动会话：{1}。")

        Add("Ничего не удалено: активных сеансов оставлено {0}.",
            "Nothing deleted: {0} active sessions kept.",
            "Нічого не видалено: активних сеансів залишено {0}.",
            "Nichts gelöscht: {0} aktive Sitzungen behalten.",
            "Nulla eliminato: {0} sessioni attive mantenute.",
            "No se eliminó nada: se conservaron {0} sesiones activas.",
            "Rien supprimé : {0} sessions actives conservées.",
            "Nada foi excluído: {0} sessões ativas mantidas.",
            "لم يتم حذف شيء: تم الاحتفاظ بـ {0} من الجلسات النشطة.",
            "कुछ नहीं हटाया गया: {0} सक्रिय सत्र रखे गए।",
            "কিছুই মোছা হয়নি: {0}টি সক্রিয় সেশন রাখা হয়েছে।",
            "کچھ حذف نہیں ہوا: {0} فعال سیشن برقرار رکھے گئے۔",
            "未删除任何内容：保留了 {0} 个活动会话。")

        Add("Не удалось очистить ({0}): {1}",
            "Could not clear ({0}): {1}",
            "Не вдалося очистити ({0}): {1}",
            "Konnte nicht geleert werden ({0}): {1}",
            "Impossibile svuotare ({0}): {1}",
            "No se pudo vaciar ({0}): {1}",
            "Impossible de vider ({0}) : {1}",
            "Não foi possível limpar ({0}): {1}",
            "تعذر المسح ({0}): {1}",
            "साफ़ नहीं किया जा सका ({0}): {1}",
            "পরিষ্কার করা যায়নি ({0}): {1}",
            "صاف نہیں کیا جا سکا ({0}): {1}",
            "无法清空（{0}）：{1}")

        Add("Очищено частично: удалено {0}, не удалось удалить {1}. {2}",
            "Partially cleared: {0} deleted, {1} failed. {2}",
            "Очищено частково: видалено {0}, не вдалося видалити {1}. {2}",
            "Teilweise geleert: {0} gelöscht, {1} fehlgeschlagen. {2}",
            "Svuotamento parziale: {0} eliminati, {1} non riusciti. {2}",
            "Vaciado parcial: {0} eliminados, {1} con error. {2}",
            "Vidage partiel : {0} supprimés, {1} échecs. {2}",
            "Limpeza parcial: {0} excluídos, {1} falharam. {2}",
            "تم المسح جزئيا: تم حذف {0}، وتعذر حذف {1}. {2}",
            "आंशिक रूप से साफ़ किया गया: {0} हटाए गए, {1} विफल। {2}",
            "আংশিকভাবে পরিষ্কার হয়েছে: {0}টি মোছা হয়েছে, {1}টি ব্যর্থ। {2}",
            "جزوی طور پر صاف کیا گیا: {0} حذف ہوئے، {1} ناکام رہے۔ {2}",
            "已部分清空：删除 {0} 项，失败 {1} 项。{2}")

        Add("Очищено частично: удалено {0}, активных сеансов оставлено {1}, не удалось удалить {2}. {3}",
            "Partially cleared: {0} deleted, {1} active sessions kept, {2} failed. {3}",
            "Очищено частково: видалено {0}, активних сеансів залишено {1}, не вдалося видалити {2}. {3}",
            "Teilweise geleert: {0} gelöscht, {1} aktive Sitzungen behalten, {2} fehlgeschlagen. {3}",
            "Svuotamento parziale: {0} eliminati, {1} sessioni attive mantenute, {2} non riusciti. {3}",
            "Vaciado parcial: {0} eliminados, {1} sesiones activas conservadas, {2} con error. {3}",
            "Vidage partiel : {0} supprimés, {1} sessions actives conservées, {2} échecs. {3}",
            "Limpeza parcial: {0} excluídos, {1} sessões ativas mantidas, {2} falharam. {3}",
            "تم المسح جزئيا: تم حذف {0}، وتم الاحتفاظ بـ {1} من الجلسات النشطة، وتعذر حذف {2}. {3}",
            "आंशिक रूप से साफ़ किया गया: {0} हटाए गए, {1} सक्रिय सत्र रखे गए, {2} विफल। {3}",
            "আংশিকভাবে পরিষ্কার হয়েছে: {0}টি মোছা হয়েছে, {1}টি সক্রিয় সেশন রাখা হয়েছে, {2}টি ব্যর্থ। {3}",
            "جزوی طور پر صاف کیا گیا: {0} حذف ہوئے، {1} فعال سیشن برقرار رکھے گئے، {2} ناکام رہے۔ {3}",
            "已部分清空：删除 {0} 项，保留 {1} 个活动会话，失败 {2} 项。{3}")

        Add("Сетевые ресурсы",
            "Network resources", "Мережеві ресурси", "Netzwerkressourcen", "Risorse di rete",
            "Recursos de red", "Ressources réseau", "Recursos de rede", "موارد الشبكة",
            "नेटवर्क संसाधन", "নেটওয়ার্ক রিসোর্স", "نیٹ ورک وسائل", "网络资源")

        Add("Сколько места занимают временные копии файлов сетевых ресурсов. Очистка не прерывает активные подключения - копия загрузится заново при обращении.",
            "How much room the temporary copies of network resource files take. Clearing interrupts no active connection - a copy is fetched again when needed.",
            "Скільки місця займають тимчасові копії файлів мережевих ресурсів. Очищення не перериває активні підключення - копія завантажиться знову при зверненні.",
            "Wie viel Raum die temporären Kopien von Netzwerkressourcen-Dateien belegen. Leeren unterbricht keine aktive Verbindung - eine Kopie wird bei Bedarf neu geladen.",
            "Quanto spazio occupano le copie temporanee dei file delle risorse di rete. Svuotare non interrompe le connessioni attive - la copia viene riscaricata quando serve.",
            "Cuánto espacio ocupan las copias temporales de los archivos de recursos de red. Vaciar no interrumpe las conexiones activas - la copia se descarga de nuevo cuando se necesita.",
            "Place occupée par les copies temporaires des fichiers des ressources réseau. Vider n'interrompt aucune connexion active - la copie est retéléchargée quand nécessaire.",
            "Quanto espaço ocupam as cópias temporárias dos arquivos de recursos de rede. Limpar não interrompe conexões ativas - a cópia é baixada de novo quando necessário.",
            "كم تشغل من المكان النسخ المؤقتة لملفات موارد الشبكة. المسح لا يقطع الاتصالات النشطة - تُحمَّل النسخة من جديد عند الحاجة.",
            "नेटवर्क संसाधन फ़ाइलों की अस्थायी प्रतियाँ कितनी जगह लेती हैं। साफ़ करने से सक्रिय कनेक्शन नहीं टूटते - ज़रूरत पर प्रति फिर से डाउनलोड हो जाती है।",
            "নেটওয়ার্ক রিসোর্স ফাইলের অস্থায়ী কপি কত জায়গা নেয়। পরিষ্কার করলে সক্রিয় সংযোগ ভাঙে না - দরকারে কপি আবার ডাউনলোড হয়।",
            "نیٹ ورک وسائل کی فائلوں کی عارضی کاپیاں کتنی جگہ لیتی ہیں۔ صاف کرنے سے فعال کنکشن منقطع نہیں ہوتے - ضرورت پر کاپی دوبارہ ڈاؤن لوڈ ہو جاتی ہے۔",
            "网络资源文件的临时副本占用多少空间。清空不会中断活动连接 - 需要时会重新下载副本。")

        Add("Удалить временные копии файлов сетевых ресурсов? Активные подключения не пострадают.",
            "Delete the temporary copies of network resource files? Active connections are not affected.",
            "Видалити тимчасові копії файлів мережевих ресурсів? Активні підключення не постраждають.",
            "Temporäre Kopien von Netzwerkressourcen-Dateien löschen? Aktive Verbindungen bleiben unberührt.",
            "Eliminare le copie temporanee dei file delle risorse di rete? Le connessioni attive non ne risentono.",
            "¿Eliminar las copias temporales de los archivos de recursos de red? Las conexiones activas no se ven afectadas.",
            "Supprimer les copies temporaires des fichiers des ressources réseau ? Les connexions actives ne sont pas affectées.",
            "Excluir as cópias temporárias dos arquivos de recursos de rede? Conexões ativas não são afetadas.",
            "حذف النسخ المؤقتة لملفات موارد الشبكة؟ الاتصالات النشطة لن تتأثر.",
            "नेटवर्क संसाधन फ़ाइलों की अस्थायी प्रतियाँ हटाएँ? सक्रिय कनेक्शन प्रभावित नहीं होंगे।",
            "নেটওয়ার্ক রিসোর্স ফাইলের অস্থায়ী কপি মুছবেন? সক্রিয় সংযোগ ক্ষতিগ্রস্ত হবে না।",
            "نیٹ ورک وسائل کی فائلوں کی عارضی کاپیاں حذف کریں؟ فعال کنکشن متاثر نہیں ہوں گے۔",
            "删除网络资源文件的临时副本吗？活动连接不受影响。")

        Add("Временные копии файлов сетевых ресурсов удалены.",
            "Temporary network resource copies deleted.", "Тимчасові копії файлів мережевих ресурсів видалено.",
            "Temporäre Kopien von Netzwerkressourcen gelöscht.", "Copie temporanee delle risorse di rete eliminate.",
            "Copias temporales de recursos de red eliminadas.", "Copies temporaires des ressources réseau supprimées.",
            "Cópias temporárias de recursos de rede excluídas.", "تم حذف النسخ المؤقتة لموارد الشبكة.",
            "नेटवर्क संसाधनों की अस्थायी प्रतियाँ हटा दी गईं।", "নেটওয়ার্ক রিসোর্সের অস্থায়ী কপি মুছে ফেলা হয়েছে।",
            "نیٹ ورک وسائل کی عارضی کاپیاں حذف ہو گئیں۔", "网络资源临时副本已删除。")

        ' --- video track languages (§6.3) -------------------------------------------

        Add("Не выбирать",
            "Do not choose", "Не вибирати", "Nicht wählen", "Non scegliere", "No elegir",
            "Ne pas choisir", "Não escolher", "بدون اختيار", "न चुनें", "নির্বাচন করবেন না",
            "منتخب نہ کریں", "不选择")

        Add("Всегда выключены",
            "Always off", "Завжди вимкнені", "Immer aus", "Sempre disattivati", "Siempre desactivados",
            "Toujours désactivés", "Sempre desligadas", "مُطفأة دائمًا", "हमेशा बंद",
            "সর্বদা বন্ধ", "ہمیشہ بند", "始终关闭")

        Add("{0} - язык системы",
            "{0} - system language", "{0} - мова системи", "{0} - Systemsprache",
            "{0} - lingua di sistema", "{0} - idioma del sistema", "{0} - langue du système",
            "{0} - idioma do sistema", "{0} - لغة النظام", "{0} - सिस्टम भाषा",
            "{0} - সিস্টেম ভাষা", "{0} - سسٹم زبان", "{0} - 系统语言")

        Add("Если такой дорожки нет, выбор остаётся за плеером.",
            "When there is no such track, the player keeps its own choice.",
            "Якщо такої доріжки немає, вибір лишається за програвачем.",
            "Fehlt eine solche Spur, bleibt die Wahl beim Player.",
            "Se la traccia non esiste, la scelta resta al player.",
            "Si no existe esa pista, la elección la mantiene el reproductor.",
            "S'il n'y a pas de telle piste, le lecteur garde son propre choix.",
            "Se essa faixa não existir, a escolha fica com o reprodutor.",
            "إذا لم يوجد مسار كهذا، يبقى الاختيار للمشغّل.",
            "यदि ऐसा ट्रैक न हो, तो चुनाव प्लेयर के पास रहता है।",
            "এমন ট্র্যাক না থাকলে নির্বাচন প্লেয়ারের হাতেই থাকে।",
            "اگر ایسا ٹریک نہ ہو تو انتخاب پلیئر کے پاس رہتا ہے۔",
            "如果没有这样的音轨，则由播放器自行选择。")

        Add("Если субтитров на этом языке нет, плеер покажет свои по умолчанию.",
            "When there are no subtitles in this language, the player shows its default ones.",
            "Якщо субтитрів цією мовою немає, програвач покаже свої типові.",
            "Gibt es keine Untertitel in dieser Sprache, zeigt der Player seine Standarduntertitel.",
            "Se non ci sono sottotitoli in questa lingua, il player mostra quelli predefiniti.",
            "Si no hay subtítulos en este idioma, el reproductor muestra los predeterminados.",
            "S'il n'y a pas de sous-titres dans cette langue, le lecteur affiche ceux par défaut.",
            "Se não houver legendas neste idioma, o reprodutor mostra as padrão.",
            "إذا لم تتوفر ترجمة بهذه اللغة، يعرض المشغّل الترجمة الافتراضية.",
            "यदि इस भाषा में उपशीर्षक न हों, तो प्लेयर अपने डिफ़ॉल्ट उपशीर्षक दिखाता है।",
            "এই ভাষায় সাবটাইটেল না থাকলে প্লেয়ার তার ডিফল্ট সাবটাইটেল দেখায়।",
            "اگر اس زبان میں سب ٹائٹل نہ ہوں تو پلیئر اپنے طے شدہ سب ٹائٹل دکھاتا ہے۔",
            "如果没有该语言的字幕，播放器将显示其默认字幕。")

        Add("Запоминать позицию просмотра",
            "Remember the playback position", "Запам'ятовувати позицію перегляду",
            "Wiedergabeposition merken", "Ricorda la posizione di riproduzione",
            "Recordar la posición de reproducción", "Mémoriser la position de lecture",
            "Memorizar a posição de reprodução", "تذكّر موضع التشغيل",
            "प्लेबैक स्थिति याद रखें", "প্লেব্যাক অবস্থান মনে রাখুন",
            "پلے بیک مقام یاد رکھیں", "记住播放位置")

        Add("Изменившийся файл всегда начинается с начала.",
            "A file that has changed always starts from the beginning.",
            "Змінений файл завжди починається спочатку.",
            "Eine geänderte Datei beginnt immer von vorn.",
            "Un file che è cambiato riparte sempre dall'inizio.",
            "Un archivo que ha cambiado siempre empieza desde el principio.",
            "Un fichier qui a changé recommence toujours au début.",
            "Um arquivo que mudou recomeça sempre do início.",
            "الملف الذي تغيّر يبدأ دائمًا من البداية.",
            "बदली हुई फ़ाइल हमेशा शुरुआत से चलती है।",
            "পরিবর্তিত ফাইল সবসময় শুরু থেকে চলে।",
            "تبدیل شدہ فائل ہمیشہ شروع سے چلتی ہے۔",
            "已更改的文件总是从头开始播放。")

        ' --- export and import (§7.4) -----------------------------------------------

        Add("Включить личные данные",
            "Include personal data", "Включити особисті дані", "Persönliche Daten einschließen",
            "Includi i dati personali", "Incluir datos personales", "Inclure les données personnelles",
            "Incluir dados pessoais", "تضمين البيانات الشخصية", "निजी डेटा शामिल करें",
            "ব্যক্তিগত তথ্য অন্তর্ভুক্ত করুন", "ذاتی ڈیٹا شامل کریں", "包含个人数据")

        Add("История папок и позиции просмотра попадут в файл. API-ключи и пароли - никогда.",
            "The folder history and playback positions go into the file. API keys and passwords never do.",
            "Історія тек і позиції перегляду потраплять у файл. API-ключі та паролі - ніколи.",
            "Ordnerverlauf und Wiedergabepositionen kommen in die Datei. API-Schlüssel und Passwörter nie.",
            "La cronologia delle cartelle e le posizioni di riproduzione finiscono nel file. Chiavi API e password mai.",
            "El historial de carpetas y las posiciones de reproducción van al archivo. Las claves API y contraseñas nunca.",
            "L'historique des dossiers et les positions de lecture vont dans le fichier. Jamais les clés d'API ni les mots de passe.",
            "O histórico de pastas e as posições de reprodução vão para o arquivo. Chaves de API e senhas nunca.",
            "يدخل سجل المجلدات ومواضع التشغيل في الملف. أما مفاتيح API وكلمات المرور فلا أبدًا.",
            "फ़ोल्डर इतिहास और प्लेबैक स्थिति फ़ाइल में जाती हैं। API कुंजियाँ और पासवर्ड कभी नहीं।",
            "ফোল্ডার ইতিহাস ও প্লেব্যাক অবস্থান ফাইলে যায়। API কী ও পাসওয়ার্ড কখনও নয়।",
            "فولڈر تاریخچہ اور پلے بیک مقامات فائل میں جاتے ہیں۔ API کیز اور پاس ورڈ کبھی نہیں۔",
            "文件夹历史和播放位置会写入文件。API 密钥和密码永远不会。")

        Add("Включает в файл историю папок и позиции просмотра видео. API-ключи и пароли не экспортируются никогда.",
            "Adds the folder history and video playback positions to the file. API keys and passwords are never exported.",
            "Додає у файл історію тек і позиції перегляду відео. API-ключі та паролі не експортуються ніколи.",
            "Nimmt Ordnerverlauf und Video-Wiedergabepositionen in die Datei auf. API-Schlüssel und Passwörter werden nie exportiert.",
            "Aggiunge al file la cronologia delle cartelle e le posizioni dei video. Chiavi API e password non vengono mai esportate.",
            "Añade al archivo el historial de carpetas y las posiciones de vídeo. Las claves API y contraseñas nunca se exportan.",
            "Ajoute au fichier l'historique des dossiers et les positions des vidéos. Les clés d'API et les mots de passe ne sont jamais exportés.",
            "Adiciona ao arquivo o histórico de pastas e as posições dos vídeos. Chaves de API e senhas nunca são exportadas.",
            "يضيف إلى الملف سجل المجلدات ومواضع تشغيل الفيديو. لا تُصدَّر مفاتيح API وكلمات المرور أبدًا.",
            "फ़ाइल में फ़ोल्डर इतिहास और वीडियो प्लेबैक स्थिति जोड़ता है। API कुंजियाँ और पासवर्ड कभी निर्यात नहीं होते।",
            "ফাইলে ফোল্ডার ইতিহাস ও ভিডিও প্লেব্যাক অবস্থান যোগ করে। API কী ও পাসওয়ার্ড কখনও রপ্তানি হয় না।",
            "فائل میں فولڈر تاریخچہ اور ویڈیو پلے بیک مقامات شامل کرتا ہے۔ API کیز اور پاس ورڈ کبھی برآمد نہیں ہوتے۔",
            "把文件夹历史和视频播放位置写入文件。API 密钥和密码从不导出。")

        Add("В файл попадут пути к вашим папкам и позиции просмотра. Продолжить?",
            "Your folder paths and playback positions will go into the file. Continue?",
            "У файл потраплять шляхи до ваших тек і позиції перегляду. Продовжити?",
            "Ihre Ordnerpfade und Wiedergabepositionen kommen in die Datei. Fortfahren?",
            "Nel file finiranno i percorsi delle tue cartelle e le posizioni di riproduzione. Continuare?",
            "En el archivo irán las rutas de sus carpetas y las posiciones de reproducción. ¿Continuar?",
            "Les chemins de vos dossiers et les positions de lecture iront dans le fichier. Continuer ?",
            "Os caminhos das suas pastas e as posições de reprodução irão para o arquivo. Continuar?",
            "ستدخل مسارات مجلداتك ومواضع التشغيل في الملف. المتابعة؟",
            "आपके फ़ोल्डर पथ और प्लेबैक स्थिति फ़ाइल में जाएँगे। जारी रखें?",
            "আপনার ফোল্ডার পথ ও প্লেব্যাক অবস্থান ফাইলে যাবে। চালিয়ে যাবেন?",
            "آپ کے فولڈر راستے اور پلے بیک مقامات فائل میں جائیں گے۔ جاری رکھیں؟",
            "您的文件夹路径和播放位置将写入文件。继续吗？")

        Add("Файл прочитан. Отличий от текущих настроек нет.",
            "The file was read. Nothing differs from the current settings.",
            "Файл прочитано. Відмінностей від поточних налаштувань немає.",
            "Die Datei wurde gelesen. Es gibt keine Unterschiede zu den aktuellen Einstellungen.",
            "File letto. Non ci sono differenze rispetto alle impostazioni attuali.",
            "Se leyó el archivo. No hay diferencias con los ajustes actuales.",
            "Le fichier a été lu. Aucune différence avec les réglages actuels.",
            "O arquivo foi lido. Não há diferenças em relação às configurações atuais.",
            "تمت قراءة الملف. لا توجد فروق عن الإعدادات الحالية.",
            "फ़ाइल पढ़ ली गई। मौजूदा सेटिंग्स से कोई अंतर नहीं।",
            "ফাইলটি পড়া হয়েছে। বর্তমান সেটিংসের সাথে কোনো পার্থক্য নেই।",
            "فائل پڑھ لی گئی۔ موجودہ ترتیبات سے کوئی فرق نہیں۔",
            "文件已读取。与当前设置没有差异。")

        Add("Файл прочитан. Изменится параметров: {0}.",
            "The file was read. Settings that will change: {0}.",
            "Файл прочитано. Зміниться параметрів: {0}.",
            "Die Datei wurde gelesen. Zu ändernde Einstellungen: {0}.",
            "File letto. Impostazioni che cambieranno: {0}.",
            "Se leyó el archivo. Ajustes que cambiarán: {0}.",
            "Le fichier a été lu. Réglages qui changeront : {0}.",
            "O arquivo foi lido. Configurações que vão mudar: {0}.",
            "تمت قراءة الملف. عدد الإعدادات التي ستتغيّر: {0}.",
            "फ़ाइल पढ़ ली गई। बदलने वाली सेटिंग्स: {0}.",
            "ফাইলটি পড়া হয়েছে। যেসব সেটিংস বদলাবে: {0}.",
            "فائل پڑھ لی گئی۔ تبدیل ہونے والی ترتیبات: {0}.",
            "文件已读取。将更改的设置项：{0}。")

        Add("Да - заменить настройки, Нет - объединить с текущими.",
            "Yes - replace the settings, No - merge them into the current ones.",
            "Так - замінити налаштування, Ні - об'єднати з поточними.",
            "Ja - Einstellungen ersetzen, Nein - mit den aktuellen zusammenführen.",
            "Sì - sostituisci le impostazioni, No - uniscile a quelle attuali.",
            "Sí - reemplazar los ajustes, No - combinarlos con los actuales.",
            "Oui - remplacer les réglages, Non - les fusionner avec les actuels.",
            "Sim - substituir as configurações, Não - combiná-las com as atuais.",
            "نعم - استبدال الإعدادات، لا - دمجها مع الحالية.",
            "हाँ - सेटिंग्स बदलें, नहीं - मौजूदा के साथ मिलाएँ।",
            "হ্যাঁ - সেটিংস প্রতিস্থাপন করুন, না - বর্তমানের সাথে মেলান।",
            "ہاں - ترتیبات بدلیں، نہیں - موجودہ کے ساتھ ملا دیں۔",
            "是 - 替换设置，否 - 与当前设置合并。")

        Add("Не удалось создать резервную копию: {0}",
            "Could not create the backup: {0}", "Не вдалося створити резервну копію: {0}",
            "Sicherung konnte nicht erstellt werden: {0}", "Impossibile creare il backup: {0}",
            "No se pudo crear la copia de seguridad: {0}", "Impossible de créer la sauvegarde : {0}",
            "Não foi possível criar a cópia de segurança: {0}", "تعذّر إنشاء النسخة الاحتياطية: {0}",
            "बैकअप नहीं बनाया जा सका: {0}", "ব্যাকআপ তৈরি করা যায়নি: {0}",
            "بیک اپ نہیں بنایا جا سکا: {0}", "无法创建备份：{0}")

        Add("Масштаб интерфейса и режим запуска применятся после перезапуска.",
            "The interface scale and the startup mode take effect after a restart.",
            "Масштаб інтерфейсу та режим запуску застосуються після перезапуску.",
            "Oberflächenskalierung und Startmodus wirken nach einem Neustart.",
            "La scala dell'interfaccia e la modalità di avvio si applicano dopo un riavvio.",
            "La escala de la interfaz y el modo de inicio se aplican tras reiniciar.",
            "L'échelle de l'interface et le mode de démarrage s'appliquent après un redémarrage.",
            "A escala da interface e o modo de inicialização entram em vigor após reiniciar.",
            "يُطبَّق مقياس الواجهة ووضع البدء بعد إعادة التشغيل.",
            "इंटरफ़ेस स्केल और स्टार्टअप मोड पुनः आरंभ के बाद लागू होते हैं।",
            "ইন্টারফেস স্কেল ও শুরুর মোড পুনরায় চালুর পর কার্যকর হয়।",
            "انٹرفیس اسکیل اور اسٹارٹ اپ موڈ دوبارہ شروع کرنے پر لاگو ہوتے ہیں۔",
            "界面缩放和启动模式将在重启后生效。")

        Add("Показывать панель инструментов всегда",
            "Show toolbar always", "Показувати панель інструментів завжди", "Symbolleiste immer anzeigen", "Mostra sempre la barra degli strumenti",
            "Mostrar siempre la barra de herramientas", "Toujours afficher la barre d'outils", "Sempre mostrar a barra de ferramentas",
            "إظهار شريط الأدوات دائمًا", "हमेशा टूलबार दिखाएं", "সদা টুলবার দেখান", "ہمیشہ ٹولبار دکھائیں", "始终显示工具栏")

        Add("Если отмечено, панель инструментов всегда видна и не скрывается автоматически.",
            "If checked, the toolbar is always visible and never auto-hides.", "Якщо позначено, панель інструментів завжди видима і ніколи не приховується автоматично.", "Wenn aktiviert, ist die Symbolleiste immer sichtbar und wird nie automatisch ausgeblendet.",
            "Se selezionato, la barra degli strumenti è sempre visibile e non si nasconde automaticamente.",
            "Si está marcado, la barra de herramientas siempre está visible y nunca se oculta automáticamente.", "Si coché, la barre d'outils reste toujours visible et ne se masque jamais automatiquement.",
            "Se marcado, a barra de ferramentas sempre está visível e nunca desaparece automaticamente.",
            "عند التحديد، يبقى شريط الأدوات ظاهرًا دائمًا ولا يختفي تلقائيًا.", "चुनने पर टूलबार हमेशा दिखाई देता है और स्वतः छुपता नहीं है.",
            "নির্বাচিত হলে টুলবার সর্বদা দৃশ্যমান থাকে এবং স্বয়ংক্রিয়ভাবে লুকায় না.", "منتخب ہونے پر ٹولبار ہمیشہ نظر آتا ہے اور خود بخود چھپتا نہیں ہے.",
            "勾选后工具栏将始终可见，不会自动隐藏。")

        ' --- N42-N49: page `hotkeys` (FMSWIN-0476, 21-D1; spike rows removed in 21-D3) -----------------------------
        Add("Переназначьте клавиши действий: щёлкните сочетание в строке и нажмите новые клавиши - оно сохраняется сразу, Esc отменяет запись. Системные сочетания, F11 и Esc остаются за программой.",
            "Reassign action keys: click a shortcut in a row and press the new keys - it is saved at once, Esc cancels recording. System shortcuts, F11 and Esc stay reserved.",
            "Перепризначте клавіші дій: клацніть сполучення в рядку й натисніть нові клавіші - воно зберігається відразу, Esc скасовує запис. Системні сполучення, F11 та Esc залишаються за програмою.",
            "Weisen Sie Aktionstasten neu zu: Klicken Sie auf eine Kombination in einer Zeile und drücken Sie die neuen Tasten - sie wird sofort gespeichert, Esc bricht ab. Systemkürzel, F11 und Esc bleiben reserviert.",
            "Riassegna i tasti delle azioni: fai clic su una scorciatoia nella riga e premi i nuovi tasti - viene salvata subito, Esc annulla la registrazione. Le scorciatoie di sistema, F11 ed Esc restano riservate.",
            "Reasigne las teclas de acción: haga clic en un atajo de la fila y pulse las nuevas teclas - se guarda al instante, Esc cancela la grabación. Los atajos del sistema, F11 y Esc quedan reservados.",
            "Réattribuez les touches d'action : cliquez sur un raccourci dans une ligne puis appuyez sur les nouvelles touches - il est enregistré aussitôt, Échap annule. Les raccourcis système, F11 et Échap restent réservés.",
            "Reatribua as teclas de ação: clique em um atalho na linha e pressione as novas teclas - ele é salvo na hora, Esc cancela a gravação. Atalhos do sistema, F11 e Esc permanecem reservados.",
            "أعد تعيين مفاتيح الإجراءات: انقر على اختصار في الصف واضغط المفاتيح الجديدة - يُحفظ فوراً، و Esc يلغي التسجيل. تبقى اختصارات النظام و F11 و Esc محجوزة.",
            "क्रियाओं की कुंजियाँ फिर से तय करें: पंक्ति में शॉर्टकट पर क्लिक करें और नई कुंजियाँ दबाएँ - यह तुरंत सहेजा जाता है, Esc रिकॉर्डिंग रद्द करता है। सिस्टम शॉर्टकट, F11 और Esc सुरक्षित रहते हैं।",
            "কাজের কী পুনরায় নির্ধারণ করুন: সারিতে শর্টকাটে ক্লিক করে নতুন কী চাপুন - তা সাথে সাথে সংরক্ষিত হয়, Esc বাতিল করে। সিস্টেম শর্টকাট, F11 এবং Esc সংরক্ষিত থাকে।",
            "اعمال کی کلیدیں دوبارہ مقرر کریں: قطار میں شارٹ کٹ پر کلک کریں اور نئی کلیدیں دبائیں - یہ فوراً محفوظ ہو جاتا ہے، Esc ریکارڈنگ منسوخ کرتا ہے۔ سسٹم شارٹ کٹس، F11 اور Esc محفوظ رہتے ہیں۔",
            "重新分配操作按键：点击行中的快捷键并按下新按键 - 立即保存，按 Esc 取消录入。系统快捷键、F11 和 Esc 由程序保留。")

        Add("Переходы по файлам",
            "File navigation", "Переходи по файлах", "Dateinavigation", "Navigazione tra i file",
            "Navegación de archivos", "Navigation dans les fichiers", "Navegação de arquivos", "التنقل بين الملفات",
            "फ़ाइल नेविगेशन", "ফাইল নেভিগেশন", "فائل نیویگیشن", "文件导航")

        Add("Действия с файлом",
            "File actions", "Дії з файлом", "Dateiaktionen", "Azioni sul file",
            "Acciones de archivo", "Actions sur le fichier", "Ações no arquivo", "إجراءات الملف",
            "फ़ाइल क्रियाएँ", "ফাইল কাজ", "فائل اعمال", "文件操作")

        Add("Вид и масштаб",
            "View and zoom", "Вигляд і масштаб", "Ansicht und Zoom", "Vista e zoom",
            "Vista y zoom", "Affichage et zoom", "Exibição e zoom", "العرض والتكبير",
            "दृश्य और ज़ूम", "দৃশ্য ও জুম", "منظر اور زوم", "视图与缩放")

        Add("Программа и распознавание",
            "Program and recognition", "Програма й розпізнавання", "Programm und Erkennung", "Programma e riconoscimento",
            "Programa y reconocimiento", "Programme et reconnaissance", "Programa e reconhecimento", "البرنامج والتعرف",
            "प्रोग्राम और पहचान", "প্রোগ্রাম ও শনাক্তকরণ", "پروگرام اور شناخت", "程序与识别")

        Add("Видео и звук",
            "Video and audio", "Відео та звук", "Video und Ton", "Video e audio",
            "Vídeo y audio", "Vidéo et son", "Vídeo e áudio", "الفيديو والصوت",
            "वीडियो और ध्वनि", "ভিডিও ও শব্দ", "ویڈیو اور آواز", "视频与音频")

        Add("Перемещение в папки",
            "Move to folders", "Переміщення в теки", "In Ordner verschieben", "Sposta nelle cartelle",
            "Mover a carpetas", "Déplacer vers des dossiers", "Mover para pastas", "النقل إلى المجلدات",
            "फ़ोल्डरों में ले जाना", "ফোল্ডারে সরানো", "فولڈرز میں منتقل کرنا", "移动到文件夹")

        Add("Копирование в папки",
            "Copy to folders", "Копіювання в теки", "In Ordner kopieren", "Copia nelle cartelle",
            "Copiar a carpetas", "Copier vers des dossiers", "Copiar para pastas", "النسخ إلى المجلدات",
            "फ़ोल्डरों में कॉपी करना", "ফোল্ডারে কপি করা", "فولڈرز میں کاپی کرنا", "复制到文件夹")

        ' --- N55-N62, N-F1, N-R1, N-R2: page `file-types` (FMSWIN-0476, 21-E) --------------------------------------
        Add("Какие файлы показывает папка и какие файлы Windows открывает в этой программе. Отметьте форматы в списке: если отмечено всё, показываются все поддерживаемые.",
            "Which files a folder shows and which files Windows opens in this program. Tick formats in the list: when all are ticked, every supported format is shown.",
            "Які файли показує тека і які файли Windows відкриває в цій програмі. Позначте формати у списку: якщо позначено все, показуються всі підтримувані.",
            "Welche Dateien ein Ordner zeigt und welche Windows in diesem Programm öffnet. Markieren Sie Formate in der Liste: Sind alle markiert, werden alle unterstützten gezeigt.",
            "Quali file mostra una cartella e quali Windows apre con questo programma. Seleziona i formati nell'elenco: se sono tutti selezionati, vengono mostrati tutti quelli supportati.",
            "Qué archivos muestra una carpeta y qué archivos abre Windows con este programa. Marque los formatos de la lista: si están todos marcados, se muestran todos los compatibles.",
            "Quels fichiers un dossier affiche et quels fichiers Windows ouvre avec ce programme. Cochez les formats de la liste : si tout est coché, tous les formats pris en charge sont affichés.",
            "Quais arquivos uma pasta mostra e quais o Windows abre neste programa. Marque os formatos na lista: se todos estiverem marcados, todos os suportados são exibidos.",
            "ما الملفات التي يعرضها المجلد وما الملفات التي يفتحها Windows بهذا البرنامج. حدّد الصيغ في القائمة: عند تحديد الكل تُعرض كل الصيغ المدعومة.",
            "फ़ोल्डर में कौन-सी फ़ाइलें दिखती हैं और Windows कौन-सी फ़ाइलें इस प्रोग्राम में खोलता है। सूची में प्रारूप चुनें: सब चुने होने पर सभी समर्थित प्रारूप दिखते हैं।",
            "ফোল্ডারে কোন ফাইল দেখানো হয় এবং Windows কোন ফাইল এই প্রোগ্রামে খোলে। তালিকায় ফরম্যাট টিক দিন: সব টিক দেওয়া থাকলে সমর্থিত সব ফরম্যাট দেখানো হয়।",
            "فولڈر میں کون سی فائلیں نظر آتی ہیں اور Windows کون سی فائلیں اس پروگرام میں کھولتا ہے۔ فہرست میں فارمیٹس منتخب کریں: سب منتخب ہونے پر تمام معاون فارمیٹس نظر آتے ہیں۔",
            "文件夹中显示哪些文件以及 Windows 用此程序打开哪些文件。在列表中勾选格式：全部勾选时显示所有受支持的格式。")

        Add("Что показывать в папке",
            "What to show in a folder", "Що показувати в теці", "Was im Ordner angezeigt wird", "Cosa mostrare nella cartella",
            "Qué mostrar en una carpeta", "Ce qu'il faut afficher dans un dossier", "O que mostrar em uma pasta", "ما يُعرض في المجلد",
            "फ़ोल्डर में क्या दिखाएँ", "ফোল্ডারে কী দেখানো হবে", "فولڈر میں کیا دکھائیں", "文件夹中显示的内容")

        Add("Windows открывает в этой программе",
            "Windows opens in this program", "Windows відкриває в цій програмі", "Windows öffnet in diesem Programm", "Windows apre con questo programma",
            "Windows abre en este programa", "Windows ouvre dans ce programme", "O Windows abre neste programa", "يفتحها Windows بهذا البرنامج",
            "Windows इस प्रोग्राम में खोलता है", "Windows এই প্রোগ্রামে খোলে", "Windows اس پروگرام میں کھولتا ہے", "Windows 使用此程序打开")

        Add("Хотя бы один тип должен остаться отмеченным.",
            "At least one type must stay ticked.", "Принаймні один тип має залишитися позначеним.", "Mindestens ein Typ muss markiert bleiben.", "Almeno un tipo deve restare selezionato.",
            "Debe quedar marcado al menos un tipo.", "Au moins un type doit rester coché.", "Pelo menos um tipo deve permanecer marcado.", "يجب أن يبقى نوع واحد على الأقل محدداً.",
            "कम से कम एक प्रकार चुना रहना चाहिए।", "অন্তত একটি ধরন টিক দেওয়া থাকতে হবে।", "کم از کم ایک قسم منتخب رہنی چاہیے۔", "必须至少保留一种已勾选的类型。")

        Add("Отмечено {0} из {1}.",
            "{0} of {1} ticked.", "Позначено {0} із {1}.", "{0} von {1} markiert.", "{0} su {1} selezionati.",
            "{0} de {1} marcados.", "{0} sur {1} cochés.", "{0} de {1} marcados.", "تم تحديد {0} من {1}.",
            "{1} में से {0} चुने गए।", "{1}টির মধ্যে {0}টি টিক দেওয়া হয়েছে।", "{1} میں سے {0} منتخب ہیں۔", "已勾选 {0} / {1}。")

        Add("Расширение",
            "Extension", "Розширення", "Erweiterung", "Estensione",
            "Extensión", "Extension", "Extensão", "الامتداد",
            "एक्सटेंशन", "এক্সটেনশন", "ایکسٹینشن", "扩展名")

        Add("Отметить все",
            "Tick all", "Позначити все", "Alle markieren", "Seleziona tutti",
            "Marcar todos", "Tout cocher", "Marcar todos", "تحديد الكل",
            "सभी चुनें", "সব টিক দিন", "سب منتخب کریں", "全选")

        Add("Снять все",
            "Clear all", "Зняти все", "Alle abwählen", "Deseleziona tutti",
            "Desmarcar todos", "Tout décocher", "Desmarcar todos", "إلغاء تحديد الكل",
            "सभी हटाएँ", "সব টিক সরান", "سب ہٹائیں", "全部取消")

        Add("Все виды",
            "All kinds", "Усі види", "Alle Arten", "Tutti i tipi",
            "Todos los tipos", "Tous les types", "Todos os tipos", "كل الأنواع",
            "सभी प्रकार", "সব ধরন", "تمام اقسام", "所有类别")

        Add("Открывает параметры Windows, где эту программу можно выбрать для изображений.",
            "Opens Windows Settings where you can choose this program for images.", "Відкриває параметри Windows, де цю програму можна вибрати для зображень.", "Öffnet die Windows-Einstellungen, in denen Sie dieses Programm für Bilder auswählen können.", "Apre le impostazioni di Windows dove puoi scegliere questo programma per le immagini.",
            "Abre la configuración de Windows donde puede elegir este programa para imágenes.", "Ouvre les paramètres Windows où vous pouvez choisir ce programme pour les images.", "Abre as configurações do Windows onde você pode escolher este programa para imagens.", "يفتح إعدادات Windows حيث يمكنك اختيار هذا البرنامج للصور.",
            "Windows सेटिंग्स खोलता है जहाँ आप छवियों के लिए इस प्रोग्राम को चुन सकते हैं।", "Windows সেটিংস খোলে যেখানে আপনি ছবির জন্য এই প্রোগ্রামটি বেছে নিতে পারেন।", "Windows ترتیبات کھولتا ہے جہاں آپ تصاویر کے لیے اس پروگرام کو منتخب کر سکتے ہیں۔", "打开 Windows 设置，可在其中将此程序选为图像默认应用。")

        Add("Открывает параметры Windows, где эту программу можно выбрать для видео и аудио.",
            "Opens Windows Settings where you can choose this program for video and audio.", "Відкриває параметри Windows, де цю програму можна вибрати для відео та аудіо.", "Öffnet die Windows-Einstellungen, in denen Sie dieses Programm für Video und Audio auswählen können.", "Apre le impostazioni di Windows dove puoi scegliere questo programma per video e audio.",
            "Abre la configuración de Windows donde puede elegir este programa para vídeo y audio.", "Ouvre les paramètres Windows où vous pouvez choisir ce programme pour la vidéo et l'audio.", "Abre as configurações do Windows onde você pode escolher este programa para vídeo e áudio.", "يفتح إعدادات Windows حيث يمكنك اختيار هذا البرنامج للفيديو والصوت.",
            "Windows सेटिंग्स खोलता है जहाँ आप वीडियो और ऑडियो के लिए इस प्रोग्राम को चुन सकते हैं।", "Windows সেটিংস খোলে যেখানে আপনি ভিডিও ও অডিওর জন্য এই প্রোগ্রামটি বেছে নিতে পারেন।", "Windows ترتیبات کھولتا ہے جہاں آپ ویڈیو اور آڈیو کے لیے اس پروگرام کو منتخب کر سکتے ہیں۔", "打开 Windows 设置，可在其中将此程序选为视频和音频默认应用。")

        Add("Включает прочие файлы в список папки для сортировки по клавишам.",
            "Includes other files in the folder listing for hotkey sorting.", "Включає інші файли до списку теки для сортування клавішами.", "Nimmt weitere Dateien für das Sortieren per Taste in die Ordnerliste auf.", "Include altri file nell'elenco della cartella per l'ordinamento con i tasti.",
            "Incluye otros archivos en la lista de la carpeta para ordenarlos con teclas.", "Inclut les autres fichiers dans la liste du dossier pour le tri par touches.", "Inclui outros arquivos na lista da pasta para organização por teclas.", "يُدرج الملفات الأخرى في قائمة المجلد لفرزها بالمفاتيح.",
            "कुंजियों से छाँटने के लिए अन्य फ़ाइलों को फ़ोल्डर सूची में शामिल करता है।", "কী দিয়ে সাজানোর জন্য অন্যান্য ফাইল ফোল্ডার তালিকায় যুক্ত করে।", "کلیدوں سے ترتیب دینے کے لیے دیگر فائلوں کو فولڈر فہرست میں شامل کرتا ہے۔", "将其它文件加入文件夹列表以便按快捷键整理。")

        Add("Список расширений прочих файлов в том же формате, без масок.",
            "Extensions of other files in the same format, with no wildcards.", "Список розширень інших файлів у тому самому форматі, без масок.", "Erweiterungen weiterer Dateien im selben Format, ohne Platzhalter.", "Elenco delle estensioni di altri file nello stesso formato, senza caratteri jolly.",
            "Lista de extensiones de otros archivos en el mismo formato, sin comodines.", "Liste des extensions des autres fichiers au même format, sans jokers.", "Lista de extensões de outros arquivos no mesmo formato, sem curingas.", "قائمة امتدادات الملفات الأخرى بالصيغة نفسها، دون أحرف بدل.",
            "अन्य फ़ाइलों के एक्सटेंशन इसी प्रारूप में, बिना वाइल्डकार्ड के।", "অন্যান্য ফাইলের এক্সটেনশন একই ফরম্যাটে, ওয়াইল্ডকার্ড ছাড়া।", "دیگر فائلوں کی ایکسٹینشنز اسی فارمیٹ میں، بغیر وائلڈ کارڈ کے۔", "其它文件的扩展名列表，格式相同，不使用通配符。")

        ' --- N63-N65, N67-N69: page `history` and Q9 (FMSWIN-0476, 21-F) -------------------------------------------
        Add("История",
            "History", "Історія", "Verlauf", "Cronologia",
            "Historial", "Historique", "Histórico", "السجل",
            "इतिहास", "ইতিহাস", "تاریخچہ", "历史记录")

        Add("Недавние файлы и папки: откройте запись, удалите её или очистите список. Размер списков задаётся выше.",
            "Recent files and folders: open an entry, remove it or clear the list. List sizes are set above.",
            "Нещодавні файли й теки: відкрийте запис, видаліть його або очистьте список. Розмір списків задається вище.",
            "Zuletzt geöffnete Dateien und Ordner: Eintrag öffnen, entfernen oder Liste leeren. Die Listengrößen werden oben festgelegt.",
            "File e cartelle recenti: apri una voce, rimuovila o svuota l'elenco. Le dimensioni degli elenchi si impostano sopra.",
            "Archivos y carpetas recientes: abra una entrada, elimínela o borre la lista. El tamaño de las listas se define arriba.",
            "Fichiers et dossiers récents : ouvrez une entrée, supprimez-la ou videz la liste. La taille des listes est définie ci-dessus.",
            "Arquivos e pastas recentes: abra uma entrada, remova-a ou limpe a lista. O tamanho das listas é definido acima.",
            "الملفات والمجلدات الأخيرة: افتح إدخالاً أو احذفه أو امسح القائمة. يُحدَّد حجم القوائم أعلاه.",
            "हाल की फ़ाइलें और फ़ोल्डर: किसी प्रविष्टि को खोलें, हटाएँ या सूची साफ़ करें। सूचियों का आकार ऊपर तय किया जाता है।",
            "সাম্প্রতিক ফাইল ও ফোল্ডার: কোনো এন্ট্রি খুলুন, মুছুন বা তালিকা পরিষ্কার করুন। তালিকার আকার উপরে নির্ধারিত হয়।",
            "حالیہ فائلیں اور فولڈرز: کوئی اندراج کھولیں، ہٹائیں یا فہرست صاف کریں۔ فہرستوں کا سائز اوپر مقرر کیا جاتا ہے۔",
            "最近打开的文件和文件夹：打开条目、移除条目或清空列表。列表长度在上方设置。")

        Add("Размер и вид списка",
            "List size and view", "Розмір і вигляд списку", "Listengröße und Ansicht", "Dimensione e vista dell'elenco",
            "Tamaño y vista de la lista", "Taille et vue de la liste", "Tamanho e exibição da lista", "حجم القائمة وعرضها",
            "सूची का आकार और दृश्य", "তালিকার আকার ও দৃশ্য", "فہرست کا سائز اور منظر", "列表大小和视图")

        Add("Недавних файлов нет.",
            "No recent files.", "Нещодавніх файлів немає.", "Keine zuletzt geöffneten Dateien.", "Nessun file recente.",
            "No hay archivos recientes.", "Aucun fichier récent.", "Nenhum arquivo recente.", "لا توجد ملفات أخيرة.",
            "कोई हाल की फ़ाइल नहीं है।", "কোনো সাম্প্রতিক ফাইল নেই।", "کوئی حالیہ فائل نہیں ہے۔", "没有最近的文件。")

        Add("Недавних папок нет.",
            "No recent folders.", "Нещодавніх тек немає.", "Keine zuletzt geöffneten Ordner.", "Nessuna cartella recente.",
            "No hay carpetas recientes.", "Aucun dossier récent.", "Nenhuma pasta recente.", "لا توجد مجلدات أخيرة.",
            "कोई हाल का फ़ोल्डर नहीं है।", "কোনো সাম্প্রতিক ফোল্ডার নেই।", "کوئی حالیہ فولڈر نہیں ہے۔", "没有最近的文件夹。")

        Add("Сохранение отключено: размер списка равен 0.",
            "Saving is turned off: the list size is 0.", "Збереження вимкнено: розмір списку дорівнює 0.", "Speichern ist ausgeschaltet: Die Listengröße ist 0.", "Il salvataggio è disattivato: la dimensione dell'elenco è 0.",
            "El guardado está desactivado: el tamaño de la lista es 0.", "L'enregistrement est désactivé : la taille de la liste est 0.", "O salvamento está desativado: o tamanho da lista é 0.", "الحفظ متوقف: حجم القائمة يساوي 0.",
            "सहेजना बंद है: सूची का आकार 0 है।", "সংরক্ষণ বন্ধ আছে: তালিকার আকার 0।", "محفوظ کرنا بند ہے: فہرست کا سائز 0 ہے۔", "已关闭保存：列表大小为 0。")
        ' FMSWIN-0477: localized units for kit numeric settings (N98, N100, N101).
        Add("МБ", "MB", "МБ", "MB", "MB", "MB", "Mo", "MB", "ميغابايت", "MB", "MB", "MB", "MB")
        Add("пикс.", "px", "пікс.", "px", "px", "px", "px", "px", "بكسل", "px", "px", "پکسل", "像素")
        Add("пт", "pt", "пт", "pt", "pt", "pt", "pt", "pt", "نقطة", "pt", "pt", "پوائنٹ", "磅")
    End Sub

End Class
