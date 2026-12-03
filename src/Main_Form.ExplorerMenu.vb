#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.IO
Imports System.Windows.Forms

Partial Public Class Main_Form

    ''' <summary>
    ''' Applies the current Explorer context-menu preferences to HKCU\Software\Classes for unpackaged
    ''' installations and notifies the Windows shell. Returns False when packaged (MSIX) or on write error.
    ''' </summary>
    Friend Function SyncExplorerContextMenu() As Boolean
        If IsPackagedApp() Then Return False

        Dim prefs As ModernViewerPreferences = GetModernPreferences()
        Dim shareInstalled As Boolean = ShareComponentInstalled()
        Dim selection As InstallComponentSelection = If(shareInstalled, CompanionInstallSelection(), Nothing)
        Dim sharingInstalled As Boolean = shareInstalled AndAlso selection IsNot Nothing AndAlso selection.Sharing
        Dim schedulingInstalled As Boolean = shareInstalled AndAlso selection IsNot Nothing AndAlso selection.Scheduling

        Dim options As ExplorerMenuOptions = prefs.ToExplorerMenuOptions(
            isPackaged:=False,
            shareManagerInstalled:=shareInstalled,
            sharingInstalled:=sharingInstalled,
            schedulingInstalled:=schedulingInstalled)

        Dim captions As New ExplorerMenuCaptions With {
            .SubMenuTitle = ProductNames.Compact,
            .OpenInViewer = Localization.T("Открыть в просмотрщике"),
            .ConvertDocument = Localization.T("Преобразовать или перевести документ.."),
            .ScheduleBackup = Localization.T("Настроить резервное копирование по расписанию.."),
            .ScheduleOperation = Localization.T("Запланировать операцию над папкой.."),
            .ShareFolder = Localization.T("Открыть доступ к папке.."),
            .Broadcast = Localization.T("Трансляция..")
        }

        Dim companionExe As String = If(shareInstalled, CompanionExePath(), String.Empty)
        Dim plan As ExplorerMenuPlan = ExplorerContextMenuPlanner.BuildPlan(
            options,
            Application.ExecutablePath,
            companionExe,
            captions)

        Return ExplorerContextMenuRegistry.Apply(New HkcuClassesRegistryStore(), plan, AddressOf NotifyShellExplorerMenuChanged)
    End Function

    ''' <summary>
    ''' Removes every Explorer context-menu entry registered by this product from HKCU\Software\Classes.
    ''' </summary>
    Friend Function RemoveExplorerContextMenu() As Boolean
        If IsPackagedApp() Then Return True
        Return ExplorerContextMenuRegistry.Remove(New HkcuClassesRegistryStore(), AddressOf NotifyShellExplorerMenuChanged)
    End Function

    ''' <summary>
    ''' Refreshes registered Explorer menu captions when the application UI language changes.
    ''' </summary>
    Friend Sub RefreshExplorerContextMenuLanguage()
        If IsPackagedApp() Then Return
        If GetModernPreferences().ExplorerMenuEnabled Then
            SyncExplorerContextMenu()
        End If
    End Sub

    ''' <summary>
    ''' Handles <c>::fms-convert-document::&lt;path&gt;</c> sent from Windows Explorer, opening the document
    ''' conversion/translation parameter dialog without performing silent mutations.
    ''' </summary>
    Friend Function TryHandleExplorerConvertDocumentArgument(rawArgument As String) As Boolean
        Dim canonicalPath As String = String.Empty
        If Not ExplorerLaunchArguments.TryParseConvertDocument(rawArgument, canonicalPath) Then Return False

        RestoreMainWindow()
        If Not File.Exists(canonicalPath) Then
            Notify(Localization.TF("Файл не найден: {0}", canonicalPath), NotifyLevel.Warning)
            Return True
        End If

        OpenExplorerDocumentConversion(canonicalPath)
        Return True
    End Function

    Private Shared Sub NotifyShellExplorerMenuChanged()
        SHChangeNotify(&H8000000, &H1000, IntPtr.Zero, IntPtr.Zero)
    End Sub

End Class
#End If
