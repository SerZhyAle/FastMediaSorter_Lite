#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit

Public Class ExchangeCircleStoreTests

    Private NotInheritable Class FailingCipher
        Implements IExchangeSecretCipher

        Public Fail As Boolean

        Public Function Protect(plain As Byte()) As Byte() Implements IExchangeSecretCipher.Protect
            If Fail Then Throw New CryptographicException("dpapi unavailable")
            Dim out(plain.Length - 1) As Byte
            For i As Integer = 0 To plain.Length - 1
                out(i) = CByte(plain(i) Xor &HA5)
            Next
            Return out
        End Function

        Public Function Unprotect(blob As Byte()) As Byte() Implements IExchangeSecretCipher.Unprotect
            If Fail Then Throw New CryptographicException("dpapi unavailable")
            Return Protect(blob)
        End Function
    End Class

    Private Shared Function TempDir() As String
        Return Path.Combine(Path.GetTempPath(), "fms-circle-store-" & Guid.NewGuid().ToString("N"))
    End Function

    Private Shared Function MakeState(epoch As UInteger, Optional boxHash As String = "",
                                      Optional removed As String() = Nothing) As ExchangeCircleState
        Dim state As ExchangeCircleState = Nothing
        Dim circleId As String = ExchangeIds.NewId()
        Dim secret As Byte() = RandomNumberGenerator.GetBytes(32)
        Assert.True(ExchangeCircleState.TryCreate(circleId, secret, epoch, boxHash, removed, state))
        Return state
    End Function

    <Fact>
    Public Sub Real_dpapi_round_trips_and_stores_no_plaintext_secret_or_id()
        Dim dir As String = TempDir()
        Try
            Dim store As New ExchangeCircleStore(dir, ExchangeCircleStateCipher.Instance)
            Assert.Equal("ExchangeCircleStore", store.ToString())
            Assert.Equal("ExchangeCircleStateCipher", ExchangeCircleStateCipher.Instance.ToString())

            Dim boxHash As String = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("box-1"))).ToLowerInvariant()
            Using original As ExchangeCircleState = MakeState(7UI, boxHash, New String() {"dev-removed-1", "dev-removed-2"})
                Dim originalSecret As Byte() = original.CopySecret()
                Dim originalSecretB64 As String = ExchangeCircleCrypto.EncodeBase64Url(originalSecret)

                Assert.True(store.Save(original))
                Assert.True(store.Exists())
                Assert.Empty(Directory.GetFiles(dir, "*.tmp"))

                Dim rawLatin As String = Encoding.Latin1.GetString(File.ReadAllBytes(store.FilePath))
                Assert.DoesNotContain(originalSecretB64, rawLatin)
                Assert.DoesNotContain(original.CircleId, rawLatin)
                Assert.DoesNotContain(boxHash, rawLatin)
                Assert.DoesNotContain("dev-removed-1", rawLatin)

                Dim loaded As ExchangeCircleState = Nothing
                Assert.True(store.TryLoad(loaded))
                Using loaded
                    Assert.Equal(original.CircleId, loaded.CircleId)
                    Assert.Equal(originalSecret, loaded.CopySecret())
                    Assert.Equal(7UI, loaded.Epoch)
                    Assert.Equal(boxHash, loaded.EpochBoxHash)
                    Assert.Equal(New String() {"dev-removed-1", "dev-removed-2"}, loaded.RemovedDeviceIds)
                End Using
            End Using
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub Circle_dpapi_entropy_is_isolated_from_token_and_device_key_ciphers()
        Dim plain As Byte() = Encoding.UTF8.GetBytes("isolated-circle-payload")
        Dim circleBlob As Byte() = ExchangeCircleStateCipher.Instance.Protect(plain)
        Dim tokenBlob As Byte() = ExchangeDpapiCipher.Instance.Protect(plain)
        Dim keyBlob As Byte() = ExchangeDeviceKeyCipher.Instance.Protect(plain)

        Assert.Throws(Of CryptographicException)(Function() ExchangeDpapiCipher.Instance.Unprotect(circleBlob))
        Assert.Throws(Of CryptographicException)(Function() ExchangeDeviceKeyCipher.Instance.Unprotect(circleBlob))
        Assert.Throws(Of CryptographicException)(Function() ExchangeCircleStateCipher.Instance.Unprotect(tokenBlob))
        Assert.Throws(Of CryptographicException)(Function() ExchangeCircleStateCipher.Instance.Unprotect(keyBlob))
    End Sub

    <Fact>
    Public Sub Dormant_reads_and_delete_create_no_directory_or_file()
        Dim dir As String = TempDir()
        Dim store As New ExchangeCircleStore(dir, ExchangeCircleStateCipher.Instance)
        Dim loaded As ExchangeCircleState = Nothing
        Assert.False(store.Exists())
        Assert.False(store.TryLoad(loaded))
        Assert.Null(loaded)
        Assert.True(store.TryDelete())
        store.Delete()
        Assert.False(Directory.Exists(dir))
    End Sub

    <Fact>
    Public Sub Save_replaces_atomically_and_cipher_failure_or_corruption_fails_safely()
        Dim dir As String = TempDir()
        Try
            Dim cipher As New FailingCipher() With {.Fail = True}
            Dim store As New ExchangeCircleStore(dir, cipher)
            Using s1 As ExchangeCircleState = MakeState(1UI)
                Assert.False(store.Save(s1))
                Assert.False(Directory.Exists(dir))
                Assert.False(store.Exists())

                cipher.Fail = False
                Assert.True(store.Save(s1))
                Using s2 As ExchangeCircleState = MakeState(2UI)
                    Assert.True(store.Save(s2))
                    Dim loaded As ExchangeCircleState = Nothing
                    Assert.True(store.TryLoad(loaded))
                    Using loaded
                        Assert.Equal(s2.CircleId, loaded.CircleId)
                        Assert.Equal(2UI, loaded.Epoch)
                    End Using
                End Using

                ' Corrupt file -> TryLoad returns False
                File.WriteAllBytes(store.FilePath, New Byte() {1, 2, 3, 4})
                Dim bad As ExchangeCircleState = Nothing
                Assert.False(store.TryLoad(bad))
                Assert.Null(bad)

                ' Wrong magic -> TryLoad returns False
                File.WriteAllBytes(store.FilePath, cipher.Protect(Encoding.UTF8.GetBytes("WRONG1" & vbLf & "{}")))
                Assert.False(store.TryLoad(bad))

                ' Empty file -> TryLoad returns False
                File.WriteAllBytes(store.FilePath, Array.Empty(Of Byte)())
                Assert.False(store.TryLoad(bad))

                ' Delete removes file
                Assert.True(store.TryDelete())
                Assert.False(store.Exists())
            End Using
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub Memory_store_round_trips_defensively_and_deletes_cleanly()
        Dim mem As New ExchangeMemoryCircleStore()
        Assert.Equal("ExchangeMemoryCircleStore", mem.ToString())
        Assert.False(mem.Exists())

        Dim loaded As ExchangeCircleState = Nothing
        Assert.False(mem.TryLoad(loaded))

        Using s1 As ExchangeCircleState = MakeState(4UI, "", New String() {"d1"})
            Dim secret1 As Byte() = s1.CopySecret()
            Assert.True(mem.Save(s1))
            s1.Wipe()
            Assert.True(mem.Exists())

            Assert.True(mem.TryLoad(loaded))
            Using loaded
                Assert.Equal(secret1, loaded.CopySecret())
                Assert.Equal(4UI, loaded.Epoch)
                Assert.Equal(New String() {"d1"}, loaded.RemovedDeviceIds)
            End Using

            mem.Delete()
            Assert.False(mem.Exists())
            Assert.False(mem.TryLoad(loaded))
        End Using
    End Sub

    Private NotInheritable Class PassthroughCipher
        Implements IExchangeSecretCipher

        Public Function Protect(plain As Byte()) As Byte() Implements IExchangeSecretCipher.Protect
            Return CType(plain.Clone(), Byte())
        End Function

        Public Function Unprotect(blob As Byte()) As Byte() Implements IExchangeSecretCipher.Unprotect
            Return CType(blob.Clone(), Byte())
        End Function
    End Class

    <Fact>
    Public Sub Pre_change_circle_state_fixture_reads_and_writes_byte_identically()
        Dim dir As String = TempDir()
        Dim freshDir As String = TempDir()
        Try
            Directory.CreateDirectory(dir)
            Dim fixtureBytes As Byte() = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestData", "exchangekit-compat-fixtures", "0.10.0", "circle-state.txt"))
            Dim cipher As New PassthroughCipher()
            Dim store As New ExchangeCircleStore(dir, cipher)
            File.WriteAllBytes(store.FilePath, fixtureBytes)

            Dim loaded As ExchangeCircleState = Nothing
            Assert.True(store.TryLoad(loaded))
            Using loaded
                Dim fresh As New ExchangeCircleStore(freshDir, cipher)
                Assert.True(fresh.Save(loaded))
                Assert.Equal(fixtureBytes, File.ReadAllBytes(fresh.FilePath))
                Assert.Empty(Directory.GetFiles(freshDir, "*.tmp"))
            End Using
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
            If Directory.Exists(freshDir) Then Directory.Delete(freshDir, True)
        End Try
    End Sub

    <Fact>
    Public Sub Save_retries_transient_lock_and_keeps_old_file_on_persistent_lock()
        Dim dir As String = TempDir()
        Try
            Dim store As New ExchangeCircleStore(dir, ExchangeCircleStateCipher.Instance)
            Using s1 As ExchangeCircleState = MakeState(1UI), s2 As ExchangeCircleState = MakeState(2UI), s3 As ExchangeCircleState = MakeState(3UI)
                Assert.True(store.Save(s1))
                Dim locked As New ManualResetEventSlim(False)
                Dim release As New ManualResetEventSlim(False)
                Dim holder As Task = Task.Run(
                    Sub()
                        Using fs As New FileStream(store.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read)
                            locked.Set()
                            release.Wait(2000)
                        End Using
                    End Sub)
                Assert.True(locked.Wait(2000))
                Dim releaser As Task = Task.Run(
                    Sub()
                        Thread.Sleep(120)
                        release.Set()
                    End Sub)
                Assert.True(store.Save(s2))
                Task.WaitAll(holder, releaser)
                Dim loaded As ExchangeCircleState = Nothing
                Assert.True(store.TryLoad(loaded))
                Using loaded
                    Assert.Equal(2UI, loaded.Epoch)
                End Using
                Assert.Empty(Directory.GetFiles(dir, "*.tmp"))

                Dim before As Byte() = File.ReadAllBytes(store.FilePath)
                Using persistent As New FileStream(store.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read)
                    Assert.False(store.Save(s3))
                End Using
                Assert.Equal(before, File.ReadAllBytes(store.FilePath))
                Assert.Empty(Directory.GetFiles(dir, "*.tmp"))
            End Using
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        End Try
    End Sub

End Class
#End If
