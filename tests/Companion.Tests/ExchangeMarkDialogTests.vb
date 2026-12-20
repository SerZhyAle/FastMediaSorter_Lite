Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text.RegularExpressions
Imports System.Windows.Forms
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>Spec 248 acceptance 4 for the Share Manager: no source bypasses the shared exchange-mark helper
''' or puts the exchange artwork on a form icon.</summary>
<Collection(UiLanguageCollection.Name)>
Public Class ExchangeMarkDialogTests

    ''' <summary>The title bar belongs to the form icon, which stays the product's own (Q248-2, rule 12): the mark is in the
    ''' body, so no source sets a form icon from the exchange artwork.</summary>
    <Fact>
    Public Sub No_source_sets_a_form_icon_from_the_exchange_artwork()
        Dim pattern As New Regex("\.Icon\s*=[^\r\n]*(exchange-mark|ExchangeMark|exchange-server\.ico)", RegexOptions.IgnoreCase)
        Dim offenders As List(Of String) = SourcesUnderSrc().Where(Function(p) pattern.IsMatch(File.ReadAllText(p))).ToList()
        Assert.True(offenders.Count = 0, "A form icon must not be the exchange artwork: " & String.Join(", ", offenders.Select(Function(p) Path.GetFileName(p))))
    End Sub

    ''' <summary>The artwork has one way in: the shared helper (pictures and accessible name) and the glyph renderer (the
    ''' one-tone glyph of a control whose own text is its name). A source that opens the files itself would draw a picture
    ''' nothing names.</summary>
    <Fact>
    Public Sub Only_the_shared_helper_and_the_glyph_path_open_the_exchange_artwork()
        Dim allowed As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"ExchangeMark.vb", "GlyphRenderer.vb", "GlyphCatalog.vb", "IconMap.vb", "TrayContext.vb", "KitHostProgram.vb"}
        Dim offenders As List(Of String) = SourcesUnderSrc().
            Where(Function(p) Not allowed.Contains(Path.GetFileName(p))).
            Where(Function(p) File.ReadAllText(p).Contains("exchange-mark/", StringComparison.Ordinal)).
            Select(Function(p) Path.GetFileName(p)).ToList()
        Assert.True(offenders.Count = 0, "These sources open the exchange artwork without the helper: " & String.Join(", ", offenders))
    End Sub

    Private Shared Function SourcesUnderSrc() As IEnumerable(Of String)
        Dim sep As String = Path.DirectorySeparatorChar
        Return Directory.EnumerateFiles(Path.Combine(ExchangeTestSupport.RepoRoot(), "src"), "*.vb", SearchOption.AllDirectories).
            Where(Function(p) Not p.Contains(sep & "obj" & sep, StringComparison.OrdinalIgnoreCase) AndAlso
                              Not p.Contains(sep & "bin" & sep, StringComparison.OrdinalIgnoreCase))
    End Function
End Class
