Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Runtime.InteropServices
Imports System.Text

''' <summary>
''' Recognises a cloud drive mounted as an ordinary drive (REMOTE-CONTROL 0.36 rule 33) by what Windows says of the
''' volume. A volume that cannot be recognised is ordinary. The volume GUID is not used: Google Drive gets a new one at
''' every mount, so the key is made of the provider, the volume serial number and the label.
''' </summary>
Friend NotInheritable Class CloudDriveDetector

    ''' <summary>The serial number every Google Drive for desktop volume reports.</summary>
    Private Const GoogleDriveSerial As UInteger = &H19831116UI

    Private Sub New()
    End Sub

    ''' <summary>The key of a cloud volume, or "" for an ordinary one. <paramref name="deviceTarget"/> is the DOS
    ''' device behind the drive letter: a real disk partition is never taken for a mount by its label.</summary>
    Friend Shared Function Classify(volumeLabel As String, fileSystem As String, serial As UInteger, deviceTarget As String) As String
        Dim label As String = If(volumeLabel, "").Trim()
        Dim fs As String = If(fileSystem, "")
        Dim target As String = If(deviceTarget, "")
        Dim provider As String = ""
        If fs.StartsWith("FUSE-rclone", StringComparison.OrdinalIgnoreCase) Then
            provider = "rclone"
        ElseIf target.Length > 0 AndAlso Not target.StartsWith("\Device\HarddiskVolume", StringComparison.OrdinalIgnoreCase) Then
            If String.Equals(fs, "FAT32", StringComparison.OrdinalIgnoreCase) AndAlso
               (serial = GoogleDriveSerial OrElse label.StartsWith("Google Drive", StringComparison.OrdinalIgnoreCase)) Then
                provider = "google-drive"
            ElseIf String.Equals(label, "pCloud Drive", StringComparison.OrdinalIgnoreCase) Then
                provider = "pcloud"
            End If
        End If
        If provider.Length = 0 Then Return ""
        Return provider & "|" & serial.ToString("X8", Globalization.CultureInfo.InvariantCulture) & "|" & label
    End Function

    ''' <summary>Reads the volume and classifies it; "" when Windows does not answer.</summary>
    Friend Shared Function KeyOf(root As String) As String
        If String.IsNullOrEmpty(root) OrElse root.Length < 2 Then Return ""
        Dim label As New StringBuilder(261)
        Dim fs As New StringBuilder(261)
        Dim serial As UInteger
        Dim maxComponent As UInteger
        Dim flags As UInteger
        If Not GetVolumeInformation(root, label, label.Capacity, serial, maxComponent, flags, fs, fs.Capacity) Then Return ""
        Dim target As New StringBuilder(1024)
        If QueryDosDevice(root.Substring(0, 2), target, target.Capacity) = 0UI Then target.Clear()
        Return Classify(label.ToString(), fs.ToString(), serial, target.ToString())
    End Function

    <DllImport("kernel32.dll", EntryPoint:="GetVolumeInformationW", CharSet:=CharSet.Unicode, SetLastError:=True)>
    Private Shared Function GetVolumeInformation(rootPathName As String, volumeName As StringBuilder, volumeNameSize As Integer,
                                                 ByRef serialNumber As UInteger, ByRef maximumComponentLength As UInteger,
                                                 ByRef fileSystemFlags As UInteger, fileSystemName As StringBuilder,
                                                 fileSystemNameSize As Integer) As Boolean
    End Function

    <DllImport("kernel32.dll", EntryPoint:="QueryDosDeviceW", CharSet:=CharSet.Unicode, SetLastError:=True)>
    Private Shared Function QueryDosDevice(deviceName As String, targetPath As StringBuilder, max As Integer) As UInteger
    End Function
End Class
