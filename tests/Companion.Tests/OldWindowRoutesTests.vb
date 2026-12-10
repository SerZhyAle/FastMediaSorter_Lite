Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>FileDO component detection checks (retained after OldWindowRoutes retirement in FMSWIN-0666).</summary>
Public Class OldWindowRoutesTests

    <Fact>
    Public Sub FileDo_is_present_when_either_of_its_programs_is_found()
        Dim nothingFound As Func(Of String) = Function() Nothing

        Assert.True(ManagerInstalledParts.FileDoInstalled(Function() "C:\tools\filedo.exe", nothingFound))
        Assert.True(ManagerInstalledParts.FileDoInstalled(nothingFound, Function() "C:\tools\filedo_win.exe"))
        Assert.False(ManagerInstalledParts.FileDoInstalled(nothingFound, Function() ""))
        Assert.False(ManagerInstalledParts.FileDoInstalled(Function() As String
                                                               Throw New IOException("unreadable")
                                                           End Function, nothingFound))
    End Sub

End Class
