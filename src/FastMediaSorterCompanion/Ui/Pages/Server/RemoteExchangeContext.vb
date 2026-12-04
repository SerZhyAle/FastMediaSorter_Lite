Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>State and cached remote views for the kit page `remote-exchange` (structure/sm-server.md 8).
''' FMSWIN-0393 stage 15-H / FMSWIN-0474.
''' Keeps zero references to local server drivers (ExchangeProcess / ExchangeAdmin.*) and holds no field or
''' property of type ExchangeAdminTarget (RemoteAdminSeparationTests: only RemoteAdminState holds the target).</summary>
Friend NotInheritable Class RemoteExchangeContext
    Private Shared ReadOnly s_shared As New Lazy(Of RemoteExchangeContext)(AddressOf CreateLive, LazyThreadSafetyMode.ExecutionAndPublication)

    Private ReadOnly _gate As New Object()
    Private ReadOnly _subscribers As New List(Of Action)()
    Private ReadOnly _controller As RemoteAdminController
    Private ReadOnly _confirm As RemoteAdminConfirm
    Private ReadOnly _isFixture As Boolean
    Private ReadOnly _notes As New Dictionary(Of String, ServerActionResult)(StringComparer.Ordinal)
    Private ReadOnly _grantsByLogin As New Dictionary(Of String, IReadOnlyList(Of RemoteAdminGrantRow))(StringComparer.Ordinal)

    Private _shownGeneration As Long = Long.MinValue
    Private _statusView As RemoteAdminStatusView
    Private _accounts As IReadOnlyList(Of RemoteAdminAccountRow)
    Private _devicesLogin As String = ""
    Private _devices As IReadOnlyList(Of RemoteAdminDeviceRow)
    Private _invitations As IReadOnlyList(Of RemoteAdminInvitationRow)
    Private _sharedStatus As RemoteAdminSharedStatus
    Private _policyView As RemoteAdminPolicyView
    Private _eventsHooked As Boolean

    ' Fixture-only overrides so probe/capture scenes can show every remote phase without touching the network.
    Friend Property FixturePhaseOverride As RemoteAdminPhase?
    Friend Property FixtureTargetName As String = ""
    Friend Property FixtureTargetAddress As String = ""
    Friend Property FixtureReasonLine As String = ""
    Friend Property FixtureTrustFingerprint As String = ""
    Friend Property FixtureStoppedByCert As Boolean
    Friend Property FixtureAnyConfirmSkipped As Boolean?
    Friend Property FixtureGroupsInitiallyOpen As Boolean

    Friend Sub New(controller As RemoteAdminController, confirm As RemoteAdminConfirm, Optional isFixture As Boolean = False)
        If controller Is Nothing Then Throw New ArgumentNullException(NameOf(controller))
        If confirm Is Nothing Then Throw New ArgumentNullException(NameOf(confirm))
        _controller = controller
        _confirm = confirm
        _isFixture = isFixture
        _shownGeneration = controller.State.Generation
    End Sub

    Private Shared Function CreateLive() As RemoteExchangeContext
        Return New RemoteExchangeContext(RemoteAdminController.CreateDefault(), RemoteAdminConfirm.CreateDefault(), isFixture:=False)
    End Function

    Friend Shared ReadOnly Property [Shared] As RemoteExchangeContext
        Get
            Return s_shared.Value
        End Get
    End Property

    ''' <summary>Disposes the live controller on application exit so its `bye` enters RemoteAdminController.WaitForEndings.</summary>
    Friend Shared Sub DisposeSharedForExit()
        If Not s_shared.IsValueCreated Then Return
        Try
            s_shared.Value._controller.Dispose()
        Catch
        End Try
    End Sub

    Friend ReadOnly Property Controller As RemoteAdminController
        Get
            Return _controller
        End Get
    End Property

    Friend ReadOnly Property Confirm As RemoteAdminConfirm
        Get
            Return _confirm
        End Get
    End Property

    Friend ReadOnly Property IsFixture As Boolean
        Get
            Return _isFixture
        End Get
    End Property

    Friend ReadOnly Property Phase As RemoteAdminPhase
        Get
            If FixturePhaseOverride.HasValue Then Return FixturePhaseOverride.Value
            Return _controller.State.Phase
        End Get
    End Property

    Friend ReadOnly Property CardsLive As Boolean
        Get
            Return Phase = RemoteAdminPhase.SignedIn
        End Get
    End Property

    Friend ReadOnly Property TargetName As String
        Get
            If _controller.State.Target IsNot Nothing Then Return _controller.State.TargetName
            Return FixtureTargetName
        End Get
    End Property

    Friend ReadOnly Property TargetAddress As String
        Get
            If _controller.State.Target IsNot Nothing Then Return _controller.State.TargetAddress
            Return FixtureTargetAddress
        End Get
    End Property

    Friend ReadOnly Property ReasonLine As String
        Get
            If _controller.State.ReasonLine.Length > 0 Then Return _controller.State.ReasonLine
            Return FixtureReasonLine
        End Get
    End Property

    Friend ReadOnly Property ShowsTrustPanel As Boolean
        Get
            Return Phase = RemoteAdminPhase.AskingTrust AndAlso TrustFingerprint.Length > 0
        End Get
    End Property

    Friend ReadOnly Property TrustFingerprint As String
        Get
            If _controller.AskedTrust IsNot Nothing Then Return _controller.AskedTrust.Fingerprint
            If _controller.StoppedByCertificate IsNot Nothing Then Return _controller.StoppedByCertificate.PresentedFingerprint
            Return FixtureTrustFingerprint
        End Get
    End Property

    Friend ReadOnly Property StoppedByCert As Boolean
        Get
            Return _controller.StoppedByCertificate IsNot Nothing OrElse FixtureStoppedByCert
        End Get
    End Property

    Friend ReadOnly Property ShowsRetry As Boolean
        Get
            If StoppedByCert Then Return False
            Return Phase = RemoteAdminPhase.Disabled OrElse (Phase = RemoteAdminPhase.SignedOut AndAlso ReasonLine.Length > 0)
        End Get
    End Property

    Friend ReadOnly Property CanChooseTarget As Boolean
        Get
            Return Phase = RemoteAdminPhase.NoTarget OrElse Phase = RemoteAdminPhase.SignedOut OrElse Phase = RemoteAdminPhase.Disabled
        End Get
    End Property

    Friend ReadOnly Property CanEditTarget As Boolean
        Get
            Return Not String.IsNullOrEmpty(SelectedTargetIdOrNothing()) AndAlso Phase = RemoteAdminPhase.SignedOut
        End Get
    End Property

    Friend ReadOnly Property CanSignIn As Boolean
        Get
            If _isFixture AndAlso FixturePhaseOverride.HasValue Then
                Return Not String.IsNullOrEmpty(SelectedTargetIdOrNothing()) AndAlso
                       (Phase = RemoteAdminPhase.SignedOut OrElse Phase = RemoteAdminPhase.Disabled)
            End If
            Return _controller.State.CanSignIn AndAlso Not _controller.SignInHeld
        End Get
    End Property

    Friend ReadOnly Property CanCancelSignIn As Boolean
        Get
            Return Phase = RemoteAdminPhase.CheckingServer OrElse Phase = RemoteAdminPhase.SigningIn
        End Get
    End Property

    Friend ReadOnly Property CanSignOut As Boolean
        Get
            Return Phase = RemoteAdminPhase.SignedIn
        End Get
    End Property

    Friend Function AnyConfirmSkipped() As Boolean
        If FixtureAnyConfirmSkipped.HasValue Then Return FixtureAnyConfirmSkipped.Value
        Try
            Return _confirm.AnySkipped()
        Catch
            Return False
        End Try
    End Function

    Friend Sub ResetAllConfirmations()
        If _isFixture Then
            FixtureAnyConfirmSkipped = False
        Else
            _confirm.ResetAll()
        End If
        NotifyChanged()
    End Sub

    Friend Function TargetChoices() As ChoiceItem()
        Dim list As List(Of ExchangeAdminTarget) = _controller.Targets.LoadByRecentUse()
        Dim items As New List(Of ChoiceItem)(list.Count)
        For Each t As ExchangeAdminTarget In list
            items.Add(New ChoiceItem(t.Id, Localization.TF("{0} ({1})", t.Name, Localization.LtrValue(t.Address))))
        Next
        Return items.ToArray()
    End Function

    ''' <summary>Returns the selected target id if present in the target store, or Nothing (satisfies M08).</summary>
    Friend Function SelectedTargetIdOrNothing() As String
        Dim curId As String = If(_controller.State.Target IsNot Nothing, _controller.State.Target.Id, Nothing)
        If String.IsNullOrEmpty(curId) Then Return Nothing
        Dim found As ExchangeAdminTarget = _controller.Targets.Find(curId)
        Return If(found IsNot Nothing, found.Id, Nothing)
    End Function

    ''' <summary>Synchronously switches the target on the controller (Read() sees the new id immediately for M17).</summary>
    Friend Sub SelectTargetById(targetId As String)
        Dim chosen As ExchangeAdminTarget = If(String.IsNullOrEmpty(targetId), Nothing, _controller.Targets.Find(targetId))
        Dim t As Task = _controller.ChooseTargetAsync(chosen)
        SyncGeneration()
        NotifyChanged()
    End Sub

    Friend Async Function ReloadTargetAsync() As Task
        Await _controller.ReloadTargetAsync()
        SyncGeneration()
        NotifyChanged()
    End Function

    Friend Function BannerAndHintText() As String
        Dim line As String
        If String.IsNullOrEmpty(TargetName) OrElse Phase = RemoteAdminPhase.NoTarget Then
            line = RemoteAdminBanner.StateWords(RemoteAdminPhase.NoTarget)
        Else
            line = Localization.TF("Сервер «{0}» ({1}): {2}", TargetName, Localization.LtrValue(TargetAddress), RemoteAdminBanner.StateWords(Phase))
        End If
        If ReasonLine.Length > 0 Then
            Return line & Environment.NewLine & ReasonLine
        End If
        If Phase = RemoteAdminPhase.SignedOut Then
            Return line & Environment.NewLine & Localization.T("Введите пароль администратора, чтобы войти.")
        End If
        Return line
    End Function

    Friend Function TrustNoteText() As String
        If String.IsNullOrEmpty(TargetName) Then Return ""
        Return Localization.TF("Сертификат сервера «{0}» ({1}) выдан не доверенным центром сертификации. Доверять этому сертификату?",
                               TargetName, Localization.LtrValue(TargetAddress))
    End Function

    Friend Function NamedMessage(sentence As String) As String
        Return Localization.TF("Сервер «{0}» ({1}): {2}", TargetName, Localization.LtrValue(TargetAddress), sentence)
    End Function

    Friend Function ServerLine() As String
        Return Localization.TF("Сервер «{0}» ({1})", TargetName, Localization.LtrValue(TargetAddress))
    End Function

    ' ---- Subscriptions (SystemEvents attach/detach per 15-A3b / 15-H) --------------------------

    Friend Function Subscribe(onChange As Action) As IDisposable
        If onChange Is Nothing Then Return NoOpDisposable.Instance
        Dim needHook As Boolean = False
        SyncLock _gate
            _subscribers.Add(onChange)
            If Not _eventsHooked Then
                _eventsHooked = True
                needHook = True
            End If
        End SyncLock
        If needHook Then
            AddHandler _controller.StateChanged, AddressOf OnControllerStateChanged
            If Not _isFixture Then _controller.AttachSystemEvents()
        End If
        Return New UnsubscribeToken(Me, onChange)
    End Function

    Private Sub RemoveSubscriber(onChange As Action)
        Dim needUnhook As Boolean = False
        SyncLock _gate
            _subscribers.Remove(onChange)
            If _subscribers.Count = 0 AndAlso _eventsHooked Then
                _eventsHooked = False
                needUnhook = True
            End If
        End SyncLock
        If needUnhook Then
            RemoveHandler _controller.StateChanged, AddressOf OnControllerStateChanged
            If Not _isFixture Then _controller.DetachSystemEvents()
        End If
    End Sub

    Private Sub OnControllerStateChanged(sender As Object, e As EventArgs)
        SyncGeneration()
        NotifyChanged()
    End Sub

    Friend Sub NotifyChanged()
        Dim copy As Action()
        SyncLock _gate
            copy = _subscribers.ToArray()
        End SyncLock
        For Each a As Action In copy
            Try
                a.Invoke()
            Catch
            End Try
        Next
    End Sub

    Friend Sub SyncGeneration()
        Dim gen As Long = _controller.State.Generation
        If gen <> _shownGeneration Then
            _shownGeneration = gen
            ClearAllViews()
        ElseIf Phase = RemoteAdminPhase.NoTarget OrElse Phase = RemoteAdminPhase.Disabled Then
            ClearAllViews()
        End If
    End Sub

    Friend Sub ClearAllViews()
        _statusView = Nothing
        _accounts = Nothing
        _grantsByLogin.Clear()
        _devicesLogin = ""
        _devices = Nothing
        _invitations = Nothing
        _sharedStatus = Nothing
        _policyView = Nothing
        SyncLock _gate
            _notes.Clear()
        End SyncLock
    End Sub

    ' ---- Notes per group -----------------------------------------------------------------------

    Friend Function GroupNote(groupId As String) As ServerActionResult
        SyncLock _gate
            Dim r As ServerActionResult = Nothing
            If groupId IsNot Nothing AndAlso _notes.TryGetValue(groupId, r) AndAlso r IsNot Nothing Then Return r
            Return New ServerActionResult("", True)
        End SyncLock
    End Function

    Friend Sub SetGroupNote(groupId As String, text As String, ok As Boolean)
        If String.IsNullOrEmpty(groupId) Then Return
        SyncLock _gate
            _notes(groupId) = New ServerActionResult(If(text, ""), ok)
        End SyncLock
        NotifyChanged()
    End Sub

    ' ---- Seed helpers for fixtures / tests -----------------------------------------------------

    Friend Sub SeedStatus(view As RemoteAdminStatusView)
        _statusView = view
    End Sub

    Friend Sub SeedAccounts(rows As IReadOnlyList(Of RemoteAdminAccountRow),
                            Optional grants As IDictionary(Of String, IReadOnlyList(Of RemoteAdminGrantRow)) = Nothing)
        _accounts = rows
        _grantsByLogin.Clear()
        If grants IsNot Nothing Then
            For Each kvp In grants
                _grantsByLogin(kvp.Key) = kvp.Value
            Next
        End If
        If rows IsNot Nothing AndAlso rows.Count > 0 AndAlso String.IsNullOrEmpty(_devicesLogin) Then
            _devicesLogin = rows(0).Login
        End If
    End Sub

    Friend Sub SeedDevices(login As String, rows As IReadOnlyList(Of RemoteAdminDeviceRow))
        _devicesLogin = If(login, "")
        _devices = rows
    End Sub

    Friend Sub SeedInvitations(rows As IReadOnlyList(Of RemoteAdminInvitationRow))
        _invitations = rows
    End Sub

    Friend Sub SeedShared(status As RemoteAdminSharedStatus)
        _sharedStatus = status
    End Sub

    Friend Sub SeedPolicy(view As RemoteAdminPolicyView)
        _policyView = view
    End Sub

    ' ---- Cached readers and remote loaders -----------------------------------------------------

    Friend ReadOnly Property HasStatusRows As Boolean
        Get
            Return _statusView IsNot Nothing
        End Get
    End Property

    Friend Function StatusRows() As IReadOnlyList(Of KeyValuePair(Of String, String))
        If _statusView Is Nothing Then Return Array.Empty(Of KeyValuePair(Of String, String))()
        Dim v As RemoteAdminStatusView = _statusView
        Dim rows As New List(Of KeyValuePair(Of String, String))()
        If v.Accounts.HasValue Then
            Dim txt As String = If(v.MaxAccounts.HasValue,
                                   Localization.TF("{0} из {1}", Num(v.Accounts.Value), Num(v.MaxAccounts.Value)),
                                   Num(v.Accounts.Value))
            rows.Add(New KeyValuePair(Of String, String)(Localization.T("Учётные записи"), txt))
        End If
        If v.Devices.HasValue Then rows.Add(New KeyValuePair(Of String, String)(Localization.T("Устройства"), Num(v.Devices.Value)))
        If v.Online.HasValue Then rows.Add(New KeyValuePair(Of String, String)(Localization.T("Из них в сети"), Num(v.Online.Value)))
        If v.Resources.HasValue Then rows.Add(New KeyValuePair(Of String, String)(Localization.T("Опубликованные ресурсы"), Num(v.Resources.Value)))
        If v.Broadcasts.HasValue Then rows.Add(New KeyValuePair(Of String, String)(Localization.T("Трансляции"), Num(v.Broadcasts.Value)))
        If v.Clipboards.HasValue Then rows.Add(New KeyValuePair(Of String, String)(Localization.T("Буферы обмена"), Num(v.Clipboards.Value)))
        If v.Sealed.HasValue Then rows.Add(New KeyValuePair(Of String, String)(Localization.T("Защищённое хранилище"), If(v.Sealed.Value, Localization.T("Да"), Localization.T("Нет"))))
        Return rows
    End Function

    Friend Async Function LoadStatusAsync(ct As CancellationToken) As Task
        If Not CardsLive OrElse _isFixture Then Return
        Dim gen As Long = _controller.State.Generation
        Dim res As RemoteAdminResult(Of RemoteAdminStatusView) =
            Await _controller.CallAsync(Function(ops, token) ops.StatusAsync(token))
        If Not AcceptReply(res, gen, "status") Then Return
        _statusView = res.Value
        SetGroupNote("status", "", True)
    End Function

    Friend ReadOnly Property HasAccountsRows As Boolean
        Get
            Return _accounts IsNot Nothing
        End Get
    End Property

    Friend Function CachedAccounts() As IReadOnlyList(Of RemoteAdminAccountRow)
        Return If(_accounts, Array.Empty(Of RemoteAdminAccountRow)())
    End Function

    Friend Async Function LoadAccountsAsync(ct As CancellationToken) As Task
        If Not CardsLive OrElse _isFixture Then Return
        Dim gen As Long = _controller.State.Generation
        Dim res As RemoteAdminResult(Of IReadOnlyList(Of RemoteAdminAccountRow)) =
            Await _controller.CallAsync(Function(ops, token) ops.AccountListAsync(token))
        If Not AcceptReply(res, gen, "accounts") Then Return
        _accounts = res.Value
        If _accounts.Count > 0 AndAlso (String.IsNullOrEmpty(_devicesLogin) OrElse
                                        Not _accounts.Any(Function(a) String.Equals(a.Login, _devicesLogin, StringComparison.Ordinal))) Then
            _devicesLogin = _accounts(0).Login
        ElseIf _accounts.Count = 0 Then
            _devicesLogin = ""
        End If
        SetGroupNote("accounts", "", True)
    End Function

    Friend Async Function LoadGrantsForAccountAsync(login As String, ct As CancellationToken) As Task(Of IReadOnlyList(Of RemoteAdminGrantRow))
        If String.IsNullOrEmpty(login) Then Return Array.Empty(Of RemoteAdminGrantRow)()
        Dim cached As IReadOnlyList(Of RemoteAdminGrantRow) = Nothing
        If _grantsByLogin.TryGetValue(login, cached) AndAlso (_isFixture OrElse Not CardsLive) Then
            Return cached
        End If
        If Not CardsLive OrElse _isFixture Then Return If(cached, Array.Empty(Of RemoteAdminGrantRow)())
        Dim gen As Long = _controller.State.Generation
        Dim res As RemoteAdminResult(Of IReadOnlyList(Of RemoteAdminGrantRow)) =
            Await _controller.CallAsync(Function(ops, token) ops.GrantListAsync(login, "", token))
        If Not AcceptReply(res, gen, "accounts") Then Return If(cached, Array.Empty(Of RemoteAdminGrantRow)())
        _grantsByLogin(login) = res.Value
        Return res.Value
    End Function

    Friend Function AccountChoices() As ChoiceItem()
        Dim accs As IReadOnlyList(Of RemoteAdminAccountRow) = CachedAccounts()
        Dim items As New List(Of ChoiceItem)(accs.Count)
        For Each a As RemoteAdminAccountRow In accs
            items.Add(New ChoiceItem(a.Login, a.Login))
        Next
        Return items.ToArray()
    End Function

    ''' <summary>Returns the selected login for the Devices group if it exists in AccountChoices, or Nothing (M08).</summary>
    Friend Function SelectedDevicesLoginOrNothing() As String
        If String.IsNullOrEmpty(_devicesLogin) Then Return Nothing
        Dim accs As IReadOnlyList(Of RemoteAdminAccountRow) = CachedAccounts()
        If accs.Any(Function(a) String.Equals(a.Login, _devicesLogin, StringComparison.Ordinal)) Then
            Return _devicesLogin
        End If
        Return Nothing
    End Function

    Friend Sub SetSelectedDevicesLogin(login As String)
        _devicesLogin = If(login, "")
        If CardsLive AndAlso Not _isFixture Then
            Dim ignored As Task = LoadDevicesForCurrentLoginAsync(CancellationToken.None)
        End If
        NotifyChanged()
    End Sub

    Friend ReadOnly Property HasDevicesRows As Boolean
        Get
            Return _devices IsNot Nothing
        End Get
    End Property

    Friend Function CachedDevices() As IReadOnlyList(Of RemoteAdminDeviceRow)
        Return If(_devices, Array.Empty(Of RemoteAdminDeviceRow)())
    End Function

    Friend Async Function LoadDevicesAsync(ct As CancellationToken) As Task
        If Not CardsLive OrElse _isFixture Then Return
        Await LoadAccountsAsync(ct)
        Await LoadDevicesForCurrentLoginAsync(ct)
    End Function

    Friend Async Function LoadDevicesForCurrentLoginAsync(ct As CancellationToken) As Task
        If Not CardsLive OrElse _isFixture Then Return
        Dim login As String = SelectedDevicesLoginOrNothing()
        If String.IsNullOrEmpty(login) Then
            _devices = Array.Empty(Of RemoteAdminDeviceRow)()
            NotifyChanged()
            Return
        End If
        Dim gen As Long = _controller.State.Generation
        Dim res As RemoteAdminResult(Of IReadOnlyList(Of RemoteAdminDeviceRow)) =
            Await _controller.CallAsync(Function(ops, token) ops.DeviceListAsync(login, token))
        If Not AcceptReply(res, gen, "devices") Then Return
        _devices = res.Value
        SetGroupNote("devices", "", True)
    End Function

    Friend ReadOnly Property HasInvitationsRows As Boolean
        Get
            Return _invitations IsNot Nothing
        End Get
    End Property

    Friend Function CachedInvitations() As IReadOnlyList(Of RemoteAdminInvitationRow)
        Return If(_invitations, Array.Empty(Of RemoteAdminInvitationRow)())
    End Function

    Friend Async Function LoadInvitationsAsync(ct As CancellationToken) As Task
        If Not CardsLive OrElse _isFixture Then Return
        Dim gen As Long = _controller.State.Generation
        Dim res As RemoteAdminResult(Of IReadOnlyList(Of RemoteAdminInvitationRow)) =
            Await _controller.CallAsync(Function(ops, token) ops.InvitationListAsync(token))
        If Not AcceptReply(res, gen, "invitations") Then Return
        _invitations = res.Value
        SetGroupNote("invitations", "", True)
    End Function

    Friend ReadOnly Property SharedStatus As RemoteAdminSharedStatus
        Get
            Return _sharedStatus
        End Get
    End Property

    Friend Function SharedStateText() As String
        If _sharedStatus Is Nothing Then
            Return Localization.T("Войдите, чтобы увидеть это.")
        End If
        If _sharedStatus.Enabled Then
            If _sharedStatus.Kind.Length > 0 Then
                Return Localization.TF("Общее приглашение включено, тип: {0}", KindWord(_sharedStatus.Kind))
            End If
            Return Localization.T("Общее приглашение включено")
        End If
        Return Localization.T("Общее приглашение выключено")
    End Function

    Friend Async Function LoadSharedStatusAsync(ct As CancellationToken) As Task
        If Not CardsLive OrElse _isFixture Then Return
        Dim gen As Long = _controller.State.Generation
        Dim res As RemoteAdminResult(Of RemoteAdminSharedStatus) =
            Await _controller.CallAsync(Function(ops, token) ops.SharedInvitationStatusAsync(token))
        If Not AcceptReply(res, gen, "shared-invitation") Then Return
        _sharedStatus = res.Value
        SetGroupNote("shared-invitation", "", True)
    End Function

    Friend ReadOnly Property PolicyView As RemoteAdminPolicyView
        Get
            Return _policyView
        End Get
    End Property

    Friend Function PolicyRows() As IReadOnlyList(Of KeyValuePair(Of String, String))
        If _policyView Is Nothing Then Return Array.Empty(Of KeyValuePair(Of String, String))()
        Dim rows As New List(Of KeyValuePair(Of String, String))()
        If _policyView.MaxAccounts.HasValue Then
            rows.Add(New KeyValuePair(Of String, String)(Localization.T("Предел учётных записей"), Num(_policyView.MaxAccounts.Value)))
        End If
        If _policyView.Accounts.HasValue Then
            rows.Add(New KeyValuePair(Of String, String)(Localization.T("Учётных записей на сервере"), Num(_policyView.Accounts.Value)))
        End If
        For Each pair As KeyValuePair(Of String, String) In LimitRows(_policyView.Defaults)
            rows.Add(New KeyValuePair(Of String, String)(Localization.TF("Для новых учётных записей: {0}", pair.Key), pair.Value))
        Next
        Return rows
    End Function

    Friend Async Function LoadPolicyAsync(ct As CancellationToken) As Task
        If Not CardsLive OrElse _isFixture Then Return
        Dim gen As Long = _controller.State.Generation
        Dim res As RemoteAdminResult(Of RemoteAdminPolicyView) =
            Await _controller.CallAsync(Function(ops, token) ops.PolicyStatusAsync(token))
        If Not AcceptReply(res, gen, "limits") Then Return
        _policyView = res.Value
        SetGroupNote("limits", If(_policyView.Persisted, "", Localization.T("Изменение действует до перезапуска сервера.")), True)
    End Function

    Private Function AcceptReply(result As RemoteAdminResult, generation As Long, groupId As String) As Boolean
        If result Is Nothing OrElse _controller.State.Generation <> generation Then Return False
        If result.IsDone Then Return True
        If CardsLive Then
            SetGroupNote(groupId, RemoteAdminWords.ForOutcome(result.Outcome), False)
        Else
            NotifyChanged()
        End If
        Return False
    End Function

    ' ---- Pure formatting helpers (shared across remote groups, no WinForms types) --------------

    Friend Shared Function Num(value As Long) As String
        Return value.ToString(CultureInfo.InvariantCulture)
    End Function

    Friend Shared Function KindWord(kind As String) As String
        Select Case kind
            Case "guest" : Return Localization.T("Гость")
            Case "member" : Return Localization.T("Участник")
            Case Else : Return If(kind, "")
        End Select
    End Function

    Friend Shared Function InviteKindWord(kind As String) As String
        Return If(String.Equals(kind, "guest", StringComparison.OrdinalIgnoreCase),
                  Localization.T("Гость"),
                  Localization.T("Своё устройство или семья"))
    End Function

    Friend Shared Function LimitRows(limits As RemoteAdminLimits) As List(Of KeyValuePair(Of String, String))
        Dim rows As New List(Of KeyValuePair(Of String, String))()
        If limits Is Nothing Then Return rows
        If limits.DevicesPerAccount.HasValue Then rows.Add(New KeyValuePair(Of String, String)(Localization.T("Устройств на учётную запись"), Num(limits.DevicesPerAccount.Value)))
        If limits.ResourcesPerAccount.HasValue Then rows.Add(New KeyValuePair(Of String, String)(Localization.T("Ресурсов на учётную запись"), Num(limits.ResourcesPerAccount.Value)))
        If limits.BroadcastsPerAccount.HasValue Then rows.Add(New KeyValuePair(Of String, String)(Localization.T("Трансляций на учётную запись"), Num(limits.BroadcastsPerAccount.Value)))
        If limits.BroadcastsPerDevice.HasValue Then rows.Add(New KeyValuePair(Of String, String)(Localization.T("Трансляций на устройство"), Num(limits.BroadcastsPerDevice.Value)))
        If limits.ClipboardMaxBytes.HasValue Then rows.Add(New KeyValuePair(Of String, String)(Localization.T("Размер буфера обмена, байт"), Num(limits.ClipboardMaxBytes.Value)))
        Return rows
    End Function

    Friend Shared Function LimitsLine(limits As RemoteAdminLimits) As String
        Dim parts As New List(Of String)()
        For Each pair As KeyValuePair(Of String, String) In LimitRows(limits)
            parts.Add(Localization.TF("{0}: {1}", pair.Key, pair.Value))
        Next
        Return String.Join("; ", parts)
    End Function

    Friend Shared Function ToAccountLimits(limits As RemoteAdminLimits) As ExchangeAccountLimits
        If limits Is Nothing Then Return New ExchangeAccountLimits()
        Return New ExchangeAccountLimits With {
            .DevicesPerAccount = limits.DevicesPerAccount,
            .ResourcesPerAccount = limits.ResourcesPerAccount,
            .BroadcastsPerAccount = limits.BroadcastsPerAccount,
            .BroadcastsPerDevice = limits.BroadcastsPerDevice,
            .ClipboardMaxBytes = limits.ClipboardMaxBytes}
    End Function

    Friend Shared Function ToRemoteLimits(limits As ExchangeAccountLimits) As RemoteAdminLimits
        If limits Is Nothing Then Return RemoteAdminLimits.Empty
        Return New RemoteAdminLimits(limits.DevicesPerAccount, limits.ResourcesPerAccount,
                                     limits.BroadcastsPerAccount, limits.BroadcastsPerDevice,
                                     limits.ClipboardMaxBytes)
    End Function

    Friend Shared Function DiffLimits(typed As RemoteAdminLimits, server As RemoteAdminLimits) As RemoteAdminLimits
        Dim srv As RemoteAdminLimits = If(server, RemoteAdminLimits.Empty)
        Return New RemoteAdminLimits(
            If(typed.DevicesPerAccount.HasValue AndAlso Not Nullable.Equals(typed.DevicesPerAccount, srv.DevicesPerAccount), typed.DevicesPerAccount, Nothing),
            If(typed.ResourcesPerAccount.HasValue AndAlso Not Nullable.Equals(typed.ResourcesPerAccount, srv.ResourcesPerAccount), typed.ResourcesPerAccount, Nothing),
            If(typed.BroadcastsPerAccount.HasValue AndAlso Not Nullable.Equals(typed.BroadcastsPerAccount, srv.BroadcastsPerAccount), typed.BroadcastsPerAccount, Nothing),
            If(typed.BroadcastsPerDevice.HasValue AndAlso Not Nullable.Equals(typed.BroadcastsPerDevice, srv.BroadcastsPerDevice), typed.BroadcastsPerDevice, Nothing),
            If(typed.ClipboardMaxBytes.HasValue AndAlso Not Nullable.Equals(typed.ClipboardMaxBytes, srv.ClipboardMaxBytes), typed.ClipboardMaxBytes, Nothing))
    End Function

    Friend Shared Function IsNameableRefusal(result As RemoteAdminResult) As Boolean
        If result Is Nothing OrElse result.Kind <> ExchangeRemoteAdminOutcomeKind.Failed Then Return False
        Return result.Code = ExchangeAdminCodes.Exists OrElse
               result.Code = ExchangeAdminCodes.BadLogin OrElse
               result.Code = ExchangeAdminCodes.WeakPassword OrElse
               result.Code = ExchangeAdminCodes.BadLimit OrElse
               result.Code = ExchangeAdminCodes.BadKind
    End Function

    Private NotInheritable Class NoOpDisposable
        Implements IDisposable
        Friend Shared ReadOnly Instance As New NoOpDisposable()
        Public Sub Dispose() Implements IDisposable.Dispose
        End Sub
    End Class

    Private NotInheritable Class UnsubscribeToken
        Implements IDisposable
        Private _owner As RemoteExchangeContext
        Private _cb As Action
        Friend Sub New(owner As RemoteExchangeContext, cb As Action)
            _owner = owner
            _cb = cb
        End Sub
        Public Sub Dispose() Implements IDisposable.Dispose
            Dim o As RemoteExchangeContext = Interlocked.Exchange(_owner, Nothing)
            Dim c As Action = Interlocked.Exchange(_cb, Nothing)
            If o IsNot Nothing AndAlso c IsNot Nothing Then o.RemoveSubscriber(c)
        End Sub
    End Class
End Class
