#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization

' FMSWIN-0393 specs/21 slice 21-A3 (structure 15 item 10, 12.2 and 12.4): the field rules of the resource editor and the
' descriptor it returns, moved verbatim from Resource_Edit_Form (ApplyKind, ShowKey, Confirm). The dialog's Save and the
' facts call this one implementation. Pure: no control, no registry; the password is a flag here, never a value.

''' <summary>What <see cref="ResourceDraftRules.Build"/> came to: the descriptor to save, or the refusal - the id of
''' the row it belongs to and its sentence. A refused draft has no descriptor.</summary>
Friend NotInheritable Class ResourceDraftVerdict

    Friend Sub New(descriptor As ResourceDescriptor, rowId As String, text As String)
        Me.Descriptor = descriptor
        Me.RowId = If(rowId, "")
        Me.Text = If(text, "")
    End Sub

    ''' <summary>The resource as edited (a new Id for a new one), without a credential; Nothing when refused.</summary>
    Friend ReadOnly Property Descriptor As ResourceDescriptor
    ''' <summary>The row the refusal belongs to (<c>res_Unc</c>, <c>res_Host</c>, <c>res_Port</c>, <c>res_Folder</c>,
    ''' <c>res_User</c>, <c>res_Password</c>); empty when the draft is accepted.</summary>
    Friend ReadOnly Property RowId As String
    ''' <summary>The refusal sentence; empty when the draft is accepted.</summary>
    Friend ReadOnly Property Text As String
    Friend ReadOnly Property Accepted As Boolean
        Get
            Return Descriptor IsNot Nothing
        End Get
    End Property

End Class

Friend NotInheritable Class ResourceDraftRules

    Private Sub New()
    End Sub

    ''' <summary>The text of the "server key" row: the pinned fingerprint, else that nothing is remembered yet
    ''' (<c>Resource_Edit_Form.ShowKey</c>).</summary>
    Friend Shared Function ShowKey(pin As String) As String
        Return If(Not String.IsNullOrEmpty(pin), pin, Localization.T("ещё не запомнен: появится при первом подключении"))
    End Function

    ''' <summary>Builds the descriptor of a draft, or refuses it with the sentence of the first wrong row.</summary>
    ''' <param name="source">The resource being changed, Nothing for a new one.</param>
    ''' <param name="kind">Sftp or Smb (an old Unc descriptor is shown as Smb and saved as Smb).</param>
    ''' <param name="host">The SFTP server (Sftp only).</param>
    ''' <param name="unc">The network path (Smb only).</param>
    ''' <param name="folder">The folder on the server (Sftp only); empty means the root.</param>
    ''' <param name="keyForgotten">The person forgot the server key in this editor: the pin is saved empty.</param>
    ''' <param name="passwordTyped">The password box holds something; the password itself never comes here.</param>
    ''' <param name="currentPin">The fingerprint the editor holds right now (the draft's, the saved one, or empty after "Forget
    ''' the key"): when given it is the pin saved for an SFTP resource and <paramref name="keyForgotten"/> is not consulted. Nothing =
    ''' derive it from <paramref name="source"/> and <paramref name="keyForgotten"/>.</param>
    Friend Shared Function Build(source As ResourceDescriptor, kind As ResourceKind,
                                 name As String, host As String, unc As String, port As Integer,
                                 user As String, folder As String, readOnlyHint As Boolean,
                                 keyForgotten As Boolean, passwordTyped As Boolean,
                                 Optional currentPin As String = Nothing) As ResourceDraftVerdict
        Dim isNew As Boolean = source Is Nothing
        Dim userName As String = If(user, "").Trim()
        Dim pin As String = If(currentPin, If(keyForgotten OrElse source Is Nothing, "", If(source.PinnedFingerprint, "")))
        Dim built As New ResourceDescriptor With {
            .Id = If(source IsNot Nothing, source.Id, ResourceImport.NewResourceId()),
            .SecretHandle = If(source IsNot Nothing, source.SecretHandle, ""),
            .ReadOnlyHint = readOnlyHint,
            .UserName = userName,
            .PinnedFingerprint = pin,
            .IncludeSubfolders = If(source IsNot Nothing, source.IncludeSubfolders, Nothing),
            .Endpoints = If(source IsNot Nothing, source.Endpoints, Nothing),
            .LastUsedUtc = If(source IsNot Nothing, source.LastUsedUtc, Nothing)}
        If source IsNot Nothing Then built.AdditionalFields = source.AdditionalFields

        Dim isSmb As Boolean = kind = ResourceKind.Smb OrElse kind = ResourceKind.Unc
        If isSmb Then
            Dim uncPath As String = If(unc, "").Trim()
            If String.IsNullOrEmpty(SmbPathUtil.ExtractUncRoot(uncPath)) Then
                Return Refused("res_Unc", Localization.T("Укажите путь вида \\сервер\папка"))
            End If
            built.Kind = ResourceKind.Smb
            built.RootPath = uncPath
            built.Host = ""
            built.Port = 0
            built.Endpoints = Nothing
            built.PinnedFingerprint = ""
        Else
            Dim hostName As String = If(host, "").Trim()
            If hostName.Length = 0 OrElse hostName.IndexOfAny({" "c, "/"c, "\"c, "@"c}) >= 0 Then
                Return Refused("res_Host", Localization.T("Укажите адрес сервера (имя или IP)"))
            End If
            If port < 1 OrElse port > 65535 Then
                Return Refused("res_Port", Localization.T("Порт - число от 1 до 65535"))
            End If
            Dim folderPath As String = If(folder, "").Trim().Replace("\"c, "/"c)
            If folderPath.Length = 0 Then folderPath = "/"
            If Not folderPath.StartsWith("/", StringComparison.Ordinal) Then folderPath = "/" & folderPath
            If FmsConfigReader.CanonicalVirtualPath(folderPath) Is Nothing Then
                Return Refused("res_Folder", Localization.T("Папка на сервере указана неверно"))
            End If
            built.Kind = ResourceKind.Sftp
            built.Host = hostName
            built.Port = port
            built.RootPath = FmsConfigReader.CanonicalVirtualPath(folderPath)
            ' A different address is a different server until the user says otherwise: the old
            ' alternates would send the credential somewhere the user did not choose.
            If source IsNot Nothing AndAlso (Not String.Equals(source.Host, hostName, StringComparison.OrdinalIgnoreCase) OrElse source.Port <> port) Then
                built.Endpoints = Nothing
            End If
        End If

        If userName.Length = 0 Then
            Return Refused("res_User", Localization.T("Укажите имя пользователя"))
        End If
        If Not passwordTyped AndAlso (isNew OrElse String.IsNullOrEmpty(built.SecretHandle)) Then
            Return Refused("res_Password", Localization.T("Введите пароль"))
        End If
        Dim typedName As String = If(name, "").Trim()
        ' a resource without a direct address has no address to be called by: an emptied name leaves the one it had
        Dim fallbackName As String = If(isSmb, built.RootPath, If(source IsNot Nothing AndAlso source.NoDirectAddress, source.DisplayName, built.Host))
        built.DisplayName = If(typedName.Length > 0, typedName, fallbackName)

        ' Ticket 171: an attached resource stays attached and a link keeps its tunnel, unless the edit moved it elsewhere - then it is the
        ' user's own and the exchange lets go of it (a producer's access never overwrites a typed address).
        If source IsNot Nothing Then
            ResourceOrigin.CarryOver(source, built)
            If ResourceOrigin.PointsElsewhere(source, built) Then ResourceOrigin.Detach(built)
        End If

        Return New ResourceDraftVerdict(built, "", "")
    End Function

    Private Shared Function Refused(rowId As String, text As String) As ResourceDraftVerdict
        Return New ResourceDraftVerdict(Nothing, rowId, text)
    End Function

End Class
#End If
