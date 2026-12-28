Option Strict On

Imports System.IO
Imports System.Reflection
Imports System.Security.Cryptography
Imports System.Text
Imports System.Windows.Forms
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' The keeping of account passwords (ExchangeAccountPasswordStore, ExchangeSettings.KeepAccountPasswords): off by default, a DPAPI
''' file that is never readable text, one password per login, a damaged or foreign file reads as nothing, a refused protection saves
''' nothing and says so, and the dialogs tell the truth about whether a password can be shown again. The dialogs are built and
''' inspected, never shown: a shown MessageBox would stop a test run.
''' </summary>
Public Class ExchangeAccountPasswordStoreTests

    Private Const Alice As String = "alice"
    Private Const Bob As String = "bob"
    Private Const PwAlice As String = "Abcdefghi1"
    Private Const PwBob As String = "Zyxwvuts9Q"

    Private Shared Function NewFolder() As String
        Return Path.Combine(Path.GetTempPath(), "fms-account-passwords-" & Guid.NewGuid().ToString("N"))
    End Function

    Private Shared Sub Cleanup(folder As String)
        Try
            If Directory.Exists(folder) Then Directory.Delete(folder, True)
        Catch ex As IOException
        End Try
    End Sub

    Private Shared Function Field(Of T)(obj As Object, name As String) As T
        Return DirectCast(obj.GetType().GetField(name, BindingFlags.Instance Or BindingFlags.NonPublic).GetValue(obj), T)
    End Function

    ''' <summary>A protection that is always refused, as a damaged profile or a locked key store would refuse it.</summary>
    Friend NotInheritable Class RefusingCipher
        Implements IExchangeSecretCipher

        Public Function Protect(plain As Byte()) As Byte() Implements IExchangeSecretCipher.Protect
            Throw New CryptographicException("refused by the test")
        End Function

        Public Function Unprotect(blob As Byte()) As Byte() Implements IExchangeSecretCipher.Unprotect
            Throw New CryptographicException("refused by the test")
        End Function
    End Class

    ' --- the switch ---

    <Fact>
    Public Sub Keeping_is_off_by_default()
        Assert.False((New ExchangeSettings()).KeepAccountPasswords)
    End Sub

    ' --- the file ---

    <Fact>
    Public Sub A_read_or_a_removal_of_nothing_creates_nothing()
        Dim folder As String = NewFolder()
        Try
            Dim store As New ExchangeAccountPasswordStore(folder, New ExchangeDeviceAgentTests.XorCipher())
            Dim got As String = "unset"
            Assert.False(store.TryLoad(Alice, got))
            Assert.Equal("", got)
            Assert.True(store.Remove(Alice))
            store.Clear()
            Assert.False(Directory.Exists(folder))
        Finally
            Cleanup(folder)
        End Try
    End Sub

    <Fact>
    Public Sub Each_login_keeps_its_own_password_and_a_new_save_replaces_it()
        Dim folder As String = NewFolder()
        Try
            Dim store As New ExchangeAccountPasswordStore(folder, New ExchangeDeviceAgentTests.XorCipher())
            Assert.True(store.Save(Alice, PwAlice))
            Assert.True(store.Save(Bob, PwBob))
            Dim got As String = ""
            Assert.True(store.TryLoad(Alice, got))
            Assert.Equal(PwAlice, got)
            Assert.True(store.TryLoad(Bob, got))
            Assert.Equal(PwBob, got)
            Assert.False(store.TryLoad("carol", got))
            Assert.Equal("", got)
            Assert.True(store.Save(Alice, PwBob))
            Assert.True(store.TryLoad(Alice, got))
            Assert.Equal(PwBob, got)
        Finally
            Cleanup(folder)
        End Try
    End Sub

    <Fact>
    Public Sub The_file_is_protected_text_holding_neither_the_password_nor_the_login()
        Dim folder As String = NewFolder()
        Try
            Dim store As New ExchangeAccountPasswordStore(folder, Nothing)   ' the real DPAPI cipher
            Assert.True(store.Save(Alice, PwAlice))
            Dim raw As String = Encoding.Latin1.GetString(File.ReadAllBytes(store.FilePath))
            Assert.DoesNotContain(PwAlice, raw, StringComparison.Ordinal)
            Assert.DoesNotContain(Alice, raw, StringComparison.Ordinal)
            Dim got As String = ""
            Assert.True(store.TryLoad(Alice, got))
            Assert.Equal(PwAlice, got)
        Finally
            Cleanup(folder)
        End Try
    End Sub

    <Fact>
    Public Sub Remove_forgets_one_login_and_the_last_removal_deletes_the_file()
        Dim folder As String = NewFolder()
        Try
            Dim store As New ExchangeAccountPasswordStore(folder, New ExchangeDeviceAgentTests.XorCipher())
            Assert.True(store.Save(Alice, PwAlice))
            Assert.True(store.Save(Bob, PwBob))
            Assert.True(store.Remove(Alice))
            Dim got As String = ""
            Assert.False(store.TryLoad(Alice, got))
            Assert.True(store.TryLoad(Bob, got))
            Assert.Equal(PwBob, got)
            Assert.True(File.Exists(store.FilePath))
            Assert.True(store.Remove(Bob))
            Assert.False(File.Exists(store.FilePath))
        Finally
            Cleanup(folder)
        End Try
    End Sub

    <Fact>
    Public Sub Clear_removes_every_kept_password_at_once()
        Dim folder As String = NewFolder()
        Try
            Dim store As New ExchangeAccountPasswordStore(folder, New ExchangeDeviceAgentTests.XorCipher())
            Assert.True(store.Save(Alice, PwAlice))
            Assert.True(store.Save(Bob, PwBob))
            store.Clear()
            Assert.False(File.Exists(store.FilePath))
            Dim got As String = ""
            Assert.False(store.TryLoad(Alice, got))
            Assert.False(store.TryLoad(Bob, got))
        Finally
            Cleanup(folder)
        End Try
    End Sub

    <Fact>
    Public Sub A_damaged_file_reads_as_nothing_and_a_save_replaces_it()
        Dim folder As String = NewFolder()
        Try
            Directory.CreateDirectory(folder)
            Dim store As New ExchangeAccountPasswordStore(folder, Nothing)
            File.WriteAllBytes(store.FilePath, {1, 2, 3, 4, 5})
            Dim got As String = ""
            Assert.False(store.TryLoad(Alice, got))
            Assert.Equal("", got)
            Assert.True(store.Save(Alice, PwAlice))
            Assert.True(store.TryLoad(Alice, got))
            Assert.Equal(PwAlice, got)
        Finally
            Cleanup(folder)
        End Try
    End Sub

    <Fact>
    Public Sub A_refused_protection_saves_nothing_and_says_so()
        Dim folder As String = NewFolder()
        Try
            Dim store As New ExchangeAccountPasswordStore(folder, New RefusingCipher())
            Assert.False(store.Save(Alice, PwAlice))
            Assert.False(File.Exists(store.FilePath))
            ' the protection comes before anything is created, so not even the folder is
            Assert.False(Directory.Exists(folder))
        Finally
            Cleanup(folder)
        End Try
    End Sub

    <Fact>
    Public Sub An_empty_login_or_password_is_refused()
        Dim folder As String = NewFolder()
        Try
            Dim store As New ExchangeAccountPasswordStore(folder, New ExchangeDeviceAgentTests.XorCipher())
            Assert.False(store.Save("", PwAlice))
            Assert.False(store.Save(Alice, ""))
            Assert.False(File.Exists(store.FilePath))
        Finally
            Cleanup(folder)
        End Try
    End Sub

    ' --- the rule, in the source ---

    <Fact>
    Public Sub The_store_is_a_file_under_dpapi_and_never_the_registry_or_a_log()
        Dim code As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource("Core\ExchangeAccountPasswordStore.vb"))
        For Each forbidden As String In {"SaveSetting(", "GetSetting(", "Registry", "AppFileLogger", "Debug.WriteLine", "Console."}
            Assert.DoesNotContain(forbidden, code)
        Next
        Assert.Contains("ProtectedData.Protect(", code)
        Assert.Contains("ProtectedData.Unprotect(", code)
    End Sub

    <Fact>
    Public Sub The_generated_dialog_names_the_administrator_and_the_invited_not_an_account_owner()
        Dim titles As New HashSet(Of String)(StringComparer.Ordinal)
        For Each subject As ExchangePasswordSubject In [Enum].GetValues(Of ExchangePasswordSubject)()
            titles.Add(ExchangeText.GenerateTitle(subject))
        Next
        Assert.True(titles.Count >= 2)   ' the administrator's dialog is not titled as an account's
        Assert.NotEqual(ExchangeText.GenerateIntro(ExchangePasswordSubject.Account), ExchangeText.GenerateIntro(ExchangePasswordSubject.Administrator))
        Assert.NotEqual(ExchangeText.GenerateIntro(ExchangePasswordSubject.Account), ExchangeText.GenerateIntro(ExchangePasswordSubject.SharedInvitation))
        Assert.Equal(ExchangeText.GenerateIntro(), ExchangeText.GenerateIntro(ExchangePasswordSubject.Account))
    End Sub

    ' --- Sza.AtomicFile migration (FMSWIN-1407) ---

    <Fact>
    Public Sub PreChangeFixture_ReadsUnchanged_AndResavesByteIdentically()
        Dim folder As String = NewFolder()
        Try
            Dim cipher As New ExchangeDeviceAgentTests.XorCipher()
            Dim expected As Byte() = cipher.Protect(Encoding.UTF8.GetBytes("FMSXPWD1" & vbLf & "{""alice"":""Abcdefghi1""}"))
            Directory.CreateDirectory(folder)
            Dim store As New ExchangeAccountPasswordStore(folder, cipher)
            File.WriteAllBytes(store.FilePath, expected)

            Dim got As String = ""
            Assert.True(store.TryLoad(Alice, got))
            Assert.Equal(PwAlice, got)
            Assert.Equal(expected, File.ReadAllBytes(store.FilePath))

            Assert.True(store.Save(Alice, PwAlice))
            Assert.Equal(expected, File.ReadAllBytes(store.FilePath))
            Assert.Empty(Directory.GetFiles(folder, "*.tmp"))
        Finally
            Cleanup(folder)
        End Try
    End Sub

    <Fact>
    Public Sub Save_RetriesTransientLock_AndReturnsFalseOnPersistentLockWithoutTmpLeak()
        Dim folder As String = NewFolder()
        Try
            Dim store As New ExchangeAccountPasswordStore(folder, New ExchangeDeviceAgentTests.XorCipher())
            Assert.True(store.Save(Alice, PwAlice))
            Assert.Empty(Directory.GetFiles(folder, "*.tmp"))

            Using ready As New System.Threading.ManualResetEventSlim(False),
                  release As New System.Threading.ManualResetEventSlim(False)
                Dim holder As System.Threading.Tasks.Task = System.Threading.Tasks.Task.Run(
                    Sub()
                        Using lockStream As New FileStream(store.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read)
                            ready.Set()
                            release.Wait(100)
                        End Using
                    End Sub)
                Assert.True(ready.Wait(5000))
                Assert.True(store.Save(Alice, PwBob))
                holder.GetAwaiter().GetResult()
            End Using
            Dim got As String = ""
            Assert.True(store.TryLoad(Alice, got))
            Assert.Equal(PwBob, got)
            Assert.Empty(Directory.GetFiles(folder, "*.tmp"))

            Dim before As Byte() = File.ReadAllBytes(store.FilePath)
            Using lockStream As New FileStream(store.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read)
                Assert.False(store.Save(Alice, PwAlice))
            End Using
            Assert.Equal(before, File.ReadAllBytes(store.FilePath))
            Assert.Empty(Directory.GetFiles(folder, "*.tmp"))
        Finally
            Cleanup(folder)
        End Try
    End Sub

End Class
