Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports System.Net.Http
Imports System.Net.Sockets
Imports System.Runtime.CompilerServices
Imports System.Security.Cryptography
Imports System.Security.Cryptography.X509Certificates
Imports System.Threading
Imports System.Threading.Tasks
Imports Org.BouncyCastle.Asn1
Imports Org.BouncyCastle.Asn1.X509
Imports Org.BouncyCastle.Crypto
Imports Org.BouncyCastle.Crypto.Engines
Imports Org.BouncyCastle.Crypto.Modes
Imports Org.BouncyCastle.Crypto.Parameters

' net48-only shims and extension polyfills for Sza.ExchangeKit.Core.
' Every type and module here is Friend so EnablePackageValidation sees identical public API across all TFMs.

Namespace Global.System.Security.Cryptography

    ''' <summary>AES-GCM wrapper backed by BouncyCastle on .NET Framework 4.8 (matches .NET AesGcm semantics).</summary>
    Friend NotInheritable Class AesGcm
        Implements IDisposable

        Private ReadOnly _key As Byte()
        Private ReadOnly _tagSize As Integer
        Private _disposed As Boolean

        Friend Sub New(key As Byte(), tagSizeInBytes As Integer)
            If key Is Nothing Then Throw New ArgumentNullException(NameOf(key))
            If key.Length <> 16 AndAlso key.Length <> 24 AndAlso key.Length <> 32 Then
                Throw New ArgumentException("Specified key is not a valid size for this algorithm.", NameOf(key))
            End If
            If tagSizeInBytes < 12 OrElse tagSizeInBytes > 16 Then
                Throw New ArgumentException("Specified tag size is not valid for this algorithm.", NameOf(tagSizeInBytes))
            End If
            _key = CType(key.Clone(), Byte())
            _tagSize = tagSizeInBytes
        End Sub

        Friend Sub Encrypt(nonce As Byte(), plaintext As Byte(), ciphertext As Byte(), tag As Byte(), Optional associatedData As Byte() = Nothing)
            If _disposed Then Throw New ObjectDisposedException(NameOf(AesGcm))
            If nonce Is Nothing Then Throw New ArgumentNullException(NameOf(nonce))
            If nonce.Length <> 12 Then Throw New ArgumentException("Specified nonce is not a valid size for this algorithm.", NameOf(nonce))
            If plaintext Is Nothing Then Throw New ArgumentNullException(NameOf(plaintext))
            If ciphertext Is Nothing Then Throw New ArgumentNullException(NameOf(ciphertext))
            If tag Is Nothing Then Throw New ArgumentNullException(NameOf(tag))
            If ciphertext.Length <> plaintext.Length Then Throw New ArgumentException("Ciphertext buffer must match plaintext length.", NameOf(ciphertext))
            If tag.Length <> _tagSize Then Throw New ArgumentException("Tag buffer must match configured tag size.", NameOf(tag))

            Dim cipher As New GcmBlockCipher(New AesEngine())
            Dim aad As Byte() = If(associatedData, Array.Empty(Of Byte)())
            Dim parameters As New AeadParameters(New KeyParameter(_key), _tagSize * 8, nonce, aad)
            cipher.Init(True, parameters)

            Dim output(cipher.GetOutputSize(plaintext.Length) - 1) As Byte
            Try
                Dim len As Integer = 0
                If plaintext.Length > 0 Then
                    len = cipher.ProcessBytes(plaintext, 0, plaintext.Length, output, 0)
                End If
                len += cipher.DoFinal(output, len)
                If plaintext.Length > 0 Then
                    Buffer.BlockCopy(output, 0, ciphertext, 0, plaintext.Length)
                End If
                Buffer.BlockCopy(output, plaintext.Length, tag, 0, _tagSize)
            Finally
                CryptographicOperations.ZeroMemory(output)
            End Try
        End Sub

        Friend Sub Decrypt(nonce As Byte(), ciphertext As Byte(), tag As Byte(), plaintext As Byte(), Optional associatedData As Byte() = Nothing)
            If _disposed Then Throw New ObjectDisposedException(NameOf(AesGcm))
            If nonce Is Nothing Then Throw New ArgumentNullException(NameOf(nonce))
            If nonce.Length <> 12 Then Throw New ArgumentException("Specified nonce is not a valid size for this algorithm.", NameOf(nonce))
            If ciphertext Is Nothing Then Throw New ArgumentNullException(NameOf(ciphertext))
            If tag Is Nothing Then Throw New ArgumentNullException(NameOf(tag))
            If plaintext Is Nothing Then Throw New ArgumentNullException(NameOf(plaintext))
            If plaintext.Length <> ciphertext.Length Then Throw New ArgumentException("Plaintext buffer must match ciphertext length.", NameOf(plaintext))
            If tag.Length <> _tagSize Then Throw New ArgumentException("Tag buffer must match configured tag size.", NameOf(tag))

            Dim input(ciphertext.Length + tag.Length - 1) As Byte
            If ciphertext.Length > 0 Then
                Buffer.BlockCopy(ciphertext, 0, input, 0, ciphertext.Length)
            End If
            Buffer.BlockCopy(tag, 0, input, ciphertext.Length, tag.Length)

            Dim cipher As New GcmBlockCipher(New AesEngine())
            Dim aad As Byte() = If(associatedData, Array.Empty(Of Byte)())
            Dim parameters As New AeadParameters(New KeyParameter(_key), _tagSize * 8, nonce, aad)
            cipher.Init(False, parameters)

            Dim output(Math.Max(0, cipher.GetOutputSize(input.Length)) - 1) As Byte
            Try
                Dim len As Integer = cipher.ProcessBytes(input, 0, input.Length, output, 0)
                cipher.DoFinal(output, len)
                If plaintext.Length > 0 Then
                    Buffer.BlockCopy(output, 0, plaintext, 0, plaintext.Length)
                End If
            Catch ex As InvalidCipherTextException
                If plaintext.Length > 0 Then Array.Clear(plaintext, 0, plaintext.Length)
                Throw New CryptographicException("Authentication tag mismatch.", ex)
            Finally
                CryptographicOperations.ZeroMemory(input)
                CryptographicOperations.ZeroMemory(output)
            End Try
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            If _disposed Then Return
            _disposed = True
            CryptographicOperations.ZeroMemory(_key)
        End Sub

    End Class

    ''' <summary>RFC 5869 HKDF-SHA256 shim for .NET Framework 4.8.</summary>
    Friend NotInheritable Class HKDF

        Private Const HashLen As Integer = 32

        Private Sub New()
        End Sub

        Friend Shared Function Extract(hashAlgorithmName As HashAlgorithmName, ikm As Byte(), Optional salt As Byte() = Nothing) As Byte()
            EnsureSha256(hashAlgorithmName)
            If ikm Is Nothing Then Throw New ArgumentNullException(NameOf(ikm))
            Dim actualSalt As Byte() = If(salt Is Nothing OrElse salt.Length = 0, New Byte(HashLen - 1) {}, salt)
            Using hmac As New HMACSHA256(actualSalt)
                Return hmac.ComputeHash(ikm)
            End Using
        End Function

        Friend Shared Function Expand(hashAlgorithmName As HashAlgorithmName, prk As Byte(), outputLength As Integer, Optional info As Byte() = Nothing) As Byte()
            EnsureSha256(hashAlgorithmName)
            If prk Is Nothing Then Throw New ArgumentNullException(NameOf(prk))
            If outputLength < 0 OrElse outputLength > 255 * HashLen Then
                Throw New ArgumentOutOfRangeException(NameOf(outputLength))
            End If
            If outputLength = 0 Then Return Array.Empty(Of Byte)()

            Dim actualInfo As Byte() = If(info, Array.Empty(Of Byte)())
            Dim okm(outputLength - 1) As Byte
            Dim prev As Byte() = Array.Empty(Of Byte)()
            Dim inputBuf(HashLen + actualInfo.Length) As Byte
            Dim written As Integer = 0
            Dim counter As Integer = 1

            Using hmac As New HMACSHA256(prk)
                Try
                    While written < outputLength
                        Dim offset As Integer = 0
                        If prev.Length > 0 Then
                            Buffer.BlockCopy(prev, 0, inputBuf, 0, prev.Length)
                            offset = prev.Length
                        End If
                        If actualInfo.Length > 0 Then
                            Buffer.BlockCopy(actualInfo, 0, inputBuf, offset, actualInfo.Length)
                            offset += actualInfo.Length
                        End If
                        inputBuf(offset) = CByte(counter)
                        offset += 1

                        Dim block As Byte() = hmac.ComputeHash(inputBuf, 0, offset)
                        Dim toCopy As Integer = Math.Min(HashLen, outputLength - written)
                        Buffer.BlockCopy(block, 0, okm, written, toCopy)
                        written += toCopy
                        If prev.Length > 0 Then Array.Clear(prev, 0, prev.Length)
                        prev = block
                        counter += 1
                    End While
                    Return okm
                Finally
                    If prev.Length > 0 Then Array.Clear(prev, 0, prev.Length)
                    Array.Clear(inputBuf, 0, inputBuf.Length)
                End Try
            End Using
        End Function

        Friend Shared Function DeriveKey(hashAlgorithmName As HashAlgorithmName, ikm As Byte(), outputLength As Integer, Optional salt As Byte() = Nothing, Optional info As Byte() = Nothing) As Byte()
            Dim prk As Byte() = Extract(hashAlgorithmName, ikm, salt)
            Try
                Return Expand(hashAlgorithmName, prk, outputLength, info)
            Finally
                Array.Clear(prk, 0, prk.Length)
            End Try
        End Function

        Private Shared Sub EnsureSha256(hashAlgorithmName As HashAlgorithmName)
            If hashAlgorithmName <> HashAlgorithmName.SHA256 Then
                Throw New NotSupportedException("Only SHA256 is supported by the net48 HKDF shim.")
            End If
        End Sub

    End Class

    ''' <summary>Constant-time comparison and zeroing shim for .NET Framework 4.8.</summary>
    Friend NotInheritable Class CryptographicOperations

        Private Sub New()
        End Sub

        <MethodImpl(MethodImplOptions.NoInlining Or MethodImplOptions.NoOptimization)>
        Friend Shared Function FixedTimeEquals(left As Byte(), right As Byte()) As Boolean
            If left Is Nothing OrElse right Is Nothing Then Return left Is right
            If left.Length <> right.Length Then Return False
            Dim diff As Integer = 0
            For i As Integer = 0 To left.Length - 1
                diff = diff Or (CInt(left(i)) Xor CInt(right(i)))
            Next
            Return diff = 0
        End Function

        <MethodImpl(MethodImplOptions.NoInlining Or MethodImplOptions.NoOptimization)>
        Friend Shared Sub ZeroMemory(buffer As Byte())
            If buffer Is Nothing OrElse buffer.Length = 0 Then Return
            Array.Clear(buffer, 0, buffer.Length)
        End Sub

    End Class

End Namespace

Namespace Global.System.IO.Pipes

    Friend NotInheritable Class NamedPipeServerStreamAcl

        Private Sub New()
        End Sub

        Friend Shared Function Create(pipeName As String,
                                      direction As PipeDirection,
                                      maxNumberOfServerInstances As Integer,
                                      transmissionMode As PipeTransmissionMode,
                                      options As PipeOptions,
                                      inBufferSize As Integer,
                                      outBufferSize As Integer,
                                      pipeSecurity As PipeSecurity) As NamedPipeServerStream
            Return New NamedPipeServerStream(pipeName, direction, maxNumberOfServerInstances, transmissionMode, options, inBufferSize, outBufferSize, pipeSecurity)
        End Function

    End Class

End Namespace

''' <summary>Extension-method polyfills for .NET Framework 4.8 (Friend-only).</summary>
Friend Module ExchangeNet48Extensions

    <Extension>
    Friend Function ExportSubjectPublicKeyInfo(publicKey As PublicKey) As Byte()
        If publicKey Is Nothing Then Throw New ArgumentNullException(NameOf(publicKey))
        Dim algOid As New DerObjectIdentifier(publicKey.Oid.Value)
        Dim parameters As Asn1Encodable = Nothing
        If publicKey.EncodedParameters IsNot Nothing AndAlso publicKey.EncodedParameters.RawData IsNot Nothing AndAlso publicKey.EncodedParameters.RawData.Length > 0 Then
            parameters = Asn1Object.FromByteArray(publicKey.EncodedParameters.RawData)
        End If
        Dim algId As New AlgorithmIdentifier(algOid, parameters)
        Dim spki As New SubjectPublicKeyInfo(algId, publicKey.EncodedKeyValue.RawData)
        Return spki.GetDerEncoded()
    End Function

    <Extension>
    Friend Async Function WaitAsync(task As Task, cancellationToken As CancellationToken) As Task
        If task Is Nothing Then Throw New ArgumentNullException(NameOf(task))
        If task.IsCompleted OrElse Not cancellationToken.CanBeCanceled Then
            Await task.ConfigureAwait(False)
            Return
        End If
        Dim tcs As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
        Using reg As CancellationTokenRegistration = cancellationToken.Register(Sub(state) DirectCast(state, TaskCompletionSource(Of Boolean)).TrySetResult(True), tcs)
            Dim finished As Task = Await System.Threading.Tasks.Task.WhenAny(task, tcs.Task).ConfigureAwait(False)
            If Object.ReferenceEquals(finished, tcs.Task) Then
                Throw New OperationCanceledException(cancellationToken)
            End If
        End Using
        Await task.ConfigureAwait(False)
    End Function

    <Extension>
    Friend Async Function WaitAsync(Of T)(task As Task(Of T), cancellationToken As CancellationToken) As Task(Of T)
        If task Is Nothing Then Throw New ArgumentNullException(NameOf(task))
        If task.IsCompleted OrElse Not cancellationToken.CanBeCanceled Then
            Return Await task.ConfigureAwait(False)
        End If
        Dim tcs As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
        Using reg As CancellationTokenRegistration = cancellationToken.Register(Sub(state) DirectCast(state, TaskCompletionSource(Of Boolean)).TrySetResult(True), tcs)
            Dim finished As Task = Await System.Threading.Tasks.Task.WhenAny(task, tcs.Task).ConfigureAwait(False)
            If Object.ReferenceEquals(finished, tcs.Task) Then
                Throw New OperationCanceledException(cancellationToken)
            End If
        End Using
        Return Await task.ConfigureAwait(False)
    End Function

    <Extension>
    Friend Function ReadAsStringAsync(content As HttpContent, cancellationToken As CancellationToken) As Task(Of String)
        If content Is Nothing Then Throw New ArgumentNullException(NameOf(content))
        Return content.ReadAsStringAsync().WaitAsync(cancellationToken)
    End Function

    <Extension>
    Friend Function ReadAsByteArrayAsync(content As HttpContent, cancellationToken As CancellationToken) As Task(Of Byte())
        If content Is Nothing Then Throw New ArgumentNullException(NameOf(content))
        Return content.ReadAsByteArrayAsync().WaitAsync(cancellationToken)
    End Function

    <Extension>
    Friend Function ReadAsStreamAsync(content As HttpContent, cancellationToken As CancellationToken) As Task(Of Stream)
        If content Is Nothing Then Throw New ArgumentNullException(NameOf(content))
        Return content.ReadAsStreamAsync().WaitAsync(cancellationToken)
    End Function

    <Extension>
    Friend Sub ReadExactly(stream As Stream, buffer As Byte(), offset As Integer, count As Integer)
        If stream Is Nothing Then Throw New ArgumentNullException(NameOf(stream))
        If buffer Is Nothing Then Throw New ArgumentNullException(NameOf(buffer))
        If offset < 0 OrElse count < 0 OrElse offset > buffer.Length - count Then Throw New ArgumentOutOfRangeException(NameOf(count))
        Dim total As Integer = 0
        While total < count
            Dim n As Integer = stream.Read(buffer, offset + total, count - total)
            If n <= 0 Then Throw New EndOfStreamException("Reached end of stream before reading the requested byte count.")
            total += n
        End While
    End Sub

    <Extension>
    Friend Async Function ConnectAsync(socket As Socket, host As String, port As Integer, cancellationToken As CancellationToken) As Task
        If socket Is Nothing Then Throw New ArgumentNullException(NameOf(socket))
        If cancellationToken.IsCancellationRequested Then Throw New OperationCanceledException(cancellationToken)
        Dim connectTask As Task = socket.ConnectAsync(host, port)
        If Not cancellationToken.CanBeCanceled Then
            Await connectTask.ConfigureAwait(False)
            Return
        End If
        Using reg As CancellationTokenRegistration = cancellationToken.Register(Sub(state)
                                                                                    Try
                                                                                        DirectCast(state, Socket).Dispose()
                                                                                    Catch
                                                                                    End Try
                                                                                End Sub, socket)
            Try
                Await connectTask.ConfigureAwait(False)
            Catch ex As ObjectDisposedException When cancellationToken.IsCancellationRequested
                Throw New OperationCanceledException(cancellationToken)
            Catch ex As SocketException When cancellationToken.IsCancellationRequested
                Throw New OperationCanceledException(cancellationToken)
            End Try
        End Using
    End Function

    <Extension>
    Friend Async Function AcceptTcpClientAsync(listener As TcpListener, cancellationToken As CancellationToken) As Task(Of TcpClient)
        If listener Is Nothing Then Throw New ArgumentNullException(NameOf(listener))
        If cancellationToken.IsCancellationRequested Then Throw New OperationCanceledException(cancellationToken)
        Dim acceptTask As Task(Of TcpClient) = listener.AcceptTcpClientAsync()
        If Not cancellationToken.CanBeCanceled Then
            Return Await acceptTask.ConfigureAwait(False)
        End If
        Dim tcs As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
        Using reg As CancellationTokenRegistration = cancellationToken.Register(Sub(state) DirectCast(state, TaskCompletionSource(Of Boolean)).TrySetResult(True), tcs)
            Dim finished As Task = Await Task.WhenAny(acceptTask, tcs.Task).ConfigureAwait(False)
            If Object.ReferenceEquals(finished, tcs.Task) Then
                Throw New OperationCanceledException(cancellationToken)
            End If
        End Using
        Return Await acceptTask.ConfigureAwait(False)
    End Function

End Module
