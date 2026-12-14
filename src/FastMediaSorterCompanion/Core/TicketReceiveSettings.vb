Option Strict On

Imports System.IO

' Ticket FMSWIN-0389: the person's two choices for receiving tickets from a phone through the exchange server (DEVICE-EXCHANGE
' 1.21 item GM) - the switch and the inbox root - kept as HKCU `SZA\FastMediaSorter` values like the Share Manager's other
' preferences (the same hive the ExchangeRegistrySettings port reads).
'
'   Share_TicketReceiveEnabled   "1" = receive, anything else (or absent) = off. OFF by default: nothing is declared to the server,
'                                nothing is listed, fetched or written until the person turns it on.
'   Share_TicketInboxFolder      the inbox root (item FD): the folder that holds new/ processing/ done/ failed/ and projects.json.
'
' Reading creates no value and no folder. `IsActive` is the one question the agent asks: switched on AND the folder is a
' fully qualified path that exists. The writers are for the settings window and the local setup command (`setup ticket-receive`);
' `Changed` tells the agent to re-evaluate.

''' <summary>The receiving switch and the inbox root, as the agent reads them.</summary>
Friend Interface ITicketReceiveSettings

    ''' <summary>The switch is on (the folder may still be missing).</summary>
    Function IsEnabled() As Boolean
    ''' <summary>The inbox root as the person set it, "" when none.</summary>
    Function InboxFolder() As String
    ''' <summary>On AND the inbox root is fully qualified AND exists: the receiver may declare its role and deposit.</summary>
    Function IsActive() As Boolean
    ''' <summary>Raised after the switch or the folder was changed through this object.</summary>
    Event Changed As EventHandler

End Interface

Friend NotInheritable Class TicketReceiveSettings
    Implements ITicketReceiveSettings

    Friend Const EnabledValueName As String = "Share_TicketReceiveEnabled"
    Friend Const InboxFolderValueName As String = "Share_TicketInboxFolder"

    ''' <summary>Both value names, so a test can assert that a dormant run wrote neither.</summary>
    Friend Shared ReadOnly AllNames As String() = {EnabledValueName, InboxFolderValueName}

    Private ReadOnly _port As IExchangeSettingsPort
    Private ReadOnly _folderExists As Func(Of String, Boolean)

    Public Event Changed As EventHandler Implements ITicketReceiveSettings.Changed

    ''' <param name="port">The string store; the registry hive by default.</param>
    ''' <param name="folderExists">Whether a folder exists; the file system by default (a test seam).</param>
    Public Sub New(Optional port As IExchangeSettingsPort = Nothing, Optional folderExists As Func(Of String, Boolean) = Nothing)
        _port = If(port, New ExchangeRegistrySettings())
        _folderExists = If(folderExists, New Func(Of String, Boolean)(AddressOf Directory.Exists))
    End Sub

    Public Function IsEnabled() As Boolean Implements ITicketReceiveSettings.IsEnabled
        Return String.Equals(_port.GetValue(EnabledValueName).Trim(), "1", StringComparison.Ordinal)
    End Function

    Public Function InboxFolder() As String Implements ITicketReceiveSettings.InboxFolder
        Return _port.GetValue(InboxFolderValueName).Trim()
    End Function

    ''' <summary>Whether the configured inbox folder is a fully qualified path that exists now (even while the switch is off).</summary>
    Public Function InboxFolderExists() As Boolean
        Return FolderExists(InboxFolder())
    End Function

    ''' <summary>Whether <paramref name="folder"/> is a fully qualified path that exists now, using the configured existence probe.</summary>
    Friend Function FolderExists(folder As String) As Boolean
        Dim candidate As String = If(folder, "").Trim()
        ' Fully qualified: "\foo" and "C:foo" are rooted but resolve against the current directory or drive.
        If candidate.Length = 0 OrElse Not Path.IsPathFullyQualified(candidate) Then Return False
        Try
            Return _folderExists(candidate)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ArgumentException
            Return False
        End Try
    End Function

    Public Function IsActive() As Boolean Implements ITicketReceiveSettings.IsActive
        Return IsEnabled() AndAlso InboxFolderExists()
    End Function

    ''' <summary>The switch; written only when it changes. For the settings window.</summary>
    Public Sub SetEnabled(enabled As Boolean)
        If IsEnabled() = enabled Then Return
        If Not Store(EnabledValueName, If(enabled, "1", "0")) Then Return
        RaiseEvent Changed(Me, EventArgs.Empty)
    End Sub

    ''' <summary>The inbox root ("" clears it); written only when it changes. For the settings window.</summary>
    Public Sub SetInboxFolder(folder As String)
        Dim value As String = If(folder, "").Trim()
        If String.Equals(InboxFolder(), value, StringComparison.Ordinal) Then Return
        If Not Store(InboxFolderValueName, value) Then Return
        RaiseEvent Changed(Me, EventArgs.Empty)
    End Sub

    ''' <summary>Applies the switch and optional inbox folder (<c>Nothing</c> keeps the current folder) for the local setup command,
    ''' raising <see cref="Changed"/> at most once. Returns False when writing failed.</summary>
    Friend Function Apply(enabled As Boolean, folder As String, ByRef changed As Boolean) As Boolean
        changed = False
        Dim previousFolder As String = InboxFolder()
        Dim folderChanged As Boolean = False
        If folder IsNot Nothing Then
            Dim trimmed As String = folder.Trim()
            If Not String.Equals(previousFolder, trimmed, StringComparison.Ordinal) Then
                If Not Store(InboxFolderValueName, trimmed) Then Return False
                folderChanged = True
            End If
        End If
        Dim enabledChanged As Boolean = (IsEnabled() <> enabled)
        If enabledChanged Then
            If Not Store(EnabledValueName, If(enabled, "1", "0")) Then
                If folderChanged Then Store(InboxFolderValueName, previousFolder)
                Return False
            End If
        End If
        changed = folderChanged OrElse enabledChanged
        If changed Then RaiseEvent Changed(Me, EventArgs.Empty)
        Return True
    End Function

    Private Function Store(name As String, value As String) As Boolean
        Try
            If value.Length = 0 AndAlso String.Equals(name, InboxFolderValueName, StringComparison.Ordinal) Then
                _port.DeleteValue(name)
            Else
                _port.SetValue(name, value)
            End If
            Return True
        Catch ex As Exception When TypeOf ex Is System.Security.SecurityException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IOException
            Return False
        End Try
    End Function

End Class
