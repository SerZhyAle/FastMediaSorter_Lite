Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Collections.ObjectModel
Imports System.Linq

''' <summary>The 15 intents of structure/sm-shell.md 8.2, in the order of its rows.</summary>
Friend Enum LandingIntent
    Overview
    Page
    Share
    Folder
    AddResource
    AddResourceCamera
    Scheduled
    ScheduledFolder
    ScheduledBackupFolder
    Broadcasts
    BroadcastPath
    Live
    Exchange
    Settings
    PlainStart
    NoWindow
End Enum

''' <summary>Who asked. Only the form of an answer depends on it (structure 8.1): a verb is answered with an
''' exit code, the others with a notice. A viewer door is a marker on the wire (the receiver cannot tell the
''' two apart), so <see cref="Viewer"/> lands exactly as <see cref="Marker"/>; <see cref="Window"/> is a kit
''' window that asked for another window (the "W1 is the window that asked" row of the substitutes).</summary>
Friend Enum LandingSource
    Tray
    Chip
    Verb
    Marker
    Viewer
    Window
    ColdStart
End Enum

''' <summary>W1 <c>share-main</c>, W2 <c>scheduled-manager</c>, W3 <c>exchange-server</c>, W4 <c>external-control</c>, W5 <c>offered-screen</c>.</summary>
Friend Enum LandingWindow
    None
    W1
    W2
    W3
    W4
    W5
End Enum

''' <summary>The one dialog a landing may post over its page (R6).</summary>
Friend Enum LandingDialog
    None
    ''' <summary>D1, the folder proposal.</summary>
    FolderProposal
    ''' <summary>D5, adding a resource.</summary>
    ResourceAdd
    ''' <summary>D6, the camera scan of a phone code.</summary>
    CameraScan
    ''' <summary>D5, creating a broadcast for a path.</summary>
    BroadcastCreate
    ''' <summary>D5, the scheduled operation editor with the source filled.</summary>
    ScheduledEditor
    ''' <summary>D5, the scheduled operation editor pre-filled as Backup with the source filled (FMSWIN-0518).</summary>
    ScheduledBackupEditor
End Enum

''' <summary>What the person is told besides the landing: <see cref="NotInstalled"/> = «Компонент недоступен.
''' Проверьте установку приложения.», <see cref="NotDrawn"/> = the page is not available now (structure 8.1).</summary>
Friend Enum LandingAnswer
    None
    NotInstalled
    NotDrawn
End Enum

''' <summary>One request from outside a kit window (structure 8.1).</summary>
Friend NotInheritable Class LandingRequest

    Friend Sub New(intent As LandingIntent, source As LandingSource)
        Me.Intent = intent
        Me.Source = source
    End Sub

    Friend ReadOnly Property Intent As LandingIntent
    Friend ReadOnly Property Source As LandingSource
    ''' <summary>The page asked for by <see cref="LandingIntent.Page"/> (one of <see cref="ShareLanding.PageIds"/>).</summary>
    Friend Property PageId As String = ""
    Friend Property Folder As String = ""
    Friend Property Path As String = ""
    ''' <summary>A cold start with the silent tray switch (<c>--tray</c>, <c>start --silent</c>).</summary>
    Friend Property Silent As Boolean

End Class

''' <summary>Everything <see cref="ShareLanding.Resolve"/> may know, read by the caller from the snapshot and
''' the stores (R1: the router reads nothing of its own).</summary>
Friend NotInheritable Class LandingFacts
    ''' <summary>Part ids of this install (structure 2.3 column <c>Part</c>): <c>sharing</c>, <c>filedo</c>,
    ''' <c>service</c>, <c>scheduling</c>, <c>exchange-account</c>.</summary>
    Friend Property Installed As ISet(Of String) = New HashSet(Of String)(StringComparer.Ordinal)
    ''' <summary><c>ServerFeatures.IsEnabled()</c>.</summary>
    Friend Property GateOpen As Boolean
    Friend Property SignedIn As Boolean
    Friend Property DriveSignedIn As Boolean
    ''' <summary><c>LiveBroadcastHost.Offered()</c>.</summary>
    Friend Property LiveOffered As Boolean
    ''' <summary><c>BroadcastPage.ShouldOffer</c>.</summary>
    Friend Property BroadcastsDrawn As Boolean
    ''' <summary>The snapshot's reason sentence for the node <c>broadcasts</c>; "" when it holds none.</summary>
    Friend Property BroadcastsReason As String = ""
    ''' <summary>The local exchange server is installed (W3 exists).</summary>
    Friend Property LocalServer As Boolean
    ''' <summary>The remote administration gate is open (W3 exists with <c>remote-exchange</c>).</summary>
    Friend Property RemoteGate As Boolean
    ''' <summary><c>ManagerWelcomeModel.ShouldOpen(..)</c>, computed by the caller that owns the store.</summary>
    Friend Property FirstStartDue As Boolean
    ''' <summary><c>ShareSettings.OpenWindowOnStartup</c>.</summary>
    Friend Property OpenWindowAtStart As Boolean
    ''' <summary>The last page W1 was closed on (<c>NavState.LastPageId</c>).</summary>
    Friend Property LastSettingsPage As String = ""
    ''' <summary>The folder of a <see cref="LandingIntent.Folder"/> request is shared already.</summary>
    Friend Property AlreadyShared As Boolean
    ''' <summary>The W1 page that holds a draft not applied yet; "" when none (section 1.6 moment 3).</summary>
    Friend Property PendingDraftPage As String = ""
End Class

''' <summary>Where one request lands (structure 8.1). <see cref="NodeId"/> and <see cref="GroupId"/> are the
''' <c>pageId</c> and <c>rowId</c> handed to <c>KitWindows.Open</c>.</summary>
Friend NotInheritable Class Landing
    Friend Property Window As LandingWindow
    Friend Property NodeId As String = ""
    Friend Property GroupId As String = ""
    Friend Property Dialog As LandingDialog
    ''' <summary>The folder or path the dialog opens with.</summary>
    Friend Property DialogArg As String = ""
    ''' <summary>A folder row to select on <c>folders</c> (an already shared folder).</summary>
    Friend Property SelectRow As String = ""
    ''' <summary>Write <c>landed</c> after the window is shown (R4, R6).</summary>
    Friend Property WriteLanded As Boolean
    ''' <summary>No window: show the tray hint (a plain start with no window to open).</summary>
    Friend Property TrayHint As Boolean
    Friend Property Answer As LandingAnswer
    ''' <summary>A sentence of the snapshot that says why better than <see cref="Answer"/>'s standard one
    ''' (the reason of the node <c>broadcasts</c>); "" when the standard sentence is meant.</summary>
    Friend Property Notice As String = ""
    ''' <summary>The landing differs from the page the request asked for.</summary>
    Friend Property Substituted As Boolean
    ''' <summary>The W1 page whose tree row gets the badge «!» because its draft stays pending there (R5).</summary>
    Friend Property DraftBadge As String = ""

    ''' <summary>The kit id of <see cref="Window"/>; "" for none.</summary>
    Friend ReadOnly Property WindowId As String
        Get
            Select Case Window
                Case LandingWindow.W1 : Return "share-main"
                Case LandingWindow.W2 : Return If(NodeId = "scheduled-history", "scheduled-history", "scheduled-manager")
                Case LandingWindow.W3 : Return "exchange-server"
                Case LandingWindow.W4 : Return "external-control"
                Case LandingWindow.W5 : Return "offered-screen"
                Case Else : Return ""
            End Select
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return String.Join("|", {Window.ToString(), NodeId, GroupId, Dialog.ToString(), DialogArg, SelectRow,
                                 WriteLanded.ToString(), TrayHint.ToString(), Answer.ToString(), Notice,
                                 Substituted.ToString(), DraftBadge})
    End Function
End Class

''' <summary>
''' The one router of every entry from outside a kit window - tray, chip, verbs, wake markers, cold start
''' (structure/sm-shell.md 8.1, rules R1-R9; spec 10-A3). Pure: no window, no registry, no process, no pipe;
''' the caller reads <see cref="LandingFacts"/> and applies the <see cref="Landing"/>.
''' </summary>
Friend Module ShareLanding

    Friend Const PartSharing As String = "sharing"
    Friend Const PartFileDo As String = "filedo"
    Friend Const PartService As String = "service"
    Friend Const PartScheduling As String = "scheduling"
    Friend Const PartExchangeAccount As String = "exchange-account"

    Private ReadOnly W1Pages As String() = {
        "overview", "folders", "phone", "internet", "disks", "exchange-account", "exchange-publishing",
        "exchange-clipboard", "drive", "live", "broadcasts", "startup", "network",
        "hosting", "help"}
    Private ReadOnly W2Pages As String() = {"scheduled", "scheduled-history"}
    Private ReadOnly W3LocalPages As String() = {
        "exchange", "exchange-network", "exchange-accounts", "exchange-devices", "exchange-invitations",
        "exchange-remote-admin"}
    Private Const W3RemotePage As String = "remote-exchange"
    Private ReadOnly W4Pages As String() = {"external-control"}
    Private ReadOnly W5Pages As String() = {"offered-screen"}
    Private ReadOnly JumpIds As String() = {"jump-scheduled", "jump-exchange", "jump-main"}
    ''' <summary>The pages the tray's «Настройки менеджера» may restore (8.2 row 13).</summary>
    Private ReadOnly SettingsPages As String() = {"startup", "network", "hosting", "help"}

    ''' <summary>The 29 spellings in the order of the command table (structure 8.3 b). Written out, not composed from
    ''' the groups above: <c>external-control</c> and <c>offered-screen</c> sit among the W1 pages in the table,
    ''' not after <c>help</c>.</summary>
    Private ReadOnly _pageIds As ReadOnlyCollection(Of String) = Array.AsReadOnly({
        "overview", "folders", "phone", "internet", "disks", "exchange-account", "exchange-publishing",
        "exchange-clipboard", "external-control", "offered-screen", "drive", "live", "broadcasts", "startup", "network",
        "hosting", "help", "scheduled", "scheduled-history", "exchange", "exchange-network",
        "exchange-accounts", "exchange-devices", "exchange-invitations", "exchange-remote-admin",
        "remote-exchange", "jump-scheduled", "jump-exchange", "jump-main"})

    ''' <summary>The 29 spellings <c>show --page</c> accepts (structure 8.3 b), in the table's order.</summary>
    Friend ReadOnly Property PageIds As IReadOnlyList(Of String)
        Get
            Return _pageIds
        End Get
    End Property

    ''' <summary>The window a page id belongs to; <see cref="LandingWindow.None"/> for a jump id or an unknown id.</summary>
    Friend Function WindowOf(pageId As String) As LandingWindow
        If Array.IndexOf(W1Pages, pageId) >= 0 Then Return LandingWindow.W1
        If Array.IndexOf(W2Pages, pageId) >= 0 Then Return LandingWindow.W2
        If Array.IndexOf(W3LocalPages, pageId) >= 0 OrElse pageId = W3RemotePage Then Return LandingWindow.W3
        If Array.IndexOf(W4Pages, pageId) >= 0 Then Return LandingWindow.W4
        If Array.IndexOf(W5Pages, pageId) >= 0 Then Return LandingWindow.W5
        Return LandingWindow.None
    End Function

    ''' <summary>The part of a page is in this install (the "absent" of R3 is decided by this first).</summary>
    Friend Function IsInstalled(pageId As String, facts As LandingFacts) As Boolean
        If facts Is Nothing Then Return False
        Select Case pageId
            Case "overview", "live", "startup", "help"
                Return True
            Case "folders", "phone", "internet", "network", "broadcasts", "offered-screen"
                Return Has(facts, PartSharing)
            Case "disks"
                Return Has(facts, PartSharing) AndAlso Has(facts, PartFileDo)
            Case "hosting"
                Return Has(facts, PartSharing) AndAlso Has(facts, PartService)
            Case "exchange-account", "exchange-publishing", "exchange-clipboard", "external-control", "drive"
                Return Has(facts, PartExchangeAccount)
            Case "scheduled", "scheduled-history"
                Return Has(facts, PartScheduling)
            Case Else
                Return WindowOf(pageId) = LandingWindow.W3 AndAlso (facts.LocalServer OrElse facts.RemoteGate)
        End Select
    End Function

    ''' <summary>The tree draws the page now (structure 2.3 <c>Availability</c>; W2 and W3: the part and the
    ''' window). <c>folders</c> is drawn with the gate shut: its designed off state is a page.</summary>
    Friend Function IsDrawn(pageId As String, facts As LandingFacts) As Boolean
        If Not IsInstalled(pageId, facts) Then Return False
        Select Case pageId
            Case "phone", "internet", "network", "disks", "hosting"
                Return facts.GateOpen
            Case "broadcasts"
                Return facts.GateOpen AndAlso facts.BroadcastsDrawn
            Case "exchange-publishing"
                Return facts.SignedIn AndAlso Has(facts, PartSharing) AndAlso facts.GateOpen
            Case "exchange-clipboard"
                Return facts.SignedIn OrElse facts.DriveSignedIn
            Case "external-control"
                ' WINDOW.md 0.21 section 2 items 6 and 9: External control always opens even when signed out, showing T1 guidance and T5 log.
                Return True
            Case "offered-screen"
                ' WINDOW.md 0.29 section 4b (FMSWIN-1438): local-only offered-folders screen opens even when signed out or with the sharing gate shut.
                Return True
            Case "live"
                Return facts.LiveOffered
            Case W3RemotePage
                Return facts.RemoteGate
            Case Else
                If Array.IndexOf(W3LocalPages, pageId) >= 0 Then Return facts.LocalServer
                Return True
        End Select
    End Function

    ''' <summary>Where <paramref name="request"/> lands with <paramref name="facts"/> (R1-R9 of structure 8.1,
    ''' the rows of 8.2, the substitutes of R3, the answers of 8.3 c).</summary>
    Friend Function Resolve(request As LandingRequest, facts As LandingFacts) As Landing
        If request Is Nothing Then Return New Landing()
        If facts Is Nothing Then facts = New LandingFacts()
        Dim landing As Landing = Route(request, facts)
        ' A verb is answered, never given a window, for a part this install does not have (8.2 rows 4-8,
        ' 8.3 c step 2); `show --page` is refused in RoutePage for a page that is not drawn too.
        If request.Source = LandingSource.Verb AndAlso landing.Answer = LandingAnswer.NotInstalled Then
            landing = Refused(LandingAnswer.NotInstalled)
        End If
        ' R5: the new page is selected; a draft on the page left stays there and its row is badged.
        If landing.Window = LandingWindow.W1 AndAlso Not String.IsNullOrEmpty(facts.PendingDraftPage) AndAlso
           landing.NodeId <> facts.PendingDraftPage Then
            landing.DraftBadge = facts.PendingDraftPage
        End If
        Return landing
    End Function

    Private Function Route(request As LandingRequest, facts As LandingFacts) As Landing
        Select Case request.Intent
            Case LandingIntent.Overview
                Dim plain As Landing = OnW1("overview")
                plain.WriteLanded = facts.FirstStartDue                ' R4: a plain open greets once
                Return plain

            Case LandingIntent.Page
                Return RoutePage(request, facts)

            Case LandingIntent.Share
                If Not Has(facts, PartSharing) Then Return OnOverview(LandingAnswer.NotInstalled)
                If Not facts.GateOpen Then Return Substitute(OnW1("folders"))
                Return OnW1("phone", "code")

            Case LandingIntent.Folder
                If Not Has(facts, PartSharing) Then Return OnOverview(LandingAnswer.NotInstalled)
                ' Gate shut: folders in its gate state; the proposal waits in the queue until the gate opens.
                If Not facts.GateOpen Then Return OnW1("folders")
                Dim onFolders As Landing = OnW1("folders")
                If facts.AlreadyShared Then
                    onFolders.SelectRow = If(request.Folder, "")
                Else
                    onFolders.Dialog = LandingDialog.FolderProposal
                    onFolders.DialogArg = If(request.Folder, "")
                End If
                Return onFolders

            Case LandingIntent.AddResource
                If Not Has(facts, PartSharing) Then Return OnOverview(LandingAnswer.NotInstalled)
                If Not facts.GateOpen Then Return OnW1("folders")      ' gate state, no dialog
                Return WithDialog(OnW1("folders"), LandingDialog.ResourceAdd, "")

            Case LandingIntent.AddResourceCamera
                If Not Has(facts, PartSharing) Then Return OnOverview(LandingAnswer.NotInstalled)
                ' The camera scan reads a phone code and needs no server feature: with the gate shut it opens over folders.
                If Not facts.GateOpen Then Return WithDialog(Substitute(OnW1("folders")), LandingDialog.CameraScan, "")
                Return WithDialog(OnW1("phone", "intake"), LandingDialog.CameraScan, "")

            Case LandingIntent.Scheduled, LandingIntent.ScheduledFolder, LandingIntent.ScheduledBackupFolder
                If Not Has(facts, PartScheduling) Then Return NoSecondWindow(request.Source)
                Dim w2 As New Landing With {.Window = LandingWindow.W2, .NodeId = "scheduled"}
                If request.Intent = LandingIntent.ScheduledBackupFolder Then
                    Return WithDialog(w2, LandingDialog.ScheduledBackupEditor, If(request.Folder, ""))
                End If
                If request.Intent = LandingIntent.ScheduledFolder Then
                    Return WithDialog(w2, LandingDialog.ScheduledEditor, If(request.Folder, ""))
                End If
                Return w2

            Case LandingIntent.Broadcasts, LandingIntent.BroadcastPath
                If Not Has(facts, PartSharing) Then Return OnOverview(LandingAnswer.NotInstalled)
                If Not IsDrawn("broadcasts", facts) Then Return BroadcastsNotDrawn(facts)
                Dim page As Landing = OnW1("broadcasts")
                If request.Intent = LandingIntent.BroadcastPath Then
                    Return WithDialog(page, LandingDialog.BroadcastCreate, If(request.Path, ""))
                End If
                Return page

            Case LandingIntent.Live
                If Not facts.LiveOffered Then Return OnOverview(LandingAnswer.NotDrawn)
                Return OnW1("live")

            Case LandingIntent.Exchange
                If facts.LocalServer Then Return New Landing With {.Window = LandingWindow.W3, .NodeId = "exchange"}
                If facts.RemoteGate Then Return New Landing With {.Window = LandingWindow.W3, .NodeId = W3RemotePage}
                Return OnOverview(LandingAnswer.NotInstalled)

            Case LandingIntent.Settings
                Dim last As String = If(facts.LastSettingsPage, "")
                Dim isSettings As Boolean = Array.IndexOf(SettingsPages, last) >= 0
                If isSettings AndAlso IsDrawn(last, facts) Then Return OnW1(last)
                Dim startup As Landing = OnW1("startup")
                startup.Substituted = isSettings AndAlso last <> "startup"
                Return startup

            Case LandingIntent.PlainStart
                If request.Silent Then Return New Landing()             ' not even the hint; landed is not written
                If facts.FirstStartDue Then
                    Dim greeting As Landing = OnW1("overview")
                    greeting.WriteLanded = True
                    Return greeting
                End If
                If facts.OpenWindowAtStart Then Return OnW1("overview")
                Return New Landing With {.TrayHint = True}

            Case Else
                Return New Landing()                                    ' NoWindow
        End Select
    End Function

    ''' <summary><c>show --page</c> (8.2 row 2, 8.3 c): a drawn page is opened; otherwise a verb is refused, a cold
    ''' start lands on <c>overview</c> with the answer, and any other source takes the substitute of R3.</summary>
    Private Function RoutePage(request As LandingRequest, facts As LandingFacts) As Landing
        Dim id As String = If(request.PageId, "")
        Select Case id
            Case "jump-scheduled"
                Return Route(New LandingRequest(LandingIntent.Scheduled, request.Source), facts)
            Case "jump-exchange"
                Return Route(New LandingRequest(LandingIntent.Exchange, request.Source), facts)
            Case "jump-main"
                Return OnW1("overview")
        End Select

        Dim window As LandingWindow = WindowOf(id)
        If window <> LandingWindow.None AndAlso IsDrawn(id, facts) Then
            Return New Landing With {.Window = window, .NodeId = id}
        End If
        Dim answer As LandingAnswer =
            If(window = LandingWindow.None OrElse IsInstalled(id, facts), LandingAnswer.NotDrawn, LandingAnswer.NotInstalled)

        Select Case request.Source
            Case LandingSource.Verb
                Return Refused(answer)                                  ' no window is raised
            Case LandingSource.ColdStart
                Return OnOverview(answer)                               ' a cold start cannot hand a refusal back
        End Select

        Select Case window
            Case LandingWindow.W1
                Return SubstituteOnW1(id, facts)
            Case LandingWindow.W2
                Return NoSecondWindow(request.Source)
            Case LandingWindow.W3
                If facts.LocalServer Then Return Substitute(New Landing With {.Window = LandingWindow.W3, .NodeId = "exchange", .Answer = LandingAnswer.NotDrawn})
                If facts.RemoteGate Then Return Substitute(New Landing With {.Window = LandingWindow.W3, .NodeId = W3RemotePage, .Answer = LandingAnswer.NotDrawn})
                Return OnOverview(LandingAnswer.NotInstalled)
            Case LandingWindow.W4, LandingWindow.W5
                Return OnOverview(LandingAnswer.NotInstalled)
            Case Else
                Return OnOverview(LandingAnswer.NotDrawn)
        End Select
    End Function

    ''' <summary>The substitutes table of R3 for a W1 page that is not drawn.</summary>
    Private Function SubstituteOnW1(pageId As String, facts As LandingFacts) As Landing
        Select Case pageId
            Case "folders", "phone", "internet", "network", "disks", "hosting", "broadcasts"
                If Not Has(facts, PartSharing) Then Return OnOverview(LandingAnswer.NotInstalled)
        End Select
        Select Case pageId
            Case "phone", "internet", "network"
                Return Substitute(OnW1("folders"))                      ' the gate: folders says it in its gate state
            Case "disks", "hosting"
                If Not facts.GateOpen Then Return Substitute(OnW1("folders"))
                Return OnOverview(LandingAnswer.NotInstalled)           ' FileDO hosting or the service host is not in this package
            Case "broadcasts"
                Return BroadcastsNotDrawn(facts)
            Case "exchange-account", "exchange-publishing", "exchange-clipboard", "external-control", "drive"
                If Not Has(facts, PartExchangeAccount) Then Return OnOverview(LandingAnswer.NotInstalled)
                If Not facts.SignedIn AndAlso Not facts.DriveSignedIn Then Return Substitute(OnW1("exchange-account"))   ' the signed-out state says it
                Dim account As Landing = Substitute(OnW1("exchange-account"))
                account.Answer = LandingAnswer.NotDrawn                 ' signed in, nothing to publish
                Return account
            Case Else
                Return OnOverview(LandingAnswer.NotDrawn)               ' live not offered
        End Select
    End Function

    ''' <summary><c>broadcasts</c> not drawn: <c>overview</c> with the snapshot's reason, else the plain answer.</summary>
    Private Function BroadcastsNotDrawn(facts As LandingFacts) As Landing
        Dim landing As Landing = OnOverview(LandingAnswer.NotDrawn)
        landing.Notice = If(facts.BroadcastsReason, "")
        Return landing
    End Function

    ''' <summary>A page of W2 without Scheduling: no W2; W1 <c>overview</c> only when a kit window asked.</summary>
    Private Function NoSecondWindow(source As LandingSource) As Landing
        If source = LandingSource.Window Then Return OnOverview(LandingAnswer.NotInstalled)
        Return Refused(LandingAnswer.NotInstalled)
    End Function

    Private Function OnW1(nodeId As String, Optional groupId As String = "") As Landing
        Return New Landing With {.Window = LandingWindow.W1, .NodeId = nodeId, .GroupId = groupId}
    End Function

    Private Function OnOverview(answer As LandingAnswer) As Landing
        Return New Landing With {.Window = LandingWindow.W1, .NodeId = "overview", .Answer = answer, .Substituted = True}
    End Function

    Private Function Refused(answer As LandingAnswer) As Landing
        Return New Landing With {.Answer = answer}
    End Function

    Private Function Substitute(landing As Landing) As Landing
        landing.Substituted = True
        Return landing
    End Function

    Private Function WithDialog(landing As Landing, dialog As LandingDialog, arg As String) As Landing
        landing.Dialog = dialog
        landing.DialogArg = arg
        Return landing
    End Function

    ''' <summary>Maps a cold-start <see cref="LaunchPlan"/> onto one <see cref="LandingRequest"/> in the priority
    ''' order of <see cref="LaunchPlan.ForwardPayload"/> (spec 10-G1, structure/sm-shell.md 8.5).</summary>
    Friend Function ColdStartRequest(plan As LaunchPlan) As LandingRequest
        If plan Is Nothing Then Return New LandingRequest(LandingIntent.PlainStart, LandingSource.ColdStart)
        If plan.ClipboardRequested Then
            Return New LandingRequest(LandingIntent.NoWindow, LandingSource.ColdStart)
        End If
        If (plan.CircleSwitchRequested OrElse plan.CircleNotifyRequested OrElse plan.CircleOpenDrivesRequested OrElse plan.CircleDeclineDrivesRequested OrElse plan.CircleSignOutRequested) AndAlso Not plan.WindowRequested Then
            Return New LandingRequest(LandingIntent.NoWindow, LandingSource.ColdStart)
        End If
        If Not String.IsNullOrEmpty(plan.Folder) Then
            Dim folderCmd As CompanionCommand = CompanionCommand.Parse(plan.Folder)
            If folderCmd.Kind = CompanionCommandKind.ShareFolder Then
                Return New LandingRequest(LandingIntent.Folder, LandingSource.ColdStart) With {.Folder = folderCmd.Folder}
            End If
        End If
        If plan.AddResourceCameraRequested Then
            Return New LandingRequest(LandingIntent.AddResourceCamera, LandingSource.ColdStart)
        End If
        If plan.AddResourceRequested Then
            Return New LandingRequest(LandingIntent.AddResource, LandingSource.ColdStart)
        End If
        If Not String.IsNullOrEmpty(plan.SchedulePayload) Then
            Dim schedCmd As CompanionCommand = CompanionCommand.Parse(plan.SchedulePayload)
            If schedCmd.Kind = CompanionCommandKind.ScheduleBackup Then
                If Not String.IsNullOrEmpty(schedCmd.TargetPath) Then
                    Return New LandingRequest(LandingIntent.ScheduledBackupFolder, LandingSource.ColdStart) With {.Folder = schedCmd.TargetPath}
                End If
                Return New LandingRequest(LandingIntent.Scheduled, LandingSource.ColdStart)
            End If
            If schedCmd.Kind = CompanionCommandKind.Schedule Then
                If Not String.IsNullOrEmpty(schedCmd.TargetPath) Then
                    Return New LandingRequest(LandingIntent.ScheduledFolder, LandingSource.ColdStart) With {.Folder = schedCmd.TargetPath}
                End If
                Return New LandingRequest(LandingIntent.Scheduled, LandingSource.ColdStart)
            End If
        End If
        If Not String.IsNullOrEmpty(plan.BroadcastPayload) Then
            Dim bcCmd As CompanionCommand = CompanionCommand.Parse(plan.BroadcastPayload)
            If bcCmd.Kind = CompanionCommandKind.Broadcast AndAlso Not String.IsNullOrEmpty(bcCmd.TargetPath) Then
                Return New LandingRequest(LandingIntent.BroadcastPath, LandingSource.ColdStart) With {.Path = bcCmd.TargetPath}
            End If
            Return New LandingRequest(LandingIntent.Broadcasts, LandingSource.ColdStart)
        End If
        If plan.ExchangeServerRequested Then
            Return New LandingRequest(LandingIntent.Exchange, LandingSource.ColdStart)
        End If
        If Not String.IsNullOrEmpty(plan.PageId) Then
            Return New LandingRequest(LandingIntent.Page, LandingSource.ColdStart) With {.PageId = plan.PageId}
        End If
        If plan.WindowRequested OrElse (plan.NoArguments AndAlso Not plan.SilentTray) Then
            Return New LandingRequest(LandingIntent.Overview, LandingSource.ColdStart)
        End If
        Return New LandingRequest(LandingIntent.PlainStart, LandingSource.ColdStart) With {.Silent = plan.SilentTray}
    End Function

    ''' <summary>Maps one validated wake <see cref="CompanionCommand"/> onto a <see cref="LandingRequest"/>
    ''' (structure/sm-shell.md 8.5 a).</summary>
    Friend Function FromCompanionCommand(command As CompanionCommand,
                                         Optional source As LandingSource = LandingSource.Marker) As LandingRequest
        If command Is Nothing Then Return New LandingRequest(LandingIntent.NoWindow, source)
        Select Case command.Kind
            Case CompanionCommandKind.ShowWindow
                Return New LandingRequest(LandingIntent.Overview, source)
            Case CompanionCommandKind.PlainStart
                Return New LandingRequest(LandingIntent.PlainStart, source)
            Case CompanionCommandKind.ShareFolder
                Return New LandingRequest(LandingIntent.Folder, source) With {.Folder = command.Folder}
            Case CompanionCommandKind.Broadcast
                If Not String.IsNullOrEmpty(command.TargetPath) Then
                    Return New LandingRequest(LandingIntent.BroadcastPath, source) With {.Path = command.TargetPath}
                End If
                Return New LandingRequest(LandingIntent.Broadcasts, source)
            Case CompanionCommandKind.Schedule
                If Not String.IsNullOrEmpty(command.TargetPath) Then
                    Return New LandingRequest(LandingIntent.ScheduledFolder, source) With {.Folder = command.TargetPath}
                End If
                Return New LandingRequest(LandingIntent.Scheduled, source)
            Case CompanionCommandKind.ScheduleBackup
                If Not String.IsNullOrEmpty(command.TargetPath) Then
                    Return New LandingRequest(LandingIntent.ScheduledBackupFolder, source) With {.Folder = command.TargetPath}
                End If
                Return New LandingRequest(LandingIntent.Scheduled, source)
            Case CompanionCommandKind.AddResource
                Return New LandingRequest(LandingIntent.AddResource, source)
            Case CompanionCommandKind.AddResourceCamera
                Return New LandingRequest(LandingIntent.AddResourceCamera, source)
            Case CompanionCommandKind.ExchangeServer
                Return New LandingRequest(LandingIntent.Exchange, source)
            Case Else
                Return New LandingRequest(LandingIntent.NoWindow, source)
        End Select
    End Function

    Private Function Has(facts As LandingFacts, part As String) As Boolean
        Return facts IsNot Nothing AndAlso facts.Installed IsNot Nothing AndAlso facts.Installed.Contains(part)
    End Function

End Module
