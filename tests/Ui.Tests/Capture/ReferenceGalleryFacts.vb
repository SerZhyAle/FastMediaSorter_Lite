Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Diagnostics
Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Text
Imports System.Text.Json
Imports System.Text.RegularExpressions
Imports Sza.UiKit.Model
Imports Xunit

''' <summary>
''' Verifies the Stage B-1 reference gallery manifest and generator (FMSWIN-0572): every UI_STANDARD_INVENTORY row and
''' required state is covered, every live target resolves in its catalog or ProductRoutes, non-product-exe captures are
''' refused in reference mode, and family-first HTML generation includes build numbers and the notCaptured table.
''' </summary>
<Trait("Kind", "UiKit")>
Public NotInheritable Class ReferenceGalleryFacts

    Private Shared ReadOnly RequiredStates As String() = {
        "normal", "hover", "focus", "selected", "disabled",
        "absent", "off", "broken", "restricted", "empty", "loading", "error"
    }

    Private Shared Function LoadManifest() As JsonDocument
        Dim path As String = RepoRoot.Combine("scripts", "ui-standard-gallery.json")
        Assert.True(File.Exists(path), "missing scripts/ui-standard-gallery.json")
        Return JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8))
    End Function

    <Fact>
    Public Sub Manifest_covers_every_inventory_row_from_UI_STANDARD_INVENTORY()
        Dim invPath As String = RepoRoot.Combine("docs", "guides", "UI_STANDARD_INVENTORY.md")
        Dim invText As String = File.ReadAllText(invPath, Encoding.UTF8)
        Dim matches As MatchCollection = Regex.Matches(invText, "^\|\s*(UI-\d{2})\s*\|", RegexOptions.Multiline)
        Dim expectedIds As New HashSet(Of String)(StringComparer.Ordinal)
        For Each m As Match In matches
            expectedIds.Add(m.Groups(1).Value)
        Next
        Assert.Equal(54, expectedIds.Count)

        Using doc As JsonDocument = LoadManifest()
            Dim root As JsonElement = doc.RootElement
            Dim familyIds As New HashSet(Of String)(StringComparer.Ordinal)
            For Each fam As JsonElement In root.GetProperty("families").EnumerateArray()
                Dim id As String = fam.GetProperty("id").GetString()
                Assert.False(String.IsNullOrWhiteSpace(id))
                Assert.False(String.IsNullOrWhiteSpace(fam.GetProperty("title").GetString()))
                familyIds.Add(id)
            Next
            Assert.Equal(9, familyIds.Count)

            Dim actualRows As New HashSet(Of String)(StringComparer.Ordinal)
            For Each row As JsonElement In root.GetProperty("inventoryRows").EnumerateArray()
                Dim id As String = row.GetProperty("id").GetString()
                Dim fam As String = row.GetProperty("family").GetString()
                Assert.True(familyIds.Contains(fam), $"{id}: unknown family {fam}")
                Assert.False(String.IsNullOrWhiteSpace(row.GetProperty("name").GetString()), $"{id}: missing name")
                Assert.False(String.IsNullOrWhiteSpace(row.GetProperty("summary").GetString()), $"{id}: missing summary")
                actualRows.Add(id)
            Next
            Assert.True(expectedIds.SetEquals(actualRows), "manifest inventoryRows must match UI-01..UI-54")

            Dim coveredRows As New HashSet(Of String)(StringComparer.Ordinal)
            For Each t As JsonElement In root.GetProperty("targets").EnumerateArray()
                For Each r As JsonElement In t.GetProperty("rows").EnumerateArray()
                    coveredRows.Add(r.GetString())
                Next
            Next
            For Each nc As JsonElement In root.GetProperty("notCaptured").EnumerateArray()
                For Each r As JsonElement In nc.GetProperty("rows").EnumerateArray()
                    coveredRows.Add(r.GetString())
                Next
            Next

            For Each id As String In expectedIds
                Assert.True(coveredRows.Contains(id), $"{id} is referenced by neither targets nor notCaptured")
            Next
        End Using
    End Sub

    <Fact>
    Public Sub Manifest_covers_every_required_state()
        Using doc As JsonDocument = LoadManifest()
            Dim root As JsonElement = doc.RootElement
            Dim covered As New HashSet(Of String)(StringComparer.Ordinal)
            If root.GetProperty("targets").GetArrayLength() > 0 Then
                covered.Add("normal")
            End If
            For Each t As JsonElement In root.GetProperty("targets").EnumerateArray()
                Dim statesProp As JsonElement = Nothing
                If t.TryGetProperty("states", statesProp) Then
                    For Each st As JsonElement In statesProp.EnumerateArray()
                        covered.Add(st.GetString())
                    Next
                End If
            Next
            For Each nc As JsonElement In root.GetProperty("notCaptured").EnumerateArray()
                Dim reason As String = nc.GetProperty("reason").GetString()
                Assert.False(String.IsNullOrWhiteSpace(reason), "every notCaptured entry requires a reason")
                For Each st As JsonElement In nc.GetProperty("states").EnumerateArray()
                    covered.Add(st.GetString())
                Next
            Next
            For Each reqState As String In RequiredStates
                Assert.True(covered.Contains(reqState), $"state '{reqState}' is missing from targets/notCaptured")
            Next
        End Using
    End Sub

    <Fact>
    Public Sub Every_manifest_target_exists_in_live_catalog_and_has_a_product_route()
        Dim viewer As KitCatalog = Catalogs.Build(Catalogs.Viewer, "default")
        Dim manager As KitCatalog = Catalogs.Build(Catalogs.Manager, "default")

        Using doc As JsonDocument = LoadManifest()
            For Each target As JsonElement In doc.RootElement.GetProperty("targets").EnumerateArray()
                Dim windowId As String = target.GetProperty("window").GetString()
                Dim entryId As String = target.GetProperty("entry").GetString()
                Dim kind As String = target.GetProperty("kind").GetString()
                Dim stateProp As JsonElement = Nothing
                Dim targetState As String = If(target.TryGetProperty("state", stateProp), stateProp.GetString(), "default")

                If String.Equals(kind, "dialog", StringComparison.Ordinal) Then
                    Dim route As ProductRoute = ProductRoute.Find(windowId, entryId, targetState, isDialog:=True)
                    Assert.True(route IsNot Nothing, $"dialog {windowId}/{entryId} ({targetState}) has no ProductRoute")
                    Dim progProp As JsonElement = Nothing
                    Dim prog As String = If(target.TryGetProperty("program", progProp),
                                            progProp.GetString(),
                                            Catalogs.ProgramOfDialog(windowId, entryId))
                    Dim cat As KitCatalog = If(prog = Catalogs.Viewer, viewer, manager)
                    Assert.Contains(cat.Dialogs,
                                    Function(d) d IsNot Nothing AndAlso
                                                String.Equals(d.WindowId, windowId, StringComparison.Ordinal) AndAlso
                                                String.Equals(d.Id, entryId, StringComparison.Ordinal))
                ElseIf String.Equals(kind, "page", StringComparison.Ordinal) Then
                    Dim prog As String = Catalogs.ProgramOf(windowId)
                    Dim isManager As Boolean = String.Equals(prog, Catalogs.Manager, StringComparison.Ordinal)
                    Dim hasCli As Boolean = ShownCapture.ProductArguments(windowId, entryId, isManager, False) IsNot Nothing
                    Dim hasRoute As Boolean = ProductRoute.Find(windowId, entryId, targetState, isDialog:=False) IsNot Nothing
                    Assert.True(hasCli OrElse hasRoute,
                                $"page {windowId}/{entryId} ({targetState}) has neither CLI launch arguments nor ProductRoute")
                    Dim cat As KitCatalog = If(isManager, manager, viewer)
                    Dim spec As WindowSpec = cat.Find(windowId)
                    Assert.True(spec IsNot Nothing, $"window {windowId} not found in catalog")
                    Dim pages = ModelWalk.Pages(spec.Tree?.Invoke())
                    Assert.Contains(pages, Function(p) p IsNot Nothing AndAlso String.Equals(p.Id, entryId, StringComparison.Ordinal))
                ElseIf String.Equals(kind, "surface", StringComparison.Ordinal) Then
                    Dim route As ProductRoute = ProductRoute.Find(windowId, entryId, targetState, isDialog:=False)
                    Assert.True(route IsNot Nothing, $"surface {windowId}/{entryId} ({targetState}) has no ProductRoute")
                Else
                    Assert.Fail($"unknown target kind '{kind}' on {windowId}/{entryId}")
                End If
            Next
        End Using
    End Sub

    <Fact>
    Public Sub Manifest_covers_newly_captured_inventory_rows_and_all_seven_kit_windows()
        Using doc As JsonDocument = LoadManifest()
            Dim targetRows As New HashSet(Of String)(StringComparer.Ordinal)
            Dim targetWindows As New HashSet(Of String)(StringComparer.Ordinal)
            For Each target As JsonElement In doc.RootElement.GetProperty("targets").EnumerateArray()
                targetWindows.Add(target.GetProperty("window").GetString())
                For Each r As JsonElement In target.GetProperty("rows").EnumerateArray()
                    targetRows.Add(r.GetString())
                Next
            Next

            For Each newlyCaptured As String In {"UI-05", "UI-19", "UI-29", "UI-33", "UI-45"}
                Assert.True(targetRows.Contains(newlyCaptured), $"expected live target coverage for {newlyCaptured}")
            Next
            Assert.True(targetRows.Count >= 52, $"expected at least 52 live inventory rows, got {targetRows.Count}")
            For Each expectedWindow As String In {"settings", "files", "editor", "share-main", "scheduled-manager", "scheduled-history", "exchange-server", "viewer"}
                Assert.True(targetWindows.Contains(expectedWindow), $"expected live target for window {expectedWindow}")
            Next
        End Using
    End Sub

    <Fact>
    Public Sub Build_UiGallery_refuses_non_product_captures_in_reference_mode()
        Dim dir As String = Path.Combine(Path.GetTempPath(), "fms-ref-gallery-refuse-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(dir)
        Try
            WriteDummyCapture(dir, "settings__general__default__viewer-only__ru__light__100__compact.png", "test-host", "")
            Dim res = RunGalleryScript(dir, useReference:=True)
            Assert.Equal(1, res.ExitCode)
            Assert.Contains("product-exe", res.Output)
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub Build_UiGallery_renders_family_first_reference_gallery_with_build_number_and_not_captured()
        Dim dir As String = Path.Combine(Path.GetTempPath(), "fms-ref-gallery-ok-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(dir)
        Try
            WriteDummyCapture(dir, "settings__general__default__live__ru__light__100__compact.png", "product-exe", "26.12.3.1130")
            WriteDummyCapture(dir, "settings__resources__menu-open__live__ru__light__100__compact.png", "product-exe", "26.12.3.1130")
            WriteDummyCapture(dir, "viewer__floating-chrome__default__live__ru__light__100__compact.png", "product-exe", "26.12.3.1130")
            WriteDummyCapture(dir, "share-main__overview__default__live__ar__dark__175__compact.png", "product-exe", "26.12.3.1130")

            Dim res = RunGalleryScript(dir, useReference:=True)
            Assert.Equal(0, res.ExitCode)

            Dim htmlPath As String = Path.Combine(dir, "index.html")
            Assert.True(File.Exists(htmlPath), "index.html was not generated")
            Dim html As String = File.ReadAllText(htmlPath, Encoding.UTF8)
            Assert.Contains("""enabled"":true", html)
            Assert.Contains("UI-01", html)
            Assert.Contains("UI-33", html)
            Assert.Contains("UI-45", html)
            Assert.Contains("26.12.3.1130", html)
            Assert.Contains("notCaptured", html)
            Assert.Contains("По семействам контролов", html)
            Assert.Contains("По окнам", html)
            Assert.DoesNotContain("max-width", html)
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub Build_UiGallery_legacy_mode_still_passes_without_reference_manifest()
        Dim dir As String = Path.Combine(Path.GetTempPath(), "fms-ref-gallery-legacy-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(dir)
        Try
            WriteDummyCapture(dir, "settings__general__default__viewer-only__ru__light__100__compact.png", "test-host", "")
            Dim res = RunGalleryScript(dir, useReference:=False)
            Assert.Equal(0, res.ExitCode)
            Dim html As String = File.ReadAllText(Path.Combine(dir, "index.html"), Encoding.UTF8)
            Assert.Contains("""enabled"":false", html)
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        End Try
    End Sub

    Private Shared Sub WriteDummyCapture(dir As String, pngName As String, hostKind As String, buildNumber As String)
        Dim pngPath As String = Path.Combine(dir, pngName)
        Using bmp As New Bitmap(1, 1)
            bmp.SetPixel(0, 0, Color.White)
            bmp.Save(pngPath, ImageFormat.Png)
        End Using
        Dim sidecarPath As String = Path.ChangeExtension(pngPath, ".json")
        Dim payload As New Dictionary(Of String, Object) From {
            {"host", hostKind},
            {"build", buildNumber}
        }
        File.WriteAllText(sidecarPath, JsonSerializer.Serialize(payload), New UTF8Encoding(False))
    End Sub

    Private Shared Function RunGalleryScript(dir As String, useReference As Boolean) As (ExitCode As Integer, Output As String)
        Dim scriptPath As String = RepoRoot.Combine("scripts", "Build-UiGallery.ps1")
        Dim psi As New ProcessStartInfo("pwsh") With {
            .UseShellExecute = False,
            .RedirectStandardOutput = True,
            .RedirectStandardError = True,
            .CreateNoWindow = True,
            .WorkingDirectory = RepoRoot.Combine()
        }
        psi.ArgumentList.Add("-NoProfile")
        psi.ArgumentList.Add("-File")
        psi.ArgumentList.Add(scriptPath)
        psi.ArgumentList.Add("-Dir")
        psi.ArgumentList.Add(dir)
        If useReference Then
            psi.ArgumentList.Add("-ReferenceManifest")
            psi.ArgumentList.Add(RepoRoot.Combine("scripts", "ui-standard-gallery.json"))
        End If
        Using proc As Process = Process.Start(psi)
            Dim stdout As String = proc.StandardOutput.ReadToEnd()
            Dim stderr As String = proc.StandardError.ReadToEnd()
            proc.WaitForExit(15000)
            Return (proc.ExitCode, stdout & Environment.NewLine & stderr)
        End Using
    End Function

End Class
