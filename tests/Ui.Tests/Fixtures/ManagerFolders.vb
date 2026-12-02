Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion

''' <summary>The shared folders of the manager fixture: the rows of the sm-folders-1 mockup over delegates that
''' touch no hive, no worker and no disk. The page states «selected» and «loading» are the kit's own list states
''' (the first row is selected, as the mockup draws it), so the fixture does not produce them.</summary>
Friend NotInheritable Class ManagerFolders

    Private Const FixturePort As Integer = 2222

    Private Sub New()
    End Sub

    Friend Shared Function Source(state As String) As FolderPageSource
        Dim noFolder As Boolean = String.Equals(state, "empty", StringComparison.Ordinal) OrElse
                                  String.Equals(state, "fresh", StringComparison.Ordinal)
        Dim failed As Boolean = String.Equals(state, "failed", StringComparison.Ordinal)
        Dim stopped As Boolean = String.Equals(state, "off", StringComparison.Ordinal) OrElse
                                 String.Equals(state, "gate-off", StringComparison.Ordinal)
        Dim rows As IReadOnlyList(Of FolderRow) = If(noFolder OrElse failed, Array.Empty(Of FolderRow)(), MockupRows())

        Dim capabilities As New Dictionary(Of String, Boolean)(StringComparer.Ordinal) From {
            {"disk-sharing", Not String.Equals(state, "broken", StringComparison.Ordinal)},
            {"disk-autostart", Not String.Equals(state, "broken", StringComparison.Ordinal)}}
        Dim reach As WorkerReachability = If(stopped, Nothing, New WorkerReachability With {
            .LanAddress = "192.168.1.20",
            .ExternalHost = "my.host.net",
            .ExternalPort = FixturePort,
            .PortMapMethod = "UPnP",
            .ExternalPortChecked = False,
            .ExternalVerified = True})
        Dim status As New WorkerStatus With {
            .Running = Not noFolder AndAlso Not stopped,
            .ListenPort = FixturePort,
            .Username = "fms",
            .Password = "fixture-secret-not-drawn",
            .Fingerprint = "SHA256:ab12cd34ef56gh78ij90kl12mn34op56",
            .Reachability = reach,
            .Capabilities = capabilities,
            .DiskSharingError = If(String.Equals(state, "broken", StringComparison.Ordinal),
                                   "LocalSystem service account cannot mount .fdd containers", ""),
            .Mode = If(String.Equals(state, "broken", StringComparison.Ordinal), "service", "user"),
            .Roots = rows.Where(Function(r) r.Served).
                          Select(Function(r) New ShareFolder With {.hostPath = r.HostPath, .name = r.Name}).ToList()}

        Dim result As New FolderPageSource With {
            .Rows = rows,
            .StatusRead = True,
            .Status = status,
            .Verdict = PortVerdict.Open,
            .Subscribe = Function(changed) New NoSubscription()}
        ' «Общий доступ включён» is written and read back by the model check, so the fixture's server follows it.
        result.Toggle = Function()
                            status.Running = Not status.Running
                            Return Task.FromResult(New ServeOutcome With {
                                .Kind = If(status.Running, ServeOutcomeKind.Started, ServeOutcomeKind.Stopped),
                                .Status = status})
                        End Function
        If failed Then
            result.Reload = Function(ct) Task.FromException(Of IReadOnlyList(Of FolderRow))(
                New InvalidOperationException("fixture"))
        Else
            result.Reload = Function(ct) Task.FromResult(rows)
        End If
        result.Commands = New FolderCommands(
            New MemoryStore(rows),
            Function(served, startServing) Task.FromResult(
                New ServeOutcome With {.Kind = ServeOutcomeKind.Applied, .Status = status}),
            New ShareServing())
        Return result
    End Function

    ''' <summary>Ten folders: seven served (one the service cannot read), three unticked.</summary>
    Friend Shared Function MockupRows() As IReadOnlyList(Of FolderRow)
        Dim blocked As FolderRow = Row("\\nas\video\Family", "Family video", True, New ShareRootParams())
        blocked.ServiceBlocked = True
        Return New FolderRow() {
            Row("D:\Photos", "Photos", True,
                New ShareRootParams With {.Profile = "photo_storage", .AccessPin = "0000", .Comment = "Family photos"}),
            Row("D:\Music\Albums", "Albums", True, New ShareRootParams With {.IsReadOnly = True}),
            Row("D:\Video\Phone", "Phone video", True, New ShareRootParams With {.Profile = "video_library"}),
            Row("D:\Scans\2026", "Scans", True, New ShareRootParams With {.SoftReadOnly = True}),
            Row("D:\Downloads\Incoming", "Incoming", True, New ShareRootParams With {.IsDestination = True}),
            blocked,
            Row("D:\Books", "Books", True, New ShareRootParams With {.IsReadOnly = True}),
            Row("E:\Share\Docs", "Docs", False, New ShareRootParams()),
            Row("C:\Users\Public\Pictures", "Public pictures", False, New ShareRootParams()),
            Row("F:\Archive\Old photos", "Archive", False, New ShareRootParams With {.IsReadOnly = True})}
    End Function

    Private Shared Function Row(path As String, name As String, served As Boolean, params As ShareRootParams) As FolderRow
        Return New FolderRow With {.HostPath = path, .Name = name, .Served = served, .Params = params}
    End Function

    Private NotInheritable Class NoSubscription
        Implements IDisposable

        Public Sub Dispose() Implements IDisposable.Dispose
        End Sub
    End Class

    ''' <summary>The folder commands' state, kept in memory for the life of one fixture context.</summary>
    Private NotInheritable Class MemoryStore
        Implements IFolderStore

        Private ReadOnly _params As New Dictionary(Of String, ShareRootParams)(StringComparer.OrdinalIgnoreCase)
        Private ReadOnly _served As New List(Of String)()
        Private ReadOnly _known As New List(Of String)()

        Friend Sub New(rows As IEnumerable(Of FolderRow))
            For Each r As FolderRow In rows
                _params(r.HostPath) = r.Params
                _known.Add(r.HostPath)
                If r.Served Then _served.Add(r.HostPath)
            Next
        End Sub

        Public Function GetParams(path As String) As ShareRootParams Implements IFolderStore.GetParams
            Dim found As ShareRootParams = Nothing
            Return If(_params.TryGetValue(path, found), found.Clone(), New ShareRootParams())
        End Function

        Public Function TrySetParams(path As String, p As ShareRootParams) As Boolean Implements IFolderStore.TrySetParams
            _params(path) = p
            Return True
        End Function

        Public Sub RemoveParams(path As String) Implements IFolderStore.RemoveParams
            _params.Remove(path)
        End Sub

        Public Function Served() As IReadOnlyList(Of String) Implements IFolderStore.Served
            Return _served.ToArray()
        End Function

        Public Function Known() As IReadOnlyList(Of String) Implements IFolderStore.Known
            Return _known.ToArray()
        End Function

        Public Sub AddKnown(path As String) Implements IFolderStore.AddKnown
            If Not _known.Contains(path, StringComparer.OrdinalIgnoreCase) Then _known.Add(path)
        End Sub

        Public Sub RemoveKnown(path As String) Implements IFolderStore.RemoveKnown
            _known.RemoveAll(Function(k) String.Equals(k, path, StringComparison.OrdinalIgnoreCase))
        End Sub
    End Class

End Class
