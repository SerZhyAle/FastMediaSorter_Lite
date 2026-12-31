Option Explicit On
Option Strict On
Option Infer On

Imports System
Imports FastMediaSorterCompanion
Imports Xunit

' FMSWIN-1452: "Open files" of a computer hands that computer to the viewer.
Public Class ViewerLauncherTests

    <Fact>
    Public Sub Open_files_passes_the_chosen_device_to_the_viewer()
        Assert.Equal("exchange open-files --device ""dev-42""",
                     ViewerLauncher.ArgumentsFor("FastMediaSorter_LITE.exe", ViewerLauncher.MinOpenFilesVersion, "dev-42"))
    End Sub

    <Fact>
    Public Sub A_viewer_that_does_not_know_the_verb_is_started_plainly()
        Assert.Equal("", ViewerLauncher.ArgumentsFor("FastMediaSorter_x86.exe", ViewerLauncher.MinOpenFilesVersion, "dev-42"))
        Assert.Equal("", ViewerLauncher.ArgumentsFor("FastMediaSorter_LITE.exe", New Version(26, 12, 20, 1850), "dev-42"))
        Assert.Equal("", ViewerLauncher.ArgumentsFor("FastMediaSorter_LITE.exe", Nothing, "dev-42"))
    End Sub

End Class
