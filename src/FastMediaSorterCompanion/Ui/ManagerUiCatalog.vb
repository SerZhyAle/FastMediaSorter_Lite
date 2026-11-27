Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports Fms.UiKit.Model

Friend NotInheritable Class ManagerUiCatalog

    Private Sub New()
    End Sub

    Friend Shared Function Catalog(ctx As ManagerPageContext) As KitCatalog
        Dim dialogs As DialogScene() = ManagerAskScenes.All().Concat(ShellDialogScenes.All(ctx)).ToArray()
        Return New KitCatalog("manager",
                              New WindowSpec() {ScheduledManager(ctx), ShareMain(ctx)},
                              dialogs)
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
            New NavSection("sec-overview", "") With {.Entries = New NavEntry() {OverviewPage.Node(ctx)}},
            New NavSection("sec-sharing", Localization.T("Общий доступ")) With {.Entries = SharingEntries(ctx)},
            New NavSection("sec-account", Localization.T("Учётная запись обмена")) With {.Entries = AccountEntries(ctx)},
            New NavSection("sec-broadcasts", Localization.T("Трансляции")) With {.Entries = BroadcastEntries(ctx)},
            New NavSection("sec-windows", "") With {.Entries = WindowEntries(ctx)},
            New NavSection("sec-settings", Localization.T("Настройки")) With {.Entries = SettingsEntries(ctx)}}}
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

    ''' <summary>True when <paramref name="windowId"/> is currently declared in the Share Manager catalog.</summary>
    Friend Shared Function HasWindow(windowId As String) As Boolean
        Return String.Equals(windowId, "scheduled-manager", StringComparison.Ordinal) OrElse
               String.Equals(windowId, "share-main", StringComparison.Ordinal)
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
    ''' <summary>Specification 11: FoldersPage.Node, PhonePage.Node, InternetPage.Node, DisksPage.Node.</summary>
    Private Shared Function SharingEntries(ctx As ManagerPageContext) As NavEntry()
        Return Array.Empty(Of NavEntry)()
    End Function

    ''' <summary>Specification 13: exchange-account, exchange-publishing, exchange-clipboard, external-control, drive.</summary>
    Private Shared Function AccountEntries(ctx As ManagerPageContext) As NavEntry()
        Return Array.Empty(Of NavEntry)()
    End Function

    ''' <summary>Specification 16: live, broadcasts.</summary>
    Private Shared Function BroadcastEntries(ctx As ManagerPageContext) As NavEntry()
        Return Array.Empty(Of NavEntry)()
    End Function

    ''' <summary>The jump rows. Specification 15 appends JumpExchange(ctx) with the window it opens.</summary>
    Private Shared Function WindowEntries(ctx As ManagerPageContext) As NavEntry()
        Return New NavEntry() {JumpScheduled(ctx)}
    End Function

    ''' <summary>Specification 12: startup, network, hosting, help.</summary>
    Private Shared Function SettingsEntries(ctx As ManagerPageContext) As NavEntry()
        Return Array.Empty(Of NavEntry)()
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
                            Sub(s) s.OpenWindow("exchange-server", Nothing)) With {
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

    Friend Shared Function ScheduledManager(ctx As ManagerPageContext) As WindowSpec
        SpikeScheduled.Register(ctx)
        Return New WindowSpec("scheduled-manager", Function() Localization.T("Операции по расписанию"), Nothing) With {
            .Kind = WindowKind.Shell,
            .Modal = False,
            .FirstPage = "scheduled",
            .PlacementKey = "Share_KitScheduledBounds",
            .ContextKey = "Share_KitScheduledContext",
            .HelpSurface = "scheduled-manager",
            .Searchable = False
        }
    End Function

End Class
