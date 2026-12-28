#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Text
Imports System.Text.Json

' FMSWIN-0726 (REMOTE-CONTROL 0.15 rule 8): plain-language first-sign-in opt-in and one-time new-device offer.
' Lives in src/ExternalControl/ so both FastMediaSorter.Modern and FastMediaSorterCompanion compile it cleanly and
' neither ExchangeCommandDeclarationTests nor RemoteCommandBindingTests triggers on SetByPerson(True).

Public NotInheritable Class ExternalControlOnboardingState

    Public Property Asked As Boolean
    Public Property PendingInitialTick As Boolean
    Public Property SeenDeviceIds As IReadOnlyList(Of String) = Array.Empty(Of String)()

    Public Sub New()
    End Sub

    Public Sub New(asked As Boolean, pendingInitialTick As Boolean, seenDeviceIds As IEnumerable(Of String))
        Me.Asked = asked
        Me.PendingInitialTick = pendingInitialTick
        Me.SeenDeviceIds = NormalizeIds(seenDeviceIds)
    End Sub

    Public Function ContainsSeen(deviceId As String) As Boolean
        If String.IsNullOrEmpty(deviceId) Then Return False
        For Each id As String In SeenDeviceIds
            If String.Equals(id, deviceId, StringComparison.Ordinal) Then Return True
        Next
        Return False
    End Function

    Public Function WithSeen(idsToAdd As IEnumerable(Of String), Optional nextPendingInitialTick As Boolean? = Nothing) As ExternalControlOnboardingState
        Dim merged As New List(Of String)(SeenDeviceIds)
        Dim known As New HashSet(Of String)(SeenDeviceIds, StringComparer.Ordinal)
        If idsToAdd IsNot Nothing Then
            For Each id As String In idsToAdd
                If Not String.IsNullOrEmpty(id) AndAlso known.Add(id) Then merged.Add(id)
            Next
        End If
        Return New ExternalControlOnboardingState(Asked, If(nextPendingInitialTick, PendingInitialTick), merged)
    End Function

    Private Shared Function NormalizeIds(ids As IEnumerable(Of String)) As IReadOnlyList(Of String)
        If ids Is Nothing Then Return Array.Empty(Of String)()
        Dim list As New List(Of String)()
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        For Each id As String In ids
            If Not String.IsNullOrEmpty(id) AndAlso seen.Add(id) Then list.Add(id)
        Next
        Return list.AsReadOnly()
    End Function

End Class

Public Interface IExternalControlOnboardingStore
    Function Load() As ExternalControlOnboardingState
    Function Save(state As ExternalControlOnboardingState) As Boolean
End Interface

''' <summary>Persists onboarding state beside <c>remote-command-grants.json</c> without adding Windows Registry keys.
''' Reading a missing file is dormant and creates no folder or file.</summary>
Friend NotInheritable Class ExternalControlOnboardingFile
    Implements IExternalControlOnboardingStore

    Friend Const FileName As String = "remote-command-onboarding.json"
    Friend Const MaxBytes As Integer = 65536

    Private ReadOnly _folder As String

    Public Sub New(folder As String)
        If String.IsNullOrWhiteSpace(folder) Then Throw New ArgumentException("folder", NameOf(folder))
        _folder = folder
    End Sub

    Public ReadOnly Property FilePath As String
        Get
            Return Path.Combine(_folder, FileName)
        End Get
    End Property

    Public Function Load() As ExternalControlOnboardingState Implements IExternalControlOnboardingStore.Load
        Try
            Dim bytes As Byte() = ExchangeCommandFiles.ReadBounded(FilePath, MaxBytes)
            If bytes Is Nothing Then Return New ExternalControlOnboardingState()
            Using doc As JsonDocument = JsonDocument.Parse(Encoding.UTF8.GetString(bytes))
                If doc.RootElement.ValueKind <> JsonValueKind.Object Then Return New ExternalControlOnboardingState()
                Dim asked As Boolean = ReadBool(doc.RootElement, "asked")
                Dim pending As Boolean = ReadBool(doc.RootElement, "pendingInitialTick")
                Dim ids As New List(Of String)()
                Dim seenEl As JsonElement = Nothing
                If doc.RootElement.TryGetProperty("seenDeviceIds", seenEl) AndAlso seenEl.ValueKind = JsonValueKind.Array Then
                    For Each item As JsonElement In seenEl.EnumerateArray()
                        If item.ValueKind = JsonValueKind.String Then
                            Dim s As String = item.GetString()
                            If Not String.IsNullOrEmpty(s) Then ids.Add(s)
                        End If
                    Next
                End If
                Return New ExternalControlOnboardingState(asked, pending, ids)
            End Using
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is JsonException
            Return New ExternalControlOnboardingState()
        End Try
    End Function

    Public Function Save(state As ExternalControlOnboardingState) As Boolean Implements IExternalControlOnboardingStore.Save
        If state Is Nothing Then Return False
        Try
            Using stream As New MemoryStream()
                Using writer As New Utf8JsonWriter(stream)
                    writer.WriteStartObject()
                    writer.WriteBoolean("asked", state.Asked)
                    writer.WriteBoolean("pendingInitialTick", state.PendingInitialTick)
                    writer.WriteStartArray("seenDeviceIds")
                    For Each id As String In state.SeenDeviceIds
                        If Not String.IsNullOrEmpty(id) Then writer.WriteStringValue(id)
                    Next
                    writer.WriteEndArray()
                    writer.WriteEndObject()
                End Using
                ExchangeCommandFiles.WriteAtomic(_folder, FileName, stream.ToArray())
            End Using
            Return True
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Return False
        End Try
    End Function

    ''' <summary>Deletes the onboarding file when an account is forgotten; creates nothing if absent.</summary>
    Friend Shared Sub DeleteIfExists(folder As String)
        If String.IsNullOrWhiteSpace(folder) Then Return
        Try
            Dim path As String = System.IO.Path.Combine(folder, FileName)
            If File.Exists(path) Then File.Delete(path)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
        End Try
    End Sub

    Private Shared Function ReadBool(obj As JsonElement, name As String) As Boolean
        Dim prop As JsonElement = Nothing
        If Not obj.TryGetProperty(name, prop) Then Return False
        If prop.ValueKind = JsonValueKind.True Then Return True
        Return False
    End Function

End Class

Public Module ExternalControlFirstSignIn

    Public Function ShouldAskFirstSignIn(store As IExternalControlOnboardingStore, switchOn As Boolean) As Boolean
        If switchOn OrElse store Is Nothing Then Return False
        Return Not store.Load().Asked
    End Function

    ''' <summary>Rule 8/9/10: ticks each controller holding <c>e2e-v1</c> with class <c>safe</c> and consent <c>always</c>,
    ''' and every other class ungranted.</summary>
    Public Function TickSafeAlways(settings As RemoteControlSettings, entryId As String,
                                   controllers As IEnumerable(Of ExternalControlController)) As RemoteControlSettings
        Dim updated As RemoteControlSettings = If(settings, RemoteControlSettings.Off)
        For Each controller As ExternalControlController In ValidControllers(controllers)
            updated = ExternalControlModel.Tick(updated, entryId, controller.DeviceId, controller.KeyId, controller.DeviceName)
        Next
        Return updated
    End Function

    ''' <summary>Stores the person's answer to the first-sign-in question. The switch is taken as its one writer
    ''' (<see cref="ExchangeRegistryCommandSwitch"/>), because <see cref="IExchangeCommandSwitch"/> is read-only by design.</summary>
    Friend Function ApplyFirstSignInAnswer(accepted As Boolean,
                                           commandSwitch As ExchangeRegistryCommandSwitch,
                                           updateSettings As Func(Of Func(Of RemoteControlSettings, RemoteControlSettings), Boolean),
                                           entryId As String,
                                           controllers As IEnumerable(Of ExternalControlController),
                                           store As IExternalControlOnboardingStore) As Boolean
        If Not accepted Then
            If store IsNot Nothing Then store.Save(New ExternalControlOnboardingState(True, False, Nothing))
            Return False
        End If
        If commandSwitch IsNot Nothing Then commandSwitch.SetByPerson(True)
        Dim valid As List(Of ExternalControlController) = ValidControllers(controllers)
        If valid.Count > 0 Then
            If updateSettings IsNot Nothing Then
                updateSettings.Invoke(Function(s) TickSafeAlways(s, entryId, valid))
            End If
            If store IsNot Nothing Then
                Dim ids As New List(Of String)(valid.Count)
                For Each c As ExternalControlController In valid
                    ids.Add(c.DeviceId)
                Next
                store.Save(New ExternalControlOnboardingState(True, False, ids))
            End If
        Else
            If store IsNot Nothing Then store.Save(New ExternalControlOnboardingState(True, True, Nothing))
        End If
        Return True
    End Function

    ''' <summary>Completes deferred initial cohort ticking on first directory arrival, or identifies newly joined
    ''' <c>e2e-v1</c> devices once while listening is on without auto-ticking them.</summary>
    Public Function ProcessDirectorySnapshot(store As IExternalControlOnboardingStore,
                                             switchOn As Boolean,
                                             currentSettings As RemoteControlSettings,
                                             updateSettings As Func(Of Func(Of RemoteControlSettings, RemoteControlSettings), Boolean),
                                             entryId As String,
                                             controllers As IEnumerable(Of ExternalControlController)) As IReadOnlyList(Of ExternalControlController)
        If store Is Nothing Then Return Array.Empty(Of ExternalControlController)()
        Dim state As ExternalControlOnboardingState = store.Load()
        Dim valid As List(Of ExternalControlController) = ValidControllers(controllers)
        If state.PendingInitialTick Then
            If Not switchOn Then
                store.Save(New ExternalControlOnboardingState(state.Asked, False, state.SeenDeviceIds))
                Return Array.Empty(Of ExternalControlController)()
            End If
            If valid.Count > 0 Then
                If updateSettings IsNot Nothing Then
                    updateSettings.Invoke(Function(s) TickSafeAlways(s, entryId, valid))
                End If
                Dim ids As New List(Of String)(valid.Count)
                For Each c As ExternalControlController In valid
                    ids.Add(c.DeviceId)
                Next
                store.Save(state.WithSeen(ids, nextPendingInitialTick:=False))
            End If
            Return Array.Empty(Of ExternalControlController)()
        End If

        If Not switchOn OrElse Not state.Asked Then
            Return Array.Empty(Of ExternalControlController)()
        End If

        Dim newlyJoined As New List(Of ExternalControlController)()
        Dim newIds As New List(Of String)()
        For Each c As ExternalControlController In valid
            If state.ContainsSeen(c.DeviceId) Then Continue For
            newIds.Add(c.DeviceId)
            If currentSettings Is Nothing OrElse ExternalControlModel.GrantOf(currentSettings, entryId, c.DeviceId, c.KeyId) Is Nothing Then
                newlyJoined.Add(c)
            End If
        Next
        If newIds.Count > 0 Then store.Save(state.WithSeen(newIds))
        Return newlyJoined.AsReadOnly()
    End Function

    ''' <summary>Records device ids as already seen so auto-inherited devices do not raise a duplicate join question.</summary>
    Public Sub MarkSeen(store As IExternalControlOnboardingStore, deviceIds As IEnumerable(Of String))
        If store Is Nothing OrElse deviceIds Is Nothing Then Return
        Dim ids As New List(Of String)()
        For Each id As String In deviceIds
            If Not String.IsNullOrEmpty(id) Then ids.Add(id)
        Next
        If ids.Count = 0 Then Return
        Dim state As ExternalControlOnboardingState = store.Load()
        store.Save(state.WithSeen(ids))
    End Sub

    Public Function ApplyNewDeviceAnswer(accepted As Boolean,
                                         updateSettings As Func(Of Func(Of RemoteControlSettings, RemoteControlSettings), Boolean),
                                         entryId As String,
                                         device As ExternalControlController) As Boolean
        If Not accepted OrElse updateSettings Is Nothing OrElse device Is Nothing Then Return False
        If String.IsNullOrEmpty(device.DeviceId) OrElse String.IsNullOrEmpty(device.KeyId) Then Return False
        Return updateSettings.Invoke(Function(s) ExternalControlModel.Tick(s, entryId, device.DeviceId, device.KeyId, device.DeviceName))
    End Function

    Private Function ValidControllers(controllers As IEnumerable(Of ExternalControlController)) As List(Of ExternalControlController)
        Dim list As New List(Of ExternalControlController)()
        If controllers Is Nothing Then Return list
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        For Each c As ExternalControlController In controllers
            If c Is Nothing OrElse String.IsNullOrEmpty(c.DeviceId) OrElse String.IsNullOrEmpty(c.KeyId) Then Continue For
            If seen.Add(c.DeviceId) Then list.Add(c)
        Next
        Return list
    End Function

End Module
#End If
