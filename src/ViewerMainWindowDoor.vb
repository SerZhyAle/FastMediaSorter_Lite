#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>FMSWIN-1548: what the viewer's dialogs need from the main window. The declaration files under src/Ui
''' name no form type (source scan S3), so they reach Main_Form through this door.</summary>
Friend NotInheritable Class ViewerMainWindowDoor

    Private Sub New()
    End Sub

    Friend Shared Function IsShareComponentInstalled() As Boolean
        Return Main_Form.IsShareComponentInstalled()
    End Function

    Friend Shared Function CurrentRemoteFolderFileFilter() As RemoteFolderFileFilter
        Return Main_Form.CurrentRemoteFolderFileFilter()
    End Function

    Friend Shared Function BeginRemoteFolderLoading(targetName As String, cancelAction As Action) As Integer
        Return Main_Form.BeginRemoteFolderLoading(targetName, cancelAction)
    End Function

    Friend Shared Sub EndRemoteFolderLoading(loadingId As Integer, restoreStartIfEmpty As Boolean)
        Main_Form.EndRemoteFolderLoading(loadingId, restoreStartIfEmpty)
    End Sub

    Friend Shared Sub ConnectAndEnterResource(descriptor As ResourceDescriptor,
                                              startPath As String,
                                              notifyFailure As Action(Of String),
                                              onOpened As Action,
                                              holdFirstFile As Boolean,
                                              includeSubfolders As Boolean?)
        Main_Form.ConnectAndEnterResource(descriptor, startPath,
                                          notifyFailure:=notifyFailure,
                                          onOpened:=onOpened,
                                          holdFirstFile:=holdFirstFile,
                                          includeSubfolders:=includeSubfolders)
    End Sub

    Friend Shared Sub ApplyResourceChanges(removedIds As IReadOnlyList(Of String))
        Main_Form.ApplyResourceChanges(removedIds)
    End Sub

    Friend Shared Function ConnectResourceForBrowseAsync(descriptor As ResourceDescriptor,
                                                         ct As CancellationToken) As Task(Of RemotePeerBrowseConnection)
        Return Main_Form.ConnectResourceForBrowseAsync(descriptor, ct)
    End Function

End Class
#End If
