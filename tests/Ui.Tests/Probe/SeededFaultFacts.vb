Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports Sza.UiKit.Model
Imports Sza.UiKit.Probe
Imports Sza.UiKit.Shell
Imports Xunit

<Collection("UiSerial")>
<Trait("Kind", "UiKit")>
Public NotInheritable Class SeededFaultFacts

    Private Shared Sub AssertAllTwelveSeedsFire(language As String, scale As Integer)
        Sta.Run(
            Sub()
                Using SceneLanguage.Apply(language)
                    Dim host = FixtureHost.ForViewer()
                    Dim seeded = FixtureWindows.Seeded()
                    KitApp.EnsureForTest(host, New KitCatalog("fixture", {seeded}, Array.Empty(Of DialogScene)()))

                    Dim scene As New ProbeScene With {
                        .Language = language,
                        .ScalePercent = scale,
                        .Size = "default",
                        .SetId = "viewer-only"
                    }
                    Dim faultsSeeded = LayoutProbe.Check(seeded, FixtureWindows.SeededPageId, scene, host)
                    Dim faultsBlank = LayoutProbe.Check(seeded, FixtureWindows.BlankPageId, scene, host)
                    Dim all As New List(Of ProbeFault)()
                    all.AddRange(faultsSeeded)
                    all.AddRange(faultsBlank)

                    For codeNum As Integer = 1 To 12
                        Dim code As FaultCode = CType(codeNum, FaultCode)
                        Dim expectedPrefix As String = If(code = FaultCode.F7, FixtureWindows.BlankPageId, "seed_f" & codeNum.ToString())
                        Assert.True(all.Any(Function(f) f.Code = code AndAlso f.ElementId.StartsWith(expectedPrefix, StringComparison.Ordinal)),
                                    $"Expected {code} on prefix '{expectedPrefix}' ({language}@{scale}). Got:" & Environment.NewLine &
                                    String.Join(Environment.NewLine, all.Select(Function(f) f.ToString())))
                    Next
                End Using
            End Sub)
    End Sub

    <StaFact>
    Public Sub EveryCodeFiresOnItsSeed()
        AssertAllTwelveSeedsFire("ru", 100)
    End Sub

    <StaFact>
    Public Sub NoSeedFiresAnotherCode()
        Sta.Run(
            Sub()
                Using SceneLanguage.Apply("ru")
                    Dim host = FixtureHost.ForViewer()
                    Dim seeded = FixtureWindows.Seeded()
                    KitApp.EnsureForTest(host, New KitCatalog("fixture", {seeded}, Array.Empty(Of DialogScene)()))
                    Dim scene As New ProbeScene With {.Language = "ru", .ScalePercent = 100, .Size = "default", .SetId = "viewer-only"}
                    Dim faults = LayoutProbe.Check(seeded, FixtureWindows.SeededPageId, scene, host)

                    For Each f As ProbeFault In faults
                        If Not f.ElementId.StartsWith("seed_f", StringComparison.Ordinal) Then Continue For
                        Dim slash As Integer = f.ElementId.IndexOf("/"c)
                        Dim seedName As String = If(slash >= 0, f.ElementId.Substring(0, slash), f.ElementId)
                        Dim expectedCode As String = "F" & seedName.Substring("seed_f".Length)
                        Assert.True(String.Equals(f.Code.ToString(), expectedCode, StringComparison.Ordinal),
                                    $"Seed '{seedName}' fired wrong code: {f}")
                    Next
                End Using
            End Sub)
    End Sub

    <StaFact>
    Public Sub SeedsFireAt175AndInArabic()
        AssertAllTwelveSeedsFire("ru", 175)
        AssertAllTwelveSeedsFire("ar", 100)
        AssertAllTwelveSeedsFire("ar", 175)
    End Sub

    Public Shared Function CleanMatrixRows() As IEnumerable(Of Object())
        Dim rows As New List(Of Object())()
        For Each lang As String In SceneLanguage.Codes
            For Each scale As Integer In {100, 150, 175, 200}
                For Each sz As String In {"default", "minimum"}
                    rows.Add(New Object() {lang, scale, sz})
                Next
            Next
        Next
        Return rows
    End Function

    <StaTheory>
    <MemberData(NameOf(CleanMatrixRows))>
    Public Sub CleanWindowStaysClean(language As String, scale As Integer, size As String)
        Sta.Run(
            Sub()
                Using SceneLanguage.Apply(language)
                    Dim host = FixtureHost.ForViewer()
                    Dim spec = FixtureWindows.Clean(New FixtureWindows.Store())
                    KitApp.EnsureForTest(host, New KitCatalog("fixture", {spec}, Array.Empty(Of DialogScene)()))
                    Dim scene As New ProbeScene With {
                        .Language = language,
                        .ScalePercent = scale,
                        .Size = size,
                        .SetId = "viewer-only"
                    }
                    Dim faults = LayoutProbe.Check(spec, FixtureWindows.PageId, scene, host)
                    Assert.True(faults.Count = 0, String.Join(Environment.NewLine, faults.Select(Function(f) f.ToString())))
                End Using
            End Sub)
    End Sub

End Class
