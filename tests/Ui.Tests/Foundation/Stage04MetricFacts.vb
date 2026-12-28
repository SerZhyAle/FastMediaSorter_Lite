Imports Sza.UiKit.Host
Imports Sza.UiKit.Theme
Imports Xunit

<Trait("Kind", "UiKit")>
Public NotInheritable Class Stage04MetricFacts
    <Theory>
    <InlineData(1.0)>
    <InlineData(1.75)>
    <InlineData(2.25)>
    Public Sub StageMetricsArePublishedAtTheHostScale(factor As Double)
        Dim metrics As KitMetrics = KitMetrics.ForProfile(KitProfile.Compact, factor)
        Dim resources = MetricResources.Build(metrics)
        Dim cases As (Name As String, Units As Double)() = {
            (NameOf(KitMetrics.ListHeaderHeight), 24.0),
            (NameOf(KitMetrics.MenuRowHeight), 24.0),
            (NameOf(KitMetrics.MenuMinWidth), 176.0),
            (NameOf(KitMetrics.CommandBarHeight), 28.0),
            (NameOf(KitMetrics.ToolbarGap), 2.0),
            (NameOf(KitMetrics.ToolbarPadX), 6.0),
            (NameOf(KitMetrics.PrimaryGap), 8.0),
            (NameOf(KitMetrics.DestructiveGap), 16.0),
            (NameOf(KitMetrics.SeparatorHeight), 16.0),
            (NameOf(KitMetrics.SeparatorPad), 6.0),
            (NameOf(KitMetrics.FilterWidth), 176.0),
            (NameOf(KitMetrics.StateColumnWidth), 24.0),
            (NameOf(KitMetrics.DetailsBesideWidth), 320.0),
            (NameOf(KitMetrics.DetailsBesideMinPage), 900.0),
            (NameOf(KitMetrics.PlaceholderHeight), 28.0),
            (NameOf(KitMetrics.ProgressWidth), 120.0),
            (NameOf(KitMetrics.ProgressHeight), 8.0),
            (NameOf(KitMetrics.TipMaxWidth), 480.0),
            (NameOf(KitMetrics.TipPadX), 6.0),
            (NameOf(KitMetrics.TipPadY), 2.0),
            (NameOf(KitMetrics.DialogNarrow), 400.0),
            (NameOf(KitMetrics.DialogMedium), 480.0),
            (NameOf(KitMetrics.DialogWide), 640.0),
            (NameOf(KitMetrics.DialogExtraWide), 920.0),
            (NameOf(KitMetrics.DialogPad), 12.0),
            (NameOf(KitMetrics.AnswerRowHeight), 40.0),
            (NameOf(KitMetrics.AnswerGap), 8.0),
            (NameOf(KitMetrics.ChipHeight), 32.0),
            (NameOf(KitMetrics.BannerLine), 2.0)
        }

        For Each item In cases
            Dim key As String = MetricResources.Key(item.Name)
            Assert.True(resources.Contains(key), key)
            Assert.Equal(item.Units * factor, Assert.IsType(Of Double)(resources(key)))
        Next
    End Sub
End Class
