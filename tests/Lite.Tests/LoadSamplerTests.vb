Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

#If Not NETFRAMEWORK Then
Imports System.Diagnostics
Imports Xunit

Public Class LoadSamplerTests

    <Theory>
    <InlineData(Nothing, 0, 0)>
    <InlineData(Nothing, 60, 60)>
    <InlineData("", 60, 60)>
    <InlineData("0", 60, 0)>
    <InlineData("-3", 60, 0)>
    <InlineData("2", 0, 5)>
    <InlineData(" 30 ", 0, 30)>
    <InlineData("999999", 0, 86400)>
    <InlineData("soon", 60, 60)>
    <InlineData("soon", 0, 0)>
    Public Sub IntervalTakesTheEnvironmentOverTheBuildDefaultAndClamps(environmentValue As String, buildDefault As Integer, expected As Integer)
        Assert.Equal(expected, LoadSampler.ResolveIntervalSeconds(environmentValue, buildDefault))
    End Sub

    <Fact>
    Public Sub CpuPercentIsTheShareOfAllProcessors()
        Assert.Equal(25.0, LoadSampler.CpuPercent(2.0, 2.0, 4), 6)
        Assert.Equal(-1.0, LoadSampler.CpuPercent(1.0, 0.0, 4))
    End Sub

    <Fact>
    Public Sub LineIsInvariantKeyValueAndMarksMissingFigures()
        Dim r As New LoadSampler.ProcessReading With {
            .Name = "fms-share-worker", .Pid = 42, .UptimeSeconds = 3600.7, .CpuPercent = 1.25,
            .CpuTotalSeconds = 12.0, .WorkingSetBytes = 10L * 1048576L, .PrivateBytes = -1, .HandleCount = 300, .Threads = -1}
        Dim line = LoadSampler.FormatLine(New DateTime(2026, 11, 28, 15, 4, 5), r)
        Assert.Equal("2026-11-28 15:04:05 Load sample: proc=fms-share-worker pid=42 up=3600s cpu=1.3% cpuTotal=12.0s ws=10.0MB private=n/a handles=300 threads=n/a", line)
    End Sub

    <Fact>
    Public Sub OneRoundSamplesThisProcessAndReportsAnAbsentWatchedName()
        Dim sampler = LoadSampler.CreateForTesting({"fms-no-such-process-for-test"})
        Dim lines = sampler.SampleOnce()
        Assert.Equal(2, lines.Count)
        Using self As Process = Process.GetCurrentProcess()
            Assert.Contains(" Load sample: proc=" & self.ProcessName & " pid=" & self.Id.ToString() & " ", lines(0))
        End Using
        Assert.Contains(" gcHeap=", lines(0))
        Assert.EndsWith(" Load sample: proc=fms-no-such-process-for-test not running", lines(1))
    End Sub

End Class
#End If
