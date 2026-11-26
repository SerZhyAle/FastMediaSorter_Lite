Option Strict On

Imports Fms.UiKit.Spike
Imports Xunit

<Trait("Kind", "UiKit")>
Public NotInheritable Class SpikeOptionFacts

    <Fact>
    Public Sub SpikeOptions_parse_vectors()
        SpikeOptions.Parse("list=listview,render=software")
        Assert.Equal(SpikeListBase.ListView, SpikeOptions.ListBase)
        Assert.True(SpikeOptions.SoftwareRendering)
        Assert.False(SpikeOptions.IdealText)
        Assert.False(SpikeOptions.WarmUp)
        Assert.False(SpikeOptions.H7)

        SpikeOptions.Parse("WARMUP,text=ideal,h7,list=panel")
        Assert.Equal(SpikeListBase.ColumnsPanel, SpikeOptions.ListBase)
        Assert.False(SpikeOptions.SoftwareRendering)
        Assert.True(SpikeOptions.IdealText)
        Assert.True(SpikeOptions.WarmUp)
        Assert.True(SpikeOptions.H7)

        SpikeOptions.Parse(Nothing)
        Assert.Equal(SpikeListBase.DataGrid, SpikeOptions.ListBase)
        Assert.False(SpikeOptions.SoftwareRendering)
        Assert.False(SpikeOptions.IdealText)
        Assert.False(SpikeOptions.WarmUp)
        Assert.False(SpikeOptions.H7)
    End Sub

End Class
