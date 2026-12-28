Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>The code the builder made: the JSON of the .fmscfg and its QR (ticket FMSWIN-0400, part 11-E1). Holds a credential
''' (the password unless <see cref="PasswordIncluded"/> is false) - never logged, never stored.</summary>
Friend NotInheritable Class PhoneCode
    Friend ReadOnly Property Json As String
    ''' <summary>Nothing when the payload does not fit a QR (<see cref="TooBigForQr"/>) or the picture could not be made.</summary>
    Friend ReadOnly Property Qr As QrCodeImage
    Friend ReadOnly Property TooBigForQr As Boolean
    Friend ReadOnly Property PasswordIncluded As Boolean
    Friend ReadOnly Property CreatedAt As DateTime

    Friend Sub New(json As String, qr As QrCodeImage, tooBigForQr As Boolean, passwordIncluded As Boolean, createdAt As DateTime)
        Me.Json = If(json, "")
        Me.Qr = qr
        Me.TooBigForQr = tooBigForQr
        Me.PasswordIncluded = passwordIncluded
        Me.CreatedAt = createdAt
    End Sub
End Class

''' <summary>Why no code was made.</summary>
Friend Enum PhoneCodeRefusal
    None = 0
    ''' <summary>No folder is ticked, or none of them is a root the worker serves.</summary>
    NoFolder = 1
    ''' <summary>The worker's key fingerprint is not a valid one.</summary>
    BadFingerprint = 2
    ''' <summary>There is no address to put in the code, or the worker is not serving.</summary>
    NoAddress = 3
End Enum

''' <summary>The folders a code covers: the worker's own roots that match the rows, and the parameters each carries.</summary>
Friend NotInheritable Class PhoneCodeSelection
    ''' <summary>The worker roots the code covers, in row order.</summary>
    Friend ReadOnly Property Selected As New List(Of ShareFolder)()
    ''' <summary>The parameters of each covered folder, keyed by host path (the label already normalised).</summary>
    Friend ReadOnly Property PerRoot As New Dictionary(Of String, ShareRootParams)(StringComparer.OrdinalIgnoreCase)
    ''' <summary>The host path of every row asked for, also of a row the worker has no root for.</summary>
    Friend ReadOnly Property RequestedPaths As New List(Of String)()
End Class

''' <summary>What one build answered: the code, or the refusal and its sentence.</summary>
Friend NotInheritable Class PhoneCodeResult
    ''' <summary>Nothing on a refusal.</summary>
    Friend Property Code As PhoneCode
    Friend ReadOnly Property Ok As Boolean
        Get
            Return Code IsNot Nothing
        End Get
    End Property
    Friend Property Refusal As PhoneCodeRefusal = PhoneCodeRefusal.None
    ''' <summary>The sentence for the status line: the refusal; with a code, "too big for a QR", else (no password) the
    ''' "password not included" sentence, else "". Never holds a secret.</summary>
    Friend Property Text As String = ""
    Friend Property Selection As New PhoneCodeSelection()
End Class

''' <summary>
''' Builds the phone connection code (.fmscfg and QR) from the served folders and two switches (ticket FMSWIN-0400, part 11-E1;
''' the bodies of the old package wizard's <c>Rebuild</c>, <c>ProducerExport</c> and the QR rule, moved). The folders come in as
''' rows with their own parameters: the old wizard passes the rows of its grid (with the per-code overrides), a kit page passes
''' the served rows of <see cref="FolderListSource"/> (no overrides). The two switches are not stored. No window type here.
''' </summary>
Friend NotInheritable Class PhoneCodeBuilder

    ''' <summary>Leave the internet address out of this code (the code of this window only; not stored).</summary>
    Friend Property LanOnly As Boolean

    ''' <summary>True under the server-wide "LAN only" setting: the server refuses outside clients, so no code carries an
    ''' internet address. Read on every call, the network page may move it.</summary>
    Friend Property ServerLanOnly As Func(Of Boolean) = Function()
                                                            Dim s As New ShareSettings()
                                                            s.Load()
                                                            Return s.LanOnly
                                                        End Function

    ''' <summary>The internet address stays out: asked for this code, or forced by the server.</summary>
    Private Function ExcludesInternet() As Boolean
        Return LanOnly OrElse ServerLanOnly.Invoke()
    End Function

    ''' <summary>Leave the password out of the file and the QR (not stored).</summary>
    Friend Property NoPassword As Boolean

    ''' <summary>The code of the last build that made one; Nothing before the first and after a refusal.</summary>
    Friend Property Last As PhoneCode

    ''' <summary>The rows a code covers, matched with the worker's roots by host path. A row the worker has no root for is skipped;
    ''' each covered folder carries a copy of its parameters (the builder never consumes the caller's), its label blank when it
    ''' equals the folder name.</summary>
    Friend Shared Function SelectFolders(status As WorkerStatus, folders As IEnumerable(Of FolderRow)) As PhoneCodeSelection
        Dim selection As New PhoneCodeSelection()
        If folders Is Nothing Then Return selection
        For Each row As FolderRow In folders
            If row Is Nothing OrElse Not row.Served Then Continue For
            selection.RequestedPaths.Add(row.HostPath)
            Dim rf As ShareFolder = Nothing
            If status IsNot Nothing AndAlso status.Roots IsNot Nothing Then
                For Each x As ShareFolder In status.Roots
                    If String.Equals(If(x.hostPath, ""), row.HostPath, StringComparison.OrdinalIgnoreCase) Then
                        rf = x
                        Exit For
                    End If
                Next
            End If
            If rf Is Nothing Then Continue For
            selection.Selected.Add(rf)
            ' A copy so the caller's live state is not consumed by the builder; normalize the
            ' label default (blank when the user left it as the folder name).
            Dim p As ShareRootParams = If(row.Params, New ShareRootParams()).Clone()
            If p.Label.Trim().Length = 0 OrElse String.Equals(p.Label.Trim(), row.Name, StringComparison.Ordinal) Then p.Label = ""
            If Not selection.PerRoot.ContainsKey(row.HostPath) Then selection.PerRoot.Add(row.HostPath, p)
        Next
        Return selection
    End Function

    ''' <summary>What makes one revision of the code: the access key of the scan, the parameters of each folder and the two
    ''' switches. A new value starts a new revision and voids the payload of the old one (108 H02).</summary>
    Friend Function RevisionKey(selection As PhoneCodeSelection, accessKey As String) As String
        Return If(accessKey, "") & System.Text.Json.JsonSerializer.Serialize(selection.PerRoot) &
               "|lan=" & ExcludesInternet().ToString() & "|password=" & NoPassword.ToString()
    End Function

    ''' <summary>Builds the code for the given rows. Synchronous in body - the build is a string and a picture - and awaitable so a
    ''' page can call it the way it calls its other jobs.</summary>
    Friend Function BuildAsync(status As WorkerStatus, folders As IEnumerable(Of FolderRow), ct As CancellationToken) As Task(Of PhoneCodeResult)
        ct.ThrowIfCancellationRequested()
        Return Task.FromResult(Build(status, folders))
    End Function

    ''' <summary>The body of the old <c>Rebuild</c> up to the access check: refusals return their sentence.</summary>
    Friend Function Build(status As WorkerStatus, folders As IEnumerable(Of FolderRow)) As PhoneCodeResult
        Dim selection As PhoneCodeSelection = SelectFolders(status, folders)
        Dim result As New PhoneCodeResult() With {.Selection = selection}

        If selection.Selected.Count = 0 Then
            Last = Nothing
            result.Refusal = PhoneCodeRefusal.NoFolder
            result.Text = Localization.T("Отметьте хотя бы одну папку.")
            Return result
        End If

        Dim snapshot As New WorkerStatus With {
            .Running = status.Running, .ListenPort = status.ListenPort,
            .Username = status.Username, .Password = status.Password,
            .Fingerprint = status.Fingerprint, .Reachability = status.Reachability,
            .Roots = selection.Selected}

        ' Tickets 148 and 170: the relay port and the tunnel path of the first selected share that has a live outsider
        ' link in the exchange account. Nothing with no agent, no account or no link: the export is then
        ' byte-identical to what it was (ANYWHERE-ACCESS section 8.5).
        Dim config As ShareConfigResult = ShareConfigBuilder.Build(snapshot, includeExternal:=Not ExcludesInternet(),
                                                                   includePassword:=Not NoPassword, perRootParams:=selection.PerRoot,
                                                                   exchange:=ProducerExport(snapshot))
        If config Is Nothing Then
            Last = Nothing
            If ShareConfigBuilder.HasInvalidFingerprint(snapshot) Then
                result.Refusal = PhoneCodeRefusal.BadFingerprint
                result.Text = Localization.T("Отпечаток ключа сервера неверен. Перезапустите общий доступ и повторите попытку.")
            Else
                result.Refusal = PhoneCodeRefusal.NoAddress
                result.Text = Localization.T("Нет доступного адреса для раздачи.")
            End If
            Return result
        End If

        Dim code As New PhoneCode(config.ConfigJson, QrCodeImage.FromPng(config.QrPng), config.QrOverflow, Not NoPassword, DateTime.UtcNow)
        Last = code
        result.Code = code
        If code.TooBigForQr Then
            result.Text = Localization.T("Код слишком большой для QR - сохраните файл .fmscfg и передайте его.")
        ElseIf NoPassword Then
            ' The password itself is never put in a status line (the old wizard's "Пароль (передайте отдельно): {0}" is not moved).
            result.Text = Localization.T("Пароль в код не включён. Скопируйте его кнопкой в группе «Доступ с телефона».")
        End If
        Return result
    End Function

    ''' <summary>The exchange part of an export (tickets 148 and 170), or Nothing: no agent, no account, publication off or no live
    ''' outsider link - then the export is byte-identical to the build before. Never throws - an export must not fail on this.</summary>
    Private Shared Function ProducerExport(status As WorkerStatus) As ExchangeExport
        Try
            Return ExchangeDeviceHost.Current?.Publisher?.ExportFor(status)
        Catch ex As Exception
            AppFileLogger.LogException("Phone code: the exchange part of the export", ex)
            Return Nothing
        End Try
    End Function

End Class
