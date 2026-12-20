Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports Microsoft.VisualBasic
Imports Xunit

''' <summary>
''' FMSWIN-0961: the library's host seam names the resource registry hive apart from the host's own settings hive.
''' A host that reads another program's registry (CyrFlip reading FMS_Win's) keeps its engine switches in its own hive,
''' never repairs or rewrites the other program's list, and writes there only the pin-changed mark of a run. Every hive
''' here is a scratch VB settings application, deleted afterwards; the process-wide host is put back.
''' </summary>
<Collection(ScheduledCollection.Name)>
Public Class ScheduledResourceHiveSeamTests

    Private Const ResourceSection As String = "FastMediaSorter"
    Private Const SettingsSection As String = "Settings"

    ''' <summary>A host whose two pairs are set by the test, like a second program that shares FMS_Win's registry.</summary>
    Private NotInheritable Class SeamHost
        Inherits DefaultScheduledKitHost

        Private ReadOnly settingsApp As String
        Private ReadOnly resourceApp As String

        Friend Sub New(settingsApp As String, resourceApp As String)
            Me.settingsApp = settingsApp
            Me.resourceApp = resourceApp
        End Sub

        Public Overrides ReadOnly Property SettingsApplication As String
            Get
                Return settingsApp
            End Get
        End Property

        Public Overrides ReadOnly Property SettingsSection As String
            Get
                Return ScheduledResourceHiveSeamTests.SettingsSection
            End Get
        End Property

        Public Overrides ReadOnly Property ResourceRegistryApplication As String
            Get
                Return If(resourceApp, MyBase.ResourceRegistryApplication)
            End Get
        End Property

        Public Overrides ReadOnly Property ResourceRegistrySection As String
            Get
                Return If(resourceApp Is Nothing, MyBase.ResourceRegistrySection, ResourceSection)
            End Get
        End Property
    End Class

    ''' <summary>Two scratch applications and the seam host installed over them; disposing restores everything.</summary>
    Private NotInheritable Class SeamScope
        Implements IDisposable

        Friend ReadOnly SettingsApp As String = "FmsSeamSettings_" & Guid.NewGuid().ToString("N")
        Friend ReadOnly ResourceApp As String = "FmsSeamResources_" & Guid.NewGuid().ToString("N")
        Private ReadOnly previous As IScheduledKitHost = ScheduledKitHost.Current

        ''' <param name="sharesRegistry">True: the host reads the other application's registry; False: it owns its own.</param>
        Friend Sub New(sharesRegistry As Boolean)
            ScheduledKitHost.Install(New SeamHost(SettingsApp, If(sharesRegistry, ResourceApp, Nothing)))
        End Sub

        Friend Function ResourceValues() As Dictionary(Of String, String)
            Dim result As New Dictionary(Of String, String)(StringComparer.Ordinal)
            Dim all As String(,) = Interaction.GetAllSettings(ResourceApp, ResourceSection)
            If all IsNot Nothing Then
                For i As Integer = 0 To all.GetLength(0) - 1
                    result(all(i, 0)) = all(i, 1)
                Next
            End If
            Return result
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            ScheduledKitHost.Install(previous)
            Try : Interaction.DeleteSetting(SettingsApp) : Catch : End Try
            Try : Interaction.DeleteSetting(ResourceApp) : Catch : End Try
        End Sub
    End Class

    Private Shared Function Share(id As String, root As String) As ResourceDescriptor
        Return New ResourceDescriptor With {.Id = id, .DisplayName = id, .Kind = ResourceKind.Smb, .RootPath = root}
    End Function

    <Fact>
    Public Sub The_default_host_reads_the_resource_registry_from_its_own_settings_hive()
        Dim plain As New DefaultScheduledKitHost()
        Assert.Equal(plain.SettingsApplication, plain.ResourceRegistryApplication)
        Assert.Equal(plain.SettingsSection, plain.ResourceRegistrySection)
        Dim own As New SeamHost("FmsSeamOwn", Nothing)
        Assert.Equal("FmsSeamOwn", own.ResourceRegistryApplication)
        Assert.Equal(SettingsSection, own.ResourceRegistrySection)
    End Sub

    <Fact>
    Public Sub Engine_switches_stay_in_the_host_settings_hive_and_never_reach_the_shared_registry()
        Using scope As New SeamScope(sharesRegistry:=True)
            ScheduledSettings.FollowList(0)
            Assert.Equal("0", Interaction.GetSetting(scope.SettingsApp, SettingsSection, "Scheduled_FeatureEnabled", ""))
            Assert.Equal("", Interaction.GetSetting(scope.ResourceApp, ResourceSection, "Scheduled_FeatureEnabled", ""))
            Assert.Empty(scope.ResourceValues())
        End Using
    End Sub

    <Fact>
    Public Sub A_shared_registry_is_read_and_repaired_in_memory_only()
        Using scope As New SeamScope(sharesRegistry:=True)
            Dim stored As String = ResourceRegistry.Serialize({Share("a", "\\nas\media"), Share("b", "\\nas\media"), Share("c", "\\nas\other")})
            Interaction.SaveSetting(scope.ResourceApp, ResourceSection, ResourceRegistry.Value_Name, stored)
            Dim before As Dictionary(Of String, String) = scope.ResourceValues()

            Dim loaded As List(Of ResourceDescriptor) = ResourceRegistry.Load()

            Assert.Equal(2, loaded.Count)   ' the proven duplicate is merged for this program's view
            Assert.Equal(before, scope.ResourceValues())   ' and the owner's list, its backups and premerge copy are untouched
            Assert.False(scope.ResourceValues().ContainsKey(ResourceRegistry.PreMerge_Value_Name))
        End Using
    End Sub

    <Fact>
    Public Sub Writes_into_a_shared_registry_are_refused_but_reads_of_its_credentials_work()
        Using scope As New SeamScope(sharesRegistry:=True)
            Interaction.SaveSetting(scope.ResourceApp, "ResourceSecrets", "pw-a", "blob")
            Dim secrets As New RegistryResourceSecretStore()
            Assert.Equal("blob", secrets.GetBlob("pw-a"))
            Assert.Contains("pw-a", secrets.AllHandles())
            Assert.Throws(Of InvalidOperationException)(Sub() ResourceRegistry.HiveWrite(ResourceRegistry.Value_Name, "[]"))
            Assert.Throws(Of InvalidOperationException)(Sub() secrets.PutBlob("pw-b", "other"))
            Assert.Throws(Of InvalidOperationException)(Sub() secrets.DeleteBlob("pw-a"))
            Assert.Equal("blob", Interaction.GetSetting(scope.ResourceApp, "ResourceSecrets", "pw-a", ""))
            Assert.Equal("", Interaction.GetSetting(scope.ResourceApp, ResourceSection, ResourceRegistry.Value_Name, ""))
        End Using
    End Sub

    <Fact>
    Public Sub The_pin_changed_mark_reaches_a_shared_registry_and_nothing_else_does()
        Using scope As New SeamScope(sharesRegistry:=True)
            Dim phone As New ResourceDescriptor With {.Id = "phone", .DisplayName = "Phone", .Kind = ResourceKind.Sftp,
                .Host = "phone.invalid", .Port = 22, .UserName = "fms", .RootPath = "/data", .PinRequired = True,
                .PinSecretHandle = "pin:phone"}
            Interaction.SaveSetting(scope.ResourceApp, ResourceSection, ResourceRegistry.Value_Name, ResourceRegistry.Serialize({phone}))

            ResourceCommit.MarkPinChanged(New ResourceDescriptor With {.Id = "phone"},
                                          AddressOf ResourceRegistry.HiveRead, AddressOf ScheduledResourceRegistry.PinMarkWrite)

            Dim after As ResourceDescriptor = ResourceRegistry.Load().Single()
            Assert.True(after.PinChanged)
            Assert.Throws(Of InvalidOperationException)(Sub() ScheduledResourceRegistry.PinMarkWrite("Scheduled_FeatureEnabled", "1"))
            Assert.Equal("", Interaction.GetSetting(scope.ResourceApp, ResourceSection, "Scheduled_FeatureEnabled", ""))
        End Using
    End Sub

    <Fact>
    Public Sub A_host_that_owns_its_registry_still_writes_it()
        Using scope As New SeamScope(sharesRegistry:=False)
            ResourceRegistry.Save({Share("a", "\\nas\media")})
            Assert.Single(ResourceRegistry.Load())
            Assert.NotEqual("", Interaction.GetSetting(scope.SettingsApp, SettingsSection, ResourceRegistry.Value_Name, ""))
            Dim secrets As New RegistryResourceSecretStore()
            secrets.PutBlob("pw-a", "blob")
            Assert.Equal("blob", Interaction.GetSetting(scope.SettingsApp, "ResourceSecrets", "pw-a", ""))
        End Using
    End Sub

End Class
