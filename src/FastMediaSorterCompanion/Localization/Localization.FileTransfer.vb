Option Strict On
' Columns: Russian key, en, uk, de, it, es, fr, pt, ar, hi, bn, ur, zh.
Partial Public NotInheritable Class Localization
    ' FMSWIN-0801: tray notification and `file send` / `file queue` / `file cancel` CLI text across all 13 UI languages.
    Private Shared Sub AddFileTransferStrings()
        Add("Другое устройство",
            "Other device", "Інший пристрій", "Anderes Gerät", "Altro dispositivo",
            "Otro dispositivo", "Autre appareil", "Outro dispositivo", "جهاز آخر",
            "अन्य डिवाइस", "অন্য ডিভাইস", "دوسرا آلہ", "另一台设备")
        Add("Получен файл с устройства {0}: {1}",
            "Received file from {0}: {1}", "Отримано файл із пристрою {0}: {1}", "Datei von {0} erhalten: {1}", "File ricevuto da {0}: {1}",
            "Archivo recibido de {0}: {1}", "Fichier reçu de {0} : {1}", "Arquivo recebido de {0}: {1}", "تم استلام ملف من {0}: {1}",
            "{0} से फ़ाइल प्राप्त हुई: {1}", "{0} থেকে ফাইল পাওয়া গেছে: {1}", "{0} سے فائل موصول ہوئی: {1}", "已收到来自 {0} 的文件：{1}")
        Add("Получено файлов с устройства {0}: {1}",
            "Received {1} files from {0}", "Отримано файлів із пристрою {0}: {1}", "{1} Dateien von {0} erhalten", "Ricevuti {1} file da {0}",
            "Recibidos {1} archivos de {0}", "{1} fichiers reçus de {0}", "Recebidos {1} arquivos de {0}", "تم استلام {1} ملفات من {0}",
            "{0} से {1} फ़ाइलें प्राप्त हुईं", "{0} থেকে {1}টি ফাইল পাওয়া গেছে", "{0} سے {1} فائلیں موصول ہوئیں", "已收到来自 {0} 的 {1} 个文件")
        Add("Поток управления с сервером не подключён.",
            "The control stream to the exchange server is not connected.", "Потік керування із сервером обміну не підключено.",
            "Der Steuerungsstream zum Austauschserver ist nicht verbunden.", "Il flusso di controllo con il server di scambio non è connesso.",
            "El flujo de control con el servidor de intercambio no está conectado.", "Le flux de contrôle vers le serveur d'échange n'est pas connecté.",
            "O fluxo de controle com o servidor de troca não está conectado.", "تيار التحكم مع خادم التبادل غير متصل.",
            "एक्सचेंज सर्वर से नियंत्रण स्ट्रीम कनेक्ट नहीं है।", "এক্সচেঞ্জ সার্ভারের কন্ট্রোল স্ট্রিম সংযুক্ত নয়।",
            "ایکسچینج سرور کے ساتھ کنٹرول اسٹریم منسلک نہیں ہے۔", "尚未连接到交换服务器控制流。")
        Add("Передача файлов отключена на этом сервере обмена.",
            "Targeted file transfers are not supported by this exchange server.", "Цільове передавання файлів не підтримується цим сервером обміну.",
            "Gezielte Dateiübertragungen werden von diesem Austauschserver nicht unterstützt.", "Il trasferimento mirato di file non è supportato da questo server di scambio.",
            "Las transferencias de archivos dirigidas no son compatibles con este servidor de intercambio.", "Les transferts de fichiers ciblés ne sont pas pris en charge par ce serveur d'échange.",
            "As transferências de arquivos direcionadas não são compatíveis com este servidor de troca.", "عمليات نقل الملفات الموجهة غير مدعومة على خادم التبادل هذا.",
            "यह एक्सचेंज सर्वर लक्षित फ़ाइल ट्रांसफ़र का समर्थन नहीं करता है।", "এই এক্সচেঞ্জ সার্ভার লক্ষ্যভিত্তিক ফাইল স্থানান্তর সমর্থন করে না।",
            "یہ ایکسچینج سرور ہدفی فائل منتقلی کی حمایت نہیں کرتا۔", "此交换服务器不支持定向文件传输。")
        Add("Устройство не найдено: {0}",
            "Device not found: {0}", "Пристрій не знайдено: {0}", "Gerät nicht gefunden: {0}", "Dispositivo non trovato: {0}",
            "Dispositivo no encontrado: {0}", "Appareil introuvable : {0}", "Dispositivo não encontrado: {0}", "لم يتم العثور على الجهاز: {0}",
            "डिवाइस नहीं मिला: {0}", "ডিভাইস পাওয়া যায়নি: {0}", "آلہ نہیں ملا: {0}", "未找到设备：{0}")
        Add("Найдено несколько устройств по запросу {0}: {1}",
            "Multiple devices match {0}: {1}", "Запиту {0} відповідають кілька пристроїв: {1}", "Mehrere Geräte passen zu {0}: {1}",
            "Più dispositivi corrispondono a {0}: {1}", "Varios dispositivos coinciden con {0}: {1}", "Plusieurs appareils correspondent à {0} : {1}",
            "Vários dispositivos correspondem a {0}: {1}", "تطابق عدة أجهزة الاستعلام {0}: {1}",
            "{0} से कई डिवाइस मेल खाते हैं: {1}", "{0}-এর সাথে একাধিক ডিভাইস মিলেছে: {1}", "{0} سے کئی آلات مماثل ہیں: {1}", "有多个设备匹配 {0}：{1}")
        Add("Файлы загружены на сервер и ждут получателя: {0}",
            "Files uploaded to the server and queued for delivery: {0}", "Файли завантажено на сервер і поставлено в чергу доставки: {0}",
            "Dateien wurden auf den Server hochgeladen und zur Zustellung eingereiht: {0}", "File caricati sul server e in coda per la consegna: {0}",
            "Archivos subidos al servidor y en cola para entrega: {0}", "Fichiers envoyés au serveur et mis en file d'attente : {0}",
            "Arquivos enviados ao servidor e na fila para entrega: {0}", "تم رفع الملفات إلى الخادم ووضعها في قائمة انتظار التسليم: {0}",
            "फ़ाइलें सर्वर पर अपलोड हो गई हैं और डिलीवरी की प्रतीक्षा में हैं: {0}", "ফাইলগুলো সার্ভারে আপলোড হয়েছে এবং ডেলিভারির অপেক্ষায় আছে: {0}",
            "فائلیں سرور پر اپ لوڈ ہو گئی ہیں اور ترسیل کی قطار میں ہیں: {0}", "文件已上传到服务器并等待送达：{0}")
        Add("Файлы доставлены устройству {0}: {1}",
            "Files delivered to {0}: {1}", "Файли доставлено пристрою {0}: {1}", "Dateien an {0} zugestellt: {1}",
            "File consegnati a {0}: {1}", "Archivos entregados a {0}: {1}", "Fichiers remis à {0} : {1}",
            "Arquivos entregues a {0}: {1}", "تم تسليم الملفات إلى {0}: {1}",
            "{0} को फ़ाइलें डिलीवर हो गईं: {1}", "{0}-এ ফাইল পৌঁছে দেওয়া হয়েছে: {1}", "{0} کو فائلیں پہنچا دی گئیں: {1}", "文件已送达 {0}：{1}")
        Add("Передача отменена: {0}",
            "Transfer cancelled: {0}", "Передавання скасовано: {0}", "Übertragung abgebrochen: {0}",
            "Trasferimento annullato: {0}", "Transferencia cancelada: {0}", "Transfert annulé : {0}",
            "Transferência cancelada: {0}", "تم إلغاء النقل: {0}",
            "ट्रांसफ़र रद्द किया गया: {0}", "স্থানান্তর বাতিল হয়েছে: {0}", "منتقلی منسوخ کر دی گئی: {0}", "传输已取消：{0}")
        Add("Время ожидания доставки истекло; передача остаётся в очереди на сервере: {0}",
            "Timed out waiting for delivery; transfer stays queued on the server: {0}",
            "Час очікування доставки минув; передавання залишається в черзі на сервері: {0}",
            "Zeitüberschreitung beim Warten auf die Zustellung; Übertragung bleibt auf dem Server eingereiht: {0}",
            "Tempo scaduto in attesa della consegna; il trasferimento resta in coda sul server: {0}",
            "Tiempo de espera agotado; la transferencia sigue en cola en el servidor: {0}",
            "Délai d'attente dépassé ; le transfert reste en file d'attente sur le serveur : {0}",
            "Tempo limite esgotado aguardando entrega; a transferência permanece na fila do servidor: {0}",
            "انتهت مهلة انتظار التسليم؛ لا يزال النقل في قائمة الانتظار على الخادم: {0}",
            "डिलीवरी की प्रतीक्षा का समय समाप्त; ट्रांसफ़र सर्वर की कतार में बना हुआ है: {0}",
            "ডেলিভারির অপেক্ষার সময় শেষ; স্থানান্তরটি সার্ভারে সারিতেই রয়ে গেছে: {0}",
            "ترسیل کے انتظار کا وقت ختم ہو گیا؛ منتقلی سرور کی قطار میں باقی ہے: {0}",
            "等待送达超时；传输仍留在服务器队列中：{0}")
        Add("Отсутствует собственный ключ шифрования этого устройства.",
            "This device is missing its own sealing key.", "У цього пристрою відсутній власний ключ шифрування.",
            "Diesem Gerät fehlt der eigene Verschlüsselungsschlüssel.", "A questo dispositivo manca la propria chiave di crittografia.",
            "A este dispositivo le falta su propia clave de cifrado.", "Cet appareil ne dispose pas de sa propre clé de chiffrement.",
            "Este dispositivo não possui sua própria chave de criptografia.", "هذا الجهاز يفتقد مفتاح التشفير الخاص به.",
            "इस डिवाइस की अपनी एन्क्रिप्शन कुंजी उपलब्ध नहीं है।", "এই ডিভাইসটির নিজস্ব এনক্রিপশন কী অনুপস্থিত।",
            "اس آلے کی اپنی خفیہ کاری کلید غائب ہے۔", "此设备缺少自己的加密密钥。")
        Add("Не удалось прочитать или отправить выбранные файлы.",
            "Could not read or upload the selected files.", "Не вдалося прочитати або завантажити вибрані файли.",
            "Die ausgewählten Dateien konnten nicht gelesen oder hochgeladen werden.", "Impossibile leggere o caricare i file selezionati.",
            "No se pudieron leer o subir los archivos seleccionados.", "Impossible de lire ou d'envoyer les fichiers sélectionnés.",
            "Não foi possível ler ou enviar os arquivos selecionados.", "تعذرت قراءة الملفات المحددة أو رفعها.",
            "चयनित फ़ाइलें पढ़ी या अपलोड नहीं की जा सकीं।", "নির্বাচিত ফাইলগুলো পড়া বা আপলোড করা যায়নি।",
            "منتخب کردہ فائلیں پڑھی یا اپ لوڈ نہیں کی جا سکیں۔", "无法读取或上传所选文件。")
        Add("Неожиданный ответ сервера обмена.",
            "Unexpected reply from the exchange server.", "Неочікувана відповідь сервера обміну.",
            "Unerwartete Antwort vom Austauschserver.", "Risposta imprevista dal server di scambio.",
            "Respuesta inesperada del servidor de intercambio.", "Réponse inattendue du serveur d'échange.",
            "Resposta inesperada do servidor de troca.", "رد غير متوقع من خادم التبادل.",
            "एक्सचेंज सर्वर से अप्रत्याशित उत्तर मिला।", "এক্সচেঞ্জ সার্ভার থেকে অপ্রত্যাশিত উত্তর পাওয়া গেছে।",
            "ایکسچینج سرور سے غیر متوقع جواب موصول ہوا۔", "收到来自交换服务器的意外响应。")
        Add("Исходящая очередь пуста.",
            "Outgoing file queue is empty.", "Вихідна черга файлів порожня.",
            "Die ausgehende Dateiwarteschlange ist leer.", "La coda dei file in uscita è vuota.",
            "La cola de archivos salientes está vacía.", "La file d'attente des fichiers sortants est vide.",
            "A fila de arquivos de saída está vazia.", "قائمة انتظار الملفات الصادرة فارغة.",
            "आउटगोइंग फ़ाइल कतार खाली है।", "আউটগোয়িং ফাইল সারি খালি।",
            "آؤٹ گوئنگ فائل قطار خالی ہے۔", "传出文件队列为空。")
        Add("Исходящих передач: {0}",
            "Outgoing transfers: {0}", "Вихідних передавань: {0}", "Ausgehende Übertragungen: {0}",
            "Trasferimenti in uscita: {0}", "Transferencias salientes: {0}", "Transferts sortants : {0}",
            "Transferências de saída: {0}", "عمليات النقل الصادرة: {0}",
            "आउटगोइंग ट्रांसफ़र: {0}", "আউটগোয়িং স্থানান্তর: {0}", "آؤٹ گوئنگ منتقلی: {0}", "传出传输数量：{0}")
        Add("Передача {0} отменена и удалена с сервера.",
            "Transfer {0} cancelled and removed from the server.", "Передавання {0} скасовано та видалено із сервера.",
            "Übertragung {0} abgebrochen und vom Server entfernt.", "Trasferimento {0} annullato e rimosso dal server.",
            "Transferencia {0} cancelada y eliminada del servidor.", "Transfert {0} annulé et supprimé du serveur.",
            "Transferência {0} cancelada e removida do servidor.", "تم إلغاء النقل {0} وإزالته من الخادم.",
            "ट्रांसफ़र {0} रद्द कर दिया गया और सर्वर से हटा दिया गया।", "স্থানান্তর {0} বাতিল করে সার্ভার থেকে মুছে ফেলা হয়েছে।",
            "منتقلی {0} منسوخ کر کے سرور سے ہٹا دی گئی۔", "传输 {0} 已取消并从服务器删除。")
        Add("Передача {0} не найдена или уже завершена.",
            "Transfer {0} was not found or has already finished.", "Передавання {0} не знайдено або воно вже завершилося.",
            "Übertragung {0} wurde nicht gefunden oder ist bereits abgeschlossen.", "Trasferimento {0} non trovato o già completato.",
            "No se encontró la transferencia {0} o ya finalizó.", "Le transfert {0} est introuvable ou déjà terminé.",
            "A transferência {0} não foi encontrada ou já foi concluída.", "لم يتم العثور على النقل {0} أو أنه قد اكتمل بالفعل.",
            "ट्रांसफ़र {0} नहीं मिला या पहले ही पूरा हो चुका है।", "স্থানান্তর {0} পাওয়া যায়নি বা ইতিমধ্যেই সম্পন্ন হয়েছে।",
            "منتقلی {0} نہیں ملی یا پہلے ہی مکمل ہو چکی ہے۔", "未找到传输 {0}，或该传输已完成。")
        Add("Отмена этой передачи не разрешена.",
            "Cancelling this transfer is not permitted.", "Скасування цього передавання заборонено.",
            "Das Abbrechen dieser Übertragung ist nicht zulässig.", "L'annullamento di questo trasferimento non è consentito.",
            "No está permitido cancelar esta transferencia.", "L'annulation de ce transfert n'est pas autorisée.",
            "Não é permitido cancelar esta transferência.", "غير مسموح بإلغاء هذا النقل.",
            "इस ट्रांसफ़र को रद्द करने की अनुमति नहीं है।", "এই স্থানান্তর বাতিল করার অনুমতি নেই।",
            "اس منتقلی کو منسوخ کرنے کی اجازت نہیں ہے۔", "不允许取消此传输。")
    End Sub
End Class
