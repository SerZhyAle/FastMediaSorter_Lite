Option Strict On

Imports System.Collections.Generic
Imports System.Globalization

' FMSWIN-1629: the one sentence of the PROGRAM-STATE fact `shared`, published in every UI language at once, because the
' reader picks its own language. Label-and-number form, so no language needs plural rules.
Partial Public NotInheritable Class Localization

    Private Const ProgramStateKey As String = "Открыто папок: {0}, подключено устройств: {1}."

    Private Shared Sub AddProgramStateStrings()
        Add(ProgramStateKey,
            "Folders shared: {0}, devices connected: {1}.",
            "Відкрито папок: {0}, підключено пристроїв: {1}.",
            "Freigegebene Ordner: {0}, verbundene Geräte: {1}.",
            "Cartelle condivise: {0}, dispositivi collegati: {1}.",
            "Carpetas compartidas: {0}, dispositivos conectados: {1}.",
            "Dossiers partagés : {0}, appareils connectés : {1}.",
            "Pastas partilhadas: {0}, dispositivos ligados: {1}.",
            "المجلدات المشتركة: {0}، الأجهزة المتصلة: {1}.",
            "साझा फ़ोल्डर: {0}, जुड़े डिवाइस: {1}.",
            "শেয়ার করা ফোল্ডার: {0}, সংযুক্ত ডিভাইস: {1}।",
            "مشترکہ فولڈرز: {0}، منسلک آلات: {1}۔",
            "已共享文件夹:{0},已连接设备:{1}。")
    End Sub

    ''' <summary>Language code to sentence, for every language this program ships.</summary>
    Friend Shared Function ProgramStateSentences(folders As Integer, devices As Integer) As Dictionary(Of String, String)
        Dim result As New Dictionary(Of String, String)(StringComparer.Ordinal)
        For i As Integer = 0 To Codes.Length - 1
            Dim pattern As String = ProgramStateKey
            Dim values As String() = Nothing
            If i > 0 AndAlso Map.TryGetValue(ProgramStateKey, values) Then pattern = values(i - 1)
            result.Add(Codes(i), String.Format(CultureInfo.InvariantCulture, pattern, folders, devices))
        Next
        Return result
    End Function

End Class
