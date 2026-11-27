Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Linq
Imports FastMediaSorterCompanion
Imports Fms.UiKit.Model
Imports Xunit

''' <summary>Pure model facts for slice 10-E1 (<see cref="ShellDialogs"/>, <see cref="ShellDialogScenes"/>).</summary>
<Collection("UiSerial")>
Public Class ShellDialogsTests

    <Fact>
    Public Sub DraftLeave_and_ExitBusy_and_CountersReset_never_make_destructive_default()
        Using SceneLanguage.Apply("ru")
            Dim onePage As QuestionDialog = ShellDialogs.DraftLeave({Localization.T("Сеть")})
            Assert.Equal("draft-leave", onePage.Id)
            Assert.Null(onePage.Details)
            Assert.Equal("stay", onePage.Answers.Single(Function(a) a.IsDefault).Id)
            Assert.All(onePage.Answers, Sub(a) Assert.False(a.IsDefault AndAlso a.Role = AnswerRole.Destructive))

            Dim manyPages As QuestionDialog = ShellDialogs.DraftLeave({Localization.T("Сеть"), Localization.T("Хостинг")})
            Assert.NotNull(manyPages.Details)
            Assert.Equal(2, manyPages.Details.Invoke().Count)

            Dim busy As QuestionDialog = ShellDialogs.ExitBusy({"item"})
            Assert.Equal("exit-busy", busy.Id)
            Assert.Equal("stay", busy.Answers.Single(Function(a) a.IsDefault).Id)
            Assert.Equal(AnswerRole.Affirmative, busy.Answers.Single(Function(a) a.Id = "exit").Role)

            Dim reset As QuestionDialog = ShellDialogs.CountersReset()
            Assert.Equal("counters-reset", reset.Id)
            Assert.Equal("stay", reset.Answers.Single(Function(a) a.IsDefault).Id)
            Assert.Equal(AnswerRole.Destructive, reset.Answers.Single(Function(a) a.Id = "reset").Role)
        End Using
    End Sub

    <Fact>
    Public Sub BuildBusyItems_orders_broadcast_then_operations_then_clipboard()
        Using SceneLanguage.Apply("ru")
            Dim items = ShellDialogs.BuildBusyItems(True, "Screen 1", {"Backup", "Archive"}, True)
            Assert.Equal(4, items.Count)
            Assert.Equal(Localization.TF("Живая трансляция: {0}", "Screen 1"), items(0))
            Assert.Equal(Localization.TF("Операция по расписанию: {0}", "Backup"), items(1))
            Assert.Equal(Localization.TF("Операция по расписанию: {0}", "Archive"), items(2))
            Assert.Equal(Localization.T("Обмен буфером обмена"), items(3))
        End Using
    End Sub

    <Fact>
    Public Sub All_shell_dialogs_are_registered_in_catalog_scenes()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim cat As KitCatalog = ManagerUiCatalog.Catalog(ctx)
            Dim ids = cat.Dialogs.Select(Function(d) d.Id).ToHashSet(StringComparer.Ordinal)

            Assert.Contains("draft-leave", ids)
            Assert.Contains("exit-busy", ids)
            Assert.Contains("counters-reset", ids)
        End Using
    End Sub

End Class
