Option Strict On

Imports System.Windows.Input
Imports Sza.UiKit.Controls
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class GroupingFacts

    <Fact>
    Public Sub Grouped_rows_collapse_sort_within_groups_select_all_and_show_mixed_check()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim data = ListFixtures.Rows(100)
                Dim ran As New List(Of String)()
                Dim session As New FixtureSession()
                Dim spec = ListFixtures.Grouped(data, ran)
                Dim list As New KitList(spec, session, Nothing, host)
                Dim win = ListTestHost.Show(list, 900, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    Assert.Equal(102, list.Core.Rows.Count)

                    Dim copyGroup = list.Core.Rows.First(Function(r) r.IsGroup AndAlso r.GroupCaption = "Копировать")
                    Assert.False(copyGroup.IsChecked.HasValue) ' mixed because some rows are disabled

                    list.Core.Query.CollapsedGroups.Add("Копировать")
                    list.Core.Reproject()
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Equal(52, list.Core.Rows.Count)

                    list.Core.Query.CollapsedGroups.Clear()
                    list.Core.Reproject()
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Equal(102, list.Core.Rows.Count)

                    list.Header.ClickHeaderForTest("next")
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.True(list.Core.Rows(0).IsGroup)
                    Assert.True(list.Core.Rows(51).IsGroup)

                    list.TriggerKeyForTest(Key.A, ModifierKeys.Control)
                    Assert.Equal(100, list.Selection.Keys.Count)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

End Class
