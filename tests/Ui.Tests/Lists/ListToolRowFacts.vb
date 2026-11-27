Option Strict On

Imports System.Threading.Tasks
Imports Fms.UiKit.Controls
Imports Fms.UiKit.Lists
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class ListToolRowFacts

    <Fact>
    Public Sub Filter_debounces_without_reload_escape_restores_and_nomatch_sets_state()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim data = ListFixtures.Rows(30)
                Dim ran As New List(Of String)()
                Dim session As New FixtureSession()
                Dim spec = ListFixtures.Operations(data, ran)
                Dim list As New KitList(spec, session, Nothing, host)
                Dim win = ListTestHost.Show(list, 900, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    Assert.Equal(30, list.Core.LoadedCount)

                    list.ToolRow.SetFilterTextForTest("фото 12")
                    ListTestHost.WaitFor(Task.Delay(220), win.Dispatcher)

                    Assert.Equal(30, list.Core.LoadedCount)
                    Assert.True(list.Core.MatchedCount >= 1 AndAlso list.Core.MatchedCount < 30)
                    Assert.Contains(list.Core.Rows, Function(r) r.Key = "op00011")

                    list.ToolRow.SetFilterTextForTest("нет-такого-совпадения")
                    ListTestHost.WaitFor(Task.Delay(220), win.Dispatcher)
                    Assert.Equal(ListLoadState.NoMatch, list.Core.State)
                    Assert.Equal(0, list.Core.MatchedCount)

                    list.ToolRow.PressEscapeInFilterForTest()
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Equal(30, list.Core.MatchedCount)
                    Assert.Equal(ListLoadState.Ready, list.Core.State)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Facet_filters_rows_and_saves_choice_to_host()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim data = ListFixtures.Rows(21)
                Dim ran As New List(Of String)()
                Dim session As New FixtureSession()
                Dim spec = ListFixtures.Grouped(data, ran)
                Dim list As New KitList(spec, session, "facet-ctx", host)
                Dim win = ListTestHost.Show(list, 900, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    list.ToolRow.SelectFacetForTest("state", "off")
                    ListTestHost.Pump(win.Dispatcher)

                    Dim expectedOff As Integer = data.Where(Function(r) Not r.Enabled).Count()
                    Assert.Equal(expectedOff, list.Core.MatchedCount)
                    Assert.True(host.ListStates.ContainsKey("facet-ctx|fixture-operations"))
                    Assert.Equal("off", host.ListStates("facet-ctx|fixture-operations").Facets("state"))
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

End Class
