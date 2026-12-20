Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.ComponentModel
Imports System.Runtime.InteropServices
Imports Microsoft.Win32
Imports Microsoft.Win32.SafeHandles

''' <summary>The person's registry, including in session 0 (SCHEDULED-OPERATIONS rule 31).</summary>
Public NotInheritable Class ScheduledRegistry
    Private Const SettingsPrefix As String = "Software\VB and VBA Program Settings\"
    Private Const ProgramsPrefix As String = "Software\SZA\Programs\"
    Private Const KeyRead As Integer = &H20019
    Private Const KeyWrite As Integer = &H20006

    Private Sub New()
    End Sub

    ' <Out> is required (FMSWIN-0961): a VB ByRef SafeHandle is marshalled in AND out, and the marshaller throws
    ' ArgumentNullException ("pHandle") on the Nothing it is handed before the call, so every read and write failed.
    <DllImport("advapi32.dll", ExactSpelling:=True)>
    Private Shared Function RegOpenCurrentUser(access As Integer, <Out> ByRef key As SafeRegistryHandle) As Integer
    End Function

    Friend Shared Function OpenUser(Optional writable As Boolean = False, Optional view As RegistryView = RegistryView.Default) As RegistryKey
        Dim handle As SafeRegistryHandle = Nothing
        Dim result As Integer = RegOpenCurrentUser(If(writable, KeyRead Or KeyWrite, KeyRead), handle)
        If result <> 0 Then
            handle?.Dispose()
            Throw New Win32Exception(result)
        End If
        Return RegistryKey.FromHandle(handle, view)
    End Function

    Public Shared Function ReadSetting(application As String, section As String, name As String, fallback As String) As String
        Using root As RegistryKey = OpenUser(), key As RegistryKey = root.OpenSubKey(SettingsPrefix & application & "\" & section)
            Return If(TryCast(key?.GetValue(name, Nothing, RegistryValueOptions.DoNotExpandEnvironmentNames), String), fallback)
        End Using
    End Function

    Public Shared Sub WriteSetting(application As String, section As String, name As String, value As String)
        Using root As RegistryKey = OpenUser(True), key As RegistryKey = root.CreateSubKey(SettingsPrefix & application & "\" & section)
            key.SetValue(name, value, RegistryValueKind.String)
        End Using
    End Sub

    Friend Shared Sub DeleteValue(application As String, section As String, name As String)
        Using root As RegistryKey = OpenUser(True), key As RegistryKey = root.OpenSubKey(SettingsPrefix & application & "\" & section, True)
            key?.DeleteValue(name, False)
        End Using
    End Sub

    Friend Shared Function ValueNames(application As String, section As String) As String()
        Using root As RegistryKey = OpenUser(), key As RegistryKey = root.OpenSubKey(SettingsPrefix & application & "\" & section)
            Return If(key?.GetValueNames(), Array.Empty(Of String)())
        End Using
    End Function

    ''' <summary>A SIBLING-INVOCATION install record. A stale or inaccessible record answers empty.</summary>
    Friend Shared Function InstalledExe(product As String) As String
        If String.IsNullOrWhiteSpace(product) OrElse product.IndexOfAny({"\"c, "/"c}) >= 0 Then Return ""
        Try
            Using root As RegistryKey = OpenUser(), key As RegistryKey = root.OpenSubKey(ProgramsPrefix & product)
                Dim exe As String = TryCast(key?.GetValue("Exe"), String)
                If Not String.IsNullOrWhiteSpace(exe) AndAlso IO.Path.IsPathFullyQualified(exe) AndAlso IO.File.Exists(exe) Then Return exe
            End Using
        Catch ex As Exception When TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is Security.SecurityException OrElse
                                   TypeOf ex Is IO.IOException OrElse TypeOf ex Is Win32Exception
        End Try
        Return ""
    End Function
End Class
