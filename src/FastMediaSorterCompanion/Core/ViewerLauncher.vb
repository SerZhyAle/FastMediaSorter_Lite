Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

''' <summary>Finds and starts the viewer (ticket FMSWIN-0401, slice 12-A1; structure sm-settings 8.4.2).
'''
''' Next to us FIRST - that is the User edition, where both programs share one
''' folder. The Server edition installs the Share Manager on its own, into its own
''' directory, so there is no viewer beside it: the lookup then falls back to the
''' User edition's recorded install location.
''' </summary>
Friend Module ViewerLauncher

    Friend Function ExePath() As String
        Try
            Dim beside As String = FirstViewerIn(IO.Path.GetDirectoryName(System.Windows.Forms.Application.ExecutablePath))
            If beside.Length > 0 Then Return beside
        Catch
        End Try

        ' The User edition's frozen Inno AppId - per-user installs land in HKCU,
        ' machine-wide ones in HKLM (and under Wow6432Node on some upgrade paths).
        Const userEditionKey As String = InstallComponentSelection.UserEditionKey
        For Each hive As Microsoft.Win32.RegistryKey In {Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine}
            For Each sub_key As String In {userEditionKey, userEditionKey.Replace("Software\", "Software\WOW6432Node\")}
                Try
                    Using k As Microsoft.Win32.RegistryKey = hive.OpenSubKey(sub_key, False)
                        If k Is Nothing Then Continue For
                        Dim loc As String = TryCast(k.GetValue("InstallLocation"), String)
                        If String.IsNullOrWhiteSpace(loc) Then Continue For
                        Dim found As String = FirstViewerIn(loc.Trim().TrimEnd(IO.Path.DirectorySeparatorChar))
                        If found.Length > 0 Then Return found
                    End Using
                Catch
                End Try
            Next
        Next
        Return ""
    End Function

    ''' <summary>False when no viewer is found or it would not start (logged).</summary>
    Friend Function Launch() As Boolean
        Dim path As String = ExePath()
        If path.Length = 0 Then Return False
        Try
            Process.Start(New ProcessStartInfo(path) With {.UseShellExecute = True})
            Return True
        Catch ex As Exception
            AppFileLogger.LogException("Opening the viewer", ex)
            Return False
        End Try
    End Function

    ''' <summary>The mainline exe in that folder, else its 32-bit sibling, else "".</summary>
    Private Function FirstViewerIn(dir As String) As String
        If String.IsNullOrEmpty(dir) Then Return ""
        For Each name As String In {"FastMediaSorter_LITE.exe", "FastMediaSorter_x86.exe"}
            Try
                Dim candidate As String = IO.Path.Combine(dir, name)
                If IO.File.Exists(candidate) Then Return candidate
            Catch
            End Try
        Next
        Return ""
    End Function

End Module
