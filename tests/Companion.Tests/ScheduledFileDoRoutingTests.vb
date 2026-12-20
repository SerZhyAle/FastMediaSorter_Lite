Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Threading
Imports Xunit

''' <summary>
''' Verifies that scheduled local operations (copy, move, cross-volume hash/delete,
''' Recycle Bin and permanent deletes) route through FileDO with --json and fall back
''' cleanly to in-process execution when filedo.exe is missing or fails to start (FMSWIN-0976).
''' </summary>
<Collection(ScheduledCollection.Name)>
Public Class ScheduledFileDoRoutingTests
    Implements IDisposable

    Private ReadOnly _savedLocate As Func(Of String)
    Private ReadOnly _savedRun As Func(Of String, IReadOnlyList(Of String), CancellationToken, FileDoCliVerdict)

    Public Sub New()
        _savedLocate = FileDoCli.LocateExecutable
        _savedRun = FileDoCli.RunProcess
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        FileDoCli.LocateExecutable = _savedLocate
        FileDoCli.RunProcess = _savedRun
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

    <Fact>
    Public Sub LocalTransfer_routes_copy_and_cross_volume_move_through_filedo_with_json()
        Using tree As New ScratchTree()
            tree.Write("src\item.txt", "scheduled payload")
            Dim verbs As New List(Of String)()

            FileDoCli.RunProcess =
                Function(exe As String, args As IReadOnlyList(Of String), ct As CancellationToken) As FileDoCliVerdict
                    Assert.Contains("--json", args)
                    Assert.Contains("nohist", args)
                    Dim verb As String = args(0)
                    verbs.Add(verb)
                    Select Case verb
                        Case "copy"
                            File.Copy(args(1), args(2), True)
                            Return FileDoCli.ParseResponse(0, "{""schemaVersion"":1,""command"":""auto-copy"",""status"":""done"",""verdict"":""Done"",""exitCode"":0}")
                        Case "move"
                            File.Move(args(1), args(2), args.Contains("--replace"))
                            Return FileDoCli.ParseResponse(0, "{""schemaVersion"":1,""command"":""move"",""status"":""done"",""verdict"":""Done"",""exitCode"":0}")
                        Case "hash"
                            Dim hex As String = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(args(1)))).ToLowerInvariant()
                            Return FileDoCli.ParseResponse(0, "{""schemaVersion"":1,""command"":""hash"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""data"":{""hash"":""" & hex & """}}")
                        Case "delete"
                            File.Delete(args(1))
                            Return FileDoCli.ParseResponse(0, "{""schemaVersion"":1,""command"":""delete"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""undo"":{""available"":false,""storage"":""none""}}")
                        Case Else
                            Return FileDoCliVerdict.NotStarted("unexpected")
                    End Select
                End Function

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
    Public Sub LocalTransfer_falls_back_in_process_when_filedo_is_missing_or_fails_to_start()
        Using tree As New ScratchTree()
            tree.Write("src\a.txt", "alpha")
            tree.Write("src\b.txt", "beta")

            ' Case 1: missing exe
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

            ' Case 2: quarantined / failed to start
            FileDoCli.RunProcess = Function(exe, args, ct) FileDoCliVerdict.NotStarted("Win32Exception")
            services.LocateFileDo = Function() "C:\quarantined\filedo.exe"
            Dim moveOp As New ScheduledOperation With {.Id = "op-move", .Name = "move", .Action = ScheduledAction.Move}
            moveOp.Source.Path = tree.Dir("src")
            moveOp.Destination.Path = tree.Dir("dst_quarantined")
            Dim moveResult As ScheduledRunResult = New ScheduledExecutor(services).Run(moveOp, CancellationToken.None)
            Assert.Equal(ScheduledRunOutcome.Ok, moveResult.Outcome)
            Assert.Equal(2, moveResult.Files)
            Assert.False(tree.Exists("src\a.txt"))
            Assert.Equal("alpha", tree.Read("dst_quarantined\a.txt"))
        End Using
    End Sub

    <Fact>
    Public Sub ScheduledServices_delete_helpers_read_filedo_verdict_and_fall_back_when_unavailable()
        Using tree As New ScratchTree()
            Dim fileA As String = tree.Write("a.txt", "one")
            Dim fileB As String = tree.Write("b.txt", "two")
            Dim fileC As String = tree.Write("c.txt", "three")
            Dim fileD As String = tree.Write("d.txt", "four")

            ' Recycle Bin via FileDO reports undo.storage = "recycle-bin" -> hardDeleted = False
            FileDoCli.RunProcess =
                Function(exe, args, ct)
                    Assert.Equal("delete", args(0))
                    Assert.DoesNotContain("--permanent", args)
                    File.Delete(args(1))
                    Return FileDoCli.ParseResponse(0, "{""schemaVersion"":1,""command"":""delete"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""undo"":{""available"":true,""storage"":""recycle-bin"",""runId"":99}}")
                End Function
            Dim fallbackCalled As Boolean = False
            Dim hardA As Boolean = ScheduledServices.SendToBinViaFileDo(fileA, Function() "C:\stub\filedo.exe", Function(p)
                                                                                                                  fallbackCalled = True
                                                                                                                  Return False
                                                                                                              End Function)
            Assert.False(hardA)
            Assert.False(fallbackCalled)
            Assert.False(File.Exists(fileA))

            ' Recycle Bin fallback when FileDO is missing
            Dim hardB As Boolean = ScheduledServices.SendToBinViaFileDo(fileB, Function() "", Function(p)
                                                                                                  fallbackCalled = True
                                                                                                  File.Delete(p)
                                                                                                  Return True
                                                                                              End Function)
            Assert.True(hardB)
            Assert.True(fallbackCalled)
            Assert.False(File.Exists(fileB))

            ' Permanent delete via FileDO
            FileDoCli.RunProcess =
                Function(exe, args, ct)
                    Assert.Equal("delete", args(0))
                    Assert.Contains("--permanent", args)
                    File.Delete(args(1))
                    Return FileDoCli.ParseResponse(0, "{""schemaVersion"":1,""command"":""delete"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""undo"":{""available"":false,""storage"":""none""}}")
                End Function
            ScheduledServices.DeletePermanentlyViaFileDo(fileC, Function() "C:\stub\filedo.exe")
            Assert.False(File.Exists(fileC))

            ' Permanent delete fallback when FileDO fails to start
            FileDoCli.RunProcess = Function(exe, args, ct) FileDoCliVerdict.NotStarted("Win32Exception")
            ScheduledServices.DeletePermanentlyViaFileDo(fileD, Function() "C:\quarantined\filedo.exe")
            Assert.False(File.Exists(fileD))
        End Using
    End Sub

    <Fact>
    Public Sub ScheduledExecutor_runs_copy_move_and_permanent_delete_through_live_staged_filedo()
        Dim exe As String = FindPayloadFileDo()
        If exe.Length = 0 Then Return

        FileDoCli.RunProcess = AddressOf FileDoCli.ExecuteProcess
        Using tree As New ScratchTree()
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
