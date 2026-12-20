Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Namespace Shell

    ''' <summary>The three commands of a settings window's file transfer: "Export all settings", "Import settings" and "Undo
    ''' import". Put <see cref="Commands"/> on the Commands of any page (usually the page that holds the other program-wide
    ''' rows). One controller serves one window for as long as it lives, so the undo outlives a switch to another page.
    ''' The file is the shared "sza-settings-backup" envelope (SETTINGS-BACKUP 0.2); see <see cref="SettingsExport"/>.</summary>
    Public NotInheritable Class SettingsTransferController

        Friend Const ExportId As String = "settings-export"
        Friend Const ImportId As String = "settings-import"
        Friend Const UndoId As String = "settings-import-undo"
        Friend Const ModeRowId As String = "transfer-mode"
        Friend Const PartRowPrefix As String = "transfer-part-"
        Friend Const MergeId As String = "merge"
        Friend Const ReplaceId As String = "replace"

        Private ReadOnly _parts As IReadOnlyList(Of TransferPart)
        Private ReadOnly _producer As String
        Private ReadOnly _strings As Func(Of IKitStrings)
        Private ReadOnly _installed As Func(Of IInstalledParts)
        Private _undo As SettingsImportUndo

        ''' <param name="parts">The pages of the window that take part, each under a stable id.</param>
        ''' <param name="producerId">The program's id in the file ("producer" and its "extensions" subtree). Never changes.</param>
        Public Sub New(parts As IReadOnlyList(Of TransferPart), producerId As String, host As IKitHost)
            Me.New(parts, producerId,
                   Function() If(host Is Nothing, Nothing, host.Strings),
                   Function() If(host Is Nothing, Nothing, host.Parts))
        End Sub

        ''' <summary>The strings and the installed parts are read at each use: the language and the parts may change while
        ''' the window lives.</summary>
        Public Sub New(parts As IReadOnlyList(Of TransferPart), producerId As String,
                       strings As Func(Of IKitStrings), installed As Func(Of IInstalledParts))
            If parts Is Nothing Then Throw New ArgumentNullException(NameOf(parts))
            If String.IsNullOrEmpty(producerId) Then Throw New ArgumentException("A producer id is required.", NameOf(producerId))
            _parts = parts
            _producer = producerId
            _strings = If(strings, Function() Nothing)
            _installed = If(installed, Function() Nothing)
            Commands = New KitCommand() {BuildExport(), BuildImport(), BuildUndo()}
        End Sub

        Public ReadOnly Property Commands As KitCommand()

        Private ReadOnly Property Words As IKitTransferStrings
            Get
                Return KitTransferWords.For(_strings.Invoke())
            End Get
        End Property

        Private ReadOnly Property ValueWords As IKitResetStrings
            Get
                Return KitResetWords.For(_strings.Invoke())
            End Get
        End Property

        Private Function BuildExport() As KitCommand
            Return New KitCommand(ExportId, Words.ExportCaption, AddressOf RunExport) With {
                .LiveCaption = Function() Words.ExportCaption,
                .CanRun = Function(context) SettingsExport.Count(_parts, _installed.Invoke()) > 0,
                .DisabledReason = Function(context) Words.ExportNothing
            }
        End Function

        Private Function BuildImport() As KitCommand
            Return New KitCommand(ImportId, Words.ImportCaption, AddressOf RunImport) With {
                .LiveCaption = Function() Words.ImportCaption,
                .CanRun = Function(context) SettingsExport.Count(_parts, _installed.Invoke()) > 0,
                .DisabledReason = Function(context) Words.ExportNothing
            }
        End Function

        Private Function BuildUndo() As KitCommand
            Return New KitCommand(UndoId, Words.UndoImportCaption, AddressOf RunUndo) With {
                .Glyph = "action.undo",
                .LiveCaption = Function() Words.UndoImportCaption,
                .Visible = Function() _undo IsNot Nothing AndAlso Not _undo.IsUsed
            }
        End Function

        Private Async Function RunExport(context As CommandContext) As Task
            Dim session As IPageSession = context?.Session
            If session Is Nothing Then Return
            Dim w As IKitTransferStrings = Words

            Dim dialog As New PickerDialog(ExportId, ShellRules.PlainCaption(w.ExportTitle), PickerKind.Path) With {
                .PathKind = PathKind.SaveFile,
                .Subject = w.ExportSubject,
                .Initial = _producer & "-settings.json"
            }
            Dim outcome As DialogOutcome = Await session.ShowAsync(dialog)
            If outcome Is Nothing OrElse Not outcome.IsAffirmative OrElse String.IsNullOrWhiteSpace(outcome.Picked) Then Return

            Dim installed As IInstalledParts = _installed.Invoke()
            Dim count As Integer = SettingsExport.Count(_parts, installed)
            If Not WriteFile(outcome.Picked, SettingsExport.Bytes(SettingsExport.Write(_parts, _producer, installed))) Then
                session.Notify(w.ExportFailed, Tone.Danger)
                Return
            End If
            session.Notify(w.ExportDone(count), Tone.Ok)
        End Function

        ''' <summary>Writes beside the target and moves into place, so a failed write never leaves half a file.</summary>
        Friend Shared Function WriteFile(path As String, bytes As Byte()) As Boolean
            Dim temp As String = path & ".tmp"
            Try
                File.WriteAllBytes(temp, bytes)
                File.Move(temp, path, True)
                Return True
            Catch ex As Exception
                Diagnostics.Trace.TraceError("Settings export {0}: {1}", ex.GetType().Name, ex.Message)
                Try
                    If File.Exists(temp) Then File.Delete(temp)
                Catch
                End Try
                Return False
            End Try
        End Function

        Private Async Function RunImport(context As CommandContext) As Task
            Dim session As IPageSession = context?.Session
            If session Is Nothing Then Return
            Dim w As IKitTransferStrings = Words

            Dim picker As New PickerDialog(ImportId, ShellRules.PlainCaption(w.ImportPickTitle), PickerKind.Path) With {
                .PathKind = PathKind.File,
                .Subject = w.ImportPickSubject
            }
            Dim picked As DialogOutcome = Await session.ShowAsync(picker)
            If picked Is Nothing OrElse Not picked.IsAffirmative OrElse String.IsNullOrWhiteSpace(picked.Picked) Then Return

            Dim plan As SettingsImportPlan
            Try
                Dim document As SettingsDocument = SettingsDocument.ReadFile(picked.Picked, _producer)
                plan = SettingsImportPlan.Build(_parts, document, _installed.Invoke(), ValueWords)
            Catch ex As SettingsDocumentException
                session.Notify(w.Refused(ex.Fault, ex.Detail), Tone.Danger)
                Return
            End Try
            If plan.Parts.Count = 0 Then
                session.Notify(w.ImportNothing, Tone.Warning)
                Return
            End If

            Dim applied As SettingsImportUndo = Nothing
            Dim dialog As EditorDialog = BuildPreview(plan, w, Sub(result) applied = result)
            Dim outcome As DialogOutcome = Await session.ShowAsync(dialog)
            If outcome Is Nothing OrElse Not outcome.IsAffirmative OrElse applied Is Nothing Then Return

            _undo = If(applied.Count > 0, applied, Nothing)
            Await session.RefreshAsync()
            session.Notify(w.ImportDone(applied.Count), Tone.Ok)
        End Function

        ''' <summary>The preview: the file's origin, Merge or Replace, one tick per page with its change list under it, and
        ''' what is left out. Nothing is written until the person presses the one button.</summary>
        Friend Shared Function BuildPreview(plan As SettingsImportPlan, w As IKitTransferStrings,
                                            onApplied As Action(Of SettingsImportUndo)) As EditorDialog
            Dim modeGroup As New SettingGroup("transfer-source", w.ImportTitle) With {
                .InitiallyOpen = True,
                .Collapsible = False,
                .Rows = New SettingBase() {
                    New InfoSetting("transfer-source-line", "") With {.Value = Function() w.SourceLine(plan.Producer, plan.ExportedAt)},
                    New ChoiceSetting(ModeRowId, w.ModeCaption) With {
                        .Style = ChoiceStyle.Radio,
                        .Choices = Function() New ChoiceItem() {
                            New ChoiceItem(MergeId, w.ModeMerge), New ChoiceItem(ReplaceId, w.ModeReplace)},
                        .Read = Function() MergeId}
                }
            }

            Dim partRows As New List(Of SettingBase)()
            For Each info As TransferPartInfo In plan.Parts
                Dim lines As New List(Of String)()
                For Each change As TransferChange In plan.Changes
                    If Not String.Equals(change.PartId, info.Id, StringComparison.Ordinal) Then Continue For
                    Dim caption As String = ShellRules.PlainCaption(change.Caption)
                    lines.Add(If(change.ReplaceOnly,
                                 w.ReplaceOnlyLine(caption, change.CurrentText, change.NewText),
                                 w.ChangeLine(caption, change.CurrentText, change.NewText)))
                Next
                partRows.Add(New BoolSetting(PartRowPrefix & info.Id, w.PartCaption(info.Title, info.MergeCount)) With {
                    .Description = String.Join(vbLf, lines),
                    .Read = Function() True})
            Next
            Dim partsGroup As New SettingGroup("transfer-parts", w.PartsCaption) With {
                .InitiallyOpen = True, .Collapsible = False, .Rows = partRows.ToArray()}

            Dim groups As New List(Of SettingGroup) From {modeGroup, partsGroup}
            If plan.Skipped.Count > 0 Then
                Dim skipRows As New List(Of SettingBase)()
                Dim n As Integer = 0
                For Each item As SkippedItem In plan.Skipped
                    n += 1
                    Dim text As String = w.SkipText(item.Reason, item.Subject)
                    skipRows.Add(New InfoSetting("transfer-skip-" & n, "") With {.Value = Function() text})
                Next
                groups.Add(New SettingGroup("transfer-skipped", w.SkippedCaption) With {
                    .InitiallyOpen = False, .Collapsible = True, .Rows = skipRows.ToArray()})
            End If

            Dim dialog As New EditorDialog(ImportId & "-preview", ShellRules.PlainCaption(w.ImportTitle), groups.ToArray(),
                                           Function(values, ct) Save(plan, w, values, onApplied)) With {
                .SaveCaption = w.ImportButton(plan.Selected(TransferMode.Merge, Nothing).Count),
                .SaveCaptionFor = Function(values) w.ImportButton(ChosenCount(plan, values)),
                .Resizable = True,
                .Width = DialogWidth.Wide
            }
            Return dialog
        End Function

        Friend Shared Function ModeOf(values As DraftValues) As TransferMode
            Dim id As String = If(values IsNot Nothing AndAlso values.IsChanged(ModeRowId), values.Get(Of String)(ModeRowId), MergeId)
            Return If(String.Equals(id, ReplaceId, StringComparison.Ordinal), TransferMode.Replace, TransferMode.Merge)
        End Function

        Friend Shared Function TickedParts(plan As SettingsImportPlan, values As DraftValues) As List(Of String)
            Dim ids As New List(Of String)()
            For Each info As TransferPartInfo In plan.Parts
                Dim rowId As String = PartRowPrefix & info.Id
                Dim ticked As Boolean = If(values IsNot Nothing AndAlso values.IsChanged(rowId), values.Get(Of Boolean)(rowId), True)
                If ticked Then ids.Add(info.Id)
            Next
            Return ids
        End Function

        Friend Shared Function ChosenCount(plan As SettingsImportPlan, values As DraftValues) As Integer
            Return plan.Selected(ModeOf(values), TickedParts(plan, values)).Count
        End Function

        Private Shared Function Save(plan As SettingsImportPlan, w As IKitTransferStrings, values As DraftValues,
                                     onApplied As Action(Of SettingsImportUndo)) As Task(Of DraftResult)
            Dim mode As TransferMode = ModeOf(values)
            Dim ids As List(Of String) = TickedParts(plan, values)
            If plan.Selected(mode, ids).Count = 0 Then Return Task.FromResult(DraftResult.Refused(w.ImportNothing))
            Dim result As SettingsImportUndo = SettingsImportUndo.Apply(plan, mode, ids)
            If result.Failed Then Return Task.FromResult(DraftResult.Refused(w.ImportFailed))
            onApplied.Invoke(result)
            Return Task.FromResult(DraftResult.Applied)
        End Function

        Private Async Function RunUndo(context As CommandContext) As Task
            Dim undo As SettingsImportUndo = _undo
            _undo = Nothing
            If undo Is Nothing Then Return
            Dim restored As Integer = undo.Undo()

            Dim session As IPageSession = context?.Session
            If session Is Nothing Then Return
            Await session.RefreshAsync()
            session.Notify(Words.UndoImportDone(restored, undo.Count), If(restored >= undo.Count, Tone.Ok, Tone.Warning))
        End Function
    End Class

End Namespace
