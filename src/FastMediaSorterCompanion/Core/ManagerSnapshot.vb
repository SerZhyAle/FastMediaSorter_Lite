Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Collections.ObjectModel

''' <summary>The three tray icon states (STRUCTURE_SM 1.2, structure/sm-shell.md 7.3).</summary>
Friend Enum TrayState
    Idle = 0
    Sharing = 1
    OnAir = 2
End Enum

''' <summary>One part row of the overview state group (structure/sm-shell.md 4.3, 5.1).</summary>
Friend NotInheritable Class SnapshotPart
    Friend Shared ReadOnly Empty As New SnapshotPart()

    Friend Property Id As String = ""
    Friend Property Words As String = ""
    Friend Property Mark As OverviewMark = OverviewMark.Off
    ''' <summary>The one repair/open action offered on the row (structure/sm-shell.md 4.3, 5.5).</summary>
    Friend Property Action As ShellAction = ShellAction.None
    Friend Property ActionText As String = ""
    Friend Property Busy As Boolean
End Class

''' <summary>Summary of scheduled operations shared with the scheduled-operations window head group.</summary>
Friend NotInheritable Class ScheduledHeadFact
    Friend Property Count As Integer
    Friend Property Armed As Integer
    Friend Property Paused As Boolean
    Friend Property NextRun As DateTime?
    Friend Property AutostartOn As Boolean
End Class

''' <summary>
''' One immutable diagnostics snapshot read by the overview, tree badges, status line and tray
''' (structure/sm-shell.md section 5). A snapshot is swapped whole; no consumer reads a half-built state.
''' </summary>
Friend NotInheritable Class ManagerSnapshot

    Private ReadOnly _failedTokens As HashSet(Of String)
    Private ReadOnly _failedChecks As IReadOnlyList(Of DiagnosticLine)

    Friend Shared ReadOnly Empty As ManagerSnapshot = New ManagerSnapshot(
        DateTime.MinValue, Nothing, Array.Empty(Of DiagnosticLine)(),
        New Dictionary(Of String, SnapshotPart)(StringComparer.Ordinal),
        New SharingCounters(), New StepFacts(), "", TrayState.Idle,
        0, OverviewMark.Off, False, 0, False, "", New ScheduledHeadFact(),
        False, False, ExchangeRunKind.Unreadable, Array.Empty(Of DiagnosticLine)())

    Friend ReadOnly Property TakenAt As DateTime
    Friend ReadOnly Property TakenAtOrNothing As DateTime?
        Get
            Return If(TakenAt = DateTime.MinValue, CType(Nothing, DateTime?), TakenAt)
        End Get
    End Property
    Friend ReadOnly Property FullRunAt As DateTime?
    Friend ReadOnly Property Lines As IReadOnlyList(Of DiagnosticLine)
    Friend ReadOnly Property Parts As IReadOnlyDictionary(Of String, SnapshotPart)
    Friend ReadOnly Property Counters As SharingCounters
    Friend ReadOnly Property Steps As StepFacts
    ''' <summary>The host sentence of the status line at rest, without the autostart tail.</summary>
    Friend ReadOnly Property BackgroundLine As String
    Friend ReadOnly Property Tray As TrayState
    Friend ReadOnly Property FailedCount As Integer
    Friend ReadOnly Property WorstTone As OverviewMark
    Friend ReadOnly Property HasProblem As Boolean
    Friend ReadOnly Property EnabledOperations As Integer
    Friend ReadOnly Property OnAir As Boolean
    Friend ReadOnly Property OnAirSource As String
    Friend ReadOnly Property ScheduledHead As ScheduledHeadFact
    Friend ReadOnly Property BroadcastsOffered As Boolean
    Friend ReadOnly Property BroadcastsReason As String
    Friend ReadOnly Property ExchangeServerInstalled As Boolean
    Friend ReadOnly Property ExchangeServerKind As ExchangeRunKind
    Friend ReadOnly Property WorkerAnsweredOnce As Boolean

    Friend Sub New(takenAt As DateTime,
                   fullRunAt As DateTime?,
                   lines As IList(Of DiagnosticLine),
                   parts As IDictionary(Of String, SnapshotPart),
                   counters As SharingCounters,
                   steps As StepFacts,
                   backgroundLine As String,
                   tray As TrayState,
                   failedCount As Integer,
                   worstTone As OverviewMark,
                   hasProblem As Boolean,
                   enabledOperations As Integer,
                   onAir As Boolean,
                   onAirSource As String,
                   scheduledHead As ScheduledHeadFact,
                   broadcastsOffered As Boolean,
                   exchangeServerInstalled As Boolean,
                   exchangeServerKind As ExchangeRunKind,
                   failedChecks As IList(Of DiagnosticLine),
                   Optional workerAnsweredOnce As Boolean = False,
                   Optional broadcastsReason As String = "")
        Me.TakenAt = takenAt
        Me.FullRunAt = fullRunAt
        Dim safeLines As New List(Of DiagnosticLine)()
        If lines IsNot Nothing Then safeLines.AddRange(lines)
        Me.Lines = New ReadOnlyCollection(Of DiagnosticLine)(safeLines)
        Dim copyParts As New Dictionary(Of String, SnapshotPart)(StringComparer.Ordinal)
        If parts IsNot Nothing Then
            For Each kvp In parts
                copyParts(kvp.Key) = kvp.Value
            Next
        End If
        Me.Parts = New ReadOnlyDictionary(Of String, SnapshotPart)(copyParts)
        Me.Counters = If(counters, New SharingCounters())
        Me.Steps = If(steps, New StepFacts())
        Me.BackgroundLine = If(backgroundLine, "")
        Me.Tray = tray
        Me.FailedCount = failedCount
        Me.WorstTone = worstTone
        Me.HasProblem = hasProblem
        Me.EnabledOperations = enabledOperations
        Me.OnAir = onAir
        Me.OnAirSource = If(onAirSource, "")
        Me.ScheduledHead = If(scheduledHead, New ScheduledHeadFact())
        Me.BroadcastsOffered = broadcastsOffered
        Me.BroadcastsReason = If(broadcastsReason, "")
        Me.ExchangeServerInstalled = exchangeServerInstalled
        Me.ExchangeServerKind = exchangeServerKind
        Me.WorkerAnsweredOnce = workerAnsweredOnce

        Dim orderedFailed As New List(Of DiagnosticLine)()
        If failedChecks IsNot Nothing Then orderedFailed.AddRange(failedChecks)
        _failedChecks = New ReadOnlyCollection(Of DiagnosticLine)(orderedFailed)

        _failedTokens = New HashSet(Of String)(StringComparer.Ordinal)
        For Each line As DiagnosticLine In safeLines
            If line IsNot Nothing AndAlso line.Verdict = DiagnosticVerdict.Fails Then
                _failedTokens.Add(DiagnosticsModel.CheckToken(line.Check))
            End If
        Next
    End Sub

    ''' <summary>True when at least one check with the given <see cref="DiagnosticsModel.CheckToken"/> failed.</summary>
    Friend Function Fails(token As String) As Boolean
        If String.IsNullOrEmpty(token) Then Return False
        Return _failedTokens.Contains(token)
    End Function

    ''' <summary>The failing lines ordered worst-first per structure/sm-shell.md 4.4.</summary>
    Friend Function FailedChecks() As IReadOnlyList(Of DiagnosticLine)
        Return _failedChecks
    End Function

    ''' <summary>Returns the part snapshot for <paramref name="id"/>, or <see cref="SnapshotPart.Empty"/>.</summary>
    Friend Function Part(id As String) As SnapshotPart
        If String.IsNullOrEmpty(id) Then Return SnapshotPart.Empty
        Dim value As SnapshotPart = Nothing
        Return If(Parts.TryGetValue(id, value), value, SnapshotPart.Empty)
    End Function

End Class
