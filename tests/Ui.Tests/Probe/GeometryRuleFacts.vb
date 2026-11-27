Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports Fms.UiKit.Model
Imports Fms.UiKit.Probe
Imports Fms.UiKit.Shell
Imports Xunit

<Collection("UiSerial")>
<Trait("Kind", "UiKit")>
Public NotInheritable Class GeometryRuleFacts

    Public Shared Function LanguageCodes() As IEnumerable(Of Object())
        Return SceneLanguage.Codes.Select(Function(c) New Object() {c})
    End Function

    <StaTheory>
    <MemberData(NameOf(LanguageCodes))>
    Public Sub CleanWindowHasNoFault(language As String)
        Sta.Run(
            Sub()
                Using SceneLanguage.Apply(language)
                    Dim host = FixtureHost.ForViewer()
                    Dim spec = FixtureWindows.Clean(New FixtureWindows.Store())
                    KitApp.EnsureForTest(host, New KitCatalog("fixture", {spec}, Array.Empty(Of DialogScene)()))

                    For Each sizeName As String In {"default", "minimum"}
                        Dim scene As New ProbeScene With {
                            .Language = language,
                            .ScalePercent = 175,
                            .Size = sizeName,
                            .SetId = "viewer-only"
                        }
                        Dim faults = LayoutProbe.Check(spec, FixtureWindows.PageId, scene, host)
                        Dim geom = faults.Where(Function(f) f.Code = FaultCode.F1 OrElse
                                                            f.Code = FaultCode.F2 OrElse
                                                            f.Code = FaultCode.F3 OrElse
                                                            f.Code = FaultCode.F7).ToList()
                        Assert.True(geom.Count = 0, String.Join(Environment.NewLine, geom.Select(Function(f) f.ToString())))
                    Next
                End Using
            End Sub)
    End Sub

End Class
