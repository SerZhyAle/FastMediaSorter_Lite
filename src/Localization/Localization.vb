Option Strict On

Imports System.Collections.Generic
Imports System.Globalization

''' <summary>
''' The single localization layer for the viewer: main window, settings window and
''' every dialog.
'''
''' The key is the <b>Russian</b> source string, so call sites keep reading like plain
''' text and no resource-id indirection is needed; the value is one translation per
''' supported language. Adding a language means one column here instead of a ternary
''' in every file - which is exactly why the old
''' <c>If(Is_Russian_Language, "рус", "eng")</c> pattern is being replaced.
'''
''' See docs/specifications/013_SPECIFICATION_THIRTEEN_UI_LANGUAGES.md §2.
'''
''' A key with no entry returns the Russian source unchanged: a new string is visible
''' but never crashes and never shows MISSING_KEY_42. LocalizationParityTests is what
''' turns that soft failure into a hard one at build time.
''' </summary>
Partial Public NotInheritable Class Localization

    Private Sub New()
    End Sub

    ''' <summary>
    ''' ISO 639-1 codes of the shipped UI languages. Index 0 is Russian - the KEY
    ''' language of the table, not a translation.
    '''
    ''' The x86/net48 fallback ships RU/EN only. Two reasons, and the second is
    ''' technical: the maintenance policy (CLAUDE.md) adds no features to that build,
    ''' and Nirmala UI - which draws Devanagari and Bengali - only arrived in
    ''' Windows 8, so on the Windows 7 machines that exe exists for, Hindi and Bengali
    ''' would render as boxes. Promising a language that cannot be read is worse than
    ''' not offering it.
    ''' </summary>
#If NETFRAMEWORK Then
    Public Shared ReadOnly Codes As String() = {"ru", "en"}
    Public Shared ReadOnly Names As String() = {"Русский", "English"}
    Public Shared ReadOnly RightToLeftByCode As Boolean() = {False, False}
#Else
    Public Shared ReadOnly Codes As String() = {
        "ru", "en", "uk", "de", "it", "es", "fr", "pt", "ar", "hi", "bn", "ur", "zh"}

    ''' <summary>Endonyms - each language names itself, in the same order as Codes.</summary>
    Public Shared ReadOnly Names As String() = {
        "Русский", "English", "Українська", "Deutsch", "Italiano", "Español", "Français",
        "Português", "العربية", "हिन्दी", "বাংলা", "اردو", "中文"}

    ''' <summary>
    ''' Writing direction, declared once beside the language and in the same order as Codes
    ''' (APP-BEHAVIOUR rule 8, ticket 028 Ф-7): every window reads it through
    ''' IsRightToLeft, and LocalizationParityTests compares it with the list of scripts that
    ''' are written right to left, so a fourteenth language cannot arrive without an answer.
    ''' </summary>
    Public Shared ReadOnly RightToLeftByCode As Boolean() = {
        False, False, False, False, False, False, False,
        False, True, False, False, True, False}
#End If

    ''' <summary>Index of English inside Codes - the fallback when a translation is empty.</summary>
    Private Const English As Integer = 1

    ''' <summary>
    ''' Russian source string -> one translation per language, EXCLUDING Russian
    ''' (index 0 is the key itself), so Values(i - 1) is the language at Codes(i).
    ''' Ordinal comparison: the keys are exact literals copied from the call sites.
    ''' </summary>
    Private Shared ReadOnly Map As New Dictionary(Of String, String())(StringComparer.Ordinal)

    Private Shared _currentCode As String = "en"

    Shared Sub New()
        ' Supplied by Localization.Registry.vb. A project that forgets to compile the
        ' registry partial fails here with BC30451 - the good kind of failure.
        RegisterStrings()
    End Sub

    ''' <summary>Every registered key with its translations - used by the parity test.</summary>
    Friend Shared ReadOnly Property All As IEnumerable(Of KeyValuePair(Of String, String()))
        Get
            Return Map
        End Get
    End Property

#If Not NETFRAMEWORK Then
    Public Shared Event CodeChanged As EventHandler
#End If

    ''' <summary>
    ''' The active UI language as an ISO code. Setting it to something this build does
    ''' not ship falls back to English rather than throwing - a registry value written
    ''' by a newer version must not stop an older exe from starting.
    ''' </summary>
    Public Shared Property CurrentCode As String
        Get
            Return _currentCode
        End Get
        Set(value As String)
#If NETFRAMEWORK Then
            _currentCode = Normalize(value)
#Else
            Dim before As String = _currentCode
            _currentCode = Normalize(value)
            If Not String.Equals(before, _currentCode, StringComparison.Ordinal) Then
                RaiseEvent CodeChanged(Nothing, EventArgs.Empty)
            End If
#End If
        End Set
    End Property

    ''' <summary>Index of the active language inside Codes.</summary>
    Public Shared ReadOnly Property CurrentIndex As Integer
        Get
            Return IndexOf(_currentCode)
        End Get
    End Property

    ''' <summary>The active language's endonym, for the picker and the settings combo.</summary>
    Public Shared ReadOnly Property CurrentName As String
        Get
            Return Names(CurrentIndex)
        End Get
    End Property

    Public Shared Function IndexOf(code As String) As Integer
        If code Is Nothing Then Return English
        For i = 0 To Codes.Length - 1
            If String.Equals(Codes(i), code, StringComparison.OrdinalIgnoreCase) Then Return i
        Next
        Return English
    End Function

    ''' <summary>A code this build ships, or "en".</summary>
    Public Shared Function Normalize(code As String) As String
        Return Codes(IndexOf(code))
    End Function

    ''' <summary>
    ''' Translate a Russian source string.
    '''
    ''' An unknown key returns the source unchanged; a language whose translation is
    ''' empty falls back to English rather than showing Russian to, say, a German user.
    ''' </summary>
    Public Shared Function T(ru As String) As String
        If ru Is Nothing OrElse ru.Length = 0 Then Return ru
        Dim index = CurrentIndex
        If index = 0 Then Return ru

        Dim values As String() = Nothing
        If Not Map.TryGetValue(ru, values) Then Return ru

        Dim value = values(index - 1)
        If value.Length = 0 Then value = values(English - 1)
        Return If(value.Length = 0, ru, value)
    End Function

    ''' <summary>
    ''' Translate and substitute. Every string that carries a runtime value goes through
    ''' here rather than through concatenation: word order differs per language, and in
    ''' Arabic and Urdu so does direction, so "Файл занят: " &amp; name cannot be translated
    ''' correctly - "Файл занят: {0}" can.
    ''' </summary>
    Public Shared Function TF(ru As String, ParamArray args As Object()) As String
        Return SafeFormat(T(ru), args)
    End Function

    ''' <summary>
    ''' String.Format that cannot throw (APP-BEHAVIOUR rule 7). These strings are formatted
    ''' inside event handlers, so an exception here is not a bad message - it is a handler
    ''' abandoned half-way (Application.ThreadException logs it and keeps the loop running,
    ''' 053 F-15). Each shortfall degrades instead:
    ''' a missing argument renders blank, an unparseable template renders itself.
    '''
    ''' The earlier fallback re-formatted the Russian source with the same arguments,
    ''' outside any Try - so a call site passing too few arguments threw from the
    ''' fallback as well.
    ''' </summary>
    Friend Shared Function SafeFormat(pattern As String, args As Object()) As String
        If pattern Is Nothing Then Return String.Empty
        If args Is Nothing Then args = New Object() {}
        Try
            Return String.Format(CultureInfo.CurrentCulture, pattern, args)
        Catch ex As FormatException
        End Try

        ' Pad the arguments up to the highest index the template names, so a
        ' placeholder with no argument renders as an empty string.
        ' An index past 99 is a mangled template, not a real placeholder.
        Dim highest = HighestPlaceholder(pattern)
        If highest >= args.Length AndAlso highest < 100 Then
            Dim padded(highest) As Object
            Array.Copy(args, padded, args.Length)
            For i = args.Length To highest
                padded(i) = String.Empty
            Next
            Try
                Return String.Format(CultureInfo.CurrentCulture, pattern, padded)
            Catch ex As FormatException
            End Try
        End If

        ' The template itself does not parse (a mangled brace, a bad format item).
        Return pattern
    End Function

    ''' <summary>
    ''' The highest {n} index in a composite-format template, or -1. Escaped braces are
    ''' skipped; anything malformed simply stops contributing - the caller falls back to
    ''' the template, so this never has to be a validating parser.
    ''' </summary>
    Friend Shared Function HighestPlaceholder(pattern As String) As Integer
        Dim highest = -1
        Dim i = 0
        While i < pattern.Length
            Dim c = pattern(i)
            If c = "{"c Then
                If i + 1 < pattern.Length AndAlso pattern(i + 1) = "{"c Then
                    i += 2
                    Continue While
                End If
                Dim j = i + 1
                Dim value = 0
                Dim digits = 0
                While j < pattern.Length AndAlso Char.IsDigit(pattern(j)) AndAlso digits < 6
                    value = value * 10 + AscW(pattern(j)) - AscW("0"c)
                    digits += 1
                    j += 1
                End While
                If digits > 0 AndAlso value > highest Then highest = value
                i = j
            Else
                i += 1
            End If
        End While
        Return highest
    End Function

    ''' <summary>Whether the active language is written right to left (Arabic and Urdu
    ''' today) - read from RightToLeftByCode, never from a list of codes here.</summary>
    Public Shared Function IsRightToLeft() As Boolean
        Dim index = CurrentIndex
        Return index >= 0 AndAlso index < RightToLeftByCode.Length AndAlso RightToLeftByCode(index)
    End Function

    ''' <summary>A value that always reads left to right (a path, a file name, an address, a number with a unit),
    ''' made safe to place inside a line of a right-to-left language. In Arabic or Urdu the bidi algorithm gives a
    ''' neutral character at the edge of such a value (the "\\" of a share, a trailing "/") the paragraph
    ''' direction, so it lands at the wrong end, and a Latin segment beside an Arabic folder name swaps places with it.
    ''' The value is wrapped in an LRE..PDF embedding, which GDI, Uniscribe and the common controls honour; the
    ''' isolate pair U+2066..U+2069 is NOT used, since TextRenderer draws it as two boxes, and a bare U+200E mark
    ''' fixes only the edges. Any other language gets the value back untouched. Text that leaves the window
    ''' (the clipboard) goes through <see cref="PlainValue"/>.</summary>
    Public Shared Function LtrValue(value As String) As String
        If String.IsNullOrEmpty(value) OrElse Not IsRightToLeft() Then Return value
        Return ChrW(&H202A) & value & ChrW(&H202C)
    End Function

    ''' <summary>The text with the embedding marks of <see cref="LtrValue"/> taken off again.</summary>
    Public Shared Function PlainValue(text As String) As String
        If String.IsNullOrEmpty(text) Then Return text
        Return text.Replace(ChrW(&H202A), "").Replace(ChrW(&H202C), "")
    End Function

    ''' <summary>
    ''' UI font family for a script the app's default font does not cover, or Nothing
    ''' when the default is fine.
    '''
    ''' Note this app is NOT on Segoe UI: ApplyApplicationDefaults pins
    ''' "Microsoft Sans Serif" 8.25 to keep the pixel-tuned Designer layout identical to
    ''' the net48 reference build. Microsoft Sans Serif has no Arabic, so unlike other
    ''' WinForms apps we must override for ar/ur as well as for the Indic and CJK scripts.
    ''' </summary>
    Public Shared Function FontFamily() As String
        Select Case _currentCode
            Case "hi", "bn" : Return "Nirmala UI"          ' Windows 8+
            Case "zh" : Return "Microsoft YaHei UI"
            Case "ar", "ur" : Return "Segoe UI"            ' naskh; Urdu Typesetting is not a UI font
            Case Else : Return Nothing
        End Select
    End Function

    ''' <summary>
    ''' Multiplier for fixed control widths. German, French, Spanish, Portuguese and
    ''' Italian run visibly longer than Russian for the same phrase, and the Indic
    ''' scripts need more room per glyph cluster.
    ''' </summary>
    Public Shared Function WidthScale() As Single
        Select Case _currentCode
            Case "de", "fr", "es", "pt", "it" : Return 1.15F
            Case "hi", "bn" : Return 1.1F
            Case "ar", "ur" : Return 1.05F
            Case Else : Return 1.0F
        End Select
    End Function

    ''' <summary>A fixed pixel width scaled for the active language.</summary>
    Public Shared Function Scaled(width As Integer) As Integer
        Return CInt(Math.Round(width * WidthScale()))
    End Function

    ''' <summary>
    ''' UI language for a fresh install (nothing saved yet): the language Windows' own
    ''' interface is in, when this build is translated into it - otherwise English,
    ''' never Russian (Russian is only the translation table's source language).
    '''
    ''' The user's DISPLAY language comes first (CurrentUICulture) and the language
    ''' Windows was installed in (InstalledUICulture) only after it: someone who
    ''' installed an English Windows and then switched the display language to German
    ''' is reading a German desktop, and that is what "the OS language" means to them.
    ''' Regional variants resolve to their language, so de-AT, pt-BR and zh-Hans-CN all
    ''' find their translation.
    ''' </summary>
    Public Shared Function DefaultCode() As String
        Try
            Dim ui = CultureInfo.CurrentUICulture
            Dim match = MatchCulture(ui)
            If match IsNot Nothing Then Return match

            match = MatchCulture(CultureInfo.InstalledUICulture)
            If match IsNot Nothing Then Return match
        Catch
            ' Culture probing can fail in a restricted configuration; English is the
            ' broader audience.
        End Try
        Return "en"
    End Function

    ''' <summary>The shipped code for a culture, or Nothing when there is no translation.</summary>
    Friend Shared Function MatchCulture(culture As CultureInfo) As String
        If culture Is Nothing OrElse culture.Name.Length = 0 Then Return Nothing
        Dim two = culture.TwoLetterISOLanguageName
        For i = 0 To Codes.Length - 1
            If String.Equals(Codes(i), two, StringComparison.OrdinalIgnoreCase) Then Return Codes(i)
        Next
        Return Nothing
    End Function

    ''' <summary>
    ''' Register one source string with its twelve translations, in Codes order after
    ''' Russian. Called only from the Localization.*.vb string tables.
    ''' </summary>
    Friend Shared Sub Add(ru As String, en As String, uk As String, de As String, it As String,
                          es As String, fr As String, pt As String, ar As String, hi As String,
                          bn As String, ur As String, zh As String)
        Register(ru, New String() {en, uk, de, it, es, fr, pt, ar, hi, bn, ur, zh})
    End Sub

    Private Shared ReadOnly duplicateKeysList As New List(Of String)()

    ''' <summary>
    ''' Keys registered more than once. A second registration used to replace the first
    ''' silently - registration order decided which translation survived, and the parity
    ''' tests, iterating the finished dictionary, could not see it (053 F-19). Recorded,
    ''' not thrown: a duplicate must fail a test, never the start of a shipped exe.
    ''' </summary>
    Friend Shared ReadOnly Property DuplicateKeys As IReadOnlyList(Of String)
        Get
            Return duplicateKeysList
        End Get
    End Property

    Private Shared Sub Register(key As String, values As String())
        If Map.ContainsKey(key) Then duplicateKeysList.Add(key.Replace(ContextSeparator, "|"c))
        Map(key) = values
    End Sub

    ' ---------------------------------------------------------------- context ----
    ' Three Russian strings are genuinely two different things and already had two
    ' different English texts before this layer existed:
    '     "Загрузка: "            -> "Loading: "            (a file) / "Pulling: " (an Ollama model)
    '     "Перевод"               -> "Translate"            (button) / "Translation" (settings heading)
    '     "Подтверждение удаления"-> "Deletion Confirmation" / "Deletion.."
    ' A plain Russian-keyed dictionary would silently keep whichever was registered
    ' last and quietly change one of the two call sites. A context qualifier - the
    ' same idea as gettext's msgctxt - keeps them apart, and the parity test proves
    ' no other key needs one.

    ''' <summary>Separator between context and key. Never appears in UI text.</summary>
    Private Const ContextSeparator As Char = ChrW(1)

    ''' <summary>Register a translation that only applies in a particular context.</summary>
    Friend Shared Sub AddC(context As String, ru As String, en As String, uk As String, de As String,
                           it As String, es As String, fr As String, pt As String, ar As String,
                           hi As String, bn As String, ur As String, zh As String)
        Register(context & ContextSeparator & ru, New String() {en, uk, de, it, es, fr, pt, ar, hi, bn, ur, zh})
    End Sub

    ''' <summary>
    ''' Translate within a context, falling back to the context-free entry and then to
    ''' the Russian source - so removing a context never breaks a call site.
    ''' </summary>
    Public Shared Function TC(context As String, ru As String) As String
        If ru Is Nothing OrElse ru.Length = 0 Then Return ru
        Dim index = CurrentIndex
        If index = 0 Then Return ru

        Dim values As String() = Nothing
        If Map.TryGetValue(context & ContextSeparator & ru, values) Then
            Dim scoped = values(index - 1)
            If scoped.Length = 0 Then scoped = values(English - 1)
            If scoped.Length > 0 Then Return scoped
        End If
        Return T(ru)
    End Function

    ''' <summary>Resolves the 0-based index inside <see cref="Codes"/> for a BCP-47 language tag (falling back to English).</summary>
    Private Shared Function ResolveLanguageIndex(langTag As String) As Integer
        If String.IsNullOrWhiteSpace(langTag) Then Return English
        Dim trimmed As String = langTag.Trim()
        Dim idx As Integer = IndexOf(trimmed)
        If idx <> English OrElse String.Equals(trimmed, "en", StringComparison.OrdinalIgnoreCase) Then Return idx
        Dim sep As Integer = trimmed.IndexOfAny(New Char() {"-"c, "_"c})
        If sep > 0 Then Return IndexOf(trimmed.Substring(0, sep))
        Return English
    End Function

    ''' <summary>Translates a Russian source string for the given language tag without changing <see cref="CurrentCode"/>.</summary>
    Public Shared Function TFor(langTag As String, ru As String) As String
        If ru Is Nothing OrElse ru.Length = 0 Then Return ru
        Dim index As Integer = ResolveLanguageIndex(langTag)
        If index = 0 Then Return ru
        Dim values As String() = Nothing
        If Not Map.TryGetValue(ru, values) Then Return ru
        Dim value As String = values(index - 1)
        If value.Length = 0 Then value = values(English - 1)
        Return If(value.Length = 0, ru, value)
    End Function

    ''' <summary>Translates within a context for the given language tag without changing <see cref="CurrentCode"/>.</summary>
    Public Shared Function TCFor(langTag As String, context As String, ru As String) As String
        If ru Is Nothing OrElse ru.Length = 0 Then Return ru
        Dim index As Integer = ResolveLanguageIndex(langTag)
        If index = 0 Then Return ru
        Dim values As String() = Nothing
        If Map.TryGetValue(context & ContextSeparator & ru, values) Then
            Dim scoped As String = values(index - 1)
            If scoped.Length = 0 Then scoped = values(English - 1)
            If scoped.Length > 0 Then Return scoped
        End If
        Return TFor(langTag, ru)
    End Function

End Class
