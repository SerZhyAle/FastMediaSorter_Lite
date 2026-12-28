Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Concurrent
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Globalization
Imports System.IO
Imports System.Text.Json
Imports System.Text.RegularExpressions
Imports System.Threading
Imports Sza.FileEngineKit

' Backup of a folder (tickets L0298, L0346, FMSWIN-0845): FileDO's `backup` verb with numbered generation sets
' (`CLI-EVENT-STREAM` 0.17) or dated retention + monthly-first preservation (`CLI-EVENT-STREAM` 0.18) and unified
' container exit codes (`CLI-EVENT-STREAM` 0.19, `FDSEC-BEHAVIOUR` 2.0).

''' <summary>How one backup run ended, read from the `result` event, the exit class and the reason tokens (0.19 rule 11, item F).</summary>
Friend Enum BackupEnding
    Done = 0
    ''' <summary>The run stopped because this run asked it to; nothing was retired (item D3).</summary>
    Stopped = 1
    ''' <summary>Class 10: the definition is refused however often it is tried. The operation is parked until edited.</summary>
    DefinitionRefused = 2
    ''' <summary>Class 11, 13, 15, 24 (`container-busy`), or 2 with `file-in-use`: an obstacle that may pass. The operation waits at a wall.</summary>
    Obstacle = 3
    ''' <summary>`Failed`, exit 1: a defect was proven.</summary>
    Failed = 4
    ''' <summary>Anything else: no result, a refused carrier, a verdict its code contradicts, or a class of neither kind.</summary>
    NotProven = 5
    ''' <summary>`Failed`, exit 20 (`FDSEC-BEHAVIOUR` 2.0): wrong credential, not a container, or tampering.</summary>
    ContainerCredentialOrTamper = 6
    ''' <summary>`Failed`, exit 21 (`FDSEC-BEHAVIOUR` 2.0): damaged, truncated, or structurally impossible container.</summary>
    ContainerDamaged = 7
    ''' <summary>`Not proven`, exit 22 (`FDSEC-BEHAVIOUR` 2.0): unsupported container version, suite, flag, slot kind, or build capability.</summary>
    ContainerUnsupported = 8
End Enum

Friend Module BackupCommandLine

    ''' <summary>The child-only variable that carries a sealed backup's password (`pe:`); FileDO removes it on first read.</summary>
    Friend Const PasswordVariable As String = "FMS_SCHEDULED_BACKUP_SECRET"
    Friend Const EventsSuffix As String = ".backup-events.jsonl"
    Friend Const StopSuffix As String = ".backup-stop"

    ''' <summary>
    ''' `backup &lt;source&gt; to &lt;destination&gt; gen &lt;keep&gt; stem &lt;stem&gt; [skip-links] [sec pe:&lt;VAR&gt;] y --no-ui --events .. --stop-file ..`.
    ''' </summary>
    Friend Function Arguments(source As String, destination As String, keepCount As Integer, stem As String, sealed As Boolean,
                              eventsFile As String, stopFile As String) As List(Of String)
        Return Arguments(source, destination, BackupRetentionMode.Generations, keepCount,
                         ScheduledOperation.DefaultBackupKeepDays, False, False, stem, sealed, eventsFile, stopFile)
    End Function

    ''' <summary>
    ''' Composes the FileDO `backup` argument list for numbered generations (`gen &lt;N&gt; stem &lt;stem&gt;`) or dated retention
    ''' (`keep-days &lt;N&gt; [keep-monthly] stem &lt;stem&gt;`), with optional `skip-links`, repeatable `--exclude-dir` / `--exclude-file`,
    ''' and `sec pe:&lt;VAR&gt;`. The password itself never stands here: only the variable name in the child's environment.
    ''' </summary>
    Friend Function Arguments(source As String, destination As String, retention As BackupRetentionMode,
                              keepCount As Integer, keepDays As Integer, keepMonthly As Boolean, skipLinks As Boolean,
                              stem As String, sealed As Boolean, eventsFile As String, stopFile As String,
                              Optional excludeDirs As String = "", Optional excludeFiles As String = "") As List(Of String)
        Dim args As New List(Of String) From {"backup", source, "to", destination}
        If retention = BackupRetentionMode.Dated Then
            args.Add("keep-days")
            args.Add(keepDays.ToString(CultureInfo.InvariantCulture))
            If keepMonthly Then args.Add("keep-monthly")
        Else
            args.Add("gen")
            args.Add(keepCount.ToString(CultureInfo.InvariantCulture))
        End If
        args.Add("stem")
        args.Add(stem)
        If skipLinks Then args.Add("skip-links")
        For Each pattern As String In ScheduledValidation.SplitBackupExcludes(excludeDirs)
            args.Add("--exclude-dir")
            args.Add(pattern)
        Next
        For Each pattern As String In ScheduledValidation.SplitBackupExcludes(excludeFiles)
            args.Add("--exclude-file")
            args.Add(pattern)
        Next
        If sealed Then
            args.Add("sec")
            args.Add("pe:" & PasswordVariable)
        End If
        args.AddRange({"y", "--no-ui", "--events", eventsFile, "--stop-file", stopFile})
        Return args
    End Function

    ''' <summary>
    ''' `backup set run &lt;name&gt; to &lt;destination&gt; (gen &lt;N&gt; | keep-days &lt;N&gt; [keep-monthly]) stem &lt;stem&gt; [skip-links]
    ''' [sec pe:&lt;VAR&gt;] y --no-ui --events .. --stop-file .. --json nohist` (FMSWIN-1208). The same tail as a folder backup;
    ''' no `--exclude-*`, which `backup set run` refuses - excludes belong to the set.
    ''' </summary>
    Friend Function SetArguments(setName As String, destination As String, retention As BackupRetentionMode,
                                 keepCount As Integer, keepDays As Integer, keepMonthly As Boolean, skipLinks As Boolean,
                                 stem As String, sealed As Boolean, eventsFile As String, stopFile As String) As List(Of String)
        Dim args As List(Of String) = Arguments(setName, destination, retention, keepCount, keepDays, keepMonthly, skipLinks,
                                                stem, sealed, eventsFile, stopFile)
        args.InsertRange(1, {"set", "run"})
        args.AddRange({"--json", "nohist"})
        Return args
    End Function

    ''' <summary>`&lt;stem&gt;_&lt;NNN&gt;.zip`, or `.fd-sec` when sealed (item D1).</summary>
    Friend Function GenerationName(stem As String, number As Long, sealed As Boolean) As String
        Return stem & "_" & number.ToString("000", CultureInfo.InvariantCulture) & If(sealed, ".fd-sec", ".zip")
    End Function

    ''' <summary>Maximum same-minute collision suffix for dated backup archives (CLI-EVENT-STREAM 0.25 item Z.1).</summary>
    Friend Const MaxDatedCollisionSequence As Integer = 999

    ''' <summary>`&lt;stem&gt;-&lt;yyMMddHHmm&gt;.zip`, or `.fd-sec` when sealed (CLI-EVENT-STREAM 0.18 item I1).</summary>
    Friend Function DatedArchiveName(stem As String, stamp As DateTime, sealed As Boolean) As String
        Return DatedArchiveName(stem, stamp, sealed, 1)
    End Function

    ''' <summary>`&lt;stem&gt;-&lt;yyMMddHHmm&gt;[-&lt;K&gt;].zip`, or `.fd-sec` when sealed (CLI-EVENT-STREAM 0.25 item Z.1; sequence 1 omits suffix, 2..999 appends `-K`).</summary>
    Friend Function DatedArchiveName(stem As String, stamp As DateTime, sealed As Boolean, sequence As Integer) As String
        If sequence < 1 OrElse sequence > MaxDatedCollisionSequence Then
            Throw New ArgumentOutOfRangeException(NameOf(sequence))
        End If
        Dim ext As String = If(sealed, ".fd-sec", ".zip")
        Dim baseName As String = stem & "-" & stamp.ToString("yyMMddHHmm", CultureInfo.InvariantCulture)
        If sequence = 1 Then Return baseName & ext
        Return baseName & "-" & sequence.ToString(CultureInfo.InvariantCulture) & ext
    End Function

    ''' <summary>Parses `&lt;stem&gt;-&lt;yyMMddHHmm&gt;[-&lt;K&gt;]&lt;ext&gt;` strictly in local wall-clock time; invalid calendar dates or out-of-range suffixes return False.</summary>
    Friend Function TryParseDatedArchiveStamp(fileName As String, stem As String, extension As String, ByRef stamp As DateTime) As Boolean
        Dim sequence As Integer
        Return TryParseDatedArchiveStamp(fileName, stem, extension, stamp, sequence)
    End Function

    ''' <summary>Parses `&lt;stem&gt;-&lt;yyMMddHHmm&gt;[-&lt;K&gt;]&lt;ext&gt;` anchored from the right (CLI-EVENT-STREAM 0.25 item Z.1): unsuffixed returns sequence 1, valid `-2`..`-999` without leading zeros returns K.</summary>
    Friend Function TryParseDatedArchiveStamp(fileName As String, stem As String, extension As String, ByRef stamp As DateTime, ByRef sequence As Integer) As Boolean
        stamp = DateTime.MinValue
        sequence = 0
        If String.IsNullOrEmpty(fileName) OrElse String.IsNullOrEmpty(stem) OrElse String.IsNullOrEmpty(extension) Then Return False
        If fileName.Length < extension.Length + stem.Length + 11 Then Return False
        If Not String.Equals(fileName.Substring(fileName.Length - extension.Length), extension, StringComparison.OrdinalIgnoreCase) Then Return False
        Dim body As String = fileName.Substring(0, fileName.Length - extension.Length)

        ' First copy of a minute (unsuffixed, sequence 1): <stem>-<yyMMddHHmm>
        If body.Length = stem.Length + 11 Then
            If Not TryMatchDatedBody(body, stem, stamp) Then Return False
            sequence = 1
            Return True
        End If

        ' Further copies within the same minute: <stem>-<yyMMddHHmm>-<K>, K in 2..999 with no leading zero.
        If body.Length < stem.Length + 13 OrElse body.Length > stem.Length + 15 Then Return False
        Dim dashIndex As Integer = body.LastIndexOf("-"c)
        If dashIndex <> stem.Length + 11 Then Return False
        Dim suffixText As String = body.Substring(dashIndex + 1)
        If suffixText.Length < 1 OrElse suffixText.Length > 3 OrElse suffixText(0) = "0"c Then Return False
        For i As Integer = 0 To suffixText.Length - 1
            If suffixText(i) < "0"c OrElse suffixText(i) > "9"c Then Return False
        Next
        Dim parsedSeq As Integer
        If Not Integer.TryParse(suffixText, NumberStyles.None, CultureInfo.InvariantCulture, parsedSeq) Then Return False
        If parsedSeq < 2 OrElse parsedSeq > MaxDatedCollisionSequence Then Return False

        If Not TryMatchDatedBody(body.Substring(0, dashIndex), stem, stamp) Then Return False
        sequence = parsedSeq
        Return True
    End Function

    Private Function TryMatchDatedBody(body As String, stem As String, ByRef stamp As DateTime) As Boolean
        If body.Length <> stem.Length + 11 Then Return False
        If body(stem.Length) <> "-"c Then Return False
        If Not String.Equals(body.Substring(0, stem.Length), stem, StringComparison.OrdinalIgnoreCase) Then Return False
        Dim digits As String = body.Substring(stem.Length + 1, 10)
        For i As Integer = 0 To digits.Length - 1
            If digits(i) < "0"c OrElse digits(i) > "9"c Then Return False
        Next
        Dim parsed As DateTime
        If Not DateTime.TryParseExact(digits, "yyMMddHHmm", CultureInfo.InvariantCulture, DateTimeStyles.None, parsed) Then Return False
        stamp = DateTime.SpecifyKind(parsed, DateTimeKind.Unspecified)
        Return True
    End Function

    ''' <summary>Regular files in <paramref name="destinationFolder"/> belonging to the dated set `&lt;stem&gt;-&lt;yyMMddHHmm&gt;[-&lt;K&gt;]&lt;ext&gt;`.</summary>
    Friend Function ScanDatedSet(destinationFolder As String, stem As String, sealed As Boolean) As Dictionary(Of String, String)
        Dim found As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        If String.IsNullOrEmpty(destinationFolder) OrElse Not Directory.Exists(destinationFolder) Then Return found
        Dim ext As String = If(sealed, ".fd-sec", ".zip")
        Try
            Dim dir As New DirectoryInfo(destinationFolder)
            For Each f As FileInfo In dir.EnumerateFiles()
                If (f.Attributes And FileAttributes.ReparsePoint) <> 0 Then Continue For
                Dim stamp As DateTime
                If TryParseDatedArchiveStamp(f.Name, stem, ext, stamp) AndAlso Not found.ContainsKey(f.Name) Then
                    found(f.Name) = f.Name
                End If
            Next
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ArgumentException
            AppFileLogger.LogException("Scheduled operations: scanning dated backup set " & destinationFolder, ex)
        End Try
        Return found
    End Function

    ''' <summary>Item F, cross-checked with CLI-EVENT-STREAM 0.19 rule 11 and FDSEC-BEHAVIOUR 2.0.</summary>
    Friend Function Classify(events As FillEvents, exitCode As Integer?, stopRequested As Boolean) As BackupEnding
        If events Is Nothing OrElse events.Refused OrElse Not events.HasResult Then
            Return If(stopRequested, BackupEnding.Stopped, BackupEnding.NotProven)
        End If
        Dim code As Integer = If(exitCode.HasValue, exitCode.Value, -1)
        Select Case events.Verdict
            Case "Failed"
                ' A proven defect outranks a stop (rule 15).
                Select Case code
                    Case 1 : Return BackupEnding.Failed
                    Case FillEvents.ContainerCredentialOrTamperExit : Return BackupEnding.ContainerCredentialOrTamper
                    Case FillEvents.ContainerDamagedExit : Return BackupEnding.ContainerDamaged
                    Case Else : Return BackupEnding.NotProven
                End Select
            Case "Done", "Passed"
                If stopRequested Then Return BackupEnding.Stopped
                Return If(code = 0, BackupEnding.Done, BackupEnding.NotProven)
            Case "Stopped"
                Return If(stopRequested AndAlso code = FillEvents.StoppedExit, BackupEnding.Stopped, BackupEnding.NotProven)
            Case "Not proven"
                If stopRequested Then Return BackupEnding.Stopped
                Select Case code
                    Case 10 : Return BackupEnding.DefinitionRefused
                    Case 11, 13, 15, FillEvents.ContainerBusyExit : Return BackupEnding.Obstacle
                    Case 2 : Return If(events.Reasons.Contains("file-in-use"), BackupEnding.Obstacle, BackupEnding.NotProven)
                    Case FillEvents.ContainerUnsupportedExit : Return BackupEnding.ContainerUnsupported
                    Case 12, 14, FillEvents.ContainerTransportUnavailableExit : Return BackupEnding.NotProven
                    Case Else : Return BackupEnding.NotProven
                End Select
        End Select
        Return If(stopRequested, BackupEnding.Stopped, BackupEnding.NotProven)
    End Function

    ''' <summary>The wall detail of a refused definition or a passing obstacle, as an existing code plus the place.</summary>
    Friend Function WallDetail(ending As BackupEnding, events As FillEvents, exitCode As Integer?, source As String, destination As String,
                               sourceExists As Boolean) As String
        If ending = BackupEnding.DefinitionRefused Then
            If events.Reasons.Contains("backup-destination-refused") Then Return "backup-destination-refused|" & destination
            ' A build without the tokens is read by its class (item G); the source is the definition's first word.
            Return "backup-source-refused|" & source
        End If
        Select Case If(exitCode.HasValue, exitCode.Value, -1)
            Case 13 : Return "disk-full|" & destination
            Case 15 : Return "transport|" & If(sourceExists, destination, source)
            Case 2
                ' CLI-EVENT-STREAM item T: the file FileDO named; without one the folder is named as a folder (T4).
                If events IsNot Nothing AndAlso events.OffendingReason = "file-in-use" Then Return "locked|" & events.OffendingFile
                Return "locked-in-folder|" & source
            Case FillEvents.ContainerBusyExit : Return "locked|" & destination
            Case Else : Return If(sourceExists, "destination-unreachable|" & destination, "source-unreachable|" & source)
        End Select
    End Function

    ''' <summary>The recorded failure of a run that ended Failed or Not proven: the file FileDO named and what happened to it
    ''' (CLI-EVENT-STREAM item T, FMSWIN-0932) when the events named one, else the ending's own code with the source.</summary>
    Friend Function FailureDetail(ending As BackupEnding, events As FillEvents, source As String,
                                  Optional staged As Boolean = False) As String
        ' FMSWIN-1216: "count|source". A staged run (a server destination) uploads nothing, so it has its own code.
        If events IsNot Nothing AndAlso events.IsIncomplete Then
            Return ScheduledFailure.Coded(If(staged, "backup-incomplete-not-sent", "backup-incomplete"),
                                          events.LeftOutCount.ToString(CultureInfo.InvariantCulture) & "|" & source)
        End If
        If events IsNot Nothing AndAlso events.OffendingFile.Length > 0 Then
            Select Case events.OffendingReason
                Case "file-changed" : Return ScheduledFailure.Coded("changed", events.OffendingFile)
                Case "file-in-use" : Return ScheduledFailure.Coded("locked", events.OffendingFile)
            End Select
        End If
        Return ScheduledFailure.Coded(If(ending = BackupEnding.Failed, "backup-failed", "backup-not-proven"), source)
    End Function

    ''' <summary>"backup:gen=..;retired=..;keep=..;files=..;bytes=..;exit=.." or dated retention verdict; an absent number is "none".</summary>
    Friend Function Verdict(events As FillEvents, exitCode As Integer?) As String
        Return Verdict(events, exitCode, BackupRetentionMode.Generations, 0)
    End Function

    Friend Function Verdict(events As FillEvents, exitCode As Integer?, retention As BackupRetentionMode,
                            skippedLinksCount As Integer) As String
        Dim exitText As String = If(exitCode.HasValue, exitCode.Value.ToString(CultureInfo.InvariantCulture), "none")
        Dim clearedPartials As Long? = If(events IsNot Nothing, events.ClearedPartials, Nothing)
        If retention = BackupRetentionMode.Dated OrElse (events IsNot Nothing AndAlso events.Number("keepDays").HasValue) Then
            Dim baseText As String = String.Format(CultureInfo.InvariantCulture,
                "backup:mode=dated;retiredCount={0};keptCount={1};keepDays={2};monthlyKept={3};files={4};bytes={5};exit={6}",
                NumberText(If(events IsNot Nothing, events.Number("retiredCount"), Nothing)),
                NumberText(If(events IsNot Nothing, events.Number("keptCount"), Nothing)),
                NumberText(If(events IsNot Nothing, events.Number("keepDays"), Nothing)),
                NumberText(If(events IsNot Nothing, events.Number("monthlyKept"), Nothing)),
                NumberText(If(events IsNot Nothing, events.Number("files"), Nothing)),
                NumberText(If(events IsNot Nothing, events.Number("bytes"), Nothing)),
                exitText)
            If skippedLinksCount > 0 Then
                baseText &= ";skippedLinks=" & skippedLinksCount.ToString(CultureInfo.InvariantCulture)
            End If
            If clearedPartials.HasValue AndAlso clearedPartials.Value > 0L Then
                baseText &= ";clearedPartials=" & clearedPartials.Value.ToString(CultureInfo.InvariantCulture)
            End If
            Return baseText
        End If
        Dim genText As String = String.Format(CultureInfo.InvariantCulture, "backup:gen={0};retired={1};keep={2};files={3};bytes={4};exit={5}",
                             NumberText(If(events IsNot Nothing, events.Number("generation"), Nothing)),
                             NumberText(If(events IsNot Nothing, events.Number("retiredGeneration"), Nothing)),
                             NumberText(If(events IsNot Nothing, events.Number("keepCount"), Nothing)),
                             NumberText(If(events IsNot Nothing, events.Number("files"), Nothing)),
                             NumberText(If(events IsNot Nothing, events.Number("bytes"), Nothing)),
                             exitText)
        If skippedLinksCount > 0 Then
            genText &= ";skippedLinks=" & skippedLinksCount.ToString(CultureInfo.InvariantCulture)
        End If
        If clearedPartials.HasValue AndAlso clearedPartials.Value > 0L Then
            genText &= ";clearedPartials=" & clearedPartials.Value.ToString(CultureInfo.InvariantCulture)
        End If
        Return genText
    End Function

    Private Function NumberText(value As Long?) As String
        Return If(value.HasValue, value.Value.ToString(CultureInfo.InvariantCulture), "none")
    End Function

    ''' <summary>Parses a machine verdict written by <see cref="Verdict"/> into its optional integer numbers.</summary>
    Friend Sub TryParseVerdict(verdict As String, ByRef isDated As Boolean, ByRef generation As Long?,
                               ByRef retiredGeneration As Long?, ByRef retiredCount As Long?, ByRef keptCount As Long?,
                               ByRef keepDays As Long?, ByRef monthlyKept As Long?, ByRef skippedLinks As Long?)
        Dim clearedPartials As Long? = Nothing
        TryParseVerdict(verdict, isDated, generation, retiredGeneration, retiredCount, keptCount,
                        keepDays, monthlyKept, skippedLinks, clearedPartials)
    End Sub

    ''' <summary>Parses a machine verdict written by <see cref="Verdict"/> into its optional integer numbers, including
    ''' <c>clearedPartials</c> (CLI-EVENT-STREAM 0.24 item X.1; <see langword="Nothing"/> when absent).</summary>
    Friend Sub TryParseVerdict(verdict As String, ByRef isDated As Boolean, ByRef generation As Long?,
                               ByRef retiredGeneration As Long?, ByRef retiredCount As Long?, ByRef keptCount As Long?,
                               ByRef keepDays As Long?, ByRef monthlyKept As Long?, ByRef skippedLinks As Long?,
                               ByRef clearedPartials As Long?)
        isDated = False
        generation = Nothing
        retiredGeneration = Nothing
        retiredCount = Nothing
        keptCount = Nothing
        keepDays = Nothing
        monthlyKept = Nothing
        skippedLinks = Nothing
        clearedPartials = Nothing
        If String.IsNullOrEmpty(verdict) OrElse Not verdict.StartsWith("backup:", StringComparison.Ordinal) Then Return
        Dim body As String = verdict.Substring("backup:".Length)
        For Each part As String In body.Split(";"c)
            Dim eq As Integer = part.IndexOf("="c)
            If eq <= 0 Then Continue For
            Dim key As String = part.Substring(0, eq)
            Dim raw As String = part.Substring(eq + 1)
            If String.Equals(key, "mode", StringComparison.Ordinal) AndAlso String.Equals(raw, "dated", StringComparison.Ordinal) Then
                isDated = True
                Continue For
            End If
            Dim value As Long
            If Not Long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, value) Then Continue For
            Select Case key
                Case "gen"
                    If value > 0 Then generation = value
                Case "retired"
                    If value > 0 Then retiredGeneration = value
                Case "retiredCount"
                    If value >= 0 Then retiredCount = value
                Case "keptCount"
                    If value >= 0 Then keptCount = value
                Case "keepDays"
                    If value > 0 Then
                        keepDays = value
                        isDated = True
                    End If
                Case "monthlyKept"
                    If value >= 0 Then monthlyKept = value
                Case "skippedLinks"
                    If value >= 0 Then skippedLinks = value
                Case "clearedPartials"
                    If value >= 0 Then clearedPartials = value
            End Select
        Next
    End Sub

End Module

''' <summary>Outcome of choosing a FileDO binary for a backup operation's required capabilities (FMSWIN-1134).</summary>
Friend Structure BackupFileDoResolution
    ''' <summary>The first candidate FileDO satisfying every required capability, or "" when none does.</summary>
    Friend Property Exe As String
    ''' <summary>"" when <see cref="Exe"/> is usable; otherwise "filedo-missing" or the specific
    ''' "backup-filedo-*-unsupported" detail code for the missing capability.</summary>
    Friend Property FailureCode As String
    ''' <summary>Path of the best-matching candidate that was checked and refused, or "" when none existed.</summary>
    Friend Property CheckedExe As String
    ''' <summary>Version string of <see cref="CheckedExe"/> when readable, or "".</summary>
    Friend Property CheckedVersion As String
    ''' <summary><see cref="FailureCode"/> optionally carrying the checked version and path after <c>|</c>,
    ''' ready for <see cref="ScheduledText.DescribeDetail"/> and journal/wall storage.</summary>
    Friend Property FailureDetail As String
End Structure

''' <summary>
''' Whether a FileDO build has numbered generations (`gen` + `stem`), dated retention (`keep-days` + `keep-monthly` + `stem`),
''' `skip-links`, or backup excludes (`--exclude-dir` / `--exclude-file`). Asked once per exe file (path, size, time);
''' a build that does not answer within the limit answers False.
''' </summary>
Friend Module FileDoBackupProbe

    Friend Const UnsupportedGenerationsCode As String = "backup-filedo-unsupported"
    Friend Const UnsupportedDatedCode As String = "backup-filedo-dated-unsupported"
    Friend Const UnsupportedSkipLinksCode As String = "backup-filedo-skip-links-unsupported"
    Friend Const UnsupportedExcludesCode As String = "backup-filedo-excludes-unsupported"
    Friend Const UnsupportedSetCode As String = "backup-filedo-set-unsupported"

    Private ReadOnly HelpCache As New ConcurrentDictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly GenWord As New Regex("\bgen\s+(\d|<)", RegexOptions.CultureInvariant)
    Private ReadOnly StemWord As New Regex("\bstem\s+\S", RegexOptions.CultureInvariant)
    Private ReadOnly KeepDaysWord As New Regex("\bkeep-days\s+(\d|<)", RegexOptions.CultureInvariant)
    Private ReadOnly KeepMonthlyWord As New Regex("\bkeep-monthly\b", RegexOptions.CultureInvariant)
    Private ReadOnly SkipLinksWord As New Regex("\bskip-links\b", RegexOptions.CultureInvariant)
    Private ReadOnly BackupUsageLine As New Regex("^\s*(?:Usage:\s+)?filedo\s+backup\s+(?!verify\b)(?<rest>[^\r\n]*)", RegexOptions.CultureInvariant Or RegexOptions.Multiline)
    Private ReadOnly ExcludeDirFlag As New Regex("(?<![\w-])--exclude-dir\b", RegexOptions.CultureInvariant)
    Private ReadOnly ExcludeFileFlag As New Regex("(?<![\w-])--exclude-file\b", RegexOptions.CultureInvariant)

    ''' <summary>Checks one FileDO executable against the requested backup capabilities. Returns "" when all
    ''' required capabilities are present, or the specific missing-capability detail code; <paramref name="passedChecks"/>
    ''' counts how many capability stages passed before failure.</summary>
    Friend Function CheckCapabilities(exe As String, services As ScheduledServices,
                                      isDated As Boolean, skipLinks As Boolean, hasExcludes As Boolean,
                                      ByRef passedChecks As Integer, Optional isBackupSet As Boolean = False) As String
        passedChecks = 0
        If isBackupSet AndAlso Not services.FileDoHasBackupSet.Invoke(exe) Then Return UnsupportedSetCode
        If isDated Then
            If Not services.FileDoHasBackupDatedRetention.Invoke(exe) Then Return UnsupportedDatedCode
        Else
            If Not services.FileDoHasBackupGenerations.Invoke(exe) Then Return UnsupportedGenerationsCode
        End If
        passedChecks = 1
        If skipLinks AndAlso Not services.FileDoHasBackupSkipLinks.Invoke(exe) Then Return UnsupportedSkipLinksCode
        passedChecks = 2
        If hasExcludes AndAlso Not services.FileDoHasBackupExcludes.Invoke(exe) Then Return UnsupportedExcludesCode
        passedChecks = 3
        Return ""
    End Function

    ''' <summary>Reads the file version (falling back to product version) of <paramref name="exe"/>, or "" if unreadable.</summary>
    Friend Function ReadFileDoVersion(exe As String) As String
        If String.IsNullOrEmpty(exe) Then Return ""
        Try
            If Not File.Exists(exe) Then Return ""
            Dim info As FileVersionInfo = FileVersionInfo.GetVersionInfo(exe)
            Dim version As String = If(info.FileVersion, "").Trim()
            If version.Length = 0 Then version = If(info.ProductVersion, "").Trim()
            Return version
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException
            Return ""
        End Try
    End Function

    ''' <summary>Formats a backup capability failure code with the checked FileDO version and path after <c>|</c>.</summary>
    Friend Function FormatFailureDetail(code As String, version As String, exe As String) As String
        If String.IsNullOrEmpty(code) Then Return ""
        Dim ver As String = If(version, "").Trim()
        Dim path As String = If(exe, "").Trim()
        If ver.Length > 0 AndAlso path.Length > 0 Then Return code & "|" & ver & ", " & path
        If path.Length > 0 Then Return code & "|" & path
        If ver.Length > 0 Then Return code & "|" & ver
        Return code
    End Function

    ''' <summary>Selects the first FileDO candidate from <paramref name="services"/> satisfying every required backup
    ''' capability (FMSWIN-1134). Falls past a stale bundled copy to a newer installed FileDO in search order; when no
    ''' candidate satisfies all requirements, reports "filedo-missing" (zero candidates) or the specific missing
    ''' capability of the best-matching candidate together with its version and path (FMSWIN-1136).</summary>
    Friend Function ResolveForBackup(services As ScheduledServices,
                                     isDated As Boolean, skipLinks As Boolean, hasExcludes As Boolean,
                                     Optional isBackupSet As Boolean = False) As BackupFileDoResolution
        Dim sawAny As Boolean = False
        Dim bestPassed As Integer = -1
        Dim bestFailure As String = ""
        Dim bestExe As String = ""
        For Each candidate As String In services.FileDoCandidates()
            If String.IsNullOrWhiteSpace(candidate) Then Continue For
            sawAny = True
            Dim passed As Integer = 0
            Dim failure As String = CheckCapabilities(candidate, services, isDated, skipLinks, hasExcludes, passed, isBackupSet)
            If failure.Length = 0 Then
                Return New BackupFileDoResolution With {.Exe = candidate, .FailureCode = "", .CheckedExe = "", .CheckedVersion = "", .FailureDetail = ""}
            End If
            If passed > bestPassed Then
                bestPassed = passed
                bestFailure = failure
                bestExe = candidate
            End If
        Next
        If Not sawAny Then
            Return New BackupFileDoResolution With {.Exe = "", .FailureCode = "filedo-missing", .CheckedExe = "", .CheckedVersion = "", .FailureDetail = "filedo-missing"}
        End If
        Dim bestVersion As String = ReadFileDoVersion(bestExe)
        Return New BackupFileDoResolution With {
            .Exe = "",
            .FailureCode = bestFailure,
            .CheckedExe = bestExe,
            .CheckedVersion = bestVersion,
            .FailureDetail = FormatFailureDetail(bestFailure, bestVersion, bestExe)}
    End Function

    Friend Function ResolveForBackup(services As ScheduledServices, op As ScheduledOperation) As BackupFileDoResolution
        Dim isDated As Boolean = (op.BackupRetention = BackupRetentionMode.Dated)
        Dim hasExcludes As Boolean = Not op.IsBackupSet AndAlso
            (Not String.IsNullOrEmpty(op.BackupExcludeDirs) OrElse Not String.IsNullOrEmpty(op.BackupExcludeFiles))
        Return ResolveForBackup(services, isDated, op.BackupSkipLinks, hasExcludes, op.IsBackupSet)
    End Function

    Friend Function HelpNamesGenerations(helpText As String) As Boolean
        If String.IsNullOrEmpty(helpText) Then Return False
        Return GenWord.IsMatch(helpText) AndAlso StemWord.IsMatch(helpText)
    End Function

    Friend Function HelpNamesDatedRetention(helpText As String) As Boolean
        If String.IsNullOrEmpty(helpText) Then Return False
        Return KeepDaysWord.IsMatch(helpText) AndAlso KeepMonthlyWord.IsMatch(helpText) AndAlso StemWord.IsMatch(helpText)
    End Function

    Friend Function HelpNamesSkipLinks(helpText As String) As Boolean
        If String.IsNullOrEmpty(helpText) Then Return False
        Return SkipLinksWord.IsMatch(helpText)
    End Function

    Friend Function HelpNamesBackupExcludes(helpText As String) As Boolean
        If String.IsNullOrEmpty(helpText) Then Return False
        For Each m As Match In BackupUsageLine.Matches(helpText)
            Dim rest As String = m.Groups("rest").Value
            If ExcludeDirFlag.IsMatch(rest) AndAlso ExcludeFileFlag.IsMatch(rest) Then Return True
        Next
        Return False
    End Function

    ''' <summary>Whether `commands --json` lists `backup set` with `run` and `list` (FMSWIN-1208). FileDO names it under
    ''' `families[].operations[]` (FMSWIN-1227); the top-level `commands[]` is read too. The event flags are not asked
    ''' for, because not every catalog lists them.</summary>
    Friend Function CatalogNamesBackupSet(json As String) As Boolean
        If String.IsNullOrWhiteSpace(json) Then Return False
        Try
            Using document As JsonDocument = JsonDocument.Parse(json)
                Dim root As JsonElement = document.RootElement
                If ArrayNamesBackupSet(root, "commands") Then Return True
                Dim families As JsonElement = Nothing
                If root.ValueKind <> JsonValueKind.Object OrElse
                   Not root.TryGetProperty("families", families) OrElse families.ValueKind <> JsonValueKind.Array Then Return False
                For Each family As JsonElement In families.EnumerateArray()
                    If ArrayNamesBackupSet(family, "operations") Then Return True
                Next
            End Using
        Catch ex As JsonException
        End Try
        Return False
    End Function

    Private Function ArrayNamesBackupSet(owner As JsonElement, arrayName As String) As Boolean
        Dim entries As JsonElement = Nothing
        If owner.ValueKind <> JsonValueKind.Object OrElse
           Not owner.TryGetProperty(arrayName, entries) OrElse entries.ValueKind <> JsonValueKind.Array Then Return False
        For Each entry As JsonElement In entries.EnumerateArray()
            If Not String.Equals(StringMember(entry, "name"), "backup set", StringComparison.Ordinal) Then Continue For
            Dim options As JsonElement = Nothing
            If Not entry.TryGetProperty("options", options) OrElse options.ValueKind <> JsonValueKind.Array Then Continue For
            Dim words As New HashSet(Of String)(StringComparer.Ordinal)
            For Each word As JsonElement In options.EnumerateArray()
                If word.ValueKind = JsonValueKind.String Then words.Add(word.GetString())
            Next
            If words.Contains("run") AndAlso words.Contains("list") Then Return True
        Next
        Return False
    End Function

    Private Function StringMember(element As JsonElement, name As String) As String
        Dim member As JsonElement = Nothing
        If element.ValueKind <> JsonValueKind.Object OrElse Not element.TryGetProperty(name, member) OrElse
           member.ValueKind <> JsonValueKind.String Then Return ""
        Return member.GetString()
    End Function

    Friend Sub ResetForTests()
        HelpCache.Clear()
    End Sub

    Friend Function HasBackupSet(exe As String) As Boolean
        Dim manifest As FileEngineManifest = Nothing
        If Not FileDoLocator.TryGetManifest(exe, manifest) Then Return False
        Return manifest.SupportsOperationAndOptions("backup set", {"run", "list"})
    End Function

    ''' <summary>The names in `backup set list --json` (`data.sets[].name`), or Nothing when the text is not that answer.</summary>
    Friend Function ParseSetNames(json As String) As List(Of String)
        If String.IsNullOrWhiteSpace(json) Then Return Nothing
        Try
            Using document As JsonDocument = JsonDocument.Parse(json)
                Dim data As JsonElement = Nothing
                Dim sets As JsonElement = Nothing
                If document.RootElement.ValueKind <> JsonValueKind.Object OrElse
                   Not document.RootElement.TryGetProperty("data", data) OrElse data.ValueKind <> JsonValueKind.Object OrElse
                   Not data.TryGetProperty("sets", sets) OrElse sets.ValueKind <> JsonValueKind.Array Then Return Nothing
                Dim names As New List(Of String)()
                For Each item As JsonElement In sets.EnumerateArray()
                    Dim name As String = StringMember(item, "name")
                    If name.Length > 0 Then names.Add(name)
                Next
                Return names
            End Using
        Catch ex As JsonException
            Return Nothing
        End Try
    End Function

    ''' <summary>The person's FileDO backup sets, asked every time in shared FileDO state via <see cref="Sza.FileEngineKit"/>;
    ''' Nothing when the call failed.</summary>
    Friend Function ListBackupSets(exe As String) As List(Of String)
        Dim manifest As FileEngineManifest = Nothing
        If Not FileDoLocator.TryGetManifest(exe, manifest) Then Return Nothing
        If Not manifest.SupportsOperationAndOptions("backup set", {"list"}) Then Return Nothing

        Dim runOpts As New FileEngineRunOptions With {
            .OperationName = "backup set",
            .Arguments = New String() {"backup", "set", "list"},
            .Isolation = FileDoLocator.CreateIsolationOptions(useSharedState:=True, suppressHistory:=True),
            .EnsureJsonFlag = True,
            .StopGraceMs = 500
        }
        Using cts As New CancellationTokenSource(TimeSpan.FromSeconds(10))
            Dim execResult As FileEngineExecutionResult = FileDoLocator.CreateTierARunner().RunWithResolvedEngine(
                exe, manifest, runOpts, cts.Token)
            If execResult Is Nothing OrElse Not execResult.Started OrElse Not execResult.Succeeded Then
                If execResult IsNot Nothing AndAlso execResult.Started Then
                    AppFileLogger.WriteLine("Scheduled operations: FileDO " & execResult.FormatSafeDiagnosticLog())
                End If
                Return Nothing
            End If
            Return ExtractSetNames(execResult.Data)
        End Using
    End Function

    Private Function ExtractSetNames(data As IReadOnlyDictionary(Of String, Object)) As List(Of String)
        If data Is Nothing Then Return Nothing
        Dim rawSets As Object = Nothing
        If Not data.TryGetValue("sets", rawSets) OrElse rawSets Is Nothing Then Return Nothing
        If TypeOf rawSets Is String Then Return Nothing
        Dim items As System.Collections.IEnumerable = TryCast(rawSets, System.Collections.IEnumerable)
        If items Is Nothing Then Return Nothing
        Dim names As New List(Of String)()
        For Each item As Object In items
            Dim entry As IDictionary(Of String, Object) = TryCast(item, IDictionary(Of String, Object))
            If entry Is Nothing Then Continue For
            Dim rawName As Object = Nothing
            If entry.TryGetValue("name", rawName) AndAlso rawName IsNot Nothing Then
                Dim name As String = TryCast(rawName, String)
                If Not String.IsNullOrEmpty(name) Then names.Add(name)
            End If
        Next
        Return names
    End Function

    Friend Function HasGenerations(exe As String) As Boolean
        Dim manifest As FileEngineManifest = Nothing
        If FileDoLocator.TryGetManifest(exe, manifest) AndAlso manifest.SupportsOperationAndOptions("backup", {"gen", "stem"}) Then
            Return True
        End If
        Return HelpNamesGenerations(ReadHelpCached(exe))
    End Function

    Friend Function HasDatedRetention(exe As String) As Boolean
        Dim manifest As FileEngineManifest = Nothing
        If FileDoLocator.TryGetManifest(exe, manifest) AndAlso manifest.SupportsOperationAndOptions("backup", {"keep-days", "keep-monthly", "stem"}) Then
            Return True
        End If
        Return HelpNamesDatedRetention(ReadHelpCached(exe))
    End Function

    Friend Function HasSkipLinks(exe As String) As Boolean
        Dim manifest As FileEngineManifest = Nothing
        If FileDoLocator.TryGetManifest(exe, manifest) AndAlso manifest.HasOption("backup", "skip-links") Then
            Return True
        End If
        Return HelpNamesSkipLinks(ReadHelpCached(exe))
    End Function

    Friend Function HasBackupExcludes(exe As String) As Boolean
        Dim manifest As FileEngineManifest = Nothing
        If FileDoLocator.TryGetManifest(exe, manifest) AndAlso manifest.SupportsOperationAndOptions("backup", {"--exclude-dir", "--exclude-file"}) Then
            Return True
        End If
        Return HelpNamesBackupExcludes(ReadHelpCached(exe))
    End Function

    Private Function ReadHelpCached(exe As String) As String
        Dim key As String = FileDoLocator.GetCacheKey(exe)
        If key.Length = 0 Then Return ""
        Return HelpCache.GetOrAdd(key, Function(k As String)
                                           Dim plan As FileEngineLaunchPlan = FileEngineIsolation.BuildLaunchPlan(
                                               "help",
                                               New String() {"help"},
                                               manifest:=Nothing,
                                               isolation:=FileDoLocator.CreateIsolationOptions(useSharedState:=False, suppressHistory:=True),
                                               ensureJsonFlag:=False)
                                           Dim req As New FileEngineProcessRequest With {
                                               .ExePath = exe,
                                               .Arguments = plan.Arguments,
                                               .EnvironmentVariables = plan.EnvironmentVariables,
                                               .WorkingDirectory = If(Path.GetDirectoryName(exe), ""),
                                               .StopGraceMs = 500,
                                               .PollIntervalMs = 100
                                           }
                                           Using cts As New CancellationTokenSource(TimeSpan.FromSeconds(10))
                                               Dim output As FileEngineProcessOutput = FileDoLocator.RunTransportRequest(req, cts.Token)
                                               If output Is Nothing OrElse Not output.Started Then
                                                   Dim safeToken As String = FileEngineFallbackPolicy.SanitizeDiagnosticToken(
                                                       If(output IsNot Nothing, output.FailureToken, "no-output"), "start-failed")
                                                   AppFileLogger.WriteLine("Scheduled operations: FileDO help-probe " & safeToken)
                                                   Return ""
                                               End If
                                               Return If(output.StandardOutput, "") & If(output.StandardError, "")
                                           End Using
                                       End Function)
    End Function

End Module
