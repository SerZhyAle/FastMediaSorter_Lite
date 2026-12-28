Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports Sza.UiKit.Model

''' <summary>The two windows of scheduled file operations as kit window specs (FMSWIN-0943, FMSWIN-0927 P3; were
''' <c>ManagerUiCatalog.ScheduledManager</c> / <c>ScheduledJournal</c> of the Share Manager). A host puts them into its own
''' catalog; the placement and context keys are neutral names the host maps through
''' <see cref="ScheduledUiContext.HostSettingName"/>, and the help surface is the host's to open.</summary>
Friend NotInheritable Class ScheduledWindowSpecs

    Private Sub New()
    End Sub

    Friend Const ManagerWindowId As String = "scheduled-manager"
    Friend Const JournalWindowId As String = "scheduled-history"
    Friend Const HelpSurface As String = "scheduled-manager"
    Friend Const ManagerPlacementName As String = "ScheduledWindowBounds"
    Friend Const ManagerContextName As String = "ScheduledSettingsContext"
    Friend Const JournalPlacementName As String = "ScheduledJournalBounds"
    Friend Const JournalContextName As String = "ScheduledJournalContext"

    ''' <summary>W2 «Операции по расписанию» (structure/sm-scheduled.md 2.1; ticket FMSWIN-0403, slice 14-B): one page, no
    ''' tree. The journal and the host's own window are buttons of the page header.</summary>
    Friend Shared Function Manager(ctx As ScheduledUiContext) As WindowSpec
        Return New WindowSpec(ManagerWindowId,
                              Function() Localization.T("Операции по расписанию"),
                              Function() NavTree.[Single](ScheduledPage.Node(ctx))) With {
            .Kind = WindowKind.SinglePage,
            .Modal = False,
            .DefaultWidth = 1100,
            .DefaultHeight = 720,
            .MinWidth = 900,
            .MinHeight = 480,
            .PlacementKey = ctx.SettingName(ManagerPlacementName),
            .ContextKey = ctx.SettingName(ManagerContextName),
            .HelpSurface = HelpSurface,
            .Searchable = False,
            .FirstPage = "scheduled",
            .StatusLine = Function() New StatusLine With {
                .Text = ScheduledListRows.StatusLine(ctx.LastRows, ctx.ScheduleUnreadableFiles().Count),
                .Tone = If(ctx.ScheduleLastFailure() IsNot Nothing, Tone.Danger,
                           If(ctx.ScheduleUnreadableFiles().Count > 0, Tone.Warning, Tone.Neutral))}}
    End Function

    ''' <summary>The journal of the scheduled operations, in a window of its own, opened by the «Журнал» button.</summary>
    Friend Shared Function Journal(ctx As ScheduledUiContext) As WindowSpec
        Return New WindowSpec(JournalWindowId,
                              Function() Localization.T("Журнал операций по расписанию"),
                              Function() NavTree.[Single](ScheduledHistoryPage.Node(ctx))) With {
            .Kind = WindowKind.SinglePage,
            .Modal = False,
            .DefaultWidth = 1000,
            .DefaultHeight = 640,
            .MinWidth = 860,
            .MinHeight = 420,
            .PlacementKey = ctx.SettingName(JournalPlacementName),
            .ContextKey = ctx.SettingName(JournalContextName),
            .HelpSurface = HelpSurface,
            .Searchable = False,
            .FirstPage = "scheduled-history"}
    End Function

End Class
