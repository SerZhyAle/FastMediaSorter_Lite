Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

''' <summary>The words of the shared disks (ticket FMSWIN-0400, slice 11-G1; structure sm-folders 4).
''' Pure text, no window type: the old windows and the kit page both read it.</summary>
Friend NotInheritable Class DiskText

    Private Sub New()
    End Sub

    Friend Shared Function AutostartText(autostart As Boolean, supported As Boolean) As String
        If Not supported Then Return "-"
        Return If(autostart, Localization.T("Да"), Localization.T("Нет"))
    End Function

    ''' <summary>The state column. The six states of DISK-SHARE section 16 are named; a value the host does not
    ''' know (or no value) is "Unknown" - WORKER-IPC 0.14 item D - and is never worded as an error of the disk,
    ''' which is what the catch-all branch used to say.</summary>
    Friend Shared Function StateText(state As String) As String
        Select Case state
            Case "open" : Return Localization.T("Открыт")
            Case "opening" : Return Localization.T("Открывается")
            Case "closing" : Return Localization.T("Закрывается")
            Case "closed" : Return Localization.T("Закрыт")
            Case "locked" : Return Localization.T("Заблокирован")
            Case "failed" : Return Localization.T("Ошибка")
            Case Else : Return Localization.T("Неизвестно")
        End Select
    End Function

    ''' <summary>The holder column: none, the Windows service, this session, or FileDO. A holder the host does not know,
    ''' or none at all in the record, is "Unknown" - NEVER "No holder": item D says unknown is never none, and a
    ''' list that shows "No" beside a disk somebody may be holding invites the mount it must not authorize.</summary>
    Friend Shared Function HolderText(holder As String) As String
        ' Exact tokens only (WORKER-IPC section 10 item D, DISK-SHARE rule 16): another spelling or another
        ' case is unknown, never "none" - a value the worker never wrote must not read as "nobody holding it".
        Dim token As String = If(holder, "").Trim()
        Select Case token
            Case "service", "fms-service" : Return Localization.T("Служба Windows")
            Case "session", "fms-session" : Return Localization.T("Текущий сеанс")
            Case "none" : Return Localization.T("Никто")
            Case "filedo", "file-do" : Return "FileDO"
            Case Else : Return Localization.T("Неизвестно")
        End Select
    End Function

    ''' <summary>The owner cell of a FileDO root in a folder list: the disk's state and, where the host supports
    ''' it, its autostart; the bare product name when no record matches the root.</summary>
    Friend Shared Function OwnerText(disk As SharedDisk, autostartSupported As Boolean) As String
        If disk Is Nothing Then Return "FileDO"
        Dim state As String = StateText(disk.State)
        If autostartSupported AndAlso disk.Autostart Then Return Localization.TF("FileDO - {0} - автозапуск", state)
        Return Localization.TF("FileDO - {0}", state)
    End Function

    Friend Shared Function ModeText(d As SharedDisk) As String
        Return If(d.ReadOnly, Localization.T("Только чтение"), Localization.T("Чтение и запись"))
    End Function

    ''' <summary>The head row of the disks page; the first case that matches wins. The tone is "Neutral",
    ''' "Success", "Warning" or "Danger".</summary>
    Friend Shared Function HeadText(status As WorkerStatus, source As DiskListSource) As (Text As String, Tone As String, Busy As Boolean)
        If source.IsBusy Then Return (Localization.T("Минутку.."), "Neutral", True)
        If Not DiskSharing.Supported(status) Then Return (DiskSharing.UnavailableText(status), "Warning", False)
        Dim failure As String = If(source.LastFailure, "").Trim()
        If failure.Length > 0 Then Return (Localization.TF("Операция не завершена: {0}", failure), "Danger", False)
        Dim count As Integer = source.Rows.Count
        If count = 0 Then Return (Localization.T("Дисков в раздаче пока нет."), "Neutral", False)
        Dim openCount As Integer = source.OpenCount
        If openCount = 0 Then Return (Localization.TF("Дисков в раздаче: {0}, открытых нет.", count), "Neutral", False)
        Return (Localization.TF("Дисков в раздаче: {0}, открыто: {1}.", count, openCount), "Success", False)
    End Function

    ''' <summary>The autostart sentence of the details pane.</summary>
    Friend Shared Function AutostartDetail(d As SharedDisk, supported As Boolean) As String
        If Not supported Then Return Localization.T("Не поддерживается этой версией сервера")
        Return If(d.Autostart, Localization.T("Да - диск открывается вместе с сервером"), Localization.T("Нет"))
    End Function

    ''' <summary>The disks sentence of the overview page.</summary>
    Friend Shared Function OverviewLine(source As DiskListSource) As String
        Return Localization.TF("Диски FileDO: {0} в раздаче, открыто {1}", source.Rows.Count, source.OpenCount)
    End Function

    ''' <summary>Why the FileDO disk manager did not start; empty when it did.</summary>
    Friend Shared Function ManagerLaunchNotice(r As FileDoLaunchResult) As String
        Select Case r
            Case FileDoLaunchResult.Started : Return ""
            Case FileDoLaunchResult.Failed : Return Localization.T("Не удалось запустить менеджер дисков FileDO.")
            Case Else : Return Localization.T("Менеджер дисков FileDO не найден на этом ПК. Установите FileDO с его сайта и повторите.")
        End Select
    End Function

End Class
