Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports Sza.UiKit.Model

Friend NotInheritable Class ManagerUiCatalog

    Private Sub New()
    End Sub

    Friend Shared Function Catalog(ctx As ManagerPageContext) As KitCatalog
        Dim dialogs As DialogScene() = ManagerAskScenes.All().
            Concat(ShellDialogScenes.All(ctx)).
            Concat(FolderDialogScenes.All(ctx)).
            Concat(SettingsDialogScenes.All(ctx)).
            Concat(ScheduledDialogScenes.All(ctx)).
            Concat(AccountDialogScenes.All(ctx)).
            Concat(BroadcastDialogScenes.All(ctx)).
            Concat(ServerWindowSpec.Dialogs(ctx)).
            ToArray()
        Return New KitCatalog("manager",
                              New WindowSpec() {ScheduledManager(ctx), ScheduledJournal(ctx), ShareMain(ctx), ExchangeServer(ctx), ExternalControl(ctx)},
                              dialogs)
    End Function

    ''' <summary>W4 «Внешнее управление» (FMSWIN-0778, REMOTE-CONTROL 0.21, WINDOW.md section 3).</summary>
    Friend Shared Function ExternalControl(ctx As ManagerPageContext) As WindowSpec
        Return ExternalControlPage.Window(ctx)
    End Function

    ''' <summary>W3 «Сервер обмена» (structure/sm-server.md 1; FMSWIN-0393 stage 15-B).</summary>
    Friend Shared Function ExchangeServer(ctx As ManagerPageContext) As WindowSpec
        Return ServerWindowSpec.Build(ctx)
    End Function

    ''' <summary>W1, structure/sm-shell.md 1.1.</summary>
    Friend Shared Function ShareMain(ctx As ManagerPageContext) As WindowSpec
        Return New WindowSpec("share-main",
                              Function() ProductNames.ShareManager,
                              Function() ShareMainTree(ctx)) With {
            .Kind = WindowKind.Shell,
            .Modal = False,
            .DefaultWidth = 980,
            .DefaultHeight = 660,
            .MinWidth = 720,
            .MinHeight = 480,
            .PlacementKey = "Share_Window",
            .ContextKey = "Share_ManagerSettingsContext",
            .HelpSurface = "share-main",
            .Searchable = True,
            .FirstPage = "overview",
            .Aliases = ShareMainAliases(),
            .StatusLine = Function() ShellStatus.Current(ctx)}
    End Function

    ''' <summary>structure/sm-shell.md 1.8, the rows whose old key is unambiguous.</summary>
    Private Shared Function ShareMainAliases() As IReadOnlyDictionary(Of String, String)
        Return New Dictionary(Of String, String)(StringComparer.Ordinal) From {
            {"resources", "folders"},
            {"access", "phone"},
            {"publishing", "exchange-publishing"},
            {"clipboard", "exchange-clipboard"}}
    End Function

    Friend Shared Function ShareMainTree(ctx As ManagerPageContext) As NavTree
        Return New NavTree With {.Sections = New NavSection() {
            New NavSection("sec-overview", "") With {.Entries = OverviewEntries(ctx)},
            New NavSection("sec-windows", Localization.T("Переход")) With {.Entries = WindowEntries(ctx)},
            New NavSection("sec-sharing", Localization.T("Папки для телефона")) With {.Entries = SharingEntries(ctx)},
            New NavSection("sec-account", Localization.T("Учётная запись обмена")) With {.Entries = AccountEntries(ctx)},
            New NavSection("sec-broadcasts", Localization.T("Трансляции")) With {.Entries = BroadcastEntries(ctx)},
            New NavSection("sec-program", Localization.T("Программа")) With {.Entries = SettingsEntries(ctx)}}}
    End Function

    ''' <summary>True when <paramref name="pageId"/> is currently declared in <c>share-main</c>.</summary>
    Friend Shared Function HasShareMainPage(ctx As ManagerPageContext, pageId As String) As Boolean
        If String.IsNullOrEmpty(pageId) Then Return False
        If String.Equals(pageId, "overview", StringComparison.Ordinal) Then Return True
        For Each group As NavEntry() In {SharingEntries(ctx), AccountEntries(ctx), BroadcastEntries(ctx), SettingsEntries(ctx)}
            If ContainsPageId(group, pageId) Then Return True
        Next
        Return False
    End Function

    ''' <summary>True when <paramref name="windowId"/> is currently active as a kit window in the Share Manager.</summary>
    Friend Shared Function HasWindow(windowId As String) As Boolean
        Return String.Equals(windowId, "scheduled-manager", StringComparison.Ordinal) OrElse
               String.Equals(windowId, "scheduled-history", StringComparison.Ordinal) OrElse
               String.Equals(windowId, "share-main", StringComparison.Ordinal) OrElse
               String.Equals(windowId, ServerWindowSpec.WindowId, StringComparison.Ordinal) OrElse
               String.Equals(windowId, ExternalControlPage.WindowId, StringComparison.Ordinal)
    End Function

    Private Shared Function ContainsPageId(entries As NavEntry(), pageId As String) As Boolean
        If entries Is Nothing Then Return False
        For Each entry As NavEntry In entries
            Dim page As PageNode = TryCast(entry, PageNode)
            If page Is Nothing Then Continue For
            If String.Equals(page.Id, pageId, StringComparison.Ordinal) Then Return True
            If page.Children IsNot Nothing AndAlso ContainsPageId(page.Children, pageId) Then Return True
        Next
        Return False
    End Function

    ' ---- slots: each owner adds its nodes here, in the order of structure/sm-shell.md 2.2 ----------------------
    ''' <summary>The unnamed top section: the overview alone. The doors to the other windows are a block of their own
    ''' of their own (owner decision, 2026-12-02): a jump row is drawn as a button there, and a jump row with no header
    ''' of its own read as a tab of the section above it. The heading is «Переход» (owner decision, 2026-12-04).</summary>
    Private Shared Function OverviewEntries(ctx As ManagerPageContext) As NavEntry()
        Return New NavEntry() {OverviewPage.Node(ctx)}
    End Function

    ''' <summary>Everything about sharing folders with a phone: the folders and disks, connecting a phone, and the
    ''' network and hosting settings of the server that serves them.</summary>
    Private Shared Function SharingEntries(ctx As ManagerPageContext) As NavEntry()
        Return New NavEntry() {FoldersPage.Node(ctx), DisksPage.Node(ctx), PhonePage.Node(ctx), InternetPage.Node(ctx),
                               NetworkPage.Node(ctx), HostingPage.Node(ctx)}
    End Function

    ''' <summary>Specification 13: exchange-account, exchange-publishing, exchange-clipboard, drive (external-control is its own window, FMSWIN-0778).</summary>
    Private Shared Function AccountEntries(ctx As ManagerPageContext) As NavEntry()
        Return New NavEntry() {ExchangeAccountPage.Node(ctx), PublishingPage.Node(ctx), ClipboardPage.Node(ctx), DrivePage.Node(ctx)}
    End Function

    ''' <summary>Specification 16: live, broadcasts.</summary>
    Private Shared Function BroadcastEntries(ctx As ManagerPageContext) As NavEntry()
        Return New NavEntry() {LivePage.Node(ctx), BroadcastsPage.Node(ctx)}
    End Function

    ''' <summary>The jump rows. Specification 15 appends JumpExchange(ctx) with the window it opens.</summary>
    Private Shared Function WindowEntries(ctx As ManagerPageContext) As NavEntry()
        Return New NavEntry() {JumpScheduled(ctx), JumpExchange(ctx)}
    End Function

    ''' <summary>The program's own pages: start and help.</summary>
    Private Shared Function SettingsEntries(ctx As ManagerPageContext) As NavEntry()
        Return New NavEntry() {StartupPage.Node(ctx), HelpPage.Node(ctx)}
    End Function

    Private Shared Function JumpScheduled(ctx As ManagerPageContext) As JumpNode
        Dim snap As ManagerSnapshotService = If(ctx IsNot Nothing AndAlso ctx.Snapshot IsNot Nothing, ctx.Snapshot, ManagerSnapshotService.Instance)
        Return New JumpNode("jump-scheduled", Localization.T("Операции по расписанию"), "app.schedule",
                            Sub(s) s.OpenWindow("scheduled-manager", Nothing)) With {
            .TargetWindow = "scheduled-manager",
            .Part = "scheduling",
            .Badge = Function() CountBadge(snap.Current.EnabledOperations)}
    End Function

    Friend Shared Function JumpExchange(ctx As ManagerPageContext) As JumpNode
        Dim snap As ManagerSnapshotService = If(ctx IsNot Nothing AndAlso ctx.Snapshot IsNot Nothing, ctx.Snapshot, ManagerSnapshotService.Instance)
        Return New JumpNode("jump-exchange", Localization.T("Сервер обмена"), "source.exchange-server",
                            Sub(s)
                                Dim shell As New KitShellSession(s)
                                shell.OpenWindow("exchange-server", Nothing)
                            End Sub) With {
            .TargetWindow = "exchange-server",
            .Availability = Function() If(ctx IsNot Nothing AndAlso ctx.Parts IsNot Nothing AndAlso
                                          (ctx.Parts.Has("exchange-server") OrElse ctx.Parts.Has("remote-admin")),
                                          Availability.Ready, Availability.Absent),
            .Badge = Function() If(snap.Current.Fails("local-exchange-server"), "!", ""),
            .BadgeTone = Function() Tone.Warning}
    End Function

    Private Shared Function CountBadge(count As Integer) As String
        Return If(count > 0, count.ToString(CultureInfo.CurrentCulture), "")
    End Function

    ''' <summary>W2 «Операции по расписанию» (structure/sm-scheduled.md 2.1; ticket FMSWIN-0403, slice 14-B): one page, no
    ''' tree. The journal and the main window are buttons of the page header.</summary>
    Friend Shared Function ScheduledManager(ctx As ManagerPageContext) As WindowSpec
        Return New WindowSpec("scheduled-manager",
                              Function() Localization.T("Операции по расписанию"),
                              Function() NavTree.[Single](ScheduledPage.Node(ctx))) With {
            .Kind = WindowKind.SinglePage,
            .Modal = False,
            .DefaultWidth = 1100,
            .DefaultHeight = 720,
            .MinWidth = 900,
            .MinHeight = 480,
            .PlacementKey = "Share_ScheduledWindowBounds",
            .ContextKey = "Share_ScheduledSettingsContext",
            .HelpSurface = "scheduled-manager",
            .Searchable = False,
            .FirstPage = "scheduled",
            .StatusLine = Function() New StatusLine With {
                .Text = ScheduledListRows.StatusLine(ctx.LastRows),
                .Tone = If(ctx.ScheduleLastFailure() IsNot Nothing, Tone.Danger, Tone.Neutral)}}
    End Function

    ''' <summary>The journal of the scheduled operations, in a window of its own, opened by the «Журнал» button.</summary>
    Friend Shared Function ScheduledJournal(ctx As ManagerPageContext) As WindowSpec
        Return New WindowSpec("scheduled-history",
                              Function() Localization.T("Журнал операций по расписанию"),
                              Function() NavTree.[Single](ScheduledHistoryPage.Node(ctx))) With {
            .Kind = WindowKind.SinglePage,
            .Modal = False,
            .DefaultWidth = 1000,
            .DefaultHeight = 640,
            .MinWidth = 860,
            .MinHeight = 420,
            .PlacementKey = "Share_ScheduledJournalBounds",
            .ContextKey = "Share_ScheduledJournalContext",
            .HelpSurface = "scheduled-manager",
            .Searchable = False,
            .FirstPage = "scheduled-history"}
    End Function

End Class
