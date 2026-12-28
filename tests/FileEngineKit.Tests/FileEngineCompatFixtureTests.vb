Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Text
Imports Sza.FileEngineKit
Imports Xunit

''' <summary>
''' Shared-library backward compatibility fixture reader tests (rules/SHARED_LIBRARIES.md section 5):
''' proves the current Sza.FileEngineKit reads committed capability manifests, cache entries,
''' install records, package metadata, and Tier A / Tier B NDJSON frames written by earlier releases
''' (0.1.0, 0.1.1, and 26.1227.755) unchanged across net48, net8.0-windows, and net10.0-windows.
''' </summary>
Public NotInheritable Class FileEngineCompatFixtureTests

    Private Shared Function FixturesRoot() As String
        Return Path.Combine(AppContext.BaseDirectory, "TestData", "compat-fixtures")
    End Function

    Private Shared Function ReadFixture(releaseFolder As String, fileName As String) As String
        Dim fullPath As String = Path.Combine(FixturesRoot(), releaseFolder, fileName)
        Assert.True(File.Exists(fullPath), "Missing committed compat fixture: " & fullPath)
        Return File.ReadAllText(fullPath, Encoding.UTF8)
    End Function

    Private NotInheritable Class CompatFakeEnvironment
        Implements IFileEngineDiscoveryEnvironment

        Public ReadOnly Disk As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Public ReadOnly Records As New List(Of FileEngineInstallRecord)()
        Public ReadOnly Manifests As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)

        Public Function GetEnvironmentVariable(name As String) As String Implements IFileEngineDiscoveryEnvironment.GetEnvironmentVariable
            Return ""
        End Function

        Public Function FileExists(path As String) As Boolean Implements IFileEngineDiscoveryEnvironment.FileExists
            Return Disk.Contains(path)
        End Function

        Public Function GetLastWriteTimeUtc(path As String) As DateTime Implements IFileEngineDiscoveryEnvironment.GetLastWriteTimeUtc
            Return New DateTime(2026, 12, 26, 4, 0, 0, DateTimeKind.Utc)
        End Function

        Public Function ResolveFinalPath(path As String) As String Implements IFileEngineDiscoveryEnvironment.ResolveFinalPath
            Return path
        End Function

        Public Function ReadInstallRecords() As IReadOnlyList(Of FileEngineInstallRecord) Implements IFileEngineDiscoveryEnvironment.ReadInstallRecords
            Return Records.AsReadOnly()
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
            Dim json As String = ""
            If Not Manifests.TryGetValue(exePath, json) Then
                Return New FileEngineProbeOutput With {.Started = True, .ExitCode = 1}
            End If
            Return New FileEngineProbeOutput With {.Started = True, .ExitCode = 0, .StandardOutput = json}
        End Function
    End Class

    Private NotInheritable Class CompatFakeStore
        Implements ISiblingRecordStore

        Public Property Record As FileEngineInstallRecord
        Public Property Writes As Integer

        Public Function Read(productId As String) As FileEngineInstallRecord Implements ISiblingRecordStore.Read
            If Record IsNot Nothing AndAlso String.Equals(Record.ProductId, productId, StringComparison.OrdinalIgnoreCase) Then
                Return Record
            End If
            Return Nothing
        End Function

        Public Sub Write(productId As String, record As FileEngineInstallRecord) Implements ISiblingRecordStore.Write
            Me.Record = record
            Writes += 1
        End Sub
    End Class

    <Fact>
    Public Sub Release010And011ManifestFixturesParseUnchanged()
        Dim m010 As FileEngineManifest = Nothing
        Dim err010 As String = ""
        Dim stamp As New DateTime(2026, 12, 26, 4, 0, 0, DateTimeKind.Utc)

        Assert.True(FileEngineManifest.TryParse(ReadFixture("0.1.0", "manifest-commands.json"), "C:\Tools\FileDO\filedo.exe", stamp, m010, err010))
        Assert.Equal("", err010)
        Assert.Equal("1.2", m010.CliVersionText)
        Assert.Equal(2, m010.Families.Count)
        Assert.True(m010.HasOperation("copy"))
        Assert.True(m010.HasOperation("cp"))
        Assert.True(m010.HasOperation("query system"))
        Assert.True(m010.SupportsNoHist("copy"))
        Assert.False(m010.HasOperation("open-window"))
        Assert.False(FileEngineSessionDiscovery.SupportsResidentSession(m010))

        Dim m011 As FileEngineManifest = Nothing
        Dim err011 As String = ""
        Assert.True(FileEngineManifest.TryParse(ReadFixture("0.1.1", "manifest-commands.json"), "C:\Tools\FileDO\filedo.exe", stamp, m011, err011))
        Assert.Equal("", err011)
        Assert.Equal("1.2.1", m011.CliVersionText)
        Assert.True(m011.CliVersion > m010.CliVersion)
        Assert.True(m011.HasOperation("holders"))
        Assert.True(m011.HasOperation("undo"))
        Assert.True(m011.HasOperation("vd list"))
        Dim argv As IReadOnlyList(Of String) = Nothing
        Assert.True(FileEngineSessionDiscovery.TryDiscoverSessionCommand(m011, argv))
        Assert.Equal(New String() {"engine", "serve"}, argv)
    End Sub

    <Fact>
    Public Sub ManifestCacheEntryFixturesFrom010And261227755HitCacheWithoutReprobing()
        For Each entrySpec In New Tuple(Of String, String)() {
            Tuple.Create("0.1.0", "manifest-cache-entry.json"),
            Tuple.Create("26.1227.755", "manifest-cache-entry.json")
        }
            Dim root As Dictionary(Of String, Object) = Nothing
            Assert.True(FileEngineJson.TryDeserializeDictionary(ReadFixture(entrySpec.Item1, entrySpec.Item2), root))

            Dim exePath As String = FileEngineJson.GetString(root, "exePath")
            Dim cliVersion As String = FileEngineJson.GetString(root, "cliVersion")
            Dim manifestDict As Dictionary(Of String, Object) = FileEngineJson.GetObject(root, "manifest")
            Assert.NotNull(manifestDict)
            Dim manifestJson As String = FileEngineJson.Serialize(manifestDict)

            Dim stampUtc As DateTime
            Dim ticks As Long
            If FileEngineJson.TryGetInt64(root, "lastWriteTimeUtcTicks", ticks) Then
                stampUtc = New DateTime(ticks, DateTimeKind.Utc)
            Else
                Dim iso As String = FileEngineJson.GetString(root, "lastWriteTimeUtc")
                stampUtc = DateTime.Parse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal Or DateTimeStyles.AssumeUniversal)
            End If

            Dim parsed As FileEngineManifest = Nothing
            Dim parseErr As String = ""
            Assert.True(FileEngineManifest.TryParse(manifestJson, exePath, stampUtc, parsed, parseErr))

            Dim cache As New FileEngineManifestCache()
            cache.Put(parsed)
            Dim probes As Integer = 0
            Dim fetched As FileEngineManifest = Nothing
            Dim failure As FileEngineFallbackKind
            Dim token As String = ""
            Dim hit As Boolean = cache.TryGetOrProbe(
                exePath.ToLowerInvariant(),
                stampUtc,
                cliVersion,
                Function(path)
                    probes += 1
                    Return New FileEngineProbeOutput With {.Started = True, .ExitCode = 1}
                End Function,
                fetched,
                failure,
                token)
            Assert.True(hit, "Cache fixture for " & entrySpec.Item1 & " must hit cache without probing.")
            Assert.Equal(0, probes)
            Assert.Equal(cliVersion, fetched.CliVersionText)
        Next
    End Sub

    <Fact>
    Public Sub InstallRecordFixturesFrom010And261227755ResolveUnchanged()
        Dim rec010Root As Dictionary(Of String, Object) = Nothing
        Assert.True(FileEngineJson.TryDeserializeDictionary(ReadFixture("0.1.0", "install-record.json"), rec010Root))
        Dim rec010Arr As Object() = FileEngineJson.GetArray(rec010Root, "records")
        Assert.Single(rec010Arr)
        Dim rec010Dict As Dictionary(Of String, Object) = DirectCast(rec010Arr(0), Dictionary(Of String, Object))
        Dim rec010 As New FileEngineInstallRecord With {
            .ProductId = FileEngineJson.GetString(rec010Dict, "ProductId"),
            .Exe = FileEngineJson.GetString(rec010Dict, "Exe"),
            .Channel = FileEngineJson.GetString(rec010Dict, "Channel"),
            .Version = FileEngineJson.GetString(rec010Dict, "Version"),
            .ManifestVersion = FileEngineJson.GetString(rec010Dict, "ManifestVersion")
        }

        Dim env010 As New CompatFakeEnvironment()
        env010.Disk.Add(rec010.Exe)
        env010.Records.Add(rec010)
        env010.Manifests(rec010.Exe) = ReadFixture("0.1.0", "manifest-commands.json")

        Dim discovery As New FileEngineDiscovery(env010)
        Dim discResult As FileEngineDiscoveryResult = discovery.Resolve(New FileEngineDiscoveryOptions With {.RequiredOperation = "copy"})
        Assert.True(discResult.Resolved)
        Assert.Equal(FileEngineSourceKind.SharedInstalled, discResult.Source)
        Assert.Equal(rec010.Exe, discResult.ExePath)

        Dim rec755Root As Dictionary(Of String, Object) = Nothing
        Assert.True(FileEngineJson.TryDeserializeDictionary(ReadFixture("26.1227.755", "install-record-v06.json"), rec755Root))
        Dim rec755Arr As Object() = FileEngineJson.GetArray(rec755Root, "records")
        Assert.Equal(3, rec755Arr.Length)
        For Each item As Object In rec755Arr
            Dim d As Dictionary(Of String, Object) = DirectCast(item, Dictionary(Of String, Object))
            Dim record As New FileEngineInstallRecord With {
                .ProductId = FileEngineJson.GetString(d, "ProductId"),
                .Exe = FileEngineJson.GetString(d, "Exe"),
                .Channel = FileEngineJson.GetString(d, "Channel"),
                .Version = FileEngineJson.GetString(d, "Version"),
                .ManifestVersion = FileEngineJson.GetString(d, "ManifestVersion")
            }
            Dim env As New CompatFakeEnvironment()
            env.Disk.Add(record.Exe)
            env.Manifests(record.Exe) = "{""cliVersion"":""" & record.ManifestVersion & """}"
            Dim store As New CompatFakeStore With {.Record = record}
            Dim found As SiblingFindResult = New SiblingFinder(env, store).Find(
                New SiblingQuery With {.ProductId = record.ProductId, .ExeName = "example.exe"})
            Assert.Equal(record.Exe, found.ExePath)
            Assert.Equal(SiblingSourceKind.InstallRecord, found.Source)
            Assert.Equal(0, store.Writes)
        Next
    End Sub

    <Fact>
    Public Sub TierAEventFixturesFrom010And011ReadUnchangedThroughTailer()
        Dim path010 As String = Path.Combine(FixturesRoot(), "0.1.0", "tier-a-events.jsonl")
        Dim tailer010 As New FileEngineEventTailer(path010)
        Dim events010 As IReadOnlyList(Of FileEngineEvent) = tailer010.Poll()
        Assert.False(tailer010.Refused)
        Assert.Equal(6, events010.Count)
        Assert.Equal(FileEngineEventKind.Run, events010(0).Kind)
        Assert.Equal("r-010", events010(0).RunId)
        Assert.Equal(FileEngineEventKind.[Step], events010(1).Kind)
        Assert.Equal(FileEngineEventKind.Progress, events010(2).Kind)
        Assert.False(events010(2).IsIndeterminate)
        Assert.Equal(FileEngineEventKind.Note, events010(3).Kind)
        Assert.Equal(FileEngineEventKind.Unknown, events010(4).Kind)
        Assert.Equal(FileEngineEventKind.Result, events010(5).Kind)
        Assert.Equal(FileEngineVerdict.Done, events010(5).Verdict)

        Dim path011 As String = Path.Combine(FixturesRoot(), "0.1.1", "tier-a-events.jsonl")
        Dim tailer011 As New FileEngineEventTailer(path011)
        Dim events011 As IReadOnlyList(Of FileEngineEvent) = tailer011.Poll()
        Assert.False(tailer011.Refused)
        Assert.Equal(4, events011.Count)
        Assert.True(events011(1).IsIndeterminate)
        Assert.Equal(FileEngineEventKind.Finding, events011(2).Kind)
        Assert.Equal("file-in-use", events011(2).Reason)
        Assert.Equal(FileEngineVerdict.Stopped, events011(3).Verdict)
        Assert.Single(events011(3).FilesLeft)
    End Sub

    <Fact>
    Public Sub TierBNdjsonFixturesFrom010011And261227755ReadAcrossChunkedUtf8()
        Dim cases As Tuple(Of String, Integer)() = New Tuple(Of String, Integer)() {
            Tuple.Create("0.1.0", 2),
            Tuple.Create("0.1.1", 3),
            Tuple.Create("26.1227.755", 2)
        }

        For Each item As Tuple(Of String, Integer) In cases
            Dim rawBytes As Byte() = Encoding.UTF8.GetBytes(ReadFixture(item.Item1, "tier-b-frames.jsonl"))
            Dim buffer As New FileEngineNdjsonLineBuffer()
            Dim lines As New List(Of String)()
            ' Feed 3 bytes at a time to exercise split multi-byte UTF-8 and partial NDJSON frames.
            For offset As Integer = 0 To rawBytes.Length - 1 Step 3
                Dim count As Integer = Math.Min(3, rawBytes.Length - offset)
                buffer.Append(rawBytes, offset, count)
                Dim line As String = ""
                While buffer.TryDequeueLine(line)
                    lines.Add(line)
                End While
            Next

            Assert.False(buffer.Overflowed)
            Assert.False(buffer.HasPendingBytes)
            Assert.Equal(item.Item2, lines.Count)

            Dim results As New List(Of FileEngineTierBFrameParseResult)()
            For Each line As String In lines
                Dim parsed As FileEngineTierBFrameParseResult = FileEngineTierBProtocol.ParseResponseLine(line)
                Assert.True(parsed.Succeeded, "Failed to parse Tier B fixture line for " & item.Item1 & ": " & parsed.DiagnosticToken)
                results.Add(parsed)
            Next

            Select Case item.Item1
                Case "0.1.0"
                    Assert.Equal(FileEngineTierBFrameKind.[Event], results(0).Frame.Kind)
                    Assert.Equal(FileEngineTierBFrameKind.Result, results(1).Frame.Kind)
                    Assert.Equal(FileEngineVerdict.Done, results(1).Frame.Verdict)
                    Dim pathVal As Object = Nothing
                    Assert.True(results(1).Frame.Data.TryGetValue("path", pathVal))
                    Assert.Equal("C:\Work\файл.txt", TryCast(pathVal, String))
                Case "0.1.1"
                    Assert.Equal(FileEngineTierBFrameKind.[Event], results(0).Frame.Kind)
                    Assert.Equal(FileEngineTierBFrameKind.Unknown, results(1).Frame.Kind)
                    Assert.Equal(FileEngineTierBFrameKind.Result, results(2).Frame.Kind)
                    Assert.Equal(FileEngineVerdict.Stopped, results(2).Frame.Verdict)
                    Assert.Equal(16, results(2).Frame.ExitCode)
                Case "26.1227.755"
                    Assert.Equal(FileEngineTierBFrameKind.[Event], results(0).Frame.Kind)
                    Assert.Equal("file-in-use", results(0).Frame.EventPayload.Reason)
                    Assert.Equal(FileEngineTierBFrameKind.Result, results(1).Frame.Kind)
                    Assert.Equal(FileEngineVerdict.NotProven, results(1).Frame.Verdict)
                    Assert.Equal(2, results(1).Frame.ExitCode)
                    Assert.Equal("file-in-use", results(1).Frame.Reason)
            End Select
        Next
    End Sub

    <Fact>
    Public Sub LibraryManifestFixtureFrom261227755MatchesExpectedContractShape()
        Dim root As Dictionary(Of String, Object) = Nothing
        Assert.True(FileEngineJson.TryDeserializeDictionary(ReadFixture("26.1227.755", "sza-library.json"), root))
        Dim schemaVersion As Integer
        Assert.True(FileEngineJson.TryGetInt32(root, "schemaVersion", schemaVersion))
        Assert.Equal(1, schemaVersion)
        Assert.Equal("Sza.FileEngineKit", FileEngineJson.GetString(root, "libraryId"))
        Assert.Equal("26.1227.0755", FileEngineJson.GetString(root, "version"))

        Dim contracts As Object() = FileEngineJson.GetArray(root, "contracts")
        Assert.Equal(2, contracts.Length)
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        For Each item As Object In contracts
            Dim d As Dictionary(Of String, Object) = DirectCast(item, Dictionary(Of String, Object))
            seen.Add(FileEngineJson.GetString(d, "id") & "=" & FileEngineJson.GetString(d, "version"))
        Next
        Assert.Contains("SIBLING-INVOCATION=0.6", seen)
        Assert.Contains("WINDOWS-FILE-ENGINE=0.1", seen)
    End Sub

End Class
