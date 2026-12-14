#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Linq
Imports Xunit

''' <summary>
''' Unit tests for Windows Explorer context menu planning, registry key cleanup,
''' incoming path validation, preference defaults, reset classification, and log allow-listing (FMSWIN-0518).
''' </summary>
Public NotInheritable Class ExplorerContextMenuTests

    Private Const ViewerExe As String = "C:\Program Files\FastMediaSorter\FastMediaSorter_LITE.exe"
    Private Const CompanionExe As String = "C:\Program Files\FastMediaSorter\FastMediaSorterCompanion.exe"

    Private NotInheritable Class InMemoryExplorerRegistryStore
        Implements IExplorerRegistryStore

        Private ReadOnly _values As New Dictionary(Of String, Dictionary(Of String, String))(StringComparer.OrdinalIgnoreCase)

        Public Function ReadString(subKeyPath As String, valueName As String) As String Implements IExplorerRegistryStore.ReadString
            Dim keyMap As Dictionary(Of String, String) = Nothing
            If Not _values.TryGetValue(NormalizeKey(subKeyPath), keyMap) Then Return String.Empty
            Dim v As String = Nothing
            Return If(keyMap.TryGetValue(If(valueName, String.Empty), v), v, String.Empty)
        End Function

        Public Sub WriteString(subKeyPath As String, valueName As String, value As String) Implements IExplorerRegistryStore.WriteString
            Dim norm As String = NormalizeKey(subKeyPath)
            Dim keyMap As Dictionary(Of String, String) = Nothing
            If Not _values.TryGetValue(norm, keyMap) Then
                keyMap = New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
                _values(norm) = keyMap
            End If
            keyMap(If(valueName, String.Empty)) = If(value, String.Empty)
        End Sub

        Public Sub DeleteSubKeyTree(subKeyPath As String) Implements IExplorerRegistryStore.DeleteSubKeyTree
            Dim norm As String = NormalizeKey(subKeyPath)
            Dim prefix As String = norm & "\"
            Dim toRemove As List(Of String) = _values.Keys.
                Where(Function(k) String.Equals(k, norm, StringComparison.OrdinalIgnoreCase) OrElse
                                  k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).
                ToList()
            For Each k As String In toRemove
                _values.Remove(k)
            Next
        End Sub

        Public Function GetSubKeyNames(subKeyPath As String) As String() Implements IExplorerRegistryStore.GetSubKeyNames
            Dim norm As String = NormalizeKey(subKeyPath)
            Dim prefix As String = norm & "\"
            Dim children As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            For Each k As String In _values.Keys
                If Not k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) Then Continue For
                Dim rest As String = k.Substring(prefix.Length)
                Dim slash As Integer = rest.IndexOf("\"c)
                Dim child As String = If(slash >= 0, rest.Substring(0, slash), rest)
                If child.Length > 0 Then children.Add(child)
            Next
            Return children.OrderBy(Function(s) s, StringComparer.OrdinalIgnoreCase).ToArray()
        End Function

        Public Function HasKey(subKeyPath As String) As Boolean
            Dim norm As String = NormalizeKey(subKeyPath)
            Dim prefix As String = norm & "\"
            Return _values.Keys.Any(Function(k) String.Equals(k, norm, StringComparison.OrdinalIgnoreCase) OrElse
                                                k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        End Function

        Private Shared Function NormalizeKey(path As String) As String
            Return If(path, String.Empty).Trim().Trim("\"c)
        End Function
    End Class

    Private Shared Function FullOptions() As ExplorerMenuOptions
        Return New ExplorerMenuOptions With {
            .Enabled = True,
            .IsPackaged = False,
            .ShareManagerInstalled = True,
            .SharingInstalled = True,
            .SchedulingInstalled = True
        }
    End Function

    <Fact>
    Public Sub BuildPlan_ReturnsEmpty_WhenDisabledOrPackaged()
        Dim disabled As ExplorerMenuOptions = FullOptions()
        disabled.Enabled = False
        Dim disabledPlan As ExplorerMenuPlan = ExplorerContextMenuPlanner.BuildPlan(disabled, ViewerExe, CompanionExe, New ExplorerMenuCaptions())
        Assert.False(disabledPlan.HasEntries)
        Assert.Empty(disabledPlan.Targets)
        Assert.Empty(disabledPlan.Profiles)

        Dim packaged As ExplorerMenuOptions = FullOptions()
        packaged.IsPackaged = True
        Dim packagedPlan As ExplorerMenuPlan = ExplorerContextMenuPlanner.BuildPlan(packaged, ViewerExe, CompanionExe, New ExplorerMenuCaptions())
        Assert.False(packagedPlan.HasEntries)
        Assert.Empty(packagedPlan.Targets)
    End Sub

    <Fact>
    Public Sub BuildPlan_EscapesAmpersand_AndSetsSingleMultiSelectModel()
        Assert.Equal("Fast Media Sorter && Sharing", ExplorerContextMenuPlanner.EscapeMuiVerb(ProductNames.Compact))

        Dim plan As ExplorerMenuPlan = ExplorerContextMenuPlanner.BuildPlan(FullOptions(), ViewerExe, CompanionExe, New ExplorerMenuCaptions())
        Assert.True(plan.HasEntries)
        Assert.All(plan.Targets, Sub(t) Assert.Equal("Fast Media Sorter && Sharing", t.SubMenuCaption))
        Assert.All(plan.Profiles.SelectMany(Function(p) p.Verbs), Sub(v) Assert.Equal("Single", v.MultiSelectModel))
    End Sub

    <Fact>
    Public Sub BuildPlan_GatesOptionalComponentVerbs_AndPreservesDirectoryTargets()
        Dim noComponents As ExplorerMenuOptions = FullOptions()
        noComponents.ShareManagerInstalled = False
        noComponents.SharingInstalled = False
        noComponents.SchedulingInstalled = False

        Dim gatedPlan As ExplorerMenuPlan = ExplorerContextMenuPlanner.BuildPlan(noComponents, ViewerExe, CompanionExe, New ExplorerMenuCaptions())
        Dim folderProfile As ExplorerMenuProfile = gatedPlan.Profiles.First(Function(p) p.ProfileId = "folder")
        Assert.Equal(New String() {"01_open"}, folderProfile.Verbs.Select(Function(v) v.KeyName).ToArray())

        Dim scheduleOnly As ExplorerMenuOptions = FullOptions()
        scheduleOnly.SharingInstalled = False
        Dim schedPlan As ExplorerMenuPlan = ExplorerContextMenuPlanner.BuildPlan(scheduleOnly, ViewerExe, CompanionExe, New ExplorerMenuCaptions())
        Dim schedFolder As ExplorerMenuProfile = schedPlan.Profiles.First(Function(p) p.ProfileId = "folder")
        Assert.Equal(New String() {"01_open", "03_schedule_backup", "04_schedule_op"}, schedFolder.Verbs.Select(Function(v) v.KeyName).ToArray())

        Dim fullPlan As ExplorerMenuPlan = ExplorerContextMenuPlanner.BuildPlan(FullOptions(), ViewerExe, CompanionExe, New ExplorerMenuCaptions())
        Dim fullFolder As ExplorerMenuProfile = fullPlan.Profiles.First(Function(p) p.ProfileId = "folder")
        Dim fullBg As ExplorerMenuProfile = fullPlan.Profiles.First(Function(p) p.ProfileId = "folder_bg")
        Assert.Equal(New String() {"01_open", "03_schedule_backup", "04_schedule_op", "05_share", "06_broadcast"},
                     fullFolder.Verbs.Select(Function(v) v.KeyName).ToArray())
        Assert.All(fullFolder.Verbs, Sub(v) Assert.Contains("%1", v.Command))
        Assert.All(fullBg.Verbs, Sub(v) Assert.Contains("%V", v.Command))
    End Sub

    <Fact>
    Public Sub BuildPlan_ProtectsSecureContainers_AndRespectsPerCategoryToggles()
        Dim opts As ExplorerMenuOptions = FullOptions()
        opts.OpenImages = False
        opts.Broadcast = False

        Dim plan As ExplorerMenuPlan = ExplorerContextMenuPlanner.BuildPlan(opts, ViewerExe, CompanionExe, New ExplorerMenuCaptions())

        Assert.DoesNotContain(plan.Targets, Function(t) t.TargetClassPath = "SystemFileAssociations\.jpg")
        Dim fdSecBinding As ExplorerMenuTargetBinding = plan.Targets.First(Function(t) t.TargetClassPath = "SystemFileAssociations\.fd-sec")
        Dim fdSecProfile As ExplorerMenuProfile = plan.Profiles.First(Function(p) p.ProfileId = fdSecBinding.ProfileId)
        Assert.Equal(New String() {"01_open"}, fdSecProfile.Verbs.Select(Function(v) v.KeyName).ToArray())

        Dim pdfBinding As ExplorerMenuTargetBinding = plan.Targets.First(Function(t) t.TargetClassPath = "SystemFileAssociations\.pdf")
        Dim pdfProfile As ExplorerMenuProfile = plan.Profiles.First(Function(p) p.ProfileId = pdfBinding.ProfileId)
        Assert.Equal(New String() {"01_open", "02_convert"}, pdfProfile.Verbs.Select(Function(v) v.KeyName).ToArray())
    End Sub

    <Fact>
    Public Sub BuildPlan_RefreshesCaptions_WhenLanguageChanges()
        Dim enCaptions As New ExplorerMenuCaptions With {.OpenInViewer = "Open in viewer", .ShareFolder = "Share folder.."}
        Dim deCaptions As New ExplorerMenuCaptions With {.OpenInViewer = "Im Betrachter öffnen", .ShareFolder = "Ordner freigeben.."}

        Dim enPlan As ExplorerMenuPlan = ExplorerContextMenuPlanner.BuildPlan(FullOptions(), ViewerExe, CompanionExe, enCaptions)
        Dim dePlan As ExplorerMenuPlan = ExplorerContextMenuPlanner.BuildPlan(FullOptions(), ViewerExe, CompanionExe, deCaptions)

        Dim enFolder As ExplorerMenuProfile = enPlan.Profiles.First(Function(p) p.ProfileId = "folder")
        Dim deFolder As ExplorerMenuProfile = dePlan.Profiles.First(Function(p) p.ProfileId = "folder")

        Assert.Equal("Open in viewer", enFolder.Verbs.First(Function(v) v.KeyName = "01_open").Caption)
        Assert.Equal("Im Betrachter öffnen", deFolder.Verbs.First(Function(v) v.KeyName = "01_open").Caption)
        Assert.Equal("Ordner freigeben..", deFolder.Verbs.First(Function(v) v.KeyName = "05_share").Caption)
    End Sub

    <Fact>
    Public Sub RegistryApplyAndRemove_WritesSubmenuWithoutSubCommands_AndPreservesThirdPartyKeys()
        Dim store As New InMemoryExplorerRegistryStore()
        store.WriteString("Directory\shell\OtherApp", String.Empty, "Other App")
        store.WriteString("Directory\shell\OtherApp\command", String.Empty, """C:\Other\app.exe"" ""%1""")
        store.WriteString("SystemFileAssociations\.jpg\shell\OtherViewer\command", String.Empty, """C:\Other\img.exe"" ""%1""")
        store.WriteString("SystemFileAssociations\.custom\shell\" & ExplorerContextMenuCatalog.RootKeyName & "\command", String.Empty, "stale")
        store.WriteString("SystemFileAssociations\.custom\shell\OtherCustom\command", String.Empty, "keep-me")
        store.WriteString(ExplorerContextMenuCatalog.RootKeyName, ExplorerContextMenuCatalog.RegisteredExtensionsValueName, ".custom;.jpg")

        Dim notified As Integer = 0
        Dim plan As ExplorerMenuPlan = ExplorerContextMenuPlanner.BuildPlan(FullOptions(), ViewerExe, CompanionExe, New ExplorerMenuCaptions())
        Assert.True(ExplorerContextMenuRegistry.Apply(store, plan, Sub() notified += 1))
        Assert.Equal(1, notified)

        Assert.False(store.HasKey("SystemFileAssociations\.custom\shell\" & ExplorerContextMenuCatalog.RootKeyName))
        Assert.Equal("keep-me", store.ReadString("SystemFileAssociations\.custom\shell\OtherCustom\command", String.Empty))
        Assert.Equal("Fast Media Sorter && Sharing", store.ReadString("Directory\shell\" & ExplorerContextMenuCatalog.RootKeyName, "MUIVerb"))
        Assert.Equal(ExplorerContextMenuCatalog.RootKeyName & "\Profiles\folder",
                     store.ReadString("Directory\shell\" & ExplorerContextMenuCatalog.RootKeyName, "ExtendedSubCommandsKey"))
        Assert.Equal(String.Empty, store.ReadString("Directory\shell\" & ExplorerContextMenuCatalog.RootKeyName, "SubCommands"))
        Assert.Contains(".jpg", store.ReadString(ExplorerContextMenuCatalog.RootKeyName, ExplorerContextMenuCatalog.RegisteredExtensionsValueName))

        Assert.True(ExplorerContextMenuRegistry.Remove(store, Sub() notified += 1))
        Assert.Equal(2, notified)
        Assert.False(store.HasKey(ExplorerContextMenuCatalog.RootKeyName))
        Assert.False(store.HasKey("Directory\shell\" & ExplorerContextMenuCatalog.RootKeyName))
        Assert.False(store.HasKey("Directory\Background\shell\" & ExplorerContextMenuCatalog.RootKeyName))
        Assert.False(store.HasKey("SystemFileAssociations\.jpg\shell\" & ExplorerContextMenuCatalog.RootKeyName))
        Assert.Equal("Other App", store.ReadString("Directory\shell\OtherApp", String.Empty))
        Assert.Equal("""C:\Other\img.exe"" ""%1""", store.ReadString("SystemFileAssociations\.jpg\shell\OtherViewer\command", String.Empty))
    End Sub

    <Fact>
    Public Sub LaunchArguments_NormalizesPaths_RepairsDriveRootQuote_AndRefusesUnsafeInputs()
        Assert.Equal("C:\", ExplorerLaunchArguments.NormalizeExplorerPath("C:"""))
        Assert.Equal("C:\Photos\Summer", ExplorerLaunchArguments.NormalizeExplorerPath("  ""C:\Photos\Summer\""  "))
        Assert.Equal("\\server\share\docs", ExplorerLaunchArguments.NormalizeExplorerPath("\\server\share\docs\"))

        For Each badPath As String In {"", "   ", "relative\path", "C:\Photos\..\secret", "\\?\C:\Photos", "\\.\C:\Photos", "C:\Photos\*.jpg", "\\server", "C:\bad" & ControlChars.NullChar & "file.jpg"}
            Assert.Equal(String.Empty, ExplorerLaunchArguments.NormalizeExplorerPath(badPath))
        Next

        Dim docPath As String = String.Empty
        Assert.True(ExplorerLaunchArguments.TryParseConvertDocument(ExplorerLaunchArguments.ConvertDocumentCommandPrefix & "C:\Docs\book.pdf", docPath))
        Assert.Equal("C:\Docs\book.pdf", docPath)

        Assert.False(ExplorerLaunchArguments.TryParseConvertDocument("C:\Docs\book.pdf", docPath))
        Assert.False(ExplorerLaunchArguments.TryParseConvertDocument(ExplorerLaunchArguments.ConvertDocumentCommandPrefix & "C:\Docs\secret.fd-sec", docPath))
        Assert.False(ExplorerLaunchArguments.TryParseConvertDocument(ExplorerLaunchArguments.ConvertDocumentCommandPrefix & "C:\Docs\bundle.zip", docPath))
        Assert.False(ExplorerLaunchArguments.TryParseConvertDocument(ExplorerLaunchArguments.ConvertDocumentCommandPrefix & "..\book.pdf", docPath))
    End Sub

    <Fact>
    Public Sub Preferences_Defaults_ResetScope_AndLogAllowList_AreAligned()
        Dim prefs As New ModernViewerPreferences()
        Assert.False(prefs.ExplorerMenuEnabled)
        Assert.True(prefs.ExplorerMenuOpenImages)
        Assert.True(prefs.ExplorerMenuOpenVideoAudio)
        Assert.True(prefs.ExplorerMenuOpenDocuments)
        Assert.True(prefs.ExplorerMenuOpenArchives)
        Assert.True(prefs.ExplorerMenuOpenFolder)
        Assert.True(prefs.ExplorerMenuConvertDocument)
        Assert.True(prefs.ExplorerMenuScheduleBackup)
        Assert.True(prefs.ExplorerMenuScheduleOperation)
        Assert.True(prefs.ExplorerMenuShareFolder)
        Assert.True(prefs.ExplorerMenuBroadcast)

        Assert.Equal(11, ModernViewerPreferences.ExplorerMenuPreferenceNames.Length)
        For Each key As String In ModernViewerPreferences.ExplorerMenuPreferenceNames
            Assert.True(ProfileResetScope.IsResetName(key), "Missing from ProfileResetScope: " & key)
            Assert.Contains(key, LogPackage.SafeSettingNames)
        Next
    End Sub

    <Fact>
    Public Sub ConvertibleFormats_MatchContractCatalog_AndLaunchArgumentsAcceptComicsAndAzw3()
        Assert.Equal(
            DocHtmlFormats.ConvertibleDocumentExtensions.OrderBy(Function(s) s, StringComparer.OrdinalIgnoreCase).ToArray(),
            ExplorerContextMenuCatalog.ConvertibleDocumentExtensions.OrderBy(Function(s) s, StringComparer.OrdinalIgnoreCase).ToArray())

        For Each dropped As String In {".doc", ".docx", ".odt"}
            Assert.DoesNotContain(dropped, ExplorerContextMenuCatalog.ConvertibleDocumentExtensions, StringComparer.OrdinalIgnoreCase)
            Dim parsed As String = String.Empty
            Assert.False(ExplorerLaunchArguments.TryParseConvertDocument(ExplorerLaunchArguments.ConvertDocumentCommandPrefix & "C:\Docs\sample" & dropped, parsed))
        Next

        For Each added As String In {".azw3", ".rtf", ".cbz", ".cbr", ".cb7", ".cbt"}
            Assert.Contains(added, ExplorerContextMenuCatalog.ConvertibleDocumentExtensions, StringComparer.OrdinalIgnoreCase)
            Dim parsed As String = String.Empty
            Assert.True(ExplorerLaunchArguments.TryParseConvertDocument(ExplorerLaunchArguments.ConvertDocumentCommandPrefix & "C:\Docs\sample" & added, parsed))
            Assert.Equal("C:\Docs\sample" & added, parsed)
        Next
    End Sub

End Class
#End If
