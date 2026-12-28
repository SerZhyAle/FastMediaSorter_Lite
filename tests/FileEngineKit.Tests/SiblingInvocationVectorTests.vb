Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text
Imports Xunit

''' <summary>A fact that needs the contract catalog; skipped by name without SZA_CONTRACTS_ROOT.</summary>
Public NotInheritable Class SiblingCatalogFactAttribute
    Inherits FactAttribute

    Public Sub New()
        If SiblingVectors.Folder().Length = 0 Then Skip = "SZA_CONTRACTS_ROOT names no catalog with sibling-invocation vectors."
    End Sub
End Class

Public NotInheritable Class SiblingVectorRun
    Public Property Ran As Integer
    Public ReadOnly Property Failures As New List(Of String)()
End Class

''' <summary>Runs the catalog vectors of SIBLING-INVOCATION 0.7 against the kit.</summary>
Public NotInheritable Class SiblingVectors

    Private Const ProductId As String = "Example.Program"

    Private Sub New()
    End Sub

    Public Shared Function Folder() As String
        Dim root As String = If(Environment.GetEnvironmentVariable("SZA_CONTRACTS_ROOT"), "")
        If root.Length = 0 Then Return ""
        Dim vectors As String = Path.Combine(root, "sibling-invocation", "vectors")
        Return If(Directory.Exists(vectors), vectors, "")
    End Function

    Private Shared Function Load(name As String) As Dictionary(Of String, Object)
        Dim root As Dictionary(Of String, Object) = Nothing
        Dim text As String = File.ReadAllText(Path.Combine(Folder(), name), Encoding.UTF8)
        If Not FileEngineJson.TryDeserializeDictionary(text, root) Then Throw New InvalidDataException(name)
        Return root
    End Function

    Private Shared Function Obj(owner As Dictionary(Of String, Object), name As String) As Dictionary(Of String, Object)
        Return FileEngineJson.GetObject(owner, name)
    End Function

    Private Shared Function Text(owner As Dictionary(Of String, Object), name As String) As String
        Return FileEngineJson.GetString(owner, name)
    End Function

    Private Shared Function Items(owner As Dictionary(Of String, Object), name As String) As IEnumerable(Of Dictionary(Of String, Object))
        Return FileEngineJson.GetArray(owner, name).Select(Function(o) DirectCast(o, Dictionary(Of String, Object)))
    End Function

    Private Shared Function ToRecord(values As Dictionary(Of String, Object)) As FileEngineInstallRecord
        If values Is Nothing Then Return Nothing
        Return New FileEngineInstallRecord With {
            .ProductId = ProductId,
            .Exe = Text(values, "Exe"),
            .Channel = Text(values, "Channel"),
            .Version = Text(values, "Version"),
            .ManifestVersion = Text(values, "ManifestVersion")
        }
    End Function

    Private Shared Function Describe(record As FileEngineInstallRecord) As String
        If record Is Nothing Then Return "no record"
        Return String.Join("|", record.Exe, record.Channel, record.Version, record.ManifestVersion)
    End Function

    Public Shared Function RunRecord() As SiblingVectorRun
        Dim run As New SiblingVectorRun()
        Dim root As Dictionary(Of String, Object) = Load("record.json")
        If Text(root, "key") <> WindowsSiblingRecordStore.RecordRoot & "\{productId}" Then run.Failures.Add("key")

        For Each item As Dictionary(Of String, Object) In Items(root, "readCases")
            Dim values As Dictionary(Of String, Object) = Obj(item, "values")
            Dim expected As String = Text(item, "exe")
            Dim env As New SiblingFakeEnvironment()
            env.Disk.Add(Text(values, "Exe"))
            env.Versions(Text(values, "Exe")) = "1.4"
            Dim store As New SiblingFakeStore With {.Record = ToRecord(values)}
            Dim found As SiblingFindResult = New SiblingFinder(env, store).Find(
                New SiblingQuery With {.ProductId = ProductId, .ExeName = "example.exe"})
            run.Ran += 1
            If found.ExePath <> expected Then run.Failures.Add(Text(item, "name") & ": " & found.ExePath)
        Next
        Return run
    End Function

    Public Shared Function RunWriter() As SiblingVectorRun
        Dim run As New SiblingVectorRun()
        For Each item As Dictionary(Of String, Object) In Items(Load("writer.json"), "cases")
            Dim running As Dictionary(Of String, Object) = Obj(item, "running")
            Dim env As New SiblingFakeEnvironment()
            For Each file As String In FileEngineJson.GetStringList(item, "disk")
                env.Disk.Add(file)
            Next
            Dim store As New SiblingFakeStore With {.Record = ToRecord(Obj(item, "existing"))}
            SiblingRecordWriter.EnsureOwnRecord(New SiblingSelf With {
                .ProductId = ProductId,
                .ExePath = Text(running, "exe"),
                .Version = Text(running, "version"),
                .ManifestVersion = Text(running, "manifestVersion"),
                .IsPackaged = FileEngineJson.GetBoolean(running, "packaged"),
                .AliasPath = Text(running, "alias"),
                .Channel = Text(running, "channel")
            }, store, env)

            Dim actual As String = Describe(store.Record)
            Dim allowed = FileEngineJson.GetArray(item, "allowed").
                Select(Function(o) Describe(ToRecord(TryCast(o, Dictionary(Of String, Object)))))
            run.Ran += 1
            If Not allowed.Contains(actual) Then run.Failures.Add(Text(item, "name") & ": " & actual)
        Next
        Return run
    End Function

    Public Shared Function RunFinder() As SiblingVectorRun
        Dim run As New SiblingVectorRun()
        For Each item As Dictionary(Of String, Object) In Items(Load("finder.json"), "cases")
            Dim sources As Dictionary(Of String, Object) = Obj(item, "sources")
            Dim env As New SiblingFakeEnvironment()
            For Each file As String In FileEngineJson.GetStringList(item, "disk")
                env.Disk.Add(file)
            Next
            Dim versions As Dictionary(Of String, Object) = Obj(item, "cliVersions")
            If versions IsNot Nothing Then
                For Each pair As KeyValuePair(Of String, Object) In versions
                    If pair.Value IsNot Nothing Then env.Versions(pair.Key) = CStr(pair.Value)
                Next
            End If

            Dim applications As String = Text(sources, "applications")
            If applications.Length > 0 Then env.ApplicationCommand = """" & applications & """ ""%1"""
            Dim hits As List(Of String) = FileEngineJson.GetStringList(sources, "path")
            hits.Add(Text(sources, "wingetLink"))
            env.Directories.AddRange(hits.Where(Function(h) h.Length > 0).Select(Function(h) h.Substring(0, h.LastIndexOf("\"c))))

            Dim recorded As String = Text(sources, "record")
            Dim store As New SiblingFakeStore()
            If recorded.Length > 0 Then store.Record = New FileEngineInstallRecord With {.ProductId = ProductId, .Exe = recorded}

            Dim found As SiblingFindResult = New SiblingFinder(env, store).Find(New SiblingQuery With {
                .ProductId = ProductId, .ExeName = "example.exe", .PinnedPath = Text(sources, "given")})

            run.Ran += 1
            Dim matches As Boolean = Items(item, "allowed").Any(
                Function(o) Text(o, "exe") = found.ExePath AndAlso FileEngineJson.GetBoolean(o, "stalePin") = found.StalePin)
            If Not matches Then run.Failures.Add(Text(item, "name") & ": " & found.ExePath & " stalePin=" & found.StalePin.ToString())
            If store.Writes <> 0 Then run.Failures.Add(Text(item, "name") & ": the finder wrote")
        Next
        Return run
    End Function

End Class

Friend NotInheritable Class SiblingFakeStore
    Implements ISiblingRecordStore

    Public Property Record As FileEngineInstallRecord
    Public Property Writes As Integer

    Public Function Read(productId As String) As FileEngineInstallRecord Implements ISiblingRecordStore.Read
        Return Record
    End Function

    Public Sub Write(productId As String, record As FileEngineInstallRecord) Implements ISiblingRecordStore.Write
        Me.Record = record
        Writes += 1
    End Sub
End Class

Friend NotInheritable Class SiblingFakeEnvironment
    Implements IFileEngineDiscoveryEnvironment

    Public ReadOnly Property Disk As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    Public ReadOnly Property Versions As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
    Public ReadOnly Property Directories As New List(Of String)()
    Public Property ApplicationCommand As String = ""
    Public Property Probes As Integer

    Public Function GetEnvironmentVariable(name As String) As String Implements IFileEngineDiscoveryEnvironment.GetEnvironmentVariable
        Return ""
    End Function

    Public Function FileExists(path As String) As Boolean Implements IFileEngineDiscoveryEnvironment.FileExists
        Return Disk.Contains(path)
    End Function

    Public Function GetLastWriteTimeUtc(path As String) As DateTime Implements IFileEngineDiscoveryEnvironment.GetLastWriteTimeUtc
        Return New DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
    End Function

    Public Function ResolveFinalPath(path As String) As String Implements IFileEngineDiscoveryEnvironment.ResolveFinalPath
        Return path
    End Function

    Public Function ReadInstallRecords() As IReadOnlyList(Of FileEngineInstallRecord) Implements IFileEngineDiscoveryEnvironment.ReadInstallRecords
        Return New List(Of FileEngineInstallRecord)()
    End Function

    Public Function ReadRegisteredApplicationCommand(exeName As String) As String Implements IFileEngineDiscoveryEnvironment.ReadRegisteredApplicationCommand
        Return ApplicationCommand
    End Function

    Public Function GetPathDirectories() As IReadOnlyList(Of String) Implements IFileEngineDiscoveryEnvironment.GetPathDirectories
        Return Directories
    End Function

    Public Function GetRealApplicationDirectory() As String Implements IFileEngineDiscoveryEnvironment.GetRealApplicationDirectory
        Return ""
    End Function

    Public Function ProbeManifest(exePath As String, timeoutMs As Integer) As FileEngineProbeOutput Implements IFileEngineDiscoveryEnvironment.ProbeManifest
        Probes += 1
        Dim version As String = ""
        If Not Versions.TryGetValue(exePath, version) Then
            Return New FileEngineProbeOutput With {.Started = True, .ExitCode = 1}
        End If
        Return New FileEngineProbeOutput With {.Started = True, .ExitCode = 0, .StandardOutput = "{""cliVersion"":""" & version & """}"}
    End Function
End Class

''' <summary>SIBLING-INVOCATION 0.7 vectors and the kit's own rules around them.</summary>
Public NotInheritable Class SiblingInvocationVectorTests

    <SiblingCatalogFact>
    Public Sub RecordVectorsPass()
        AssertRun(SiblingVectors.RunRecord())
    End Sub

    <SiblingCatalogFact>
    Public Sub WriterVectorsPass()
        AssertRun(SiblingVectors.RunWriter())
    End Sub

    <SiblingCatalogFact>
    Public Sub FinderVectorsPass()
        AssertRun(SiblingVectors.RunFinder())
    End Sub

    <Fact>
    Public Sub FinderAsksEachCopyOnce()
        Dim env As New SiblingFakeEnvironment()
        env.Disk.Add("C:\Apps\Example\example.exe")
        env.Directories.Add("C:\Apps\Example")
        Dim finder As New SiblingFinder(env, New SiblingFakeStore())
        Dim query As New SiblingQuery With {.ProductId = "Example.Program", .ExeName = "example.exe"}

        Assert.True(finder.Find(query).Found)
        Assert.True(finder.Find(query).Found)
        Assert.Equal(1, env.Probes)
    End Sub

    <Fact>
    Public Sub PublicCarriedCheckMatchesMarkerAndFinalPath()
        Dim tempDir As String = Path.Combine(Path.GetTempPath(), "fms-sib-carried-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(tempDir)
        Try
            Dim exePath As String = Path.Combine(tempDir, "tool.exe")
            Dim markerPath As String = Path.Combine(tempDir, "tool.carried")
            File.WriteAllText(exePath, "")
            Assert.False(SiblingRecordWriter.IsCarried(exePath))
            Assert.False(SiblingRecordWriter.IsCarried(""))
            File.WriteAllText(markerPath, "")
            Assert.True(SiblingRecordWriter.IsCarried(exePath))

            Dim linkEnv As New SiblingRichFakeEnvironment()
            linkEnv.Disk.Add("C:\Link\tool.exe")
            linkEnv.Disk.Add("C:\Real\tool.exe")
            linkEnv.Disk.Add("C:\Real\tool.carried")
            linkEnv.FinalPaths("C:\Link\tool.exe") = "C:\Real\tool.exe"
            Assert.True(SiblingRecordWriter.IsCarried(linkEnv, "C:\Link\tool.exe"))
            Assert.False(SiblingRecordWriter.IsCarried(linkEnv, "C:\Clean\tool.exe"))
        Finally
            If Directory.Exists(tempDir) Then Directory.Delete(tempDir, recursive:=True)
        End Try
    End Sub

    <Fact>
    Public Sub PublicExtractExecutableFromShellCommandHandlesQuotesSpacesAndEnvVars()
        Assert.Equal("C:\Program Files\App\app.exe",
            FileEnginePaths.ExtractExecutableFromShellCommand("""C:\Program Files\App\app.exe"" ""%1"""))
        Assert.Equal("C:\x y\a.exe",
            FileEnginePaths.ExtractExecutableFromShellCommand("C:\x y\a.exe %1"))
        Assert.Equal("C:\Program Files\My.exe\app.exe",
            FileEnginePaths.ExtractExecutableFromShellCommand("C:\Program Files\My.exe\app.exe ""%1"""))
        Assert.Equal("", FileEnginePaths.ExtractExecutableFromShellCommand("relative\app.exe %1"))
        Dim sysRoot As String = Environment.GetEnvironmentVariable("SystemRoot")
        If Not String.IsNullOrEmpty(sysRoot) Then
            Assert.Equal(Path.Combine(sysRoot, "System32", "cmd.exe"),
                FileEnginePaths.ExtractExecutableFromShellCommand("""%SystemRoot%\System32\cmd.exe"" /c"))
        End If
    End Sub

    <Fact>
    Public Sub RecordStoreEnumeratesAllRecordsUnderCustomRoot()
        Dim scratchRoot As String = "Software\SZA\KitTests\FMSWIN-1377-" & Guid.NewGuid().ToString("N")
        Try
            Dim store As New WindowsSiblingRecordStore(scratchRoot)
            Assert.Equal(scratchRoot, store.RootPath)
            Assert.Empty(store.ReadAll())

            store.Write("Zeta.App", New FileEngineInstallRecord With {
                .ProductId = "Zeta.App",
                .Exe = "C:\Apps\Zeta\zeta.exe",
                .Channel = "copy",
                .Version = "2.0",
                .ManifestVersion = "1.2"
            })
            store.Write("Alpha.App", New FileEngineInstallRecord With {
                .ProductId = "Alpha.App",
                .Exe = "C:\Apps\Alpha\alpha.exe",
                .Channel = "installer",
                .Version = "1.0",
                .ManifestVersion = "1.0"
            })

            Dim all As IReadOnlyList(Of FileEngineInstallRecord) = store.ReadAll()
            Assert.Equal(2, all.Count)
            Assert.Equal("Alpha.App", all(0).ProductId)
            Assert.Equal("C:\Apps\Alpha\alpha.exe", all(0).Exe)
            Assert.Equal("Zeta.App", all(1).ProductId)
            Assert.Equal("C:\Apps\Zeta\zeta.exe", all(1).Exe)
            Assert.Equal("C:\Apps\Alpha\alpha.exe", store.Read("Alpha.App").Exe)
            Assert.Throws(Of ArgumentException)(Function() New WindowsSiblingRecordStore("   "))
        Finally
            Try
                Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(scratchRoot, throwOnMissingSubKey:=False)
            Catch
            End Try
        End Try
    End Sub

    <Fact>
    Public Sub FindAllReturnsCopiesInRichHostOrderWithExtraSourcesAndCaps()
        Dim env As New SiblingRichFakeEnvironment()
        Dim recExe As String = "C:\Rec\app.exe"
        Dim appCmdExe As String = "C:\Apps\app.exe"
        Dim runExe As String = "C:\Run\app.exe"
        Dim pathExe As String = "C:\Path\app.exe"
        Dim appPathsExe As String = "C:\AppPaths\app.exe"
        Dim storeAlias As String = "C:\Users\u\AppData\Local\Microsoft\WindowsApps\app.exe"
        Dim storePkgExe As String = "C:\Program Files\WindowsApps\App_1.0\app.exe"
        Dim uninstallExe As String = "C:\Uninstall\app.exe"
        Dim folderExe As String = "C:\Scoop\app.exe"

        For Each p As String In New String() {recExe, appCmdExe, runExe, pathExe, appPathsExe, storeAlias, storePkgExe, uninstallExe, folderExe}
            env.Disk.Add(p)
        Next
        env.FinalPaths(storeAlias) = storePkgExe
        env.ApplicationCommand = """" & appCmdExe & """ ""%1"""
        env.Directories.Add("C:\Path")
        env.Versions(recExe) = "1.0"
        env.Versions(appCmdExe) = "1.1"
        env.Versions(runExe) = "1.2"
        env.Versions(pathExe) = "1.10"

        Dim store As New SiblingFakeStore With {.Record = New FileEngineInstallRecord With {.ProductId = "Example.New", .Exe = recExe}}
        Dim query As New SiblingQuery With {
            .ProductId = "Example.Old",
            .ProductIds = New String() {"Example.New"},
            .ExeName = "app.exe",
            .BeforePathCandidates = New SiblingCandidate() {
                New SiblingCandidate With {.ExePath = runExe, .Source = SiblingSourceKind.RunningProcess}
            },
            .AfterPathCandidates = New SiblingCandidate() {
                New SiblingCandidate With {.ExePath = appPathsExe, .Source = SiblingSourceKind.AppPaths},
                New SiblingCandidate With {.ExePath = storePkgExe, .Source = SiblingSourceKind.StorePackage, .Callable = False},
                New SiblingCandidate With {.ExePath = storeAlias, .Source = SiblingSourceKind.StorePackage, .Callable = True},
                New SiblingCandidate With {.ExePath = uninstallExe, .Source = SiblingSourceKind.UninstallEntry},
                New SiblingCandidate With {.ExePath = folderExe, .Source = SiblingSourceKind.ExtraFolder}
            },
            .MaxCopies = 6
        }
        Dim result As SiblingFindAllResult = New SiblingFinder(env, store).FindAll(query)
        Assert.False(result.StalePin)
        Assert.Equal(6, result.Copies.Count)
        Assert.Equal(recExe, result.Copies(0).ExePath)
        Assert.Equal(SiblingSourceKind.InstallRecord, result.Copies(0).Source)
        Assert.Equal(appCmdExe, result.Copies(1).ExePath)
        Assert.Equal(SiblingSourceKind.RegisteredApplication, result.Copies(1).Source)
        Assert.Equal(runExe, result.Copies(2).ExePath)
        Assert.Equal(SiblingSourceKind.RunningProcess, result.Copies(2).Source)
        Assert.Equal(pathExe, result.Copies(3).ExePath)
        Assert.Equal(SiblingSourceKind.PathOrWingetLink, result.Copies(3).Source)
        Assert.Equal(appPathsExe, result.Copies(4).ExePath)
        Assert.Equal(SiblingSourceKind.AppPaths, result.Copies(4).Source)
        Assert.Equal(storePkgExe, result.Copies(5).ExePath)
        Assert.False(result.Copies(5).Callable)
        Assert.Equal(pathExe, result.Selected.ExePath)
        Assert.DoesNotContain(storePkgExe, env.ProbedPaths)
    End Sub

    <Fact>
    Public Sub FindAllUsesHostManifestProbeAndHonorsProbeCopiesFalseAndPinRules()
        Dim env As New SiblingRichFakeEnvironment()
        Dim pinExe As String = "C:\Pin\app.exe"
        Dim recExe As String = "C:\Rec\app.exe"
        Dim pathExe As String = "C:\Path\app.exe"
        env.Disk.Add(pinExe)
        env.Disk.Add(recExe)
        env.Disk.Add(pathExe)
        env.Directories.Add("C:\Path")
        Dim store As New SiblingFakeStore With {.Record = New FileEngineInstallRecord With {.ProductId = "Example.App", .Exe = recExe}}

        Dim hostProbes As Integer = 0
        Dim probe As Func(Of String, Integer, FileEngineProbeOutput) =
            Function(exePath, timeoutMs)
                hostProbes += 1
                Dim ver As String = If(String.Equals(exePath, pathExe, StringComparison.OrdinalIgnoreCase), "2.3", "1.4")
                Return New FileEngineProbeOutput With {
                    .Started = True,
                    .ExitCode = 0,
                    .StandardOutput = "{""cliVersion"":""" & ver & """,""commands"":[{""name"":""open""}]}"
                }
            End Function

        Dim finder As New SiblingFinder(env, store)
        Dim chosen As SiblingFindAllResult = finder.FindAll(New SiblingQuery With {
            .ProductId = "Example.App",
            .ExeName = "app.exe",
            .ManifestProbe = probe
        })
        Assert.Equal(0, env.Probes)
        Assert.Equal(2, hostProbes)
        Assert.Equal(pathExe, chosen.Selected.ExePath)
        Assert.Equal("2.3", chosen.Selected.CliVersion)
        Assert.Contains("""open""", chosen.Selected.ProbeOutput.StandardOutput)

        ' Host probe is not masked by internal cache on a subsequent FindAll call.
        Dim chosenAgain As SiblingFindAllResult = finder.FindAll(New SiblingQuery With {
            .ProductId = "Example.App",
            .ExeName = "app.exe",
            .ManifestProbe = probe
        })
        Assert.Equal(4, hostProbes)
        Assert.NotNull(chosenAgain.Selected.ProbeOutput)

        ' ProbeCopies=False performs zero probes and selects first callable copy.
        Dim noProbe As SiblingFindAllResult = finder.FindAll(New SiblingQuery With {
            .ProductId = "Example.App",
            .ExeName = "app.exe",
            .ProbeCopies = False,
            .ManifestProbe = probe
        })
        Assert.Equal(4, hostProbes)
        Assert.Equal(recExe, noProbe.Selected.ExePath)

        ' Usable pin keeps other copies in FindAll without probing them.
        Dim pinned As SiblingFindAllResult = finder.FindAll(New SiblingQuery With {
            .ProductId = "Example.App",
            .ExeName = "app.exe",
            .PinnedPath = pinExe,
            .ManifestProbe = probe
        })
        Assert.False(pinned.StalePin)
        Assert.Equal(pinExe, pinned.Selected.ExePath)
        Assert.Equal(3, pinned.Copies.Count)
        Assert.Equal(5, hostProbes)

        ' Stale pin reports StalePin=True while returning remaining copies.
        Dim stale As SiblingFindAllResult = finder.FindAll(New SiblingQuery With {
            .ProductId = "Example.App",
            .ExeName = "app.exe",
            .PinnedPath = "C:\Missing\app.exe",
            .ProbeCopies = False
        })
        Assert.True(stale.StalePin)
        Assert.Equal(2, stale.Copies.Count)
        Assert.Equal(recExe, stale.Selected.ExePath)
    End Sub

    Private Shared Sub AssertRun(run As SiblingVectorRun)
        Assert.True(run.Ran > 0)
        Assert.True(run.Failures.Count = 0, String.Join("; ", run.Failures))
    End Sub

End Class

Friend NotInheritable Class SiblingRichFakeEnvironment
    Implements IFileEngineDiscoveryEnvironment

    Public ReadOnly Property Disk As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    Public ReadOnly Property Versions As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
    Public ReadOnly Property FinalPaths As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
    Public ReadOnly Property Directories As New List(Of String)()
    Public ReadOnly Property ProbedPaths As New List(Of String)()
    Public Property ApplicationCommand As String = ""
    Public Property Probes As Integer

    Public Function GetEnvironmentVariable(name As String) As String Implements IFileEngineDiscoveryEnvironment.GetEnvironmentVariable
        Return ""
    End Function

    Public Function FileExists(path As String) As Boolean Implements IFileEngineDiscoveryEnvironment.FileExists
        Return Disk.Contains(path)
    End Function

    Public Function GetLastWriteTimeUtc(path As String) As DateTime Implements IFileEngineDiscoveryEnvironment.GetLastWriteTimeUtc
        Return New DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
    End Function

    Public Function ResolveFinalPath(path As String) As String Implements IFileEngineDiscoveryEnvironment.ResolveFinalPath
        Dim resolved As String = ""
        If FinalPaths.TryGetValue(path, resolved) Then Return resolved
        Return path
    End Function

    Public Function ReadInstallRecords() As IReadOnlyList(Of FileEngineInstallRecord) Implements IFileEngineDiscoveryEnvironment.ReadInstallRecords
        Return New List(Of FileEngineInstallRecord)()
    End Function

    Public Function ReadRegisteredApplicationCommand(exeName As String) As String Implements IFileEngineDiscoveryEnvironment.ReadRegisteredApplicationCommand
        Return ApplicationCommand
    End Function

    Public Function GetPathDirectories() As IReadOnlyList(Of String) Implements IFileEngineDiscoveryEnvironment.GetPathDirectories
        Return Directories
    End Function

    Public Function GetRealApplicationDirectory() As String Implements IFileEngineDiscoveryEnvironment.GetRealApplicationDirectory
        Return ""
    End Function

    Public Function ProbeManifest(exePath As String, timeoutMs As Integer) As FileEngineProbeOutput Implements IFileEngineDiscoveryEnvironment.ProbeManifest
        Probes += 1
        ProbedPaths.Add(exePath)
        Dim version As String = ""
        If Not Versions.TryGetValue(exePath, version) Then
            Return New FileEngineProbeOutput With {.Started = True, .ExitCode = 1}
        End If
        Return New FileEngineProbeOutput With {.Started = True, .ExitCode = 0, .StandardOutput = "{""cliVersion"":""" & version & """}"}
    End Function
End Class
