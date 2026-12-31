Option Strict On

' <summary>
' Strings of remote resources (007: a saved remote place - an SFTP server, or a network
' share that needs a login - opened like a folder): the resource manager window, the edit
' form, the trust and password prompts, the file and clipboard import, and the honest
' failure sentences.
'
' Three of these carry more weight than the rest and must not be softened in any language:
'
'   - the host-key prompts are a security question. "Trust this server" and "the key has
'     changed" must never read as routine; the changed-key text names both fingerprints
'     and says plainly that it may be an impersonation.
'   - a failure sentence says what actually failed (the password, the folder, the port,
'     the network) and never folds two causes into one friendly line.
'   - the PIN refusal says the folder was NOT imported and why, rather than importing it
'     half-way.
'
' Compiled by both builds for the same reason Localization.Secure.vb is: the x86 exe shares
' the source tree even though it never reaches a remote resource.
'
' See Localization.vb for the key convention.
' </summary>
Partial Public NotInheritable Class Localization

    Private Shared Sub AddResourceStrings()
        ' 216: the original resource PIN is separate from the server password.
        Add("PIN-код ресурса",
            "Resource PIN",
            "PIN-код ресурсу",
            "Ressourcen-PIN",
            "PIN della risorsa",
            "PIN del recurso",
            "Code PIN de la ressource",
            "PIN do recurso",
            "رمز PIN للمورد",
            "संसाधन का PIN",
            "রিসোর্সের PIN",
            "وسیلے کا PIN",
            "资源 PIN")

        Add("Введите PIN-код для «{0}»",
            "Enter the PIN for «{0}»",
            "Введіть PIN-код для «{0}»",
            "PIN für «{0}» eingeben",
            "Inserisci il PIN per «{0}»",
            "Introduce el PIN de «{0}»",
            "Saisissez le code PIN de « {0} »",
            "Digite o PIN de «{0}»",
            "أدخل رمز PIN للمورد «{0}»",
            "«{0}» का PIN दर्ज करें",
            "«{0}»-এর PIN লিখুন",
            "«{0}» کا PIN درج کریں",
            "输入「{0}」的 PIN")

        Add("Показать PIN-код",
            "Show PIN",
            "Показати PIN-код",
            "PIN anzeigen",
            "Mostra PIN",
            "Mostrar PIN",
            "Afficher le code PIN",
            "Mostrar PIN",
            "إظهار رمز PIN",
            "PIN दिखाएँ",
            "PIN দেখান",
            "PIN دکھائیں",
            "显示 PIN")

        Add("PIN-код не подошёл. Введите его ещё раз.",
            "The PIN was rejected. Enter it again.",
            "PIN-код не підійшов. Введіть його ще раз.",
            "Die PIN wurde abgelehnt. Bitte erneut eingeben.",
            "PIN rifiutato. Inseriscilo di nuovo.",
            "El PIN se ha rechazado. Introdúcelo de nuevo.",
            "Le code PIN a été refusé. Saisissez-le à nouveau.",
            "O PIN foi recusado. Digite-o novamente.",
            "تم رفض رمز PIN. أدخله مرة أخرى.",
            "PIN अस्वीकृत हुआ। इसे फिर दर्ज करें।",
            "PIN প্রত্যাখ্যাত হয়েছে। আবার লিখুন।",
            "PIN مسترد ہو گیا۔ اسے دوبارہ درج کریں۔",
            "PIN 被拒绝。请重新输入。")

        Add("защищено PIN-кодом",
            "protected by PIN",
            "захищено PIN-кодом",
            "durch PIN geschützt",
            "protetto da PIN",
            "protegido por PIN",
            "protégé par un code PIN",
            "protegido por PIN",
            "محمي برمز PIN",
            "PIN से सुरक्षित",
            "PIN দ্বারা সুরক্ষিত",
            "PIN سے محفوظ",
            "受 PIN 保护")

        Add("заблокировано: защита не поддерживается",
            "locked: protection is unsupported",
            "заблоковано: захист не підтримується",
            "gesperrt: Schutz wird nicht unterstützt",
            "bloccato: protezione non supportata",
            "bloqueado: protección no compatible",
            "verrouillé : protection non prise en charge",
            "bloqueado: proteção não suportada",
            "مقفل: الحماية غير مدعومة",
            "लॉक है: सुरक्षा समर्थित नहीं है",
            "লক করা: সুরক্ষা সমর্থিত নয়",
            "مقفل: تحفظ معاونت یافتہ نہیں",
            "已锁定：不支持此保护")


        Add("Будет передано {0} через медленный или тарифицируемый ресурс. Между разными серверами файл сначала скачивается, затем загружается; проверка также расходует трафик. Продолжить?",
            "{0} will be transferred over a slow or metered resource. Between different servers, files are downloaded then uploaded; verification also uses data. Continue?",
            "Буде передано {0} через повільний або тарифікований ресурс. Між різними серверами файл спочатку завантажується на ПК, потім на сервер; перевірка також витрачає трафік. Продовжити?",
            "{0} werden über eine langsame oder kostenpflichtige Verbindung übertragen. Zwischen verschiedenen Servern werden Dateien herunter- und wieder hochgeladen; auch die Prüfung verbraucht Daten. Fortfahren?",
            "Verranno trasferiti {0} tramite una risorsa lenta o a consumo. Tra server diversi i file vengono scaricati e poi caricati; anche la verifica consuma dati. Continuare?",
            "Se transferirán {0} mediante un recurso lento o de uso medido. Entre servidores distintos, los archivos se descargan y luego se suben; la verificación también consume datos. ¿Continuar?",
            "{0} seront transférés via une ressource lente ou facturée à l’usage. Entre serveurs différents, les fichiers sont téléchargés puis envoyés ; la vérification consomme aussi des données. Continuer ?",
            "Serão transferidos {0} por um recurso lento ou com cobrança por uso. Entre servidores diferentes, os arquivos são baixados e depois enviados; a verificação também consome dados. Continuar?",
            "سيتم نقل {0} عبر مورد بطيء أو محدود الاستهلاك. بين خوادم مختلفة، تُنزّل الملفات ثم تُرفع؛ ويستهلك التحقق بيانات أيضًا. هل تريد المتابعة؟",
            "धीमे या सीमित डेटा वाले संसाधन पर {0} स्थानांतरित होगा। अलग सर्वरों के बीच फ़ाइल पहले डाउनलोड, फिर अपलोड होती है; जाँच भी डेटा इस्तेमाल करती है। जारी रखें?",
            "ধীর বা মিটারযুক্ত রিসোর্সে {0} স্থানান্তর হবে। ভিন্ন সার্ভারের মধ্যে ফাইল আগে ডাউনলোড, পরে আপলোড হয়; যাচাইও ডেটা ব্যবহার করে। চালিয়ে যাবেন?",
            "سست یا محدود ڈیٹا والے وسیلے پر {0} منتقل ہوگا۔ مختلف سروروں کے درمیان فائل پہلے ڈاؤن لوڈ، پھر اپ لوڈ ہوتی ہے؛ تصدیق بھی ڈیٹا استعمال کرتی ہے۔ جاری رکھیں؟",
            "将通过慢速或按流量计费的资源传输 {0}。在不同服务器之间，文件先下载再上传；验证也会消耗流量。继续？")

        ' --- the manager window ---------------------------------------------------

        Add("Ресурсы",
            "Resources", "Ресурси", "Ressourcen", "Risorse",
            "Recursos", "Ressources", "Recursos", "الموارد",
            "संसाधन", "রিসোর্স", "وسائل", "资源")

        Add("Мои устройства",
            "My devices", "Мої пристрої", "Meine Geräte", "I miei dispositivi",
            "Mis dispositivos", "Mes appareils", "Os meus dispositivos", "أجهزتي",
            "मेरे डिवाइस", "আমার ডিভাইন", "میرے آلات", "我的设备")

        Add("Управление ресурсами..",
            "Manage resources..", "Керування ресурсами..", "Ressourcen verwalten..", "Gestisci risorse..",
            "Administrar recursos..", "Gérer les ressources..", "Gerenciar recursos..", "إدارة الموارد..",
            "संसाधन प्रबंधित करें..", "রিসোর্স পরিচালনা..", "وسائل کا انتظام..", "管理资源..")

        Add("Здесь пока нет ресурсов. Добавьте сервер вручную или импортируйте файл настроек из Share Manager (.fmscfg).",
            "There are no resources here yet. Add a server manually or import a settings file from Share Manager (.fmscfg).",
            "Тут поки немає ресурсів. Додайте сервер вручну або імпортуйте файл налаштувань із Share Manager (.fmscfg).",
            "Hier gibt es noch keine Ressourcen. Fügen Sie einen Server manuell hinzu oder importieren Sie eine Einstellungsdatei aus Share Manager (.fmscfg).",
            "Qui non ci sono ancora risorse. Aggiungere un server manualmente o importare un file di impostazioni da Share Manager (.fmscfg).",
            "Aún no hay recursos. Añada un servidor manualmente o importe un archivo de configuración de Share Manager (.fmscfg).",
            "Il n'y a pas encore de ressources ici. Ajoutez un serveur manuellement ou importez un fichier de paramètres depuis Share Manager (.fmscfg).",
            "Ainda não há recursos aqui. Adicione um servidor manualmente ou importe um arquivo de configurações do Share Manager (.fmscfg).",
            "لا توجد موارد هنا بعد. أضف خادمًا يدويًا أو استورد ملف إعدادات من Share Manager (.fmscfg).",
            "यहाँ अभी कोई संसाधन नहीं है। सर्वर हाथ से जोड़ें या Share Manager से सेटिंग फ़ाइल (.fmscfg) आयात करें।",
            "এখানে এখনও কোনো রিসোর্স নেই। হাতে সার্ভার যোগ করুন অথবা Share Manager থেকে সেটিংস ফাইল (.fmscfg) আমদানি করুন।",
            "یہاں ابھی کوئی وسیلہ نہیں ہے۔ سرور ہاتھ سے شامل کریں یا Share Manager سے ترتیبات کی فائل (.fmscfg) درآمد کریں۔",
            "这里还没有资源。请手动添加服务器，或从 Share Manager 导入设置文件 (.fmscfg)。")

        ' The grip under the Settings "Resources" table: tooltip and accessible name (the Share Manager's folder list carries the same sentence).
        Add("Потяните, чтобы изменить высоту таблицы. Двойной щелчок - автоматическая высота.",
            "Drag to change the table height. Double-click for automatic height.",
            "Потягніть, щоб змінити висоту таблиці. Подвійне клацання - автоматична висота.",
            "Ziehen, um die Höhe der Tabelle zu ändern. Doppelklick - automatische Höhe.",
            "Trascina per cambiare l'altezza della tabella. Doppio clic - altezza automatica.",
            "Arrastra para cambiar la altura de la tabla. Doble clic: altura automática.",
            "Faites glisser pour changer la hauteur du tableau. Double-clic : hauteur automatique.",
            "Arraste para alterar a altura da tabela. Clique duas vezes para a altura automática.",
            "اسحب لتغيير ارتفاع الجدول. انقر مرتين للارتفاع التلقائي.",
            "तालिका की ऊँचाई बदलने के लिए खींचें। स्वचालित ऊँचाई के लिए डबल-क्लिक करें।",
            "টেবিলের উচ্চতা বদলাতে টেনে আনুন। স্বয়ংক্রিয় উচ্চতার জন্য ডাবল-ক্লিক করুন।",
            "جدول کی اونچائی بدلنے کے لیے کھینچیں۔ خودکار اونچائی کے لیے ڈبل کلک کریں۔",
            "拖动以更改表格高度。双击恢复自动高度。")

        ' 131: the action row's list summary and the disabled-with-reason sentence.
        Add("Ресурсов: {0}",
            "Resources: {0}", "Ресурсів: {0}", "Ressourcen: {0}", "Risorse: {0}",
            "Recursos: {0}", "Ressources : {0}", "Recursos: {0}", "الموارد: {0}",
            "संसाधन: {0}", "রিসোর্স: {0}", "وسائل: {0}", "资源：{0}")

        Add("Сначала выберите ресурс в списке",
            "Select a resource in the list first",
            "Спочатку виберіть ресурс у списку",
            "Wählen Sie zuerst eine Ressource in der Liste aus",
            "Selezionare prima una risorsa nell'elenco",
            "Seleccione primero un recurso de la lista",
            "Sélectionnez d'abord une ressource dans la liste",
            "Selecione primeiro um recurso na lista",
            "حدد موردًا في القائمة أولاً",
            "पहले सूची से एक संसाधन चुनें",
            "তালিকা থেকে প্রথমে একটি রিসোর্স নির্বাচন করুন",
            "پہلے فہرست سے ایک وسیلہ منتخب کریں",
            "请先在列表中选择一个资源")

        Add("Название",
            "Name", "Назва", "Name", "Nome",
            "Nombre", "Nom", "Nome", "الاسم",
            "नाम", "নাম", "نام", "名称")

        Add("Тип:",
            "Type:", "Тип:", "Typ:", "Tipo:",
            "Tipo:", "Type :", "Tipo:", "النوع:",
            "प्रकार:", "ধরন:", "قسم:", "类型:")

        Add("Адрес",
            "Address", "Адреса", "Adresse", "Indirizzo",
            "Dirección", "Adresse", "Endereço", "العنوان",
            "पता", "ঠিকানা", "پتا", "地址")

        Add("Папка",
            "Folder", "Папка", "Ordner", "Cartella",
            "Carpeta", "Dossier", "Pasta", "المجلد",
            "फ़ोल्डर", "ফোল্ডার", "فولڈر", "文件夹")

        Add("Доступ",
            "Access", "Доступ", "Zugriff", "Accesso",
            "Acceso", "Accès", "Acesso", "الوصول",
            "पहुँच", "অ্যাক্সেস", "رسائی", "访问")

        Add("Открывался",
            "Last opened", "Відкривався", "Zuletzt geöffnet", "Ultima apertura",
            "Última apertura", "Dernière ouverture", "Última abertura", "آخر فتح",
            "आख़िरी बार खोला", "সর্বশেষ খোলা", "آخری بار کھولا", "上次打开")

        Add("только чтение",
            "read-only", "лише читання", "nur lesen", "sola lettura",
            "solo lectura", "lecture seule", "somente leitura", "للقراءة فقط",
            "केवल पढ़ने के लिए", "শুধু পড়া", "صرف پڑھنے کے لیے", "只读")

        Add("чтение и запись",
            "read and write", "читання й запис", "lesen und schreiben", "lettura e scrittura",
            "lectura y escritura", "lecture et écriture", "leitura e gravação", "للقراءة والكتابة",
            "पढ़ना और लिखना", "পড়া ও লেখা", "پڑھنا اور لکھنا", "读写")

        Add("Добавить..",
            "Add..", "Додати..", "Hinzufügen..", "Aggiungi..",
            "Añadir..", "Ajouter..", "Adicionar..", "إضافة..",
            "जोड़ें..", "যোগ করুন..", "شامل کریں..", "添加..")

        Add("Изменить..",
            "Edit..", "Змінити..", "Bearbeiten..", "Modifica..",
            "Editar..", "Modifier..", "Editar..", "تعديل..",
            "बदलें..", "সম্পাদনা..", "ترمیم..", "编辑..")

        Add("Подключиться",
            "Connect", "Підключитися", "Verbinden", "Connetti",
            "Conectar", "Se connecter", "Conectar", "اتصال",
            "कनेक्ट करें", "সংযুক্ত করুন", "کنیکٹ کریں", "连接")

        Add("Импорт из файла..",
            "Import from file..", "Імпорт із файлу..", "Aus Datei importieren..", "Importa da file..",
            "Importar de archivo..", "Importer depuis un fichier..", "Importar de arquivo..", "استيراد من ملف..",
            "फ़ाइल से आयात..", "ফাইল থেকে আমদানি..", "فائل سے درآمد..", "从文件导入..")

        Add("Импорт из буфера",
            "Import from clipboard", "Імпорт із буфера", "Aus Zwischenablage importieren", "Importa dagli appunti",
            "Importar del portapapeles", "Importer du presse-papiers", "Importar da área de transferência", "استيراد من الحافظة",
            "क्लिपबोर्ड से आयात", "ক্লিপবোর্ড থেকে আমদানি", "کلپ بورڈ سے درآمد", "从剪贴板导入")

        Add("Ресурс удалён",
            "Resource deleted", "Ресурс видалено", "Ressource gelöscht", "Risorsa eliminata",
            "Recurso eliminado", "Ressource supprimée", "Recurso excluído", "تم حذف المورد",
            "संसाधन हटा दिया गया", "রিসোর্স মুছে ফেলা হয়েছে", "وسیلہ حذف کر دیا گیا", "资源已删除")

        Add("Удалить ресурс «{0}»? Сохранённый для него пароль тоже будет удалён. Файлы на сервере не затрагиваются.",
            "Delete the resource «{0}»? The password saved for it will be deleted too. Files on the server are not affected.",
            "Видалити ресурс «{0}»? Збережений для нього пароль також буде видалено. Файли на сервері не зачіпаються.",
            "Ressource «{0}» löschen? Das dafür gespeicherte Kennwort wird ebenfalls gelöscht. Dateien auf dem Server bleiben unberührt.",
            "Eliminare la risorsa «{0}»? Verrà eliminata anche la password salvata per essa. I file sul server non vengono toccati.",
            "¿Eliminar el recurso «{0}»? También se eliminará la contraseña guardada para él. Los archivos del servidor no se tocan.",
            "Supprimer la ressource «{0}» ? Le mot de passe enregistré pour elle sera également supprimé. Les fichiers sur le serveur ne sont pas touchés.",
            "Excluir o recurso «{0}»? A senha salva para ele também será excluída. Os arquivos no servidor não são afetados.",
            "هل تريد حذف المورد «{0}»؟ ستُحذف أيضًا كلمة المرور المحفوظة له. لا تتأثر الملفات الموجودة على الخادم.",
            "क्या संसाधन «{0}» हटाएँ? उसके लिए सहेजा गया पासवर्ड भी हटा दिया जाएगा। सर्वर की फ़ाइलों पर कोई असर नहीं पड़ेगा।",
            "রিসোর্স «{0}» মুছবেন? এর জন্য সংরক্ষিত পাসওয়ার্ডও মুছে যাবে। সার্ভারের ফাইলে কোনো প্রভাব পড়বে না।",
            "وسیلہ «{0}» حذف کریں؟ اس کے لیے محفوظ پاس ورڈ بھی حذف ہو جائے گا۔ سرور کی فائلوں پر کوئی اثر نہیں پڑے گا۔",
            "要删除资源「{0}」吗？为它保存的密码也会一并删除。服务器上的文件不受影响。")

        Add("Не удалось удалить ресурс",
            "Could not delete the resource", "Не вдалося видалити ресурс", "Die Ressource konnte nicht gelöscht werden", "Impossibile eliminare la risorsa",
            "No se pudo eliminar el recurso", "Impossible de supprimer la ressource", "Não foi possível excluir o recurso", "تعذّر حذف المورد",
            "संसाधन हटाया नहीं जा सका", "রিসোর্স মুছে ফেলা যায়নি", "وسیلہ حذف نہیں ہو سکا", "无法删除资源")

        Add("Ресурс «{0}», пользователь {1}",
            "Resource «{0}», user {1}", "Ресурс «{0}», користувач {1}", "Ressource «{0}», Benutzer {1}", "Risorsa «{0}», utente {1}",
            "Recurso «{0}», usuario {1}", "Ressource «{0}», utilisateur {1}", "Recurso «{0}», usuário {1}", "المورد «{0}»، المستخدم {1}",
            "संसाधन «{0}», उपयोगकर्ता {1}", "রিসোর্স «{0}», ব্যবহারকারী {1}", "وسیلہ «{0}»، صارف {1}", "资源「{0}」，用户 {1}")

        ' --- the edit form --------------------------------------------------------

        Add("Новый ресурс",
            "New resource", "Новий ресурс", "Neue Ressource", "Nuova risorsa",
            "Nuevo recurso", "Nouvelle ressource", "Novo recurso", "مورد جديد",
            "नया संसाधन", "নতুন রিসোর্স", "نیا وسیلہ", "新建资源")

        Add("Изменить ресурс",
            "Edit resource", "Змінити ресурс", "Ressource bearbeiten", "Modifica risorsa",
            "Editar recurso", "Modifier la ressource", "Editar recurso", "تعديل المورد",
            "संसाधन बदलें", "রিসোর্স সম্পাদনা", "وسیلہ میں ترمیم", "编辑资源")

        Add("Новый сервер",
            "New server", "Новий сервер", "Neuer Server", "Nuovo server",
            "Nuevo servidor", "Nouveau serveur", "Novo servidor", "خادم جديد",
            "नया सर्वर", "নতুন সার্ভার", "نیا سرور", "新建服务器")

        Add("Название:",
            "Name:", "Назва:", "Name:", "Nome:",
            "Nombre:", "Nom :", "Nome:", "الاسم:",
            "नाम:", "নাম:", "نام:", "名称:")

        Add("SFTP-сервер",
            "SFTP server", "SFTP-сервер", "SFTP-Server", "Server SFTP",
            "Servidor SFTP", "Serveur SFTP", "Servidor SFTP", "خادم SFTP",
            "SFTP सर्वर", "SFTP সার্ভার", "SFTP سرور", "SFTP 服务器")

        Add("Сетевая папка (SMB)",
            "Network folder (SMB)", "Мережева папка (SMB)", "Netzwerkordner (SMB)", "Cartella di rete (SMB)",
            "Carpeta de red (SMB)", "Dossier réseau (SMB)", "Pasta de rede (SMB)", "مجلد شبكة (SMB)",
            "नेटवर्क फ़ोल्डर (SMB)", "নেটওয়ার্ক ফোল্ডার (SMB)", "نیٹ ورک فولڈر (SMB)", "网络文件夹 (SMB)")

        Add("Папка на SFTP-сервере или сетевая папка с паролем",
            "A folder on an SFTP server, or a network folder that needs a password",
            "Папка на SFTP-сервері або мережева папка з паролем",
            "Ordner auf einem SFTP-Server oder Netzwerkordner mit Kennwort",
            "Cartella su un server SFTP o cartella di rete con password",
            "Carpeta en un servidor SFTP o carpeta de red con contraseña",
            "Dossier sur un serveur SFTP ou dossier réseau avec mot de passe",
            "Pasta em um servidor SFTP ou pasta de rede com senha",
            "مجلد على خادم SFTP أو مجلد شبكة بكلمة مرور",
            "SFTP सर्वर पर फ़ोल्डर या पासवर्ड वाला नेटवर्क फ़ोल्डर",
            "SFTP সার্ভারের ফোল্ডার বা পাসওয়ার্ডসহ নেটওয়ার্ক ফোল্ডার",
            "SFTP سرور پر فولڈر یا پاس ورڈ والا نیٹ ورک فولڈر",
            "SFTP 服务器上的文件夹，或需要密码的网络文件夹")

        Add("Сервер:",
            "Server:", "Сервер:", "Server:", "Server:",
            "Servidor:", "Serveur :", "Servidor:", "الخادم:",
            "सर्वर:", "সার্ভার:", "سرور:", "服务器:")

        Add("Порт:",
            "Port:", "Порт:", "Port:", "Porta:",
            "Puerto:", "Port :", "Porta:", "المنفذ:",
            "पोर्ट:", "পোর্ট:", "پورٹ:", "端口:")

        Add("Пользователь:",
            "User:", "Користувач:", "Benutzer:", "Utente:",
            "Usuario:", "Utilisateur :", "Usuário:", "المستخدم:",
            "उपयोगकर्ता:", "ব্যবহারকারী:", "صارف:", "用户:")

        Add("Папка на сервере:",
            "Folder on the server:", "Папка на сервері:", "Ordner auf dem Server:", "Cartella sul server:",
            "Carpeta en el servidor:", "Dossier sur le serveur :", "Pasta no servidor:", "المجلد على الخادم:",
            "सर्वर पर फ़ोल्डर:", "সার্ভারে ফোল্ডার:", "سرور پر فولڈر:", "服务器上的文件夹:")

        Add("Сетевая папка:",
            "Network folder:", "Мережева папка:", "Netzwerkordner:", "Cartella di rete:",
            "Carpeta de red:", "Dossier réseau :", "Pasta de rede:", "مجلد الشبكة:",
            "नेटवर्क फ़ोल्डर:", "নেটওয়ার্ক ফোল্ডার:", "نیٹ ورک فولڈر:", "网络文件夹:")

        Add("Ключ сервера:",
            "Server key:", "Ключ сервера:", "Serverschlüssel:", "Chiave del server:",
            "Clave del servidor:", "Clé du serveur :", "Chave do servidor:", "مفتاح الخادم:",
            "सर्वर की कुंजी:", "সার্ভারের কী:", "سرور کی کلید:", "服务器密钥:")

        Add("ещё не запомнен: появится при первом подключении",
            "not remembered yet: it will appear on the first connection",
            "ще не запам'ятований: з'явиться під час першого підключення",
            "noch nicht gemerkt: erscheint bei der ersten Verbindung",
            "non ancora memorizzata: comparirà alla prima connessione",
            "aún no recordada: aparecerá en la primera conexión",
            "pas encore mémorisée : elle apparaîtra à la première connexion",
            "ainda não lembrada: aparecerá na primeira conexão",
            "لم يُحفظ بعد: سيظهر عند أول اتصال",
            "अभी याद नहीं रखी गई: पहले कनेक्शन पर दिखाई देगी",
            "এখনও মনে রাখা হয়নি: প্রথম সংযোগে দেখা যাবে",
            "ابھی محفوظ نہیں: پہلے کنکشن پر ظاہر ہو گی",
            "尚未记住：首次连接时会显示")

        Add("Забыть ключ сервера..",
            "Forget the server key..", "Забути ключ сервера..", "Serverschlüssel vergessen..", "Dimentica la chiave del server..",
            "Olvidar la clave del servidor..", "Oublier la clé du serveur..", "Esquecer a chave do servidor..", "نسيان مفتاح الخادم..",
            "सर्वर की कुंजी भूल जाएँ..", "সার্ভারের কী ভুলে যান..", "سرور کی کلید بھول جائیں..", "忘记服务器密钥..")

        Add("Забыть ключ сервера",
            "Forget the server key", "Забути ключ сервера", "Serverschlüssel vergessen", "Dimentica la chiave del server",
            "Olvidar la clave del servidor", "Oublier la clé du serveur", "Esquecer a chave do servidor", "نسيان مفتاح الخادم",
            "सर्वर की कुंजी भूल जाएँ", "সার্ভারের কী ভুলে যান", "سرور کی کلید بھول جائیں", "忘记服务器密钥")

        Add("Запомнить пароль (защищён средствами Windows)",
            "Remember the password (protected by Windows)", "Запам'ятати пароль (захищено засобами Windows)",
            "Kennwort merken (durch Windows geschützt)", "Ricorda la password (protetta da Windows)",
            "Recordar la contraseña (protegida por Windows)", "Mémoriser le mot de passe (protégé par Windows)",
            "Lembrar a senha (protegida pelo Windows)", "تذكّر كلمة المرور (محمية بواسطة Windows)",
            "पासवर्ड याद रखें (Windows द्वारा सुरक्षित)", "পাসওয়ার্ড মনে রাখুন (Windows দ্বারা সুরক্ষিত)",
            "پاس ورڈ یاد رکھیں (Windows سے محفوظ)", "记住密码 (由 Windows 保护)")

        Add("Пусто - оставить сохранённый пароль",
            "Empty - keep the saved password", "Порожньо - залишити збережений пароль",
            "Leer - gespeichertes Kennwort behalten", "Vuoto - mantieni la password salvata",
            "Vacío - conservar la contraseña guardada", "Vide - conserver le mot de passe enregistré",
            "Vazio - manter a senha salva", "فارغ - الإبقاء على كلمة المرور المحفوظة",
            "खाली - सहेजा हुआ पासवर्ड रखें", "খালি - সংরক্ষিত পাসওয়ার্ড রাখুন",
            "خالی - محفوظ پاس ورڈ برقرار رکھیں", "留空 - 保留已保存的密码")

        Add("Только чтение (ничего не менять на сервере)",
            "Read-only (change nothing on the server)", "Лише читання (нічого не змінювати на сервері)",
            "Nur lesen (auf dem Server nichts ändern)", "Sola lettura (non modificare nulla sul server)",
            "Solo lectura (no cambiar nada en el servidor)", "Lecture seule (ne rien modifier sur le serveur)",
            "Somente leitura (não alterar nada no servidor)", "للقراءة فقط (دون تغيير أي شيء على الخادم)",
            "केवल पढ़ने के लिए (सर्वर पर कुछ न बदलें)", "শুধু পড়া (সার্ভারে কিছু পরিবর্তন করবেন না)",
            "صرف پڑھنے کے لیے (سرور پر کچھ نہ بدلیں)", "只读 (不更改服务器上的任何内容)")

        ' --- checking the server (the probe verdicts) -----------------------------

        Add("Проверить",
            "Check", "Перевірити", "Prüfen", "Verifica",
            "Comprobar", "Vérifier", "Verificar", "فحص",
            "जाँचें", "যাচাই করুন", "جانچیں", "检查")

        Add("Проверка..",
            "Checking..", "Перевірка..", "Prüfung..", "Verifica..",
            "Comprobando..", "Vérification..", "Verificando..", "جارٍ الفحص..",
            "जाँच हो रही है..", "যাচাই হচ্ছে..", "جانچ جاری ہے..", "检查中..")

        Add("Проверять нечего: не указан адрес сервера",
            "Nothing to check: no server address given", "Перевіряти нічого: не вказано адресу сервера",
            "Nichts zu prüfen: keine Serveradresse angegeben", "Niente da verificare: l'indirizzo del server non è indicato",
            "Nada que comprobar: no se ha indicado la dirección del servidor", "Rien à vérifier : aucune adresse de serveur indiquée",
            "Nada a verificar: o endereço do servidor não foi informado", "لا شيء للفحص: لم يُحدَّد عنوان الخادم",
            "जाँचने के लिए कुछ नहीं है: सर्वर का पता नहीं दिया गया", "যাচাই করার কিছু নেই: সার্ভারের ঠিকানা দেওয়া হয়নি",
            "جانچنے کو کچھ نہیں: سرور کا پتا نہیں دیا گیا", "没有可检查的内容：未填写服务器地址")

        Add("Сервер отвечает",
            "The server responds", "Сервер відповідає", "Der Server antwortet", "Il server risponde",
            "El servidor responde", "Le serveur répond", "O servidor responde", "الخادم يستجيب",
            "सर्वर जवाब दे रहा है", "সার্ভার সাড়া দিচ্ছে", "سرور جواب دے رہا ہے", "服务器有响应")

        Add("Папка открывается",
            "The folder opens", "Папка відкривається", "Der Ordner lässt sich öffnen", "La cartella si apre",
            "La carpeta se abre", "Le dossier s'ouvre", "A pasta abre", "يمكن فتح المجلد",
            "फ़ोल्डर खुल जाता है", "ফোল্ডারটি খোলা যায়", "فولڈر کھل جاتا ہے", "文件夹可以打开")

        Add("Порт открыт, но это не SSH-сервер",
            "The port is open, but it is not an SSH server", "Порт відкрито, але це не SSH-сервер",
            "Der Port ist offen, aber es ist kein SSH-Server", "La porta è aperta, ma non è un server SSH",
            "El puerto está abierto, pero no es un servidor SSH", "Le port est ouvert, mais ce n'est pas un serveur SSH",
            "A porta está aberta, mas não é um servidor SSH", "المنفذ مفتوح، لكنه ليس خادم SSH",
            "पोर्ट खुला है, लेकिन यह SSH सर्वर नहीं है", "পোর্ট খোলা, কিন্তু এটি SSH সার্ভার নয়",
            "پورٹ کھلا ہے، لیکن یہ SSH سرور نہیں ہے", "端口已开放，但这不是 SSH 服务器")

        ' SHARE-SESSION 1.3 (iii): the peer closed the connection before any banner - not "not SSH", the transport is undetermined.
        Add("Сервер закрыл соединение, не успев ответить. Возможно, достигнут предел подключений; повторите через минуту.",
            "The server closed the connection before it answered. It may be at its connection limit; try again in a moment.",
            "Сервер закрив з'єднання, не встигнувши відповісти. Можливо, досягнуто ліміту підключень; повторіть за хвилину.",
            "Der Server hat die Verbindung geschlossen, bevor er geantwortet hat. Möglicherweise ist sein Verbindungslimit erreicht; versuchen Sie es gleich noch einmal.",
            "Il server ha chiuso la connessione prima di rispondere. Potrebbe aver raggiunto il limite di connessioni; riprovare tra poco.",
            "El servidor cerró la conexión antes de responder. Puede haber alcanzado su límite de conexiones; inténtelo de nuevo en un momento.",
            "Le serveur a fermé la connexion avant de répondre. Il a peut-être atteint sa limite de connexions ; réessayez dans un instant.",
            "O servidor fechou a conexão antes de responder. Pode ter atingido o limite de conexões; tente novamente em instantes.",
            "أغلق الخادم الاتصال قبل أن يرد. ربما بلغ حد الاتصالات؛ حاول مرة أخرى بعد قليل.",
            "सर्वर ने जवाब देने से पहले कनेक्शन बंद कर दिया। हो सकता है कि वह कनेक्शन की सीमा पर हो; थोड़ी देर बाद फिर कोशिश करें।",
            "সার্ভার উত্তর দেওয়ার আগেই সংযোগ বন্ধ করে দিয়েছে। সম্ভবত সংযোগের সীমায় পৌঁছে গেছে; কিছুক্ষণ পরে আবার চেষ্টা করুন।",
            "سرور نے جواب دینے سے پہلے کنکشن بند کر دیا۔ ہو سکتا ہے وہ کنکشنز کی حد پر ہو؛ تھوڑی دیر بعد دوبارہ کوشش کریں۔",
            "服务器在响应之前关闭了连接。它可能已达到连接数上限；请稍后再试。")

        ' --- what the form asks for ----------------------------------------------

        Add("Укажите адрес сервера (имя или IP)",
            "Enter the server address (name or IP)", "Вкажіть адресу сервера (ім'я або IP)",
            "Geben Sie die Serveradresse an (Name oder IP)", "Indicare l'indirizzo del server (nome o IP)",
            "Indique la dirección del servidor (nombre o IP)", "Indiquez l'adresse du serveur (nom ou IP)",
            "Informe o endereço do servidor (nome ou IP)", "أدخل عنوان الخادم (الاسم أو IP)",
            "सर्वर का पता बताएँ (नाम या IP)", "সার্ভারের ঠিকানা দিন (নাম বা IP)",
            "سرور کا پتا بتائیں (نام یا IP)", "请填写服务器地址 (名称或 IP)")

        Add("Укажите имя пользователя",
            "Enter the user name", "Вкажіть ім'я користувача", "Geben Sie den Benutzernamen an", "Indicare il nome utente",
            "Indique el nombre de usuario", "Indiquez le nom d'utilisateur", "Informe o nome de usuário", "أدخل اسم المستخدم",
            "उपयोगकर्ता नाम बताएँ", "ব্যবহারকারীর নাম দিন", "صارف کا نام بتائیں", "请填写用户名")

        Add("Укажите путь вида \\сервер\папка",
            "Enter a path like \\server\folder", "Вкажіть шлях виду \\сервер\папка",
            "Geben Sie einen Pfad wie \\Server\Ordner an", "Indicare un percorso del tipo \\server\cartella",
            "Indique una ruta del tipo \\servidor\carpeta", "Indiquez un chemin du type \\serveur\dossier",
            "Informe um caminho como \\servidor\pasta", "أدخل مسارًا بالشكل \\server\folder",
            "\\server\folder जैसा पथ बताएँ", "\\server\folder ধরনের পথ দিন",
            "\\server\folder جیسا راستہ بتائیں", "请填写形如 \\server\folder 的路径")

        Add("Порт - число от 1 до 65535",
            "Port is a number from 1 to 65535", "Порт - число від 1 до 65535",
            "Der Port ist eine Zahl von 1 bis 65535", "La porta è un numero da 1 a 65535",
            "El puerto es un número de 1 a 65535", "Le port est un nombre de 1 à 65535",
            "A porta é um número de 1 a 65535", "المنفذ رقم من 1 إلى 65535",
            "पोर्ट 1 से 65535 के बीच की संख्या है", "পোর্ট হলো 1 থেকে 65535 পর্যন্ত একটি সংখ্যা",
            "پورٹ 1 سے 65535 تک کا عدد ہے", "端口是 1 到 65535 之间的数字")

        Add("Папка на сервере указана неверно",
            "The folder on the server is specified incorrectly", "Папку на сервері вказано неправильно",
            "Der Ordner auf dem Server ist falsch angegeben", "La cartella sul server non è indicata correttamente",
            "La carpeta del servidor está mal indicada", "Le dossier sur le serveur est mal indiqué",
            "A pasta no servidor está indicada incorretamente", "المجلد على الخادم محدد بشكل غير صحيح",
            "सर्वर पर फ़ोल्डर ग़लत बताया गया है", "সার্ভারের ফোল্ডারটি ভুলভাবে দেওয়া হয়েছে",
            "سرور پر فولڈر غلط بتایا گیا ہے", "服务器上的文件夹填写有误")

        Add("Адрес ресурса не распознан",
            "The resource address was not recognized", "Адресу ресурсу не розпізнано",
            "Die Adresse der Ressource wurde nicht erkannt", "Indirizzo della risorsa non riconosciuto",
            "No se reconoce la dirección del recurso", "L'adresse de la ressource n'est pas reconnue",
            "O endereço do recurso não foi reconhecido", "لم يتم التعرف على عنوان المورد",
            "संसाधन का पता पहचाना नहीं गया", "রিসোর্সের ঠিকানা চেনা যায়নি",
            "وسیلے کا پتا پہچانا نہیں گیا", "无法识别资源地址")

        Add("Этот вид ресурса здесь не поддерживается",
            "This kind of resource is not supported here", "Цей вид ресурсу тут не підтримується",
            "Diese Art von Ressource wird hier nicht unterstützt", "Questo tipo di risorsa non è supportato qui",
            "Este tipo de recurso no se admite aquí", "Ce type de ressource n'est pas pris en charge ici",
            "Este tipo de recurso não é compatível aqui", "هذا النوع من الموارد غير مدعوم هنا",
            "इस प्रकार का संसाधन यहाँ समर्थित नहीं है", "এই ধরনের রিসোর্স এখানে সমর্থিত নয়",
            "اس قسم کا وسیلہ یہاں معاون نہیں ہے", "此处不支持这种资源")

        Add("Не удалось сохранить ресурс. Ничего не потеряно: то, что было сохранено раньше, осталось как было",
            "Could not save the resource. Nothing is lost: what was saved before is unchanged",
            "Не вдалося зберегти ресурс. Нічого не втрачено: те, що було збережено раніше, залишилося як було",
            "Die Ressource konnte nicht gespeichert werden. Nichts ist verloren: Was zuvor gespeichert war, ist unverändert geblieben",
            "Impossibile salvare la risorsa. Non si è perso nulla: ciò che era stato salvato prima è rimasto invariato",
            "No se pudo guardar el recurso. No se ha perdido nada: lo guardado antes sigue como estaba",
            "Impossible d'enregistrer la ressource. Rien n'est perdu : ce qui était enregistré auparavant est resté tel quel",
            "Não foi possível salvar o recurso. Nada foi perdido: o que estava salvo antes continua como estava",
            "تعذّر حفظ المورد. لم يضِع شيء: ما حُفظ سابقًا بقي كما كان",
            "संसाधन सहेजा नहीं जा सका। कुछ भी खोया नहीं है: पहले जो सहेजा गया था वह जैसा था वैसा ही है",
            "রিসোর্স সংরক্ষণ করা যায়নি। কিছুই হারায়নি: আগে যা সংরক্ষিত ছিল তা আগের মতোই আছে",
            "وسیلہ محفوظ نہیں ہو سکا۔ کچھ ضائع نہیں ہوا: جو پہلے محفوظ تھا وہ جوں کا توں ہے",
            "无法保存资源。没有任何损失：之前保存的内容保持原样")

        ' --- the password prompt --------------------------------------------------

        Add("Пароль ресурса",
            "Resource password", "Пароль ресурсу", "Ressourcenkennwort", "Password della risorsa",
            "Contraseña del recurso", "Mot de passe de la ressource", "Senha do recurso", "كلمة مرور المورد",
            "संसाधन का पासवर्ड", "রিসোর্সের পাসওয়ার্ড", "وسیلے کا پاس ورڈ", "资源密码")

        Add("Введите пароль",
            "Enter the password", "Введіть пароль", "Geben Sie das Kennwort ein", "Inserire la password",
            "Introduzca la contraseña", "Saisissez le mot de passe", "Digite a senha", "أدخل كلمة المرور",
            "पासवर्ड दर्ज करें", "পাসওয়ার্ড লিখুন", "پاس ورڈ درج کریں", "请输入密码")

        Add("Введите пароль для «{0}» (пользователь {1})",
            "Enter the password for «{0}» (user {1})", "Введіть пароль для «{0}» (користувач {1})",
            "Geben Sie das Kennwort für «{0}» ein (Benutzer {1})", "Inserire la password per «{0}» (utente {1})",
            "Introduzca la contraseña de «{0}» (usuario {1})", "Saisissez le mot de passe de «{0}» (utilisateur {1})",
            "Digite a senha de «{0}» (usuário {1})", "أدخل كلمة المرور لـ «{0}» (المستخدم {1})",
            "«{0}» के लिए पासवर्ड दर्ज करें (उपयोगकर्ता {1})", "«{0}»-এর পাসওয়ার্ড লিখুন (ব্যবহারকারী {1})",
            "«{0}» کا پاس ورڈ درج کریں (صارف {1})", "请输入「{0}」的密码 (用户 {1})")

        Add("Пароль не подошёл. Введите его ещё раз.",
            "The password was not accepted. Enter it again.", "Пароль не підійшов. Введіть його ще раз.",
            "Das Kennwort wurde nicht akzeptiert. Geben Sie es erneut ein.", "La password non è stata accettata. Inserirla di nuovo.",
            "La contraseña no es válida. Introdúzcala de nuevo.", "Le mot de passe n'a pas été accepté. Saisissez-le à nouveau.",
            "A senha não foi aceita. Digite-a novamente.", "لم تُقبل كلمة المرور. أدخلها مرة أخرى.",
            "पासवर्ड स्वीकार नहीं हुआ। उसे फिर से दर्ज करें।", "পাসওয়ার্ড গ্রহণ করা হয়নি। আবার লিখুন।",
            "پاس ورڈ قبول نہیں ہوا۔ اسے دوبارہ درج کریں۔", "密码不正确。请重新输入。")

        Add("Пароль не сохранён: введите его через «Изменить..»",
            "The password is not saved: enter it via «Edit..»", "Пароль не збережено: введіть його через «Змінити..»",
            "Kennwort nicht gespeichert: Geben Sie es über «Bearbeiten..» ein", "Password non salvata: inseriscila tramite «Modifica..»",
            "La contraseña no está guardada: introdúzcala mediante «Editar..»", "Mot de passe non enregistré : saisissez-le via «Modifier..»",
            "Senha não salva: digite-a em «Editar..»", "كلمة المرور غير محفوظة: أدخلها عبر «تعديل..»",
            "पासवर्ड सहेजा नहीं गया: उसे «बदलें..» से दर्ज करें", "পাসওয়ার্ড সংরক্ষিত নেই: «সম্পাদনা..» দিয়ে লিখুন",
            "پاس ورڈ محفوظ نہیں ہے: اسے «ترمیم..» کے ذریعے درج کریں", "密码未保存：请通过「编辑..」输入")

        ' --- the host key: the trust prompts and what the form says about it -----

        Add("Этот сервер программе ещё незнаком: {0}{1}Отпечаток его ключа:{1}{2}{1}{1}Сверьте его с отпечатком, который вам дал владелец сервера (в Share Manager он показан рядом с адресом). Доверять этому серверу и запомнить его ключ?",
            "This server is not yet known to the program: {0}{1}Its key fingerprint:{1}{2}{1}{1}Compare it with the fingerprint the server owner gave you (Share Manager shows it next to the address). Trust this server and remember its key?",
            "Цей сервер програмі ще не знайомий: {0}{1}Відбиток його ключа:{1}{2}{1}{1}Звірте його з відбитком, який вам дав власник сервера (у Share Manager він показаний поруч з адресою). Довіряти цьому серверу і запам'ятати його ключ?",
            "Dieser Server ist dem Programm noch unbekannt: {0}{1}Fingerabdruck seines Schlüssels:{1}{2}{1}{1}Vergleichen Sie ihn mit dem Fingerabdruck, den Ihnen der Serverbesitzer gegeben hat (Share Manager zeigt ihn neben der Adresse an). Diesem Server vertrauen und seinen Schlüssel merken?",
            "Questo server non è ancora noto al programma: {0}{1}Impronta della sua chiave:{1}{2}{1}{1}Confrontarla con l'impronta fornita dal proprietario del server (in Share Manager è mostrata accanto all'indirizzo). Considerare attendibile questo server e memorizzarne la chiave?",
            "Este servidor aún es desconocido para el programa: {0}{1}Huella de su clave:{1}{2}{1}{1}Compárela con la huella que le dio el propietario del servidor (Share Manager la muestra junto a la dirección). ¿Confiar en este servidor y recordar su clave?",
            "Ce serveur est encore inconnu du programme : {0}{1}Empreinte de sa clé :{1}{2}{1}{1}Comparez-la avec l'empreinte que vous a donnée le propriétaire du serveur (Share Manager l'affiche à côté de l'adresse). Faire confiance à ce serveur et mémoriser sa clé ?",
            "Este servidor ainda é desconhecido para o programa: {0}{1}Impressão digital da chave dele:{1}{2}{1}{1}Compare-a com a impressão digital que o proprietário do servidor lhe deu (o Share Manager a mostra ao lado do endereço). Confiar neste servidor e lembrar a chave dele?",
            "هذا الخادم غير معروف للبرنامج بعد: {0}{1}بصمة مفتاحه:{1}{2}{1}{1}قارنها بالبصمة التي أعطاك إياها مالك الخادم (يعرضها Share Manager بجوار العنوان). هل تثق بهذا الخادم وتحفظ مفتاحه؟",
            "यह सर्वर प्रोग्राम के लिए अभी अनजान है: {0}{1}उसकी कुंजी का फ़िंगरप्रिंट:{1}{2}{1}{1}इसे उस फ़िंगरप्रिंट से मिलाएँ जो सर्वर के मालिक ने आपको दिया है (Share Manager में वह पते के पास दिखता है)। क्या इस सर्वर पर भरोसा करें और उसकी कुंजी याद रखें?",
            "এই সার্ভার প্রোগ্রামের কাছে এখনও অপরিচিত: {0}{1}এর কী-এর ফিঙ্গারপ্রিন্ট:{1}{2}{1}{1}সার্ভারের মালিক আপনাকে যে ফিঙ্গারপ্রিন্ট দিয়েছেন তার সঙ্গে এটি মিলিয়ে নিন (Share Manager-এ এটি ঠিকানার পাশে দেখানো হয়)। এই সার্ভারকে বিশ্বাস করবেন এবং এর কী মনে রাখবেন?",
            "یہ سرور پروگرام کے لیے ابھی اجنبی ہے: {0}{1}اس کی کلید کا فنگر پرنٹ:{1}{2}{1}{1}اسے اس فنگر پرنٹ سے ملائیں جو سرور کے مالک نے آپ کو دیا ہے (Share Manager میں یہ پتے کے ساتھ دکھایا جاتا ہے)۔ کیا اس سرور پر بھروسا کریں اور اس کی کلید یاد رکھیں؟",
            "程序还不认识这台服务器：{0}{1}其密钥指纹：{1}{2}{1}{1}请将它与服务器所有者提供的指纹进行比对 (Share Manager 会在地址旁显示它)。要信任这台服务器并记住其密钥吗？")

        Add("Ключ сервера «{0}» не совпал с запомненным.{1}Запомнен: {2}{1}Предложен: {3}{1}{1}Это может быть переустановка сервера - а может быть подмена. Подключение отменено. Если вы уверены в сервере, откройте «Изменить..» в списке ресурсов и забудьте его ключ.",
            "The server key for «{0}» does not match the remembered one.{1}Remembered: {2}{1}Offered: {3}{1}{1}This may be a server reinstall - or it may be impersonation. The connection was cancelled. If you are sure about the server, open «Edit..» in the resource list and forget its key.",
            "Ключ сервера «{0}» не збігся із запам'ятованим.{1}Запам'ятований: {2}{1}Запропонований: {3}{1}{1}Це може бути перевстановлення сервера - а може бути підміна. Підключення скасовано. Якщо ви впевнені в сервері, відкрийте «Змінити..» у списку ресурсів і забудьте його ключ.",
            "Der Serverschlüssel von «{0}» stimmt nicht mit dem gemerkten überein.{1}Gemerkt: {2}{1}Angeboten: {3}{1}{1}Das kann eine Neuinstallation des Servers sein - oder eine Fälschung. Die Verbindung wurde abgebrochen. Wenn Sie dem Server vertrauen, öffnen Sie in der Ressourcenliste «Bearbeiten..» und vergessen Sie seinen Schlüssel.",
            "La chiave del server «{0}» non corrisponde a quella memorizzata.{1}Memorizzata: {2}{1}Proposta: {3}{1}{1}Potrebbe trattarsi di una reinstallazione del server - oppure di una falsificazione. La connessione è stata annullata. Se il server è attendibile, aprire «Modifica..» nell'elenco delle risorse e dimenticarne la chiave.",
            "La clave del servidor «{0}» no coincide con la recordada.{1}Recordada: {2}{1}Ofrecida: {3}{1}{1}Puede ser una reinstalación del servidor - o una suplantación. Se canceló la conexión. Si está seguro del servidor, abra «Editar..» en la lista de recursos y olvide su clave.",
            "La clé du serveur «{0}» ne correspond pas à celle mémorisée.{1}Mémorisée : {2}{1}Proposée : {3}{1}{1}Il peut s'agir d'une réinstallation du serveur - ou d'une usurpation. La connexion a été annulée. Si vous êtes sûr du serveur, ouvrez «Modifier..» dans la liste des ressources et oubliez sa clé.",
            "A chave do servidor «{0}» não corresponde à lembrada.{1}Lembrada: {2}{1}Oferecida: {3}{1}{1}Pode ser uma reinstalação do servidor - ou uma falsificação. A conexão foi cancelada. Se você tem certeza do servidor, abra «Editar..» na lista de recursos e esqueça a chave dele.",
            "مفتاح الخادم «{0}» لا يطابق المحفوظ.{1}المحفوظ: {2}{1}المعروض: {3}{1}{1}قد تكون هذه إعادة تثبيت للخادم - وقد تكون انتحالًا. تم إلغاء الاتصال. إذا كنت واثقًا من الخادم، فافتح «تعديل..» في قائمة الموارد وانسَ مفتاحه.",
            "«{0}» की सर्वर कुंजी याद रखी गई कुंजी से मेल नहीं खाती।{1}याद रखी गई: {2}{1}प्रस्तुत की गई: {3}{1}{1}यह सर्वर का पुनः इंस्टॉल हो सकता है - या कोई सर्वर का रूप धरकर आया हो सकता है। कनेक्शन रद्द किया गया। यदि आपको सर्वर पर भरोसा है, तो संसाधनों की सूची में «बदलें..» खोलें और उसकी कुंजी भुला दें।",
            "«{0}»-এর সার্ভার কী মনে রাখা কী-এর সঙ্গে মেলেনি।{1}মনে রাখা: {2}{1}প্রদর্শিত: {3}{1}{1}এটি সার্ভার পুনরায় ইনস্টল করার ফল হতে পারে - আবার ছদ্মবেশও হতে পারে। সংযোগ বাতিল করা হয়েছে। সার্ভারের ব্যাপারে নিশ্চিত হলে রিসোর্স তালিকায় «সম্পাদনা..» খুলে তার কী ভুলে যান।",
            "«{0}» کی سرور کلید محفوظ کردہ کلید سے مطابقت نہیں رکھتی۔{1}محفوظ کردہ: {2}{1}پیش کردہ: {3}{1}{1}یہ سرور کی دوبارہ تنصیب ہو سکتی ہے - یا کسی کا بہروپ بھی ہو سکتا ہے۔ کنکشن منسوخ کر دیا گیا۔ اگر آپ کو سرور پر یقین ہے تو وسائل کی فہرست میں «ترمیم..» کھولیں اور اس کی کلید بھلا دیں۔",
            "「{0}」的服务器密钥与已记住的不一致。{1}已记住：{2}{1}对方提供：{3}{1}{1}这可能是服务器重装，也可能是冒充。连接已取消。如果您确认该服务器可信，请在资源列表中打开「编辑..」并忘记它的密钥。")

        Add("Ключ сервера изменился",
            "Server key changed", "Ключ сервера змінився", "Serverschlüssel hat sich geändert", "La chiave del server è cambiata",
            "La clave del servidor ha cambiado", "La clé du serveur a changé", "A chave do servidor mudou", "تغيّر مفتاح الخادم",
            "सर्वर की कुंजी बदल गई", "সার্ভারের কী বদলে গেছে", "سرور کی کلید بدل گئی", "服务器密钥已更改")

        Add("Ключ сервера не совпал с запомненным - подключение отменено",
            "The server key does not match the remembered one - connection cancelled",
            "Ключ сервера не збігся із запам'ятованим - підключення скасовано",
            "Der Serverschlüssel stimmt nicht mit dem gemerkten überein - Verbindung abgebrochen",
            "La chiave del server non corrisponde a quella memorizzata - connessione annullata",
            "La clave del servidor no coincide con la recordada - conexión cancelada",
            "La clé du serveur ne correspond pas à celle mémorisée - connexion annulée",
            "A chave do servidor não corresponde à lembrada - conexão cancelada",
            "مفتاح الخادم لا يطابق المحفوظ - تم إلغاء الاتصال",
            "सर्वर की कुंजी याद रखी गई कुंजी से मेल नहीं खाती - कनेक्शन रद्द किया गया",
            "সার্ভারের কী মনে রাখা কী-এর সঙ্গে মেলেনি - সংযোগ বাতিল করা হয়েছে",
            "سرور کی کلید محفوظ کردہ کلید سے مطابقت نہیں رکھتی - کنکشن منسوخ کر دیا گیا",
            "服务器密钥与已记住的不一致 - 连接已取消")

        Add("Сейчас запомнен ключ:{0}{1}{0}{0}Если сервер переустановили, это нормально. Если нет - кто-то может выдавать себя за него. Забыть ключ и доверять новому при следующем подключении?",
            "The remembered key is currently:{0}{1}{0}{0}If the server was reinstalled, this is normal. If not, someone may be impersonating it. Forget the key and trust the new one on the next connection?",
            "Зараз запам'ятовано ключ:{0}{1}{0}{0}Якщо сервер перевстановили, це нормально. Якщо ні - хтось може видавати себе за нього. Забути ключ і довіряти новому під час наступного підключення?",
            "Aktuell gemerkter Schlüssel:{0}{1}{0}{0}Wenn der Server neu installiert wurde, ist das normal. Wenn nicht, gibt sich möglicherweise jemand als dieser Server aus. Schlüssel vergessen und beim nächsten Verbinden dem neuen vertrauen?",
            "Al momento è memorizzata la chiave:{0}{1}{0}{0}Se il server è stato reinstallato, è normale. In caso contrario, qualcuno potrebbe spacciarsi per esso. Dimenticare la chiave e considerare attendibile quella nuova alla prossima connessione?",
            "La clave recordada ahora es:{0}{1}{0}{0}Si el servidor se reinstaló, es normal. Si no, alguien podría estar suplantándolo. ¿Olvidar la clave y confiar en la nueva en la próxima conexión?",
            "La clé actuellement mémorisée est :{0}{1}{0}{0}Si le serveur a été réinstallé, c'est normal. Sinon, quelqu'un peut se faire passer pour lui. Oublier la clé et faire confiance à la nouvelle à la prochaine connexion ?",
            "A chave lembrada no momento é:{0}{1}{0}{0}Se o servidor foi reinstalado, isso é normal. Se não, alguém pode estar se passando por ele. Esquecer a chave e confiar na nova na próxima conexão?",
            "المفتاح المحفوظ حاليًا:{0}{1}{0}{0}إذا أُعيد تثبيت الخادم فهذا طبيعي. وإن لم يكن كذلك فقد ينتحل أحدٌ صفته. هل تريد نسيان المفتاح والوثوق بالجديد عند الاتصال التالي؟",
            "अभी याद रखी गई कुंजी:{0}{1}{0}{0}यदि सर्वर दोबारा इंस्टॉल किया गया है, तो यह सामान्य है। यदि नहीं, तो कोई उसका रूप धर सकता है। क्या कुंजी भुलाकर अगले कनेक्शन पर नई कुंजी पर भरोसा करें?",
            "এখন মনে রাখা কী:{0}{1}{0}{0}সার্ভার পুনরায় ইনস্টল করা হলে এটি স্বাভাবিক। না হলে কেউ সার্ভারের ছদ্মবেশ নিতে পারে। কী ভুলে গিয়ে পরের সংযোগে নতুনটিকে বিশ্বাস করবেন?",
            "اس وقت محفوظ کلید یہ ہے:{0}{1}{0}{0}اگر سرور دوبارہ نصب کیا گیا ہے تو یہ معمول کی بات ہے۔ اگر نہیں، تو کوئی اس کا بہروپ بھر سکتا ہے۔ کیا کلید بھلا دیں اور اگلے کنکشن پر نئی کلید پر بھروسا کریں؟",
            "当前已记住的密钥：{0}{1}{0}{0}如果服务器重装过，这是正常的；否则可能有人在冒充它。要忘记该密钥，并在下次连接时信任新的密钥吗？")

        ' --- import (file and clipboard) -------------------------------------------

        Add("Импорт ресурса",
            "Import resource", "Імпорт ресурсу", "Ressource importieren", "Importa risorsa",
            "Importar recurso", "Importer une ressource", "Importar recurso", "استيراد مورد",
            "संसाधन आयात", "রিসোর্স আমদানি", "وسیلہ درآمد کریں", "导入资源")

        ' The export dialog's own filter (Resource_Export_Form): settings only, no
        ' json/txt passenger - a different string from the import filter below it.
        Add("Файл настроек ресурса (*.fmscfg)|*.fmscfg",
            "Resource settings file (*.fmscfg)|*.fmscfg",
            "Файл налаштувань ресурсу (*.fmscfg)|*.fmscfg",
            "Ressourcen-Einstellungsdatei (*.fmscfg)|*.fmscfg",
            "File di impostazioni risorsa (*.fmscfg)|*.fmscfg",
            "Archivo de configuración del recurso (*.fmscfg)|*.fmscfg",
            "Fichier de paramètres de ressource (*.fmscfg)|*.fmscfg",
            "Arquivo de configuração do recurso (*.fmscfg)|*.fmscfg",
            "ملف إعدادات المورد (*.fmscfg)|*.fmscfg",
            "संसाधन सेटिंग्स फ़ाइल (*.fmscfg)|*.fmscfg",
            "রিসোর্স সেটিংস ফাইল (*.fmscfg)|*.fmscfg",
            "ریسورس سیٹنگز فائل (*.fmscfg)|*.fmscfg",
            "资源设置文件 (*.fmscfg)|*.fmscfg")

        Add("Файл настроек ресурса (*.fmscfg;*.json;*.txt)|*.fmscfg;*.json;*.txt|Все файлы (*.*)|*.*",
            "Resource settings file (*.fmscfg;*.json;*.txt)|*.fmscfg;*.json;*.txt|All files (*.*)|*.*",
            "Файл налаштувань ресурсу (*.fmscfg;*.json;*.txt)|*.fmscfg;*.json;*.txt|Усі файли (*.*)|*.*",
            "Ressourcen-Einstellungsdatei (*.fmscfg;*.json;*.txt)|*.fmscfg;*.json;*.txt|Alle Dateien (*.*)|*.*",
            "File di impostazioni della risorsa (*.fmscfg;*.json;*.txt)|*.fmscfg;*.json;*.txt|Tutti i file (*.*)|*.*",
            "Archivo de configuración del recurso (*.fmscfg;*.json;*.txt)|*.fmscfg;*.json;*.txt|Todos los archivos (*.*)|*.*",
            "Fichier de paramètres de ressource (*.fmscfg;*.json;*.txt)|*.fmscfg;*.json;*.txt|Tous les fichiers (*.*)|*.*",
            "Arquivo de configurações do recurso (*.fmscfg;*.json;*.txt)|*.fmscfg;*.json;*.txt|Todos os arquivos (*.*)|*.*",
            "ملف إعدادات المورد (*.fmscfg;*.json;*.txt)|*.fmscfg;*.json;*.txt|كل الملفات (*.*)|*.*",
            "संसाधन की सेटिंग फ़ाइल (*.fmscfg;*.json;*.txt)|*.fmscfg;*.json;*.txt|सभी फ़ाइलें (*.*)|*.*",
            "রিসোর্সের সেটিংস ফাইল (*.fmscfg;*.json;*.txt)|*.fmscfg;*.json;*.txt|সব ফাইল (*.*)|*.*",
            "وسیلے کی ترتیبات کی فائل (*.fmscfg;*.json;*.txt)|*.fmscfg;*.json;*.txt|تمام فائلیں (*.*)|*.*",
            "资源设置文件 (*.fmscfg;*.json;*.txt)|*.fmscfg;*.json;*.txt|所有文件 (*.*)|*.*")

        Add("В буфере обмена нет настроек ресурса",
            "The clipboard has no resource settings", "У буфері обміну немає налаштувань ресурсу",
            "Die Zwischenablage enthält keine Ressourceneinstellungen", "Negli appunti non ci sono impostazioni di risorsa",
            "El portapapeles no contiene la configuración de un recurso", "Le presse-papiers ne contient aucun paramètre de ressource",
            "A área de transferência não contém configurações de recurso", "لا توجد إعدادات مورد في الحافظة",
            "क्लिपबोर्ड में किसी संसाधन की सेटिंग नहीं है", "ক্লিপবোর্ডে কোনো রিসোর্সের সেটিংস নেই",
            "کلپ بورڈ میں کسی وسیلے کی ترتیبات نہیں ہیں", "剪贴板中没有资源设置")

        Add("Файл пуст",
            "The file is empty", "Файл порожній", "Die Datei ist leer", "Il file è vuoto",
            "El archivo está vacío", "Le fichier est vide", "O arquivo está vazio", "الملف فارغ",
            "फ़ाइल खाली है", "ফাইলটি খালি", "فائل خالی ہے", "文件为空")

        Add("Файл слишком велик для файла настроек ресурса",
            "The file is too large to be a resource settings file", "Файл завеликий для файлу налаштувань ресурсу",
            "Die Datei ist zu groß für eine Ressourceneinstellungsdatei", "Il file è troppo grande per essere un file di impostazioni di risorsa",
            "El archivo es demasiado grande para ser un archivo de configuración de recurso", "Le fichier est trop volumineux pour un fichier de paramètres de ressource",
            "O arquivo é grande demais para um arquivo de configurações de recurso", "الملف أكبر من أن يكون ملف إعدادات مورد",
            "फ़ाइल संसाधन की सेटिंग फ़ाइल होने के लिए बहुत बड़ी है", "ফাইলটি রিসোর্সের সেটিংস ফাইলের জন্য খুব বড়",
            "فائل وسیلے کی ترتیبات کی فائل ہونے کے لیے بہت بڑی ہے", "文件过大，不可能是资源设置文件")

        Add("Файл настроек повреждён или сделан не в Share Manager",
            "The settings file is damaged or was not made by Share Manager", "Файл налаштувань пошкоджено або створено не в Share Manager",
            "Die Einstellungsdatei ist beschädigt oder stammt nicht aus Share Manager", "Il file di impostazioni è danneggiato o non è stato creato da Share Manager",
            "El archivo de configuración está dañado o no se creó con Share Manager", "Le fichier de paramètres est endommagé ou n'a pas été créé par Share Manager",
            "O arquivo de configurações está danificado ou não foi criado pelo Share Manager", "ملف الإعدادات تالف أو لم يُنشأ بواسطة Share Manager",
            "सेटिंग फ़ाइल क्षतिग्रस्त है या Share Manager से नहीं बनी है", "সেটিংস ফাইলটি ক্ষতিগ্রস্ত অথবা Share Manager দিয়ে তৈরি নয়",
            "ترتیبات کی فائل خراب ہے یا Share Manager سے نہیں بنائی گئی", "设置文件已损坏，或不是由 Share Manager 创建的")

        Add("Файл создан более новой версией программы. Обновите Fast Media Sorter",
            "The file was created by a newer version of the program. Update Fast Media Sorter",
            "Файл створено новішою версією програми. Оновіть Fast Media Sorter",
            "Die Datei wurde mit einer neueren Version des Programms erstellt. Aktualisieren Sie Fast Media Sorter",
            "Il file è stato creato da una versione più recente del programma. Aggiornare Fast Media Sorter",
            "El archivo fue creado por una versión más reciente del programa. Actualice Fast Media Sorter",
            "Le fichier a été créé par une version plus récente du programme. Mettez à jour Fast Media Sorter",
            "O arquivo foi criado por uma versão mais recente do programa. Atualize o Fast Media Sorter",
            "أُنشئ الملف بإصدار أحدث من البرنامج. حدّث Fast Media Sorter",
            "फ़ाइल प्रोग्राम के नए संस्करण से बनी है। Fast Media Sorter को अपडेट करें",
            "ফাইলটি প্রোগ্রামের নতুন সংস্করণে তৈরি। Fast Media Sorter আপডেট করুন",
            "فائل پروگرام کے نئے ورژن سے بنائی گئی ہے۔ Fast Media Sorter کو اپ ڈیٹ کریں",
            "文件由更新版本的程序创建。请更新 Fast Media Sorter")

        Add("Код подключения создан более новой версией программы. Обновите Fast Media Sorter",
            "The connection code was created by a newer version of the program. Update Fast Media Sorter",
            "Код підключення створено новішою версією програми. Оновіть Fast Media Sorter",
            "Der Verbindungscode wurde mit einer neueren Version des Programms erstellt. Aktualisieren Sie Fast Media Sorter",
            "Il codice di connessione è stato creato da una versione più recente del programma. Aggiornare Fast Media Sorter",
            "El código de conexión fue creado por una versión más reciente del programa. Actualice Fast Media Sorter",
            "Le code de connexion a été créé par une version plus récente du programme. Mettez à jour Fast Media Sorter",
            "O código de conexão foi criado por uma versão mais recente do programa. Atualize o Fast Media Sorter",
            "أُنشئ رمز الاتصال بإصدار أحدث من البرنامج. حدّث Fast Media Sorter",
            "कनेक्शन कोड प्रोग्राम के नए संस्करण से बना है। Fast Media Sorter को अपडेट करें",
            "সংযোগ কোডটি প্রোগ্রামের নতুন সংস্করণে তৈরি। Fast Media Sorter আপডেট করুন",
            "کنکشن کوڈ پروگرام کے نئے ورژن سے بنایا گیا ہے۔ Fast Media Sorter کو اپ ڈیٹ کریں",
            "连接码由更新版本的程序创建。请更新 Fast Media Sorter")

        Add("В файле не SFTP-ресурс, его нельзя открыть",
            "The file does not describe an SFTP resource, so it cannot be opened", "У файлі не SFTP-ресурс, його не можна відкрити",
            "Die Datei beschreibt keine SFTP-Ressource und kann nicht geöffnet werden", "Il file non descrive una risorsa SFTP, quindi non può essere aperta",
            "El archivo no describe un recurso SFTP, por lo que no se puede abrir", "Le fichier ne décrit pas une ressource SFTP, il ne peut donc pas être ouvert",
            "O arquivo não descreve um recurso SFTP, então não pode ser aberto", "الملف لا يصف مورد SFTP، لذا لا يمكن فتحه",
            "फ़ाइल में SFTP संसाधन नहीं है, इसलिए उसे खोला नहीं जा सकता", "ফাইলটিতে SFTP রিসোর্স নেই, তাই এটি খোলা যাবে না",
            "فائل میں SFTP وسیلہ نہیں ہے، اس لیے اسے کھولا نہیں جا سکتا", "文件中不是 SFTP 资源，无法打开")

        Add("В файле нет ни одной папки для импорта",
            "The file contains no folders to import", "У файлі немає жодної папки для імпорту",
            "Die Datei enthält keinen Ordner zum Importieren", "Il file non contiene nessuna cartella da importare",
            "El archivo no contiene ninguna carpeta para importar", "Le fichier ne contient aucun dossier à importer",
            "O arquivo não contém nenhuma pasta para importar", "لا يحتوي الملف على أي مجلد للاستيراد",
            "फ़ाइल में आयात करने के लिए कोई फ़ोल्डर नहीं है", "ফাইলে আমদানি করার মতো কোনো ফোল্ডার নেই",
            "فائل میں درآمد کرنے کے لیے کوئی فولڈر نہیں ہے", "文件中没有可导入的文件夹")

        Add("В файле нет подходящего адреса сервера",
            "The file has no usable server address", "У файлі немає придатної адреси сервера",
            "Die Datei enthält keine verwendbare Serveradresse", "Il file non contiene un indirizzo del server utilizzabile",
            "El archivo no contiene una dirección de servidor utilizable", "Le fichier ne contient aucune adresse de serveur utilisable",
            "O arquivo não contém um endereço de servidor utilizável", "لا يحتوي الملف على عنوان خادم صالح",
            "फ़ाइल में सर्वर का कोई उपयुक्त पता नहीं है", "ফাইলে সার্ভারের কোনো উপযুক্ত ঠিকানা নেই",
            "فائل میں سرور کا کوئی موزوں پتا نہیں ہے", "文件中没有可用的服务器地址")

        Add("Файл не импортирован: папка «{0}» защищена PIN-кодом, а Fast Media Sorter не умеет открывать такие ресурсы.",
            "The file was not imported: the folder «{0}» is protected by a PIN, and Fast Media Sorter cannot open such resources.",
            "Файл не імпортовано: папку «{0}» захищено PIN-кодом, а Fast Media Sorter не вміє відкривати такі ресурси.",
            "Die Datei wurde nicht importiert: Der Ordner «{0}» ist durch eine PIN geschützt, und Fast Media Sorter kann solche Ressourcen nicht öffnen.",
            "Il file non è stato importato: la cartella «{0}» è protetta da un PIN e Fast Media Sorter non sa aprire queste risorse.",
            "El archivo no se importó: la carpeta «{0}» está protegida con un PIN y Fast Media Sorter no sabe abrir esos recursos.",
            "Le fichier n'a pas été importé : le dossier «{0}» est protégé par un PIN, et Fast Media Sorter ne sait pas ouvrir de telles ressources.",
            "O arquivo não foi importado: a pasta «{0}» está protegida por um PIN e o Fast Media Sorter não sabe abrir esses recursos.",
            "لم يُستورد الملف: المجلد «{0}» محمي برمز PIN، ولا يستطيع Fast Media Sorter فتح مثل هذه الموارد.",
            "फ़ाइल आयात नहीं हुई: फ़ोल्डर «{0}» PIN से सुरक्षित है, और Fast Media Sorter ऐसे संसाधन खोलना नहीं जानता।",
            "ফাইল আমদানি হয়নি: «{0}» ফোল্ডারটি PIN দিয়ে সুরক্ষিত, আর Fast Media Sorter এমন রিসোর্স খুলতে পারে না।",
            "فائل درآمد نہیں ہوئی: فولڈر «{0}» PIN سے محفوظ ہے، اور Fast Media Sorter ایسے وسائل کھولنا نہیں جانتا۔",
            "文件未导入：文件夹「{0}」受 PIN 保护，而 Fast Media Sorter 无法打开此类资源。")

        Add("Ключ сервера в файле отличается от запомненного.{0}Запомнен: {1}{0}В файле: {2}{0}{0}Заменить его? Если вы не ждали этого, ответьте «Нет».",
            "The server key in the file differs from the remembered one.{0}Remembered: {1}{0}In the file: {2}{0}{0}Replace it? If you were not expecting this, answer «No».",
            "Ключ сервера у файлі відрізняється від запам'ятованого.{0}Запам'ятований: {1}{0}У файлі: {2}{0}{0}Замінити його? Якщо ви цього не очікували, відповідайте «Ні».",
            "Der Serverschlüssel in der Datei weicht vom gemerkten ab.{0}Gemerkt: {1}{0}In der Datei: {2}{0}{0}Ersetzen? Wenn Sie das nicht erwartet haben, antworten Sie mit «Nein».",
            "La chiave del server nel file è diversa da quella memorizzata.{0}Memorizzata: {1}{0}Nel file: {2}{0}{0}Sostituirla? Se non era prevedibile, rispondere «No».",
            "La clave del servidor del archivo es distinta de la recordada.{0}Recordada: {1}{0}En el archivo: {2}{0}{0}¿Reemplazarla? Si no lo esperaba, responda «No».",
            "La clé du serveur dans le fichier diffère de celle mémorisée.{0}Mémorisée : {1}{0}Dans le fichier : {2}{0}{0}La remplacer ? Si vous ne vous y attendiez pas, répondez «Non».",
            "A chave do servidor no arquivo é diferente da lembrada.{0}Lembrada: {1}{0}No arquivo: {2}{0}{0}Substituí-la? Se você não esperava isso, responda «Não».",
            "مفتاح الخادم في الملف يختلف عن المحفوظ.{0}المحفوظ: {1}{0}في الملف: {2}{0}{0}هل تريد استبداله؟ إذا لم تكن تتوقع ذلك، فأجب بـ «لا».",
            "फ़ाइल में सर्वर की कुंजी याद रखी गई कुंजी से अलग है।{0}याद रखी गई: {1}{0}फ़ाइल में: {2}{0}{0}क्या उसे बदलें? यदि आपको इसकी अपेक्षा नहीं थी, तो «नहीं» चुनें।",
            "ফাইলের সার্ভার কী মনে রাখা কী থেকে আলাদা।{0}মনে রাখা: {1}{0}ফাইলে: {2}{0}{0}এটি কি বদলাবেন? আপনি এমনটা আশা না করলে «না» বলুন।",
            "فائل میں سرور کی کلید محفوظ کردہ کلید سے مختلف ہے۔{0}محفوظ کردہ: {1}{0}فائل میں: {2}{0}{0}کیا اسے بدل دیں؟ اگر آپ کو اس کی توقع نہیں تھی تو «نہیں» کہیں۔",
            "文件中的服务器密钥与已记住的不同。{0}已记住：{1}{0}文件中：{2}{0}{0}要替换吗？如果这不在您的预期之内，请选择「否」。")

        Add("Ключ сервера есть в файле: он будет проверен уже при первом подключении.",
            "The file contains the server key: it will be checked on the very first connection.",
            "Ключ сервера є у файлі: його буде перевірено вже під час першого підключення.",
            "Der Serverschlüssel steht in der Datei: Er wird schon bei der ersten Verbindung geprüft.",
            "La chiave del server è nel file: verrà verificata già alla prima connessione.",
            "El archivo contiene la clave del servidor: se comprobará ya en la primera conexión.",
            "Le fichier contient la clé du serveur : elle sera vérifiée dès la première connexion.",
            "O arquivo contém a chave do servidor: ela será verificada já na primeira conexão.",
            "مفتاح الخادم موجود في الملف: سيتم التحقق منه منذ أول اتصال.",
            "फ़ाइल में सर्वर की कुंजी है: उसकी जाँच पहले कनेक्शन पर ही हो जाएगी।",
            "ফাইলে সার্ভারের কী আছে: প্রথম সংযোগেই সেটি যাচাই করা হবে।",
            "فائل میں سرور کی کلید موجود ہے: پہلے ہی کنکشن پر اس کی جانچ ہو جائے گی۔",
            "文件中包含服务器密钥：首次连接时就会对其进行校验。")

        Add("Ключа сервера в файле нет: при первом подключении вы увидите его отпечаток и решите, доверять ли ему.",
            "The file has no server key: on the first connection you will see its fingerprint and decide whether to trust it.",
            "Ключа сервера у файлі немає: під час першого підключення ви побачите його відбиток і вирішите, чи довіряти йому.",
            "Die Datei enthält keinen Serverschlüssel: Bei der ersten Verbindung sehen Sie seinen Fingerabdruck und entscheiden, ob Sie ihm vertrauen.",
            "Il file non contiene la chiave del server: alla prima connessione verrà mostrata la sua impronta e potrà decidere se considerarla attendibile.",
            "El archivo no contiene la clave del servidor: en la primera conexión verá su huella y decidirá si confiar en ella.",
            "Le fichier ne contient pas la clé du serveur : à la première connexion, vous verrez son empreinte et déciderez si vous lui faites confiance.",
            "O arquivo não contém a chave do servidor: na primeira conexão você verá a impressão digital dela e decidirá se confia nela.",
            "لا يحتوي الملف على مفتاح الخادم: عند أول اتصال سترى بصمته وتقرر ما إذا كنت تثق به.",
            "फ़ाइल में सर्वर की कुंजी नहीं है: पहले कनेक्शन पर आपको उसका फ़िंगरप्रिंट दिखेगा और आप तय करेंगे कि उस पर भरोसा करना है या नहीं।",
            "ফাইলে সার্ভারের কী নেই: প্রথম সংযোগে আপনি তার ফিঙ্গারপ্রিন্ট দেখবেন এবং সেটিকে বিশ্বাস করবেন কি না তা ঠিক করবেন।",
            "فائل میں سرور کی کلید نہیں ہے: پہلے کنکشن پر آپ کو اس کا فنگر پرنٹ نظر آئے گا اور آپ طے کریں گے کہ اس پر بھروسا کرنا ہے یا نہیں۔",
            "文件中没有服务器密钥：首次连接时您会看到它的指纹，并决定是否信任它。")

        Add("Отпечаток ключа сервера в файле отсутствует или неверен. Экспортируйте новый файл настроек на компьютере, который предоставляет доступ.",
            "The server key fingerprint in the file is missing or invalid. Export a new configuration file on the computer sharing the folder.",
            "Відбиток ключа сервера у файлі відсутній або неправильний. Експортуйте новий файл налаштувань на комп'ютері, який надає доступ.",
            "Der Fingerabdruck des Serverschlüssels in der Datei fehlt oder ist ungültig. Exportieren Sie eine neue Konfigurationsdatei auf dem Computer, der den Ordner freigibt.",
            "L'impronta della chiave del server nel file manca o non è valida. Esporta un nuovo file di configurazione sul computer che condivide la cartella.",
            "La huella de la clave del servidor falta en el archivo o no es válida. Exporta un nuevo archivo de configuración en el equipo que comparte la carpeta.",
            "L'empreinte de la clé du serveur est absente du fichier ou invalide. Exportez un nouveau fichier de configuration sur l'ordinateur qui partage le dossier.",
            "A impressão digital da chave do servidor está ausente ou é inválida no arquivo. Exporte um novo arquivo de configuração no computador que compartilha a pasta.",
            "بصمة مفتاح الخادم في الملف مفقودة أو غير صالحة. صدّر ملف إعدادات جديداً على الكمبيوتر الذي يشارك المجلد.",
            "फ़ाइल में सर्वर कुंजी का फ़िंगरप्रिंट गायब है या अमान्य है। फ़ोल्डर साझा करने वाले कंप्यूटर पर नई कॉन्फ़िगरेशन फ़ाइल निर्यात करें।",
            "ফাইলে সার্ভার কী-এর ফিঙ্গারপ্রিন্ট নেই বা অবৈধ। যে কম্পিউটার ফোল্ডারটি শেয়ার করছে সেখান থেকে একটি নতুন কনফিগারেশন ফাইল রপ্তানি করুন।",
            "فائل میں سرور کلید کا فنگر پرنٹ موجود نہیں یا غلط ہے۔ فولڈر شیئر کرنے والے کمپیوٹر پر نئی کنفیگریشن فائل برآمد کریں۔",
            "文件中的服务器密钥指纹缺失或无效。请在共享文件夹的计算机上导出新的配置文件。")

        Add("Добавлено или обновлено ресурсов: {0}",
            "Resources added or updated: {0}", "Додано або оновлено ресурсів: {0}",
            "Hinzugefügte oder aktualisierte Ressourcen: {0}", "Risorse aggiunte o aggiornate: {0}",
            "Recursos añadidos o actualizados: {0}", "Ressources ajoutées ou mises à jour : {0}",
            "Recursos adicionados ou atualizados: {0}", "الموارد المضافة أو المحدَّثة: {0}",
            "जोड़े या अपडेट किए गए संसाधन: {0}", "যোগ করা বা আপডেট করা রিসোর্স: {0}",
            "شامل یا اپ ڈیٹ کیے گئے وسائل: {0}", "已添加或更新的资源数：{0}")

        Add("(новый)",
            "(new)", "(новий)", "(neu)", "(nuovo)",
            "(nuevo)", "(nouveau)", "(novo)", "(جديد)",
            "(नया)", "(নতুন)", "(نیا)", "(新增)")

        Add("(обновить)",
            "(update)", "(оновити)", "(aktualisieren)", "(aggiorna)",
            "(actualizar)", "(mettre à jour)", "(atualizar)", "(تحديث)",
            "(अपडेट)", "(আপডেট)", "(اپ ڈیٹ)", "(更新)")

        Add("Не удалось сохранить файл на этом компьютере",
            "Could not save the file on this computer", "Не вдалося зберегти файл на цьому комп'ютері",
            "Die Datei konnte auf diesem Computer nicht gespeichert werden", "Impossibile salvare il file su questo computer",
            "No se pudo guardar el archivo en este equipo", "Impossible d'enregistrer le fichier sur cet ordinateur",
            "Não foi possível salvar o arquivo neste computador", "تعذّر حفظ الملف على هذا الكمبيوتر",
            "इस कंप्यूटर पर फ़ाइल सहेजी नहीं जा सकी", "এই কম্পিউটারে ফাইলটি সংরক্ষণ করা যায়নি",
            "اس کمپیوٹر پر فائل محفوظ نہیں ہو سکی", "无法在这台计算机上保存文件")

        ' --- connecting: progress and honest failures -----------------------------

        Add("Подключение к «{0}»..",
            "Connecting to «{0}»..", "Підключення до «{0}»..", "Verbindung mit «{0}»..", "Connessione a «{0}»..",
            "Conectando con «{0}»..", "Connexion à «{0}»..", "Conectando a «{0}»..", "جارٍ الاتصال بـ «{0}»..",
            "«{0}» से कनेक्ट हो रहा है..", "«{0}»-এর সঙ্গে সংযোগ হচ্ছে..", "«{0}» سے کنیکٹ ہو رہا ہے..", "正在连接「{0}」..")

        Add("Подключение отменено",
            "Connection cancelled", "Підключення скасовано", "Verbindung abgebrochen", "Connessione annullata",
            "Conexión cancelada", "Connexion annulée", "Conexão cancelada", "تم إلغاء الاتصال",
            "कनेक्शन रद्द किया गया", "সংযোগ বাতিল করা হয়েছে", "کنکشن منسوخ کر دیا گیا", "连接已取消")

        Add("«{0}»: {1}",
            "«{0}»: {1}", "«{0}»: {1}", "«{0}»: {1}", "«{0}»: {1}",
            "«{0}»: {1}", "«{0}» : {1}", "«{0}»: {1}", "«{0}»: {1}",
            "«{0}»: {1}", "«{0}»: {1}", "«{0}»: {1}", "「{0}」: {1}")

        Add("Не удалось подключиться к ресурсу",
            "Could not connect to the resource", "Не вдалося підключитися до ресурсу", "Verbindung zur Ressource fehlgeschlagen", "Impossibile connettersi alla risorsa",
            "No se pudo conectar con el recurso", "Impossible de se connecter à la ressource", "Não foi possível conectar ao recurso", "تعذّر الاتصال بالمورد",
            "संसाधन से कनेक्ट नहीं हो सका", "রিসোর্সের সঙ্গে সংযোগ করা যায়নি", "وسیلے سے رابطہ نہیں ہو سکا", "无法连接到资源")

        Add("Сервер не ответил вовремя",
            "The server did not respond in time", "Сервер не відповів вчасно", "Der Server hat nicht rechtzeitig geantwortet", "Il server non ha risposto in tempo",
            "El servidor no respondió a tiempo", "Le serveur n'a pas répondu à temps", "O servidor não respondeu a tempo", "لم يستجب الخادم في الوقت المناسب",
            "सर्वर ने समय पर जवाब नहीं दिया", "সার্ভার সময়মতো সাড়া দেয়নি", "سرور نے وقت پر جواب نہیں دیا", "服务器未及时响应")

        Add("Сервер не отвечает или связь оборвалась",
            "The server is not responding or the connection was lost", "Сервер не відповідає або зв'язок обірвався",
            "Der Server antwortet nicht oder die Verbindung wurde unterbrochen", "Il server non risponde oppure la connessione si è interrotta",
            "El servidor no responde o se interrumpió la conexión", "Le serveur ne répond pas ou la connexion a été interrompue",
            "O servidor não responde ou a conexão foi interrompida", "الخادم لا يستجيب أو انقطع الاتصال",
            "सर्वर जवाब नहीं दे रहा या कनेक्शन टूट गया", "সার্ভার সাড়া দিচ্ছে না বা সংযোগ বিচ্ছিন্ন হয়ে গেছে",
            "سرور جواب نہیں دے رہا یا کنکشن ٹوٹ گیا", "服务器没有响应，或连接已中断")

        Add("Устройство не готово: нет диска или носитель отключён",
            "The device is not ready: no disc or the drive is disconnected", "Пристрій не готовий: немає диска або носій відключено",
            "Das Gerät ist nicht bereit: kein Datenträger oder das Laufwerk ist getrennt", "Il dispositivo non è pronto: nessun disco o unità disconnessa",
            "El dispositivo no está listo: no hay disco o la unidad está desconectada", "Le périphérique n'est pas prêt : aucun disque ou le lecteur est déconnecté",
            "O dispositivo não está pronto: sem disco ou a unidade está desconectada", "الجهاز غير جاهز: لا يوجد قرص أو محرك الأقراص مفصول",
            "डिवाइस तैयार नहीं है: कोई डिस्क नहीं है या ड्राइव डिस्कनेक्ट है", "ডিভাইস প্রস্তুত নয়: কোনো ডিস্ক নেই বা ড্রাইভ বিচ্ছিন্ন আছে",
            "ڈیوائس تیار نہیں ہے: کوئی ڈسک نہیں یا ڈرائیو منقطع ہے", "设备未就绪：无光盘或驱动器已断开")

        Add("Сервер недоступен: подключение отклонено",
            "Server unavailable: connection refused", "Сервер недоступний: підключення відхилено",
            "Server nicht erreichbar: Verbindung abgelehnt", "Server non raggiungibile: connessione rifiutata",
            "Servidor no disponible: conexión rechazada", "Serveur inaccessible : connexion refusée",
            "Servidor indisponível: conexão recusada", "الخادم غير متاح: تم رفض الاتصال",
            "सर्वर उपलब्ध नहीं: कनेक्शन अस्वीकार किया गया", "সার্ভার পাওয়া যাচ্ছে না: সংযোগ প্রত্যাখ্যাত হয়েছে",
            "سرور دستیاب نہیں: کنکشن مسترد کر دیا گیا", "服务器不可用：连接被拒绝")

        Add("Сервер не принял логин или пароль",
            "The server rejected the login or password", "Сервер не прийняв логін або пароль",
            "Der Server hat den Benutzernamen oder das Kennwort abgelehnt", "Il server ha rifiutato il nome utente o la password",
            "El servidor rechazó el usuario o la contraseña", "Le serveur a refusé l'identifiant ou le mot de passe",
            "O servidor rejeitou o usuário ou a senha", "رفض الخادم اسم المستخدم أو كلمة المرور",
            "सर्वर ने उपयोगकर्ता नाम या पासवर्ड स्वीकार नहीं किया", "সার্ভার ব্যবহারকারীর নাম বা পাসওয়ার্ড গ্রহণ করেনি",
            "سرور نے صارف نام یا پاس ورڈ قبول نہیں کیا", "服务器拒绝了用户名或密码")

        Add("Сервер не разрешает доступ к этой папке",
            "The server does not allow access to this folder", "Сервер не дозволяє доступ до цієї папки",
            "Der Server erlaubt keinen Zugriff auf diesen Ordner", "Il server non consente l'accesso a questa cartella",
            "El servidor no permite el acceso a esta carpeta", "Le serveur n'autorise pas l'accès à ce dossier",
            "O servidor não permite o acesso a esta pasta", "لا يسمح الخادم بالوصول إلى هذا المجلد",
            "सर्वर इस फ़ोल्डर तक पहुँच की अनुमति नहीं देता", "সার্ভার এই ফোল্ডারে অ্যাক্সেসের অনুমতি দেয় না",
            "سرور اس فولڈر تک رسائی کی اجازت نہیں دیتا", "服务器不允许访问此文件夹")

        Add("Сервер отклонил запрос",
            "The server rejected the request", "Сервер відхилив запит", "Der Server hat die Anfrage abgelehnt", "Il server ha rifiutato la richiesta",
            "El servidor rechazó la solicitud", "Le serveur a rejeté la requête", "O servidor rejeitou a solicitação", "رفض الخادم الطلب",
            "सर्वर ने अनुरोध अस्वीकार कर दिया", "সার্ভার অনুরোধ প্রত্যাখ্যান করেছে", "سرور نے درخواست مسترد کر دی", "服务器拒绝了请求")

        Add("На сервере нет такой папки",
            "There is no such folder on the server", "На сервері немає такої папки", "Auf dem Server gibt es diesen Ordner nicht", "Sul server non esiste questa cartella",
            "No existe esa carpeta en el servidor", "Ce dossier n'existe pas sur le serveur", "Não existe essa pasta no servidor", "لا يوجد مثل هذا المجلد على الخادم",
            "सर्वर पर ऐसा कोई फ़ोल्डर नहीं है", "সার্ভারে এমন কোনো ফোল্ডার নেই", "سرور پر ایسا کوئی فولڈر نہیں ہے", "服务器上没有这个文件夹")

        Add("Windows уже держит подключение к этому серверу под другим именем. Отключите его (net use) и повторите",
            "Windows already holds a connection to this server under a different user name. Disconnect it (net use) and try again",
            "Windows уже тримає підключення до цього сервера під іншим іменем. Від'єднайте його (net use) і повторіть",
            "Windows hat bereits eine Verbindung zu diesem Server unter einem anderen Benutzernamen. Trennen Sie sie (net use) und versuchen Sie es erneut",
            "Windows mantiene già una connessione a questo server con un altro nome utente. Disconnetterla (net use) e riprovare",
            "Windows ya mantiene una conexión con este servidor con otro nombre de usuario. Desconéctela (net use) y vuelva a intentarlo",
            "Windows maintient déjà une connexion à ce serveur sous un autre nom d'utilisateur. Déconnectez-la (net use) puis réessayez",
            "O Windows já mantém uma conexão com este servidor com outro nome de usuário. Desconecte-a (net use) e tente novamente",
            "يحتفظ Windows بالفعل باتصال بهذا الخادم باسم مستخدم آخر. افصل الاتصال (net use) ثم أعد المحاولة",
            "Windows पहले से इस सर्वर से किसी दूसरे उपयोगकर्ता नाम से जुड़ा हुआ है। उस कनेक्शन को हटाएँ (net use) और फिर से प्रयास करें",
            "Windows ইতিমধ্যে অন্য ব্যবহারকারীর নামে এই সার্ভারের সঙ্গে একটি সংযোগ ধরে রেখেছে। সেটি বিচ্ছিন্ন করুন (net use) এবং আবার চেষ্টা করুন",
            "Windows پہلے ہی اس سرور سے کسی دوسرے صارف نام کے تحت جڑا ہوا ہے۔ اس کنکشن کو منقطع کریں (net use) اور دوبارہ کوشش کریں",
            "Windows 已用另一个用户名连接到此服务器。请断开该连接 (net use) 后重试")

        ' --- refreshing an open resource ------------------------------------------

        Add("Обновление списка «{0}»..",
            "Refreshing the list of «{0}»..", "Оновлення списку «{0}»..", "Liste von «{0}» wird aktualisiert..", "Aggiornamento dell'elenco di «{0}»..",
            "Actualizando la lista de «{0}»..", "Actualisation de la liste de «{0}»..", "Atualizando a lista de «{0}»..", "جارٍ تحديث قائمة «{0}»..",
            "«{0}» की सूची ताज़ा की जा रही है..", "«{0}»-এর তালিকা হালনাগাদ হচ্ছে..", "«{0}» کی فہرست تازہ کی جا رہی ہے..", "正在刷新「{0}」的列表..")
        ' --- a server as a destination (not yet) ----------------------------------

        ' --- a recipient slot that names a folder of a saved resource (007 §4.2) --------

        Add("! Каталог {0}: этого сервера нет в списке ресурсов - добавьте его через «Ресурсы»",
            "! Folder {0}: this server is not in the resource list - add it under «Resources»",
            "! Каталог {0}: цього сервера немає в списку ресурсів - додайте його через «Ресурси»",
            "! Ordner {0}: Dieser Server ist nicht in der Ressourcenliste - fügen Sie ihn unter «Ressourcen» hinzu",
            "! Cartella {0}: questo server non è nell'elenco delle risorse - aggiungilo da «Risorse»",
            "! Carpeta {0}: este servidor no está en la lista de recursos - añádalo en «Recursos»",
            "! Dossier {0} : ce serveur n'est pas dans la liste des ressources - ajoutez-le dans «Ressources»",
            "! Pasta {0}: este servidor não está na lista de recursos - adicione-o em «Recursos»",
            "! المجلد {0}: هذا الخادم غير موجود في قائمة الموارد - أضفه من «الموارد»",
            "! फ़ोल्डर {0}: यह सर्वर संसाधन सूची में नहीं है - इसे «संसाधन» में जोड़ें",
            "! ফোল্ডার {0}: এই সার্ভারটি রিসোর্সের তালিকায় নেই - «রিসোর্স»-এ এটি যোগ করুন",
            "! فولڈر {0}: یہ سرور وسائل کی فہرست میں نہیں ہے - اسے «وسائل» میں شامل کریں",
            "! 文件夹 {0}: 此服务器不在资源列表中 - 请在「资源」中添加")

        Add("! Каталог {0}: ключ сервера «{1}» ещё не проверен - откройте этот ресурс один раз",
            "! Folder {0}: the key of server «{1}» has not been verified yet - open this resource once",
            "! Каталог {0}: ключ сервера «{1}» ще не перевірено - відкрийте цей ресурс один раз",
            "! Ordner {0}: Der Schlüssel des Servers «{1}» wurde noch nicht geprüft - öffnen Sie diese Ressource einmal",
            "! Cartella {0}: la chiave del server «{1}» non è ancora stata verificata - apri questa risorsa una volta",
            "! Carpeta {0}: la clave del servidor «{1}» aún no se ha verificado - abra este recurso una vez",
            "! Dossier {0} : la clé du serveur «{1}» n'a pas encore été vérifiée - ouvrez cette ressource une fois",
            "! Pasta {0}: a chave do servidor «{1}» ainda não foi verificada - abra este recurso uma vez",
            "! المجلد {0}: لم يتم التحقق بعد من مفتاح الخادم «{1}» - افتح هذا المورد مرة واحدة",
            "! फ़ोल्डर {0}: सर्वर «{1}» की कुंजी अभी जाँची नहीं गई है - यह संसाधन एक बार खोलें",
            "! ফোল্ডার {0}: সার্ভার «{1}»-এর কী এখনও যাচাই করা হয়নি - এই রিসোর্সটি একবার খুলুন",
            "! فولڈر {0}: سرور «{1}» کی کلید ابھی تصدیق نہیں ہوئی - یہ وسیلہ ایک بار کھولیں",
            "! 文件夹 {0}: 服务器「{1}」的密钥尚未验证 - 请先打开此资源一次")

        Add("! Каталог {0}: ресурс «{1}» только для чтения",
            "! Folder {0}: resource «{1}» is read-only",
            "! Каталог {0}: ресурс «{1}» лише для читання",
            "! Ordner {0}: Die Ressource «{1}» ist schreibgeschützt",
            "! Cartella {0}: la risorsa «{1}» è di sola lettura",
            "! Carpeta {0}: el recurso «{1}» es de solo lectura",
            "! Dossier {0} : la ressource «{1}» est en lecture seule",
            "! Pasta {0}: o recurso «{1}» é somente leitura",
            "! المجلد {0}: المورد «{1}» للقراءة فقط",
            "! फ़ोल्डर {0}: संसाधन «{1}» केवल पढ़ने के लिए है",
            "! ফোল্ডার {0}: রিসোর্স «{1}» শুধু পড়ার জন্য",
            "! فولڈر {0}: وسیلہ «{1}» صرف پڑھنے کے لیے ہے",
            "! 文件夹 {0}: 资源「{1}」为只读")

        Add("! Сервер не ответил, свободно ли имя файла, - действие отменено",
            "! The server did not say whether the file name is free - the action was cancelled",
            "! Сервер не відповів, чи вільне ім'я файлу, - дію скасовано",
            "! Der Server hat nicht gemeldet, ob der Dateiname frei ist - die Aktion wurde abgebrochen",
            "! Il server non ha risposto se il nome del file è libero - azione annullata",
            "! El servidor no indicó si el nombre de archivo está libre - la acción se canceló",
            "! Le serveur n'a pas indiqué si le nom de fichier est libre - action annulée",
            "! O servidor não informou se o nome do arquivo está livre - a ação foi cancelada",
            "! لم يُجب الخادم عمّا إذا كان اسم الملف متاحًا - أُلغي الإجراء",
            "! सर्वर ने नहीं बताया कि फ़ाइल का नाम खाली है या नहीं - कार्रवाई रद्द कर दी गई",
            "! ফাইলের নামটি খালি কি না সার্ভার জানায়নি - কাজটি বাতিল করা হয়েছে",
            "! سرور نے نہیں بتایا کہ فائل کا نام خالی ہے یا نہیں - عمل منسوخ کر دیا گیا",
            "! 服务器未答复该文件名是否可用 - 操作已取消")

        Add("Папка на этом компьютере..",
            "A folder on this PC..", "Папка на цьому комп'ютері..", "Ein Ordner auf diesem PC..", "Una cartella su questo PC..",
            "Una carpeta de este equipo..", "Un dossier sur ce PC..", "Uma pasta neste computador..", "مجلد على هذا الكمبيوتر..",
            "इस पीसी पर एक फ़ोल्डर..", "এই পিসির একটি ফোল্ডার..", "اس پی سی پر ایک فولڈر..", "本机上的文件夹..")

        Add("Ресурс: {0}",
            "Resource: {0}", "Ресурс: {0}", "Ressource: {0}", "Risorsa: {0}",
            "Recurso: {0}", "Ressource : {0}", "Recurso: {0}", "المورد: {0}",
            "संसाधन: {0}", "রিসোর্স: {0}", "وسیلہ: {0}", "资源: {0}")

        ' --- the resources tab and the toolbar button (ticket 118) ------------------

        Add("Ресурс",
            "Resource", "Ресурс", "Ressource", "Risorsa",
            "Recurso", "Ressource", "Recurso", "مورد",
            "संसाधन", "রিসোর্স", "وسیلہ", "资源")

        Add("Открыть сохранённый ресурс..",
            "Open a saved resource..", "Відкрити збережений ресурс..", "Gespeicherte Ressource öffnen..", "Apri una risorsa salvata..",
            "Abrir un recurso guardado..", "Ouvrir une ressource enregistrée..", "Abrir um recurso salvo..", "فتح مورد محفوظ..",
            "सहेजा संसाधन खोलें..", "সংরক্ষিত রিসোর্স খুলুন..", "محفوظ وسیلہ کھولیں..", "打开已保存的资源..")

        Add("Экспорт..",
            "Export..", "Експорт..", "Exportieren..", "Esporta..",
            "Exportar..", "Exporter..", "Exportar..", "تصدير..",
            "निर्यात करें..", "রপ্তানি..", "برآمد کریں..", "导出..")

        Add("Серверы и сетевые папки",
            "Servers and network folders", "Сервери та мережеві папки", "Server und Netzwerkordner", "Server e cartelle di rete",
            "Servidores y carpetas de red", "Serveurs et dossiers réseau", "Servidores e pastas de rede", "الخوادم والمجلدات الشبكية",
            "सर्वर और नेटवर्क फ़ोल्डर", "সার্ভার ও নেটওয়ার্ক ফোল্ডার", "سرورز اور نیٹ ورک فولڈرز", "服务器和网络文件夹")

        Add("Сохранённые серверы SFTP и сетевые папки с паролем: открываются как обычные папки.",
            "Saved SFTP servers and password-protected network folders: they open like ordinary folders.",
            "Збережені SFTP-сервери та мережеві папки з паролем: відкриваються як звичайні папки.",
            "Gespeicherte SFTP-Server und Netzwerkordner mit Kennwort: Sie öffnen sich wie gewöhnliche Ordner.",
            "Server SFTP e cartelle di rete con password salvate: si aprono come cartelle normali.",
            "Servidores SFTP y carpetas de red con contraseña guardados: se abren como carpetas normales.",
            "Serveurs SFTP et dossiers réseau avec mot de passe enregistrés : ils s'ouvrent comme des dossiers ordinaires.",
            "Servidores SFTP e pastas de rede com senha salvos: abrem como pastas comuns.",
            "خوادم SFTP ومجلدات شبكة محمية بكلمة مرور محفوظة: تُفتح كمجلدات عادية.",
            "सहेजे गए SFTP सर्वर और पासवर्ड वाले नेटवर्क फ़ोल्डर: ये सामान्य फ़ोल्डर की तरह खुलते हैं।",
            "সংরক্ষিত SFTP সার্ভার ও পাসওয়ার্ডসহ নেটওয়ার্ক ফোল্ডার: এগি সাধারণ ফোল্ডারের মতো খোলে।",
            "محفوظ SFTP سرورز اور پاس ورڈ والے نیٹ ورک فولڈرز: یہ عام فولڈرز کی طرح کھلتے ہیں۔",
            "已保存的 SFTP 服务器和带密码的网络文件夹：像普通文件夹一样打开。")

        Add("Серверы и сетевые папки: добавить, удалить, проверить, импортировать и передать на другой компьютер.",
            "Servers and network folders: add, remove, test, import and hand over to another computer.",
            "Сервери та мережеві папки: додати, видалити, перевірити, імпортувати та передати на інший комп'ютер.",
            "Server und Netzwerkordner: hinzufügen, entfernen, prüfen, importieren und an einen anderen Computer übergeben.",
            "Server e cartelle di rete: aggiungere, rimuovere, verificare, importare e trasferire su un altro computer.",
            "Servidores y carpetas de red: añadir, quitar, comprobar, importar y pasar a otro equipo.",
            "Serveurs et dossiers réseau : ajouter, supprimer, vérifier, importer et transmettre à un autre ordinateur.",
            "Servidores e pastas de rede: adicionar, remover, verificar, importar e passar para outro computador.",
            "خوادم ومجلدات شبكية: أضف واحذف وافحص واستورد ومرر إلى كمبيوتر آخر.",
            "सर्वर और नेटवर्क फ़ोल्डर: जोड़ें, हटाएँ, जाँचें, आयात करें और दूसरे कंप्यूटर पर भेजें।",
            "সার্ভার ও নেটওয়ার্ক ফোল্ডার: যোগ করুন, মুছুন, যাচাই করুন, আমদানি করুন ও অন্য কম্পিউটারে পাঠান।",
            "سرورز اور نیٹ ورک فولڈرز: شامل کریں، حذف کریں، جانچیں، درآمد کریں اور دوسرے کمپیوٹر پر بھیجیں۔",
            "服务器和网络文件夹：添加、删除、检查、导入并传送到另一台计算机。")

        ' --- the export dialog (ticket 118) -----------------------------------------

        Add("Экспорт ресурса",
            "Export resource", "Експорт ресурсу", "Ressource exportieren", "Esporta risorsa",
            "Exportar recurso", "Exporter la ressource", "Exportar recurso", "تصدير المورد",
            "संसाधन निर्यात", "রিসোর্স রপ্তানি", "وسیلہ برآمد کریں", "导出资源")

        Add("Сохранить в файл..",
            "Save to file..", "Зберегти у файл..", "In Datei speichern..", "Salva su file..",
            "Guardar en archivo..", "Enregistrer dans un fichier..", "Salvar em arquivo..", "حفظ في ملف..",
            "फ़ाइल में सहेजें..", "ফাইলে সংরক্ষণ..", "فائل میں محفوظ کریں..", "保存到文件..")

        Add("Копировать текст",
            "Copy text", "Копіювати текст", "Text kopieren", "Copia testo",
            "Copiar texto", "Copier le texte", "Copiar texto", "نسخ النص",
            "टेक्स्ट कॉपी करें", "টেক্সট কপি করুন", "ٹیکسٹ کاپی کریں", "复制文本")

        Add("Копировать код",
            "Copy code", "Копіювати код", "Code kopieren", "Copia codice",
            "Copiar código", "Copier le code", "Copiar código", "نسخ الرمز",
            "कोड कॉपी करें", "কোড কপি করুন", "کوڈ کاپی کریں", "复制代码")

        Add("Без пароля",
            "Without the password", "Без пароля", "Ohne Kennwort", "Senza password",
            "Sin contraseña", "Sans le mot de passe", "Sem a senha", "بدون كلمة المرور",
            "पासवर्ड के बिना", "পাসওয়ার্ড ছাড়া", "پاس ورڈ کے بغیر", "不带密码")

        Add("С паролем",
            "With the password", "З паролем", "Mit Kennwort", "Con password",
            "Con contraseña", "Avec le mot de passe", "Com a senha", "مع كلمة المرور",
            "पासवर्ड के साथ", "পাসওয়ার্ডসহ", "پاس ورڈ کے ساتھ", "带密码")

        Add("Передать можно только сервер SFTP: файл настроек не описывает сетевую папку Windows.",
            "Only an SFTP server can be handed over: the settings file does not describe a Windows network folder.",
            "Передати можна лише сервер SFTP: файл налаштувань не описує мережеву папку Windows.",
            "Nur ein SFTP-Server kann übergeben werden: Die Einstellungsdatei beschreibt keinen Windows-Netzwerkordner.",
            "È possibile trasferire solo un server SFTP: il file di impostazioni non descrive una cartella di rete Windows.",
            "Solo se puede pasar un servidor SFTP: el archivo de configuración no describe una carpeta de red de Windows.",
            "Seul un serveur SFTP peut être transmis : le fichier de paramètres ne décrit pas un dossier réseau Windows.",
            "Apenas um servidor SFTP pode ser passado: o arquivo de configurações não descreve uma pasta de rede do Windows.",
            "لا يمكن تمرير سوى خادم SFTP: ملف الإعدادات لا يصف مجلد شبكة من Windows.",
            "केवल SFTP सर्वर ही भेजा जा सकता है: सेटिंग फ़ाइल Windows के नेटवर्क फ़ोल्डर का वर्णन नहीं करती।",
            "শুধুমাত্র SFTP সার্ভার পাঠানো যায়: সেটিংস ফাইল Windows নেটওয়ার্ক ফোল্ডার বর্ণনা করে না।",
            "صرف SFTP سرور ہی بھیجا جا سکتا ہے: ترتیبات کی فائل Windows کے نیٹ ورک فولڈر کو بیان نہیں کرتی۔",
            "只能传送 SFTP 服务器：设置文件不描述 Windows 网络文件夹。")

        Add("Ключ сервера ещё не запомнен. Откройте ресурс один раз и подтвердите ключ - тогда его можно передать.",
            "The server key is not remembered yet. Open the resource once and confirm the key - then it can be handed over.",
            "Ключ сервера ще не запам'ятовано. Відкрийте ресурс один раз і підтвердіть ключ - тоді його можна передати.",
            "Der Serverschlüssel ist noch nicht gemerkt. Öffnen Sie die Ressource einmal und bestätigen Sie den Schlüssel - dann kann er übergeben werden.",
            "La chiave del server non è ancora memorizzata. Aprire la risorsa una volta e confermare la chiave - poi potrà essere trasferita.",
            "La clave del servidor aún no está guardada. Abra el recurso una vez y confirme la clave - entonces se podrá pasar.",
            "La clé du serveur n'est pas encore mémorisée. Ouvrez la ressource une fois et confirmez la clé - elle pourra alors être transmise.",
            "A chave do servidor ainda não foi lembrada. Abra o recurso uma vez e confirme a chave - então ela poderá ser passada.",
            "مفتاح الخادم غير محفوظ بعد. افتح المورد مرة واحدة وأكد المفتاح - عندها يمكن تمريره.",
            "सर्वर की कुंजी अभी याद नहीं है। संसाधन एक बार खोलें और कुंजी की पुष्टि करें - तब उसे भेजा जा सकेगा।",
            "সার্ভারের কী এখনও মনে রাখা হয়নি। রিসোর্সটি একবার খুলুন ও কী নিশ্চিত করুন - তখন এটি পাঠানো যাবে।",
            "سرور کی کلید ابھی محفوظ نہیں ہے۔ وسیلہ ایک بار کھولیں اور کلید کی تصدیق کریں - پھر اسے بھیجا جا سکتا ہے۔",
            "服务器密钥尚未记住。请先打开一次该资源并确认密钥 - 之后才能传送。")

        Add("У ресурса нет адреса, который можно передать.",
            "The resource has no address that can be handed over.",
            "У ресурса немає адреси, яку можна передати.",
            "Die Ressource hat keine Adresse, die übergeben werden könnte.",
            "La risorsa non ha un indirizzo che possa essere trasferito.",
            "El recurso no tiene una dirección que se pueda pasar.",
            "La ressource n'a aucune adresse transmissible.",
            "O recurso não tem endereço que possa ser passado.",
            "لا مورد له عنوان يمكن تمريره.",
            "संसाधन का कोई ऐसा पता नहीं है जो भेजा जा सके।",
            "রিসোর্সের এমন কোনো ঠিকানা নেই যা পাঠানো যায়।",
            "وسیلے کا کوئی ایسا پتہ نہیں جو بھیجا جا سکے۔",
            "该资源没有可传送的地址。")

        Add("Папка ресурса записана так, что файл настроек её не примет. Исправьте её через «Изменить..».",
            "The resource's folder is written in a way the settings file will not accept. Fix it via «Edit..».",
            "Папку ресурсу записано так, що файл налаштувань її не прийме. Виправте її через «Змінити..».",
            "Der Ordner der Ressource ist so geschrieben, dass die Einstellungsdatei ihn nicht annimmt. Korrigieren Sie ihn über «Bearbeiten..».",
            "La cartella della risorsa è scritta in modo che il file di impostazioni non la accetterà. Correggerla tramite «Modifica..».",
            "La carpeta del recurso está escrita de forma que el archivo de configuración no la aceptará. Corríjala mediante «Editar..».",
            "Le dossier de la ressource est écrit d'une façon que le fichier de paramètres n'acceptera pas. Corrigez-le via «Modifier..».",
            "A pasta do recurso está escrita de um jeito que o arquivo de configurações não aceitará. Corrija-a por «Editar..».",
            "مجلد المورد مكتوب بطريقة لن يقبلها ملف الإعدادات. صححه عبر «تعديل..».",
            "संसाधन का फ़ोल्डर ऐसे लिखा गया है जिसे सेटिंग फ़ाइल स्वीकार नहीं करेगी। «बदलें..» से उसे ठीक करें।",
            "রিসোর্সের ফোল্ডাটি এমনভাবে লেখা যা সেটিংস ফাইল গ্রহণ করবে না। «সম্পাদনা..» দিয়ে ঠিক করুন।",
            "وسیلے کا فولڈر اسی طرح لکھا گیا ہے جسے ترتیبات کی فائل قبول نہیں کرے گی۔ «ترمیم..» کے ذریعے درست کریں۔",
            "资源文件夹的写法是设置文件不会接受的。请通过「编辑..」修正。")

        Add("Пароль не сохранён - файл будет без пароля.",
            "The password is not saved - the file will be without one.",
            "Пароль не збережено - файл буде без пароля.",
            "Das Kennwort ist nicht gespeichert - die Datei wird ohne eines erstellt.",
            "La password non è salvata - il file sarà senza password.",
            "La contraseña no está guardada - el archivo irá sin ella.",
            "Le mot de passe n'est pas enregistré - le fichier n'en contiendra pas.",
            "A senha não está salva - o arquivo ficará sem ela.",
            "كلمة المرور غير محفوظة - سيكون الملف بدون واحدة.",
            "पासवर्ड सहेजा नहीं गया है - फ़ाइल उसके बिना बनेगी।",
            "পাসওয়ার্ড সংরক্ষিত নেই - ফাইলটি এমনি ছাড়া হবে।",
            "پاس ورڈ محفوظ نہیں ہے - فائل اس کے بغیر بنے گی۔",
            "密码未保存 - 文件将不含密码。")

        Add("Файл содержит ключ доступа к серверу. Передавайте его только владельцу и не оставляйте на общих дисках.",
            "The file carries the access key to the server. Hand it only to its owner and never leave it on shared disks.",
            "Файл містить ключ доступу до сервера. Передавайте його лише власнику і не залишайте на спільних дисках.",
            "Die Datei enthält den Zugriffsschlüssel zum Server. Geben Sie ihn nur dem Besitzer und lassen Sie ihn nie auf gemeinsamen Laufwerken.",
            "Il file contiene la chiave di accesso al server. Consegnarla solo al proprietario e non lasciarla su dischi condivisi.",
            "El archivo contiene la clave de acceso al servidor. Entrégueselo solo a su dueño y no lo deje en discos compartidos.",
            "Le fichier contient la clé d'accès au serveur. Ne le transmettez qu'à son propriétaire et ne le laissez pas sur des disques partagés.",
            "O arquivo contém a chave de acesso ao servidor. Entregue-o apenas ao dono e não o deixe em discos compartilhados.",
            "يحتوي الملف على مفتاح الوصول إلى الخادم. مرره للمالك فقط ولا تتركه على الأقراص المشتركة.",
            "फ़ाइल में सर्वर की एक्सेस कुंजी है। उसे केवल स्वामी को दें और साझा डिस्क पर न छोड़ें।",
            "ফাইলে সার্ভারের অ্যাক্সেস কী আছে। শুধু মালিককে দিন ও শেয়ার্ড ডিস্কে রাখবেন না।",
            "فائل میں سرور کی رسائی کلید ہے۔ اسے صرف مالک کو دیں اور مشترکہ ڈسکس پر نہ چھوڑیں۔",
            "文件包含服务器的访问密钥。只交给所有者本人，不要留在共享磁盘上。")

        ' "Сохранено: {0}" is registered once, by Localization.Editor.vb - a second
        ' registration here broke F19 (no localization key is registered twice).

        Add("Здесь нельзя сохранить: диск (FAT/exFAT или сетевой) не умеет закрывать файл от других пользователей. Выберите папку на диске NTFS.",
            "It cannot be saved here: this disk (FAT/exFAT or a network one) cannot keep a file closed to other users. Choose a folder on an NTFS disk.",
            "Тут не можна зберегти: диск (FAT/exFAT або мережевий) не вміє закривати файл від інших користувачів. Виберіть папку на диску NTFS.",
            "Hier kann nicht gespeichert werden: Das Laufwerk (FAT/exFAT oder ein Netzlaufwerk) kann eine Datei nicht vor anderen Benutzern schützen. Wählen Sie einen Ordner auf einem NTFS-Laufwerk.",
            "Non è possibile salvare qui: il disco (FAT/exFAT o di rete) non sa tenere un file chiuso agli altri utenti. Scegliere una cartella su un disco NTFS.",
            "No se puede guardar aquí: el disco (FAT/exFAT o de red) no sabe mantener un archivo cerrado a otros usuarios. Elija una carpeta en un disco NTFS.",
            "Impossible d'enregistrer ici : le disque (FAT/exFAT ou réseau) ne sait pas tenir un fichier fermé aux autres utilisateurs. Choisissez un dossier sur un disque NTFS.",
            "Não é possível salvar aqui: o disco (FAT/exFAT ou de rede) não sabe manter um arquivo fechado para outros usuários. Escolha uma pasta em um disco NTFS.",
            "لا يمكن الحفظ هنا: القرص (FAT/exFAT أو شبكي) لا يعرف إغلاق الملف أمام المستخدمين الآخرين. اختر مجلدًا على قرص NTFS.",
            "यहाँ सहेजा नहीं जा सकता: डिस्क (FAT/exFAT या नेटवर्क) फ़ाइल को दूसरे उपयोगकर्ताओं से बंद नहीं रख सकती। NTFS डिस्क पर फ़ोल्डर चुनें।",
            "এখানে সংরক্ষণ করা যায় না: ডিস্ক (FAT/exFAT বা নেটওয়ার্ক) ফাইল অন্য ব্যবহারকারীর থেকে বন্ধ রাখতে পারে না। NTFS ডিস্কে ফোল্ডার বাছুন।",
            "یہاں محفوظ نہیں کیا جا سکتا: ڈسک (FAT/exFAT یا نیٹ ورک) فائل کو دوسرے صارفین سے بند نہیں رکھ سکتی۔ NTFS ڈسک پر فولڈر منتخب کریں۔",
            "无法保存在这里：该磁盘（FAT/exFAT 或网络磁盘）不能将文件对其他用户关闭。请选择 NTFS 磁盘上的文件夹。")

        Add("Здесь нельзя сохранить: эту папку могут менять другие пользователи или она перенаправлена. Выберите свою папку.",
            "It cannot be saved here: other users can change this folder, or it is redirected. Choose a folder of your own.",
            "Тут не можна зберегти: цю папку можуть змінювати інші користувачі або вона перенаправлена. Виберіть власну папку.",
            "Hier kann nicht gespeichert werden: Diesen Ordner können andere Benutzer ändern, oder er ist umgeleitet. Wählen Sie einen eigenen Ordner.",
            "Non è possibile salvare qui: questa cartella può essere modificata da altri utenti oppure è reindirizzata. Scegliere una cartella propria.",
            "No se puede guardar aquí: otros usuarios pueden cambiar esta carpeta o está redirigida. Elija una carpeta suya.",
            "Impossible d'enregistrer ici : ce dossier peut être modifié par d'autres utilisateurs ou il est redirigé. Choisissez un dossier à vous.",
            "Não é possível salvar aqui: esta pasta pode ser alterada por outros usuários ou é redirecionada. Escolha uma pasta sua.",
            "لا يمكن الحفظ هنا: مستخدمون آخرون قد يغيرون هذا المجلد أو أنه مُعاد توجيهه. اختر مجلدًا خاصًا بك.",
            "यहाँ सहेजा नहीं जा सकता: इस फ़ोल्डर को दूसरे उपयोगकर्ता बदल सकते हैं या वह रीडायरेक्टेड है। अपना फ़ोल्डर चुनें।",
            "এখানে সংরক্ষণ করা যায় না: এই ফোল্ডার অন্যরা বদলাতে পারে বা এটি রিডাইরেক্টেড। নিজের ফোল্ডার বাছুন।",
            "یہاں محفوظ نہیں کیا جا سکتا: دوسرے صارفین اس فولڈر کو بدل سکتے ہیں یا یہ ری ڈائریکٹ ہے۔ اپنا فولڈر منتخب کریں۔",
            "无法保存在这里：其他用户可以更改此文件夹，或者它已被重定向。请选择您自己的文件夹。")

        Add("Не удалось сохранить файл. Ничего не потеряно: прежний файл остался как был.",
            "The file could not be saved. Nothing is lost: the previous file is unchanged.",
            "Не вдалося зберегти файл. Нічого не втрачено: попередній файл залишився як був.",
            "Die Datei konnte nicht gespeichert werden. Nichts ist verloren: Die bisherige Datei ist unverändert.",
            "Il file non è stato salvato. Nulla è perso: il file precedente è rimasto com'era.",
            "No se pudo guardar el archivo. Nada se pierde: el archivo anterior quedó como estaba.",
            "Le fichier n'a pas pu être enregistré. Rien n'est perdu : le fichier précédent est resté tel quel.",
            "Não foi possível salvar o arquivo. Nada se perdeu: o arquivo anterior permaneceu como estava.",
            "تعذر حفظ الملف. لم يُفقد شيء: الملف السابق بقي كما كان.",
            "फ़ाइल सहेजी नहीं जा सकी। कुछ नहीं खोया: पहले की फ़ाइल वैसी ही है।",
            "ফাইল সংরক্ষণ করা যায়নি। কিছুই হারায়নি: আগের ফাইল অক্ষত।",
            "فائل محفوظ نہیں ہو سکی۔ کچھ نہیں کھویا: پرانی فائل ویسے ہی ہے۔",
            "文件保存失败。没有任何损失：原来的文件保持原样。")

        Add("Скопировано. Это ключ доступа: вставьте его только туда, куда нужно.",
            "Copied. This is an access key: paste it only where it is needed.",
            "Скопійовано. Це ключ доступу: вставте його лише туди, куди треба.",
            "Kopiert. Dies ist ein Zugriffsschlüssel: Fügen Sie ihn nur dort ein, wo er gebraucht wird.",
            "Copiato. È una chiave di accesso: incollarla solo dove serve.",
            "Copiado. Es una clave de acceso: péguela solo donde haga falta.",
            "Copié. C'est une clé d'accès : collez-la uniquement là où elle est nécessaire.",
            "Copiado. Esta é uma chave de acesso: cole-a somente onde for necessário.",
            "تم النسخ. هذا مفتاح وصول: ألصقه فقط حيث يلزم.",
            "कॉपी हो गया। यह एक्सेस कुंजी है: इसे केवल जहाँ ज़रूरी है वहीं पेस्ट करें।",
            "কপি হয়েছে। এটি অ্যাক্সেস কী: শুধু যেখানে দরকার সেখানেই পেস্ট করুন।",
            "کاپی ہو گیا۔ یہ رسائی کلید ہے: اسے صرف جہاں ضرورت ہو وہیں پیسٹ کریں۔",
            "已复制。这是访问密钥：只粘贴到需要的地方。")

        Add("Буфер обмена занят другой программой. Повторите.",
            "The clipboard is busy with another program. Try again.",
            "Буфер обміну зайнятий іншою програмою. Повторіть.",
            "Die Zwischenablage ist von einem anderen Programm belegt. Versuchen Sie es erneut.",
            "Gli appunti sono occupati da un altro programma. Riprovare.",
            "El portapapeles está ocupado por otro programa. Inténtelo de nuevo.",
            "Le presse-papiers est occupé par un autre programme. Réessayez.",
            "A área de transferência está ocupada por outro programa. Tente novamente.",
            "الحافظة مشغولة ببرنامج آخر. أعد المحاولة.",
            "क्लिपबोर्ड किसी अन्य प्रोग्राम के उपयोग में है। फिर कोशिश करें।",
            "ক্লিপবোর্ড অন্য প্রোগ্রামের দখলে। আবার চেষ্টা করুন।",
            "کلپ بورڈ کسی اور پروگرام کے پاس ہے۔ دوبارہ کوشش کریں۔",
            "剪贴板被另一个程序占用。请重试。")

        Add("Не удалось подготовить файл настроек.",
            "The settings file could not be prepared.",
            "Не вдалося підготувати файл налаштувань.",
            "Die Einstellungsdatei konnte nicht vorbereitet werden.",
            "Impossibile preparare il file di impostazioni.",
            "No se pudo preparar el archivo de configuración.",
            "Le fichier de paramètres n'a pas pu être préparé.",
            "Não foi possível preparar o arquivo de configurações.",
            "تعذر تجهيز ملف الإعدادات.",
            "सेटिंग फ़ाइल तैयार नहीं की जा सकी।",
            "সেটিংস ফাইল তৈরি করা যায়নি।",
            "ترتیبات کی فائل تیار نہیں ہو سکی۔",
            "无法生成设置文件。")

        ' --- the local SFTP server's shares, shown in the viewer's list as a mirror ---------
        ' The Share Manager owns these folders; the viewer only shows them and hands the
        ' user over. The sentences name the Share Manager as the place to go - they never
        ' offer to change the folder here.

        Add("Общая папка (Share Manager)",
            "Shared folder (Share Manager)", "Спільна папка (Share Manager)",
            "Freigegebener Ordner (Share Manager)", "Cartella condivisa (Share Manager)",
            "Carpeta compartida (Share Manager)", "Dossier partagé (Share Manager)", "Pasta compartilhada (Share Manager)",
            "مجلد مشترك (Share Manager)",
            "साझा फ़ोल्डर (Share Manager)", "শেয়ার করা ফোল্ডার (Share Manager)", "مشترک فولڈر (Share Manager)",
            "共享文件夹 (Share Manager)")

        Add("Диск (Share Manager)",
            "Disk (Share Manager)", "Диск (Share Manager)",
            "Datenträger (Share Manager)", "Disco (Share Manager)",
            "Disco (Share Manager)", "Disque (Share Manager)", "Disco (Share Manager)",
            "قرص (Share Manager)",
            "डिस्क (Share Manager)", "ডিস্ক (Share Manager)", "ڈسک (Share Manager)",
            "磁盘 (Share Manager)")

        Add("Этой общей папкой управляет Share Manager",
            "This shared folder is managed in Share Manager", "Цією спільною папкою керує Share Manager",
            "Dieser freigegebene Ordner wird im Share Manager verwaltet", "Questa cartella condivisa è gestita in Share Manager",
            "Esta carpeta compartida se gestiona en Share Manager", "Ce dossier partagé est géré dans Share Manager",
            "Esta pasta compartilhada é gerenciada no Share Manager", "هذا المجلد المشترك يُدار في Share Manager",
            "इस साझा फ़ोल्डर को Share Manager में प्रबंधित किया जाता है", "এই শেয়ার করা ফোল্ডারটি Share Manager-এ পরিচালিত হয়",
            "یہ مشترک فولڈر Share Manager میں منظم کیا جاتا ہے", "此共享文件夹由 Share Manager 管理")

        Add("Этой общей папкой управляет Share Manager - открываю его..",
            "This shared folder is managed in Share Manager - opening it..", "Цією спільною папкою керує Share Manager - відкриваю його..",
            "Dieser freigegebene Ordner wird im Share Manager verwaltet - er wird geöffnet..",
            "Questa cartella condivisa è gestita in Share Manager - apertura..",
            "Esta carpeta compartida se gestiona en Share Manager - abriéndolo..",
            "Ce dossier partagé est géré dans Share Manager - ouverture..",
            "Esta pasta compartilhada é gerenciada no Share Manager - abrindo-o..",
            "هذا المجلد المشترك يُدار في Share Manager - جارٍ فتحه..",
            "इस साझा फ़ोल्डर को Share Manager में प्रबंधित किया जाता है - उसे खोल रहा हूँ..",
            "এই শেয়ার করা ফোল্ডারটি Share Manager-এ পরিচালিত হয় - খুলছি..",
            "یہ مشترک فولڈر Share Manager میں منظم کیا جاتا ہے - کھول رہا ہوں..",
            "此共享文件夹由 Share Manager 管理 - 正在打开..")

        Add("Папки нет на диске - проверьте общую папку в Share Manager",
            "The folder is not on the disk - check the shared folder in Share Manager",
            "Папки немає на диску - перевірте спільну папку в Share Manager",
            "Der Ordner ist nicht auf dem Datenträger - prüfen Sie den freigegebenen Ordner im Share Manager",
            "La cartella non è sul disco - controllare la cartella condivisa in Share Manager",
            "La carpeta no está en el disco - compruebe la carpeta compartida en Share Manager",
            "Le dossier n'est pas sur le disque - vérifiez le dossier partagé dans Share Manager",
            "A pasta não está no disco - verifique a pasta compartilhada no Share Manager",
            "المجلد غير موجود على القرص - تحقق من المجلد المشترك في Share Manager",
            "फ़ोल्डर डिस्क पर नहीं है - साझा फ़ोल्डर की Share Manager में जाँच करें",
            "ফোল্ডারটি ডিস্কে নেই - শেয়ার করা ফোল্ডারটি Share Manager-এ দেখুন",
            "فولڈر ڈسک پر موجود نہیں - مشترک فولڈر کی Share Manager میں تصدیق کریں",
            "磁盘上没有该文件夹 - 请在 Share Manager 中检查此共享文件夹")

        Add("Нет доступа к папке на этом компьютере - она смонтирована службой. Проверьте общую папку в Share Manager",
            "No access to the folder on this computer - it is mounted by the service. Check the shared folder in Share Manager",
            "Немає доступу до папки на цьому комп'ютері - її змонтовано службою. Перевірте спільну папку в Share Manager",
            "Kein Zugriff auf den Ordner auf diesem Computer - er wird vom Dienst gemountet. Prüfen Sie den freigegebenen Ordner im Share Manager",
            "Nessun accesso alla cartella su questo computer - è montata dal servizio. Controllare la cartella condivisa in Share Manager",
            "Sin acceso a la carpeta en este ordenador - está montada por el servicio. Compruebe la carpeta compartida en Share Manager",
            "Pas d'accès au dossier sur cet ordinateur - il est monté par le service. Vérifiez le dossier partagé dans Share Manager",
            "Sem acesso à pasta neste computador - ela é montada pelo serviço. Verifique a pasta compartilhada no Share Manager",
            "لا يمكن الوصول إلى المجلد على هذا الكمبيوتر - فهو مثبت بواسطة الخدمة. تحقق من المجلد المشترك في Share Manager",
            "इस कंप्यूटर पर फ़ोल्डर तक पहुँच नहीं है - यह सेवा द्वारा माउंट किया गया है। साझा फ़ोल्डर की Share Manager में जाँच करें",
            "নো অ্যাক্সেস কম্পিউটারের এই ফোল্ডারে - এটি পরিষেবা দ্বারা মাউন্ট করা। শেয়ার করা ফোল্ডারটি Share Manager-এ দেখুন",
            "اس فولڈر تک رسائی نہیں اس کمپیوٹر پر - یہ سروس نے ماؤنٹ کیا ہے۔ مشترک فولڈر کی Share Manager میں تصدیق کریں",
            "无法访问此计算机上的该文件夹 - 它由服务挂载。请在 Share Manager 中检查此共享文件夹")

        Add("«{0}»: папки нет на диске - проверьте общую папку в Share Manager",
            "«{0}»: the folder is not on the disk - check the shared folder in Share Manager",
            "«{0}»: папки немає на диску - перевірте спільну папку в Share Manager",
            "«{0}»: Der Ordner ist nicht auf dem Datenträger - prüfen Sie den freigegebenen Ordner im Share Manager",
            "«{0}»: la cartella non è sul disco - controllare la cartella condivisa in Share Manager",
            "«{0}»: la carpeta no está en el disco - compruebe la carpeta compartida en Share Manager",
            "«{0}» : le dossier n'est pas sur le disque - vérifiez le dossier partagé dans Share Manager",
            "«{0}»: a pasta não está no disco - verifique a pasta compartilhada no Share Manager",
            "«{0}»: المجلد غير موجود على القرص - تحقق من المجلد المشترك في Share Manager",
            "«{0}»: फ़ोल्डर डिस्क पर नहीं है - साझा फ़ोल्डर की Share Manager में जाँच करें",
            "«{0}»: ফোল্ডারটি ডিস্কে নেই - শেয়ার করা ফোল্ডারটি Share Manager-এ দেখুন",
            "«{0}»: فولڈر ڈسک پر موجود نہیں - مشترک فولڈر کی Share Manager میں تصدیق کریں",
            "「{0}」：磁盘上没有该文件夹 - 请在 Share Manager 中检查此共享文件夹")

        Add("«{0}»: нет доступа к папке на этом компьютере - она смонтирована службой. Проверьте общую папку в Share Manager",
            "«{0}»: no access to the folder on this computer - it is mounted by the service. Check the shared folder in Share Manager",
            "«{0}»: немає доступу до папки на цьому комп'ютері - її змонтовано службою. Перевірте спільну папку в Share Manager",
            "«{0}»: Kein Zugriff auf den Ordner auf diesem Computer - er wird vom Dienst gemountet. Prüfen Sie den freigegebenen Ordner im Share Manager",
            "«{0}»: Nessun accesso alla cartella su questo computer - è montata dal servizio. Controllare la cartella condivisa in Share Manager",
            "«{0}»: Sin acceso a la carpeta en este ordenador - está montada por el servicio. Compruebe la carpeta compartida en Share Manager",
            "«{0}» : Pas d'accès au dossier sur cet ordinateur - il est monté par le service. Vérifiez le dossier partagé dans Share Manager",
            "«{0}»: Sem acesso à pasta neste computador - ela é montada pelo serviço. Verifique a pasta compartilhada no Share Manager",
            "«{0}»: لا يمكن الوصول إلى المجلد على هذا الكمبيوتر - فهو مثبت بواسطة الخدمة. تحقق من المجلد المشترك في Share Manager",
            "«{0}»: इस कंप्यूटर पर फ़ोल्डर तक पहुँच नहीं है - यह सेवा द्वारा माउंट किया गया है। साझा फ़ोल्डर की Share Manager में जाँच करें",
            "«{0}»: নো অ্যাক্সেস কম্পিউটারের এই ফোল্ডারে - এটি পরিষেবা দ্বারা মাউন্ট করা। শেয়ার করা ফোল্ডারটি Share Manager-এ দেখুন",
            "«{0}»: اس فولڈر تک رسائی نہیں اس کمپیوٹر پر - یہ سروس نے ماؤنٹ کیا ہے۔ مشترک فولڈر کی Share Manager میں تصدیق کریں",
            "「{0}」：无法访问此计算机上的该文件夹 - 它由服务挂载。请在 Share Manager 中检查此共享文件夹")

        ' Spec 227: phone connection code and QR intake
        Add("Сканировать камерой..",
            "Scan with camera..",
            "Сканувати камерою..",
            "Mit Kamera scannen..",
            "Scansiona con la fotocamera..",
            "Escanear con cámara..",
            "Scanner avec la caméra..",
            "Escanear com câmera..",
            "مسح بالكاميرا..",
            "कैमरे से स्कैन करें..",
            "ক্যামেরা দিয়ে স্ক্যান করুন..",
            "کیمرے سے اسکین کریں..",
            "使用摄像头扫描..")

        Add("Показать код для телефона..",
            "Show code for phone..",
            "Показати код для телефону..",
            "Code für Telefon anzeigen..",
            "Mostra codice per telefono..",
            "Mostrar código para el teléfono..",
            "Afficher le code pour le téléphone..",
            "Mostrar código para o telefone..",
            "إظهار الرمز للهاتف..",
            "फ़ोन के लिए कोड दिखाएं..",
            "ফোনের জন্য কোড দেখান..",
            "فون کے لیے کوڈ دکھائیں..",
            "显示手机连接码..")

        Add("Файлы настроек и изображений QR (*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp|Файлы настроек (*.fmscfg;*.json;*.txt)|*.fmscfg;*.json;*.txt|Изображения с QR-кодом (*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.png;*.jpg;*.jpeg;*.bmp;*.webp|Все файлы (*.*)|*.*",
            "Config and QR image files (*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp|Config files (*.fmscfg;*.json;*.txt)|*.fmscfg;*.json;*.txt|QR code images (*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.png;*.jpg;*.jpeg;*.bmp;*.webp|All files (*.*)|*.*",
            "Файли налаштувань та зображень QR (*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp|Файли налаштувань (*.fmscfg;*.json;*.txt)|*.fmscfg;*.json;*.txt|Зображення з QR-кодом (*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.png;*.jpg;*.jpeg;*.bmp;*.webp|Усі файли (*.*)|*.*",
            "Konfigurations- und QR-Bilddateien (*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp|Konfigurationsdateien (*.fmscfg;*.json;*.txt)|*.fmscfg;*.json;*.txt|QR-Code-Bilder (*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.png;*.jpg;*.jpeg;*.bmp;*.webp|Alle Dateien (*.*)|*.*",
            "File di configurazione e immagini QR (*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp|File di configurazione (*.fmscfg;*.json;*.txt)|*.fmscfg;*.json;*.txt|Immagini codice QR (*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.png;*.jpg;*.jpeg;*.bmp;*.webp|Tutti i file (*.*)|*.*",
            "Archivos de configuración e imágenes QR (*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp|Archivos de configuración (*.fmscfg;*.json;*.txt)|*.fmscfg;*.json;*.txt|Imágenes de código QR (*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.png;*.jpg;*.jpeg;*.bmp;*.webp|Todos los archivos (*.*)|*.*",
            "Fichiers de configuration et d'images QR (*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp|Fichiers de configuration (*.fmscfg;*.json;*.txt)|*.fmscfg;*.json;*.txt|Images de code QR (*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.png;*.jpg;*.jpeg;*.bmp;*.webp|Tous les fichiers (*.*)|*.*",
            "Arquivos de configuração e imagens QR (*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp|Arquivos de configuração (*.fmscfg;*.json;*.txt)|*.fmscfg;*.json;*.txt|Imagens de código QR (*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.png;*.jpg;*.jpeg;*.bmp;*.webp|Todos os arquivos (*.*)|*.*",
            "ملفات الإعدادات وصور رمز QR (*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp|ملفات الإعدادات (*.fmscfg;*.json;*.txt)|*.fmscfg;*.json;*.txt|صور رمز QR (*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.png;*.jpg;*.jpeg;*.bmp;*.webp|كافة الملفات (*.*)|*.*",
            "कॉन्फ़िग और QR इमेज फ़ाइलें (*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp|कॉन्फ़िग फ़ाइलें (*.fmscfg;*.json;*.txt)|*.fmscfg;*.json;*.txt|QR कोड इमेज (*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.png;*.jpg;*.jpeg;*.bmp;*.webp|सभी फ़ाइलें (*.*)|*.*",
            "কনফিগ এবং QR ইমেজ ফাইল (*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp|কনফিগ ফাইল (*.fmscfg;*.json;*.txt)|*.fmscfg;*.json;*.txt|QR কোড ইমেজ (*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.png;*.jpg;*.jpeg;*.bmp;*.webp|সমস্ত ফাইল (*.*)|*.*",
            "کنفگ اور QR تصویر فائلیں (*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp|کنفگ فائلیں (*.fmscfg;*.json;*.txt)|*.fmscfg;*.json;*.txt|QR کوڈ تصاویر (*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.png;*.jpg;*.jpeg;*.bmp;*.webp|تمام فائلیں (*.*)|*.*",
            "配置文件和二维码图片 (*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp|配置文件 (*.fmscfg;*.json;*.txt)|*.fmscfg;*.json;*.txt|二维码图片 (*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.png;*.jpg;*.jpeg;*.bmp;*.webp|所有文件 (*.*)|*.*")

        Add("В буфере обмена нет текста или изображения",
            "Clipboard does not contain text or an image",
            "В буфері обміну немає тексту або зображення",
            "Zwischenablage enthält keinen Text oder kein Bild",
            "Gli appunti non contengono testo o un'immagine",
            "El portapapeles no contiene texto ni una imagen",
            "Le presse-papiers ne contient pas de texte ou d'image",
            "A área de transferência não contém texto ou imagem",
            "الحافظة لا تحتوي على نص أو صورة",
            "क्लिपबोर्ड में कोई टेक्स्ट या छवि नहीं है",
            "ক্লিপবোর্ডে কোনো টেক্সট বা ছবি নেই",
            "کلپ بورڈ میں کوئی متن یا تصویر نہیں ہے",
            "剪贴板中没有文本或图片")

        Add("В изображении не найден QR-код",
            "No QR code found in the image",
            "У зображенні не знайдено QR-код",
            "Kein QR-Code im Bild gefunden",
            "Nessun codice QR trovato nell'immagine",
            "No se encontró ningún código QR en la imagen",
            "Aucun code QR trouvé dans l'image",
            "Nenhum código QR encontrado na imagem",
            "لم يتم العثور على رمز QR في الصورة",
            "छवि में कोई QR कोड नहीं मिला",
            "ছবিতে কোনো QR কোড পাওয়া যায়নি",
            "تصویر میں کوئی QR کوڈ نہیں ملا",
            "图片中未找到二维码")

        Add("Изображение слишком велико для поиска QR-кода",
            "The image is too large for QR code detection",
            "Зображення занадто велике для пошуку QR-коду",
            "Das Bild ist zu groß für die QR-Code-Erkennung",
            "L'immagine è troppo grande per il rilevamento del codice QR",
            "La imagen es demasiado grande para detectar el código QR",
            "L'image est trop grande pour la détection du code QR",
            "A imagem é muito grande para detecção do código QR",
            "الصورة كبيرة جدًا للبحث عن رمز QR",
            "QR कोड खोजने के लिए छवि बहुत बड़ी है",
            "QR কোড সনাক্তকরণের জন্য ছবিটি খুব বড়",
            "QR کوڈ کی تلاش کے لیے تصویر بہت بڑی ہے",
            "图片太大，无法检测二维码")

        Add("В изображении найдено несколько QR-кодов",
            "Multiple QR codes found in the image",
            "У зображенні знайдено кілька QR-кодів",
            "Mehrere QR-Codes im Bild gefunden",
            "Trovati più codici QR nell'immagine",
            "Se encontraron varios códigos QR en la imagen",
            "Plusieurs codes QR trouvés dans l'image",
            "Vários códigos QR encontrados na imagem",
            "تم العثور على رموز QR متعددة في الصورة",
            "छवि में कई QR कोड मिले",
            "ছবিতে একাধিক QR কোড পাওয়া গেছে",
            "تصویر میں ایک سے زیادہ QR کوڈز ملے",
            "图片中找到多个二维码")

        Add("Не удалось распознать QR-код",
            "Failed to decode QR code",
            "Не вдалося розпізнати QR-код",
            "QR-Code konnte nicht dekodiert werden",
            "Impossibile decodificare il codice QR",
            "No se pudo decodificar el código QR",
            "Impossible de décoder le code QR",
            "Falha ao decodificar o código QR",
            "تعذر فك تشفير رمز QR",
            "QR कोड डिकोड करने में विफल",
            "QR কোড ডিকোড করতে ব্যর্থ হয়েছে",
            "QR کوڈ کو ڈی کوڈ کرنے میں ناکام",
            "无法识别二维码")

        Add("Не удалось прочитать файл изображения",
            "Failed to read image file",
            "Не вдалося прочитати файл зображення",
            "Bilddatei konnte nicht gelesen werden",
            "Impossibile leggere il file immagine",
            "No se pudo leer el archivo de imagen",
            "Impossible de lire le fichier image",
            "Falha ao ler o arquivo de imagem",
            "تعذر قراءة ملف الصورة",
            "छवि फ़ाइल पढ़ने में विफल",
            "ইমেজ ফাইল পড়তে ব্যর্থ হয়েছে",
            "تصویر فائل پڑھنے میں ناکام",
            "无法读取图片文件")

        Add("Буфер обмена занят другой программой",
            "Clipboard is busy with another program",
            "Буфер обміну зайнятий іншою програмою",
            "Zwischenablage wird von einem anderen Programm verwendet",
            "Gli appunti sono occupati da un altro programma",
            "El portapapeles está ocupado por otro programa",
            "Le presse-papiers est occupé par un autre programme",
            "A área de transferência está ocupada por outro programa",
            "الحافظة مشغولة ببرنامج آخر",
            "क्लिपबोर्ड किसी अन्य प्रोग्राम द्वारा व्यस्त है",
            "ক্লিপবোর্ড অন্য একটি প্রোগ্রামে ব্যস্ত রয়েছে",
            "کلپ بورڈ کسی دوسرے پروگرام کے استعمال میں ہے",
            "剪贴板正被其他程序占用")

        Add("Текст в буфере обмена слишком велик",
            "The text on the clipboard is too large",
            "Текст у буфері обміну завеликий",
            "Der Text in der Zwischenablage ist zu groß",
            "Il testo negli appunti è troppo grande",
            "El texto del portapapeles es demasiado grande",
            "Le texte du presse-papiers est trop volumineux",
            "O texto da área de transferência é grande demais",
            "النص الموجود في الحافظة كبير جدًا",
            "क्लिपबोर्ड का टेक्स्ट बहुत बड़ा है",
            "ক্লিপবোর্ডের টেক্সট খুব বড়",
            "کلپ بورڈ کا متن بہت بڑا ہے",
            "剪贴板中的文本过大")

        Add("Операция с буфером обмена уже идёт.",
            "A clipboard operation is already running.",
            "Операція з буфером обміну вже триває.",
            "Ein Vorgang mit der Zwischenablage läuft bereits.",
            "Un'operazione con gli appunti è già in corso.",
            "Ya hay una operación con el portapapeles en curso.",
            "Une opération sur le presse-papiers est déjà en cours.",
            "Já há uma operação com a área de transferência em andamento.",
            "هناك عملية على الحافظة قيد التنفيذ بالفعل.",
            "क्लिपबोर्ड का एक ऑपरेशन पहले से चल रहा है।",
            "ক্লিপবোর্ডের একটি অপারেশন ইতিমধ্যে চলছে।",
            "کلپ بورڈ کا ایک عمل پہلے سے جاری ہے۔",
            "已有一项剪贴板操作正在进行。")

        Add("Программа, которой принадлежит буфер обмена, не ответила вовремя. Подождите немного и попробуйте ещё раз.",
            "The program that owns the clipboard did not answer in time. Wait a moment and try again.",
            "Програма, якій належить буфер обміну, не відповіла вчасно. Зачекайте трохи й спробуйте ще раз.",
            "Das Programm, dem die Zwischenablage gehört, hat nicht rechtzeitig geantwortet. Warten Sie einen Moment und versuchen Sie es erneut.",
            "Il programma che possiede gli appunti non ha risposto in tempo. Attendi un momento e riprova.",
            "El programa que posee el portapapeles no respondió a tiempo. Espere un momento e inténtelo de nuevo.",
            "Le programme qui détient le presse-papiers n'a pas répondu à temps. Patientez un instant et réessayez.",
            "O programa que detém a área de transferência não respondeu a tempo. Aguarde um momento e tente novamente.",
            "لم يستجب البرنامج الذي يمتلك الحافظة في الوقت المناسب. انتظر قليلًا ثم حاول مرة أخرى.",
            "क्लिपबोर्ड का स्वामी प्रोग्राम समय पर जवाब नहीं दे सका। थोड़ा रुकें और फिर से प्रयास करें।",
            "ক্লিপবোর্ডের মালিক প্রোগ্রামটি সময়মতো সাড়া দেয়নি। একটু অপেক্ষা করে আবার চেষ্টা করুন।",
            "کلپ بورڈ کا مالک پروگرام بروقت جواب نہیں دے سکا۔ ذرا انتظار کریں اور دوبارہ کوشش کریں۔",
            "占用剪贴板的程序没有及时响应。请稍候再试。")

        Add("Подключение телефона",
            "Phone connection",
            "Підключення телефону",
            "Telefonverbindung",
            "Connessione del telefono",
            "Conexión del teléfono",
            "Connexion du téléphone",
            "Conexão do telefone",
            "اتصال الهاتف",
            "फ़ोन कनेक्शन",
            "ফোন সংযোগ",
            "فون کنکشن",
            "手机连接")

        Add("Отсканируйте этот QR-код телефоном, чтобы передать настройки папки",
            "Scan this QR code with your phone to transfer folder settings",
            "Відскануйте цей QR-код телефоном, щоб передати налаштування папки",
            "Scannen Sie diesen QR-Code mit Ihrem Telefon, um Ordnereinstellungen zu übertragen",
            "Scansiona questo codice QR con il telefono per trasferire le impostazioni della cartella",
            "Escanea este código QR con el teléfono para transferir la configuración de la carpeta",
            "Scannez ce code QR avec votre téléphone pour transférer les paramètres du dossier",
            "Escaneie este código QR com o celular para transferir as configurações da pasta",
            "امسح رمز QR هذا بهاتفك لنقل إعدادات المجلد",
            "फ़ोल्डर सेटिंग्स स्थानांतरित करने के लिए अपने फ़ोन से इस QR कोड को स्कैन करें",
            "ফোল্ডার সেটিংস স্থানান্তর করতে আপনার ফোন দিয়ে এই QR কোডটি স্ক্যান করুন",
            "فولڈر کی ترتیبات منتقل کرنے کے لیے اپنے فون سے اس QR کوڈ کو اسکین کریں",
            "用手机扫描此二维码以传输文件夹设置")

        Add("Ожидание подключения телефона..",
            "Waiting for phone connection..",
            "Очікування підключення телефону..",
            "Warten auf Telefonverbindung..",
            "In attesa della connessione del telefono..",
            "Esperando la conexión del teléfono..",
            "En attente de la connexion du téléphone..",
            "Aguardando conexão do telefone..",
            "في انتظار اتصال الهاتف..",
            "फ़ोन कनेक्शन की प्रतीक्षा की जा रही है..",
            "ফোন সংযোগের জন্য অপেক্ষা করা হচ্ছে..",
            "فون کے کنکشن کا انتظار کیا جا رہا ہے..",
            "正在等待手机连接..")

        Add("Вставить из буфера..",
            "Paste from clipboard..",
            "Вставити з буфера..",
            "Aus Zwischenablage einfügen..",
            "Incolla dagli appunti..",
            "Pegar desde el portapapeles..",
            "Coller depuis le presse-papiers..",
            "Colar da área de transferência..",
            "لصق من الحافظة..",
            "क्लिपबोर्ड से चिपकाएं..",
            "ক্লিপবোর্ড থেকে পেস্ট করুন..",
            "کلپ بورڈ سے چسپاں کریں..",
            "从剪贴板粘贴..")

        Add("Код получен",
            "Code received",
            "Код отримано",
            "Code empfangen",
            "Codice ricevuto",
            "Código recibido",
            "Code reçu",
            "Código recebido",
            "تم استلام الرمز",
            "कोड प्राप्त हुआ",
            "কোড গৃহীত হয়েছে",
            "کوڈ موصول ہو گیا",
            "已接收连接码")

        Add("Не удалось запустить локальный приём",
            "Failed to start local listener",
            "Не вдалося запустити локальний прийом",
            "Lokaler Empfang konnte nicht gestartet werden",
            "Impossibile avviare la ricezione locale",
            "No se pudo iniciar la recepción local",
            "Impossible de démarrer l'écoute locale",
            "Falha ao iniciar a recepção local",
            "تعذر بدء الاستماع المحلي",
            "स्थानीय श्रोता प्रारंभ करने में विफल",
            "স্থানীয় লিসেনার শুরু করতে ব্যর্থ হয়েছে",
            "مقامی وصول شروع کرنے میں ناکام",
            "无法启动本地接收服务")

        ' --- spec 228 outward access, channels and PIN strings ---

        Add("гость",
            "guest", "гість", "Gast", "ospite", "invitado",
            "invité", "convidado", "ضيف", "अतिथि", "অতিথি",
            "مہمان", "访客")

        Add("ссылка с паролем",
            "link with a password", "посилання з паролем", "Link mit Passwort", "collegamento con password", "enlace con contraseña",
            "lien avec mot de passe", "link com senha", "رابط بكلمة مرور", "पासवर्ड वाला लिंक", "পাসওয়ার্ড সহ লিঙ্ক",
            "پاس ورڈ کے ساتھ لنک", "带密码的链接")



        Add("Дать доступ наружу..",
            "Give access outside..", "Дати доступ назовні..", "Zugriff nach außen geben..", "Dai accesso esterno..", "Dar acceso externo..",
            "Donner l'accès extérieur..", "Dar acesso externo..", "منح وصول خارجي..", "बाहरी पहुंच दें..", "বাইরের অ্যাক্সেস দিন..",
            "باہر رسائی دیں..", "提供外部访问..")

        Add("PIN-код изменился",
            "the PIN has changed", "PIN-код змінився", "die PIN wurde geändert", "il PIN è cambiato", "el PIN ha cambiado",
            "le code PIN a changé", "o PIN foi alterado", "تم تغيير رمز PIN", "पिन बदल गया है", "পিন পরিবর্তিত হয়েছে",
            "پن تبدیل ہو گیا ہے", "PIN 码已更改")

        ' --- spec 227 T-4: the landing page a browser shows when a person opens the one-time receive address ---

        Add("Эта страница - адрес однократного приёма кода.",
            "This page is a one-time address for receiving a code.",
            "Ця сторінка - адреса однократного прийому коду.",
            "Diese Seite ist eine einmalige Adresse für den Empfang eines Codes.",
            "Questa pagina è un indirizzo monouso per la ricezione di un codice.",
            "Esta página es una dirección de un solo uso para recibir un código.",
            "Cette page est une adresse à usage unique pour recevoir un code.",
            "Esta página é um endereço de uso único para receber um código.",
            "هذه الصفحة عنوان للاستخدام مرة واحدة لاستلام رمز.",
            "यह पृष्ठ एक कोड प्राप्त करने का एक बार का पता है।",
            "এই পৃষ্ঠাটি একটি কোড গ্রহণের এককালীন ঠিকানা।",
            "یہ صفحہ کوڈ وصول کرنے کا ایک بار استعمال ہونے والا پتہ ہے۔",
            "此页面是接收代码的一次性地址。")

        Add("Отсканируйте QR-код из приложения {0} на компьютере телефоном.",
            "Scan the QR code shown by the {0} program on the computer with your phone.",
            "Відскануйте QR-код із програми {0} на комп'ютері телефоном.",
            "Scannen Sie den QR-Code, den das Programm {0} auf dem Computer zeigt, mit Ihrem Telefon.",
            "Scansiona con il telefono il codice QR mostrato dal programma {0} sul computer.",
            "Escanea con el teléfono el código QR que muestra el programa {0} en el ordenador.",
            "Numérisez avec le téléphone le code QR affiché par le programme {0} sur l'ordinateur.",
            "Digitalize com o telefone o código QR exibido pelo programa {0} no computador.",
            "امسح رمز QR الذي يعرضه برنامج {0} على الكمبيوتر بهاتفك.",
            "कंप्यूटर पर {0} प्रोग्राम द्वारा दिखाए गए QR कोड को अपने फ़ोन से स्कैन करें।",
            "কম্পিউটারে {0} প্রোগ্রামের দেখানো QR কোডটি আপনার ফোন দিয়ে স্ক্যান করুন।",
            "کمپیوٹر پر {0} پروگرام کے دکھائے گئے QR کوڈ کو اپنے فون سے اسکین کریں۔",
            "请用手机扫描电脑上 {0} 程序显示的二维码。")

        ' --- FMSWIN-0393 specs/21 slice 21-A3: texts the resource logic classes return (structure 14.1 N75, N76, N81-N83, N95) ---
        ' The cells of a share or disk of this computer no longer spell the program name; the sentences take it as {0}.

        Add("Общая папка",
            "Shared folder", "Спільна папка",
            "Freigegebener Ordner", "Cartella condivisa",
            "Carpeta compartida", "Dossier partagé", "Pasta compartilhada",
            "مجلد مشترك",
            "साझा फ़ोल्डर", "শেয়ার করা ফোল্ডার", "مشترک فولڈر",
            "共享文件夹")

        Add("Диск",
            "Disk", "Диск",
            "Datenträger", "Disco",
            "Disco", "Disque", "Disco",
            "قرص",
            "डिस्क", "ডিস্ক", "ڈسک",
            "磁盘")

        Add("Этой общей папкой управляет {0}.",
            "This shared folder is managed by {0}.", "Цією спільною папкою керує {0}.",
            "Dieser freigegebene Ordner wird von {0} verwaltet.", "Questa cartella condivisa è gestita da {0}.",
            "Esta carpeta compartida la gestiona {0}.", "Ce dossier partagé est géré par {0}.",
            "Esta pasta compartilhada é gerenciada por {0}.", "هذا المجلد المشترك يُدار بواسطة {0}.",
            "इस साझा फ़ोल्डर को {0} प्रबंधित करता है।", "এই শেয়ার করা ফোল্ডারটি {0} পরিচালনা করে।",
            "یہ مشترک فولڈر {0} کے زیر انتظام ہے۔", "此共享文件夹由 {0} 管理。")

        Add("Нет доступа к папке на этом компьютере - она смонтирована службой. Проверьте общую папку в {0}",
            "No access to the folder on this computer - it is mounted by the service. Check the shared folder in {0}",
            "Немає доступу до папки на цьому комп'ютері - її змонтовано службою. Перевірте спільну папку в {0}",
            "Kein Zugriff auf den Ordner auf diesem Computer - er wird vom Dienst gemountet. Prüfen Sie den freigegebenen Ordner im {0}",
            "Nessun accesso alla cartella su questo computer - è montata dal servizio. Controllare la cartella condivisa in {0}",
            "Sin acceso a la carpeta en este ordenador - está montada por el servicio. Compruebe la carpeta compartida en {0}",
            "Pas d'accès au dossier sur cet ordinateur - il est monté par le service. Vérifiez le dossier partagé dans {0}",
            "Sem acesso à pasta neste computador - ela é montada pelo serviço. Verifique a pasta compartilhada no {0}",
            "لا يمكن الوصول إلى المجلد على هذا الكمبيوتر - فهو مثبت بواسطة الخدمة. تحقق من المجلد المشترك في {0}",
            "इस कंप्यूटर पर फ़ोल्डर तक पहुँच नहीं है - यह सेवा द्वारा माउंट किया गया है। साझा फ़ोल्डर की {0} में जाँच करें",
            "নো অ্যাক্সেস কম্পিউটারের এই ফোল্ডারে - এটি পরিষেবা দ্বারা মাউন্ট করা। শেয়ার করা ফোল্ডারটি {0}-এ দেখুন",
            "اس فولڈر تک رسائی نہیں اس کمپیوٹر پر - یہ سروس نے ماؤنٹ کیا ہے۔ مشترک فولڈر کی {0} میں تصدیق کریں",
            "无法访问此计算机上的该文件夹 - 它由服务挂载。请在 {0} 中检查此共享文件夹")

        Add("Папки нет на диске - проверьте общую папку в {0}",
            "The folder is not on the disk - check the shared folder in {0}",
            "Папки немає на диску - перевірте спільну папку в {0}",
            "Der Ordner ist nicht auf dem Datenträger - prüfen Sie den freigegebenen Ordner im {0}",
            "La cartella non è sul disco - controllare la cartella condivisa in {0}",
            "La carpeta no está en el disco - compruebe la carpeta compartida en {0}",
            "Le dossier n'est pas sur le disque - vérifiez le dossier partagé dans {0}",
            "A pasta não está no disco - verifique a pasta compartilhada no {0}",
            "المجلد غير موجود على القرص - تحقق من المجلد المشترك في {0}",
            "फ़ोल्डर डिस्क पर नहीं है - साझा फ़ोल्डर की {0} में जाँच करें",
            "ফোল্ডারটি ডিস্কে নেই - শেয়ার করা ফোল্ডারটি {0}-এ দেখুন",
            "فولڈر ڈسک پر موجود نہیں - مشترک فولڈر کی {0} میں تصدیق کریں",
            "磁盘上没有该文件夹 - 请在 {0} 中检查此共享文件夹")

        ' --- FMSWIN-1454 / FMSWIN-1509: ask before a large download, and stop one ---
        Add("Файл «{0}» ({1}) на компьютере «{2}» ещё не скачан. Скачать временную копию?",
            "The file «{0}» ({1}) on the computer «{2}» is not downloaded yet. Download a temporary copy?",
            "Файл «{0}» ({1}) на комп'ютері «{2}» ще не завантажено. Завантажити тимчасову копію?",
            "Die Datei «{0}» ({1}) auf dem Computer «{2}» ist noch nicht heruntergeladen. Temporäre Kopie herunterladen?",
            "Il file «{0}» ({1}) sul computer «{2}» non è ancora scaricato. Scaricare una copia temporanea?",
            "El archivo «{0}» ({1}) del equipo «{2}» aún no se ha descargado. ¿Descargar una copia temporal?",
            "Le fichier «{0}» ({1}) sur l'ordinateur «{2}» n'est pas encore téléchargé. Télécharger une copie temporaire ?",
            "O arquivo «{0}» ({1}) no computador «{2}» ainda não foi baixado. Baixar uma cópia temporária?",
            "لم يتم تنزيل الملف «{0}» ({1}) من الكمبيوتر «{2}» بعد. هل تريد تنزيل نسخة مؤقتة؟",
            "कंप्यूटर «{2}» की फ़ाइल «{0}» ({1}) अभी डाउनलोड नहीं हुई है। अस्थायी प्रति डाउनलोड करें?",
            "কম্পিউটার «{2}»-এর ফাইল «{0}» ({1}) এখনও ডাউনলোড হয়নি। অস্থায়ী কপি ডাউনলোড করবেন?",
            "کمپیوٹر «{2}» کی فائل «{0}» ({1}) ابھی ڈاؤن لوڈ نہیں ہوئی۔ عارضی کاپی ڈاؤن لوڈ کریں؟",
            "计算机「{2}」上的文件「{0}」({1}) 尚未下载。要下载临时副本吗？")

        Add("Файл «{0}» ({1}) ещё не скачан. Скачать временную копию?",
            "The file «{0}» ({1}) is not downloaded yet. Download a temporary copy?",
            "Файл «{0}» ({1}) ще не завантажено. Завантажити тимчасову копію?",
            "Die Datei «{0}» ({1}) ist noch nicht heruntergeladen. Temporäre Kopie herunterladen?",
            "Il file «{0}» ({1}) non è ancora scaricato. Scaricare una copia temporanea?",
            "El archivo «{0}» ({1}) aún no se ha descargado. ¿Descargar una copia temporal?",
            "Le fichier «{0}» ({1}) n'est pas encore téléchargé. Télécharger une copie temporaire ?",
            "O arquivo «{0}» ({1}) ainda não foi baixado. Baixar uma cópia temporária?",
            "لم يتم تنزيل الملف «{0}» ({1}) بعد. هل تريد تنزيل نسخة مؤقتة؟",
            "फ़ाइल «{0}» ({1}) अभी डाउनलोड नहीं हुई है। अस्थायी प्रति डाउनलोड करें?",
            "ফাইল «{0}» ({1}) এখনও ডাউনলোড হয়নি। অস্থায়ী কপি ডাউনলোড করবেন?",
            "فائل «{0}» ({1}) ابھی ڈاؤن لوڈ نہیں ہوئی۔ عارضی کاپی ڈاؤن لوڈ کریں؟",
            "文件「{0}」({1}) 尚未下载。要下载临时副本吗？")

        Add("На диске свободно {0}. Копия временная - она удалится автоматически при выходе из папки или закрытии программы.",
            "Free disk space: {0}. The copy is temporary - it is removed automatically when you leave the folder or close the program.",
            "На диску вільно {0}. Копія тимчасова - вона видалиться автоматично після виходу з папки або закриття програми.",
            "Freier Speicherplatz: {0}. Die Kopie ist temporär - sie wird beim Verlassen des Ordners oder Schließen des Programms automatisch entfernt.",
            "Spazio libero su disco: {0}. La copia è temporanea - viene rimossa automaticamente quando esci dalla cartella o chiudi il programma.",
            "Espacio libre en disco: {0}. La copia es temporal - se elimina automáticamente al salir de la carpeta o cerrar el programa.",
            "Espace disque disponible : {0}. La copie est temporaire - elle est supprimée automatiquement lorsque vous quittez le dossier ou fermez le programme.",
            "Espaço livre em disco: {0}. A cópia é temporária - ela é removida automaticamente ao sair da pasta ou fechar o programa.",
            "المساحة الحرة على القرص: {0}. النسخة مؤقتة - تُحذف تلقائيًا عند مغادرة المجلد أو إغلاق البرنامج.",
            "डिस्क पर खाली स्थान: {0}। यह प्रति अस्थायी है - फ़ोल्डर छोड़ने या प्रोग्राम बंद करने पर अपने आप हट जाती है।",
            "ডিস্কে খালি জায়গা: {0}। কপিটি অস্থায়ী - ফোল্ডার ছেড়ে গেলে বা প্রোগ্রাম বন্ধ করলে এটি স্বয়ংক্রিয়ভাবে মুছে যাবে।",
            "ڈسک پر خالی جگہ: {0}۔ یہ کاپی عارضی ہے - فولڈر چھوڑنے یا پروگرام بند کرنے پر خودکار طور پر حذف ہو جاتی ہے۔",
            "磁盘可用空间：{0}。此副本为临时文件 - 离开文件夹或关闭程序时会自动删除。")

        Add("Копия временная - она удалится автоматически при выходе из папки или закрытии программы.",
            "The copy is temporary - it is removed automatically when you leave the folder or close the program.",
            "Копія тимчасова - вона видалиться автоматично після виходу з папки або закриття програми.",
            "Die Kopie ist temporär - sie wird beim Verlassen des Ordners oder Schließen des Programms automatisch entfernt.",
            "La copia è temporanea - viene rimossa automaticamente quando esci dalla cartella o chiudi il programma.",
            "La copia es temporal - se elimina automáticamente al salir de la carpeta o cerrar el programa.",
            "La copie est temporaire - elle est supprimée automatiquement lorsque vous quittez le dossier ou fermez le programme.",
            "A cópia é temporária - ela é removida automaticamente ao sair da pasta ou fechar o programa.",
            "النسخة مؤقتة - تُحذف تلقائيًا عند مغادرة المجلد أو إغلاق البرنامج.",
            "यह प्रति अस्थायी है - फ़ोल्डर छोड़ने या प्रोग्राम बंद करने पर अपने आप हट जाती है।",
            "কপিটি অস্থায়ী - ফোল্ডার ছেড়ে গেলে বা প্রোগ্রাম বন্ধ করলে এটি স্বয়ংক্রিয়ভাবে মুছে যাবে।",
            "یہ کاپی عارضی ہے - فولڈر چھوڑنے یا پروگرام بند کرنے پر خودکار طور پر حذف ہو جاتی ہے۔",
            "此副本为临时文件 - 离开文件夹或关闭程序时会自动删除。")

        Add("Больше не спрашивать для больших удалённых файлов",
            "Do not ask again for large remote files",
            "Більше не запитувати для великих віддалених файлів",
            "Bei großen entfernten Dateien nicht mehr fragen",
            "Non chiedere più per i file remoti di grandi dimensioni",
            "No volver a preguntar para archivos remotos grandes",
            "Ne plus demander pour les gros fichiers distants",
            "Não perguntar novamente para arquivos remotos grandes",
            "عدم السؤال مرة أخرى للملفات البعيدة الكبيرة",
            "बड़ी दूरस्थ फ़ाइलों के लिए फिर से न पूछें",
            "বড় দূরবর্তী ফাইলের জন্য আর জিজ্ঞাসা করবেন না",
            "بڑی ریموٹ فائلوں کے لیے دوبارہ نہ پوچھیں",
            "对于大型远程文件不再询问")

        Add("Спрашивать перед загрузкой больших удалённых файлов",
            "Ask before downloading large remote files",
            "Запитувати перед завантаженням великих віддалених файлів",
            "Vor dem Herunterladen großer entfernter Dateien fragen",
            "Chiedi prima di scaricare file remoti di grandi dimensioni",
            "Preguntar antes de descargar archivos remotos grandes",
            "Demander avant de télécharger de gros fichiers distants",
            "Perguntar antes de baixar arquivos remotos grandes",
            "السؤال قبل تنزيل الملفات البعيدة الكبيرة",
            "बड़ी दूरस्थ फ़ाइलें डाउनलोड करने से पहले पूछें",
            "বড় দূরবর্তী ফাইল ডাউনলোড করার আগে জিজ্ঞাসা করুন",
            "بڑی ریموٹ فائلیں ڈاؤن لوڈ کرنے سے پہلے پوچھیں",
            "下载大型远程文件前询问")

        Add("Показывать подтверждение со свободным местом на диске перед временной загрузкой большого файла с другого компьютера.",
            "Show a confirmation with free disk space before downloading a temporary copy of a large file from another computer.",
            "Показувати підтвердження з вільним місцем на диску перед тимчасовим завантаженням великого файлу з іншого комп'ютера.",
            "Vor dem temporären Herunterladen einer großen Datei von einem anderen Computer eine Bestätigung mit dem freien Speicherplatz anzeigen.",
            "Mostra una conferma con lo spazio libero su disco prima di scaricare una copia temporanea di un file grande da un altro computer.",
            "Mostrar una confirmación con el espacio libre en disco antes de descargar una copia temporal de un archivo grande desde otro equipo.",
            "Afficher une confirmation indiquant l'espace disque disponible avant de télécharger une copie temporaire d'un gros fichier depuis un autre ordinateur.",
            "Mostrar uma confirmação com o espaço livre em disco antes de baixar uma cópia temporária de um arquivo grande de outro computador.",
            "عرض تأكيد يبيّن المساحة الحرة على القرص قبل تنزيل نسخة مؤقتة لملف كبير من كمبيوتر آخر.",
            "किसी अन्य कंप्यूटर से बड़ी फ़ाइल की अस्थायी प्रति डाउनलोड करने से पहले डिस्क पर खाली स्थान के साथ पुष्टि दिखाएँ।",
            "অন্য কম্পিউটার থেকে বড় ফাইলের অস্থায়ী কপি ডাউনলোড করার আগে ডিস্কে খালি জায়গাসহ নিশ্চিতকরণ দেখান।",
            "کسی دوسرے کمپیوٹر سے بڑی فائل کی عارضی کاپی ڈاؤن لوڈ کرنے سے پہلے ڈسک پر خالی جگہ کے ساتھ تصدیق دکھائیں۔",
            "从另一台计算机下载大型文件的临时副本前，显示包含磁盘可用空间的确认提示。")

        Add("Загрузка отменена",
            "Download cancelled", "Завантаження скасовано", "Herunterladen abgebrochen", "Download annullato",
            "Descarga cancelada", "Téléchargement annulé", "Download cancelado", "تم إلغاء التنزيل",
            "डाउनलोड रद्द किया गया", "ডাউনলোড বাতিল হয়েছে", "ڈاؤن لوڈ منسوخ ہو گیا", "下载已取消")

        Add("Esc - отмена",
            "Esc - cancel", "Esc - скасувати", "Esc - abbrechen", "Esc - annulla",
            "Esc - cancelar", "Échap - annuler", "Esc - cancelar", "Esc - إلغاء",
            "Esc - रद्द करें", "Esc - বাতিল", "Esc - منسوخ کریں", "Esc - 取消")

        Add("Пароль не введён.",
            "No password entered.", "Пароль не введено.",
            "Kein Passwort eingegeben.", "Nessuna password inserita.",
            "No se ha introducido la contraseña.", "Aucun mot de passe saisi.", "Senha não informada.",
            "لم تُدخل كلمة المرور.",
            "पासवर्ड दर्ज नहीं किया गया।", "পাসওয়ার্ড দেওয়া হয়নি।", "پاس ورڈ درج نہیں کیا گیا۔",
            "未输入密码。")

        ' --- FMSWIN-0479 (21-G1, 21-G2, 21-H): Resources page, pending draft and Resource editor ---
        Add("Здесь пока нет ресурсов.",
            "No resources yet.", "Тут поки немає ресурсів.",
            "Hier gibt es noch keine Ressourcen.", "Non ci sono ancora risorse.",
            "Todavía no hay recursos aquí.", "Aucune ressource pour l'instant.", "Ainda não há recursos aqui.",
            "لا توجد موارد هنا بعد.",
            "यहाँ अभी कोई संसाधन नहीं है।", "এখানে এখনও কোনো রিসোর্স নেই।", "یہاں ابھی کوئی وسیلہ نہیں ہے۔",
            "这里还没有资源。")

        Add("Добавьте сервер вручную или импортируйте файл настроек из {0} (.fmscfg).",
            "Add a server manually or import a settings file from {0} (.fmscfg).", "Додайте сервер вручну або імпортуйте файл налаштувань із {0} (.fmscfg).",
            "Fügen Sie einen Server manuell hinzu oder importieren Sie eine Einstellungsdatei aus {0} (.fmscfg).", "Aggiungi un server manualmente o importa un file di impostazioni da {0} (.fmscfg).",
            "Añada un servidor manualmente o importe un archivo de configuración desde {0} (.fmscfg).", "Ajoutez un serveur manuellement ou importez un fichier de paramètres depuis {0} (.fmscfg).", "Adicione um servidor manualmente ou importe um arquivo de configurações do {0} (.fmscfg).",
            "أضف خادماً يدوياً أو استورد ملف إعدادات من {0} (.fmscfg).",
            "सर्वर हाथ से जोड़ें या {0} से सेटिंग फ़ाइल (.fmscfg) आयात करें।", "হাতে সার্ভার যোগ করুন বা {0} থেকে সেটিংস ফাইল (.fmscfg) আমদানি করুন।", "سرور ہاتھ سے شامل کریں یا {0} سے ترتیبات کی فائل (.fmscfg) درآمد کریں۔",
            "请手动添加服务器，或从 {0} 导入设置文件 (.fmscfg)。")

        Add("Добавьте сервер вручную или импортируйте файл настроек (.fmscfg).",
            "Add a server manually or import a settings file (.fmscfg).", "Додайте сервер вручну або імпортуйте файл налаштувань (.fmscfg).",
            "Fügen Sie einen Server manuell hinzu oder importieren Sie eine Einstellungsdatei (.fmscfg).", "Aggiungi un server manualmente o importa un file di impostazioni (.fmscfg).",
            "Añada un servidor manualmente o importe un archivo de configuración (.fmscfg).", "Ajoutez un serveur manuellement ou importez un fichier de paramètres (.fmscfg).", "Adicione um servidor manualmente ou importe um arquivo de configurações (.fmscfg).",
            "أضف خادماً يدوياً أو استورد ملف إعدادات (.fmscfg).",
            "सर्वर हाथ से जोड़ें या सेटिंग फ़ाइल (.fmscfg) आयात करें।", "হাতে সার্ভার যোগ করুন বা সেটিংস ফাইল (.fmscfg) আমদানি করুন।", "سرور ہاتھ سے شامل کریں یا ترتیبات کی فائل (.fmscfg) درآمد کریں۔",
            "请手动添加服务器，或导入设置文件 (.fmscfg)。")

        Add("Общий доступ с этого компьютера",
            "Sharing from this computer", "Спільний доступ із цього комп'ютера",
            "Freigabe von diesem Computer", "Condivisione da questo computer",
            "Compartición desde este equipo", "Partage depuis cet ordinateur", "Compartilhamento deste computador",
            "المشاركة من هذا الكمبيوتر",
            "इस कंप्यूटर से साझाकरण", "এই কম্পিউটার থেকে শেয়ারিং", "اس کمپیوٹر سے اشتراک",
            "从此计算机共享")

        Add("Общие папки этого компьютера показаны в списке ниже; изменять и удалять их можно в {0}.",
            "This computer's shared folders appear in the list below; change or remove them in {0}.", "Спільні папки цього комп'ютера показані у списку нижче; змінювати й видаляти їх можна в {0}.",
            "Die freigegebenen Ordner dieses Computers stehen in der Liste unten; ändern und entfernen können Sie sie in {0}.", "Le cartelle condivise di questo computer compaiono nell'elenco sotto; puoi modificarle o rimuoverle in {0}.",
            "Las carpetas compartidas de este equipo aparecen en la lista siguiente; puede cambiarlas o quitarlas en {0}.", "Les dossiers partagés de cet ordinateur apparaissent ci-dessous ; vous pouvez les modifier ou les supprimer dans {0}.", "As pastas compartilhadas deste computador aparecem na lista abaixo; altere ou remova no {0}.",
            "تظهر المجلدات المشتركة لهذا الكمبيوتر في القائمة أدناه؛ يمكنك تعديلها أو حذفها في {0}.",
            "इस कंप्यूटर के साझा फ़ोल्डर नीचे सूची में दिखाए गए हैं; उन्हें {0} में बदल या हटा सकते हैं।", "এই কম্পিউটারের শেয়ার করা ফোল্ডারগুলো নিচের তালিকায় দেখানো হয়েছে; {0}-এ পরিবর্তন বা মুছে ফেলা যাবে।", "اس کمپیوٹر کے مشترک فولڈر نیچے فہرست میں دکھائے گئے ہیں؛ آپ انہیں {0} میں بدل یا حذف کر سکتے ہیں۔",
            "此计算机的共享文件夹显示在下方列表中；可在 {0} 中修改或删除。")

        Add("С этого компьютера ничего не открыто.",
            "Nothing is shared from this computer.", "З цього комп'ютера нічого не відкрито.",
            "Von diesem Computer ist nichts freigegeben.", "Nulla è condiviso da questo computer.",
            "No hay nada compartido desde este equipo.", "Rien n'est partagé depuis cet ordinateur.", "Nada está compartilhado deste computador.",
            "لا يوجد شيء مشترك من هذا الكمبيوتر.",
            "इस कंप्यूटर से कुछ भी साझा नहीं किया गया है।", "এই কম্পিউটার থেকে কিছুই শেয়ার করা হয়নি।", "اس کمپیوٹر سے کچھ بھی مشترک نہیں ہے۔",
            "此计算机尚未共享任何文件夹。")

        Add("Открыто с этого компьютера: {0}.",
            "Shared from this computer: {0}.", "Відкрито з цього комп'ютера: {0}.",
            "Von diesem Computer freigegeben: {0}.", "Condiviso da questo computer: {0}.",
            "Compartido desde este equipo: {0}.", "Partagé depuis cet ordinateur : {0}.", "Compartilhado deste computador: {0}.",
            "المشترك من هذا الكمبيوتر: {0}.",
            "इस कंप्यूटर से साझा: {0}।", "এই কম্পিউটার থেকে শেয়ার করা: {0}।", "اس کمپیوٹر سے مشترک: {0}۔",
            "此计算机已共享：{0}。")

        Add("Установлены операции по расписанию; общий доступ не установлен.",
            "Scheduled operations are installed; folder sharing is not installed.", "Установлено операції за розкладом; спільний доступ не встановлено.",
            "Geplante Vorgänge sind installiert; Ordnerfreigabe ist nicht installiert.", "Le operazioni pianificate sono installate; la condivisione cartelle non è installata.",
            "Las operaciones programadas están instaladas; la compartición de carpetas no está instalada.", "Les opérations planifiées sont installées ; le partage de dossiers ne l'est pas.", "As operações agendadas estão instaladas; o compartilhamento de pastas não está instalado.",
            "العمليات المجدولة مثبّتة؛ مشاركة المجلدات غير مثبّتة.",
            "निर्धारित कार्य इंस्टॉल हैं; फ़ोल्डर साझाकरण इंस्टॉल नहीं है।", "নির্ধারিত কাজ ইনস্টল আছে; ফোল্ডার শেয়ারিং ইনস্টল নেই।", "شیڈول آپریشنز انسٹال ہیں؛ فولڈر اشتراک انسٹال نہیں ہے۔",
            "已安装计划操作；未安装文件夹共享。")

        Add("У этого ресурса нет адреса сервера.",
            "This resource has no server address.", "У цього ресурсу немає адреси сервера.",
            "Diese Ressource hat keine Serveradresse.", "Questa risorsa non ha un indirizzo server.",
            "Este recurso no tiene dirección de servidor.", "Cette ressource n'a pas d'adresse de serveur.", "Este recurso não tem endereço de servidor.",
            "لا يملك هذا المورد عنوان خادم.",
            "इस संसाधन का कोई सर्वर पता नहीं है।", "এই রিসোর্সের কোনো সার্ভার ঠিকানা নেই।", "اس وسیلے کا کوئی سرور پتہ نہیں ہے۔",
            "此资源没有服务器地址。")

        Add("Новый ресурс из адреса",
            "New resource from address", "Новий ресурс із адреси",
            "Neue Ressource aus Adresse", "Nuova risorsa da indirizzo",
            "Nuevo recurso desde dirección", "Nouvelle ressource depuis l'adresse", "Novo recurso do endereço",
            "مورد جديد من العنوان",
            "पते से नया संसाधन", "ঠিকানা থেকে নতুন রিসোর্স", "پتے سے نیا وسیلہ",
            "从地址新建资源")

        Add("Адрес из строки пути не сохранён",
            "The address from the path bar is not saved", "Адресу з рядка шляху не збережено",
            "Die Adresse aus der Pfadzeile ist nicht gespeichert", "L'indirizzo dalla barra del percorso non è salvato",
            "La dirección de la barra de ruta no está guardada", "L'adresse de la barre de chemin n'est pas enregistrée", "O endereço da barra de caminho não foi salvo",
            "العنوان من شريط المسار غير محفوظ",
            "पथ पट्टी का पता सहेजा नहीं गया है", "পাথ বারের ঠিকানা সংরক্ষিত নয়", "پاتھ بار کا پتہ محفوظ نہیں ہے",
            "路径栏中的地址尚未保存")

        Add("Сохраните его как ресурс, чтобы открывать без повторного ввода.",
            "Save it as a resource to open it without typing it again.", "Збережіть її як ресурс, щоб відкривати без повторного введення.",
            "Speichern Sie sie als Ressource, um sie ohne erneute Eingabe zu öffnen.", "Salvalo come risorsa per aprirlo senza digitarlo di nuovo.",
            "Guárdela como recurso para abrirla sin escribirla de nuevo.", "Enregistrez-la comme ressource pour l'ouvrir sans la ressaisir.", "Salve-o como recurso para abrir sem digitar novamente.",
            "احفظه كمورد لفتحه دون إعادة إدخاله.",
            "इसे संसाधन के रूप में सहेजें ताकि दोबारा टाइप किए बिना खोल सकें।", "আবার টাইপ না করেই খুলতে এটি রিসোর্স হিসেবে সংরক্ষণ করুন।", "دوبارہ ٹائپ کیے بغیر کھولنے کے لیے اسے وسیلے کے طور پر محفوظ کریں۔",
            "将其保存为资源，以后无需重复输入即可打开。")

        Add("Тип сохранённого ресурса не меняется: пароль и ключ сервера принадлежат одному типу.",
            "A saved resource's type cannot be changed: its password and server key belong to one type.", "Тип збереженого ресурсу не змінюється: пароль і ключ сервера належать одному типу.",
            "Der Typ einer gespeicherten Ressource lässt sich nicht ändern: Kennwort und Serverschlüssel gehören zu einem Typ.", "Il tipo di una risorsa salvata non cambia: password e chiave del server appartengono a un solo tipo.",
            "El tipo de un recurso guardado no cambia: la contraseña y la clave del servidor pertenecen a un solo tipo.", "Le type d'une ressource enregistrée ne change pas : le mot de passe et la clé du serveur appartiennent à un même type.", "O tipo de um recurso salvo não muda: a senha e a chave do servidor pertencem a um único tipo.",
            "لا يتغير نوع المورد المحفوظ: فكلمة المرور ومفتاح الخادم ينتميان إلى نوع واحد.",
            "सहेजे गए संसाधन का प्रकार नहीं बदला जा सकता: पासवर्ड और सर्वर कुंजी एक ही प्रकार की होती हैं।", "সংরক্ষিত রিসোর্সের ধরন পরিবর্তন করা যায় না: পাসওয়ার্ড ও সার্ভার কী একই ধরনের।", "محفوظ وسیلے کی قسم تبدیل نہیں کی جا سکتی: پاس ورڈ اور سرور کی کلید ایک ہی قسم کی ہوتی ہیں۔",
            "已保存资源的类型无法更改：密码和服务器密钥仅属于同一类型。")

        Add("Ключ сервера",
            "Server key", "Ключ сервера", "Serverschlüssel", "Chiave del server",
            "Clave del servidor", "Clé du serveur", "Chave do servidor", "مفتاح الخادم",
            "सर्वर कुंजी", "সার্ভার কী", "سرور کی کلید", "服务器密钥")

        Add("Пароль",
            "Password", "Пароль", "Passwort", "Password",
            "Contraseña", "Mot de passe", "Senha", "كلمة المرور",
            "पासवर्ड", "পাসওয়ার্ড", "پاس ورڈ", "密码")

        Add("Если пусто, в списке стоит адрес.",
            "If left empty, the address is shown in the list.", "Якщо порожньо, у списку стоїть адреса.",
            "Wenn leer, steht die Adresse in der Liste.", "Se lasciato vuoto, nell'elenco compare l'indirizzo.",
            "Si se deja vacío, en la lista aparece la dirección.", "Si vide, l'adresse apparaît dans la liste.", "Se ficar vazio, o endereço aparece na lista.",
            "إذا تُرك فارغاً يظهر العنوان في القائمة.",
            "खाली छोड़ने पर सूची में पता दिखता है।", "খালি রাখলে তালিকায় ঠিকানা দেখাবে।", "خالی چھوڑنے پر فہرست میں پتہ نظر آتا ہے۔",
            "若留空，列表中将显示地址。")

        Add("Сетевая папка",
            "Network folder", "Мережева папка", "Netzwerkordner", "Cartella di rete",
            "Carpeta de red", "Dossier réseau", "Pasta de rede", "مجلد شبكة",
            "नेटवर्क फ़ोल्डर", "নেটওয়ার্ক ফোল্ডার", "نیٹ ورک فولڈر", "网络文件夹")

        Add("Порт",
            "Port", "Порт", "Port", "Porta",
            "Puerto", "Port", "Porta", "المنفذ",
            "पोर्ट", "পোর্ট", "پورٹ", "端口")

        Add("Пользователь",
            "User", "Користувач", "Benutzer", "Utente",
            "Usuario", "Utilisateur", "Usuário", "المستخدم",
            "उपयोगकर्ता", "ব্যবহারকারী", "صارف", "用户")

        Add("Папка на сервере",
            "Folder on the server", "Папка на сервері", "Ordner auf dem Server", "Cartella sul server",
            "Carpeta en el servidor", "Dossier sur le serveur", "Pasta no servidor", "المجلد على الخادم",
            "सर्वर पर फ़ोल्डर", "সার্ভারে ফোল্ডার", "سرور پر فولڈر", "服务器上的文件夹")

        Add("Сначала заполните адрес.",
            "Fill in the address first.", "Спочатку заповніть адресу.",
            "Geben Sie zuerst die Adresse ein.", "Inserisci prima l'indirizzo.",
            "Complete primero la dirección.", "Renseignez d'abord l'adresse.", "Preencha o endereço primeiro.",
            "أدخل العنوان أولاً.",
            "पहले पता भरें।", "প্রথমে ঠিকানা লিখুন।", "پہلے پتہ بھریں۔",
            "请先填写地址。")

        Add("Папки других компьютеров",
            "Folders on other computers", "Папки інших комп'ютерів",
            "Ordner anderer Computer", "Cartelle di altri computer",
            "Carpetas de otros equipos", "Dossiers d'autres ordinateurs",
            "Pastas de outros computadores", "مجلدات أجهزة كمبيوتر أخرى",
            "दूसरे कंप्यूटरों के फ़ोल्डर", "অন্য কম্পিউটারের ফোল্ডার",
            "دوسرے کمپیوٹرز کے فولڈر", "其他电脑上的文件夹")

        Add("Отозвать",
            "Revoke", "Відкликати",
            "Widerrufen", "Revoca",
            "Revocar", "Révoquer",
            "Revogar", "سحب",
            "वापस लें", "প্রত্যাহার করুন",
            "واپس لیں", "撤销")

        Add("Отозвать устройство",
            "Revoke the device", "Відкликати пристрій",
            "Gerät widerrufen", "Revoca il dispositivo",
            "Revocar el dispositivo", "Révoquer l'appareil",
            "Revogar o dispositivo", "إلغاء الجهاز",
            "डिवाइस रद्द करें", "ডিভাইস বাতিল করুন",
            "آلہ منسوخ کریں", "撤销设备")

        Add("Отозвать устройство «{0}»? Оно потеряет доступ к учётной записи, а его ресурсы исчезнут из списка.",
            "Revoke the device «{0}»? It will lose access to the account and its resources will leave the list.",
            "Відкликати пристрій «{0}»? Він втратить доступ до облікового запису, а його ресурси зникнуть зі списку.",
            "Gerät «{0}» widerrufen? Es verliert den Zugriff auf das Konto, und seine Ressourcen verschwinden aus der Liste.",
            "Revocare il dispositivo «{0}»? Perderà l'accesso all'account e le sue risorse spariranno dall'elenco.",
            "¿Revocar el dispositivo «{0}»? Perderá el acceso a la cuenta y sus recursos desaparecerán de la lista.",
            "Révoquer l'appareil « {0} » ? Il perdra l'accès au compte et ses ressources disparaîtront de la liste.",
            "Revogar o dispositivo «{0}»? Perderá o acesso à conta e seus recursos desaparecerão da lista.",
            "هل تريد إلغاء الجهاز «{0}»؟ سيفقد الوصول إلى الحساب وستختفي موارده من القائمة.",
            "डिवाइस «{0}» को रद्द करें? उसकी खाते तक पहुँच चली जाएगी और उसके संसाधन सूची से हट जाएँगे।",
            "ডিভাইস «{0}» বাতিল করবেন? এটি অ্যাকাউন্টে প্রবেশাধিকার হারাবে এবং এর রিসোর্স তালিকা থেকে সরে যাবে।",
            "آلہ «{0}» منسوخ کریں؟ وہ اکاؤنٹ تک رسائی کھو دے گا اور اس کے وسائل فہرست سے ہٹ جائیں گے۔",
            "撤销设备「{0}」？它将失去账户访问权限，其资源会从列表中消失。")

        Add("Удалённый файл не скачан на диск - нельзя открыть во внешнем плеере",
            "Remote file is not downloaded to disk - cannot open in external player",
            "Віддалений файл не завантажено на диск - не можна відкрити у зовнішньому плеєрі",
            "Entfernte Datei ist nicht auf die Festplatte heruntergeladen - kann nicht im externen Player geöffnet werden",
            "Il file remoto non è scaricato su disco - impossibile aprire nel lettore esterno",
            "El archivo remoto no está descargado en el disco - no se puede abrir en el reproductor externo",
            "Le fichier distant n'est pas téléchargé sur le disque - impossible de l'ouvrir dans le lecteur externe",
            "O arquivo remoto não foi baixado para o disco - não é possível abrir no reprodutor externo",
            "الملف البعيد غير منزّل على القرص - لا يمكن فتحه في مشغّل خارجي",
            "दूरस्थ फ़ाइल डिस्क पर डाउनलोड नहीं की गई है - बाहरी प्लेयर में नहीं खोली जा सकती",
            "দূরবর্তী ফাইলটি ডিস্কে ডাউনলোড করা হয়নি - বাহ্যিক প্লেয়ারে খোলা যাবে না",
            "ریموٹ فائل ڈسک پر ڈاؤن لوڈ نہیں ہوئی ہے - بیرونی پلیئر میں نہیں کھولی جا سکتی",
            "远程文件尚未下载到磁盘 - 无法在外部播放器中打开")
    End Sub

End Class
