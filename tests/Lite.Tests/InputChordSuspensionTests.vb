#If Not NETFRAMEWORK Then
Option Strict On

Imports System.IO
Imports System.Linq
Imports System.Windows.Forms
Imports Xunit

''' <summary>
''' INPUT-CHORD 0.6 rule 6, the pair of cases a window owes when it stays outside the refusal list for its in-window
''' chords: while an editable control has the focus the suspension of the chord map is total (a bound chord reaches no
''' action and the control receives the key), and with none focused the same chord triggers its action. The first case
''' is a source read - no test project builds the viewer form - and the second asks the real map.
''' </summary>
Public Class InputChordSuspensionTests

    Private Const CustomDispatch As String = "TryHandleCustomHotkey("

    <Fact>
    Public Sub With_an_editable_control_focused_a_bound_chord_reaches_no_action_and_the_control_gets_the_key()
        Dim body As String = Body_Of("Main_Form.KeyboardInput.vb", "Public Sub KeybUse", "End Sub")
        Dim customAt As Integer = body.IndexOf(CustomDispatch, StringComparison.Ordinal)
        Dim boxAt As Integer = body.IndexOf("If folder_Box_Has_Keyboard Then", StringComparison.Ordinal)

        ' Every editable control is asked about before the user's map is.
        For Each gate As String In {"If PdfReaderOwnsInput(e) Then Return", "If EpubReaderOwnsInput(e) Then Return",
                                    "If HtmlViewOwnsInput(e) Then Return", "If TextEditorOwnsInput(e) Then Return",
                                    "If folder_Box_Has_Keyboard Then"}
            Dim at As Integer = body.IndexOf(gate, StringComparison.Ordinal)
            Assert.True(at >= 0 AndAlso at < customAt, gate & " must come before the custom map")
        Next

        ' The folder box: its branch ends the dispatch and never marks the key as taken.
        Dim branch As String = body.Substring(boxAt, body.LastIndexOf("Exit Sub", customAt, StringComparison.Ordinal) - boxAt)
        Assert.DoesNotContain("e.Handled", branch)
        Assert.DoesNotContain("SuppressKeyPress", branch)

        ' Total: the holds ahead of that branch leave the box alone. The fourth one is the help card, a layer the user
        ' raises with its own fixed key; a new hold here must exclude the box before this count moves.
        Assert.Contains("If (resource_Pending IsNot Nothing OrElse IsRemoteFolderLoading()) AndAlso Not (folder_Box_Has_Keyboard AndAlso e.KeyCode <> Keys.Escape) Then", body)
        Assert.Contains("If destructive_Press AndAlso IsAutoRepeatOf(e.KeyCode) AndAlso Not folder_Box_Has_Keyboard Then", body)
        Assert.Contains("Not (e.KeyCode <> Keys.Escape AndAlso folder_Box_Has_Keyboard)", body)
        Assert.Equal(4, body.Substring(0, boxAt).Split({"e.Handled = True"}, StringSplitOptions.None).Length - 1)

        ' The user's map has no second door.
        Dim calls As Integer = 0
        For Each sourcePath As String In Directory.GetFiles(SourceDir(), "Main_Form*.vb")
            Dim code As String = StripComments(File.ReadAllText(sourcePath)).Replace("Function " & CustomDispatch, "")
            calls += code.Split({CustomDispatch}, StringSplitOptions.None).Length - 1
        Next
        Assert.Equal(1, calls)

        ' The text editor: focus inside it ends the dispatch with the key untouched.
        Dim editor As String = Body_Of("Main_Form.TextEditor.vb", "Friend Function TextEditorOwnsInput", "End Function")
        Assert.Contains("If text_Edit_Container.ContainsFocus Then Return True", editor)

        ' The PDF side pane (search box, page text): only a key aimed elsewhere is consumed.
        Dim pdf As String = Body_Of("Main_Form.PdfReader.vb", "Private Function PdfReaderOwnsInput", "End Function")
        Assert.Contains("OrElse pdf_Reader_Pane.ContainsFocus", pdf)
        Assert.Contains("ElseIf Not onPanel AndAlso Not pdf_Reader_Pane.ContainsFocus Then", pdf)

        ' The EPUB side pane (search box): the owning path returns without taking the key.
        Dim epub As String = Body_Of("Main_Form.EpubReader.vb", "Private Function EpubReaderOwnsInput", "End Function")
        Assert.Contains("(paneReady AndAlso epub_Reader_Pane.ContainsFocus)", epub)
        Dim tail As String = epub.Substring(epub.LastIndexOf("End If", StringComparison.Ordinal))
        Assert.Contains("Return True", tail)
        Assert.DoesNotContain("e.Handled", tail)
        Assert.DoesNotContain("SuppressKeyPress", tail)

        ' The text fields those gates stand for do sit inside the containers the gates ask about.
        Dim editorSource As String = Source("Main_Form.TextEditor.vb")
        Assert.Contains("text_Edit_Container.Controls.Add(text_Edit_Box)", editorSource)
        Assert.Contains("text_Edit_Container.Controls.Add(text_Edit_Bar)", editorSource)
        Assert.Contains("text_Edit_Find_Box, findNext, findPrevious, text_Edit_Replace_Box", editorSource)
        Dim pdfSource As String = Source("Main_Form.PdfReader.vb")
        Assert.Contains("pdf_Reader_Pane.TabPages(1).Controls.Add(searchPanel)", pdfSource)
        Assert.Contains("pdf_Reader_Pane.TabPages(2).Controls.Add(pdf_Reader_Text)", pdfSource)
        Assert.Contains("epub_Reader_Pane.TabPages(1).Controls.AddRange(", Source("Main_Form.EpubReader.vb"))
    End Sub

    <Fact>
    Public Sub With_no_editable_control_focused_the_same_chord_triggers_its_action()
        Dim map = CustomHotkeys.Load("{""randomFile"":""Ctrl+C""}")

        Assert.Equal("randomFile", CustomHotkeys.OwnerOfOverride(map, CustomHotkeys.Format(Keys.Control Or Keys.C)))

        Dim dispatch As String = Body_Of("Main_Form.CustomHotkeys.vb", "Private Function TryHandleCustomHotkey", "End Function")
        Assert.Contains("CustomHotkeys.OwnerOfOverride(custom_Hotkeys, combo)", dispatch)
    End Sub

    ''' <summary>One method's code, from its signature to the first end marker, without whole-line comments.</summary>
    Private Shared Function Body_Of(fileName As String, signature As String, endMarker As String) As String
        Dim text As String = Source(fileName)
        Dim start As Integer = text.IndexOf(signature, StringComparison.Ordinal)
        Assert.True(start >= 0, signature & " not found")
        Dim finish As Integer = text.IndexOf(endMarker, start, StringComparison.Ordinal)
        Assert.True(finish > start, "no end for " & signature)
        Return text.Substring(start, finish - start)
    End Function

    Private Shared Function Source(fileName As String) As String
        Return StripComments(File.ReadAllText(Path.Combine(SourceDir(), fileName)))
    End Function

    Private Shared Function StripComments(text As String) As String
        Dim lines = text.Split({vbCrLf, vbLf}, StringSplitOptions.None).
            Where(Function(l) Not l.TrimStart().StartsWith("'", StringComparison.Ordinal))
        Return String.Join(vbLf, lines)
    End Function

    Private Shared Function SourceDir() As String
        Dim dir = New DirectoryInfo(AppContext.BaseDirectory)
        While dir IsNot Nothing
            Dim candidate = Path.Combine(dir.FullName, "src")
            If File.Exists(Path.Combine(candidate, "Main_Form.KeyboardInput.vb")) Then Return candidate
            dir = dir.Parent
        End While
        Throw New DirectoryNotFoundException("src not found above " & AppContext.BaseDirectory)
    End Function

End Class
#End If
