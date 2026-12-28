Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>The resource side, Google Drive side and preview groups of D5 «Операция по расписанию»
''' (structure/sm-scheduled.md 6.1-6.3; ticket FMSWIN-0403, slice 14-E).</summary>
Friend NotInheritable Class ScheduledEditorSides

    Private Sub New()
    End Sub

    ' ---- 6.1 resource side ------------------------------------------------------------------------------------
    Friend Shared Function ResourceGroup(ctx As ScheduledUiContext, d As DraftValues, startSide As ScheduledLocation,
                                         side As String, shown As Func(Of Boolean),
                                         Optional isRevealed As Func(Of Boolean) = Nothing) As SettingGroup
        Dim offered As Func(Of IReadOnlyList(Of ResourceDescriptor)) = Function() ctx.OfferedResources()
        Dim current As Func(Of ScheduledLocation) = Function() DraftedSide(d, side, startSide)
        Dim pickId As String = side & "-resource-pick"
        Dim folderId As String = side & "-resource-folder"
        Dim selectedId As Func(Of String) =
            Function()
                Dim list As IReadOnlyList(Of ResourceDescriptor) = offered()
                Dim cur As ScheduledLocation = current()
                If d.IsChanged(pickId) Then Return If(d.Get(Of String)(pickId), "")
                If KindIs(cur, ScheduledLocationKind.Resource) AndAlso Not String.IsNullOrEmpty(cur.ResourceId) Then
                    Return cur.ResourceId
                End If
                Return If(list.Count > 0, list(0).Id, "")
            End Function
        Dim chosen As Func(Of ResourceDescriptor) =
            Function()
                Dim id As String = selectedId()
                Return offered().FirstOrDefault(Function(r As ResourceDescriptor) String.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase))
            End Function
        Dim groupCaption As String = If(String.Equals(side, "source", StringComparison.Ordinal),
                                        Localization.T("Ресурс-источник"),
                                        Localization.T("Ресурс назначения"))

        Dim shouldShow As Func(Of Boolean) =
            Function() KindIs(current(), ScheduledLocationKind.Resource) OrElse (isRevealed IsNot Nothing AndAlso isRevealed())

        Return New SettingGroup(side & "-resource", groupCaption) With {
            .InitiallyOpen = False,
            .ShowRowCount = False,
            .Flow = GroupFlow.OneColumn,
            .VisibleWhen = Function() shown() AndAlso shouldShow(),
            .OpenWhen = Function() If(shouldShow(), True, CType(Nothing, Boolean?)),
            .Rows = New SettingBase() {
                New StateSetting(side & "-resource-none", Localization.T("Ресурс")) With {
                    .VisibleWhen = Function() offered().Count = 0,
                    .State = Function() Availability.Absent,
                    .Text = Function() Localization.T("В списке ресурсов нет подходящих ресурсов. Добавьте SFTP-сервер или сетевую папку в просмотрщике.")},
                New ChoiceSetting(pickId, Localization.T("Ресурс")) With {
                    .HelpAnchor = "resource-side",
                    .VisibleWhen = Function() offered().Count > 0,
                    .Read = Function() selectedId(),
                    .Choices = Function() ResourceChoices(offered(), current())},
                New TextSetting(folderId, Localization.T("Папка внутри ресурса")) With {
                    .VisibleWhen = Function() offered().Count > 0,
                    .LtrValue = True,
                    .Read = Function() ResourceDefaultFolder(chosen(), current())},
                New InfoSetting(side & "-resource-note", Localization.T("О ресурсе")) With {
                    .Value = Function() Localization.T("Пароль и ключ сервера берутся из списка ресурсов просмотрщика. Если пароль не сохранён или ключ не подтверждён, операция остановится - без вопросов.")}}}
    End Function

    ' ---- 6.2 Drive side ---------------------------------------------------------------------------------------
    Friend Shared Function DriveGroup(ctx As ScheduledUiContext, d As DraftValues, startSide As ScheduledLocation,
                                      side As String, shown As Func(Of Boolean),
                                      Optional isRevealed As Func(Of Boolean) = Nothing) As SettingGroup
        Dim current As Func(Of ScheduledLocation) = Function() DraftedSide(d, side, startSide)
        Dim choices As Func(Of IReadOnlyList(Of ScheduledDriveChoice)) = Function() DriveChoicesFor(ctx, side, current())
        Dim hasDevice As Func(Of Boolean) = Function() choices().Any(Function(c As ScheduledDriveChoice) c.DeviceId.Length > 0)
        Dim isSource As Boolean = String.Equals(side, "source", StringComparison.Ordinal)
        Dim groupCaption As String = If(isSource,
                                        Localization.T("Источник через Google Drive"),
                                        Localization.T("Назначение через Google Drive"))
        Dim noteText As String = If(isSource,
                                    Localization.T("Файлы приходят во временную папку этого ПК и попадают в назначение с базовыми именами, без вложенных папок."),
                                    Localization.T("Файлы отправляются пакетами через ваш Google Drive и попадают на устройство, когда оно их заберёт. Вложенные папки не сохраняются."))

        Dim shouldShow As Func(Of Boolean) =
            Function() KindIs(current(), ScheduledLocationKind.Drive) OrElse (isRevealed IsNot Nothing AndAlso isRevealed())

        Return New SettingGroup(side & "-drive", groupCaption) With {
            .InitiallyOpen = False,
            .ShowRowCount = False,
            .Flow = GroupFlow.OneColumn,
            .VisibleWhen = Function() shown() AndAlso shouldShow(),
            .OpenWhen = Function() If(shouldShow(), True, CType(Nothing, Boolean?)),
            .Rows = New SettingBase() {
                New StateSetting(side & "-drive-none", Localization.T("Через Google Drive")) With {
                    .VisibleWhen = Function() Not hasDevice(),
                    .State = Function() Availability.Absent,
                    .Text = Function() Localization.T("Нет устройств, подключённых через Google Drive.")},
                New ChoiceSetting(side & "-drive-pick", Localization.T("Через Google Drive")) With {
                    .HelpAnchor = "drive-side",
                    .VisibleWhen = hasDevice,
                    .Read = Function() ScheduledSidePickerModel.DriveChoiceId(current(), choices()),
                    .Choices = Function() choices().Select(
                        Function(c As ScheduledDriveChoice) New ChoiceItem(ScheduledSidePickerModel.DriveChoiceId(c),
                                                                           ScheduledSidePickerModel.DriveChoiceText(c, side))).ToArray()},
                New InfoSetting(side & "-drive-note", Localization.T("О передаче")) With {
                    .Value = Function() noteText}}}
    End Function

    ' ---- 6.3 preview ------------------------------------------------------------------------------------------
    Friend Shared Function PreviewGroup(holder As PreviewHolder, shown As Func(Of Boolean)) As SettingGroup
        Dim listSpec As New ListSpec(Of PreviewLine)(
            "preview-lines",
            Function(l) l.Index.ToString(CultureInfo.InvariantCulture),
            Function(ct) Task.FromResult(holder.Lines())) With {
            .MultiSelect = False,
            .Columns = New ListColumn(Of PreviewLine)() {
                New ListColumn(Of PreviewLine)("line", Localization.T("Файлы"), Function(l) l.Text) With {
                    .LtrValue = True, .Trim = ColumnTrim.Middle, .Required = True, .Sortable = False}}}

        Return New SettingGroup("preview", Localization.T("Что будет выполнено сейчас")) With {
            .InitiallyOpen = False,
            .ShowRowCount = False,
            .Flow = GroupFlow.OneColumn,
            .VisibleWhen = Function() shown() AndAlso holder.HasRun,
            .OpenWhen = Function() If(holder.HasRun, True, CType(Nothing, Boolean?)),
            .Rows = New SettingBase() {
                New InfoSetting("preview-summary", Localization.T("Итог")) With {
                    .HelpAnchor = "preview",
                    .Value = Function() holder.SummaryText(),
                    .Tone = Function() holder.SummaryTone()},
                New ListSetting("preview-list", Localization.T("Файлы")) With {
                    .List = listSpec,
                    .MaxRows = 8,
                    .SearchOnlyCaption = True,
                    .VisibleWhen = Function() holder.Lines().Count > 0},
                New InfoSetting("preview-truncated", Localization.T("Файлы")) With {
                    .VisibleWhen = Function() holder.Truncated,
                    .Value = Function() Localization.TF("Показаны первые {0}.", ScheduledExecutor.PreviewLineCap)}}}
    End Function

    Friend Shared Function PreviewCommand(ctx As ScheduledUiContext, holder As PreviewHolder,
                                          start As ScheduledOperationDraft, basis As ScheduledOperation,
                                          showsPreview As Func(Of Boolean),
                                          Optional readVerdict As Func(Of ScheduledOperationDraft, String) = Nothing) As EditorCommand
        Return New EditorCommand("preview", Localization.T("Что будет выполнено сейчас.."),
            Async Function(s)
                If Not showsPreview() Then Return
                holder.Begin()
                s.Reveal("preview")
                Dim draft As ScheduledOperationDraft = ScheduledOperationEditor.ToDraft(ctx, s.Values, start)
                Dim outcome As ScheduledPreviewOutcome = Await ctx.RunPreviewAsync(draft, basis, s.Cancel)
                If s.Cancel.IsCancellationRequested Then
                    holder.Finish(New ScheduledPreviewOutcome(ScheduledPreviewKind.Cancelled, Nothing, Nothing))
                    s.Refresh()
                    Return
                End If
                Dim verdictLine As String = ""
                If outcome.Kind = ScheduledPreviewKind.Files AndAlso readVerdict IsNot Nothing Then
                    verdictLine = Await Task.Run(Function() If(readVerdict(draft), ""), s.Cancel)
                    If s.Cancel.IsCancellationRequested Then
                        holder.Finish(New ScheduledPreviewOutcome(ScheduledPreviewKind.Cancelled, Nothing, Nothing))
                        s.Refresh()
                        Return
                    End If
                End If
                holder.Finish(outcome, verdictLine)
                If outcome.Kind = ScheduledPreviewKind.Issues AndAlso outcome.Issues.Count > 0 Then
                    s.Notify(ScheduledText.IssueText(outcome.Issues(0)), Tone.Warning)
                    s.Refresh()
                ElseIf outcome.Kind <> ScheduledPreviewKind.Cancelled Then
                    s.Reveal("preview")
                End If
            End Function) With {
            .Glyph = "action.search",
            .DisabledReason = Function(v)
                                  If Not showsPreview() Then Return Localization.T("Для этого действия предпросмотр не предусмотрен.")
                                  If holder.Busy Then Return Localization.T("Считаем файлы..")
                                  If ctx.Engine Is Nothing AndAlso ctx.RunScheduledPreview Is Nothing Then
                                      Return Localization.TF("Механизм выполнения не запущен. Закройте программу {0} и откройте её снова.", Localization.HostName())
                                  End If
                                  Return Nothing
                              End Function}
    End Function

    ''' <summary>Picker callback for «Сетевой ресурс..»: reveals the side's resource group and switches the side to the default
    ''' offered resource (or returns Nothing when no resource is offered).</summary>
    Friend Shared Function PickResourceAsync(ctx As ScheduledUiContext, session As IPageSession,
                                             current As ScheduledLocation, side As String,
                                             recursive As Boolean,
                                             Optional onReveal As Action = Nothing) As Task(Of ScheduledLocation)
        onReveal?.Invoke()
        Dim editorSession As IEditorSession = TryCast(session, IEditorSession)
        editorSession?.Reveal(side & "-resource")
        Dim offered As IReadOnlyList(Of ResourceDescriptor) = ctx.OfferedResources()
        Dim chosen As ResourceDescriptor = ScheduledSidePickerModel.DefaultResource(offered, current)
        If chosen Is Nothing Then Return Task.FromResult(Of ScheduledLocation)(Nothing)
        Dim folder As String = ScheduledSidePickerModel.DefaultFolder(chosen, current)
        Return Task.FromResult(ScheduledLocationEditor.WithResource(chosen, folder, recursive))
    End Function

    ''' <summary>Picker callback for «Через Google Drive»: reveals the side's Drive group and switches the side to the
    ''' matching or first offered Drive device (or returns Nothing when no device is connected).</summary>
    Friend Shared Function PickDriveAsync(ctx As ScheduledUiContext, session As IPageSession,
                                          current As ScheduledLocation, side As String,
                                          Optional onReveal As Action = Nothing) As Task(Of ScheduledLocation)
        onReveal?.Invoke()
        Dim editorSession As IEditorSession = TryCast(session, IEditorSession)
        editorSession?.Reveal(side & "-drive")
        Dim choices As IReadOnlyList(Of ScheduledDriveChoice) = DriveChoicesFor(ctx, side, current)
        If Not choices.Any(Function(c As ScheduledDriveChoice) c.DeviceId.Length > 0) Then
            Return Task.FromResult(Of ScheduledLocation)(Nothing)
        End If
        Dim chosenId As String = ScheduledSidePickerModel.DriveChoiceId(current, choices)
        Dim chosen As ScheduledDriveChoice = choices.FirstOrDefault(
            Function(c As ScheduledDriveChoice) String.Equals(ScheduledSidePickerModel.DriveChoiceId(c), chosenId, StringComparison.Ordinal))
        If chosen Is Nothing Then chosen = choices(0)
        Return Task.FromResult(ScheduledLocationEditor.WithDrive(chosen))
    End Function

    ''' <summary>Composes a side's value from the side row and its side-group rows (D-2): the location the draft saves and
    ''' the side row displays.</summary>
    Friend Shared Function ComposeSide(ctx As ScheduledUiContext, d As DraftValues, side As String,
                                       fallback As ScheduledLocation) As ScheduledLocation
        Dim value As ScheduledLocation = DraftedSide(d, side, fallback)
        If value Is Nothing Then Return Nothing
        Select Case value.Kind
            Case ScheduledLocationKind.Resource
                Dim pickId As String = side & "-resource-pick"
                Dim folderId As String = side & "-resource-folder"
                Dim id As String = If(d.IsChanged(pickId), If(d.Get(Of String)(pickId), ""), value.ResourceId)
                Dim descriptor As ResourceDescriptor = ctx.OfferedResources().FirstOrDefault(
                    Function(r As ResourceDescriptor) String.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase))
                If descriptor Is Nothing Then Return value
                Dim folder As String = If(d.IsChanged(folderId),
                                          If(d.Get(Of String)(folderId), "").Trim(),
                                          ScheduledSidePickerModel.DefaultFolder(descriptor, value))
                Return ScheduledLocationEditor.WithResource(descriptor, folder, value.Recursive)
            Case ScheduledLocationKind.Drive
                Dim pickId As String = side & "-drive-pick"
                Dim choices As IReadOnlyList(Of ScheduledDriveChoice) = DriveChoicesFor(ctx, side, value)
                Dim id As String = If(d.IsChanged(pickId),
                                      If(d.Get(Of String)(pickId), ""),
                                      ScheduledSidePickerModel.DriveChoiceId(value, choices))
                Dim choice As ScheduledDriveChoice = choices.FirstOrDefault(
                    Function(c As ScheduledDriveChoice) String.Equals(ScheduledSidePickerModel.DriveChoiceId(c), id, StringComparison.Ordinal))
                Return If(choice Is Nothing, value, ScheduledLocationEditor.WithDrive(choice))
            Case Else
                Return value
        End Select
    End Function

    Friend Shared Function DriveChoicesFor(ctx As ScheduledUiContext, side As String,
                                           current As ScheduledLocation) As IReadOnlyList(Of ScheduledDriveChoice)
        Dim directory As ExchangeDirectorySnapshot = ctx.DriveDirectory()
        Dim listed As List(Of ScheduledDriveChoice) = If(String.Equals(side, "source", StringComparison.Ordinal),
                                                         ScheduledDriveChoice.ForSource(directory),
                                                         ScheduledDriveChoice.ForDestination(directory))
        Return ScheduledSidePickerModel.DriveChoices(listed, current)
    End Function

    Private Shared Function ResourceChoices(offered As IReadOnlyList(Of ResourceDescriptor),
                                            current As ScheduledLocation) As ChoiceItem()
        Dim items As New List(Of ChoiceItem)()
        For Each r As ResourceDescriptor In offered
            items.Add(New ChoiceItem(r.Id, r.DisplayName))
        Next
        If KindIs(current, ScheduledLocationKind.Resource) AndAlso Not String.IsNullOrEmpty(current.ResourceId) AndAlso
           Not offered.Any(Function(r As ResourceDescriptor) String.Equals(r.Id, current.ResourceId, StringComparison.OrdinalIgnoreCase)) Then
            Dim label As String = If(String.IsNullOrEmpty(current.ResourceName), current.ResourceId, current.ResourceName)
            items.Add(New ChoiceItem(current.ResourceId, label))
        End If
        Return items.ToArray()
    End Function

    Private Shared Function ResourceDefaultFolder(chosen As ResourceDescriptor, current As ScheduledLocation) As String
        If chosen IsNot Nothing Then Return ScheduledSidePickerModel.DefaultFolder(chosen, current)
        If KindIs(current, ScheduledLocationKind.Resource) Then Return If(current.Path, "")
        Return ""
    End Function

    Private Shared Function DraftedSide(d As DraftValues, side As String, fallback As ScheduledLocation) As ScheduledLocation
        If d IsNot Nothing AndAlso d.IsChanged(side) Then
            Dim picked As ScheduledLocation = d.Get(Of ScheduledLocation)(side)
            If picked IsNot Nothing Then Return picked
        End If
        Return fallback
    End Function

    Private Shared Function KindIs(l As ScheduledLocation, kind As ScheduledLocationKind) As Boolean
        Return l IsNot Nothing AndAlso l.Kind = kind
    End Function

    ''' <summary>One line of the preview list (Friend: PreviewGroup returns it through a Friend signature).</summary>
    Friend NotInheritable Class PreviewLine
        Friend Sub New(index As Integer, text As String)
            Me.Index = index
            Me.Text = If(text, "")
        End Sub

        Friend ReadOnly Property Index As Integer
        Friend ReadOnly Property Text As String
    End Class

    ''' <summary>Live preview state of one D5 editor instance (busy, outcome, capped lines, truncated mark).</summary>
    Friend NotInheritable Class PreviewHolder

        Private _lines As IReadOnlyList(Of PreviewLine) = Array.Empty(Of PreviewLine)()

        Friend Property Busy As Boolean
        Friend Property HasRun As Boolean
        Friend Property Outcome As ScheduledPreviewOutcome
        Friend Property Truncated As Boolean
        Friend Property DeleteVerdictLine As String = ""

        Friend Sub Begin()
            Busy = True
            HasRun = True
            Outcome = Nothing
            _lines = Array.Empty(Of PreviewLine)()
            Truncated = False
            DeleteVerdictLine = ""
        End Sub

        Friend Sub Finish(result As ScheduledPreviewOutcome, Optional deleteVerdictLine As String = "")
            Busy = False
            Outcome = result
            Me.DeleteVerdictLine = If(deleteVerdictLine, "").Trim()
            If result Is Nothing OrElse
               result.Kind = ScheduledPreviewKind.Cancelled OrElse
               result.Kind = ScheduledPreviewKind.Issues Then
                HasRun = False
                _lines = Array.Empty(Of PreviewLine)()
                Truncated = False
                Me.DeleteVerdictLine = ""
                Return
            End If
            HasRun = True
            If result.Kind = ScheduledPreviewKind.Files AndAlso result.Preview IsNot Nothing Then
                Dim cap As Integer = Math.Min(result.Preview.Lines.Count, ScheduledExecutor.PreviewLineCap)
                Dim built As New List(Of PreviewLine)(cap)
                For i As Integer = 0 To cap - 1
                    built.Add(New PreviewLine(i, result.Preview.Lines(i)))
                Next
                _lines = built
                Truncated = result.Preview.Truncated OrElse result.Preview.Lines.Count > ScheduledExecutor.PreviewLineCap
            Else
                _lines = Array.Empty(Of PreviewLine)()
                Truncated = False
            End If
        End Sub

        Friend Function Lines() As IReadOnlyList(Of PreviewLine)
            Return _lines
        End Function

        Friend Function SummaryText() As String
            If Busy Then Return Localization.T("Считаем файлы..")
            If Outcome Is Nothing Then Return ""
            Select Case Outcome.Kind
                Case ScheduledPreviewKind.Problem
                    Dim detail As String = If(Outcome.Preview IsNot Nothing, Outcome.Preview.Problem.Detail, "")
                    Return Localization.TF("Папка недоступна: {0}", detail)
                Case ScheduledPreviewKind.DriveSource
                    Return Localization.T("Что придёт через Google Drive, станет известно при запуске.")
                Case ScheduledPreviewKind.Files
                    If Outcome.Preview Is Nothing Then Return ""
                    Dim summary As String = Localization.TF("Будет обработано файлов: {0}; будет пропущено: {1}; всего {2}.",
                                                            Outcome.Preview.WouldAct, Outcome.Preview.WouldSkip,
                                                            ScheduledBackupRestoreText.SizeText(Outcome.Preview.Bytes))
                    If DeleteVerdictLine.Length > 0 Then Return summary & " " & DeleteVerdictLine
                    Return summary
                Case ScheduledPreviewKind.Failed
                    Return Localization.T("Не удалось получить список.")
                Case Else
                    Return ""
            End Select
        End Function

        Friend Function SummaryTone() As Tone
            If Busy OrElse Outcome Is Nothing Then Return Tone.Neutral
            Select Case Outcome.Kind
                Case ScheduledPreviewKind.Problem : Return Tone.Warning
                Case ScheduledPreviewKind.Failed : Return Tone.Danger
                Case ScheduledPreviewKind.Files
                    Return If(DeleteVerdictLine.Length > 0, Tone.Warning, Tone.Neutral)
                Case Else : Return Tone.Neutral
            End Select
        End Function

    End Class

End Class
