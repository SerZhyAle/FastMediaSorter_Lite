Option Strict On

Imports System.Threading.Tasks
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows
Imports Xunit

''' <summary>FMSWIN-0457: a refusal that names a row the refused act itself made visible shows that row, and so does a
''' frame command that reveals such a group.</summary>
<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class RefusalRevealFacts

    ''' <summary>Two collapsible groups, so neither is opened for the visit; the second one and its row exist only once
    ''' <paramref name="probed"/> answers True.</summary>
    Private Shared Function Groups(probed As Func(Of Boolean)) As SettingGroup()
        Dim server As New SettingGroup("server", "Сервер") With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {New TextSetting("address", "Адрес") With {.Read = Function() "host:22"}}}
        Dim cert As New SettingGroup("cert", "Сертификат") With {
            .VisibleWhen = probed,
            .Rows = New SettingBase() {
                New BoolSetting("trust", "Доверять этому сертификату") With {
                    .Read = Function() False, .VisibleWhen = probed}}}
        Return New SettingGroup() {server, cert}
    End Function

    <Fact>
    Public Sub A_refused_save_draws_the_row_it_made_visible_and_a_reveal_opens_a_new_group()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim probed As Boolean = False
                Dim spec As New EditorDialog(
                    "fixture-refusal", "Вход", Groups(Function() probed),
                    Function(values, cancel)
                        probed = True
                        Return Task.FromResult(DraftResult.Refused("Подтвердите сертификат.", "trust"))
                    End Function) With {.Draft = New DraftValues()}
                Dim dlg = KitDialogs.Build(spec, host)
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.ShowActivated = False
                dlg.Show()
                Try
                    ListTestHost.Pump(dlg.Dispatcher)
                    Dim view = Assert.IsType(Of EditorView)(dlg.View)
                    Assert.False(view.RowsControl.Stack.FindGroup("cert").IsShown)

                    Dim save = dlg.PressAnswerForTestAsync("save")
                    ListTestHost.WaitFor(save, dlg.Dispatcher)
                    ListTestHost.Pump(dlg.Dispatcher)

                    Assert.Null(save.Result)
                    Assert.Equal("Подтвердите сертификат.", dlg.LineText)
                    Dim group = view.RowsControl.Stack.FindGroup("cert")
                    Assert.True(group.IsShown)
                    Assert.True(group.IsOpen)
                    Dim drawn = SettingsPageBody.FindSettingRow(view.RowsControl, "trust")
                    Assert.NotNull(drawn)
                    Assert.True(drawn.IsVisible)
                Finally
                    If dlg.IsLoaded Then dlg.Close()
                End Try

                probed = False
                Dim again As New EditorDialog(
                    "fixture-reveal", "Вход", Groups(Function() probed),
                    Function(values, cancel) Task.FromResult(DraftResult.Applied)) With {.Draft = New DraftValues()}
                Dim dlg2 = KitDialogs.Build(again, host)
                dlg2.Left = -20000
                dlg2.Top = -20000
                dlg2.ShowActivated = False
                dlg2.Show()
                Try
                    ListTestHost.Pump(dlg2.Dispatcher)
                    Dim view = Assert.IsType(Of EditorView)(dlg2.View)
                    probed = True
                    view.Session.Reveal("cert")
                    ListTestHost.Pump(dlg2.Dispatcher)
                    Dim group = view.RowsControl.Stack.FindGroup("cert")
                    Assert.True(group.IsShown)
                    Assert.True(group.IsOpen)
                Finally
                    If dlg2.IsLoaded Then dlg2.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub A_refused_wizard_step_draws_the_row_it_made_visible()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim probed As Boolean = False
                Dim oneStep As New WizardStep("sign-in", "Вход", Groups(Function() probed)) With {
                    .Leave = Function(values, cancel)
                                 probed = True
                                 Return Task.FromResult(DraftResult.Refused("Подтвердите сертификат.", "trust"))
                             End Function}
                Dim spec As New WizardDialog(
                    "fixture-wizard-refusal", "Мастер", {oneStep},
                    Function(values, cancel) Task.FromResult(DraftResult.Applied)) With {.Draft = New DraftValues()}
                Dim dlg = KitDialogs.Build(spec, host)
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.ShowActivated = False
                dlg.Show()
                Try
                    ListTestHost.Pump(dlg.Dispatcher)
                    Dim view = Assert.IsType(Of WizardView)(dlg.View)

                    Dim finish = dlg.PressAnswerForTestAsync("finish")
                    ListTestHost.WaitFor(finish, dlg.Dispatcher)
                    ListTestHost.Pump(dlg.Dispatcher)

                    Assert.Null(finish.Result)
                    Assert.Equal("Подтвердите сертификат.", dlg.LineText)
                    Dim group = view.CurrentRows.Stack.FindGroup("cert")
                    Assert.True(group.IsShown)
                    Assert.True(group.IsOpen)
                    Dim drawn = SettingsPageBody.FindSettingRow(view.CurrentRows, "trust")
                    Assert.NotNull(drawn)
                    Assert.True(drawn.IsVisible)

                    ' FMSWIN-1167: an edit of another row keeps the line, an edit of the refused row clears it.
                    view.Draft.SetValue("address", "other:22")
                    Assert.Equal("Подтвердите сертификат.", dlg.LineText)
                    view.Draft.SetValue("trust", True)
                    Assert.Equal("", dlg.LineText)
                Finally
                    If dlg.IsLoaded Then dlg.Close()
                End Try
            End Sub)
    End Sub

End Class
