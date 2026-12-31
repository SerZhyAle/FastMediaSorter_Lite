#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Linq
Imports System.Runtime.Intrinsics.X86
Imports System.Text
Imports System.Threading.Tasks
Imports Org.BouncyCastle.Crypto.Generators
Imports Org.BouncyCastle.Crypto.Parameters
Imports Xunit

''' <summary>
''' Verifies <see cref="FdSecArgon2id"/> against RFC 9106 §5.3, BouncyCastle 2.7.0,
''' the FDSEC v1 roots, backend parity (AVX2/SSE2/Scalar), parameter guards, and
''' single-derivation serialization (FMSWIN-1527).
''' </summary>
Public Class FdSecArgon2idTests

    Private Const Rfc9106ExpectedHex As String =
        "0d640df58d78766c08c037a34a8b53c9d01ef0452d75b65eb52520e96b01e659"

    Private Const FdSecSlowRootHex As String =
        "77b4cae0634231630e558e7629adaedb462e6debd78d4726baf28030e741eb9a"

    Private Const FdSecEmptyRootHex As String =
        "a4fa5d8647ba2dc9bcdc725ececfef8b26cc6a7f1b04e2a251e707fac6eff229"

    Private Const FdSecEmptySaltHex As String =
        "62c319f8649d23159c0944fcb91b9b8f"

    Private Shared Function SupportedBackends() As Argon2idBackend()
        Dim list As New List(Of Argon2idBackend) From {Argon2idBackend.Auto, Argon2idBackend.Scalar}
        If Sse2.IsSupported Then list.Add(Argon2idBackend.Sse2)
        If Avx2.IsSupported Then list.Add(Argon2idBackend.Avx2)
        Return list.ToArray()
    End Function

    Private Shared Function BouncyCastleArgon2id(password As Byte(), salt As Byte(),
                                                 iterations As Integer, memoryKib As Integer,
                                                 lanes As Integer, outputLength As Integer,
                                                 Optional secret As Byte() = Nothing,
                                                 Optional ad As Byte() = Nothing) As Byte()
        Dim builder As New Argon2Parameters.Builder(Argon2Parameters.Argon2id)
        builder.WithVersion(Argon2Parameters.Version13)
        builder.WithIterations(iterations)
        builder.WithMemoryAsKB(memoryKib)
        builder.WithParallelism(lanes)
        builder.WithSalt(salt)
        If secret IsNot Nothing AndAlso secret.Length > 0 Then builder.WithSecret(secret)
        If ad IsNot Nothing AndAlso ad.Length > 0 Then builder.WithAdditional(ad)

        Dim generator As New Argon2BytesGenerator()
        generator.Init(builder.Build())
        Dim output(outputLength - 1) As Byte
        generator.GenerateBytes(password, output)
        Return output
    End Function

    Private Shared Function ToHex(bytes As Byte()) As String
        Return String.Concat(bytes.Select(Function(b) b.ToString("x2")))
    End Function

    Private Shared Function FromHex(text As String) As Byte()
        Dim bytes(text.Length \ 2 - 1) As Byte
        For i As Integer = 0 To bytes.Length - 1
            bytes(i) = Convert.ToByte(text.Substring(i * 2, 2), 16)
        Next
        Return bytes
    End Function

    <Fact>
    Public Sub Rfc9106_section_5_3_vector_matches_on_every_supported_backend()
        Dim password As Byte() = Enumerable.Repeat(CByte(&H1), 32).ToArray()
        Dim salt As Byte() = Enumerable.Repeat(CByte(&H2), 16).ToArray()
        Dim secret As Byte() = Enumerable.Repeat(CByte(&H3), 8).ToArray()
        Dim ad As Byte() = Enumerable.Repeat(CByte(&H4), 12).ToArray()

        For Each backend As Argon2idBackend In SupportedBackends()
            Dim actual As Byte() = FdSecArgon2id.Derive(password, salt, iterations:=3, memoryKib:=32, lanes:=4,
                                                        outputLength:=32, secret:=secret, associatedData:=ad, backend:=backend)
            Assert.Equal(Rfc9106ExpectedHex, ToHex(actual))
        Next
    End Sub

    <Theory>
    <InlineData(1, 32, 1, 32)>
    <InlineData(2, 64, 2, 32)>
    <InlineData(3, 35, 4, 32)>     ' non-multiple memoryKib (m=35 -> m'=32 while H_0 uses 35)
    <InlineData(1, 2176, 4, 32)>   ' segmentLength=136 (>128) tests address-block rollover
    <InlineData(2, 64, 8, 32)>
    <InlineData(1, 32, 4, 4)>      ' H' short output minimum
    <InlineData(1, 32, 4, 16)>
    <InlineData(1, 32, 4, 64)>     ' H' boundary
    <InlineData(1, 32, 4, 65)>     ' H' long output (>64)
    <InlineData(1, 32, 4, 100)>    ' H' multi-block long output
    Public Sub Matrix_matches_bouncycastle_on_every_supported_backend(iterations As Integer, memoryKib As Integer,
                                                                      lanes As Integer, outputLength As Integer)
        Dim password As Byte() = Encoding.UTF8.GetBytes("test-passphrase-for-argon2id-parity")
        Dim salt As Byte() = Enumerable.Range(10, 16).Select(Function(i) CByte(i)).ToArray()
        Dim expected As String = ToHex(BouncyCastleArgon2id(password, salt, iterations, memoryKib, lanes, outputLength))

        For Each backend As Argon2idBackend In SupportedBackends()
            Dim actual As String = ToHex(FdSecArgon2id.Derive(password, salt, iterations, memoryKib, lanes,
                                                              outputLength, backend:=backend))
            Assert.Equal(expected, actual)
        Next
    End Sub

    <Fact>
    Public Sub Empty_password_matches_bouncycastle_on_every_supported_backend()
        Dim salt As Byte() = FromHex(FdSecEmptySaltHex)
        Dim expected As String = ToHex(BouncyCastleArgon2id(Array.Empty(Of Byte)(), salt, 3, 64, 4, 32))

        For Each backend As Argon2idBackend In SupportedBackends()
            Dim actual As String = ToHex(FdSecArgon2id.Derive(Array.Empty(Of Byte)(), salt, 3, 64, 4,
                                                              32, backend:=backend))
            Assert.Equal(expected, actual)
        Next
    End Sub

    <Fact>
    Public Sub Fdsec_v1_roots_match_on_auto_and_supported_simd_backends()
        Dim salt As Byte() = FromHex(FdSecEmptySaltHex)
        Dim slowPwd As Byte() = FdSecKdf.NormalizeCredential("correct horse battery staple")
        Dim emptyPwd As Byte() = FdSecKdf.NormalizeCredential("")

        Dim fastBackends As New List(Of Argon2idBackend) From {Argon2idBackend.Auto}
        If Sse2.IsSupported Then fastBackends.Add(Argon2idBackend.Sse2)
        If Avx2.IsSupported Then fastBackends.Add(Argon2idBackend.Avx2)

        For Each backend As Argon2idBackend In fastBackends
            Dim slow As Byte() = FdSecArgon2id.Derive(slowPwd, salt, 3, 65536, 4, 32, backend:=backend)
            Assert.Equal(FdSecSlowRootHex, ToHex(slow))
            Dim empty As Byte() = FdSecArgon2id.Derive(emptyPwd, salt, 3, 65536, 4, 32, backend:=backend)
            Assert.Equal(FdSecEmptyRootHex, ToHex(empty))
        Next
    End Sub

    <Theory>
    <InlineData(0, 32, 4, 32)>
    <InlineData(1, 31, 4, 32)>
    <InlineData(1, 32, 0, 32)>
    <InlineData(1, 32, 4, 3)>
    Public Sub Invalid_parameters_throw_argument_out_of_range(iterations As Integer, memoryKib As Integer,
                                                              lanes As Integer, outputLength As Integer)
        Assert.Throws(Of ArgumentOutOfRangeException)(
            Sub() FdSecArgon2id.Derive(Array.Empty(Of Byte)(), New Byte(15) {}, iterations, memoryKib, lanes, outputLength))
    End Sub

    <Fact>
    Public Async Function Concurrent_derive_root_calls_return_exact_v1_roots() As Task
        Dim salt As Byte() = FromHex(FdSecEmptySaltHex)
        Dim slowPwd As Byte() = FdSecKdf.NormalizeCredential("correct horse battery staple")
        Dim tasks As Task(Of Byte())() = {
            Task.Run(Function() FdSecKdf.DeriveRoot(slowPwd, salt, Nothing)),
            Task.Run(Function() FdSecKdf.DeriveRoot(slowPwd, salt, Nothing))
        }
        Dim results As Byte()() = Await Task.WhenAll(tasks)
        Assert.Equal(FdSecSlowRootHex, ToHex(results(0)))
        Assert.Equal(FdSecSlowRootHex, ToHex(results(1)))
    End Function

End Class
#End If
