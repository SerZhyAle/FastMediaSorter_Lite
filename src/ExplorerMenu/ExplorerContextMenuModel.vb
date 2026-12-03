#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Collections.ObjectModel
Imports System.Linq

''' <summary>
''' Implemented file and folder operations offered in the Windows Explorer context menu (FMSWIN-0518).
''' </summary>
Public Enum ExplorerMenuOperation
    OpenImages = 0
    OpenVideoAudio = 1
    OpenDocuments = 2
    OpenArchives = 3
    OpenFolder = 4
    ConvertDocument = 5
    ScheduleBackup = 6
    ScheduleOperation = 7
    ShareFolder = 8
    Broadcast = 9
End Enum

''' <summary>
''' Current user preferences and installed-component availability for planning Explorer menu entries.
''' </summary>
Public NotInheritable Class ExplorerMenuOptions
    Public Property Enabled As Boolean = False
    Public Property IsPackaged As Boolean = False
    Public Property ShareManagerInstalled As Boolean = False
    Public Property SharingInstalled As Boolean = False
    Public Property SchedulingInstalled As Boolean = False

    Public Property OpenImages As Boolean = True
    Public Property OpenVideoAudio As Boolean = True
    Public Property OpenDocuments As Boolean = True
    Public Property OpenArchives As Boolean = True
    Public Property OpenFolder As Boolean = True
    Public Property ConvertDocument As Boolean = True
    Public Property ScheduleBackup As Boolean = True
    Public Property ScheduleOperation As Boolean = True
    Public Property ShareFolder As Boolean = True
    Public Property Broadcast As Boolean = True
End Class

''' <summary>
''' Localized captions used when building the Explorer cascading submenu and its verbs.
''' </summary>
Public NotInheritable Class ExplorerMenuCaptions
    Public Property SubMenuTitle As String = ProductNames.Compact
    Public Property OpenInViewer As String = "Open in viewer"
    Public Property ConvertDocument As String = "Convert or translate document.."
    Public Property ScheduleBackup As String = "Configure scheduled backup.."
    Public Property ScheduleOperation As String = "Schedule folder operation.."
    Public Property ShareFolder As String = "Share folder.."
    Public Property Broadcast As String = "Broadcast.."
End Class

''' <summary>
''' One verb entry inside a shared Explorer submenu profile.
''' </summary>
Public NotInheritable Class ExplorerMenuVerbEntry
    Public Sub New(keyName As String, caption As String, icon As String, command As String, Optional multiSelectModel As String = "Single")
        Me.KeyName = If(keyName, String.Empty)
        Me.Caption = If(caption, String.Empty)
        Me.Icon = If(icon, String.Empty)
        Me.Command = If(command, String.Empty)
        Me.MultiSelectModel = If(String.IsNullOrWhiteSpace(multiSelectModel), "Single", multiSelectModel)
    End Sub

    Public ReadOnly Property KeyName As String
    Public ReadOnly Property Caption As String
    Public ReadOnly Property Icon As String
    Public ReadOnly Property Command As String
    Public ReadOnly Property MultiSelectModel As String
End Class

''' <summary>
''' Reusable submenu verb list stored under HKCU\Software\Classes\FastMediaSorter.ExplorerMenu\Profiles\&lt;ProfileId&gt;.
''' </summary>
Public NotInheritable Class ExplorerMenuProfile
    Public Sub New(profileId As String, verbs As IReadOnlyList(Of ExplorerMenuVerbEntry))
        Me.ProfileId = If(profileId, String.Empty)
        Me.Verbs = If(verbs, Array.AsReadOnly(Array.Empty(Of ExplorerMenuVerbEntry)()))
    End Sub

    Public ReadOnly Property ProfileId As String
    Public ReadOnly Property Verbs As IReadOnlyList(Of ExplorerMenuVerbEntry)
End Class

''' <summary>
''' Target shell class (Directory, Directory\Background, or SystemFileAssociations\.ext) bound to a submenu profile.
''' </summary>
Public NotInheritable Class ExplorerMenuTargetBinding
    Public Sub New(targetClassPath As String, profileId As String, subMenuCaption As String, icon As String)
        Me.TargetClassPath = If(targetClassPath, String.Empty)
        Me.ProfileId = If(profileId, String.Empty)
        Me.SubMenuCaption = If(subMenuCaption, String.Empty)
        Me.Icon = If(icon, String.Empty)
    End Sub

    Public ReadOnly Property TargetClassPath As String
    Public ReadOnly Property ProfileId As String
    Public ReadOnly Property SubMenuCaption As String
    Public ReadOnly Property Icon As String
End Class

''' <summary>
''' Immutable Explorer context menu registration plan. Empty when disabled or packaged.
''' </summary>
Public NotInheritable Class ExplorerMenuPlan
    Public Shared ReadOnly Empty As New ExplorerMenuPlan(
        ExplorerContextMenuCatalog.RootKeyName,
        Array.AsReadOnly(Array.Empty(Of ExplorerMenuProfile)()),
        Array.AsReadOnly(Array.Empty(Of ExplorerMenuTargetBinding)()),
        Array.AsReadOnly(Array.Empty(Of String)()))

    Public Sub New(rootKeyName As String,
                   profiles As IReadOnlyList(Of ExplorerMenuProfile),
                   targets As IReadOnlyList(Of ExplorerMenuTargetBinding),
                   registeredExtensions As IReadOnlyList(Of String))
        Me.RootKeyName = If(String.IsNullOrWhiteSpace(rootKeyName), ExplorerContextMenuCatalog.RootKeyName, rootKeyName)
        Me.Profiles = If(profiles, Array.AsReadOnly(Array.Empty(Of ExplorerMenuProfile)()))
        Me.Targets = If(targets, Array.AsReadOnly(Array.Empty(Of ExplorerMenuTargetBinding)()))
        Me.RegisteredExtensions = If(registeredExtensions, Array.AsReadOnly(Array.Empty(Of String)()))
    End Sub

    Public ReadOnly Property RootKeyName As String
    Public ReadOnly Property Profiles As IReadOnlyList(Of ExplorerMenuProfile)
    Public ReadOnly Property Targets As IReadOnlyList(Of ExplorerMenuTargetBinding)
    Public ReadOnly Property RegisteredExtensions As IReadOnlyList(Of String)

    Public ReadOnly Property HasEntries As Boolean
        Get
            Return Targets.Count > 0
        End Get
    End Property
End Class

''' <summary>
''' Extension sets and registry constants for Windows Explorer context menu registration.
''' </summary>
Public Module ExplorerContextMenuCatalog

    Public Const RootKeyName As String = "FastMediaSorter.ExplorerMenu"
    Public Const RegisteredExtensionsValueName As String = "RegisteredExtensions"

    Public ReadOnly ImageExtensions As String() = {
        ".jpg", ".jpeg", ".gif", ".png", ".bmp", ".tif", ".tiff", ".ico",
        ".wmf", ".emf", ".exif", ".webp", ".avif", ".heic", ".heif", ".jxl"
    }

    Public ReadOnly VideoAudioExtensions As String() = {
        ".webm", ".ogg", ".3g2", ".mkv", ".3gp", ".mp4", ".m4v", ".m4a",
        ".mov", ".mp3", ".avi", ".wmv", ".asf", ".mpg", ".mpeg", ".flv",
        ".wav", ".wma"
    }

    Public ReadOnly DocumentExtensions As String() = {
        ".pdf", ".epub", ".fb2", ".mobi", ".txt", ".md", ".log", ".csv",
        ".json", ".xml", ".tsv", ".yaml", ".yml", ".toml", ".ini", ".conf",
        ".html", ".htm"
    }

    Public ReadOnly ArchiveExtensions As String() = {
        ".zip", ".cbz", ".7z", ".rar", ".cbr", ".fd-sec"
    }

    Public ReadOnly ConvertibleDocumentExtensions As String() = {
        ".pdf", ".epub", ".fb2", ".mobi", ".txt", ".md", ".html", ".htm",
        ".rtf", ".doc", ".docx", ".odt"
    }

    Public ReadOnly BroadcastFileExtensions As String() =
        ImageExtensions.Concat(VideoAudioExtensions).
        Distinct(StringComparer.OrdinalIgnoreCase).
        ToArray()

    Private ReadOnly _allManagedExtensions As IReadOnlyList(Of String) = Array.AsReadOnly(
        ImageExtensions.
        Concat(VideoAudioExtensions).
        Concat(DocumentExtensions).
        Concat(ArchiveExtensions).
        Concat(ConvertibleDocumentExtensions).
        Distinct(StringComparer.OrdinalIgnoreCase).
        OrderBy(Function(ext) ext, StringComparer.OrdinalIgnoreCase).
        ToArray())

    Public Function AllManagedExtensions() As IReadOnlyList(Of String)
        Return _allManagedExtensions
    End Function

End Module

''' <summary>
''' Pure planner that converts user toggles, component availability, executable paths, and localized
''' captions into an Explorer registration plan.
''' </summary>
Public Module ExplorerContextMenuPlanner

    Private ReadOnly ImageSet As New HashSet(Of String)(ExplorerContextMenuCatalog.ImageExtensions, StringComparer.OrdinalIgnoreCase)
    Private ReadOnly VideoAudioSet As New HashSet(Of String)(ExplorerContextMenuCatalog.VideoAudioExtensions, StringComparer.OrdinalIgnoreCase)
    Private ReadOnly DocumentSet As New HashSet(Of String)(ExplorerContextMenuCatalog.DocumentExtensions, StringComparer.OrdinalIgnoreCase)
    Private ReadOnly ArchiveSet As New HashSet(Of String)(ExplorerContextMenuCatalog.ArchiveExtensions, StringComparer.OrdinalIgnoreCase)
    Private ReadOnly ConvertibleSet As New HashSet(Of String)(ExplorerContextMenuCatalog.ConvertibleDocumentExtensions, StringComparer.OrdinalIgnoreCase)
    Private ReadOnly BroadcastSet As New HashSet(Of String)(ExplorerContextMenuCatalog.BroadcastFileExtensions, StringComparer.OrdinalIgnoreCase)

    ''' <summary>
    ''' Escapes single ampersands for Windows Explorer MUIVerb captions so &amp; renders literally instead of
    ''' acting as an access-key mnemonic.
    ''' </summary>
    Public Function EscapeMuiVerb(text As String) As String
        If String.IsNullOrEmpty(text) Then Return String.Empty
        Return text.Replace("&", "&&")
    End Function

    Public Function BuildPlan(options As ExplorerMenuOptions,
                              viewerExePath As String,
                              companionExePath As String,
                              captions As ExplorerMenuCaptions) As ExplorerMenuPlan
        If options Is Nothing OrElse options.IsPackaged OrElse Not options.Enabled Then
            Return ExplorerMenuPlan.Empty
        End If
        If String.IsNullOrWhiteSpace(viewerExePath) Then
            Return ExplorerMenuPlan.Empty
        End If

        Dim viewerExe As String = viewerExePath.Trim()
        Dim companionExe As String = If(companionExePath, String.Empty).Trim()
        Dim labels As ExplorerMenuCaptions = If(captions, New ExplorerMenuCaptions())

        Dim subMenuCaption As String = EscapeMuiVerb(If(String.IsNullOrWhiteSpace(labels.SubMenuTitle), ProductNames.Compact, labels.SubMenuTitle))
        Dim openCaption As String = EscapeMuiVerb(If(String.IsNullOrWhiteSpace(labels.OpenInViewer), "Open in viewer", labels.OpenInViewer))
        Dim convertCaption As String = EscapeMuiVerb(If(String.IsNullOrWhiteSpace(labels.ConvertDocument), "Convert or translate document..", labels.ConvertDocument))
        Dim backupCaption As String = EscapeMuiVerb(If(String.IsNullOrWhiteSpace(labels.ScheduleBackup), "Configure scheduled backup..", labels.ScheduleBackup))
        Dim scheduleCaption As String = EscapeMuiVerb(If(String.IsNullOrWhiteSpace(labels.ScheduleOperation), "Schedule folder operation..", labels.ScheduleOperation))
        Dim shareCaption As String = EscapeMuiVerb(If(String.IsNullOrWhiteSpace(labels.ShareFolder), "Share folder..", labels.ShareFolder))
        Dim broadcastCaption As String = EscapeMuiVerb(If(String.IsNullOrWhiteSpace(labels.Broadcast), "Broadcast..", labels.Broadcast))

        Dim viewerIcon As String = """" & viewerExe & """,0"
        Dim companionIcon As String = If(companionExe.Length > 0, """" & companionExe & """,0", viewerIcon)

        Dim canSchedule As Boolean = options.ShareManagerInstalled AndAlso options.SchedulingInstalled AndAlso companionExe.Length > 0
        Dim canShare As Boolean = options.ShareManagerInstalled AndAlso options.SharingInstalled AndAlso companionExe.Length > 0

        Dim profiles As New List(Of ExplorerMenuProfile)()
        Dim targets As New List(Of ExplorerMenuTargetBinding)()
        Dim registeredExtensions As New List(Of String)()

        Dim folderVerbs As List(Of ExplorerMenuVerbEntry) = BuildFolderVerbs(
            options, "%1", viewerExe, companionExe, viewerIcon, companionIcon,
            canSchedule, canShare, openCaption, backupCaption, scheduleCaption, shareCaption, broadcastCaption)
        If folderVerbs.Count > 0 Then
            profiles.Add(New ExplorerMenuProfile("folder", Array.AsReadOnly(folderVerbs.ToArray())))
            targets.Add(New ExplorerMenuTargetBinding("Directory", "folder", subMenuCaption, viewerIcon))

            Dim bgVerbs As List(Of ExplorerMenuVerbEntry) = BuildFolderVerbs(
                options, "%V", viewerExe, companionExe, viewerIcon, companionIcon,
                canSchedule, canShare, openCaption, backupCaption, scheduleCaption, shareCaption, broadcastCaption)
            profiles.Add(New ExplorerMenuProfile("folder_bg", Array.AsReadOnly(bgVerbs.ToArray())))
            targets.Add(New ExplorerMenuTargetBinding("Directory\Background", "folder_bg", subMenuCaption, viewerIcon))
        End If

        Dim fileProfiles As New Dictionary(Of String, ExplorerMenuProfile)(StringComparer.Ordinal)
        For Each ext As String In ExplorerContextMenuCatalog.AllManagedExtensions()
            Dim openEnabled As Boolean =
                (options.OpenImages AndAlso ImageSet.Contains(ext)) OrElse
                (options.OpenVideoAudio AndAlso VideoAudioSet.Contains(ext)) OrElse
                (options.OpenDocuments AndAlso DocumentSet.Contains(ext)) OrElse
                (options.OpenArchives AndAlso ArchiveSet.Contains(ext))
            Dim isSecureContainer As Boolean = String.Equals(ext, ".fd-sec", StringComparison.OrdinalIgnoreCase)
            Dim convertEnabled As Boolean = options.ConvertDocument AndAlso Not isSecureContainer AndAlso ConvertibleSet.Contains(ext)
            Dim broadcastEnabled As Boolean = canShare AndAlso options.Broadcast AndAlso Not isSecureContainer AndAlso BroadcastSet.Contains(ext)

            If Not openEnabled AndAlso Not convertEnabled AndAlso Not broadcastEnabled Then Continue For

            Dim profileId As String = "file" &
                If(openEnabled, "_open", String.Empty) &
                If(convertEnabled, "_convert", String.Empty) &
                If(broadcastEnabled, "_broadcast", String.Empty)

            If Not fileProfiles.ContainsKey(profileId) Then
                Dim verbs As New List(Of ExplorerMenuVerbEntry)()
                If openEnabled Then
                    verbs.Add(New ExplorerMenuVerbEntry(
                        "01_open",
                        openCaption,
                        viewerIcon,
                        """" & viewerExe & """ ""%1"""))
                End If
                If convertEnabled Then
                    verbs.Add(New ExplorerMenuVerbEntry(
                        "02_convert",
                        convertCaption,
                        viewerIcon,
                        """" & viewerExe & """ """ & ExplorerLaunchArguments.ConvertDocumentCommandPrefix & "%1"""))
                End If
                If broadcastEnabled Then
                    verbs.Add(New ExplorerMenuVerbEntry(
                        "06_broadcast",
                        broadcastCaption,
                        companionIcon,
                        """" & companionExe & """ ""::fms-broadcast::%1"""))
                End If
                Dim profile As New ExplorerMenuProfile(profileId, Array.AsReadOnly(verbs.ToArray()))
                fileProfiles(profileId) = profile
                profiles.Add(profile)
            End If

            targets.Add(New ExplorerMenuTargetBinding("SystemFileAssociations\" & ext, profileId, subMenuCaption, viewerIcon))
            registeredExtensions.Add(ext)
        Next

        If targets.Count = 0 Then Return ExplorerMenuPlan.Empty

        Return New ExplorerMenuPlan(
            ExplorerContextMenuCatalog.RootKeyName,
            Array.AsReadOnly(profiles.ToArray()),
            Array.AsReadOnly(targets.ToArray()),
            Array.AsReadOnly(registeredExtensions.ToArray()))
    End Function

    Private Function BuildFolderVerbs(options As ExplorerMenuOptions,
                                      placeholder As String,
                                      viewerExe As String,
                                      companionExe As String,
                                      viewerIcon As String,
                                      companionIcon As String,
                                      canSchedule As Boolean,
                                      canShare As Boolean,
                                      openCaption As String,
                                      backupCaption As String,
                                      scheduleCaption As String,
                                      shareCaption As String,
                                      broadcastCaption As String) As List(Of ExplorerMenuVerbEntry)
        Dim verbs As New List(Of ExplorerMenuVerbEntry)()
        If options.OpenFolder Then
            verbs.Add(New ExplorerMenuVerbEntry(
                "01_open",
                openCaption,
                viewerIcon,
                """" & viewerExe & """ """ & placeholder & """"))
        End If
        If canSchedule AndAlso options.ScheduleBackup Then
            verbs.Add(New ExplorerMenuVerbEntry(
                "03_schedule_backup",
                backupCaption,
                companionIcon,
                """" & companionExe & """ ""::fms-schedule-backup::" & placeholder & """"))
        End If
        If canSchedule AndAlso options.ScheduleOperation Then
            verbs.Add(New ExplorerMenuVerbEntry(
                "04_schedule_op",
                scheduleCaption,
                companionIcon,
                """" & companionExe & """ ""::fms-schedule::" & placeholder & """"))
        End If
        If canShare AndAlso options.ShareFolder Then
            verbs.Add(New ExplorerMenuVerbEntry(
                "05_share",
                shareCaption,
                companionIcon,
                """" & companionExe & """ """ & placeholder & """"))
        End If
        If canShare AndAlso options.Broadcast Then
            verbs.Add(New ExplorerMenuVerbEntry(
                "06_broadcast",
                broadcastCaption,
                companionIcon,
                """" & companionExe & """ ""::fms-broadcast::" & placeholder & """"))
        End If
        Return verbs
    End Function

End Module
#End If
