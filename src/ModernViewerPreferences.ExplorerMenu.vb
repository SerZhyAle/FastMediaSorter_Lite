#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Partial Public NotInheritable Class ModernViewerPreferences

    Public Property ExplorerMenuEnabled As Boolean = False
    Public Property ExplorerMenuOpenImages As Boolean = True
    Public Property ExplorerMenuOpenVideoAudio As Boolean = True
    Public Property ExplorerMenuOpenDocuments As Boolean = True
    Public Property ExplorerMenuOpenArchives As Boolean = True
    Public Property ExplorerMenuOpenFolder As Boolean = True
    Public Property ExplorerMenuConvertDocument As Boolean = True
    Public Property ExplorerMenuScheduleBackup As Boolean = True
    Public Property ExplorerMenuScheduleOperation As Boolean = True
    Public Property ExplorerMenuShareFolder As Boolean = True
    Public Property ExplorerMenuBroadcast As Boolean = True

    Friend Shared ReadOnly ExplorerMenuPreferenceNames As String() = {
        "ExplorerMenuEnabled",
        "ExplorerMenuOpenImages",
        "ExplorerMenuOpenVideoAudio",
        "ExplorerMenuOpenDocuments",
        "ExplorerMenuOpenArchives",
        "ExplorerMenuOpenFolder",
        "ExplorerMenuConvertDocument",
        "ExplorerMenuScheduleBackup",
        "ExplorerMenuScheduleOperation",
        "ExplorerMenuShareFolder",
        "ExplorerMenuBroadcast"
    }

    Private Sub LoadExplorerMenuPreferences()
        ExplorerMenuEnabled = ReadBool("ExplorerMenuEnabled", False)
        ExplorerMenuOpenImages = ReadBool("ExplorerMenuOpenImages", True)
        ExplorerMenuOpenVideoAudio = ReadBool("ExplorerMenuOpenVideoAudio", True)
        ExplorerMenuOpenDocuments = ReadBool("ExplorerMenuOpenDocuments", True)
        ExplorerMenuOpenArchives = ReadBool("ExplorerMenuOpenArchives", True)
        ExplorerMenuOpenFolder = ReadBool("ExplorerMenuOpenFolder", True)
        ExplorerMenuConvertDocument = ReadBool("ExplorerMenuConvertDocument", True)
        ExplorerMenuScheduleBackup = ReadBool("ExplorerMenuScheduleBackup", True)
        ExplorerMenuScheduleOperation = ReadBool("ExplorerMenuScheduleOperation", True)
        ExplorerMenuShareFolder = ReadBool("ExplorerMenuShareFolder", True)
        ExplorerMenuBroadcast = ReadBool("ExplorerMenuBroadcast", True)
    End Sub

    Private Sub SaveExplorerMenuPreferences()
        WriteBool("ExplorerMenuEnabled", ExplorerMenuEnabled)
        WriteBool("ExplorerMenuOpenImages", ExplorerMenuOpenImages)
        WriteBool("ExplorerMenuOpenVideoAudio", ExplorerMenuOpenVideoAudio)
        WriteBool("ExplorerMenuOpenDocuments", ExplorerMenuOpenDocuments)
        WriteBool("ExplorerMenuOpenArchives", ExplorerMenuOpenArchives)
        WriteBool("ExplorerMenuOpenFolder", ExplorerMenuOpenFolder)
        WriteBool("ExplorerMenuConvertDocument", ExplorerMenuConvertDocument)
        WriteBool("ExplorerMenuScheduleBackup", ExplorerMenuScheduleBackup)
        WriteBool("ExplorerMenuScheduleOperation", ExplorerMenuScheduleOperation)
        WriteBool("ExplorerMenuShareFolder", ExplorerMenuShareFolder)
        WriteBool("ExplorerMenuBroadcast", ExplorerMenuBroadcast)
    End Sub

    Friend Sub NormalizeExplorerMenuPreferences()
        ' Boolean preferences carry no clamped range; method stays as the section boundary.
    End Sub

    Friend Function ToExplorerMenuOptions(isPackaged As Boolean,
                                          shareManagerInstalled As Boolean,
                                          sharingInstalled As Boolean,
                                          schedulingInstalled As Boolean) As ExplorerMenuOptions
        Return New ExplorerMenuOptions With {
            .Enabled = ExplorerMenuEnabled,
            .IsPackaged = isPackaged,
            .ShareManagerInstalled = shareManagerInstalled,
            .SharingInstalled = sharingInstalled,
            .SchedulingInstalled = schedulingInstalled,
            .OpenImages = ExplorerMenuOpenImages,
            .OpenVideoAudio = ExplorerMenuOpenVideoAudio,
            .OpenDocuments = ExplorerMenuOpenDocuments,
            .OpenArchives = ExplorerMenuOpenArchives,
            .OpenFolder = ExplorerMenuOpenFolder,
            .ConvertDocument = ExplorerMenuConvertDocument,
            .ScheduleBackup = ExplorerMenuScheduleBackup,
            .ScheduleOperation = ExplorerMenuScheduleOperation,
            .ShareFolder = ExplorerMenuShareFolder,
            .Broadcast = ExplorerMenuBroadcast
        }
    End Function

End Class
#End If
