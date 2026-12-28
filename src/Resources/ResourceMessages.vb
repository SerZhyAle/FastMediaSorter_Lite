#If Not NETFRAMEWORK Then
Option Strict On

''' <summary>
''' The sentences a person reads when a resource does not open (007 §2.2): one per failure CLASS, so a
''' dropped link, a refused password and a missing folder never share a wording. Pure - a class in, a
''' localized sentence out - and the only place that decides what each class is called, so the status
''' line, the manager's "Test" and the import all say the same thing. No sentence carries a host name, a
''' path or a secret: the caller adds the resource's name where it wants one.
''' </summary>
Friend Module ResourceMessages

    Friend Function ExportRefusalText(result As FmsExportResult) As String
        If result.Succeeded Then Return ""
        If result.SelfCheckFailure <> FmsConfigFailure.None Then Return Localization.T("Не удалось подготовить файл настроек.")
        Select Case result.Refusal
            Case FmsExportRefusal.Smb : Return Localization.T("Передать можно только сервер SFTP: файл настроек не описывает сетевую папку Windows.")
            Case FmsExportRefusal.NotPinned : Return Localization.T("Ключ сервера ещё не запомнен. Откройте ресурс один раз и подтвердите ключ - тогда его можно передать.")
            Case FmsExportRefusal.UnsupportedProtection : Return Localization.T("заблокировано: защита не поддерживается")
            Case FmsExportRefusal.NoAddress : Return Localization.T("У ресурса нет адреса, который можно передать.")
            Case Else : Return Localization.T("Папка ресурса записана так, что файл настроек её не примет. Исправьте её через «Изменить..».")
        End Select
    End Function

    Friend Function ForMoveFailure(reason As TransferReason) As String
        Select Case reason
            Case TransferReason.SourceChanged
                Return Localization.T("Исходный файл изменился")
            Case TransferReason.Cancelled
                Return ForFailure(New ResourceFailure(ResourceFailureKind.Cancelled))
            Case TransferReason.SourceDeleteUnsupported, TransferReason.NotDeletable
                Return ForFailure(New ResourceFailure(ResourceFailureKind.Unsupported))
            Case Else
                Return Localization.T("Исходный файл не удалось удалить")
        End Select
    End Function

    ''' <summary>SFTP status codes the provider reports (<see cref="ResourceFailure.StatusCode"/>).</summary>
    Private Const SftpNoSuchFile As Integer = 2
    Private Const SftpPermissionDenied As Integer = 3

    ''' <summary>Win32 device-not-ready codes reported for <see cref="ResourceFailureKind.LocalIO"/>.</summary>
    Private Const ErrorNotReady As Integer = 21
    Private Const ErrorWrongDisk As Integer = 34
    Private Const ErrorNoMediaInDrive As Integer = 1112
    Private Const ErrorDeviceNotConnected As Integer = 1167

    Private Function IsDeviceNotReady(statusCode As Integer?) As Boolean
        If Not statusCode.HasValue Then Return False
        Select Case statusCode.Value
            Case ErrorNotReady, ErrorWrongDisk, ErrorNoMediaInDrive, ErrorDeviceNotConnected
                Return True
            Case Else
                Return False
        End Select
    End Function

    Friend Function ForFailure(failure As ResourceFailure) As String
        If failure Is Nothing Then Return Localization.T("Не удалось подключиться к ресурсу")
        ' a refusal through Google Drive says the channel's own sentence: no server is involved, and "the server does not answer" would mislead
        Dim driveReason As String = DriveFailures.ReasonOf(failure)
        If driveReason.Length > 0 Then Return ExchangeResourceText.DriveFailure(driveReason)
        Select Case failure.Kind
            Case ResourceFailureKind.Auth
                ' the tunnel's refusal: this computer is signed out of the exchange server, and the folder's own password is not in question
                If ExchangeTunnelRules.NeedsSignIn(failure) Then Return Localization.T("Чтобы открыть эту папку, войдите в сервер обмена ещё раз")
                Return Localization.T("Сервер не принял логин или пароль")
            Case ResourceFailureKind.KeyMismatch
                ' the tunnel's own stop (ticket 171): the EXCHANGE server's certificate, not the SSH key of the share
                If String.Equals(failure.Detail, ExchangeTunnelRules.CertificateDetail, StringComparison.Ordinal) Then
                    Return Localization.T("Сервер обмена изменился - подключение отменено. Попросите новую ссылку или проверьте настройки сервера.")
                End If
                Return Localization.T("Ключ сервера не совпал с запомненным - подключение отменено")
            Case ResourceFailureKind.Transport
                Return Localization.T("Сервер не отвечает или связь оборвалась")
            Case ResourceFailureKind.Timeout
                Return Localization.T("Сервер не ответил вовремя")
            Case ResourceFailureKind.SftpStatus
                If failure.StatusCode = SftpNoSuchFile Then Return Localization.T("На сервере нет такой папки")
                If failure.StatusCode = SftpPermissionDenied Then Return Localization.T("Сервер не разрешает доступ к этой папке")
                Return Localization.T("Сервер отклонил запрос")
            Case ResourceFailureKind.Cancelled
                Return Localization.T("Подключение отменено")
            Case ResourceFailureKind.CredentialConflict
                Return Localization.T("Windows уже держит подключение к этому серверу под другим именем. Отключите его (net use) и повторите")
            Case ResourceFailureKind.Unsupported
                Return Localization.T("Этот вид ресурса здесь не поддерживается")
            Case ResourceFailureKind.LocalIO
                If IsDeviceNotReady(failure.StatusCode) Then
                    Return Localization.T("Устройство не готово: нет диска или носитель отключён")
                End If
                Return Localization.T("Не удалось сохранить файл на этом компьютере")
            Case Else
                Return Localization.T("Не удалось подключиться к ресурсу")
        End Select
    End Function

    ''' <summary>Why a document was not read, without ever quoting it. A read result that carries a Detail
    ''' (spec 227: the QR decoder's own sentence for its outcomes) says that instead of the reader's
    ''' generic mapping, so an image with no QR and one with several do not both say "damaged file".</summary>
    Friend Function ImportFailureText(read As FmsConfigReadResult) As String
        If read IsNot Nothing AndAlso read.Detail IsNot Nothing AndAlso read.Detail.Length > 0 Then
            Return read.Detail
        End If
        Return ForImportFailure(If(read, New FmsConfigReadResult()).Failure)
    End Function

    ''' <summary>Why a document was not read, without ever quoting it. A document made by a newer program is
    ''' the one case that names a way out; every other refusal says only that the file is not usable.</summary>
    Friend Function ForImportFailure(failure As FmsConfigFailure) As String
        Select Case failure
            Case FmsConfigFailure.UpdateRequired
                Return Localization.T("Файл создан более новой версией программы. Обновите Fast Media Sorter")
            Case FmsConfigFailure.UnsupportedProtocol
                Return Localization.T("В файле не SFTP-ресурс, его нельзя открыть")
            Case FmsConfigFailure.Empty
                Return Localization.T("Файл пуст")
            Case FmsConfigFailure.TooLarge, FmsConfigFailure.CompressedTooLarge, FmsConfigFailure.InflatedTooLarge
                Return Localization.T("Файл слишком велик для файла настроек ресурса")
            Case FmsConfigFailure.NoUsableAccessPath
                Return Localization.T("В файле нет подходящего адреса сервера")
            Case FmsConfigFailure.BadFingerprint
                Return Localization.T("Отпечаток ключа сервера в файле отсутствует или неверен. Экспортируйте новый файл настроек на компьютере, который предоставляет доступ.")
            Case Else
                Return Localization.T("Файл настроек повреждён или сделан не в Share Manager")
        End Select
    End Function

    ''' <summary>The label of a resource's kind in the manager's list.</summary>
    Friend Function KindLabel(kind As ResourceKind) As String
        Select Case kind
            Case ResourceKind.Sftp
                Return Localization.T("SFTP-сервер")
            Case ResourceKind.Smb, ResourceKind.Unc
                Return Localization.T("Сетевая папка (SMB)")
            Case ResourceKind.Drive
                Return Localization.T("через Google Drive")
            Case Else
                Return Localization.T("Папка")
        End Select
    End Function

    ''' <summary>What the folder box and the list show for a resource: the address, never a secret. A path
    ''' or locator reads left to right whatever the UI language, so in Arabic and Urdu it carries the
    ''' embedding of <see cref="Localization.LtrValue"/> (display only: nothing persists or compares this).
    ''' A resource with no direct address now says how it is reached: the name it is kept under is not one.</summary>
    Friend Function DisplayAddress(resource As ResourceDescriptor) As String
        If resource Is Nothing Then Return ""
        If resource.NoDirectAddress Then Return Localization.T("через сервер обмена")
        Return Localization.LtrValue(ResourceLocator.Build(resource, resource.RootPath))
    End Function

End Module
#End If
