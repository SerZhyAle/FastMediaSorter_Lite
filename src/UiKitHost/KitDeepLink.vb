#If Not NETFRAMEWORK Then
Option Strict On
Option Explicit On

Imports System.Collections.Generic
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

''' <summary>What a node id given on a command line resolves to (FMSWIN-0393 stage 30, slices 30-A and 30-B).</summary>
Friend Enum DeepLinkOutcome
    Unknown = 0    ' no window of the catalog has this id, current or retired -> exit 10
    Absent = 1     ' the id exists, but its part is not in this installed set
    Found = 2
End Enum

Friend NotInheritable Class DeepLinkTarget
    Friend Property Outcome As DeepLinkOutcome
    Friend Property Window As WindowSpec       ' Nothing unless Found
    Friend Property PageId As String           ' Nothing for a jump row: the target opens on its first page
    ''' <summary>The group part of a retired "page/group" alias value (structure/v-settings-a.md 1.6): the row the page
    ''' reveals when the command names none. Nothing for every other id.</summary>
    Friend Property GroupId As String
End Class

''' <summary>Resolves a node id given on a command line to the kit window and page that hold it. Pure: reads the
''' catalog and the installed set, opens nothing. KitWindows.Open falls back silently for an absent page (KIT 3.1);
''' the command line resolves first so that it can answer instead of landing silently.</summary>
Friend NotInheritable Class KitDeepLink

    Private Sub New()
    End Sub

    ''' <summary>windowId Nothing = every window of the catalog (the Share Manager); "settings" = that window only
    ''' (the viewer's settings open).</summary>
    Friend Shared Function Resolve(catalog As KitCatalog, nodeId As String, parts As IInstalledParts,
                                   Optional windowId As String = Nothing) As DeepLinkTarget
        If catalog Is Nothing Then Throw New ArgumentNullException(NameOf(catalog))
        If parts Is Nothing Then Throw New ArgumentNullException(NameOf(parts))
        If String.IsNullOrEmpty(nodeId) Then Return Answer(DeepLinkOutcome.Unknown)

        Dim sawAbsent As Boolean = False
        For Each window As WindowSpec In WindowsToSearch(catalog, windowId)
            Dim groupId As String = Nothing
            Dim id As String = MapAlias(window, nodeId, groupId)
            For Each hit As DrawnEntry In Entries(window, parts)
                If Not String.Equals(hit.Entry.Id, id, StringComparison.OrdinalIgnoreCase) Then Continue For
                If hit.Absent Then
                    sawAbsent = True     ' the same id may be drawn in another window (jump-main of W2 and W3)
                    Exit For
                End If
                Dim page As PageNode = TryCast(hit.Entry, PageNode)
                If page IsNot Nothing Then
                    Return New DeepLinkTarget With {.Outcome = DeepLinkOutcome.Found, .Window = window, .PageId = page.Id,
                                                    .GroupId = groupId}
                End If
                Dim jump As JumpNode = TryCast(hit.Entry, JumpNode)
                Dim target As WindowSpec = If(jump IsNot Nothing, catalog.Find(jump.TargetWindow), Nothing)
                If target IsNot Nothing Then
                    Return New DeepLinkTarget With {.Outcome = DeepLinkOutcome.Found, .Window = target}
                End If
                Exit For
            Next
        Next
        Return Answer(If(sawAbsent, DeepLinkOutcome.Absent, DeepLinkOutcome.Unknown))
    End Function

    ''' <summary>The ids Resolve answers Found for, in tree order, each once: what an "unknown id" reply lists.</summary>
    Friend Shared Function DrawnPageIds(catalog As KitCatalog, parts As IInstalledParts,
                                        Optional windowId As String = Nothing) As IReadOnlyList(Of String)
        If catalog Is Nothing Then Throw New ArgumentNullException(NameOf(catalog))
        If parts Is Nothing Then Throw New ArgumentNullException(NameOf(parts))
        Dim ids As New List(Of String)()
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each window As WindowSpec In WindowsToSearch(catalog, windowId)
            For Each hit As DrawnEntry In Entries(window, parts)
                If hit.Absent Then Continue For
                If TypeOf hit.Entry Is PageNode OrElse TypeOf hit.Entry Is JumpNode Then
                    If seen.Add(hit.Entry.Id) Then ids.Add(hit.Entry.Id)
                End If
            Next
        Next
        Return ids
    End Function

    Private Structure DrawnEntry
        Friend Entry As NavEntry
        Friend Absent As Boolean
    End Structure

    Private Shared Function Answer(value As DeepLinkOutcome) As DeepLinkTarget
        Return New DeepLinkTarget With {.Outcome = value}
    End Function

    Private Shared Function WindowsToSearch(catalog As KitCatalog, windowId As String) As IEnumerable(Of WindowSpec)
        Dim found As New List(Of WindowSpec)()
        If windowId IsNot Nothing Then
            Dim one As WindowSpec = catalog.Find(windowId)
            If one IsNot Nothing Then found.Add(one)
            Return found
        End If
        For Each w As WindowSpec In catalog.Windows
            If w IsNot Nothing Then found.Add(w)
        Next
        Return found
    End Function

    ''' <summary>One hop through WindowSpec.Aliases, keys compared without case. A "page/group" value is split: the page
    ''' is what the tree is searched for, the group goes to groupId.</summary>
    Private Shared Function MapAlias(window As WindowSpec, nodeId As String, ByRef groupId As String) As String
        groupId = Nothing
        If window.Aliases Is Nothing Then Return nodeId
        For Each pair As KeyValuePair(Of String, String) In window.Aliases
            If Not String.Equals(pair.Key, nodeId, StringComparison.OrdinalIgnoreCase) Then Continue For
            If String.IsNullOrEmpty(pair.Value) Then Return nodeId
            Dim slash As Integer = pair.Value.IndexOf("/"c)
            If slash < 0 Then Return pair.Value
            Dim groupPart As String = pair.Value.Substring(slash + 1)
            If groupPart.Length > 0 Then groupId = groupPart
            Return pair.Value.Substring(0, slash)
        Next
        Return nodeId
    End Function

    ''' <summary>Every entry of the window's tree in tree order, children one level under their page (M2), with its
    ''' state (KIT 2.9): absent when its part is not installed or its availability says Absent; a child is absent
    ''' when its parent is. Off, Broken and Restricted are drawn (the page shows its state strip).</summary>
    Private Shared Iterator Function Entries(window As WindowSpec, parts As IInstalledParts) As IEnumerable(Of DrawnEntry)
        If window.Tree Is Nothing Then Return
        Dim tree As NavTree = window.Tree.Invoke()
        If tree Is Nothing OrElse tree.Sections Is Nothing Then Return
        For Each section As NavSection In tree.Sections
            If section Is Nothing OrElse section.Entries Is Nothing Then Continue For
            For Each entry As NavEntry In section.Entries
                If entry Is Nothing Then Continue For
                Dim absent As Boolean = IsAbsent(entry, parts)
                Yield New DrawnEntry With {.Entry = entry, .Absent = absent}
                Dim page As PageNode = TryCast(entry, PageNode)
                If page Is Nothing OrElse page.Children Is Nothing Then Continue For
                For Each child As PageNode In page.Children
                    If child Is Nothing Then Continue For
                    Yield New DrawnEntry With {.Entry = child, .Absent = absent OrElse IsAbsent(child, parts)}
                Next
            Next
        Next
    End Function

    Private Shared Function IsAbsent(entry As NavEntry, parts As IInstalledParts) As Boolean
        If entry.Part IsNot Nothing AndAlso Not parts.Has(entry.Part) Then Return True
        If entry.Availability IsNot Nothing Then
            Dim state As Availability = entry.Availability.Invoke()
            If state IsNot Nothing AndAlso state.State = PartState.Absent Then Return True
        End If
        Return False
    End Function

End Class
#End If
