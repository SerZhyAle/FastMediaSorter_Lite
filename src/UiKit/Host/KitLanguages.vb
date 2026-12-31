Imports System.Collections.ObjectModel
Imports System.Globalization

Namespace Host

    ''' <summary>Metadata for the 13 portfolio UI languages shipped by Sza.UiKit defaults:
    ''' ISO 639-1 codes, endonyms (APP-SETTINGS rule 5, never flags), right-to-left flags,
    ''' script fallback fonts, and culture resolution (pt -> pt-BR).</summary>
    Public NotInheritable Class KitLanguages

        Private Const EnglishIndex As Integer = 1

        Private Shared ReadOnly _codes As IReadOnlyList(Of String) = New ReadOnlyCollection(Of String)(New String() {
            "ru", "en", "uk", "de", "it", "es", "fr", "pt", "ar", "hi", "bn", "ur", "zh"
        })

        ' Cyrillic endonyms are built from Unicode code points to keep Sza.UiKit sources S1-neutral.
        Private Shared ReadOnly _names As IReadOnlyList(Of String) = New ReadOnlyCollection(Of String)(New String() {
            FromCodePoints(&H420, &H443, &H441, &H441, &H43A, &H438, &H439),
            "English",
            FromCodePoints(&H423, &H43A, &H440, &H430, &H457, &H43D, &H441, &H44C, &H43A, &H430),
            "Deutsch", "Italiano", "Español", "Français",
            "Português", "العربية", "हिन्दी", "বাংলা", "اردو", "中文"
        })

        Private Shared ReadOnly _rightToLeft As IReadOnlyList(Of Boolean) = New ReadOnlyCollection(Of Boolean)(New Boolean() {
            False, False, False, False, False, False, False,
            False, True, False, False, True, False
        })

        Private Sub New()
        End Sub

        Private Shared Function FromCodePoints(ParamArray codePoints As Integer()) As String
            Dim chars(codePoints.Length - 1) As Char
            For i As Integer = 0 To codePoints.Length - 1
                chars(i) = ChrW(codePoints(i))
            Next
            Return New String(chars)
        End Function

        ''' <summary>The 13 shipped ISO 639-1 language codes.</summary>
        Public Shared ReadOnly Property Codes As IReadOnlyList(Of String)
            Get
                Return _codes
            End Get
        End Property

        ''' <summary>Endonyms in the same order as <see cref="Codes"/>.</summary>
        Public Shared ReadOnly Property Names As IReadOnlyList(Of String)
            Get
                Return _names
            End Get
        End Property

        ''' <summary>Right-to-left flags in the same order as <see cref="Codes"/>.</summary>
        Public Shared ReadOnly Property RightToLeftByCode As IReadOnlyList(Of Boolean)
            Get
                Return _rightToLeft
            End Get
        End Property

        ''' <summary>Index inside <see cref="Codes"/>, falling back to English (1) when unknown.</summary>
        Public Shared Function IndexOf(code As String) As Integer
            If String.IsNullOrWhiteSpace(code) Then Return EnglishIndex
            Dim trimmed As String = code.Trim()
            For i As Integer = 0 To _codes.Count - 1
                If String.Equals(_codes(i), trimmed, StringComparison.OrdinalIgnoreCase) Then
                    Return i
                End If
            Next
            Dim dash As Integer = trimmed.IndexOf("-"c)
            If dash > 0 Then
                Dim primary As String = trimmed.Substring(0, dash)
                For i As Integer = 0 To _codes.Count - 1
                    If String.Equals(_codes(i), primary, StringComparison.OrdinalIgnoreCase) Then
                        Return i
                    End If
                Next
            End If
            Return EnglishIndex
        End Function

        ''' <summary>Returns a shipped ISO code or "en" when the code is missing or unsupported.</summary>
        Public Shared Function Normalize(code As String) As String
            Return _codes(IndexOf(code))
        End Function

        ''' <summary>Returns the endonym for the language code (falls back to English).</summary>
        Public Shared Function NameOfCode(code As String) As String
            Return _names(IndexOf(code))
        End Function

        ''' <summary>True for right-to-left languages (Arabic and Urdu).</summary>
        Public Shared Function IsRightToLeft(code As String) As Boolean
            Dim idx As Integer = IndexOf(code)
            Return idx >= 0 AndAlso idx < _rightToLeft.Count AndAlso _rightToLeft(idx)
        End Function

        ''' <summary>Recommended UI font family for scripts that need an explicit fallback, or Nothing.</summary>
        Public Shared Function FontFamilyFor(code As String) As String
            Select Case Normalize(code)
                Case "hi", "bn" : Return "Nirmala UI"
                Case "zh" : Return "Microsoft YaHei UI"
                Case "ar", "ur" : Return "Segoe UI"
                Case Else : Return Nothing
            End Select
        End Function

        ''' <summary>CultureInfo for the code; maps "pt" to Brazilian Portuguese ("pt-BR").</summary>
        Public Shared Function CultureFor(code As String) As CultureInfo
            Dim normalized As String = Normalize(code)
            Dim tag As String = If(String.Equals(normalized, "pt", StringComparison.Ordinal), "pt-BR", normalized)
            Try
                Return CultureInfo.GetCultureInfo(tag)
            Catch
                Return CultureInfo.InvariantCulture
            End Try
        End Function

        ''' <summary>Matches the active OS display culture (then installed UI culture) to a shipped code, or "en".</summary>
        Public Shared Function DefaultCode() As String
            Try
                Return DefaultCode(CultureInfo.CurrentUICulture, CultureInfo.InstalledUICulture)
            Catch
                Return "en"
            End Try
        End Function

        ''' <summary>Matches <paramref name="uiCulture"/> then <paramref name="installedCulture"/> to a shipped code, or "en".</summary>
        Public Shared Function DefaultCode(uiCulture As CultureInfo, installedCulture As CultureInfo) As String
            Dim match As String = MatchCulture(uiCulture)
            If match IsNot Nothing Then Return match
            match = MatchCulture(installedCulture)
            If match IsNot Nothing Then Return match
            Return "en"
        End Function

        ''' <summary>Returns the shipped code for <paramref name="culture"/>, or Nothing when unsupported.</summary>
        Public Shared Function MatchCulture(culture As CultureInfo) As String
            If culture Is Nothing OrElse String.IsNullOrEmpty(culture.Name) Then Return Nothing
            Dim two As String = culture.TwoLetterISOLanguageName
            For i As Integer = 0 To _codes.Count - 1
                If String.Equals(_codes(i), two, StringComparison.OrdinalIgnoreCase) Then
                    Return _codes(i)
                End If
            Next
            Return Nothing
        End Function

    End Class

End Namespace
