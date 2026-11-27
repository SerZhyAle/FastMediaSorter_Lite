#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq

' FMSWIN-0393 specs/21 slice 21-A3 (structure 15 items 6 and 9): the row source of the resource list and the record
' of what the person changed while the Settings window was up. Moved from Resource_List_Panel.vb (LoadResources,
' Refill, ClearShownNotices, the injectable world) and Table_Form.ModernLayout.vb (the subscription and the two
' properties). Pure: no control, no window. The one member that names Main_Form, Live(), is the second half of this
' Partial class in ResourceListSourceLive.vb, which Lite.Tests does not link (it does not link Main_Form).

''' <summary>One row of the resource list: the descriptor and the text of each cell. Filled by
''' <see cref="ResourceListSource.Load"/> through <see cref="ResourceRowText"/>; the key of a row is
''' <c>Descriptor.Id</c>. No password or PIN is a member.</summary>
Friend NotInheritable Class ResourceRow

    ''' <param name="state">The attached resource's state as the "My devices" list knows it, or Nothing.</param>
    Friend Sub New(descriptor As ResourceDescriptor, state As ExchangeResourceState?)
        If descriptor Is Nothing Then Throw New ArgumentNullException(NameOf(descriptor))
        Me.Descriptor = descriptor
        TypeText = ResourceRowText.TypeTextOf(descriptor, state)
        AddressText = ResourceRowText.AddressTextOf(descriptor)
        AccessText = ResourceRowText.AccessOf(descriptor)
        HasPassword = ResourceRowText.HasStoredPassword(descriptor)
        IsManaged = WorkerShares.IsManaged(descriptor)
        IsManagedDisk = WorkerShares.IsManagedDisk(descriptor)
        IsExchange = ResourceOrigin.IsExchange(descriptor)
        IsDrive = descriptor.Kind = ResourceKind.Drive
    End Sub

    Friend ReadOnly Property Descriptor As ResourceDescriptor
    Friend ReadOnly Property TypeText As String
    Friend ReadOnly Property AddressText As String
    Friend ReadOnly Property AccessText As String
    ''' <summary>A password is stored under the descriptor's handle (the tick of the access column).</summary>
    Friend ReadOnly Property HasPassword As Boolean
    ''' <summary>A share or a FileDO disk of this computer (a mirror row): never persisted, edited or removed here.</summary>
    Friend ReadOnly Property IsManaged As Boolean
    Friend ReadOnly Property IsManagedDisk As Boolean
    Friend ReadOnly Property IsExchange As Boolean
    Friend ReadOnly Property IsDrive As Boolean

End Class

''' <summary>
''' The list's source: the user's registered resources plus the local SFTP server's shares as mirror rows
''' (<see cref="WorkerShares"/>). The real hive keeps its own recovery path (<see cref="ResourceRegistry.Load"/>);
''' an injected reader is the tests' in-memory registry, and an injected share source the tests' share list - a
''' custom hive must never make the source read the machine's real shares. Constructed with the world it reads and
''' writes (the same injectables the old panel took); <c>Live()</c> builds the real one.
''' </summary>
Friend NotInheritable Partial Class ResourceListSource

    Private ReadOnly hiveRead As Func(Of String, String)
    Private ReadOnly hiveWrite As Action(Of String, String)
    Private ReadOnly secretStore As IResourceSecretStore
    Private ReadOnly customStore As Boolean
    Private ReadOnly managedShareSource As Func(Of IEnumerable(Of ResourceDescriptor))
    Private ReadOnly shareInstalledSource As Func(Of Boolean)
    Private ReadOnly exchangeStateSource As Func(Of ResourceDescriptor, ExchangeResourceState?)

    ''' <param name="shareInstalledProbe">"Is the Share Manager installed": the mirror is read only while it answers
    ''' True (a stale shares.json left by an uninstall paints no row). Nothing = no guard. A probe that throws
    ''' answers False.</param>
    ''' <param name="exchangeStateOf">The state of an attached resource for the type text; Nothing = no state text.</param>
    Friend Sub New(Optional readValue As Func(Of String, String) = Nothing,
                   Optional writeValue As Action(Of String, String) = Nothing,
                   Optional secretStore As IResourceSecretStore = Nothing,
                   Optional managedShares As Func(Of IEnumerable(Of ResourceDescriptor)) = Nothing,
                   Optional shareInstalledProbe As Func(Of Boolean) = Nothing,
                   Optional exchangeStateOf As Func(Of ResourceDescriptor, ExchangeResourceState?) = Nothing)
        customStore = readValue IsNot Nothing OrElse writeValue IsNot Nothing OrElse secretStore IsNot Nothing
        hiveRead = If(readValue, AddressOf ResourceRegistry.HiveRead)
        hiveWrite = If(writeValue, AddressOf ResourceRegistry.HiveWrite)
        Me.secretStore = If(secretStore, New RegistryResourceSecretStore())
        managedShareSource = managedShares
        shareInstalledSource = shareInstalledProbe
        exchangeStateSource = exchangeStateOf
    End Sub

    ''' <summary>The store this source was built with: the export dialog takes it
    ''' (<c>Resource_Export_Form.New(resource, secretStore)</c>).</summary>
    Friend ReadOnly Property Secrets As IResourceSecretStore
        Get
            Return secretStore
        End Get
    End Property

    Private Function ShareComponentInstalled() As Boolean
        If shareInstalledSource Is Nothing Then Return True
        Try
            Return shareInstalledSource()
        Catch
            Return False
        End Try
    End Function

    ''' <summary>The rows, most recently used first (the one opened an hour ago is the one wanted again), then by name.
    ''' The mirror is read only while the Share Manager is installed.</summary>
    Friend Function Load() As IReadOnlyList(Of ResourceRow)
        Dim registered As List(Of ResourceDescriptor) =
            If(customStore, ResourceRegistry.Parse(hiveRead(ResourceRegistry.Value_Name)), ResourceRegistry.Load())
        Dim managed As IEnumerable(Of ResourceDescriptor) = Nothing
        If ShareComponentInstalled() Then
            If managedShareSource IsNot Nothing Then
                managed = managedShareSource()
            ElseIf Not customStore Then
                managed = WorkerShares.Load()
            End If
        End If
        Dim ordered As IEnumerable(Of ResourceDescriptor) = WorkerShares.Combined(registered, managed).
            OrderByDescending(Function(r) If(r.LastUsedUtc, DateTime.MinValue)).
            ThenBy(Function(r) r.DisplayName, StringComparer.CurrentCultureIgnoreCase)
        Dim rows As New List(Of ResourceRow)()
        For Each r As ResourceDescriptor In ordered
            Dim state As ExchangeResourceState? = If(exchangeStateSource Is Nothing, Nothing, exchangeStateSource(r))
            rows.Add(New ResourceRow(r, state))
        Next
        Return rows
    End Function

    ''' <summary>"Told once": a row that carried the notice that its producer updated its access has now been shown, so the flag goes. The
    ''' registry is only touched when a flag was set (and never in an injected world).</summary>
    Friend Sub ClearShownNotices(rows As IEnumerable(Of ResourceRow))
        If customStore OrElse rows Is Nothing OrElse Not rows.Any(Function(r) r.Descriptor.ExchangeNotice.GetValueOrDefault()) Then Return
        Try
            Dim current As List(Of ResourceDescriptor) = ResourceRegistry.Load()
            Dim changed As Boolean
            For Each r As ResourceDescriptor In current
                If ResourceOrigin.IsExchange(r) AndAlso r.ExchangeNotice.GetValueOrDefault() Then
                    r.ExchangeNotice = Nothing
                    changed = True
                End If
            Next
            If changed Then ResourceRegistry.Save(current)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is InvalidOperationException
            AppFileLogger.WriteLine("Resource: a notice could not be cleared - " & ex.GetType().Name)
        End Try
    End Sub

    ''' <summary>Removes a registered resource: the registry first, the credential afterwards
    ''' (<see cref="ResourceCommit.Remove"/>). A share or a disk of this computer is never removed here.</summary>
    Friend Function Remove(id As String) As Boolean
        If String.IsNullOrEmpty(id) Then Return False
        If id.StartsWith(WorkerShares.ManagedIdPrefix, StringComparison.OrdinalIgnoreCase) OrElse
           id.StartsWith(WorkerShares.ManagedDiskIdPrefix, StringComparison.OrdinalIgnoreCase) Then Return False
        Return ResourceCommit.Remove(id, hiveRead, hiveWrite, secretStore).Succeeded
    End Function

    ''' <summary>The one write path for an add or an edit: the credential first under a new handle, the registry
    ''' reference last. <paramref name="plainSecret"/> Nothing keeps the stored password.</summary>
    Friend Function Commit(descriptor As ResourceDescriptor, plainSecret As String) As ResourceCommitResult
        Return ResourceCommit.Commit(descriptor, plainSecret, hiveRead, hiveWrite, secretStore)
    End Function

End Class

''' <summary>
''' The record of which resources the person changed or removed while the Settings window was up
''' (structure 15 item 9), replacing <c>ResourcesChanged</c> + <c>resourcesTouchedInSettings</c> +
''' <c>settingsRemovedResourceIdList</c>. The host that owns the window reads it after the window closes
''' (<c>Main_Form.ApplyResourceChanges(RemovedIds())</c>).
''' </summary>
Friend NotInheritable Class ResourceChangeLog

    Private ReadOnly removed As New List(Of String)()
    Private _touched As Boolean

    ''' <summary>Anything in the list changed. <paramref name="removedId"/> is the id removed, or Nothing/empty
    ''' for an add, an edit or an import; an id already recorded is not recorded twice.</summary>
    Friend Sub Record(Optional removedId As String = Nothing)
        _touched = True
        If Not String.IsNullOrEmpty(removedId) AndAlso Not removed.Contains(removedId) Then removed.Add(removedId)
    End Sub

    Friend ReadOnly Property Touched As Boolean
        Get
            Return _touched
        End Get
    End Property

    ''' <summary>The ids removed so far, for closing a resource that is on screen.</summary>
    Friend Function RemovedIds() As String()
        Return removed.ToArray()
    End Function

    Friend Sub Clear()
        _touched = False
        removed.Clear()
    End Sub

End Class
#End If
