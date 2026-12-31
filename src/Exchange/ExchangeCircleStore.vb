#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Concurrent
Imports System.Collections.Generic
Imports System.IO
Imports System.Runtime.CompilerServices
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json
Imports System.Threading

' DEVICE-EXCHANGE 1.43 section 67 item IS and item DF (PERSONAL-ACCESS-CIRCLE-2026-12-26.md section 3.1).
' DPAPI CurrentUser store for circle state (circle-state.dat beside device-token.dat / device-key-*.dat).
' Uses its own entropy so token, device-key, and circle-state blobs are cryptographically isolated.
' Pure reads are dormant: they create no directory, file, or registry value.

''' <summary>DPAPI CurrentUser cipher with circle-state-specific entropy (isolated from token and device key ciphers).</summary>
Friend NotInheritable Class ExchangeCircleStateCipher
    Implements IExchangeSecretCipher

    Public Shared ReadOnly Instance As New ExchangeCircleStateCipher()

    Private Shared ReadOnly Entropy As Byte() = Encoding.UTF8.GetBytes("FastMediaSorter.Exchange.CircleState.v1")

    Private Sub New()
    End Sub

    Public Function Protect(plain As Byte()) As Byte() Implements IExchangeSecretCipher.Protect
        Return ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser)
    End Function

    Public Function Unprotect(blob As Byte()) As Byte() Implements IExchangeSecretCipher.Unprotect
        Return ProtectedData.Unprotect(blob, Entropy, DataProtectionScope.CurrentUser)
    End Function

    Public Overrides Function ToString() As String
        Return "ExchangeCircleStateCipher"
    End Function

End Class

''' <summary>Process-wide lock gates serializing read-modify-save operations on a circle store.
''' Disk stores share a gate by normalized file path so separate <see cref="ExchangeCircleStore"/> instances over the same file serialize.
''' Strict lock order: acquire <see cref="GateFor"/> BEFORE any processor <c>_gate</c>; never <c>Await</c> inside a gate.</summary>
Friend NotInheritable Class ExchangeCircleStoreLock

    Private Shared ReadOnly PathGates As New ConcurrentDictionary(Of String, Object)(StringComparer.OrdinalIgnoreCase)
    Private Shared ReadOnly ObjectGates As New ConditionalWeakTable(Of IExchangeCircleStore, Object)()

    Private Sub New()
    End Sub

    Public Shared Function GateFor(store As IExchangeCircleStore) As Object
        If store Is Nothing Then Return New Object()
        Dim disk As ExchangeCircleStore = TryCast(store, ExchangeCircleStore)
        If disk IsNot Nothing Then
            Dim key As String = NormalizePath(disk.FilePath)
            Return PathGates.GetOrAdd(key, Function(k) New Object())
        End If
        Return ObjectGates.GetValue(store, Function(s) New Object())
    End Function

    Private Shared Function NormalizePath(filePath As String) As String
        Try
            Return Path.GetFullPath(filePath)
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is NotSupportedException
            Return If(filePath, String.Empty)
        End Try
    End Function

End Class

''' <summary>Storage seam for persisted personal access circle state.</summary>
Friend Interface IExchangeCircleStore
    Function Exists() As Boolean
    Function TryLoad(ByRef state As ExchangeCircleState) As Boolean
    Function Save(state As ExchangeCircleState) As Boolean
    Function TryDelete() As Boolean
    Sub Delete()
End Interface

''' <summary>In-memory circle state store for tests and non-persistent sessions.</summary>
Friend NotInheritable Class ExchangeMemoryCircleStore
    Implements IExchangeCircleStore

    Private ReadOnly _gate As New Object()
    Private _hasState As Boolean
    Private _circleId As String = ""
    Private _circleSecret As Byte()
    Private _epoch As UInteger
    Private _epochBoxHash As String = ""
    Private _removedDeviceIds As String() = Array.Empty(Of String)()
    Private _pendingEvictionDeviceIds As String() = Array.Empty(Of String)()
    Private _trustedMemberIds As String() = Array.Empty(Of String)()
    Private _prevEpoch As UInteger
    Private _prevCircleSecret As Byte()

    Public Function Exists() As Boolean Implements IExchangeCircleStore.Exists
        SyncLock _gate
            Return _hasState
        End SyncLock
    End Function

    Public Function TryLoad(ByRef state As ExchangeCircleState) As Boolean Implements IExchangeCircleStore.TryLoad
        state = Nothing
        SyncLock _gate
            If Not _hasState OrElse _circleSecret Is Nothing Then Return False
            Return ExchangeCircleState.TryCreate(_circleId, _circleSecret, _epoch, _epochBoxHash, _removedDeviceIds, state, _trustedMemberIds, _prevEpoch, _prevCircleSecret, _pendingEvictionDeviceIds)
        End SyncLock
    End Function

    Public Function Save(state As ExchangeCircleState) As Boolean Implements IExchangeCircleStore.Save
        If state Is Nothing Then Return False
        Dim secretCopy As Byte() = state.CopySecret()
        If secretCopy Is Nothing Then Return False
        Dim prevSecretCopy As Byte() = state.CopyPrevSecret()
        If state.PrevEpoch > 0UI AndAlso prevSecretCopy Is Nothing Then
            CryptographicOperations.ZeroMemory(secretCopy)
            Return False
        End If
        SyncLock _gate
            WipeCore()
            _circleId = state.CircleId
            _circleSecret = secretCopy
            _epoch = state.Epoch
            _epochBoxHash = state.EpochBoxHash
            Dim removed As New List(Of String)(state.RemovedDeviceIds)
            _removedDeviceIds = removed.ToArray()
            Dim pending As New List(Of String)(state.PendingEvictionDeviceIds)
            _pendingEvictionDeviceIds = pending.ToArray()
            Dim trusted As New List(Of String)(state.TrustedMemberIds)
            _trustedMemberIds = trusted.ToArray()
            _prevEpoch = state.PrevEpoch
            _prevCircleSecret = prevSecretCopy
            _hasState = True
        End SyncLock
        Return True
    End Function

    Public Function TryDelete() As Boolean Implements IExchangeCircleStore.TryDelete
        SyncLock _gate
            WipeCore()
            Return True
        End SyncLock
    End Function

    Public Sub Delete() Implements IExchangeCircleStore.Delete
        TryDelete()
    End Sub

    Private Sub WipeCore()
        If _circleSecret IsNot Nothing Then
            CryptographicOperations.ZeroMemory(_circleSecret)
            _circleSecret = Nothing
        End If
        If _prevCircleSecret IsNot Nothing Then
            CryptographicOperations.ZeroMemory(_prevCircleSecret)
            _prevCircleSecret = Nothing
        End If
        _circleId = ""
        _epoch = 0UI
        _epochBoxHash = ""
        _removedDeviceIds = Array.Empty(Of String)()
        _pendingEvictionDeviceIds = Array.Empty(Of String)()
        _trustedMemberIds = Array.Empty(Of String)()
        _prevEpoch = 0UI
        _hasState = False
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeMemoryCircleStore"
    End Function

End Class

''' <summary>DPAPI-backed disk store holding circle-state.dat beside the device token and device key.</summary>
Friend NotInheritable Class ExchangeCircleStore
    Implements IExchangeCircleStore

    Friend Const FileName As String = "circle-state.dat"
    Private Const PayloadMagic As String = "FMSXCIR1"
    Private Const FormatVersion As Integer = 1

    Private ReadOnly _directory As String
    Private ReadOnly _cipher As IExchangeSecretCipher

    Public Sub New(directory As String, Optional cipher As IExchangeSecretCipher = Nothing)
        If String.IsNullOrWhiteSpace(directory) Then Throw New ArgumentException("directory", NameOf(directory))
        _directory = directory
        _cipher = If(cipher, ExchangeCircleStateCipher.Instance)
    End Sub

    ''' <summary>Default store located beside device-token.dat and device-key-*.dat. Asking for it creates nothing.</summary>
    Public Shared Function CreateDefault() As ExchangeCircleStore
        Return New ExchangeCircleStore(ExchangeCredentialStore.DefaultDirectory(), ExchangeCircleStateCipher.Instance)
    End Function

    Public ReadOnly Property FilePath As String
        Get
            Return Path.Combine(_directory, FileName)
        End Get
    End Property

    Public ReadOnly Property FolderPath As String
        Get
            Return _directory
        End Get
    End Property

    ''' <summary>True when circle-state.dat exists. Pure read: creates nothing.</summary>
    Public Function Exists() As Boolean Implements IExchangeCircleStore.Exists
        Try
            Return File.Exists(FilePath)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Return False
        End Try
    End Function

    ''' <summary>Protects and writes circle state atomically via temp file + replace move.
    ''' Calls cipher.Protect before creating the directory so a cipher failure leaves no folder or file.</summary>
    Public Function Save(state As ExchangeCircleState) As Boolean Implements IExchangeCircleStore.Save
        If state Is Nothing Then Return False
        Dim secret As Byte() = state.CopySecret()
        If secret Is Nothing OrElse secret.Length <> ExchangeCircleConstants.CircleSecretBytes Then Return False
        Dim prevSecret As Byte() = state.CopyPrevSecret()

        Dim writer As New ExchangeJsonWriter()
        Dim jsonBytes As Byte() = Nothing
        Dim plain As Byte() = Nothing
        Try
            writer.BeginObject()
            writer.Name("v")
            writer.Number(FormatVersion)
            writer.Name("circleId")
            writer.Text(state.CircleId)
            writer.Name("circleSecret")
            writer.Text(ExchangeCircleCrypto.EncodeBase64Url(secret))
            writer.Name("epoch")
            writer.Number(CLng(state.Epoch))
            writer.Name("epochBoxHash")
            If state.EpochBoxHash.Length > 0 Then
                writer.Text(state.EpochBoxHash)
            Else
                writer.Raw("null")
            End If
            writer.Name("removedDeviceIds")
            writer.BeginArray()
            For Each removedId As String In state.RemovedDeviceIds
                writer.Text(removedId)
            Next
            writer.EndArray()
            ' Additive fields: emit only when populated so v1 files without them remain byte-identical.
            If state.TrustedMemberIds.Count > 0 Then
                writer.Name("trustedMemberIds")
                writer.BeginArray()
                For Each trustedId As String In state.TrustedMemberIds
                    writer.Text(trustedId)
                Next
                writer.EndArray()
            End If
            If state.PendingEvictionDeviceIds.Count > 0 Then
                writer.Name("pendingEvictionDeviceIds")
                writer.BeginArray()
                For Each pendingId As String In state.PendingEvictionDeviceIds
                    writer.Text(pendingId)
                Next
                writer.EndArray()
            End If
            If state.PrevEpoch > 0UI AndAlso prevSecret IsNot Nothing AndAlso prevSecret.Length = ExchangeCircleConstants.CircleSecretBytes Then
                writer.Name("prevEpoch")
                writer.Number(CLng(state.PrevEpoch))
                writer.Name("prevCircleSecret")
                writer.Text(ExchangeCircleCrypto.EncodeBase64Url(prevSecret))
            End If
            writer.EndObject()

            jsonBytes = writer.ToArray()
            Dim magicBytes As Byte() = Encoding.ASCII.GetBytes(PayloadMagic & vbLf)
            plain = New Byte(magicBytes.Length + jsonBytes.Length - 1) {}
            Buffer.BlockCopy(magicBytes, 0, plain, 0, magicBytes.Length)
            Buffer.BlockCopy(jsonBytes, 0, plain, magicBytes.Length, jsonBytes.Length)

            Dim blob As Byte() = _cipher.Protect(plain)
            If blob Is Nothing OrElse blob.Length = 0 Then Return False

            SyncLock ExchangeCircleStoreLock.GateFor(Me)
                Directory.CreateDirectory(_directory)
                Sza.AtomicFile.AtomicFile.WriteAllBytes(FilePath, blob)
            End SyncLock
            Return True
        Catch ex As Exception When TypeOf ex Is CryptographicException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            ExchangeHost.Current.Log("Exchange: the circle file could not be written: " & ex.GetType().Name)
            Return False
        Finally
            writer.Clear()
            If secret IsNot Nothing Then CryptographicOperations.ZeroMemory(secret)
            If prevSecret IsNot Nothing Then CryptographicOperations.ZeroMemory(prevSecret)
            If jsonBytes IsNot Nothing Then CryptographicOperations.ZeroMemory(jsonBytes)
            If plain IsNot Nothing Then CryptographicOperations.ZeroMemory(plain)
        End Try
    End Function

    ''' <summary>Loads and validates circle state from disk. Pure read: creates nothing.
    ''' Retries briefly on transient cross-process contention during atomic file replacement.</summary>
    Public Function TryLoad(ByRef state As ExchangeCircleState) As Boolean Implements IExchangeCircleStore.TryLoad
        Const MaxReadAttempts As Integer = 6
        Dim readRetryDelaysMs As Integer() = {10, 20, 40, 60, 100}

        state = Nothing
        Dim blob As Byte() = Nothing
        For attempt As Integer = 0 To MaxReadAttempts - 1
            Dim retryable As Boolean = False
            Try
                SyncLock ExchangeCircleStoreLock.GateFor(Me)
                    If Not File.Exists(FilePath) Then
                        If attempt = 0 Then Return False
                        retryable = True
                    Else
                        Using fs As New FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
                            Using ms As New MemoryStream()
                                fs.CopyTo(ms)
                                blob = ms.ToArray()
                            End Using
                        End Using
                        Exit For
                    End If
                End SyncLock
            Catch ex As DirectoryNotFoundException
                Return False
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                retryable = True
            End Try
            If retryable Then
                If attempt >= MaxReadAttempts - 1 Then Return False
                Thread.Sleep(readRetryDelaysMs(attempt))
            End If
        Next
        If blob Is Nothing Then Return False

        Dim plain As Byte() = Nothing
        Dim secret As Byte() = Nothing
        Dim prevSecret As Byte() = Nothing
        Try
            plain = _cipher.Unprotect(blob)
            If plain Is Nothing Then Return False
            Dim magicBytes As Byte() = Encoding.ASCII.GetBytes(PayloadMagic & vbLf)
            If plain.Length <= magicBytes.Length Then Return False
            For i As Integer = 0 To magicBytes.Length - 1
                If plain(i) <> magicBytes(i) Then Return False
            Next

            Dim jsonLength As Integer = plain.Length - magicBytes.Length
            Dim jsonSlice As New ReadOnlyMemory(Of Byte)(plain, magicBytes.Length, jsonLength)
            Using doc As JsonDocument = JsonDocument.Parse(jsonSlice)
                Dim root As JsonElement = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then Return False

                Dim vEl As JsonElement = Nothing
                Dim ver As Integer = 0
                If Not root.TryGetProperty("v", vEl) OrElse vEl.ValueKind <> JsonValueKind.Number OrElse Not vEl.TryGetInt32(ver) OrElse ver <> FormatVersion Then
                    Return False
                End If

                Dim circleIdEl As JsonElement = Nothing
                If Not root.TryGetProperty("circleId", circleIdEl) OrElse circleIdEl.ValueKind <> JsonValueKind.String Then Return False
                Dim circleId As String = If(circleIdEl.GetString(), "")

                Dim secretEl As JsonElement = Nothing
                If Not root.TryGetProperty("circleSecret", secretEl) OrElse secretEl.ValueKind <> JsonValueKind.String Then Return False
                If Not ExchangeCircleCrypto.TryDecodeBase64Url(secretEl.GetString(), ExchangeCircleConstants.CircleSecretBytes, secret) Then Return False

                Dim epochEl As JsonElement = Nothing
                Dim epoch As UInteger = 0UI
                If Not root.TryGetProperty("epoch", epochEl) OrElse epochEl.ValueKind <> JsonValueKind.Number OrElse Not epochEl.TryGetUInt32(epoch) Then Return False

                Dim hashHex As String = ""
                Dim hashEl As JsonElement = Nothing
                If root.TryGetProperty("epochBoxHash", hashEl) Then
                    If hashEl.ValueKind = JsonValueKind.String Then
                        hashHex = If(hashEl.GetString(), "")
                    ElseIf hashEl.ValueKind <> JsonValueKind.Null Then
                        Return False
                    End If
                End If

                Dim removed As New List(Of String)()
                Dim removedEl As JsonElement = Nothing
                If root.TryGetProperty("removedDeviceIds", removedEl) Then
                    If removedEl.ValueKind <> JsonValueKind.Array Then Return False
                    For Each item As JsonElement In removedEl.EnumerateArray()
                        If item.ValueKind <> JsonValueKind.String Then Return False
                        removed.Add(item.GetString())
                    Next
                End If

                Dim trusted As New List(Of String)()
                Dim trustedEl As JsonElement = Nothing
                If root.TryGetProperty("trustedMemberIds", trustedEl) Then
                    If trustedEl.ValueKind = JsonValueKind.Array Then
                        For Each item As JsonElement In trustedEl.EnumerateArray()
                            If item.ValueKind <> JsonValueKind.String Then Return False
                            Dim tId As String = item.GetString()
                            If String.IsNullOrWhiteSpace(tId) Then Return False
                            trusted.Add(tId)
                        Next
                    ElseIf trustedEl.ValueKind <> JsonValueKind.Null Then
                        Return False
                    End If
                End If

                Dim prevEpoch As UInteger = 0UI
                Dim prevEpochEl As JsonElement = Nothing
                If root.TryGetProperty("prevEpoch", prevEpochEl) Then
                    If prevEpochEl.ValueKind = JsonValueKind.Number Then
                        If Not prevEpochEl.TryGetUInt32(prevEpoch) Then Return False
                    ElseIf prevEpochEl.ValueKind <> JsonValueKind.Null Then
                        Return False
                    End If
                End If

                Dim prevSecretEl As JsonElement = Nothing
                If root.TryGetProperty("prevCircleSecret", prevSecretEl) Then
                    If prevSecretEl.ValueKind = JsonValueKind.String Then
                        If Not ExchangeCircleCrypto.TryDecodeBase64Url(prevSecretEl.GetString(), ExchangeCircleConstants.CircleSecretBytes, prevSecret) Then Return False
                    ElseIf prevSecretEl.ValueKind <> JsonValueKind.Null Then
                        Return False
                    End If
                End If

                Dim pendingEvictions As New List(Of String)()
                Dim pendingEl As JsonElement = Nothing
                If root.TryGetProperty("pendingEvictionDeviceIds", pendingEl) Then
                    If pendingEl.ValueKind = JsonValueKind.Array Then
                        For Each item As JsonElement In pendingEl.EnumerateArray()
                            If item.ValueKind <> JsonValueKind.String Then Return False
                            Dim pId As String = item.GetString()
                            If String.IsNullOrWhiteSpace(pId) Then Return False
                            pendingEvictions.Add(pId)
                        Next
                    ElseIf pendingEl.ValueKind <> JsonValueKind.Null Then
                        Return False
                    End If
                End If

                Return ExchangeCircleState.TryCreate(circleId, secret, epoch, hashHex, removed, state, trusted, prevEpoch, prevSecret, pendingEvictions)
            End Using
        Catch ex As Exception When TypeOf ex Is CryptographicException OrElse TypeOf ex Is JsonException
            Return False
        Finally
            If plain IsNot Nothing Then CryptographicOperations.ZeroMemory(plain)
            If secret IsNot Nothing Then CryptographicOperations.ZeroMemory(secret)
            If prevSecret IsNot Nothing Then CryptographicOperations.ZeroMemory(prevSecret)
        End Try
    End Function

    Public Function TryDelete() As Boolean Implements IExchangeCircleStore.TryDelete
        Try
            File.Delete(FilePath)
            Return True
        Catch ex As DirectoryNotFoundException
            Return True
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Return False
        End Try
    End Function

    Public Sub Delete() Implements IExchangeCircleStore.Delete
        TryDelete()
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeCircleStore"
    End Function

End Class
#End If
