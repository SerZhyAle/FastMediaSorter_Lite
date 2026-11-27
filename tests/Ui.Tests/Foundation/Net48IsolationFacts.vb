Option Strict On

Imports System.IO
Imports System.Xml.Linq
Imports Xunit

<Trait("Kind", "UiScan")>
Public NotInheritable Class Net48IsolationFacts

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

End Class
