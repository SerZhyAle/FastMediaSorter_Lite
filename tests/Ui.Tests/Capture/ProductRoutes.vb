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
                         {Step_("profile_reset_all", StepKind.Invoke)})}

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
