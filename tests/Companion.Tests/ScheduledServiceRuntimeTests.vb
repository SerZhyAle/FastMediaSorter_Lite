Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.IO
Imports FastMediaSorterCompanion
Imports Xunit

<Collection(ScheduledCollection.Name)>
Public Class ScheduledServiceRuntimeTests
    <Theory>
    <InlineData(1UI, True)>
    <InlineData(15UI, True)>
    <InlineData(4UI, False)>
    <InlineData(5UI, False)>
    Public Sub Stop_and_preshutdown_signal_the_same_orderly_stop(control As UInteger, expected As Boolean)
        Assert.Equal(expected, ScheduledServiceRuntime.IsStopControl(control))
    End Sub

    <Fact>
    Public Sub The_service_switch_accepts_only_the_optional_absolute_store()
        Dim folder As String = ""
        Assert.True(ScheduledServiceRuntime.TryParseArguments({"--scheduled-service"}, folder))
        Assert.Null(folder)
        Assert.True(ScheduledServiceRuntime.TryParseArguments({"--scheduled-service", "--store", "C:\test folder"}, folder))
        Assert.Equal("C:\test folder", folder)
        Assert.False(ScheduledServiceRuntime.TryParseArguments({"--scheduled-service", "--store", "relative"}, folder))
        Assert.False(ScheduledServiceRuntime.TryParseArguments({"--scheduled-service", "--tray"}, folder))
    End Sub

    <Fact>
    Public Sub The_service_notice_advertises_only_available_actions_and_sides()
        Dim localOnly As String() = ScheduledServiceConditions.Capabilities(False, False, False, False)
        Assert.Contains("copy", localOnly)
        Assert.Contains("side:path", localOnly)
        Assert.Contains("side:resource", localOnly)
        Assert.DoesNotContain("side:drive", localOnly)
        Assert.DoesNotContain("fill_free_space", localOnly)
        Assert.DoesNotContain("backup", localOnly)
        Assert.DoesNotContain("backup_dated", localOnly)
        Dim withHelper As String() = ScheduledServiceConditions.Capabilities(True, True, False, False)
        Assert.Contains("fill_free_space", withHelper)
        Assert.Contains("backup", withHelper)
        Assert.DoesNotContain("backup_dated", withHelper)

        Using tree As New ScratchTree()
            Using election As New ScheduledElection(tree.Dir("state")) With {.Kind = "service", .OfferedCapabilities = localOnly}
                Assert.True(election.TryAcquire(DateTime.Now))
                Using reader As New ScheduledElection(tree.Dir("state"))
                    reader.ReadNotice()
                    Assert.Equal(localOnly, reader.Capabilities)
                    Assert.True(election.RefreshCapabilities(withHelper))
                    reader.ReadNotice()
                    Assert.Equal(withHelper, reader.Capabilities)
                End Using
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub The_registry_seam_reads_and_writes_the_existing_VB_settings_and_resource_handles()
        Using hive As New ScratchHive()
            Dim host As IScheduledKitHost = ScheduledKitHost.Current
            Dim application As String = host.SettingsApplication
            Dim section As String = host.SettingsSection
            Microsoft.VisualBasic.Interaction.SaveSetting(application, section, "ServiceTest", "from VB")
            Assert.Equal("from VB", ScheduledRegistry.ReadSetting(application, section, "ServiceTest", ""))
            Assert.Equal("from VB", host.ReadSetting("ServiceTest"))
            host.WriteSetting("ServiceTest", "from seam")
            Assert.Equal("from seam", Microsoft.VisualBasic.Interaction.GetSetting(application, section, "ServiceTest", ""))
            Assert.Equal("fallback", ScheduledRegistry.ReadSetting(application, section, "MissingServiceTest", "fallback"))
            Dim secrets As New RegistryResourceSecretStore()
            secrets.PutBlob("test-handle", "test-blob")
            Assert.Equal("test-blob", ScheduledRegistry.ReadSetting(application, "ResourceSecrets", "test-handle", ""))
            Assert.Contains("test-handle", secrets.AllHandles())
            secrets.DeleteBlob("test-handle")
            Assert.DoesNotContain("test-handle", secrets.AllHandles())
        End Using
    End Sub

    <Fact>
    Public Sub Mapped_letter_is_a_service_condition_and_never_a_stored_halt()
        Using tree As New ScratchTree(), hive As New ScratchHive()
            Dim store As New ScheduledStore(tree.Dir("state"))
            Dim clock As New ManualClock(New DateTime(2026, 12, 18, 12, 0, 0))
            Dim op As New ScheduledOperation With {.Id = "mapped", .Action = ScheduledAction.Copy,
                .StartDate = clock.Now.Date, .CreatedAt = clock.Now.AddDays(-1)}
            op.Source.Path = "C:\source"
            op.Destination.Path = "Z:\destination"
            Dim fixedVolume As Func(Of String, Boolean) = Function(root) root = "C:\"
            Assert.Equal("Z:", ScheduledServiceConditions.UnreachableLetter(op, fixedVolume))
            Assert.Equal(ScheduledSaveOutcome.Saved, store.SaveDefinition(op))
            Dim operationFile As String = Path.Combine(store.FolderPath, op.Id & ".json")
            Dim before As String = File.ReadAllText(operationFile)
            Dim timers As New RecordingTimers()
            Dim services As New ScheduledServices With {.Clock = AddressOf clock.Read, .LocateFileDo = Function() ""}
            Using engine As New ScheduledEngine(store, New ScheduledJournal(store.FolderPath), services, timers) With {
                .HostMode = ScheduledHostMode.Service, .ComponentOn = Function() True,
                .OriginPresent = Function(record) True, .FixedVolume = fixedVolume}
                engine.Start()
                Assert.True(engine.IsHosting)
                Using reader As New ScheduledElection(store.FolderPath)
                    reader.ReadNotice()
                    Assert.Contains("copy", reader.Capabilities)
                    Assert.DoesNotContain("side:drive", reader.Capabilities)
                    Assert.DoesNotContain("fill_free_space", reader.Capabilities)
                End Using
                Assert.Empty(timers.Live)
                Assert.Equal(TriggerOutcome.NothingToRun, engine.RunNow(op.Id))
                Assert.Equal(TriggerOutcome.NothingToRun, engine.RunAllNow())
                Assert.Equal("Z:", Assert.Single(engine.Snapshot()).UnreachableServiceLetter)
                Assert.Equal(ScheduledHalt.None, store.TryLoad(op.Id).Halt)
                Assert.False(store.TryLoad(op.Id).Record.NextRunAt.HasValue)
                Assert.Equal(before, File.ReadAllText(operationFile))

                Using app As New ScheduledEngine(store, New ScheduledJournal(store.FolderPath), services, New RecordingTimers()) With {.FixedVolume = fixedVolume}
                    app.Start()
                    Assert.False(app.IsHosting)
                    Assert.Equal("Z:", Assert.Single(app.Snapshot()).UnreachableServiceLetter)
                    Assert.Equal(TriggerOutcome.NothingToRun, app.RunNow(op.Id))
                End Using

                ' A fixed drive, or a UNC path, no longer has the service condition.
                op.Destination.Path = "\\server\share\folder"
                Assert.Equal("", ScheduledServiceConditions.UnreachableLetter(op, fixedVolume))
                op.Destination.Path = "C:\destination"
                Assert.Equal("", ScheduledServiceConditions.UnreachableLetter(op, fixedVolume))
                engine.FixedVolume = Function(root) True
                engine.PollStore()
                Assert.Single(timers.Live)
                Assert.Equal("", Assert.Single(engine.Snapshot()).UnreachableServiceLetter)
                Assert.Equal(ScheduledHalt.None, store.TryLoad(op.Id).Halt)
            End Using
        End Using
    End Sub
End Class
