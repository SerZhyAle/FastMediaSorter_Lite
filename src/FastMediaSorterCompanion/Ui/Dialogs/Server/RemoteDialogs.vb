Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Remote administration dialogs of W3: 9.6 D5 server target editor, 9.12 D1 remote confirm with
''' "do not ask again", browser admin QR D8, and remote pairing code D8. FMSWIN-0393 stage 15-H / FMSWIN-0474.
''' Keeps zero references to local server drivers (RemoteAdminSeparationTests).</summary>
Friend NotInheritable Class RemoteDialogs
    Private Sub New()
    End Sub

    Friend Const TargetId As String = "exchange.remote.target"
    Friend Const ConfirmId As String = "exchange.remote.confirm"
    Friend Const BrowserQrId As String = "exchange.radmin.qr.dialog"
    Friend Const PairingCodeId As String = "exchange.remote.pairing"
    Friend Const TargetForgetConfirmId As String = "exchange.remote.target.forget.confirm"
    Friend Const TargetRemoveConfirmId As String = "exchange.remote.target.remove.confirm"
    Friend Const ConfirmAnswerId As String = "confirm"

    Private Const FixtureBrowserUrl As String = "https://share.example.org:22022/#admin"
    Private Const FixtureFingerprint As String = "A1:B2:C3:D4:E5:F6:07:18:29:3A:4B:5C:6D:7E:8F:90"
    Private Const FixturePairingCode As String = "PAIR-7492-SAMPLE"
    Private Const FixtureLogin As String = "alice"
    Private Const FixtureServerName As String = "Home server"
    Private Const FixtureServerAddress As String = "share.example.org:22022"

    ''' <summary>Captures the outcome of <see cref="ServerTarget"/> after the editor closes.</summary>
    Friend NotInheritable Class TargetHolder
        Friend Property SavedId As String = ""
        Friend Property Removed As Boolean
        Friend Property ForgotCertificate As Boolean
    End Class

    ''' <summary>The localized refusal sentence for one <see cref="ExchangeAdminTargetResult"/>; "" for Saved.</summary>
    Friend Shared Function RefusalSentence(result As ExchangeAdminTargetResult) As String
        Select Case result
            Case ExchangeAdminTargetResult.BadAddress
                Return Localization.T("Адрес должен быть в виде хост:порт, порт от 1 до 65535.")
            Case ExchangeAdminTargetResult.BadName
                Return Localization.T("Название не длиннее 64 знаков и без управляющих символов.")
            Case ExchangeAdminTargetResult.Duplicate
                Return Localization.T("Сервер с таким адресом уже есть в списке.")
            Case ExchangeAdminTargetResult.Full
                Return Localization.T("В списке уже максимальное число серверов.")
            Case ExchangeAdminTargetResult.NotFound
                Return Localization.T("Этого сервера уже нет в списке.")
            Case Else
                Return ""
        End Select
    End Function

    ''' <summary>9.6 D5 «Добавить сервер» / «Изменить сервер».</summary>
    Friend Shared Function ServerTarget(targets As ExchangeAdminTargets, editId As String, holder As TargetHolder,
                                        Optional fixtureEditName As String = Nothing,
                                        Optional fixtureEditAddress As String = Nothing,
                                        Optional fixtureLeafPin As String = Nothing) As EditorDialog
        Dim editing As Boolean = Not String.IsNullOrEmpty(editId)
        Dim readCurrent As Func(Of ExchangeAdminTarget) =
            Function()
                If Not editing OrElse targets Is Nothing Then Return Nothing
                Return targets.Find(editId)
            End Function
        Dim initial As ExchangeAdminTarget = readCurrent()
        Dim initName As String = If(initial IsNot Nothing, initial.Name, If(fixtureEditName, ""))
        Dim initAddress As String = If(initial IsNot Nothing, initial.Address, If(fixtureEditAddress, ""))

        Dim hasPins As Func(Of Boolean) =
            Function()
                If holder IsNot Nothing AndAlso (holder.Removed OrElse holder.ForgotCertificate) Then Return False
                Dim cur As ExchangeAdminTarget = readCurrent()
                If cur IsNot Nothing Then Return cur.LeafPin.Length > 0 OrElse cur.KeyPin.Length > 0
                Return Not String.IsNullOrEmpty(fixtureLeafPin)
            End Function

        Dim formatPins As Func(Of String) =
            Function()
                If holder IsNot Nothing AndAlso (holder.Removed OrElse holder.ForgotCertificate) Then
                    Return Localization.T("Сертификат этого сервера ещё не принят.")
                End If
                Dim cur As ExchangeAdminTarget = readCurrent()
                If cur IsNot Nothing Then
                    If cur.LeafPin.Length = 0 AndAlso cur.KeyPin.Length = 0 Then
                        Return Localization.T("Сертификат этого сервера ещё не принят.")
                    End If
                    If cur.KeyPin.Length > 0 AndAlso Not String.Equals(cur.LeafPin, cur.KeyPin, StringComparison.Ordinal) Then
                        Return Localization.LtrValue(cur.LeafPin) & Environment.NewLine & Localization.LtrValue(cur.KeyPin)
                    End If
                    Return Localization.LtrValue(If(cur.LeafPin.Length > 0, cur.LeafPin, cur.KeyPin))
                End If
                If Not String.IsNullOrEmpty(fixtureLeafPin) Then Return Localization.LtrValue(fixtureLeafPin)
                Return Localization.T("Сертификат этого сервера ещё не принят.")
            End Function

        Dim rows As New List(Of SettingBase) From {
            New TextSetting("remote.target.name", Localization.T("Название:")) With {
                .Read = Function() initName,
                .MaxLength = ExchangeAdminTargets.MaxNameChars,
                .EnabledWhen = Function() holder Is Nothing OrElse Not holder.Removed,
                .Validate = Function(v)
                                Dim t As String = If(v, "").Trim()
                                If t.Length > ExchangeAdminTargets.MaxNameChars Then Return RefusalSentence(ExchangeAdminTargetResult.BadName)
                                For Each ch As Char In t
                                    If Char.IsControl(ch) Then Return RefusalSentence(ExchangeAdminTargetResult.BadName)
                                Next
                                Return Nothing
                            End Function},
            New TextSetting("remote.target.address", Localization.T("Адрес (хост:порт):")) With {
                .Read = Function() initAddress,
                .LtrValue = True,
                .Monospace = True,
                .MaxLength = 260,
                .EnabledWhen = Function() holder Is Nothing OrElse Not holder.Removed,
                .Validate = Function(v)
                                Dim parsed As ExchangeServerAddress = Nothing
                                If Not ExchangeServerAddress.TryParse(v, parsed) Then
                                    Return RefusalSentence(ExchangeAdminTargetResult.BadAddress)
                                End If
                                Return Nothing
                            End Function}}

        If editing Then
            rows.Add(New InfoSetting("remote.target.fingerprint", Localization.T("Отпечаток сертификата сервера:")) With {
                .IsData = True,
                .LtrValue = True,
                .Description = Localization.T("Принятый сертификат сервера (отпечатки):"),
                .Value = formatPins})

            Dim forgetCmd As New KitCommand("remote.target.forget", Localization.T("Забыть принятый сертификат"),
                                            Async Function(c As CommandContext) As Task
                                                If targets Is Nothing Then Return
                                                If targets.ForgetCertificate(editId) Then
                                                    If holder IsNot Nothing Then holder.ForgotCertificate = True
                                                    c.Session.Notify(Localization.T("Принятый сертификат забыт. При следующем входе вы решите заново."), Tone.Ok)
                                                    Await c.Session.RefreshAsync()
                                                Else
                                                    c.Session.Notify(RefusalSentence(ExchangeAdminTargetResult.NotFound), Tone.Warning)
                                                End If
                                            End Function) With {
                .Glyph = "action.refresh",
                .CanRun = Function(c) hasPins(),
                .DisabledReason = Function(c) Localization.T("Сертификат этого сервера ещё не принят."),
                .Confirm = Function(c)
                               Dim cur As ExchangeAdminTarget = readCurrent()
                               Dim n As String = If(cur IsNot Nothing, cur.Name, initName)
                               Dim a As String = If(cur IsNot Nothing, cur.Address, initAddress)
                               Return New QuestionDialog(TargetForgetConfirmId, Localization.T("Изменить сервер"),
                                                         Localization.TF("Забыть принятый сертификат сервера «{0}» ({1})? При следующем входе вас снова спросят о доверии.",
                                                                         n, Localization.LtrValue(a))) With {
                                   .Severity = Tone.Warning,
                                   .Answers = New DialogAnswer() {
                                       New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                                       New DialogAnswer("forget", Localization.T("Забыть"), AnswerRole.Destructive)}}
                           End Function}

            Dim removeCmd As New KitCommand("remote.target.remove", Localization.T("Удалить сервер из списка.."),
                                            Async Function(c As CommandContext) As Task
                                                If targets Is Nothing Then Return
                                                If targets.Remove(editId) Then
                                                    If holder IsNot Nothing Then holder.Removed = True
                                                    c.Session.Notify(Localization.T("Сервер удалён из списка."), Tone.Ok)
                                                    Await c.Session.RefreshAsync()
                                                Else
                                                    c.Session.Notify(RefusalSentence(ExchangeAdminTargetResult.NotFound), Tone.Warning)
                                                End If
                                            End Function) With {
                .Glyph = "action.delete",
                .Rank = CommandRank.Destructive,
                .CanRun = Function(c) holder Is Nothing OrElse Not holder.Removed,
                .Confirm = Function(c)
                               Dim cur As ExchangeAdminTarget = readCurrent()
                               Dim n As String = If(cur IsNot Nothing, cur.Name, initName)
                               Dim a As String = If(cur IsNot Nothing, cur.Address, initAddress)
                               Return New QuestionDialog(TargetRemoveConfirmId, Localization.T("Удалить сервер"),
                                                         Localization.TF("Удалить сервер «{0}» ({1}) из списка? Сам сервер и его данные не изменятся.",
                                                                         n, Localization.LtrValue(a))) With {
                                   .Severity = Tone.Warning,
                                   .Answers = New DialogAnswer() {
                                       New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                                       New DialogAnswer("remove", Localization.T("Удалить"), AnswerRole.Destructive)}}
                           End Function}

            rows.Add(New ActionSetting("remote.target.actions", "") With {
                .Commands = New KitCommand() {forgetCmd, removeCmd}})
        End If

        Dim title As String = If(editing, Localization.T("Изменить сервер"), Localization.T("Добавить сервер"))
        Dim group As New SettingGroup("remote.target.main", String.Empty) With {
            .Collapsible = False,
            .Rows = rows.ToArray()}

        Dim save As Func(Of DraftValues, CancellationToken, Task(Of DraftResult)) =
            Function(d As DraftValues, ct As CancellationToken) As Task(Of DraftResult)
                If holder IsNot Nothing AndAlso holder.Removed Then Return Task.FromResult(DraftResult.Applied)
                If targets Is Nothing Then Return Task.FromResult(DraftResult.Applied)
                Dim enteredName As String = If(d.IsChanged("remote.target.name"), If(d.Get(Of String)("remote.target.name"), ""), initName)
                Dim enteredAddr As String = If(d.IsChanged("remote.target.address"), If(d.Get(Of String)("remote.target.address"), ""), initAddress)
                Dim saved As ExchangeAdminTarget = Nothing
                Dim res As ExchangeAdminTargetResult = If(editing,
                                                          targets.Edit(editId, enteredName, enteredAddr, saved),
                                                          targets.Add(enteredName, enteredAddr, saved))
                If res <> ExchangeAdminTargetResult.Saved Then
                    Dim fieldId As String = If(res = ExchangeAdminTargetResult.BadName, "remote.target.name", "remote.target.address")
                    Return Task.FromResult(DraftResult.Refused(RefusalSentence(res), fieldId))
                End If
                If holder IsNot Nothing AndAlso saved IsNot Nothing Then holder.SavedId = saved.Id
                Return Task.FromResult(DraftResult.Applied)
            End Function

        Return New EditorDialog(TargetId, title, New SettingGroup() {group}, save) With {
            .Draft = New DraftValues(),
            .SaveCaption = Localization.T("Сохранить"),
            .InitialFocus = "remote.target.name",
            .HelpSurface = "exchange-server-settings",
            .HelpAnchor = "share-settings.remote-exchange",
            .Width = DialogWidth.Medium}
    End Function

    ''' <summary>9.12 D1 «Подтвердите действие» with optional "do not ask again" check box and SkipWhen.</summary>
    Friend Shared Function ConfirmQuestion(message As String, confirmCaption As String,
                                           Optional allowSkip As Boolean = True,
                                           Optional skipWhen As Func(Of Boolean) = Nothing) As QuestionDialog
        Dim q As New QuestionDialog(ConfirmId, Localization.T("Подтвердите действие"), If(message, "")) With {
            .Severity = Tone.Warning,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer(ConfirmAnswerId, confirmCaption, AnswerRole.Destructive)},
            .HelpSurface = "exchange-server-settings",
            .HelpAnchor = "share-settings.remote-exchange",
            .Width = DialogWidth.Narrow}
        If allowSkip Then
            q.[Option] = New DialogOption(Localization.T("Больше не спрашивать")) With {.InitialChecked = False}
            If skipWhen IsNot Nothing Then
                q.SkipWhen = skipWhen
                q.SkippedAnswer = ConfirmAnswerId
            End If
        End If
        Return q
    End Function

    ''' <summary>15-H Browser administration QR hand-over (D8, IsSecret = False, ShowQr = True).</summary>
    Friend Shared Function BrowserQr(url As String, fingerprintHex As String) As HandOverDialog
        Return New HandOverDialog(BrowserQrId, Localization.T("Показать QR-код"),
                                  ExchangeAdminText.BrowserTrustNotice(If(fingerprintHex, "")),
                                  Function() If(url, "")) With {
            .IsSecret = False,
            .ShowQr = True,
            .Description = If(String.IsNullOrEmpty(fingerprintHex), Nothing, Localization.LtrValue(fingerprintHex)),
            .CopiedLine = Localization.T("Ссылка скопирована в буфер обмена."),
            .CopyFailedLine = Localization.T("Не удалось скопировать."),
            .HelpSurface = "exchange-server-settings",
            .HelpAnchor = "exchange-admin-browser",
            .Width = DialogWidth.Medium}
    End Function

    ''' <summary>Remote device one-time pairing code hand-over (D8, IsSecret = False, secret-flagged clipboard copy).</summary>
    Friend Shared Function PairingCode(login As String, code As String, expiresAt As String) As HandOverDialog
        Dim desc As String = Localization.T("Введите этот код на новом устройстве вместо пароля. Он одноразовый.")
        If Not String.IsNullOrEmpty(expiresAt) Then
            desc = desc & Environment.NewLine & Localization.TF("Код действует до {0}.", Localization.LtrValue(expiresAt))
        End If
        Return New HandOverDialog(PairingCodeId, Localization.T("Код привязки устройства"),
                                  Localization.TF("Код привязки для «{0}»", Localization.LtrValue(If(login, ""))),
                                  Function() If(code, "")) With {
            .IsSecret = False,
            .ShowQr = False,
            .Warning = Localization.T("Код показывается один раз. После закрытия этого окна его нельзя показать снова."),
            .Description = desc,
            .HandOff = Function(parts)
                           If (parts And HandOffParts.Copy) <> 0 Then
                               If SecureClipboard.SetSecret(If(code, "")) Then
                                   Return New HandOffReport(Localization.T("Код приглашения скопирован в буфер обмена."), Tone.Ok)
                               End If
                               Return New HandOffReport(Localization.T("Не удалось скопировать код в буфер обмена."), Tone.Warning)
                           End If
                           Return Nothing
                       End Function,
            .HelpSurface = "exchange-server-settings",
            .HelpAnchor = "share-settings.remote-exchange",
            .Width = DialogWidth.Medium}
    End Function

    ''' <summary>Dialog scenes registered in W3 for 15-H (M23).</summary>
    Friend Shared Function Scenes(ctx As ManagerPageContext) As DialogScene()
        Dim winId As String = ServerWindowSpec.WindowId
        Return New DialogScene() {
            New DialogScene(TargetId, winId,
                            Function(state)
                                If String.Equals(state, "edit", StringComparison.Ordinal) Then
                                    Return ServerTarget(Nothing, "fixture-id", New TargetHolder(),
                                                        fixtureEditName:=FixtureServerName,
                                                        fixtureEditAddress:=FixtureServerAddress,
                                                        fixtureLeafPin:=FixtureFingerprint)
                                End If
                                Return ServerTarget(Nothing, Nothing, New TargetHolder())
                            End Function) With {.States = New String() {"default", "edit"}},
            New DialogScene(ConfirmId, winId,
                            Function(state) ConfirmQuestion(
                                Localization.TF("Удалить аккаунт «{0}»?", FixtureLogin) & Environment.NewLine &
                                Localization.T("Его устройства, ресурсы и буфер обмена будут удалены с сервера."),
                                Localization.T("Удалить"), allowSkip:=True)) With {.States = New String() {"default"}},
            New DialogScene(BrowserQrId, winId,
                            Function(state) BrowserQr(FixtureBrowserUrl, FixtureFingerprint)) With {.States = New String() {"default"}},
            New DialogScene(PairingCodeId, winId,
                            Function(state) PairingCode(FixtureLogin, FixturePairingCode, "2026-11-25T14:15:00Z")) With {.States = New String() {"default"}},
            New DialogScene(TargetForgetConfirmId, winId,
                            Function(state) New QuestionDialog(TargetForgetConfirmId, Localization.T("Изменить сервер"),
                                                               Localization.TF("Забыть принятый сертификат сервера «{0}» ({1})? При следующем входе вас снова спросят о доверии.",
                                                                               FixtureServerName, Localization.LtrValue(FixtureServerAddress))) With {
                                .Severity = Tone.Warning,
                                .Answers = New DialogAnswer() {
                                    New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                                    New DialogAnswer("forget", Localization.T("Забыть"), AnswerRole.Destructive)}}) With {.States = New String() {"default"}},
            New DialogScene(TargetRemoveConfirmId, winId,
                            Function(state) New QuestionDialog(TargetRemoveConfirmId, Localization.T("Удалить сервер"),
                                                               Localization.TF("Удалить сервер «{0}» ({1}) из списка? Сам сервер и его данные не изменятся.",
                                                                               FixtureServerName, Localization.LtrValue(FixtureServerAddress))) With {
                                .Severity = Tone.Warning,
                                .Answers = New DialogAnswer() {
                                    New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                                    New DialogAnswer("remove", Localization.T("Удалить"), AnswerRole.Destructive)}}) With {.States = New String() {"default"}}}
    End Function
End Class
