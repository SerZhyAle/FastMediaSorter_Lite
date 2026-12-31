#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On

Imports System
Imports System.Collections.Generic
Imports fmsl.AppCommands
Imports Sza.AppCommandsKit
Imports Xunit

''' <summary>FMSWIN-1469: exit codes and refusals of the antivirus verbs. Every seam of the engine is replaced, so no
''' process starts and Defender is never touched. The class shares the engine's collection with its tests, because the
''' seams are process-wide.</summary>
<Collection("AntivirusExclusionSeams")>
Public Class AntivirusCommandsTests
    Implements IDisposable

    Private Const Folder As String = "C:\Apps\Fms"

    Private ReadOnly _fileExists As Func(Of String, Boolean) = AntivirusExclusion.FileExists
    Private ReadOnly _directoryExists As Func(Of String, Boolean) = AntivirusExclusion.DirectoryExists
    Private ReadOnly _listRootFiles As Func(Of String, IEnumerable(Of String)) = AntivirusExclusion.ListRootFiles
    Private ReadOnly _security As Func(Of String, Byte()) = AntivirusExclusion.ReadFolderSecurity
    Private ReadOnly _powerShell As Func(Of String) = AntivirusExclusion.ResolvePowerShellPath
    Private ReadOnly _captured As Func(Of String, String, AntivirusProcessRun) = AntivirusExclusion.RunCaptured
    Private ReadOnly _elevated As Func(Of String, String, Integer) = AntivirusExclusion.RunElevated

    Private _runs As Integer

    Public Sub New()
        AntivirusExclusion.FileExists = Function(path) True
        AntivirusExclusion.DirectoryExists = Function(path) True
        AntivirusExclusion.ListRootFiles = Function(path) Array.Empty(Of String)()
        AntivirusExclusion.ReadFolderSecurity = Function(path) Nothing
        AntivirusExclusion.ResolvePowerShellPath = Function() "C:\ps\powershell.exe"
        Answering(0, "")
        AntivirusExclusion.RunElevated = Function(file, args) As Integer
                                             Throw New InvalidOperationException("a command line raised a prompt")
                                         End Function
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        AntivirusExclusion.FileExists = _fileExists
        AntivirusExclusion.DirectoryExists = _directoryExists
        AntivirusExclusion.ListRootFiles = _listRootFiles
        AntivirusExclusion.ReadFolderSecurity = _security
        AntivirusExclusion.ResolvePowerShellPath = _powerShell
        AntivirusExclusion.RunCaptured = _captured
        AntivirusExclusion.RunElevated = _elevated
    End Sub

    Private Sub Answering(exitCode As Integer, output As String)
        AntivirusExclusion.RunCaptured = Function(file, args)
                                             _runs += 1
                                             Return New AntivirusProcessRun(exitCode, output)
                                         End Function
    End Sub

    Private Function Run(verb As String, Optional yes As Boolean = False, Optional elevated As Boolean = True) As AppCommandResponse
        Return AntivirusCommands.RunKit(verb, yes, "id", Folder, elevated)
    End Function

    <Fact>
    Public Sub Add_without_yes_is_a_bad_argument()
        Dim response = Run(AntivirusCommands.AddVerb)
        Assert.Equal(AppCommandReason.BadArgument, response.Reason)
        Assert.Equal(AppExitCode.Usage, response.ExitCode)
        Assert.Equal(0, _runs)
    End Sub

    <Theory>
    <InlineData("antivirus add")>
    <InlineData("antivirus remove")>
    Public Sub A_change_from_a_caller_that_is_not_elevated_needs_a_person(verb As String)
        Dim response = Run(verb, yes:=True, elevated:=False)
        Assert.Equal(AppCommandReason.NeedsPerson, response.Reason)
        Assert.Equal(AppCommandStatus.Refused, response.Status)
        Assert.Equal(AppExitCode.Permission, response.ExitCode)
        Assert.Equal(0, _runs)
    End Sub

    <Theory>
    <InlineData("antivirus status")>
    <InlineData("antivirus add")>
    <InlineData("antivirus remove")>
    Public Sub An_inactive_Defender_is_target_missing(verb As String)
        Answering(AntivirusExclusion.ExitNotActive, "")
        Dim response = Run(verb, yes:=True)
        Assert.Equal(AppCommandReason.TargetMissing, response.Reason)
        Assert.Equal(AppCommandStatus.Failed, response.Status)
        Assert.Equal(AppExitCode.NotReady, response.ExitCode)
    End Sub

    <Theory>
    <InlineData("antivirus add")>
    <InlineData("antivirus remove")>
    Public Sub A_change_the_list_does_not_confirm_fails(verb As String)
        Answering(AntivirusExclusion.ExitNotConfirmed, "state=partial")
        Dim response = Run(verb, yes:=True)
        Assert.Equal(AppCommandReason.[Error], response.Reason)
        Assert.Equal(AppExitCode.Failed, response.ExitCode)
        Assert.Contains("""state"":""partial""", AppCommandsProtocol.WriteResponseLine(response))
    End Sub

    <Fact>
    Public Sub Status_from_a_caller_that_is_not_elevated_is_done_with_state_unknown()
        Dim response = Run(AntivirusCommands.StatusVerb, elevated:=False)
        Assert.Equal(AppExitCode.Done, response.ExitCode)
        Assert.Contains("""state"":""unknown""", AppCommandsProtocol.WriteResponseLine(response))
        Assert.Contains("""paths"":[", AppCommandsProtocol.WriteResponseLine(response))
        Assert.Contains("""processes"":[", AppCommandsProtocol.WriteResponseLine(response))
    End Sub

    <Fact>
    Public Sub A_confirmed_change_is_done_and_names_the_new_state()
        Dim added = Run(AntivirusCommands.AddVerb, yes:=True)
        Assert.Equal(AppExitCode.Done, added.ExitCode)
        Assert.Contains("""state"":""excluded""", AppCommandsProtocol.WriteResponseLine(added))

        Dim removed = Run(AntivirusCommands.RemoveVerb)
        Assert.Equal(AppExitCode.Done, removed.ExitCode)
        Assert.Contains("""state"":""not-excluded""", AppCommandsProtocol.WriteResponseLine(removed))
    End Sub

    <Fact>
    Public Sub The_three_rows_are_local_oneshot_verbs()
        Dim manifest = ViewerCommandTable.Build()
        For Each verb As String In {AntivirusCommands.StatusVerb, AntivirusCommands.AddVerb, AntivirusCommands.RemoveVerb}
            Dim spec = manifest.Find(verb)
            Assert.Equal(AppCommandForward.Never, spec.Forward)
            Assert.Equal("oneshot", spec.ColdStart)
            Assert.Null(spec.Remote)
        Next
        Assert.Equal(AppCommandRisk.Safe, manifest.Find(AntivirusCommands.StatusVerb).Risk)
    End Sub

End Class
#End If
