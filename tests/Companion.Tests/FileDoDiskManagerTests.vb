Option Strict On

Imports FastMediaSorterCompanion
Imports Sza.FileEngineKit
Imports Xunit

''' <summary>Where FileDO's Disk Manager is looked for, and how a refusal "already mounted by FileDO"
''' is put in plain words. No registry, no process, no file system: both are injected or pure.</summary>
<Collection(UiLanguageCollection.Name)>
Public Class FileDoDiskManagerTests

    Private Shared Function Exists(ParamArray present As String()) As Func(Of String, Boolean)
        Return Function(path) present.Contains(path, StringComparer.OrdinalIgnoreCase)
    End Function

    <Fact>
    Public Sub The_bundle_beside_the_program_is_tried_first()
        Dim found As String = FileDoDiskManager.Locate("C:\App\filedo", {"C:\FileDO"},
            Exists("C:\App\filedo\filedo_win.exe", "C:\FileDO\filedo_win.exe"))
        Assert.Equal("C:\App\filedo\filedo_win.exe", found)
    End Sub

    <Fact>
    Public Sub A_bundle_with_only_filedo_exe_falls_through_to_the_registered_installation()
        Dim found As String = FileDoDiskManager.Locate("C:\App\filedo", {"C:\Missing", "C:\FileDO"},
            Exists("C:\App\filedo\filedo.exe", "C:\FileDO\filedo_win.exe"))
        Assert.Equal("C:\FileDO\filedo_win.exe", found)
    End Sub

    <Fact>
    Public Sub Nothing_found_answers_empty_and_never_guesses_a_path()
        Assert.Equal("", FileDoDiskManager.Locate("C:\App\filedo", Array.Empty(Of String)(), Exists()))
        Assert.Equal("", FileDoDiskManager.Locate("", Nothing, Exists()))
    End Sub

    <Theory>
    <InlineData("FileDO", "C:\Program Files\FileDO\", "", "C:\Program Files\FileDO")>
    <InlineData("FileDO 26.9", "", """C:\Tools\FileDO\filedo_win.exe"",0", "C:\Tools\FileDO")>
    <InlineData("FileDO", "", "C:\Tools\FileDO\filedo_win.exe,1", "C:\Tools\FileDO")>
    <InlineData("FileDO", "", "C:\Tools\FileDO\filedo_win.exe", "C:\Tools\FileDO")>
    <InlineData("FileDO", "", "", "")>
    <InlineData("Fileable", "C:\Other", "", "")>
    <InlineData("Some FileDO plug-in", "C:\Other", "", "")>
    <InlineData("", "C:\Other", "", "")>
    Public Sub An_uninstall_entry_is_taken_only_when_it_is_FileDOs(name As String, location As String, icon As String, expected As String)
        Assert.Equal(expected, FileDoDiskManager.InstallDirFromEntry(name, location, icon))
    End Sub

    <Theory>
    <InlineData("C:\Program Files\FileDO\", "C:\Program Files\FileDO")>
    <InlineData("""C:\Tools\FileDO""", "C:\Tools\FileDO")>
    <InlineData("  ", "")>
    <InlineData(Nothing, "")>
    Public Sub FileDOs_own_InstallPath_value_names_the_folder(value As String, expected As String)
        ' The Uninstall entries of a real FileDO 26.10 carry no InstallLocation and a DisplayIcon inside
        ' C:\ProgramData\Package Cache, so only HKLM\SOFTWARE\FileDO\InstallPath finds the Disk Manager.
        Assert.Equal(expected, FileDoDiskManager.InstallDirFromInstallPath(value))
    End Sub

    <Fact>
    Public Sub Only_the_folder_comes_from_the_registry_the_file_name_is_ours()
        Dim found As String = FileDoDiskManager.Locate("", {"C:\Tools\FileDO"}, Function(p) True)
        Assert.Equal("C:\Tools\FileDO\" & FileDoDiskManager.ManagerExe, found)
        Assert.Equal("--disks", FileDoDiskManager.DisksArgument)
    End Sub

    <Fact>
    Public Sub A_disk_mounted_by_FileDO_is_said_in_plain_words_with_its_drive()
        Const reason As String = "already mounted by FileDO at D:; unmount it before sharing"
        Assert.True(DiskSharing.IsMountedByFileDo(reason))
        Dim text As String = DiskSharing.PlainReason(reason)
        Assert.Contains("D:", text)
        Assert.DoesNotContain("unmount it before sharing", text)
        Assert.DoesNotContain(";", text)
    End Sub

    <Fact>
    Public Sub A_mounted_refusal_without_a_drive_still_gets_the_plain_sentence()
        Dim text As String = DiskSharing.PlainReason("disk is already mounted by FileDO; unmount it before sharing")
        Assert.DoesNotContain("mounted by FileDO", text)
        Assert.DoesNotContain("{0}", text)
    End Sub

    <Fact>
    Public Sub Every_other_reason_is_left_exactly_as_the_worker_worded_it()
        Const custom As String = "custom worker refusal"
        Assert.False(DiskSharing.IsMountedByFileDo(custom))
        Assert.Equal(custom, DiskSharing.PlainReason(custom))
        Const outdated As String = "bundled FileDO lacks disk-sharing metadata; update FMS for Windows"
        Assert.False(DiskSharing.IsMountedByFileDo(outdated))
        Assert.Equal(Localization.T("Встроенный FileDO устарел и не поддерживает раздачу дисков. Обновите программу."), DiskSharing.PlainReason(outdated))
        Assert.Equal("", DiskSharing.PlainReason(Nothing))
        Assert.False(DiskSharing.IsMountedByFileDo(CStr(Nothing)))
    End Sub

    <Fact>
    Public Sub The_unavailable_note_and_an_operation_failure_both_use_the_plain_words()
        Dim status As New WorkerStatus With {.DiskSharingError = "already mounted by FileDO at E:; unmount it before sharing"}
        Assert.Contains("E:", DiskSharing.UnavailableText(status))
        Assert.DoesNotContain("unmount it before sharing", DiskSharing.UnavailableText(status))
        Dim failure As String = DiskSharing.FailureText(New DiskOperationRefusedException("already mounted by FileDO at E:; unmount it before sharing"))
        Assert.Contains("E:", failure)
        Assert.DoesNotContain("unmount it before sharing", failure)
    End Sub

    <Theory>
    <InlineData("""C:\Program Files\FileDO\filedo_win.exe"" ""%1""", "C:\Program Files\FileDO")>
    <InlineData("C:\Tools\FileDO\filedo_win.exe ""%1""", "C:\Tools\FileDO")>
    <InlineData("""C:\Tools\FileDO\filedo_win.exe""", "C:\Tools\FileDO")>
    <InlineData("C:\Tools\FileDO\filedo_win.exe", "C:\Tools\FileDO")>
    <InlineData("", "")>
    <InlineData(Nothing, "")>
    Public Sub FileDo_ProgId_command_line_yields_install_directory(command As String, expected As String)
        Assert.Equal(expected, FileDoDiskManager.InstallDirFromCommand(command))
    End Sub

    <Fact>
    Public Sub Locate_with_inspection_requires_answering_executable()
        Dim existsFunc As Func(Of String, Boolean) = Function(p) p.Contains("filedo_win.exe")
        ' Non-answering executable is rejected even if file exists
        Dim notAnswering As String = FileDoDiskManager.Locate("", {"C:\Bogus\FileDO"}, existsFunc, Function(p) False)
        Assert.Equal("", notAnswering)
        ' Answering executable is accepted
        Dim answering As String = FileDoDiskManager.Locate("", {"C:\Tools\FileDO"}, existsFunc, Function(p) True)
        Assert.Equal("C:\Tools\FileDO\filedo_win.exe", answering)
    End Sub

    <Fact>
    Public Sub The_five_states_of_DISK_SHARE_1_5_are_distinguished()
        ' 1. Absent: no status, FileDO not installed
        Assert.Equal(FileDoInstallationState.Absent, FileDoDiskManager.ClassifyState(Nothing, Function() ""))

        ' 2. InstalledStopped: no status or no error, FileDO installed
        Assert.Equal(FileDoInstallationState.InstalledStopped, FileDoDiskManager.ClassifyState(Nothing, Function() "C:\Tools\filedo_win.exe"))
        Dim emptyErrorStatus As New WorkerStatus With {.DiskSharingError = ""}
        Assert.Equal(FileDoInstallationState.InstalledStopped, FileDoDiskManager.ClassifyState(emptyErrorStatus, Function() "C:\Tools\filedo_win.exe"))

        ' 3. MissingDiskPayload: error mentions missing payload or cannot mount
        Dim missingPayload As New WorkerStatus With {.DiskSharingError = "bundled FileDO is missing; install optional payload"}
        Assert.Equal(FileDoInstallationState.MissingDiskPayload, FileDoDiskManager.ClassifyState(missingPayload, Function() "C:\Tools\filedo_win.exe"))

        ' 4. Incompatible: error mentions predates or incompatible schema/version
        Dim incompatible As New WorkerStatus With {.DiskSharingError = "bundled FileDO predates disk sharing; update FMS for Windows"}
        Assert.Equal(FileDoInstallationState.Incompatible, FileDoDiskManager.ClassifyState(incompatible, Function() "C:\Tools\filedo_win.exe"))

        ' 5. TransportOrIdentityFailure: error mentions LocalSystem/LocalService or pipe/identity failure
        Dim transportFail As New WorkerStatus With {.DiskSharingError = "disk sharing requires a LocalSystem holder; configure the Server service account"}
        Assert.Equal(FileDoInstallationState.TransportOrIdentityFailure, FileDoDiskManager.ClassifyState(transportFail, Function() "C:\Tools\filedo_win.exe"))
    End Sub

    <Fact>
    Public Sub Holder_vocabulary_identifies_FileDO_holder()
        Assert.True(DiskSharing.IsFileDoHolder("filedo"))
        Assert.True(DiskSharing.IsFileDoHolder("file-do"))
        Assert.True(DiskSharing.IsFileDoHolder("FileDO"))
        Assert.True(DiskSharing.IsFileDoHolder(" FILEDO "))
        Assert.False(DiskSharing.IsFileDoHolder("service"))
        Assert.False(DiskSharing.IsFileDoHolder("session"))
        Assert.False(DiskSharing.IsFileDoHolder("none"))
        Assert.False(DiskSharing.IsFileDoHolder(""))
        Assert.False(DiskSharing.IsFileDoHolder(Nothing))

        ' SharedDisk object holder check
        Assert.True(DiskSharing.IsMountedByFileDo(New SharedDisk With {.Holder = "filedo"}))
        Assert.True(DiskSharing.IsMountedByFileDo(New SharedDisk With {.Holder = "file-do"}))
        Assert.False(DiskSharing.IsMountedByFileDo(New SharedDisk With {.Holder = "session"}))
        Assert.False(DiskSharing.IsMountedByFileDo(New SharedDisk With {.Holder = "none"}))
        Assert.False(DiskSharing.IsMountedByFileDo(CType(Nothing, SharedDisk)))

        ' String overload supports both holder token and legacy message
        Assert.True(DiskSharing.IsMountedByFileDo("filedo"))
        Assert.True(DiskSharing.IsMountedByFileDo("file-do"))
        Assert.True(DiskSharing.IsMountedByFileDo("already mounted by FileDO at D:"))
        Assert.False(DiskSharing.IsMountedByFileDo("session"))
    End Sub

    Private NotInheritable Class CliDiscoveryEnv
        Implements IFileEngineDiscoveryEnvironment

        Public Property Disabled As Boolean
        Public Property ExePath As String = "C:\Shared\filedo.exe"

        Public Function GetEnvironmentVariable(name As String) As String Implements IFileEngineDiscoveryEnvironment.GetEnvironmentVariable
            If Disabled AndAlso String.Equals(name, "FMS_FILEDO_DISABLE", StringComparison.OrdinalIgnoreCase) Then Return "1"
            If String.Equals(name, "FMS_FILEDO_EXE", StringComparison.OrdinalIgnoreCase) Then Return ExePath
            Return ""
        End Function

        Public Function FileExists(path As String) As Boolean Implements IFileEngineDiscoveryEnvironment.FileExists
            Return ExePath.Length > 0 AndAlso String.Equals(path, ExePath, StringComparison.OrdinalIgnoreCase)
        End Function

        Public Function GetLastWriteTimeUtc(path As String) As DateTime Implements IFileEngineDiscoveryEnvironment.GetLastWriteTimeUtc
            Return New DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc)
        End Function

        Public Function ResolveFinalPath(path As String) As String Implements IFileEngineDiscoveryEnvironment.ResolveFinalPath
            Return path
        End Function

        Public Function ReadInstallRecords() As IReadOnlyList(Of FileEngineInstallRecord) Implements IFileEngineDiscoveryEnvironment.ReadInstallRecords
            Return Array.Empty(Of FileEngineInstallRecord)()
        End Function

        Public Function ReadRegisteredApplicationCommand(exeName As String) As String Implements IFileEngineDiscoveryEnvironment.ReadRegisteredApplicationCommand
            Return ""
        End Function

        Public Function GetPathDirectories() As IReadOnlyList(Of String) Implements IFileEngineDiscoveryEnvironment.GetPathDirectories
            Return Array.Empty(Of String)()
        End Function

        Public Function GetRealApplicationDirectory() As String Implements IFileEngineDiscoveryEnvironment.GetRealApplicationDirectory
            Return ""
        End Function

        Public Function ProbeManifest(exePath As String, timeoutMs As Integer) As FileEngineProbeOutput Implements IFileEngineDiscoveryEnvironment.ProbeManifest
            Return New FileEngineProbeOutput With {
                .Started = True,
                .ExitCode = 0,
                .StandardOutput = "{""cliVersion"":""1.2"",""schemaVersion"":1,""product"":""filedo"",""families"":[{""name"":""target-first"",""operations"":[{""name"":""copy"",""options"":[""--json"",""nohist""]}]}]}"
            }
        End Function
    End Class

    <Fact>
    Public Sub Cli_availability_delegates_to_FileEngineDiscovery_and_ClassifyState_reports_missing_disk_payload()
        Dim env As New CliDiscoveryEnv()
        Dim discovery As New FileEngineDiscovery(env)

        Assert.True(FileDoDiskManager.IsCliAvailable(discovery))
        Assert.Equal("C:\Shared\filedo.exe", FileDoDiskManager.LocateCli(discovery))
        Assert.Equal(FileDoInstallationState.MissingDiskPayload,
                     FileDoDiskManager.ClassifyState(Nothing, Function() "", Function() FileDoDiskManager.LocateCli(discovery)))

        env.Disabled = True
        Assert.False(FileDoDiskManager.IsCliAvailable(discovery))
        Assert.Equal("", FileDoDiskManager.LocateCli(discovery))
        Assert.Equal(FileDoInstallationState.Absent,
                     FileDoDiskManager.ClassifyState(Nothing, Function() "", Function() FileDoDiskManager.LocateCli(discovery)))
        Assert.Equal("--disks", FileDoDiskManager.DisksArgument)
    End Sub
End Class
