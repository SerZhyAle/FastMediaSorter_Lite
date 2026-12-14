#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Threading.Tasks

''' <summary>Which Settings place a file-panel command opens.</summary>
Friend Enum FileSettingsTarget
    FileManager = 0     ' Main_Form.ShowSettingsWindowAtFileManager
    Recipients = 1      ' Main_Form.ShowSettingsWindowAtRecipientsGrid
    Resources = 2       ' Main_Form.ShowSettingsWindowAtResources
End Enum

''' <summary>What the window files hands back to its opener through IPageSession.CloseWindow.</summary>
Friend NotInheritable Class FilePanelResult
    Friend Property ManagerChoice As ManagerActivationResult
    Friend Property TriagePath As String = ""
End Class

''' <summary>Everything the file panel needs from the viewer. The only way a page reaches Main_Form.</summary>
Friend Interface IViewerFileHost
    ' triage list and batch queue (Main_Form.Batch.vb)
    Function SnapshotFileList() As PanelListSnapshot
    Function BatchBusy() As Boolean
    ReadOnly Property BatchIsRunning As Boolean
    Sub CancelBatch()
    Function StartBatchAsync(ownerHandle As IntPtr, selected As IReadOnlyList(Of String),
                             intent As BatchIntent, slot As Integer) As Task(Of Boolean)
    Sub Undo()
    Function UndoAvailable() As Boolean
    Event BatchProgressChanged As EventHandler(Of BatchProgressEventArgs)
    Event BatchItemDone As EventHandler(Of BatchItemEventArgs)
    Event BatchCompleted As EventHandler(Of BatchFinishedEventArgs)
    ' the manager door (Main_Form.ManagerCommands.vb, Main_Form.ManagerArchives.vb)
    Function StartManagerCommandAsync(ownerHandle As IntPtr, request As ManagerCommandRequest,
                                      Optional archiveOptions As ManagerArchiveOptions = Nothing) As Task(Of Boolean)
    Event ManagerLocationChanged As EventHandler(Of ManagerLocationChangedEventArgs)
    Event ManagerArchiveProgress As EventHandler(Of BatchProgressEventArgs)
    Event ManagerPrepareProgress As EventHandler(Of BatchProgressEventArgs)
    ' resources (Main_Form.Resource.vb); the credential goes into the browser's cache only
    Function ManagerCredentialOf(descriptor As ResourceDescriptor) As String
    Sub ManagerStartFolder(ByRef resourceId As String, ByRef directory As String)
    ' texts and preferences
    ReadOnly Property StatusLineText As String
    ReadOnly Property StatusMessageNow As NotifyMessage
    Function Preferences() As ModernViewerPreferences
    ''' <summary>Writes the preferences at once, not only when the viewer closes.</summary>
    Sub SavePreferences()
    ' thumbnails (Main_Form.Batch.vb:125)
    Function MaterializeForThumbnail(filePath As String, maxEntryBytes As Long, maxCacheBytes As Long) As Boolean
    ' slots (Main_Form.SlotHealth.vb, Main_Form.CustomHotkeys.vb, Common_Module.vb)
    Function SlotDestination(slot As Integer) As String
    Function SlotCaption(slot As Integer) As String
    Function SlotKeyLabel(slot As Integer) As String
    Function SlotVerdictOf(slot As Integer) As SlotVerdict
    ' settings windows (Main_Form.KeyboardInput.vb:813, :819, :835)
    Sub OpenSettings(target As FileSettingsTarget)
    ' the two windows routed through kit dialogs with old-form fallback
    Sub ShowBatchReport(ownerHandle As IntPtr, report As BatchReport)
    Sub ShowLocalProperties(ownerHandle As IntPtr, diskPath As String)
    Sub ShowPhotoCompare(ownerHandle As IntPtr, leftPath As String, rightPath As String)
End Interface
#End If
