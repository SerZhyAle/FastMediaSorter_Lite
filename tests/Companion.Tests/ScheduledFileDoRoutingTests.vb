Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Threading
Imports Sza.FileEngineKit
Imports Xunit

''' <summary>
''' Verifies that scheduled local operations (copy, move, cross-volume hash/delete,
''' Recycle Bin and permanent deletes) route through Sza.FileEngineKit via FileEngineBridge
''' with --json, manifest-probed nohist, isolated FILEDO_STATE_DIR, localized error/cancel
''' mapping without raw English leakage, and fallback parity (FMSWIN-0976, FMSWIN-1310).
''' </summary>
<Collection(ScheduledCollection.Name)>
Public Class ScheduledFileDoRoutingTests
    Implements IDisposable

    Private ReadOnly _savedDisable As String

    Public Sub New()
        _savedDisable = Environment.GetEnvironmentVariable(FileEngineBridge.DisableEnvVar)
        Environment.SetEnvironmentVariable(FileEngineBridge.DisableEnvVar, Nothing)
        FileEngineBridge.ResetForTests()
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        FileEngineBridge.ResetForTests()
        Environment.SetEnvironmentVariable(FileEngineBridge.DisableEnvVar, _savedDisable)
    End Sub

    Private Shared Function FindPayloadFileDo() As String
        Dim dir As New DirectoryInfo(AppContext.BaseDirectory)
        While dir IsNot Nothing
            Dim candidate As String = Path.Combine(dir.FullName, "payload", "filedo", "filedo.exe")
            If File.Exists(candidate) Then Return candidate
            dir = dir.Parent
        End While
        Return ""
    End Function

    Private Shared Function BuildManifestJson(Optional includeNoHist As Boolean = True) As String
        Dim nh As String = If(includeNoHist, ",""nohist""", "")
        Return "{""cliVersion"":""1.2"",""schemaVersion"":1,""product"":""filedo"",""families"":[{""name"":""files"",""operations"":[" &
               "{""name"":""copy"",""options"":[""--replace"",""--permanent"",""--json""" & nh & "],""supportsJson"":true}," &
               "{""name"":""move"",""options"":[""--replace"",""--yes"",""--permanent"",""--json""" & nh & "],""supportsJson"":true}," &
               "{""name"":""delete"",""options"":[""--yes"",""--permanent"",""--json""" & nh & "],""supportsJson"":true}," &
               "{""name"":""hash"",""options"":[""--algo"",""--json""" & nh & "],""supportsJson"":true}" &
               "]}]}"
    End Function

    Private NotInheritable Class FakeDiscoveryEnvironment
        Implements IFileEngineDiscoveryEnvironment

        Public Property ExePath As String = ""
        Public Property ManifestJson As String = BuildManifestJson()
        Public Property ProbeStarted As Boolean = True

        Public Function GetEnvironmentVariable(name As String) As String Implements IFileEngineDiscoveryEnvironment.GetEnvironmentVariable
            If String.Equals(name, FileEngineBridge.DisableEnvVar, StringComparison.OrdinalIgnoreCase) Then
                Return If(Environment.GetEnvironmentVariable(FileEngineBridge.DisableEnvVar), "")
            End If
            If String.Equals(name, FileEngineBridge.OverrideEnvVar, StringComparison.OrdinalIgnoreCase) Then Return ExePath
            Return ""
        End Function

        Public Function FileExists(path As String) As Boolean Implements IFileEngineDiscoveryEnvironment.FileExists
            Return ExePath.Length > 0 AndAlso String.Equals(FileEngineBridge.NormalizeAbsolutePath(path), FileEngineBridge.NormalizeAbsolutePath(ExePath), StringComparison.OrdinalIgnoreCase)
        End Function

        Public Function GetLastWriteTimeUtc(path As String) As DateTime Implements IFileEngineDiscoveryEnvironment.GetLastWriteTimeUtc
            Return New DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc)
        End Function

        Public Function ResolveFinalPath(path As String) As String Implements IFileEngineDiscoveryEnvironment.ResolveFinalPath
            Return FileEngineBridge.NormalizeAbsolutePath(path)
        End Function

        Public Function ReadInstallRecords() As IReadOnlyList(Of FileEngineInstallRecord) Implements IFileEngineDiscoveryEnvironment.ReadInstallRecords
            Return Array.Empty(Of FileEngineInstallRecord)()
        End Function

        Public Function ReadRegisteredApplicationCommand(exeName As String) As String Implements IFileEngineDiscoveryEnvironment.ReadRegisteredApplicationCommand
            Return ""
        End Function

        Public Function GetPathDirectories() As IReadOnlyList(Of String) Implements IFileEngineDiscoveryEnvironment.GetPathDirectories
            Return Array.Empty(Of String)()
        End Function

        Public Function GetRealApplicationDirectory() As String Implements IFileEngineDiscoveryEnvironment.GetRealApplicationDirectory
            Return ""
        End Function

        Public Function ProbeManifest(exePath As String, timeoutMs As Integer) As FileEngineProbeOutput Implements IFileEngineDiscoveryEnvironment.ProbeManifest
            Return New FileEngineProbeOutput With {
                .Started = ProbeStarted,
                .ExitCode = If(ProbeStarted, 0, -1),
                .StandardOutput = If(ProbeStarted, ManifestJson, ""),
                .FailureReason = If(ProbeStarted, "", "blocked")
            }
        End Function
    End Class

    Private NotInheritable Class FakeProcessTransport
        Implements IFileEngineProcessTransport

        Public Property Handler As Func(Of FileEngineProcessRequest, CancellationToken, FileEngineProcessOutput)

        Public Function Execute(request As FileEngineProcessRequest, cancellationToken As CancellationToken) As FileEngineProcessOutput Implements IFileEngineProcessTransport.Execute
            Return Handler.Invoke(request, cancellationToken)
        End Function
    End Class

    Private Shared Function IsolatedStateFor(tree As ScratchTree) As FileEngineIsolationOptions
        Return New FileEngineIsolationOptions With {
            .ProductName = FileEngineBridge.StateProductSegment,
            .StateDirectory = tree.Dir("filedo-state"),
            .SuppressHistory = True,
            .UseIsolatedStateForVd = False
        }
    End Function

    <Fact>
    Public Sub LocalTransfer_routes_copy_and_cross_volume_move_through_fileengine_with_isolated_state()
        Using tree As New ScratchTree()
            tree.Write("src\item.txt", "scheduled payload")
            Dim stateDir As String = tree.Dir("filedo-state")
            Dim verbs As New List(Of String)()

            Dim discEnv As New FakeDiscoveryEnvironment With {.ExePath = "C:\stub\filedo.exe"}
            Dim transport As New FakeProcessTransport With {
                .Handler = Function(req As FileEngineProcessRequest, ct As CancellationToken) As FileEngineProcessOutput
                               Assert.Contains("--json", req.Arguments)
                               Assert.Contains("nohist", req.Arguments)
                               Assert.Equal(stateDir, req.EnvironmentVariables("FILEDO_STATE_DIR"))
                               Dim verb As String = req.Arguments(0)
                               verbs.Add(verb)
                               Select Case verb
                                   Case "copy"
                                       File.Copy(req.Arguments(1), req.Arguments(2), True)
                                       Return New FileEngineProcessOutput With {.Started = True, .ExitCode = 0, .StandardOutput = "{""schemaVersion"":1,""command"":""copy"",""status"":""done"",""verdict"":""Done"",""exitCode"":0}"}
                                   Case "move"
                                       File.Move(req.Arguments(1), req.Arguments(2), req.Arguments.Contains("--replace"))
                                       Return New FileEngineProcessOutput With {.Started = True, .ExitCode = 0, .StandardOutput = "{""schemaVersion"":1,""command"":""move"",""status"":""done"",""verdict"":""Done"",""exitCode"":0}"}
                                   Case "hash"
                                       Dim hex As String = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(req.Arguments(1)))).ToLowerInvariant()
                                       Return New FileEngineProcessOutput With {.Started = True, .ExitCode = 0, .StandardOutput = "{""schemaVersion"":1,""command"":""hash"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""data"":{""hash"":""" & hex & """}}"}
                                   Case "delete"
                                       File.Delete(req.Arguments(1))
                                       Return New FileEngineProcessOutput With {.Started = True, .ExitCode = 0, .StandardOutput = "{""schemaVersion"":1,""command"":""delete"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""undo"":{""available"":false,""storage"":""none""}}"}
                                   Case Else
                                       Return New FileEngineProcessOutput With {.Started = False, .FailureToken = "unexpected"}
                               End Select
                           End Function
            }
            FileEngineBridge.ConfigureForTests(discoveryEnvironment:=discEnv, tierATransport:=transport, isolation:=IsolatedStateFor(tree))

            Dim srcSide As New LocalSide(tree.Dir("src"))
            Dim dstSide As New LocalSide(tree.Dir("dst"))
            Dim entry As SideEntry = srcSide.List(False, CancellationToken.None)(0)
            Dim transfer As New LocalTransfer With {
                .LocateFileDo = Function() "C:\stub\filedo.exe",
                .SameVolumePredicate = Function(a, b) False
            }

            Dim outcome As MoveOutcome = transfer.MoveFile(srcSide, entry, dstSide, "item.txt", overwrite:=False, CancellationToken.None)

            Assert.Equal(MoveOutcome.Moved, outcome)
            Assert.False(tree.Exists("src\item.txt"))
            Assert.Equal("scheduled payload", tree.Read("dst\item.txt"))
            Assert.Contains("hash", verbs)
            Assert.Contains("copy", verbs)
            Assert.Contains("move", verbs)
            Assert.Contains("delete", verbs)
        End Using
    End Sub

    <Fact>
    Public Sub LocalTransfer_falls_back_in_process_when_disabled_missing_or_quarantined()
        Using tree As New ScratchTree()
            tree.Write("src\a.txt", "alpha")
            tree.Write("src\b.txt", "beta")

            ' Case 1: missing exe
            FileEngineBridge.ConfigureForTests(isolation:=IsolatedStateFor(tree))
            Dim services As New ScheduledServices With {
                .Clock = Function() New DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Unspecified),
                .LocateFileDo = Function() ""
            }
            Dim copyOp As New ScheduledOperation With {.Id = "op-copy", .Name = "copy", .Action = ScheduledAction.Copy}
            copyOp.Source.Path = tree.Dir("src")
            copyOp.Destination.Path = tree.Dir("dst_missing")
            Dim copyResult As ScheduledRunResult = New ScheduledExecutor(services).Run(copyOp, CancellationToken.None)
            Assert.Equal(ScheduledRunOutcome.Ok, copyResult.Outcome)
            Assert.Equal(2, copyResult.Files)
            Assert.Equal("alpha", tree.Read("dst_missing\a.txt"))
            Assert.Equal("beta", tree.Read("dst_missing\b.txt"))

            ' Case 2: disabled via FMS_FILEDO_DISABLE=1
            Environment.SetEnvironmentVariable(FileEngineBridge.DisableEnvVar, "1")
            services.LocateFileDo = Function() "C:\stub\filedo.exe"
            Dim moveOp As New ScheduledOperation With {.Id = "op-move", .Name = "move", .Action = ScheduledAction.Move}
            moveOp.Source.Path = tree.Dir("src")
            moveOp.Destination.Path = tree.Dir("dst_disabled")
            Dim moveResult As ScheduledRunResult = New ScheduledExecutor(services).Run(moveOp, CancellationToken.None)
            Assert.Equal(ScheduledRunOutcome.Ok, moveResult.Outcome)
            Assert.Equal(2, moveResult.Files)
            Assert.False(tree.Exists("src\a.txt"))
            Assert.Equal("alpha", tree.Read("dst_disabled\a.txt"))

            ' Case 3: quarantined / failed to start
            Environment.SetEnvironmentVariable(FileEngineBridge.DisableEnvVar, Nothing)
            FileEngineBridge.ConfigureForTests(
                discoveryEnvironment:=New FakeDiscoveryEnvironment With {.ExePath = "C:\quarantined\filedo.exe", .ProbeStarted = False},
                isolation:=IsolatedStateFor(tree))
            services.LocateFileDo = Function() "C:\quarantined\filedo.exe"
            Dim delOp As New ScheduledOperation With {.Id = "op-del", .Name = "del", .Action = ScheduledAction.Delete}
            delOp.Source.Path = tree.Dir("dst_disabled")
            services.DeleteToRecycleBin = Function() False
            services.VolumeFacts = Function(p) New DeleteVolumeFacts With {.Kind = DeleteVolumeKind.FixedDisk}
            Dim delResult As ScheduledRunResult = New ScheduledExecutor(services).Run(delOp, CancellationToken.None)
            Assert.Equal(ScheduledRunOutcome.Ok, delResult.Outcome)
            Assert.Equal(2, delResult.Files)
            Assert.False(tree.Exists("dst_disabled\a.txt"))
        End Using
    End Sub

    <Fact>
    Public Sub ScheduledFailure_maps_busy_container_partial_and_stopped_without_raw_english_leakage()
        Const rawSecret As String = "RAW-SCHEDULED-ENGLISH-ERROR"

        Dim lockedEx As Exception = FileEngineBridge.ToException(FileEngineFallbackPolicy.ClassifyOutcome(
            2, "{""schemaVersion"":1,""command"":""delete"",""status"":""not-proven"",""verdict"":""Not proven"",""exitCode"":2,""reason"":""file-in-use"",""message"":""" & rawSecret & """}"), lookupHolders:=False)
        Assert.Equal("locked", ScheduledFailure.CodeOf(lockedEx))
        Assert.DoesNotContain(rawSecret, ScheduledText.DescribeDetail(ScheduledFailure.Coded(ScheduledFailure.CodeOf(lockedEx), "a.txt")))

        Dim busyEx As Exception = FileEngineBridge.ToException(FileEngineFallbackPolicy.ClassifyOutcome(
            24, "{""schemaVersion"":1,""command"":""delete"",""status"":""refused"",""verdict"":""Not proven"",""exitCode"":24,""reason"":""container-busy"",""message"":""" & rawSecret & """}"), lookupHolders:=False)
        Assert.Equal("container-busy", ScheduledFailure.CodeOf(busyEx))
        Assert.DoesNotContain(rawSecret, ScheduledText.DescribeDetail(ScheduledFailure.Coded(ScheduledFailure.CodeOf(busyEx), "vault.fdd")))

        Dim partialEx As Exception = FileEngineBridge.ToException(FileEngineFallbackPolicy.ClassifyOutcome(
            0, "{""schemaVersion"":1,""command"":""copy"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""message"":""" & rawSecret & """,""failedList"":[""C:\\a.txt""]}"), lookupHolders:=False)
        Assert.Equal("partial-failure", ScheduledFailure.CodeOf(partialEx))
        Assert.DoesNotContain(rawSecret, ScheduledText.DescribeDetail(ScheduledFailure.Coded(ScheduledFailure.CodeOf(partialEx), "src")))

        Using tree As New ScratchTree()
            tree.Write("src\item.txt", "keep")
            Dim discEnv As New FakeDiscoveryEnvironment With {.ExePath = "C:\stub\filedo.exe"}
            Dim transport As New FakeProcessTransport With {
                .Handler = Function(req, ct) New FileEngineProcessOutput With {
                               .Started = True,
                               .ExitCode = 16,
                               .StandardOutput = "{""schemaVersion"":1,""command"":""delete"",""status"":""stopped"",""verdict"":""Stopped"",""exitCode"":16,""reason"":""cancelled"",""message"":""" & rawSecret & """}"
                           }
            }
            FileEngineBridge.ConfigureForTests(discoveryEnvironment:=discEnv, tierATransport:=transport, isolation:=IsolatedStateFor(tree))

            Dim services As New ScheduledServices With {
                .Clock = Function() New DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Unspecified),
                .LocateFileDo = Function() "C:\stub\filedo.exe",
                .DeleteToRecycleBin = Function() False,
                .VolumeFacts = Function(p) New DeleteVolumeFacts With {.Kind = DeleteVolumeKind.FixedDisk}
            }
            Dim op As New ScheduledOperation With {.Id = "op-cancel", .Name = "cancel", .Action = ScheduledAction.Delete}
            op.Source.Path = tree.Dir("src")
            Dim res As ScheduledRunResult = New ScheduledExecutor(services).Run(op, CancellationToken.None)
            Assert.Equal(ScheduledRunOutcome.Cancelled, res.Outcome)
            Assert.True(tree.Exists("src\item.txt"))
            Assert.DoesNotContain(rawSecret, res.FirstError)
        End Using
    End Sub

    <Fact>
    Public Sub ScheduledServices_delete_helpers_read_fileengine_verdict_and_fall_back_when_unavailable()
        Using tree As New ScratchTree()
            Dim fileA As String = tree.Write("a.txt", "one")
            Dim fileB As String = tree.Write("b.txt", "two")
            Dim fileC As String = tree.Write("c.txt", "three")
            Dim fileD As String = tree.Write("d.txt", "four")

            Dim discEnv As New FakeDiscoveryEnvironment With {.ExePath = "C:\stub\filedo.exe"}
            Dim transport As New FakeProcessTransport With {
                .Handler = Function(req, ct)
                               Assert.Equal("delete", req.Arguments(0))
                               Assert.DoesNotContain("--permanent", req.Arguments)
                               File.Delete(req.Arguments(1))
                               Return New FileEngineProcessOutput With {.Started = True, .ExitCode = 0, .StandardOutput = "{""schemaVersion"":1,""command"":""delete"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""undo"":{""available"":true,""storage"":""recycle-bin"",""runId"":99}}"}
                           End Function
            }
            FileEngineBridge.ConfigureForTests(discoveryEnvironment:=discEnv, tierATransport:=transport, isolation:=IsolatedStateFor(tree))

            Dim fallbackCalled As Boolean = False
            Dim hardA As Boolean = ScheduledServices.SendToBinViaFileDo(fileA, Function() "C:\stub\filedo.exe", Function(p)
                                                                                                                  fallbackCalled = True
                                                                                                                  Return False
                                                                                                              End Function)
            Assert.False(hardA)
            Assert.False(fallbackCalled)
            Assert.False(File.Exists(fileA))

            Dim hardB As Boolean = ScheduledServices.SendToBinViaFileDo(fileB, Function() "", Function(p)
                                                                                                  fallbackCalled = True
                                                                                                  File.Delete(p)
                                                                                                  Return True
                                                                                              End Function)
            Assert.True(hardB)
            Assert.True(fallbackCalled)
            Assert.False(File.Exists(fileB))

            transport.Handler = Function(req, ct)
                                    Assert.Equal("delete", req.Arguments(0))
                                    Assert.Contains("--permanent", req.Arguments)
                                    File.Delete(req.Arguments(1))
                                    Return New FileEngineProcessOutput With {.Started = True, .ExitCode = 0, .StandardOutput = "{""schemaVersion"":1,""command"":""delete"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""undo"":{""available"":false,""storage"":""none""}}"}
                                End Function
            ScheduledServices.DeletePermanentlyViaFileDo(fileC, Function() "C:\stub\filedo.exe")
            Assert.False(File.Exists(fileC))

            FileEngineBridge.ConfigureForTests(
                discoveryEnvironment:=New FakeDiscoveryEnvironment With {.ExePath = "C:\quarantined\filedo.exe", .ProbeStarted = False},
                isolation:=IsolatedStateFor(tree))
            ScheduledServices.DeletePermanentlyViaFileDo(fileD, Function() "C:\quarantined\filedo.exe")
            Assert.False(File.Exists(fileD))
        End Using
    End Sub

    <Fact>
    Public Sub ConfigureForTests_clears_manifest_cache_for_same_stub_exe_and_timestamp()
        Using tree As New ScratchTree()
            Dim targetFile As String = tree.Write("stale-cache.txt", "payload")
            Dim narrowManifest As String = "{""cliVersion"":""1.1"",""schemaVersion"":1,""product"":""filedo"",""families"":[{""name"":""query"",""operations"":[{""name"":""query drives"",""options"":[""--json"",""nohist""],""supportsJson"":true}]}]}"

            FileEngineBridge.ConfigureForTests(
                discoveryEnvironment:=New FakeDiscoveryEnvironment With {.ExePath = "C:\stub\filedo.exe", .ManifestJson = narrowManifest},
                tierATransport:=New FakeProcessTransport With {
                    .Handler = Function(req, ct) New FileEngineProcessOutput With {
                                   .Started = True,
                                   .ExitCode = 0,
                                   .StandardOutput = "{""schemaVersion"":1,""command"":""query drives"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""data"":{""incomplete"":false,""drives"":[{""root"":""C:"",""type"":""fixed"",""status"":""ready"",""volumeName"":""SYS""}]}}"
                               }
                },
                isolation:=IsolatedStateFor(tree))

            Dim drives As IReadOnlyList(Of FileEngineDriveEntry) = Nothing
            Assert.True(FileEngineBridge.TryQueryDrives(drives, CancellationToken.None))

            FileEngineBridge.ResetForTests()
            Dim routedDelete As Boolean = False
            FileEngineBridge.ConfigureForTests(
                discoveryEnvironment:=New FakeDiscoveryEnvironment With {.ExePath = "C:\stub\filedo.exe"},
                tierATransport:=New FakeProcessTransport With {
                    .Handler = Function(req, ct)
                                   Assert.Equal("delete", req.Arguments(0))
                                   routedDelete = True
                                   File.Delete(req.Arguments(1))
                                   Return New FileEngineProcessOutput With {
                                       .Started = True,
                                       .ExitCode = 0,
                                       .StandardOutput = "{""schemaVersion"":1,""command"":""delete"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""undo"":{""available"":false,""storage"":""none""}}"
                                   }
                               End Function
                },
                isolation:=IsolatedStateFor(tree))

            ScheduledServices.DeletePermanentlyViaFileDo(targetFile, Function() "C:\stub\filedo.exe")
            Assert.True(routedDelete)
            Assert.False(File.Exists(targetFile))
        End Using
    End Sub

    <Fact>
    Public Sub ScheduledExecutor_runs_copy_and_permanent_delete_through_live_staged_filedo()
        Dim exe As String = FindPayloadFileDo()
        If exe.Length = 0 Then Return

        Using tree As New ScratchTree()
            FileEngineBridge.ConfigureForTests(isolation:=IsolatedStateFor(tree))
            tree.Write("src\photo.txt", "live scheduled")
            Dim services As New ScheduledServices With {
                .Clock = Function() New DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Unspecified),
                .LocateFileDo = Function() exe,
                .DeleteToRecycleBin = Function() False,
                .VolumeFacts = Function(p) New DeleteVolumeFacts With {.Kind = DeleteVolumeKind.FixedDisk}
            }

            Dim copyOp As New ScheduledOperation With {.Id = "live-copy", .Name = "live-copy", .Action = ScheduledAction.Copy}
            copyOp.Source.Path = tree.Dir("src")
            copyOp.Destination.Path = tree.Dir("dst")
            Dim rCopy As ScheduledRunResult = New ScheduledExecutor(services).Run(copyOp, CancellationToken.None)
            Assert.Equal(ScheduledRunOutcome.Ok, rCopy.Outcome)
            Assert.Equal(1, rCopy.Files)
            Assert.Equal("live scheduled", tree.Read("dst\photo.txt"))

            Dim delOp As New ScheduledOperation With {.Id = "live-del", .Name = "live-del", .Action = ScheduledAction.Delete}
            delOp.Source.Path = tree.Dir("dst")
            Dim rDel As ScheduledRunResult = New ScheduledExecutor(services).Run(delOp, CancellationToken.None)
            Assert.Equal(ScheduledRunOutcome.Ok, rDel.Outcome)
            Assert.Equal(1, rDel.Files)
            Assert.False(tree.Exists("dst\photo.txt"))
        End Using
    End Sub

End Class
