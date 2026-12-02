Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model
Imports Fms.UiKit.Probe
Imports Xunit

<Collection("UiSerial")>
<Trait("Kind", "UiKit")>
Public NotInheritable Class ProbeMatrixFacts

    <Fact>
    Public Sub DialogWalkAsksForEveryDeclaredState()
        Sta.Run(
            Sub()
                Using SceneLanguage.Apply("ru")
                    For Each program As String In {Catalogs.Viewer, Catalogs.Manager}
                        Dim cat As KitCatalog = Catalogs.Build(program, "default")
                        For Each dlg As DialogScene In cat.Dialogs
                            Dim declared = LayoutWalk.ResolveDeclaredStates(cat, dlg.WindowId, True, dlg.Id)
                            Dim asked = ProbeMatrix.Scenes(New ProbeRequest(), SceneLanguage.Codes, {"viewer-only"},
                                                           declared, isDialog:=True).
                                Select(Function(s) s.State).ToHashSet(StringComparer.Ordinal)
                            Dim states As String() = If(dlg.States, New String() {"default", "invalid"})
                            Dim dialogId As String = dlg.Id
                            Assert.All(states, Sub(s) Assert.True(asked.Contains(s), dialogId & ": " & s))
                        Next
                    Next
                End Using
            End Sub)
    End Sub

    <Fact>
    Public Sub ManagerFixtureProducesEveryDeclaredDialogState()
        Sta.Run(
            Sub()
                Using SceneLanguage.Apply("ru")
                    Dim missing As New List(Of String)()
                    For Each dlg As DialogScene In Catalogs.Build(Catalogs.Manager, "default").Dialogs
                        If dlg.States Is Nothing Then Continue For
                        For Each state As String In dlg.States
                            If Not Catalogs.Produces(Catalogs.Manager, state) AndAlso
                               dlg.Build.Invoke(state) IsNot Nothing Then
                                missing.Add(dlg.Id & ": " & state)
                            End If
                        Next
                    Next
                    Assert.Empty(missing)
                End Using
            End Sub)
    End Sub

    <Fact>
    Public Sub StandardBlockIs104()
        Dim req As New ProbeRequest()
        Dim scenes = ProbeMatrix.Scenes(req, SceneLanguage.Codes, {"viewer-only"}, Array.Empty(Of String)(), isDialog:=False)
        Dim standard = scenes.Where(Function(s) s.Profile = KitProfile.Compact AndAlso s.Theme = "light" AndAlso s.State = "default" AndAlso s.SetId = "viewer-only").ToList()
        Assert.Equal(104, standard.Count)
        ' 104 standard + 6 ordinary + 2 contrast = 112
        Assert.Equal(112, scenes.Count)
    End Sub

    <Fact>
    Public Sub DialogBlockIs52()
        Dim req As New ProbeRequest()
        Dim scenes = ProbeMatrix.Scenes(req, SceneLanguage.Codes, {"viewer-only"}, Array.Empty(Of String)(), isDialog:=True)
        Dim standard = scenes.Where(Function(s) s.Profile = KitProfile.Compact AndAlso s.Theme = "light" AndAlso s.State = "default" AndAlso s.SetId = "viewer-only").ToList()
        Assert.Equal(52, standard.Count)
        Assert.All(scenes, Sub(s) Assert.Equal("default", s.Size))
        ' 52 standard + 6 ordinary + 2 contrast = 60
        Assert.Equal(60, scenes.Count)
    End Sub

    <Fact>
    Public Sub ExtendedAdds48()
        Dim baseReq As New ProbeRequest With {.Extended = False}
        Dim extReq As New ProbeRequest With {.Extended = True}
        Dim baseScenes = ProbeMatrix.Scenes(baseReq, SceneLanguage.Codes, {"viewer-only"}, Array.Empty(Of String)())
        Dim extScenes = ProbeMatrix.Scenes(extReq, SceneLanguage.Codes, {"viewer-only"}, Array.Empty(Of String)())
        Assert.Equal(48, extScenes.Count - baseScenes.Count)
    End Sub

    <Fact>
    Public Sub AxisOfTheRequestReplacesEveryBlock()
        Dim req As New ProbeRequest With {
            .Languages = {"ru"},
            .Scales = {175},
            .Themes = {"dark"}
        }
        Dim scenes = ProbeMatrix.Scenes(req, SceneLanguage.Codes, {"viewer-only", "sharing"}, {"expanded"})
        Assert.All(scenes, Sub(s)
                               Assert.Equal("ru", s.Language)
                               Assert.Equal(175, s.ScalePercent)
                               Assert.Equal("dark", s.Theme)
                           End Sub)
        ' Standard (2 sizes) + other set (1) + state (1) + ordinary (1) = 5; contrast dropped
        Assert.Equal(5, scenes.Count)
    End Sub

    <Fact>
    Public Sub DarkIsNeverADefault()
        Dim req As New ProbeRequest With {.Extended = True}
        Dim scenes = ProbeMatrix.Scenes(req, SceneLanguage.Codes, {"viewer-only", "sharing"}, {"expanded", "empty"})
        Assert.DoesNotContain(scenes, Function(s) String.Equals(s.Theme, "dark", StringComparison.OrdinalIgnoreCase))
    End Sub

    <Fact>
    Public Sub AbsentVariableIsTheDefault()
        Dim prev As String = Environment.GetEnvironmentVariable("FMS_UI_PROBE_REQUEST")
        Try
            Environment.SetEnvironmentVariable("FMS_UI_PROBE_REQUEST", Nothing)
            Dim req = ProbeRequest.Load()
            Assert.Empty(req.Pages)
            Assert.Empty(req.Dialogs)
            Assert.Empty(req.Languages)
            Assert.Empty(req.Scales)
            Assert.Empty(req.Sets)
            Assert.Empty(req.States)
            Assert.Empty(req.Themes)
            Assert.Equal("compact", req.Profile)
            Assert.False(req.Extended)
        Finally
            Environment.SetEnvironmentVariable("FMS_UI_PROBE_REQUEST", prev)
        End Try
    End Sub

    <Fact>
    Public Sub RequestFileRoundTrips()
        Dim dir As String = Path.Combine(Path.GetTempPath(), "fms-tests", "probe-req-" & Guid.NewGuid().ToString("N"))
        Dim file As String = Path.Combine(dir, "request.json")
        Try
            Dim orig As New ProbeRequest With {
                .Pages = {"video", "audio"},
                .Dialogs = {"confirm"},
                .Languages = {"ru", "ar"},
                .Scales = {100, 175},
                .Sets = {"sharing"},
                .States = {"expanded"},
                .Themes = {"light", "contrast"},
                .Profile = "both",
                .Extended = True,
                .FaultFile = "C:\temp\f.txt",
                .SummaryFile = "C:\temp\s.jsonl"
            }
            orig.SaveTo(file)
            Dim loaded = ProbeRequest.LoadFrom(file)
            Assert.Equal(orig.Pages, loaded.Pages)
            Assert.Equal(orig.Dialogs, loaded.Dialogs)
            Assert.Equal(orig.Languages, loaded.Languages)
            Assert.Equal(orig.Scales, loaded.Scales)
            Assert.Equal(orig.Sets, loaded.Sets)
            Assert.Equal(orig.States, loaded.States)
            Assert.Equal(orig.Themes, loaded.Themes)
            Assert.Equal(orig.Profile, loaded.Profile)
            Assert.Equal(orig.Extended, loaded.Extended)
            Assert.Equal(orig.FaultFile, loaded.FaultFile)
            Assert.Equal(orig.SummaryFile, loaded.SummaryFile)
        Finally
            Try
                If Directory.Exists(dir) Then Directory.Delete(dir, recursive:=True)
            Catch
            End Try
        End Try
    End Sub

End Class
