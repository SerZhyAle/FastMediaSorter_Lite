Option Strict On

' <summary>
' Strings of the settings import (103, 105 L12; SETTINGS-BACKUP 2.2 rules 3-4): why a file is
' refused, what the preview lists for Replace, for Merge and as not imported, and what a profile
' that could not be written leaves behind.
'
' Columns after the Russian key: en, uk, de, it, es, fr, pt, ar, hi, bn, ur, zh.
' Никогда не ставьте «умные» кавычки в литерал - VB считает U+201C/U+201D разделителями
' строки; используются «…» и 「…」.
' </summary>
Partial Public NotInheritable Class Localization

    Private Shared Sub AddSettingsImportStrings()

        Add("При объединении изменится параметров: {0}.",
            "Parameters that merging would change: {0}.",
            "Параметрів, які зміняться при об'єднанні: {0}.",
            "Parameter, die beim Zusammenführen geändert würden: {0}.",
            "Parametri che verrebbero modificati dall'unione: {0}.",
            "Parámetros que cambiaría la combinación: {0}.",
            "Paramètres que la fusion modifierait : {0}.",
            "Parâmetros que a mesclagem alteraria: {0}.",
            "عدد الإعدادات التي سيغيّرها الدمج: {0}.",
            "विलय से बदलने वाले पैरामीटर: {0}।",
            "একত্র করলে যে প্যারামিটারগুলি বদলাবে: {0}।",
            "ضم کرنے سے تبدیل ہونے والے پیرامیٹرز: {0}۔",
            "合并将更改的参数数量：{0}。")

        ' --- why a file is refused ------------------------------------------------------------------
        Add("Файл больше {0} МБ.",
            "The file is larger than {0} MB.",
            "Файл більший за {0} МБ.",
            "Die Datei ist größer als {0} MB.",
            "Il file è più grande di {0} MB.",
            "El archivo supera los {0} MB.",
            "Le fichier dépasse {0} Mo.",
            "O arquivo é maior que {0} MB.",
            "حجم الملف أكبر من {0} ميغابايت.",
            "फ़ाइल {0} MB से बड़ी है।",
            "ফাইলটি {0} MB-এর চেয়ে বড়।",
            "فائل {0} MB سے بڑی ہے۔",
            "文件大于 {0} MB。")

        Add("В файле дважды встречается ключ «{0}».",
            "The key «{0}» appears twice in the file.",
            "У файлі двічі трапляється ключ «{0}».",
            "Der Schlüssel «{0}» kommt in der Datei zweimal vor.",
            "La chiave «{0}» compare due volte nel file.",
            "La clave «{0}» aparece dos veces en el archivo.",
            "La clé « {0} » figure deux fois dans le fichier.",
            "A chave «{0}» aparece duas vezes no arquivo.",
            "يظهر المفتاح «{0}» مرتين في الملف.",
            "फ़ाइल में कुंजी «{0}» दो बार है।",
            "ফাইলে «{0}» কী দুবার আছে।",
            "فائل میں کلید «{0}» دو بار موجود ہے۔",
            "文件中的键「{0}」出现了两次。")

        Add("Файл создан более новой версией программы.",
            "The file was made by a newer version of the program.",
            "Файл створено новішою версією програми.",
            "Die Datei wurde von einer neueren Programmversion erstellt.",
            "Il file è stato creato da una versione più recente del programma.",
            "El archivo se creó con una versión más reciente del programa.",
            "Le fichier a été créé par une version plus récente du programme.",
            "O arquivo foi criado por uma versão mais recente do programa.",
            "أُنشئ الملف بإصدار أحدث من البرنامج.",
            "यह फ़ाइल प्रोग्राम के नए संस्करण से बनी है।",
            "ফাইলটি প্রোগ্রামের আরও নতুন সংস্করণে তৈরি।",
            "یہ فائل پروگرام کے نئے ورژن سے بنی ہے۔",
            "该文件由更新版本的程序创建。")

        Add("Файл имеет слишком глубокую вложенность (максимум {0}).",
            "The file is nested too deeply (maximum {0}).",
            "Файл має надто глибоку вкладеність (максимум {0}).",
            "Die Datei ist zu tief verschachtelt (maximal {0}).",
            "Il file è annidato troppo in profondità (massimo {0}).",
            "El archivo tiene demasiados niveles de anidamiento (máximo {0}).",
            "Le fichier est trop profondément imbriqué (maximum {0}).",
            "O arquivo tem aninhamento muito profundo (máximo {0}).",
            "تداخل الملف عميق جدا (الحد الأقصى {0}).",
            "फ़ाइल बहुत गहराई तक नेस्ट की गई है (अधिकतम {0})।",
            "ফাইলটি অতিরিক্ত গভীরে নেস্ট করা হয়েছে (সর্বোচ্চ {0})।",
            "فائل کی نیسٹنگ بہت زیادہ گہری ہے (زیادہ سے زیادہ {0})۔",
            "文件嵌套层级过深（最多 {0} 层）。")

        Add("Параметр «{0}» имеет неверный тип значения.",
            "The setting «{0}» has an invalid value type.",
            "Параметр «{0}» має невірний тип значення.",
            "Die Einstellung «{0}» hat einen ungültigen Werttyp.",
            "L'impostazione «{0}» ha un tipo di valore non valido.",
            "El ajuste «{0}» tiene un tipo de valor no válido.",
            "Le réglage « {0} » a un type de valeur non valide.",
            "A configuração «{0}» tem um tipo de valor inválido.",
            "الإعداد «{0}» له نوع قيمة غير صالح.",
            "सेटिंग «{0}» का मान प्रकार अमान्य है।",
            "সেটিং «{0}»-এর মানের ধরন অবৈধ।",
            "ترتیب «{0}» کی قدر کی قسم غلط ہے۔",
            "设置「{0}」的值类型无效。")

        Add("{0} - настройки (*.fms-settings.json;*.json)|*.fms-settings.json;*.json",
            "{0} - settings (*.fms-settings.json;*.json)|*.fms-settings.json;*.json",
            "{0} - налаштування (*.fms-settings.json;*.json)|*.fms-settings.json;*.json",
            "{0} - Einstellungen (*.fms-settings.json;*.json)|*.fms-settings.json;*.json",
            "{0} - impostazioni (*.fms-settings.json;*.json)|*.fms-settings.json;*.json",
            "{0} - ajustes (*.fms-settings.json;*.json)|*.fms-settings.json;*.json",
            "{0} - réglages (*.fms-settings.json;*.json)|*.fms-settings.json;*.json",
            "{0} - configurações (*.fms-settings.json;*.json)|*.fms-settings.json;*.json",
            "{0} - الإعدادات (*.fms-settings.json;*.json)|*.fms-settings.json;*.json",
            "{0} - सेटिंग्स (*.fms-settings.json;*.json)|*.fms-settings.json;*.json",
            "{0} - সেটিংস (*.fms-settings.json;*.json)|*.fms-settings.json;*.json",
            "{0} - سیٹنگز (*.fms-settings.json;*.json)|*.fms-settings.json;*.json",
            "{0} - 设置 (*.fms-settings.json;*.json)|*.fms-settings.json;*.json")

        ' --- the preview ----------------------------------------------------------------------------
        Add("Источник файла: {0}.",
            "File producer: {0}.",
            "Джерело файлу: {0}.",
            "Dateiquelle: {0}.",
            "Origine del file: {0}.",
            "Origen del archivo: {0}.",
            "Source du fichier : {0}.",
            "Origem do arquivo: {0}.",
            "مصدر الملف: {0}.",
            "फ़ाइल स्रोत: {0}।",
            "ফাইলের উৎস: {0}।",
            "فائل کا ماخذ: {0}۔",
            "文件来源：{0}。")

        Add("Дата экспорта: {0}.",
            "Exported at: {0}.",
            "Дата експорту: {0}.",
            "Exportiert am: {0}.",
            "Esportato il: {0}.",
            "Exportado el: {0}.",
            "Exporté le : {0}.",
            "Exportado em: {0}.",
            "تاريخ التصدير: {0}.",
            "निर्यात दिनांक: {0}।",
            "এক্সপোর্টের তারিখ: {0}।",
            "برآمدگی کی تاریخ: {0}۔",
            "导出时间：{0}。")

        Add("Приведено к допустимым значениям:",
            "Adjusted to valid range:",
            "Приведено до допустимих значень:",
            "Auf gültigen Bereich angepasst:",
            "Adattato all'intervallo valido:",
            "Ajustado al rango válido:",
            "Ajusté à la plage valide :",
            "Ajustado para o intervalo válido:",
            "تم التعديل إلى النطاق الصالح:",
            "मान्य सीमा में समायोजित:",
            "বৈধ পরিসরে সমন্বিত:",
            "درست حد میں ایڈجسٹ کیا گیا:",
            "已调整至有效范围：")
        Add("Не будет импортировано ключей из файла: {0}.",
            "Keys of the file that will not be imported: {0}.",
            "Ключів файлу, які не буде імпортовано: {0}.",
            "Schlüssel der Datei, die nicht importiert werden: {0}.",
            "Chiavi del file che non verranno importate: {0}.",
            "Claves del archivo que no se importarán: {0}.",
            "Clés du fichier qui ne seront pas importées : {0}.",
            "Chaves do arquivo que não serão importadas: {0}.",
            "عدد مفاتيح الملف التي لن تُستورد: {0}.",
            "फ़ाइल की कुंजियाँ जो आयात नहीं होंगी: {0}।",
            "ফাইলের যে কীগুলি ইমপোর্ট হবে না: {0}।",
            "فائل کی وہ کلیدیں جو درآمد نہیں ہوں گی: {0}۔",
            "文件中不会导入的键数量：{0}。")

        Add("При замене:",
            "On replace:", "При заміні:", "Beim Ersetzen:",
            "Con la sostituzione:", "Al reemplazar:", "Au remplacement :",
            "Ao substituir:", "عند الاستبدال:", "बदलने पर:",
            "প্রতিস্থাপনে:", "تبدیل کرنے پر:", "替换时：")

        Add("При объединении:",
            "On merge:", "При об'єднанні:", "Beim Zusammenführen:",
            "Con l'unione:", "Al combinar:", "À la fusion :",
            "Ao mesclar:", "عند الدمج:", "मर्ज करने पर:",
            "একত্র করলে:", "ضم کرنے پر:", "合并时：")

        Add("Не будет импортировано:",
            "Will not be imported:", "Не буде імпортовано:", "Wird nicht importiert:",
            "Non verrà importato:", "No se importará:", "Ne sera pas importé :",
            "Não será importado:", "لن يُستورد:", "आयात नहीं होगा:",
            "ইমপোর্ট হবে না:", "درآمد نہیں ہوگا:", "不会导入：")

        Add("..и ещё {0}",
            "..and {0} more", "..і ще {0}", "..und {0} weitere",
            "..e altre {0}", "..y {0} más", "..et {0} de plus",
            "..e mais {0}", "..و{0} أخرى", "..और {0} अन्य",
            "..এবং আরও {0}", "..اور {0} مزید", "..另有 {0} 个")

        ' --- a profile that could not be written ----------------------------------------------------
        Add("Записать настройки не удалось - изменения отменены. Резервная копия: {0}",
            "The settings could not be saved - the change was undone. Backup: {0}",
            "Записати налаштування не вдалося - зміни скасовано. Резервна копія: {0}",
            "Die Einstellungen konnten nicht gespeichert werden - die Änderung wurde zurückgenommen. Sicherung: {0}",
            "Non è stato possibile salvare le impostazioni - la modifica è stata annullata. Backup: {0}",
            "No se pudieron guardar los ajustes - el cambio se deshizo. Copia de seguridad: {0}",
            "Impossible d'enregistrer les réglages - la modification a été annulée. Sauvegarde : {0}",
            "Não foi possível salvar as configurações - a alteração foi desfeita. Backup: {0}",
            "تعذّر حفظ الإعدادات - تم التراجع عن التغيير. النسخة الاحتياطية: {0}",
            "सेटिंग्स सहेजी नहीं जा सकीं - बदलाव वापस ले लिया गया। बैकअप: {0}",
            "সেটিংস সংরক্ষণ করা যায়নি - পরিবর্তন বাতিল করা হয়েছে। ব্যাকআপ: {0}",
            "ترتیبات محفوظ نہ ہو سکیں - تبدیلی واپس لے لی گئی۔ بیک اپ: {0}",
            "无法保存设置 - 更改已撤销。备份：{0}")

        Add("Записать настройки не удалось - изменения отменены, запись прежних значений будет повторена автоматически. Резервная копия: {0}",
            "The settings could not be saved - the change was undone, and saving the previous values will be retried automatically. Backup: {0}",
            "Записати налаштування не вдалося - зміни скасовано, запис попередніх значень буде повторено автоматично. Резервна копія: {0}",
            "Die Einstellungen konnten nicht gespeichert werden - die Änderung wurde zurückgenommen, das Speichern der vorherigen Werte wird automatisch wiederholt. Sicherung: {0}",
            "Non è stato possibile salvare le impostazioni - la modifica è stata annullata e il salvataggio dei valori precedenti verrà ritentato automaticamente. Backup: {0}",
            "No se pudieron guardar los ajustes - el cambio se deshizo y el guardado de los valores anteriores se reintentará automáticamente. Copia de seguridad: {0}",
            "Impossible d'enregistrer les réglages - la modification a été annulée et l'enregistrement des valeurs précédentes sera retenté automatiquement. Sauvegarde : {0}",
            "Não foi possível salvar as configurações - a alteração foi desfeita e a gravação dos valores anteriores será repetida automaticamente. Backup: {0}",
            "تعذّر حفظ الإعدادات - تم التراجع عن التغيير، وستُعاد محاولة حفظ القيم السابقة تلقائيًا. النسخة الاحتياطية: {0}",
            "सेटिंग्स सहेजी नहीं जा सकीं - बदलाव वापस ले लिया गया, पिछले मान सहेजने का प्रयास अपने-आप दोहराया जाएगा। बैकअप: {0}",
            "সেটিংস সংরক্ষণ করা যায়নি - পরিবর্তন বাতিল করা হয়েছে, আগের মান সংরক্ষণের চেষ্টা স্বয়ংক্রিয়ভাবে আবার করা হবে। ব্যাকআপ: {0}",
            "ترتیبات محفوظ نہ ہو سکیں - تبدیلی واپس لے لی گئی، پچھلی اقدار محفوظ کرنے کی کوشش خودکار طور پر دوبارہ کی جائے گی۔ بیک اپ: {0}",
            "无法保存设置 - 更改已撤销，将自动重试保存先前的值。备份：{0}")

        Add("Не удалось записать настройки и вернуть прежние значения. Восстановите их из резервной копии: {0}",
            "The settings could not be saved, and the previous values could not be put back. Restore them from the backup: {0}",
            "Не вдалося записати налаштування та повернути попередні значення. Відновіть їх із резервної копії: {0}",
            "Die Einstellungen konnten nicht gespeichert und die vorherigen Werte nicht wiederhergestellt werden. Stellen Sie sie aus der Sicherung wieder her: {0}",
            "Non è stato possibile salvare le impostazioni né ripristinare i valori precedenti. Ripristinali dal backup: {0}",
            "No se pudieron guardar los ajustes ni recuperar los valores anteriores. Restáurelos desde la copia de seguridad: {0}",
            "Impossible d'enregistrer les réglages et de rétablir les valeurs précédentes. Restaurez-les depuis la sauvegarde : {0}",
            "Não foi possível salvar as configurações nem recuperar os valores anteriores. Restaure-os a partir do backup: {0}",
            "تعذّر حفظ الإعدادات وإعادة القيم السابقة. استعدها من النسخة الاحتياطية: {0}",
            "सेटिंग्स सहेजी नहीं जा सकीं और पिछले मान वापस नहीं रखे जा सके। उन्हें बैकअप से पुनर्स्थापित करें: {0}",
            "সেটিংস সংরক্ষণ করা যায়নি এবং আগের মানও ফিরিয়ে আনা যায়নি। ব্যাকআপ থেকে সেগুলি পুনরুদ্ধার করুন: {0}",
            "ترتیبات محفوظ نہ ہو سکیں اور پچھلی اقدار بھی واپس نہ رکھی جا سکیں۔ انہیں بیک اپ سے بحال کریں: {0}",
            "无法保存设置，也无法恢复先前的值。请从备份中还原：{0}")

    End Sub

End Class
