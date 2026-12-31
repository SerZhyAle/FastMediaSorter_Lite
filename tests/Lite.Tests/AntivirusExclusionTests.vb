#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Security.AccessControl
Imports Xunit

''' <summary>FMSWIN-1468: target planning, script quoting and state reading. Every seam is replaced: no Defender call,
''' no elevation prompt, no file system.</summary>
<Collection("AntivirusExclusionSeams")>
Public Class AntivirusExclusionTests
    Implements IDisposable

    Private Const Install As String = "C:\Program Files\FMS"
    Private Const StagedWorker As String = "C:\ProgramData\FastMediaSorterCompanion\bin\fms-share-worker.exe"
    Private Const AdminOnly As String = "O:BAD:(A;;FA;;;SY)(A;;FA;;;BA)(A;OICIIO;GA;;;CO)(A;;0x1200a9;;;BU)"
    Private Const UserWritable As String = "O:BAD:(A;;FA;;;BA)(A;;0x1301bf;;;BU)"

    Private ReadOnly _fileExists As Func(Of String, Boolean) = AntivirusExclusion.FileExists
    Private ReadOnly _directoryExists As Func(Of String, Boolean) = AntivirusExclusion.DirectoryExists
    Private ReadOnly _listRootFiles As Func(Of String, IEnumerable(Of String)) = AntivirusExclusion.ListRootFiles
    Private ReadOnly _security As Func(Of String, Byte()) = AntivirusExclusion.ReadFolderSecurity
    Private ReadOnly _forbidden As Func(Of IEnumerable(Of String)) = AntivirusExclusion.ForbiddenFolders
    Private ReadOnly _users As Func(Of String) = AntivirusExclusion.UsersRoot
    Private ReadOnly _serviceImagePath As Func(Of String) = AntivirusExclusion.ReadServiceImagePath
    Private ReadOnly _powerShell As Func(Of String) = AntivirusExclusion.ResolvePowerShellPath
    Private ReadOnly _captured As Func(Of String, String, AntivirusProcessRun) = AntivirusExclusion.RunCaptured
    Private ReadOnly _elevated As Func(Of String, String, Integer) = AntivirusExclusion.RunElevated

    Public Sub New()
        AntivirusExclusion.DirectoryExists = Function(path) True
        AntivirusExclusion.FileExists = Function(path) Not path.EndsWith("_x86.exe", StringComparison.Ordinal)
        AntivirusExclusion.ListRootFiles = Function(folder) If(folder.EndsWith("\app", StringComparison.Ordinal),
            New String() {Path.Combine(folder, "FastMediaSorter_LITE.dll"), Path.Combine(folder, "FastMediaSorter_LITE.deps.json"),
                          Path.Combine(folder, "Sza.AtomicFile.dll"), Path.Combine(folder, "LibVLCSharp.dll")},
            New String() {Path.Combine(folder, "Sza.UiKit.dll"), Path.Combine(folder, "other.dll"), Path.Combine(folder, "Sza.notes.txt")})
        UseAcl(AdminOnly)
        AntivirusExclusion.ForbiddenFolders = Function() New String() {"C:\Program Files", "C:\Windows"}
        AntivirusExclusion.UsersRoot = Function() "C:\Users"
        AntivirusExclusion.ReadServiceImagePath = Function() String.Empty
        AntivirusExclusion.ResolvePowerShellPath = Function() "C:\ps\powershell.exe"
        AntivirusExclusion.RunCaptured = Function(file, args) Fail(Of AntivirusProcessRun)(New InvalidOperationException("unexpected run"))
        AntivirusExclusion.RunElevated = Function(file, args) Fail(Of Integer)(New InvalidOperationException("unexpected prompt"))
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        AntivirusExclusion.FileExists = _fileExists
        AntivirusExclusion.DirectoryExists = _directoryExists
        AntivirusExclusion.ListRootFiles = _listRootFiles
        AntivirusExclusion.ReadFolderSecurity = _security
        AntivirusExclusion.ForbiddenFolders = _forbidden
        AntivirusExclusion.UsersRoot = _users
        AntivirusExclusion.ReadServiceImagePath = _serviceImagePath
        AntivirusExclusion.ResolvePowerShellPath = _powerShell
        AntivirusExclusion.RunCaptured = _captured
        AntivirusExclusion.RunElevated = _elevated
    End Sub

    Private Shared Function Fail(Of T)(problem As Exception) As T
        Throw problem
    End Function

    Private Shared Sub UseAcl(sddl As String)
        Dim descriptor As New RawSecurityDescriptor(sddl)
        Dim binary(descriptor.BinaryLength - 1) As Byte
        descriptor.GetBinaryForm(binary, 0)
        AntivirusExclusion.ReadFolderSecurity = Function(folder) binary
    End Sub

    <Fact>
    Public Sub An_admin_only_folder_is_the_single_path_target()
        Dim targets = AntivirusExclusion.PlanAddTargets(Install & "\")
        Assert.Equal(New String() {Install}, targets.Paths.ToArray())
        Assert.Equal(5, targets.Processes.Count)
        Assert.DoesNotContain(Install & "\FastMediaSorter_x86.exe", targets.Processes)
    End Sub

    <Theory>
    <InlineData(UserWritable)>
    <InlineData("O:BUD:(A;;FA;;;BA)")>
    <InlineData("O:BAD:(A;;GW;;;BU)")>
    <InlineData("O:BAD:(A;;FA;;;CO)")>
    <InlineData("O:BAD:(A;OICIIO;GA;;;BU)")>
    Public Sub A_user_writable_folder_gives_file_targets_only(sddl As String)
        UseAcl(sddl)
        Dim targets = AntivirusExclusion.PlanAddTargets(Install)
        Assert.DoesNotContain(Install, targets.Paths)
        Assert.Contains(Install & "\Sza.UiKit.dll", targets.Paths)
        Assert.Contains(Install & "\app\FastMediaSorter_LITE.dll", targets.Paths)
        Assert.Contains(Install & "\app\Sza.AtomicFile.dll", targets.Paths)
        Assert.DoesNotContain(Install & "\other.dll", targets.Paths)
        Assert.DoesNotContain(Install & "\app\LibVLCSharp.dll", targets.Paths)
        Assert.DoesNotContain(Install & "\app", targets.Paths)
        Assert.Equal(targets.Processes.Count + 3, targets.Paths.Count)
    End Sub

    <Fact>
    Public Sub An_unreadable_acl_counts_as_user_writable()
        AntivirusExclusion.ReadFolderSecurity = Function(folder) Fail(Of Byte())(New UnauthorizedAccessException())
        Assert.False(AntivirusExclusion.IsAdminOnlyFolder(Install))
    End Sub

    <Theory>
    <InlineData("C:\")>
    <InlineData("\\server\share\")>
    <InlineData("C:\Program Files")>
    <InlineData("C:\windows\")>
    <InlineData("C:\Users")>
    <InlineData("C:\Users\anna")>
    <InlineData("C:\Users\anna\Desktop")>
    <InlineData("C:\Users\anna\Downloads")>
    <InlineData("C:\Users\Public\Documents")>
    Public Sub Broad_and_data_folders_are_forbidden(folder As String)
        Assert.True(AntivirusExclusion.IsForbiddenFolder(folder))
    End Sub

    <Fact>
    Public Sub A_program_folder_is_not_forbidden()
        Assert.False(AntivirusExclusion.IsForbiddenFolder(Install))
        Assert.False(AntivirusExclusion.IsForbiddenFolder("C:\Users\anna\Downloads\FMS"))
    End Sub

    <Fact>
    Public Sub Remove_takes_back_absent_executables_and_the_folder()
        Dim targets = AntivirusExclusion.PlanRemoveTargets(Install)
        Assert.Contains(Install, targets.Paths)
        Assert.Contains(Install & "\FastMediaSorter_x86.exe", targets.Paths)
        Assert.Contains(Install & "\FastMediaSorter_x86.exe", targets.Processes)
        Assert.Contains(Install & "\Sza.UiKit.dll", targets.Paths)
        Assert.Contains(Install & "\app\FastMediaSorter_LITE.dll", targets.Paths)
    End Sub

    <Fact>
    Public Sub A_folder_without_app_lists_the_root_only()
        AntivirusExclusion.DirectoryExists = Function(path) Not path.EndsWith("\app", StringComparison.Ordinal)
        UseAcl(UserWritable)
        Dim targets = AntivirusExclusion.PlanAddTargets(Install)
        Assert.Equal(targets.Processes.Count + 1, targets.Paths.Count)
    End Sub

    <Fact>
    Public Sub Quotes_of_every_kind_stay_inside_the_literal()
        Dim curly As String = ChrW(&H2019)
        Assert.Equal("@('a''b','c" & curly & curly & "$d')",
                     AntivirusExclusion.QuoteList(New String() {"a'b", "c" & curly & "$d"}))
        Dim arguments = AntivirusExclusion.BuildAddArguments(AntivirusExclusion.PlanAddTargets(Install))
        Assert.DoesNotContain("-EncodedCommand", arguments)
        Assert.Equal(2, arguments.Count(Function(c) c = """"c))
    End Sub

    <Theory>
    <InlineData("state=excluded" & vbCrLf, 1)>
    <InlineData("noise" & vbCrLf & "state=partial", 2)>
    <InlineData("state=not-excluded", 3)>
    <InlineData("state=whatever", 0)>
    <InlineData("", 0)>
    Public Sub The_state_line_is_read(output As String, expected As Integer)
        Assert.Equal(expected, CInt(AntivirusExclusion.ParseState(output)))
    End Sub

    <Fact>
    Public Sub Status_of_a_caller_that_is_not_elevated_is_unknown_without_a_prompt()
        AntivirusExclusion.RunCaptured = Function(file, args) New AntivirusProcessRun(1, "")
        Dim result = AntivirusExclusion.Status(Install, False)
        Assert.Equal(AntivirusExclusionOutcome.Done, result.Outcome)
        Assert.Equal(AntivirusExclusionState.Unknown, result.State)
    End Sub

    <Theory>
    <InlineData(0, 0)>
    <InlineData(1, 1)>
    <InlineData(11, 2)>
    <InlineData(5, 6)>
    Public Sub The_exit_code_of_an_add_becomes_the_outcome(exitCode As Integer, expected As Integer)
        AntivirusExclusion.RunCaptured = Function(file, args) New AntivirusProcessRun(exitCode, "")
        Assert.Equal(expected, CInt(AntivirusExclusion.Add(Install, True).Outcome))
    End Sub

    <Fact>
    Public Sub A_declined_prompt_is_cancelled()
        AntivirusExclusion.RunElevated = Function(file, args) Fail(Of Integer)(New ComponentModel.Win32Exception(1223))
        Assert.Equal(AntivirusExclusionOutcome.Cancelled, AntivirusExclusion.Remove(Install, False).Outcome)
    End Sub

    <Fact>
    Public Sub A_registered_service_of_this_installation_adds_only_its_staged_exe()
        AntivirusExclusion.ReadServiceImagePath = Function()
            Return """" & StagedWorker & """ --service --datadir ""C:\ProgramData\FastMediaSorterCompanion"" --filedo-root """ & Install & """"
        End Function

        Dim added = AntivirusExclusion.PlanAddTargets(Install)
        Assert.Equal(New String() {Install, StagedWorker}, added.Paths.ToArray())
        Assert.Contains(StagedWorker, added.Processes)
        Assert.DoesNotContain("C:\ProgramData\FastMediaSorterCompanion", added.Paths)
        Assert.DoesNotContain("C:\ProgramData\FastMediaSorterCompanion\bin", added.Paths)

        Dim removed = AntivirusExclusion.PlanRemoveTargets(Install)
        Assert.Contains(StagedWorker, removed.Paths)
        Assert.Contains(StagedWorker, removed.Processes)
        Assert.DoesNotContain("C:\ProgramData\FastMediaSorterCompanion", removed.Paths)
        Assert.DoesNotContain("C:\ProgramData\FastMediaSorterCompanion\bin", removed.Paths)
    End Sub

    <Fact>
    Public Sub A_missing_staged_exe_is_excluded_only_from_add()
        AntivirusExclusion.ReadServiceImagePath = Function()
            Return """" & StagedWorker & """ --service --datadir ""C:\ProgramData\FastMediaSorterCompanion"" --filedo-root """ & Install & """"
        End Function
        AntivirusExclusion.FileExists = Function(path) Not String.Equals(path, StagedWorker, StringComparison.OrdinalIgnoreCase)

        Dim added = AntivirusExclusion.PlanAddTargets(Install)
        Assert.DoesNotContain(StagedWorker, added.Paths)
        Assert.DoesNotContain(StagedWorker, added.Processes)

        Dim removed = AntivirusExclusion.PlanRemoveTargets(Install)
        Assert.Contains(StagedWorker, removed.Paths)
        Assert.Contains(StagedWorker, removed.Processes)
    End Sub

    <Fact>
    Public Sub A_service_registered_for_another_installation_is_ignored()
        AntivirusExclusion.ReadServiceImagePath = Function()
            Return """" & StagedWorker & """ --service --datadir ""C:\ProgramData\FastMediaSorterCompanion"" --filedo-root ""C:\Program Files\Other"""
        End Function

        Assert.Equal(String.Empty, AntivirusExclusion.StagedShareWorkerPath(Install))
        Assert.DoesNotContain(StagedWorker, AntivirusExclusion.PlanAddTargets(Install).Processes)
        Assert.DoesNotContain(StagedWorker, AntivirusExclusion.PlanRemoveTargets(Install).Processes)
    End Sub

    <Fact>
    Public Sub A_legacy_service_without_root_matches_only_when_this_install_has_the_worker()
        AntivirusExclusion.ReadServiceImagePath = Function()
            Return """" & StagedWorker & """ --service --datadir ""C:\ProgramData\FastMediaSorterCompanion"""
        End Function
        Assert.Equal(StagedWorker, AntivirusExclusion.StagedShareWorkerPath(Install))

        AntivirusExclusion.FileExists = Function(path) Not path.EndsWith("companion\fms-share-worker.exe", StringComparison.OrdinalIgnoreCase)
        Assert.Equal(String.Empty, AntivirusExclusion.StagedShareWorkerPath(Install))
    End Sub

    <Theory>
    <InlineData("""" & StagedWorker & """ --datadir ""C:\ProgramData\FastMediaSorterCompanion""")>
    <InlineData("""C:\ProgramData\FastMediaSorterCompanion\bin\other.exe"" --service")>
    <InlineData("""" & StagedWorker) >
    <InlineData("""" & StagedWorker & """ --service --filedo-root")>
    Public Sub Invalid_or_non_service_image_paths_are_ignored(imagePath As String)
        AntivirusExclusion.ReadServiceImagePath = Function() imagePath
        Assert.Equal(String.Empty, AntivirusExclusion.StagedShareWorkerPath(Install))
    End Sub
End Class
#End If
