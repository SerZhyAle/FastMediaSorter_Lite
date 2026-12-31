Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>Publishing state and acts of structure/sm-account.md section 2 (N-2), without a control.
'''
''' Moved out of Share_Settings_Form.ExchangeProducer (ticket FMSWIN-0402, part 13-B1): the subscription to the publisher's
''' <c>Changed</c> and the agent's <c>StatusChanged</c> (SubscribeProducer / UnsubscribeProducer), the facts of ApplyProducerState, the rows
''' of FillProducerShares, the two choice writes with their apply (OnPxPublishChanged / OnPxThirdChanged / ApplyProducerChoiceAsync), the
''' endpoint copy and the link actions of RunLinkActionAsync. The window keeps its controls, its timer, its question boxes and the link
''' window; this class holds no window and no thread of its own: the events arrive on the producer's threads and are handed on as they are.
'''
''' The agent is read on EACH call through the function given at construction (ExchangeDeviceHost.Current in the program), never created
''' here (the dormant rule). The outward-access gate is read where a link is MADE (a new link, a rotation), exactly as the windows read it
''' before the call; removing a link is never behind the gate. No secret is held here: a link password passes through the one call that
''' sends it and is not kept or logged.
''' A plain class: no System.Windows.Forms and no System.Windows type.</summary>
Friend NotInheritable Class ExchangePublishingPageModel

    Friend Enum LinkAct
        Rotate = 0
        Remove = 1
    End Enum

    Private ReadOnly _agentSource As Func(Of ExchangeDeviceAgent)
    Private ReadOnly _copyText As Func(Of String, Boolean)
    Private ReadOnly _personalActive As Func(Of Boolean)
    Private ReadOnly _personalOpenNames As Func(Of IReadOnlyList(Of String))
    Private ReadOnly _fixture As ExchangePublishingFixture
    Private ReadOnly _gate As New Object()

    ' the subscription (guarded by _gate): the callback, the token that owns it and the two objects it is hooked to
    Private _changed As Action
    Private _token As Subscription
    Private _hookedAgent As ExchangeDeviceAgent
    Private _hookedPublisher As ExchangePublisher

    Private _busy As Integer
    Private _outsideFolder As String

    ''' <param name="agent">ExchangeDeviceHost.Current in the program; read on each call, may return Nothing.</param>
    ''' <param name="copyText">Puts a plain (not secret) text on the clipboard and says whether it worked; the window passes its one clipboard
    ''' door, so this class needs no control type. Nothing = <see cref="CopyEndpoint"/> always says False.</param>
    Friend Sub New(agent As Func(Of ExchangeDeviceAgent), Optional copyText As Func(Of String, Boolean) = Nothing,
                   Optional personalActive As Func(Of Boolean) = Nothing,
                   Optional personalOpenNames As Func(Of IReadOnlyList(Of String)) = Nothing)
        If agent Is Nothing Then Throw New ArgumentNullException(NameOf(agent))
        _agentSource = agent
        _copyText = copyText
        _personalActive = personalActive
        _personalOpenNames = personalOpenNames
    End Sub

    Private Sub New(fixture As ExchangePublishingFixture, copyText As Func(Of String, Boolean))
        _agentSource = Function() Nothing
        _fixture = fixture
        _copyText = copyText
    End Sub

    ''' <summary>A model over in-memory fixture state for Ui.Tests (no agent, no registry).</summary>
    Friend Shared Function ForFixture(fixture As ExchangePublishingFixture,
                                      Optional copyText As Func(Of String, Boolean) = Nothing) As ExchangePublishingPageModel
        If fixture Is Nothing Then Throw New ArgumentNullException(NameOf(fixture))
        Return New ExchangePublishingPageModel(fixture, copyText)
    End Function

    ' --- reading the producer ---

    Private Function CurrentAgent() As ExchangeDeviceAgent
        Return _agentSource.Invoke()
    End Function

    Private Function CurrentPublisher() As ExchangePublisher
        Dim agent As ExchangeDeviceAgent = CurrentAgent()
        Return If(agent Is Nothing, Nothing, agent.Publisher)
    End Function

    ''' <summary>The producer the choices and the links act on right now, or Nothing while there is none. TRANSITIONAL: the link window of
    ''' the producer partial still reads the code and the export from it until 13-B2 moves them (N-10).</summary>
    Friend ReadOnly Property Publisher As ExchangePublisher
        Get
            Return CurrentPublisher()
        End Get
    End Property

    ''' <summary>True while a choice is being applied or a link act runs (the old _pxBusy of the window).</summary>
    Friend ReadOnly Property Busy As Boolean
        Get
            Return Volatile.Read(_busy) > 0
        End Get
    End Property

    ''' <summary>SubscribeProducer / UnsubscribeProducer: <paramref name="changed"/> is called (on the producer's thread) whenever the
    ''' publisher's snapshot or the agent's status changes. Disposing the result unhooks both. Every <see cref="Model"/> call re-hooks to the
    ''' agent of that moment, as ApplyProducerState did. The 1.5 s redraw timer of the old window is not carried here: the events carry
    ''' every change.</summary>
    Friend Function Subscribe(changed As Action) As IDisposable
        If changed Is Nothing Then Throw New ArgumentNullException(NameOf(changed))
        Dim token As New Subscription(Me)
        SyncLock _gate
            UnhookLocked()
            _changed = changed
            _token = token
            HookLocked(CurrentAgent())
        End SyncLock
        Return token
    End Function

    Private Sub Release(token As Subscription)
        SyncLock _gate
            If Not Object.ReferenceEquals(_token, token) Then Return
            UnhookLocked()
            _changed = Nothing
            _token = Nothing
        End SyncLock
    End Sub

    Private Sub HookLocked(agent As ExchangeDeviceAgent)
        Dim publisher As ExchangePublisher = If(agent Is Nothing, Nothing, agent.Publisher)
        If Object.ReferenceEquals(publisher, _hookedPublisher) AndAlso Object.ReferenceEquals(agent, _hookedAgent) Then Return
        UnhookLocked()
        _hookedAgent = agent
        _hookedPublisher = publisher
        If publisher IsNot Nothing Then AddHandler publisher.Changed, AddressOf OnSourceChanged
        If agent IsNot Nothing Then AddHandler agent.StatusChanged, AddressOf OnSourceChanged
    End Sub

    Private Sub UnhookLocked()
        If _hookedPublisher IsNot Nothing Then RemoveHandler _hookedPublisher.Changed, AddressOf OnSourceChanged
        If _hookedAgent IsNot Nothing Then RemoveHandler _hookedAgent.StatusChanged, AddressOf OnSourceChanged
        _hookedPublisher = Nothing
        _hookedAgent = Nothing
    End Sub

    Private Sub OnSourceChanged(sender As Object, e As EventArgs)
        Dim callback As Action
        SyncLock _gate
            callback = _changed
        End SyncLock
        If callback IsNot Nothing Then callback.Invoke()
    End Sub

    Private NotInheritable Class Subscription
        Implements IDisposable

        Private ReadOnly _owner As ExchangePublishingPageModel

        Friend Sub New(owner As ExchangePublishingPageModel)
            _owner = owner
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            _owner.Release(Me)
        End Sub
    End Class

    ''' <summary>ApplyProducerState: reads the agent and its producer (never creates either), keeps the subscription on them while one is
    ''' open, and decides what the rows show.</summary>
    Friend Function Model() As ExchangePublishModel
        If _fixture IsNot Nothing Then
            Return ExchangePublishModel.Build(_fixture.Configured, _fixture.Online, _fixture.Publish, _fixture.ThirdParty,
                                              If(_fixture.Snapshot, ExchangePublishSnapshot.Empty),
                                              _fixture.PersonalActive, _fixture.PersonalOpenNames)
        End If
        Dim agent As ExchangeDeviceAgent = CurrentAgent()
        SyncLock _gate
            If _token IsNot Nothing Then HookLocked(agent)
        End SyncLock
        Dim status As ExchangeDeviceStatus = If(agent Is Nothing, Nothing, agent.GetStatus())
        Dim publisher As ExchangePublisher = If(agent Is Nothing, Nothing, agent.Publisher)
        Dim configured As Boolean = status IsNot Nothing AndAlso status.Configured AndAlso publisher IsNot Nothing
        If Not configured Then Return ExchangePublishModel.Build(False, False, False, False, ExchangePublishSnapshot.Empty)
        Dim online As Boolean = status.State = ExchangeAgentState.Online
        Dim publish As Boolean = publisher.Settings.PublishShares()
        Dim third As Boolean = publisher.Settings.ThirdPartyPort()
        Dim snapshot As ExchangePublishSnapshot = publisher.Snapshot
        Dim isPersonal As Boolean = If(_personalActive IsNot Nothing, _personalActive.Invoke(), ServerFeatures.IsPersonalCircleActive())
        Dim openNames As IReadOnlyList(Of String) = If(isPersonal, ReadPersonalOpenNames(), Array.Empty(Of String)())
        Return ExchangePublishModel.Build(configured, online, publish, third, snapshot, isPersonal, openNames)
    End Function

    Private Function ReadPersonalOpenNames() As IReadOnlyList(Of String)
        If _personalOpenNames IsNot Nothing Then Return If(_personalOpenNames.Invoke(), Array.Empty(Of String)())
        Return PersonalOfferedManager.Current.OpenEntries().
            Select(Function(e) e.DisplayCaption()).
            Where(Function(n) Not String.IsNullOrWhiteSpace(n)).
            ToArray()
    End Function

    Private Function CurrentSnapshot() As ExchangePublishSnapshot
        If _fixture IsNot Nothing Then Return If(_fixture.Snapshot, ExchangePublishSnapshot.Empty)
        Dim publisher As ExchangePublisher = CurrentPublisher()
        Return If(publisher Is Nothing, ExchangePublishSnapshot.Empty, publisher.Snapshot)
    End Function

    ''' <summary>FillProducerShares: one row per share of the producer's snapshot.</summary>
    Friend Function Shares() As IReadOnlyList(Of ExchangePublishRow)
        Return CurrentSnapshot().Rows
    End Function

    ''' <summary>The row of one share (Ordinal name), or Nothing: what UpdateProducerLinkButtons read from the snapshot.</summary>
    Friend Function RowFor(name As String) As ExchangePublishRow
        Return CurrentSnapshot().RowFor(name)
    End Function

    ''' <summary>The shares the server has (State = Published): the rows that can carry an outsider link.</summary>
    Friend Function PublishedShares() As IReadOnlyList(Of ExchangePublishRow)
        Return Published(CurrentSnapshot())
    End Function

    ''' <summary>The same filter over a snapshot the caller holds (the seam a test uses).</summary>
    Friend Shared Function Published(snapshot As ExchangePublishSnapshot) As IReadOnlyList(Of ExchangePublishRow)
        Dim result As New List(Of ExchangePublishRow)()
        If snapshot Is Nothing Then Return result
        For Each row As ExchangePublishRow In snapshot.Rows
            If row.State = ExchangePublishState.Published Then result.Add(row)
        Next
        Return result
    End Function

    ''' <summary>Published shares eligible for an outsider link (excludes encrypted-disk roots that the worker never grants).</summary>
    Friend Function LinkableShares() As IReadOnlyList(Of ExchangePublishRow)
        Return Linkable(CurrentSnapshot())
    End Function

    ''' <summary>Pure filter over a snapshot returning published shares eligible for outsider links.</summary>
    Friend Shared Function Linkable(snapshot As ExchangePublishSnapshot) As IReadOnlyList(Of ExchangePublishRow)
        Dim result As New List(Of ExchangePublishRow)()
        If snapshot Is Nothing Then Return result
        For Each row As ExchangePublishRow In snapshot.Rows
            If row.State = ExchangePublishState.Published AndAlso Not row.ExternalRoot Then result.Add(row)
        Next
        Return result
    End Function

    ''' <summary>The stored choice "publish my shares" (False without a producer).</summary>
    Friend Function PublishShares() As Boolean
        If _fixture IsNot Nothing Then Return _fixture.Publish
        Dim publisher As ExchangePublisher = CurrentPublisher()
        Return publisher IsNot Nothing AndAlso publisher.Settings.PublishShares()
    End Function

    ''' <summary>True when individual folders were explicitly published while global publishing is off.</summary>
    Friend Function HasExplicitPublishedFolders() As Boolean
        If _fixture IsNot Nothing Then Return _fixture.Snapshot IsNot Nothing AndAlso _fixture.Snapshot.Rows.Count > 0
        Dim publisher As ExchangePublisher = CurrentPublisher()
        Return publisher IsNot Nothing AndAlso publisher.Settings.HasAnyPublishedFolders()
    End Function

    ''' <summary>The stored choice "let other SFTP programs.." (False without a producer).</summary>
    Friend Function ThirdPartyPort() As Boolean
        If _fixture IsNot Nothing Then Return _fixture.ThirdParty
        Dim publisher As ExchangePublisher = CurrentPublisher()
        Return publisher IsNot Nothing AndAlso publisher.Settings.ThirdPartyPort()
    End Function

    ' --- the two choices ---

    ''' <summary>OnPxPublishChanged + ApplyProducerChoiceAsync: the choice is saved at once (before the first await), then the producer acts
    ''' on it. Nothing happens without a producer.</summary>
    Friend Function SetPublishSharesAsync(value As Boolean, ct As CancellationToken) As Task
        If _fixture IsNot Nothing Then
            _fixture.Publish = value
            OnSourceChanged(Me, EventArgs.Empty)
            Return Task.CompletedTask
        End If
        Dim publisher As ExchangePublisher = CurrentPublisher()
        If publisher Is Nothing Then Return Task.CompletedTask
        publisher.Settings.SetPublishShares(value)
        OnSourceChanged(Me, EventArgs.Empty)   ' the rows say "being applied" now, not at the producer's first answer
        Return ApplyChoiceAsync(publisher, ct)
    End Function

    ''' <summary>OnPxThirdChanged + ApplyProducerChoiceAsync.</summary>
    Friend Function SetThirdPartyPortAsync(value As Boolean, ct As CancellationToken) As Task
        If _fixture IsNot Nothing Then
            _fixture.ThirdParty = value
            OnSourceChanged(Me, EventArgs.Empty)
            Return Task.CompletedTask
        End If
        Dim publisher As ExchangePublisher = CurrentPublisher()
        If publisher Is Nothing Then Return Task.CompletedTask
        publisher.Settings.SetThirdPartyPort(value)
        OnSourceChanged(Me, EventArgs.Empty)
        Return ApplyChoiceAsync(publisher, ct)
    End Function

    Private Async Function ApplyChoiceAsync(publisher As ExchangePublisher, ct As CancellationToken) As Task
        Interlocked.Increment(_busy)
        Try
            Await publisher.ApplyNowAsync(ct)
        Finally
            Interlocked.Decrement(_busy)
        End Try
    End Function

    ''' <summary>Publishes now (the window just changed something) and answers the state sentence of the result: "published n of total".
    ''' Empty without a producer.</summary>
    Friend Async Function ApplyNowAsync(ct As CancellationToken) As Task(Of String)
        Dim publisher As ExchangePublisher = CurrentPublisher()
        If publisher Is Nothing Then Return ""
        Await ApplyChoiceAsync(publisher, ct)
        Dim rows As IReadOnlyList(Of ExchangePublishRow) = publisher.Snapshot.Rows
        Return ExchangePublishText.StatePublished(Published(publisher.Snapshot).Count, rows.Count)
    End Function

    ' --- the third-party endpoint ---

    ''' <summary>The "host:port" the third-party port is reachable at, or "" while none is granted.</summary>
    Friend Function Endpoint() As String
        Return CurrentSnapshot().ThirdPartyEndpoint
    End Function

    ''' <summary>OnPxCopyEndpoint: puts the endpoint on the clipboard through the sink given at construction (not a secret: a host and a
    ''' port). False when there is no producer, no endpoint, no sink, or the copy failed.</summary>
    Friend Function CopyEndpoint() As Boolean
        Dim endpoint As String = Me.Endpoint()
        If endpoint.Length = 0 OrElse _copyText Is Nothing Then Return False
        Return _copyText.Invoke(endpoint)
    End Function

    ' --- the outsider links ---

    ''' <summary>RunLinkActionAsync, the call and its outcome: a new link (the gate is read here, as the windows read it before the call) or
    ''' a removal (never behind the gate). Without a producer the outcome is NotConnected.</summary>
    Friend Async Function LinkActResultAsync(act As LinkAct, name As String, ct As CancellationToken) As Task(Of ExchangeLinkResult)
        If act = LinkAct.Rotate AndAlso Not OutwardAccessFeatures.IsOffered() Then
            Return New ExchangeLinkResult(ExchangeLinkOutcome.Failed, ExchangeRefusal.Unknown)
        End If
        Dim publisher As ExchangePublisher = CurrentPublisher()
        If publisher Is Nothing Then Return New ExchangeLinkResult(ExchangeLinkOutcome.NotConnected, ExchangeRefusal.Unknown)
        Interlocked.Increment(_busy)
        Try
            If act = LinkAct.Rotate Then Return Await publisher.RotateLinkAsync(name, ct)
            Return Await publisher.RemoveLinkAsync(name, ct)
        Finally
            Interlocked.Decrement(_busy)
        End Try
    End Function

    ''' <summary>RunLinkActionAsync: runs the act and answers the status-line text, the old one: the success sentence of the act, or the
    ''' sentence of the failure. Empty without a producer.</summary>
    Friend Async Function LinkActAsync(act As LinkAct, name As String, ct As CancellationToken) As Task(Of String)
        If CurrentPublisher() Is Nothing Then Return ""
        Dim result As ExchangeLinkResult = Await LinkActResultAsync(act, name, ct)
        Return LinkActText(act, name, result)
    End Function

    ''' <summary>The status-line text of an act's result.</summary>
    Friend Shared Function LinkActText(act As LinkAct, name As String, result As ExchangeLinkResult) As String
        If result.Outcome <> ExchangeLinkOutcome.Done Then Return ExchangePublishText.LinkFailure(result)
        Return If(act = LinkAct.Rotate, ExchangePublishText.LinkRotated(name), ExchangePublishText.LinkRemoved(name))
    End Function

    ''' <summary>The first link of a share. <paramref name="password"/> is empty for the producer's own link without a password; it is handed
    ''' to the one call and kept nowhere. The gate is read here (closed = Failed, nothing is created).</summary>
    Friend Async Function CreateLinkAsync(name As String, password As String, ct As CancellationToken) As Task(Of ExchangeLinkResult)
        If Not OutwardAccessFeatures.IsOffered() Then Return New ExchangeLinkResult(ExchangeLinkOutcome.Failed, ExchangeRefusal.Unknown)
        Dim publisher As ExchangePublisher = CurrentPublisher()
        If publisher Is Nothing Then Return New ExchangeLinkResult(ExchangeLinkOutcome.NotConnected, ExchangeRefusal.Unknown)
        Interlocked.Increment(_busy)
        Try
            Return Await publisher.CreateLinkAsync(name, ct, If(password, ""))
        Finally
            Interlocked.Decrement(_busy)
        End Try
    End Function

    ' --- the folders page names a folder before it opens the links page (K-1 fallback) ---

    ''' <summary>The folders page names the folder before it navigates to the publishing page; read once by <see cref="TakeOutsideFolder"/>.</summary>
    Friend Sub RequestOutsideFolder(shareName As String)
        Interlocked.Exchange(_outsideFolder, shareName)
    End Sub

    ''' <summary>The name given to <see cref="RequestOutsideFolder"/>, once; Nothing when none is waiting.</summary>
    Friend Function TakeOutsideFolder() As String
        Return Interlocked.Exchange(_outsideFolder, Nothing)
    End Function

End Class

''' <summary>In-memory publishing facts for Ui.Tests scenes (no agent, no registry).</summary>
Friend NotInheritable Class ExchangePublishingFixture
    Friend Property Configured As Boolean = True
    Friend Property Online As Boolean = True
    Friend Property Publish As Boolean = True
    Friend Property ThirdParty As Boolean
    Friend Property PersonalActive As Boolean
    Friend Property PersonalOpenNames As IReadOnlyList(Of String) = Array.Empty(Of String)()
    Friend Property Snapshot As ExchangePublishSnapshot = ExchangePublishSnapshot.Empty
End Class
