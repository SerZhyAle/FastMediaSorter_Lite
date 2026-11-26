Option Strict On

Imports Xunit

<Trait("Kind", "UiKit")>
Public NotInheritable Class AdapterFacts

    <Fact>
    Public Sub KitSwitch_parse_vectors()
        Dim two = Global.fmsl.KitSwitch.Parse("hotkeys, scheduled-manager")
        Assert.Equal(2, two.Count)
        Assert.Contains("hotkeys", two)
        Assert.Contains("scheduled-manager", two)

        Dim allSet = Global.fmsl.KitSwitch.Parse("ALL")
        Assert.Single(allSet)
        Assert.Contains("all", allSet)

        Dim three = Global.fmsl.KitSwitch.Parse("x;y z")
        Assert.Equal(3, three.Count)
        Assert.Contains("x", three)
        Assert.Contains("y", three)
        Assert.Contains("z", three)

        Dim bad = Global.fmsl.KitSwitch.Parse("bad id!")
        Assert.Single(bad)
        Assert.Contains("bad", bad)
        Assert.DoesNotContain("id!", bad)

        Assert.Empty(Global.fmsl.KitSwitch.Parse("bad!"))
        Assert.Empty(Global.fmsl.KitSwitch.Parse(Nothing))
        Assert.Empty(Global.fmsl.KitSwitch.Parse(""))

        Dim mgrTwo = Global.FastMediaSorterCompanion.KitSwitch.Parse("hotkeys, scheduled-manager")
        Assert.Equal(2, mgrTwo.Count)
    End Sub

    <Fact>
    Public Sub KitHost_exists_in_both_programs()
        Dim viewerHostType As Type = GetType(Global.fmsl.KitHost)
        Dim managerHostType As Type = GetType(Global.FastMediaSorterCompanion.KitHost)
        Assert.NotNull(viewerHostType)
        Assert.NotNull(managerHostType)
        Assert.NotEqual(viewerHostType.Assembly, managerHostType.Assembly)
    End Sub

End Class
