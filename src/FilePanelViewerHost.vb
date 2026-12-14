#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>Main_Form implementation of IViewerFileHost (slice 23-G). Lives outside src/Ui so declarations never name a Form.</summary>
Friend NotInheritable Class FilePanelViewerHost
    Implements IViewerFileHost

    Private ReadOnly _viewer As Main_Form
    Private _detached As Boolean

    Friend Sub New(viewer As Main_Form)
        If viewer Is Nothing Then Throw New ArgumentNullException(NameOf(viewer))
        _viewer = viewer
        AddHandler _viewer.BatchProgressChanged, AddressOf OnBatchProgressChanged
        AddHandler _viewer.BatchItemDone, AddressOf OnBatchItemDone
        AddHandler _viewer.BatchCompleted, AddressOf OnBatchCompleted
        AddHandler _viewer.ManagerLocationChanged, AddressOf OnManagerLocationChanged
        AddHandler _viewer.ManagerArchiveProgress, AddressOf OnManagerArchiveProgress
        AddHandler _viewer.ManagerPrepareProgress, AddressOf OnManagerPrepareProgress
    End Sub

    Friend Sub Detach()
        If _detached Then Return
        _detached = True
        RemoveHandler _viewer.BatchProgressChanged, AddressOf OnBatchProgressChanged
        RemoveHandler _viewer.BatchItemDone, AddressOf OnBatchItemDone
        RemoveHandler _viewer.BatchCompleted, AddressOf OnBatchCompleted
        RemoveHandler _viewer.ManagerLocationChanged, AddressOf OnManagerLocationChanged
        RemoveHandler _viewer.ManagerArchiveProgress, AddressOf OnManagerArchiveProgress
        RemoveHandler _viewer.ManagerPrepareProgress, AddressOf OnManagerPrepareProgress
    End Sub

    Public Event BatchProgressChanged As EventHandler(Of BatchProgressEventArgs) Implements IViewerFileHost.BatchProgressChanged
    Public Event BatchItemDone As EventHandler(Of BatchItemEventArgs) Implements IViewerFileHost.BatchItemDone
    Public Event BatchCompleted As EventHandler(Of BatchFinishedEventArgs) Implements IViewerFileHost.BatchCompleted
    Public Event ManagerLocationChanged As EventHandler(Of ManagerLocationChangedEventArgs) Implements IViewerFileHost.ManagerLocationChanged
    Public Event ManagerArchiveProgress As EventHandler(Of BatchProgressEventArgs) Implements IViewerFileHost.ManagerArchiveProgress
    Public Event ManagerPrepareProgress As EventHandler(Of BatchProgressEventArgs) Implements IViewerFileHost.ManagerPrepareProgress

    Private Sub OnBatchProgressChanged(sender As Object, e As BatchProgressEventArgs)
        RaiseEvent BatchProgressChanged(Me, e)
    End Sub

    Private Sub OnBatchItemDone(sender As Object, e As BatchItemEventArgs)
        RaiseEvent BatchItemDone(Me, e)
    End Sub

    Private Sub OnBatchCompleted(sender As Object, e As BatchFinishedEventArgs)
        RaiseEvent BatchCompleted(Me, e)
    End Sub

    Private Sub OnManagerLocationChanged(sender As Object, e As ManagerLocationChangedEventArgs)
        RaiseEvent ManagerLocationChanged(Me, e)
    End Sub

    Private Sub OnManagerArchiveProgress(sender As Object, e As BatchProgressEventArgs)
        RaiseEvent ManagerArchiveProgress(Me, e)
    End Sub

    Private Sub OnManagerPrepareProgress(sender As Object, e As BatchProgressEventArgs)
        RaiseEvent ManagerPrepareProgress(Me, e)
    End Sub

    Public Function SnapshotFileList() As PanelListSnapshot Implements IViewerFileHost.SnapshotFileList
        Return _viewer.SnapshotFileList()
    End Function

    Public Function BatchBusy() As Boolean Implements IViewerFileHost.BatchBusy
        Return _viewer.BatchBusy()
    End Function

    Public ReadOnly Property BatchIsRunning As Boolean Implements IViewerFileHost.BatchIsRunning
        Get
            Return _viewer.BatchIsRunning
        End Get
    End Property

    Public Sub CancelBatch() Implements IViewerFileHost.CancelBatch
        _viewer.CancelBatch()
    End Sub

    Public Function StartBatchAsync(ownerHandle As IntPtr, selected As IReadOnlyList(Of String),
                                    intent As BatchIntent, slot As Integer) As Task(Of Boolean) Implements IViewerFileHost.StartBatchAsync
        Return _viewer.StartBatchAsync(WrapOwner(ownerHandle), selected, intent, slot)
    End Function

    Public Sub Undo() Implements IViewerFileHost.Undo
        _viewer.UndoFromPanel()
    End Sub

    Public Function UndoAvailable() As Boolean Implements IViewerFileHost.UndoAvailable
        Return _viewer.UndoAvailable()
    End Function

    Public Function StartManagerCommandAsync(ownerHandle As IntPtr, request As ManagerCommandRequest,
                                             Optional archiveOptions As ManagerArchiveOptions = Nothing) As Task(Of Boolean) Implements IViewerFileHost.StartManagerCommandAsync
        Return _viewer.StartManagerCommandAsync(WrapOwner(ownerHandle), request, archiveOptions)
    End Function

    Public Function ManagerCredentialOf(descriptor As ResourceDescriptor) As String Implements IViewerFileHost.ManagerCredentialOf
        Return _viewer.ManagerCredentialOf(descriptor)
    End Function

    Public Sub ManagerStartFolder(ByRef resourceId As String, ByRef directory As String) Implements IViewerFileHost.ManagerStartFolder
        _viewer.ManagerStartFolder(resourceId, directory)
    End Sub

    Public ReadOnly Property StatusLineText As String Implements IViewerFileHost.StatusLineText
        Get
            Return _viewer.StatusLineText
        End Get
    End Property

    Public ReadOnly Property StatusMessageNow As NotifyMessage Implements IViewerFileHost.StatusMessageNow
        Get
            Return _viewer.StatusMessageNow
        End Get
    End Property

    Public Function Preferences() As ModernViewerPreferences Implements IViewerFileHost.Preferences
        Return _viewer.GetModernPreferences()
    End Function

    Public Sub SavePreferences() Implements IViewerFileHost.SavePreferences
        _viewer.GetModernPreferences().Save()
    End Sub

    Public Function MaterializeForThumbnail(filePath As String, maxEntryBytes As Long, maxCacheBytes As Long) As Boolean Implements IViewerFileHost.MaterializeForThumbnail
        Return _viewer.MaterializeForThumbnail(filePath, maxEntryBytes, maxCacheBytes)
    End Function

    Public Function SlotDestination(slot As Integer) As String Implements IViewerFileHost.SlotDestination
        If slot < 1 OrElse slot > 10 Then Return ""
        Return If(Hardkeys_to_move_mediafile(slot), "")
    End Function

    Public Function SlotCaption(slot As Integer) As String Implements IViewerFileHost.SlotCaption
        Dim dest As String = SlotDestination(slot)
        If String.IsNullOrWhiteSpace(dest) Then Return ""
        Return _viewer.SlotCaption(dest)
    End Function

    Public Function SlotKeyLabel(slot As Integer) As String Implements IViewerFileHost.SlotKeyLabel
        Return _viewer.SlotKeyLabel(slot)
    End Function

    Public Function SlotVerdictOf(slot As Integer) As SlotVerdict Implements IViewerFileHost.SlotVerdictOf
        Return _viewer.CachedSlotStateForSlot(slot)
    End Function

    Public Sub OpenSettings(target As FileSettingsTarget) Implements IViewerFileHost.OpenSettings
        Select Case target
            Case FileSettingsTarget.Recipients
                _viewer.ShowSettingsWindowAtRecipientsGrid()
            Case FileSettingsTarget.Resources
                _viewer.ShowSettingsWindowAtResources()
            Case Else
                _viewer.ShowSettingsWindowAtFileManager()
        End Select
    End Sub

    Public Sub ShowBatchReport(ownerHandle As IntPtr, report As BatchReport) Implements IViewerFileHost.ShowBatchReport
        If report Is Nothing Then Return
        BatchReportDialogs.Show(WrapOwner(ownerHandle), report)
    End Sub

    Public Sub ShowLocalProperties(ownerHandle As IntPtr, diskPath As String) Implements IViewerFileHost.ShowLocalProperties
        If String.IsNullOrWhiteSpace(diskPath) Then Return
        FileDetailsDialogs.Show(WrapOwner(ownerHandle), diskPath, Nothing)
    End Sub

    Public Sub ShowPhotoCompare(ownerHandle As IntPtr, leftPath As String, rightPath As String) Implements IViewerFileHost.ShowPhotoCompare
        Using document As PhotoCompareDocument = PhotoCompareDocument.Open(leftPath, rightPath)
            Dim unused As Object = KitWindows.OpenModal(WrapOwner(ownerHandle), PhotoCompareWindow.Window(ViewerPageContext.Current, document))
        End Using
    End Sub

    Private Function WrapOwner(ownerHandle As IntPtr) As IWin32Window
        If ownerHandle = IntPtr.Zero Then Return _viewer
        Return New HandleOwner(ownerHandle)
    End Function

    Private NotInheritable Class HandleOwner
        Implements IWin32Window

        Private ReadOnly _handle As IntPtr

        Public Sub New(handle As IntPtr)
            _handle = handle
        End Sub

        Public ReadOnly Property Handle As IntPtr Implements IWin32Window.Handle
            Get
                Return _handle
            End Get
        End Property
    End Class

End Class
#End If
