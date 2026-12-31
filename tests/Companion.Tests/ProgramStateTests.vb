Option Strict On

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Net
Imports System.Text.Json
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>PROGRAM-STATE 0.1, producer side (FMSWIN-1629): the shape of the catalog vector <c>sharemanager-shared.json</c>.</summary>
Public Class ProgramStateTests

    Private Shared ReadOnly Changed As New DateTime(2026, 12, 31, 10, 20, 0, DateTimeKind.Utc)

    <Fact>
    Public Sub The_shared_fact_has_the_contract_shape()
        Using doc = JsonDocument.Parse(ProgramStateFile.BuildJson(4243, 2, 1, Changed))
            Assert.Equal(1, doc.RootElement.GetProperty("schemaVersion").GetInt32())
            Assert.Equal(4243, doc.RootElement.GetProperty("processId").GetInt32())
            Dim fact = doc.RootElement.GetProperty("facts")(0)
            Assert.Equal("shared", fact.GetProperty("id").GetString())
            Assert.Equal("none", fact.GetProperty("level").GetString())
            Assert.Equal("2 / 1", fact.GetProperty("value").GetString())
            Assert.Equal("2026-12-31T10:20:00Z", fact.GetProperty("changedUtc").GetString())
            Assert.Equal("Folders shared: 2, devices connected: 1.", fact.GetProperty("text").GetProperty("en").GetString())
            Assert.Equal("folders", fact.GetProperty("open").GetProperty("page").GetString())
        End Using
    End Sub

    <Fact>
    Public Sub Nothing_shared_and_nobody_connected_is_no_fact()
        Using doc = JsonDocument.Parse(ProgramStateFile.BuildJson(1, 0, 0, Changed))
            Assert.Equal(0, doc.RootElement.GetProperty("facts").GetArrayLength())
        End Using
    End Sub

    <Fact>
    Public Sub A_packaged_producer_writes_the_package_path()
        Assert.Equal("C:\L\FastMediaSorterCompanion\program-state.json", ProgramStateFile.PathFor("C:\L", ""))
        Assert.Equal("C:\L\Packages\P_x\LocalCache\Local\FastMediaSorterCompanion\program-state.json", ProgramStateFile.PathFor("C:\L", "P_x"))
    End Sub

    <Fact>
    Public Sub Devices_are_distinct_other_machines_on_the_serving_ports()
        Dim here = IPAddress.Parse("192.168.1.2")
        Dim list = New List(Of (Local As IPEndPoint, Remote As IPEndPoint)) From {
            (New IPEndPoint(here, 22022), New IPEndPoint(IPAddress.Parse("192.168.1.5"), 1)),
            (New IPEndPoint(here, 22022), New IPEndPoint(IPAddress.Parse("::ffff:192.168.1.5"), 2)),
            (New IPEndPoint(here, 22022), New IPEndPoint(IPAddress.Loopback, 3)),
            (New IPEndPoint(here, 22022), New IPEndPoint(here, 4)),
            (New IPEndPoint(here, 80), New IPEndPoint(IPAddress.Parse("192.168.1.6"), 5))}
        Assert.Equal(1, ProgramStateFile.CountDevices(list, New HashSet(Of Integer) From {22022}))
    End Sub

    <Fact>
    Public Sub The_file_is_written_on_change_only_and_removed()
        Dim folder = Path.Combine(Path.GetTempPath(), "fms-state-" & Guid.NewGuid().ToString("N"))
        Dim target = Path.Combine(folder, ProgramStateFile.FileName)
        Try
            Dim state As New ProgramStateFile(target, 7)
            Assert.True(state.Publish(1, 0, Changed))
            Assert.False(state.Publish(1, 0, Changed.AddMinutes(1)))
            Assert.True(state.Publish(1, 1, Changed.AddMinutes(2)))
            Assert.NotEqual(CByte(&HEF), File.ReadAllBytes(target)(0))
            state.Remove()
            Assert.False(File.Exists(target))
        Finally
            If Directory.Exists(folder) Then Directory.Delete(folder, True)
        End Try
    End Sub

End Class
