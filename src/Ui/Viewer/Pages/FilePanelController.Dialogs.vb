#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Slice 23-M: the commands that ask first. Each takes its facts, shows one dialog and, only on an
''' accepting answer, hands one request to the queue.</summary>
Partial Friend NotInheritable Class FilePanelController

    ''' <summary>What a command is about, taken before its dialog opens.</summary>
    Private NotInheritable Class CommandFacts
        Friend Sub New(pane As PaneModel)
            Location = pane.CurrentLocation
            Generation = pane.Generation
            Entries = pane.SelectedEntries()
        End Sub

        Friend ReadOnly Property Location As ManagerLocation
        Friend ReadOnly Property Generation As Integer
        Friend ReadOnly Property Entries As List(Of ManagerEntry)
    End Class

    ''' <summary>The places a command may write to now - drives, configured resources and attached device folders -
    ''' under the titles the tree shows.</summary>
    Friend Function DestinationPlaces() As IReadOnlyList(Of ManagerPlace)
        Dim places As New List(Of ManagerPlace)(_localPlaces)
        places.AddRange(NetworkResources().Select(Function(d) ManagerPlace.ForResource(d)).Where(Function(p) p.RootPath.Length > 0))
        places.AddRange(_exchangeNodes.Where(Function(n) n.Place IsNot Nothing).Select(Function(n) n.Place))
        Dim distinct As IEnumerable(Of ManagerPlace) = places.GroupBy(Function(p) p.Id, StringComparer.Ordinal).Select(Function(g) g.First())
        Return ManagerDestinationPlaces.Allowed(distinct, _resources, _exchange).
            Select(Function(p) ManagerDestinationPlaces.Titled(p, _exchange)).ToList()
    End Function

    ''' <summary>Where the archive editor starts: the other pane's folder, else this one when it can be written,
    ''' else nothing chosen yet.</summary>
    Friend Function ArchiveTarget(pane As PaneModel) As ManagerLocation
        If _twoPanes Then
            Dim other As PaneModel = OtherPane(pane)
            If other.IsManagerMode AndAlso other.DestinationWritable() Then Return other.CurrentLocation
        End If
        Return If(pane.DestinationWritable(), pane.CurrentLocation, Nothing)
    End Function

    ' A refused command says why; True when it must stop here.
    Private Function Stopped(refusal As String, session As IPageSession) As Boolean
        If refusal Is Nothing AndAlso session Is Nothing Then refusal = NotHereText()
        If refusal Is Nothing Then Return False
        Refuse(refusal)
        Return True
    End Function

    Friend Async Function ChooseDestinationAsync(pane As PaneModel, kind As ManagerCommandKind, session As IPageSession) As Task
        If Stopped(ToFolderRefusal(pane, kind), session) Then Return
        Dim facts As New CommandFacts(pane)
        Dim places As IReadOnlyList(Of ManagerPlace) = DestinationPlaces()
        Dim outcome As DialogOutcome = Await session.ShowAsync(FilePanelDialogs.Destination(places, facts.Location, kind))
        If _disposed OrElse outcome Is Nothing OrElse Not outcome.IsAffirmative Then Return
        Dim target As ManagerLocation = FilePanelDialogs.ResolveDestination(places, outcome.Picked)
        If target Is Nothing Then
            Refuse(FilePanelDialogs.UnwritableText())
            Return
        End If
        Refuse(Await TransferAsync(pane, kind, facts.Entries, target, "", session, facts))
    End Function

    Friend Async Function AskArchiveAsync(pane As PaneModel, session As IPageSession) As Task
        If Stopped(ZipRefusal(pane), session) Then Return
        Dim facts As New CommandFacts(pane)
        Dim places As IReadOnlyList(Of ManagerPlace) = DestinationPlaces()
        Dim choice As FilePanelDialogs.ArchiveChoice = Nothing
        Dim dialog As EditorDialog = FilePanelDialogs.Archive(
            places, ArchiveTarget(pane), ManagerArchiveRules.DefaultName(DateTime.Now), facts.Location.Place.Kind,
            Allows(pane, ManagerCommandKind.Delete, facts.Entries), FilePanelDialogs.ArchivePickers(places),
            Sub(chosen) choice = chosen)
        Dim outcome As DialogOutcome = Await session.ShowAsync(dialog)
        If _disposed OrElse outcome Is Nothing OrElse Not outcome.IsAffirmative OrElse choice Is Nothing Then Return
        Dim options As New ManagerArchiveOptions With {.Extract = False, .DeleteOriginals = choice.DeleteOriginals}
        Refuse(Await TransferAsync(pane, ManagerCommandKind.Copy, facts.Entries, choice.Target, choice.FileName, session,
                                   facts, options))
    End Function

    ''' <summary>A new folder, or a rename where the list has no cell editor.</summary>
    Friend Async Function AskNameAsync(pane As PaneModel, kind As ManagerCommandKind, session As IPageSession) As Task
        Dim isRename As Boolean = kind = ManagerCommandKind.Rename
        If Stopped(If(isRename, KindRefusal(pane, kind, exactlyOne:=True), NewFolderRefusal(pane)), session) Then Return
        Dim facts As New CommandFacts(pane)
        Dim initial As String = If(isRename, facts.Entries(0).Name, "")
        Dim leaf As String = Nothing
        Dim outcome As DialogOutcome = Await session.ShowAsync(
            FilePanelDialogs.LeafName(kind, initial, facts.Location.Place.Kind, Sub(typed) leaf = typed))
        If _disposed OrElse outcome Is Nothing OrElse Not outcome.IsAffirmative OrElse leaf Is Nothing Then Return
        If isRename AndAlso String.Equals(leaf, initial, StringComparison.Ordinal) Then Return
        Refuse(Await TransferAsync(pane, kind, facts.Entries, Nothing, leaf, session, facts))
    End Function

    ''' <summary>The name cell edits in the table; the list and the thumbnails draw no cell editor, so they ask in a
    ''' dialog.</summary>
    Friend Function BeginRenameAsync(pane As PaneModel, session As IPageSession) As Task
        Dim refusal As String = KindRefusal(pane, ManagerCommandKind.Rename, exactlyOne:=True)
        If refusal IsNot Nothing Then
            Refuse(refusal)
            Return Task.CompletedTask
        End If
        If String.Equals(FilePanelView.ShownMode(pane.ViewMode), FilePanelView.Details, StringComparison.Ordinal) AndAlso
           pane.BeginRename(pane.SingleSelectedKey()) Then Return Task.CompletedTask
        Return AskNameAsync(pane, ManagerCommandKind.Rename, session)
    End Function

    ''' <summary>Attaches a device folder after the consent. A locked one asks for its PIN in the kit's secret frame,
    ''' which attaches from inside its check; the PIN is never held here.</summary>
    Friend Async Function AttachDeviceAsync(pane As PaneModel, node As ManagerExchangeNode) As Task
        If node.State = ManagerExchangeAvailability.Locked Then
            Dim outcome As DialogOutcome = Await _session.ShowAsync(
                FilePanelDialogs.DevicePin(node.Title, Function(pin, ct) AttachRefusalAsync(node, pin, ct)))
            If outcome Is Nothing OrElse Not outcome.IsAffirmative Then Return
        Else
            Dim refusal As String = Await AttachRefusalAsync(node, Nothing, _session.Cancel)
            If refusal IsNot Nothing Then
                SetStatus(refusal, Tone.Warning)
                Return
            End If
        End If
        ReadPlaces()
        NotifyRootsChanged()
        Dim descriptor As ResourceDescriptor = _resources.FirstOrDefault(
            Function(d) d.ExchangeEntryId = node.EntryId AndAlso d.ExchangeDeviceId = node.DeviceId AndAlso d.ExchangeResourceId = node.ResourceId)
        If descriptor IsNot Nothing Then
            Await pane.NavigateAsync(ManagerIntent.Go, ManagerLocation.AtRoot(ManagerPlace.ForResource(descriptor)))
        End If
        Await RefreshExchangeAsync()
    End Function

    ' Nothing when attached, else the sentence for the PIN frame or the status line. FMSWIN-0826: a wrong PIN on a
    ' protected folder returns the PIN retry line (the prompt stays open), every other refusal its own sentence.
    Private Async Function AttachRefusalAsync(node As ManagerExchangeNode, pin As String, ct As CancellationToken) As Task(Of String)
        Try
            Dim failure As ResourceFailure = Nothing
            Dim result As ExchangeAttachOutcome = Await _exchange.AttachAsync(node, pin, ct, Sub(f) failure = f)
            If result = ExchangeAttachOutcome.Attached OrElse result = ExchangeAttachOutcome.AlreadyAttached Then Return Nothing
            Return ExchangeResourceText.AttachFailure(node.PinProtected, result, failure)
        Catch ex As OperationCanceledException
            Throw
        Catch ex As Exception
            AppFileLogger.LogException("FilePanel exchange attach", ex)
            Return FailureText.Describe(ex)
        End Try
    End Function

End Class
#End If
