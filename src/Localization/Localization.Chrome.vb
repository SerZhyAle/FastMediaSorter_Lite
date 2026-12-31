Option Strict On

' <summary>
' The captions of the main window itself - the toolbar buttons and the first-run
' help, which is registered one line at a time (see Main_Form.Localization.vb).
' </summary>
Partial Public NotInheritable Class Localization

    Private Shared Sub AddChromeStrings()

        Add("Скругление углов панелей", "Panel corner radius", "Заокруглення кутів панелей", "Eckenradius der Bereiche", "Raggio degli angoli dei pannelli", "Radio de las esquinas de los paneles", "Rayon des angles des panneaux", "Raio dos cantos dos painéis", "نصف قطر زوايا اللوحات", "पैनल के कोनों की त्रिज्या", "প্যানেলের কোণের ব্যাসার্ধ", "پینل کے کونوں کا رداس", "面板圆角半径")

        Add("Во весь экран", "Full screen", "На весь екран", "Vollbild", "Schermo intero", "Pantalla completa", "Plein écran", "Tela cheia", "ملء الشاشة", "पूर्ण स्क्रीन", "পূর্ণ পর্দা", "مکمل اسکرین", "全屏")

        ' --- toolbar --------------------------------------------------------------
        Add("Каталог:", "Folder:", "Папка:", "Ordner:", "Cartella:", "Carpeta:", "Dossier :", "Pasta:", "المجلد:", "फ़ोल्डर:", "ফোল্ডার:", "فولڈر:", "文件夹：")
        Add("предыдущий (PgUp)", "(P)revious", "попередній (PgUp)", "Vorherige (Bild↑)", "Precedente (PgSu)", "Anterior (RePág)", "Précédent (PgPr)", "Anterior (PgUp)", "السابق (PgUp)", "पिछला (PgUp)", "আগের (PgUp)", "پچھلا (PgUp)", "上一个 (PgUp)")
        Add("следующий (PgDn)", "(N)ext", "наступний (PgDn)", "Nächste (Bild↓)", "Successivo (PgGiù)", "Siguiente (AvPág)", "Suivant (PgSu)", "Próximo (PgDn)", "التالي (PgDn)", "अगला (PgDn)", "পরের (PgDn)", "اگلا (PgDn)", "下一个 (PgDn)")
        ' Suffix on the Translate button while auto-OCR is on (spec 027: a word, not the
        ' refresh arrow the folder button already carries).
        ' Accessible name of a thumbnail card that could not be decoded (content.image).
        Add("Изображение", "Image", "Зображення", "Bild", "Immagine", "Imagen", "Image", "Imagem", "صورة", "छवि", "ছবি", "تصویر", "图片")
        Add("(авто)","(auto)", "(авто)", "(auto)", "(auto)", "(auto)", "(auto)", "(auto)", "(تلقائي)", "(स्वतः)", "(স্বয়ংক্রিয়)", "(خودکار)", "(自动)")
        Add("удалить (del)","(D)elete", "видалити (del)", "Löschen (Entf)", "elimina (Canc)", "eliminar (Supr)", "supprimer (Suppr)", "excluir (Del)", "حذف (Del)", "हटाएँ (Del)", "মুছুন (Del)", "حذف (Del)", "删除 (Del)")

        ' --- first-run help, before the zoom block --------------------------------
        Add(" Медиа- и файловый менеджер: быстро раскладывает фото и видео по папкам одной клавишей. Да, тот самый, которого вам не хватало.",
            " Media and file manager: it sorts photos and videos into folders with one key, fast. Yes, the one you've been missing.",
            " Медіа- та файловий менеджер: швидко розкладає фото та відео по папках однією клавішею. Так, той самий, якого вам бракувало.",
            " Medien- und Dateimanager: sortiert Fotos und Videos mit einer Taste schnell in Ordner. Ja, genau der, der Ihnen gefehlt hat.",
            " Gestore di media e file: sposta foto e video nelle cartelle con un solo tasto, in un attimo. Sì, proprio quello che ti mancava.",
            " Gestor de medios y archivos: coloca fotos y vídeos en carpetas con una sola tecla, a toda velocidad. Sí, ese que le faltaba.",
            " Gestionnaire de médias et fichiers : range photos et vidéos dans des dossiers d'une seule touche, très vite. Oui, celui qui vous manquait.",
            " Gerenciador de mídia e arquivos: organiza fotos e vídeos em pastas com uma só tecla, rapidamente. Sim, aquele que estava faltando.",
            " مدير وسائط وملفات: يوزّع الصور والفيديو على المجلدات بمفتاح واحد وبسرعة. نعم، ذاك الذي كان ينقصك.",
            " मीडिया और फ़ाइल मैनेजर: एक कुंजी से फ़ोटो और वीडियो को तेज़ी से फ़ोल्डरों में छाँटता है। हाँ, वही जिसकी आपको कमी थी।",
            " মিডিয়া ও ফাইল ম্যানেজার: এক কী-তে ছবি ও ভিডিও দ্রুত ফোল্ডারে সাজায়। হ্যাঁ, সেটাই যেটার অভাব ছিল।",
            " میڈیا اور فائل مینیجر: ایک کلید سے تصاویر اور ویڈیو تیزی سے فولڈرز میں ترتیب دیتا ہے۔ جی ہاں، وہی جس کی کمی تھی۔",
            " 媒体与文件管理器：一键把照片和视频快速整理到文件夹。没错，就是你一直想要的那个。")
        ' (the blank separator line needs no entry - T("") returns "" without a lookup)
        Add("Сначала заполните таблицу каталогов-получателей по клавишам 1,2,3.. - 0. ",
            "First fill the destination-folders table for keys: 1,2.. - 0. ",
            "Спочатку заповніть таблицю папок-отримувачів за клавішами 1,2,3.. - 0. ",
            "Füllen Sie zuerst die Zielordner-Tabelle für die Tasten 1,2,3.. - 0. ",
            "Prima compila la tabella delle cartelle di destinazione per i tasti 1,2,3.. - 0. ",
            "Primero rellene la tabla de carpetas de destino para las teclas 1,2,3.. - 0. ",
            "Remplissez d'abord la table des dossiers de destination pour les touches 1,2,3.. - 0. ",
            "Primeiro preencha a tabela de pastas de destino para as teclas 1,2,3.. - 0. ",
            "املأ أولاً جدول مجلدات الوجهة للمفاتيح 1,2,3.. - 0. ",
            "पहले कुंजियों 1,2,3.. - 0 के लिए गंतव्य-फ़ोल्डर तालिका भरें। ",
            "প্রথমে 1,2,3.. - 0 কী-এর জন্য গন্তব্য-ফোল্ডার টেবিল পূরণ করুন। ",
            "پہلے کلیدوں 1,2,3.. - 0 کے لیے منزل فولڈر ٹیبل بھریں۔ ",
            "先为按键 1,2,3.. - 0 填好目标文件夹表格。 ")
        Add("Затем укажите каталог-источник для сортировки (тот самый, где творится беспорядок). ",
            "Then point it at the folder with your unsorted files (you know the one). ",
            "Потім укажіть папку-джерело для сортування (ту саму, де панує безлад). ",
            "Zeigen Sie dann auf den Ordner mit den unsortierten Dateien (Sie wissen schon, welchen). ",
            "Poi indica la cartella con i file da ordinare (quella che sai tu). ",
            "Después indique la carpeta con los archivos sin ordenar (ya sabe cuál). ",
            "Indiquez ensuite le dossier contenant vos fichiers en vrac (vous savez lequel). ",
            "Depois aponte para a pasta com os arquivos bagunçados (você sabe qual). ",
            "ثم حدّد المجلد الذي فيه الملفات غير المرتبة (تعرفه جيدًا). ",
            "फिर बिना छँटे फ़ाइलों वाला फ़ोल्डर बताएँ (आप जानते ही हैं कौन सा)। ",
            "তারপর অগোছালো ফাইলের ফোল্ডারটি দেখান (আপনি জানেন কোনটা)। ",
            "پھر بغیر ترتیب فائلوں والا فولڈر بتائیں (آپ جانتے ہی ہیں کون سا)۔ ",
            "然后指向那个乱糟糟的待整理文件夹（你知道是哪个）。 ")
        ' Corrected (UX-115 of 123): the old line read "P/N (PgDn/PgUp)" - P forward, N back - when P is
        ' previous and N is "go to number". Forward is Space/PgDn, back is P/PgUp.
        Add("Продвигайтесь по файлам с помощью стрелок, Space/PgDn - вперёд, P/PgUp - назад или кликов/скролла мыши. ",
            "Move through files with the arrows, Space/PgDn forward, P/PgUp back, or mouse clicks/scroll. ",
            "Просувайтеся по файлах за допомогою стрілок, Space/PgDn - вперед, P/PgUp - назад або кліків/прокрутки миші. ",
            "Bewegen Sie sich mit den Pfeiltasten, Space/Bild↓ vor, P/Bild↑ zurück oder Mausklick/Rad durch die Dateien. ",
            "Spostati tra i file con le frecce, Space/PgGiù avanti, P/PgSu indietro o clic/rotella del mouse. ",
            "Recorra los archivos con las flechas, Space/AvPág adelante, P/RePág atrás, o clics y rueda del ratón. ",
            "Parcourez les fichiers avec les flèches, Space/PgSuiv en avant, P/PgPréc en arrière, ou les clics/la molette. ",
            "Percorra os arquivos com as setas, Space/PgDn para a frente, P/PgUp para trás ou cliques/roda do mouse. ",
            "تنقّل بين الملفات بالأسهم، أو Space/PgDn للأمام وP/PgUp للخلف، أو بنقر/عجلة الفأرة. ",
            "तीर कुंजियों से, Space/PgDn आगे, P/PgUp पीछे, या माउस क्लिक/स्क्रॉल से फ़ाइलों में चलें। ",
            "তীর কী, Space/PgDn সামনে, P/PgUp পিছনে, বা মাউস ক্লিক/স্ক্রলে ফাইলের মধ্যে চলুন। ",
            "تیر کی کلیدوں سے، Space/PgDn آگے، P/PgUp پیچھے، یا ماؤس کلک/اسکرول سے فائلوں میں چلیں۔ ",
            "用方向键、Space/PgDn 向前、P/PgUp 向后，或鼠标点击/滚轮在文件间浏览。 ")
        Add("Стрелки вверх/вниз: -10/+10 и Shift+ PgDn/PgUp: +100/-100 файлов",
            "Up/Down: -10/+10 and Shift+ PgDn/PgUp: +100/-100 files",
            "Стрілки вгору/вниз: -10/+10 і Shift+ PgDn/PgUp: +100/-100 файлів",
            "Pfeil hoch/runter: -10/+10 und Umschalt+ Bild↓/Bild↑: +100/-100 Dateien",
            "Su/Giù: -10/+10 e Maiusc+ PgGiù/PgSu: +100/-100 file",
            "Arriba/Abajo: -10/+10 y Mayús+ AvPág/RePág: +100/-100 archivos",
            "Haut/Bas : -10/+10 et Maj+ PgSuiv/PgPréc : +100/-100 fichiers",
            "Cima/Baixo: -10/+10 e Shift+ PgDn/PgUp: +100/-100 arquivos",
            "أعلى/أسفل: ‎-10/+10‎ وShift+ PgDn/PgUp: ‎+100/-100‎ ملف",
            "ऊपर/नीचे: -10/+10 और Shift+ PgDn/PgUp: +100/-100 फ़ाइलें",
            "উপর/নিচ: -10/+10 এবং Shift+ PgDn/PgUp: +100/-100 ফাইল",
            "اوپر/نیچے: ‎-10/+10‎ اور Shift+ PgDn/PgUp: ‎+100/-100‎ فائلیں",
            "上/下：-10/+10；Shift+ PgDn/PgUp：+100/-100 个文件")
        Add("Y- случайно, S- слайдшоу, I- случайное слайдшоу. ",
            "Y- random, S- slide, I- random slide. ",
            "Y- випадково, S- слайд-шоу, I- випадкове слайд-шоу. ",
            "Y- zufällig, S- Diashow, I- zufällige Diashow. ",
            "Y- casuale, S- presentazione, I- presentazione casuale. ",
            "Y- aleatorio, S- pase, I- pase aleatorio. ",
            "Y- aléatoire, S- diaporama, I- diaporama aléatoire. ",
            "Y- aleatório, S- apresentação, I- apresentação aleatória. ",
            "Y- عشوائي، S- عرض شرائح، I- عرض شرائح عشوائي. ",
            "Y- यादृच्छिक, S- स्लाइडशो, I- यादृच्छिक स्लाइडशो। ",
            "Y- এলোমেলো, S- স্লাইডশো, I- এলোমেলো স্লাইডশো। ",
            "Y- بے ترتیب، S- سلائیڈ شو، I- بے ترتیب سلائیڈ شو۔ ",
            "Y- 随机，S- 幻灯片，I- 随机幻灯片。 ")
        Add("R/Shift+R для поворота картинки, если фотограф держал камеру боком (T тоже, пока не включён OCR-перевод). ",
            "R/Shift+R to rotate the image, for when the photographer held the camera sideways (T too, unless OCR translation is on). ",
            "R/Shift+R для повороту зображення, якщо фотограф тримав камеру боком (T теж, доки не ввімкнено OCR-переклад). ",
            "R/Umschalt+R dreht das Bild, falls der Fotograf die Kamera quer hielt (T ebenso, solange die OCR-Übersetzung aus ist). ",
            "R/Maiusc+R ruota l'immagine, per quando il fotografo teneva la fotocamera di traverso (anche T, finché la traduzione OCR è disattivata). ",
            "R/Mayús+R gira la imagen, para cuando el fotógrafo sostuvo la cámara de lado (T también, mientras la traducción OCR esté desactivada). ",
            "R/Maj+R fait pivoter l'image, quand le photographe tenait l'appareil de travers (T aussi, tant que la traduction OCR est désactivée). ",
            "R/Shift+R gira a imagem, para quando o fotógrafo segurou a câmera de lado (T também, enquanto a tradução OCR estiver desligada). ",
            "‏R/Shift+R لتدوير الصورة إذا أمسك المصوّر الكاميرا بشكل جانبي (وT أيضًا، ما دامت ترجمة OCR معطّلة). ",
            "R/Shift+R छवि घुमाने के लिए, जब फ़ोटोग्राफ़र ने कैमरा तिरछा पकड़ा हो (T भी, जब तक OCR अनुवाद बंद है)। ",
            "R/Shift+R ছবি ঘোরাতে, যখন ফটোগ্রাফার ক্যামেরা কাত করে ধরেছিলেন (T-ও, যতক্ষণ OCR অনুবাদ বন্ধ)। ",
            "‏R/Shift+R تصویر گھمانے کے لیے، جب فوٹوگرافر نے کیمرہ ترچھا پکڑا ہو (T بھی، جب تک OCR ترجمہ بند ہے)۔ ",
            "R/Shift+R 旋转图片 - 拍照时相机拿歪了就用它（T 也可以，只要 OCR 翻译没开启）。 ")

        ' --- first-run help, after the zoom block ---------------------------------
        Add("F3 для просмотра панели изображений папки. ",
            "F3 to see the panel of folder's images. ", "F3 для перегляду панелі зображень папки. ",
            "F3 zeigt die Bildleiste des Ordners. ", "F3 mostra il pannello delle immagini della cartella. ",
            "F3 muestra el panel de imágenes de la carpeta. ", "F3 affiche le panneau d'images du dossier. ",
            "F3 mostra o painel de imagens da pasta. ", "‏F3 لعرض لوحة صور المجلد. ",
            "F3 फ़ोल्डर की छवि पैनल देखने के लिए। ", "F3 ফোল্ডারের ছবির প্যানেল দেখতে। ",
            "‏F3 فولڈر کا تصویری پینل دیکھنے کے لیے۔ ", "F3 查看文件夹的图片面板。 ")
        Add("F6 для переименования файла. ",
            "F6 to rename the file. ", "F6 для перейменування файлу. ", "F6 benennt die Datei um. ",
            "F6 rinomina il file. ", "F6 cambia el nombre del archivo. ", "F6 renomme le fichier. ",
            "F6 renomeia o arquivo. ", "‏F6 لإعادة تسمية الملف. ", "F6 फ़ाइल का नाम बदलने के लिए। ",
            "F6 ফাইলের নাম বদলাতে। ", "‏F6 فائل کا نام بدلنے کے لیے۔ ", "F6 重命名文件。 ")
        Add("Или раскидайте файлы по папкам клавишами (1,2,3.. - 0) - по одному нажатию на файл. ",
            "Or move/copy files into dest folders by keys (1,2.. - 0) - one keypress per file. ",
            "Або розкидайте файли по папках клавішами (1,2,3.. - 0) - по одному натисканню на файл. ",
            "Oder verteilen Sie Dateien mit den Tasten (1,2,3.. - 0) auf Ordner - ein Tastendruck pro Datei. ",
            "Oppure smista i file nelle cartelle con i tasti (1,2,3.. - 0) - una pressione per file. ",
            "O reparta los archivos por carpetas con las teclas (1,2,3.. - 0): una pulsación por archivo. ",
            "Ou répartissez les fichiers dans les dossiers avec les touches (1,2,3.. - 0) - une frappe par fichier. ",
            "Ou distribua os arquivos pelas pastas com as teclas (1,2,3.. - 0) - uma tecla por arquivo. ",
            "أو وزّع الملفات على المجلدات بالمفاتيح (1,2,3.. - 0) - ضغطة واحدة لكل ملف. ",
            "या कुंजियों (1,2,3.. - 0) से फ़ाइलें फ़ोल्डरों में बाँटें - प्रति फ़ाइल एक बार दबाएँ। ",
            "অথবা কী (1,2,3.. - 0) দিয়ে ফাইল ফোল্ডারে ভাগ করুন - প্রতি ফাইলে একবার চাপ। ",
            "یا کلیدوں (1,2,3.. - 0) سے فائلیں فولڈرز میں بانٹیں - فی فائل ایک دبانا۔ ",
            "或者用按键（1,2,3.. - 0）把文件分到各文件夹 - 每个文件按一下。 ")
        Add("Или удалите текущий файл (del), если он того заслужил. ",
            "Or delete files (del key), if they had it coming. ",
            "Або видаліть поточний файл (del), якщо він на це заслужив. ",
            "Oder löschen Sie die aktuelle Datei (Entf), wenn sie es verdient hat. ",
            "Oppure elimina il file corrente (Canc), se se l'è meritato. ",
            "O elimine el archivo actual (Supr), si se lo ha ganado. ",
            "Ou supprimez le fichier courant (Suppr), s'il l'a bien cherché. ",
            "Ou exclua o arquivo atual (Del), se ele mereceu. ",
            "أو احذف الملف الحالي (Del) إن كان يستحق ذلك. ",
            "या मौजूदा फ़ाइल हटाएँ (Del), अगर वह इसी लायक है। ",
            "অথবা বর্তমান ফাইল মুছুন (Del), যদি সে তার যোগ্য হয়। ",
            "یا موجودہ فائل حذف کریں (Del)، اگر وہ اسی لائق ہے۔ ",
            "或者删除当前文件（Del）- 如果它活该。 ")
        Add("Окно таблицы можно закрепить и щёлкать мышью по колонке с цифрой. ",
            "You can pin the folders-table window and click on the key numbers. ",
            "Вікно таблиці можна закріпити й клацати мишею по колонці з цифрою. ",
            "Das Tabellenfenster lässt sich anheften; dann klicken Sie einfach auf die Zahlenspalte. ",
            "La finestra della tabella si può fissare e poi basta cliccare sulla colonna dei numeri. ",
            "Puede fijar la ventana de la tabla y hacer clic en la columna de números. ",
            "Vous pouvez épingler la fenêtre du tableau et cliquer sur la colonne des chiffres. ",
            "Você pode fixar a janela da tabela e clicar na coluna dos números. ",
            "يمكن تثبيت نافذة الجدول والنقر على عمود الأرقام. ",
            "तालिका विंडो को पिन कर संख्या वाले कॉलम पर क्लिक कर सकते हैं। ",
            "টেবিল উইন্ডো পিন করে সংখ্যার কলামে ক্লিক করতে পারেন। ",
            "ٹیبل ونڈو کو پن کر کے نمبروں والے کالم پر کلک کر سکتے ہیں۔ ",
            "可以固定表格窗口，然后直接点击数字列。 ")
        Add("(U) - вернуть последний перенесённый файл (на случай, если рука дрогнула). ",
            "(U)ndo the last move (for when your hand slipped). ",
            "(U) - повернути останній перенесений файл (на випадок, якщо рука здригнулася). ",
            "(U) macht das letzte Verschieben rückgängig (falls die Hand gezuckt hat). ",
            "(U) annulla l'ultimo spostamento (nel caso ti sia tremata la mano). ",
            "(U) deshace el último movimiento (por si le tembló la mano). ",
            "(U) annule le dernier déplacement (au cas où la main aurait tremblé). ",
            "(U) desfaz a última movimentação (caso a mão tenha tremido). ",
            "‏(U) للتراجع عن آخر نقل (إن ارتجفت يدك). ",
            "(U) अंतिम स्थानांतरण पूर्ववत करें (अगर हाथ हिल गया हो)। ",
            "(U) শেষ সরানো ফিরিয়ে আনুন (হাত কেঁপে গেলে)। ",
            "‏(U) آخری منتقلی واپس کریں (اگر ہاتھ کانپ گیا ہو)۔ ",
            "(U) 撤销上一次移动（万一手抖了）。 ")
        Add(" Щёлкните на этот текст (F1), чтобы он деликатно исчез.",
            " Click on this text (F1) to make it tactfully disappear.",
            " Клацніть на цей текст (F1), щоб він делікатно зник.",
            " Klicken Sie auf diesen Text (F1), damit er taktvoll verschwindet.",
            " Fai clic su questo testo (F1) perché sparisca con discrezione.",
            " Haga clic en este texto (F1) para que desaparezca con discreción.",
            " Cliquez sur ce texte (F1) pour qu'il disparaisse discrètement.",
            " Clique neste texto (F1) para que ele suma discretamente.",
            " انقر على هذا النص (F1) ليختفي بلباقة.",
            " इस पाठ पर क्लिक करें (F1) ताकि यह शालीनता से गायब हो जाए।",
            " এই লেখায় ক্লিক করুন (F1), যেন এটি ভদ্রভাবে মিলিয়ে যায়।",
            " اس متن پر کلک کریں (F1) تاکہ یہ شائستگی سے غائب ہو جائے۔",
            " 点击这段文字（F1），它就会体面地消失。")

        ' --- mainline-only help block (registered in both builds) -----------------
        Add("Shift + цифра верхнего ряда - скопировать файл в ту же папку, куда цифра его переносит. ",
            "Shift + a top-row digit copies the file into the same folder the digit moves it to. ",
            "Shift + цифра верхнього ряду - скопіювати файл до тієї ж папки, куди цифра його переносить. ",
            "Shift + Zifferntaste der oberen Reihe kopiert die Datei in denselben Ordner, in den die Ziffer sie verschiebt. ",
            "Shift + una cifra della fila superiore copia il file nella stessa cartella in cui la cifra lo sposta. ",
            "Shift + un dígito de la fila superior copia el archivo a la misma carpeta a la que el dígito lo mueve. ",
            "Shift + un chiffre de la rangée du haut copie le fichier dans le dossier où le chiffre le déplace. ",
            "Shift + um dígito da fila de cima copia o arquivo para a mesma pasta em que o dígito o move. ",
            "Shift + رقم من الصف العلوي ينسخ الملف إلى المجلد نفسه الذي ينقله إليه الرقم. ",
            "Shift + ऊपरी पंक्ति का अंक फ़ाइल को उसी फ़ोल्डर में कॉपी करता है जहाँ अंक उसे ले जाता है। ",
            "Shift + উপরের সারির অঙ্ক ফাইলটিকে সেই ফোল্ডারেই কপি করে যেখানে অঙ্কটি তাকে সরায়। ",
            "Shift + اوپری قطار کا ہندسہ فائل کو اسی فولڈر میں نقل کرتا ہے جہاں ہندسہ اسے منتقل کرتا ہے۔ ",
            "Shift + 主键盘数字会把文件复制到该数字移动它的那个文件夹。 ")

        ' --- zoom block (modern build only, but registered in both) ---------------
        Add("Масштаб: серый + и - (от курсора), серый / - вписать, серый * - 100 %; колесо можно переключить на масштаб в настройках. ",
            "Zoom: grey + and - (at the cursor), grey / to fit, grey * for 100 %; the wheel can be switched to zoom in Settings. ",
            "Масштаб: сірі + і - (від курсора), сірий / - вписати, сірий * - 100 %; колесо можна перемкнути на масштаб у налаштуваннях. ",
            "Zoom: graues + und - (am Cursor), graues / passt ein, graues * gibt 100 %; das Rad lässt sich in den Einstellungen auf Zoom umstellen. ",
            "Zoom: + e - grigi (al cursore), / grigio adatta, * grigio dà 100 %; la rotella si può impostare sullo zoom nelle impostazioni. ",
            "Zoom: + y - grises (en el cursor), / gris ajusta, * gris da 100 %; la rueda puede cambiarse a zoom en la configuración. ",
            "Zoom : + et - gris (au curseur), / gris ajuste, * gris donne 100 % ; la molette peut être basculée sur le zoom dans les paramètres. ",
            "Zoom: + e - cinza (no cursor), / cinza ajusta, * cinza dá 100 %; a roda pode ser trocada para zoom nas configurações. ",
            "التكبير: ‎+‎ و‎-‎ الرماديان (عند المؤشر)، ‎/‎ الرمادي للملاءمة، ‎*‎ الرمادي لـ100 %؛ ويمكن تحويل العجلة إلى تكبير من الإعدادات. ",
            "ज़ूम: ग्रे + और - (कर्सर पर), ग्रे / फ़िट, ग्रे * 100 %; सेटिंग्स में पहिये को ज़ूम पर बदला जा सकता है। ",
            "জুম: ধূসর + ও - (কার্সরে), ধূসর / ফিট, ধূসর * 100 %; সেটিংসে চাকাকে জুমে বদলানো যায়। ",
            "زوم: سرمئی ‎+‎ اور ‎-‎ (کرسر پر)، سرمئی ‎/‎ فٹ، سرمئی ‎*‎ 100 %؛ ترتیبات میں پہیے کو زوم پر بدلا جا سکتا ہے۔ ",
            "缩放：小键盘 + 和 -（在光标处），/ 适应窗口，* 为 100 %；可在设置中把滚轮切换为缩放。 ")
        Add("Средняя кнопка мыши по картинке - меню со всеми действиями над ней (поворот, масштаб, переименовать, переместить, удалить). ",
            "The middle mouse button on a picture opens a menu with everything you can do to it (rotate, zoom, rename, move, delete). ",
            "Середня кнопка миші по зображенню - меню з усіма діями над ним (поворот, масштаб, перейменувати, перемістити, видалити). ",
            "Die mittlere Maustaste auf einem Bild öffnet ein Menü mit allem, was man damit tun kann (drehen, zoomen, umbenennen, verschieben, löschen). ",
            "Il tasto centrale del mouse su un'immagine apre un menu con tutto ciò che puoi farci (ruota, zoom, rinomina, sposta, elimina). ",
            "El botón central del ratón sobre una imagen abre un menú con todo lo que puede hacerle (girar, zoom, renombrar, mover, eliminar). ",
            "Le bouton du milieu sur une image ouvre un menu avec tout ce qu'on peut en faire (pivoter, zoomer, renommer, déplacer, supprimer). ",
            "O botão do meio do mouse sobre a imagem abre um menu com tudo o que dá para fazer (girar, zoom, renomear, mover, excluir). ",
            "زر الفأرة الأوسط على الصورة يفتح قائمة بكل ما يمكن فعله بها (تدوير، تكبير، إعادة تسمية، نقل، حذف). ",
            "छवि पर माउस का मध्य बटन एक मेन्यू खोलता है जिसमें उससे जुड़े सभी काम हैं (घुमाना, ज़ूम, नाम बदलना, ले जाना, हटाना)। ",
            "ছবির উপর মাউসের মধ্য বোতাম একটি মেনু খোলে যেখানে সব কাজ আছে (ঘোরানো, জুম, নাম বদল, সরানো, মোছা)। ",
            "تصویر پر ماؤس کا درمیانی بٹن ایک مینو کھولتا ہے جس میں تمام کام ہیں (گھمانا، زوم، نام بدلنا، منتقل کرنا، حذف کرنا)۔ ",
            "在图片上按鼠标中键会打开菜单，包含对它的所有操作（旋转、缩放、重命名、移动、删除）。 ")
        Add("У видео: клик по картинке - пауза/продолжить, правая кнопка - меню со всеми действиями над видео. ",
            "For video: a click on the picture pauses/resumes, right-click opens a menu with everything you can do to it. ",
            "У відео: клік по зображенню - пауза/продовжити, права кнопка - меню з усіма діями над відео. ",
            "Bei Video: ein Klick aufs Bild pausiert/setzt fort, Rechtsklick öffnet ein Menü mit allen Aktionen. ",
            "Per il video: un clic sull'immagine mette in pausa/riprende, il tasto destro apre un menu con tutte le azioni. ",
            "En vídeo: un clic en la imagen pausa o reanuda, el clic derecho abre un menú con todas las acciones. ",
            "Pour la vidéo : un clic sur l'image met en pause/reprend, le clic droit ouvre un menu avec toutes les actions. ",
            "No vídeo: um clique na imagem pausa/continua, o botão direito abre um menu com todas as ações. ",
            "في الفيديو: النقر على الصورة يوقف/يستأنف، والزر الأيمن يفتح قائمة بكل الإجراءات. ",
            "वीडियो में: छवि पर क्लिक रोकता/जारी रखता है, दायाँ क्लिक सभी क्रियाओं का मेन्यू खोलता है। ",
            "ভিডিওতে: ছবিতে ক্লিক থামায়/চালায়, ডান ক্লিক সব কাজের মেনু খোলে। ",
            "ویڈیو میں: تصویر پر کلک روکتا/جاری رکھتا ہے، دایاں کلک تمام کاموں کا مینو کھولتا ہے۔ ",
            "视频：点击画面暂停/继续，右键打开包含所有视频操作的菜单。 ")
        Add("A - следующая звуковая дорожка, V - следующие субтитры (и кнопка ""Дорожки"", когда есть из чего выбрать). ",
            "A - next audio track, V - next subtitles (and a ""Tracks"" button when there is a choice). ",
            "A - наступна звукова доріжка, V - наступні субтитри (і кнопка ""Доріжки"", коли є з чого вибрати). ",
            "A - nächste Tonspur, V - nächste Untertitel (und eine Schaltfläche ""Spuren"", wenn es eine Auswahl gibt). ",
            "A - traccia audio successiva, V - sottotitoli successivi (e un pulsante ""Tracce"" quando c'è scelta). ",
            "A: siguiente pista de audio, V: siguientes subtítulos (y un botón ""Pistas"" cuando hay elección). ",
            "A - piste audio suivante, V - sous-titres suivants (et un bouton ""Pistes"" quand il y a le choix). ",
            "A - próxima faixa de áudio, V - próximas legendas (e um botão ""Faixas"" quando há escolha). ",
            "‏A - المسار الصوتي التالي، V - الترجمة التالية (وزر ""المسارات"" عندما يكون هناك خيار). ",
            "A - अगला ऑडियो ट्रैक, V - अगले उपशीर्षक (और विकल्प होने पर ""ट्रैक"" बटन)। ",
            "A - পরবর্তী অডিও ট্র্যাক, V - পরবর্তী সাবটাইটেল (এবং বিকল্প থাকলে ""ট্র্যাক"" বোতাম)। ",
            "‏A - اگلا آڈیو ٹریک، V - اگلے ذیلی عنوانات (اور انتخاب ہونے پر ""ٹریکس"" بٹن)۔ ",
            "A - 下一条音轨，V - 下一条字幕（有可选项时还会出现""轨道""按钮）。 ")
        Add("Del отправляет файл в Корзину, Shift+Del - мимо неё, насовсем (на сетевом диске и флешке Корзины нет - программа скажет об этом заранее). ",
            "Del sends the file to the Recycle Bin, Shift+Del goes past it, for good (a network drive and a memory stick have no bin - you will be told before it happens). ",
            "Del надсилає файл до Кошика, Shift+Del - повз нього, назавжди (на мережевому диску та флешці Кошика немає - програма попередить заздалегідь). ",
            "Del verschiebt die Datei in den Papierkorb, Shift+Del daran vorbei, endgültig (ein Netzlaufwerk und ein USB-Stick haben keinen Papierkorb - Sie werden vorher darauf hingewiesen). ",
            "Del manda il file nel Cestino, Shift+Del lo salta, per sempre (un'unità di rete e una chiavetta non hanno il Cestino - te lo diciamo prima). ",
            "Del envía el archivo a la Papelera, Shift+Del la evita, para siempre (una unidad de red y una memoria USB no tienen Papelera - se te avisa antes). ",
            "Del envoie le fichier vers la Corbeille, Shift+Del l'évite, définitivement (un lecteur réseau et une clé USB n'ont pas de Corbeille - vous en êtes averti avant). ",
            "Del envia o arquivo para a Lixeira, Shift+Del passa direto, para sempre (uma unidade de rede e um pen drive não têm Lixeira - você será avisado antes). ",
            "‏Del يرسل الملف إلى سلة المحذوفات، وShift+Del يتجاوزها نهائيًا (لا توجد سلة على محرك الشبكة أو ذاكرة USB - سيُنبَّهك البرنامج مسبقًا). ",
            "Del फ़ाइल को रीसायकल बिन में भेजता है, Shift+Del उसे छोड़कर हमेशा के लिए हटाता है (नेटवर्क ड्राइव और यूएसबी पर बिन नहीं होता - पहले ही बता दिया जाएगा)। ",
            "Del ফাইলটি রিসাইকেল বিনে পাঠায়, Shift+Del সেটি এড়িয়ে চিরতরে মোছে (নেটওয়ার্ক ড্রাইভ ও পেনড্রাইভে বিন নেই - আগেই জানানো হবে)। ",
            "‏Del فائل کو ری سائیکل بن میں بھیجتا ہے، Shift+Del اسے چھوڑ کر ہمیشہ کے لیے حذف کرتا ہے (نیٹ ورک ڈرائیو اور یو ایس بی پر بن نہیں ہوتا - پہلے ہی بتا دیا جائے گا)۔ ",
            "Del 把文件移到回收站，Shift+Del 绕过回收站永久删除（网络驱动器和U盘没有回收站，程序会提前告诉你）。 ")
        Add("Это дополнительное окно. Изменения настроек действуют до его закрытия и не сохраняются - настройки хранит первое окно.",
            "This is an additional window. Settings changes apply until it closes and are not saved - the first window owns the settings.", "Це додаткове вікно. Зміни налаштувань діють до його закриття й не зберігаються - налаштування зберігає перше вікно.", "Dies ist ein zusätzliches Fenster. Einstellungsänderungen gelten bis zum Schließen und werden nicht gespeichert - das erste Fenster verwaltet die Einstellungen.", "Questa è una finestra aggiuntiva. Le modifiche alle impostazioni valgono fino alla chiusura e non vengono salvate: le impostazioni sono gestite dalla prima finestra.", "Esta es una ventana adicional. Los cambios de configuración se aplican hasta que se cierre y no se guardan: la primera ventana conserva la configuración.", "Ceci est une fenêtre supplémentaire. Les modifications de réglages s'appliquent jusqu'à sa fermeture et ne sont pas enregistrées : la première fenêtre conserve les réglages.", "Esta é uma janela adicional. As alterações de configuração valem até ela ser fechada e não são salvas: a primeira janela mantém as configurações.", "هذه نافذة إضافية. تسري تغييرات الإعدادات حتى إغلاقها ولا تُحفظ - النافذة الأولى تحتفظ بالإعدادات.", "यह एक अतिरिक्त विंडो है। सेटिंग बदलाव इसके बंद होने तक लागू रहते हैं और सहेजे नहीं जाते - सेटिंग पहली विंडो रखती है।", "এটি একটি অতিরিক্ত উইন্ডো। সেটিংস পরিবর্তন বন্ধ হওয়া পর্যন্ত কার্যকর থাকে এবং সংরক্ষিত হয় না - প্রথম উইন্ডো সেটিংস রাখে।", "یہ ایک اضافی ونڈو ہے۔ ترتیبات میں تبدیلیاں بند ہونے تک لاگو رہتی ہیں اور محفوظ نہیں ہوتیں - ترتیبات پہلی ونڈو رکھتی ہے۔", "这是一个附加窗口。设置更改仅在它关闭前有效，不会保存；设置由第一个窗口保存。")
        Add("дополнительное окно", "additional window", "додаткове вікно", "zusätzliches Fenster", "finestra aggiuntiva", "ventana adicional", "fenêtre supplémentaire", "janela adicional", "نافذة إضافية", "अतिरिक्त विंडो", "অতিরিক্ত উইন্ডো", "اضافی ونڈو", "附加窗口")

        ' --- the floating chrome (002): two settings rows ---------------------------------------
        Add("Плавающие панели", "Floating panels", "Плаваючі панелі", "Schwebende Leisten", "Pannelli flottanti", "Paneles flotantes", "Panneaux flottants", "Painéis flutuantes", "لوحات عائمة", "तैरते पैनल", "ভাসমান প্যানেল", "تیرتے پینل", "悬浮面板")
        Add("Не скрывать плавающие панели", "Keep floating panels visible", "Не ховати плаваючі панелі", "Schwebende Leisten nicht ausblenden", "Non nascondere i pannelli flottanti", "No ocultar los paneles flotantes", "Ne pas masquer les panneaux flottants", "Não ocultar os painéis flutuantes", "إبقاء اللوحات العائمة ظاهرة", "तैरते पैनल दिखते रखें", "ভাসমান প্যানেল দৃশ্যমান রাখুন", "تیرتے پینل نظر آتے رکھیں", "保持悬浮面板可见")
        Add("Часть кнопок плавает над изображением и скрывается, когда не нужна. Выключите - и всё вернётся в верхнюю панель, как было.",
            "Some buttons float over the picture and hide when not needed. Turn it off and everything returns to the top toolbar, as before.",
            "Частина кнопок плаває над зображенням і ховається, коли не потрібна. Вимкніть - і все повернеться на верхню панель, як було.",
            "Einige Schaltflächen schweben über dem Bild und verschwinden, wenn man sie nicht braucht. Ausgeschaltet bleibt alles wie bisher in der oberen Leiste.",
            "Alcuni pulsanti fluttuano sull'immagine e si nascondono quando non servono. Disattivando l'opzione tutto torna nella barra superiore, come prima.",
            "Algunos botones flotan sobre la imagen y se ocultan cuando no hacen falta. Si lo desactiva, todo vuelve a la barra superior, como antes.",
            "Certains boutons flottent au-dessus de l'image et se masquent quand ils ne servent pas. Désactivée, l'option remet tout dans la barre du haut, comme avant.",
            "Alguns botões flutuam sobre a imagem e se ocultam quando não são necessários. Desativado, tudo volta para a barra superior, como antes.",
            "تطفو بعض الأزرار فوق الصورة وتختفي عند عدم الحاجة إليها. عند الإيقاف يعود كل شيء إلى الشريط العلوي كما كان.",
            "कुछ बटन तस्वीर के ऊपर तैरते हैं और ज़रूरत न होने पर छिप जाते हैं। बंद करने पर सब कुछ पहले की तरह ऊपरी टूलबार में लौट आता है।",
            "কিছু বোতাম ছবির উপরে ভাসে এবং প্রয়োজন না হলে লুকিয়ে যায়। বন্ধ করলে সবকিছু আগের মতো উপরের টুলবারে ফিরে আসে।",
            "کچھ بٹن تصویر کے اوپر تیرتے ہیں اور ضرورت نہ ہو تو چھپ جاتے ہیں۔ بند کرنے پر سب کچھ پہلے کی طرح اوپر کے ٹول بار میں لوٹ آتا ہے۔",
            "部分按钮悬浮在图片上方，不需要时自动隐藏。关闭后所有按钮回到顶部工具栏，与以前一样。")
        Add("Панели не исчезают сами и остаются над изображением постоянно.",
            "The panels do not hide on their own and stay over the picture all the time.",
            "Панелі не зникають самі й постійно залишаються над зображенням.",
            "Die Leisten blenden sich nicht von selbst aus und bleiben dauerhaft über dem Bild.",
            "I pannelli non si nascondono da soli e restano sempre sopra l'immagine.",
            "Los paneles no se ocultan solos y permanecen siempre sobre la imagen.",
            "Les panneaux ne se masquent pas d'eux-mêmes et restent en permanence au-dessus de l'image.",
            "Os painéis não se ocultam sozinhos e ficam sempre sobre a imagem.",
            "لا تختفي اللوحات من تلقاء نفسها وتبقى فوق الصورة دائمًا.",
            "पैनल अपने आप नहीं छिपते और हमेशा तस्वीर के ऊपर बने रहते हैं।",
            "প্যানেলগুলো নিজে থেকে লুকায় না এবং সবসময় ছবির উপরে থাকে।",
            "پینل خود بخود نہیں چھپتے اور ہمیشہ تصویر کے اوپر رہتے ہیں۔",
            "面板不会自动隐藏，始终显示在图片上方。")

        ' --- panel size, panel pin button, opacity hint ----------------------------------------
        Add("Размер панелей", "Panel size", "Розмір панелей", "Größe der Leisten", "Dimensione dei pannelli", "Tamaño de los paneles", "Taille des panneaux", "Tamanho dos painéis", "حجم اللوحات", "पैनल का आकार", "প্যানেলের আকার", "پینل کا سائز", "面板大小")
        Add("Масштаб панелей", "Panel scale", "Масштаб панелей", "Skalierung der Leisten", "Scala dei pannelli", "Escala de los paneles", "Échelle des panneaux", "Escala dos painéis", "مقياس اللوحات", "पैनल का पैमाना", "প্যানেলের স্কেল", "پینل کا پیمانہ", "面板缩放")
        Add("Масштаб плавающих панелей от 30 % до 300 %. Изменения сразу видны в окне просмотрщика.", "Floating panel scale from 30 % to 300 %. Changes are visible at once in the viewer window.", "Масштаб плаваючих панелей від 30 % до 300 %. Зміни одразу видно у вікні переглядача.", "Skalierung der schwebenden Leisten von 30 % bis 300 %. Änderungen sind sofort im Betrachterfenster sichtbar.", "Scala dei pannelli flottanti dal 30 % al 300 %. Le modifiche sono subito visibili nella finestra del visualizzatore.", "Escala de los paneles flotantes del 30 % al 300 %. Los cambios se ven al instante en la ventana del visor.", "Échelle des panneaux flottants de 30 % à 300 %. Les modifications sont visibles aussitôt dans la fenêtre de la visionneuse.", "Escala dos painéis flutuantes de 30 % a 300 %. As alterações aparecem na hora na janela do visualizador.", "مقياس اللوحات العائمة من 30 % إلى 300 %. تظهر التغييرات فورًا في نافذة العارض.", "तैरते पैनलों का पैमाना 30 % से 300 % तक। बदलाव तुरंत दर्शक विंडो में दिखाई देते हैं।", "ভাসমান প্যানেলের স্কেল ৩০ % থেকে ৩০০ % পর্যন্ত। পরিবর্তনগুলো সাথে সাথে ভিউয়ার উইন্ডোতে দেখা যায়।", "تیرتے پینلز کا پیمانہ 30 % سے 300 % تک۔ تبدیلیاں فوراً ویور ونڈو میں نظر آتی ہیں۔", "悬浮面板缩放比例为 30 % 至 300 %。更改会立即在查看器窗口中显示。")
        Add("Малые, средние или крупные; адаптивный следит и за шириной окна.", "Small, medium or large; adaptive also follows the window width.", "Малі, середні або великі; адаптивний враховує й ширину вікна.", "Klein, mittel oder groß; adaptiv folgt auch der Fensterbreite.", "Piccoli, medi o grandi; adattivo segue anche la larghezza della finestra.", "Pequeños, medianos o grandes; el adaptativo sigue también el ancho de la ventana.", "Petits, moyens ou grands ; l'adaptatif suit aussi la largeur de la fenêtre.", "Pequenos, médios ou grandes; o adaptativo acompanha também a largura da janela.", "صغيرة أو متوسطة أو كبيرة؛ والتكيّفي يتبع عرض النافذة أيضًا.", "छोटे, मध्यम या बड़े; अनुकूली आकार विंडो की चौड़ाई को भी देखता है।", "ছোট, মাঝারি বা বড়; অভিযোজিত আকার উইন্ডোর প্রস্থও অনুসরণ করে।", "چھوٹے، درمیانے یا بڑے؛ موافقتی سائز ونڈو کی چوڑائی کو بھی دیکھتا ہے۔", "小、中或大；自适应还会跟随窗口宽度。")
        Add("Чем меньше значение, тем прозрачнее плавающие панели.", "The lower the value, the more transparent the floating panels.", "Чим менше значення, тим прозоріші плаваючі панелі.", "Je kleiner der Wert, desto durchsichtiger die schwebenden Leisten.", "Più basso è il valore, più trasparenti sono i pannelli flottanti.", "Cuanto menor es el valor, más transparentes son los paneles flotantes.", "Plus la valeur est basse, plus les panneaux flottants sont transparents.", "Quanto menor o valor, mais transparentes ficam os painéis flutuantes.", "كلما قلّت القيمة زادت شفافية اللوحات العائمة.", "मान जितना कम होगा, तैरते पैनल उतने पारदर्शी होंगे।", "মান যত কম, ভাসমান প্যানেল তত স্বচ্ছ।", "قدر جتنی کم ہوگی، تیرتے پینل اتنے شفاف ہوں گے۔", "数值越小，悬浮面板越透明。")
        Add("Маленький", "Small", "Малий", "Klein", "Piccolo", "Pequeño", "Petit", "Pequeno", "صغير", "छोटा", "ছোট", "چھوٹا", "小")
        Add("Средний", "Medium", "Середній", "Mittel", "Medio", "Mediano", "Moyen", "Médio", "متوسط", "मध्यम", "মাঝারি", "درمیانہ", "中")
        Add("Большой", "Large", "Великий", "Groß", "Grande", "Grande", "Grand", "Grande", "كبير", "बड़ा", "বড়", "بڑا", "大")
        Add("Адаптивный", "Adaptive", "Адаптивний", "Adaptiv", "Adattivo", "Adaptativo", "Adaptatif", "Adaptativo", "تكيّفي", "अनुकूली", "অভিযোজিত", "موافقتی", "自适应")
        Add("Закрепить панель", "Pin panel", "Закріпити панель", "Leiste fixieren", "Fissa il pannello", "Fijar el panel", "Épingler le panneau", "Fixar o painel", "تثبيت اللوحة", "पैनल पिन करें", "প্যানেল পিন করুন", "پینل پن کریں", "固定面板")
        Add("Открепить панель", "Unpin panel", "Відкріпити панель", "Leiste lösen", "Sblocca il pannello", "Desanclar el panel", "Détacher le panneau", "Desafixar o painel", "إلغاء تثبيت اللوحة", "पैनल अनपिन करें", "প্যানেল আনপিন করুন", "پینل ان پن کریں", "取消固定面板")
        Add("Закрепить панель: она перестанет скрываться.", "Pin the panel: it will stop hiding.", "Закріпити панель: вона перестане ховатися.", "Leiste fixieren: sie hört dann auf, sich auszublenden.", "Fissa il pannello: smetterà di nascondersi.", "Fijar el panel: dejará de ocultarse.", "Épingler le panneau : il cessera de se masquer.", "Fixar o painel: ele deixará de se ocultar.", "تثبيت اللوحة: ستتوقف عن الاختفاء.", "पैनल पिन करें: यह छिपना बंद कर देगा।", "প্যানেল পিন করুন: এটি আর লুকাবে না।", "پینل پن کریں: یہ چھپنا بند کر دے گا۔", "固定面板：面板将不再自动隐藏。")
        Add("Панель закреплена и не скрывается. Нажмите, чтобы открепить.", "The panel is pinned and does not hide. Click to unpin.", "Панель закріплено і вона не ховається. Натисніть, щоб відкріпити.", "Die Leiste ist fixiert und blendet sich nicht aus. Zum Lösen anklicken.", "Il pannello è fissato e non si nasconde. Fai clic per sbloccarlo.", "El panel está fijado y no se oculta. Haz clic para desanclarlo.", "Le panneau est épinglé et ne se masque pas. Cliquez pour le détacher.", "O painel está fixado e não se oculta. Clique para desafixar.", "اللوحة مثبّتة ولا تختفي. انقر لإلغاء التثبيت.", "पैनल पिन है और छिपता नहीं। अनपिन करने के लिए क्लिक करें।", "প্যানেল পিন করা আছে, লুকায় না। আনপিন করতে ক্লিক করুন।", "پینل پن ہے اور چھپتا نہیں۔ ان پن کرنے کے لیے کلک کریں۔", "面板已固定，不会隐藏。点击可取消固定。")
        ' The recipients overlay's own pin (2026-10-04 revision of 117 Ф-2): the table pins like a
        ' panel, by the button in its corner, so its words speak of the table alone.
        Add("Закрепить таблицу получателей", "Pin the destination table", "Закріпити таблицю отримувачів", "Zieltabelle fixieren", "Fissa la tabella delle destinazioni", "Fijar la tabla de destinos", "Épingler la table des destinations", "Fixar a tabela de destinos", "تثبيت جدول الوجهات", "गंतव्य तालिका पिन करें", "গন্তব্য টেবিল পিন করুন", "منزل ٹیبل پن کریں", "固定目标表格")
        Add("Открепить таблицу получателей", "Unpin the destination table", "Відкріпити таблицю отримувачів", "Zieltabelle lösen", "Sblocca la tabella delle destinazioni", "Desanclar la tabla de destinos", "Détacher la table des destinations", "Desafixar a tabela de destinos", "إلغاء تثبيت جدول الوجهات", "गंतव्य तालिका अनपिन करें", "গন্তব্য টেবিল আনপিন করুন", "منزل ٹیبل ان پن کریں", "取消固定目标表格")
        Add("Режим таблицы получателей: нормальный (нажмите для микро-режима)", "Destination table mode: normal (click for micro mode)", "Режим таблиці отримувачів: звичайний (натисніть для мікрорежиму)", "Zieltabellen-Modus: Normal (klicken für Mikromodus)", "Modalità tabella destinazioni: normale (clicca per modalità micro)", "Modo de tabla de destinos: normal (clic para modo micro)", "Mode de la table des destinations : normal (cliquer pour le mode micro)", "Modo da tabela de destinos: normal (clique para modo micro)", "وضع جدول الوجهات: عادي (انقر للوضع المصغر)", "गंतव्य तालिका मोड: सामान्य (माइक्रो मोड के लिए क्लिक करें)", "গন্তব্য টেবিল মোড: স্বাভাবিক (মাইক্রো মোডের জন্য ক্লিক করুন)", "منزل ٹیبل موڈ: عام (مائیکرو موڈ کے لیے کلک کریں)", "目标表格模式：常规（点击切换为微缩模式）")
        Add("Режим таблицы получателей: микро (нажмите, чтобы скрыть)", "Destination table mode: micro (click to hide)", "Режим таблиці отримувачів: мікро (натисніть, щоб приховати)", "Zieltabellen-Modus: Mikro (klicken zum Ausblenden)", "Modalità tabella destinazioni: micro (clicca per nascondere)", "Modo de tabla de destinos: micro (clic para ocultar)", "Mode de la table des destinations : micro (cliquer pour masquer)", "Modo da tabela de destinos: micro (clique para ocultar)", "وضع جدول الوجهات: مصغر (انقر للإخفاء)", "गंतव्य तालिका मोड: माइक्रो (छिपाने के लिए क्लिक करें)", "গন্তব্য টেবিল মোড: মাইক্রো (লুকাতে ক্লিক করুন)", "منزل ٹیبل موڈ: مائیکرو (چھپانے کے لیے کلک کریں)", "目标表格模式：微缩（点击隐藏）")
        Add("Закрепить таблицу получателей: она перестанет скрываться.", "Pin the destination table: it will stop hiding.", "Закріпити таблицю отримувачів: вона перестане ховатися.", "Zieltabelle fixieren: sie hört dann auf, sich auszublenden.", "Fissa la tabella delle destinazioni: smetterà di nascondersi.", "Fijar la tabla de destinos: dejará de ocultarse.", "Épingler la table des destinations : elle cessera de se masquer.", "Fixar a tabela de destinos: ela deixará de se ocultar.", "تثبيت جدول الوجهات: سيتوقف عن الاختفاء.", "गंतव्य तालिका पिन करें: वह छिपना बंद कर देगी।", "গন্তব্য টেবিল পিন করুন: এটি আর লুকাবে না।", "منزل ٹیبل پن کریں: یہ چھپنا بند کر دے گا۔", "固定目标表格：表格将不再自动隐藏。")
        ' The recipients overlay's header strip (219): the grip's accessible name - the drag is
        ' not a mouse-only secret - and the edit button's words (its tooltip names the destination).
        Add("Заголовок таблицы получателей; панель можно перетащить.", "Destination table header; drag it to move the panel.", "Заголовок таблиці отримувачів; панель можна перетягнути.", "Kopfzeile der Zieltabelle; ziehen, um die Tafel zu verschieben.", "Intestazione della tabella delle destinazioni; trascinarla per spostare il pannello.", "Encabezado de la tabla de destinos; arrástrelo para mover el panel.", "En-tête de la table des destinations ; faites-le glisser pour déplacer le panneau.", "Cabeçalho da tabela de destinos; arraste-o para mover o painel.", "رأس جدول الوجهات؛ اسحبه لتحريك اللوحة.", "गंतव्य तालिका शीर्षक; पैनल हिलाने के लिए इसे खींचें।", "গন্তব্য টেবিলের শিরোনাম; প্যানেল সরাতে এটি টেনে নিন।", "منزل ٹیبل کا سرخی؛ پینل ہٹانے کے لیے اسے کھینچیں۔", "目标表格标题；拖动它可移动面板。")
        Add("Настройки таблицы получателей", "Destination table settings", "Налаштування таблиці отримувачів", "Einstellungen der Zieltabelle", "Impostazioni della tabella delle destinazioni", "Ajustes de la tabla de destinos", "Paramètres de la table des destinations", "Configurações da tabela de destinos", "إعدادات جدول الوجهات", "गंतव्य तालिका सेटिंग्स", "গন্তব্য টেবিল সেটিংস", "منزل ٹیبل ترتیبات", "目标表格设置")
        Add("Таблица получателей закреплена и не скрывается. Нажмите, чтобы открепить.", "The destination table is pinned and does not hide. Click to unpin.", "Таблицю отримувачів закріплено і вона не ховається. Натисніть, щоб відкріпити.", "Die Zieltabelle ist fixiert und blendet sich nicht aus. Zum Lösen anklicken.", "La tabella delle destinazioni è fissata e non si nasconde. Fai clic per sbloccarla.", "La tabla de destinos está fijada y no se oculta. Haz clic para desanclarla.", "La table des destinations est épinglée et ne se masque pas. Cliquez pour la détacher.", "A tabela de destinos está fixada e não se oculta. Clique para desafixá-la.", "جدول الوجهات مثبّت ولا يختفي. انقر لإلغاء التثبيت.", "गंतव्य तालिका पिन है और छिपती नहीं। अनपिन करने के लिए क्लिक करें।", "গন্তব্য টেবিল পিন করা আছে, লুকায় না। আনপিন করতে ক্লিক করুন।", "منزل ٹیبل پن ہے اور چھپتا نہیں۔ ان پن کرنے کے لیے کلک کریں۔", "目标表格已固定，不会隐藏。点击可取消固定。")
        ' The window-controls panel of the borderless viewer (188): the commands the removed
        ' native caption used to hold, and the Close tooltip that carries the program caption.
        Add("Панель управления окном", "Window controls", "Керування вікном", "Fenstersteuerung", "Controlli della finestra", "Controles de la ventana", "Commandes de la fenêtre", "Controles da janela", "أزرار النافذة", "विंडो नियंत्रण", "উইন্ডো নিয়ন্ত্রণ", "ونڈو کنٹرول", "窗口控制")
        Add("Поверх всех окон", "Always on top", "Поверх усіх вікон", "Immer im Vordergrund", "Sempre in primo piano", "Siempre visible", "Toujours au premier plan", "Sempre no topo", "دائمًا في المقدمة", "हमेशा सबसे ऊपर", "সবসময় উপরে", "ہمیشہ سب سے اوپر", "总在最前")
        Add("Свернуть окно", "Minimize the window", "Згорнути вікно", "Fenster minimieren", "Riduci a icona la finestra", "Minimizar la ventana", "Réduire la fenêtre", "Minimizar a janela", "تصغير النافذة", "विंडो छोटा करें", "উইন্ডো ছোট করুন", "ونڈو چھوٹی کریں", "最小化窗口")
        Add("Развернуть окно", "Maximize the window", "Розгорнути вікно", "Fenster maximieren", "Ingrandisci la finestra", "Maximizar la ventana", "Agrandir la fenêtre", "Maximizar a janela", "تكبير النافذة", "विंडो अधिकतम करें", "উইন্ডো সর্বোচ্চ করুন", "ونڈو بڑی کریں", "最大化窗口")
        Add("Восстановить окно", "Restore the window", "Відновити вікно", "Fenster wiederherstellen", "Ripristina la finestra", "Restaurar la ventana", "Restaurer la fenêtre", "Restaurar a janela", "استعادة النافذة", "विंडो पुनर्स्थापित करें", "উইন্ডো পুনরুদ্ধার করুন", "ونڈو بحال کریں", "还原窗口")
        Add("Закрыть окно", "Close the window", "Закрити вікно", "Fenster schließen", "Chiudi la finestra", "Cerrar la ventana", "Fermer la fenêtre", "Fechar a janela", "إغلاق النافذة", "विंडो बंद करें", "উইন্ডো বন্ধ করুন", "ونڈو بند کریں", "关闭窗口")
        Add("Закрыть окно: {0}", "Close the window: {0}", "Закрити вікно: {0}", "Fenster schließen: {0}", "Chiudi la finestra: {0}", "Cerrar la ventana: {0}", "Fermer la fenêtre : {0}", "Fechar a janela: {0}", "إغلاق النافذة: {0}", "विंडो बंद करें: {0}", "উইন্ডো বন্ধ করুন: {0}", "ونڈو بند کریں: {0}", "关闭窗口：{0}")
        Add("Окно раскрыто на весь экран. Выйдите клавишей F7 или Esc.", "The window is full screen. Press F7 or Esc to leave it.", "Вікно розгорнуто на весь екран. Вийдіть клавішею F7 або Esc.", "Das Fenster ist Vollbild. Verlassen Sie es mit F7 oder Esc.", "La finestra è a schermo intero. Premere F7 o Esc per uscire.", "La ventana está a pantalla completa. Pulse F7 o Esc para salir.", "La fenêtre est en plein écran. Appuyez sur F7 ou Échap pour en sortir.", "A janela está em tela cheia. Pressione F7 ou Esc para sair.", "النافذة بملء الشاشة. اضغط F7 أو Esc للخروج.", "विंडो पूर्ण स्क्रीन पर है। बाहर निकलने के लिए F7 या Esc दबाएँ।", "উইন্ডো পূর্ণ পর্দায় আছে। বের হতে F7 বা Esc চাপুন।", "ونڈو پوری اسکرین پر ہے۔ باہر آنے کے لیے F7 یا Esc دبائیں۔", "窗口处于全屏状态。按 F7 或 Esc 退出。")
        Add("Перетащить окно", "Drag the window", "Перетягнути вікно", "Fenster verschieben", "Trascina la finestra", "Arrastrar la ventana", "Déplacer la fenêtre", "Arrastar a janela", "اسحب النافذة", "विंडो खींचें", "উইন্ডো ড্র্যাগ করুন", "ونڈو گھسیٹیں", "拖动窗口")
        ' The move handle of a movable floating panel (L0281): tooltip and accessible name.
        Add("Переместить панель", "Move panel", "Перемістити панель", "Leiste verschieben", "Sposta il pannello", "Mover el panel", "Déplacer le panneau", "Mover o painel", "نقل اللوحة", "पैनल ले जाएं", "প্যানেল সরান", "پینل منتقل کریں", "移动面板")
        ' The ways back for a moved panel (L0281 T-4): the handle's menu, the settings button and row, the answers on the status line.
        Add("Вернуть панель на место", "Return panel to its place", "Повернути панель на місце", "Leiste an ihren Platz zurücksetzen", "Riporta il pannello al suo posto", "Devolver el panel a su sitio", "Remettre le panneau à sa place", "Devolver o painel ao seu lugar", "إعادة اللوحة إلى مكانها", "पैनल को उसकी जगह पर लौटाएँ", "প্যানেলটিকে তার জায়গায় ফিরিয়ে দিন", "پینل کو اس کی جگہ پر واپس کریں", "将面板放回原位")
        Add("Вернуть все панели на места", "Return all panels to their places", "Повернути всі панелі на місця", "Alle Leisten an ihre Plätze zurücksetzen", "Riporta tutti i pannelli al loro posto", "Devolver todos los paneles a su sitio", "Remettre tous les panneaux à leur place", "Devolver todos os painéis aos seus lugares", "إعادة كل اللوحات إلى أماكنها", "सभी पैनल को उनकी जगह पर लौटाएँ", "সব প্যানেল তাদের জায়গায় ফিরিয়ে দিন", "تمام پینل ان کی جگہ پر واپس کریں", "将所有面板放回原位")
        Add("Вернуть панели на места", "Return panels to their places", "Повернути панелі на місця", "Leisten an ihre Plätze zurücksetzen", "Riporta i pannelli al loro posto", "Devolver los paneles a su sitio", "Remettre les panneaux à leur place", "Devolver os painéis aos seus lugares", "إعادة اللوحات إلى أماكنها", "पैनल को उनकी जगह पर लौटाएँ", "প্যানেলগুলো তাদের জায়গায় ফিরিয়ে দিন", "پینل ان کی جگہ پر واپس کریں", "将面板恢复到原位")
        Add("Возвращает перемещённые панели на места по умолчанию, в том числе потерянную. Кнопки и закрепление не меняются.", "Returns the moved panels to their default places, including a lost one. Buttons and pinning do not change.", "Повертає переміщені панелі на місця за замовчуванням, зокрема загублену. Кнопки й закріплення не змінюються.", "Setzt verschobene Leisten an ihre Standardplätze zurück, auch eine verlorene. Schaltflächen und Fixierung bleiben unverändert.", "Riporta i pannelli spostati alla posizione predefinita, anche uno smarrito. Pulsanti e blocco non cambiano.", "Devuelve los paneles movidos a su sitio predeterminado, incluso uno perdido. Los botones y la fijación no cambian.", "Remet les panneaux déplacés à leur place par défaut, même un panneau égaré. Les boutons et l'épinglage ne changent pas.", "Devolve os painéis movidos aos lugares padrão, inclusive um que tenha se perdido. Os botões e a fixação não mudam.", "يعيد اللوحات المنقولة إلى أماكنها الافتراضية، حتى لو ضاعت إحداها. لا تتغير الأزرار ولا التثبيت.", "स्थानांतरित पैनलों को उनकी डिफ़ॉल्ट जगह पर लौटाता है, खोए हुए पैनल को भी। बटन और पिन नहीं बदलते।", "সরানো প্যানেলগুলোকে ডিফল্ট জায়গায় ফিরিয়ে দেয়, হারিয়ে যাওয়াটিকেও। বোতাম ও পিন বদলায় না।", "منتقل کیے گئے پینل کو ان کی طے شدہ جگہ پر واپس کرتا ہے، گم شدہ پینل کو بھی۔ بٹن اور پن نہیں بدلتے۔", "将已移动的面板放回默认位置，包括找不到的面板。按钮和固定状态不会改变。")
        Add("Панели возвращены на свои места.", "Panels returned to their places.", "Панелі повернуто на свої місця.", "Die Leisten sind wieder an ihren Plätzen.", "Pannelli riportati al loro posto.", "Paneles devueltos a su sitio.", "Panneaux remis à leur place.", "Painéis devolvidos aos seus lugares.", "تمت إعادة اللوحات إلى أماكنها.", "पैनल अपनी जगह पर लौटा दिए गए।", "প্যানেলগুলো তাদের জায়গায় ফিরিয়ে দেওয়া হয়েছে।", "پینل اپنی جگہ پر واپس کر دیے گئے۔", "面板已放回原位。")
        Add("Панели уже на своих местах.", "Panels are already in their places.", "Панелі вже на своїх місцях.", "Die Leisten sind bereits an ihren Plätzen.", "I pannelli sono già al loro posto.", "Los paneles ya están en su sitio.", "Les panneaux sont déjà à leur place.", "Os painéis já estão nos seus lugares.", "اللوحات في أماكنها بالفعل.", "पैनल पहले से अपनी जगह पर हैं।", "প্যানেলগুলো আগে থেকেই নিজেদের জায়গায় আছে।", "پینل پہلے ہی اپنی جگہ پر ہیں۔", "面板已在原位。")
    End Sub

End Class
