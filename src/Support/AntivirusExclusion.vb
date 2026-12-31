#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System
Imports System.Collections.Generic
Imports System.ComponentModel
Imports System.Diagnostics
Imports System.IO
Imports System.Security.AccessControl
Imports System.Security.Principal
Imports Microsoft.Win32

Friend Enum AntivirusExclusionState
    Unknown = 0
    Excluded = 1
    Partial_ = 2
    NotExcluded = 3
End Enum

Friend Enum AntivirusExclusionOutcome
    Done = 0
    ''' <summary>The change ran but reading Defender's list back did not confirm it.</summary>
    NotConfirmed = 1
    ''' <summary>Microsoft Defender Antivirus is not the active antivirus.</summary>
    NotActive = 2
    ''' <summary>The person declined the elevation prompt.</summary>
    Cancelled = 3
    InvalidFolder = 4
    PowerShellMissing = 5
    Failed = 6
End Enum

''' <summary>Full paths to hand to Defender: path exclusions and process exclusions.</summary>
Friend NotInheritable Class AntivirusExclusionTargets
    Friend ReadOnly Property Paths As IReadOnlyList(Of String)
    Friend ReadOnly Property Processes As IReadOnlyList(Of String)

    Friend Sub New(paths As IReadOnlyList(Of String), processes As IReadOnlyList(Of String))
        Me.Paths = paths
        Me.Processes = processes
    End Sub

    Friend Shared ReadOnly Property Empty As AntivirusExclusionTargets
        Get
            Return New AntivirusExclusionTargets(Array.Empty(Of String)(), Array.Empty(Of String)())
        End Get
    End Property
End Class

Friend NotInheritable Class AntivirusExclusionResult
    Friend ReadOnly Property Outcome As AntivirusExclusionOutcome
    Friend ReadOnly Property State As AntivirusExclusionState
    ''' <summary>The targets the call was about (for remove: everything it takes back).</summary>
    Friend ReadOnly Property Targets As AntivirusExclusionTargets

    Friend Sub New(outcome As AntivirusExclusionOutcome, state As AntivirusExclusionState, targets As AntivirusExclusionTargets)
        Me.Outcome = outcome
        Me.State = state
        Me.Targets = targets
    End Sub
End Class

''' <summary>Exit code and captured standard output of one PowerShell run.</summary>
Friend NotInheritable Class AntivirusProcessRun
    Friend ReadOnly Property ExitCode As Integer
    Friend ReadOnly Property Output As String

    Friend Sub New(exitCode As Integer, output As String)
        Me.ExitCode = exitCode
        Me.Output = If(output, String.Empty)
    End Sub
End Class

''' <summary>Puts the product's own executables into the Microsoft Defender exclusions, takes them out and reads the state
''' back (APP-COMMANDS section 22, FMSWIN-1468). Nothing here runs unless a person or a command asks for it. The caller
''' names only the installation folder; the targets are chosen here. Deliberately free of Localization, AppFileLogger and
''' CommandResult, because the Share Manager links this file.</summary>
Friend NotInheritable Class AntivirusExclusion
    Friend Const ExitDone As Integer = 0
    Friend Const ExitNotConfirmed As Integer = 1
    Friend Const ExitNotActive As Integer = 11

    Private Const ErrorCancelled As Integer = 1223
    Private Const CapturedTimeoutMs As Integer = 180000

    Friend Shared ReadOnly OwnExecutables As IReadOnlyList(Of String) = New String() {
        "FastMediaSorter_LITE.exe",
        "FastMediaSorter_x86.exe",
        "FastMediaSorterCompanion.exe",
        "companion\fms-share-worker.exe",
        "exchange\fms-exchange-server.exe",
        "filedo\filedo.exe"}

    Private Const ShareWorkerRelativePath As String = "companion\fms-share-worker.exe"
    Private Const ShareWorkerExeName As String = "fms-share-worker.exe"
    Private Const ShareServiceRegistryPath As String = "SYSTEM\CurrentControlSet\Services\FastMediaSorterCompanionSFTP"

    ' WriteData, AppendData, DeleteSubdirectoriesAndFiles, Delete, ChangePermissions, TakeOwnership, GENERIC_WRITE, GENERIC_ALL.
    Private Const WriteMask As Integer = &H2 Or &H4 Or &H40 Or &H10000 Or &H40000 Or &H80000 Or &H40000000 Or &H10000000

    Private Const TrustedInstallerSid As String = "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464"
    Private Const CreatorOwnerSid As String = "S-1-3-0"

    Private Sub New()
    End Sub

    ' Seams: a test replaces them, so no UAC prompt opens and Defender is never called.
    Friend Shared FileExists As Func(Of String, Boolean) = AddressOf File.Exists
    Friend Shared DirectoryExists As Func(Of String, Boolean) = AddressOf Directory.Exists
    Friend Shared ListRootFiles As Func(Of String, IEnumerable(Of String)) = Function(folder) Directory.GetFiles(folder)
    Friend Shared ReadFolderSecurity As Func(Of String, Byte()) = AddressOf DefaultFolderSecurity
    Friend Shared ForbiddenFolders As Func(Of IEnumerable(Of String)) = AddressOf DefaultForbiddenFolders
    Friend Shared UsersRoot As Func(Of String) = AddressOf DefaultUsersRoot
    Friend Shared ReadServiceImagePath As Func(Of String) = AddressOf DefaultServiceImagePath
    Friend Shared ResolvePowerShellPath As Func(Of String) = AddressOf DefaultPowerShellPath
    ''' <summary>For a caller that is already elevated (and for the unprivileged status probe): no window, output captured.</summary>
    Friend Shared RunCaptured As Func(Of String, String, AntivirusProcessRun) = AddressOf StartCapturedAndWait
    ''' <summary>The interactive way of a caller that is not elevated: Windows asks for elevation, only the exit code returns.</summary>
    Friend Shared RunElevated As Func(Of String, String, Integer) = AddressOf StartElevatedAndWait

    ' ---- Target planning ----

    ''' <summary>A rooted, non-root folder without its trailing separator, or an empty string.</summary>
    Friend Shared Function NormalizeFolder(rawPath As String) As String
        If String.IsNullOrWhiteSpace(rawPath) Then Return String.Empty
        Dim candidate As String = rawPath.Trim()
        If candidate.IndexOfAny(Path.GetInvalidPathChars()) >= 0 OrElse
           candidate.IndexOfAny(New Char() {""""c, ChrW(13), ChrW(10), ChrW(0)}) >= 0 Then
            Return String.Empty
        End If
        If Not Path.IsPathFullyQualified(candidate) Then Return String.Empty
        Dim fullPath As String
        Try
            fullPath = Path.GetFullPath(candidate)
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse TypeOf ex Is PathTooLongException
            Return String.Empty
        End Try
        Dim trimmed As String = TrimSeparators(fullPath)
        If trimmed.Length = 0 OrElse SamePath(trimmed, TrimSeparators(Path.GetPathRoot(fullPath))) Then Return String.Empty
        Return trimmed
    End Function

    ''' <summary>What add excludes and status asks about: the present executables as processes; as paths the installation
    ''' folder where only administrators can write to it, otherwise the present executables and the product's own libraries (<see cref="OwnLibraries"/>).</summary>
    Friend Shared Function PlanAddTargets(installFolder As String) As AntivirusExclusionTargets
        Dim folder As String = NormalizeFolder(installFolder)
        If folder.Length = 0 OrElse Not DirectoryExists.Invoke(folder) Then Return AntivirusExclusionTargets.Empty

        Dim processes As New List(Of String)()
        For Each relative As String In OwnExecutables
            Dim full As String = Path.Combine(folder, relative)
            If FileExists.Invoke(full) Then processes.Add(full)
        Next
        If processes.Count = 0 Then Return AntivirusExclusionTargets.Empty

        Dim paths As New List(Of String)()
        If Not IsForbiddenFolder(folder) AndAlso IsAdminOnlyFolder(folder) Then
            paths.Add(folder)
        Else
            paths.AddRange(processes)
            paths.AddRange(OwnLibraries(folder))
        End If

        Dim stagedWorker As String = StagedShareWorkerPath(folder)
        If stagedWorker.Length > 0 AndAlso FileExists.Invoke(stagedWorker) Then
            AddUniquePath(processes, stagedWorker)
            AddUniquePath(paths, stagedWorker)
        End If
        Return New AntivirusExclusionTargets(paths, processes)
    End Function

    ''' <summary>What remove takes back: every own executable (present or not), the present own libraries, the installation
    ''' folder (which covers the whole-folder exclusion of the FMSWIN-1178 button) and the registered service's staged
    ''' worker copy when it belongs to this installation. Works when the folder is gone.</summary>
    Friend Shared Function PlanRemoveTargets(installFolder As String) As AntivirusExclusionTargets
        Dim folder As String = NormalizeFolder(installFolder)
        If folder.Length = 0 Then Return AntivirusExclusionTargets.Empty

        Dim processes As New List(Of String)()
        For Each relative As String In OwnExecutables
            processes.Add(Path.Combine(folder, relative))
        Next
        Dim paths As New List(Of String)(processes)
        If DirectoryExists.Invoke(folder) Then paths.AddRange(OwnLibraries(folder))
        paths.Add(folder)

        Dim stagedWorker As String = StagedShareWorkerPath(folder)
        If stagedWorker.Length > 0 Then
            AddUniquePath(processes, stagedWorker)
            AddUniquePath(paths, stagedWorker)
        End If
        Return New AntivirusExclusionTargets(paths, processes)
    End Function

    ''' <summary>Full path of the Server edition service's staged share worker when the registered service belongs to
    ''' <paramref name="installFolder"/>; otherwise an empty string. Only the executable file itself is ever returned,
    ''' never its ProgramData parent folder (APP-COMMANDS section 22 paragraph 5).</summary>
    Friend Shared Function StagedShareWorkerPath(installFolder As String) As String
        Dim folder As String = NormalizeFolder(installFolder)
        If folder.Length = 0 Then Return String.Empty
        Dim imagePath As String = ReadServiceImagePath.Invoke()
        If String.IsNullOrWhiteSpace(imagePath) Then Return String.Empty

        Dim exeRaw As String = String.Empty
        Dim rest As String = String.Empty
        If Not SplitCommandLine(imagePath, exeRaw, rest) Then Return String.Empty
        If Not HasSwitchToken(rest, "--service") Then Return String.Empty

        Dim exePath As String = NormalizeFile(Environment.ExpandEnvironmentVariables(exeRaw))
        If exePath.Length = 0 Then Return String.Empty
        If Not String.Equals(Path.GetFileName(exePath), ShareWorkerExeName, StringComparison.OrdinalIgnoreCase) Then
            Return String.Empty
        End If

        Dim recordedRoot As String = String.Empty
        Dim hasRootFlag As Boolean = TryReadOptionValue(rest, "--filedo-root", recordedRoot)
        If hasRootFlag Then
            Dim normalizedRoot As String = NormalizeFolder(Environment.ExpandEnvironmentVariables(recordedRoot))
            If normalizedRoot.Length = 0 OrElse Not SamePath(normalizedRoot, folder) Then Return String.Empty
        Else
            If Not FileExists.Invoke(Path.Combine(folder, ShareWorkerRelativePath)) Then Return String.Empty
        End If

        Return exePath
    End Function

    Private Shared Function NormalizeFile(rawPath As String) As String
        If String.IsNullOrWhiteSpace(rawPath) Then Return String.Empty
        Dim candidate As String = rawPath.Trim()
        If candidate.IndexOfAny(Path.GetInvalidPathChars()) >= 0 OrElse
           candidate.IndexOfAny(New Char() {""""c, ChrW(13), ChrW(10), ChrW(0)}) >= 0 Then
            Return String.Empty
        End If
        If Not Path.IsPathFullyQualified(candidate) Then Return String.Empty
        Try
            Dim fullPath As String = Path.GetFullPath(candidate)
            If fullPath.EndsWith("\"c) OrElse fullPath.EndsWith("/"c) Then Return String.Empty
            Return fullPath
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse TypeOf ex Is PathTooLongException
            Return String.Empty
        End Try
    End Function

    Private Shared Function SplitCommandLine(commandLine As String, ByRef program As String, ByRef rest As String) As Boolean
        program = String.Empty
        rest = String.Empty
        If String.IsNullOrWhiteSpace(commandLine) Then Return False
        Dim text As String = commandLine.Trim()
        If text.StartsWith("""", StringComparison.Ordinal) Then
            Dim close As Integer = text.IndexOf(""""c, 1)
            If close < 0 Then Return False
            program = text.Substring(1, close - 1)
            rest = text.Substring(close + 1)
            Return program.Length > 0
        End If
        Dim space As Integer = text.IndexOfAny(New Char() {" "c, ControlChars.Tab})
        If space < 0 Then
            program = text
            rest = String.Empty
        Else
            program = text.Substring(0, space)
            rest = text.Substring(space)
        End If
        Return program.Length > 0
    End Function

    Private Shared Function HasSwitchToken(args As String, switchName As String) As Boolean
        Dim index As Integer = 0
        While index < args.Length
            While index < args.Length AndAlso Char.IsWhiteSpace(args(index))
                index += 1
            End While
            If index >= args.Length Then Return False
            Dim token As String = String.Empty
            If Not ReadNextToken(args, index, token) Then Return False
            If String.Equals(token, switchName, StringComparison.OrdinalIgnoreCase) Then Return True
        End While
        Return False
    End Function

    Private Shared Function TryReadOptionValue(args As String, optionName As String, ByRef value As String) As Boolean
        value = String.Empty
        Dim index As Integer = 0
        While index < args.Length
            While index < args.Length AndAlso Char.IsWhiteSpace(args(index))
                index += 1
            End While
            If index >= args.Length Then Return False
            Dim token As String = String.Empty
            If Not ReadNextToken(args, index, token) Then Return False
            If String.Equals(token, optionName, StringComparison.OrdinalIgnoreCase) Then
                While index < args.Length AndAlso Char.IsWhiteSpace(args(index))
                    index += 1
                End While
                If index >= args.Length Then Return True
                Dim optionValue As String = String.Empty
                If ReadNextToken(args, index, optionValue) Then value = optionValue
                Return True
            End If
        End While
        Return False
    End Function

    Private Shared Function ReadNextToken(text As String, ByRef index As Integer, ByRef token As String) As Boolean
        token = String.Empty
        If index >= text.Length Then Return False
        If text(index) = """"c Then
            Dim close As Integer = text.IndexOf(""""c, index + 1)
            If close < 0 Then Return False
            token = text.Substring(index + 1, close - index - 1)
            index = close + 1
            Return True
        End If
        Dim start As Integer = index
        While index < text.Length AndAlso Not Char.IsWhiteSpace(text(index))
            index += 1
        End While
        token = text.Substring(start, index - start)
        Return token.Length > 0
    End Function

    Private Shared Sub AddUniquePath(target As List(Of String), candidate As String)
        For Each existing As String In target
            If SamePath(existing, candidate) Then Return
        Next
        target.Add(candidate)
    End Sub

    Private Shared Function DefaultServiceImagePath() As String
        Try
            Using key As RegistryKey = Registry.LocalMachine.OpenSubKey(ShareServiceRegistryPath)
                Return If(TryCast(key?.GetValue("ImagePath"), String), String.Empty)
            End Using
        Catch ex As Exception
            Return String.Empty
        End Try
    End Function

    ''' <summary>The folder beside the executables that holds the managed assemblies: the programs' code is there, not in the exe files.</summary>
    Private Const AssemblyFolderName As String = "app"

    ''' <summary>The product's own libraries in the installation folder and in its <c>app</c> folder, by name: <c>Sza.*.dll</c> and
    ''' <c>FastMediaSorter*.dll</c>. A third-party library is never one (APP-COMMANDS section 22 paragraph 5).</summary>
    Private Shared Function OwnLibraries(folder As String) As List(Of String)
        Dim found As List(Of String) = OwnLibrariesIn(folder)
        Dim assemblies As String = Path.Combine(folder, AssemblyFolderName)
        If DirectoryExists.Invoke(assemblies) Then found.AddRange(OwnLibrariesIn(assemblies))
        found.Sort(StringComparer.OrdinalIgnoreCase)
        Return found
    End Function

    Private Shared Function OwnLibrariesIn(folder As String) As List(Of String)
        Dim found As New List(Of String)()
        Try
            For Each file As String In ListRootFiles.Invoke(folder)
                Dim name As String = Path.GetFileName(file)
                If name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) AndAlso
                   (name.StartsWith("Sza.", StringComparison.OrdinalIgnoreCase) OrElse
                    name.StartsWith("FastMediaSorter", StringComparison.OrdinalIgnoreCase)) Then
                    found.Add(file)
                End If
            Next
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            ' An unlisted folder only narrows the targets.
            found.Clear()
        End Try
        Return found
    End Function

    ''' <summary>True for a folder that must never be a whole-folder target: a drive or share root, the system and program
    ''' roots, the users root, a profile root, the desktop, downloads, documents and temporary folders.</summary>
    Friend Shared Function IsForbiddenFolder(folder As String) As Boolean
        Dim normalized As String = NormalizeFolder(folder)
        If normalized.Length = 0 Then Return True
        For Each forbidden As String In ForbiddenFolders.Invoke()
            If Not String.IsNullOrEmpty(forbidden) AndAlso SamePath(normalized, TrimSeparators(forbidden)) Then Return True
        Next

        Dim users As String = TrimSeparators(UsersRoot.Invoke())
        If users.Length = 0 Then Return False
        If SamePath(normalized, users) Then Return True
        If Not normalized.StartsWith(users & "\", StringComparison.OrdinalIgnoreCase) Then Return False
        Dim parts As String() = normalized.Substring(users.Length + 1).Split("\"c)
        If parts.Length = 1 Then Return True
        If parts.Length <> 2 Then Return False
        For Each name As String In New String() {"Desktop", "Downloads", "Documents"}
            If String.Equals(parts(1), name, StringComparison.OrdinalIgnoreCase) Then Return True
        Next
        Return False
    End Function

    ''' <summary>True only when the folder's owner and every principal allowed to change it is SYSTEM, Administrators,
    ''' TrustedInstaller or an inherit-only CREATOR OWNER. Anything that cannot be read counts as user-writable.</summary>
    Friend Shared Function IsAdminOnlyFolder(folder As String) As Boolean
        Try
            Dim binary As Byte() = ReadFolderSecurity.Invoke(folder)
            If binary Is Nothing Then Return False
            Dim descriptor As New RawSecurityDescriptor(binary, 0)
            If descriptor.Owner Is Nothing OrElse Not IsAdministrative(descriptor.Owner) Then Return False
            ' No DACL at all grants everyone everything.
            If descriptor.DiscretionaryAcl Is Nothing Then Return False

            For Each ace As GenericAce In descriptor.DiscretionaryAcl
                Dim known As QualifiedAce = TryCast(ace, QualifiedAce)
                If known Is Nothing Then Return False
                If known.AceQualifier <> AceQualifier.AccessAllowed Then Continue For
                If (known.AccessMask And WriteMask) = 0 Then Continue For
                If IsAdministrative(known.SecurityIdentifier) Then Continue For
                If known.SecurityIdentifier.Value = CreatorOwnerSid AndAlso
                   (known.AceFlags And AceFlags.InheritOnly) = AceFlags.InheritOnly Then Continue For
                Return False
            Next
            Return True
        Catch ex As Exception
            Return False
        End Try
    End Function

    Private Shared Function IsAdministrative(sid As SecurityIdentifier) As Boolean
        Return sid.Value = "S-1-5-18" OrElse sid.Value = "S-1-5-32-544" OrElse sid.Value = TrustedInstallerSid
    End Function

    Private Shared Function DefaultFolderSecurity(folder As String) As Byte()
        Return New DirectoryInfo(folder).GetAccessControl(AccessControlSections.Access Or AccessControlSections.Owner).
            GetSecurityDescriptorBinaryForm()
    End Function

    Private Shared Function DefaultForbiddenFolders() As IEnumerable(Of String)
        Dim windows As String = Environment.GetFolderPath(Environment.SpecialFolder.Windows)
        Dim profile As String = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        Return New String() {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetEnvironmentVariable("ProgramW6432"),
            windows,
            If(String.IsNullOrEmpty(windows), String.Empty, Path.Combine(windows, "Temp")),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            profile,
            If(String.IsNullOrEmpty(profile), String.Empty, Path.Combine(profile, "Downloads")),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments),
            Path.GetTempPath()}
    End Function

    Private Shared Function DefaultUsersRoot() As String
        Dim publicProfile As String = Environment.GetEnvironmentVariable("PUBLIC")
        If String.IsNullOrEmpty(publicProfile) Then Return String.Empty
        Return If(Path.GetDirectoryName(TrimSeparators(publicProfile)), String.Empty)
    End Function

    Private Shared Function TrimSeparators(value As String) As String
        Return If(value, String.Empty).TrimEnd("\"c, "/"c)
    End Function

    Private Shared Function SamePath(a As String, b As String) As Boolean
        Return String.Equals(a, b, StringComparison.OrdinalIgnoreCase)
    End Function

    ' ---- The script ----

    Private Enum Verb
        Status
        Add
        Remove
    End Enum

    Friend Shared Function BuildStatusArguments(targets As AntivirusExclusionTargets, leftovers As AntivirusExclusionTargets) As String
        Return BuildArguments(Verb.Status, targets, leftovers)
    End Function

    Friend Shared Function BuildAddArguments(targets As AntivirusExclusionTargets) As String
        Return BuildArguments(Verb.Add, targets, AntivirusExclusionTargets.Empty)
    End Function

    Friend Shared Function BuildRemoveArguments(targets As AntivirusExclusionTargets) As String
        Return BuildArguments(Verb.Remove, targets, AntivirusExclusionTargets.Empty)
    End Function

    ' One script shape for the three verbs. It holds no double quote, so it travels as one quoted -Command argument;
    ' -EncodedCommand is deliberately not used (Defender flags it). "leftovers" are what remove would also take back:
    ' any of them listed makes status answer partial rather than not-excluded.
    Private Shared Function BuildArguments(action As Verb, targets As AntivirusExclusionTargets,
                                           leftovers As AntivirusExclusionTargets) As String
        If targets Is Nothing OrElse targets.Paths.Count = 0 OrElse targets.Processes.Count = 0 Then
            Throw New ArgumentException("Path and process targets are required.", NameOf(targets))
        End If

        Dim script As String =
            "$ErrorActionPreference='Stop';" &
            "$p=" & QuoteList(targets.Paths) & ";$q=" & QuoteList(targets.Processes) & ";" &
            "$xp=" & QuoteList(leftovers.Paths) & ";$xq=" & QuoteList(leftovers.Processes) & ";" &
            "try{$s=Get-MpComputerStatus}catch{exit 11};" &
            "if(-not $s.AntivirusEnabled -or $s.AMRunningMode -match 'Passive|Block|Not running'){exit 11};"
        If action = Verb.Add Then
            script &= "try{Add-MpPreference -ExclusionPath $p -ExclusionProcess $q}catch{};"
        ElseIf action = Verb.Remove Then
            script &= "try{Remove-MpPreference -ExclusionPath $p -ExclusionProcess $q}catch{};"
        End If
        script &=
            "$m=Get-MpPreference;$lp=@($m.ExclusionPath);$lq=@($m.ExclusionProcess);" &
            "$n=$p.Count+$q.Count;" &
            "$h=@($p|Where-Object{$lp -contains $_}).Count+@($q|Where-Object{$lq -contains $_}).Count;" &
            "$x=@($xp|Where-Object{$lp -contains $_}).Count+@($xq|Where-Object{$lq -contains $_}).Count;" &
            "if($h -eq $n){'state=excluded'}elseif($h+$x -eq 0){'state=not-excluded'}else{'state=partial'};"
        Select Case action
            Case Verb.Add
                script &= "if($h -eq $n){exit 0}else{exit 1}"
            Case Verb.Remove
                script &= "if($h -eq 0){exit 0}else{exit 1}"
            Case Else
                script &= "exit 0"
        End Select
        Return "-NoProfile -NonInteractive -WindowStyle Hidden -Command """ & script & """"
    End Function

    ''' <summary>A PowerShell array of single-quoted literals. PowerShell also closes such a string on the typographic
    ''' quotes U+2018..U+201B; each is escaped by doubling.</summary>
    Friend Shared Function QuoteList(values As IReadOnlyList(Of String)) As String
        Dim quoted As New List(Of String)()
        For Each value As String In values
            If value.IndexOfAny(New Char() {""""c, ChrW(13), ChrW(10), ChrW(0)}) >= 0 Then
                Throw New ArgumentException("A target path holds a character a path cannot have.", NameOf(values))
            End If
            Dim escaped As String = value
            For Each quote As Char In New Char() {"'"c, ChrW(&H2018), ChrW(&H2019), ChrW(&H201A), ChrW(&H201B)}
                escaped = escaped.Replace(New String(quote, 1), New String(quote, 2))
            Next
            quoted.Add("'" & escaped & "'")
        Next
        Return "@(" & String.Join(",", quoted) & ")"
    End Function

    ''' <summary>The state named by the script's "state=.." line; Unknown when there is none.</summary>
    Friend Shared Function ParseState(output As String) As AntivirusExclusionState
        Dim state As AntivirusExclusionState = AntivirusExclusionState.Unknown
        For Each line As String In If(output, String.Empty).Split(ChrW(10))
            Select Case line.Trim()
                Case "state=excluded" : state = AntivirusExclusionState.Excluded
                Case "state=partial" : state = AntivirusExclusionState.Partial_
                Case "state=not-excluded" : state = AntivirusExclusionState.NotExcluded
            End Select
        Next
        Return state
    End Function

    ' ---- The three actions ----

    ''' <summary>A caller that is not elevated gets state Unknown (Windows shows the list to administrators only), but
    ''' still learns that Defender is not the active antivirus. Never raises a prompt.</summary>
    Friend Shared Function Status(installFolder As String, isElevated As Boolean) As AntivirusExclusionResult
        Dim targets As AntivirusExclusionTargets = PlanAddTargets(installFolder)
        If targets.Processes.Count = 0 Then Return Refused(AntivirusExclusionOutcome.InvalidFolder, targets)
        Dim powerShell As String = PowerShellPath()
        If powerShell.Length = 0 Then Return Refused(AntivirusExclusionOutcome.PowerShellMissing, targets)

        Try
            Dim arguments As String = BuildStatusArguments(targets, PlanRemoveTargets(installFolder))
            Dim run As AntivirusProcessRun = RunCaptured.Invoke(powerShell, arguments)
            If run.ExitCode = ExitNotActive Then Return Refused(AntivirusExclusionOutcome.NotActive, targets)
            If Not isElevated Then Return Refused(AntivirusExclusionOutcome.Done, targets)
            Dim state As AntivirusExclusionState = ParseState(run.Output)
            If run.ExitCode <> ExitDone OrElse state = AntivirusExclusionState.Unknown Then
                Return Refused(AntivirusExclusionOutcome.Failed, targets)
            End If
            Return New AntivirusExclusionResult(AntivirusExclusionOutcome.Done, state, targets)
        Catch ex As Exception
            Return Refused(AntivirusExclusionOutcome.Failed, targets)
        End Try
    End Function

    ''' <summary>An elevated caller gets no prompt; otherwise Windows asks. A command line must refuse a caller that is not
    ''' elevated before calling this.</summary>
    Friend Shared Function Add(installFolder As String, isElevated As Boolean) As AntivirusExclusionResult
        Return Change(Verb.Add, PlanAddTargets(installFolder), isElevated)
    End Function

    ''' <summary>See <see cref="Add"/>.</summary>
    Friend Shared Function Remove(installFolder As String, isElevated As Boolean) As AntivirusExclusionResult
        Return Change(Verb.Remove, PlanRemoveTargets(installFolder), isElevated)
    End Function

    Private Shared Function Change(action As Verb, targets As AntivirusExclusionTargets, isElevated As Boolean) As AntivirusExclusionResult
        If targets.Processes.Count = 0 Then Return Refused(AntivirusExclusionOutcome.InvalidFolder, targets)
        Dim powerShell As String = PowerShellPath()
        If powerShell.Length = 0 Then Return Refused(AntivirusExclusionOutcome.PowerShellMissing, targets)

        Dim done As AntivirusExclusionState =
            If(action = Verb.Add, AntivirusExclusionState.Excluded, AntivirusExclusionState.NotExcluded)
        Try
            Dim arguments As String = BuildArguments(action, targets, AntivirusExclusionTargets.Empty)
            Dim exitCode As Integer
            Dim state As AntivirusExclusionState = AntivirusExclusionState.Unknown
            If isElevated Then
                Dim run As AntivirusProcessRun = RunCaptured.Invoke(powerShell, arguments)
                exitCode = run.ExitCode
                state = ParseState(run.Output)
            Else
                exitCode = RunElevated.Invoke(powerShell, arguments)
            End If

            Select Case exitCode
                Case ExitDone
                    Return New AntivirusExclusionResult(AntivirusExclusionOutcome.Done, done, targets)
                Case ExitNotActive
                    Return Refused(AntivirusExclusionOutcome.NotActive, targets)
                Case ExitNotConfirmed
                    Return New AntivirusExclusionResult(AntivirusExclusionOutcome.NotConfirmed, state, targets)
                Case Else
                    Return Refused(AntivirusExclusionOutcome.Failed, targets)
            End Select
        Catch ex As Win32Exception When ex.NativeErrorCode = ErrorCancelled
            Return Refused(AntivirusExclusionOutcome.Cancelled, targets)
        Catch ex As Exception
            Return Refused(AntivirusExclusionOutcome.Failed, targets)
        End Try
    End Function

    Private Shared Function Refused(outcome As AntivirusExclusionOutcome, targets As AntivirusExclusionTargets) As AntivirusExclusionResult
        Return New AntivirusExclusionResult(outcome, AntivirusExclusionState.Unknown, targets)
    End Function

    ' ---- Processes ----

    Friend Shared Function DefaultPowerShellPath() As String
        Return Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe")
    End Function

    Private Shared Function PowerShellPath() As String
        Dim found As String = ResolvePowerShellPath.Invoke()
        If String.IsNullOrEmpty(found) OrElse Not FileExists.Invoke(found) Then Return String.Empty
        Return found
    End Function

    Private Shared Function StartCapturedAndWait(fileName As String, arguments As String) As AntivirusProcessRun
        Dim info As New ProcessStartInfo With {
            .FileName = fileName,
            .Arguments = arguments,
            .UseShellExecute = False,
            .CreateNoWindow = True,
            .RedirectStandardOutput = True,
            .RedirectStandardError = True}
        ' A caller running under PowerShell 7 (an SSH session) hands down module paths that Windows PowerShell 5.1
        ' cannot load from; without the variable it builds its own.
        info.Environment.Remove("PSModulePath")
        Using proc As Process = Process.Start(info)
            If proc Is Nothing Then Return New AntivirusProcessRun(-1, String.Empty)
            Dim output = proc.StandardOutput.ReadToEndAsync()
            Dim errors = proc.StandardError.ReadToEndAsync()
            If Not proc.WaitForExit(CapturedTimeoutMs) Then
                proc.Kill()
                Return New AntivirusProcessRun(-1, String.Empty)
            End If
            proc.WaitForExit()
            errors.Wait()
            Return New AntivirusProcessRun(proc.ExitCode, output.Result)
        End Using
    End Function

    Private Shared Function StartElevatedAndWait(fileName As String, arguments As String) As Integer
        Dim info As New ProcessStartInfo With {
            .FileName = fileName,
            .Arguments = arguments,
            .UseShellExecute = True,
            .Verb = "runas",
            .WindowStyle = ProcessWindowStyle.Hidden}
        Using proc As Process = Process.Start(info)
            If proc Is Nothing Then Return -1
            proc.WaitForExit()
            Return proc.ExitCode
        End Using
    End Function
End Class
#End If
