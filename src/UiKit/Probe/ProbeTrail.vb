Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports System.Threading

Namespace Probe

    ''' <summary>Where a layout probe is, readable from another thread (FMSWIN-0451). The probe runs on the one WPF
    ''' thread; when that thread does not return it cannot say where it is, and a .NET process cannot take another
    ''' thread's stack. So every stage names itself here first and a watcher reads the last names: the scene being laid
    ''' out, the phase it is in and for how long, and the last few phases - a loop shows as a repeating chain.</summary>
    Friend NotInheritable Class ProbeTrail

        Private Const MaxChain As Integer = 8

        ''' <summary>One immutable state, swapped whole, so a reader on another thread never sees half of an update.</summary>
        Private NotInheritable Class Mark
            Friend Shared ReadOnly Empty As New Mark("", 0L, "", 0L, Array.Empty(Of String)())

            Friend ReadOnly Scene As String
            Friend ReadOnly SceneStartMs As Long
            Friend ReadOnly Phase As String
            Friend ReadOnly PhaseStartMs As Long
            Friend ReadOnly Chain As String()

            Friend Sub New(scene As String, sceneStartMs As Long, phase As String, phaseStartMs As Long, chain As String())
                Me.Scene = scene
                Me.SceneStartMs = sceneStartMs
                Me.Phase = phase
                Me.PhaseStartMs = phaseStartMs
                Me.Chain = chain
            End Sub
        End Class

        Private Shared _mark As Mark = Mark.Empty

        Private Sub New()
        End Sub

        ''' <summary>Forgets the last run, so a watcher of the next one does not read the old scene.</summary>
        Friend Shared Sub Reset()
            Volatile.Write(_mark, Mark.Empty)
        End Sub

        ''' <summary>A new scene starts: its identity, a fresh clock, an empty chain.</summary>
        Friend Shared Sub BeginScene(scene As String)
            Dim now As Long = Environment.TickCount64
            Volatile.Write(_mark, New Mark(If(scene, ""), now, "scene start", now, Array.Empty(Of String)()))
        End Sub

        ''' <summary>The probe enters a phase. Marks nothing before a scene began.</summary>
        Friend Shared Sub Phase(name As String)
            Dim current As Mark = Volatile.Read(_mark)
            If current.SceneStartMs = 0L Then Return
            Dim keep As Integer = Math.Min(current.Chain.Length, MaxChain - 1)
            Dim grown(keep) As String
            Array.Copy(current.Chain, current.Chain.Length - keep, grown, 0, keep)
            grown(keep) = name
            Volatile.Write(_mark, New Mark(current.Scene, current.SceneStartMs, name, Environment.TickCount64, grown))
        End Sub

        ''' <summary>Milliseconds since the current scene began; -1 when no scene has begun since the last reset.</summary>
        Friend Shared Function SceneAgeMs() As Long
            Dim current As Mark = Volatile.Read(_mark)
            If current.SceneStartMs = 0L Then Return -1L
            Return Environment.TickCount64 - current.SceneStartMs
        End Function

        ''' <summary>The scene, its age, the current phase and its age, and the last phases - the text a stall reports.</summary>
        Friend Shared Function Describe() As String
            Dim current As Mark = Volatile.Read(_mark)
            If current.SceneStartMs = 0L Then Return "no probe scene had started"
            Dim now As Long = Environment.TickCount64
            Return String.Format(CultureInfo.InvariantCulture,
                                 "scene [{0}] running {1} ms; in phase '{2}' for {3} ms; last phases: {4}",
                                 current.Scene, now - current.SceneStartMs, current.Phase,
                                 now - current.PhaseStartMs, String.Join(" > ", current.Chain))
        End Function

    End Class

End Namespace
