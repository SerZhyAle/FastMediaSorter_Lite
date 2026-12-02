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

    <StaTheory>
    <InlineData("de")>
    <InlineData("ar")>
    Public Sub TwoColumnFlowRowsAndTrimmedGroupSummaryHaveNoLayoutFault(language As String)
        Sta.Run(
            Sub()
                Using SceneLanguage.Apply(language)
                    Dim host = FixtureHost.ForViewer()
                    Dim flowGroup As New SettingGroup("flow", "Flow") With {
                        .InitiallyOpen = True,
                        .Flow = GroupFlow.Auto,
                        .Rows = New SettingBase() {
                            New BoolSetting("opt_a", "Option A") With {.Read = Function() True, .Write = Sub(v) Return},
                            New BoolSetting("opt_b", "Option B") With {.Read = Function() False, .Write = Sub(v) Return},
                            New BoolSetting("opt_c", "Option C") With {.Read = Function() True, .Write = Sub(v) Return},
                            New BoolSetting("opt_d", "Option D") With {.Read = Function() False, .Write = Sub(v) Return}}}
                    Dim collapsed As New SettingGroup("collapsed", "Collapsed") With {
                        .InitiallyOpen = False,
                        .Summary = Function() New String("W"c, 80),
                        .Rows = New SettingBase() {
                            New BoolSetting("opt_e", "Option E") With {.Read = Function() True, .Write = Sub(v) Return},
                            New BoolSetting("opt_f", "Option F") With {.Read = Function() False, .Write = Sub(v) Return},
                            New BoolSetting("opt_g", "Option G") With {.Read = Function() True, .Write = Sub(v) Return}}}
                    Dim node As New PageNode("p", "Page", "app.settings") With {
                        .Purpose = "Purpose",
                        .Content = Function() New SettingsPage With {.Groups = New SettingGroup() {flowGroup, collapsed}}}
                    Dim spec As New WindowSpec("flow-probe", Function() "Probe",
                        Function() New NavTree With {.Sections = New NavSection() {New NavSection("s", String.Empty) With {.Entries = New NavEntry() {node}}}}) With {
                        .Kind = WindowKind.SinglePage, .DefaultWidth = 980, .DefaultHeight = 640, .MinWidth = 780, .MinHeight = 400}
                    KitApp.EnsureForTest(host, New KitCatalog("fixture", {spec}, Array.Empty(Of DialogScene)()))

                    Dim scene As New ProbeScene With {
                        .Language = language,
                        .ScalePercent = 175,
                        .Size = "default",
                        .SetId = "viewer-only"
                    }
                    Dim faults = LayoutProbe.Check(spec, "p", scene, host)
                    Assert.True(faults.Count = 0, String.Join(Environment.NewLine, faults.Select(Function(f) f.ToString())))
                End Using
            End Sub)
    End Sub

End Class
