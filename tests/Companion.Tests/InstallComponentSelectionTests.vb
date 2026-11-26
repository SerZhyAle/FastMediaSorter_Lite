Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports FastMediaSorterCompanion
Imports Xunit

Public Class InstallComponentSelectionTests
    <Theory>
    <InlineData("core", "share,scheduled,share\exchange", False, False, False, False)>
    <InlineData("core, share", "scheduled,share\exchange", False, True, False, False)>
    <InlineData("core,scheduled", "share,share\exchange", False, False, True, False)>
    <InlineData("core,SHARE,scheduled", "share\exchange", False, True, True, False)>
    <InlineData("core,share,share\exchange", "scheduled", False, True, False, True)>
    <InlineData("core,share,share\filedo", "", False, True, True, False)>
    <InlineData("server,filedo", "viewer,exchange", True, True, True, False)>
    <InlineData("server,filedo,exchange", "viewer", True, True, True, True)>
    Public Sub Setup_selection_distinguishes_features_with_the_same_files(selected As String, deselected As String,
            serverEdition As Boolean, sharing As Boolean, scheduling As Boolean, exchange As Boolean)
        Dim directory As String = Path.Combine(Path.GetTempPath(), "FmsInstall")
        Dim result = InstallComponentSelection.FromInstallEntry(directory, directory.ToUpperInvariant() & "\",
            selected, deselected, serverEdition)

        Assert.NotNull(result)
        Assert.Equal(sharing, result.Sharing)
        Assert.Equal(scheduling, result.Scheduling)
        Assert.Equal(exchange, result.ExchangeServer)
    End Sub

    <Fact>
    Public Sub An_unrelated_or_incomplete_registration_does_not_override_package_contents()
        Dim directory As String = Path.Combine(Path.GetTempPath(), "FmsPortable")
        Assert.Null(InstallComponentSelection.FromInstallEntry(directory, directory & "Other", "core", "share,scheduled", False))
        Assert.Null(InstallComponentSelection.FromInstallEntry(directory, directory, Nothing, "share,scheduled", False))

        Dim portable = InstallComponentSelection.Read(directory)
        Assert.True(portable.Sharing)
        Assert.True(portable.Scheduling)
        Assert.True(portable.ExchangeServer)
    End Sub
End Class
