Option Strict On
' Columns: Russian key, en, uk, de, it, es, fr, pt, ar, hi, bn, ur, zh.
Partial Public NotInheritable Class Localization
    ' FMSWIN-0803: `exchange ask` / `exchange ask-cancel` CLI text across all 13 UI languages.
    Private Shared Sub AddPhoneQuestionStrings()
        Add("Ответ с устройства {0}: {1}",
            "Answer from {0}: {1}", "Відповідь із пристрою {0}: {1}", "Antwort von {0}: {1}", "Risposta da {0}: {1}",
            "Respuesta de {0}: {1}", "Réponse de {0} : {1}", "Resposta de {0}: {1}", "الإجابة من {0}: {1}",
            "{0} से उत्तर: {1}", "{0} থেকে উত্তর: {1}", "{0} سے جواب: {1}", "来自 {0} 的回答：{1}")
        Add("Ответа нет, взят ответ по умолчанию: {0}",
            "No answer came; the default answer is used: {0}", "Відповіді немає, взято відповідь за замовчуванням: {0}",
            "Keine Antwort; die Standardantwort gilt: {0}", "Nessuna risposta; si usa la risposta predefinita: {0}",
            "No hubo respuesta; se usa la respuesta predeterminada: {0}", "Aucune réponse ; la réponse par défaut est utilisée : {0}",
            "Nenhuma resposta; foi usada a resposta padrão: {0}", "لم تصل إجابة؛ تُستخدم الإجابة الافتراضية: {0}",
            "कोई उत्तर नहीं आया; डिफ़ॉल्ट उत्तर लिया गया: {0}", "কোনো উত্তর আসেনি; ডিফল্ট উত্তর নেওয়া হয়েছে: {0}",
            "کوئی جواب نہیں آیا؛ طے شدہ جواب لیا گیا: {0}", "没有回答，已采用默认回答：{0}")
        Add("Вопрос отозван.",
            "The question was withdrawn.", "Запитання відкликано.", "Die Frage wurde zurückgezogen.", "La domanda è stata ritirata.",
            "La pregunta fue retirada.", "La question a été retirée.", "A pergunta foi retirada.", "تم سحب السؤال.",
            "प्रश्न वापस ले लिया गया।", "প্রশ্নটি প্রত্যাহার করা হয়েছে।", "سوال واپس لے لیا گیا۔", "问题已撤回。")
        Add("Ни одно из устройств не удалось спросить.",
            "None of the devices could be asked.", "Жоден із пристроїв не вдалося запитати.", "Keines der Geräte konnte gefragt werden.",
            "Non è stato possibile chiedere a nessuno dei dispositivi.", "No se pudo preguntar a ninguno de los dispositivos.",
            "Aucun des appareils n'a pu être interrogé.", "Não foi possível perguntar a nenhum dos dispositivos.",
            "تعذّر توجيه السؤال إلى أي من الأجهزة.", "किसी भी डिवाइस से पूछा नहीं जा सका।", "কোনো ডিভাইসকেই জিজ্ঞাসা করা যায়নি।",
            "کسی بھی آلے سے پوچھا نہیں جا سکا۔", "无法向任何设备提问。")
        Add("Вопрос {0} ещё ждёт ответа.",
            "Question {0} is still waiting for an answer.", "Запитання {0} ще чекає на відповідь.", "Frage {0} wartet noch auf eine Antwort.",
            "La domanda {0} è ancora in attesa di risposta.", "La pregunta {0} aún espera respuesta.", "La question {0} attend encore une réponse.",
            "A pergunta {0} ainda está aguardando resposta.", "السؤال {0} لا يزال ينتظر إجابة.", "प्रश्न {0} अभी भी उत्तर की प्रतीक्षा में है।",
            "প্রশ্ন {0} এখনও উত্তরের অপেক্ষায় আছে।", "سوال {0} ابھی جواب کا منتظر ہے۔", "问题 {0} 仍在等待回答。")
        Add("Нет ожидающего вопроса с номером {0}.",
            "No question {0} is waiting.", "Немає запитання {0}, що очікує.", "Keine wartende Frage {0}.", "Nessuna domanda {0} in attesa.",
            "No hay ninguna pregunta {0} en espera.", "Aucune question {0} en attente.", "Nenhuma pergunta {0} está aguardando.",
            "لا يوجد سؤال {0} في الانتظار.", "कोई प्रश्न {0} प्रतीक्षा में नहीं है।", "কোনো প্রশ্ন {0} অপেক্ষায় নেই।",
            "کوئی سوال {0} منتظر نہیں ہے۔", "没有等待中的问题 {0}。")
    End Sub
End Class
