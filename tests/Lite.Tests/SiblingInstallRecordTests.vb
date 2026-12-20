Option Strict On

Imports System.Linq
Imports Xunit
Imports fmsl.AppCommands

''' <summary>
''' FMSWIN-0907, SIBLING-INVOCATION 0.1 rule 1: the first-start decision and the installers' record. The install and
''' uninstall run itself (section 4 installer case) is a release item on a disposable machine.
''' </summary>
Public Class SiblingInstallRecordTests

    <Fact>
    Public Sub FirstStartWritesOnlyForAStartableCopyWithoutALiveRecord()
        Const exe As String = "C:\app\FastMediaSorter_LITE.exe"
        Assert.True(SiblingInstallRecord.ShouldWriteAtFirstStart(exe, Nothing, False))
        Assert.True(SiblingInstallRecord.ShouldWriteAtFirstStart(exe, "C:\gone\FastMediaSorter_LITE.exe", False))
        Assert.False(SiblingInstallRecord.ShouldWriteAtFirstStart(exe, exe, True))
        ' A packaged copy without an execution alias has no start path.
        Assert.False(SiblingInstallRecord.ShouldWriteAtFirstStart(Nothing, Nothing, False))
    End Sub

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
        For Each id In {SiblingInstallRecord.ViewerProductId, SiblingInstallRecord.ShareManagerProductId}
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
