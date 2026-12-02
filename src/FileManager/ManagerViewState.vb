#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>Merges session view overrides, resource descriptor flags and stored preferences (slice 23-D).</summary>
Friend NotInheritable Class ManagerViewState
    Private Sub New()
    End Sub

    Friend Shared Function ContentMode(sessionOverride As ManagerContentMode?, place As ManagerPlace,
                                       resources As IEnumerable(Of ResourceDescriptor),
                                       stored As String) As ManagerContentMode
        If sessionOverride.HasValue Then Return sessionOverride.Value
        If place IsNot Nothing AndAlso place.Kind <> ResourceKind.Local AndAlso resources IsNot Nothing Then
            Dim descriptor As ResourceDescriptor = resources.FirstOrDefault(
                Function(r) String.Equals(r.Id, place.ResourceId, StringComparison.OrdinalIgnoreCase))
            If descriptor IsNot Nothing AndAlso descriptor.AllFiles.HasValue Then
                Return If(descriptor.AllFiles.Value, ManagerContentMode.All, ManagerContentMode.Media)
            End If
        End If
        Select Case If(stored, "")
            Case "documents" : Return ManagerContentMode.Documents
            Case "all" : Return ManagerContentMode.All
            Case Else : Return ManagerContentMode.Media
        End Select
    End Function

    Friend Shared Function ShowHidden(sessionOverride As Boolean?, place As ManagerPlace,
                                      resources As IEnumerable(Of ResourceDescriptor),
                                      stored As Boolean) As Boolean
        If sessionOverride.HasValue Then Return sessionOverride.Value
        If place IsNot Nothing AndAlso place.Kind <> ResourceKind.Local AndAlso resources IsNot Nothing Then
            Dim descriptor As ResourceDescriptor = resources.FirstOrDefault(
                Function(r) String.Equals(r.Id, place.ResourceId, StringComparison.OrdinalIgnoreCase))
            If descriptor IsNot Nothing AndAlso descriptor.ShowHiddenFiles.HasValue Then
                Return descriptor.ShowHiddenFiles.Value
            End If
        End If
        Return stored
    End Function
End Class

''' <summary>Reads available free space of a local place off the UI thread (slice 23-D).</summary>
Friend NotInheritable Class PlaceFreeSpace
    Private Sub New()
    End Sub

    Friend Shared Function ReadAsync(place As ManagerPlace, ct As CancellationToken) As Task(Of Long?)
        If place Is Nothing OrElse place.NeedsConnection OrElse place.Kind <> ResourceKind.Local OrElse ct.IsCancellationRequested Then
            Return Task.FromResult(Of Long?)(Nothing)
        End If
        Dim rootPath As String = place.RootPath
        Return Task.Run(Function() As Long?
                            If ct.IsCancellationRequested OrElse String.IsNullOrWhiteSpace(rootPath) Then Return Nothing
                            Try
                                Dim root As String = Path.GetPathRoot(rootPath)
                                If String.IsNullOrWhiteSpace(root) Then Return Nothing
                                Return New DriveInfo(root).AvailableFreeSpace
                            Catch
                                Return Nothing
                            End Try
                        End Function, ct)
    End Function
End Class
#End If
