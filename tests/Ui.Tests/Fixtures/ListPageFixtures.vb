Option Strict On

Imports Fms.UiKit.Model

Friend NotInheritable Class ListPageFixtures
    Private Sub New()
    End Sub

    Friend Shared ReadOnly Data As List(Of FixtureOperation) = ListFixtures.Rows(100)
    Friend Shared ReadOnly Ran As New List(Of String)

    ''' <summary>One list as the page body, one state group above it.</summary>
    Friend Shared Function OperationsPage() As ListPage
        Return New ListPage With {
            .List = ListFixtures.Operations(Data, Ran),
            .Above = {
                New SettingGroup("fixture-state", "Состояние") With {
                    .Rows = {New InfoSetting("fixture-count", "Всего операций") With {
                                             .Value = Function() Data.Count.ToString()}}}}}
    End Function

    ''' <summary>Two views over one list region, each with its own list and state.</summary>
    Friend Shared Function TwoViewPage() As ListPage
        Return New ListPage With {
            .Views = {
                New ListPageView("flat", "Все операции", ListFixtures.Operations(Data, Ran)),
                New ListPageView("grouped", "По действию", ListFixtures.Grouped(Data, Ran))}}
    End Function
End Class
