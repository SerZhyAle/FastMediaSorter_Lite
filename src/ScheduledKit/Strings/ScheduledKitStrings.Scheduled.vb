Option Strict On
' Columns: Russian key, en, uk, de, it, es, fr, pt, ar, hi, bn, ur, zh.
' Ticket 222: scheduled file operations - the page, the editor, the history, the tray items and the sentences of
' every outcome. FMSWIN-0942: the library's own table (Sza.ScheduledKit); a host program's string layer imports these rows.
Partial Friend NotInheritable Class ScheduledKitStrings
    Private Shared Sub AddScheduledStrings()
        Add("Служба не может обратиться к диску {0}; используйте сетевой путь {1}.",
            "The service cannot reach drive {0}; use the network path {1}.", "Служба не може звернутися до диска {0}; використовуйте мережевий шлях {1}.", "Der Dienst kann Laufwerk {0} nicht erreichen. Verwenden Sie den Netzwerkpfad {1}.", "Il servizio non può accedere all'unità {0}; usa il percorso di rete {1}.",
            "El servicio no puede acceder a la unidad {0}; usa la ruta de red {1}.", "Le service ne peut pas accéder au lecteur {0} ; utilisez le chemin réseau {1}.", "O serviço não consegue acessar a unidade {0}; use o caminho de rede {1}.", "لا يمكن للخدمة الوصول إلى محرك الأقراص {0}؛ استخدم مسار الشبكة {1}.",
            "सेवा ड्राइव {0} तक नहीं पहुँच सकती; नेटवर्क पथ {1} का उपयोग करें।", "পরিষেবাটি ড্রাইভ {0} অ্যাক্সেস করতে পারে না; নেটওয়ার্ক পথ {1} ব্যবহার করুন।", "سروس ڈرائیو {0} تک نہیں پہنچ سکتی؛ نیٹ ورک پاتھ {1} استعمال کریں۔", "服务无法访问驱动器 {0}；请使用网络路径 {1}。")
        Add("Срок действия запроса на запуск истёк.",
            "The run request expired.", "Термін дії запиту на запуск минув.", "Die Ausführungsanfrage ist abgelaufen.", "La richiesta di esecuzione è scaduta.",
            "La solicitud de ejecución caducó.", "La demande d'exécution a expiré.", "A solicitação de execução expirou.", "انتهت صلاحية طلب التشغيل.",
            "चलाने का अनुरोध समाप्त हो गया।", "চালানোর অনুরোধের মেয়াদ শেষ হয়েছে।", "چلانے کی درخواست کی میعاد ختم ہو گئی۔", "运行请求已过期。")
        Add("Запрос на запуск не поддерживается.",
            "The run request is unsupported.", "Запит на запуск не підтримується.", "Die Ausführungsanfrage wird nicht unterstützt.", "La richiesta di esecuzione non è supportata.",
            "La solicitud de ejecución no es compatible.", "La demande d'exécution n'est pas prise en charge.", "A solicitação de execução não é compatível.", "طلب التشغيل غير مدعوم.",
            "चलाने का अनुरोध समर्थित नहीं है।", "চালানোর অনুরোধ সমর্থিত নয়।", "چلانے کی درخواست کی معاونت نہیں ہے۔", "不支持此运行请求。")
        Add("Расписание выполняет другая программа.",
            "Another program runs the schedule.", "Розклад виконує інша програма.", "Ein anderes Programm führt den Zeitplan aus.", "Un altro programma esegue la pianificazione.",
            "Otro programa ejecuta la programación.", "Un autre programme exécute la planification.", "Outro programa executa o agendamento.", "ينفذ برنامج آخر الجدول.",
            "दूसरा प्रोग्राम शेड्यूल चला रहा है।", "অন্য একটি প্রোগ্রাম সময়সূচি চালাচ্ছে।", "ایک دوسرا پروگرام شیڈول چلا رہا ہے۔", "计划由另一个程序执行。")
        Add("Расписание выполняет {0}.",
            "The schedule runs in {0}.", "Розклад виконує {0}.", "Der Zeitplan läuft in {0}.", "La pianificazione viene eseguita in {0}.",
            "La programación se ejecuta en {0}.", "La planification s'exécute dans {0}.", "O agendamento é executado em {0}.", "ينفذ {0} الجدول.",
            "{0} शेड्यूल चला रहा है।", "{0} সময়সূচি চালাচ্ছে।", "{0} شیڈول چلا رہا ہے۔", "计划由 {0} 执行。")
        Add("Недоступные в этой программе операции - {0}.",
            "Operations unavailable in this program - {0}.", "Недоступні в цій програмі операції - {0}.", "In diesem Programm nicht verfügbare Vorgänge - {0}.", "Operazioni non disponibili in questo programma - {0}.",
            "Operaciones no disponibles en este programa - {0}.", "Opérations indisponibles dans ce programme - {0}.", "Operações indisponíveis neste programa - {0}.", "العمليات غير المتاحة في هذا البرنامج - {0}.",
            "इस प्रोग्राम में अनुपलब्ध ऑपरेशन - {0}।", "এই প্রোগ্রামে অনুপলব্ধ অপারেশন - {0}।", "اس پروگرام میں غیر دستیاب آپریشنز - {0}۔", "此程序中不可用的操作 - {0}。")
        Add("Список операций недоступен. Проверьте доступ к папке.",
            "The operation list is unavailable. Check access to the folder.", "Список операцій недоступний. Перевірте доступ до папки.", "Die Vorgangsliste ist nicht verfügbar. Prüfen Sie den Zugriff auf den Ordner.", "L'elenco delle operazioni non è disponibile. Verifica l'accesso alla cartella.",
            "La lista de operaciones no está disponible. Compruebe el acceso a la carpeta.", "La liste des opérations est indisponible. Vérifiez l'accès au dossier.", "A lista de operações está indisponível. Verifique o acesso à pasta.", "قائمة العمليات غير متاحة. تحقق من إمكانية الوصول إلى المجلد.",
            "ऑपरेशन की सूची उपलब्ध नहीं है। फ़ोल्डर की पहुँच जाँचें।", "অপারেশনের তালিকা অনুপলব্ধ। ফোল্ডারে প্রবেশাধিকার পরীক্ষা করুন।", "آپریشنز کی فہرست دستیاب نہیں ہے۔ فولڈر تک رسائی چیک کریں۔", "操作列表不可用。请检查文件夹访问权限。")
        Add("Операцию изменили или удалили в другой программе. Список обновлён - откройте её снова.",
            "The operation was changed or removed in another program. The list has been refreshed - open it again.", "Операцію змінили або видалили в іншій програмі. Список оновлено - відкрийте її знову.", "Der Vorgang wurde in einem anderen Programm geändert oder entfernt. Die Liste wurde aktualisiert - öffnen Sie ihn erneut.", "L'operazione è stata modificata o rimossa in un altro programma. L'elenco è stato aggiornato: aprila di nuovo.",
            "La operación se modificó o se eliminó en otro programa. La lista se ha actualizado: vuelva a abrirla.", "L'opération a été modifiée ou supprimée dans un autre programme. La liste a été actualisée - ouvrez-la à nouveau.", "A operação foi alterada ou removida em outro programa. A lista foi atualizada - abra-a novamente.", "تم تغيير العملية أو حذفها في برنامج آخر. تم تحديث القائمة - افتحها مرة أخرى.",
            "ऑपरेशन को किसी दूसरे प्रोग्राम में बदला या हटाया गया है। सूची ताज़ा कर दी गई है - इसे फिर से खोलें।", "অপারেশনটি অন্য একটি প্রোগ্রামে পরিবর্তন বা মুছে ফেলা হয়েছে। তালিকা হালনাগাদ করা হয়েছে - এটি আবার খুলুন।", "آپریشن کو کسی دوسرے پروگرام میں بدلا یا ہٹایا گیا ہے۔ فہرست تازہ کر دی گئی ہے - اسے دوبارہ کھولیں۔", "该操作已在另一个程序中被更改或删除。列表已刷新，请重新打开它。")
        Add("Список операций занят другой программой. Попробуйте ещё раз.",
            "The list of operations is busy in another program. Try again.", "Список операцій зайнятий іншою програмою. Спробуйте ще раз.", "Die Liste der Vorgänge wird gerade von einem anderen Programm verwendet. Versuchen Sie es erneut.", "L'elenco delle operazioni è occupato da un altro programma. Riprova.",
            "La lista de operaciones está ocupada por otro programa. Inténtelo de nuevo.", "La liste des opérations est occupée par un autre programme. Réessayez.", "A lista de operações está ocupada por outro programa. Tente novamente.", "قائمة العمليات مشغولة ببرنامج آخر. حاول مرة أخرى.",
            "ऑपरेशन की सूची किसी दूसरे प्रोग्राम में व्यस्त है। फिर से कोशिश करें।", "অপারেশনের তালিকা অন্য একটি প্রোগ্রামে ব্যস্ত। আবার চেষ্টা করুন।", "آپریشنز کی فہرست کسی دوسرے پروگرام میں مصروف ہے۔ دوبارہ کوشش کریں۔", "操作列表正被另一个程序占用。请重试。")
        Add("Список операций по расписанию сохранён более новой версией программы, поэтому он не показывается и не выполняется. Обновите программу {0}.",
            "The list of scheduled operations was saved by a newer version of the program, so it is not shown and not run. Update {0}.", "Список операцій за розкладом збережено новішою версією програми, тому він не показується і не виконується. Оновіть програму {0}.", "Die Liste der geplanten Vorgänge wurde von einer neueren Programmversion gespeichert und wird daher weder angezeigt noch ausgeführt. Aktualisieren Sie {0}.", "L'elenco delle operazioni pianificate è stato salvato da una versione più recente del programma, quindi non viene mostrato né eseguito. Aggiorna {0}.", "La lista de operaciones programadas se guardó con una versión más reciente del programa, por lo que no se muestra ni se ejecuta. Actualice {0}.", "La liste des opérations planifiées a été enregistrée par une version plus récente du programme ; elle n'est donc ni affichée ni exécutée. Mettez à jour {0}.", "A lista de operações agendadas foi salva por uma versão mais recente do programa, por isso não é exibida nem executada. Atualize o programa {0}.", "حُفظت قائمة العمليات المجدولة بإصدار أحدث من البرنامج، لذا لا تُعرض ولا تُنفَّذ. حدِّث البرنامج {0}.", "शेड्यूल किए गए ऑपरेशन की सूची प्रोग्राम के नए संस्करण से सहेजी गई है, इसलिए यह न दिखाई जाती है न चलाई जाती है। {0} को अपडेट करें।", "সময়সূচিবদ্ধ অপারেশনের তালিকা প্রোগ্রামের নতুন সংস্করণে সংরক্ষিত হয়েছে, তাই এটি দেখানো বা চালানো হয় না। {0} হালনাগাদ করুন।", "شیڈول شدہ آپریشنز کی فہرست پروگرام کے نئے ورژن سے محفوظ کی گئی ہے، اس لیے یہ نہ دکھائی جاتی ہے نہ چلائی جاتی ہے۔ {0} کو اپ ڈیٹ کریں۔", "计划操作列表由更新版本的程序保存，因此不会显示也不会运行。请更新 {0}。")
        Add("Список сохранён более новой версией",
            "The list was saved by a newer version", "Список збережено новішою версією", "Die Liste wurde von einer neueren Version gespeichert", "L'elenco è stato salvato da una versione più recente",
            "La lista se guardó con una versión más reciente", "La liste a été enregistrée par une version plus récente", "A lista foi salva por uma versão mais recente", "حُفظت القائمة بإصدار أحدث",
            "सूची नए संस्करण से सहेजी गई है", "তালিকাটি নতুন সংস্করণে সংরক্ষিত হয়েছে", "فہرست نئے ورژن سے محفوظ کی گئی ہے", "列表由更新的版本保存")
        Add("Повреждённые файлы операций",
            "Unreadable operation files", "Пошкоджені файли операцій", "Unlesbare Vorgangsdateien", "File di operazione illeggibili",
            "Archivos de operación ilegibles", "Fichiers d'opération illisibles", "Arquivos de operação ilegíveis", "ملفات عمليات غير قابلة للقراءة",
            "अपठनीय ऑपरेशन फ़ाइलें", "অপাঠ্য অপারেশন ফাইল", "ناقابلِ مطالعہ آپریشن فائلیں", "无法读取的操作文件")
        Add("Не удалось прочитать файл операции {0} - он пропущен, остальные операции работают. Исправьте или удалите повреждённый файл в папке списка.",
            "Could not read operation file {0} - it was skipped, other operations continue working. Fix or delete the damaged file in the list folder.", "Не вдалося прочитати файл операції {0} - його пропущено, решта операцій працює. Виправте або видаліть пошкоджений файл у папці списку.", "Die Vorgangsdatei {0} konnte nicht gelesen werden - sie wurde übersprungen, die übrigen Vorgänge laufen weiter. Reparieren oder löschen Sie die beschädigte Datei im Listenordner.", "Impossibile leggere il file di operazione {0} - è stato saltato, le altre operazioni continuano a funzionare. Correggi o elimina il file danneggiato nella cartella dell'elenco.",
            "No se pudo leer el archivo de operación {0} - se omitió y las demás operaciones siguen funcionando. Corrija o elimine el archivo dañado en la carpeta de la lista.", "Impossible de lire le fichier d'opération {0} - il a été ignoré, les autres opérations continuent de fonctionner. Corrigez ou supprimez le fichier endommagé dans le dossier de la liste.", "Não foi possível ler o arquivo de operação {0} - ele foi ignorado e as demais operações continuam funcionando. Corrija ou exclua o arquivo danificado na pasta da lista.", "تعذّرت قراءة ملف العملية {0} - تم تخطّيه وتستمر العمليات الأخرى في العمل. أصلِح الملف التالف أو احذفه في مجلد القائمة.",
            "ऑपरेशन फ़ाइल {0} पढ़ी नहीं जा सकी - इसे छोड़ दिया गया है, बाकी ऑपरेशन काम करते रहेंगे। सूची फ़ोल्डर में क्षतिग्रस्त फ़ाइल को ठीक करें या हटाएँ।", "অপারেশন ফাইল {0} পড়া যায়নি - এটি বাদ দেওয়া হয়েছে, বাকি অপারেশনগুলো কাজ করে যাচ্ছে। তালিকার ফোল্ডারে ক্ষতিগ্রস্ত ফাইলটি ঠিক করুন বা মুছে ফেলুন।", "آپریشن فائل {0} پڑھی نہیں جا سکی - اسے چھوڑ دیا گیا ہے، باقی آپریشنز کام کرتے رہیں گے۔ فہرست کے فولڈر میں خراب فائل کو درست کریں یا حذف کریں۔", "无法读取操作文件 {0} - 已跳过，其余操作继续运行。请在列表文件夹中修复或删除损坏的文件。")
        Add("Не удалось прочитать файлы операций ({0}): {1} - они пропущены, остальные операции работают. Исправьте или удалите повреждённые файлы в папке списка.",
            "Could not read operation files ({0}): {1} - they were skipped, other operations continue working. Fix or delete the damaged files in the list folder.", "Не вдалося прочитати файли операцій ({0}): {1} - їх пропущено, решта операцій працює. Виправте або видаліть пошкоджені файли у папці списку.", "Die Vorgangsdateien ({0}) konnten nicht gelesen werden: {1} - sie wurden übersprungen, die übrigen Vorgänge laufen weiter. Reparieren oder löschen Sie die beschädigten Dateien im Listenordner.", "Impossibile leggere i file di operazione ({0}): {1} - sono stati saltati, le altre operazioni continuano a funzionare. Correggi o elimina i file danneggiati nella cartella dell'elenco.",
            "No se pudieron leer los archivos de operación ({0}): {1} - se omitieron y las demás operaciones siguen funcionando. Corrija o elimine los archivos dañados en la carpeta de la lista.", "Impossible de lire les fichiers d'opération ({0}) : {1} - ils ont été ignorés, les autres opérations continuent de fonctionner. Corrigez ou supprimez les fichiers endommagés dans le dossier de la liste.", "Não foi possível ler os arquivos de operação ({0}): {1} - eles foram ignorados e as demais operações continuam funcionando. Corrija ou exclua os arquivos danificados na pasta da lista.", "تعذّرت قراءة ملفات العمليات ({0}): {1} - تم تخطّيها وتستمر العمليات الأخرى في العمل. أصلِح الملفات التالفة أو احذفها في مجلد القائمة.",
            "ऑपरेशन फ़ाइलें ({0}) पढ़ी नहीं जा सकीं: {1} - इन्हें छोड़ दिया गया है, बाकी ऑपरेशन काम करते रहेंगे। सूची फ़ोल्डर में क्षतिग्रस्त फ़ाइलों को ठीक करें या हटाएँ।", "অপারেশন ফাইলগুলো ({0}) পড়া যায়নি: {1} - এগুলো বাদ দেওয়া হয়েছে, বাকি অপারেশনগুলো কাজ করে যাচ্ছে। তালিকার ফোল্ডারে ক্ষতিগ্রস্ত ফাইলগুলো ঠিক করুন বা মুছে ফেলুন।", "آپریشن فائلیں ({0}) پڑھی نہیں جا سکیں: {1} - انہیں چھوڑ دیا گیا ہے، باقی آپریشنز کام کرتے رہیں گے۔ فہرست کے فولڈر میں خراب فائلوں کو درست کریں یا حذف کریں۔", "无法读取操作文件（{0}）：{1} - 已跳过，其余操作继续运行。请在列表文件夹中修复或删除损坏的文件。")
        Add("{0} и ещё {1}",
            "{0} and {1} more", "{0} і ще {1}", "{0} und {1} weitere", "{0} e altri {1}",
            "{0} y {1} más", "{0} et {1} de plus", "{0} e mais {1}", "{0} و{1} أخرى",
            "{0} और {1} अन्य", "{0} এবং আরও {1}টি", "{0} اور {1} مزید", "{0} 以及另外 {1} 个")
        Add("{0} - пропущено повреждённых: {1}",
            "{0} - unreadable skipped: {1}", "{0} - пропущено пошкоджених: {1}", "{0} - unlesbare übersprungen: {1}", "{0} - file illeggibili saltati: {1}",
            "{0} - ilegibles omitidos: {1}", "{0} - illisibles ignorés : {1}", "{0} - ilegíveis ignorados: {1}", "{0} - ملفات غير مقروءة متخطاة: {1}",
            "{0} - छोड़ी गई अपठनीय फ़ाइलें: {1}", "{0} - বাদ দেওয়া অপাঠ্য ফাইল: {1}", "{0} - چھوڑی گئی ناقابلِ مطالعہ فائلیں: {1}", "{0} - 已跳过无法读取的文件：{1}")
        Add("{0} мин",
            "{0} min", "{0} хв", "{0} Min.", "{0} min",
            "{0} min", "{0} min", "{0} min", "{0} د",
            "{0} मिनट", "{0} মিনিট", "{0} منٹ", "{0} 分钟")
        Add("{0} ч",
            "{0} h", "{0} год", "{0} h", "{0} h",
            "{0} h", "{0} h", "{0} h", "{0} س",
            "{0} घंटा", "{0} ঘণ্টা", "{0} گھنٹہ", "{0} 小时")
        Add("{0} ч {1} мин",
            "{0} h {1} min", "{0} год {1} хв", "{0} h {1} Min.", "{0} h {1} min",
            "{0} h {1} min", "{0} h {1} min", "{0} h {1} min", "{0} س {1} د",
            "{0} घंटा {1} मिनट", "{0} ঘণ্টা {1} মিনিট", "{0} گھنٹہ {1} منٹ", "{0} 小时 {1} 分钟")
        Add("{0}: последний запуск не удался",
            "{0}: the last run failed", "{0}: останній запуск не вдався", "{0}: Die letzte Ausführung ist fehlgeschlagen", "{0}: l'ultima esecuzione non è riuscita",
            "{0}: la última ejecución falló", "{0} : la dernière exécution a échoué", "{0}: a última execução falhou", "{0}: فشل آخر تشغيل",
            "{0}: पिछला रन विफल रहा", "{0}: শেষ রান ব্যর্থ হয়েছে", "{0}: پچھلا رن ناکام رہا", "{0}：上次运行失败")
        Add("архив не прошёл проверку, исходные файлы оставлены на месте",
            "the archive failed verification, the original files were left in place", "архів не пройшов перевірку, вихідні файли залишено на місці", "das Archiv hat die Prüfung nicht bestanden, die Originaldateien wurden an ihrem Platz belassen", "l'archivio non ha superato la verifica, i file originali sono stati lasciati al loro posto",
            "el archivo comprimido no superó la verificación, los archivos originales se dejaron en su sitio", "l'archive n'a pas passé la vérification, les fichiers d'origine ont été laissés en place", "o arquivo compactado não passou na verificação, os arquivos originais foram mantidos no lugar", "لم يجتز الأرشيف التحقق، وتُركت الملفات الأصلية في مكانها",
            "आर्काइव सत्यापन में विफल रहा; मूल फ़ाइलें अपनी जगह पर छोड़ दी गईं", "আর্কাইভ যাচাইয়ে ব্যর্থ হয়েছে; মূল ফাইলগুলো যথাস্থানে রাখা হয়েছে", "آرکائیو کی تصدیق ناکام رہی؛ اصل فائلیں اپنی جگہ پر چھوڑ دی گئیں", "归档文件未通过校验，原文件已保留在原处")
        Add("Архивация",
            "Archive", "Архівування", "Archivieren", "Archivia",
            "Archivar", "Archiver", "Arquivar", "أرشفة",
            "आर्काइव करना", "আর্কাইভ করা", "آرکائیو کرنا", "归档")
        Add("безвозвратно - {0}",
            "permanently - {0}", "безповоротно - {0}", "endgültig - {0}", "in modo permanente - {0}",
            "de forma permanente - {0}", "définitivement - {0}", "permanentemente - {0}", "نهائيًا - {0}",
            "स्थायी रूप से - {0}", "স্থায়ীভাবে - {0}", "مستقل طور پر - {0}", "永久删除 - {0}")
        Add("Будет обработано файлов: {0}; будет пропущено: {1}; всего {2}.",
            "Files to process: {0}; to skip: {1}; {2} in total.", "Буде оброблено файлів: {0}; буде пропущено: {1}; усього {2}.", "Zu verarbeitende Dateien: {0}; zu überspringen: {1}; insgesamt {2}.", "File da elaborare: {0}; da saltare: {1}; {2} in totale.",
            "Archivos que se procesarán: {0}; que se omitirán: {1}; {2} en total.", "Fichiers à traiter : {0} ; à ignorer : {1} ; {2} au total.", "Arquivos a processar: {0}; a ignorar: {1}; {2} no total.", "الملفات التي ستُعالج: {0}؛ التي ستُتخطى: {1}؛ الإجمالي {2}.",
            "संसाधित की जाने वाली फ़ाइलें: {0}; छोड़ी जाने वाली: {1}; कुल {2}.", "প্রক্রিয়া করা হবে এমন ফাইল: {0}; বাদ দেওয়া হবে: {1}; মোট {2}।", "پروسیس کی جانے والی فائلیں: {0}؛ چھوڑی جانے والی: {1}؛ کل {2}۔", "将处理的文件：{0}；将跳过：{1}；共 {2}。")
        Add("в Корзину",
            "to the Recycle Bin", "до Кошика", "in den Papierkorb", "nel Cestino",
            "a la Papelera de reciclaje", "dans la Corbeille", "para a Lixeira", "إلى سلة المحذوفات",
            "रीसायकल बिन में", "রিসাইকেল বিনে", "ری سائیکل بن میں", "放入回收站")
        Add("в настройках просмотрщика Корзина выключена",
            "the Recycle Bin is switched off in the viewer settings", "у налаштуваннях переглядача Кошик вимкнено", "der Papierkorb ist in den Einstellungen des Viewers deaktiviert", "il Cestino è disattivato nelle impostazioni del visualizzatore",
            "la Papelera de reciclaje está desactivada en la configuración del visor", "la Corbeille est désactivée dans les paramètres de la visionneuse", "a Lixeira está desativada nas configurações do visualizador", "سلة المحذوفات معطّلة في إعدادات العارض",
            "व्यूअर की सेटिंग्स में रीसायकल बिन बंद है", "ভিউয়ারের সেটিংয়ে রিসাইকেল বিন বন্ধ করা আছে", "ویور کی ترتیبات میں ری سائیکل بن بند ہے", "查看器设置中已关闭回收站")
        Add("В списке ресурсов нет подходящих ресурсов. Добавьте SFTP-сервер или сетевую папку в просмотрщике.",
            "There are no suitable resources in the resource list. Add an SFTP server or a network folder in the viewer.", "У списку ресурсів немає відповідних ресурсів. Додайте SFTP-сервер або мережеву папку в переглядачі.", "In der Ressourcenliste gibt es keine passenden Ressourcen. Fügen Sie im Viewer einen SFTP-Server oder einen Netzwerkordner hinzu.", "Nell'elenco delle risorse non ci sono risorse adatte. Aggiungi un server SFTP o una cartella di rete nel visualizzatore.",
            "En la lista de recursos no hay recursos adecuados. Añada un servidor SFTP o una carpeta de red en el visor.", "La liste des ressources ne contient aucune ressource adaptée. Ajoutez un serveur SFTP ou un dossier réseau dans la visionneuse.", "Não há recursos adequados na lista de recursos. Adicione um servidor SFTP ou uma pasta de rede no visualizador.", "لا توجد موارد مناسبة في قائمة الموارد. أضف خادم SFTP أو مجلد شبكة في العارض.",
            "संसाधन सूची में कोई उपयुक्त संसाधन नहीं है. व्यूअर में SFTP सर्वर या नेटवर्क फ़ोल्डर जोड़ें.", "রিসোর্স তালিকায় কোনো উপযুক্ত রিসোর্স নেই। ভিউয়ারে একটি SFTP সার্ভার বা নেটওয়ার্ক ফোল্ডার যোগ করুন।", "وسائل کی فہرست میں کوئی موزوں وسیلہ موجود نہیں۔ ویور میں ایک SFTP سرور یا نیٹ ورک فولڈر شامل کریں۔", "资源列表中没有合适的资源。请在查看器中添加 SFTP 服务器或网络文件夹。")
        Add("Включать скрытые и системные файлы",
            "Include hidden and system files", "Включати приховані та системні файли", "Versteckte Dateien und Systemdateien einschließen", "Includi file nascosti e di sistema",
            "Incluir archivos ocultos y del sistema", "Inclure les fichiers cachés et système", "Incluir arquivos ocultos e de sistema", "تضمين الملفات المخفية وملفات النظام",
            "छिपी हुई और सिस्टम फ़ाइलें शामिल करें", "লুকানো ও সিস্টেম ফাইল অন্তর্ভুক্ত করুন", "پوشیدہ اور سسٹم فائلیں شامل کریں", "包括隐藏文件和系统文件")
        Add("Включая вложенные папки",
            "Include subfolders", "Включно з вкладеними папками", "Unterordner einschließen", "Includi sottocartelle",
            "Incluir subcarpetas", "Inclure les sous-dossiers", "Incluir subpastas", "تضمين المجلدات الفرعية",
            "उप-फ़ोल्डर शामिल करें", "সাবফোল্ডার অন্তর্ভুক্ত করুন", "ذیلی فولڈر شامل کریں", "包括子文件夹")
        Add("Возобновить все",
            "Resume all", "Відновити всі", "Alle fortsetzen", "Riprendi tutte",
            "Reanudar todas", "Tout reprendre", "Retomar tudo", "استئناف الكل",
            "सभी को फिर शुरू करें", "সবগুলো পুনরায় শুরু করুন", "سب کو دوبارہ شروع کریں", "全部恢复")
        Add("Возобновить расписание",
            "Resume the schedule", "Відновити розклад", "Zeitplan fortsetzen", "Riprendi la pianificazione",
            "Reanudar la programación", "Reprendre la planification", "Retomar o agendamento", "استئناف الجدول الزمني",
            "शेड्यूल फिर शुरू करें", "সময়সূচি পুনরায় শুরু করুন", "شیڈول دوبارہ شروع کریں", "恢复计划")
        Add("Возобновлена: причина остановки устранена",
            "Resumed: the cause of the stop is gone", "Відновлено: причину зупинки усунуто", "Fortgesetzt: Die Ursache des Stopps ist behoben", "Ripresa: la causa dell'arresto è stata eliminata",
            "Reanudada: la causa de la detención se ha resuelto", "Reprise : la cause de l'arrêt a disparu", "Retomada: a causa da parada foi eliminada", "تم الاستئناف: زال سبب التوقف",
            "फिर शुरू हुआ: रुकने का कारण दूर हो गया", "পুনরায় শুরু হয়েছে: থামার কারণ দূর হয়েছে", "دوبارہ شروع ہو گیا: رکنے کی وجہ دور ہو گئی", "已恢复：停止原因已消除")
        Add("Возраст «младше» должен быть больше возраста «старше».",
            "The «younger than» age must be greater than the «older than» age.", "Вік «новіші за» має бути більшим за вік «старіші за».", "Das Alter «jünger als» muss größer sein als das Alter «älter als».", "L'età «più recente di» deve essere maggiore dell'età «più vecchio di».",
            "La edad «más reciente que» debe ser mayor que la edad «más antiguo que».", "L'âge « plus récent que » doit être supérieur à l'âge « plus ancien que ».", "A idade «mais recente que» deve ser maior que a idade «mais antigo que».", "يجب أن يكون عمر «أحدث من» أكبر من عمر «أقدم من».",
            "«इससे नई» की सीमा «इससे पुरानी» की सीमा से अधिक होनी चाहिए.", "«এর চেয়ে নতুন»-এর মান অবশ্যই «এর চেয়ে পুরনো»-র মানের চেয়ে বড় হতে হবে।", "«اس سے نئی» کی قدر «اس سے پرانی» کی قدر سے زیادہ ہونی چاہیے۔", "「不足」的值必须大于「超过」的值。")
        Add("Время",
            "Time", "Час", "Zeit", "Ora",
            "Hora", "Heure", "Hora", "الوقت",
            "समय", "সময়", "وقت", "时间")
        Add("Время изменения",
            "Modified", "Змінено", "Geändert", "Modificato",
            "Modificado", "Modifié le", "Modificado em", "تاريخ التعديل",
            "संशोधन का समय", "পরিবর্তনের সময়", "ترمیم کا وقت", "修改时间")
        Add("Вручную",
            "Manual", "Уручну", "Manuell", "Manuale",
            "Manual", "Manuel", "Manual", "يدويًا",
            "मैन्युअल", "ম্যানুয়াল", "دستی", "手动")
        Add("Выберите хотя бы один тип файлов.",
            "Select at least one file type.", "Виберіть хоча б один тип файлів.", "Wählen Sie mindestens einen Dateityp aus.", "Seleziona almeno un tipo di file.",
            "Seleccione al menos un tipo de archivo.", "Sélectionnez au moins un type de fichier.", "Selecione pelo menos um tipo de arquivo.", "اختر نوع ملف واحدًا على الأقل.",
            "कम से कम एक फ़ाइल प्रकार चुनें.", "অন্তত একটি ফাইলের ধরন বেছে নিন।", "کم از کم ایک فائل کی قسم منتخب کریں۔", "请至少选择一种文件类型。")
        Add("Выбор ресурса",
            "Choose a resource", "Вибір ресурсу", "Ressource auswählen", "Scegli una risorsa",
            "Elegir un recurso", "Choisir une ressource", "Escolher um recurso", "اختيار مورد",
            "संसाधन चुनें", "রিসোর্স বেছে নিন", "وسیلہ منتخب کریں", "选择资源")
        Add("Выбрать",
            "Choose", "Вибрати", "Auswählen", "Scegli",
            "Elegir", "Choisir", "Escolher", "اختيار",
            "चुनें", "বেছে নিন", "منتخب کریں", "选择")
        Add("Выбрать..",
            "Choose..", "Вибрати..", "Auswählen..", "Scegli..",
            "Elegir..", "Choisir..", "Escolher..", "اختيار..",
            "चुनें..", "বেছে নিন..", "منتخب کریں..", "选择..")
        Add("Выключите, чтобы остановить все расписания. Запуск вручную остаётся доступным.",
            "Switch off to stop every schedule. Running by hand stays available.", "Вимкніть, щоб зупинити всі розклади. Запуск уручну залишається доступним.", "Ausschalten, um alle Zeitpläne anzuhalten. Der manuelle Start bleibt möglich.", "Disattiva per fermare tutte le pianificazioni. L'esecuzione manuale resta disponibile.",
            "Desactive para detener todas las programaciones. La ejecución manual sigue disponible.", "Désactivez pour arrêter toutes les planifications. L'exécution manuelle reste disponible.", "Desative para parar todos os agendamentos. A execução manual continua disponível.", "عطّل هذا الخيار لإيقاف جميع الجداول الزمنية. يظل التشغيل اليدوي متاحًا.",
            "सभी शेड्यूल रोकने के लिए बंद करें. मैन्युअल रूप से चलाना उपलब्ध रहेगा.", "সব সময়সূচি থামাতে বন্ধ করুন। হাতে চালানো উপলব্ধ থাকবে।", "تمام شیڈول روکنے کے لیے بند کریں۔ دستی طور پر چلانا دستیاب رہے گا۔", "关闭后将停止所有计划。仍可手动运行。")
        Add("{0} файл",
            "{0} file", "{0} файл", "{0} Datei", "{0} file",
            "{0} archivo", "{0} fichier", "{0} arquivo", "{0} ملف",
            "{0} फ़ाइल", "{0}টি ফাইল", "{0} فائل", "{0} 个文件")
        Add("{0} файла",
            "{0} files", "{0} файли", "{0} Dateien", "{0} file",
            "{0} archivos", "{0} fichiers", "{0} arquivos", "{0} ملفات",
            "{0} फ़ाइलें", "{0}টি ফাইল", "{0} فائلیں", "{0} 个文件")
        Add("{0} файлов",
            "{0} files", "{0} файлів", "{0} Dateien", "{0} file",
            "{0} archivos", "{0} fichiers", "{0} arquivos", "{0} ملف",
            "{0} फ़ाइलें", "{0}টি ফাইল", "{0} فائلیں", "{0} 个文件")
        Add("Выполнено: {0}",
            "Completed: {0}", "Виконано: {0}", "Abgeschlossen: {0}", "Completato: {0}",
            "Completado: {0}", "Terminé : {0}", "Concluído: {0}", "اكتمل: {0}",
            "पूरा हुआ: {0}", "সম্পন্ন: {0}", "مکمل: {0}", "已完成：{0}")
        Add("Выполнено: {0}, пропущено: {1}",
            "Completed: {0}, skipped: {1}", "Виконано: {0}, пропущено: {1}", "Abgeschlossen: {0}, übersprungen: {1}", "Completato: {0}, saltati: {1}",
            "Completado: {0}, omitidos: {1}", "Terminé : {0}, ignorés : {1}", "Concluído: {0}, ignorados: {1}", "اكتمل: {0}، تم تخطي: {1}",
            "पूरा हुआ: {0}, छोड़ी गईं: {1}", "সম্পন্ন: {0}, বাদ দেওয়া হয়েছে: {1}", "مکمل: {0}، چھوڑی گئیں: {1}", "已完成：{0}，已跳过：{1}")
        Add("Выполнить один раз при запуске программы {0}",
            "Run once when {0} starts", "Виконати один раз під час запуску програми {0}", "Einmal beim Start von {0} ausführen", "Esegui una volta all'avvio di {0}", "Ejecutar una vez al iniciar {0}", "Exécuter une fois au démarrage de {0}", "Executar uma vez ao iniciar o programa {0}", "التنفيذ مرة واحدة عند بدء تشغيل {0}", "{0} शुरू होने पर एक बार चलाएँ", "{0} চালু হলে একবার চালান", "{0} شروع ہونے پر ایک بار چلائیں", "{0} 启动时运行一次")
        Add("Выполняется с опозданием: запуск был назначен на {0}",
            "Running late: the run was due at {0}", "Виконується із запізненням: запуск був призначений на {0}", "Läuft verspätet: Die Ausführung war für {0} vorgesehen", "In esecuzione in ritardo: l'esecuzione era prevista per {0}",
            "En ejecución con retraso: la ejecución estaba programada para {0}", "Exécution en retard : elle était prévue à {0}", "Em execução com atraso: a execução estava prevista para {0}", "قيد التشغيل متأخرًا: كان التشغيل مجدولًا في {0}",
            "देरी से चल रहा है: रन {0} के लिए निर्धारित था", "দেরিতে চলছে: রানটি {0}-এর জন্য নির্ধারিত ছিল", "تاخیر سے چل رہا ہے: رن {0} پر مقرر تھا", "延迟运行：原定于 {0} 运行")
        Add("Выполняется..",
            "Running..", "Виконується..", "Wird ausgeführt..", "In esecuzione..",
            "En ejecución..", "Exécution..", "Executando..", "قيد التنفيذ..",
            "चल रहा है..", "চলছে..", "چل رہا ہے..", "正在运行..")
        Add("Выполнять операции по расписанию на этом компьютере",
            "Run scheduled operations on this computer", "Виконувати операції за розкладом на цьому комп'ютері", "Geplante Vorgänge auf diesem Computer ausführen", "Esegui le operazioni pianificate su questo computer",
            "Ejecutar las operaciones programadas en este equipo", "Exécuter les opérations planifiées sur cet ordinateur", "Executar operações agendadas neste computador", "تنفيذ العمليات المجدولة على هذا الكمبيوتر",
            "इस कंप्यूटर पर शेड्यूल के अनुसार ऑपरेशन चलाएँ", "এই কম্পিউটারে সময়সূচি অনুযায়ী অপারেশন চালান", "اس کمپیوٹر پر شیڈول کے مطابق آپریشن چلائیں", "在此计算机上按计划运行操作")
        Add("Выполнять по расписанию",
            "Run on a schedule", "Виконувати за розкладом", "Nach Zeitplan ausführen", "Esegui in base a una pianificazione",
            "Ejecutar según una programación", "Exécuter selon une planification", "Executar conforme um agendamento", "التنفيذ حسب الجدول الزمني",
            "शेड्यूल के अनुसार चलाएँ", "সময়সূচি অনুযায়ী চালান", "شیڈول کے مطابق چلائیں", "按计划运行")
        Add("Действие",
            "Action", "Дія", "Aktion", "Azione",
            "Acción", "Action", "Ação", "الإجراء",
            "कार्रवाई", "অ্যাকশন", "عمل", "动作")
        Add("для ресурса не сохранён пароль: {0}",
            "no password is stored for the resource: {0}", "для ресурсу не збережено пароль: {0}", "für die Ressource ist kein Passwort gespeichert: {0}", "per la risorsa non è salvata alcuna password: {0}",
            "no hay ninguna contraseña guardada para el recurso: {0}", "aucun mot de passe n'est enregistré pour la ressource : {0}", "nenhuma senha está salva para o recurso: {0}", "لا توجد كلمة مرور محفوظة للمورد: {0}",
            "संसाधन के लिए पासवर्ड सहेजा नहीं गया है: {0}", "রিসোর্সের জন্য কোনো পাসওয়ার্ড সংরক্ষিত নেই: {0}", "وسیلے کے لیے پاس ورڈ محفوظ نہیں ہے: {0}", "未保存该资源的密码：{0}")
        Add("Для этого компьютера",
            "For this computer", "Для цього комп'ютера", "Für diesen Computer", "Per questo computer",
            "Para este equipo", "Pour cet ordinateur", "Para este computador", "لهذا الكمبيوتر",
            "इस कंप्यूटर के लिए", "এই কম্পিউটারের জন্য", "اس کمپیوٹر کے لیے", "适用于此计算机")
        Add("дн.",
            "d", "дн.", "Tg.", "gg",
            "d", "j", "d", "يوم",
            "दिन", "দিন", "دن", "天")
        Add("ежедневно в {0}",
            "daily at {0}", "щодня о {0}", "täglich um {0}", "ogni giorno alle {0}",
            "todos los días a las {0}", "tous les jours à {0}", "diariamente às {0}", "يوميًا في {0}",
            "प्रतिदिन {0} पर", "প্রতিদিন {0}-এ", "روزانہ {0} پر", "每天 {0}")
        Add("Если выключено, обрабатываются только файлы самой папки.",
            "When off, only the files of the folder itself are processed.", "Якщо вимкнено, обробляються лише файли самої папки.", "Wenn deaktiviert, werden nur die Dateien des Ordners selbst verarbeitet.", "Se disattivato, vengono elaborati solo i file della cartella stessa.",
            "Si está desactivado, solo se procesan los archivos de la propia carpeta.", "Si cette option est désactivée, seuls les fichiers du dossier lui-même sont traités.", "Quando desativado, apenas os arquivos da própria pasta são processados.", "عند التعطيل، تتم معالجة ملفات المجلد نفسه فقط.",
            "बंद होने पर केवल फ़ोल्डर की अपनी फ़ाइलें संसाधित होती हैं.", "বন্ধ থাকলে শুধু ফোল্ডারের নিজস্ব ফাইলগুলো প্রক্রিয়া করা হয়।", "بند ہونے پر صرف فولڈر کی اپنی فائلیں پروسیس کی جاتی ہیں۔", "关闭时，仅处理文件夹本身的文件。")
        Add("Если имя занято",
            "If the name is taken", "Якщо ім'я зайняте", "Wenn der Name bereits vergeben ist", "Se il nome è già in uso",
            "Si el nombre ya está en uso", "Si le nom existe déjà", "Se o nome já existir", "إذا كان الاسم مستخدمًا",
            "यदि नाम पहले से मौजूद हो", "নামটি আগে থেকে থাকলে", "اگر نام پہلے سے موجود ہو", "名称已存在时")
        Add("Ещё не запускалась",
            "Has not run yet", "Ще не запускалася", "Noch nicht ausgeführt", "Non ancora eseguita",
            "Aún no se ha ejecutado", "Pas encore exécutée", "Ainda não executada", "لم تُشغَّل بعد",
            "अभी तक नहीं चला", "এখনও চালানো হয়নি", "ابھی تک نہیں چلا", "尚未运行")
        Add("Ждёт очереди",
            "Waiting in the queue", "Очікує черги", "In der Warteschlange", "In coda",
            "En cola", "En attente de son tour", "Aguardando a vez", "في انتظار دورها",
            "कतार में प्रतीक्षा कर रहा है", "সারিতে অপেক্ষা করছে", "قطار میں انتظار کر رہا ہے", "排队等待中")
        Add("Журнал операций по расписанию",
            "Scheduled operations history", "Журнал запланованих операцій", "Verlauf der geplanten Vorgänge", "Cronologia delle operazioni pianificate",
            "Historial de operaciones programadas", "Historique des opérations planifiées", "Histórico das operações agendadas", "سجل العمليات المجدولة",
            "शेड्यूल किए गए ऑपरेशनों का इतिहास", "সময়সূচিবদ্ধ অপারেশনের ইতিহাস", "شیڈول شدہ آپریشنز کی ہسٹری", "计划操作历史记录")
        Add("Журнал пуст.",
            "The history is empty.", "Журнал порожній.", "Der Verlauf ist leer.", "La cronologia è vuota.",
            "El historial está vacío.", "L'historique est vide.", "O histórico está vazio.", "السجل فارغ.",
            "इतिहास खाली है.", "ইতিহাস খালি।", "ہسٹری خالی ہے۔", "历史记录为空。")
        Add("Журнал..",
            "History..", "Журнал..", "Verlauf..", "Cronologia..",
            "Historial..", "Historique..", "Histórico..", "السجل..",
            "इतिहास..", "ইতিহাস..", "ہسٹری..", "历史记录..")
        Add("За всё время",
            "All time", "За весь час", "Gesamter Zeitraum", "Tutto il periodo",
            "Todo el período", "Toute la période", "Todo o período", "كل الأوقات",
            "पूरी अवधि", "সম্পূর্ণ সময়কাল", "پوری مدت", "全部时间")
        Add("За последние сутки",
            "Last 24 hours", "За останню добу", "Letzte 24 Stunden", "Ultime 24 ore",
            "Últimas 24 horas", "Dernières 24 heures", "Últimas 24 horas", "آخر 24 ساعة",
            "पिछला एक दिन", "গত এক দিন", "پچھلا ایک دن", "最近一天")
        Add("За последний час",
            "Last hour", "За останню годину", "Letzte Stunde", "Ultima ora",
            "Última hora", "Dernière heure", "Última hora", "آخر ساعة",
            "पिछला एक घंटा", "গত এক ঘণ্টা", "پچھلا ایک گھنٹہ", "最近一小时")
        Add("Запустить все",
            "Run all", "Запустити всі", "Alle ausführen", "Esegui tutte",
            "Ejecutar todas", "Tout exécuter", "Executar tudo", "تشغيل الكل",
            "सभी चलाएँ", "সব চালান", "سب چلائیں", "全部运行")
        Add("Запустить все операции сейчас",
            "Run all operations now", "Запустити всі операції зараз", "Alle Vorgänge jetzt ausführen", "Esegui tutte le operazioni ora",
            "Ejecutar todas las operaciones ahora", "Exécuter toutes les opérations maintenant", "Executar todas as operações agora", "تشغيل جميع العمليات الآن",
            "सभी ऑपरेशन अभी चलाएँ", "সব অপারেশন এখনই চালান", "تمام آپریشن ابھی چلائیں", "立即运行所有操作")
        Add("Запустить все сейчас",
            "Run all now", "Запустити всі зараз", "Alle jetzt ausführen", "Esegui tutte ora",
            "Ejecutar todas ahora", "Tout exécuter maintenant", "Executar tudo agora", "تشغيل الكل الآن",
            "सभी अभी चलाएँ", "সব এখনই চালান", "سب ابھی چلائیں", "立即全部运行")
        Add("Запустить сейчас",
            "Run now", "Запустити зараз", "Jetzt ausführen", "Esegui ora",
            "Ejecutar ahora", "Exécuter maintenant", "Executar agora", "تشغيل الآن",
            "अभी चलाएँ", "এখনই চালান", "ابھی چلائیں", "立即运行")
        Add("Значения условий не могут быть отрицательными.",
            "Condition values cannot be negative.", "Значення умов не можуть бути від'ємними.", "Die Werte der Bedingungen dürfen nicht negativ sein.", "I valori delle condizioni non possono essere negativi.",
            "Los valores de las condiciones no pueden ser negativos.", "Les valeurs des conditions ne peuvent pas être négatives.", "Os valores das condições não podem ser negativos.", "لا يمكن أن تكون قيم الشروط سالبة.",
            "शर्तों के मान ऋणात्मक नहीं हो सकते.", "শর্তের মান ঋণাত্মক হতে পারবে না।", "شرائط کی قدریں منفی نہیں ہو سکتیں۔", "条件的值不能为负数。")
        Add("изменить задачу расписания",
            "change scheduled task", "змінити завдання розкладу", "geplante Aufgabe ändern", "modificare attività pianificata",
            "cambiar tarea programada", "modifier une tâche planifiée", "alterar tarefa agendada", "تعديل مهمة مجدولة",
            "शेड्यूल कार्य बदलें", "নির্ধারিত কাজ পরিবর্তন করুন", "شیڈول کام تبدیل کریں", "更改计划任务")
        Add("Изменить..",
            "Edit..", "Змінити..", "Bearbeiten..", "Modifica..",
            "Modificar..", "Modifier..", "Editar..", "تعديل..",
            "संपादित करें..", "সম্পাদনা করুন..", "ترمیم کریں..", "编辑..")
        Add("имя уже занято: {0}",
            "the name is already taken: {0}", "ім'я вже зайняте: {0}", "der Name ist bereits vergeben: {0}", "il nome è già in uso: {0}",
            "el nombre ya está en uso: {0}", "le nom existe déjà : {0}", "o nome já existe: {0}", "الاسم مستخدم بالفعل: {0}",
            "नाम पहले से उपयोग में है: {0}", "নামটি আগেই ব্যবহৃত হয়েছে: {0}", "نام پہلے سے استعمال میں ہے: {0}", "名称已被占用：{0}")
        Add("Исключить по маске",
            "Exclude by mask", "Виключити за маскою", "Nach Maske ausschließen", "Escludi per maschera",
            "Excluir por máscara", "Exclure par masque", "Excluir por máscara", "استبعاد حسب النمط",
            "मास्क से बाहर रखें", "মাস্ক অনুযায়ী বাদ দিন", "ماسک کے مطابق خارج کریں", "按通配符排除")
        Add("Источник",
            "Source", "Джерело", "Quelle", "Origine",
            "Origen", "Source", "Origem", "المصدر",
            "स्रोत", "উৎস", "ماخذ", "来源")
        Add("Источник должен быть полным путём: диск:\папка или \\сервер\ресурс\папка.",
            "The source must be a full path: drive:\folder or \\server\share\folder.", "Джерело має бути повним шляхом: диск:\папка або \\сервер\ресурс\папка.", "Die Quelle muss ein vollständiger Pfad sein: Laufwerk:\Ordner oder \\Server\Freigabe\Ordner.", "L'origine deve essere un percorso completo: unità:\cartella o \\server\condivisione\cartella.",
            "El origen debe ser una ruta completa: unidad:\carpeta o \\servidor\recurso compartido\carpeta.", "La source doit être un chemin complet : lecteur:\dossier ou \\serveur\partage\dossier.", "A origem deve ser um caminho completo: unidade:\pasta ou \\servidor\compartilhamento\pasta.", "يجب أن يكون المصدر مسارًا كاملًا: القرص:\المجلد أو \\الخادم\المشاركة\المجلد.",
            "स्रोत पूरा पथ होना चाहिए: ड्राइव:\फ़ोल्डर या \\सर्वर\शेयर\फ़ोल्डर.", "উৎস অবশ্যই পূর্ণ পাথ হতে হবে: ড্রাইভ:\ফোল্ডার বা \\সার্ভার\শেয়ার\ফোল্ডার।", "ماخذ مکمل راستہ ہونا چاہیے: ڈرائیو:\فولڈر یا \\سرور\شیئر\فولڈر۔", "来源必须是完整路径：驱动器:\文件夹 或 \\服务器\共享\文件夹。")
        Add("Источник и назначение",
            "Source and destination", "Джерело і призначення", "Quelle und Ziel", "Origine e destinazione",
            "Origen y destino", "Source et destination", "Origem e destino", "المصدر والوجهة",
            "स्रोत और गंतव्य", "উৎস ও গন্তব্য", "ماخذ اور منزل", "来源和目标")
        Add("Источник и назначение - одна и та же папка ресурса.",
            "The source and the destination are the same resource folder.", "Джерело і призначення - це одна й та сама папка ресурсу.", "Quelle und Ziel sind derselbe Ressourcenordner.", "L'origine e la destinazione sono la stessa cartella della risorsa.",
            "El origen y el destino son la misma carpeta del recurso.", "La source et la destination sont le même dossier de la ressource.", "A origem e o destino são a mesma pasta do recurso.", "المصدر والوجهة هما المجلد نفسه في المورد.",
            "स्रोत और गंतव्य एक ही संसाधन फ़ोल्डर हैं.", "উৎস ও গন্তব্য একই রিসোর্স ফোল্ডার।", "ماخذ اور منزل وسیلے کا ایک ہی فولڈر ہیں۔", "来源和目标是同一个资源文件夹。")
        Add("исходная папка недоступна: {0}",
            "the source folder is not available: {0}", "вихідна папка недоступна: {0}", "der Quellordner ist nicht verfügbar: {0}", "la cartella di origine non è disponibile: {0}",
            "la carpeta de origen no está disponible: {0}", "le dossier source n'est pas disponible : {0}", "a pasta de origem não está disponível: {0}", "المجلد المصدر غير متاح: {0}",
            "स्रोत फ़ोल्डर उपलब्ध नहीं है: {0}", "উৎস ফোল্ডার পাওয়া যাচ্ছে না: {0}", "ماخذ فولڈر دستیاب نہیں ہے: {0}", "来源文件夹不可用：{0}")
        Add("Исходные файлы удаляются только после того, как архив прочитан обратно и сверен.",
            "The original files are deleted only after the archive has been read back and checked.", "Вихідні файли видаляються лише після того, як архів прочитано назад і звірено.", "Die Originaldateien werden erst gelöscht, nachdem das Archiv zurückgelesen und geprüft wurde.", "I file originali vengono eliminati solo dopo che l'archivio è stato riletto e verificato.",
            "Los archivos originales se eliminan solo después de que el archivo comprimido se haya leído de nuevo y verificado.", "Les fichiers d'origine ne sont supprimés qu'après que l'archive a été relue et vérifiée.", "Os arquivos originais só são excluídos depois que o arquivo compactado é relido e conferido.", "لا تُحذف الملفات الأصلية إلا بعد قراءة الأرشيف مجددًا والتحقق منه.",
            "मूल फ़ाइलें तभी हटाई जाती हैं जब आर्काइव को वापस पढ़कर जाँच लिया जाए.", "আর্কাইভ আবার পড়ে যাচাই করার পরই মূল ফাইলগুলো মুছে ফেলা হয়।", "اصل فائلیں صرف اس وقت حذف کی جاتی ہیں جب آرکائیو کو واپس پڑھ کر جانچ لیا جائے۔", "只有在归档文件被重新读取并校验后，才会删除原文件。")
        Add("каждые {0} дн. в {1}",
            "every {0} d at {1}", "кожні {0} дн. о {1}", "alle {0} Tg. um {1}", "ogni {0} gg alle {1}",
            "cada {0} d a las {1}", "tous les {0} j à {1}", "a cada {0} d às {1}", "كل {0} يوم في {1}",
            "हर {0} दिन में {1} पर", "প্রতি {0} দিনে {1}-এ", "ہر {0} دن بعد {1} پر", "每 {0} 天 {1}")
        Add("каждые {0} с {1}",
            "every {0} from {1}", "кожні {0} з {1}", "alle {0} ab {1}", "ogni {0} dalle {1}",
            "cada {0} desde las {1}", "toutes les {0} à partir de {1}", "a cada {0} a partir de {1}", "كل {0} بدءًا من {1}",
            "हर {0}, {1} से", "প্রতি {0} পরপর, {1} থেকে", "ہر {0} بعد، {1} سے", "每 {0}，从 {1} 开始")
        Add("ключ сервера не подтверждён: {0}",
            "the server key is not confirmed: {0}", "ключ сервера не підтверджено: {0}", "der Serverschlüssel wurde nicht bestätigt: {0}", "la chiave del server non è confermata: {0}",
            "la clave del servidor no está confirmada: {0}", "la clé du serveur n'est pas confirmée : {0}", "a chave do servidor não foi confirmada: {0}", "لم يتم تأكيد مفتاح الخادم: {0}",
            "सर्वर की कुंजी की पुष्टि नहीं हुई है: {0}", "সার্ভারের কী নিশ্চিত করা হয়নি: {0}", "سرور کی کلید کی تصدیق نہیں ہوئی: {0}", "服务器密钥未确认：{0}")
        Add("Копирование",
            "Copy", "Копіювання", "Kopieren", "Copia",
            "Copiar", "Copier", "Copiar", "نسخ",
            "कॉपी करना", "কপি করা", "کاپی کرنا", "复制")
        Add("Копирование, перенос, удаление и архивация файлов по расписанию или вручную.",
            "Copy, move, delete and archive files on a schedule or by hand.", "Копіювання, переміщення, видалення та архівування файлів за розкладом або вручну.", "Dateien nach Zeitplan oder manuell kopieren, verschieben, löschen und archivieren.", "Copia, sposta, elimina e archivia file in base a una pianificazione o manualmente.",
            "Copiar, mover, eliminar y archivar archivos según una programación o manualmente.", "Copiez, déplacez, supprimez et archivez des fichiers selon une planification ou manuellement.", "Copie, mova, exclua e arquive arquivos de forma agendada ou manual.", "نسخ الملفات ونقلها وحذفها وأرشفتها حسب جدول زمني أو يدويًا.",
            "शेड्यूल के अनुसार या मैन्युअल रूप से फ़ाइलों की कॉपी, स्थानांतरण, हटाना और आर्काइव.", "সময়সূচি অনুযায়ী বা হাতে ফাইল কপি, সরানো, মুছে ফেলা ও আর্কাইভ করা।", "شیڈول کے مطابق یا دستی طور پر فائلوں کی کاپی، منتقلی، حذف اور آرکائیو۔", "按计划或手动复制、移动、删除和归档文件。")
        Add("копия не совпала с оригиналом: {0}",
            "the copy does not match the original: {0}", "копія не збігається з оригіналом: {0}", "die Kopie stimmt nicht mit dem Original überein: {0}", "la copia non corrisponde all'originale: {0}",
            "la copia no coincide con el original: {0}", "la copie ne correspond pas à l'original : {0}", "a cópia não corresponde ao original: {0}", "النسخة لا تطابق الأصل: {0}",
            "कॉपी मूल फ़ाइल से मेल नहीं खाती: {0}", "কপিটি মূল ফাইলের সঙ্গে মেলেনি: {0}", "کاپی اصل فائل سے مطابقت نہیں رکھتی: {0}", "副本与原文件不一致：{0}")
        Add("Корень ресурса защищён PIN-кодом.",
            "The root of the resource is PIN-locked.", "Корінь ресурсу захищено PIN-кодом.", "Das Stammverzeichnis der Ressource ist durch eine PIN geschützt.", "La radice della risorsa è protetta da un PIN.",
            "La raíz del recurso está protegida con un PIN.", "La racine de la ressource est protégée par un code PIN.", "A raiz do recurso está protegida por um PIN.", "جذر المورد محمي برمز PIN.",
            "संसाधन का रूट PIN से सुरक्षित है.", "রিসোর্সের রুট PIN দিয়ে সুরক্ষিত।", "وسیلے کا روٹ PIN سے محفوظ ہے۔", "该资源的根目录受 PIN 保护。")
        Add("Корзина не приняла файл",
            "the Recycle Bin did not take the file", "Кошик не прийняв файл", "der Papierkorb hat die Datei nicht angenommen", "il Cestino non ha accettato il file",
            "la Papelera de reciclaje no aceptó el archivo", "la Corbeille n'a pas accepté le fichier", "a Lixeira não aceitou o arquivo", "لم تقبل سلة المحذوفات الملف",
            "रीसायकल बिन ने फ़ाइल स्वीकार नहीं की", "রিসাইকেল বিন ফাইলটি নেয়নি", "ری سائیکل بن نے فائل قبول نہیں کی", "回收站未接收该文件")
        Add("Корзина отключена для этого диска",
            "the Recycle Bin is switched off for this drive", "Кошик вимкнено для цього диска", "der Papierkorb ist für dieses Laufwerk deaktiviert", "il Cestino è disattivato per questa unità",
            "la Papelera de reciclaje está desactivada para esta unidad", "la Corbeille est désactivée pour ce lecteur", "a Lixeira está desativada para esta unidade", "سلة المحذوفات معطّلة لهذا القرص",
            "इस ड्राइव के लिए रीसायकल बिन बंद है", "এই ড্রাইভের জন্য রিসাইকেল বিন বন্ধ আছে", "اس ڈرائیو کے لیے ری سائیکل بن بند ہے", "此驱动器已关闭回收站")
        Add("Маска имени",
            "Name mask", "Маска імені", "Namensmaske", "Maschera del nome",
            "Máscara de nombre", "Masque de nom", "Máscara de nome", "نمط الاسم",
            "नाम मास्क", "নামের মাস্ক", "نام کا ماسک", "名称通配符")
        Add("МБ",
            "MB", "МБ", "MB", "MB",
            "MB", "Mo", "MB", "ميغابايت",
            "MB", "MB", "MB", "MB")
        Add("Программа {0} запускается при входе в Windows. Расписание работает, пока она запущена.",
            "{0} starts when you sign in to Windows. The schedule works while it is running.", "Програма {0} запускається під час входу в Windows. Розклад працює, поки її запущено.", "{0} startet bei der Anmeldung an Windows. Der Zeitplan funktioniert, solange das Programm läuft.", "{0} si avvia all'accesso a Windows. La pianificazione funziona finché il programma è in esecuzione.", "{0} se inicia al iniciar sesión en Windows. La programación funciona mientras el programa está en ejecución.", "{0} démarre à l'ouverture de session Windows. La planification fonctionne tant que le programme est en cours d'exécution.", "O programa {0} é iniciado quando você entra no Windows. O agendamento funciona enquanto ele estiver em execução.", "يبدأ البرنامج {0} عند تسجيل الدخول إلى Windows. يعمل الجدول الزمني ما دام البرنامج قيد التشغيل.", "Windows में साइन इन करने पर {0} शुरू हो जाता है. शेड्यूल तब तक काम करता है जब तक यह प्रोग्राम चल रहा है.", "Windows-এ সাইন ইন করলে {0} চালু হয়। প্রোগ্রামটি চালু থাকা পর্যন্ত সময়সূচি কাজ করে।", "Windows میں سائن اِن کرنے پر {0} شروع ہو جاتا ہے۔ شیڈول اس وقت تک کام کرتا ہے جب تک یہ پروگرام چل رہا ہو۔", "登录 Windows 时 {0} 会自动启动。只要它在运行，计划就会生效。")
        Add("Программа {0} не запускается при входе в Windows, поэтому расписание работает только пока она открыта. Включить автозапуск можно в настройках программы.",
            "{0} does not start when you sign in to Windows, so the schedule works only while it is open. You can turn on autostart in its settings.", "Програма {0} не запускається під час входу в Windows, тому розклад працює лише поки її відкрито. Увімкнути автозапуск можна в налаштуваннях програми.", "{0} startet nicht bei der Anmeldung an Windows, daher funktioniert der Zeitplan nur, solange das Programm geöffnet ist. Den Autostart können Sie in dessen Einstellungen aktivieren.", "{0} non si avvia all'accesso a Windows, quindi la pianificazione funziona solo finché il programma è aperto. Puoi attivare l'avvio automatico nelle sue impostazioni.", "{0} no se inicia al iniciar sesión en Windows, por lo que la programación solo funciona mientras el programa está abierto. Puede activar el inicio automático en su configuración.", "{0} ne démarre pas à l'ouverture de session Windows, la planification ne fonctionne donc que lorsque le programme est ouvert. Vous pouvez activer le démarrage automatique dans ses paramètres.", "O programa {0} não é iniciado quando você entra no Windows, por isso o agendamento funciona apenas enquanto ele está aberto. Você pode ativar a inicialização automática nas configurações dele.", "لا يبدأ البرنامج {0} عند تسجيل الدخول إلى Windows، لذلك يعمل الجدول الزمني فقط ما دام مفتوحًا. يمكنك تفعيل التشغيل التلقائي من إعدادات البرنامج.", "Windows में साइन इन करने पर {0} शुरू नहीं होता, इसलिए शेड्यूल केवल तभी काम करता है जब यह प्रोग्राम खुला हो. ऑटोस्टार्ट प्रोग्राम की सेटिंग्स में चालू किया जा सकता है.", "Windows-এ সাইন ইন করলে {0} চালু হয় না, তাই সময়সূচি শুধু প্রোগ্রামটি খোলা থাকলেই কাজ করে। অটোস্টার্ট প্রোগ্রামের সেটিংয়ে চালু করা যায়।", "Windows میں سائن اِن کرنے پر {0} شروع نہیں ہوتا، اس لیے شیڈول صرف اسی وقت کام کرتا ہے جب یہ پروگرام کھلا ہو۔ آٹو اسٹارٹ پروگرام کی ترتیبات میں آن کیا جا سکتا ہے۔", "登录 Windows 时 {0} 不会自动启动，因此计划只在它打开时才会运行。可在该程序的设置中启用自动启动。")
        Add("мин",
            "min", "хв", "Min.", "min",
            "min", "min", "min", "دقيقة",
            "मिनट", "মিনিট", "منٹ", "分钟")
        Add("Младше",
            "Younger than", "Новіші за", "Jünger als", "Più recente di",
            "Más reciente que", "Plus récent que", "Mais recente que", "أحدث من",
            "इससे नई", "এর চেয়ে নতুন", "اس سے نئی", "不足")
        Add("на диске не хватило места: {0}",
            "there was not enough space on the disk: {0}", "на диску не вистачило місця: {0}", "auf dem Datenträger war nicht genügend Speicherplatz vorhanden: {0}", "spazio insufficiente sul disco: {0}",
            "no había espacio suficiente en el disco: {0}", "espace insuffisant sur le disque : {0}", "não havia espaço suficiente no disco: {0}", "لم تتوفر مساحة كافية على القرص: {0}",
            "डिस्क पर पर्याप्त जगह नहीं थी: {0}", "ডিস্কে পর্যাপ্ত জায়গা ছিল না: {0}", "ڈسک پر کافی جگہ نہیں تھی: {0}", "磁盘空间不足：{0}")
        Add("на сетевом диске Корзины нет",
            "a network drive has no Recycle Bin", "на мережевому диску немає Кошика", "ein Netzlaufwerk hat keinen Papierkorb", "un'unità di rete non ha il Cestino",
            "una unidad de red no tiene Papelera de reciclaje", "un lecteur réseau n'a pas de Corbeille", "uma unidade de rede não tem Lixeira", "لا توجد سلة محذوفات على قرص الشبكة",
            "नेटवर्क ड्राइव पर रीसायकल बिन नहीं होता", "নেটওয়ার্ক ড্রাইভে রিসাইকেল বিন নেই", "نیٹ ورک ڈرائیو پر ری سائیکل بن نہیں ہوتا", "网络驱动器没有回收站")
        Add("на съёмном носителе Корзины нет",
            "a removable drive has no Recycle Bin", "на знімному носії немає Кошика", "ein Wechseldatenträger hat keinen Papierkorb", "un'unità rimovibile non ha il Cestino",
            "una unidad extraíble no tiene Papelera de reciclaje", "un support amovible n'a pas de Corbeille", "uma unidade removível não tem Lixeira", "لا توجد سلة محذوفات على الوسائط القابلة للإزالة",
            "रिमूवेबल ड्राइव पर रीसायकल बिन नहीं होता", "রিমুভেবল ড্রাইভে রিসাইকেল বিন নেই", "ریموویبل ڈرائیو پر ری سائیکل بن نہیں ہوتا", "可移动驱动器没有回收站")
        Add("Назначение",
            "Destination", "Призначення", "Ziel", "Destinazione",
            "Destino", "Destination", "Destino", "الوجهة",
            "गंतव्य", "গন্তব্য", "منزل", "目标")
        Add("Назначение должно быть полным путём: диск:\папка или \\сервер\ресурс\папка.",
            "The destination must be a full path: drive:\folder or \\server\share\folder.", "Призначення має бути повним шляхом: диск:\папка або \\сервер\ресурс\папка.", "Das Ziel muss ein vollständiger Pfad sein: Laufwerk:\Ordner oder \\Server\Freigabe\Ordner.", "La destinazione deve essere un percorso completo: unità:\cartella o \\server\condivisione\cartella.",
            "El destino debe ser una ruta completa: unidad:\carpeta o \\servidor\recurso compartido\carpeta.", "La destination doit être un chemin complet : lecteur:\dossier ou \\serveur\partage\dossier.", "O destino deve ser um caminho completo: unidade:\pasta ou \\servidor\compartilhamento\pasta.", "يجب أن تكون الوجهة مسارًا كاملًا: القرص:\المجلد أو \\الخادم\المشاركة\المجلد.",
            "गंतव्य पूरा पथ होना चाहिए: ड्राइव:\फ़ोल्डर या \\सर्वर\शेयर\फ़ोल्डर.", "গন্তব্য অবশ্যই পূর্ণ পাথ হতে হবে: ড্রাইভ:\ফোল্ডার বা \\সার্ভার\শেয়ার\ফোল্ডার।", "منزل مکمل راستہ ہونا چاہیے: ڈرائیو:\فولڈر یا \\سرور\شیئر\فولڈر۔", "目标必须是完整路径：驱动器:\文件夹 或 \\服务器\共享\文件夹。")
        Add("Начало в",
            "Start at", "Початок о", "Beginn um", "Inizio alle",
            "Inicio a las", "Début à", "Início às", "البدء في",
            "शुरू होने का समय", "শুরুর সময়", "آغاز کا وقت", "开始时间")
        Add("Не запущена: определение не прошло проверку",
            "Not started: the definition did not pass the check", "Не запущена: визначення не пройшло перевірку", "Nicht gestartet: Die Definition hat die Prüfung nicht bestanden", "Non avviata: la definizione non ha superato la verifica",
            "No iniciada: la definición no superó la verificación", "Non démarrée : la définition n'a pas passé la vérification", "Não iniciada: a definição não passou na verificação", "لم تبدأ: لم يجتز التعريف التحقق",
            "शुरू नहीं हुआ: परिभाषा जाँच में विफल रही", "চালু হয়নি: সংজ্ঞা যাচাইয়ে উত্তীর্ণ হয়নি", "شروع نہیں ہوا: تعریف جانچ میں کامیاب نہیں ہوئی", "未启动：定义未通过检查")
        Add("Не запущено: {0}",
            "Not started: {0}", "Не запущено: {0}", "Nicht gestartet: {0}", "Non avviato: {0}",
            "No iniciado: {0}", "Non démarré : {0}", "Não iniciado: {0}", "لم يبدأ التشغيل: {0}",
            "शुरू नहीं हुआ: {0}", "চালু হয়নি: {0}", "شروع نہیں ہوا: {0}", "未启动：{0}")
        Add("не удалось обработать: {0}",
            "could not process: {0}", "не вдалося обробити: {0}", "konnte nicht verarbeitet werden: {0}", "impossibile elaborare: {0}",
            "no se pudo procesar: {0}", "impossible de traiter : {0}", "não foi possível processar: {0}", "تعذرت المعالجة: {0}",
            "संसाधित नहीं किया जा सका: {0}", "প্রক্রিয়া করা যায়নি: {0}", "پروسیس نہیں کیا جا سکا: {0}", "无法处理：{0}")
        Add("не хватило памяти: {0}",
            "not enough memory: {0}", "не вистачило пам'яті: {0}", "nicht genügend Arbeitsspeicher: {0}", "memoria insufficiente: {0}",
            "memoria insuficiente: {0}", "mémoire insuffisante : {0}", "memória insuficiente: {0}", "الذاكرة غير كافية: {0}",
            "पर्याप्त मेमोरी नहीं थी: {0}", "পর্যাপ্ত মেমরি ছিল না: {0}", "کافی میموری نہیں تھی: {0}", "内存不足：{0}")
        Add("недопустимое имя или путь: {0}",
            "invalid name or path: {0}", "недопустиме ім'я або шлях: {0}", "ungültiger Name oder Pfad: {0}", "nome o percorso non validi: {0}",
            "nombre o ruta no válidos: {0}", "nom ou chemin non valide : {0}", "nome ou caminho inválido: {0}", "اسم أو مسار غير صالح: {0}",
            "अमान्य नाम या पथ: {0}", "অবৈধ নাম বা পাথ: {0}", "غلط نام یا راستہ: {0}", "名称或路径无效：{0}")
        Add("Нет включённых операций.",
            "No operations are enabled.", "Немає увімкнених операцій.", "Keine Vorgänge aktiviert.", "Nessuna operazione abilitata.",
            "No hay operaciones habilitadas.", "Aucune opération n'est activée.", "Nenhuma operação está ativada.", "لا توجد عمليات مفعّلة.",
            "कोई ऑपरेशन चालू नहीं है.", "কোনো অপারেশন চালু নেই।", "کوئی آپریشن فعال نہیں ہے۔", "没有已启用的操作。")
        Add("нет доступа к исходной папке: {0}",
            "no access to the source folder: {0}", "немає доступу до вихідної папки: {0}", "kein Zugriff auf den Quellordner: {0}", "nessun accesso alla cartella di origine: {0}",
            "sin acceso a la carpeta de origen: {0}", "pas d'accès au dossier source : {0}", "sem acesso à pasta de origem: {0}", "لا يوجد وصول إلى المجلد المصدر: {0}",
            "स्रोत फ़ोल्डर तक पहुँच नहीं है: {0}", "উৎস ফোল্ডারে অ্যাক্সেস নেই: {0}", "ماخذ فولڈر تک رسائی نہیں ہے: {0}", "无法访问来源文件夹：{0}")
        Add("нет доступа к папке назначения: {0}",
            "no access to the destination folder: {0}", "немає доступу до папки призначення: {0}", "kein Zugriff auf den Zielordner: {0}", "nessun accesso alla cartella di destinazione: {0}",
            "sin acceso a la carpeta de destino: {0}", "pas d'accès au dossier de destination : {0}", "sem acesso à pasta de destino: {0}", "لا يوجد وصول إلى مجلد الوجهة: {0}",
            "गंतव्य फ़ोल्डर तक पहुँच नहीं है: {0}", "গন্তব্য ফোল্ডারে অ্যাক্সেস নেই: {0}", "منزل فولڈر تک رسائی نہیں ہے: {0}", "无法访问目标文件夹：{0}")
        Add("нет доступа: {0}",
            "no access: {0}", "немає доступу: {0}", "kein Zugriff: {0}", "nessun accesso: {0}",
            "sin acceso: {0}", "pas d'accès : {0}", "sem acesso: {0}", "لا يوجد وصول: {0}",
            "पहुँच नहीं है: {0}", "অ্যাক্সেস নেই: {0}", "رسائی نہیں ہے: {0}", "无法访问：{0}")
        Add("Новые с прошлого запуска",
            "New since the last run", "Нові з минулого запуску", "Neu seit der letzten Ausführung", "Nuovi dall'ultima esecuzione",
            "Nuevos desde la última ejecución", "Nouveaux depuis la dernière exécution", "Novos desde a última execução", "الجديد منذ آخر تشغيل",
            "पिछले रन के बाद के नए", "শেষ রানের পর থেকে নতুন", "پچھلے رن کے بعد کی نئی", "自上次运行以来新增的")
        Add("Одна или несколько масок через «;», например *.jpg;IMG_??.png. Сравнивается имя файла.",
            "One or more masks separated by «;», for example *.jpg;IMG_??.png. The file name is compared.", "Одна або кілька масок через «;», наприклад *.jpg;IMG_??.png. Порівнюється ім'я файлу.", "Eine oder mehrere Masken, getrennt durch «;», zum Beispiel *.jpg;IMG_??.png. Verglichen wird der Dateiname.", "Una o più maschere separate da «;», ad esempio *.jpg;IMG_??.png. Viene confrontato il nome del file.",
            "Una o varias máscaras separadas por «;», por ejemplo *.jpg;IMG_??.png. Se compara el nombre del archivo.", "Un ou plusieurs masques séparés par « ; », par exemple *.jpg;IMG_??.png. Le nom du fichier est comparé.", "Uma ou mais máscaras separadas por «;», por exemplo *.jpg;IMG_??.png. O nome do arquivo é comparado.", "نمط واحد أو أكثر مفصولة بـ «;»، مثل *.jpg;IMG_??.png. تتم مقارنة اسم الملف.",
            "एक या अधिक मास्क, «;» से अलग किए हुए, उदाहरण के लिए *.jpg;IMG_??.png. फ़ाइल के नाम से मिलान किया जाता है.", "«;» দিয়ে আলাদা করা এক বা একাধিক মাস্ক, যেমন *.jpg;IMG_??.png। ফাইলের নামের সঙ্গে মেলানো হয়।", "«;» سے الگ کیے گئے ایک یا زیادہ ماسک، مثلاً *.jpg;IMG_??.png۔ فائل کے نام سے موازنہ کیا جاتا ہے۔", "一个或多个通配符，用「;」分隔，例如 *.jpg;IMG_??.png。比较的是文件名。")
        Add("Операции",
            "Operations", "Операції", "Vorgänge", "Operazioni",
            "Operaciones", "Opérations", "Operações", "العمليات",
            "ऑपरेशन", "অপারেশন", "آپریشنز", "操作")
        Add("Операций нет",
            "No operations", "Операцій немає", "Keine Vorgänge", "Nessuna operazione",
            "Sin operaciones", "Aucune opération", "Nenhuma operação", "لا توجد عمليات",
            "कोई ऑपरेशन नहीं", "কোনো অপারেশন নেই", "کوئی آپریشن نہیں", "无操作")
        Add("Операций: {0}",
            "Operations: {0}", "Операцій: {0}", "Vorgänge: {0}", "Operazioni: {0}",
            "Operaciones: {0}", "Opérations : {0}", "Operações: {0}", "العمليات: {0}",
            "ऑपरेशन: {0}", "অপারেশন: {0}", "آپریشنز: {0}", "操作数：{0}")
        Add("Операция",
            "Operation", "Операція", "Vorgang", "Operazione",
            "Operación", "Opération", "Operação", "العملية",
            "ऑपरेशन", "অপারেশন", "آپریشن", "操作")
        Add("Операция по расписанию",
            "Scheduled operation", "Запланована операція", "Geplanter Vorgang", "Operazione pianificata",
            "Operación programada", "Opération planifiée", "Operação agendada", "عملية مجدولة",
            "शेड्यूल किया गया ऑपरेशन", "সময়সূচিবদ্ধ অপারেশন", "شیڈول شدہ آپریشن", "计划操作")
        Add("определение не прошло проверку",
            "the definition did not pass the check", "визначення не пройшло перевірку", "die Definition hat die Prüfung nicht bestanden", "la definizione non ha superato la verifica",
            "la definición no superó la verificación", "la définition n'a pas passé la vérification", "a definição não passou na verificação", "لم يجتز التعريف التحقق",
            "परिभाषा जाँच में विफल रही", "সংজ্ঞা যাচাইয়ে উত্তীর্ণ হয়নি", "تعریف جانچ میں کامیاب نہیں ہوئی", "定义未通过检查")
        Add("Определение не прошло проверку.",
            "The definition did not pass the check.", "Визначення не пройшло перевірку.", "Die Definition hat die Prüfung nicht bestanden.", "La definizione non ha superato la verifica.",
            "La definición no superó la verificación.", "La définition n'a pas passé la vérification.", "A definição não passou na verificação.", "لم يجتز التعريف التحقق.",
            "परिभाषा जाँच में विफल रही.", "সংজ্ঞা যাচাইয়ে উত্তীর্ণ হয়নি।", "تعریف جانچ میں کامیاب نہیں ہوئی۔", "定义未通过检查。")
        Add("определение не читается этой версией программы {0}",
            "the definition cannot be read by this version of {0}", "визначення не читається цією версією програми {0}", "die Definition kann von dieser Version von {0} nicht gelesen werden", "la definizione non può essere letta da questa versione di {0}", "esta versión de {0} no puede leer la definición", "la définition n'est pas lisible par cette version de {0}", "a definição não pode ser lida por esta versão do programa {0}", "لا يمكن لهذا الإصدار من {0} قراءة التعريف", "{0} का यह संस्करण परिभाषा को पढ़ नहीं सकता", "{0}-এর এই সংস্করণ সংজ্ঞাটি পড়তে পারে না", "{0} کا یہ ورژن تعریف کو پڑھ نہیں سکتا", "此版本的 {0} 无法读取该定义")
        Add("Оставить обе копии",
            "Keep both copies", "Залишити обидві копії", "Beide Kopien behalten", "Mantieni entrambe le copie",
            "Conservar ambas copias", "Conserver les deux copies", "Manter ambas as cópias", "الاحتفاظ بالنسختين",
            "दोनों कॉपी रखें", "দুটি কপিই রাখুন", "دونوں کاپیاں رکھیں", "保留两个副本")
        Add("Остановлена: {0}",
            "Stopped: {0}", "Зупинена: {0}", "Angehalten: {0}", "Fermata: {0}",
            "Detenida: {0}", "Arrêtée : {0}", "Parada: {0}", "متوقفة: {0}",
            "रोका गया: {0}", "থামানো হয়েছে: {0}", "روک دیا گیا: {0}", "已停止：{0}")
        Add("Остановлено: {0}",
            "Stopped: {0}", "Зупинено: {0}", "Angehalten: {0}", "Fermato: {0}",
            "Detenido: {0}", "Arrêté : {0}", "Parado: {0}", "تم الإيقاف: {0}",
            "रोका गया: {0}", "থামানো হয়েছে: {0}", "روک دیا گیا: {0}", "已停止：{0}")
        Add("Отклонено: эта операция уже выполняется или ждёт очереди",
            "Refused: this operation is already running or waiting in the queue", "Відхилено: ця операція вже виконується або чекає черги", "Abgelehnt: Dieser Vorgang wird bereits ausgeführt oder wartet in der Warteschlange", "Rifiutato: questa operazione è già in esecuzione o in coda",
            "Rechazado: esta operación ya se está ejecutando o está en cola", "Refusé : cette opération est déjà en cours d'exécution ou en attente", "Recusado: esta operação já está em execução ou aguardando a vez", "تم الرفض: هذه العملية قيد التنفيذ بالفعل أو في انتظار دورها",
            "अस्वीकृत: यह ऑपरेशन पहले से चल रहा है या कतार में प्रतीक्षा कर रहा है", "প্রত্যাখ্যাত: এই অপারেশন ইতিমধ্যে চলছে বা সারিতে অপেক্ষা করছে", "مسترد: یہ آپریشن پہلے سے چل رہا ہے یا قطار میں انتظار کر رہا ہے", "已拒绝：此操作已在运行或正在排队等待")
        Add("Открыть в отдельном окне..",
            "Open in a separate window..", "Відкрити в окремому вікні..", "In einem eigenen Fenster öffnen..", "Apri in una finestra separata..",
            "Abrir en una ventana independiente..", "Ouvrir dans une fenêtre séparée..", "Abrir em uma janela separada..", "افتح في نافذة منفصلة..",
            "अलग विंडो में खोलें..", "আলাদা উইন্ডোতে খুলুন..", "الگ ونڈو میں کھولیں..", "在独立窗口中打开..")
        Add("Открыть настройку автозапуска",
            "Open the autostart setting", "Відкрити налаштування автозапуску", "Autostart-Einstellung öffnen", "Apri l'impostazione di avvio automatico",
            "Abrir la configuración de inicio automático", "Ouvrir le paramètre de démarrage automatique", "Abrir a configuração de inicialização automática", "فتح إعداد التشغيل التلقائي",
            "ऑटोस्टार्ट सेटिंग खोलें", "অটোস্টার্ট সেটিং খুলুন", "آٹو اسٹارٹ کی ترتیب کھولیں", "打开自动启动设置")
        Add("Очистить журнал",
            "Clear history", "Очистити журнал", "Verlauf löschen", "Cancella cronologia",
            "Borrar historial", "Effacer l'historique", "Limpar histórico", "مسح السجل",
            "इतिहास साफ़ करें", "ইতিহাস মুছে ফেলুন", "ہسٹری صاف کریں", "清除历史记录")
        Add("Очистить журнал операций по расписанию?",
            "Clear the history of scheduled operations?",
            "Очистити журнал запланованих операцій?",
            "Den Verlauf der geplanten Vorgänge löschen?",
            "Cancellare la cronologia delle operazioni pianificate?",
            "¿Borrar el historial de operaciones programadas?",
            "Effacer l'historique des opérations planifiées ?",
            "Limpar o histórico das operações agendadas?",
            "هل تريد مسح سجل العمليات المجدولة؟",
            "शेड्यूल किए गए ऑपरेशनों का इतिहास साफ़ करें?",
            "সময়সূচিবদ্ধ অপারেশনের ইতিহাস মুছে ফেলবেন?",
            "شیڈول شدہ آپریشنز کی ہسٹری صاف کریں؟",
            "要清除计划操作的历史记录吗？")
        Add("Сами операции и их расписание не изменятся.",
            "The operations and their schedules do not change.",
            "Самі операції та їхній розклад не зміняться.",
            "Die Vorgänge selbst und ihr Zeitplan bleiben unverändert.",
            "Le operazioni e la loro pianificazione non cambieranno.",
            "Las operaciones y su programación no cambiarán.",
            "Les opérations elles-mêmes et leur planification ne changent pas.",
            "As próprias operações e seus agendamentos não serão alterados.",
            "لن تتغير العمليات نفسها ولا جدولها الزمني.",
            "ऑपरेशन और उनके शेड्यूल नहीं बदलेंगे.",
            "অপারেশন ও তাদের সময়সূচি অপরিবর্তিত থাকবে।",
            "آپریشنز اور ان کے شیڈول تبدیل نہیں ہوں گے۔",
            "操作及其计划不会改变。")
        Add("Папка внутри ресурса",
            "Folder inside the resource", "Папка всередині ресурсу", "Ordner innerhalb der Ressource", "Cartella all'interno della risorsa",
            "Carpeta dentro del recurso", "Dossier dans la ressource", "Pasta dentro do recurso", "مجلد داخل المورد",
            "संसाधन के अंदर का फ़ोल्डर", "রিসোর্সের ভেতরের ফোল্ডার", "وسیلے کے اندر کا فولڈر", "资源内的文件夹")
        Add("Папка должна лежать внутри корня ресурса: {0}",
            "The folder must be inside the root of the resource: {0}", "Папка має розташовуватися всередині кореня ресурсу: {0}", "Der Ordner muss innerhalb des Stammverzeichnisses der Ressource liegen: {0}", "La cartella deve trovarsi all'interno della radice della risorsa: {0}",
            "La carpeta debe estar dentro de la raíz del recurso: {0}", "Le dossier doit se trouver à l'intérieur de la racine de la ressource : {0}", "A pasta deve estar dentro da raiz do recurso: {0}", "يجب أن يكون المجلد داخل جذر المورد: {0}",
            "फ़ोल्डर संसाधन के रूट के अंदर होना चाहिए: {0}", "ফোল্ডারটি রিসোর্সের রুটের ভেতরে থাকতে হবে: {0}", "فولڈر کو وسیلے کے روٹ کے اندر ہونا چاہیے: {0}", "文件夹必须位于该资源的根目录内：{0}")
        Add("папка назначения недоступна: {0}",
            "the destination folder is not available: {0}", "папка призначення недоступна: {0}", "der Zielordner ist nicht verfügbar: {0}", "la cartella di destinazione non è disponibile: {0}",
            "la carpeta de destino no está disponible: {0}", "le dossier de destination n'est pas disponible : {0}", "a pasta de destino não está disponível: {0}", "مجلد الوجهة غير متاح: {0}",
            "गंतव्य फ़ोल्डर उपलब्ध नहीं है: {0}", "গন্তব্য ফোল্ডার পাওয়া যাচ্ছে না: {0}", "منزل فولڈر دستیاب نہیں ہے: {0}", "目标文件夹不可用：{0}")
        Add("Папка назначения совпадает с источником или лежит внутри него.",
            "The destination is the source folder or lies inside it.", "Папка призначення збігається з джерелом або розташована всередині нього.", "Der Zielordner ist mit der Quelle identisch oder liegt darin.", "La cartella di destinazione coincide con l'origine o si trova al suo interno.",
            "La carpeta de destino coincide con el origen o está dentro de él.", "Le dossier de destination est le dossier source ou se trouve à l'intérieur.", "A pasta de destino é a pasta de origem ou está dentro dela.", "مجلد الوجهة هو المجلد المصدر نفسه أو يقع داخله.",
            "गंतव्य वही फ़ोल्डर है जो स्रोत है, या उसके अंदर स्थित है.", "গন্তব্য উৎস ফোল্ডারের সমান বা তার ভেতরে অবস্থিত।", "منزل وہی فولڈر ہے جو ماخذ ہے، یا اس کے اندر واقع ہے۔", "目标文件夹与来源文件夹相同，或位于其内部。")
        Add("Папка недоступна: {0}",
            "The folder is not available: {0}", "Папка недоступна: {0}", "Der Ordner ist nicht verfügbar: {0}", "La cartella non è disponibile: {0}",
            "La carpeta no está disponible: {0}", "Le dossier n'est pas disponible : {0}", "A pasta não está disponível: {0}", "المجلد غير متاح: {0}",
            "फ़ोल्डर उपलब्ध नहीं है: {0}", "ফোল্ডার পাওয়া যাচ্ছে না: {0}", "فولڈر دستیاب نہیں ہے: {0}", "文件夹不可用：{0}")
        Add("Пароль и ключ сервера берутся из списка ресурсов просмотрщика. Если пароль не сохранён или ключ не подтверждён, операция остановится - без вопросов.",
            "The password and the server key come from the viewer's resource list. If no password is stored or the key is not confirmed, the operation stops - without asking.", "Пароль і ключ сервера беруться зі списку ресурсів переглядача. Якщо пароль не збережено або ключ не підтверджено, операція зупиниться - без запитань.", "Passwort und Serverschlüssel stammen aus der Ressourcenliste des Viewers. Ist kein Passwort gespeichert oder der Schlüssel nicht bestätigt, wird der Vorgang angehalten - ohne Rückfrage.", "La password e la chiave del server provengono dall'elenco delle risorse del visualizzatore. Se la password non è salvata o la chiave non è confermata, l'operazione si ferma - senza fare domande.",
            "La contraseña y la clave del servidor se toman de la lista de recursos del visor. Si no hay una contraseña guardada o la clave no está confirmada, la operación se detiene - sin preguntar.", "Le mot de passe et la clé du serveur proviennent de la liste des ressources de la visionneuse. Si le mot de passe n'est pas enregistré ou si la clé n'est pas confirmée, l'opération s'arrête - sans poser de questions.", "A senha e a chave do servidor vêm da lista de recursos do visualizador. Se a senha não estiver salva ou a chave não estiver confirmada, a operação é interrompida - sem perguntas.", "تُؤخذ كلمة المرور ومفتاح الخادم من قائمة موارد العارض. إذا لم تكن كلمة المرور محفوظة أو لم يتم تأكيد المفتاح، تتوقف العملية - دون أي أسئلة.",
            "पासवर्ड और सर्वर की कुंजी व्यूअर की संसाधन सूची से ली जाती हैं. यदि पासवर्ड सहेजा नहीं गया है या कुंजी की पुष्टि नहीं हुई है, तो ऑपरेशन रुक जाएगा - बिना कोई प्रश्न पूछे.", "পাসওয়ার্ড ও সার্ভারের কী ভিউয়ারের রিসোর্স তালিকা থেকে নেওয়া হয়। পাসওয়ার্ড সংরক্ষিত না থাকলে বা কী নিশ্চিত না হলে অপারেশন থেমে যাবে - কোনো প্রশ্ন ছাড়াই।", "پاس ورڈ اور سرور کی کلید ویور کی وسائل کی فہرست سے لی جاتی ہے۔ اگر پاس ورڈ محفوظ نہ ہو یا کلید کی تصدیق نہ ہوئی ہو تو آپریشن رک جائے گا - بغیر کوئی سوال پوچھے۔", "密码和服务器密钥取自查看器的资源列表。如果未保存密码或密钥未确认，操作将停止 - 不会进行任何询问。")
        Add("Перезаписать",
            "Overwrite", "Перезаписати", "Überschreiben", "Sovrascrivi",
            "Sobrescribir", "Remplacer", "Substituir", "استبدال",
            "अधिलेखित करें", "ওভাররাইট করুন", "اوور رائٹ کریں", "覆盖")
        Add("Перенос",
            "Move", "Переміщення", "Verschieben", "Sposta",
            "Mover", "Déplacer", "Mover", "نقل",
            "स्थानांतरित करना", "সরানো", "منتقل کرنا", "移动")
        Add("По расписанию",
            "On schedule", "За розкладом", "Nach Zeitplan", "Su pianificazione",
            "Según programación", "Selon la planification", "Conforme o agendamento", "حسب الجدول الزمني",
            "शेड्यूल के अनुसार", "সময়সূচি অনুযায়ী", "شیڈول کے مطابق", "按计划")
        Add("Повторять каждые",
            "Repeat every", "Повторювати кожні", "Wiederholen alle", "Ripeti ogni",
            "Repetir cada", "Répéter toutes les", "Repetir a cada", "التكرار كل",
            "दोहराने का अंतराल", "পুনরাবৃত্তির বিরতি", "دہرانے کا وقفہ", "重复间隔")
        Add("Показаны первые {0}.",
            "The first {0} are shown.", "Показано перші {0}.", "Die ersten {0} werden angezeigt.", "Vengono mostrati i primi {0}.",
            "Se muestran los primeros {0}.", "Les {0} premiers sont affichés.", "Os primeiros {0} são exibidos.", "يتم عرض أول {0}.",
            "पहले {0} दिखाए गए हैं.", "প্রথম {0}টি দেখানো হয়েছে।", "پہلے {0} دکھائے گئے ہیں۔", "已显示前 {0} 项。")
        Add("Показывает список без каких-либо изменений. Запуск не требует просмотра.",
            "Shows a list without changing anything. A run does not need a preview.", "Показує список без жодних змін. Запуск не потребує попереднього перегляду.", "Zeigt eine Liste an, ohne etwas zu ändern. Eine Ausführung erfordert keine Vorschau.", "Mostra un elenco senza modificare nulla. Un'esecuzione non richiede l'anteprima.",
            "Muestra una lista sin cambiar nada. Una ejecución no requiere vista previa.", "Affiche une liste sans rien modifier. Une exécution n'a pas besoin d'un aperçu.", "Mostra uma lista sem alterar nada. Uma execução não precisa de uma visualização prévia.", "يعرض قائمة دون تغيير أي شيء. لا يحتاج التشغيل إلى معاينة.",
            "बिना कोई बदलाव किए सूची दिखाता है. रन के लिए पूर्वावलोकन आवश्यक नहीं है.", "কিছু পরিবর্তন না করে একটি তালিকা দেখায়। রান করার জন্য প্রিভিউ লাগে না।", "کوئی تبدیلی کیے بغیر فہرست دکھاتا ہے۔ رن کے لیے پیش نظارہ ضروری نہیں۔", "只显示列表，不做任何更改。运行前不需要预览。")
        Add("Последний запуск",
            "Last run", "Останній запуск", "Letzte Ausführung", "Ultima esecuzione",
            "Última ejecución", "Dernière exécution", "Última execução", "آخر تشغيل",
            "पिछला रन", "শেষ রান", "پچھلا رن", "上次运行")
        Add("Последний запуск не удался. Откройте журнал, чтобы увидеть подробности.",
            "The last run failed. Open the history for details.", "Останній запуск не вдався. Відкрийте журнал, щоб побачити подробиці.", "Die letzte Ausführung ist fehlgeschlagen. Öffnen Sie den Verlauf, um Details zu sehen.", "L'ultima esecuzione non è riuscita. Apri la cronologia per vedere i dettagli.",
            "La última ejecución falló. Abra el historial para ver los detalles.", "La dernière exécution a échoué. Ouvrez l'historique pour voir les détails.", "A última execução falhou. Abra o histórico para ver os detalhes.", "فشل آخر تشغيل. افتح السجل لعرض التفاصيل.",
            "पिछला रन विफल रहा. विवरण देखने के लिए इतिहास खोलें.", "শেষ রান ব্যর্থ হয়েছে। বিস্তারিত দেখতে ইতিহাস খুলুন।", "پچھلا رن ناکام رہا۔ تفصیلات دیکھنے کے لیے ہسٹری کھولیں۔", "上次运行失败。请打开历史记录查看详情。")
        Add("Прервана",
            "Interrupted", "Перервана", "Unterbrochen", "Interrotta",
            "Interrumpida", "Interrompue", "Interrompida", "تمت مقاطعتها",
            "बाधित", "বাধাপ্রাপ্ত", "منقطع", "已中断")
        Add("Прервано",
            "Interrupted", "Перервано", "Unterbrochen", "Interrotto",
            "Interrumpido", "Interrompu", "Interrompido", "تمت المقاطعة",
            "बाधित", "বাধাপ্রাপ্ত", "منقطع", "已中断")
        Add("Приостановить все",
            "Pause all", "Призупинити всі", "Alle pausieren", "Sospendi tutte",
            "Pausar todas", "Tout suspendre", "Pausar tudo", "إيقاف الكل مؤقتًا",
            "सभी को विराम दें", "সবগুলোতে বিরতি দিন", "سب کو موقوف کریں", "全部暂停")
        Add("Приостановить расписание",
            "Pause the schedule", "Призупинити розклад", "Zeitplan pausieren", "Sospendi la pianificazione",
            "Pausar la programación", "Suspendre la planification", "Pausar o agendamento", "إيقاف الجدول الزمني مؤقتًا",
            "शेड्यूल को विराम दें", "সময়সূচিতে বিরতি দিন", "شیڈول کو موقوف کریں", "暂停计划")
        Add("Пропустить",
            "Skip", "Пропустити", "Überspringen", "Salta",
            "Omitir", "Ignorer", "Ignorar", "تخطي",
            "छोड़ें", "বাদ দিন", "چھوڑ دیں", "跳过")
        Add("Пропущенные запуски",
            "Missed runs", "Пропущені запуски", "Verpasste Ausführungen", "Esecuzioni mancate",
            "Ejecuciones perdidas", "Exécutions manquées", "Execuções perdidas", "عمليات التشغيل الفائتة",
            "छूटे हुए रन", "বাদ পড়া রান", "چھوٹے ہوئے رن", "错过的运行")
        Add("Пропущено: время запуска ({0}) прошло, пока программа {1} была закрыта",
            "Skipped: the run time ({0}) passed while {1} was closed", "Пропущено: час запуску ({0}) минув, поки програму {1} було закрито", "Übersprungen: Die Ausführungszeit ({0}) ist verstrichen, während {1} geschlossen war", "Saltato: l'ora di esecuzione ({0}) è trascorsa mentre il programma {1} era chiuso", "Omitido: la hora de ejecución ({0}) pasó mientras el programa {1} estaba cerrado", "Ignoré : l'heure d'exécution ({0}) est passée pendant que le programme {1} était fermé", "Ignorado: o horário de execução ({0}) passou enquanto o programa {1} estava fechado", "تم التخطي: فات وقت التشغيل ({0}) أثناء إغلاق البرنامج {1}", "छोड़ा गया: रन का समय ({0}) तब बीत गया जब {1} बंद था", "বাদ দেওয়া হয়েছে: {1} বন্ধ থাকার সময় রানের সময় ({0}) পার হয়ে গেছে", "چھوڑ دیا گیا: رن کا وقت ({0}) اس دوران گزر گیا جب {1} بند تھا", "已跳过：运行时间（{0}）在 {1} 关闭期间已过")
        Add("Размер «меньше» должен быть больше размера «больше».",
            "The «smaller than» size must be greater than the «larger than» size.", "Розмір «менший за» має бути більшим за розмір «більший за».", "Die Größe «kleiner als» muss größer sein als die Größe «größer als».", "La dimensione «più piccolo di» deve essere maggiore della dimensione «più grande di».",
            "El tamaño «menor que» debe ser mayor que el tamaño «mayor que».", "La taille « inférieure à » doit être supérieure à la taille « supérieure à ».", "O tamanho «menor que» deve ser maior que o tamanho «maior que».", "يجب أن يكون الحجم «أصغر من» أكبر من الحجم «أكبر من».",
            "«इससे छोटा» की सीमा «इससे बड़ा» की सीमा से अधिक होनी चाहिए.", "«এর চেয়ে ছোট»-এর মান অবশ্যই «এর চেয়ে বড়»-র মানের চেয়ে বড় হতে হবে।", "«اس سے چھوٹا» کی قدر «اس سے بڑا» کی قدر سے زیادہ ہونی چاہیے۔", "「小于」的值必须大于「大于」的值。")
        Add("Размер больше",
            "Larger than", "Розмір більший за", "Größer als", "Più grande di",
            "Mayor que", "Taille supérieure à", "Tamanho maior que", "الحجم أكبر من",
            "इससे बड़ा", "এর চেয়ে বড়", "اس سے بڑا", "大于")
        Add("Размер меньше",
            "Smaller than", "Розмір менший за", "Kleiner als", "Più piccolo di",
            "Menor que", "Taille inférieure à", "Tamanho menor que", "الحجم أصغر من",
            "इससे छोटा", "এর চেয়ে ছোট", "اس سے چھوٹا", "小于")
        Add("Расписание",
            "Schedule", "Розклад", "Zeitplan", "Pianificazione",
            "Programación", "Planification", "Agendamento", "الجدول الزمني",
            "शेड्यूल", "সময়সূচি", "شیڈول", "计划")
        Add("Расписание выключено: операция выполняется только вручную.",
            "The schedule is off: the operation runs by hand only.", "Розклад вимкнено: операція виконується лише вручну.", "Der Zeitplan ist ausgeschaltet: Der Vorgang wird nur manuell ausgeführt.", "La pianificazione è disattivata: l'operazione viene eseguita solo manualmente.",
            "La programación está desactivada: la operación se ejecuta solo manualmente.", "La planification est désactivée : l'opération ne s'exécute que manuellement.", "O agendamento está desativado: a operação é executada apenas manualmente.", "الجدول الزمني معطّل: تُنفَّذ العملية يدويًا فقط.",
            "शेड्यूल बंद है: ऑपरेशन केवल मैन्युअल रूप से चलता है.", "সময়সূচি বন্ধ: অপারেশন শুধু হাতে চালানো যায়।", "شیڈول بند ہے: آپریشن صرف دستی طور پر چلتا ہے۔", "计划已关闭：该操作只能手动运行。")
        Add("Расписание приостановлено: сначала возобновите его.",
            "The schedule is paused: resume it first.", "Розклад призупинено: спершу відновіть його.", "Der Zeitplan ist pausiert: Setzen Sie ihn zuerst fort.", "La pianificazione è sospesa: riprendila prima.",
            "La programación está en pausa: reanúdela primero.", "La planification est suspendue : reprenez-la d'abord.", "O agendamento está pausado: retome-o primeiro.", "الجدول الزمني متوقف مؤقتًا: استأنفه أولًا.",
            "शेड्यूल को विराम दिया गया है: पहले उसे फिर शुरू करें.", "সময়সূচিতে বিরতি দেওয়া হয়েছে: আগে এটি পুনরায় শুরু করুন।", "شیڈول موقوف ہے: پہلے اسے دوبارہ شروع کریں۔", "计划已暂停：请先恢复。")
        Add("Расписание приостановлено.",
            "The schedule is paused.", "Розклад призупинено.", "Der Zeitplan ist pausiert.", "La pianificazione è sospesa.",
            "La programación está en pausa.", "La planification est suspendue.", "O agendamento está pausado.", "الجدول الزمني متوقف مؤقتًا.",
            "शेड्यूल को विराम दिया गया है.", "সময়সূচিতে বিরতি দেওয়া হয়েছে।", "شیڈول موقوف ہے۔", "计划已暂停。")
        Add("Результат",
            "Result", "Результат", "Ergebnis", "Risultato",
            "Resultado", "Résultat", "Resultado", "النتيجة",
            "परिणाम", "ফলাফল", "نتیجہ", "结果")
        Add("Ресурс",
            "Resource", "Ресурс", "Ressource", "Risorsa",
            "Recurso", "Ressource", "Recurso", "المورد",
            "संसाधन", "রিসোর্স", "وسیلہ", "资源")
        Add("Ресурс не найден в списке ресурсов.",
            "The resource is not in the resource list.", "Ресурс не знайдено в списку ресурсів.", "Die Ressource ist nicht in der Ressourcenliste vorhanden.", "La risorsa non è presente nell'elenco delle risorse.",
            "El recurso no está en la lista de recursos.", "La ressource est introuvable dans la liste des ressources.", "O recurso não foi encontrado na lista de recursos.", "لم يتم العثور على المورد في قائمة الموارد.",
            "संसाधन, संसाधन सूची में नहीं मिला.", "রিসোর্সটি রিসোর্স তালিকায় পাওয়া যায়নি।", "وسیلہ وسائل کی فہرست میں نہیں ملا۔", "在资源列表中找不到该资源。")
        Add("Ресурс только для чтения: перенос и удаление в нём недоступны.",
            "The resource is read-only: moving and deleting in it are not available.", "Ресурс лише для читання: переміщення та видалення в ньому недоступні.", "Die Ressource ist schreibgeschützt: Verschieben und Löschen sind darin nicht verfügbar.", "La risorsa è di sola lettura: spostamento ed eliminazione non sono disponibili.",
            "El recurso es de solo lectura: mover y eliminar no están disponibles en él.", "La ressource est en lecture seule : le déplacement et la suppression n'y sont pas disponibles.", "O recurso é somente leitura: mover e excluir nele não estão disponíveis.", "المورد للقراءة فقط: النقل والحذف غير متاحين فيه.",
            "संसाधन केवल पढ़ने के लिए है: इसमें स्थानांतरण और हटाना उपलब्ध नहीं है.", "রিসোর্সটি শুধু পড়ার জন্য: এতে সরানো ও মুছে ফেলা যাবে না।", "وسیلہ صرف پڑھنے کے لیے ہے: اس میں منتقلی اور حذف دستیاب نہیں۔", "该资源为只读：无法在其中移动和删除。")
        Add("ресурс удалён из списка ресурсов: {0}",
            "the resource was removed from the resource list: {0}", "ресурс видалено зі списку ресурсів: {0}", "die Ressource wurde aus der Ressourcenliste entfernt: {0}", "la risorsa è stata rimossa dall'elenco delle risorse: {0}",
            "el recurso se eliminó de la lista de recursos: {0}", "la ressource a été supprimée de la liste des ressources : {0}", "o recurso foi removido da lista de recursos: {0}", "تمت إزالة المورد من قائمة الموارد: {0}",
            "संसाधन को संसाधन सूची से हटा दिया गया: {0}", "রিসোর্সটি রিসোর্স তালিকা থেকে সরিয়ে ফেলা হয়েছে: {0}", "وسیلہ وسائل کی فہرست سے ہٹا دیا گیا: {0}", "资源已从资源列表中移除：{0}")
        Add("Сетевой ресурс..",
            "Network resource..", "Мережевий ресурс..", "Netzwerkressource..", "Risorsa di rete..",
            "Recurso de red..", "Ressource réseau..", "Recurso de rede..", "مورد الشبكة..",
            "नेटवर्क संसाधन..", "নেটওয়ার্ক রিসোর্স..", "نیٹ ورک وسیلہ..", "网络资源..")
        Add("С опозданием",
            "Late", "Із запізненням", "Verspätet", "In ritardo",
            "Con retraso", "En retard", "Com atraso", "متأخرة",
            "देरी से", "দেরিতে", "تاخیر سے", "延迟")
        Add("С ошибками: {0}; выполнено: {1}",
            "With errors: {0}; completed: {1}", "З помилками: {0}; виконано: {1}", "Mit Fehlern: {0}; abgeschlossen: {1}", "Con errori: {0}; completati: {1}",
            "Con errores: {0}; completado: {1}", "Avec des erreurs : {0} ; terminé : {1}", "Com erros: {0}; concluído: {1}", "مع أخطاء: {0}؛ اكتمل: {1}",
            "त्रुटियों के साथ: {0}; पूरा हुआ: {1}", "ত্রুটিসহ: {0}; সম্পন্ন: {1}", "غلطیوں کے ساتھ: {0}؛ مکمل: {1}", "有错误：{0}；已完成：{1}")
        Add("связь с папкой прервалась: {0}",
            "the connection to the folder was lost: {0}", "зв'язок із папкою перервано: {0}", "die Verbindung zum Ordner wurde unterbrochen: {0}", "la connessione alla cartella è stata interrotta: {0}",
            "se perdió la conexión con la carpeta: {0}", "la connexion au dossier a été perdue : {0}", "a conexão com a pasta foi perdida: {0}", "انقطع الاتصال بالمجلد: {0}",
            "फ़ोल्डर से कनेक्शन टूट गया: {0}", "ফোল্ডারের সঙ্গে সংযোগ বিচ্ছিন্ন হয়েছে: {0}", "فولڈر سے کنکشن ٹوٹ گیا: {0}", "与文件夹的连接已中断：{0}")
        Add("Системные и программные папки нельзя использовать как источник: {0}",
            "System and program folders cannot be used as a source: {0}", "Системні папки та папки програм не можна використовувати як джерело: {0}", "Systemordner und Programmordner können nicht als Quelle verwendet werden: {0}", "Le cartelle di sistema e dei programmi non possono essere usate come origine: {0}",
            "Las carpetas del sistema y de programas no se pueden usar como origen: {0}", "Les dossiers système et de programmes ne peuvent pas servir de source : {0}", "Pastas do sistema e de programas não podem ser usadas como origem: {0}", "لا يمكن استخدام مجلدات النظام والبرامج كمصدر: {0}",
            "सिस्टम और प्रोग्राम फ़ोल्डर स्रोत के रूप में उपयोग नहीं किए जा सकते: {0}", "সিস্টেম ও প্রোগ্রাম ফোল্ডার উৎস হিসেবে ব্যবহার করা যায় না: {0}", "سسٹم اور پروگرام فولڈر ماخذ کے طور پر استعمال نہیں کیے جا سکتے: {0}", "系统文件夹和程序文件夹不能用作来源：{0}")
        Add("Системные и программные папки нельзя использовать как место назначения: {0}",
            "System and program folders cannot be used as a destination: {0}", "Системні папки та папки програм не можна використовувати як місце призначення: {0}", "Systemordner und Programmordner können nicht als Ziel verwendet werden: {0}", "Le cartelle di sistema e dei programmi non possono essere usate come destinazione: {0}",
            "Las carpetas del sistema y de programas no se pueden usar como destino: {0}", "Les dossiers système et de programmes ne peuvent pas servir de destination : {0}", "Pastas do sistema e de programas não podem ser usadas como destino: {0}", "لا يمكن استخدام مجلدات النظام والبرامج كوجهة: {0}",
            "सिस्टम और प्रोग्राम फ़ोल्डर गंतव्य के रूप में उपयोग नहीं किए जा सकते: {0}", "সিস্টেম ও প্রোগ্রাম ফোল্ডার গন্তব্য হিসেবে ব্যবহার করা যায় না: {0}", "سسٹم اور پروگرام فولڈر منزل کے طور پر استعمال نہیں کیے جا سکتے: {0}", "系统文件夹和程序文件夹不能用作目标：{0}")
        Add("скопирован, но исходный файл остался на месте: {0}",
            "copied, but the original file stayed in place: {0}", "скопійовано, але вихідний файл залишився на місці: {0}", "kopiert, aber die Originaldatei ist an ihrem Platz geblieben: {0}", "copiato, ma il file originale è rimasto al suo posto: {0}",
            "copiado, pero el archivo original se quedó en su sitio: {0}", "copié, mais le fichier d'origine est resté en place : {0}", "copiado, mas o arquivo original permaneceu no lugar: {0}", "تم النسخ لكن الملف الأصلي بقي في مكانه: {0}",
            "कॉपी हो गई, लेकिन मूल फ़ाइल अपनी जगह पर रही: {0}", "কপি হয়েছে, কিন্তু মূল ফাইলটি যথাস্থানে রয়ে গেছে: {0}", "کاپی ہو گئی، لیکن اصل فائل اپنی جگہ پر رہی: {0}", "已复制，但原文件仍保留在原处：{0}")
        Add("Следующий запуск",
            "Next run", "Наступний запуск", "Nächste Ausführung", "Prossima esecuzione",
            "Próxima ejecución", "Prochaine exécution", "Próxima execução", "التشغيل التالي",
            "अगला रन", "পরবর্তী রান", "اگلا رن", "下次运行")
        Add("Следующий запуск: {0} ({1})",
            "Next run: {0} ({1})", "Наступний запуск: {0} ({1})", "Nächste Ausführung: {0} ({1})", "Prossima esecuzione: {0} ({1})",
            "Próxima ejecución: {0} ({1})", "Prochaine exécution : {0} ({1})", "Próxima execução: {0} ({1})", "التشغيل التالي: {0} ({1})",
            "अगला रन: {0} ({1})", "পরবর্তী রান: {0} ({1})", "اگلا رن: {0} ({1})", "下次运行：{0}（{1}）")
        Add("Создать..",
            "New..", "Створити..", "Neu..", "Nuova..",
            "Nueva..", "Nouvelle..", "Nova..", "جديدة..",
            "नया..", "নতুন..", "نیا..", "新建..")
        Add("Сохранить",
            "Save", "Зберегти", "Speichern", "Salva",
            "Guardar", "Enregistrer", "Salvar", "حفظ",
            "सहेजें", "সংরক্ষণ করুন", "محفوظ کریں", "保存")
        Add("Старше",
            "Older than", "Старіші за", "Älter als", "Più vecchio di",
            "Más antiguo que", "Plus ancien que", "Mais antigo que", "أقدم من",
            "इससे पुरानी", "এর চেয়ে পুরনো", "اس سے پرانی", "超过")
        Add("Типы файлов",
            "File types", "Типи файлів", "Dateitypen", "Tipi di file",
            "Tipos de archivo", "Types de fichiers", "Tipos de arquivo", "أنواع الملفات",
            "फ़ाइल प्रकार", "ফাইলের ধরন", "فائل کی اقسام", "文件类型")
        Add("Удаление",
            "Delete", "Видалення", "Löschen", "Elimina",
            "Eliminar", "Supprimer", "Excluir", "حذف",
            "हटाना", "মুছে ফেলা", "حذف کرنا", "删除")
        Add("Удаление: {0}",
            "Delete: {0}", "Видалення: {0}", "Löschen: {0}", "Elimina: {0}",
            "Eliminar: {0}", "Supprimer : {0}", "Excluir: {0}", "حذف: {0}",
            "हटाना: {0}", "মুছে ফেলা: {0}", "حذف کرنا: {0}", "删除：{0}")
        Add("Удаление: куда пойдут файлы, станет известно, когда будет указан источник.",
            "Delete: where the files go will be known once a source is given.", "Видалення: куди підуть файли, стане відомо, коли буде вказано джерело.", "Löschen: Wohin die Dateien gehen, steht fest, sobald eine Quelle angegeben ist.", "Elimina: la destinazione dei file sarà nota quando verrà indicata un'origine.",
            "Eliminar: se sabrá adónde irán los archivos cuando se indique un origen.", "Supprimer : la destination des fichiers sera connue une fois la source indiquée.", "Excluir: para onde os arquivos vão será conhecido quando a origem for indicada.", "حذف: ستُعرف وجهة الملفات عند تحديد المصدر.",
            "हटाना: फ़ाइलें कहाँ जाएँगी, यह स्रोत बताए जाने पर पता चलेगा.", "মুছে ফেলা: ফাইলগুলো কোথায় যাবে, উৎস নির্দিষ্ট করার পর জানা যাবে।", "حذف کرنا: فائلیں کہاں جائیں گی، یہ ماخذ بتانے کے بعد معلوم ہو گا۔", "删除：指定来源后即可知道文件的去向。")
        Add("Удалить",
            "Delete", "Видалити", "Löschen", "Elimina",
            "Eliminar", "Supprimer", "Excluir", "حذف",
            "हटाएँ", "মুছুন", "حذف کریں", "删除")
        Add("Удалить исходные файлы после проверки архива",
            "Delete the original files after the archive is verified", "Видалити вихідні файли після перевірки архіву", "Originaldateien nach Prüfung des Archivs löschen", "Elimina i file originali dopo la verifica dell'archivio",
            "Eliminar los archivos originales tras verificar el archivo comprimido", "Supprimer les fichiers d'origine après vérification de l'archive", "Excluir os arquivos originais após a verificação do arquivo compactado", "حذف الملفات الأصلية بعد التحقق من الأرشيف",
            "आर्काइव की जाँच के बाद मूल फ़ाइलें हटाएँ", "আর্কাইভ যাচাইয়ের পর মূল ফাইলগুলো মুছুন", "آرکائیو کی جانچ کے بعد اصل فائلیں حذف کریں", "归档文件校验通过后删除原文件")
        Add("Удалить операцию «{0}»? Файлы она не затрагивает.",
            "Delete the operation «{0}»? It does not touch any files.", "Видалити операцію «{0}»? Файлів вона не зачіпає.", "Den Vorgang «{0}» löschen? Dateien sind davon nicht betroffen.", "Eliminare l'operazione «{0}»? I file non vengono toccati.",
            "¿Eliminar la operación «{0}»? No afecta a ningún archivo.", "Supprimer l'opération « {0} » ? Elle ne touche à aucun fichier.", "Excluir a operação «{0}»? Ela não afeta nenhum arquivo.", "هل تريد حذف العملية «{0}»؟ إنها لا تؤثر في أي ملفات.",
            "ऑपरेशन «{0}» हटाएँ? यह किसी फ़ाइल को नहीं छूता.", "«{0}» অপারেশন মুছে ফেলবেন? এটি কোনো ফাইলে হাত দেয় না।", "آپریشن «{0}» حذف کریں؟ یہ کسی فائل کو نہیں چھوتا۔", "要删除操作「{0}」吗？这不会影响任何文件。")
        Add("Укажите папку назначения.",
            "Specify the destination folder.", "Вкажіть папку призначення.", "Geben Sie den Zielordner an.", "Specifica la cartella di destinazione.",
            "Especifique la carpeta de destino.", "Indiquez le dossier de destination.", "Especifique a pasta de destino.", "حدد مجلد الوجهة.",
            "गंतव्य फ़ोल्डर बताएँ.", "গন্তব্য ফোল্ডার নির্দিষ্ট করুন।", "منزل فولڈر بتائیں۔", "请指定目标文件夹。")
        Add("Укажите папку-источник.",
            "Specify the source folder.", "Вкажіть папку-джерело.", "Geben Sie den Quellordner an.", "Specifica la cartella di origine.",
            "Especifique la carpeta de origen.", "Indiquez le dossier source.", "Especifique a pasta de origem.", "حدد المجلد المصدر.",
            "स्रोत फ़ोल्डर बताएँ.", "উৎস ফোল্ডার নির্দিষ্ট করুন।", "ماخذ فولڈر بتائیں۔", "请指定来源文件夹。")
        Add("Условия отбора файлов",
            "File selection conditions", "Умови відбору файлів", "Bedingungen für die Dateiauswahl", "Condizioni di selezione dei file",
            "Condiciones de selección de archivos", "Conditions de sélection des fichiers", "Condições de seleção de arquivos", "شروط اختيار الملفات",
            "फ़ाइल चयन की शर्तें", "ফাইল নির্বাচনের শর্ত", "فائل کے انتخاب کی شرائط", "文件筛选条件")
        Add("файл больше, чем вмещает Корзина",
            "the file is larger than the Recycle Bin can hold", "файл більший, ніж вміщує Кошик", "die Datei ist größer, als der Papierkorb aufnehmen kann", "il file è più grande di quanto il Cestino possa contenere",
            "el archivo es más grande de lo que cabe en la Papelera de reciclaje", "le fichier est plus grand que ce que la Corbeille peut contenir", "o arquivo é maior do que a Lixeira comporta", "الملف أكبر مما تتسع له سلة المحذوفات",
            "फ़ाइल रीसायकल बिन की क्षमता से बड़ी है", "ফাইলটি রিসাইকেল বিনের ধারণক্ষমতার চেয়ে বড়", "فائل ری سائیکل بن کی گنجائش سے بڑی ہے", "文件大于回收站的容量")
        Add("файл занят другой программой: {0}",
            "the file is in use by another program: {0}", "файл зайнятий іншою програмою: {0}", "die Datei wird von einem anderen Programm verwendet: {0}", "il file è in uso da parte di un altro programma: {0}",
            "el archivo está en uso por otro programa: {0}", "le fichier est utilisé par un autre programme : {0}", "o arquivo está em uso por outro programa: {0}", "الملف مستخدم من قبل برنامج آخر: {0}",
            "फ़ाइल किसी अन्य प्रोग्राम द्वारा उपयोग में है: {0}", "ফাইলটি অন্য একটি প্রোগ্রাম ব্যবহার করছে: {0}", "فائل کسی دوسرے پروگرام کے استعمال میں ہے: {0}", "文件正被其他程序占用：{0}")
        Add("файл в этой папке занят другой программой: {0}",
            "a file in this folder is in use by another program: {0}", "файл у цій папці зайнятий іншою програмою: {0}", "eine Datei in diesem Ordner wird von einem anderen Programm verwendet: {0}", "un file in questa cartella è in uso da parte di un altro programma: {0}",
            "un archivo de esta carpeta está en uso por otro programa: {0}", "un fichier de ce dossier est utilisé par un autre programme : {0}", "um arquivo nesta pasta está em uso por outro programa: {0}", "ملف في هذا المجلد مستخدم من قبل برنامج آخر: {0}",
            "इस फ़ोल्डर की एक फ़ाइल किसी अन्य प्रोग्राम द्वारा उपयोग में है: {0}", "এই ফোল্ডারের একটি ফাইল অন্য একটি প্রোগ্রাম ব্যবহার করছে: {0}", "اس فولڈر کی ایک فائل کسی دوسرے پروگرام کے استعمال میں ہے: {0}", "此文件夹中的某个文件正被其他程序占用：{0}")
        Add("файл изменился, пока шла работа: {0}",
            "the file changed while the work was in progress: {0}", "файл змінився, поки йшла робота: {0}", "die Datei hat sich geändert, während die Verarbeitung lief: {0}", "il file è cambiato mentre l'elaborazione era in corso: {0}",
            "el archivo cambió mientras el proceso estaba en curso: {0}", "le fichier a changé pendant le traitement : {0}", "o arquivo mudou durante o processamento: {0}", "تغيّر الملف أثناء العمل: {0}",
            "काम के दौरान फ़ाइल बदल गई: {0}", "কাজ চলাকালীন ফাইলটি পরিবর্তিত হয়েছে: {0}", "کام کے دوران فائل تبدیل ہو گئی: {0}", "处理过程中文件已更改：{0}")
        Add("имя оканчивается точкой или пробелом: {0}", "the name ends in a dot or a space: {0}", "ім'я закінчується крапкою або пробілом: {0}", "der Name endet mit einem Punkt oder Leerzeichen: {0}", "il nome termina con un punto o uno spazio: {0}", "el nombre termina en un punto o un espacio: {0}", "le nom se termine par un point ou une espace : {0}", "o nome termina com um ponto ou um espaço: {0}", "ينتهي الاسم بنقطة أو مسافة: {0}", "नाम के अंत में बिंदु या खाली स्थान है: {0}", "নামের শেষে একটি বিন্দু বা ফাঁকা স্থান আছে: {0}", "نام نقطے یا خالی جگہ پر ختم ہوتا ہے: {0}", "名称以点或空格结尾：{0}")
        Add("резервная копия записана, но неполна: пропущено элементов: {0} ({1})", "the backup was written but is incomplete: items left out: {0} ({1})", "резервну копію записано, але вона неповна: пропущено елементів: {0} ({1})", "die Sicherung wurde geschrieben, ist aber unvollständig: ausgelassene Elemente: {0} ({1})", "il backup è stato scritto ma è incompleto: elementi omessi: {0} ({1})", "la copia de seguridad se escribió, pero está incompleta: elementos omitidos: {0} ({1})", "la sauvegarde a été écrite mais elle est incomplète : éléments omis : {0} ({1})", "o backup foi gravado, mas está incompleto: itens omitidos: {0} ({1})", "كُتبت النسخة الاحتياطية لكنها غير كاملة: العناصر المتروكة: {0} ({1})", "बैकअप लिख दिया गया, पर अधूरा है: छोड़े गए आइटम: {0} ({1})", "ব্যাকআপ লেখা হয়েছে, কিন্তু অসম্পূর্ণ: বাদ পড়া আইটেম: {0} ({1})", "بیک اپ لکھ دیا گیا مگر نامکمل ہے: چھوڑے گئے آئٹمز: {0} ({1})", "备份已写入但不完整：遗漏的项目数：{0}（{1}）")
        Add("резервная копия неполна и не отправлена на сервер: пропущено элементов: {0} ({1})", "the backup is incomplete and was not sent to the server: items left out: {0} ({1})", "резервна копія неповна і не надіслана на сервер: пропущено елементів: {0} ({1})", "die Sicherung ist unvollständig und wurde nicht an den Server gesendet: ausgelassene Elemente: {0} ({1})", "il backup è incompleto e non è stato inviato al server: elementi omessi: {0} ({1})", "la copia de seguridad está incompleta y no se envió al servidor: elementos omitidos: {0} ({1})", "la sauvegarde est incomplète et n'a pas été envoyée au serveur : éléments omis : {0} ({1})", "o backup está incompleto e não foi enviado ao servidor: itens omitidos: {0} ({1})", "النسخة الاحتياطية غير كاملة ولم تُرسل إلى الخادم: العناصر المتروكة: {0} ({1})", "बैकअप अधूरा है और सर्वर पर नहीं भेजा गया: छोड़े गए आइटम: {0} ({1})", "ব্যাকআপ অসম্পূর্ণ এবং সার্ভারে পাঠানো হয়নি: বাদ পড়া আইটেম: {0} ({1})", "بیک اپ نامکمل ہے اور سرور پر نہیں بھیجا گیا: چھوڑے گئے آئٹمز: {0} ({1})", "备份不完整，未发送到服务器：遗漏的项目数：{0}（{1}）")
        Add("Пропущенные элементы", "Left-out items", "Пропущені елементи", "Ausgelassene Elemente", "Elementi omessi", "Elementos omitidos", "Éléments omis", "Itens omitidos", "العناصر المتروكة", "छोड़े गए आइटम", "বাদ পড়া আইটেম", "چھوڑے گئے آئٹمز", "遗漏的项目")
        Add("файл не найден: {0}",
            "the file was not found: {0}", "файл не знайдено: {0}", "die Datei wurde nicht gefunden: {0}", "il file non è stato trovato: {0}",
            "no se encontró el archivo: {0}", "fichier introuvable : {0}", "arquivo não encontrado: {0}", "لم يتم العثور على الملف: {0}",
            "फ़ाइल नहीं मिली: {0}", "ফাইল পাওয়া যায়নি: {0}", "فائل نہیں ملی: {0}", "未找到文件：{0}")
        Add("Файловые операции по расписанию",
            "Scheduled file operations", "Файлові операції за розкладом", "Geplante Dateivorgänge", "Operazioni sui file pianificate",
            "Operaciones de archivos programadas", "Opérations sur fichiers planifiées", "Operações de arquivo agendadas", "عمليات الملفات المجدولة",
            "शेड्यूल किए गए फ़ाइल ऑपरेशन", "সময়সূচিবদ্ধ ফাইল অপারেশন", "شیڈول شدہ فائل آپریشنز", "计划文件操作")
        Add("Файловые операции по расписанию - часть программы {0}: устанавливаются вместе с ней и выполняются ею. Расписание работает только пока она запущена.",
            "Scheduled file operations are part of {0}: they are installed with it and run by it. The schedule works only while it is running.", "Файлові операції за розкладом - частина програми {0}: вони встановлюються разом із нею і виконуються нею. Розклад працює лише поки її запущено.", "Geplante Dateivorgänge sind Teil von {0}: Sie werden zusammen mit dem Programm installiert und von ihm ausgeführt. Der Zeitplan funktioniert nur, solange es läuft.", "Le operazioni sui file pianificate fanno parte di {0}: vengono installate insieme al programma ed eseguite da esso. La pianificazione funziona solo finché è in esecuzione.", "Las operaciones de archivos programadas forman parte de {0}: se instalan junto con el programa y él las ejecuta. La programación solo funciona mientras está en ejecución.", "Les opérations sur fichiers planifiées font partie de {0} : elles sont installées avec le programme et exécutées par lui. La planification ne fonctionne que lorsqu'il est en cours d'exécution.", "As operações de arquivo agendadas fazem parte do programa {0}: são instaladas junto com ele e executadas por ele. O agendamento funciona apenas enquanto ele estiver em execução.", "عمليات الملفات المجدولة جزء من البرنامج {0}: تُثبَّت معه وتُنفَّذ بواسطته. يعمل الجدول الزمني فقط ما دام قيد التشغيل.", "शेड्यूल किए गए फ़ाइल ऑपरेशन {0} का हिस्सा हैं - वे उसके साथ इंस्टॉल होते हैं और उसी के द्वारा चलाए जाते हैं. शेड्यूल केवल तभी काम करता है जब वह चल रहा हो.", "সময়সূচিবদ্ধ ফাইল অপারেশন {0}-এর অংশ - এগুলো এর সঙ্গেই ইনস্টল হয় এবং এর মাধ্যমেই চলে। সময়সূচি শুধু এটি চালু থাকলেই কাজ করে।", "شیڈول شدہ فائل آپریشنز {0} کا حصہ ہیں - یہ اس کے ساتھ انسٹال ہوتے ہیں اور اسی کے ذریعے چلتے ہیں۔ شیڈول صرف اس وقت کام کرتا ہے جب وہ چل رہا ہو۔", "计划文件操作是 {0} 的一部分：随它一同安装并由它运行。只有在它运行时，计划才会生效。")
        Add("Файловые операции по расписанию - часть программы {0}: устанавливаются вместе с ней и выполняются ею.",
            "Scheduled file operations are part of {0}: they are installed with it and run by it.", "Файлові операції за розкладом - частина програми {0}: вони встановлюються разом із нею і виконуються нею.", "Geplante Dateivorgänge sind Teil von {0}: Sie werden zusammen mit dem Programm installiert und von ihm ausgeführt.", "Le operazioni sui file pianificate fanno parte di {0}: vengono installate insieme al programma ed eseguite da esso.", "Las operaciones de archivos programadas forman parte de {0}: se instalan junto con el programa y él las ejecuta.", "Les opérations sur fichiers planifiées font partie de {0} : elles sont installées avec le programme et exécutées par lui.", "As operações de arquivo agendadas fazem parte do programa {0}: são instaladas junto com ele e executadas por ele.", "عمليات الملفات المجدولة جزء من البرنامج {0}: تُثبَّت معه وتُنفَّذ بواسطته.", "शेड्यूल किए गए फ़ाइल ऑपरेशन {0} का हिस्सा हैं - वे उसके साथ इंस्टॉल होते हैं और उसी के द्वारा चलाए जाते हैं.", "সময়সূচিবদ্ধ ফাইল অপারেশন {0}-এর অংশ - এগুলো এর সঙ্গেই ইনস্টল হয় এবং এর মাধ্যমেই চলে।", "شیڈول شدہ فائل آپریشنز {0} کا حصہ ہیں - یہ اس کے ساتھ انسٹال ہوتے ہیں اور اسی کے ذریعے چلتے ہیں۔", "计划文件操作是 {0} 的一部分：随它一同安装并由它运行。")
        Add("Где хранится общий список",
            "Where the shared list is stored", "Де зберігається спільний список", "Speicherort der gemeinsamen Liste", "Dove è salvato l'elenco condiviso",
            "Dónde se guarda la lista compartida", "Emplacement de la liste partagée", "Onde a lista compartilhada é guardada", "مكان حفظ القائمة المشتركة",
            "साझा सूची कहाँ सहेजी जाती है", "যৌথ তালিকা কোথায় সংরক্ষিত", "مشترکہ فہرست کہاں محفوظ ہے", "共享列表的存储位置")
        Add("Файловые операции по расписанию..",
            "Scheduled file operations..", "Файлові операції за розкладом..", "Geplante Dateivorgänge..", "Operazioni sui file pianificate..",
            "Operaciones de archivos programadas..", "Opérations sur fichiers planifiées..", "Operações de arquivo agendadas..", "عمليات الملفات المجدولة..",
            "शेड्यूल किए गए फ़ाइल ऑपरेशन..", "সময়সূচিবদ্ধ ফাইল অপারেশন..", "شیڈول شدہ فائل آپریشنز..", "计划文件操作..")
        Add("Файлы, подходящие под эти маски, не обрабатываются.",
            "Files matching these masks are not processed.", "Файли, що відповідають цим маскам, не обробляються.", "Dateien, die diesen Masken entsprechen, werden nicht verarbeitet.", "I file che corrispondono a queste maschere non vengono elaborati.",
            "Los archivos que coinciden con estas máscaras no se procesan.", "Les fichiers correspondant à ces masques ne sont pas traités.", "Os arquivos que correspondem a estas máscaras não são processados.", "لا تتم معالجة الملفات المطابقة لهذه الأنماط.",
            "इन मास्क से मेल खाने वाली फ़ाइलें संसाधित नहीं की जातीं.", "এই মাস্কগুলোর সঙ্গে মেলে এমন ফাইল প্রক্রিয়া করা হয় না।", "ان ماسکس سے مطابقت رکھنے والی فائلیں پروسیس نہیں کی جاتیں۔", "匹配这些通配符的文件不会被处理。")
        Add("ч",
            "h", "год", "h", "h",
            "h", "h", "h", "ساعة",
            "घंटा", "ঘণ্টা", "گھنٹہ", "小时")
        Add("частично в Корзину, частично безвозвратно",
            "partly to the Recycle Bin, partly permanently", "частково до Кошика, частково безповоротно", "teilweise in den Papierkorb, teilweise endgültig", "in parte nel Cestino, in parte in modo permanente",
            "en parte a la Papelera de reciclaje, en parte de forma permanente", "en partie dans la Corbeille, en partie définitivement", "em parte para a Lixeira, em parte permanentemente", "جزئيًا إلى سلة المحذوفات وجزئيًا نهائيًا",
            "कुछ रीसायकल बिन में, कुछ स्थायी रूप से", "আংশিক রিসাইকেল বিনে, আংশিক স্থায়ীভাবে", "کچھ ری سائیکل بن میں، کچھ مستقل طور پر", "部分放入回收站，部分永久删除")
        Add("Что будет выполнено сейчас",
            "What would run now", "Що буде виконано зараз", "Was jetzt ausgeführt würde", "Cosa verrebbe eseguito ora",
            "Qué se ejecutaría ahora", "Ce qui s'exécuterait maintenant", "O que seria executado agora", "ما الذي سيُنفَّذ الآن",
            "अभी क्या चलेगा", "এখন কী চলবে", "ابھی کیا چلے گا", "现在将执行什么")
        Add("Что будет выполнено сейчас..",
            "What would run now..", "Що буде виконано зараз..", "Was jetzt ausgeführt würde..", "Cosa verrebbe eseguito ora..",
            "Qué se ejecutaría ahora..", "Ce qui s'exécuterait maintenant..", "O que seria executado agora..", "ما الذي سيُنفَّذ الآن..",
            "अभी क्या चलेगा..", "এখন কী চলবে..", "ابھی کیا چلے گا..", "现在将执行什么..")
        Add("Что делать с запуском, время которого прошло, пока менеджер был закрыт: выполнить его один раз при следующем запуске или пропустить.",
            "What to do with a run whose time passed while the manager was closed: run it once at the next start, or skip it.", "Що робити із запуском, час якого минув, поки менеджер був закритий: виконати його один раз під час наступного запуску чи пропустити.", "Was mit einer Ausführung geschehen soll, deren Zeitpunkt verstrichen ist, während der Manager geschlossen war: einmal beim nächsten Start ausführen oder überspringen.", "Cosa fare con un'esecuzione la cui ora è trascorsa mentre il manager era chiuso: eseguirla una volta al prossimo avvio oppure saltarla.",
            "Qué hacer con una ejecución cuya hora pasó mientras el manager estaba cerrado: ejecutarla una vez en el próximo inicio u omitirla.", "Que faire d'une exécution dont l'heure est passée pendant que le gestionnaire était fermé : l'exécuter une fois au prochain démarrage ou l'ignorer.", "O que fazer com uma execução cujo horário passou enquanto o gerenciador estava fechado: executá-la uma vez na próxima inicialização ou ignorá-la.", "ما يجب فعله بتشغيل فات وقته أثناء إغلاق المدير: تنفيذه مرة واحدة عند البدء التالي أو تخطيه.",
            "उस रन का क्या करना है जिसका समय प्रबंधक के बंद रहने के दौरान बीत गया: अगली बार शुरू होने पर उसे एक बार चलाएँ या छोड़ दें.", "ম্যানেজার বন্ধ থাকার সময় যে রানের সময় পার হয়ে গেছে, তার কী করা হবে: পরের বার চালু হলে একবার চালান, অথবা বাদ দিন।", "اس رن کا کیا کرنا ہے جس کا وقت مینیجر کے بند رہنے کے دوران گزر گیا: اگلی بار شروع ہونے پر اسے ایک بار چلائیں یا چھوڑ دیں۔", "对于运行时间在管理器关闭期间已过的那次运行如何处理：下次启动时执行一次，或跳过。")
        Add("Что делать, если в папке назначения уже есть файл с таким именем.",
            "What to do when the destination folder already has a file with that name.", "Що робити, якщо в папці призначення вже є файл з таким іменем.", "Was geschehen soll, wenn der Zielordner bereits eine Datei mit diesem Namen enthält.", "Cosa fare se la cartella di destinazione contiene già un file con lo stesso nome.",
            "Qué hacer si la carpeta de destino ya contiene un archivo con ese nombre.", "Que faire si le dossier de destination contient déjà un fichier portant ce nom.", "O que fazer quando a pasta de destino já tem um arquivo com esse nome.", "ما يجب فعله إذا كان مجلد الوجهة يحتوي بالفعل على ملف بهذا الاسم.",
            "गंतव्य फ़ोल्डर में उसी नाम की फ़ाइल पहले से हो तो क्या करना है.", "গন্তব্য ফোল্ডারে একই নামের ফাইল আগে থেকেই থাকলে কী করা হবে।", "اگر منزل فولڈر میں اسی نام کی فائل پہلے سے موجود ہو تو کیا کرنا ہے۔", "目标文件夹中已有同名文件时如何处理。")
        Add("Эта операция уже выполняется или ждёт очереди.",
            "This operation is already running or waiting in the queue.", "Ця операція вже виконується або чекає черги.", "Dieser Vorgang wird bereits ausgeführt oder wartet in der Warteschlange.", "Questa operazione è già in esecuzione o in coda.",
            "Esta operación ya se está ejecutando o está en cola.", "Cette opération est déjà en cours d'exécution ou en attente.", "Esta operação já está em execução ou aguardando a vez.", "هذه العملية قيد التنفيذ بالفعل أو في انتظار دورها.",
            "यह ऑपरेशन पहले से चल रहा है या कतार में प्रतीक्षा कर रहा है.", "এই অপারেশন ইতিমধ্যে চলছে বা সারিতে অপেক্ষা করছে।", "یہ آپریشن پہلے سے چل رہا ہے یا قطار میں انتظار کر رہا ہے۔", "此操作已在运行或正在排队等待。")
        Add("это расположение не поддерживает Корзину",
            "this location does not support the Recycle Bin", "це розташування не підтримує Кошик", "dieser Speicherort unterstützt den Papierkorb nicht", "questa posizione non supporta il Cestino",
            "esta ubicación no admite la Papelera de reciclaje", "cet emplacement ne prend pas en charge la Corbeille", "este local não oferece suporte à Lixeira", "هذا الموقع لا يدعم سلة المحذوفات",
            "यह स्थान रीसायकल बिन को सपोर्ट नहीं करता", "এই অবস্থান রিসাইকেল বিন সমর্থন করে না", "یہ مقام ری سائیکل بن کو سپورٹ نہیں کرتا", "此位置不支持回收站")
        Add("Этот вид ресурса (ссылка обмена) нельзя использовать в операциях по расписанию.",
            "This kind of resource (an exchange link) cannot be used in scheduled operations.", "Цей вид ресурсу (посилання обміну) не можна використовувати в операціях за розкладом.", "Diese Art von Ressource (ein Austauschlink) kann in geplanten Vorgängen nicht verwendet werden.", "Questo tipo di risorsa (un link di scambio) non può essere usato nelle operazioni pianificate.",
            "Este tipo de recurso (un enlace de intercambio) no se puede usar en operaciones programadas.", "Ce type de ressource (un lien d'échange) ne peut pas être utilisé dans les opérations planifiées.", "Este tipo de recurso (um link de troca) não pode ser usado em operações agendadas.", "لا يمكن استخدام هذا النوع من الموارد (رابط تبادل) في العمليات المجدولة.",
            "इस प्रकार के संसाधन (एक्सचेंज लिंक) का उपयोग शेड्यूल किए गए ऑपरेशन में नहीं किया जा सकता.", "এই ধরনের রিসোর্স (এক্সচেঞ্জ লিংক) সময়সূচিবদ্ধ অপারেশনে ব্যবহার করা যায় না।", "اس قسم کے وسیلے (ایکسچینج لنک) کو شیڈول شدہ آپریشنز میں استعمال نہیں کیا جا سکتا۔", "此类资源（交换链接）不能用于计划操作。")
        Add("устройство отозвано: {0}",
            "the device has been revoked: {0}", "пристрій відкликано: {0}", "das Gerät wurde widerrufen: {0}", "il dispositivo è stato revocato: {0}",
            "el dispositivo ha sido revocado: {0}", "l'appareil a été révoqué : {0}", "o dispositivo foi revogado: {0}", "تم إلغاء تفويض الجهاز: {0}",
            "डिवाइस निरस्त कर दिया गया है: {0}", "ডিভাইসটি প্রত্যাহার করা হয়েছে: {0}", "ڈیوائس منسوخ کر دی گئی ہے: {0}", "设备已被撤销：{0}")
        Add("сертификат сервера обмена изменился: {0}",
            "the exchange server certificate has changed: {0}", "сертифікат сервера обміну змінився: {0}", "das Zertifikat des Austauschservers hat sich geändert: {0}", "il certificato del server di scambio è cambiato: {0}",
            "el certificado del servidor de intercambio ha cambiado: {0}", "le certificat du serveur d'échange a changé : {0}", "o certificado do servidor de troca mudou: {0}", "تغيرت شهادة خادم التبادل: {0}",
            "एक्सचेंज सर्वर का प्रमाणपत्र बदल गया है: {0}", "এক্সচেঞ্জ সার্ভারের সার্টিফিকেট পরিবর্তিত হয়েছে: {0}", "ایکسچینج سرور کا سرٹیفکیٹ تبدیل ہو گیا ہے: {0}", "交换服务器证书已更改：{0}")
        Add("выполнен выход из учётной записи обмена: {0}",
            "signed out of the exchange account: {0}", "виконано вихід з облікового запису обміну: {0}", "vom Austauschkonto abgemeldet: {0}", "disconnesso dall'account di scambio: {0}",
            "se cerró la sesión de la cuenta de intercambio: {0}", "déconnecté du compte d'échange : {0}", "saiu da conta de troca: {0}", "تم تسجيل الخروج من حساب التبادل: {0}",
            "एक्सचेंज खाते से साइन आउट किया गया: {0}", "এক্সচেঞ্জ অ্যাকাউন্ট থেকে সাইন আউট করা হয়েছে: {0}", "ایکسچینج اکاؤنٹ سے سائن آؤٹ ہو گیا: {0}", "已退出交换账户：{0}")
        Add("требуется PIN-код или он изменился: {0}",
            "a PIN is required or has changed: {0}", "потрібен PIN-код або він змінився: {0}", "eine PIN ist erforderlich oder hat sich geändert: {0}", "è richiesto un PIN oppure è cambiato: {0}",
            "se requiere un PIN o ha cambiado: {0}", "un code PIN est requis ou a changé : {0}", "um PIN é necessário ou foi alterado: {0}", "رمز PIN مطلوب أو تم تغييره: {0}",
            "PIN आवश्यक है या बदल गया है: {0}", "PIN প্রয়োজন বা পরিবর্তিত হয়েছে: {0}", "PIN درکار ہے یا تبدیل ہو گیا ہے: {0}", "需要 PIN 码或 PIN 码已更改：{0}")
        Add("устройство сейчас не в сети: {0}",
            "the device is offline right now: {0}", "пристрій зараз не в мережі: {0}", "das Gerät ist derzeit offline: {0}", "il dispositivo è attualmente offline: {0}",
            "el dispositivo está desconectado ahora mismo: {0}", "l'appareil est hors ligne pour le moment : {0}", "o dispositivo está offline no momento: {0}", "الجهاز غير متصل حاليًا: {0}",
            "डिवाइस अभी ऑफ़लाइन है: {0}", "ডিভাইসটি এখন অফলাইনে আছে: {0}", "ڈیوائس اس وقت آف لائن ہے: {0}", "设备当前不在线：{0}")
        Add("Google Drive нельзя выбрать одновременно как источник и как назначение.",
            "Google Drive cannot be chosen as both the source and the destination.", "Google Drive не можна вибрати одночасно як джерело і як призначення.", "Google Drive kann nicht gleichzeitig als Quelle und als Ziel ausgewählt werden.", "Google Drive non può essere scelto contemporaneamente come origine e come destinazione.",
            "No se puede elegir Google Drive como origen y como destino al mismo tiempo.", "Google Drive ne peut pas être choisi à la fois comme source et comme destination.", "O Google Drive não pode ser escolhido como origem e destino ao mesmo tempo.", "لا يمكن اختيار Google Drive كمصدر ووجهة في الوقت نفسه.",
            "Google Drive को एक साथ स्रोत और गंतव्य दोनों के रूप में नहीं चुना जा सकता।", "Google Drive-কে একই সঙ্গে উৎস ও গন্তব্য হিসেবে বেছে নেওয়া যাবে না।", "Google Drive کو بیک وقت ماخذ اور منزل دونوں کے طور پر منتخب نہیں کیا جا سکتا۔", "不能同时将 Google Drive 选为来源和目标。")
        Add("Удаление по расписанию через Google Drive не поддерживается.",
            "Scheduled deletion via Google Drive is not supported.", "Видалення за розкладом через Google Drive не підтримується.", "Geplantes Löschen über Google Drive wird nicht unterstützt.", "L'eliminazione pianificata tramite Google Drive non è supportata.",
            "La eliminación programada a través de Google Drive no es compatible.", "La suppression planifiée via Google Drive n'est pas prise en charge.", "A exclusão agendada pelo Google Drive não é suportada.", "الحذف المجدول عبر Google Drive غير مدعوم.",
            "Google Drive के माध्यम से शेड्यूल किया गया हटाना समर्थित नहीं है।", "Google Drive-এর মাধ্যমে সময়সূচিবদ্ধ মুছে ফেলা সমর্থিত নয়।", "Google Drive کے ذریعے شیڈول شدہ حذف معاونت یافتہ نہیں ہے۔", "不支持通过 Google Drive 按计划删除。")
        Add("Возраст файла нельзя задавать для источника через Google Drive: время файла здесь - время его получения.",
            "A file age cannot be set for a source via Google Drive: a file's time here is the time it was received.", "Вік файлу не можна задавати для джерела через Google Drive: час файлу тут - час його отримання.", "Für eine Quelle über Google Drive lässt sich kein Dateialter festlegen: Die Zeit einer Datei ist hier die Zeit ihres Empfangs.", "Non è possibile impostare l'età del file per un'origine tramite Google Drive: l'ora del file qui è quella della ricezione.",
            "No se puede fijar la antigüedad del archivo para un origen a través de Google Drive: aquí la hora del archivo es la de su recepción.", "L'âge du fichier ne peut pas être défini pour une source via Google Drive : l'heure du fichier est ici celle de sa réception.", "A idade do arquivo não pode ser definida para uma origem pelo Google Drive: aqui, a hora do arquivo é a do seu recebimento.", "لا يمكن تحديد عمر الملف لمصدر عبر Google Drive: وقت الملف هنا هو وقت استلامه.",
            "Google Drive के माध्यम से स्रोत के लिए फ़ाइल की आयु तय नहीं की जा सकती: यहाँ फ़ाइल का समय उसके प्राप्त होने का समय है।", "Google Drive-এর মাধ্যমে উৎসের জন্য ফাইলের বয়স ঠিক করা যায় না: এখানে ফাইলের সময় হলো তা পাওয়ার সময়।", "Google Drive کے ذریعے ماخذ کے لیے فائل کی عمر مقرر نہیں کی جا سکتی: یہاں فائل کا وقت اس کے موصول ہونے کا وقت ہے۔", "无法为通过 Google Drive 的来源设置文件时长：此处文件的时间是其接收时间。")
        Add("файл больше предела пакета Google Drive: {0}",
            "the file is larger than the Google Drive packet limit: {0}", "файл більший за межу пакета Google Drive: {0}", "die Datei überschreitet die Paketgrenze von Google Drive: {0}", "il file supera il limite del pacchetto di Google Drive: {0}",
            "el archivo supera el límite de paquete de Google Drive: {0}", "le fichier dépasse la limite de paquet de Google Drive : {0}", "o arquivo excede o limite de pacote do Google Drive: {0}", "الملف أكبر من حد حزمة Google Drive: {0}",
            "फ़ाइल Google Drive पैकेट की सीमा से बड़ी है: {0}", "ফাইলটি Google Drive প্যাকেটের সীমার চেয়ে বড়: {0}", "فائل Google Drive پیکٹ کی حد سے بڑی ہے: {0}", "文件超过 Google Drive 数据包上限：{0}")
        Add("выполнен выход из Google Drive: {0}",
            "signed out of Google Drive: {0}", "виконано вихід із Google Drive: {0}", "von Google Drive abgemeldet: {0}", "disconnesso da Google Drive: {0}",
            "se cerró la sesión de Google Drive: {0}", "déconnecté de Google Drive : {0}", "a sessão do Google Drive foi encerrada: {0}", "تم تسجيل الخروج من Google Drive: {0}",
            "Google Drive से साइन आउट हो गया: {0}", "Google Drive থেকে সাইন আউট হয়েছে: {0}", "Google Drive سے سائن آؤٹ ہو گیا: {0}", "已退出 Google Drive：{0}")
        Add("на Google Drive не хватило места: {0}",
            "Google Drive ran out of space: {0}", "на Google Drive забракло місця: {0}", "auf Google Drive reichte der Speicherplatz nicht aus: {0}", "spazio insufficiente su Google Drive: {0}",
            "no hubo espacio suficiente en Google Drive: {0}", "espace insuffisant sur Google Drive : {0}", "não houve espaço suficiente no Google Drive: {0}", "لم تكن هناك مساحة كافية على Google Drive: {0}",
            "Google Drive पर पर्याप्त जगह नहीं थी: {0}", "Google Drive-এ যথেষ্ট জায়গা ছিল না: {0}", "Google Drive پر کافی جگہ نہیں تھی: {0}", "Google Drive 空间不足：{0}")
        Add("нет связи с Google Drive: {0}",
            "no connection to Google Drive: {0}", "немає зв'язку з Google Drive: {0}", "keine Verbindung zu Google Drive: {0}", "nessuna connessione a Google Drive: {0}",
            "sin conexión con Google Drive: {0}", "pas de connexion à Google Drive : {0}", "sem conexão com o Google Drive: {0}", "لا يوجد اتصال بـ Google Drive: {0}",
            "Google Drive से कनेक्शन नहीं है: {0}", "Google Drive-এর সঙ্গে সংযোগ নেই: {0}", "Google Drive سے کنکشن نہیں ہے: {0}", "无法连接到 Google Drive：{0}")
        Add("Что другие устройства присылают на этот ПК",
            "What other devices send to this PC", "Що інші пристрої надсилають на цей ПК", "Was andere Geräte an diesen PC senden", "Ciò che gli altri dispositivi inviano a questo PC",
            "Lo que otros dispositivos envían a este PC", "Ce que les autres appareils envoient à ce PC", "O que outros dispositivos enviam para este PC", "ما ترسله الأجهزة الأخرى إلى هذا الكمبيوتر",
            "अन्य डिवाइस इस पीसी पर जो भेजते हैं", "অন্য ডিভাইস এই পিসিতে যা পাঠায়", "دوسرے آلات اس پی سی پر جو بھیجتے ہیں", "其他设备发送到此电脑的内容")
        Add("Любое из моих устройств",
            "Any of my devices", "Будь-який із моїх пристроїв", "Eines meiner Geräte", "Uno qualsiasi dei miei dispositivi",
            "Cualquiera de mis dispositivos", "N'importe lequel de mes appareils", "Qualquer um dos meus dispositivos", "أي من أجهزتي",
            "मेरे डिवाइसों में से कोई भी", "আমার যেকোনো ডিভাইস", "میرے آلات میں سے کوئی بھی", "我的任意设备")
        Add("Файлы приходят во временную папку этого ПК и попадают в назначение с базовыми именами, без вложенных папок.",
            "Files arrive in a temporary folder of this PC and reach the destination under their base names, without subfolders.", "Файли надходять до тимчасової папки цього ПК і потрапляють у призначення з базовими іменами, без вкладених папок.", "Dateien kommen in einem temporären Ordner dieses PCs an und gelangen mit ihren Basisnamen, ohne Unterordner, ins Ziel.", "I file arrivano in una cartella temporanea di questo PC e raggiungono la destinazione con i nomi base, senza sottocartelle.",
            "Los archivos llegan a una carpeta temporal de este PC y pasan al destino con sus nombres base, sin subcarpetas.", "Les fichiers arrivent dans un dossier temporaire de ce PC et rejoignent la destination sous leur nom de base, sans sous-dossiers.", "Os arquivos chegam a uma pasta temporária deste PC e vão para o destino com os nomes base, sem subpastas.", "تصل الملفات إلى مجلد مؤقت على هذا الكمبيوتر وتنتقل إلى الوجهة بأسمائها الأساسية، دون مجلدات فرعية.",
            "फ़ाइलें इस पीसी के एक अस्थायी फ़ोल्डर में आती हैं और अपने मूल नामों के साथ, बिना सबफ़ोल्डर के, गंतव्य तक पहुँचती हैं।", "ফাইলগুলো এই পিসির একটি অস্থায়ী ফোল্ডারে আসে এবং মূল নাম নিয়ে, সাবফোল্ডার ছাড়াই, গন্তব্যে পৌঁছায়।", "فائلیں اس پی سی کے ایک عارضی فولڈر میں آتی ہیں اور اپنے بنیادی ناموں کے ساتھ، ذیلی فولڈروں کے بغیر، منزل تک پہنچتی ہیں۔", "文件先到达此电脑的临时文件夹，再以基本名称进入目标位置，不保留子文件夹。")
        Add("Файлы отправляются пакетами через ваш Google Drive и попадают на устройство, когда оно их заберёт. Вложенные папки не сохраняются.",
            "Files go in packets through your Google Drive and reach the device when it picks them up. Subfolders are not kept.", "Файли надсилаються пакетами через ваш Google Drive і потрапляють на пристрій, коли він їх забере. Вкладені папки не зберігаються.", "Dateien werden paketweise über Ihr Google Drive gesendet und erreichen das Gerät, sobald es sie abholt. Unterordner bleiben nicht erhalten.", "I file vengono inviati a pacchetti tramite il tuo Google Drive e raggiungono il dispositivo quando li preleva. Le sottocartelle non vengono mantenute.",
            "Los archivos se envían en paquetes a través de tu Google Drive y llegan al dispositivo cuando este los recoge. Las subcarpetas no se conservan.", "Les fichiers sont envoyés par paquets via votre Google Drive et parviennent à l'appareil quand il les récupère. Les sous-dossiers ne sont pas conservés.", "Os arquivos são enviados em pacotes pelo seu Google Drive e chegam ao dispositivo quando ele os busca. As subpastas não são mantidas.", "تُرسل الملفات على شكل حزم عبر Google Drive الخاص بك وتصل إلى الجهاز عندما يستلمها. لا يتم الاحتفاظ بالمجلدات الفرعية.",
            "फ़ाइलें पैकेटों में आपके Google Drive के माध्यम से भेजी जाती हैं और डिवाइस के उन्हें लेने पर उस तक पहुँचती हैं। सबफ़ोल्डर नहीं रखे जाते।", "ফাইলগুলো প্যাকেটে আপনার Google Drive-এর মাধ্যমে পাঠানো হয় এবং ডিভাইস সেগুলো নিলে তার কাছে পৌঁছায়। সাবফোল্ডার রাখা হয় না।", "فائلیں پیکٹوں میں آپ کے Google Drive کے ذریعے بھیجی جاتی ہیں اور آلہ انہیں لینے پر اس تک پہنچتی ہیں۔ ذیلی فولڈر محفوظ نہیں رہتے۔", "文件通过您的 Google Drive 分包发送，设备取走时才会到达。不保留子文件夹。")
        Add("Что придёт через Google Drive, станет известно при запуске.",
            "What comes via Google Drive becomes known when the operation runs.", "Що прийде через Google Drive, стане відомо під час запуску.", "Was über Google Drive ankommt, zeigt sich erst bei der Ausführung.", "Ciò che arriva tramite Google Drive si saprà all'avvio.",
            "Lo que llegue a través de Google Drive se sabrá al ejecutar la operación.", "Ce qui arrive via Google Drive ne sera connu qu'à l'exécution.", "O que vier pelo Google Drive só será conhecido na execução.", "ما سيصل عبر Google Drive سيُعرف عند التشغيل.",
            "Google Drive के माध्यम से क्या आएगा, यह चलाने पर पता चलेगा।", "Google Drive-এর মাধ্যমে কী আসবে, তা চালানোর সময় জানা যাবে।", "Google Drive کے ذریعے کیا آئے گا، یہ چلانے پر معلوم ہوگا۔", "通过 Google Drive 会收到什么，要到运行时才知道。")
        Add("Пропущена: устройство не в сети",
            "Skipped: device is offline", "Пропущена: пристрій не в мережі", "Übersprungen: Gerät ist offline", "Saltata: dispositivo offline",
            "Omitida: el dispositivo está desconectado", "Ignorée : l'appareil est hors ligne", "Ignorada: dispositivo offline", "تم التخطي: الجهاز غير متصل",
            "छोड़ा गया: डिवाइस ऑफ़लाइन है", "বাদ দেওয়া হয়েছে: ডিভাইস অফলাইনে আছে", "چھوڑ دیا گیا: ڈیوائس آف لائن ہے", "已跳过：设备不在线")
        Add("Пропущено: {0}",
            "Skipped: {0}", "Пропущено: {0}", "Übersprungen: {0}", "Saltato: {0}",
            "Omitido: {0}", "Ignoré : {0}", "Ignorado: {0}", "تم التخطي: {0}",
            "छोड़ा गया: {0}", "বাদ দেওয়া হয়েছে: {0}", "چھوڑ دیا گیا: {0}", "已跳过：{0}")
        Add("Через Google Drive",
            "Via Google Drive", "Через Google Drive", "Über Google Drive", "Tramite Google Drive",
            "A través de Google Drive", "Via Google Drive", "Pelo Google Drive", "عبر Google Drive",
            "Google Drive के माध्यम से", "Google Drive-এর মাধ্যমে", "Google Drive کے ذریعے", "通过 Google Drive")
        Add("Через Google Drive: {0}",
            "Via Google Drive: {0}", "Через Google Drive: {0}", "Über Google Drive: {0}", "Tramite Google Drive: {0}",
            "A través de Google Drive: {0}", "Via Google Drive : {0}", "Pelo Google Drive: {0}", "عبر Google Drive: {0}",
            "Google Drive के माध्यम से: {0}", "Google Drive-এর মাধ্যমে: {0}", "Google Drive کے ذریعے: {0}", "通过 Google Drive：{0}")
        Add("Выполнить пропущенный запуск при старте программы",
            "Run a missed schedule once when the program starts", "Виконати пропущений запуск під час старту програми", "Verpasste Ausführung beim Programmstart einmal nachholen", "Esegui una volta l'avvio mancato all'apertura del programma",
            "Ejecutar una vez el inicio omitido al abrir el programa", "Exécuter une fois le lancement manqué au démarrage du programme", "Executar uma vez a execução perdida ao iniciar o programa", "تنفيذ التشغيل الفائت مرة واحدة عند بدء البرنامج",
            "प्रोग्राम शुरू होने पर छूटा हुआ रन एक बार चलाएँ", "প্রোগ্রাম চালু হলে বাদ পড়া রান একবার চালান", "پروگرام شروع ہونے پر چھوٹا ہوا رن ایک بار چلائیں", "程序启动时补执行一次错过的计划")
        Add("Показывать уведомление при ошибке",
            "Show a notification on error", "Показувати сповіщення у разі помилки", "Benachrichtigung bei Fehler anzeigen", "Mostra una notifica in caso di errore",
            "Mostrar una notificación en caso de error", "Afficher une notification en cas d'erreur", "Mostrar uma notificação em caso de erro", "إظهار إشعار عند حدوث خطأ",
            "त्रुटि होने पर सूचना दिखाएँ", "ত্রুটি হলে বিজ্ঞপ্তি দেখান", "خرابی کی صورت میں اطلاع دکھائیں", "出错时显示通知")
        Add("Экспорт..",
            "Export..", "Експорт..", "Exportieren..", "Esporta..",
            "Exportar..", "Exporter..", "Exportar..", "تصدير..",
            "निर्यात..", "এক্সপোর্ট..", "ایکسپورٹ..", "导出..")
        Add("Импорт..",
            "Import..", "Імпорт..", "Importieren..", "Importa..",
            "Importar..", "Importer..", "Importar..", "استيراد..",
            "आयात..", "ইম্পোর্ট..", "امپورٹ..", "导入..")
        Add("Экспорт операций по расписанию",
            "Export scheduled operations", "Експорт операцій за розкладом", "Geplante Vorgänge exportieren", "Esporta operazioni pianificate",
            "Exportar operaciones programadas", "Exporter les opérations planifiées", "Exportar operações agendadas", "تصدير العمليات المجدولة",
            "शेड्यूल किए गए ऑपरेशन निर्यात करें", "সময়সূচিবদ্ধ অপারেশন এক্সপোর্ট করুন", "شیڈول شدہ آپریشنز ایکسپورٹ کریں", "导出计划操作")
        Add("Импорт операций по расписанию",
            "Import scheduled operations", "Імпорт операцій за розкладом", "Geplante Vorgänge importieren", "Importa operazioni pianificate",
            "Importar operaciones programadas", "Importer les opérations planifiées", "Importar operações agendadas", "استيراد العمليات المجدولة",
            "शेड्यूल किए गए ऑपरेशन आयात करें", "সময়সূচিবদ্ধ অপারেশন ইম্পোর্ট করুন", "شیڈول شدہ آپریشنز امپورٹ کریں", "导入计划操作")
        Add("Импорт не удался: файл не читается как экспорт операций по расписанию.",
            "Import failed: the file is not a readable export of scheduled operations.", "Імпорт не вдався: файл не читається як експорт операцій за розкладом.", "Import fehlgeschlagen: Die Datei ist kein lesbarer Export geplanter Vorgänge.", "Importazione non riuscita: il file non è un'esportazione leggibile delle operazioni pianificate.",
            "La importación falló: el archivo no es una exportación legible de operaciones programadas.", "Échec de l'importation : le fichier n'est pas une exportation lisible d'opérations planifiées.", "A importação falhou: o arquivo não é uma exportação legível de operações agendadas.", "فشل الاستيراد: الملف ليس تصديرًا قابلًا للقراءة للعمليات المجدولة.",
            "आयात विफल: फ़ाइल शेड्यूल किए गए ऑपरेशन का पढ़ने योग्य निर्यात नहीं है।", "ইম্পোর্ট ব্যর্থ: ফাইলটি সময়সূচিবদ্ধ অপারেশনের পড়ার যোগ্য এক্সপোর্ট নয়।", "امپورٹ ناکام: فائل شیڈول شدہ آپریشنز کی قابلِ مطالعہ ایکسپورٹ نہیں ہے۔", "导入失败：该文件不是可读取的计划操作导出文件。")
        Add("Импортировано операций: {0}. Не импортировано: {1}.",
            "Operations imported: {0}. Not imported: {1}.", "Імпортовано операцій: {0}. Не імпортовано: {1}.", "Importierte Vorgänge: {0}. Nicht importiert: {1}.", "Operazioni importate: {0}. Non importate: {1}.",
            "Operaciones importadas: {0}. No importadas: {1}.", "Opérations importées : {0}. Non importées : {1}.", "Operações importadas: {0}. Não importadas: {1}.", "العمليات المستوردة: {0}. غير المستوردة: {1}.",
            "आयात किए गए ऑपरेशन: {0}। आयात नहीं हुए: {1}।", "ইম্পোর্ট করা অপারেশন: {0}। ইম্পোর্ট হয়নি: {1}।", "امپورٹ شدہ آپریشنز: {0}۔ امپورٹ نہ ہوئے: {1}۔", "已导入的操作：{0}。未导入：{1}。")
        Add("Не удалось записать файл экспорта.",
            "The export file could not be written.", "Не вдалося записати файл експорту.", "Die Exportdatei konnte nicht geschrieben werden.", "Impossibile scrivere il file di esportazione.",
            "No se pudo escribir el archivo de exportación.", "Impossible d'écrire le fichier d'exportation.", "Não foi possível gravar o arquivo de exportação.", "تعذّرت كتابة ملف التصدير.",
            "निर्यात फ़ाइल लिखी नहीं जा सकी।", "এক্সপোর্ট ফাইলটি লেখা যায়নি।", "ایکسپورٹ فائل لکھی نہیں جا سکی۔", "无法写入导出文件。")
        ' Ticket L0299: the fifth action, fill free space with deletion (FileDO) - the editor's controls and note, and the
        ' sentences of the run's outcomes. The product name FileDO stays Latin in every language.
        Add("Заполнение свободного места с удалением (FileDO)",
            "Fill free space with deletion (FileDO)", "Заповнення вільного місця з видаленням (FileDO)", "Freien Speicherplatz füllen und löschen (FileDO)", "Riempi spazio libero con eliminazione (FileDO)",
            "Llenar espacio libre con eliminación (FileDO)", "Remplir l'espace libre avec suppression (FileDO)", "Preencher espaço livre com exclusão (FileDO)", "ملء المساحة الفارغة مع الحذف (FileDO)",
            "खाली जगह भरें और बाद में हटाएं (FileDO)", "খালি জায়গা পূরণ এবং পরে মুছে ফেলা (FileDO)", "خالی جگہ بھریں اور بعد میں حذف کریں (FileDO)", "填充剩余空间并随后删除 (FileDO)")
        Add("Размер временных файлов (МБ)",
            "Chunk file size (MB)", "Розмір тимчасових файлів (МБ)", "Größe der temporären Dateien (MB)", "Dimensione file temporanei (MB)",
            "Tamaño de archivos temporales (MB)", "Taille des fichiers temporaires (Mo)", "Tamanho dos arquivos temporários (MB)", "حجم الملفات المؤقتة (م.ب)",
            "अस्थायी फ़ाइल का आकार (MB)", "অস্থায়ী ফাইলের আকার (MB)", "عارضی فائل کا سائز (MB)", "临时文件块大小 (MB)")
        Add("Свободное место ({0}) будет заполнено временными файлами и затем очищено.",
            "Free space ({0}) will be overwritten with temporary files and then deleted.", "Вільне місце ({0}) буде заповнено тимчасовими файлами та потім очищено.", "Freier Speicherplatz ({0}) wird mit temporären Dateien überschrieben und gelöscht.", "Lo spazio libero ({0}) verrà sovrascritto con file temporanei e poi eliminato.",
            "El espacio libre ({0}) se sobrescribirá con archivos temporales y luego se eliminará.", "L'espace libre ({0}) sera écrasé par des fichiers temporaires puis supprimé.", "O espaço livre ({0}) será sobrescrito com arquivos temporários e depois excluído.", "سيتم ملء المساحة الفارغة ({0}) بملفات مؤقتة ثم حذفها.",
            "खाली स्थान ({0}) अस्थायी फ़ाइलों से भरा जाएगा और फिर हटा दिया जाएगा।", "খালি স্থান ({0}) অস্থায়ী ফাইল দিয়ে পূরণ করা হবে এবং পরে মুছে ফেলা হবে।", "خالی جگہ ({0}) عارضی فائلوں سے بھری جائے گی اور پھر حذف کر دی جائے گی۔", "剩余空间 ({0}) 将写入临时文件并随后删除。")
        Add("Перезапись свободного места на SSD увеличивает износ диска и не гарантирует полное удаление данных.",
            "Overwriting free space on SSDs increases drive wear and does not guarantee complete data erasure.", "Перезапис вільного місця на SSD збільшує зношування диска та не гарантує повне видалення даних.", "Das Überschreiben auf SSDs erhöht den Verschleiß und garantiert kein vollständiges Löschen.", "La sovrascrittura su SSD aumenta l'usura e non garantisce la cancellazione completa dei dati.",
            "Sobrescribir espacio libre en SSD aumenta el desgaste y no garantiza el borrado completo de datos.", "Écraser l'espace libre sur SSD augmente l'usure et ne garantit pas l'effacement complet des données.", "Sobrescrever espaço livre em SSDs aumenta o desgaste e não garante a exclusão completa dos dados.", "تؤدي الكتابة فوق المساحة الفارغة في أقراص SSD إلى زيادة التآكل ولا تضمن محو البيانات بالكامل.",
            "SSD पर खाली स्थान को अधिलेखित करने से डिस्क का घिसाव बढ़ता है और पूर्ण डेटा मिटाने की गारंटी नहीं मिलती है।", "SSD-তে খালি জায়গা ওভাররাইট করলে ডিস্কের ক্ষয় বৃদ্ধি পায় এবং সম্পূর্ণ ডেটা মুছে ফেলার নিশ্চয়তা দেয় না।", "SSD پر خالی جگہ کو دوبارہ لکھنے سے ڈسک کی خرابی میں اضافہ ہوتا ہے اور مکمل ڈیٹا حذف کرنے کی ضمانت نہیں ملتی ہے۔", "在固态硬盘 (SSD) 上覆盖剩余空间会增加磨损，且不能保证数据完全擦除。")
        Add("Для этой операции требуется FileDO. Установите компонент FileDO.",
            "FileDO is required for this operation. Please install the FileDO component.", "Для цієї операції потрібен FileDO. Встановіть компонент FileDO.", "FileDO ist für diese Operation erforderlich. Bitte FileDO-Komponente installieren.", "FileDO è richiesto per questa operazione. Installare il componente FileDO.",
            "Se requiere FileDO para esta operación. Instale el componente FileDO.", "FileDO est requis pour cette opération. Veuillez installer le composant FileDO.", "O FileDO é necessário para esta operação. Instale o componente FileDO.", "يلزم FileDO لهذه العملية. يرجى تثبيت مكون FileDO.",
            "इस ऑपरेशन के लिए FileDO आवश्यक है। कृपया FileDO घटक स्थापित करें।", "এই অপারেশনের জন্য FileDO প্রয়োজন। দয়া করে FileDO উপাদানটি ইনস্টল করুন।", "اس آپریشن کے لیے FileDO درکار ہے۔ براہ کرم FileDO جزو انسٹال کریں۔", "此操作需要 FileDO。请安装 FileDO 组件。")
        Add("Заполнение свободного места работает только с локальным диском или папкой на нём.",
            "Filling free space works only with a local disk or a folder on it.", "Заповнення вільного місця працює лише з локальним диском або папкою на ньому.", "Das Füllen von freiem Speicherplatz funktioniert nur mit einem lokalen Laufwerk oder einem Ordner darauf.", "Il riempimento dello spazio libero funziona solo con un disco locale o una cartella al suo interno.",
            "El llenado del espacio libre solo funciona con un disco local o una carpeta de este.", "Le remplissage de l'espace libre ne fonctionne qu'avec un disque local ou un dossier situé dessus.", "O preenchimento do espaço livre funciona apenas com um disco local ou uma pasta nele.", "يعمل ملء المساحة الفارغة مع قرص محلي أو مجلد عليه فقط.",
            "खाली स्थान भरने की सुविधा केवल स्थानीय डिस्क या उस पर मौजूद फ़ोल्डर के साथ काम करती है।", "খালি জায়গা পূরণ শুধু লোকাল ডিস্ক বা তার ওপরের ফোল্ডারের সঙ্গে কাজ করে।", "خالی جگہ بھرنے کی سہولت صرف مقامی ڈسک یا اس پر موجود فولڈر کے ساتھ کام کرتی ہے۔", "填充剩余空间仅适用于本地磁盘或其上的文件夹。")
        Add("FileDO не найден: установите компонент FileDO",
            "FileDO not found: install the FileDO component", "FileDO не знайдено: встановіть компонент FileDO", "FileDO nicht gefunden: FileDO-Komponente installieren", "FileDO non trovato: installare il componente FileDO",
            "FileDO no encontrado: instale el componente FileDO", "FileDO introuvable : installez le composant FileDO", "FileDO não encontrado: instale o componente FileDO", "لم يتم العثور على FileDO: ثبّت مكوّن FileDO",
            "FileDO नहीं मिला: FileDO घटक स्थापित करें", "FileDO পাওয়া যায়নি: FileDO উপাদানটি ইনস্টল করুন", "FileDO نہیں ملا: FileDO جزو انسٹال کریں", "未找到 FileDO：请安装 FileDO 组件")
        Add("не удалось запустить FileDO: {0}",
            "could not start FileDO: {0}", "не вдалося запустити FileDO: {0}", "FileDO konnte nicht gestartet werden: {0}", "impossibile avviare FileDO: {0}",
            "no se pudo iniciar FileDO: {0}", "impossible de démarrer FileDO : {0}", "não foi possível iniciar o FileDO: {0}", "تعذّر تشغيل FileDO: {0}",
            "FileDO शुरू नहीं हो सका: {0}", "FileDO চালু করা যায়নি: {0}", "FileDO شروع نہیں ہو سکا: {0}", "无法启动 FileDO：{0}")
        Add("FileDO не смог заполнить свободное место: {0}",
            "FileDO could not fill the free space: {0}", "FileDO не зміг заповнити вільне місце: {0}", "FileDO konnte den freien Speicherplatz nicht füllen: {0}", "FileDO non è riuscito a riempire lo spazio libero: {0}",
            "FileDO no pudo llenar el espacio libre: {0}", "FileDO n'a pas pu remplir l'espace libre : {0}", "O FileDO não conseguiu preencher o espaço livre: {0}", "تعذّر على FileDO ملء المساحة الفارغة: {0}",
            "FileDO खाली स्थान नहीं भर सका: {0}", "FileDO খালি জায়গা পূরণ করতে পারেনি: {0}", "FileDO خالی جگہ نہیں بھر سکا: {0}", "FileDO 无法填充剩余空间：{0}")
        Add("FileDO не подтвердил результат заполнения: {0}",
            "FileDO did not confirm the result of the fill: {0}", "FileDO не підтвердив результат заповнення: {0}", "FileDO hat das Ergebnis des Füllens nicht bestätigt: {0}", "FileDO non ha confermato il risultato del riempimento: {0}",
            "FileDO no confirmó el resultado del llenado: {0}", "FileDO n'a pas confirmé le résultat du remplissage : {0}", "O FileDO não confirmou o resultado do preenchimento: {0}", "لم يؤكد FileDO نتيجة الملء: {0}",
            "FileDO ने भरने के परिणाम की पुष्टि नहीं की: {0}", "FileDO পূরণের ফলাফল নিশ্চিত করেনি: {0}", "FileDO نے بھرنے کے نتیجے کی تصدیق نہیں کی: {0}", "FileDO 未确认填充结果：{0}")
        Add("в рабочей папке остались файлы, удалите её вручную: {0}",
            "files are left in the work folder, delete it manually: {0}", "у робочій папці залишилися файли, видаліть її вручну: {0}", "im Arbeitsordner sind Dateien übrig geblieben, löschen Sie ihn manuell: {0}", "nella cartella di lavoro sono rimasti dei file, eliminarla manualmente: {0}",
            "quedaron archivos en la carpeta de trabajo, elimínela manualmente: {0}", "des fichiers restent dans le dossier de travail, supprimez-le manuellement : {0}", "restaram arquivos na pasta de trabalho, exclua-a manualmente: {0}", "بقيت ملفات في مجلد العمل، احذفه يدويًا: {0}",
            "कार्य फ़ोल्डर में फ़ाइलें रह गई हैं, उसे मैन्युअल रूप से हटाएँ: {0}", "কাজের ফোল্ডারে ফাইল রয়ে গেছে, এটি নিজে মুছে ফেলুন: {0}", "ورکنگ فولڈر میں فائلیں رہ گئی ہیں، اسے خود حذف کریں: {0}", "工作文件夹中仍有文件，请手动删除该文件夹：{0}")
        Add("сетевой диск нельзя заполнять: {0}",
            "a network drive cannot be filled: {0}", "мережевий диск не можна заповнювати: {0}", "ein Netzlaufwerk kann nicht gefüllt werden: {0}", "un'unità di rete non può essere riempita: {0}",
            "no se puede llenar una unidad de red: {0}", "un lecteur réseau ne peut pas être rempli : {0}", "uma unidade de rede não pode ser preenchida: {0}", "لا يمكن ملء محرك أقراص الشبكة: {0}",
            "नेटवर्क ड्राइव को भरा नहीं जा सकता: {0}", "নেটওয়ার্ক ড্রাইভ পূরণ করা যায় না: {0}", "نیٹ ورک ڈرائیو کو بھرا نہیں جا سکتا: {0}", "无法填充网络驱动器：{0}")
        Add("свободно перед запуском: {0}, перезаписано: {1}",
            "free before the run: {0}, overwritten: {1}", "вільно перед запуском: {0}, перезаписано: {1}", "frei vor dem Start: {0}, überschrieben: {1}", "libero prima dell'esecuzione: {0}, sovrascritto: {1}",
            "libre antes de la ejecución: {0}, sobrescrito: {1}", "libre avant l'exécution : {0}, écrasé : {1}", "livre antes da execução: {0}, sobrescrito: {1}", "المساحة الفارغة قبل التشغيل: {0}، المكتوب فوقها: {1}",
            "चलाने से पहले खाली: {0}, अधिलेखित: {1}", "চালানোর আগে খালি: {0}, ওভাররাইট করা: {1}", "چلانے سے پہلے خالی: {0}، دوبارہ لکھا گیا: {1}", "运行前可用空间：{0}，已覆盖：{1}")
        Add("{0} ГБ",
            "{0} GB", "{0} ГБ", "{0} GB", "{0} GB",
            "{0} GB", "{0} Go", "{0} GB", "{0} غيغابايت",
            "{0} GB", "{0} GB", "{0} GB", "{0} GB")
        Add("{0} МБ",
            "{0} MB", "{0} МБ", "{0} MB", "{0} MB",
            "{0} MB", "{0} Mo", "{0} MB", "{0} ميغابايت",
            "{0} MB", "{0} MB", "{0} MB", "{0} MB")
        Add("Диск {0}: объём {1}, свободно {2}.",
            "Drive {0}: capacity {1}, free {2}.", "Диск {0}: обсяг {1}, вільно {2}.", "Laufwerk {0}: Kapazität {1}, frei {2}.", "Disco {0}: capacità {1}, libero {2}.",
            "Disco {0}: capacidad {1}, libre {2}.", "Disque {0} : capacité {1}, libre {2}.", "Disco {0}: capacidade {1}, livre {2}.", "القرص {0}: السعة {1}، المتاح {2}.",
            "डिस्क {0}: क्षमता {1}, खाली {2}।", "ডিস্ক {0}: ধারণক্ষমতা {1}, খালি {2}।", "ڈسک {0}: گنجائش {1}، خالی {2}۔", "磁盘 {0}：容量 {1}，可用 {2}。")
        Add("Это системный диск: FileDO оставит свободными не меньше 10 ГБ и не меньше 10 % его объёма.",
            "This is the system drive: FileDO will keep at least 10 GB and at least 10 % of its capacity free.", "Це системний диск: FileDO залишить вільними не менше 10 ГБ і не менше 10 % його обсягу.", "Dies ist das Systemlaufwerk: FileDO lässt mindestens 10 GB und mindestens 10 % seiner Kapazität frei.", "Questo è il disco di sistema: FileDO lascerà liberi almeno 10 GB e almeno il 10 % della sua capacità.",
            "Esta es la unidad del sistema: FileDO dejará libres al menos 10 GB y al menos el 10 % de su capacidad.", "Il s'agit du disque système : FileDO laissera libres au moins 10 Go et au moins 10 % de sa capacité.", "Este é o disco do sistema: o FileDO deixará livres pelo menos 10 GB e pelo menos 10 % da sua capacidade.", "هذا هو قرص النظام: سيُبقي FileDO ما لا يقل عن 10 غيغابايت وما لا يقل عن 10 % من سعته فارغًا.",
            "यह सिस्टम ड्राइव है: FileDO कम से कम 10 GB और उसकी क्षमता का कम से कम 10 % खाली छोड़ देगा।", "এটি সিস্টেম ড্রাইভ: FileDO অন্তত 10 GB এবং এর ধারণক্ষমতার অন্তত 10 % খালি রাখবে।", "یہ سسٹم ڈرائیو ہے: FileDO کم از کم 10 GB اور اس کی گنجائش کا کم از کم 10 % خالی چھوڑے گا۔", "这是系统盘：FileDO 将保留至少 10 GB 且不少于其容量 10 % 的可用空间。")

        ' --- backup of the folder (FileDO), ticket L0298 ---
        Add("Резервная копия папки (FileDO)",
            "Folder backup (FileDO)", "Резервна копія папки (FileDO)", "Ordnersicherung (FileDO)", "Backup della cartella (FileDO)",
            "Copia de seguridad de la carpeta (FileDO)", "Sauvegarde du dossier (FileDO)", "Backup da pasta (FileDO)", "نسخة احتياطية من المجلد (FileDO)",
            "फ़ोल्डर बैकअप (FileDO)", "ফোল্ডার ব্যাকআপ (FileDO)", "فولڈر کا بیک اپ (FileDO)", "文件夹备份 (FileDO)")
        Add("пароль резервной копии не сохранён на этом компьютере: введите его в операции",
            "the backup password is not stored on this PC: enter it in the operation", "пароль резервної копії не збережено на цьому комп'ютері: введіть його в операції", "das Sicherungskennwort ist auf diesem PC nicht gespeichert: geben Sie es in der Operation ein", "la password del backup non è salvata su questo PC: inseritela nell'operazione",
            "la contraseña de la copia de seguridad no está guardada en este equipo: introdúzcala en la operación", "le mot de passe de la sauvegarde n'est pas enregistré sur ce PC : saisissez-le dans l'opération", "a senha do backup não está salva neste computador: digite-a na operação", "كلمة مرور النسخة الاحتياطية غير محفوظة على هذا الكمبيوتر: أدخلها في العملية",
            "बैकअप का पासवर्ड इस कंप्यूटर पर सहेजा नहीं गया है: इसे ऑपरेशन में दर्ज करें", "ব্যাকআপের পাসওয়ার্ড এই কম্পিউটারে সংরক্ষিত নেই: অপারেশনে এটি লিখুন", "بیک اپ کا پاس ورڈ اس کمپیوٹر پر محفوظ نہیں ہے: اسے آپریشن میں درج کریں", "此电脑上未保存备份密码：请在操作中输入")
        Add("установленный FileDO не умеет нумеровать резервные копии: обновите компонент FileDO",
            "the installed FileDO cannot number backups: update the FileDO component", "встановлений FileDO не вміє нумерувати резервні копії: оновіть компонент FileDO", "das installierte FileDO kann Sicherungen nicht nummerieren: aktualisieren Sie die FileDO-Komponente", "il FileDO installato non sa numerare i backup: aggiornate il componente FileDO",
            "el FileDO instalado no puede numerar copias de seguridad: actualice el componente FileDO", "le FileDO installé ne sait pas numéroter les sauvegardes : mettez à jour le composant FileDO", "o FileDO instalado não sabe numerar backups: atualize o componente FileDO", "لا يستطيع FileDO المثبّت ترقيم النسخ الاحتياطية: حدّث مكون FileDO",
            "इंस्टॉल किया गया FileDO बैकअप को क्रमांकित नहीं कर सकता: FileDO घटक अपडेट करें", "ইনস্টল করা FileDO ব্যাকআপে নম্বর দিতে পারে না: FileDO উপাদানটি আপডেট করুন", "انسٹال شدہ FileDO بیک اپ کو نمبر نہیں دے سکتا: FileDO جزو اپ ڈیٹ کریں", "已安装的 FileDO 无法为备份编号：请更新 FileDO 组件")
        Add("установленный FileDO не поддерживает хранение резервных копий по дням: обновите компонент FileDO",
            "the installed FileDO does not support date-based backup retention: update the FileDO component", "встановлений FileDO не підтримує зберігання резервних копій за днями: оновіть компонент FileDO", "das installierte FileDO unterstützt keine tageweise Aufbewahrung von Sicherungen: aktualisieren Sie die FileDO-Komponente", "il FileDO installato non supporta la conservazione dei backup per giorni: aggiornate il componente FileDO",
            "el FileDO instalado no admite la conservación de copias de seguridad por días: actualice el componente FileDO", "le FileDO installé ne prend pas en charge la conservation des sauvegardes par jours : mettez à jour le composant FileDO", "o FileDO instalado não oferece suporte à retenção de backups por dias: atualize o componente FileDO", "لا يدعم FileDO المثبّت الاحتفاظ بالنسخ الاحتياطية حسب الأيام: حدّث مكون FileDO",
            "इंस्टॉल किया गया FileDO दिनों के अनुसार बैकअप सहेजना समर्थित नहीं करता: FileDO घटक अपडेट करें", "ইনস্টল করা FileDO দিন অনুযায়ী ব্যাকআপ সংরক্ষণ সমর্থন করে না: FileDO উপাদানটি আপডেট করুন", "انسٹال شدہ FileDO دنوں کے مطابق بیک اپ محفوظ کرنے کی سہولت نہیں رکھتا: FileDO جزو اپ ڈیٹ کریں", "已安装的 FileDO 不支持按天数保留备份：请更新 FileDO 组件")
        Add("установленный FileDO не поддерживает пропуск символических ссылок в резервных копиях: обновите компонент FileDO",
            "the installed FileDO does not support skipping symbolic links in backups: update the FileDO component", "встановлений FileDO не підтримує пропуск символічних посилань у резервних копіях: оновіть компонент FileDO", "das installierte FileDO unterstützt das Überspringen symbolischer Links in Sicherungen nicht: aktualisieren Sie die FileDO-Komponente", "il FileDO installato non supporta l'esclusione dei collegamenti simbolici nei backup: aggiornate il componente FileDO",
            "el FileDO instalado no admite omitir enlaces simbólicos en las copias de seguridad: actualice el componente FileDO", "le FileDO installé ne prend pas en charge l'ignorance des liens symboliques dans les sauvegardes : mettez à jour le composant FileDO", "o FileDO instalado não oferece suporte a ignorar links simbólicos em backups: atualize o componente FileDO", "لا يدعم FileDO المثبّت تخطي الروابط الرمزية في النسخ الاحتياطية: حدّث مكون FileDO",
            "इंस्टॉल किया गया FileDO बैकअप में सिंबॉलिक लिंक छोड़ना समर्थित नहीं करता: FileDO घटक अपडेट करें", "ইনস্টল করা FileDO ব্যাকআপে সিম্বলিক লিংক এড়িয়ে যাওয়া সমর্থন করে না: FileDO উপাদানটি আপডেট করুন", "انسٹال شدہ FileDO بیک اپ میں علامتی روابط کو نظرانداز کرنے کی سہولت نہیں رکھتا: FileDO جزو اپ ڈیٹ کریں", "已安装的 FileDO 不支持在备份中跳过符号链接：请更新 FileDO 组件")
        Add("установленный FileDO не поддерживает исключение папок и файлов в резервных копиях: обновите компонент FileDO",
            "the installed FileDO does not support excluding folders and files in backups: update the FileDO component", "встановлений FileDO не підтримує виключення папок і файлів у резервних копіях: оновіть компонент FileDO", "das installierte FileDO unterstützt das Ausschließen von Ordnern und Dateien in Sicherungen nicht: aktualisieren Sie die FileDO-Komponente", "il FileDO installato non supporta l'esclusione di cartelle e file nei backup: aggiornate il componente FileDO",
            "el FileDO instalado no admite excluir carpetas y archivos en las copias de seguridad: actualice el componente FileDO", "le FileDO installé ne prend pas en charge l'exclusion de dossiers et de fichiers dans les sauvegardes : mettez à jour le composant FileDO", "o FileDO instalado não oferece suporte à exclusão de pastas e arquivos em backups: atualize o componente FileDO", "لا يدعم FileDO المثبّت استبعاد المجلدات والملفات في النسخ الاحتياطية: حدّث مكون FileDO",
            "इंस्टॉल किया गया FileDO बैकअप में फ़ोल्डर और फ़ाइलें बाहर रखना समर्थित नहीं करता: FileDO घटक अपडेट करें", "ইনস্টল করা FileDO ব্যাকআপে ফোল্ডার এবং ফাইল বাদ দেওয়া সমর্থন করে না: FileDO উপাদানটি আপডেট করুন", "انسٹال شدہ FileDO بیک اپ میں فولڈرز اور فائلوں کو خارج کرنے کی سہولت نہیں رکھتا: FileDO جزو اپ ڈیٹ کریں", "已安装的 FileDO 不支持在备份中排除文件夹和文件：请更新 FileDO 组件")
        Add("FileDO не принимает эту папку для резервной копии, измените операцию: {0}",
            "FileDO does not accept this folder for a backup, change the operation: {0}", "FileDO не приймає цю папку для резервної копії, змініть операцію: {0}", "FileDO akzeptiert diesen Ordner nicht für eine Sicherung, ändern Sie die Operation: {0}", "FileDO non accetta questa cartella per un backup, modificate l'operazione: {0}",
            "FileDO no acepta esta carpeta para una copia de seguridad, cambie la operación: {0}", "FileDO n'accepte pas ce dossier pour une sauvegarde, modifiez l'opération : {0}", "O FileDO não aceita esta pasta para um backup, altere a operação: {0}", "لا يقبل FileDO هذا المجلد للنسخ الاحتياطي، غيّر العملية: {0}",
            "FileDO इस फ़ोल्डर को बैकअप के लिए स्वीकार नहीं करता, ऑपरेशन बदलें: {0}", "FileDO এই ফোল্ডারটি ব্যাকআপের জন্য গ্রহণ করে না, অপারেশনটি পরিবর্তন করুন: {0}", "FileDO اس فولڈر کو بیک اپ کے لیے قبول نہیں کرتا، آپریشن تبدیل کریں: {0}", "FileDO 不接受此文件夹进行备份，请修改操作：{0}")
        Add("FileDO не может сохранять копии в эту папку, измените операцию: {0}",
            "FileDO cannot save copies into this folder, change the operation: {0}", "FileDO не може зберігати копії в цю папку, змініть операцію: {0}", "FileDO kann keine Kopien in diesem Ordner speichern, ändern Sie die Operation: {0}", "FileDO non può salvare copie in questa cartella, modificate l'operazione: {0}",
            "FileDO no puede guardar copias en esta carpeta, cambie la operación: {0}", "FileDO ne peut pas enregistrer de copies dans ce dossier, modifiez l'opération : {0}", "O FileDO não pode salvar cópias nesta pasta, altere a operação: {0}", "لا يستطيع FileDO حفظ النسخ في هذا المجلد، غيّر العملية: {0}",
            "FileDO इस फ़ोल्डर में प्रतियाँ सहेज नहीं सकता, ऑपरेशन बदलें: {0}", "FileDO এই ফোল্ডারে কপি সংরক্ষণ করতে পারে না, অপারেশনটি পরিবর্তন করুন: {0}", "FileDO اس فولڈر میں کاپیاں محفوظ نہیں کر سکتا، آپریشن تبدیل کریں: {0}", "FileDO 无法将副本保存到此文件夹，请修改操作：{0}")
        Add("FileDO не смог сделать резервную копию: {0}",
            "FileDO could not make the backup: {0}", "FileDO не зміг зробити резервну копію: {0}", "FileDO konnte die Sicherung nicht erstellen: {0}", "FileDO non è riuscito a creare il backup: {0}",
            "FileDO no pudo hacer la copia de seguridad: {0}", "FileDO n'a pas pu faire la sauvegarde : {0}", "O FileDO não conseguiu fazer o backup: {0}", "لم يتمكن FileDO من إنشاء النسخة الاحتياطية: {0}",
            "FileDO बैकअप नहीं बना सका: {0}", "FileDO ব্যাকআপ তৈরি করতে পারেনি: {0}", "FileDO بیک اپ نہیں بنا سکا: {0}", "FileDO 未能完成备份：{0}")
        Add("FileDO не подтвердил резервную копию: {0}",
            "FileDO did not confirm the backup: {0}", "FileDO не підтвердив резервну копію: {0}", "FileDO hat die Sicherung nicht bestätigt: {0}", "FileDO non ha confermato il backup: {0}",
            "FileDO no confirmó la copia de seguridad: {0}", "FileDO n'a pas confirmé la sauvegarde : {0}", "O FileDO não confirmou o backup: {0}", "لم يؤكد FileDO النسخة الاحتياطية: {0}",
            "FileDO ने बैकअप की पुष्टि नहीं की: {0}", "FileDO ব্যাকআপ নিশ্চিত করেনি: {0}", "FileDO نے بیک اپ کی تصدیق نہیں کی: {0}", "FileDO 未确认备份：{0}")
        Add("Резервная копия принимает обычные папки, ресурсы SFTP и SMB; Google Drive не поддерживается.",
            "A backup takes ordinary folders, SFTP and SMB resources; Google Drive is not supported.", "Резервна копія приймає звичайні папки, ресурси SFTP та SMB; Google Drive не підтримується.", "Eine Sicherung akzeptiert normale Ordner und SFTP- und SMB-Ressourcen; Google Drive wird nicht unterstützt.", "Un backup accetta cartelle normali e risorse SFTP e SMB; Google Drive non è supportato.",
            "Una copia de seguridad admite carpetas normales y recursos SFTP y SMB; Google Drive no es compatible.", "Une sauvegarde accepte les dossiers ordinaires et les ressources SFTP et SMB ; Google Drive n'est pas pris en charge.", "Um backup aceita pastas comuns e recursos SFTP e SMB; o Google Drive não é compatível.", "تقبل النسخة الاحتياطية المجلدات العادية وموارد SFTP وSMB؛ لا يدعم Google Drive.",
            "बैकअप सामान्य फ़ोल्डर और SFTP तथा SMB संसाधन लेता है; Google Drive समर्थित नहीं है।", "ব্যাকআপ সাধারণ ফোল্ডার এবং SFTP ও SMB রিসোর্স নেয়; Google Drive সমর্থিত নয়।", "بیک اپ عام فولڈر اور SFTP اور SMB وسائل لیتا ہے؛ Google Drive سپورٹڈ نہیں۔", "备份接受普通文件夹以及 SFTP 和 SMB 资源；不支持 Google Drive。")
        Add("Не удалось прочитать полный список папки на сервере: {0}",
            "The complete list of the folder on the server could not be read: {0}", "Не вдалося прочитати повний список папки на сервері: {0}", "Die vollständige Liste des Ordners auf dem Server ließ sich nicht lesen: {0}", "Non è stato possibile leggere l'elenco completo della cartella sul server: {0}",
            "No se pudo leer la lista completa de la carpeta en el servidor: {0}", "La liste complète du dossier sur le serveur n'a pas pu être lue : {0}", "Não foi possível ler a lista completa da pasta no servidor: {0}", "تعذّرت قراءة القائمة الكاملة للمجلد على الخادم: {0}",
            "सर्वर पर फ़ोल्डर की पूरी सूची नहीं पढ़ी जा सकी: {0}", "সার্ভারে ফোল্ডারের সম্পূর্ণ তালিকা পড়া যায়নি: {0}", "سرور پر فولڈر کی مکمل فہرست نہیں پڑھی جا سکی: {0}", "无法读取服务器上文件夹的完整列表：{0}")
        Add("Другая резервная копия работает с этим набором на сервере, повторите попытку позже: {0}",
            "Another backup is working with this set on the server, try again later: {0}", "Інша резервна копія працює з цим набором на сервері, спробуйте пізніше: {0}", "Eine andere Sicherung arbeitet gerade mit diesem Satz auf dem Server, versuchen Sie es später erneut: {0}", "Un altro backup sta lavorando con questo set sul server, riprovate più tardi: {0}",
            "Otra copia de seguridad está trabajando con este conjunto en el servidor, inténtelo más tarde: {0}", "Une autre sauvegarde travaille avec cet ensemble sur le serveur, réessayez plus tard : {0}", "Outro backup está trabalhando com este conjunto no servidor, tente novamente mais tarde: {0}", "نسخة احتياطية أخرى تعمل مع هذه المجموعة على الخادم، حاول لاحقًا: {0}",
            "सर्वर पर इस सेट के साथ कोई और बैकअप काम कर रहा है, बाद में फिर कोशिश करें: {0}", "সার্ভারে এই সেটের সাথে আরেকটি ব্যাকআপ কাজ করছে, পরে আবার চেষ্টা করুন: {0}", "سرور پر اس سیٹ کے ساتھ ایک اور بیک اپ کام کر رہا ہے، بعد میں دوبارہ کوشش کریں: {0}", "另一个备份正在使用服务器上的这个副本集，请稍后重试：{0}")
        Add("Набор копий на сервере изменился во время запуска, повторите попытку позже: {0}",
            "The set of copies on the server changed during the run, try again later: {0}", "Набір копій на сервері змінився під час запуску, спробуйте пізніше: {0}", "Der Satz von Kopien auf dem Server hat sich während des Laufs geändert, versuchen Sie es später erneut: {0}", "L'insieme di copie sul server è cambiato durante l'esecuzione, riprovate più tardi: {0}",
            "El conjunto de copias del servidor cambió durante la ejecución, inténtelo más tarde: {0}", "L'ensemble des copies sur le serveur a changé pendant l'exécution, réessayez plus tard : {0}", "O conjunto de cópias no servidor mudou durante a execução, tente novamente mais tarde: {0}", "تغيّرت مجموعة النسخ على الخادم أثناء التشغيل، حاول لاحقًا: {0}",
            "चलते समय सर्वर पर प्रतियों का सेट बदल गया, बाद में फिर कोशिश करें: {0}", "চলার সময় সার্ভারে কপিগুলোর সেট বদলে গেছে, পরে আবার চেষ্টা করুন: {0}", "چلنے کے دوران سرور پر کاپیز کا سیٹ بدل گیا، بعد میں دوبارہ کوشش کریں: {0}", "运行期间服务器上的副本集发生了变化，请稍后重试：{0}")
        Add("Копия не совпала с созданной после загрузки на сервер: {0}",
            "The copy uploaded to the server did not match the one that was built: {0}", "Копія, завантажена на сервер, не збіглася зі створеною: {0}", "Die auf den Server geladene Kopie stimmte nicht mit der erstellten überein: {0}", "La copia caricata sul server non corrisponde a quella creata: {0}",
            "La copia subida al servidor no coincide con la creada: {0}", "La copie chargée sur le serveur ne correspond pas à celle créée : {0}", "A cópia enviada ao servidor não corresponde à que foi criada: {0}", "لم تتطابق النسخة المرفوعة إلى الخادم مع النسخة المُنشأة: {0}",
            "सर्वर पर अपलोड की गई प्रति बनाई गई प्रति से मेल नहीं खाई: {0}", "সার্ভারে আপলোড করা কপিটি তৈরি কপির সাথে মেলেনি: {0}", "سرور پر اپ لوڈ کی گئی کاپی بنائی گئی کاپی سے مطابق نہیں: {0}", "上传到服务器的副本与生成的副本不一致：{0}")
        Add("Время новой копии на сервере не позже прежней, повторите попытку позже: {0}",
            "The new copy's time on the server is not later than the previous one's, try again later: {0}", "Час нової копії на сервері не пізніше за попередню, спробуйте пізніше: {0}", "Die Zeit der neuen Kopie auf dem Server liegt nicht nach der der vorherigen, versuchen Sie es später erneut: {0}", "L'ora della nuova copia sul server non è successiva a quella precedente, riprovate più tardi: {0}",
            "La hora de la nueva copia en el servidor no es posterior a la anterior, inténtelo más tarde: {0}", "L'heure de la nouvelle copie sur le serveur n'est pas postérieure à celle de la précédente, réessayez plus tard : {0}", "A hora da nova cópia no servidor não é posterior à anterior, tente novamente mais tarde: {0}", "وقت النسخة الجديدة على الخادم ليس بعد وقت النسخة السابقة، حاول لاحقًا: {0}",
            "सर्वर पर नई प्रति का समय पिछली प्रति से बाद का नहीं है, बाद में फिर कोशिश करें: {0}", "সার্ভারে নতুন কপির সময় আগেরটির চেয়ে পরে নয়, পরে আবার চেষ্টা করুন: {0}", "سرور پر نئی کاپی کا وقت پچھلی کاپی سے بعد کا نہیں، بعد میں دوبارہ کوشش کریں: {0}", "新副本在服务器上的时间不晚于前一个，请稍后重试：{0}")
        Add("В папке на сервере уже есть файл с этим именем, не входящий в набор копий: {0}",
            "The folder on the server already holds a file with this name that is not part of the set of copies: {0}", "У папці на сервері вже є файл із цим ім'ям, який не входить до набору копій: {0}", "Im Ordner auf dem Server liegt bereits eine Datei mit diesem Namen, die nicht zum Satz der Kopien gehört: {0}", "Nella cartella sul server esiste già un file con questo nome che non fa parte dell'insieme di copie: {0}",
            "La carpeta del servidor ya contiene un archivo con este nombre que no forma parte del conjunto de copias: {0}", "Le dossier sur le serveur contient déjà un fichier portant ce nom et qui ne fait pas partie de l'ensemble des copies : {0}", "A pasta no servidor já contém um arquivo com esse nome que não faz parte do conjunto de cópias: {0}", "تحتوي المجلد على الخادم بالفعل على ملف بهذا الاسم لا ينتمي إلى مجموعة النسخ: {0}",
            "सर्वर के फ़ोल्डर में इस नाम की एक फ़ाइल पहले से है जो प्रतियों के सेट का हिस्सा नहीं है: {0}", "সার্ভারের ফোল্ডারে ইতিমধ্যে এই নামের একটি ফাইল আছে যা কপিগুলোর সেটের অংশ নয়: {0}", "سرور کے فولڈر میں پہلے سے ہی اس نام کی ایک فائل موجود ہے جو کاپیز کے سیٹ کا حصہ نہیں: {0}", "服务器上的文件夹中已存在同名文件，且它不属于副本集：{0}")
        Add("Новая копия создана, но не заняла своё место на сервере и сохранена как {0}.",
            "The new copy was built but could not take its place on the server, and is kept as {0}.", "Нова копія створена, але не зайняла свого місця на сервері та збережена як {0}.", "Die neue Kopie wurde erstellt, konnte aber ihren Platz auf dem Server nicht einnehmen, und wird als {0} aufbewahrt.", "La nuova copia è stata creata ma non ha potuto prendere il suo posto sul server, e viene conservata come {0}.",
            "La nueva copia se creó pero no pudo ocupar su lugar en el servidor, y se conserva como {0}.", "La nouvelle copie a été créée mais n'a pas pu prendre sa place sur le serveur ; elle est conservée sous {0}.", "A nova cópia foi criada, mas não pôde assumir seu lugar no servidor, e é mantida como {0}.", "أُنشئت النسخة الجديدة لكنها لم تستطع أن تأخذ مكانها على الخادم، وحُفظت باسم {0}.",
            "नई प्रति बन गई, लेकिन वह सर्वर पर अपना स्थान नहीं ले सकी और उसे {0} के रूप में रखा गया है।", "নতুন কপিটি তৈরি হয়েছে, কিন্তু সার্ভারে তার জায়গা নিতে পারেনি এবং তাকে {0} হিসেবে রাখা হয়েছে।", "نئی کاپی بن گئی، لیکن وہ سرور پر اپنی جگہ نہیں لے سکی اور اسے {0} کے طور پر محفوظ رکھا گیا ہے۔", "新副本已生成，但未能归位到服务器上，已保留为 {0}。")
        Add("Не удалось переписать файлы через ресурс: {0}",
            "The files could not be moved through the resource: {0}", "Не вдалося переписати файли через ресурс: {0}", "Die Dateien ließen sich nicht über die Ressource übertragen: {0}", "Non è stato possibile trasferire i file attraverso la risorsa: {0}",
            "No se pudieron transferir los archivos a través del recurso: {0}", "Les fichiers n'ont pas pu être transférés via la ressource : {0}", "Não foi possível transferir os arquivos pelo recurso: {0}", "تعذّر نقل الملفات عبر المورد: {0}",
            "संसाधन के माध्यम से फ़ाइलें नहीं भेजी जा सकीं: {0}", "রিসোর্সের মাধ্যমে ফাইলগুলো স্থানান্তর করা যায়নি: {0}", "وسیلے کے ذریعے فائلیں منتقل نہیں ہو سکیں: {0}", "无法通过该资源传输文件：{0}")
        Add("В источнике есть ссылка, которую резервная копия не обрабатывает: {0}",
            "The source holds a link, which a backup does not follow: {0}", "У джерелі є посилання, яке резервна копія не обробляє: {0}", "Die Quelle enthält einen Link, dem eine Sicherung nicht folgt: {0}", "Nell'origine è presente un collegamento, che un backup non segue: {0}",
            "El origen contiene un enlace, que una copia de seguridad no sigue: {0}", "La source contient un lien, qu'une sauvegarde ne suit pas : {0}", "A origem contém um link, que um backup não segue: {0}", "يحتوي المصدر على رابط لا يتبعه النسخ الاحتياطي: {0}",
            "स्रोत में एक लिंक है, जिसका पालन बैकअप नहीं करता: {0}", "সোর্সে একটি লিংক আছে, যা ব্যাকআপ অনুসরণ করে না: {0}", "سورس میں ایک لنک ہے جس کی پیروی بیک اپ نہیں کرتا: {0}", "来源中包含备份不跟随的链接：{0}")
        Add("В источнике есть имя файла, которое Windows не принимает: {0}",
            "The source holds a file name Windows cannot accept: {0}", "У джерелі є ім'я файлу, яке Windows не приймає: {0}", "Die Quelle enthält einen Dateinamen, den Windows nicht akzeptiert: {0}", "Nell'origine è presente un nome file che Windows non accetta: {0}",
            "El origen contiene un nombre de archivo que Windows no admite: {0}", "La source contient un nom de fichier que Windows n'accepte pas : {0}", "A origem contém um nome de arquivo que o Windows não aceita: {0}", "يحتوي المصدر على اسم ملف لا يقبله Windows: {0}",
            "स्रोत में एक ऐसा फ़ाइल नाम है जिसे Windows स्वीकार नहीं करता: {0}", "সোর্সে এমন একটি ফাইলের নাম আছে যা Windows গ্রহণ করে না: {0}", "سورس میں ایسی فائل کا نام ہے جسے Windows قبول نہیں کرتا: {0}", "来源中包含 Windows 无法接受的文件名：{0}")
        Add("Источник изменился во время записи промежуточной копии: {0}",
            "The source changed while the temporary copy was being written: {0}", "Джерело змінилося під час запису проміжної копії: {0}", "Die Quelle hat sich während des Schreibens der Zwischenkopie geändert: {0}", "L'origine è cambiata mentre la copia temporanea veniva scritta: {0}",
            "El origen cambió mientras se escribía la copia temporal: {0}", "La source a changé pendant l'écriture de la copie temporaire : {0}", "A origem mudou enquanto a cópia temporária era gravada: {0}", "تغيّر المصدر أثناء كتابة النسخة المؤقتة: {0}",
            "अस्थायी प्रति लिखे जाते समय स्रोत बदल गया: {0}", "অস্থায়ী কপি লেখার সময় সোর্স বদলে গেছে: {0}", "عارضی کاپی لکھے جانے کے دوران سورس بدل گیا: {0}", "写入临时副本时来源发生了变化：{0}")
        Add("Не удалось подготовить промежуточную папку на этом компьютере: {0}",
            "The temporary folder could not be prepared on this computer: {0}", "Не вдалося підготувати проміжну папку на цьому комп'ютері: {0}", "Der Zwischenordner ließ sich auf diesem Computer nicht anlegen: {0}", "Non è stato possibile preparare la cartella temporanea su questo computer: {0}",
            "No se pudo preparar la carpeta temporal en este equipo: {0}", "Le dossier temporaire n'a pas pu être préparé sur cet ordinateur : {0}", "Não foi possível preparar a pasta temporária neste computador: {0}", "تعذّرت تهيئة المجلد المؤقت على هذا الكمبيوتر: {0}",
            "इस कंप्यूटर पर अस्थायी फ़ोल्डर तैयार नहीं किया जा सका: {0}", "এই কম্পিউটারে অস্থায়ী ফোল্ডার প্রস্তুত করা যায়নি: {0}", "اس کمپیوٹر پر عارضی فولڈر تیار نہیں ہو سکا: {0}", "无法在这台电脑上准备临时文件夹：{0}")
        Add("Введите пароль для защищённой резервной копии.",
            "Enter a password for the protected backup.", "Введіть пароль для захищеної резервної копії.", "Geben Sie ein Kennwort für die geschützte Sicherung ein.", "Inserite una password per il backup protetto.",
            "Introduzca una contraseña para la copia de seguridad protegida.", "Saisissez un mot de passe pour la sauvegarde protégée.", "Digite uma senha para o backup protegido.", "أدخل كلمة مرور للنسخة الاحتياطية المحمية.",
            "सुरक्षित बैकअप के लिए पासवर्ड दर्ज करें।", "সুরক্ষিত ব্যাকআপের জন্য একটি পাসওয়ার্ড লিখুন।", "محفوظ بیک اپ کے لیے پاس ورڈ درج کریں۔", "请为受保护的备份输入密码。")
        Add("Недопустимый шаблон исключения для резервной копии: {0}",
            "Invalid backup exclude pattern: {0}", "Неприпустимий шаблон виключення для резервної копії: {0}", "Ungültiges Ausschlussmuster für die Sicherung: {0}", "Modello di esclusione non valido per il backup: {0}",
            "Patrón de exclusión no válido para la copia de seguridad: {0}", "Modèle d'exclusion non valide pour la sauvegarde : {0}", "Padrão de exclusão inválido para o backup: {0}", "نمط استبعاد غير صالح للنسخة الاحتياطية: {0}",
            "बैकअप के लिए अमान्य बहिष्करण पैटर्न: {0}", "ব্যাকআপের জন্য অবৈধ বাদ দেওয়ার প্যাটার্ন: {0}", "بیک اپ کے لیے غلط استثنا پیٹرن: {0}", "无效的备份排除模式：{0}")
        Add("Хранить копий",
            "Copies to keep", "Зберігати копій", "Aufzubewahrende Kopien", "Copie da conservare",
            "Copias que conservar", "Copies à conserver", "Cópias a manter", "عدد النسخ المحفوظة",
            "रखी जाने वाली प्रतियाँ", "যতগুলো কপি রাখা হবে", "محفوظ رکھی جانے والی کاپیاں", "保留的副本数")
        Add("Защитить копии паролем (контейнер FileDO)",
            "Protect the copies with a password (FileDO container)", "Захистити копії паролем (контейнер FileDO)", "Kopien mit Kennwort schützen (FileDO-Container)", "Proteggi le copie con una password (contenitore FileDO)",
            "Proteger las copias con contraseña (contenedor FileDO)", "Protéger les copies par mot de passe (conteneur FileDO)", "Proteger as cópias com senha (contêiner FileDO)", "حماية النسخ بكلمة مرور (حاوية FileDO)",
            "प्रतियों को पासवर्ड से सुरक्षित करें (FileDO कंटेनर)", "কপিগুলো পাসওয়ার্ড দিয়ে সুরক্ষিত করুন (FileDO কন্টেইনার)", "کاپیوں کو پاس ورڈ سے محفوظ کریں (FileDO کنٹینر)", "用密码保护副本 (FileDO 容器)")
        Add("Каждый запуск сохраняет папку целиком как следующую копию с номером от 001 до {0}.",
            "Each run saves the whole folder as the next copy, numbered 001 to {0}.", "Кожен запуск зберігає папку цілком як наступну копію з номером від 001 до {0}.", "Jeder Lauf speichert den ganzen Ordner als nächste Kopie, nummeriert von 001 bis {0}.", "Ogni esecuzione salva l'intera cartella come copia successiva, numerata da 001 a {0}.",
            "Cada ejecución guarda la carpeta entera como la copia siguiente, numerada de 001 a {0}.", "Chaque exécution enregistre le dossier entier comme copie suivante, numérotée de 001 à {0}.", "Cada execução salva a pasta inteira como a próxima cópia, numerada de 001 a {0}.", "يحفظ كل تشغيل المجلد كاملًا كنسخة تالية مرقّمة من 001 إلى {0}.",
            "हर रन पूरे फ़ोल्डर को अगली प्रति के रूप में सहेजता है, क्रमांक 001 से {0} तक।", "প্রতিটি রান পুরো ফোল্ডারটি পরবর্তী কপি হিসেবে সংরক্ষণ করে, নম্বর 001 থেকে {0}।", "ہر رن پورے فولڈر کو اگلی کاپی کے طور پر محفوظ کرتا ہے، نمبر 001 سے {0} تک۔", "每次运行将整个文件夹保存为下一个副本，编号 001 至 {0}。")
        Add("Когда набор заполнен, новая копия после проверки заменяет самую старую. Исходная папка не изменяется. Имена копий: {0}.",
            "Once the set is full, the new copy replaces the oldest one after it has been verified. The source folder is not changed. Copy names: {0}.", "Коли набір заповнено, нова копія після перевірки замінює найстаршу. Вихідна папка не змінюється. Імена копій: {0}.", "Ist der Satz voll, ersetzt die neue Kopie nach ihrer Prüfung die älteste. Der Quellordner wird nicht verändert. Namen der Kopien: {0}.", "Quando il set è pieno, la nuova copia, dopo la verifica, sostituisce la più vecchia. La cartella di origine non viene modificata. Nomi delle copie: {0}.",
            "Cuando el conjunto está lleno, la copia nueva sustituye a la más antigua tras verificarse. La carpeta de origen no cambia. Nombres de las copias: {0}.", "Quand le jeu est plein, la nouvelle copie remplace la plus ancienne après vérification. Le dossier source n'est pas modifié. Noms des copies : {0}.", "Quando o conjunto está cheio, a nova cópia substitui a mais antiga depois de verificada. A pasta de origem não é alterada. Nomes das cópias: {0}.", "عندما تمتلئ المجموعة، تحل النسخة الجديدة بعد التحقق منها محل الأقدم. لا يتغير المجلد المصدر. أسماء النسخ: {0}.",
            "सेट भर जाने पर, जाँच के बाद नई प्रति सबसे पुरानी की जगह लेती है। स्रोत फ़ोल्डर नहीं बदलता। प्रतियों के नाम: {0}।", "সেট পূর্ণ হলে, যাচাইয়ের পর নতুন কপি সবচেয়ে পুরোনোটির জায়গা নেয়। উৎস ফোল্ডার বদলায় না। কপির নাম: {0}।", "سیٹ بھر جانے پر، جانچ کے بعد نئی کاپی سب سے پرانی کی جگہ لے لیتی ہے۔ ماخذ فولڈر تبدیل نہیں ہوتا۔ کاپیوں کے نام: {0}۔", "副本集已满时，新副本经验证后替换最旧的副本。源文件夹不会更改。副本名称：{0}。")
        Add("Пароль сохранён на этом компьютере. Оставьте поле пустым, чтобы не менять его. Без пароля копию открыть нельзя.",
            "The password is stored on this PC. Leave the box empty to keep it. A copy cannot be opened without the password.", "Пароль збережено на цьому комп'ютері. Залиште поле порожнім, щоб не змінювати його. Без пароля копію відкрити неможливо.", "Das Kennwort ist auf diesem PC gespeichert. Lassen Sie das Feld leer, um es beizubehalten. Ohne Kennwort lässt sich eine Kopie nicht öffnen.", "La password è salvata su questo PC. Lasciate il campo vuoto per non cambiarla. Senza password la copia non si apre.",
            "La contraseña está guardada en este equipo. Deje el campo vacío para conservarla. Sin la contraseña la copia no se puede abrir.", "Le mot de passe est enregistré sur ce PC. Laissez le champ vide pour le conserver. Sans mot de passe, la copie ne s'ouvre pas.", "A senha está salva neste computador. Deixe o campo vazio para mantê-la. Sem a senha a cópia não pode ser aberta.", "كلمة المرور محفوظة على هذا الكمبيوتر. اترك الحقل فارغًا للإبقاء عليها. لا يمكن فتح النسخة بدون كلمة المرور.",
            "पासवर्ड इस कंप्यूटर पर सहेजा गया है। इसे न बदलने के लिए फ़ील्ड खाली छोड़ें। पासवर्ड के बिना प्रति नहीं खुल सकती।", "পাসওয়ার্ড এই কম্পিউটারে সংরক্ষিত আছে। এটি না বদলাতে ঘরটি খালি রাখুন। পাসওয়ার্ড ছাড়া কপি খোলা যায় না।", "پاس ورڈ اس کمپیوٹر پر محفوظ ہے۔ اسے برقرار رکھنے کے لیے خانہ خالی چھوڑیں۔ پاس ورڈ کے بغیر کاپی نہیں کھل سکتی۔", "密码已保存在此电脑上。保持此框为空即可不更改。没有密码无法打开副本。")
        Add("Пароль хранится только на этом компьютере и не попадает в экспорт настроек. Без пароля копию открыть нельзя.",
            "The password is stored only on this PC and is not part of the settings export. A copy cannot be opened without the password.", "Пароль зберігається лише на цьому комп'ютері й не потрапляє до експорту налаштувань. Без пароля копію відкрити неможливо.", "Das Kennwort wird nur auf diesem PC gespeichert und ist nicht Teil des Einstellungsexports. Ohne Kennwort lässt sich eine Kopie nicht öffnen.", "La password è salvata solo su questo PC e non entra nell'esportazione delle impostazioni. Senza password la copia non si apre.",
            "La contraseña solo se guarda en este equipo y no entra en la exportación de la configuración. Sin la contraseña la copia no se puede abrir.", "Le mot de passe n'est enregistré que sur ce PC et ne fait pas partie de l'export des réglages. Sans mot de passe, la copie ne s'ouvre pas.", "A senha fica salva somente neste computador e não entra na exportação das configurações. Sem a senha a cópia não pode ser aberta.", "تُحفظ كلمة المرور على هذا الكمبيوتر فقط ولا تدخل في تصدير الإعدادات. لا يمكن فتح النسخة بدون كلمة المرور.",
            "पासवर्ड केवल इस कंप्यूटर पर रहता है और सेटिंग्स निर्यात में शामिल नहीं होता। पासवर्ड के बिना प्रति नहीं खुल सकती।", "পাসওয়ার্ড শুধু এই কম্পিউটারে থাকে এবং সেটিংস রপ্তানিতে যায় না। পাসওয়ার্ড ছাড়া কপি খোলা যায় না।", "پاس ورڈ صرف اس کمپیوٹر پر محفوظ رہتا ہے اور ترتیبات کی برآمد میں شامل نہیں ہوتا۔ پاس ورڈ کے بغیر کاپی نہیں کھل سکتی۔", "密码只保存在此电脑上，不会包含在设置导出中。没有密码无法打开副本。")
        Add("Пароль слишком простой: нужно не меньше 8 символов, и не один и тот же символ.",
            "The password is too simple: it needs at least 8 characters, and not one character repeated.", "Пароль надто простий: потрібно щонайменше 8 символів, і не один і той самий символ.", "Das Kennwort ist zu einfach: mindestens 8 Zeichen, und nicht nur ein wiederholtes Zeichen.", "La password è troppo semplice: servono almeno 8 caratteri, e non un solo carattere ripetuto.",
            "La contraseña es demasiado simple: necesita al menos 8 caracteres, y no un solo carácter repetido.", "Le mot de passe est trop simple : il faut au moins 8 caractères, et pas un seul caractère répété.", "A senha é simples demais: são necessários pelo menos 8 caracteres, e não um único caractere repetido.", "كلمة المرور بسيطة جدًا: يلزم 8 أحرف على الأقل، وليس حرفًا واحدًا مكررًا.",
            "पासवर्ड बहुत सरल है: कम से कम 8 अक्षर चाहिए, और एक ही अक्षर दोहराया हुआ नहीं।", "পাসওয়ার্ডটি খুব সহজ: অন্তত 8টি অক্ষর দরকার, এবং একই অক্ষর বারবার নয়।", "پاس ورڈ بہت آسان ہے: کم از کم 8 حروف درکار ہیں، اور ایک ہی حرف بار بار نہیں۔", "密码过于简单：至少需要 8 个字符，且不能是同一字符重复。")
        Add("Не удалось сохранить пароль на этом компьютере. Операция сохранена, но запустится только после того, как пароль будет сохранён.",
            "The password could not be stored on this PC. The operation is saved, but it runs only once the password is stored.", "Не вдалося зберегти пароль на цьому комп'ютері. Операцію збережено, але вона запуститься лише після того, як пароль буде збережено.", "Das Kennwort konnte auf diesem PC nicht gespeichert werden. Die Operation ist gespeichert, läuft aber erst, wenn das Kennwort gespeichert ist.", "Impossibile salvare la password su questo PC. L'operazione è salvata, ma verrà eseguita solo dopo il salvataggio della password.",
            "No se pudo guardar la contraseña en este equipo. La operación está guardada, pero solo se ejecutará cuando la contraseña se haya guardado.", "Le mot de passe n'a pas pu être enregistré sur ce PC. L'opération est enregistrée, mais ne s'exécutera qu'une fois le mot de passe enregistré.", "Não foi possível salvar a senha neste computador. A operação está salva, mas só será executada depois que a senha for salva.", "تعذّر حفظ كلمة المرور على هذا الكمبيوتر. حُفظت العملية، لكنها لن تعمل إلا بعد حفظ كلمة المرور.",
            "इस कंप्यूटर पर पासवर्ड सहेजा नहीं जा सका। ऑपरेशन सहेज लिया गया है, लेकिन पासवर्ड सहेजे जाने के बाद ही चलेगा।", "এই কম্পিউটারে পাসওয়ার্ড সংরক্ষণ করা যায়নি। অপারেশনটি সংরক্ষিত হয়েছে, তবে পাসওয়ার্ড সংরক্ষিত হওয়ার পরেই চলবে।", "اس کمپیوٹر پر پاس ورڈ محفوظ نہیں کیا جا سکا۔ آپریشن محفوظ ہو گیا ہے، لیکن پاس ورڈ محفوظ ہونے کے بعد ہی چلے گا۔", "无法在此电脑上保存密码。操作已保存，但只有在密码保存后才会运行。")
        ' Ticket L0325 D-7: the standalone window shows the feature state and links to its rail page.
        Add("Расписание на этом компьютере включено.",
            "Scheduling on this PC is on.", "Розклад на цьому комп'ютері ввімкнено.", "Die Zeitplanung auf diesem PC ist eingeschaltet.", "La pianificazione su questo PC è attiva.",
            "La programación en este equipo está activada.", "La planification sur ce PC est activée.", "O agendamento neste computador está ativado.", "الجدولة على هذا الكمبيوتر مفعّلة.",
            "इस कंप्यूटर पर शेड्यूल चालू है।", "এই কম্পিউটারে সময়সূচি চালু আছে।", "اس کمپیوٹر پر شیڈول آن ہے۔", "此电脑上的计划已开启。")
        Add("Расписание на этом компьютере выключено.",
            "Scheduling on this PC is off.", "Розклад на цьому комп'ютері вимкнено.", "Die Zeitplanung auf diesem PC ist ausgeschaltet.", "La pianificazione su questo PC è disattivata.",
            "La programación en este equipo está desactivada.", "La planification sur ce PC est désactivée.", "O agendamento neste computador está desativado.", "الجدولة على هذا الكمبيوتر متوقفة.",
            "इस कंप्यूटर पर शेड्यूल बंद है।", "এই কম্পিউটারে সময়সূচি বন্ধ আছে।", "اس کمپیوٹر پر شیڈول بند ہے۔", "此电脑上的计划已关闭。")
        Add("Изменить в настройках менеджера",
            "Change in the manager settings", "Змінити в налаштуваннях менеджера", "In den Manager-Einstellungen ändern", "Modifica nelle impostazioni del manager",
            "Cambiar en la configuración del Manager", "Modifier dans les paramètres du Manager", "Alterar nas configurações do Manager", "التغيير في إعدادات المدير",
            "मैनेजर सेटिंग्स में बदलें", "ম্যানেজার সেটিংসে বদলান", "مینیجر کی ترتیبات میں تبدیل کریں", "在管理器设置中更改")
        ' Ticket L0346: dated backup retention, monthly-first preservation and skip-links.
        Add("Хранение копий",
            "Retention", "Зберігання копій", "Aufbewahrung", "Conservazione",
            "Retención", "Conservation", "Retenção", "الاحتفاظ بالنسخ",
            "अवधारण", "সংরক্ষণ", "برقراری", "保留策略")
        Add("Хранить последних копий (по номеру)",
            "Keep last N numbered copies", "Зберігати останніх копій (за номером)", "Letzte N nummerierte Kopien behalten", "Mantieni le ultime N copie numerate",
            "Conservar las últimas N copias numeradas", "Conserver les N dernières copies numérotées", "Manter as últimas N cópias numeradas", "الاحتفاظ بآخر N نسخ مرقّمة",
            "अंतिम N क्रमांकित प्रतियाँ रखें", "শেষ N টি নম্বরযুক্ত কপি রাখুন", "آخری N نمبر والی کاپیاں رکھیں", "保留最近 N 个编号副本")
        Add("Хранить за последние дни (по дате)",
            "Keep copies for N days (dated)", "Зберігати за останні дні (за датою)", "Kopien für N Tage behalten (datiert)", "Mantieni le copie per N giorni (con data)",
            "Conservar copias durante N días (con fecha)", "Conserver les copies pendant N jours (datées)", "Manter cópias dos últimos N dias (por data)", "الاحتفاظ بالنسخ لمدة N أيام (بالتاريخ)",
            "N दिनों की प्रतियाँ रखें (दिनांकित)", "N দিনের কপি রাখুন (তারিখসহ)", "N دنوں کی کاپیاں رکھیں (تاریخ کے ساتھ)", "按日期保留最近 N 天副本")
        Add("Хранить за дней",
            "Keep for days", "Зберігати за днів", "Tage aufbewahren", "Mantieni per giorni",
            "Conservar días", "Conserver pendant (jours)", "Manter por dias", "الاحتفاظ بالأيام",
            "दिनों तक रखें", "যত দিন রাখা হবে", "دنوں تک رکھیں", "保留天数")
        Add("Всегда сохранять первую копию каждого месяца",
            "Always keep the first copy of each month", "Завжди зберігати першу копію кожного місяця", "Erste Kopie jedes Monats immer behalten", "Mantieni sempre la prima copia di ogni mese",
            "Conservar siempre la primera copia de cada mes", "Toujours conserver la première copie de chaque mois", "Sempre manter a primeira cópia de cada mês", "الاحتفاظ دائمًا بأول نسخة من كل شهر",
            "हर महीने की पहली प्रति हमेशा रखें", "প্রতি মাসের প্রথম কপি সবসময় রাখুন", "ہر ماہ کی پہلی کاپی ہمیشہ رکھیں", "始终保留每月的第一个副本")
        Add("Пропускать символические ссылки и точки соединения",
            "Skip symbolic links and junctions", "Пропускати символічні посилання й точки з'єднання", "Symbolische Links und Abzweigungen überspringen", "Salta collegamenti simbolici e giunzioni",
            "Omitir enlaces simbólicos y puntos de unión", "Ignorer les liens symboliques et jonctions", "Ignorar links simbólicos e junções", "تخطي الروابط الرمزية ونقاط الوصل",
            "प्रतीकात्मक लिंक और जंक्शन छोड़ें", "সিম্বলিক লিংক ও জাংশন এড়িয়ে যান", "سمبولک لنکس اور جنکشنز چھوڑ دیں", "跳过符号链接和连接点")
        Add("Каждый запуск сохраняет папку целиком с датой в имени файла. Копии старше {0} дн. удаляются после проверки новой копии.",
            "Each run saves the whole folder with the date in the file name. Copies older than {0} days are removed after the new copy is verified.",
            "Кожен запуск зберігає папку цілком із датою в імені файлу. Копії, старіші за {0} дн., видаляються після перевірки нової копії.",
            "Jeder Lauf speichert den ganzen Ordner mit Datum im Dateinamen. Kopien älter als {0} Tage werden nach Prüfung der neuen Kopie entfernt.",
            "Ogni esecuzione salva l'intera cartella con la data nel nome del file. Le copie più vecchie di {0} giorni vengono rimosse dopo la verifica della nuova copia.",
            "Cada ejecución guarda la carpeta entera con la fecha en el nombre. Las copias anteriores a {0} días se eliminan tras verificar la nueva copia.",
            "Chaque exécution enregistre le dossier entier avec la date dans le nom du fichier. Les copies de plus de {0} jours sont supprimées après vérification de la nouvelle copie.",
            "Cada execução salva a pasta inteira com a data no nome do arquivo. Cópias com mais de {0} dias são removidas após verificar a nova cópia.",
            "يحفظ كل تشغيل المجلد كاملًا مع التاريخ في اسم الملف. تُزال النسخ الأقدم من {0} يومًا بعد التحقق من النسخة الجديدة.",
            "हर रन पूरे फ़ोल्डर को फ़ाइल नाम में दिनांक के साथ सहेजता है। नई प्रति की जाँच के बाद {0} दिन से पुरानी प्रतियाँ हटा दी जाती हैं।",
            "প্রতিটি রান ফাইলের নামে তারিখসহ পুরো ফোল্ডার সংরক্ষণ করে। নতুন কপি যাচাইয়ের পর {0} দিনের পুরোনো কপি সরানো হয়।",
            "ہر رن پورے فولڈر کو فائل کے نام میں تاریخ کے ساتھ محفوظ کرتا ہے۔ نئی کاپی کی تصدیق کے بعد {0} دن سے پرانی کاپیاں ہٹا دی جاتی ہیں۔",
            "每次运行将整个文件夹以带日期的文件名保存。新副本验证后，将删除超过 {0} 天的旧副本。")
        Add("Самая ранняя копия каждого календарного месяца сохраняется бессрочно.",
            "The earliest copy of each calendar month is kept indefinitely.",
            "Найперша копія кожного календарного місяця зберігається безстроково.",
            "Die früheste Kopie jedes Kalendermonats wird unbegrenzt aufbewahrt.",
            "La prima copia di ogni mese solare viene conservata senza scadenza.",
            "La copia más antigua de cada mes natural se conserva indefinidamente.",
            "La copie la plus ancienne de chaque mois civil est conservée sans limite de durée.",
            "A cópia mais antiga de cada mês do calendário é mantida por tempo indeterminado.",
            "يُحتفظ بأقدم نسخة من كل شهر ميلادي دون انتهاء صلاحية.",
            "प्रत्येक कैलेंडर माह की सबसे पहली प्रति अनिश्चित काल तक रखी जाती है।",
            "প্রতিটি ক্যালেন্ডার মাসের প্রথম কপি অনির্দিষ্টকালের জন্য রাখা হয়।",
            "ہر کیلنڈر ماہ کی سب سے پہلی کاپی غیر معینہ مدت تک رکھی جاتی ہے۔",
            "每个日历月最早的副本将无限期保留。")
        Add("Исходная папка не изменяется. Имена копий: {0}.",
            "The source folder is not changed. Copy names: {0}.",
            "Вихідна папка не змінюється. Імена копій: {0}.",
            "Der Quellordner wird nicht verändert. Namen der Kopien: {0}.",
            "La cartella di origine non viene modificata. Nomi delle copie: {0}.",
            "La carpeta de origen no cambia. Nombres de las copias: {0}.",
            "Le dossier source n'est pas modifié. Noms des copies : {0}.",
            "A pasta de origem não é alterada. Nomes das cópias: {0}.",
            "لا يتغير المجلد المصدر. أسماء النسخ: {0}.",
            "स्रोत फ़ोल्डर नहीं बदलता। प्रतियों के नाम: {0}।",
            "উৎস ফোল্ডার বদলায় না। কপির নাম: {0}।",
            "ماخذ فولڈر تبدیل نہیں ہوتا۔ کاپیوں کے نام: {0}۔",
            "源文件夹不会更改。副本名称：{0}。")
        Add("Символические ссылки и точки соединения пропускаются и записываются в журнал.",
            "Symbolic links and junctions are skipped and recorded in the journal.",
            "Символічні посилання й точки з'єднання пропускаються і записуються в журнал.",
            "Symbolische Links und Abzweigungen werden übersprungen und im Protokoll vermerkt.",
            "I collegamenti simbolici e le giunzioni vengono saltati e registrati nel giornale.",
            "Los enlaces simbólicos y puntos de unión se omiten y se registran en el diario.",
            "Les liens symboliques et jonctions sont ignorés et consignés dans le journal.",
            "Links simbólicos e junções são ignorados e registrados no diário.",
            "يتم تخطي الروابط الرمزية ونقاط الوصل وتسجيلها في السجل.",
            "प्रतीकात्मक लिंक और जंक्शन छोड़े जाते हैं और जर्नल में दर्ज होते हैं।",
            "সিম্বলিক লিংক ও জাংশন এড়িয়ে যাওয়া হয় এবং জার্নালে লেখা হয়।",
            "سمبولک لنکس اور جنکشنز کو چھوڑ دیا جاتا ہے اور جرنل میں درج کیا جاتا ہے۔",
            "符号链接和连接点将被跳过并记录到日志中。")
        Add("за {0} дн. + 1-я в месяце: сохранено {1}, удалено {2}, месячных {3}",
            "for {0} days + 1st of month: kept {1}, retired {2}, monthly {3}",
            "за {0} дн. + 1-ша за місяць: збережено {1}, видалено {2}, місячних {3}",
            "für {0} Tage + 1. des Monats: behalten {1}, entfernt {2}, monatlich {3}",
            "per {0} giorni + 1ª del mese: conservate {1}, rimosse {2}, mensili {3}",
            "durante {0} días + 1.ª del mes: conservadas {1}, retiradas {2}, mensuales {3}",
            "sur {0} jours + 1re du mois : conservées {1}, retirées {2}, mensuelles {3}",
            "por {0} dias + 1ª do mês: mantidas {1}, removidas {2}, mensais {3}",
            "لمدة {0} يومًا + الأولى في الشهر: محفوظة {1}، مزالة {2}، شهرية {3}",
            "{0} दिनों के लिए + माह की पहली: रखी {1}, हटाई {2}, मासिक {3}",
            "{0} দিনের জন্য + মাসের প্রথম: রাখা {1}, সরানো {2}, মাসিক {3}",
            "{0} دنوں کے لیے + ماہ کی پہلی: رکھی گئیں {1}، ہٹائی گئیں {2}، ماہانہ {3}",
            "{0} 天 + 每月首个：保留 {1}，清理 {2}，月度 {3}")
        Add("за {0} дн.: сохранено {1}, удалено {2}",
            "for {0} days: kept {1}, retired {2}",
            "за {0} дн.: збережено {1}, видалено {2}",
            "für {0} Tage: behalten {1}, entfernt {2}",
            "per {0} giorni: conservate {1}, rimosse {2}",
            "durante {0} días: conservadas {1}, retiradas {2}",
            "sur {0} jours : conservées {1}, retirées {2}",
            "por {0} dias: mantidas {1}, removidas {2}",
            "لمدة {0} يومًا: محفوظة {1}، مزالة {2}",
            "{0} दिनों के लिए: रखी {1}, हटाई {2}",
            "{0} দিনের জন্য: রাখা {1}, সরানো {2}",
            "{0} دنوں کے لیے: رکھی گئیں {1}، ہٹائی گئیں {2}",
            "{0} 天：保留 {1}，清理 {2}")
        Add("копия {0}, заменена {1}",
            "copy {0}, replaced {1}", "копія {0}, замінена {1}", "Kopie {0}, ersetzt {1}", "copia {0}, sostituita {1}",
            "copia {0}, reemplazada {1}", "copie {0}, remplacée {1}", "cópia {0}, substituída {1}", "نسخة {0}، استُبدلت {1}",
            "प्रति {0}, बदली गई {1}", "কপি {0}, প্রতিস্থাপিত {1}", "کاپی {0}، تبدیل شدہ {1}", "副本 {0}，已替换 {1}")
        Add("копия {0}",
            "copy {0}", "копія {0}", "Kopie {0}", "copia {0}",
            "copia {0}", "copie {0}", "cópia {0}", "نسخة {0}",
            "प्रति {0}", "কপি {0}", "کاپی {0}", "副本 {0}")
        ' L0351: the canonical name of the app.schedule record the rail's operations row draws (ICON-SET rule 1).
        ' The viewer's settings table registers the key too; the Share Manager does not link that table, so the
        ' row's meaning is named here for the Companion's names test. The wording is the catalog's record.
        Add("Операции по расписанию",
            "Scheduled operations", "Операції за розкладом", "Geplante Vorgänge", "Operazioni pianificate",
            "Operaciones programadas", "Opérations planifiées", "Operações agendadas", "العمليات المجدولة",
            "शेड्यूल किए गए ऑपरेशन", "নির্ধারিত অপারেশন", "شیڈولڈ آپریشنز", "计划操作")
        Add("Включена",
            "Enabled", "Увімкнено", "Aktiviert", "Attiva",
            "Activada", "Activée", "Ativada", "مفعّلة",
            "सक्रिय", "সক্রিয়", "فعال", "已启用")
        Add("Журнал",
            "History", "Журнал", "Verlauf", "Cronologia",
            "Historial", "Historique", "Histórico", "السجل",
            "इतिहास", "ইতিহাস", "تاریخچہ", "历史记录")
        Add("Операций по расписанию пока нет.",
            "No scheduled operations yet.", "Операцій за розкладом поки немає.", "Noch keine geplanten Vorgänge.", "Nessuna operazione pianificata.",
            "Aún no hay operaciones programadas.", "Aucune opération planifiée pour le moment.", "Ainda não há operações agendadas.", "لا توجد عمليات مجدولة بعد.",
            "अभी कोई शेड्यूल किया गया ऑपरेशन नहीं है।", "এখনও কোনো নির্ধারিত অপারেশন নেই।", "ابھی تک کوئی شیڈولڈ آپریشن نہیں ہے۔", "尚无计划操作。")
        Add("Создайте первую: что копировать, куда и когда.",
            "Create the first one: what to copy, where to and when.", "Створіть першу: що копіювати, куди й коли.", "Erstellen Sie den ersten: was, wohin und wann kopiert werden soll.", "Crea la prima: cosa copiare, dove e quando.",
            "Cree la primera: qué copiar, dónde y cuándo.", "Créez la première : quoi copier, où et quand.", "Crie a primeira: o que copiar, para onde e quando.", "أنشئ العملية الأولى: ماذا تنسخ، وإلى أين، ومتى.",
            "पहला बनाएँ: क्या कॉपी करना है, कहाँ और कब।", "প্রথমটি তৈরি করুন: কী কপি করবেন, কোথায় এবং কখন।", "پہلا بنائیں: کیا کاپی کرنا ہے، کہاں اور کب۔", "创建第一个操作：复制什么、复制到哪里以及何时运行。")
        Add("Выполнить сейчас все включённые операции?",
            "Run all enabled operations now?", "Виконати зараз усі ввімкнені операції?", "Alle aktivierten Vorgänge jetzt ausführen?", "Eseguire ora tutte le operazioni attive?",
            "¿Ejecutar ahora todas las operaciones activadas?", "Exécuter maintenant toutes les opérations activées ?", "Executar agora todas as operações ativadas?", "هل تريد تشغيل جميع العمليات المفعّلة الآن؟",
            "क्या सभी सक्रिय ऑपरेशन अभी चलाएँ?", "সব সক্রিয় অপারেশন কি এখনই চালাবেন?", "کیا تمام فعال آپریشنز ابھی چلائیں؟", "立即运行所有已启用的操作吗？")
        Add("Копирование, перенос и резервные копии, которые программа выполняет сама по расписанию.",
            "Copying, moving and backups the program runs by itself on a schedule.", "Копіювання, перенесення та резервні копії, які програма виконує сама за розкладом.", "Kopieren, Verschieben und Sicherungen, die das Programm selbstständig nach Zeitplan ausführt.", "Copia, spostamento e backup eseguiti automaticamente dal programma secondo una pianificazione.",
            "Copia, traslado y copias de seguridad que el programa ejecuta automáticamente según un horario.", "Copie, déplacement et sauvegardes que le programme exécute automatiquement selon un calendrier.", "Cópia, movimentação e backups que o programa executa sozinho conforme um agendamento.", "عمليات النسخ والنقل والنسخ الاحتياطي التي ينفذها البرنامج تلقائيًا وفق جدول زمني.",
            "कॉपी, मूव और बैकअप जिन्हें प्रोग्राम शेड्यूल के अनुसार स्वयं चलाता है।", "কপি, সরানো এবং ব্যাকআপ যা প্রোগ্রাম সময়সূচী অনুযায়ী নিজেই চালায়।", "کاپی، منتقلی اور بیک اپ جو پروگرام شیڈول کے مطابق خود چلاتا ہے۔", "程序按计划自动执行的复制、移动和备份操作。")
        ' --- 14-A4: journal durations (structure/sm-scheduled.md 9, rows 32, 33) ---
        ' Row 32 «{0} с» exists only in the viewer's Localization.Dialogs.vb, which the Share Manager does not link: added here.
        Add("{0} с",
            "{0} s", "{0} с", "{0} s", "{0} s",
            "{0} s", "{0} s", "{0} s", "{0} ث",
            "{0} सेकंड", "{0} সেকেন্ড", "{0} سیکنڈ", "{0} 秒")
        Add("{0} мин {1} с",
            "{0} min {1} s", "{0} хв {1} с", "{0} Min. {1} s", "{0} min {1} s",
            "{0} min {1} s", "{0} min {1} s", "{0} min {1} s", "{0} د {1} ث",
            "{0} मिनट {1} सेकंड", "{0} মিনিট {1} সেকেন্ড", "{0} منٹ {1} سیکنڈ", "{0} 分钟 {1} 秒")
        ' --- 14-A1: page model (structure/sm-scheduled.md 9, rows 3, 5-8, 11, 19, 20, 44; mockup review item 2) ---
        Add("Операций: {0} - включено: {1} - выполняется: {2} - с ошибкой: {3} - следующая: {4}",
            "Operations: {0} - enabled: {1} - running: {2} - failed: {3} - next: {4}", "Операцій: {0} - увімкнено: {1} - виконується: {2} - з помилкою: {3} - наступна: {4}", "Vorgänge: {0} - aktiviert: {1} - laufend: {2} - mit Fehler: {3} - nächster: {4}", "Operazioni: {0} - abilitate: {1} - in esecuzione: {2} - con errore: {3} - prossima: {4}",
            "Operaciones: {0} - habilitadas: {1} - en curso: {2} - con error: {3} - próxima: {4}", "Opérations : {0} - activées : {1} - en cours : {2} - en erreur : {3} - prochaine : {4}", "Operações: {0} - ativadas: {1} - em execução: {2} - com erro: {3} - próxima: {4}", "العمليات: {0} - المفعّلة: {1} - قيد التنفيذ: {2} - بها خطأ: {3} - التالية: {4}",
            "ऑपरेशन: {0} - चालू: {1} - चल रहे: {2} - त्रुटि वाले: {3} - अगला: {4}", "অপারেশন: {0} - চালু: {1} - চলছে: {2} - ত্রুটিসহ: {3} - পরবর্তী: {4}", "آپریشنز: {0} - فعال: {1} - جاری: {2} - خرابی والے: {3} - اگلا: {4}", "操作：{0} - 已启用：{1} - 运行中：{2} - 出错：{3} - 下一次：{4}")
        Add("{0} - операций: {1} - следующая: {2}",
            "{0} - operations: {1} - next: {2}", "{0} - операцій: {1} - наступна: {2}", "{0} - Vorgänge: {1} - nächster: {2}", "{0} - operazioni: {1} - prossima: {2}",
            "{0} - operaciones: {1} - próxima: {2}", "{0} - opérations : {1} - prochaine : {2}", "{0} - operações: {1} - próxima: {2}", "{0} - العمليات: {1} - التالية: {2}",
            "{0} - ऑपरेशन: {1} - अगला: {2}", "{0} - অপারেশন: {1} - পরবর্তী: {2}", "{0} - آپریشنز: {1} - اگلا: {2}", "{0} - 操作：{1} - 下一次：{2}")
        Add("{0} - операций нет",
            "{0} - no operations", "{0} - операцій немає", "{0} - keine Vorgänge", "{0} - nessuna operazione",
            "{0} - sin operaciones", "{0} - aucune opération", "{0} - nenhuma operação", "{0} - لا توجد عمليات",
            "{0} - कोई ऑपरेशन नहीं", "{0} - কোনো অপারেশন নেই", "{0} - کوئی آپریشن نہیں", "{0} - 没有操作")
        Add("включено",
            "on", "увімкнено", "ein", "attivato",
            "activado", "activé", "ligado", "مفعّل",
            "चालू", "চালু", "فعال", "已开启")
        Add("приостановлено",
            "paused", "призупинено", "pausiert", "sospeso",
            "en pausa", "suspendu", "pausado", "متوقف مؤقتًا",
            "रुका हुआ", "বিরতিতে", "موقوف", "已暂停")
        Add("Механизм выполнения не запущен. Закройте программу {0} и откройте её снова.",
            "The run engine has not started. Close {0} and open it again.", "Механізм виконання не запущено. Закрийте програму {0} і відкрийте її знову.", "Die Ausführung ist nicht gestartet. Schließen Sie {0} und öffnen Sie das Programm erneut.", "Il motore di esecuzione non è avviato. Chiudere {0} e riaprire il programma.", "El motor de ejecución no se ha iniciado. Cierre {0} y vuelva a abrirlo.", "Le moteur d'exécution n'est pas démarré. Fermez {0} et rouvrez le programme.", "O mecanismo de execução não foi iniciado. Feche o programa {0} e abra-o novamente.", "محرك التنفيذ لم يبدأ. أغلق البرنامج {0} ثم افتحه من جديد.", "चलाने वाला तंत्र शुरू नहीं हुआ है। {0} बंद करके फिर से खोलें।", "চালানোর ব্যবস্থা চালু হয়নি। {0} বন্ধ করে আবার খুলুন।", "چلانے والا نظام شروع نہیں ہوا۔ {0} بند کر کے دوبارہ کھولیں۔", "执行引擎未启动。请关闭 {0} 后重新打开。")
        Add("Запуск был пропущен после последнего успешного.",
            "A run was skipped after the last successful one.", "Запуск було пропущено після останнього успішного.", "Seit der letzten erfolgreichen Ausführung wurde eine Ausführung übersprungen.", "Un'esecuzione è stata saltata dopo l'ultima riuscita.",
            "Se omitió una ejecución después de la última correcta.", "Une exécution a été ignorée depuis la dernière réussie.", "Uma execução foi ignorada depois da última bem-sucedida.", "تم تخطي تشغيل بعد آخر تشغيل ناجح.",
            "पिछले सफल रन के बाद एक रन छूट गया।", "শেষ সফল রানের পরে একটি রান বাদ পড়েছে।", "پچھلے کامیاب رن کے بعد ایک رن چھوٹ گیا۔", "上次成功运行之后有一次运行被跳过。")
        Add("Нет операций для экспорта.",
            "There are no operations to export.", "Немає операцій для експорту.", "Es gibt keine Vorgänge zum Exportieren.", "Non ci sono operazioni da esportare.",
            "No hay operaciones para exportar.", "Aucune opération à exporter.", "Não há operações para exportar.", "لا توجد عمليات للتصدير.",
            "निर्यात के लिए कोई ऑपरेशन नहीं है।", "রপ্তানির জন্য কোনো অপারেশন নেই।", "برآمد کے لیے کوئی آپریشن نہیں ہے۔", "没有可导出的操作。")
        Add("Резервная копия",
            "Backup", "Резервна копія", "Sicherung", "Backup",
            "Copia de seguridad", "Sauvegarde", "Backup", "نسخة احتياطية",
            "बैकअप", "ব্যাকআপ", "بیک اپ", "备份")
        Add("Заполнение места",
            "Fill space", "Заповнення місця", "Platz füllen", "Riempimento spazio",
            "Relleno de espacio", "Remplissage de l'espace", "Preenchimento de espaço", "ملء المساحة",
            "स्थान भरना", "জায়গা পূরণ", "جگہ بھرنا", "填充空间")
        ' --- FMSWIN-0403 slice 14-B: window W2 and page `scheduled` (structure/sm-scheduled.md 9) ---
        Add("Файловые операции, которые программа {0} выполняет сама по расписанию: что запускается, когда и чем закончился последний запуск.",
            "File operations {0} runs by itself on a schedule: what runs, when, and how the last run ended.", "Файлові операції, які програма {0} виконує сама за розкладом: що запускається, коли і чим закінчився останній запуск.", "Dateivorgänge, die {0} selbst nach Zeitplan ausführt: was läuft, wann und wie die letzte Ausführung endete.", "Operazioni sui file che {0} esegue da solo secondo la pianificazione: cosa viene avviato, quando e come è terminata l'ultima esecuzione.", "Operaciones de archivos que {0} ejecuta por sí solo según la programación: qué se ejecuta, cuándo y cómo terminó la última ejecución.", "Opérations sur les fichiers que {0} exécute seul selon la planification : ce qui s'exécute, quand, et comment s'est terminée la dernière exécution.", "Operações de arquivos que o programa {0} executa sozinho conforme o agendamento: o que é executado, quando e como terminou a última execução.", "عمليات الملفات التي ينفذها البرنامج {0} بنفسه وفق الجدول: ما الذي يعمل، ومتى، وكيف انتهى آخر تشغيل.", "फ़ाइल ऑपरेशन जिन्हें {0} शेड्यूल के अनुसार खुद चलाता है: क्या चलता है, कब, और पिछला रन कैसे समाप्त हुआ।", "ফাইল অপারেশন যা {0} নিজেই সময়সূচি অনুযায়ী চালায়: কী চলে, কখন, এবং শেষ রান কীভাবে শেষ হয়েছে।", "فائل آپریشنز جو {0} خود شیڈول کے مطابق چلاتا ہے: کیا چلتا ہے، کب، اور پچھلا رن کیسے ختم ہوا۔", "{0} 按计划自行执行的文件操作：运行什么、何时运行，以及上次运行的结果。")
        Add("Расписание на этом компьютере",
            "Schedule on this computer", "Розклад на цьому комп'ютері", "Zeitplan auf diesem Computer", "Pianificazione su questo computer",
            "Programación en este equipo", "Planification sur cet ordinateur", "Agendamento neste computador", "الجدولة على هذا الكمبيوتر",
            "इस कंप्यूटर पर शेड्यूल", "এই কম্পিউটারে সময়সূচি", "اس کمپیوٹر پر شیڈول", "此计算机上的计划")
        Add("Расписание не работает",
            "The schedule is not working", "Розклад не працює", "Der Zeitplan funktioniert nicht", "La pianificazione non funziona",
            "La programación no funciona", "La planification ne fonctionne pas", "O agendamento não está funcionando", "الجدولة لا تعمل",
            "शेड्यूल काम नहीं कर रहा", "সময়সূচি কাজ করছে না", "شیڈول کام نہیں کر رہا", "计划未在运行")
        Add("Автоматические запуски не выполняются, пока расписание не возобновлено. Запуск вручную остаётся доступным.",
            "Automatic runs do not take place until the schedule is resumed. Running by hand stays available.", "Автоматичні запуски не виконуються, доки розклад не відновлено. Запуск вручну залишається доступним.", "Automatische Ausführungen finden erst statt, wenn der Zeitplan fortgesetzt wird. Manuelles Ausführen bleibt möglich.", "Le esecuzioni automatiche non avvengono finché la pianificazione non viene ripresa. L'avvio manuale resta disponibile.",
            "Las ejecuciones automáticas no se realizan hasta que se reanude la programación. La ejecución manual sigue disponible.", "Les exécutions automatiques n'ont pas lieu tant que la planification n'est pas reprise. L'exécution manuelle reste possible.", "As execuções automáticas não acontecem até que o agendamento seja retomado. A execução manual continua disponível.", "لا تتم عمليات التشغيل التلقائية حتى تُستأنف الجدولة. يبقى التشغيل اليدوي متاحًا.",
            "जब तक शेड्यूल फिर से शुरू नहीं होता, स्वचालित रन नहीं होते। हाथ से चलाना उपलब्ध रहता है।", "সময়সূচি আবার চালু না হওয়া পর্যন্ত স্বয়ংক্রিয় রান হয় না। হাতে চালানো উপলব্ধ থাকে।", "جب تک شیڈول دوبارہ شروع نہ ہو، خودکار رن نہیں ہوتے۔ ہاتھ سے چلانا دستیاب رہتا ہے۔", "在计划恢复之前不会自动运行。仍可手动运行。")
        Add("Автозапуск программы {0}",
            "{0} autostart", "Автозапуск програми {0}", "Autostart von {0}", "Avvio automatico di {0}", "Inicio automático de {0}", "Démarrage automatique de {0}", "Inicialização automática do programa {0}", "التشغيل التلقائي للبرنامج {0}", "{0} का स्वतः प्रारंभ", "{0}-এর স্বয়ংক্রিয় চালু", "{0} کا خودکار آغاز", "{0} 自动启动")
        Add("Программа {0} не запускается при входе в Windows, поэтому расписание работает только пока она открыта.",
            "{0} does not start when you sign in to Windows, so the schedule works only while it is open.", "Програма {0} не запускається під час входу в Windows, тому розклад працює лише поки її відкрито.", "{0} startet nicht bei der Anmeldung an Windows, daher läuft der Zeitplan nur, solange das Programm geöffnet ist.", "{0} non si avvia all'accesso a Windows, quindi la pianificazione funziona solo mentre il programma è aperto.", "{0} no se inicia al iniciar sesión en Windows, por lo que la programación solo funciona mientras el programa está abierto.", "{0} ne démarre pas à l'ouverture de session Windows : la planification ne fonctionne donc que tant que le programme est ouvert.", "O programa {0} não inicia quando você entra no Windows, então o agendamento só funciona enquanto ele está aberto.", "لا يبدأ البرنامج {0} عند تسجيل الدخول إلى Windows، لذلك تعمل الجدولة فقط ما دام مفتوحًا.", "Windows में साइन इन करने पर {0} शुरू नहीं होता, इसलिए शेड्यूल तभी काम करता है जब वह खुला हो।", "Windows-এ সাইন ইন করলে {0} চালু হয় না, তাই সময়সূচি কেবল এটি খোলা থাকলেই কাজ করে।", "Windows میں سائن ان کرنے پر {0} شروع نہیں ہوتا، اس لیے شیڈول صرف اس وقت کام کرتا ہے جب وہ کھلا ہو۔", "登录 Windows 时 {0} 不会启动，因此只有在它打开时计划才会运行。")
        Add("Последний сбой",
            "Last failure", "Останній збій", "Letzter Fehler", "Ultimo errore",
            "Último fallo", "Dernier échec", "Última falha", "آخر إخفاق",
            "पिछली विफलता", "শেষ ব্যর্থতা", "آخری ناکامی", "上次失败")
        Add("Нет операций, которые запускаются по расписанию.",
            "No operation runs on a schedule.", "Немає операцій, які запускаються за розкладом.", "Kein Vorgang wird nach Zeitplan ausgeführt.", "Nessuna operazione viene avviata secondo la pianificazione.",
            "Ninguna operación se ejecuta según la programación.", "Aucune opération ne s'exécute selon la planification.", "Nenhuma operação é executada pelo agendamento.", "لا توجد عمليات تعمل وفق الجدول.",
            "कोई ऑपरेशन शेड्यूल पर नहीं चलता।", "কোনো অপারেশন সময়সূচি অনুযায়ী চলে না।", "کوئی آپریشن شیڈول پر نہیں چلتا۔", "没有按计划运行的操作。")
        Add("О расписании",
            "About the schedule", "Про розклад", "Über den Zeitplan", "Informazioni sulla pianificazione",
            "Acerca de la programación", "À propos de la planification", "Sobre o agendamento", "حول الجدولة",
            "शेड्यूल के बारे में", "সময়সূচি সম্পর্কে", "شیڈول کے بارے میں", "关于计划")
        Add("Не удалось прочитать операции.",
            "Could not read the operations.", "Не вдалося прочитати операції.", "Die Vorgänge konnten nicht gelesen werden.", "Impossibile leggere le operazioni.",
            "No se pudieron leer las operaciones.", "Impossible de lire les opérations.", "Não foi possível ler as operações.", "تعذّرت قراءة العمليات.",
            "ऑपरेशन पढ़े नहीं जा सके।", "অপারেশনগুলি পড়া যায়নি।", "آپریشنز پڑھے نہیں جا سکے۔", "无法读取操作。")
        Add("Последние запуски",
            "Recent runs", "Останні запуски", "Letzte Ausführungen", "Ultime esecuzioni",
            "Últimas ejecuciones", "Dernières exécutions", "Últimas execuções", "آخر عمليات التشغيل",
            "हाल के रन", "সাম্প্রতিক রান", "حالیہ رن", "最近运行")
        Add("Запустить сейчас все включённые операции: {0}?",
            "Run all enabled operations now: {0}?", "Запустити зараз усі увімкнені операції: {0}?", "Alle aktivierten Vorgänge jetzt ausführen: {0}?", "Avviare ora tutte le operazioni abilitate: {0}?",
            "¿Ejecutar ahora todas las operaciones habilitadas: {0}?", "Exécuter maintenant toutes les opérations activées : {0} ?", "Executar agora todas as operações ativadas: {0}?", "هل تريد تشغيل كل العمليات المفعّلة الآن: {0}؟",
            "सभी चालू ऑपरेशन अभी चलाएँ: {0}?", "সব চালু অপারেশন এখন চালাবেন: {0}?", "کیا تمام فعال آپریشنز ابھی چلائیں: {0}؟", "立即运行所有已启用的操作：{0}？")
        ' --- FMSWIN-0403 slice 14-C: page `scheduled-history` (structure/sm-scheduled.md 9) ---
        Add("Что выполнялось по расписанию и вручную, когда и чем закончилось.",
            "What ran on a schedule and by hand, when, and how it ended.", "Що виконувалося за розкладом і вручну, коли і чим закінчилося.", "Was nach Zeitplan und manuell ausgeführt wurde, wann und mit welchem Ergebnis.", "Cosa è stato eseguito secondo la pianificazione e manualmente, quando e con quale esito.",
            "Qué se ejecutó según la programación y manualmente, cuándo y cómo terminó.", "Ce qui s'est exécuté selon la planification et manuellement, quand, et comment cela s'est terminé.", "O que foi executado pelo agendamento e manualmente, quando e como terminou.", "ما الذي نُفِّذ وفق الجدول ويدويًا، ومتى، وكيف انتهى.",
            "शेड्यूल पर और हाथ से क्या चला, कब, और कैसे समाप्त हुआ।", "সময়সূচি অনুযায়ী ও হাতে কী চলেছে, কখন, এবং কীভাবে শেষ হয়েছে।", "شیڈول پر اور ہاتھ سے کیا چلا، کب، اور کیسے ختم ہوا۔", "按计划和手动执行了什么、何时执行以及结果如何。")
        Add("Файлов",
            "Files", "Файлів", "Dateien", "File",
            "Archivos", "Fichiers", "Arquivos", "الملفات",
            "फ़ाइलें", "ফাইল", "فائلیں", "文件数")
        Add("{0} / {1} / {2}",
            "{0} / {1} / {2}", "{0} / {1} / {2}", "{0} / {1} / {2}", "{0} / {1} / {2}",
            "{0} / {1} / {2}", "{0} / {1} / {2}", "{0} / {1} / {2}", "{0} / {1} / {2}",
            "{0} / {1} / {2}", "{0} / {1} / {2}", "{0} / {1} / {2}", "{0} / {1} / {2}")
        Add("Все операции",
            "All operations", "Усі операції", "Alle Vorgänge", "Tutte le operazioni",
            "Todas las operaciones", "Toutes les opérations", "Todas as operações", "كل العمليات",
            "सभी ऑपरेशन", "সব অপারেশন", "تمام آپریشنز", "所有操作")
        Add("Все записи",
            "All entries", "Усі записи", "Alle Einträge", "Tutte le voci",
            "Todas las entradas", "Toutes les entrées", "Todos os registros", "كل السجلات",
            "सभी प्रविष्टियाँ", "সব এন্ট্রি", "تمام اندراجات", "所有记录")
        Add("Только ошибки",
            "Errors only", "Лише помилки", "Nur Fehler", "Solo errori",
            "Solo errores", "Erreurs uniquement", "Somente erros", "الأخطاء فقط",
            "केवल त्रुटियाँ", "শুধু ত্রুটি", "صرف غلطیاں", "仅错误")
        Add("Корзина",
            "Recycle Bin", "Кошик", "Papierkorb", "Cestino",
            "Papelera de reciclaje", "Corbeille", "Lixeira", "سلة المحذوفات",
            "रीसायकल बिन", "রিসাইকেল বিন", "ری سائیکل بن", "回收站")
        Add("Не удалось прочитать журнал операций по расписанию.",
            "Could not read the log of scheduled operations.", "Не вдалося прочитати журнал операцій за розкладом.", "Das Protokoll der geplanten Vorgänge konnte nicht gelesen werden.", "Impossibile leggere il registro delle operazioni pianificate.",
            "No se pudo leer el registro de operaciones programadas.", "Impossible de lire le journal des opérations planifiées.", "Não foi possível ler o registro das operações agendadas.", "تعذّرت قراءة سجل العمليات المجدولة.",
            "शेड्यूल किए गए ऑपरेशनों का लॉग पढ़ा नहीं जा सका।", "নির্ধারিত অপারেশনের লগ পড়া যায়নি।", "شیڈول شدہ آپریشنز کا لاگ پڑھا نہیں جا سکا۔", "无法读取计划操作日志。")
        ' --- FMSWIN-0403 slice 14-D: D5 core groups (structure/sm-scheduled.md 9 rows 38-43, 45; interval minimum; Диск and {0} ({1}) exist) ---
        Add("Что выполнять",
            "What to run", "Що виконувати", "Was ausgeführt wird", "Cosa eseguire",
            "Qué ejecutar", "Que faire", "O que executar", "ما الذي يُنفَّذ",
            "क्या चलाना है", "কী চালাতে হবে", "کیا چلانا ہے", "执行内容")
        Add("Итог удаления",
            "Deletion outcome", "Підсумок видалення", "Ergebnis des Löschens", "Esito dell'eliminazione",
            "Resultado de la eliminación", "Résultat de la suppression", "Resultado da exclusão", "نتيجة الحذف",
            "हटाने का परिणाम", "মুছে ফেলার ফলাফল", "حذف کا نتیجہ", "删除结果")
        Add("Заполнение свободного места",
            "Fill free space", "Заповнення вільного місця", "Freien Speicherplatz füllen", "Riempimento dello spazio libero",
            "Relleno del espacio libre", "Remplissage de l'espace libre", "Preenchimento do espaço livre", "ملء المساحة الحرة",
            "खाली स्थान भरना", "খালি জায়গা পূরণ", "خالی جگہ بھرنا", "填充可用空间")
        Add("Износ SSD",
            "SSD wear", "Знос SSD", "SSD-Verschleiß", "Usura dell'SSD",
            "Desgaste del SSD", "Usure du SSD", "Desgaste do SSD", "اهتراء SSD",
            "SSD का घिसाव", "SSD-এর ক্ষয়", "ایس ایس ڈی کی فرسودگی", "SSD 磨损")
        Add("Компонент FileDO",
            "FileDO component", "Компонент FileDO", "FileDO-Komponente", "Componente FileDO",
            "Componente FileDO", "Composant FileDO", "Componente FileDO", "مكوّن FileDO",
            "FileDO घटक", "FileDO উপাদান", "جزو FileDO", "FileDO 组件")
        Add("О копии",
            "About the copies", "Про копії", "Über die Sicherungen", "Informazioni sulle copie",
            "Acerca de las copias", "À propos des copies", "Sobre as cópias", "حول النسخ",
            "प्रतियों के बारे में", "কপি সম্পর্কে", "کاپیوں کے بارے میں", "关于副本")
        Add("Самый короткий интервал - {0} мин.",
            "The shortest interval is {0} min.", "Найкоротший інтервал - {0} хв.", "Das kürzeste Intervall beträgt {0} Min.", "L'intervallo più breve è di {0} min.",
            "El intervalo más corto es de {0} min.", "L'intervalle le plus court est de {0} min.", "O intervalo mais curto é de {0} min.", "أقصر فترة هي {0} دقيقة.",
            "सबसे छोटा अंतराल {0} मिनट है।", "সবচেয়ে কম ব্যবধান {0} মিনিট।", "سب سے کم وقفہ {0} منٹ ہے۔", "最短间隔为 {0} 分钟。")
        ' --- FMSWIN-0403 slice 14-E: D5 sides and preview (structure/sm-scheduled.md 9 rows 47-54, 56, 57) ---
        Add("Ресурс-источник",
            "Source resource", "Ресурс-джерело", "Quellressource", "Risorsa di origine",
            "Recurso de origen", "Ressource source", "Recurso de origem", "المورد المصدر",
            "स्रोत संसाधन", "উৎস রিসোর্স", "ماخذ وسیلہ", "源资源")
        Add("Ресурс назначения",
            "Destination resource", "Ресурс призначення", "Zielressource", "Risorsa di destinazione",
            "Recurso de destino", "Ressource de destination", "Recurso de destino", "مورد الوجهة",
            "गंतव्य संसाधन", "গন্তব্য রিসোর্স", "منزل وسیلہ", "目标资源")
        Add("О ресурсе",
            "About the resource", "Про ресурс", "Über die Ressource", "Informazioni sulla risorsa",
            "Acerca del recurso", "À propos de la ressource", "Sobre o recurso", "حول المورد",
            "संसाधन के बारे में", "রিসোর্স সম্পর্কে", "وسیلے کے بارے میں", "关于资源")
        Add("Источник через Google Drive",
            "Source through Google Drive", "Джерело через Google Drive", "Quelle über Google Drive", "Origine tramite Google Drive",
            "Origen a través de Google Drive", "Source via Google Drive", "Origem pelo Google Drive", "المصدر عبر Google Drive",
            "Google Drive के माध्यम से स्रोत", "Google Drive-এর মাধ্যমে উৎস", "Google Drive کے ذریعے ماخذ", "通过 Google Drive 的来源")
        Add("Назначение через Google Drive",
            "Destination through Google Drive", "Призначення через Google Drive", "Ziel über Google Drive", "Destinazione tramite Google Drive",
            "Destino a través de Google Drive", "Destination via Google Drive", "Destino pelo Google Drive", "الوجهة عبر Google Drive",
            "Google Drive के माध्यम से गंतव्य", "Google Drive-এর মাধ্যমে গন্তব্য", "Google Drive کے ذریعے منزل", "通过 Google Drive 的目标")
        Add("Нет устройств, подключённых через Google Drive.",
            "No devices are connected through Google Drive.", "Немає пристроїв, підключених через Google Drive.", "Über Google Drive ist kein Gerät verbunden.", "Nessun dispositivo è collegato tramite Google Drive.",
            "No hay dispositivos conectados a través de Google Drive.", "Aucun appareil n'est connecté via Google Drive.", "Nenhum dispositivo está conectado pelo Google Drive.", "لا توجد أجهزة متصلة عبر Google Drive.",
            "Google Drive के माध्यम से कोई डिवाइस कनेक्ट नहीं है।", "Google Drive-এর মাধ্যমে কোনো ডিভাইস সংযুক্ত নেই।", "Google Drive کے ذریعے کوئی آلہ منسلک نہیں ہے۔", "没有通过 Google Drive 连接的设备。")
        Add("О передаче",
            "About the transfer", "Про передавання", "Über die Übertragung", "Informazioni sul trasferimento",
            "Acerca de la transferencia", "À propos du transfert", "Sobre a transferência", "حول النقل",
            "स्थानांतरण के बारे में", "স্থানান্তর সম্পর্কে", "منتقلی کے بارے میں", "关于传输")
        Add("Итог",
            "Result", "Підсумок", "Ergebnis", "Esito",
            "Resultado", "Résultat", "Resultado", "النتيجة",
            "परिणाम", "ফলাফল", "نتیجہ", "结果")
        Add("Считаем файлы..",
            "Counting files..", "Рахуємо файли..", "Dateien werden gezählt..", "Conteggio dei file..",
            "Contando archivos..", "Décompte des fichiers..", "Contando arquivos..", "جارٍ عدّ الملفات..",
            "फ़ाइलें गिनी जा रही हैं..", "ফাইল গণনা করা হচ্ছে..", "فائلیں گنی جا رہی ہیں..", "正在统计文件..")
        Add("Не удалось получить список.",
            "Could not get the list.", "Не вдалося отримати список.", "Die Liste konnte nicht abgerufen werden.", "Impossibile ottenere l'elenco.",
            "No se pudo obtener la lista.", "Impossible d'obtenir la liste.", "Não foi possível obter a lista.", "تعذّر الحصول على القائمة.",
            "सूची प्राप्त नहीं हो सकी।", "তালিকা পাওয়া যায়নি।", "فہرست حاصل نہیں ہو سکی۔", "无法获取列表。")
        Add("Для этого действия предпросмотр не предусмотрен.",
            "Preview is not available for this action.", "Для цієї дії попередній перегляд не передбачено.", "Für diese Aktion ist keine Vorschau verfügbar.", "L'anteprima non è disponibile per questa azione.",
            "La vista previa no está disponible para esta acción.", "L'aperçu n'est pas disponible pour cette action.", "A pré-visualização não está disponível para esta ação.", "المعاينة غير متاحة لهذا الإجراء.",
            "इस क्रिया के लिए पूर्वावलोकन उपलब्ध नहीं है।", "এই কাজের জন্য প্রাকদর্শন উপলব্ধ নয়।", "اس کارروائی کے لیے پیش نظارہ دستیاب نہیں ہے۔", "此操作不支持预览。")
        Add("{0} Б",
            "{0} B", "{0} Б", "{0} B", "{0} B",
            "{0} B", "{0} o", "{0} B", "{0} بايت",
            "{0} B", "{0} B", "{0} B", "{0} B")
        Add("{0} КБ",
            "{0} KB", "{0} КБ", "{0} KB", "{0} KB",
            "{0} KB", "{0} Ko", "{0} KB", "{0} كيلوبايت",
            "{0} KB", "{0} KB", "{0} KB", "{0} KB")
        Add("{0} - {1} ({2})",
            "{0} - {1} ({2})", "{0} - {1} ({2})", "{0} - {1} ({2})", "{0} - {1} ({2})",
            "{0} - {1} ({2})", "{0} - {1} ({2})", "{0} - {1} ({2})", "{0} - {1} ({2})",
            "{0} - {1} ({2})", "{0} - {1} ({2})", "{0} - {1} ({2})", "{0} - {1} ({2})")
        Add("{0} -> {1}",
            "{0} -> {1}", "{0} -> {1}", "{0} -> {1}", "{0} -> {1}",
            "{0} -> {1}", "{0} -> {1}", "{0} -> {1}", "{0} -> {1}",
            "{0} -> {1}", "{0} -> {1}", "{0} -> {1}", "{0} -> {1}")
        Add("Восстановить копию..",
            "Restore copy..", "Відновити копію..", "Kopie wiederherstellen..", "Ripristina copia..",
            "Restaurar copia..", "Restaurer une copie..", "Restaurar cópia..", "استعادة نسخة..",
            "कॉपी पुनर्स्थापित करें..", "কপি পুনরুদ্ধার করুন..", "کاپی بحال کریں..", "恢复副本..")
        Add("Восстановить копию",
            "Restore copy", "Відновити копію", "Kopie wiederherstellen", "Ripristina copia",
            "Restaurar copia", "Restaurer une copie", "Restaurar cópia", "استعادة نسخة",
            "कॉपी पुनर्स्थापित करें", "কপি পুনরুদ্ধার করুন", "کاپی بحال کریں", "恢复副本")
        Add("Восстановление резервной копии",
            "Restore backup copy", "Відновлення резервної копії", "Sicherungskopie wiederherstellen", "Ripristino della copia di backup",
            "Restaurar copia de seguridad", "Restauration de la copie de sauvegarde", "Restaurar cópia de backup", "استعادة النسخة الاحتياطية",
            "बैकअप कॉपी पुनर्स्थापित करें", "ব্যাকআপ কপি পুনরুদ্ধার করুন", "بیک اپ کاپی بحال کریں", "恢复备份副本")
        Add("Восстановление доступно только для операций резервного копирования папки.",
            "Restore is available only for folder backup operations.", "Відновлення доступне лише для операцій резервного копіювання папки.", "Die Wiederherstellung ist nur für Ordnersicherungen verfügbar.", "Il ripristino è disponibile solo per le operazioni di backup della cartella.",
            "La restauración solo está disponible para operaciones de copia de seguridad de carpetas.", "La restauration n'est disponible que pour les sauvegardes de dossiers.", "A restauração está disponível apenas para operações de backup de pasta.", "الاستعادة متاحة فقط لعمليات النسخ الاحتياطي للمجلدات.",
            "पुनर्स्थापना केवल फ़ोल्डर बैकअप कार्यों के लिए उपलब्ध है।", "পুনরুদ্ধার শুধুমাত্র ফোল্ডার ব্যাকআপ কাজের জন্য উপলব্ধ।", "بحالی صرف فولڈر بیک اپ آپریشنز کے لیے دستیاب ہے۔", "仅文件夹备份操作支持恢复。")
        Add("Восстановление доступно только для незашифрованных локальных резервных копий.",
            "Restore is available only for unencrypted local backup copies.", "Відновлення доступне лише для незашифрованих локальних резервних копій.", "Die Wiederherstellung ist nur für unverschlüsselte lokale Sicherungskopien verfügbar.", "Il ripristino è disponibile solo per copie di backup locali non crittografate.",
            "La restauración solo está disponible para copias de seguridad locales sin cifrar.", "La restauration n'est disponible que pour les copies de sauvegarde locales non chiffrées.", "A restauração está disponível apenas para cópias de backup locais não criptografadas.", "الاستعادة متاحة فقط للنسخ الاحتياطية المحلية غير المشفّرة.",
            "पुनर्स्थापना केवल अनएन्क्रिप्टेड स्थानीय बैकअप प्रतियों के लिए उपलब्ध है।", "পুনরুদ্ধার শুধুমাত্র এনক্রিপ্টবিহীন স্থানীয় ব্যাকআপ কপিগুলোর জন্য উপলব্ধ।", "بحالی صرف غیر مرموز مقامی بیک اپ کاپیوں کے لیے دستیاب ہے۔", "仅未加密的本地备份副本支持恢复。")
        Add("Восстановление доступно только для локальных папок с резервными копиями.",
            "Restore is available only for local backup folders.", "Відновлення доступне лише для локальних папок із резервними копіями.", "Die Wiederherstellung ist nur für lokale Sicherungsordner verfügbar.", "Il ripristino è disponibile solo per cartelle di backup locali.",
            "La restauración solo está disponible para carpetas de copia de seguridad locales.", "La restauration n'est disponible que pour les dossiers de sauvegarde locaux.", "A restauração está disponível apenas para pastas de backup locais.", "الاستعادة متاحة فقط لمجلدات النسخ الاحتياطي المحلية.",
            "पुनर्स्थापना केवल स्थानीय बैकअप फ़ोल्डरों के लिए उपलब्ध है।", "পুনরুদ্ধার শুধুমাত্র স্থানীয় ব্যাকআপ ফোল্ডারগুলোর জন্য উপলব্ধ।", "بحالی صرف مقامی بیک اپ فولڈرز کے لیے دستیاب ہے۔", "仅本地备份文件夹支持恢复。")
        Add("Эта операция сейчас выполняется. Дождитесь завершения перед восстановлением.",
            "This operation is currently running. Wait for it to finish before restoring.", "Ця операція зараз виконується. Дочекайтеся завершення перед відновленням.", "Dieser Vorgang wird gerade ausgeführt. Warten Sie auf das Ende, bevor Sie wiederherstellen.", "Questa operazione è attualmente in esecuzione. Attendi il completamento prima di ripristinare.",
            "Esta operación se está ejecutando ahora. Espere a que termine antes de restaurar.", "Cette opération est en cours d'exécution. Attendez qu'elle se termine avant de restaurer.", "Esta operação está em execução no momento. Aguarde a conclusão antes de restaurar.", "هذه العملية قيد التشغيل الآن. انتظر اكتمالها قبل الاستعادة.",
            "यह कार्य अभी चल रहा है। पुनर्स्थापित करने से पहले इसके समाप्त होने की प्रतीक्षा करें।", "এই কাজটি এখন চলছে। পুনরুদ্ধার করার আগে এটি শেষ হওয়া পর্যন্ত অপেক্ষা করুন।", "یہ آپریشن ابھی جاری ہے۔ بحال کرنے سے پہلے اس کے مکمل ہونے کا انتظار کریں۔", "此操作正在运行。请等待其完成后再恢复。")
        Add("Операция не найдена в текущем списке операций.",
            "The operation was not found in the current list of operations.", "Операцію не знайдено в поточному списку операцій.", "Der Vorgang wurde in der aktuellen Vorgangsliste nicht gefunden.", "L'operazione non è stata trovata nell'elenco corrente delle operazioni.",
            "La operación no se encontró en la lista actual de operaciones.", "L'opération est introuvable dans la liste actuelle des opérations.", "A operação não foi encontrada na lista atual de operações.", "لم يتم العثور على العملية في قائمة العمليات الحالية.",
            "वर्तमान कार्य सूची में यह कार्य नहीं मिला।", "বর্তমান কাজের তালিকায় এই কাজটি পাওয়া যায়নি।", "موجودہ آپریشنز کی فہرست میں یہ آپریشن نہیں ملا۔", "在当前操作列表中未找到该操作。")
        Add("Копия #{0}",
            "Copy #{0}", "Копія #{0}", "Kopie #{0}", "Copia #{0}",
            "Copia #{0}", "Copie #{0}", "Cópia #{0}", "نسخة #{0}",
            "कॉपी #{0}", "কপি #{0}", "کاپی #{0}", "副本 #{0}")
        Add("Копия по дате",
            "Dated copy", "Копія за датою", "Datierte Kopie", "Copia per data",
            "Copia por fecha", "Copie datée", "Cópia por data", "نسخة مؤرخة",
            "दिनांकित कॉपी", "তারিখভিত্তিক কপি", "تاریخ والی کاپی", "按日期保留的副本")
        Add("Исходная папка",
            "Source folder", "Вихідна папка", "Quellordner", "Cartella di origine",
            "Carpeta de origen", "Dossier source", "Pasta de origem", "المجلد المصدر",
            "स्रोत फ़ोल्डर", "উৎস ফোল্ডার", "ماخذ فولڈر", "源文件夹")
        Add("Папка с копиями",
            "Backup copies folder", "Папка з копіями", "Sicherungsordner", "Cartella delle copie",
            "Carpeta de copias", "Dossier des copies", "Pasta das cópias", "مجلد النسخ",
            "बैकअप कॉपी फ़ोल्डर", "ব্যাকআপ কপির ফোল্ডার", "بیک اپ کاپیوں کا فولڈر", "备份副本文件夹")
        Add("Доступные копии",
            "Available copies", "Доступні копії", "Verfügbare Kopien", "Copie disponibili",
            "Copias disponibles", "Copies disponibles", "Cópias disponíveis", "النسخ المتاحة",
            "उपलब्ध प्रतियाँ", "উপলব্ধ কপিগুলো", "دستیاب کاپیاں", "可用副本")
        Add("Выберите копию",
            "Choose a copy", "Виберіть копію", "Kopie auswählen", "Scegli una copia",
            "Elija una copia", "Choisissez une copie", "Escolha uma cópia", "اختر نسخة",
            "कॉपी चुनें", "একটি কপি বেছে নিন", "ایک کاپی منتخب کریں", "选择副本")
        Add("Куда восстановить",
            "Restore destination", "Куди відновити", "Wiederherstellungsziel", "Destinazione del ripristino",
            "Destino de restauración", "Destination de restauration", "Destino da restauração", "وجهة الاستعادة",
            "पुनर्स्थापना गंतव्य", "পুনরুদ্ধারের গন্তব্য", "بحالی کی منزل", "恢复目标位置")
        Add("Новая или пустая папка",
            "New or empty folder", "Нова або порожня папка", "Neuer oder leerer Ordner", "Cartella nuova o vuota",
            "Carpeta nueva o vacía", "Nouveau dossier ou dossier vide", "Pasta nova ou vazia", "مجلد جديد أو فارغ",
            "नया या खाली फ़ोल्डर", "নতুন বা খালি ফোল্ডার", "نیا یا خالی فولڈر", "新建或空文件夹")
        Add("Выберите пустую локальную папку или введите путь к новой папке. Существующие файлы и исходная рабочая папка не затрагиваются.",
            "Choose an empty local folder or enter a path to a new folder. Existing files and the live source folder remain untouched.", "Виберіть порожню локальну папку або введіть шлях до нової папки. Наявні файли та вихідна робоча папка не зачіпаються.", "Wählen Sie einen leeren lokalen Ordner oder geben Sie den Pfad zu einem neuen Ordner ein. Vorhandene Dateien und der aktive Quellordner bleiben unberührt.", "Scegli una cartella locale vuota o inserisci il percorso di una nuova cartella. I file esistenti e la cartella di origine attiva restano invariati.",
            "Elija una carpeta local vacía o escriba la ruta de una carpeta nueva. Los archivos existentes y la carpeta de origen activa no se modifican.", "Choisissez un dossier local vide ou saisissez le chemin d'un nouveau dossier. Les fichiers existants et le dossier source actif restent intacts.", "Escolha uma pasta local vazia ou digite o caminho para uma nova pasta. Os arquivos existentes e a pasta de origem ativa permanecem intactos.", "اختر مجلدًا محليًا فارغًا أو أدخل مسار مجلد جديد. تبقى الملفات الموجودة ومجلد المصدر الحالي دون مساس.",
            "कोई खाली स्थानीय फ़ोल्डर चुनें या नए फ़ोल्डर का पथ दर्ज करें। मौजूदा फ़ाइलें और सक्रिय स्रोत फ़ोल्डर सुरक्षित रहेंगे।", "একটি খালি স্থানীয় ফোল্ডার বেছে নিন বা নতুন ফোল্ডারের পথ লিখুন। বিদ্যমান ফাইল এবং মূল উৎস ফোল্ডার অপরিবর্তিত থাকবে।", "کوئی خالی مقامی فولڈر منتخب کریں یا نئے فولڈر کا راستہ درج کریں۔ موجودہ فائلیں اور اصل ماخذ فولڈر محفوظ رہیں گے۔", "请选择一个空本地文件夹或输入新文件夹路径。现有文件和当前源文件夹将保持不变。")
        Add("Сводка перед восстановлением",
            "Summary before restore", "Зведення перед відновленням", "Zusammenfassung vor der Wiederherstellung", "Riepilogo prima del ripristino",
            "Resumen antes de restaurar", "Résumé avant la restauration", "Resumo antes da restauração", "ملخص قبل الاستعادة",
            "पुनर्स्थापना से पहले सारांश", "পুনরুদ্ধারের আগে সারাংশ", "بحالی سے پہلے خلاصہ", "恢复前摘要")
        Add("Выбранная копия",
            "Selected copy", "Вибрана копія", "Ausgewählte Kopie", "Copia selezionata",
            "Copia seleccionada", "Copie sélectionnée", "Cópia selecionada", "النسخة المحددة",
            "चयनित कॉपी", "নির্বাচিত কপি", "منتخب کردہ کاپی", "已选副本")
        Add("Папка назначения",
            "Destination folder", "Папка призначення", "Zielordner", "Cartella di destinazione",
            "Carpeta de destino", "Dossier de destination", "Pasta de destino", "مجلد الوجهة",
            "गंतव्य फ़ोल्डर", "গন্তব্য ফোল্ডার", "منزل کا فولڈر", "目标文件夹")
        Add("Не выбрана",
            "Not selected", "Не вибрано", "Nicht ausgewählt", "Non selezionata",
            "Sin seleccionar", "Non sélectionné", "Não selecionada", "غير محدد",
            "चयनित नहीं", "নির্বাচিত নয়", "منتخب نہیں", "未选择")
        Add("Безопасность",
            "Safety", "Безпека", "Sicherheit", "Sicurezza",
            "Seguridad", "Sécurité", "Segurança", "الأمان",
            "सुरक्षा", "নিরাপত্তা", "حفاظت", "安全性")
        Add("Файлы будут восстановлены в выбранную папку. Исходная рабочая папка и сама резервная копия останутся без изменений.",
            "Files will be restored into the chosen folder. The live source folder and the backup copy itself stay unchanged.", "Файли буде відновлено у вибрану папку. Вихідна робоча папка та сама резервна копія залишаться без змін.", "Die Dateien werden in den gewählten Ordner wiederhergestellt. Der aktive Quellordner und die Sicherungskopie selbst bleiben unverändert.", "I file verranno ripristinati nella cartella scelta. La cartella di origine attiva e la copia di backup restano invariate.",
            "Los archivos se restaurarán en la carpeta elegida. La carpeta de origen activa y la copia de seguridad permanecerán sin cambios.", "Les fichiers seront restaurés dans le dossier choisi. Le dossier source actif et la copie de sauvegarde resteront inchangés.", "Os arquivos serão restaurados na pasta escolhida. A pasta de origem ativa e a própria cópia de backup permanecerão inalteradas.", "سيتم استعادة الملفات إلى المجلد المختار. سيبقى مجلد المصدر الحالي والنسخة الاحتياطية نفسها دون تغيير.",
            "फ़ाइलें चुने गए फ़ोल्डर में पुनर्स्थापित की जाएंगी। सक्रिय स्रोत फ़ोल्डर और बैकअप कॉपी स्वयं अपरिवर्तित रहेंगे।", "ফাইলগুলো নির্বাচিত ফোল্ডারে পুনরুদ্ধার করা হবে। মূল উৎস ফোল্ডার এবং ব্যাকআপ কপিটি অপরিবর্তিত থাকবে।", "فائلیں منتخب کردہ فولڈر میں بحال کی جائیں گی۔ اصل ماخذ فولڈر اور بیک اپ کاپی خود تبدیل نہیں ہوں گی۔", "文件将恢复到所选文件夹。当前源文件夹和备份副本本身保持不变。")
        Add("Проверка архива и папки назначения",
            "Checking archive and destination folder", "Перевірка архіву та папки призначення", "Archiv und Zielordner werden geprüft", "Controllo dell'archivio e della cartella di destinazione",
            "Comprobando el archivo y la carpeta de destino", "Vérification de l'archive et du dossier de destination", "Verificando o arquivo e a pasta de destino", "جارٍ فحص الأرشيف ومجلد الوجهة",
            "आर्काइव और गंतव्य फ़ोल्डर की जांच हो रही है", "আর্কাইভ ও গন্তব্য ফোল্ডার যাচাই করা হচ্ছে", "آرکائیو اور منزل کے فولڈر کی جانچ ہو رہی ہے", "正在检查归档文件和目标文件夹")
        Add("Восстановление файлов",
            "Restoring files", "Відновлення файлів", "Dateien werden wiederhergestellt", "Ripristino dei file",
            "Restaurando archivos", "Restauration des fichiers", "Restaurando arquivos", "جارٍ استعادة الملفات",
            "फ़ाइलें पुनर्स्थापित की जा रही हैं", "ফাইল পুনরুদ্ধার করা হচ্ছে", "فائلیں بحال کی جا رہی ہیں", "正在恢复文件")
        Add("Резервная копия успешно восстановлена.",
            "Backup copy restored successfully.", "Резервну копію успішно відновлено.", "Die Sicherungskopie wurde erfolgreich wiederhergestellt.", "Copia di backup ripristinata correttamente.",
            "La copia de seguridad se restauró correctamente.", "La copie de sauvegarde a été restaurée avec succès.", "Cópia de backup restaurada com sucesso.", "تمت استعادة النسخة الاحتياطية بنجاح.",
            "बैकअप कॉपी सफलतापूर्वक पुनर्स्थापित हो गई।", "ব্যাকআপ কপি সফলভাবে পুনরুদ্ধার হয়েছে।", "بیک اپ کاپی کامیابی سے بحال ہو گئی۔", "备份副本已成功恢复。")
        Add("Восстановленная копия",
            "Restored copy", "Відновлена копія", "Wiederhergestellte Kopie", "Copia ripristinata",
            "Copia restaurada", "Copie restaurée", "Cópia restaurada", "النسخة المستعادة",
            "पुनर्स्थापित कॉपी", "পুনরুদ্ধারকৃত কপি", "بحال شدہ کاپی", "已恢复的副本")
        Add("Восстановлено файлов",
            "Files restored", "Відновлено файлів", "Wiederhergestellte Dateien", "File ripristinati",
            "Archivos restaurados", "Fichiers restaurés", "Arquivos restaurados", "الملفات المستعادة",
            "पुनर्स्थापित फ़ाइलें", "পুনরুদ্ধারকৃত ফাইল", "بحال شدہ فائلیں", "已恢复文件数")
        Add("Без изменений",
            "Unchanged", "Без змін", "Unverändert", "Invariata",
            "Sin cambios", "Inchangé", "Sem alterações", "دون تغيير",
            "अपरिवर्तित", "অপরিবর্তিত", "بغیر کسی تبدیلی کے", "未更改")
        Add("Копии хранятся в папке {0}. Операция хранит копии за {1} дн. и первую копию каждого месяца.",
            "Copies are stored in {0}. The operation keeps copies for {1} days and the first copy of each month.", "Копії зберігаються в папці {0}. Операція зберігає копії за {1} дн. та першу копію кожного місяця.", "Die Kopien werden in {0} gespeichert. Der Vorgang behält Kopien für {1} Tage sowie die erste Kopie jedes Monats.", "Le copie vengono salvate in {0}. L'operazione conserva le copie per {1} giorni e la prima copia di ogni mese.",
            "Las copias se guardan en {0}. La operación conserva las copias durante {1} días y la primera copia de cada mes.", "Les copies sont enregistrées dans {0}. L'opération conserve les copies pendant {1} jours et la première copie de chaque mois.", "As cópias são armazenadas em {0}. A operação mantém cópias por {1} dias e a primeira cópia de cada mês.", "تُحفظ النسخ في {0}. تحتفظ العملية بالنسخ لمدة {1} يومًا وبأول نسخة من كل شهر.",
            "प्रतियाँ {0} में सहेजी जाती हैं। यह कार्य {1} दिनों तक की प्रतियाँ और हर महीने की पहली कॉपी सहेजता है।", "কপিগুলো {0}-এ সংরক্ষণ করা হয়। কাজটি {1} দিনের কপি এবং প্রতি মাসের প্রথম কপি সংরক্ষণ করে।", "کاپیاں {0} میں محفوظ کی جاتی ہیں۔ یہ آپریشن {1} دنوں کی کاپیاں اور ہر مہینے کی پہلی کاپی محفوظ رکھتا ہے۔", "副本保存在 {0}。此操作会保留 {1} 天内的副本以及每月的第一个副本。")
        Add("Копии хранятся в папке {0}. Операция хранит копии за {1} дн.",
            "Copies are stored in {0}. The operation keeps copies for {1} days.", "Копії зберігаються в папці {0}. Операція зберігає копії за {1} дн.", "Die Kopien werden in {0} gespeichert. Der Vorgang behält Kopien für {1} Tage.", "Le copie vengono salvate in {0}. L'operazione conserva le copie per {1} giorni.",
            "Las copias se guardan en {0}. La operación conserva las copias durante {1} días.", "Les copies sont enregistrées dans {0}. L'opération conserve les copies pendant {1} jours.", "As cópias são armazenadas em {0}. A operação mantém cópias por {1} dias.", "تُحفظ النسخ في {0}. تحتفظ العملية بالنسخ لمدة {1} يومًا.",
            "प्रतियाँ {0} में सहेजी जाती हैं। यह कार्य {1} दिनों तक की प्रतियाँ सहेजता है।", "কপিগুলো {0}-এ সংরক্ষণ করা হয়। কাজটি {1} দিনের কপি সংরক্ষণ করে।", "کاپیاں {0} میں محفوظ کی جاتی ہیں۔ یہ آپریشن {1} دنوں کی کاپیاں محفوظ رکھتا ہے۔", "副本保存在 {0}。此操作会保留 {1} 天内的副本。")
        Add("Копии хранятся в папке {0}. Операция сохраняет до {1} последних пронумерованных копий.",
            "Copies are stored in {0}. The operation keeps up to {1} latest numbered copies.", "Копії зберігаються в папці {0}. Операція зберігає до {1} останніх пронумерованих копій.", "Die Kopien werden in {0} gespeichert. Der Vorgang behält bis zu {1} aktuelle nummerierte Kopien.", "Le copie vengono salvate in {0}. L'operazione conserva fino a {1} copie numerate più recenti.",
            "Las copias se guardan en {0}. La operación conserva hasta {1} copias numeradas más recientes.", "Les copies sont enregistrées dans {0}. L'opération conserve jusqu'à {1} dernières copies numérotées.", "As cópias são armazenadas em {0}. A operação mantém até {1} cópias numeradas mais recentes.", "تُحفظ النسخ في {0}. تحتفظ العملية بما يصل إلى {1} من أحدث النسخ المرقمة.",
            "प्रतियाँ {0} में सहेजी जाती हैं। यह कार्य नवीनतम {1} क्रमांकित प्रतियाँ तक सहेजता है।", "কপিগুলো {0}-এ সংরক্ষণ করা হয়। কাজটি সর্বশেষ {1}টি নম্বরযুক্ত কপি পর্যন্ত সংরক্ষণ করে।", "کاپیاں {0} میں محفوظ کی جاتی ہیں۔ یہ آپریشن تازہ ترین {1} نمبر والی کاپیاں محفوظ رکھتا ہے۔", "副本保存在 {0}。此操作最多保留 {1} 个最新的编号副本。")
        Add("Нет доступа к папке с резервными копиями: {0}. Проверьте права доступа к папке.",
            "Access denied to the backup folder: {0}. Check folder permissions.", "Немає доступу до папки з резервними копіями: {0}. Перевірте права доступу до папки.", "Kein Zugriff auf den Sicherungsordner: {0}. Prüfen Sie die Ordnerberechtigungen.", "Accesso negato alla cartella di backup: {0}. Controlla le autorizzazioni della cartella.",
            "Acceso denegado a la carpeta de copias de seguridad: {0}. Compruebe los permisos de la carpeta.", "Accès refusé au dossier de sauvegarde : {0}. Vérifiez les autorisations du dossier.", "Acesso negado à pasta de backup: {0}. Verifique as permissões da pasta.", "تم رفض الوصول إلى مجلد النسخ الاحتياطي: {0}. تحقّق من أذونات المجلد.",
            "बैकअप फ़ोल्डर तक पहुँच अस्वीकृत: {0}। फ़ोल्डर की अनुमतियाँ जांचें।", "ব্যাকআপ ফোল্ডারে প্রবেশাধিকার নেই: {0}। ফোল্ডারের অনুমতি পরীক্ষা করুন।", "بیک اپ فولڈر تک رسائی مسترد کر دی گئی: {0}۔ فولڈر کی اجازتیں چیک کریں۔", "无法访问备份文件夹：{0}。请检查文件夹权限。")
        Add("Не удалось прочитать папку с резервными копиями: {0}.",
            "Could not read the backup folder: {0}.", "Не вдалося прочитати папку з резервними копіями: {0}.", "Der Sicherungsordner konnte nicht gelesen werden: {0}.", "Impossibile leggere la cartella di backup: {0}.",
            "No se pudo leer la carpeta de copias de seguridad: {0}.", "Impossible de lire le dossier de sauvegarde : {0}.", "Não foi possível ler a pasta de backup: {0}.", "تعذّرت قراءة مجلد النسخ الاحتياطي: {0}.",
            "बैकअप फ़ोल्डर पढ़ा नहीं जा सका: {0}।", "ব্যাকআপ ফোল্ডার পড়া যায়নি: {0}।", "بیک اپ فولڈر پڑھا نہیں جا سکا: {0}۔", "无法读取备份文件夹：{0}。")
        Add("В папке назначения ещё нет резервных копий - сама папка ещё не создана. {0}",
            "There are no backup copies yet - the destination folder has not been created yet. {0}", "У папці призначення ще немає резервних копій - саму папку ще не створено. {0}", "Es gibt noch keine Sicherungskopien - der Zielordner wurde noch nicht erstellt. {0}", "Non ci sono ancora copie di backup - la cartella di destinazione non è ancora stata creata. {0}",
            "Aún no hay copias de seguridad: la carpeta de destino todavía no se ha creado. {0}", "Il n'y a pas encore de copies de sauvegarde - le dossier de destination n'a pas encore été créé. {0}", "Ainda não há cópias de backup - a pasta de destino ainda não foi criada. {0}", "لا توجد نسخ احتياطية بعد - لم يتم إنشاء مجلد الوجهة بعد. {0}",
            "अभी तक कोई बैकअप कॉपी नहीं है - गंतव्य फ़ोल्डर अभी नहीं बना है। {0}", "এখনও কোনো ব্যাকআপ কপি নেই - গন্তব্য ফোল্ডারটি এখনও তৈরি হয়নি। {0}", "ابھی تک کوئی بیک اپ کاپی نہیں ہے - منزل کا فولڈر ابھی نہیں بنا ہے۔ {0}", "尚无备份副本 - 目标文件夹尚未创建。{0}")
        Add("В папке назначения пока нет ни одной резервной копии этой операции. {0}",
            "There are no backup copies for this operation in the destination folder yet. {0}", "У папці призначення поки немає жодної резервної копії цієї операції. {0}", "Im Zielordner gibt es noch keine Sicherungskopie dieses Vorgangs. {0}", "Nella cartella di destinazione non ci sono ancora copie di backup per questa operazione. {0}",
            "Todavía no hay ninguna copia de seguridad de esta operación en la carpeta de destino. {0}", "Le dossier de destination ne contient encore aucune copie de sauvegarde de cette opération. {0}", "Ainda não há nenhuma cópia de backup desta operação na pasta de destino. {0}", "لا توجد أي نسخة احتياطية لهذه العملية في مجلد الوجهة بعد. {0}",
            "गंतव्य फ़ोल्डर में इस कार्य की अभी तक कोई बैकअप कॉपी नहीं है। {0}", "গন্তব্য ফোল্ডারে এই কাজের এখনও কোনো ব্যাকআপ কপি নেই। {0}", "منزل کے فولڈر میں اس آپریشن کی ابھی تک کوئی بیک اپ کاپی نہیں ہے۔ {0}", "目标文件夹中尚无此操作的备份副本。{0}")
        Add("Файлов: {0} из {1} ({2} из {3})",
            "Files: {0} of {1} ({2} of {3})", "Файлів: {0} з {1} ({2} з {3})", "Dateien: {0} von {1} ({2} von {3})", "File: {0} di {1} ({2} di {3})",
            "Archivos: {0} de {1} ({2} de {3})", "Fichiers : {0} sur {1} ({2} sur {3})", "Arquivos: {0} de {1} ({2} de {3})", "الملفات: {0} من {1} ({2} من {3})",
            "फ़ाइलें: {1} में से {0} ({3} में से {2})", "ফাইল: {1}-এর মধ্যে {0} ({3}-এর মধ্যে {2})", "فائلیں: {1} میں سے {0} ({3} میں سے {2})", "文件：{0} / {1}（{2} / {3}）")
        Add("Обработано файлов: {0} ({1})",
            "Processed files: {0} ({1})", "Оброблено файлів: {0} ({1})", "Verarbeitete Dateien: {0} ({1})", "File elaborati: {0} ({1})",
            "Archivos procesados: {0} ({1})", "Fichiers traités : {0} ({1})", "Arquivos processados: {0} ({1})", "الملفات المعالجة: {0} ({1})",
            "संसाधित फ़ाइलें: {0} ({1})", "প্রক্রিয়াকৃত ফাইল: {0} ({1})", "پروسیس شدہ فائلیں: {0} ({1})", "已处理文件：{0}（{1}）")
        Add("Выберите резервную копию для восстановления.",
            "Choose a backup copy to restore.", "Виберіть резервну копію для відновлення.", "Wählen Sie eine Sicherungskopie zur Wiederherstellung aus.", "Scegli una copia di backup da ripristinare.",
            "Elija una copia de seguridad para restaurar.", "Choisissez une copie de sauvegarde à restaurer.", "Escolha uma cópia de backup para restaurar.", "اختر نسخة احتياطية للاستعادة.",
            "पुनर्स्थापित करने के लिए बैकअप कॉपी चुनें।", "পুনরুদ্ধার করতে একটি ব্যাকআপ কপি বেছে নিন।", "بحال کرنے کے لیے بیک اپ کاپی منتخب کریں۔", "请选择要恢复的备份副本。")
        Add("Выбранный файл резервной копии не найден: {0}.",
            "The selected backup copy file was not found: {0}.", "Вибраний файл резервної копії не знайдено: {0}.", "Die ausgewählte Sicherungsdatei wurde nicht gefunden: {0}.", "Il file della copia di backup selezionata non è stato trovato: {0}.",
            "No se encontró el archivo de la copia de seguridad seleccionada: {0}.", "Le fichier de la copie de sauvegarde sélectionnée est introuvable : {0}.", "O arquivo da cópia de backup selecionada não foi encontrado: {0}.", "ملف النسخة الاحتياطية المحددة غير موجود: {0}.",
            "चयनित बैकअप कॉपी फ़ाइल नहीं मिली: {0}।", "নির্বাচিত ব্যাকআপ কপির ফাইলটি পাওয়া যায়নি: {0}।", "منتخب کردہ بیک اپ کاپی کی فائل نہیں ملی: {0}۔", "未找到所选的备份副本文件：{0}。")
        Add("Не удалось прочитать файл резервной копии: {0}. Проверьте права доступа.",
            "Could not read the backup copy file: {0}. Check permissions.", "Не вдалося прочитати файл резервної копії: {0}. Перевірте права доступу.", "Die Sicherungsdatei konnte nicht gelesen werden: {0}. Prüfen Sie die Berechtigungen.", "Impossibile leggere il file della copia di backup: {0}. Controlla le autorizzazioni.",
            "No se pudo leer el archivo de la copia de seguridad: {0}. Compruebe los permisos.", "Impossible de lire le fichier de la copie de sauvegarde : {0}. Vérifiez les autorisations.", "Não foi possível ler o arquivo da cópia de backup: {0}. Verifique as permissões.", "تعذّرت قراءة ملف النسخة الاحتياطية: {0}. تحقّق من الأذونات.",
            "बैकअप कॉपी फ़ाइल पढ़ी नहीं जा सकी: {0}। अनुमतियाँ जांचें।", "ব্যাকআপ কপির ফাইলটি পড়া যায়নি: {0}। অনুমতি পরীক্ষা করুন।", "بیک اپ کاپی کی فائل پڑھی نہیں جا سکی: {0}۔ اجازتیں چیک کریں۔", "无法读取备份副本文件：{0}。请检查权限。")
        Add("Файл резервной копии повреждён и не открывается: {0}. Существующие файлы не затронуты.",
            "The backup copy file is damaged and cannot be opened: {0}. Existing files remain untouched.", "Файл резервної копії пошкоджено, і він не відкривається: {0}. Наявні файли не зачеплено.", "Die Sicherungsdatei ist beschädigt und lässt sich nicht öffnen: {0}. Vorhandene Dateien bleiben unberührt.", "Il file della copia di backup è danneggiato e non può essere aperto: {0}. I file esistenti non sono stati modificati.",
            "El archivo de la copia de seguridad está dañado y no se puede abrir: {0}. Los archivos existentes no se han modificado.", "Le fichier de la copie de sauvegarde est endommagé et ne peut pas être ouvert : {0}. Les fichiers existants restent intacts.", "O arquivo da cópia de backup está danificado e não pode ser aberto: {0}. Os arquivos existentes permanecem intactos.", "ملف النسخة الاحتياطية تالف ولا يمكن فتحه: {0}. بقيت الملفات الموجودة دون مساس.",
            "बैकअप कॉपी फ़ाइल क्षतिग्रस्त है और खुल नहीं सकती: {0}। मौजूदा फ़ाइलें सुरक्षित हैं।", "ব্যাকআপ কপির ফাইলটি ক্ষতিগ্রস্ত এবং খোলা যাচ্ছে না: {0}। বিদ্যমান ফাইলগুলো অক্ষত আছে।", "بیک اپ کاپی کی فائل خراب ہے اور کھل نہیں سکتی: {0}۔ موجودہ فائلیں محفوظ ہیں۔", "备份副本文件已损坏且无法打开：{0}。现有文件未受影响。")
        Add("Укажите новую или пустую папку для восстановления.",
            "Specify a new or empty folder to restore into.", "Вкажіть нову або порожню папку для відновлення.", "Geben Sie einen neuen oder leeren Ordner für die Wiederherstellung an.", "Specifica una cartella nuova o vuota per il ripristino.",
            "Indique una carpeta nueva o vacía para restaurar.", "Indiquez un dossier nouveau ou vide pour la restauration.", "Informe uma pasta nova ou vazia para a restauração.", "حدّد مجلدًا جديدًا أو فارغًا للاستعادة.",
            "पुनर्स्थापना के लिए कोई नया या खाली फ़ोल्डर निर्दिष्ट करें।", "পুনরুদ্ধারের জন্য একটি নতুন বা খালি ফোল্ডার উল্লেখ করুন।", "بحالی کے لیے کوئی نیا یا خالی فولڈر منتخب کریں۔", "请指定一个新建或空的文件夹用于恢复。")
        Add("Папка для восстановления должна быть полным локальным путём на диске этого компьютера.",
            "The restore folder must be a full local path on a drive of this computer.", "Папка для відновлення має бути повним локальним шляхом на диску цього комп'ютера.", "Der Wiederherstellungsordner muss ein vollständiger lokaler Pfad auf einem Laufwerk dieses Computers sein.", "La cartella di ripristino deve essere un percorso locale completo su un'unità di questo computer.",
            "La carpeta de restauración debe ser una ruta local completa en una unidad de este equipo.", "Le dossier de restauration doit être un chemin local complet sur un disque de cet ordinateur.", "A pasta de restauração deve ser um caminho local completo em uma unidade deste computador.", "يجب أن يكون مجلد الاستعادة مسارًا محليًا كاملاً على قرص في هذا الكمبيوتر.",
            "पुनर्स्थापना फ़ोल्डर इस कंप्यूटर की ड्राइव पर पूरा स्थानीय पथ होना चाहिए।", "পুনরুদ্ধারের ফোল্ডারটি অবশ্যই এই কম্পিউটারের ড্রাইভে একটি পূর্ণ স্থানীয় পথ হতে হবে।", "بحالی کا فولڈر اس کمپیوٹر کی ڈرائیو پر مکمل مقامی راستہ ہونا چاہیے۔", "恢复文件夹必须是此计算机驱动器上的完整本地路径。")
        Add("Системные и программные папки нельзя использовать для восстановления: {0}.",
            "System and program folders cannot be used as the restore destination: {0}.", "Системні та програмні папки не можна використовувати для відновлення: {0}.", "System- und Programmordner können nicht als Wiederherstellungsziel verwendet werden: {0}.", "Le cartelle di sistema e dei programmi non possono essere usate per il ripristino: {0}.",
            "Las carpetas del sistema y de programas no se pueden usar como destino de restauración: {0}.", "Les dossiers système et de programmes ne peuvent pas être utilisés pour la restauration : {0}.", "Pastas do sistema e de programas não podem ser usadas para restauração: {0}.", "لا يمكن استخدام مجلدات النظام والبرامج كوجهة للاستعادة: {0}.",
            "सिस्टम और प्रोग्राम फ़ोल्डरों का उपयोग पुनर्स्थापना के लिए नहीं किया जा सकता: {0}।", "সিস্টেম ও প্রোগ্রাম ফোল্ডার পুনরুদ্ধারের জন্য ব্যবহার করা যাবে না: {0}।", "سسٹم اور پروگرام فولڈرز کو بحالی کے لیے استعمال نہیں کیا جا سکتا: {0}۔", "不能将系统和程序文件夹用作恢复目标：{0}。")
        Add("Выберите другую пустую папку: нельзя восстанавливать в текущую рабочую папку или рядом с ней внутри неё ({0}).",
            "Choose another empty folder: you cannot restore into or over the live working folder ({0}).", "Виберіть іншу порожню папку: не можна відновлювати в поточну робочу папку або поверх неї ({0}).", "Wählen Sie einen anderen leeren Ordner: Eine Wiederherstellung in oder über den aktiven Arbeitsordner ist nicht zulässig ({0}).", "Scegli un'altra cartella vuota: non è possibile ripristinare dentro o sopra la cartella di lavoro attiva ({0}).",
            "Elija otra carpeta vacía: no se puede restaurar dentro ni sobre la carpeta de trabajo activa ({0}).", "Choisissez un autre dossier vide : impossible de restaurer dans ou sur le dossier de travail actif ({0}).", "Escolha outra pasta vazia: não é possível restaurar dentro ou sobre a pasta de trabalho ativa ({0}).", "اختر مجلدًا فارغًا آخر: لا يمكن الاستعادة داخل مجلد العمل الحالي أو فوقه ({0}).",
            "कोई अन्य खाली फ़ोल्डर चुनें: सक्रिय कार्य फ़ोल्डर के भीतर या उसके ऊपर पुनर्स्थापित नहीं किया जा सकता ({0})।", "অন্য একটি খালি ফোল্ডার বেছে নিন: সক্রিয় কাজের ফোল্ডারের ভেতরে বা ওপরে পুনরুদ্ধার করা যাবে না ({0})।", "کوئی اور خالی فولڈر منتخب کریں: فعال ورکنگ فولڈر کے اندر یا اس کے اوپر بحال نہیں کیا جا سکتا ({0})۔", "请选择另一个空文件夹：无法恢复到当前工作文件夹内或覆盖它（{0}）。")
        Add("По указанному пути уже находится файл, а не папка: {0}. Существующие файлы не затронуты.",
            "The specified path points to an existing file, not a folder: {0}. Existing files remain untouched.", "За вказаним шляхом уже міститься файл, а не папка: {0}. Наявні файли не зачеплено.", "Unter dem angegebenen Pfad befindet sich bereits eine Datei statt eines Ordners: {0}. Vorhandene Dateien bleiben unberührt.", "Il percorso indicato corrisponde già a un file e non a una cartella: {0}. I file esistenti restano invariati.",
            "La ruta indicada corresponde a un archivo existente, no a una carpeta: {0}. Los archivos existentes no se han modificado.", "Le chemin indiqué correspond déjà à un fichier et non à un dossier : {0}. Les fichiers existants restent intacts.", "O caminho informado já aponta para um arquivo, e não para uma pasta: {0}. Os arquivos existentes permanecem intactos.", "المسار المحدّد يشير إلى ملف موجود وليس مجلدًا: {0}. بقيت الملفات الموجودة دون مساس.",
            "दिया गया पथ फ़ोल्डर के बजाय पहले से मौजूद फ़ाइल की ओर इंगित करता है: {0}। मौजूदा फ़ाइलें सुरक्षित हैं।", "উল্লিখিত পথে একটি ফোল্ডারের বদলে আগে থেকেই একটি ফাইল রয়েছে: {0}। বিদ্যমান ফাইলগুলো অক্ষত আছে।", "مذکورہ راستے پر فولڈر کے بجائے پہلے سے ایک فائل موجود ہے: {0}۔ موجودہ فائلیں محفوظ ہیں۔", "指定路径已是现有文件而非文件夹：{0}。现有文件未受影响。")
        Add("Выбранная папка уже содержит файлы: {0}. Выберите новую или пустую папку; существующие файлы не затронуты.",
            "The selected folder already contains files: {0}. Choose a new or empty folder; existing files remain untouched.", "Вибрана папка вже містить файли: {0}. Виберіть нову або порожню папку; наявні файли не зачеплено.", "Der ausgewählte Ordner enthält bereits Dateien: {0}. Wählen Sie einen neuen oder leeren Ordner; vorhandene Dateien bleiben unberührt.", "La cartella selezionata contiene già dei file: {0}. Scegli una cartella nuova o vuota; i file esistenti restano invariati.",
            "La carpeta seleccionada ya contiene archivos: {0}. Elija una carpeta nueva o vacía; los archivos existentes no se han modificado.", "Le dossier sélectionné contient déjà des fichiers : {0}. Choisissez un dossier nouveau ou vide ; les fichiers existants restent intacts.", "A pasta selecionada já contém arquivos: {0}. Escolha uma pasta nova ou vazia; os arquivos existentes permanecem intactos.", "المجلد المحدد يحتوي بالفعل على ملفات: {0}. اختر مجلدًا جديدًا أو فارغًا؛ بقيت الملفات الموجودة دون مساس.",
            "चयनित फ़ोल्डर में पहले से फ़ाइलें हैं: {0}। कोई नया या खाली फ़ोल्डर चुनें; मौजूदा फ़ाइलें सुरक्षित हैं।", "নির্বাচিত ফোল্ডারে আগে থেকেই ফাইল রয়েছে: {0}। একটি নতুন বা খালি ফোল্ডার বেছে নিন; বিদ্যমান ফাইলগুলো অক্ষত আছে।", "منتخب کردہ فولڈر میں پہلے سے فائلیں موجود ہیں: {0}۔ نیا یا خالی فولڈر منتخب کریں؛ موجودہ فائلیں محفوظ ہیں۔", "所选文件夹已包含文件：{0}。请选择新建或空文件夹；现有文件未受影响。")
        Add("Родительская папка не существует: {0}. Создайте её или выберите другую папку.",
            "The parent folder does not exist: {0}. Create it or choose another folder.", "Батьківська папка не існує: {0}. Створіть її або виберіть іншу папку.", "Der übergeordnete Ordner ist nicht vorhanden: {0}. Erstellen Sie ihn oder wählen Sie einen anderen Ordner.", "La cartella superiore non esiste: {0}. Creala o scegli un'altra cartella.",
            "La carpeta principal no existe: {0}. Créela o elija otra carpeta.", "Le dossier parent n'existe pas : {0}. Créez-le ou choisissez un autre dossier.", "A pasta pai não existe: {0}. Crie-a ou escolha outra pasta.", "المجلد الأصل غير موجود: {0}. أنشئه أو اختر مجلدًا آخر.",
            "मूल फ़ोल्डर मौजूद नहीं है: {0}। इसे बनाएँ या कोई अन्य फ़ोल्डर चुनें।", "অভিভাবক ফোল্ডারটি বিদ্যমান নেই: {0}। এটি তৈরি করুন বা অন্য ফোল্ডার বেছে নিন।", "بنیادی فولڈر موجود نہیں ہے: {0}۔ اسے بنائیں یا کوئی دوسرا فولڈر منتخب کریں۔", "父文件夹不存在：{0}。请先创建它或选择其他文件夹。")
        Add("Нет прав на запись в выбранную папку: {0}. Существующие файлы не затронуты.",
            "No write permission for the selected folder: {0}. Existing files remain untouched.", "Немає прав на запис до вибраної папки: {0}. Наявні файли не зачеплено.", "Keine Schreibberechtigung für den ausgewählten Ordner: {0}. Vorhandene Dateien bleiben unberührt.", "Nessuna autorizzazione di scrittura per la cartella selezionata: {0}. I file esistenti restano invariati.",
            "No tiene permiso de escritura en la carpeta seleccionada: {0}. Los archivos existentes no se han modificado.", "Aucune autorisation d'écriture dans le dossier sélectionné : {0}. Les fichiers existants restent intacts.", "Sem permissão de gravação na pasta selecionada: {0}. Os arquivos existentes permanecem intactos.", "لا توجد صلاحية للكتابة في المجلد المحدد: {0}. بقيت الملفات الموجودة دون مساس.",
            "चयनित फ़ोल्डर में लिखने की अनुमति नहीं है: {0}। मौजूदा फ़ाइलें सुरक्षित हैं।", "নির্বাচিত ফোল্ডারে লেখার অনুমতি নেই: {0}। বিদ্যমান ফাইলগুলো অক্ষত আছে।", "منتخب کردہ فولڈر میں لکھنے کی اجازت نہیں ہے: {0}۔ موجودہ فائلیں محفوظ ہیں۔", "没有所选文件夹的写入权限：{0}。现有文件未受影响。")
        Add("На диске недостаточно свободного места для восстановления в {0}. Существующие файлы не затронуты.",
            "Not enough free disk space to restore into {0}. Existing files remain untouched.", "На диску недостатньо вільного місця для відновлення в {0}. Наявні файли не зачеплено.", "Auf dem Datenträger ist nicht genügend freier Speicherplatz für die Wiederherstellung nach {0}. Vorhandene Dateien bleiben unberührt.", "Spazio su disco insufficiente per ripristinare in {0}. I file esistenti restano invariati.",
            "No hay suficiente espacio libre en el disco para restaurar en {0}. Los archivos existentes no se han modificado.", "Espace disque insuffisant pour restaurer dans {0}. Les fichiers existants restent intacts.", "Não há espaço livre suficiente em disco para restaurar em {0}. Os arquivos existentes permanecem intactos.", "لا توجد مساحة حرة كافية على القرص للاستعادة إلى {0}. بقيت الملفات الموجودة دون مساس.",
            "{0} में पुनर्स्थापित करने के लिए डिस्क पर पर्याप्त खाली स्थान नहीं है। मौजूदा फ़ाइलें सुरक्षित हैं।", "{0}-এ পুনরুদ্ধার করার জন্য ডিস্কে পর্যাপ্ত খালি জায়গা নেই। বিদ্যমান ফাইলগুলো অক্ষত আছে।", "{0} میں بحال کرنے کے لیے ڈسک پر کافی خالی جگہ نہیں ہے۔ موجودہ فائلیں محفوظ ہیں۔", "磁盘可用空间不足，无法恢复到 {0}。现有文件未受影响。")
        Add("Не удалось запустить FileDO для восстановления копии. Существующие файлы не затронуты.",
            "Could not start FileDO to restore the copy. Existing files remain untouched.", "Не вдалося запустити FileDO для відновлення копії. Наявні файли не зачеплено.", "FileDO konnte zum Wiederherstellen der Kopie nicht gestartet werden. Vorhandene Dateien bleiben unberührt.", "Impossibile avviare FileDO per ripristinare la copia. I file esistenti restano invariati.",
            "No se pudo iniciar FileDO para restaurar la copia. Los archivos existentes no se han modificado.", "Impossible de démarrer FileDO pour restaurer la copie. Les fichiers existants restent intacts.", "Não foi possível iniciar o FileDO para restaurar a cópia. Os arquivos existentes permanecem intactos.", "تعذّر تشغيل FileDO لاستعادة النسخة. بقيت الملفات الموجودة دون مساس.",
            "कॉपी पुनर्स्थापित करने के लिए FileDO शुरू नहीं हो सका। मौजूदा फ़ाइलें सुरक्षित हैं।", "কপি পুনরুদ্ধার করতে FileDO চালু করা যায়নি। বিদ্যমান ফাইলগুলো অক্ষত আছে।", "کاپی بحال کرنے کے لیے FileDO شروع نہیں ہو سکا۔ موجودہ فائلیں محفوظ ہیں۔", "无法启动 FileDO 来恢复副本。现有文件未受影响。")
        Add("Восстановление остановлено до записи, чтобы не перезаписать существующие файлы в {0}.",
            "Restore stopped before writing so existing files in {0} are not overwritten.", "Відновлення зупинено до запису, щоб не перезаписати наявні файли в {0}.", "Die Wiederherstellung wurde vor dem Schreiben gestoppt, um vorhandene Dateien in {0} nicht zu überschreiben.", "Ripristino interrotto prima della scrittura per non sovrascrivere i file esistenti in {0}.",
            "La restauración se detuvo antes de escribir para no sobrescribir los archivos existentes en {0}.", "La restauration a été arrêtée avant toute écriture afin de ne pas écraser les fichiers existants dans {0}.", "A restauração foi interrompida antes da gravação para não sobrescrever os arquivos existentes em {0}.", "توقفت الاستعادة قبل الكتابة حتى لا يتم استبدال الملفات الموجودة في {0}.",
            "पुनर्स्थापना लिखने से पहले रोक दी गई ताकि {0} में मौजूद फ़ाइलें ओवरराइट न हों।", "{0}-এর বিদ্যমান ফাইল যাতে মুছে না যায় সেজন্য লেখার আগেই পুনরুদ্ধার থামানো হয়েছে।", "بحالی لکھنے سے پہلے روک دی گئی تاکہ {0} میں موجود فائلیں اوور رائٹ نہ ہوں۔", "恢复已在写入前停止，以免覆盖 {0} 中的现有文件。")
        Add("Не удалось завершить восстановление копии {0}. Исходная папка и резервная копия не изменены.",
            "Could not complete restoring copy {0}. The live source folder and backup copy remain unchanged.", "Не вдалося завершити відновлення копії {0}. Вихідна папка та резервна копія не змінені.", "Die Wiederherstellung der Kopie {0} konnte nicht abgeschlossen werden. Der aktive Quellordner und die Sicherungskopie bleiben unverändert.", "Impossibile completare il ripristino della copia {0}. La cartella di origine attiva e la copia di backup restano invariate.",
            "No se pudo completar la restauración de la copia {0}. La carpeta de origen activa y la copia de seguridad permanecen sin cambios.", "Impossible de terminer la restauration de la copie {0}. Le dossier source actif et la copie de sauvegarde restent inchangés.", "Não foi possível concluir a restauração da cópia {0}. A pasta de origem ativa e a cópia de backup permanecem inalteradas.", "تعذّر إكمال استعادة النسخة {0}. بقي مجلد المصدر الحالي والنسخة الاحتياطية دون تغيير.",
            "कॉपी {0} की पुनर्स्थापना पूरी नहीं हो सकी। सक्रिय स्रोत फ़ोल्डर और बैकअप कॉपी अपरिवर्तित हैं।", "কপি {0} পুনরুদ্ধার সম্পূর্ণ করা যায়নি। মূল উৎস ফোল্ডার এবং ব্যাকআপ কপি অপরিবর্তিত রয়েছে।", "کاپی {0} کی بحالی مکمل نہیں ہو سکی۔ اصل ماخذ فولڈر اور بیک اپ کاپی تبدیل نہیں ہوئیں۔", "无法完成副本 {0} 的恢复。当前源文件夹和备份副本保持不变。")
        Add("FileDO не подтвердил успешное завершение восстановления {0}. Проверьте содержимое папки назначения.",
            "FileDO did not confirm successful completion of restoring {0}. Check the destination folder contents.", "FileDO не підтвердив успішне завершення відновлення {0}. Перевірте вміст папки призначення.", "FileDO hat den erfolgreichen Abschluss der Wiederherstellung von {0} nicht bestätigt. Prüfen Sie den Inhalt des Zielordners.", "FileDO non ha confermato il completamento del ripristino di {0}. Controlla il contenuto della cartella di destinazione.",
            "FileDO no confirmó la finalización correcta de la restauración de {0}. Revise el contenido de la carpeta de destino.", "FileDO n'a pas confirmé la réussite de la restauration de {0}. Vérifiez le contenu du dossier de destination.", "O FileDO não confirmou a conclusão bem-sucedida da restauração de {0}. Verifique o conteúdo da pasta de destino.", "لم يؤكّد FileDO اكتمال استعادة {0} بنجاح. تحقّق من محتوى مجلد الوجهة.",
            "FileDO ने {0} की पुनर्स्थापना के सफल समापन की पुष्टि नहीं की। गंतव्य फ़ोल्डर की सामग्री जांचें।", "FileDO {0} পুনরুদ্ধার সফলভাবে সম্পন্ন হওয়ার নিশ্চয়তা দেয়নি। গন্তব্য ফোল্ডারের বিষয়বস্তু পরীক্ষা করুন।", "FileDO نے {0} کی بحالی کے کامیابی سے مکمل ہونے کی تصدیق نہیں کی۔ منزل کے فولڈر کا مواد چیک کریں۔", "FileDO 未确认 {0} 的恢复是否成功完成。请检查目标文件夹内容。")
        Add("Восстановление прервано. Резервная копия и исходная папка не изменены.",
            "Restore was cancelled. The backup copy and live source folder remain unchanged.", "Відновлення перервано. Резервну копію та вихідну папку не змінено.", "Die Wiederherstellung wurde abgebrochen. Die Sicherungskopie und der aktive Quellordner bleiben unverändert.", "Ripristino annullato. La copia di backup e la cartella di origine attiva restano invariate.",
            "Se canceló la restauración. La copia de seguridad y la carpeta de origen activa permanecen sin cambios.", "La restauration a été annulée. La copie de sauvegarde et le dossier source actif restent inchangés.", "A restauração foi cancelada. A cópia de backup e a pasta de origem ativa permanecem inalteradas.", "تم إلغاء الاستعادة. بقيت النسخة الاحتياطية ومجلد المصدر الحالي دون تغيير.",
            "पुनर्स्थापना रद्द कर दी गई। बैकअप कॉपी और सक्रिय स्रोत फ़ोल्डर अपरिवर्तित हैं।", "পুনরুদ্ধার বাতিল করা হয়েছে। ব্যাকআপ কপি এবং মূল উৎস ফোল্ডার অপরিবর্তিত রয়েছে।", "بحالی منسوخ کر دی گئی۔ بیک اپ کاپی اور اصل ماخذ فولڈر تبدیل نہیں ہوئے۔", "恢复已取消。备份副本和当前源文件夹保持不变。")
        Add("Не удалось восстановить резервную копию.",
            "Could not restore the backup copy.", "Не вдалося відновити резервну копію.", "Die Sicherungskopie konnte nicht wiederhergestellt werden.", "Impossibile ripristinare la copia di backup.",
            "No se pudo restaurar la copia de seguridad.", "Impossible de restaurer la copie de sauvegarde.", "Não foi possível restaurar a cópia de backup.", "تعذّرت استعادة النسخة الاحتياطية.",
            "बैकअप कॉपी पुनर्स्थापित नहीं की जा सकी।", "ব্যাকআপ কপি পুনরুদ্ধার করা যায়নি।", "بیک اپ کاپی بحال نہیں کی جا سکی۔", "无法恢复备份副本。")
        Add("Не удалось открыть защищённый контейнер: пароль может быть неверным, файл может не быть контейнером, либо его изменили ({0}).",
            "Could not open the protected container: the password may be wrong, the file may not be a container, or it was modified ({0}).",
            "Не вдалося відкрити захищений контейнер: пароль може бути неправильним, файл може не бути контейнером або його змінили ({0}).",
            "Der geschützte Container konnte nicht geöffnet werden: Das Passwort ist möglicherweise falsch, die Datei ist kein Container oder sie wurde verändert ({0}).",
            "Impossibile aprire il contenitore protetto: la password potrebbe essere errata, il file potrebbe non essere un contenitore o è stato modificato ({0}).",
            "No se pudo abrir el contenedor protegido: la contraseña puede ser incorrecta, el archivo puede no ser un contenedor o fue modificado ({0}).",
            "Impossible d'ouvrir le conteneur protégé : le mot de passe est peut-être incorrect, le fichier n'est peut-être pas un conteneur ou il a été modifié ({0}).",
            "Não foi possível abrir o contêiner protegido: a senha pode estar incorreta, o arquivo pode não ser um contêiner ou foi modificado ({0}).",
            "تعذّر فتح الحاوية المحمية: قد تكون كلمة المرور غير صحيحة، أو قد لا يكون الملف حاوية، أو تم تعديله ({0}).",
            "सुरक्षित कंटेनर खोला नहीं जा सका: पासवर्ड गलत हो सकता है, फ़ाइल कंटेनर नहीं हो सकती, या इसमें बदलाव किया गया है ({0})।",
            "সুরক্ষিত কন্টেইনার খোলা যায়নি: পাসওয়ার্ড ভুল হতে পারে, ফাইলটি কন্টেইনার না-ও হতে পারে, অথবা এটি পরিবর্তন করা হয়েছে ({0})।",
            "محفوظ کنٹینر کھولا نہیں جا سکا: پاس ورڈ غلط ہو سکتا ہے، فائل کنٹینر نہیں ہو سکتی، یا اس میں تبدیلی کی گئی ہے ({0})۔",
            "无法打开受保护的容器：密码可能错误、文件可能不是容器，或文件已被修改（{0}）。")
        Add("Защищённый контейнер повреждён или неполон ({0}).",
            "The protected container is damaged or incomplete ({0}).",
            "Захищений контейнер пошкоджено або він неповний ({0}).",
            "Der geschützte Container ist beschädigt oder unvollständig ({0}).",
            "Il contenitore protetto è danneggiato o incompleto ({0}).",
            "El contenedor protegido está dañado o incompleto ({0}).",
            "Le conteneur protégé est endommagé ou incomplet ({0}).",
            "O contêiner protegido está danificado ou incompleto ({0}).",
            "الحاوية المحمية تالفة أو غير مكتملة ({0}).",
            "सुरक्षित कंटेनर क्षतिग्रस्त या अधूरा है ({0})।",
            "সুরক্ষিত কন্টেইনারটি ক্ষতিগ্রস্ত বা অসম্পূর্ণ ({0})।",
            "محفوظ کنٹینر خراب یا نامکمل ہے ({0})۔",
            "受保护的容器已损坏或不完整（{0}）。")
        Add("Этот защищённый контейнер создан неподдерживаемой версией формата ({0}).",
            "This protected container was created by an unsupported format version ({0}).",
            "Цей захищений контейнер створено непідтримуваною версією формату ({0}).",
            "Dieser geschützte Container wurde mit einer nicht unterstützten Formatversion erstellt ({0}).",
            "Questo contenitore protetto è stato creato con una versione di formato non supportata ({0}).",
            "Este contenedor protegido fue creado con una versión de formato no compatible ({0}).",
            "Ce conteneur protégé a été créé avec une version de format non prise en charge ({0}).",
            "Este contêiner protegido foi criado com uma versão de formato incompatível ({0}).",
            "تم إنشاء هذه الحاوية المحمية بإصدار تنسيق غير مدعوم ({0}).",
            "यह सुरक्षित कंटेनर एक असमर्थित फ़ॉर्मेट संस्करण द्वारा बनाया गया था ({0})।",
            "এই সুরক্ষিত কন্টেইনারটি একটি অসমর্থিত ফরম্যাট সংস্করণ দিয়ে তৈরি করা হয়েছে ({0})।",
            "یہ محفوظ کنٹینر ایک غیر تعاون یافتہ فارمیٹ ورژن کے ذریعے بنایا گیا ہے ({0})۔",
            "此受保护容器由不受支持的格式版本创建（{0}）。")
        Add("Не удалось открыть защищённую резервную копию {0}: пароль может быть неверным, файл может не быть контейнером, либо его изменили. Существующие файлы не затронуты.",
            "Could not open the protected backup copy {0}: the password may be wrong, the file may not be a container, or it was modified. Existing files remain untouched.",
            "Не вдалося відкрити захищену резервну копію {0}: пароль може бути неправильним, файл може не бути контейнером або його змінили. Наявні файли не зачеплено.",
            "Die geschützte Sicherungskopie {0} konnte nicht geöffnet werden: Das Passwort ist möglicherweise falsch, die Datei ist kein Container oder sie wurde verändert. Vorhandene Dateien bleiben unberührt.",
            "Impossibile aprire la copia di backup protetta {0}: la password potrebbe essere errata, il file potrebbe non essere un contenitore o è stato modificato. I file esistenti non sono stati modificati.",
            "No se pudo abrir la copia de seguridad protegida {0}: la contraseña puede ser incorrecta, el archivo puede no ser un contenedor o fue modificado. Los archivos existentes no se han modificado.",
            "Impossible d'ouvrir la copie de sauvegarde protégée {0} : le mot de passe est peut-être incorrect, le fichier n'est peut-être pas un conteneur ou il a été modifié. Les fichiers existants restent intacts.",
            "Não foi possível abrir a cópia de backup protegida {0}: a senha pode estar incorreta, o arquivo pode não ser um contêiner ou foi modificado. Os arquivos existentes permanecem intactos.",
            "تعذّر فتح النسخة الاحتياطية المحمية {0}: قد تكون كلمة المرور غير صحيحة، أو قد لا يكون الملف حاوية، أو تم تعديله. بقيت الملفات الموجودة دون مساس.",
            "सुरक्षित बैकअप कॉपी {0} खोली नहीं जा सकी: पासवर्ड गलत हो सकता है, फ़ाइल कंटेनर नहीं हो सकती, या इसमें बदलाव किया गया है। मौजूदा फ़ाइलें सुरक्षित हैं।",
            "সুরক্ষিত ব্যাকআপ কপি {0} খোলা যায়নি: পাসওয়ার্ড ভুল হতে পারে, ফাইলটি কন্টেইনার না-ও হতে পারে, অথবা এটি পরিবর্তন করা হয়েছে। বিদ্যমান ফাইলগুলো অক্ষত আছে।",
            "محفوظ بیک اپ کاپی {0} کھولی نہیں جا سکی: پاس ورڈ غلط ہو سکتا ہے، فائل کنٹینر نہیں ہو سکتی، یا اس میں تبدیلی کی گئی ہے۔ موجودہ فائلیں محفوظ ہیں۔",
            "无法打开受保护的备份副本 {0}：密码可能错误、文件可能不是容器，或文件已被修改。现有文件未受影响。")
        Add("Формат защищённой резервной копии {0} не поддерживается этой версией FileDO. Существующие файлы не затронуты.",
            "The format of the protected backup copy {0} is not supported by this version of FileDO. Existing files remain untouched.",
            "Формат захищеної резервної копії {0} не підтримується цією версією FileDO. Наявні файли не зачеплено.",
            "Das Format der geschützten Sicherungskopie {0} wird von dieser Version von FileDO nicht unterstützt. Vorhandene Dateien bleiben unberührt.",
            "Il formato della copia di backup protetta {0} non è supportato da questa versione di FileDO. I file esistenti non sono stati modificati.",
            "El formato de la copia de seguridad protegida {0} no es compatible con esta versión de FileDO. Los archivos existentes no se han modificado.",
            "Le format de la copie de sauvegarde protégée {0} n'est pas pris en charge par cette version de FileDO. Les fichiers existants restent intacts.",
            "O formato da cópia de backup protegida {0} não é compatível com esta versão do FileDO. Os arquivos existentes permanecem intactos.",
            "تنسيق النسخة الاحتياطية المحمية {0} غير مدعوم في هذا الإصدار من FileDO. بقيت الملفات الموجودة دون مساس.",
            "सुरक्षित बैकअप कॉपी {0} का फ़ॉर्मेट FileDO के इस संस्करण द्वारा समर्थित नहीं है। मौजूदा फ़ाइलें सुरक्षित हैं।",
            "সুরক্ষিত ব্যাকআপ কপি {0}-এর ফরম্যাট FileDO-এর এই সংস্করণে সমর্থিত নয়। বিদ্যমান ফাইলগুলো অক্ষত আছে।",
            "محفوظ بیک اپ کاپی {0} کا فارمیٹ FileDO کے اس ورژن میں تعاون یافتہ نہیں ہے۔ موجودہ فائلیں محفوظ ہیں۔",
            "此版本的 FileDO 不支持受保护的备份副本 {0} 的格式。现有文件未受影响。")
        ' FMSWIN-0943: rows the scheduled page uses, moved here from the Share Manager's tables (it imports them back).
        Add("Автозапуском управляет Windows (пакет из Store).",
            "Autostart is managed by Windows (Store package).",
            "Автозапуском керує Windows (пакет зі Store).",
            "Der Autostart wird von Windows verwaltet (Store-Paket).",
            "L'avvio automatico è gestito da Windows (pacchetto dello Store).",
            "El inicio automático lo gestiona Windows (paquete de la Store).",
            "Le démarrage automatique est géré par Windows (paquet du Store).",
            "A inicialização automática é gerenciada pelo Windows (pacote da Store).",
            "يدير Windows التشغيل التلقائي (حزمة من المتجر).",
            "स्वतः-प्रारंभ Windows द्वारा नियंत्रित है (Store पैकेज)।",
            "স্বয়ংক্রিয় সূচনা Windows দ্বারা নিয়ন্ত্রিত (Store প্যাকেজ)।",
            "خودکار آغاز Windows کے زیرِ انتظام ہے (Store پیکیج)۔",
            "自动启动由 Windows 管理（应用商店包）。")
        Add("Название",
            "Name", "Назва", "Name", "Nome", "Nombre", "Nom", "Nome",
            "الاسم", "नाम", "নাম", "نام", "名称")
        Add("Отмена",
            "Cancel", "Скасувати", "Abbrechen", "Annulla", "Cancelar", "Annuler", "Cancelar",
            "إلغاء", "रद्द करें", "বাতিল", "منسوخ کریں", "取消")
        ' FMSWIN-0956: the editor's offer of a network path while a Windows service is registered.
        Add("Служба Windows, которая выполняет этот список, не видит букву подключённого сетевого диска. Заменить её на сетевой путь?",
            "The Windows service that runs this list does not see the letter of a mapped network drive. Replace it with the network path?",
            "Служба Windows, яка виконує цей список, не бачить літеру підключеного мережевого диска. Замінити її на мережевий шлях?",
            "Der Windows-Dienst, der diese Liste ausführt, sieht den Buchstaben eines verbundenen Netzlaufwerks nicht. Durch den Netzwerkpfad ersetzen?",
            "Il servizio di Windows che esegue questo elenco non vede la lettera di un'unità di rete connessa. Sostituirla con il percorso di rete?",
            "El servicio de Windows que ejecuta esta lista no ve la letra de una unidad de red conectada. ¿Sustituirla por la ruta de red?",
            "Le service Windows qui exécute cette liste ne voit pas la lettre d'un lecteur réseau connecté. La remplacer par le chemin réseau ?",
            "O serviço do Windows que executa esta lista não vê a letra de uma unidade de rede mapeada. Substituí-la pelo caminho de rede?",
            "خدمة Windows التي تنفّذ هذه القائمة لا ترى حرف محرك أقراص الشبكة المتصل. هل تريد استبداله بمسار الشبكة؟",
            "इस सूची को चलाने वाली Windows सेवा को जुड़े हुए नेटवर्क ड्राइव का अक्षर दिखाई नहीं देता. क्या इसे नेटवर्क पथ से बदलें?",
            "যে Windows পরিষেবা এই তালিকা চালায় সেটি সংযুক্ত নেটওয়ার্ক ড্রাইভের অক্ষর দেখতে পায় না। এটি নেটওয়ার্ক পাথ দিয়ে প্রতিস্থাপন করবেন?",
            "یہ فہرست چلانے والی Windows سروس منسلک نیٹ ورک ڈرائیو کا حرف نہیں دیکھتی۔ کیا اسے نیٹ ورک راستے سے بدل دیں؟",
            "运行此列表的 Windows 服务看不到映射网络驱动器的盘符。要将其替换为网络路径吗？")
        Add("Оставить букву диска",
            "Keep the drive letter", "Залишити літеру диска", "Laufwerksbuchstaben behalten", "Mantieni la lettera dell'unità",
            "Conservar la letra de unidad", "Garder la lettre du lecteur", "Manter a letra da unidade", "الإبقاء على حرف محرك الأقراص",
            "ड्राइव अक्षर रहने दें", "ড্রাইভ অক্ষর রাখুন", "ڈرائیو کا حرف برقرار رکھیں", "保留盘符")
        Add("Заменить на сетевой путь",
            "Replace with the network path", "Замінити на мережевий шлях", "Durch Netzwerkpfad ersetzen", "Sostituisci con il percorso di rete",
            "Sustituir por la ruta de red", "Remplacer par le chemin réseau", "Substituir pelo caminho de rede", "الاستبدال بمسار الشبكة",
            "नेटवर्क पथ से बदलें", "নেটওয়ার্ক পাথ দিয়ে প্রতিস্থাপন করুন", "نیٹ ورک راستے سے بدلیں", "替换为网络路径")
        ' FMSWIN-0943: rows the restore dialog uses, moved here from the Share Manager's tables (it imports them back).
        Add("{0} ({1})", "{0} ({1})", "{0} ({1})", "{0} ({1})", "{0} ({1})", "{0} ({1})", "{0} ({1})", "{0} ({1})", "{0} ({1})", "{0} ({1})", "{0} ({1})", "{0} ({1})", "{0}（{1}）")
        Add("Размер", "Size", "Розмір", "Größe", "Dimensione", "Tamaño", "Taille", "Tamanho", "الحجم", "आकार", "আকার", "سائز", "大小")
        Add("Открыть папку", "Open the folder", "Відкрити папку", "Ordner öffnen", "Apri cartella", "Abrir la carpeta",
            "Ouvrir le dossier", "Abrir a pasta", "فتح المجلد", "फ़ोल्डर खोलें", "ফোল্ডার খুলুন", "فولڈر کھولیں", "打开文件夹")
        ' FMSWIN-1208: a scheduled backup of a FileDO backup set.
        Add("Набор резервного копирования восстанавливается в самой FileDO.",
            "A backup set is restored in FileDO itself.",
            "Набір резервного копіювання відновлюється в самій FileDO.",
            "Ein Sicherungssatz wird in FileDO selbst wiederhergestellt.",
            "Un set di backup si ripristina in FileDO stesso.",
            "Un conjunto de copia de seguridad se restaura en el propio FileDO.",
            "Un jeu de sauvegarde se restaure dans FileDO lui-même.",
            "Um conjunto de backup é restaurado no próprio FileDO.",
            "تتم استعادة مجموعة النسخ الاحتياطي في FileDO نفسه.",
            "बैकअप सेट FileDO में ही पुनर्स्थापित किया जाता है।",
            "ব্যাকআপ সেট FileDO থেকেই পুনরুদ্ধার করা হয়।",
            "بیک اپ سیٹ خود FileDO میں بحال کیا جاتا ہے۔",
            "备份集需在 FileDO 中恢复。")
        Add("Одну папку",
            "One folder",
            "Одну папку",
            "Einen Ordner",
            "Una cartella",
            "Una carpeta",
            "Un dossier",
            "Uma pasta",
            "مجلدًا واحدًا",
            "एक फ़ोल्डर",
            "একটি ফোল্ডার",
            "ایک فولڈر",
            "单个文件夹")
        Add("Набор FileDO",
            "FileDO set",
            "Набір FileDO",
            "FileDO-Satz",
            "Set FileDO",
            "Conjunto de FileDO",
            "Jeu FileDO",
            "Conjunto do FileDO",
            "مجموعة FileDO",
            "FileDO सेट",
            "FileDO সেট",
            "FileDO سیٹ",
            "FileDO 备份集")
        Add("Что копировать",
            "What to back up",
            "Що копіювати",
            "Was gesichert wird",
            "Cosa salvare",
            "Qué copiar",
            "Quoi sauvegarder",
            "O que copiar",
            "ما يُنسخ احتياطيًا",
            "किसका बैकअप लें",
            "কী ব্যাকআপ হবে",
            "کس کا بیک اپ لیں",
            "备份内容")
        Add("Наборы FileDO",
            "FileDO sets",
            "Набори FileDO",
            "FileDO-Sätze",
            "Set FileDO",
            "Conjuntos de FileDO",
            "Jeux FileDO",
            "Conjuntos do FileDO",
            "مجموعات FileDO",
            "FileDO सेट",
            "FileDO সেটসমূহ",
            "FileDO سیٹس",
            "FileDO 备份集")
        Add("Выберите набор",
            "Choose a set",
            "Виберіть набір",
            "Satz wählen",
            "Scegli un set",
            "Elija un conjunto",
            "Choisissez un jeu",
            "Escolha um conjunto",
            "اختر مجموعة",
            "सेट चुनें",
            "সেট বাছুন",
            "سیٹ منتخب کریں",
            "请选择备份集")
        Add("Наборы резервного копирования недоступны: установленный FileDO не умеет с ними работать. Обновите компонент FileDO.",
            "Backup sets are unavailable: the installed FileDO cannot work with them. Update the FileDO component.",
            "Набори резервного копіювання недоступні: встановлений FileDO не вміє з ними працювати. Оновіть компонент FileDO.",
            "Sicherungssätze sind nicht verfügbar: Das installierte FileDO kann nicht damit arbeiten. Aktualisieren Sie die FileDO-Komponente.",
            "I set di backup non sono disponibili: il FileDO installato non sa usarli. Aggiorna il componente FileDO.",
            "Los conjuntos de copia de seguridad no están disponibles: el FileDO instalado no puede trabajar con ellos. Actualice el componente FileDO.",
            "Les jeux de sauvegarde sont indisponibles : le FileDO installé ne sait pas les utiliser. Mettez à jour le composant FileDO.",
            "Os conjuntos de backup não estão disponíveis: o FileDO instalado não trabalha com eles. Atualize o componente FileDO.",
            "مجموعات النسخ الاحتياطي غير متاحة: إصدار FileDO المثبت لا يتعامل معها. حدّث مكوّن FileDO.",
            "बैकअप सेट उपलब्ध नहीं हैं: स्थापित FileDO उनके साथ काम नहीं कर सकता। FileDO घटक अद्यतन करें।",
            "ব্যাকআপ সেট উপলব্ধ নয়: ইনস্টল করা FileDO এগুলো নিয়ে কাজ করতে পারে না। FileDO উপাদান আপডেট করুন।",
            "بیک اپ سیٹس دستیاب نہیں: انسٹال شدہ FileDO ان کے ساتھ کام نہیں کر سکتا۔ FileDO جزو اپ ڈیٹ کریں۔",
            "备份集不可用：已安装的 FileDO 无法处理备份集。请更新 FileDO 组件。")
        Add("FileDO не смог прочитать список наборов.",
            "FileDO could not read the list of sets.",
            "FileDO не зміг прочитати список наборів.",
            "FileDO konnte die Liste der Sätze nicht lesen.",
            "FileDO non è riuscito a leggere l'elenco dei set.",
            "FileDO no pudo leer la lista de conjuntos.",
            "FileDO n'a pas pu lire la liste des jeux.",
            "O FileDO não conseguiu ler a lista de conjuntos.",
            "تعذّر على FileDO قراءة قائمة المجموعات.",
            "FileDO सेटों की सूची नहीं पढ़ सका।",
            "FileDO সেটের তালিকা পড়তে পারেনি।",
            "FileDO سیٹس کی فہرست نہیں پڑھ سکا۔",
            "FileDO 无法读取备份集列表。")
        Add("В FileDO нет ни одного набора. Создайте набор в FileDO и откройте операцию снова.",
            "FileDO has no sets. Create a set in FileDO and open the operation again.",
            "У FileDO немає жодного набору. Створіть набір у FileDO і відкрийте операцію знову.",
            "FileDO hat keine Sätze. Legen Sie in FileDO einen Satz an und öffnen Sie den Vorgang erneut.",
            "FileDO non ha alcun set. Crea un set in FileDO e riapri l'operazione.",
            "FileDO no tiene conjuntos. Cree un conjunto en FileDO y vuelva a abrir la operación.",
            "FileDO ne contient aucun jeu. Créez un jeu dans FileDO puis rouvrez l'opération.",
            "O FileDO não tem nenhum conjunto. Crie um conjunto no FileDO e abra a operação novamente.",
            "لا توجد مجموعات في FileDO. أنشئ مجموعة في FileDO ثم افتح العملية من جديد.",
            "FileDO में कोई सेट नहीं है। FileDO में सेट बनाएँ और ऑपरेशन फिर खोलें।",
            "FileDO-তে কোনো সেট নেই। FileDO-তে একটি সেট তৈরি করে অপারেশনটি আবার খুলুন।",
            "FileDO میں کوئی سیٹ نہیں۔ FileDO میں سیٹ بنائیں اور آپریشن دوبارہ کھولیں۔",
            "FileDO 中没有备份集。请在 FileDO 中创建备份集，然后重新打开此操作。")
        Add("Выберите набор FileDO.",
            "Choose a FileDO set.",
            "Виберіть набір FileDO.",
            "Wählen Sie einen FileDO-Satz.",
            "Scegli un set FileDO.",
            "Elija un conjunto de FileDO.",
            "Choisissez un jeu FileDO.",
            "Escolha um conjunto do FileDO.",
            "اختر مجموعة FileDO.",
            "कोई FileDO सेट चुनें।",
            "একটি FileDO সেট বাছুন।",
            "FileDO سیٹ منتخب کریں۔",
            "请选择 FileDO 备份集。")
        Add("Набор FileDO «{0}»",
            "FileDO set ""{0}""",
            "Набір FileDO «{0}»",
            "FileDO-Satz «{0}»",
            "Set FileDO «{0}»",
            "Conjunto de FileDO «{0}»",
            "Jeu FileDO « {0} »",
            "Conjunto do FileDO «{0}»",
            "مجموعة FileDO «{0}»",
            "FileDO सेट «{0}»",
            "FileDO সেট «{0}»",
            "FileDO سیٹ «{0}»",
            "FileDO 备份集「{0}」")
        Add("набор FileDO «{0}» удалён или его папки недоступны",
            "the FileDO set ""{0}"" was removed or its folders cannot be reached",
            "набір FileDO «{0}» видалено або його папки недоступні",
            "der FileDO-Satz «{0}» wurde entfernt oder seine Ordner sind nicht erreichbar",
            "il set FileDO «{0}» è stato rimosso o le sue cartelle non sono raggiungibili",
            "el conjunto de FileDO «{0}» se eliminó o no se puede acceder a sus carpetas",
            "le jeu FileDO « {0} » a été supprimé ou ses dossiers sont inaccessibles",
            "o conjunto do FileDO «{0}» foi removido ou suas pastas estão inacessíveis",
            "أُزيلت مجموعة FileDO «{0}» أو تعذّر الوصول إلى مجلداتها",
            "FileDO सेट «{0}» हटा दिया गया है या उसके फ़ोल्डर पहुँच से बाहर हैं",
            "FileDO সেট «{0}» সরানো হয়েছে বা এর ফোল্ডারগুলোতে পৌঁছানো যাচ্ছে না",
            "FileDO سیٹ «{0}» ہٹا دیا گیا ہے یا اس کے فولڈرز تک رسائی نہیں",
            "FileDO 备份集「{0}」已删除，或其文件夹无法访问")
        Add("установленный FileDO не умеет работать с наборами резервного копирования: обновите компонент FileDO",
            "the installed FileDO cannot run backup sets: update the FileDO component",
            "встановлений FileDO не вміє працювати з наборами резервного копіювання: оновіть компонент FileDO",
            "das installierte FileDO kann keine Sicherungssätze ausführen: Aktualisieren Sie die FileDO-Komponente",
            "il FileDO installato non sa eseguire i set di backup: aggiorna il componente FileDO",
            "el FileDO instalado no puede ejecutar conjuntos de copia de seguridad: actualice el componente FileDO",
            "le FileDO installé ne sait pas exécuter les jeux de sauvegarde : mettez à jour le composant FileDO",
            "o FileDO instalado não executa conjuntos de backup: atualize o componente FileDO",
            "إصدار FileDO المثبت لا يشغّل مجموعات النسخ الاحتياطي: حدّث مكوّن FileDO",
            "स्थापित FileDO बैकअप सेट नहीं चला सकता: FileDO घटक अद्यतन करें",
            "ইনস্টল করা FileDO ব্যাকআপ সেট চালাতে পারে না: FileDO উপাদান আপডেট করুন",
            "انسٹال شدہ FileDO بیک اپ سیٹس نہیں چلا سکتا: FileDO جزو اپ ڈیٹ کریں",
            "已安装的 FileDO 无法运行备份集：请更新 FileDO 组件")
        Add("Каждый запуск сохраняет весь набор FileDO в один архив. Файлы набора не изменяются, исключения задаются в самом наборе.",
            "Each run saves the whole FileDO set into one archive. The set's files are not changed; exclusions are defined in the set itself.",
            "Кожен запуск зберігає весь набір FileDO в один архів. Файли набору не змінюються, винятки задаються в самому наборі.",
            "Jeder Lauf speichert den ganzen FileDO-Satz in ein Archiv. Die Dateien des Satzes werden nicht verändert; Ausnahmen werden im Satz selbst festgelegt.",
            "Ogni esecuzione salva l'intero set FileDO in un unico archivio. I file del set non vengono modificati; le esclusioni si definiscono nel set.",
            "Cada ejecución guarda todo el conjunto de FileDO en un archivo. Los archivos del conjunto no cambian; las exclusiones se definen en el propio conjunto.",
            "Chaque exécution enregistre tout le jeu FileDO dans une archive. Les fichiers du jeu ne sont pas modifiés ; les exclusions se définissent dans le jeu.",
            "Cada execução salva todo o conjunto do FileDO em um único arquivo. Os arquivos do conjunto não são alterados; as exclusões são definidas no próprio conjunto.",
            "يحفظ كل تشغيل مجموعة FileDO كاملة في أرشيف واحد. لا تتغير ملفات المجموعة، وتُحدَّد الاستثناءات في المجموعة نفسها.",
            "हर रन पूरे FileDO सेट को एक आर्काइव में सहेजता है। सेट की फ़ाइलें नहीं बदलतीं; अपवाद सेट में ही तय होते हैं।",
            "প্রতিটি রান পুরো FileDO সেটকে একটি আর্কাইভে সংরক্ষণ করে। সেটের ফাইল বদলায় না; বাদ দেওয়ার নিয়ম সেটেই ঠিক করা হয়।",
            "ہر رن پورے FileDO سیٹ کو ایک آرکائیو میں محفوظ کرتا ہے۔ سیٹ کی فائلیں تبدیل نہیں ہوتیں؛ استثنا سیٹ ہی میں طے ہوتے ہیں۔",
            "每次运行都会将整个 FileDO 备份集保存为一个压缩包。备份集中的文件不会被更改；排除项在备份集中设置。")
        Add("Копии старше {0} дн. удаляются после проверки новой копии.",
            "Copies older than {0} days are removed after the new copy is verified.",
            "Копії, старіші за {0} дн., видаляються після перевірки нової копії.",
            "Kopien älter als {0} Tage werden nach Prüfung der neuen Kopie entfernt.",
            "Le copie più vecchie di {0} giorni vengono rimosse dopo la verifica della nuova copia.",
            "Las copias de más de {0} días se eliminan tras verificar la copia nueva.",
            "Les copies de plus de {0} jours sont supprimées après vérification de la nouvelle copie.",
            "Cópias com mais de {0} dias são removidas após a verificação da nova cópia.",
            "تُحذف النسخ الأقدم من {0} يومًا بعد التحقق من النسخة الجديدة.",
            "{0} दिन से पुरानी प्रतियाँ नई प्रति के सत्यापन के बाद हटाई जाती हैं।",
            "{0} দিনের চেয়ে পুরোনো কপি নতুন কপি যাচাইয়ের পর মুছে ফেলা হয়।",
            "{0} دن سے پرانی کاپیاں نئی کاپی کی تصدیق کے بعد ہٹا دی جاتی ہیں۔",
            "超过 {0} 天的副本将在新副本验证后删除。")
        Add("Хранится копий: {0}. Когда набор заполнен, новая копия после проверки заменяет самую старую.",
            "Copies kept: {0}. Once they are all there, a verified new copy replaces the oldest one.",
            "Зберігається копій: {0}. Коли набір заповнений, нова копія після перевірки замінює найстарішу.",
            "Aufbewahrte Kopien: {0}. Sind alle vorhanden, ersetzt eine geprüfte neue Kopie die älteste.",
            "Copie conservate: {0}. Quando ci sono tutte, una nuova copia verificata sostituisce la più vecchia.",
            "Copias que se conservan: {0}. Cuando están todas, una copia nueva verificada sustituye a la más antigua.",
            "Copies conservées : {0}. Quand elles sont toutes là, une nouvelle copie vérifiée remplace la plus ancienne.",
            "Cópias mantidas: {0}. Quando todas existem, uma nova cópia verificada substitui a mais antiga.",
            "عدد النسخ المحفوظة: {0}. عند اكتمالها تحلّ نسخة جديدة متحقَّق منها محل الأقدم.",
            "रखी जाने वाली प्रतियाँ: {0}। सब भर जाने पर सत्यापित नई प्रति सबसे पुरानी की जगह लेती है।",
            "রাখা কপি: {0}। সব পূর্ণ হলে যাচাই করা নতুন কপি সবচেয়ে পুরোনোটির জায়গা নেয়।",
            "رکھی جانے والی کاپیاں: {0}۔ سب بھر جانے پر تصدیق شدہ نئی کاپی سب سے پرانی کی جگہ لیتی ہے۔",
            "保留副本数：{0}。达到数量后，经验证的新副本将替换最旧的副本。")
        Add("Имена копий: {0}.",
            "Copy names: {0}.",
            "Імена копій: {0}.",
            "Namen der Kopien: {0}.",
            "Nomi delle copie: {0}.",
            "Nombres de las copias: {0}.",
            "Noms des copies : {0}.",
            "Nomes das cópias: {0}.",
            "أسماء النسخ: {0}.",
            "प्रतियों के नाम: {0}।",
            "কপির নাম: {0}।",
            "کاپیوں کے نام: {0}۔",
            "副本名称：{0}。")
        Add("защищённый контейнер занят другой программой: {0}",
            "the protected container is in use by another program: {0}",
            "захищений контейнер зайнятий іншою програмою: {0}",
            "der geschützte Container wird von einem anderen Programm verwendet: {0}",
            "il contenitore protetto è in uso da un altro programma: {0}",
            "el contenedor protegido está en uso por otro programa: {0}",
            "le conteneur protégé est utilisé par un autre programme : {0}",
            "o contêiner protegido está em uso por outro programa: {0}",
            "الحاوية المحمية قيد الاستخدام بواسطة برنامج آخر: {0}",
            "सुरक्षित कंटेनर किसी अन्य प्रोग्राम द्वारा उपयोग में है: {0}",
            "সুরক্ষিত কন্টেইনারটি অন্য একটি প্রোগ্রাম ব্যবহার করছে: {0}",
            "محفوظ کنٹینر کسی دوسرے پروگرام کے زیرِ استعمال ہے: {0}",
            "受保护容器正被其他程序使用：{0}")
        Add("операция завершилась частично с ошибками: {0}",
            "the operation finished partially with errors: {0}",
            "операція завершилася частково з помилками: {0}",
            "der Vorgang wurde teilweise mit Fehlern abgeschlossen: {0}",
            "l'operazione è stata completata parzialmente con errori: {0}",
            "la operación terminó parcialmente con errores: {0}",
            "l'opération s'est terminée partiellement avec des erreurs : {0}",
            "a operação foi concluída parcialmente com erros: {0}",
            "اكتملت العملية جزئيًا مع وجود أخطاء: {0}",
            "प्रक्रिया त्रुटियों के साथ आंशिक रूप से पूरी हुई: {0}",
            "কাজটি ত্রুটিসহ আংশিকভাবে শেষ হয়েছে: {0}",
            "عمل خرابیوں کے ساتھ جزوی طور پر مکمل ہوا: {0}",
            "操作部分完成并出现错误：{0}")
    End Sub
End Class
