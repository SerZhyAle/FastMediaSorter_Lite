Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO

''' <summary>A drive of this Windows session that answered ready.</summary>
Friend NotInheritable Class MountedDrive

    Private ReadOnly _volumeLabel As Lazy(Of String)

    Friend Sub New(name As String, volumeLabel As Func(Of String))
        Me.Name = name
        _volumeLabel = New Lazy(Of String)(volumeLabel)
    End Sub

    ''' <summary>The drive root, such as "E:\" (<see cref="DriveInfo.Name"/>).</summary>
    Friend ReadOnly Property Name As String

    ''' <summary>Read from the drive when first asked for, so a caller that shows only names never asks it.</summary>
    Friend ReadOnly Property VolumeLabel As String
        Get
            Return _volumeLabel.Value
        End Get
    End Property

End Class

''' <summary>The drives a "mounted disk" can be picked from (ticket FMSWIN-0400, slice 11-G2). No window type.</summary>
Friend NotInheritable Class MountedDrives

    Private Sub New()
    End Sub

    ''' <summary>The ready drives, in the system's order. Reads only.</summary>
    Friend Shared Function List() As IReadOnlyList(Of MountedDrive)
        Dim engineDrives As IReadOnlyList(Of FileEngineDriveEntry) = Nothing
        If FileEngineBridge.TryQueryDrives(engineDrives) AndAlso engineDrives IsNot Nothing Then
            Dim listResult As New List(Of MountedDrive)(engineDrives.Count)
            For Each d As FileEngineDriveEntry In engineDrives
                If d Is Nothing OrElse Not d.IsReady OrElse String.IsNullOrEmpty(d.Root) Then Continue For
                Dim labelText As String = If(d.VolumeName, "")
                listResult.Add(New MountedDrive(d.Root, Function() labelText))
            Next
            Return listResult.ToArray()
        End If
        Return DriveInfo.GetDrives().Where(Function(d) d.IsReady).
            Select(Function(d) New MountedDrive(d.Name, Function() LabelOf(d))).ToArray()
    End Function

    ' A drive can stop answering between the listing and this read: it then has no label to show.
    Private Shared Function LabelOf(drive As DriveInfo) As String
        Try
            Return drive.VolumeLabel
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Return ""
        End Try
    End Function

End Class
