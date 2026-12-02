Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading.Tasks

''' <summary>Which access question the preflight asks.</summary>
Friend Enum FolderAccessQuestionKind
    ''' <summary>The shared folders themselves need a grant for the service (today's icon: Question).</summary>
    RootGrant = 0
    ''' <summary>Subfolders inside the shared folders need a grant (today's icon: Warning).</summary>
    SubtreeGrant = 1
End Enum

''' <summary>One access question of the preflight, with today's text verbatim (ticket FMSWIN-0400, slice 11-B1).
''' The caller draws it: the old window as its message box, the kit page as a D1 question.</summary>
Friend NotInheritable Class FolderAccessQuestion
    Friend Property Kind As FolderAccessQuestionKind
    ''' <summary>The prompt text with its folder list.</summary>
    Friend Property Prompt As String = ""
    ''' <summary>The folders the prompt lists.</summary>
    Friend Property Paths As String() = Array.Empty(Of String)()
End Class

''' <summary>
''' The access preflight for a folder set (ticket FMSWIN-0400, slice 11-B1; moved from the main window): first the
''' shared folders themselves, then everything inside them. A readable root says nothing about the tree below
''' it, which is how a phone came to receive an empty listing for a folder of 758 files while every check here
''' passed. The subtree walk is skipped when the person has just declined the first grant: one refusal is an
''' answer, asking again in the next breath is nagging. One instance per window: it remembers the folder set
''' whose subtrees were already walked and whether the served-folder offer was made.
''' </summary>
Friend NotInheritable Class FolderAccessPreflight

    Private ReadOnly _hint As Action(Of String)
    Private ReadOnly _alive As Func(Of Boolean)
    ''' <summary>The folder set whose SUBTREES have already been walked: the walk touches the disk, so
    ''' repeating it for an unchanged list would be a cost as well as a nag.</summary>
    Private _subtreeCheckedKey As String = ""
    ''' <summary>The served-folder grant offer is made once per process across the old window and the kit window (slice 11-H).</summary>
    Private Shared _grantOffered As Boolean

    ''' <param name="hint">Shows a one-line outcome (the window's hint line).</param>
    ''' <param name="alive">False once the owner closed: the preflight then stops after its background step.</param>
    Friend Sub New(hint As Action(Of String), alive As Func(Of Boolean))
        _hint = If(hint, Sub(s As String)
                         End Sub)
        _alive = If(alive, Function() True)
    End Sub

    ''' <summary>The whole preflight: roots first, then the subtrees unless the root grant was declined.</summary>
    Friend Async Function EnsureServiceAccessAsync(folders As List(Of ShareFolder),
                                                   ask As Func(Of FolderAccessQuestion, Task(Of Boolean))) As Task
        If Await EnsureRootAccessAsync(folders, ask) Then
            Await EnsureSubtreeAccessAsync(folders, ask)
        End If
    End Function

    ''' <summary>Returns False only when the person declined the question (or the owner closed).</summary>
    Friend Async Function EnsureRootAccessAsync(folders As List(Of ShareFolder),
                                                ask As Func(Of FolderAccessQuestion, Task(Of Boolean))) As Task(Of Boolean)
        Dim needy As List(Of ShareFolder) = FolderAccess.RootsNeedingGrant(folders)
        If needy.Count = 0 Then Return True
        If Not ServiceControl.CanManage() Then Return True

        Dim names As New List(Of String)()
        For Each r As ShareFolder In needy
            names.Add(If(r.hostPath, ""))
        Next
        Dim question As New FolderAccessQuestion With {
            .Kind = FolderAccessQuestionKind.RootGrant,
            .Prompt = HostingText.GrantNeededPrompt(String.Join(Environment.NewLine, names)),
            .Paths = names.ToArray()
        }
        If Not Await Asked(ask, question) Then
            _hint(HostingText.GrantDeclinedHint())
            Return False
        End If

        _hint(HostingText.GrantWorkingHint())
        ' Exactly the folders the prompt just listed, and no others: an elevated grant
        ' covers what the person approving it saw (ticket 054 H-09).
        Dim all As New List(Of String)()
        Dim readOnlyOnes As New List(Of String)()
        For Each r As ShareFolder In needy
            Dim host As String = If(r.hostPath, "")
            If host.Length = 0 Then Continue For
            all.Add(host)
            If r.readOnly Then readOnlyOnes.Add(host)
        Next

        Dim res As ServiceControl.ManageResult =
            Await Task.Run(Function() ServiceControl.Manage(ServiceControl.ManageAction.GrantRoots, all, readOnlyOnes))
        If Not _alive() Then Return False
        If res <> ServiceControl.ManageResult.Succeeded Then _hint(HostingText.ManageResultLine(res))
        Return True
    End Function

    ''' <summary>
    ''' Walks inside the shared folders and offers to repair the subdirectories the serving account cannot read.
    ''' The repair is an explicit ACE for the service account on each blocked folder, not "re-enable ACL
    ''' inheritance": the folders of the incident sat under directories with inheritance disabled, so restoring
    ''' it only brought back Everyone; a grant is scoped, recorded in the ledger and removed again on revoke.
    ''' Asked once per folder set.
    ''' </summary>
    Friend Async Function EnsureSubtreeAccessAsync(folders As List(Of ShareFolder),
                                                   ask As Func(Of FolderAccessQuestion, Task(Of Boolean))) As Task
        If folders Is Nothing OrElse folders.Count = 0 Then Return
        If Not ServiceControl.CanManage() Then Return

        Dim key As String = String.Join("|", folders.Select(Function(f) If(f?.hostPath, "")))
        If String.Equals(key, _subtreeCheckedKey, StringComparison.OrdinalIgnoreCase) Then Return
        _subtreeCheckedKey = key

        Dim scan As FolderAccess.SubtreeScan = Await Task.Run(Function() FolderAccess.ScanRoots(folders))
        If Not _alive() Then Return
        If scan Is Nothing OrElse scan.Grantable.Count = 0 Then
            ' Blocked by an explicit Deny only: reportable, but a grant cannot fix it, so
            ' it must not raise a UAC prompt that would change nothing.
            If scan IsNot Nothing AndAlso scan.Blocked.Count > 0 Then _hint(HostingText.SubtreeBlockedWarning(scan.Blocked.Count))
            Return
        End If

        Dim question As New FolderAccessQuestion With {
            .Kind = FolderAccessQuestionKind.SubtreeGrant,
            .Prompt = HostingText.SubtreeGrantPrompt(FolderListForPrompt(scan.Grantable)),
            .Paths = scan.Grantable.ToArray()
        }
        If Not Await Asked(ask, question) Then
            _hint(HostingText.SubtreeBlockedWarning(scan.Blocked.Count))
            Return
        End If

        _hint(HostingText.GrantWorkingHint())
        Dim readOnlyOnes As List(Of String) = BlockedReadOnlySubset(scan.Grantable, folders)
        Dim res As ServiceControl.ManageResult =
            Await Task.Run(Function() ServiceControl.Manage(ServiceControl.ManageAction.GrantRoots, scan.Grantable, readOnlyOnes))
        If Not _alive() Then Return
        _hint(If(res = ServiceControl.ManageResult.Succeeded, "", HostingText.ManageResultLine(res)))
    End Function

    ''' <summary>
    ''' Offers the grant for folders that are already being served without it - the state an installation lands
    ''' in when the service was registered by something that had no folder list to hand it, or when the offer at
    ''' folder-pick time was declined. Made once per window session. True when the offer ran (the caller then
    ''' repaints its status).
    ''' </summary>
    Friend Async Function OfferGrantForServedFoldersAsync(folders As List(Of ShareFolder), rootsWithoutAccess As Integer,
                                                          ask As Func(Of FolderAccessQuestion, Task(Of Boolean))) As Task(Of Boolean)
        If _grantOffered Then Return False
        If rootsWithoutAccess = 0 Then Return False
        _grantOffered = True
        Await EnsureServiceAccessAsync(folders, ask)
        Return _alive()
    End Function

    Private Shared Async Function Asked(ask As Func(Of FolderAccessQuestion, Task(Of Boolean)), question As FolderAccessQuestion) As Task(Of Boolean)
        If ask Is Nothing Then Return False
        Return Await ask(question)
    End Function

    ''' <summary>A prompt has to fit on screen: show the first few paths in full and count the rest. Truncating
    ''' each path instead would hide the very part that identifies the folder.</summary>
    Friend Shared Function FolderListForPrompt(paths As List(Of String)) As String
        Const shown As Integer = 12
        If paths.Count <= shown Then Return String.Join(Environment.NewLine, paths)
        Return String.Join(Environment.NewLine, paths.Take(shown)) & Environment.NewLine &
               HostingText.AndMore(paths.Count - shown)
    End Function

    ''' <summary>A blocked subfolder inherits the read/write level of the shared folder it sits under - granting it
    ''' more than its own root has would quietly widen what the service can do. The folder a path sits under is the
    ''' LONGEST shared folder that contains it, compared on a path boundary: a raw prefix match put "D:\Photos2\x"
    ''' under a writable "D:\Photos" listed first and granted it read/write (ticket 054 H-25).</summary>
    Friend Shared Function BlockedReadOnlySubset(blocked As List(Of String), folders As List(Of ShareFolder)) As List(Of String)
        Dim result As New List(Of String)()
        For Each blockedPath As String In blocked
            Dim owner As ShareFolder = Nothing
            Dim ownerLength As Integer = -1
            For Each f As ShareFolder In folders
                If f Is Nothing OrElse String.IsNullOrEmpty(f.hostPath) Then Continue For
                Dim root As String = f.hostPath.TrimEnd("\"c)
                Dim inside As Boolean = String.Equals(blockedPath.TrimEnd("\"c), root, StringComparison.OrdinalIgnoreCase) OrElse
                                        blockedPath.StartsWith(root & "\", StringComparison.OrdinalIgnoreCase)
                If inside AndAlso root.Length > ownerLength Then
                    owner = f
                    ownerLength = root.Length
                End If
            Next
            If owner IsNot Nothing AndAlso owner.readOnly Then result.Add(blockedPath)
        Next
        Return result
    End Function

End Class
