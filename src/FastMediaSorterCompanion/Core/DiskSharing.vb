Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.IO
Imports System.Text
Imports System.Threading.Tasks

''' <summary>DISK-SHARE sections 16-18, PC-only authoritative worker record.</summary>
Public NotInheritable Class SharedDisk
    Public Property ContainerId As String
    Public Property ContainerPath As String
    Public Property RootName As String
    Public Property State As String
    Public Property Holder As String
    Public Property [ReadOnly] As Boolean
    Public Property Autostart As Boolean
    Public Property HasStoredKey As Boolean
    Public Property OpenHandles As Integer
    Public Property MountPath As String
    Public Property SharedAt As String
    Public Property LastOpened As String
    Public Property LastClosed As String
    ''' <remarks>Extension member: not defined in the standard DISK-SHARE 1.5/1.6 record surface.</remarks>
    Public Property Encrypted As Boolean
    ''' <remarks>Extension member: not defined in the standard DISK-SHARE 1.5/1.6 record surface.</remarks>
    Public Property ErrorMessage As String
End Class

Public Module DiskSharing
    Public Function Supported(status As WorkerStatus, Optional capability As String = "disk-sharing") As Boolean
        Dim enabled As Boolean
        Return status IsNot Nothing AndAlso status.Capabilities IsNot Nothing AndAlso
            status.Capabilities.TryGetValue(capability, enabled) AndAlso enabled
    End Function

    Public Function SafeError(value As String) As String
        If String.IsNullOrEmpty(value) Then Return ""
        Dim text As New StringBuilder()
        For Each c As Char In value.Take(1024)
            text.Append(If(Char.IsControl(c), " "c, c))
        Next
        Return text.ToString()
    End Function

    ''' <summary>The note shown when disk sharing is off: the worker's own
    ''' <c>diskSharingError</c> turned into plain localized text via <see cref="PlainReason"/>,
    ''' and no generic remedy in front of it. The administrator / LocalService hint is kept for
    ''' the one cause it describes, the account refusal, which the worker words with
    ''' "LocalSystem".</summary>
    Public Function UnavailableText(status As WorkerStatus) As String
        Dim rawError As String = SafeError(If(status?.DiskSharingError, ""))
        Dim reason As String = PlainReason(rawError)
        If reason.Length = 0 Then reason = Localization.T("Не удалось связаться с компаньоном.")
        Dim text As String = Localization.TF("Подключение .fdd недоступно. Причина: {0}", reason)
        If status?.Mode = "service" AndAlso rawError.IndexOf("LocalSystem", StringComparison.OrdinalIgnoreCase) >= 0 Then
            text &= vbCrLf & Localization.T("Для монтирования .fdd нужны права администратора. Служба LocalService подключение дисков не поддерживает. Уже смонтированный диск можно добавить отдельно.")
        End If
        Return text
    End Function

    ''' <summary>True when the worker failed to use its FileDO disk-state or credential folders
    ''' because of permissions or ownership left over from another host mode.</summary>
    Public Function IsStateAccessFailure(status As WorkerStatus) As Boolean
        If status Is Nothing OrElse Supported(status) Then Return False
        Return IsStateAccessErrorText(If(status.DiskSharingError, ""))
    End Function

    Private Function IsStateAccessErrorText(reason As String) As Boolean
        If String.IsNullOrEmpty(reason) Then Return False
        Return ContainsAny(reason,
            "access is denied",
            "access denied",
            "credential store is owned by another account",
            "unsafe credential store",
            "filedo-state",
            "disk-credentials",
            "disk sharing state")
    End Function

    ''' <summary>Read-only check for whether <c>filedo-state</c> or <c>disk-credentials</c>
    ''' under <paramref name="dataDir"/> exists and denies listing to this user.</summary>
    Public Function HasBlockedDiskState(dataDir As String) As Boolean
        If String.IsNullOrWhiteSpace(dataDir) Then Return False
        For Each child As String In {"filedo-state", "disk-credentials"}
            Try
                Dim candidate As String = Path.Combine(dataDir, child)
                If Directory.Exists(candidate) Then
                    Using entries As IEnumerator(Of String) = Directory.EnumerateFileSystemEntries(candidate).GetEnumerator()
                        entries.MoveNext()
                    End Using
                End If
            Catch ex As UnauthorizedAccessException
                Return True
            Catch
            End Try
        Next
        Return False
    End Function

    Private Function ContainsAny(text As String, ParamArray needles As String()) As Boolean
        For Each needle As String In needles
            If text.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0 Then Return True
        Next
        Return False
    End Function

    Private Const MountedByFileDoMarker As String = "already mounted by FileDO"

    ''' <summary>True when the holder token belongs to FileDO in the DISK-SHARE holder vocabulary
    ''' (DISK-SHARE 1.4-1.6 sections 5.4, 18.4: "filedo", "file-do", "FileDO").</summary>
    Public Function IsFileDoHolder(holder As String) As Boolean
        If String.IsNullOrWhiteSpace(holder) Then Return False
        Dim h As String = holder.Trim().ToLowerInvariant()
        Return h = "filedo" OrElse h = "file-do"
    End Function

    ''' <summary>True when the disk's holder is FileDO according to the holder vocabulary.</summary>
    Public Function IsMountedByFileDo(disk As SharedDisk) As Boolean
        Return disk IsNot Nothing AndAlso IsFileDoHolder(disk.Holder)
    End Function

    ''' <summary>True when FileDO holds the disk. Checks the holder vocabulary first ("filedo", "file-do");
    ''' falls back to the legacy refusal text marker for compatibility with unstructured messages.</summary>
    Public Function IsMountedByFileDo(holderOrReason As String) As Boolean
        If String.IsNullOrWhiteSpace(holderOrReason) Then Return False
        If IsFileDoHolder(holderOrReason) Then Return True
        Return holderOrReason.IndexOf(MountedByFileDoMarker, StringComparison.OrdinalIgnoreCase) >= 0
    End Function

    ''' <summary>A worker reason in plain localized words where the failure is known; any
    ''' unrecognized reason is returned as the worker worded it (see <see cref="UnavailableText"/>).</summary>
    Public Function PlainReason(reason As String) As String
        If String.IsNullOrEmpty(reason) Then Return ""
        If IsMountedByFileDo(reason) Then
            Dim start As Integer = reason.IndexOf(MountedByFileDoMarker, StringComparison.OrdinalIgnoreCase) + MountedByFileDoMarker.Length
            Dim rest As String = reason.Substring(start).TrimStart()
            Dim drive As String = ""
            If rest.StartsWith("at ", StringComparison.OrdinalIgnoreCase) Then
                Dim endAt As Integer = rest.IndexOfAny({";"c, " "c}, 3)
                drive = rest.Substring(3, If(endAt < 0, rest.Length, endAt) - 3).Trim().TrimEnd("."c)
            End If
            Return If(drive.Length > 0,
                Localization.TF("Диск уже смонтирован в FileDO как {0}. Размонтируйте его в менеджере дисков FileDO и повторите.", drive),
                Localization.T("Диск уже смонтирован в FileDO. Размонтируйте его в менеджере дисков FileDO и повторите."))
        End If
        If ContainsAny(reason, "checking bundled FileDO", "disk sharing is starting") Then
            Return Localization.T("Идёт проверка встроенного FileDO.. Подождите несколько секунд и нажмите «Повторить».")
        End If
        If ContainsAny(reason, "bundled FileDO predates disk sharing", "bundled FileDO lacks disk-sharing metadata") Then
            Return Localization.T("Встроенный FileDO устарел и не поддерживает раздачу дисков. Обновите программу.")
        End If
        If ContainsAny(reason, "install the optional FileDO component", "bundled FileDO is missing") Then
            Return Localization.T("Встроенный компонент FileDO не установлен. Установите его вместе с программой.")
        End If
        If ContainsAny(reason, "bundled FileDO checksum is missing", "invalid bundled FileDO checksum", "bundled FileDO SHA-256 mismatch", "bundled FileDO path contains a reparse point", "invalid bundled FileDO file") Then
            Return Localization.T("Проверка целостности встроенного FileDO не пройдена. Переустановите программу.")
        End If
        If ContainsAny(reason, "service FileDO must be inside its Program Files installation") Then
            Return Localization.T("В режиме службы встроенный FileDO должен находиться в папке Program Files.")
        End If
        If ContainsAny(reason, "disk sharing requires a LocalSystem holder", "machine autostart storage requires") Then
            Return Localization.T("В режиме службы для подключения дисков нужна учётная запись LocalSystem, а не LocalService.")
        End If
        If IsStateAccessErrorText(reason) Then
            Return Localization.T("Нет доступа к служебной папке дисков FileDO (осталась от другого режима работы).")
        End If
        If ContainsAny(reason, "bundled FileDO could not be started") Then
            Return Localization.T("Не удалось запустить встроенный FileDO.")
        End If
        If ContainsAny(reason, "FileDO operation did not finish", "deadline exceeded", "context deadline") Then
            Return Localization.T("Встроенный FileDO не ответил вовремя. Нажмите «Повторить».")
        End If
        If ContainsAny(reason, "invalid FileDO event stream", "unsupported FileDO event schema", "multiple FileDO result events", "FileDO exited unexpectedly", "FileDO did not report") Then
            Return Localization.T("Встроенный FileDO завершился с ошибкой при проверке. Нажмите «Повторить».")
        End If
        Return reason
    End Function

    Public Async Function SendAsync(request As WorkerRequest, Optional pipeName As String = WorkerIpc.PipeName) As Task(Of WorkerResponse)
        request.owner = "filedo"
        Try
            Dim timeout As Integer = If(request.type = "disk-list" OrElse request.type = "disk-status", 5000, 120000)
            Dim response As WorkerResponse = Await Task.Run(Function() WorkerIpc.Send(request, timeout, pipeName))
            If Not String.IsNullOrEmpty(request.password) Then
                If response.Error IsNot Nothing Then response.Error = response.Error.Replace(request.password, "[redacted]", StringComparison.Ordinal)
                If response.Disk?.ErrorMessage IsNot Nothing Then response.Disk.ErrorMessage = response.Disk.ErrorMessage.Replace(request.password, "[redacted]", StringComparison.Ordinal)
            End If
            Return response
        Finally
            request.password = Nothing
        End Try
    End Function

    ''' <summary>The disk records of a successful <c>disk-list</c> answer. The worker OMITS an empty
    ''' <c>disks</c> member (<c>omitempty</c> on its response type), so an ABSENT list on an
    ''' <c>ok:true</c> schema-2 answer is an empty list - zero shared disks - and never a failure:
    ''' reading it as one made the Disks window throw "Missing disk list." for a user with no disk
    ''' shared yet, and left the drive aliases and the main window's snapshot stale. Nothing only
    ''' for an answer that is not an <c>ok:true</c> schema-2 one (nothing to read there; the caller
    ''' has refused or skipped it). The 1024-record bound and the schema-2 requirement are
    ''' enforced where the answer is parsed (<see cref="WorkerIpc.ParseResponse"/>).</summary>
    Public Function DisksOf(response As WorkerResponse) As List(Of SharedDisk)
        If response Is Nothing OrElse Not response.Ok OrElse response.SchemaVersion <> 2 Then Return Nothing
        Return If(response.Disks, New List(Of SharedDisk)())
    End Function

    Public Sub RequireSuccess(response As WorkerResponse)
        If response Is Nothing OrElse Not response.Ok Then
            Throw New DiskOperationRefusedException(SafeError(If(response?.Error, "")))
        End If
    End Sub

    Public Function FailureText(problem As Exception) As String
        Dim refused As DiskOperationRefusedException = TryCast(problem, DiskOperationRefusedException)
        If refused IsNot Nothing AndAlso refused.Reason.Length > 0 Then Return PlainReason(refused.Reason)
        Dim version As WorkerVersionRefusedException = TryCast(problem, WorkerVersionRefusedException)
        If version IsNot Nothing Then Return ShareController.RefusalMessage(version)
        Dim exchange As WorkerExchangeException = TryCast(problem, WorkerExchangeException)
        If exchange IsNot Nothing Then Return ShareController.ProblemMessage(exchange.Problem)
        Return Localization.T("Проверьте состояние диска в FileDO, доступ к файлу и работу сервера, затем обновите список и повторите.")
    End Function
End Module

Public NotInheritable Class DiskOperationRefusedException
    Inherits Exception
    Public ReadOnly Property Reason As String
    Public Sub New(reason As String)
        MyBase.New("The worker refused a disk operation.")
        Me.Reason = reason
    End Sub
End Class
