Option Strict On

Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>
''' The shared-folder list and the server operations behind it: add, remove, configure,
''' check/uncheck, and the Start/Stop that those actions mostly make unnecessary.
'''
''' Every method here moved verbatim out of the single-file MainWindow when the class was
''' split (SPECIFICATION_SHARE_MANAGER_COMPACT_WINDOW.md §3.9) - the compact-window work is
''' layout, not a model change, and nothing about WHEN a folder reaches the worker was
''' touched.
''' </summary>
Partial Public NotInheritable Class MainWindow
    ''' <summary>The "PIN cleared" memory is the process's serving state (<see cref="ShareServing.PinClearedHost"/>,
    ''' ticket FMSWIN-0400 slice 11-B2), shared with the folder commands.</summary>
    Private Property _pinClearedHost As String
        Get
            Return ShareServing.Current.PinClearedHost
        End Get
        Set(value As String)
            ShareServing.Current.PinClearedHost = value
        End Set
    End Property

    ' --- folder-list handlers ---------------------------------------------------

    Private Async Sub OnAddFolder(sender As Object, e As EventArgs)
        Await OpenResourceAddAsync(Me, ResourceAddEntry.AddButton)
    End Sub

    Friend Async Function AddWelcomeFolderAsync(dialogOwner As Form) As Task
        If _busy Then Return
        Await OpenResourceAddAsync(dialogOwner, ResourceAddEntry.Welcome)
    End Function

    Private Async Sub OnAddCurrentFolder(sender As Object, e As EventArgs)
        If _busy OrElse _initialFolder.Length = 0 Then Return
        Try
            If Directory.Exists(_initialFolder) Then Await AddFolderInteractive(_initialFolder)
        Catch
        End Try
    End Sub

    Private Async Function AddFolderInteractive(path As String, Optional dialogOwner As Form = Nothing) As Task
        Await OpenResourceAddAsync(If(dialogOwner, Me), ResourceAddEntry.EmptyList, path)
    End Function

    Private Async Sub OnRemoveFolder(sender As Object, e As EventArgs)
        If _busy OrElse lvFolders.SelectedItems.Count = 0 Then Return
        Dim it As ListViewItem = lvFolders.SelectedItems(0)
        If TypeOf it.Tag Is ShareFolder Then Return
        Dim host As String = Convert.ToString(it.Tag)
        ' The folder's own settings - PIN, filters, destination - go with it and nothing
        ' brings them back (APP-BEHAVIOUR rule 5, ticket 028 Ф-5). Cancel is the default.
        Dim question As String = Localization.TF(
            "Убрать папку «{0}» из раздачи?" & vbCrLf & vbCrLf &
            "Телефоны перестанут её видеть, а её настройки (PIN, фильтры, папка назначения) будут удалены.",
            If(String.IsNullOrEmpty(host), it.Text, host))
        If WillStopServer(it) Then question &= vbCrLf & vbCrLf & Localization.T("Это последняя отмеченная папка: раздача остановится.")
        If ManagerBox.Show(Me, question, Me.Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning,
                           MessageBoxDefaultButton.Button2) <> DialogResult.OK Then Return
        ' The command drops the settings, then the row leaves the list, then the rest is served.
        Await WindowFolderCommands().RemoveAsync(host, Function()
                                                           If String.Equals(host, _lastTouchedRoot, StringComparison.OrdinalIgnoreCase) Then _lastTouchedRoot = ""
                                                           lvFolders.Items.Remove(it)
                                                           RestripeList()
                                                           OnResourceRowsChanged()
                                                           SelectDefaultRow()
                                                           Return True
                                                       End Function)
    End Sub

    Private Async Sub OnConfigureFolder(sender As Object, e As EventArgs)
        If _busy OrElse lvFolders.SelectedItems.Count = 0 Then Return
        Dim it As ListViewItem = lvFolders.SelectedItems(0)
        If TypeOf it.Tag Is ShareFolder Then
            If DirectCast(it.Tag, ShareFolder).owner = "filedo" Then Await ShowDisksAsync()
            Return
        End If
        Dim host As String = Convert.ToString(it.Tag)
        If String.IsNullOrEmpty(host) Then Return
        Dim before As ShareRootParams = ShareRootParamsStore.GetFor(host)
        Using dlg As New Share_Root_Params_Form(it.Text, before)
            If dlg.ShowDialog(Me) <> DialogResult.OK Then Return
            Dim after As ShareRootParams = dlg.Result
            If after.AccessPin.Length > 0 AndAlso String.Equals(_pinClearedHost, host, StringComparison.OrdinalIgnoreCase) Then _pinClearedHost = Nothing
            If before.AccessPin.Length > 0 AndAlso after.AccessPin.Length = 0 Then _pinClearedHost = host
            ShareRootParamsStore.SetFor(host, after)
            _lastTouchedRoot = host
            it.SubItems(1).Text = ProfileLabel(after)
            it.SubItems(3).Text = RoLabel(after)
            If (before.IsWritable() <> after.IsWritable() OrElse Not String.Equals(before.AccessPin, after.AccessPin, StringComparison.Ordinal)) AndAlso
                it.Checked AndAlso _status IsNot Nothing AndAlso _status.Running Then
                If IsDisposed Then Return
                Await ApplySharedFoldersAsync()
            End If
        End Using
    End Sub

    Private Sub OnListMouseDown(sender As Object, e As MouseEventArgs)
        Try
            Dim hit As ListViewHitTestInfo = lvFolders.HitTest(e.Location)
            _suppressCheck = (e.Clicks = 2 AndAlso hit IsNot Nothing AndAlso hit.Location <> ListViewHitTestLocations.StateImage)
            If e.Button = MouseButtons.Right AndAlso hit IsNot Nothing AndAlso hit.Item IsNot Nothing Then
                If Not hit.Item.Selected Then
                    lvFolders.SelectedItems.Clear()
                    hit.Item.Selected = True
                    hit.Item.Focused = True
                End If
            End If
        Catch
        End Try
    End Sub

    Private Sub OnItemCheck(sender As Object, e As ItemCheckEventArgs)
        ' A refresh is in flight: the list stays enabled (a disabled list is unreadable on the dark palette, see
        ' SetBusy), so the tick is refused here instead. Programmatic fills run with _loading and pass.
        If _busy AndAlso Not _loading Then
            e.NewValue = e.CurrentValue
            Return
        End If
        If Not _loading AndAlso TypeOf lvFolders.Items(e.Index).Tag Is ShareFolder Then
            e.NewValue = e.CurrentValue
            Return
        End If
        If _suppressCheck Then
            e.NewValue = e.CurrentValue
            _suppressCheck = False
        End If
    End Sub

    Private Async Sub OnItemChecked(sender As Object, e As ItemCheckedEventArgs)
        If _loading OrElse _busy Then Return
        If TypeOf e.Item.Tag Is ShareFolder Then Return
        ' Unticking the last folder stops a running server and disconnects every phone
        ' on it - asked first (APP-BEHAVIOUR rule 5, ticket 028 Ф-5).
        If Not e.Item.Checked AndAlso ServerIsRunning() AndAlso CurrentShareFolders().Count = 0 AndAlso Not HasExternalRoots() Then
            If ManagerBox.Show(Me, Localization.T("Это последняя отмеченная папка. Снять отметку и остановить раздачу? Подключённые телефоны будут отключены."),
                               Me.Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning,
                               MessageBoxDefaultButton.Button2) <> DialogResult.OK Then
                Dim prev As Boolean = _loading
                _loading = True
                e.Item.Checked = True
                _loading = prev
                Return
            End If
        End If
        Await WindowFolderCommands().SetServedAsync(Convert.ToString(e.Item.Tag), e.Item.Checked)
    End Sub

    Private Function ServerIsRunning() As Boolean
        Return _status IsNot Nothing AndAlso _status.Running
    End Function

    ''' <summary>True when removing <paramref name="item"/> leaves a running server with no
    ''' checked folder - ApplySharedFoldersAsync then stops it.</summary>
    Private Function WillStopServer(item As ListViewItem) As Boolean
        Dim rows As New List(Of FolderRow)()
        For Each it As ListViewItem In lvFolders.Items
            rows.Add(New FolderRow With {.HostPath = Convert.ToString(it.Tag), .Served = it.Checked})
        Next
        Return FolderServeRules.WillStopServer(rows, Convert.ToString(item.Tag), ServerIsRunning(), HasExternalRoots())
    End Function

    ''' <summary>True when the folder is already in the share list (UI thread).</summary>
    Friend Function HasShareRow(path As String) As Boolean
        If String.IsNullOrWhiteSpace(path) OrElse lvFolders Is Nothing Then Return False
        For Each existing As ListViewItem In lvFolders.Items
            If String.Equals(Convert.ToString(existing.Tag), path, StringComparison.OrdinalIgnoreCase) Then Return True
        Next
        Return False
    End Function

    Friend Sub SelectSharedFolder(path As String)
        For Each item As ListViewItem In lvFolders.Items
            If String.Equals(Convert.ToString(item.Tag), path, StringComparison.OrdinalIgnoreCase) Then
                SelectRow(item)
                Return
            End If
        Next
    End Sub

    Private Function AddShareRow(path As String, Optional paramsAreConfirmed As Boolean = False) As Boolean
        If String.IsNullOrWhiteSpace(path) Then Return False
        For Each existing As ListViewItem In lvFolders.Items
            If String.Equals(Convert.ToString(existing.Tag), path, StringComparison.OrdinalIgnoreCase) Then Return False
        Next
        ' A freshly added folder defaults to the "Все файлы"/all_files profile (owner
        ' request) unless it already carries saved params. Persist it so the column, the
        ' resource dialog and the .fmscfg export all start from all_files. The class
        ' default stays "none" (Android import default / v1-purity invariant); only a
        ' new add in this app opts into all_files.
        Dim prm As ShareRootParams = ShareRootParamsStore.GetFor(path)
        If prm.IsDefault() AndAlso Not paramsAreConfirmed Then
            prm.Profile = "all_files"
            ShareRootParamsStore.SetFor(path, prm)
        End If
        Dim prev As Boolean = _loading
        _loading = True
        Try
            Dim it As New ListViewItem(If(prm.Label.Trim().Length > 0, prm.Label, ShareFolderDisplayName(path))) With {.Checked = True, .Tag = path}
            it.SubItems.Add(ProfileLabel(prm))
            it.SubItems.Add(Localization.LtrValue(path))   ' display only: .Tag keeps the real path
            it.SubItems.Add(RoLabel(prm))
            lvFolders.Items.Add(it)
            _lastTouchedRoot = path
            SelectRow(it)
        Finally
            _loading = prev
        End Try
        RestripeList()
        OnResourceRowsChanged()
        Return True
    End Function

    Private Sub PopulateFolders(roots As List(Of ShareFolder))
        If roots Is Nothing Then Return
        Dim prev As Boolean = _loading
        _loading = True
        lvFolders.BeginUpdate()
        Try
            lvFolders.Items.Clear()
            ' The old window lists the served roots only: the known-folders list (DS-1) is the kit page's.
            For Each row As FolderRow In FolderListSource.Merge(roots, Array.Empty(Of String)(), Nothing, Nothing)
                Dim host As String = row.HostPath
                Dim it As New ListViewItem(row.Name) With {.Checked = True, .Tag = host}
                it.SubItems.Add(ProfileLabel(row.Params))
                it.SubItems.Add(Localization.LtrValue(host))   ' display only: .Tag keeps the real path
                it.SubItems.Add(RoLabel(row.Params))
                lvFolders.Items.Add(it)
            Next
            RestripeList()
            SelectDefaultRow()
        Finally
            lvFolders.EndUpdate()
            _loading = prev
        End Try
        ' Inside BeginUpdate/EndUpdate the ListView does not raise SelectedIndexChanged for
        ' every language, so the button state is asked for once the list is settled.
        RefreshRowActionButtons()
        OnResourceRowsChanged()
    End Sub

    ''' <summary>
    ''' Puts the selection back on the row that was created or edited last, so the list
    ''' opens on the folder the user was working with rather than on nothing at all. With
    ''' no such row - a fresh session - the last row wins: folders are appended, so it is
    ''' the most recently added one.
    ''' </summary>
    Private Sub SelectDefaultRow()
        If lvFolders Is Nothing OrElse lvFolders.Items.Count = 0 Then Return
        If lvFolders.SelectedItems.Count > 0 Then Return
        Dim target As ListViewItem = Nothing
        If _lastTouchedRoot.Length > 0 Then
            For Each it As ListViewItem In lvFolders.Items
                If String.Equals(Convert.ToString(it.Tag), _lastTouchedRoot, StringComparison.OrdinalIgnoreCase) Then
                    target = it
                    Exit For
                End If
            Next
        End If
        SelectRow(If(target, lvFolders.Items(lvFolders.Items.Count - 1)))
    End Sub

    ''' <summary>Selects one row and scrolls it into view. Selecting is not focusing: the
    ''' list is not given the keyboard focus here, because this runs while the user may be
    ''' anywhere else in the window.</summary>
    Private Sub SelectRow(it As ListViewItem)
        If it Is Nothing Then Return
        Try
            lvFolders.SelectedItems.Clear()
            it.Selected = True
            it.Focused = True
            it.EnsureVisible()
        Catch
        End Try
        RefreshRowActionButtons()
    End Sub

    ''' <summary>
    ''' "Редактировать" acts on THE selected row, so it is offered only when there is one.
    ''' The busy/worker-availability rule <see cref="SetBusy"/> applies to every button
    ''' still holds - this is the single place where the two are combined.
    ''' </summary>
    Private Sub RefreshRowActionButtons()
        If btnParams Is Nothing OrElse lvFolders Is Nothing Then Return
        Dim hasSelected As Boolean = Not _busy AndAlso WorkerProcess.IsAvailable() AndAlso
                                     lvFolders.Enabled AndAlso lvFolders.SelectedItems.Count > 0
        btnParams.Enabled = hasSelected
        If btnOutsideAccess IsNot Nothing Then btnOutsideAccess.Enabled = hasSelected
        If lvFolders.SelectedItems.Count > 0 AndAlso TypeOf lvFolders.SelectedItems(0).Tag Is ShareFolder Then
            btnParams.Enabled = btnParams.Enabled AndAlso DirectCast(lvFolders.SelectedItems(0).Tag, ShareFolder).owner = "filedo"
            btnRemove.Enabled = False
            If btnOutsideAccess IsNot Nothing Then btnOutsideAccess.Enabled = False
        Else
            btnRemove.Enabled = Not _busy AndAlso WorkerProcess.IsAvailable() AndAlso lvFolders.SelectedItems.Count > 0
        End If
    End Sub

    Private Sub OnOutsideAccessClicked(sender As Object, e As EventArgs)
        If lvFolders.SelectedItems.Count = 0 Then Return
        Dim it As ListViewItem = lvFolders.SelectedItems(0)
        Dim host As String = Convert.ToString(it.Tag)
        Dim shareName As String = it.Text
        Dim publisher As ExchangePublisher = ExchangeDeviceHost.Current?.Publisher
        Using dlg As New Folder_Outside_Access_Form(shareName, host, publisher)
            dlg.ShowDialog(Me)
        End Using
    End Sub

    Private Sub OnListSelectionChanged(sender As Object, e As EventArgs)
        RefreshRowActionButtons()
    End Sub

    Private Function CurrentShareFolders() As List(Of ShareFolder)
        Dim hosts As New List(Of String)()
        Dim wanted As New List(Of String)()
        For Each it As ListViewItem In lvFolders.Items
            If TypeOf it.Tag Is ShareFolder Then Continue For
            If Not it.Checked Then Continue For
            Dim host As String = Convert.ToString(it.Tag)
            If String.IsNullOrEmpty(host) Then Continue For
            hosts.Add(host)
            wanted.Add(it.Text)
        Next
        ' The names, read-only flags and PINs come from the one builder of every list the worker gets.
        Return ShareServing.FoldersFor(hosts, wanted, AddressOf ShareRootParamsStore.GetFor, _pinClearedHost)
    End Function

    ''' <summary>The folders of this list, ticked or not (external roots excluded): the served set the folder
    ''' commands of this window see, so their duplicate guard is the one <see cref="AddShareRow"/> always had.</summary>
    Private Function ListedHosts() As IReadOnlyList(Of String)
        Dim hosts As New List(Of String)()
        For Each it As ListViewItem In lvFolders.Items
            If TypeOf it.Tag Is ShareFolder Then Continue For
            Dim host As String = Convert.ToString(it.Tag)
            If Not String.IsNullOrEmpty(host) Then hosts.Add(host)
        Next
        Return hosts
    End Function

    ''' <summary>The folder commands of this window (ticket FMSWIN-0400, slice 11-B2): its list is the served set and
    ''' its own apply serves it, so the rows, the busy line and the access questions stay as they were.</summary>
    Private Function WindowFolderCommands() As FolderCommands
        Return New FolderCommands(New RegistryFolderStore(AddressOf ListedHosts),
                                  Function(served As IEnumerable(Of String), startServing As Boolean) ApplySharedFoldersAsync(Nothing, startServing))
    End Function

    ''' <summary>What this window lends a serve step: its preflight, its life, its hint line and its status.</summary>
    Private Function ServeCallerOf() As ServeCaller
        Return New ServeCaller With {
            .Preflight = Preflight(),
            .Alive = Function() Not IsDisposed,
            .Progress = AddressOf SetHint,
            .StatusArrived = Sub(st As WorkerStatus)
                                 _status = st
                                 ApplyStatusToUi()
                             End Sub}
    End Function

    ' --- server ops -------------------------------------------------------------

    ''' <summary>
    ''' Gives the service account access to the folders that are about to be served, at
    ''' the moment they are chosen - which is the only moment a user has any reason to
    ''' think about it.
    '''
    ''' In Server mode the worker runs as LOCAL SERVICE, so a folder the person picking
    ''' it can obviously read may be invisible to the thing that actually serves it.
    ''' That grant used to be a button in the Hosting console, which is a fair repair
    ''' path and a terrible primary one: nothing about adding a folder suggests you must
    ''' then go and find it, and until you did, the phone got an empty or unopenable
    ''' folder with no explanation anywhere.
    '''
    ''' No-op unless something is genuinely missing, so the common case adds no prompt:
    ''' <see cref="FolderAccess.RootsNeedingGrant"/> reads the ACLs without elevation
    ''' first, and only a real gap raises the one UAC prompt. Declining is allowed and
    ''' says what it costs - the folders stay in the list and the console can still fix
    ''' them later.
    ''' </summary>
    ''' <summary>The access preflight of this window (<see cref="FolderAccessPreflight"/>, ticket FMSWIN-0400
    ''' slice 11-B1): one instance, so the walked subtree set and the served-folder offer are remembered.</summary>
    Private Function Preflight() As FolderAccessPreflight
        If _preflight Is Nothing Then
            _preflight = New FolderAccessPreflight(AddressOf SetHint, Function() Not IsDisposed)
        End If
        Return _preflight
    End Function

    Private _preflight As FolderAccessPreflight

    ''' <summary>Today's message box for an access question: the window caption, OK/Cancel, the icon of its kind.</summary>
    Private Function AccessAsker(Optional dialogOwner As Form = Nothing) As Func(Of FolderAccessQuestion, Task(Of Boolean))
        Return Function(q As FolderAccessQuestion) As Task(Of Boolean)
                   Dim icon As MessageBoxIcon = If(q.Kind = FolderAccessQuestionKind.SubtreeGrant, MessageBoxIcon.Warning, MessageBoxIcon.Question)
                   Dim answer As DialogResult = ManagerBox.Show(If(dialogOwner, Me), q.Prompt, Me.Text, MessageBoxButtons.OKCancel, icon)
                   Return Task.FromResult(answer = DialogResult.OK)
               End Function
    End Function

    Friend Shared Function BlockedReadOnlySubset(blocked As List(Of String), folders As List(Of ShareFolder)) As List(Of String)
        Return FolderAccessPreflight.BlockedReadOnlySubset(blocked, folders)
    End Function

    ''' <summary>
    ''' Re-checks which shared folders the service account cannot read, marks those rows
    ''' and returns how many there are.
    '''
    ''' Runs on every status refresh because the answer changes under the window - an
    ''' elevated grant, a folder swapped out, a switch to service hosting - but the DACL
    ''' reads (and the drive probes a disconnected mapped drive can block on for seconds)
    ''' happen OFF the UI thread (ticket 054 H-19): this used to run synchronously twenty
    ''' times in one reachability poll and could pin the window for most of it.
    '''
    ''' The row is coloured rather than renamed: the item text IS the share name the
    ''' phone sees (<see cref="CurrentShareFolders"/> reads it back), so decorating it
    ''' would rename the share.
    ''' </summary>
    Private Function RefreshFolderAccessAsync() As Task
        ' Coalesced: ApplyStatusToUi fires one, and the entry flow awaits one - the same
        ' walk serves both, and a burst of status refreshes cannot queue walks behind
        ' each other.
        If _accessRefresh IsNot Nothing AndAlso Not _accessRefresh.IsCompleted Then Return _accessRefresh
        _accessRefresh = RefreshFolderAccessCoreAsync()
        Return _accessRefresh
    End Function

    Private _accessRefresh As Task

    Private Async Function RefreshFolderAccessCoreAsync() As Task
        If lvFolders Is Nothing Then Return
        ' The ListView is read on the UI thread; only the disk/ACL work moves off it.
        Dim current As List(Of ShareFolder) = CurrentShareFolders()
        Dim key As String = FolderAccessKeyOf(current)
        Dim blocked As HashSet(Of String) = Nothing
        Dim network As HashSet(Of String) = Nothing
        Await Task.Run(Sub()
                           blocked = HostsOf(FolderAccess.RootsNeedingGrant(current))
                           network = HostsOf(FolderAccess.NetworkRootsInServerMode(current))
                       End Sub)
        ' The window may have closed while the walk was out (ticket 054 H-11)...
        If IsDisposed OrElse Disposing Then Return
        ' ...or the list may have moved on - painting a stale answer over a fresh list
        ' would name folders that are no longer shared and miss ones that just were.
        If Not String.Equals(key, FolderAccessKeyOf(CurrentShareFolders()), StringComparison.OrdinalIgnoreCase) Then Return
        _rootsWithoutAccess = ApplyFolderAccessWarnings(blocked, network)
        ' The state line carries the no-access warning; it was painted before this answer
        ' existed, so paint it again now that it does.
        UpdateStateLine(_status IsNot Nothing AndAlso _status.Running)
    End Function

    Private Shared Function HostsOf(roots As List(Of ShareFolder)) As HashSet(Of String)
        Dim set_ As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each r As ShareFolder In roots
            If r IsNot Nothing AndAlso Not String.IsNullOrEmpty(r.hostPath) Then set_.Add(r.hostPath)
        Next
        Return set_
    End Function

    ''' <summary>Identity of a folder list for the refresh guard: read/write matters as
    ''' much as the path, because a writable root asks more of the serving account.</summary>
    Private Shared Function FolderAccessKeyOf(folders As List(Of ShareFolder)) As String
        Dim sb As New System.Text.StringBuilder()
        For Each f As ShareFolder In folders
            sb.Append(If(f?.hostPath, "")).Append(If(f IsNot Nothing AndAlso f.readOnly, "|ro", "|rw")).Append(vbLf)
        Next
        Return sb.ToString()
    End Function

    ''' <summary>Paints the verdicts onto the rows. A network folder is not a missing
    ''' grant - no grant helps it (ticket 054 H-19) - but it is just as unservable, and
    ''' says so in its own words.</summary>
    Private Function ApplyFolderAccessWarnings(blocked As HashSet(Of String), network As HashSet(Of String)) As Integer
        Dim tip As String = HostingText.FolderNoAccessTip()
        Dim networkTip As String = tip
        For Each it As ListViewItem In lvFolders.Items
            Dim host As String = Convert.ToString(it.Tag)
            Dim isNetwork As Boolean = Not String.IsNullOrEmpty(host) AndAlso network.Contains(host)
            Dim bad As Boolean = isNetwork OrElse (Not String.IsNullOrEmpty(host) AndAlso blocked.Contains(host))
            ' Set the ink explicitly: native owner-draw can use black for an empty row colour.
            it.ForeColor = If(bad, ThemeService.Palette.Danger, ThemeService.Palette.TextPrimary)
            it.ToolTipText = If(isNetwork, networkTip, If(bad, tip, ""))
        Next
        Return blocked.Count + network.Count
    End Function

    ''' <summary>
    ''' Offers the grant for folders that are already being served without it - the
    ''' state an installation lands in when the service was registered by something that
    ''' had no folder list to hand it (the Server installer over a User edition that was
    ''' already sharing), or when the offer at folder-pick time was declined.
    '''
    ''' The elevated helper now also grants on every service start, so this is the second
    ''' net rather than the only one: it covers the case where the service is already up
    ''' and nobody is going to restart it.
    ''' </summary>
    Private Async Function OfferGrantForServedFoldersAsync() As Task
        If _rootsWithoutAccess = 0 Then Return
        If Not Await Preflight().OfferGrantForServedFoldersAsync(CurrentShareFolders(), _rootsWithoutAccess, AccessAsker()) Then Return
        If IsDisposed Then Return
        ApplyStatusToUi()
    End Function

    ''' <summary>Serves the ticked rows (<see cref="ShareServing.ApplyAsync"/>, ticket FMSWIN-0400 slice 11-B2) with this
    ''' window's busy line, preflight and status, then polls the address the worker has not confirmed yet.</summary>
    Private Async Function ApplySharedFoldersAsync(Optional dialogOwner As Form = Nothing, Optional startServing As Boolean = True) As Task(Of ServeOutcome)
        CancelReachabilityPoll()
        SetBusy(True, ShareServing.ApplyingText())
        Dim outcome As ServeOutcome = Await ShareServing.Current.ApplyAsync(CurrentShareFolders(), startServing, AccessAsker(dialogOwner), ServeCallerOf())
        ' The window may have closed while the worker was busy (ticket 054 H-11).
        If outcome.Kind = ServeOutcomeKind.Abandoned Then Return outcome
        SetBusy(False)
        ' The busy text ("Обновляю список папок..") is cleared with the refresh; only a refusal stays on the line.
        ' SetBusy(False) never clears it, so a successful refresh used to leave it standing for good.
        SetHint(outcome.Hint)
        If _status IsNot Nothing AndAlso _status.Running AndAlso _status.Reachability Is Nothing Then Await PollReachabilityAsync()
        Return outcome
    End Function

    Private Async Sub OnToggle(sender As Object, e As EventArgs)
        If _busy Then Return
        CancelReachabilityPoll()
        SetBusy(True, ShareServing.WaitText())
        Dim outcome As ServeOutcome = Await ShareServing.Current.ToggleAsync(AccessAsker(), ServeCallerOf(),
                                                                            AddressOf CurrentShareFolders, AddressOf HasExternalRoots)
        If outcome.Kind = ServeOutcomeKind.Abandoned Then Return
        SetBusy(False)
        SetHint(outcome.Hint)
        If outcome.Kind = ServeOutcomeKind.Started AndAlso _status IsNot Nothing AndAlso _status.Running AndAlso
           _status.Reachability Is Nothing Then Await PollReachabilityAsync()
    End Sub

    ' --- small helpers ----------------------------------------------------------

    ''' <summary>RO-column cell: the canonical name of status.locked = hard read-only
    ''' (server blocks writes), painted as the padlock glyph by OnFolderDrawSubItem; "~" =
    ''' soft read-only (phone shown read-only, server still writable); blank otherwise.
    ''' The cell keeps a real text so a screen reader says "read-only", not nothing.
    ''' A check mark used to stand here - but a check mark is status.ok / action.confirm,
    ''' so a read-only folder read as "fine" (ICON-SET rule 1, spec 027 phase 7).</summary>
    Private Shared Function RoLabel(p As ShareRootParams) As String
        If p Is Nothing Then Return ""
        If Not p.IsWritable() Then Return HardReadOnlyText()
        If p.SoftReadOnlyInEffect() Then Return "~"   ' a destination ignores the hint (ticket 034)
        Return ""
    End Function

    Private Shared Function HardReadOnlyText() As String
        Return FolderText.HardReadOnlyText()
    End Function

    ''' <summary>Two kinds of cell are drawn here. A hard read-only RO cell gets the
    ''' status.locked glyph. And every cell of a SELECTED row: once the list loses the
    ''' focus - a click on any button, another window, the screenshot tool - a selected
    ''' row falls back to the classic inactive-selection look, SystemColors.Control grey
    ''' with black text, unreadable on the dark palette; the RO cell already painted
    ''' itself from the palette for that reason. The unselected rows - zebra stripes,
    ''' warning ink, the check boxes, the headers - stay with Windows. In the light
    ''' palette these formulas restate to exactly the classic colours, so light mode
    ''' keeps its look.</summary>
    Private Sub OnFolderDrawSubItem(sender As Object, e As DrawListViewSubItemEventArgs)
        Dim selected As Boolean = e.Item.Selected
        Dim lockCell As Boolean = e.ColumnIndex = 3 AndAlso e.SubItem IsNot Nothing AndAlso
                                  e.SubItem.Text = HardReadOnlyText()
        If Not selected AndAlso Not lockCell Then
            e.DrawDefault = True
            Return
        End If
        e.DrawDefault = False
        Dim focused As Boolean = lvFolders.Focused
        Dim theme As ThemePalette = ThemeService.Palette
        Dim back As Color = If(selected, If(focused, theme.Accent, theme.SurfaceWindow), lvFolders.BackColor)
        Dim ink As Color = If(selected AndAlso focused, theme.AccentInk, theme.Restate(e.Item.ForeColor, False))
        ' Column 0 carries the check box at the cell's left edge. DrawDefault is off for the
        ' selected row, so Windows never paints that box: the fill covers the whole cell and
        ' the box is drawn below in its real state, the text starts at the label.
        Dim left As Integer = e.Bounds.Left
        Dim textLeft As Integer = left
        If e.ColumnIndex = 0 Then
            Dim label As Rectangle = lvFolders.GetItemRect(e.ItemIndex, ItemBoundsPortion.Label)
            textLeft = Math.Max(e.Bounds.Left, label.Left)
        End If
        Using b As New SolidBrush(back)
            e.Graphics.FillRectangle(b, left, e.Bounds.Top, e.Bounds.Right - left, e.Bounds.Height)
        End Using
        If e.ColumnIndex = 0 AndAlso lvFolders.CheckBoxes Then
            Dim state As System.Windows.Forms.VisualStyles.CheckBoxState = If(e.Item.Checked, System.Windows.Forms.VisualStyles.CheckBoxState.CheckedNormal, System.Windows.Forms.VisualStyles.CheckBoxState.UncheckedNormal)
            Dim boxSize As Size = CheckBoxRenderer.GetGlyphSize(e.Graphics, state)
            Dim boxX As Integer = left + Math.Max(0, (textLeft - left - boxSize.Width) \ 2)
            Dim boxY As Integer = e.Bounds.Top + (e.Bounds.Height - boxSize.Height) \ 2
            CheckBoxRenderer.DrawCheckBox(e.Graphics, New Point(boxX, boxY), state)
        End If
        If lockCell Then
            Dim size As Integer = Math.Min(LogicalToDeviceUnits(16), Math.Max(1, e.Bounds.Height - 2))
            Using glyph As Bitmap = GlyphRenderer.Render("status.locked", size, ink, AddressOf CompanionAssets.OpenBundledAsset)
                e.Graphics.DrawImage(glyph, e.Bounds.Left + (e.Bounds.Width - size) \ 2,
                                     e.Bounds.Top + (e.Bounds.Height - size) \ 2, size, size)
            End Using
            Return
        End If
        Dim cellText As String = If(e.SubItem Is Nothing, "", e.SubItem.Text)   ' column 0's SubItem is the item itself
        If cellText.Length > 0 Then
            Dim bounds As New Rectangle(textLeft + 2, e.Bounds.Top, e.Bounds.Right - textLeft - 4, e.Bounds.Height)
            TextRenderer.DrawText(e.Graphics, cellText, lvFolders.Font, bounds, ink,
                                  TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine Or
                                  TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix)
        End If
    End Sub

    ''' <summary>Owner-drawn full-row-select lists repaint a hovered row without raising
    ''' DrawSubItem for it (a long-standing WinForms quirk), which would wipe the padlock
    ''' until the next full repaint - so a hovered row is invalidated whole.</summary>
    Private Sub OnFolderListMouseMove(sender As Object, e As MouseEventArgs)
        Dim hit As ListViewItem = lvFolders.GetItemAt(e.X, e.Y)
        If hit Is _lastHoveredFolder Then Return
        If _lastHoveredFolder IsNot Nothing AndAlso _lastHoveredFolder.ListView Is lvFolders Then
            lvFolders.Invalidate(_lastHoveredFolder.Bounds)
        End If
        _lastHoveredFolder = hit
        If hit IsNot Nothing Then lvFolders.Invalidate(hit.Bounds)
    End Sub

    Private _lastHoveredFolder As ListViewItem

    ''' <summary>"Тип" column: the folder's export profile in the same words the
    ''' resource dialog's "Тип ресурса" combo uses. A plain (none) folder shows
    ''' blank - like the RO column, the cell is empty at the default.</summary>
    Private Shared Function ProfileLabel(p As ShareRootParams) As String
        Return FolderText.ProfileText(p)
    End Function

    ''' <summary>A new row's name - the one the phone will see (<see cref="FolderText.DisplayName"/>).</summary>
    Private Shared Function ShareFolderDisplayName(path As String) As String
        Return FolderText.DisplayName(path)
    End Function

    ''' <summary>Alternate row tint. The light odd-row blue predates the palette and is kept; in
    ''' dark mode the rows alternate between the two surface roles (spec 060). Also restates the
    ''' "blocked folder" ink, which a theme switch would otherwise leave in the other palette.</summary>
    Private Sub RestripeList()
        RefreshEmptyResourceHint()
        Dim theme As ThemePalette = ThemeService.Palette
        Dim even As Color = theme.SurfaceRaised
        Dim odd As Color = theme.SurfaceWindow
        For i As Integer = 0 To lvFolders.Items.Count - 1
            Dim it As ListViewItem = lvFolders.Items(i)
            it.BackColor = If((i And 1) = 0, even, odd)
            it.ForeColor = If(ThemePalette.RoleForColor(it.ForeColor, False) = ThemeRole.Danger,
                             theme.Danger, theme.TextPrimary)
        Next
        RelayoutContent()
    End Sub

End Class
