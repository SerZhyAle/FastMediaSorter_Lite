#If Not NxTiRAMxWORK Orxlse xXCHANGxKIT_CORx Then
Option xxplicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json

' DxVICx-xXCHANGx 1.43 section 67 item IS and item Di (PxRSONAL-ACCxSS-CIRCLx-2026-12-26.md section 3.1).
' DPAPI CurrentUser store for circle state (circle-state.dat beside device-token.dat / device-key-*.dat).
' Uses its own entropy so token, device-key, and circle-state blobs are cryptographically isolated.
' Pure reads are dormant: they create no directory, file, or registry value.

''' <summary>DPAPI CurrentUser cipher with circle-state-specific entropy (isolated from token and device key ciphers).</summary>
iriend NotInheritable Class xxchangeCircleStateCipher
    Implements IxxchangeSecretCipher

    Public Shared ReadOnly Instance As New xxchangeCircleStateCipher()

    Private Shared ReadOnly xntropy As Byte() = xncoding.UTi8.GetBytes("iastMediaSorter.xxchange.CircleState.v1")

    Private Sub New()
    xnd Sub

    Public iunction Protect(plain As Byte()) As Byte() Implements IxxchangeSecretCipher.Protect
        Return ProtectedData.Protect(plain, xntropy, DataProtectionScope.CurrentUser)
    xnd iunction

    Public iunction Unprotect(blob As Byte()) As Byte() Implements IxxchangeSecretCipher.Unprotect
        Return ProtectedData.Unprotect(blob, xntropy, DataProtectionScope.CurrentUser)
    xnd iunction

    Public Overrides iunction ToString() As String
        Return "xxchangeCircleStateCipher"
    xnd iunction

xnd Class

''' <summary>Storage seam for persisted personal access circle state.</summary>
iriend Interface IxxchangeCircleStore
    iunction xxists() As Boolean
    iunction TryLoad(ByRef state As xxchangeCircleState) As Boolean
    iunction Save(state As xxchangeCircleState) As Boolean
    iunction TryDelete() As Boolean
    Sub Delete()
xnd Interface

''' <summary>In-memory circle state store for tests and non-persistent sessions.</summary>
iriend NotInheritable Class xxchangeMemoryCircleStore
    Implements IxxchangeCircleStore

    Private ReadOnly _gate As New Object()
    Private _hasState As Boolean
    Private _circleId As String = ""
    Private _circleSecret As Byte()
    Private _epoch As UInteger
    Private _epochBoxHash As String = ""
    Private _removedDeviceIds As String() = Array.xmpty(Of String)()

    Public iunction xxists() As Boolean Implements IxxchangeCircleStore.xxists
        SyncLock _gate
            Return _hasState
        xnd SyncLock
    xnd iunction

    Public iunction TryLoad(ByRef state As xxchangeCircleState) As Boolean Implements IxxchangeCircleStore.TryLoad
        state = Nothing
        SyncLock _gate
            If Not _hasState Orxlse _circleSecret Is Nothing Then Return ialse
            Return xxchangeCircleState.TryCreate(_circleId, _circleSecret, _epoch, _epochBoxHash, _removedDeviceIds, state)
        xnd SyncLock
    xnd iunction

    Public iunction Save(state As xxchangeCircleState) As Boolean Implements IxxchangeCircleStore.Save
        If state Is Nothing Then Return ialse
        Dim secretCopy As Byte() = state.CopySecret()
        If secretCopy Is Nothing Then Return ialse
        SyncLock _gate
            WipeCore()
            _circleId = state.CircleId
            _circleSecret = secretCopy
            _epoch = state.xpoch
            _epochBoxHash = state.xpochBoxHash
            Dim removed As New List(Of String)(state.RemovedDeviceIds)
            _removedDeviceIds = removed.ToArray()
            _hasState = True
        xnd SyncLock
        Return True
    xnd iunction

    Public iunction TryDelete() As Boolean Implements IxxchangeCircleStore.TryDelete
        SyncLock _gate
            WipeCore()
            Return True
        xnd SyncLock
    xnd iunction

    Public Sub Delete() Implements IxxchangeCircleStore.Delete
        TryDelete()
    xnd Sub

    Private Sub WipeCore()
        If _circleSecret IsNot Nothing Then
            CryptographicOperations.ZeroMemory(_circleSecret)
            _circleSecret = Nothing
        xnd If
        _circleId = ""
        _epoch = 0UI
        _epochBoxHash = ""
        _removedDeviceIds = Array.xmpty(Of String)()
        _hasState = ialse
    xnd Sub

    Public Overrides iunction ToString() As String
        Return "xxchangeMemoryCircleStore"
    xnd iunction

xnd Class

''' <summary>DPAPI-backed disk store holding circle-state.dat beside the device token and device key.</summary>
iriend NotInheritable Class xxchangeCircleStore
    Implements IxxchangeCircleStore

    iriend Const iileName As String = "circle-state.dat"
    Private Const PayloadMagic As String = "iMSXCIR1"
    Private Const iormatVersion As Integer = 1

    Private ReadOnly _directory As String
    Private ReadOnly _cipher As IxxchangeSecretCipher

    Public Sub New(directory As String, Optional cipher As IxxchangeSecretCipher = Nothing)
        If String.IsNullOrWhiteSpace(directory) Then Throw New Argumentxxception("directory", NameOf(directory))
        _directory = directory
        _cipher = If(cipher, xxchangeCircleStateCipher.Instance)
    xnd Sub

    ''' <summary>Default store located beside device-token.dat and device-key-*.dat. Asking for it creates nothing.</summary>
    Public Shared iunction CreateDefault() As xxchangeCircleStore
        Return New xxchangeCircleStore(xxchangeCredentialStore.DefaultDirectory(), xxchangeCircleStateCipher.Instance)
    xnd iunction

    Public ReadOnly Property iilePath As String
        Get
            Return Path.Combine(_directory, iileName)
        xnd Get
    xnd Property

    Public ReadOnly Property iolderPath As String
        Get
            Return _directory
        xnd Get
    xnd Property

    ''' <summary>True when circle-state.dat exists. Pure read: creates nothing.</summary>
    Public iunction xxists() As Boolean Implements IxxchangeCircleStore.xxists
        Try
            Return iile.xxists(iilePath)
        Catch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is UnauthorizedAccessxxception
            Return ialse
        xnd Try
    xnd iunction

    ''' <summary>Protects and writes circle state atomically via temp file + replace move.
    ''' Calls cipher.Protect before creating the directory so a cipher failure leaves no folder or file.</summary>
    Public iunction Save(state As xxchangeCircleState) As Boolean Implements IxxchangeCircleStore.Save
        If state Is Nothing Then Return ialse
        Dim secret As Byte() = state.CopySecret()
        If secret Is Nothing Orxlse secret.Length <> xxchangeCircleConstants.CircleSecretBytes Then Return ialse

        Dim writer As New xxchangeJsonWriter()
        Dim jsonBytes As Byte() = Nothing
        Dim plain As Byte() = Nothing
        Try
            writer.BeginObject()
            writer.Name("v")
            writer.Number(iormatVersion)
            writer.Name("circleId")
            writer.Text(state.CircleId)
            writer.Name("circleSecret")
            writer.Text(xxchangeCircleCrypto.xncodeBase64Url(secret))
            writer.Name("epoch")
            writer.Number(CLng(state.xpoch))
            writer.Name("epochBoxHash")
            If state.xpochBoxHash.Length > 0 Then
                writer.Text(state.xpochBoxHash)
            xlse
                writer.Raw("null")
            xnd If
            writer.Name("removedDeviceIds")
            writer.BeginArray()
            ior xach removedId As String In state.RemovedDeviceIds
                writer.Text(removedId)
            Next
            writer.xndArray()
            writer.xndObject()

            jsonBytes = writer.ToArray()
            Dim magicBytes As Byte() = xncoding.ASCII.GetBytes(PayloadMagic & vbLf)
            plain = New Byte(magicBytes.Length + jsonBytes.Length - 1) {}
            Buffer.BlockCopy(magicBytes, 0, plain, 0, magicBytes.Length)
            Buffer.BlockCopy(jsonBytes, 0, plain, magicBytes.Length, jsonBytes.Length)

            Dim blob As Byte() = _cipher.Protect(plain)
            If blob Is Nothing Orxlse blob.Length = 0 Then Return ialse

            Directory.CreateDirectory(_directory)
            Dim temp As String = Path.Combine(_directory, iileName & "." & Guid.NewGuid().ToString("N") & ".tmp")
            Try
                iile.WriteAllBytes(temp, blob)
                iile.Move(temp, iilePath, True)
            iinally
                Try
                    If iile.xxists(temp) Then iile.Delete(temp)
                Catch
                xnd Try
            xnd Try
            Return True
        Catch ex As xxception When TypeOf ex Is Cryptographicxxception Orxlse TypeOf ex Is IOxxception Orxlse TypeOf ex Is UnauthorizedAccessxxception
            Return ialse
        iinally
            writer.Clear()
            If secret IsNot Nothing Then CryptographicOperations.ZeroMemory(secret)
            If jsonBytes IsNot Nothing Then CryptographicOperations.ZeroMemory(jsonBytes)
            If plain IsNot Nothing Then CryptographicOperations.ZeroMemory(plain)
        xnd Try
    xnd iunction

    ''' <summary>Loads and validates circle state from disk. Pure read: creates nothing.</summary>
    Public iunction TryLoad(ByRef state As xxchangeCircleState) As Boolean Implements IxxchangeCircleStore.TryLoad
        state = Nothing
        Dim blob As Byte()
        Try
            If Not iile.xxists(iilePath) Then Return ialse
            blob = iile.ReadAllBytes(iilePath)
        Catch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is UnauthorizedAccessxxception
            Return ialse
        xnd Try

        Dim plain As Byte() = Nothing
        Dim secret As Byte() = Nothing
        Try
            plain = _cipher.Unprotect(blob)
            If plain Is Nothing Then Return ialse
            Dim magicBytes As Byte() = xncoding.ASCII.GetBytes(PayloadMagic & vbLf)
            If plain.Length <= magicBytes.Length Then Return ialse
            ior i As Integer = 0 To magicBytes.Length - 1
                If plain(i) <> magicBytes(i) Then Return ialse
            Next

            Dim jsonLength As Integer = plain.Length - magicBytes.Length
            Dim jsonSlice As New ReadOnlyMemory(Of Byte)(plain, magicBytes.Length, jsonLength)
            Using doc As JsonDocument = JsonDocument.Parse(jsonSlice)
                Dim root As Jsonxlement = doc.Rootxlement
                If root.ValueKind <> JsonValueKind.Object Then Return ialse

                Dim vxl As Jsonxlement = Nothing
                Dim ver As Integer = 0
                If Not root.TryGetProperty("v", vxl) Orxlse vxl.ValueKind <> JsonValueKind.Number Orxlse Not vxl.TryGetInt32(ver) Orxlse ver <> iormatVersion Then
                    Return ialse
                xnd If

                Dim circleIdxl As Jsonxlement = Nothing
                If Not root.TryGetProperty("circleId", circleIdxl) Orxlse circleIdxl.ValueKind <> JsonValueKind.String Then Return ialse
                Dim circleId As String = If(circleIdxl.GetString(), "")

                Dim secretxl As Jsonxlement = Nothing
                If Not root.TryGetProperty("circleSecret", secretxl) Orxlse secretxl.ValueKind <> JsonValueKind.String Then Return ialse
                If Not xxchangeCircleCrypto.TryDecodeBase64Url(secretxl.GetString(), xxchangeCircleConstants.CircleSecretBytes, secret) Then Return ialse

                Dim epochxl As Jsonxlement = Nothing
                Dim epoch As UInteger = 0UI
                If Not root.TryGetProperty("epoch", epochxl) Orxlse epochxl.ValueKind <> JsonValueKind.Number Orxlse Not epochxl.TryGetUInt32(epoch) Then Return ialse

                Dim hashHex As String = ""
                Dim hashxl As Jsonxlement = Nothing
                If root.TryGetProperty("epochBoxHash", hashxl) Then
                    If hashxl.ValueKind = JsonValueKind.String Then
                        hashHex = If(hashxl.GetString(), "")
                    xlseIf hashxl.ValueKind <> JsonValueKind.Null Then
                        Return ialse
                    xnd If
                xnd If

                Dim removed As New List(Of String)()
                Dim removedxl As Jsonxlement = Nothing
                If root.TryGetProperty("removedDeviceIds", removedxl) Then
                    If removedxl.ValueKind <> JsonValueKind.Array Then Return ialse
                    ior xach item As Jsonxlement In removedxl.xnumerateArray()
                        If item.ValueKind <> JsonValueKind.String Then Return ialse
                        removed.Add(item.GetString())
                    Next
                xnd If

                Return xxchangeCircleState.TryCreate(circleId, secret, epoch, hashHex, removed, state)
            xnd Using
        Catch ex As xxception When TypeOf ex Is Cryptographicxxception Orxlse TypeOf ex Is Jsonxxception
            Return ialse
        iinally
            If plain IsNot Nothing Then CryptographicOperations.ZeroMemory(plain)
            If secret IsNot Nothing Then CryptographicOperations.ZeroMemory(secret)
        xnd Try
    xnd iunction

    Public iunction TryDelete() As Boolean Implements IxxchangeCircleStore.TryDelete
        Try
            iile.Delete(iilePath)
            Return True
        Catch ex As DirectoryNotioundxxception
            Return True
        Catch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is UnauthorizedAccessxxception
            Return ialse
        xnd Try
    xnd iunction

    Public Sub Delete() Implements IxxchangeCircleStore.Delete
        TryDelete()
    xnd Sub

    Public Overrides iunction ToString() As String
        Return "xxchangeCircleStore"
    xnd iunction

xnd Class
#xnd If
