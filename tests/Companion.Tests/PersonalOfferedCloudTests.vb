Option Strict On
Option Explicit On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Sza.UiKit.Model
Imports Xunit

''' <summary>FMSWIN-1461: a cloud drive is listed and marked, and no other device reaches it before the person agreed
''' (REMOTE-CONTROL 0.36 rule 33).</summary>
Public Class PersonalOfferedCloudTests

    Private Const CloudKey As String = "google-drive|19831116|Google Drive"

    Private NotInheritable Class MemoryPort
        Implements IExchangeSettingsPort

        Private ReadOnly _values As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)

        Public Function GetValue(name As String) As String Implements IExchangeSettingsPort.GetValue
            Dim value As String = Nothing
            Return If(_values.TryGetValue(name, value), value, "")
        End Function

        Public Sub SetValue(name As String, value As String) Implements IExchangeSettingsPort.SetValue
            _values(name) = value
        End Sub

        Public Sub DeleteValue(name As String) Implements IExchangeSettingsPort.DeleteValue
            _values.Remove(name)
        End Sub
    End Class

    Private NotInheritable Class Rig
        Public ReadOnly Drives As New List(Of PersonalOfferedDrive) From {
            New PersonalOfferedDrive("C:\", "System", DriveType.Fixed),
            New PersonalOfferedDrive("H:\", "Google Drive", DriveType.Fixed, CloudKey)}
        Public Served As New List(Of ShareFolder)()
        Public Pushed As List(Of ShareFolder)
        Public Blocked As IReadOnlyList(Of String)
        Public ReadOnly Manager As PersonalOfferedManager

        Public Sub New()
            Manager = New PersonalOfferedManager(
                New PersonalOfferedStore(New MemoryPort()),
                Function() Drives.ToArray(),
                Function() Array.Empty(Of String)(),
                Function(path) New ShareRootParams(),
                Function(path, value) True,
                Function(folders, blockedPaths)
                    Pushed = folders
                    Blocked = blockedPaths
                    Served = New List(Of ShareFolder)(folders)
                    Return Task.CompletedTask
                End Function,
                Function() True,
                PersonalOfferedPathGuard.ProtectedSecretStoreRoots("C:\Users\Alice\AppData\Local", "C:\ProgramData", "C:\Users\Alice\AppData\Roaming"),
                Function(segment) "",
                readServedFolders:=Function() Task.FromResult(Served))
        End Sub

        Public Function PushedRoots() As String()
            Return Pushed.Select(Function(f) f.hostPath).ToArray()
        End Function

        Public Function CloudIsBlocked() As Boolean
            Return Blocked.Contains("H:\")
        End Function
    End Class

    <Theory>
    <InlineData("Google Drive", "FAT32", &H19831116UI, "\Device\Volume{042dcf0d-1a8c-3c45-87b7-1a3469d2a54b}", True)>
    <InlineData("Renamed", "FAT32", &H19831116UI, "\Device\Volume{042dcf0d-1a8c-3c45-87b7-1a3469d2a54b}", True)>
    <InlineData("pCloud Drive", "NTFS", 1UI, "\Device\Volume{1}", True)>
    <InlineData("disk", "FUSE-rclone", 1UI, "", True)>
    <InlineData("Google Drive", "FAT32", 1UI, "\Device\HarddiskVolume7", False)>
    <InlineData("Data", "NTFS", 1UI, "\Device\HarddiskVolume1", False)>
    <InlineData("Secret", "NTFS", 1UI, "\Device\VeraCryptVolumeX", False)>
    Public Sub Classify_recognises_cloud_volumes_only(label As String, fs As String, serial As UInteger, target As String, cloud As Boolean)
        Assert.Equal(cloud, CloudDriveDetector.Classify(label, fs, serial, target).Length > 0)
    End Sub

    <Fact>
    Public Async Function Cloud_drive_is_listed_but_not_pushed_until_allowed() As Task
        Dim r As New Rig()
        Assert.True(Await r.Manager.ApplyEffectiveListAsync())

        Assert.Equal(2, r.Manager.ResolveEntries().Count)
        Assert.Equal({"C:\"}, r.PushedRoots())
        Assert.True(r.CloudIsBlocked())
        Assert.False(r.Manager.IsTargetPathAllowed("H:\file.txt"))

        Assert.True((Await r.Manager.AllowCloudAsync("H:\")).Ok)
        Assert.Equal({"C:\", "H:\"}, r.PushedRoots())
        Assert.False(r.CloudIsBlocked())
        Assert.True(r.Manager.IsTargetPathAllowed("H:\file.txt"))

        ' The agreement is per volume: it survives a reset of the list and a new drive letter.
        Assert.True((Await r.Manager.ShowAllDrivesAgainAsync()).Ok)
        r.Drives(1) = New PersonalOfferedDrive("K:\", "Google Drive", DriveType.Fixed, CloudKey)
        Assert.False(r.Manager.IsCloudClosed("K:\"))
    End Function

    <Fact>
    Public Async Function Edits_and_add_all_keep_an_unanswered_cloud_drive_closed() As Task
        Dim r As New Rig()
        Assert.True((Await r.Manager.SetReadOnlyAsync("C:\", True)).Ok)
        Assert.True((Await r.Manager.AddAllDrivesAsync()).Ok)
        r.Manager.TakeServedList(r.Served) ' the worker's list never holds the closed drive
        Assert.Equal(2, r.Manager.ResolveEntries().Count)
        Assert.Equal({"C:\"}, r.PushedRoots())
        Assert.True(r.CloudIsBlocked())
    End Function

    <Fact>
    Public Async Function Adding_the_cloud_drive_on_purpose_is_the_agreement() As Task
        Dim r As New Rig()
        Assert.True((Await r.Manager.RemoveAsync("H:\")).Ok)
        Assert.True((Await r.Manager.AddDriveAsync("H:\")).Ok)
        Assert.Contains("H:\", r.PushedRoots())
    End Function

    <Fact>
    Public Async Function A_cloud_drive_shared_before_linking_stays_as_it_was() As Task
        Dim r As New Rig()
        r.Served.Add(New ShareFolder With {.name = "H", .hostPath = "H:\"})
        Assert.True(Await r.Manager.ApplyEffectiveListAsync())
        Assert.Equal({"H:\"}, r.PushedRoots())
    End Function

    <Fact>
    Public Async Function A_cloud_drive_mounted_late_is_blocked_on_an_edited_list_too() As Task
        Dim r As New Rig()
        Assert.True((Await r.Manager.SetReadOnlyAsync("C:\", True)).Ok) ' Edited, H:\ listed
        Dim cloud As PersonalOfferedDrive = r.Drives(1)
        r.Drives.RemoveAt(1)
        Await r.Manager.ApplyEffectiveListAsync()

        r.Drives.Add(cloud)
        Assert.True(Await r.Manager.RefreshDrivesAsync())
        Assert.Equal({"C:\"}, r.PushedRoots())
        Assert.True(r.CloudIsBlocked())
    End Function

    <Fact>
    Public Async Function Screen_marks_the_drive_and_drops_the_question_after_the_answer() As Task
        Dim r As New Rig()
        Dim ctx As New ManagerPageContext With {.IsFixture = True, .OfferedFolders = r.Manager}
        Dim list As SettingGroup = OfferedFoldersPage.Build(ctx).Groups.Single(Function(g) g.Id = ExternalControlElementIds.OfferedList)

        Assert.Equal({"offered-entry.1", "offered-entry.2", "offered-entry.2.cloud", "offered-entry.2.cloud-note"},
                     list.DynamicRows.Invoke().Select(Function(s) s.Id).ToArray())
        Assert.True((Await r.Manager.AllowCloudAsync("H:\")).Ok)
        Assert.Equal({"offered-entry.1", "offered-entry.2", "offered-entry.2.cloud"},
                     list.DynamicRows.Invoke().Select(Function(s) s.Id).ToArray())
    End Function

End Class
