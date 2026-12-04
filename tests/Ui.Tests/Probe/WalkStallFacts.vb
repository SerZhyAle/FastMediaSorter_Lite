Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Diagnostics
Imports System.Globalization
Imports System.Threading
Imports System.Windows.Threading
Imports Sza.UiKit.Probe
Imports Xunit

''' <summary>FMSWIN-0451: the layout walk's watchdog. A body that never returns ends the call with a named exception that
''' carries where the probe was (scene, phase, the last phases), and the thread it spun on refuses every later run at
''' once, so one stall is one failing verdict and not a hung test host. Each fact runs its own stalled body on an
''' isolated dispatcher, never on the shared one, and ends in well under five seconds.</summary>
<Collection("UiSerial")>
<Trait("Kind", "UiKit")>
Public NotInheritable Class WalkStallFacts

    ''' <summary>The stall bound the facts give the watcher; the real walk gives it thirty seconds.</summary>
    Private Shared ReadOnly FactBound As TimeSpan = TimeSpan.FromMilliseconds(750)

    <Fact>
    Public Sub StalledBodyEndsWithTheSceneAndPhaseItWasIn()
        Dim isolated As Dispatcher = Sta.CreateIsolated()
        Dim release As New ManualResetEventSlim(False)
        Dim reached As New ManualResetEventSlim(False)
        Try
            ProbeTrail.Reset()
            Dim clock As Stopwatch = Stopwatch.StartNew()
            Dim stall As StaStallException = Assert.Throws(Of StaStallException)(
                Sub()
                    Sta.RunBounded(
                        Sub()
                            ProbeTrail.BeginScene("fixture/never-returns ru scale=225% interface=150%")
                            ProbeTrail.Phase("Root.Measure")
                            ProbeTrail.Phase("SettleDpi pass 3")
                            reached.Set()
                            release.Wait()
                        End Sub,
                        Function(elapsed) If(elapsed >= FactBound, "layout walk stalled - " & ProbeTrail.Describe(), Nothing),
                        isolated)
                End Sub)
            clock.Stop()

            Assert.True(reached.IsSet, "The stalled body never started, so the report below is not the body's.")
            Assert.Contains("layout walk stalled", stall.Message)
            Assert.Contains("fixture/never-returns ru scale=225% interface=150%", stall.Message)
            Assert.Contains("in phase 'SettleDpi pass 3'", stall.Message)
            Assert.Contains("Root.Measure > SettleDpi pass 3", stall.Message)
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(4),
                        $"The watcher took {clock.Elapsed.TotalMilliseconds:0} ms to end a stalled body.")
        Finally
            release.Set()
            Sta.Release(isolated)
            ProbeTrail.Reset()
        End Try
    End Sub

    <Fact>
    Public Sub AbandonedThreadRefusesALaterRunAtOnce()
        Dim isolated As Dispatcher = Sta.CreateIsolated()
        Dim release As New ManualResetEventSlim(False)
        Try
            Assert.Throws(Of StaStallException)(
                Sub()
                    Sta.RunBounded(Sub() release.Wait(),
                                   Function(elapsed) If(elapsed >= FactBound, "first run stalled", Nothing),
                                   isolated)
                End Sub)

            Dim ran As Boolean = False
            Dim asked As Boolean = False
            Dim clock As Stopwatch = Stopwatch.StartNew()
            Dim refused As StaStallException = Assert.Throws(Of StaStallException)(
                Sub()
                    Sta.RunBounded(Sub() ran = True,
                                   Function(elapsed)
                                       asked = True
                                       Return Nothing
                                   End Function,
                                   isolated)
                End Sub)
            clock.Stop()

            Assert.False(ran, "A run on an abandoned thread must not start.")
            Assert.False(asked, "A run on an abandoned thread must not even be watched.")
            Assert.Contains("first run stalled", refused.Message)
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(1),
                        $"The refusal took {clock.Elapsed.TotalMilliseconds:0} ms; it must not wait behind the spin.")
        Finally
            release.Set()
            Sta.Release(isolated)
        End Try
    End Sub

    <Fact>
    Public Sub BodyThatReturnsIsNeverReportedAsAStall()
        Dim isolated As Dispatcher = Sta.CreateIsolated()
        Try
            Dim ran As Boolean = False
            Sta.RunBounded(Sub() ran = True, Function(elapsed) "must not be reported", isolated)
            Assert.True(ran)

            Dim thrown As Exception = Assert.ThrowsAny(Of Exception)(
                Sub() Sta.RunBounded(Sub() Throw New InvalidOperationException("seeded body failure"),
                                     Function(elapsed) Nothing, isolated))
            Assert.IsNotType(Of StaStallException)(thrown)
            Assert.Contains("seeded body failure", thrown.Message)

            ' A body that threw is a failure of the body, not of the thread: the next run goes through.
            Dim again As Boolean = False
            Sta.RunBounded(Sub() again = True, Function(elapsed) Nothing, isolated)
            Assert.True(again)
        Finally
            Sta.Release(isolated)
        End Try
    End Sub

    <Fact>
    Public Sub TrailNamesTheSceneAndKeepsOnlyTheLastPhases()
        ProbeTrail.Reset()
        Try
            Assert.Equal(-1L, ProbeTrail.SceneAgeMs())
            Assert.Equal("no probe scene had started", ProbeTrail.Describe())

            ProbeTrail.Phase("before any scene")
            Assert.Equal("no probe scene had started", ProbeTrail.Describe())

            ProbeTrail.BeginScene("alpha/beta ru default")
            Assert.True(ProbeTrail.SceneAgeMs() >= 0L)
            For i As Integer = 1 To 12
                ProbeTrail.Phase("phase-" & i.ToString(CultureInfo.InvariantCulture))
            Next

            Dim text As String = ProbeTrail.Describe()
            Assert.Contains("scene [alpha/beta ru default]", text)
            Assert.Contains("in phase 'phase-12'", text)
            Assert.EndsWith("phase-5 > phase-6 > phase-7 > phase-8 > phase-9 > phase-10 > phase-11 > phase-12", text)
            Assert.DoesNotContain("phase-4", text)
            Assert.DoesNotContain("before any scene", text)

            ProbeTrail.BeginScene("gamma/delta en empty")
            Dim following As String = ProbeTrail.Describe()
            Assert.Contains("scene [gamma/delta en empty]", following)
            Assert.DoesNotContain("phase-12", following)

            ProbeTrail.Reset()
            Assert.Equal(-1L, ProbeTrail.SceneAgeMs())
            Assert.Equal("no probe scene had started", ProbeTrail.Describe())
        Finally
            ProbeTrail.Reset()
        End Try
    End Sub

End Class
