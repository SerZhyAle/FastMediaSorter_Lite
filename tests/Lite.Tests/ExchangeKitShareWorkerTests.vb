#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports System.IO.Pipes
Imports System.Text
Imports System.Threading.Tasks
Imports Xunit

''' <summary>FMSWIN-0901: a host other than the Share Manager drives the share worker through the kit,
''' on its own pipe and data folder (WORKER-IPC 0.20, WORKER-LAUNCH 1.2).</summary>
Public Class ExchangeKitShareWorkerTests

    Private Shared Function Opts(pipe As String) As ExchangeKitShareWorkerOptions
        Return New ExchangeKitShareWorkerOptions With {.WorkerPath = "C:\host\fms-share-worker.exe", .DataDir = "C:\host\data", .PipeName = pipe}
    End Function

    <Fact>
    Public Sub RefusesTheShareManagerPipe()
        Assert.Throws(Of ArgumentException)(Function() New ExchangeKitShareWorker(Opts("fms-companion")))
        Assert.Throws(Of ArgumentException)(Function() New ExchangeKitShareWorker(Opts("bad\name")))
        Assert.Throws(Of ArgumentException)(Function() New ExchangeKitShareWorker(New ExchangeKitShareWorkerOptions With {.WorkerPath = "x", .PipeName = "p"}))
    End Sub

    <Fact>
    Public Sub LaunchesWithOwnDataFolderAndPipe()
        Dim args = ExchangeKitShareWorker.LaunchArguments(Opts("filedo-share"))
        Assert.Equal(New String() {"--datadir", "C:\host\data", "--pipe-name", "filedo-share"}, args.ToArray())
    End Sub

    <Fact>
    Public Sub DrivesAWorkerOnTheHostPipe()
        Dim pipeName = "fmswin0901-test-" & Guid.NewGuid().ToString("N")
        Dim received As String = ""
        Dim server = Task.Run(Sub()
                                  Using srv As New NamedPipeServerStream(pipeName, PipeDirection.InOut, 1)
                                      srv.WaitForConnection()
                                      Dim buf(4095) As Byte
                                      Dim n = srv.Read(buf, 0, buf.Length)
                                      received = Encoding.UTF8.GetString(buf, 0, n)
                                      Dim reply = Encoding.UTF8.GetBytes("{""ok"":true,""schemaVersion"":1}")
                                      srv.Write(reply, 0, reply.Length)
                                      srv.Flush()
                                  End Using
                              End Sub)
        Dim worker As New ExchangeKitShareWorker(Opts(pipeName))
        Dim answer = worker.SetSharedFolders({New ExchangeKitSharedFolder With {.Name = "Photos", .HostPath = "C:\Photos"}}, 3000)
        Assert.True(server.Wait(3000))
        Assert.True(answer.Ok)
        Assert.StartsWith("{""schemaVersion"":1,""type"":""SetSharedFolders""", received)
        Assert.Contains("""hostPath"":""C:\\Photos""", received)
    End Sub

    <Fact>
    Public Sub ReadsARefusal()
        Dim a = ExchangeKitShareWorker.ParseAnswer("{""ok"":false,""error"":""unsupported""}")
        Assert.False(a.Ok)
        Assert.Equal("unsupported", a.ErrorText)
    End Sub

    ''' <summary>FMSWIN-0921: a package consumer reads the outcome without knowing the wire JSON.</summary>
    <Fact>
    Public Sub ReadsTheStatus()
        Dim a = ExchangeKitShareWorker.ParseAnswer("{""schemaVersion"":1,""ok"":true,""status"":{""running"":true,""listenPort"":50022,""username"":""u"",""lastStartError"":""""}}")
        Assert.True(a.Status.Running)
        Assert.Equal(50022, a.Status.ListenPort)
        Assert.Equal("u", a.Status.Username)
        Assert.Null(ExchangeKitShareWorker.ParseAnswer("{""ok"":true}").Status)
    End Sub

    ''' <summary>FMSWIN-0924: a newer worker's answer is refused, never read as if it were schema 1.</summary>
    <Fact>
    Public Sub RefusesANewerSchema()
        Dim a = ExchangeKitShareWorker.ParseAnswer("{""ok"":true,""schemaVersion"":2}")
        Assert.False(a.Ok)
        Assert.Contains("version 2", a.ErrorText)
        Assert.True(ExchangeKitShareWorker.ParseAnswer("{""ok"":true,""schemaVersion"":1}").Ok)
        Assert.True(ExchangeKitShareWorker.ParseAnswer("{""ok"":true}").Ok)
    End Sub

    ''' <summary>FMSWIN-0924: the kit is the one exchange point - neither the kit component nor the Share
    ''' Manager's WorkerIpc opens the control pipe on its own.</summary>
    <Fact>
    Public Sub BothHostsGoThroughTheKitPipe()
        Dim root = RepoRoot()
        For Each rel In {"src\ExchangeKit\ExchangeKitShareWorker.vb", "src\FastMediaSorterCompanion\Core\WorkerIpc.vb"}
            Dim text = File.ReadAllText(Path.Combine(root, rel))
            Assert.DoesNotContain("New NamedPipeClientStream", text)
            Assert.Contains("ShareWorkerPipe.Exchange(", text)
        Next
    End Sub

    ''' <summary>FMSWIN-0957: a folder list without a PIN state stays the schema-1 request; one root that names a PIN state
    ''' (set or remove) makes the request schema 3 and carries <c>accessPin</c> only on that root.</summary>
    <Fact>
    Public Sub APinStateMakesTheFolderListSchema3()
        Dim plain = ExchangeKitShareWorker.SetSharedFoldersRequest({New ExchangeKitSharedFolder With {.Name = "A", .HostPath = "C:\A"}})
        Assert.Equal(1, ExchangeKitShareWorker.RequestSchema(plain))
        Assert.DoesNotContain("accessPin", plain.ToJsonString())

        Dim locked = ExchangeKitShareWorker.SetSharedFoldersRequest({
            New ExchangeKitSharedFolder With {.Name = "A", .HostPath = "C:\A", .AccessPin = "1234"},
            New ExchangeKitSharedFolder With {.Name = "B", .HostPath = "C:\B"}})
        Assert.Equal(3, ExchangeKitShareWorker.RequestSchema(locked))
        Dim body = Encoding.UTF8.GetString(ExchangeKitShareWorker.SerializeRequest(locked, 3))
        Assert.StartsWith("{""schemaVersion"":3,""type"":""SetSharedFolders""", body)
        Assert.Contains("""accessPin"":""1234""", body)
        Assert.DoesNotContain("__pinSchema", body)
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Matches(body, "accessPin").Count)

        Dim unlock = ExchangeKitShareWorker.SetSharedFoldersRequest({New ExchangeKitSharedFolder With {.Name = "A", .HostPath = "C:\A", .AccessPin = ""}})
        Assert.Equal(3, ExchangeKitShareWorker.RequestSchema(unlock))
    End Sub

    ''' <summary>FMSWIN-0957: a PIN request answered ok under schema 1 means the worker did not take the PIN.</summary>
    <Fact>
    Public Sub APinRequestNeedsASchema3Answer()
        Assert.True(ExchangeKitShareWorker.ParseAnswer("{""ok"":true,""schemaVersion"":3}", 3).Ok)
        Dim old = ExchangeKitShareWorker.ParseAnswer("{""ok"":true,""schemaVersion"":1}", 3)
        Assert.False(old.Ok)
        Assert.Contains("resource PINs", old.ErrorText)
        Assert.False(ExchangeKitShareWorker.ParseAnswer("{""ok"":true,""schemaVersion"":3}").Ok)
    End Sub

    ''' <summary>FMSWIN-0957: the status members the kit's producer reads.</summary>
    <Fact>
    Public Sub ReadsTheRootsAndThePinSupport()
        Dim a = ExchangeKitShareWorker.ParseAnswer("{""schemaVersion"":1,""ok"":true,""status"":{""running"":true,""resourcePinSupported"":true," &
                                                   """reachability"":{""lanAddress"":""192.168.1.5""},""roots"":[{""name"":""Photos"",""hostPath"":""C:\\Photos"",""pinProtected"":true,""owner"":""fms""},7]}}")
        Assert.True(a.Status.ResourcePinSupported)
        Assert.False(a.Status.BlockedPathsSupported)
        Assert.False(a.Status.RecycleDeleteSupported)
        Assert.Equal("192.168.1.5", a.Status.LanAddress)
        Assert.Single(a.Status.Roots)
        Assert.Equal("Photos", a.Status.Roots(0).Name)
        Assert.Equal("C:\Photos", a.Status.Roots(0).HostPath)
        Assert.True(a.Status.Roots(0).PinProtected)
        Assert.False(a.Status.Roots(0).RecycleBin)
    End Sub

    ''' <summary>FMSWIN-1338: blockedPaths is omitted when unset (byte-identical) and sent on schema 1 and 3 when supplied;
    ''' an empty sequence clears the list and a Nothing entry is passed as empty string so the worker refuses it.</summary>
    <Fact>
    Public Sub BlockedPathsOverloadPreservesPlainWireShapeAndEmitsOnSchema1And3()
        Dim folders = {New ExchangeKitSharedFolder With {.Name = "DriveC", .HostPath = "C:\"}}
        Dim plain = ExchangeKitShareWorker.SetSharedFoldersRequest(folders)
        Dim plainJson = Encoding.UTF8.GetString(ExchangeKitShareWorker.SerializeRequest(plain, ExchangeKitShareWorker.RequestSchema(plain)))
        Assert.Equal("{""schemaVersion"":1,""type"":""SetSharedFolders"",""folders"":[{""name"":""DriveC"",""hostPath"":""C:\\"",""readOnly"":false,""owner"":""fms""}]}", plainJson)

        Dim withBlocked = ExchangeKitShareWorker.SetSharedFoldersRequest(folders, {"C:\Secrets", Nothing})
        Assert.Equal(1, ExchangeKitShareWorker.RequestSchema(withBlocked))
        Dim blockedJson = Encoding.UTF8.GetString(ExchangeKitShareWorker.SerializeRequest(withBlocked, 1))
        Assert.Contains("""blockedPaths"":[""C:\\Secrets"",""""]", blockedJson)

        Dim cleared = ExchangeKitShareWorker.SetSharedFoldersRequest(folders, Array.Empty(Of String)())
        Assert.Equal(1, ExchangeKitShareWorker.RequestSchema(cleared))
        Dim clearedJson = Encoding.UTF8.GetString(ExchangeKitShareWorker.SerializeRequest(cleared, 1))
        Assert.Contains("""blockedPaths"":[]", clearedJson)

        Dim pinned = ExchangeKitShareWorker.SetSharedFoldersRequest(
            {New ExchangeKitSharedFolder With {.Name = "DriveC", .HostPath = "C:\", .AccessPin = "4321"}},
            {"C:\Secrets"})
        Assert.Equal(3, ExchangeKitShareWorker.RequestSchema(pinned))
        Dim pinnedJson = Encoding.UTF8.GetString(ExchangeKitShareWorker.SerializeRequest(pinned, 3))
        Assert.StartsWith("{""schemaVersion"":3,""type"":""SetSharedFolders""", pinnedJson)
        Assert.Contains("""accessPin"":""4321""", pinnedJson)
        Assert.Contains("""blockedPaths"":[""C:\\Secrets""]", pinnedJson)
    End Sub

    ''' <summary>FMSWIN-1338: the additive SetSharedFolders overload sends blockedPaths over the pipe without breaking the timeout overload.</summary>
    <Fact>
    Public Sub BlockedPathsOverloadSendsOnHostPipe()
        Dim pipeName = "fmswin1338-test-" & Guid.NewGuid().ToString("N")
        Dim received As String = ""
        Dim server = Task.Run(Sub()
                                  Using srv As New NamedPipeServerStream(pipeName, PipeDirection.InOut, 1)
                                      srv.WaitForConnection()
                                      Dim buf(4095) As Byte
                                      Dim n = srv.Read(buf, 0, buf.Length)
                                      received = Encoding.UTF8.GetString(buf, 0, n)
                                      Dim reply = Encoding.UTF8.GetBytes("{""ok"":true,""schemaVersion"":1}")
                                      srv.Write(reply, 0, reply.Length)
                                      srv.Flush()
                                  End Using
                              End Sub)
        Dim worker As New ExchangeKitShareWorker(Opts(pipeName))
        Dim answer = worker.SetSharedFolders({New ExchangeKitSharedFolder With {.Name = "DriveC", .HostPath = "C:\"}}, {"C:\Secrets"}, 3000)
        Assert.True(server.Wait(3000))
        Assert.True(answer.Ok)
        Assert.StartsWith("{""schemaVersion"":1,""type"":""SetSharedFolders""", received)
        Assert.Contains("""blockedPaths"":[""C:\\Secrets""]", received)
    End Sub

    ''' <summary>FMSWIN-1338: reads WORKER-IPC 0.21 capabilities and per-root recycleBin flag.</summary>
    <Fact>
    Public Sub ReadsBlockedPathsAndRecycleDeleteCapabilities()
        Dim a = ExchangeKitShareWorker.ParseAnswer("{""schemaVersion"":1,""ok"":true,""status"":{""running"":true," &
                                                   """blockedPathsSupported"":true,""recycleDeleteSupported"":true," &
                                                   """roots"":[{""name"":""DriveC"",""hostPath"":""C:\\"",""recycleBin"":true},{""name"":""Usb"",""hostPath"":""E:\\"",""recycleBin"":false}]}}")
        Assert.True(a.Status.BlockedPathsSupported)
        Assert.True(a.Status.RecycleDeleteSupported)
        Assert.Equal(2, a.Status.Roots.Count)
        Assert.True(a.Status.Roots(0).RecycleBin)
        Assert.False(a.Status.Roots(1).RecycleBin)
    End Sub

    Private Shared Function RepoRoot() As String
        Dim dir = New DirectoryInfo(AppContext.BaseDirectory)
        Do While dir IsNot Nothing AndAlso Not File.Exists(Path.Combine(dir.FullName, "src", "ExchangeKit", "Sza.ExchangeKit.vbproj"))
            dir = dir.Parent
        Loop
        Assert.NotNull(dir)
        Return dir.FullName
    End Function

End Class
#End If
