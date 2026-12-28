Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

''' <summary>The words of the shared-folder list (ticket FMSWIN-0400, slice 11-A1; structure sm-folders 1.4.1).
''' Pure text, no window type: the old main window and the kit page both read it.</summary>
Friend NotInheritable Class FolderText

    Private Sub New()
    End Sub

    ''' <summary>The kit list's «Доступ» column: hard read-only, destination, soft hint, otherwise read and write.</summary>
    Friend Shared Function AccessText(p As ShareRootParams) As String
        If p Is Nothing Then Return Localization.T("Чтение и запись")
        If Not p.IsWritable() Then Return HardReadOnlyText()
        If p.IsDestination Then Return Localization.T("Получатель: запись")
        If p.SoftReadOnlyInEffect() Then Return Localization.T("Подсказка: только чтение")
        Return Localization.T("Чтение и запись")
    End Function

    ''' <summary>The kit list's «Состояние» column; the first case that matches wins.</summary>
    Friend Shared Function StateText(r As FolderRow, serverRuns As Boolean) As String
        If r Is Nothing Then Return Localization.T("Не раздаётся")
        If r.ServiceBlocked OrElse r.NetworkInService Then Return Localization.T("Нет доступа у службы")
        If r.Served AndAlso serverRuns Then Return Localization.T("Раздаётся")
        If r.Served Then Return Localization.T("Отмечена, раздача выключена")
        Return Localization.T("Не раздаётся")
    End Function

    ''' <summary>The tone of <see cref="StateText"/>: "Danger", "Ok" or "Neutral".</summary>
    Friend Shared Function StateTone(r As FolderRow, serverRuns As Boolean) As String
        If r Is Nothing Then Return "Neutral"
        If r.ServiceBlocked OrElse r.NetworkInService Then Return "Danger"
        If r.Served AndAlso serverRuns Then Return "Ok"
        Return "Neutral"
    End Function

    ''' <summary>The folder's export profile in the words of the resource dialog's «Тип ресурса» list;
    ''' a plain folder gives an empty text.</summary>
    Friend Shared Function ProfileText(p As ShareRootParams) As String
        Dim token As String = If(p Is Nothing OrElse String.IsNullOrEmpty(p.Profile), "none", p.Profile)
        Select Case token
            Case "audio_library" : Return Localization.T("Аудиотека")
            Case "video_library" : Return Localization.T("Видеотека")
            Case "photo_storage" : Return Localization.T("Фотохранилище")
            Case "documents" : Return Localization.T("Документы")
            Case "all_files" : Return Localization.T("Все файлы")
            Case Else : Return ""   ' none / regular folder - keep the cell clean
        End Select
    End Function

    ''' <summary>A new row's name - the one the phone will see. A drive root used to come out
    ''' as "D:\" (DirectoryInfo's name for it), which the worker refuses as a share name.</summary>
    Friend Shared Function DisplayName(path As String) As String
        Dim n As String = ShareRootNames.ForFolder(path)
        Return If(n.Length > 0, n, path)
    End Function

    ''' <summary>The canonical name of status.locked = hard read-only (the server blocks writes).</summary>
    Friend Shared Function HardReadOnlyText() As String
        Return Localization.T(IconMap.GetMeaning("folderReadOnly").LocalizationKey)
    End Function

    ''' <summary>The scan switches and which files the phone will see, as one sentence (the details row «Сканирование»).
    ''' Never contradicts <see cref="ProfileText"/> when <c>Profile = "all_files"</c>.</summary>
    Friend Shared Function ScanSentence(p As ShareRootParams) As String
        Dim prm As ShareRootParams = If(p, New ShareRootParams())
        Return Localization.TF("Подпапки: {0}. Подпапки как элементы: {1}. Скрытые файлы: {2}. Файлы: {3}.",
                               YesNo(prm.ScanSubdirectories), YesNo(prm.ShowSubfoldersAsItems),
                               YesNo(prm.ShowHiddenFiles), VisibleFilesText(prm))
    End Function

    ''' <summary>Plain-word description of which files the phone will see in this folder.</summary>
    Friend Shared Function VisibleFilesText(p As ShareRootParams) As String
        Dim prm As ShareRootParams = If(p, New ShareRootParams())
        If prm.AllFiles OrElse String.Equals(prm.Profile, "all_files", StringComparison.Ordinal) Then
            Return Localization.T("любые (не только медиа)")
        End If
        If prm.MediaTypes IsNot Nothing AndAlso prm.MediaTypes.Count > 0 Then
            Return Localization.T("выбранные типы")
        End If
        If Not String.IsNullOrEmpty(prm.Profile) AndAlso Not String.Equals(prm.Profile, "none", StringComparison.Ordinal) Then
            Return Localization.T("по типу ресурса")
        End If
        Return Localization.T("только медиа")
    End Function

    Private Shared Function YesNo(value As Boolean) As String
        Return If(value, Localization.T("да"), Localization.T("нет"))
    End Function

End Class
