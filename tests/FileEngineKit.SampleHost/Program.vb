Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Reflection
Imports System.Text
Imports Sza.FileEngineKit

''' <summary>
''' Standalone UI-free sample consumer for Sza.FileEngineKit binary-swap verification
''' (rules/SHARED_LIBRARIES.md section 5, FMSWIN-1389).
''' Exercises only public APIs present in both the baseline (26.1227.755) and current releases.
''' </summary>
Module Program

    Private NotInheritable Class MemoryRecordStore
        Implements ISiblingRecordStore

        Public ReadOnly Records As New Dictionary(Of String, FileEngineInstallRecord)(StringComparer.OrdinalIgnoreCase)

        Public Function Read(productId As String) As FileEngineInstallRecord Implements ISiblingRecordStore.Read
            Dim rec As FileEngineInstallRecord = Nothing
            If Records.TryGetValue(productId, rec) Then Return rec
            Return Nothing
        End Function

        Public Sub Write(productId As String, record As FileEngineInstallRecord) Implements ISiblingRecordStore.Write
            Records(productId) = record
        End Sub
    End Class

    Private NotInheritable Class MemoryDiscoveryEnv
        Implements IFileEngineDiscoveryEnvironment

        Public ReadOnly Disk As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Public ManifestJson As String = ""

        Public Function GetEnvironmentVariable(name As String) As String Implements IFileEngineDiscoveryEnvironment.GetEnvironmentVariable
            Return ""
        End Function

        Public Function FileExists(path As String) As Boolean Implements IFileEngineDiscoveryEnvironment.FileExists
            Return Disk.Contains(path)
        End Function

        Public Function GetLastWriteTimeUtc(path As String) As DateTime Implements IFileEngineDiscoveryEnvironment.GetLastWriteTimeUtc
            Return New DateTime(2026, 12, 27, 7, 55, 0, DateTimeKind.Utc)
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
                .StandardOutput = ManifestJson
            }
        End Function
    End Class

    Private Function NormalizeVersion(raw As String) As String
        If String.IsNullOrWhiteSpace(raw) Then Return ""
        Dim trimmed As String = raw.Trim()
        Dim plusIdx As Integer = trimmed.IndexOf("+"c)
        If plusIdx >= 0 Then trimmed = trimmed.Substring(0, plusIdx)
        Dim parts As String() = trimmed.Split("."c)
        Dim normalized As New List(Of String)(parts.Length)
        For Each p As String In parts
            Dim s As String = p.TrimStart("0"c)
            normalized.Add(If(s.Length > 0, s, "0"))
        Next
        Return String.Join(".", normalized)
    End Function

    Private Sub Require(condition As Boolean, message As String)
        If Not condition Then
            Throw New InvalidOperationException("Sample check failed: " & message)
        End If
    End Sub

    Function Main(args As String()) As Integer
        Try
            Dim expectVersion As String = ""
            Dim i As Integer = 0
            While i < args.Length
                If String.Equals(args(i), "--expect-version", StringComparison.OrdinalIgnoreCase) AndAlso i + 1 < args.Length Then
                    expectVersion = args(i + 1)
                    i += 2
                Else
                    Console.Error.WriteLine("Unknown argument: " & args(i))
                    Return 2
                End If
            End While

            Dim kitAsm As Assembly = GetType(FileEngineManifest).Assembly
            Dim infoAttr As AssemblyInformationalVersionAttribute = kitAsm.GetCustomAttribute(Of AssemblyInformationalVersionAttribute)()
            Dim loadedVersion As String = If(infoAttr IsNot Nothing, infoAttr.InformationalVersion, kitAsm.GetName().Version.ToString())
            Console.WriteLine("Loaded Sza.FileEngineKit: " & loadedVersion & " (" & kitAsm.Location & ")")

            If expectVersion.Length > 0 Then
                Require(
                    String.Equals(NormalizeVersion(loadedVersion), NormalizeVersion(expectVersion), StringComparison.Ordinal),
                    "loaded version '" & loadedVersion & "' does not match expected '" & expectVersion & "'")
            End If

            ' 1. Version parsing and numeric ordering
            Dim v12 As FileEngineVersion = Nothing
            Dim v120 As FileEngineVersion = Nothing
            Dim v110 As FileEngineVersion = Nothing
            Require(FileEngineVersion.TryParse("1.2", v12), "FileEngineVersion.TryParse(1.2)")
            Require(FileEngineVersion.TryParse("1.2.0", v120), "FileEngineVersion.TryParse(1.2.0)")
            Require(FileEngineVersion.TryParse("1.10", v110), "FileEngineVersion.TryParse(1.10)")
            Require(v12 = v120 AndAlso v110 > v12, "version ordering")

            ' 2. Manifest parsing and cache hit without re-probe
            Dim manifestJson As String =
                "{""schemaVersion"":1,""product"":""FileDO"",""cliVersion"":""1.2""," &
                """families"":[{""name"":""target-first"",""operations"":[" &
                "{""name"":""copy"",""aliases"":[""cp""],""options"":[""--json"",""nohist""],""supportsJson"":true}," &
                "{""name"":""engine serve"",""aliases"":[],""options"":[""--json"",""nohist""],""supportsJson"":true}" &
                "]}],""commands"":[{""name"":""commands""},{""name"":""open-window""}]}"
            Dim stamp As New DateTime(2026, 12, 27, 7, 55, 0, DateTimeKind.Utc)
            Dim manifest As FileEngineManifest = Nothing
            Dim err As String = ""
            Require(FileEngineManifest.TryParse(manifestJson, "C:\Tools\filedo.exe", stamp, manifest, err), "manifest parse: " & err)
            Require(manifest.HasOperation("copy") AndAlso manifest.HasOperation("cp") AndAlso manifest.SupportsNoHist("copy"), "manifest operations")
            Require(Not manifest.HasOperation("open-window"), "window command exclusion")
            Require(FileEngineSessionDiscovery.SupportsResidentSession(manifest), "session discovery")

            Dim cache As New FileEngineManifestCache()
            cache.Put(manifest)
            Dim probes As Integer = 0
            Dim cached As FileEngineManifest = Nothing
            Dim failKind As FileEngineFallbackKind
            Dim diag As String = ""
            Require(cache.TryGetOrProbe(
                "c:\tools\filedo.exe",
                stamp,
                "1.2",
                Function(exe)
                    probes += 1
                    Return New FileEngineProbeOutput With {.Started = True, .ExitCode = 1}
                End Function,
                cached,
                failKind,
                diag), "manifest cache hit")
            Require(probes = 0 AndAlso cached Is manifest, "manifest cache did not re-probe")

            ' 3. Tier A event parser + fallback classification
            Dim evt As FileEngineEvent = Nothing
            Dim refused As Boolean = False
            Dim tierALine As String = "{""schemaVersion"":1,""kind"":""progress"",""timestamp"":""2026-12-27T07:55:00Z"",""data"":{""doneItems"":1,""totalItems"":0,""doneBytes"":512,""totalBytes"":0}}"
            Require(FileEngineEventStreamParser.TryParseLine(tierALine, evt, refused) AndAlso Not refused, "Tier A parse")
            Require(evt.Kind = FileEngineEventKind.Progress AndAlso evt.IsIndeterminate, "Tier A indeterminate progress")

            Dim busyRes As FileEngineExecutionResult = FileEngineFallbackPolicy.ClassifyOutcome(
                2,
                "{""schemaVersion"":1,""command"":""move"",""status"":""not-proven"",""verdict"":""Not proven"",""exitCode"":2,""reason"":""file-in-use""}")
            Require(busyRes.IsBusyFile AndAlso busyRes.OutcomeKind = FileEngineOutcomeKind.FileInUse AndAlso Not busyRes.ShouldFallback, "busy classification")

            ' 4. Tier B NDJSON serialize + chunked UTF-8 decode + frame parse
            Dim callJson As String = FileEngineTierBProtocol.SerializeCallFrame("req-1", New String() {"exists", "C:\Work\a.txt"})
            Dim cancelJson As String = FileEngineTierBProtocol.SerializeCancelFrame("req-1")
            Require(callJson.EndsWith(vbLf, StringComparison.Ordinal) AndAlso cancelJson.EndsWith(vbLf, StringComparison.Ordinal), "Tier B LF framing")

            Dim wireBytes As Byte() = Encoding.UTF8.GetBytes(
                "{""schemaVersion"":1,""kind"":""result"",""requestId"":""req-1"",""command"":""exists"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""data"":{""exists"":true}}" & vbLf)
            Dim lineBuf As New FileEngineNdjsonLineBuffer()
            lineBuf.Append(wireBytes, 0, 17)
            Dim line As String = ""
            Require(Not lineBuf.TryDequeueLine(line), "partial NDJSON line buffered")
            lineBuf.Append(wireBytes, 17, wireBytes.Length - 17)
            Require(lineBuf.TryDequeueLine(line), "complete NDJSON line dequeued")
            Dim frameRes As FileEngineTierBFrameParseResult = FileEngineTierBProtocol.ParseResponseLine(line)
            Require(frameRes.Succeeded AndAlso frameRes.Frame.Kind = FileEngineTierBFrameKind.Result AndAlso frameRes.Frame.Verdict = FileEngineVerdict.Done, "Tier B result parse")

            ' 5. Sibling record write and read-only find via in-memory store/env
            Dim exePath As String = "C:\Apps\Example\example.exe"
            Dim env As New MemoryDiscoveryEnv With {.ManifestJson = manifestJson}
            env.Disk.Add(exePath)
            Dim store As New MemoryRecordStore()
            Dim outcome As SiblingRecordOutcome = SiblingRecordWriter.EnsureOwnRecord(
                New SiblingSelf With {
                    .ProductId = "Example.Sample",
                    .ExePath = exePath,
                    .Version = "26.1227.1036",
                    .ManifestVersion = "1.2",
                    .Channel = "copy"
                },
                store,
                env)
            Require(outcome = SiblingRecordOutcome.Written, "sibling record written")
            Dim found As SiblingFindResult = New SiblingFinder(env, store).Find(
                New SiblingQuery With {.ProductId = "Example.Sample", .ExeName = "example.exe"})
            Require(String.Equals(found.ExePath, exePath, StringComparison.OrdinalIgnoreCase) AndAlso found.Source = SiblingSourceKind.InstallRecord, "sibling find")

            Console.WriteLine("FileEngineKit.SampleHost: PASS")
            Return 0
        Catch ex As Exception
            Console.Error.WriteLine("FileEngineKit.SampleHost: FAIL - " & ex.Message)
            Return 1
        End Try
    End Function

End Module
