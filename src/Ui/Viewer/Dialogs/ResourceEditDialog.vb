#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Net
Imports System.Security
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>D5 res_Edit (21-H, structure/v-settings-b.md section 12). The password is write-only: no reveal,
''' never shown, read once through TakeSecret inside Save.</summary>
Friend NotInheritable Class ResourceEditDialog

    Private Sub New()
    End Sub

    Friend Shared Async Function ShowAsync(ctx As ViewerPageContext, session As IPageSession, source As ResourceListSource,
                                           existing As ResourceDescriptor, draft As ResourceDescriptor) As Task
        Dim saved As ResourceDescriptor = Nothing
        Dim spec As EditorDialog = Create(source, existing, draft, Sub(d) saved = d)
        Await session.ShowAsync(spec)
        If saved Is Nothing Then Return
        ' Structure 11.5 item 5: slots naming a resource are dialled afresh; the kit window is modeless,
        ' so the viewer is told at once (R-7).
        ctx?.Host?.ApplyResourceChanges(Array.Empty(Of String)())
        Await session.RefreshAsync()
        If existing Is Nothing AndAlso Not String.IsNullOrEmpty(saved.Id) AndAlso Not session.Cancel.IsCancellationRequested Then
            session.Navigate("resources", saved.Id)
        End If
    End Function

    Friend Shared Function Create(source As ResourceListSource, existing As ResourceDescriptor,
                                  draft As ResourceDescriptor, onSaved As Action(Of ResourceDescriptor),
                                  Optional tester As ResourceTester = Nothing) As EditorDialog
        Dim origin As ResourceDescriptor = If(existing, draft)
        Dim isNew As Boolean = existing Is Nothing
        Dim values As New DraftValues()
        Dim pin As String = If(origin?.PinnedFingerprint, String.Empty)
        Dim initialKind As String = If(origin IsNot Nothing AndAlso origin.Kind <> ResourceKind.Sftp, "smb", "sftp")
        Dim isSftp As Func(Of Boolean) =
            Function()
                Dim currentKind As String = values.Get(Of String)("res_Kind")
                Return Not String.Equals(If(currentKind, initialKind), "smb", StringComparison.Ordinal)
            End Function
        ' A folder that opens only through the exchange server has no address, user or path to type: its device keeps them.
        Dim away As Boolean = existing IsNot Nothing AndAlso existing.NoDirectAddress
        Dim hasAddress As Func(Of Boolean) = Function() isSftp() AndAlso Not away

        Dim kind As New ChoiceSetting("res_Kind", Localization.T("Тип")) With {
            .Choices = Function() New ChoiceItem() {
                New ChoiceItem("sftp", ResourceMessages.KindLabel(ResourceKind.Sftp)),
                New ChoiceItem("smb", ResourceMessages.KindLabel(ResourceKind.Smb))},
            .Read = Function() initialKind,
            .EnabledWhen = Function() isNew,
            .DisabledReason = Function() Localization.T("Тип сохранённого ресурса не меняется: пароль и ключ сервера принадлежат одному типу.")}

        Dim keyValue As New InfoSetting("res_KeyValue", Localization.T("Ключ сервера")) With {
            .IsData = True,
            .Value = Function() ResourceDraftRules.ShowKey(pin),
            .VisibleWhen = isSftp,
            .Command = New KitCommand("res_ForgetKey", Localization.T("Забыть ключ сервера.."),
                Function(c)
                    pin = String.Empty
                    Return c.Session.RefreshAsync()
                End Function) With {
                .Glyph = "action.remove",
                .CanRun = Function(c) pin.Length > 0,
                .Confirm = Function(c) KitAskConvert.ToQuestion(AskSpecs.ForgetServerKey(pin))}}

        Dim hasStoredSecret As Boolean = Not String.IsNullOrEmpty(origin?.SecretHandle)
        Dim password As New SecretSetting("res_Password", Localization.T("Пароль")) With {
            .HasValue = Function() hasStoredSecret,
            .Description = If(hasStoredSecret, Localization.T("Пусто - оставить сохранённый пароль"), Nothing)}

        Dim rows As SettingBase() = {
            kind,
            New TextSetting("res_Name", Localization.T("Название")) With {
                .Description = If(away, Nothing, Localization.T("Если пусто, в списке стоит адрес.")),
                .Read = Function() If(origin?.DisplayName, String.Empty)},
            New InfoSetting("res_Way", Localization.T("Адрес")) With {
                .Value = Function() ResourceMessages.DisplayAddress(origin),
                .VisibleWhen = Function() away},
            New TextSetting("res_Host", Localization.T("Сервер")) With {
                .LtrValue = True,
                .VisibleWhen = hasAddress,
                .Read = Function() If(origin?.Host, String.Empty)},
            New TextSetting("res_Unc", Localization.T("Сетевая папка")) With {
                .LtrValue = True,
                .VisibleWhen = Function() Not isSftp(),
                .Read = Function() If(origin?.RootPath, String.Empty)},
            New NumberSetting("res_Port", Localization.T("Порт")) With {
                .Minimum = 1,
                .Maximum = 65535,
                .Increment = 1,
                .VisibleWhen = hasAddress,
                .Read = Function() If(origin Is Nothing OrElse origin.Port = 0, 22, origin.Port)},
            New TextSetting("res_User", Localization.T("Пользователь")) With {
                .LtrValue = True,
                .VisibleWhen = Function() Not away,
                .Read = Function() If(origin?.UserName, String.Empty)},
            password,
            New TextSetting("res_Folder", Localization.T("Папка на сервере")) With {
                .LtrValue = True,
                .VisibleWhen = hasAddress,
                .Read = Function() If(String.IsNullOrEmpty(origin?.RootPath) OrElse Not isSftp(), "/", origin.RootPath)},
            New BoolSetting("res_ReadOnly", Localization.T("Только чтение (ничего не менять на сервере)")) With {
                .Read = Function() origin IsNot Nothing AndAlso origin.ReadOnlyHint},
            keyValue}

        Dim group As New SettingGroup("resource", String.Empty) With {
            .Collapsible = False,
            .Flow = GroupFlow.OneColumn,
            .Rows = rows}

        Dim build As Func(Of DraftValues, Boolean, ResourceDraftVerdict) =
            Function(v As DraftValues, passwordTyped As Boolean)
                Dim kindValue As String = If(v.Get(Of String)("res_Kind"), initialKind)
                Dim kindEnum As ResourceKind = If(String.Equals(kindValue, "smb", StringComparison.Ordinal), ResourceKind.Smb, ResourceKind.Sftp)
                Dim portVal As Integer = v.Get(Of Integer)("res_Port")
                If portVal = 0 Then portVal = If(origin Is Nothing OrElse origin.Port = 0, 22, origin.Port)
                Return ResourceDraftRules.Build(existing, kindEnum,
                    If(v.Get(Of String)("res_Name"), If(origin?.DisplayName, String.Empty)),
                    If(v.Get(Of String)("res_Host"), If(origin?.Host, String.Empty)),
                    If(v.Get(Of String)("res_Unc"), If(origin?.RootPath, String.Empty)),
                    portVal,
                    If(v.Get(Of String)("res_User"), If(origin?.UserName, String.Empty)),
                    If(v.Get(Of String)("res_Folder"), If(String.IsNullOrEmpty(origin?.RootPath) OrElse kindEnum <> ResourceKind.Sftp, "/", origin.RootPath)),
                    v.Get(Of Boolean)("res_ReadOnly"),
                    keyForgotten:=(pin.Length = 0),
                    passwordTyped:=passwordTyped,
                    currentPin:=pin)
            End Function

        Dim effectiveTester As ResourceTester = If(tester, New ResourceTester(source.Secrets))

        Dim dialogTitle As String = If(isNew, Localization.T("Новый ресурс"), Localization.T("Изменить ресурс"))
        Return New EditorDialog("res_Edit", dialogTitle,
            New SettingGroup() {group},
            Function(v As DraftValues, ct As CancellationToken)
                Dim secure As SecureString = v.TakeSecret("res_Password")
                Dim typed As Boolean = secure IsNot Nothing AndAlso secure.Length > 0
                Dim verdict As ResourceDraftVerdict = build(v, typed)
                If Not verdict.Accepted Then
                    Return Task.FromResult(DraftResult.Refused(verdict.Text, verdict.RowId))
                End If
                Dim plainSecret As String = If(typed, New NetworkCredential(String.Empty, secure).Password, Nothing)
                Dim result As ResourceCommitResult = source.Commit(verdict.Descriptor, plainSecret)
                plainSecret = Nothing
                If Not result.Succeeded Then
                    Return Task.FromResult(DraftResult.Refused(
                        Localization.T("Не удалось сохранить ресурс. Ничего не потеряно: то, что было сохранено раньше, осталось как было"),
                        Nothing))
                End If
                onSaved?.Invoke(verdict.Descriptor)
                Return Task.FromResult(DraftResult.Applied)
            End Function) With {
            .Width = DialogWidth.Medium,
            .HelpSurface = "resource-edit",
            .Draft = values,
            .SaveCaption = Localization.T("Сохранить"),
            .InitialFocus = If(isNew, If(initialKind = "smb", "res_Unc", "res_Host"), "res_Name"),
            .Commands = New EditorCommand() {
                New EditorCommand("res_EditTest", Localization.T("Проверить"),
                    Async Function(s As IEditorSession) As Task
                        Dim verdict As ResourceDraftVerdict = build(s.Values, True)
                        If Not verdict.Accepted Then
                            s.Notify(Localization.T("Сначала заполните адрес."), Tone.Warning)
                            Return
                        End If
                        s.Notify(Localization.T("Проверка.."), Tone.Info)
                        Dim answer As TestVerdict = Await effectiveTester.TestAsync(verdict.Descriptor, Nothing, s.Cancel)
                        If answer Is Nothing Then Return
                        Dim toneVal As Tone = If(answer.Ok, Tone.Ok, If(answer.Warning, Tone.Warning, Tone.Danger))
                        s.Notify(answer.Text, toneVal)
                    End Function) With {.Glyph = "action.test-connection"}}}
    End Function

End Class
#End If
