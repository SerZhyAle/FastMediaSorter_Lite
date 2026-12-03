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

    ''' <summary>What the capture does to a control on the way.</summary>
    Friend Enum StepKind
        ''' <summary>Press a button (the UI Automation invoke pattern).</summary>
        Invoke
        ''' <summary>Press a menu item opened from an overflow menu (the UI Automation invoke pattern on MenuItem).</summary>
        InvokeMenu
        ''' <summary>Tick a check box that is off (the toggle pattern); a box that is already on stays on.</summary>
        TurnOn
    End Enum

    Friend NotInheritable Class RouteStep
        Friend Sub New(automationId As String, kind As StepKind)
            Me.AutomationId = automationId
            Me.Kind = kind
        End Sub

        Friend ReadOnly Property AutomationId As String
        Friend ReadOnly Property Kind As StepKind
    End Class

    Private Sub New(window As String, dialogId As String, hostWindow As String, arguments As String(), steps As RouteStep())
        Me.Window = window
        Me.DialogId = dialogId
        Me.HostWindow = hostWindow
        Me.Arguments = arguments
        Me.Steps = steps
    End Sub

    ''' <summary>The window id the dialog scene is declared under (a catalog window id such as settings or ask).</summary>
    Friend ReadOnly Property Window As String

    ''' <summary>The dialog or question id; the automation ID of the window the program shows.</summary>
    Friend ReadOnly Property DialogId As String

    ''' <summary>The automation ID of the program window that holds the controls of <see cref="Steps"/>.</summary>
    Friend ReadOnly Property HostWindow As String

    ''' <summary>The product landing: the command line the program already answers.</summary>
    Friend ReadOnly Property Arguments As String()

    ''' <summary>The controls pressed from the landing, in order; the dialog is shown by the last one.</summary>
    Friend ReadOnly Property Steps As IReadOnlyList(Of RouteStep)

    Private Shared Function Step_(id As String, kind As StepKind) As RouteStep
        Return New RouteStep(id, kind)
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
        New ProductRoute("ask", "exchange-connect", "settings", {"settings", "open", "devices"},
                         {Step_("devices_add", StepKind.Invoke)}),
        New ProductRoute("ask", "phone-code", "settings", {"settings", "open", "resources"},
                         {Step_("@more", StepKind.Invoke), Step_("res_ShowPhoneCode", StepKind.InvokeMenu)}),
        New ProductRoute("share-main", "dlg-signin", "share-main", {"show", "--page", "exchange-account"},
                         {Step_("acc-signin", StepKind.Invoke)}),
        New ProductRoute("exchange-server", "exchange.connstring", "exchange-server", {"show", "--page", "exchange"},
                         {Step_("exchange.server.connstring.run", StepKind.Invoke)}),
        New ProductRoute("share-main", "send-logs-consent", "share-main", {"show", "--page", "help"},
                         {Step_("managerSupportBundle", StepKind.Invoke)}),
        New ProductRoute("share-main", "dlg-ec-log", "share-main", {"show", "--page", "external-control"},
                         {Step_("ec-open-log", StepKind.Invoke)}),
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
                         {Step_("hosting.repair", StepKind.Invoke)}),
        New ProductRoute("share-main", "service-grant", "share-main", {"show", "--page", "hosting"},
                         {Step_("hosting.grant", StepKind.Invoke)}),
        New ProductRoute("share-main", "service-remove", "share-main", {"show", "--page", "hosting"},
                         {Step_("hosting.remove", StepKind.Invoke)}),
        New ProductRoute("share-main", "counters-reset", "share-main", {"show", "--page", "overview"},
                         {Step_("@more", StepKind.Invoke), Step_("counters-reset", StepKind.InvokeMenu)}),
        New ProductRoute("scheduled-manager", "scheduled-operation", "scheduled-manager", {"show", "--page", "scheduled"},
                         {Step_("managerSchedNew", StepKind.Invoke)}),
        New ProductRoute("scheduled-manager", "sched-run-all", "scheduled-manager", {"show", "--page", "scheduled"},
                         {Step_("@more", StepKind.Invoke), Step_("managerSchedRunAll", StepKind.InvokeMenu)}),
        New ProductRoute("scheduled-history", "sched-clear-history", "scheduled-history", {"show", "--page", "scheduled-history"},
                         {Step_("@more", StepKind.Invoke), Step_("managerSchedClearHistory", StepKind.InvokeMenu)}),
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
                         {Step_("remote.signin", StepKind.Invoke)})}

    ''' <summary>Every declared route.</summary>
    Friend Shared Function All() As IReadOnlyList(Of ProductRoute)
        Return Routes
    End Function

    ''' <summary>The route to a dialog of a window, or Nothing when the built program has no declared way to it.</summary>
    Friend Shared Function Find(windowId As String, dialogId As String) As ProductRoute
        For Each route As ProductRoute In Routes
            If String.Equals(route.Window, windowId, StringComparison.Ordinal) AndAlso
               String.Equals(route.DialogId, dialogId, StringComparison.Ordinal) Then Return route
        Next
        Return Nothing
    End Function

End Class
