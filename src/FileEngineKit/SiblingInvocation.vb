Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Runtime.InteropServices
Imports Microsoft.Win32

''' <summary>
''' Reads and writes SIBLING-INVOCATION rule 1 records. The seam keeps tests off the real registry.
''' </summary>
Public Interface ISiblingRecordStore
    ''' <summary>The record of one program, or Nothing when there is none or it cannot be read.</summary>
    Function Read(productId As String) As FileEngineInstallRecord
    Sub Write(productId As String, record As FileEngineInstallRecord)
End Interface

''' <summary>
''' Optional read-only enumeration of every record under a store's root, whatever its exe name.
''' Kept separate from ISiblingRecordStore so existing store implementations remain compatible.
''' </summary>
Public Interface ISiblingRecordEnumerable
    Function ReadAll() As IReadOnlyList(Of FileEngineInstallRecord)
End Interface

''' <summary>
''' The per-user records under HKCU\Software\SZA\Programs\&lt;ProductId&gt; (or a custom root for tests): four REG_SZ values.
''' </summary>
Public NotInheritable Class WindowsSiblingRecordStore
    Implements ISiblingRecordStore, ISiblingRecordEnumerable

    Public Const RecordRoot As String = "Software\SZA\Programs"

    Private ReadOnly _recordRoot As String

    Public Sub New()
        _recordRoot = RecordRoot
    End Sub

    Public Sub New(recordRootPath As String)
        If String.IsNullOrWhiteSpace(recordRootPath) Then
            Throw New ArgumentException("Registry root path must not be empty.", NameOf(recordRootPath))
        End If
        If recordRootPath.IndexOf(ChrW(0)) >= 0 OrElse recordRootPath.IndexOf("/"c) >= 0 Then
            Throw New ArgumentException("Registry root path contains an invalid character.", NameOf(recordRootPath))
        End If
        Dim trimmed As String = recordRootPath.Trim().Trim("\"c)
        If trimmed.Length = 0 Then
            Throw New ArgumentException("Registry root path must not be empty.", NameOf(recordRootPath))
        End If
        _recordRoot = trimmed
    End Sub

    Public ReadOnly Property RootPath As String
        Get
            Return _recordRoot
        End Get
    End Property

    Public Shared Function IsValidProductId(productId As String) As Boolean
        If String.IsNullOrWhiteSpace(productId) Then Return False
        If productId.IndexOfAny(New Char() {"\"c, "/"c, ChrW(0)}) >= 0 Then Return False
        Return String.Equals(productId.Trim(), productId, StringComparison.Ordinal)
    End Function

    Public Function Read(productId As String) As FileEngineInstallRecord Implements ISiblingRecordStore.Read
        If Not IsValidProductId(productId) Then Return Nothing
        Try
            Using key As RegistryKey = Registry.CurrentUser.OpenSubKey(_recordRoot & "\" & productId, writable:=False)
                If key Is Nothing Then Return Nothing
                Return ReadRecord(key, productId)
            End Using
        Catch ex As UnauthorizedAccessException
            Return Nothing
        Catch ex As IOException
            Return Nothing
        Catch ex As Security.SecurityException
            Return Nothing
        End Try
    End Function

    ''' <summary>
    ''' Reads every readable subkey with a valid product id under RootPath, sorted OrdinalIgnoreCase,
    ''' regardless of executable name. Callers decide staleness and carried filtering.
    ''' </summary>
    Public Function ReadAll() As IReadOnlyList(Of FileEngineInstallRecord) Implements ISiblingRecordEnumerable.ReadAll
        Dim records As New List(Of FileEngineInstallRecord)()
        Try
            Using rootKey As RegistryKey = Registry.CurrentUser.OpenSubKey(_recordRoot, writable:=False)
                If rootKey Is Nothing Then Return records.AsReadOnly()
                Dim names As String() = rootKey.GetSubKeyNames()
                Array.Sort(names, StringComparer.OrdinalIgnoreCase)
                For Each subName As String In names
                    If Not IsValidProductId(subName) Then Continue For
                    Try
                        Using subKey As RegistryKey = rootKey.OpenSubKey(subName, writable:=False)
                            If subKey Is Nothing Then Continue For
                            records.Add(ReadRecord(subKey, subName))
                        End Using
                    Catch ex As UnauthorizedAccessException
                    Catch ex As IOException
                    Catch ex As Security.SecurityException
                    End Try
                Next
            End Using
        Catch ex As UnauthorizedAccessException
        Catch ex As IOException
        Catch ex As Security.SecurityException
        End Try
        Return records.AsReadOnly()
    End Function

    Public Sub Write(productId As String, record As FileEngineInstallRecord) Implements ISiblingRecordStore.Write
        If record Is Nothing Then Throw New ArgumentNullException(NameOf(record))
        If Not IsValidProductId(productId) Then Throw New ArgumentException("Invalid product id.", NameOf(productId))
        Using key As RegistryKey = Registry.CurrentUser.CreateSubKey(_recordRoot & "\" & productId)
            key.SetValue("Exe", If(record.Exe, ""), RegistryValueKind.String)
            key.SetValue("Channel", If(record.Channel, ""), RegistryValueKind.String)
            key.SetValue("Version", If(record.Version, ""), RegistryValueKind.String)
            key.SetValue("ManifestVersion", If(record.ManifestVersion, ""), RegistryValueKind.String)
        End Using
    End Sub

    Private Shared Function ReadRecord(key As RegistryKey, productId As String) As FileEngineInstallRecord
        Return New FileEngineInstallRecord With {
            .ProductId = productId,
            .Exe = If(TryCast(key.GetValue("Exe"), String), ""),
            .Channel = If(TryCast(key.GetValue("Channel"), String), ""),
            .Version = If(TryCast(key.GetValue("Version"), String), ""),
            .ManifestVersion = If(TryCast(key.GetValue("ManifestVersion"), String), "")
        }
    End Function

End Class

''' <summary>
''' What a first-start write did.
''' </summary>
Public Enum SiblingRecordOutcome
    ''' <summary>No usable record existed; this copy wrote one.</summary>
    Written = 0
    ''' <summary>The record already named this copy; its values were brought up to date.</summary>
    Refreshed = 1
    ''' <summary>The record is current, or names another live copy.</summary>
    Kept = 2
    ''' <summary>A packaged build without an execution alias writes nothing (rule 1).</summary>
    SkippedPackaged = 3
    ''' <summary>A carried copy writes nothing (rule 7).</summary>
    SkippedCarried = 4
    ''' <summary>The input was unusable or the registry refused; the program carries on without a record.</summary>
    Failed = 5
End Enum

''' <summary>
''' The running copy, as the program knows itself.
''' </summary>
Public NotInheritable Class SiblingSelf
    ''' <summary>The program's frozen install identity name.</summary>
    Public Property ProductId As String = ""
    ''' <summary>Absolute path of the running executable.</summary>
    Public Property ExePath As String = ""
    Public Property Version As String = ""
    ''' <summary>The cliVersion of the program's commands manifest.</summary>
    Public Property ManifestVersion As String = ""
    Public Property IsPackaged As Boolean
    ''' <summary>Absolute path of the execution alias of a packaged build; empty when it has none.</summary>
    Public Property AliasPath As String = ""
    ''' <summary>Channel of an unpackaged build. Empty derives "winget" or "copy" from the path.</summary>
    Public Property Channel As String = ""
End Class

''' <summary>
''' The first-start writer of SIBLING-INVOCATION 0.7 rules 1 and 7.
''' </summary>
Public NotInheritable Class SiblingRecordWriter

    Private Const AppModelErrorNoPackage As Integer = 15700
    Private Const WingetPackagesSegment As String = "\Microsoft\WinGet\Packages\"

    <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, ExactSpelling:=True)>
    Private Shared Function GetCurrentPackageFullName(ByRef packageFullNameLength As Integer, packageFullName As Char()) As Integer
    End Function

    Private Sub New()
    End Sub

    ''' <summary>True when the process runs with package identity (MSIX).</summary>
    Public Shared Function IsPackagedProcess() As Boolean
        Try
            Dim length As Integer = 0
            Return GetCurrentPackageFullName(length, Nothing) <> AppModelErrorNoPackage
        Catch ex As EntryPointNotFoundException
            Return False
        Catch ex As DllNotFoundException
            Return False
        End Try
    End Function

    ''' <summary>
    ''' Writes the record of the running copy when the contract lets it. A live record of another copy is
    ''' never taken; a record naming this copy keeps its channel and only has its versions refreshed.
    ''' </summary>
    Public Shared Function EnsureOwnRecord(
        self As SiblingSelf,
        Optional store As ISiblingRecordStore = Nothing,
        Optional environment As IFileEngineDiscoveryEnvironment = Nothing) As SiblingRecordOutcome

        If self Is Nothing Then Throw New ArgumentNullException(NameOf(self))
        Dim records As ISiblingRecordStore = If(store, New WindowsSiblingRecordStore())
        Dim env As IFileEngineDiscoveryEnvironment = If(environment, New DefaultFileEngineDiscoveryEnvironment())

        If Not WindowsSiblingRecordStore.IsValidProductId(self.ProductId) Then Return SiblingRecordOutcome.Failed
        If String.IsNullOrWhiteSpace(self.Version) OrElse String.IsNullOrWhiteSpace(self.ManifestVersion) Then
            Return SiblingRecordOutcome.Failed
        End If
        Dim running As String = FileEnginePaths.NormalizePath(self.ExePath)
        If running.Length = 0 Then Return SiblingRecordOutcome.Failed

        ' Rule 7 comes before the channel: a carried copy writes nothing whatever carried it.
        If IsCarried(env, running) Then Return SiblingRecordOutcome.SkippedCarried

        Dim ownExe As String = running
        Dim channel As String = If(self.Channel, "").Trim()
        If self.IsPackaged Then
            ownExe = FileEnginePaths.NormalizePath(self.AliasPath)
            If ownExe.Length = 0 OrElse Not env.FileExists(ownExe) Then Return SiblingRecordOutcome.SkippedPackaged
            channel = "msix"
        ElseIf channel.Length = 0 Then
            channel = If(running.IndexOf(WingetPackagesSegment, StringComparison.OrdinalIgnoreCase) >= 0, "winget", "copy")
        End If

        Try
            Dim existing As FileEngineInstallRecord = records.Read(self.ProductId)
            Dim recorded As String = If(existing Is Nothing, "", FileEnginePaths.NormalizePath(existing.Exe))

            If recorded.Length > 0 AndAlso String.Equals(recorded, ownExe, StringComparison.OrdinalIgnoreCase) Then
                If Not String.IsNullOrWhiteSpace(existing.Channel) Then
                    If String.Equals(existing.Version, self.Version, StringComparison.Ordinal) AndAlso
                       String.Equals(existing.ManifestVersion, self.ManifestVersion, StringComparison.Ordinal) Then
                        Return SiblingRecordOutcome.Kept
                    End If
                    channel = existing.Channel
                End If
                records.Write(self.ProductId, NewRecord(self, ownExe, channel))
                Return SiblingRecordOutcome.Refreshed
            End If

            If recorded.Length > 0 AndAlso env.FileExists(recorded) AndAlso Not IsCarried(env, recorded) Then
                Return SiblingRecordOutcome.Kept
            End If

            records.Write(self.ProductId, NewRecord(self, ownExe, channel))
            Return SiblingRecordOutcome.Written
        Catch ex As UnauthorizedAccessException
            Return SiblingRecordOutcome.Failed
        Catch ex As IOException
            Return SiblingRecordOutcome.Failed
        Catch ex As Security.SecurityException
            Return SiblingRecordOutcome.Failed
        End Try
    End Function

    Private Shared Function NewRecord(self As SiblingSelf, exe As String, channel As String) As FileEngineInstallRecord
        Return New FileEngineInstallRecord With {
            .ProductId = self.ProductId,
            .Exe = exe,
            .Channel = channel,
            .Version = self.Version,
            .ManifestVersion = self.ManifestVersion
        }
    End Function

    ''' <summary>Rule 7 marker beside the path as named or beside what it resolves to.</summary>
    Public Shared Function IsCarried(env As IFileEngineDiscoveryEnvironment, exePath As String) As Boolean
        If String.IsNullOrWhiteSpace(exePath) Then Return False
        Dim effectiveEnv As IFileEngineDiscoveryEnvironment = If(env, New DefaultFileEngineDiscoveryEnvironment())
        If HasMarker(effectiveEnv, exePath) Then Return True
        Return HasMarker(effectiveEnv, effectiveEnv.ResolveFinalPath(exePath))
    End Function

    ''' <summary>Rule 7 marker check using the default read-only Windows environment.</summary>
    Public Shared Function IsCarried(exePath As String) As Boolean
        Return IsCarried(New DefaultFileEngineDiscoveryEnvironment(), exePath)
    End Function

    Private Shared Function HasMarker(env As IFileEngineDiscoveryEnvironment, exePath As String) As Boolean
        Dim marker As String = FileEnginePaths.GetCarriedMarkerPath(exePath)
        Return marker.Length > 0 AndAlso env.FileExists(marker)
    End Function

End Class

''' <summary>Which place of rule 2 (or host extra source) named a copy.</summary>
Public Enum SiblingSourceKind
    None = 0
    Pinned = 1
    InstallRecord = 2
    RegisteredApplication = 3
    PathOrWingetLink = 4
    RunningProcess = 5
    AppPaths = 6
    StorePackage = 7
    UninstallEntry = 8
    ExtraFolder = 9
End Enum

''' <summary>One candidate executable supplied by a host's extra discovery source.</summary>
Public NotInheritable Class SiblingCandidate
    Public Property ExePath As String = ""
    Public Property Source As SiblingSourceKind = SiblingSourceKind.ExtraFolder
    ''' <summary>False for a copy other programs cannot call (for example a Store package without an execution alias).</summary>
    Public Property Callable As Boolean = True
End Class

''' <summary>One usable copy found by SiblingFinder.FindAll, in discovery order.</summary>
Public NotInheritable Class SiblingCopy
    Public Property ExePath As String = ""
    Public Property Source As SiblingSourceKind
    ''' <summary>False for a copy other programs cannot call (listed, never selected or probed).</summary>
    Public Property Callable As Boolean = True
    ''' <summary>Empty when the copy was not probed or did not answer commands --json.</summary>
    Public Property CliVersion As String = ""
    ''' <summary>Raw output returned by the manifest probe when a probe ran for this copy.</summary>
    Public Property ProbeOutput As FileEngineProbeOutput
End Class

''' <summary>The program to find.</summary>
Public NotInheritable Class SiblingQuery
    Public Property ProductId As String = ""
    ''' <summary>Additional frozen install identity names checked after ProductId (deduplicated case-insensitively).</summary>
    Public Property ProductIds As IReadOnlyList(Of String)
    ''' <summary>File name of the executable, such as "filedo.exe".</summary>
    Public Property ExeName As String = ""
    ''' <summary>The path the person gave or pinned; empty when none.</summary>
    Public Property PinnedPath As String = ""
    ''' <summary>Host extra candidates checked after RegisteredApplication and before PathOrWingetLink (for example RunningProcess).</summary>
    Public Property BeforePathCandidates As IReadOnlyList(Of SiblingCandidate)
    ''' <summary>Host extra candidates checked after PathOrWingetLink (for example AppPaths, StorePackage, UninstallEntry, ExtraFolder).</summary>
    Public Property AfterPathCandidates As IReadOnlyList(Of SiblingCandidate)
    ''' <summary>Maximum number of usable distinct copies returned; 0 or negative means unlimited.</summary>
    Public Property MaxCopies As Integer = 0
    ''' <summary>When False, skips probing and selects the first callable copy in discovery order.</summary>
    Public Property ProbeCopies As Boolean = True
    ''' <summary>
    ''' Optional host manifest probe replacing environment.ProbeManifest for this query.
    ''' The host probe owns its own cache (for example per language or persisted settings) and its output is returned on SiblingCopy.ProbeOutput.
    ''' </summary>
    Public Property ManifestProbe As Func(Of String, Integer, FileEngineProbeOutput)
    Public Property ProbeTimeoutMs As Integer = 5000
End Class

''' <summary>The outcome of one search. An empty ExePath means "not installed".</summary>
Public NotInheritable Class SiblingFindResult
    Public Property ExePath As String = ""
    ''' <summary>Empty when the chosen copy did not answer commands --json.</summary>
    Public Property CliVersion As String = ""
    Public Property Source As SiblingSourceKind
    ''' <summary>The person's pin cannot be used; the host says so.</summary>
    Public Property StalePin As Boolean

    Public ReadOnly Property Found As Boolean
        Get
            Return Not String.IsNullOrEmpty(ExePath)
        End Get
    End Property
End Class

''' <summary>Every usable distinct copy found plus the selected winner (same choice rule as Find).</summary>
Public NotInheritable Class SiblingFindAllResult
    Public Property Copies As IReadOnlyList(Of SiblingCopy) = New List(Of SiblingCopy)().AsReadOnly()
    Public Property Selected As SiblingCopy
    ''' <summary>The person's pin cannot be used; the host applies its pin policy.</summary>
    Public Property StalePin As Boolean

    Public ReadOnly Property Found As Boolean
        Get
            Return Selected IsNot Nothing
        End Get
    End Property
End Class

''' <summary>
''' The read-only finder of SIBLING-INVOCATION 0.7 rules 1, 2, 4, 5 and 7 for any portfolio program.
''' Keep one instance: it remembers each copy's answer by path and file time when using the environment probe.
''' </summary>
Public NotInheritable Class SiblingFinder

    Private ReadOnly _env As IFileEngineDiscoveryEnvironment
    Private ReadOnly _records As ISiblingRecordStore
    Private ReadOnly _gate As New Object()
    Private ReadOnly _answers As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)

    Private NotInheritable Class Candidate
        Public Property ExePath As String = ""
        Public Property Source As SiblingSourceKind
        Public Property Callable As Boolean = True
    End Class

    Public Sub New(
        Optional environment As IFileEngineDiscoveryEnvironment = Nothing,
        Optional records As ISiblingRecordStore = Nothing)
        _env = If(environment, New DefaultFileEngineDiscoveryEnvironment())
        _records = If(records, New WindowsSiblingRecordStore())
    End Sub

    ''' <summary>
    ''' A usable pin wins. Otherwise the highest answering cliVersion wins and the earlier source breaks a tie.
    ''' When no copy answers, the first one present is returned: a silent program is not an absent one (rule 3).
    ''' </summary>
    Public Function Find(query As SiblingQuery) As SiblingFindResult
        Dim all As SiblingFindAllResult = FindCore(query, collectAllWhenPinned:=False)
        Dim result As New SiblingFindResult With {.StalePin = all.StalePin}
        If all.Selected IsNot Nothing Then
            result.ExePath = all.Selected.ExePath
            result.CliVersion = all.Selected.CliVersion
            result.Source = all.Selected.Source
        End If
        Return result
    End Function

    ''' <summary>
    ''' Returns every usable distinct copy found in discovery order (including extra host sources and non-callable
    ''' copies) plus the winning callable copy using the same rule-2 selection as Find.
    ''' </summary>
    Public Function FindAll(query As SiblingQuery) As SiblingFindAllResult
        Return FindCore(query, collectAllWhenPinned:=True)
    End Function

    Private Function FindCore(query As SiblingQuery, collectAllWhenPinned As Boolean) As SiblingFindAllResult
        If query Is Nothing Then Throw New ArgumentNullException(NameOf(query))
        Dim timeoutMs As Integer = If(query.ProbeTimeoutMs > 0, query.ProbeTimeoutMs, 5000)
        Dim maxCopies As Integer = If(query.MaxCopies > 0, query.MaxCopies, 0)
        Dim copies As New List(Of SiblingCopy)()
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim stalePin As Boolean = False
        Dim pinnedSelected As SiblingCopy = Nothing

        If Not String.IsNullOrWhiteSpace(query.PinnedPath) Then
            Dim pinned As String = FileEnginePaths.NormalizePath(query.PinnedPath)
            If IsUsable(pinned) Then
                Dim pinnedCopy As New SiblingCopy With {
                    .ExePath = pinned,
                    .Source = SiblingSourceKind.Pinned,
                    .Callable = True
                }
                If query.ProbeCopies Then ProbeCopy(pinnedCopy, query, timeoutMs)
                If Not collectAllWhenPinned Then
                    Return New SiblingFindAllResult With {
                        .Copies = New List(Of SiblingCopy) From {pinnedCopy}.AsReadOnly(),
                        .Selected = pinnedCopy,
                        .StalePin = False
                    }
                End If
                seen.Add(DedupeKey(pinned))
                copies.Add(pinnedCopy)
                pinnedSelected = pinnedCopy
            Else
                stalePin = True
            End If
        End If

        If maxCopies = 0 OrElse copies.Count < maxCopies Then
            For Each item As Candidate In Collect(query)
                If maxCopies > 0 AndAlso copies.Count >= maxCopies Then Exit For
                If Not IsUsable(item.ExePath) Then Continue For
                If Not seen.Add(DedupeKey(item.ExePath)) Then Continue For
                copies.Add(New SiblingCopy With {
                    .ExePath = item.ExePath,
                    .Source = item.Source,
                    .Callable = item.Callable
                })
            Next
        End If

        Dim selected As SiblingCopy = pinnedSelected
        If selected Is Nothing Then
            Dim best As FileEngineVersion = Nothing
            For Each copy As SiblingCopy In copies
                If Not copy.Callable Then Continue For
                If Not query.ProbeCopies Then
                    selected = copy
                    Exit For
                End If
                ProbeCopy(copy, query, timeoutMs)
                Dim version As FileEngineVersion = Nothing
                Dim answers As Boolean = FileEngineVersion.TryParse(copy.CliVersion, version)
                If selected Is Nothing OrElse (answers AndAlso (best Is Nothing OrElse version > best)) Then
                    ' The named path is started, not the resolved one: an execution alias resolves into its package.
                    selected = copy
                    best = version
                End If
            Next
        End If

        Return New SiblingFindAllResult With {
            .Copies = copies.AsReadOnly(),
            .Selected = selected,
            .StalePin = stalePin
        }
    End Function

    Private Function Collect(query As SiblingQuery) As List(Of Candidate)
        Dim items As New List(Of Candidate)()
        Dim seenProductIds As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        AddRecordCandidate(items, seenProductIds, query.ProductId)
        If query.ProductIds IsNot Nothing Then
            For Each id As String In query.ProductIds
                AddRecordCandidate(items, seenProductIds, id)
            Next
        End If

        Dim exeName As String = If(query.ExeName, "").Trim()
        Dim hasValidExeName As Boolean = exeName.Length > 0 AndAlso exeName.IndexOfAny(New Char() {"\"c, "/"c, ":"c}) < 0

        If hasValidExeName Then
            Dim command As String = _env.ReadRegisteredApplicationCommand(exeName)
            Add(items, FileEnginePaths.ExtractExecutableFromShellCommand(command), SiblingSourceKind.RegisteredApplication, callable:=True)
        End If

        AddExtraCandidates(items, query.BeforePathCandidates)

        If hasValidExeName Then
            Dim directories As IReadOnlyList(Of String) = _env.GetPathDirectories()
            If directories IsNot Nothing Then
                For Each directory As String In directories
                    Dim normalized As String = FileEnginePaths.NormalizePath(directory)
                    If normalized.Length > 0 Then Add(items, Path.Combine(normalized, exeName), SiblingSourceKind.PathOrWingetLink, callable:=True)
                Next
            End If
        End If

        AddExtraCandidates(items, query.AfterPathCandidates)
        Return items
    End Function

    Private Sub AddRecordCandidate(items As List(Of Candidate), seenProductIds As HashSet(Of String), rawProductId As String)
        Dim productId As String = If(rawProductId, "").Trim()
        If productId.Length = 0 OrElse Not seenProductIds.Add(productId) Then Return
        Dim record As FileEngineInstallRecord = _records.Read(productId)
        If record IsNot Nothing Then Add(items, record.Exe, SiblingSourceKind.InstallRecord, callable:=True)
    End Sub

    Private Shared Sub AddExtraCandidates(items As List(Of Candidate), extras As IReadOnlyList(Of SiblingCandidate))
        If extras Is Nothing Then Return
        For Each extra As SiblingCandidate In extras
            If extra Is Nothing Then Continue For
            Add(items, extra.ExePath, extra.Source, extra.Callable)
        Next
    End Sub

    Private Shared Sub Add(items As List(Of Candidate), rawPath As String, source As SiblingSourceKind, callable As Boolean)
        Dim normalized As String = FileEnginePaths.NormalizePath(rawPath)
        If normalized.Length > 0 Then
            items.Add(New Candidate With {.ExePath = normalized, .Source = source, .Callable = callable})
        End If
    End Sub

    Private Function DedupeKey(exePath As String) As String
        Dim resolved As String = FileEnginePaths.NormalizePath(_env.ResolveFinalPath(exePath))
        Return If(resolved.Length > 0, resolved, exePath)
    End Function

    Private Function IsUsable(exePath As String) As Boolean
        Return exePath.Length > 0 AndAlso _env.FileExists(exePath) AndAlso Not SiblingRecordWriter.IsCarried(_env, exePath)
    End Function

    Private Sub ProbeCopy(copy As SiblingCopy, query As SiblingQuery, timeoutMs As Integer)
        If query.ManifestProbe IsNot Nothing Then
            Dim output As FileEngineProbeOutput = query.ManifestProbe(copy.ExePath, timeoutMs)
            copy.ProbeOutput = output
            copy.CliVersion = ExtractCliVersion(output)
            Return
        End If
        Dim probeOutput As FileEngineProbeOutput = Nothing
        copy.CliVersion = AskCliVersion(copy.ExePath, timeoutMs, probeOutput)
        copy.ProbeOutput = probeOutput
    End Sub

    Private Function AskCliVersion(exePath As String, timeoutMs As Integer, ByRef output As FileEngineProbeOutput) As String
        output = Nothing
        Dim key As String = exePath & "|" & _env.GetLastWriteTimeUtc(exePath).Ticks.ToString(CultureInfo.InvariantCulture)
        SyncLock _gate
            Dim cached As String = ""
            If _answers.TryGetValue(key, cached) Then Return cached
        End SyncLock

        Dim rawOutput As FileEngineProbeOutput = _env.ProbeManifest(exePath, timeoutMs)
        output = rawOutput
        ' A start failure or a timeout may pass; only an answer of a started copy is remembered.
        If rawOutput Is Nothing OrElse Not rawOutput.Started Then Return ""

        Dim cliVersion As String = ExtractCliVersion(rawOutput)
        SyncLock _gate
            _answers(key) = cliVersion
        End SyncLock
        Return cliVersion
    End Function

    Private Shared Function ExtractCliVersion(output As FileEngineProbeOutput) As String
        If output Is Nothing OrElse Not output.Started OrElse output.ExitCode <> 0 Then Return ""
        Dim root As Dictionary(Of String, Object) = Nothing
        Dim json As String = FileEngineJson.ExtractLastJsonObject(output.StandardOutput)
        If json.Length > 0 AndAlso FileEngineJson.TryDeserializeDictionary(json, root) Then
            Return FileEngineJson.GetString(root, "cliVersion").Trim()
        End If
        Return ""
    End Function

End Class
