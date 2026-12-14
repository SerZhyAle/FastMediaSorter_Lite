Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading
Imports System.Threading.Tasks

''' <summary>One row of the shared-folder list (ticket FMSWIN-0400, slice 11-A1). Pure data.</summary>
Friend NotInheritable Class FolderRow
    Friend Property HostPath As String = ""
    Friend Property Name As String = ""
    Friend Property Params As ShareRootParams
    Friend Property Served As Boolean
    Friend Property ServiceBlocked As Boolean
    Friend Property NetworkInService As Boolean

    ''' <summary>Value equality over all six members; the path compares ordinal ignore case, the parameters
    ''' by their stored JSON.</summary>
    Friend Shared Function SameAs(a As FolderRow, b As FolderRow) As Boolean
        If a Is b Then Return True
        If a Is Nothing OrElse b Is Nothing Then Return False
        Return String.Equals(a.HostPath, b.HostPath, StringComparison.OrdinalIgnoreCase) AndAlso
               String.Equals(a.Name, b.Name, StringComparison.Ordinal) AndAlso
               a.Served = b.Served AndAlso a.ServiceBlocked = b.ServiceBlocked AndAlso
               a.NetworkInService = b.NetworkInService AndAlso
               String.Equals(ParamsText(a.Params), ParamsText(b.Params), StringComparison.Ordinal)
    End Function

    Private Shared Function ParamsText(p As ShareRootParams) As String
        If p Is Nothing Then Return ""
        Return System.Text.Json.JsonSerializer.Serialize(p)
    End Function
End Class

''' <summary>Builds the rows of the shared-folder list from the worker's roots and the folders the person keeps
''' in the list without serving them (ticket FMSWIN-0400, slice 11-A1; DS-1).</summary>
Friend NotInheritable Class FolderListSource

    Private ReadOnly _roots As Func(Of List(Of ShareFolder))

    ''' <param name="roots">The worker's roots of the last status the caller holds (Nothing = none known).</param>
    Friend Sub New(roots As Func(Of List(Of ShareFolder)))
        _roots = roots
    End Sub

    ''' <summary>The served roots first (an empty host path and a root of another owner are skipped), then every
    ''' stored path that is not among them as an unserved row. Flags come from the two sets.</summary>
    Friend Shared Function Merge(roots As List(Of ShareFolder), storedPaths As IEnumerable(Of String),
                                 blocked As HashSet(Of String), network As HashSet(Of String)) As List(Of FolderRow)
        Return Merge(roots, storedPaths, blocked, network, AddressOf ShareRootParamsStore.GetFor)
    End Function

    ''' <summary>The same merge with the parameter source given (the facts pass one that never reads the hive).</summary>
    Friend Shared Function Merge(roots As List(Of ShareFolder), storedPaths As IEnumerable(Of String),
                                 blocked As HashSet(Of String), network As HashSet(Of String),
                                 paramsFor As Func(Of String, ShareRootParams)) As List(Of FolderRow)
        Dim rows As New List(Of FolderRow)()
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        If roots IsNot Nothing Then
            For Each r As ShareFolder In roots
                If r Is Nothing OrElse Not r.IsFmsOwned Then Continue For
                Dim host As String = If(r.hostPath, "")
                If host.Length = 0 OrElse Not seen.Add(host) Then Continue For
                Dim prm As ShareRootParams = If(paramsFor(host), New ShareRootParams())
                ' Saved "Name on phone" overrides the worker's root name for display while the worker root stays unchanged (FMSWIN-0807).
                Dim label As String = If(prm.Label, "").Trim()
                Dim shown As String = If(label.Length > 0, label, If(String.IsNullOrEmpty(r.name), FolderText.DisplayName(host), r.name))
                rows.Add(NewRow(host, shown, prm, True, blocked, network))
            Next
        End If
        If storedPaths IsNot Nothing Then
            For Each stored As String In storedPaths
                If String.IsNullOrEmpty(stored) OrElse Not seen.Add(stored) Then Continue For
                Dim prm As ShareRootParams = If(paramsFor(stored), New ShareRootParams())
                ' An unserved folder has no worker name: the stored label, else the folder's own name (AddShareRow).
                Dim label As String = If(prm.Label, "").Trim()
                Dim shown As String = If(label.Length > 0, label, FolderText.DisplayName(stored))
                rows.Add(NewRow(stored, shown, prm, False, blocked, network))
            Next
        End If
        Return rows
    End Function

    Private Shared Function NewRow(host As String, shown As String, prm As ShareRootParams, served As Boolean,
                                   blocked As HashSet(Of String), network As HashSet(Of String)) As FolderRow
        Return New FolderRow With {
            .HostPath = host,
            .Name = shown,
            .Params = prm,
            .Served = served,
            .ServiceBlocked = blocked IsNot Nothing AndAlso blocked.Contains(host),
            .NetworkInService = network IsNot Nothing AndAlso network.Contains(host)
        }
    End Function

    ''' <summary>The rows from the last roots, the known-folders list and the service access scan, off the
    ''' calling thread (the access scan reads folder ACLs).</summary>
    Friend Function Load(ct As CancellationToken) As Task(Of IReadOnlyList(Of FolderRow))
        Return Task.Run(Function() As IReadOnlyList(Of FolderRow)
                            ct.ThrowIfCancellationRequested()
                            Dim roots As List(Of ShareFolder) = If(_roots Is Nothing, Nothing, _roots.Invoke())
                            Dim fms As List(Of ShareFolder) = ShareController.FmsFoldersOnly(If(roots, New List(Of ShareFolder)()))
                            Dim blocked As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
                            For Each r As ShareFolder In FolderAccess.RootsNeedingGrant(fms)
                                blocked.Add(If(r.hostPath, ""))
                            Next
                            ct.ThrowIfCancellationRequested()
                            Dim network As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
                            For Each r As ShareFolder In FolderAccess.NetworkRootsInServerMode(fms)
                                network.Add(If(r.hostPath, ""))
                            Next
                            Return Merge(roots, ShareKnownFolders.All(), blocked, network)
                        End Function, ct)
    End Function

End Class
