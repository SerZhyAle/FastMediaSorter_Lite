#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Linq
Imports Sza.UiKit.Model
Imports fmsl.Gestures

''' <summary>Page `gestures` (structure/v-settings-b.md section 8, slice 21-D2).</summary>
Friend NotInheritable Class GesturesPage
    Private Sub New()
    End Sub

    ''' <summary>Stand-in for app.gestures (ICON_MAP 6 row 22, not yet vendored in assets/glyphs).</summary>
    Private Const PageGlyph As String = "app.tour"

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode("gestures", Localization.T("Жесты мыши"), PageGlyph) With {
            .IdentityInk = "settingsNavGeneral",
            .Purpose = Localization.T("Жесты мыши над изображением и видео: работают ли они, как рисуются и какое действие выполняет каждый."),
            .HelpId = "settings.gestures",
            .Content = Function() Build(ctx)}
    End Function

    Private Shared Function Build(ctx As ViewerPageContext) As SettingsPage
        Dim isOn As Func(Of Boolean) = Function() ctx.Preferences.Invoke().GesturesEnabled
        Dim why As Func(Of String) = Function() Localization.T("Включите жесты мыши.")

        Dim enabled = PageRows.Bool(ctx, "gestures_enabled", Localization.T("Жесты мыши по полю медиа"),
            Localization.T("Включает распознавание жестов мыши поверх изображения или видео."),
            Function(p) p.GesturesEnabled, Sub(p, v) p.GesturesEnabled = v)
        enabled.Key = "GesturesEnabled"
        enabled.DefaultValue = Function() True

        Dim button = PageRows.Choice(ctx, "gestures_button", Localization.T("Кнопка активации жестов"),
            Localization.T("Кнопка, при зажатии которой выполняется жест (рекомендуется ПКМ)."),
            Function() PageRows.Items(
                "Right", Localization.T("Правая кнопка мыши (ПКМ)"),
                "Left", Localization.T("Левая кнопка мыши (ЛКМ, без зума)"),
                "Middle", Localization.T("Средняя кнопка (колесико)")),
            Function(p) p.GesturesTriggerButton, Sub(p, v) p.GesturesTriggerButton = v)
        button.Key = "GesturesTriggerButton"
        button.DefaultValue = Function() "Right"

        Dim threshold = PageRows.Number(ctx, "gestures_threshold", Localization.T("Чувствительность (порог хода, пикселей)"),
            Localization.T("Минимальное расстояние смещения курсора для распознавания шага."),
            15, 60, 25, Nothing,
            Function(p) p.GesturesThreshold, Sub(p, v) p.GesturesThreshold = v)
        threshold.Key = "GesturesThreshold"

        Dim hud = PageRows.Bool(ctx, "gestures_show_hud", Localization.T("Экранная подсказка жеста (HUD)"),
            Localization.T("Показывать карточку со стрелками и названием действия по центру экрана."),
            Function(p) p.GesturesShowHud, Sub(p, v) p.GesturesShowHud = v)
        hud.Key = "GesturesShowHud"
        hud.DefaultValue = Function() True

        Dim trail = PageRows.Bool(ctx, "gestures_show_trail", Localization.T("Шлейф движения курсора"),
            Localization.T("Отображать траекторию движения при выполнении жеста."),
            Function(p) p.GesturesShowTrail, Sub(p, v) p.GesturesShowTrail = v)
        trail.Key = "GesturesShowTrail"
        trail.DefaultValue = Function() True

        For Each r As SettingBase In New SettingBase() {button, threshold, hud, trail}
            r.EnabledWhen = isOn
            r.DisabledReason = why
        Next

        Dim options As New SettingGroup("gestures", Localization.T("Распознавание жестов")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {enabled, button, threshold, hud, trail}}

        Dim actionItems As Func(Of ChoiceItem()) = Function() GestureActionCatalog.AllActions().
            Select(Function(a) New ChoiceItem(a.Id, a.LocalizedTitle)).ToArray()

        Dim actionRows As SettingBase() = GestureBindings.Rows().Select(
            Function(g)
                Dim code As String = g.Code
                Return DirectCast(New ChoiceSetting("gesture_" & code, g.LocalizedDisplayName & " (" & code & ")") With {
                    .Choices = actionItems,
                    .EnabledWhen = isOn,
                    .DisabledReason = why,
                    .Read = Function() GestureBindings.ActionOf(ctx.Preferences.Invoke().GetGestureBindings(), code),
                    .Write = Sub(v) PageRows.Store(ctx, Sub(p) p.SetGestureBindings(
                                 GestureBindings.WithAction(p.GetGestureBindings(), code, v)))}, SettingBase)
            End Function).ToArray()

        Dim actions As New SettingGroup("gesture-actions", Localization.T("Действия жестов")) With {
            .InitiallyOpen = True,
            .Rows = actionRows,
            .Commands = New KitCommand() {
                New KitCommand("gestures.reset", Localization.T("По умолчанию"),
                    Function(c)
                        PageRows.Store(ctx, Sub(p) p.SetGestureBindings(GestureBindings.Defaults()))
                        Return c.Session.RefreshAsync()
                    End Function) With {
                    .Glyph = "action.reset",
                    .Rank = CommandRank.Destructive,
                    .Confirm = Function(c) KitAsk.ToQuestion(AskSpecs.ResetGestureActions())}}}

        Return New SettingsPage With {.Groups = New SettingGroup() {options, actions}}
    End Function

End Class
#End If
