Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

' FMSWIN-0942 (FMSWIN-0927 P2). The scheduled-operations library carries its own words: the scheduled and the remote
' schedule tables (13 columns, the Russian source string is the key, as in every table of the SZA programs) and the few
' rows of other tables its engine calls. The library's Localization shim looks a key up here in the host's UI language
' (IScheduledKitHost.UiLanguage); a host program with a string layer of its own imports Rows into it once, so its windows
' read the same keys without a second copy (the Share Manager: Localization.AddScheduledKitStrings).

''' <summary>The string table of the scheduled-operations library.</summary>
Partial Friend NotInheritable Class ScheduledKitStrings

    ''' <summary>The column order of a row: the Russian key, then the twelve translations.</summary>
    Friend Shared ReadOnly Codes As String() = {"ru", "en", "uk", "de", "it", "es", "fr", "pt", "ar", "hi", "bn", "ur", "zh"}

    Private Const EnglishColumn As Integer = 1

    Private Shared ReadOnly _rows As New List(Of String())()
    Private Shared ReadOnly _map As New Dictionary(Of String, String())(StringComparer.Ordinal)
    Private Shared ReadOnly _duplicates As New List(Of String)()

    Shared Sub New()
        ' The order is the order the Share Manager registered these tables in before they moved.
        AddScheduledStrings()
        AddRemoteScheduleStrings()
        AddEngineSharedStrings()
        AddCommandStrings()
        AddServiceStrings()
    End Sub

    Private Sub New()
    End Sub

    ''' <summary>Every row in registration order: the Russian key, then en, uk, de, it, es, fr, pt, ar, hi, bn, ur, zh.</summary>
    Friend Shared ReadOnly Property Rows As IReadOnlyList(Of String())
        Get
            Return _rows
        End Get
    End Property

    ''' <summary>Keys registered more than once inside this table (the later row wins, as in the host's layer).</summary>
    Friend Shared ReadOnly Property DuplicateKeys As IReadOnlyList(Of String)
        Get
            Return _duplicates
        End Get
    End Property

    ''' <summary>True when the key has a row here.</summary>
    Friend Shared Function Contains(key As String) As Boolean
        Return key IsNot Nothing AndAlso _map.ContainsKey(key)
    End Function

    ''' <summary>The key in the language <paramref name="code"/>: an unknown key or Russian returns the key itself, an empty
    ''' translation falls back to English, and a language this table does not have is English.</summary>
    Friend Shared Function Lookup(key As String, code As String) As String
        If String.IsNullOrEmpty(key) Then Return key
        Dim column As Integer = ColumnOf(code)
        If column = 0 Then Return key
        Dim row As String() = Nothing
        If Not _map.TryGetValue(key, row) Then Return key
        Dim value As String = row(column)
        If String.IsNullOrEmpty(value) Then value = row(EnglishColumn)
        Return If(String.IsNullOrEmpty(value), key, value)
    End Function

    ''' <summary>The column of a language code; English for an empty or unknown code.</summary>
    Friend Shared Function ColumnOf(code As String) As Integer
        If String.IsNullOrWhiteSpace(code) Then Return EnglishColumn
        Dim trimmed As String = code.Trim()
        For i As Integer = 0 To Codes.Length - 1
            If String.Equals(Codes(i), trimmed, StringComparison.OrdinalIgnoreCase) Then Return i
        Next
        Return EnglishColumn
    End Function

    Private Shared Sub Add(ru As String, en As String, uk As String, de As String, it As String,
                           es As String, fr As String, pt As String, ar As String, hi As String,
                           bn As String, ur As String, zh As String)
        Dim row As String() = {ru, en, uk, de, it, es, fr, pt, ar, hi, bn, ur, zh}
        If _map.ContainsKey(ru) Then _duplicates.Add(ru)
        _map(ru) = row
        _rows.Add(row)
    End Sub

End Class
