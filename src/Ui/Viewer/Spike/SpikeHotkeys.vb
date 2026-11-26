#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Windows.Forms
Imports Fms.UiKit.Model
Imports Fms.UiKit.Spike
Imports WpfColor = System.Windows.Media.Color

Friend NotInheritable Class SpikeHotkeys

    Private Shared _currentContext As ViewerPageContext

    Private Sub New()
    End Sub

    Friend Shared Sub Register(ctx As ViewerPageContext)
        _currentContext = ctx
        SpikeWindows.Register("hotkeys",
                              Function() New SpikeNode() {HotkeysNode(_currentContext)})
    End Sub

    Private Shared Function GeneralInk(dark As Boolean) As WpfColor
        Return If(dark, WpfColor.FromRgb(&H4D, &HD0, &HE1), WpfColor.FromRgb(&H0, &H83, &H8F))
    End Function

    Private Shared Function HotkeysNode(ctx As ViewerPageContext) As SpikeNode
        Return New SpikeNode("hotkeys", Function() Localization.T("Сочетания клавиш"), "app.settings",
                             AddressOf GeneralInk, Function() HotkeysPage(ctx))
    End Function

    Private Shared Function HotkeysPage(ctx As ViewerPageContext) As SpikePage
        Dim page As New SpikePage("hotkeys", Function() Localization.T("Сочетания клавиш")) With {
            .GlyphId = "app.settings"
        }

        Dim map As Dictionary(Of String, String) = CustomHotkeys.Load(ctx.Preferences.Invoke().CustomHotkeysJson)

        Dim list As SpikeListModel = Nothing
        Dim store As Action =
            Sub()
                ctx.Preferences.Invoke().CustomHotkeysJson = CustomHotkeys.Save(map)
                If ctx.Applied IsNot Nothing Then ctx.Applied.Invoke()
                If list IsNot Nothing Then list.Refresh()
            End Sub

        Dim assign As Action(Of HotkeyAction, String) =
            Sub(action As HotkeyAction, combo As String)
                If action Is Nothing Then Return
                If combo Is Nothing OrElse String.Equals(combo, CustomHotkeys.Canonical(action.DefaultCombo), StringComparison.OrdinalIgnoreCase) Then
                    map.Remove(action.Id)
                Else
                    map(action.Id) = combo
                End If
            End Sub

        list = New SpikeListModel("hotkeys-list",
                                  Function(r) DirectCast(r, HotkeyAction).Id,
                                  Function() CustomHotkeys.Catalog.Cast(Of Object)()) With {
            .Filter = True,
            .GroupKey = Function(r) AreaOf(DirectCast(r, HotkeyAction).Id),
            .GroupCaption = AddressOf AreaCaption,
            .DefaultCommandId = "hotkey-edit",
            .MultiSelect = True
        }

        list.Columns.Add(New SpikeColumn("action", Function() Localization.T("Действие"),
                                         Function(r) ActionCaption(DirectCast(r, HotkeyAction))) With {
            .MinWidth = 220, .Weight = 3, .Required = True
        })

        Dim shortcutEditor As New SpikeShortcutEditor With {
            .Format = Function(ch) CustomHotkeys.FormatForBinding(CType(ch.ToKeyData(), Keys)),
            .Check = Function(row, ch)
                         Dim a As HotkeyAction = DirectCast(row, HotkeyAction)
                         Dim keyData As Keys = CType(ch.ToKeyData(), Keys)
                         Dim combo As String = CustomHotkeys.FormatForBinding(keyData)
                         If String.IsNullOrEmpty(combo) Then
                             If CustomHotkeys.IsReserved(keyData) Then
                                 Return Localization.T("Это сочетание зарезервировано системой или программой и не может быть назначено.")
                             End If
                             If CustomHotkeys.Format(keyData).Length > 0 Then
                                 Return Localization.T("Эту клавишу нельзя назначить: у неё нет стандартного имени, которое понимают другие программы.")
                             End If
                             Return Nothing
                         End If
                         Dim ownerId As String = CustomHotkeys.OwnerOfCombo(map, combo)
                         If Not String.IsNullOrEmpty(ownerId) AndAlso Not String.Equals(ownerId, a.Id, StringComparison.Ordinal) Then
                             Return Localization.TF("Сочетание {0} уже назначено действию «{1}».", combo, ActionCaption(CustomHotkeys.Find(ownerId)))
                         End If
                         Return Nothing
                     End Function,
            .Commit = Sub(row, ch)
                          Dim a As HotkeyAction = DirectCast(row, HotkeyAction)
                          Dim keyData As Keys = CType(ch.ToKeyData(), Keys)
                          Dim combo As String = CustomHotkeys.FormatForBinding(keyData)
                          If String.IsNullOrEmpty(combo) Then Return
                          Dim ownerId As String = CustomHotkeys.OwnerOfCombo(map, combo)
                          If Not String.IsNullOrEmpty(ownerId) AndAlso Not String.Equals(ownerId, a.Id, StringComparison.Ordinal) Then
                              assign(CustomHotkeys.Find(ownerId), CustomHotkeys.NoShortcut)
                          End If
                          assign(a, combo)
                          store()
                      End Sub
        }

        list.Columns.Add(New SpikeColumn("combo", Function() Localization.T("Сочетание"),
                                         Function(r)
                                             Dim combo As String = CustomHotkeys.EffectiveCombo(map, DirectCast(r, HotkeyAction))
                                             Return If(String.IsNullOrEmpty(combo), Localization.T("Не назначено"), combo)
                                         End Function) With {
            .MinWidth = 140,
            .Weight = 1,
            .Required = True,
            .LtrValue = True,
            .InfoTone = Function(r) map.ContainsKey(DirectCast(r, HotkeyAction).Id),
            .Editor = shortcutEditor
        })

        list.Commands.Add(New SpikeCommand("hotkey-edit", Function() Localization.T("Изменить"),
                                           Sub(c)
                                               Dim kitWin As Fms.UiKit.Shell.KitWindow = TryCast(c.Window, Fms.UiKit.Shell.KitWindow)
                                               If kitWin Is Nothing OrElse c.Rows.Count = 0 Then Return
                                               Dim shell As SpikeShell = SpikeWindows.ShellOf(kitWin)
                                               If shell IsNot Nothing Then
                                                   shell.BeginListEdit(DirectCast(c.Rows(0), HotkeyAction).Id, "combo")
                                               End If
                                           End Sub) With {
            .Selection = SpikeSelection.One
        })
        list.Commands.Add(New SpikeCommand("hotkey-reset", Function() Localization.T("Сбросить"),
                                           Sub(c)
                                               For Each r In c.Rows
                                                   assign(DirectCast(r, HotkeyAction), Nothing)
                                               Next
                                               store()
                                           End Sub) With {
            .GlyphId = "action.reset", .Selection = SpikeSelection.OneOrMore
        })
        list.Commands.Add(New SpikeCommand("hotkey-clear", Function() Localization.T("Снять сочетание"),
                                           Sub(c)
                                               For Each r In c.Rows
                                                   assign(DirectCast(r, HotkeyAction), CustomHotkeys.NoShortcut)
                                               Next
                                               store()
                                           End Sub) With {
            .GlyphId = "action.remove", .Selection = SpikeSelection.OneOrMore
        })
        list.Commands.Add(New SpikeCommand("hotkey-reset-all", Function() Localization.T("Сбросить всё"),
                                           Sub(c)
                                               map.Clear()
                                               store()
                                           End Sub) With {
            .GlyphId = "action.reset", .UnderMore = True, .Destructive = True,
            .Confirm = New SpikeQuestion("hotkeys-reset-all",
                                         Function(c) Localization.T("Вернуть все сочетания к значениям по умолчанию?"),
                                         Function() Localization.T("Вернуть к умолчаниям")) With {.Destructive = True}
        })

        Dim keysView As New SpikeView("keys", Function() Localization.T("Клавиши")) With {.List = list}
        page.Views.Add(keysView)

        Dim gesturesView As New SpikeView("gestures", Function() Localization.T("Жесты мыши"))
        Dim gGroup As New SpikeGroup("gestures", Function() Localization.T("Жесты мыши")) With {.Collapsible = False}
        gGroup.Rows.Add(New SpikeRow("gestures_enabled", SpikeRowKind.Bool,
                                     Function() Localization.T("Жесты мыши по полю медиа")) With {
            .Hint = Function() Localization.T("Включает распознавание жестов мыши поверх изображения или видео."),
            .GetValue = Function() CObj(ctx.Preferences.Invoke().GesturesEnabled),
            .SetValue = Sub(v)
                            ctx.Preferences.Invoke().GesturesEnabled = CBool(v)
                            If ctx.Applied IsNot Nothing Then ctx.Applied.Invoke()
                        End Sub
        })
        gGroup.Rows.Add(New SpikeRow("gestures_show_hud", SpikeRowKind.Bool,
                                     Function() Localization.T("Экранная подсказка жеста (HUD)")) With {
            .Hint = Function() Localization.T("Показывать карточку со стрелками и названием действия по центру экрана."),
            .GetValue = Function() CObj(ctx.Preferences.Invoke().GesturesShowHud),
            .SetValue = Sub(v)
                            ctx.Preferences.Invoke().GesturesShowHud = CBool(v)
                            If ctx.Applied IsNot Nothing Then ctx.Applied.Invoke()
                        End Sub
        })
        gGroup.Rows.Add(New SpikeRow("gestures_show_trail", SpikeRowKind.Bool,
                                     Function() Localization.T("Шлейф движения курсора")) With {
            .Hint = Function() Localization.T("Отображать траекторию движения при выполнении жеста."),
            .GetValue = Function() CObj(ctx.Preferences.Invoke().GesturesShowTrail),
            .SetValue = Sub(v)
                            ctx.Preferences.Invoke().GesturesShowTrail = CBool(v)
                            If ctx.Applied IsNot Nothing Then ctx.Applied.Invoke()
                        End Sub
        })
        gesturesView.Groups.Add(gGroup)
        page.Views.Add(gesturesView)

        Return page
    End Function

    Private Shared Function ActionCaption(a As HotkeyAction) As String
        If a Is Nothing Then Return ""
        Dim slot As Integer = CustomHotkeys.RecipientSlotOf(a.Id)
        If slot > 0 Then Return Localization.TF("Переместить в папку {0}", a.DefaultCombo)
        Dim copySlot As Integer = CustomHotkeys.CopySlotOf(a.Id)
        If copySlot > 0 Then Return Localization.TF("Копировать в папку {0}", CustomHotkeys.SlotDigit(copySlot))
        Return Localization.T(a.Caption)
    End Function

    Private Shared Function AreaOf(id As String) As String
        If CustomHotkeys.IsNavigationAction(id) Then Return "navigation"
        If CustomHotkeys.IsPlaybackAction(id) Then Return "playback"
        If CustomHotkeys.IsZoomAction(id) Then Return "zoom"
        If CustomHotkeys.IsDestructiveAction(id) Then Return "delete"
        Return "other"
    End Function

    Private Shared Function AreaCaption(areaId As String) As String
        Select Case areaId
            Case "navigation" : Return Localization.T("Навигация")
            Case "playback" : Return Localization.T("Воспроизведение")
            Case "zoom" : Return Localization.T("Масштаб")
            Case "delete" : Return Localization.T("Удаление")
            Case Else : Return Localization.T("Прочее")
        End Select
    End Function

End Class

Friend NotInheritable Class SpikeViewerEntry

    Private Sub New()
    End Sub

    Friend Shared Function TryOpen(owner As Form, apply As Action) As Boolean
        SpikeOptions.Parse(Environment.GetEnvironmentVariable("FMS_UI_SPIKE"))
        If Control.ModifierKeys = Keys.Shift AndAlso KitSwitch.UseKit("spike-text") Then
            ViewerPageContext.Current.Applied = If(apply, Sub() Return)
            Dim kit As Fms.UiKit.Shell.KitWindow = KitWindows.Open(owner, ViewerUiCatalog.SpikeTextWindow(ViewerPageContext.Current))
            AddHandler kit.Closed, Sub(s, e) ViewerPageContext.Current.Applied = Sub() Return
            kit.Activate()
            Return True
        End If
        If Control.ModifierKeys = Keys.Control AndAlso SpikeOptions.WarmUp Then
            SpikeHarness.ArmWarmUp()
            Return True
        End If
        If Not KitSwitch.UseKit("hotkeys") Then Return False
        ViewerPageContext.Current.Applied = If(apply, Sub() Return)
        Dim h7State As Object = If(SpikeOptions.H7, SpikeHarness.H7Begin(), Nothing)
        Try
            KitWindows.OpenModal(owner, ViewerUiCatalog.Hotkeys(ViewerPageContext.Current))
        Finally
            If h7State IsNot Nothing Then SpikeHarness.H7End(h7State)
            ViewerPageContext.Current.Applied = Sub() Return
        End Try
        Return True
    End Function

End Class
#End If
