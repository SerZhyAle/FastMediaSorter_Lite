Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Threading.Tasks
Imports fmsl

Namespace Fixtures

    ''' <summary>In-memory fixture implementation of IViewerFileHost for UI model and layout probe checks (slice 23-G).</summary>
    Friend NotInheritable Class FakeViewerFileHost
        Implements IViewerFileHost

        Private ReadOnly _state As String
        Private ReadOnly _preferences As New ModernViewerPreferences()
        Private ReadOnly _snapshot As PanelListSnapshot
        Private ReadOnly _openedSettings As New List(Of FileSettingsTarget)()
        Private ReadOnly _batchCalls As New List(Of Tuple(Of IReadOnlyList(Of String), BatchIntent, Integer))()
        Private ReadOnly _managerCalls As New List(Of Tuple(Of ManagerCommandRequest, ManagerArchiveOptions))()
        Private ReadOnly _compareCalls As New List(Of Tuple(Of String, String))()

        Friend Sub New(Optional state As String = "default")
            _state = If(state, "default").Trim().ToLowerInvariant()
            _snapshot = BuildSnapshot(_state)
        End Sub

        Friend ReadOnly Property OpenedSettings As IReadOnlyList(Of FileSettingsTarget)
            Get
                Return _openedSettings
            End Get
        End Property

        Friend ReadOnly Property BatchCalls As IReadOnlyList(Of Tuple(Of IReadOnlyList(Of String), BatchIntent, Integer))
            Get
                Return _batchCalls
            End Get
        End Property

        Friend ReadOnly Property ManagerCalls As IReadOnlyList(Of Tuple(Of ManagerCommandRequest, ManagerArchiveOptions))
            Get
                Return _managerCalls
            End Get
        End Property

        Friend ReadOnly Property CompareCalls As IReadOnlyList(Of Tuple(Of String, String))
            Get
                Return _compareCalls
            End Get
        End Property

        Friend Property StatusText As String = ""
        Friend Property StatusMessage As NotifyMessage = New NotifyMessage("", NotifyLevel.Info)

        Public Event BatchProgressChanged As EventHandler(Of BatchProgressEventArgs) Implements IViewerFileHost.BatchProgressChanged
        Public Event BatchItemDone As EventHandler(Of BatchItemEventArgs) Implements IViewerFileHost.BatchItemDone
        Public Event BatchCompleted As EventHandler(Of BatchFinishedEventArgs) Implements IViewerFileHost.BatchCompleted
        Public Event ManagerLocationChanged As EventHandler(Of ManagerLocationChangedEventArgs) Implements IViewerFileHost.ManagerLocationChanged
        Public Event ManagerArchiveProgress As EventHandler(Of BatchProgressEventArgs) Implements IViewerFileHost.ManagerArchiveProgress
        Public Event ManagerPrepareProgress As EventHandler(Of BatchProgressEventArgs) Implements IViewerFileHost.ManagerPrepareProgress

        Public Function SnapshotFileList() As PanelListSnapshot Implements IViewerFileHost.SnapshotFileList
            Dim copy As New PanelListSnapshot With {
                .CurrentPath = _snapshot.CurrentPath,
                .Generation = _snapshot.Generation,
                .Folder = _snapshot.Folder
            }
            copy.Rows.AddRange(_snapshot.Rows)
            Return copy
        End Function

        Public Function BatchBusy() As Boolean Implements IViewerFileHost.BatchBusy
            Return String.Equals(_state, "busy", StringComparison.Ordinal)
        End Function

        Public ReadOnly Property BatchIsRunning As Boolean Implements IViewerFileHost.BatchIsRunning
            Get
                Return If(Running, String.Equals(_state, "busy", StringComparison.Ordinal))
            End Get
        End Property

        ''' <summary>Overrides what the state says about a running batch.</summary>
        Friend Property Running As Boolean?
        Friend Property CancelCalls As Integer

        Public Sub CancelBatch() Implements IViewerFileHost.CancelBatch
            CancelCalls += 1
        End Sub

        Friend ReadOnly Property ShownReports As New List(Of BatchReport)()

        Friend Sub RaiseProgress(progress As BatchProgressEventArgs)
            RaiseEvent BatchProgressChanged(Me, progress)
        End Sub

        Friend Sub RaiseItemDone(result As BatchItemResult)
            RaiseEvent BatchItemDone(Me, New BatchItemEventArgs(result))
        End Sub

        Friend Sub RaiseCompleted(report As BatchReport)
            Running = False
            RaiseEvent BatchCompleted(Me, New BatchFinishedEventArgs(report))
        End Sub

        Public Function StartBatchAsync(ownerHandle As IntPtr, selected As IReadOnlyList(Of String),
                                        intent As BatchIntent, slot As Integer) As Task(Of Boolean) Implements IViewerFileHost.StartBatchAsync
            _batchCalls.Add(Tuple.Create(selected, intent, slot))
            Return Task.FromResult(True)
        End Function

        Friend Property CanUndo As Boolean
        Friend Property UndoCalls As Integer

        Public Sub Undo() Implements IViewerFileHost.Undo
            UndoCalls += 1
        End Sub

        Public Function UndoAvailable() As Boolean Implements IViewerFileHost.UndoAvailable
            Return CanUndo
        End Function

        Public Function StartManagerCommandAsync(ownerHandle As IntPtr, request As ManagerCommandRequest,
                                                 Optional archiveOptions As ManagerArchiveOptions = Nothing) As Task(Of Boolean) Implements IViewerFileHost.StartManagerCommandAsync
            _managerCalls.Add(Tuple.Create(request, archiveOptions))
            Return Task.FromResult(True)
        End Function

        Public Function ManagerCredentialOf(descriptor As ResourceDescriptor) As String Implements IViewerFileHost.ManagerCredentialOf
            Return ""
        End Function

        ''' <summary>The folder the fixture viewer stands in; "" answers nothing.</summary>
        Friend Property StartDirectory As String = ""

        Public Sub ManagerStartFolder(ByRef resourceId As String, ByRef directory As String) Implements IViewerFileHost.ManagerStartFolder
            resourceId = ""
            directory = StartDirectory
        End Sub

        ''' <summary>The viewing list is these files as the viewer knows one it was handed by name: no size, no date.</summary>
        Friend Sub ShowUnreadFiles(ParamArray paths As String())
            _snapshot.Rows.Clear()
            For Each filePath As String In paths
                _snapshot.Rows.Add(New PanelFileRow With {.Path = filePath, .Kind = MediaKind.Image})
            Next
            _snapshot.CurrentPath = paths(0)
        End Sub

        ''' <summary>Lengthens the viewing list to <paramref name="count"/> files and puts the viewer on the one at
        ''' <paramref name="current"/>.</summary>
        Friend Sub ShowLongList(count As Integer, current As Integer)
            _snapshot.Rows.Clear()
            For i As Integer = 0 To count - 1
                _snapshot.Rows.Add(New PanelFileRow With {
                    .Path = "D:\Photos\2026\IMG_" & i.ToString("0000", Globalization.CultureInfo.InvariantCulture) & ".jpg",
                    .Kind = MediaKind.Image,
                    .SizeBytes = 1000L + i,
                    .Modified = New DateTime(2026, 11, 20, 14, 30, 0).AddMinutes(-i)
                })
            Next
            _snapshot.CurrentPath = _snapshot.Rows(current).Path
        End Sub

        Friend Sub RaiseLocationChanged(location As ManagerLocation)
            RaiseEvent ManagerLocationChanged(Me, New ManagerLocationChangedEventArgs("fixture", "", 1, location))
        End Sub

        Public ReadOnly Property StatusLineText As String Implements IViewerFileHost.StatusLineText
            Get
                Return StatusText
            End Get
        End Property

        Public ReadOnly Property StatusMessageNow As NotifyMessage Implements IViewerFileHost.StatusMessageNow
            Get
                Return StatusMessage
            End Get
        End Property

        Public Function Preferences() As ModernViewerPreferences Implements IViewerFileHost.Preferences
            Return _preferences
        End Function

        Friend Property SaveCalls As Integer

        Public Sub SavePreferences() Implements IViewerFileHost.SavePreferences
            SaveCalls += 1
        End Sub

        Public Function MaterializeForThumbnail(filePath As String, maxEntryBytes As Long, maxCacheBytes As Long) As Boolean Implements IViewerFileHost.MaterializeForThumbnail
            Return False
        End Function

        Public Function SlotDestination(slot As Integer) As String Implements IViewerFileHost.SlotDestination
            Select Case slot
                Case 1 : Return "D:\Sorted\Keep"
                Case 2 : Return "\\nas\photo\2026"
                Case Else : Return ""
            End Select
        End Function

        Public Function SlotCaption(slot As Integer) As String Implements IViewerFileHost.SlotCaption
            Dim dest As String = SlotDestination(slot)
            If String.IsNullOrEmpty(dest) Then Return ""
            Return Path.GetFileName(dest.TrimEnd("\"c, "/"c))
        End Function

        Public Function SlotKeyLabel(slot As Integer) As String Implements IViewerFileHost.SlotKeyLabel
            If slot < 1 OrElse slot > 10 Then Return ""
            Return If(slot = 10, "0", slot.ToString(Globalization.CultureInfo.InvariantCulture))
        End Function

        Public Function SlotVerdictOf(slot As Integer) As SlotVerdict Implements IViewerFileHost.SlotVerdictOf
            Select Case slot
                Case 1 : Return SlotVerdict.ForState(SlotState.Ready, DateTime.UtcNow)
                Case 2 : Return SlotVerdict.ForState(SlotState.Unreachable, DateTime.UtcNow)
                Case Else : Return SlotVerdict.ForState(SlotState.NotConfigured, DateTime.UtcNow)
            End Select
        End Function

        Public Sub OpenSettings(target As FileSettingsTarget) Implements IViewerFileHost.OpenSettings
            _openedSettings.Add(target)
        End Sub

        Public Sub ShowBatchReport(ownerHandle As IntPtr, report As BatchReport) Implements IViewerFileHost.ShowBatchReport
            ShownReports.Add(report)
        End Sub

        Public Sub ShowLocalProperties(ownerHandle As IntPtr, diskPath As String) Implements IViewerFileHost.ShowLocalProperties
        End Sub

        Public Sub ShowPhotoCompare(ownerHandle As IntPtr, leftPath As String, rightPath As String) Implements IViewerFileHost.ShowPhotoCompare
            _compareCalls.Add(Tuple.Create(If(leftPath, ""), If(rightPath, "")))
        End Sub

        Private Shared Function BuildSnapshot(state As String) As PanelListSnapshot
            Dim snap As New PanelListSnapshot With {
                .Folder = "D:\Photos\2026",
                .Generation = 1
            }
            If String.Equals(state, "empty", StringComparison.Ordinal) Then
                Return snap
            End If
            Dim baseDate As New DateTime(2026, 11, 20, 14, 30, 0)
            Dim samples As Tuple(Of String, MediaKind, Long)() = {
                Tuple.Create("IMG_0001.jpg", MediaKind.Image, 2450120L),
                Tuple.Create("IMG_0002.jpg", MediaKind.Image, 3120450L),
                Tuple.Create("IMG_0003.png", MediaKind.Image, 1890300L),
                Tuple.Create("IMG_0004.webp", MediaKind.Image, 845120L),
                Tuple.Create("CLIP_0005.mp4", MediaKind.Video, 45210880L),
                Tuple.Create("CLIP_0006.mkv", MediaKind.Video, 61890400L),
                Tuple.Create("TRACK_0007.mp3", MediaKind.Audio, 5210340L),
                Tuple.Create("NOTES_0008.pdf", MediaKind.Document, 1420900L),
                Tuple.Create("BOOK_0009.epub", MediaKind.Document, 980200L),
                Tuple.Create("IMG_0010.heic", MediaKind.Image, 2110400L),
                Tuple.Create("IMG_0011.jpg", MediaKind.Image, 2890100L),
                Tuple.Create("IMG_0012.gif", MediaKind.Image, 4312000L)
            }
            For i As Integer = 0 To samples.Length - 1
                Dim s = samples(i)
                snap.Rows.Add(New PanelFileRow With {
                    .Path = "D:\Photos\2026\" & s.Item1,
                    .Kind = s.Item2,
                    .SizeBytes = s.Item3,
                    .Modified = baseDate.AddMinutes(-i * 17),
                    .AllowThumbnail = i < 3
                })
            Next
            snap.CurrentPath = snap.Rows(0).Path
            Return snap
        End Function

    End Class

End Namespace
