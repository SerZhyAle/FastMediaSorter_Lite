#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Globalization
Imports System.IO

''' <summary>
''' When the viewer asks before it downloads a file of another computer (FMSWIN-1454, FMSWIN-1509):
''' the file has to be materialised, its copy is not in the session cache, its listed size is large,
''' and the confirmation preference is enabled. A size the listing does not know (-1) never asks.
''' Also owns the pure computer-name resolver, disk-free-space probe, and question-text formatter.
''' </summary>
Friend NotInheritable Class RemoteDownloadRules

    Private Sub New()
    End Sub

    ''' <summary>From this listed size on, a download is the person's choice.</summary>
    Friend Const AskFromBytes As Long = 500L * 1024L * 1024L

    Private Const BytesPerGiB As Long = 1024L * 1024L * 1024L

    Friend Shared Function ShouldAsk(needsMaterialisation As Boolean, isCached As Boolean, length As Long,
                                     Optional askFromBytes As Long = AskFromBytes,
                                     Optional confirmLargeDownload As Boolean = True) As Boolean
        Return confirmLargeDownload AndAlso needsMaterialisation AndAlso Not isCached AndAlso length >= askFromBytes
    End Function

    ''' <summary>The real computer name to show in the download prompt: ExchangeDeviceName when set,
    ''' else Host when non-empty and not a .tunnel.invalid stand-in, else DisplayName.</summary>
    Friend Shared Function ComputerNameOf(resource As ResourceDescriptor) As String
        If resource Is Nothing Then Return ""
        If Not String.IsNullOrWhiteSpace(resource.ExchangeDeviceName) Then
            Dim cleanName As String = MyDevicesListModel.ComputerName(resource.ExchangeDeviceName)
            If cleanName.Length > 0 Then Return cleanName
        End If
        If Not String.IsNullOrWhiteSpace(resource.Host) Then
            Dim host As String = resource.Host.Trim()
            If Not ResourceAddressNames.IsStandIn(host) Then Return host
        End If
        If Not String.IsNullOrWhiteSpace(resource.DisplayName) Then Return resource.DisplayName.Trim()
        Return ""
    End Function

    ''' <summary>Formats byte sizes using binary units (GiB from 1 GiB up, else LoadingIndicatorRules).</summary>
    Friend Shared Function FormatSize(sizeBytes As Long) As String
        Dim safeBytes As Long = Math.Max(0L, sizeBytes)
        If safeBytes >= BytesPerGiB Then
            Return Localization.TF("{0} ГиБ", (safeBytes / CDbl(BytesPerGiB)).ToString("F1", CultureInfo.InvariantCulture))
        End If
        Return LoadingIndicatorRules.FormatLoadingSize(safeBytes)
    End Function

    ''' <summary>Returns available free bytes on the volume backing the remote cache, or Nothing if unreadable.</summary>
    Friend Shared Function TryAvailableFreeBytes(Optional cachePath As String = Nothing) As Long?
        Try
            Dim target As String = If(String.IsNullOrWhiteSpace(cachePath), RemoteCachePaths.CacheRoot(), cachePath)
            Dim root As String = Path.GetPathRoot(Path.GetFullPath(target))
            If String.IsNullOrEmpty(root) Then Return Nothing
            Dim drive As New DriveInfo(root)
            If Not drive.IsReady Then Return Nothing
            Return drive.AvailableFreeSpace
        Catch
            Return Nothing
        End Try
    End Function

    ''' <summary>Pure formatter for the fallback download question panel (FMSWIN-1509).</summary>
    Friend Shared Function QuestionText(fileName As String, fileLength As Long,
                                        resource As ResourceDescriptor,
                                        availableFreeBytes As Long?) As String
        Dim safeName As String = Localization.LtrValue(If(fileName, ""))
        Dim sizeText As String = FormatSize(fileLength)
        Dim computerName As String = ComputerNameOf(resource)
        Dim header As String
        If computerName.Length > 0 Then
            header = Localization.TF("Файл «{0}» ({1}) на компьютере «{2}» ещё не скачан. Скачать временную копию?",
                                     safeName, sizeText, Localization.LtrValue(computerName))
        Else
            header = Localization.TF("Файл «{0}» ({1}) ещё не скачан. Скачать временную копию?",
                                     safeName, sizeText)
        End If

        Dim note As String
        If availableFreeBytes.HasValue AndAlso availableFreeBytes.Value >= 0L Then
            note = Localization.TF("На диске свободно {0}. Копия временная - она удалится автоматически при выходе из папки или закрытии программы.",
                                   FormatSize(availableFreeBytes.Value))
        Else
            note = Localization.T("Копия временная - она удалится автоматически при выходе из папки или закрытии программы.")
        End If

        Return header & vbCrLf & vbCrLf & note
    End Function

End Class
#End If
