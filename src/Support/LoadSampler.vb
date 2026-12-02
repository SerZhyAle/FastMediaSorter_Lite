Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

#If Not NETFRAMEWORK Then
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Globalization
Imports System.Text
Imports System.Threading

''' <summary>
''' Periodic load samples for a long-run load study: one <c>Load sample:</c> line per interval about this
''' process (CPU over the interval, total CPU, working set, private bytes, handles, threads, managed heap,
''' GC counts) and one line per watched process found by name (the same OS figures, no managed ones).
'''
''' Off in a release build; every 60 s in the debug-logging build (<c>build.ps1 -DebugLogging</c>, which
''' defines <c>FMS_DEBUG_LOGGING</c>). The environment variable <c>FMS_LOAD_SAMPLE_SECONDS</c> overrides
''' the build default on any build: <c>0</c> is off, other values are clamped to 5..86400 s.
'''
''' A figure the operating system refuses (CPU times of a process in another account) is written as
''' <c>n/a</c>, never guessed. A sampling failure is swallowed: it must never affect the program.
''' Mainline only (the net48 fallback gets no new features).
''' </summary>
Friend NotInheritable Class LoadSampler

    Friend Const EnvironmentVariable As String = "FMS_LOAD_SAMPLE_SECONDS"
    Friend Const MinimumSeconds As Integer = 5
    Friend Const MaximumSeconds As Integer = 86400

#If FMS_DEBUG_LOGGING Then
    Friend Const BuildDefaultSeconds As Integer = 60
    Friend Const BuildFlavour As String = "debug-logging"
#Else
    Friend Const BuildDefaultSeconds As Integer = 0
    Friend Const BuildFlavour As String = "release"
#End If

    Private Shared ReadOnly StartGate As New Object()
    Private Shared running As LoadSampler

    Private ReadOnly writeLine As Action(Of String)
    Private ReadOnly watched As String()
    Private ReadOnly intervalMs As Integer
    Private ReadOnly sampleGate As New Object()
    Private ReadOnly previousCpu As New Dictionary(Of Integer, TimeSpan)()
    Private previousWall As Long
    Private timer As System.Threading.Timer

    Private Sub New(writeLine As Action(Of String), intervalSeconds As Integer, watched As String())
        Me.writeLine = writeLine
        Me.intervalMs = intervalSeconds * 1000
        Me.watched = If(watched, Array.Empty(Of String)())
    End Sub

    ''' <summary>The interval in seconds: the environment value when it is a whole number (0 = off,
    ''' others clamped), otherwise the build default (0 = off).</summary>
    Friend Shared Function ResolveIntervalSeconds(environmentValue As String, buildDefault As Integer) As Integer
        Dim chosen As Integer = buildDefault
        Dim parsed As Integer
        If Not String.IsNullOrWhiteSpace(environmentValue) AndAlso
           Integer.TryParse(environmentValue.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, parsed) Then
            chosen = parsed
        End If
        If chosen <= 0 Then Return 0
        Return Math.Min(MaximumSeconds, Math.Max(MinimumSeconds, chosen))
    End Function

    ''' <summary>Starts sampling once per process; later calls and an interval of 0 do nothing.
    ''' Returns the interval in seconds that runs, 0 when sampling is off.</summary>
    Friend Shared Function Start(writeLine As Action(Of String), ParamArray watchedProcessNames As String()) As Integer
        If writeLine Is Nothing Then Return 0
        Try
            Dim seconds As Integer = ResolveIntervalSeconds(Environment.GetEnvironmentVariable(EnvironmentVariable), BuildDefaultSeconds)
            If seconds = 0 Then Return 0
            SyncLock StartGate
                If running IsNot Nothing Then Return running.intervalMs \ 1000
                Dim sampler As New LoadSampler(writeLine, seconds, watchedProcessNames)
                writeLine(Stamp(DateTime.Now) & " Load sampling on: every " & seconds.ToString(CultureInfo.InvariantCulture) &
                          " s; build=" & BuildFlavour & "; processors=" & Environment.ProcessorCount.ToString(CultureInfo.InvariantCulture) &
                          "; watched=" & If(sampler.watched.Length = 0, "none", String.Join(",", sampler.watched)))
                sampler.previousWall = Stopwatch.GetTimestamp()
                sampler.timer = New System.Threading.Timer(AddressOf sampler.OnTick, Nothing, 0, sampler.intervalMs)
                running = sampler
                Return seconds
            End SyncLock
        Catch
            Return 0
        End Try
    End Function

    Private Sub OnTick(state As Object)
        ' A slow tick (a paused process, a busy disk) must not stack a second sample on top of it.
        If Not Monitor.TryEnter(sampleGate) Then Return
        Try
            For Each line In SampleOnce()
                writeLine(line)
            Next
        Catch
        Finally
            Monitor.Exit(sampleGate)
        End Try
    End Sub

    ''' <summary>One round of samples: this process first, then every watched name.</summary>
    Friend Function SampleOnce() As List(Of String)
        Dim lines As New List(Of String)
        Dim now As DateTime = DateTime.Now
        Dim wallNow As Long = Stopwatch.GetTimestamp()
        Dim wallSeconds As Double = (wallNow - previousWall) / CDbl(Stopwatch.Frequency)
        previousWall = wallNow
        Dim seen As New HashSet(Of Integer)

        Using self As Process = Process.GetCurrentProcess()
            Dim reading As ProcessReading = Read(self, wallSeconds, seen)
            reading.ManagedHeapBytes = GC.GetTotalMemory(False)
            reading.Gen0 = GC.CollectionCount(0)
            reading.Gen1 = GC.CollectionCount(1)
            reading.Gen2 = GC.CollectionCount(2)
            reading.HasManaged = True
            lines.Add(FormatLine(now, reading))
        End Using

        For Each name In watched
            Dim found As Process() = Array.Empty(Of Process)()
            Try
                found = Process.GetProcessesByName(name)
            Catch
            End Try
            If found.Length = 0 Then
                lines.Add(Stamp(now) & " Load sample: proc=" & name & " not running")
            End If
            For Each p In found
                Try
                    lines.Add(FormatLine(now, Read(p, wallSeconds, seen)))
                Catch
                Finally
                    p.Dispose()
                End Try
            Next
        Next

        ' Forget processes that ended, so a reused id never inherits an old CPU total.
        Dim gone As New List(Of Integer)
        For Each pid In previousCpu.Keys
            If Not seen.Contains(pid) Then gone.Add(pid)
        Next
        For Each pid In gone
            previousCpu.Remove(pid)
        Next
        Return lines
    End Function

    Private Function Read(p As Process, wallSeconds As Double, seen As HashSet(Of Integer)) As ProcessReading
        Dim r As New ProcessReading With {.Name = p.ProcessName, .Pid = p.Id}
        seen.Add(r.Pid)
        Try : r.WorkingSetBytes = p.WorkingSet64 : Catch : r.WorkingSetBytes = -1 : End Try
        Try : r.PrivateBytes = p.PrivateMemorySize64 : Catch : r.PrivateBytes = -1 : End Try
        Try : r.HandleCount = p.HandleCount : Catch : r.HandleCount = -1 : End Try
        Try : r.Threads = p.Threads.Count : Catch : r.Threads = -1 : End Try
        Try
            Dim cpu As TimeSpan = p.TotalProcessorTime
            r.CpuTotalSeconds = cpu.TotalSeconds
            Dim before As TimeSpan
            If previousCpu.TryGetValue(r.Pid, before) Then
                r.CpuPercent = CpuPercent((cpu - before).TotalSeconds, wallSeconds, Environment.ProcessorCount)
            End If
            previousCpu(r.Pid) = cpu
        Catch
            r.CpuTotalSeconds = -1
        End Try
        Try : r.UptimeSeconds = (DateTime.Now - p.StartTime).TotalSeconds : Catch : r.UptimeSeconds = -1 : End Try
        Return r
    End Function

    ''' <summary>The share of the whole machine used over the interval, in percent (100 = every
    ''' processor busy); -1 when there is no interval to judge.</summary>
    Friend Shared Function CpuPercent(cpuSeconds As Double, wallSeconds As Double, processors As Integer) As Double
        If wallSeconds <= 0 OrElse processors <= 0 OrElse cpuSeconds < 0 Then Return -1
        Return cpuSeconds / (wallSeconds * processors) * 100.0
    End Function

    ''' <summary>One sample line, invariant culture, key=value pairs; a missing figure is n/a.</summary>
    Friend Shared Function FormatLine(at As DateTime, r As ProcessReading) As String
        Dim b As New StringBuilder()
        b.Append(Stamp(at)).Append(" Load sample: proc=").Append(r.Name)
        b.Append(" pid=").Append(r.Pid.ToString(CultureInfo.InvariantCulture))
        b.Append(" up=").Append(Whole(r.UptimeSeconds, "s"))
        b.Append(" cpu=").Append(If(r.CpuPercent < 0, "n/a", r.CpuPercent.ToString("0.0", CultureInfo.InvariantCulture) & "%"))
        b.Append(" cpuTotal=").Append(If(r.CpuTotalSeconds < 0, "n/a", r.CpuTotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) & "s"))
        b.Append(" ws=").Append(Megabytes(r.WorkingSetBytes))
        b.Append(" private=").Append(Megabytes(r.PrivateBytes))
        b.Append(" handles=").Append(CountText(r.HandleCount))
        b.Append(" threads=").Append(CountText(r.Threads))
        If r.HasManaged Then
            b.Append(" gcHeap=").Append(Megabytes(r.ManagedHeapBytes))
            b.Append(" gc0=").Append(r.Gen0.ToString(CultureInfo.InvariantCulture))
            b.Append(" gc1=").Append(r.Gen1.ToString(CultureInfo.InvariantCulture))
            b.Append(" gc2=").Append(r.Gen2.ToString(CultureInfo.InvariantCulture))
        End If
        Return b.ToString()
    End Function

    Private Shared Function Stamp(at As DateTime) As String
        Return at.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
    End Function

    Private Shared Function Megabytes(bytes As Long) As String
        If bytes < 0 Then Return "n/a"
        Return (bytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) & "MB"
    End Function

    Private Shared Function CountText(value As Integer) As String
        Return If(value < 0, "n/a", value.ToString(CultureInfo.InvariantCulture))
    End Function

    Private Shared Function Whole(value As Double, unit As String) As String
        If value < 0 Then Return "n/a"
        Return Math.Floor(value).ToString("0", CultureInfo.InvariantCulture) & unit
    End Function

    ''' <summary>The figures of one process at one moment; -1 marks a figure that could not be read.</summary>
    Friend NotInheritable Class ProcessReading
        Friend Name As String = ""
        Friend Pid As Integer
        Friend UptimeSeconds As Double = -1
        Friend CpuPercent As Double = -1
        Friend CpuTotalSeconds As Double = -1
        Friend WorkingSetBytes As Long = -1
        Friend PrivateBytes As Long = -1
        Friend HandleCount As Integer = -1
        Friend Threads As Integer = -1
        Friend HasManaged As Boolean
        Friend ManagedHeapBytes As Long = -1
        Friend Gen0 As Integer
        Friend Gen1 As Integer
        Friend Gen2 As Integer
    End Class

    ''' <summary>Tests only: a sampler that is not started, for one direct <see cref="SampleOnce"/>.</summary>
    Friend Shared Function CreateForTesting(watchedProcessNames As String()) As LoadSampler
        Dim sampler As New LoadSampler(AddressOf DiscardLine, MinimumSeconds, watchedProcessNames)
        sampler.previousWall = Stopwatch.GetTimestamp()
        Return sampler
    End Function

    Private Shared Sub DiscardLine(line As String)
    End Sub

End Class
#End If
