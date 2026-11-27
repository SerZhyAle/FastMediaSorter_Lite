Option Strict On

Imports System.Collections.Generic
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' The status half of the Hosting probe and the runner of the elevated actions (ticket FMSWIN-0401, slice 12-A3;
''' structure sm-settings 8.2.1 and 8.2.2). The service-manager half (states S1-S4) cannot be faked here, so the facts
''' cover what is decided by the worker status alone and by the replaceable seams.
''' </summary>
<Collection(UiLanguageCollection.Name)>
Public Class HostingProbeTests
    Implements IDisposable

    Private ReadOnly _manage As Func(Of ServiceControl.ManageAction, List(Of String), List(Of String), ServiceControl.ManageResult)

    Public Sub New()
        _manage = ServiceCommandRunner.Manage
        HostingProbe.Override = Nothing
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        HostingProbe.Override = Nothing
        ServiceCommandRunner.Manage = _manage
    End Sub

    Private Shared Function StatusWith(ParamArray roots As ShareFolder()) As WorkerStatus
        Return New WorkerStatus With {.Running = True, .Roots = New List(Of ShareFolder)(roots)}
    End Function

    <Fact>
    Public Sub Grant_lists_skip_roots_without_a_host_path_and_split_the_read_only_ones()
        Dim st As WorkerStatus = StatusWith(
            New ShareFolder With {.hostPath = "C:\a", .readOnly = False},
            New ShareFolder With {.hostPath = "", .readOnly = False},
            New ShareFolder With {.hostPath = "D:\b", .readOnly = True})
        Dim p As HostingProbe = HostingProbe.Take(Nothing, st)
        Assert.Equal(New String() {"C:\a", "D:\b"}, p.GrantRoots.ToArray())
        Assert.Equal(New String() {"D:\b"}, p.GrantReadOnlyRoots.ToArray())
        Assert.Equal(3, p.RootCount)
        Assert.True(p.Running)
    End Sub

    <Fact>
    Public Sub Answering_follows_the_live_answer_else_the_last_status()
        Dim last As WorkerStatus = StatusWith(New ShareFolder With {.hostPath = "C:\a"})
        Assert.False(HostingProbe.TakeLocal(Nothing).Answering)
        Assert.True(HostingProbe.TakeLocal(last).Answering)
        Assert.Same(last, HostingProbe.TakeLocal(last).Status)

        Dim liveStatus As WorkerStatus = New WorkerStatus With {.Running = False, .Roots = New List(Of ShareFolder)()}
        Dim p As HostingProbe = HostingProbe.Take(New WorkerResponse With {.Ok = True, .Status = liveStatus}, last)
        Assert.True(p.Answering)
        Assert.Same(liveStatus, p.Status)
        Assert.False(p.Running)
        Assert.Empty(p.GrantRoots)
    End Sub

    <Fact>
    Public Sub ReadLive_honours_the_override()
        Dim answer As New WorkerResponse With {.Ok = True}
        HostingProbe.Override = Function() answer
        Assert.Same(answer, HostingProbe.ReadLive())
    End Sub

    <Fact>
    Public Async Function A_throwing_helper_call_is_answered_Failed_and_never_thrown() As Task
        Dim raised As Integer = 0
        Dim handler As EventHandler = Sub(s, e) raised += 1
        AddHandler SettingsChangedNotice.Raised, handler
        Try
            ServiceCommandRunner.Manage =
                Function(a, r, ro) As ServiceControl.ManageResult
                    Throw New InvalidOperationException("boom")
                End Function
            Dim res As ServiceControl.ManageResult = Await ServiceCommandRunner.RunAsync(ServiceControl.ManageAction.Repair, Nothing, Nothing)
            Assert.Equal(ServiceControl.ManageResult.Failed, res)
            Assert.Equal(0, raised)

            ServiceCommandRunner.Manage = Function(a, r, ro) ServiceControl.ManageResult.Declined
            res = Await ServiceCommandRunner.RunAsync(ServiceControl.ManageAction.Repair, Nothing, Nothing)
            Assert.Equal(ServiceControl.ManageResult.Declined, res)
            Assert.Equal(0, raised)
        Finally
            RemoveHandler SettingsChangedNotice.Raised, handler
        End Try
    End Function

End Class
