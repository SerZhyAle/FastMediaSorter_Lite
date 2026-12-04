Option Strict On

Imports Sza.UiKit.Host
Imports Sza.UiKit.Lists
Imports Ui.Tests.Fixtures
Imports Xunit

<Trait("Kind", "UiKit")>
Public NotInheritable Class ListStateFacts

    <Fact>
    Public Sub Empty_store_returns_four_default_visible_columns()
        Dim host As New ShellFixtureHost()
        Dim spec = ListFixtures.Operations(ListFixtures.Rows(5), New List(Of String)())
        Dim store As New ListStateStore(host, "ctx", spec.CreateSource())

        Assert.Equal({"name", "source", "next", "result"}, store.VisibleColumns())
    End Sub

    <Fact>
    Public Sub Unknown_stored_column_is_ignored_and_required_column_restored()
        Dim host As New ShellFixtureHost()
        host.ListStates("ctx|fixture-operations") = New ListState With {
            .Visible = {"ghost", "source", "id"}
        }
        Dim spec = ListFixtures.Operations(ListFixtures.Rows(5), New List(Of String)())
        Dim store As New ListStateStore(host, "ctx", spec.CreateSource())

        Assert.Equal({"name", "source", "id"}, store.VisibleColumns())
    End Sub

    <Fact>
    Public Sub SetVisible_saves_state_once_with_five_columns_and_reset_restores_defaults()
        Dim host As New ShellFixtureHost()
        Dim spec = ListFixtures.Operations(ListFixtures.Rows(5), New List(Of String)())
        Dim store As New ListStateStore(host, "ctx", spec.CreateSource())

        store.SetVisible("id", True)

        Assert.Equal(1, host.SaveListStateCalls)
        Dim saved = host.ListStates("ctx|fixture-operations")
        Assert.Equal({"name", "source", "next", "result", "id"}, saved.Visible)
        Assert.Null(saved.Widths)
        Assert.Null(saved.Order)

        store.Reset()
        Assert.Equal(2, host.SaveListStateCalls)
        Assert.Equal({"name", "source", "next", "result"}, store.VisibleColumns())
    End Sub

    <Fact>
    Public Sub Null_stateId_never_reads_or_writes_host()
        Dim host As New ShellFixtureHost()
        Dim spec = ListFixtures.Operations(ListFixtures.Rows(5), New List(Of String)())
        Dim store As New ListStateStore(host, Nothing, spec.CreateSource())

        store.SetVisible("id", True)
        store.SetSort("next", True)
        store.Reset()

        Assert.Equal(0, host.LoadListStateCalls)
        Assert.Equal(0, host.SaveListStateCalls)
    End Sub

End Class
