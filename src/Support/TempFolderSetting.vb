#If Not NETFRAMEWORK Then
Option Strict On
Option Explicit On

Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Text
Imports Microsoft.Win32

''' <summary>
''' The user's own folder for temporary files (FMSWIN-1180). A process that applies it points its TMP and TEMP
''' variables into the chosen folder, so every Path.GetTempPath() call and every child process follows. The account's
''' own TEMP is never changed, and a start never fails or asks because of this setting.
''' </summary>
Friend Module TempFolderSetting

    Friend Const RegistryPath As String = "SZA\FastMediaSorter"
    Friend Const ValueName As String = "TempFolder"
    Friend Const SubfolderName As String = "FastMediaSorter-temp"

    ''' <summary>Why the stored folder was not taken, or "". Kept until the logger is up.</summary>
    Private failure As String = ""

    <DllImport("kernel32.dll", EntryPoint:="QueryDosDeviceW", CharSet:=CharSet.Unicode)>
    Private Function QueryDosDevice(deviceName As String, target As StringBuilder, size As Integer) As Integer
    End Function

    ''' <summary>A mapped network drive or a SUBST drive: the letter belongs to the user's session, so an elevated
    ''' process of the same account does not see it.</summary>
    Private Function IsSessionDrive(letter As Char) As Boolean
        If New DriveInfo(letter & ":\").DriveType = DriveType.Network Then Return True
        Dim target As New StringBuilder(1024)
        Return QueryDosDevice(letter & ":", target, target.Capacity) <> 0 AndAlso
            target.ToString().StartsWith("\??\", StringComparison.Ordinal)
    End Function

    ''' <summary>A full path on a local drive letter: no relative, UNC or device path, no mapped network or SUBST drive,
    ''' no control character, no quote.</summary>
    Friend Function IsUsablePath(value As String, Optional sessionDrive As Func(Of Char, Boolean) = Nothing) As Boolean
        If String.IsNullOrWhiteSpace(value) OrElse value.Length < 3 Then Return False
        If Not Char.IsAsciiLetter(value(0)) OrElse value(1) <> ":"c Then Return False
        If value(2) <> "\"c AndAlso value(2) <> "/"c Then Return False
        For Each ch As Char In value
            If Char.IsControl(ch) OrElse ch = """"c Then Return False
        Next
        Return Not If(sessionDrive, AddressOf IsSessionDrive).Invoke(value(0))
    End Function

    ''' <summary>The stored folder as the settings row shows it, or "".</summary>
    Friend Function Read() As String
        Using key As RegistryKey = Registry.CurrentUser.OpenSubKey(RegistryPath)
            Return If(TryCast(key?.GetValue(ValueName), String), "")
        End Using
    End Function

    ''' <summary>Stores the chosen folder; an empty value removes it. Takes effect at the next program start.</summary>
    Friend Sub Write(value As String)
        Dim chosen As String = If(value, "").Trim()
        Using key As RegistryKey = Registry.CurrentUser.CreateSubKey(RegistryPath)
            If chosen.Length = 0 Then
                key.DeleteValue(ValueName, False)
            Else
                key.SetValue(ValueName, chosen, RegistryValueKind.String)
            End If
        End Using
    End Sub

    ''' <summary>Called once, first thing at program start.</summary>
    Friend Sub Apply()
        Try
            Using key As RegistryKey = Registry.CurrentUser.OpenSubKey(RegistryPath)
                failure = ApplyFolder(TryCast(key?.GetValue(ValueName), String),
                                      Sub(name, value) Environment.SetEnvironmentVariable(name, value))
            End Using
        Catch ex As Exception
            failure = "Temp folder setting not read: " & ex.Message
        End Try
    End Sub

    ''' <summary>Takes <paramref name="chosen"/> when it can be written to. An empty value does nothing; an unusable one
    ''' sets no variable and returns the line for the log.</summary>
    Friend Function ApplyFolder(chosen As String, setVariable As Action(Of String, String)) As String
        If String.IsNullOrEmpty(chosen) Then Return ""
        If Not IsUsablePath(chosen) Then Return "Temp folder refused, the system folder stays: " & chosen
        Try
            Dim folder As String = Path.Combine(chosen, SubfolderName)
            Directory.CreateDirectory(folder)
            Dim probe As String = Path.Combine(folder, "write-probe-" & Guid.NewGuid().ToString("N"))
            Using stream As New FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)
                stream.WriteByte(0)
                stream.Flush()
            End Using
            setVariable("TMP", folder)
            setVariable("TEMP", folder)
            Return ""
        Catch ex As Exception
            Return "Temp folder unusable, the system folder stays: " & chosen & " - " & ex.Message
        End Try
    End Function

    ''' <summary>Writes the one line about a folder that was not taken. Call once the logger is initialised.</summary>
    Friend Sub LogFailure()
        If failure.Length = 0 Then Return
        AppFileLogger.WriteLine(failure)
        failure = ""
    End Sub

End Module
#End If
