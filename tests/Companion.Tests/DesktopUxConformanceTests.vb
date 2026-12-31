Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports Sza.AppCommandsKit
Imports Xunit

''' <summary>
''' APP-BEHAVIOUR gates for the Share Manager (028_SPECIFICATION_CONTRACT_SYNC_DESKTOP_APP_UX.md
''' §5). The scanners are the viewer suite's, linked, so both programs are held to one reading.
''' </summary>
Public Class DesktopUxConformanceTests

    ''' <summary>Uses of a Message outside a log call that are allowed, each with its reason.</summary>
    Private Shared ReadOnly Allowed As (File As String, Fragment As String, Reason As String)() = {
        ("ShareController.vb", "refusal.Message",
         "not an exception's text: WorkerVersionRefusedException is built from a localized sentence (WorkerIpc.vb)"),
        ("ShareManagerCommandClient.vb", "response.Message",
         "not an exception's text: AppCommandResponse.Message is a localized sentence of ShareManagerCommandText (APP-COMMANDS rule 9)"),
        ("ShareManagerAccountCli.vb", "response.Message",
         "not an exception's text: AppCommandResponse.Message is a localized sentence from account command handlers (APP-COMMANDS rule 9)"),
        ("ShareManagerScheduleCli.vb", "answer.Message",
         "not an exception's text: ScheduledCommandAnswer.Message is a localized sentence from ScheduledCommandLogic"),
        ("TrayContext.AppCommands.vb", "setupAnswer.Message",
         "not an exception's text: AppCommandResponse.Message is a localized sentence from ShareManagerSetupCli"),
        ("TrayContext.AppCommands.vb", "modeAnswer.Message",
         "not an exception's text: AppCommandResponse.Message is a localized sentence from ShareManagerAccountCli.Mode"),
        ("ShareManagerCommandClient.vb", ".Message = reply.Message",
         "not an exception's text: AppCommandResponse.Message of the manager's reply, copied into the published members"),
        ("ScheduledKitProductHost.vb", "result.Message",
         "not an exception's text: ScheduledServiceResult.Message written only to AppFileLogger.WriteLine"),
        ("SharePeerCopyDirectSftp.vb", "Dim msg As String = If(ex.Message, String.Empty)",
         "internal SSH/socket disconnect classifier in LooksLikeConnectionLimit returning Boolean; never shown to the user"),
        ("SharePeerCopyDirectSftp.vb", "LooksLikeDiskFullMessage(ex.Message)",
         "internal SFTP disk-full classifier in MapTransferException mapping to RemoteControlPeerCopyReasons.DiskFull; never shown to the user")
    }

    ''' <summary>
    ''' No exception text reaches the user (rule 6). The Share Manager never showed one; what
    ''' it did instead was write seven of them to Debug.WriteLine, which a Release build drops -
    ''' this gate keeps the first half true, AppFileLogger.LogException is the second.
    ''' </summary>
    <Fact>
    Public Sub NoExceptionTextReachesTheUser()
        Dim srcDir = FindCompanionSourceDir()
        Assert.True(srcDir IsNot Nothing, "Could not locate src\FastMediaSorterCompanion from the test binary.")

        Dim leaks As New List(Of String)()
        For Each srcPath In Directory.GetFiles(srcDir, "*.vb", SearchOption.AllDirectories)
            If srcPath.IndexOf("\obj\", StringComparison.OrdinalIgnoreCase) >= 0 Then Continue For
            If srcPath.IndexOf("\bin\", StringComparison.OrdinalIgnoreCase) >= 0 Then Continue For
            Dim name = Path.GetFileName(srcPath)
            For Each hit In ExceptionTextScanner.Scan(File.ReadAllText(srcPath))
                If Allowed.Any(Function(a) a.File = name AndAlso hit.Text.Contains(a.Fragment)) Then Continue For
                leaks.Add(name & ":" & hit.Line & "  " & hit.Text)
            Next
        Next

        Assert.True(leaks.Count = 0,
                    "An exception's Message outside a log call (APP-BEHAVIOUR rule 6):" & vbLf & String.Join(vbLf, leaks))
    End Sub

    ''' <summary>A caught exception goes to companion.log, never only to Debug output.</summary>
    <Fact>
    Public Sub No_catch_site_logs_only_to_Debug()
        Dim srcDir = FindCompanionSourceDir()
        Dim debugOnly As New List(Of String)()
        For Each srcPath In Directory.GetFiles(srcDir, "*.vb", SearchOption.AllDirectories)
            If srcPath.IndexOf("\obj\", StringComparison.OrdinalIgnoreCase) >= 0 Then Continue For
            Dim lines = File.ReadAllLines(srcPath)
            For i = 0 To lines.Length - 1
                If lines(i).Contains("Debug.WriteLine(") AndAlso lines(i).Contains("ex.Message") Then
                    debugOnly.Add(Path.GetFileName(srcPath) & ":" & (i + 1))
                End If
            Next
        Next
        Assert.True(debugOnly.Count = 0,
                    "A caught exception written only to Debug, which a Release build drops - use AppFileLogger.LogException:" &
                    vbLf & String.Join(vbLf, debugOnly))
    End Sub

    ''' <summary>
    ''' APP-BEHAVIOUR rule 8 (ticket 028 Ф-7): after FMSWIN-0475 all Share Manager windows
    ''' are WPF kit surfaces (direction set by KitWindow); no WinForms Form subclass remains
    ''' under src/FastMediaSorterCompanion/Forms.
    ''' </summary>
    <Fact>
    Public Sub Every_form_takes_its_direction_from_the_language()
        Dim srcDir = FindCompanionSourceDir()
        Dim formsDir = Path.Combine(srcDir, "Forms")
        Dim missing As New List(Of String)()
        For Each formFile In Directory.GetFiles(formsDir, "*.vb")
            Dim text = File.ReadAllText(formFile)
            If Not text.Contains("Inherits Form") Then Continue For
            Dim stem = Path.GetFileNameWithoutExtension(formFile)
            Dim applied = Directory.GetFiles(formsDir, stem & "*.vb").Any(Function(f) File.ReadAllText(f).Contains("UiLanguage.ApplyTo("))
            If Not applied Then missing.Add(stem)
        Next
        Assert.True(missing.Count = 0, "Forms that set no direction from the language: " & String.Join(", ", missing))
    End Sub

    Private Shared Function FindCompanionSourceDir() As String
        Dim dir = New DirectoryInfo(AppContext.BaseDirectory)
        While dir IsNot Nothing
            Dim candidate = Path.Combine(dir.FullName, "src", "FastMediaSorterCompanion")
            If Directory.Exists(candidate) AndAlso File.Exists(Path.Combine(candidate, "Program.vb")) Then
                Return candidate
            End If
            dir = dir.Parent
        End While
        Return Nothing
    End Function

End Class
