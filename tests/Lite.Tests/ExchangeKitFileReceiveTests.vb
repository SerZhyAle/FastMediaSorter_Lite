#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports Xunit

''' <summary>FMSWIN-0938: the pure parts of the kit's file receive - the typed outcomes, safe names, placing, the inbox record.</summary>
Public Class ExchangeKitFileReceiveTests

    <Fact>
    Public Sub SignInAgainWinsOverEverything()
        Assert.Equal(ExchangeKitReceiveOutcome.SignInAgain, ExchangeKitFileReceive.Gate(True, True, True, True))
        Assert.Equal(ExchangeKitReceiveOutcome.SignInAgain, ExchangeKitFileReceive.Gate(True, False, False, False))
    End Sub

    <Fact>
    Public Sub AServerWithoutFilesIsUnsupported()
        Assert.Equal(ExchangeKitReceiveOutcome.UnsupportedByServer, ExchangeKitFileReceive.Gate(False, True, False, True))
    End Sub

    <Fact>
    Public Sub OfflineAndMissingKeyAndOpen()
        Assert.Equal(ExchangeKitReceiveOutcome.Offline, ExchangeKitFileReceive.Gate(False, False, True, True))
        Assert.Equal(ExchangeKitReceiveOutcome.MissingOwnKey, ExchangeKitFileReceive.Gate(False, True, True, False))
        Assert.False(ExchangeKitFileReceive.Gate(False, True, True, True).HasValue)
    End Sub

    <Theory>
    <InlineData("CON.txt", "_CON.txt")>
    <InlineData("a/b\c.txt", "a_b_c.txt")>
    <InlineData("name. ", "name")>
    <InlineData("", "file")>
    <InlineData("..", "file")>
    Public Sub NamesAreSafe(given As String, expected As String)
        Assert.Equal(expected, ExchangeKitFileReceive.SafeName(given))
    End Sub

    <Fact>
    Public Sub PlacingNeverOverwrites()
        Dim root As String = Path.Combine(Path.GetTempPath(), "fmswin-0938-" & Guid.NewGuid().ToString("N"))
        Try
            Directory.CreateDirectory(root)
            File.WriteAllText(Path.Combine(root, "a.txt"), "old")
            Dim t1 As String = Path.Combine(root, "t1.tmp")
            Dim t2 As String = Path.Combine(root, "t2.tmp")
            File.WriteAllText(t1, "one")
            File.WriteAllText(t2, "two")
            Dim placed = ExchangeKitFileReceive.Place(Path.Combine(root, "in"), {"a.txt", "a.txt"}, {t1, t2})
            Assert.Equal(Path.Combine(root, "in", "a.txt"), placed(0))
            Assert.Equal(Path.Combine(root, "in", "a (2).txt"), placed(1))
            Assert.Equal("two", File.ReadAllText(placed(1)))
            Dim t3 As String = Path.Combine(root, "t3.tmp")
            File.WriteAllText(t3, "three")
            Dim again = ExchangeKitFileReceive.Place(Path.Combine(root, "in"), {"a.txt"}, {t3})
            Assert.Equal(Path.Combine(root, "in", "a (3).txt"), again(0))
            Assert.Equal("old", File.ReadAllText(Path.Combine(root, "a.txt")))
        Finally
            Directory.Delete(root, True)
        End Try
    End Sub

    <Fact>
    Public Sub QueueRecordNeedsEveryMember()
        Dim rec As ExchangeKitFileReceive.QueueRecord = Nothing
        Assert.True(ExchangeKitFileReceive.QueueRecord.TryParse("{""transferId"":""t"",""sourceDeviceId"":""s"",""size"":5,""box"":{}}", rec))
        Assert.Equal(5L, rec.Size)
        Assert.False(ExchangeKitFileReceive.QueueRecord.TryParse("{""transferId"":""t"",""size"":5,""box"":{}}", rec))
        Assert.False(ExchangeKitFileReceive.QueueRecord.TryParse("{""transferId"":""t"",""sourceDeviceId"":""s"",""size"":-1,""box"":{}}", rec))
        Assert.False(ExchangeKitFileReceive.QueueRecord.TryParse("not json", rec))
    End Sub

End Class
#End If
