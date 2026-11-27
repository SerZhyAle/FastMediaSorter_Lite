Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' FMSWIN-0402 13-C3: the row ids and the writes that moved from ExternalControlForm into the shared ExternalControlModel
''' (src/ExternalControl/ExternalControlModel.vb, compiled into the Share Manager and the viewer): the sanitised device id, the log
''' row key, the still-listed check, the display name and the choice write.
''' </summary>
Public Class ExternalControlRowIdsTests

    Private Shared Function Line(seconds As Integer) As ExternalControlLogLine
        Return New ExternalControlLogLine(New DateTimeOffset(2026, 11, 25, 10, 0, seconds, TimeSpan.Zero), "Phone", "dev-1", True, "status", ExternalControlKeys.OutcomeFailed)
    End Function

    Private Shared Function Controller(deviceId As String, keyId As String, Optional name As String = "Phone") As ExternalControlController
        Return New ExternalControlController(deviceId, keyId, name, True, String.Empty, String.Empty)
    End Function

    <Fact>
    Public Sub DeviceHasOnlyLettersDigitsAndDashes()
        Dim id As String = ExternalControlRowIds.Device("e 1", "a@b:c__d")
        Assert.False(String.IsNullOrEmpty(id))
        Assert.All(id.ToCharArray(), Sub(c) Assert.True((c >= "a"c AndAlso c <= "z"c) OrElse (c >= "A"c AndAlso c <= "Z"c) OrElse (c >= "0"c AndAlso c <= "9"c) OrElse c = "-"c))
        Assert.DoesNotContain("@", id)
        Assert.DoesNotContain(":", id)
        Assert.DoesNotContain("_", id)
        Assert.DoesNotContain(" ", id)
        Assert.False(id.Any(AddressOf Char.IsWhiteSpace))
    End Sub

    <Fact>
    Public Sub DeviceKeepsLettersDigitsAndDashesAsTheyAre()
        Assert.Equal("e1-A-b-9", ExternalControlRowIds.Device("e1", "A-b-9"))
    End Sub

    <Fact>
    Public Sub DeviceToleratesNothing()
        Assert.Equal("-", ExternalControlRowIds.Device(Nothing, Nothing))
    End Sub

    <Fact>
    Public Sub TwoDevicesOfOneEntryDoNotCollide()
        Dim ids As String() = {"0b7e1c52-9a1d-4f0e-8c33-2f6a7d9e41aa", "0b7e1c52-9a1d-4f0e-8c33-2f6a7d9e41ab", "dev-1", "dev-2", "phone", "tablet"}
        Dim keys As List(Of String) = ids.Select(Function(d) ExternalControlRowIds.Device("entry-1", d)).ToList()
        Assert.Equal(keys.Count, keys.Distinct(StringComparer.Ordinal).Count())
    End Sub

    <Fact>
    Public Sub TheSameDeviceOfTwoEntriesDoesNotCollide()
        Assert.NotEqual(ExternalControlRowIds.Device("entry-1", "dev-1"), ExternalControlRowIds.Device("entry-2", "dev-1"))
    End Sub

    <Fact>
    Public Sub LogKeyOfTwoLinesOfOneSecondDiffers()
        Dim a As ExternalControlLogLine = Line(5)
        Dim b As ExternalControlLogLine = Line(5)
        Assert.NotEqual(ExternalControlLogRow.Key(a, 0), ExternalControlLogRow.Key(b, 1))
    End Sub

    <Fact>
    Public Sub LogKeyOfTwoSecondsDiffersAndIsStable()
        Assert.NotEqual(ExternalControlLogRow.Key(Line(5), 0), ExternalControlLogRow.Key(Line(6), 0))
        Assert.Equal(ExternalControlLogRow.Key(Line(5), 0), ExternalControlLogRow.Key(Line(5), 0))
    End Sub

    <Fact>
    Public Sub StillListedNeedsTheSameDeviceAndKey()
        Dim listed As IReadOnlyList(Of ExternalControlController) = New List(Of ExternalControlController) From {Controller("d1", "k1"), Controller("d2", "k2")}
        Assert.True(ExternalControlModel.StillListed(listed, "d1", "k1"))
        Assert.False(ExternalControlModel.StillListed(listed, "d1", "k2"))
        Assert.False(ExternalControlModel.StillListed(listed, "d3", "k1"))
        Assert.False(ExternalControlModel.StillListed(Nothing, "d1", "k1"))
        Assert.False(ExternalControlModel.StillListed(New List(Of ExternalControlController)(), "d1", "k1"))
    End Sub

    <Fact>
    Public Sub DeviceDisplayNameIsTheNameElseTheCutId()
        Assert.Equal("Phone", ExternalControlModel.DeviceDisplayName(Controller("d1", "k1", "Phone")))
        Dim unnamed As ExternalControlController = Controller("0123456789abcdef", "k1", "  ")
        Assert.Equal(ExternalControlModel.CutWithDots("0123456789abcdef", 8), ExternalControlModel.DeviceDisplayName(unnamed))
    End Sub

    <Fact>
    Public Sub SaveChoiceWritesThroughTheEntryWriter()
        Dim ctl As ExternalControlController = Controller("d1", "k1")
        Dim box As RemoteControlSettings() = {RemoteControlSettings.Off.WithListening(True).TickController("e1", "d1", "k1", "Phone")}
        Dim entry As New ExternalControlEntry("e1", "Server",
            Function() CType(New ExternalControlController() {ctl}, IReadOnlyList(Of ExternalControlController)),
            Function() box(0),
            Function(change)
                box(0) = change(box(0))
                Return True
            End Function)
        Assert.True(ExternalControlModel.SaveChoice(entry, True, ctl, RemoteControlRisk.Safe, ExternalControlChoice.Ask))
        Assert.Equal(ExternalControlChoice.Ask, ExternalControlModel.ChoiceOf(box(0).Controller("e1", "d1"), RemoteControlRisk.Safe))
        Assert.True(ExternalControlModel.SaveChoice(entry, True, ctl, RemoteControlRisk.Safe, ExternalControlChoice.NoAccess))
        Assert.Equal(ExternalControlChoice.NoAccess, ExternalControlModel.ChoiceOf(box(0).Controller("e1", "d1"), RemoteControlRisk.Safe))
    End Sub

    <Fact>
    Public Sub SaveChoiceRefusesWhenSwitchOffOrDeviceGoneOrNoWriter()
        Dim ctl As ExternalControlController = Controller("d1", "k1")
        Dim writes As Integer = 0
        Dim writer As Func(Of Func(Of RemoteControlSettings, RemoteControlSettings), Boolean) =
            Function(change)
                writes += 1
                Return True
            End Function
        Dim listedEntry As New ExternalControlEntry("e1", "Server", Function() CType(New ExternalControlController() {ctl}, IReadOnlyList(Of ExternalControlController)), Nothing, writer)
        Dim goneEntry As New ExternalControlEntry("e1", "Server", Function() CType(New ExternalControlController() {Controller("d1", "other")}, IReadOnlyList(Of ExternalControlController)), Nothing, writer)
        Dim noWriter As New ExternalControlEntry("e1", "Server", Function() CType(New ExternalControlController() {ctl}, IReadOnlyList(Of ExternalControlController)), Nothing, Nothing)
        Dim noList As New ExternalControlEntry("e1", "Server", Nothing, Nothing, writer)

        Assert.False(ExternalControlModel.SaveChoice(listedEntry, False, ctl, RemoteControlRisk.Safe, ExternalControlChoice.Ask))
        Assert.False(ExternalControlModel.SaveChoice(goneEntry, True, ctl, RemoteControlRisk.Safe, ExternalControlChoice.Ask))
        Assert.False(ExternalControlModel.SaveChoice(noWriter, True, ctl, RemoteControlRisk.Safe, ExternalControlChoice.Ask))
        Assert.False(ExternalControlModel.SaveChoice(noList, True, ctl, RemoteControlRisk.Safe, ExternalControlChoice.Ask))
        Assert.Equal(0, writes)
        Assert.True(ExternalControlModel.SaveChoice(listedEntry, True, ctl, RemoteControlRisk.Safe, ExternalControlChoice.Ask))
        Assert.Equal(1, writes)
    End Sub

End Class
