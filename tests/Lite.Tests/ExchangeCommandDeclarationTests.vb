#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text
Imports Xunit

''' <summary>FMSWIN-0373 P5: the declaration of `command-v1` (REMOTE-CONTROL 0.6 rule 1, discovery opt-in) and the switch it follows.
''' R1a - a fresh enrollment omits `command-v1`; R1b - the seam that holds the re-enrollment back after the switch went off exists only in the
''' conformance build. Also: the switch is read-only to everything but its one writer, creates nothing by being read, is in no export and no
''' log package, and the due-check of the refresh compares the switch and the key with what the last `enroll` declared.</summary>
Public Class ExchangeCommandDeclarationTests

    Private Const DeviceId As String = "DDDDDDDDDDDDDDDDDDDDDA"

    Private NotInheritable Class CountingSettings
        Implements IExchangeSettingsPort

        Public ReadOnly Values As New Dictionary(Of String, String)(StringComparer.Ordinal)
        Public Writes As Integer

        Public Function GetValue(name As String) As String Implements IExchangeSettingsPort.GetValue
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

    Private Shared Function KemOfAKey() As String
        Using key As ExchangeDeviceKey = ExchangeDeviceKeys.LoadOrCreate(New ExchangeMemoryDeviceKeyStore(), DeviceId)
            Return key.Kem
        End Using
    End Function

    Private Shared Function Description(kem As String, declaresCommand As Boolean) As ExchangeDeviceDescription
        Return New ExchangeDeviceDescription(DeviceId, "PC", ExchangeWire.ProductWindows, "26.11.21.1", "windows 10.0.26200", Array.Empty(Of String)(), "", kem, declaresCommand)
    End Function

    Private Shared Function CapabilitiesOf(env As ExchangeEnvelope) As IReadOnlyList(Of String)
        Return env.TextList("capabilities")
    End Function

    Private Shared Function EntryOf() As ExchangeEntry
        Return New ExchangeEntry(ExchangeEntryStore.NewEntryId(), "203.0.113.5:22022", "alice", "", ExchangeCertificateKind.CaSigned, DeviceId, "PC", "", False)
    End Function

    Private Shared Function RepoRoot() As String
        Dim dir As New DirectoryInfo(Path.GetDirectoryName(GetType(ExchangeCommandDeclarationTests).Assembly.Location))
        While dir IsNot Nothing
            If File.Exists(Path.Combine(dir.FullName, "src", "Common_Module.vb")) Then Return dir.FullName
            dir = dir.Parent
        End While
        Throw New DirectoryNotFoundException("The repository root was not found above the test binaries.")
    End Function

    ' ---------------------------------------------------------------- what an enroll and a register carry

    <Fact>
    Public Sub R1a_a_fresh_enrollment_omits_command_v1_but_declares_the_key()
        Dim kem As String = KemOfAKey()
        Dim enroll As ExchangeEnvelope = ExchangeMessages.Enroll("alice", "synthetic", "", Description(kem, declaresCommand:=False), 30)
        Dim register As ExchangeEnvelope = ExchangeMessages.Register("CODE", "", "alice", "synthetic", Description(kem, declaresCommand:=False), 30)
        For Each frame As ExchangeEnvelope In {enroll, register}
            Assert.Contains(ExchangeSealedNames.CapabilityE2e, CapabilitiesOf(frame))
            Assert.DoesNotContain(ExchangeCommandDeclaration.Capability, CapabilitiesOf(frame))
        Next
    End Sub

    <Fact>
    Public Sub R1a_the_default_of_a_description_and_of_the_ports_is_off()
        Assert.False(New ExchangeDeviceDescription(DeviceId, "PC", ExchangeWire.ProductWindows, "1", "windows", Array.Empty(Of String)(), "", KemOfAKey()).DeclaresCommand)
        Assert.False(New ExchangeConsumerPorts().CommandSwitch.IsOn)
        Dim withKey As ExchangeDeviceDescription = ExchangeConsumer.DescriptionOf(EntryOf(), New ExchangeConsumerPorts(), "PC", KemOfAKey())
        Assert.False(withKey.CarriesCommandCapability())
        Assert.DoesNotContain(ExchangeCommandDeclaration.Capability, CapabilitiesOf(ExchangeMessages.Enroll("alice", "synthetic", "", withKey, 30)))
    End Sub

    <Fact>
    Public Sub The_switch_on_and_the_key_present_declares_command_v1()
        Dim kem As String = KemOfAKey()
        Dim ports As New ExchangeConsumerPorts With {.CommandSwitch = New ExchangeMemoryCommandSwitch(True)}
        Dim description As ExchangeDeviceDescription = ExchangeConsumer.DescriptionOf(EntryOf(), ports, "PC", kem)
        Assert.True(description.CarriesCommandCapability())
        Dim enroll As ExchangeEnvelope = ExchangeMessages.Enroll("alice", "", "ABCD2345", description, 30)
        Assert.Contains(ExchangeCommandDeclaration.Capability, CapabilitiesOf(enroll))
        Assert.Contains(ExchangeSealedNames.CapabilityE2e, CapabilitiesOf(enroll))
        Assert.Contains(ExchangeCommandDeclaration.Capability, CapabilitiesOf(ExchangeMessages.Register("CODE", "", "alice", "synthetic", description, 30)))
    End Sub

    <Fact>
    Public Sub The_switch_on_without_the_key_does_not_declare_command_v1()
        Dim ports As New ExchangeConsumerPorts With {.CommandSwitch = New ExchangeMemoryCommandSwitch(True)}
        Dim description As ExchangeDeviceDescription = ExchangeConsumer.DescriptionOf(EntryOf(), ports, "PC", "")
        Assert.True(description.DeclaresCommand)             ' the wish is there ..
        Assert.False(description.CarriesCommandCapability()) ' .. the frame is not: the capability is meaningless without e2e-v1
        Dim capabilities As IReadOnlyList(Of String) = CapabilitiesOf(ExchangeMessages.Enroll("alice", "synthetic", "", description, 30))
        Assert.DoesNotContain(ExchangeCommandDeclaration.Capability, capabilities)
        Assert.DoesNotContain(ExchangeSealedNames.CapabilityE2e, capabilities)
    End Sub

    <Fact>
    Public Sub The_switch_off_with_the_key_does_not_declare_command_v1()
        Dim ports As New ExchangeConsumerPorts With {.CommandSwitch = New ExchangeMemoryCommandSwitch(False)}
        Dim description As ExchangeDeviceDescription = ExchangeConsumer.DescriptionOf(EntryOf(), ports, "PC", KemOfAKey())
        Assert.DoesNotContain(ExchangeCommandDeclaration.Capability, CapabilitiesOf(ExchangeMessages.Enroll("alice", "synthetic", "", description, 30)))
    End Sub

    ' ---------------------------------------------------------------- the due-check

    <Fact>
    Public Sub Wanted_is_the_switch_on_and_the_key_held()
        Dim switchOn As New ExchangeMemoryCommandSwitch(True)
        Dim switchOff As New ExchangeMemoryCommandSwitch(False)
        Assert.True(ExchangeCommandDeclaration.Wanted(switchOn, True))
        Assert.False(ExchangeCommandDeclaration.Wanted(switchOn, False))
        Assert.False(ExchangeCommandDeclaration.Wanted(switchOff, True))
        Assert.False(ExchangeCommandDeclaration.Wanted(Nothing, True))
    End Sub

    <Fact>
    Public Sub Due_is_the_wanted_declaration_differing_from_the_declared_one()
        Assert.False(ExchangeCommandDeclaration.IsDue(wanted:=False, declared:=False))
        Assert.False(ExchangeCommandDeclaration.IsDue(wanted:=True, declared:=True))
        Assert.True(ExchangeCommandDeclaration.IsDue(wanted:=True, declared:=False))   ' the person turned the switch on
    End Sub

    <Fact>
    Public Sub R1b_the_stale_advertisement_is_produced_only_by_the_conformance_build()
        ' the switch went off while the server still holds `command-v1`: a shipping build withdraws it by enrolling again; the build that
        ' defines REMOTE_CONFORMANCE_BUILD holds that enrollment back so a request reaches the switched-off target (R1b)
#If REMOTE_CONFORMANCE_BUILD Then
        Assert.False(ExchangeCommandDeclaration.IsDue(wanted:=False, declared:=True))
#Else
        Assert.True(ExchangeCommandDeclaration.IsDue(wanted:=False, declared:=True))
#End If
    End Sub

    <Fact>
    Public Sub The_declared_flag_is_kept_per_device_id_and_a_dormant_read_writes_nothing()
        Dim port As New CountingSettings()
        Dim store As New ExchangeCommandDeclaredStore(ExchangeCommandProgram.Viewer, port)
        Assert.False(store.IsDeclared(DeviceId))
        store.Record(DeviceId, False)                    ' nothing was declared and nothing is: no value is made for it
        store.Forget(DeviceId)
        Assert.Equal(0, port.Writes)
        Assert.Empty(port.Values)

        store.Record(DeviceId, True)
        Assert.True(store.IsDeclared(DeviceId))
        Assert.Equal({ExchangeCommandDeclaredStore.ViewerName}, port.Values.Keys.ToArray())
        Assert.Equal(DeviceId, port.Values(ExchangeCommandDeclaredStore.ViewerName))
        Dim writes As Integer = port.Writes
        store.Record(DeviceId, True)                     ' the same fact again changes nothing
        Assert.Equal(writes, port.Writes)

        store.Record(DeviceId, False)
        Assert.False(store.IsDeclared(DeviceId))
        Assert.Empty(port.Values)                        ' the last id leaves no value behind
    End Sub

    <Fact>
    Public Sub The_declared_list_is_bounded_and_the_two_programs_keep_their_own_value()
        Dim port As New CountingSettings()
        Dim viewer As New ExchangeCommandDeclaredStore(ExchangeCommandProgram.Viewer, port)
        Dim manager As New ExchangeCommandDeclaredStore(ExchangeCommandProgram.ShareManager, port)
        For i As Integer = 0 To ExchangeCommandDeclaredStore.MaxIds + 5
            viewer.Record("id" & i.ToString(Globalization.CultureInfo.InvariantCulture), True)
        Next
        Assert.False(viewer.IsDeclared("id0"))           ' the oldest went
        Assert.True(viewer.IsDeclared("id" & (ExchangeCommandDeclaredStore.MaxIds + 5).ToString(Globalization.CultureInfo.InvariantCulture)))
        Assert.False(manager.IsDeclared("id" & (ExchangeCommandDeclaredStore.MaxIds + 5).ToString(Globalization.CultureInfo.InvariantCulture)))
        Assert.False(viewer.IsDeclared("a,b"))           ' an id that cannot be told apart in the list is never kept
        viewer.Record("a,b", True)
        Assert.False(viewer.IsDeclared("a,b"))
    End Sub

    ' ---------------------------------------------------------------- the switch

    <Fact>
    Public Sub Reading_the_switch_creates_no_value_and_an_absent_value_is_off()
        Dim port As New CountingSettings()
        Dim viewer As New ExchangeRegistryCommandSwitch(ExchangeCommandProgram.Viewer, port)
        Dim manager As New ExchangeRegistryCommandSwitch(ExchangeCommandProgram.ShareManager, port)
        Assert.False(viewer.IsOn)
        Assert.False(manager.IsOn)
        Assert.True(viewer.SetByPerson(False))           ' off to off writes nothing
        Assert.Equal(0, port.Writes)
        Assert.Empty(port.Values)
        For Each name As String In ExchangeCommandSwitchNames.All
            Assert.False(port.Values.ContainsKey(name))
        Next
    End Sub

    <Fact>
    Public Sub Each_program_has_its_own_value_and_the_one_writer_tells_Changed_once()
        Dim port As New CountingSettings()
        Dim viewer As New ExchangeRegistryCommandSwitch(ExchangeCommandProgram.Viewer, port)
        Dim manager As New ExchangeRegistryCommandSwitch(ExchangeCommandProgram.ShareManager, port)
        Dim news As Integer = 0
        AddHandler viewer.Changed, Sub(s As Object, e As EventArgs) news += 1

        Assert.True(viewer.SetByPerson(True))
        Assert.True(viewer.IsOn)
        Assert.False(manager.IsOn)                       ' one program's switch never turns the other on
        Assert.Equal(1, news)
        Assert.Equal({ExchangeCommandSwitchNames.Viewer}, port.Values.Keys.ToArray())
        Assert.True(viewer.SetByPerson(True))            ' no change, no news
        Assert.Equal(1, news)
        Assert.True(viewer.SetByPerson(False))
        Assert.False(viewer.IsOn)
        Assert.Equal(2, news)
        Assert.NotEqual(ExchangeCommandSwitchNames.Viewer, ExchangeCommandSwitchNames.ShareManager)
    End Sub

    <Fact>
    Public Sub A_stored_value_other_than_one_reads_as_off()
        Dim port As New CountingSettings()
        port.Values(ExchangeCommandSwitchNames.Viewer) = "true"
        Assert.False(New ExchangeRegistryCommandSwitch(ExchangeCommandProgram.Viewer, port).IsOn)
        port.Values(ExchangeCommandSwitchNames.Viewer) = "1"
        Assert.True(New ExchangeRegistryCommandSwitch(ExchangeCommandProgram.Viewer, port).IsOn)
    End Sub

    ' ---------------------------------------------------------------- what keeps the switch out of reach

    <Fact>
    Public Sub No_source_outside_the_switch_names_the_two_values_except_the_profile_reset()
        Dim root As String = Path.Combine(RepoRoot(), "src")
        Dim allowed As String() = {"Exchange" & Path.DirectorySeparatorChar & "ExchangeCommandSwitch.vb",
                                   "Exchange" & Path.DirectorySeparatorChar & "ExchangeCommandDeclaration.vb",
                                   "ExchangeKit" & Path.DirectorySeparatorChar & "ExchangeKitCommands.vb",
                                   "ProfileReset" & Path.DirectorySeparatorChar & "ProfileResetScope.vb"}
        Dim offenders As New List(Of String)
        For Each sourceFile As String In Directory.EnumerateFiles(root, "*.vb", SearchOption.AllDirectories)
            If sourceFile.IndexOf(Path.DirectorySeparatorChar & "obj" & Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) >= 0 Then Continue For
            Dim relative As String = sourceFile.Substring(root.Length + 1)
            If allowed.Contains(relative) Then Continue For
            Dim text As String = File.ReadAllText(sourceFile)
            If text.Contains("Exchange_CommandSwitch") OrElse text.Contains("Exchange_CommandDeclared") Then offenders.Add(relative)
        Next
        Assert.True(offenders.Count = 0, "These sources name a value of the switch or of the declaration, so an export, an import or a log package could carry it: " & String.Join(", ", offenders))
    End Sub

    <Fact>
    Public Sub The_log_package_does_not_allow_either_value()
        Dim logPackage As String = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Support", "LogPackage.vb"))
        For Each name As String In ExchangeCommandSwitchNames.All.Concat(ExchangeCommandDeclaredStore.AllNames)
            Assert.DoesNotContain(name, logPackage)
        Next
    End Sub

    <Fact>
    Public Sub The_settings_export_does_not_carry_the_switch()
        Dim root As String = Path.Combine(RepoRoot(), "src")
        For Each sourceFile As String In Directory.EnumerateFiles(root, "ModernViewerPreferences*.vb")
            Dim text As String = File.ReadAllText(sourceFile)
            Assert.DoesNotContain("CommandSwitch", text)
            Assert.DoesNotContain("CommandDeclared", text)
        Next
    End Sub

    <Fact>
    Public Sub Only_a_settings_window_calls_the_one_writer()
        Dim root As String = Path.Combine(RepoRoot(), "src")
        Dim forbidden As String() = {"Exchange" & Path.DirectorySeparatorChar, "RemoteControl" & Path.DirectorySeparatorChar, "AppCommands" & Path.DirectorySeparatorChar}
        Dim offenders As New List(Of String)
        For Each sourceFile As String In Directory.EnumerateFiles(root, "*.vb", SearchOption.AllDirectories)
            Dim relative As String = sourceFile.Substring(root.Length + 1)
            If Not File.ReadAllText(sourceFile).Contains(".SetByPerson(") Then Continue For
            If forbidden.Any(Function(f) relative.StartsWith(f, StringComparison.OrdinalIgnoreCase)) Then offenders.Add(relative)
            If relative.StartsWith("Main_Form", StringComparison.OrdinalIgnoreCase) Then offenders.Add(relative)
        Next
        Assert.True(offenders.Count = 0, "A second writer of the switch: " & String.Join(", ", offenders))
    End Sub

    <Fact>
    Public Sub A_profile_reset_turns_the_viewer_switch_off()
        Assert.True(ProfileResetScope.IsResetName(ExchangeCommandSwitchNames.Viewer))
    End Sub

    ' ---------------------------------------------------------------- the viewer's session asks the same question

    <Fact>
    Public Sub The_session_is_due_only_when_the_switch_and_the_key_differ_from_what_was_declared()
        Dim settings As New CountingSettings()
        Dim root As String = Path.Combine(Path.GetTempPath(), "fms-cmddecl-" & Guid.NewGuid().ToString("N"))
        Try
            Dim store As New ExchangeEntryStore(settings, root, Nothing)
            Dim entry As ExchangeEntry = EntryOf()
            Dim commandSwitch As New ExchangeMemoryCommandSwitch(False)
            Dim declared As New ExchangeCommandDeclaredStore(ExchangeCommandProgram.Viewer, settings)
            Dim ports As New ExchangeConsumerPorts With {.Entries = store, .CommandSwitch = commandSwitch, .CommandDeclared = declared}
            Using session As New ExchangeEntrySession(entry, ports)
                Assert.False(session.IsCommandDeclarationDue())            ' off and nothing declared: nothing is owed, no key is read or made
                Assert.False(Directory.Exists(root))
                commandSwitch.SetForTest(True)
                Assert.False(session.IsCommandDeclarationDue())            ' on, but there is no key yet: the first key's enroll carries it
                Using key As ExchangeDeviceKey = ExchangeDeviceKeys.LoadOrCreate(store.DeviceKeysFor(entry.Id), entry.DeviceId)
                    Assert.NotNull(key)
                End Using
                Assert.True(session.IsCommandDeclarationDue())             ' on, the key held, nothing declared
                declared.Record(entry.DeviceId, True)
                Assert.False(session.IsCommandDeclarationDue())            ' what the last enroll declared is what is wanted
                commandSwitch.SetForTest(False)
                Assert.True(session.IsCommandDeclarationDue() = (Not IsHeldBack()))   ' the withdrawal is owed, except in the conformance build
            End Using
        Finally
            If Directory.Exists(root) Then Directory.Delete(root, True)
        End Try
    End Sub

    Private Shared Function IsHeldBack() As Boolean
#If REMOTE_CONFORMANCE_BUILD Then
        Return True
#Else
        Return False
#End If
    End Function

    ' ---------------------------------------------------------------- local-only access mode store (REMOTE-CONTROL 0.29 rule 32)

    <Fact>
    Public Sub AccessMode_store_is_dormant_defaults_to_strict_and_raises_Changed_once()
        Dim port As New CountingSettings()
        Dim viewer As New ExchangeRegistryAccessModeStore(ExchangeCommandProgram.Viewer, port)
        Dim manager As New ExchangeRegistryAccessModeStore(ExchangeCommandProgram.ShareManager, port)
        Dim events As Integer = 0
        AddHandler viewer.Changed, Sub(s As Object, e As EventArgs) events += 1

        Assert.Equal(RemoteControlAccessMode.Strict, viewer.Mode)
        Assert.Equal(RemoteControlAccessMode.Strict, manager.Mode)
        Assert.True(viewer.SetLocally(RemoteControlAccessMode.Strict))
        Assert.Equal(0, port.Writes)
        Assert.Empty(port.Values)

        Assert.True(viewer.SetLocally(RemoteControlAccessMode.Personal))
        Assert.Equal(RemoteControlAccessMode.Personal, viewer.Mode)
        Assert.Equal(RemoteControlAccessMode.Strict, manager.Mode)
        Assert.Equal(1, events)
        Assert.True(viewer.SetLocally(RemoteControlAccessMode.Personal))
        Assert.Equal(1, events)

        ' Unrecognized / tampered value fails closed to Strict.
        port.Values(ExchangeAccessModeNames.Viewer) = "paranoid"
        Assert.Equal(RemoteControlAccessMode.Strict, New ExchangeRegistryAccessModeStore(ExchangeCommandProgram.Viewer, port).Mode)
    End Sub

    <Fact>
    Public Sub AccessMode_values_are_isolated_classified_and_never_written_by_remote_or_import_code()
        Dim root As String = Path.Combine(RepoRoot(), "src")
        Dim allowed As String() = {"Exchange" & Path.DirectorySeparatorChar & "ExchangeCommandSwitch.vb",
                                   "ProfileReset" & Path.DirectorySeparatorChar & "ProfileResetScope.vb"}
        Dim offenders As New List(Of String)
        Dim writers As New List(Of String)
        Dim forbiddenWriters As String() = {"Exchange" & Path.DirectorySeparatorChar, "RemoteControl" & Path.DirectorySeparatorChar, "AppCommands" & Path.DirectorySeparatorChar}
        For Each sourceFile As String In Directory.EnumerateFiles(root, "*.vb", SearchOption.AllDirectories)
            If sourceFile.IndexOf(Path.DirectorySeparatorChar & "obj" & Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) >= 0 Then Continue For
            Dim relative As String = sourceFile.Substring(root.Length + 1)
            Dim text As String = File.ReadAllText(sourceFile)
            If Not allowed.Contains(relative) AndAlso text.Contains("Exchange_AccessMode") Then offenders.Add(relative)
            If text.Contains(".SetLocally(") AndAlso forbiddenWriters.Any(Function(f) relative.StartsWith(f, StringComparison.OrdinalIgnoreCase)) Then writers.Add(relative)
        Next
        Assert.True(offenders.Count = 0, "Unexpected Exchange_AccessMode references: " & String.Join(", ", offenders))
        Assert.True(writers.Count = 0, "Remote/library code calls SetLocally: " & String.Join(", ", writers))

        Dim logPackage As String = File.ReadAllText(Path.Combine(root, "Support", "LogPackage.vb"))
        For Each name As String In ExchangeAccessModeNames.All
            Assert.DoesNotContain(name, logPackage)
        Next
        For Each sourceFile As String In Directory.EnumerateFiles(root, "ModernViewerPreferences*.vb")
            Assert.DoesNotContain("AccessMode", File.ReadAllText(sourceFile))
        Next
        Assert.True(ProfileResetScope.IsResetName(ExchangeAccessModeNames.Viewer))
        Assert.True(ProfileResetScope.IsKeptName(ExchangeAccessModeNames.ShareManager))
    End Sub

    <Fact>
    Public Sub CommandDeclaration_Wanted_accounts_for_personal_mode()
        Dim offSwitch As New ExchangeMemoryCommandSwitch(False)
        Assert.False(ExchangeCommandDeclaration.Wanted(offSwitch, hasKey:=True, personalActive:=False))
        Assert.True(ExchangeCommandDeclaration.Wanted(offSwitch, hasKey:=True, personalActive:=True))
        Assert.False(ExchangeCommandDeclaration.Wanted(offSwitch, hasKey:=False, personalActive:=True))
    End Sub

    <Fact>
    Public Sub CapabilityDeclaration_bypasses_stale_persisted_accepted_set_when_circle_record_kept_without_capability()
        Dim port As New CountingSettings()
        Dim store As New ExchangeCommandDeclaredStore(ExchangeCommandProgram.Viewer, port)
        Dim wanted As List(Of String) = ExchangeCapabilityDeclaration.Declarable(isResourceConsumer:=True, hasKey:=True)
        Dim kem As String = KemOfAKey()
        Dim circleRec As New ExchangeCircleRecord(1, "24Ns3GBEVMb94CSQCJMrog", 1UI, "buMaaMhK9KjKDmRoqsGG4XdcNVD_Y7p9HQSbU8XrDM0")

        ' Pre-downgrade run accepted the full capability set.
        Dim beforeDowngrade As New ExchangeCapabilityDeclaration(store)
        beforeDowngrade.RecordAccepted(DeviceId, wanted)

        ' Build returns after an older version ran: server kept circle record without circle-v1.
        Dim afterReturn As New ExchangeCapabilityDeclaration(store)
        Dim ownWithCircle As New ExchangeDeviceRecord("{}", DeviceId, "STAGING", ExchangeWire.ProductWindows, "26.12.20.1850", "windows",
                                                      {ExchangeWire.RoleResourceConsumer}, ExchangeWire.PresenceOnline, String.Empty,
                                                      capabilities:={ExchangeSealedNames.CapabilityE2e}, e2eKem:=kem, circle:=circleRec)
        Assert.True(afterReturn.IsDue(ownWithCircle, isResourceConsumer:=True))

        ' Older server without circle record still respects persisted AcceptedSet to prevent loops.
        Dim ownNoCircle As New ExchangeDeviceRecord("{}", DeviceId, "STAGING", ExchangeWire.ProductWindows, "26.12.20.1850", "windows",
                                                    {ExchangeWire.RoleResourceConsumer}, ExchangeWire.PresenceOnline, String.Empty,
                                                    capabilities:={ExchangeSealedNames.CapabilityE2e}, e2eKem:=kem)
        Assert.False(afterReturn.IsDue(ownNoCircle, isResourceConsumer:=True))

        ' After attempting once in this process run, in-memory suppression avoids repeat loops.
        afterReturn.RecordAccepted(DeviceId, wanted)
        Assert.False(afterReturn.IsDue(ownWithCircle, isResourceConsumer:=True))

        ' Once circle-v1 is listed on the server again, nothing is due.
        Dim nextStart As New ExchangeCapabilityDeclaration(store)
        Dim ownRestored As New ExchangeDeviceRecord("{}", DeviceId, "STAGING", ExchangeWire.ProductWindows, "26.12.29.1406", "windows",
                                                    {ExchangeWire.RoleResourceConsumer}, ExchangeWire.PresenceOnline, String.Empty,
                                                    capabilities:=wanted.ToArray(), e2eKem:=kem, circle:=circleRec)
        Assert.False(nextStart.IsDue(ownRestored, isResourceConsumer:=True))
    End Sub

End Class
#End If
