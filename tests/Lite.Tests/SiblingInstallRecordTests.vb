Option Strict On

Imports System
Imports System.Collections.Generic
Imports System.Linq
Imports Xunit
Imports fmsl.AppCommands
#If Not NETFRAMEWORK Then
Imports Sza.FileEngineKit
#End If

''' <summary>
''' FMSWIN-0907 / FMSWIN-1363, SIBLING-INVOCATION rules 1 and 7: the first-start writer and finder via
''' Sza.FileEngineKit, execution aliases, and the installers' record. The install and uninstall run itself
''' (section 4 installer case) is a release item on a disposable machine.
''' </summary>
Public Class SiblingInstallRecordTests

#If Not NETFRAMEWORK Then
    Private NotInheritable Class MemorySiblingRecordStore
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

    Private NotInheritable Class FakeSiblingEnv
        Implements IFileEngineDiscoveryEnvironment

        Public ReadOnly ExistingFiles As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

        Public Function GetEnvironmentVariable(name As String) As String Implements IFileEngineDiscoveryEnvironment.GetEnvironmentVariable
            Return ""
        End Function

        Public Function FileExists(path As String) As Boolean Implements IFileEngineDiscoveryEnvironment.FileExists
            Return ExistingFiles.Contains(path)
        End Function

        Public Function GetLastWriteTimeUtc(path As String) As DateTime Implements IFileEngineDiscoveryEnvironment.GetLastWriteTimeUtc
            Return New DateTime(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc)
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
            Return New FileEngineProbeOutput With {.Started = False}
        End Function
    End Class

    <Fact>
    Public Sub FirstStartWritesAndFindsRecordViaFileEngineKitWithoutOverwritingLiveCopy()
        Const exe As String = "C:\app\FastMediaSorter_LITE.exe"
        Const goneExe As String = "C:\gone\FastMediaSorter_LITE.exe"
        Const liveOtherExe As String = "C:\installed\FastMediaSorter_LITE.exe"
        Const aliasExe As String = "C:\Users\u\AppData\Local\Microsoft\WindowsApps\SerZhyAle.FastMediaSorter_abc\FastMediaSorterCompanion.exe"
        Dim store As New MemorySiblingRecordStore()
        Dim env As New FakeSiblingEnv()
        env.ExistingFiles.Add(exe)
        env.ExistingFiles.Add(liveOtherExe)
        env.ExistingFiles.Add(aliasExe)

        Assert.Equal("Software\SZA\Programs", WindowsSiblingRecordStore.RecordRoot)

        Dim selfCopy As New SiblingSelf With {
            .ProductId = ViewerCommandTable.ProductId,
            .ExePath = exe,
            .Version = "26.1227.2240",
            .ManifestVersion = ViewerCommandTable.CliVersion,
            .IsPackaged = False,
            .Channel = "copy"
        }
        Assert.Equal(SiblingRecordOutcome.Written, SiblingRecordWriter.EnsureOwnRecord(selfCopy, store, env))
        Assert.Equal(exe, store.Read(ViewerCommandTable.ProductId).Exe)
        Assert.Equal("copy", store.Read(ViewerCommandTable.ProductId).Channel)
        Assert.Equal(ViewerCommandTable.CliVersion, store.Read(ViewerCommandTable.ProductId).ManifestVersion)

        ' An in-place upgrade refreshes both versions without taking ownership from the installer.
        Dim installed = store.Read(ViewerCommandTable.ProductId)
        installed.Channel = "installer"
        installed.Version = "26.1220.0001"
        installed.ManifestVersion = "1.18"
        Assert.Equal(SiblingRecordOutcome.Refreshed, SiblingRecordWriter.EnsureOwnRecord(selfCopy, store, env))
        Dim refreshed = store.Read(ViewerCommandTable.ProductId)
        Assert.Equal("installer", refreshed.Channel)
        Assert.Equal(selfCopy.Version, refreshed.Version)
        Assert.Equal(selfCopy.ManifestVersion, refreshed.ManifestVersion)

        ' Existing stale record is replaced.
        store.Write(ViewerCommandTable.ProductId, New FileEngineInstallRecord With {.ProductId = ViewerCommandTable.ProductId, .Exe = goneExe, .Channel = "installer"})
        Assert.Equal(SiblingRecordOutcome.Written, SiblingRecordWriter.EnsureOwnRecord(selfCopy, store, env))
        Assert.Equal(exe, store.Read(ViewerCommandTable.ProductId).Exe)

        ' Live record of another copy is never overwritten.
        store.Write(ViewerCommandTable.ProductId, New FileEngineInstallRecord With {.ProductId = ViewerCommandTable.ProductId, .Exe = liveOtherExe, .Channel = "installer", .Version = "26.1220.0001", .ManifestVersion = "1.18"})
        Assert.Equal(SiblingRecordOutcome.Kept, SiblingRecordWriter.EnsureOwnRecord(selfCopy, store, env))
        Assert.Equal(liveOtherExe, store.Read(ViewerCommandTable.ProductId).Exe)
        Assert.Equal("installer", store.Read(ViewerCommandTable.ProductId).Channel)

        ' A carried copy must leave the other product's key absent, even on first start.
        Dim carried As New SiblingSelf With {
            .ProductId = ShareManagerCommandTable.ProductId,
            .ExePath = "C:\payload\FastMediaSorterCompanion.exe",
            .Version = selfCopy.Version,
            .ManifestVersion = ShareManagerCommandTable.CliVersion
        }
        env.ExistingFiles.Add(carried.ExePath)
        env.ExistingFiles.Add("C:\payload\FastMediaSorterCompanion.carried")
        Assert.Equal(SiblingRecordOutcome.SkippedCarried, SiblingRecordWriter.EnsureOwnRecord(carried, store, env))
        Assert.Null(store.Read(ShareManagerCommandTable.ProductId))

        ' Packaged copy without alias writes nothing.
        Dim selfNoAlias As New SiblingSelf With {
            .ProductId = ShareManagerCommandTable.ProductId,
            .ExePath = "C:\app\FastMediaSorterCompanion.exe",
            .Version = "26.1227.2240",
            .ManifestVersion = ShareManagerCommandTable.CliVersion,
            .IsPackaged = True,
            .AliasPath = ""
        }
        Assert.Equal(SiblingRecordOutcome.SkippedPackaged, SiblingRecordWriter.EnsureOwnRecord(selfNoAlias, store, env))

        ' Packaged copy with alias writes Channel=msix and the alias path.
        selfNoAlias.AliasPath = aliasExe
        Assert.Equal(SiblingRecordOutcome.Written, SiblingRecordWriter.EnsureOwnRecord(selfNoAlias, store, env))
        Assert.Equal(aliasExe, store.Read(ShareManagerCommandTable.ProductId).Exe)
        Assert.Equal("msix", store.Read(ShareManagerCommandTable.ProductId).Channel)

        ' Finder returns the recorded copy.
        Dim finder As New SiblingFinder(env, store)
        Dim found As SiblingFindResult = finder.Find(New SiblingQuery With {
            .ProductId = ViewerCommandTable.ProductId,
            .ExeName = ViewerCommandTable.ExeName,
            .ProbeCopies = False
        })
        Assert.True(found.Found)
        Assert.Equal(liveOtherExe, found.ExePath)
        Assert.Equal(SiblingSourceKind.InstallRecord, found.Source)
    End Sub
#End If

    ''' <summary>FMSWIN-0952: a finder looks for the exe name, so each program's alias is its own exe name.</summary>
    <Theory>
    <InlineData("FastMediaSorter_LITE.exe")>
    <InlineData("FastMediaSorterCompanion.exe")>
    Public Sub StorePackageDeclaresAnExecutionAliasPerProgram(exeName As String)
        Dim manifest = System.Xml.Linq.XDocument.Parse(ConformanceSupport.TextOf("publishing\msix\AppxManifest.xml"))
        Dim app = manifest.Descendants().Single(Function(e) e.Name.LocalName = "Application" AndAlso CStr(e.Attribute("Executable")) = exeName)
        Dim declared = app.Descendants().Single(Function(e) e.Name.LocalName = "ExecutionAlias")
        Assert.Equal(exeName, CStr(declared.Attribute("Alias")))
    End Sub

    <Theory>
    <InlineData("publishing\installer\FastMediaSorter.iss")>
    <InlineData("publishing\installer\FastMediaSorterServer.iss")>
    Public Sub InstallersWriteAndRemoveBothRecordsWithTheCurrentCliVersions(relative As String)
        Dim text As String = ConformanceSupport.TextOf(relative)
        Assert.Contains("#define ViewerCliVersion """ & ViewerCommandTable.CliVersion & """", text)
        Assert.Contains("#define ShareManagerCliVersion """ & ShareManagerCommandTable.CliVersion & """", text)
        For Each id In {ViewerCommandTable.ProductId, ShareManagerCommandTable.ProductId}
            Dim key As String = "Software\SZA\Programs\" & id & """"
            Dim exeLine As String = text.Split({vbLf}, StringSplitOptions.None).
                Single(Function(l) l.Contains(key & "; ValueType: string; ValueName: ""Exe"""))
            Assert.Contains("Flags: uninsdeletekey", exeLine)
            Assert.Contains(key & "; ValueType: string; ValueName: ""Channel""; ValueData: ""installer""", text)
            Assert.Contains(key & "; ValueType: string; ValueName: ""Version""", text)
            Assert.Contains(key & "; ValueType: string; ValueName: ""ManifestVersion""", text)
        Next
    End Sub

End Class
