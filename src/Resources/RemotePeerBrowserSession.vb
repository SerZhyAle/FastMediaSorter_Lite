#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>One shared folder entry offered inside the remote peer folder browser (FMSWIN-1502).</summary>
Friend NotInheritable Class RemotePeerBrowserShare

    Friend Sub New(computerName As String, entryId As String, deviceId As String,
                   row As ViewerPeerFolderRow, Optional isMultiComputer As Boolean = False)
        If row Is Nothing Then Throw New ArgumentNullException(NameOf(row))
        Me.ComputerName = MyDevicesListModel.ComputerName(computerName)
        Me.EntryId = If(entryId, String.Empty)
        Me.DeviceId = If(deviceId, String.Empty)
        Me.Row = row
        Me.IsMultiComputer = isMultiComputer
        Me.Key = Me.EntryId & "|" & Me.DeviceId & "|" & Me.Row.ResourceId
    End Sub

    Friend ReadOnly Property Key As String
    Friend ReadOnly Property ComputerName As String
    Friend ReadOnly Property EntryId As String
    Friend ReadOnly Property DeviceId As String
    Friend ReadOnly Property Row As ViewerPeerFolderRow
    Friend ReadOnly Property IsMultiComputer As Boolean

End Class

''' <summary>One row displayed by the remote peer folder browser list (FMSWIN-1502).</summary>
Friend NotInheritable Class RemotePeerBrowserItem

    Friend Sub New(key As String, name As String, details As String, glyph As String,
                   isShare As Boolean, isProtected As Boolean, remotePath As String,
                   share As RemotePeerBrowserShare)
        Me.Key = If(key, String.Empty)
        Me.Name = If(name, String.Empty)
        Me.Details = If(details, String.Empty)
        Me.Glyph = If(glyph, String.Empty)
        Me.IsShare = isShare
        Me.IsProtected = isProtected
        Me.RemotePath = If(remotePath, String.Empty)
        Me.Share = share
    End Sub

    Friend ReadOnly Property Key As String
    Friend ReadOnly Property Name As String
    Friend ReadOnly Property Details As String
    Friend ReadOnly Property Glyph As String
    Friend ReadOnly Property IsShare As Boolean
    Friend ReadOnly Property IsProtected As Boolean
    Friend ReadOnly Property RemotePath As String
    Friend ReadOnly Property Share As RemotePeerBrowserShare

End Class

''' <summary>A temporary browse connection owned by the browser dialog and disposed on switch or close (FMSWIN-1502).</summary>
Friend NotInheritable Class RemotePeerBrowseConnection
    Implements IDisposable

    Private ReadOnly _dirProvider As IManagerDirectoryProvider
    Private ReadOnly _driveProvider As IFileSystemProvider
    Private ReadOnly _listDelegate As Func(Of String, CancellationToken, DirectoryListing)
    Private ReadOnly _disposable As IDisposable
    Private _disposed As Integer

    Private Sub New(succeeded As Boolean, failureMessage As String, resource As ResourceDescriptor,
                    kind As ResourceKind, rootPath As String,
                    dirProvider As IManagerDirectoryProvider,
                    driveProvider As IFileSystemProvider,
                    listDelegate As Func(Of String, CancellationToken, DirectoryListing),
                    disposable As IDisposable)
        Me.Succeeded = succeeded
        Me.FailureMessage = If(failureMessage, String.Empty)
        Me.Resource = resource
        Me.Kind = kind
        Me.RootPath = If(succeeded, If(RemotePeerBrowserModel.EffectiveRoot(kind, rootPath), "/"), String.Empty)
        _dirProvider = dirProvider
        _driveProvider = driveProvider
        _listDelegate = listDelegate
        _disposable = disposable
    End Sub

    Friend ReadOnly Property Succeeded As Boolean
    Friend ReadOnly Property FailureMessage As String
    Friend ReadOnly Property Resource As ResourceDescriptor
    Friend ReadOnly Property Kind As ResourceKind
    Friend ReadOnly Property RootPath As String

    Friend Shared Function FromDirectoryProvider(resource As ResourceDescriptor,
                                                 provider As IManagerDirectoryProvider,
                                                 kind As ResourceKind,
                                                 rootPath As String,
                                                 Optional disposable As IDisposable = Nothing) As RemotePeerBrowseConnection
        If provider Is Nothing Then Return Failed(ResourceMessages.ForFailure(New ResourceFailure(ResourceFailureKind.Unsupported)))
        Return New RemotePeerBrowseConnection(True, String.Empty, resource, kind, rootPath, provider, Nothing, Nothing, disposable)
    End Function

    Friend Shared Function FromDriveProvider(resource As ResourceDescriptor,
                                             provider As IFileSystemProvider,
                                             Optional rootPath As String = "/",
                                             Optional disposable As IDisposable = Nothing) As RemotePeerBrowseConnection
        If provider Is Nothing Then Return Failed(ResourceMessages.ForFailure(New ResourceFailure(ResourceFailureKind.Unsupported)))
        Return New RemotePeerBrowseConnection(True, String.Empty, resource, ResourceKind.Drive, rootPath, Nothing, provider, Nothing, disposable)
    End Function

    Friend Shared Function FromDelegate(resource As ResourceDescriptor,
                                        kind As ResourceKind,
                                        rootPath As String,
                                        listFunc As Func(Of String, CancellationToken, DirectoryListing),
                                        Optional disposable As IDisposable = Nothing) As RemotePeerBrowseConnection
        If listFunc Is Nothing Then Return Failed(ResourceMessages.ForFailure(New ResourceFailure(ResourceFailureKind.Unsupported)))
        Return New RemotePeerBrowseConnection(True, String.Empty, resource, kind, rootPath, Nothing, Nothing, listFunc, disposable)
    End Function

    Friend Shared Function Failed(message As String) As RemotePeerBrowseConnection
        Return New RemotePeerBrowseConnection(False, message, Nothing, ResourceKind.Local, String.Empty, Nothing, Nothing, Nothing, Nothing)
    End Function

    Friend Function ListDirectory(dirPath As String, ct As CancellationToken) As DirectoryListing
        If Volatile.Read(_disposed) <> 0 Then Return DirectoryListing.Cancelled()
        Try
            If _listDelegate IsNot Nothing Then
                Dim delegated As DirectoryListing = _listDelegate(dirPath, ct)
                Return If(delegated, DirectoryListing.Failed(New ResourceFailure(ResourceFailureKind.Transport)))
            End If
            If _dirProvider IsNot Nothing Then
                Dim listed As DirectoryListing = _dirProvider.ListChildren(dirPath, ct)
                Return If(listed, DirectoryListing.Failed(New ResourceFailure(ResourceFailureKind.Transport)))
            End If
            If _driveProvider IsNot Nothing Then
                Dim entries As IReadOnlyList(Of ResourceEntry) = _driveProvider.ListEntries(dirPath, ct)
                Return DirectoryListing.Listed(entries)
            End If
            Return DirectoryListing.Failed(New ResourceFailure(ResourceFailureKind.Unsupported))
        Catch ex As OperationCanceledException
            Return DirectoryListing.Cancelled()
        Catch ex As ResourceFailureException
            If RemotePeerBrowserModel.IsRefusal(ex.Failure) Then
                Return DirectoryListing.Denied(ex.Failure)
            End If
            Return DirectoryListing.FromFailure(ex.Failure)
        Catch ex As Exception
            Return DirectoryListing.Failed(ResourceFailure.FromException(ex))
        End Try
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        If Interlocked.Exchange(_disposed, 1) <> 0 Then Return
        If _disposable IsNot Nothing Then
            Try
                _disposable.Dispose()
            Catch
            End Try
        End If
    End Sub

End Class

''' <summary>Outcome of attaching (and, when needed, unlocking with a PIN) a shared folder (FMSWIN-1502).</summary>
Friend NotInheritable Class RemotePeerAttachResult

    Private Sub New(succeeded As Boolean, cancelled As Boolean, resource As ResourceDescriptor, failureMessage As String)
        Me.Succeeded = succeeded
        Me.Cancelled = cancelled
        Me.Resource = resource
        Me.FailureMessage = If(failureMessage, String.Empty)
    End Sub

    Friend ReadOnly Property Succeeded As Boolean
    Friend ReadOnly Property Cancelled As Boolean
    Friend ReadOnly Property Resource As ResourceDescriptor
    Friend ReadOnly Property FailureMessage As String

    Friend Shared Function Ok(resource As ResourceDescriptor) As RemotePeerAttachResult
        Return New RemotePeerAttachResult(True, False, resource, String.Empty)
    End Function

    Friend Shared Function Canceled() As RemotePeerAttachResult
        Return New RemotePeerAttachResult(False, True, Nothing, String.Empty)
    End Function

    Friend Shared Function Failed(message As String) As RemotePeerAttachResult
        Return New RemotePeerAttachResult(False, False, Nothing, message)
    End Function

End Class

''' <summary>Host seam for the remote peer folder browser controller so tests run without UI or network (FMSWIN-1502).</summary>
Friend Interface IRemotePeerBrowseHost
    Function EnsureAttachedAsync(share As RemotePeerBrowserShare, ct As CancellationToken) As Task(Of RemotePeerAttachResult)
    Function OpenBrowseConnectionAsync(share As RemotePeerBrowserShare, resource As ResourceDescriptor, ct As CancellationToken) As Task(Of RemotePeerBrowseConnection)
    Function ReadLastPlace(entryId As String, deviceId As String) As ViewerPeerLocation
    Sub SaveLastPlace(entryId As String, deviceId As String, resourceId As String, remotePath As String, includeSubfolders As Boolean)
End Interface

''' <summary>Outcome of one Enter or Up step inside the browser (FMSWIN-1502).</summary>
Friend NotInheritable Class RemotePeerBrowserStepResult

    Private Sub New(succeeded As Boolean, cancelled As Boolean, isRefusal As Boolean, notice As String)
        Me.Succeeded = succeeded
        Me.Cancelled = cancelled
        Me.IsRefusal = isRefusal
        Me.Notice = If(notice, String.Empty)
    End Sub

    Friend ReadOnly Property Succeeded As Boolean
    Friend ReadOnly Property Cancelled As Boolean
    Friend ReadOnly Property IsRefusal As Boolean
    Friend ReadOnly Property Notice As String

    Friend Shared Function Ok() As RemotePeerBrowserStepResult
        Return New RemotePeerBrowserStepResult(True, False, False, String.Empty)
    End Function

    Friend Shared Function Canceled() As RemotePeerBrowserStepResult
        Return New RemotePeerBrowserStepResult(False, True, False, String.Empty)
    End Function

    Friend Shared Function Refused(notice As String) As RemotePeerBrowserStepResult
        Return New RemotePeerBrowserStepResult(False, False, True, notice)
    End Function

End Class

''' <summary>The folder and subfolder-scan preference selected when pressing Open (FMSWIN-1502).</summary>
Friend NotInheritable Class RemotePeerOpenTarget

    Friend Sub New(share As RemotePeerBrowserShare, resource As ResourceDescriptor,
                   startPath As String, includeSubfolders As Boolean)
        Me.Share = share
        Me.Resource = resource
        Me.StartPath = If(startPath, String.Empty)
        Me.IncludeSubfolders = includeSubfolders
    End Sub

    Friend ReadOnly Property Share As RemotePeerBrowserShare
    Friend ReadOnly Property Resource As ResourceDescriptor
    Friend ReadOnly Property StartPath As String
    Friend ReadOnly Property IncludeSubfolders As Boolean

End Class

''' <summary>Outcome of resolving the Open action of the remote peer folder browser (FMSWIN-1502).</summary>
Friend NotInheritable Class RemotePeerOpenResult

    Private Sub New(succeeded As Boolean, cancelled As Boolean, target As RemotePeerOpenTarget,
                    errorTitle As String, failureMessage As String)
        Me.Succeeded = succeeded
        Me.Cancelled = cancelled
        Me.Target = target
        Me.ErrorTitle = If(errorTitle, String.Empty)
        Me.FailureMessage = If(failureMessage, String.Empty)
    End Sub

    Friend ReadOnly Property Succeeded As Boolean
    Friend ReadOnly Property Cancelled As Boolean
    Friend ReadOnly Property Target As RemotePeerOpenTarget
    Friend ReadOnly Property ErrorTitle As String
    Friend ReadOnly Property FailureMessage As String

    Friend Shared Function Ok(target As RemotePeerOpenTarget) As RemotePeerOpenResult
        Return New RemotePeerOpenResult(True, False, target, String.Empty, String.Empty)
    End Function

    Friend Shared Function Canceled() As RemotePeerOpenResult
        Return New RemotePeerOpenResult(False, True, Nothing, String.Empty, String.Empty)
    End Function

    Friend Shared Function Failed(errorTitle As String, failureMessage As String) As RemotePeerOpenResult
        Return New RemotePeerOpenResult(False, False, Nothing, errorTitle, failureMessage)
    End Function

End Class

''' <summary>Tracks one cancellable remote-browser navigation step (FMSWIN-1537).</summary>
Friend NotInheritable Class RemotePeerBrowserStepScope
    Implements IDisposable

    Private ReadOnly _cts As CancellationTokenSource
    Private ReadOnly _onDispose As Action(Of Integer)
    Private _disposed As Integer

    Friend Sub New(stepId As Integer, cts As CancellationTokenSource, onDispose As Action(Of Integer))
        Me.StepId = stepId
        _cts = cts
        Me.Token = If(cts IsNot Nothing, cts.Token, CancellationToken.None)
        _onDispose = onDispose
    End Sub

    Friend ReadOnly Property StepId As Integer
    Friend ReadOnly Property Token As CancellationToken

    Public Sub Dispose() Implements IDisposable.Dispose
        If Interlocked.Exchange(_disposed, 1) <> 0 Then Return
        Try
            _onDispose?.Invoke(StepId)
        Finally
            _cts?.Dispose()
        End Try
    End Sub

End Class

''' <summary>
''' Stateful async controller for the remote peer folder browser dialog (FMSWIN-1502).
''' Manages share list vs subfolder navigation, breadcrumbs, Up, bounded Include subfolders,
''' novice refusal handling without losing the parent place, per-computer last-place restore/fallback,
''' and disposal of temporary browse connections.
''' </summary>
Friend NotInheritable Class RemotePeerBrowserController
    Implements IDisposable

    Private Const ShareKeyPrefix As String = "share:"
    Private Const DirKeyPrefix As String = "dir:"

    Private ReadOnly _shares As List(Of RemotePeerBrowserShare)
    Private ReadOnly _rootTitle As String
    Private ReadOnly _host As IRemotePeerBrowseHost
    Private ReadOnly _fileFilter As RemoteFolderFileFilter

    Private _connection As RemotePeerBrowseConnection
    Private _currentShare As RemotePeerBrowserShare
    Private _currentResource As ResourceDescriptor
    Private _currentPath As String = String.Empty
    Private _currentFolders As IReadOnlyList(Of ResourceEntry) = Array.Empty(Of ResourceEntry)()
    Private _currentFileCount As Integer
    Private _currentHiddenSummary As EmptyFolderHiddenSummary = EmptyFolderHiddenSummary.Empty
    Private _currentContentKind As RemoteFolderContentKind = RemoteFolderContentKind.Empty
    Private _includeSubfolders As Boolean
    Private _selectedItemKey As String = String.Empty
    Private _lastNotice As String = String.Empty
    Private _lastNoticeIsRefusal As Boolean
    Private _activeStepId As Integer
    Private _activeStepCts As CancellationTokenSource
    Private _isBusy As Boolean
    Private _isLoadingNoticeVisible As Boolean
    Private _loadingComputerName As String = String.Empty
    Private _disposed As Integer

    Friend Sub New(shares As IReadOnlyList(Of RemotePeerBrowserShare),
                   rootTitle As String,
                   host As IRemotePeerBrowseHost,
                   Optional fileFilter As RemoteFolderFileFilter = Nothing)
        If host Is Nothing Then Throw New ArgumentNullException(NameOf(host))
        _shares = If(shares, Array.Empty(Of RemotePeerBrowserShare)()).Where(Function(s) s IsNot Nothing).ToList()
        Dim cleanRootTitle As String = If(rootTitle, String.Empty)
        If _shares.Count > 0 AndAlso Not _shares(0).IsMultiComputer AndAlso cleanRootTitle.Length > 0 Then
            Dim normalizedTitle As String = MyDevicesListModel.ComputerName(cleanRootTitle)
            If normalizedTitle.Length > 0 Then cleanRootTitle = normalizedTitle
        End If
        _rootTitle = cleanRootTitle
        _host = host
        _fileFilter = fileFilter
        If _shares.Count > 0 Then
            _selectedItemKey = ShareItemKey(_shares(0))
        End If
    End Sub

    Friend ReadOnly Property IsInsideShare As Boolean
        Get
            Return _connection IsNot Nothing AndAlso _currentShare IsNot Nothing AndAlso _currentResource IsNot Nothing
        End Get
    End Property

    Friend ReadOnly Property CanGoUp As Boolean
        Get
            Return IsInsideShare
        End Get
    End Property

    Friend ReadOnly Property CurrentShare As RemotePeerBrowserShare
        Get
            Return _currentShare
        End Get
    End Property

    Friend ReadOnly Property CurrentPath As String
        Get
            Return _currentPath
        End Get
    End Property

    Friend ReadOnly Property CurrentFolders As IReadOnlyList(Of ResourceEntry)
        Get
            Return _currentFolders
        End Get
    End Property

    Friend ReadOnly Property CurrentFileCount As Integer
        Get
            Return _currentFileCount
        End Get
    End Property

    Friend ReadOnly Property CurrentHiddenSummary As EmptyFolderHiddenSummary
        Get
            Return _currentHiddenSummary
        End Get
    End Property

    Friend ReadOnly Property IsBusy As Boolean
        Get
            Return _isBusy
        End Get
    End Property

    Friend ReadOnly Property IsLoadingNoticeVisible As Boolean
        Get
            Return _isLoadingNoticeVisible
        End Get
    End Property

    Friend ReadOnly Property LoadingComputerName As String
        Get
            Return _loadingComputerName
        End Get
    End Property

    Friend Function BeginStep(targetComputer As String, outerToken As CancellationToken) As RemotePeerBrowserStepScope
        CancelActiveStep()
        _activeStepId += 1
        Dim stepId As Integer = _activeStepId
        Dim cts As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(outerToken)
        _activeStepCts = cts
        _isBusy = True
        _isLoadingNoticeVisible = False
        _loadingComputerName = If(targetComputer, String.Empty)
        Return New RemotePeerBrowserStepScope(stepId, cts, AddressOf EndStep)
    End Function

    Private Sub EndStep(stepId As Integer)
        If _activeStepId <> stepId Then Return
        _activeStepCts = Nothing
        _isBusy = False
        _isLoadingNoticeVisible = False
        _loadingComputerName = String.Empty
    End Sub

    Friend Function ShowLoadingIndicatorIfCurrent(stepId As Integer) As Boolean
        If Not _isBusy OrElse _activeStepId <> stepId OrElse _isLoadingNoticeVisible Then Return False
        _isLoadingNoticeVisible = True
        Return True
    End Function

    Friend Sub CancelActiveStep()
        Dim cts As CancellationTokenSource = _activeStepCts
        If cts Is Nothing Then Return
        Try
            cts.Cancel()
        Catch ex As ObjectDisposedException
        End Try
    End Sub

    Friend Function LoadingText() As String
        If Not _isLoadingNoticeVisible Then Return String.Empty
        Return RemoteFolderLoadingRules.ReadingText(_loadingComputerName)
    End Function

    Friend Function TargetComputerForItem(itemKey As String) As String
        If IsInsideShare AndAlso _currentShare IsNot Nothing Then Return _currentShare.ComputerName
        Dim share As RemotePeerBrowserShare = FindShareByItemKey(itemKey)
        If share IsNot Nothing Then Return share.ComputerName
        If _shares.Count > 0 Then
            Dim firstComputer As String = _shares(0).ComputerName
            If _shares.All(Function(s) String.Equals(s.ComputerName, firstComputer, StringComparison.Ordinal)) Then
                Return firstComputer
            End If
        End If
        Return String.Empty
    End Function

    Friend Function PendingOpenComputerName() As String
        If IsInsideShare AndAlso _currentShare IsNot Nothing Then Return _currentShare.ComputerName
        Dim share As RemotePeerBrowserShare = FindShareByItemKey(_selectedItemKey)
        If share IsNot Nothing Then Return share.ComputerName
        If _shares.Count > 0 Then Return _shares(0).ComputerName
        Return _rootTitle
    End Function

    Friend ReadOnly Property CurrentContentKind As RemoteFolderContentKind
        Get
            Return _currentContentKind
        End Get
    End Property

    Friend Property IncludeSubfolders As Boolean
        Get
            Return _includeSubfolders
        End Get
        Set(value As Boolean)
            _includeSubfolders = value
        End Set
    End Property

    Friend ReadOnly Property SelectedItemKey As String
        Get
            Return _selectedItemKey
        End Get
    End Property

    Friend ReadOnly Property LastNotice As String
        Get
            Return _lastNotice
        End Get
    End Property

    Friend ReadOnly Property LastNoticeIsRefusal As Boolean
        Get
            Return _lastNoticeIsRefusal
        End Get
    End Property

    Friend Sub SelectItem(itemKey As String)
        If Not String.IsNullOrEmpty(itemKey) Then
            _selectedItemKey = itemKey
        End If
    End Sub

    Friend Shared Function ShareItemKey(share As RemotePeerBrowserShare) As String
        If share Is Nothing Then Return String.Empty
        Return ShareKeyPrefix & share.Key
    End Function

    Friend Shared Function DirItemKey(fullPath As String) As String
        Return DirKeyPrefix & If(fullPath, String.Empty)
    End Function

    Friend Function BreadcrumbText() As String
        If Not IsInsideShare Then
            If _shares.Count > 0 AndAlso Not _shares(0).IsMultiComputer Then
                Return Localization.LtrValue(_rootTitle)
            End If
            Return _rootTitle
        End If
        Dim formatted As String = RemotePeerBrowserModel.FormatBreadcrumb(
            _currentShare.ComputerName, _currentShare.Row.Name,
            _connection.Kind, _connection.RootPath, _currentPath)
        Return Localization.LtrValue(formatted)
    End Function

    Friend Function SummaryText() As String
        If _isLoadingNoticeVisible Then
            Return LoadingText()
        End If
        If _lastNoticeIsRefusal AndAlso _lastNotice.Length > 0 Then
            Return _lastNotice
        End If
        If Not IsInsideShare Then
            Return Localization.T("Дважды щёлкните папку, чтобы увидеть подпапки, или нажмите «Открыть».")
        End If
        Select Case _currentContentKind
            Case RemoteFolderContentKind.FoldersOnly
                Return RemoteFolderFileFilter.AppendSkippedNotes(
                    Localization.TF("В этой папке нет файлов, но есть подпапки: {0}. Выберите папку выше.", _currentFolders.Count),
                    _currentHiddenSummary)
            Case RemoteFolderContentKind.Mixed
                Dim baseText As String = If(_currentFolders.Count > 0,
                    Localization.TF("Файлов: {0}, подпапок: {1}. Нажмите «Открыть», чтобы открыть эту папку.", _currentFileCount, _currentFolders.Count),
                    Localization.TF("Файлов: {0}. Нажмите «Открыть», чтобы открыть эту папку.", _currentFileCount))
                Return RemoteFolderFileFilter.AppendSkippedNotes(baseText, _currentHiddenSummary)
            Case RemoteFolderContentKind.Refused
                Return If(String.IsNullOrEmpty(_lastNotice), Localization.T("В этой папке нет файлов и подпапок."), _lastNotice)
            Case Else
                If _currentHiddenSummary.HasHiddenDocuments OrElse _currentHiddenSummary.HasUnsupportedFiles Then
                    Return RemoteFolderFileFilter.AppendSkippedNotes(Localization.T("Нет файлов для показа"), _currentHiddenSummary)
                End If
                Return Localization.T("В этой папке нет файлов и подпапок.")
        End Select
    End Function

    Friend Function EmptyListText() As String
        If Not IsInsideShare Then
            Return ExchangeResourceText.NoFolders()
        End If
        If _currentContentKind = RemoteFolderContentKind.Mixed Then
            Return RemoteFolderFileFilter.AppendSkippedNotes(
                Localization.TF("Файлов: {0}. Подпапок нет - нажмите «Открыть», чтобы просмотреть файлы.", _currentFileCount),
                _currentHiddenSummary)
        End If
        If _currentHiddenSummary.HasHiddenDocuments OrElse _currentHiddenSummary.HasUnsupportedFiles Then
            Return RemoteFolderFileFilter.AppendSkippedNotes(Localization.T("Нет файлов для показа"), _currentHiddenSummary)
        End If
        Return Localization.T("В этой папке нет файлов и подпапок.")
    End Function

    Friend Function CurrentItems() As IReadOnlyList(Of RemotePeerBrowserItem)
        If Not IsInsideShare Then
            Dim shareItems As New List(Of RemotePeerBrowserItem)(_shares.Count)
            For Each s As RemotePeerBrowserShare In _shares
                Dim details As String
                If s.IsMultiComputer Then
                    If s.Row.IsProtected Then
                        details = Localization.TF("{0} - защищено PIN-кодом", s.ComputerName)
                    Else
                        details = s.ComputerName
                    End If
                Else
                    details = If(s.Row.IsProtected, Localization.T("защищено PIN-кодом"), String.Empty)
                End If
                Dim glyph As String = If(s.Row.IsProtected, "status.locked", "content.folder")
                shareItems.Add(New RemotePeerBrowserItem(ShareItemKey(s), s.Row.Name, details, glyph, True, s.Row.IsProtected, String.Empty, s))
            Next
            Return shareItems
        End If

        Dim dirItems As New List(Of RemotePeerBrowserItem)(_currentFolders.Count)
        For Each entry As ResourceEntry In _currentFolders
            dirItems.Add(New RemotePeerBrowserItem(DirItemKey(entry.FullPath), entry.Name, FormatFolderDetails(entry.LastWriteUtc), "content.folder", False, False, entry.FullPath, _currentShare))
        Next
        Return dirItems
    End Function

    ''' <summary>FMSWIN-1596: shows the folder's short modified date instead of repeating "Folder" in every row.</summary>
    Friend Shared Function FormatFolderDetails(lastWriteUtc As Date) As String
        If lastWriteUtc = Date.MinValue OrElse lastWriteUtc.Year <= 1900 Then Return String.Empty
        Dim utc As Date = If(lastWriteUtc.Kind = DateTimeKind.Utc, lastWriteUtc, Date.SpecifyKind(lastWriteUtc, DateTimeKind.Utc))
        Return utc.ToLocalTime().ToString("d", CultureInfo.CurrentCulture)
    End Function

    Friend Async Function InitializeAsync(ct As CancellationToken) As Task
        If _shares.Count = 0 Then Return
        Dim first As RemotePeerBrowserShare = _shares(0)
        Dim singleComputer As Boolean = _shares.All(Function(s) String.Equals(s.EntryId, first.EntryId, StringComparison.OrdinalIgnoreCase) AndAlso
                                                                String.Equals(s.DeviceId, first.DeviceId, StringComparison.OrdinalIgnoreCase))
        If Not singleComputer Then Return
        If String.IsNullOrWhiteSpace(first.EntryId) OrElse String.IsNullOrWhiteSpace(first.DeviceId) Then Return

        Dim saved As ViewerPeerLocation = Nothing
        Try
            saved = _host.ReadLastPlace(first.EntryId, first.DeviceId)
        Catch
            saved = Nothing
        End Try
        If saved Is Nothing OrElse String.IsNullOrWhiteSpace(saved.ResourceId) Then Return

        Dim share As RemotePeerBrowserShare = _shares.FirstOrDefault(
            Function(s) String.Equals(s.Row.ResourceId, saved.ResourceId, StringComparison.Ordinal))
        If share Is Nothing Then Return
        ' Do not pop up an unasked PIN prompt on dialog open for an unattached PIN-protected share.
        If share.Row.IsProtected AndAlso Not share.Row.IsAttached Then Return

        Dim conn As RemotePeerBrowseConnection = Nothing
        Try
            Dim attach As RemotePeerAttachResult = Await _host.EnsureAttachedAsync(share, ct)
            If attach Is Nothing OrElse Not attach.Succeeded OrElse attach.Resource Is Nothing Then Return

            conn = Await _host.OpenBrowseConnectionAsync(share, attach.Resource, ct)
            If conn Is Nothing OrElse Not conn.Succeeded Then
                conn?.Dispose()
                Return
            End If

            Dim targetPath As String = If(String.IsNullOrWhiteSpace(saved.RemotePath),
                                          conn.RootPath,
                                          RemotePeerBrowserModel.NormalizePath(conn.Kind, saved.RemotePath))
            If String.IsNullOrEmpty(targetPath) OrElse Not RemotePeerBrowserModel.Contains(conn.Kind, conn.RootPath, targetPath) Then
                conn.Dispose()
                Return
            End If

            Dim listing As DirectoryListing = Await Task.Run(Function() conn.ListDirectory(targetPath, ct), ct)
            If listing Is Nothing OrElse listing.Outcome <> DirectoryOutcome.Listed Then
                conn.Dispose()
                Return
            End If

            DisposeConnection()
            _currentShare = share
            _currentResource = attach.Resource
            _connection = conn
            conn = Nothing
            ApplyListing(targetPath, listing)
            _includeSubfolders = saved.IncludeSubfolders
            _selectedItemKey = String.Empty
            ClearNotice()
        Catch ex As OperationCanceledException
            conn?.Dispose()
            Throw
        Catch
            conn?.Dispose()
            ResetToShareList()
        End Try
    End Function

    Friend Async Function EnterItemAsync(itemKey As String, ct As CancellationToken) As Task(Of RemotePeerBrowserStepResult)
        If String.IsNullOrEmpty(itemKey) Then Return RemotePeerBrowserStepResult.Ok()
        _selectedItemKey = itemKey

        If Not IsInsideShare Then
            Dim share As RemotePeerBrowserShare = FindShareByItemKey(itemKey)
            If share Is Nothing Then Return RemotePeerBrowserStepResult.Ok()

            Dim attach As RemotePeerAttachResult = Await _host.EnsureAttachedAsync(share, ct)
            If attach Is Nothing OrElse attach.Cancelled Then
                Return RemotePeerBrowserStepResult.Canceled()
            End If
            If Not attach.Succeeded OrElse attach.Resource Is Nothing Then
                Return SetRefusal(If(String.IsNullOrEmpty(attach.FailureMessage),
                                     Localization.TF("Не удалось открыть папку «{0}»: нет доступа.", Localization.LtrValue(share.Row.Name)),
                                     attach.FailureMessage))
            End If

            Dim conn As RemotePeerBrowseConnection = Await _host.OpenBrowseConnectionAsync(share, attach.Resource, ct)
            If conn Is Nothing OrElse Not conn.Succeeded Then
                Dim msg As String = If(conn IsNot Nothing AndAlso conn.FailureMessage.Length > 0,
                                       conn.FailureMessage,
                                       Localization.TF("Не удалось открыть папку «{0}»: нет доступа.", Localization.LtrValue(share.Row.Name)))
                conn?.Dispose()
                Return SetRefusal(msg)
            End If

            Dim rootPath As String = conn.RootPath
            Dim listing As DirectoryListing = Await Task.Run(Function() conn.ListDirectory(rootPath, ct), ct)
            If listing Is Nothing OrElse listing.Outcome = DirectoryOutcome.Cancelled Then
                conn.Dispose()
                Return RemotePeerBrowserStepResult.Canceled()
            End If
            If listing.Outcome <> DirectoryOutcome.Listed Then
                conn.Dispose()
                Return SetRefusal(DescribeDirectoryFailure(share.Row.Name, listing))
            End If

            DisposeConnection()
            _currentShare = share
            _currentResource = attach.Resource
            _connection = conn
            ApplyListing(rootPath, listing)
            _selectedItemKey = String.Empty
            ClearNotice()
            Return RemotePeerBrowserStepResult.Ok()
        End If

        Dim targetEntry As ResourceEntry = _currentFolders.FirstOrDefault(
            Function(f) String.Equals(DirItemKey(f.FullPath), itemKey, StringComparison.Ordinal))
        If targetEntry Is Nothing Then Return RemotePeerBrowserStepResult.Ok()

        Dim normalizedTarget As String = RemotePeerBrowserModel.NormalizePath(_connection.Kind, targetEntry.FullPath)
        If String.IsNullOrEmpty(normalizedTarget) OrElse Not RemotePeerBrowserModel.Contains(_connection.Kind, _connection.RootPath, normalizedTarget) Then
            Return SetRefusal(Localization.TF("Не удалось открыть папку «{0}»: нет доступа.", Localization.LtrValue(targetEntry.Name)))
        End If

        Dim activeConn As RemotePeerBrowseConnection = _connection
        Dim subListing As DirectoryListing = Await Task.Run(Function() activeConn.ListDirectory(normalizedTarget, ct), ct)
        If subListing Is Nothing OrElse subListing.Outcome = DirectoryOutcome.Cancelled Then
            Return RemotePeerBrowserStepResult.Canceled()
        End If
        If subListing.Outcome <> DirectoryOutcome.Listed Then
            ' Keep the current parent place untouched on refusal, missing, or transport failure.
            Return SetRefusal(DescribeDirectoryFailure(targetEntry.Name, subListing))
        End If

        ApplyListing(normalizedTarget, subListing)
        _selectedItemKey = String.Empty
        ClearNotice()
        Return RemotePeerBrowserStepResult.Ok()
    End Function

    Friend Async Function GoUpAsync(ct As CancellationToken) As Task(Of RemotePeerBrowserStepResult)
        If Not IsInsideShare Then Return RemotePeerBrowserStepResult.Ok()

        Dim parentPath As String = RemotePeerBrowserModel.ParentPath(_connection.Kind, _connection.RootPath, _currentPath)
        If String.IsNullOrEmpty(parentPath) Then
            Dim priorShareKey As String = ShareItemKey(_currentShare)
            ResetToShareList()
            _selectedItemKey = priorShareKey
            Return RemotePeerBrowserStepResult.Ok()
        End If

        Dim activeConn As RemotePeerBrowseConnection = _connection
        Dim listing As DirectoryListing = Await Task.Run(Function() activeConn.ListDirectory(parentPath, ct), ct)
        If listing Is Nothing OrElse listing.Outcome = DirectoryOutcome.Cancelled Then
            Return RemotePeerBrowserStepResult.Canceled()
        End If
        If listing.Outcome <> DirectoryOutcome.Listed Then
            Return SetRefusal(DescribeDirectoryFailure(parentPath, listing))
        End If

        ApplyListing(parentPath, listing)
        _selectedItemKey = String.Empty
        ClearNotice()
        Return RemotePeerBrowserStepResult.Ok()
    End Function

    Friend Async Function ResolveOpenTargetAsync(ct As CancellationToken) As Task(Of RemotePeerOpenResult)
        If IsInsideShare Then
            Dim startPath As String = _currentPath
            Dim persisted As String = If(String.IsNullOrEmpty(startPath),
                                         RemotePeerBrowserModel.EffectiveRoot(_currentResource.Kind, _currentResource.RootPath),
                                         startPath)
            SaveLastPlaceSafe(_currentShare, persisted, _includeSubfolders)
            Return RemotePeerOpenResult.Ok(New RemotePeerOpenTarget(_currentShare, _currentResource, startPath, _includeSubfolders))
        End If

        Dim share As RemotePeerBrowserShare = FindShareByItemKey(_selectedItemKey)
        If share Is Nothing AndAlso _shares.Count > 0 Then
            share = _shares(0)
        End If
        If share Is Nothing Then
            Return RemotePeerOpenResult.Failed(_rootTitle, ExchangeResourceText.NoFolders())
        End If

        Dim attach As RemotePeerAttachResult = Await _host.EnsureAttachedAsync(share, ct)
        If attach Is Nothing OrElse attach.Cancelled Then
            Return RemotePeerOpenResult.Canceled()
        End If
        If Not attach.Succeeded OrElse attach.Resource Is Nothing Then
            Return RemotePeerOpenResult.Failed(
                share.ComputerName,
                If(String.IsNullOrEmpty(attach.FailureMessage),
                   Localization.TF("Не удалось открыть папку «{0}»: нет доступа.", Localization.LtrValue(share.Row.Name)),
                   attach.FailureMessage))
        End If

        Dim rootPersisted As String = RemotePeerBrowserModel.EffectiveRoot(attach.Resource.Kind, attach.Resource.RootPath)
        SaveLastPlaceSafe(share, If(rootPersisted, String.Empty), _includeSubfolders)
        Return RemotePeerOpenResult.Ok(New RemotePeerOpenTarget(share, attach.Resource, String.Empty, _includeSubfolders))
    End Function

    Friend Shared Function DescribeDirectoryFailure(folderName As String, listing As DirectoryListing) As String
        Dim displayName As String = Localization.LtrValue(If(folderName, String.Empty))
        If listing Is Nothing Then
            Return Localization.TF("Не удалось открыть папку «{0}»: нет доступа.", displayName)
        End If
        Select Case listing.Outcome
            Case DirectoryOutcome.Missing
                Return Localization.TF("Папка «{0}» не найдена.", displayName)
            Case DirectoryOutcome.NotADirectory
                Return Localization.TF("Элемент «{0}» не является папкой.", displayName)
            Case DirectoryOutcome.Denied
                If listing.Failure IsNot Nothing Then
                    Return Localization.TF("Нет доступа к папке «{0}»: {1}", displayName, ResourceMessages.ForFailure(listing.Failure))
                End If
                Return Localization.TF("Не удалось открыть папку «{0}»: нет доступа.", displayName)
            Case Else
                If listing.Failure IsNot Nothing Then
                    Return Localization.TF("Нет доступа к папке «{0}»: {1}", displayName, ResourceMessages.ForFailure(listing.Failure))
                End If
                Return Localization.TF("Не удалось открыть папку «{0}»: нет доступа.", displayName)
        End Select
    End Function

    Private Sub ApplyListing(directoryPath As String, listing As DirectoryListing)
        _currentPath = directoryPath
        _currentFolders = RemotePeerBrowserModel.SelectChildFolders(listing.Entries)
        Dim fileCount As Integer = 0
        Dim hiddenSummary As EmptyFolderHiddenSummary = EmptyFolderHiddenSummary.Empty
        If _fileFilter IsNot Nothing Then
            _fileFilter.ClassifyEntries(listing.Entries, fileCount, hiddenSummary)
        ElseIf listing.Entries IsNot Nothing Then
            For Each entry As ResourceEntry In listing.Entries
                If entry IsNot Nothing AndAlso Not entry.IsDirectory AndAlso Not MediaBrowsing.IsJunk(entry.Name) Then
                    fileCount += 1
                End If
            Next
        End If
        _currentFileCount = fileCount
        _currentHiddenSummary = hiddenSummary
        _currentContentKind = RemotePeerBrowserModel.Classify(fileCount, _currentFolders.Count, refused:=False)
    End Sub

    Private Function FindShareByItemKey(itemKey As String) As RemotePeerBrowserShare
        If String.IsNullOrEmpty(itemKey) Then Return Nothing
        Return _shares.FirstOrDefault(Function(s) String.Equals(ShareItemKey(s), itemKey, StringComparison.Ordinal))
    End Function

    Private Function SetRefusal(notice As String) As RemotePeerBrowserStepResult
        _lastNotice = If(notice, String.Empty)
        _lastNoticeIsRefusal = True
        Return RemotePeerBrowserStepResult.Refused(_lastNotice)
    End Function

    Private Sub ClearNotice()
        _lastNotice = String.Empty
        _lastNoticeIsRefusal = False
    End Sub

    Private Sub ResetToShareList()
        DisposeConnection()
        _currentShare = Nothing
        _currentResource = Nothing
        _currentPath = String.Empty
        _currentFolders = Array.Empty(Of ResourceEntry)()
        _currentFileCount = 0
        _currentHiddenSummary = EmptyFolderHiddenSummary.Empty
        _currentContentKind = RemoteFolderContentKind.Empty
        ClearNotice()
        If _shares.Count > 0 AndAlso String.IsNullOrEmpty(_selectedItemKey) Then
            _selectedItemKey = ShareItemKey(_shares(0))
        End If
    End Sub

    Private Sub SaveLastPlaceSafe(share As RemotePeerBrowserShare, remotePath As String, includeSubfolders As Boolean)
        If share Is Nothing Then Return
        If String.IsNullOrWhiteSpace(share.EntryId) OrElse String.IsNullOrWhiteSpace(share.DeviceId) Then Return
        Try
            _host.SaveLastPlace(share.EntryId, share.DeviceId, share.Row.ResourceId, remotePath, includeSubfolders)
        Catch
        End Try
    End Sub

    Private Sub DisposeConnection()
        Dim conn As RemotePeerBrowseConnection = _connection
        _connection = Nothing
        If conn IsNot Nothing Then
            conn.Dispose()
        End If
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        If Interlocked.Exchange(_disposed, 1) <> 0 Then Return
        CancelActiveStep()
        DisposeConnection()
    End Sub

End Class
#End If
