#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq

''' <summary>
''' The choice lists of the Documents drop-downs of the Settings window, moved from <c>Table_Form.Documents.vb</c>
''' (FMSWIN-0393 specs/21 slice 21-A2). Each member returns <c>(Id, Text)</c> pairs whose text is already localized;
''' a stored value that is none of the offered ones stays visible instead of silently turning into the first item.
''' Two members ask the system (voices, font families); both take the list as an optional argument so a caller that
''' cached it, or a test, avoids the second query. Whole-file mainline only.
''' </summary>
Friend NotInheritable Class DocumentChoiceLists

    Private Sub New()
    End Sub

    ''' <summary>The column-width stops: 0 is the whole window, the rest are characters per line.</summary>
    Friend Shared ReadOnly ColumnWidthStops As Integer() = {0, 40, 50, 60, 70, 80, 90, 100, 110, 120}

    ''' <summary>The installed font families, as the system lists them.</summary>
    Friend Shared Function InstalledFamilyNames() As List(Of String)
        Dim names As New List(Of String)()
        Using installed As New Drawing.Text.InstalledFontCollection()
            For Each family As Drawing.FontFamily In installed.Families
                names.Add(family.Name)
            Next
        End Using
        Return names
    End Function

    ''' <summary>The speech voices: «Как в системе» (empty id) first, then the installed voices, then the stored name
    ''' when it is none of them.</summary>
    Friend Shared Function Voices(stored As String, Optional installed As IEnumerable(Of String) = Nothing) As (Id As String, Text As String)()
        Dim list As New List(Of (Id As String, Text As String)) From {("", Localization.T("Как в системе"))}
        Dim names As String() = If(installed Is Nothing, DocumentSpeech.InstalledVoices(), installed.ToArray())
        For Each name As String In names
            list.Add((name, name))
        Next
        If Not String.IsNullOrEmpty(stored) AndAlso Not list.Any(Function(item) String.Equals(item.Id, stored, StringComparison.Ordinal)) Then
            list.Add((stored, stored))
        End If
        Return list.ToArray()
    End Function

    ''' <summary>The width stops («На всю ширину» for 0, otherwise «N симв.»); a stored width that is no stop (an
    ''' imported value) is added in order.</summary>
    Friend Shared Function ColumnWidths(stored As String) As (Id As String, Text As String)()
        Dim widths As New List(Of Integer)(ColumnWidthStops)
        Dim current As Integer
        If Integer.TryParse(stored, NumberStyles.Integer, CultureInfo.InvariantCulture, current) AndAlso Not widths.Contains(current) Then
            widths.Add(current)
            widths.Sort()
        End If
        Return widths.Select(Function(width) (width.ToString(CultureInfo.InvariantCulture),
            If(width = 0, Localization.T("На всю ширину"), Localization.TF("{0} симв.", width)))).ToArray()
    End Function

    ''' <summary>The installed families, then the stored name when it is none of them: an imported choice stays
    ''' visible instead of quietly turning into the first font.</summary>
    Friend Shared Function FontFamilies(stored As String, Optional installed As IEnumerable(Of String) = Nothing) As (Id As String, Text As String)()
        Dim names As New List(Of String)(If(installed, InstalledFamilyNames()))
        If Not names.Contains(stored) Then names.Insert(0, stored)
        Return names.Select(Function(name) (name, name)).ToArray()
    End Function

    ''' <summary>The fallback encoding of the text reader: «Системная (ANSI)» (code page 0), then the manual
    ''' candidates of the encoding detector.</summary>
    Friend Shared Function FallbackEncodings() As (Id As String, Text As String)()
        Dim list As New List(Of (Id As String, Text As String)) From {("0", Localization.T("Системная (ANSI)"))}
        For Each candidate As EncodingCandidate In TextEncodingDetector.ManualCandidates
            list.Add((candidate.CodePage.ToString(CultureInfo.InvariantCulture), candidate.Name))
        Next
        Return list.ToArray()
    End Function

    ''' <summary>The three generic families, then the stored name when it is none of them (an imported or earlier choice
    ''' must stay visible, not silently turn into «Как в документе»).</summary>
    Friend Shared Function HtmlFonts(stored As String) As (Id As String, Text As String)()
        Dim list As New List(Of (Id As String, Text As String)) From {
            ("authored", Localization.T("Как в документе")), ("serif", Localization.T("С засечками")),
            ("sans-serif", Localization.T("Без засечек")), ("monospace", Localization.T("Моноширинный"))}
        If Not list.Any(Function(item) String.Equals(item.Id, stored, StringComparison.Ordinal)) Then
            list.Add((stored, stored))
        End If
        Return list.ToArray()
    End Function

End Class
#End If
