Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports FastMediaSorterCompanion
Imports Xunit

<Collection(UiLanguageCollection.Name)>
Public Class DiskAutostartDisplayTests
    <Fact>
    Public Sub Autostart_cells_and_owner_text_follow_the_record_in_every_language()
        Dim saved As String = Localization.CurrentCode
        Try
            For Each code As String In Localization.Codes
                Localization.CurrentCode = code
                Assert.Equal(Localization.T("Да"), DiskText.AutostartText(True, True))
                Assert.Equal(Localization.T("Нет"), DiskText.AutostartText(False, True))
                Assert.Equal("-", DiskText.AutostartText(False, False))
                Assert.Equal("-", DiskText.AutostartText(True, False))
                For Each state As String In {"open", "closed", "failed"}
                    Dim disk As New SharedDisk With {.State = state, .Autostart = True}
                    Assert.Equal(Localization.TF("FileDO - {0} - автозапуск", DiskText.StateText(state)), DiskText.OwnerText(disk, True))
                    disk.Autostart = False
                    Assert.Equal(Localization.TF("FileDO - {0}", DiskText.StateText(state)), DiskText.OwnerText(disk, True))
                    disk.Autostart = True
                    Assert.Equal(Localization.TF("FileDO - {0}", DiskText.StateText(state)), DiskText.OwnerText(disk, False))
                Next
            Next
        Finally
            Localization.CurrentCode = saved
        End Try
    End Sub
End Class
