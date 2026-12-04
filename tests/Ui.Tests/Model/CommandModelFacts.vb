Imports System.Threading.Tasks
Imports Sza.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
Public NotInheritable Class CommandModelFacts
    <Fact>
    Public Sub CommandDefaultsToNormalRankAndBarPlacement()
        Dim command As New KitCommand("open", "Open", Function(context) Task.CompletedTask)

        Assert.Equal(CommandRank.Normal, command.Rank)
        Assert.Equal(CommandPlace.Bar, command.Place)
    End Sub

    <Fact>
    Public Sub CommandPlacementsCanBeCombined()
        Dim places As CommandPlace = CommandPlace.Bar Or CommandPlace.RowMenu

        Assert.True(places.HasFlag(CommandPlace.Bar))
        Assert.True(places.HasFlag(CommandPlace.RowMenu))
        Assert.False(places.HasFlag(CommandPlace.More))
    End Sub

    <Fact>
    Public Sub ContextExposesEmptySelectionsWhenListsAreMissing()
        Dim session As New FixtureSession()
        Dim context As New CommandContext(Nothing, Nothing, session)

        Assert.Empty(context.SelectedKeys)
        Assert.Empty(context.SelectedRows)
        Assert.Same(session, context.Session)
    End Sub

    <Fact>
    Public Sub CommandRejectsNullIdentityAndCaption()
        Assert.Equal("id", Assert.Throws(Of ArgumentNullException)(
            Function() New KitCommand(Nothing, "Open", Nothing)).ParamName)
        Assert.Equal("caption", Assert.Throws(Of ArgumentNullException)(
            Function() New KitCommand("open", Nothing, Nothing)).ParamName)
    End Sub
End Class
