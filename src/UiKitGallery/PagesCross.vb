Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

''' <summary>The gallery pages of inventory section 9, cross-cutting approaches (FMSWIN-0576 P3):
''' the live theme switch with the colour roles, the sizes and metrics of the scale, the reading
''' direction, and the rules a page can only point at - keyboard, names, strings, placement, help.</summary>
Friend NotInheritable Class CrossPages

    Private Sub New()
    End Sub

    Friend Shared Function ColourRoles(host As GalleryHost) As PageNode
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("theme", "Theme") With {
                    .Rows = New SettingBase() {
                        New ChoiceSetting("theme", "The three named themes") With {
                            .Style = ChoiceStyle.Radio,
                            .Choices = Function() New ChoiceItem() {
                                New ChoiceItem("light", "Light"),
                                New ChoiceItem("dark", "Dark"),
                                New ChoiceItem("contrast", "High contrast")
                            },
                            .Read = Function() host.ThemeName,
                            .Write = Sub(v) host.ThemeName = v},
                        New InfoSetting("live", "It switches live") With {
                            .Value = Function() "Every open window, bar, glyph and swatch below follows the new palette at once."}
                    }
                },
                New SettingGroup("roles", "Colour roles") With {
                    .InitiallyOpen = False,
                    .Summary = Function() "Swatches",
                    .Rows = New SettingBase() {
                        New CustomSetting("swatches", "The roles of the active theme") With {
                            .Create = Function() BuildSwatches()}
                    }
                }
            }
        }
        Return New PageNode("ui-46", "UI-46 Colour roles and themes", "app.theme") With {
            .Purpose = "One palette of colour roles per theme; the switch is on this page.",
            .Badge = Function() "live",
            .BadgeTone = Function() Tone.Info,
            .Content = Function() page
        }
    End Function

    ''' <summary>One chip per colour role, filled by a live Theme.&lt;role&gt; reference so the whole grid
    ''' follows a theme switch with the rest of the window.</summary>
    Private Shared Function BuildSwatches() As FrameworkElement
        Dim wrap As New WrapPanel()
        For Each role As String In KitPalette.BaseRoles
            wrap.Children.Add(Swatch(role))
        Next
        For Each role As String In KitPalette.DerivedRoles
            wrap.Children.Add(Swatch(role))
        Next
        Dim scroll As New ScrollViewer With {
            .VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            .MaxHeight = 220.0,
            .Content = wrap}
        Return scroll
    End Function

    Private Shared Function Swatch(role As String) As FrameworkElement
        Dim chip As New Border With {
            .Width = 96.0,
            .Height = 44.0,
            .Margin = New Thickness(4.0),
            .BorderThickness = New Thickness(1.0)}
        chip.SetResourceReference(Border.BackgroundProperty, "Theme." & role)
        chip.SetResourceReference(Border.BorderBrushProperty, "Theme.Border")
        AutomationProperties.SetName(chip, role)
        Dim label As New TextBlock With {
            .Text = role,
            .FontSize = 9.0,
            .Margin = New Thickness(3.0),
            .TextTrimming = TextTrimming.CharacterEllipsis}
        label.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
        chip.Child = label
        Return chip
    End Function

    Friend Shared Function SizesAndType(host As GalleryHost) As PageNode
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("metrics", "Sizes, type and spacing") With {
                    .Rows = New SettingBase() {
                        MetricRow(host, "control", "Control height", Function(m) m.ControlHeight),
                        MetricRow(host, "row", "Row height", Function(m) m.RowHeight),
                        MetricRow(host, "editor-row", "Editor row", Function(m) m.EditorRowHeight),
                        MetricRow(host, "header", "Page header", Function(m) m.HeadHeight),
                        MetricRow(host, "check", "Check box", Function(m) m.CheckSize),
                        MetricRow(host, "glyph", "Glyph", Function(m) m.Glyph),
                        MetricRow(host, "gap", "Gap", Function(m) m.Gap),
                        MetricRow(host, "radius", "Corner radius", Function(m) m.Radius),
                        MetricRow(host, "border", "Border", Function(m) m.Border),
                        MetricRow(host, "target", "Smallest target", Function(m) m.TargetMin)
                    }
                }
            }
        }
        Return New PageNode("ui-47", "UI-47 Sizes, type and spacing", "tool.rectangle") With {
            .Purpose = "The one metric set every control is drawn from; these are its live values.",
            .Content = Function() page
        }
    End Function

    Private Shared Function MetricRow(host As GalleryHost, id As String, caption As String,
                                      value As Func(Of KitMetrics, Double)) As SettingBase
        Return New InfoSetting(id, caption) With {
            .Value = Function() value(host.Metrics()).ToString("0.#")
        }
    End Function

    Friend Shared Function Scale(host As GalleryHost) As PageNode
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("scale", "Scale") With {
                    .Rows = New SettingBase() {
                        New SliderSetting("scale", "Display scale") With {
                            .Minimum = 100,
                            .Maximum = 300,
                            .TickEvery = 25,
                            .ValueText = Function(v) v.ToString() & " %",
                            .Read = Function() CInt(Math.Round(host.ScaleFactor * 100.0)),
                            .Write = Sub(v) host.ScaleFactor = v / 100.0},
                        New InfoSetting("live", "The window rescales") With {
                            .Value = Function() "Halves round by layout rounding; the window keeps its size in units between monitors."}
                    }
                }
            }
        }
        Return New PageNode("ui-48", "UI-48 Scale", "media.fullscreen") With {
            .Purpose = "100 to 300 percent, live.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function RightToLeft(host As GalleryHost) As PageNode
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("rtl", "Reading direction") With {
                    .Rows = New SettingBase() {
                        New ChoiceSetting("direction", "Direction") With {
                            .Style = ChoiceStyle.Radio,
                            .Choices = Function() New ChoiceItem() {
                                New ChoiceItem("ltr", "Left to right"),
                                New ChoiceItem("rtl", "Right to left")
                            },
                            .Read = Function() If(host.RightToLeft, "rtl", "ltr"),
                            .Write = Sub(v) host.RightToLeft = String.Equals(v, "rtl", StringComparison.Ordinal)},
                        New InfoSetting("logical", "Logical edges") With {
                            .Value = Function() "The layout mirrors as a whole; paths, addresses, versions and key chords stay left to right."},
                        New InfoSetting("strings", "The words stay English") With {
                            .Value = Function() "A real product resolves its own strings per language; the gallery is a reference app and keeps one."}
                    }
                }
            }
        }
        Return New PageNode("ui-49", "UI-49 Right-to-left", "nav.back") With {
            .Purpose = "Flip the reading direction and watch the whole shell mirror.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function Keyboard() As PageNode
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("keyboard", "Keyboard and focus") With {
                    .Rows = New SettingBase() {
                        New InfoSetting("map", "One map for the shell") With {
                            .Value = Function() "Up and Down walk the tree, Enter or Space opens, Ctrl+F searches, Esc closes a dialog."},
                        New InfoSetting("focus", "Focus is always visible") With {
                            .Value = Function() "A 1-unit dotted rectangle (inset 3 on buttons) or the accent frame on editors."},
                        New InfoSetting("try", "Try it") With {
                            .Value = Function() "Tab through this page: every stop shows its focus rectangle in the current theme."}
                    }
                }
            }
        }
        Return New PageNode("ui-50", "UI-50 Keyboard and focus", "tool.text") With {
            .Purpose = "One keyboard map; focus never hides.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function ScreenReaderNames() As PageNode
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("names", "Screen-reader names") With {
                    .Rows = New SettingBase() {
                        New InfoSetting("rule", "Every interactive element has a name") With {
                            .Value = Function() "Captions name rows; a glyph-only control names itself (UI-21); a collapsible group exposes expand and collapse."},
                        New InfoSetting("here", "In this gallery") With {
                            .Value = Function() "The glyph grid and the body pages set the accessible name of every custom element they create."}
                    }
                }
            }
        }
        Return New PageNode("ui-51", "UI-51 Screen-reader names", "content.audio") With {
            .Purpose = "No interactive element without an accessible name.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function StringsAndLanguages() As PageNode
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("strings", "Strings and languages") With {
                    .Rows = New SettingBase() {
                        New InfoSetting("host", "The host owns the words") With {
                            .Value = Function() "The kit draws no text of its own: search, buttons and states all come from the host's strings."},
                        New InfoSetting("gallery", "This gallery") With {
                            .Value = Function() "English only - the reference app carries no translation table of its own."}
                    }
                }
            }
        }
        Return New PageNode("ui-52", "UI-52 Strings and languages", "action.translate") With {
            .Purpose = "One strings surface per product; the kit is language-blind.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function WindowPlacement() As PageNode
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("placement", "Window placement") With {
                    .Rows = New SettingBase() {
                        New InfoSetting("remember", "Size and position remembered") With {
                            .Value = Function() "Move and resize this window, close the gallery and open it again: it comes back where it was."},
                        New InfoSetting("screen", "A missing display") With {
                            .Value = Function() "A remembered rectangle that meets no display moves to the nearest one."}
                    }
                }
            }
        }
        Return New PageNode("ui-53", "UI-53 Window placement", "view.always-on-top") With {
            .Purpose = "Per-window placement, kept between runs.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function HelpRoute() As PageNode
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("help", "Help route") With {
                    .Rows = New SettingBase() {
                        New InfoSetting("route", "F1 and the help mark") With {
                            .Value = Function() "Both route through the host; a product opens its help surface, and the help mark shows only where help exists."},
                        New InfoSetting("gallery", "This gallery answers") With {
                            .Value = Function() "No help surface - the host reports 'no help' and the mark stays away."}
                    }
                }
            }
        }
        Return New PageNode("ui-54", "UI-54 Help route", "app.help") With {
            .Purpose = "One route to the help of the page.",
            .Content = Function() page
        }
    End Function

End Class
