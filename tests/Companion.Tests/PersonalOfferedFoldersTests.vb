Option Strict On
Option Explicit On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Sza.UiKit.Model
Imports Xunit

''' <summary>
''' Unit tests for FMSWIN-1317: personal-mode P10/P10a offered drives and folders,
''' hot-plug drive behavior, pre-link preservation, Reset, empty state, strict canonical
''' path/symlink/secret-store rejection, additive worker blockedPaths, ExchangePublisher
''' personal-mode option wiring, and OfferedFoldersPage AutomationIds.
''' </summary>
Public Class PersonalOfferedFoldersTests

    Private NotInheritable Class MemoryPort
        Implements IExchangeSettingsPort

        Public ReadOnly Values As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        Public WriteCount As Integer

        Public Function GetValue(name As String) As String Implements IExchangeSettingsPort.GetValue
            Dim value As String = Nothing
            Return If(Values.TryGetValue(name, value), value, "")
        End Function

        Public Sub SetValue(name As String, value As String) Implements IExchangeSettingsPort.SetValue
            WriteCount += 1
            Values(name) = If(value, "")
        End Sub

        Public Sub DeleteValue(name As String) Implements IExchangeSettingsPort.DeleteValue
            WriteCount += 1
            Values.Remove(name)
        End Sub
    End Class

    Private NotInheritable Class Rig
        Public ReadOnly Port As New MemoryPort()
        Public ReadOnly Store As PersonalOfferedStore
        Public Drives As List(Of PersonalOfferedDrive)
        Public PreLink As List(Of String) = New List(Of String)()
        Public ReadOnly Params As New Dictionary(Of String, ShareRootParams)(StringComparer.OrdinalIgnoreCase)
        Public ReadOnly SecretRoots As IReadOnlyList(Of String)
        Public LinkMap As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        Public AppliedFolders As List(Of ShareFolder)
        Public AppliedBlocked As IReadOnlyList(Of String)
        Public ApplyCount As Integer
        Public PersonalActive As Boolean = True
        Public ReadOnly Manager As PersonalOfferedManager

        Public Sub New(Optional initialDrives As IEnumerable(Of PersonalOfferedDrive) = Nothing)
            Store = New PersonalOfferedStore(Port)
            Drives = If(initialDrives IsNot Nothing,
                        New List(Of PersonalOfferedDrive)(initialDrives),
                        New List(Of PersonalOfferedDrive) From {
                            New PersonalOfferedDrive("C:\", "System", DriveType.Fixed),
                            New PersonalOfferedDrive("D:\", "Data", DriveType.Fixed)})
            SecretRoots = PersonalOfferedPathGuard.ProtectedSecretStoreRoots(
                "C:\Users\Alice\AppData\Local",
                "C:\ProgramData",
                "C:\Users\Alice\AppData\Roaming")
            Manager = New PersonalOfferedManager(
                Store,
                Function() Drives.ToArray(),
                Function() PreLink.ToArray(),
                Function(path)
                    Dim p As ShareRootParams = Nothing
                    Return If(Params.TryGetValue(path, p), p.Clone(), New ShareRootParams())
                End Function,
                Function(path, value)
                    Params(path) = value.Clone()
                    Return True
                End Function,
                Function(folders, blocked)
                    ApplyCount += 1
                    AppliedFolders = New List(Of ShareFolder)(folders)
                    AppliedBlocked = blocked
                    Return Task.CompletedTask
                End Function,
                Function() PersonalActive,
                SecretRoots,
                Function(segment)
                    Dim target As String = Nothing
                    Return If(LinkMap.TryGetValue(segment, target), target, "")
                End Function)
        End Sub
    End Class

    Private Shared Function CommandsOf(page As SettingsPage, groupId As String) As IReadOnlyList(Of KitCommand)
        Dim grp As SettingGroup = page.Groups.FirstOrDefault(Function(g) String.Equals(g.Id, groupId, StringComparison.Ordinal))
        If grp Is Nothing OrElse grp.Commands Is Nothing Then Return Array.Empty(Of KitCommand)()
        Return grp.Commands
    End Function

    Private Shared Function RowsOf(page As SettingsPage, groupId As String) As SettingBase()
        Dim grp As SettingGroup = page.Groups.FirstOrDefault(Function(g) String.Equals(g.Id, groupId, StringComparison.Ordinal))
        If grp Is Nothing OrElse grp.DynamicRows Is Nothing Then Return Array.Empty(Of SettingBase)()
        Return grp.DynamicRows.Invoke()
    End Function

    ' --- 1. Untouched state and dormant open ----------------------------------------------------------------

    <Fact>
    Public Sub Untouched_offers_all_fixed_and_removable_drives_read_write_and_writes_nothing()
        Dim r As New Rig()
        Assert.Equal(PersonalOfferedStateKind.Untouched, r.Manager.EffectiveStateKind())

        Dim entries As IReadOnlyList(Of PersonalOfferedEntry) = r.Manager.ResolveEntries()
        Assert.Equal(2, entries.Count)
        Assert.All(entries, Sub(e)
                                Assert.False(e.IsReadOnly)
                                Assert.True(e.IsDrive)
                            End Sub)
        Assert.Equal(0, r.Port.WriteCount)

        Dim ctx As New ManagerPageContext With {.IsFixture = True, .OfferedFolders = r.Manager}
        Dim page As SettingsPage = OfferedFoldersPage.Build(ctx)
        Dim rows As SettingBase() = RowsOf(page, ExternalControlElementIds.OfferedList)
        Assert.Equal(2, rows.Length)
        Assert.Equal(0, r.Port.WriteCount)
    End Sub

    ' --- 2. Hot-plug drive behavior -------------------------------------------------------------------------

    <Fact>
    Public Async Function Hot_plug_in_untouched_auto_adds_and_pushes_to_worker() As Task
        Dim r As New Rig()
        Assert.False(Await r.Manager.RefreshDrivesAsync()) ' baseline capture

        r.Drives.Add(New PersonalOfferedDrive("E:\", "Usb", DriveType.Removable))
        Assert.True(Await r.Manager.RefreshDrivesAsync())

        Dim entries As IReadOnlyList(Of PersonalOfferedEntry) = r.Manager.ResolveEntries()
        Assert.Equal(3, entries.Count)
        Assert.Contains(entries, Function(e) String.Equals(e.HostPath, "E:\", StringComparison.OrdinalIgnoreCase))
        Assert.Empty(r.Manager.PendingNewDrives())
        Assert.Equal(1, r.ApplyCount)
        Assert.Equal(3, r.AppliedFolders.Count)
        Assert.NotNull(r.AppliedBlocked)
        Assert.Contains(r.AppliedBlocked, Function(p) p.EndsWith("FastMediaSorterCompanion", StringComparison.OrdinalIgnoreCase))

        ' Unplugging removes E:\ automatically in Untouched mode.
        r.Drives.RemoveAll(Function(d) d.RootPath = "E:\")
        Assert.True(Await r.Manager.RefreshDrivesAsync())
        Assert.Equal(2, r.Manager.ResolveEntries().Count)
        Assert.Equal(2, r.ApplyCount)
    End Function

    <Fact>
    Public Async Function Hot_plug_in_edited_surfaces_offer_without_auto_adding() As Task
        Dim r As New Rig()
        Assert.True((Await r.Manager.RenameAsync("C:\", "MainDrive")).Ok) ' first edit -> Edited
        Assert.Equal(PersonalOfferedStateKind.Edited, r.Manager.EffectiveStateKind())

        Assert.False(Await r.Manager.RefreshDrivesAsync()) ' baseline capture
        r.Drives.Add(New PersonalOfferedDrive("F:\", "Flash", DriveType.Removable))
        Assert.True(Await r.Manager.RefreshDrivesAsync())

        ' NOT auto-added!
        Assert.Equal(2, r.Manager.ResolveEntries().Count)
        Assert.DoesNotContain(r.Manager.ResolveEntries(), Function(e) e.HostPath = "F:\")
        Dim pending As IReadOnlyList(Of PersonalOfferedDrive) = r.Manager.PendingNewDrives()
        Assert.Single(pending)
        Assert.Equal("F:\", pending(0).RootPath)

        ' Dismiss removes offer without adding.
        r.Manager.DismissNewDriveOffer("F:\")
        Assert.Empty(r.Manager.PendingNewDrives())
        Assert.Equal(2, r.Manager.ResolveEntries().Count)

        ' Re-plugging via unplug+plug surfaces offer again; unplug clears it.
        r.Drives.RemoveAll(Function(d) d.RootPath = "F:\")
        Await r.Manager.RefreshDrivesAsync()
        r.Drives.Add(New PersonalOfferedDrive("F:\", "Flash", DriveType.Removable))
        Await r.Manager.RefreshDrivesAsync()
        Assert.Single(r.Manager.PendingNewDrives())

        ' Accepting via AddDrive adds it and clears the pending offer.
        Assert.True((Await r.Manager.AddDriveAsync("F:\")).Ok)
        Assert.Empty(r.Manager.PendingNewDrives())
        Assert.Contains(r.Manager.ResolveEntries(), Function(e) e.HostPath = "F:\")
    End Function

    ' --- 3. Local edits transition Untouched -> Edited & preserve PINs -------------------------------------

    <Fact>
    Public Async Function First_edit_transitions_to_edited_and_preserves_pin_and_read_only() As Task
        Dim r As New Rig()
        r.Params("C:\") = New ShareRootParams With {.AccessPin = "4321", .IsDestination = True}

        Dim roRes As PersonalOfferedEditResult = Await r.Manager.SetReadOnlyAsync("C:\", True)
        Assert.True(roRes.Ok)
        Assert.Equal(PersonalOfferedStateKind.Edited, r.Manager.EffectiveStateKind())

        Dim updatedParams As ShareRootParams = r.Params("C:\")
        Assert.True(updatedParams.IsReadOnly)
        Assert.False(updatedParams.IsDestination)
        Assert.False(updatedParams.IsWritable())
        Assert.Equal("4321", updatedParams.AccessPin)

        Dim folderRes As PersonalOfferedEditResult = Await r.Manager.AddFolderAsync("D:\Photos")
        Assert.True(folderRes.Ok)
        Assert.True((Await r.Manager.RenameAsync("D:\Photos", "Family/2026")).Ok)

        Dim folders As List(Of ShareFolder) = r.Manager.BuildWorkerFolders()
        Dim cRoot As ShareFolder = folders.Single(Function(f) f.hostPath = "C:\")
        Assert.True(cRoot.readOnly)
        Assert.Equal("4321", cRoot.accessPin)
        Dim photosRoot As ShareFolder = folders.Single(Function(f) f.hostPath = "D:\Photos")
        Assert.Equal("Family-2026", photosRoot.name)
    End Function

    ' --- 4. Pre-link preservation & Add all drives ----------------------------------------------------------

    <Fact>
    Public Async Function Pre_link_shares_start_as_edited_preserving_pins_and_offer_add_all_drives() As Task
        Dim r As New Rig()
        r.PreLink.Add("D:\Private")
        r.Params("D:\Private") = New ShareRootParams With {
            .Label = "Vault",
            .AccessPin = "9876",
            .IsReadOnly = True}

        Assert.Equal(PersonalOfferedStateKind.Edited, r.Manager.EffectiveStateKind())
        Assert.True(r.Manager.CanAddAllDrives())
        Assert.Equal(0, r.Port.WriteCount) ' reading pre-link state changes nothing

        Dim initialEntries As IReadOnlyList(Of PersonalOfferedEntry) = r.Manager.ResolveEntries()
        Assert.Single(initialEntries)
        Assert.Equal("D:\Private", initialEntries(0).HostPath)
        Assert.Equal("Vault", initialEntries(0).Name)
        Assert.True(initialEntries(0).IsReadOnly)

        Assert.True((Await r.Manager.AddAllDrivesAsync()).Ok)
        Assert.False(r.Manager.CanAddAllDrives())

        Dim after As List(Of ShareFolder) = r.Manager.BuildWorkerFolders()
        Assert.Equal(3, after.Count)
        Dim vault As ShareFolder = after.Single(Function(f) f.hostPath = "D:\Private")
        Assert.Equal("Vault", vault.name)
        Assert.True(vault.readOnly)
        Assert.Equal("9876", vault.accessPin)
        Assert.Contains(after, Function(f) f.hostPath = "C:\")
        Assert.Contains(after, Function(f) f.hostPath = "D:\")
    End Function

    ' --- 5. Reset returns to Untouched ----------------------------------------------------------------------

    <Fact>
    Public Async Function Show_all_drives_again_resets_edited_to_untouched() As Task
        Dim r As New Rig()
        r.PreLink.Add("D:\OnlyThis")
        Assert.Equal(PersonalOfferedStateKind.Edited, r.Manager.EffectiveStateKind())
        Assert.Single(r.Manager.ResolveEntries())

        Assert.True((Await r.Manager.ShowAllDrivesAgainAsync()).Ok)
        Assert.Equal(PersonalOfferedStateKind.Untouched, r.Manager.EffectiveStateKind())
        Assert.Equal(2, r.Manager.ResolveEntries().Count)
        Assert.False(r.Manager.CanAddAllDrives())
    End Function

    ' --- 6. Empty state exposes nothing ---------------------------------------------------------------------

    <Fact>
    Public Async Function Removing_last_entry_stays_edited_exposes_nothing_and_renders_empty_state() As Task
        Dim r As New Rig()
        Assert.True((Await r.Manager.RemoveAsync("C:\")).Ok)
        Assert.True((Await r.Manager.RemoveAsync("D:\")).Ok)

        Assert.Equal(PersonalOfferedStateKind.Edited, r.Manager.EffectiveStateKind())
        Assert.True(r.Manager.IsEmpty())
        Assert.Empty(r.Manager.BuildWorkerFolders())
        Assert.False(r.Manager.IsTargetPathAllowed("C:\Windows"))

        Dim ctx As New ManagerPageContext With {.IsFixture = True, .OfferedFolders = r.Manager}
        Dim page As SettingsPage = OfferedFoldersPage.Build(ctx)
        Dim rows As SettingBase() = RowsOf(page, ExternalControlElementIds.OfferedList)
        Assert.Single(rows)
        Assert.Equal(ExternalControlElementIds.OfferedEmpty, rows(0).Id)
    End Function

    ' --- 7. Strict confinement & secret-store protection (P11) ----------------------------------------------

    <Fact>
    Public Sub Confinement_rejects_traversal_prefix_collision_symlinks_and_secret_stores()
        Dim r As New Rig()
        Dim offered As String() = {"D:\Photos"}

        ' Allowed inside listed root.
        Assert.True(PersonalOfferedPathGuard.IsPathAllowed(offered, "D:\Photos\2026\pic.jpg", r.SecretRoots, Function(s) ""))
        Assert.True(PersonalOfferedPathGuard.IsRelativePathAllowed(offered, "D:\Photos", "2026\pic.jpg", r.SecretRoots, Function(s) ""))

        ' Prefix collision rejected.
        Assert.False(PersonalOfferedPathGuard.IsPathAllowed(offered, "D:\Photos2\secret.txt", r.SecretRoots, Function(s) ""))

        ' Traversal rejected.
        Assert.False(PersonalOfferedPathGuard.IsPathAllowed(offered, "D:\Photos\..\Secret\doc.txt", r.SecretRoots, Function(s) ""))
        Assert.False(PersonalOfferedPathGuard.IsRelativePathAllowed(offered, "D:\Photos", "..\Secret\doc.txt", r.SecretRoots, Function(s) ""))
        Assert.False(PersonalOfferedPathGuard.IsRelativePathAllowed(offered, "D:\Photos", "C:\Windows", r.SecretRoots, Function(s) ""))

        ' Symlink / junction escape outside listed root rejected.
        r.LinkMap("D:\Photos\Escape") = "E:\Outside"
        Assert.False(PersonalOfferedPathGuard.IsPathAllowed(offered, "D:\Photos\Escape\a.txt", r.SecretRoots,
                                                           Function(s) If(r.LinkMap.ContainsKey(s), r.LinkMap(s), "")))

        ' Direct secret stores rejected even when C:\ is offered.
        Dim allDrives As String() = {"C:\"}
        Assert.True(PersonalOfferedPathGuard.IsPathAllowed(allDrives, "C:\Users\Alice\Pictures\a.jpg", r.SecretRoots, Function(s) ""))
        For Each secret As String In {
            "C:\Users\Alice\AppData\Local\FastMediaSorterCompanion",
            "C:\Users\Alice\AppData\Local\FastMediaSorterCompanion\host.key",
            "C:\Users\Alice\AppData\Local\SZA\FastMediaSorter\device-token.dat",
            "C:\ProgramData\FastMediaSorterCompanion\shares.json",
            "C:\Users\Alice\AppData\Roaming\Microsoft\Protect\S-1-5-21",
            "C:\Users\Alice\AppData\Local\Microsoft\Protect\key"}
            Assert.False(PersonalOfferedPathGuard.IsPathAllowed(allDrives, secret, r.SecretRoots, Function(s) ""))
        Next

        ' Symlink pointing into a secret store rejected by both AddFolder and IsPathAllowed.
        r.LinkMap("D:\LinkToKeys") = "C:\Users\Alice\AppData\Local\FastMediaSorterCompanion"
        Dim addRes As PersonalOfferedEditResult = r.Manager.AddFolder("D:\LinkToKeys")
        Assert.False(addRes.Ok)
        Assert.Equal(PersonalOfferedPathRefusal.SecretStore, addRes.Refusal)

        Assert.False(r.Manager.AddFolder("C:\Users\Alice\AppData\Local\FastMediaSorterCompanion").Ok)
        Assert.False(r.Manager.AddFolder("C:\Users\Alice\AppData\Local\SZA\FastMediaSorter").Ok)
        Assert.False(r.Manager.AddFolder("C:\ProgramData\FastMediaSorterCompanion").Ok)
        Assert.False(r.Manager.AddFolder("D:\Photos\..\Other").Ok)
    End Sub

    <Fact>
    Public Sub WorkerRequest_blockedPaths_omitted_when_null_and_emitted_when_present()
        Dim strictReq As New WorkerRequest With {
            .type = "SetSharedFolders",
            .folders = New List(Of ShareFolder) From {New ShareFolder With {.name = "Photos", .hostPath = "D:\Photos"}}}
        Dim strictJson As String = Encoding.UTF8.GetString(WorkerIpc.SerializeRequest(strictReq))
        Assert.DoesNotContain("blockedPaths", strictJson)

        Dim personalReq As New WorkerRequest With {
            .type = "SetSharedFolders",
            .folders = New List(Of ShareFolder) From {New ShareFolder With {.name = "C", .hostPath = "C:\"}},
            .blockedPaths = New List(Of String) From {"C:\ProgramData\FastMediaSorterCompanion"}}
        Dim personalJson As String = Encoding.UTF8.GetString(WorkerIpc.SerializeRequest(personalReq))
        Assert.Contains("""blockedPaths"":[""C:\\ProgramData\\FastMediaSorterCompanion""]", personalJson)
    End Sub

    ' --- 8. ExchangePublisher personal-mode auto-publish option ---------------------------------------------

    <Fact>
    Public Async Function ExchangePublisher_personal_mode_auto_publishes_without_setting_strict_flag() As Task
        Using acc As New ExchangeStubAccount()
            Using kit As New ExchangePublisherTests.Kit()
                kit.Status = ExchangePublisherTests.Kit.StatusOf("C")
                Assert.False(kit.Settings.PublishShares())
                Dim personalOpts As New ExchangePublisherOptions With {
                    .Settings = kit.Settings,
                    .Store = kit.Store,
                    .GetStatus = Function() Task.FromResult(kit.Status),
                    .LanOnly = Function() False,
                    .LanFallback = Function() "10.0.0.2",
                    .HasPin = Function(p) False,
                    .LabelFor = Function(p) "",
                    .Log = Sub(line)
                           End Sub,
                    .DebounceMs = 40,
                    .PollMs = 60,
                    .StatusTimeoutMs = 2000,
                    .PublishTimeoutMs = 4000,
                    .IsPersonalCircleActive = Function() True}
                Using pub As New ExchangePublisher(personalOpts)
                    kit.Rig.Ports.Producer = pub
                    Using agent As ExchangeDeviceAgent = Await ExchangePublisherTests.EnrollOnlineAsync(kit, acc)
                        Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() acc.PublishedNow().Count = 1))
                        Assert.False(kit.Settings.PublishShares())
                        Dim publishedJson As String = ExchangePublisherTests.Latest(acc, "C")
                        Assert.NotNull(publishedJson)
                        Assert.Contains("""sealedAccess"":", publishedJson)
                        Assert.DoesNotContain("""access"":", publishedJson)
                    End Using
                End Using
            End Using
        End Using
    End Function

    ' --- 9. UI model & WINDOW.md 0.29 section 4b AutomationIds ----------------------------------------------

    <Fact>
    Public Sub OfferedFoldersPage_exposes_all_window_029_ids_without_save_ok_apply_refresh()
        Dim r As New Rig()
        r.PreLink.Add("D:\PreLink")
        Dim ctx As New ManagerPageContext With {.IsFixture = True, .OfferedFolders = r.Manager}

        Assert.True(ManagerUiCatalog.HasWindow(ExternalControlElementIds.OfferedScreen))
        Dim spec As WindowSpec = OfferedFoldersPage.Window(ctx)
        Assert.Equal("offered-screen", spec.Id)
        Assert.False(spec.Searchable)
        Assert.Equal("share-main", spec.HelpSurface)

        Dim page As SettingsPage = OfferedFoldersPage.Build(ctx)
        ' No Save / OK / Apply / Refresh commands.
        Dim allCmdIds As String() = page.Commands.Select(Function(c) c.Id).
            Concat(CommandsOf(page, ExternalControlElementIds.OfferedList).Select(Function(c) c.Id)).ToArray()
        For Each forbidden As String In {"save", "ok", "apply", "refresh"}
            Assert.DoesNotContain(forbidden, allCmdIds, StringComparer.OrdinalIgnoreCase)
        Next

        ' List group command ids.
        Dim cmdIds As String() = CommandsOf(page, ExternalControlElementIds.OfferedList).Select(Function(c) c.Id).ToArray()
        Assert.Contains("offered-add-drive", cmdIds)
        Assert.Contains("offered-add-folder", cmdIds)
        Assert.Contains("offered-add-all-drives", cmdIds)
        Assert.Contains("offered-show-all-drives", cmdIds)

        ' Entry row ids.
        Dim rows As SettingBase() = RowsOf(page, ExternalControlElementIds.OfferedList)
        Assert.Single(rows)
        Dim entryRow As ActionSetting = Assert.IsType(Of ActionSetting)(rows(0))
        Assert.Equal("offered-entry.1", entryRow.Id)
        Assert.Equal({"offered-entry.1.read-only", "offered-entry.1.rename", "offered-entry.1.remove"},
                     entryRow.Commands.Select(Function(c) c.Id).ToArray())

        ' New drive offer group id exists.
        Dim offerGroup As SettingGroup = page.Groups.FirstOrDefault(Function(g) g.Id = "offered-new-drive-offer")
        Assert.NotNull(offerGroup)
        Assert.False(offerGroup.VisibleWhen.Invoke())

        r.Manager.RefreshDrives()
        r.Drives.Add(New PersonalOfferedDrive("G:\", "NewDisk", DriveType.Removable))
        r.Manager.RefreshDrives()
        Assert.True(offerGroup.VisibleWhen.Invoke())
        Assert.Single(offerGroup.DynamicRows.Invoke())
    End Sub

End Class
