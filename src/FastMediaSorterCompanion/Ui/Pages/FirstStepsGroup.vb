Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>structure/sm-shell.md 6: the group "first-steps" of page "overview". Seven static rows (M15); each row's
''' VisibleWhen hides it in a set where its part is absent (table 6.2).</summary>
Friend NotInheritable Class FirstStepsGroup

    Private Sub New()
    End Sub

    Friend Shared Function Build(ctx As ManagerPageContext) As SettingGroup
        Dim f As Func(Of StepFacts) = Function() SnapshotOf(ctx).Current.Steps
        Dim sharingDrawn As Func(Of Boolean) = Function() HasPart(ctx, "sharing")
        Dim serverOn As Func(Of Boolean) = Function() f().ServerFeaturesOn
        Dim isPackaged As Func(Of Boolean) = Function() f().AutostartPackaged
        Dim firstStepsReason As Func(Of CommandContext, String) =
            Function(c) If(f().ServerFeaturesOn, Nothing, Localization.T("Сначала включите функции сервера."))

        Return New SettingGroup("first-steps", Localization.T("Первые шаги")) With {
            .Collapsible = True,
            .ShowRowCount = False,
            .Description = Description(ctx),
            .Summary = Function() Summary(ctx),
            .OpenWhen = Function() OpenWhen(ctx),
            .HeaderCommands = New KitCommand() {HideCommand(ctx)},
            .Rows = New SettingBase() {
                StepRow("step.server-features", Localization.T("Включить функции сервера"),
                        Localization.T("Телефон не видит папки на компьютере, пока общий доступ не включён. Windows один раз запросит подтверждение, чтобы разрешить телефону подключаться к этому компьютеру."),
                        done:=serverOn,
                        visible:=Function() sharingDrawn() AndAlso Not isPackaged(),
                        command:=StepCommand("step-server-features-act", Localization.T("Включить функции сервера.."),
                                             ShellAction.EnableServerFeatures,
                                             visible:=Function() FirstStepsModel.ServerFeaturesCommandIsVisible(f()))),
                StepRow("step.first-folder", Localization.T("Добавить первую папку"),
                        Localization.T("Первая папка, которую телефон сможет открыть на этом компьютере. Без выбранной папки работающий сервер ещё ничего не раздаёт."),
                        done:=Function() f().AnyFolder,
                        visible:=sharingDrawn,
                        command:=StepCommand("step-first-folder-act", Localization.T("Добавить папку.."),
                                             ShellAction.AddFolder, serverOn, firstStepsReason)),
                StepRow("step.connect-phone", Localization.T("Подключить телефон"),
                        Localization.T("Откройте QR-код и отсканируйте его телефоном."),
                        done:=Function() f().AnyConnectionSeen,
                        visible:=sharingDrawn,
                        command:=StepCommand("step-connect-phone-act", Localization.T("QR-код для телефона"),
                                             ShellAction.ConnectPhone, serverOn, firstStepsReason)),
                StepRow("step.autostart", Localization.T("Запускать при входе в Windows"),
                        If(isPackaged(),
                           Localization.T("Автозапуск установленной версии из Store управляется в настройках Windows."),
                           Localization.T("Без автозапуска программу запускаете вы.")),
                        done:=Function() FirstStepsModel.AutostartIsDone(f()),
                        visible:=Function() True,
                        command:=StepCommand("step-autostart-act", Localization.T("Включить запуск при входе"),
                                             ShellAction.EnableAutostart,
                                             enabled:=Function() Not isPackaged(),
                                             reason:=Function(c) If(isPackaged(), Localization.T("Автозапуск установленной версии из Store управляется в настройках Windows."), Nothing),
                                             visible:=Function() FirstStepsModel.AutostartCommandIsVisible(f()))),
                StepRow("step.first-operation", Localization.T("Создать первую операцию по расписанию"),
                        Localization.T("Программа копирует, перемещает, удаляет и архивирует файлы по расписанию, пока работает в вашем сеансе входа."),
                        done:=Function() f().AnyOperation,
                        visible:=Function() HasPart(ctx, "scheduling"),
                        command:=StepCommand("step-first-operation-act", Localization.T("Создать операцию.."),
                                             ShellAction.AddScheduledOperation)),
                StepRow("step.exchange-account", Localization.T("Связать с моими устройствами"),
                        Localization.T("Связывает этот компьютер с вашими устройствами по QR-коду или файлу связки, без ввода пароля."),
                        done:=Function() f().AccountStored,
                        visible:=Function() HasPart(ctx, "exchange-account"),
                        command:=New KitCommand("step-exchange-account-act",
                                                ExternalControlWords.Text(ExternalControlKeys.MyDevicesAdd),
                                                Function(c) If(ctx Is Nothing, Task.CompletedTask, ctx.OpenLinkScreenAsync(c.Session))) With {
                            .Glyph = "action.add",
                            .Visible = Function() ctx Is Nothing OrElse Not If(ctx.MyDevicesSnapshot(), ManagerMyDevicesSnapshot.Empty).IsFallenOut},
                        isOptional:=True),
                StepRow("step.exchange-server", Localization.T("Настроить сервер обмена на этом ПК"),
                        Localization.T("Этот ПК станет сервером обмена: адрес, первая учётная запись и сертификат настраиваются по шагам."),
                        done:=Function() f().LocalServerHasAccount.GetValueOrDefault(False),
                        visible:=Function() HasPart(ctx, "exchange-server") AndAlso ExchangeGateOpen(ctx),
                        command:=StepCommand("step-exchange-server-act", Localization.T("Настроить сервер обмена.."),
                                             ShellAction.SetUpExchangeServer),
                        isOptional:=True)}}
    End Function

    Private Shared Function StepRow(rowId As String, caption As String, description As String,
                                    done As Func(Of Boolean), visible As Func(Of Boolean), command As KitCommand,
                                    Optional isOptional As Boolean = False) As SettingBase
        Return New StepSetting(rowId, caption) With {
            .HelpAnchor = "overview-first-steps",
            .Description = description,
            .Done = done,
            .Command = command,
            .[Optional] = isOptional,
            .VisibleWhen = visible}
    End Function

    Private Shared Function StepCommand(id As String, caption As String, action As ShellAction,
                                        Optional enabled As Func(Of Boolean) = Nothing,
                                        Optional reason As Func(Of CommandContext, String) = Nothing,
                                        Optional visible As Func(Of Boolean) = Nothing) As KitCommand
        Return New KitCommand(id, caption, Function(c) ShellActions.Run(action, New KitShellSession(c.Session))) With {
            .Elevated = ShellActions.IsElevated(action),
            .CanRun = Function(c) If(enabled IsNot Nothing, enabled(), ShellActions.CanRun(action)),
            .DisabledReason = Function(c) If(reason IsNot Nothing, reason(c), ShellActions.DisabledReason(action)),
            .Visible = visible}
    End Function

    ''' <summary>6.1: two lines where sharing is installed, the second only in set B.</summary>
    Private Shared Function Description(ctx As ManagerPageContext) As String
        Dim order As String = Localization.T("Шаги можно делать в любом порядке. Отмеченный шаг уже сделан.")
        If Not HasPart(ctx, "sharing") Then Return order
        Return Localization.T("Вы выбираете папки, а телефон получает доступ по QR-коду.") & Environment.NewLine & order
    End Function

    Private Shared Function Summary(ctx As ManagerPageContext) As String
        Dim model As FirstStepsState = FirstStepsModel.StateFor(Function(p) HasPart(ctx, p), SnapshotOf(ctx).Current.Steps)
        If model.Dismissed Then Return Localization.T("Шаги скрыты")
        If model.Complete Then Return Localization.T("Все шаги сделаны")
        Return Localization.TF("Сделано: {0} из {1}", model.DoneRequired, model.Required)
    End Function

    ''' <summary>6.4: closed once dismissed or complete; otherwise the remembered state (Nothing), open on first run.</summary>
    Private Shared Function OpenWhen(ctx As ManagerPageContext) As Boolean?
        Dim model As FirstStepsState = FirstStepsModel.StateFor(Function(p) HasPart(ctx, p), SnapshotOf(ctx).Current.Steps)
        If model.Dismissed OrElse model.Complete Then Return False
        If model.NoStepDone Then Return True
        Return Nothing
    End Function

    Private Shared Function HideCommand(ctx As ManagerPageContext) As KitCommand
        Return New KitCommand("first-steps-hide", Localization.T("Скрыть"),
                              Async Function(c)
                                  Dim writer As Action(Of Boolean) = If(ctx IsNot Nothing AndAlso ctx.WriteFirstStepsDismissed IsNot Nothing,
                                                                        ctx.WriteFirstStepsDismissed,
                                                                        AddressOf ShareSettings.WriteFirstStepsDismissed)
                                  writer(True)
                                  Await SnapshotOf(ctx).RefreshLocalAsync(c.Session.Cancel)
                                  c.Session.Notify(Localization.T("Шаги скрыты. Откройте группу «Первые шаги», чтобы увидеть их снова."), Tone.Neutral)
                              End Function) With {
            .Glyph = "action.cancel",
            .CanRun = Function(c) Not SnapshotOf(ctx).Current.Steps.Dismissed,
            .DisabledReason = Function(c) Localization.T("Шаги уже скрыты.")}
    End Function

    Private Shared Function SnapshotOf(ctx As ManagerPageContext) As ManagerSnapshotService
        Return If(ctx IsNot Nothing AndAlso ctx.Snapshot IsNot Nothing, ctx.Snapshot, ManagerSnapshotService.Instance)
    End Function

    Private Shared Function HasPart(ctx As ManagerPageContext, partId As String) As Boolean
        Return ctx IsNot Nothing AndAlso ctx.Parts IsNot Nothing AndAlso ctx.Parts.Has(partId)
    End Function

    Private Shared Function ExchangeGateOpen(ctx As ManagerPageContext) As Boolean
        If ctx IsNot Nothing AndAlso ctx.ExchangeServerGateOpen IsNot Nothing Then
            Return ctx.ExchangeServerGateOpen.Invoke()
        End If
        Return ExchangeFirstRunModel.GateOpen()
    End Function

End Class
