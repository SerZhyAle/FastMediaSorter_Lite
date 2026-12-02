#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.IO
Imports Xunit

''' <summary>
''' Guards the theme-walk contract between ThemeApplier, DialogOptionRow and DialogLayout.
''' Per-window WinForms option-row checks retired with the old viewer dialogs in FMSWIN-0485.
''' </summary>
<Collection("LocalizationState")>
Public Class DialogOptionRowTests

    Private Shared Function FindSourceDirectory() As String
        Dim dir As DirectoryInfo = New DirectoryInfo(AppContext.BaseDirectory)
        While dir IsNot Nothing
            Dim candidate As String = Path.Combine(dir.FullName, "src")
            If File.Exists(Path.Combine(candidate, "Main_Form.Lifecycle.vb")) Then Return candidate
            dir = dir.Parent
        End While
        Throw New DirectoryNotFoundException("src was not found above the test output")
    End Function

    <Fact>
    Public Sub The_theme_walk_hands_a_dialog_row_to_the_option_row_palette()
        Dim source As String = File.ReadAllText(Path.Combine(FindSourceDirectory(), "Theming", "ThemeApplier.vb"))
        ' The walk knows only the seam (IThemedOptionRow), so it also compiles in the Share Manager; the row implements it.
        Assert.Contains("TryCast(c.Parent, IThemedOptionRow)", source, StringComparison.Ordinal)
        Assert.Contains("optionRow.ApplyThemePalette(palette)", source, StringComparison.Ordinal)
        Assert.Contains("Not optionRow.OwnsPalette", source, StringComparison.Ordinal)
        Dim row As String = File.ReadAllText(Path.Combine(FindSourceDirectory(), "DialogOptionRow.vb"))
        Assert.Contains("Implements IThemedOptionRow", row, StringComparison.Ordinal)
        Assert.Contains("DialogOptionRow.ApplyPalette(Me, palette)", row, StringComparison.Ordinal)
        Dim layout As String = File.ReadAllText(Path.Combine(FindSourceDirectory(), "DialogLayout.vb"))
        Assert.Contains("DialogOptionRow.IsRow(c)", layout, StringComparison.Ordinal)
    End Sub
End Class
#End If
