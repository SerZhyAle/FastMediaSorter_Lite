Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>How one serve step ended (ticket FMSWIN-0400, slice 11-B2).</summary>
Friend Enum ServeOutcomeKind
    ''' <summary>The served list went to the worker (the empty list is persisted and stops the server).</summary>
    Applied = 0
    ''' <summary>The toggle stopped a running server.</summary>
    Stopped = 1
    ''' <summary>The toggle sent the served list and started the server.</summary>
    Started = 2
    ''' <summary>The toggle found no folder to serve and asked the worker nothing more.</summary>
    NothingToServe = 3
    ''' <summary>The caller went away while the worker was busy: nothing is to be shown.</summary>
    Abandoned = 4
End Enum

''' <summary>The end of one serve step: the status the worker answered with and the texts for the caller to show.
''' <see cref="BusyText"/> is the line shown while the step runs, <see cref="Hint"/> the line shown after it ("" clears
''' the line); nothing here is shown by the step itself.</summary>
Friend NotInheritable Class ServeOutcome
    Friend Property Kind As ServeOutcomeKind
    ''' <summary>The worker's status after the step (Nothing when none arrived).</summary>
    Friend Property Status As WorkerStatus
    Friend Property BusyText As String = ""
    Friend Property Hint As String = ""
    ''' <summary>The worker's refusal in its own words ("" = none).</summary>
    Friend Property Refused As String = ""

    Friend Shared Function Abandoned() As ServeOutcome
        Return New ServeOutcome With {.Kind = ServeOutcomeKind.Abandoned}
    End Function
End Class

''' <summary>What a window lends a serve step: its access preflight (which remembers the walked subtree and the
''' served-folder offer), whether it is still open, where the in-between lines go and the moment the worker's status
''' arrives. Every member may be Nothing.</summary>
Friend NotInheritable Class ServeCaller
    Friend Property Preflight As FolderAccessPreflight
    Friend Property Alive As Func(Of Boolean)
    Friend Property Progress As Action(Of String)
    Friend Property StatusArrived As Action(Of WorkerStatus)
End Class

''' <summary>
''' Serving the shared folders: the apply of the served list and the Start/Stop toggle, moved out of the main window
''' (ticket FMSWIN-0400, slice 11-B2) so the old window and the kit pages run the same steps. One instance per process,
''' <see cref="Current"/>; it keeps the last status it saw and the "PIN cleared" memory of the edit-save rule.
''' </summary>
Friend NotInheritable Class ShareServing

    Friend Shared ReadOnly Property Current As New ShareServing()

    Private ReadOnly _preflight As New FolderAccessPreflight(Nothing, Nothing)

    ''' <summary>Raised after every apply and every toggle that reached the worker.</summary>
    Friend Event Changed As EventHandler

    ''' <summary>Told the list of every apply the worker took, so the personal-mode list follows it. The running Share
    ''' Manager sets it; Nothing elsewhere.</summary>
    Friend Property ServedListTaken As Action(Of IReadOnlyList(Of ShareFolder))

    ''' <summary>The worker's status of the last step (Nothing before the first).</summary>
    Friend Property LastStatus As WorkerStatus

    ''' <summary>The folder whose PIN was cleared and not yet accepted by the worker: it is sent with an empty PIN
    ''' (which clears the worker's) instead of none (which keeps it). Cleared by an apply nobody refused.</summary>
    Friend Property PinClearedHost As String

    ''' <summary>The line shown while an apply runs.</summary>
    Friend Shared Function ApplyingText() As String
        Return Localization.T("Обновляю список папок..")
    End Function

    ''' <summary>The line shown while the toggle asks the worker what runs.</summary>
    Friend Shared Function WaitText() As String
        Return Localization.T("Минутку..")
    End Function

    ''' <summary>The worker's list for the served host paths: the worker's own name of a root it serves, else the
    ''' stored label, else the folder's name; made unique; read-only and PIN from the stored parameters.</summary>
    Friend Function FoldersFor(served As IEnumerable(Of String)) As List(Of ShareFolder)
        Dim hosts As New List(Of String)()
        Dim wanted As New List(Of String)()
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim roots As List(Of ShareFolder) = LastStatus?.Roots
        If served IsNot Nothing Then
            For Each host As String In served
                If String.IsNullOrEmpty(host) OrElse Not seen.Add(host) Then Continue For
                Dim root As ShareFolder = If(roots Is Nothing, Nothing,
                    roots.FirstOrDefault(Function(r) r IsNot Nothing AndAlso r.IsFmsOwned AndAlso String.Equals(r.hostPath, host, StringComparison.OrdinalIgnoreCase)))
                Dim name As String = If(root?.name, "")
                If name.Length = 0 Then
                    Dim label As String = ShareRootParamsStore.GetFor(host).Label
                    name = If(label.Trim().Length > 0, label, FolderText.DisplayName(host))
                End If
                hosts.Add(host)
                wanted.Add(name)
            Next
        End If
        Return FoldersFor(hosts, wanted, AddressOf ShareRootParamsStore.GetFor, PinClearedHost)
    End Function

    ''' <summary>The worker's list for host paths and the names wanted for them (pure; the body of the window's
    ''' former list builder). One name builder for every list the worker gets: two folders with the same leaf, a whole
    ''' drive or a label with a slash used to take ALL sharing down (ticket 054 H-03).</summary>
    Friend Shared Function FoldersFor(hosts As IList(Of String), wanted As IList(Of String),
                                      paramsFor As Func(Of String, ShareRootParams), pinClearedHost As String) As List(Of ShareFolder)
        Dim names As List(Of String) = ShareRootNames.MakeUnique(wanted, hosts)
        Dim list As New List(Of ShareFolder)()
        For i As Integer = 0 To hosts.Count - 1
            Dim prm As ShareRootParams = If(paramsFor(hosts(i)), New ShareRootParams())
            Dim pin As String = prm.AccessPin
            list.Add(New ShareFolder With {.name = names(i), .hostPath = hosts(i), .readOnly = Not prm.IsWritable(),
                .accessPin = If(String.Equals(pinClearedHost, hosts(i), StringComparison.OrdinalIgnoreCase), "", If(String.IsNullOrEmpty(pin), Nothing, pin))})
        Next
        Return list
    End Function

    ''' <summary>Sends the served host paths to the worker (the program's form: this instance's preflight, no window).</summary>
    Friend Function ApplyAsync(served As IEnumerable(Of String), startServing As Boolean,
                               ask As Func(Of FolderAccessQuestion, Task(Of Boolean))) As Task(Of ServeOutcome)
        Return ApplyAsync(FoldersFor(served), startServing, ask, Nothing)
    End Function

    ''' <summary>Sends a built list to the worker: an empty list is persisted and stops the server (ticket 046 H-01),
    ''' else the access preflight runs when serving starts and the list goes out. Then the publication is refreshed and
    ''' a list nobody refused clears the "PIN cleared" memory.</summary>
    Friend Async Function ApplyAsync(folders As List(Of ShareFolder), startServing As Boolean,
                                     ask As Func(Of FolderAccessQuestion, Task(Of Boolean)), caller As ServeCaller) As Task(Of ServeOutcome)
        Dim status As WorkerStatus
        Dim refused As String
        Dim reached As Boolean
        If folders Is Nothing OrElse folders.Count = 0 Then
            ' The empty list is PERSISTED before the stop (ticket 046 H-01): a bare stop
            ' left the last folder in the worker's shares.json, served again from the next
            ' worker start on.
            Dim u As ShareController.ShareResult = Await ShareController.UnshareAllAsync()
            status = If(u.Status, Await ShareController.GetStatusAsync())
            refused = u.ErrorText
            reached = u.Reachable
        Else
            If startServing Then Await PreflightOf(caller).EnsureServiceAccessAsync(folders, ask)
            If Not IsAlive(caller) Then Return ServeOutcome.Abandoned()
            If startServing Then
                ServerStopRecord.ClearUserStop()
                WorkerProcess.NoteServerChange("start", ServerStopRecord.OriginUser)
            End If
            Dim r As ShareController.ShareResult = Await ShareController.ShareFoldersAsync(folders, startServing:=startServing)
            status = r.Status
            refused = r.ErrorText
            reached = r.Reachable
        End If
        If reached AndAlso String.IsNullOrEmpty(refused) Then ServedListTaken?.Invoke(If(folders, New List(Of ShareFolder)()))
        ' The window may have closed while the worker was busy (ticket 054 H-11).
        If Not IsAlive(caller) Then Return ServeOutcome.Abandoned()
        LastStatus = status
        caller?.StatusArrived?.Invoke(status)
        Dim pub As ExchangePublisher = ExchangeDeviceHost.Current?.Publisher
        If pub IsNot Nothing Then
            Dim unused As Task = pub.ApplyNowAsync(CancellationToken.None)
        End If
        If String.IsNullOrEmpty(refused) Then PinClearedHost = Nothing
        RaiseEvent Changed(Me, EventArgs.Empty)
        ' Only a refusal stays on the line once the step is over.
        Return New ServeOutcome With {.Kind = ServeOutcomeKind.Applied, .Status = status, .BusyText = ApplyingText(),
                                      .Refused = If(refused, ""), .Hint = If(refused, "")}
    End Function

    ''' <summary>Start/Stop for the program: the served set is the worker's own folders, external roots count.</summary>
    Friend Function ToggleAsync(ask As Func(Of FolderAccessQuestion, Task(Of Boolean))) As Task(Of ServeOutcome)
        Return ToggleAsync(ask, Nothing, Nothing, Nothing)
    End Function

    ''' <summary>Start/Stop: a running server is stopped; else the served list is started, after the access preflight.
    ''' <paramref name="folders"/> and <paramref name="hasExternalRoots"/> are the caller's view of the list (Nothing =
    ''' the worker's roots of the status just read).</summary>
    Friend Async Function ToggleAsync(ask As Func(Of FolderAccessQuestion, Task(Of Boolean)), caller As ServeCaller,
                                      folders As Func(Of List(Of ShareFolder)), hasExternalRoots As Func(Of Boolean)) As Task(Of ServeOutcome)
        Dim st As WorkerStatus = Await ShareController.GetStatusAsync()
        If Not IsAlive(caller) Then Return ServeOutcome.Abandoned()
        If st IsNot Nothing AndAlso st.Running Then
            caller?.Progress?.Invoke(Localization.T("Останавливаю раздачу.."))
            Await ShareController.StopServerAsync(ServerStopRecord.OriginUser)
            Dim after As WorkerStatus = Await ShareController.GetStatusAsync()
            If Not IsAlive(caller) Then Return ServeOutcome.Abandoned()
            LastStatus = after
            caller?.StatusArrived?.Invoke(after)
            RaiseEvent Changed(Me, EventArgs.Empty)
            Return New ServeOutcome With {.Kind = ServeOutcomeKind.Stopped, .Status = after, .BusyText = WaitText(),
                                          .Hint = Localization.T("Раздача остановлена.")}
        End If
        Return Await StartListAsync(st, ask, caller, folders, hasExternalRoots)
    End Function

    ''' <summary>Start only (ticket FMSWIN-0932): the overview's start button of a stopped server with published
    ''' folders. A server that already runs is left running - this never stops anything.</summary>
    Friend Async Function StartAsync(ask As Func(Of FolderAccessQuestion, Task(Of Boolean))) As Task(Of ServeOutcome)
        Dim st As WorkerStatus = Await ShareController.GetStatusAsync()
        If st IsNot Nothing AndAlso st.Running Then
            LastStatus = st
            Return New ServeOutcome With {.Kind = ServeOutcomeKind.Started, .Status = st, .BusyText = WaitText(),
                                          .Hint = Localization.T("Раздача запущена.")}
        End If
        Return Await StartListAsync(st, ask, Nothing, Nothing, Nothing)
    End Function

    Private Async Function StartListAsync(st As WorkerStatus, ask As Func(Of FolderAccessQuestion, Task(Of Boolean)), caller As ServeCaller,
                                          folders As Func(Of List(Of ShareFolder)), hasExternalRoots As Func(Of Boolean)) As Task(Of ServeOutcome)
        Dim list As List(Of ShareFolder) = If(folders IsNot Nothing, folders.Invoke(), FoldersFor(FmsHostsOf(st)))
        Dim external As Boolean = If(hasExternalRoots IsNot Nothing, hasExternalRoots.Invoke(), HasExternalRootsIn(st))
        If list.Count = 0 AndAlso Not external Then
            Return New ServeOutcome With {.Kind = ServeOutcomeKind.NothingToServe, .Status = st, .BusyText = WaitText(),
                                          .Hint = Localization.T("Сначала добавьте папку и отметьте её галочкой.")}
        End If
        Await PreflightOf(caller).EnsureServiceAccessAsync(list, ask)
        If Not IsAlive(caller) Then Return ServeOutcome.Abandoned()
        caller?.Progress?.Invoke(Localization.T("Включаю раздачу.."))
        ' The user's own start lifts the user's own stop (FMSWIN-0932): from now on a stopped server is restored.
        ServerStopRecord.ClearUserStop()
        WorkerProcess.NoteServerChange("start", ServerStopRecord.OriginUser)
        Dim res As ShareController.ShareResult = Await ShareController.ShareFoldersAsync(list)
        If Not IsAlive(caller) Then Return ServeOutcome.Abandoned()
        LastStatus = res.Status
        caller?.StatusArrived?.Invoke(res.Status)
        RaiseEvent Changed(Me, EventArgs.Empty)
        ' A worker that answered "no" is a different problem from an address nobody has
        ' confirmed yet, and gets its own words (WORKER-IPC section 3 rule 2).
        Dim hint As String
        If Not String.IsNullOrEmpty(res.ErrorText) Then
            hint = res.ErrorText
        Else
            hint = If(res.Served, Localization.T("Раздача запущена."),
                                  Localization.T("Запущено, адрес не подтверждён - проверьте брандмауэр/сеть."))
        End If
        Return New ServeOutcome With {.Kind = ServeOutcomeKind.Started, .Status = res.Status, .BusyText = WaitText(),
                                      .Refused = If(res.ErrorText, ""), .Hint = hint}
    End Function

    ''' <summary>The host paths of the FMS-owned roots of a status (Nothing = none).</summary>
    Friend Shared Function FmsHostsOf(status As WorkerStatus) As List(Of String)
        Dim hosts As New List(Of String)()
        If status?.Roots Is Nothing Then Return hosts
        For Each r As ShareFolder In status.Roots
            If r Is Nothing OrElse Not r.IsFmsOwned OrElse String.IsNullOrEmpty(r.hostPath) Then Continue For
            hosts.Add(r.hostPath)
        Next
        Return hosts
    End Function

    Private Shared Function HasExternalRootsIn(status As WorkerStatus) As Boolean
        Return status?.Roots IsNot Nothing AndAlso status.Roots.Any(Function(r) r IsNot Nothing AndAlso Not r.IsFmsOwned)
    End Function

    Private Function PreflightOf(caller As ServeCaller) As FolderAccessPreflight
        Return If(caller?.Preflight, _preflight)
    End Function

    Private Shared Function IsAlive(caller As ServeCaller) As Boolean
        Return caller Is Nothing OrElse caller.Alive Is Nothing OrElse caller.Alive.Invoke()
    End Function

End Class
