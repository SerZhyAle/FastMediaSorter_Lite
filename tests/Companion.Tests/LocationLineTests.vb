Option Strict On

Imports FastMediaSorterCompanion
Imports Xunit

<Collection(UiLanguageCollection.Name)>
Public Class LocationLineTests
    <Theory>
    <InlineData("network", Nothing, "Общий доступ › Папки для телефона (SFTP) › Сеть")>
    <InlineData("network", "Сетевая политика", "Общий доступ › Папки для телефона (SFTP) › Сеть › Сетевая политика")>
    <InlineData("exchange", "Учётные записи", "Сервер обмена на этом ПК › Учётные записи")>
    <InlineData("scheduled", Nothing, "Операции по расписанию")>
    <InlineData("live", Nothing, "Общий доступ › Живая трансляция")>
    <InlineData("broadcasts-window", Nothing, "Общий доступ › Трансляции для StreamsPlayer")>
    Public Sub LocationShowsThePartPageAndSelectedGroup(pageId As String, groupCaption As String, expected As String)
        Dim saved = Localization.CurrentCode
        Try
            Localization.CurrentCode = "ru"
            Assert.Equal(expected, LocationLine.ForPage(pageId, groupCaption))
        Finally
            Localization.CurrentCode = saved
        End Try
    End Sub
End Class
