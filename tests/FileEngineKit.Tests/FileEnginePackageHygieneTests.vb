Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.IO.Compression
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Xml
Imports Xunit

''' <summary>
''' WINDOWS-FILE-ENGINE v0.1 conformance case E6 (package hygiene):
''' verifies Sza.FileEngineKit multi-targeting, MIT licence, zero WinForms/WPF or external/copyleft
''' dependencies, pack-script contract, and .nupkg + .sha256 sidecar verification.
''' </summary>
Public NotInheritable Class FileEnginePackageHygieneTests

    Private Const ExpectedPackageId As String = "Sza.FileEngineKit"
    Private Const ExpectedVersion As String = "26.1228.2358"
    Private Const ExpectedPackageFileName As String = "Sza.FileEngineKit.26.1228.2358.nupkg"

    Private Shared Function FindRepositoryRoot() As String
        Dim dir As New DirectoryInfo(AppContext.BaseDirectory)
        While dir IsNot Nothing
            Dim projectPath As String = Path.Combine(dir.FullName, "src", "FileEngineKit", "Sza.FileEngineKit.vbproj")
            Dim licensePath As String = Path.Combine(dir.FullName, "LICENSE")
            If File.Exists(projectPath) AndAlso File.Exists(licensePath) Then
                Return dir.FullName
            End If
            dir = dir.Parent
        End While
        Throw New InvalidOperationException("Repository root containing src/FileEngineKit/Sza.FileEngineKit.vbproj and LICENSE was not found.")
    End Function

    Private Shared Function ComputeSha256Hex(filePath As String) As String
        Using sha As SHA256 = SHA256.Create()
            Using stream As FileStream = File.OpenRead(filePath)
                Dim digest As Byte() = sha.ComputeHash(stream)
                Return BitConverter.ToString(digest).Replace("-", "").ToLowerInvariant()
            End Using
        End Using
    End Function

    Private Shared Function ValidateNupkgE6(nupkgPath As String, sha256Path As String, expectedVer As String) As List(Of String)
        Dim problems As New List(Of String)()
        Dim nupkgName As String = Path.GetFileName(nupkgPath)

        If Not File.Exists(nupkgPath) Then
            problems.Add("Package file is missing: " & nupkgPath)
            Return problems
        End If

        Dim actualHash As String = ComputeSha256Hex(nupkgPath)
        If Not File.Exists(sha256Path) Then
            problems.Add("Sidecar file is missing: " & sha256Path)
        Else
            Dim shaRaw As String = File.ReadAllText(sha256Path, Encoding.UTF8)
            Dim shaMatch As Match = Regex.Match(shaRaw, "\A([0-9a-f]{64})  ([^\r\n]+)\n\z")
            If Not shaMatch.Success Then
                problems.Add("Sidecar format does not match '<64-hex>  <filename>\n'.")
            Else
                If Not String.Equals(shaMatch.Groups(2).Value, nupkgName, StringComparison.Ordinal) Then
                    problems.Add("Sidecar filename mismatch: '" & shaMatch.Groups(2).Value & "' != '" & nupkgName & "'.")
                End If
                If Not String.Equals(shaMatch.Groups(1).Value, actualHash, StringComparison.Ordinal) Then
                    problems.Add("Sidecar SHA-256 mismatch.")
                End If
            End If
        End If

        Dim entryPaths As New List(Of String)()
        Dim nuspecEntry As ZipArchiveEntry = Nothing
        Dim licenceEntry As ZipArchiveEntry = Nothing

        Using stream As FileStream = File.OpenRead(nupkgPath)
            Using archive As New ZipArchive(stream, ZipArchiveMode.Read, leaveOpen:=False)
                For Each entry As ZipArchiveEntry In archive.Entries
                    Dim normalized As String = entry.FullName.Replace("\"c, "/"c)
                    If normalized.EndsWith("/", StringComparison.Ordinal) Then Continue For
                    entryPaths.Add(normalized)
                    If nuspecEntry Is Nothing AndAlso normalized.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase) Then
                        nuspecEntry = entry
                    End If
                    If licenceEntry Is Nothing AndAlso String.Equals(normalized, "LICENSE.txt", StringComparison.Ordinal) Then
                        licenceEntry = entry
                    End If
                Next

                If nuspecEntry Is Nothing Then
                    problems.Add("No .nuspec entry inside the package.")
                Else
                    Dim nuspecText As String
                    Using sr As New StreamReader(nuspecEntry.Open(), Encoding.UTF8)
                        nuspecText = sr.ReadToEnd()
                    End Using
                    Dim nuspec As New XmlDocument()
                    nuspec.LoadXml(nuspecText)

                    Dim idNodes As XmlNodeList = nuspec.GetElementsByTagName("id")
                    Dim idValue As String = If(idNodes.Count > 0, idNodes(0).InnerText, "")
                    If Not String.Equals(idValue, ExpectedPackageId, StringComparison.Ordinal) Then
                        problems.Add("Nuspec id is '" & idValue & "'.")
                    End If

                    Dim verNodes As XmlNodeList = nuspec.GetElementsByTagName("version")
                    Dim verValue As String = If(verNodes.Count > 0, verNodes(0).InnerText, "")
                    If Not String.Equals(verValue, expectedVer, StringComparison.Ordinal) Then
                        problems.Add("Nuspec version is '" & verValue & "', expected '" & expectedVer & "'.")
                    End If

                    Dim licenseNodes As XmlNodeList = nuspec.GetElementsByTagName("license")
                    If licenseNodes.Count = 0 Then
                        problems.Add("Nuspec license element is missing.")
                    Else
                        Dim licEl As XmlElement = TryCast(licenseNodes(0), XmlElement)
                        Dim licText As String = If(licEl IsNot Nothing, licEl.InnerText, "")
                        Dim licType As String = If(licEl IsNot Nothing, licEl.GetAttribute("type"), "")
                        If Not String.Equals(licText, "MIT", StringComparison.Ordinal) Then
                            problems.Add("Nuspec license expression is '" & licText & "'.")
                        ElseIf Not String.IsNullOrEmpty(licType) AndAlso Not String.Equals(licType, "expression", StringComparison.Ordinal) Then
                            problems.Add("Nuspec license type is '" & licType & "', expected 'expression'.")
                        End If
                    End If

                    For Each frNode As XmlNode In nuspec.GetElementsByTagName("frameworkReference")
                        Dim frEl As XmlElement = TryCast(frNode, XmlElement)
                        Dim frName As String = If(frEl IsNot Nothing, frEl.GetAttribute("name"), "")
                        problems.Add("Unexpected frameworkReference '" & frName & "'.")
                    Next

                    For Each faNode As XmlNode In nuspec.GetElementsByTagName("frameworkAssembly")
                        Dim faEl As XmlElement = TryCast(faNode, XmlElement)
                        Dim faName As String = If(faEl IsNot Nothing, faEl.GetAttribute("assemblyName"), "")
                        If String.Equals(faName, "System.Web.Extensions", StringComparison.OrdinalIgnoreCase) Then Continue For
                        problems.Add("Unexpected frameworkAssembly '" & faName & "'.")
                    Next

                    For Each depNode As XmlNode In nuspec.GetElementsByTagName("dependency")
                        Dim depEl As XmlElement = TryCast(depNode, XmlElement)
                        Dim depId As String = If(depEl IsNot Nothing, depEl.GetAttribute("id"), "")
                        Dim depVer As String = If(depEl IsNot Nothing, depEl.GetAttribute("version"), "")
                        problems.Add("Unexpected external dependency '" & depId & "' (" & depVer & ").")
                    Next
                End If

                If licenceEntry Is Nothing Then
                    problems.Add("LICENSE.txt is missing inside the package.")
                Else
                    Dim licContent As String
                    Using sr As New StreamReader(licenceEntry.Open(), Encoding.UTF8)
                        licContent = sr.ReadToEnd()
                    End Using
                    If Not licContent.StartsWith("MIT License", StringComparison.Ordinal) Then
                        problems.Add("Packed LICENSE.txt does not start with 'MIT License'.")
                    End If
                End If
            End Using
        End Using

        Dim requiredPatterns As String() = New String() {
            "^lib/net48/Sza\.FileEngineKit\.dll$",
            "^lib/net8\.0-windows[^/]*/Sza\.FileEngineKit\.dll$",
            "^lib/net10\.0-windows[^/]*/Sza\.FileEngineKit\.dll$"
        }
        For Each pat As String In requiredPatterns
            Dim found As Boolean = False
            For Each entryPath As String In entryPaths
                If Regex.IsMatch(entryPath, pat) Then
                    found = True
                    Exit For
                End If
            Next
            If Not found Then
                problems.Add("Missing required TFM assembly matching '" & pat & "'.")
            End If
        Next

        Return problems
    End Function

    Private Shared Sub WriteZipEntry(archive As ZipArchive, entryName As String, content As String)
        Dim entry As ZipArchiveEntry = archive.CreateEntry(entryName)
        Using writer As New StreamWriter(entry.Open(), New UTF8Encoding(False))
            writer.Write(content)
        End Using
    End Sub

    Private Shared Function BuildNuspec(
        Optional id As String = ExpectedPackageId,
        Optional version As String = ExpectedVersion,
        Optional licenseXml As String = "<license type=""expression"">MIT</license>",
        Optional extraMetadata As String = ""
    ) As String
        Return "<?xml version=""1.0"" encoding=""utf-8""?>" &
               "<package xmlns=""http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd"">" &
               "<metadata>" &
               "<id>" & id & "</id>" &
               "<version>" & version & "</version>" &
               "<authors>SZA</authors>" &
               "<description>Test package</description>" &
               licenseXml &
               extraMetadata &
               "</metadata>" &
               "</package>"
    End Function

    Private Shared Sub CreateSyntheticPackage(
        nupkgPath As String,
        nuspecXml As String,
        licenceText As String,
        includeNet48 As Boolean,
        includeNet8 As Boolean,
        includeNet10 As Boolean
    )
        Using fs As New FileStream(nupkgPath, FileMode.Create, FileAccess.Write)
            Using archive As New ZipArchive(fs, ZipArchiveMode.Create, leaveOpen:=False)
                WriteZipEntry(archive, "Sza.FileEngineKit.nuspec", nuspecXml)
                WriteZipEntry(archive, "LICENSE.txt", licenceText)
                If includeNet48 Then WriteZipEntry(archive, "lib/net48/Sza.FileEngineKit.dll", "net48-placeholder")
                If includeNet8 Then WriteZipEntry(archive, "lib/net8.0-windows7.0/Sza.FileEngineKit.dll", "net8-placeholder")
                If includeNet10 Then WriteZipEntry(archive, "lib/net10.0-windows7.0/Sza.FileEngineKit.dll", "net10-placeholder")
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub ProjectFileSatisfiesE6MultiTargetingLicenseAndZeroUiOrExternalDependencies()
        Dim root As String = FindRepositoryRoot()
        Dim projectPath As String = Path.Combine(root, "src", "FileEngineKit", "Sza.FileEngineKit.vbproj")
        Dim licensePath As String = Path.Combine(root, "LICENSE")

        Dim doc As New XmlDocument()
        doc.Load(projectPath)

        Dim tfmNodes As XmlNodeList = doc.GetElementsByTagName("TargetFrameworks")
        Assert.Equal(1, tfmNodes.Count)
        Dim tfms As String() = tfmNodes(0).InnerText.Split(New Char() {";"c}, StringSplitOptions.RemoveEmptyEntries)
        Assert.Contains("net48", tfms)
        Assert.Contains("net8.0-windows", tfms)
        Assert.Contains("net10.0-windows", tfms)
        Assert.Equal(3, tfms.Length)

        Assert.Equal(ExpectedPackageId, doc.GetElementsByTagName("PackageId")(0).InnerText)
        Assert.Equal(ExpectedPackageId, doc.GetElementsByTagName("AssemblyName")(0).InnerText)
        Assert.Equal(ExpectedVersion, doc.GetElementsByTagName("Version")(0).InnerText)
        Assert.Equal("MIT", doc.GetElementsByTagName("PackageLicenseExpression")(0).InnerText)

        Assert.Equal(0, doc.GetElementsByTagName("UseWindowsForms").Count)
        Assert.Equal(0, doc.GetElementsByTagName("UseWPF").Count)
        Assert.Equal(0, doc.GetElementsByTagName("FrameworkReference").Count)
        Assert.Equal(0, doc.GetElementsByTagName("PackageReference").Count)

        For Each refNode As XmlNode In doc.GetElementsByTagName("Reference")
            Dim refEl As XmlElement = TryCast(refNode, XmlElement)
            Dim includeName As String = If(refEl IsNot Nothing, refEl.GetAttribute("Include"), "")
            Assert.Equal("System.Web.Extensions", includeName)
        Next

        Dim packsLicense As Boolean = False
        For Each noneNode As XmlNode In doc.GetElementsByTagName("None")
            Dim noneEl As XmlElement = TryCast(noneNode, XmlElement)
            If noneEl Is Nothing Then Continue For
            Dim inc As String = noneEl.GetAttribute("Include")
            Dim pack As String = noneEl.GetAttribute("Pack")
            Dim pkgPath As String = noneEl.GetAttribute("PackagePath")
            If String.Equals(inc, "..\..\dist\nuget\LICENSE.txt", StringComparison.OrdinalIgnoreCase) AndAlso
               String.Equals(pack, "true", StringComparison.OrdinalIgnoreCase) AndAlso
               String.Equals(pkgPath, "LICENSE.txt", StringComparison.Ordinal) Then
                packsLicense = True
            End If
        Next
        Assert.True(packsLicense, "Project must pack ..\..\dist\nuget\LICENSE.txt as LICENSE.txt.")

        Dim rootLicenseText As String = File.ReadAllText(licensePath, Encoding.UTF8)
        Assert.StartsWith("MIT License", rootLicenseText, StringComparison.Ordinal)
    End Sub

    <Fact>
    Public Sub LibrarySourcesContainNoWinFormsWpfOrFileDoServReferences()
        Dim root As String = FindRepositoryRoot()
        Dim srcDir As String = Path.Combine(root, "src", "FileEngineKit")
        Dim forbidden As String() = New String() {
            "System.Windows.Forms",
            "PresentationFramework",
            "PresentationCore",
            "UseWindowsForms",
            "UseWPF",
            "filedoserv",
            "servwire"
        }

        Dim checkedFiles As Integer = 0
        For Each filePath As String In Directory.EnumerateFiles(srcDir, "*.vb", SearchOption.AllDirectories)
            Dim rel As String = filePath.Substring(srcDir.Length).Replace("\"c, "/"c)
            If rel.IndexOf("/bin/", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
               rel.IndexOf("/obj/", StringComparison.OrdinalIgnoreCase) >= 0 Then
                Continue For
            End If
            checkedFiles += 1
            Dim content As String = File.ReadAllText(filePath, Encoding.UTF8)
            For Each token As String In forbidden
                Assert.True(
                    content.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0,
                    "Forbidden token '" & token & "' found in " & rel)
            Next
        Next
        Assert.True(checkedFiles > 0, "Expected at least one VB source file in src/FileEngineKit.")
    End Sub

    <Fact>
    Public Sub PackScriptExistsAndDeclaresRequiredE6VerificationSteps()
        Dim root As String = FindRepositoryRoot()
        Dim scriptPath As String = Path.Combine(root, "scripts", "Pack-FileEngineKit.ps1")
        Assert.True(File.Exists(scriptPath), "scripts/Pack-FileEngineKit.ps1 must exist.")

        Dim text As String = File.ReadAllText(scriptPath, Encoding.UTF8)
        Dim requiredTokens As String() = New String() {
            "FileDoCli.ps1",
            "Sza.FileEngineKit.vbproj",
            "LICENSE.txt",
            ".sha256",
            "MIT License",
            "lib/net48",
            "lib/net8.0-windows",
            "lib/net10.0-windows",
            "frameworkReference",
            "dependency",
            "sza.fileenginekit"
        }
        For Each token As String In requiredTokens
            Assert.True(
                text.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0,
                "Pack-FileEngineKit.ps1 is missing expected token '" & token & "'.")
        Next
    End Sub

    <Fact>
    Public Sub ValidateNupkgE6AcceptsCleanMultiTargetedMitPackageAndSidecar()
        Dim tempDir As String = Path.Combine(Path.GetTempPath(), "fms-e6-ok-" & Guid.NewGuid().ToString("N").Substring(0, 8))
        Directory.CreateDirectory(tempDir)
        Try
            Dim nupkgPath As String = Path.Combine(tempDir, ExpectedPackageFileName)
            Dim shaPath As String = nupkgPath & ".sha256"
            Dim extra As String = "<frameworkAssemblies><frameworkAssembly assemblyName=""System.Web.Extensions"" targetFramework="".NETFramework4.8"" /></frameworkAssemblies>"
            CreateSyntheticPackage(nupkgPath, BuildNuspec(extraMetadata:=extra), "MIT License" & vbLf & "Test", True, True, True)
            Dim hash As String = ComputeSha256Hex(nupkgPath)
            File.WriteAllText(shaPath, hash & "  " & ExpectedPackageFileName & vbLf, New UTF8Encoding(False))

            Dim problems As List(Of String) = ValidateNupkgE6(nupkgPath, shaPath, ExpectedVersion)
            Assert.Empty(problems)
        Finally
            If Directory.Exists(tempDir) Then Directory.Delete(tempDir, recursive:=True)
        End Try
    End Sub

    <Fact>
    Public Sub ValidateNupkgE6RejectsCorruptSidecarMissingTfmUiRefAndExternalDependency()
        Dim tempDir As String = Path.Combine(Path.GetTempPath(), "fms-e6-bad-" & Guid.NewGuid().ToString("N").Substring(0, 8))
        Directory.CreateDirectory(tempDir)
        Try
            Dim cases As New List(Of Action(Of String, String))() From {
                Sub(pkg, sha)
                    CreateSyntheticPackage(pkg, BuildNuspec(), "MIT License", True, True, True)
                    File.WriteAllText(sha, New String("0"c, 64) & "  " & ExpectedPackageFileName & vbLf, New UTF8Encoding(False))
                End Sub,
                Sub(pkg, sha)
                    CreateSyntheticPackage(pkg, BuildNuspec(), "MIT License", True, True, True)
                    File.WriteAllText(sha, ComputeSha256Hex(pkg) & "  other.nupkg" & vbLf, New UTF8Encoding(False))
                End Sub,
                Sub(pkg, sha)
                    CreateSyntheticPackage(pkg, BuildNuspec(licenseXml:="<license type=""expression"">GPL-3.0-only</license>"), "MIT License", True, True, True)
                    File.WriteAllText(sha, ComputeSha256Hex(pkg) & "  " & ExpectedPackageFileName & vbLf, New UTF8Encoding(False))
                End Sub,
                Sub(pkg, sha)
                    CreateSyntheticPackage(pkg, BuildNuspec(), "GNU GPL v3", True, True, True)
                    File.WriteAllText(sha, ComputeSha256Hex(pkg) & "  " & ExpectedPackageFileName & vbLf, New UTF8Encoding(False))
                End Sub,
                Sub(pkg, sha)
                    CreateSyntheticPackage(pkg, BuildNuspec(), "MIT License", True, False, True)
                    File.WriteAllText(sha, ComputeSha256Hex(pkg) & "  " & ExpectedPackageFileName & vbLf, New UTF8Encoding(False))
                End Sub,
                Sub(pkg, sha)
                    Dim extra As String = "<frameworkReferences><group targetFramework=""net10.0-windows7.0""><frameworkReference name=""Microsoft.WindowsDesktop.App.WindowsForms"" /></group></frameworkReferences>"
                    CreateSyntheticPackage(pkg, BuildNuspec(extraMetadata:=extra), "MIT License", True, True, True)
                    File.WriteAllText(sha, ComputeSha256Hex(pkg) & "  " & ExpectedPackageFileName & vbLf, New UTF8Encoding(False))
                End Sub,
                Sub(pkg, sha)
                    Dim extra As String = "<frameworkAssemblies><frameworkAssembly assemblyName=""System.Windows.Forms"" targetFramework="".NETFramework4.8"" /></frameworkAssemblies>"
                    CreateSyntheticPackage(pkg, BuildNuspec(extraMetadata:=extra), "MIT License", True, True, True)
                    File.WriteAllText(sha, ComputeSha256Hex(pkg) & "  " & ExpectedPackageFileName & vbLf, New UTF8Encoding(False))
                End Sub,
                Sub(pkg, sha)
                    Dim extra As String = "<dependencies><group targetFramework=""net10.0-windows7.0""><dependency id=""SomeCopyleftPkg"" version=""1.0.0"" /></group></dependencies>"
                    CreateSyntheticPackage(pkg, BuildNuspec(extraMetadata:=extra), "MIT License", True, True, True)
                    File.WriteAllText(sha, ComputeSha256Hex(pkg) & "  " & ExpectedPackageFileName & vbLf, New UTF8Encoding(False))
                End Sub
            }

            For i As Integer = 0 To cases.Count - 1
                Dim caseDir As String = Path.Combine(tempDir, "case-" & i.ToString())
                Directory.CreateDirectory(caseDir)
                Dim nupkgPath As String = Path.Combine(caseDir, ExpectedPackageFileName)
                Dim shaPath As String = nupkgPath & ".sha256"
                cases(i)(nupkgPath, shaPath)
                Dim problems As List(Of String) = ValidateNupkgE6(nupkgPath, shaPath, ExpectedVersion)
                Assert.True(problems.Count > 0, "Negative E6 case " & i.ToString() & " should have failed verification.")
            Next
        Finally
            If Directory.Exists(tempDir) Then Directory.Delete(tempDir, recursive:=True)
        End Try
    End Sub

    <Fact>
    Public Sub LocalFeedPackagePassesE6WhenPresent()
        Dim root As String = FindRepositoryRoot()
        Dim nupkgPath As String = Path.Combine(root, "dist", "nuget", ExpectedPackageFileName)
        If File.Exists(nupkgPath) Then
            Dim shaPath As String = nupkgPath & ".sha256"
            Assert.True(File.Exists(shaPath), "Expected .sha256 sidecar beside packed " & ExpectedPackageFileName)
            Dim problems As List(Of String) = ValidateNupkgE6(nupkgPath, shaPath, ExpectedVersion)
            Assert.True(problems.Count = 0, String.Join("; ", problems))
        Else
            Dim projectPath As String = Path.Combine(root, "src", "FileEngineKit", "Sza.FileEngineKit.vbproj")
            Assert.True(File.Exists(projectPath))
        End If
    End Sub

End Class
