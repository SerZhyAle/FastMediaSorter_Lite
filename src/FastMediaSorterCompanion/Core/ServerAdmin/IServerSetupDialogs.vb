Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Security

''' <summary>The dialogs the first-run flow, the overview's task list and W3 open around server setup. Two implementations:
''' FormsServerSetupDialogs (today's forms, until 15-J) and KitServerSetupDialogs (15-G1 / FMSWIN-0473). owner = a top-level
''' window handle. Every member is modal and returns when its dialog has closed. FMSWIN-0393 stage 15-A3b.</summary>
Friend Interface IServerSetupDialogs
    ''' <summary>Exchange_Password_Form mode Enter (ExchangeFirstRunActions.vb:65). The typed password, or Nothing when the
    ''' person cancelled. The caller hands it to ExchangeFirstRunWizardPorts and keeps no other copy.</summary>
    Function AskPassword(owner As IntPtr) As String

    ''' <summary>The setup wizard. ports = Nothing -> New ExchangeWizardPorts() (Exchange_Server_Wizard_Form.vb:64).
    ''' Returns the wizard's result (the form's Result property), or Nothing when the person closed it before a run.</summary>
    Function ShowSetup(owner As IntPtr, ports As IExchangeWizardPorts, defaultLogin As String, firstRun As Boolean,
                       enrollThisPc As Boolean) As ExchangeWizardResult

    ''' <summary>The connection string. make(name, login) asks the server binary for the string (it starts a process: never
    ''' called on the UI thread); link(connectionString) gives the browser sign-in link or "".</summary>
    Sub ShowConnectionString(owner As IntPtr, make As Func(Of String, String, ExchangeProcess.ConnectionStringResult),
                             link As Func(Of String, String))
End Interface

''' <summary>Result of the Add / Reset account modal dialog (bridged to WinForms until FMSWIN-0473 swaps in kit D5 dialogs).</summary>
Friend NotInheritable Class AccountDialogInput
    Friend Property Login As String = ""
    Friend Property Kind As String = "member"
    ''' <summary>Nothing when the operator chose generated password; otherwise the typed secret.</summary>
    Friend Property TypedPassword As SecureString
    Friend Property SignOutEveryDevice As Boolean
End Class

''' <summary>Result of the shared invitation modal dialog.</summary>
Friend NotInheritable Class SharedInvitationInput
    Friend Property Kind As String = "member"
    ''' <summary>Nothing when generated; otherwise the typed secret.</summary>
    Friend Property TypedPassword As SecureString
End Class

''' <summary>The modal account / limits / invitation / password / picker dialogs called by pages 15-D, 15-E, 15-F.
''' Implemented by FormsServerSetupDialogs until FMSWIN-0473 replaces each with kit D4-D8 frames, keeping Ui/ free of WinForms (S3).</summary>
Friend Interface IServerAdminDialogs
    Function ShowAddAccount(owner As IntPtr, firstAccount As Boolean) As AccountDialogInput
    Function ShowResetPassword(owner As IntPtr, login As String, preferTyped As Boolean) As AccountDialogInput
    Function ShowAccountLimits(owner As IntPtr, login As String, current As ExchangeAccountLimits) As ExchangeAccountLimits
    ''' <summary>Returns True if the user chose "Set my own password" instead of the generated one.</summary>
    Function ShowGeneratedPassword(owner As IntPtr, login As String, password As SecureString, kept As Boolean,
                                   subject As ExchangePasswordSubject) As Boolean
    Sub ShowKeptPassword(owner As IntPtr, login As String, password As SecureString)
    Function PickLocalAccount(owner As IntPtr, logins As IReadOnlyList(Of String)) As String
    ''' <summary>Returns the chosen invitation kind ("member" / "guest"), or Nothing on cancel.</summary>
    Function ShowCreateInvitation(owner As IntPtr) As String
    Sub ShowInvitationCreated(owner As IntPtr, created As InvitationCreated)
    Function ShowSharedInvitation(owner As IntPtr, currentKind As String, preferTyped As Boolean) As SharedInvitationInput
End Interface

''' <summary>The implementation in force. 15-I / FMSWIN-0474: exchange-server is default on, so both setup and admin
''' dialogs use KitServerSetupDialogs without consulting KitSwitch.</summary>
Friend NotInheritable Class ServerSetupDialogs
    Private Sub New()
    End Sub

    Private Shared ReadOnly _kit As New KitServerSetupDialogs()

    Friend Shared ReadOnly Property Current As IServerSetupDialogs
        Get
            Return _kit
        End Get
    End Property

    Friend Shared ReadOnly Property Admin As IServerAdminDialogs
        Get
            Return _kit
        End Get
    End Property
End Class
