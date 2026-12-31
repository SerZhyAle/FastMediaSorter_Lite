#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit

''' <summary>
''' Ticket 180 T-1 and section 3: where the secret of an enrolled device lives. The token is stored under DPAPI in a file, bound to the
''' device id, replaced atomically; the account entry (server, login, pin, device id) is not secret and lives in the settings; neither
''' is ever created by a read (the dormant rule of 204 section 2).
''' </summary>
Public Class ExchangeStoresTests

    ''' <summary>A cipher that does not need Windows: XOR with a fixed key. It can be told to fail.</summary>
    Private NotInheritable Class XorCipher
        Implements IExchangeSecretCipher

        Public Fail As Boolean

        Public Function Protect(plain As Byte()) As Byte() Implements IExchangeSecretCipher.Protect
            If Fail Then Throw New CryptographicException("no key")
            Return plain.Select(Function(b) CByte(b Xor &H5A)).ToArray()
        End Function

        Public Function Unprotect(blob As Byte()) As Byte() Implements IExchangeSecretCipher.Unprotect
            If Fail Then Throw New CryptographicException("no key")
            Return blob.Select(Function(b) CByte(b Xor &H5A)).ToArray()
        End Function
    End Class

    ''' <summary>An in-memory settings port that counts writes and reads.</summary>
    Friend NotInheritable Class MemorySettings
        Implements IExchangeSettingsPort

        Public ReadOnly Values As New Dictionary(Of String, String)(StringComparer.Ordinal)
        Public Writes As Integer
        Public Reads As Integer

        Public Function GetValue(name As String) As String Implements IExchangeSettingsPort.GetValue
            Reads += 1
            Dim v As String = Nothing
            Return If(Values.TryGetValue(name, v), v, "")
        End Function

        Public Sub SetValue(name As String, value As String) Implements IExchangeSettingsPort.SetValue
            Writes += 1
            Values(name) = value
        End Sub

        Public Sub DeleteValue(name As String) Implements IExchangeSettingsPort.DeleteValue
            Writes += 1
            Values.Remove(name)
        End Sub
    End Class

    Private Shared Function TempDir() As String
        Return Path.Combine(Path.GetTempPath(), "fms-exchange-test-" & Guid.NewGuid().ToString("N"))
    End Function

    Private Shared ReadOnly Id As String = New String("D"c, 21) & "A"
    Private Shared ReadOnly Token As String = New String("T"c, 42) & "A"

    <Theory>
    <InlineData(False)>
    <InlineData(True)>
    Public Async Function A_full_entry_store_refuses_additions_before_persisting_or_connecting(register As Boolean) As Task
        Dim settings As New MemorySettings()
        Dim dir As String = TempDir()
        Try
            Dim store As New ExchangeEntryStore(settings, dir, New XorCipher())
            For i As Integer = 1 To ExchangeEntryStore.MaxEntries
                Assert.True(store.Upsert(store.Propose("203.0.113.5:22022", "held" & i.ToString(), "", "viewer")))
            Next
            Dim before As String = settings.GetValue(ExchangeEntryStore.ValueName)
            Dim ports As New ExchangeConsumerPorts With {.Entries = store, .Transport = Nothing}
            Dim result As ExchangeConsumerEnrollResult
            If register Then
                Dim request As New ExchangeConsumerRegisterRequest With {
                    .Server = "203.0.113.5:22022", .Login = "new", .Password = "password", .InvitationCode = "invitation", .PlatformValid = True
                }
                result = Await ExchangeConsumer.RegisterAsync(request, ports, CancellationToken.None)
            Else
                Dim request As New ExchangeConsumerEnrollRequest With {
                    .Server = "203.0.113.5:22022", .Login = "new", .Password = "password", .PlatformValid = True
                }
                result = Await ExchangeConsumer.EnrollAsync(request, ports, CancellationToken.None)
            End If
            Assert.Equal(ExchangeConsumerEnrollOutcome.TooMany, result.Outcome)
            Assert.Equal(ExchangeEntryStore.MaxEntries, settings.Writes)
            Assert.Equal(before, settings.GetValue(ExchangeEntryStore.ValueName))
            Assert.False(Directory.Exists(dir))
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        End Try
    End Function

    <Fact>
    Public Sub A_lower_count_cap_preserves_held_entries_and_allows_updating_each()
        Const server As String = "203.0.113.5:22022"
        Dim settings As New MemorySettings()
        Dim store As New ExchangeEntryStore(settings)
        Dim held = Enumerable.Range(1, ExchangeEntryStore.MaxEntries + 1).
            Select(Function(i) New With {.id = ExchangeEntryStore.NewEntryId(), .x = server, .login = "held" & i.ToString(), .deviceId = ExchangeIds.NewId()}).
            ToArray()
        settings.SetValue(ExchangeEntryStore.ValueName, JsonSerializer.Serialize(held))

        Dim last As ExchangeEntry = store.Find(held.Last().id)
        Assert.NotNull(last)
        Assert.True(store.HasRoomFor(last.Id))
        Assert.True(store.Upsert(last.WithName("Retained")))
        Assert.Equal(held.Length, store.Count())
        Assert.Equal("Retained", store.Find(last.Id).Name)
        Assert.Equal(last.DeviceId, store.Find(last.Id).DeviceId)
        Dim before As String = settings.GetValue(ExchangeEntryStore.ValueName)
        Assert.False(store.Upsert(store.Propose(server, "new", "", "viewer")))
        Assert.Equal(before, settings.GetValue(ExchangeEntryStore.ValueName))
    End Sub

    ' ---------------------------------------------------------------- the token file

    <Fact>
    Public Sub A_token_round_trips_and_the_file_does_not_hold_it_in_the_clear()
        Dim dir As String = TempDir()
        Try
            Dim store As New ExchangeCredentialStore(dir, New XorCipher())
            Assert.True(store.Save(Id, Token))
            Assert.True(store.Exists())
            Dim loaded As String = ""
            Assert.True(store.TryLoad(Id, loaded))
            Assert.Equal(Token, loaded)
            Dim raw As String = Encoding.UTF8.GetString(File.ReadAllBytes(store.FilePath))
            Assert.DoesNotContain(Token, raw)
            Assert.DoesNotContain(Id, raw)
            Assert.Empty(Directory.GetFiles(dir, "*.tmp"))   ' the temporary file did not stay
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub The_real_DPAPI_round_trips_and_its_file_holds_neither_the_token_nor_the_id()
        Dim dir As String = TempDir()
        Try
            Dim store As New ExchangeCredentialStore(dir, ExchangeDpapiCipher.Instance)
            Assert.True(store.Save(Id, Token))
            Dim loaded As String = ""
            Assert.True(store.TryLoad(Id, loaded))
            Assert.Equal(Token, loaded)
            Dim bytes As Byte() = File.ReadAllBytes(store.FilePath)
            Dim latin As String = Encoding.Latin1.GetString(bytes)
            Assert.DoesNotContain(Token, latin)
            Assert.DoesNotContain(Id, latin)
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub A_token_is_bound_to_its_device_id_and_a_damaged_file_loads_nothing()
        Dim dir As String = TempDir()
        Try
            Dim store As New ExchangeCredentialStore(dir, New XorCipher())
            store.Save(Id, Token)
            Dim t As String = "x"
            Assert.False(store.TryLoad(New String("E"c, 21) & "A", t))   ' another device id
            Assert.Equal("", t)
            File.WriteAllBytes(store.FilePath, New Byte() {1, 2, 3, 4})
            Assert.False(store.TryLoad(Id, t))
            File.WriteAllBytes(store.FilePath, Array.Empty(Of Byte)())
            Assert.False(store.TryLoad(Id, t))
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub A_token_that_cannot_be_protected_is_not_stored_at_all()
        Dim dir As String = TempDir()
        Try
            Dim store As New ExchangeCredentialStore(dir, New XorCipher() With {.Fail = True})
            Assert.False(store.Save(Id, Token))
            Assert.False(store.Exists())
            Assert.False(Directory.Exists(dir) AndAlso Directory.GetFiles(dir).Length > 0)
            ' and a malformed id or token is refused before anything is written
            Dim good As New ExchangeCredentialStore(dir, New XorCipher())
            Assert.False(good.Save("short", Token))
            Assert.False(good.Save(Id, "short"))
            Assert.False(good.Exists())
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub Replacing_a_token_is_atomic_and_Delete_forgets_it()
        Dim dir As String = TempDir()
        Try
            Dim store As New ExchangeCredentialStore(dir, New XorCipher())
            store.Save(Id, Token)
            Dim other As String = New String("U"c, 42) & "A"
            Assert.True(store.Save(Id, other))
            Dim t As String = ""
            Assert.True(store.TryLoad(Id, t))
            Assert.Equal(other, t)
            store.Delete()
            Assert.False(store.Exists())
            store.Delete()   ' twice is fine
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub Asking_a_store_for_a_token_that_was_never_saved_creates_no_folder_and_no_file()
        Dim dir As String = TempDir()
        Dim store As New ExchangeCredentialStore(dir, New XorCipher())
        Dim t As String = ""
        Assert.False(store.Exists())
        Assert.False(store.TryLoad(Id, t))
        store.Delete()
        Assert.False(Directory.Exists(dir))
    End Sub

    <Fact>
    Public Sub The_default_folder_is_under_the_products_local_data_and_never_the_registry()
        Dim p As String = ExchangeCredentialStore.DefaultDirectory()
        Assert.EndsWith(Path.Combine("SZA", "FastMediaSorter", "exchange"), p)
        Assert.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), p)
    End Sub

    ' ---------------------------------------------------------------- the account entry

    <Fact>
    Public Sub With_nothing_stored_there_is_no_account_and_reading_writes_nothing()
        Dim port As New MemorySettings()
        Dim store As New ExchangeAccountStore(port)
        Assert.Null(store.Load())
        Assert.False(store.IsConfigured())
        Assert.Equal(0, port.Writes)
        Assert.Empty(port.Values)
    End Sub

    <Fact>
    Public Sub The_device_id_is_created_once_on_first_use_and_then_kept()
        Dim port As New MemorySettings()
        Dim store As New ExchangeAccountStore(port)
        Dim first As String = store.EnsureDeviceId()
        Assert.True(ExchangeIds.IsValidId(first))
        Assert.Equal(first, store.EnsureDeviceId())
        Assert.Equal(1, port.Writes)
        Assert.Equal(first, port.Values(ExchangeAccountStore.DeviceIdName))
        ' an id alone is not an account
        Assert.False(store.IsConfigured())
    End Sub

    <Fact>
    Public Sub An_account_entry_round_trips_and_forgetting_it_keeps_only_the_device_id()
        Dim port As New MemorySettings()
        Dim store As New ExchangeAccountStore(port)
        Dim pin As String = ExchangeTrust.FingerprintOf(New Byte() {1, 2, 3})
        store.Save(New ExchangeAccount("host.example:22022", "alice", pin, ExchangeCertificateKind.Pinned, Id, "My PC"))
        Dim a As ExchangeAccount = store.Load()
        Assert.NotNull(a)
        Assert.Equal("host.example:22022", a.Server)
        Assert.Equal("alice", a.Login)
        Assert.Equal(pin, a.Pin)
        Assert.Equal(ExchangeCertificateKind.Pinned, a.Certificate)
        Assert.Equal(Id, a.DeviceId)
        Assert.Equal("My PC", a.DeviceName)
        Dim addr As ExchangeServerAddress = Nothing
        Assert.True(a.TryGetAddress(addr))
        store.Forget()
        Assert.Null(store.Load())
        Assert.Equal(Id, port.Values(ExchangeAccountStore.DeviceIdName))   ' it names this Windows user, not the account
        Assert.Equal(2, port.Values.Count)                                  ' and the digest of the account that id was saved for
        Assert.True(port.Values.ContainsKey(ExchangeAccountStore.DeviceIdOwnerName))
    End Sub

    <Fact>
    Public Sub A_certificate_the_platform_validates_is_recorded_and_not_pinned()
        Dim port As New MemorySettings()
        Dim store As New ExchangeAccountStore(port)
        store.Save(New ExchangeAccount("host.example:22022", "alice", "", ExchangeCertificateKind.CaSigned, Id, "PC"))
        Dim a As ExchangeAccount = store.Load()
        Assert.Equal(ExchangeCertificateKind.CaSigned, a.Certificate)
        Assert.Equal("", a.Pin)
        Assert.Equal("ca-signed", port.Values(ExchangeAccountStore.CertificateName))
    End Sub

    <Fact>
    Public Sub A_hand_edited_pin_that_is_not_a_fingerprint_reads_as_no_pin()
        Dim port As New MemorySettings()
        Dim store As New ExchangeAccountStore(port)
        store.Save(New ExchangeAccount("h:1", "alice", "SHA256:nonsense", ExchangeCertificateKind.Pinned, Id, "PC"))
        Assert.Equal("", store.Load().Pin)
    End Sub

    <Fact>
    Public Sub Replacing_the_pin_touches_only_the_pin_and_its_kind()
        Dim port As New MemorySettings()
        Dim store As New ExchangeAccountStore(port)
        store.Save(New ExchangeAccount("h:1", "alice", ExchangeTrust.FingerprintOf(New Byte() {1}), ExchangeCertificateKind.Pinned, Id, "PC"))
        Dim newPin As String = ExchangeTrust.FingerprintOf(New Byte() {2})
        store.ReplacePin(newPin, ExchangeCertificateKind.Pinned)
        Dim a As ExchangeAccount = store.Load()
        Assert.Equal(newPin, a.Pin)
        Assert.Equal("alice", a.Login)
    End Sub

    <Fact>
    Public Sub A_hand_edited_server_that_does_not_parse_reaches_nothing()
        Dim a As New ExchangeAccount("not a server", "alice", "", ExchangeCertificateKind.None, Id, "PC")
        Dim addr As ExchangeServerAddress = Nothing
        Assert.False(a.TryGetAddress(addr))
        Assert.Null(addr)
    End Sub

    <Fact>
    Public Sub No_value_this_library_owns_is_a_secret_name_and_none_is_in_the_log_packages_allow_list()
        For Each n As String In ExchangeAccountStore.AllNames
            Assert.StartsWith("Exchange_", n)
            Assert.DoesNotContain("Token", n)
            Assert.DoesNotContain("Password", n)
        Next
        ' LogPackage.SafeSettingNames is an allow-list: a new setting is withheld from a report until someone adds it on purpose,
        ' and these must stay withheld
        Dim source As String = File.ReadAllText(Path.Combine(ExchangeWireTestKit.RepoRoot(), "src", "Support", "LogPackage.vb"))
        For Each n As String In ExchangeAccountStore.AllNames
            Assert.DoesNotContain("""" & n & """", source)
        Next
    End Sub

    ' ---------------------------------------------------------------- the device description

    <Fact>
    Public Sub A_name_and_a_platform_are_cut_to_what_the_server_accepts_and_stripped_of_control_characters()
        Assert.Equal("PC", ExchangeDeviceDescription.Clip("  PC" & ChrW(7) & vbLf, 64))
        Assert.Equal(64, ExchangeDeviceDescription.Clip(New String("n"c, 100), 64).Length)
        ' a surrogate pair is not cut in half
        Dim s As String = New String("a"c, 63) & ChrW(&HD83D) & ChrW(&HDE00)
        Dim cut As String = ExchangeDeviceDescription.Clip(s, 64)
        Assert.Equal(63, cut.Length)
        Assert.Equal("", ExchangeDeviceDescription.Clip(Nothing, 64))
        Dim platform As String = ExchangeDeviceDescription.PlatformText()
        Assert.StartsWith("windows ", platform)
        Assert.True(platform.Length <= 32)
    End Sub

    <Fact>
    Public Sub Default_device_name_clips_host_first_preserves_surrogates_and_avoids_double_suffix()
        Assert.Equal("MARK (FMS Viewer)", ExchangeDeviceDescription.DefaultName("MARK", "FMS Viewer"))
        Assert.Equal("MY PC (FMS Viewer)", ExchangeDeviceDescription.DefaultName("  MY" & ChrW(7) & "  " & vbTab & " PC  ", "FMS Viewer"))
        Assert.Equal("Windows PC (FMS Viewer)", ExchangeDeviceDescription.DefaultName(Nothing, "FMS Viewer"))
        Assert.Equal("Windows PC (FMS Viewer)", ExchangeDeviceDescription.DefaultName("  " & ChrW(7) & vbCrLf & "  ", "FMS Viewer"))
        Assert.Equal("MARK", ExchangeDeviceDescription.DefaultName("  MARK  ", ""))

        ' 64-character host-first clip; trailing space after clip is trimmed
        Dim longHost As String = New String("A"c, 80)
        Dim clipped As String = ExchangeDeviceDescription.DefaultName(longHost, "FMS Viewer")
        Assert.Equal(64, clipped.Length)
        Assert.Equal(New String("A"c, 51) & " (FMS Viewer)", clipped)
        Dim spaced As String = New String("A"c, 50) & " " & New String("B"c, 10)
        Assert.Equal(New String("A"c, 50) & " (FMS Viewer)", ExchangeDeviceDescription.DefaultName(spaced, "FMS Viewer"))

        ' surrogate pair at the 51-character host boundary is not split
        Dim withEmoji As String = New String("A"c, 50) & ChrW(&HD83D) & ChrW(&HDE00)
        Dim safeEmoji As String = ExchangeDeviceDescription.DefaultName(withEmoji, "FMS Viewer")
        Assert.Equal(63, safeEmoji.Length)
        Assert.Equal(New String("A"c, 50) & " (FMS Viewer)", safeEmoji)
        Dim fitsEmoji As String = New String("A"c, 49) & ChrW(&HD83D) & ChrW(&HDE00)
        Dim keptEmoji As String = ExchangeDeviceDescription.DefaultName(fitsEmoji, "FMS Viewer")
        Assert.Equal(64, keptEmoji.Length)
        Assert.Equal(fitsEmoji & " (FMS Viewer)", keptEmoji)

        ' idempotent suffix detection (case-insensitive), including over-length inputs
        Assert.Equal("MARK (FMS Viewer)", ExchangeDeviceDescription.DefaultName("MARK (FMS Viewer)", "FMS Viewer"))
        Assert.Equal("MARK (fms viewer)", ExchangeDeviceDescription.DefaultName("MARK (fms viewer)", "FMS Viewer"))
        Dim longWithSuffix As String = New String("A"c, 60) & " (FMS Viewer)"
        Assert.Equal(New String("A"c, 51) & " (FMS Viewer)", ExchangeDeviceDescription.DefaultName(longWithSuffix, "FMS Viewer"))

        ' DN-1 table for Windows kit hosts
        Assert.Equal("STREAMS Player", ExchangeDeviceDescription.DefaultShortNameForProduct("streamsplayer-windows"))
        Assert.Equal("CyrFlip", ExchangeDeviceDescription.DefaultShortNameForProduct("cyrflip-windows"))
        Assert.Equal("FileDO", ExchangeDeviceDescription.DefaultShortNameForProduct("filedo-windows"))
        Assert.Equal("FMS Viewer", ExchangeDeviceDescription.DefaultShortNameForProduct("fms-windows"))
        Assert.Equal("", ExchangeDeviceDescription.DefaultShortNameForProduct("unknown-product"))
    End Sub

    Private NotInheritable Class Facts
        Implements IExchangeRoleFacts

        Public Producer As Boolean
        Public Consumer As Boolean
        Public Receiver As Boolean
        Public Broadcaster As Boolean
        Public Clipboard As Boolean

        Public Function SharesPublished() As Boolean Implements IExchangeRoleFacts.SharesPublished
            Return Producer
        End Function

        Public Function ViewerAttaches() As Boolean Implements IExchangeRoleFacts.ViewerAttaches
            Return Consumer
        End Function

        Public Function CanReceive() As Boolean Implements IExchangeRoleFacts.CanReceive
            Return Receiver
        End Function

        Public Function LiveBroadcastEnabled() As Boolean Implements IExchangeRoleFacts.LiveBroadcastEnabled
            Return Broadcaster
        End Function

        Public Function TakesPartInClipboard() As Boolean Implements IExchangeRoleFacts.TakesPartInClipboard
            Return Clipboard
        End Function
    End Class

    <Fact>
    Public Sub Roles_are_computed_from_what_is_installed_and_a_role_not_declared_is_absent()
        Assert.Empty(ExchangeRoles.Compute(New Facts()))
        Assert.Empty(ExchangeRoles.Compute(Nothing))
        Assert.Equal({"resource-producer"}, ExchangeRoles.Compute(New Facts() With {.Producer = True}).ToArray())
        Assert.Equal({"resource-producer", "resource-consumer", "receiver", "broadcaster"},
                     ExchangeRoles.Compute(New Facts() With {.Producer = True, .Consumer = True, .Receiver = True, .Broadcaster = True}).ToArray())
    End Sub

    ''' <summary>DEVICE-EXCHANGE items BV and CE: a device that takes part in the clipboard declares the role `clipboard` at enroll
    ''' (ticket 239 CR-3); without the fact it is absent, and it comes last so the other four keep their places.</summary>
    <Fact>
    Public Sub The_clipboard_role_is_declared_when_the_device_takes_part_in_the_clipboard_and_comes_last()
        Assert.Equal("clipboard", ExchangeWire.RoleClipboard)
        Assert.Equal({"clipboard"}, ExchangeRoles.Compute(New Facts() With {.Clipboard = True}).ToArray())
        Assert.Contains("clipboard", ExchangeRoles.Compute(New Facts() With {.Clipboard = True}))
        Assert.DoesNotContain("clipboard", ExchangeRoles.Compute(New Facts() With {.Producer = True, .Consumer = True}))
        Assert.Equal({"resource-producer", "resource-consumer", "receiver", "broadcaster", "clipboard"},
                     ExchangeRoles.Compute(New Facts() With {.Producer = True, .Consumer = True, .Receiver = True, .Broadcaster = True, .Clipboard = True}).ToArray())
    End Sub

    <Theory>
    <InlineData("203.0.113.5:22022", False, False)>
    <InlineData("FMSEXCH1:x=203.0.113.5:22022&fp=SHA256:8f6TQvCbXjDMOyu4A9JzKcWlEHmR5pNsGgVaU2wYqhk", False, False)>
    <InlineData("FMSEXCH1:x=203.0.113.5:22022", False, False)>
    <InlineData("FMSEXCH1:x=203.0.113.5:22022&i=AAECAwQFBgcICQoLDA0ODw&fp=SHA256:8f6TQvCbXjDMOyu4A9JzKcWlEHmR5pNsGgVaU2wYqhk", True, False)>
    <InlineData("203.0.113.5:22022", True, True)>
    Public Async Function A_full_entry_store_refuses_every_connect_flow_route_before_probing_or_writing(inputText As String, register As Boolean, useSharedPassword As Boolean) As Task
        Dim settings As New MemorySettings()
        Dim dir As String = TempDir()
        Try
            Dim store As New ExchangeEntryStore(settings, dir, New XorCipher())
            For i As Integer = 1 To ExchangeEntryStore.MaxEntries
                Assert.True(store.Upsert(store.Propose("203.0.113.5:22022", "held" & i.ToString(), "", "viewer")))
            Next
            Dim before As String = settings.GetValue(ExchangeEntryStore.ValueName)
            Dim ports As New ExchangeConsumerPorts With {.Entries = store, .Transport = Nothing}
            Dim trustAsked As Boolean = False
            Dim confirmTrust As Func(Of String, String, Boolean) = Function(s, fp)
                                                                       trustAsked = True
                                                                       Return True
                                                                   End Function
            Dim outcome As ExchangeConnectResult
            If register Then
                outcome = Await ExchangeConnectFlow.RegisterAsync(inputText, "newuser", "password", If(useSharedPassword, "shared-pass", ""), "viewer", ports, confirmTrust, CancellationToken.None)
            Else
                outcome = Await ExchangeConnectFlow.RunAsync(inputText, "newuser", "password", "", "viewer", ports, confirmTrust, CancellationToken.None)
            End If
            Assert.Equal(ExchangeConnectResultKind.Failed, outcome.Kind)
            Assert.Equal(ExchangeConsumerEnrollOutcome.TooMany, outcome.Enroll)
            Assert.False(trustAsked)
            Assert.Equal(ExchangeEntryStore.MaxEntries, settings.Writes)
            Assert.Equal(before, settings.GetValue(ExchangeEntryStore.ValueName))
            Assert.False(Directory.Exists(dir))
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        End Try
    End Function

    <Fact>
    Public Async Function An_over_cap_entry_store_preserves_held_entries_and_refuses_new_connect_flow_additions() As Task
        Const server As String = "203.0.113.5:22022"
        Dim settings As New MemorySettings()
        Dim store As New ExchangeEntryStore(settings)
        Dim held = Enumerable.Range(1, ExchangeEntryStore.MaxEntries + 1).
            Select(Function(i) New With {.id = ExchangeEntryStore.NewEntryId(), .x = server, .login = "held" & i.ToString(), .deviceId = ExchangeIds.NewId()}).
            ToArray()
        settings.SetValue(ExchangeEntryStore.ValueName, JsonSerializer.Serialize(held))
        Dim before As String = settings.GetValue(ExchangeEntryStore.ValueName)
        Dim ports As New ExchangeConsumerPorts With {.Entries = store, .Transport = Nothing}

        Dim added As ExchangeConnectResult = Await ExchangeConnectFlow.RunAsync(server, "brandnew", "password", "", "viewer", ports, Nothing, CancellationToken.None)
        Assert.Equal(ExchangeConsumerEnrollOutcome.TooMany, added.Enroll)
        Assert.Equal(held.Length, store.Count())
        Assert.Equal(before, settings.GetValue(ExchangeEntryStore.ValueName))

        Dim registered As ExchangeConnectResult = Await ExchangeConnectFlow.RegisterAsync("FMSEXCH1:x=" & server & "&i=AAECAwQFBgcICQoLDA0ODw", "brandnew2", "password", "", "viewer", ports, Nothing, CancellationToken.None)
        Assert.Equal(ExchangeConsumerEnrollOutcome.TooMany, registered.Enroll)
        Assert.Equal(held.Length, store.Count())
        Assert.Equal(before, settings.GetValue(ExchangeEntryStore.ValueName))
    End Function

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
    Public Sub Token_fixture_reads_and_writes_byte_identically()
        Dim dir As String = TempDir()
        Dim freshDir As String = TempDir()
        Try
            Dim fixtureBytes As Byte() = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestData", "exchangekit-compat-fixtures", "0.10.0", "device-token.txt"))
            Dim cipher As New PassthroughCipher()
            Dim store As New ExchangeCredentialStore(dir, cipher)
            Directory.CreateDirectory(dir)
            File.WriteAllBytes(store.FilePath, fixtureBytes)

            Const pcId As String = "cvICdUgbsDuahhItEKwSOg"
            Dim loaded As String = ""
            Assert.True(store.TryLoad(pcId, loaded))

            Dim fresh As New ExchangeCredentialStore(freshDir, cipher)
            Assert.True(fresh.Save(pcId, loaded))
            Assert.Equal(fixtureBytes, File.ReadAllBytes(fresh.FilePath))
            Assert.Empty(Directory.GetFiles(freshDir, "*.tmp"))
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
            If Directory.Exists(freshDir) Then Directory.Delete(freshDir, True)
        End Try
    End Sub

    <Fact>
    Public Sub Token_save_retries_transient_lock_and_fails_safely_on_persistent_lock()
        Dim dir As String = TempDir()
        Try
            Dim store As New ExchangeCredentialStore(dir, New XorCipher())
            Assert.True(store.Save(Id, Token))
            Dim secondToken As String = New String("V"c, 42) & "A"
            Dim locked As New System.Threading.ManualResetEventSlim(False)
            Dim startedWrite As New System.Threading.ManualResetEventSlim(False)
            Dim holder As New System.Threading.Thread(
                Sub()
                    Using fs As New FileStream(store.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read)
                        locked.Set()
                        startedWrite.Wait(5000)
                        System.Threading.Thread.Sleep(120)
                    End Using
                End Sub) With {.IsBackground = True}
            holder.Start()
            Assert.True(locked.Wait(10000))
            startedWrite.Set()
            Assert.True(store.Save(Id, secondToken))
            Assert.True(holder.Join(5000))
            Dim loaded As String = ""
            Assert.True(store.TryLoad(Id, loaded))
            Assert.Equal(secondToken, loaded)
            Assert.Empty(Directory.GetFiles(dir, "*.tmp"))

            Dim before As Byte() = File.ReadAllBytes(store.FilePath)
            Using persistent As New FileStream(store.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read)
                Assert.False(store.Save(Id, Token))
            End Using
            Assert.Equal(before, File.ReadAllBytes(store.FilePath))
            Assert.Empty(Directory.GetFiles(dir, "*.tmp"))
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub Entry_store_matches_same_account_by_pin_and_keeps_retired_ids_hashed_only()
        Dim settings As New MemorySettings()
        Dim dir As String = TempDir()
        Try
            Dim store As New ExchangeEntryStore(settings, dir, New XorCipher())
            Dim pin As String = ExchangeTrust.FingerprintOf(New Byte() {7, 8, 9})
            Dim first As ExchangeEntry = store.Propose("192.0.2.10:22022", "Alice", "Home", "PC (FMS Viewer)", pin).WithPin(pin, ExchangeCertificateKind.Pinned)
            Assert.True(store.Upsert(first))

            ' Different endpoint spelling with the same login and pin reuses the exact same entry and device id.
            Dim relinked As ExchangeEntry = store.Propose("home.example:22022", "alice", "", "", pin)
            Assert.Equal(first.Id, relinked.Id)
            Assert.Equal(first.DeviceId, relinked.DeviceId)
            Assert.Equal("home.example:22022", relinked.Server)
            Assert.Equal("PC (FMS Viewer)", relinked.DeviceName)

            ' Different pin never matches even with the same login.
            Dim otherPin As String = ExchangeTrust.FingerprintOf(New Byte() {4, 5, 6})
            Assert.Null(store.FindByAccount("other.example:22022", "alice", otherPin))

            ' Removing remembers the device id under SHA-256 digests only (never cleartext server/login/pin).
            Assert.True(store.Remove(first.Id))
            Dim rawRetired As String = settings.GetValue(ExchangeEntryStore.RetiredDeviceIdsValueName)
            Assert.Contains(first.DeviceId, rawRetired)
            Assert.DoesNotContain("192.0.2.10", rawRetired)
            Assert.DoesNotContain("Alice", rawRetired)
            Assert.DoesNotContain(pin, rawRetired)
            Assert.Contains(first.DeviceId, store.RetiredDeviceIdsFor("home.example:22022", "alice", pin))
            Assert.Empty(store.RetiredDeviceIdsFor("other.example:22022", "bob", otherPin))

            store.ClearRetiredDeviceIdsFor("home.example:22022", "alice", pin)
            Assert.Equal("", settings.GetValue(ExchangeEntryStore.RetiredDeviceIdsValueName))
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub Entry_store_matches_same_account_by_key_pin_across_endpoint_and_leaf_rotation()
        Dim settings As New MemorySettings()
        Dim dir As String = TempDir()
        Try
            Dim store As New ExchangeEntryStore(settings, dir, New XorCipher())
            Dim leaf1 As String = ExchangeTrust.FingerprintOf(New Byte() {1, 2, 3})
            Dim leaf2 As String = ExchangeTrust.FingerprintOf(New Byte() {4, 5, 6})
            Dim keyPin As String = ExchangeTrust.FingerprintOf(New Byte() {7, 8, 9})
            Dim otherKeyPin As String = ExchangeTrust.FingerprintOf(New Byte() {10, 11, 12})

            Dim first As ExchangeEntry = store.Propose("192.0.2.10:22022", "Alice", "Home", "PC (FMS Viewer)", leaf1, keyPin).
                WithPin(leaf1, ExchangeCertificateKind.Pinned, keyPin)
            Assert.True(store.Upsert(first))

            Dim byKey As ExchangeEntry = store.FindByAccount("renewed.example:22022", "alice", leaf2, keyPin)
            Assert.NotNull(byKey)
            Assert.Equal(first.Id, byKey.Id)
            Assert.Single(store.FindAllByAccount("renewed.example:22022", "ALICE", leaf2, keyPin))

            Dim proposed As ExchangeEntry = store.Propose("renewed.example:22022", "alice", "", "", leaf2, keyPin)
            Assert.Equal(first.Id, proposed.Id)
            Assert.Equal(first.DeviceId, proposed.DeviceId)

            Assert.Null(store.FindByAccount("renewed.example:22022", "bob", leaf2, keyPin))
            Assert.Null(store.FindByAccount("renewed.example:22022", "alice", leaf2, otherKeyPin))
            Assert.Empty(store.FindAllByAccount("renewed.example:22022", "bob", leaf2, keyPin))
            Assert.Empty(store.FindAllByAccount("renewed.example:22022", "alice", leaf2, otherKeyPin))
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub PlanSamePcAutoJoin_follows_item_JK_for_empty_matching_stale_and_other_account_stores()
        Dim settings As New MemorySettings()
        Dim dir As String = TempDir()
        Try
            Dim store As New ExchangeEntryStore(settings, dir, New XorCipher())
            Dim pin As String = ExchangeTrust.FingerprintOf(New Byte() {11, 22, 33})
            Dim keyPin As String = ExchangeTrust.FingerprintOf(New Byte() {44, 55, 66})
            Dim leaf2 As String = ExchangeTrust.FingerprintOf(New Byte() {77, 88, 99})

            ' Empty store -> EnrollFresh
            Dim emptyPlan As ExchangeSamePcJoinPlan = store.PlanSamePcAutoJoin("203.0.113.5:22022", "alice", pin, keyPin)
            Assert.Equal(ExchangeSamePcJoinAction.EnrollFresh, emptyPlan.Action)
            Assert.Null(emptyPlan.Entry)
            Assert.Equal("ExchangeSamePcJoinPlan", emptyPlan.ToString())

            ' SZAMEDIA regression: same server + same pin, different login -> SkipOtherAccounts
            Dim other As ExchangeEntry = store.Propose("203.0.113.5:22022", "otheruser", "Home", "PC (FMS Viewer)", pin, keyPin).
                WithPin(pin, ExchangeCertificateKind.Pinned, keyPin)
            Assert.True(store.Upsert(other))
            Assert.True(store.TokenStoreFor(other.Id).Save(other.DeviceId, Token))
            Dim skipPlan As ExchangeSamePcJoinPlan = store.PlanSamePcAutoJoin("203.0.113.5:22022", "alice", pin, keyPin)
            Assert.Equal(ExchangeSamePcJoinAction.SkipOtherAccounts, skipPlan.Action)
            Assert.Null(skipPlan.Entry)

            ' Multi-entry store with other + matching account -> ReuseExisting for matching entry
            Dim matching As ExchangeEntry = store.Propose("203.0.113.5:22022", "alice", "Home", "PC (FMS Viewer)", pin, keyPin).
                WithPin(pin, ExchangeCertificateKind.Pinned, keyPin)
            Assert.True(store.Upsert(matching))
            Assert.True(store.TokenStoreFor(matching.Id).Save(matching.DeviceId, Token))

            Dim exactReuse As ExchangeSamePcJoinPlan = store.PlanSamePcAutoJoin("203.0.113.5:22022", "ALICE", pin, keyPin)
            Assert.Equal(ExchangeSamePcJoinAction.ReuseExisting, exactReuse.Action)
            Assert.Equal(matching.Id, exactReuse.Entry.Id)

            Dim pinReuse As ExchangeSamePcJoinPlan = store.PlanSamePcAutoJoin("alt.example:22022", "alice", pin, "")
            Assert.Equal(ExchangeSamePcJoinAction.ReuseExisting, pinReuse.Action)
            Assert.Equal(matching.Id, pinReuse.Entry.Id)

            Dim keyPinReuse As ExchangeSamePcJoinPlan = store.PlanSamePcAutoJoin("alt.example:22022", "alice", leaf2, keyPin)
            Assert.Equal(ExchangeSamePcJoinAction.ReuseExisting, keyPinReuse.Action)
            Assert.Equal(matching.Id, keyPinReuse.Entry.Id)

            ' hasUsableToken=False -> ReenrollExisting with same Id
            Dim unusablePlan As ExchangeSamePcJoinPlan = store.PlanSamePcAutoJoin("203.0.113.5:22022", "alice", pin, keyPin, hasUsableToken:=Function(e) False)
            Assert.Equal(ExchangeSamePcJoinAction.ReenrollExisting, unusablePlan.Action)
            Assert.Equal(matching.Id, unusablePlan.Entry.Id)

            ' Missing token -> ReenrollExisting with same Id
            store.TokenStoreFor(matching.Id).Delete()
            Dim missingTokenPlan As ExchangeSamePcJoinPlan = store.PlanSamePcAutoJoin("203.0.113.5:22022", "alice", pin, keyPin)
            Assert.Equal(ExchangeSamePcJoinAction.ReenrollExisting, missingTokenPlan.Action)
            Assert.Equal(matching.Id, missingTokenPlan.Entry.Id)

            ' Guest entry with token -> ReenrollExisting with same Id
            Assert.True(store.TokenStoreFor(matching.Id).Save(matching.DeviceId, Token))
            Assert.True(store.Upsert(matching.WithAccountKind("guest")))
            Dim guestPlan As ExchangeSamePcJoinPlan = store.PlanSamePcAutoJoin("203.0.113.5:22022", "alice", pin, keyPin)
            Assert.Equal(ExchangeSamePcJoinAction.ReenrollExisting, guestPlan.Action)
            Assert.Equal(matching.Id, guestPlan.Entry.Id)
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub A_program_the_person_took_out_keeps_the_local_join_mark_across_restarts_until_it_is_cleared()
        Dim settings As New MemorySettings()
        Dim dir As String = TempDir()
        Try
            Dim store As New ExchangeEntryStore(settings, dir, New XorCipher())
            Assert.False(store.LocalJoinDeclined())
            store.SetLocalJoinDeclined(False)
            Assert.Equal(0, settings.Writes)

            Dim alice As ExchangeEntry = store.Propose("203.0.113.5:22022", "alice", "", "PC")
            Dim bob As ExchangeEntry = store.Propose("203.0.113.5:22022", "bob", "", "PC")
            Dim guest As ExchangeEntry = store.Propose("203.0.113.5:22022", "visitor", "", "PC").WithAccountKind("guest")
            For Each entry As ExchangeEntry In {alice, bob, guest}
                Assert.True(store.Upsert(entry))
            Next

            ' a guest entry and one account of two are not the program leaving the linked devices
            Assert.True(store.Remove(guest.Id))
            Assert.True(store.Remove(bob.Id))
            Assert.False(store.LocalJoinDeclined())

            ' a duplicate the program drops by itself is not the person's choice
            Assert.True(store.Remove(alice.Id, rememberForRetire:=False))
            Assert.False(store.LocalJoinDeclined())

            Assert.True(store.Upsert(alice))
            Assert.True(store.Remove(alice.Id))
            Assert.True(New ExchangeEntryStore(settings, dir, New XorCipher()).LocalJoinDeclined())   ' the next start reads it
            Assert.Equal("1", settings.GetValue(ExchangeEntryStore.LocalJoinDeclinedValueName))

            store.SetLocalJoinDeclined(False)
            Assert.False(settings.Values.ContainsKey(ExchangeEntryStore.LocalJoinDeclinedValueName))
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub A_device_revoked_elsewhere_sets_the_local_join_mark_and_a_replaced_id_does_not()
        Dim settings As New MemorySettings()
        Dim dir As String = TempDir()
        Try
            Dim store As New ExchangeEntryStore(settings, dir, New XorCipher())
            Dim old As ExchangeEntry = store.Propose("203.0.113.5:22022", "alice", "", "PC")
            Dim fresh As New ExchangeEntry(old.Id, old.Server, old.Login, "", ExchangeCertificateKind.CaSigned, ExchangeIds.NewId(), "PC", "", False)
            Assert.True(store.Upsert(fresh))

            store.DeclineLocalJoinAfterRevoke(old)   ' the program enrolled again under a new id and retired this one itself
            store.DeclineLocalJoinAfterRevoke(Nothing)
            Assert.False(store.LocalJoinDeclined())

            store.DeclineLocalJoinAfterRevoke(fresh)
            Assert.True(store.LocalJoinDeclined())
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub Account_store_matches_device_id_owner_by_server_or_pin_without_extra_keys()
        Dim port As New MemorySettings()
        Dim store As New ExchangeAccountStore(port)
        Dim pin As String = ExchangeTrust.FingerprintOf(New Byte() {1, 2, 3, 4})
        store.Save(New ExchangeAccount("192.0.2.20:22022", "alice", pin, ExchangeCertificateKind.Pinned, Id, "PC (FMS Share)"))
        store.Forget()
        Assert.Equal(2, port.Values.Count)
        Assert.True(store.IsDeviceIdOwnedBy("192.0.2.20:22022", "alice"))
        Assert.True(store.IsDeviceIdOwnedBy("alt.example:22022", "ALICE", pin))
        Assert.False(store.IsDeviceIdOwnedBy("alt.example:22022", "bob", pin))
        Assert.False(store.IsDeviceIdOwnedBy("alt.example:22022", "alice", ExchangeTrust.FingerprintOf(New Byte() {9, 9, 9})))
    End Sub

    <Fact>
    Public Sub Account_store_retires_device_id_and_clears_on_save_without_extra_keys()
        Dim port As New MemorySettings()
        Dim store As New ExchangeAccountStore(port)
        Dim pin As String = ExchangeTrust.FingerprintOf(New Byte() {5, 6, 7, 8})
        Dim oldId As String = ExchangeIds.NewId()
        Dim newId As String = ExchangeIds.NewId()
        store.Save(New ExchangeAccount("192.0.2.20:22022", "alice", pin, ExchangeCertificateKind.Pinned, oldId, "PC (FMS Share)"))
        store.RetireDeviceId("192.0.2.20:22022", "alice", pin, oldId)
        store.Forget()
        Assert.Equal(2, port.Values.Count)
        Assert.True(store.IsDeviceIdRefused())
        Assert.False(store.IsDeviceIdOwnedBy("192.0.2.20:22022", "alice", pin))
        Dim retired As String = ""
        Assert.True(store.TryGetRetiredDeviceIdFor("192.0.2.20:22022", "ALICE", "", retired))
        Assert.Equal(oldId, retired)
        Assert.True(store.TryGetRetiredDeviceIdFor("alt.example:22022", "alice", pin, retired))
        Assert.Equal(oldId, retired)
        Assert.False(store.TryGetRetiredDeviceIdFor("alt.example:22022", "bob", pin, retired))
        store.Save(New ExchangeAccount("192.0.2.20:22022", "alice", pin, ExchangeCertificateKind.Pinned, newId, "PC (FMS Share)"))
        Assert.False(store.IsDeviceIdRefused())
        Assert.True(store.IsDeviceIdOwnedBy("192.0.2.20:22022", "alice", pin))
    End Sub

End Class
#End If
