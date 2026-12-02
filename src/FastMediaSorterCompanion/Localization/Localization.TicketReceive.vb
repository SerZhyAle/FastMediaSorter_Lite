Option Strict On
' Columns: Russian key, en, uk, de, it, es, fr, pt, ar, hi, bn, ur, zh.
Partial Public NotInheritable Class Localization
    ' Ticket FMSWIN-0389 R2b (DEVICE-EXCHANGE 1.21 item GM): the three rows of the Exchange account page that switch on receiving
    ' tickets from the person's phone and name the inbox folder. The browse button is the existing key "Выбрать.." (Localization.Scheduled.vb).
    Private Shared Sub AddTicketReceiveStrings()
        Add("Принимать тикеты с телефона",
            "Receive tickets from my phone", "Приймати тікети з телефона", "Tickets von meinem Telefon empfangen", "Ricevi i ticket dal mio telefono",
            "Recibir tickets de mi teléfono", "Recevoir les tickets de mon téléphone", "Receber tickets do meu telefone", "استلام التذاكر من هاتفي",
            "अपने फ़ोन से टिकट प्राप्त करें", "আমার ফোন থেকে টিকিট গ্রহণ করুন", "اپنے فون سے ٹکٹ موصول کریں", "接收手机发来的工单")
        Add("Папка входящих тикетов",
            "Ticket inbox folder", "Папка вхідних тікетів", "Ordner für eingehende Tickets", "Cartella dei ticket in arrivo",
            "Carpeta de tickets entrantes", "Dossier des tickets reçus", "Pasta de tickets recebidos", "مجلد التذاكر الواردة",
            "आने वाले टिकटों का फ़ोल्डर", "आगত টিকিটের ফোল্ডার", "آنے والے ٹکٹوں کا فولڈر", "工单收件文件夹")
        Add("Сюда компьютер кладёт тикеты, принятые с телефона",
            "Tickets received from the phone are placed here", "Сюди комп'ютер кладе тікети, прийняті з телефона",
            "Hier legt der Computer Tickets ab, die vom Telefon empfangen wurden", "Qui il computer inserisce i ticket ricevuti dal telefono",
            "Aquí el PC deja los tickets recibidos del teléfono", "L'ordinateur y dépose les tickets reçus du téléphone",
            "Aqui o computador coloca os tickets recebidos do telefone", "هنا يضع هذا الكمبيوتر التذاكر المستلمة من الهاتف",
            "कंप्यूटर फ़ोन से मिले टिकट यहाँ रखता है", "কম্পিউটার ফোন থেকে পাওয়া টিকিট এখানে রাখে",
            "یہاں کمپیوٹر فون سے موصول ہوئے ٹکٹ رکھتا ہے", "电脑会把从手机收到的工单放在这里")
        Add("Тикеты с телефона приходят в эту папку через ваш сервер обмена. Сервер хранит их запечатанными и не может прочитать; компьютер проверяет каждый файл, кладёт тикет в папку и отправляет телефону результат.",
            "Tickets from your phone arrive in this folder through your exchange server. The server keeps them sealed and cannot read them; this computer checks every file, puts the ticket in the folder and sends the result back to the phone.",
            "Тікети з телефона надходять у цю папку через ваш сервер обміну. Сервер зберігає їх запечатаними й не може прочитати; комп'ютер перевіряє кожен файл, кладе тікет у папку та надсилає телефону результат.",
            "Tickets von Ihrem Telefon landen über Ihren Austauschserver in diesem Ordner. Der Server bewahrt sie versiegelt auf und kann sie nicht lesen; der Computer prüft jede Datei, legt das Ticket im Ordner ab und schickt dem Telefon das Ergebnis.",
            "I ticket dal tuo telefono arrivano in questa cartella tramite il tuo server di scambio. Il server li conserva sigillati e non può leggerli; il computer controlla ogni file, mette il ticket nella cartella e invia al telefono il risultato.",
            "Los tickets de tu teléfono llegan a esta carpeta a través de tu servidor de intercambio. El servidor los guarda sellados y no puede leerlos; el PC comprueba cada archivo, deja el ticket en la carpeta y envía el resultado al teléfono.",
            "Les tickets de votre téléphone arrivent dans ce dossier par l'intermédiaire de votre serveur d'échange. Le serveur les conserve scellés et ne peut pas les lire ; l'ordinateur vérifie chaque fichier, dépose le ticket dans le dossier et renvoie le résultat au téléphone.",
            "Os tickets do seu telefone chegam a esta pasta pelo seu servidor de troca. O servidor os guarda selados e não consegue lê-los; o computador verifica cada arquivo, coloca o ticket na pasta e envia o resultado ao telefone.",
            "تصل التذاكر من هاتفك إلى هذا المجلد عبر خادم التبادل الخاص بك. يحفظها الخادم مختومة ولا يستطيع قراءتها؛ ويتحقق هذا الكمبيوتر من كل ملف، ثم يضع التذكرة في المجلد ويرسل النتيجة إلى الهاتف.",
            "आपके फ़ोन के टिकट आपके एक्सचेंज सर्वर के ज़रिए इसी फ़ोल्डर में आते हैं। सर्वर उन्हें सीलबंद रखता है और पढ़ नहीं सकता; कंप्यूटर हर फ़ाइल जाँचता है, टिकट को फ़ोल्डर में रखता है और फ़ोन को नतीजा भेज देता है।",
            "আপনার ফোনের টিকিট আপনার এক্সচেঞ্জ সার্ভারের মাধ্যমে এই ফোল্ডারে আসে। সার্ভার সেগুলো সিল করা অবস্থায় রাখে এবং পড়তে পারে না; কম্পিউটার প্রতিটি ফাইল যাচাই করে, টিকিটটি ফোল্ডারে রাখে এবং ফোনকে ফলাফল পাঠায়।",
            "آپ کے فون کے ٹکٹ آپ کے ایکسچینج سرور کے ذریعے اسی فولڈر میں آتے ہیں۔ سرور انہیں مہر بند رکھتا ہے اور پڑھ نہیں سکتا؛ کمپیوٹر ہر فائل کی جانچ کرتا ہے، ٹکٹ کو فولڈر میں رکھتا ہے اور فون کو نتیجہ بھیج دیتا ہے۔",
            "来自手机的工单会通过您的交换服务器送到这个文件夹。服务器以密封状态保存工单，无法读取；这台电脑会检查每个文件，把工单放进文件夹，并把结果发回手机。")
    End Sub
End Class
