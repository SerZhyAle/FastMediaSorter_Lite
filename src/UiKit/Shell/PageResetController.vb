Imports System.Threading.Tasks
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Namespace Shell

    ''' <summary>The two header commands of "Reset this page": the reset itself, behind one confirmation that lists what
    ''' will change, and "Undo reset", which shows only while a reset can be taken back. One controller serves one
    ''' <see cref="SettingsPage"/> for as long as its window lives, so the undo outlives a switch to another page.</summary>
    Friend NotInheritable Class PageResetController

        Friend Const ResetId As String = "page-reset"
        Friend Const UndoId As String = "page-reset-undo"

        Private ReadOnly _page As SettingsPage
        Private ReadOnly _strings As Func(Of IKitStrings)
        Private ReadOnly _parts As Func(Of IInstalledParts)
        Private _undo As PageResetUndo

        ''' <summary>The strings and the parts are read at each use: the language and the installed parts may change
        ''' while the window lives.</summary>
        Friend Sub New(page As SettingsPage, strings As Func(Of IKitStrings), parts As Func(Of IInstalledParts))
            If page Is Nothing Then Throw New ArgumentNullException(NameOf(page))
            If strings Is Nothing Then Throw New ArgumentNullException(NameOf(strings))
            If parts Is Nothing Then Throw New ArgumentNullException(NameOf(parts))
            _page = page
            _strings = strings
            _parts = parts
            Commands = New KitCommand() {BuildReset(), BuildUndo()}
        End Sub

        Friend ReadOnly Property Commands As KitCommand()

        ''' <summary>The commands of a page: the declared ones, then the reset pair when the page asks for it. The pair is
        ''' created once and kept on the page.</summary>
        Friend Shared Function CommandsOf(content As PageContent, host As IKitHost) As KitCommand()
            If host Is Nothing Then Return If(content?.Commands, Array.Empty(Of KitCommand)())
            Return CommandsOf(content, Function() host.Strings, Function() host.Parts)
        End Function

        Friend Shared Function CommandsOf(content As PageContent, strings As Func(Of IKitStrings),
                                          parts As Func(Of IInstalledParts)) As KitCommand()
            Dim declared As KitCommand() = If(content?.Commands, Array.Empty(Of KitCommand)())
            Dim settings As SettingsPage = TryCast(content, SettingsPage)
            If settings Is Nothing OrElse Not settings.ResetThisPage Then Return declared

            If settings.ResetCommands Is Nothing Then
                settings.ResetCommands = New PageResetController(settings, strings, parts).Commands
            End If
            Dim all As New List(Of KitCommand)(declared)
            all.AddRange(settings.ResetCommands)
            Return all.ToArray()
        End Function

        Private ReadOnly Property Words As IKitResetStrings
            Get
                Return KitResetWords.For(_strings.Invoke())
            End Get
        End Property

        Private Function Plan() As IReadOnlyList(Of PageResetEntry)
            Return PageReset.Plan(_page, _parts.Invoke(), Words)
        End Function

        Private Function BuildReset() As KitCommand
            Return New KitCommand(ResetId, Words.ResetPage, AddressOf RunReset) With {
                .LiveCaption = Function() Words.ResetPage,
                .CanRun = Function(context) Plan().Count > 0,
                .DisabledReason = Function(context) Words.ResetNothing,
                .Confirm = AddressOf AskReset
            }
        End Function

        Private Function BuildUndo() As KitCommand
            Return New KitCommand(UndoId, Words.UndoReset, AddressOf RunUndo) With {
                .Glyph = "action.undo",
                .LiveCaption = Function() Words.UndoReset,
                .Visible = Function() _undo IsNot Nothing AndAlso Not _undo.IsUsed
            }
        End Function

        Private Function AskReset(context As CommandContext) As QuestionDialog
            Dim entries As IReadOnlyList(Of PageResetEntry) = Plan()
            Dim w As IKitResetStrings = Words
            Dim strings As IKitStrings = _strings.Invoke()
            Dim lines As New List(Of String)(entries.Count)
            For Each entry As PageResetEntry In entries
                lines.Add(w.ResetChange(ShellRules.PlainCaption(entry.Caption), entry.CurrentText, entry.DefaultText))
            Next
            Dim cancelText As String = If(String.IsNullOrEmpty(strings?.Cancel), "Cancel", strings.Cancel)
            Dim okText As String = If(String.IsNullOrEmpty(strings?.Ok), "OK", strings.Ok)
            Return New QuestionDialog(ResetId, ShellRules.PlainCaption(w.ResetPage), w.ResetQuestion(entries.Count)) With {
                .Severity = Tone.Warning,
                .Details = Function() lines,
                .Answers = New DialogAnswer() {
                    New DialogAnswer("cancel", cancelText, AnswerRole.Cancel) With {.IsDefault = True},
                    New DialogAnswer("ok", okText, AnswerRole.Affirmative)
                }
            }
        End Function

        Private Async Function RunReset(context As CommandContext) As Task
            Dim entries As IReadOnlyList(Of PageResetEntry) = Plan()
            If entries.Count = 0 Then Return
            Dim result As PageResetUndo = PageReset.Apply(_page, entries)
            _undo = If(result.Entries.Count > 0, result, Nothing)

            Dim session As IPageSession = context?.Session
            If session Is Nothing Then Return
            Await session.RefreshAsync()
            If result.FailedCount > 0 Then
                session.Notify(If(_strings.Invoke()?.CommandFailed, ""), Tone.Danger)
            ElseIf result.Entries.Count > 0 Then
                session.Notify(Words.ResetDone(result.Entries.Count), Tone.Ok)
            End If
        End Function

        Private Async Function RunUndo(context As CommandContext) As Task
            Dim undo As PageResetUndo = _undo
            _undo = Nothing
            If undo Is Nothing Then Return
            Dim restored As Integer = undo.Undo()

            Dim session As IPageSession = context?.Session
            If session Is Nothing Then Return
            Await session.RefreshAsync()
            session.Notify(Words.UndoDone(restored, undo.Entries.Count), If(restored >= undo.Entries.Count, Tone.Ok, Tone.Warning))
        End Function
    End Class

End Namespace
