Option Strict On

Imports System.Globalization
Imports System.Linq
Imports System.Windows.Forms
Imports Fms.UiKit.Model
Imports Fms.UiKit.Spike
Imports WpfColor = System.Windows.Media.Color

''' <summary>SPIKE S2: the window scheduled-manager on the thin spike types. Deleted when the track's
''' Ui/Pages/ScheduledPage.vb lands.</summary>
Friend NotInheritable Class SpikeScheduled

    Private Shared _currentContext As ManagerPageContext

    Friend Shared Sub Register(ctx As ManagerPageContext)
        _currentContext = ctx
        SpikeWindows.Register("scheduled-manager",
                              Function()
                                  Dim c As ManagerPageContext = _currentContext
                                  Return New SpikeNode() {OperationsNode(c), HistoryNode(c)}
                              End Function,
                              Function() StatusText(_currentContext))
    End Sub

    Private Shared Function FilesInk(dark As Boolean) As WpfColor
        Return If(dark, WpfColor.FromRgb(&HFF, &H70, &H43), WpfColor.FromRgb(&HD8, &H43, &H15))
    End Function

    Private Shared Function State(row As Object) As ScheduledOperationState
        Return DirectCast(row, ScheduledOperationState)
    End Function

    Private Shared Function OperationsNode(ctx As ManagerPageContext) As SpikeNode
        Return New SpikeNode("scheduled", Function() Localization.T("Операции"), "app.schedule",
                             AddressOf FilesInk, Function() OperationsPage(ctx))
    End Function

    Private Shared Function OperationsPage(ctx As ManagerPageContext) As SpikePage
        Dim engine As ScheduledEngine = ctx.Engine
        Dim page As New SpikePage("scheduled", Function() Localization.T("Операции")) With {
            .GlyphId = "app.schedule",
            .Purpose = Function() Localization.T(
                "Копирование, перенос и резервные копии, которые программа выполняет сама по расписанию.")
        }

        Dim head As New SpikeGroup("operations", Function() Localization.T("Операции"))
        head.Rows.Add(New SpikeRow("managerSchedFeature", SpikeRowKind.Bool,
                                   Function() Localization.T("Выполнять операции по расписанию на этом компьютере")) With {
            .GetValue = Function() CObj(ctx.FeatureEnabled.Invoke()),
            .SetValue = Sub(v) ctx.SetFeatureEnabled.Invoke(CBool(v))
        })
        head.Rows.Add(New SpikeRow("managerSchedAutostart", SpikeRowKind.State,
                                   Function() Localization.T("Автозапуск")) With {
            .GetValue = Function() CObj(ScheduledText.AutostartLine(ctx.AutostartEnabled.Invoke(), engine.Paused))
        })
        head.Rows.Add(New SpikeRow("managerSchedNote", SpikeRowKind.State,
                                   Function() Localization.T("Состояние")) With {
            .GetValue = Function() CObj(StatusText(ctx))
        })
        head.Rows.Add(New SpikeRow("managerSchedNext", SpikeRowKind.State,
                                   Function() Localization.T("Следующий запуск")) With {
            .GetValue = Function() CObj(NextRunOfAll(engine))
        })
        page.Groups.Add(head)

        Dim list As New SpikeListModel("managerSchedList",
                                       Function(r) State(r).Operation.Id,
                                       Function() engine.Snapshot().Cast(Of Object)()) With {
            .DefaultCommandId = "managerSchedEdit",
            .MultiSelect = True,
            .CheckCaption = Function() Localization.T("Включена"),
            .CheckGet = Function(r) State(r).Operation.Enabled,
            .CheckSet = Sub(r, v) engine.SetEnabled(State(r).Operation.Id, v),
            .RowInfo = Function(r) State(r).IsRunning,
            .Details = Function(r) ScheduledText.LastResultText(State(r)),
            .EmptyTitle = Function() Localization.T("Операций по расписанию пока нет."),
            .EmptyHint = Function() Localization.T("Создайте первую: что копировать, куда и когда.")
        }

        list.Columns.Add(New SpikeColumn("name", Function() Localization.T("Название"),
                                         Function(r) ScheduledText.RowTitleText(State(r).Operation)) With {
            .MinWidth = 140, .Weight = 2, .Required = True
        })
        list.Columns.Add(New SpikeColumn("action", Function() Localization.T("Действие"),
                                         Function(r) ScheduledText.ActionName(State(r).Operation.Action)) With {
            .MinWidth = 90, .Weight = 0, .Priority = 3
        })
        list.Columns.Add(New SpikeColumn("where", Function() Localization.T("Источник и назначение"),
                                         Function(r) ScheduledText.WhereText(State(r).Operation)) With {
            .MinWidth = 180, .Weight = 3, .Priority = 2, .MiddleTrim = True, .LtrValue = True
        })
        list.Columns.Add(New SpikeColumn("schedule", Function() Localization.T("Расписание"),
                                         Function(r) ScheduledText.ScheduleText(State(r).Operation)) With {
            .MinWidth = 120, .Weight = 1, .Priority = 1
        })
        list.Columns.Add(New SpikeColumn("last", Function() Localization.T("Последний запуск"),
                                         Function(r) ScheduledText.LastResultText(State(r))) With {
            .MinWidth = 140, .Weight = 2, .Priority = 0, .WrapLines = 2
        })
        list.Columns.Add(New SpikeColumn("next", Function() Localization.T("Следующий запуск"),
                                         Function(r) NextRunText(State(r).Operation)) With {
            .MinWidth = 110, .Weight = 0, .Priority = 4, .AlignEnd = True
        })

        list.Commands.Add(New SpikeCommand("managerSchedNew", Function() Localization.T("Создать.."),
                                           Sub(c) OpenEditor(c.Window, engine, Nothing, "")) With {
            .GlyphId = "action.add", .Primary = True,
            .Chord = New KeyChord With {.VirtualKey = &H4E, .Control = True}
        })
        list.Commands.Add(New SpikeCommand("managerSchedEdit", Function() Localization.T("Изменить.."),
                                           Sub(c) EditSelected(c, engine)) With {
            .GlyphId = "action.edit", .Selection = SpikeSelection.One,
            .Chord = New KeyChord With {.VirtualKey = &H71}
        })
        list.Commands.Add(New SpikeCommand("managerSchedRunNow", Function() Localization.T("Запустить сейчас"),
                                           Sub(c)
                                               For Each r In c.Rows
                                                   Report(c.Window, engine.RunNow(State(r).Operation.Id))
                                               Next
                                               list.Refresh()
                                           End Sub) With {
            .GlyphId = "action.run", .Selection = SpikeSelection.OneOrMore
        })
        list.Commands.Add(New SpikeCommand("managerSchedRunAll", Function() Localization.T("Запустить все сейчас"),
                                           Sub(c) Report(c.Window, engine.RunAllNow())) With {
            .GlyphId = "media.play", .UnderMore = True,
            .Confirm = New SpikeQuestion("sched-run-all",
                                         Function(c) Localization.T("Выполнить сейчас все включённые операции?"),
                                         Function() Localization.T("Запустить все сейчас"))
        })
        list.Commands.Add(New SpikeCommand("managerSchedDelete", Function() Localization.T("Удалить"),
                                           Sub(c)
                                               For Each r In c.Rows
                                                   engine.Delete(State(r).Operation.Id)
                                               Next
                                           End Sub) With {
            .GlyphId = "action.delete", .Destructive = True, .Selection = SpikeSelection.OneOrMore,
            .Chord = New KeyChord With {.VirtualKey = &H2E},
            .Confirm = New SpikeQuestion("sched-delete",
                                         Function(c) Localization.TF("Удалить операцию «{0}»? Файлы она не затрагивает.",
                                                                     State(c.Rows(0)).Operation.DisplayName()),
                                         Function() Localization.T("Удалить")) With {.Destructive = True}
        })
        page.List = list

        Dim onChanged As EventHandler = Sub(s, e) list.Refresh()
        AddHandler engine.Changed, onChanged
        page.Closed = Sub() RemoveHandler engine.Changed, onChanged
        Return page
    End Function

    Private Shared Sub EditSelected(c As SpikeRunContext, engine As ScheduledEngine)
        Dim op As ScheduledOperation = engine.TryGet(State(c.Rows(0)).Operation.Id)
        If op Is Nothing Then Return
        If op.Halt = ScheduledHalt.InvalidDefinition Then
            Notice(c.Window, ScheduledText.IssueText(New ScheduledIssue(ScheduledIssueCode.DefinitionUnreadable)))
            Return
        End If
        OpenEditor(c.Window, engine, op, "")
    End Sub

    Friend Shared Sub OpenEditor(window As System.Windows.Window, engine As ScheduledEngine,
                                 operation As ScheduledOperation, prefill As String)
        Using dialog As New Scheduled_Operation_Form(engine, operation, prefill)
            dialog.ShowDialog(WinOwner.FromWindow(window))
        End Using
    End Sub

    Private Shared Sub Notice(window As System.Windows.Window, text As String)
        ManagerBox.Show(WinOwner.FromWindow(window), text, ProductNames.ShareManager,
                        MessageBoxButtons.OK, MessageBoxIcon.Information)
    End Sub

    Private Shared Sub Report(window As System.Windows.Window, outcome As TriggerOutcome)
        Select Case outcome
            Case TriggerOutcome.AlreadyRunning
                Notice(window, Localization.T("Эта операция уже выполняется или ждёт очереди."))
            Case TriggerOutcome.Paused
                Notice(window, Localization.T("Расписание приостановлено: сначала возобновите его."))
            Case TriggerOutcome.NothingToRun
                Notice(window, Localization.T("Нет включённых операций."))
        End Select
    End Sub

    Private Shared Function StatusText(ctx As ManagerPageContext) As String
        Dim failure As ScheduledFailureInfo = ctx.Engine.LastFailure
        Return If(failure Is Nothing, "", ScheduledText.FailureHint(failure))
    End Function

    Private Shared Function NextRunText(op As ScheduledOperation) As String
        Return If(op.IsArmable, ScheduledText.WhenText(op.Record.NextRunAt, DateTime.Today), "-")
    End Function

    Private Shared Function NextRunOfAll(engine As ScheduledEngine) As String
        Dim best As DateTime? = Nothing
        For Each s As ScheduledOperationState In engine.Snapshot()
            Dim op As ScheduledOperation = s.Operation
            If Not op.Enabled OrElse Not op.IsArmable Then Continue For
            Dim at As DateTime? = op.Record.NextRunAt
            If at.HasValue AndAlso (Not best.HasValue OrElse at.Value < best.Value) Then best = at
        Next
        Return If(best.HasValue, ScheduledText.WhenText(best, DateTime.Today), "-")
    End Function

    Private NotInheritable Class HistoryRow
        Friend ReadOnly Index As Integer
        Friend ReadOnly Entry As JournalEntry
        Friend Sub New(index As Integer, entry As JournalEntry)
            Me.Index = index
            Me.Entry = entry
        End Sub
    End Class

    Private Shared Function Entry(row As Object) As JournalEntry
        Return DirectCast(row, HistoryRow).Entry
    End Function

    Private Shared Function HistoryNode(ctx As ManagerPageContext) As SpikeNode
        Return New SpikeNode("scheduled-history", Function() Localization.T("Журнал"), "source.recent",
                             AddressOf FilesInk, Function() HistoryPage(ctx))
    End Function

    Private Shared Function HistoryPage(ctx As ManagerPageContext) As SpikePage
        Dim engine As ScheduledEngine = ctx.Engine
        Dim page As New SpikePage("scheduled-history", Function() Localization.T("Журнал")) With {
            .GlyphId = "source.recent"
        }
        Dim list As New SpikeListModel("managerSchedHistory",
                                       Function(r) DirectCast(r, HistoryRow).Index.ToString(CultureInfo.InvariantCulture),
                                       Function()
                                           Dim entries As List(Of JournalEntry) = engine.Journal.ReadRecent()
                                           Dim rows As New List(Of Object)(entries.Count)
                                           For i As Integer = 0 To entries.Count - 1
                                               rows.Add(New HistoryRow(i, entries(i)))
                                           Next
                                           Return rows
                                       End Function) With {
            .MaxRowLines = 4,
            .EmptyTitle = Function() Localization.T("Журнал пуст.")
        }
        list.Columns.Add(New SpikeColumn("time", Function() Localization.T("Время"),
                                         Function(r) Entry(r).Timestamp.ToString("g", CultureInfo.CurrentCulture)) With {
            .MinWidth = 140, .Weight = 0, .Required = True
        })
        list.Columns.Add(New SpikeColumn("operation", Function() Localization.T("Операция"),
                                         Function(r) Entry(r).OperationName) With {
            .MinWidth = 170, .Weight = 1, .Priority = 1
        })
        list.Columns.Add(New SpikeColumn("trigger", Function() Localization.T("Запуск"),
                                         Function(r) If(Entry(r).Kind = "run",
                                                        ScheduledText.TriggerText(Entry(r).Trigger), "")) With {
            .MinWidth = 120, .Weight = 0, .Priority = 2
        })
        list.Columns.Add(New SpikeColumn("result", Function() Localization.T("Результат"),
                                         Function(r) ScheduledText.HistoryResultText(Entry(r))) With {
            .MinWidth = 380, .Weight = 3, .Required = True, .WrapLines = 4
        })
        list.Commands.Add(New SpikeCommand("managerSchedHistoryClear", Function() Localization.T("Очистить журнал"),
                                           Sub(c)
                                               engine.Journal.ClearHistory()
                                               list.Refresh()
                                           End Sub) With {
            .GlyphId = "action.clear-all", .Destructive = True,
            .Confirm = New SpikeQuestion("sched-history-clear",
                                         Function(c) Localization.T(
                                             "Очистить журнал операций по расписанию? Сами операции и их расписание не изменятся."),
                                         Function() Localization.T("Очистить журнал")) With {.Destructive = True}
        })
        page.List = list
        Return page
    End Function

End Class

''' <summary>A kit window's handle as a WinForms owner (ManagerBox, ShowDialog). It wraps the handle and never
''' subclasses the window.</summary>
Friend NotInheritable Class WinOwner
    Implements IWin32Window
    Private ReadOnly _handle As IntPtr
    Private Sub New(handle As IntPtr)
        _handle = handle
    End Sub
    Public ReadOnly Property Handle As IntPtr Implements IWin32Window.Handle
        Get
            Return _handle
        End Get
    End Property
    Friend Shared Function FromWindow(window As System.Windows.Window) As IWin32Window
        Return New WinOwner(New System.Windows.Interop.WindowInteropHelper(window).Handle)
    End Function
End Class
