Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports Sza.UiKit.Model

''' <summary>The gallery pages of inventory section 3, editors (FMSWIN-0576 P3): every accepted
''' editor in its states - on and off, disabled, refused, empty and filled - one page per family.</summary>
Friend NotInheritable Class EditorPages

    Private Sub New()
    End Sub

    Friend Shared Function CheckBoxes() As PageNode
        Dim onValue As Boolean = True
        Dim offValue As Boolean = False
        Dim dependent As Boolean = False
        Dim radio As String = "fast"
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("checks", "Check boxes") With {
                    .Rows = New SettingBase() {
                        New BoolSetting("on", "Checked") With {
                            .Description = "The 14-unit square box with the tick; the box comes first, the caption beside it.",
                            .Read = Function() onValue, .Write = Sub(v) onValue = v},
                        New BoolSetting("off", "Not checked") With {
                            .Read = Function() offValue, .Write = Sub(v) offValue = v},
                        New BoolSetting("dependent", "Depends on the first box") With {
                            .EnabledWhen = Function() onValue,
                            .DisabledReason = Function() "Tick the first box to enable this row.",
                            .Read = Function() dependent, .Write = Sub(v) dependent = v},
                        New ChoiceSetting("radio", "A radio pair") With {
                            .Style = ChoiceStyle.Radio,
                            .Choices = Function() New ChoiceItem() {
                                New ChoiceItem("fast", "Fast"),
                                New ChoiceItem("accurate", "Accurate")
                            },
                            .Read = Function() radio,
                            .Write = Sub(v) radio = v}
                    }
                }
            }
        }
        Return New PageNode("ui-13", "UI-13 Check box and on-off options", "action.confirm") With {
            .Purpose = "The square box, its tick and the on-off options beside it.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function ChoiceEditor() As PageNode
        Dim drop As String = "next"
        Dim list As String = "gallery"
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("choice", "Choice editors") With {
                    .Rows = New SettingBase() {
                        New ChoiceSetting("drop", "Drop-down") With {
                            .Choices = Function() New ChoiceItem() {
                                New ChoiceItem("stay", "Stay"),
                                New ChoiceItem("next", "Advance") With {.Description = "Move on when the item ends."},
                                New ChoiceItem("repeat", "Repeat")
                            },
                            .Read = Function() drop,
                            .Write = Sub(v) drop = v},
                        New ChoiceSetting("list", "Drop-down with a long value") With {
                            .Choices = Function() New ChoiceItem() {
                                New ChoiceItem("gallery", "The whole accepted inventory"),
                                New ChoiceItem("one", "One family"),
                                New ChoiceItem("none", "Nothing")
                            },
                            .Read = Function() list,
                            .Write = Sub(v) list = v}
                    }
                }
            }
        }
        Return New PageNode("ui-14", "UI-14 Choice editor", "nav.dropdown") With {
            .Purpose = "The 24-unit drop-down with the caret in its end slot.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function TextEditor() As PageNode
        Dim name As String = "Gallery"
        Dim address As String = "https://gallery.local:8443"
        Dim note As String = "Line one" & Environment.NewLine & "Line two"
        Dim path As String = "D:\Gallery"
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("text", "Text editors") With {
                    .Rows = New SettingBase() {
                        New TextSetting("name", "Single line") With {
                            .Placeholder = "Type a name..",
                            .Read = Function() name,
                            .Write = Sub(v) name = v},
                        New TextSetting("address", "A left-to-right address") With {
                            .LtrValue = True,
                            .Monospace = True,
                            .Read = Function() address,
                            .Write = Sub(v) address = v},
                        New TextSetting("note", "Several lines") With {
                            .Lines = 3,
                            .Read = Function() note,
                            .Write = Sub(v) note = v},
                        New PathSetting("path", "A path with Browse") With {
                            .PathKind = PathKind.Folder,
                            .Read = Function() path,
                            .Write = Sub(v) path = If(v, path)},
                        New InfoSetting("readonly", "Read-only, selectable") With {
                            .Value = Function() "This text is read-only: it can be selected and copied, never edited.",
                            .IsData = True}
                    }
                }
            }
        }
        Return New PageNode("ui-15", "UI-15 Text editor, read-only text, path", "action.choose-file") With {
            .Purpose = "The edit box, its placeholder, the multi-line variant and the path row.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function NumberEditor() As PageNode
        Dim delay As Integer = 15
        Dim scale As Decimal = 1.5D
        Dim limit As Integer? = 30
        Dim start As Integer = 9 * 60 + 30
        Dim keep As Integer? = 28
        Dim opacity As Integer = 80
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("numbers", "Number editors") With {
                    .Rows = New SettingBase() {
                        New NumberSetting("delay", "Whole number") With {
                            .Minimum = 1, .Maximum = 100, .Unit = "s",
                            .Read = Function() delay, .Write = Sub(v) delay = v},
                        New DecimalSetting("scale", "Decimal") With {
                            .Minimum = 0.5D, .Maximum = 5D, .Increment = 0.5D, .Decimals = 1,
                            .Read = Function() scale, .Write = Sub(v) scale = v},
                        New OptionalNumberSetting("limit", "Optional number") With {
                            .Minimum = 1, .Maximum = 500, .ValueWhenTicked = 30,
                            .Read = Function() limit, .Write = Sub(v) limit = v},
                        New TimeSetting("start", "Time of day") With {
                            .MinuteStep = 5,
                            .Read = Function() start, .Write = Sub(v) start = v},
                        New DurationSetting("keep", "Duration") With {
                            .Parts = DurationParts.DaysHours, .Optional = True,
                            .UnitTexts = Function() New String() {"d", "h"},
                            .Read = Function() keep, .Write = Sub(v) keep = v},
                        New SliderSetting("opacity", "A slider") With {
                            .Minimum = 0, .Maximum = 100, .TickEvery = 10,
                            .ValueText = Function(v) v.ToString() & " %",
                            .Read = Function() opacity, .Write = Sub(v) opacity = v}
                    }
                }
            }
        }
        Return New PageNode("ui-16", "UI-16 Number editor", "action.adjust") With {
            .Purpose = "72 x 24, tabular figures, the spin column, the unit outside; the slider beside them.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function ShortcutEditor() As PageNode
        Dim chord As String = "Ctrl+Shift+G"
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("shortcut", "Shortcut editor") With {
                    .Rows = New SettingBase() {
                        New ShortcutSetting("chord", "The chord of this gallery") With {
                            .Read = Function() chord,
                            .Write = Sub(v) chord = If(v, chord),
                            .Check = Function(c) Nothing,
                            .Clear = Sub() chord = "",
                            .Reset = Sub() chord = "Ctrl+Shift+G"},
                        New InfoSetting("caps", "How the chord is shown") With {
                            .Value = Function() "Key caps joined by a plus, beside the Change and Reset buttons."}
                    }
                },
                New SettingGroup("key-tester", "Press a key tester") With {
                    .Rows = New SettingBase() {
                        New KeyTesterSetting("tester", "Press a key") With {
                            .Description = "Click the well and press a chord: the row says what it does in this gallery's key map.",
                            .Lookup = Function(c)
                                          If c.VirtualKey = &H47 AndAlso c.Control AndAlso c.Shift Then Return "Opens the gallery shortcut"
                                          If c.VirtualKey = &H1B Then Return "Closes the window"
                                          Return Nothing
                                      End Function}
                    }
                }
            }
        }
        Return New PageNode("ui-17", "UI-17 Shortcut editor", "action.create-shortcut") With {
            .Purpose = "The well with the chord as key caps, Change beside it, capture on press; the Press a key tester row beneath it.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function SecretEditor() As PageNode
        Dim stored As Boolean = True
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("secret", "Secret editor") With {
                    .Rows = New SettingBase() {
                        New SecretSetting("secret", "An access password") With {
                            .HasValue = Function() stored,
                            .Write = Sub(s) stored = True,
                            .Clear = Sub() stored = False},
                        New InfoSetting("states", "Its two states") With {
                            .Value = Function() "A stored secret shows the ok mark with the word Set; an empty one shows the editor with masked dots."}
                    }
                }
            }
        }
        Return New PageNode("ui-18", "UI-18 Secret editor", "action.secure") With {
            .Purpose = "Masked dots only, never the value; a stored secret shows the ok mark.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function EditorStates() As PageNode
        Dim plain As String = ""
        Dim broken As String = "?"
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("states", "Editor states") With {
                    .Rows = New SettingBase() {
                        New TextSetting("normal", "Normal") With {
                            .Read = Function() plain, .Write = Sub(v) plain = v},
                        New BoolSetting("disabled", "Disabled") With {
                            .EnabledWhen = Function() False,
                            .DisabledReason = Function() "Disabled rows keep their value and mute their ink.",
                            .Read = Function() True, .Write = Sub(v) Return},
                        New TextSetting("refused", "Refused value") With {
                            .Availability = Function() Availability.Broken("A question mark is not a name.", Nothing),
                            .Read = Function() broken,
                            .Write = Sub(v) broken = v},
                        New TextSetting("restricted", "Restricted row") With {
                            .Availability = Function() Availability.Restricted("Reserved by the gallery."),
                            .Read = Function() "",
                            .Write = Sub(v) Return},
                        New InfoSetting("focus", "Focus") With {
                            .Value = Function() "Click into the Normal row: focus is a frame with an inner line in the accent ring; the refused row wears the danger colour."}
                    }
                }
            }
        }
        Return New PageNode("ui-19", "UI-19 Editor states", "action.verify") With {
            .Purpose = "Focus, refused and disabled: the three states every editor shares.",
            .Content = Function() page
        }
    End Function

End Class
