Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

''' <summary>
''' How the built program is driven to a dialog that has no product command of its own (FMSWIN-0486, phase 2). A route is
''' the existing product landing (a command line the program already answers) plus the controls to press from there,
''' each named by the automation ID the program gives it. Nothing here is a coordinate, a key stroke or a developer
''' door: the decision of 2026-12-01 allows the existing product UI only, and an automation ID survives a language or a
''' scale change where a position would not.
''' A route ends at a question or a dialog the program shows and the capture then cancels, so no route may end at a
''' control that changes anything by itself; a route that cannot be cancelled is not declared.
''' </summary>
Friend NotInheritable Class ProductRoute

    ''' <summary>Placeholder replaced at capture launch with a generated deterministic sample PNG path.</summary>
    Friend Const SampleImageToken As String = "<sample-image>"
    ''' <summary>Placeholder replaced at capture launch with a generated deterministic sample JPEG path.</summary>
    Friend Const SampleJpegToken As String = "<sample-jpeg>"
    ''' <summary>Placeholder replaced at runtime with the sample image drive node id in <c>files.places</c>.</summary>
    Friend Const SampleDriveNodeToken As String = "<sample-drive-node>"

    ''' <summary>What the capture does to a control on the way.</summary>
    Friend Enum StepKind
        ''' <summary>Press a button (the UI Automation invoke pattern).</summary>
        Invoke
        ''' <summary>Press a menu item opened from an overflow menu (the UI Automation invoke pattern on MenuItem).</summary>
        InvokeMenu
        ''' <summary>Tick a check box that is off (the toggle pattern); a box that is already on stays on.</summary>
        TurnOn
        ''' <summary>Select a page in the window's navigation list (the selection-item pattern on its ListItem): for a page
        ''' the program draws only some seconds after its landing, so a cold-start landing on it falls back elsewhere
        ''' (external-control is drawn once the exchange account is on line, ShareLanding.IsDrawn).</summary>
        SelectPage
        ''' <summary>Select the first enabled visible item inside the <c>KitList</c> named by <c>AutomationId</c>.</summary>
        SelectFirstListItem
        ''' <summary>Move the pointer onto a control to raise its tooltip.</summary>
        Hover
        ''' <summary>Open a collapsed group by its header (the expand-collapse pattern); an open group stays open.</summary>
        Expand
    End Enum

    ''' <summary>How the route reaches and frames its capture target.</summary>
    Friend Enum RouteTargetKind
        ''' <summary>Standard modal dialog opened from a host window and captured directly.</summary>
        Dialog
        ''' <summary>Dialog opened via landing steps, then driven into a target state via <see cref="PostSteps"/>.</summary>
        DialogState
        ''' <summary>Page inside a host window reached via <see cref="Steps"/> after landing on another page.</summary>
        Page
        ''' <summary>Shown page whose open popup menu or tooltip is triggered via <see cref="PostSteps"/> and composited.</summary>
        PageOverlay
        ''' <summary>Modal kit window (<c>files</c>, <c>editor</c>) opened via viewer chrome button after <c>open</c>.</summary>
        Window
        ''' <summary>Non-kit viewer surface (<c>viewer/floating-chrome</c>) captured as a multi-HWND composite.</summary>
        ViewerSurface
    End Enum

    ''' <summary>Popup overlay kind expected after running <see cref="PostSteps"/> on a <see cref="RouteTargetKind.PageOverlay"/> route.</summary>
    Friend Enum OverlayPopupKind
        None
        Menu
        ToolTip
    End Enum

    Friend NotInheritable Class RouteStep
        Friend Sub New(automationId As String, kind As StepKind, Optional anyCopy As Boolean = False,
                       Optional ifShown As Boolean = False)
            Me.AutomationId = automationId
            Me.Kind = kind
            Me.AnyCopy = anyCopy
            Me.IfShown = ifShown
        End Sub

        Friend ReadOnly Property AutomationId As String
        Friend ReadOnly Property Kind As StepKind
        ''' <summary>The page draws one command twice under one ID (the empty state's button and the bar's): either copy
        ''' is the command, so the first one is pressed. Copies with different names still refuse.</summary>
        Friend ReadOnly Property AnyCopy As Boolean
        ''' <summary>The product offers the control only in some of its own states (a retry command after a check that
        ''' ran out of time): the step is pressed when the control shows within a short wait and skipped otherwise.</summary>
        Friend ReadOnly Property IfShown As Boolean
    End Class

    Private Sub New(window As String, dialogId As String, hostWindow As String, arguments As String(), steps As RouteStep(),
                    Optional state As String = "default",
                    Optional targetKind As RouteTargetKind = RouteTargetKind.Dialog,
                    Optional postSteps As RouteStep() = Nothing,
                    Optional overlayKind As OverlayPopupKind = OverlayPopupKind.None,
                    Optional chromePanel As String = "",
                    Optional chromeButtonKey As String = "",
                    Optional needsViewerChrome As Boolean = False)
        Me.Window = window
        Me.DialogId = dialogId
        Me.HostWindow = hostWindow
        Me.Arguments = arguments
        Me.Steps = If(steps, Array.Empty(Of RouteStep)())
        Me.State = If(String.IsNullOrEmpty(state), "default", state)
        Me.TargetKind = targetKind
        Me.PostSteps = If(postSteps, Array.Empty(Of RouteStep)())
        Me.OverlayKind = overlayKind
        Me.ChromePanel = If(chromePanel, "")
        Me.ChromeButtonKey = If(chromeButtonKey, "")
        Me.NeedsViewerChrome = needsViewerChrome
    End Sub

    ''' <summary>The window id the dialog or surface is declared under (a catalog window id or <c>viewer</c>).</summary>
    Friend ReadOnly Property Window As String

    ''' <summary>The dialog, page, or surface entry id; for dialogs, the automation ID of the window the program shows.</summary>
    Friend ReadOnly Property DialogId As String

    ''' <summary>The automation ID of the program window that holds the controls of <see cref="Steps"/>.</summary>
    Friend ReadOnly Property HostWindow As String

    ''' <summary>The product landing: the command line the program already answers.</summary>
    Friend ReadOnly Property Arguments As String()

    ''' <summary>The controls pressed from the landing, in order; the dialog is shown by the last one.</summary>
    Friend ReadOnly Property Steps As IReadOnlyList(Of RouteStep)

    ''' <summary>The target scene state this route produces (e.g. <c>default</c>, <c>error</c>, <c>menu-open</c>, <c>tooltip</c>).</summary>
    Friend ReadOnly Property State As String

    ''' <summary>How the capture host opens and composites this target.</summary>
    Friend ReadOnly Property TargetKind As RouteTargetKind

    ''' <summary>Steps executed after scaling the opened dialog or page (for <see cref="RouteTargetKind.DialogState"/> and <see cref="RouteTargetKind.PageOverlay"/>).</summary>
    Friend ReadOnly Property PostSteps As IReadOnlyList(Of RouteStep)

    ''' <summary>The popup kind expected for <see cref="RouteTargetKind.PageOverlay"/> routes.</summary>
    Friend ReadOnly Property OverlayKind As OverlayPopupKind

    ''' <summary>Automation ID of the floating <c>ChromeHost</c> panel holding the button for <see cref="RouteTargetKind.Window"/>.</summary>
    Friend ReadOnly Property ChromePanel As String

    ''' <summary>Russian localization key for the button name inside <see cref="ChromePanel"/>.</summary>
    Friend ReadOnly Property ChromeButtonKey As String

    ''' <summary>True when the route requires viewer <c>ChromePinned=1</c> and recent/folder state snapshot and restore.</summary>
    Friend ReadOnly Property NeedsViewerChrome As Boolean

    Private Shared Function Step_(id As String, kind As StepKind, Optional anyCopy As Boolean = False,
                                  Optional ifShown As Boolean = False) As RouteStep
        Return New RouteStep(id, kind, anyCopy, ifShown)
    End Function

    ''' <summary>Settings / General, the «Перенос и сброс настроек» group, opened by its own row command.</summary>
    Private Shared ReadOnly TransferLanding As String() = {"settings", "open", "general", "--row", "settings_transfer"}

    Private Shared ReadOnly ResetLanding As String() = {"settings", "open", "general", "--row", "profile_reset_all"}

    Private Shared ReadOnly Routes As ProductRoute() = {
        New ProductRoute("settings", "q.settings-defaults", "settings", TransferLanding,
                         {Step_("settings_defaults", StepKind.Invoke)}),
        New ProductRoute("settings", "q.settings-export-personal", "settings", TransferLanding,
                         {Step_("settings_export_personal", StepKind.TurnOn), Step_("settings_export", StepKind.Invoke)}),
        New ProductRoute("ask", "ask-profile-reset-confirm", "settings", ResetLanding,
                         {Step_("profile_reset_all", StepKind.Invoke)}),
        New ProductRoute("settings", "res_Edit", "settings", {"settings", "open", "resources"},
                         {Step_("res_Add", StepKind.Invoke)}),
        New ProductRoute("settings", "q.send-logs", "settings", {"settings", "open", "about", "--row", "support_send_logs"},
                         {Step_("support_send_logs", StepKind.Invoke)}),
        New ProductRoute("ask", "welcome", "settings", {"settings", "open", "general", "--row", "welcome_replay"},
                         {Step_("welcome_replay", StepKind.Invoke)}),
        New ProductRoute("ask", "ask-reset-hotkeys", "settings", {"settings", "open", "hotkeys"},
                         {Step_("hotkeys.reset-all", StepKind.Invoke)}),
        New ProductRoute("ask", "ask-reset-gesture-actions", "settings", {"settings", "open", "gestures"},
                         {Step_("gestures.reset", StepKind.Invoke)}),
        New ProductRoute("ask", "ask-clear-reading-history", "settings", {"settings", "open", "documents", "--row", "doc_clear_history"},
                         {Step_("doc-clear-history", StepKind.Invoke)}),
        New ProductRoute("ask", "ask-reset-pdf-settings", "settings", {"settings", "open", "documents-pdf", "--row", "doc_reset_pdf"},
                         {Step_("doc-reset-pdf", StepKind.Invoke)}),
        New ProductRoute("ask", "ask-reset-epub-settings", "settings", {"settings", "open", "documents-epub", "--row", "doc_reset_epub"},
                         {Step_("doc-reset-epub", StepKind.Invoke)}),
        New ProductRoute("ask", "ask-clear-text-history", "settings", {"settings", "open", "documents-text", "--row", "textdoc_clear_history"},
                         {Step_("textdoc-clear-history", StepKind.Invoke)}),
        New ProductRoute("ask", "ask-reset-html-appearance", "settings", {"settings", "open", "documents-html", "--row", "html_reset_appearance"},
                         {Step_("html-reset-appearance", StepKind.Invoke)}),
        New ProductRoute("ask", "ask-html-history-clear", "settings", {"settings", "open", "documents-html", "--row", "html_clear_history"},
                         {Step_("html-clear-history", StepKind.Invoke)}),
        New ProductRoute("ask", "ask-clear-converter-pages", "settings", {"settings", "open", "documents-converter", "--row", "doc_converter_clear"},
                         {Step_("doc-converter-clear", StepKind.Invoke)}),
        New ProductRoute("ask", "ask-clear-recent-list", "settings", {"settings", "open", "history"},
                         {Step_("history-clear", StepKind.Invoke)}),
        New ProductRoute("ask", "exchange-connect", "settings", {"settings", "open", "devices"},
                         {Step_("devices_add", StepKind.Invoke)}),
        New ProductRoute("ask", "phone-code", "settings", {"settings", "open", "resources"},
                         {Step_("@more", StepKind.Invoke), Step_("res_ShowPhoneCode", StepKind.InvokeMenu)}),
        New ProductRoute("settings", "dlg-ec-log", "settings", {"settings", "open", "external-control", "--row", "ec-log-list"},
                         {Step_("ec-open-log", StepKind.Invoke)}),
        New ProductRoute("share-main", "broadcasts", "share-main", {"show", "--page", "folders"},
                         {Step_("folders.list", StepKind.SelectFirstListItem),
                          Step_("broadcasts", StepKind.SelectPage)},
                         targetKind:=RouteTargetKind.Page),
        New ProductRoute("share-main", "server-enable", "share-main", {"show", "--page", "folders"},
                         {Step_("folders.gate.enable", StepKind.Invoke)}),
        New ProductRoute("share-main", "qr-zoom", "share-main", {"show", "--page", "folders"},
                         {Step_("folders.list", StepKind.SelectFirstListItem),
                          Step_("phone", StepKind.SelectPage),
                          Step_("phone.code.nopassword", StepKind.TurnOn),
                          Step_("phone.code.recheck", StepKind.Invoke, ifShown:=True),
                          Step_("phone.code.create", StepKind.Invoke),
                          Step_("phone.code.qr.zoom", StepKind.Invoke)},
                         state:="access"),
        New ProductRoute("share-main", "firewall-repair", "share-main", {"show", "--page", "internet"},
                         {Step_("internet.state.firewall.repair", StepKind.Invoke)},
                         state:="service"),
        New ProductRoute("share-main", "disk-options", "share-main", {"show", "--page", "folders"},
                         {Step_("folders.list", StepKind.SelectFirstListItem),
                          Step_("disks", StepKind.SelectPage),
                          Step_("disks.add", StepKind.Invoke, anyCopy:=True)},
                         state:="add"),
        New ProductRoute("share-main", "mounted-disk", "share-main", {"show", "--page", "disks"},
                         {Step_("disks.mounted", StepKind.Invoke)}),
        New ProductRoute("share-main", "bc_pick_file", "share-main", {"show", "--page", "folders"},
                         {Step_("folders.list", StepKind.SelectFirstListItem),
                          Step_("broadcasts", StepKind.SelectPage),
                          Step_("bc_create", StepKind.Invoke, anyCopy:=True)}),
        New ProductRoute("share-main", "bc_pick_folder", "share-main", {"show", "--page", "folders"},
                         {Step_("folders.list", StepKind.SelectFirstListItem),
                          Step_("broadcasts", StepKind.SelectPage),
                          Step_("@more", StepKind.Invoke), Step_("bc_create_folder", StepKind.InvokeMenu)}),
        New ProductRoute("share-main", "dlg-signin", "share-main", {"show", "--page", "exchange-account"},
                         {Step_("acc-signin", StepKind.Invoke)}),
        New ProductRoute("share-main", "dlg-password-change", "share-main", {"show", "--page", "exchange-account"},
                         {Step_("acc-change-password", StepKind.Invoke)}),
        New ProductRoute("share-main", "dlg-disconnect", "share-main", {"show", "--page", "exchange-account"},
                         {Step_("acc-disconnect", StepKind.Invoke)}),
        New ProductRoute("share-main", "dlg-account-delete", "share-main", {"show", "--page", "exchange-account"},
                         {Step_("acc-delete", StepKind.Invoke)}),
        New ProductRoute("exchange-server", "exchange.connstring", "exchange-server", {"show", "--page", "exchange"},
                         {Step_("exchange.server.connstring.run", StepKind.Invoke)}),
        New ProductRoute("share-main", "send-logs-consent", "share-main", {"show", "--page", "help"},
                         {Step_("managerSupportBundle", StepKind.Invoke)},
                         state:="within-limit"),
        New ProductRoute("share-main", "dlg-ec-log", "share-main", {"show", "--page", "exchange-account"},
                         {Step_("external-control", StepKind.SelectPage), Step_("ec-open-log", StepKind.Invoke)}),
        New ProductRoute("share-main", "withdraw-server", "share-main", {"show", "--page", "network"},
                         {Step_("network.withdraw", StepKind.Invoke)}),
        New ProductRoute("share-main", "service-switch", "share-main", {"show", "--page", "hosting"},
                         {Step_("hosting.switch", StepKind.Invoke)}),
        New ProductRoute("share-main", "service-return", "share-main", {"show", "--page", "hosting"},
                         {Step_("hosting.return", StepKind.Invoke)}),
        New ProductRoute("share-main", "service-start", "share-main", {"show", "--page", "hosting"},
                         {Step_("hosting.start", StepKind.Invoke)}),
        New ProductRoute("share-main", "service-stop", "share-main", {"show", "--page", "hosting"},
                         {Step_("hosting.stop", StepKind.Invoke)}),
        New ProductRoute("share-main", "service-restart", "share-main", {"show", "--page", "hosting"},
                         {Step_("hosting.restart", StepKind.Invoke)}),
        New ProductRoute("share-main", "service-repair", "share-main", {"show", "--page", "hosting"},
                         {Step_("hosting.repair", StepKind.Invoke)},
                         state:="no-port"),
        New ProductRoute("share-main", "service-grant", "share-main", {"show", "--page", "folders"},
                         {Step_("folders.list", StepKind.SelectFirstListItem),
                          Step_("hosting", StepKind.SelectPage),
                          Step_("hosting.grant", StepKind.Invoke)}),
        New ProductRoute("share-main", "service-remove", "share-main", {"show", "--page", "hosting"},
                         {Step_("hosting.remove", StepKind.Invoke)}),
        New ProductRoute("share-main", "counters-reset", "share-main", {"show", "--page", "overview"},
                         {Step_("counters", StepKind.Expand), Step_("counters-reset", StepKind.Invoke)}),
        New ProductRoute("scheduled-manager", "scheduled-operation", "scheduled-manager", {"show", "--page", "scheduled"},
                         {Step_("managerSchedNew", StepKind.Invoke)}),
        New ProductRoute("scheduled-manager", "sched-run-all", "scheduled-manager", {"show", "--page", "scheduled"},
                         {Step_("@more", StepKind.Invoke), Step_("managerSchedRunAll", StepKind.InvokeMenu)}),
        New ProductRoute("scheduled-history", "sched-clear-history", "scheduled-history", {"show", "--page", "scheduled-history"},
                         {Step_("managerSchedClearHistory", StepKind.Invoke)}),
        New ProductRoute("exchange-server", "exchange.setup", "exchange-server", {"show", "--page", "exchange"},
                         {Step_("exchange.server.setup.run", StepKind.Invoke)}),
        New ProductRoute("exchange-server", "exchange.account.add", "exchange-server", {"show", "--page", "exchange-accounts"},
                         {Step_("exchange.accounts.add", StepKind.Invoke)}),
        New ProductRoute("exchange-server", "exchange.inv.create.dialog", "exchange-server", {"show", "--page", "exchange-invitations"},
                         {Step_("exchange.inv.create", StepKind.Invoke)}),
        New ProductRoute("exchange-server", "exchange.reg.shared.dialog", "exchange-server", {"show", "--page", "exchange-invitations"},
                         {Step_("exchange.reg.shared.set.run", StepKind.Invoke)}),
        New ProductRoute("exchange-server", "exchange.reg.shared.off.confirm", "exchange-server", {"show", "--page", "exchange-invitations"},
                         {Step_("exchange.reg.shared.off", StepKind.Invoke)}),
        New ProductRoute("exchange-server", "exchange.cert.replace.confirm", "exchange-server", {"show", "--page", "exchange-network"},
                         {Step_("exchange.cert.replace.run", StepKind.Invoke)}),
        New ProductRoute("exchange-server", "exchange.service.fw.remove.confirm", "exchange-server", {"show", "--page", "exchange-network"},
                         {Step_("exchange.service.fw.remove", StepKind.Invoke)}),
        New ProductRoute("exchange-server", "exchange.service.stop.confirm", "exchange-server", {"show", "--page", "exchange-network"},
                         {Step_("exchange.service.stop", StepKind.Invoke)}),
        New ProductRoute("exchange-server", "exchange.service.register.confirm", "exchange-server", {"show", "--page", "exchange-network"},
                         {Step_("exchange.service.register", StepKind.Invoke)}),
        New ProductRoute("exchange-server", "exchange.service.remove.confirm", "exchange-server", {"show", "--page", "exchange-network"},
                         {Step_("exchange.service.remove", StepKind.Invoke)}),
        New ProductRoute("exchange-server", "exchange.remote.target", "exchange-server", {"show", "--page", "remote-exchange"},
                         {Step_("remote.conn.add", StepKind.Invoke)}),
        New ProductRoute("exchange-server", "exchange.admin.password", "exchange-server", {"show", "--page", "remote-exchange"},
                         {Step_("remote.signin", StepKind.Invoke)}),
        New ProductRoute("exchange-server", "exchange.radmin.qr.dialog", "exchange-server", {"show", "--page", "exchange-remote-admin"},
                         {Step_("exchange.radmin.qr.run", StepKind.Invoke)}),
        New ProductRoute("exchange-server", "exchange.account.add", "exchange-server", {"show", "--page", "exchange-accounts"},
                         {Step_("exchange.accounts.add", StepKind.Invoke)},
                         state:="error", targetKind:=RouteTargetKind.DialogState,
                         postSteps:={Step_("save", StepKind.Invoke)}),
        New ProductRoute("share-main", "resource-params", "share-main", {"show", "--page", "folders"},
                         {Step_("folders.add", StepKind.Invoke)},
                         state:="add"),
        New ProductRoute("share-main", "resource-params", "share-main", {"show", "--page", "folders"},
                         {Step_("folders.add", StepKind.Invoke)},
                         state:="invalid", targetKind:=RouteTargetKind.DialogState,
                         postSteps:={Step_("save", StepKind.Invoke)}),
        New ProductRoute("share-main", "resource-params", "share-main", {"show", "--page", "folders"},
                         {Step_("folders.list", StepKind.SelectFirstListItem), Step_("folders.edit", StepKind.Invoke)},
                         state:="edit"),
        New ProductRoute("share-main", "folders-remove", "share-main", {"show", "--page", "folders"},
                         {Step_("folders.list", StepKind.SelectFirstListItem), Step_("folders.remove", StepKind.Invoke)}),
        New ProductRoute("share-main", "dlg-signin", "share-main", {"show", "--page", "exchange-account"},
                         {Step_("acc-publish", StepKind.Invoke)},
                         state:="publish"),
        New ProductRoute("share-main", "dlg-password-change", "share-main", {"show", "--page", "exchange-account"},
                         {Step_("acc-change-password", StepKind.Invoke)},
                         state:="invalid", targetKind:=RouteTargetKind.DialogState,
                         postSteps:={Step_("save", StepKind.Invoke)}),
        New ProductRoute("share-main", "dlg-revoke-this-device", "share-main", {"show", "--page", "exchange-account"},
                         {Step_("acc-devices-list", StepKind.SelectFirstListItem), Step_("acc-revoke", StepKind.Invoke)}),
        New ProductRoute("share-main", "dlg-drv-signout", "share-main", {"show", "--page", "drive"},
                         {Step_("drv-signout", StepKind.Invoke)}),
        New ProductRoute("scheduled-manager", "sched-delete", "scheduled-manager", {"show", "--page", "scheduled"},
                         {Step_("managerSchedList", StepKind.SelectFirstListItem), Step_("managerSchedDelete", StepKind.Invoke)}),
        New ProductRoute("scheduled-manager", "scheduled-operation", "scheduled-manager", {"show", "--page", "scheduled"},
                         {Step_("managerSchedNew", StepKind.Invoke)},
                         state:="invalid", targetKind:=RouteTargetKind.DialogState,
                         postSteps:={Step_("save", StepKind.Invoke)}),
        New ProductRoute("exchange-server", "exchange.account.add", "exchange-server", {"show", "--page", "exchange-accounts"},
                         {Step_("exchange.accounts.add", StepKind.Invoke)},
                         state:="invalid", targetKind:=RouteTargetKind.DialogState,
                         postSteps:={Step_("save", StepKind.Invoke)}),
        New ProductRoute("exchange-server", "exchange.account.reset", "exchange-server", {"show", "--page", "exchange-accounts"},
                         {Step_("exchange.accounts.list", StepKind.SelectFirstListItem), Step_("exchange.accounts.reset", StepKind.Invoke)}),
        New ProductRoute("exchange-server", "exchange.account.limits", "exchange-server", {"show", "--page", "exchange-accounts"},
                         {Step_("exchange.accounts.list", StepKind.SelectFirstListItem), Step_("exchange.accounts.limits", StepKind.Invoke)}),
        New ProductRoute("exchange-server", "exchange.accounts.remove.confirm", "exchange-server", {"show", "--page", "exchange-accounts"},
                         {Step_("exchange.accounts.list", StepKind.SelectFirstListItem), Step_("exchange.accounts.remove", StepKind.Invoke)}),
        New ProductRoute("exchange-server", "exchange.inv.withdraw.confirm", "exchange-server", {"show", "--page", "exchange-invitations"},
                         {Step_("exchange.inv.list", StepKind.SelectFirstListItem), Step_("exchange.inv.withdraw", StepKind.Invoke)}),
        New ProductRoute("settings", "resources", "settings", {"settings", "open", "resources"},
                         Array.Empty(Of RouteStep)(),
                         state:="menu-open", targetKind:=RouteTargetKind.PageOverlay,
                         postSteps:={Step_("@more", StepKind.Invoke)}, overlayKind:=OverlayPopupKind.Menu),
        New ProductRoute("settings", "general", "settings", {"settings", "open", "general"},
                         Array.Empty(Of RouteStep)(),
                         state:="tooltip", targetKind:=RouteTargetKind.PageOverlay,
                         postSteps:={Step_("@collapse-all", StepKind.Hover)}, overlayKind:=OverlayPopupKind.ToolTip),
        New ProductRoute("files", "files-body", "Main_Form", {"open", SampleImageToken},
                         Array.Empty(Of RouteStep)(),
                         state:="default", targetKind:=RouteTargetKind.Window,
                         chromePanel:="chrome_Row1", chromeButtonKey:="Панель изображений", needsViewerChrome:=True),
        New ProductRoute("editor", "editor-body", "Main_Form", {"open", SampleImageToken},
                         Array.Empty(Of RouteStep)(),
                         state:="default", targetKind:=RouteTargetKind.Window,
                         chromePanel:="chrome_Row2", chromeButtonKey:="Редактировать", needsViewerChrome:=True),
        New ProductRoute("viewer", "floating-chrome", "Main_Form", {"open", SampleImageToken},
                         Array.Empty(Of RouteStep)(),
                         state:="default", targetKind:=RouteTargetKind.ViewerSurface, needsViewerChrome:=True),
        New ProductRoute("ask", "file-details", "Main_Form", {"open", SampleImageToken},
                         Array.Empty(Of RouteStep)(),
                         chromePanel:="chrome_Row1", chromeButtonKey:="О файле", needsViewerChrome:=True),
        New ProductRoute("ask", "prompt-rename-file", "Main_Form", {"open", SampleImageToken},
                         Array.Empty(Of RouteStep)(),
                         chromePanel:="chrome_Row2", chromeButtonKey:="Переименовать", needsViewerChrome:=True),
        New ProductRoute("ask", "prompt-rename-file", "Main_Form", {"open", SampleImageToken},
                         Array.Empty(Of RouteStep)(),
                         state:="invalid", targetKind:=RouteTargetKind.DialogState,
                         postSteps:={Step_("save", StepKind.Invoke)},
                         chromePanel:="chrome_Row2", chromeButtonKey:="Переименовать", needsViewerChrome:=True),
        New ProductRoute("editor", "q.editor_unsaved", "editor", {"open", SampleImageToken},
                         {Step_("cmd.rotate_left", StepKind.Invoke), Step_("cmd.close", StepKind.Invoke)},
                         chromePanel:="chrome_Row2", chromeButtonKey:="Редактировать", needsViewerChrome:=True),
        New ProductRoute("editor", "q.jpeg_recompress", "editor", {"open", SampleJpegToken},
                         {Step_("cmd.rotate_left", StepKind.Invoke), Step_("cmd.save", StepKind.Invoke)},
                         chromePanel:="chrome_Row2", chromeButtonKey:="Редактировать", needsViewerChrome:=True),
        New ProductRoute("files", "name", "files", {"open", SampleImageToken},
                         {Step_("expander:place.section.local", StepKind.Invoke),
                          Step_(SampleDriveNodeToken, StepKind.SelectPage),
                          Step_("cmd.new_folder", StepKind.Invoke)},
                         chromePanel:="chrome_Row1", chromeButtonKey:="Панель изображений", needsViewerChrome:=True),
        New ProductRoute("files", "name", "files", {"open", SampleImageToken},
                         {Step_("expander:place.section.local", StepKind.Invoke),
                          Step_(SampleDriveNodeToken, StepKind.SelectPage),
                          Step_("cmd.new_folder", StepKind.Invoke)},
                         state:="invalid", targetKind:=RouteTargetKind.DialogState,
                         postSteps:={Step_("save", StepKind.Invoke)},
                         chromePanel:="chrome_Row1", chromeButtonKey:="Панель изображений", needsViewerChrome:=True),
        New ProductRoute("files", "dest", "files", {"open", SampleImageToken},
                         {Step_("expander:place.section.local", StepKind.Invoke),
                          Step_(SampleDriveNodeToken, StepKind.SelectPage),
                          Step_("files.pane.a.list", StepKind.SelectFirstListItem),
                          Step_("cmd.to_folder.move", StepKind.Invoke)},
                         chromePanel:="chrome_Row1", chromeButtonKey:="Панель изображений", needsViewerChrome:=True),
        New ProductRoute("files", "zip", "files", {"open", SampleImageToken},
                         {Step_("expander:place.section.local", StepKind.Invoke),
                          Step_(SampleDriveNodeToken, StepKind.SelectPage),
                          Step_("files.pane.a.list", StepKind.SelectFirstListItem),
                          Step_("cmd.zip", StepKind.Invoke)},
                         chromePanel:="chrome_Row1", chromeButtonKey:="Панель изображений", needsViewerChrome:=True)}

    ''' <summary>Every declared route.</summary>
    Friend Shared Function All() As IReadOnlyList(Of ProductRoute)
        Return Routes
    End Function

    ''' <summary>The default-state dialog route to a dialog of a window, or Nothing when none is declared.</summary>
    Friend Shared Function Find(windowId As String, dialogId As String) As ProductRoute
        Return Find(windowId, dialogId, "default", isDialog:=True)
    End Function

    ''' <summary>The route matching window, entry, state, and dialog vs page/window/surface kind, or Nothing.</summary>
    Friend Shared Function Find(windowId As String, entryId As String, state As String, isDialog As Boolean) As ProductRoute
        Dim targetState As String = If(String.IsNullOrEmpty(state), "default", state)
        For Each route As ProductRoute In Routes
            Dim routeIsDialog As Boolean = (route.TargetKind = RouteTargetKind.Dialog OrElse route.TargetKind = RouteTargetKind.DialogState)
            If routeIsDialog = isDialog AndAlso
               String.Equals(route.Window, windowId, StringComparison.Ordinal) AndAlso
               String.Equals(route.DialogId, entryId, StringComparison.Ordinal) AndAlso
               String.Equals(route.State, targetState, StringComparison.Ordinal) Then Return route
        Next
        Return Nothing
    End Function

    ''' <summary>Non-kit surface entries declared for <paramref name="windowId"/> (e.g. <c>viewer/floating-chrome</c>).</summary>
    Friend Shared Function SurfaceEntries(windowId As String) As IReadOnlyList(Of ProductRoute)
        Return Routes.Where(Function(r) r.TargetKind = RouteTargetKind.ViewerSurface AndAlso
                                        String.Equals(r.Window, windowId, StringComparison.Ordinal)).ToArray()
    End Function

End Class
