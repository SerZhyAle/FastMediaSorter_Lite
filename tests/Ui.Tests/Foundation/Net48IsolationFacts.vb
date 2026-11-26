Option Strict On

Imports System.IO
Imports System.Text.RegularExpressions
Imports System.Xml.Linq
Imports Xunit

<Trait("Kind", "UiScan")>
Public NotInheritable Class Net48IsolationFacts

    <Fact>
    Public Sub The_net48_project_names_no_kit_path()
        Dim root As String = HostTypeFacts.FindRepoRoot()
        Dim projPath As String = Path.Combine(root, "src", "FastMediaSorter.vbproj")
        Dim content As String = File.ReadAllText(projPath)

        ' Pre-existing net48 WIC image decoding references PresentationCore and WindowsBase;
        ' WPF UI framework assemblies and UseWPF must never be added to the net48 project.
        For Each forbidden As String In {"PresentationFramework", "System.Xaml", "UseWPF", "Fms.UiKit"}
            Assert.DoesNotContain(forbidden, content, StringComparison.OrdinalIgnoreCase)
        Next

        Dim doc As XDocument = XDocument.Parse(content)
        For Each attr As XAttribute In doc.Descendants().Attributes("Include")
            Dim v As String = attr.Value
            Assert.DoesNotContain("UiKit", v, StringComparison.OrdinalIgnoreCase)
            Assert.DoesNotContain("UiKitHost", v, StringComparison.OrdinalIgnoreCase)
            Assert.False(v.StartsWith("Ui\", StringComparison.OrdinalIgnoreCase) OrElse
                         v.StartsWith("Ui/", StringComparison.OrdinalIgnoreCase),
                         "Forbidden net48 include: " & v)
        Next
    End Sub

    <Fact>
    Public Sub Every_adapter_file_is_a_whole_file_modern_seam()
        Dim root As String = HostTypeFacts.FindRepoRoot()
        Dim dirs As String() = {
            Path.Combine(root, "src", "UiKitHost"),
            Path.Combine(root, "src", "Ui")
        }
        Dim checkedCount As Integer = 0
        For Each d As String In dirs
            If Not Directory.Exists(d) Then Continue For
            For Each f As String In Directory.GetFiles(d, "*.vb", SearchOption.AllDirectories)
                checkedCount += 1
                Dim nonEmpty As String() = File.ReadAllLines(f).
                    Select(Function(line) line.Trim()).
                    Where(Function(line) line.Length > 0).
                    ToArray()
                Assert.NotEmpty(nonEmpty)
                Assert.Equal("#If Not NETFRAMEWORK Then", nonEmpty(0))
                Assert.Equal("#End If", nonEmpty(nonEmpty.Length - 1))
            Next
        Next
        Assert.True(checkedCount > 0, "Expected at least one adapter file to check.")
    End Sub

    <Fact>
    Public Sub Lite_tests_link_no_kit_source()
        Dim root As String = HostTypeFacts.FindRepoRoot()
        Dim projPath As String = Path.Combine(root, "tests", "Lite.Tests", "Lite.Tests.vbproj")
        Dim doc As XDocument = XDocument.Parse(File.ReadAllText(projPath))
        For Each attr As XAttribute In doc.Descendants().Attributes("Include")
            Dim v As String = attr.Value
            Assert.DoesNotContain("UiKit", v, StringComparison.OrdinalIgnoreCase)
            Assert.DoesNotContain("UiKitHost", v, StringComparison.OrdinalIgnoreCase)
            Assert.DoesNotContain("\Ui\", v, StringComparison.OrdinalIgnoreCase)
            Assert.DoesNotContain("/Ui/", v, StringComparison.OrdinalIgnoreCase)
        Next
    End Sub

    <Fact>
    Public Sub Kit_xaml_has_no_class_no_colour_no_text()
        Dim root As String = HostTypeFacts.FindRepoRoot()
        Dim kitDir As String = Path.Combine(root, "src", "UiKit")
        Dim spikePrefix As String = Path.Combine(kitDir, "Spike") & Path.DirectorySeparatorChar
        Dim colorRx As New Regex("#[0-9A-Fa-f]{6}\b")
        Dim textAttrRx As New Regex("\b(?:Text|Content)\s*=\s*""[^""]*[A-Za-zА-Яа-яЁё][^""]*""")
        Dim xamlFiles As String() = Directory.GetFiles(kitDir, "*.xaml", SearchOption.AllDirectories).
            Where(Function(p) Not p.StartsWith(spikePrefix, StringComparison.OrdinalIgnoreCase)).
            ToArray()
        Assert.NotEmpty(xamlFiles)
        For Each f As String In xamlFiles
            Dim content As String = File.ReadAllText(f)
            Assert.DoesNotContain("x:Class", content, StringComparison.OrdinalIgnoreCase)
            Assert.False(colorRx.IsMatch(content), "Hardcoded colour literal in " & f)
            Assert.False(textAttrRx.IsMatch(content), "Hardcoded Text/Content attribute in " & f)
        Next
    End Sub

End Class
