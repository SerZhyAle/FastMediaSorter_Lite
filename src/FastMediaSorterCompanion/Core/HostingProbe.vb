Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic

''' <summary>
''' One value object per refresh of the Hosting page (ticket FMSWIN-0401, slice 12-A3; structure sm-settings 3.3 and 8.2.1):
''' the values the old <c>ApplyHostingState</c> read into label texts and <c>Visible</c> flags, held in one place and
''' read-only. <see cref="Take"/> reads the service manager and the local disk, so it runs inside a refresh, never in a
''' paint lambda; <see cref="ReadLive"/> blocks up to 1.2 s on the worker pipe.
''' </summary>
Friend NotInheritable Class HostingProbe

    ''' <summary>Test seam (formerly <c>Share_Settings_Form.HostingProbeOverride</c>): replaces the live worker probe,
    ''' which would otherwise connect to the pipe.</summary>
    Friend Shared Override As Func(Of WorkerResponse)

    Friend ReadOnly Property Mode As ServerFeatures.ServerHostMode
    Friend ReadOnly Property State As ServiceControl.ServiceState
    Friend ReadOnly Property CanSwitch As Boolean
    Friend ReadOnly Property CanManage As Boolean
    Friend ReadOnly Property Answering As Boolean
    Friend ReadOnly Property Status As WorkerStatus
    Friend ReadOnly Property RootCount As Integer
    Friend ReadOnly Property GrantRoots As List(Of String)
    Friend ReadOnly Property GrantReadOnlyRoots As List(Of String)
    Friend ReadOnly Property DataDir As String
    Friend ReadOnly Property IsOrdinary As Boolean

    Private Sub New(mode As ServerFeatures.ServerHostMode, state As ServiceControl.ServiceState,
                    canSwitch As Boolean, canManage As Boolean, answering As Boolean, status As WorkerStatus,
                    rootCount As Integer, grantRoots As List(Of String), grantReadOnlyRoots As List(Of String),
                    dataDir As String, isOrdinary As Boolean)
        Me.Mode = mode
        Me.State = state
        Me.CanSwitch = canSwitch
        Me.CanManage = canManage
        Me.Answering = answering
        Me.Status = status
        Me.RootCount = rootCount
        Me.GrantRoots = grantRoots
        Me.GrantReadOnlyRoots = grantReadOnlyRoots
        Me.DataDir = dataDir
        Me.IsOrdinary = isOrdinary
    End Sub

    Friend ReadOnly Property Installed As Boolean
        Get
            Return State <> ServiceControl.ServiceState.NotInstalled
        End Get
    End Property

    Friend ReadOnly Property Serving As Boolean
        Get
            Return State = ServiceControl.ServiceState.Running OrElse State = ServiceControl.ServiceState.Starting
        End Get
    End Property

    Friend ReadOnly Property Running As Boolean
        Get
            Return Status IsNot Nothing AndAlso Status.Running
        End Get
    End Property

    ''' <summary>The value half of the old <c>ApplyHostingState</c>. <paramref name="live"/> is the answer of a probe the
    ''' caller ran off the UI thread, or Nothing; with no live answer the last status the window holds stands in for it.</summary>
    Friend Shared Function Take(live As WorkerResponse, lastStatus As WorkerStatus) As HostingProbe
        Dim state As ServiceControl.ServiceState = ServiceControl.QueryState()
        Dim answering As Boolean = If(live IsNot Nothing, True, lastStatus IsNot Nothing)
        Dim st As WorkerStatus = If(live IsNot Nothing, live.Status, lastStatus)
        Dim roots As Integer = If(st IsNot Nothing AndAlso st.Roots IsNot Nothing, st.Roots.Count, 0)
        Dim installed As Boolean = state <> ServiceControl.ServiceState.NotInstalled
        ' Both grant lists come from the SAME status the folder list shows - never from a default: a writable root needs
        ' write access for the account that actually serves it.
        Dim grant As New List(Of String)()
        Dim grantReadOnly As New List(Of String)()
        If st IsNot Nothing AndAlso st.Roots IsNot Nothing Then
            For Each r As ShareFolder In st.Roots
                If Not String.IsNullOrEmpty(r.hostPath) Then
                    grant.Add(r.hostPath)
                    If r.readOnly Then grantReadOnly.Add(r.hostPath)
                End If
            Next
        End If
        Return New HostingProbe(ServerFeatures.HostMode(), state, ServiceControl.CanSwitchToService(),
                                installed AndAlso ServiceControl.CanManage(), answering, st, roots, grant, grantReadOnly,
                                ServiceControl.ActiveDataDir(), ServiceControl.IsOrdinaryEdition())
    End Function

    ''' <summary>The first paint, before a probe has returned: everything that decides which rows exist is local and cheap.</summary>
    Friend Shared Function TakeLocal(lastStatus As WorkerStatus) As HostingProbe
        Return Take(Nothing, lastStatus)
    End Function

    ''' <summary>Deterministic snapshot for UI kit fixtures and layout probes (ticket FMSWIN-0401, slice 12-D2).</summary>
    Friend Shared Function ForFixture(mode As ServerFeatures.ServerHostMode,
                                      state As ServiceControl.ServiceState,
                                      canSwitch As Boolean,
                                      canManage As Boolean,
                                      answering As Boolean,
                                      status As WorkerStatus,
                                      Optional dataDir As String = "C:\ProgramData\FastMediaSorter",
                                      Optional isOrdinary As Boolean = True) As HostingProbe
        Dim roots As Integer = If(status IsNot Nothing AndAlso status.Roots IsNot Nothing, status.Roots.Count, 0)
        Dim grant As New List(Of String)()
        Dim grantReadOnly As New List(Of String)()
        If status IsNot Nothing AndAlso status.Roots IsNot Nothing Then
            For Each r As ShareFolder In status.Roots
                If Not String.IsNullOrEmpty(r.hostPath) Then
                    grant.Add(r.hostPath)
                    If r.readOnly Then grantReadOnly.Add(r.hostPath)
                End If
            Next
        End If
        Return New HostingProbe(mode, state, canSwitch, canManage, answering, status, roots, grant, grantReadOnly,
                                If(dataDir, ""), isOrdinary)
    End Function

    ''' <summary>The live worker probe; blocks up to 1.2 s, so it never runs on the UI thread.</summary>
    Friend Shared Function ReadLive() As WorkerResponse
        Dim seam As Func(Of WorkerResponse) = Override
        Return If(seam IsNot Nothing, seam(), WorkerProcess.TryGetStatus(1200))
    End Function

End Class
