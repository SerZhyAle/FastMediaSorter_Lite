#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Globalization
Imports System.IO
Imports System.IO.Compression
Imports System.Linq
Imports System.Runtime.InteropServices
Imports System.Text
Imports System.Text.Encodings.Web
Imports System.Text.Json
Imports System.Text.RegularExpressions
Imports System.Windows.Forms
Imports Microsoft.Win32
Imports Sza.DiagnosticsKit

''' <summary>
''' Builds the ZIP a user sends to the author from Settings -> About
''' (SPECIFICATION_SEND_LOGS_TO_AUTHOR.md). Collects the viewer log, the Share
''' Manager log when it exists (each with the log its logger rolled over), a generated
''' report.txt with version/OS/settings facts for a person and an environment.txt of
''' KEY=value facts for a parser, then packs them into %TEMP%. Every log is redacted
''' before it is cut (DIAGNOSTIC-REPORT 0.12; spec 039).
'''
''' Modern build only: the About tab exists only in the .NET 10 settings shell, and
''' the x86 fallback takes no new features (CLAUDE.md maintenance policy).
'''
''' Nothing here touches the network. The caller hands the finished file to the
''' user's own mail client - see Table_Form.SendLogs.vb.
''' </summary>
Public Module LogPackage

    ''' <summary>Per-entry ceiling on the text an archive entry carries; a longer log contributes its head and
    ''' its tail (item D of DIAGNOSTIC-REPORT 0.12 lets a product choose a ceiling below the contract's 16 MB
    ''' for a bundle that travels as a mail attachment). The report's "recent errors" read the same cap.</summary>
    Private Const MaxEntryBytes As Long = 2L * 1024L * 1024L

    ''' <summary>The part of <see cref="MaxEntryBytes"/> kept from the START of a cut log: the session header,
    ''' the version and the configuration the program logs on startup. The rest is the recent failure sequence.</summary>
    Friend Const HeadKeepBytes As Long = 256L * 1024L

    ''' <summary>A source longer than this is not read through the redactor at all (the logs roll at 8 MB; the
    ''' exchange server's own files are its business). It is replaced by the contract's omission marker.</summary>
    Friend Const MaxSourceBytes As Long = 64L * 1024L * 1024L

    ''' <summary>Above this the mail will not go through, so the UI offers "open" only.</summary>
    Public Const MaxPackageBytes As Long = 20L * 1024L * 1024L

    ''' <summary>The report's own version key (DIAGNOSTIC-REPORT 0.12 section 8 B; absent would mean 1).</summary>
    Friend Const EnvironmentSchemaVersion As Integer = EnvironmentSummary.SchemaVersion

    Private Const PackagePrefix As String = "fms-logs-"
    Private ReadOnly SessionLogFilePattern As New Regex(
        "^(?:viewer|companion)-\d{8}-\d{6}-\d{3}-\d+-\d+\.log$",
        RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant)

    Public Structure LogPackageResult
        ''' <summary>Full path of the ZIP, or "" when building failed.</summary>
        Public Path As String
        Public SizeBytes As Long
        ''' <summary>One human-readable line per archive entry, for the consent dialog. A source that exists
        ''' but could not be read has its own line here, naming the reason (ticket 182 L-3).</summary>
        Public Entries As List(Of String)
        Public OverSizeLimit As Boolean
        Public IsPartial As Boolean
        Public ServerSourcesFound As Boolean
        ''' <summary>The failure's type, for a test's message - never shown to the user.</summary>
        Public ErrorText As String
        ''' <summary>What ended the build, for the caller to describe in its own words
        ''' (APP-BEHAVIOUR rule 6) - or Nothing.</summary>
        Public Failure As Exception
        ''' <summary>Every log source that EXISTED, in archive order: included, or unreadable with its
        ''' reason. A source that does not exist is not here at all - a missing log is normal.</summary>
        Friend Sources As List(Of LogEntryOutcome)
    End Structure

    ' --- where the logs are, and what became of each (ticket 182 L-2, L-3) -------------------------

    ''' <summary>The folders every log location is built from. One value, so a test can seed a whole
    ''' machine (a service store, a per-user store, a helper's %TEMP% fallback) without touching the real
    ''' one - and so the viewer and the Share Manager, which both call the same module, cannot disagree.</summary>
    Friend Structure LogSourceRoots
        ''' <summary>The folder of the running exe.</summary>
        Public ExeDir As String
        Public LocalAppData As String
        Public CommonAppData As String
        ''' <summary>%TEMP% - where an elevated helper that could not trust the data directory leaves its log.</summary>
        Public TempDir As String
        ''' <summary>FMS_EXCHANGE_DATA_DIR, the exchange server's own override, or "".</summary>
        Public ExchangeDataDirOverride As String
        ''' <summary>The running program's own log (session viewer-*.log / companion-*.log, or legacy current.log / companion.log), or "".</summary>
        Public OwnLogPath As String
        ''' <summary>The running program's crash.log path (from AppFileLogger.CrashLogFilePath), or "".</summary>
        Public CrashLogPath As String
        ''' <summary>True when the active session log failed to initialize (emits session_log=unavailable in environment.txt).</summary>
        Public SessionLogUnavailable As Boolean
        Public ExchangeServiceDataDir As String
        Public RoamingAppData As String
        Public SystemTempDir As String
        Public WorkerDataDirOverride As String
        Public WorkerServiceDataDir As String
        Public RegistrationFailure As Boolean
        Public WorkerRegistrationFailure As Boolean
        Public ServerCommonAppData As String
        Public ServerLocalAppData As String
        Public ServerUserConfig As String
    End Structure

    ''' <summary>One archive entry and the places its file may be, in the order they are tried.</summary>
    Friend Structure LogSourceSpec
        Public EntryName As String
        Public Candidates As String()
        ''' <summary>The entry name of the log this one is the rolled-over copy of, or Nothing. Such a source has
        ''' no fixed candidates: <see cref="ResolveRolledSource"/> derives them from where its log was found.</summary>
        Public RolledOf As String
        Public Discovered As Boolean
        Public DiscoveryFailure As LogReadFailure
        Public IsServer As Boolean
    End Structure

    ''' <summary>Why a log that exists could not be read.</summary>
    Friend Enum LogReadFailure
        None
        AccessDenied
        InUse
        Other
        Disappeared
        ReparsePoint
        EnumerationFailed
        NonLocal
    End Enum

    Friend Enum LogSourceState
        ''' <summary>No candidate exists. Silent everywhere - the logs of a program that was never installed
        ''' or never ran are not an error.</summary>
        Missing
        Included
        ''' <summary>The file exists (or its name resolves) but opening or reading it failed: named in the
        ''' consent list and in report.txt with the reason.</summary>
        Unreadable
    End Enum

    ''' <summary>What became of one source. <see cref="Line"/> is the consent-list line.</summary>
    Friend Structure LogEntryOutcome
        Public EntryName As String
        Public State As LogSourceState
        Public SourcePath As String
        Public Failure As LogReadFailure
        ''' <summary>The exception's type name for an unreadable source (for the report), or "".</summary>
        Public FailureType As String
        ''' <summary>Bytes of text written into the entry (included sources), else 0.</summary>
        Public Bytes As Integer
        Public Line As String
        Public Cut As Boolean
        Public Omitted As Boolean
        Public IncompleteSnapshot As Boolean
    End Structure

    ''' <summary>One bounded source snapshot. Server exports write it immediately and retain only report metadata.</summary>
    Friend Structure LogSourceRead
        Public EntryName As String
        Public State As LogSourceState
        Public SourcePath As String
        ''' <summary>The source after redaction and, when it was long, after the cut (spec 039 phase 2).</summary>
        Public Content As CompactedLog
        Public Failure As LogReadFailure
        Public FailureType As String
        Public ContentBytes As Long
    End Structure

    ''' <summary>
    ''' One log as it goes into the archive: every line already redacted, then cut to its head and its tail
    ''' when it is longer than <see cref="MaxEntryBytes"/> (DIAGNOSTIC-REPORT 0.12 section 8 C and D -
    ''' redaction precedes truncation, a product may choose a lower ceiling). Byte counts are those of the
    ''' redacted UTF-8 text that is kept or dropped, terminators included.
    ''' </summary>
    Friend Structure CompactedLog
        ''' <summary>The source length captured ONCE, at open.</summary>
        Public SourceLength As Long
        ''' <summary>True when the source was too long to read through the redactor: nothing of it is kept.</summary>
        Public Omitted As Boolean
        Public IncompleteSnapshot As Boolean
        ''' <summary>The first whole lines, redacted. Never more than <see cref="HeadKeepBytes"/>.</summary>
        Public HeadBytes As Byte()
        ''' <summary>The last whole lines, redacted. Empty when the log was never cut and all of it is in the head.</summary>
        Public TailBytes As Byte()
        ''' <summary>Bytes of redacted text between the head and the tail that are not in the archive; 0 when nothing was cut.</summary>
        Public DroppedMiddleBytes As Long

        Public ReadOnly Property Cut As Boolean
            Get
                Return DroppedMiddleBytes > 0
            End Get
        End Property

        ''' <summary>Bytes of log text the entry carries (the marker line is not counted).</summary>
        Public ReadOnly Property KeptBytes As Long
            Get
                Return If(HeadBytes Is Nothing, 0L, CLng(HeadBytes.Length)) + If(TailBytes Is Nothing, 0L, CLng(TailBytes.Length))
            End Get
        End Property
    End Structure

    ''' <summary>
    ''' Collects everything and writes the ZIP. Safe to call from a background thread;
    ''' it only reads files and the registry.
    ''' </summary>
    Public Function Build() As LogPackageResult
        Return Build(AddressOf ReadRegistrySettings, Nothing, Nothing, Nothing)
    End Function

    ''' <summary>All retained local server logs, without launching or controlling a server (specification 272).</summary>
    ''' <param name="extraTextEntries">Optional text entries the caller adds beside the logs (archive entry name +
    ''' text; ticket FMSWIN-0379 P3: the Share Manager's last diagnostics result). The full Build overload
    ''' says what each one goes through.</param>
    Public Function BuildServerLogs(Optional extraTextEntries As IReadOnlyList(Of KeyValuePair(Of String, String)) = Nothing) As LogPackageResult
        Dim roots As LogSourceRoots = CurrentLogRoots()
        Return Build(AddressOf ReadRegistrySettings, Nothing, Nothing, roots:=roots, allServerLogs:=True, extraTextEntries:=extraTextEntries)
    End Function

    ''' <summary>
    ''' The same, with the settings source injected - the registry in the product, a
    ''' seeded list in the tests that prove a secret never reaches the archive.
    ''' </summary>
    Friend Function Build(settingsSource As Func(Of List(Of KeyValuePair(Of String, Object)))) As LogPackageResult
        Return Build(settingsSource, Nothing, Nothing, Nothing)
    End Function

    ''' <summary>
    ''' Full builder with injectable clock, destination directory, and report generator for deterministic tests.
    ''' Reserves a unique .partial file with CreateNew, finalizes it, then atomically publishes the ZIP.
    ''' Failure deletes only the unfinished file owned by this invocation.
    ''' </summary>
    ''' <param name="roots">Where the logs are (default: this machine, this process). A test seeds a whole layout.</param>
    ''' <param name="openSource">How a log is opened (default: shared read of a live file). A test makes one fail.</param>
    ''' <param name="hostingProbes">What the [hosting] block asks (default: the live probes). A test hands stubs.</param>
    ''' <param name="extraTextEntries">Text entries the caller adds (archive entry name + text), written after
    ''' environment.txt and listed in <see cref="LogPackageResult.Entries"/> by name. Each text goes through the
    ''' redaction report.txt takes (<see cref="RedactExtraEntryText"/>). An entry is refused - skipped, with the
    ''' reason and its position logged, never its name or text - when the name is empty, has a path separator, a
    ''' drive colon, <c>..</c> or a control character, is already used in the archive, or the text is over the
    ''' per-entry ceiling. A redaction that fails drops the entry: the raw text is never written.</param>
    Friend Function Build(settingsSource As Func(Of List(Of KeyValuePair(Of String, Object))),
                          now As DateTime?,
                          destinationDirectory As String,
                          Optional reportGenerator As Func(Of Func(Of List(Of KeyValuePair(Of String, Object))), String) = Nothing,
                          Optional roots As LogSourceRoots? = Nothing,
                          Optional openSource As Func(Of String, Stream) = Nothing,
                          Optional hostingProbes As HostingProbes = Nothing,
                          Optional allServerLogs As Boolean = False,
                          Optional enumerateSources As Func(Of String, IEnumerable(Of String)) = Nothing,
                          Optional extraTextEntries As IReadOnlyList(Of KeyValuePair(Of String, String)) = Nothing) As LogPackageResult
        Dim result As New LogPackageResult With {.Path = "", .Entries = New List(Of String)(), .Sources = New List(Of LogEntryOutcome)()}
        Dim reservedPath As String = Nothing
        Dim pendingPath As String = Nothing

        Try
            ' Both a marker in the log ("this is where the user asked") and a flush.
            AppFileLogger.WriteLine("User requested a log package")

            Dim destDir As String = If(String.IsNullOrEmpty(destinationDirectory), Path.GetTempPath(), destinationDirectory)
            If Not Directory.Exists(destDir) Then
                Directory.CreateDirectory(destDir)
            End If

            Dim currentTime As DateTime = If(now.HasValue, now.Value, DateTime.Now)
            Dim version As String = AppVersion()
            Dim effectiveSettingsSource As Func(Of List(Of KeyValuePair(Of String, Object))) = If(settingsSource, AddressOf ReadRegistrySettings)

            Dim zipStream As FileStream = Nothing
            For attempt As Integer = 0 To 99
                ' <Product>-logs-<version>-yyyyMMdd-HHmmss.zip and nothing after the stamp (DIAGNOSTIC-REPORT
                ' 0.12 item A leaves no room for a random token). CreateNew still decides who owns a name: a
                ' second package built in the same second takes the next free second.
                Dim stamp As String = currentTime.AddSeconds(attempt).ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)
                Dim candidate As String = Path.Combine(destDir, PackagePrefix & version & "-" & stamp & ".zip")
                Try
                    ' The final name never exposes an unfinished ZIP. The reservation is a sidecar.
                    If File.Exists(candidate) Then Continue For
                    zipStream = New FileStream(candidate & ".partial", FileMode.CreateNew, FileAccess.Write, FileShare.None)
                    pendingPath = candidate & ".partial"
                    reservedPath = candidate
                    Exit For
                Catch ex As IOException When File.Exists(candidate) OrElse File.Exists(candidate & ".partial")
                    ' Collision with existing file - retry with another token
                End Try
            Next

            If zipStream Is Nothing Then
                Throw New IOException("Failed to reserve a unique log package file in " & destDir)
            End If

            Dim tempDiagDir As String = Nothing
            Try
                If zipStream IsNot Nothing Then
                    Dim effectiveRoots As LogSourceRoots = If(roots.HasValue, roots.Value, CurrentLogRoots())
                    Dim envSummary As EnvironmentSummary = BuildEnvironmentSummary(currentTime.ToUniversalTime(), effectiveRoots.SessionLogUnavailable)
                    Dim reportArchive As New ReportArchive(envSummary, DiagnosticRedactor.KitRedactor) With {
                        .MaxArchiveBytes = ReportArchive.DefaultMaxArchiveBytes,
                        .LogLimits = New LogLimits With {
                            .MaxFileBytes = MaxEntryBytes + 4096L,
                            .HeadBytes = HeadKeepBytes,
                            .TailBytes = MaxEntryBytes - HeadKeepBytes,
                            .MaxSourceBytes = MaxSourceBytes
                        }
                    }

                    Dim reads As New List(Of LogSourceRead)()
                    Dim readByName As New Dictionary(Of String, LogSourceRead)(StringComparer.OrdinalIgnoreCase)
                    Dim pendingLogDocs As New List(Of KeyValuePair(Of String, String))()
                    Dim pendingSessionLogs As New List(Of String)()
                    Dim logOutcomes As New List(Of LogEntryOutcome)()
                    Dim plan As List(Of LogSourceSpec) = If(allServerLogs,
                        ServerLogSources.Discover(effectiveRoots, enumerateSources), PlanLogSources(effectiveRoots))
                    For Each planned As LogSourceSpec In plan
                        ' A rolled-over log is looked for beside the log it belongs to; the plan lists it right
                        ' after that log, so the parent is always read by now.
                        Dim spec As LogSourceSpec = planned
                        If Not String.IsNullOrEmpty(planned.RolledOf) Then
                            Dim parent As LogSourceRead = Nothing
                            readByName.TryGetValue(planned.RolledOf, parent)
                            spec = ResolveRolledSource(planned, parent)
                        End If
                        Dim read As LogSourceRead = ReadLogSource(spec, openSource)
                        If planned.IsServer AndAlso planned.Discovered Then result.ServerSourcesFound = True

                        Dim archiveRead As LogSourceRead = read
                        Dim useArchiveAddLog As Boolean = False
                        Dim sessionFileName As String = Path.GetFileName(If(read.SourcePath, read.EntryName))
                        If read.State = LogSourceState.Included AndAlso IsSessionLogFileName(sessionFileName) Then
                            archiveRead.EntryName = ReportArchive.LogFolder & sessionFileName
                            useArchiveAddLog = True
                        End If

                        If archiveRead.State <> LogSourceState.Missing Then
                            Dim outcome As LogEntryOutcome = BuildLogOutcome(archiveRead, pendingLogDocs, pendingSessionLogs, useArchiveAddLog, sessionFileName, tempDiagDir)
                            logOutcomes.Add(outcome)
                            If allServerLogs Then
                                result.IsPartial = result.IsPartial OrElse outcome.State = LogSourceState.Unreadable OrElse outcome.Cut OrElse outcome.Omitted OrElse outcome.IncompleteSnapshot
                            End If
                            ' Keep only metadata after staging text; memory does not retain 2 MiB byte buffers per source.
                            archiveRead.ContentBytes = archiveRead.Content.KeptBytes
                            archiveRead.Content.HeadBytes = Nothing
                            archiveRead.Content.TailBytes = Nothing
                            reads.Add(archiveRead)
                        End If
                        readByName(spec.EntryName) = read
                    Next

                    Dim crashPath As String = ResolveCrashLogPath(effectiveRoots)
                    Dim crashOutcome As LogEntryOutcome = AddCrashLogSource(reportArchive, crashPath, openSource, reads, tempDiagDir)
                    If allServerLogs AndAlso crashOutcome.State <> LogSourceState.Missing Then
                        result.IsPartial = result.IsPartial OrElse crashOutcome.State = LogSourceState.Unreadable OrElse crashOutcome.Cut OrElse crashOutcome.Omitted OrElse crashOutcome.IncompleteSnapshot
                    End If

                    Dim reportText As String = If(reportGenerator IsNot Nothing,
                                                  reportGenerator(effectiveSettingsSource),
                                                  BuildReport(effectiveSettingsSource, Nothing, DescribeLogSources(reads),
                                                              HostingReport.Build(If(hostingProbes, HostingProbesLive.Live())),
                                                              safeMetadata:=allServerLogs))
                    If allServerLogs Then
                        reportText &= Environment.NewLine & "[export]" & Environment.NewLine &
                            "partial=" & result.IsPartial.ToString() & Environment.NewLine &
                            "snapshot=bounded per file; files may grow or rotate during collection" & Environment.NewLine &
                            "remote_logs=not collected" & Environment.NewLine
                    End If

                    ' ReportArchive.Write places environment.txt first, then documents in insertion order,
                    ' then logs/crash.log (ahead of session logs), then AddLog session logs (or logs/session.log).
                    result.Entries.Add(ReportArchive.EnvironmentEntryName)
                    reportArchive.AddDocument("report.txt", RedactText(reportText))
                    result.Entries.Add("report.txt")
                    WriteExtraTextEntries(reportArchive, extraTextEntries, reads, readByName.Keys, result.Entries)

                    If crashOutcome.State <> LogSourceState.Missing Then
                        result.Sources.Add(crashOutcome)
                        If crashOutcome.Line IsNot Nothing Then result.Entries.Add(crashOutcome.Line)
                    End If
                    For Each outcome As LogEntryOutcome In logOutcomes
                        result.Sources.Add(outcome)
                        If outcome.Line IsNot Nothing Then result.Entries.Add(outcome.Line)
                    Next
                    For Each doc As KeyValuePair(Of String, String) In pendingLogDocs
                        reportArchive.AddDocument(doc.Key, doc.Value)
                    Next
                    For Each sessionPath As String In pendingSessionLogs
                        reportArchive.AddLog(sessionPath)
                    Next
                    ' Without a session log the archive writes a logs/session.log note; the consent list names it too.
                    If pendingSessionLogs.Count = 0 Then result.Entries.Add(ReportArchive.LogFolder & "session.log")

                    ' Release the .partial reservation handle so ReportArchive.Write can atomically populate it.
                    zipStream.Dispose()
                    zipStream = Nothing
                    reportArchive.Write(pendingPath)
                End If
            Finally
                If zipStream IsNot Nothing Then
                    zipStream.Dispose()
                    zipStream = Nothing
                End If
                If Not String.IsNullOrEmpty(tempDiagDir) Then
                    Try
                        If Directory.Exists(tempDiagDir) Then Directory.Delete(tempDiagDir, True)
                    Catch
                    End Try
                End If
            End Try

            File.Move(pendingPath, reservedPath)
            Dim info As New FileInfo(reservedPath)
            result.Path = reservedPath
            result.SizeBytes = info.Length
            result.OverSizeLimit = info.Length > MaxPackageBytes
        Catch ex As Exception
            AppFileLogger.LogException("LogPackage.Build", ex)
            If Not String.IsNullOrEmpty(pendingPath) Then
                Try
                    If File.Exists(pendingPath) Then File.Delete(pendingPath)
                Catch delEx As Exception
                    AppFileLogger.LogException("LogPackage.Build cleanup", delEx)
                End Try
            End If
            result.Path = ""
            result.ErrorText = ex.GetType().FullName
            result.Failure = ex
        End Try

        Return result
    End Function

    ''' <summary>Deletes leftovers of earlier runs. Quiet by design - a failure here
    ''' must never interrupt the user's actual request.</summary>
    Public Sub SweepOldPackages()
        SweepOldPackages(Nothing, Nothing)
    End Sub

    Friend Sub SweepOldPackages(targetDirectory As String, now As DateTime?)
        Try
            Dim dir As String = If(String.IsNullOrEmpty(targetDirectory), Path.GetTempPath(), targetDirectory)
            If Not Directory.Exists(dir) Then Return

            Dim currentTime As DateTime = If(now.HasValue, now.Value, DateTime.Now)
            Dim cutoff As DateTime = currentTime.AddDays(-7)

            For Each stale As String In Directory.GetFiles(dir, PackagePrefix & "*.zip")
                Try
                    SyncLock ActivePackages
                        If Not ActivePackages.Contains(stale) AndAlso File.GetLastWriteTime(stale) < cutoff Then File.Delete(stale)
                    End SyncLock
                Catch
                End Try
            Next
        Catch
        End Try
    End Sub

    Private ReadOnly ActivePackages As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>Protect a reviewed/handed-off archive from cleanup while a dialog or composer owns it.</summary>
    Public Function ProtectPackage(zipPath As String) As IDisposable
        Return New PackageLease(zipPath)
    End Function

    Private NotInheritable Class PackageLease
        Implements IDisposable
        Private ReadOnly zipPath As String
        Private ReadOnly heldFile As FileStream
        Public Sub New(value As String)
            zipPath = Path.GetFullPath(value)
            ' Read sharing lets Explorer/mail copy it; no delete sharing protects it from another process's sweep.
            heldFile = New FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read)
            SyncLock ActivePackages
                ActivePackages.Add(zipPath)
            End SyncLock
        End Sub
        Public Sub Dispose() Implements IDisposable.Dispose
            SyncLock ActivePackages
                ActivePackages.Remove(zipPath)
            End SyncLock
            heldFile.Dispose()
        End Sub
    End Class

    ''' <summary>This machine, this process: the folders every log location is built from.</summary>
    Friend Function CurrentLogRoots() As LogSourceRoots
        Dim roots As New LogSourceRoots With {.ExeDir = "", .LocalAppData = "", .CommonAppData = "", .TempDir = "",
                                              .ExchangeDataDirOverride = "", .OwnLogPath = ""}
        Try : roots.ExeDir = If(AppContext.BaseDirectory, "") : Catch : End Try
        Try : roots.LocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) : Catch : End Try
        Try : roots.CommonAppData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData) : Catch : End Try
        ' The account's folder, not this process's: the elevated helpers never see a user's TempFolder override.
        Try : roots.TempDir = AppCommands.CommandFiles.AccountTempPath() : Catch : End Try
        Try : roots.ExchangeDataDirOverride = If(Environment.GetEnvironmentVariable("FMS_EXCHANGE_DATA_DIR"), "") : Catch : End Try
        Try : roots.OwnLogPath = If(AppFileLogger.LogFilePath, "") : Catch : End Try
        Try : roots.CrashLogPath = If(AppFileLogger.CrashLogFilePath, "") : Catch : End Try
        Try : roots.SessionLogUnavailable = AppFileLogger.SessionLogUnavailable : Catch : End Try
        Try : roots.RoamingAppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) : Catch : End Try
        Try : roots.SystemTempDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp") : Catch : End Try
        Try
            Using key As RegistryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\CurrentControlSet\Services\FastMediaSorterExchangeServer")
                roots.ExchangeServiceDataDir = ServerLogSources.ServiceDataDirectory(TryCast(key?.GetValue("ImagePath"), String))
            End Using
        Catch
            roots.RegistrationFailure = True
        End Try
        Try
            Using key As RegistryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\CurrentControlSet\Services\FastMediaSorterCompanionSFTP")
                roots.WorkerServiceDataDir = ServerLogSources.WorkerServiceDataDirectory(TryCast(key?.GetValue("ImagePath"), String))
            End Using
        Catch
            roots.WorkerRegistrationFailure = True
        End Try
        Try : roots.WorkerDataDirOverride = If(Environment.GetEnvironmentVariable("FMS_COMPANION_DATA_DIR"), "") : Catch : End Try
        ' Go resolves these through its environment; known Windows folders remain historical candidates.
        Try : roots.ServerCommonAppData = If(Environment.GetEnvironmentVariable("ProgramData"), "") : Catch : End Try
        Try : roots.ServerLocalAppData = If(Environment.GetEnvironmentVariable("LOCALAPPDATA"), "") : Catch : End Try
        Try : roots.ServerUserConfig = If(Environment.GetEnvironmentVariable("APPDATA"), "") : Catch : End Try
        Return roots
    End Function

    Private Function Spec(entryName As String, ParamArray candidates As String()) As LogSourceSpec
        Dim kept As New List(Of String)()
        For Each candidate As String In candidates
            If Not String.IsNullOrWhiteSpace(candidate) Then kept.Add(candidate)
        Next
        Return New LogSourceSpec With {.EntryName = entryName, .Candidates = kept.ToArray()}
    End Function

    ''' <summary>
    ''' Every archive entry and the places its file may be (ticket 182 L-2), pure over <paramref name="roots"/>.
    ''' Names are FOLDER-QUALIFIED where the same file name exists in two products - exchange/service.log and
    ''' share/service.log never collide. Order of candidates is the order of authority: the machine store the
    ''' services write to first (it wins whenever it exists, exactly as each server resolves its own data
    ''' directory), then the per-user store of a console run, then - for the helpers' logs - the elevated
    ''' account's %TEMP% copy, which is where a helper that could not trust the data directory leaves it.
    ''' The first candidate that exists decides the entry, readable or not: an unreadable machine-store log is
    ''' reported as such, never silently replaced by an older per-user one.
    '''
    ''' This module is linked into the Share Manager too (ticket 028 Ф-3): the running program's own log goes
    ''' under its own file name, then the other program's (AppFileLogger is companion.log there, and the
    ''' viewer's current.log is the sibling to look for).
    ''' </summary>
    Friend Function PlanLogSources(roots As LogSourceRoots) As List(Of LogSourceSpec)
        Dim specs As New List(Of LogSourceSpec)()
        Dim exeDir As String = If(roots.ExeDir, "")
        Dim local As String = If(roots.LocalAppData, "")
        Dim common As String = If(roots.CommonAppData, "")
        Dim temp As String = If(roots.TempDir, "")

        If Not String.IsNullOrEmpty(roots.OwnLogPath) Then
            Dim own As LogSourceSpec = Spec(Path.GetFileName(roots.OwnLogPath), roots.OwnLogPath)
            specs.Add(own)
            specs.Add(RolledSpec(own))
        End If
        For Each sibling As LogSourceSpec In {
            Spec("current.log", Under(exeDir, "current.log"), Under(local, App_name, Second_App_Name, "logs", "current.log")),
            Spec("companion.log", Under(exeDir, "companion.log"), Under(local, "FastMediaSorterCompanion", "companion.log"))}
            If specs.Any(Function(s) String.Equals(s.EntryName, sibling.EntryName, StringComparison.OrdinalIgnoreCase)) Then Continue For
            specs.Add(sibling)
            specs.Add(RolledSpec(sibling))
        Next

        ' The exchange server: its data directories in the order the server prefers them.
        Dim exchangeDirs As New List(Of String)()
        If Not String.IsNullOrWhiteSpace(roots.ExchangeDataDirOverride) Then exchangeDirs.Add(roots.ExchangeDataDirOverride)
        If common.Length > 0 Then exchangeDirs.Add(Path.Combine(common, "FastMediaSorterExchange"))
        If local.Length > 0 Then exchangeDirs.Add(Path.Combine(local, "FastMediaSorterExchange"))
        For Each file As String In {"exchange.log", "exchange.log.1", "service.log"}
            specs.Add(Spec("exchange/" & file, exchangeDirs.SelectMany(Function(d) If(file.StartsWith("exchange.log", StringComparison.Ordinal),
                {LatestExchangeDayLog(d, file.EndsWith(".1", StringComparison.Ordinal)), Path.Combine(d, "logs", file)},
                {Path.Combine(d, "logs", file)})).ToArray()))
        Next
        ' The helpers' logs: only the machine store's logs\ and the %TEMP% fallback - a helper never writes
        ' into a per-user store.
        Dim exchangeMachineLogs As String = If(common.Length > 0, Path.Combine(common, "FastMediaSorterExchange", "logs"), "")
        For Each helperLog As String In {"install-exchange-service.log", "enable-exchange-server.log"}
            specs.Add(Spec("exchange/" & helperLog, Under(exchangeMachineLogs, helperLog), Under(temp, helperLog)))
        Next

        ' The folder-share worker's service: its machine store, then the per-user one of a User-edition run.
        Dim shareMachine As String = If(common.Length > 0, Path.Combine(common, "FastMediaSorterCompanion"), "")
        Dim shareUser As String = If(local.Length > 0, Path.Combine(local, "FastMediaSorterCompanion"), "")
        specs.Add(Spec("share/service.log", Under(shareMachine, "service.log"), Under(shareUser, "service.log")))
        specs.Add(Spec("share/install-share-service.log", Under(shareMachine, "install-share-service.log"), Under(temp, "install-share-service.log")))
        Return specs
    End Function

    ''' <summary>The entry name of the log a program's own logger rolled over: "previous.log" for the viewer's
    ''' current.log, "companion.previous.log" for the Share Manager's companion.log - both programs roll to the
    ''' file name previous.log in their own folder, so the archive qualifies them.</summary>
    Friend Function RolledEntryName(logEntryName As String) As String
        If String.Equals(logEntryName, "current.log", StringComparison.OrdinalIgnoreCase) Then Return "previous.log"
        Return Path.GetFileNameWithoutExtension(logEntryName) & ".previous.log"
    End Function

    ''' <summary>The "previous.log" that <c>AppFileLogger.RotateIfOversized</c> leaves beside a log. A rolled log
    ''' is the start of the same incident - the current one begins empty after the 8 MB roll-over - so it
    ''' travels with it. Where it is looked for depends on where the log itself was FOUND (the viewer writes
    ''' next to the exe or, failing that, under %LOCALAPPDATA%; both programs name the rolled file
    ''' previous.log), so the plan only says whose rolled copy this is and <see cref="ResolveRolledSource"/>
    ''' fills the candidate in once the log has been read.</summary>
    Private Function RolledSpec(log As LogSourceSpec) As LogSourceSpec
        Return New LogSourceSpec With {.EntryName = RolledEntryName(log.EntryName), .Candidates = New String() {}, .RolledOf = log.EntryName}
    End Function

    ''' <summary>The rolled log's single candidate: previous.log in the folder the parent log was found in.
    ''' A parent that does not exist leaves no candidate - a program that never ran has no rolled log, and a
    ''' previous.log beside some OTHER program's log must never stand in for it.</summary>
    Friend Function ResolveRolledSource(spec As LogSourceSpec, parent As LogSourceRead) As LogSourceSpec
        Dim candidates As String() = New String() {}
        If parent.State <> LogSourceState.Missing AndAlso Not String.IsNullOrEmpty(parent.SourcePath) Then
            Dim folder As String = Path.GetDirectoryName(parent.SourcePath)
            If Not String.IsNullOrEmpty(folder) Then candidates = New String() {Path.Combine(folder, "previous.log")}
        End If
        Return New LogSourceSpec With {.EntryName = spec.EntryName, .Candidates = candidates, .RolledOf = spec.RolledOf}
    End Function

    ''' <summary>Include the last serving day's log even when the server is stopped today. Only owned
    ''' day names qualify; the current day is the unreadable-folder fallback, preserving source diagnostics.</summary>
    Private Function LatestExchangeDayLog(dataDir As String, rolled As Boolean) As String
        Dim suffix As String = If(rolled, ".log.1", ".log")
        Dim folder As String = Path.Combine(dataDir, "logs")
        Dim fallback As String = Path.Combine(folder, "exchange-" & DateTime.UtcNow.ToString("yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture) & suffix)
        Try
            If Not Directory.Exists(folder) Then Return fallback
            Dim candidates As New List(Of String)()
            For Each candidate As String In Directory.GetFiles(folder, "exchange-*" & suffix)
                Dim name As String = Path.GetFileName(candidate)
                If name.Length <> 9 + 10 + suffix.Length Then Continue For
                Dim day As DateTime
                If DateTime.TryParseExact(name.Substring(9, 10), "yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture,
                    Globalization.DateTimeStyles.None, day) Then candidates.Add(candidate)
            Next
            Return If(candidates.OrderByDescending(Function(p) p, StringComparer.Ordinal).FirstOrDefault(), fallback)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Return fallback
        End Try
    End Function

    Private Function Under(root As String, ParamArray parts As String()) As String
        If String.IsNullOrEmpty(root) Then Return ""
        Dim all As New List(Of String) From {root}
        all.AddRange(parts)
        Return Path.Combine(all.ToArray())
    End Function

    ''' <summary>What a bounded read of a live log produced: the bytes themselves, so every
    ''' later step works on a snapshot that can no longer grow.</summary>
    Friend Structure TailSnapshot
        ''' <summary>The source length captured ONCE, at open.</summary>
        Public SourceLength As Long
        ''' <summary>The original bytes kept (never more than the cap), partial first record
        ''' and an incomplete trailing UTF-8 sequence already removed.</summary>
        Public Bytes As Byte()
        ''' <summary>True when the source was longer than the cap and only its tail is kept.</summary>
        Public Truncated As Boolean
    End Structure

    ''' <summary>
    ''' Reads at most <paramref name="cap"/> ORIGINAL bytes from the end of <paramref name="source"/>
    ''' (057.S15-4). The length is captured once; the read loop is bounded by it, so a file that is
    ''' appended to on every read, truncated or replaced underneath us still ends in a short read
    ''' rather than a long one. Bytes discarded to land on a record boundary were read, so they
    ''' count against the cap - the budget is the number of bytes that leave the file.
    ''' </summary>
    Friend Function ReadTail(source As Stream, cap As Long) As TailSnapshot
        Dim snapshot As New TailSnapshot With {.Bytes = New Byte() {}}
        Dim total As Long = source.Length
        snapshot.SourceLength = total
        snapshot.Truncated = total > cap
        Dim budget As Long = If(snapshot.Truncated, cap, total)
        If snapshot.Truncated Then source.Seek(total - cap, SeekOrigin.Begin)

        Dim collected As New MemoryStream(CInt(Math.Min(budget, 1024L * 1024L)))
        Using bounded As New BoundedReadStream(source, budget)
            Dim chunk(81919) As Byte
            Dim count As Integer = bounded.Read(chunk, 0, chunk.Length)
            While count > 0
                collected.Write(chunk, 0, count)
                count = bounded.Read(chunk, 0, chunk.Length)
            End While
        End Using

        Dim data As Byte() = collected.ToArray()
        Dim from As Integer = 0
        If snapshot.Truncated Then
            ' The tail-seek landed inside a record: start at the next line.
            Dim lf As Integer = Array.IndexOf(data, CByte(10))
            from = If(lf < 0, data.Length, lf + 1)
        End If
        Dim until As Integer = data.Length - IncompleteUtf8TailLength(data, from)
        If until < from Then until = from
        Dim kept(until - from - 1) As Byte
        If kept.Length > 0 Then Array.Copy(data, from, kept, 0, kept.Length)
        snapshot.Bytes = kept
        Return snapshot
    End Function

    ''' <summary>How many bytes at the end of <paramref name="data"/> are the start of a
    ''' multi-byte UTF-8 sequence that the cap cut short (0 when the end is clean).</summary>
    Friend Function IncompleteUtf8TailLength(data As Byte(), lowestIndex As Integer) As Integer
        Dim n As Integer = data.Length
        For back As Integer = 1 To Math.Min(3, n - lowestIndex)
            Dim b As Byte = data(n - back)
            If (b And &HC0) = &H80 Then Continue For ' a continuation byte: keep looking for its lead
            Dim needed As Integer = If((b And &HE0) = &HC0, 2, If((b And &HF0) = &HE0, 3, If((b And &HF8) = &HF0, 4, 1)))
            Return If(needed > back, back, 0)
        Next
        Return 0
    End Function

    ''' <summary>A missing file is not a failure: the program was never installed, never ran, or the
    ''' helper that writes the log never had to.</summary>
    Friend Function IsMissingFailure(ex As Exception) As Boolean
        Return TypeOf ex Is FileNotFoundException OrElse TypeOf ex Is DirectoryNotFoundException
    End Function

    ''' <summary>Why a file that is there could not be read. Pure.</summary>
    Friend Function ClassifyReadFailure(ex As Exception) As LogReadFailure
        If ex Is Nothing Then Return LogReadFailure.Other
        If TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is System.Security.SecurityException Then Return LogReadFailure.AccessDenied
        If TypeOf ex Is IOException Then
            ' The Win32 code is the low word of the HRESULT: 5 access denied, 32 sharing violation, 33 lock violation.
            Select Case ex.HResult And &HFFFF
                Case 5 : Return LogReadFailure.AccessDenied
                Case 32, 33 : Return LogReadFailure.InUse
            End Select
        End If
        Return LogReadFailure.Other
    End Function

    ''' <summary>The reason as the author reads it (report.txt is English).</summary>
    Friend Function ReasonText(failure As LogReadFailure) As String
        Select Case failure
            Case LogReadFailure.AccessDenied : Return "access denied"
            Case LogReadFailure.InUse : Return "in use by another process"
            Case LogReadFailure.Disappeared : Return "disappeared during collection"
            Case LogReadFailure.ReparsePoint : Return "reparse point omitted for safety"
            Case LogReadFailure.EnumerationFailed : Return "directory enumeration failed"
            Case LogReadFailure.NonLocal : Return "network store omitted; local export only"
            Case Else : Return "could not be read"
        End Select
    End Function

    ''' <summary>The Russian KEY of the reason as the user reads it in the consent list.</summary>
    Friend Function ReasonKey(failure As LogReadFailure) As String
        Select Case failure
            Case LogReadFailure.AccessDenied : Return "доступ к файлу запрещён"
            Case LogReadFailure.InUse : Return "файл занят другим процессом"
            Case LogReadFailure.Disappeared : Return "файл исчез во время сбора"
            Case LogReadFailure.ReparsePoint : Return "ссылка пропущена для безопасности"
            Case LogReadFailure.EnumerationFailed : Return "не удалось получить список файлов"
            Case LogReadFailure.NonLocal : Return "сетевое хранилище пропущено: экспорт только локальный"
            Case Else : Return "файл не удалось прочитать"
        End Select
    End Function

    ''' <summary>The consent-list line of a source that exists but could not be read: the entry name, then
    ''' the reason - so nothing is silently missing from what the user is about to send.</summary>
    Friend Function UnreadableLine(entryName As String, failure As LogReadFailure) As String
        Return Localization.TF("{0} - не включён в архив: {1}", entryName, Localization.T(ReasonKey(failure)))
    End Function

    ''' <summary>
    ''' Redacts a log line by line and only THEN cuts it to <see cref="HeadKeepBytes"/> of head and the rest of
    ''' <see cref="MaxEntryBytes"/> of tail (DIAGNOSTIC-REPORT 0.12 section 8 C: a tail that begins in the middle
    ''' of a multi-line secret defeats every line pattern, so nothing is cut before its text is clean). The
    ''' length is captured once and the read is bounded by it, so a file that keeps growing - or is truncated or
    ''' replaced - underneath us ends in a short read, never a long one. Kept streaming instead of
    ''' <c>ReportArchive.ReadRedactedLog</c> (<c>ReadToEnd</c>) or <c>LogCompaction.Compact</c> (contiguous buffer)
    ''' so 64 MB sources stay bounded at the 2 MB entry cap. A source longer than <see cref="MaxSourceBytes"/>
    ''' is not read at all (<see cref="CompactedLog.Omitted"/>).
    ''' </summary>
    Friend Function CompactRedacted(source As Stream) As CompactedLog
        Dim result As New CompactedLog With {.HeadBytes = New Byte() {}, .TailBytes = New Byte() {}}
        Dim total As Long = source.Length
        result.SourceLength = total
        If total > MaxSourceBytes Then
            result.Omitted = True
            Return result
        End If

        Const TailKeepBytes As Long = MaxEntryBytes - HeadKeepBytes
        Dim utf8 As New UTF8Encoding(False)
        Dim profile As String = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        Dim head As New MemoryStream()
        Dim tail As New Queue(Of Byte())()
        Dim tailBytes As Long = 0L
        Dim tailStarted As Boolean = False
        Dim redactor As New DiagnosticRedactor()

        Using bounded As New BoundedReadStream(source, total)
            Using reader As New StreamReader(bounded, utf8, False, 64 * 1024)
                Dim line As String = reader.ReadLine()
                While line IsNot Nothing
                    ' ReadLine drops the terminator; LF goes back, which every log reader accepts.
                    Dim clean As Byte() = utf8.GetBytes(RedactUserProfile(redactor.RedactLine(line), profile) & vbLf)
                    If Not tailStarted AndAlso head.Length + clean.Length <= HeadKeepBytes Then
                        head.Write(clean, 0, clean.Length)
                    Else
                        tailStarted = True
                        tail.Enqueue(clean)
                        tailBytes += clean.Length
                        While tailBytes > TailKeepBytes AndAlso tail.Count > 0
                            Dim oldest As Byte() = tail.Dequeue()
                            tailBytes -= oldest.Length
                            result.DroppedMiddleBytes += oldest.Length
                        End While
                    End If
                    line = reader.ReadLine()
                End While
                result.IncompleteSnapshot = bounded.ShortRead
            End Using
        End Using

        result.HeadBytes = head.ToArray()
        Dim joined As New MemoryStream(CInt(Math.Min(tailBytes, Integer.MaxValue)))
        For Each piece As Byte() In tail
            joined.Write(piece, 0, piece.Length)
        Next
        result.TailBytes = joined.ToArray()
        Return result
    End Function

    ''' <summary>The line that stands where the middle of a cut log was, formatted via <see cref="DiagnosticMarkers"/>.</summary>
    Friend Function TruncationMarker(content As CompactedLog) As String
        Return DiagnosticMarkers.FormatCompacted(DiagnosticMarkers.Truncated,
                                                 content.DroppedMiddleBytes,
                                                 content.HeadBytes.Length,
                                                 content.TailBytes.Length)
    End Function

    ''' <summary>The line that replaces a source too long to be redacted before it is cut, formatted via <see cref="DiagnosticMarkers"/>.</summary>
    Friend Function OmissionMarker(content As CompactedLog) As String
        Return DiagnosticMarkers.FormatOmitted(DiagnosticMarkers.ReasonOversizedUntrusted, content.SourceLength)
    End Function

    Friend Function IsSessionLogFileName(fileName As String) As Boolean
        If String.IsNullOrEmpty(fileName) Then Return False
        Return SessionLogFilePattern.IsMatch(fileName)
    End Function

    Friend Function ResolveCrashLogPath(roots As LogSourceRoots) As String
        If Not String.IsNullOrWhiteSpace(roots.CrashLogPath) Then Return roots.CrashLogPath
        If Not String.IsNullOrWhiteSpace(roots.OwnLogPath) Then
            Dim dir As String = Path.GetDirectoryName(roots.OwnLogPath)
            If Not String.IsNullOrEmpty(dir) Then Return Path.Combine(dir, CrashLog.FileName)
        End If
        Return ""
    End Function

    Private Function FormatCompactedLog(content As CompactedLog) As String
        If content.Omitted Then Return OmissionMarker(content) & vbLf
        Dim utf8 As New UTF8Encoding(False)
        Dim sb As New StringBuilder()
        If content.HeadBytes IsNot Nothing AndAlso content.HeadBytes.Length > 0 Then
            sb.Append(utf8.GetString(content.HeadBytes))
        End If
        If content.Cut Then
            sb.Append(TruncationMarker(content)).Append(vbLf)
        End If
        If content.TailBytes IsNot Nothing AndAlso content.TailBytes.Length > 0 Then
            sb.Append(utf8.GetString(content.TailBytes))
        End If
        Return sb.ToString()
    End Function

    Private Function WriteTempDiagnosticFile(ByRef tempDiagDir As String, fileName As String, content As String) As String
        If String.IsNullOrEmpty(tempDiagDir) Then
            tempDiagDir = Path.Combine(Path.GetTempPath(), "fms-diag-" & Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(tempDiagDir)
        End If
        Dim target As String = Path.Combine(tempDiagDir, fileName)
        File.WriteAllText(target, content, New UTF8Encoding(False))
        Return target
    End Function

    Private Function BuildLogOutcome(read As LogSourceRead,
                                     pendingLogDocs As List(Of KeyValuePair(Of String, String)),
                                     pendingSessionLogs As List(Of String),
                                     useArchiveAddLog As Boolean,
                                     sessionFileName As String,
                                     ByRef tempDiagDir As String) As LogEntryOutcome
        Dim outcome As New LogEntryOutcome With {
            .EntryName = read.EntryName, .State = read.State, .SourcePath = read.SourcePath,
            .Failure = read.Failure, .FailureType = read.FailureType, .Bytes = 0, .Line = Nothing,
            .Cut = read.Content.Cut, .Omitted = read.Content.Omitted, .IncompleteSnapshot = read.Content.IncompleteSnapshot}
        Select Case read.State
            Case LogSourceState.Included
                Dim text As String = FormatCompactedLog(read.Content)
                Dim written As Long = Encoding.UTF8.GetByteCount(text)
                If useArchiveAddLog Then
                    ' Never hand AddLog the live file: the ZIP must hold what was read and measured for the consent list.
                    pendingSessionLogs.Add(WriteTempDiagnosticFile(tempDiagDir, sessionFileName, text))
                Else
                    pendingLogDocs.Add(New KeyValuePair(Of String, String)(read.EntryName, text))
                End If
                outcome.Bytes = CInt(Math.Min(written, CLng(Integer.MaxValue)))
                outcome.Line = FormatIncludedLine(read.EntryName, written, read.Content)
            Case LogSourceState.Unreadable
                outcome.Line = UnreadableLine(read.EntryName, read.Failure)
        End Select
        Return outcome
    End Function

    Private Function FormatIncludedLine(entryName As String, written As Long, content As CompactedLog) As String
        Dim line As String = entryName & "  (" & DescribeSize(written) & ")"
        If content.Cut Then line = Localization.TF("{0} - сокращён: сохранены начало и конец", line)
        If content.Omitted Then line = Localization.TF("{0} - пропущен: превышен предел чтения", entryName)
        If content.IncompleteSnapshot Then line = Localization.TF("{0} - файл сократился во время сбора", line)
        Return line
    End Function

    Private Function AddCrashLogSource(reportArchive As ReportArchive,
                                       crashPath As String,
                                       openSource As Func(Of String, Stream),
                                       reads As List(Of LogSourceRead),
                                       ByRef tempDiagDir As String) As LogEntryOutcome
        Dim empty As New LogEntryOutcome With {.EntryName = ReportArchive.CrashLogEntryName, .State = LogSourceState.Missing, .SourcePath = "", .Failure = LogReadFailure.None, .FailureType = ""}
        If String.IsNullOrEmpty(crashPath) Then Return empty

        ' The same bounded read as every other log: never AddCrashLog on the live file, which the kit would read
        ' whole and cut without telling the consent list.
        If Not File.Exists(crashPath) Then Return empty
        Dim read As LogSourceRead = ReadLogSource(New LogSourceSpec With {
            .EntryName = ReportArchive.CrashLogEntryName, .Candidates = New String() {crashPath}, .Discovered = True}, openSource)
        Dim outcome As New LogEntryOutcome With {
            .EntryName = read.EntryName, .State = read.State, .SourcePath = read.SourcePath,
            .Failure = read.Failure, .FailureType = read.FailureType,
            .Cut = read.Content.Cut, .Omitted = read.Content.Omitted, .IncompleteSnapshot = read.Content.IncompleteSnapshot}
        If read.State = LogSourceState.Included Then
            Dim text As String = FormatCompactedLog(read.Content)
            Dim written As Long = Encoding.UTF8.GetByteCount(text)
            ' ReportArchive.AddDocument reserves logs/*; stage bounded text so AddCrashLog places it at logs/crash.log.
            reportArchive.AddCrashLog(WriteTempDiagnosticFile(tempDiagDir, CrashLog.FileName, text))
            outcome.Bytes = CInt(Math.Min(written, CLng(Integer.MaxValue)))
            outcome.Line = FormatIncludedLine(read.EntryName, written, read.Content)
        Else
            outcome.Line = UnreadableLine(read.EntryName, read.Failure)
        End If
        read.ContentBytes = read.Content.KeptBytes
        read.Content.HeadBytes = Nothing
        read.Content.TailBytes = Nothing
        reads.Insert(0, read)
        Return outcome
    End Function

    ''' <summary>
    ''' Reads one source: the first candidate that is not MISSING decides it. Included (redacted, then cut to
    ''' its head and tail; read once and bounded, so a log that keeps growing cannot outrun the read) or Unreadable with the reason; a source
    ''' with no existing candidate comes back Missing and stays silent.
    '''
    ''' The share mode is the point of the default opener: AppFileLogger holds current.log open for writing,
    ''' so ZipFileExtensions.CreateEntryFromFile - which opens with FileShare.Read - throws IOException on the
    ''' very file this feature exists for.
    '''
    ''' Existence is decided by OPENING, never by File.Exists: where the enrolled user has no right on a file
    ''' (the exchange state directory before ticket 182 L-1 gave them nothing), File.Exists answers False and
    ''' the log would have been "missing" - the silent hole this function exists to close. Opening such a file
    ''' fails with access denied, which is a different, loud answer.
    ''' </summary>
    Friend Function ReadLogSource(spec As LogSourceSpec, Optional openSource As Func(Of String, Stream) = Nothing) As LogSourceRead
        Dim result As New LogSourceRead With {
            .EntryName = spec.EntryName, .State = LogSourceState.Missing, .SourcePath = "",
            .Failure = LogReadFailure.None, .FailureType = ""}
        Dim opener As Func(Of String, Stream) = If(openSource, AddressOf OpenLiveLog)
        If spec.DiscoveryFailure <> LogReadFailure.None Then
            result.State = LogSourceState.Unreadable
            result.Failure = spec.DiscoveryFailure
            Return result
        End If
        If spec.Candidates Is Nothing Then Return result
        For Each candidate As String In spec.Candidates
            If String.IsNullOrEmpty(candidate) Then Continue For
            Try
                Dim content As CompactedLog
                If spec.Discovered AndAlso openSource Is Nothing AndAlso ServerLogSources.HasReparsePoint(candidate) Then
                    result.State = LogSourceState.Unreadable
                    result.Failure = LogReadFailure.ReparsePoint
                    Return result
                End If
                Using source As Stream = opener(candidate)
                    content = CompactRedacted(source)
                End Using
                result.State = LogSourceState.Included
                result.SourcePath = candidate
                result.Content = content
                Return result
            Catch ex As Exception
                If IsMissingFailure(ex) AndAlso Not spec.Discovered Then Continue For
                If spec.Discovered Then
                    AppFileLogger.WriteLine("LogPackage: " & spec.EntryName & " read failed; reason=" & If(IsMissingFailure(ex), LogReadFailure.Disappeared, ClassifyReadFailure(ex)).ToString())
                Else
                    AppFileLogger.LogException("LogPackage: " & spec.EntryName & " exists but could not be read", ex)
                End If
                result.State = LogSourceState.Unreadable
                result.SourcePath = candidate
                result.Failure = If(IsMissingFailure(ex), LogReadFailure.Disappeared, ClassifyReadFailure(ex))
                result.FailureType = ex.GetType().Name
                Return result
            End Try
        Next
        Return result
    End Function

    ''' <summary>Writes an included source into the archive - already redacted by <see cref="CompactRedacted"/>,
    ''' with the contract's marker where a long log was cut or left out - or describes an unreadable one.
    ''' Never throws.</summary>
    Friend Function WriteLogSource(archive As ZipArchive, read As LogSourceRead) As LogEntryOutcome
        Dim outcome As New LogEntryOutcome With {
            .EntryName = read.EntryName, .State = read.State, .SourcePath = read.SourcePath,
            .Failure = read.Failure, .FailureType = read.FailureType, .Bytes = 0, .Line = Nothing}
        outcome.Cut = read.Content.Cut
        outcome.Omitted = read.Content.Omitted
        outcome.IncompleteSnapshot = read.Content.IncompleteSnapshot
        Select Case read.State
            Case LogSourceState.Included
                Try
                    Dim content As CompactedLog = read.Content
                    Dim entry As ZipArchiveEntry = archive.CreateEntry(read.EntryName, CompressionLevel.Optimal)
                    Dim written As Long = 0L
                    Using target As Stream = entry.Open()
                        Dim utf8 As New UTF8Encoding(False)
                        If content.Omitted Then
                            Dim marker As Byte() = utf8.GetBytes(OmissionMarker(content) & vbLf)
                            target.Write(marker, 0, marker.Length)
                            written = marker.Length
                        Else
                            target.Write(content.HeadBytes, 0, content.HeadBytes.Length)
                            written = content.HeadBytes.Length
                            If content.Cut Then
                                Dim marker As Byte() = utf8.GetBytes(TruncationMarker(content) & vbLf)
                                target.Write(marker, 0, marker.Length)
                                written += marker.Length
                            End If
                            target.Write(content.TailBytes, 0, content.TailBytes.Length)
                            written += content.TailBytes.Length
                        End If
                    End Using
                    outcome.Bytes = CInt(Math.Min(written, CLng(Integer.MaxValue)))
                    outcome.Line = read.EntryName & "  (" & DescribeSize(written) & ")"
                    If content.Cut Then outcome.Line = Localization.TF("{0} - сокращён: сохранены начало и конец", outcome.Line)
                    If content.Omitted Then outcome.Line = Localization.TF("{0} - пропущен: превышен предел чтения", read.EntryName)
                    If content.IncompleteSnapshot Then outcome.Line = Localization.TF("{0} - файл сократился во время сбора", outcome.Line)
                Catch ex As Exception
                    ' A failed ZIP write invalidates the entire archive, including disk-full failures.
                    Throw
                End Try
            Case LogSourceState.Unreadable
                outcome.Line = UnreadableLine(read.EntryName, read.Failure)
        End Select
        Return outcome
    End Function

    ''' <summary>
    ''' One source straight into the archive from one path - the shape the tests of the tail and the
    ''' redaction use. Missing comes back with no line; Included and Unreadable as in the package.
    ''' </summary>
    Friend Function CopyLogEntry(archive As ZipArchive, entryName As String, sourcePath As String,
                                 Optional openSource As Func(Of String, Stream) = Nothing) As LogEntryOutcome
        Dim read As LogSourceRead = ReadLogSource(
            New LogSourceSpec With {.EntryName = entryName, .Candidates = New String() {sourcePath}}, openSource)
        If read.State = LogSourceState.Missing Then
            Return New LogEntryOutcome With {.EntryName = entryName, .State = LogSourceState.Missing, .SourcePath = "",
                                             .Failure = LogReadFailure.None, .FailureType = "", .Bytes = 0, .Line = Nothing}
        End If
        Return WriteLogSource(archive, read)
    End Function

    ''' <summary>The "[log sources]" lines of report.txt: what went in, and - with the reason - what exists
    ''' but could not be read. A source that does not exist is not mentioned (a missing log is normal).</summary>
    Friend Function DescribeLogSources(reads As IEnumerable(Of LogSourceRead)) As List(Of String)
        Dim lines As New List(Of String)()
        For Each read As LogSourceRead In reads
            Select Case read.State
                Case LogSourceState.Included
                    If read.Content.Omitted Then
                        lines.Add(read.EntryName & ": NOT included - " & DescribeSize(read.Content.SourceLength) &
                                  " is over the " & DescribeSize(MaxSourceBytes) & " read limit; reason=oversized_untrusted")
                    Else
                        lines.Add(read.EntryName & ": included (" & DescribeSize(If(read.Content.HeadBytes Is Nothing, read.ContentBytes, read.Content.KeptBytes)) & ")" &
                                  If(read.Content.Cut, ", head and tail (" & DescribeSize(read.Content.DroppedMiddleBytes) & " of the middle left out)", "") &
                                  If(read.Content.IncompleteSnapshot, "; reason=source_shortened", ""))
                    End If
                Case LogSourceState.Unreadable
                    lines.Add(read.EntryName & ": NOT included - " & ReasonText(read.Failure) &
                              " (reason=" & read.Failure.ToString() & ")")
            End Select
        Next
        If lines.Count = 0 Then lines.Add("no log file found")
        Return lines
    End Function

    Private Function OpenLiveLog(path As String) As Stream
        Return New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
    End Function
    ''' <summary>
    ''' A read-only stream wrapper that bounds reading to a fixed number of bytes from the current position,
    ''' preventing tail-readers from reading to a growing live EOF (057.S15-4).
    ''' </summary>
    Friend NotInheritable Class BoundedReadStream
        Inherits Stream

        Private ReadOnly inner As Stream
        Private remainingBytes As Long
        Friend Property ShortRead As Boolean

        Public Sub New(inner As Stream, maxBytesToRead As Long)
            Me.inner = inner
            Me.remainingBytes = Math.Max(0L, maxBytesToRead)
        End Sub

        Public Overrides ReadOnly Property CanRead As Boolean
            Get
                Return inner.CanRead
            End Get
        End Property

        Public Overrides ReadOnly Property CanSeek As Boolean
            Get
                Return False
            End Get
        End Property

        Public Overrides ReadOnly Property CanWrite As Boolean
            Get
                Return False
            End Get
        End Property

        Public Overrides ReadOnly Property Length As Long
            Get
                Return remainingBytes
            End Get
        End Property

        Public Overrides Property Position As Long
            Get
                Throw New NotSupportedException()
            End Get
            Set(value As Long)
                Throw New NotSupportedException()
            End Set
        End Property

        Public Overrides Function Read(buffer As Byte(), offset As Integer, count As Integer) As Integer
            If remainingBytes <= 0 Then Return 0
            Dim toRead As Integer = CInt(Math.Min(CLng(count), remainingBytes))
            Dim readCount As Integer = inner.Read(buffer, offset, toRead)
            If readCount > 0 Then
                remainingBytes -= readCount
            Else
                ShortRead = True
                remainingBytes = 0
            End If
            Return readCount
        End Function

        Public Overrides Sub Flush()
        End Sub

        Public Overrides Function Seek(offset As Long, origin As SeekOrigin) As Long
            Throw New NotSupportedException()
        End Function

        Public Overrides Sub SetLength(value As Long)
            Throw New NotSupportedException()
        End Sub

        Public Overrides Sub Write(buffer As Byte(), offset As Integer, count As Integer)
            Throw New NotSupportedException()
        End Sub
    End Class

    ' --- extra text entries the caller adds (ticket FMSWIN-0379 P3) --------------------------------------

    ''' <summary>The redaction every text of the archive that is not a log takes (report.txt, the extra entries):
    ''' the line redactor first, then the user-profile prefix.</summary>
    Private Function RedactText(text As String) As String
        Return RedactUserProfile(New DiagnosticRedactor().Redact(text))
    End Function

    ''' <summary>Why an extra entry is refused, or "" when it can be written. The names an archive already holds
    ''' are in <paramref name="usedNames"/> (compared without case: the file system the archive is unpacked on
    ''' does not tell them apart).</summary>
    Friend Function ExtraEntryRefusal(entryName As String, text As String, usedNames As ISet(Of String)) As String
        If String.IsNullOrWhiteSpace(entryName) Then Return "empty-name"
        If entryName.IndexOfAny({"/"c, "\"c, ":"c}) >= 0 OrElse entryName.Contains("..") OrElse
           entryName.Any(Function(c) Char.IsControl(c)) Then Return "unsafe-name"
        If usedNames.Contains(entryName) Then Return "name-in-use"
        If text IsNot Nothing AndAlso Encoding.UTF8.GetByteCount(text) > MaxEntryBytes Then Return "too-large"
        Return ""
    End Function

    ''' <summary>Writes the caller's extra text entries right after environment.txt and report.txt, listing each by name in
    ''' <paramref name="entries"/> (before the logs), for the consent list.
    ''' A refused or unredactable entry is skipped and logged with its position and reason only: the name is the
    ''' caller's and the text is never logged.</summary>
    Private Sub WriteExtraTextEntries(reportArchive As ReportArchive, extras As IReadOnlyList(Of KeyValuePair(Of String, String)),
                                      reads As List(Of LogSourceRead), plannedNames As IEnumerable(Of String), entries As List(Of String))
        If extras Is Nothing OrElse extras.Count = 0 Then Return
        Dim used As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {ReportArchive.EnvironmentEntryName, "report.txt"}
        For Each read As LogSourceRead In reads
            used.Add(read.EntryName)
        Next
        If plannedNames IsNot Nothing Then
            For Each name As String In plannedNames
                used.Add(name)
            Next
        End If
        Dim insertAt As Integer = 2
        For index As Integer = 0 To extras.Count - 1
            Dim extra As KeyValuePair(Of String, String) = extras(index)
            Dim refusal As String = ExtraEntryRefusal(extra.Key, extra.Value, used)
            Dim redacted As String = Nothing
            If refusal.Length = 0 Then
                Try
                    redacted = RedactExtraEntryText(extra.Key, extra.Value)
                Catch ex As Exception
                    refusal = "redaction-failed"
                End Try
            End If
            If refusal.Length > 0 Then
                AppFileLogger.WriteLine("LogPackage: extra entry #" & index.ToString(CultureInfo.InvariantCulture) & " refused; reason=" & refusal)
                Continue For
            End If
            reportArchive.AddDocument(extra.Key, redacted)
            used.Add(extra.Key)
            entries.Insert(Math.Min(insertAt, entries.Count), extra.Key)
            insertAt += 1
        Next
    End Sub

    ''' <summary>The text of an extra entry through the redaction report.txt takes (<see cref="RedactText"/>).
    ''' A ".json" entry that parses is redacted by its decoded string values first (a path inside a JSON string
    ''' has doubled backslashes the path pattern would not match) and then as ONE line, the form the redactor's
    ''' JSON branch reads: a line-by-line pass over an indented document turns every bare "{" line into the
    ''' marker and leaves a file nobody can parse. What still parses afterwards is indented again. Secret-shaped
    ''' content makes the redactor mark the value or, for a secret-named property or a "name=[" shape, the whole
    ''' line, and the entry is then just "[REDACTED]": it fails closed and never ships half-redacted.</summary>
    Friend Function RedactExtraEntryText(entryName As String, text As String) As String
        Dim source As String = If(text, "")
        If Not entryName.EndsWith(".json", StringComparison.OrdinalIgnoreCase) Then Return RedactText(source)
        Dim compact As String = Nothing
        Try
            compact = RewriteJson(source, False, AddressOf RedactText)
        Catch ex As JsonException
            Return RedactText(source)
        End Try
        Dim redacted As String = RedactText(compact)
        Try
            Return RewriteJson(redacted, True, Nothing)
        Catch ex As JsonException
            Return redacted
        End Try
    End Function

    ''' <summary>The document again, indented or on one line, every string value through <paramref name="transform"/>
    ''' (or as it is when that is Nothing). The readable form keeps the UI language unescaped. Throws
    ''' <see cref="JsonException"/> for text that is not JSON.</summary>
    Private Function RewriteJson(json As String, indented As Boolean, transform As Func(Of String, String)) As String
        Using document As JsonDocument = JsonDocument.Parse(json)
            Using stream As New MemoryStream()
                Dim options As New JsonWriterOptions With {.Indented = indented, .Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping}
                Using writer As New Utf8JsonWriter(stream, options)
                    WriteJsonElement(writer, document.RootElement, transform)
                End Using
                Return Encoding.UTF8.GetString(stream.ToArray())
            End Using
        End Using
    End Function

    Private Sub WriteJsonElement(writer As Utf8JsonWriter, element As JsonElement, transform As Func(Of String, String))
        Select Case element.ValueKind
            Case JsonValueKind.Object
                writer.WriteStartObject()
                For Each member As JsonProperty In element.EnumerateObject()
                    writer.WritePropertyName(member.Name)
                    WriteJsonElement(writer, member.Value, transform)
                Next
                writer.WriteEndObject()
            Case JsonValueKind.Array
                writer.WriteStartArray()
                For Each item As JsonElement In element.EnumerateArray()
                    WriteJsonElement(writer, item, transform)
                Next
                writer.WriteEndArray()
            Case JsonValueKind.String
                Dim value As String = If(element.GetString(), "")
                writer.WriteStringValue(If(transform Is Nothing, value, transform(value)))
            Case Else
                element.WriteTo(writer)
        End Select
    End Sub

    ''' <summary>
    ''' The diagnostic sheet. English on purpose - the author reads it, not the user.
    ''' </summary>
    Friend Function BuildReport(settingsSource As Func(Of List(Of KeyValuePair(Of String, Object))),
                                Optional dumpDirectory As String = Nothing,
                                Optional logSourceLines As IEnumerable(Of String) = Nothing,
                                Optional hostingBlock As String = Nothing,
                                Optional safeMetadata As Boolean = False) As String
        Dim sb As New StringBuilder()

        sb.AppendLine(ProductNames.Full & " - diagnostic report")
        sb.AppendLine("Generated: " & DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture))
        sb.AppendLine()

        sb.AppendLine("[application]")
        sb.AppendLine("Running exe: " & Path.GetFileName(CurrentExePath()))
        sb.AppendLine("Version: " & AppVersion())
        For Each sibling As String In {"FastMediaSorter_LITE.exe", "FastMediaSorter_x86.exe", "FastMediaSorterCompanion.exe"}
            ' VB is case-insensitive, so a local named "path" would shadow System.IO.Path.
            Dim siblingPath As String = Path.Combine(AppContext.BaseDirectory, sibling)
            sb.AppendLine(sibling & ": " & If(File.Exists(siblingPath), FileVersionOf(siblingPath), "not present"))
        Next
        sb.AppendLine("Packaged (MSIX): " & IsPackaged().ToString())
        sb.AppendLine()

        sb.AppendLine("[system]")
        sb.AppendLine("OS: " & Environment.OSVersion.ToString())
        sb.AppendLine("64-bit OS: " & Environment.Is64BitOperatingSystem.ToString() &
                      "; 64-bit process: " & Environment.Is64BitProcess.ToString())
        sb.AppendLine("Processors: " & Environment.ProcessorCount.ToString(CultureInfo.InvariantCulture))
        sb.AppendLine("Culture: " & CultureInfo.CurrentCulture.Name &
                      "; UI culture: " & CultureInfo.CurrentUICulture.Name)
        sb.AppendLine("UI language: " & Localization.CurrentCode)
        sb.AppendLine("Screen: " & DescribeScreens())
        sb.AppendLine()

        sb.AppendLine("[components]")
        For Each component As KeyValuePair(Of String, String) In ComponentPaths()
            Dim componentPath As String = component.Value
            sb.AppendLine(component.Key & ": " &
                          If(File.Exists(componentPath),
                             "present (" & DescribeSize(New FileInfo(componentPath).Length) & ")",
                             "missing"))
        Next
        sb.AppendLine("tessdata: " & DescribeTessdata())
        sb.AppendLine()

        ' Ticket 182 L-4: the machine, the two services, the ports and the firewall - what an author
        ' needs to read a Server host without asking. Built by HostingReport from injected probes;
        ' never a login, a hash, a fingerprint or the public endpoint (see its remarks).
        sb.AppendLine("[hosting]")
        If String.IsNullOrEmpty(hostingBlock) Then
            sb.AppendLine("not collected")
        Else
            sb.Append(hostingBlock.TrimEnd(ControlChars.Cr, ControlChars.Lf)).AppendLine()
        End If
        sb.AppendLine()

#If Not NETFRAMEWORK Then
        ' Ticket 232 rule 6: the support bundle may carry the step codes of the last diagnosis
        ' and never an address, a login, a fingerprint or a server name.
        Dim diagSummary As String = ConnectionDiagnosisEngine.LastRedactedSummary
        If Not String.IsNullOrEmpty(diagSummary) Then
            sb.AppendLine("[connection diagnosis]")
            sb.Append(diagSummary.TrimEnd(ControlChars.Cr, ControlChars.Lf)).AppendLine()
            sb.AppendLine()
        End If
#End If

        ' Ticket 182 L-3: what went into the archive and, with the reason, what exists but could not.
        sb.AppendLine("[log sources]")
        If logSourceLines Is Nothing Then
            sb.AppendLine("not collected")
        Else
            For Each sourceLine As String In logSourceLines
                sb.AppendLine(sourceLine)
            Next
        End If
        sb.AppendLine()

        sb.AppendLine("[settings]")
        Try
            For Each line As String In DescribeSettings(settingsSource(), safeNamesOnly:=safeMetadata)
                sb.AppendLine(line)
            Next
        Catch ex As Exception
            sb.AppendLine("unreadable: settings_read_failed")
        End Try
        sb.AppendLine()

        sb.AppendLine("[crash dumps - names and sizes only; contents excluded]")
        sb.AppendLine(If(safeMetadata, "not collected", DescribeCrashDumps(If(dumpDirectory, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CrashDumps")))))
        sb.AppendLine()
        sb.AppendLine("[recent errors]")
        Dim errors As List(Of String) = If(safeMetadata, New List(Of String)(), RecentErrorLines())
        If errors.Count = 0 Then
            sb.AppendLine(If(safeMetadata, "see sanitized log entries", "none found in the log"))
        Else
            For Each line As String In errors
                sb.AppendLine(line)
            Next
        End If

        Return sb.ToString()
    End Function

    ''' <summary>
    ''' environment.txt - the part of the bundle a parser reads (DIAGNOSTIC-REPORT 0.12 rule 2 and section 8 B):
    ''' greppable <c>KEY=value</c> lines, time in UTC, <c>schema_version</c> first, facts and counts only. report.txt
    ''' travels beside it for the person who reads. This product keeps no catalog of titles, URLs or history, so
    ''' the metric set is stated as unavailable (<c>volume_metrics=unavailable</c>, DIAGNOSTIC-REPORT 0.15 item 3) rather than filled from anything the user
    ''' authored. Values are single-line and never carry a path; the account name does not appear.
    ''' </summary>
    Friend Function BuildEnvironmentSummary(generatedUtc As DateTime, Optional sessionLogUnavailable As Boolean? = Nothing) As EnvironmentSummary
        Dim utc As DateTime = If(generatedUtc.Kind = DateTimeKind.Local, generatedUtc.ToUniversalTime(), DateTime.SpecifyKind(generatedUtc, DateTimeKind.Utc))
        Dim summary As New EnvironmentSummary(DiagnosticRedactor.KitRedactor)
        summary.AddUtc("generated_utc", New DateTimeOffset(utc, TimeSpan.Zero))
        summary.Add("app_id", "FastMediaSorter")
        summary.Add("app_version", OneLine(AppVersion()))
        summary.Add("runtime", OneLine(RuntimeInformation.FrameworkDescription))
        summary.Add("os", OneLine(RuntimeInformation.OSDescription))
        summary.Add("os_arch", RuntimeInformation.OSArchitecture.ToString())
        summary.Add("process_arch", RuntimeInformation.ProcessArchitecture.ToString())
        summary.Add("ui_language", OneLine(Localization.CurrentCode))
        summary.Add("media_backend", "LibVlc")
        summary.Add("packaged", IsPackaged().ToString())
        summary.AddUnavailable("volume_metrics")
        Dim unavailable As Boolean = If(sessionLogUnavailable.HasValue, sessionLogUnavailable.Value, AppFileLogger.SessionLogUnavailable)
        If unavailable Then summary.AddSessionLogUnavailable()
        Return summary
    End Function

    Friend Function BuildEnvironment(generatedUtc As DateTime, Optional sessionLogUnavailable As Boolean? = Nothing) As String
        Return BuildEnvironmentSummary(generatedUtc, sessionLogUnavailable).ToText()
    End Function

    ''' <summary>One line, for a KEY=value file: control characters become spaces.</summary>
    Private Function OneLine(value As String) As String
        If String.IsNullOrEmpty(value) Then Return ""
        Dim chars As Char() = value.ToCharArray()
        For i As Integer = 0 To chars.Length - 1
            If Char.IsControl(chars(i)) Then chars(i) = " "c
        Next
        Return New String(chars).Trim()
    End Function

    Friend Function DescribeCrashDumps(dumpDirectory As String) As String
        Try
            If Not Directory.Exists(dumpDirectory) Then Return "none found"
            Dim lines As New List(Of String)
            For Each dump In New DirectoryInfo(dumpDirectory).EnumerateFiles("FastMediaSorter*.dmp").OrderBy(Function(item) item.Name, StringComparer.OrdinalIgnoreCase)
                ' Metadata only: never open a dump, copy it or add it as a ZIP entry.
                lines.Add(dump.Name & ": " & dump.Length.ToString(CultureInfo.InvariantCulture) & " bytes")
            Next
            Return If(lines.Count = 0, "none found", String.Join(Environment.NewLine, lines))
        Catch
            Return "could not list dump metadata"
        End Try
    End Function

    Friend Function ComponentPaths() As List(Of KeyValuePair(Of String, String))
        Dim baseDir As String = AppContext.BaseDirectory
        Return New List(Of KeyValuePair(Of String, String))(New KeyValuePair(Of String, String)() {
            New KeyValuePair(Of String, String)("libvlc x64", Path.Combine(baseDir, "libvlc", "win-x64", "libvlc.dll")),
            New KeyValuePair(Of String, String)("libvlc x86", Path.Combine(baseDir, "libvlc", "win-x86", "libvlc.dll")),
            New KeyValuePair(Of String, String)("tesseract x64", Path.Combine(baseDir, "x64", "tesseract50.dll")),
            New KeyValuePair(Of String, String)("share worker", Path.Combine(baseDir, "companion", "fms-share-worker.exe")),
            New KeyValuePair(Of String, String)("exchange server", Path.Combine(baseDir, "exchange", "fms-exchange-server.exe"))
        })
    End Function

    Private Function DescribeTessdata() As String
        Try
            Dim dir As String = Path.Combine(AppContext.BaseDirectory, "tessdata")
            If Not Directory.Exists(dir) Then Return "no bundled folder"
            Dim names As String() = Directory.GetFiles(dir, "*.traineddata").
                Select(Function(f) Path.GetFileNameWithoutExtension(f)).OrderBy(Function(n) n, StringComparer.Ordinal).ToArray()
            If names.Length = 0 Then Return "folder is empty"
            Return String.Join(", ", names)
        Catch ex As Exception
            Return "unreadable: " & ex.Message
        End Try
    End Function

    ''' <summary>
    ''' Settings whose VALUES are safe to send: switches, numbers, modes, window sizes,
    ''' language codes. Nothing on this list can hold a path, a name the user typed, an
    ''' address or a credential. A value that is not here never leaves the machine
    ''' (spec 039 phase 1): the hive also holds user paths and the Share Manager's
    ''' per-share JSON with its PINs, which the name-based secret filter had missed.
    ''' A setting added to the product later is therefore counted, not sent, until it
    ''' is added here on purpose.
    ''' </summary>
    Friend ReadOnly SafeSettingNames As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        "AllowNewWindows", "AnimatedPerspective", "AnimatedPerspectiveSpeed", "AppDpi", "AppHeight", "AppLeft", "AppTop",
        "AppWidth", "CopyMode", "DynamicPerspective", "ExifAutoRotate", "FirstRun", "HighQualityScaling",
        "IsVideoLoop", "LastCounter", "NoRequestBeforeFileOperation", "NoRequestBeforeJpegRecompress", "PicturePanelHeight", "PicturePanelLeft",
        "PicturePanelTop", "PicturePanelWidth", "Picture_Box_Height_At_Panel", "Picture_Box_Width_At_Panel",
        "RunsCount", "SettingsWindowDpi", "SettingsWindowHeight", "SettingsWindowWidth", "SettingsResourcesListHeight", "ShowFileDates", "ShowFileSizes",
        "ShowInfoOverlay", "ShowPictureSizes", "ShowRecipientsOverlay", "SlideshowIntervalSec", "SortDir",
        "TableOpened", "UseIndependentThreadForOperationsWithFiles", "UserAlreadyAskedForAssociations",
        "VideoMuted", "VideoVolume", "WheelZooms", "chkTopMost", "color_scheme", "isPerspective",
        "mediaViewedCount", "EditorHeight", "EditorLeft", "EditorTop", "EditorWidth",
        "UiLanguage", "Is_Russian_Language",
        "NameCollisionPolicy", "AfterFileOperation", "AdvanceAfterCopy", "RevealStatusOnFileOperation", "DeleteToRecycleBin", "ConfirmDelete",
        "CreateMissingDestination", "IncludeSubfolders", "IncludedExtensions", "InterfaceScalePercent",
        "NewImageScaleMode", "ReduceMotion", "ModernChrome", "ChromePinned", "ChromeSize", "ChromeScalePercent", "ChromeRow1Pinned", "ChromeRow2Pinned", "ChromeStatusPinned", "ChromeDocumentPinned", "ChromeTransportPinned", "ChromeOpacityPercent", "ChromeCornerRadius", "RecipientsOverlayPosition", "RecipientsOverlayWidth",
        "RecipientsOverlayFontSize", "RecipientsOverlayOpacity", "RecipientsOverlayVisibleRows", "RecipientsOverlayPinned",
        "RecipientsOverlayHasCustomPosition", "RecipientsOverlayCustomX", "RecipientsOverlayCustomY", "RecipientsOverlayPlace",
        "ChromeRow1Place", "ChromeRow2Place", "ChromeStatusPlace", "ChromeWindowControlsPlace", "ChromeTransportPlace",
        "SlideshowRandomOrder", "StopSlideshowOnManualNavigation", "SlideshowUiMode", "VideoAutoplay", "PreloadVideoDriver",
        "IncludeVideoInNavigation", "RememberVideoPosition", "VideoControlsHideDelaySec",
        "SeekShortSec", "SeekMediumSec", "SeekLongSec", "HideCursorAfterSec",
        "GesturesEnabled", "GesturesTriggerButton", "GesturesThreshold", "GesturesShowHud", "GesturesShowTrail",
        "ShowVideoControlsWhenPaused", "VideoSingleClickAction", "VideoEndAction", "PreferredAudioLanguage",
        "PreferredSubtitleLanguage", "AudioEndAction", "IncludeAudioInNavigation", "IncludeDocumentInNavigation",
        "AudioControlsAlwaysVisible", "AudioVisualiser", "SleepTimerMinutes", "StartupOpenMode",
        "ResumeLastPlayback", "BackgroundPreload", "BackgroundPreloadBufferSize", "RecentFilesLimit", "RecentFoldersLimit", "OcrDiskCacheMaxMb", "DecodeCacheMaxMb",
        "AnimatedViaVideo", "AnimatedViaVideoFfmpegAsked", "ConfirmReplaceWithVideo", "ConfirmLargeRemoteDownload", "ArchiveCacheMaxMb", "ArchiveMaxEntryMb", "ArchiveMaxEntries",
        "SecureIncludeInNavigation", "SecureRememberMinutes", "SecureShowTrueName", "CustomHotkeys",
        "OcrEnabled", "OcrAutoMode", "OcrEngine", "OcrSourceLang", "TranslateProvider", "TranslateTargetLang",
        "OverlayVisible", "OverlayOpacity", "OcrDiskCache", "OllamaModel", "OcrModelQuality", "OcrPageMode",
        "Share_AutostartEnabled", "Share_AutostartOffered", "Share_ExpandedSections", "Share_ExternalAccessIntent",
        "Share_LanOnlyExport", "Share_ListenPort", "Share_MaxConnections", "Share_OpenWindowOnStartup",
        "Share_ServerFeaturesEnabled", "Share_ListHeight", "Share_DevicesListHeight", "Share_WindowHeight", "Share_WindowMaximized", "Share_WindowWidth",
        "Share_WindowX", "Share_WindowY", "Share_WorkerEverStarted", "AppWindowState",
        "Exchange_ListenPort", "Exchange_KeepRunningOnExit", "Exchange_EverStarted",
        "FileManagerViewMode", "FileManagerContentMode", "FileManagerShowHiddenFiles", "FileManagerNonMediaOpenAction",
        "FileManagerShowLocalPlaces", "FileManagerShowResourcePlaces", "FileManagerShowDevicePlaces", "FileManagerRememberSort",
        "FilesTwoPanes", "FilesPaneModeA", "FilesPaneModeB", "FilesShowTree",
        "ExplorerMenuEnabled", "ExplorerMenuOpenImages", "ExplorerMenuOpenVideoAudio", "ExplorerMenuOpenDocuments",
        "ExplorerMenuOpenArchives", "ExplorerMenuOpenFolder", "ExplorerMenuConvertDocument", "ExplorerMenuScheduleBackup",
        "ExplorerMenuScheduleOperation", "ExplorerMenuShareFolder", "ExplorerMenuBroadcast",
        "DocumentConvertShowHereChoice"
    }

    ''' <summary>"|"-joined path lists: the author learns how many, never which.</summary>
    Private ReadOnly CountedListSettingNames As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        "RecentFolders", "RecentMediaFiles"
    }

    ''' <summary>Emitted in no form at all - not the value, not "hidden", not the name.
    ''' The Share Manager's per-share JSON carries the PINs and the shared host paths.</summary>
    Private ReadOnly NeverEmittedSettingNames As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        "Share_RootParams", "Share_KnownFolders"
    }

    Private Function ReadRegistrySettings() As List(Of KeyValuePair(Of String, Object))
        Dim values As New List(Of KeyValuePair(Of String, Object))()
        Dim keyPath As String = "Software\VB and VBA Program Settings\" & App_name & "\" & Second_App_Name
        Using key As RegistryKey = Registry.CurrentUser.OpenSubKey(keyPath, False)
            If key Is Nothing Then Return values
            For Each name As String In key.GetValueNames()
                ' Unknown values need only contribute a count; secret values are never read for export.
                Dim readValue As Boolean = SafeSettingNames.Contains(name) OrElse CountedListSettingNames.Contains(name) OrElse IsRecipientSlot(name)
                values.Add(New KeyValuePair(Of String, Object)(name, If(readValue, key.GetValue(name), Nothing)))
            Next
        End Using
        Return values
    End Function

    ''' <summary>
    ''' The [settings] lines of the report. Allow-listed values are written as they are;
    ''' a secret shows only its name; path lists become a count; a recipient slot says
    ''' only whether it is set; everything else is summed into one "not sent" line.
    ''' Pure, so the tests can seed it.
    ''' </summary>
    Friend Function DescribeSettings(values As IEnumerable(Of KeyValuePair(Of String, Object)),
                                     Optional safeNamesOnly As Boolean = False) As List(Of String)
        Dim lines As New List(Of String)()
        Dim withheld As Integer = 0
        Dim any As Boolean = False

        If values IsNot Nothing Then
            For Each pair As KeyValuePair(Of String, Object) In values.OrderBy(Function(p) p.Key, StringComparer.Ordinal)
                any = True
                Dim name As String = If(pair.Key, "")
                If NeverEmittedSettingNames.Contains(name) Then Continue For
                If safeNamesOnly AndAlso Not SafeSettingNames.Contains(name) AndAlso Not CountedListSettingNames.Contains(name) AndAlso Not IsRecipientSlot(name) Then
                    withheld += 1
                    Continue For
                End If

                Dim text As String = If(Convert.ToString(pair.Value, CultureInfo.InvariantCulture), "")
                If IsSecretSetting(name) Then
                    lines.Add(name & "=<hidden>")
                ElseIf SafeSettingNames.Contains(name) Then
                    lines.Add(name & "=" & text)
                ElseIf CountedListSettingNames.Contains(name) Then
                    Dim count As Integer = text.Split({"|"c}, StringSplitOptions.RemoveEmptyEntries).Length
                    lines.Add(name & "=<" & count.ToString(CultureInfo.InvariantCulture) & " entries, not sent>")
                ElseIf IsRecipientSlot(name) Then
                    lines.Add(name & "=" & If(text.Length = 0, "<empty>", "<set, path not sent>"))
                Else
                    withheld += 1
                End If
            Next
        End If

        If Not any Then
            lines.Add("no saved profile")
        ElseIf withheld > 0 Then
            lines.Add("(" & withheld.ToString(CultureInfo.InvariantCulture) & " other values not sent)")
        End If
        Return lines
    End Function

    ''' <summary>MoveOn, MoveOn0 .. MoveOn10: the recipient folders of the sort hotkeys.</summary>
    Private Function IsRecipientSlot(name As String) As Boolean
        If Not name.StartsWith("MoveOn", StringComparison.OrdinalIgnoreCase) Then Return False
        Return name.Substring(6).All(Function(c) Char.IsDigit(c))
    End Function

    ''' <summary>
    ''' Replaces the user-profile folder with &lt;USER&gt;, so the account name does not
    ''' leave the machine with the report and the log tails. Case-insensitive, like the
    ''' file system; both slash directions.
    ''' </summary>
    Friend Function RedactUserProfile(text As String) As String
        Return RedactUserProfile(DiagnosticRedactor.Clean(text), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))
    End Function

    Friend Function RedactUserProfile(text As String, profilePath As String) As String
        If String.IsNullOrEmpty(text) OrElse String.IsNullOrEmpty(profilePath) Then Return text
        Dim profile As String = profilePath.TrimEnd("\"c, "/"c)
        ' A bare drive root would redact half the text and hide nothing.
        If profile.Length < 4 Then Return text
        Dim redacted As String = ReplaceIgnoreCase(text, profile, "<USER>")
        Return ReplaceIgnoreCase(redacted, profile.Replace("\"c, "/"c), "<USER>")
    End Function

    Private Function ReplaceIgnoreCase(text As String, find As String, replacement As String) As String
        Dim index As Integer = text.IndexOf(find, StringComparison.OrdinalIgnoreCase)
        If index < 0 Then Return text
        Dim sb As New StringBuilder(text.Length)
        Dim start As Integer = 0
        While index >= 0
            sb.Append(text, start, index - start)
            sb.Append(replacement)
            start = index + find.Length
            index = text.IndexOf(find, start, StringComparison.OrdinalIgnoreCase)
        End While
        sb.Append(text, start, text.Length - start)
        Return sb.ToString()
    End Function

    Friend Function IsSecretSetting(name As String) As Boolean
        If name Is Nothing Then Return False
        Return name.IndexOf("ApiKey", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
               name.IndexOf("Password", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
               name.IndexOf("Secret", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
               name.IndexOf("Token", StringComparison.OrdinalIgnoreCase) >= 0
    End Function

    ''' <summary>The last few exception lines of the log - a shortcut so the author does
    ''' not have to scan a two-megabyte tail to see what broke.</summary>
    Friend Function RecentErrorLines(Optional openSource As Func(Of String, Stream) = Nothing, Optional logPathOverride As String = Nothing) As List(Of String)
        Dim found As New List(Of String)()
        Try
            Dim logPath As String = If(logPathOverride, AppFileLogger.LogFilePath)
            If String.IsNullOrEmpty(logPath) OrElse Not File.Exists(logPath) Then Return found

            Dim snapshot As CompactedLog
            Using stream As Stream = If(openSource, AddressOf OpenLiveLog)(logPath)
                snapshot = CompactRedacted(stream)
            End Using
            Using reader As New StreamReader(New MemoryStream(snapshot.HeadBytes.Concat(snapshot.TailBytes).ToArray()), New UTF8Encoding(False), False)
                Dim line As String = reader.ReadLine()
                While line IsNot Nothing
                    If line.IndexOf("xception", StringComparison.Ordinal) >= 0 OrElse
                       line.IndexOf("Unhandled", StringComparison.Ordinal) >= 0 Then
                        found.Add(line)
                        If found.Count > 200 Then found.RemoveAt(0)
                    End If
                    line = reader.ReadLine()
                End While
            End Using
        Catch ex As Exception
            found.Add("unreadable: " & ex.Message)
        End Try

        If found.Count > 20 Then found.RemoveRange(0, found.Count - 20)
        Return found
    End Function

    Private Function DescribeScreens() As String
        Try
            Dim parts As New List(Of String)()
            For Each screen As Screen In Screen.AllScreens
                parts.Add(screen.Bounds.Width.ToString(CultureInfo.InvariantCulture) & "x" &
                          screen.Bounds.Height.ToString(CultureInfo.InvariantCulture) &
                          If(screen.Primary, " (primary)", ""))
            Next
            Return String.Join("; ", parts)
        Catch
            Return "unknown"
        End Try
    End Function

    Private Function CurrentExePath() As String
        Try
            ' Not Assembly.Location: it is "" in a single-file publish.
            Using current As Process = Process.GetCurrentProcess()
                Return current.MainModule.FileName
            End Using
        Catch
            Return AppContext.BaseDirectory
        End Try
    End Function

    Private Function AppVersion() As String
        Try
            Return Application.ProductVersion
        Catch
            Return "unknown"
        End Try
    End Function

    Private Function FileVersionOf(filePath As String) As String
        Try
            Return FileVersionInfo.GetVersionInfo(filePath).FileVersion
        Catch
            Return "present, version unreadable"
        End Try
    End Function

    Private Function IsPackaged() As Boolean
        Try
            ' An MSIX install lives under WindowsApps; good enough as a fact for a
            ' report, and it needs no packaging API reference.
            Return AppContext.BaseDirectory.IndexOf("\WindowsApps\", StringComparison.OrdinalIgnoreCase) >= 0
        Catch
            Return False
        End Try
    End Function

    ''' <summary>Human-readable size for the consent dialog and the report.</summary>
    Public Function DescribeSize(bytes As Long) As String
        If bytes < 1024L Then Return bytes.ToString(CultureInfo.InvariantCulture) & " B"
        If bytes < 1024L * 1024L Then Return (bytes / 1024.0).ToString("0.#", CultureInfo.InvariantCulture) & " KB"
        Return (bytes / (1024.0 * 1024.0)).ToString("0.#", CultureInfo.InvariantCulture) & " MB"
    End Function

End Module
#End If
