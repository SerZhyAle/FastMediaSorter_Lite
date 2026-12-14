Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>The end of one folder command (ticket FMSWIN-0400, slice 11-B2).</summary>
Friend NotInheritable Class FolderCommandResult
    ''' <summary>The change was made; False = refused or not reached, nothing after the refusal changed.</summary>
    Friend Property Done As Boolean
    ''' <summary>The words of a refusal for the caller to show ("" = none).</summary>
    Friend Property Refusal As String = ""
    ''' <summary>The serve step that followed (Nothing when none ran).</summary>
    Friend Property Outcome As ServeOutcome
    ''' <summary>The serve step of an add failed: the folder is in the list and is not served.</summary>
    Friend Property ApplyFailed As Boolean
    ''' <summary>The added folder is a network folder the Windows service cannot serve (D1 5.6 row 13).</summary>
    Friend Property NetworkFolder As Boolean
End Class

''' <summary>Where the folder commands keep their state: the per-folder parameters, the served set and the known
''' folders (DS-1). The facts pass an in-memory one; the program passes <see cref="RegistryFolderStore"/>.</summary>
Friend Interface IFolderStore
    Function GetParams(path As String) As ShareRootParams
    Function TrySetParams(path As String, p As ShareRootParams) As Boolean
    Sub RemoveParams(path As String)
    Function Served() As IReadOnlyList(Of String)
    Function Known() As IReadOnlyList(Of String)
    Sub AddKnown(path As String)
    Sub RemoveKnown(path As String)
End Interface

''' <summary>The program's store: <see cref="ShareRootParamsStore"/>, the served set of the caller (by default the
''' FMS-owned roots of the last worker status) and <see cref="ShareKnownFolders"/>.</summary>
Friend NotInheritable Class RegistryFolderStore
    Implements IFolderStore

    Private ReadOnly _served As Func(Of IReadOnlyList(Of String))

    Friend Sub New()
        Me.New(Function() ShareServing.FmsHostsOf(ShareServing.Current.LastStatus))
    End Sub

    ''' <param name="served">The caller's served set (the old window passes the folders of its list).</param>
    Friend Sub New(served As Func(Of IReadOnlyList(Of String)))
        _served = served
    End Sub

    Public Function GetParams(path As String) As ShareRootParams Implements IFolderStore.GetParams
        Return ShareRootParamsStore.GetFor(path)
    End Function

    Public Function TrySetParams(path As String, p As ShareRootParams) As Boolean Implements IFolderStore.TrySetParams
        Return ShareRootParamsStore.TrySetFor(path, p)
    End Function

    Public Sub RemoveParams(path As String) Implements IFolderStore.RemoveParams
        ShareRootParamsStore.RemoveFor(path)
    End Sub

    Public Function Served() As IReadOnlyList(Of String) Implements IFolderStore.Served
        Dim list As IReadOnlyList(Of String) = If(_served Is Nothing, Nothing, _served.Invoke())
        If list Is Nothing Then Return Array.Empty(Of String)()
        Return list
    End Function

    Public Function Known() As IReadOnlyList(Of String) Implements IFolderStore.Known
        Return ShareKnownFolders.All()
    End Function

    ' A known list that cannot be written never stops serving, as the parameter store's own save.
    Public Sub AddKnown(path As String) Implements IFolderStore.AddKnown
        Try
            ShareKnownFolders.Add(path)
        Catch
        End Try
    End Sub

    Public Sub RemoveKnown(path As String) Implements IFolderStore.RemoveKnown
        Try
            ' Written only when the folder is there: an add, a tick or a removal of any other folder leaves the hive alone.
            If ShareKnownFolders.All().Any(Function(k) String.Equals(k, path, StringComparison.OrdinalIgnoreCase)) Then ShareKnownFolders.Remove(path)
        Catch
        End Try
    End Sub
End Class

''' <summary>
''' Add, remove, tick, edit-save and the add of a requested folder, as plain commands over a store and a serve step
''' (ticket FMSWIN-0400, slice 11-B2), so the old window and the kit pages change the list the same way. The
''' known-folders list (DS-1) is written here and nowhere else: an unticked folder joins it, a ticked, added or
''' removed one leaves it.
''' </summary>
Friend NotInheritable Class FolderCommands

    Private ReadOnly _store As IFolderStore
    Private ReadOnly _apply As Func(Of IEnumerable(Of String), Boolean, Task(Of ServeOutcome))
    Private ReadOnly _serving As ShareServing
    Private ReadOnly _networkFolder As Func(Of String, Boolean)
    Private ReadOnly _notifyPublished As Action

    ''' <summary>The program's commands: the registry store and <see cref="ShareServing.Current"/>, every apply
    ''' asking <paramref name="ask"/> for the access grant.</summary>
    Friend Sub New(ask As Func(Of FolderAccessQuestion, Task(Of Boolean)))
        Me.New(New RegistryFolderStore(),
               Function(served As IEnumerable(Of String), startServing As Boolean) ShareServing.Current.ApplyAsync(served, startServing, ask),
               ShareServing.Current, AddressOf IsNetworkFolderInService, AddressOf NotifyExchangePublisher)
    End Sub

    ''' <param name="store">Where parameters, the served set and the known folders live.</param>
    ''' <param name="apply">The serve step: the served set after the change and whether serving starts.</param>
    ''' <param name="serving">The holder of the "PIN cleared" memory and the last status (Nothing = the process's).</param>
    ''' <param name="networkFolder">The network-folder check of an add (Nothing = never a network folder).</param>
    ''' <param name="notifyPublished">Notifies the exchange publisher when a served folder's display label changed without re-applying the worker.</param>
    Friend Sub New(store As IFolderStore, apply As Func(Of IEnumerable(Of String), Boolean, Task(Of ServeOutcome)),
                   Optional serving As ShareServing = Nothing, Optional networkFolder As Func(Of String, Boolean) = Nothing,
                   Optional notifyPublished As Action = Nothing)
        _store = store
        _apply = apply
        _serving = If(serving, ShareServing.Current)
        _networkFolder = networkFolder
        _notifyPublished = notifyPublished
    End Sub

    Private Shared Sub NotifyExchangePublisher()
        Dim pub As ExchangePublisher = ExchangeDeviceHost.Current?.Publisher
        If pub IsNot Nothing Then
            Dim unused As Task = pub.ApplyNowAsync(CancellationToken.None)
        End If
    End Sub

    ''' <summary>True when the Windows service hosts sharing and <paramref name="path"/> is a network folder it
    ''' cannot read.</summary>
    Friend Shared Function IsNetworkFolderInService(path As String) As Boolean
        Return FolderAccess.NetworkRootsInServerMode({New ShareFolder With {.hostPath = path}}).Count > 0
    End Function

    ''' <summary>Adds a folder with its parameters; serving starts when the server features are on.</summary>
    Friend Function AddAsync(path As String, params As ShareRootParams) As Task(Of FolderCommandResult)
        Return AddAsync(path, params, ServerFeatures.IsEnabled())
    End Function

    ''' <summary>Adds a folder: a duplicate is refused, then the parameters are stored (a store failure refuses before
    ''' any other change), the folder leaves the known list and joins the served set, and the list is applied. A failed
    ''' apply leaves the folder in the list (<see cref="FolderCommandResult.ApplyFailed"/>).</summary>
    ''' <param name="beforeApply">The caller's own step between the stored parameters and the worker (the old window
    ''' adds its row there); False stops the add before the apply.</param>
    Friend Async Function AddAsync(path As String, params As ShareRootParams, startServing As Boolean,
                                   Optional beforeApply As Func(Of Boolean) = Nothing) As Task(Of FolderCommandResult)
        If String.IsNullOrWhiteSpace(path) Then Return New FolderCommandResult()
        If Contains(_store.Served(), path) Then
            Return New FolderCommandResult With {.Refusal = Localization.T("Эта папка уже в списке.")}
        End If
        ' User-approved atomic boundary: no row or worker change before the parameters are stored.
        If Not _store.TrySetParams(path, params) Then Return New FolderCommandResult()
        _store.RemoveKnown(path)
        Dim served As List(Of String) = Including(_store.Served(), path)
        If beforeApply IsNot Nothing AndAlso Not beforeApply.Invoke() Then Return New FolderCommandResult()
        Dim result As New FolderCommandResult With {.Done = True}
        Try
            result.Outcome = Await _apply(served, startServing)
        Catch
            ' The folder is in the list. Retrying the add would duplicate the act; repair through its settings.
            result.ApplyFailed = True
        End Try
        result.NetworkFolder = _networkFolder IsNot Nothing AndAlso _networkFolder.Invoke(path)
        Return result
    End Function

    ''' <summary>Removes a folder: its parameters and its known-list entry go, then the rest is applied (the question
    ''' is the caller's).</summary>
    Friend Async Function RemoveAsync(path As String, Optional beforeApply As Func(Of Boolean) = Nothing) As Task(Of FolderCommandResult)
        If Not String.IsNullOrEmpty(path) Then
            _store.RemoveParams(path)
            _store.RemoveKnown(path)
        End If
        Dim served As List(Of String) = Excluding(_store.Served(), path)
        If beforeApply IsNot Nothing AndAlso Not beforeApply.Invoke() Then Return New FolderCommandResult()
        Return New FolderCommandResult With {.Done = True, .Outcome = Await _apply(served, True)}
    End Function

    ''' <summary>Ticks or unticks a folder (DS-1: the parameters stay either way). An unticked folder joins the known
    ''' list before the apply; a ticked one leaves it.</summary>
    Friend Async Function SetServedAsync(path As String, served As Boolean) As Task(Of FolderCommandResult)
        Dim nextServed As List(Of String)
        If served Then
            If Not String.IsNullOrEmpty(path) Then _store.RemoveKnown(path)
            nextServed = Including(_store.Served(), path)
        Else
            If Not String.IsNullOrEmpty(path) Then _store.AddKnown(path)
            nextServed = Excluding(_store.Served(), path)
        End If
        Return New FolderCommandResult With {.Done = True, .Outcome = Await _apply(nextServed, True)}
    End Function

    ''' <summary>The edit-save rule (structure sm-folders 5.1): the parameters are stored, the "PIN cleared" memory
    ''' follows the PIN, and a served folder of a running server is applied again when its writability or PIN
    ''' changed.</summary>
    Friend Async Function SaveParamsAsync(path As String, before As ShareRootParams, after As ShareRootParams) As Task(Of FolderCommandResult)
        If String.IsNullOrEmpty(path) OrElse after Is Nothing Then Return New FolderCommandResult()
        If Not _store.TrySetParams(path, after) Then Return New FolderCommandResult()
        Dim pinBefore As String = If(before?.AccessPin, "")
        Dim pinAfter As String = If(after.AccessPin, "")
        If pinAfter.Length > 0 AndAlso String.Equals(_serving.PinClearedHost, path, StringComparison.OrdinalIgnoreCase) Then _serving.PinClearedHost = Nothing
        If pinBefore.Length > 0 AndAlso pinAfter.Length = 0 Then _serving.PinClearedHost = path
        Dim result As New FolderCommandResult With {.Done = True}
        Dim changed As Boolean = before Is Nothing OrElse before.IsWritable() <> after.IsWritable() OrElse
                                 Not String.Equals(pinBefore, pinAfter, StringComparison.Ordinal)
        Dim labelBefore As String = If(before?.Label, "").Trim()
        Dim labelAfter As String = If(after.Label, "").Trim()
        Dim labelChanged As Boolean = before Is Nothing OrElse Not String.Equals(labelBefore, labelAfter, StringComparison.Ordinal)
        Dim runs As Boolean = _serving.LastStatus IsNot Nothing AndAlso _serving.LastStatus.Running
        Dim served As IReadOnlyList(Of String) = _store.Served()
        If runs AndAlso Contains(served, path) Then
            If changed Then
                result.Outcome = Await _apply(served, True)
            ElseIf labelChanged Then
                _notifyPublished?.Invoke()
            End If
        End If
        Return result
    End Function

    ''' <summary>Adds a folder another program asked for, with no dialog: its stored parameters, else the all-files
    ''' profile a new folder starts with; then the list is applied. A folder already served is left alone.</summary>
    Friend Async Function AddFromProposalAsync(path As String, Optional beforeApply As Func(Of Boolean) = Nothing) As Task(Of FolderCommandResult)
        If String.IsNullOrWhiteSpace(path) OrElse Contains(_store.Served(), path) Then Return New FolderCommandResult()
        Dim prm As ShareRootParams = If(_store.GetParams(path), New ShareRootParams())
        If prm.IsDefault() Then
            prm.Profile = "all_files"
            _store.TrySetParams(path, prm)
        End If
        _store.RemoveKnown(path)
        Dim served As List(Of String) = Including(_store.Served(), path)
        If beforeApply IsNot Nothing AndAlso Not beforeApply.Invoke() Then Return New FolderCommandResult()
        Return New FolderCommandResult With {.Done = True, .Outcome = Await _apply(served, True)}
    End Function

    Private Shared Function Contains(list As IReadOnlyList(Of String), path As String) As Boolean
        Return list IsNot Nothing AndAlso list.Any(Function(p) String.Equals(p, path, StringComparison.OrdinalIgnoreCase))
    End Function

    ''' <summary>The list with the path last (once).</summary>
    Private Shared Function Including(list As IReadOnlyList(Of String), path As String) As List(Of String)
        Dim result As List(Of String) = Excluding(list, path)
        If Not String.IsNullOrEmpty(path) Then result.Add(path)
        Return result
    End Function

    ''' <summary>The list without the path and without empty entries.</summary>
    Private Shared Function Excluding(list As IReadOnlyList(Of String), path As String) As List(Of String)
        Dim result As New List(Of String)()
        If list Is Nothing Then Return result
        For Each p As String In list
            If String.IsNullOrEmpty(p) OrElse String.Equals(p, path, StringComparison.OrdinalIgnoreCase) Then Continue For
            result.Add(p)
        Next
        Return result
    End Function

End Class
