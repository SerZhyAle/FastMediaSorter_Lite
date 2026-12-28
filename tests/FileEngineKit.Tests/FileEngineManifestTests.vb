Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports Sza.FileEngineKit
Imports Xunit

''' <summary>
''' WINDOWS-FILE-ENGINE v0.1 conformance case E1: capability manifest parsing and cache key.
''' </summary>
Public NotInheritable Class FileEngineManifestTests

    Friend Const SampleManifestJson As String =
        "{""schemaVersion"":1,""product"":""FileDO"",""cliVersion"":""1.2""," &
        """families"":[" &
        "{""name"":""target-first"",""operations"":[" &
        "{""name"":""copy"",""aliases"":[""cp""],""options"":[""--replace"",""--json"",""nohist""],""supportsJson"":true}," &
        "{""name"":""list"",""aliases"":[],""options"":[""--json""],""supportsJson"":true}" &
        "]}," &
        "{""name"":""fdsec"",""operations"":[{""name"":""secure"",""aliases"":[],""options"":[""--json"",""nohist""],""supportsJson"":true}]}," &
        "{""name"":""vd"",""operations"":[{""name"":""vd new"",""aliases"":[""create""],""options"":[""--json"",""nohist""],""supportsJson"":true}]}," &
        "{""name"":""query"",""operations"":[{""name"":""query system"",""aliases"":[],""options"":[""--json""],""supportsJson"":true}]}" &
        "]," &
        """commands"":[{""name"":""commands""},{""name"":""open-window""}]}"

    <Fact>
    Public Sub ParseReadsFamiliesOperationsAndOptionsAndExcludesWindowCommands()
        Dim manifest As FileEngineManifest = Nothing
        Dim err As String = ""
        Dim stamp As New DateTime(2026, 12, 26, 4, 0, 0, DateTimeKind.Utc)

        Assert.True(FileEngineManifest.TryParse(SampleManifestJson, "C:\Tools\filedo.exe", stamp, manifest, err))
        Assert.Equal("", err)
        Assert.Equal("1.2", manifest.CliVersionText)
        Assert.Equal(4, manifest.Families.Count)
        Assert.Equal(5, manifest.Operations.Count)
        Assert.True(manifest.HasOperation("copy"))
        Assert.True(manifest.HasOperation("cp"))
        Assert.True(manifest.HasOperation("secure"))
        Assert.True(manifest.HasOperation("vd new"))
        Assert.True(manifest.HasOperation("query system"))
        Assert.False(manifest.HasOperation("commands"))
        Assert.False(manifest.HasOperation("open-window"))
        Assert.Equal(2, manifest.WindowCommands.Count)

        Assert.True(manifest.SupportsNoHist("copy"))
        Assert.False(manifest.SupportsNoHist("list"))
        Assert.True(manifest.HasOption("copy", "--replace"))
        Assert.False(manifest.HasOption("list", "--replace"))

        Dim filtered As IReadOnlyList(Of String) = manifest.FilterSupportedOptions("list", New String() {"--json", "nohist", "--unknown"})
        Assert.Equal(1, filtered.Count)
        Assert.Equal("--json", filtered(0))
    End Sub

    <Fact>
    Public Sub ParseRejectsCommandsOnlyManifestWithoutFamilies()
        Dim commandsOnly As String = "{""schemaVersion"":1,""cliVersion"":""1.2"",""commands"":[{""name"":""commands""},{""name"":""copy""}]}"
        Dim manifest As FileEngineManifest = Nothing
        Dim err As String = ""

        Assert.False(FileEngineManifest.TryParse(commandsOnly, "C:\Tools\filedo.exe", DateTime.UtcNow, manifest, err))
        Assert.Null(manifest)
        Assert.Equal("missing-families", err)
    End Sub

    <Fact>
    Public Sub VersionOrderingUsesNumericSegments()
        Dim v12 As FileEngineVersion = Nothing
        Dim v120 As FileEngineVersion = Nothing
        Dim v110 As FileEngineVersion = Nothing
        Dim bad As FileEngineVersion = Nothing

        Assert.True(FileEngineVersion.TryParse("1.2", v12))
        Assert.True(FileEngineVersion.TryParse("1.2.0", v120))
        Assert.True(FileEngineVersion.TryParse("1.10", v110))
        Assert.False(FileEngineVersion.TryParse("1.x", bad))
        Assert.False(FileEngineVersion.TryParse("", bad))

        Assert.True(v12 = v120)
        Assert.True(v110 > v12)
        Assert.True(v12 < v110)
        Assert.True(v110 >= v12)
    End Sub

    <Fact>
    Public Sub CacheIsKeyedByExeLastWriteTimeUtcAndCliVersion()
        Dim cache As New FileEngineManifestCache()
        Dim probes As Integer = 0
        Dim stamp1 As New DateTime(2026, 12, 26, 4, 0, 0, DateTimeKind.Utc)
        Dim stamp2 As DateTime = stamp1.AddMinutes(5)
        Dim probeFunc As Func(Of String, FileEngineProbeOutput) =
            Function(exe As String)
                probes += 1
                Return New FileEngineProbeOutput With {
                    .Started = True,
                    .ExitCode = 0,
                    .StandardOutput = SampleManifestJson
                }
            End Function

        Dim manifest As FileEngineManifest = Nothing
        Dim failure As FileEngineFallbackKind
        Dim token As String = ""

        Assert.True(cache.TryGetOrProbe("C:\Tools\filedo.exe", stamp1, "1.2", probeFunc, manifest, failure, token))
        Assert.Equal(1, probes)

        ' Exact triple hits cache (case-insensitive exe path).
        Assert.True(cache.TryGetOrProbe("c:\tools\filedo.exe", stamp1, "1.2", probeFunc, manifest, failure, token))
        Assert.Equal(1, probes)

        ' Empty hint hits secondary (exe, mtime) index.
        Assert.True(cache.TryGetOrProbe("C:\Tools\filedo.exe", stamp1, "", probeFunc, manifest, failure, token))
        Assert.Equal(1, probes)

        ' Different cliVersion hint misses and re-probes.
        Assert.True(cache.TryGetOrProbe("C:\Tools\filedo.exe", stamp1, "1.3", probeFunc, manifest, failure, token))
        Assert.Equal(2, probes)

        ' Different LastWriteTimeUtc misses and re-probes.
        Assert.True(cache.TryGetOrProbe("C:\Tools\filedo.exe", stamp2, "1.2", probeFunc, manifest, failure, token))
        Assert.Equal(3, probes)

        ' Different ExePath misses and re-probes.
        Assert.True(cache.TryGetOrProbe("D:\Other\filedo.exe", stamp1, "1.2", probeFunc, manifest, failure, token))
        Assert.Equal(4, probes)
    End Sub

    <Fact>
    Public Sub CachePutAndTryGetDoNotOverflowHashCodeForRealisticAndBoundaryInputs()
        Dim cache As New FileEngineManifestCache()
        Dim reproStamp As New DateTime(2026, 12, 26, 10, 0, 0, DateTimeKind.Utc)
        Dim reproExe As String = "C:\temp\fake-filedo.exe"
        Dim reproManifest As FileEngineManifest = Nothing
        Dim err As String = ""

        Assert.True(FileEngineManifest.TryParse(SampleManifestJson, reproExe, reproStamp, reproManifest, err))
        cache.Put(reproManifest)
        Assert.Equal(1, cache.Count)

        Dim exactKey As New FileEngineManifestCacheKey(reproExe, reproStamp, "1.2")
        Dim caseVariantKey As New FileEngineManifestCacheKey("c:\TEMP\FAKE-FILEDO.EXE", reproStamp, "1.2")
        Assert.Equal(exactKey.GetHashCode(), caseVariantKey.GetHashCode())

        Dim cached As FileEngineManifest = Nothing
        Assert.True(cache.TryGet(exactKey, cached))
        Assert.Same(reproManifest, cached)
        Assert.True(cache.TryGet(caseVariantKey, cached))
        Assert.Same(reproManifest, cached)

        ' Additional realistic install path and boundary timestamps.
        Dim cases As New List(Of KeyValuePair(Of String, DateTime))() From {
            New KeyValuePair(Of String, DateTime)("C:\Program Files\FileDO\filedo.exe", reproStamp),
            New KeyValuePair(Of String, DateTime)("C:\Tools\filedo.exe", DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc)),
            New KeyValuePair(Of String, DateTime)("C:\Tools\filedo.exe", DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc))
        }
        For Each item As KeyValuePair(Of String, DateTime) In cases
            Dim parsed As FileEngineManifest = Nothing
            Assert.True(FileEngineManifest.TryParse(SampleManifestJson, item.Key, item.Value, parsed, err))
            cache.Put(parsed)
            Dim lookupKey As New FileEngineManifestCacheKey(item.Key, item.Value, "1.2")
            Dim fetched As FileEngineManifest = Nothing
            Assert.True(cache.TryGet(lookupKey, fetched))
            Assert.Same(parsed, fetched)
        Next
        Assert.Equal(4, cache.Count)

        ' Default struct value must hash cleanly without throwing.
        Dim defaultKey As New FileEngineManifestCacheKey()
        Dim unusedHash As Integer = defaultKey.GetHashCode()
        Assert.Equal(defaultKey.GetHashCode(), unusedHash)
    End Sub

    <Fact>
    Public Sub VersionGetHashCodeDoesNotOverflowAndMatchesEquality()
        Dim v12 As FileEngineVersion = Nothing
        Dim v120 As FileEngineVersion = Nothing
        Dim v110 As FileEngineVersion = Nothing
        Dim vZero As FileEngineVersion = Nothing

        Assert.True(FileEngineVersion.TryParse("1.2", v12))
        Assert.True(FileEngineVersion.TryParse("1.2.0", v120))
        Assert.True(FileEngineVersion.TryParse("1.10", v110))
        Assert.True(FileEngineVersion.TryParse("0.0.0", vZero))

        Assert.Equal(v12.GetHashCode(), v120.GetHashCode())
        Dim lookup As New Dictionary(Of FileEngineVersion, String)()
        lookup(v12) = "one-point-two"
        Assert.Equal("one-point-two", lookup(v120))
        lookup(v110) = "one-point-ten"
        lookup(vZero) = "zero"

        ' Values that overflow checked Integer * 31 arithmetic.
        Dim large As New FileEngineVersion(100000000, 200000000, 300000000)
        Dim maxVer As New FileEngineVersion(Integer.MaxValue, Integer.MaxValue, Integer.MaxValue)
        lookup(large) = "large"
        lookup(maxVer) = "max"
        Assert.Equal("large", lookup(New FileEngineVersion(100000000, 200000000, 300000000)))
        Assert.Equal("max", lookup(New FileEngineVersion(Integer.MaxValue, Integer.MaxValue, Integer.MaxValue)))

        ' Verify CombineHash3 directly on all boundary values across all TFMs.
        Assert.Equal(FileEngineVersion.CombineHash3(Integer.MaxValue, Integer.MaxValue, Integer.MaxValue),
                     FileEngineVersion.CombineHash3(Integer.MaxValue, Integer.MaxValue, Integer.MaxValue))
        Assert.Equal(FileEngineVersion.CombineHash3(Integer.MinValue, Integer.MinValue, Integer.MinValue),
                     FileEngineVersion.CombineHash3(Integer.MinValue, Integer.MinValue, Integer.MinValue))
        Assert.Equal(FileEngineVersion.CombineHash3(-1, -1, -1), FileEngineVersion.CombineHash3(-1, -1, -1))
        Assert.Equal(FileEngineVersion.CombineHash3(0, 0, 0), FileEngineVersion.CombineHash3(0, 0, 0))
    End Sub

End Class
