Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Controls
Imports Fms.UiKit.Controls
Imports Fms.UiKit.Host
Imports Fms.UiKit.Lists
Imports Fms.UiKit.Model
Imports Fms.UiKit.Probe
Imports Fms.UiKit.Shell
Imports Xunit

<Collection("UiSerial")>
<Trait("Kind", "UiKit")>
Public NotInheritable Class ListRuleFacts

    Private Shared Function CheckCustom(bodyFactory As Func(Of FrameworkElement),
                                        Optional state As String = "default") As List(Of ProbeFault)
        Return CheckContent(Function() New CustomPage With {.Create = Function(s) bodyFactory()}, state)
    End Function

    Private Shared Function CheckContent(contentFactory As Func(Of PageContent),
                                         Optional state As String = "default") As List(Of ProbeFault)
        Dim faults As List(Of ProbeFault) = Nothing
        Sta.Run(
            Sub()
                Using SceneLanguage.Apply("ru")
                    Dim host = FixtureHost.ForViewer()
                    Dim page As New PageNode("p", "P", "media.play") With {
                        .Purpose = "P",
                        .Content = contentFactory
                    }
                    Dim spec As New WindowSpec("test-list", Function() "Test", Function() NavTree.Single(page)) With {
                        .Kind = WindowKind.SinglePage,
                        .Searchable = False
                    }
                    KitApp.EnsureForTest(host, New KitCatalog("fixture", {spec}, Array.Empty(Of DialogScene)()))
                    Dim scene As New ProbeScene With {.Language = "ru", .SetId = "viewer-only", .State = state}
                    Dim sh As New SceneHost(host, scene, SceneSets.Parts("viewer-only"))
                    Using stage = ProbeStage.ForPage(spec, "p", scene, sh, New ProbeOptions With {.DataState = True})
                        faults = LayoutProbe.Judge(stage, spec.Id, "p", ProbeOptions.Default)
                    End Using
                End Using
            End Sub)
        Return faults
    End Function

    <StaFact>
    Public Sub CutColumnWithFreeWidthIsF5()
        Dim faults = CheckCustom(Function() New FixtureWindows.FakeList With {
            .ProbeId = "list1",
            .ProbeViewportWidth = 400,
            .Width = 400,
            .Height = 100,
            .Columns = New List(Of ProbeColumn) From {
                New ProbeColumn With {.Id = "c1", .Width = 60, .ContentWidth = 140, .Trim = False}
            }
        })
        Assert.Contains(faults, Function(f) f.Code = FaultCode.F5 AndAlso f.Message.Contains("cut by"))
    End Sub

    <StaFact>
    Public Sub BlankBandIsF5()
        Dim faults = CheckCustom(Function() New FixtureWindows.FakeList With {
            .ProbeId = "list2",
            .ProbeViewportWidth = 400,
            .Width = 400,
            .Height = 100,
            .Columns = New List(Of ProbeColumn) From {
                New ProbeColumn With {.Id = "c1", .Width = 200, .ContentWidth = 100, .Trim = False}
            }
        })
        Assert.Contains(faults, Function(f) f.Code = FaultCode.F5 AndAlso f.Message.Contains("blank band"))
    End Sub

    <StaFact>
    Public Sub TrimColumnIsNotF5()
        Dim faults = CheckCustom(Function() New FixtureWindows.FakeList With {
            .ProbeId = "list3",
            .ProbeViewportWidth = 400,
            .Width = 400,
            .Height = 100,
            .Columns = New List(Of ProbeColumn) From {
                New ProbeColumn With {.Id = "c1", .Width = 400, .ContentWidth = 900, .Trim = True}
            }
        })
        Assert.DoesNotContain(faults, Function(f) f.Code = FaultCode.F5)
    End Sub

    <StaFact>
    Public Sub ExactFitIsClean()
        Dim faults = CheckCustom(Function() New FixtureWindows.FakeList With {
            .ProbeId = "list4",
            .ProbeViewportWidth = 400,
            .Width = 400,
            .Height = 100,
            .Columns = New List(Of ProbeColumn) From {
                New ProbeColumn With {.Id = "c1", .Width = 150, .ContentWidth = 120, .Trim = False},
                New ProbeColumn With {.Id = "c2", .Width = 250, .ContentWidth = 200, .Trim = False}
            }
        })
        Assert.DoesNotContain(faults, Function(f) f.Code = FaultCode.F5)
    End Sub

    <StaFact>
    Public Sub WideColumnsSceneAllowsScrollAndRefusesCut()
        Dim faults = CheckCustom(
            Function()
                Dim hostPanel As New StackPanel()
                Dim fl As New FixtureWindows.FakeList With {
                    .ProbeId = "list5",
                    .ProbeSizing = ColumnSizing.User,
                    .ProbeViewportWidth = 300,
                    .Width = 300,
                    .Height = 100,
                    .Columns = New List(Of ProbeColumn) From {
                        New ProbeColumn With {.Id = "c1", .Width = 80, .ContentWidth = 150, .Trim = False},
                        New ProbeColumn With {.Id = "c2", .Width = 300, .ContentWidth = 200, .Trim = False}
                    }
                }
                hostPanel.Children.Add(fl)
                Return hostPanel
            End Function,
            state:="columns:wide")
        Assert.Contains(faults, Function(f) f.Code = FaultCode.F5 AndAlso f.Message.Contains("column c1 is cut"))
    End Sub

    <StaFact>
    Public Sub CompactScrollsSideways()
        Dim faults = CheckCustom(Function()
                                     Dim sv As New ScrollViewer With {
                                         .Width = 200,
                                         .Height = 100,
                                         .HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                                         .Content = New Border With {.Width = 600, .Height = 40}
                                     }
                                     ProbeHint.SetAllow(sv, ProbeAllow.HScroll)
                                     Return sv
                                 End Function)
        Assert.DoesNotContain(faults, Function(f) f.Code = FaultCode.F4)
    End Sub

    <StaFact>
    Public Sub ListTallerThanRowsIsF6()
        Dim faults = CheckCustom(Function() New FixtureWindows.FakeList With {
            .ProbeId = "list6",
            .ProbeFitsRows = True,
            .ProbeRowCount = 2,
            .ProbeRowHeight = 20,
            .ProbeHeaderHeight = 24,
            .Width = 400,
            .Height = 200
        })
        Assert.Contains(faults, Function(f) f.Code = FaultCode.F6)
    End Sub

    <StaFact>
    Public Sub EmptyListKeepsOneLine()
        Dim faults = CheckCustom(Function() New FixtureWindows.FakeList With {
            .ProbeId = "list7",
            .ProbeFitsRows = True,
            .ProbeRowCount = 0,
            .ProbeRowHeight = 20,
            .ProbeHeaderHeight = 24,
            .Width = 400,
            .Height = 46
        })
        Assert.DoesNotContain(faults, Function(f) f.Code = FaultCode.F6)
    End Sub

    <StaFact>
    Public Sub EmptyListMayBeAsTallAsItsMessage()
        Dim faults = CheckCustom(Function() New FixtureWindows.FakeList With {
            .ProbeId = "list8",
            .ProbeFitsRows = True,
            .ProbeRowCount = 0,
            .ProbeRowHeight = 20,
            .ProbeHeaderHeight = 0,
            .ProbeStateHeight = 52,
            .Width = 400,
            .Height = 52
        })
        Assert.DoesNotContain(faults, Function(f) f.Code = FaultCode.F6)
    End Sub

    <StaFact>
    Public Sub EmptyListTallerThanItsMessageIsF6()
        Dim faults = CheckCustom(Function() New FixtureWindows.FakeList With {
            .ProbeId = "list9",
            .ProbeFitsRows = True,
            .ProbeRowCount = 0,
            .ProbeRowHeight = 20,
            .ProbeHeaderHeight = 0,
            .ProbeStateHeight = 52,
            .Width = 400,
            .Height = 200
        })
        Assert.Contains(faults, Function(f) f.Code = FaultCode.F6)
    End Sub

    <StaFact>
    Public Sub PlainScrollViewerIsF4()
        Dim faults = CheckCustom(Function() New ScrollViewer With {
            .Width = 200,
            .Height = 60,
            .HorizontalAlignment = HorizontalAlignment.Left,
            .HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            .Content = New Border With {.Width = 800, .Height = 30}
        })
        Assert.Contains(faults, Function(f) f.Code = FaultCode.F4)
    End Sub

    ''' <summary>FMSWIN-0454: a one-line text box scrolls its own long value with the caret and draws no bar.</summary>
    <StaFact>
    Public Sub OneLineTextBoxWithALongValueIsNotF4()
        Dim faults = CheckCustom(Function() New TextBox With {
            .Width = 120,
            .HorizontalAlignment = HorizontalAlignment.Left,
            .Text = New String("W"c, 80)
        })
        Assert.DoesNotContain(faults, Function(f) f.Code = FaultCode.F4)
    End Sub

    ''' <summary>FMSWIN-0454: a text box that draws its horizontal bar keeps F4.</summary>
    <StaFact>
    Public Sub TextBoxWithADrawnBarIsF4()
        Dim faults = CheckCustom(Function() New TextBox With {
            .Width = 120,
            .Height = 60,
            .HorizontalAlignment = HorizontalAlignment.Left,
            .HorizontalScrollBarVisibility = ScrollBarVisibility.Visible,
            .Text = New String("W"c, 80)
        })
        Assert.Contains(faults, Function(f) f.Code = FaultCode.F4)
    End Sub

    ''' <summary>FMSWIN-0454: the kit one-line text row holding a pasted connection string (the dlg-signin case).</summary>
    <StaFact>
    Public Sub KitOneLineTextRowWithALongValueIsNotF4()
        Dim value As String = "fmsx://exchange.example.org:8443/account/" & New String("a"c, 30)
        Dim faults = CheckContent(Function() New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("g", "G") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New TextSetting("t_long", "T") With {
                            .LtrValue = True,
                            .Read = Function() value,
                            .Write = Sub(v) value = v,
                            .DefaultValue = Function() String.Empty}}}}})
        Assert.DoesNotContain(faults, Function(f) f.Code = FaultCode.F4)
    End Sub

    <StaFact>
    Public Sub ForcedStatesAreTaken()
        Sta.Run(
            Sub()
                Using SceneLanguage.Apply("ru")
                    Dim host = FixtureHost.ForViewer()
                    Dim listSpec = BuildThreeRowSpec()
                    Dim page As New PageNode("lp", "LP", "media.play") With {
                        .Purpose = "LP",
                        .Content = Function() New ListPage With {.List = listSpec}
                    }
                    Dim winSpec As New WindowSpec("test-lp", Function() "Test", Function() NavTree.Single(page)) With {
                        .Kind = WindowKind.SinglePage
                    }
                    KitApp.EnsureForTest(host, New KitCatalog("fixture", {winSpec}, Array.Empty(Of DialogScene)()))
                    For Each st As String In {"empty", "loading", "failed"}
                        Dim scene As New ProbeScene With {.Language = "ru", .SetId = "viewer-only", .State = st}
                        Dim sh As New SceneHost(host, scene, SceneSets.Parts("viewer-only"))
                        Using stage = ProbeStage.ForPage(winSpec, "lp", scene, sh, ProbeOptions.Default)
                            Assert.True(stage.StateApplied, "Expected ListStates.Apply to accept state " & st)
                        End Using
                    Next
                End Using
            End Sub)
    End Sub

    <StaFact>
    Public Sub KitListProbeReadsARealList()
        Sta.Run(
            Sub()
                Using SceneLanguage.Apply("ru")
                    Dim host = FixtureHost.ForViewer()
                    Dim listSpec = BuildThreeRowSpec()
                    Dim page As New PageNode("lp", "LP", "media.play") With {
                        .Purpose = "LP",
                        .Content = Function() New ListPage With {.List = listSpec}
                    }
                    Dim winSpec As New WindowSpec("test-lp", Function() "Test", Function() NavTree.Single(page)) With {
                        .Kind = WindowKind.SinglePage
                    }
                    KitApp.EnsureForTest(host, New KitCatalog("fixture", {winSpec}, Array.Empty(Of DialogScene)()))
                    Dim scene As New ProbeScene With {.Language = "ru", .SetId = "viewer-only"}
                    Dim sh As New SceneHost(host, scene, SceneSets.Parts("viewer-only"))
                    Using stage = ProbeStage.ForPage(winSpec, "lp", scene, sh, ProbeOptions.Default)
                        Dim walk = ProbeWalk.Over(stage)
                        Dim lists = ListRules.ListsOf(walk, sh.Metrics())
                        Assert.Single(lists)
                        Dim probe As IProbeList = lists(0).Item2
                        Assert.Equal(3, probe.ProbeRowCount)
                        Assert.Equal(2, probe.ProbeColumns().Count)
                    End Using
                End Using
            End Sub)
    End Sub

    <StaFact>
    Public Sub TrimCellOfADetailsListIsNotF2()
        Sta.Run(
            Sub()
                Using SceneLanguage.Apply("ru")
                    Dim host = FixtureHost.ForViewer()
                    Dim longText As String = New String("W"c, 80)
                    Dim listSpec As New ListSpec(Of String)("trim-list", Function(s) s, Function(ct) Task.FromResult(Of IReadOnlyList(Of String))({"r1"})) With {
                        .Columns = {
                            New ListColumn(Of String)("c_trim", "Trim", Function(s) longText) With {.MinWidth = 60, .MaxWidth = 60, .Weight = 0, .Trim = ColumnTrim.End},
                            New ListColumn(Of String)("c_fill", "Fill", Function(s) "ok") With {.MinWidth = 60, .Weight = 1}
                        }
                    }
                    Dim page As New PageNode("lp", "LP", "media.play") With {
                        .Purpose = "LP",
                        .Content = Function() New ListPage With {.List = listSpec}
                    }
                    Dim winSpec As New WindowSpec("test-trim", Function() "Test", Function() NavTree.Single(page)) With {
                        .Kind = WindowKind.SinglePage
                    }
                    KitApp.EnsureForTest(host, New KitCatalog("fixture", {winSpec}, Array.Empty(Of DialogScene)()))
                    Dim scene As New ProbeScene With {.Language = "ru", .SetId = "viewer-only"}
                    Dim faults = LayoutProbe.Check(winSpec, "lp", scene, host)
                    Assert.DoesNotContain(faults, Function(f) f.Code = FaultCode.F2)
                End Using
            End Sub)
    End Sub

    Private Shared Function BuildThreeRowSpec() As ListSpec(Of String)
        Return New ListSpec(Of String)("three-rows", Function(s) s, Function(ct) Task.FromResult(Of IReadOnlyList(Of String))({"a", "b", "c"})) With {
            .Columns = {
                New ListColumn(Of String)("name", "Name", Function(s) "Item " & s) With {.MinWidth = 100, .Weight = 1},
                New ListColumn(Of String)("kind", "Kind", Function(s) "Kind " & s) With {.MinWidth = 80, .Weight = 1}
            }
        }
    End Function

End Class
