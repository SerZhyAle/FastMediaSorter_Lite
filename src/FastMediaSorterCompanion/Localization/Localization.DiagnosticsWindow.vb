Option Strict On
' Columns: Russian key, en, uk, de, it, es, fr, pt, ar, hi, bn, ur, zh.
' Ticket FMSWIN-0379 P2: the diagnostics window (Forms/Diagnostics_Form.vb) and the overview's foot
' (Forms/MainWindow.Diagnostics.vb). Keys that already exist ("Закрыть", "Проверить доступ из интернета",
' "Не удалось выполнить проверку.", the two welcome replays) are reused, not added again.
Partial Public NotInheritable Class Localization
    Private Shared Sub AddDiagnosticsWindowStrings()
        ' --- the window ---
        Add("Проверка работы",
            "Health check", "Перевірка роботи", "Funktionsprüfung", "Verifica del funzionamento",
            "Comprobación del funcionamiento", "Vérification du fonctionnement", "Verificação do funcionamento", "فحص التشغيل",
            "कार्य जाँच", "কাজের যাচাই", "کام کی جانچ", "运行检查")
        Add("Проверить снова",
            "Check again", "Перевірити знову", "Erneut prüfen", "Verifica di nuovo",
            "Comprobar de nuevo", "Vérifier à nouveau", "Verificar novamente", "التحقق مرة أخرى",
            "फिर से जाँचें", "আবার যাচাই করুন", "دوبارہ جانچیں", "重新检查")
        Add("Копировать для поддержки",
            "Copy for support", "Копіювати для підтримки", "Für den Support kopieren", "Copia per l'assistenza",
            "Copiar para soporte", "Copier pour le support", "Copiar para o suporte", "نسخ للدعم",
            "सहायता के लिए कॉपी करें", "সহায়তার জন্য কপি করুন", "معاونت کے لیے کاپی کریں", "复制给技术支持")
        Add("Идёт проверка..",
            "Checking..", "Триває перевірка..", "Wird geprüft..", "Verifica in corso..",
            "Comprobando..", "Vérification en cours..", "Verificando..", "جارٍ الفحص..",
            "जाँच हो रही है..", "যাচাই চলছে..", "جانچ جاری ہے..", "正在检查..")
        Add("Проверка закончена.",
            "The check is complete.", "Перевірку завершено.", "Die Prüfung ist abgeschlossen.", "Verifica completata.",
            "La comprobación ha terminado.", "La vérification est terminée.", "A verificação foi concluída.", "اكتمل الفحص.",
            "जाँच पूरी हुई।", "যাচাই শেষ হয়েছে।", "جانچ مکمل ہو گئی۔", "检查已完成。")
        Add("Результат скопирован в буфер обмена. Вставьте его в письмо в поддержку.",
            "The result is copied to the clipboard. Paste it into your message to support.",
            "Результат скопійовано в буфер обміну. Вставте його в лист до підтримки.",
            "Das Ergebnis wurde in die Zwischenablage kopiert. Fügen Sie es in Ihre Nachricht an den Support ein.",
            "Il risultato è stato copiato negli appunti. Incollalo nel messaggio all'assistenza.",
            "El resultado se copió al portapapeles. Péguelo en su mensaje al soporte.",
            "Le résultat a été copié dans le presse-papiers. Collez-le dans votre message au support.",
            "O resultado foi copiado para a área de transferência. Cole-o na sua mensagem para o suporte.",
            "تم نسخ النتيجة إلى الحافظة. الصقها في رسالتك إلى الدعم.",
            "परिणाम क्लिपबोर्ड पर कॉपी हो गया है। इसे सहायता को भेजे जाने वाले संदेश में चिपकाएँ।",
            "ফলাফল ক্লিপবোর্ডে কপি হয়েছে। সহায়তার কাছে পাঠানো বার্তায় এটি পেস্ট করুন।",
            "نتیجہ کلپ بورڈ پر کاپی ہو گیا ہے۔ اسے معاونت کو بھیجے جانے والے پیغام میں پیسٹ کریں۔",
            "结果已复制到剪贴板。请将其粘贴到发给技术支持的消息中。")
        Add("Не удалось скопировать результат.",
            "Could not copy the result.", "Не вдалося скопіювати результат.", "Das Ergebnis konnte nicht kopiert werden.", "Impossibile copiare il risultato.",
            "No se pudo copiar el resultado.", "Impossible de copier le résultat.", "Não foi possível copiar o resultado.", "تعذّر نسخ النتيجة.",
            "परिणाम कॉपी नहीं हो सका।", "ফলাফল কপি করা যায়নি।", "نتیجہ کاپی نہیں ہو سکا۔", "无法复制结果。")

        ' --- the overview's foot ---
        Add("Что вы хотите сделать?..",
            "What do you want to do?..", "Що ви хочете зробити?..", "Was möchten Sie tun?..", "Cosa vuoi fare?..",
            "¿Qué quiere hacer?..", "Que voulez-vous faire ?..", "O que você quer fazer?..", "ماذا تريد أن تفعل؟..",
            "आप क्या करना चाहते हैं?..", "আপনি কী করতে চান?..", "آپ کیا کرنا چاہتے ہیں؟..", "您想做什么？..")
        Add("Проверить, всё ли работает",
            "Check that everything works", "Перевірити, чи все працює", "Prüfen, ob alles funktioniert", "Verifica che tutto funzioni",
            "Comprobar que todo funciona", "Vérifier que tout fonctionne", "Verificar se tudo funciona", "التحقق من أن كل شيء يعمل",
            "जाँचें कि सब कुछ काम कर रहा है", "সবকিছু কাজ করছে কি না যাচাই করুন", "جانچیں کہ سب کچھ کام کر رہا ہے", "检查一切是否正常")
    End Sub
End Class
