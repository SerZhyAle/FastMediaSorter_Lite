Option Strict On

Imports System.IO

' FMSWIN-1505 / DEVICE-EXCHANGE 1.55 section 78 item JV: non-blocking OS probe of optional non-secret
' drive metadata for offered whole drives. Returns Nothing immediately (zero I/O) for single shared folders
' or UNC paths. Never calls IsReady, VolumeLabel, AvailableFreeSpace, or TotalSize on network, optical,
' missing-root, or unknown drive types so sleeping network shares and empty optical drives never stall a poll.

Friend NotInheritable Class ShareDriveMetadataProbe

    Private Sub New()
    End Sub

    Friend Shared Function TryRead(hostPath As String) As ExchangeResourceDrive
        Dim norm As String = PersonalOfferedPathGuard.NormalizePath(hostPath)
        If Not PersonalOfferedPathGuard.IsDriveRoot(norm) Then Return Nothing

        Dim letter As String = norm.Substring(0, 1)
        Dim dt As DriveType = DriveType.Unknown
        Dim info As DriveInfo = Nothing
        Try
            info = New DriveInfo(norm)
            dt = info.DriveType
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
                                   TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException
            Return New ExchangeResourceDrive(letter, "", ExchangeResourceDrive.DriveTypeOther)
        End Try

        Dim token As String = ExchangeResourceDrive.FromSystemDriveType(dt)
        ' Item JV: skip readiness/space calls on network, optical, or unknown volumes to stay non-blocking.
        If dt <> DriveType.Fixed AndAlso dt <> DriveType.Removable AndAlso dt <> DriveType.Ram Then
            Return New ExchangeResourceDrive(letter, "", token)
        End If

        Dim isReady As Boolean = False
        Try
            isReady = info.IsReady
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            isReady = False
        End Try
        If Not isReady Then Return New ExchangeResourceDrive(letter, "", token)

        Dim label As String = ""
        Try
            label = If(info.VolumeLabel, "")
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
                                   TypeOf ex Is InvalidOperationException
            label = ""
        End Try

        Dim freeBytes As Long? = Nothing
        Try
            Dim free As Long = info.AvailableFreeSpace
            If free >= 0L Then freeBytes = free
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
                                   TypeOf ex Is InvalidOperationException
            freeBytes = Nothing
        End Try

        Dim totalBytes As Long? = Nothing
        Try
            Dim total As Long = info.TotalSize
            If total > 0L Then totalBytes = total
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
                                   TypeOf ex Is InvalidOperationException
            totalBytes = Nothing
        End Try

        Return New ExchangeResourceDrive(letter, label, token, freeBytes, totalBytes)
    End Function

End Class
