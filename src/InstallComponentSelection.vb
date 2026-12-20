#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.IO
Imports System.Security
Imports Microsoft.Win32

''' <summary>The component choices for the installation that owns an executable directory.</summary>
Friend NotInheritable Class InstallComponentSelection
    Private Const UninstallPath As String = "Software\Microsoft\Windows\CurrentVersion\Uninstall\"
    Friend Const UserEditionKey As String = UninstallPath & "{7371E7F1-B8A8-4786-8173-5F5B2B6E6AC9}_is1"
    Friend Const ServerEditionKey As String = UninstallPath & "{A9F3C61B-4D2E-4F58-9C7A-1E6B0D3F82A4}_is1"

    Private Shared ReadOnly Bundled As New InstallComponentSelection(True, True, True)
    Private Shared ReadOnly CurrentSelection As New Lazy(Of InstallComponentSelection)(
        Function() Read(AppContext.BaseDirectory))

    Friend ReadOnly Property Sharing As Boolean
    Friend ReadOnly Property Scheduling As Boolean
    Friend ReadOnly Property ExchangeServer As Boolean

    Private Sub New(sharing As Boolean, scheduling As Boolean, exchangeServer As Boolean)
        Me.Sharing = sharing
        Me.Scheduling = scheduling
        Me.ExchangeServer = exchangeServer
    End Sub

    Friend Shared ReadOnly Property Current As InstallComponentSelection
        Get
            Return CurrentSelection.Value
        End Get
    End Property

    Friend Shared Function Read(installDirectory As String, Optional openUser As Func(Of RegistryView, RegistryKey) = Nothing) As InstallComponentSelection
        If String.IsNullOrWhiteSpace(installDirectory) Then Return Bundled
        For Each hive In {RegistryHive.CurrentUser, RegistryHive.LocalMachine}
            For Each view In {RegistryView.Registry64, RegistryView.Registry32}
                Try
                    Using root As RegistryKey = If(hive = RegistryHive.CurrentUser AndAlso openUser IsNot Nothing,
                                                   openUser.Invoke(view), RegistryKey.OpenBaseKey(hive, view))
                        Dim selection As InstallComponentSelection = ReadEntry(root, UserEditionKey, installDirectory, False)
                        If selection Is Nothing Then selection = ReadEntry(root, ServerEditionKey, installDirectory, True)
                        If selection IsNot Nothing Then Return selection
                    End Using
                Catch ex As Exception When TypeOf ex Is SecurityException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
                    TypeOf ex Is IOException OrElse TypeOf ex Is ComponentModel.Win32Exception
                    ' Without a readable registration, callers use the files shipped with this copy.
                End Try
            Next
        Next
        Return Bundled
    End Function

    Private Shared Function ReadEntry(root As RegistryKey, key As String, installDirectory As String,
                                      serverEdition As Boolean) As InstallComponentSelection
        Using entry As RegistryKey = root.OpenSubKey(key, writable:=False)
            If entry Is Nothing Then Return Nothing
            Dim registered As String = TryCast(entry.GetValue("InstallLocation"), String)
            Dim selected As String = TryCast(entry.GetValue("Inno Setup: Selected Components"), String)
            Dim deselected As String = TryCast(entry.GetValue("Inno Setup: Deselected Components"), String)
            Return FromInstallEntry(installDirectory, registered, selected, deselected, serverEdition)
        End Using
    End Function

    Friend Shared Function FromInstallEntry(installDirectory As String, registeredDirectory As String, selected As String,
                                            deselected As String, serverEdition As Boolean) As InstallComponentSelection
        If String.IsNullOrWhiteSpace(selected) OrElse Not SameDirectory(installDirectory, registeredDirectory) Then Return Nothing
        Dim chosen As HashSet(Of String) = ComponentNames(selected)
        Dim skipped As HashSet(Of String) = ComponentNames(deselected)
        Dim sharing As Boolean = serverEdition OrElse chosen.Contains("share") OrElse chosen.Contains("share\exchange")
        ' Older User installers bundled scheduling with Share. A separate, unchecked box takes precedence.
        Dim scheduling As Boolean = serverEdition OrElse chosen.Contains("scheduled") OrElse
            (sharing AndAlso Not skipped.Contains("scheduled"))
        Dim exchange As Boolean = chosen.Contains(If(serverEdition, "exchange", "share\exchange"))
        Return New InstallComponentSelection(sharing, scheduling, exchange)
    End Function

    Private Shared Function ComponentNames(value As String) As HashSet(Of String)
        Return New HashSet(Of String)(If(value, "").Split(","c, StringSplitOptions.TrimEntries Or
            StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase)
    End Function

    Private Shared Function SameDirectory(first As String, second As String) As Boolean
        If String.IsNullOrWhiteSpace(first) OrElse String.IsNullOrWhiteSpace(second) Then Return False
        Try
            Return String.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(first.Trim())),
                                 Path.TrimEndingDirectorySeparator(Path.GetFullPath(second.Trim())),
                                 StringComparison.OrdinalIgnoreCase)
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse
            TypeOf ex Is PathTooLongException
            Return False
        End Try
    End Function
End Class
#End If
