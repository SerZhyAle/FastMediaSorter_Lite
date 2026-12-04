#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports Fms.UiKit.Model

''' <summary>Page `hotkeys` (structure/v-settings-b.md section 7, slice 21-D1).</summary>
Friend NotInheritable Class HotkeysPage
    Private Sub New()
    End Sub

    ''' <summary>Stand-in for app.shortcuts (ICON_MAP 6 row 21, not yet vendored in assets/glyphs).</summary>
    Private Const PageGlyph As String = "action.adjust"

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode("hotkeys", Localization.T("Сочетания клавиш"), PageGlyph) With {
            .IdentityInk = "settingsNavGeneral",
            .Purpose = Localization.T("Переназначьте клавиши действий: щёлкните сочетание в строке и нажмите новые клавиши - оно сохраняется сразу, Esc отменяет запись. Системные сочетания, F11 и Esc остаются за программой."),
            .HelpId = "hotkeys",
            .Content = Function() Build(ctx)}
    End Function

    Private Shared Function Bindings(ctx As ViewerPageContext) As HotkeyBindings
        Return HotkeyBindings.FromJson(ctx.Preferences.Invoke().CustomHotkeysJson)
    End Function

    Private Shared Sub Commit(ctx As ViewerPageContext, change As Action(Of HotkeyBindings))
        Dim map As HotkeyBindings = Bindings(ctx)
        change(map)
        PageRows.Store(ctx, Sub(p) p.CustomHotkeysJson = map.ToJson())
        ctx.Host.ReloadCustomHotkeys()
    End Sub

    Private Shared Function Row(ctx As ViewerPageContext, action As HotkeyAction) As ShortcutSetting
        Dim actionId As String = action.Id
        Return New ShortcutSetting(actionId, HotkeyBindings.CaptionOf(action)) With {
            .Read = Function() Bindings(ctx).ComboOf(actionId),
            .Write = Sub(combo) Commit(ctx, Sub(m) m.Take(actionId, combo)),
            .Format = Function(chord) HotkeyBindings.FormatKeyData(chord.ToKeyData()),
            .Check = Function(combo) CheckText(ctx, actionId, combo),
            .Display = Function(combo) HelpCardRows.DisplayKey(combo),
            .Clear = Sub() Commit(ctx, Sub(m) m.Clear(actionId)),
            .Reset = Sub() Commit(ctx, Sub(m) m.ResetOne(actionId))}
    End Function

    Private Shared Function CheckText(ctx As ViewerPageContext, actionId As String, combo As String) As String
        If String.IsNullOrEmpty(combo) Then Return Nothing
        Dim owner As String = Bindings(ctx).OwnerOf(combo, actionId)
        If String.IsNullOrEmpty(owner) Then Return Nothing
        Return Localization.TF("Сочетание {0} уже назначено действию «{1}».",
                               Localization.LtrValue(HelpCardRows.DisplayKey(combo)), HotkeyBindings.CaptionOf(CustomHotkeys.Find(owner)))
    End Function

    Private Shared Function AreaCaption(areaId As String) As String
        Select Case areaId
            Case HotkeyBindings.AreaNavigation : Return Localization.T("Переходы по файлам")
            Case HotkeyBindings.AreaFiles : Return Localization.T("Действия с файлом")
            Case HotkeyBindings.AreaView : Return Localization.T("Вид и масштаб")
            Case HotkeyBindings.AreaTools : Return Localization.T("Программа и распознавание")
            Case HotkeyBindings.AreaVideo : Return Localization.T("Видео и звук")
            Case HotkeyBindings.AreaMove : Return Localization.T("Перемещение в папки")
            Case HotkeyBindings.AreaCopy : Return Localization.T("Копирование в папки")
            Case Else : Return areaId
        End Select
    End Function

    Private Shared Function Build(ctx As ViewerPageContext) As SettingsPage
        Dim groups As New List(Of SettingGroup)()
        For Each areaId As String In HotkeyBindings.AreaIds()
            Dim idCopy As String = areaId
            Dim rows As SettingBase() = CustomHotkeys.Catalog.
                Where(Function(a) HotkeyBindings.AreaOf(a.Id) = idCopy).
                Select(Function(a) DirectCast(Row(ctx, a), SettingBase)).ToArray()
            Dim firstThree As String() = rows.Take(3).Select(Function(r) r.Id).ToArray()
            groups.Add(New SettingGroup(idCopy, AreaCaption(idCopy)) With {
                .InitiallyOpen = (idCopy = HotkeyBindings.AreaNavigation),
                .Flow = GroupFlow.Auto,
                .Summary = Function() String.Join(" · ", firstThree.Select(
                    Function(id) Localization.LtrValue(ComboOrNone(Bindings(ctx).ComboOf(id))))),
                .Rows = rows})
        Next

        Dim resetAll As New KitCommand("hotkeys.reset-all", Localization.T("Сбросить всё"),
            Function(c)
                Commit(ctx, Sub(m) m.ResetAll())
                Return c.Session.RefreshAsync()
            End Function) With {
            .Glyph = "action.reset",
            .Rank = CommandRank.Destructive,
            .Confirm = Function(c) KitAsk.ToQuestion(AskSpecs.ResetHotkeys())}

        Return New SettingsPage With {
            .Groups = groups.ToArray(),
            .Commands = New KitCommand() {resetAll}}
    End Function

    Private Shared Function ComboOrNone(combo As String) As String
        Return If(String.IsNullOrEmpty(combo), Localization.T("Не назначено"), HelpCardRows.DisplayKey(combo))
    End Function

End Class
#End If
