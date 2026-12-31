Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>W1 «Подключение телефона» (structure/sm-folders.md section 2).</summary>
Friend NotInheritable Class PhonePage

    Private Const Mask As String = "••••••••"                 ' the password is never drawn

    Private Sub New()
    End Sub

    Friend Shared Function Node(ctx As ManagerPageContext) As PageNode
        Return New PageNode("phone", Localization.T("Подключение телефона"), "device.phone") With {
            .IdentityInk = "settingsNavFileManager",
            .Purpose = Localization.T("Всё, что нужно телефону, чтобы подключиться: адрес, логин, пароль, код и QR-код. Здесь же принимается код, показанный телефоном."),
            .Part = "sharing",
            .HelpId = "share-main.phone",
            .Keywords = New String() {Localization.T("телефон"), Localization.T("код"), "QR", Localization.T("пароль"),
                                      Localization.T("логин"), Localization.T("адрес"), "fmscfg", Localization.T("камера")},
            .Availability = Function() If(Not ctx.ServerFeaturesOn, Availability.Absent,
                                          If(ctx.WorkerAvailable, Availability.Ready,
                                             Availability.Broken(ShareText.ServerEnableUnavailable(), Nothing))),
            .Content = Function() Build(ctx)}
    End Function

    Private Shared Function Build(ctx As ManagerPageContext) As SettingsPage
        Dim createCode As New KitCommand("phone.code.create", Localization.T("Создать код подключения"),
            Async Function(c)
                Dim r As PhoneCodeResult = Await ctx.PhoneCode.BuildAsync(ctx.LastStatus, ctx.Folders.Rows, c.Session.Cancel)
                If Not String.IsNullOrEmpty(r.Text) Then
                    c.Session.Notify(r.Text, If(r.Ok, Tone.Ok, Tone.Warning))
                End If
                Await c.Session.RefreshAsync()
            End Function) With {
            .Glyph = "action.show-code", .Rank = CommandRank.Primary,
            .CanRun = Function(c) ctx.ServerRuns AndAlso ctx.Folders.AnyServed AndAlso ctx.PhoneCheck.Finished,
            .DisabledReason = Function(c) CreateCodeDisabledReason(ctx)}

        Return New SettingsPage With {
            .ShowRowCounts = False,
            .Refresh = Function(ct) ctx.RefreshPhoneAsync(ct),
            .Subscribe = Function(changed) ctx.OnFoldersChanged(changed),
            .Groups = New SettingGroup() {AccessGroup(ctx), CodeGroup(ctx, createCode), IntakeGroup(ctx)}}
    End Function

    ''' <summary>Reason shown on <c>phone.code.create</c> while disabled; Nothing when runnable.</summary>
    Private Shared Function CreateCodeDisabledReason(ctx As ManagerPageContext) As String
        If Not ctx.Folders.StatusRead Then Return ShareServing.WaitText()
        If Not ctx.Folders.AnyServed Then Return Localization.T("Нет раздаваемых папок.")
        If Not ctx.ServerRuns Then Return Localization.T("Раздача выключена")
        If Not ctx.PhoneCheck.Finished Then
            Dim hint As String = ctx.PhoneCheck.Hint()
            Return If(Not String.IsNullOrEmpty(hint), hint,
                      Localization.T("Проверка доступа не завершена - код и файл не выдаются. Нажмите «Проверить доступ снова»."))
        End If
        Return Nothing
    End Function

    ' ---- group «Доступ с телефона» -------------------------------------------------------------------------

    Private Shared Function AccessGroup(ctx As ManagerPageContext) As SettingGroup
        Dim s As Func(Of WorkerStatus) = Function() ctx.LastStatus
        Dim lanLimited As Func(Of Boolean) = Function() ctx.PhoneCode.ServerLanOnly.Invoke()
        Return New SettingGroup("access", Localization.T("Доступ с телефона")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {
                Address("phone.access.internet", Localization.T("Через интернет"),
                        Localization.T("Адрес для телефона вне вашей сети Wi-Fi. Обычно для него нужен проброс порта на роутере: страница «Доступ из интернета»."),
                        Function() If(lanLimited(), "-", PhoneAccessValues.InternetDisplay(s())),
                        Function() PhoneAccessValues.InternetAddress(s()),
                        Function() Not lanLimited() AndAlso PhoneAccessValues.InternetIsAddress(s()), ctx,
                        helpAnchor:="internet-access"),
                Address("phone.access.lan", Localization.T("Дома (Wi-Fi)"),
                        Localization.T("Адрес для телефона в той же сети Wi-Fi. Работает без настройки роутера."),
                        Function() DashIfEmpty(PhoneAccessValues.LanAddress(s())),
                        Function() PhoneAccessValues.LanAddress(s()),
                        Function() ctx.ServerRuns AndAlso PhoneAccessValues.LanAddress(s()).Length > 0, ctx),
                Address("phone.access.ipv6", "IPv6",
                        Localization.T("Работает там, где провайдер телефона поддерживает IPv6."),
                        Function() DashIfEmpty(PhoneAccessValues.Ipv6(s())),
                        Function() PhoneAccessValues.Ipv6(s()),
                        Function() PhoneAccessValues.Ipv6(s()).Length > 0, ctx,
                        visible:=Function() PhoneAccessValues.Ipv6(s()).Length > 0 AndAlso PhoneAccessValues.Ipv6(s()) <> "-"),
                Address("phone.access.fingerprint", Localization.T("Ключ узла"),
                        Localization.T("Отпечаток ключа этого ПК. Телефон запоминает его при первом подключении и предупредит, если он изменится."),
                        Function() DashIfEmpty(PhoneAccessValues.Fingerprint(s())),
                        Function() PhoneAccessValues.Fingerprint(s()),
                        Function() PhoneAccessValues.Fingerprint(s()).Length > 0, ctx),
                Address("phone.access.login", Localization.T("Логин"),
                        Localization.T("Имя пользователя для подключения телефона."),
                        Function() DashIfEmpty(PhoneAccessValues.Login(s())),
                        Function() PhoneAccessValues.Login(s()),
                        Function() ctx.ServerRuns AndAlso PhoneAccessValues.Login(s()).Length > 0, ctx),
                New InfoSetting("phone.access.password", Localization.T("Пароль")) With {
                    .Description = Localization.T("Пароль для подключения телефона. Он не показывается на экране; кнопка «Копировать» кладёт его в буфер обмена, откуда Windows его не сохраняет в историю."),
                    .Value = Function() Mask,
                    .Command = New KitCommand("phone.access.password.copy", Localization.T("Копировать"),
                        Function(c)
                            CopyNotice(c, ctx.CopySecret(PhoneAccessValues.PasswordForCopy(s())))
                            Return Task.CompletedTask
                        End Function) With {
                        .Glyph = "action.copy",
                        .CanRun = Function(c) PhoneAccessValues.HasPassword(s())}}}}
    End Function

    Private Shared Function Address(id As String, caption As String, description As String,
                                    displayValue As Func(Of String), copyValue As Func(Of String),
                                    canCopy As Func(Of Boolean), ctx As ManagerPageContext,
                                    Optional visible As Func(Of Boolean) = Nothing,
                                    Optional helpAnchor As String = Nothing) As InfoSetting
        Return New InfoSetting(id, caption) With {
            .Description = description,
            .HelpAnchor = helpAnchor,
            .Value = displayValue, .IsData = True,
            .VisibleWhen = visible,
            .Command = New KitCommand(id & ".copy", Localization.T("Копировать"),
                Function(c)
                    CopyNotice(c, ctx.CopyPlain(copyValue()))
                    Return Task.CompletedTask
                End Function) With {.Glyph = "action.copy", .CanRun = Function(c) canCopy()}}
    End Function

    Private Shared Function DashIfEmpty(text As String) As String
        Return If(String.IsNullOrEmpty(text), "-", text)
    End Function

    Private Shared Sub CopyNotice(c As CommandContext, ok As Boolean)
        If ok Then
            c.Session.Notify(Localization.T("Скопировано в буфер."), Tone.Ok)
        Else
            c.Session.Notify(Localization.T("Не удалось скопировать в буфер обмена"), Tone.Danger)
        End If
    End Sub

    ' ---- group «Код и QR для телефона» ---------------------------------------------------------------------

    Private Shared Function CodeGroup(ctx As ManagerPageContext, createCode As KitCommand) As SettingGroup
        Dim code As Func(Of PhoneCode) = Function() ctx.PhoneCode.Last
        Dim recheck As New KitCommand("phone.code.recheck", Localization.T("Проверить доступ снова"),
            Async Function(c)
                Await ctx.PhoneCheck.RetryAsync(ctx.Folders.Rows, ctx.LastStatus, c.Session.Cancel)
                Await c.Session.RefreshAsync()
            End Function) With {
            .Availability = Function() If(ctx.PhoneCheck.Finished, Availability.Absent, Availability.Ready)}
        Dim qr As New CustomValueSetting(Of QrCodeImage)("phone.code.qr", Localization.T("QR-код")) With {
            .Description = QrDescription(ctx),
            .HelpAnchor = "package-wizard",
            .VisibleWhen = Function() code() IsNot Nothing,
            .Create = Function(slot)
                          Dim img As New System.Windows.Controls.Image With {.Width = 200, .Height = 200}
                          System.Windows.Media.RenderOptions.SetBitmapScalingMode(img, System.Windows.Media.BitmapScalingMode.NearestNeighbor)
                          System.Windows.Automation.AutomationProperties.SetName(img, Localization.T("QR-код"))
                          Dim draw As Action = Sub()
                                                   Dim src As System.Windows.Media.ImageSource = ToBitmap(slot.Value)
                                                   img.Source = src
                                                   img.Visibility = If(src Is Nothing, System.Windows.Visibility.Collapsed, System.Windows.Visibility.Visible)
                                               End Sub
                          AddHandler slot.Changed, Sub(s, e) draw()
                          draw()
                          Return img
                      End Function,
            .Scenes = New ProbeSceneSpec() {New ProbeSceneSpec("empty", Nothing),
                                            New ProbeSceneSpec("drawn", Nothing)},
            .Command = New KitCommand("phone.code.qr.zoom", Localization.T("Увеличить"),
                Function(c)
                    Dim cur As PhoneCode = code()
                    If cur IsNot Nothing AndAlso cur.Qr IsNot Nothing Then
                        ctx.ShowQrZoom(c.Session.OwnerHandle, cur.Qr, PhoneCodeFiles.SuggestedName(ctx.Folders.Rows))
                    End If
                    Return Task.CompletedTask
                End Function) With {.CanRun = Function(c) code() IsNot Nothing AndAlso code().Qr IsNot Nothing AndAlso Not code().TooBigForQr}}
        ' A row copies Description on every refresh, after it read the value: the access check ends after the page is built.
        qr.Read = Function()
                      qr.Description = QrDescription(ctx)
                      Return If(code() Is Nothing, Nothing, code().Qr)
                  End Function
        Return New SettingGroup("code", Localization.T("Код и QR для телефона")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {
                New InfoSetting("phone.code.folders", Localization.T("Папки в коде")) With {
                    .Description = Localization.T("В код входят папки, отмеченные на странице «Папки». Параметры каждой папки (PIN, фильтры, запись) берутся из её настроек."),
                    .HelpAnchor = "package-wizard",
                    .Value = Function() If(ctx.Folders.ServedCount = 0, Localization.T("Нет раздаваемых папок."),
                                           Localization.TF("Все раздаваемые папки: {0}.", ctx.Folders.ServedCount)),
                    .Command = New KitCommand("phone.code.folders.open", Localization.T("Папки.."),
                        Function(c)
                            c.Session.Navigate("folders", Nothing)
                            Return Task.CompletedTask
                        End Function)},
                New BoolSetting("phone.code.lanonly", Localization.T("Не включать адрес из интернета в этот код")) With {
                    .Description = Localization.T("Относится только к этому коду: телефон будет подключаться по локальной сети. Сам сервер это не выключает - доступ из интернета для всей раздачи закрывается отдельно: Настройки - «Сеть и Wi-Fi»."),
                    .HelpAnchor = "package-wizard",
                    .Read = Function() ctx.PhoneCode.LanOnly OrElse ctx.PhoneCode.ServerLanOnly.Invoke(),
                    .Write = Sub(v) ctx.PhoneCode.LanOnly = v,
                    .EnabledWhen = Function() Not ctx.PhoneCode.ServerLanOnly.Invoke(),
                    .DisabledReason = Function() Localization.T("Сервер ограничен локальной сетью: адрес из интернета в код не включается.")},
                New BoolSetting("phone.code.nopassword", Localization.T("Не включать пароль в файл/QR")) With {
                    .Description = Localization.T("Пароль не попадёт в файл/QR - передайте его отдельно. Примет ли телефон код без пароля, зависит от версии приложения."),
                    .HelpAnchor = "package-wizard",
                    .Read = Function() ctx.PhoneCode.NoPassword,
                    .Write = Sub(v) ctx.PhoneCode.NoPassword = v},
                New ActionSetting("phone.code.create.row", Localization.T("Код подключения")) With {
                    .HelpAnchor = "package-wizard",
                    .Commands = New KitCommand() {createCode, recheck}},
                qr,
                New ActionSetting("phone.code.file", Localization.T("Файл .fmscfg")) With {
                    .Description = Localization.T("Файл с теми же данными, что в QR-коде. Откройте его в приложении для Android."),
                    .HelpAnchor = "package-wizard",
                    .EnabledWhen = Function() code() IsNot Nothing,
                    .Commands = New KitCommand() {
                        New KitCommand("phone.code.file.save", Localization.T("Сохранить файл .fmscfg.."),
                            Function(c) ctx.SaveCodeFileAsync(c.Session, code())) With {.Glyph = "action.save"}}},
                New ActionSetting("phone.code.mail", Localization.T("Отправка по почте")) With {
                    .Description = Localization.T("Откроет почтовую программу с файлом .fmscfg во вложении. Файл открывает доступ к папкам: не пересылайте его и удалите после импорта."),
                    .HelpAnchor = "package-wizard",
                    .EnabledWhen = Function() code() IsNot Nothing,
                    .Commands = New KitCommand() {
                        New KitCommand("phone.code.mail.send", Localization.T("Отправить по почте.."),
                            Function(c)
                                Dim refusal As String = PhoneCodeFiles.Mail(code())
                                If refusal IsNot Nothing Then c.Session.Notify(refusal, Tone.Danger)
                                Return Task.CompletedTask
                            End Function) With {.Glyph = "action.email"}}}}}
    End Function

    Private Shared Function QrDescription(ctx As ManagerPageContext) As String
        Dim code As PhoneCode = ctx.PhoneCode.Last
        If Not ctx.PhoneCheck.Finished Then
            Dim hint As String = ctx.PhoneCheck.Hint()   ' "checking" while the scan runs
            Return If(Not String.IsNullOrEmpty(hint), hint,
                      Localization.T("Проверка доступа не завершена - код и файл не выдаются. Нажмите «Проверить доступ снова»."))
        End If
        If code Is Nothing Then Return Localization.T("Код ещё не создан.")
        If code.TooBigForQr Then Return Localization.T("Код слишком большой для QR - сохраните файл .fmscfg и передайте его.")
        Return If(code.PasswordIncluded,
                  Localization.T("QR-код и файл .fmscfg содержат пароль (и PIN, если он задан) - храните и передавайте их как ключ."),
                  Localization.T("QR-код и файл .fmscfg открывают доступ к папкам (и содержат PIN, если он задан) - храните и передавайте их как ключ."))
    End Function

    ' ---- group «Код с телефона» -----------------------------------------------------------------------------

    Private Shared Function IntakeGroup(ctx As ManagerPageContext) As SettingGroup
        Dim intake As PhoneIntakeFlow = ctx.Intake
        Return New SettingGroup("intake", Localization.T("Код с телефона")) With {
            .InitiallyOpen = ctx.PhoneIntakeInitiallyOpen,
            .Commands = New KitCommand() {
                New KitCommand("phone.intake.send", Localization.T("Передать"),
                    Async Function(c)
                        Dim outcome As IntakeOutcome = Await intake.SendPendingAsync()
                        c.Session.Notify(outcome.Text, ToneOf(outcome.Tone))
                        Await c.Session.RefreshAsync()
                    End Function) With {.CanRun = Function(c) intake.HasPending AndAlso Not intake.IsBusy}},
            .Rows = New SettingBase() {
                New SecretSetting("phone.intake.code", Localization.T("Код подключения")) With {
                    .Description = Localization.TF("Вставьте код, показанный телефоном. Код добавит папку телефона в список ресурсов {0} на этом компьютере.", ProductNames.Compact),
                    .HelpAnchor = "phone-code-intake",
                    .HasValue = Function() intake.HasPending,
                    .Write = Sub(v) intake.SetPending(intake.FromText(v)),
                    .Clear = Sub() intake.ClearPending()},
                New ActionSetting("phone.intake.file", Localization.T("Открыть файл..")) With {
                    .Description = Localization.T("Файл настроек или снимок экрана с QR-кодом телефона."),
                    .HelpAnchor = "phone-code-intake",
                    .Commands = New KitCommand() {
                        New KitCommand("phone.intake.file.open", Localization.T("Открыть файл.."),
                            Function(c) ctx.PickIntakeFileAsync(c.Session)) With {.Glyph = "action.choose-file"}}},
                New ActionSetting("phone.intake.clipboard", Localization.T("Из буфера..")) With {
                    .Description = Localization.T("Берёт код или снимок QR-кода из буфера обмена."),
                    .HelpAnchor = "phone-code-intake",
                    .Commands = New KitCommand() {
                        New KitCommand("phone.intake.clipboard.read", Localization.T("Из буфера.."),
                            Async Function(c)
                                intake.SetPending(Await intake.FromClipboardAsync())
                                Await c.Session.RefreshAsync()
                            End Function) With {.Glyph = "action.paste"}}},
                New ActionSetting("phone.intake.camera", Localization.T("Сканировать камерой..")) With {
                    .Description = Localization.T("Камера этого ПК считывает QR-код с экрана телефона."),
                    .HelpAnchor = "camera-scan",
                    .EnabledWhen = Function() intake.CameraAvailable,
                    .DisabledReason = Function() Localization.T("Камера недоступна"),
                    .Commands = New KitCommand() {
                        New KitCommand("phone.intake.camera.scan", Localization.T("Сканировать камерой.."),
                            Async Function(c)
                                Dim text As String = CameraScan.Show(c.Session.OwnerHandle)
                                If text IsNot Nothing Then
                                    intake.SetPending(intake.FromText(text))
                                    Await c.Session.RefreshAsync()
                                End If
                            End Function)}},
                New StateSetting("phone.intake.state", Localization.T("Состояние")) With {
                    .HelpAnchor = "phone-code-intake",
                    .Text = Function() intake.StateText,
                    .Tone = Function() ToneOf(intake.StateTone),
                    .Busy = Function() intake.IsBusy}}}
    End Function

    Friend Shared Function ToneOf(name As String) As Tone
        Select Case name
            Case "Success" : Return Tone.Ok
            Case "Warning" : Return Tone.Warning
            Case "Danger" : Return Tone.Danger
            Case Else : Return Tone.Neutral
        End Select
    End Function

    ''' <summary>PNG bytes -> a frozen picture; Nothing while no code exists. Not a control type.</summary>
    Private Shared Function ToBitmap(q As QrCodeImage) As System.Windows.Media.ImageSource
        If q Is Nothing OrElse q.Png Is Nothing OrElse q.Png.Length = 0 Then Return Nothing
        Dim bmp As New System.Windows.Media.Imaging.BitmapImage()
        Using ms As New IO.MemoryStream(q.Png)
            bmp.BeginInit()
            bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad
            bmp.StreamSource = ms
            bmp.EndInit()
        End Using
        bmp.Freeze()
        Return bmp
    End Function

End Class
