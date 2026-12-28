#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On

' The host's local choice of the target access mode, one per entry (REMOTE-CONTROL 0.29 rules 32 and 35, FMSWIN-1337).
' Local only: nothing on the wire reads or writes it.

Imports System
Imports System.IO

''' <summary>How this device, as a target, judges the other devices of the account.</summary>
Public Enum ExchangeKitAccessMode
    ''' <summary>Grants and consent per command, as before the link.</summary>
    Strict = 0
    ''' <summary>Verified members of the personal access circle are served without questions.</summary>
    Personal = 1
End Enum

''' <summary>The access mode of one entry, a one-word file in the entry's folder. No file, or anything unreadable, is Strict.
''' Removing the entry removes its folder, and the choice with it.</summary>
Friend NotInheritable Class ExchangeKitAccessModeStore
    Implements IExchangeAccessModeStore

    Friend Const FileName As String = "access-mode"

    Private ReadOnly _path As String

    Friend Sub New(entryFolder As String)
        _path = Path.Combine(entryFolder, FileName)
    End Sub

    Public Event Changed As EventHandler Implements IExchangeAccessModeStore.Changed

    Public ReadOnly Property Mode As RemoteControlAccessMode Implements IExchangeAccessModeStore.Mode
        Get
            Dim parsed As RemoteControlAccessMode = RemoteControlAccessMode.Strict
            Try
                If File.Exists(_path) Then RemoteControlAccessModes.TryParse(File.ReadAllText(_path).Trim(), parsed)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                Return RemoteControlAccessMode.Strict
            End Try
            Return parsed
        End Get
    End Property

    ''' <summary>False when the choice could not be written.</summary>
    Friend Function SetLocally(mode As RemoteControlAccessMode) As Boolean
        Try
            Directory.CreateDirectory(Path.GetDirectoryName(_path))
            Sza.AtomicFile.AtomicFile.WriteAllBytes(_path, New System.Text.UTF8Encoding(False).GetBytes(RemoteControlAccessModes.Token(mode)))
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            ExchangeHost.Current.Log("Exchange: the access mode file could not be written: " & ex.GetType().Name)
            Return False
        End Try
        RaiseEvent Changed(Me, EventArgs.Empty)
        Return True
    End Function

End Class

''' <summary>A circle store that records a new link as `personal`. A rotation saves over an existing circle and keeps the
''' person's choice.</summary>
Friend NotInheritable Class ExchangeKitLinkingCircleStore
    Implements IExchangeCircleStore

    Private ReadOnly _inner As IExchangeCircleStore
    Private ReadOnly _mode As ExchangeKitAccessModeStore

    Friend Sub New(inner As IExchangeCircleStore, mode As ExchangeKitAccessModeStore)
        _inner = inner
        _mode = mode
    End Sub

    Public Function Exists() As Boolean Implements IExchangeCircleStore.Exists
        Return _inner.Exists()
    End Function

    Public Function TryLoad(ByRef state As ExchangeCircleState) As Boolean Implements IExchangeCircleStore.TryLoad
        Return _inner.TryLoad(state)
    End Function

    Public Function Save(state As ExchangeCircleState) As Boolean Implements IExchangeCircleStore.Save
        Dim linking As Boolean = Not _inner.Exists()
        Dim saved As Boolean = _inner.Save(state)
        ' a choice that cannot be written leaves Strict: the link then widens nothing
        If saved AndAlso linking Then _mode.SetLocally(RemoteControlAccessMode.Personal)
        Return saved
    End Function

    Public Function TryDelete() As Boolean Implements IExchangeCircleStore.TryDelete
        Return _inner.TryDelete()
    End Function

    Public Sub Delete() Implements IExchangeCircleStore.Delete
        _inner.Delete()
    End Sub

End Class

Partial Public NotInheritable Class ExchangeKitClient

    Private Sub WireAccessMode()
        _ports.AccessModeFor = Function(entry) AccessModeStoreOf(entry.Id)
        _ports.Entries.CircleStoreWrapper = Function(entryId, inner) New ExchangeKitLinkingCircleStore(inner, AccessModeStoreOf(entryId))
    End Sub

    Private Function AccessModeStoreOf(entryId As String) As ExchangeKitAccessModeStore
        Return New ExchangeKitAccessModeStore(Path.Combine(_secretsDirectory, "entries", entryId))
    End Function

    ''' <summary>The stored access mode of this entry. A link stores `personal`; without a stored value it is Strict. While the
    ''' device is not linked the entry behaves as Strict whatever is stored. Creates nothing and opens no connection.</summary>
    Public Function GetAccessMode(entryId As String) As ExchangeKitAccessMode
        Dim entry As ExchangeEntry = EntryOf(entryId)
        Return If(AccessModeStoreOf(entry.Id).Mode = RemoteControlAccessMode.Personal, ExchangeKitAccessMode.Personal, ExchangeKitAccessMode.Strict)
    End Function

    ''' <summary>Changes the access mode of this entry, at once for a live connection too. Call it only for the person's own act
    ''' on this device. Stored grants are not touched. False when the choice could not be written.</summary>
    Public Function SetAccessMode(entryId As String, mode As ExchangeKitAccessMode) As Boolean
        If mode <> ExchangeKitAccessMode.Strict AndAlso mode <> ExchangeKitAccessMode.Personal Then Throw New ArgumentOutOfRangeException(NameOf(mode))
        Dim entry As ExchangeEntry = EntryOf(entryId)
        Dim wanted As RemoteControlAccessMode = If(mode = ExchangeKitAccessMode.Personal, RemoteControlAccessMode.Personal, RemoteControlAccessMode.Strict)
        If Not AccessModeStoreOf(entry.Id).SetLocally(wanted) Then Return False

        Dim held As SharedSession = Nothing
        SyncLock _sessionGate
            _sessions.TryGetValue(entry.Id, held)
        End SyncLock
        Dim live As ExchangeControlSession = held?.Session.LiveControlSession()
        If live IsNot Nothing Then
            ' the sealed recipients follow the mode: published folders are sealed again
            live.RefreshCircleRecipients()
            ListenerOf(entry.Id)?.Target.OnDirectoryChanged(live)
        End If
        Return True
    End Function

End Class
#End If
